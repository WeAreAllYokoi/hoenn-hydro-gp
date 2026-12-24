// What floats and flies in the battle royale. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Draws pickups, floating Electrode and what is in the air.</summary>
/// <param name="sea">The node they go under.</param>
/// <param name="ball">The Poké Ball's picture.</param>
/// <param name="electrode">Electrode's.</param>
/// <param name="ground">Where the round's pixels lie.</param>
internal sealed class RoyaleItems(Node3D sea, Texture2D ball, Image electrode, RaceGround ground)
{
    /// <summary>
    /// The player's own throws show from this far ahead of them: their boat is drawn ahead of the server, and the throw isn't, so it would start
    /// out behind them.
    /// </summary>
    public const float MineShows = 12;

    // How high a thrown Electrode goes on its way
    private const float Arc = 24;

    private static readonly float s_flight = new RoyaleSettings().ElectrodeFlightFrames;

    private readonly ThrownBallLooks _balls = new(sea, ball);
    private readonly List<Node3D> _flying = [];
    private readonly FloatingItems<Thing> _floating = new(sea, thing => new ItemLook(thing.Kind switch
    {
        ThingKind.Dive => PickupModels.DiveBubble(),
        ThingKind.Ball => PickupModels.BallPickup(ball),
        ThingKind.Boost => RoyaleModels.BoostPickup(),
        ThingKind.Electrode => RoyaleModels.ElectrodeInBubble(electrode),
        _ => RoyaleModels.ElectrodeTrap(electrode),
    }, ground.World(thing.X, thing.Y), (int)(thing.X + thing.Y), Rises: thing.Kind != ThingKind.ThrownElectrode));

    /// <summary>Draws a moment. <paramref name="isAhead"/> says whether a place is far enough ahead of the player for their own throws to show.</summary>
    public void Place(Moment<FlownFrame> moment, double tick, Func<Vector3, bool> isAhead)
    {
        _floating.Place([.. moment.From.Round.Things.Where(thing => thing.Kind is not (ThingKind.ThrownBall or ThingKind.FlyingElectrode)).Distinct()], tick);
        var after = moment.To.Flights.ToDictionary(flight => flight.Id);
        List<Vector3> balls = [];
        int electrodes = 0;
        foreach (var flight in moment.From.Flights)
        {
            var next = after.GetValueOrDefault(flight.Id, flight);
            var at = ground.World(flight.X, flight.Y).Lerp(ground.World(next.X, next.Y), moment.Part);
            if (flight.IsMine && !isAhead(at))
            {
                continue;
            }

            if (flight.Kind == ThingKind.ThrownBall)
            {
                balls.Add(at + Vector3.Up * 10);
                continue;
            }

            float part = Mathf.Clamp((moment.From.Round.Clock + moment.Part - flight.Since) / s_flight, 0, 1);
            var node = Electrode(electrodes++);
            (node.Visible, node.Position) = (true, at + Vector3.Up * (Mathf.Sin(Mathf.Pi * part) * Arc));
        }

        _balls.Place(balls, (float)(moment.At % 20));
        foreach (var node in _flying.Skip(electrodes))
        {
            node.Visible = false;
        }
    }

    // Electrode in the air: neither foam nor sparks yet
    private Node3D Electrode(int i)
    {
        if (i == _flying.Count)
        {
            var node = RoyaleModels.ElectrodeTrap(electrode);
            node.GetChild<Node3D>(1).Visible = false;
            node.GetChild<Node3D>(2).Visible = false;
            sea.AddChild(node);
            _flying.Add(node);
        }

        return _flying[i];
    }
}
