// The race's test drive (development): the race a game server runs (SharedRace.cs) and the view a player's PC draws (RaceView.cs), with
// what one sends the other in between, and no server. COURSE_RACE=drive drives with the keyboard or a controller; pilot lets a
// stand-in drive.
//
// COURSE_RIVALS: stand-in racers (7). COURSE_SEED: another number, other items and stand-ins (5). COURSE_DELAY: a round trip in milliseconds (0). COURSE_LIMIT: the race's seconds (240).
// COURSE_RING: every racer starts at this ring. COURSE_ASK=1: "Leave the RACE?" shows all the time. COURSE_SHOOT=<name>:<second>,...
// saves pictures of the window to the shots folder, counted from the race being shown, and closes it after the last.
// COURSE_RECORD=<file.csv> writes the boat's way every 10 frames, for rings_from_line.py.
using System.Diagnostics;
using System.Globalization;
using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Mods.WaterRace;
using EmeraldExpansion.Mods.WaterRace.View;
using Godot;

public partial class RaceDrive : Node3D
{
    private const double Rate = 59.7275;

    private sealed record Track(RaceViewFiles Files, RaceCourse Course, RacerLook Look);

    private sealed record Run(Track Track, SharedRace Race, List<RacePilot> Pilots, RaceView View, Node3D Root);

    private Run? _run;
    private readonly Queue<(double Due, ViewControls Controls, uint Number)> _toServer = new();
    private readonly Queue<(double Due, long Frame, byte[] State)> _toView = new();
    private readonly int[] _presses = new int[13];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<double> _drawn = [];
    private ViewControls _controls, _served;
    private ViewButtons _held;
    private uint _number, _servedNumber;
    private double _steps, _sinceState, _shownAt = -1;
    private long _frame;
    private bool _isPilot, _starts;
    private List<(string Name, double At)> _shots = [];
    private string _folder = "";
    private StreamWriter? _record;

    private static int Number(string name, int otherwise) => int.TryParse(OS.GetEnvironment(name), out int value) ? value : otherwise;

