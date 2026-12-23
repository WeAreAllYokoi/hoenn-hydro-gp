// How a game server's players reach the race: RACE in the Start menu, the wait for enough racers, and the game standing still while
// its player's window shows the race. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Runtime.CompilerServices;
using ADMG101.ModApi;
using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Presentation;
using ADMG101.ModApi.Servers;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk;
using EmeraldExpansion.Sdk.Scripts;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// The Start menu's RACE option, on a game server only. The server's <see cref="IServerMiniGames"/> calls players once enough are
/// waiting; each answers at the next moment their game is idle in the field, so nobody is taken out of a battle, a menu or a script.
/// While they race, a script holds their game where they stood: they can't walk, and no wild Pokémon or trainer finds them. Their
/// games then run the race between them (<see cref="RaceRound"/>), each tells its player's window how it goes, and the server is given
/// its results.
/// </summary>
internal sealed class RaceSignUps : IServerMiniGamesUser, IGameViewsUser
{
    private const string Answer = "VAR_RESULT";

    /// <summary>The race's view, on a player's PC.</summary>
    public static readonly ModKey View = ModKey.Parse("water-race:race");

    // The race's name on the Controls page
    private const string Title = "RACE";

    // How long a player's game may be busy once their race has begun before it goes on without them, in frames
    private const int LongestBusy = 60;

    // How long the server may answer that a player isn't waiting before the mod believes it, in frames. It is asked in several
    // steps, and the player may move from one state to the next between two of them
    private const int LongestUnknown = 60;

    // A RACE chosen just before a race runs right after it, sooner than anyone could open the menu again, in frames
    private const int SoonestMenu = 10;

    // From a racer's finish, or the race's end, until their view lists the results: the waterfall, the dive and the fades, in frames.
    // Until then A doesn't close them, since a racer finishes with it held
    private const int BeforeResults = 240;

    // How long the last results stay by themselves, in frames
    private const int ResultsStay = 600;

    // A frame of the race goes out again after this many frames though it is the same one, for a window that has just come back
    private const int SendAgain = 30;

    // How a player's race goes on, as the race script reads it
    private enum Going : uint
    {
        Done,
        On,
        Left,
        NotShown,
    }

    // What the mod keeps for one player's game: a game server runs many at once
    private sealed class Player
    {
        // Looking, called or in a race: until then there is nothing to ask the server
        public bool IsSignedUp;
        public bool IsAnswering;
        public RaceRound? Race;
        public bool IsRacing;
        public int BusyFrames;
        public int UnknownFrames;
        public int FramesSinceRace = SoonestMenu;

        // The race's view
        public bool HasView;
        public LeaveQuestion Leaving;
        public bool IsTilted;
        public bool HasClosed;
        public Going Ending = Going.On;
        public int SceneFrames, ResultsFrames;
        public object? Sent;
        public int SentAgo;
    }

    private readonly ConditionalWeakTable<object, Player> _players = [];
    private readonly ConditionalWeakTable<MiniGameRound, RaceRound> _races = [];
    private readonly ExpansionGame _game;
    private readonly Mod _mod;
    private readonly ServerCourse _course;
    private readonly StartMenuOption _option;
    private IServerMiniGames? _server;
    private IGameViews? _views;
    private RaceRules? _rules;

    // The accounts of the last race's racers, the winner first: the next race's grid
    private volatile IReadOnlyList<string> _lastRace = [];

    public RaceSignUps(Mod mod, ExpansionGame game, ServerCourse course)
    {
        (_mod, _game, _course) = (mod, game, course);
        _option = game.StartMenu.Add("RACE", OpenMenu);
        _option.IsVisible = false;
        DefineScripts(game.Scripts);
    }

    private IServerMiniGames Server => _server ?? throw new InvalidOperationException("Only a game server has races.");

    private Player Me => _players.GetValue(Guest.Machine.Current, _ => new Player());

    private IGameViews Views => _views ?? throw new InvalidOperationException("Only a game server has views.");

    /// <inheritdoc/>
    public void Attach(IGameViews views) => _views = views;

    /// <inheritdoc/>
    public void Use(IServerMiniGames games)
    {
        if (_course.Make() is not { } course)
        {
            return;
        }

        _server = games;
        int fewest = (int)_mod.Settings.GetNumber("fewest-racers");
        var rules = new MiniGameRules(fewest, Math.Max(fewest, (int)_mod.Settings.GetNumber("most-racers")),
            TimeSpan.FromSeconds(_mod.Settings.GetNumber("wait-for-more")), TimeSpan.FromSeconds(_mod.Settings.GetNumber("time-to-be-free")));
        games.Use(rules);
        _rules = new RaceRules(course, fewest, GridOrder, OnFinished);
        _mod.FrameFinished += OnFrame;
        _mod.Resetting += OnReset;
        _option.IsVisible = true;
        _mod.Log.Info($"Races: {rules.Fewest} to {rules.Most} racers, {rules.StartAfter.TotalSeconds} s for more to join.");
    }

