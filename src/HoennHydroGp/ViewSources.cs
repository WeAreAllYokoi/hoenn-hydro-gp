// The mod's views, as it gives them to a player's game window. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Text;
using ADMG101.ModApi;
using ADMG101.ModApi.Godot;
using EmeraldExpansion.Mods.WaterRace.View;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Makes a view in the game window, from the course the setup built.</summary>
internal sealed class ViewSource(Mod mod, Func<RaceViewFiles, IViewScene> make) : IViewSceneSource
{
    /// <summary>Provides the race's view and the battle royale's.</summary>
    public static void Provide(Mod mod)
    {
        mod.Provide<IViewSceneSource>(RaceMode.View, new ViewSource(mod, RaceView.Create));
        mod.Provide<IViewSceneSource>(RoyaleMode.View, new ViewSource(mod, RoyaleView.Create));
    }

    public IViewScene Create()
    {
        string Text(string file) => Encoding.UTF8.GetString(mod.ReadFile(file));
        return make(new RaceViewFiles(Path.Combine(mod.CacheFolder, CoursePreparation.CourseFolder), Text("course-maps.json"), mod.ReadFile("rings.json"),
            mod.ReadFile("ramps.json"), name => Text(name + ".gdshader")));
    }
}
