// "Leave the RACE?" and "Leave the ROYALE?" on a game server. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Views;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// The question whether to leave, with YES and NO, as the game asks: up and down move between them, the engine's button answers, and the
/// brake's or Start means NO. The view only draws it, and the boat drifts on meanwhile.
/// </summary>
internal sealed class LeaveAsk
{
    private bool _isTilted;

    /// <summary>What the player is asked, with the answer they are on.</summary>
    public LeaveQuestion Now { get; private set; }

    /// <summary>Takes the question away.</summary>
    public void Close() => Now = LeaveQuestion.None;

    /// <summary>A frame of the player's controls. True once they answer YES.</summary>
    public bool Step(ViewControls controls)
    {
        bool isTilted = Math.Abs(controls.LeftStick.Y) > 0.5f, moved = isTilted && !_isTilted;
        _isTilted = isTilted;
        if (Now == LeaveQuestion.None)
        {
            Now = controls.Presses(ViewButtons.Start) > 0 ? LeaveQuestion.Yes : LeaveQuestion.None;
        }
        else if (controls.Presses(ViewButtons.Left | ViewButtons.Start) > 0)
        {
            Close();
        }
        else if (controls.Presses(ViewButtons.Bottom) > 0)
        {
            bool leaves = Now == LeaveQuestion.Yes;
            Close();
            return leaves;
        }
        else if (moved)
        {
            Now = Now == LeaveQuestion.Yes ? LeaveQuestion.No : LeaveQuestion.Yes;
        }

        return false;
    }
}
