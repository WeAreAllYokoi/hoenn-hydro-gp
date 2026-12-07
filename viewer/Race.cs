// Race test (development): the water race's own Infinite Turbo Boat port (BoatRace.cs, unchanged) runs the boat, and its
// camera, which drew the original's Mode 7 floor, places Godot's camera over the 3D course instead.
using EmeraldExpansion.Mods.WaterRace;
using Godot;

public partial class Race : Node3D
{
    // The islands course's corner in course-maps.json's blocks (Course.Islands puts Mossdeep City at 160, 40; course-maps.json
    // at 640, 100)
    private const int CourseX = 480, CourseY = 60;
    // The course's start and heading (Course.Islands)
    private const int StartX = 198, StartY = 82, StartDegrees = 180;
    // Godot units are the 3D course's: 16 per block. The race's pixels are 8 per block.
    private const float UnitScale = 2f;
    // The GBA's view: 160 lines with the Mode 7 distance at 160, so 53.13 degrees high, and the horizon on the top line, so
    // looking 26.57 degrees down.
    private const float Fov = 53.13f, Pitch = 26.57f;

    // Set by Begin
    private BoatRace? _race;
    private TestPilot? _pilot;
    private byte[] _water = [];
    private int _gx, _gy, _gw, _gh, _frame;
    private Camera3D? _cam;
    private Node3D? _boat;
    private RiderLook? _look;
    private bool _restarted;

