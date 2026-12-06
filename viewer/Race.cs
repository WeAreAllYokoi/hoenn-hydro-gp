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
    private Sprite3D? _racer;
    private CpuParticles3D? _wake;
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
        // The racer: racer.png from the course folder (the in-game race's picture, see README), else an orange block the size
        // of a racer, pointed the way it heads
        string picture = folder.PathJoin("racer.png");
        if (Godot.FileAccess.FileExists(picture))
        {
            _racer = RacerPicture(Image.LoadFromFile(picture));
            _boat = _racer;
            _wake = Wake();
            AddChild(_wake);
        }
        else
        {
            var mesh = new BoxMesh { Size = new Vector3(10, 6, 16) };
            var mat = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.55f, 0.1f) };
            _boat = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat };
        }
        AddChild(_boat);
        // The HUD over the picture, on the GBA's 240x160 grid enlarged to the window
        var layer = new CanvasLayer();
        AddChild(layer);
        _hud = new RaceHud();
        layer.AddChild(_hud);
        _hud.Load(folder);
        // The first placement jumps to the start, as a restart does
        _restarted = true;
        Place();
        Record();
        Rings(folder, rings);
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

    // The racer's picture at 70% of Emerald's scale (units are the GBA's pixels): upright on the water, turned to face the
    // camera, its lower edge 2 pixels under the surface. Emerald's flat surf splash, the white pixels on the outside of the
    // ride's lower edge, is left off: it doesn't bob with the water, and the wake takes its place. The rule (near-white
    // pixels touching clear ones in the bottom 12 rows) would also trim a ride whose own lower edge is white.
    private const float RacerScale = 0.7f;

    private static Sprite3D RacerPicture(Image image)
    {
        image.Convert(Image.Format.Rgba8);
        int w = image.GetWidth(), h = image.GetHeight();
        for (int pass = 0; pass < 3; pass++)
        {
            var clear = new System.Collections.Generic.List<(int, int)>();
            for (int y = Math.Max(0, h - 12); y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var c = image.GetPixel(x, y);
                    if (c.A > 0 && c.R > 0.78f && c.G > 0.78f && c.B > 0.78f && Clear(image, x - 1, y) | Clear(image, x + 1, y)
                        | Clear(image, x, y - 1) | Clear(image, x, y + 1))
                        clear.Add((x, y));
                }
            }
            foreach (var (x, y) in clear) image.SetPixel(x, y, new Color(0, 0, 0, 0));
        }
        return new Sprite3D
        {
            Texture = ImageTexture.CreateFromImage(image), PixelSize = RacerScale, Offset = new Vector2(0, h / 2f - 2),
            Billboard = BaseMaterial3D.BillboardModeEnum.FixedY, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            AlphaCut = SpriteBase3D.AlphaCutMode.Discard, Shaded = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    // Off the picture counts as clear
    private static bool Clear(Image image, int x, int y) =>
        x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight() || image.GetPixel(x, y).A == 0;

    // The wake: white foam flecks left on the water round the ride's waterline and behind it, drifting back and out,
    // growing and fading in under a second
    private static CpuParticles3D Wake()
    {
        var foam = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
        };
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0.9f));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        var grow = new Curve();
        grow.AddPoint(new Vector2(0, 0.6f));
        grow.AddPoint(new Vector2(1, 1.8f));
        return new CpuParticles3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(3, 3), Material = foam }, Amount = 90, Lifetime = 0.9, LocalCoords = false,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(8, 0, 2),
            Direction = new Vector3(0, 0, -1), Spread = 35, Flatness = 1, Gravity = Vector3.Zero, InitialVelocityMin = 6, InitialVelocityMax = 14,
            ColorRamp = fade, ScaleAmountCurve = grow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    // Boost and turbo effects: when one fires, a ring of spray bursts out round the racer, bigger and bluer for the turbo;
    // while the turbo runs, a trail of bright sparks streams behind and the racer flickers light blue
    private float _fovKick;
    private CpuParticles3D? _burst, _trail;

    private void Boosted()
    {
        if (_race is null || _boat is null) return;
        _burst ??= Burst();
        _trail ??= Trail();
        var ship = _boat.Position;
        _burst.Position = ship + Vector3.Up * 2;
        if (_race.Fired)
        {
            GD.Print($"{(_race.Turbo ? "turbo" : "boost")} at frame {_frame}, {_race.Boosts} left");
            _burst.Amount = _race.Turbo ? 120 : 50;
            _burst.InitialVelocityMax = _race.Turbo ? 90 : 50;
            _burst.Color = _race.Turbo ? new Color(0.55f, 0.9f, 1f) : Colors.White;
            _burst.Restart();
        }
        var ahead = new Vec(0, 0, -256).RotateY(-_race.CameraDegrees);
        var forward = new Vector3(ahead.X, 0, ahead.Z).Normalized();
        _trail.Position = ship - forward * 8 + Vector3.Up * 4;
        _trail.LookAt(_trail.Position - forward, Vector3.Up);
        _trail.Emitting = _race.Turbo && _race.BoostFrames > 0;
        if (_racer is not null)
            _racer.Modulate = _trail.Emitting && _frame / 3 % 2 == 0 ? new Color(0.7f, 0.95f, 1f) : Colors.White;
    }

    private CpuParticles3D Burst()
    {
        var p = Foam(new PlaneMesh { Size = new Vector2(4, 4) });
        p.OneShot = true;
        p.Emitting = false;
        p.Explosiveness = 1;
        p.Lifetime = 0.6;
        p.Direction = new Vector3(1, 0, 0);
        p.Spread = 180;
        p.Flatness = 1;
        p.InitialVelocityMin = 25;
        AddChild(p);
        return p;
    }

    private CpuParticles3D Trail()
    {
        var p = Foam(new SphereMesh { Radius = 1.2f, Height = 2.4f, RadialSegments = 6, Rings = 3 });
        p.Amount = 80;
        p.Lifetime = 0.5;
        p.Emitting = false;
        p.Direction = new Vector3(0, 0.3f, -1);
        p.Spread = 20;
        p.InitialVelocityMin = 20;
        p.InitialVelocityMax = 40;
        p.Color = new Color(0.6f, 0.95f, 1f);
        AddChild(p);
        return p;
    }

    // Unshaded, fading flecks that stay where they're left, as the wake's
    private static CpuParticles3D Foam(Mesh mesh)
    {
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
        });
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 1));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        return new CpuParticles3D
        {
            Mesh = mesh, LocalCoords = false, Gravity = Vector3.Zero, ColorRamp = fade,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    // Emerald's surf bobbing (UpdateBobbingEffect in field_effect_helpers.c): the ride and its rider move a pixel every 4
    // frames, up to 4 pixels and back down, turning every 16 frames
    private static int Bob(int frame)
    {
        int phase = frame % 32;
        return phase <= 16 ? phase / 4 : 4 - (phase - 16) / 4;
    }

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
            // engine three times, for stills of the effects (the pilot saves one at frame 300)
            string test = OS.GetEnvironment("COURSE_BOOST_TEST");
            if (test != "" && _frame == 280)
                for (int i = test == "turbo" ? 3 : 1; i > 0; i--) _race.AddBoost();
            if (test != "" && _frame is >= 280 and <= 286) keys = (ushort)(_frame % 2 == 1 ? BoatRace.KeyA : 0);
        }
        else
        {
            // Keyboard, or a controller: the left stick or the D-pad steers, A or the right trigger is the engine, B (X on
            // the keyboard) brakes, Start starts again and Y changes the camera
            float stick = Input.GetJoyAxis(0, JoyAxis.LeftX);
            if (Input.IsKeyPressed(Key.Left) || Input.IsJoyButtonPressed(0, JoyButton.DpadLeft) || stick < -0.4f)
                keys |= BoatRace.KeyLeft;
            if (Input.IsKeyPressed(Key.Right) || Input.IsJoyButtonPressed(0, JoyButton.DpadRight) || stick > 0.4f)
                keys |= BoatRace.KeyRight;
            if (Input.IsKeyPressed(Key.Z) || Input.IsKeyPressed(Key.Up) || Input.IsJoyButtonPressed(0, JoyButton.A)
                || Input.GetJoyAxis(0, JoyAxis.TriggerRight) > 0.3f)
                keys |= BoatRace.KeyA;
            if (Input.IsKeyPressed(Key.X) || Input.IsJoyButtonPressed(0, JoyButton.B))
                keys |= BoatRace.KeyB;
            bool camera = Input.IsJoyButtonPressed(0, JoyButton.Y);
            if (camera && !_cameraHeld) CameraMode = CameraMode % 4 + 1;
            _cameraHeld = camera;
            if (Input.IsKeyPressed(Key.Enter) || Input.IsJoyButtonPressed(0, JoyButton.Start))
            {
                ShowRings();
                _race.Reset(StartX * 8 + 4, StartY * 8 + 4, StartDegrees);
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
        // One racer in this test, so always first of one; the clock counts from the start (or the last restart)
        _hud.Show((_frame - _start) / 60.0, 1, 1, World(_race.Ship));
        _hud.Boosts = _race.Boosts;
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
        Boosted();
        if (_racer is not null)
        {
            _racer.Position = ship + Vector3.Up * (0.5f + Bob(_frame) * RacerScale);
            if (_wake is not null)
            {
                _wake.Position = ship - forward * 2 + Vector3.Up * 0.6f;
                _wake.LookAt(_wake.Position - forward, Vector3.Up);
            }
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
        }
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
