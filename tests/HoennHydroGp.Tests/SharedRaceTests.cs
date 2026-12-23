using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

public class SharedRaceTests
{
    private const int FourMinutes = 240 * SharedRace.FramesPerSecond;

    [Fact]
    public void EveryoneStartsOnOpenWaterBehindTheFirstRingAndApart()
    {
        var course = Courses.Built;
        var starts = Enumerable.Range(0, 16).Select(course.Start).ToList();
        Assert.All(starts, start => Assert.False(course.Walls.IsWall(start.X, start.Y)));
        Assert.All(starts, start => Assert.True(start.Y < course.Rings[0].Y));
        Assert.Equal(16, starts.Distinct().Count());
        Assert.Equal(12, starts[1].Y - starts[2].Y);
        Assert.Equal(15, starts[1].X - starts[0].X);
    }

    [Fact]
    public void OffTheCourseIsWall()
    {
        var walls = Courses.OpenSea.Walls;
        Assert.False(walls.IsWall(0, 0));
        Assert.True(walls.IsWall(-1, 0));
        Assert.True(walls.IsWall(walls.Width * 8, 0));
        Assert.True(walls.IsWall(0, walls.Height * 8));
        Assert.Throws<InvalidDataException>(() => new CourseWalls(Courses.OpenWalls()[..^1]));
    }

    [Fact]
    public void NobodyMovesBeforeGo()
    {
        var race = new SharedRace(Courses.OpenSea, 2, FourMinutes, 1);
        var start = race.Rider(0).At;
        for (int i = 0; i < SharedRace.CountdownFrames; i++)
        {
            Assert.True(race.IsCountingDown);
            race.Step([BoatRace.KeyA, BoatRace.KeyA]);
        }

        Assert.False(race.IsCountingDown);
        Assert.Equal((0, start), (race.Frame, race.Rider(0).At));
        Steps(race, 30, BoatRace.KeyA, 0);
        Assert.Equal(30, race.Frame);
        Assert.True(race.Rider(0).At.Y > start.Y);
    }

    [Fact]
    public void RingsCountInOrderAndThreeInARowEarnABoost()
    {
        var race = Started(1);
        MoveToRing(race, 0, 1);
        race.Step([0]);
        Assert.Equal(0, race.RingsPassed(0));
        for (int ring = 0; ring < 3; ring++)
        {
            Assert.Equal(0, race.Rider(0).Boat.Boosts);
            MoveToRing(race, 0, ring);
            race.Step([0]);
            Assert.Equal(ring + 1, race.RingsPassed(0));
        }

        Assert.Equal(1, race.Rider(0).Boat.Boosts);
    }

