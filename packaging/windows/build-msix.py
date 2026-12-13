#!/usr/bin/env python3
"""Cross-platform MS-APPX / MSIX packager and strict verifier using Python stdlib only."""

from __future__ import annotations

import argparse
import base64
import hashlib
import os
import struct
import sys
import xml.etree.ElementTree as ET
import zipfile
import zlib
from dataclasses import dataclass
from pathlib import Path

BLOCK_SIZE = 65536
FIXED_DOS_TIME = 0
FIXED_DOS_DATE = (2026 - 1980) << 9 | (12 << 5) | 13  # 2026-12-13

CONTENT_TYPES_MAP: dict[str, str] = {
    "dll": "application/x-msdownload",
    "exe": "application/x-msdownload",
    "pdb": "application/octet-stream",
    "json": "application/json",
    "xml": "application/xml",
    "png": "image/png",
    "jpg": "image/jpeg",
    "jpeg": "image/jpeg",
    "ico": "image/x-icon",
    "svg": "image/svg+xml",
    "txt": "text/plain",
    "md": "text/markdown",
    "pri": "application/vnd.ms-appx.pri",
    "dat": "application/octet-stream",
    "so": "application/octet-stream",
    "dylib": "application/octet-stream",
    "config": "application/xml",
    "manifest": "application/xml",
    "winmd": "application/octet-stream",
}

NO_COMPRESS_EXTS = {"png", "jpg", "jpeg", "zip", "gz", "xz", "bz2"}


@dataclass
class PackedEntry:
    arcname: str
    win_name: str
    uncompressed_size: int
    lfh_size: int
    blocks: list[tuple[str, int | None]]  # (base64_sha256, compressed_size_or_None)


def _zip_flags(arcname_bytes: bytes) -> int:
    try:
        arcname_bytes.decode("ascii")
        return 0x0000
    except UnicodeDecodeError:
        return 0x0800  # UTF-8


def _compress_payload_chunks(data: bytes, compress: bool) -> tuple[bytes, int, list[tuple[str, int | None]]]:
    crc = zlib.crc32(data) & 0xFFFFFFFF
    if len(data) == 0:
        return b"", crc, []

    if not compress:
        blocks: list[tuple[str, int | None]] = []
        for off in range(0, len(data), BLOCK_SIZE):
            chunk = data[off : off + BLOCK_SIZE]
            digest = base64.b64encode(hashlib.sha256(chunk).digest()).decode("ascii")
            blocks.append((digest, None))
        return data, crc, blocks

    comp = zlib.compressobj(6, zlib.DEFLATED, -15)
    out_parts: list[bytes] = []
    blocks = []
    total = len(data)
    for off in range(0, total, BLOCK_SIZE):
        chunk = data[off : off + BLOCK_SIZE]
        is_last = off + BLOCK_SIZE >= total
        digest = base64.b64encode(hashlib.sha256(chunk).digest()).decode("ascii")
        flush_mode = zlib.Z_FINISH if is_last else zlib.Z_FULL_FLUSH
        compressed_chunk = comp.compress(chunk) + comp.flush(flush_mode)
        out_parts.append(compressed_chunk)
        blocks.append((digest, len(compressed_chunk)))
    return b"".join(out_parts), crc, blocks