    /// <summary>Starts on the course in <paramref name="course"/>, whose maps and rings are beside <paramref name="maps"/>. Pictures go to <paramref name="shots"/>.</summary>
    public void Begin(string course, string maps, string shots, bool pilot)
    {
        (_isPilot, _folder) = (pilot, shots);
        var files = new RaceViewFiles(course, File.ReadAllText(maps), File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(maps) ?? "", "rings.json")), Shaders.Read);
        var track = new Track(files, new RaceCourse(new CourseWalls(File.ReadAllBytes(Path.Combine(course, "water.bin"))), files.Rings),
            RaceOpening.Unpack(File.ReadAllBytes(Path.Combine(course, "racer.bin"))).Racers[0]);
        _shots = [.. OS.GetEnvironment("COURSE_SHOOT").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(shot => shot.Split(':'))
            .Select(shot => (shot[0], double.Parse(shot[1], CultureInfo.InvariantCulture)))];
        if (OS.GetEnvironment("COURSE_RECORD") is { Length: > 0 } record)
        {
            _record = new StreamWriter(record) { AutoFlush = true };
            _record.WriteLine("frame,x,z,heading");
        }

        Restart(track);
    }

    private void Restart(Track track)
    {
        _run?.View.Close();
        _run?.Root.QueueFree();
        var course = track.Course;
        int racers = 1 + Number("COURSE_RIVALS", 7), seed = Number("COURSE_SEED", 5);
        var race = new SharedRace(course, racers, Number("COURSE_LIMIT", 240) * SharedRace.FramesPerSecond, seed);
        var rings = course.Rings.Select(ring => (ring.X, ring.Y)).ToList();
        List<RacePilot> pilots = [.. Enumerable.Range(1, racers).Select(i => new RacePilot(rings, course.Walls.IsWall, seed + i))];
        if (Number("COURSE_RING", 0) is > 0 and var ring)
        {
            for (int i = 0; i < racers; i++)
            {
                race.SkipTo(i, Math.Max(0, ring - i / 3), i);
                pilots[i].SkipTo(Math.Max(0, ring - i / 3));
            }
        }

        string[] names = ["ROWAN", "KAI", "RENA", "TOMAS", "LUCIA", "OREN", "JUNE", "PIA", "MIRA", "THEO", "NOVA", "FINN", "IRIS", "HUGO", "WREN", "ABEL"];
        var view = new RaceView(track.Files);
        var root = view.CreateRoot(new RaceOpening(0, [.. Enumerable.Range(0, racers).Select(i => track.Look with { Name = names[i] })]).Pack());
        AddChild(root);
        _run = new Run(track, race, pilots, view, root);
        (_shownAt, _steps, _frame, _sinceState) = (-1, 0, 0, 0);
        _toServer.Clear();
        _toView.Clear();
    }

    public override void _Process(double delta)
    {
        if (_run is not { View: { IsReady: true } view } run)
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
        Read();
        _toServer.Enqueue((now + delay, _controls, ++_number));
        while (_toServer.TryPeek(out var sent) && sent.Due <= now)
        {
            (_, _served, _servedNumber) = _toServer.Dequeue();
        }

        for (_steps = Math.Min(_steps + delta * Rate, 10); _steps >= 1; _steps--)
        {
            _toView.Enqueue((now + delay, ++_frame, Serve(run)));
        }

        _sinceState += delta;
        while (_toView.TryPeek(out var state) && state.Due <= now)
        {
            _toView.Dequeue();
            view.Receive(state.Frame, state.State);
            _sinceState = 0;
        }

        view.Present(new ViewFrame(_sinceState, delta, _controls, _number, 0));
        Shoot(now - _shownAt);
        if (_starts)
        {
            _starts = false;
            Restart(run.Track);
        }
    }

    // A frame of the server's
    private byte[] Serve(Run run)
    {
        const int waits = 40;
        var (race, pilots) = (run.Race, run.Pilots);
        if (_frame > waits)
        {
            var keys = new ushort[pilots.Count];
            for (int i = 0; i < keys.Length && !race.IsCountingDown; i++)
            {
                keys[i] = i == 0 && !_isPilot ? RaceControls.Keys(_served) : pilots[i].Keys(race.Items, race.Rider(i), race.Frame);
            }

            race.Step(keys);
            if (_isPilot)
            {
                _controls = Controls(keys[0]);
            }
        }

        if (_record is not null && !race.IsCountingDown && race.Frame % 10 == 0)
        {
            var ((x, y), walls) = (race.Rider(0).At, run.Track.Course.Walls);
            _record.WriteLine(FormattableString.Invariant($"{race.Frame},{walls.Left * 16 + x * 2:F1},{walls.Top * 16 + y * 2:F1},{race.Rider(0).Boat.CameraDegrees}"));
        }

        var frame = race.Snapshot();
        frame = _frame > waits ? frame : frame with { Phase = RacePhase.Waiting };
        var me = race.Rider(0);
        var asked = OS.GetEnvironment("COURSE_ASK") == "1" ? LeaveQuestion.Yes : LeaveQuestion.None;
        return [.. frame.Pack(), .. new RacerOwn(_servedNumber, asked, me.Balls, me.Dives, me.DivingFrames, me.Boat.Save()).Pack()];
    }

    // The keyboard's and the controller's buttons, on the defaults of the game window
    private void Read()
    {
        if (_isPilot)
        {
            return;
        }

        (ViewButtons Button, Key Key, JoyButton Joy)[] buttons =
        [
            (ViewButtons.Bottom, Key.X, JoyButton.A), (ViewButtons.Left, Key.C, JoyButton.X), (ViewButtons.Top, Key.V, JoyButton.Y),
            (ViewButtons.LeftShoulder, Key.A, JoyButton.LeftShoulder), (ViewButtons.RightShoulder, Key.S, JoyButton.RightShoulder),
            (ViewButtons.Start, Key.Enter, JoyButton.Start),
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

        _starts = held.HasFlag(ViewButtons.Start) && !_held.HasFlag(ViewButtons.Start);
        _held = held;
        // The arrow keys and the D-pad are the stick, as in the game window
        static float Tilt((Key Key, JoyButton Joy) less, (Key Key, JoyButton Joy) more, float stick) =>
            Input.IsKeyPressed(less.Key) || Input.IsJoyButtonPressed(0, less.Joy) ? -1 : Input.IsKeyPressed(more.Key) || Input.IsJoyButtonPressed(0, more.Joy) ? 1 : stick;
        float steer = Tilt((Key.Left, JoyButton.DpadLeft), (Key.Right, JoyButton.DpadRight), Input.GetJoyAxis(0, JoyAxis.LeftX));
        _controls = new ViewControls(held, _presses, (steer, Tilt((Key.Down, JoyButton.DpadDown), (Key.Up, JoyButton.DpadUp), -Input.GetJoyAxis(0, JoyAxis.LeftY))), (0, 0), 0,
            Input.IsKeyPressed(Key.E) ? 1 : Input.GetJoyAxis(0, JoyAxis.TriggerRight));
    }

    private static int BitOperations(ViewButtons button) => System.Numerics.BitOperations.TrailingZeroCount((int)button);

    // The controls that give these keys
    private static ViewControls Controls(ushort keys)
    {
        ViewButtons Button(ushort key, ViewButtons button) => (keys & key) != 0 ? button : 0;
        var held = Button(BoatRace.KeyA, ViewButtons.Bottom) | Button(BoatRace.KeyB, ViewButtons.Left) | Button(RaceItems.KeyThrow, ViewButtons.RightShoulder)
            | Button(RaceItems.KeyDive, ViewButtons.LeftShoulder);
        return new ViewControls(held, [], ((keys & BoatRace.KeyRight) != 0 ? 1 : (keys & BoatRace.KeyLeft) != 0 ? -1 : 0, 0), (0, 0), 0, (keys & BoatRace.KeyBoost) != 0 ? 1 : 0);
    }

    private void Shoot(double at)
    {
        if (_shots.Count == 0 || at < _shots[0].At)
        {
            return;
        }

        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_folder, _shots[0].Name + ".png"));
        GD.Print($"{_shots[0].Name} at {at:0.00} s");
        _shots.RemoveAt(0);
        if (_shots.Count == 0)
        {
            var times = _drawn.Skip(120).Order().Select(time => time * 1000).ToList();
            if (times.Count > 0)
            {
                GD.Print($"{times.Count} frames: middle {times[times.Count / 2]:0.00} ms, p99 {times[(int)(times.Count * 0.99)]:0.00} ms, worst {times[^1]:0.00} ms, "
                    + $"{RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) >> 20} MB of video memory");
            }

            GetTree().Quit();
        }
    }

    public override void _ExitTree()
    {
        _run?.View.Close();
        _record?.Dispose();
    }
}
