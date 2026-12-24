// The battle royale: riders on the race's handling (BoatRace) inside a circle that never stops: it drifts from one part of the
// sea to another, over land that a ramp jumps, and shrinks. Outside it a rider
// loses health; at none they're out, and the last rider left wins. Riders bump each other, ram, dive under for a moment,
// throw Poké Balls that home in on a rider in clear view and throw Electrode, which flies a short way and then floats as a
// trap, slowing and shocking the first rider it hits or who hits it. A round starts with a countdown, the riders waiting
// in the middle of the circle facing out. Dives, Poké Balls, Electrode and boosts are all
// picked up on the sea. Pickups, Poké Balls and dives are the shared items (Items.cs); the rules here are the battle
// royale's own.
//
// Everything here is in the race's pixels (8 to a block) on the race's own course, and frames are the game's (60 a second).
// BoatRace runs each rider's boat unchanged. The round moves boats and changes their velocity, turns a ramming rider towards
// the rider they're ramming, holds back the brake while a rider dives, moves a boat in place of it off a ramp, and gives boosts
// through AddBoost and BoostFree.

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// One round: the circle, the riders and everything on the sea (the circle's way is in Royale.Circle.cs, the hits in Royale.Hits.cs).
/// </summary>
internal sealed partial class Royale
{
    // Buttons beyond BoatRace's, each on a controller button of its own (the viewer's test reads them by position)
    public const ushort KeyRam = 0x100, KeyDive = 0x200, KeyThrow = 0x400, KeyElectrode = 0x800;

    // Two riders touch closer than this; Electrode is hit closer than this
    private const float RiderReach = 10, ElectrodeReach = 12;

    private readonly Func<int, int, bool> _isWall;
    private readonly Random _random;
    private readonly Func<int, int, bool> _isOffCourse;
    private readonly IReadOnlyList<Ramp> _ramps;
    private readonly int[] _sunk;
    private readonly List<RoyaleRider> _riders = [];
    private readonly Items<RoyaleRider> _items;
    private readonly List<Pickup> _pickups;
    private readonly List<ThrownElectrode> _electrodes = [];
    private ushort[] _held = [];

    /// <summary>
    /// A round on a course: <paramref name="isWall"/> answers whether a pixel of it is a wall, as BoatRace's does, and
    /// <paramref name="ramps"/> are its ramps. The circle's middle keeps to where <paramref name="isOffCourse"/> is false, so that it
    /// stays among the islands and out of the open sea; left out, it is the same as the walls.
    /// </summary>
    public Royale(Func<int, int, bool> isWall, RoyaleSettings settings, int seed, IReadOnlyList<Ramp>? ramps = null,
        Func<int, int, bool>? isOffCourse = null)
    {
        _isWall = isWall;
        _isOffCourse = isOffCourse ?? isWall;
        _ramps = ramps ?? [];
        _sunk = new int[_ramps.Count];
        Settings = settings;
        _random = new Random(seed);
        _items = new Items<RoyaleRider>(isWall, settings.ItemRules, Events);
        _pickups = _items.Pickups;
    }

    public RoyaleSettings Settings { get; }
    public IReadOnlyList<RoyaleRider> Riders => _riders;
    public IReadOnlyList<Pickup> Pickups => _pickups;
    public IReadOnlyList<ThrownElectrode> Electrodes => _electrodes;
    public IReadOnlyList<ThrownBall> Balls => _items.Balls;

    public IReadOnlyList<Ramp> Ramps => _ramps;

    // For the stand-ins: the ways to where the circle is going, found once a stage
    private (int Stage, SeaRoutes Ways)? _routes;

    /// <summary>The ways to where the circle is drifting, over the water and the ramps.</summary>
    public SeaRoutes Routes
    {
        get
        {
            if (_routes?.Stage != Stage) _routes = (Stage, new SeaRoutes(_isWall, _ramps, NextCircle.X, NextCircle.Y));
            return _routes.Value.Ways;
        }
    }

    /// <summary>Frames until a ramp comes up again, or 0 while it is up.</summary>
    public int SunkFrames(int ramp) => _sunk[ramp];

    public int Frame { get; private set; }
    public int Stage { get; private set; }

