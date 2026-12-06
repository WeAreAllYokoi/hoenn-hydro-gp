// Battle royale test (development): a round of the battle royale (src/HoennHydroGp/Royale.cs) on the 3D course, the player
// and stand-in riders on the race's own handling (BoatRace). Started by viewer.gd with COURSE_RACE=royale (the player drives)
// or royale-pilot (a stand-in drives the player's rider too).
//
// ROYALE_PICTURES: the folder royale_pictures.py wrote (Electrode, the Poké Ball, the HUD's letters). ROYALE_RIDERS: riders in
// the round (16). ROYALE_SEED: the round's random seed. ROYALE_PACE: runs the circle that many times faster, for quick tests.
// ROYALE_STOCK: every rider starts holding the most dives, Poké Balls and Electrode they can carry, and 2 boosts, for quick tests.
// ROYALE_SHOTS: a folder to save a picture of each state the player's rider reaches (the start, outside the circle, diving,
// a Poké Ball on its way, a hit, out, Electrode thrown, a boost picked up, the round over), then the window closes when the
// round ends.
using EmeraldExpansion.Mods.WaterRace;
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
    private byte[] _water = [];
    private int _gx, _gy, _gw, _gh, _frame;
    private Camera3D? _cam;
    private readonly List<Sprite3D> _riders = [];
    private readonly List<CpuParticles3D> _wakes = [];
    private readonly List<Node3D> _pickups = [];
    private readonly List<Sprite3D> _thrown = [];
    private MeshInstance3D? _edge;
    private ColorRect? _outside;
    private RoyaleHud? _hud;
    private Texture2D _ballTexture = new ImageTexture();
    private Image _electrode = new();
    private readonly List<Node3D> _thrownElectrodes = [];
    private string _shots = "";
    private readonly HashSet<string> _taken = [];
    private int _chase;
    private bool _restartHeld, _cameraHeld, _restarted, _leaveReady;
    private int _outFrames;

    /// <summary>Starts a round on the course in <paramref name="folder"/>; <paramref name="pilot"/>: a stand-in drives the player.</summary>
    public void Begin(string folder, Camera3D cam, bool pilot)
    {
        _cam = cam;
        using (var f = Godot.FileAccess.Open(folder.PathJoin("water.bin"), Godot.FileAccess.ModeFlags.Read))
        {
            (_gx, _gy, _gw, _gh) = ((int)f.Get32(), (int)f.Get32(), (int)f.Get32(), (int)f.Get32());
            _water = f.GetBuffer(_gw * _gh);
        }
        string pictures = OS.GetEnvironment("ROYALE_PICTURES");
        _shots = OS.GetEnvironment("ROYALE_SHOTS");
        int riders = int.TryParse(OS.GetEnvironment("ROYALE_RIDERS"), out int n) ? Math.Max(2, n) : 16;
        int seed = int.TryParse(OS.GetEnvironment("ROYALE_SEED"), out int s) ? s : (int)Time.GetTicksMsec();
        int pace = int.TryParse(OS.GetEnvironment("ROYALE_PACE"), out int p) ? Math.Max(1, p) : 1;
        var settings = new RoyaleSettings();
        settings = settings with
        {
            Stages = settings.Stages.Select(t => t with { WaitFrames = t.WaitFrames / pace, MoveFrames = Math.Max(1, t.MoveFrames / pace) }).ToList(),
        };
        if (OS.GetEnvironment("ROYALE_STOCK") != "") settings = settings with
        {
            StartDives = settings.DivesHeld, StartBalls = settings.BallsHeld, StartElectrodes = settings.ElectrodesHeld,
            StartBoosts = 2,
        };
        _round = new Royale((x, y) => !IsWater(x >> 3, y >> 3), settings, seed);
        _round.Start(riders, ArenaArea);
        GD.Print($"battle royale: {riders} riders, seed {seed}, circle at block ({(int)_round.Circle.X >> 3}, {(int)_round.Circle.Y >> 3})");
        for (int i = 0; i < riders; i++) _pilots.Add(i == 0 && !pilot ? null : new RoyalePilot(seed + i + 1));

        var racer = Image.LoadFromFile(folder.PathJoin("racer.png"));
        for (int i = 0; i < riders; i++)
        {
            var sprite = RoyaleModels.Picture((Image)racer.Duplicate(), true);
            AddChild(sprite);
            _riders.Add(sprite);
            var wake = RoyaleModels.Wake();
            AddChild(wake);
            _wakes.Add(wake);
        }
        var ball = Image.LoadFromFile(pictures.PathJoin("ball.png"));
        _ballTexture = ImageTexture.CreateFromImage(ball);
        _electrode = Image.LoadFromFile(pictures.PathJoin("electrode.png"));
        foreach (var pickup in _round.Pickups)
        {
            var node = pickup.Kind switch
            {
                PickupKind.Dive => RoyaleModels.DiveBubble(),
                PickupKind.Ball => RoyaleModels.BallPickup(_ballTexture),
                PickupKind.Electrode => RoyaleModels.ElectrodePickup(_electrode),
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
        // The map shows the first circle and a little round it, in the map's 4:3 shape
        var c = World(_round.Circle.X, _round.Circle.Y);
        float r = _round.Circle.Radius * UnitScale * 1.15f;
        _hud.Load(pictures, new Rect2(c.X - r * 4 / 3, c.Z - r, r * 8 / 3, r * 2));
        _restarted = true;
        Place();
    }

    private bool IsWater(int x, int y)
    {
        int gx = x + CourseX - _gx, gy = y + CourseY - _gy;
        return gx >= 0 && gy >= 0 && gx < _gw && gy < _gh && _water[gy * _gw + gx] == 1;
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
    // Nintendo-layout pad), Z, Up or the right trigger is the engine; the right face button (A on a Nintendo-layout pad)
    // or X brakes; the top face button (X on a Nintendo-layout pad) or C rams; L or A dives; R or S throws a Poké Ball; the
    // left face button (Y on a Nintendo-layout pad) or D throws Electrode.
    private static ushort PlayerKeys()
    {
        ushort keys = 0;
        float stick = Input.GetJoyAxis(0, JoyAxis.LeftX);
        if (Input.IsKeyPressed(Key.Left) || Input.IsJoyButtonPressed(0, JoyButton.DpadLeft) || stick < -0.4f) keys |= BoatRace.KeyLeft;
        if (Input.IsKeyPressed(Key.Right) || Input.IsJoyButtonPressed(0, JoyButton.DpadRight) || stick > 0.4f) keys |= BoatRace.KeyRight;
        if (Input.IsKeyPressed(Key.Z) || Input.IsKeyPressed(Key.Up) || Input.IsJoyButtonPressed(0, JoyButton.A)
            || Input.GetJoyAxis(0, JoyAxis.TriggerRight) > 0.3f)
            keys |= BoatRace.KeyA;
        if (Input.IsKeyPressed(Key.X) || Input.IsJoyButtonPressed(0, JoyButton.B)) keys |= BoatRace.KeyB;
        if (Input.IsKeyPressed(Key.C) || Input.IsJoyButtonPressed(0, JoyButton.Y)) keys |= Royale.KeyRam;
        if (Input.IsKeyPressed(Key.A) || Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder)) keys |= Royale.KeyDive;
        if (Input.IsKeyPressed(Key.S) || Input.IsJoyButtonPressed(0, JoyButton.RightShoulder)) keys |= Royale.KeyThrow;
        if (Input.IsKeyPressed(Key.D) || Input.IsJoyButtonPressed(0, JoyButton.X)) keys |= Royale.KeyElectrode;
        return keys;
    }

    // Enter or Start starts a new round; out of the round, the bottom face button (B on a Nintendo-layout pad) leaves, which
    // in this test also starts a new round. Back (Select) or V changes the camera.
    /// <summary>Reads the test's own buttons; true when the round starts again, so nothing more is placed this frame.</summary>
    private bool Controls()
    {
        if (_round is null) return false;
        bool camera = Input.IsKeyPressed(Key.V) || Input.IsJoyButtonPressed(0, JoyButton.Back);
        if (camera && !_cameraHeld) _chase = 1 - _chase;
        _cameraHeld = camera;
        // Leave is the bottom face button, which is also the engine: a rider knocked out with it held doesn't leave. It
        // counts only when pressed again after being let go, a second or more after going out.
        bool isOut = _round.Riders[0].IsOut;
        _outFrames = isOut ? _outFrames + 1 : 0;
        bool leave = isOut && Input.IsJoyButtonPressed(0, JoyButton.A);
        bool restart = Input.IsKeyPressed(Key.Enter) || Input.IsJoyButtonPressed(0, JoyButton.Start) || (leave && _leaveReady);
        _leaveReady = isOut && (_leaveReady || (!leave && _outFrames >= 60));
        bool restarting = restart && !_restartHeld && _shots == "";
        _restartHeld = restart;
        if (restarting) GetTree().ReloadCurrentScene();
        return restarting;
    }

    private void Place()
    {
        if (_round is null || _cam is null || _hud is null || _edge is null || _outside is null) return;
        PlaceRiders(_round);
        PlacePickups(_round);
        PlaceThrown(_round);
        PlaceEdgeAndCamera(_round, _edge, _cam);
        ShowHud(_round, _hud, _outside);
    }

    private void PlaceRiders(Royale round)
    {
        foreach (var (i, r) in round.Riders.Index())
        {
            var sprite = _riders[i];
            var at = World(r.Boat.Ship);
            sprite.Visible = !r.IsOut;
            // Under the water while diving: sunk and faded; a hit flashes red for a moment
            float sink = r.IsDiving ? 6 : 0;
            sprite.Position = at + Vector3.Up * (0.5f + RoyaleModels.Bob(_frame + i * 5) * RoyaleModels.RacerScale - sink);
            // A diver is drawn see-through, so it can't use the alpha cut that keeps the other riders' edges sharp
            sprite.AlphaCut = r.IsDiving ? SpriteBase3D.AlphaCutMode.Disabled : SpriteBase3D.AlphaCutMode.Discard;
            sprite.Modulate = r.IsDiving ? new Color(0.6f, 0.75f, 1f, 0.45f)
                : r.HitFrames < 12 && r.HitFrames % 6 < 3 ? new Color(1f, 0.45f, 0.45f) : Colors.White;
            var (fx, fy) = Royale.Forward(r.Boat);
            var forward = new Vector3(fx, 0, fy);
            _wakes[i].Emitting = !r.IsOut;
            _wakes[i].Position = at - forward * 2 + Vector3.Up * 0.6f;
            _wakes[i].LookAt(_wakes[i].Position - forward, Vector3.Up);
        }
    }

    private void PlacePickups(Royale round)
    {
        foreach (var (i, (node, pickup)) in _pickups.Zip(round.Pickups).Index())
        {
            node.Visible = !pickup.Taken;
            node.Position = World(pickup.X, pickup.Y) + Vector3.Up * RoyaleModels.Bob(_frame + i * 7);
        }
    }

    private void PlaceThrown(Royale round)
    {
        // Thrown balls, spinning through the ball's three frames
        while (_thrown.Count < round.Balls.Count)
        {
            var s = new Sprite3D
            {
                Texture = _ballTexture, Hframes = 1, Vframes = 3, PixelSize = 1f, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Shaded = false, AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
            };
            AddChild(s);
            _thrown.Add(s);
        }
        foreach (var sprite in _thrown) sprite.Visible = false;
        foreach (var (sprite, b) in _thrown.Zip(round.Balls))
        {
            sprite.Visible = true;
            sprite.Position = World(b.X, b.Y) + Vector3.Up * 10;
            sprite.Frame = b.Frames / 4 % 3;
        }
        // Thrown Electrode, flying or floating where it landed
        while (_thrownElectrodes.Count < round.Electrodes.Count)
        {
            var node = RoyaleModels.ElectrodePickup(_electrode);
            AddChild(node);
            _thrownElectrodes.Add(node);
        }
        foreach (var node in _thrownElectrodes) node.Visible = false;
        foreach (var (i, (node, e)) in _thrownElectrodes.Zip(round.Electrodes).Index())
        {
            node.Visible = true;
            // In flight it arcs up and down again
            float arc = e.Flying ? MathF.Sin(MathF.PI * e.Frames / round.Settings.ElectrodeFlightFrames) * 24 : RoyaleModels.Bob(_frame + i * 3);
            node.Position = World(e.X, e.Y) + Vector3.Up * arc;
            node.GetChild<Node3D>(1).Visible = !e.Flying;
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
        var ship = World(follow.Boat.Ship);
        var (back, down, ahead, fov) = Chase[_chase];
        cam.Fov = fov;
        cam.Position = ship - heading * back + Vector3.Up * back * Mathf.Tan(Mathf.DegToRad(down));
        cam.LookAt(ship + heading * ahead, Vector3.Up);
        if (_restarted)
        {
            _restarted = false;
            cam.ResetPhysicsInterpolation();
            foreach (var r in _riders) r.ResetPhysicsInterpolation();
        }

    }

    private void ShowHud(Royale round, RoyaleHud hud, ColorRect outside)
    {
        var me = round.Riders[0];
        outside.Visible = !me.IsOut && round.IsOutside(me);
        var others = round.Riders.Where(o => o != me && !o.IsOut).Select(o => Flat(World(o.Boat.Ship)));
        hud.Show(new RoyaleHudState(me.Health / round.Settings.Health, round.FramesToMove, round.RidersLeft, round.Riders.Count,
            me.Dives, me.Balls, me.Electrodes, me.Boat.Boosts, me.Place, Flat(World(me.Boat.Ship)), others,
            (Flat(World(round.Circle.X, round.Circle.Y)), round.Circle.Radius * UnitScale),
            (Flat(World(round.NextCircle.X, round.NextCircle.Y)), round.NextCircle.Radius * UnitScale)));
    }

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
        if (_frame == 180) Shot("1-start");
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
