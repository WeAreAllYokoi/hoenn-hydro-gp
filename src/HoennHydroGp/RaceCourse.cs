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

/// <summary>A place for an item: its ring, its place across it from -1 on the left to 1 on the right, and where that is in the race's pixels.</summary>
internal readonly record struct ItemSpot(int Ring, int Across, float X, float Y);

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

    // Items stand this far apart in a ring, so that all three are inside its gate
    private const float ItemsApart = 11;

    // The course passes a ring again when another comes this close, other than the few before and after it
    private const float PassesBy = 40;
    private const int SamePart = 3;

    // The first ring with items, and how many rings on the next one is, by the number of racers
    private const int FirstItems = 4;
    private static readonly (int Racers, int Every)[] ItemRings = [(6, 8), (12, 6), (int.MaxValue, 4)];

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

    /// <summary>
    /// The rings with items, three across each, for a race of this many racers: the more racers, the more rings. A ring too close to
    /// a shore for all three leaves it to the next, and so does one that lies on a ring of another part of the course, or
    /// that one would hold items too. Between the rings the course shares its water in places, and items there are anyone's.
    /// </summary>
    public IReadOnlyList<ItemSpot> ItemSpots(int racers)
    {
        int every = ItemRings.First(rings => racers <= rings.Racers).Every;
        var spots = new List<ItemSpot>();
        // Not the last, which is the finish
        for (int ring = FirstItems; ring < Rings.Count - 1; ring++)
        {
            ItemSpot[] three = [ItemAt(ring, -1), ItemAt(ring, 0), ItemAt(ring, 1)];
            if (Array.TrueForAll(three, spot => !Walls.IsWall((int)spot.X, (int)spot.Y)) && !IsPassedAgain(ring))
            {
                spots.AddRange(three);
                ring += every - 1;
            }
        }

        return spots;
    }

    private bool IsPassedAgain(int ring) => Rings.Index().Any(other => Math.Abs(other.Index - ring) > SamePart
        && (other.Item.X - Rings[ring].X) * (other.Item.X - Rings[ring].X) + (other.Item.Y - Rings[ring].Y) * (other.Item.Y - Rings[ring].Y) < PassesBy * PassesBy);

    /// <summary>An item's place in a ring, <paramref name="across"/> it from -1 to 1.</summary>
    public ItemSpot ItemAt(int ring, int across)
    {
        var (x, y, heading) = Rings[ring];
        var (sin, cos) = MathF.SinCos(heading * MathF.PI / 180);
        return new ItemSpot(ring, across, x + across * ItemsApart * cos, y + across * ItemsApart * sin);
    }

    /// <summary>Where the racer at <paramref name="position"/> of the grid starts, 0 at the front.</summary>
    public (int X, int Y) Start(int position)
    {
        // Facing south, a racer's right is west
        int side = position % 2 == 0 ? -ColumnsApart / 2 : ColumnsApart / 2;
        return ((int)((LineX + side - _left) / UnitsPerPixel), (int)((LineZ - FirstRow - position * RowsApart - _top) / UnitsPerPixel));
    }
}
