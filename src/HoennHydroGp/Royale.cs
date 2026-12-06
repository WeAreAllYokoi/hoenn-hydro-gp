// The battle royale: riders on the race's handling (BoatRace) inside a circle that moves and shrinks. Outside it a rider
// loses health; at none they're out, and the last rider left wins. Riders bump each other, ram, dive under for a moment,
// throw Poké Balls that home in on a rider in clear view and throw Electrode, which flies a short way and then floats as a
// trap, slowing and shocking the first rider it hits or who hits it. Dives, Poké Balls, Electrode and boosts are all
// picked up on the sea.
//
// Everything here is in the race's pixels (8 to a block) on the race's own course, and frames are the game's (60 a second).
// BoatRace runs each rider's boat unchanged. The round moves boats and changes their velocity, keeps BoatRace's clock from
// stopping them, holds back the brake while a rider dives, and gives boosts through AddBoost.

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// One round: the circle, the riders and everything on the sea (the hits are in Royale.Hits.cs).
/// </summary>
internal sealed partial class Royale
{
    // Buttons beyond BoatRace's, each on a controller button of its own (the viewer's test reads them by position)
    public const ushort KeyRam = 0x100, KeyDive = 0x200, KeyThrow = 0x400, KeyElectrode = 0x800;

    // Two riders touch closer than this; a pickup or Electrode is taken or hit closer than this
    private const float RiderReach = 10, PickupReach = 10, ElectrodeReach = 12, BallReach = 8;

    private readonly Func<int, int, bool> _isWall;
    private readonly Random _random;
    private readonly List<RoyaleRider> _riders = [];
    private readonly List<Pickup> _pickups = [];
    private readonly List<ThrownElectrode> _electrodes = [];
    private readonly List<ThrownBall> _balls = [];
    private ushort[] _held = [];

    /// <summary>A round on a course: <paramref name="isWall"/> answers whether a pixel of it is a wall, as BoatRace's does.</summary>
    public Royale(Func<int, int, bool> isWall, RoyaleSettings settings, int seed)
    {
        _isWall = isWall;
        Settings = settings;
        _random = new Random(seed);
    }

    public RoyaleSettings Settings { get; }
    public IReadOnlyList<RoyaleRider> Riders => _riders;
    public IReadOnlyList<Pickup> Pickups => _pickups;
    public IReadOnlyList<ThrownElectrode> Electrodes => _electrodes;
    public IReadOnlyList<ThrownBall> Balls => _balls;

    /// <summary>The circle now, and the one it moves to next.</summary>
    public (float X, float Y, float Radius) Circle { get; private set; }
    public (float X, float Y, float Radius) NextCircle { get; private set; }

    public int Frame { get; private set; }
    public int Stage { get; private set; }

    /// <summary>Frames until the circle next starts to move (0 while it moves).</summary>
    public int FramesToMove { get; private set; }

    public int RidersLeft => _riders.Count(r => !r.IsOut);
    public bool IsOver => RidersLeft <= 1;

    /// <summary>Things that happened this frame, for the log and the view.</summary>
    public List<string> Events { get; } = [];

    /// <summary>
    /// Starts a round of <paramref name="riders"/> riders in a circle at a random open spot of the sea inside the given area
    /// (pixels). Riders are spread inside the first circle, facing its middle.
    /// </summary>
    public void Start(int riders, (int X0, int Y0, int X1, int Y1) area)
    {
        _riders.Clear();
        _pickups.Clear();
        _electrodes.Clear();
        _balls.Clear();
        (Frame, Stage, _moved) = (0, 0, 0);
        var centre = OpenSpot(area, 24);
        Circle = (centre.X, centre.Y, Settings.StartRadius);
        NextCircle = NextInside(Circle, Settings.Stages[0].Radius);
        FramesToMove = Settings.Stages[0].WaitFrames;
        for (int i = 0; i < riders; i++)
        {
            var at = SpotInCircle(Circle, 0.8f, 3);
            var boat = new BoatRace(_isWall);
            int degrees = (int)(Math.Atan2(Circle.X - at.X, -(Circle.Y - at.Y)) * 180 / Math.PI + 360) % 360;
            boat.Reset((int)at.X, (int)at.Y, degrees);
            for (int b = 0; b < Settings.StartBoosts; b++) boat.AddBoost();
            _riders.Add(new RoyaleRider(i, boat) { Health = Settings.Health, Dives = Settings.StartDives, Balls = Settings.StartBalls, Electrodes = Settings.StartElectrodes });
        }
        for (int i = 0; i < Settings.DivePickups; i++)
        {
            var at = SpotInCircle(Circle, 0.9f, 1);
            _pickups.Add(new Pickup(PickupKind.Dive, at.X, at.Y));
        }
        for (int i = 0; i < Settings.BallPickups; i++)
        {
            var at = SpotInCircle(Circle, 0.9f, 1);
            _pickups.Add(new Pickup(PickupKind.Ball, at.X, at.Y));
        }
        // Electrode, kept 4 blocks or more apart so two never float on top of each other
        for (int i = 0, tries = 0; i < Settings.ElectrodePickups && tries < 200; tries++)
        {
            var at = SpotInCircle(Circle, 0.9f, 2);
            if (_pickups.Any(e => e.Kind == PickupKind.Electrode && (e.X - at.X) * (e.X - at.X) + (e.Y - at.Y) * (e.Y - at.Y) < 32 * 32))
                continue;
            _pickups.Add(new Pickup(PickupKind.Electrode, at.X, at.Y));
            i++;
        }
        for (int i = 0; i < Settings.BoostPickups; i++)
        {
            var at = SpotInCircle(Circle, 0.9f, 1);
            _pickups.Add(new Pickup(PickupKind.Boost, at.X, at.Y));
        }
        _held = new ushort[riders];
    }

