// A rider's own boat on their PC in the battle royale. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// A rider's own boat ahead of the server's answers, through rams, dives, jumps and slowings too (<see cref="RoyaleMoves"/>). A ram and a dive
/// begin with the server's answer and go on from there. Bumps and hits come only from the server: they depend on where the others are.
/// </summary>
/// <param name="isWall">Whether a pixel is a wall.</param>
/// <param name="ramps">The course's ramps, or none when the server has them off.</param>
internal sealed class RoyalePrediction(Func<int, int, bool> isWall, IReadOnlyList<Ramp> ramps) : BoatPrediction
{
    // What moves a rider isn't a setting of the server's, so the PC knows it
    private static readonly RoyaleSettings s_settings = new();
    private readonly RoyaleMoves _moves = new(isWall, s_settings, ramps);

    // Each ramp's frames until it is up again, counted down here as the server does, so one that comes up meanwhile can be taken
    private readonly int[] _sunk = new int[ramps.Count];
    private (float X, float Y)? _target;

    /// <summary>The player as their own PC has them: the boat, and the ram, jump or slowing they are in.</summary>
    public RoyaleRider Rider { get; } = new(0, new BoatRace(isWall));

    /// <inheritdoc/>
    public override BoatRace Boat => Rider.Boat;

    /// <summary>
    /// Sets the rider right by a frame from the server. Returns how far that moved them, in pixels, for the view to ease out.
    /// </summary>
    public (float X, float Y) Correct(RoyaleFrame frame, RiderOwn own, bool isOut) =>
        Correct(frame.Clock, own.ControlsNumber, frame.Phase == RacePhase.Racing && !isOut, () =>
        {
            Boat.Load(own.Boat);
            (Rider.DivingFrames, Rider.RammingFrames, Rider.SlowFrames) = (own.DivingFrames, own.RammingFrames, own.SlowFrames);
            Rider.Jump = own.Jump is { } jump ? Jump.Of(jump, ramps) : null;
            _target = own.RamTarget >= 0 && frame.Riders[own.RamTarget] is { IsOut: false } target && (target.Doing & (RiderDoing.Diving | RiderDoing.Flying)) == 0
                ? (target.X, target.Y) : null;
            Array.Clear(_sunk);
            foreach (var (ramp, frames) in frame.Sunk.Where(sunk => sunk.Ramp < _sunk.Length))
            {
                _sunk[ramp] = frames;
            }
        });

    /// <inheritdoc/>
    protected override void Run(ushort keys)
    {
        Rider.LandedNow = false;
        for (int i = 0; i < _sunk.Length; i++)
        {
            _sunk[i] = Math.Max(0, _sunk[i] - 1);
        }

        if (Rider.Jump is not null)
        {
            _moves.Fly(Rider);
        }
        else if (_moves.Ride(Rider, keys, _target, ramp => _sunk[ramp] == 0) is >= 0 and var ramp)
        {
            _sunk[ramp] = s_settings.RampSinkFrames;
        }
    }
}
