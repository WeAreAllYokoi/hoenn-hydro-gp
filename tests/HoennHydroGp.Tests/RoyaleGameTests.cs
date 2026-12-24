using EmeraldExpansion.Mods.WaterRace;
using EmeraldExpansion.Sdk.MiniGames;
using Xunit;

namespace HoennHydroGp.Tests;

/// <summary>The battle royale as a server's round runs it, and what the riders' PCs are told.</summary>
public class RoyaleGameTests
{
    // IGameViews.MaxState: a view is never sent more in one frame
    private const int MostBytes = 2048;

    private const ushort Drift = BoatRace.KeyA | BoatRace.KeyB | BoatRace.KeyRight;
    private const RiderDoing Everything = (RiderDoing)1023;

    private static readonly RoyaleCourse Course = new(Courses.Built.Walls, Courses.Read("course-maps.json"), Courses.Read("ramps.json"));
    private static readonly IReadOnlyList<Ramp> Ramps = Ramp.Read(Courses.Read("ramps.json"), Courses.Built.Walls);

    private static (Royale Round, RoyaleGame Game) New(int riders, RoyaleSettings? settings = null, int seed = 1)
    {
        var round = Course.Round(settings ?? new RoyaleSettings { CountdownFrames = 0 }, seed);
        return (round, new RoyaleGame(round, riders, RoyaleCourse.Area));
    }

    [Fact]
    public void AFrameReadsBackAsItWasSent()
    {
        var (round, game) = New(16, new RoyaleSettings { CountdownFrames = 5, StartBalls = 3, StartDives = 2, StartElectrodes = 1, StartBoosts = 3 });
        var pilots = Enumerable.Range(0, 16).Select(i => new RoyalePilot(i)).ToArray();
        var controls = new RoyaleControls[16];
        RiderDoing seen = 0;
        for (int frame = 0; frame < 3000 && !game.IsOver; frame++)
        {
            foreach (var (i, pilot) in pilots.Index())
            {
                // The first drifts and fires the turbo, which the pilots don't
                int keys = round.Riders[i].IsOut ? 0 : pilot.Keys(round, round.Riders[i]) | (i > 0 ? 0 : frame < 200 ? Drift : frame == 200 ? BoatRace.KeyBoost : 0);
                controls[i] = Press(controls[i], (ushort)keys);
            }

            game.Step(controls);
            var shot = game.Snapshot(controls, isWaiting: false);
            var (read, own, leaving, end) = RoyaleFrame.Unpack(shot.For(3, LeaveQuestion.No));
            Assert.Null(end);
            Assert.Equal(LeaveQuestion.No, leaving);
            Assert.Equal((shot.Frame.Phase, shot.Frame.Clock, shot.Frame.Countdown, shot.Frame.FramesToTurn), (read.Phase, read.Clock, read.Countdown, read.FramesToTurn));
            Assert.Equal(shot.Frame.Sunk, read.Sunk);
            Assert.Equal(shot.Own[3].Boat, own.Boat);
            Assert.Equal(shot.Own[3] with { Boat = [] }, own with { Boat = [] });
            Assert.Equal(shot.Frame.Things.Count, read.Things.Count);
            foreach (var (sent, got) in shot.Frame.Things.OrderBy(thing => thing.Kind).Zip(read.Things.OrderBy(thing => thing.Kind)))
            {
                Assert.Equal(sent.Kind, got.Kind);
                AssertNear((sent.X, sent.Y, 0), (got.X, got.Y, 0));
            }

            AssertNear(shot.Frame.Circle, read.Circle);
            AssertNear(shot.Frame.Next, read.Next);
            foreach (var (sent, got) in shot.Frame.Riders.Zip(read.Riders))
            {
                Assert.InRange(got.X - sent.X, -0.07f, 0.07f);
                Assert.InRange(got.Y - sent.Y, -0.07f, 0.07f);
                Assert.InRange(got.Height - sent.Height, -0.26f, 0.26f);
                Assert.Equal(sent with { X = 0, Y = 0, Height = 0 }, got with { X = 0, Y = 0, Height = 0 });
                seen |= got.Doing;
            }
        }

        Assert.Contains(round.Riders, rider => rider.IsOut);
        // There's no shore to hit without a built course's walls
        Assert.Equal(Everything, Courses.Built == Courses.OpenSea ? seen | RiderDoing.BumpedNow : seen);

        static void AssertNear((float X, float Y, float Radius) sent, (float X, float Y, float Radius) got)
        {
            Assert.InRange(got.X - sent.X, -0.07f, 0.07f);
            Assert.InRange(got.Y - sent.Y, -0.07f, 0.07f);
            Assert.InRange(got.Radius - sent.Radius, -0.07f, 0.07f);
        }
    }

