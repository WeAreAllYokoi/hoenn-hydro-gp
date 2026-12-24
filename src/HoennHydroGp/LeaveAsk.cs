// "Leave the RACE?", "Leave the ROYALE?" and whether to battle for a tie, on a game server. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Views;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A question with YES and NO, as the game asks: up and down move between them, the engine's button answers, and the
/// brake's or Start means NO. The view only draws it. Start asks whether to leave, and the boat drifts on meanwhile.
/// </summary>
internal sealed class LeaveAsk
{
    private bool _isTilted;

    /// <summary>What the player is asked, with the answer they are on.</summary>
    public LeaveQuestion Now { get; private set; }

    /// <summary>Takes the question away.</summary>
    public void Close() => Now = LeaveQuestion.None;

    /// <summary>Asks, with the cursor at YES.</summary>
    public void Open() => Now = LeaveQuestion.Yes;

    /// <summary>A frame of the player's controls while Start asks whether to leave. True once they answer YES.</summary>
    public bool Step(ViewControls controls)
    {
        bool isAsked = Now != LeaveQuestion.None;
        bool leaves = Answer(controls) == true;
        if (!isAsked && controls.Presses(ViewButtons.Start) > 0)
        {
            Open();
        }

        return leaves;
    }

    /// <summary>A frame of the player's controls: their answer once they give it, which takes the question away. Null until then.</summary>
    public bool? Answer(ViewControls controls)
    {
        bool isTilted = Math.Abs(controls.LeftStick.Y) > 0.5f, moved = isTilted && !_isTilted;
        _isTilted = isTilted;
        if (Now == LeaveQuestion.None)
        {
            return null;
        }

        if (controls.Presses(ViewButtons.Left | ViewButtons.Start) > 0)
        {
            Close();
            return false;
        }

        if (controls.Presses(ViewButtons.Bottom) > 0)
        {
            bool isYes = Now == LeaveQuestion.Yes;
            Close();
            return isYes;
        }

        if (moved)
        {
            Now = Now == LeaveQuestion.Yes ? LeaveQuestion.No : LeaveQuestion.Yes;
        }

        return null;
    }
}
