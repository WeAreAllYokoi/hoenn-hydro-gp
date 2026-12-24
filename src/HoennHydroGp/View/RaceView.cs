// The race's view. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Godot;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>What only the race has on the course.</summary>
/// <param name="Underwater">The sea floor the race ends on.</param>
/// <param name="Rings">The rings.</param>
/// <param name="RingNodes">The node they are under.</param>
internal sealed record RaceExtra(Node3D Underwater, RaceRings Rings, Node3D RingNodes);

/// <summary>Makes the race's view: the course with its rings, and the race on it (<see cref="RaceScene"/>).</summary>
internal static class RaceView
{
    public static IViewScene Create(RaceViewFiles files) => new CourseView<RaceExtra>("Race", (root, opening) =>
    {
        var course = new RaceCourse(files.Walls(), files.Rings);
        var race = RaceOpening.Unpack(opening);
        var scene = new RaceScene(root, course, new EmeraldPictures(Path.Combine(files.Folder, BuiltCourse.PicturesFolder)), race);
        var extra = new CourseExtra<RaceExtra>(cancellation => LoadAsync(files, course, race.Racers.Count, cancellation), own => [own.Underwater, own.RingNodes]);
        return (scene, new CourseLoading<RaceExtra>(files, extra, RaceGround.Of(course).Area, new Vector2I(RaceHud.MapWidth, RaceHud.MapHeight)));
    });

    private static async Task<RaceExtra> LoadAsync(RaceViewFiles files, RaceCourse course, int racers, CancellationToken cancellation)
    {
        var floor = new CourseLoader(Path.Combine(files.Folder, BuiltCourse.UnderwaterFolder), files.Shader, hasScenery: false);
        var withItems = course.ItemSpots(racers).Select(spot => spot.Ring).ToHashSet();
        var ground = RaceGround.Of(course);
        var ringNodes = new Node3D();
        var underwater = Task.Run(() => floor.LoadMaps(BuiltCourse.Underwater.Select(map => (map.Key, map.Value[0], map.Value[1])), cancellation), cancellation);
        var rings = Task.Run(() => new RaceRings(ringNodes, files.Kit, course.Rings.Select(ring => (ground.World(ring.X, ring.Y), ring.Heading)), withItems), cancellation);
        try
        {
            await Task.WhenAll(underwater, rings).ConfigureAwait(false);
            return new RaceExtra(await underwater.ConfigureAwait(false), await rings.ConfigureAwait(false), ringNodes);
        }
        catch
        {
            ringNodes.Free();
            if (underwater.IsCompletedSuccessfully)
            {
                (await underwater.ConfigureAwait(false)).Free();
            }

            throw;
        }
    }
}