    /// <summary>
    /// Starts a run on the course in <paramref name="folder"/>, with the rings in <paramref name="rings"/>.
    /// <paramref name="pilot"/>: the race's test pilot drives instead of the player.
    /// </summary>
    public void Begin(string folder, string rings, Camera3D cam, bool pilot)
    {
        _cam = cam;
        // The walls are the 3D course's (water.bin, from the course builder), not the in-game race's
        // (CourseArt.IsWater): shallow water and the sea rocks the builder lays flat are open here
        using (var f = Godot.FileAccess.Open(folder.PathJoin("water.bin"), Godot.FileAccess.ModeFlags.Read))
        {
            (_gx, _gy, _gw, _gh) = ((int)f.Get32(), (int)f.Get32(), (int)f.Get32(), (int)f.Get32());
            _water = f.GetBuffer(_gw * _gh);
        }
        _race = new BoatRace((x, y) => _bumped = !IsWater(x >> 3, y >> 3));
        _race.Reset(StartX * 8 + 4, StartY * 8 + 4, StartDegrees);
        _pilot = pilot ? new TestPilot() : null;
        // The racer: racer.png from the course folder (the in-game race's picture, see README), drawn as Riders.cs draws
        // racers, else an orange block the size of a racer, pointed the way it heads
        string picture = folder.PathJoin("racer.png");
        Image? racer = null;
        if (Godot.FileAccess.FileExists(picture))
        {
            racer = Image.LoadFromFile(picture);
            _look = new RiderLook(this, RiderPictures.Load(racer, OS.GetEnvironment("COURSE_PICTURES"), null));
            _boat = _look.Sprite;
        }
        else
        {
            var mesh = new BoxMesh { Size = new Vector3(10, 6, 16) };
            var mat = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.55f, 0.1f) };
            _boat = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat };
            AddChild(_boat);
        }
        // The HUD over the picture, on the GBA's 240x160 grid enlarged to the window
        var layer = new CanvasLayer();
        AddChild(layer);
        _hud = new RaceHud();
        layer.AddChild(_hud);
        _hud.Load(folder);
        // The first placement jumps to the start, as a restart does
        _restarted = true;
        Rings(folder, rings);
        SetUpItems(racer);
        Place();
        Record();
    }

    // The rings: src/CourseBuilder/rings.json, [{x, z, heading}] in course units (made by viewer/rings_from_line.py from a
    // driven line), each drawn with the Watercraft Kit's gate, the last with its finish gate. A ring counts when the boat
    // comes within RingReach of its centre, from either side; they count in order, so a missed ring means going back. Only
    // the next RingsShown rings are drawn, and the next one is tinted green.
    private const float RingScale = 11f, RingReach = 36f;
    private const int RingsShown = 5;
    private static readonly StandardMaterial3D NextTint = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        AlbedoColor = new Color(0.2f, 1f, 0.35f, 0.75f),
    };
    private readonly System.Collections.Generic.List<Node3D> _rings = [];
    private readonly System.Collections.Generic.List<float> _headings = [];
    // The rings' middles, in course units (x, z)
    private readonly System.Collections.Generic.List<Vector2> _ringCentres = [];
    // A turn of more than this between two rings: the rings after it stay hidden until the one before it is passed, so a
    // player coming back the way they went doesn't see the return leg's rings early
    private const float TurnAround = 90f;
    private int _nextRing;

    private void Rings(string folder, string list)
    {
        if (!Godot.FileAccess.FileExists(list))
        {
            GD.PushError($"no rings: {list} is missing");
            return;
        }
        // The gates come with the course (the course builder copies the kit); a course built before the rings has none
        string kit = folder.PathJoin("scenery/watercraft");
        var (ring, finish) = (Model(kit.PathJoin("gate.glb")), Model(kit.PathJoin("gate-finish.glb")));
        if (ring is null || finish is null)
        {
            ring?.Free();
            finish?.Free();
            GD.PushError($"no rings: {kit} has no gate.glb and gate-finish.glb (build the course again)");
            return;
        }
        var rings = (Godot.Collections.Array)Json.ParseString(Godot.FileAccess.GetFileAsString(list));
        for (int i = 0; i < rings.Count; i++)
        {
            var r = (Godot.Collections.Dictionary)rings[i];
            var gate = (Node3D)(i == rings.Count - 1 ? finish : ring).Duplicate();
            gate.Scale = Vector3.One * RingScale;
            gate.Position = new Vector3((float)r["x"], 0, (float)r["z"]);
            gate.RotationDegrees = new Vector3(0, -(float)r["heading"], 0);
            AddChild(gate);
            _rings.Add(gate);
            _headings.Add((float)r["heading"]);
            _ringCentres.Add(new Vector2((float)r["x"], (float)r["z"]));
        }
        // The two loaded gates were only copied from
        ring.Free();
        finish.Free();
        GD.Print($"{_rings.Count} rings");
        ShowRings();
    }

    private static Node3D? Model(string path)
    {
        var doc = new GltfDocument();
        var state = new GltfState();
        return doc.AppendFromFile(path, state) == Error.Ok ? doc.GenerateScene(state) as Node3D : null;
    }

    // Rings in a row: every third earns a boost (BoatRace.AddBoost). Crossing the next ring's line beside it (within four
    // times RingReach of its centre), either way, is a miss and starts the count again; the ring still has to be passed.
    private int _streak;
    private float _side;

    private void PassRings()
    {
        if (_race is null || _nextRing >= _rings.Count) return;
        var at = World(_race.Ship);
        var ring = _rings[_nextRing];
        var off = new Vector2(at.X - ring.Position.X, at.Z - ring.Position.Z);
        float h = Mathf.DegToRad(_headings[_nextRing]);
        float side = off.Dot(new Vector2(Mathf.Sin(h), -Mathf.Cos(h)));
        float across = Mathf.Abs(off.Dot(new Vector2(Mathf.Cos(h), Mathf.Sin(h))));
        if (off.Length() < RingReach)
        {
            _nextRing++;
            _side = 0;
            ShowRings(_nextRing);
            if (++_streak % 3 == 0) _race.AddBoost();
            string passed = _nextRing == _rings.Count
                ? $"finish, frame {_frame - _start}"
                : $"ring {_nextRing} of {_rings.Count}, {_streak} in a row";
            GD.Print(passed);
            return;
        }
        if (_side != 0 && Mathf.Sign(side) != Mathf.Sign(_side) && across < RingReach * 4 && _streak > 0)
        {
            _streak = 0;
            GD.Print($"missed ring {_nextRing + 1}");
        }
        _side = side;
    }

    private void ShowRings(int next = 0)
    {
        if (next == 0) (_streak, _side) = (0, 0);
        _nextRing = next;
        int last = Math.Min(next + RingsShown, _rings.Count) - 1;
        for (int k = next; k < last; k++)
        {
            if (Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(_headings[k]), Mathf.DegToRad(_headings[k + 1]))) > Mathf.DegToRad(TurnAround))
            {
                last = k;
                break;
            }
        }
        for (int i = 0; i < _rings.Count; i++)
        {
            _rings[i].Visible = i >= next && i <= last;
            foreach (var mesh in _rings[i].FindChildren("*", "MeshInstance3D", true, false))
                ((MeshInstance3D)mesh).MaterialOverlay = i == next ? NextTint : null;
        }
    }

    // COURSE_RECORD=<file.csv> (development): writes the boat's path, every 10 race frames, so a driven line can become the
    // course's rings. Each restart starts a new file, numbered after the first (path-2.csv, path-3.csv...).
    private System.IO.StreamWriter? _record;
    private int _run;
    private bool _enterHeld, _cameraHeld;

    private void Record()
    {
        string path = OS.GetEnvironment("COURSE_RECORD");
        if (path == "") return;
        _record?.Dispose();
        _run++;
        if (_run > 1) path = System.IO.Path.ChangeExtension(path, null) + $"-{_run}" + System.IO.Path.GetExtension(path);
        _record = new System.IO.StreamWriter(path) { AutoFlush = true };
        _record.WriteLine("frame,x,z,heading");
        GD.Print($"recording to {path}");
    }

    public override void _ExitTree() => _record?.Dispose();

    // A boost widens the view a little, the turbo more, easing in and out (Place); the racer's own effects are Riders.cs's
    private float _fovKick;

    // A block of the course, in the course's own blocks
    private bool IsWater(int x, int y)
    {
        int gx = x + CourseX - _gx, gy = y + CourseY - _gy;
        return gx >= 0 && gy >= 0 && gx < _gw && gy < _gh && _water[gy * _gw + gx] == 1;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_race is null || _hud is null) return;
        ushort keys = 0;
        if (_pilot != null)
        {
            keys = _pilot.Keys(_race.Position, _race.CameraDegrees);
            // COURSE_BOOST_TEST=boost|turbo (development): the pilot is given boosts at frame 280 and fires one by tapping the
            // engine three times, for stills of the effects (the pilot saves one at frame 300); button fires one boost with
            // the boost button instead
            string test = OS.GetEnvironment("COURSE_BOOST_TEST");
            if (test != "" && _frame == 280)
                for (int i = test == "turbo" ? 3 : 1; i > 0; i--) _race.AddBoost();
            if (test is "boost" or "turbo" && _frame is >= 280 and <= 286) keys = (ushort)(_frame % 2 == 1 ? BoatRace.KeyA : 0);
            if (test == "button" && _frame == 284) keys |= BoatRace.KeyBoost;
        }
        else
        {
            // Keyboard, or a controller: the left stick or the D-pad steers, A is the engine, B (X on the keyboard) brakes,
            // the right trigger (Space) fires a boost, Start starts again and Y changes the camera
            float stick = Input.GetJoyAxis(0, JoyAxis.LeftX);
            if (Input.IsKeyPressed(Key.Left) || Input.IsJoyButtonPressed(0, JoyButton.DpadLeft) || stick < -0.4f)
                keys |= BoatRace.KeyLeft;
            if (Input.IsKeyPressed(Key.Right) || Input.IsJoyButtonPressed(0, JoyButton.DpadRight) || stick > 0.4f)
                keys |= BoatRace.KeyRight;
            if (Input.IsKeyPressed(Key.Z) || Input.IsKeyPressed(Key.Up) || Input.IsJoyButtonPressed(0, JoyButton.A))
                keys |= BoatRace.KeyA;
            if (Input.IsKeyPressed(Key.Space) || Input.GetJoyAxis(0, JoyAxis.TriggerRight) > 0.3f)
                keys |= BoatRace.KeyBoost;
            if (Input.IsKeyPressed(Key.X) || Input.IsJoyButtonPressed(0, JoyButton.B))
                keys |= BoatRace.KeyB;
            keys |= ItemKeys();
            bool camera = Input.IsJoyButtonPressed(0, JoyButton.Y);
            if (camera && !_cameraHeld) CameraMode = CameraMode % 4 + 1;
            _cameraHeld = camera;
            if (Input.IsKeyPressed(Key.Enter) || Input.IsJoyButtonPressed(0, JoyButton.Start))
            {
                ShowRings();
                _race.Reset(StartX * 8 + 4, StartY * 8 + 4, StartDegrees);
                RestartItems();
                _start = _frame;
                _restarted = true;
                if (!_enterHeld) Record();
            }
            _enterHeld = Input.IsKeyPressed(Key.Enter) || Input.IsJoyButtonPressed(0, JoyButton.Start);
            if (Input.IsKeyPressed(Key.Key1)) CameraMode = 1;
            if (Input.IsKeyPressed(Key.Key2)) CameraMode = 2;
            if (Input.IsKeyPressed(Key.Key3)) CameraMode = 3;
            if (Input.IsKeyPressed(Key.Key4)) CameraMode = 4;
        }
        // Driving the test, the race clock never runs out (Infinite Turbo Boat stops the boat at time up); the pilot keeps it
        if (_pilot == null) _race.FramesLeft = Math.Max(_race.FramesLeft, 2);
        _bumped = false;
        _race.Step(keys);
        StepItems(keys);
        _frame++;
        // Say where the boat bumps, a second apart at most, so a stuck boat shows in the log
        if (_bumped && _frame - _lastBump > 60)
        {
            _lastBump = _frame;
            GD.Print($"bump at block ({_race.Position.X >> 3}, {_race.Position.Y >> 3}) of the course, frame {_frame}");
        }
        if (_pilot != null && Shots != "" && _frame is 60 or 300 or 560 or 820)
            GetViewport().GetTexture().GetImage().SavePng(Shots.PathJoin($"race-camera{CameraMode}-frame{_frame}.png"));
        if (_pilot != null && _frame % 300 == 0)
            GD.Print($"frame {_frame}: block ({_race.Position.X >> 3}, {_race.Position.Y >> 3}), heading {_race.CameraDegrees}");
        Place();
        PassRings();
        if (_record != null && (_frame - _start) % 10 == 0)
        {
            var at = World(_race.Ship);
            _record.WriteLine(FormattableString.Invariant($"{_frame - _start},{at.X:F1},{at.Z:F1},{_race.CameraDegrees}"));
        }
        // The place among the stand-ins (first of one without them); the clock counts from the start (or the last restart)
        var (place, racers) = Standing();
        _hud.Show((_frame - _start) / 60.0, place, racers, World(_race.Ship));
        _hud.Boosts = _race.Boosts;
        _hud.Balls = _me?.Balls ?? 0;
        _hud.Dives = _me?.Dives ?? 0;
        ItemShots();
    }

    private RaceHud? _hud;
    private int _start;
    private int _lastBump = -1000;
    private bool _bumped;

    private Vector3 World(Vec v) => new(CourseX * 16 + v.X / 256f * UnitScale, v.Y / 256f * UnitScale, CourseY * 16 + v.Z / 256f * UnitScale);

    /// <summary>
    /// The camera: 1 Infinite Turbo Boat's own (its Mode 7 camera, low and close); 2 a chase camera 30 degrees down; 3 a high
    /// chase camera 45 degrees down; 4 first person, from the boat. Keys 1 to 4 switch while driving.
    /// </summary>
    public int CameraMode { get; set; } = 1;

    // Distance behind the boat, angle down, how far ahead it looks and the field of view, for cameras 2 and 3 (16 units a block)
    private static readonly (float Back, float Down, float Ahead, float Fov)[] Chase = [(140, 30, 40, 60), (260, 45, 80, 55)];

    private void Place()
    {
        if (_race is null || _cam is null || _boat is null) return;
        var ahead = new Vec(0, 0, -256).RotateY(-_race.CameraDegrees);
        var forward = new Vector3(ahead.X, 0, ahead.Z).Normalized();
        var ship = World(_race.Ship);
        _boat.Visible = CameraMode != 4;
        switch (CameraMode)
        {
            case 2 or 3:
                var (back, down, look, fov) = Chase[CameraMode - 2];
                _cam.Fov = fov;
                _cam.Position = ship - forward * back + Vector3.Up * back * Mathf.Tan(Mathf.DegToRad(down));
                _cam.LookAt(ship + forward * look, Vector3.Up);
                break;
            case 4:
                // Eye height a block above the water, looking just under the horizon
                _cam.Fov = 75;
                _cam.Position = ship + Vector3.Up * 16 + forward * 6;
                _cam.LookAt(_cam.Position + forward - Vector3.Up * Mathf.Tan(Mathf.DegToRad(4)), Vector3.Up);
                break;
            default:
                _cam.Fov = Fov;
                _cam.Position = World(_race.Camera);
                _cam.LookAt(_cam.Position + forward - Vector3.Up * Mathf.Tan(Mathf.DegToRad(Pitch)), Vector3.Up);
                break;
        }
        // A boost widens the view a little, the turbo more, easing in and out
        _fovKick = Mathf.Lerp(_fovKick, _race.BoostFrames > 0 ? (_race.Turbo ? 16f : 7f) : 0f, 0.12f);
        _cam.Fov += _fovKick;
        if (_race.Fired) GD.Print($"{(_race.Turbo ? "turbo" : "boost")} at frame {_frame}, {_race.Boosts} left");
        if (_look is not null)
        {
            _look.Place(ship, forward, _frame, PlayerState());
        }
        else
        {
            _boat.Position = ship + Vector3.Up * 3;
            _boat.LookAt(ship + Vector3.Up * 3 + forward, Vector3.Up);
            _boat.RotateObjectLocal(Vector3.Forward, Mathf.DegToRad(_race.AngleOffset));
        }
        // Movement is smoothed between race frames (physics interpolation); a restart jumps instead
        if (_restarted)
        {
            _restarted = false;
            _cam.ResetPhysicsInterpolation();
            _boat.ResetPhysicsInterpolation();
            _look?.Reset();
        }
        PlaceItems();
    }

    /// <summary>Where the pilot saves stills (frames 60, 300, 560 and 820); empty for none.</summary>
    public string Shots { get; set; } = "";
    public bool Done => _pilot?.IsDone == true || _race?.IsOver == true;
    public int Frame => _frame;
}

namespace EmeraldExpansion.Mods.WaterRace
{
    /// <summary>The one value TestPilot reads from the mod: the race's pixels are half the overworld's.</summary>
    internal static class WaterRaceMod
    {
        public const int Scale = 2;
    }
}
