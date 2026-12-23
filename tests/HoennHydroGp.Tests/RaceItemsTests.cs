// The race's items. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

public sealed class RaceItemsTests
{
    [Fact]
    public void ItemsFloatThreeAcrossOnOpenWaterInMoreRingsForMoreRacers()
    {
        var course = Courses.Built;
        int[] rings = [.. new[] { 2, 8, 16 }.Select(racers =>
        {
            var spots = course.ItemSpots(racers);
            Assert.All(spots.GroupBy(spot => spot.Ring), ring => Assert.Equal([-1, 0, 1], ring.Select(spot => spot.Across)));
            Assert.All(spots, spot => Assert.False(course.Walls.IsWall((int)spot.X, (int)spot.Y)));
            Assert.DoesNotContain(course.Rings.Count - 1, spots.Select(spot => spot.Ring));
            return spots.Count / 3;
        })];
        Assert.All(Enumerable.Range(1, 16), racers =>
        {
            // No racer meets an item in a ring other than its own
            Assert.DoesNotContain(course.ItemSpots(racers), spot => course.Rings.Index().Any(ring => ring.Index != spot.Ring
                && Math.Abs(ring.Item.X - spot.X) + Math.Abs(ring.Item.Y - spot.Y) < 30));
        });
        Assert.True(rings[0] >= 8 && rings[0] < rings[1] && rings[1] < rings[2]);
    }

    [Fact]
    public void ATakenItemComesBackInItsPlaceAfterFourSeconds()
    {
        var (items, racer, spot) = OnAnItem();
        items.Step([0], _ => false);
        Assert.Equal(1, racer.Balls + racer.Dives);
        racer.Boat.Reset(0, 0, 0);
        int gone = 0;
        for (; items.Pickups.All(pickup => items.SpotOf(pickup) != spot); gone++)
        {
            items.Step([0], _ => false);
        }

        Assert.Equal(4 * 60, gone, 1.0);
    }

    [Fact]
    public void ARacerFarBehindGetsTwoForOneButNoMoreThanTheyCanHold()
    {
        var (items, racer, _) = OnAnItem();
        items.Step([0], _ => true);
        Assert.Equal(2, racer.Balls + racer.Dives);
        foreach (var next in Courses.OpenSea.ItemSpots(1))
        {
            // Out of the last one's ring first
            racer.Boat.Reset((int)next.X, (int)next.Y + 100, 0);
            items.Step([0], _ => true);
            racer.Boat.Reset((int)next.X, (int)next.Y, 0);
            items.Step([0], _ => true);
        }

        Assert.Equal((3, 2), (racer.Balls, racer.Dives));
    }

    [Theory]
    [InlineData(-14, -1)]
    [InlineData(-4, 0)]
    [InlineData(0, 0)]
    [InlineData(4, 0)]
    [InlineData(7, 1)]
    public void DrivingStraightThroughARacerTakesTheItemNearestTheirWayAndOnlyThatOne(int way, int taken)
    {
        var (items, racer) = Through(way);
        Assert.Equal(1, racer.Balls + racer.Dives);
        Assert.Equal(new[] { -1, 0, 1 }.Where(across => across != taken), items.Pickups.Select(pickup => items.SpotOf(pickup).Across).Order());
    }

    [Fact]
    public void DrivingAlongTheItemsARacerTakesOnlyOne()
    {
        ItemSpot[] spots = [new(0, -1, 1000, 989), new(0, 0, 1000, 1000), new(0, 1, 1000, 1011)];
        for (int beside = -9; beside <= 9; beside++)
        {
            var items = new RaceItems((_, _) => false, spots, new RaceItemSettings(), 4);
            var racer = items.Add(new BoatRace((_, _) => false));
            items.Start();
            racer.Boat.Reset(1000 + beside, 1100, 0);
            for (int i = 0; i < 200; i++)
            {
                racer.Boat.Step(BoatRace.KeyA);
                items.Step([0], _ => false);
            }

            Assert.Equal(1, racer.Balls + racer.Dives);
        }
    }

    [Fact]
    public void ARacerWithNoRoomForABallTakesTheDiveBesideIt()
    {
        for (int way = -14; way <= 14; way++)
        {
            var (items, racer) = Through(way, balls: 3);
            Assert.Equal(3, racer.Balls);
            bool wasDiveInReach = Kinds(Through(200).Items).Any(item => item.Kind == PickupKind.Dive && Math.Abs(item.Across * 11 - way) < 9);
            Assert.True(!wasDiveInReach || racer.Dives == 1);
        }
    }

    [Fact]
    public void ARacerWhoStaysInARingTakesNoMoreThere()
    {
        var (items, racer, spot) = OnAnItem();
        for (int i = 0; i < 20 * 60; i++)
        {
            items.Step([0], _ => false);
        }

        Assert.Equal(1, racer.Balls + racer.Dives);
        racer.Boat.Reset((int)spot.X, (int)spot.Y + 100, 0);
        items.Step([0], _ => false);
        racer.Boat.Reset((int)spot.X, (int)spot.Y, 0);
        items.Step([0], _ => false);
        Assert.Equal(2, racer.Balls + racer.Dives);
    }

    private static IEnumerable<(PickupKind Kind, int Across)> Kinds(RaceItems items) => items.Pickups.Select(pickup => (pickup.Kind, items.SpotOf(pickup).Across));

    // A boat driven straight through three items, this far to the side of the middle one
    private static (RaceItems Items, ItemRider Racer) Through(int way, int balls = 0)
    {
        ItemSpot[] spots = [new(0, -1, 989, 1000), new(0, 0, 1000, 1000), new(0, 1, 1011, 1000)];
        var items = new RaceItems((_, _) => false, spots, new RaceItemSettings(), 4);
        var racer = items.Add(new BoatRace((_, _) => false));
        items.Start();
        racer.Balls = balls;
        racer.Boat.Reset(1000 + way, 1100, 0);
        for (int i = 0; i < 200; i++)
        {
            racer.Boat.Step(BoatRace.KeyA);
            items.Step([0], _ => false);
        }

        return (items, racer);
    }

    private static (RaceItems Items, ItemRider Racer, ItemSpot Spot) OnAnItem()
    {
        var spots = Courses.OpenSea.ItemSpots(1);
        var boat = new BoatRace((_, _) => false);
        var items = new RaceItems((_, _) => false, spots, new RaceItemSettings(), 1);
        var racer = items.Add(boat);
        items.Start();
        boat.Reset((int)spots[0].X, (int)spots[0].Y, 0);
        return (items, racer, spots[0]);
    }
}