    /// <summary>One frame, with each rider's keys (BoatRace's keys and KeyRam, KeyDive, KeyThrow, KeyElectrode).</summary>
    public void Step(IReadOnlyList<ushort> keys)
    {
        Events.Clear();
        Frame++;
        MoveCircle();
        foreach (var r in _riders)
        {
            if (r.IsOut) continue;
            ushort k = keys[r.Id];
            ushort pressed = (ushort)(k & ~_held[r.Id]);
            _held[r.Id] = k;
            Actions(r, pressed);
            r.Boat.FramesLeft = Math.Max(r.Boat.FramesLeft, 2);
            r.Boat.Step(r.IsDiving ? (ushort)(k & (BoatRace.KeyLeft | BoatRace.KeyRight | BoatRace.KeyA)) : k);
            Timers(r);
        }
        Bumps();
        PickUp();
        HitElectrodes();
        MoveBalls();
        Storm();
        Finish();
    }

    private void Actions(RoyaleRider r, ushort pressed)
    {
        if ((pressed & KeyRam) != 0 && r.RamCooldown == 0 && !r.IsDiving)
        {
            // A burst forward: the drag cap in BoatRace eases it back to full speed over the next frames
            r.RammingFrames = Settings.RamFrames;
            r.RamCooldown = Settings.RamCooldownFrames;
            var (fx, fy) = Forward(r.Boat);
            r.Boat.Velocity = r.Boat.Velocity + new Vec((int)(fx * 640), 0, (int)(fy * 640));
            Events.Add($"rider {r.Id} rams");
        }
        if ((pressed & KeyDive) != 0 && r.Dives > 0 && !r.IsDiving)
        {
            r.Dives--;
            r.DivingFrames = Settings.DiveFrames;
            r.RammingFrames = 0;
            Events.Add($"rider {r.Id} dives");
        }
        if ((pressed & KeyElectrode) != 0 && r.Electrodes > 0 && !r.IsDiving)
        {
            // It leaves from just ahead of the thrower, so it's seen leaving in front of them
            r.Electrodes--;
            var (x, y) = r.At;
            var (fx, fy) = Forward(r.Boat);
            // Thrown against a shore, it starts from the thrower instead, so it never lands where no one can reach it
            var (ex, ey) = _isWall((int)(x + fx * 12), (int)(y + fy * 12)) ? (x, y) : (x + fx * 12, y + fy * 12);
            _electrodes.Add(new ThrownElectrode(r.Id, ex, ey, fx, fy));
            Events.Add($"rider {r.Id} throws Electrode");
        }
        if ((pressed & KeyThrow) != 0 && r.Balls > 0 && !r.IsDiving)
        {
            var target = TargetFor(r);
            if (target is not null)
            {
                r.Balls--;
                var (x, y) = r.At;
                _balls.Add(new ThrownBall(r.Id, target.Id, x, y));
                Events.Add($"rider {r.Id} throws at rider {target.Id}");
            }
        }
    }

    private void Timers(RoyaleRider r)
    {
        if (r.DivingFrames > 0) r.DivingFrames--;
        if (r.RammingFrames > 0) r.RammingFrames--;
        if (r.RamCooldown > 0) r.RamCooldown--;
        r.HitFrames++;
        if (r.SlowFrames > 0)
        {
            r.SlowFrames--;
            r.Boat.Velocity = r.Boat.Velocity.Times(Settings.SlowDrag);
        }
    }

