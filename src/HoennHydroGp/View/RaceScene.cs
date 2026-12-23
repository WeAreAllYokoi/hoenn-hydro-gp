// The race as a player sees it: the 3D course, the racers, and what the race writes over them. Part of the race mod, CC BY-NC-SA 3.0
// (LICENSE.md).

using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Views;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>
/// Draws a race from what the server sends (<see cref="RaceFrame"/>). The player's own boat runs ahead of the server's answers
/// (<see cref="RacePrediction"/>); the other racers and the thrown Poké Balls are drawn a tenth of a second behind, where they surely
/// were.
/// </summary>
internal sealed class RaceScene : IDisposable
{
    /// <summary>Seconds a racer takes from the finish gate into the waterfall.</summary>
    public const float IntoWaterfall = 1.3f;

    // The first camera: 53.13 degrees high, and the horizon on its top line, as the GBA's Mode 7 picture was. The view widens a little
    // while a boost lasts, and more for the turbo
    private const float Fov = 53.13f, Pitch = 26.57f, BoostFov = 7, TurboFov = 16;

    // A wall shakes the camera by the speed it was hit at, up to this far, and this much of it is left each frame
    private const float MostShake = 3, ShakeKept = 0.86f;

    // The player's own ball shows from this far ahead of them
    private const float BallShows = 12;

    // A corrected boat glides to its right place: what is left of the way each frame
    private const float Glide = 0.85f;

    // The second and third cameras: how far behind the boat, how many degrees above it, how far ahead they look, and how wide
    private static readonly (float Back, float Down, float Ahead, float Fov)[] Chase = [(140, 30, 40, 60), (260, 45, 80, 55)];

    // Seconds after the waterfall: under, and the picture dark and bright again under the sea. A racer who ran out of time is told so first, and goes
    // straight to the dark. The results come after that
    private const float Dark = 0.5f, Bright = 0.6f, TimeUp = 1.5f, Dive = 0.6f, BeforeResults = 0.5f;

    // How long the start line stays after GO, in frames. The course comes back past it later, where it would look like the end of a lap
    private const int StartLineStays = 4 * SharedRace.FramesPerSecond;

    // How long GO! stays, in frames
    private const int GoStays = 60;

    private sealed record Shown(LoadedCourse Course, FinishScene Finish, Node3D StartLine);

    private readonly record struct Pose(Vector3 Ship, Vector3 Camera, Vector3 Forward, float Lean);

    private readonly Node3D _root, _above = new() { Name = "Sea" };
    private readonly Camera3D _camera = new() { Near = 4, Far = 30_000, Fov = Fov };
    private readonly RaceOpening _opening;
    private readonly RaceCourse _course;
    private readonly RaceGround _ground;
    private readonly RacePrediction _prediction;
    private readonly RaceHud _hud;
    private readonly List<RiderPictures> _pictures;
    private readonly RiderLook _look;
    private readonly OtherRacers _others;
    private readonly FloatingItems _items;
    private readonly ServerFrames _frames = new();
    private Shown? _shown;
    private RacerOwn? _own;
    private double _steps, _tick;
    private Pose _before, _now;
    private Vector3 _glide;
    private ushort _keys;
    private bool _fired, _hit, _threw, _bumped, _isTilted;
    private float _shake;
    private double? _sceneSince;
    private float _boostFov;
    private int _cameraMode = 1, _scroll;

    /// <summary>The race <paramref name="opening"/> tells of, under <paramref name="root"/>. The course itself comes with <see cref="SetUp"/>.</summary>
    public RaceScene(Node3D root, RaceCourse course, EmeraldPictures art, RaceOpening opening)
    {
        (_root, _course, _opening, _ground) = (root, course, opening, RaceGround.Of(course));
        _root.AddChild(_above);
        _root.AddChild(_camera);
        _prediction = new RacePrediction(course.Walls.IsWall, new RaceItemSettings().Rules.DiveDrag);
        _hud = new RaceHud(art, _ground.Area, RaceGround.Flat(RingAt(course.Rings.Count - 1)));
        _root.AddChild(_hud.Node);
        _pictures = [.. opening.Racers.Select(RiderPictures.Of)];
        List<RiderLook> looks = [.. _pictures.Select(pictures => new RiderLook(_above, pictures))];
        _look = looks[opening.Me];
        _others = new OtherRacers(looks, opening.Me, new ThrownBallLooks(_above, art.Ball), _ground);
        _items = new FloatingItems(_above, art.Ball, ItemAt);
    }

