// One race on a game server, as its racers' games share it. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Diagnostics;
using ADMG101.ModApi.Servers;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Where a race on a game server stands.</summary>
internal enum RaceState
{
    /// <summary>Waiting for every racer's game to stand still.</summary>
    Gathering,

    /// <summary>Under way, from the countdown on.</summary>
    Racing,

    /// <summary>Too few racers' games were free when it began; the ones that were wait for the next.</summary>
    CalledOff,

    /// <summary>Everyone still in it has finished, or its time is up.</summary>
    Over,
}

/// <summary>What a server's races are run with.</summary>
/// <param name="Course">The course they run on.</param>
/// <param name="Fewest">The fewest racers a race can start with.</param>
/// <param name="GridOrder">Puts a race's racers in the order they start in.</param>
/// <param name="Finished">Told each race's results once, with its round: those who finished first, then the rest.</param>
internal sealed record RaceRules(RaceCourse Course, int Fewest, Func<IReadOnlyList<string>, IReadOnlyList<string>> GridOrder,
    Action<MiniGameRound, IReadOnlyList<MiniGameResult>> Finished);

/// <summary>
/// A race that a server's round began. One racer's game, the driver, runs it a frame at a time inside its own frames; the others
/// only leave the keys their player holds. The race keeps to a clock of its own, so when the driver leaves, stalls or runs slowly,
/// the next game to notice takes over. No game waits for another's frame here: the lock is held to read and change a few values and,
/// once, to set the race up, and a game that finds another running the race goes on without it.
/// </summary>
internal sealed class RaceRound(MiniGameRound round, RaceRules rules)
{
    private const int LongestRace = 240, MostRacers = 16;

    // Shorter races, for tests
    private static readonly int TimeLimit = SharedRace.FramesPerSecond * (NumberFromEnvironment("RACE_SECONDS", LongestRace - 1) ?? LongestRace);

    // For tests: stand-ins make a race up to this many racers, and drive the players' boats too
    private static readonly int? StandIns = NumberFromEnvironment("RACE_STAND_INS", MostRacers);

    // A game that stopped or stalled as the race began says neither that it joined nor that it was busy
    private static readonly TimeSpan LongestGather = TimeSpan.FromSeconds(3);

    // How long the racers wait on the grid for the last window to show the race
    private static readonly TimeSpan LongestShow = TimeSpan.FromSeconds(5);

    // A frame of a game at the GBA's own speed, 59.7275 a second, which is the race's too
    private static readonly long FrameTicks = (long)(Stopwatch.Frequency / 59.7275);

    // The race is this late, three frames, before another game takes over from the driver
    private static readonly long LongestLate = 3 * FrameTicks;

    // A race later than this, as after the whole server stood still, goes on from there: catching up would run it at several times
    // its speed, on the keys held before
    private static readonly long LongestCatchUp = 2 * LongestLate;

    private readonly Lock _sync = new();
    private readonly long _made = Stopwatch.GetTimestamp();
    private readonly List<string> _joined = [];
    private readonly Dictionary<string, RacerLook> _looks = [];
    private readonly HashSet<string> _closed = [];
    private readonly HashSet<string> _missed = [];
    private RaceState _state = RaceState.Gathering;
    private volatile Running? _running;
    private IReadOnlyList<MiniGameResult> _results = [];

    // The race once it has begun. Only the game that holds IsStepping touches the race and the pilots; the keys are each racer's
    // own to write
    private sealed class Running(string[] racers, RacerLook[] looks, SharedRace race, RacePilot[] pilots)
    {
        public RacerLook[] Looks { get; } = looks;
        public string[] Racers { get; } = racers;
        public SharedRace Race { get; } = race;
        public RacePilot[] Pilots { get; } = pilots;
        public int[] Held { get; } = new int[racers.Length];
        public uint[] Numbers { get; } = new uint[racers.Length];
        public bool[] Shown { get; } = new bool[racers.Length];
        public ushort[] Keys { get; } = new ushort[Math.Max(racers.Length, pilots.Length)];
        public int Left;
        public string? Driver;
        // When the race's next frame is due
        public long Due = Stopwatch.GetTimestamp();
        public int IsStepping;
        public readonly long Began = Stopwatch.GetTimestamp();
        public bool HasStarted;
        public volatile Shot? Latest;
    }

