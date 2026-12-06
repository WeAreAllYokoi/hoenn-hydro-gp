using System.Diagnostics;
using System.Text.Json;
using HoennHydroGp.CourseBuilder;

// Development entry: builds course maps from the decomp's files. C# writes the maps and tile pictures, then LÖVE runs the
// voxel mod's builder on them (love/main.lua) and writes the meshes for Godot, then copies the scenery's models.
// usage: CourseBuilder <decomp root> <tile cache> <voxel-mod folder> <maps.json> <out folder> <lovec.exe> [map id...]
// With no map ids, every map in maps.json is built.
if (args.Length < 6)
{
    Console.Error.WriteLine("usage: CourseBuilder <decomp root> <tile cache> <voxel-mod folder> <maps.json> <out folder> <lovec.exe> [map id...]");
    return 2;
}
var data = new DecompGameData(args[0], args[1]);
var placed = JsonSerializer.Deserialize<Dictionary<string, int[]>>(File.ReadAllText(args[3]))
    ?? throw new InvalidDataException($"{args[3]} holds no maps.");
string output = Path.GetFullPath(args[4]);
string input = Path.Combine(output, "input");
var ids = args.Length > 6 ? args[6..] : [.. placed.Keys];

var clock = Stopwatch.StartNew();
CourseInput.Write(data, placed, input);
Console.WriteLine($"wrote maps and tile pictures in {clock.Elapsed.TotalSeconds:0.0} s");

var start = new ProcessStartInfo(args[5]) { UseShellExecute = false };
foreach (var a in (string[])[Path.Combine(AppContext.BaseDirectory, "love"), Path.GetFullPath(args[2]), input, output, .. ids])
    start.ArgumentList.Add(a);
clock.Restart();
using var love = Process.Start(start) ?? throw new InvalidOperationException("LÖVE did not start");
love.WaitForExit();
Console.WriteLine($"LÖVE finished in {clock.Elapsed.TotalSeconds:0.0} s, exit code {love.ExitCode}");
if (love.ExitCode != 0)
    return love.ExitCode;

// The scenery's models (love/scenery.lua), from the third-party packs beside the voxel mod, go with the course so the
// viewer finds them by the paths in each map's list. A pack's Textures folder goes too: the watercraft models read their
// colours from Textures/colormap.png beside them.
string thirdParty = Path.GetDirectoryName(Path.GetFullPath(args[2]).TrimEnd(Path.DirectorySeparatorChar, '/'))
    ?? throw new ArgumentException($"{args[2]} has no parent folder holding the scenery packs.");
foreach (var (pack, name) in (ReadOnlySpan<(string, string)>)[("quaternius-stylized-nature-megakit", "megakit"),
    ("avramania-nature-terrain", "avramania"), ("kenney-watercraft-kit", "watercraft")])
{
    string from = Path.Combine(thirdParty, pack, "glTF");
    string to = Path.Combine(output, "scenery", name);
    CopyFiles(from, to);
    if (Directory.Exists(Path.Combine(from, "Textures")))
        CopyFiles(Path.Combine(from, "Textures"), Path.Combine(to, "Textures"));
}
return 0;

// Copies a folder's files, not its subfolders, into another folder, making it first
static void CopyFiles(string from, string to)
{
    Directory.CreateDirectory(to);
    foreach (var file in Directory.GetFiles(from))
        File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
}
