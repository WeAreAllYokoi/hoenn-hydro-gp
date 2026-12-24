// The battle royale's test drive (development): the round a game server runs (RoyaleGame.cs) and the view a player's PC draws, as TestDrive.cs
// puts them together. COURSE_RACE=royale drives with the keyboard or a controller; royale-pilot lets a stand-in drive.
//
// ROYALE_PICTURES: the folder royale_pictures.py wrote Electrode's pictures to. ROYALE_RIDERS: riders in the round (16). ROYALE_SEED: the
// round's random seed. ROYALE_PACE: runs the circle that many times faster. ROYALE_STOCK=1: every rider starts with all they can hold.
// ROYALE_TIE: ends the round with the player and the runner-up both in 1st place, asked, waiting, challenged or none, as a server would say.
// ROYALE_SHOTS=1: saves a picture the first time the player reaches each state, and closes the window once the results have shown.
using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Mods.WaterRace;
using EmeraldExpansion.Mods.WaterRace.View;
using EmeraldExpansion.Sdk.MiniGames;
using Godot;

public partial class RoyaleDrive : TestDrive
{
    private sealed record Run(Royale Round, RoyaleGame Game, List<RoyalePilot> Pilots, RoyaleSeat Seat);

    private readonly HashSet<string> _taken = [];
    private Run? _run;
    private RoyaleControls[] _controls = [];
    private bool _isDone;
    private int _over;

    internal override (IViewScene View, byte[] Opening) Start()
    {
        var course = new RoyaleCourse(Files.Walls(), System.Text.Encoding.UTF8.GetBytes(Files.Places), Files.Ramps);
        int riders = Math.Max(2, Number("ROYALE_RIDERS", 16)), seed = Number("ROYALE_SEED", (int)Time.GetTicksMsec()), pace = Math.Max(1, Number("ROYALE_PACE", 1));
        var settings = new RoyaleSettings();
        settings = settings with { Stages = [.. settings.Stages.Select(stage => stage with { Frames = Math.Max(1, stage.Frames / pace) })] };
        if (OS.GetEnvironment("ROYALE_STOCK") == "1")
        {
            settings = settings with { StartDives = settings.DivesHeld, StartBalls = settings.BallsHeld, StartElectrodes = settings.ElectrodesHeld, StartBoosts = BoatRace.MaxBoosts };
        }

        var round = course.Round(settings, seed);
        var game = new RoyaleGame(round, riders, RoyaleCourse.Area);
        GD.Print($"battle royale: {riders} riders, seed {seed}, circle at ({(int)round.Circle.X}, {(int)round.Circle.Y})");
        _run = new Run(round, game, [.. Enumerable.Range(1, riders).Select(i => new RoyalePilot(seed + i))], new RoyaleSeat());
        (_controls, _isDone, _over) = (new RoyaleControls[riders], false, 0);
        string pictures = OS.GetEnvironment("ROYALE_PICTURES");
        var electrode = new ElectrodePictures(Picture(Path.Combine(pictures, "electrode.png")), Picture(Path.Combine(pictures, "electrode-icon.png")));
        var opening = new RoyaleOpening(settings.Health, settings.DivesHeld, true, electrode, [.. Enumerable.Range(0, riders).Select(i => Look with { Name = StandIns.Name(i) })]);
        return (RoyaleView.Create(Files), RoyaleOpening.For(0, opening.Pack()));
    }

    // A picture as the game's own would come: its colors by number
    private static RacerSprite Picture(string file)
    {
        using var image = Image.LoadFromFile(file);
        image.Convert(Image.Format.Rgba8);
        List<ushort> colors = [];
        var pixels = new byte[image.GetWidth() * image.GetHeight()];
        for (int i = 0; i < pixels.Length; i++)
        {
            var pixel = image.GetPixel(i % image.GetWidth(), i / image.GetWidth());
            if (pixel.A > 0)
            {
                ushort color = (ushort)(pixel.R8 >> 3 | pixel.G8 >> 3 << 5 | pixel.B8 >> 3 << 10);
                if (!colors.Contains(color))
                {
                    colors.Add(color);
                }

                pixels[i] = (byte)(colors.IndexOf(color) + 1);
            }
        }

        return new RacerSprite(image.GetWidth(), image.GetHeight(), [.. colors], pixels);
    }

