// The battle royale's walls: the course's, with the sea past its maps open. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Text.Json;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// The course's walls where it has a map, and open sea where it has none, up to <see cref="Margin"/> blocks past the course. A race
/// keeps to the maps, or it could be cut short; a battle royale's circle keeps its riders in by itself.
/// </summary>
internal sealed class OpenSea
{
    /// <summary>How far past the course a boat can go, in blocks: farther than a circle reaches.</summary>
    public const int Margin = 80;

    private readonly CourseWalls _walls;
    private readonly bool[] _isMap;

    /// <summary>
    /// The sea round the course with the walls <paramref name="walls"/>, whose maps <paramref name="maps"/> (course-maps.json's bytes) places.
    /// </summary>
    public OpenSea(CourseWalls walls, ReadOnlySpan<byte> maps)
    {
        _walls = walls;
        _isMap = new bool[walls.Width * walls.Height];
        foreach (int[] map in (JsonSerializer.Deserialize<Dictionary<string, int[]>>(maps) ?? []).Values)
        {
            // Its corner, width and height, in blocks
            for (int row = Math.Max(0, map[1] - walls.Top); row < Math.Min(walls.Height, map[1] - walls.Top + map[3]); row++)
            {
                int from = Math.Max(0, map[0] - walls.Left), to = Math.Min(walls.Width, map[0] - walls.Left + map[2]);
                Array.Fill(_isMap, true, row * walls.Width + from, Math.Max(0, to - from));
            }
        }
    }

    /// <summary>Whether a pixel of the race is a wall.</summary>
    public bool IsWall(int x, int y)
    {
        int column = x >> 3, row = y >> 3;
        if (column >= 0 && row >= 0 && column < _walls.Width && row < _walls.Height)
        {
            return _isMap[row * _walls.Width + column] && _walls.IsWall(x, y);
        }

        return column < -Margin || row < -Margin || column >= _walls.Width + Margin || row >= _walls.Height + Margin;
    }
}
