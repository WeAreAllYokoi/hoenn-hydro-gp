using System.Diagnostics;
using ADMG101.ModApi.Servers;
using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

public class RaceRoundTests
{
    private readonly List<string> _left = [];
    private Action? _onRead;
    private readonly List<IReadOnlyList<MiniGameResult>> _finished = [];

    [Fact]
    public void TheRaceBeginsOnceEveryoneCalledHasAnswered()
    {
        var race = Race("a", "b", "c");
        Assert.True(race.TryJoin("a", Look("a")));
        Assert.True(race.TryJoin("b", Look("b")));
        Assert.Equal(RaceState.Gathering, race.Now());
        race.Miss("c");
        Assert.Equal(RaceState.Racing, race.Now());
        Assert.False(race.TryJoin("c", Look("c")));
    }

    [Fact]
    public void TooFewRacersCallsItOff()
    {
        var race = Race("a", "b");
        Assert.True(race.TryJoin("a", Look("a")));
        race.Miss("b");
        Assert.Equal(RaceState.CalledOff, race.Now());
    }

    [Fact]
    public void ARacerWhoLeavesIsOutAndTheLastOneRacesOn()
    {
        var race = Race("a", "b");
        Join(race, "a", "b");
        Frames(race, SharedRace.CountdownFrames + 10, "a", "b");
        _left.Add("a");
        // The game that ran the race is gone: the other takes over once the race is three frames late
        Thread.Sleep(80);
        Frames(race, 10, "b");
        Assert.Equal(RaceState.Racing, race.Now());
        Assert.Empty(_finished);
        _left.Add("b");
        Frames(race, 1, "b");
        Assert.Equal(RaceState.Over, race.Now());
        Assert.Equal([new MiniGameResult("a", null, "-----"), new MiniGameResult("b", null, "-----")], Assert.Single(_finished));
        Assert.Equal(_finished[0], race.Results);
    }

    [Fact]
    public void TheCountdownWaitsForEveryWindow()
    {
        var race = Race("a", "b");
        Join(race, "a", "b", show: false);
        Assert.Equal(["a", "b"], race.Opening("b")!.Racers.Select(racer => racer.Name));
        Assert.Equal(1, race.Opening("b")!.Me);
        race.Show("a");
        Frames(race, 50, "a", "b");
        Assert.Equal(RacePhase.Waiting, race.Latest("a")!.Value.Phase);
        race.Show("b");
        Frames(race, 50, "a", "b");
        Assert.Equal(RacePhase.Countdown, race.Latest("a")!.Value.Phase);
    }

    [Fact]
    public void NobodyWaitsForTheWindowOfARacerWhoHasLeft()
    {
        var race = Race("a", "b");
        Join(race, "a", "b", show: false);
        race.Show("a");
        _left.Add("b");
        Frames(race, 2, "a");
        Assert.Equal(RacePhase.Countdown, race.Latest("a")!.Value.Phase);
    }

    [Fact]
    public void TheLastToCloseTheResultsEndsTheRound()
    {
        var race = Race("a", "b", "c");
        Join(race, "a", "b", "c");
        Assert.False(race.Close("a"));
        _left.AddRange(["a", "b", "c"]);
        Frames(race, 5, "a");
        Assert.Equal(RaceState.Over, race.Now());
        _left.Clear();
        _left.Add("b");
        Assert.True(race.Close("c"));
    }

    // A late race is any game's to run, so all of them try at the same moment
    [Fact]
    public void GamesThatFindTheRaceLateRunItOneAtATime()
    {
        string[] racers = ["a", "b", "c", "d", "e", "f", "g", "h"];
        var race = Race(racers);
        Join(race, racers);
        int stepping = 0, most = 0;
        // Read once in every frame of the race, and slow enough for the others to run into
        _onRead = () =>
        {
            int now = Interlocked.Increment(ref stepping);
            InterlockedMax(ref most, now);
            Thread.Sleep(5);
            Interlocked.Decrement(ref stepping);
        };
        Thread.Sleep(80);
        using var together = new Barrier(racers.Length);
        var games = racers.Select(racer => new Thread(() =>
        {
            together.SignalAndWait();
            race.Frame(racer, 0);
        })).ToList();
        games.ForEach(game => game.Start());
        games.ForEach(game => game.Join());
        Assert.Equal(1, most);
    }

    // The game that drives the race manages 28 frames a second at most here
    [Fact]
    public void ASlowGameDoesNotSlowTheRace()
    {
        var race = Race("slow", "fast");
        Join(race, "slow", "fast");
        race.Frame("slow", 0);
        int frames = 0;
        _onRead = () => Interlocked.Increment(ref frames);
        var clock = Stopwatch.StartNew();
        // Each frame waits for its own time, as a server's games do, however long the system's sleeps are
        void Play(string racer, double frameMilliseconds)
        {
            for (int frame = 1; clock.ElapsedMilliseconds < 2000; frame++)
            {
                race.Frame(racer, 0);
                while (clock.Elapsed.TotalMilliseconds < frame * frameMilliseconds)
                {
                    Thread.Sleep(0);
                }
            }
        }

        Parallel.Invoke(() => Play("slow", 35), () => Play("fast", 1000 / 59.7275));
        Assert.InRange(frames, 100, 130);
    }

    private RaceRound Race(params string[] players) => new(new MiniGameRound(1, players, DateTimeOffset.UnixEpoch, ReadLeft),
        new RaceRules(Courses.OpenSea, 2, racers => racers, (_, results) => _finished.Add(results)));

    private IReadOnlyList<string> ReadLeft()
    {
        _onRead?.Invoke();
        return [.. _left];
    }

    private static RacerLook Look(string name) => new(name, RacerSprite.Empty, RacerSprite.Empty, RacerSprite.Empty, RacerSprite.Empty);

    private static void InterlockedMax(ref int most, int value)
    {
        for (int seen = most; value > seen; seen = most)
        {
            Interlocked.CompareExchange(ref most, value, seen);
        }
    }

    private static void Join(RaceRound race, params string[] racers) => Join(race, racers, show: true);

    private static void Join(RaceRound race, string first, string second, bool show) => Join(race, [first, second], show);

    private static void Join(RaceRound race, string[] racers, bool show)
    {
        Assert.All(racers, racer => Assert.True(race.TryJoin(racer, Look(racer))));
        Assert.Equal(RaceState.Racing, race.Now());
        Array.ForEach(show ? racers : [], race.Show);
    }

    private static void Frames(RaceRound race, int frames, params string[] racers)
    {
        for (int i = 0; i < frames; i++)
        {
            foreach (string racer in racers)
            {
                race.Frame(racer, 0);
            }
        }
    }
}
