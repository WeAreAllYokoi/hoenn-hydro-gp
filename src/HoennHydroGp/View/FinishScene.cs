// What follows the finish gate: the waterfall's foam, the dive, and the sea floor under it, where the racers wait for the results.
// Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>The waterfall's foam, and underwater Route 128 with the racers who have finished.</summary>
internal sealed class FinishScene
{
    /// <summary>Where the falling water meets the sea, in the course's units.</summary>
    public static readonly Vector3 WaterfallFoot = new(12480, 0, 3998);

    // The foam's line along the foot, and half its length
    private static readonly Vector3 Foam = new(12505, 0, 3978);
    private const float FoamReach = 125;
    private const int FoamPuffs = 420;

    // Where the player floats under the sea
    private static readonly Vector3 Spot = new(11150, 40, 3860);

    private readonly Node3D _underwater;
    private readonly Node3D _racers = new();

    /// <summary>The scene over <paramref name="floor"/>, the course builder's underwater map.</summary>
    public FinishScene(Node3D floor)
    {
        _underwater = floor;
        _underwater.Visible = false;
        _underwater.AddChild(_racers);
        _underwater.AddChild(new MeshInstance3D
        {
            // The surface, seen from below
            Mesh = new PlaneMesh { Size = new Vector2(6000, 6000), FlipFaces = true }, Position = new Vector3(11200, 260, 3840),
            MaterialOverride = See(new Color(0.45f, 0.75f, 1, 0.55f)),
        });
        for (int i = 0; i < 7; i++)
        {
            // Light falling through it
            var shaft = See(new Color(0.7f, 0.9f, 1, 0.045f));
            (shaft.CullMode, shaft.BlendMode) = (BaseMaterial3D.CullModeEnum.Disabled, BaseMaterial3D.BlendModeEnum.Add);
            _underwater.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(14 + i % 4 * 8, 320, 4) }, MaterialOverride = shaft,
                Position = Spot + new Vector3(-200 + i * 67 % 400, 110, -260 + i * 53 % 200), RotationDegrees = new Vector3(12, i * 29 % 180, 8),
            });
        }

        _underwater.AddChild(Bubbles());
    }

    /// <summary>The camera's place and what it looks at under the sea.</summary>
    public static (Vector3 From, Vector3 At) Camera => (Spot + new Vector3(20, 70, 180), Spot + new Vector3(0, 0, -60));

    /// <summary>The scene's own weather.</summary>
    public static Godot.Environment Weather() => new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Color.Color8(20, 56, 120),
        AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Color.Color8(120, 170, 255), AmbientLightEnergy = 0.8f,
        FogEnabled = true, FogLightColor = Color.Color8(30, 80, 160), FogDensity = 0.0016f, FogSkyAffect = 1,
    };

    public bool Visible
    {
        get => _underwater.Visible;
        set => _underwater.Visible = value;
    }

    /// <summary>Shows the divers: the player in front, and the others who have finished behind them, in the order they came in.</summary>
    public void Show(Texture2D me, IReadOnlyList<Texture2D> others, int frame)
    {
        while (_racers.GetChildCount() <= others.Count)
        {
            _racers.AddChild(new Sprite3D
            {
                PixelSize = RiderLook.Scale, Billboard = BaseMaterial3D.BillboardModeEnum.FixedY, Shaded = false,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
            });
        }

        for (int i = 0; i < _racers.GetChildCount(); i++)
        {
            var diver = (Sprite3D)_racers.GetChild(i);
            diver.Visible = i <= others.Count;
            if (diver.Visible)
            {
                int behind = i - 1;
                diver.Texture = i == 0 ? me : others[behind];
                var at = i == 0 ? Vector3.Zero : new Vector3(-90 + behind % 5 * 45, 10 + behind % 2 * 14, -60 - behind % 3 * 30 - behind / 5 * 45);
                diver.Position = Spot + at + Vector3.Up * RiderLook.Bob(frame + i * 9);
            }
        }
    }

    /// <summary>Foam where the falling water hits the sea: soft white puffs along its line, thinning with height into mist.</summary>
    public static MultiMeshInstance3D WaterfallFoam()
    {
        using var puff = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        for (int i = 0; i < 32 * 32; i++)
        {
            float middle = new Vector2(i % 32 - 15.5f, i / 32 - 15.5f).Length() / 16;
            puff.SetPixel(i % 32, i / 32, new Color(1, 1, 1, MathF.Pow(Mathf.Clamp(1 - middle, 0, 1), 1.5f)));
        }

        var material = See(new Color(1, 1, 1, 0.8f));
        (material.AlbedoTexture, material.BillboardMode, material.BillboardKeepScale) = (ImageTexture.CreateFromImage(puff), BaseMaterial3D.BillboardModeEnum.Enabled, true);
        // The same foam for everyone
        var random = new Random(7);
        float Between(float low, float high) => low + random.NextSingle() * (high - low);
        var puffs = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = FoamPuffs };
        for (int i = 0; i < FoamPuffs; i++)
        {
            float height = MathF.Pow(random.NextSingle(), 2.5f) * 70, size = Between(10, 26) * (1 + height / 40);
            puffs.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * size), Foam + new Vector3(Between(-FoamReach, FoamReach), height, Between(-4, 14))));
        }

        return new MultiMeshInstance3D { Multimesh = puffs, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private static CpuParticles3D Bubbles() => new()
    {
        Mesh = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 8, Rings = 4, Material = See(new Color(0.85f, 0.95f, 1, 0.8f)) },
        Amount = 160, Lifetime = 12, Preprocess = 12, Position = Spot, EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
        EmissionBoxExtents = new Vector3(300, 60, 200), Direction = Vector3.Up, Spread = 6, Gravity = Vector3.Zero, InitialVelocityMin = 8, InitialVelocityMax = 16,
        ScaleAmountMin = 0.5f, ScaleAmountMax = 1.6f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private static StandardMaterial3D See(Color color) => new()
    {
        AlbedoColor = color, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
    };
}
