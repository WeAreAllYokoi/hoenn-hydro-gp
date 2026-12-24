// How a game server's players reach the race: RACE in the Start menu, and a race for those the server calls. Part of the race mod,
// CC BY-NC-SA 3.0 (LICENSE.md).

using System.Runtime.CompilerServices;
using ADMG101.ModApi;
using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Presentation;
using ADMG101.ModApi.Servers;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk;
using EmeraldExpansion.Sdk.MiniGames;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>The race as a mini-game of a game server. The SDK signs players up and holds their games still while they race.</summary>
internal sealed class RaceMode
{
    private const string Name = "RACE";

    /// <summary>The race's view, on a player's PC.</summary>
    public static readonly ModKey View = ModKey.Parse("water-race:race");

    private readonly ConditionalWeakTable<MiniGameRound, SharedRound<RacerLook, RaceKeys, RaceShot>> _races = [];
    private readonly Mod _mod;
    private readonly ExpansionGame _game;
    private readonly ServerCourse _server;
    private RaceCourse? _course;
    private int _fewest;

    // The accounts of the last race's racers, the winner first: the next race's grid
    private volatile IReadOnlyList<string> _lastRace = [];

    public RaceMode(Mod mod, ExpansionGame game, ServerCourse server)
    {
        (_mod, _game, _server) = (mod, game, server);
        game.MiniGames.Add(new MiniGameOptions
        {
            Label = Name,
            Text = MiniGameText.For(Name, "racers"),
            Prepare = Prepare,
            Play = (round, account) => new Part(_races.GetValue(round, New), account, _game),
        });
    }

    // Null while the server's owner has races off, or when the course can't be made
    private MiniGameRules? Prepare()
    {
        if (_mod.Settings.GetEnum("races") == 0 || _server.Course is not { } course)
        {
            return null;
        }

        (_course, _fewest) = (course, (int)_mod.Settings.GetNumber("fewest-racers"));
        return new MiniGameRules(_fewest, Math.Max(_fewest, (int)_mod.Settings.GetNumber("most-racers")),
            TimeSpan.FromSeconds(_mod.Settings.GetNumber("wait-for-more")), TimeSpan.FromSeconds(_mod.Settings.GetNumber("time-to-be-free"))) { Name = "race" };
    }

    private SharedRound<RacerLook, RaceKeys, RaceShot> New(MiniGameRound round) => new(round, new SharedRoundRules<RacerLook, RaceKeys, RaceShot>
    {
        Fewest = _fewest,
        Start = racers => new RaceGame(_course ?? throw new InvalidOperationException("Only a game server has races."), racers.Count, Random.Shared.Next()),
        Order = GridOrder,
        Finished = OnFinished,
        Failed = (_, error) => _mod.Log.Error($"Race {round.Id} stopped: {error}"),
    });

    // The last race's order, then whoever wasn't in it
    private IReadOnlyList<string> GridOrder(IReadOnlyList<string> racers)
    {
        var last = _lastRace;
        return [.. last.Where(racers.Contains), .. racers.Except(last)];
    }

    private void OnFinished(MiniGameRound round, IReadOnlyList<MiniGameResult> results)
    {
        _lastRace = [.. results.Select(result => result.Account)];
        var racers = results.Select(result => $"{result.Place?.ToString() ?? "-"} {result.Account} {result.Detail}");
        _mod.Log.Info($"Race {round.Id}: {string.Join(", ", racers)}.");
    }

    // One player's part in a race
    private sealed class Part(SharedRound<RacerLook, RaceKeys, RaceShot> race, string account, ExpansionGame game) : MiniGamePlay
    {
        // From a racer's finish, or the race's end, until their view lists the results: the waterfall, the dive and the fades, in frames.
        // Until then A doesn't close them, since a racer finishes with it held
        private const int BeforeResults = 240;

        // How long the last results stay by themselves, in frames
        private const int ResultsStay = 600;

        // A frame of the race goes out again after this many frames though it is the same one, for a window that has just come back
        private const int SendAgain = 30;

        private readonly LeaveAsk _ask = new();
        private int _sceneFrames, _resultsFrames, _sentAgo;
        private RaceShot? _sent;

        public override bool TryJoin(GuestContext context) => race.TryJoin(account, RacerPicture.Read(context, game));

        public override void Miss() => race.Miss(account);

        public override ViewOpening? Opening()
        {
            if (race.NumberOf(account) is not (>= 0 and var me))
            {
                return null;
            }

            RacerLook[] looks = [.. race.Players.Select(racer => racer.Player)];
            // Stand-ins, in a test, look like the first racer
            var standIns = Enumerable.Range(1, RaceGame.WithStandIns(looks.Length) - looks.Length).Select(i => looks[0] with { Name = $"TEST{i}" });
            return new ViewOpening(View, Name, RaceControls.Named, new RaceOpening(me, [.. looks, .. standIns]).Pack(), NativeLayers.None);
        }

        public override MiniGameTurn Frame(IGameViews? view)
        {
            var state = race.State;
            if (state is SharedRoundState.CalledOff or SharedRoundState.Failed)
            {
                return state == SharedRoundState.CalledOff ? MiniGameTurn.CalledOff : MiniGameTurn.Done;
            }

            if (view is null)
            {
                return MiniGameTurn.On;
            }

            if (view.Status == ViewStatus.Shown)
            {
                race.Show(account);
            }

            int me = race.NumberOf(account);
            var controls = view.Controls;
            var turn = MiniGameTurn.On;
            bool isOver = state == SharedRoundState.Over, isDone = isOver || race.Latest?.Frame.Racers[me].Doing.HasFlag(RacerDoing.Out) == true;
            if (isDone)
            {
                _ask.Close();
                turn = Results(controls, isOver);
            }
            else if (_ask.Step(controls))
            {
                turn = MiniGameTurn.Left;
            }

            bool drives = !isDone && turn == MiniGameTurn.On && _ask.Now == LeaveQuestion.None;
            race.Frame(account, new RaceKeys(drives ? RaceControls.Keys(controls) : (ushort)0, view.ControlsNumber));
            if (race.Latest is { } shot && (shot != _sent || ++_sentAgo >= SendAgain))
            {
                (_sent, _sentAgo) = (shot, 0);
                view.Send(shot.For(me, _ask.Now));
            }

            return turn;
        }

        public override IReadOnlyList<MiniGameResult>? Close() => race.Close(account);

        // A closes the results once they show; the last ones close by themselves
        private MiniGameTurn Results(ViewControls controls, bool isOver)
        {
            if (++_sceneFrames <= BeforeResults)
            {
                return MiniGameTurn.On;
            }

            _resultsFrames += isOver ? 1 : 0;
            return controls.Presses(ViewButtons.Bottom) > 0 || _resultsFrames > ResultsStay ? MiniGameTurn.Done : MiniGameTurn.On;
        }
    }
}
