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

    public RoyaleMode(Mod mod, ExpansionGame game, ServerCourse server)
    {
        (_mod, _game, _server) = (mod, game, server);
        game.MiniGames.Add(new MiniGameOptions
        {
            Label = Name,
            Text = MiniGameText.For(Name, "riders"),
            Prepare = Prepare,
            Play = (round, account) => new Part(_rounds.GetValue(round, New), account, _game),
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
        byte[]? ramps = _mod.Settings.GetEnum("ramps") == 0 ? null : _mod.ReadFile("ramps.json");
        _course = new RoyaleCourse(course.Walls, _mod.ReadFile("course-maps.json"), ramps);
        return new MiniGameRules(_settings.MinRiders, _settings.MaxRiders, TimeSpan.FromSeconds(_mod.Settings.GetNumber("wait-for-more")),
            TimeSpan.FromSeconds(_mod.Settings.GetNumber("time-to-be-free"))) { Name = "royale" };
    }

    private RoyaleRound New(MiniGameRound round) => new(new(round, new SharedRoundRules<RacerLook, RoyaleControls, RoyaleShot>
    {
        Fewest = _settings.MinRiders,
        Start = riders =>
        {
            var course = _course ?? throw new InvalidOperationException("Only a game server has battle royales.");
            int seed = Random.Shared.Next();
            // With the seed and the riders, a round that went wrong can be run again
            _mod.Log.Info($"Battle royale {round.Id} begins with {riders.Count} riders, seed {seed}.");
            return new RoyaleGame(course.Round(_settings, seed), riders.Count, RoyaleCourse.Area);
        },
        Finished = (_, results) => _mod.Log.Info($"Battle royale {round.Id}: "
            + $"{string.Join(", ", results.Select(result => $"{result.Place?.ToString() ?? "-"} {result.Account}"))}."),
        Failed = (_, error) => _mod.Log.Error($"Battle royale {round.Id} stopped: {error}"),
    }));

    // A round, with its riders' looks packed for their windows by the first game that asks. All are sent the same ones, and packing fifty
    // takes milliseconds of a player's frame
    private sealed class RoyaleRound(SharedRound<RacerLook, RoyaleControls, RoyaleShot> shared)
    {
        private readonly Lazy<byte[]> _looks = new(() => new RaceOpening(0, [.. shared.Players.Select(rider => rider.Player)]).Pack());

        public SharedRound<RacerLook, RoyaleControls, RoyaleShot> Shared => shared;

        /// <summary>What the view of rider <paramref name="me"/> opens with: their number, then everyone's looks (<see cref="RaceOpening"/>).</summary>
        public byte[] Opening(int me) => [(byte)me, .. _looks.Value];
    }

    // One player's part in a round
    private sealed class Part(RoyaleRound royale, string account, ExpansionGame game) : MiniGamePlay
    {
        // A frame goes out again after this many frames though it is the same one, for a window that has just come back
        private const int SendAgain = 30;

        private readonly SharedRound<RacerLook, RoyaleControls, RoyaleShot> _round = royale.Shared;
        private readonly RoyaleSeat _seat = new();
        private RoyaleShot? _sent;
        private int _sentAgo;

        public override bool TryJoin(GuestContext context) => _round.TryJoin(account, RacerPicture.Read(context, game));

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
            var (controls, turn) = _seat.Step(view.Controls, view.ControlsNumber, isOut, state == SharedRoundState.Over);
            _round.Frame(account, controls);
            if (_round.Latest is { } shot && (shot != _sent || ++_sentAgo >= SendAgain))
            {
                (_sent, _sentAgo) = (shot, 0);
                view.Send(shot.For(me, _seat.Leaving));
            }

            return turn;
        }

        public override IReadOnlyList<MiniGameResult>? Close() => _round.Close(account);
    }
}
