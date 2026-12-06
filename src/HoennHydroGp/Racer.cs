// The racer: the player's own character surfing, seen from behind, on what they surf on in the overworld: their water ride from
// expansion-cosmetics, or the game's surfing Pokémon. Every picture and color comes from the player's game at run time, so the mod
// carries none of the game's art. Part of the water race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Puts the racer's picture in sprite tiles from tile 0 and its colors in sprite palette 0. One per player's game, because the
/// picture is put together in memory that belongs to that game.
/// </summary>
public sealed class RacerSprite
{
    private readonly ExpansionGame _game;

    public RacerSprite(ExpansionGame game) => _game = game;

    /// <summary>The game functions <see cref="Load"/> calls, for the mod's <c>Functions.Require</c>.</summary>
    public static readonly string[] GameFunctions =
    [
        "GetPlayerAvatarGraphicsIdByStateId", "GetObjectEventGraphicsInfo", "ADMG_GetPlayerCharacterGraphicsInfo",
        "ADMG_GetPlayerCharacterPalette", "FindObjectEventPaletteByTag", "FldEff_SurfBlob", "DestroySprite",
    ];

    /// <summary>
    /// OAM attribute 0 without the Y position: affine with double size, 4bpp, square. Attribute 1 is <see cref="Attribute1"/> with
    /// the X position, and attribute 2 is 0 (tile 0, priority 0, palette 0).
    /// </summary>
    public const ushort Attribute0 = 0x0300;

    /// <summary>OAM attribute 1 without the X position: 64 × 64, affine group 0.</summary>
    public const ushort Attribute1 = 0xC000;

    // GBA memory (GBATEK): sprite tiles and sprite palettes. Sprites are mapped in 2D, as the race sets DISPCNT: each row of a
    // sprite's tiles starts 32 tiles after the one above.
    private const uint SpriteTiles = 0x06010000, SpritePalettes = 0x05000200;
    private const int Size = 64, TileBytes = 32, TilesPerRow = 32, Clear = -1;

    // PLAYER_AVATAR_STATE_SURFING; ANIM_STD_FACE_NORTH, the picture from behind
    private const uint Surfing = 3, FaceNorth = 1;

    // struct ObjectEventGraphicsInfo and SpriteTemplate in the game, which the SDK doesn't describe
    private const uint InfoPaletteTag = 2, InfoAnims = 0x18, InfoImages = 0x1C;

    // Where the pictures go in the 64 × 64 sprite: the surfing Pokémon's or ride's 32 × 32 at (16, 28), as the overworld centers
    // the two sprites on the same point. The rider's 32 × 32 is 8 above it, and a ride 64 tall (the sailboat) starts 16 above it.
    private const int Left = 16, BlobTop = 28, RiderAbove = 8;

    /// <summary>Chooses nothing: the racer is the player as they surf in the overworld.</summary>
    public void Load(GuestContext ctx)
    {
        var pixels = new int[Size * Size];
        Array.Fill(pixels, Clear);
        DrawBlob(ctx, pixels);
        DrawRider(ctx, pixels);

        var (tiles, palette) = Reduce(pixels);
        (_tiles, _palette) = (tiles, palette);
        for (int row = 0; row < Size / 8; row++)
        {
            for (int i = 0; i < Size / 8 * TileBytes; i += 2)
            {
                int at = row * Size / 8 * TileBytes + i;
                ctx.Write16(SpriteTiles + (uint)(row * TilesPerRow * TileBytes + i), (ushort)(tiles[at] | tiles[at + 1] << 8));
            }
        }

        for (int i = 0; i < 16; i++)
        {
            ctx.Write16(SpritePalettes + (uint)i * 2, palette[i]);
        }
    }

    private byte[]? _tiles;
    private ushort[]? _palette;

