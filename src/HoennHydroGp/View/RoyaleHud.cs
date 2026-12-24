// The battle royale's HUD, in the race HUD's style: straight over the picture, on the GBA's 240 x 160 grid enlarged to the window, in Emerald's
// own font. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>What the HUD shows in one frame. Places are in the course's units.</summary>
/// <param name="Riding">What a rider still in has; null once they are out or the round is over.</param>
/// <param name="Left">The riders left of all, or the rider's own place once they have one.</param>
/// <param name="FramesToTurn">Frames until the circle gets where it is going.</param>
/// <param name="LeaveButton">What the player calls the button that leaves, for a rider who is out and watches. Null for everyone else, and empty when no button is set.</param>
/// <param name="Countdown">3, 2, 1 or GO!, or nothing.</param>
/// <param name="Message">The message box, or null while there is none.</param>
/// <param name="Results">The results, or null until they show.</param>
internal sealed record RoyaleHudFrame(HudRiding? Riding, string Left, int FramesToTurn, HudSea Sea, string? LeaveButton, string Countdown, HudMessage? Message,
    ResultsPage? Results);

/// <summary>What the message box says.</summary>
/// <param name="Answer">The answer the rider is on, or None when it asks nothing.</param>
internal sealed record HudMessage(string Text, LeaveQuestion Answer);

/// <summary>Everything in the corners that goes once a rider is out.</summary>
/// <param name="Health">Their health, 0 to 1.</param>
/// <param name="DiveSlots">The most dives they can hold.</param>
/// <param name="IsOutside">Whether they are outside the circle.</param>
internal sealed record HudRiding(float Health, int Dives, int DiveSlots, int Balls, int Electrodes, int Boosts, bool IsOutside);

/// <summary>The sea as the map shows it.</summary>
/// <param name="You">The rider, or null once they are out.</param>
internal sealed record HudSea(Vector2? You, IReadOnlyList<Vector2> Others, (Vector2 At, float Radius) Circle, (Vector2 At, float Radius) Next);

/// <summary>
/// Health top left; the map top right, with the circle now and the one it is drifting to, and the time until it gets there under it; the riders
/// left bottom left, with the boosts held over them as the race shows them and Electrode over those; Poké Balls and dives bottom right.
/// </summary>
internal sealed class RoyaleHud : IDisposable
{
    private const int ScreenWidth = 240, ScreenHeight = 160;

    // The part of the map that shows, and how many of the course's units each of its pixels is
    private const float MapScale = 40;
    private static readonly Vector2 MapSize = new(64, 48);

    private static readonly Color Ink = Color.Color8(56, 56, 56), You = Color.Color8(230, 32, 32), Green = Color.Color8(112, 248, 168), Yellow = Color.Color8(248, 224, 56),
        Red = Color.Color8(248, 88, 56), Empty = Color.Color8(80, 104, 88), Label = Color.Color8(248, 216, 64), Outside = new(0.47f, 0.16f, 0.43f, 0.16f);

    private readonly EmeraldPictures _pictures;
    private readonly Texture2D? _electrode;
    private readonly Rect2 _area;
    private readonly CanvasLayer _layer = new() { Name = "RoyaleHud" };
    private readonly Control _control = new() { TextureFilter = CanvasItem.TextureFilterEnum.Nearest, MouseFilter = Control.MouseFilterEnum.Ignore };
    private RoyaleHudFrame? _frame;
    private Vector2 _grid = new(ScreenWidth, ScreenHeight);

    /// <summary>A HUD whose map is of <paramref name="area"/>, in the course's units, with Electrode's icon.</summary>
    public RoyaleHud(EmeraldPictures pictures, Texture2D? electrode, Rect2 area)
    {
        (_pictures, _electrode, _area) = (pictures, electrode, area);
        _layer.AddChild(_control);
        _control.Draw += Draw;
    }

    /// <summary>The HUD's node, for the view's root.</summary>
    public Node Node => _layer;

    /// <summary>The whole area from above, <see cref="MapPixels"/> large.</summary>
    public Texture2D? Map { get; set; }

    /// <summary>How large the map of an area is.</summary>
    public static Vector2I MapPixels(Rect2 area) => (Vector2I)(area.Size / MapScale).Floor();

    public void Show(RoyaleHudFrame frame)
    {
        _frame = frame;
        if (_control.GetViewport() is not { } viewport)
        {
            return;
        }

        var window = viewport.GetVisibleRect().Size;
        float enlarged = Mathf.Max(1, Mathf.Floor(Mathf.Min(window.X / ScreenWidth, window.Y / ScreenHeight)));
        _control.Scale = new Vector2(enlarged, enlarged);
        _grid = window / enlarged;
        _control.QueueRedraw();
    }

    public void Dispose() => _control.Draw -= Draw;

