// A racer's own boat on their PC. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A racer's own boat ahead of the server's answers. Everything but the driving, such as hits and boosts earned, comes only from the server.
/// </summary>
/// <param name="isWall">The course's walls (<see cref="BoatRace"/>).</param>
/// <param name="diveDrag">Speed a diver keeps each frame, out of 256 (<see cref="ItemRules.DiveDrag"/>).</param>
internal sealed class RacePrediction(Func<int, int, bool> isWall, int diveDrag) : BoatPrediction
{
    private int _diving;

    /// <inheritdoc/>
    public override BoatRace Boat { get; } = new(isWall);

    /// <summary>
    /// Sets the boat right by a frame from the server. Returns how far that moved it, in pixels, for the view to ease out.
    /// </summary>
    public (float X, float Y) Correct(RaceFrame frame, RacerOwn own, bool isOut) =>
        Correct(frame.Clock, own.ControlsNumber, frame.Phase == RacePhase.Racing && !isOut, () =>
        {
            Boat.Load(own.Boat);
            _diving = own.DivingFrames;
        });

    /// <inheritdoc/>
    protected override void Run(ushort keys)
    {
        Boat.Step(keys);
        if (_diving > 0)
        {
            _diving--;
            Boat.Velocity = Boat.Velocity.Times(diveDrag);
        }
    }
}
