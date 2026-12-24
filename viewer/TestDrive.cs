// What the race's and the battle royale's test drives share (development): a round as a game server runs it, the view a player's PC draws, and
// what one sends the other in between, with no server.
//
// COURSE_DELAY: a round trip in milliseconds (0). COURSE_SHOOT=<name>:<second>,... saves pictures of the window to the shots folder, counted
// from the round being shown, and closes it after the last.
using System.Diagnostics;
using System.Globalization;
using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Mods.WaterRace;
using EmeraldExpansion.Mods.WaterRace.View;
using Godot;

/// <summary>Runs a round and its view. The controls are the keyboard's and the controller's, on the defaults of the game window.</summary>
public abstract partial class TestDrive : Node3D
{
    private const double Rate = 59.7275;

    private readonly Queue<(double Due, ViewControls Controls, uint Number)> _toServer = new();
    private readonly Queue<(double Due, long Frame, byte[] State)> _toView = new();
    private readonly int[] _presses = new int[13];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<double> _drawn = [];
    private IViewScene? _view;
    private Node3D? _shown;
    private ViewControls _served;
    private ViewButtons _held;
    private uint _number, _servedNumber;
    private double _steps, _sinceState, _shownAt = -1;
    private long _frame;
    private List<(string Name, double At)> _shots = [];
    private string _folder = "";

    /// <summary>The course's files.</summary>
    internal RaceViewFiles Files { get; private set; } = new("", "", [], [], _ => "");

    /// <summary>How the racer in the course's folder looks.</summary>
    internal RacerLook Look { get; private set; } = new("", RacerSprite.Empty, RacerSprite.Empty, RacerSprite.Empty, RacerSprite.Empty);

    /// <summary>Whether a stand-in drives.</summary>
    protected bool IsPilot { get; private set; }

    /// <summary>What the player holds now. A stand-in that drives sets it, so that the view predicts its boat too.</summary>
    protected ViewControls Controls { get; set; }

    internal static int Number(string name, int otherwise) => int.TryParse(OS.GetEnvironment(name), out int value) ? value : otherwise;

