// One player's controls and place at the window in a round of the battle royale on a server. Part of the race mod, CC BY-NC-SA 3.0
// (LICENSE.md).

using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk.MiniGames;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Follows a player from the round's first frame until they are back in their game: what their controls do, the question whether to leave,
/// watching once they are out, and the results.
/// </summary>
internal sealed class RoyaleSeat
{
    /// <summary>How far a trigger is pulled before it fires a boost.</summary>
    public const float Pulled = 0.3f;

    // Frames after going out before the engine's button leaves, since the presses before that were meant for the boat
    private const int BeforeLeaving = 60;

    // Frames from the end of the round until the results show and A closes them, and until they close by themselves
    private const int BeforeResults = 180, ResultsStay = 600;

    private RoyaleControls _controls;
    private readonly LeaveAsk _ask = new();
    private bool _isPulled;
    private int _outFrames, _overFrames;

    /// <summary>The battle royale's controls, as the game window's Controls page lists them.</summary>
    public static IReadOnlyList<ViewControl> Named { get; } =
    [
        new("Steer", ViewControlInput.LeftStick), new("Accelerate", ViewControlInput.Bottom), new("Brake", ViewControlInput.Left),
        new("Boost", ViewControlInput.RightTrigger), new("Ram", ViewControlInput.Right), new("Throw", ViewControlInput.RightShoulder),
        new("Dive", ViewControlInput.LeftShoulder), new("Electrode", ViewControlInput.Top), new("Camera", ViewControlInput.Select),
        new("Leave", ViewControlInput.Start),
    ];

    /// <summary>What the player is asked. Their window draws it.</summary>
    public LeaveQuestion Leaving => _ask.Now;

    /// <summary>A frame of the player's controls: what their rider does, and how their part goes on.</summary>
    public (RoyaleControls Controls, MiniGameTurn Turn) Step(ViewControls controls, uint number, bool isOut, bool isOver)
    {
        var turn = MiniGameTurn.On;
        // Read before the question, so that a trigger let go meanwhile isn't taken for held
        bool isPulled = controls.RightTrigger > Pulled, boosts = isPulled && !_isPulled;
        _isPulled = isPulled;
        if (isOver || isOut)
        {
            _ask.Close();
            turn = isOver ? Results(controls) : Watch(controls);
        }
        else if (_ask.Step(controls))
        {
            turn = MiniGameTurn.Left;
        }

        _controls = isOver || isOut || Leaving != LeaveQuestion.None || turn != MiniGameTurn.On
            ? _controls with { Held = 0, Number = number }
            : new RoyaleControls(Held(controls), _controls.Rams + controls.Presses(ViewButtons.Right),
                _controls.Dives + controls.Presses(ViewButtons.LeftShoulder),
                _controls.Throws + controls.Presses(ViewButtons.RightShoulder), _controls.Electrodes + controls.Presses(ViewButtons.Top),
                _controls.Boosts + (boosts ? 1 : 0), number);
        return (_controls, turn);
    }

    /// <summary>The engine, the brake and the steering. A press and release between two frames counts as held for one.</summary>
    public static ushort Held(ViewControls controls)
    {
        int keys = BoatRace.Steer(RaceControls.Steer(controls.LeftStick.X));
        keys |= controls.IsHeld(ViewButtons.Bottom) || controls.Presses(ViewButtons.Bottom) > 0 ? BoatRace.KeyA : 0;
        keys |= controls.IsHeld(ViewButtons.Left) || controls.Presses(ViewButtons.Left) > 0 ? BoatRace.KeyB : 0;
        return (ushort)keys;
    }

    // Out of the round they watch it, and go back to their game, keeping their place, when they like
    private MiniGameTurn Watch(ViewControls controls) =>
        ++_outFrames > BeforeLeaving && controls.Presses(ViewButtons.Bottom) > 0 ? MiniGameTurn.Done : MiniGameTurn.On;

    private MiniGameTurn Results(ViewControls controls) => ++_overFrames > BeforeResults
        && (controls.Presses(ViewButtons.Bottom) > 0 || _overFrames > BeforeResults + ResultsStay) ? MiniGameTurn.Done : MiniGameTurn.On;
}
