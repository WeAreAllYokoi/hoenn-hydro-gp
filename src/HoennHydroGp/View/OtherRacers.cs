// The other racers in the race's view, and the Poké Balls in the air. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Draws everyone but the player at a moment that has surely happened (<see cref="ServerFrames{T}"/>).</summary>
/// <param name="looks">Every racer's look, in the order of the grid.</param>
/// <param name="me">The player's place in it.</param>
/// <param name="thrown">The balls in the air.</param>
/// <param name="ground">Where the race's pixels lie.</param>
internal sealed class OtherRacers(IReadOnlyList<RiderLook> looks, int me, ThrownBallLooks thrown, RaceGround ground)
{
    // When each went through the finish gate, as drawn here
    private readonly double?[] _finishedAt = new double?[looks.Count];

    /// <summary>Draws a moment. A racer <paramref name="isInTheWay"/> says is in the way isn't drawn, and
    /// <paramref name="isAhead"/> says whether a place is ahead of the player.</summary>
    public void Place(Moment<RaceFrame> moment, Func<Vector3, bool> isInTheWay, Func<Vector3, bool> isAhead)
    {
        foreach (var (i, look) in looks.Index().Where(racer => racer.Index != me))
        {
            Place(i, look, moment, isInTheWay);
        }

        var (from, to) = (moment.From.Balls, moment.To.Balls);
        var balls = from.Count == to.Count ? from.Zip(to, (a, b) => (X: Mathf.Lerp(a.X, b.X, moment.Part), Y: Mathf.Lerp(a.Y, b.Y, moment.Part), a.Thrower)) : from;
        // The player's own boat is ahead of what is drawn here, so their ball starts out behind them: it shows once it has passed them
        thrown.Place(balls.Select(ball => (ball.Thrower, At: ground.World(ball.X, ball.Y) + Vector3.Up * 10)).Where(ball => ball.Thrower != me || isAhead(ball.At))
            .Select(ball => ball.At), (float)(moment.At % 20));
    }

    private void Place(int i, RiderLook look, Moment<RaceFrame> moment, Func<Vector3, bool> isInTheWay)
    {
        var (first, second) = (moment.From.Racers[i], moment.To.Racers[i]);
        var ship = ground.World(first.X / 256f, first.Y / 256f).Lerp(ground.World(second.X / 256f, second.Y / 256f), moment.Part);
        if (first.FinishedAt > 0)
        {
            // On into the waterfall, as they see it themselves
            double since = _finishedAt[i] ??= moment.At;
            float way = (float)((moment.At - since) / ViewClock.Rate) / RaceScene.IntoWaterfall;
            if (way > 1)
            {
                look.Hide();
                return;
            }

            ship = ship.Lerp(FinishScene.WaterfallFoot, way);
        }
        else if (first.Doing.HasFlag(RacerDoing.Out))
        {
            look.Hide();
            return;
        }

        float heading = Mathf.LerpAngle(Mathf.DegToRad(first.Degrees), Mathf.DegToRad(second.Degrees), moment.Part);
        bool Passed(RacerDoing what) => moment.Passed.Any(frame => frame.Racers[i].Doing.HasFlag(what));
        look.Place(ship, new Vector3(Mathf.Sin(heading), 0, -Mathf.Cos(heading)), (int)moment.At + i * 5, new RiderState(!isInTheWay(ship),
            first.Doing.HasFlag(RacerDoing.Diving), first.SpinFrames, first.SafeFrames, first.Hits, Passed(RacerDoing.HitNow), Passed(RacerDoing.Fired),
            first.Doing.HasFlag(RacerDoing.Turbo), first.BoostFrames, IsStill: moment.From.Phase != RacePhase.Racing,
            Lean: Mathf.Lerp(first.Tilt, second.Tilt, moment.Part), Threw: Passed(RacerDoing.ThrewNow), Bumped: Passed(RacerDoing.BumpedNow),
            Drifting: first.Doing.HasFlag(RacerDoing.Drifting)));
    }
}