    /// <summary>Starts on the course in <paramref name="course"/>, whose maps, rings and ramps are beside <paramref name="maps"/>. Pictures go to <paramref name="shots"/>.</summary>
    public void Begin(string course, string maps, string shots, bool pilot)
    {
        (IsPilot, _folder) = (pilot, shots);
        byte[] Beside(string file) => File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(maps) ?? "", file));
        Files = new RaceViewFiles(course, File.ReadAllText(maps), Beside("rings.json"), Beside("ramps.json"), Shaders.Read);
        Look = RaceOpening.Unpack(File.ReadAllBytes(Path.Combine(course, "racer.bin"))).Racers[0];
        _shots = [.. OS.GetEnvironment("COURSE_SHOOT").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(shot => shot.Split(':'))
            .Select(shot => (shot[0], double.Parse(shot[1], CultureInfo.InvariantCulture)))];
        Restart();
    }

    /// <summary>Begins a round, and gives its view and what that opens with.</summary>
    internal abstract (IViewScene View, byte[] Opening) Start();

    /// <summary>A frame of the round, with the player's controls as they reach the server. Returns what the view is sent.</summary>
    internal abstract byte[] Serve(ViewControls controls, uint number, bool isWaiting);

    /// <summary>After each picture. True begins another round.</summary>
    protected virtual bool AfterPicture() => false;

    private void Restart()
    {
        _view?.Close();
        _shown?.QueueFree();
        (_view, var opening) = Start();
        AddChild(_shown = _view.CreateRoot(opening));
        (_shownAt, _steps, _frame, _sinceState) = (-1, 0, 0, 0);
        _toServer.Clear();
        _toView.Clear();
    }

    public override void _Process(double delta)
    {
        if (_view is not { IsReady: true } view)
        {
            return;
        }

        if (_shownAt < 0)
        {
            _shownAt = _clock.Elapsed.TotalSeconds;
            GD.Print($"shown after {_shownAt:0.00} s");
        }

        double now = _clock.Elapsed.TotalSeconds, delay = Number("COURSE_DELAY", 0) / 2000.0;
        _drawn.Add(delta);
        bool starts = false;
        if (!IsPilot)
        {
            var before = _held;
            Read();
            starts = _held.HasFlag(ViewButtons.Start) && !before.HasFlag(ViewButtons.Start);
        }

        _toServer.Enqueue((now + delay, Controls, ++_number));
        while (_toServer.TryPeek(out var sent) && sent.Due <= now)
        {
            (_, _served, _servedNumber) = _toServer.Dequeue();
        }

        for (_steps = Math.Min(_steps + delta * Rate, 10); _steps >= 1; _steps--)
        {
            const int waits = 40;
            _toView.Enqueue((now + delay, ++_frame, Serve(_served, _servedNumber, _frame <= waits)));
        }

        _sinceState += delta;
        while (_toView.TryPeek(out var state) && state.Due <= now)
        {
            _toView.Dequeue();
            view.Receive(state.Frame, state.State);
            _sinceState = 0;
        }

        view.Present(new ViewFrame(_sinceState, delta, Controls, _number, 0));
        Shoot(now - _shownAt);
        if (AfterPicture() || starts)
        {
            Restart();
        }
    }

    // The keyboard's and the controller's buttons, on the defaults of the game window
    private void Read()
    {
        (ViewButtons Button, Key Key, JoyButton Joy)[] buttons =
        [
            (ViewButtons.Bottom, Key.X, JoyButton.A), (ViewButtons.Right, Key.Z, JoyButton.B), (ViewButtons.Left, Key.C, JoyButton.X), (ViewButtons.Top, Key.V, JoyButton.Y),
            (ViewButtons.LeftShoulder, Key.A, JoyButton.LeftShoulder), (ViewButtons.RightShoulder, Key.S, JoyButton.RightShoulder),
            (ViewButtons.Start, Key.Enter, JoyButton.Start), (ViewButtons.Select, Key.Backspace, JoyButton.Back),
        ];
        ViewButtons held = 0;
        Array.Clear(_presses);
        foreach (var (button, key, joy) in buttons)
        {
            if (Input.IsKeyPressed(key) || Input.IsJoyButtonPressed(0, joy))
            {
                held |= button;
                _presses[BitOperations(button)] = _held.HasFlag(button) ? 0 : 1;
            }
        }

        _held = held;
        // The arrow keys and the D-pad are the stick, as in the game window
        static float Tilt((Key Key, JoyButton Joy) less, (Key Key, JoyButton Joy) more, float stick) =>
            Input.IsKeyPressed(less.Key) || Input.IsJoyButtonPressed(0, less.Joy) ? -1 : Input.IsKeyPressed(more.Key) || Input.IsJoyButtonPressed(0, more.Joy) ? 1 : stick;
        float steer = Tilt((Key.Left, JoyButton.DpadLeft), (Key.Right, JoyButton.DpadRight), Input.GetJoyAxis(0, JoyAxis.LeftX));
        Controls = new ViewControls(held, _presses, (steer, Tilt((Key.Down, JoyButton.DpadDown), (Key.Up, JoyButton.DpadUp), -Input.GetJoyAxis(0, JoyAxis.LeftY))), (0, 0), 0,
            Input.IsKeyPressed(Key.E) ? 1 : Input.GetJoyAxis(0, JoyAxis.TriggerRight));
    }

    private static int BitOperations(ViewButtons button) => System.Numerics.BitOperations.TrailingZeroCount((int)button);

    /// <summary>Saves a picture of the window.</summary>
    protected void Save(string name) => GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_folder, name + ".png"));

    private void Shoot(double at)
    {
        if (_shots.Count == 0 || at < _shots[0].At)
        {
            return;
        }

        Save(_shots[0].Name);
        GD.Print($"{_shots[0].Name} at {at:0.00} s");
        _shots.RemoveAt(0);
        if (_shots.Count == 0)
        {
            Report();
            GetTree().Quit();
        }
    }

    /// <summary>Prints how long the pictures took.</summary>
    protected void Report()
    {
        var times = _drawn.Skip(120).Order().Select(time => time * 1000).ToList();
        if (times.Count > 0)
        {
            GD.Print($"{times.Count} frames: middle {times[times.Count / 2]:0.00} ms, p99 {times[(int)(times.Count * 0.99)]:0.00} ms, worst {times[^1]:0.00} ms, "
                + $"{RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) >> 20} MB of video memory");
        }
    }

    public override void _ExitTree() => _view?.Close();
}
