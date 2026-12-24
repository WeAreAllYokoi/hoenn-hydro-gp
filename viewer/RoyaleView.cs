// Battle royale test (development): a round of the battle royale (src/HoennHydroGp/Royale.cs) on the 3D course, the player
// and stand-in riders on the race's own handling (BoatRace). Started by viewer.gd with COURSE_RACE=royale (the player drives)
// or royale-pilot (a stand-in drives the player's rider too).
//
// ROYALE_PICTURES: the folder royale_pictures.py wrote (Electrode, the Poké Ball, the HUD's letters). ROYALE_RIDERS: riders in
// the round (16). ROYALE_SEED: the round's random seed. ROYALE_PACE: runs the circle that many times faster, for quick tests.
// ROYALE_STOCK: every rider starts holding the most dives, Poké Balls and Electrode they can carry, and 2 boosts, for quick tests.
// ROYALE_SHOTS: a folder to save a picture of each state the player's rider reaches (the countdown, GO!, the start, outside
// the circle, diving, a Poké Ball on its way, a hit, out, Electrode thrown, a boost picked up, a ram, on a ramp, in the air, landed,
// a ramp sinking, the round over), then the window closes when the round ends. ROYALE_PADLOG: prints the controllers found and each button pressed.
using EmeraldExpansion.Mods.WaterRace;
using EmeraldExpansion.Mods.WaterRace.View;
using Godot;

public partial class RoyaleView : Node3D
{
    // The race's course corner in course-maps.json's blocks (as viewer/Race.cs), and 2 course units to a race pixel
    private const int CourseX = 480, CourseY = 60;
    private const float UnitScale = 2f;
    // The arena's middle is picked inside the islands course's area (race pixels): Mossdeep's south shore to Pacifidlog
    private static readonly (int, int, int, int) ArenaArea = (200, 560, 1700, 1860);
    // The chase camera: distance behind, degrees down, how far ahead it looks, field of view (Race.cs's cameras 2 and 3)
    private static readonly (float Back, float Down, float Ahead, float Fov)[] Chase = [(140, 30, 40, 60), (260, 45, 80, 55)];

    private Royale? _round;
    private readonly List<RoyalePilot?> _pilots = [];
    private OpenSea? _sea;
    private int _frame;
    private readonly List<MeshInstance3D> _shadows = [];
    private readonly List<(Node3D Model, float Down)> _ramps = [];
    private Camera3D? _cam;
    private readonly List<RiderLook> _riders = [];
    private readonly List<Node3D> _pickups = [];
    private ThrownBallLooks? _thrown;
    private MeshInstance3D? _edge;
    private ColorRect? _outside;
    private RoyaleHud? _hud;
    private Texture2D _ballTexture = new ImageTexture();
    private Image _electrode = new();
    private readonly List<Node3D> _thrownElectrodes = [];
    private readonly List<CpuParticles3D> _sprays = [];
    private float _ramKick, _lift;
    private string _shots = "";
    private readonly HashSet<string> _taken = [];
    private int _chase;
    private bool _restartHeld, _cameraHeld, _restarted, _leaveReady;
    private int _outFrames;

