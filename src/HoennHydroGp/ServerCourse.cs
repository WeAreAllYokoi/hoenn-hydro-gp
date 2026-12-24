// The course's walls on a game server. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.ComponentModel;
using System.Text.Json;
using ADMG101.ModApi;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// The course a server's races and battle royales are on. Which blocks are open follows from the 3D course's shapes, not from the game's maps alone, so
/// the server builds it with the players' own setup (<see cref="CoursePreparation"/>) and its walls are theirs. It needs only the walls and
/// deletes the rest.
/// </summary>
internal sealed class ServerCourse
{
    private const string Rings = "rings.json", Walls = "water.bin";

    // Making it takes seconds, so a builder still running after this has hung
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(5);

    private readonly Mod _mod;
    private readonly ExpansionGame _game;
    private readonly CoursePreparation _preparation;
    private readonly Lazy<RaceCourse?> _course;

    public ServerCourse(Mod mod, ExpansionGame game, CoursePreparation preparation)
    {
        (_mod, _game, _preparation) = (mod, game, preparation);
        _course = new(Make);
    }

    /// <summary>
    /// The course, or null when it can't be made, which the log then explains. The first to ask makes it, which takes several seconds, so
    /// ask while the server starts, on the thread that prepares its game.
    /// </summary>
    public RaceCourse? Course => _course.Value;

    private RaceCourse? Make()
    {
        try
        {
            _mod.Log.Info("Making the course, as each start of the server does.");
            string course = Path.Combine(_mod.CacheFolder, CoursePreparation.CourseFolder);
            try
            {
                return Build(course);
            }
            finally
            {
                _preparation.TryRemove(course);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException
            or NotSupportedException or KeyNotFoundException or ArgumentException or TimeoutException or JsonException or Win32Exception)
        {
            _mod.Log.Error($"The course couldn't be made, so this server has no races or battle royales: {error.Message}");
            return null;
        }
    }

    private RaceCourse Build(string course)
    {
        using var limit = new CancellationTokenSource(Longest);
        var context = new ViewPreparationContext(_mod.CacheFolder, _game.Identity.GameId, _mod.Manifest.Version);
        try
        {
            // aislop-ignore-next-line ai-slop/csharp-sync-over-async -- no players yet to hold up, and no synchronization context
            _preparation.PrepareAsync(context, forView: false, new Progress<double>(), limit.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException error)
        {
            throw new TimeoutException($"its builder was still running after {Longest.TotalMinutes} minutes.", error);
        }

        return new RaceCourse(new CourseWalls(File.ReadAllBytes(Path.Combine(course, Walls))), _mod.ReadFile(Rings));
    }
}
