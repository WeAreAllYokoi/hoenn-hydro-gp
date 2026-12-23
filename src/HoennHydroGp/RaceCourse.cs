// The course as a race on a server sees it: its walls, its rings and where the racers start. Part of the race mod,
// CC BY-NC-SA 3.0 (LICENSE.md).

using System.Text.Json;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Where a boat can go, from the <c>water.bin</c> the course builder writes beside the 3D course: four int32s (the corner's x and
/// y in course-maps.json's blocks, the width and the height), then a byte a block, row by row, 1 where the water is open.
/// </summary>
internal sealed class CourseWalls
{
    private const int HeaderBytes = 16;

    private readonly byte[] _file;

    public CourseWalls(byte[] file)
    {
        if (file.Length < HeaderBytes)
        {
            throw new InvalidDataException("The course's walls are cut short.");
        }

        (Left, Top, Width, Height) = (BitConverter.ToInt32(file, 0), BitConverter.ToInt32(file, 4), BitConverter.ToInt32(file, 8),
            BitConverter.ToInt32(file, 12));
        if (Width <= 0 || Height <= 0 || file.Length != HeaderBytes + (long)Width * Height)
        {
            throw new InvalidDataException($"The course's walls are {file.Length} bytes, which isn't {Width} × {Height} blocks.");
        }

        _file = file;
    }

    /// <summary>The corner of the course in course-maps.json's blocks: the race's pixels are counted from it.</summary>
    public int Left { get; }

    public int Top { get; }

    /// <summary>The course's size in blocks.</summary>
    public int Width { get; }

    public int Height { get; }

    /// <summary>Whether a pixel of the race is a wall. Everything off the course is.</summary>
    public bool IsWall(int x, int y)
    {
        int column = x >> 3, row = y >> 3;
        return column < 0 || row < 0 || column >= Width || row >= Height || _file[HeaderBytes + row * Width + column] != 1;
    }
}

/// <summary>A ring: its middle in the race's pixels, and the way the course runs through it in degrees (0 is up the map).</summary>
internal readonly record struct Ring(float X, float Y, float Heading);

/// <summary>
/// A course to race on. Lengths are the race's pixels, 8 to a block; the course builder's units, which rings.json is in, are 16
/// to a block.
/// </summary>
internal sealed class RaceCourse
{
    /// <summary>The course builder's units in one of the race's pixels.</summary>
    public const float UnitsPerPixel = 2;

    private const int UnitsPerBlock = 16;

    /// <summary>The middle of the start line, on the course's long run south, in the builder's units.</summary>
    public const int LineX = 10690, LineZ = 3000;

    // The first ring after the start line. The course's rings before it aren't part of a race
    private const int FirstRing = 4;

    /// <summary>The way every racer faces at the start, in degrees.</summary>
    public const int StartDegrees = 180;

    // The grid behind the line: two columns, each racer a little behind the one before, on the other side
    private const int ColumnsApart = 30, RowsApart = 24, FirstRow = 14;

    private readonly int _left, _top;

    /// <summary>A course with the walls <paramref name="walls"/> and the rings in <paramref name="rings"/>, rings.json's bytes.</summary>
    public RaceCourse(CourseWalls walls, byte[] rings)
    {
        Walls = walls;
        (_left, _top) = (walls.Left * UnitsPerBlock, walls.Top * UnitsPerBlock);
        var all = JsonSerializer.Deserialize<RingPlace[]>(rings, JsonSerializerOptions.Web) ?? [];
        if (all.Length <= FirstRing)
        {
            throw new InvalidDataException($"The course has {all.Length} rings, and a race starts at ring {FirstRing + 1}.");
        }

        Rings = [.. all.Skip(FirstRing).Select(ring => new Ring((ring.X - _left) / UnitsPerPixel, (ring.Z - _top) / UnitsPerPixel, ring.Heading))];
    }

    private sealed record RingPlace(float X, float Z, float Heading);

    public CourseWalls Walls { get; }

    /// <summary>The rings a racer passes, in order. The last is the finish.</summary>
    public IReadOnlyList<Ring> Rings { get; }

    /// <summary>Where the racer at <paramref name="position"/> of the grid starts, 0 at the front.</summary>
    public (int X, int Y) Start(int position)
    {
        // Facing south, a racer's right is west
        int side = position % 2 == 0 ? -ColumnsApart / 2 : ColumnsApart / 2;
        return ((int)((LineX + side - _left) / UnitsPerPixel), (int)((LineZ - FirstRow - position * RowsApart - _top) / UnitsPerPixel));
    }
}
