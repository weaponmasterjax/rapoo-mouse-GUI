#!/usr/bin/env python3
"""Generate PNG, ICO, and Windows MSIX visual assets for Rapoo Legacy Configurator."""

from __future__ import annotations

import shutil
import subprocess
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
SVG_PATH = ROOT / "packaging" / "assets" / "rapoo-legacy-config.svg"
HICOLOR_DIR = ROOT / "packaging" / "assets" / "hicolor"
WIN_ASSETS_DIR = ROOT / "packaging" / "windows" / "Assets"
APP_ICO_PATH = ROOT / "src" / "RapooConfig.App" / "Assets" / "app-icon.ico"
APP_PNG_PATH = ROOT / "src" / "RapooConfig.App" / "Assets" / "app-icon.png"


def _render_via_gdk_pixbuf(size: int) -> Image.Image | None:
    """Rasterize SVG cleanly using GTK/GdkPixbuf (librsvg) when available."""
    try:
        import gi

        gi.require_version("GdkPixbuf", "2.0")
        from gi.repository import GdkPixbuf  # type: ignore

        tmp_png = ROOT / "packaging" / "assets" / ".master-gdk.png"
        try:
            pixbuf = GdkPixbuf.Pixbuf.new_from_file_at_size(str(SVG_PATH), size, size)
            pixbuf.savev(str(tmp_png), "png", [], [])
            with Image.open(tmp_png) as img:
                return img.convert("RGBA")
        finally:
            tmp_png.unlink(missing_ok=True)
    except Exception:
        return None


def _render_via_rsvg_or_inkscape(size: int) -> Image.Image | None:
    """Rasterize SVG via rsvg-convert or inkscape (avoiding buggy ImageMagick MSVG)."""
    rsvg = shutil.which("rsvg-convert")
    if rsvg:
        tmp_png = ROOT / "packaging" / "assets" / ".master-rsvg.png"
        try:
            subprocess.run(
                [rsvg, "-w", str(size), "-h", str(size), str(SVG_PATH), "-o", str(tmp_png)],
                check=True,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
            with Image.open(tmp_png) as img:
                return img.convert("RGBA")
        finally:
            tmp_png.unlink(missing_ok=True)

    inkscape = shutil.which("inkscape")
    if inkscape:
        tmp_png = ROOT / "packaging" / "assets" / ".master-inkscape.png"
        try:
            subprocess.run(
                [inkscape, str(SVG_PATH), "--export-type=png", f"--export-width={size}", f"--export-height={size}", f"--export-filename={tmp_png}"],
                check=True,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
            with Image.open(tmp_png) as img:
                return img.convert("RGBA")
        finally:
            tmp_png.unlink(missing_ok=True)

    return None


def render_master_png(size: int = 512) -> Image.Image:
    """Rasterize the SVG cleanly via librsvg/GdkPixbuf/rsvg-convert/inkscape, else supersampled Pillow."""
    if SVG_PATH.exists():
        for renderer in (_render_via_rsvg_or_inkscape, _render_via_gdk_pixbuf):
            rendered = renderer(size)
            if rendered is not None:
                return rendered

    # Pure Pillow fallback matching the high-contrast mouse + gear badge
    s = size * 2
    im = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(im)
    pad = int(s * 0.047)
    draw.rounded_rectangle(
        [pad, pad, s - pad, s - pad],
        radius=int(s * 0.20),
        fill=(19, 34, 58, 255),
        outline=(56, 189, 248, 255),
        width=max(4, s // 56),
    )
    draw.rounded_rectangle(
        [int(s * 0.24), int(s * 0.13), int(s * 0.73), int(s * 0.87)],
        radius=int(s * 0.23),
        fill=(241, 245, 249, 255),
        outline=(11, 19, 36, 255),
        width=max(4, s // 56),
    )
    draw.rounded_rectangle(
        [int(s * 0.45), int(s * 0.23), int(s * 0.52), int(s * 0.37)],
        radius=int(s * 0.03),
        fill=(56, 189, 248, 255),
    )
    return im.resize((size, size), Image.Resampling.LANCZOS)


def make_centered_canvas(master: Image.Image, width: int, height: int, scale_ratio: float = 0.72, bg=(0, 0, 0, 0)) -> Image.Image:
    canvas = Image.new("RGBA", (width, height), bg)
    icon_dim = max(16, int(min(width, height) * scale_ratio))
    resized = master.resize((icon_dim, icon_dim), Image.Resampling.LANCZOS)
    x = (width - icon_dim) // 2
    y = (height - icon_dim) // 2
    canvas.alpha_composite(resized, (x, y))
    return canvas


def main() -> None:
    master = render_master_png(512)

    # 1. Linux hicolor PNG icons (render small sizes directly from SVG when possible for crisp hinting)
    hicolor_sizes = (16, 24, 32, 48, 64, 128, 256, 512)
    for px in hicolor_sizes:
        out_dir = HICOLOR_DIR / f"{px}x{px}"
        out_dir.mkdir(parents=True, exist_ok=True)
        sized = render_master_png(px) if px <= 128 else master.resize((px, px), Image.Resampling.LANCZOS)
        sized.save(out_dir / "rapoo-legacy-config.png", format="PNG")

    # 2. Avalonia window & tray icon PNG
    APP_PNG_PATH.parent.mkdir(parents=True, exist_ok=True)
    master.resize((256, 256), Image.Resampling.LANCZOS).save(APP_PNG_PATH, format="PNG")

    # 3. Windows multi-resolution app-icon.ico
    APP_ICO_PATH.parent.mkdir(parents=True, exist_ok=True)
    ico_sizes = [(16, 16), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
    master.save(APP_ICO_PATH, format="ICO", sizes=ico_sizes)

    # 4. Windows MSIX visual assets
    WIN_ASSETS_DIR.mkdir(parents=True, exist_ok=True)
    tile_specs = {
        "StoreLogo.png": (50, 50, 0.86, (0, 0, 0, 0)),
        "Square44x44Logo.png": (44, 44, 0.88, (0, 0, 0, 0)),
        "SmallTile.png": (71, 71, 0.76, (0, 0, 0, 0)),
        "Square150x150Logo.png": (150, 150, 0.68, (0, 0, 0, 0)),
        "Wide310x150Logo.png": (310, 150, 0.68, (0, 0, 0, 0)),
        "LargeTile.png": (310, 310, 0.68, (0, 0, 0, 0)),
        "SplashScreen.png": (620, 300, 0.56, (11, 19, 36, 255)),
    }
    for name, (w, h, ratio, bg) in tile_specs.items():
        make_centered_canvas(master, w, h, ratio, bg).save(WIN_ASSETS_DIR / name, format="PNG")

    print(f"Generated {len(hicolor_sizes)} hicolor icons, {APP_PNG_PATH}, {APP_ICO_PATH}, and {len(tile_specs)} MSIX tile PNGs.")


if __name__ == "__main__":
    main()
