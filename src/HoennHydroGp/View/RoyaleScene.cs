// The battle royale as a player sees it: the 3D course, the riders, what floats and flies, and the circle. Part of the race mod, CC BY-NC-SA
// 3.0 (LICENSE.md).

using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk.MiniGames;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Where a round is ridden.</summary>
/// <param name="Course">Its walls and ramps.</param>
/// <param name="Ground">Where its pixels lie.</param>
/// <param name="Area">All of it that a rider can reach, in the course's units.</param>
internal sealed record RoyaleSea(RoyaleCourse Course, RaceGround Ground, Rect2 Area);

/// <summary>
/// Draws a round from what the server sends (<see cref="RoyaleFrame"/>). The player's own boat runs ahead of the server's answers
/// (<see cref="RoyalePrediction"/>); everyone else, and what flies, is drawn a tenth of a second behind, where it surely was.
/// </summary>
internal sealed class RoyaleScene : ICourseScene<Node3D>
{
    // How far behind the boat the two cameras are, how many degrees above it, how far ahead they look, and how wide
    private static readonly (float Back, float Down, float Ahead, float Fov)[] s_chase = [(140, 30, 40, 60), (260, 45, 80, 55)];

    // The view widens a little while a rider rams
    private const float RamFov = 9;

    // A corrected boat glides to its right place: what is left of the way each frame
    private const float Glide = 0.85f;

    // How long GO! stays, and the winner's place before the results, in frames
    private const int GoStays = 60, BeforeResults = 180;

    // A ramp goes under once the rider who took it is off its end, and comes up again just before it can be taken
    private const int StaysUp = 280, ComesUp = 14, RampMoves = 20;

    // A hit tints a rider red, twice for a moment
    private static readonly Color s_hit = new(1f, 0.45f, 0.45f);

    // Where a rider is drawn, their heading and how the boat leans
    private readonly record struct Pose(Vector3 Ship, Vector3 Forward, float Lean);

    private sealed record Looks(RiderLook Rider, MeshInstance3D Shadow, CpuParticles3D Spray);

    private readonly Node3D _root, _above = new() { Name = "Sea" };
    private readonly Camera3D _camera = new() { Near = 4, Far = 30_000 };
    private readonly RoyaleSea _sea;
    private readonly RoyaleOpening _opening;
    private readonly int _me;
    private readonly RoyalePrediction _prediction;
    private readonly RoyaleHud _hud;
    private readonly List<Looks> _looks;
    private readonly RoyaleItems _items;
    private readonly Flights _flights = new();
    private readonly List<(Node3D Model, float Down)> _ramps = [];
    private readonly MeshInstance3D _edge = RoyaleModels.Edge();
    private readonly ServerFrames<FlownFrame> _frames = new();
    private readonly HudWindows.Scroll _scroll = new();
    private LoadedCourse<Node3D>? _course;
    private RiderOwn? _own;
    private LeaveQuestion _leaving;
    private RoyaleEnd? _end;
    private bool _wasTied;
    private double _steps, _tick, _rampTick;
    private Pose _before, _now, _drawn;
    private Vector3 _glide;
    private ushort _keys;
    private bool _isPulled, _fired, _threw, _bumped;
    private float _ramKick, _lift;
    private double? _overSince;
    private int _chase, _followed = -1;

