// The race mod: it builds the 3D course on a player's PC, and gathers and runs the races on a game server. Part of the race mod,
// CC BY-NC-SA 3.0 (LICENSE.md).

using System.Runtime.CompilerServices;
using ADMG101.ModApi;
using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Servers;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Mods.WaterRace.View;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Provides the course's setup (<see cref="CoursePreparation"/>) and a game server's races (<see cref="RaceSignUps"/>). For
/// development, with <c>WATER_RACE_TEST</c> set, L in the overworld writes the player's racer to the course's folder, for the viewer.
/// </summary>
public sealed class WaterRaceMod : IMod
{
    private const ushort KeyL = 512;

    public void Load(Mod mod)
    {
        var game = ExpansionSdk.Attach(mod);
        // The launcher builds the course with no game window open, so this is provided wherever the mod loads
        var preparation = new CoursePreparation(mod, game);
        mod.Provide<IViewPreparation>(preparation);
        var races = new RaceSignUps(mod, game, new ServerCourse(mod, game, preparation));
        mod.Provide<IServerMiniGamesUser>(races);
        mod.Provide<IGameViewsUser>(races);
        // Godot is there only in a player's game window
        if (AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetName().Name == "GodotSharp"))
        {
            ProvideView(mod);
        }

        game.Functions.Require([.. RacerPicture.GameFunctions, .. RaceSignUps.GameFunctions]);
        if (Environment.GetEnvironmentVariable("WATER_RACE_TEST") is not null)
        {
            KeepRacer(mod, game);
        }
    }

    // Apart, so that a server never looks for Godot
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ProvideView(Mod mod) => mod.Provide<IViewSceneSource>(RaceSignUps.View, new RaceViewSource(mod));

    // For the viewer's test drives, which draw every racer as this one
    private static void KeepRacer(Mod mod, ExpansionGame game)
    {
        uint newKeys = game.Symbols.Address("gMain") + (uint)game.Layout.Struct("Main")["newKeys"].Offset;
        game.Functions.HookReturn("CB2_Overworld", ctx =>
        {
            if ((ctx.Read16(newKeys) & KeyL) != 0)
            {
                game.RunAtFieldBoundary(context =>
                {
                    string file = Path.Combine(mod.CacheFolder, CoursePreparation.CourseFolder, "racer.bin");
                    File.WriteAllBytes(file, new RaceOpening(0, [RacerPicture.Read(context, game)]).Pack());
                    mod.Log.Info($"The player's racer is in {file}.");
                });
            }
        });
    }
}
