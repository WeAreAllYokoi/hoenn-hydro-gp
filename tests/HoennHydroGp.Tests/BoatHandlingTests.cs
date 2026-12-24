// How the race's boat handles. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Views;
using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

public sealed class BoatHandlingTests
{
    [Theory]
    [InlineData(BoatRace.KeyRight)]
    [InlineData(BoatRace.KeyLeft)]
    public void OutOfATurnTheBoatSoonGoesWhereItPointsAtTheSameSpeed(ushort way)
    {
        var boat = AtFullSpeed();
        double before = Speed(boat);
        Steps(boat, (ushort)(BoatRace.KeyA | way), 90);
        Steps(boat, BoatRace.KeyA, 40);
        Assert.InRange(Slide(boat), 0, 10);
        Assert.InRange(Speed(boat), before * 0.98, before * 1.02);
    }

    [Fact]
    public void AtTopSpeedADriftTurnsFarSharperAtOnceEitherWayAndLosesNoSpeed()
    {
        BoatRace turning = AtFullSpeed(), drifting = AtFullSpeed();
        double before = Speed(drifting);
        Steps(turning, BoatRace.KeyA | BoatRace.KeyRight, 40);
        Steps(drifting, BoatRace.KeyA | BoatRace.KeyRight | BoatRace.KeyB, 40);
        Assert.InRange(drifting.CameraDegrees, turning.CameraDegrees * 2.3, turning.CameraDegrees * 3.0);
        Assert.InRange(Speed(drifting), before * 0.97, before * 1.2);
        Assert.InRange(Slide(drifting), 25, 45);

        // Over to the other side with the drift still held
        int right = drifting.CameraDegrees;
        Steps(drifting, BoatRace.KeyA | BoatRace.KeyLeft | BoatRace.KeyB, 40);
        Assert.InRange(Math.IEEERemainder(right - drifting.CameraDegrees, 360), 70, 85);
    }

    [Theory]
    [InlineData(10, 0, 1.0)]
    [InlineData(40, 1, 1.15)]
    [InlineData(80, 2, 1.25)]
    public void LettingGoOfADriftFiresABoostThatGrowsWithIt(int held, int charge, double faster)
    {
        var boat = AtFullSpeed();
        double before = Speed(boat), top = 0;
        Steps(boat, BoatRace.KeyA | BoatRace.KeyRight | BoatRace.KeyB, held);
        Assert.Equal(charge, boat.DriftCharge);
        for (int i = 0; i < 60; i++)
        {
            boat.Step(BoatRace.KeyA);
            Assert.Equal(i == 0 && charge > 0, boat.Fired);
            top = Math.Max(top, Speed(boat));
        }

        Assert.InRange(top, before * faster * 0.99, before * (faster + 0.15));
    }

    [Fact]
    public void HoldingADriftStraightAheadIsNoFasterAndLosesTheCharge()
    {
        BoatRace plain = AtFullSpeed(), held = AtFullSpeed();
        Steps(held, BoatRace.KeyA | BoatRace.KeyRight | BoatRace.KeyB, 80);
        Assert.Equal(2, held.DriftCharge);
        Steps(held, BoatRace.KeyA | BoatRace.KeyB, 100);
        Steps(plain, BoatRace.KeyA, 180);
        Assert.Equal(0, held.DriftCharge);
        Assert.InRange(Speed(held), Speed(plain) * 0.9, Speed(plain) * 1.005);
    }

    [Theory]
    [InlineData(24, 20, 1)]
    [InlineData(60, 20, 2)]
    [InlineData(80, 20, 2)]
    [InlineData(80, 21, 0)]
    public void AChargeLastsAThirdOfASecondStraightAhead(int held, int straight, int charge)
    {
        var boat = AtFullSpeed();
        Steps(boat, BoatRace.KeyA | BoatRace.KeyLeft | BoatRace.KeyB, held);
        Steps(boat, BoatRace.KeyA | BoatRace.KeyB, straight);
        Assert.Equal(charge, boat.DriftCharge);
        Steps(boat, BoatRace.KeyA, 1);
        Assert.Equal(charge > 0, boat.Fired);
    }

    [Fact]
    public void ADriftsBoostAfterATurboIsNoTurbo()
    {
        var boat = AtFullSpeed();
        for (int i = 0; i < 3; i++)
        {
            boat.AddBoost();
        }

        Steps(boat, BoatRace.KeyA | BoatRace.KeyBoost, 1);
        Assert.True(boat.Turbo);
        Steps(boat, BoatRace.KeyA, 120);
        Steps(boat, BoatRace.KeyA | BoatRace.KeyRight | BoatRace.KeyB, 40);
        Steps(boat, BoatRace.KeyA, 1);
        Assert.Equal((true, false), (boat.Fired, boat.Turbo));
    }

    [Fact]
    public void OnlyTheBoostButtonUsesABoost()
    {
        var boat = AtFullSpeed();
        boat.AddBoost();
        for (int tap = 0; tap < 6; tap++)
        {
            Steps(boat, 0, 3);
            Steps(boat, BoatRace.KeyA, 3);
        }

        Assert.Equal((1, 0), (boat.Boosts, boat.BoostFrames));
        Steps(boat, BoatRace.KeyA | BoatRace.KeyBoost, 1);
        Assert.Equal((0, true), (boat.Boosts, boat.Fired));
    }