    /// <summary>The round <paramref name="opening"/> tells of, as rider <paramref name="me"/> sees it, under <paramref name="root"/>.</summary>
    public RoyaleScene(Node3D root, EmeraldPictures art, RoyaleSea sea, int me, RoyaleOpening opening)
    {
        (_root, _sea, _me, _opening) = (root, sea, me, opening);
        _root.AddChild(_above);
        _root.AddChild(_camera);
        _prediction = new RoyalePrediction(sea.Course.IsWall, sea.Course.Ramps);
        _hud = new RoyaleHud(art, Picture(opening.Electrode.Icon) is { } icon ? ImageTexture.CreateFromImage(icon) : null, sea.Area);
        _root.AddChild(_hud.Node);
        _looks = [.. opening.Riders.Select(look => new Looks(new RiderLook(_above, RiderPictures.Of(look)), RoyaleModels.Shadow(), RoyaleModels.RamSpray()))];
        foreach (var looks in _looks)
        {
            _above.AddChild(looks.Shadow);
            _above.AddChild(looks.Spray);
        }

        _items = new RoyaleItems(_above, art.Ball, Picture(opening.Electrode.Follower) ?? Image.CreateEmpty(1, 1, false, Image.Format.Rgba8), sea.Ground);
        _above.AddChild(_edge);
    }

    private static Image? Picture(RacerSprite sprite) => sprite.Pixels.Length == 0 ? null
        : Image.CreateFromData(sprite.Width, sprite.Height, false, Image.Format.Rgba8, sprite.ToRgba());

    /// <inheritdoc/>
    public void SetUp(LoadedCourse<Node3D> loaded)
    {
        _hud.Map = loaded.Map;
        _above.AddChild(loaded.Course);
        foreach (var node in loaded.Weather)
        {
            _root.AddChild(node);
        }

        foreach (var ramp in _sea.Course.Ramps)
        {
            var model = (Node3D)loaded.Own.Duplicate();
            (model.Position, model.RotationDegrees) = (_sea.Ground.World(ramp.X, ramp.Y), new Vector3(0, -ramp.Degrees, 0));
            _above.AddChild(model);
            _ramps.Add((model, 0));
        }

        // It was only copied from
        loaded.Own.Free();
        _course = loaded;
        _camera.Current = true;
    }