    [Fact]
    public void TheMostRidersFitInAFrameWhateverHappensAndHoweverTheServerIsSet()
    {
        var (frame, sent) = Largest(ridersIn: 50);
        Assert.InRange(sent.Length, 1500, MostBytes);
        var read = RoyaleFrame.Unpack(sent).Frame;
        Assert.Equal(frame.Things.Count, read.Things.Count);
        Assert.Equal(frame.Riders, read.Riders);
    }

    // What the first rider is sent with everyone still in boosting and in the air at once, every ball held thrown, every pickup showing, every ramp down, and as
    // many Electrode as may float, one of them still in the air
    private static (RoyaleFrame Frame, byte[] Sent) Largest(int ridersIn)
    {
        var settings = RoyaleSettings.From(new ModSettings("max"));
        Assert.Equal(50, settings.MaxRiders);
        Thing[] things =
        [
            .. Many(ThingKind.ThrownBall, settings.MaxRiders * settings.BallsHeld), .. Many(ThingKind.ThrownElectrode, settings.MostElectrodes - 1),
            .. Many(ThingKind.FlyingElectrode, 1),
            .. Many(ThingKind.Dive, settings.DivePickups), .. Many(ThingKind.Ball, settings.BallPickups), .. Many(ThingKind.Boost, settings.BoostPickups),
            .. Many(ThingKind.Electrode, settings.ElectrodePickups),
        ];
        var frame = new RoyaleFrame(RacePhase.Racing, 1 << 20, 0, 3000, (1000, 1000, 370), (1000, 1000, 310),
            [.. Enumerable.Range(0, settings.MaxRiders).Select(i => i < ridersIn ? new RiderNow(false, 0, i, i, 359, Everything, -28, 0, 255, 60) : new RiderNow(true, i + 1))],
            things, [.. Enumerable.Range(0, Ramps.Count).Select(ramp => (ramp, 300))]);
        var own = new RiderOwn(uint.MaxValue, 100, 2, 3, 1, 60, 24, 49, 90, new JumpNow(28, 1, 2, 3, 40), [.. Enumerable.Repeat(int.MinValue, BoatRace.SavedSize)]);
        return (frame, [.. frame.Pack(), .. RoyaleFrame.Pack(own, LeaveQuestion.Yes)]);

        static IEnumerable<Thing> Many(ThingKind kind, int count) => Enumerable.Repeat(new Thing(kind, 1000, 1000), count);
    }

    [Fact]
    public void TheEndReadsBackAsItWasSentAndFits()
    {
        var (_, game) = New(50);
        var end = new RoyaleEnd([.. Enumerable.Range(0, 50).Select(i => new RoyaleResult(49 - i, i < 2 ? 1 : i < 48 ? i + 1 : 0, i < 2 ? null : i == 5 ? RoyaleEnd.MostPoints : 0))],
            SharedTie.Asked, 48, LeaveQuestion.No);
        byte[] sent = game.Snapshot(new RoyaleControls[50], isWaiting: false).For(7, LeaveQuestion.None, end);
        var read = RoyaleFrame.Unpack(sent).End;
        Assert.NotNull(read);
        Assert.Equal(end.Results, read.Results);
        Assert.Equal((end.Tie, end.Other, end.Answer), (read.Tie, read.Other, read.Answer));
        // The last frame of a round has one rider still in, or none, and may have all else there is
        Assert.InRange(Largest(ridersIn: 1).Sent.Length + end.Pack().Length, 1500, MostBytes);
        Assert.Equal(-1, RoyaleFrame.Unpack(game.Snapshot(new RoyaleControls[50], false).For(0, LeaveQuestion.None, new RoyaleEnd([]))).End?.Other);
    }

