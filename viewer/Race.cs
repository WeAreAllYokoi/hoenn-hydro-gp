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

    /// <summary>Starts a run. <paramref name="pilot"/>: the race's test pilot drives instead of the keyboard.</summary>
    public void Begin(string folder, Camera3D cam, bool pilot)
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
    }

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
        }
        else
        {
            if (Input.IsKeyPressed(Key.Left)) keys |= BoatRace.KeyLeft;
            if (Input.IsKeyPressed(Key.Right)) keys |= BoatRace.KeyRight;
            if (Input.IsKeyPressed(Key.Z) || Input.IsKeyPressed(Key.Up)) keys |= BoatRace.KeyA;
            if (Input.IsKeyPressed(Key.Enter))
            {
                _race.Reset(StartX * 8 + 4, StartY * 8 + 4, StartDegrees);
                _start = _frame;
                _restarted = true;
            }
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
        // One racer in this test, so always first of one; the clock counts from the start (or the last restart)
        _hud.Show((_frame - _start) / 60.0, 1, 1, World(_race.Ship));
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
