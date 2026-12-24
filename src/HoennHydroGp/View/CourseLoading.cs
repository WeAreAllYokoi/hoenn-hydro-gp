// The course on its way from the setup's files to a view. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Everything a round is drawn on.</summary>
/// <param name="Weather">The sky, the haze and the sun.</param>
/// <param name="Map">The course from above.</param>
/// <param name="Water">Its moving sea.</param>
/// <param name="Own">What only this mode has on it.</param>
internal sealed record LoadedCourse<T>(Node3D Course, IReadOnlyList<Node> Weather, Texture2D Map, MovingWater Water, T Own);

/// <summary>What only one mode has on the course, such as the race's rings.</summary>
/// <param name="Load">Makes it, off the main thread. If it fails it leaves no node behind.</param>
/// <param name="Nodes">The nodes in it.</param>
internal sealed record CourseExtra<T>(Func<CancellationToken, Task<T>> Load, Func<T, IEnumerable<Node>> Nodes);

/// <summary>Loads the course off the main thread and draws it once out of sight (<see cref="WarmUp"/>). Every member is for the main thread.</summary>
internal sealed class CourseLoading<T>
{
    private sealed record Parts(Node3D Course, IReadOnlyList<Node> Weather, MovingWater Water, T Own);

    private readonly CancellationTokenSource _cancelled = new();
    private readonly RaceViewFiles _files;
    private readonly CourseExtra<T> _extra;
    private readonly Rect2 _area;
    private readonly Vector2I _map;
    private readonly Task _loading;
    private volatile Parts? _parts;
    private WarmUp? _warmUp;

    /// <summary>Starts loading. The map shows <paramref name="area"/>, in the course's units, <paramref name="map"/> pixels large.</summary>
    public CourseLoading(RaceViewFiles files, CourseExtra<T> extra, Rect2 area, Vector2I map)
    {
        (_files, _extra, _area, _map) = (files, extra, area, map);
        _loading = LoadAsync(_cancelled.Token);
    }

    /// <summary>The course once it can be shown, or null while it can't. Ask once a picture, and no more once it's there.</summary>
    /// <exception cref="InvalidDataException">The course can't be loaded.</exception>
    public LoadedCourse<T>? Finished()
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
            _warmUp = new WarmUp(parts.Course, _area, _map);
            // The view's own root joins the window's scene only once it's shown
            ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_warmUp.Node);
        }

        return _warmUp.IsDone ? new LoadedCourse<T>(parts.Course, parts.Weather, _warmUp.Finish(), parts.Water, parts.Own) : null;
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
        var course = Task.Run(() => loader.Load(_files.Places, cancellation), cancellation);
        var own = _extra.Load(cancellation);
        try
        {
            await Task.WhenAll(course, own).ConfigureAwait(false);
            _parts = new Parts(await course.ConfigureAwait(false), [.. loader.Weather()], loader.Water, await own.ConfigureAwait(false));
        }
        catch
        {
            if (course.IsCompletedSuccessfully)
            {
                (await course.ConfigureAwait(false)).Free();
            }

            if (own.IsCompletedSuccessfully)
            {
                foreach (var node in _extra.Nodes(await own.ConfigureAwait(false)))
                {
                    node.Free();
                }
            }

            throw;
        }
    }

    private async Task LetGoAsync(bool hasCourse)
    {
        await _loading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (_parts is not { } parts)
        {
            return;
        }

        foreach (var node in (IEnumerable<Node>)[.. hasCourse ? [parts.Course] : Array.Empty<Node>(), .. _extra.Nodes(parts.Own), .. parts.Weather])
        {
            node.CallDeferred(Node.MethodName.Free);
        }
    }
}
