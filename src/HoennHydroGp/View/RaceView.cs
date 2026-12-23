// The race on a player's PC, as the game window asks for it. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Views;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>What the race's view is made from.</summary>
/// <param name="Folder">The course the setup built.</param>
/// <param name="Places">course-maps.json: where each of its maps lies.</param>
/// <param name="Rings">rings.json's bytes.</param>
/// <param name="Shader">A shader's source by its name.</param>
internal sealed record RaceViewFiles(string Folder, string Places, byte[] Rings, Func<string, string> Shader);

/// <summary>Loads the course (<see cref="RaceLoading"/>) and then draws the race on it (<see cref="RaceScene"/>).</summary>
internal sealed class RaceView(RaceViewFiles files) : IViewScene
{
    // The view places everything for each picture itself, so Godot has nothing to smooth
    private readonly Node3D _root = new() { Name = "Race", PhysicsInterpolationMode = Node.PhysicsInterpolationModeEnum.Off };
    private RaceScene? _scene;
    private RaceLoading? _loading;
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
        var course = new RaceCourse(new CourseWalls(File.ReadAllBytes(Path.Combine(files.Folder, "water.bin"))), files.Rings);
        var race = RaceOpening.Unpack(opening);
        _scene = new RaceScene(_root, course, new EmeraldPictures(Path.Combine(files.Folder, BuiltCourse.PicturesFolder)), race);
        _loading = new RaceLoading(files, course, race.Racers.Count);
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
