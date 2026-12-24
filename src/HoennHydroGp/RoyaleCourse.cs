// Where a battle royale is ridden. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>The race's course as the battle royale has it: the sea past its maps is open, and there are ramps on it.</summary>
/// <param name="walls">The course's walls.</param>
/// <param name="maps">course-maps.json's bytes.</param>
/// <param name="ramps">ramps.json's bytes, or null for a sea without ramps.</param>
internal sealed class RoyaleCourse(CourseWalls walls, byte[] maps, byte[]? ramps)
{
    /// <summary>Where the first circle's middle may be, in the race's pixels: among the islands, from Mossdeep's south shore to Pacifidlog.</summary>
    public static readonly (int X0, int Y0, int X1, int Y1) Area = (200, 560, 1700, 1860);

    private readonly OpenSea _sea = new(walls, maps);
    private readonly IReadOnlyList<Ramp> _ramps = ramps is null ? [] : Ramp.Read(ramps, walls);

    /// <summary>Whether a pixel is a wall.</summary>
    public bool IsWall(int x, int y) => _sea.IsWall(x, y);

    public IReadOnlyList<Ramp> Ramps => _ramps;

    /// <summary>A round on it that hasn't started yet.</summary>
    public Royale Round(RoyaleSettings settings, int seed) => new(_sea.IsWall, settings, seed, _ramps, walls.IsWall);
}