    private void Draw()
    {
        if (_frame is not { } frame)
        {
            return;
        }

        int right = (int)_grid.X, bottom = (int)_grid.Y;
        if (frame.Riding is { IsOutside: true })
        {
            _control.DrawRect(new Rect2(Vector2.Zero, _grid), Outside);
        }

        float left = Mathf.Floor((_grid.X - ScreenWidth) / 2);
        if (frame.Results is { } results)
        {
            HudWindows.Results(_pictures, _control, left, Mathf.Floor((_grid.Y - ScreenHeight) / 2), results);
            return;
        }

        if (frame.Riding is { } riding)
        {
            DrawRiding(riding, right, bottom);
        }

        // The winner's picture has only their place
        if (frame.Riding is not null || frame.LeaveButton is not null)
        {
            DrawMap(frame, right);
        }

        Write(6, bottom - 20, frame.Left);
        if (frame.LeaveButton is { Length: > 0 } button)
        {
            string leave = $"{button} Leave";
            Write(right - 6 - _pictures.Width(leave), bottom - 20, leave);
        }

        // The countdown, four times the letters' size, at the top in the middle
        if (frame.Countdown.Length > 0)
        {
            _control.DrawSetTransform(new Vector2(right / 2f - _pictures.Width(frame.Countdown) * 2, bottom / 2f - 80), 0, new Vector2(4, 4));
            Write(0, 0, frame.Countdown);
            _control.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        float top = Mathf.Floor(_grid.Y - ScreenHeight);
        if (frame.Message is { Answer: LeaveQuestion.None } said)
        {
            _pictures.Message(_control, left, top, said.Text);
        }
        else if (frame.Message is { } asked)
        {
            HudWindows.Ask(_pictures, _control, left, top, asked.Text, asked.Answer);
        }
    }

    private void Write(float x, float y, string text) => _pictures.Text(_control, x, y, text, Colors.White, Ink);

    private void DrawRiding(HudRiding riding, int right, int bottom)
    {
        // Emerald's battle HP bar: green, yellow under half, red under a fifth
        _control.DrawRect(new Rect2(6, 10, 64, 9), Ink);
        _pictures.Text(_control, 8, 5, "HP", Label, Ink);
        _control.DrawRect(new Rect2(21, 12, 47, 5), Empty);
        if (riding.Health > 0)
        {
            _control.DrawRect(new Rect2(21, 12, Mathf.Max(1, Mathf.Round(47 * riding.Health)), 5), riding.Health > 0.5f ? Green : riding.Health > 0.2f ? Yellow : Red);
        }

        HudParts.Dives(_control, right, bottom, riding.Dives, riding.DiveSlots);
        HudParts.Balls(_control, _pictures.Ball, right, bottom, riding.Balls, riding.DiveSlots);
        if (_electrode is not null && riding.Electrodes > 0)
        {
            _control.DrawTextureRect(_electrode, new Rect2(5, bottom - 53, 16, 16), false);
        }

        HudParts.Boosts(_control, 7, bottom - 33, riding.Boosts);
    }

    // The map in a dark frame a pixel wide, 2 from the corner, and the time until the circle gets where it is going under it
    private void DrawMap(RoyaleHudFrame frame, int right)
    {
        var (sea, at) = (frame.Sea, new Vector2(right - 67, 3));
        // Between the circle and where it is going, as far as the whole circle stays on, in whole pixels so the picture stays still
        var whole = (_area.Size / MapScale).Floor();
        Vector2 OnMap(Vector2 place) => (place - _area.Position) / MapScale;
        var (circle, reach) = (OnMap(sea.Circle.At), Vector2.One * (sea.Circle.Radius / MapScale + 1));
        var corner = (OnMap((sea.Circle.At + sea.Next.At) / 2) - MapSize / 2).Clamp(circle + reach - MapSize, circle - reach).Round().Clamp(Vector2.Zero, whole - MapSize);
        _control.DrawRect(new Rect2(at - Vector2.One, MapSize + Vector2.One * 2), Ink);
        if (Map is { } map)
        {
            _control.DrawTextureRectRegion(map, new Rect2(at, MapSize), new Rect2(corner, MapSize));
        }

        var clip = new Rect2(at, MapSize);
        Dotted(at + OnMap(sea.Next.At) - corner, sea.Next.Radius / MapScale, clip);
        Ring(at + circle - corner, sea.Circle.Radius / MapScale, clip);
        foreach (var other in sea.Others)
        {
            var place = (at + OnMap(other) - corner).Floor();
            if (clip.HasPoint(place))
            {
                _control.DrawRect(new Rect2(place, 2, 1), Colors.White);
            }
        }

        if (sea.You is { } you)
        {
            var place = (at + OnMap(you) - corner).Clamp(at + Vector2.One, at + MapSize - Vector2.One * 2).Floor();
            _control.DrawRect(new Rect2(place - Vector2.One, 3, 3), You);
        }

        if (frame.FramesToTurn > 0)
        {
            int seconds = (frame.FramesToTurn + 59) / 60;
            string time = $"{seconds / 60}:{seconds % 60:00}";
            Write(right - 35 - _pictures.Width(time) / 2, 52, time);
        }
    }

    private void Ring(Vector2 c, float r, Rect2 clip)
    {
        int n = Math.Max(16, (int)(r * 8));
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Tau * i / n;
            var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (clip.HasPoint(p)) _control.DrawRect(new Rect2(Mathf.Floor(p.X), Mathf.Floor(p.Y), 1, 1), Colors.White);
        }
    }

    private void Dotted(Vector2 c, float r, Rect2 clip)
    {
        for (int i = 0; i < 12; i++)
        {
            float a = Mathf.Tau * i / 12;
            var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (clip.HasPoint(p)) _control.DrawRect(new Rect2(Mathf.Floor(p.X), Mathf.Floor(p.Y), 1, 1), Yellow);
        }
    }
}