    /// <summary>
    /// The picture <see cref="Load"/> made, as 8-bit RGBA rows trimmed to the pixels in use, for a view that draws the racer
    /// itself (the 3D race view). Empty before <see cref="Load"/>.
    /// </summary>
    public (byte[] Rgba, int Width, int Height) Picture()
    {
        if (_tiles is null || _palette is null)
        {
            return ([], 0, 0);
        }

        int Index(int x, int y)
        {
            int pair = _tiles[(y / 8 * (Size / 8) + x / 8) * TileBytes + y % 8 * 4 + x % 8 / 2];
            return x % 2 == 0 ? pair & 15 : pair >> 4;
        }

        int left = Size, top = Size, right = -1, bottom = -1;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                if (Index(x, y) != 0)
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
            }
        }

        if (right < 0)
        {
            return ([], 0, 0);
        }

        int width = right - left + 1, height = bottom - top + 1;
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = Index(left + x, top + y), at = (y * width + x) * 4;
                if (index == 0)
                {
                    continue;
                }

                // 5-bit channels to 8-bit
                int c = _palette[index];
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) =
                    ((byte)((c & 31) * 255 / 31), (byte)((c >> 5 & 31) * 255 / 31), (byte)((c >> 10 & 31) * 255 / 31), 255);
            }
        }

        return (rgba, width, height);
    }

    // The player's surfing picture from behind: a created character's own, or Brendan's or May's
    private void DrawRider(GuestContext ctx, int[] pixels)
    {
        uint graphicsId = _game.Functions.Call(ctx, "GetPlayerAvatarGraphicsIdByStateId", Surfing).AsUInt32();
        uint info = _game.Functions.Call(ctx, "ADMG_GetPlayerCharacterGraphicsInfo", graphicsId).AsUInt32();
        uint colors;
        if (info != 0)
        {
            colors = ctx.Read32(_game.Functions.Call(ctx, "ADMG_GetPlayerCharacterPalette").AsUInt32());
        }
        else
        {
            info = _game.Functions.Call(ctx, "GetObjectEventGraphicsInfo", graphicsId).AsUInt32();
            colors = ctx.Read32(_game.Functions.Call(ctx, "FindObjectEventPaletteByTag", ctx.Read16(info + InfoPaletteTag)).AsUInt32());
        }

        var (data, height) = Frame(ctx, ctx.Read32(info + InfoAnims), ctx.Read32(info + InfoImages));
        Paint(ctx, pixels, data, height, colors, BlobTop - RiderAbove);
    }

    // The surfing Pokémon or the ride: the game makes the sprite it surfs on, which expansion-cosmetics turns into the player's
    // ride, and the racer takes its picture and colors before it goes
    private void DrawBlob(GuestContext ctx, int[] pixels)
    {
        uint avatar = _game.Symbols.Address("gPlayerAvatar"), arguments = _game.Symbols.Address("gFieldEffectArguments");
        var sprite = _game.Layout.Struct("Sprite");
        ctx.Write32(arguments, 0);
        ctx.Write32(arguments + 4, 0);
        ctx.Write32(arguments + 8, ctx.Read8(avatar + (uint)_game.Layout.Struct("PlayerAvatar")["objectEventId"].Offset));
        uint id = _game.Functions.Call(ctx, "FldEff_SurfBlob").AsUInt32();
        if (id >= 64)
        {
            return;
        }

        uint blob = _game.Symbols.Address("gSprites") + id * (uint)sprite.Size;
        uint slot = (uint)ctx.Read16(blob + (uint)sprite["oam"].Offset + 4) >> 12;
        uint colors = _game.Symbols.Address("gPlttBufferUnfaded") + (256 + slot * 16) * 2;
        var (data, height) = Frame(ctx, ctx.Read32(blob + (uint)sprite["anims"].Offset), ctx.Read32(blob + (uint)sprite["images"].Offset));
        Paint(ctx, pixels, data, height, colors, BlobTop + 32 - height / 2 - 16);
        _game.Functions.Call(ctx, "DestroySprite", blob);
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

    /// <summary>
    /// Brings the picture's colors down to 15, as the character items' garage does: the least-used color goes into its nearest
    /// until 15 are left. A rider and a ride from expansion-cosmetics each have their own 15. Returns 4bpp tiles in rows of eight and
    /// 16 colors, the first clear.
    /// </summary>
    private static (byte[] Tiles, ushort[] Palette) Reduce(int[] pixels)
    {
        var (order, count) = CountColors(pixels);
        var into = MergeColors(order, count);
        var palette = order.Order().ToList();
        int Index(int c)
        {
            if (c == Clear)
            {
                return 0;
            }

            while (into.TryGetValue(c, out int next))
            {
                c = next;
            }

            return palette.IndexOf(c) + 1;
        }

        return (PackTiles(pixels, Index), [0, .. palette.Select(c => (ushort)c), .. new ushort[15 - palette.Count]]);
    }

    // The picture's colors in the order they first appear, and how many pixels use each; the clear color isn't counted
    private static (List<int> Order, Dictionary<int, long> Count) CountColors(int[] pixels)
    {
        var order = new List<int>();
        var count = new Dictionary<int, long>();
        foreach (int c in pixels)
        {
            if (c == Clear)
            {
                continue;
            }

            if (!count.TryAdd(c, 1))
            {
                count[c]++;
            }
            else
            {
                order.Add(c);
            }
        }

        return (order, count);
    }

    // Merges the least-used color into its nearest until 15 are left, and returns where each merged color went
    private static Dictionary<int, int> MergeColors(List<int> order, Dictionary<int, long> count)
    {
        var into = new Dictionary<int, int>();
        while (order.Count > 15)
        {
            (int From, int To) best = (0, 0);
            long least = long.MaxValue;
            foreach (int from in order)
            {
                foreach (int to in order)
                {
                    if (to == from || count[to] < count[from])
                    {
                        continue;
                    }

                    long d = Distance(from, to), key = d * d * count[from];
                    if (key < least)
                    {
                        (least, best) = (key, (from, to));
                    }
                }
            }

            count[best.To] += count[best.From];
            count.Remove(best.From);
            order.Remove(best.From);
            into[best.From] = best.To;
        }

        return into;
    }

    // How far apart two GBA colors look, red, green and blue weighted 2, 4 and 3
    private static long Distance(int a, int b)
    {
        long d = 0;
        int[] weights = [2, 4, 3];
        for (int s = 0, i = 0; s <= 10; s += 5, i++)
        {
            long k = (a >> s & 31) * 8 - (b >> s & 31) * 8;
            d += weights[i] * k * k;
        }

        return d;
    }

    // The picture as 4bpp tiles in rows of eight, each pixel's color number from index
    private static byte[] PackTiles(int[] pixels, Func<int, int> index)
    {
        var tiles = new byte[Size * Size / 2];
        int at = 0;
        for (int ty = 0; ty < Size; ty += 8)
        {
            for (int tx = 0; tx < Size; tx += 8)
            {
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x += 2)
                    {
                        tiles[at++] = (byte)(index(pixels[(ty + y) * Size + tx + x]) | index(pixels[(ty + y) * Size + tx + x + 1]) << 4);
                    }
                }
            }
        }

        return tiles;
    }
}
