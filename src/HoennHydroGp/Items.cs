// Items, shared by the race and the battle royale: things floating on the water to pick up, Poké Balls thrown at other
// racers, and dives. Each mode keeps its own rules on top: what a ball does when it hits, where pickups float, and anything
// it adds (the battle royale's Electrode).
//
// Everything is in the race's pixels (8 to a block), and frames are the game's (60 a second).

namespace EmeraldExpansion.Mods.WaterRace;

internal enum PickupKind
{
    Dive,
    Ball,
    Electrode,
    Boost,
}

/// <summary>Something floating on the water, taken by driving through it.</summary>
internal sealed class Pickup(PickupKind kind, float x, float y)
{
    public PickupKind Kind { get; } = kind;
    public float X { get; set; } = x;
    public float Y { get; set; } = y;
    public bool Taken { get; set; }

    /// <summary>Frames it has floated, or been gone, for the battle royale, whose pickups come and go.</summary>
    public int Age { get; set; }
}

/// <summary>A racer or rider, as the items see them: their boat and what they hold.</summary>
internal class ItemRider(int id, BoatRace boat)
{
    public int Id { get; } = id;
    public BoatRace Boat { get; } = boat;
    public int Dives, Balls, DivingFrames;
    public bool IsOut;

    public bool IsDiving => DivingFrames > 0;

    /// <summary>The jump they are in, off a ramp (Ramps.cs), or null on the water.</summary>
    public Jump? Jump;

    /// <summary>Under the water or in the air: nothing on the water reaches them, nor they it.</summary>
    public bool IsOutOfReach => IsDiving || Jump is not null;

    /// <summary>Where the boat is, in pixels.</summary>
    public (float X, float Y) At => (Boat.Ship.X / 256f, Boat.Ship.Z / 256f);

    /// <summary>The heading as a unit vector in pixels: BoatRace's forward is (0, 0, -1) turned by -CameraDegrees.</summary>
    public (float X, float Y) Forward => Items.Forward(Boat);
}

/// <summary>
/// A thrown Poké Ball: homing in on <see cref="Target"/>, or, with no target (-1), flying straight on along
/// (<see cref="Dx"/>, <see cref="Dy"/>).
/// </summary>
internal sealed class ThrownBall(int thrower, int target, float x, float y, float dx = 0, float dy = 0)
{
    public int Thrower { get; } = thrower;
    public int Target { get; } = target;
    public float X = x, Y = y;
    public readonly float Dx = dx, Dy = dy;
    public int Frames;
    public bool Done;
}

/// <summary>A mode's numbers for the shared items.</summary>
/// <param name="DivesHeld">Dives a rider holds at most.</param>
/// <param name="BallsHeld">Poké Balls a rider holds at most.</param>
/// <param name="DiveFrames">How long a dive keeps a rider under.</param>
/// <param name="DiveDrag">Speed a diver keeps each frame, out of 256 (256: no slowing).</param>
/// <param name="ThrowRange">How far a throw looks for a target, in pixels.</param>
/// <param name="BallSpeed">A thrown ball's speed in pixels a frame (boats top out at about 2.6, and at 4 with a boost).</param>
/// <param name="BallLifeFrames">How long a thrown ball flies before it drops.</param>
internal readonly record struct ItemRules(int DivesHeld, int BallsHeld, int DiveFrames, int DiveDrag, int ThrowRange, float BallSpeed,
    int BallLifeFrames);

/// <summary>The pickups on the water and the balls in the air, for riders of type <typeparamref name="T"/>.</summary>
internal sealed class Items<T>(Func<int, int, bool> isWall, ItemRules rules, List<string> events) where T : ItemRider
{
    // A pickup is taken, and a ball hits, closer than this
    public const float PickupReach = 10, BallReach = 8;

    private readonly List<Pickup> _pickups = [];
    private readonly List<ThrownBall> _balls = [];

    public ItemRules Rules { get; } = rules;
    public List<Pickup> Pickups => _pickups;
    public IReadOnlyList<ThrownBall> Balls => _balls;

    public void Clear()
    {
        _pickups.Clear();
        _balls.Clear();
    }

