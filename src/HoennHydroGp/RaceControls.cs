// The race's controls: what each is called, and what it does. The server and a player's own PC read them alike. Part of the race mod,
// CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Views;

namespace EmeraldExpansion.Mods.WaterRace;

internal static class RaceControls
{
    // A trigger counts from here on. The stick steers from the first, and all the way from the second
    private const float Pulled = 0.3f, Tilted = 0.15f, FullyTilted = 0.95f;

    /// <summary>The race's controls, as the game window's Controls page lists them.</summary>
    public static readonly IReadOnlyList<ViewControl> Named =
    [
        new("Steer", ViewControlInput.LeftStick), new("Accelerate", ViewControlInput.Bottom), new("Brake", ViewControlInput.Left),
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
        // Beside the engine's, so that one thumb holds both in a drift
        Add(ViewButtons.Left, BoatRace.KeyB);
        Add(ViewButtons.RightShoulder, RaceItems.KeyThrow);
        Add(ViewButtons.LeftShoulder, RaceItems.KeyDive);
        keys |= controls.RightTrigger > Pulled ? BoatRace.KeyBoost : 0;
        return (ushort)(keys | BoatRace.Steer(Steer(controls.LeftStick.X)));
    }

    // Eighths of a full turn. The first half of the stick's way does a quarter of it, for small corrections
    public static int Steer(float tilt)
    {
        float part = Math.Clamp((Math.Abs(tilt) - Tilted) / (FullyTilted - Tilted), 0, 1);
        return Math.Sign(tilt) * (int)MathF.Ceiling(part * part * BoatRace.FullSteer);
    }

    /// <summary>What is held since the race's last frame: every button of both, but only the newest steering.</summary>
    public static ushort Add(ushort keys, ushort newest) => (ushort)(keys & ~BoatRace.SteerKeys | newest);
}
