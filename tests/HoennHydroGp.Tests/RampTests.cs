using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

/// <summary>The battle royale's ramps, jumps and open sea, and how hard riders push each other.</summary>
public class RampTests
{
    private static readonly OpenSea Sea = new(Courses.Built.Walls, Courses.Read("course-maps.json"));
    private static readonly IReadOnlyList<Ramp> Ramps = Ramp.Read(Courses.Read("ramps.json"), Courses.Built.Walls);

    // A ramp up the map on open sea, its foot at (1000, 1000)
    private static readonly Ramp North = new(1000, 1000, 0, 100);

    // On the real course when COURSE_WALLS names its walls
    [Fact]
    public void EveryRampBringsABoatDownInWaterAllAlongItsWidth()
    {
        Assert.InRange(Ramps.Count, 24, 40);
        Assert.All(Ramps, ramp => Assert.True(ramp.IsClear(Sea.IsWall), $"{ramp}"));
        foreach (var ramp in Ramps)
        {
            for (int across = -21; across <= 21; across += 3)
            {
                var (x, y) = ramp.At(-20, across);
                var boat = Boat(x, y, ramp.Degrees, 1.5f, Sea.IsWall);
                for (int frame = 0; frame < 40 && !ramp.Takes(boat); frame++)
                {
                    boat.Step(BoatRace.KeyA);
                }

                Assert.True(ramp.Takes(boat), $"{ramp}, {across} across, isn't taken");
                var jump = new Jump(0, ramp, boat);
                int frames = 1;
                for (; jump.Step(boat); frames++)
                {
                    Assert.True(frames < 120);
                }

                Assert.False(Sea.IsWall(boat.Position.X, boat.Position.Y));
                // And then it drives on
                var landed = boat.Position;
                boat.Step(BoatRace.KeyA);
                Assert.NotEqual(landed, boat.Position);
            }
        }
    }

    [Theory]
    [InlineData(0, 995, 0, true)]
    [InlineData(14, 995, 0, true)]
    [InlineData(20, 995, 0, true)]
    [InlineData(25, 995, 0, false)]
    [InlineData(0, 995, 50, true)]
    [InlineData(0, 995, 80, true)]
    [InlineData(0, 995, 90, false)]
    [InlineData(0, 995, 180, false)]
    [InlineData(0, 975, 0, true)]
    [InlineData(0, 965, 0, false)]
    [InlineData(0, 1005, 0, false)]
    public void ARampIsTakenAnywhereOnItsSlopeGoingUpIt(float across, float y, int heading, bool isTaken) =>
        Assert.Equal(isTaken, North.Takes(Boat(1000 + across, y, heading, 1.5f)));

    [Fact]
    public void TheFastestBoatDoesNotSkipTheFoot()
    {
        for (float speed = 0.5f; speed < 8; speed += 0.25f)
        {
            var boat = Boat(1000, 1040, 0, speed);
            bool isTaken = false;
            for (int frame = 0; frame < 200 && !isTaken; frame++)
            {
                boat.Ship += boat.Velocity;
                isTaken = North.Takes(boat);
            }

            Assert.True(isTaken, $"at {speed}");
        }
    }

    [Fact]
    public void AJumpGoesUpOverAndDownTheSameWayAtAnySpeed()
    {
        foreach (float speed in new[] { 0.5f, 1.5f, 4 })
        {
            var boat = Boat(1008, 999, 30, speed);
            var jump = new Jump(0, North, boat);
            var heights = new List<float> { jump.Height };
            while (jump.Step(boat))
            {
                heights.Add(jump.Height);
            }

            Assert.Equal((1008, 900), boat.Position);
            Assert.InRange(heights.Max(), 15, 30);
            Assert.Equal(0, jump.Height);
            // The slowest, at 3 pixels a frame, takes 33
            Assert.InRange(heights.Count, 20, 35);
            Assert.All(heights.Zip(heights.Skip(1)), pair => Assert.True(MathF.Abs(pair.First - pair.Second) < 6));
        }
    }

