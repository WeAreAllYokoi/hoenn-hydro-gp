// How a rider of the battle royale moves by themself: the boat, a ram, a jump and a slowing. Part of the race mod, CC BY-NC-SA 3.0
// (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A rider's own way through a frame, apart from everyone else's bumps and hits. The server's round (<see cref="Royale"/>) and the
/// rider's own PC (<see cref="RoyalePrediction"/>) both run it, so the PC can be ahead of the server and still right.
/// </summary>
/// <param name="isWall">Whether a pixel is a wall.</param>
/// <param name="settings">The round's settings.</param>
/// <param name="ramps">The course's ramps.</param>
internal sealed class RoyaleMoves(Func<int, int, bool> isWall, RoyaleSettings settings, IReadOnlyList<Ramp> ramps)
{
    /// <summary>A frame of a rider in the air. False once they're down again.</summary>
    public bool Fly(RoyaleRider r)
    {
        Timers(r);
        if (r.Jump?.Step(r.Boat) != false)
        {
            return true;
        }

        (r.Jump, r.LandedNow) = (null, true);
        // Away from whoever was behind
        r.Boat.BoostFree();
        return false;
    }

    /// <summary>
    /// A frame of a rider on the water, with the keys they hold. <paramref name="target"/> is where the rider they ram at is, or null when
    /// there is nobody to turn to. Returns the number of the ramp they got on, or -1.
    /// </summary>
    public int Ride(RoyaleRider r, ushort keys, (float X, float Y)? target, Func<int, bool> isUp)
    {
        if (r.IsRamming)
        {
            Charge(r, target);
        }

        var from = r.Boat.Ship;
        r.Boat.Step(r.IsDiving ? (ushort)(keys & (BoatRace.SteerKeys | BoatRace.KeyA)) : keys);
        StopAtLand(r.Boat, from);
        Timers(r);
        return TakeRamp(r, isUp);
    }

    /// <summary>Gives a rider a push, in pixels a frame.</summary>
    public static void Nudge(RoyaleRider r, float dx, float dy) => r.Boat.Velocity += new Vec((int)(dx * 256), 0, (int)(dy * 256));

    /// <summary>The heading (BoatRace's degrees, 0 facing up the map, clockwise) of a direction on the map.</summary>
    public static int Degrees(float dx, float dy) => (int)Math.Round(Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;

    // A ram turns the rider towards their target, up to RamTurn degrees a frame, and holds them at RamSpeed or more along their heading,
    // past the boat's own top speed, until it ends, it hits, or the rider is slowed or spun out
    private void Charge(RoyaleRider r, (float X, float Y)? target)
    {
        if (r.SlowFrames > 0 || r.Boat.SpinFrames > 0)
        {
            r.RammingFrames = 0;
            return;
        }

        if (target is var (tx, ty))
        {
            var (x, y) = r.At;
            int turn = ((Degrees(tx - x, ty - y) - r.Boat.CameraDegrees) % 360 + 540) % 360 - 180;
            r.Boat.CameraDegrees = (r.Boat.CameraDegrees + Math.Clamp(turn, -settings.RamTurn, settings.RamTurn) + 360) % 360;
        }

        var (fx, fy) = r.Forward;
        float along = (r.Boat.Velocity.X * fx + r.Boat.Velocity.Z * fy) / 256f;
        if (along < settings.RamSpeed)
        {
            Nudge(r, fx * (settings.RamSpeed - along), fy * (settings.RamSpeed - along));
        }
    }

    // BoatRace looks for land only where a boat ends up, and a hard shove takes it farther in a frame than a strip of land is
    // wide. On land between, it stops short and bounces off, as BoatRace does
    private void StopAtLand(BoatRace boat, Vec from)
    {
        float dx = (boat.Ship.X - from.X) / 256f, dy = (boat.Ship.Z - from.Z) / 256f;
        int steps = (int)(MathF.Sqrt(dx * dx + dy * dy) / 2);
        var open = from;
        for (int i = 1; i < steps; i++)
        {
            var at = from + new Vec((boat.Ship.X - from.X) * i / steps, 0, (boat.Ship.Z - from.Z) * i / steps);
            if (isWall(at.X >> 8, at.Z >> 8))
            {
                boat.PreRotateCamera += open - boat.Ship;
                boat.Ship = open;
                boat.Velocity = (-boat.Velocity).Times(BoatRace.Bounce);
                return;
            }

            open = at;
        }
    }

    private void Timers(RoyaleRider r)
    {
        r.DivingFrames = Math.Max(0, r.DivingFrames - 1);
        r.RammingFrames = Math.Max(0, r.RammingFrames - 1);
        r.RamCooldown = Math.Max(0, r.RamCooldown - 1);
        r.HitFrames++;
        if (r.SlowFrames > 0)
        {
            r.SlowFrames--;
            r.Boat.Velocity = r.Boat.Velocity.Times(settings.SlowDrag);
        }
    }

    // A diver passes under a ramp. A ram up one ends: there's nobody to hit in the air
    private int TakeRamp(RoyaleRider r, Func<int, bool> isUp)
    {
        if (r.IsDiving || r.Boat.SpinFrames > 0)
        {
            return -1;
        }

        foreach (var (i, ramp) in ramps.Index())
        {
            if (isUp(i) && ramp.Takes(r.Boat))
            {
                (r.Jump, r.RammingFrames) = (new Jump(i, ramp, r.Boat), 0);
                return i;
            }
        }

        return -1;
    }
}
