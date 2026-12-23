// The built course, for the viewer's cameras and the battle royale's test: the view's own loader (CourseLoader.cs).
using EmeraldExpansion.Mods.WaterRace.View;
using Godot;

public partial class Course : Node3D
{
    /// <summary>Loads the course in <paramref name="folder"/>, whose maps <paramref name="maps"/> places, with its sky and sun.</summary>
    public void Begin(string folder, string maps)
    {
        ulong from = Time.GetTicksMsec();
        var loader = new CourseLoader(folder, Shaders.Read);
        AddChild(loader.Load(File.ReadAllText(maps)));
        foreach (var node in loader.Weather())
        {
            // COURSE_FOG=0 turns the distance haze off
            if (node is WorldEnvironment weather && OS.GetEnvironment("COURSE_FOG") == "0")
            {
                weather.Environment.FogEnabled = false;
            }

            AddChild(node);
        }

        GD.Print($"loaded in {Time.GetTicksMsec() - from} ms");
    }
}

/// <summary>The view's shaders, from the mod's sources.</summary>
internal static class Shaders
{
    public static string Read(string name) => File.ReadAllText(ProjectSettings.GlobalizePath($"res://../src/HoennHydroGp/View/{name}.gdshader"));
}
