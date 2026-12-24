// Ramps on the course, and the jump one gives a boat: over land to other water, or out to the open sea. They work on any boat of
// BoatRace's; so far the battle royale has them. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Text.Json;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A ramp: the middle of its foot in the race's pixels, the way it points in degrees (0 is up the map), and how far from its foot a
/// boat comes down. The way is the same for every boat, so where they land can be checked once (<see cref="IsClear"/>).
/// </summary>
internal readonly record struct Ramp(float X, float Y, int Degrees, float Length)
{
    /// <summary>Half its width, how long its slope is and how high that ends, in pixels.</summary>
    public const float HalfWidth = 22, Run = 30, Rise = 13;

    // A boat gets on anywhere on the slope, heading up it at least this much: any way but straight across or down
    private const float LeastHeading = 0.1f;

    // Water a boat needs round where it comes down
    private const float Clear = 6;

    /// <summary>The way it points, as a unit vector.</summary>
    public (float X, float Y) Way
    {
        get
        {
            var (sin, cos) = MathF.SinCos(Degrees * MathF.PI / 180);
            return (sin, -cos);
        }
    }

    /// <summary>A point's place on it: how far up from the foot, and how far to the right of its middle.</summary>
    public (float Along, float Across) Of(float x, float y)
    {
        var (dx, dy) = Way;
        return ((x - X) * dx + (y - Y) * dy, (y - Y) * dx - (x - X) * dy);
    }

    /// <summary>The point <paramref name="along"/> up from the foot and <paramref name="across"/> to the right.</summary>
    public (float X, float Y) At(float along, float across)
    {
        var (dx, dy) = Way;
        return (X + dx * along - dy * across, Y + dy * along + dx * across);
    }

    /// <summary>Whether a thing floating at a point would touch it.</summary>
    public bool Covers(float x, float y)
    {
        const float room = 10;
        var (along, across) = Of(x, y);
        return along is > -room and < Run + room && MathF.Abs(across) < HalfWidth + room;
    }

    /// <summary>Whether a boat drives onto it now, from the front or a side.</summary>
    public bool Takes(BoatRace boat)
    {
        var (along, across) = Of(boat.Ship.X / 256f, boat.Ship.Z / 256f);
        if (along is < 0 or > Run || MathF.Abs(across) > HalfWidth)
        {
            return false;
        }

        var (dx, dy) = Way;
        float vx = boat.Velocity.X / 256f, vy = boat.Velocity.Z / 256f, speed = MathF.Sqrt(vx * vx + vy * vy);
        return speed > 0.1f && (vx * dx + vy * dy) / speed >= LeastHeading;
    }

    /// <summary>Whether there is water before its foot and wherever a boat can come down.</summary>
    public bool IsClear(Func<int, int, bool> isWall)
    {
        for (float across = -HalfWidth - Clear; across <= HalfWidth + Clear; across += 2)
        {
            foreach (float middle in new[] { 0, Length })
            {
                for (float along = middle - Clear; along <= middle + Clear; along += 2)
                {
                    var (x, y) = At(along, across);
                    if (isWall((int)MathF.Floor(x), (int)MathF.Floor(y)))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private sealed record Place(float X, float Z, int Heading, float Length);

    /// <summary>The ramps in ramps.json's bytes, whose lengths are the course builder's units, on the course with these walls.</summary>
    public static IReadOnlyList<Ramp> Read(byte[] ramps, CourseWalls walls)
    {
        const float unitsPerBlock = 8 * RaceCourse.UnitsPerPixel;
        return [.. (JsonSerializer.Deserialize<Place[]>(ramps, JsonSerializerOptions.Web) ?? []).Select(place => new Ramp(
            (place.X - walls.Left * unitsPerBlock) / RaceCourse.UnitsPerPixel, (place.Z - walls.Top * unitsPerBlock) / RaceCourse.UnitsPerPixel,
            place.Heading, place.Length / RaceCourse.UnitsPerPixel))];
    }
}

/// <summary>Where a boat is in a jump: the ramp's number, how far along and across it, how fast, and for how many frames.</summary>
internal readonly record struct JumpNow(int Ramp, float Along, float Across, float Speed, int Frames);

/// <summary>
/// A boat's way up a ramp and through the air, a frame at a time in place of its own <see cref="BoatRace.Step"/>: straight on, over
/// anything, until it comes down. The boat's keys, boosts and hits wait meanwhile.
/// </summary>
internal sealed class Jump
{
    // The least speed it goes at, in pixels a frame; how much higher than the ramp's end it flies, and that for each pixel of its way
    // through the air, since a long jump is over more; and how fast the boat turns the ramp's way, in degrees a frame
    private const float LeastSpeed = 3, LeastPeak = 10, PeakPerPixel = 0.1f;
    private const int Turn = 6;

    // Frames a boat that gets on part way up takes to be lifted to the slope
    private const int Lift = 6;

    private readonly Ramp _ramp;
    private readonly float _across, _speed;
    private float _along;
    private int _frames;

    /// <summary>The jump boat <paramref name="boat"/> begins on <paramref name="ramp"/>, the course's number <paramref name="number"/>.</summary>
    public Jump(int number, Ramp ramp, BoatRace boat)
    {
        (Number, _ramp) = (number, ramp);
        (_along, _across) = ramp.Of(boat.Ship.X / 256f, boat.Ship.Z / 256f);
        var (dx, dy) = ramp.Way;
        _speed = Math.Max(LeastSpeed, (boat.Velocity.X * dx + boat.Velocity.Z * dy) / 256f);
    }

    private Jump(JumpNow now, Ramp ramp) => (Number, _ramp, _along, _across, _speed, _frames) = (now.Ramp, ramp, now.Along, now.Across, now.Speed, now.Frames);

    /// <summary>The ramp's number on the course.</summary>
    public int Number { get; }

    /// <summary>All that the rest of the jump depends on, for <see cref="Of"/>.</summary>
    public JumpNow Now => new(Number, _along, _across, _speed, _frames);

    /// <summary>The jump that was <paramref name="now"/>, on a course with these ramps.</summary>
    public static Jump Of(JumpNow now, IReadOnlyList<Ramp> ramps) => new(now, ramps[now.Ramp]);

    /// <summary>How high the boat is over the water, in pixels.</summary>
    public float Height
    {
        get
        {
            if (_along < Ramp.Run)
            {
                return Ramp.Rise * Math.Max(0, _along) / Ramp.Run * Math.Min(1, (float)_frames / Lift);
            }

            float flight = _ramp.Length - Ramp.Run, t = (_along - Ramp.Run) / flight;
            return Math.Max(0, Ramp.Rise * (1 - t) + (LeastPeak + PeakPerPixel * flight) * 4 * t * (1 - t));
        }
    }

    /// <summary>Moves the boat on a frame. False once it is down, and moves by itself again.</summary>
    public bool Step(BoatRace boat)
    {
        _frames++;
        _along = Math.Min(_along + _speed, _ramp.Length);
        var (x, y) = _ramp.At(_along, _across);
        var to = new Vec((int)(x * 256), 0, (int)(y * 256));
        boat.PreRotateCamera += to - boat.Ship;
        boat.Ship = to;
        var (dx, dy) = _ramp.Way;
        boat.Velocity = new Vec((int)(dx * _speed * 256), 0, (int)(dy * _speed * 256));
        int turn = ((_ramp.Degrees - boat.CameraDegrees) % 360 + 540) % 360 - 180;
        boat.CameraDegrees = (boat.CameraDegrees + Math.Clamp(turn, -Turn, Turn) + 360) % 360;
        return _along < _ramp.Length;
    }
}
