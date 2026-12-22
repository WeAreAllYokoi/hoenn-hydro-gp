using EmeraldExpansion.Mods.WaterRace;

namespace HoennHydroGp.Tests;

/// <summary>The course the tests race on.</summary>
internal static class Courses
{
    // course-maps.json's corner and size, in blocks
    private const int Left = 480, Top = 60, Width = 320, Height = 240;

    /// <summary>The course's rings on open sea, since its walls come from the game.</summary>
    public static RaceCourse OpenSea { get; } = With(OpenWalls());

    /// <summary>The real course when <c>COURSE_WALLS</c> names a built course's water.bin, else <see cref="OpenSea"/>.</summary>
    public static RaceCourse Built { get; } = Environment.GetEnvironmentVariable("COURSE_WALLS") is { Length: > 0 } file
        ? With(File.ReadAllBytes(file)) : OpenSea;

    public static byte[] OpenWalls()
    {
        var file = new byte[16 + Width * Height];
        file.AsSpan(16).Fill(1);
        int[] header = [Left, Top, Width, Height];
        Buffer.BlockCopy(header, 0, file, 0, 16);
        return file;
    }

    private static RaceCourse With(byte[] walls)
    {
        using var stream = typeof(Courses).Assembly.GetManifestResourceStream("rings.json") ?? throw new InvalidOperationException("No rings.");
        var rings = new byte[stream.Length];
        stream.ReadExactly(rings);
        return new RaceCourse(new CourseWalls(walls), rings);
    }
}