    [Theory]
    [InlineData("10, 8,6", new[] { 10, 8, 6 })]
    [InlineData(" ", new int[0])]
    [InlineData("65534,0", new[] { 65534, 0 })]
    [InlineData("10, 8,", null)]
    [InlineData("10, -8", null)]
    [InlineData("65535", null)]
    [InlineData("ten", null)]
    [InlineData("1.5", null)]
    public void ThePointsAreReadAsTheServersOwnerWroteThem(string written, int[]? points)
    {
        var chosen = new ModSettings("default") { Texts = { ["royale-points"] = written } };
        Assert.Equal(points, RoyaleSettings.From(chosen).Points);
    }

    [Fact]
    public void WithTieBattlesOffNobodyIsAsked()
    {
        Assert.Null(RoyaleSettings.From(new ModSettings("default") { Texts = { ["tie-battles"] = "Off" } }).TieAnswer);
    }

    [Fact]
    public void AServersOwnSettingsReachTheRound()
    {
        var chosen = RoyaleSettings.From(new ModSettings("default", ("royale-minutes", 13), ("circle-damage", 10), ("fewest-riders", 20), ("most-riders", 10), ("tie-answer", 40)));
        Assert.Equal(13 * 60 * 60, chosen.Stages.Sum(stage => stage.Frames));
        Assert.Equal([0.2f, 0.4f, 0.6f, 1, 1.5f, 2.5f], chosen.Stages.Select(stage => MathF.Round(stage.DamagePerSecond, 3)));
        Assert.Equal((20, 20), (chosen.MinRiders, chosen.MaxRiders));
        Assert.Equal(TimeSpan.FromSeconds(40), chosen.TieAnswer);
        var least = RoyaleSettings.From(new ModSettings("min"));
        Assert.Equal((0, 0, 0, 0, 0), (least.RamDamage, least.BallDamage, least.ElectrodeDamage, least.RamCooldownFrames, least.DivesHeld));
    }

    [Theory]
    [InlineData("min")]
    [InlineData("max")]
    public void ARoundEndsHoweverTheServerIsSet(string value)
    {
        // The most health to lose and to get back. With the rest at its least, damage outside the circle too, that's the slowest end there is
        var settings = RoyaleSettings.From(new ModSettings(value, ("royale-minutes", 1), ("health", 1000), ("elimination-health", 1000)));
        var (round, game) = New(16, settings);
        var pilots = Enumerable.Range(0, 16).Select(i => new RoyalePilot(i)).ToArray();
        var controls = new RoyaleControls[16];
        int frames = 0;
        for (; !game.IsOver && frames < 60 * 60 * 60; frames++)
        {
            foreach (var (i, pilot) in pilots.Index())
            {
                controls[i] = Press(controls[i], round.Riders[i].IsOut ? (ushort)0 : pilot.Keys(round, round.Riders[i]));
            }

            game.Step(controls);
        }

        Assert.True(game.IsOver, $"still {round.RidersLeft} riders after {frames / 3600} minutes");
    }

