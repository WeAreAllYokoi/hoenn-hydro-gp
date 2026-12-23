// The race on a player's PC: the 3D course, the racers, and what the race writes over them. Part of the race mod, CC BY-NC-SA 3.0
// (LICENSE.md).

using System.Diagnostics;
using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Views;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>What the race's view is made from.</summary>
/// <param name="Folder">The course the setup built.</param>
/// <param name="Places">course-maps.json: where each of its maps lies.</param>
/// <param name="Rings">rings.json's bytes.</param>
/// <param name="Shader">A shader's source by its name.</param>
internal sealed record RaceViewFiles(string Folder, string Places, byte[] Rings, Func<string, string> Shader);

/// <summary>
/// Draws a race from what the server sends (<see cref="RaceFrame"/>). The player's own boat runs ahead of the server's answers
/// (<see cref="RacePrediction"/>); the other racers, and all that floats and flies, are drawn a tenth of a second behind, where they
/// surely were.
/// </summary>
internal sealed class RaceView(RaceViewFiles files) : IViewScene
{
    // The race's frames a second, and how many of them the other racers are drawn behind
    private const double Rate = 59.7275, Behind = 6;

    // Frames from the server kept to draw between, and how many of the last tell how far its clock is ahead
    private const int Kept = 90, Timed = 30;

    // The first camera: 53.13 degrees high, and the horizon on its top line, as the GBA's Mode 7 picture was. The view widens a little
    // while a boost lasts, and more for the turbo
    private const float Fov = 53.13f, Pitch = 26.57f, BoostFov = 7, TurboFov = 16;

    // A corrected boat glides to its right place: what is left of the way each frame
    private const float Glide = 0.85f;

    // The second and third cameras: how far behind the boat, how many degrees above it, how far ahead they look, and how wide
    private static readonly (float Back, float Down, float Ahead, float Fov)[] Chase = [(140, 30, 40, 60), (260, 45, 80, 55)];

    // Seconds from the finish gate: into the waterfall, under, and the picture dark and bright again under the sea. A racer who ran out
    // of time is told so first, and goes straight to the dark. The results come after that
    private const float IntoWaterfall = 1.3f, Dark = 0.5f, Bright = 0.6f, TimeUp = 1.5f, Dive = 0.6f, BeforeResults = 0.5f;

    // How long GO! stays, in frames
    private const int GoStays = 60;

    private sealed record Loaded(Node3D Course, List<Node> Weather, Node3D Underwater, RaceRings Rings, Node3D RingNodes);

    private sealed record Racer(RiderPictures Pictures, RiderLook Look)
    {
        // When they went through the finish gate
        public double? FinishedAt { get; set; }
    }

    private sealed class Floating(Node3D node, CpuParticles3D splash)
    {
        public Node3D Node { get; } = node;
        public CpuParticles3D Splash { get; } = splash;
        public double Since { get; init; }
        public double? GoneAt { get; set; }
    }

    private readonly record struct Pose(Vector3 Ship, Vector3 Camera, Vector3 Forward);

    private readonly CancellationTokenSource _closed = new();
    // The view places everything for each picture itself, so Godot has nothing to smooth
    private readonly Node3D _root = new() { Name = "Race", PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off }, _above = new() { Name = "Sea" };
    private readonly Camera3D _camera = new() { Near = 4, Far = 30_000, Fov = Fov };
    private readonly List<(long At, RaceFrame Frame)> _frames = [];
    private readonly Queue<double> _offsets = new();
    private readonly List<Racer> _racers = [];
    private readonly Dictionary<(PickupKind, int), Floating> _floating = [];
    private readonly List<Floating> _sinking = [];
    private RaceOpening _opening = new(0, []);
    private RaceCourse? _course;
    private RacePrediction? _prediction;
    private EmeraldPictures? _pictures;
    private RaceHud? _hud;
    private ThrownBallLooks? _thrown;
    private Task<Loaded>? _loading;
    private Loaded? _loaded;
    private FinishScene? _finish;
    private RacerOwn? _own;
    private double _ahead = double.NegativeInfinity, _steps, _tick;
    private Pose _before, _now;
    private Vector3 _glide;
    private ushort _keys;
    private bool _fired, _hit, _isTilted;
    private double? _sceneSince;
    private float _boostFov;
    private int _cameraMode = 1, _scroll;
    private WarmUp? _warmUp;
    private Rect2 _area;