    /// <summary>Puts the rider under for <see cref="ItemRules.DiveFrames"/> if they hold a dive and are on the water.</summary>
    public bool Dive(T r)
    {
        if (r.Dives == 0 || r.IsOutOfReach) return false;
        r.Dives--;
        r.DivingFrames = Rules.DiveFrames;
        events.Add($"rider {r.Id} dives");
        return true;
    }

    /// <summary>
    /// Throws a Poké Ball if the rider holds one and is on the water: at <see cref="TargetFor"/>'s rider, or, with no one to
    /// throw at, straight ahead when <paramref name="straight"/> (otherwise nothing is thrown).
    /// </summary>
    public bool Throw(T r, IReadOnlyList<T> riders, bool straight)
    {
        if (r.Balls == 0 || r.IsOutOfReach) return false;
        var target = TargetFor(r, riders);
        var (x, y) = r.At;
        if (target is not null)
        {
            _balls.Add(new ThrownBall(r.Id, target.Id, x, y));
            events.Add($"rider {r.Id} throws at rider {target.Id}");
        }
        else if (straight)
        {
            var (fx, fy) = r.Forward;
            _balls.Add(new ThrownBall(r.Id, -1, x, y, fx, fy));
            events.Add($"rider {r.Id} throws straight ahead");
        }
        else
        {
            return false;
        }
        r.Balls--;
        return true;
    }

    /// <summary>
    /// The rider a throw would go to: the nearest other rider in range, in front of the thrower (within 60 degrees of its
    /// heading), in clear view with no land between, and neither under the water nor in the air; none if there's nobody.
    /// </summary>
    public T? TargetFor(T r, IReadOnlyList<T> riders)
    {
        var (x, y) = r.At;
        var (fx, fy) = r.Forward;
        T? best = null;
        float bestDistance = Rules.ThrowRange;
        foreach (var o in riders)
        {
            if (o == r || o.IsOut || o.IsOutOfReach) continue;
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
            if (isWall((int)(x0 + (x1 - x0) * t), (int)(y0 + (y1 - y0) * t))) return false;
        }
        return true;
    }

    /// <summary>A frame of a rider's dive: under, they slow by <see cref="ItemRules.DiveDrag"/>, until the dive ends.</summary>
    public void Tick(T r)
    {
        if (r.DivingFrames == 0) return;
        r.DivingFrames--;
        if (Rules.DiveDrag < 256) r.Boat.Velocity = r.Boat.Velocity.Times(Rules.DiveDrag);
    }

    /// <summary>
    /// Riders take the pickups they drive through, if they have room: dives and Poké Balls up to the rules' limits, boosts up
    /// to BoatRace's. <paramref name="other"/> takes any other kind (the battle royale's Electrode) and says whether it did.
    /// <paramref name="may"/> says whether a rider may take one now.
    /// A rider under the water passes beneath, and one in the air over. Returns what was taken, by whom.
    /// </summary>
    public List<(T Rider, Pickup Pickup)> PickUp(IReadOnlyList<T> riders, Func<T, Pickup, bool>? other = null, Func<T, Pickup, bool>? may = null)
    {
        var taken = new List<(T, Pickup)>();
        foreach (var p in _pickups)
        {
            if (p.Taken) continue;
            foreach (var r in riders)
            {
                if (r.IsOut || r.IsOutOfReach) continue;
                var (x, y) = r.At;
                if ((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y) >= PickupReach * PickupReach) continue;
                if (may?.Invoke(r, p) == false) continue;
                if (!Give(r, p.Kind) && other?.Invoke(r, p) != true) continue;
                p.Taken = true;
                taken.Add((r, p));
                events.Add($"rider {r.Id} picks up {Named(p.Kind)}");
                break;
            }
        }
        return taken;
    }

    /// <summary>Gives a rider a dive, a Poké Ball or a boost, if they have room for it.</summary>
    public bool Give(T r, PickupKind kind)
    {
        if (!HasRoom(r, kind))
        {
            return false;
        }

        switch (kind)
        {
            case PickupKind.Dive:
                r.Dives++;
                break;
            case PickupKind.Ball:
                r.Balls++;
                break;
            default:
                r.Boat.AddBoost();
                break;
        }

        return true;
    }