    [Fact]
    public void ARoundHasTheCoursesRampsAndItsCircleStartsAmongTheIslands()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var (round, _) = New(16, seed: seed);
            Assert.Equal(Ramps.Count, round.Ramps.Count);
            Assert.False(Courses.Built.Walls.IsWall((int)round.Circle.X, (int)round.Circle.Y));
        }

        Assert.Empty(new RoyaleCourse(Courses.Built.Walls, Courses.Read("course-maps.json"), null).Round(new RoyaleSettings(), 1).Ramps);
    }

    [Fact]
    public void OnlySoManyThrownElectrodeFloatAndTheOldestGoes()
    {
        var (round, game) = New(2, new RoyaleSettings { CountdownFrames = 0, MostElectrodes = 2 });
        var controls = new RoyaleControls[2];
        List<ThrownElectrode> thrown = [];
        for (int i = 0; i < 3; i++)
        {
            round.Riders[0].Electrodes = 1;
            controls[0] = controls[0] with { Electrodes = i + 1 };
            game.Step(controls);
            thrown.Add(round.Electrodes[^1]);
            game.Step(controls);
        }

        Assert.Equal(thrown[1..], round.Electrodes);
    }

    [Fact]
    public void WithNoElectrodeAllowedAThrownOneIsGoneAtOnce()
    {
        var (round, game) = New(2, new RoyaleSettings { CountdownFrames = 0, StartElectrodes = 1, MostElectrodes = 0 });
        game.Step([default(RoyaleControls) with { Electrodes = 1 }, default]);
        Assert.Equal(0, round.Riders[0].Electrodes);
        Assert.Empty(round.Electrodes);
    }

    [Fact]
    public void ABoostPressedBetweenFramesGoesOff()
    {
        var (round, game) = New(2, new RoyaleSettings { CountdownFrames = 0, StartBoosts = 2 });
        game.Step([default(RoyaleControls) with { Held = BoatRace.KeyA, Boosts = 1 }, default]);
        Assert.True(round.Riders[0].Boat.BoostFrames > 0);
        Assert.Equal(1, round.Riders[0].Boat.Boosts);
        // Only the count fires one, not the key among those held
        game.Step([default, default(RoyaleControls) with { Held = BoatRace.KeyA | BoatRace.KeyBoost }]);
        Assert.Equal(2, round.Riders[1].Boat.Boosts);
    }

    [Fact]
    public void AServersDefaultSettingsAreTheRoundsOwn()
    {
        var (own, chosen) = (new RoyaleSettings(), RoyaleSettings.From(new ModSettings("default")));
        Assert.Equal(own.Stages, chosen.Stages);
        Assert.Equal(own.Points, chosen.Points);
        Assert.Equal(own, chosen with { Stages = own.Stages, Points = own.Points });
    }

    [Fact]
    public void APressCountsOnceHoweverOftenItIsSeen()
    {
        var (round, game) = New(2, new RoyaleSettings { CountdownFrames = 0, StartDives = 2, DiveFrames = 1 });
        var none = new RoyaleControls();
        game.Step([none with { Dives = 1 }, none]);
        game.Step([none with { Dives = 1 }, none]);
        game.Step([none with { Dives = 1 }, none]);
        Assert.Equal(1, round.Riders[0].Dives);
        game.Step([none with { Dives = 2 }, none]);
        Assert.Equal(0, round.Riders[0].Dives);
    }

    [Fact]
    public void TwoPressesBetweenFramesBothCountAndThoseInTheCountdownDoNot()
    {
        var (round, game) = New(2, new RoyaleSettings { CountdownFrames = 1, StartDives = 2, DiveFrames = 1 });
        var early = default(RoyaleControls) with { Dives = 2 };
        for (int frame = 0; frame < 10; frame++)
        {
            game.Step([early, default]);
        }

        Assert.Equal(2, round.Riders[0].Dives);
        for (int frame = 0; frame < 6; frame++)
        {
            game.Step([early with { Dives = 4 }, default]);
        }

        Assert.Equal(0, round.Riders[0].Dives);
    }

    [Fact]
    public void LeavingWhileInGivesNoPlaceAndLeavingAfterwardsKeepsIt()
    {
        var (round, game) = New(4);
        game.Leave(2);
        round.Riders[1].Health = 0;
        game.Step(new RoyaleControls[4]);
        game.Leave(1);
        Assert.False(game.IsOver);
        round.Riders[3].Health = 0;
        game.Step(new RoyaleControls[4]);
        Assert.True(game.IsOver);
        Assert.Equal([(0, 1), (3, 2), (1, 3), (2, null)], game.Results().Select(result => (result.Player, result.Place)));
        Assert.Equal(RacePhase.Over, game.Snapshot(new RoyaleControls[4], isWaiting: false).Frame.Phase);
    }

    [Fact]
    public void TheLastRiderStillInWinsWhenTheOthersLeave()
    {
        var (_, game) = New(3, new RoyaleSettings());
        game.Leave(0);
        game.Leave(1);
        Assert.True(game.IsOver);
        Assert.Equal((2, 1), (game.Results()[0].Player, game.Results()[0].Place));
    }

    // A player's controls after a frame with these keys, counting the ones that weren't held before
    private static RoyaleControls Press(RoyaleControls before, ushort keys) => new((ushort)(keys & 0xFF), before.Rams + On(keys, Royale.KeyRam),
        before.Dives + On(keys, Royale.KeyDive), before.Throws + On(keys, Royale.KeyThrow), before.Electrodes + On(keys, Royale.KeyElectrode),
        before.Boosts + On(keys, BoatRace.KeyBoost), before.Number + 1);

    private static int On(ushort keys, ushort key) => (keys & key) != 0 ? 1 : 0;
}
