using ADMG101.ModApi.Views;
using EmeraldExpansion.Mods.WaterRace;
using EmeraldExpansion.Sdk.MiniGames;
using Xunit;

namespace HoennHydroGp.Tests;

/// <summary>What a player's controls do in a battle royale on a server.</summary>
public class RoyaleSeatTests
{
    private static readonly ViewControls Nothing = Press(ViewButtons.None);

    private static ViewControls Press(ViewButtons buttons, float stickX = 0, float stickY = 0, float trigger = 0) => new(buttons,
        [.. Enumerable.Range(0, 13).Select(i => (int)buttons >> i & 1)], (stickX, stickY), (0, 0), 0, trigger);

    private static MiniGameTurn Frames(RoyaleSeat seat, int frames, bool isOut, bool isOver)
    {
        var turn = MiniGameTurn.On;
        for (int frame = 0; frame < frames; frame++)
        {
            turn = seat.Step(Nothing, 0, isOut, isOver).Turn;
        }

        return turn;
    }

    [Fact]
    public void EachButtonDoesWhatTheControlsPageSays()
    {
        var seat = new RoyaleSeat();
        var all = ViewButtons.Bottom | ViewButtons.Left | ViewButtons.Right | ViewButtons.Top | ViewButtons.LeftShoulder | ViewButtons.RightShoulder;
        var controls = seat.Step(Press(all, stickX: 1, trigger: 1), 7, false, false).Controls;
        Assert.Equal(new RoyaleControls((ushort)(BoatRace.KeyA | BoatRace.KeyB | BoatRace.Steer(BoatRace.FullSteer)), 1, 1, 1, 1, 1, 7), controls);
        // A trigger held is one boost, and another once it was let go
        Assert.Equal(1, seat.Step(Press(ViewButtons.None, trigger: 1), 8, false, false).Controls.Boosts);
        seat.Step(Nothing, 9, false, false);
        Assert.Equal(2, seat.Step(Press(ViewButtons.None, trigger: 1), 10, false, false).Controls.Boosts);
        Assert.Equal(RoyaleSeat.Named.Count, RoyaleSeat.Named.Select(control => control.Input).Distinct().Count());
    }

    [Theory]
    [InlineData(false, ViewButtons.Bottom, MiniGameTurn.Left)]
    [InlineData(true, ViewButtons.Bottom, MiniGameTurn.On)]
    [InlineData(false, ViewButtons.Left, MiniGameTurn.On)]
    [InlineData(false, ViewButtons.Start, MiniGameTurn.On)]
    public void StartAsksWhetherToLeaveAndOnlyYesDoes(bool movesToNo, ViewButtons answer, MiniGameTurn expected)
    {
        var seat = new RoyaleSeat();
        seat.Step(Press(ViewButtons.Start), 1, false, false);
        Assert.Equal(LeaveQuestion.Yes, seat.Leaving);
        // The boat drifts on meanwhile, and nothing pressed counts
        Assert.Equal(new RoyaleControls(0, 0, 0, 0, 0, 0, 2), seat.Step(Press(ViewButtons.Right | ViewButtons.LeftShoulder, trigger: 1), 2, false, false).Controls);
        if (movesToNo)
        {
            seat.Step(Press(ViewButtons.None, stickY: -1), 3, false, false);
            seat.Step(Press(ViewButtons.None, stickY: -1), 4, false, false);
            Assert.Equal(LeaveQuestion.No, seat.Leaving);
        }

        var (controls, turn) = seat.Step(Press(answer), 5, false, false);
        Assert.Equal(expected, turn);
        Assert.Equal(LeaveQuestion.None, seat.Leaving);
        Assert.Equal(0, controls.Rams + controls.Dives + controls.Boosts);
    }

    [Fact]
    public void AnEnginePressShorterThanAFrameCounts()
    {
        int[] pressed = new int[13];
        pressed[0] = 1;
        Assert.Equal(BoatRace.KeyA, new RoyaleSeat().Step(new ViewControls(ViewButtons.None, pressed, (0, 0), (0, 0), 0, 0), 1, false, false).Controls.Held);
    }

    [Fact]
    public void ATriggerPulledWhileAskedAndStillHeldIsNoBoost()
    {
        var seat = new RoyaleSeat();
        seat.Step(Press(ViewButtons.Start), 1, false, false);
        seat.Step(Press(ViewButtons.None, trigger: 1), 2, false, false);
        seat.Step(Press(ViewButtons.Left, trigger: 1), 3, false, false);
        Assert.Equal(0, seat.Step(Press(ViewButtons.None, trigger: 1), 4, false, false).Controls.Boosts);
    }

    [Fact]
    public void ARiderWhoIsOutWatchesUntilTheyPressTheEngine()
    {
        var seat = new RoyaleSeat();
        seat.Step(Press(ViewButtons.Start), 1, false, false);
        Assert.Equal(MiniGameTurn.On, seat.Step(Press(ViewButtons.Bottom), 2, true, false).Turn);
        Assert.Equal(LeaveQuestion.None, seat.Leaving);
        Assert.Equal(MiniGameTurn.On, Frames(seat, 1000, true, false));
        Assert.Equal(MiniGameTurn.Done, seat.Step(Press(ViewButtons.Bottom), 3, true, false).Turn);
    }

    [Fact]
    public void TheResultsCloseWithAOrByThemselves()
    {
        var seat = new RoyaleSeat();
        Assert.Equal(MiniGameTurn.On, seat.Step(Press(ViewButtons.Bottom), 1, false, true).Turn);
        Assert.Equal(MiniGameTurn.On, Frames(seat, 200, false, true));
        Assert.Equal(MiniGameTurn.Done, seat.Step(Press(ViewButtons.Bottom), 2, false, true).Turn);

        var left = new RoyaleSeat();
        Assert.Equal(MiniGameTurn.On, Frames(left, 780, false, true));
        Assert.Equal(MiniGameTurn.Done, Frames(left, 1, false, true));
    }
}