    /// <summary>
    /// The rider a throw would go to: the nearest other rider in range, in front of the thrower (within 60 degrees of its
    /// heading) and in clear view, with no land between; none if there's nobody.
    /// </summary>
    public RoyaleRider? TargetFor(RoyaleRider r)
    {
        var (x, y) = r.At;
        var (fx, fy) = Forward(r.Boat);
        RoyaleRider? best = null;
        float bestDistance = Settings.ThrowRange;
        foreach (var o in _riders)
        {
            if (o == r || o.IsOut) continue;
            var (ox, oy) = o.At;
            float dx = ox - x, dy = oy - y, d = MathF.Sqrt(dx * dx + dy * dy);
            if (d >= bestDistance || d < 1 || (dx * fx + dy * fy) / d < 0.5f || !InView(x, y, ox, oy)) continue;
            (best, bestDistance) = (o, d);
        }
        return best;
    }

    /// <summary>No wall between two points, checked every 4 pixels.</summary>
    public bool InView(float x0, float y0, float x1, float y1)
    {
        float d = MathF.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        int steps = Math.Max(1, (int)(d / 4));
        for (int i = 1; i < steps; i++)
        {
            float t = (float)i / steps;
            if (_isWall((int)(x0 + (x1 - x0) * t), (int)(y0 + (y1 - y0) * t))) return false;
        }
        return true;
    }

    private void MoveCircle()
    {
        if (Stage >= Settings.Stages.Count) return;
        var stage = Settings.Stages[Stage];
        if (FramesToMove > 0)
        {
            FramesToMove--;
            return;
        }
        if (_moved == 0) _from = Circle;
        _moved++;
        float t = Math.Min(1f, (float)_moved / stage.MoveFrames);
        Circle = (Lerp(_from.X, NextCircle.X, t), Lerp(_from.Y, NextCircle.Y, t), Lerp(_from.Radius, NextCircle.Radius, t));
        if (_moved < stage.MoveFrames) return;
        _moved = 0;
        Stage++;
        if (Stage < Settings.Stages.Count)
        {
            NextCircle = NextInside(Circle, Settings.Stages[Stage].Radius);
            FramesToMove = Settings.Stages[Stage].WaitFrames;
        }
    }

    private (float X, float Y, float Radius) _from;
    private int _moved;

    /// <summary>Health lost each second outside the circle, now.</summary>
    public int StormDamage => Settings.Stages[Math.Min(Stage, Settings.Stages.Count - 1)].DamagePerSecond;

    public bool IsOutside(RoyaleRider r)
    {
        var (x, y) = r.At;
        float dx = x - Circle.X, dy = y - Circle.Y;
        return dx * dx + dy * dy > Circle.Radius * Circle.Radius;
    }

    private void Storm()
    {
        foreach (var r in _riders)
        {
            if (!r.IsOut && IsOutside(r)) r.Health -= StormDamage / 60f;
        }
    }

    // Riders at no health are out, last place first; an elimination gives the last rider to hit them some health back. If
    // every rider still in falls on the same frame, they're joint winners: all of them take first place.
    private void Finish()
    {
        var falling = _riders.Where(r => !r.IsOut && r.Health <= 0).ToList();
        int left = RidersLeft;
        if (falling.Count > 0 && falling.Count == left)
        {
            foreach (var r in falling)
            {
                (r.IsOut, r.Health, r.Place) = (true, 0, 1);
                Events.Add($"rider {r.Id} ties for first");
            }
            return;
        }
        foreach (var r in falling)
        {
            r.IsOut = true;
            r.Health = 0;
            r.Place = left--;
            Events.Add($"rider {r.Id} is out, place {r.Place}");
            if (r.LastHitBy >= 0 && Frame - r.LastHitFrame <= Settings.EliminationWindowFrames)
            {
                var by = _riders[r.LastHitBy];
                if (!by.IsOut)
                {
                    by.Health = Math.Min(Settings.Health, by.Health + Settings.EliminationHealth);
                    Events.Add($"rider {by.Id} eliminates rider {r.Id}");
                }
            }
        }
        if (RidersLeft == 1)
        {
            var winner = _riders.First(r => !r.IsOut);
            if (winner.Place == 0)
            {
                winner.Place = 1;
                Events.Add($"rider {winner.Id} wins");
            }
        }
    }
}
