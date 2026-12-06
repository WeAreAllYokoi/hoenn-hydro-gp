// The battle royale's settings and the things in a round: riders, pickups, thrown Electrode and Poké Balls. The round
// itself is in Royale.cs.

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A round's riders, health, damage, timings, pickups and the circle's stages. Each becomes a server owner setting; these
/// are the defaults.
/// </summary>
internal sealed record RoyaleSettings
{
    /// <summary>Riders in a round, most and least, for the server's sign-up (the viewer's test doesn't read them).</summary>
    public int MaxRiders { get; init; } = 50;
    public int MinRiders { get; init; } = 16;

    /// <summary>The circle's stages, 5 minutes in all: each waits, then slides and shrinks to its radius.</summary>
    public IReadOnlyList<CircleStage> Stages { get; init; } =
    [
        new(WaitFrames: 45 * 60, MoveFrames: 20 * 60, Radius: 380, DamagePerSecond: 2),
        new(WaitFrames: 40 * 60, MoveFrames: 20 * 60, Radius: 250, DamagePerSecond: 4),
        new(WaitFrames: 35 * 60, MoveFrames: 20 * 60, Radius: 150, DamagePerSecond: 6),
        new(WaitFrames: 30 * 60, MoveFrames: 20 * 60, Radius: 80, DamagePerSecond: 10),
        new(WaitFrames: 25 * 60, MoveFrames: 20 * 60, Radius: 30, DamagePerSecond: 15),
        new(WaitFrames: 15 * 60, MoveFrames: 10 * 60, Radius: 0, DamagePerSecond: 25),
    ];

    /// <summary>The first circle's radius (70 blocks).</summary>
    public int StartRadius { get; init; } = 560;

    public int Health { get; init; } = 100;
    public int RamDamage { get; init; } = 15;
    public int BallDamage { get; init; } = 10;
    public int ElectrodeDamage { get; init; } = 5;

    /// <summary>Health back for an elimination: the rider last hit runs out of health within the window after the hit.</summary>
    public int EliminationHealth { get; init; } = 25;
    public int EliminationWindowFrames { get; init; } = 5 * 60;

    public int DivePickups { get; init; } = 24;
    public int DivesHeld { get; init; } = 2;
    public int DiveFrames { get; init; } = 60;
    public int BallPickups { get; init; } = 24;
    public int BallsHeld { get; init; } = 3;
    public int ElectrodePickups { get; init; } = 12;
    public int ElectrodesHeld { get; init; } = 1;

    /// <summary>A thrown Electrode flies this fast (pixels a frame) for this long, then floats where it lands.</summary>
    public float ElectrodeSpeed { get; init; } = 3f;
    public int ElectrodeFlightFrames { get; init; } = 40;

    /// <summary>Boosts, picked up on the sea; a rider holds up to BoatRace.MaxBoosts and fires them as the race does.</summary>
    public int BoostPickups { get; init; } = 16;

    /// <summary>Dives, Poké Balls, Electrode and boosts each rider holds at the start (none: all are picked up on the sea).</summary>
    public int StartDives { get; init; }
    public int StartBalls { get; init; }
    public int StartElectrodes { get; init; }
    public int StartBoosts { get; init; }

    /// <summary>A ram: a burst forward for a third of a second, then a wait before the next.</summary>
    public int RamFrames { get; init; } = 20;
    public int RamCooldownFrames { get; init; } = 90;

    /// <summary>Electrode slows a rider for this long, keeping this much of their speed each frame, out of 256.</summary>
    public int SlowFrames { get; init; } = 90;
    public int SlowDrag { get; init; } = 240;

    /// <summary>How far a throw reaches, and the ball's speed in pixels a frame (riders top out at 1.5).</summary>
    public int ThrowRange { get; init; } = 160;
    public float BallSpeed { get; init; } = 3.5f;
    public int BallLifeFrames { get; init; } = 4 * 60;
}

internal readonly record struct CircleStage(int WaitFrames, int MoveFrames, int Radius, int DamagePerSecond);

/// <summary>One rider in a round.</summary>
internal sealed class RoyaleRider(int id, BoatRace boat)
{
    public int Id { get; } = id;
    public BoatRace Boat { get; } = boat;
    public float Health;
    public int Dives, Balls, Electrodes;
    public int DivingFrames, RammingFrames, RamCooldown, SlowFrames;

    /// <summary>Frames since a hit last showed (for a flash), or a large number.</summary>
    public int HitFrames = 1000;

    /// <summary>Who hit this rider last, and when: an elimination goes to them.</summary>
    public int LastHitBy = -1, LastHitFrame = -100000;

    public bool IsOut;

    /// <summary>The place a rider finished in (1 for the winner), or 0 while still in.</summary>
    public int Place;

    public bool IsDiving => DivingFrames > 0;
    public bool IsRamming => RammingFrames > 0;

    /// <summary>Where the rider is, in pixels.</summary>
    public (float X, float Y) At => (Boat.Ship.X / 256f, Boat.Ship.Z / 256f);
}

internal enum PickupKind
{
    Dive,
    Ball,
    Electrode,
    Boost,
}

internal sealed record Pickup(PickupKind Kind, float X, float Y)
{
    public bool Taken { get; set; }
}

/// <summary>A thrown Electrode: flying from the thrower, then floating as a trap until it hits a rider.</summary>
internal sealed class ThrownElectrode(int thrower, float x, float y, float dx, float dy)
{
    public int Thrower { get; } = thrower;
    public float X = x, Y = y;
    public readonly float Dx = dx, Dy = dy;
    public int Frames;
    public bool Flying = true, Done;
}

/// <summary>A thrown Poké Ball, homing in on its target.</summary>
internal sealed class ThrownBall(int thrower, int target, float x, float y)
{
    public int Thrower { get; } = thrower;
    public int Target { get; } = target;
    public float X = x, Y = y;
    public int Frames;
    public bool Done;
}
