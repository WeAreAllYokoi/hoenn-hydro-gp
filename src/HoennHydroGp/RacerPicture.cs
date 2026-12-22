// The racer's picture: the player's own character surfing, seen from behind, on what they surf on in the overworld: their water ride
// from expansion-cosmetics, or the game's surfing Pokémon. Every picture and color comes from the player's game at run time, so the
// mod carries none of the game's art. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Reads the racer's picture from a player's game, for a view that draws the racer itself.</summary>
internal static class RacerPicture
{
    /// <summary>The game functions <see cref="Read"/> calls, for the mod's <c>Functions.Require</c>.</summary>
    public static readonly string[] GameFunctions =
    [
        "GetPlayerAvatarGraphicsIdByStateId", "GetObjectEventGraphicsInfo", "ADMG_GetPlayerCharacterGraphicsInfo",
        "ADMG_GetPlayerCharacterPalette", "FindObjectEventPaletteByTag", "FldEff_SurfBlob", "DestroySprite",
    ];

    private const int Size = 64, TileBytes = 32, Clear = -1;

    // PLAYER_AVATAR_STATE_SURFING; ANIM_STD_FACE_NORTH, the picture from behind
    private const uint Surfing = 3, FaceNorth = 1;

    // struct ObjectEventGraphicsInfo and SpriteTemplate in the game, which the SDK doesn't describe
    private const uint InfoPaletteTag = 2, InfoAnims = 0x18, InfoImages = 0x1C;

    // Where the pictures go in the 64 × 64 sprite: the surfing Pokémon's or ride's 32 × 32 at (16, 28), as the overworld centers
    // the two sprites on the same point. The rider's 32 × 32 is 8 above it, and a ride 64 tall (the sailboat) starts 16 above it.
    private const int Left = 16, BlobTop = 28, RiderAbove = 8;

    /// <summary>
    /// The picture as 8-bit RGBA rows, trimmed to the pixels in use; empty when the game has none. Call it while the player is in
    /// the overworld, on their game's thread.
    /// </summary>
    public static (byte[] Rgba, int Width, int Height) Read(GuestContext ctx, ExpansionGame game)
    {
        var pixels = new int[Size * Size];
        Array.Fill(pixels, Clear);
        DrawBlob(ctx, game, pixels);
        DrawRider(ctx, game, pixels);

        int left = Size, top = Size, right = -1, bottom = -1;
        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i] != Clear)
            {
                (left, top, right, bottom) = (Math.Min(left, i % Size), Math.Min(top, i / Size), Math.Max(right, i % Size), Math.Max(bottom, i / Size));
            }
        }

        if (right < 0)
        {
            return ([], 0, 0);
        }

        int width = right - left + 1, height = bottom - top + 1;
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            int color = pixels[(top + i / width) * Size + left + i % width];
            if (color != Clear)
            {
                (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (Widen(color), Widen(color >> 5), Widen(color >> 10), 255);
            }
        }

        return (rgba, width, height);
    }

    // A 5-bit channel as 8 bits
    private static byte Widen(int channel) => (byte)((channel & 31) * 255 / 31);

    // The player's surfing picture from behind: a created character's own, or Brendan's or May's
    private static void DrawRider(GuestContext ctx, ExpansionGame game, int[] pixels)
    {
        uint graphicsId = game.Functions.Call(ctx, "GetPlayerAvatarGraphicsIdByStateId", Surfing).AsUInt32();
        uint info = game.Functions.Call(ctx, "ADMG_GetPlayerCharacterGraphicsInfo", graphicsId).AsUInt32();
        uint colors;
        if (info != 0)
        {
            colors = ctx.Read32(game.Functions.Call(ctx, "ADMG_GetPlayerCharacterPalette").AsUInt32());
        }
        else
        {
            info = game.Functions.Call(ctx, "GetObjectEventGraphicsInfo", graphicsId).AsUInt32();
            colors = ctx.Read32(game.Functions.Call(ctx, "FindObjectEventPaletteByTag", ctx.Read16(info + InfoPaletteTag)).AsUInt32());
        }

        var (data, height) = Frame(ctx, ctx.Read32(info + InfoAnims), ctx.Read32(info + InfoImages));
        Paint(ctx, pixels, data, height, colors, BlobTop - RiderAbove);
    }

    // The surfing Pokémon or the ride: the game makes the sprite it surfs on, which expansion-cosmetics turns into the player's
    // ride, and the racer takes its picture and colors before it goes
    private static void DrawBlob(GuestContext ctx, ExpansionGame game, int[] pixels)
    {
        uint avatar = game.Symbols.Address("gPlayerAvatar"), arguments = game.Symbols.Address("gFieldEffectArguments");
        var sprite = game.Layout.Struct("Sprite");
        ctx.Write32(arguments, 0);
        ctx.Write32(arguments + 4, 0);
        ctx.Write32(arguments + 8, ctx.Read8(avatar + (uint)game.Layout.Struct("PlayerAvatar")["objectEventId"].Offset));
        uint id = game.Functions.Call(ctx, "FldEff_SurfBlob").AsUInt32();
        if (id >= 64)
        {
            return;
        }

        uint blob = game.Symbols.Address("gSprites") + id * (uint)sprite.Size;
        uint slot = (uint)ctx.Read16(blob + (uint)sprite["oam"].Offset + 4) >> 12;
        uint colors = game.Symbols.Address("gPlttBufferUnfaded") + (256 + slot * 16) * 2;
        var (data, height) = Frame(ctx, ctx.Read32(blob + (uint)sprite["anims"].Offset), ctx.Read32(blob + (uint)sprite["images"].Offset));
        Paint(ctx, pixels, data, height, colors, BlobTop + 32 - height / 2 - 16);
        game.Functions.Call(ctx, "DestroySprite", blob);
    }

    // The picture an animation table shows facing north: its data and height, 32 wide
    private static (uint Data, int Height) Frame(GuestContext ctx, uint anims, uint images)
    {
        uint frame = ctx.Read16(ctx.Read32(anims + FaceNorth * 4));
        uint size = ctx.Read16(images + 4);
        uint data = ctx.Read8(images + 6) != 0 ? ctx.Read32(images) + frame * size : ctx.Read32(images + frame * 8);
        return (data, (int)size * 2 / 32);
    }

    // Copies a 32-wide 4bpp picture, tiles in rows of four, onto the racer as 15-bit colors; color 0 is clear
    private static void Paint(GuestContext ctx, int[] pixels, uint data, int height, uint colors, int top)
    {
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                int pair = ctx.Read8(data + (uint)((y / 8 * 4 + x / 8) * TileBytes + y % 8 * 4 + x % 8 / 2));
                int index = x % 2 == 0 ? pair & 15 : pair >> 4;
                if (index != 0 && top + y is >= 0 and < Size)
                {
                    pixels[(top + y) * Size + Left + x] = ctx.Read16(colors + (uint)index * 2) & 0x7FFF;
                }
            }
        }
    }
}
