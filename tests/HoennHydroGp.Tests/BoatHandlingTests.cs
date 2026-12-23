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
        Steps(boat, BoatRace.KeyA, 20);
        Assert.InRange(Slide(boat), 0, 10);
        Assert.InRange(Speed(boat), before * 0.98, before * 1.02);
    }

    [Fact]
    public void ADriftSlidesMoreThanATurn()
    {
        BoatRace turning = AtFullSpeed(), drifting = AtFullSpeed();
        Steps(turning, BoatRace.KeyA | BoatRace.KeyRight, 60);
        Steps(drifting, BoatRace.KeyA | BoatRace.KeyRight | BoatRace.KeyB, 60);
        Assert.True(Slide(drifting) > Slide(turning) * 1.5);
    }

    [Fact]
    public void AStickALittleOffItsMiddleStillBrakes()
    {
        var boat = AtFullSpeed();
        Steps(boat, (ushort)(BoatRace.KeyA | BoatRace.KeyB | BoatRace.Steer(1)), 120);
        Assert.InRange(Speed(boat), 0, 20);
        Assert.InRange(boat.CameraDegrees, 5, 90);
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
        Assert.Equal(80, turned[4], 2.0);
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
