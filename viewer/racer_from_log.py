"""Writes racer.png for the test drive from the race mod's log.

With WATER_RACE_TEST set, L in the overworld logs the racer's picture, which the mod reads from the player's game
("Racer picture WxH: <base64 RGBA>"). This finds the last such line in a host log and writes it as a PNG into the
course's output folder, where the viewer draws it. The picture comes from the player's game: keep it on the PC.

usage: python racer_from_log.py <host log> <course output folder>
"""

import base64
import re
import sys
from pathlib import Path

from PIL import Image

LINE = re.compile(r"Racer picture (\d+)x(\d+): ([A-Za-z0-9+/=]+)")


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    log, folder = Path(sys.argv[1]), Path(sys.argv[2])
    found = LINE.findall(log.read_text(encoding="utf-8", errors="replace"))
    if not found:
        print(f"{log} has no racer picture: press L in the overworld with WATER_RACE_TEST set")
        return 1
    width, height, data = found[-1]
    picture = Image.frombytes("RGBA", (int(width), int(height)), base64.b64decode(data))
    picture.save(folder / "racer.png")
    print(f"wrote {folder / 'racer.png'} ({width} x {height})")
    return 0


if __name__ == "__main__":
    sys.exit(main())