    internal override byte[] Serve(ViewControls controls, uint number, bool isWaiting)
    {
        var (round, game, pilots, seat) = _run ?? throw new InvalidOperationException("No round has begun.");
        var me = round.Riders[0];
        if (IsPilot)
        {
            Controls = StandIns.Controls(isWaiting ? (ushort)0 : pilots[0].Keys(round, me), (Royale.KeyRam, ViewButtons.Right), (Royale.KeyThrow, ViewButtons.RightShoulder),
                (Royale.KeyDive, ViewButtons.LeftShoulder), (Royale.KeyElectrode, ViewButtons.Top));
        }

        (_controls[0], var turn) = seat.Step(controls, number, me.IsOut, game.IsOver, Tie(game));
        _isDone |= turn != MiniGameTurn.On;
        for (int i = 1; i < _controls.Length; i++)
        {
            int keys = round.Riders[i].IsOut ? 0 : pilots[i].Keys(round, round.Riders[i]);
            int On(ushort key) => (keys & key) != 0 ? 1 : 0;
            var before = _controls[i];
            _controls[i] = new RoyaleControls((ushort)(keys & 0xFF), before.Rams + On(Royale.KeyRam), before.Dives + On(Royale.KeyDive), before.Throws + On(Royale.KeyThrow),
                before.Electrodes + On(Royale.KeyElectrode), before.Boosts + On(BoatRace.KeyBoost), 0);
        }

        if (!isWaiting && !game.IsOver)
        {
            game.Step(_controls);
        }

        return game.Snapshot(_controls, isWaiting).For(0, seat.Leaving, game.IsOver ? End(game, seat) : null);
    }

    private static SharedTie Tie(RoyaleGame game) => game.IsOver && Enum.TryParse(OS.GetEnvironment("ROYALE_TIE"), ignoreCase: true, out SharedTie tie) ? tie : SharedTie.None;

    // What the server's round would say of the end
    private static RoyaleEnd End(RoyaleGame game, RoyaleSeat seat)
    {
        var points = new RoyaleSettings().Points ?? [];
        var places = game.Results();
        bool isTied = OS.GetEnvironment("ROYALE_TIE") != "";
        int other = places.First(result => result.Player != 0).Player;
        if (isTied)
        {
            places = [new SharedGameResult(0, 1, ""), new SharedGameResult(other, 1, ""), .. places.Where(result => result.Player != 0 && result.Player != other)
                .Select((result, i) => result with { Place = result.Place is null ? null : i + 3 })];
        }

        var tie = Tie(game);
        return new RoyaleEnd([.. places.Select(result => new RoyaleResult(result.Player, result.Place ?? 0,
            !isTied || result.Place != 1 ? points.ElementAtOrDefault((result.Place ?? int.MaxValue) - 1) : tie == SharedTie.None ? (points[0] + points[1]) / 2 : null))],
            tie, tie == SharedTie.None ? -1 : other, seat.Battling);
    }

    protected override bool AfterPicture()
    {
        if (_run is { } run && OS.GetEnvironment("ROYALE_SHOTS") == "1")
        {
            Shoot(run.Round);
        }

        return _isDone;
    }

    private void Shoot(Royale round)
    {
        var me = round.Riders[0];
        (string Name, bool Is)[] states =
        [
            ("0-countdown", round.Countdown is > 0 and < 100), ("1-go", round.Frame is > 20 and < 50), ("2-start", round.Frame > 120),
            ("3-outside", !me.IsOut && round.IsOutside(me) && me.Health < round.Settings.Health * 0.7f), ("4-diving", me.IsDiving && me.DivingFrames < 40),
            ("5-ball", round.Balls.Any(ball => ball.Frames > 18 && (ball.Thrower == 0 || ball.Target == 0))), ("6-hit", me.HitFrames is > 6 and < 10),
            ("7-ram", me.RammingFrames is > 0 and < 14), ("8-electrode", round.Electrodes.Any(thrown => thrown.Thrower == 0 && thrown.Frames > 24)),
            ("9-in-the-air", me.Jump is { Height: > 20 }), ("10-out", me.IsOut && !round.IsOver && round.Frame - _wentOut > 90), ("11-over", _over > 90), ("12-results", _over > 260),
        ];
        _wentOut = me.IsOut ? _wentOut : round.Frame;
        _over += round.IsOver ? 1 : 0;
        foreach (var (name, _) in states.Where(state => state.Is && _taken.Add(state.Name)))
        {
            Save(name);
            GD.Print($"{name} at frame {round.Frame}");
        }

        if (_over > 280)
        {
            Report();
            GetTree().Quit();
        }
    }

    private int _wentOut;
}
