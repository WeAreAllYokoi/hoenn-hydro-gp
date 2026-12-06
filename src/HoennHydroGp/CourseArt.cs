// The race's floor: Emerald's own map around the racer, read from the player's game when a race starts, so the mod carries none
// of the game's art, with Infinite Turbo Boat's water in place of the game's. Part of the water race mod, CC BY-NC-SA 3.0
// (LICENSE.md).

using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>A map of a course and where it lies, in blocks from the course's top-left.</summary>
internal sealed record CourseMap(string Name, int X, int Y);

/// <summary>A course: the maps it runs over, where it starts and which way, and where it finishes.</summary>
internal sealed record Course(CourseMap[] Maps, int StartX, int StartY, int StartDegrees, Func<int, int, bool> IsFinish)
{
    /// <summary>
    /// The islands: from below Mossdeep City's south shore, through Routes 127 to 131, to Pacifidlog Town. The maps lie as the game
    /// connects them.
    /// </summary>
    public static Course Islands { get; } = new(
        [
            new("MAP_ROUTE124", 80, 0), new("MAP_ROUTE125", 160, 0), new("MAP_MOSSDEEP_CITY", 160, 40), new("MAP_ROUTE126", 80, 80),
            new("MAP_ROUTE127", 160, 80), new("MAP_EVER_GRANDE_CITY", 280, 120), new("MAP_ROUTE128", 160, 160),
            new("MAP_ROUTE129", 160, 200), new("MAP_ROUTE130", 80, 200), new("MAP_ROUTE131", 20, 200),
            new("MAP_PACIFIDLOG_TOWN", 0, 200),
        ],
        198, 82, 180, (x, y) => x <= 25 && y >= 200);
}

/// <summary>
/// Emerald's blocks for a course, and the floor around a point of it. The floor is an affine background: 8bpp tiles, at most 256,
/// on a 128 × 128 map that wraps, so it holds the 64 × 64 blocks around the point and is made again as the racer moves on. Tile 0
/// is clear (off the course); the rest are 8 × 8 quarters of the game's metatiles, both layers, flips and palettes baked in. Where
/// an area needs more than 255, the farthest take the closest tile already made.
/// </summary>
internal sealed class CourseArt
{
    // struct MapLayout (include/global.fieldmap.h), include/fieldmap.h, include/constants/metatile_behaviors.h
    private const uint LayoutBlocks = 12;
    private const int DeepWater = 18, OceanWater = 21;
    public const int Window = 128, MaxTiles = 256;

    private sealed record Placed(CourseMap Map, int Width, int Height, ushort[] Blocks, Tilesets Tiles);

    private readonly Course _course;
    private readonly List<Placed> _maps = [];
    private readonly Dictionary<(Tilesets, int, int), ushort[]> _quarters = [];
    private readonly Dictionary<Tilesets, HashSet<ushort>> _water = [];
    private readonly ushort[] _boatWater;

    /// <summary>The course's size in blocks.</summary>
    public int Width { get; }

    public int Height { get; }