    /// <summary>Starts a round on the course in <paramref name="folder"/>; <paramref name="pilot"/>: a stand-in drives the player.</summary>
    public void Begin(string folder, Camera3D cam, bool pilot)
    {
        _cam = cam;
        var walls = new CourseWalls(System.IO.File.ReadAllBytes(folder.PathJoin("water.bin")));
        byte[] Places(string name) => System.IO.File.ReadAllBytes(ProjectSettings.GlobalizePath($"res://../src/CourseBuilder/{name}"));
        _sea = new OpenSea(walls, Places("course-maps.json"));
        var ramps = Ramp.Read(Places("ramps.json"), walls);
        string kit = ProjectSettings.GlobalizePath("res://../third_party/kenney-watercraft-kit/glTF/ramp-wide.glb");
        foreach (var ramp in ramps)
        {
            var model = RoyaleModels.RampModel(kit);
            model.Position = World(ramp.X, ramp.Y);
            model.RotationDegrees = new Vector3(0, -ramp.Degrees, 0);
            AddChild(model);
            _ramps.Add((model, 0));
        }
        string pictures = OS.GetEnvironment("ROYALE_PICTURES");
        _shots = OS.GetEnvironment("ROYALE_SHOTS");
        int riders = int.TryParse(OS.GetEnvironment("ROYALE_RIDERS"), out int n) ? Math.Max(2, n) : 16;
        int seed = int.TryParse(OS.GetEnvironment("ROYALE_SEED"), out int s) ? s : (int)Time.GetTicksMsec();
        int pace = int.TryParse(OS.GetEnvironment("ROYALE_PACE"), out int p) ? Math.Max(1, p) : 1;
        var settings = new RoyaleSettings();
        settings = settings with
        {
            Stages = settings.Stages.Select(t => t with { Frames = Math.Max(1, t.Frames / pace) }).ToList(),
        };
        if (OS.GetEnvironment("ROYALE_STOCK") != "") settings = settings with
        {
            StartDives = settings.DivesHeld, StartBalls = settings.BallsHeld, StartElectrodes = settings.ElectrodesHeld,
            StartBoosts = 2,
        };
        _round = new Royale(_sea.IsWall, settings, seed, ramps, walls.IsWall);
        _round.Start(riders, ArenaArea);
        GD.Print($"battle royale: {riders} riders, seed {seed}, circle at block ({(int)_round.Circle.X >> 3}, {(int)_round.Circle.Y >> 3})");
        if (OS.GetEnvironment("ROYALE_PADLOG") != "")
            foreach (int pad in Input.GetConnectedJoypads()) GD.Print($"controller {pad}: {Input.GetJoyName(pad)} ({Input.GetJoyGuid(pad)})");
        for (int i = 0; i < riders; i++) _pilots.Add(i == 0 && !pilot ? null : new RoyalePilot(seed + i + 1));

        var looks = RiderPictures.Of(RaceOpening.Unpack(System.IO.File.ReadAllBytes(folder.PathJoin("racer.bin"))).Racers[0]);
        for (int i = 0; i < riders; i++) _riders.Add(new RiderLook(this, looks));
        var ball = Image.LoadFromFile(pictures.PathJoin("ball.png"));
        _ballTexture = ImageTexture.CreateFromImage(ball);
        _thrown = new ThrownBallLooks(this, _ballTexture);
        _electrode = Image.LoadFromFile(pictures.PathJoin("electrode.png"));
        foreach (var pickup in _round.Pickups)
        {
            var node = pickup.Kind switch
            {
                PickupKind.Dive => PickupModels.DiveBubble(),
                PickupKind.Ball => PickupModels.BallPickup(_ballTexture),
                PickupKind.Electrode => RoyaleModels.ElectrodeInBubble(_electrode),
                _ => RoyaleModels.BoostPickup(),
            };
            node.Position = World(pickup.X, pickup.Y);
            AddChild(node);
            _pickups.Add(node);
        }
        _edge = RoyaleModels.Edge();
        AddChild(_edge);

        var layer = new CanvasLayer();
        AddChild(layer);
        _outside = new ColorRect { Color = new Color(0.47f, 0.16f, 0.43f, 0.16f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _outside.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_outside);
        _hud = new RoyaleHud();
        layer.AddChild(_hud);
        // The whole course and the sea round it; the map shows the part the circle is in
        var corner = World(-OpenSea.Margin * 8, -OpenSea.Margin * 8);
        _hud.Load(pictures, new Rect2(corner.X, corner.Z, (walls.Width + OpenSea.Margin * 2) * 16, (walls.Height + OpenSea.Margin * 2) * 16));
        _restarted = true;
        Place();
    }

    // ROYALE_PADLOG: prints each controller button as it's pressed, to check a pad's buttons reach the test
    public override void _Input(InputEvent e)
    {
        if (e is InputEventJoypadButton { Pressed: true } b && OS.GetEnvironment("ROYALE_PADLOG") != "")
            GD.Print($"controller {b.Device}: button {b.ButtonIndex} ({(int)b.ButtonIndex})");
    }

    private static Vector3 World(float x, float y) => new(CourseX * 16 + x * UnitScale, 0, CourseY * 16 + y * UnitScale);

    private static Vector3 World(Vec v) => World(v.X / 256f, v.Z / 256f);

    public override void _PhysicsProcess(double delta)
    {
        if (_round is null || _hud is null) return;
        var keys = new ushort[_round.Riders.Count];
        foreach (var r in _round.Riders)
            keys[r.Id] = _pilots[r.Id]?.Keys(_round, r) ?? PlayerKeys();
        if (!_round.IsOver)
        {
            _round.Step(keys);
            foreach (var e in _round.Events) GD.Print($"frame {_round.Frame}: {e}");
        }
        _frame++;
        if (Controls()) return;
        Place();
        Shots();
    }

    // Keyboard, or a controller by position: the left stick or the D-pad steers; the bottom face button (B on a
    // Nintendo-layout pad), X or Up is the engine; the right trigger (ZR), E or Space fires a boost; the left face button (Y on
    // a Nintendo-layout pad) or C brakes and drifts; the right face button (A on a Nintendo-layout pad) or Z rams; L or A dives; R or S
    // throws a Poké Ball; the top face button (X on a Nintendo-layout pad) or D throws Electrode.
    private static ushort PlayerKeys()
    {
        ushort keys = 0;
        // Every pad counts: Windows can list one controller more than once (XInput and HID), and the first isn't always it
        foreach (int pad in Input.GetConnectedJoypads()) keys |= PadKeys(pad);
        // Steering as in the race, by how far the stick is tilted. One pad's, since two strengths don't add up
        keys |= BoatRace.Steer(RaceControls.Steer(Tilt()));
        return (ushort)(keys | KeyboardKeys());
    }

    // The arrows and the D-pad are the stick all the way over, or else it's the stick tilted farthest
    private static float Tilt()
    {
        if (Input.IsKeyPressed(Key.Left) || AnyPad(JoyButton.DpadLeft)) return -1;
        if (Input.IsKeyPressed(Key.Right) || AnyPad(JoyButton.DpadRight)) return 1;
        return Input.GetConnectedJoypads().Select(pad => Input.GetJoyAxis(pad, JoyAxis.LeftX)).DefaultIfEmpty().MaxBy(MathF.Abs);
    }

    private static ushort KeyboardKeys()
    {
        ushort keys = 0;
        if (Input.IsKeyPressed(Key.X) || Input.IsKeyPressed(Key.Up)) keys |= BoatRace.KeyA;
        if (Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Space)) keys |= BoatRace.KeyBoost;
        if (Input.IsKeyPressed(Key.C)) keys |= BoatRace.KeyB;
        if (Input.IsKeyPressed(Key.Z)) keys |= Royale.KeyRam;
        if (Input.IsKeyPressed(Key.A)) keys |= Royale.KeyDive;
        if (Input.IsKeyPressed(Key.S)) keys |= Royale.KeyThrow;
        if (Input.IsKeyPressed(Key.D)) keys |= Royale.KeyElectrode;
        return keys;
    }

