// The water race's screen: it takes the game over from the overworld, sets the GBA's video up as Infinite Turbo Boat's AgbMain
// does, runs BoatRace once a frame and its Mode 7 floor once a scan line, and gives the game back to the overworld. Part of the
// water race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.Runtime.CompilerServices;
using ADMG101.ModApi;
using ADMG101.ModApi.Guest;
using ADMG101.ModApi.Servers;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Runs the race as a screen of its own. Only a scripted test starts it (<c>WATER_RACE_TEST</c>, then L in the overworld), and START
/// leaves it. A game server's players sign up for a race with <see cref="RaceSignUps"/>.
/// </summary>
public sealed class WaterRaceMod : IMod
{
    // GBA memory and registers (GBATEK)
    private const uint Io = 0x04000000, Palettes = 0x05000000, Vram = 0x06000000, Oam = 0x07000000;
    private const uint DispCnt = Io, VCount = Io + 6, Bg0Cnt = Io + 8, Bg1Cnt = Io + 0xA, Bg2Cnt = Io + 0xC, Bg3Cnt = Io + 0xE;
    private const uint Bg0HOfs = Io + 0x10, Bg1HOfs = Io + 0x14, Bg2Affine = Io + 0x20;
    private const uint WinIn = Io + 0x48, WinOut = Io + 0x4A, Mosaic = Io + 0x4C, BldCnt = Io + 0x50, BldAlpha = Io + 0x52;
    private const ushort HBlankInterrupt = 2, KeyL = 512;

    // Infinite Turbo Boat's video layout: 8bpp tiles in charblock 0, the font in charblock 2, text on screenblock 15, the sky on 24
    // and the 64 × 64 track on 25. Mode 1 with BG0, BG1, BG2 and sprites, sprites mapped in 2D. Here the floor's 256 tiles fill
    // charblock 0, the sky's are in charblock 1, the floor's 128 × 128 map is on screenblocks 16-23, the game's text (RaceHud) is in
    // charblock 3 and the sky on screenblock 30
    private const uint FloorTiles = Vram, SkyTiles = Vram + 0x4000, SkyMap = Vram + 30 * 0x800;
    private const uint FloorMap = Vram + 16 * 0x800;

    // The boat's art (tiles.img): tile 1 is its water, and tiles 32-127 are the sky, three rows of 32
    private const int BoatWater = 1, SkyFirst = 32, SkyCount = 96;

    // The background palette: the boat's sky colors from 1, the floor's after them, the game's text in the last 16
    private const int LastFloorColor = 239;

    /// <summary>
    /// Overworld pixels for each of the race's: a block of the map is one 8-pixel cell of the boat game's track, the original's own
    /// scale, so the floor shows twice the overworld's pixels across.
    /// </summary>
    internal const int Scale = 2;

    // How far ahead of the boat the floor is centred, and how far the boat goes before it's made again, in the race's pixels
    private const int FloorAhead = 128, FloorRemake = 80;
    private const ushort Display = 0x0001 | 0x0100 | 0x0200 | 0x0400 | 0x1000, ForcedBlank = 0x0080;

    private enum Stage
    {
        Off,
        Setup,
        Racing,
    }

    // What the mod keeps for one player's game: a game server runs many at once
    private sealed class Player
    {
        public Stage Stage;
        public BoatRace? Race;
        public long Frame;
        public ushort LastKeys;
        public RaceHud? Hud;
        public RacerSprite? Racer;
        public int FloorX = int.MinValue / 2, FloorY;
        public TestPilot? Pilot;
        public long FinishedAt;
    }

    private readonly ConditionalWeakTable<object, Player> _players = [];
    private readonly Course _course = Course.Islands;
    private byte[] _boatTiles = [];
    private ushort[] _boatPalette = [];
    private byte[] _skyTiles = [];
    private ushort[] _skyColors = [];
    private readonly Lock _artLock = new();
    private CourseArt? _art;

    // aislop-ignore-next-line ai-slop/csharp-null-forgiving -- set in Load, before the game runs any of the mod's hooks
    private ExpansionGame _game = null!;
    // aislop-ignore-next-line ai-slop/csharp-null-forgiving -- set in Load, before the game runs any of the mod's hooks
    private Mod _mod = null!;
    private uint _main, _callback1, _heldKeys, _frame, _hblank, _returnToField;

    private Player Me => _players.GetValue(Guest.Machine.Current, _ => new Player());

