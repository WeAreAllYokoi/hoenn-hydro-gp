// A round on a player's PC, as the game window asks for it. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Godot;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>What the views are made from.</summary>
/// <param name="Folder">The course the setup built.</param>
/// <param name="Places">course-maps.json: where each of its maps lies.</param>
/// <param name="Rings">rings.json's bytes.</param>
/// <param name="Ramps">ramps.json's bytes.</param>
/// <param name="Shader">A shader's source by its name.</param>
internal sealed record RaceViewFiles(string Folder, string Places, byte[] Rings, byte[] Ramps, Func<string, string> Shader)
{
    /// <summary>The course's walls, as the server has them.</summary>
    public CourseWalls Walls() => new(File.ReadAllBytes(Path.Combine(Folder, "water.bin")));

    /// <summary>The Watercraft Kit's models.</summary>
    public string Kit => Path.Combine(Folder, "scenery", "watercraft");
}

/// <summary>Draws a round from what the server sends, once it has the course.</summary>
internal interface ICourseScene<T> : IDisposable
{
    /// <summary>Puts the loaded course under the round.</summary>
    void SetUp(LoadedCourse<T> loaded);

    /// <summary>Takes a frame of the server's, sent at its frame <paramref name="frame"/>.</summary>
    void Receive(long frame, ReadOnlySpan<byte> state);

    /// <summary>Draws one picture. Nothing shows before a first frame is there.</summary>
    void Present(in ViewFrame frame);
}

/// <summary>Loads the course (<see cref="CourseLoading{T}"/>) and then draws a round on it.</summary>
/// <param name="name">The root node's name.</param>
/// <param name="make">Makes the scene under the root, from the opening's bytes, and starts its loading.</param>
internal sealed class CourseView<T>(string name, Func<Node3D, byte[], (ICourseScene<T> Scene, CourseLoading<T> Loading)> make) : IViewScene
{
    // The view places everything for each picture itself, so Godot has nothing to smooth
    private readonly Node3D _root = new() { Name = name, PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off };
    private ICourseScene<T>? _scene;
    private CourseLoading<T>? _loading;
    private bool _isReady;

    public bool IsReady
    {
        get
        {
            if (!_isReady && _scene is { } scene && _loading?.Finished() is { } loaded)
            {
                scene.SetUp(loaded);
                _isReady = true;
            }

            return _isReady;
        }
    }

    public Node3D CreateRoot(ReadOnlySpan<byte> opening)
    {
        (_scene, _loading) = make(_root, opening.ToArray());
        return _root;
    }

    public void Receive(long frame, ReadOnlySpan<byte> state) => _scene?.Receive(frame, state);

    public void Present(in ViewFrame frame)
    {
        if (_isReady)
        {
            _scene?.Present(frame);
        }
    }

    public void Close()
    {
        _scene?.Dispose();
        if (_loading is null)
        {
            // CreateRoot failed, so the window never had it
            _root.Free();
        }
        else if (!_isReady)
        {
            _loading.Cancel();
        }
    }
}
