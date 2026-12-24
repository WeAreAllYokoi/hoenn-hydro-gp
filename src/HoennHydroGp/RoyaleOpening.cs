// What the battle royale's view opens with. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using System.IO.Compression;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Electrode's pictures from the player's own game: as it follows its trainer, seen from the front, and its icon in the party menu. The icon
/// stands in for the first where the game has none.</summary>
internal sealed record ElectrodePictures(RacerSprite Follower, RacerSprite Icon)
{
    public static readonly ElectrodePictures None = new(RacerSprite.Empty, RacerSprite.Empty);
}

/// <summary>What every rider's view opens with, alike for all.</summary>
/// <param name="Health">What a rider starts with, which is a full bar.</param>
/// <param name="DivesHeld">The most dives a rider can hold.</param>
/// <param name="HasRamps">Whether the sea has ramps.</param>
/// <param name="Riders">Every rider, by their number in the round.</param>
internal sealed record RoyaleOpening(int Health, int DivesHeld, bool HasRamps, ElectrodePictures Electrode, IReadOnlyList<RacerLook> Riders)
{
    /// <summary>Packs it for <see cref="Unpack"/>. The number of the rider whose view it is goes before it (<see cref="For"/>).</summary>
    public byte[] Pack()
    {
        using var packed = new MemoryStream();
        using (var writer = new BinaryWriter(new DeflateStream(packed, CompressionLevel.Optimal)))
        {
            writer.Write((ushort)Health);
            writer.Write((byte)DivesHeld);
            writer.Write(HasRamps);
            Electrode.Follower.Write(writer);
            Electrode.Icon.Write(writer);
            writer.Write((byte)Riders.Count);
            foreach (var rider in Riders)
            {
                rider.Write(writer);
            }
        }

        return packed.ToArray();
    }

    /// <summary>What the view of rider <paramref name="me"/> opens with, from what <see cref="Pack"/> gave.</summary>
    public static byte[] For(int me, byte[] packed) => [(byte)me, .. packed];

    public static (int Me, RoyaleOpening Opening) Unpack(ReadOnlySpan<byte> opening)
    {
        using var reader = new BinaryReader(new DeflateStream(new MemoryStream(opening[1..].ToArray()), CompressionMode.Decompress));
        return (opening[0], new RoyaleOpening(reader.ReadUInt16(), reader.ReadByte(), reader.ReadBoolean(),
            new ElectrodePictures(RacerSprite.Read(reader), RacerSprite.Read(reader)), reader.ReadMany(reader.ReadByte(), RacerLook.Read)));
    }
}
