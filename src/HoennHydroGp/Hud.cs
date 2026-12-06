// The race's heads-up display, drawn by the game's own window and text code in its own font and text palette, so the mod carries
// no font. Part of the water race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// The seconds left at the top right of the screen, and RUN OVER under them when the time is up, as Infinite Turbo Boat lays them
/// out (without its lap: the course has a finish instead). Text goes on BG0 (4bpp, charblock 3, screenblock 15) through the
/// game's window system: the strings are printed into a window's pixel buffer in RAM, and <c>CopyWindowToVram</c> queues the
/// copy to video memory, which the game's VBlank interrupt carries out. One instance serves one player's race;
/// <see cref="TearDown"/> gives back what <see cref="SetUp"/> took.
/// </summary>
internal sealed class RaceHud
{
    private readonly ExpansionGame _game;

    public RaceHud(ExpansionGame game) => _game = game;

    // BG palette bank 15, and the start of charblock 3, whose tile 0 every empty map entry of BG0 shows
    private const uint TextPalette = 0x050001E0, BlankTile = 0x0600C000;

    // include/fonts.h, include/text.h, include/window.h and include/constants/characters.h
    private const uint FontNormal = 1, SkipDraw = 0xFF, CopyGraphics = 2, CopyFull = 3;
    private const byte Transparent = 0, White = 1, DarkGray = 2;

    // The windows: the top line (two tile rows, the height of the normal font), and RUN OVER on the original's third row
    private const uint TopLine = 0, RunOver = 1;
    private const int ScreenWidth = 240, Margin = 2, Gap = 4, RunOverLeft = 10, RunOverWidth = 10;

    private uint _memory, _templates, _colors, _secondsLeft, _runOver, _number;
    private int _secondsLabelX, _secondsX, _runOverX;
    private int _seconds = -1;
    private bool _runOverShown;

    /// <summary>
    /// Sets the text background and windows up and loads the text palette. Call it once on the game thread, after the race's video
    /// is set up and BG0CNT written, while the screen is blank.
    /// </summary>
    public void SetUp(GuestContext ctx)
    {
        byte[] secondsLeft = Encode("SECONDS LEFT"), runOver = Encode("RUN OVER");

        // struct BgTemplate (include/bg.h) is two halfwords of bitfields; struct WindowTemplate (include/window.h) is 8 bytes, and a
        // list of them ends with DUMMY_WIN_TEMPLATE, whose bg is 0xFF
        byte[] templates =
        [
            .. Halfwords(3 << 2 | 15 << 4, 0),
            .. Window(left: 0, top: 0, width: ScreenWidth / 8, height: 2, baseBlock: 1),
            .. Window(left: RunOverLeft, top: 2, width: RunOverWidth, height: 2, baseBlock: 1 + ScreenWidth / 8 * 2),
            0xFF, 0, 0, 0, 0, 0, 0, 0,
        ];
        byte[] colors = [Transparent, White, DarkGray, 0];

        // One piece of the player's own memory holds everything the game reads: templates, colors, the two labels and a number
        int size = templates.Length + colors.Length + secondsLeft.Length + runOver.Length + 4;
        _memory = Guest.Machine.NativeMemory.Allocate(size, "water-race", 4);
        uint at = _memory;
        _templates = Put(ctx, ref at, templates);
        _colors = Put(ctx, ref at, colors);
        _secondsLeft = Put(ctx, ref at, secondsLeft);
        _runOver = Put(ctx, ref at, runOver);
        _number = at;

        // The game's own BG0 setup: InitBgsFromTemplates keeps the settings in RAM and writes no register, so the race's BG0CNT stays
        _game.Functions.Call(ctx, "InitBgsFromTemplates", 1, _templates, 1);
        _game.Functions.Call(ctx, "InitWindowsUnchecked", _templates + 4);

        // The text palette goes straight to video memory: with no VBlank callback, TransferPlttBuffer never copies the game's buffer
        uint palette = _game.Functions.Call(ctx, "GetOverworldTextboxPalettePtr").AsUInt32();
        for (uint i = 0; i < 16; i++)
        {
            ctx.Write16(TextPalette + i * 2, ctx.Read16(palette + i * 2));
        }

        for (uint i = 0; i < 32; i += 4)
        {
            ctx.Write32(BlankTile + i, 0);
        }

        // Where the text goes: the seconds against the right edge with their label before them, and RUN OVER in the middle of its
        // window
        _secondsX = ScreenWidth - Margin - Width(ctx, Number(ctx, "000"));
        _secondsLabelX = _secondsX - Gap - Width(ctx, _secondsLeft);
        _runOverX = (RunOverWidth * 8 - Width(ctx, _runOver)) / 2;

        foreach (uint window in (uint[])[TopLine, RunOver])
        {
            _game.Functions.Call(ctx, "FillWindowPixelBuffer", window, Transparent);
            _game.Functions.Call(ctx, "PutWindowTilemap", window);
            _game.Functions.Call(ctx, "CopyWindowToVram", window, CopyFull);
        }

        (_seconds, _runOverShown) = (-1, false);
    }

