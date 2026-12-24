// What the race's and the battle royale's HUDs draw alike, on the GBA's 240x160 grid: the boosts held as arrows, the dives
// held as bubble slots and the Poké Balls held. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

internal static class HudParts
{
    public static readonly Color Ink = Color.Color8(56, 56, 56);
    public static readonly Color Lit = Color.Color8(255, 210, 60), Dim = Color.Color8(168, 178, 222);
    private static readonly Color Bubble = Color.Color8(120, 184, 248);

    /// <summary>The boost arrow, 5 x 7 pixels.</summary>
    public static readonly string[] Arrow = ["##...", ".##..", "..##.", "...##", "..##.", ".##..", "##..."];

    /// <summary>The (column, row) of every '#' in a picture drawn as rows of text.</summary>
    public static IEnumerable<(int Column, int Row)> Dots(string[] rows) =>
        rows.Index().SelectMany(row => row.Item.Index().Where(c => c.Item == '#').Select(c => (c.Index, row.Index)));

    // A picture from rows of '#', with a 1-pixel dark outline as the HUD's text has
    private static void Sprite(CanvasItem on, string[] rows, int x, int y, Color fill)
    {
        var dots = Dots(rows).ToList();
        foreach (var (c, r) in dots) on.DrawRect(new Rect2(x + c - 1, y + r - 1, 3, 3), Ink);
        foreach (var (c, r) in dots) on.DrawRect(new Rect2(x + c, y + r, 1, 1), fill);
    }

    /// <summary>Boosts held: three arrows from (x, y), yellow for each one held, dim for the rest.</summary>
    public static void Boosts(CanvasItem on, int x, int y, int held)
    {
        for (int i = 0; i < 3; i++) Sprite(on, Arrow, x + i * 6, y, i < held ? Lit : Dim);
    }

    /// <summary>Dives held: a bubble slot for each that can be, in the bottom right corner (right and bottom edges of the grid).</summary>
    public static void Dives(CanvasItem on, int right, int bottom, int held, int slots = 2)
    {
        for (int i = 0; i < slots; i++)
        {
            var c = new Vector2(right - 12 - (slots - 1 - i) * 14, bottom - 12);
            if (i < held)
            {
                on.DrawCircle(c, 6, Ink);
                on.DrawCircle(c, 5, Bubble);
                on.DrawRect(new Rect2(c.X - 3, c.Y - 4, 2, 2), Colors.White);
            }
            else
            {
                on.DrawArc(c, 5.5f, 0, Mathf.Tau, 24, Ink, 1);
                on.DrawArc(c, 4.5f, 0, Mathf.Tau, 24, Color.Color8(200, 200, 200), 1);
            }
        }
    }

    /// <summary>Poké Balls held, to the left of the dives: the thrown-ball picture's first frame, once per ball.</summary>
    public static void Balls(CanvasItem on, Texture2D? ball, int right, int bottom, int held, int slots = 2)
    {
        if (ball is null) return;
        for (int i = 0, x = right - 22 - slots * 14; i < held; i++, x -= 16)
            on.DrawTextureRectRegion(ball, new Rect2(x, bottom - 20, 16, 16), new Rect2(0, 0, 16, 16));
    }
}
