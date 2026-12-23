using System.Text.Json;
using ADMG101.ModApi;
using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk;
using EmeraldExpansion.Sdk.Assets;

namespace HoennHydroGp.CourseBuilder;

/// <summary>
/// Writes the flat pictures the race's view draws over the course, read from the player's own game: letters.png with letters.json
/// (Emerald's normal font), window.png and message.png (the frames of its menus and its message box), arrow.png (the arrow that
/// waits for A) and ball.png (a Poké Ball closed, half open, and a frame the game fills itself).
/// </summary>
internal static class ViewPictures
{
    // 16 glyphs of 16 x 16 pixels a row, 512 in all. A glyph is four 8 x 8 tiles of 2 bits a pixel.
    private const int Glyphs = 512, GlyphBytes = 64, GlyphsPerRow = 16, GlyphSize = 16;

    // The font's colours for the letter and its shadow
    private const int Letter = 1, Shadow = 2;

    private const int TileBytes = 32, TileSize = 8;

    // What the view writes, and what a player's name can hold
    private const string Characters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,:/-!?’‘“”…♂♀&+()%é▶";

    private static readonly (byte R, byte G, byte B) White = (255, 255, 255);

    public static void Write(ExpansionGame game, string folder)
    {
        Directory.CreateDirectory(folder);
        Letters(game, folder);
        // Both frames' first colour is see-through
        Png.Write(Path.Combine(folder, "window.png"), Tiles(Raw(game, "gTextWindowFrame1_Gfx", 3 * 3), 3, Colours(game, "gTextWindowFrame1_Pal")));
        Png.Write(Path.Combine(folder, "message.png"), Tiles(Raw(game, "gMessageBox_Gfx", 7 * 2), 7, Colours(game, "gMessageBox_Pal")));
        // The arrow's four frames differ only in where the text printer draws them; it takes the text's own colours for them
        var arrow = new (byte, byte, byte)?[16];
        (arrow[2], arrow[4]) = ((98, 98, 98), (213, 213, 205));
        Png.Write(Path.Combine(folder, "arrow.png"), Tiles(Raw(game, "sDownArrowTiles", 2), 1, arrow));
        Png.Write(Path.Combine(folder, "ball.png"), Tiles(Packed(game, "gBallGfx_Poke"), 2, Colours(game, "gBallPal_Poke")));
    }

    // The letters in white in the picture's upper half and their shadows in its lower half, each to be drawn in any colour; and for each
    // character its glyph number and width in pixels
    private static void Letters(ExpansionGame game, string folder)
    {
        const int rows = Glyphs / GlyphsPerRow;
        var picture = new ImageData(GlyphsPerRow * GlyphSize, 2 * rows * GlyphSize);
        uint glyphs = game.Symbols.Address("gFontNormalLatinGlyphs"), widths = game.Symbols.Address("gFontNormalLatinGlyphWidths");
        for (int glyph = 0; glyph < Glyphs; glyph++)
        {
            for (int line = 0; line < GlyphBytes / 2; line++)
            {
                // A line of a tile is a halfword, its leftmost pixel in the top bits
                int bits = Guest.Memory.Read16(glyphs + (uint)(glyph * GlyphBytes + line * 2)), tile = line / TileSize;
                int left = glyph % GlyphsPerRow * GlyphSize + tile % 2 * TileSize;
                int top = glyph / GlyphsPerRow * GlyphSize + tile / 2 * TileSize + line % TileSize;
                for (int x = 0; x < TileSize; x++)
                {
                    int colour = bits >> (14 - x * 2) & 3;
                    if (colour is Letter or Shadow)
                    {
                        picture.Set(left + x, top + (colour == Shadow ? rows * GlyphSize : 0), White);
                    }
                }
            }
        }

        Png.Write(Path.Combine(folder, "letters.png"), picture);
        // The encoded text ends with the game's terminator
        File.WriteAllText(Path.Combine(folder, "letters.json"), JsonSerializer.Serialize(Characters.ToDictionary(c => c.ToString(), c =>
        {
            int glyph = game.Scripts.Encoding.EncodeText(c.ToString())[0];
            return new[] { glyph, Guest.Memory.Read8(widths + (uint)glyph) };
        })));
    }

    private static byte[] Raw(ExpansionGame game, string symbol, int tiles)
    {
        uint at = game.Symbols.Address(symbol);
        var bytes = new byte[tiles * TileBytes];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = Guest.Memory.Read8(at + (uint)i);
        }

        return bytes;
    }

    private static byte[] Packed(ExpansionGame game, string symbol)
    {
        uint at = game.Symbols.Address(symbol);
        var assets = GameAssets.Current ?? throw new NotSupportedException("This build's pictures can't be unpacked.");
        int size = GameAssets.DecodedSize(Guest.Memory.Read32(at), assets.Descriptor.Constant("SMOL_IMAGE_SIZE_MULTIPLIER"));
        return assets.Read(new GameAsset(ModKey.Parse("water-race:ball"), "gba-4bpp", AssetStorage.Compressed, at, size, new AssetSite(symbol, "", 0, "")));
    }

    // A palette's sixteen colours, the first of them see-through
    private static (byte, byte, byte)?[] Colours(ExpansionGame game, string symbol)
    {
        uint at = game.Symbols.Address(symbol);
        return [null, .. Enumerable.Range(1, 15).Select(i => (int)Guest.Memory.Read16(at + (uint)i * 2))
            .Select(colour => ((byte, byte, byte)?)(GameData.Widen(colour), GameData.Widen(colour >> 5), GameData.Widen(colour >> 10)))];
    }

    // Tiles of 4 bits a pixel, so many to a row
    private static ImageData Tiles(byte[] tiles, int perRow, (byte, byte, byte)?[] colours)
    {
        int count = tiles.Length / TileBytes;
        var picture = new ImageData(perRow * TileSize, count / perRow * TileSize);
        for (int i = 0; i < count * TileSize * TileSize; i++)
        {
            int tile = i / (TileSize * TileSize), y = i / TileSize % TileSize, x = i % TileSize;
            if (colours[tiles[i / 2] >> (i % 2 * 4) & 15] is { } colour)
            {
                picture.Set(tile % perRow * TileSize + x, tile / perRow * TileSize + y, colour);
            }
        }

        return picture;
    }
}
