// The race that a round's racers share, on a game server: every boat, the rings, the items, the clock and the places. It knows
// nothing of the game or the server, so the same seed and controls always give the same race. Part of the race mod, CC BY-NC-SA 3.0
// (LICENSE.md).

using System.Globalization;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>A racer's result: their place and time in frames, or neither when they didn't finish.</summary>
internal readonly record struct RaceResult(int Racer, int? Place, int? Frames)
{
    /// <summary>The time as the race's clock shows it (<c>2:58.35</c>), or <c>-----</c>.</summary>
    public string Time => Frames is not { } frames ? "-----"
        : string.Create(CultureInfo.InvariantCulture, $"{frames / 3600}:{frames / 60 % 60:00}.{frames % 60 * 100 / 60:00}");
}

/// <summary>
/// One race, a frame at a time. Racers are numbered by their place on the starting grid. They wait out a countdown, then pass the
/// rings in order; the race is over once everyone still in it has passed the last, or when its time is up.
/// </summary>
internal sealed class SharedRace
{
    public const int FramesPerSecond = 60;

    /// <summary>3, 2, 1, a second each.</summary>
    public const int CountdownFrames = 3 * FramesPerSecond;

    // A ring is passed this close to its middle, from either side. Crossing its line beside it, no farther out than MissReach, is a
    // miss: the ring still has to be passed, and the rings in a row start again
    private const float RingReach = 18, MissReach = RingReach * 4;

    // Rings in a row that earn a boost
    private const int RingsPerBoost = 3;

    /// <summary>A wall hit faster than this splashes, in 8.8 fixed point: half a pixel a frame.</summary>
    public const int LeastSplash = 128;

    // A racer this many rings behind the first gets two items for one
    private const int FarBehind = 3;

    private sealed class Racer(ItemRider rider)
    {
        public ItemRider Rider { get; } = rider;
        public int Rings, InARow;
        // The side of the next ring's line the boat was on last frame: below 0 before it, above 0 past it
        public float Side;
        public int? FinishedAt;
    }

    private readonly RaceCourse _course;
    private readonly RaceItems _items;
    private readonly Racer[] _racers;
    private readonly ushort[] _keys;
    private readonly int _timeLimit;
    private int _countdown = CountdownFrames;

    public SharedRace(RaceCourse course, int racers, int timeLimit, int seed)
    {
        (_course, _timeLimit) = (course, timeLimit);
        _items = new RaceItems(course.Walls.IsWall, course.ItemSpots(racers), new RaceItemSettings(), seed);
        _racers = new Racer[racers];
        _keys = new ushort[racers];
        for (int i = 0; i < racers; i++)
        {
            var boat = new BoatRace(course.Walls.IsWall);
            var (x, y) = course.Start(i);
            boat.Reset(x, y, RaceCourse.StartDegrees);
            _racers[i] = new Racer(_items.Add(boat));
        }

        _items.Start();
    }

    /// <summary>The race's items, for the stand-ins, which look for someone to throw at.</summary>
    public RaceItems Items => _items;

    /// <summary>Frames since GO, which is the race's clock.</summary>
    public int Frame { get; private set; }

    /// <summary>Whether the racers still wait for GO.</summary>
    public bool IsCountingDown => _countdown > 0;

    public bool IsOver { get; private set; }

    /// <summary>A racer's boat and what they hold.</summary>
    public ItemRider Rider(int racer) => _racers[racer].Rider;

    /// <summary>How many of the race's rings a racer has passed.</summary>
    public int RingsPassed(int racer) => _racers[racer].Rings;

    /// <summary>Puts a racer at ring <paramref name="ring"/> with the ones before it passed, <paramref name="behind"/> places back (for tests).</summary>
    public void SkipTo(int racer, int ring, int behind)
    {
        var at = _course.Rings[ring];
        var (sin, cos) = MathF.SinCos(at.Heading * MathF.PI / 180);
        float back = 40 + 12 * (behind % 3);
        _racers[racer].Rings = ring;
        _racers[racer].Rider.Boat.Reset((int)(at.X - sin * back), (int)(at.Y + cos * back), (int)at.Heading);
    }

    /// <summary>
    /// The race as its view shows it: each racer's place goes by their time once they've finished, shared as in <see cref="Results"/>,
    /// then by the rings they've passed and how near they are to the next.
    /// </summary>
    public RaceFrame Snapshot()
    {
        var order = Enumerable.Range(0, _racers.Length).OrderBy(i => _racers[i].FinishedAt ?? int.MaxValue).ThenBy(i => _racers[i].Rider.IsOut)
            .ThenByDescending(i => _racers[i].Rings).ThenBy(ToNextRing).ToList();
        return new RaceFrame(IsOver ? RacePhase.Over : IsCountingDown ? RacePhase.Countdown : RacePhase.Racing, IsCountingDown ? _countdown : Frame,
            [.. _racers.Select((racer, i) => Now(racer, (racer.FinishedAt is { } time ? order.FindIndex(j => _racers[j].FinishedAt == time) : order.IndexOf(i)) + 1))],
            [.. _items.Pickups.Where(pickup => !pickup.Taken).Select(pickup => (pickup.Kind, _items.SpotOf(pickup).Ring, _items.SpotOf(pickup).Across))], [.. _items.Balls.Select(ball => (ball.X, ball.Y, ball.Thrower))]);
    }

