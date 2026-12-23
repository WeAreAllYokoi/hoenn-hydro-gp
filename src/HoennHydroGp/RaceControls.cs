// The race's controls: what each is called, and what it does. The server and a player's own PC read them alike. Part of the race mod,
// CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Views;

namespace EmeraldExpansion.Mods.WaterRace;

internal static class RaceControls
{
    // A stick or trigger counts from here on
    private const float Tilted = 0.4f, Pulled = 0.3f;

    /// <summary>The race's controls, as the game window's Controls page lists them.</summary>
    public static readonly IReadOnlyList<ViewControl> Named =
    [
        new("Steer", ViewControlInput.LeftStick), new("Accelerate", ViewControlInput.Bottom), new("Brake", ViewControlInput.Right),
        new("Boost", ViewControlInput.RightTrigger), new("Throw", ViewControlInput.RightShoulder), new("Dive", ViewControlInput.LeftShoulder),
        new("Camera", ViewControlInput.Top), new("Leave", ViewControlInput.Start),
    ];

    /// <summary>The race's keys (<see cref="BoatRace"/>'s and <see cref="RaceItems"/>') in a frame of controls.</summary>
    public static ushort Keys(ViewControls controls)
    {
        int keys = 0;
        // A press and release between two frames counts as held for one
        void Add(ViewButtons button, ushort key) => keys |= controls.IsHeld(button) || controls.Presses(button) > 0 ? key : 0;
        Add(ViewButtons.Bottom, BoatRace.KeyA);
        Add(ViewButtons.Right, BoatRace.KeyB);
        Add(ViewButtons.RightShoulder, RaceItems.KeyThrow);
        Add(ViewButtons.LeftShoulder, RaceItems.KeyDive);
        keys |= controls.RightTrigger > Pulled ? BoatRace.KeyBoost : 0;
        keys |= controls.LeftStick.X < -Tilted ? BoatRace.KeyLeft : 0;
        keys |= controls.LeftStick.X > Tilted ? BoatRace.KeyRight : 0;
        return (ushort)keys;
    }
}
