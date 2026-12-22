// The race mod: it builds the 3D course on a player's PC, and gathers and runs the races on a game server. Part of the race mod,
// CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi;
using ADMG101.ModApi.Servers;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Provides the course's setup (<see cref="CoursePreparation"/>) and a game server's races (<see cref="RaceSignUps"/>). For
/// development, with <c>WATER_RACE_TEST</c> set, L in the overworld logs the player's racer for the viewer.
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
        mod.Provide<IServerMiniGamesUser>(new RaceSignUps(mod, game, new ServerCourse(mod, game, preparation)));
        if (Environment.GetEnvironmentVariable("WATER_RACE_TEST") is not null)
        {
            LogRacers(mod, game);
        }
    }

    // viewer/racer_from_log.py turns the line into racer.png
    private static void LogRacers(Mod mod, ExpansionGame game)
    {
        game.Functions.Require(RacerPicture.GameFunctions);
        uint newKeys = game.Symbols.Address("gMain") + (uint)game.Layout.Struct("Main")["newKeys"].Offset;
        game.Functions.HookReturn("CB2_Overworld", ctx =>
        {
            if ((ctx.Read16(newKeys) & KeyL) != 0)
            {
                game.RunAtFieldBoundary(context =>
                {
                    var (rgba, width, height) = RacerPicture.Read(context, game);
                    mod.Log.Info($"Racer picture {width}x{height}: {Convert.ToBase64String(rgba)}");
                });
            }
        });
    }
}
