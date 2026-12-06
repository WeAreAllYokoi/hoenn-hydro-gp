namespace HoennHydroGp.CourseBuilder;

/// <summary>An RGBA picture, 8 bits a channel, rows top to bottom.</summary>
public sealed class ImageData(int width, int height)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Rgba { get; } = new byte[width * height * 4];
}

/// <summary>
/// One tileset pair drawn into metatile pictures the way the engine gives them to the voxel mod: every metatile in a
/// 16x16 slot, what Emerald draws under the sprites in <see cref="Image"/> and what it draws over them (transparent where
/// the tile is) in <see cref="Over"/>. A covered metatile (layer type 1) draws both its layers under the sprites, so both go
/// in <see cref="Image"/>: the grey boulders in the sea and other pieces drawn on a covered tile's second layer.
/// The slot of metatile id <c>mid</c> is <c>mid</c> itself.
/// </summary>
public sealed class TilesetAtlas
{
    public const int Columns = 32, Rows = 32;
    public string Pair { get; }
    public ImageData Image { get; } = new(Columns * 16, Rows * 16);
    public ImageData Over { get; } = new(Columns * 16, Rows * 16);
    /// <summary>Metatile ids that exist in this pair.</summary>
    public List<int> Mids { get; } = [];
    public Dictionary<int, int> Behaviors { get; } = [];
    public Dictionary<int, int> LayerTypes { get; } = [];

    /// <summary>
    /// Emerald draws shallow water (behaviour 23) in a pale grey that the voxel mod's own water shader turns blue; the course's
    /// plain textures can't, so the grey of those metatiles becomes this light sea blue. The dots and waves keep their colours.
    /// </summary>
    public static readonly (byte R, byte G, byte B) ShallowWater = (120, 170, 235);

    public TilesetAtlas(IGameData data, string primary, string secondary)
    {
        Pair = primary + "__" + secondary;
        var p = data.Tileset("primary", primary);
        var s = data.Tileset("secondary", secondary);
        // The GBA's palettes for a pair: 0-5 from the primary tileset, 6-12 from the secondary.
        var pals = new (byte R, byte G, byte B)[16][];
        for (int i = 0; i < 16; i++) pals[i] = i < 6 ? p.Palettes[i] : s.Palettes[i];
        var backdrop = pals[0][0];
        for (int mid = 0; mid < 1024; mid++)
        {
            var ts = mid < 512 ? p : s;
            int m = mid % 512;
            if (m >= ts.MetatileCount) continue;
            Mids.Add(mid);
            Behaviors[mid] = m < ts.Attributes.Length ? ts.Attributes[m] & 0xFF : 0;
            LayerTypes[mid] = m < ts.Attributes.Length ? ts.Attributes[m] >> 12 : 0;
            int sx = mid % Columns * 16, sy = mid / Columns * 16;
            for (int layer = 0; layer < 2; layer++)
            {
                // include/global.fieldmap.h: METATILE_LAYER_TYPE_COVERED uses the bottom and middle backgrounds, both under the sprites
                var into = layer == 0 || LayerTypes[mid] == 1 ? Image : Over;
                for (int q = 0; q < 4; q++)
                {
                    ushort e = ts.Metatiles[m * 8 + layer * 4 + q];
                    int t = e & 0x3FF, hf = e >> 10 & 1, vf = e >> 11 & 1, pal = e >> 12;
                    var tiles = t < 512 ? p.Tiles : s.Tiles;
                    int ti = t % 512;
                    for (int y = 0; y < 8; y++)
                        for (int x = 0; x < 8; x++)
                        {
                            int v = ti < tiles.Length ? tiles[ti][(vf == 1 ? 7 - y : y) * 8 + (hf == 1 ? 7 - x : x)] : 0;
                            int i = ((sy + q / 2 * 8 + y) * into.Width + sx + q % 2 * 8 + x) * 4;
                            if (v == 0)
                            {
                                // Colour 0 is transparent: the top layer shows what is under it, the bottom the backdrop.
                                if (layer == 0) { into.Rgba[i] = backdrop.R; into.Rgba[i + 1] = backdrop.G; into.Rgba[i + 2] = backdrop.B; into.Rgba[i + 3] = 255; }
                                continue;
                            }
                            var c = pals[pal][v];
                            if (Behaviors[mid] == 23 && Grey(c)) c = ShallowWater;
                            into.Rgba[i] = c.R; into.Rgba[i + 1] = c.G; into.Rgba[i + 2] = c.B; into.Rgba[i + 3] = 255;
                        }
                }
            }
        }
    }

    // Little colour: the largest channel at most a quarter above the smallest
    private static bool Grey((byte R, byte G, byte B) c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
        return max > 0 && (max - min) * 4 <= max;
    }
}
