// The race's items, on the shared ones (Items.cs): Poké Balls and dives float in the middle of the rings, a few at a time,
// each in a ring picked at random. One stays a while, then sinks and comes up in another ring; one taken comes back in
// another ring after a wait. R throws a ball at the nearest racer ahead in clear view, or straight ahead if there's no
// one; a hit slows the racer, and three quick hits spin them out (BoatRace.Hit). L dives: under, a racer can't be aimed at
// or hit, and slows a little.
//
// Everything is in the race's pixels (8 to a block), and frames are the game's (60 a second).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>The race's item numbers. Each one could become a server owner setting; these are the defaults.</summary>
internal sealed record RaceItemSettings
{
    public int BallsOnCourse { get; init; } = 3;
    public int DivesOnCourse { get; init; } = 2;

    /// <summary>How long a pickup floats in its ring before it moves to another, and how long a taken one takes to come back.</summary>
    public int PickupLifeFrames { get; init; } = 20 * 60;
    public int ComeBackFrames { get; init; } = 10 * 60;

    public ItemRules Rules { get; init; } = new(DivesHeld: 2, BallsHeld: 3, DiveFrames: 60, DiveDrag: 253, ThrowRange: 160,
        BallSpeed: 3.5f, BallLifeFrames: 4 * 60);
}

/// <summary>The race's racers' items: what floats in the rings, what each racer holds, and the balls in the air.</summary>
internal sealed class RaceItems
{
    // Buttons beyond BoatRace's, as the battle royale has them
    public const ushort KeyDive = 0x200, KeyThrow = 0x400;

    private readonly IReadOnlyList<(float X, float Y)> _rings;
    private readonly Random _random;
    private readonly List<ItemRider> _riders = [];
    private readonly Items<ItemRider> _items;
    private readonly Dictionary<Pickup, int> _ringOf = [];
    private readonly Dictionary<Pickup, int> _away = [];
    private readonly Dictionary<Pickup, int> _last = [];
    private ushort[] _held = [];

    /// <summary>
    /// Items on a course whose walls <paramref name="isWall"/> gives (as BoatRace's), with the rings' middles in
    /// <paramref name="rings"/> (pixels, in order).
    /// </summary>
    public RaceItems(Func<int, int, bool> isWall, IReadOnlyList<(float X, float Y)> rings, RaceItemSettings settings, int seed)
    {
        _rings = rings;
        Settings = settings;
        _random = new Random(seed);
        _items = new Items<ItemRider>(isWall, settings.Rules, Events);
    }

    public RaceItemSettings Settings { get; }
    public IReadOnlyList<ItemRider> Riders => _riders;
    public IReadOnlyList<Pickup> Pickups => _items.Pickups;
    public IReadOnlyList<ThrownBall> Balls => _items.Balls;

    /// <summary>Things that happened this frame, for the log and the view.</summary>
    public List<string> Events { get; } = [];

    /// <summary>The racers a ball hit this frame.</summary>
    public HashSet<int> HitNow { get; } = [];

    /// <summary>The ring a pickup floats in.</summary>
    public int RingOf(Pickup pickup) => _ringOf[pickup];

    /// <summary>Adds a racer on <paramref name="boat"/>; their id is their place in <see cref="Riders"/>.</summary>
    public ItemRider Add(BoatRace boat)
    {
        var r = new ItemRider(_riders.Count, boat);
        _riders.Add(r);
        _held = new ushort[_riders.Count];
        return r;
    }

    /// <summary>Clears everything held and thrown, and floats the pickups in new rings.</summary>
    public void Start()
    {
        _items.Clear();
        _ringOf.Clear();
        _away.Clear();
        _last.Clear();
        foreach (var r in _riders) (r.Dives, r.Balls, r.DivingFrames) = (0, 0, 0);
        Array.Clear(_held);
        if (_rings.Count == 0) return;
        for (int i = 0; i < Settings.BallsOnCourse; i++) Float(new Pickup(PickupKind.Ball, 0, 0));
        for (int i = 0; i < Settings.DivesOnCourse; i++) Float(new Pickup(PickupKind.Dive, 0, 0));
    }

    /// <summary>
    /// A ring with no pickup in it now and not <paramref name="left"/> (the ring a pickup just left), picked at random; any
    /// ring if every one is taken.
    /// </summary>
    private int FreeRing(int left)
    {
        var used = _ringOf.Values.ToHashSet();
        if (left >= 0) used.Add(left);
        if (used.Count >= _rings.Count) return _random.Next(_rings.Count);
        int ring;
        do ring = _random.Next(_rings.Count);
        while (used.Contains(ring));
        return ring;
    }

    // Floats a pickup in a free ring other than the one it was last in, newly come up
    private void Float(Pickup p)
    {
        if (!_items.Pickups.Contains(p)) _items.Pickups.Add(p);
        int last = _last.GetValueOrDefault(p, -1);
        _ringOf.Remove(p);
        int ring = FreeRing(last);
        _last[p] = ring;
        _ringOf[p] = ring;
        (p.X, p.Y) = _rings[ring];
        (p.Taken, p.Age, p.Life) = (false, 0, Settings.PickupLifeFrames);
    }

    /// <summary>One frame, with each racer's keys (BoatRace's keys and KeyDive, KeyThrow). Call after each BoatRace.Step.</summary>
    public void Step(IReadOnlyList<ushort> keys)
    {
        Events.Clear();
        HitNow.Clear();
        foreach (var r in _riders)
        {
            ushort k = keys[r.Id];
            ushort pressed = (ushort)(k & ~_held[r.Id]);
            _held[r.Id] = k;
            // Spinning out, a racer can't throw or dive
            if (r.Boat.SpinFrames == 0 && (pressed & KeyDive) != 0) _items.Dive(r);
            if (r.Boat.SpinFrames == 0 && (pressed & KeyThrow) != 0) _items.Throw(r, _riders, straight: true);
            _items.Tick(r);
        }
        foreach (var (_, p) in _items.PickUp(_riders))
        {
            _ringOf.Remove(p);
            _away[p] = Settings.ComeBackFrames;
        }
        // A ball reaching a racer who can't be hit (spinning out, or just after) is used up without a hit
        _items.MoveBalls(_riders, (r, _, _, _) =>
        {
            if (!r.Boat.CanBeHit) return false;
            r.Boat.Hit();
            HitNow.Add(r.Id);
            return true;
        });
        foreach (var p in _items.Pickups)
        {
            if (p.Taken)
            {
                if (--_away[p] <= 0)
                {
                    _away.Remove(p);
                    Float(p);
                }
                continue;
            }
            if (++p.Age >= p.Life) Float(p);
        }
    }

    /// <summary>Floats a pickup in ring <paramref name="ring"/>, newly come up (for tests that need one in view).</summary>
    public void FloatIn(Pickup p, int ring)
    {
        _away.Remove(p);
        _ringOf[p] = ring;
        _last[p] = ring;
        (p.X, p.Y) = _rings[ring];
        (p.Taken, p.Age, p.Life) = (false, 0, Settings.PickupLifeFrames);
    }

    /// <summary>A hit on a racer, as a ball's (for tests).</summary>
    public void Hit(ItemRider r)
    {
        if (!r.Boat.CanBeHit) return;
        r.Boat.Hit();
        HitNow.Add(r.Id);
    }

    /// <summary>The racer a throw would go to now, or none.</summary>
    public ItemRider? TargetFor(ItemRider r) => _items.TargetFor(r, _riders);
}
