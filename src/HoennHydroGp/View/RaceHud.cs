// What the race's view writes over the course. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>A line of the results: a racer's place and time, or neither.</summary>
internal readonly record struct ResultLine(int? Place, string Name, string Time, bool IsMe);

/// <summary>What the HUD shows in one frame.</summary>
/// <param name="Clock">The race's clock.</param>
/// <param name="Racing">The place, the map and what the racer holds; null once they have finished.</param>
/// <param name="Notice">Text in a window of its own in the middle: 3, 2, 1, GO! or that the time is up.</param>
/// <param name="Results">The results, or null until they show.</param>
/// <param name="Scroll">The first line of the results to show.</param>
/// <param name="IsFinal">Whether every racer is in the results, so A closes the last of them.</param>
/// <param name="Fade">How dark the picture is, 0 to 1.</param>
internal sealed record HudFrame(string Clock, HudRacing? Racing, string? Notice, LeaveQuestion Leaving, IReadOnlyList<ResultLine>? Results, int Scroll, bool IsFinal,
    float Fade, int Frame);

/// <summary>What a racer still racing sees besides.</summary>
/// <param name="At">Where they are, in the course's units.</param>
internal sealed record HudRacing(int Place, int Racers, int Boosts, int Balls, int Dives, Vector2 At);

/// <summary>
/// The race's HUD, in Emerald's letters and windows on the GBA's 240 x 160 grid, enlarged as many whole times as fit the window and
/// grown to its shape, so that what is in a corner stays there.
/// </summary>
internal sealed class RaceHud : IDisposable
{
    private const int ScreenWidth = 240, ScreenHeight = 160;

    /// <summary>The map's size on the GBA's grid.</summary>
    public const int MapWidth = 64, MapHeight = 48;

    // The results' window, and how many lines it shows at once
    private const int ResultsLeft = 24, ResultsTop = 24, ResultsWidth = 192, LineHeight = 16;
    public const int ResultsShown = 8;

    private static readonly Color Ink = Color.Color8(56, 56, 56), You = Color.Color8(230, 32, 32);

    private readonly EmeraldPictures _pictures;
    private readonly Rect2 _course;
    private readonly Vector2 _finish;
    private readonly CanvasLayer _layer = new() { Name = "RaceHud" };
    private readonly Control _control = new() { TextureFilter = CanvasItem.TextureFilterEnum.Nearest, MouseFilter = Control.MouseFilterEnum.Ignore };
    private HudFrame? _frame;
    private Vector2 _grid = new(ScreenWidth, ScreenHeight);

    /// <summary>A HUD whose map shows <paramref name="course"/>, with a flag at <paramref name="finish"/>, both in the course's units.</summary>
    public RaceHud(EmeraldPictures pictures, Rect2 course, Vector2 finish)
    {
        (_pictures, _course, _finish) = (pictures, course, finish);
        _layer.AddChild(_control);
        _control.Draw += Draw;
    }

    /// <summary>The HUD's node, for the view's root.</summary>
    public Node Node => _layer;

    /// <summary>The course from above.</summary>
    public Texture2D? Map { get; set; }

    /// <summary>Shows a frame.</summary>
    public void Show(HudFrame frame)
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

        if (frame.Fade > 0)
        {
            _control.DrawRect(new Rect2(Vector2.Zero, _grid), new Color(0, 0, 0, frame.Fade));
        }

        _pictures.Text(_control, 6, 4, frame.Clock, Colors.White, Ink);
        if (frame.Racing is { } racing)
        {
            DrawRacing(racing);
        }

        // The GBA's screen, in the middle of the window and at its bottom
        float left = Mathf.Floor((_grid.X - ScreenWidth) / 2), top = Mathf.Floor(_grid.Y - ScreenHeight);
        if (frame.Results is { } results)
        {
            DrawResults(frame, results, left, Mathf.Floor((_grid.Y - ScreenHeight) / 2));
        }

        if (frame.Notice is { } notice)
        {
            DrawNotice(notice, left);
        }

