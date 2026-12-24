// What floats on the water to pick up or to run into. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>What an item looks like as it comes.</summary>
/// <param name="At">Its place.</param>
/// <param name="Phase">Each bobs by its own phase, or they would all go up and down at once.</param>
/// <param name="Rises">Whether it comes up out of the water; one that was thrown there is there at once.</param>
internal readonly record struct ItemLook(Node3D Node, Vector3 At, int Phase, bool Rises = true);

/// <summary>Items come up out of a splash, bob, and go in one as they're taken.</summary>
/// <param name="sea">The node they go under.</param>
/// <param name="make">Makes an item's look.</param>
internal sealed class FloatingItems<TItem>(Node3D sea, Func<TItem, ItemLook> make) where TItem : notnull
{
    // Frames an item takes to come up, and its splash to fall
    private const int Rises = 20, Splashes = 60;

    private sealed record Floating(Node3D Node, CpuParticles3D Splash, double Since, int Phase)
    {
        public double? GoneAt { get; set; }
    }

    private readonly Dictionary<TItem, Floating> _floating = [];
    private readonly List<Floating> _sinking = [];

    /// <summary>Shows the items that are <paramref name="there"/> at frame <paramref name="tick"/>.</summary>
    public void Place(IReadOnlyCollection<TItem> there, double tick)
    {
        foreach (var item in there.Where(item => !_floating.ContainsKey(item)))
        {
            _floating[item] = Add(make(item), tick);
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

    private Floating Add(ItemLook look, double tick)
    {
        var splash = RiderLook.Spray();
        (splash.Amount, splash.InitialVelocityMin, splash.InitialVelocityMax) = (30, 12, 26);
        (look.Node.Position, splash.Position) = (look.At, look.At + Vector3.Up);
        sea.AddChild(look.Node);
        sea.AddChild(splash);
        splash.Restart();
        return new Floating(look.Node, splash, look.Rises ? tick : tick - Rises, look.Phase);
    }
}
