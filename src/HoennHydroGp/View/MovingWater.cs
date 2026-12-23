// The sea's moving pictures. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Collections.Concurrent;
using System.Text.Json;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>
/// Moves the water as Emerald does: its tiles go through eight pictures, sixteen frames each. The setup made every picture with water in
/// it once for each step, and names them in <c>water.json</c>. Materials may be added from any thread; <see cref="Show"/> is for the main
/// thread.
/// </summary>
/// <param name="folder">The course's folder.</param>
internal sealed class MovingWater(string folder)
{
    private const int Steps = 8, FramesEach = 16;

    private readonly HashSet<string> _moving = [.. JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(Path.Combine(folder, "water.json"))) ?? []];
    private readonly ConcurrentDictionary<string, Lazy<Texture2D[]>> _pictures = new();
    private readonly ConcurrentBag<(StandardMaterial3D Material, Texture2D[] Pictures)> _materials = [];
    private int _shown;

    /// <summary>Has a material that wears <paramref name="picture"/> move, if there is water in it.</summary>
    public void Add(StandardMaterial3D material, string picture)
    {
        if (_moving.Contains(picture))
        {
            _materials.Add((material, _pictures.GetOrAdd(picture, name => new Lazy<Texture2D[]>(() => Load(name, first: material.AlbedoTexture))).Value));
        }
    }

    private Texture2D[] Load(string name, Texture2D first) =>
        [first, .. Enumerable.Range(1, Steps - 1).Select(step => EmeraldPictures.Load(Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)}-{step}.png")))];

    /// <summary>Shows the water as it is at frame <paramref name="tick"/>.</summary>
    public void Show(double tick)
    {
        int step = (int)(tick / FramesEach) % Steps;
        if (step == _shown)
        {
            return;
        }

        _shown = step;
        foreach (var (material, pictures) in _materials)
        {
            material.AlbedoTexture = pictures[step];
        }
    }
}