    private static bool AnyPad(JoyButton button) => Input.GetConnectedJoypads().Any(pad => Input.IsJoyButtonPressed(pad, button));

    private static ushort PadKeys(int pad)
    {
        ushort keys = 0;
        if (Input.IsJoyButtonPressed(pad, JoyButton.A)) keys |= BoatRace.KeyA;
        if (Input.GetJoyAxis(pad, JoyAxis.TriggerRight) > 0.3f) keys |= BoatRace.KeyBoost;
        if (Input.IsJoyButtonPressed(pad, JoyButton.X)) keys |= BoatRace.KeyB;
        if (Input.IsJoyButtonPressed(pad, JoyButton.B)) keys |= Royale.KeyRam;
        if (Input.IsJoyButtonPressed(pad, JoyButton.LeftShoulder)) keys |= Royale.KeyDive;
        if (Input.IsJoyButtonPressed(pad, JoyButton.RightShoulder)) keys |= Royale.KeyThrow;
        if (Input.IsJoyButtonPressed(pad, JoyButton.Y)) keys |= Royale.KeyElectrode;
        return keys;
    }

    // Enter or Start starts a new round; out of the round, the bottom face button (B on a Nintendo-layout pad) leaves, which
    // in this test also starts a new round. Back (Select) or V changes the camera.
    /// <summary>Reads the test's own buttons; true when the round starts again, so nothing more is placed this frame.</summary>
    private bool Controls()
    {
        if (_round is null) return false;
        bool camera = Input.IsKeyPressed(Key.V) || AnyPad(JoyButton.Back);
        if (camera && !_cameraHeld) _chase = 1 - _chase;
        _cameraHeld = camera;
        // Leave is the bottom face button, which is also the engine: a rider knocked out with it held doesn't leave. It
        // counts only when pressed again after being let go, a second or more after going out.
        bool isOut = _round.Riders[0].IsOut;
        _outFrames = isOut ? _outFrames + 1 : 0;
        bool leave = isOut && AnyPad(JoyButton.A);
        bool restart = Input.IsKeyPressed(Key.Enter) || AnyPad(JoyButton.Start) || (leave && _leaveReady);
        _leaveReady = isOut && (_leaveReady || (!leave && _outFrames >= 60));
        bool restarting = restart && !_restartHeld && _shots == "";
        _restartHeld = restart;
        if (restarting) GetTree().ReloadCurrentScene();
        return restarting;
    }

