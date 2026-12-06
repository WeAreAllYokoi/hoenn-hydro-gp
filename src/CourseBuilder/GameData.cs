using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HoennHydroGp.CourseBuilder;

/// <summary>One map's layout: per cell its metatile (mid), collision and elevation, as the game stores them.</summary>
public sealed class MapLayout(string id, int width, int height, string mapType, string primary, string secondary, ushort[] blocks)
{
    public string Id { get; } = id;
    public int Width { get; } = width;
    public int Height { get; } = height;
    /// <summary>The game's map type number (1 town, 2 city, 3 route, 6 ocean route...).</summary>
    public string MapType { get; } = mapType;
    public string Primary { get; } = primary;
    public string Secondary { get; } = secondary;
    public string Pair => Primary + "__" + Secondary;
    /// <summary>Row by row: metatile id in bits 0-9, collision in 10-11, elevation in 12-15.</summary>
    public ushort[] Blocks { get; } = blocks;
}

/// <summary>A tileset's 4-bit tiles, sixteen palettes, metatiles (eight tile entries each) and attributes.</summary>
public sealed class Tileset(string name, byte[][] tiles, (byte R, byte G, byte B)[][] palettes, ushort[] metatiles, ushort[] attributes)
{
    public string Name { get; } = name;
    public byte[][] Tiles { get; } = tiles;
    public (byte R, byte G, byte B)[][] Palettes { get; } = palettes;
    public ushort[] Metatiles { get; } = metatiles;
    public ushort[] Attributes { get; } = attributes;
    public int MetatileCount => Metatiles.Length / 8;
}

/// <summary>Where the game's maps and tilesets come from. Today only the decomp's files (<see cref="DecompGameData"/>).</summary>
public interface IGameData
{
    MapLayout Map(string mapId);
    Tileset Tileset(string kind, string name);
    /// <summary>
    /// Emerald's normal font for the race's HUD: its picture as a PNG (16x16 glyph cells, 16 a row; colour 1 the letter,
    /// colour 2 its shadow) and, for each character asked for, its glyph number and width in pixels.
    /// </summary>
    (byte[] Png, IReadOnlyDictionary<char, (int Glyph, int Width)> Glyphs) Font(string chars);
}

/// <summary>
/// The pokeemerald-expansion checkout's own files, for development builds only. Tile pictures come from a cache of their
/// indices made by export_tiles.py, beside this file; nothing read here is shipped.
/// </summary>
public sealed class DecompGameData(string decompRoot, string tileCache) : IGameData
{
    private readonly Dictionary<string, JsonElement> _layouts = LoadLayouts(decompRoot);
    private readonly Dictionary<string, Tileset> _tilesets = [];

    private static Dictionary<string, JsonElement> LoadLayouts(string root)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "data/layouts/layouts.json")));
        var all = new Dictionary<string, JsonElement>();
        foreach (var l in doc.RootElement.GetProperty("layouts").EnumerateArray())
            if (l.TryGetProperty("id", out var id))
                all[id.GetString()!] = l.Clone();
        return all;
    }

    /// <summary>gTileset_MossdeepCity's folder name: mossdeep_city.</summary>
    public static string Snake(string symbol) =>
        Regex.Replace(symbol.Replace("gTileset_", ""), "(?<!^)(?=[A-Z])", "_").ToLowerInvariant();

    public MapLayout Map(string mapId)
    {
        string folder = Directory.GetDirectories(Path.Combine(decompRoot, "data/maps"))
            .First(d => File.Exists(Path.Combine(d, "map.json")) &&
                        JsonDocument.Parse(File.ReadAllText(Path.Combine(d, "map.json"))).RootElement.GetProperty("id").GetString() == mapId);
        using var map = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "map.json")));
        var layout = _layouts[map.RootElement.GetProperty("layout").GetString()!];
        int w = layout.GetProperty("width").GetInt32(), h = layout.GetProperty("height").GetInt32();
        var bytes = File.ReadAllBytes(Path.Combine(decompRoot, layout.GetProperty("blockdata_filepath").GetString()!));
        var blocks = new ushort[w * h];
        Buffer.BlockCopy(bytes, 0, blocks, 0, w * h * 2);
        return new MapLayout(mapId, w, h, map.RootElement.GetProperty("map_type").GetString()!,
            Snake(layout.GetProperty("primary_tileset").GetString()!), Snake(layout.GetProperty("secondary_tileset").GetString()!), blocks);
    }

    public Tileset Tileset(string kind, string name)
    {
        string key = kind + "/" + name;
        if (_tilesets.TryGetValue(key, out var hit))
            return hit;
        string dir = Path.Combine(decompRoot, "data/tilesets", kind, name);
        var raw = File.ReadAllBytes(Path.Combine(tileCache, $"{kind}-{name}.tiles"));
        int w = BitConverter.ToInt32(raw, 0), h = BitConverter.ToInt32(raw, 4), cols = w / 8;
        var tiles = new byte[cols * (h / 8)][];
        for (int t = 0; t < tiles.Length; t++)
        {
            tiles[t] = new byte[64];
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    tiles[t][y * 8 + x] = raw[8 + (t / cols * 8 + y) * w + t % cols * 8 + x];
        }
        var palettes = new (byte, byte, byte)[16][];
        for (int p = 0; p < 16; p++)
        {
            string file = Path.Combine(dir, "palettes", $"{p:00}.pal");
            palettes[p] = File.Exists(file)
                ? [.. File.ReadAllLines(file).Skip(3).Take(16).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    .Select(v => ((byte)int.Parse(v[0]), (byte)int.Parse(v[1]), (byte)int.Parse(v[2])))]
                : new (byte, byte, byte)[16];
        }
        static ushort[] Words(string f)
        {
            var b = File.ReadAllBytes(f);
            var words = new ushort[b.Length / 2];
            Buffer.BlockCopy(b, 0, words, 0, words.Length * 2);
            return words;
        }
        var ts = new Tileset(name, tiles, palettes, Words(Path.Combine(dir, "metatiles.bin")), Words(Path.Combine(dir, "metatile_attributes.bin")));
        _tilesets[key] = ts;
        return ts;
    }

    public (byte[] Png, IReadOnlyDictionary<char, (int Glyph, int Width)> Glyphs) Font(string chars)
    {
        // Glyph widths: src/fonts.c's gFontNormalLatinGlyphWidths; character codes: charmap.txt's 'c' = XX lines
        string fonts = File.ReadAllText(Path.Combine(decompRoot, "src/fonts.c"));
        int at = fonts.IndexOf("gFontNormalLatinGlyphWidths[] = {", StringComparison.Ordinal);
        int open = fonts.IndexOf('{', at), close = fonts.IndexOf('}', open);
        var widths = Regex.Matches(fonts[open..close], @"\d+").Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
        var codes = new Dictionary<char, int>();
        foreach (var line in File.ReadLines(Path.Combine(decompRoot, "charmap.txt")))
        {
            var m = Regex.Match(line.Trim(), @"^'(.)'\s*=\s*([0-9A-F]{2})$");
            if (m.Success) codes.TryAdd(m.Groups[1].Value[0], int.Parse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }
        var glyphs = new Dictionary<char, (int, int)>();
        foreach (char c in chars.Distinct())
            if (codes.TryGetValue(c, out int g)) glyphs[c] = (g, widths[g]);
        return (File.ReadAllBytes(Path.Combine(decompRoot, "graphics/fonts/latin_normal.png")), glyphs);
    }
}
