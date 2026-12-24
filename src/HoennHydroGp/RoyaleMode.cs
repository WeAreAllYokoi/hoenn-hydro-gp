// How a game server's players reach the battle royale: ROYALE in the Start menu, and a round for those the server calls. Part of the race
// mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Runtime.CompilerServices;
using ADMG101.ModApi;
using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Presentation;
using ADMG101.ModApi.Servers;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk;
using EmeraldExpansion.Sdk.MiniGames;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>The battle royale as a mini-game of a game server. The SDK signs players up and holds their games still while they play.</summary>
internal sealed class RoyaleMode
{
    private const string Name = "ROYALE";

    /// <summary>The battle royale's view, on a player's PC.</summary>
    public static readonly ModKey View = ModKey.Parse("water-race:royale");

    private readonly ConditionalWeakTable<MiniGameRound, RoyaleRound> _rounds = [];
    private readonly Mod _mod;
    private readonly ExpansionGame _game;
    private readonly ServerCourse _server;
    private RoyaleCourse? _course;
    private RoyaleSettings _settings = new();
    private volatile ElectrodePictures? _electrode;

    public RoyaleMode(Mod mod, ExpansionGame game, ServerCourse server)
    {
        (_mod, _game, _server) = (mod, game, server);
        game.MiniGames.Add(new MiniGameOptions
        {
            Label = Name,
            Text = MiniGameText.For(Name, "riders"),
            Prepare = Prepare,
            Play = (round, account) => new Part(this, _rounds.GetValue(round, New), account),
        });
    }

    // Null while the server's owner has it off, or when the course can't be made
    private MiniGameRules? Prepare()
    {
        if (_mod.Settings.GetEnum("royale") == 0 || _server.Course is not { } course)
        {
            return null;
        }

        _settings = RoyaleSettings.From(_mod.Settings);
        if (_settings.Points is null)
        {
            _mod.Log.Error($"No battle royales: Points for each place has to be whole numbers from 0 to {RoyaleEnd.MostPoints} with commas between them, not \"{_mod.Settings.GetString("royale-points")}\".");
            return null;
        }

        byte[]? ramps = _mod.Settings.GetEnum("ramps") == 0 ? null : _mod.ReadFile("ramps.json");
        _course = new RoyaleCourse(course.Walls, _mod.ReadFile("course-maps.json"), ramps);
        return new MiniGameRules(_settings.MinRiders, _settings.MaxRiders, TimeSpan.FromSeconds(_mod.Settings.GetNumber("wait-for-more")),
            TimeSpan.FromSeconds(_mod.Settings.GetNumber("time-to-be-free"))) { Name = "royale" };
    }

    private RoyaleRound New(MiniGameRound round) => new(this, new(round, new SharedRoundRules<RacerLook, RoyaleControls, RoyaleShot>
    {
        Fewest = _settings.MinRiders,
        Points = _settings.Points ?? [],
        // The question comes up a moment after the round, and its time starts then
        TieBattles = _settings.TieAnswer is { } answer ? answer + TimeSpan.FromSeconds(RoyaleSeat.BeforeAsking / 60.0) : null,
        Start = riders =>
        {
            var course = _course ?? throw new InvalidOperationException("Only a game server has battle royales.");
            int seed = Random.Shared.Next();
            // With the seed and the riders, a round that went wrong can be run again
            _mod.Log.Info($"Battle royale {round.Id} begins with {riders.Count} riders, seed {seed}.");
            return new RoyaleGame(course.Round(_settings, seed), riders.Count, RoyaleCourse.Area);
        },
        Finished = (_, results) => _mod.Log.Info($"Battle royale {round.Id}: "
            + $"{string.Join(", ", results.Select(result => $"{result.Place?.ToString() ?? "-"} {result.Account} +{result.Points}"))}."),
        Failed = (_, error) => _mod.Log.Error($"Battle royale {round.Id} stopped: {error}"),
    }));

    // A round, with what its riders' windows open with, packed by the first game that asks. All are sent the same, and packing fifty looks
    // takes milliseconds of a player's frame
    private sealed class RoyaleRound(RoyaleMode mode, SharedRound<RacerLook, RoyaleControls, RoyaleShot> shared)
    {
        private readonly Lazy<byte[]> _opening = new(() => new RoyaleOpening(mode._settings.Health, mode._settings.DivesHeld, mode._course?.Ramps.Count > 0,
            mode._electrode ?? ElectrodePictures.None, [.. shared.Players.Select(rider => rider.Player)]).Pack());

        public SharedRound<RacerLook, RoyaleControls, RoyaleShot> Shared => shared;

        /// <summary>What the view of rider <paramref name="me"/> opens with (<see cref="RoyaleOpening"/>).</summary>
        public byte[] Opening(int me) => RoyaleOpening.For(me, _opening.Value);
    }

    // One player's part in a round
    private sealed class Part(RoyaleMode mode, RoyaleRound royale, string account) : MiniGamePlay
    {
        // A frame goes out again after this many frames though it is the same one, for a window that has just come back
        private const int SendAgain = 30;

        private readonly SharedRound<RacerLook, RoyaleControls, RoyaleShot> _round = royale.Shared;
        private readonly RoyaleSeat _seat = new();
        private RoyaleShot? _sent;
        private RoyaleEnd? _end;
        private bool _isFinal;
        private int _sentAgo;

        public override bool TryJoin(GuestContext context)
        {
            // Everyone on a server plays the same game with the same options, so the first to join reads them for all
            mode._electrode ??= ElectrodeReading.Read(context, mode._game);
            return _round.TryJoin(account, RacerPicture.Read(context, mode._game));
        }

        public override void Miss() => _round.Miss(account);

        public override ViewOpening? Opening() => _round.NumberOf(account) is var me and >= 0
            ? new ViewOpening(View, Name, RoyaleSeat.Named, royale.Opening(me), NativeLayers.None)
            : null;

        public override MiniGameTurn Frame(IGameViews? view)
        {
            var state = _round.State;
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
                _round.Show(account);
            }

            int me = _round.NumberOf(account);
            bool isOut = _round.Latest?.Frame.Riders[me].IsOut ?? false;
            var (controls, turn) = _seat.Step(view.Controls, view.ControlsNumber, isOut, state == SharedRoundState.Over, _round.TieOf(account));
            if (_seat.Answered is { } battles)
            {
                _round.AnswerTie(account, battles);
            }

            _round.Frame(account, controls);
            bool isNew = state == SharedRoundState.Over && End();
            if (_round.Latest is { } shot && (isNew || shot != _sent || ++_sentAgo >= SendAgain))
            {
                (_sent, _sentAgo) = (shot, 0);
                view.Send(shot.For(me, _seat.Leaving, _end));
            }

            return turn;
        }

        public override MiniGameOutcome? Outcome() => _round.OutcomeOf(account);

        public override IReadOnlyList<MiniGameResult>? Close() => _round.Close(account);

        // How the round ends for them as it is now. True when that is news
        private bool End()
        {
            // Settled is read first: results read after it are the final ones
            bool isFinal = _round.IsSettled;
            var (tie, answer) = (_round.TieOf(account), _seat.Battling);
            if (_end is { } end && (end.Tie, end.Answer, _isFinal) == (tie, answer, isFinal))
            {
                return false;
            }

            _isFinal = isFinal;
            _end = new RoyaleEnd([.. _round.Results.Select(result => new RoyaleResult(_round.NumberOf(result.Account), result.Place ?? 0,
                isFinal || result.Place != 1 ? result.Points : null))], tie, _round.TiesWith(account) is { } other ? _round.NumberOf(other) : -1, answer);
            return true;
        }
    }
}
