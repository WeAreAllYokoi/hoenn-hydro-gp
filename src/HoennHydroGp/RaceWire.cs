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

    // A 5-bit channel as 8 bits
    private static byte Widen(int channel) => (byte)((channel & 31) * 255 / 31);
}

/// <summary>
/// How a racer looks: their name, and their character on what they surf on from behind, from its left and from the front, and
/// diving. From the right they are the left's mirror image, as in the game.
/// </summary>
internal sealed record RacerLook(string Name, RacerSprite Behind, RacerSprite Left, RacerSprite Front, RacerSprite Diver);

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
                writer.Write(racer.Name);
                foreach (var sprite in (RacerSprite[])[racer.Behind, racer.Left, racer.Front, racer.Diver])
                {
                    writer.Write((byte)sprite.Width);
                    writer.Write((byte)sprite.Height);
                    writer.Write((byte)sprite.Colors.Length);
                    foreach (ushort color in sprite.Colors)
                    {
                        writer.Write(color);
                    }

                    writer.Write(sprite.Pixels);
                }
            }
        }

        return packed.ToArray();
    }

    public static RaceOpening Unpack(ReadOnlySpan<byte> packed)
    {
        using var reader = new BinaryReader(new DeflateStream(new MemoryStream(packed.ToArray()), CompressionMode.Decompress));
        int me = reader.ReadByte();
        var racers = new RacerLook[reader.ReadByte()];
        for (int i = 0; i < racers.Length; i++)
        {
            racers[i] = new RacerLook(reader.ReadString(), Sprite(reader), Sprite(reader), Sprite(reader), Sprite(reader));
        }

        return new RaceOpening(me, racers);
    }

    private static RacerSprite Sprite(BinaryReader reader)
    {
        int width = reader.ReadByte(), height = reader.ReadByte();
        var colors = new ushort[reader.ReadByte()];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = reader.ReadUInt16();
        }

        return new RacerSprite(width, height, colors, reader.ReadBytes(width * height));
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

    /// <summary>A boost or the turbo fired in this very frame.</summary>
    Fired = 8,

    /// <summary>A Poké Ball hit them in this very frame.</summary>
    HitNow = 16,
}

/// <summary>One racer in one frame. Places are in the boat's own fixed point, 256 to a pixel.</summary>
internal readonly record struct RacerNow(int X, int Y, int Degrees, int Tilt, RacerDoing Doing, int BoostFrames, int SpinFrames, int SafeFrames,
    int Hits, int Rings, int Place, int FinishedAt);

/// <summary>The question whether to leave the race, while a player is asked it.</summary>
internal enum LeaveQuestion : byte
{
    None,
    Yes,
    No,
}

/// <summary>What only a racer's own PC is told: their boat whole, to drive it ahead of the server's answers, and what they hold.</summary>
/// <param name="ControlsNumber">The number of the controls this frame was run with.</param>
/// <param name="Boat">The boat (<see cref="BoatRace.Save"/>).</param>
internal sealed record RacerOwn(uint ControlsNumber, LeaveQuestion Leaving, int Balls, int Dives, int DivingFrames, int[] Boat);

/// <summary>A frame of a race.</summary>
/// <param name="Clock">Frames since GO; in the countdown, frames until it.</param>
/// <param name="Pickups">What floats in the rings: each one's kind and ring.</param>
/// <param name="Balls">The Poké Balls in the air, in pixels.</param>
internal sealed record RaceFrame(RacePhase Phase, int Clock, IReadOnlyList<RacerNow> Racers, IReadOnlyList<(PickupKind Kind, int Ring)> Pickups,
    IReadOnlyList<(float X, float Y)> Balls)
{
    // A ball's place is sent in sixteenths of a pixel
    private const float BallParts = 16;

    /// <summary>Packs what every racer's PC is told alike. <see cref="Pack(RacerOwn)"/> goes after it.</summary>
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
        foreach (var (kind, ring) in Pickups)
        {
            writer.Write((byte)kind);
            writer.Write((byte)ring);
        }

        writer.Write((byte)Balls.Count);
        foreach (var (x, y) in Balls)
        {
            writer.Write((ushort)Math.Clamp(x * BallParts, 0, ushort.MaxValue));
            writer.Write((ushort)Math.Clamp(y * BallParts, 0, ushort.MaxValue));
        }

        return packed.ToArray();
    }

    public static byte[] Pack(RacerOwn own)
    {
        using var packed = new MemoryStream();
        using var writer = new BinaryWriter(packed);
        writer.Write(own.ControlsNumber);
        writer.Write((byte)own.Leaving);
        writer.Write((byte)own.Balls);
        writer.Write((byte)own.Dives);
        writer.Write((byte)own.DivingFrames);
        foreach (int value in own.Boat)
        {
            writer.Write7BitEncodedInt(value << 1 ^ value >> 31);
        }

        return packed.ToArray();
    }

    /// <summary>Reads a frame and the racer's own part after it.</summary>
    public static (RaceFrame Frame, RacerOwn Own) Unpack(ReadOnlySpan<byte> packed)
    {
        using var reader = new BinaryReader(new MemoryStream(packed.ToArray()), Encoding.UTF8);
        var phase = (RacePhase)reader.ReadByte();
        int clock = reader.ReadUInt16();
        var racers = new RacerNow[reader.ReadByte()];
        for (int i = 0; i < racers.Length; i++)
        {
            racers[i] = new RacerNow(reader.ReadInt32(), reader.ReadInt32(), reader.ReadUInt16(), reader.ReadSByte(), (RacerDoing)reader.ReadByte(),
                reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadUInt16());
        }

        var pickups = new (PickupKind, int)[reader.ReadByte()];
        for (int i = 0; i < pickups.Length; i++)
        {
            pickups[i] = ((PickupKind)reader.ReadByte(), reader.ReadByte());
        }

        var balls = new (float, float)[reader.ReadByte()];
        for (int i = 0; i < balls.Length; i++)
        {
            balls[i] = (reader.ReadUInt16() / BallParts, reader.ReadUInt16() / BallParts);
        }

        uint number = reader.ReadUInt32();
        var leaving = (LeaveQuestion)reader.ReadByte();
        int held = reader.ReadByte(), dives = reader.ReadByte(), diving = reader.ReadByte();
        var boat = new int[BoatRace.SavedSize];
        for (int i = 0; i < boat.Length; i++)
        {
            int value = reader.Read7BitEncodedInt();
            boat[i] = (int)((uint)value >> 1) ^ -(value & 1);
        }

        return (new RaceFrame(phase, clock, racers, pickups, balls), new RacerOwn(number, leaving, held, dives, diving, boat));
    }
}
