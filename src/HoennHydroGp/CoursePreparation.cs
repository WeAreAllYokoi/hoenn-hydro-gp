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

    // How far along the setup is once the maps are written, and once the last map is built
    private const double MapsWritten = 0.15, MapsBuilt = 0.95;

    public async Task PrepareAsync(ViewPreparationContext context, IProgress<double> progress, CancellationToken cancellation)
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
            CourseInput.Write(new GameData(game), maps, Path.Combine(work, "input"));
            progress.Report(MapsWritten / 2);
            cancellation.ThrowIfCancellationRequested();

            await UnpackAsync(work, course, cancellation).ConfigureAwait(false);

            progress.Report(MapsWritten);
            await BuildAsync(work, [.. maps.Keys], progress, cancellation).ConfigureAwait(false);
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
    private async Task BuildAsync(string work, string[] maps, IProgress<double> progress, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo(Path.Combine(work, "lovec", "lovec.exe"))
        {
            WorkingDirectory = work,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in (string[])["love", "voxel-mod", "input", "../" + CourseFolder, .. maps])
        {
            start.ArgumentList.Add(argument);
        }

        using var love = Process.Start(start) ?? throw new InvalidOperationException("LÖVE didn't start.");
        try
        {
            var errors = love.StandardError.ReadToEndAsync(cancellation);
            int built = 0;
            while (await love.StandardOutput.ReadLineAsync(cancellation).ConfigureAwait(false) is { } line)
            {
                if (line.Contains(": built in ", StringComparison.Ordinal))
                {
                    progress.Report(MapsWritten + (MapsBuilt - MapsWritten) * ++built / maps.Length);
                }
            }

            await love.WaitForExitAsync(cancellation).ConfigureAwait(false);
            string error = (await errors.ConfigureAwait(false)).Trim();
            if (love.ExitCode != 0)
            {
                throw new InvalidOperationException($"The course builder stopped with exit code {love.ExitCode}: {error}");
            }
        }
        finally
        {
            if (!love.HasExited)
            {
                love.Kill();
                await love.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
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

    // A folder that can't be removed now is removed by the next setup, as is what's left when the launcher's Cancel stops
    // the whole process
    private void TryRemove(string folder)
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