    [Fact]
    public void NothingReachesARiderInTheAirNorTheyIt()
    {
        var round = Round(3, [North]);
        var (flyer, under, thrower) = (round.Riders[0], round.Riders[1], round.Riders[2]);
        Put(flyer, 1000, 999, 0, 1.5f);
        flyer.Balls = flyer.Dives = 1;
        // In the way of the jump, and ramming
        Put(under, 1000, 940, 180, 0);
        Put(thrower, 1000, 1060, 0, 0);
        thrower.Balls = 1;
        round.Step([BoatRace.KeyA, 0, 0]);
        Assert.NotNull(flyer.Jump);
        float health = flyer.Health;
        for (int frame = 0; flyer.Jump is not null; frame++)
        {
            Assert.True(frame < 120);
            bool even = frame % 2 == 0;
            round.Step([even ? (ushort)(Royale.KeyThrow | Royale.KeyDive | Royale.KeyRam) : (ushort)0, even ? Royale.KeyRam : (ushort)0, even ? Royale.KeyThrow : (ushort)0]);
            Assert.NotEqual(0, round.TargetFor(thrower)?.Id ?? -1);
        }

        Assert.Equal((health, 1, 1, false), (flyer.Health, flyer.Balls, flyer.Dives, flyer.IsRamming));
        // The ball thrown meanwhile went to the rider on the water
        Assert.Equal(thrower.Id, under.LastHitBy);
    }

    [Fact]
    public void ALandingBoostsTheRiderAndTheRampIsDownForWhoeverFollows()
    {
        var round = Round(2, [North]);
        var (first, second) = (round.Riders[0], round.Riders[1]);
        Put(first, 1000, 999, 0, 1.5f);
        round.Step([BoatRace.KeyA, 0]);
        Assert.NotNull(first.Jump);
        while (first.Jump is not null)
        {
            Put(second, 1000, 999, 0, 1.5f);
            round.Step([BoatRace.KeyA, 0]);
            Assert.Null(second.Jump);
        }

        Assert.True(first.Boat.BoostFrames > 0);
        Assert.Equal(0, first.Boat.Boosts);
        while (round.SunkFrames(0) > 0)
        {
            Put(second, 3000, 3000, 0, 0);
            round.Step([0, 0]);
        }

        Assert.InRange(round.Frame, round.Settings.RampSinkFrames, round.Settings.RampSinkFrames + 2);
        Put(second, 1000, 999, 0, 1.5f);
        round.Step([0, 0]);
        Assert.NotNull(second.Jump);
    }

    [Fact]
    public void TheCircleNeverStopsAndKeepsAmongTheIslands()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var round = new Royale(Sea.IsWall, new RoyaleSettings { CountdownFrames = 0, Health = 1 << 24 }, seed, Ramps, Courses.Built.Walls.IsWall);
            round.Start(2, (200, 560, 1700, 1860));
            foreach (var stage in round.Settings.Stages)
            {
                var (from, to) = (round.Circle, round.NextCircle);
                Assert.Equal(stage.Frames, round.FramesToTurn);
                Assert.False(Courses.Built.Walls.IsWall((int)to.X, (int)to.Y));
                Assert.True((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y) > 40 * 40, $"seed {seed}, stage {round.Stage}");
                for (int frame = 0; frame < stage.Frames; frame++)
                {
                    float radius = round.Circle.Radius;
                    round.Step([0, 0]);
                    Assert.True(round.Circle.Radius < radius);
                }

                Assert.Equal(to, round.Circle);
            }

