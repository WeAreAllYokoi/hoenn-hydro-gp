// The scripts a player meets the race through. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk.Scripts;

namespace EmeraldExpansion.Mods.WaterRace;

// The menu's questions, and the script that holds the player's game while they race
internal sealed partial class RaceSignUps
{
    /// <summary>The game functions the race's script calls, for the mod's <c>Functions.Require</c>.</summary>
    public static readonly string[] GameFunctions = ["LoadMessageBoxAndBorderGfx", "DrawDialogueFrame", "AddTextPrinterParameterized"];

    // How a player's race goes on, as the race script reads it
    private enum Going : uint
    {
        Done,
        Loading,
        On,
        Left,
        NotShown,
    }

    private void DefineScripts(GameScripts scripts)
    {
        var isWaiting = scripts.Native("is-waiting", call => call.SetVar(Answer, Me.IsSignedUp ? 1u : 0u));
        var look = scripts.Native("look-for-race", call => call.SetVar(Answer, (Me.IsSignedUp = Server.Look()) ? 1u : 0u));
        var stop = scripts.Native("stop-looking", _ => StopLooking());
        scripts.Define("race-menu", s => s
            .LockAll()
            .CallNative(isWaiting)
            .GotoIf(Answer, Comparison.Equal, 1, s.Label("waiting"))
            .MsgBox("Look for a RACE?", MessageBox.YesNo)
            .GotoIf(Answer, Comparison.Equal, 0, s.Label("done"))
            .CallNative(look)
            .GotoIf(Answer, Comparison.Equal, 0, s.Label("done"))
            .MsgBox(@"Keep exploring until more racers\nare found.", MessageBox.Default)
            .Goto(s.Label("done"))
            .Mark(s.Label("waiting"))
            .MsgBox(@"You’re waiting for racers.\nStop looking for a RACE?", MessageBox.YesNo)
            .GotoIf(Answer, Comparison.Equal, 0, s.Label("done"))
            .CallNative(stop)
            .MsgBox("You stopped looking.", MessageBox.Default)
            .Mark(s.Label("done"))
            .ReleaseAll()
            .End());

        // Nothing walks or finds the player while a script holds the field, so the race is one
        var isRacing = scripts.Native("is-racing", call => call.SetVar(Answer, (uint)Go()));
        // The race is often there before a typed message is, and the game takes no other message while one types
        var showAtOnce = scripts.Native("show-at-once", call => ShowAtOnce(call.Context, call.Data(0)));
        scripts.Define("race", s => s
            .LockAll()
            .LoadText(0, "The RACE is about to begin!")
            .CallNative(showAtOnce)
            .Mark(s.Label("loading"))
            .Delay(1)
            .CallNative(isRacing)
            .GotoIf(Answer, Comparison.Equal, (int)Going.Loading, s.Label("loading"))
            .GotoIf(Answer, Comparison.Equal, (int)Going.NotShown, s.Label("not-shown"))
            .CloseMessage()
            .Goto(s.Label("check"))
            .Mark(s.Label("racing"))
            .Delay(1)
            .CallNative(isRacing)
            .Mark(s.Label("check"))
            .GotoIf(Answer, Comparison.Equal, (int)Going.On, s.Label("racing"))
            .GotoIf(Answer, Comparison.Equal, (int)Going.Left, s.Label("left"))
            .GotoIf(Answer, Comparison.Equal, (int)Going.NotShown, s.Label("not-shown"))
            .Goto(s.Label("done"))
            .Mark(s.Label("left"))
            .MsgBox("You left the RACE.", MessageBox.Default)
            .Goto(s.Label("done"))
            .Mark(s.Label("not-shown"))
            .MsgBox("The RACE couldn’t be shown.", MessageBox.Default)
            .Mark(s.Label("done"))
            .ReleaseAll()
            .End());
    }

    // The game's messageinstant script command, which the SDK's scripts don't have: the message box with all of its text
    private void ShowAtOnce(GuestContext context, uint text)
    {
        const uint Window = 0, FontNormal = 1, X = 0, Y = 1, NoDelay = 0, NoCallback = 0;
        _game.Functions.Call(context, "LoadMessageBoxAndBorderGfx");
        _game.Functions.Call(context, "DrawDialogueFrame", Window, 1);
        _game.Functions.Call(context, "AddTextPrinterParameterized", Window, FontNormal, text, X, Y, NoDelay, NoCallback);
    }
}
