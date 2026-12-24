// The battle royale's circle: where it is, where it drifts next and who is outside it. The rest of the round is in Royale.cs.

namespace EmeraldExpansion.Mods.WaterRace;

internal sealed partial class Royale
{
    /// <summary>The circle now, and where it is drifting to.</summary>
    public (float X, float Y, float Radius) Circle { get; private set; }
    public (float X, float Y, float Radius) NextCircle { get; private set; }

    /// <summary>Frames until the circle gets to <see cref="NextCircle"/> and turns for another place.</summary>
    public int FramesToTurn => Stage < Settings.Stages.Count ? Settings.Stages[Stage].Frames - _moved : 0;

    private void MoveCircle()
    {
        if (Stage >= Settings.Stages.Count) return;
        var stage = Settings.Stages[Stage];
        _moved++;
        float t = Math.Min(1f, (float)_moved / stage.Frames);
        Circle = (Lerp(_from.X, NextCircle.X, t), Lerp(_from.Y, NextCircle.Y, t), Lerp(_from.Radius, NextCircle.Radius, t));
        if (_moved < stage.Frames) return;
        _moved = 0;
        Stage++;
        _last = (_from.X, _from.Y);
        _from = Circle;
        if (Stage < Settings.Stages.Count) NextCircle = Drift(Circle, Settings.Stages[Stage]);
    }

    // Where a stage takes the circle: past the landing of a ramp whose foot is in it now, or else near it, so that the ramp is the way to
    // follow it. With no such ramp, or in a stage that keeps to one stretch of water, to a spot with nothing but water between,
    // or failing that anywhere
    private (float X, float Y, float Radius) Drift((float X, float Y, float Radius) c, CircleStage stage)
    {
        if (stage.CrossesLand && _ramps.Count > 0)
        {
            for (int tries = 0; tries < 400; tries++)
            {
                var ramp = _ramps[_random.Next(_ramps.Count)];
                if (Distance(ramp.X, ramp.Y, c.X, c.Y) > (tries < 200 ? c.Radius * 0.8f : c.Radius + 250)) continue;
                var (x, y) = ramp.At(ramp.Length + 40 + _random.Next(300), _random.Next(-120, 121));
                float far = Distance(x, y, c.X, c.Y);
                // Not back the way it came, unless there's no other
                bool isBack = (x - c.X) * (c.X - _last.X) + (y - c.Y) * (c.Y - _last.Y) < 0;
                if (far < Settings.LeastDrift || far > Settings.MostDrift || (isBack && tries < 350) || !IsMiddle(x, y)) continue;
                return (x, y, stage.Radius);
            }
        }

        for (int tries = 0; tries < 800; tries++)
        {
            float far = (stage.CrossesLand ? Settings.MostDrift : Settings.LastDrift) * (1 - tries % 400 / 600f);
            var (sin, cos) = MathF.SinCos(_random.NextSingle() * MathF.Tau);
            var (x, y) = (c.X + cos * far, c.Y + sin * far);
            if (IsMiddle(x, y) && (tries >= 400 || IsWaterBetween(c.X, c.Y, x, y))) return (x, y, stage.Radius);
        }

        return (c.X, c.Y, stage.Radius);
    }

    // Open water that no ramp stands on
    private bool IsFree(float x, float y, int clear) => Open((int)x, (int)y, clear) && !_ramps.Any(ramp => ramp.Covers(x, y));

    // Open water among the islands, inside the round's area, for the circle's middle
    private bool IsMiddle(float x, float y) => x >= _area.X0 && x < _area.X1 && y >= _area.Y0 && y < _area.Y1
        && Open((int)x, (int)y, 24) && !_isOffCourse((int)x, (int)y);

    private bool IsWaterBetween(float ax, float ay, float bx, float by)
    {
        int steps = (int)(Distance(ax, ay, bx, by) / 4) + 1;
        return Enumerable.Range(0, steps + 1).All(i => Open((int)Lerp(ax, bx, (float)i / steps), (int)Lerp(ay, by, (float)i / steps), 8));
    }

    private static float Distance(float ax, float ay, float bx, float by) => MathF.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    private (int X0, int Y0, int X1, int Y1) _area;
    // Where the stage the circle is in began, and the one before
    private (float X, float Y, float Radius) _from;
    private (float X, float Y) _last;
    private int _moved;

    /// <summary>Health lost each second outside the circle, now.</summary>
    public float StormDamage => Settings.Stages[Math.Min(Stage, Settings.Stages.Count - 1)].DamagePerSecond;

    public bool IsOutside(RoyaleRider r)
    {
        var (x, y) = r.At;
        float dx = x - Circle.X, dy = y - Circle.Y;
        return dx * dx + dy * dy > Circle.Radius * Circle.Radius;
    }
}
