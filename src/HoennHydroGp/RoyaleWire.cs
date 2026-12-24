// What a game server tells a player's PC about every frame of the battle royale. Fifty riders have to fit in one frame of a view
// (IGameViews.MaxState, 2,048 bytes) whatever they all do and however the server is set, so a rider costs 8 bytes, and more only
// while something happens to them.
// Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>What a rider is doing in one frame.</summary>
[Flags]
internal enum RiderDoing : ushort
{
    None = 0,
    Diving = 1,
    Turbo = 2,

    /// <summary>Set for one frame only, as a boost or the turbo goes off.</summary>
    Fired = 4,

    /// <summary>Slowed by Electrode.</summary>
    Slowed = 8,

    Ramming = 16,

    // These say that a number follows
    Boosting = 32,
    Flying = 64,

    Drifting = 128,

    /// <summary>They threw a Poké Ball or Electrode in this very frame.</summary>
    ThrewNow = 256,

    /// <summary>They hit a shore in this very frame, fast enough to splash.</summary>
    BumpedNow = 512,
}

/// <summary>One rider in one frame. A rider who is out has only <paramref name="Place"/>, 0 for one who left while still in.</summary>
/// <param name="X">Where they are, in pixels, to a sixteenth of one.</param>
/// <param name="Y">As <paramref name="X"/>.</param>
/// <param name="Degrees">Their heading, 0 up the map.</param>
/// <param name="Tilt">How far the boat leans in a turn, in degrees.</param>
/// <param name="HitFrames">Frames since they were hit, up to <see cref="RoyaleFrame.HitShows"/>.</param>
/// <param name="Height">How high over the water they are, in pixels.</param>
internal readonly record struct RiderNow(bool IsOut, int Place, float X = 0, float Y = 0, int Degrees = 0, RiderDoing Doing = 0, int Tilt = 0,
    int HitFrames = RoyaleFrame.HitShows, int BoostFrames = 0, float Height = 0);

/// <summary>What floats or flies on the sea, in pixels.</summary>
internal readonly record struct Thing(ThingKind Kind, float X, float Y);

/// <summary>What a <see cref="Thing"/> is.</summary>
internal enum ThingKind : byte
{
    Dive,
    Ball,
    Boost,
    Electrode,

    /// <summary>A Poké Ball someone threw.</summary>
    ThrownBall,

    /// <summary>An Electrode someone threw, on its way or floating.</summary>
    ThrownElectrode,
}

/// <summary>What only a rider's own PC is told: their boat whole, and what they have. The boat is enough to drive it ahead of the server's
/// answers except in a ram, a jump or an Electrode's slowing, which <see cref="Royale"/> moves it by and which aren't sent.</summary>
/// <param name="ControlsNumber">The number of the controls this frame was run with.</param>
/// <param name="Boat">The boat (<see cref="BoatRace.Save"/>).</param>
internal sealed record RiderOwn(uint ControlsNumber, float Health, int Dives, int Balls, int Electrodes, int DivingFrames, int[] Boat);

