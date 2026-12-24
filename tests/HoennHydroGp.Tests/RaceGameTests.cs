using ADMG101.ModApi.Views;
using EmeraldExpansion.Mods.WaterRace;
using EmeraldExpansion.Sdk.MiniGames;
using Xunit;

namespace HoennHydroGp.Tests;

/// <summary>The race as a server's round runs it, and the question whether to leave.</summary>
public class RaceGameTests
{
    [Fact]
    public void WhoLeavesIsOutTheLastOneRacesOnAndNeitherGetsAPlace()
    {
        var race = new RaceGame(Courses.OpenSea, 2, 1);
        Frames(race, SharedRace.CountdownFrames + 10);
        race.Leave(0);
        Frames(race, 10);
        Assert.False(race.IsOver);
        race.Leave(1);
        Frames(race, 1);
        Assert.True(race.IsOver);
        Assert.Equal([new SharedGameResult(0, null, "-----"), new SharedGameResult(1, null, "-----")], race.Results());
    }

    [Fact]
    public void EachRacersPcIsToldTheRaceAndItsOwnBoat()
    {
        var race = new RaceGame(Courses.OpenSea, 2, 1);
        RaceKeys[] keys = [new(0, 5), new(BoatRace.KeyA, 9)];
        Assert.Equal(RacePhase.Waiting, race.Snapshot(keys, isWaiting: true).Frame.Phase);
        Frames(race, SharedRace.CountdownFrames);
        for (int frame = 0; frame < 60; frame++)
        {
            race.Step(keys);
        }

        var shot = race.Snapshot(keys, isWaiting: false);
        var (first, own) = RaceFrame.Unpack(shot.For(0, LeaveQuestion.None));
        var (second, other) = RaceFrame.Unpack(shot.For(1, LeaveQuestion.Yes));
        Assert.Equal((RacePhase.Racing, RacePhase.Racing), (first.Phase, second.Phase));
        Assert.Equal((5u, LeaveQuestion.None, 9u, LeaveQuestion.Yes), (own.ControlsNumber, own.Leaving, other.ControlsNumber, other.Leaving));
        Assert.Equal(shot.Own[1].Boat, other.Boat);
        // Only the second held the engine; the first bobs in place, in 256ths of a pixel
        var start = new RaceGame(Courses.OpenSea, 2, 1).Snapshot(keys, isWaiting: true).Frame.Racers;
        Assert.InRange(Math.Abs(second.Racers[0].Y - start[0].Y), 0, 256);
        Assert.InRange(Math.Abs(second.Racers[1].Y - start[1].Y), 10 * 256, 100 * 256);
    }

    [Theory]
    [InlineData(false, ViewButtons.Bottom, true)]
    [InlineData(true, ViewButtons.Bottom, false)]
    [InlineData(false, ViewButtons.Left, false)]
    [InlineData(false, ViewButtons.Start, false)]
    public void OnlyYesLeaves(bool movesToNo, ViewButtons answer, bool leaves)
    {
        var ask = new LeaveAsk();
        Assert.False(ask.Step(Press(ViewButtons.Bottom)));
        Assert.Equal(LeaveQuestion.None, ask.Now);
        ask.Step(Press(ViewButtons.Start));
        Assert.Equal(LeaveQuestion.Yes, ask.Now);
        if (movesToNo)
        {
            // Held, the stick moves once
            ask.Step(Press(ViewButtons.None, -1));
            ask.Step(Press(ViewButtons.None, -1));
            Assert.Equal(LeaveQuestion.No, ask.Now);
        }

        Assert.Equal(leaves, ask.Step(Press(answer)));
        Assert.Equal(LeaveQuestion.None, ask.Now);
    }

    private static ViewControls Press(ViewButtons buttons, float stickY = 0) => new(buttons,
        [.. Enumerable.Range(0, 13).Select(i => (int)buttons >> i & 1)], (0, stickY), (0, 0), 0, 0);

    private static void Frames(RaceGame race, int frames)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            race.Step(new RaceKeys[2]);
        }
    }
}