    private void Place()
    {
        if (_round is null || _cam is null || _hud is null || _edge is null || _outside is null) return;
        PlaceRamps(_round);
        // The camera first: riders show the side it sees them from
        PlaceEdgeAndCamera(_round, _edge, _cam);
        PlaceRiders(_round);
        PlacePickups(_round);
        PlaceThrown(_round);
        ShowHud(_round, _hud, _outside);
    }

    // A ramp goes under once the rider who took it is off its end, and comes up again just before it can be taken
    private void PlaceRamps(Royale round)
    {
        for (int i = 0; i < _ramps.Count; i++)
        {
            var (model, down) = _ramps[i];
            int sunk = round.SunkFrames(i);
            float to = sunk > 20 && sunk < round.Settings.RampSinkFrames - 14 ? 1 : 0;
            float now = Mathf.MoveToward(down, to, 1 / 20f);
            _ramps[i] = (model, now);
            model.Position = model.Position with { Y = -RoyaleModels.RampDepth * now * now };
            model.Visible = now < 1;
        }
    }

    private void PlaceRiders(Royale round)
    {
        foreach (var (i, r) in round.Riders.Index())
        {
            // Diving shows the game's diver picture under the water; a hit flashes red for a moment; boosts show as the
            // race's do
            var (fx, fy) = Royale.Forward(r.Boat);
            Color? hit = r.HitFrames < 12 && r.HitFrames % 6 < 3 ? new Color(1f, 0.45f, 0.45f) : null;
            var b = r.Boat;
            _riders[i].Place(World(b.Ship) + Vector3.Up * Height(r), new Vector3(fx, 0, fy), _frame + i * 5,
                new RiderState(!r.IsOut, r.IsDiving, b.SpinFrames, b.SafeFrames, b.Hits, false,
                    b.Fired && r.Jump is null, b.Turbo, b.BoostFrames, hit, IsStill: r.Jump is not null,
                    Lean: r.Jump is null ? b.AngleOffset : 0, Threw: r.ThrewNow, Bumped: r.BumpedNow, Drifting: r.IsDrifting,
                    DriftCharge: r.IsDrifting && !r.IsDiving ? b.DriftCharge : 0));
            while (_shadows.Count <= i)
            {
                var shadow = RoyaleModels.Shadow();
                AddChild(shadow);
                _shadows.Add(shadow);
            }
            _shadows[i].Visible = r.Jump is not null && !r.IsOut;
            _shadows[i].Position = World(b.Ship) + Vector3.Up * 0.8f;
            // A ram throws up spray for as long as it lasts
            while (_sprays.Count <= i)
            {
                var spray = RoyaleModels.RamSpray();
                AddChild(spray);
                _sprays.Add(spray);
            }
            _sprays[i].Position = World(b.Ship) + Vector3.Up * 2;
            _sprays[i].Emitting = r.IsRamming && !r.IsOut;
        }
    }

