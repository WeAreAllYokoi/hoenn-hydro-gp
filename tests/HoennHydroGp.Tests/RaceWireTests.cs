using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

public class RaceWireTests
{
    private static readonly RacerSprite Dot = new(2, 1, [0x001F, 0x7FFF], [1, 0]);

    [Fact]
    public void AnOpeningArrivesAsItWasSent()
    {
        RacerLook[] looks = [new("KAI", Dot, RacerSprite.Empty, Dot, Dot), new("RENÉ♀", Dot, Dot, Dot, RacerSprite.Empty)];
        var opening = RaceOpening.Unpack(new RaceOpening(1, looks).Pack());
        Assert.Equal((1, 2), (opening.Me, opening.Racers.Count));
        Assert.Equal(["KAI", "RENÉ♀"], opening.Racers.Select(racer => racer.Name));
        Assert.Equal((2, 1), (opening.Racers[1].Left.Width, opening.Racers[1].Left.Height));
        Assert.Equal(Dot.Colors, opening.Racers[0].Diver.Colors);
        Assert.Empty(opening.Racers[1].Diver.Pixels);
        Assert.Equal([255, 0, 0, 255, 0, 0, 0, 0], opening.Racers[0].Behind.ToRgba());
    }

    // Sixteen racers whose pictures don't pack at all must still fit what a view may open with
    [Fact]
    public void TheLargestOpeningFits()
    {
        var random = new Random(1);
        RacerSprite Noise(int height)
        {
            var pixels = new byte[32 * height];
            random.NextBytes(pixels);
            return new(32, height, [.. Enumerable.Range(0, 30).Select(i => (ushort)i)], [.. pixels.Select(pixel => (byte)(pixel % 31))]);
        }

        var looks = Enumerable.Range(0, 16).Select(i => new RacerLook("ABCDEFG", Noise(40), Noise(40), Noise(40), Noise(32))).ToList();
        Assert.InRange(new RaceOpening(0, looks).Pack().Length, 1, 64 * 1024);
    }

    [Fact]
    public void AFrameArrivesAsItWasSentAndFits()
    {
        var race = new SharedRace(Courses.OpenSea, 16, 14_400, 3);
        var pilots = Pilots(16);
        RaceFrame sent = race.Snapshot();
        int longest = 0;
        for (int i = 0; i < 6000; i++)
        {
            race.Step(Keys(race, pilots));
            sent = race.Snapshot();
            var own = new RacerOwn(uint.MaxValue - 1, LeaveQuestion.No, 3, 1, 59, race.Rider(5).Boat.Save());
            byte[] packed = [.. sent.Pack(), .. RaceFrame.Pack(own)];
            longest = Math.Max(longest, packed.Length);
            var (frame, mine) = RaceFrame.Unpack(packed);
            Assert.Equal((sent.Phase, sent.Clock), (frame.Phase, frame.Clock));
            Assert.Equal(sent.Racers, frame.Racers);
            Assert.Equal(sent.Pickups, frame.Pickups);
            Assert.Equal(sent.Balls.Count, frame.Balls.Count);
            Assert.All(sent.Balls.Zip(frame.Balls), ball => Assert.Equal(ball.First.X, ball.Second.X, 0.1f));
            Assert.Equal(own.Boat, mine.Boat);
            Assert.Equal((own.ControlsNumber, own.Leaving, own.Balls, own.Dives, own.DivingFrames),
                (mine.ControlsNumber, mine.Leaving, mine.Balls, mine.Dives, mine.DivingFrames));
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"the longest frame is {longest} bytes");
        Assert.InRange(longest, 1, 2 * 1024);
    }

    // A PC runs its own boat on from the server's: with the same keys it must go exactly where the server's goes
    [Fact]
    public void ALoadedBoatGoesTheSameWay()
    {
        var random = new Random(5);
        var walls = Courses.Built.Walls;
        BoatRace server = new(walls.IsWall), pc = new(walls.IsWall);
        var (x, y) = Courses.Built.Start(3);
        server.Reset(x, y, RaceCourse.StartDegrees);
        ushort keys = 0;
        for (int i = 0; i < 20_000; i++)
        {
            if (i % 8 == 0)
            {
                keys = (ushort)(random.Next(4) == 0 ? random.Next(ushort.MaxValue) : keys ^ BoatRace.KeyA);
            }

            if (random.Next(150) == 0)
            {
                server.AddBoost();
                server.Hit();
            }

            if (i % 40 == 0 || random.Next(150) == 0)
            {
                pc.Load(server.Save());
            }
            else if (pc.Boosts != server.Boosts || pc.Hits != server.Hits || pc.SpinFrames != server.SpinFrames)
            {
                // Boosts and hits come only from the server
                pc.Load(server.Save());
            }

            server.Step(keys);
            pc.Step(keys);
            Assert.Equal(server.Save(), pc.Save());
        }
    }

    [Fact]
    public void PlacesGoByTimeThenRingsThenHowNearTheNextIs()
    {
        var race = new SharedRace(Courses.OpenSea, 4, 14_400, 1);
        // On the grid the first is nearest the first ring
        Assert.Equal([1, 2, 3, 4], race.Snapshot().Racers.Select(racer => racer.Place));
        var pilots = Pilots(4);
        while (!race.IsOver)
        {
            race.Step(Keys(race, pilots));
            var places = race.Snapshot().Racers;
            Assert.Equal([1, 2, 3, 4], places.Select(racer => racer.Place).Order());
            Assert.True(places.OrderBy(racer => racer.Place).Where(racer => racer.FinishedAt == 0 && !racer.Doing.HasFlag(RacerDoing.Out)).Select(racer => -racer.Rings) is var rings
                && rings.SequenceEqual(rings.Order()));
        }

        Assert.Equal(race.Results().Where(result => result.Place is not null).Select(result => result.Racer),
            race.Snapshot().Racers.Index().Where(racer => racer.Item.FinishedAt > 0).OrderBy(racer => racer.Item.Place).Select(racer => racer.Index));
    }

    private static List<RacePilot> Pilots(int racers)
    {
        var rings = Courses.OpenSea.Rings.Select(ring => (ring.X, ring.Y)).ToList();
        return [.. Enumerable.Range(1, racers).Select(i => new RacePilot(rings, Courses.OpenSea.Walls.IsWall, i))];
    }

    private static ushort[] Keys(SharedRace race, List<RacePilot> pilots) =>
        [.. pilots.Select((pilot, i) => race.IsCountingDown ? (ushort)0 : pilot.Keys(race.Items, race.Rider(i), race.Frame))];
}