/// <summary>What every rider's PC is told alike: the circle, the riders, and what is on the water.</summary>
/// <param name="Countdown">Frames until GO, or 0 once it has gone.</param>
/// <param name="FramesToTurn">Frames until the circle turns.</param>
/// <param name="Sunk">The ramps that are down, each with the frames until it is up again.</param>
internal sealed record RoyaleFrame(RacePhase Phase, int Countdown, int FramesToTurn, (float X, float Y, float Radius) Circle,
    (float X, float Y, float Radius) Next, IReadOnlyList<RiderNow> Riders, IReadOnlyList<Thing> Things, IReadOnlyList<(int Ramp, int Frames)> Sunk)
{
    /// <summary>How many frames a rider stays tinted after a hit; a longer time since isn't sent.</summary>
    public const int HitShows = 15;

    // Places are sent in sixteenths of a pixel from the open sea's corner, and heights in quarters
    private const float Parts = 16, HeightParts = 4;
    private const int Corner = OpenSea.Margin * 8;

    /// <summary>Packs what every rider's PC is told alike. <see cref="Pack(RiderOwn, LeaveQuestion)"/> goes after it.</summary>
    public byte[] Pack()
    {
        using var packed = new MemoryStream();
        using var writer = new BinaryWriter(packed);
        writer.Write((byte)Phase);
        writer.Write((ushort)Countdown);
        writer.Write((ushort)FramesToTurn);
        WriteCircle(writer, Circle);
        WriteCircle(writer, Next);
        writer.Write((byte)Riders.Count);
        // Who is out, a bit each, then everyone in turn
        foreach (var eight in Riders.Chunk(8))
        {
            writer.Write((byte)eight.Index().Sum(rider => rider.Item.IsOut ? 1 << rider.Index : 0));
        }

        foreach (var rider in Riders)
        {
            WriteRider(writer, rider);
        }

        writer.Write((byte)Sunk.Count);
        foreach (var (ramp, frames) in Sunk)
        {
            writer.Write((byte)ramp);
            writer.Write((ushort)frames);
        }

        foreach (var things in Things.GroupBy(thing => thing.Kind))
        {
            writer.Write((byte)things.Count());
            writer.Write((byte)things.Key);
            foreach (var thing in things)
            {
                WritePlace(writer, thing.X, thing.Y);
            }
        }

        writer.Write((byte)0);
        return packed.ToArray();
    }

    /// <summary>Packs a rider's own part, to go after the frame every rider is told.</summary>
    public static byte[] Pack(RiderOwn own, LeaveQuestion leaving)
    {
        using var packed = new MemoryStream();
        using var writer = new BinaryWriter(packed);
        writer.Write(own.ControlsNumber);
        writer.Write((byte)leaving);
        writer.Write(own.Health);
        writer.Write((byte)own.Dives);
        writer.Write((byte)own.Balls);
        writer.Write((byte)own.Electrodes);
        writer.Write((byte)own.DivingFrames);
        foreach (int value in own.Boat)
        {
            // The sign goes to the lowest bit, so that a small number is short whichever it has
            writer.Write7BitEncodedInt(value << 1 ^ value >> 31);
        }

        return packed.ToArray();
    }

    /// <summary>Reads a frame and the rider's own part after it.</summary>
    public static (RoyaleFrame Frame, RiderOwn Own, LeaveQuestion Leaving) Unpack(ReadOnlySpan<byte> packed)
    {
        using var reader = new BinaryReader(new MemoryStream(packed.ToArray()));
        var phase = (RacePhase)reader.ReadByte();
        int countdown = reader.ReadUInt16(), toTurn = reader.ReadUInt16();
        var (circle, next) = (ReadCircle(reader), ReadCircle(reader));
        int count = reader.ReadByte();
        byte[] outs = reader.ReadBytes((count + 7) / 8);
        RiderNow[] riders = [.. Enumerable.Range(0, count).Select(i => ReadRider(reader, (outs[i / 8] >> (i % 8) & 1) != 0))];
        var sunk = reader.ReadMany(reader.ReadByte(), from => ((int)from.ReadByte(), (int)from.ReadUInt16()));
        List<Thing> things = [];
        for (int more = reader.ReadByte(); more > 0; more = reader.ReadByte())
        {
            var kind = (ThingKind)reader.ReadByte();
            things.AddRange(reader.ReadMany(more, from => new Thing(kind, ReadPlace(from), ReadPlace(from))));
        }

        uint number = reader.ReadUInt32();
        var leaving = (LeaveQuestion)reader.ReadByte();
        var own = new RiderOwn(number, reader.ReadSingle(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte(),
            reader.ReadMany(BoatRace.SavedSize, from =>
            {
                int value = from.Read7BitEncodedInt();
                return (int)((uint)value >> 1) ^ -(value & 1);
            }));
        return (new RoyaleFrame(phase, countdown, toTurn, circle, next, riders, things, sunk), own, leaving);
    }

    private static void WriteRider(BinaryWriter writer, RiderNow rider)
    {
        if (rider.IsOut)
        {
            writer.Write((byte)rider.Place);
            return;
        }

        WritePlace(writer, rider.X, rider.Y);
        // 9 bits of heading, 4 that count up to HitShows, and what they do that has no room in the next byte
        writer.Write((ushort)(rider.Degrees | Math.Min(rider.HitFrames, HitShows) << 9 | (int)rider.Doing >> 8 << 13));
        writer.Write((byte)rider.Doing);
        writer.Write((sbyte)rider.Tilt);
        if (rider.Doing.HasFlag(RiderDoing.Boosting))
        {
            writer.Write((byte)rider.BoostFrames);
        }

        if (rider.Doing.HasFlag(RiderDoing.Flying))
        {
            writer.Write((byte)Math.Clamp(rider.Height * HeightParts, 0, byte.MaxValue));
        }
    }

    private static RiderNow ReadRider(BinaryReader reader, bool isOut)
    {
        if (isOut)
        {
            return new RiderNow(true, reader.ReadByte());
        }

        float x = ReadPlace(reader), y = ReadPlace(reader);
        int heading = reader.ReadUInt16();
        var doing = (RiderDoing)(reader.ReadByte() | heading >> 13 << 8);
        int Next(RiderDoing when) => doing.HasFlag(when) ? reader.ReadByte() : 0;
        return new RiderNow(false, 0, x, y, heading & 511, doing, reader.ReadSByte(), heading >> 9 & 15, Next(RiderDoing.Boosting),
            Next(RiderDoing.Flying) / HeightParts);
    }

    private static void WriteCircle(BinaryWriter writer, (float X, float Y, float Radius) circle)
    {
        WritePlace(writer, circle.X, circle.Y);
        writer.Write((ushort)(circle.Radius * Parts));
    }

    private static (float X, float Y, float Radius) ReadCircle(BinaryReader reader) => (ReadPlace(reader), ReadPlace(reader), reader.ReadUInt16() / Parts);

    private static void WritePlace(BinaryWriter writer, float x, float y)
    {
        writer.Write((ushort)Math.Clamp((x + Corner) * Parts, 0, ushort.MaxValue));
        writer.Write((ushort)Math.Clamp((y + Corner) * Parts, 0, ushort.MaxValue));
    }

    private static float ReadPlace(BinaryReader reader) => reader.ReadUInt16() / Parts - Corner;
}
