// The racer's pictures: the player's own character surfing, on what they surf on in the overworld (their water ride from
// expansion-cosmetics, or the game's surfing Pokémon), and diving. Every picture and color comes from the player's game at run time, so the
// mod carries none of the game's art. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Reads how a racer looks from their own game, for a view that draws them itself.</summary>
internal static class RacerPicture
{
    /// <summary>The game functions <see cref="Read"/> calls, for the mod's <c>Functions.Require</c>.</summary>
    public static readonly string[] GameFunctions =
    [
        "GetPlayerAvatarGraphicsIdByStateId", "GetObjectEventGraphicsInfo", "ADMG_GetPlayerCharacterGraphicsInfo",
        "ADMG_GetPlayerCharacterPalette", "FindObjectEventPaletteByTag", "FldEff_SurfBlob", "DestroySprite",
    ];

    private const int Size = 64, TileBytes = 32, Clear = -1, NameLength = 8;

    // PLAYER_AVATAR_STATE_SURFING and _UNDERWATER
    private const uint Surfing = 3, Underwater = 4;

    // ANIM_STD_FACE_SOUTH, _NORTH and _WEST: from the front, from behind and from the left
    private const uint FaceSouth = 0, FaceNorth = 1, FaceWest = 2;

    // struct ObjectEventGraphicsInfo and SpriteTemplate in the game, which the SDK doesn't describe
    private const uint InfoPaletteTag = 2, InfoAnims = 0x18, InfoImages = 0x1C;

    // struct SpritePalette's tag, after its colors' address
    private const uint PaletteTag = 4;

    // Where the pictures go in the 64 × 64 sprite: the surfing Pokémon's or ride's 32 × 32 at (16, 28), as the overworld centers
    // the two sprites on the same point. The rider's 32 × 32 is 8 above it, and a ride 64 tall (the sailboat) starts 16 above it.
    private const int Left = 16, BlobTop = 28, RiderAbove = 8;

    /// <summary>
    /// The racer's name and pictures, each picture trimmed to the pixels in use. Call it while the player is in the overworld, on
    /// their game's thread.
    /// </summary>
    public static RacerLook Read(GuestContext ctx, ExpansionGame game)
    {
        uint[] facings = [FaceNorth, FaceWest, FaceSouth];
        var pictures = facings.Select(_ => Blank()).ToArray();
        DrawBlob(ctx, game, facings, pictures);
        foreach (var (facing, picture) in facings.Zip(pictures))
        {
            DrawRider(ctx, game, Surfing, facing, picture);
        }

        int[] diver = Blank();
        DrawRider(ctx, game, Underwater, FaceNorth, diver);
        return new RacerLook(Name(ctx, game), Trimmed(pictures[0]), Trimmed(pictures[1]), Trimmed(pictures[2]), Trimmed(diver));
    }

    private static string Name(GuestContext ctx, ExpansionGame game)
    {
        uint at = ctx.Read32(game.Symbols.Address("gSaveBlock2Ptr")) + (uint)game.Layout.Struct("SaveBlock2")["playerName"].Offset;
        var text = game.Layout.StateLayout?.Text ?? throw new NotSupportedException("This build's text can't be read.");
        return text.Decode((byte[])[.. Enumerable.Range(0, NameLength).Select(i => ctx.Read8(at + (uint)i))]);
    }

    private static int[] Blank()
    {
        var pixels = new int[Size * Size];
        Array.Fill(pixels, Clear);
        return pixels;
    }

    private static RacerSprite Trimmed(int[] pixels)
    {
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
            return RacerSprite.Empty;
        }

        // Two palettes of 15 colors at most, so a color's number fits in a byte
        var colors = pixels.Where(color => color != Clear).Distinct().Select(color => (ushort)color).ToArray();
        int width = right - left + 1, height = bottom - top + 1;
        var picture = new byte[width * height];
        for (int i = 0; i < picture.Length; i++)
        {
            int color = pixels[(top + i / width) * Size + left + i % width];
            picture[i] = (byte)(color == Clear ? 0 : Array.IndexOf(colors, (ushort)color) + 1);
        }

        return new RacerSprite(width, height, colors, picture);
    }

    // The player's picture in one of the avatar's states: a created character's own, or Brendan's or May's
    private static void DrawRider(GuestContext ctx, ExpansionGame game, uint state, uint facing, int[] pixels)
    {
        uint graphicsId = game.Functions.Call(ctx, "GetPlayerAvatarGraphicsIdByStateId", state).AsUInt32();
        uint info = game.Functions.Call(ctx, "ADMG_GetPlayerCharacterGraphicsInfo", graphicsId).AsUInt32();
        uint palette = 0;
        if (info != 0)
        {
            palette = game.Functions.Call(ctx, "ADMG_GetPlayerCharacterPalette").AsUInt32();
        }
        else
        {
            info = game.Functions.Call(ctx, "GetObjectEventGraphicsInfo", graphicsId).AsUInt32();
        }

        // A created character dives in Emerald's own colors, not in their own
        uint tag = ctx.Read16(info + InfoPaletteTag);
        if (palette == 0 || ctx.Read16(palette + PaletteTag) != tag)
        {
            palette = game.Functions.Call(ctx, "FindObjectEventPaletteByTag", tag).AsUInt32();
        }

        uint colors = ctx.Read32(palette);

        var (data, height) = Frame(ctx, ctx.Read32(info + InfoAnims), ctx.Read32(info + InfoImages), facing);
        Paint(ctx, pixels, data, height, colors, BlobTop - RiderAbove);
    }

    // The surfing Pokémon or the ride: the game makes the sprite it surfs on, which expansion-cosmetics turns into the player's
    // ride, and the racer takes its picture and colors before it goes
    private static void DrawBlob(GuestContext ctx, ExpansionGame game, uint[] facings, int[][] pictures)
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
        uint anims = ctx.Read32(blob + (uint)sprite["anims"].Offset), images = ctx.Read32(blob + (uint)sprite["images"].Offset);
        foreach (var (facing, picture) in facings.Zip(pictures))
        {
            var (data, height) = Frame(ctx, anims, images, facing);
            Paint(ctx, picture, data, height, colors, BlobTop + 32 - height / 2 - 16);
        }

        game.Functions.Call(ctx, "DestroySprite", blob);
    }

    // The picture an animation table shows facing one way: its data and height, 32 wide
    private static (uint Data, int Height) Frame(GuestContext ctx, uint anims, uint images, uint facing)
    {
        uint frame = ctx.Read16(ctx.Read32(anims + facing * 4));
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
