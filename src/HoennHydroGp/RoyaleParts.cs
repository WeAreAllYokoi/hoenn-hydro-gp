// The battle royale's settings and the things in a round: riders and thrown Electrode (pickups and Poké Balls are the
// shared items, in Items.cs). The round itself is in Royale.cs.

using System.Globalization;
using ADMG101.ModApi;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A round's riders, health, damage, timings, pickups and the circle's stages. A server's owner sets those that <see cref="From"/> reads.
/// </summary>
internal sealed record RoyaleSettings
{
    /// <summary>Riders in a round, most and least, for the server's sign-up (the viewer's test doesn't read them).</summary>
    public int MaxRiders { get; init; } = 50;
    public int MinRiders { get; init; } = 16;

    /// <summary>The points for each place, the winner's first. Null if a server's owner wrote something else.</summary>
    public IReadOnlyList<int>? Points { get; init; } = [10, 8, 6, 5, 4, 3, 2, 1];

    /// <summary>How long two riders in 1st place have to say whether to battle for it. Null lets every tie stand.</summary>
    public TimeSpan? TieAnswer { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The circle's stages, 5 minutes in all. It never stops: through each it drifts to another part of the sea, most often over land by a
    /// ramp, and shrinks to that stage's radius. The last ones keep to one stretch of water.
    /// </summary>
    public IReadOnlyList<CircleStage> Stages { get; init; } =
    [
        new(Frames: 50 * 60, Radius: 310, DamagePerSecond: 2, CrossesLand: true),
        new(Frames: 50 * 60, Radius: 250, DamagePerSecond: 4, CrossesLand: true),
        new(Frames: 50 * 60, Radius: 190, DamagePerSecond: 6, CrossesLand: true),
        new(Frames: 50 * 60, Radius: 130, DamagePerSecond: 10, CrossesLand: true),
        new(Frames: 50 * 60, Radius: 60, DamagePerSecond: 15, CrossesLand: false),
        new(Frames: 50 * 60, Radius: 0, DamagePerSecond: 25, CrossesLand: false),
    ];

    /// <summary>The countdown before a round starts: 3, 2, 1, a second each.</summary>
    public int CountdownFrames { get; init; } = 3 * 60;

    /// <summary>The first circle's radius (46 blocks).</summary>
    public int StartRadius { get; init; } = 370;

    /// <summary>How far the circle drifts in a stage, in pixels: the least past a ramp's landing, the most over land,
    /// and the most when it keeps to one stretch of water. Where no ramp fits it may go less far.</summary>
    public int LeastDrift { get; init; } = 350;
    public int MostDrift { get; init; } = 650;
    public int LastDrift { get; init; } = 250;

    /// <summary>A ramp sinks for this long once a rider takes it, so that nobody follows them over it.</summary>
    public int RampSinkFrames { get; init; } = 5 * 60;

    public int Health { get; init; } = 100;
    public int RamDamage { get; init; } = 15;
    public int BallDamage { get; init; } = 10;
    public int ElectrodeDamage { get; init; } = 5;

    /// <summary>Health back for an elimination: the rider last hit runs out of health within the window after the hit.</summary>
    public int EliminationHealth { get; init; } = 25;
    public int EliminationWindowFrames { get; init; } = 5 * 60;

    public int DivePickups { get; init; } = 10;
    public int DivesHeld { get; init; } = 2;
    public int DiveFrames { get; init; } = 60;
    public int BallPickups { get; init; } = 16;
    public int BallsHeld { get; init; } = 3;
    public int ElectrodePickups { get; init; } = 3;
    public int ElectrodesHeld { get; init; } = 1;

    /// <summary>A thrown Electrode flies this fast (pixels a frame) for this long, then floats where it lands: ahead of a thrower at
    /// their top speed.</summary>
    public float ElectrodeSpeed { get; init; } = 4f;
    public int ElectrodeFlightFrames { get; init; } = 40;

    /// <summary>The most thrown Electrode on the sea at once: with one more, the oldest goes. They float until someone hits them, and every one
    /// takes room in the frame the riders' PCs are sent (RoyaleWire.cs).</summary>
    public int MostElectrodes { get; init; } = 90;

    /// <summary>A pickup shows for this long, then goes; gone (taken or timed out), it comes back this long after, somewhere
    /// inside the circle.</summary>
    public int PickupShowFrames { get; init; } = 18 * 60;
    public int PickupReturnFrames { get; init; } = 10 * 60;

    /// <summary>No pickup comes back once the circle's radius is under this (the last stage closes to nothing).</summary>
    public int PickupMinRadius { get; init; } = 24;

    /// <summary>Boosts, picked up on the sea; a rider holds up to BoatRace.MaxBoosts and fires them as the race does.</summary>
    public int BoostPickups { get; init; } = 8;

    /// <summary>Dives, Poké Balls, Electrode and boosts each rider holds at the start (none: all are picked up on the sea).</summary>
    public int StartDives { get; init; }
    public int StartBalls { get; init; }
    public int StartElectrodes { get; init; }
    public int StartBoosts { get; init; }

    /// <summary>
    /// A ram: a charge for 0.4 seconds at RamSpeed pixels a frame (riders top out at 2.6, 3.9 with a boost and 5.2 with the turbo),
    /// turning up to RamTurn degrees a frame towards the rider rammed at, then a wait before the next. A ram that hits shoves the
    /// rider RamShove pixels a frame.
    /// </summary>
    public int RamFrames { get; init; } = 24;
    public int RamCooldownFrames { get; init; } = 90;
    public float RamSpeed { get; init; } = 4.6f;
    public int RamTurn { get; init; } = 8;
    public float RamShove { get; init; } = 6f;

    /// <summary>How much harder than an even bump a rider is pushed by one going faster, 1 for no harder.</summary>
    public float BumpPush { get; init; } = 1.5f;

    /// <summary>A bump at least this fast, in pixels a frame, takes the speed the pushed rider's engine has built up, as a ram, a ball or
    /// Electrode does. Riders side by side only brush.</summary>
    public float BumpStops { get; init; } = 1f;

    /// <summary>Electrode slows a rider for this long, keeping this much of their speed each frame, out of 256.</summary>
    public int SlowFrames { get; init; } = 90;
    public int SlowDrag { get; init; } = 240;

    /// <summary>How far a throw reaches, and the ball's speed in pixels a frame: past a boosted rider's, though not the turbo's, as the race's is.</summary>
    public int ThrowRange { get; init; } = 160;
    public float BallSpeed { get; init; } = 5f;
    public int BallLifeFrames { get; init; } = 4 * 60;

    /// <summary>The settings a server's owner chose in the mod's (mod.json), and the defaults for the rest.</summary>
    public static RoyaleSettings From(IModSettings chosen)
    {
        var usual = new RoyaleSettings();
        int fewest = Whole("fewest-riders");
        float length = (float)(chosen.GetNumber("royale-minutes") * 60 * 60 / usual.Stages.Sum(stage => stage.Frames));
        float harm = (float)chosen.GetNumber("circle-damage") / 100;
        return usual with
        {
            MinRiders = fewest,
            MaxRiders = Math.Max(fewest, Whole("most-riders")),
            Points = ReadPoints(chosen.GetString("royale-points")),
            TieAnswer = chosen.GetEnum("tie-battles") == 0 ? null : TimeSpan.FromSeconds(chosen.GetNumber("tie-answer")),
            Stages =
            [
                .. usual.Stages.Select(stage => stage with
                {
                    Frames = (int)MathF.Round(stage.Frames * length), DamagePerSecond = stage.DamagePerSecond * harm,
                }),
            ],
            Health = Whole("health"),
            EliminationHealth = Whole("elimination-health"),
            RamDamage = Whole("ram-damage"),
            BallDamage = Whole("ball-damage"),
            ElectrodeDamage = Whole("electrode-damage"),
            RamCooldownFrames = (int)(chosen.GetNumber("ram-wait") * 60),
            DivesHeld = Whole("dives-held"),
            DivePickups = Whole("dive-pickups"),
            BallPickups = Whole("ball-pickups"),
            ElectrodePickups = Whole("electrode-pickups"),
            BoostPickups = Whole("boost-pickups"),
        };

        int Whole(string id) => (int)chosen.GetNumber(id);
    }

    // "10, 8, 6", or nothing for no points. Null for anything else
    private static int[]? ReadPoints(string written)
    {
        int[] points = [.. written.Split(',', StringSplitOptions.TrimEntries).Select(each => int.TryParse(each, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1)];
        return written.Trim().Length == 0 ? [] : Array.TrueForAll(points, each => each is >= 0 and <= RoyaleEnd.MostPoints) ? points : null;
    }

    /// <summary>The shared items' numbers from these (a diver doesn't slow in the battle royale).</summary>
    public ItemRules ItemRules => new(DivesHeld, BallsHeld, DiveFrames, 256, ThrowRange, BallSpeed, BallLifeFrames);
}

internal readonly record struct CircleStage(int Frames, int Radius, float DamagePerSecond, bool CrossesLand);

/// <summary>One rider in a round: the shared items' rider (boat, dives, Poké Balls) with the battle royale's own parts.</summary>
internal sealed class RoyaleRider(int id, BoatRace boat) : ItemRider(id, boat)
{
    public float Health;
    public int Electrodes;
    public int RammingFrames, RamCooldown, SlowFrames;

    /// <summary>The rider this rider's ram turns towards, or -1.</summary>
    public int RamTarget = -1;

    /// <summary>Frames since a hit last showed (for a flash), or a large number.</summary>
    public int HitFrames = 1000;

    /// <summary>Who hit this rider last, and when: an elimination goes to them.</summary>
    public int LastHitBy = -1, LastHitFrame = -100000;

    /// <summary>The place a rider finished in (1 for the winner), or 0 while still in.</summary>
    public int Place;

    /// <summary>Whether they threw a Poké Ball or Electrode in the last frame.</summary>
    public bool ThrewNow;

    /// <summary>Whether they came down from a jump in the last frame; the boat itself moves again from the next.</summary>
    public bool LandedNow;

    public bool IsRamming => RammingFrames > 0;

    /// <summary>Whether they drift, and whether they hit a shore in the last frame fast enough to splash; neither in a jump, where the boat waits.</summary>
    public bool IsDrifting => Boat.IsDrifting && !IsJumping;
    public bool BumpedNow => Boat.Bump > SharedRace.LeastSplash && !IsJumping;

    private bool IsJumping => Jump is not null || LandedNow;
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
