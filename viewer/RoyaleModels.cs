// The battle royale test's 3D pieces: riders' and Electrode's pictures, the wake, foam rings, the pickups and the circle's
// edge.
using Godot;

internal static class RoyaleModels
{
    // Pictures stand at 70% of Emerald's scale, as the race's racer does (viewer/Race.cs)
    internal const float RacerScale = 0.7f;

    // A picture stood upright on the water and turned to face the camera, at 70% of Emerald's scale (units are the GBA's
    // pixels), as viewer/Race.cs draws the racer; `trim` takes off the ride's flat surf splash as Race.cs does
    internal static Sprite3D Picture(Image image, bool trim)
    {
        image.Convert(Image.Format.Rgba8);
        int w = image.GetWidth(), h = image.GetHeight();
        for (int pass = 0; trim && pass < 3; pass++)
        {
            var clear = new List<(int, int)>();
            for (int y = Math.Max(0, h - 12); y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var c = image.GetPixel(x, y);
                    if (c.A > 0 && c.R > 0.78f && c.G > 0.78f && c.B > 0.78f
                        && (Clear(image, x - 1, y) || Clear(image, x + 1, y) || Clear(image, x, y - 1) || Clear(image, x, y + 1)))
                        clear.Add((x, y));
                }
            }
            foreach (var (x, y) in clear) image.SetPixel(x, y, new Color(0, 0, 0, 0));
        }
        return new Sprite3D
        {
            Texture = ImageTexture.CreateFromImage(image), PixelSize = RacerScale, Offset = new Vector2(0, h / 2f - 2),
            Billboard = BaseMaterial3D.BillboardModeEnum.FixedY, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            AlphaCut = SpriteBase3D.AlphaCutMode.Discard, Shaded = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private static bool Clear(Image image, int x, int y) =>
        x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight() || image.GetPixel(x, y).A == 0;

    // Emerald's surf bobbing, as Race.cs: a pixel every 4 frames, up to 4 and back
    internal static int Bob(int frame)
    {
        int phase = frame % 32;
        return phase <= 16 ? phase / 4 : 4 - (phase - 16) / 4;
    }

    // The wake, as Race.cs draws it
    internal static CpuParticles3D Wake()
    {
        var foam = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
        };
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0.9f));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        var grow = new Curve();
        grow.AddPoint(new Vector2(0, 0.6f));
        grow.AddPoint(new Vector2(1, 1.8f));
        return new CpuParticles3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(3, 3), Material = foam }, Amount = 90, Lifetime = 0.9, LocalCoords = false,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(8, 0, 2),
            Direction = new Vector3(0, 0, -1), Spread = 35, Flatness = 1, Gravity = Vector3.Zero, InitialVelocityMin = 6, InitialVelocityMax = 14,
            ColorRamp = fade, ScaleAmountCurve = grow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    // A ring of foam on the water round something floating
    internal static MeshInstance3D Foam(Vector3 at, float radius)
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1, 1, 1, 0.85f), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        return new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = radius - 1.2f, OuterRadius = radius, Rings = 32, RingSegments = 4, Material = mat },
            Position = at + Vector3.Up * 0.6f, Scale = new Vector3(1, 0.15f, 1), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    // A dive to pick up: a big see-through bubble bobbing on the water, with a ring of foam
    internal static Node3D DiveBubble()
    {
        var root = new Node3D();
        var mat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0.47f, 0.72f, 0.97f, 0.7f),
            Roughness = 0.1f, Metallic = 0.2f, RimEnabled = true, Rim = 0.6f,
        };
        root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 7, Height = 14, Material = mat }, Position = Vector3.Up * 8 });
        root.AddChild(Foam(Vector3.Zero, 10));
        return root;
    }

    // A Poké Ball to pick up: the thrown ball's picture, upright on the water, with a ring of foam
    internal static Node3D BallPickup(Texture2D ball)
    {
        var root = new Node3D();
        root.AddChild(new Sprite3D
        {
            Texture = ball, Vframes = 3, PixelSize = 1f, Offset = new Vector2(0, 7), TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Billboard = BaseMaterial3D.BillboardModeEnum.FixedY, Shaded = false, AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
        });
        root.AddChild(Foam(Vector3.Zero, 9));
        return root;
    }

    // Electrode: Expansion's follower picture upright on the water, with a ring of foam (child 1, hidden in flight)
    internal static Node3D ElectrodePickup(Image electrode)
    {
        var root = new Node3D();
        var e = Picture((Image)electrode.Duplicate(), false);
        e.Position = Vector3.Up * 0.5f;
        root.AddChild(e);
        root.AddChild(Foam(Vector3.Zero, 14));
        return root;
    }

    // A boost to pick up: the race HUD's boost arrow, lit, with its dark outline, upright on the water and turned to face
    // the camera, with a ring of foam
    internal static Node3D BoostPickup()
    {
        var rows = RoyaleHud.Arrow;
        var image = Image.CreateEmpty(rows[0].Length + 2, rows.Length + 2, false, Image.Format.Rgba8);
        var ink = Color.Color8(56, 56, 56);
        var dots = RoyaleHud.Dots(rows).ToList();
        foreach (var (c, r) in dots)
            image.FillRect(new Rect2I(c, r, 3, 3), ink);
        foreach (var (c, r) in dots)
            image.SetPixel(c + 1, r + 1, RoyaleHud.Lit);
        var root = new Node3D();
        root.AddChild(new Sprite3D
        {
            Texture = ImageTexture.CreateFromImage(image), PixelSize = 2f, Offset = new Vector2(0, 7),
            Billboard = BaseMaterial3D.BillboardModeEnum.FixedY, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Shaded = false, AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
        });
        root.AddChild(Foam(Vector3.Zero, 8));
        return root;
    }

    // The circle's edge: a see-through pink curtain standing on the water, an open cylinder scaled to the circle each frame
    internal static MeshInstance3D Edge()
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1f, 0.47f, 0.78f, 0.28f), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        return new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 1, RadialSegments = 128, Rings = 1, CapTop = false, CapBottom = false, Material = mat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}