    [Fact]
    public void TheBrakeWithTheEngineOffStopsTheBoat()
    {
        var boat = AtFullSpeed();
        Steps(boat, BoatRace.KeyB, 100);
        Assert.InRange(Speed(boat), 0, 50);
    }

    [Fact]
    public void TheBoatLeansAsFarAsItIsSteeredAndStaysThere()
    {
        var boat = AtFullSpeed();
        Steps(boat, BoatRace.KeyA | BoatRace.KeyRight, 20);
        for (int i = 0; i < 10; i++)
        {
            Assert.Equal(15, boat.AngleOffset);
            boat.Step(BoatRace.KeyA | BoatRace.KeyRight);
        }

        Steps(boat, (ushort)(BoatRace.KeyA | BoatRace.Steer(-4)), 20);
        Assert.Equal(-7, boat.AngleOffset);
    }

    [Fact]
    public void TheStickSteersAsFarAsItIsTilted()
    {
        int[] turned = [.. new[] { 0f, 0.1f, 0.5f, 0.7f, 1f }.Select(tilt =>
        {
            var boat = AtFullSpeed();
            Steps(boat, (ushort)(BoatRace.KeyA | RaceControls.Keys(new ViewControls(0, [], (tilt, 0), (0, 0), 0, 0))), 80);
            return boat.CameraDegrees;
        })];
        Assert.Equal([0, 0], turned[..2]);
        Assert.True(0 < turned[2] && turned[2] < turned[3] && turned[3] < turned[4]);
        Assert.Equal(57, turned[4], 2.0);
    }

    [Fact]
    public void AWallThrowsTheBoatBackAtAboutTwoThirdsOfItsSpeed()
    {
        var boat = new BoatRace((_, y) => y < 9_000);
        boat.Reset(10_000, 9_500, 0);
        double before = 0;
        for (int i = 0; i < 1000 && boat.Velocity.Z <= 0; i++)
        {
            before = Speed(boat);
            boat.Step(BoatRace.KeyA);
        }

        Assert.InRange(Speed(boat), before * 0.62, before * 0.7);
        Assert.InRange(Slide(boat), 178, 180);
    }

    [Fact]
    public void TheLongerTheEngineRunsTheFasterTheBoatAndTheWiderItTurns()
    {
        var boat = new BoatRace((_, _) => false);
        boat.Reset(10_000, 60_000, 0);
        double[] after = [.. Enumerable.Range(0, 10).Select(_ =>
        {
            Steps(boat, BoatRace.KeyA, 60);
            return Speed(boat);
        })];
        Assert.All(Enumerable.Range(1, 5), second => Assert.True(after[second] > after[second - 1]));
        Assert.Equal(after[7], after[9], after[7] * 0.02);
        Assert.InRange(after[9] / 374, 1.65, 1.85);

        // The same quarter turn, just after the usual top speed and at the highest
        var early = new BoatRace((_, _) => false);
        early.Reset(10_000, 60_000, 0);
        Steps(early, BoatRace.KeyA, 100);
        (int now, int then) = (boat.CameraDegrees, early.CameraDegrees);
        Steps(boat, BoatRace.KeyA | BoatRace.KeyRight, 60);
        Steps(early, BoatRace.KeyA | BoatRace.KeyRight, 60);
        Assert.InRange(boat.CameraDegrees - now, 35, (early.CameraDegrees - then) * 0.85);
    }

    [Fact]
    public void AWallTakesTheSpeedTheEngineHasBuiltUp()
    {
        bool isWall = false;
        var boat = new BoatRace((_, _) => isWall);
        boat.Reset(10_000, 60_000, 0);
        Steps(boat, BoatRace.KeyA, 400);
        double top = Speed(boat);
        isWall = true;
        Steps(boat, BoatRace.KeyA, 1);
        isWall = false;
        Steps(boat, BoatRace.KeyA, 120);
        Assert.InRange(Speed(boat), 0, top * 0.95);
        Steps(boat, BoatRace.KeyA, 240);
        Assert.InRange(Speed(boat), top * 0.98, top * 1.02);
    }

    private static BoatRace AtFullSpeed()
    {
        var boat = new BoatRace((_, _) => false);
        boat.Reset(10_000, 10_000, 0);
        Steps(boat, BoatRace.KeyA, 400);
        return boat;
    }

    private static void Steps(BoatRace boat, ushort keys, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            boat.Step(keys);
        }
    }

    private static double Speed(BoatRace boat) => Math.Sqrt((double)boat.Velocity.X * boat.Velocity.X + (double)boat.Velocity.Z * boat.Velocity.Z);

    // Degrees between where the boat points and where it goes
    private static double Slide(BoatRace boat)
    {
        double goes = Math.Atan2(boat.Velocity.X, -boat.Velocity.Z) * 180 / Math.PI;
        return Math.Abs(Math.IEEERemainder(goes - boat.CameraDegrees, 360));
    }
}
