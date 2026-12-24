// What a game server tells a player's PC about a race: how it opens, and every frame of it. Part of the race mod, CC BY-NC-SA 3.0
// (LICENSE.md).

using System.IO.Compression;
using System.Text;

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>A small picture in the GBA's 15-bit colors: a byte a pixel, 0 for clear or else a color's place in <paramref name="Colors"/>, counted from 1.</summary>
internal sealed record RacerSprite(int Width, int Height, ushort[] Colors, byte[] Pixels)
{
    public static readonly RacerSprite Empty = new(0, 0, [], []);

    /// <summary>The picture as 8-bit RGBA rows.</summary>
    public byte[] ToRgba()
    {
        var rgba = new byte[Pixels.Length * 4];
        for (int i = 0; i < Pixels.Length; i++)
        {
            if (Pixels[i] != 0)
            {
                int color = Colors[Pixels[i] - 1];
                (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (Widen(color), Widen(color >> 5), Widen(color >> 10), 255);
            }
        }

        return rgba;
    }

    /// <summary>Writes the picture for <see cref="Read"/>.</summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write((byte)Width);
        writer.Write((byte)Height);
        writer.Write((byte)Colors.Length);
        foreach (ushort color in Colors)
        {
            writer.Write(color);
        }

        writer.Write(Pixels);
    }

    public static RacerSprite Read(BinaryReader reader)
    {
        int width = reader.ReadByte(), height = reader.ReadByte();
        ushort[] colors = reader.ReadMany(reader.ReadByte(), from => from.ReadUInt16());
        return new RacerSprite(width, height, colors, reader.ReadBytes(width * height));
    }

    // A 5-bit channel as 8 bits
    private static byte Widen(int channel) => (byte)((channel & 31) * 255 / 31);
}

/// <summary>
/// How a racer looks: their name, and their character on what they surf on from behind, from its left and from the front, and
/// diving. From the right they are the left's mirror image, as in the game.
/// </summary>
internal sealed record RacerLook(string Name, RacerSprite Behind, RacerSprite Left, RacerSprite Front, RacerSprite Diver)
{
    /// <summary>Writes the look for <see cref="Read"/>.</summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write(Name);
        foreach (var sprite in (RacerSprite[])[Behind, Left, Front, Diver])
        {
            sprite.Write(writer);
        }
    }

    public static RacerLook Read(BinaryReader reader) =>
        new(reader.ReadString(), RacerSprite.Read(reader), RacerSprite.Read(reader), RacerSprite.Read(reader), RacerSprite.Read(reader));
}

/// <summary>What the race's view opens with: every racer in the order of the grid, and which of them this PC's player is.</summary>
internal sealed record RaceOpening(int Me, IReadOnlyList<RacerLook> Racers)
{
    /// <summary>Packs the opening, for <see cref="Unpack"/>.</summary>
    public byte[] Pack()
    {
        using var packed = new MemoryStream();
        using (var writer = new BinaryWriter(new DeflateStream(packed, CompressionLevel.Optimal)))
        {
            writer.Write((byte)Me);
            writer.Write((byte)Racers.Count);
            foreach (var racer in Racers)
            {
                racer.Write(writer);
            }
        }

        return packed.ToArray();
    }

    public static RaceOpening Unpack(ReadOnlySpan<byte> packed)
    {
        using var reader = new BinaryReader(new DeflateStream(new MemoryStream(packed.ToArray()), CompressionMode.Decompress));
        int me = reader.ReadByte();
        return new RaceOpening(me, reader.ReadMany(reader.ReadByte(), RacerLook.Read));
    }
}

/// <summary>Where a race stands, as its view shows it.</summary>
internal enum RacePhase : byte
{
    /// <summary>On the grid, until the other racers' windows show the race too.</summary>
    Waiting,

    /// <summary>3, 2, 1.</summary>
    Countdown,

    Racing,

    /// <summary>Everyone has finished or left, or the time is up.</summary>
    Over,
}

/// <summary>What a racer is doing in one frame.</summary>
[Flags]
internal enum RacerDoing : byte
{
    None = 0,

    /// <summary>Not in the race any more: finished, or gone.</summary>
    Out = 1,

    Diving = 2,
    Turbo = 4,

    /// <summary>Set for one frame only, as a boost or the turbo goes off.</summary>
    Fired = 8,

    /// <summary>A Poké Ball hit them in this very frame.</summary>
    HitNow = 16,

    /// <summary>They threw a Poké Ball in this very frame.</summary>
    ThrewNow = 32,

    /// <summary>They hit a wall in this very frame, fast enough to splash.</summary>
    BumpedNow = 64,
    Drifting = 128,
}

/// <summary>One racer in one frame. Places are in the boat's own fixed point, 256 to a pixel.</summary>
internal readonly record struct RacerNow(int X, int Y, int Degrees, int Tilt, RacerDoing Doing, int BoostFrames, int SpinFrames, int SafeFrames,
    int Hits, int Rings, int Place, int FinishedAt);

/// <summary>A question such as "Leave the RACE?": the answer a player is on, or None while they aren't asked.</summary>
internal enum LeaveQuestion : byte
{
    None,
    Yes,
    No,
}

