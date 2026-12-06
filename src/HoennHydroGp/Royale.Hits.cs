// The battle royale's hits: riders bumping and ramming, pickups, thrown Electrode and Poké Balls, and the spot-finding
// helpers the round uses. The rest of the round is in Royale.cs.

namespace EmeraldExpansion.Mods.WaterRace;

internal sealed partial class Royale
{
    // Two riders touching are pushed apart; each takes the other's speed along the line between them, so the faster one
    // pushes the slower one away. A rider ramming pushes much harder and does damage at once. Divers pass under everyone.
    private void Bumps()
    {
        for (int i = 0; i < _riders.Count; i++)
        {
            var a = _riders[i];
            if (a.IsOut || a.IsDiving) continue;
            for (int j = i + 1; j < _riders.Count; j++)
            {
                var b = _riders[j];
                if (b.IsOut || b.IsDiving) continue;
                var (ax, ay) = a.At;
                var (bx, by) = b.At;
                float dx = bx - ax, dy = by - ay, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d >= RiderReach) continue;
                float nx = d < 0.01f ? 1 : dx / d, ny = d < 0.01f ? 0 : dy / d;
                // Apart, half the overlap each
                float push = (RiderReach - d) / 2;
                Move(a, -nx * push, -ny * push);
                Move(b, nx * push, ny * push);
                // Swap the speeds along the line between them (an even bump)
                float va = (a.Boat.Velocity.X * nx + a.Boat.Velocity.Z * ny) / 256f;
                float vb = (b.Boat.Velocity.X * nx + b.Boat.Velocity.Z * ny) / 256f;
                if (va - vb > 0)
                {
                    Nudge(a, nx * (vb - va), ny * (vb - va));
                    Nudge(b, nx * (va - vb), ny * (va - vb));
                }
                // Read before Rammed, which ends the ram
                bool ram = a.IsRamming || b.IsRamming;
                if (a.IsRamming) Rammed(a, b, nx, ny);
                if (b.IsRamming) Rammed(b, a, -nx, -ny);
                // A hard bump that isn't a ram counts as a hit, for an elimination, as a ram does: on the rider pushed, by
                // the one doing more of the closing (a moves towards b at va, b towards a at -vb)
                if (va - vb > 0.3f && !ram)
                {
                    if (va >= -vb) Hit(b, a.Id, 0);
                    else Hit(a, b.Id, 0);
                }
            }
        }
    }

    private void Rammed(RoyaleRider rammer, RoyaleRider hit, float nx, float ny)
    {
        Nudge(hit, nx * 3.5f, ny * 3.5f);
        Hit(hit, rammer.Id, Settings.RamDamage);
        rammer.RammingFrames = 0;
        Events.Add($"rider {rammer.Id} rams rider {hit.Id}");
    }

    private void Hit(RoyaleRider r, int by, int damage)
    {
        r.LastHitBy = by;
        r.LastHitFrame = Frame;
        if (damage > 0)
        {
            r.Health -= damage;
            r.HitFrames = 0;
        }
    }

    private void PickUp()
    {
        foreach (var p in _pickups)
        {
            if (p.Taken) continue;
            foreach (var r in _riders)
            {
                if (r.IsOut || r.IsDiving) continue;
                var (x, y) = r.At;
                if ((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y) >= PickupReach * PickupReach) continue;
                if (p.Kind == PickupKind.Dive && r.Dives < Settings.DivesHeld)
                    r.Dives++;
                else if (p.Kind == PickupKind.Ball && r.Balls < Settings.BallsHeld)
                    r.Balls++;
                else if (p.Kind == PickupKind.Electrode && r.Electrodes < Settings.ElectrodesHeld)
                    r.Electrodes++;
                else if (p.Kind == PickupKind.Boost && r.Boat.Boosts < BoatRace.MaxBoosts)
                    r.Boat.AddBoost();
                else
                    continue;
                p.Taken = true;
                Events.Add($"rider {r.Id} picks up {Named(p.Kind)}");
                break;
            }
        }
    }

    private static string Named(PickupKind kind) => kind switch
    {
        PickupKind.Dive => "a dive",
        PickupKind.Ball => "a Poké Ball",
        PickupKind.Electrode => "Electrode",
        _ => "a boost",
    };

    // A thrown Electrode flies straight on until its flight ends or it reaches land, then floats where it stopped. The first
    // other rider it hits, or who runs into it, is slowed, shocked and bounced off, and it's used up. It never hits its
    // thrower. A diver passes under it.
    private void HitElectrodes()
    {
        foreach (var e in _electrodes)
        {
            if (e.Done) continue;
            if (e.Flying)
            {
                e.Frames++;
                float nx = e.X + e.Dx * Settings.ElectrodeSpeed, ny = e.Y + e.Dy * Settings.ElectrodeSpeed;
                if (_isWall((int)nx, (int)ny) || e.Frames >= Settings.ElectrodeFlightFrames) e.Flying = false;
                else (e.X, e.Y) = (nx, ny);
            }
            foreach (var r in _riders)
            {
                if (r.IsOut || r.IsDiving || r.Id == e.Thrower) continue;
                var (x, y) = r.At;
                float dx = x - e.X, dy = y - e.Y, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d >= ElectrodeReach) continue;
                r.SlowFrames = Settings.SlowFrames;
                r.Health -= Settings.ElectrodeDamage;
                r.HitFrames = 0;
                (r.LastHitBy, r.LastHitFrame) = (e.Thrower, Frame);
                float ux = d < 0.01f ? 1 : dx / d, uy = d < 0.01f ? 0 : dy / d;
                r.Boat.Velocity = new Vec((int)(ux * 256), 0, (int)(uy * 256));
                e.Done = true;
                Events.Add($"rider {r.Id} hits rider {e.Thrower}'s Electrode");
                break;
            }
        }
        _electrodes.RemoveAll(e => e.Done);
    }

    private void MoveBalls()
    {
        foreach (var b in _balls)
        {
            if (b.Done) continue;
            b.Frames++;
            var t = _riders[b.Target];
            var (tx, ty) = t.At;
            float dx = tx - b.X, dy = ty - b.Y, d = MathF.Sqrt(dx * dx + dy * dy);
            if (t.IsOut || b.Frames > Settings.BallLifeFrames)
            {
                b.Done = true;
                continue;
            }
            if (d < BallReach)
            {
                b.Done = true;
                if (t.IsDiving)
                {
                    Events.Add($"rider {b.Thrower}'s Poké Ball misses rider {t.Id}, who's diving");
                    continue;
                }
                Nudge(t, dx / Math.Max(d, 0.01f) * 1.5f, dy / Math.Max(d, 0.01f) * 1.5f);
                Hit(t, b.Thrower, Settings.BallDamage);
                Events.Add($"rider {b.Thrower}'s Poké Ball hits rider {t.Id}");
                continue;
            }
            b.X += dx / d * Settings.BallSpeed;
            b.Y += dy / d * Settings.BallSpeed;
            if (_isWall((int)b.X, (int)b.Y)) b.Done = true;
        }
        _balls.RemoveAll(b => b.Done);
    }

    // The heading as a unit vector in pixels: BoatRace's forward is (0, 0, -1) turned by -CameraDegrees
    public static (float X, float Y) Forward(BoatRace boat)
    {
        double a = boat.CameraDegrees * Math.PI / 180;
        return ((float)Math.Sin(a), -(float)Math.Cos(a));
    }

    // Moves a rider (and BoatRace's camera with it) unless that would put it in a wall
    private void Move(RoyaleRider r, float dx, float dy)
    {
        var step = new Vec((int)(dx * 256), 0, (int)(dy * 256));
        var to = r.Boat.Ship + step;
        if (_isWall(to.X >> 8, to.Z >> 8)) return;
        r.Boat.Ship = to;
        r.Boat.PreRotateCamera += step;
    }

    private static void Nudge(RoyaleRider r, float vx, float vy) =>
        r.Boat.Velocity += new Vec((int)(vx * 256), 0, (int)(vy * 256));

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    // A random spot of open water: clear for `clear` pixels round it in each direction
    private (float X, float Y) OpenSpot((int X0, int Y0, int X1, int Y1) area, int clear)
    {
        for (int tries = 0; tries < 2000; tries++)
        {
            int x = _random.Next(area.X0, area.X1), y = _random.Next(area.Y0, area.Y1);
            if (Open(x, y, clear)) return (x, y);
        }
        return ((area.X0 + area.X1) / 2f, (area.Y0 + area.Y1) / 2f);
    }

    private bool Open(int x, int y, int clear) =>
        !_isWall(x, y) && !_isWall(x - clear, y) && !_isWall(x + clear, y) && !_isWall(x, y - clear) && !_isWall(x, y + clear);

    private (float X, float Y) SpotInCircle((float X, float Y, float Radius) c, float within, int clear)
    {
        for (int tries = 0; tries < 2000; tries++)
        {
            double a = _random.NextDouble() * Math.PI * 2, d = Math.Sqrt(_random.NextDouble()) * c.Radius * within;
            float x = c.X + (float)(Math.Cos(a) * d), y = c.Y + (float)(Math.Sin(a) * d);
            if (Open((int)x, (int)y, clear * 8)) return (x, y);
        }
        return (c.X, c.Y);
    }

    // The next circle: wholly inside this one, its middle on open water when possible
    private (float X, float Y, float Radius) NextInside((float X, float Y, float Radius) c, float radius)
    {
        float room = Math.Max(0, c.Radius - radius);
        for (int tries = 0; tries < 500; tries++)
        {
            double a = _random.NextDouble() * Math.PI * 2, d = Math.Sqrt(_random.NextDouble()) * room;
            float x = c.X + (float)(Math.Cos(a) * d), y = c.Y + (float)(Math.Sin(a) * d);
            if (!_isWall((int)x, (int)y)) return (x, y, radius);
        }
        return (c.X, c.Y, radius);
    }
}
