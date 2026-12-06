"""Places the race's rings along a line driven in the test drive.

The test drive records the boat's path with COURSE_RECORD set. This smooths that path, puts a ring every 12 blocks
along it, facing along the line, and moves each ring a little along or to the side until both its posts stand in water
and nothing stands above the sea in its way in or out. A ring that finds no such spot stays on the line and is
reported. A ring closer than MIN_APART to the one before it (where the line turns back on itself) is left out. It
writes the rings (src/CourseBuilder/rings.json) and, optionally, a map of the line and the rings to check them by
(the map needs Pillow).

usage: python rings_from_line.py <line.csv> <course output folder> <course-maps.json> <rings.json> [map.png]
"""

import csv
import json
import math
import struct
import sys
from pathlib import Path

BLOCK = 16  # course units in a block
SPACING = 12  # blocks between rings, along the smoothed line
HALF = 34  # half a ring's width: the kit's gate (6.2 wide) at the viewer's scale of 11
ABOVE = 2.0  # course units over the sea that count as standing above it (the sea is at 0.05)
MIN_APART = 72  # course units: twice the distance a ring counts from in the viewer (RingReach)
SOLID = ("rock", "boulder", "Tree", "stump", "log", "ship", "boat")  # scenery a boat can't pass through


def load_water(folder):
    data = (folder / "water.bin").read_bytes()
    gx, gy, gw, gh = struct.unpack("<4I", data[:16])
    return gx, gy, gw, gh, data[16:]