    /// <summary>Reads the course's maps and tilesets from the player's game. Runs on the game thread.</summary>
    public CourseArt(GuestContext ctx, ExpansionGame game, Course course, ushort[] boatWater)
    {
        (_course, _boatWater) = (course, boatWater);
        var pairs = new Dictionary<(uint, uint), Tilesets>();
        foreach (var map in course.Maps)
        {
            if (!game.Maps.TryFind(map.Name, out var info) || info is null)
            {
                throw new InvalidOperationException($"{map.Name} wasn't found.");
            }

            uint blocks = ctx.Read32(info.LayoutAddress + LayoutBlocks);
            var read = new ushort[info.Width * info.Height];
            for (int i = 0; i < read.Length; i++)
            {
                read[i] = ctx.Read16(blocks + (uint)i * 2);
            }

            var key = (info.PrimaryTileset, info.SecondaryTileset);
            if (!pairs.TryGetValue(key, out var tiles))
            {
                pairs[key] = tiles = new Tilesets(ctx, game, info.PrimaryTileset, info.SecondaryTileset);
            }

            _maps.Add(new Placed(map, info.Width, info.Height, read, tiles));
            Width = Math.Max(Width, map.X + info.Width);
            Height = Math.Max(Height, map.Y + info.Height);
        }

        // Each tileset pair's water colors: its commonest open-sea metatile's, and those its other open water (deep water, currents)
        // uses that nothing else on the course does, so the boat's water replaces the sea everywhere and never a rock
        foreach (var group in _maps.GroupBy(m => m.Tiles))
        {
            var tiles = group.Key;
            var used = group.SelectMany(m => m.Blocks).Select(b => b & 0x3FF).Distinct().ToArray();
            HashSet<ushort> ColorsOf(IEnumerable<int> metatiles) => [.. metatiles.SelectMany(m => Enumerable.Range(0, 4)
                .SelectMany(q => tiles.Quarter(m, q % 2, q / 2))).Select(tiles.Color)];
            bool isOpenWater(int m) => tiles.Behaviour(m) is DeepWater or OceanWater or >= 80 and <= 83;
            var water = ColorsOf(used.Where(isOpenWater));
            water.ExceptWith(ColorsOf(used.Where(m => !isOpenWater(m))));
            var sea = group.SelectMany(m => m.Blocks).Select(b => b & 0x3FF).Where(m => tiles.Behaviour(m) == OceanWater)
                .GroupBy(m => m).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(1);
            water.UnionWith(ColorsOf(sea));
            _water[tiles] = water;
        }
    }

    /// <summary>The block at (<paramref name="x"/>, <paramref name="y"/>) of the course, with its tilesets; null off the course.</summary>
    private (ushort Block, Tilesets Tiles)? BlockAt(int x, int y)
    {
        foreach (var placed in _maps)
        {
            int mx = x - placed.Map.X, my = y - placed.Map.Y;
            if (mx >= 0 && my >= 0 && mx < placed.Width && my < placed.Height)
            {
                return (placed.Blocks[my * placed.Width + mx], placed.Tiles);
            }
        }

        return null;
    }

    /// <summary>Whether a racer can be at block (<paramref name="x"/>, <paramref name="y"/>): surfable and passable.</summary>
    public bool IsWater(int x, int y) => BlockAt(x, y) is { } at && (at.Block >> 10 & 3) == 0
        && at.Tiles.Behaviour(at.Block & 0x3FF) is 16 or 17 or 18 or 20 or 21 or 24 or 26 or 44 or >= 80 and <= 83;

    /// <summary>Whether block (<paramref name="x"/>, <paramref name="y"/>) is past the finish.</summary>
    public bool IsFinish(int x, int y) => _course.IsFinish(x, y);

    // A quarter of a metatile in colors, the boat's water in place of the game's
    private ushort[] Quarter(Tilesets tiles, int metatile, int q)
    {
        // One CourseArt serves every game on a server, and the games may run on different threads
        lock (_quarters)
        {
            return MakeQuarter(tiles, metatile, q);
        }
    }

    private ushort[] MakeQuarter(Tilesets tiles, int metatile, int q)
    {
        if (_quarters.TryGetValue((tiles, metatile, q), out var known))
        {
            return known;
        }

        var water = _water[tiles];
        byte[] indices = tiles.Quarter(metatile, q % 2, q / 2);
        var colors = new ushort[64];
        for (int i = 0; i < 64; i++)
        {
            ushort color = tiles.Color(indices[i]);
            colors[i] = water.Contains(color) ? _boatWater[i] : color;
        }

        return _quarters[(tiles, metatile, q)] = colors;
    }

