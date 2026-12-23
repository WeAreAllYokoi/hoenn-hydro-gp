// The course on its way from the setup's files to the race's view. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Everything of the course that a race is drawn with.</summary>
/// <param name="Weather">The sky, the haze and the sun.</param>
/// <param name="Underwater">The sea floor the race ends on.</param>
/// <param name="RingNodes">The node <paramref name="Rings"/> are under.</param>
/// <param name="Map">The course from above.</param>
/// <param name="Water">Its moving sea.</param>
internal sealed record LoadedCourse(Node3D Course, IReadOnlyList<Node> Weather, Node3D Underwater, RaceRings Rings, Node3D RingNodes, Texture2D Map,
    MovingWater Water);

/// <summary>Loads the course off the main thread and draws it once out of sight (<see cref="WarmUp"/>). Every member is for the main thread.</summary>
internal sealed class RaceLoading
{
    private sealed record Parts(Node3D Course, IReadOnlyList<Node> Weather, Node3D Underwater, RaceRings Rings, Node3D RingNodes, MovingWater Water);

    private readonly CancellationTokenSource _cancelled = new();
    private readonly RaceViewFiles _files;
    private readonly RaceCourse _course;
    private readonly int _racers;
    private readonly Task _loading;
    private volatile Parts? _parts;
    private WarmUp? _warmUp;

    /// <summary>Starts loading <paramref name="course"/> for a race of this many racers.</summary>
    public RaceLoading(RaceViewFiles files, RaceCourse course, int racers)
    {
        (_files, _course, _racers) = (files, course, racers);
        _loading = LoadAsync(_cancelled.Token);
    }

    /// <summary>The course once it can be shown, or null while it can't. Ask once a picture, and no more once it's there.</summary>
    /// <exception cref="InvalidDataException">The course can't be loaded.</exception>
    public LoadedCourse? Finished()
    {
        if (_loading.Exception is { } failure)
        {
            throw new InvalidDataException($"The course can't be loaded: {failure.GetBaseException().Message}", failure);
        }

        if (_parts is not { } parts)
        {
            return null;
        }

        if (_warmUp is null)
        {
            _warmUp = new WarmUp(parts.Course, RaceGround.Of(_course).Area);
            // The view's own root joins the window's scene only once it's shown
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_warmUp.Node);
        }

        return _warmUp.IsDone ? new LoadedCourse(parts.Course, parts.Weather, parts.Underwater, parts.Rings, parts.RingNodes, _warmUp.Finish(), parts.Water) : null;
    }

    /// <summary>Stops the loading and lets go of all it made. Only before <see cref="Finished"/> has given the course.</summary>
    public void Cancel()
    {
        _cancelled.Cancel();
        // The warm-up has the course once it's there
        _warmUp?.Node.QueueFree();
        _ = LetGoAsync(hasCourse: _warmUp is null);
    }

    // Godot frees no node by itself, so a load that is stopped or fails partway frees what it made
    private async Task LoadAsync(CancellationToken cancellation)
    {
        var loader = new CourseLoader(_files.Folder, _files.Shader);
        var floor = new CourseLoader(Path.Combine(_files.Folder, BuiltCourse.UnderwaterFolder), _files.Shader, hasScenery: false);
        var ringNodes = new Node3D();
        var withItems = _course.ItemSpots(_racers).Select(spot => spot.Ring).ToHashSet();
        var ground = RaceGround.Of(_course);
        var course = Task.Run(() => loader.Load(_files.Places, cancellation), cancellation);
        var underwater = Task.Run(() => floor.LoadMaps(BuiltCourse.Underwater.Select(map => (map.Key, map.Value[0], map.Value[1])), cancellation), cancellation);
        var rings = Task.Run(() => new RaceRings(ringNodes, Path.Combine(_files.Folder, "scenery", "watercraft"),
            _course.Rings.Select(ring => (ground.World(ring.X, ring.Y), ring.Heading)), withItems), cancellation);
        try
        {
            await Task.WhenAll(course, underwater, rings).ConfigureAwait(false);
            _parts = new Parts(await course.ConfigureAwait(false), [.. loader.Weather()], await underwater.ConfigureAwait(false),
                await rings.ConfigureAwait(false), ringNodes, loader.Water);
        }
        catch
        {
            ringNodes.Free();
            await FreeAsync(course).ConfigureAwait(false);
            await FreeAsync(underwater).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task FreeAsync(Task<Node3D> made)
    {
        if (made.IsCompletedSuccessfully)
        {
            (await made.ConfigureAwait(false)).Free();
        }
    }

    private async Task LetGoAsync(bool hasCourse)
    {
        await _loading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (_parts is not { } parts)
        {
            return;
        }

        foreach (var node in (IEnumerable<Node>)[.. hasCourse ? [parts.Course] : Array.Empty<Node>(), parts.Underwater, parts.RingNodes, .. parts.Weather])
        {
            node.CallDeferred(Node.MethodName.Free);
        }
    }
}