/// <summary>What only a racer's own PC is told: their boat whole, to drive it ahead of the server's answers, and what they hold.</summary>
/// <param name="ControlsNumber">The number of the controls this frame was run with.</param>
/// <param name="Boat">The boat (<see cref="BoatRace.Save"/>).</param>
internal sealed record RacerOwn(uint ControlsNumber, LeaveQuestion Leaving, int Balls, int Dives, int DivingFrames, int[] Boat)
{
    /// <summary>Packs it, to go after the frame every racer is told (<see cref="RaceFrame.Pack"/>).</summary>
    public byte[] Pack()
    {
        using var packed = new MemoryStream();
        using var writer = new BinaryWriter(packed);
        writer.Write(ControlsNumber);
        writer.Write((byte)Leaving);
        writer.Write((byte)Balls);
        writer.Write((byte)Dives);
        writer.Write((byte)DivingFrames);
        foreach (int value in Boat)
        {
            // The sign goes to the lowest bit, so that a small number is short whichever it has
            writer.Write7BitEncodedInt(value << 1 ^ value >> 31);
        }

        return packed.ToArray();
    }

    public static RacerOwn Unpack(BinaryReader reader) => new(reader.ReadUInt32(), (LeaveQuestion)reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
        reader.ReadByte(), reader.ReadMany(BoatRace.SavedSize, from =>
        {
            int value = from.Read7BitEncodedInt();
            return (int)((uint)value >> 1) ^ -(value & 1);
        }));
}

/// <summary>A frame of a race.</summary>
/// <param name="Clock">Frames since GO; in the countdown, frames until it.</param>
/// <param name="Pickups">What floats in the rings: each one's kind, its ring and its place across it (<see cref="ItemSpot"/>).</param>
/// <param name="Balls">The Poké Balls in the air, in pixels, and who threw each.</param>
internal sealed record RaceFrame(RacePhase Phase, int Clock, IReadOnlyList<RacerNow> Racers, IReadOnlyList<(PickupKind Kind, int Ring, int Across)> Pickups,
    IReadOnlyList<(float X, float Y, int Thrower)> Balls)
{
    // A ball's place is sent in sixteenths of a pixel
    private const float BallParts = 16;

    /// <summary>Packs what every racer's PC is told alike. <see cref="RacerOwn.Pack"/> goes after it.</summary>
    public byte[] Pack()
    {
        using var packed = new MemoryStream();
        using var writer = new BinaryWriter(packed);
        writer.Write((byte)Phase);
        writer.Write((ushort)Clock);
        writer.Write((byte)Racers.Count);
        foreach (var racer in Racers)
        {
            writer.Write(racer.X);
            writer.Write(racer.Y);
            writer.Write((ushort)racer.Degrees);
            writer.Write((sbyte)racer.Tilt);
            writer.Write((byte)racer.Doing);
            writer.Write((byte)racer.BoostFrames);
            writer.Write((byte)racer.SpinFrames);
            writer.Write((byte)racer.SafeFrames);
            writer.Write((byte)racer.Hits);
            writer.Write((byte)racer.Rings);
            writer.Write((byte)racer.Place);
            writer.Write((ushort)racer.FinishedAt);
        }

        writer.Write((byte)Pickups.Count);
        foreach (var (kind, ring, across) in Pickups)
        {
            writer.Write((byte)((int)kind << 2 | across + 1));
            writer.Write((byte)ring);
        }

        writer.Write((byte)Balls.Count);
        foreach (var (x, y, thrower) in Balls)
        {
            writer.Write((ushort)Math.Clamp(x * BallParts, 0, ushort.MaxValue));
            writer.Write((ushort)Math.Clamp(y * BallParts, 0, ushort.MaxValue));
            writer.Write((byte)thrower);
        }

        return packed.ToArray();
    }

    /// <summary>Reads a frame and the racer's own part after it.</summary>
    public static (RaceFrame Frame, RacerOwn Own) Unpack(ReadOnlySpan<byte> packed)
    {
        using var reader = new BinaryReader(new MemoryStream(packed.ToArray()), Encoding.UTF8);
        var phase = (RacePhase)reader.ReadByte();
        int clock = reader.ReadUInt16();
        var racers = reader.ReadMany(reader.ReadByte(), from => new RacerNow(from.ReadInt32(), from.ReadInt32(), from.ReadUInt16(), from.ReadSByte(),
            (RacerDoing)from.ReadByte(), from.ReadByte(), from.ReadByte(), from.ReadByte(), from.ReadByte(), from.ReadByte(), from.ReadByte(), from.ReadUInt16()));
        var pickups = reader.ReadMany(reader.ReadByte(), from =>
        {
            int what = from.ReadByte();
            return ((PickupKind)(what >> 2), (int)from.ReadByte(), (what & 3) - 1);
        });
        var balls = reader.ReadMany(reader.ReadByte(), from => (from.ReadUInt16() / BallParts, from.ReadUInt16() / BallParts, (int)from.ReadByte()));
        return (new RaceFrame(phase, clock, racers, pickups, balls), RacerOwn.Unpack(reader));
    }
}

internal static class RaceReading
{
    /// <summary>Reads <paramref name="count"/> things one after another.</summary>
    public static T[] ReadMany<T>(this BinaryReader reader, int count, Func<BinaryReader, T> read) =>
        [.. Enumerable.Range(0, count).Select(_ => read(reader))];
}
