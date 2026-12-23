// Builds the 3D course on the player's PC, once, when they join a server that runs the race: the launcher runs this before the
// game opens. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using ADMG101.ModApi;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk;
using HoennHydroGp.CourseBuilder;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Reads the course's maps from the player's game, runs the voxel mod's builder on them in LÖVE, with no window, and keeps the
/// result in <see cref="CourseFolder"/> of the mod's cache. The builder, LÖVE and the scenery's models come in the mod as one
/// archive (<see cref="Kit"/>).
/// </summary>
internal sealed class CoursePreparation(Mod mod, ExpansionGame game) : IViewPreparation
{
    /// <summary>The built course, in the mod's cache folder.</summary>
    public const string CourseFolder = "course";

    private const string Kit = "course-kit.zip", Maps = "course-maps.json", WorkFolder = "building";

    // One run of the builder: its input in the work folder, its output beside that folder, and the maps by their IDs
    private sealed record Build(string Input, string Output, string[] Maps);

    // How far along the setup is once the maps are written, and once the last map is built
    private const double MapsWritten = 0.15, MapsBuilt = 0.95;

    public Task PrepareAsync(ViewPreparationContext context, IProgress<double> progress, CancellationToken cancellation) =>
        PrepareAsync(context, forView: true, progress, cancellation);

    /// <summary>Builds the course, and what only a player's view needs besides when <paramref name="forView"/>.</summary>
    public async Task PrepareAsync(ViewPreparationContext context, bool forView, IProgress<double> progress, CancellationToken cancellation)
    {
        string course = Path.Combine(context.CacheFolder, CourseFolder), work = Path.Combine(context.CacheFolder, WorkFolder);
        Remove(work);
        Remove(course);
        Directory.CreateDirectory(work);
        Directory.CreateDirectory(course);
        bool finished = false;
        try
        {
            // The game is read before anything is awaited, so that this stays on the thread the host called it on
            var maps = JsonSerializer.Deserialize<Dictionary<string, int[]>>(mod.ReadFile(Maps))
                ?? throw new InvalidDataException($"{Maps} holds no maps.");
            var data = new GameData(game);
            CourseInput.Write(data, maps, Path.Combine(work, "input"), moves: true);
            if (forView)
            {
                CourseInput.Write(data, BuiltCourse.Underwater, Path.Combine(work, "input-underwater"), moves: false);
                ViewPictures.Write(game, Path.Combine(course, BuiltCourse.PicturesFolder));
                Directory.CreateDirectory(Path.Combine(course, BuiltCourse.UnderwaterFolder));
            }

            progress.Report(MapsWritten / 2);
            cancellation.ThrowIfCancellationRequested();

            await UnpackAsync(work, course, cancellation).ConfigureAwait(false);

            progress.Report(MapsWritten);
            string love = await LoveAsync(work, cancellation).ConfigureAwait(false);
            await BuildAsync(love, work, new Build("input", CourseFolder, [.. maps.Keys]), progress, cancellation).ConfigureAwait(false);
            if (forView)
            {
                var underwater = new Build("input-underwater", $"{CourseFolder}/{BuiltCourse.UnderwaterFolder}", [.. BuiltCourse.Underwater.Keys]);
                await BuildAsync(love, work, underwater, new Progress<double>(), cancellation).ConfigureAwait(false);
            }

            finished = true;
            progress.Report(1);
        }
        finally
        {
            TryRemove(work);
            if (!finished)
            {
                TryRemove(course);
            }
        }
    }

    // The scenery's models go straight to the course and the rest to the work folder. Nothing is moved afterwards: Windows
    // refuses to rename a folder while another program, such as a virus scanner, has one of its new files open.
    private async Task UnpackAsync(string work, string course, CancellationToken cancellation)
    {
        using var kit = new ZipArchive(new MemoryStream(mod.ReadFile(Kit)));
        foreach (var entry in kit.Entries)
        {
            string file = Path.Combine(entry.FullName.StartsWith("scenery/", StringComparison.Ordinal) ? course : work, entry.FullName);
            if (Path.GetDirectoryName(file) is { } folder)
            {
                Directory.CreateDirectory(folder);
            }

            if (entry.Name.Length > 0)
            {
                await entry.ExtractToFileAsync(file, overwrite: true, cancellation).ConfigureAwait(false);
            }
        }
    }

    // Runs love/main.lua on the maps. LÖVE's Lua opens files by the PC's own code page, so a player whose user name has other
    // letters needs it to run from the work folder, with every path given from there.
    private static async Task BuildAsync(string love, string work, Build build, IProgress<double> progress, CancellationToken cancellation)
    {
        int built = 0;
        await RunAsync("The course builder", love, work, ["love", "voxel-mod", build.Input, "../" + build.Output, .. build.Maps], line =>
        {
            if (line.Contains(": built in ", StringComparison.Ordinal))
            {
                progress.Report(MapsWritten + (MapsBuilt - MapsWritten) * ++built / build.Maps.Length);
            }
        }, cancellation).ConfigureAwait(false);
    }

    private static async Task<string> LoveAsync(string work, CancellationToken cancellation) => OperatingSystem.IsWindows()
        ? Path.Combine(work, "lovec", "lovec.exe") : await UnpackLinuxLoveAsync(work, cancellation).ConfigureAwait(false);

    // LÖVE's Linux version is one AppImage file. Run as it is, it needs FUSE 2, which newer Linux systems leave out, so it
    // unpacks itself first and its start script is run from the folder that makes.
    private static async Task<string> UnpackLinuxLoveAsync(string work, CancellationToken cancellation)
    {
        string file = Path.Combine(work, "love-linux", "love-11.5-x86_64.AppImage");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await RunAsync("Unpacking LÖVE", file, work, ["--appimage-extract"], _ => { }, cancellation).ConfigureAwait(false);
        return Path.Combine(work, "squashfs-root", "AppRun");
    }

    // Runs one step's program in the work folder until it ends, handing on each line it writes to its standard output
    private static async Task RunAsync(string step, string program, string work, string[] arguments, Action<string> onLine, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo(program)
        {
            WorkingDirectory = work,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // Anything started from an AppImage inherits its APPDIR, and LÖVE's start script would look for LÖVE in there
        start.Environment.Remove("APPDIR");
        using var running = Process.Start(start) ?? throw new InvalidOperationException($"{step} didn't start.");
        try
        {
            var errors = running.StandardError.ReadToEndAsync(cancellation);
            while (await running.StandardOutput.ReadLineAsync(cancellation).ConfigureAwait(false) is { } line)
            {
                onLine(line);
            }

            await running.WaitForExitAsync(cancellation).ConfigureAwait(false);
            string error = (await errors.ConfigureAwait(false)).Trim();
            if (running.ExitCode != 0)
            {
                throw new InvalidOperationException($"{step} stopped with exit code {running.ExitCode}: {error}");
            }
        }
        finally
        {
            if (!running.HasExited)
            {
                running.Kill();
                await running.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static void Remove(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Removes one of the setup's folders. One that can't be removed now is removed by the next setup, as is what's left when the
    /// launcher's Cancel stops the whole process.
    /// </summary>
    internal void TryRemove(string folder)
    {
        try
        {
            Remove(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            mod.Log.Warn($"{folder} couldn't be removed: {error.Message}");
        }
    }
}