    private void OpenMenu(GuestContext context)
    {
        if (Me.FramesSinceRace >= SoonestMenu)
        {
            _game.Scripts.Run(context, "race-menu");
        }
    }

    private void DefineScripts(GameScripts scripts)
    {
        var isWaiting = scripts.Native("is-waiting", call => call.SetVar(Answer, Me.IsSignedUp ? 1u : 0u));
        var look = scripts.Native("look-for-race", call => call.SetVar(Answer, (Me.IsSignedUp = Server.Look()) ? 1u : 0u));
        var stop = scripts.Native("stop-looking", _ => StopLooking());
        scripts.Define("race-menu", s => s
            .LockAll()
            .CallNative(isWaiting)
            .GotoIf(Answer, Comparison.Equal, 1, s.Label("waiting"))
            .MsgBox("Look for a RACE?", MessageBox.YesNo)
            .GotoIf(Answer, Comparison.Equal, 0, s.Label("done"))
            .CallNative(look)
            .GotoIf(Answer, Comparison.Equal, 0, s.Label("done"))
            .MsgBox(@"Keep exploring until more racers\nare found.", MessageBox.Default)
            .Goto(s.Label("done"))
            .Mark(s.Label("waiting"))
            .MsgBox(@"You’re waiting for racers.\nStop looking for a RACE?", MessageBox.YesNo)
            .GotoIf(Answer, Comparison.Equal, 0, s.Label("done"))
            .CallNative(stop)
            .MsgBox("You stopped looking.", MessageBox.Default)
            .Mark(s.Label("done"))
            .ReleaseAll()
            .End());

        // Nothing walks or finds the player while a script holds the field, so the race is one
        var isRacing = scripts.Native("is-racing", call => call.SetVar(Answer, (uint)Go()));
        scripts.Define("race", s => s
            .LockAll()
            .Mark(s.Label("racing"))
            .Delay(1)
            .CallNative(isRacing)
            .GotoIf(Answer, Comparison.Equal, (int)Going.On, s.Label("racing"))
            .GotoIf(Answer, Comparison.Equal, (int)Going.Left, s.Label("left"))
            .GotoIf(Answer, Comparison.Equal, (int)Going.NotShown, s.Label("not-shown"))
            .Goto(s.Label("done"))
            .Mark(s.Label("left"))
            .MsgBox("You left the RACE.", MessageBox.Default)
            .Goto(s.Label("done"))
            .Mark(s.Label("not-shown"))
            .MsgBox("The RACE couldn’t be shown.", MessageBox.Default)
            .Mark(s.Label("done"))
            .ReleaseAll()
            .End());
    }

    // After every frame of a player's game, in the field or not: the server calls players and starts races only as their games ask it
    private void OnFrame()
    {
        var me = Me;
        me.FramesSinceRace = me.IsRacing ? 0 : Math.Min(me.FramesSinceRace + 1, SoonestMenu);
        if (me.IsRacing)
        {
            if (me.Race is { } race)
            {
                Drive(me, race);
            }

            return;
        }

        if (!me.IsSignedUp)
        {
            return;
        }

        if (Server.Round is { } round)
        {
            me.UnknownFrames = 0;
            Join(me, round);
        }
        else if (Server.IsLooking || Server.HasAnswered)
        {
            me.UnknownFrames = 0;
        }
        else if (!Server.IsCalled)
        {
            // The server took them out while their game was busy or stalled
            if (++me.UnknownFrames > LongestUnknown)
            {
                Free(me);
            }
        }
        else if (!me.IsAnswering)
        {
            me.UnknownFrames = 0;
            me.IsAnswering = true;
            _game.RunAtFieldBoundary(_ =>
            {
                me.IsAnswering = false;
                if (me.IsSignedUp)
                {
                    Server.Answer();
                }
            });
        }
    }

    // The player's race has begun: their game stands still from its next idle moment, and one that stays busy goes back to waiting
    private void Join(Player me, MiniGameRound round)
    {
        if (me.Race is null)
        {
            var race = me.Race = _races.GetValue(round, _ => new RaceRound(round, Rules));
            me.BusyFrames = 0;
            _game.RunAtFieldBoundary(context =>
            {
                if (me.Race == race && race.TryJoin(Account, RacerPicture.Read(context, _game)))
                {
                    me.IsRacing = true;
                    _game.Scripts.Run(context, "race");
                }
            });
        }
        else if (++me.BusyFrames > LongestBusy)
        {
            me.Race.Miss(Account);
            WaitAgain(me);
        }
    }

    private RaceRules Rules => _rules ?? throw new InvalidOperationException("Only a game server has races.");

    private string Account => Server.Account ?? throw new InvalidOperationException("Only a player's game can race.");

