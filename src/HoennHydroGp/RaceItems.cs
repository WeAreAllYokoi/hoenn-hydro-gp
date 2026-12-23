// The race's items, on the shared ones (Items.cs): Poké Balls and dives float three across in certain rings, always the same ones
// (RaceCourse.ItemSpots). One taken comes back in its place a few seconds later, as either. A racer far behind the first gets two for
// one. R throws a ball at the nearest racer ahead in clear view, or straight ahead if there's no one; a hit slows the racer, and three
// quick hits spin them out (BoatRace.Hit). L dives: under, a racer can't be aimed at or hit, and slows a little.
//
// Everything is in the race's pixels (8 to a block), and frames are the game's (60 a second).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>The race's item numbers. Each one could become a server owner setting; these are the defaults.</summary>
internal sealed record RaceItemSettings
{
    /// <summary>How many of ten items are Poké Balls. The others are dives.</summary>
    public int BallsInTen { get; init; } = 6;

    /// <summary>How long a taken item takes to come back.</summary>
    public int ComeBackFrames { get; init; } = 4 * 60;

    public ItemRules Rules { get; init; } = new(DivesHeld: 2, BallsHeld: 3, DiveFrames: 60, DiveDrag: 253, ThrowRange: 160,
        BallSpeed: 5, BallLifeFrames: 4 * 60);
}

/// <summary>The race's racers' items: what floats in the rings, what each racer holds, and the balls in the air.</summary>
internal sealed class RaceItems
{
    // Buttons beyond BoatRace's, as the battle royale has them
    public const ushort KeyDive = 0x200, KeyThrow = 0x400;

    // A racer this far from the item they took is through its ring: past reaching the one at its other end
    private const float Through = 34;

    private readonly IReadOnlyList<ItemSpot> _spots;
    private readonly Random _random;
    private readonly List<ItemRider> _riders = [];
    private readonly Items<ItemRider> _items;
    private readonly Dictionary<Pickup, ItemSpot> _spotOf = [];
    private readonly List<(ItemSpot Spot, int Frames)> _away = [];
    private ushort[] _held = [];

    // The item each racer took in the ring they are still in
    private ItemSpot?[] _took = [];

    /// <summary>Items at <paramref name="spots"/>, on a course whose walls <paramref name="isWall"/> gives (as BoatRace's).</summary>
    public RaceItems(Func<int, int, bool> isWall, IReadOnlyList<ItemSpot> spots, RaceItemSettings settings, int seed)
    {
        _spots = spots;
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

    /// <summary>The racers who threw a ball this frame.</summary>
    public HashSet<int> ThrewNow { get; } = [];

    /// <summary>The racers a ball hit this frame.</summary>
    public HashSet<int> HitNow { get; } = [];

    /// <summary>Where a pickup floats.</summary>
    public ItemSpot SpotOf(Pickup pickup) => _spotOf[pickup];

    /// <summary>Adds a racer on <paramref name="boat"/>; their id is their place in <see cref="Riders"/>.</summary>
    public ItemRider Add(BoatRace boat)
    {
        var r = new ItemRider(_riders.Count, boat);
        _riders.Add(r);
        _held = new ushort[_riders.Count];
        _took = new ItemSpot?[_riders.Count];
        return r;
    }

    /// <summary>Clears everything held and thrown, and floats an item at every spot.</summary>
    public void Start()
    {
        _items.Clear();
        _spotOf.Clear();
        _away.Clear();
        foreach (var r in _riders) (r.Dives, r.Balls, r.DivingFrames) = (0, 0, 0);
        Array.Clear(_held);
        Array.Clear(_took);
        foreach (var spot in _spots)
        {
            Float(spot);
        }
    }

    // One item each time through a ring, the first the boat reaches: they are close enough together to touch two
    private bool MayTake(int racer, ItemSpot spot)
    {
        if (_took[racer] is not null)
        {
            return false;
        }

        _took[racer] = spot;
        return true;
    }

    private void Float(ItemSpot spot)
    {
        var pickup = new Pickup(_random.Next(10) < Settings.BallsInTen ? PickupKind.Ball : PickupKind.Dive, spot.X, spot.Y);
        _items.Pickups.Add(pickup);
        _spotOf[pickup] = spot;
    }

    /// <summary>One frame, with each racer's keys (BoatRace's keys and KeyDive, KeyThrow). Call after each BoatRace.Step.</summary>
    /// <param name="isFarBehind">Whether a racer is so far behind that they get two items for one.</param>
    public void Step(IReadOnlyList<ushort> keys, Func<ItemRider, bool> isFarBehind)
    {
        Events.Clear();
        HitNow.Clear();
        ThrewNow.Clear();
        foreach (var r in _riders)
        {
            ushort k = keys[r.Id];
            ushort pressed = (ushort)(k & ~_held[r.Id]);
            _held[r.Id] = k;
            // Spinning out, a racer can't throw or dive
            if (r.Boat.SpinFrames == 0 && (pressed & KeyDive) != 0) _items.Dive(r);
            if (r.Boat.SpinFrames == 0 && (pressed & KeyThrow) != 0 && _items.Throw(r, _riders, straight: true)) ThrewNow.Add(r.Id);
            _items.Tick(r);
            if (_took[r.Id] is { } took && r.At is var (x, y) && (x - took.X) * (x - took.X) + (y - took.Y) * (y - took.Y) > Through * Through)
            {
                _took[r.Id] = null;
            }
        }
        foreach (var (rider, pickup) in _items.PickUp(_riders, may: (rider, pickup) => _items.HasRoom(rider, pickup.Kind) && MayTake(rider.Id, _spotOf[pickup])))
        {
            _items.Pickups.Remove(pickup);
            _spotOf.Remove(pickup, out var spot);
            _away.Add((spot, Settings.ComeBackFrames));
            if (isFarBehind(rider))
            {
                _items.Give(rider, pickup.Kind);
            }
        }

        // A ball reaching a racer who can't be hit (spinning out, or just after) is used up without a hit
        _items.MoveBalls(_riders, (r, _, _, _) =>
        {
            if (!r.Boat.CanBeHit) return false;
            r.Boat.Hit();
            HitNow.Add(r.Id);
            return true;
        });
        foreach (var (spot, _) in _away.Where(away => away.Frames <= 1).ToList())
        {
            Float(spot);
        }

        _away.RemoveAll(away => away.Frames <= 1);
        foreach (ref var away in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_away))
        {
            away.Frames--;
        }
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
