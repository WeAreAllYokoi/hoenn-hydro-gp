// The battle royale's view. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Godot;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Makes the battle royale's view: the course with the open sea round it, and the round on it (<see cref="RoyaleScene"/>).</summary>
internal static class RoyaleView
{
    public static IViewScene Create(RaceViewFiles files) => new CourseView<Node3D>("Royale", (root, opening) =>
    {
        var (me, royale) = RoyaleOpening.Unpack(opening);
        var walls = files.Walls();
        var course = new RoyaleCourse(walls, System.Text.Encoding.UTF8.GetBytes(files.Places), royale.HasRamps ? files.Ramps : null);
        // The whole course and the sea round it: the map shows the part the circle is in
        const float margin = OpenSea.Margin * CourseLoader.Block;
        var area = RaceGround.Of(walls).Area.Grow(margin);
        var scene = new RoyaleScene(root, new EmeraldPictures(Path.Combine(files.Folder, BuiltCourse.PicturesFolder)), new RoyaleSea(course, RaceGround.Of(walls), area), me, royale);
        // One ramp, to be copied for each
        var ramp = new CourseExtra<Node3D>(cancellation => Task.Run(() => RoyaleModels.RampModel(files.Kit), cancellation), model => [model]);
        return (scene, new CourseLoading<Node3D>(files, ramp, area, RoyaleHud.MapPixels(area)));
    });
}
