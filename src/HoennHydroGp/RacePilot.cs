// A stand-in racer for the race's tests: drives the rings in order, throws Poké Balls and dives.

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A stand-in racer for tests: steers for the middle of its next ring and around what is in the way, eases off the engine now and
/// then so it isn't always flat out, throws when it has a ball and someone to throw at, and dives when a ball is about to reach it.
/// It can still get stuck for a while, so not every stand-in finishes a race.
/// </summary>
internal sealed class RacePilot(IReadOnlyList<(float X, float Y)> rings, Func<int, int, bool> isWall, int seed)
{
    // The pilot counts a ring passed within this many pixels of its middle (the view's RingReach in pixels)
    private const float Reach = 18;
    // Frames it drives away from a shore
    private const int DriveClear = 40;
    // How far ahead it looks for rocks, and how much room it leaves to each side, in pixels
    private const float LookAhead = 60, Width = 6;
    private readonly Random _random = new(seed);
    private int _stuck, _coast;
    private ushort _away;
    private (float X, float Y) _last;

    /// <summary>The ring it heads for next (rings.Count once it has passed them all).</summary>
    public int NextRing { get; private set; }

    /// <summary>Heads for ring <paramref name="ring"/>.</summary>
    public void SkipTo(int ring) => (NextRing, _stuck, _coast) = (ring, 0, 0);

    public ushort Keys(RaceItems items, ItemRider me, int frame)
    {
        var (x, y) = me.At;
        if (NextRing < rings.Count)
        {
            var (rx, ry) = rings[NextRing];
            if ((rx - x) * (rx - x) + (ry - y) * (ry - y) < Reach * Reach) NextRing++;
        }
        if (NextRing >= rings.Count) return 0;
        // Stuck on a shore: turn away, to either side, then drive clear of it before heading for the ring again
        if (_stuck > 0) return --_stuck >= DriveClear ? _away : BoatRace.KeyA;
        if (frame % 30 == 0)
        {
            if ((x - _last.X) * (x - _last.X) + (y - _last.Y) * (y - _last.Y) < 4)
            {
                (_stuck, _away) = (DriveClear + 20 + _random.Next(40), _random.Next(2) == 0 ? BoatRace.KeyLeft : BoatRace.KeyRight);
            }
            _last = (x, y);
        }
        // Off the engine for a moment now and then
        if (_coast > 0) _coast--;
        else if (_random.Next(120) == 0) _coast = 10 + _random.Next(20);
        ushort keys = _coast > 0 ? (ushort)0 : BoatRace.KeyA;
        var (gx, gy) = (rings[NextRing].X - x, rings[NextRing].Y - y);
        float d = MathF.Sqrt(gx * gx + gy * gy);
        (gx, gy) = Clear(x, y, gx, gy, MathF.Min(d, LookAhead));
        var (fx, fy) = me.Forward;
        float cross = fx * gy - fy * gx;
        // Well to one side: off the engine, or it circles the ring at full speed and never comes inside its reach
        bool aside = fx * gx + fy * gy < 0.7f * d;
        if (aside) keys = 0;
        if (cross > 0.1f * d || aside && cross >= 0) keys |= BoatRace.KeyRight;
        else if (cross < -0.1f * d || aside) keys |= BoatRace.KeyLeft;
        if (me.Balls > 0 && _random.Next(60) == 0 && items.TargetFor(me) is not null) keys |= RaceItems.KeyThrow;
        if (me.Dives > 0)
        {
            foreach (var b in items.Balls)
            {
                if (b.Thrower == me.Id || (b.X - x) * (b.X - x) + (b.Y - y) * (b.Y - y) >= 30 * 30) continue;
                if (b.Target == me.Id || b.Target < 0) keys |= _random.Next(3) == 0 ? RaceItems.KeyDive : (ushort)0;
            }
        }
        return keys;
    }

    // The direction nearest the ring's that is open water for a way ahead; the ring's own when none is
    private (float X, float Y) Clear(float x, float y, float gx, float gy, float ahead)
    {
        float length = MathF.Sqrt(gx * gx + gy * gy);
        for (int turn = 0; turn <= 6; turn++)
        {
            foreach (int side in (int[])[1, -1])
            {
                var (sin, cos) = MathF.SinCos(side * turn * MathF.PI / 12);
                var (dx, dy) = (gx * cos - gy * sin, gx * sin + gy * cos);
                bool open = true;
                for (float at = 4; at <= ahead && open; at += 4)
                {
                    var (px, py) = (x + dx / length * at, y + dy / length * at);
                    // As wide as the boat, or it catches a rock's corner
                    var (wx, wy) = (-dy / length * Width, dx / length * Width);
                    open = !isWall((int)(px + wx), (int)(py + wy)) && !isWall((int)(px - wx), (int)(py - wy));
                }
                if (open) return (dx, dy);
            }
        }
        return (gx, gy);
    }
}