def pack_msix(source_dir: Path, output_path: Path, verify: bool = True) -> None:
    if not source_dir.is_dir():
        raise FileNotFoundError(f"Staging directory does not exist: {source_dir}")
    manifest_path = source_dir / "AppxManifest.xml"
    if not manifest_path.is_file():
        raise FileNotFoundError(f"AppxManifest.xml not found in {source_dir}")

    payload_files: list[Path] = []
    for p in sorted(source_dir.rglob("*"), key=lambda x: x.relative_to(source_dir).as_posix().lower()):
        if not p.is_file():
            continue
        rel = p.relative_to(source_dir).as_posix()
        if rel in ("AppxBlockMap.xml", "[Content_Types].xml", "AppxSignature.p7x"):
            continue
        payload_files.append(p)

    # First compute compressed payload & block map metadata
    packed_entries: list[PackedEntry] = []
    zip_records: list[tuple[str, bytes, int, int, int]] = []
    extensions_seen: set[str] = set()
    extensionless_paths: list[str] = []

    for p in payload_files:
        rel_posix = p.relative_to(source_dir).as_posix()
        win_name = rel_posix.replace("/", "\\")
        raw = p.read_bytes()
        ext = p.suffix.lstrip(".").lower()
        if ext:
            extensions_seen.add(ext)
        else:
            extensionless_paths.append("/" + rel_posix)

        should_compress = len(raw) > 0 and ext not in NO_COMPRESS_EXTS
        method = 8 if should_compress else 0
        payload_bytes, crc, blocks = _compress_payload_chunks(raw, should_compress)
        arc_bytes = rel_posix.encode("utf-8")
        lfh_size = 30 + len(arc_bytes)

        packed_entries.append(
            PackedEntry(
                arcname=rel_posix,
                win_name=win_name,
                uncompressed_size=len(raw),
                lfh_size=lfh_size,
                blocks=blocks,
            )
        )
        zip_records.append((rel_posix, payload_bytes, method, len(raw), crc))

    # Build AppxBlockMap.xml
    ET.register_namespace("", "http://schemas.microsoft.com/appx/2010/blockmap")
    bm_root = ET.Element(
        "{http://schemas.microsoft.com/appx/2010/blockmap}BlockMap",
        {"HashMethod": "http://www.w3.org/2001/04/xmlenc#sha256"},
    )
    for entry in packed_entries:
        file_el = ET.SubElement(
            bm_root,
            "{http://schemas.microsoft.com/appx/2010/blockmap}File",
            {
                "Name": entry.win_name,
                "Size": str(entry.uncompressed_size),
                "LfhSize": str(entry.lfh_size),
            },
        )
        for digest, comp_size in entry.blocks:
            attrs = {"Hash": digest}
            if comp_size is not None:
                attrs["Size"] = str(comp_size)
            ET.SubElement(file_el, "{http://schemas.microsoft.com/appx/2010/blockmap}Block", attrs)

    ET.indent(bm_root, space="  ")
    blockmap_bytes = ('<?xml version="1.0" encoding="utf-8"?>\n' + ET.tostring(bm_root, encoding="unicode") + "\n").encode("utf-8")
    extensions_seen.add("xml")

    # Build [Content_Types].xml
    ET.register_namespace("", "http://schemas.openxmlformats.org/package/2006/content-types")
    ct_root = ET.Element("{http://schemas.openxmlformats.org/package/2006/content-types}Types")
    for ext in sorted(extensions_seen):
        mime = CONTENT_TYPES_MAP.get(ext, "application/octet-stream")
        ET.SubElement(
            ct_root,
            "{http://schemas.openxmlformats.org/package/2006/content-types}Default",
            {"Extension": ext, "ContentType": mime},
        )
    for part in sorted(extensionless_paths):
        ET.SubElement(
            ct_root,
            "{http://schemas.openxmlformats.org/package/2006/content-types}Override",
            {"PartName": part, "ContentType": "application/octet-stream"},
        )
    ET.SubElement(
        ct_root,
        "{http://schemas.openxmlformats.org/package/2006/content-types}Override",
        {"PartName": "/AppxManifest.xml", "ContentType": "application/vnd.ms-appx.manifest+xml"},
    )
    ET.SubElement(
        ct_root,
        "{http://schemas.openxmlformats.org/package/2006/content-types}Override",
        {"PartName": "/AppxBlockMap.xml", "ContentType": "application/vnd.ms-appx.blockmap+xml"},
    )
    ET.indent(ct_root, space="  ")
    content_types_bytes = ('<?xml version="1.0" encoding="utf-8"?>\n' + ET.tostring(ct_root, encoding="unicode") + "\n").encode("utf-8")

    for meta_name, meta_bytes in (("AppxBlockMap.xml", blockmap_bytes), ("[Content_Types].xml", content_types_bytes)):
        comp_bytes, crc, _ = _compress_payload_chunks(meta_bytes, True)
        zip_records.append((meta_name, comp_bytes, 8, len(meta_bytes), crc))

    # Write ZIP manually with 64-bit ZIP64 support if needed and zero LFH extra field
    output_path.parent.mkdir(parents=True, exist_ok=True)
    cd_records: list[bytes] = []
    use_zip64_archive = False

    with output_path.open("wb") as fp:
        for arcname, data_bytes, method, uncomp_size, crc in zip_records:
            arc_bytes = arcname.encode("utf-8")
            flags = _zip_flags(arc_bytes)
            comp_size = len(data_bytes)
            offset = fp.tell()

            if comp_size >= 0xFFFFFFFF or uncomp_size >= 0xFFFFFFFF or offset >= 0xFFFFFFFF:
                use_zip64_archive = True
                raise ValueError(f"ZIP64 entry overflow not expected for {arcname}")

            # Local File Header (30 bytes + len(arc_bytes))
            lfh = struct.pack(
                "<IHHHHHIIIHH",
                0x04034B50,
                20,  # version needed (2.0)
                flags,
                method,
                FIXED_DOS_TIME,
                FIXED_DOS_DATE,
                crc,
                comp_size,
                uncomp_size,
                len(arc_bytes),
                0,  # extra length MUST be 0 to match LfhSize = 30 + len(arc_bytes)
            )
            fp.write(lfh)
            fp.write(arc_bytes)
            fp.write(data_bytes)

            cd_hdr = struct.pack(
                "<IHHHHHHIIIHHHHHII",
                0x02014B50,
                (3 << 8) | 20,  # version made by
                20,  # version needed
                flags,
                method,
                FIXED_DOS_TIME,
                FIXED_DOS_DATE,
                crc,
                comp_size,
                uncomp_size,
                len(arc_bytes),
                0,  # extra len
                0,  # comment len
                0,  # disk number start
                0,  # internal attrs
                0o100644 << 16,  # external attrs
                offset,
            )
            cd_records.append(cd_hdr + arc_bytes)

        cd_offset = fp.tell()
        for rec in cd_records:
            fp.write(rec)
        cd_size = fp.tell() - cd_offset

        if len(cd_records) >= 0xFFFF or cd_size >= 0xFFFFFFFF or cd_offset >= 0xFFFFFFFF or use_zip64_archive:
            raise ValueError("Archive exceeds standard ZIP limits")

        eocd = struct.pack(
            "<IHHHHIIH",
            0x06054B50,
            0,
            0,
            len(cd_records),
            len(cd_records),
            cd_size,
            cd_offset,
            0,
        )
        fp.write(eocd)

    print(f"Packed {len(packed_entries)} payload files into {output_path} ({output_path.stat().st_size} bytes)")
    if verify:
        verify_msix(output_path)