    public void Load(Mod mod)
    {
        _mod = mod;
        _game = ExpansionSdk.Attach(mod);
        // The launcher builds the course with no game window open, so this is provided wherever the mod loads
        mod.Provide<IViewPreparation>(new CoursePreparation(mod, _game));
        mod.Provide<IServerMiniGamesUser>(new RaceSignUps(mod, _game));
        _main = _game.Symbols.Address("gMain");
        var main = _game.Layout.Struct("Main");
        _callback1 = (uint)main["callback1"].Offset;
        _heldKeys = (uint)main["heldKeys"].Offset;
        _returnToField = _game.Symbols.Address("CB2_ReturnToField") | 1u;
        _game.Functions.Require("SetMainCallback2", "SetVBlankCallback", "SetHBlankCallback", "EnableInterrupts", "DisableInterrupts",
            "ScanlineEffect_Stop", "CleanupOverworldWindowsAndTilemaps", "InitBgsFromTemplates", "InitWindowsUnchecked",
            "FillWindowPixelBuffer", "PutWindowTilemap", "CopyWindowToVram", "AddTextPrinterParameterized3", "GetStringWidth",
            "GetOverworldTextboxPalettePtr", "FreeAllWindowBuffers", "DecompressDataWithHeaderWram");

        _game.Functions.Require(RacerSprite.GameFunctions);
        byte[] palette;
        (_boatTiles, palette) = Image("tiles.img");
        _boatPalette = [.. Enumerable.Range(0, palette.Length / 2).Select(i => BitConverter.ToUInt16(palette, i * 2))];

        // The sky's tiles with their colors numbered from 1, in the order they first appear
        var skyColors = new List<ushort>();
        _skyTiles = new byte[SkyCount * 64];
        for (int i = 0; i < _skyTiles.Length; i++)
        {
            ushort color = _boatPalette[_boatTiles[SkyFirst * 64 + i]];
            int at = skyColors.IndexOf(color);
            if (at < 0)
            {
                skyColors.Add(color);
                at = skyColors.Count - 1;
            }

            _skyTiles[i] = (byte)(at + 1);
        }

        _skyColors = [.. skyColors];

        _frame = mod.RegisterNativeFunction("water-race:frame", "void()", call => { Frame(call.Context); return 0; });
        _hblank = mod.RegisterNativeFunction("water-race:hblank", "void()", call => { HBlank(call.Context); return 0; });

        // A scripted test starts the race with L in the overworld, where L does nothing by default
        if (Environment.GetEnvironmentVariable("WATER_RACE_TEST") is not null)
        {
            uint newKeys = (uint)main["newKeys"].Offset;
            _game.Functions.HookReturn("CB2_Overworld", ctx =>
            {
                if ((ctx.Read16(_main + newKeys) & KeyL) != 0)
                {
                    _game.RunAtFieldBoundary(Start);
                }
            });
        }
    }

    // Leaves the overworld for the race, as the Start menu does before it opens the Pokédex
    private void Start(GuestContext ctx)
    {
        var me = Me;
        if (me.Stage != Stage.Off)
        {
            return;
        }

        _game.Functions.Call(ctx, "CleanupOverworldWindowsAndTilemaps");
        _game.Functions.Call(ctx, "ScanlineEffect_Stop");
        _game.Functions.Call(ctx, "SetVBlankCallback", 0);
        _game.Functions.Call(ctx, "SetHBlankCallback", 0);
        ctx.Write32(_main + _callback1, 0);
        me.Stage = Stage.Setup;
        var art = Art(ctx);
        me.Race = new BoatRace((x, y) => !art.IsWater(x >> 3, y >> 3));
        me.Race.Reset(_course.StartX * 8 + 4, _course.StartY * 8 + 4, _course.StartDegrees);
        me.Pilot = Environment.GetEnvironmentVariable("WATER_RACE_PILOT") is not null ? new TestPilot() : null;
        me.FloorX = int.MinValue / 2;
        _game.Functions.Call(ctx, "SetMainCallback2", _frame);
        _mod.Log.Info("The water race started.");
    }

