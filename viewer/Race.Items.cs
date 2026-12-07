// Race test (development): the race's items (src/HoennHydroGp/RaceItems.cs) and stand-in racers. Poké Balls and dives float
// in the middle of random rings; R throws (S on the keyboard), L dives (A on the keyboard).
//
// COURSE_PICTURES: the folder viewer/royale_pictures.py wrote (the thrown ball, the surfing player from each side, the
// diver). Without it the race has no items and no stand-ins. COURSE_RIVALS: stand-in racers (3). COURSE_ITEMS_TEST
// (development, with the test pilot): pickups, rivals, throw, hit or dive puts that on show around frame 280, saves stills
// of it to the shots folder and closes the window.
using EmeraldExpansion.Mods.WaterRace;
using Godot;

public partial class Race
{
    // Stand-ins' colours, in turn
    private static readonly Color[] Tints = [new(1f, 0.47f, 0.75f), new(0.47f, 0.9f, 0.47f), new(0.7f, 0.5f, 1f)];

    private RaceItems? _items;
    private ItemRider? _me;
    private readonly List<(BoatRace Boat, RacePilot Pilot, RiderLook Look)> _rivals = [];
    private readonly List<(Node3D Node, CpuParticles3D Splash)> _pickupLooks = [];
    private ThrownBallLooks? _thrown;
    private string _itemsTest = "";
    private readonly List<(float X, float Y)> _ringPixels = [];

    // Sets up the items and stand-ins once the rings are in (Begin)
    private void SetUpItems(Image? racer)
    {
        string pictures = OS.GetEnvironment("COURSE_PICTURES");
        if (pictures == "" || racer is null || _race is null || _ringCentres.Count == 0) return;
        foreach (var c in _ringCentres) _ringPixels.Add(((c.X - CourseX * 16) / UnitScale, (c.Y - CourseY * 16) / UnitScale));
        _itemsTest = OS.GetEnvironment("COURSE_ITEMS_TEST");
        int seed = _itemsTest != "" ? 1 : (int)Time.GetTicksMsec();
        _items = new RaceItems((x, y) => !IsWater(x >> 3, y >> 3), _ringPixels, new RaceItemSettings(), seed);
        _me = _items.Add(_race);
        int rivals = int.TryParse(OS.GetEnvironment("COURSE_RIVALS"), out int n) ? Math.Max(0, n) : 3;
        for (int i = 0; i < rivals; i++)
        {
            var boat = new BoatRace((x, y) => !IsWater(x >> 3, y >> 3));
            _items.Add(boat);
            var look = new RiderLook(this, RiderPictures.Load(racer, pictures, Tints[i % Tints.Length]));
            _rivals.Add((boat, new RacePilot(_ringPixels, seed + i + 1), look));
        }
        var ball = ImageTexture.CreateFromImage(Image.LoadFromFile(pictures.PathJoin("ball.png")));
        _thrown = new ThrownBallLooks(this, ball);
        _hud?.ShowItems(ball);
        RestartItems();
        foreach (var p in _items.Pickups)
        {
            var node = p.Kind == PickupKind.Ball ? RoyaleModels.BallPickup(ball) : RoyaleModels.DiveBubble();
            if (p.Kind == PickupKind.Ball) node.AddChild(Glow());
            AddChild(node);
            var splash = RiderLook.Spray();
            splash.Amount = 30;
            splash.InitialVelocityMin = 12;
            splash.InitialVelocityMax = 26;
            AddChild(splash);
            _pickupLooks.Add((node, splash));
        }
        GD.Print($"items on: {_items.Pickups.Count} pickups in the rings, {rivals} stand-in racers");
    }