    // A frame of a racing player's game: their window is shown the race, and the race gets their controls
    private void Drive(Player me, RaceRound race)
    {
        if (!me.HasView)
        {
            if (race.Opening(Account) is { } opening)
            {
                Views.Open(new ViewOpening(View, Title, RaceControls.Named, opening.Pack(), NativeLayers.None));
                me.HasView = true;
            }

            return;
        }

        switch (Views.Status)
        {
            case ViewStatus.Shown:
                race.Show(Account);
                break;
            case ViewStatus.CantShow:
                me.Ending = Going.NotShown;
                return;
        }

        var controls = Views.Controls;
        bool isDone = false;
        if (race.Latest(Account) is { } latest && (latest.Phase == RacePhase.Over || latest.Now.Doing.HasFlag(RacerDoing.Out)))
        {
            isDone = true;
            me.Leaving = LeaveQuestion.None;
            WatchResults(me, controls, latest.Phase == RacePhase.Over);
        }
        else
        {
            Ask(me, controls);
        }

        race.Frame(Account, !isDone && me.Leaving == LeaveQuestion.None ? RaceControls.Keys(controls) : (ushort)0, Views.ControlsNumber);
        if (race.Latest(Account) is { } shot && (!ReferenceEquals(shot.Shot, me.Sent) || ++me.SentAgo >= SendAgain))
        {
            (me.Sent, me.SentAgo) = (shot.Shot, 0);
            Views.Send(shot.Pack(me.Leaving));
        }
    }

    // "Leave the RACE?" with YES and NO, as the game asks: up and down move between them, the engine's button answers, and the brake's
    // means NO. The view only draws it, and the boat drifts on meanwhile
    private static void Ask(Player me, ViewControls controls)
    {
        bool isTilted = Math.Abs(controls.LeftStick.Y) > 0.5f, moved = isTilted && !me.IsTilted;
        me.IsTilted = isTilted;
        if (me.Leaving == LeaveQuestion.None)
        {
            me.Leaving = controls.Presses(ViewButtons.Start) > 0 ? LeaveQuestion.Yes : LeaveQuestion.None;
        }
        else if (controls.Presses(ViewButtons.Left | ViewButtons.Start) > 0)
        {
            me.Leaving = LeaveQuestion.None;
        }
        else if (controls.Presses(ViewButtons.Bottom) > 0)
        {
            (me.Ending, me.Leaving) = (me.Leaving == LeaveQuestion.Yes ? Going.Left : Going.On, LeaveQuestion.None);
        }
        else if (moved)
        {
            me.Leaving = me.Leaving == LeaveQuestion.Yes ? LeaveQuestion.No : LeaveQuestion.Yes;
        }
    }

    // A closes the results once they show; the last ones close by themselves
    private static void WatchResults(Player me, ViewControls controls, bool isOver)
    {
        if (++me.SceneFrames <= BeforeResults)
        {
            return;
        }

        me.ResultsFrames += isOver ? 1 : 0;
        me.HasClosed = controls.Presses(ViewButtons.Bottom) > 0 || me.ResultsFrames > ResultsStay;
    }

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

    // The race script asks this each frame, and gives the player their game back once it isn't On
    private Going Go()
    {
        var me = Me;
        if (me.Race is not { } race || Server.Round is not { } round)
        {
            Free(me);
            return Going.Done;
        }

        if (race.Now() == RaceState.CalledOff)
        {
            WaitAgain(me);
            return Going.Done;
        }

        var ending = me.HasClosed ? Going.Done : me.Ending;
        if (ending != Going.On)
        {
            if (race.Close(Account))
            {
                Server.End(round, race.Results);
            }
            else
            {
                Server.Leave();
            }

            Free(me);
        }

        return ending;
    }

    private void StopLooking()
    {
        // The race may have begun while the player was asked
        if (!Server.Stop() && Server.Round is not null)
        {
            Me.Race?.Miss(Account);
            Server.Leave();
        }

        Free(Me);
    }

    private void WaitAgain(Player me)
    {
        Server.Leave();
        Free(me);
        me.IsSignedUp = Server.Look();
    }

    private void Free(Player me)
    {
        if (me.HasView)
        {
            Views.Close();
        }

        (me.IsSignedUp, me.Race, me.IsRacing, me.UnknownFrames) = (false, null, false, 0);
        (me.HasView, me.Leaving, me.HasClosed, me.Ending, me.SceneFrames, me.ResultsFrames, me.Sent) = (false, LeaveQuestion.None, false, Going.On, 0, 0, null);
    }

    // The game starts over from its save, and the queue and the race go on without it
    private void OnReset()
    {
        var me = Me;
        if (me.IsSignedUp)
        {
            StopLooking();
        }

        // Work queued for the field went with the reset
        me.IsAnswering = false;
    }
}