    // The main callback, once a frame while the game waits out VBlank
    private void Frame(GuestContext ctx)
    {
        var me = Me;
        if (me.Race is not { } race)
        {
            return;
        }

        if (me.Stage == Stage.Setup)
        {
            SetUpVideo(ctx, race, me.Racer ??= new RacerSprite(_game));
            me.Hud = new RaceHud(_game);
            me.Hud.SetUp(ctx);
            ctx.Write16(DispCnt, Display);
            me.Stage = Stage.Racing;
        }

        ushort keys = ctx.Read16(_main + _heldKeys);
        bool pressed(ushort key) => (keys & key) != 0 && (me.LastKeys & key) == 0;
        if (pressed(BoatRace.KeyStart) || me.FinishedAt != 0 && me.Frame > me.FinishedAt + 120)
        {
            Leave(ctx, me);
            return;
        }

        me.LastKeys = keys;
        me.Frame++;

        race.Step(me.FinishedAt != 0 ? (ushort)0 : me.Pilot?.Keys(race.Position, race.CameraDegrees) ?? keys);
        var (x, y) = race.Position;
        if (me.FinishedAt == 0 && Art(ctx).IsFinish(x >> 3, y >> 3))
        {
            me.FinishedAt = me.Frame;
            _mod.Log.Info($"The racer finished in {me.Frame} frames.");
        }

        if (Environment.GetEnvironmentVariable("WATER_RACE_TEST") is not null && me.Frame % 60 == 0)
        {
            _mod.Log.Info($"Race frame {me.Frame}: block ({x >> 3}, {y >> 3}) of the course, heading {race.CameraDegrees}.");
        }

        UpdateFloor(ctx, me, race);
        Draw(ctx, race);
        me.Hud?.Draw(ctx, race.FramesLeft / 60, race.IsOver, race.Flash);
    }

    // The scan line about to be drawn gets its row of the floor, as hbl_isr does
    private void HBlank(GuestContext ctx)
    {
        if (Me.Race is not { } race)
        {
            return;
        }

        // The race's pixels are Scale of the floor's, so every step across the floor is Scale times as far
        var (pa, pb, pc, pd, x, y) = race.LineAffine(ctx.Read16(VCount));
        ctx.Write16(Bg2Affine, (ushort)(pa * Scale));
        ctx.Write16(Bg2Affine + 2, (ushort)(pb * Scale));
        ctx.Write16(Bg2Affine + 4, (ushort)(pc * Scale));
        ctx.Write16(Bg2Affine + 6, (ushort)(pd * Scale));
        ctx.Write32(Bg2Affine + 8, (uint)(x * Scale));
        ctx.Write32(Bg2Affine + 12, (uint)(y * Scale));
    }

    private void SetUpVideo(GuestContext ctx, BoatRace race, RacerSprite racer)
    {
        ctx.Write16(DispCnt, ForcedBlank);
        foreach (uint register in (uint[])[Bg0HOfs, Bg0HOfs + 2, Bg1HOfs, Bg1HOfs + 2, WinIn, WinOut, Mosaic, BldCnt, BldAlpha, Bg3Cnt])
        {
            ctx.Write16(register, 0);
        }

        racer.Load(ctx);
        if (Environment.GetEnvironmentVariable("WATER_RACE_TEST") is not null)
        {
            // For the 3D race view's test drive: viewer/racer_from_log.py turns this line into racer.png
            var (rgba, width, height) = racer.Picture();
            _mod.Log.Info($"Racer picture {width}x{height}: {Convert.ToBase64String(rgba)}");
        }

        // The sky: the boat's own, its top three rows as the original writes them (tile 0 is clear, the sky's start at 1), and the
        // backdrop past the floor's far edge in the sky's lowest color
        Copy16(ctx, SkyTiles, [.. new byte[64], .. _skyTiles]);
        var sky = new byte[0x800];
        for (int i = 0; i < SkyCount; i++)
        {
            BitConverter.TryWriteBytes(sky.AsSpan(i * 2), (ushort)(i + 1));
        }

        Copy16(ctx, SkyMap, sky);
        for (int i = 0; i < _skyColors.Length; i++)
        {
            ctx.Write16(Palettes + (uint)(i + 1) * 2, _skyColors[i]);
        }

        ctx.Write16(Palettes, _skyColors[_skyTiles[^1] - 1]);
        UpdateFloor(ctx, Me, race);

        // BG0: 4bpp text; BG1: 8bpp sky, 32 × 32, charblock 1; BG2: 8bpp affine floor, 128 × 128, wrapping
        ctx.Write16(Bg0Cnt, 3 << 2 | 15 << 8);
        ctx.Write16(Bg1Cnt, 0x80 | 1 << 2 | 30 << 8);
        ctx.Write16(Bg2Cnt, (ushort)(0x80 | 16 << 8 | 0x2000 | 3 << 14));

        // init_sprites puts all 128 off screen; the first affine group starts unrotated
        for (uint i = 0; i < 128; i++)
        {
            ctx.Write16(Oam + i * 8, 161);
            ctx.Write16(Oam + i * 8 + 2, 241);
            ctx.Write16(Oam + i * 8 + 4, 0);
        }

        _game.Functions.Call(ctx, "EnableInterrupts", HBlankInterrupt);
        _game.Functions.Call(ctx, "SetHBlankCallback", _hblank);
    }

