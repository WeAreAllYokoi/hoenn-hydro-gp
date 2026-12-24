// Where the race's pixels lie in the view's 3D course. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Turns places of the race into places on the 3D course.</summary>
/// <param name="Area">The course from above, in its own units.</param>
internal readonly record struct RaceGround(Rect2 Area)
{
    public static RaceGround Of(RaceCourse course) => Of(course.Walls);

    public static RaceGround Of(CourseWalls walls) => new(new Rect2(new Vector2(walls.Left, walls.Top) * CourseLoader.Block, new Vector2(walls.Width, walls.Height) * CourseLoader.Block));

    /// <summary>A place on the water, from the race's pixels.</summary>
    public Vector3 World(float x, float y) => new(Area.Position.X + x * RaceCourse.UnitsPerPixel, 0, Area.Position.Y + y * RaceCourse.UnitsPerPixel);

    /// <summary>A place as the map shows it, without its height.</summary>
    public static Vector2 Flat(Vector3 at) => new(at.X, at.Z);
}
