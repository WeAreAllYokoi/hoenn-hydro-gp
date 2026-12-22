using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk;
using EmeraldExpansion.Sdk.Maps;

namespace HoennHydroGp.CourseBuilder;

/// <summary>One map's layout: per cell its metatile (mid), collision and elevation, as the game stores them.</summary>
internal sealed class MapLayout
{
    public required int Width { get; init; }
    public required int Height { get; init; }

    /// <summary>The build's name for the map's type, such as <c>MAP_TYPE_OCEAN_ROUTE</c>.</summary>
    public required string MapType { get; init; }

    public required Tileset Primary { get; init; }
    public required Tileset Secondary { get; init; }
    public string Pair => Primary.Name + "__" + Secondary.Name;

    /// <summary>Row by row: metatile id in bits 0-9, collision in 10-11, elevation in 12-15.</summary>
    public required ushort[] Blocks { get; init; }
}

/// <summary>
/// A tileset's 4-bit tiles, a pixel a byte, its sixteen palettes, metatiles (eight tile entries each) and attributes. It has
/// room for all 512 tiles and metatiles, since the game doesn't say how many a tileset has: those past its last hold
/// other data, and no map uses them.
/// </summary>
internal sealed record Tileset(string Name, byte[][] Tiles, (byte R, byte G, byte B)[][] Palettes, ushort[] Metatiles, uint[] Attributes);

/// <summary>The course's maps, tilesets and font, read from the player's own game. Read it on the game's thread.</summary>
internal sealed class GameData(ExpansionGame game)
{
    // The tilesets of the course's maps, under the names the voxel mod knows them by
    private static readonly (string Symbol, string Name)[] TilesetNames =
    [
        ("gTileset_General", "general"), ("gTileset_Mossdeep", "mossdeep"), ("gTileset_EverGrande", "ever_grande"),
        ("gTileset_Pacifidlog", "pacifidlog"), ("gTileset_Cave", "cave"),
    ];

    // latin_normal.png's: 16 glyphs of 16 x 16 pixels a row, 512 in all. A glyph is four 8 x 8 tiles of 2 bits a pixel.
    private const int Glyphs = 512, GlyphBytes = 64, GlyphsPerRow = 16, GlyphSize = 16;

    private readonly Dictionary<uint, Tileset> _tilesets = [];

    public MapLayout Map(string mapId)
    {
        if (!game.Maps.TryFind(mapId, out var map))
        {
            throw new InvalidDataException($"The game has no {mapId}.");
        }

        var (primary, secondary) = game.Maps.ReadTilesets(map);
        return new MapLayout
        {
            Width = map.Width,
            Height = map.Height,
            MapType = map.MapTypeName ?? "",
            Primary = Read(map.PrimaryTileset, primary),
            Secondary = Read(map.SecondaryTileset, secondary),
            Blocks = game.Maps.ReadCells(map),
        };
    }

    /// <summary>
    /// Emerald's normal font for the race's HUD: its picture (16 x 16 glyph cells, 16 a row; the letter is grey 56 and its shadow
    /// grey 216) and, for each character asked for, its glyph number and width in pixels.
    /// </summary>
    public (ImageData Picture, IReadOnlyDictionary<char, (int Glyph, int Width)> Glyphs) Font(string characters)
    {
        // tools/gbagfx/font.c's colours for the font's four
        ReadOnlySpan<(byte R, byte G, byte B)> colours = [(0x90, 0xC8, 0xFF), (56, 56, 56), (216, 216, 216), (255, 255, 255)];
        var picture = new ImageData(GlyphsPerRow * GlyphSize, Glyphs / GlyphsPerRow * GlyphSize);
        uint glyphs = game.Symbols.Address("gFontNormalLatinGlyphs"), widths = game.Symbols.Address("gFontNormalLatinGlyphWidths");
        for (int glyph = 0; glyph < Glyphs; glyph++)
        {
            for (int line = 0; line < GlyphBytes / 2; line++)
            {
                // A line of a tile is a halfword, its leftmost pixel in the top bits
                int bits = Guest.Memory.Read16(glyphs + (uint)(glyph * GlyphBytes + line * 2)), tile = line / 8;
                int left = glyph % GlyphsPerRow * GlyphSize + tile % 2 * 8;
                int top = glyph / GlyphsPerRow * GlyphSize + tile / 2 * 8 + line % 8;
                for (int x = 0; x < 8; x++)
                {
                    picture.Set(left + x, top, colours[bits >> (14 - x * 2) & 3]);
                }
            }
        }

        var found = new Dictionary<char, (int, int)>();
        foreach (char c in characters.Distinct())
        {
            // The encoded text ends with the game's terminator
            int glyph = game.Scripts.Encoding.EncodeText(c.ToString())[0];
            found[c] = (glyph, Guest.Memory.Read8(widths + (uint)glyph));
        }

        return (picture, found);
    }

    private Tileset Read(uint address, TilesetArt art)
    {
        if (_tilesets.TryGetValue(address, out var known))
        {
            return known;
        }

        string? name = TilesetNames.FirstOrDefault(t => game.Symbols.TryGetAddress(t.Symbol, out uint at) && at == address).Name;
        var tiles = new byte[art.Tiles.Length / 32][];
        for (int t = 0; t < tiles.Length; t++)
        {
            tiles[t] = new byte[64];
            for (int i = 0; i < 64; i++)
            {
                tiles[t][i] = (byte)(art.Tiles[t * 32 + i / 2] >> (i % 2 * 4) & 15);
            }
        }

        // The game gives a map 13 palettes; an entry can name 16, and the last three stay black
        var palettes = new (byte, byte, byte)[16][];
        for (int p = 0; p < 16; p++)
        {
            palettes[p] = new (byte, byte, byte)[16];
            for (int c = 0; c < 16 && p * 16 + c < art.Palettes.Length; c++)
            {
                int colour = art.Palettes[p * 16 + c];
                palettes[p][c] = (Widen(colour), Widen(colour >> 5), Widen(colour >> 10));
            }
        }

        return _tilesets[address] = new Tileset(name ?? $"tileset_{address:x8}", tiles, palettes, art.Blocks, art.Attributes);
    }

    // A 5-bit channel as 8 bits, rounded down as in the decomp's palette files
    private static byte Widen(int channel) => (byte)((channel & 31) * 255 / 31);
}
