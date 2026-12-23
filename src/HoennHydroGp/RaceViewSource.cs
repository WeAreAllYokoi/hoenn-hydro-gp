// The race's view, as the mod gives it to a player's game window. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Text;
using ADMG101.ModApi;
using ADMG101.ModApi.Godot;
using EmeraldExpansion.Mods.WaterRace.View;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Makes the race's view in the game window.</summary>
internal sealed class RaceViewSource(Mod mod) : IViewSceneSource
{
    public IViewScene Create()
    {
        string Text(string file) => Encoding.UTF8.GetString(mod.ReadFile(file));
        return new RaceView(new RaceViewFiles(Path.Combine(mod.CacheFolder, CoursePreparation.CourseFolder), Text("course-maps.json"), mod.ReadFile("rings.json"),
            name => Text(name + ".gdshader")));
    }
}