def verify_msix(msix_path: Path) -> None:
    if not msix_path.is_file():
        raise FileNotFoundError(f"MSIX package not found: {msix_path}")

    with zipfile.ZipFile(msix_path, "r") as zf:
        bad = zf.testzip()
        if bad is not None:
            raise AssertionError(f"ZIP CRC verification failed at entry: {bad}")

        names = set(zf.namelist())
        for req in ("AppxManifest.xml", "AppxBlockMap.xml", "[Content_Types].xml"):
            if req not in names:
                raise AssertionError(f"Missing required MSIX metadata entry: {req}")

        manifest_root = ET.fromstring(zf.read("AppxManifest.xml"))
        blockmap_root = ET.fromstring(zf.read("AppxBlockMap.xml"))
        ct_root = ET.fromstring(zf.read("[Content_Types].xml"))

        # Check manifest references exist in ZIP
        ns_uap = "{http://schemas.microsoft.com/appx/manifest/uap/windows10}"
        ns_appx = "{http://schemas.microsoft.com/appx/manifest/foundation/windows10}"
        referenced: list[str] = []
        logo_el = manifest_root.find(f".//{ns_appx}Properties/{ns_appx}Logo")
        if logo_el is not None and logo_el.text:
            referenced.append(logo_el.text.replace("\\", "/"))
        for app_el in manifest_root.findall(f".//{ns_appx}Application"):
            exe = app_el.attrib.get("Executable")
            if exe:
                referenced.append(exe.replace("\\", "/"))
        for vis_el in manifest_root.findall(f".//{ns_uap}VisualElements"):
            for attr in ("Square150x150Logo", "Square44x44Logo"):
                if attr in vis_el.attrib:
                    referenced.append(vis_el.attrib[attr].replace("\\", "/"))
        for tile_el in manifest_root.findall(f".//{ns_uap}DefaultTile"):
            for attr in ("Wide310x150Logo", "Square71x71Logo", "Square310x310Logo"):
                if attr in tile_el.attrib:
                    referenced.append(tile_el.attrib[attr].replace("\\", "/"))
        for splash_el in manifest_root.findall(f".//{ns_uap}SplashScreen"):
            if "Image" in splash_el.attrib:
                referenced.append(splash_el.attrib["Image"].replace("\\", "/"))

        for ref in referenced:
            if ref not in names:
                raise AssertionError(f"Manifest-referenced asset missing from MSIX: {ref}")

        # Verify [Content_Types].xml covers every ZIP entry
        ns_ct = "{http://schemas.openxmlformats.org/package/2006/content-types}"
        default_exts = {
            el.attrib["Extension"].lower()
            for el in ct_root.findall(f"{ns_ct}Default")
            if "Extension" in el.attrib
        }
        override_parts = {
            el.attrib["PartName"]
            for el in ct_root.findall(f"{ns_ct}Override")
            if "PartName" in el.attrib
        }
        for name in names:
            part = "/" + name
            ext = Path(name).suffix.lstrip(".").lower()
            if part not in override_parts and (not ext or ext not in default_exts):
                raise AssertionError(f"Archive entry not covered by [Content_Types].xml: {name}")

        # Verify AppxBlockMap.xml against raw ZIP Local File Headers & independent block inflation
        ns_bm = "{http://schemas.microsoft.com/appx/2010/blockmap}"
        bm_files = blockmap_root.findall(f"{ns_bm}File")
        bm_names: set[str] = set()

        with msix_path.open("rb") as raw_fp:
            for file_el in bm_files:
                win_name = file_el.attrib["Name"]
                arcname = win_name.replace("\\", "/")
                bm_names.add(arcname)
                expected_size = int(file_el.attrib["Size"])
                expected_lfh_size = int(file_el.attrib["LfhSize"])

                zinfo = zf.getinfo(arcname)
                if zinfo.file_size != expected_size:
                    raise AssertionError(f"Size mismatch for {arcname}: zip={zinfo.file_size}, blockmap={expected_size}")

                raw_fp.seek(zinfo.header_offset)
                lfh_hdr = raw_fp.read(30)
                sig, _, flags, method, _, _, _, comp_sz, uncomp_sz, fname_len, extra_len = struct.unpack("<IHHHHHIIIHH", lfh_hdr)
                if sig != 0x04034B50:
                    raise AssertionError(f"Bad LFH signature for {arcname}")
                if not (flags & 0x0008):
                    if comp_sz != 0xFFFFFFFF and comp_sz != zinfo.compress_size:
                        raise AssertionError(f"Compressed size mismatch in LFH for {arcname}: lfh={comp_sz}, cd={zinfo.compress_size}")
                    if uncomp_sz != 0xFFFFFFFF and uncomp_sz != zinfo.file_size:
                        raise AssertionError(f"Uncompressed size mismatch in LFH for {arcname}: lfh={uncomp_sz}, cd={zinfo.file_size}")
                actual_comp_sz = zinfo.compress_size
                actual_lfh_size = 30 + fname_len + extra_len
                if actual_lfh_size != expected_lfh_size:
                    raise AssertionError(f"LfhSize mismatch for {arcname}: actual={actual_lfh_size}, blockmap={expected_lfh_size}")

                data_offset = zinfo.header_offset + actual_lfh_size
                raw_fp.seek(data_offset)
                compressed_stream = raw_fp.read(actual_comp_sz)

                blocks = file_el.findall(f"{ns_bm}Block")
                if expected_size == 0:
                    if blocks:
                        raise AssertionError(f"Empty file {arcname} should have 0 blocks")
                    continue

                cursor = 0
                reconstructed_len = 0
                for idx, blk in enumerate(blocks):
                    expected_hash = blk.attrib["Hash"]
                    blk_comp_size_attr = blk.attrib.get("Size")

                    if method == 0:
                        if blk_comp_size_attr is not None:
                            raise AssertionError(f"Stored file {arcname} block {idx} should not specify Size")
                        chunk_raw = compressed_stream[cursor : cursor + BLOCK_SIZE]
                        cursor += len(chunk_raw)
                    elif method == 8:
                        if blk_comp_size_attr is None:
                            raise AssertionError(f"Deflated file {arcname} block {idx} missing compressed Size")
                        csize = int(blk_comp_size_attr)
                        cslice = compressed_stream[cursor : cursor + csize]
                        if len(cslice) != csize:
                            raise AssertionError(f"Truncated block {idx} in {arcname}")
                        cursor += csize
                        # Every block must decompress cleanly with a fresh raw deflate stream (Z_FULL_FLUSH boundary)
                        chunk_raw = zlib.decompressobj(-15).decompress(cslice)
                    else:
                        raise AssertionError(f"Unsupported compression method {method} in {arcname}")

                    actual_hash = base64.b64encode(hashlib.sha256(chunk_raw).digest()).decode("ascii")
                    if actual_hash != expected_hash:
                        raise AssertionError(f"SHA-256 mismatch for {arcname} block {idx}")
                    reconstructed_len += len(chunk_raw)

                if method == 8 and cursor < actual_comp_sz:
                    # makeappx.exe flushes every block with Z_FULL_FLUSH and appends a final empty Z_FINISH block (e.g. 0x03 0x00)
                    trailing = compressed_stream[cursor:]
                    tail_dec = zlib.decompressobj(-15)
                    if tail_dec.decompress(trailing) == b"" and tail_dec.eof and tail_dec.unused_data == b"":
                        cursor = actual_comp_sz

                if cursor != actual_comp_sz or reconstructed_len != expected_size:
                    raise AssertionError(
                        f"Stream boundary mismatch for {arcname}: cursor={cursor}/{actual_comp_sz}, inflated={reconstructed_len}/{expected_size}"
                    )

        expected_payload = names - {"AppxBlockMap.xml", "[Content_Types].xml", "AppxSignature.p7x"}
        if bm_names != expected_payload:
            missing = expected_payload - bm_names
            extra = bm_names - expected_payload
            raise AssertionError(f"BlockMap file set mismatch: missing={missing}, extra={extra}")

    print(f"Verified MSIX package OK: {msix_path} ({len(bm_files)} block-mapped files, {len(referenced)} manifest refs)")


def main() -> int:
    parser = argparse.ArgumentParser(description="Cross-platform MSIX packager and verifier")
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_pack = sub.add_parser("pack", help="Pack staging directory into an MSIX archive")
    p_pack.add_argument("--source", required=True, type=Path, help="Staging directory containing AppxManifest.xml")
    p_pack.add_argument("--output", required=True, type=Path, help="Output .msix file path")
    p_pack.add_argument("--verify", action="store_true", help="Verify generated MSIX immediately")

    p_ver = sub.add_parser("verify", help="Verify an existing MSIX archive")
    p_ver.add_argument("msix", type=Path, help="Path to .msix file")

    args = parser.parse_args()
    if args.cmd == "pack":
        pack_msix(args.source, args.output, verify=args.verify)
    elif args.cmd == "verify":
        verify_msix(args.msix)
    return 0


if __name__ == "__main__":
    sys.exit(main())