    private RacerNow Now(Racer racer, int place)
    {
        var (rider, boat) = (racer.Rider, racer.Rider.Boat);
        var doing = (rider.IsOut ? RacerDoing.Out : 0) | (rider.IsDiving ? RacerDoing.Diving : 0) | (boat.Turbo ? RacerDoing.Turbo : 0)
            | (boat.Fired && !rider.IsOut ? RacerDoing.Fired : 0) | (_items.HitNow.Contains(rider.Id) ? RacerDoing.HitNow : 0)
            | (_items.ThrewNow.Contains(rider.Id) ? RacerDoing.ThrewNow : 0) | (boat.Bump > LeastSplash && !rider.IsOut ? RacerDoing.BumpedNow : 0)
            | (boat.IsDrifting && !rider.IsOut ? RacerDoing.Drifting : 0);
        return new RacerNow(boat.Ship.X, boat.Ship.Z, boat.CameraDegrees, boat.AngleOffset, doing, boat.BoostFrames, boat.SpinFrames, boat.SafeFrames, boat.Hits,
            racer.Rings, place, racer.FinishedAt ?? 0);
    }

    private float ToNextRing(int racer)
    {
        if (_racers[racer].Rings == _course.Rings.Count)
        {
            return 0;
        }

        var ring = _course.Rings[_racers[racer].Rings];
        var (x, y) = _racers[racer].Rider.At;
        return (x - ring.X) * (x - ring.X) + (y - ring.Y) * (y - ring.Y);
    }

    /// <summary>Takes a racer out of the race. One who has finished keeps their place.</summary>
    public void Leave(int racer) => _racers[racer].Rider.IsOut = true;

    /// <summary>One frame, with the keys each racer holds (BoatRace's, and RaceItems' for diving and throwing).</summary>
    public void Step(ReadOnlySpan<ushort> keys)
    {
        if (IsOver)
        {
            return;
        }

        if (IsCountingDown)
        {
            _countdown--;
            IsOver = Array.TrueForAll(_racers, racer => racer.Rider.IsOut);
            return;
        }

        Frame++;
        for (int i = 0; i < _racers.Length; i++)
        {
            _keys[i] = _racers[i].Rider.IsOut ? (ushort)0 : keys[i];
            if (!_racers[i].Rider.IsOut)
            {
                _racers[i].Rider.Boat.Step(_keys[i]);
            }
        }

        // One who has left before the finish isn't first any more
        int first = _racers.Where(racer => !racer.Rider.IsOut || racer.FinishedAt is not null).Select(racer => racer.Rings).DefaultIfEmpty().Max();
        _items.Step(_keys, rider => _racers[rider.Id].Rings <= first - FarBehind);
        foreach (var racer in _racers)
        {
            if (!racer.Rider.IsOut)
            {
                PassRing(racer);
            }
        }

        IsOver = Frame >= _timeLimit || Array.TrueForAll(_racers, racer => racer.Rider.IsOut);
    }

    /// <summary>
    /// Everyone's result: those who finished by their time, then the rest in the order of the grid. Racers who finish in the same
    /// frame share a place.
    /// </summary>
    public IReadOnlyList<RaceResult> Results()
    {
        var finished = _racers.Select(racer => racer.FinishedAt).OfType<int>().Order().ToList();
        return [.. _racers.Select((racer, i) => new RaceResult(i, racer.FinishedAt is { } at ? finished.IndexOf(at) + 1 : null, racer.FinishedAt))
            .OrderBy(result => result.Place ?? int.MaxValue).ThenBy(result => result.Racer)];
    }

    private void PassRing(Racer racer)
    {
        var ring = _course.Rings[racer.Rings];
        var (x, y) = racer.Rider.At;
        (x, y) = (x - ring.X, y - ring.Y);
        if (x * x + y * y < RingReach * RingReach)
        {
            racer.Side = 0;
            if (++racer.InARow % RingsPerBoost == 0)
            {
                racer.Rider.Boat.AddBoost();
            }

            if (++racer.Rings == _course.Rings.Count)
            {
                racer.FinishedAt = Frame;
                racer.Rider.IsOut = true;
            }

            return;
        }

        var (sin, cos) = MathF.SinCos(ring.Heading * MathF.PI / 180);
        float side = x * sin - y * cos, across = MathF.Abs(x * cos + y * sin);
        if (racer.Side * side < 0 && across < MissReach)
        {
            racer.InARow = 0;
        }

        racer.Side = side;
    }
}