    // How high a rider is off a ramp, in course units
    private static float Height(RoyaleRider r) => (r.Jump?.Height ?? 0) * UnitScale;

    private void PlacePickups(Royale round)
    {
        foreach (var (i, (node, pickup)) in _pickups.Zip(round.Pickups).Index())
        {
            node.Visible = !pickup.Taken;
            node.Position = World(pickup.X, pickup.Y) + Vector3.Up * RiderLook.Bob(_frame + i * 7);
        }
    }

    private void PlaceThrown(Royale round)
    {
        // Thrown balls
        _thrown?.Place(round.Balls.Select(b => World(b.X, b.Y) + Vector3.Up * 10), _frame % 20);
        // Thrown Electrode, flying or floating where it landed
        while (_thrownElectrodes.Count < round.Electrodes.Count)
        {
            var node = RoyaleModels.ElectrodeTrap(_electrode);
            AddChild(node);
            _thrownElectrodes.Add(node);
        }
        foreach (var node in _thrownElectrodes) node.Visible = false;
        foreach (var (i, (node, e)) in _thrownElectrodes.Zip(round.Electrodes).Index())
        {
            node.Visible = true;
            // In flight it arcs up and down again
            float arc = e.Flying ? MathF.Sin(MathF.PI * e.Frames / round.Settings.ElectrodeFlightFrames) * 24 : RiderLook.Bob(_frame + i * 3);
            node.Position = World(e.X, e.Y) + Vector3.Up * arc;
            node.GetChild<Node3D>(1).Visible = !e.Flying;
            node.GetChild<Node3D>(2).Visible = !e.Flying;
        }
    }

    private void PlaceEdgeAndCamera(Royale round, MeshInstance3D edge, Camera3D cam)
    {
        // The circle's edge
        var c = World(round.Circle.X, round.Circle.Y);
        float radius = Math.Max(1, round.Circle.Radius * UnitScale);
        edge.Position = c + Vector3.Up * 30;
        edge.Scale = new Vector3(radius, 60, radius);

        // The camera follows the player, or once they're out the nearest rider still in
        var me = round.Riders[0];
        var follow = me.IsOut ? round.Riders.Where(o => !o.IsOut).OrderBy(o => Distance(o, me)).FirstOrDefault() ?? me : me;
        var (hx, hy) = Royale.Forward(follow.Boat);
        var heading = new Vector3(hx, 0, hy);
        // It rises with a jump, though not all the way, so the jump shows
        _lift = Mathf.Lerp(_lift, Height(follow) * 0.7f, 0.25f);
        var ship = World(follow.Boat.Ship) + Vector3.Up * _lift;
        var (back, down, ahead, fov) = Chase[_chase];
        // The view widens a little while the rider followed rams, as for the race's boost
        _ramKick = Mathf.Lerp(_ramKick, follow.IsRamming ? 9f : 0f, 0.2f);
        cam.Fov = fov + _ramKick;
        cam.Position = ship - heading * back + Vector3.Up * back * Mathf.Tan(Mathf.DegToRad(down));
        cam.LookAt(ship + heading * ahead, Vector3.Up);
        if (_restarted)
        {
            _restarted = false;
            cam.ResetPhysicsInterpolation();
            foreach (var r in _riders) r.Reset();
        }

    }