    [Fact]
    public void CrossingARingsLineBesideItStartsTheCountAgain()
    {
        var race = Started(1);
        MoveToRing(race, 0, 0);
        race.Step([0]);
        MoveToRing(race, 0, 1);
        race.Step([0]);
        var ring = Courses.OpenSea.Rings[2];
        // 40 pixels to the ring's side, 20 before its line and then 20 past it
        var (sin, cos) = MathF.SinCos(ring.Heading * MathF.PI / 180);
        foreach (int along in (int[])[-20, 20])
        {
            race.Rider(0).Boat.Reset((int)(ring.X + 40 * cos + along * sin), (int)(ring.Y + 40 * sin - along * cos), (int)ring.Heading);
            race.Step([0]);
        }

        MoveToRing(race, 0, 2);
        race.Step([0]);
        Assert.Equal((3, 0), (race.RingsPassed(0), race.Rider(0).Boat.Boosts));
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void ARacerFarBehindGetsTwoItemsForOneOnlyWhileTheFirstIsInTheRace(bool hasLeft, int items)
    {
        var race = Started(2);
        int itemRing = Courses.OpenSea.ItemSpots(2)[0].Ring;
        for (int ring = 0; ring < itemRing + 4; ring++)
        {
            MoveToRing(race, 0, ring);
            race.Step(new ushort[2]);
        }

        if (hasLeft)
        {
            race.Leave(0);
        }

        // The first took an item on their way: until it's back
        for (int i = 0; i < 5 * SharedRace.FramesPerSecond; i++)
        {
            race.Step(new ushort[2]);
        }

        for (int ring = 0; ring <= itemRing; ring++)
        {
            MoveToRing(race, 1, ring);
            race.Step(new ushort[2]);
        }

        Assert.Equal(items, race.Rider(1).Balls + race.Rider(1).Dives);
    }

    [Fact]
    public void PlacesGoByTimeAndRacersWhoFinishTogetherShareOne()
    {
        var race = Started(4);
        Finish(race, 2);
        int first = race.Frame;
        for (int ring = 0; ring < Courses.OpenSea.Rings.Count; ring++)
        {
            MoveToRing(race, 0, ring);
            MoveToRing(race, 3, ring);
            race.Step(new ushort[4]);
        }

        Assert.False(race.IsOver);
        Finish(race, 1);
        Assert.True(race.IsOver);
        Assert.Equal([(2, 1), (0, 2), (3, 2), (1, 4)], race.Results().Select(result => (result.Racer, result.Place ?? 0)));
        Assert.Equal([2, 4, 1, 2], race.Snapshot().Racers.Select(racer => racer.Place));
        Assert.Equal(first, race.Results()[0].Frames);
    }

    [Fact]
    public void LeavingLosesThePlaceUnlessTheRacerHasFinished()
    {
        var race = Started(3);
        Finish(race, 0);
        race.Leave(0);
        race.Leave(1);
        Assert.False(race.IsOver);
        Steps(race, 1, 0, 0, 0);
        Assert.False(race.IsOver);
        Finish(race, 2);
        Assert.True(race.IsOver);
        Assert.Equal([(0, 1), (2, 2), (1, null)], race.Results().Select(result => (result.Racer, result.Place)));
        Assert.Equal("-----", race.Results()[2].Time);
    }

    [Fact]
    public void TheRaceEndsWhenItsTimeIsUp()
    {
        var race = new SharedRace(Courses.OpenSea, 2, 100, 1);
        Steps(race, SharedRace.CountdownFrames + 99, 0, 0);
        Assert.False(race.IsOver);
        Steps(race, 5, 0, 0);
        Assert.Equal((true, 100), (race.IsOver, race.Frame));
        Assert.All(race.Results(), result => Assert.Null(result.Place));
    }

    [Theory]
    [InlineData(0, "0:00.00")]
    [InlineData(59, "0:00.98")]
    [InlineData(10_701, "2:58.35")]
    [InlineData(14_400, "4:00.00")]
    public void TimesReadAsTheClockDoes(int frames, string time) => Assert.Equal(time, new RaceResult(0, 1, frames).Time);

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(16)]
    public void TheSameControlsGiveTheSameRace(int racers)
    {
        const int seed = 20;
        var course = Courses.Built;
        var rings = course.Rings.Select(ring => (ring.X, ring.Y)).ToList();
        var pilots = Enumerable.Range(1, racers).Select(i => new RacePilot(rings, course.Walls.IsWall, seed + i)).ToList();
        var race = new SharedRace(course, racers, FourMinutes, seed);
        var controls = new List<ushort[]>();
        while (!race.IsOver)
        {
            var keys = new ushort[racers];
            for (int i = 0; i < racers && !race.IsCountingDown; i++)
            {
                keys[i] = pilots[i].Keys(race.Items, race.Rider(i), race.Frame);
            }

            controls.Add(keys);
            race.Step(keys);
        }

        var again = new SharedRace(course, racers, FourMinutes, seed);
        foreach (ushort[] keys in controls)
        {
            again.Step(keys);
        }

        Assert.True(again.IsOver);
        Assert.Equal(race.Results(), again.Results());
        foreach (var result in race.Results())
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"{result.Place} {result.Racer} {result.Time} ({race.RingsPassed(result.Racer)} rings)");
        }

        Assert.Equal(1, race.Results()[0].Place);
    }

    private static SharedRace Started(int racers)
    {
        var race = new SharedRace(Courses.OpenSea, racers, FourMinutes, 1);
        Steps(race, SharedRace.CountdownFrames, new ushort[racers]);
        return race;
    }

    private static void Steps(SharedRace race, int frames, params ushort[] keys)
    {
        for (int i = 0; i < frames; i++)
        {
            race.Step(keys);
        }
    }

    private static void MoveToRing(SharedRace race, int racer, int ring)
    {
        var (x, y, heading) = Courses.OpenSea.Rings[ring];
        // Reset drops the boosts, which these tests count, so only a boat with none is moved
        var boat = race.Rider(racer).Boat;
        if (boat.Boosts == 0)
        {
            boat.Reset((int)x, (int)y, (int)heading);
        }
        else
        {
            boat.Ship = new Vec((int)x << 8, 0, (int)y << 8);
        }
    }

    private static void Finish(SharedRace race, int racer)
    {
        for (int ring = race.RingsPassed(racer); ring < Courses.OpenSea.Rings.Count; ring++)
        {
            MoveToRing(race, racer, ring);
            race.Step(new ushort[4]);
        }
    }
}
