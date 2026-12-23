// A stand-in rider for the battle royale's tests.

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A stand-in rider for tests: roams the circle, follows it by water and over the ramps when it gets near the edge, rams a
/// rider close ahead, throws
/// when it can, and dives when a ball is about to reach it.
/// </summary>
internal sealed class RoyalePilot
{
    private readonly Random _random;

    public RoyalePilot(int seed) => _random = new Random(seed);
    private (float X, float Y) _goal;
    private int _goalFrames, _stuck;
    private bool _follows;
    private (float X, float Y) _last;

    private static float Distance(RoyaleRider a, RoyaleRider b)
    {
        var (ax, ay) = a.At;
        var (bx, by) = b.At;
        return (ax - bx) * (ax - bx) + (ay - by) * (ay - by);
    }

    public ushort Keys(Royale round, RoyaleRider me)
    {
        if (me.IsOut) return 0;
        var (x, y) = me.At;
        var c = round.Circle;
        if (--_goalFrames <= 0 || (x - _goal.X) * (x - _goal.X) + (y - _goal.Y) * (y - _goal.Y) < 400 || round.IsOutside(me))
        {
            double a = _random.NextDouble() * Math.PI * 2, d = Math.Sqrt(_random.NextDouble()) * Math.Max(8, c.Radius * 0.7f);
            _goal = (c.X + (float)(Math.Cos(a) * d), c.Y + (float)(Math.Sin(a) * d));
            _goalFrames = 240 + _random.Next(240);
        }
        // Stuck on a shore: turn hard for a while
        if (round.Frame % 30 == 0)
        {
            _stuck = (x - _last.X) * (x - _last.X) + (y - _last.Y) * (y - _last.Y) < 4 ? 45 : Math.Max(0, _stuck - 30);
            _last = (x, y);
        }
        ushort keys = BoatRace.KeyA;
        if (_stuck > 0)
        {
            _stuck--;
            return (ushort)(keys | BoatRace.KeyRight);
        }
        // Near the edge the circle is leaving, or cut off from it by land, the way to where it is going
        float off = MathF.Sqrt((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y));
        _follows = off > c.Radius * (_follows ? 0.45f : 0.7f);
        var heading = _goal;
        if (_follows && round.Routes.From(x, y, round.Ramps) is var (wx, wy, ramp))
        {
            heading = (wx, wy);
            // Waits for a ramp that is down
            if (ramp >= 0 && round.SunkFrames(ramp) > 20 && (wx - x) * (wx - x) + (wy - y) * (wy - y) < 70 * 70) keys = 0;
        }

        var (fx, fy) = Royale.Forward(me.Boat);
        float gx = heading.X - x, gy = heading.Y - y;
        float cross = fx * gy - fy * gx;
        if (cross > 0.15f * MathF.Sqrt(gx * gx + gy * gy)) keys |= BoatRace.KeyRight;
        else if (cross < -0.15f * MathF.Sqrt(gx * gx + gy * gy)) keys |= BoatRace.KeyLeft;
        foreach (var o in round.Riders)
        {
            if (o == me || o.IsOut) continue;
            var (ox, oy) = o.At;
            float dx = ox - x, dy = oy - y, d = MathF.Sqrt(dx * dx + dy * dy);
            if (d < 40 && d > 1 && (dx * fx + dy * fy) / d > 0.8f && _random.Next(20) == 0) keys |= Royale.KeyRam;
        }
        if (me.Balls > 0 && _random.Next(90) == 0 && round.TargetFor(me) is not null) keys |= Royale.KeyThrow;
        if (me.Electrodes > 0 && _random.Next(60) == 0 && round.TargetFor(me) is { } t && Distance(me, t) < 60 * 60) keys |= Royale.KeyElectrode;
        // Dive under a ball about to arrive, or a rider ramming close by
        if (me.Dives == 0) return keys;
        foreach (var b in round.Balls)
        {
            if (b.Target == me.Id && (b.X - x) * (b.X - x) + (b.Y - y) * (b.Y - y) < 30 * 30 && _random.Next(3) == 0) keys |= Royale.KeyDive;
        }
        foreach (var o in round.Riders)
        {
            if (o == me || o.IsOut || !o.IsRamming) continue;
            var (ox, oy) = o.At;
            if ((ox - x) * (ox - x) + (oy - y) * (oy - y) < 25 * 25 && _random.Next(4) == 0) keys |= Royale.KeyDive;
        }
        return keys;
    }
}
