// The windows the race and the battle royale both show: the results, and the question whether to leave. Part of the race mod, CC BY-NC-SA
// 3.0 (LICENSE.md).

using ADMG101.ModApi.Views;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>A line of the results: a player's place, their name, and their time or what else stands at the end.</summary>
internal readonly record struct ResultLine(int? Place, string Name, string Detail, bool IsMe);

/// <summary>The part of the results that shows.</summary>
/// <param name="First">The first line to show.</param>
/// <param name="IsFinal">Whether everyone is in them, so A closes the last of them.</param>
/// <param name="Frame">The view's frame, which the arrows bob by.</param>
internal sealed record ResultsPage(IReadOnlyList<ResultLine> Lines, int First, bool IsFinal, int Frame);

/// <summary>Draws them with Emerald's own pictures, on a 240 x 160 screen whose corner is given.</summary>
internal static class HudWindows
{
    private const int Left = 24, Top = 24, Width = 192, LineHeight = 16, Shown = 8;

    /// <summary>The question, with YES and NO and the cursor at one of them.</summary>
    public static void Ask(EmeraldPictures pictures, CanvasItem on, float left, float top, string question, LeaveQuestion answer)
    {
        pictures.Message(on, left, top, question);
        pictures.Window(on, left + 168, top + 72, 40, 32);
        pictures.Text(on, left + 168, top + 73 + (answer == LeaveQuestion.Yes ? 0 : LineHeight), "▶");
        pictures.Text(on, left + 176, top + 73, "YES");
        pictures.Text(on, left + 176, top + 73 + LineHeight, "NO");
    }

    /// <summary>The results, eight lines at a time, with an arrow where there are more.</summary>
    public static void Results(EmeraldPictures pictures, CanvasItem on, float left, float top, ResultsPage page)
    {
        if (page.Lines.Count == 0)
        {
            return;
        }

        var shown = page.Lines.Skip(page.First).Take(Shown).ToList();
        float x = left + Left, y = top + Top;
        int height = shown.Count * LineHeight;
        pictures.Window(on, x, y, Width, height);
        foreach (var (i, line) in shown.Index())
        {
            float at = y + i * LineHeight;
            if (line.IsMe)
            {
                pictures.Text(on, x + 2, at, "▶");
            }

            pictures.Text(on, x + 12, at, line.Place is { } place ? Ordinal(place) : "");
            pictures.Text(on, x + 44, at, line.Name);
            pictures.Text(on, x + Width - 12 - pictures.Width(line.Detail), at, line.Detail);
        }

        if (page.First > 0)
        {
            pictures.Arrow(on, x + Width / 2 - 4, y - 14, page.Frame, up: true);
        }

        if (page.First + shown.Count < page.Lines.Count)
        {
            pictures.Arrow(on, x + Width / 2 - 4, y + height - 4, page.Frame);
        }
        else if (page.IsFinal)
        {
            pictures.Arrow(on, x + Width - 8, y + height - 14, page.Frame);
        }
    }

    public static string Ordinal(int place) => place + (place % 100 is >= 11 and <= 13 ? "th" : (place % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>Which line of the results is first, as the stick scrolls them.</summary>
    internal sealed class Scroll
    {
        private bool _isTilted;

        public int First { get; private set; }

        /// <summary>A frame of the controls, with this many lines to scroll through. Each tilt goes a line.</summary>
        public void Step(ViewControls controls, int lines)
        {
            float tilt = controls.LeftStick.Y;
            bool isTilted = Math.Abs(tilt) > 0.5f;
            int by = isTilted && !_isTilted ? -Math.Sign(tilt) : 0;
            _isTilted = isTilted;
            First = Math.Clamp(First + by, 0, Math.Max(0, lines - Shown));
        }
    }
}
