"""The battle royale's test pictures (development): Electrode.

In the game they come from the player's own ROM; for the test drive they're made once from a pokeemerald-expansion
checkout. Nothing here is kept in the repository.

    python viewer/royale_pictures.py <pokeemerald-expansion> <pictures folder>

Writes electrode.png (the first frame of Expansion's follower sprite) and electrode-icon.png (its party menu icon, cut to its
16 x 16 picture).
"""

import sys
from pathlib import Path

from PIL import Image


def palette(path: Path) -> list[tuple[int, int, int]]:
    lines = path.read_text().splitlines()[3:]
    return [tuple(int(v) for v in line.split()) for line in lines if line.strip()]


def with_palette(png: Path, pal: Path) -> Image.Image:
    img = Image.open(png)
    colours = palette(pal)
    img.putpalette([c for rgb in colours for c in rgb] + [0] * (768 - 3 * len(colours)))
    indices = img.copy()
    out = img.convert("RGBA")
    px, idx = out.load(), indices.load()
    for y in range(out.height):
        for x in range(out.width):
            if idx[x, y] == 0:
                px[x, y] = (0, 0, 0, 0)
    return out


def main() -> None:
    decomp, out = Path(sys.argv[1]), Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    mon = decomp / "graphics/pokemon/electrode"
    with_palette(mon / "overworld.png", mon / "overworld_normal.pal").crop((0, 0, 32, 32)).save(out / "electrode.png")
    # The party menu icon: Electrode's uses the icons' first palette (iconPalIndex 0 in its species info)
    icon = with_palette(mon / "icon.png", decomp / "graphics/pokemon/icon_palettes/pal0.pal")
    icon.crop((8, 12, 24, 28)).save(out / "electrode-icon.png")
    print(f"pictures in {out}")


if __name__ == "__main__":
    main()