    // A frame of the race as every racer's game sends it on: what all of them are told, and what only each one is
    private sealed record Shot(RaceFrame Frame, byte[] Packed, RacerOwn[] Own);

    /// <summary>
    /// A racer's game stands still, ready to race, and the others will see <paramref name="look"/>. False once the race has gone on
    /// without it.
    /// </summary>
    public bool TryJoin(string account, RacerLook look)
    {
        lock (_sync)
        {
            if (Gather() != RaceState.Gathering)
            {
                return false;
            }

            _joined.Add(account);
            _looks[account] = look;
            return true;
        }
    }

    /// <summary>A racer's game was busy, or its player stopped looking, so the race goes on without them.</summary>
    public void Miss(string account)
    {
        lock (_sync)
        {
            if (_state == RaceState.Gathering)
            {
                _joined.Remove(account);
                _missed.Add(account);
            }
        }
    }

    /// <summary>Where the race stands now.</summary>
    public RaceState Now()
    {
        lock (_sync)
        {
            return Gather();
        }
    }

    /// <summary>Everyone's results once the race is over: those who finished first, then the rest.</summary>
    public IReadOnlyList<MiniGameResult> Results
    {
        get
        {
            lock (_sync)
            {
                return _results;
            }
        }
    }

    /// <summary>What a racer's view opens with, or null until the race has begun.</summary>
    public RaceOpening? Opening(string account) => _running is { } running ? new RaceOpening(Array.IndexOf(running.Racers, account), running.Looks) : null;

    /// <summary>A racer's window shows the race; the countdown begins once every one does, or after a few seconds.</summary>
    public void Show(string account)
    {
        if (_running is { } running && Array.IndexOf(running.Racers, account) is var racer and >= 0)
        {
            Volatile.Write(ref running.Shown[racer], true);
        }
    }

    /// <summary>
    /// The race's newest frame for a racer: where the race stands, how they do in it, and the frame packed for their view, with
    /// the question they are asked. Null before the race's first frame.
    /// </summary>
    public (RacePhase Phase, RacerNow Now, object Shot, Func<LeaveQuestion, byte[]> Pack)? Latest(string account)
    {
        if (_running is not { Latest: { } shot } running)
        {
            return null;
        }

        int racer = Array.IndexOf(running.Racers, account);
        return (shot.Frame.Phase, shot.Frame.Racers[racer], shot, leaving => [.. shot.Packed, .. RaceFrame.Pack(shot.Own[racer] with { Leaving = leaving })]);
    }

    /// <summary>
    /// A racer closes the race for good. True for the last of them once the race is over: the round is theirs to end, with
    /// <see cref="Results"/>.
    /// </summary>
    public bool Close(string account)
    {
        lock (_sync)
        {
            _closed.Add(account);
            return _state == RaceState.Over && round.Players.All(player => _closed.Contains(player) || round.Left.Contains(player));
        }
    }

    /// <summary>
    /// A frame of a racer's game, with the keys its player holds (<see cref="BoatRace"/>'s and <see cref="RaceItems"/>') and the number
    /// of the controls they came in. The driver's frame is the race's too.
    /// </summary>
    public void Frame(string account, ushort held, uint number = 0)
    {
        if (_running is not { } running)
        {
            return;
        }

        if (Array.IndexOf(running.Racers, account) is var racer and >= 0)
        {
            Volatile.Write(ref running.Held[racer], held);
            Volatile.Write(ref running.Numbers[racer], number);
        }

        if (!IsDriver(running, account) || Interlocked.CompareExchange(ref running.IsStepping, 1, 0) != 0)
        {
            return;
        }

        try
        {
            // Another game may have taken over since the first look
            if (IsDriver(running, account) && !running.Race.IsOver)
            {
                Volatile.Write(ref running.Driver, account);
                Step(running);
                long now = Stopwatch.GetTimestamp();
                Volatile.Write(ref running.Due, Math.Clamp(running.Due + FrameTicks, now - LongestCatchUp, now + FrameTicks));
            }
        }
        finally
        {
            Volatile.Write(ref running.IsStepping, 0);
        }
    }