    /// <inheritdoc/>
    public void Receive(long frame, ReadOnlySpan<byte> state)
    {
        (var round, var own, _leaving, _end) = RoyaleFrame.Unpack(state);
        _wasTied |= _end is { Tie: not SharedTie.None };
        _frames.Add(frame, _flights.Follow(round, _me));
        _own = own;
        var me = round.Riders[_me];
        _threw |= me.Doing.HasFlag(RiderDoing.ThrewNow);
        bool wasRacing = _prediction.IsRacing;
        var (x, y) = _prediction.Correct(round, own, me.IsOut);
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

    /// <inheritdoc/>
    public void Present(in ViewFrame frame)
    {
        if (_course is not { } course || _frames.Newest is not { } newest || _own is not { } own)
        {
            return;
        }

        var round = newest.Round;
        Drive(frame, _leaving != LeaveQuestion.None);
        var moment = _frames.Next();
        bool isOut = round.Riders[_me].IsOut;
        PlaceRamps(round);
        PlaceEdge(round);
        // The camera first: riders show the side it sees them from
        PlaceCamera(moment, round, isOut);
        foreach (var (i, looks) in _looks.Index().Where(rider => rider.Index != _me))
        {
            PlaceOther(i, looks, moment);
        }

        PlaceMe(_looks[_me], round.Riders[_me]);
        _items.Place(moment, _tick, at => (at - _drawn.Ship).Dot(_drawn.Forward) > RoyaleItems.MineShows);
        course.Water.Show(_tick);
        Write(frame, round, own, isOut);
    }

    // The player's own boat, a frame at a time on the round's clock, whatever the display's is
    private void Drive(in ViewFrame frame, bool isAsked)
    {
        if (frame.Controls.Presses(ViewButtons.Select) > 0)
        {
            _chase = 1 - _chase;
        }

        bool isPulled = frame.Controls.RightTrigger > RoyaleSeat.Pulled;
        _keys = RaceControls.Add(_keys, (ushort)(RoyaleSeat.Held(frame.Controls) | (isPulled && !_isPulled ? BoatRace.KeyBoost : 0)));
        _isPulled = isPulled;
        for (_steps = Math.Min(_steps + frame.Delta * ViewClock.Rate, 10); _steps >= 1; _steps--)
        {
            _prediction.Step(isAsked ? (ushort)0 : _keys, frame.ControlsNumber);
            _keys = RoyaleSeat.Held(frame.Controls);
            var rider = _prediction.Rider;
            _fired |= _prediction.IsRacing && rider.Jump is null && rider.Boat.Fired;
            _bumped |= _prediction.IsRacing && rider.BumpedNow;
            (_before, _now) = (_now, PoseNow());
            _glide *= Glide;
            _tick++;
        }
    }

    private Pose PoseNow()
    {
        var rider = _prediction.Rider;
        var (x, y) = rider.Forward;
        var (atX, atY) = rider.At;
        return new Pose(_sea.Ground.World(atX, atY) + Up(rider.Jump?.Height ?? 0), new Vector3(x, 0, y), rider.Jump is null ? rider.Boat.AngleOffset : 0);
    }

    private static Vector3 Up(float pixels) => Vector3.Up * (pixels * RaceCourse.UnitsPerPixel);

    private void PlaceMe(Looks looks, RiderNow me)
    {
        var rider = _prediction.Rider;
        var boat = rider.Boat;
        bool isFlying = rider.Jump is not null;
        Place(looks, _drawn, (int)_tick, new RiderState(!me.IsOut, rider.IsDiving, boat.SpinFrames, boat.SafeFrames, boat.Hits, false, _fired, _prediction.IsRacing && boat.Turbo,
            _prediction.IsRacing ? boat.BoostFrames : 0, Tint(me), IsStill: isFlying || !_prediction.IsRacing, Lean: _drawn.Lean, Threw: _threw, Bumped: _bumped, Drifting: _prediction.IsRacing && rider.IsDrifting,
            DriftCharge: _prediction.IsRacing && rider.IsDrifting && !rider.IsDiving ? boat.DriftCharge : 0), isFlying, _prediction.IsRacing && rider.IsRamming);
        (_fired, _threw, _bumped) = (false, false, false);
    }

    private void PlaceOther(int i, Looks looks, Moment<FlownFrame> moment)
    {
        var now = moment.From.Round.Riders[i];
        if (now.IsOut)
        {
            looks.Rider.Hide();
            (looks.Shadow.Visible, looks.Spray.Emitting) = (false, false);
            return;
        }

        bool Passed(RiderDoing what) => moment.Passed.Any(frame => frame.Round.Riders[i].Doing.HasFlag(what));
        bool isFlying = now.Doing.HasFlag(RiderDoing.Flying), isRacing = moment.From.Round.Phase == RacePhase.Racing;
        var pose = PoseOf(i, moment);
        Place(looks, pose, (int)moment.At + i * 5, new RiderState(true, now.Doing.HasFlag(RiderDoing.Diving), 0, 0, 0, false, Passed(RiderDoing.Fired),
            isRacing && now.Doing.HasFlag(RiderDoing.Turbo), isRacing ? now.BoostFrames : 0, Tint(now), IsStill: isFlying || !isRacing, Lean: pose.Lean,
            Threw: Passed(RiderDoing.ThrewNow), Bumped: Passed(RiderDoing.BumpedNow), Drifting: now.Doing.HasFlag(RiderDoing.Drifting)),
            isFlying, IsRamming(moment.From.Round, i));
    }

    // The last frame of a round is sent on after it, and a ram, a boost or a turbo in it goes no further
    private static bool IsRamming(RoyaleFrame round, int i) => round.Phase == RacePhase.Racing && round.Riders[i].Doing.HasFlag(RiderDoing.Ramming);

    private static Color? Tint(RiderNow rider) => rider.HitFrames < 12 && rider.HitFrames % 6 < 3 ? s_hit : null;

    // The rider, their shadow on the water while they are in the air, and the spray of a ram for as long as it lasts
    private static void Place(Looks looks, Pose pose, int frame, RiderState state, bool isFlying, bool isRamming)
    {
        looks.Rider.Place(pose.Ship, pose.Forward, frame, state);
        looks.Shadow.Visible = isFlying && state.Visible;
        looks.Shadow.Position = pose.Ship with { Y = 0.8f };
        looks.Spray.Position = pose.Ship with { Y = 2 };
        looks.Spray.Emitting = isRamming && state.Visible;
    }

    // Another rider at a moment. One who goes out before the next frame stays where they were
    private Pose PoseOf(int i, Moment<FlownFrame> moment)
    {
        var (first, second) = (moment.From.Round.Riders[i], moment.To.Round.Riders[i]);
        second = second.IsOut ? first : second;
        float heading = Mathf.LerpAngle(Mathf.DegToRad(first.Degrees), Mathf.DegToRad(second.Degrees), moment.Part);
        var ship = (_sea.Ground.World(first.X, first.Y) + Up(first.Height)).Lerp(_sea.Ground.World(second.X, second.Y) + Up(second.Height), moment.Part);
        bool isFlying = first.Doing.HasFlag(RiderDoing.Flying);
        return new Pose(ship, new Vector3(Mathf.Sin(heading), 0, -Mathf.Cos(heading)), isFlying ? 0 : Mathf.Lerp(first.Tilt, second.Tilt, moment.Part));
    }

    private void PlaceRamps(RoyaleFrame round)
    {
        var sunk = round.Sunk.ToDictionary(ramp => ramp.Ramp, ramp => ramp.Frames);
        foreach (var (i, (model, down)) in _ramps.Index().ToList())
        {
            float to = sunk.TryGetValue(i, out int frames) && frames is > ComesUp and < StaysUp ? 1 : 0;
            float now = Mathf.MoveToward(down, to, (float)(_tick - _rampTick) / RampMoves);
            _ramps[i] = (model, now);
            model.Position = model.Position with { Y = -RoyaleModels.RampDepth * now * now };
            model.Visible = now < 1;
        }

        _rampTick = _tick;
    }

    private void PlaceEdge(RoyaleFrame round)
    {
        float radius = Math.Max(1, round.Circle.Radius * RaceCourse.UnitsPerPixel);
        _edge.Position = _sea.Ground.World(round.Circle.X, round.Circle.Y) + Vector3.Up * 30;
        _edge.Scale = new Vector3(radius, 60, radius);
    }

    // It follows the player, or once they are out the nearest rider still in, until that one is out too
    private void PlaceCamera(Moment<FlownFrame> moment, RoyaleFrame round, bool isOut)
    {
        float part = (float)_steps;
        bool isRamming = _prediction.IsRacing && _prediction.Rider.IsRamming;
        if (!isOut)
        {
            _drawn = new Pose(_before.Ship.Lerp(_now.Ship, part) + _glide, _before.Forward.Lerp(_now.Forward, part).Normalized(), Mathf.Lerp(_before.Lean, _now.Lean, part));
        }
        else
        {
            var riders = moment.From.Round.Riders;
            if (_followed < 0 || riders[_followed].IsOut)
            {
                _followed = riders.Index().Where(rider => !rider.Item.IsOut && rider.Index != _me)
                    .OrderBy(rider => _sea.Ground.World(rider.Item.X, rider.Item.Y).DistanceSquaredTo(_drawn.Ship)).Select(rider => rider.Index).FirstOrDefault(-1);
            }

            if (_followed >= 0)
            {
                _drawn = PoseOf(_followed, moment);
                isRamming = IsRamming(moment.From.Round, _followed);
            }
        }

        // It rises with a jump, though not all the way, so the jump shows
        _lift = Mathf.Lerp(_lift, _drawn.Ship.Y * 0.7f, 0.25f);
        _ramKick = Mathf.Lerp(_ramKick, isRamming ? RamFov : 0, 0.2f);
        var (back, down, ahead, fov) = s_chase[_chase];
        var ship = _drawn.Ship with { Y = _lift };
        _camera.Fov = fov + _ramKick;
        _camera.LookAtFromPosition(ship - _drawn.Forward * back + Vector3.Up * back * Mathf.Tan(Mathf.DegToRad(down)), ship + _drawn.Forward * ahead, Vector3.Up);
    }

    private void Write(in ViewFrame frame, RoyaleFrame round, RiderOwn own, bool isOut)
    {
        bool isOver = round.Phase == RacePhase.Over;
        _overSince ??= isOver ? ViewClock.Now : null;
        ResultsPage? results = null;
        // A tied rider has been asked meanwhile, so theirs come as soon as it is settled
        if (_end is { Tie: SharedTie.None } end && (_wasTied || (_overSince is { } since && ViewClock.Now - since > BeforeResults)))
        {
            var lines = Results(end);
            _scroll.Step(frame.Controls, lines.Count);
            results = new ResultsPage(lines, _scroll.First, true, (int)_tick);
        }

        var me = round.Riders[_me];
        int riders = round.Riders.Count, left = round.Riders.Count(rider => !rider.IsOut);
        int place = isOut ? me.Place : isOver ? 1 : 0;
        var rider = _prediction.Rider;
        var (x, y) = rider.At;
        var circle = round.Circle;
        bool isOutside = (x - circle.X) * (x - circle.X) + (y - circle.Y) * (y - circle.Y) > circle.Radius * circle.Radius;
        var riding = isOut || isOver ? null
            : new HudRiding(own.Health / _opening.Health, own.Dives, _opening.DivesHeld, own.Balls, own.Electrodes, rider.Boat.Boosts, isOutside);
        string countdown = round.Phase switch
        {
            RacePhase.Countdown => $"{(round.Countdown + SharedRace.FramesPerSecond - 1) / SharedRace.FramesPerSecond}",
            RacePhase.Racing when round.Clock < GoStays => "GO!",
            _ => "",
        };
        (Vector2, float) OnSea((float X, float Y, float Radius) ring) => (Flat(ring.X, ring.Y), ring.Radius * RaceCourse.UnitsPerPixel);
        var sea = new HudSea(isOut ? null : Flat(x, y), [.. round.Riders.Index().Where(other => !other.Item.IsOut && other.Index != _me).Select(other => Flat(other.Item.X, other.Item.Y))],
            OnSea(circle), OnSea(round.Next));
        _hud.Show(new RoyaleHudFrame(riding, place > 0 ? $"{HudWindows.Ordinal(place)}/{riders}" : $"{left}/{riders}", round.FramesToTurn, sea, isOut && !isOver ? frame.NameOf(ViewControlInput.Bottom) : null, countdown, Message(), results));
    }

    private Vector2 Flat(float x, float y) => RaceGround.Flat(_sea.Ground.World(x, y));

    // Whether to leave, or what becomes of a tie
    private HudMessage? Message()
    {
        if (_leaving != LeaveQuestion.None)
        {
            return new HudMessage("Leave the ROYALE?", _leaving);
        }

        string other = _end is { Other: >= 0 and var i } ? _opening.Riders[i].Name : "";
        return _end switch
        {
            { Tie: SharedTie.Asked, Answer: not LeaveQuestion.None and var answer } => new HudMessage($"You tied with {other} for 1st!\nSettle it with a battle?", answer),
            { Tie: SharedTie.Waiting } => new HudMessage($"Waiting for {other}’s answer…", LeaveQuestion.None),
            { Tie: SharedTie.Challenged } => new HudMessage($"{other} wants to battle for 1st!", LeaveQuestion.None),
            _ => null,
        };
    }

    private List<ResultLine> Results(RoyaleEnd end) => [.. end.Results.Select(result => new ResultLine(result.Place == 0 ? null : result.Place, _opening.Riders[result.Rider].Name,
        result switch { { Place: 0 } => "-----", { Points: null } => "", { Points: 0 } => "0", _ => $"+{result.Points}" }, result.Rider == _me))];

    public void Dispose() => _hud.Dispose();
}