    // The rest of the original's main loop but the text (RaceHud): the racer's sprite and tilt, and the sky's scroll
    private static void Draw(GuestContext ctx, BoatRace race)
    {
        // Sprite 1, the racer: 4bpp, affine with double size, 64 × 64, at (55, 24) so the doubled racer stands at the bottom of the screen, tile 0
        ctx.Write16(Oam + 8, RacerSprite.Attribute0 | 24);
        ctx.Write16(Oam + 8 + 2, RacerSprite.Attribute1 | 55);
        ctx.Write16(Oam + 8 + 4, 0);

        int angle = race.SpriteAngle;
        // Half the matrix draws the racer at twice its overworld size, as big as the original's boat
        ctx.Write16(Oam + 6, (ushort)(Fixed.Cos(angle) / 2));
        ctx.Write16(Oam + 14, (ushort)(-Fixed.Sin(angle) / 2));
        ctx.Write16(Oam + 22, (ushort)(Fixed.Sin(angle) / 2));
        ctx.Write16(Oam + 30, (ushort)(Fixed.Cos(angle) / 2));

        ctx.Write16(Bg1HOfs, (ushort)race.SkyboxScroll);
    }

    // Back to the overworld where the player stood, as the SDK's DexNav screen returns
    private void Leave(GuestContext ctx, Player me)
    {
        _game.Functions.Call(ctx, "SetHBlankCallback", 0);
        _game.Functions.Call(ctx, "DisableInterrupts", HBlankInterrupt);
        ctx.Write16(DispCnt, ForcedBlank);
        me.Hud?.TearDown(ctx);
        _mod.Log.Info($"The water race ended after {me.Frame} frames.");
        (me.Stage, me.Race, me.Hud, me.Frame, me.LastKeys, me.FinishedAt) = (Stage.Off, null, null, 0, 0, 0);
        _game.Functions.Call(ctx, "SetMainCallback2", _returnToField);
    }

    // The course's maps are the same in every player's game, so a server reads them once, in whichever game races first
    private CourseArt Art(GuestContext ctx)
    {
        lock (_artLock)
        {
            if (_art is null)
            {
                ushort[] water = [.. _boatTiles.Skip(BoatWater * 64).Take(64).Select(i => _boatPalette[i])];
                _art = new CourseArt(ctx, _game, _course, water);
                _mod.Log.Info($"The course is read: {_art.Width} × {_art.Height} blocks.");
            }

            return _art;
        }
    }

    // The floor is made again around a point ahead of the boat once the boat has gone far enough from where it was last made
    private void UpdateFloor(GuestContext ctx, Player me, BoatRace race)
    {
        var (x, y) = race.Position;
        int aheadX = x + Fixed.Sin(race.CameraDegrees) * FloorAhead / 256, aheadY = y - Fixed.Cos(race.CameraDegrees) * FloorAhead / 256;
        if (Math.Abs(aheadX - me.FloorX) < FloorRemake && Math.Abs(aheadY - me.FloorY) < FloorRemake)
        {
            return;
        }

        (me.FloorX, me.FloorY) = (aheadX, aheadY);
        var floor = Art(ctx).FloorAround(aheadX * Scale >> 3, aheadY * Scale >> 3, _skyColors.Length + 1, LastFloorColor);
        Copy16(ctx, FloorTiles, floor.Tiles);
        Copy16(ctx, FloorMap, floor.Map);
        for (int i = _skyColors.Length + 1; i <= LastFloorColor; i++)
        {
            ctx.Write16(Palettes + (uint)i * 2, floor.Palette[i]);
        }

        if (floor.TilesWanted >= CourseArt.MaxTiles || Environment.GetEnvironmentVariable("WATER_RACE_TEST") is not null)
        {
            _mod.Log.Info($"The floor around ({aheadX >> 3}, {aheadY >> 3}): {floor.TilesWanted} tiles wanted, {floor.ColorsUsed} colors.");
        }
    }

    // memcpy16: video memory takes halfwords, because a byte written to it lands in both halves (or nowhere, for sprites)
    private static void Copy16(GuestContext ctx, uint address, byte[] bytes)
    {
        for (int i = 0; i + 1 < bytes.Length; i += 2)
        {
            ctx.Write16(address + (uint)i, BitConverter.ToUInt16(bytes, i));
        }
    }

    // An image of Infinite Turbo Boat's assets: a 12-byte header (format, image length, palette length), the image, then its palette
    private static (byte[] Image, byte[] Palette) Image(string name)
    {
        using var stream = typeof(WaterRaceMod).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} isn't in the mod.");
        byte[] all = new byte[stream.Length];
        stream.ReadExactly(all);
        int image = BitConverter.ToInt32(all, 4), palette = BitConverter.ToUInt16(all, 8);
        return (all[12..(12 + image)], all[(12 + image)..(12 + image + palette)]);
    }
}