    /// <summary>
    /// The floor around tile (<paramref name="centerX"/>, <paramref name="centerY"/>) of the course: the background's map (each
    /// tile at its course tile modulo 128), its tiles, and the colors they use from <paramref name="firstColor"/> on.
    /// </summary>
    public Floor FloorAround(int centerX, int centerY, int firstColor, int lastColor)
    {
        var floor = new Floor();
        var slots = new Dictionary<string, int>();
        var wanted = new List<(ushort[] Pixels, string Key, int Distance)>();
        var cells = new (int X, int Y, string? Key)[Window * Window];
        int i = 0;
        for (int ty = centerY - Window / 2; ty < centerY + Window / 2; ty++)
        {
            for (int tx = centerX - Window / 2; tx < centerX + Window / 2; tx++)
            {
                string? key = null;
                if (tx >= 0 && ty >= 0 && BlockAt(tx >> 1, ty >> 1) is { } at)
                {
                    var pixels = Quarter(at.Tiles, at.Block & 0x3FF, (ty & 1) * 2 + (tx & 1));
                    key = Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixels.AsSpan()));
                    if (!slots.ContainsKey(key))
                    {
                        slots[key] = -1;
                        wanted.Add((pixels, key, Math.Abs(tx - centerX) + Math.Abs(ty - centerY)));
                    }
                }

                cells[i++] = (tx, ty, key);
            }
        }

        // The nearest tiles get their own; past 255, a tile takes the closest one already made
        var made = new List<ushort[]>();
        foreach (var (pixels, key, _) in wanted.OrderBy(w => w.Distance))
        {
            if (made.Count < MaxTiles - 1)
            {
                made.Add(pixels);
                slots[key] = made.Count;
            }
            else
            {
                slots[key] = 1 + Enumerable.Range(0, made.Count).MinBy(m => Difference(made[m], pixels));
            }
        }

        floor.TilesWanted = wanted.Count;
        var colors = new Dictionary<ushort, int>();
        for (int t = 0; t < made.Count; t++)
        {
            for (int p = 0; p < 64; p++)
            {
                if (!colors.TryGetValue(made[t][p], out int index))
                {
                    index = Math.Min(firstColor + colors.Count, lastColor);
                    colors[made[t][p]] = index;
                    floor.Palette[index] = made[t][p];
                }

                floor.Tiles[(t + 1) * 64 + p] = (byte)index;
            }
        }

        floor.ColorsUsed = colors.Count;
        foreach (var (x, y, key) in cells)
        {
            floor.Map[(y & (Window - 1)) * Window + (x & (Window - 1))] = key is null ? (byte)0 : (byte)slots[key];
        }

        return floor;
    }

    private static int Difference(ushort[] a, ushort[] b)
    {
        int total = 0;
        for (int p = 0; p < 64; p++)
        {
            int x = a[p], y = b[p];
            int r = (x & 31) - (y & 31), g = (x >> 5 & 31) - (y >> 5 & 31), bl = (x >> 10 & 31) - (y >> 10 & 31);
            total += r * r + g * g + bl * bl;
        }

        return total;
    }

    /// <summary>One making of the floor.</summary>
    internal sealed class Floor
    {
        public byte[] Tiles { get; } = new byte[MaxTiles * 64];
        public byte[] Map { get; } = new byte[Window * Window];
        public ushort[] Palette { get; } = new ushort[256];
        public int TilesWanted { get; set; }
        public int ColorsUsed { get; set; }
    }

    // struct Tileset (include/global.fieldmap.h), include/fieldmap.h
    private const uint TilesetCompressed = 0, TilesetTiles = 4, TilesetPalettes = 8, TilesetMetatiles = 12, TilesetAttributes = 16;
    private const int PrimaryCount = 512, PrimaryPalettes = 6, AllPalettes = 13, TilesPerMetatile = 8;

    /// <summary>A map's primary and secondary tilesets, read once into C#.</summary>
    internal sealed class Tilesets
    {
        private readonly byte[][] _tiles = new byte[2][];
        private readonly ushort[][] _metatiles = new ushort[2][];
        private readonly ushort[][] _attributes = new ushort[2][];

        public Tilesets(GuestContext ctx, ExpansionGame game, uint primary, uint secondary)
        {
            uint[] sets = [primary, secondary];
            for (int i = 0; i < 2; i++)
            {
                _tiles[i] = ReadTiles(ctx, game, sets[i]);
                _metatiles[i] = ReadWords(ctx, ctx.Read32(sets[i] + TilesetMetatiles), PrimaryCount * TilesPerMetatile);
                _attributes[i] = ReadWords(ctx, ctx.Read32(sets[i] + TilesetAttributes), PrimaryCount);
            }

            for (int bank = 0; bank < AllPalettes; bank++)
            {
                uint palettes = ctx.Read32((bank < PrimaryPalettes ? primary : secondary) + TilesetPalettes);
                for (int c = 0; c < 16; c++)
                {
                    BitConverter.TryWriteBytes(Palette.AsSpan((bank * 16 + c) * 2), ctx.Read16(palettes + (uint)(bank * 32 + c * 2)));
                }
            }
        }

        public byte[] Palette { get; } = new byte[AllPalettes * 32];

        /// <summary>A baked pixel's color: its palette and index, as <see cref="Quarter"/> gives them.</summary>
        public ushort Color(byte index) => BitConverter.ToUInt16(Palette, index * 2);

        public int Behaviour(int metatile) => _attributes[metatile < PrimaryCount ? 0 : 1][metatile % PrimaryCount] & 0xFF;

        /// <summary>One 8 × 8 quarter of a metatile as an 8bpp tile: the bottom layer, then the top, each pixel its palette's color.</summary>
        public byte[] Quarter(int metatile, int qx, int qy)
        {
            var pixels = new byte[64];
            ushort[] entries = _metatiles[metatile < PrimaryCount ? 0 : 1];
            int first = metatile % PrimaryCount * TilesPerMetatile, q = qy * 2 + qx;
            foreach (int layer in (int[])[0, 4])
            {
                int entry = entries[first + layer + q], tile = entry & 0x3FF, palette = entry >> 12;
                byte[] tiles = _tiles[tile < PrimaryCount ? 0 : 1];
                int at = tile % PrimaryCount * 32;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        int sx = (entry & 0x400) != 0 ? 7 - x : x, sy = (entry & 0x800) != 0 ? 7 - y : y;
                        int pair = at + sy * 4 + sx / 2 < tiles.Length ? tiles[at + sy * 4 + sx / 2] : 0;
                        int v = sx % 2 == 0 ? pair & 15 : pair >> 4;
                        if (v != 0)
                        {
                            pixels[y * 8 + x] = (byte)(palette * 16 + v);
                        }
                    }
                }
            }

            return pixels;
        }

        // A tileset's 4bpp tiles, decompressed by the game when they're stored compressed
        private static byte[] ReadTiles(GuestContext ctx, ExpansionGame game, uint tileset)
        {
            uint source = ctx.Read32(tileset + TilesetTiles);
            if ((ctx.Read8(tileset + TilesetCompressed) & 1) != 0)
            {
                uint buffer = Guest.Machine.NativeMemory.Allocate(PrimaryCount * 32 * 2, "water-race");
                game.Functions.Call(ctx, "DecompressDataWithHeaderWram", source, buffer);
                var unpacked = new byte[PrimaryCount * 32];
                ctx.ReadBytes(buffer, unpacked);
                Guest.Machine.NativeMemory.Free(buffer);
                return unpacked;
            }

            var tiles = new byte[PrimaryCount * 32];
            ctx.ReadBytes(source, tiles);
            return tiles;
        }

        private static ushort[] ReadWords(GuestContext ctx, uint address, int count)
        {
            var words = new ushort[count];
            for (int i = 0; i < count; i++)
            {
                words[i] = ctx.Read16(address + (uint)i * 2);
            }

            return words;
        }
    }
}