    private Vector3 RingAt(int ring) => _ground.World(_course.Rings[ring].X, _course.Rings[ring].Y);

    private Vector3 ItemAt(int ring, int across)
    {
        var spot = _course.ItemAt(ring, across);
        return _ground.World(spot.X, spot.Y);
    }

    /// <summary>Puts the loaded course under the race.</summary>
    public void SetUp(LoadedCourse loaded)
    {
        _hud.Map = loaded.Map;
        _above.AddChild(loaded.Course);
        _above.AddChild(loaded.RingNodes);
        var startLine = RaceRings.StartLine(new Vector3(RaceCourse.LineX, 0, RaceCourse.LineZ));
        _above.AddChild(startLine);
        _above.AddChild(FinishScene.WaterfallFoam());
        foreach (var node in loaded.Weather)
        {
            _root.AddChild(node);
        }

        _root.AddChild(loaded.Underwater);
        _shown = new Shown(loaded, new FinishScene(loaded.Underwater), startLine);
        _camera.Current = true;
    }

    /// <summary>Takes a frame of the server's, sent at its frame <paramref name="frame"/>.</summary>
    public void Receive(long frame, ReadOnlySpan<byte> state)
    {
        var (race, own) = RaceFrame.Unpack(state);
        _frames.Add(frame, race);
        _own = own;
        var me = race.Racers[_opening.Me];
        _hit |= me.Doing.HasFlag(RacerDoing.HitNow);
        _threw |= me.Doing.HasFlag(RacerDoing.ThrewNow);
        bool wasRacing = _prediction.IsRacing;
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

    /// <summary>Draws one picture, once the course and a first frame are there.</summary>
    public void Present(in ViewFrame frame)
    {
        if (_shown is not { } shown || _frames.Newest is not { } newest || _own is not { } own)
        {
            return;
        }

        var me = newest.Racers[_opening.Me];
        Drive(frame, own.Leaving != LeaveQuestion.None);
        if (_sceneSince is null && (me.FinishedAt > 0 || newest.Phase == RacePhase.Over))
        {
            _sceneSince = ServerFrames.Now;
        }

        float scene = _sceneSince is { } since ? (float)((ServerFrames.Now - since) / ServerFrames.Rate) : -1;
        bool isFinisher = me.FinishedAt > 0;
        float dark = isFinisher ? IntoWaterfall + Dive : TimeUp;
        bool isUnder = scene >= dark + Dark;
        if (isUnder && !shown.Finish.Visible)
        {
            GoUnder(shown);
        }

        if (shown.Finish.Visible)
        {
            var (from, at) = FinishScene.Camera;
            _camera.Fov = 60;
            _camera.LookAtFromPosition(from, at, Vector3.Up);
        }
        else
        {
            PlaceMe(me, scene, isFinisher);
        }

        _others.Place(_frames.Next(), IsInTheWay, at => (at - _now.Ship).Dot(_now.Forward) > BallShows);
        _items.Place(newest.Pickups, _tick);
        shown.StartLine.Visible = newest.Phase is RacePhase.Waiting or RacePhase.Countdown || newest.Phase == RacePhase.Racing && newest.Clock < StartLineStays;
        shown.Course.Water.Show(_tick);
        shown.Course.Rings.Show(Math.Min(me.Rings, _course.Rings.Count - 1));
        if (isUnder)
        {
            shown.Finish.Show(_pictures[_opening.Me].Diver, [.. newest.Racers.Index().Where(racer => racer.Item.FinishedAt > 0 && racer.Index != _opening.Me)
                .OrderBy(racer => racer.Item.FinishedAt).Select(racer => _pictures[racer.Index].Diver)], (int)_tick);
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

        _keys = RaceControls.Add(_keys, RaceControls.Keys(frame.Controls));
        for (_steps = Math.Min(_steps + frame.Delta * ServerFrames.Rate, 10); _steps >= 1; _steps--)
        {
            _prediction.Step(isAsked ? (ushort)0 : _keys, frame.ControlsNumber);
            _keys = RaceControls.Keys(frame.Controls);
            var boat = _prediction.Boat;
            _fired |= _prediction.IsRacing && boat.Fired;
            _shake *= ShakeKept;
            if (_prediction.IsRacing && boat.Bump > SharedRace.LeastSplash)
            {
                (_bumped, _shake) = (true, Math.Min(boat.Bump / 256f, MostShake));
            }

            (_before, _now) = (_now, PoseNow());
            _glide *= Glide;
            _boostFov = Mathf.Lerp(_boostFov, (boat.BoostFrames > 0 || boat.IsDriftBoosting) && _prediction.IsRacing ? boat.Turbo ? TurboFov : BoostFov : 0, 0.12f);
            _tick++;
        }
    }

    private Pose PoseNow()
    {
        var boat = _prediction.Boat;
        var (x, y) = Items.Forward(boat);
        var ship = _ground.World(boat.Ship.X / 256f, boat.Ship.Z / 256f);
        return new Pose(ship, _ground.World(boat.Camera.X / 256f, boat.Camera.Z / 256f) + Vector3.Up * (boat.Camera.Y / 256f * RaceCourse.UnitsPerPixel) - ship, new Vector3(x, 0, y), boat.AngleOffset);
    }

    private void PlaceMe(RacerNow me, float scene, bool isFinisher)
    {
        float part = (float)_steps;
        var ship = _before.Ship.Lerp(_now.Ship, part) + _glide;
        var forward = _before.Forward.Lerp(_now.Forward, part).Normalized();
        var camera = _before.Camera.Lerp(_now.Camera, part);
        var boat = _prediction.Boat;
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
        _camera.Position += Vector3.Up * (_shake * Mathf.Sin((float)(_tick + _steps) * 1.9f));
        // After the camera, which the picture turns to
        _look.Place(ship, forward, (int)_tick, new RiderState(_cameraMode != 4, isDiving, me.SpinFrames, me.SafeFrames, me.Hits, _hit, _fired, boat.Turbo, boat.BoostFrames,
            IsStill: !_prediction.IsRacing && !isFinisher, Lean: Mathf.Lerp(_before.Lean, _now.Lean, part), Threw: _threw, Bumped: _bumped,
            Drifting: _prediction.IsRacing && boat.IsDrifting, DriftCharge: _prediction.IsRacing && !isDiving ? boat.DriftCharge : 0));
        (_hit, _fired, _threw, _bumped) = (false, false, false, false);
    }

    // Whether a racer behind the player would fill the picture: between them and the camera, or beside the camera itself
    private bool IsInTheWay(Vector3 at)
    {
        const float beside = 24, near = 25;
        var (from, ahead) = (RaceGround.Flat(_camera.Position), RaceGround.Flat(-_camera.Basis.Z).Normalized());
        var (racer, me) = (RaceGround.Flat(at) - from, RaceGround.Flat(_now.Ship) - from);
        float along = racer.Dot(ahead), across = Math.Abs(racer.Cross(ahead));
        float mine = Math.Max(1, me.Dot(ahead));
        return _cameraMode != 4 && along > 0 && (along < near || along < mine - 4 && across < beside * along / mine);
    }

    private void GoUnder(Shown shown)
    {
        _above.Visible = false;
        shown.Finish.Visible = true;
        foreach (var node in shown.Course.Weather)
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
            RacePhase.Racing => newest.Clock + (int)Math.Min(frame.SecondsSinceState * ServerFrames.Rate, 10),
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
        _hud.Show(new HudFrame(new RaceResult(0, 1, clock).Time,
            scene >= 0 ? null : new HudRacing(me.Place, newest.Racers.Count, _prediction.Boat.Boosts, own.Balls, own.Dives, RaceGround.Flat(_now.Ship)),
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

    public void Dispose() => _hud.Dispose();
}
