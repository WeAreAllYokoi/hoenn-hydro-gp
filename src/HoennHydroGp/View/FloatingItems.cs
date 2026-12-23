// The Poké Balls and dives floating in the rings. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Poké Balls and dives come up out of a splash in their rings, bob, and go in one as they're taken.</summary>
/// <param name="sea">The node they go under.</param>
/// <param name="ball">The Poké Ball's picture.</param>
/// <param name="placeOf">An item's place, by its ring and its place across it.</param>
internal sealed class FloatingItems(Node3D sea, Texture2D ball, Func<int, int, Vector3> placeOf)
{
    // Frames an item takes to come up, and its splash to fall
    private const int Rises = 20, Splashes = 60;

    private sealed record Floating(Node3D Node, CpuParticles3D Splash, double Since, int Phase)
    {
        public double? GoneAt { get; set; }
    }

    private readonly Dictionary<(PickupKind, int, int), Floating> _floating = [];
    private readonly List<Floating> _sinking = [];

    /// <summary>Shows the items that are <paramref name="there"/> (<see cref="RaceFrame.Pickups"/>) at frame <paramref name="tick"/>.</summary>
    public void Place(IReadOnlyList<(PickupKind Kind, int Ring, int Across)> there, double tick)
    {
        foreach (var item in there.Where(item => !_floating.ContainsKey(item)))
        {
            _floating[item] = Rise(item.Kind, placeOf(item.Ring, item.Across), tick, (item.Ring * 3 + item.Across) * 7);
        }

        foreach (var gone in _floating.Keys.Except(there).ToList())
        {
            if (_floating.Remove(gone, out var floating))
            {
                floating.GoneAt = tick;
                floating.Splash.Restart();
                _sinking.Add(floating);
            }
        }

        foreach (var item in _floating.Values.Concat(_sinking))
        {
            float size = Mathf.Clamp((float)(item.GoneAt is { } gone ? 1 - (tick - gone) / (Rises / 2.0) : (tick - item.Since) / Rises), 0.01f, 1);
            item.Node.Scale = Vector3.One * size;
            item.Node.Position = item.Node.Position with { Y = RiderLook.Bob((int)tick + item.Phase) * size };
        }

        foreach (var item in _sinking.Where(item => tick - item.GoneAt > Splashes).ToList())
        {
            item.Node.QueueFree();
            item.Splash.QueueFree();
            _sinking.Remove(item);
        }
    }

    // Each bobs by its own phase, or they would all go up and down at once
    private Floating Rise(PickupKind kind, Vector3 at, double tick, int phase)
    {
        var node = kind == PickupKind.Ball ? PickupModels.BallPickup(ball) : PickupModels.DiveBubble();
        if (kind == PickupKind.Ball)
        {
            node.AddChild(PickupModels.Glow());
        }

        var splash = RiderLook.Spray();
        (splash.Amount, splash.InitialVelocityMin, splash.InitialVelocityMax) = (30, 12, 26);
        (node.Position, splash.Position) = (at, at + Vector3.Up);
        sea.AddChild(node);
        sea.AddChild(splash);
        splash.Restart();
        return new Floating(node, splash, tick, phase);
    }
}