    /// <summary>
    /// Redraws what changed since the last frame: the seconds left (held once the run is over, as the
    /// original holds them), and RUN OVER, shown while <paramref name="isOver"/> and <paramref name="flash"/> are both true.
    /// </summary>
    public void Draw(GuestContext ctx, int secondsLeft, bool isOver, bool flash)
    {
        int seconds = isOver && _seconds >= 0 ? _seconds : Math.Clamp(secondsLeft, 0, 999);
        if (seconds != _seconds)
        {
            _seconds = seconds;
            _game.Functions.Call(ctx, "FillWindowPixelBuffer", TopLine, Transparent);
            Print(ctx, TopLine, _secondsLabelX, _secondsLeft);
            Print(ctx, TopLine, _secondsX, Number(ctx, seconds.ToString("000")));
            _game.Functions.Call(ctx, "CopyWindowToVram", TopLine, CopyGraphics);
        }

        bool showRunOver = isOver && flash;
        if (showRunOver != _runOverShown)
        {
            _runOverShown = showRunOver;
            _game.Functions.Call(ctx, "FillWindowPixelBuffer", RunOver, Transparent);
            if (showRunOver)
            {
                Print(ctx, RunOver, _runOverX, _runOver);
            }

            _game.Functions.Call(ctx, "CopyWindowToVram", RunOver, CopyGraphics);
        }
    }

    /// <summary>
    /// Frees the windows' buffers from the game's heap and the HUD's memory, before the game goes back to the overworld, which sets
    /// its own windows up over these.
    /// </summary>
    public void TearDown(GuestContext ctx)
    {
        if (_memory == 0)
        {
            return;
        }

        _game.Functions.Call(ctx, "FreeAllWindowBuffers");
        Guest.Machine.NativeMemory.Free(_memory);
        _memory = 0;
    }

    // AddTextPrinterParameterized3 with TEXT_SKIP_DRAW draws the whole string at once and leaves the copy to the caller
    private void Print(GuestContext ctx, uint window, int x, uint text) =>
        _game.Functions.Call(ctx, "AddTextPrinterParameterized3", window, FontNormal, (uint)x, 0, _colors, SkipDraw, text);

    private int Width(GuestContext ctx, uint text) => _game.Functions.Call(ctx, "GetStringWidth", FontNormal, text, 0).AsInt32();

    // The number's digits, in the one buffer kept for them
    private uint Number(GuestContext ctx, string digits)
    {
        ctx.WriteBytes(_number, Encode(digits));
        return _number;
    }

    private byte[] Encode(string text) => _game.Scripts.Encoding.EncodeText(text);

    private static uint Put(GuestContext ctx, ref uint at, byte[] bytes)
    {
        uint start = at;
        ctx.WriteBytes(start, bytes);
        at += (uint)bytes.Length;
        return start;
    }

    // A window on BG0 in palette bank 15
    private static byte[] Window(int left, int top, int width, int height, int baseBlock) =>
        [0, (byte)left, (byte)top, (byte)width, (byte)height, 15, .. Halfwords(baseBlock)];

    private static byte[] Halfwords(params int[] values) => [.. values.SelectMany(v => BitConverter.GetBytes((ushort)v))];
}
