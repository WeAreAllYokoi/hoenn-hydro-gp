// The server's frames on a player's PC, and which of them to draw. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Diagnostics;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Tells the time on this PC, counted in a round's frames.</summary>
internal static class ViewClock
{
    /// <summary>The frames a second.</summary>
    public const double Rate = 59.7275;

    public static double Now => Stopwatch.GetTimestamp() * Rate / Stopwatch.Frequency;
}

/// <summary>A moment of a round, between two frames from the server.</summary>
/// <param name="At">The moment, on the server's clock.</param>
/// <param name="Part">How far it is from <paramref name="From"/> to <paramref name="To"/>.</param>
/// <param name="Passed">The frames since the last moment drawn. Each is passed once, so a hit in it shows once.</param>
internal sealed record Moment<T>(double At, T From, T To, float Part, IReadOnlyList<T> Passed);

/// <summary>
/// Keeps the last frames from the server and says what moment to draw: a tenth of a second behind the newest, so that there is a
/// frame on each side of it as long as none comes later than that.
/// </summary>
internal sealed class ServerFrames<T> where T : class
{
    // How many frames behind the moment drawn is
    private const double Behind = 6;

    // Frames kept to draw between, and how many of the last tell how far the server's clock is ahead
    private const int Kept = 90, Timed = 30;

    private readonly List<(long At, T Frame)> _frames = [];
    private readonly Queue<double> _offsets = new();
    private double _ahead = double.NegativeInfinity, _drawn;

    /// <summary>The last frame that arrived, or null when none has.</summary>
    public T? Newest => _frames.Count > 0 ? _frames[^1].Frame : null;

    /// <summary>Takes a frame the server sent at its frame <paramref name="at"/>.</summary>
    public void Add(long at, T frame)
    {
        // How far the server's clock is ahead of this PC's: the quickest of the last frames tell it best. When it falls behind for good,
        // after a stall or on a slower route, the others are drawn at half speed at the least until they're in time again
        _offsets.Enqueue(at - ViewClock.Now);
        if (_offsets.Count > Timed)
        {
            _offsets.Dequeue();
        }

        double ahead = _offsets.Max();
        _ahead = ahead > _ahead ? ahead : _ahead - Math.Min((_ahead - ahead) * 0.05, 0.5);
        _frames.Add((at, frame));
        if (_frames.Count > Kept)
        {
            _frames.RemoveAt(0);
        }
    }

    /// <summary>The moment to draw now. Ask once a picture, and only when there is a <see cref="Newest"/> frame.</summary>
    public Moment<T> Next()
    {
        double at = Math.Min(ViewClock.Now + _ahead - Behind, _frames[^1].At);
        List<T> passed = [.. _frames.Where(kept => kept.At > _drawn && kept.At <= at).Select(kept => kept.Frame)];
        _drawn = at;
        int next = _frames.FindIndex(kept => kept.At > at);
        if (next <= 0)
        {
            var only = _frames[next < 0 ? ^1 : 0].Frame;
            return new Moment<T>(at, only, only, 0, passed);
        }

        var ((from, first), (to, second)) = (_frames[next - 1], _frames[next]);
        return new Moment<T>(at, first, second, (float)((at - from) / Math.Max(1, to - from)), passed);
    }
}
