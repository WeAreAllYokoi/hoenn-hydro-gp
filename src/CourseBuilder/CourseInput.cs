using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace HoennHydroGp.CourseBuilder;

/// <summary>
/// Writes what the LÖVE builder (love/main.lua) reads: placed.lua (map id -> world x, y in blocks), maps/&lt;id&gt;.lua
/// (layout), atlas/&lt;pair&gt;.lua with &lt;pair&gt;-under.png and &lt;pair&gt;-over.png (tileset pictures), and
/// hud-font.png with hud-font.lua (the HUD's font: character -> glyph number, width). All of it
/// comes from the game's data (<see cref="IGameData"/>), so the folder is never shared.
/// </summary>
public static class CourseInput
{
    public static void Write(IGameData data, IReadOnlyDictionary<string, int[]> placed, string folder)
    {
        Directory.CreateDirectory(Path.Combine(folder, "maps"));
        Directory.CreateDirectory(Path.Combine(folder, "atlas"));
        var placedLua = new StringBuilder("return {\n");
        var pairs = new Dictionary<string, (string Primary, string Secondary)>();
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
            var a = new TilesetAtlas(data, primary, secondary);
            var lua = new StringBuilder();
            lua.Append(CultureInfo.InvariantCulture, $"return {{cols = {TilesetAtlas.Columns}, rows = {TilesetAtlas.Rows}, mids = {{");
            lua.AppendJoin(',', a.Mids);
            lua.Append("}, behaviors = {");
            lua.AppendJoin(',', a.Mids.Select(mid => $"[{mid}]={a.Behaviors[mid]}"));
            lua.Append("}}\n");
            File.WriteAllText(Path.Combine(folder, "atlas", pair + ".lua"), lua.ToString());
            Png.Write(Path.Combine(folder, "atlas", pair + "-under.png"), a.Image);
            Png.Write(Path.Combine(folder, "atlas", pair + "-over.png"), a.Over);
        }
        // The HUD's font: the race's clock and place ("0:12.34", "1st/4")
        var (font, glyphs) = data.Font("0123456789:./stndrh");
        File.WriteAllBytes(Path.Combine(folder, "hud-font.png"), font);
        var fontLua = new StringBuilder("return {\n");
        foreach (var (c, (glyph, width)) in glyphs)
            fontLua.Append(CultureInfo.InvariantCulture, $"  ['{c}'] = {{{glyph}, {width}}},\n");
        File.WriteAllText(Path.Combine(folder, "hud-font.lua"), fontLua.Append("}\n").ToString());
    }
}

/// <summary>Writes an <see cref="ImageData"/> to a file as an 8-bit RGBA PNG, for LÖVE to load.</summary>
public static class Png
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
