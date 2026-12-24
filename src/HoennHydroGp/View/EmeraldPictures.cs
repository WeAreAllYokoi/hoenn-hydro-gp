// Emerald's letters and windows over the race, on the GBA's grid. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Text.Json;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Draws with the pictures the setup made from the player's own game (<see cref="BuiltCourse.PicturesFolder"/>).</summary>
internal sealed class EmeraldPictures
{
    // A letter's cell in the picture, how many are in a row, and how far under a letter its shadow is
    private const int Cell = 16, PerRow = 16, ShadowBelow = 512;

    private const int Tile = 8;

    /// <summary>The colors of a window's text: Emerald's dark grey on its light grey shadow.</summary>
    public static readonly Color Ink = Color.Color8(98, 98, 98), InkShadow = Color.Color8(213, 213, 205);

    private readonly Texture2D _letters, _window, _message, _arrow;
    private readonly Dictionary<char, int[]> _glyphs;

    public EmeraldPictures(string folder)
    {
        Texture2D Picture(string name) => Load(Path.Combine(folder, name + ".png"));
        (_letters, _window, _message, _arrow, Ball) = (Picture("letters"), Picture("window"), Picture("message"), Picture("arrow"), Picture("ball"));
        _glyphs = (JsonSerializer.Deserialize<Dictionary<string, int[]>>(File.ReadAllBytes(Path.Combine(folder, "letters.json"))) ?? [])
            .ToDictionary(glyph => glyph.Key[0], glyph => glyph.Value);
    }

    /// <summary>A picture the setup made.</summary>
    /// <exception cref="InvalidDataException">It can't be loaded.</exception>
    public static Texture2D Load(string file)
    {
        using var image = new Image();
        var error = image.Load(file);
        return error == Error.Ok ? ImageTexture.CreateFromImage(image) : throw new InvalidDataException($"{file} can't be loaded: {error}");
    }

    /// <summary>A Poké Ball, the first of three frames one above another. The others open it.</summary>
    public Texture2D Ball { get; }

    /// <summary>How wide a text is. A character the font lacks takes no room.</summary>
    public int Width(string text) => text.Sum(c => _glyphs.TryGetValue(c, out var glyph) ? glyph[1] : 0);

    /// <summary>Writes a line with its top left corner at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public void Text(CanvasItem on, float x, float y, string text, Color letter, Color shadow)
    {
        foreach (char c in text)
        {
            if (!_glyphs.TryGetValue(c, out var glyph))
            {
                continue;
            }

            var (at, cell) = (new Rect2(x, y, Cell, Cell), new Rect2(glyph[0] % PerRow * Cell, glyph[0] / PerRow * Cell, Cell, Cell));
            on.DrawTextureRectRegion(_letters, at, cell with { Position = cell.Position + new Vector2(0, ShadowBelow) }, shadow);
            on.DrawTextureRectRegion(_letters, at, cell, letter);
            x += glyph[1];
        }
    }

    /// <summary>Writes a line in a window's colors.</summary>
    public void Text(CanvasItem on, float x, float y, string text) => Text(on, x, y, text, Ink, InkShadow);

    /// <summary>A menu's window round an inside of whole tiles, <paramref name="width"/> by <paramref name="height"/> pixels at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public void Window(CanvasItem on, float x, float y, int width, int height)
    {
        on.DrawRect(new Rect2(x, y, width, height), Colors.White);
        for (int row = -1; row <= height / Tile; row++)
        {
            for (int column = -1; column <= width / Tile; column++)
            {
                var part = new Vector2(Part(column, width / Tile), Part(row, height / Tile));
                if (part != Vector2.One)
                {
                    on.DrawTextureRectRegion(_window, new Rect2(x + column * Tile, y + row * Tile, Tile, Tile), new Rect2(part * Tile, Tile, Tile));
                }
            }
        }
    }

    // The first, middle or last third of the frame's picture
    private static int Part(int at, int count) => at < 0 ? 0 : at == count ? 2 : 1;

    /// <summary>The message box along the bottom of a 240 x 160 screen whose top left corner is at (<paramref name="x"/>, <paramref name="y"/>), as the game draws it.</summary>
    public void Message(CanvasItem on, float x, float y, string text)
    {
        // DrawDialogueFrame's window: 27 by 4 tiles, 2 from the left and 15 down
        const int left = 2, top = 15, width = 27, height = 4;
        void Put(int tile, int column, int row, int across = 1, int down = 1, bool upsideDown = false)
        {
            var from = new Rect2(tile % 7 * Tile, tile / 7 * Tile, Tile, Tile);
            for (int i = 0; i < across * down; i++)
            {
                var at = new Rect2(x + (column + i % across) * Tile, y + (row + i / across) * Tile, Tile, upsideDown ? -Tile : Tile);
                on.DrawTextureRectRegion(_message, at, from);
            }
        }

        foreach (var (row, upsideDown) in ((int, bool)[])[(top - 1, false), (top + height, true)])
        {
            Put(1, left - 2, row, upsideDown: upsideDown);
            Put(3, left - 1, row, upsideDown: upsideDown);
            Put(4, left, row, width - 1, upsideDown: upsideDown);
            Put(5, left + width - 1, row, upsideDown: upsideDown);
            Put(6, left + width, row, upsideDown: upsideDown);
        }

        Put(7, left - 2, top, down: height);
        Put(9, left - 1, top, width + 1, height);
        Put(10, left + width, top, down: height);
        on.DrawRect(new Rect2(x + left * Tile, y + top * Tile, width * Tile, height * Tile), Colors.White);
        foreach (var (i, line) in text.Split('\n').Index())
        {
            Text(on, x + left * Tile, y + top * Tile + 1 + i * Cell, line);
        }
    }

    /// <summary>The arrow that waits for A, bobbing as the game's does.</summary>
    public void Arrow(CanvasItem on, float x, float y, int frame, bool up = false)
    {
        int bob = (int[])[0, 1, 2, 1] is var steps ? steps[frame / 8 % 4] : 0;
        on.DrawTextureRect(_arrow, new Rect2(x, y + (up ? -bob : bob), Tile, up ? -Tile * 2 : Tile * 2), false);
    }
}
