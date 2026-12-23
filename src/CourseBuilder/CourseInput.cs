using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace HoennHydroGp.CourseBuilder;

/// <summary>
/// Writes what the LÖVE builder (love/main.lua) reads: placed.lua (map id -> world x, y in blocks), maps/&lt;id&gt;.lua
/// (layout) and atlas/&lt;pair&gt;.lua with &lt;pair&gt;-under.png and &lt;pair&gt;-over.png (tileset pictures), and
/// &lt;pair&gt;-under-1.png to -7.png with the water's later pictures. All of it
/// comes from the player's game (<see cref="GameData"/>), so the folder is never shared.
/// </summary>
internal static class CourseInput
{
    /// <param name="moves">Whether to make the water's later pictures too. The view shows them on the course, not on the sea floor.</param>
    public static void Write(GameData data, IReadOnlyDictionary<string, int[]> placed, string folder, bool moves)
    {
        Directory.CreateDirectory(Path.Combine(folder, "maps"));
        Directory.CreateDirectory(Path.Combine(folder, "atlas"));
        var placedLua = new StringBuilder("return {\n");
        var pairs = new Dictionary<string, (Tileset Primary, Tileset Secondary)>();
        var water = data.MovingWater();
        foreach (var (id, at) in placed)
        {
            placedLua.Append(CultureInfo.InvariantCulture, $"  {id} = {{x = {at[0]}, y = {at[1]}}},\n");
            var m = data.Map(id);
            pairs[m.Pair] = (m.Primary, m.Secondary);
            var lua = new StringBuilder();
            lua.Append(CultureInfo.InvariantCulture,
                $"return {{width = {m.Width}, height = {m.Height}, pair = '{m.Pair}', mapType = '{m.MapType}', blocks = {{");
            lua.AppendJoin(',', m.Blocks);
            lua.Append("}}\n");
            File.WriteAllText(Path.Combine(folder, "maps", id + ".lua"), lua.ToString());
        }
        File.WriteAllText(Path.Combine(folder, "placed.lua"), placedLua.Append("}\n").ToString());
        foreach (var (pair, (primary, secondary)) in pairs)
        {
            var a = new TilesetAtlas(primary, secondary);
            // The same pictures with the water a step further on, and which metatiles differ in any of them
            var later = Enumerable.Range(1, moves ? GameData.WaterFrames - 1 : 0).Select(frame => new TilesetAtlas(primary.Name == "general" ? Moved(primary, water, frame) : primary, secondary)).ToList();
            var moving = a.Mids.Where(mid => later.Exists(next => TilesetAtlas.Differs(a.Image, next.Image, mid))).ToList();
            var lua = new StringBuilder();
            lua.Append(CultureInfo.InvariantCulture, $"return {{cols = {TilesetAtlas.Columns}, rows = {TilesetAtlas.Rows}, mids = {{");
            lua.AppendJoin(',', a.Mids);
            lua.Append("}, behaviors = {");
            lua.AppendJoin(',', a.Mids.Select(mid => $"[{mid}]={a.Behaviors[mid]}"));
            lua.Append("}, moving = {");
            lua.AppendJoin(',', moving);
            lua.Append("}}\n");
            File.WriteAllText(Path.Combine(folder, "atlas", pair + ".lua"), lua.ToString());
            Png.Write(Path.Combine(folder, "atlas", pair + "-under.png"), a.Image);
            Png.Write(Path.Combine(folder, "atlas", pair + "-over.png"), a.Over);
            foreach (var (frame, next) in later.Index().Where(_ => moving.Count > 0))
            {
                Png.Write(Path.Combine(folder, "atlas", $"{pair}-under-{frame + 1}.png"), next.Image);
            }
        }
    }

    // The tileset with its water as the game shows it this many steps later
    private static Tileset Moved(Tileset tileset, IReadOnlyList<MovingTiles> water, int frame)
    {
        var tiles = (byte[][])tileset.Tiles.Clone();
        foreach (var (first, frames) in water)
        {
            frames[frame].CopyTo(tiles, first);
        }

        return tileset with { Tiles = tiles };
    }
}

/// <summary>Writes an <see cref="ImageData"/> to a file as an 8-bit RGBA PNG, for LÖVE to load.</summary>
internal static class Png
{
    public static void Write(string path, ImageData img)
    {
        using var f = File.Create(path);
        f.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BigEndian(ihdr, 0, (uint)img.Width); BigEndian(ihdr, 4, (uint)img.Height);
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk(f, "IHDR", ihdr);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < img.Height; y++)
            {
                z.WriteByte(0);
                z.Write(img.Rgba, y * img.Width * 4, img.Width * 4);
            }
        Chunk(f, "IDAT", raw.ToArray());
        Chunk(f, "IEND", []);
    }

    private static void BigEndian(byte[] b, int at, uint v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var head = new byte[8];
        BigEndian(head, 0, (uint)data.Length);
        for (int k = 0; k < 4; k++) head[4 + k] = (byte)type[k];
        s.Write(head);
        s.Write(data);
        uint crc = Crc(head.AsSpan(4), data);
        var c = new byte[4]; BigEndian(c, 0, crc); s.Write(c);
    }

    private static uint Crc(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte x in a) c = Step(c, x);
        foreach (byte x in b) c = Step(c, x);
        return c ^ 0xFFFFFFFF;
        static uint Step(uint c, byte x)
        {
            c ^= x;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            return c;
        }
    }
}
