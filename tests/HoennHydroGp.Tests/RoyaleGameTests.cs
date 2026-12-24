using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

/// <summary>The battle royale as a server's round runs it, and what the riders' PCs are told.</summary>
public class RoyaleGameTests
{
    // IGameViews.MaxState: a view is never sent more in one frame
    private const int MostBytes = 2048;

    private const ushort Drift = BoatRace.KeyA | BoatRace.KeyB | BoatRace.KeyRight;
    private const RiderDoing Everything = (RiderDoing)1023;

    private static readonly OpenSea Sea = new(Courses.Built.Walls, Courses.Read("course-maps.json"));
    private static readonly IReadOnlyList<Ramp> Ramps = Ramp.Read(Courses.Read("ramps.json"), Courses.Built.Walls);
    private static readonly (int, int, int, int) Area = (200, 560, 1700, 1860);

    private static (Royale Round, RoyaleGame Game) New(int riders, RoyaleSettings? settings = null, int seed = 1)
    {
        var round = new Royale(Sea.IsWall, settings ?? new RoyaleSettings { CountdownFrames = 0 }, seed, Ramps, Courses.Built.Walls.IsWall);
        return (round, new RoyaleGame(round, riders, Area));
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
            var (read, own, leaving) = RoyaleFrame.Unpack(shot.For(3, LeaveQuestion.No));
            Assert.Equal(LeaveQuestion.No, leaving);
            Assert.Equal((shot.Frame.Phase, shot.Frame.Countdown, shot.Frame.FramesToTurn), (read.Phase, read.Countdown, read.FramesToTurn));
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
    public void FiftyRidersFitInAFrameWhateverHappens()
    {
        // Everyone boosting and in the air at once, every ball held thrown, every pickup showing, every ramp down, and as many Electrode as may float
        var settings = new RoyaleSettings();
        Thing[] things =
        [
            .. Many(ThingKind.ThrownBall, settings.MaxRiders * settings.BallsHeld), .. Many(ThingKind.ThrownElectrode, settings.MostElectrodes),
            .. Many(ThingKind.Dive, settings.DivePickups), .. Many(ThingKind.Ball, settings.BallPickups), .. Many(ThingKind.Boost, settings.BoostPickups),
            .. Many(ThingKind.Electrode, settings.ElectrodePickups),
        ];
        var frame = new RoyaleFrame(RacePhase.Racing, 0, 3000, (1000, 1000, 370), (1000, 1000, 310),
            [.. Enumerable.Range(0, settings.MaxRiders).Select(i => new RiderNow(false, 0, i, i, 359, Everything, -28, 0, 255, 60))],
            things, [.. Enumerable.Range(0, 40).Select(ramp => (ramp, 300))]);
        var own = new RiderOwn(uint.MaxValue, 100, 2, 3, 1, 60, [.. Enumerable.Repeat(int.MinValue, BoatRace.SavedSize)]);
        byte[] sent = [.. frame.Pack(), .. RoyaleFrame.Pack(own, LeaveQuestion.Yes)];
        Assert.InRange(sent.Length, 1500, MostBytes);
        var read = RoyaleFrame.Unpack(sent).Frame;
        Assert.Equal(things.Length, read.Things.Count);
        Assert.Equal(frame.Riders, read.Riders);

        static IEnumerable<Thing> Many(ThingKind kind, int count) => Enumerable.Repeat(new Thing(kind, 1000, 1000), count);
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