    // A soft white glow behind a ball on the water, so it stands out
    private static MeshInstance3D Glow()
    {
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0.3f));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        var texture = new GradientTexture2D
        {
            Gradient = fade, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
            Width = 64, Height = 64,
        };
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            AlbedoTexture = texture, NoDepthTest = false,
        };
        return new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(18, 18), Material = mat }, Position = Vector3.Up * 7,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    // The stand-ins line up behind the start, across the channel, and everything held, thrown or floating starts again
    private void RestartItems()
    {
        if (_items is null) return;
        int[] across = [-14, 14, 0, -28, 28];
        foreach (var (i, (boat, pilot, look)) in _rivals.Index())
        {
            int x = StartX * 8 + 4 + across[i % across.Length], y = StartY * 8 + 4 - 18 * (1 + i / across.Length);
            if (!IsWater(x >> 3, y >> 3)) (x, y) = (StartX * 8 + 4, StartY * 8 + 4 - 18 * (i + 1));
            boat.Reset(x, y, StartDegrees);
            pilot.Restart();
            look.Reset();
        }
        _items.Start();
    }

    // The player's item keys: R or S throws, L or A dives
    private static ushort ItemKeys()
    {
        ushort keys = 0;
        if (Input.IsKeyPressed(Key.S) || Input.IsJoyButtonPressed(0, JoyButton.RightShoulder)) keys |= RaceItems.KeyThrow;
        if (Input.IsKeyPressed(Key.A) || Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder)) keys |= RaceItems.KeyDive;
        return keys;
    }

    // A frame of the stand-ins and the items, after the player's boat has moved
    private void StepItems(ushort keys)
    {
        if (_items is null || _me is null) return;
        keys |= ItemTest();
        var all = new ushort[_items.Riders.Count];
        all[0] = keys;
        foreach (var (i, (boat, pilot, _)) in _rivals.Index())
        {
            var r = _items.Riders[i + 1];
            all[i + 1] = pilot.Keys(_items, r, _frame);
            boat.FramesLeft = Math.Max(boat.FramesLeft, 2);
            boat.Step(all[i + 1]);
        }
        _items.Step(all);
        if (_itemsTest == "hit" && _frame is 280 or 330 or 380) _items.Hit(_me);
        foreach (var e in _items.Events) GD.Print($"frame {_frame}: {e}");
    }

    // COURSE_ITEMS_TEST: what the test pilot is given and does, frame by frame
    private ushort ItemTest()
    {
        if (_items is null || _me is null || _itemsTest == "") return 0;
        switch (_itemsTest)
        {
            case "pickups" when _frame == 250:
                foreach (var p in _items.Pickups)
                    _items.FloatIn(p, Math.Min(_nextRing + (p.Kind == PickupKind.Ball ? 0 : 1), _ringPixels.Count - 1));
                break;
            case "rivals" or "throw" when _frame == 270:
                RivalsAhead();
                break;
            case "throw" when _frame == 280:
                _me.Balls = 3;
                break;
            case "throw" when _frame == 284:
                return RaceItems.KeyThrow;
            case "dive" when _frame == 280:
                _me.Dives = 1;
                break;
            case "dive" when _frame == 282:
                return RaceItems.KeyDive;
        }
        return 0;
    }

    // For stills of the stand-ins: they jump to just ahead of the player, spread across the way
    private void RivalsAhead()
    {
        if (_race is null) return;
        var (fx, fy) = Items.Forward(_race);
        foreach (var (i, (boat, _, look)) in _rivals.Index())
        {
            float ahead = 40 + 22 * i, across = (i % 2 == 0 ? -1 : 1) * 12;
            int x = (int)(_race.Ship.X / 256f + fx * ahead - fy * across), y = (int)(_race.Ship.Z / 256f + fy * ahead + fx * across);
            boat.Reset(x, y, _race.CameraDegrees);
            boat.Velocity = _race.Velocity;
            look.Reset();
        }
    }

    // Stills for COURSE_ITEMS_TEST
    private void ItemShots()
    {
        if (_items is null || _itemsTest == "" || Shots == "") return;
        int[] frames = _itemsTest switch
        {
            "pickups" => [270],
            "rivals" => [290],
            "throw" => [292, 300],
            "hit" => [284, 334, 384, 397, 412, 427, 460],
            "dive" => [300],
            _ => [],
        };
        if (frames.Contains(_frame))
            GetViewport().GetTexture().GetImage().SavePng(Shots.PathJoin($"items-{_itemsTest}-frame{_frame}.png"));
        if (_frame > frames.DefaultIfEmpty(0).Max() + 5 && frames.Length > 0) GetTree().Quit();
    }

    // The stand-ins, the pickups and the thrown balls, for a frame
    private void PlaceItems()
    {
        if (_items is null) return;
        foreach (var (i, (boat, _, look)) in _rivals.Index())
        {
            var r = _items.Riders[i + 1];
            look.Place(World(boat.Ship), Forward(boat), _frame + (i + 1) * 5, State(r));
        }
        foreach (var (i, (node, splash)) in _pickupLooks.Index())
        {
            var p = _items.Pickups[i];
            node.Visible = !p.Taken;
            // Coming up out of a splash, and sinking into one before it moves to another ring
            int left = p.Life - p.Age;
            float size = Mathf.Clamp(Math.Min(p.Age, left) / 20f, 0.05f, 1f);
            node.Scale = Vector3.One * size;
            node.Position = World(p.X, p.Y) + Vector3.Up * RiderLook.Bob(_frame + i * 7) * size;
            splash.Position = World(p.X, p.Y) + Vector3.Up;
            if (!p.Taken && (p.Age == 1 || left == 20)) splash.Restart();
        }
        _thrown?.Place(_items.Balls.Select(b => (World(b.X, b.Y) + Vector3.Up * 10, b.Frames)));
    }

    // A racer's state for their picture
    private RiderState State(ItemRider r)
    {
        var b = r.Boat;
        return new RiderState(true, r.IsDiving, b.SpinFrames, b.SafeFrames, b.Hits, _items?.HitNow.Contains(r.Id) == true, b.Fired, b.Turbo,
            b.BoostFrames);
    }

    private RiderState PlayerState()
    {
        if (_me is not null) return State(_me);
        var b = _race!;
        return new RiderState(true, false, 0, 0, 0, false, b.Fired, b.Turbo, b.BoostFrames);
    }

    // The place: racers ahead have passed more rings, or as many and are nearer their next
    private (int Place, int Racers) Standing()
    {
        if (_items is null || _race is null) return (1, 1);
        float Progress(int rings, Vec ship)
        {
            if (rings >= _ringPixels.Count) return rings * 10000f;
            var (rx, ry) = _ringPixels[rings];
            float dx = rx - ship.X / 256f, dy = ry - ship.Z / 256f;
            return rings * 10000f - MathF.Sqrt(dx * dx + dy * dy);
        }
        float mine = Progress(_nextRing, _race.Ship);
        int place = 1 + _rivals.Count(r => Progress(r.Pilot.NextRing, r.Boat.Ship) > mine);
        return (place, _rivals.Count + 1);
    }

    private static Vector3 Forward(BoatRace boat)
    {
        var (x, y) = Items.Forward(boat);
        return new Vector3(x, 0, y);
    }

    private Vector3 World(float x, float y) => new(CourseX * 16 + x * UnitScale, 0, CourseY * 16 + y * UnitScale);
}