    /// <summary>Frames of the countdown still to run; nothing moves until it reaches 0.</summary>
    public int Countdown { get; private set; }

    public int RidersLeft => _riders.Count(r => !r.IsOut);
    public bool IsOver => RidersLeft <= 1;

    /// <summary>Takes a rider out of the round. One still in it gets no place; one already out keeps theirs.</summary>
    public void Leave(int rider)
    {
        _riders[rider].IsOut = true;
        CrownLast();
    }

    /// <summary>Things that happened this frame, for the log and the view.</summary>
    public List<string> Events { get; } = [];

    /// <summary>
    /// Starts a round of <paramref name="riders"/> riders in a circle at a random open spot of the sea inside the given area
    /// (pixels). Riders wait in rings round the circle's middle, facing out, until the countdown ends.
    /// </summary>
    public void Start(int riders, (int X0, int Y0, int X1, int Y1) area)
    {
        _riders.Clear();
        _items.Clear();
        _electrodes.Clear();
        Array.Clear(_sunk);
        _routes = null;
        _area = area;
        (Frame, Stage, _moved, Countdown) = (0, 0, 0, Settings.CountdownFrames);
        // The middle: open water among the islands with room for every rider's starting place, and a ramp or two to leave by, when one
        // can be found
        var centre = OpenSpot(area, 24);
        for (int tries = 0; tries < 3000; tries++)
        {
            Circle = (centre.X, centre.Y, Settings.StartRadius);
            int near = _ramps.Count(r => Distance(r.X, r.Y, centre.X, centre.Y) < Settings.StartRadius * 0.8f);
            if (!_isOffCourse((int)centre.X, (int)centre.Y) && near >= Math.Min(2, _ramps.Count)
                && Enumerable.Range(0, riders).All(i => MiddleSpot(i) is var (x, y) && Open((int)x, (int)y, 10))) break;
            centre = OpenSpot(area, 24);
        }
        Circle = (centre.X, centre.Y, Settings.StartRadius);
        (_from, _last) = (Circle, (Circle.X, Circle.Y));
        NextCircle = Drift(Circle, Settings.Stages[0]);
        for (int i = 0; i < riders; i++)
        {
            var at = StartSpot(i, riders);
            var boat = new BoatRace(_isWall);
            int degrees = Degrees(at.X - Circle.X, at.Y - Circle.Y);
            boat.Reset(at.X, at.Y, degrees);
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
        Stagger();
        _held = new ushort[riders];
    }

    /// <summary>One frame, with each rider's keys (BoatRace's keys and KeyRam, KeyDive, KeyThrow, KeyElectrode).</summary>
    public void Step(IReadOnlyList<ushort> keys)
    {
        Events.Clear();
        if (Countdown > 0)
        {
            // A ram, dive or throw held through the countdown doesn't fire at GO
            Countdown--;
            for (int i = 0; i < _held.Length; i++) _held[i] = keys[i];
            return;
        }
        Frame++;
        MoveCircle();
        for (int i = 0; i < _sunk.Length; i++) _sunk[i] = Math.Max(0, _sunk[i] - 1);
        foreach (var r in _riders)
        {
            r.ThrewNow = r.LandedNow = false;
            if (r.IsOut) continue;
            ushort k = keys[r.Id];
            ushort pressed = (ushort)(k & ~_held[r.Id]);
            _held[r.Id] = k;
            if (r.Jump is not null)
            {
                Fly(r);
                continue;
            }
            Actions(r, pressed);
            if (r.IsRamming) Charge(r);
            var from = r.Boat.Ship;
            r.Boat.Step(r.IsDiving ? (ushort)(k & (BoatRace.SteerKeys | BoatRace.KeyA)) : k);
            StopAtLand(r.Boat, from);
            Timers(r);
            TakeRamp(r);
        }
        Bumps();
        PickUp();
        Restock();
        HitElectrodes();
        MoveBalls();
        Storm();
        Finish();
    }

    // BoatRace looks for land only where a boat ends up, and a hard shove takes it farther in a frame than a strip of land is
    // wide. On land between, it stops short and bounces off, as BoatRace does
    private void StopAtLand(BoatRace boat, Vec from)
    {
        float dx = (boat.Ship.X - from.X) / 256f, dy = (boat.Ship.Z - from.Z) / 256f;
        int steps = (int)(MathF.Sqrt(dx * dx + dy * dy) / 2);
        if (steps < 2) return;
        var open = from;
        for (int i = 1; i < steps; i++)
        {
            var at = from + new Vec((boat.Ship.X - from.X) * i / steps, 0, (boat.Ship.Z - from.Z) * i / steps);
            if (_isWall(at.X >> 8, at.Z >> 8))
            {
                boat.PreRotateCamera += open - boat.Ship;
                boat.Ship = open;
                boat.Velocity = (-boat.Velocity).Times(BoatRace.Bounce);
                return;
            }

            open = at;
        }
    }

    // A rider in the air: their waits run on, and nothing they press counts
    private void Fly(RoyaleRider r)
    {
        Timers(r);
        if (r.Jump?.Step(r.Boat) != false) return;
        (r.Jump, r.LandedNow) = (null, true);
        // Away from whoever was behind
        r.Boat.BoostFree();
        Events.Add($"rider {r.Id} lands");
    }

    // A diver passes under a ramp. A ram up one ends: there's nobody to hit in the air
    private void TakeRamp(RoyaleRider r)
    {
        if (r.IsDiving || r.Boat.SpinFrames > 0) return;
        foreach (var (i, ramp) in _ramps.Index())
        {
            if (_sunk[i] > 0 || !ramp.Takes(r.Boat)) continue;
            _sunk[i] = Settings.RampSinkFrames;
            (r.Jump, r.RammingFrames) = (new Jump(ramp, r.Boat), 0);
            Events.Add($"rider {r.Id} takes a ramp");
            return;
        }
    }

    private void Actions(RoyaleRider r, ushort pressed)
    {
        if ((pressed & KeyRam) != 0 && r.RamCooldown == 0 && !r.IsDiving && r.SlowFrames == 0 && r.Boat.SpinFrames == 0)
        {
            // A charge (Charge) at the rider a throw would go to, or straight ahead if there's nobody
            r.RammingFrames = Settings.RamFrames;
            r.RamCooldown = Settings.RamCooldownFrames;
            r.RamTarget = TargetFor(r)?.Id ?? -1;
            Events.Add(r.RamTarget >= 0 ? $"rider {r.Id} rams at rider {r.RamTarget}" : $"rider {r.Id} rams");
        }
        if ((pressed & KeyDive) != 0 && _items.Dive(r)) r.RammingFrames = 0;
        if ((pressed & KeyElectrode) != 0 && r.Electrodes > 0 && !r.IsDiving)
        {
            // It leaves from just ahead of the thrower, so it's seen leaving in front of them
            r.Electrodes--;
            r.ThrewNow = true;
            var (x, y) = r.At;
            var (fx, fy) = Forward(r.Boat);
            // Thrown against a shore, it starts from the thrower instead, so it never lands where no one can reach it
            var (ex, ey) = _isWall((int)(x + fx * 12), (int)(y + fy * 12)) ? (x, y) : (x + fx * 12, y + fy * 12);
            _electrodes.Add(new ThrownElectrode(r.Id, ex, ey, fx, fy));
            if (_electrodes.Count > Settings.MostElectrodes) _electrodes.RemoveAt(0);
            Events.Add($"rider {r.Id} throws Electrode");
        }
        if ((pressed & KeyThrow) != 0) r.ThrewNow |= _items.Throw(r, _riders, straight: false);
    }

    // A ram turns the rider towards their target (if they had one and it's still in and above water), up to RamTurn degrees
    // a frame, and holds them at RamSpeed or more along their heading, past the boat's own top speed, until it ends, it
    // hits, or the rider is slowed or spun out
    private void Charge(RoyaleRider r)
    {
        // A rider slowed by Electrode or spun out stops charging
        if (r.SlowFrames > 0 || r.Boat.SpinFrames > 0)
        {
            r.RammingFrames = 0;
            return;
        }
        var target = r.RamTarget >= 0 ? _riders[r.RamTarget] : null;
        if (target is { IsOut: false, IsOutOfReach: false })
        {
            var (x, y) = r.At;
            var (tx, ty) = target.At;
            int turn = ((Degrees(tx - x, ty - y) - r.Boat.CameraDegrees) % 360 + 540) % 360 - 180;
            r.Boat.CameraDegrees = (r.Boat.CameraDegrees + Math.Clamp(turn, -Settings.RamTurn, Settings.RamTurn) + 360) % 360;
        }
        var (fx, fy) = Forward(r.Boat);
        float along = (r.Boat.Velocity.X * fx + r.Boat.Velocity.Z * fy) / 256f;
        if (along < Settings.RamSpeed) Nudge(r, fx * (Settings.RamSpeed - along), fy * (Settings.RamSpeed - along));
    }

    // The heading (BoatRace's degrees, 0 facing up the map, clockwise) of a direction on the map
    private static int Degrees(float dx, float dy) => (int)Math.Round(Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;

    // Rings round the circle's middle, 20 pixels apart: 6 riders on the first ring, 12 on the second, 18 on the third, ...
    private (float X, float Y) MiddleSpot(int i)
    {
        int ring = 1, first = 0;
        while (i >= first + ring * 6) (first, ring) = (first + ring * 6, ring + 1);
        double a = (i - first) * Math.PI * 2 / (ring * 6) + ring * 0.5;
        return (Circle.X + (float)(Math.Cos(a) * ring * 20), Circle.Y + (float)(Math.Sin(a) * ring * 20));
    }

    // A rider's place in the rings, or, with a ramp or land too near, a free one by the middle and out of reach of everyone else's. In whole
    // pixels, as a boat is placed
    private (int X, int Y) StartSpot(int i, int riders)
    {
        var (x, y) = MiddleSpot(i);
        for (int tries = 0; tries < 200 && !IsFree((int)x, (int)y, 8); tries++)
        {
            var (nearX, nearY) = SpotInCircle(Circle, 0.3f, 1);
            if (IsApart(nearX, nearY)) (x, y) = (nearX, nearY);
        }
        return ((int)x, (int)y);

        bool IsApart(float atX, float atY) => Enumerable.Range(0, riders).Select(MiddleSpot).Concat(_riders.Select(r => r.At))
            .All(other => Distance(atX, atY, other.X, other.Y) >= RiderReach * 1.5f);
    }

    // Pickups come and go: one shows for PickupShowFrames, then goes, and one gone (taken or timed out) comes back after
    // PickupReturnFrames at a random spot inside the circle as it is then. One left outside the circle as it moves goes at
    // once. Once the circle is smaller than PickupMinRadius, nothing comes back. Age counts the frames in the pickup's present
    // state.
    private void Restock()
    {
        foreach (var p in _pickups)
        {
            p.Age++;
            if (!p.Taken)
            {
                bool outside = (p.X - Circle.X) * (p.X - Circle.X) + (p.Y - Circle.Y) * (p.Y - Circle.Y) > Circle.Radius * Circle.Radius;
                if (outside || p.Age >= Settings.PickupShowFrames) (p.Taken, p.Age) = (true, 0);
            }
            else if (p.Age >= Settings.PickupReturnFrames && Circle.Radius >= Settings.PickupMinRadius)
            {
                (p.X, p.Y) = SpotInCircle(Circle, 0.9f, 1);
                (p.Taken, p.Age) = (false, 0);
            }
        }
    }

    // Spreads the pickups' timers so they don't all come and go together: half start showing, part way through, and half
    // start gone, part way to coming back
    private void Stagger()
    {
        foreach (var (i, p) in _pickups.Index())
        {
            p.Taken = i % 2 == 1;
            p.Age = _random.Next(p.Taken ? Settings.PickupReturnFrames : Settings.PickupShowFrames);
        }
    }

    private void Timers(RoyaleRider r)
    {
        _items.Tick(r);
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
    /// heading), in clear view with no land between, and neither diving nor in the air; none if there's nobody.
    /// </summary>
    public RoyaleRider? TargetFor(RoyaleRider r) => _items.TargetFor(r, _riders);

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
        CrownLast();
    }

    private void CrownLast()
    {
        if (RidersLeft != 1) return;
        var winner = _riders.First(r => !r.IsOut);
        if (winner.Place != 0) return;
        winner.Place = 1;
        Events.Add($"rider {winner.Id} wins");
    }
}