    private void ShowHud(Royale round, RoyaleHud hud, ColorRect outside)
    {
        var me = round.Riders[0];
        outside.Visible = !me.IsOut && round.IsOutside(me);
        var others = round.Riders.Where(o => o != me && !o.IsOut).Select(o => Flat(World(o.Boat.Ship)));
        hud.Show(new RoyaleHudState(me.Health / round.Settings.Health, round.FramesToTurn, round.RidersLeft, round.Riders.Count,
            me.Dives, me.Balls, me.Electrodes, me.Boat.Boosts, me.Place, Flat(World(me.Boat.Ship)), others,
            (Flat(World(round.Circle.X, round.Circle.Y)), round.Circle.Radius * UnitScale),
            (Flat(World(round.NextCircle.X, round.NextCircle.Y)), round.NextCircle.Radius * UnitScale), Countdown(round)));
    }

    // 3, 2 and 1 for a second each, then GO! for the round's first second
    private static string Countdown(Royale round) =>
        round.Countdown > 0 ? ((round.Countdown + 59) / 60).ToString(System.Globalization.CultureInfo.InvariantCulture)
        : round.Frame < 60 ? "GO!" : "";

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    private static float Distance(RoyaleRider a, RoyaleRider b)
    {
        var (ax, ay) = a.At;
        var (bx, by) = b.At;
        return (ax - bx) * (ax - bx) + (ay - by) * (ay - by);
    }

    // ROYALE_SHOTS: one picture the first time the player's rider reaches each state, a frame after the HUD has caught up
    private void Shots()
    {
        if (_shots == "" || _round is null) return;
        var me = _round.Riders[0];
        if (_round.Countdown == 100) Shot("0-countdown");
        if (_round.Frame == 20) Shot("0-go");
        if (_round.Frame == 120) Shot("1-start");
        if (_round.Events.Contains("rider 0 takes a ramp")) Shot("11-ramp");
        if (me.Jump is { Height: > 20 }) Shot("12-in-the-air");
        if (_round.Events.Contains("rider 0 lands")) Shot("13-landed");
        if (_ramps.Index().Any(r => r.Item.Down is > 0.3f and < 0.6f && Near(me, _round.Ramps[r.Index]))) Shot("14-ramp-sinking");
        if (me.RammingFrames == _round.Settings.RamFrames - 8) Shot("10-ram");
        if (me.IsDiving && me.DivingFrames < _round.Settings.DiveFrames - 10) Shot("3-diving");
        if (!me.IsOut && _round.IsOutside(me) && me.Health < _round.Settings.Health * 0.6f) Shot("2-outside");
        if (_round.Balls.Any(b => b.Frames == 20 && (b.Thrower == 0 || b.Target == 0))) Shot("4-ball");
        if (_round.Electrodes.Any(e => e.Thrower == 0 && e.Frames == 15)) Shot("8-electrode");
        if (_round.Events.Any(e => e.StartsWith("rider 0 picks up a boost", StringComparison.Ordinal))) Shot("9-boost");
        if (me.HitFrames == 2 || _round.Riders.Any(r => r.HitFrames == 2 && r.LastHitBy == 0)) Shot("5-hit");
        if (me.IsOut && (_round.Frame - _outFrame == 90 || _round.IsOver)) Shot("6-out");
        if (me.IsOut && _outFrame == 0) _outFrame = _round.Frame;
        if (_round.IsOver && ++_overFrames == 120)
        {
            Shot("7-over");
            GD.Print($"round over at frame {_round.Frame}");
            GetTree().Quit();
        }
    }

    // A ramp in the picture: ahead of the rider and close by
    private static bool Near(RoyaleRider me, Ramp ramp)
    {
        var (x, y) = me.At;
        var (fx, fy) = Royale.Forward(me.Boat);
        float dx = ramp.X - x, dy = ramp.Y - y;
        return dx * fx + dy * fy is > 30 and < 110 && MathF.Abs(dx * fy - dy * fx) < 30;
    }

    private int _outFrame, _overFrames;

    private void Shot(string name)
    {
        if (!_taken.Add(name)) return;
        GetViewport().GetTexture().GetImage().SavePng(_shots.PathJoin($"royale-{name}.png"));
        GD.Print($"shot {name} at frame {_round?.Frame}");
    }

    public bool Done => false;
    public int Frame => _frame;
}
