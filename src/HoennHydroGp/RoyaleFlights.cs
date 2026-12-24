// What is in the air in the battle royale, followed on a player's PC. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>A thrown thing in the air, followed from frame to frame: the server only says where they are.</summary>
/// <param name="Id">The same for as long as it flies.</param>
/// <param name="Since">The round's clock when it was first seen.</param>
/// <param name="IsMine">Whether the player threw it.</param>
internal readonly record struct Flight(int Id, ThingKind Kind, float X, float Y, int Since, bool IsMine);

/// <summary>A frame of the round with what is in the air in it.</summary>
internal sealed record FlownFrame(RoyaleFrame Round, IReadOnlyList<Flight> Flights);

/// <summary>Follows thrown things from one frame of the server's to the next.</summary>
internal sealed class Flights
{
    // How far each goes in a frame, in pixels, and how far off that a place may be. A new one starts this close to who threw it
    private static readonly float s_ball = new RoyaleSettings().BallSpeed, s_electrode = new RoyaleSettings().ElectrodeSpeed;
    private const float Slack = 4, AtThrower = 24;

    // After a longer gap than this, in frames, what flies could be any of them, and all count as new
    private const int LongestGap = 12;

    private FlownFrame? _last;
    private int _next;

    /// <summary>The next frame, as rider <paramref name="me"/> sees it.</summary>
    public FlownFrame Follow(RoyaleFrame round, int me)
    {
        // 0 when the server sends a frame again
        int gap = Math.Max(0, round.Clock - (_last?.Round.Clock ?? round.Clock));
        List<Thing> things = [.. round.Things.Where(thing => thing.Kind is ThingKind.ThrownBall or ThingKind.FlyingElectrode)];
        // First the pairs that went as far as such a thing goes, so that one that is gone doesn't give its name to another close by
        float Off(Thing thing, Flight flight) => Way(thing, flight.X, flight.Y) - gap * (thing.Kind == ThingKind.ThrownBall ? s_ball : s_electrode);
        var before = new Flight?[things.Count];
        HashSet<int> taken = [];
        foreach (var (i, flight, _) in things.Index()
            .SelectMany(thing => (_last?.Flights ?? []).Where(flight => flight.Kind == thing.Item.Kind && gap <= LongestGap)
                .Select(flight => (thing.Index, Flight: flight, Off: Off(thing.Item, flight))))
            .Where(pair => pair.Off <= Slack).OrderBy(pair => Math.Abs(pair.Off)))
        {
            if (before[i] is null && taken.Add(flight.Id))
            {
                before[i] = flight;
            }
        }

        var thrower = round.Riders[me];
        return _last = new FlownFrame(round, [.. things.Select((thing, i) => before[i] is { } flight ? flight with { X = thing.X, Y = thing.Y }
            : new Flight(_next++, thing.Kind, thing.X, thing.Y, round.Clock, thrower.Doing.HasFlag(RiderDoing.ThrewNow) && Way(thing, thrower.X, thrower.Y) <= AtThrower))]);
    }

    private static float Way(Thing thing, float x, float y) => MathF.Sqrt((thing.X - x) * (thing.X - x) + (thing.Y - y) * (thing.Y - y));
}
