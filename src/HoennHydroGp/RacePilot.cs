// A stand-in racer for the race's tests: drives the rings in order, throws Poké Balls and dives.

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A stand-in racer for tests: steers for the middle of its next ring, eases off the engine now and then so it isn't
/// always flat out, throws when it has a ball and someone to throw at, and dives when a ball is about to reach it.
/// </summary>
internal sealed class RacePilot(IReadOnlyList<(float X, float Y)> rings, int seed)
{
    // The pilot counts a ring passed within this many pixels of its middle (the view's RingReach in pixels)
    private const float Reach = 18;
    private readonly Random _random = new(seed);
    private int _stuck, _coast;
    private (float X, float Y) _last;

    /// <summary>The ring it heads for next (rings.Count once it has passed them all).</summary>
    public int NextRing { get; private set; }

    public void Restart() => (NextRing, _stuck, _coast) = (0, 0, 0);

    public ushort Keys(RaceItems items, ItemRider me, int frame)
    {
        var (x, y) = me.At;
        if (NextRing < rings.Count)
        {
            var (rx, ry) = rings[NextRing];
            if ((rx - x) * (rx - x) + (ry - y) * (ry - y) < Reach * Reach) NextRing++;
        }
        if (NextRing >= rings.Count) return 0;
        // Stuck on a shore: turn hard for a while
        if (frame % 30 == 0)
        {
            _stuck = (x - _last.X) * (x - _last.X) + (y - _last.Y) * (y - _last.Y) < 4 ? 45 : Math.Max(0, _stuck - 30);
            _last = (x, y);
        }
        if (_stuck > 0)
        {
            _stuck--;
            return BoatRace.KeyA | BoatRace.KeyRight;
        }
        // Off the engine for a moment now and then
        if (_coast > 0) _coast--;
        else if (_random.Next(120) == 0) _coast = 10 + _random.Next(20);
        ushort keys = _coast > 0 ? (ushort)0 : BoatRace.KeyA;
        var (gx, gy) = (rings[NextRing].X - x, rings[NextRing].Y - y);
        var (fx, fy) = me.Forward;
        float cross = fx * gy - fy * gx, d = MathF.Sqrt(gx * gx + gy * gy);
        if (cross > 0.1f * d) keys |= BoatRace.KeyRight;
        else if (cross < -0.1f * d) keys |= BoatRace.KeyLeft;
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
}
