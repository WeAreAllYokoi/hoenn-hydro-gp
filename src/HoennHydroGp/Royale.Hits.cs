// The battle royale's hits: riders bumping and ramming, pickups, thrown Electrode and Poké Balls, and the spot-finding
// helpers the round uses. The rest of the round is in Royale.cs; taking pickups and moving balls are the shared items'.

namespace EmeraldExpansion.Mods.WaterRace;

internal sealed partial class Royale
{
    // Two riders touching are pushed apart; each takes the other's speed along the line between them, so the faster one
    // pushes the slower one away, and harder still by BumpPush. A rider ramming pushes much harder and does damage at once.
    // Divers pass under everyone, and riders in the air over.
    private void Bumps()
    {
        for (int i = 0; i < _riders.Count; i++)
        {
            var a = _riders[i];
            if (a.IsOut || a.IsOutOfReach) continue;
            for (int j = i + 1; j < _riders.Count; j++)
            {
                var b = _riders[j];
                if (b.IsOut || b.IsOutOfReach) continue;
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
                    // The one going faster along it gives; the other is pushed the harder
                    float closing = va - vb, toA = -vb > va ? Settings.BumpPush : 1, toB = va > -vb ? Settings.BumpPush : 1;
                    Nudge(a, -nx * closing * toA, -ny * closing * toA);
                    Nudge(b, nx * closing * toB, ny * closing * toB);
                }
                // Read before Rammed, which ends the ram
                bool ram = a.IsRamming || b.IsRamming;
                if (a.IsRamming) Rammed(a, b, nx, ny);
                if (b.IsRamming) Rammed(b, a, -nx, -ny);
                // A hard bump that isn't a ram counts as a hit, for an elimination, as a ram does: on the rider pushed, by
                // the one doing more of the closing (a moves towards b at va, b towards a at -vb), or on both when they do the same
                if (va - vb > 0.3f && !ram)
                {
                    if (va >= -vb) Bumped(b, a.Id, va - vb);
                    if (-vb >= va) Bumped(a, b.Id, va - vb);
                }
            }
        }
    }

    private void Rammed(RoyaleRider rammer, RoyaleRider hit, float nx, float ny)
    {
        Nudge(hit, nx * Settings.RamShove, ny * Settings.RamShove);
        Hit(hit, rammer.Id, Settings.RamDamage);
        rammer.RammingFrames = 0;
        Events.Add($"rider {rammer.Id} rams rider {hit.Id}");
    }

    private void Bumped(RoyaleRider r, int by, float closing)
    {
        (r.LastHitBy, r.LastHitFrame) = (by, Frame);
        if (closing >= Settings.BumpStops) r.Boat.LoseRunUp();
    }

    private void Hit(RoyaleRider r, int by, int damage)
    {
        (r.LastHitBy, r.LastHitFrame) = (by, Frame);
        r.Health -= damage;
        r.HitFrames = 0;
        r.Boat.LoseRunUp();
    }

    // Dives, Poké Balls and boosts are the shared items' to take; Electrode is the battle royale's own
    // A pickup taken starts its wait to come back (Restock)
    private void PickUp()
    {
        var taken = _items.PickUp(_riders, (r, p) =>
        {
            if (p.Kind != PickupKind.Electrode || r.Electrodes >= Settings.ElectrodesHeld) return false;
            r.Electrodes++;
            return true;
        });
        foreach (var (_, p) in taken) p.Age = 0;
    }

    // A thrown Electrode flies straight on until its flight ends or it reaches land, then floats where it stopped. The first
    // other rider it hits, or who runs into it, is slowed, shocked and bounced off, and it's used up. It never hits its
    // thrower. A diver passes under it, and a rider in the air over.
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
                if (r.IsOut || r.IsOutOfReach || r.Id == e.Thrower) continue;
                var (x, y) = r.At;
                float dx = x - e.X, dy = y - e.Y, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d >= ElectrodeReach) continue;
                r.SlowFrames = Settings.SlowFrames;
                Hit(r, e.Thrower, Settings.ElectrodeDamage);
                float ux = d < 0.01f ? 1 : dx / d, uy = d < 0.01f ? 0 : dy / d;
                r.Boat.Velocity = new Vec((int)(ux * 256), 0, (int)(uy * 256));
                e.Done = true;
                Events.Add($"rider {r.Id} hits rider {e.Thrower}'s Electrode");
                break;
            }
        }
        _electrodes.RemoveAll(e => e.Done);
    }

    // A Poké Ball's hit: damage and a push the way the ball was going
    private void MoveBalls() => _items.MoveBalls(_riders, (t, b, ux, uy) =>
    {
        Nudge(t, ux * 1.5f, uy * 1.5f);
        Hit(t, b.Thrower, Settings.BallDamage);
        return true;
    });

    // The heading as a unit vector in pixels (the shared items' Forward)
    public static (float X, float Y) Forward(BoatRace boat) => Items.Forward(boat);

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
            if (IsFree(x, y, clear * 8)) return (x, y);
        }
        return (c.X, c.Y);
    }
}
