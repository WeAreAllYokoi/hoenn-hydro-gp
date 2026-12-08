// The battle royale test's 3D pieces: Electrode's picture, foam rings, the pickups, Electrode floating as a trap, a ram's
// spray and the circle's edge. The riders are drawn as the race draws its racers (Riders.cs).
using Godot;

internal static class RoyaleModels
{
    // A picture stood upright on the water and turned to face the camera, at the racers' scale (RiderLook.Scale)
    internal static Sprite3D Picture(Image image)
    {
        image.Convert(Image.Format.Rgba8);
        return new Sprite3D
        {
            Texture = ImageTexture.CreateFromImage(image), PixelSize = RiderLook.Scale, Offset = new Vector2(0, image.GetHeight() / 2f - 2),
            Billboard = BaseMaterial3D.BillboardModeEnum.FixedY, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            AlphaCut = SpriteBase3D.AlphaCutMode.Discard, Shaded = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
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
        var e = Picture((Image)electrode.Duplicate());
        e.Position = Vector3.Up * 0.5f;
        root.AddChild(e);
        root.AddChild(Foam(Vector3.Zero, 14));
        return root;
    }

    // Electrode to pick up: inside a see-through bubble, as the dives are, so it isn't taken for a trap
    internal static Node3D ElectrodeInBubble(Image electrode)
    {
        var root = ElectrodePickup(electrode);
        var mat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0.85f, 0.9f, 1f, 0.35f),
            Roughness = 0.1f, Metallic = 0.2f, RimEnabled = true, Rim = 0.8f,
        };
        root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 14, Height = 28, Material = mat }, Position = Vector3.Up * 11 });
        return root;
    }

    // A thrown Electrode: a red ring of foam (child 1) and yellow sparks (child 2), both hidden while it flies
    internal static Node3D ElectrodeTrap(Image electrode)
    {
        var root = new Node3D();
        var e = Picture((Image)electrode.Duplicate());
        e.Position = Vector3.Up * 0.5f;
        root.AddChild(e);
        var ring = Foam(Vector3.Zero, 15);
        var mat = (StandardMaterial3D)((TorusMesh)ring.Mesh).Material;
        mat.AlbedoColor = new Color(0.95f, 0.2f, 0.15f, 0.95f);
        ring.Mesh = new TorusMesh { InnerRadius = 12.2f, OuterRadius = 15, Rings = 32, RingSegments = 4, Material = mat };
        root.AddChild(ring);
        var spark = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.95f, 0.3f) };
        root.AddChild(new CpuParticles3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.6f, 1.6f, 1.6f), Material = spark }, Amount = 24, Lifetime = 0.25,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = 13, Gravity = Vector3.Zero,
            InitialVelocityMin = 10, InitialVelocityMax = 25, Direction = Vector3.Up, Spread = 180, Position = Vector3.Up * 11,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return root;
    }

    // A ram's spray: white spray thrown up and out round the rider for as long as the ram lasts, left behind in the water
    internal static CpuParticles3D RamSpray()
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
        };
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0.9f));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        return new CpuParticles3D
        {
            Mesh = new QuadMesh { Size = new Vector2(4, 4), Material = mat }, Amount = 220, Lifetime = 0.55, Emitting = false,
            LocalCoords = false, EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = 9,
            Direction = Vector3.Up, Spread = 70, Gravity = new Vector3(0, -90, 0), InitialVelocityMin = 25, InitialVelocityMax = 50,
            ColorRamp = fade, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    // A boost to pick up: the race HUD's boost arrow, lit, with its dark outline, upright on the water and turned to face
    // the camera, with a ring of foam
    internal static Node3D BoostPickup()
    {
        var rows = HudParts.Arrow;
        var image = Image.CreateEmpty(rows[0].Length + 2, rows.Length + 2, false, Image.Format.Rgba8);
        var ink = Color.Color8(56, 56, 56);
        var dots = HudParts.Dots(rows).ToList();
        foreach (var (c, r) in dots)
            image.FillRect(new Rect2I(c, r, 3, 3), ink);
        foreach (var (c, r) in dots)
            image.SetPixel(c + 1, r + 1, HudParts.Lit);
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
