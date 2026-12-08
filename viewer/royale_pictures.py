"""The race's and the battle royale's test pictures (development): Electrode, the thrown Poké Ball, the HUD's letters, and
the player surfing seen from each side and diving.

In the game they come from the player's own ROM; for the test drive they're made once from a pokeemerald-expansion
checkout. Nothing here is kept in the repository.

    python viewer/royale_pictures.py <pokeemerald-expansion> <pictures folder>

Writes electrode.png (the first frame of Expansion's follower sprite), electrode-icon.png (its party menu icon, cut to its
16 x 16 picture), ball.png (the thrown ball's three frames) and
royale-font.png with royale-font.json (Emerald's normal font: each letter's cell and width, white with a dark shadow),
surf-front.png, surf-left.png and surf-right.png (Brendan surfing, facing the camera and each side, on the surf blob, put
together as the overworld puts them: the blob's 32 x 32 with the rider's 8 pixels above it) and diver.png (Brendan
underwater, from behind). The race's back picture is racer.png, from the player's own game.
"""

import json
import re
import sys
from pathlib import Path

from PIL import Image

LETTERS = "0123456789:/ dhnrstHPBLeavGO!"


def palette(path: Path) -> list[tuple[int, int, int]]:
    lines = path.read_text().splitlines()[3:]
    return [tuple(int(v) for v in line.split()) for line in lines if line.strip()]


def with_palette(png: Path, pal: Path | None) -> Image.Image:
    img = Image.open(png)
    if pal is not None:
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


def surfing(decomp: Path, out: Path) -> None:
    pals = decomp / "graphics/object_events/palettes"
    people = decomp / "graphics/object_events/pics/people/brendan"
    rider = with_palette(people / "surfing.png", pals / "brendan.pal")
    # The surf blob in the player's palette, as the game draws it in racer.png
    blob = with_palette(decomp / "graphics/field_effects/pics/surf_blob.png", pals / "brendan.pal")
    # Frames: the rider's 0 south, 2 north, 4 west; the blob's 0 south, 1 north, 2 west
    for name, r, b in [("front", 0, 0), ("left", 4, 2)]:
        pic = Image.new("RGBA", (32, 40))
        pic.alpha_composite(blob.crop((32 * b, 0, 32 * b + 32, 32)), (0, 8))
        pic.alpha_composite(rider.crop((32 * r, 0, 32 * r + 32, 32)), (0, 0))
        pic = pic.crop(pic.getbbox())
        pic.save(out / f"surf-{name}.png")
        if name == "left":
            pic.transpose(Image.Transpose.FLIP_LEFT_RIGHT).save(out / "surf-right.png")
    diver = with_palette(people / "underwater.png", pals / "player_underwater.pal").crop((32, 0, 64, 32))
    diver.crop(diver.getbbox()).save(out / "diver.png")


def font(decomp: Path, out: Path) -> None:
    src = (decomp / "src/fonts.c").read_text()
    body = src[src.index("gFontNormalLatinGlyphWidths[] = {") :]
    widths = [int(v) for v in re.findall(r"\d+", body[body.index("{") : body.index("}")])]
    codes: dict[str, int] = {}
    for line in (decomp / "charmap.txt").read_text(encoding="utf-8").splitlines():
        m = re.match(r"'(.)'\s*=\s*([0-9A-F]{2})\s*$", line.strip())
        if m and m.group(1) not in codes:
            codes[m.group(1)] = int(m.group(2), 16)
    codes[" "] = 0
    sheet = Image.open(decomp / "graphics/fonts/latin_normal.png")
    img = Image.new("RGBA", sheet.size)
    src_px, px = sheet.load(), img.load()
    for y in range(sheet.height):
        for x in range(sheet.width):
            v = src_px[x, y]
            if v == 1:
                px[x, y] = (255, 255, 255, 255)
            elif v == 2:
                px[x, y] = (56, 56, 56, 255)
    img.save(out / "royale-font.png")
    glyphs = {c: [codes[c], widths[codes[c]]] for c in LETTERS}
    (out / "royale-font.json").write_text(json.dumps(glyphs))


def main() -> None:
    decomp, out = Path(sys.argv[1]), Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    mon = decomp / "graphics/pokemon/electrode"
    with_palette(mon / "overworld.png", mon / "overworld_normal.pal").crop((0, 0, 32, 32)).save(out / "electrode.png")
    # The party menu icon: Electrode's uses the icons' first palette (iconPalIndex 0 in its species info)
    icon = with_palette(mon / "icon.png", decomp / "graphics/pokemon/icon_palettes/pal0.pal")
    icon.crop((8, 12, 24, 28)).save(out / "electrode-icon.png")
    with_palette(decomp / "graphics/balls/poke.png", None).save(out / "ball.png")
    font(decomp, out)
    surfing(decomp, out)
    print(f"pictures in {out}")


if __name__ == "__main__":
    main()
