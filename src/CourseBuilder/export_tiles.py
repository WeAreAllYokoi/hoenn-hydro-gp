"""Write the tile cache the course builder's development source reads (GameData.cs, DecompGameData).

Each tileset picture of a pokeemerald-expansion checkout (data/tilesets/<kind>/<name>/tiles.png, an indexed PNG)
becomes <cache folder>/<kind>-<name>.tiles: int32 width, int32 height, then one byte per pixel, its 4-bit colour index.
The cache is game data: keep it on your own machine.

usage: python export_tiles.py <pokeemerald-expansion> <cache folder>   (needs Pillow)
"""

import struct
import sys
from pathlib import Path

from PIL import Image


def main(decomp: Path, cache: Path) -> None:
    cache.mkdir(parents=True, exist_ok=True)
    for kind in ("primary", "secondary"):
        for folder in sorted((decomp / "data" / "tilesets" / kind).iterdir()):
            picture = folder / "tiles.png"
            if not picture.is_file():
                continue
            with Image.open(picture) as image:
                indexed = image if image.mode == "P" else image.convert("P")
                width, height = indexed.size
                pixels = bytes(v & 15 for v in indexed.tobytes())
            (cache / f"{kind}-{folder.name}.tiles").write_bytes(struct.pack("<ii", width, height) + pixels)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(Path(sys.argv[1]), Path(sys.argv[2]))
