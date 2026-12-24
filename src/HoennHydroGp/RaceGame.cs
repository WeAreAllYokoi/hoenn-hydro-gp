// The race (SharedRace.cs) as a game server's round runs it. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using EmeraldExpansion.Sdk.MiniGames;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>The keys a racer holds (<see cref="BoatRace"/>'s and <see cref="RaceItems"/>'), and the number of the controls they came in.</summary>
internal readonly record struct RaceKeys(ushort Held, uint Number);

/// <summary>A frame as it goes to the racers' PCs: what all are told, and what each is told alone.</summary>
internal sealed record RaceShot(RaceFrame Frame, byte[] Shared, IReadOnlyList<RacerOwn> Own)
{
    /// <summary>What racer <paramref name="racer"/>'s PC is sent.</summary>
    public byte[] For(int racer, LeaveQuestion leaving) => [.. Shared, .. (Own[racer] with { Leaving = leaving }).Pack()];
}

/// <summary>One race of a server's round, from its countdown until everyone still in it has finished or its time is up.</summary>
internal sealed class RaceGame : ISharedGame<RaceKeys, RaceShot>
{
    private const int LongestRace = 240, MostRacers = 16;

    // Shorter races, for tests
    private static readonly int s_timeLimit = SharedRace.FramesPerSecond * (NumberFromEnvironment("RACE_SECONDS", LongestRace - 1) ?? LongestRace);

    // For tests: stand-ins make a race up to this many racers, and drive the players' boats too
    private static readonly int? s_standIns = NumberFromEnvironment("RACE_STAND_INS", MostRacers);

    private readonly int _racers;
    private readonly SharedRace _race;
    private readonly RacePilot[] _pilots;
    private readonly ushort[] _keys;

    public RaceGame(RaceCourse course, int racers, int seed)
    {
        int all = WithStandIns(racers);
        (_racers, _race, _keys) = (racers, new SharedRace(course, all, s_timeLimit, seed), new ushort[all]);
        var rings = course.Rings.Select(ring => (ring.X, ring.Y)).ToList();
        _pilots = s_standIns is null ? [] : [.. Enumerable.Range(1, all).Select(i => new RacePilot(rings, course.Walls.IsWall, seed + i))];
    }

    /// <inheritdoc/>
    public bool IsOver => _race.IsOver;

    /// <summary>How many boats a race of <paramref name="racers"/> players has: more only in a test with stand-ins.</summary>
    public static int WithStandIns(int racers) => Math.Max(racers, s_standIns ?? 0);

    /// <inheritdoc/>
    public void Leave(int player) => _race.Leave(player);

    /// <inheritdoc/>
    public void Step(ReadOnlySpan<RaceKeys> controls)
    {
        if (_pilots.Length == 0)
        {
            for (int racer = 0; racer < _racers; racer++)
            {
                _keys[racer] = controls[racer].Held;
            }
        }
        else if (!_race.IsCountingDown)
        {
            foreach (var (i, pilot) in _pilots.Index())
            {
                _keys[i] = pilot.Keys(_race.Items, _race.Rider(i), _race.Frame);
            }
        }

        _race.Step(_keys);
    }

    /// <inheritdoc/>
    public RaceShot Snapshot(ReadOnlySpan<RaceKeys> controls, bool isWaiting)
    {
        var frame = _race.Snapshot();
        frame = isWaiting ? frame with { Phase = RacePhase.Waiting } : frame;
        var own = new RacerOwn[_racers];
        for (int racer = 0; racer < _racers; racer++)
        {
            var rider = _race.Rider(racer);
            own[racer] = new RacerOwn(controls[racer].Number, LeaveQuestion.None, rider.Balls, rider.Dives, rider.DivingFrames, rider.Boat.Save());
        }

        return new RaceShot(frame, frame.Pack(), own);
    }

    /// <summary>The players' results: those who finished first, then the rest.</summary>
    public IReadOnlyList<SharedGameResult> Results() =>
        [.. _race.Results().Where(result => result.Racer < _racers).Select(result => new SharedGameResult(result.Racer, result.Place, result.Time))];

    private static int? NumberFromEnvironment(string name, int most) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out int number) && number > 0 && number <= most ? number : null;
}
