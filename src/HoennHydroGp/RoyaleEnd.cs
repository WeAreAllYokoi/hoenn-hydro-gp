// The end of a battle royale as its riders' PCs are told it: everyone's place and points, and a tie for 1st. Part of the race mod,
// CC BY-NC-SA 3.0 (LICENSE.md).

using EmeraldExpansion.Sdk.MiniGames;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>One rider in the results.</summary>
/// <param name="Place">0 for one who left while still in.</param>
/// <param name="Points">Null while a tie for their place isn't settled.</param>
internal readonly record struct RoyaleResult(int Rider, int Place, int? Points);

/// <summary>What a rider's PC is told once the round is over, after their own part of the frame.</summary>
/// <param name="Results">Everyone, the best first.</param>
/// <param name="Tie">Where the rider stands in a tie for 1st.</param>
/// <param name="Other">The rider they tie with, or -1.</param>
/// <param name="Answer">The answer they are on, or None while the question isn't up.</param>
internal sealed record RoyaleEnd(IReadOnlyList<RoyaleResult> Results, SharedTie Tie = SharedTie.None, int Other = -1, LeaveQuestion Answer = LeaveQuestion.None)
{
    // Sent for points that aren't settled, so a place can give one fewer at most
    private const ushort NoPoints = ushort.MaxValue;
    public const int MostPoints = NoPoints - 1;

    public byte[] Pack()
    {
        using var packed = new MemoryStream();
        using var writer = new BinaryWriter(packed);
        writer.Write((byte)Tie);
        writer.Write((sbyte)Other);
        writer.Write((byte)Answer);
        writer.Write((byte)Results.Count);
        foreach (var (rider, place, points) in Results)
        {
            writer.Write((byte)rider);
            writer.Write((byte)place);
            writer.Write((ushort)(points ?? NoPoints));
        }

        return packed.ToArray();
    }

    public static RoyaleEnd Read(BinaryReader reader)
    {
        var (tie, other, answer) = ((SharedTie)reader.ReadByte(), reader.ReadSByte(), (LeaveQuestion)reader.ReadByte());
        return new RoyaleEnd(reader.ReadMany(reader.ReadByte(), from => new RoyaleResult(from.ReadByte(), from.ReadByte(),
            from.ReadUInt16() is var points && points == NoPoints ? null : points)), tie, other, answer);
    }
}
