// Electrode's pictures for the battle royale. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using ADMG101.ModApi;
using ADMG101.ModApi.Guest;
using EmeraldExpansion.Sdk;
using EmeraldExpansion.Sdk.Assets;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Reads them from a player's game, on its thread, so the mod carries none of the game's art.</summary>
internal static class ElectrodeReading
{
    private const string Species = "SPECIES_ELECTRODE";

    // The icon's 16 x 16 picture inside its 32 x 32 frame, and tiles of 4 bits a pixel
    private const int IconLeft = 8, IconTop = 12, IconSize = 16, TilesPerRow = 4, TileBytes = 32, TileSize = 8;

    public static ElectrodePictures Read(GuestContext context, ExpansionGame game)
    {
        var icon = Icon(context, game);
        return new ElectrodePictures(Follower(context, game) ?? icon, icon);
    }

    // Null in a game with Pokémon in the overworld turned off (OW_POKEMON_OBJECT_EVENTS), which has no such pictures
    private static RacerSprite? Follower(GuestContext context, ExpansionGame game)
    {
        try
        {
            var follower = game.OverworldPictures.ReadPokemon(context, Species);
            return new RacerSprite(follower.Width, follower.Height, follower.Palette[1..], follower.Pixels);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static RacerSprite Icon(GuestContext context, ExpansionGame game)
    {
        var assets = GameAssets.Current;
        if (assets?.IconPalettes is not { } palettes || !assets.TryGet(ModKey.Parse("game:pokemon/electrode/icon"), out var icon))
        {
            throw new NotSupportedException("This build's icon of Electrode can't be read.");
        }

        byte[] tiles = assets.Read(icon);
        uint palette = palettes + game.Species[game.Ids.Species[Species]].View.IconPalIndex * (uint)GameAssets.PaletteBytes;
        var pixels = new byte[IconSize * IconSize];
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = IconLeft + i % IconSize, y = IconTop + i / IconSize;
            int pair = tiles[(y / TileSize * TilesPerRow + x / TileSize) * TileBytes + y % TileSize * 4 + x % TileSize / 2];
            pixels[i] = (byte)(x % 2 == 0 ? pair & 15 : pair >> 4);
        }

        return new RacerSprite(IconSize, IconSize, [.. Enumerable.Range(1, 15).Select(color => context.Read16(palette + (uint)color * 2))], pixels);
    }
}