        if (frame.Leaving != LeaveQuestion.None)
        {
            _pictures.Message(_control, left, top, "Leave the RACE?");
            _pictures.Window(_control, left + 168, top + 72, 40, 32);
            _pictures.Text(_control, left + 168, top + 73 + (frame.Leaving == LeaveQuestion.Yes ? 0 : LineHeight), "▶");
            _pictures.Text(_control, left + 176, top + 73, "YES");
            _pictures.Text(_control, left + 176, top + 73 + LineHeight, "NO");
        }
    }

    private void DrawRacing(HudRacing racing)
    {
        int right = (int)_grid.X, bottom = (int)_grid.Y;
        _pictures.Text(_control, 6, bottom - 20, $"{Ordinal(racing.Place)}/{racing.Racers}", Colors.White, Ink);
        HudParts.Boosts(_control, 7, bottom - 33, racing.Boosts);
        HudParts.Dives(_control, right, bottom, racing.Dives);
        HudParts.Balls(_control, _pictures.Ball, right, bottom, racing.Balls);

        // The map in a dark frame a pixel wide, two pixels from the corner
        var corner = new Vector2(right - MapWidth - 3, 3);
        _control.DrawRect(new Rect2(corner - Vector2.One, MapWidth + 2, MapHeight + 2), Ink);
        if (Map is { } map)
        {
            _control.DrawTextureRect(map, new Rect2(corner, MapWidth, MapHeight), false);
        }

        // The finish: a chequered flag on a pole
        var flag = corner + OnMap(_finish).Clamp(new Vector2(0, 8), new Vector2(MapWidth - 5, MapHeight - 1));
        _control.DrawRect(new Rect2(flag.X, flag.Y - 7, 1, 8), Ink);
        for (int i = 0; i < 12; i++)
        {
            _control.DrawRect(new Rect2(flag.X + 1 + i % 4, flag.Y - 7 + i / 4, 1, 1), (i % 4 + i / 4) % 2 == 1 ? Ink : Colors.White);
        }

        var you = corner + OnMap(racing.At).Clamp(Vector2.One, new Vector2(MapWidth - 2, MapHeight - 2));
        _control.DrawRect(new Rect2(you - Vector2.One, 3, 3), You);
    }

    private Vector2 OnMap(Vector2 at) => ((at - _course.Position) / _course.Size * new Vector2(MapWidth, MapHeight)).Floor();

    private void DrawNotice(string notice, float left)
    {
        // A countdown stands above the racer; a longer notice stands below, clear of them
        bool isCount = notice.Length <= 3;
        int text = _pictures.Width(notice), width = (text + (isCount ? 16 : 8) + 7) / 8 * 8;
        float x = left + (ScreenWidth - width) / 2 / 8 * 8, y = isCount ? 32 : _grid.Y - ScreenHeight + 96;
        _pictures.Window(_control, x, y, width, LineHeight);
        _pictures.Text(_control, x + (width - text) / 2, y, notice);
    }

    private void DrawResults(HudFrame frame, IReadOnlyList<ResultLine> results, float left, float top)
    {
        if (results.Count == 0)
        {
            return;
        }

        var shown = results.Skip(frame.Scroll).Take(ResultsShown).ToList();
        float x = left + ResultsLeft, y = top + ResultsTop;
        int height = shown.Count * LineHeight;
        _pictures.Window(_control, x, y, ResultsWidth, height);
        foreach (var (i, line) in shown.Index())
        {
            float at = y + i * LineHeight;
            if (line.IsMe)
            {
                _pictures.Text(_control, x + 2, at, "▶");
            }

            _pictures.Text(_control, x + 12, at, line.Place is { } place ? Ordinal(place) : "");
            _pictures.Text(_control, x + 44, at, line.Name);
            _pictures.Text(_control, x + ResultsWidth - 12 - _pictures.Width(line.Time), at, line.Time);
        }

        if (frame.Scroll > 0)
        {
            _pictures.Arrow(_control, x + ResultsWidth / 2 - 4, y - 14, frame.Frame, up: true);
        }

        if (frame.Scroll + shown.Count < results.Count)
        {
            _pictures.Arrow(_control, x + ResultsWidth / 2 - 4, y + height - 4, frame.Frame);
        }
        else if (frame.IsFinal)
        {
            _pictures.Arrow(_control, x + ResultsWidth - 8, y + height - 14, frame.Frame);
        }
    }

    private static string Ordinal(int place) => place + (place % 100 is >= 11 and <= 13 ? "th" : (place % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}