    private static bool IsDriver(Running running, string account) => Volatile.Read(ref running.Driver) is not { } driver || driver == account
        || Stopwatch.GetTimestamp() - Volatile.Read(ref running.Due) > LongestLate;

    private void Step(Running running)
    {
        var race = running.Race;
        var left = round.Left;
        for (; running.Left < left.Count; running.Left++)
        {
            int racer = Array.IndexOf(running.Racers, left[running.Left]);
            if (racer >= 0)
            {
                race.Leave(racer);
            }
        }

        if (!running.HasStarted)
        {
            running.HasStarted = Stopwatch.GetElapsedTime(running.Began) > LongestShow
                || !running.Racers.Where((_, i) => !Volatile.Read(ref running.Shown[i]) && !race.Rider(i).IsOut).Any();
            if (!running.HasStarted)
            {
                Publish(running, waiting: true);
                return;
            }
        }

        if (running.Pilots.Length == 0)
        {
            for (int i = 0; i < running.Keys.Length; i++)
            {
                running.Keys[i] = (ushort)Volatile.Read(ref running.Held[i]);
            }
        }
        else if (!race.IsCountingDown)
        {
            for (int i = 0; i < running.Keys.Length; i++)
            {
                running.Keys[i] = running.Pilots[i].Keys(race.Items, race.Rider(i), race.Frame);
            }
        }

        race.Step(running.Keys);
        Publish(running, waiting: false);
        if (!race.IsOver)
        {
            return;
        }

        IReadOnlyList<MiniGameResult> results = [.. race.Results().Where(result => result.Racer < running.Racers.Length)
            .Select(result => new MiniGameResult(running.Racers[result.Racer], result.Place, result.Time))];
        lock (_sync)
        {
            (_results, _state) = (results, RaceState.Over);
        }

        rules.Finished(round, results);
    }

    private static void Publish(Running running, bool waiting)
    {
        var race = running.Race;
        var frame = race.Snapshot();
        frame = waiting ? frame with { Phase = RacePhase.Waiting } : frame;
        running.Latest = new Shot(frame, frame.Pack(), [.. running.Racers.Select((_, i) =>
        {
            var rider = race.Rider(i);
            return new RacerOwn(Volatile.Read(ref running.Numbers[i]), LeaveQuestion.None, rider.Balls, rider.Dives, rider.DivingFrames, rider.Boat.Save());
        })]);
    }

    // Starts the race, or calls it off, once every game called has said whether it is in
    private RaceState Gather()
    {
        if (_state != RaceState.Gathering || _joined.Count + _missed.Count < round.Players.Count && Stopwatch.GetElapsedTime(_made) <= LongestGather)
        {
            return _state;
        }

        if (_joined.Count < rules.Fewest)
        {
            return _state = RaceState.CalledOff;
        }

        string[] racers = [.. rules.GridOrder(_joined)];
        int all = Math.Max(racers.Length, StandIns ?? 0), seed = Random.Shared.Next();
        var rings = rules.Course.Rings.Select(ring => (ring.X, ring.Y)).ToList();
        RacerLook[] looks = [.. racers.Select(racer => _looks[racer]), .. Enumerable.Range(1, all - racers.Length).Select(i => _looks[racers[0]] with { Name = $"TEST{i}" })];
        _running = new Running(racers, looks, new SharedRace(rules.Course, all, TimeLimit, seed),
            StandIns is null ? [] : [.. Enumerable.Range(1, all).Select(i => new RacePilot(rings, rules.Course.Walls.IsWall, seed + i))]);
        return _state = RaceState.Racing;
    }

    private static int? NumberFromEnvironment(string name, int most) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out int number) && number > 0 && number <= most ? number : null;
}