    public bool IsReady
    {
        get
        {
            if (_warmUp is null && _loading is { IsCompleted: true })
            {
                _warmUp = new WarmUp(_loading.GetAwaiter().GetResult().Course, _area);
                // The view's own root joins the window's scene only once it's shown
                ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_warmUp.Node);
            }

            if (_loaded is null && _warmUp is { IsDone: true } warm)
            {
                SetUp(_loading!.GetAwaiter().GetResult(), warm.Finish());
            }

            return _loaded is not null;
        }
    }

    public Node3D CreateRoot(ReadOnlySpan<byte> opening)
    {
        _root.AddChild(_above);
        _root.AddChild(_camera);
        _opening = RaceOpening.Unpack(opening);
        _course = new RaceCourse(new CourseWalls(File.ReadAllBytes(Path.Combine(files.Folder, "water.bin"))), files.Rings);
        _prediction = new RacePrediction(_course.Walls.IsWall, new RaceItemSettings().Rules.DiveDrag);
        _pictures = new EmeraldPictures(Path.Combine(files.Folder, BuiltCourse.PicturesFolder));
        var walls = _course.Walls;
        _area = new Rect2(new Vector2(walls.Left, walls.Top) * CourseLoader.Block, new Vector2(walls.Width, walls.Height) * CourseLoader.Block);
        _hud = new RaceHud(_pictures, _area, Flat(World(_course.Rings[^1].X, _course.Rings[^1].Y)));
        _root.AddChild(_hud.Node);
        _thrown = new ThrownBallLooks(_above, _pictures.Ball);
        foreach (var racer in _opening.Racers)
        {
            var pictures = RiderPictures.Of(racer);
            _racers.Add(new Racer(pictures, new RiderLook(_above, pictures)));
        }

        _loading = Task.Run(Load, _closed.Token);
        return _root;
    }

    // Off the main thread: nothing here is in a scene yet
    private Loaded Load()
    {
        var loader = new CourseLoader(files.Folder, files.Shader);
        var underwater = Task.Run(() => new CourseLoader(Path.Combine(files.Folder, BuiltCourse.UnderwaterFolder), files.Shader, hasScenery: false)
            .LoadMaps(BuiltCourse.Underwater.Select(map => (map.Key, map.Value[0], map.Value[1])), _closed.Token));
        var ringNodes = new Node3D();
        var rings = Task.Run(() => new RaceRings(ringNodes, Path.Combine(files.Folder, "scenery", "watercraft"),
            _course!.Rings.Select(ring => (World(ring.X, ring.Y), ring.Heading))));
        Node3D? course = null;
        try
        {
            course = loader.Load(files.Places, _closed.Token);
            Task.WaitAll(underwater, rings);
            return new Loaded(course, [.. loader.Weather()], underwater.Result, rings.Result, ringNodes);
        }
        catch
        {
            // Godot frees no node by itself
            Task.WhenAll(underwater, rings).ContinueWith(_ => { }).Wait();
            course?.Free();
            ringNodes.Free();
            if (underwater.IsCompletedSuccessfully)
            {
                underwater.Result.Free();
            }

            throw;
        }
    }

    private void SetUp(Loaded loaded, Texture2D map)
    {
        (_loaded, _hud!.Map) = (loaded, map);
        _above.AddChild(loaded.Course);
        _above.AddChild(loaded.RingNodes);
        _above.AddChild(RaceRings.StartLine(new Vector3(RaceCourse.LineX, 0, RaceCourse.LineZ)));
        _above.AddChild(FinishScene.WaterfallFoam());
        loaded.Weather.ForEach(node => _root.AddChild(node));
        _root.AddChild(loaded.Underwater);
        _finish = new FinishScene(loaded.Underwater);
        _camera.Current = true;
    }

    public void Receive(long frame, ReadOnlySpan<byte> state)
    {
        var (race, own) = RaceFrame.Unpack(state);
        // How far the server's clock is ahead of this PC's: the quickest of the last frames tell it best. When it falls behind for good,
        // after a stall or on a slower route, the others are drawn at half speed at the least until they're in time again
        _offsets.Enqueue(frame - Now);
        if (_offsets.Count > Timed)
        {
            _offsets.Dequeue();
        }

        double ahead = _offsets.Max();
        _ahead = ahead > _ahead ? ahead : _ahead - Math.Min((_ahead - ahead) * 0.05, 0.5);
        _frames.Add((frame, race));
        if (_frames.Count > Kept)
        {
            _frames.RemoveAt(0);
        }

        _own = own;
        var me = race.Racers[_opening.Me];
        _hit |= me.Doing.HasFlag(RacerDoing.HitNow);
        bool wasRacing = _prediction!.IsRacing;
        var (x, y) = _prediction.Correct(race, own, me.Doing.HasFlag(RacerDoing.Out));
        if (wasRacing || _prediction.IsRacing)
        {
            // The picture stays where it was, and glides from there
            var moved = new Vector3(x, 0, y) * RaceCourse.UnitsPerPixel;
            _glide -= moved;
            _before = _before with { Ship = _before.Ship + moved };
        }
        else
        {
            _before = PoseNow();
        }

        _now = PoseNow();
    }

    private static double Now => Stopwatch.GetTimestamp() * Rate / Stopwatch.Frequency;

    public void Present(in ViewFrame frame)
    {
        if (_loaded is null || _frames.Count == 0 || _own is not { } own)
        {
            return;
        }

        var newest = _frames[^1].Frame;
        var me = newest.Racers[_opening.Me];
        Drive(frame, own.Leaving != LeaveQuestion.None);
        if (_sceneSince is null && (me.FinishedAt > 0 || newest.Phase == RacePhase.Over))
        {
            _sceneSince = Now;
        }

        float scene = _sceneSince is { } since ? (float)((Now - since) / Rate) : -1;
        bool isFinisher = me.FinishedAt > 0;
        float dark = isFinisher ? IntoWaterfall + Dive : TimeUp;
        bool isUnder = scene >= dark + Dark;
        if (isUnder && !_finish!.Visible)
        {
            GoUnder();
        }

        PlaceMe(me, scene, isFinisher);
        PlaceOthers();
        PlaceItems();
        _loaded.Rings.Show(Math.Min(me.Rings, _course!.Rings.Count - 1));
        if (isUnder)
        {
            _finish!.Show(_racers[_opening.Me].Pictures.Diver, [.. newest.Racers.Index().Where(racer => racer.Item.FinishedAt > 0 && racer.Index != _opening.Me)
                .OrderBy(racer => racer.Item.FinishedAt).Select(racer => _racers[racer.Index].Pictures.Diver)], (int)_tick);
        }

        Write(frame, newest, me, own, scene, dark);
    }

    // The player's own boat, a frame at a time on the race's clock, whatever the display's is
    private void Drive(in ViewFrame frame, bool isAsked)
    {
        if (frame.Controls.Presses(ViewButtons.Top) > 0)
        {
            _cameraMode = _cameraMode % 4 + 1;
        }

        _keys |= RaceControls.Keys(frame.Controls);
        for (_steps = Math.Min(_steps + frame.Delta * Rate, 10); _steps >= 1; _steps--)
        {
            _prediction!.Step(isAsked ? (ushort)0 : _keys, frame.ControlsNumber);
            _keys = RaceControls.Keys(frame.Controls);
            var boat = _prediction.Boat;
            _fired |= _prediction.IsRacing && boat.Fired;
            (_before, _now) = (_now, PoseNow());
            _glide *= Glide;
            _boostFov = Mathf.Lerp(_boostFov, boat.BoostFrames > 0 && _prediction.IsRacing ? boat.Turbo ? TurboFov : BoostFov : 0, 0.12f);
            _tick++;
        }
    }

    private Pose PoseNow()
    {
        var boat = _prediction!.Boat;
        var (x, y) = Items.Forward(boat);
        var ship = World(boat.Ship.X / 256f, boat.Ship.Z / 256f);
        return new Pose(ship, World(boat.Camera.X / 256f, boat.Camera.Z / 256f) + Vector3.Up * (boat.Camera.Y / 256f * RaceCourse.UnitsPerPixel) - ship, new Vector3(x, 0, y));
    }

    private void PlaceMe(RacerNow me, float scene, bool isFinisher)
    {
        float part = (float)_steps;
        var ship = _before.Ship.Lerp(_now.Ship, part) + _glide;
        var forward = _before.Forward.Lerp(_now.Forward, part).Normalized();
        var camera = _before.Camera.Lerp(_now.Camera, part);
        var look = _racers[_opening.Me].Look;
        var boat = _prediction!.Boat;
        bool isDiving = me.Doing.HasFlag(RacerDoing.Diving);
        if (isFinisher && scene >= 0)
        {
            // From the gate into the waterfall, then under
            var way = FinishScene.WaterfallFoot - ship;
            ship += way * Mathf.Clamp(scene / IntoWaterfall, 0, 1);
            forward = (forward + way.Normalized() * Mathf.Clamp(scene / IntoWaterfall * 2, 0, 1)).Normalized();
            camera = (-forward + Vector3.Up * (camera.Y / Math.Max(1, new Vector2(camera.X, camera.Z).Length()))) * new Vector2(camera.X, camera.Z).Length();
            isDiving = scene >= IntoWaterfall;
        }

        if (_finish!.Visible)
        {
            var (from, at) = FinishScene.Camera;
            _camera.Fov = 60;
            _camera.LookAtFromPosition(from, at, Vector3.Up);
            return;
        }

        look.Place(ship, forward, (int)_tick, new RiderState(_cameraMode != 4, isDiving, me.SpinFrames, me.SafeFrames, me.Hits, _hit, _fired, boat.Turbo, boat.BoostFrames,
            IsStill: !_prediction.IsRacing && !isFinisher));
        (_hit, _fired) = (false, false);
        switch (_cameraMode)
        {
            case 2 or 3:
                var (back, down, ahead, fov) = Chase[_cameraMode - 2];
                _camera.Fov = fov;
                _camera.LookAtFromPosition(ship - forward * back + Vector3.Up * back * Mathf.Tan(Mathf.DegToRad(down)), ship + forward * ahead, Vector3.Up);
                break;
            case 4:
                // Eye height a block above the water, looking just under the horizon
                _camera.Fov = 75;
                var eye = ship + Vector3.Up * CourseLoader.Block + forward * 6;
                _camera.LookAtFromPosition(eye, eye + forward - Vector3.Up * Mathf.Tan(Mathf.DegToRad(4)), Vector3.Up);
                break;
            default:
                _camera.Fov = Fov;
                _camera.LookAtFromPosition(ship + camera, ship + camera + forward - Vector3.Up * Mathf.Tan(Mathf.DegToRad(Pitch)), Vector3.Up);
                break;
        }

        _camera.Fov += _boostFov;
    }

    // The two frames from the server round the moment that is drawn, and how far it is from the first to the second
    private (RaceFrame From, RaceFrame To, float Part) Around(double at)
    {
        int next = _frames.FindIndex(kept => kept.At > at);
        if (next <= 0)
        {
            var only = _frames[next < 0 ? ^1 : 0].Frame;
            return (only, only, 0);
        }

        var ((from, first), (to, second)) = (_frames[next - 1], _frames[next]);
        return (first, second, (float)((at - from) / Math.Max(1, to - from)));
    }

    private void PlaceOthers()
    {
        double at = Math.Min(Now + _ahead - Behind, _frames[^1].At);
        var (from, to, part) = Around(at);
        foreach (var (i, racer) in _racers.Index())
        {
            if (i == _opening.Me)
            {
                continue;
            }

            var (first, second) = (from.Racers[i], to.Racers[i]);
            var ship = World(first.X / 256f, first.Y / 256f).Lerp(World(second.X / 256f, second.Y / 256f), part);
            float heading = Mathf.LerpAngle(Mathf.DegToRad(first.Degrees), Mathf.DegToRad(second.Degrees), part);
            var forward = new Vector3(Mathf.Sin(heading), 0, -Mathf.Cos(heading));
            if (first.FinishedAt > 0)
            {
                // On into the waterfall, as they see it themselves
                racer.FinishedAt ??= at;
                float way = (float)((at - racer.FinishedAt.Value) / Rate) / IntoWaterfall;
                ship = ship.Lerp(FinishScene.WaterfallFoot, Math.Min(way, 1));
                if (way > 1)
                {
                    racer.Look.Hide();
                    continue;
                }
            }
            else if (first.Doing.HasFlag(RacerDoing.Out))
            {
                racer.Look.Hide();
                continue;
            }

            // Each frame of the server's is passed once, so a hit in it shows once
            bool Passed(RacerDoing what) => _frames.Exists(kept => kept.At > _drawn && kept.At <= at && kept.Frame.Racers[i].Doing.HasFlag(what));
            racer.Look.Place(ship, forward, (int)at + i * 5, new RiderState(!IsInTheWay(ship), first.Doing.HasFlag(RacerDoing.Diving), first.SpinFrames, first.SafeFrames, first.Hits,
                Passed(RacerDoing.HitNow), Passed(RacerDoing.Fired), first.Doing.HasFlag(RacerDoing.Turbo), first.BoostFrames,
                IsStill: from.Phase != RacePhase.Racing));
        }

        _drawn = at;
        _thrown!.Place((from.Balls.Count == to.Balls.Count ? from.Balls.Zip(to.Balls, (a, b) => (X: Mathf.Lerp(a.X, b.X, part), Y: Mathf.Lerp(a.Y, b.Y, part))) : from.Balls)
            .Select(ball => World(ball.X, ball.Y) + Vector3.Up * 10));
    }

    private double _drawn;

    // Whether a racer close behind the player stands between them and the camera, where they would fill the picture
    private bool IsInTheWay(Vector3 at)
    {
        const float beside = 24;
        var (from, ahead) = (Flat(_camera.Position), Flat(-_camera.Basis.Z).Normalized());
        var (racer, me) = (Flat(at) - from, Flat(_now.Ship) - from);
        float along = racer.Dot(ahead), across = Math.Abs(racer.Cross(ahead));
        return _cameraMode != 4 && along > 0 && along < me.Dot(ahead) - 4 && across < beside * along / Math.Max(1, me.Dot(ahead));
    }

    // Poké Balls and dives come up out of a splash in their rings, bob, and sink into one
    private void PlaceItems()
    {
        var there = _frames[^1].Frame.Pickups;
        foreach (var (kind, ring) in there.Where(pickup => !_floating.ContainsKey(pickup)))
        {
            var node = kind == PickupKind.Ball ? PickupModels.BallPickup(_pictures!.Ball) : PickupModels.DiveBubble();
            if (kind == PickupKind.Ball)
            {
                node.AddChild(PickupModels.Glow());
            }

            var splash = RiderLook.Spray();
            (splash.Amount, splash.InitialVelocityMin, splash.InitialVelocityMax) = (30, 12, 26);
            (node.Position, splash.Position) = (World(_course!.Rings[ring].X, _course.Rings[ring].Y), World(_course.Rings[ring].X, _course.Rings[ring].Y) + Vector3.Up);
            _above.AddChild(node);
            _above.AddChild(splash);
            splash.Restart();
            _floating[(kind, ring)] = new Floating(node, splash) { Since = _tick };
        }

        foreach (var gone in _floating.Keys.Except(there).ToList())
        {
            _floating.Remove(gone, out var floating);
            floating!.GoneAt = _tick;
            floating.Splash.Restart();
            _sinking.Add(floating);
        }

        const int rises = 20, splashes = 60;
        foreach (var (i, item) in _floating.Values.Concat(_sinking).Index())
        {
            float size = Mathf.Clamp((float)(item.GoneAt is { } gone ? 1 - (_tick - gone) / (rises / 2.0) : (_tick - item.Since) / rises), 0.01f, 1);
            item.Node.Scale = Vector3.One * size;
            item.Node.Position = item.Node.Position with { Y = RiderLook.Bob((int)_tick + i * 7) * size };
        }

        foreach (var item in _sinking.Where(item => _tick - item.GoneAt > splashes).ToList())
        {
            item.Node.QueueFree();
            item.Splash.QueueFree();
            _sinking.Remove(item);
        }
    }

    private void GoUnder()
    {
        _above.Visible = false;
        _finish!.Visible = true;
        foreach (var node in _loaded!.Weather)
        {
            if (node is WorldEnvironment weather)
            {
                weather.Environment = FinishScene.Weather();
            }
            else if (node is DirectionalLight3D sun)
            {
                (sun.LightColor, sun.RotationDegrees) = (Color.Color8(150, 200, 255), new Vector3(-80, -20, 0));
            }
        }
    }

    // The HUD, the countdown, the question and the results
    private void Write(in ViewFrame frame, RaceFrame newest, RacerNow me, RacerOwn own, float scene, float dark)
    {
        int clock = newest.Phase switch
        {
            RacePhase.Racing => newest.Clock + (int)Math.Min(frame.SecondsSinceState * Rate, 10),
            RacePhase.Over => newest.Clock,
            _ => 0,
        };
        string? notice = newest.Phase switch
        {
            RacePhase.Countdown => $"{(newest.Clock + SharedRace.FramesPerSecond - 1) / SharedRace.FramesPerSecond}",
            RacePhase.Racing when newest.Clock < GoStays => "GO!",
            RacePhase.Over when me.FinishedAt == 0 && scene < TimeUp => "Time’s up!",
            _ => null,
        };
        IReadOnlyList<ResultLine>? results = null;
        if (scene > dark + Dark + Bright + BeforeResults)
        {
            results = Results(newest);
            ScrollResults(frame.Controls, results.Count);
        }

        float fade = scene < dark ? 0 : scene < dark + Dark ? (scene - dark) / Dark : Mathf.Clamp(1 - (scene - dark - Dark) / Bright, 0, 1);
        _hud!.Show(new HudFrame(new RaceResult(0, 1, clock).Time,
            scene >= 0 ? null : new HudRacing(me.Place, newest.Racers.Count, _prediction!.Boat.Boosts, own.Balls, own.Dives, Flat(_now.Ship)),
            notice, scene >= 0 ? LeaveQuestion.None : own.Leaving, results, _scroll, newest.Phase == RacePhase.Over, fade, (int)_tick));
    }

    // Who has finished, by their time, and once the race is over everyone else
    private List<ResultLine> Results(RaceFrame frame)
    {
        var lines = frame.Racers.Select((racer, i) => (Racer: racer, Line: new ResultLine(racer.FinishedAt > 0 ? racer.Place : null, _opening.Racers[i].Name,
            new RaceResult(i, null, racer.FinishedAt > 0 ? racer.FinishedAt : null).Time, i == _opening.Me)));
        return [.. lines.Where(line => line.Racer.FinishedAt > 0 || frame.Phase == RacePhase.Over).OrderBy(line => line.Racer.Place).Select(line => line.Line)];
    }

    private void ScrollResults(ViewControls controls, int lines)
    {
        float tilt = controls.LeftStick.Y;
        bool isTilted = Math.Abs(tilt) > 0.5f;
        int by = isTilted && !_isTilted ? -Math.Sign(tilt) : 0;
        _isTilted = isTilted;
        _scroll = Math.Clamp(_scroll + by, 0, Math.Max(0, lines - RaceHud.ResultsShown));
    }

    public void Close()
    {
        _closed.Cancel();
        _hud?.Dispose();
        if (_loading is null)
        {
            // CreateRoot failed, so the window never had it
            _root.Free();
        }
        else if (_loaded is null)
        {
            // The warm-up has the course once it's there
            var warmUp = _warmUp?.Node;
            warmUp?.QueueFree();
            // What was loaded for nothing is let go once it is done; a load cut short lets go of its own
            _ = _loading.ContinueWith(done =>
            {
                foreach (var node in (IEnumerable<Node>)[.. warmUp is null ? [done.Result.Course] : Array.Empty<Node>(), done.Result.Underwater, done.Result.RingNodes, .. done.Result.Weather])
                {
                    node.CallDeferred(Node.MethodName.Free);
                }
            }, TaskContinuationOptions.OnlyOnRanToCompletion);
        }
    }

    // The course's units, of the race's pixels
    private Vector3 World(float x, float y) => new(_course!.Walls.Left * CourseLoader.Block + x * RaceCourse.UnitsPerPixel, 0,
        _course.Walls.Top * CourseLoader.Block + y * RaceCourse.UnitsPerPixel);

    private static Vector2 Flat(Vector3 at) => new(at.X, at.Z);
}