def is_water(water, x, z):
    gx, gy, gw, gh, grid = water
    bx, by = int(x // BLOCK) - gx, int(z // BLOCK) - gy
    return 0 <= bx < gw and 0 <= by < gh and grid[by * gw + bx] == 1


def obstacles(folder, maps):
    """The blocks where something stands above the sea: the course's own blocks and the solid scenery."""
    blocked = set()
    for name, at in maps.items():
        manifest = folder / f"{name}.json"
        if not manifest.exists():
            continue
        ox, oz = at[0] * BLOCK, at[1] * BLOCK
        for item in json.loads(manifest.read_text()):
            if "mesh" in item and item.get("layer") not in ("water", "plants"):
                data = (folder / item["mesh"]).read_bytes()
                count = struct.unpack("<i", data[:4])[0]
                stride = int(item["stride"])
                floats = struct.unpack(f"<{count * stride}f", data[8 : 8 + count * stride * 4])
                for k in range(count):
                    x, y, z = floats[k * stride : k * stride + 3]
                    if y > ABOVE:
                        # A vertex sits on block corners: mark the blocks on both sides of it
                        for dx in (-0.5, 0.5):
                            for dz in (-0.5, 0.5):
                                blocked.add((int((ox + x) // BLOCK + dx), int((oz + z) // BLOCK + dz)))
            elif "scenery" in item and any(s in item["scenery"] for s in SOLID):
                for p in item["places"]:
                    blocked.add((int((ox + p[0]) // BLOCK), int((oz + p[2]) // BLOCK)))
    return blocked


def resample(points, step):
    """The line through the points, as points `step` apart."""
    out = [points[0]]
    left = step
    for a, b in zip(points, points[1:]):
        seg = math.dist(a, b)
        pos = 0.0
        while seg - pos >= left:
            pos += left
            t = pos / seg
            out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
            left = step
        left -= seg - pos
    return out


def smooth(points, water, radius=6, passes=6):
    """A moving average, never pulling a point onto land."""
    for _ in range(passes):
        new = [points[0]]
        for i in range(1, len(points) - 1):
            lo, hi = max(0, i - radius), min(len(points), i + radius + 1)
            x = sum(p[0] for p in points[lo:hi]) / (hi - lo)
            z = sum(p[1] for p in points[lo:hi]) / (hi - lo)
            clear = all(is_water(water, x + dx, z + dz) for dx in (-10, 0, 10) for dz in (-10, 0, 10))
            new.append((x, z) if clear else points[i])
        new.append(points[-1])
        points = new
    return points


def heading(line, j):
    (x0, z0), (x1, z1) = line[j - 1], line[j + 1]
    return math.degrees(math.atan2(x1 - x0, -(z1 - z0))) % 360


def place_rings(line, water, blocked):
    """A ring every SPACING blocks; returns the rings and the ones that found no clear spot."""

    def open_at(x, z):
        return is_water(water, x, z) and (int(x // BLOCK), int(z // BLOCK)) not in blocked

    def fits(cx, cz, px, pz, reach):
        # Both posts and the opening in water, and a clear way in and out: the opening's width, `reach` before and after
        if not all(open_at(cx + px * t, cz + pz * t) for t in (-HALF, -HALF / 2, 0, HALF / 2, HALF)):
            return False
        inner = HALF - 10
        return all(
            open_at(cx + px * t - pz * f, cz + pz * t + px * f)
            for t in (-inner, -inner / 2, 0, inner / 2, inner)
            for f in range(-reach, reach + 1, 8)
        )

    def place(i, reach):
        # The spot, then a little further along or back, then a step to either side
        for di in (0, 1, -1, 2, -2, 3, -3, 4, -4):
            j = min(max(i + di, 1), len(line) - 2)
            h = heading(line, j)
            px, pz = math.cos(math.radians(h)), math.sin(math.radians(h))
            for side in (0, 8, -8, 16, -16, 24, -24, 32, -32, 40, -40):
                cx, cz = line[j][0] + px * side, line[j][1] + pz * side
                if fits(cx, cz, px, pz, reach):
                    return cx, cz, h
        return None

    rings, stuck = [], []
    for i in range(SPACING, len(line) - 1, SPACING):
        # 4 blocks clear before and after; failing that, 3, then 2
        best = next((b for reach in (64, 48, 32) if (b := place(i, reach))), None)
        if best is None:
            stuck.append(len(rings) + 1)
            best = (line[i][0], line[i][1], heading(line, i))
        ring = {"x": round(best[0], 1), "z": round(best[1], 1), "heading": round(best[2], 1)}
        if rings and math.dist((ring["x"], ring["z"]), (rings[-1]["x"], rings[-1]["z"])) < MIN_APART:
            if stuck and stuck[-1] == len(rings) + 1:
                stuck.pop()
            continue
        rings.append(ring)
    return rings, stuck


def draw(path, raw, line, rings, water, blocked):
    """The water (blue), what stands above it (brown), the drive (white), the smoothed line (red) and the rings."""
    from PIL import Image, ImageDraw

    gx, gy, gw, gh, grid = water
    xs, zs = [p[0] / BLOCK for p in raw], [p[1] / BLOCK for p in raw]
    x0, x1, z0, z1 = int(min(xs)) - 20, int(max(xs)) + 20, int(min(zs)) - 20, int(max(zs)) + 20
    s = 4
    img = Image.new("RGB", ((x1 - x0) * s, (z1 - z0) * s), (196, 170, 140))
    paint = ImageDraw.Draw(img)
    for by in range(z0, z1):
        for bx in range(x0, x1):
            i, j = bx - gx, by - gy
            if 0 <= i < gw and 0 <= j < gh and grid[j * gw + i] == 1:
                colour = (120, 80, 60) if (bx, by) in blocked else (90, 140, 220)
                paint.rectangle([(bx - x0) * s, (by - z0) * s, (bx - x0 + 1) * s - 1, (by - z0 + 1) * s - 1], colour)

    def at(p):
        return (p[0] / BLOCK - x0) * s, (p[1] / BLOCK - z0) * s

    paint.line([at(p) for p in raw], fill=(255, 255, 255), width=1)
    paint.line([at(p) for p in line], fill=(255, 60, 60), width=2)
    for r in rings:
        cx, cy = at((r["x"], r["z"]))
        ux, uy = math.cos(math.radians(r["heading"])) * 10, math.sin(math.radians(r["heading"])) * 10
        paint.line([(cx - ux, cy - uy), (cx + ux, cy + uy)], fill=(255, 220, 0), width=3)
    sx, sz = at(raw[0])
    paint.ellipse([sx - 6, sz - 6, sx + 6, sz + 6], outline=(0, 200, 0), width=3)
    img.save(path)


def main() -> int:
    if len(sys.argv) not in (5, 6):
        print(__doc__)
        return 2
    drive, folder, maps, out = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3]), Path(sys.argv[4])
    with drive.open() as f:
        raw = [(float(r["x"]), float(r["z"])) for r in csv.DictReader(f)]
    # Leave out the stops: keep only points that moved
    moving = [raw[0]]
    for p in raw[1:]:
        if math.dist(p, moving[-1]) > 4:
            moving.append(p)
    water = load_water(folder)
    blocked = obstacles(folder, json.loads(maps.read_text()))
    line = resample(smooth(resample(moving, BLOCK), water), BLOCK)
    rings, stuck = place_rings(line, water, blocked)
    out.write_text(json.dumps(rings, indent=1) + "\n")
    print(f"wrote {out}: {len(rings)} rings")
    if stuck:
        print(f"rings with no clear spot (left on the line): {stuck}")
    if len(sys.argv) == 6:
        draw(Path(sys.argv[5]), raw, line, rings, water, blocked)
    return 0


if __name__ == "__main__":
    sys.exit(main())
