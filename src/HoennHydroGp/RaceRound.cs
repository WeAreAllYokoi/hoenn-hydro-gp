// One race on a game server, as its racers' games share it. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Diagnostics;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Where a race on a game server stands.</summary>
internal enum RaceState
{
    /// <summary>Waiting for every racer's game to stand still.</summary>
    Gathering,

    /// <summary>Under way.</summary>
    Racing,

    /// <summary>Too few racers' games were free when it began; the ones that were wait for the next.</summary>
    CalledOff,

    /// <summary>Run out of time.</summary>
    Over,
}

/// <summary>
/// A race that a server's round began. Every racer's game asks it on its own thread, so all of it is under one lock, held only to
/// read and change these few values. Nothing runs on a timer: the race moves on when a game asks.
/// </summary>
internal sealed class RaceRound(int called, int fewest)
{
    private const int LongestRace = 240;

    /// <summary>How long a race lasts at most.</summary>
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(
        int.TryParse(Environment.GetEnvironmentVariable("RACE_SECONDS"), out int seconds) && seconds is > 0 and < LongestRace ? seconds : LongestRace);

    // A game that stopped or stalled as the race began says neither that it joined nor that it was busy
    private static readonly TimeSpan LongestGather = TimeSpan.FromSeconds(3);

    private readonly Lock _sync = new();
    private readonly long _made = Stopwatch.GetTimestamp();
    private RaceState _state = RaceState.Gathering;
    private long _began;
    private readonly HashSet<object> _joined = [], _missed = [];

    /// <summary>A racer's game stands still, ready to race. False once the race has gone on without it.</summary>
    public bool TryJoin(object racer)
    {
        lock (_sync)
        {
            if (Advance() != RaceState.Gathering)
            {
                return false;
            }

            _joined.Add(racer);
            return true;
        }
    }

    /// <summary>A racer's game was busy, or its player stopped looking, so the race goes on without them.</summary>
    public void Miss(object racer)
    {
        lock (_sync)
        {
            _joined.Remove(racer);
            _missed.Add(racer);
        }
    }

    /// <summary>Where the race stands now.</summary>
    public RaceState Now()
    {
        lock (_sync)
        {
            return Advance();
        }
    }

    private RaceState Advance()
    {
        if (_state == RaceState.Gathering && (_joined.Count + _missed.Count >= called || Stopwatch.GetElapsedTime(_made) > LongestGather))
        {
            _state = _joined.Count >= fewest ? RaceState.Racing : RaceState.CalledOff;
            _began = Stopwatch.GetTimestamp();
        }
        else if (_state == RaceState.Racing && Stopwatch.GetElapsedTime(_began) > TimeLimit)
        {
            _state = RaceState.Over;
        }

        return _state;
    }
}
