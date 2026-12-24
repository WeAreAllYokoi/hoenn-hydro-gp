// The battle royale (Royale.cs) as a game server's round runs it. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using EmeraldExpansion.Sdk.MiniGames;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// What a rider does in a frame. The buttons that do something once are counted, since the round can see the same controls twice and miss some.
/// </summary>
/// <param name="Held">The boat's keys the player holds (<see cref="BoatRace"/>'s, without <see cref="BoatRace.KeyBoost"/>).</param>
/// <param name="Rams">How many times they have pressed Ram since the round began, and so on for the others.</param>
/// <param name="Number">The controls' number, for the player's own PC.</param>
internal readonly record struct RoyaleControls(ushort Held, int Rams, int Dives, int Throws, int Electrodes, int Boosts, uint Number);

/// <summary>A frame as it goes to the riders' PCs: what all are told, and what each is told alone.</summary>
internal sealed record RoyaleShot(RoyaleFrame Frame, byte[] Shared, IReadOnlyList<RiderOwn> Own)
{
    /// <summary>What rider <paramref name="rider"/>'s PC is sent, with <paramref name="end"/> once the round is over.</summary>
    public byte[] For(int rider, LeaveQuestion leaving, RoyaleEnd? end = null) => [.. Shared, .. RoyaleFrame.Pack(Own[rider], leaving), .. end?.Pack() ?? []];
}

/// <summary>One round of the battle royale, from its countdown to its last rider, with what the riders' PCs are told of it.</summary>
internal sealed class RoyaleGame : ISharedGame<RoyaleControls, RoyaleShot>
{
    private static readonly ushort[] s_once = [Royale.KeyRam, Royale.KeyDive, Royale.KeyThrow, Royale.KeyElectrode, BoatRace.KeyBoost];

    private readonly Royale _round;
    private readonly ushort[] _keys;
    // How many presses of each button in s_once a rider's boat has been given
    private readonly int[,] _given;

    public RoyaleGame(Royale round, int riders, (int X0, int Y0, int X1, int Y1) area)
    {
        (_round, _keys, _given) = (round, new ushort[riders], new int[riders, s_once.Length]);
        round.Start(riders, area);
    }

    /// <inheritdoc/>
    public bool IsOver => _round.IsOver;

    /// <inheritdoc/>
    public void Leave(int player) => _round.Leave(player);

    /// <inheritdoc/>
    public void Step(ReadOnlySpan<RoyaleControls> controls)
    {
        for (int rider = 0; rider < _keys.Length; rider++)
        {
            var now = controls[rider];
            ReadOnlySpan<int> presses = [now.Rams, now.Dives, now.Throws, now.Electrodes, now.Boosts];
            int keys = now.Held & ~BoatRace.KeyBoost;
            foreach (var (i, key) in s_once.Index())
            {
                // The round takes a key as pressed when it wasn't held the frame before, so a second press waits a frame. One in the
                // countdown does nothing
                if (_round.Countdown > 0)
                {
                    _given[rider, i] = presses[i];
                }
                else if (presses[i] > _given[rider, i] && (_keys[rider] & key) == 0)
                {
                    _given[rider, i]++;
                    keys |= key;
                }
            }

            _keys[rider] = (ushort)keys;
        }

        _round.Step(_keys);
    }

    /// <inheritdoc/>
    public RoyaleShot Snapshot(ReadOnlySpan<RoyaleControls> controls, bool isWaiting)
    {
        var phase = isWaiting ? RacePhase.Waiting : IsOver ? RacePhase.Over : _round.Countdown > 0 ? RacePhase.Countdown : RacePhase.Racing;
        var frame = new RoyaleFrame(phase, _round.Frame, _round.Countdown, _round.FramesToTurn, _round.Circle, _round.NextCircle, [.. _round.Riders.Select(Now)], [.. Things()],
            [.. Enumerable.Range(0, _round.Ramps.Count).Select(ramp => (ramp, _round.SunkFrames(ramp))).Where(sunk => sunk.Item2 > 0)]);
        var own = new RiderOwn[_round.Riders.Count];
        foreach (var (i, r) in _round.Riders.Index())
        {
            own[i] = new RiderOwn(controls[i].Number, Math.Max(0, r.Health), r.Dives, r.Balls, r.Electrodes, r.DivingFrames, r.RammingFrames,
                r.RamTarget, r.SlowFrames, r.Jump?.Now, r.Boat.Save());
        }

        return new RoyaleShot(frame, frame.Pack(), own);
    }

    /// <summary>Everyone by their place, and those who left while still in last, without one.</summary>
    public IReadOnlyList<SharedGameResult> Results() => [.. _round.Riders.OrderBy(r => r.Place == 0 ? int.MaxValue : r.Place)
        .Select(r => new SharedGameResult(r.Id, r.Place == 0 ? null : r.Place, ""))];

    private RiderNow Now(RoyaleRider r)
    {
        if (r.IsOut)
        {
            return new RiderNow(true, r.Place);
        }

        var boat = r.Boat;
        var doing = (r.IsDiving ? RiderDoing.Diving : 0) | (boat.Turbo ? RiderDoing.Turbo : 0) | (boat.Fired && r.Jump is null ? RiderDoing.Fired : 0)
            | (r.SlowFrames > 0 ? RiderDoing.Slowed : 0) | (r.IsRamming ? RiderDoing.Ramming : 0) | (boat.BoostFrames > 0 ? RiderDoing.Boosting : 0)
            | (r.Jump is not null ? RiderDoing.Flying : 0) | (r.IsDrifting ? RiderDoing.Drifting : 0) | (r.ThrewNow ? RiderDoing.ThrewNow : 0)
            | (r.BumpedNow ? RiderDoing.BumpedNow : 0);
        var (x, y) = r.At;
        return new RiderNow(false, 0, x, y, boat.CameraDegrees, doing, boat.AngleOffset, Math.Min(r.HitFrames, RoyaleFrame.HitShows), boat.BoostFrames,
            r.Jump?.Height ?? 0);
    }

    private IEnumerable<Thing> Things() =>
    [
        .. _round.Pickups.Where(pickup => !pickup.Taken).Select(pickup => new Thing(pickup.Kind switch
        {
            PickupKind.Dive => ThingKind.Dive,
            PickupKind.Ball => ThingKind.Ball,
            PickupKind.Boost => ThingKind.Boost,
            _ => ThingKind.Electrode,
        }, pickup.X, pickup.Y)),
        .. _round.Balls.Select(ball => new Thing(ThingKind.ThrownBall, ball.X, ball.Y)),
        .. _round.Electrodes.Select(electrode => new Thing(electrode.Flying ? ThingKind.FlyingElectrode : ThingKind.ThrownElectrode, electrode.X, electrode.Y)),
    ];
}
