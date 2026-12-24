// What a Poké Ball and a dive look like, in the air and on the water. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>Thrown Poké Balls: the game's own ball, closed, trailing white sparks.</summary>
internal sealed class ThrownBallLooks(Node3D parent, Texture2D ball)
{
    private readonly List<(Sprite3D Sprite, CpuParticles3D Trail)> _looks = [];

    // How far a ball turns each frame: once round in a third of a second
    private const float Spin = Mathf.Tau / 20;

    /// <summary>Shows a ball at each of <paramref name="balls"/>, in the race's frame <paramref name="frame"/>.</summary>
    public void Place(IEnumerable<Vector3> balls, float frame)
    {
        int n = 0;
        foreach (var at in balls)
        {
            if (n == _looks.Count)
            {
                var s = new Sprite3D
                {
                    Texture = ball, Vframes = 3, PixelSize = 1f, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                    Shaded = false, AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
                };
                var trail = new CpuParticles3D
                {
                    Mesh = new SphereMesh { Radius = 0.9f, Height = 1.8f, RadialSegments = 6, Rings = 3, Material = WhiteFade() },
                    // Short, or a racer drives through the trail of their own throw
                    Amount = 10, Lifetime = 0.1, LocalCoords = false, Gravity = Vector3.Zero, Spread = 180, InitialVelocityMin = 0,
                    InitialVelocityMax = 3, ColorRamp = Fade(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                s.Visible = false;
                parent.AddChild(s);
                parent.AddChild(trail);
                _looks.Add((s, trail));
            }
            var (sprite, sparks) = _looks[n++];
            (sprite.Position, sparks.Position) = (at, at);
            if (!sprite.Visible)
            {
                // Another throw: nothing of the last one's is left behind
                sprite.ResetPhysicsInterpolation();
                sparks.ResetPhysicsInterpolation();
                sparks.Restart();
                sprite.Visible = true;
            }

            // Turned to the camera, and spinning
            if (sprite.GetViewport()?.GetCamera3D() is { } camera)
            {
                sprite.Basis = camera.GlobalBasis * new Basis(Vector3.Back, -frame * Spin);
            }

            sparks.Emitting = true;
        }
        for (int i = n; i < _looks.Count; i++)
        {
            _looks[i].Sprite.Visible = false;
            _looks[i].Trail.Emitting = false;
        }
    }

    private static StandardMaterial3D WhiteFade() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        VertexColorUseAsAlbedo = true,
    };

    private static Gradient Fade()
    {
        var g = new Gradient();
        g.SetColor(0, new Color(1, 1, 1, 0.9f));
        g.SetColor(1, new Color(1, 1, 1, 0));
        return g;
    }
}

/// <summary>What floats on the water to pick up.</summary>
internal static class PickupModels
{
    // Foam just over the water, round something floating at a place
    internal static MeshInstance3D Foam(Vector3 at, float radius)
    {
        var ring = RiderLook.Ring(radius);
        ring.Position = at + Vector3.Up * 0.6f;
        return ring;
    }

    // A dive to pick up: a big see-through bubble bobbing on the water, with a ring of foam
    public static Node3D DiveBubble()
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
    public static Node3D BallPickup(Texture2D ball)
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

    /// <summary>A Poké Ball to pick up, with a glow that makes it stand out.</summary>
    public static Node3D ShiningBall(Texture2D ball)
    {
        var root = BallPickup(ball);
        root.AddChild(Glow());
        return root;
    }

    // A soft white glow behind a ball on the water, so it stands out
    private static MeshInstance3D Glow()
    {
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0.3f));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        var texture = new GradientTexture2D
        {
            Gradient = fade, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f),
            Width = 64, Height = 64,
        };
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            AlbedoTexture = texture, NoDepthTest = false,
        };
        return new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(18, 18), Material = mat }, Position = Vector3.Up * 7,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}