            Assert.Equal(0, round.Circle.Radius);
        }
    }

    [Fact]
    public void NoPickupFloatsInARamp()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var round = new Royale(Sea.IsWall, new RoyaleSettings(), seed, Ramps, Courses.Built.Walls.IsWall);
            round.Start(16, (200, 560, 1700, 1860));
            Assert.All(round.Pickups, pickup => Assert.DoesNotContain(Ramps, ramp => ramp.Covers(pickup.X, pickup.Y)));
        }
    }

    [Fact]
    public void EveryoneStartsAmongTheIslandsOffTheRampsAndApart()
    {
        foreach (int riders in new[] { 16, 50 })
        {
            // Few places have room for 50. The last three seeds found none when a ramp under a starting place ruled a middle out
            foreach (int seed in Enumerable.Range(1, 20).Concat([218, 252, 308]))
            {
                var round = new Royale(Sea.IsWall, new RoyaleSettings(), seed, Ramps, Courses.Built.Walls.IsWall);
                round.Start(riders, (200, 560, 1700, 1860));
                Assert.False(Courses.Built.Walls.IsWall((int)round.Circle.X, (int)round.Circle.Y), $"seed {seed}");
                Assert.All(round.Riders, rider => Assert.DoesNotContain(Ramps, ramp => ramp.Covers(rider.At.X, rider.At.Y)));
                Assert.All(round.Riders, a => Assert.All(round.Riders, b => Assert.True(a == b || Math.Abs(a.At.X - b.At.X) + Math.Abs(a.At.Y - b.At.Y) >= 10)));
            }
        }
    }

    [Fact]
    public void AnEvenBumpPushesBothRidersAlike()
    {
        var round = Round(2, []);
        Put(round.Riders[0], 1000, 1000, 0, 1.5f);
        Put(round.Riders[1], 1000, 992, 180, 1.5f);
        round.Step([0, 0]);
        Assert.InRange(round.Riders[0].Boat.Velocity.Z + round.Riders[1].Boat.Velocity.Z, -8, 8);
        Assert.Equal((1, 0), (round.Riders[0].LastHitBy, round.Riders[1].LastHitBy));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(14)]
    public void AHardShoveStopsAtAStripOfLand(int speed)
    {
        // One block of land across the way
        for (int start = 1000; start < 1008; start++)
        {
            var round = new Royale((_, y) => y is >= 976 and < 984, new RoyaleSettings { CountdownFrames = 0 }, 1);
            round.Start(2, (900, 1100, 1100, 1300));
            Put(round.Riders[0], 1000, start, 0, speed);
            Put(round.Riders[1], 1000, 1200, 0, 0);
            for (int frame = 0; frame < 30; frame++)
            {
                round.Step([0, 0]);
                Assert.True(round.Riders[0].At.Y >= 984);
            }
        }
    }

    [Fact]
    public void TheStormStillHurtsInTheAir()
    {
        var far = new Royale((_, _) => false, new RoyaleSettings { CountdownFrames = 0, StartRadius = 10 }, 1, [North]);
        far.Start(2, (3000, 3000, 3001, 3001));
        Put(far.Riders[0], 1000, 999, 0, 1.5f);
        far.Step([0, 0]);
        Assert.NotNull(far.Riders[0].Jump);
        float health = far.Riders[0].Health;
        far.Step([0, 0]);
        Assert.True(far.Riders[0].Health < health);
    }

    [Fact]
    public void TheSeaPastTheMapsIsOpenAndTheirLandIsNot()
    {
        // A course that is all wall, so whatever is open is the sea
        var walls = Courses.OpenWalls();
        walls.AsSpan(16).Clear();
        var sea = new OpenSea(new CourseWalls(walls), Courses.Read("course-maps.json"));
        // Blocks from the corner: south of Route 126, west of it, Route 126 itself, and past the course each way
        Assert.False(sea.IsWall(120 * 8, 180 * 8));
        Assert.False(sea.IsWall(40 * 8, 100 * 8));
        Assert.True(sea.IsWall(120 * 8, 100 * 8));
        Assert.False(sea.IsWall(-10, 100 * 8));
        Assert.False(sea.IsWall(120 * 8, 241 * 8));
        Assert.True(sea.IsWall(-(OpenSea.Margin + 1) * 8, 0));
        Assert.True(sea.IsWall(0, (240 + OpenSea.Margin) * 8));
    }

    [Fact]
    public void AFasterRiderPushesHarderThanTheyArePushed()
    {
        var round = Round(2, []);
        Put(round.Riders[0], 1000, 1008, 0, 1.4f);
        Put(round.Riders[1], 1000, 1000, 90, 0);
        round.Step([0, 0]);
        float given = -round.Riders[1].Boat.Velocity.Z / 256f, kept = -round.Riders[0].Boat.Velocity.Z / 256f;
        Assert.InRange(given, 1.8f, 2.2f);
        Assert.InRange(kept, -0.1f, 0.1f);
    }

    [Fact]
    public void TheSameSeedAndKeysGiveTheSameRound()
    {
        Assert.Equal(Play(), Play());

        static string Play()
        {
            var round = new Royale(Sea.IsWall, new RoyaleSettings { CountdownFrames = 0 }, 7, Ramps, Courses.Built.Walls.IsWall);
            round.Start(16, (200, 560, 1700, 1860));
            var pilots = Enumerable.Range(0, 16).Select(i => new RoyalePilot(8 + i)).ToArray();
            var log = new List<string>();
            for (int frame = 0; frame < 60 * 60 * 6 && !round.IsOver; frame++)
            {
                round.Step([.. round.Riders.Select(rider => pilots[rider.Id].Keys(round, rider))]);
                log.AddRange(round.Events.Select(e => $"{frame}: {e}"));
                Assert.All(round.Riders, rider => Assert.True(rider.IsOut || rider.Jump is not null || !Sea.IsWall(rider.Boat.Position.X, rider.Boat.Position.Y)));
            }

            Assert.True(round.IsOver);
            Assert.Contains(log, line => line.EndsWith("lands", StringComparison.Ordinal));
            return string.Join('\n', log);
        }
    }

    // A rider at top speed, with what the engine has built up; the boat's top speed without it is 1.5
    private static void RunUp(Royale round, int rider)
    {
        var keys = new ushort[round.Riders.Count];
        keys[rider] = BoatRace.KeyA;
        for (int frame = 0; frame < 400; frame++)
        {
            round.Step(keys);
        }

        Assert.InRange(Speed(round.Riders[rider]), 2.4f, 2.8f);
    }

    private static float Speed(RoyaleRider rider) => MathF.Sqrt(rider.Boat.Velocity.SquaredLength / 256f);

    // Whether a rider still has their built-up speed after driving on for a second and a half
    private static bool KeepsSpeed(Royale round, int rider)
    {
        var keys = new ushort[round.Riders.Count];
        keys[rider] = BoatRace.KeyA;
        for (int frame = 0; frame < 90; frame++)
        {
            round.Step(keys);
        }

        return Speed(round.Riders[rider]) > 2.2f;
    }

    [Fact]
    public void ARamCatchesARiderAtTopSpeedAndTakesTheirSpeed()
    {
        var round = Round(2, []);
        RunUp(round, 0);
        var (ahead, behind) = (round.Riders[0], round.Riders[1]);
        var (x, y) = ahead.At;
        Put(behind, x, y + 45, 0, 2.6f);
        for (int frame = 0; frame < round.Settings.RamFrames && ahead.Health == round.Settings.Health; frame++)
        {
            round.Step([BoatRace.KeyA, (ushort)(BoatRace.KeyA | (frame == 0 ? Royale.KeyRam : 0))]);
        }

        Assert.Equal(round.Settings.Health - round.Settings.RamDamage, ahead.Health);
        Put(behind, 4000, 4000, 0, 0);
        Assert.False(KeepsSpeed(round, 0));
    }

    [Fact]
    public void ABallReachesABoostedRiderAndTakesTheirSpeed()
    {
        var round = Round(2, []);
        RunUp(round, 0);
        var (ahead, thrower) = (round.Riders[0], round.Riders[1]);
        ahead.Boat.AddBoost();
        thrower.Balls = 1;
        var (x, y) = ahead.At;
        Put(thrower, x, y + 100, 0, 0);
        round.Step([BoatRace.KeyA | BoatRace.KeyBoost, Royale.KeyThrow]);
        Assert.True(thrower.ThrewNow);
        // In a second and a half: a slower ball would only catch up long after the boost
        for (int frame = 0; frame < 90 && ahead.Health == round.Settings.Health; frame++)
        {
            round.Step([BoatRace.KeyA, 0]);
            Assert.False(thrower.ThrewNow);
        }

        Assert.Equal(round.Settings.Health - round.Settings.BallDamage, ahead.Health);
        Assert.False(KeepsSpeed(round, 0));
    }

    [Fact]
    public void AnElectrodeLandsAheadOfABoostedThrowerAndTakesTheSpeedOfWhoeverRunsIntoIt()
    {
        var round = Round(2, []);
        for (int frame = 0; frame < 400; frame++)
        {
            round.Step([BoatRace.KeyA, BoatRace.KeyA]);
        }

        var (thrower, next) = (round.Riders[0], round.Riders[1]);
        thrower.Boat.AddBoost();
        thrower.Electrodes = 1;
        round.Step([BoatRace.KeyA | BoatRace.KeyBoost | Royale.KeyElectrode, BoatRace.KeyA]);
        while (round.Electrodes[0].Flying)
        {
            round.Step([BoatRace.KeyA, BoatRace.KeyA]);
        }

        var electrode = round.Electrodes[0];
        Assert.InRange(thrower.At.Y - electrode.Y, 10, 60);
        next.Boat.Ship = new Vec((int)(electrode.X * 256), 0, (int)((electrode.Y + 40) * 256));
        for (int frame = 0; frame < 60 && next.Health == round.Settings.Health; frame++)
        {
            round.Step([BoatRace.KeyA, BoatRace.KeyA]);
        }

        Assert.Equal(round.Settings.Health - round.Settings.ElectrodeDamage, next.Health);
        Assert.Empty(round.Electrodes);
        // Out of the way of the rider it stopped. Once the slowing is over, one who still had their built-up speed would be back to 2.5
        Put(thrower, 4000, 4000, 0, 0);
        for (int frame = 0; frame < 220; frame++)
        {
            round.Step([0, BoatRace.KeyA]);
        }

        Assert.InRange(Speed(next), 1.5f, 2.4f);
    }

    [Fact]
    public void ARiderWhoDriftsOntoARampDoesNotDriftAsTheyLand()
    {
        var round = Round(1, [North]);
        var rider = round.Riders[0];
        Put(rider, 1000, 1010, 0, 2.6f);
        while (rider.Jump is null)
        {
            round.Step([BoatRace.KeyA | BoatRace.KeyB | BoatRace.KeyRight]);
        }

        Assert.True(rider.Boat.IsDrifting);
        while (rider.Jump is not null)
        {
            Assert.False(rider.IsDrifting);
            round.Step([0]);
        }

        Assert.False(rider.IsDrifting);
        round.Step([0]);
        Assert.False(rider.IsDrifting);
    }

    [Theory]
    [InlineData(4f, false)]
    [InlineData(3.1f, true)]
    public void ABumpFromBehindTakesARidersSpeedAndABrushDoesNot(float speed, bool isKept)
    {
        var round = Round(2, []);
        RunUp(round, 0);
        var (x, y) = round.Riders[0].At;
        Put(round.Riders[1], x, y + 9, 0, speed);
        round.Step([BoatRace.KeyA, 0]);
        Assert.Equal(1, round.Riders[0].LastHitBy);
        Put(round.Riders[1], 4000, 4000, 0, 0);
        Assert.Equal(isKept, KeepsSpeed(round, 0));
    }

    [Fact]
    public void ARamWhileDriftingGoesForItsTarget()
    {
        var round = Round(2, []);
        RunUp(round, 1);
        var (target, rammer) = (round.Riders[0], round.Riders[1]);
        var (x, y) = rammer.At;
        Put(target, x + 20, y - 40, 0, 0);
        ushort drift = BoatRace.KeyA | BoatRace.KeyB | BoatRace.KeyRight;
        round.Step([0, (ushort)(drift | Royale.KeyRam)]);
        Assert.True(rammer.IsDrifting);
        for (int frame = 0; frame < round.Settings.RamFrames && target.Health == round.Settings.Health; frame++)
        {
            round.Step([0, drift]);
        }

        Assert.Equal(round.Settings.Health - round.Settings.RamDamage, target.Health);
    }

    private static Royale Round(int riders, IReadOnlyList<Ramp> ramps)
    {
        var round = new Royale((_, _) => false, new RoyaleSettings { CountdownFrames = 0, StartRadius = 5000, DivePickups = 0, BallPickups = 0, ElectrodePickups = 0, BoostPickups = 0 }, 1, ramps);
        round.Start(riders, (1000, 1000, 1001, 1001));
        for (int i = 0; i < riders; i++)
        {
            Put(round.Riders[i], 3000 + i * 100, 3000, 0, 0);
        }

        return round;
    }

    private static void Put(RoyaleRider rider, float x, float y, int heading, float speed) => Set(rider.Boat, x, y, heading, speed);

    private static BoatRace Boat(float x, float y, int heading, float speed, Func<int, int, bool>? isWall = null)
    {
        var boat = new BoatRace(isWall ?? ((_, _) => false));
        Set(boat, x, y, heading, speed);
        return boat;
    }

    private static void Set(BoatRace boat, float x, float y, int heading, float speed)
    {
        boat.Reset((int)x, (int)y, heading);
        var (sin, cos) = MathF.SinCos(heading * MathF.PI / 180);
        boat.Velocity = new Vec((int)(sin * speed * 256), 0, (int)(-cos * speed * 256));
    }
}
