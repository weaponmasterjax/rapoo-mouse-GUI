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


def render_master_png(size: int = 512) -> Image.Image:
    """Rasterize the SVG via ImageMagick if available, else render a matching 4x supersampled icon."""
    magick = shutil.which("magick") or shutil.which("convert")
    if magick and SVG_PATH.exists():
        tmp_png = ROOT / "packaging" / "assets" / ".master-512.png"
        try:
            subprocess.run(
                [magick, "-background", "none", "-density", "384", str(SVG_PATH), "-resize", f"{size}x{size}", str(tmp_png)],
                check=True,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
            with Image.open(tmp_png) as img:
                return img.convert("RGBA")
        finally:
            tmp_png.unlink(missing_ok=True)

    # Pure Pillow fallback matching the exact SVG silhouette and palette
    s = size
    im = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(im)
    pad = int(s * 0.0625)
    draw.rounded_rectangle([pad, pad, s - pad, s - pad], radius=int(s * 0.2), fill=(24, 34, 52, 255), outline=(59, 78, 110, 255), width=max(2, s // 64))
    draw.rounded_rectangle([int(s * 0.265), int(s * 0.165), int(s * 0.735), int(s * 0.835)], radius=int(s * 0.22), fill=(44, 58, 84, 255), outline=(76, 194, 255, 255), width=max(2, s // 64))
    draw.rounded_rectangle([int(s * 0.468), int(s * 0.26), int(s * 0.532), int(s * 0.395)], radius=int(s * 0.03), fill=(76, 194, 255, 255))
    return im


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

    # 1. Linux hicolor PNG icons
    for px in (32, 48, 64, 128, 256):
        out_dir = HICOLOR_DIR / f"{px}x{px}"
        out_dir.mkdir(parents=True, exist_ok=True)
        master.resize((px, px), Image.Resampling.LANCZOS).save(out_dir / "rapoo-legacy-config.png", format="PNG")

    # 2. Windows multi-resolution app-icon.ico
    APP_ICO_PATH.parent.mkdir(parents=True, exist_ok=True)
    ico_sizes = [(16, 16), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
    master.save(APP_ICO_PATH, format="ICO", sizes=ico_sizes)

    # 3. Windows MSIX visual assets
    WIN_ASSETS_DIR.mkdir(parents=True, exist_ok=True)
    tile_specs = {
        "StoreLogo.png": (50, 50, 0.86, (0, 0, 0, 0)),
        "Square44x44Logo.png": (44, 44, 0.88, (0, 0, 0, 0)),
        "SmallTile.png": (71, 71, 0.76, (0, 0, 0, 0)),
        "Square150x150Logo.png": (150, 150, 0.68, (0, 0, 0, 0)),
        "Wide310x150Logo.png": (310, 150, 0.68, (0, 0, 0, 0)),
        "LargeTile.png": (310, 310, 0.68, (0, 0, 0, 0)),
        "SplashScreen.png": (620, 300, 0.56, (15, 23, 42, 255)),
    }
    for name, (w, h, ratio, bg) in tile_specs.items():
        make_centered_canvas(master, w, h, ratio, bg).save(WIN_ASSETS_DIR / name, format="PNG")

    print(f"Generated hicolor icons, {APP_ICO_PATH}, and {len(tile_specs)} MSIX tile PNGs.")


if __name__ == "__main__":
    main()