    /// <summary>Whether a rider can hold one more dive, Poké Ball or boost.</summary>
    public bool HasRoom(T r, PickupKind kind) => kind switch
    {
        PickupKind.Dive => r.Dives < Rules.DivesHeld,
        PickupKind.Ball => r.Balls < Rules.BallsHeld,
        PickupKind.Boost => r.Boat.Boosts < BoatRace.MaxBoosts,
        _ => false,
    };

    private static string Named(PickupKind kind) => kind switch
    {
        PickupKind.Dive => "a dive",
        PickupKind.Ball => "a Poké Ball",
        PickupKind.Electrode => "Electrode",
        _ => "a boost",
    };

    /// <summary>
    /// Moves the balls in the air. A homing ball steers to its target and, reaching them, hits, or misses and drops into the
    /// water if they're under or in the air. A ball thrown straight flies on and hits the first rider it reaches other than its thrower,
    /// passing anyone under or in the air. A ball drops when it reaches land, its target is out, or its flight ends.
    /// <paramref name="hit"/> gets the rider reached, the ball, and the ball's direction as a unit vector, and says
    /// whether it was a hit (a mode may have riders who can't be hit just then); the ball is used up either way.
    /// </summary>
    public void MoveBalls(IReadOnlyList<T> riders, Func<T, ThrownBall, float, float, bool> hit)
    {
        foreach (var b in _balls)
        {
            if (b.Done) continue;
            b.Frames++;
            if (b.Frames > Rules.BallLifeFrames)
            {
                b.Done = true;
                continue;
            }
            if (b.Target < 0)
            {
                Straight(b, riders, hit);
                continue;
            }
            var t = riders[b.Target];
            var (tx, ty) = t.At;
            float dx = tx - b.X, dy = ty - b.Y, d = MathF.Sqrt(dx * dx + dy * dy);
            if (t.IsOut)
            {
                b.Done = true;
                continue;
            }
            if (d < BallReach)
            {
                b.Done = true;
                if (t.IsOutOfReach)
                {
                    events.Add($"rider {b.Thrower}'s Poké Ball misses rider {t.Id}, who's {(t.IsDiving ? "diving" : "in the air")}");
                    continue;
                }
                if (hit(t, b, dx / Math.Max(d, 0.01f), dy / Math.Max(d, 0.01f)))
                    events.Add($"rider {b.Thrower}'s Poké Ball hits rider {t.Id}");
                continue;
            }
            b.X += dx / d * Rules.BallSpeed;
            b.Y += dy / d * Rules.BallSpeed;
            if (isWall((int)b.X, (int)b.Y)) b.Done = true;
        }
        _balls.RemoveAll(b => b.Done);
    }

    private void Straight(ThrownBall b, IReadOnlyList<T> riders, Func<T, ThrownBall, float, float, bool> hit)
    {
        b.X += b.Dx * Rules.BallSpeed;
        b.Y += b.Dy * Rules.BallSpeed;
        if (isWall((int)b.X, (int)b.Y))
        {
            b.Done = true;
            return;
        }
        foreach (var r in riders)
        {
            if (r.Id == b.Thrower || r.IsOut || r.IsOutOfReach) continue;
            var (x, y) = r.At;
            if ((x - b.X) * (x - b.X) + (y - b.Y) * (y - b.Y) >= BallReach * BallReach) continue;
            b.Done = true;
            if (hit(r, b, b.Dx, b.Dy)) events.Add($"rider {b.Thrower}'s Poké Ball hits rider {r.Id}");
            return;
        }
    }
}

internal static class Items
{
    /// <summary>The heading as a unit vector in pixels: BoatRace's forward is (0, 0, -1) turned by -CameraDegrees.</summary>
    public static (float X, float Y) Forward(BoatRace boat)
    {
        double a = boat.CameraDegrees * Math.PI / 180;
        return ((float)Math.Sin(a), -(float)Math.Cos(a));
    }
}
