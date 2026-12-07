// How a racer or rider is drawn in the race's and the battle royale's tests: the picture upright on the water, Emerald's
// surf bobbing, the wake, the boost and turbo effects, a hit's flash and splash, the spin-out and the dive. Also the thrown
// Poké Balls, which both tests draw the same way.
using Godot;

/// <summary>A racer's pictures: from behind, each side, the front, and diving; each with a white flash for hits.</summary>
internal sealed class RiderPictures
{
    public required Texture2D Back, Left, Front, Right, Diver, Flash;

    /// <summary>
    /// The pictures for a racer whose picture from behind is <paramref name="back"/> (racer.png, from the player's game).
    /// The other sides and the diver come from <paramref name="pictures"/> (royale_pictures.py); without them every side
    /// is the picture from behind. <paramref name="tint"/> recolours them, for stand-in racers.
    /// </summary>
    public static RiderPictures Load(Image back, string pictures, Color? tint)
    {
        Image Side(string name) =>
            pictures != "" && Godot.FileAccess.FileExists(pictures.PathJoin(name)) ? Image.LoadFromFile(pictures.PathJoin(name)) : (Image)back.Duplicate();
        var b = Prepared((Image)back.Duplicate(), tint);
        var diver = Side("diver.png");
        diver.Convert(Image.Format.Rgba8);
        // The diver's lower rows are under the water: faded into it
        int h = diver.GetHeight();
        for (int y = h * 3 / 4; y < h; y++)
            for (int x = 0; x < diver.GetWidth(); x++)
            {
                var c = diver.GetPixel(x, y);
                diver.SetPixel(x, y, c with { A = c.A * 0.45f });
            }
        var flash = (Image)b.Duplicate();
        for (int y = 0; y < flash.GetHeight(); y++)
            for (int x = 0; x < flash.GetWidth(); x++)
            {
                var c = flash.GetPixel(x, y);
                if (c.A > 0) flash.SetPixel(x, y, c.Lerp(Colors.White, 0.75f) with { A = c.A });
            }
        return new RiderPictures
        {
            Back = ImageTexture.CreateFromImage(b), Left = Texture(Side("surf-left.png"), tint), Front = Texture(Side("surf-front.png"), tint),
            Right = Texture(Side("surf-right.png"), tint), Diver = ImageTexture.CreateFromImage(Tinted(diver, tint)),
            Flash = ImageTexture.CreateFromImage(flash),
        };
    }

    private static ImageTexture Texture(Image image, Color? tint) => ImageTexture.CreateFromImage(Prepared(image, tint));

    private static Image Prepared(Image image, Color? tint) => Tinted(RiderLook.Trimmed(image), tint);

    // A stand-in's colour: each pixel's brightness in the tint
    private static Image Tinted(Image image, Color? tint)
    {
        image.Convert(Image.Format.Rgba8);
        if (tint is not { } t) return image;
        for (int y = 0; y < image.GetHeight(); y++)
            for (int x = 0; x < image.GetWidth(); x++)
            {
                var c = image.GetPixel(x, y);
                if (c.A == 0) continue;
                float lum = (c.R + c.G + c.B) / 3 * 1.25f;
                image.SetPixel(x, y, new Color(Mathf.Min(1, t.R * lum), Mathf.Min(1, t.G * lum), Mathf.Min(1, t.B * lum), c.A));
            }
        return image;
    }
}

/// <summary>What a rider is doing this frame, as the picture shows it.</summary>
internal readonly record struct RiderState(bool Visible, bool Diving, int SpinFrames, int SafeFrames, int Hits, bool HitNow, bool Fired,
    bool Turbo, int BoostFrames, Color? Modulate = null);

/// <summary>One racer's picture and effects, added to <paramref name="parent"/>.</summary>
internal sealed class RiderLook
{
    // Pictures at 70% of Emerald's scale (units are the GBA's pixels), as the race's racer
    public const float Scale = 0.7f;

    private readonly RiderPictures _pictures;
    private readonly Sprite3D _sprite;
    private readonly CpuParticles3D _wake, _burst, _trail, _splash, _bubbles;
    private readonly MeshInstance3D _spray;
    private int _flash;

    public RiderLook(Node3D parent, RiderPictures pictures)
    {
        _pictures = pictures;
        _sprite = new Sprite3D
        {
            Texture = pictures.Back, Offset = new Vector2(0, pictures.Back.GetHeight() / 2f - 2), PixelSize = Scale,
            Billboard = BaseMaterial3D.BillboardModeEnum.FixedY,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, AlphaCut = SpriteBase3D.AlphaCutMode.Discard, Shaded = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        parent.AddChild(_sprite);
        _wake = Wake();
        _burst = Spray();
        _trail = Trail();
        _splash = Spray();
        _bubbles = Bubbles();
        _spray = Ring(14);
        foreach (var n in new Node3D[] { _wake, _burst, _trail, _splash, _bubbles, _spray }) parent.AddChild(n);
    }

    public Sprite3D Sprite => _sprite;

    /// <summary>Places the picture and effects for a frame: <paramref name="ship"/> where the boat is, heading <paramref name="forward"/>.</summary>
    public void Place(Vector3 ship, Vector3 forward, int frame, RiderState s)
    {
        // The picture: from behind, or turning round once in a spin-out (behind, a side, the front, the other side), or the
        // diver under the water. A hit flashes white; after a spin-out it flickers while it can't be hit.
        var texture = _pictures.Back;
        if (s.Diving) texture = _pictures.Diver;
        else if (s.SpinFrames > 0)
        {
            int quarter = (EmeraldExpansion.Mods.WaterRace.BoatRace.SpinLength - s.SpinFrames) * 4 / EmeraldExpansion.Mods.WaterRace.BoatRace.SpinLength;
            texture = quarter switch { 0 => _pictures.Back, 1 => _pictures.Left, 2 => _pictures.Front, _ => _pictures.Right };
        }
        if (s.HitNow) _flash = 12;
        if (_flash > 0 && --_flash % 6 >= 3 && !s.Diving) texture = _pictures.Flash;
        if (_sprite.Texture != texture)
        {
            _sprite.Texture = texture;
            _sprite.Offset = new Vector2(0, texture.GetHeight() / 2f - 2);
        }
        _sprite.Visible = s.Visible && !(s.SafeFrames > 0 && frame / 3 % 2 == 0);
        _sprite.AlphaCut = s.Diving ? SpriteBase3D.AlphaCutMode.Disabled : SpriteBase3D.AlphaCutMode.Discard;
        float sink = s.Diving ? 4 : 0;
        _sprite.Position = ship + Vector3.Up * (0.5f + Bob(frame) * Scale - sink);
        _sprite.Scale = new Vector3(1, Upright(_sprite), 1);
        _wake.Emitting = s.Visible && !s.Diving && s.SpinFrames == 0;
        _wake.Position = ship - forward * 2 + Vector3.Up * 0.6f;
        _wake.LookAt(_wake.Position - forward, Vector3.Up);

        // Boosts: a ring of spray bursts out when one fires, bigger and bluer for the turbo; while the turbo runs, a trail
        // of bright sparks streams behind and the racer flickers light blue
        _burst.Position = ship + Vector3.Up * 2;
        if (s.Fired)
        {
            _burst.Amount = s.Turbo ? 120 : 50;
            _burst.InitialVelocityMax = s.Turbo ? 90 : 50;
            _burst.Color = s.Turbo ? new Color(0.55f, 0.9f, 1f) : Colors.White;
            _burst.Restart();
        }
        _trail.Position = ship - forward * 8 + Vector3.Up * 4;
        _trail.LookAt(_trail.Position - forward, Vector3.Up);
        _trail.Emitting = s.Visible && s.Turbo && s.BoostFrames > 0;
        _sprite.Modulate = s.Modulate ?? (_trail.Emitting && frame / 3 % 2 == 0 ? new Color(0.7f, 0.95f, 1f) : Colors.White);

        // A hit: a splash round the racer, bigger with each stacked hit; a spin-out's is biggest, with a ring of spray
        // round the racer while it turns
        _splash.Position = ship + Vector3.Up;
        if (s.HitNow)
        {
            int size = s.SpinFrames > 0 ? 3 : Math.Max(1, s.Hits);
            _splash.Amount = 16 + 16 * size;
            _splash.InitialVelocityMin = 10 + 6 * size;
            _splash.InitialVelocityMax = 20 + 12 * size;
            _splash.Color = Colors.White;
            _splash.Restart();
        }
        _spray.Visible = s.Visible && s.SpinFrames > 0;
        _spray.Position = ship + Vector3.Up * 0.6f;
        float grow = 1 + 0.15f * MathF.Sin(frame * 0.5f);
        _spray.Scale = new Vector3(grow, 0.15f, grow);

        // Diving: bubbles rise from where the racer went under
        _bubbles.Position = ship + Vector3.Up * 2;
        _bubbles.Emitting = s.Visible && s.Diving;
    }

    // The picture stands upright on the water and turns only about the upright to face the camera, so a camera looking
    // down on it sees it shorter than it is (Infinite Turbo Boat's own camera, close behind and above, by about a
    // quarter). It's stretched up by as much, so it keeps the game's proportions from any camera; never more than
    // twice, for a camera almost straight above.
    private static float Upright(Sprite3D sprite)
    {
        var cam = sprite.GetViewport()?.GetCamera3D();
        if (cam is null) return 1;
        var to = cam.GlobalPosition - sprite.GlobalPosition;
        float across = new Vector2(to.X, to.Z).Length();
        return Mathf.Min(2f, to.Length() / Mathf.Max(across, 0.01f));
    }

    /// <summary>Jumps the effects to where the racer is now (a restart).</summary>
    public void Reset()
    {
        _sprite.ResetPhysicsInterpolation();
        _flash = 0;
    }

    /// <summary>
    /// The racer's picture with Emerald's flat surf splash left off: the white pixels on the outside of the ride's lower edge.
    /// It doesn't bob with the water, and the wake takes its place. The rule (near-white pixels touching clear ones in the
    /// bottom 12 rows) would also trim a ride whose own lower edge is white.
    /// </summary>
    public static Image Trimmed(Image image)
    {
        image.Convert(Image.Format.Rgba8);
        int w = image.GetWidth(), h = image.GetHeight();
        for (int pass = 0; pass < 3; pass++)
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
        return image;
    }

    // Off the picture counts as clear
    private static bool Clear(Image image, int x, int y) =>
        x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight() || image.GetPixel(x, y).A == 0;

    /// <summary>
    /// Emerald's surf bobbing (UpdateBobbingEffect in field_effect_helpers.c): the ride and its rider move a pixel every 4
    /// frames, up to 4 pixels and back down, turning every 16 frames.
    /// </summary>
    public static int Bob(int frame)
    {
        int phase = frame % 32;
        return phase <= 16 ? phase / 4 : 4 - (phase - 16) / 4;
    }

    // The wake: white foam flecks left on the water round the ride's waterline and behind it, drifting back and out,
    // growing and fading in under a second
    private static CpuParticles3D Wake()
    {
        var grow = new Curve();
        grow.AddPoint(new Vector2(0, 0.6f));
        grow.AddPoint(new Vector2(1, 1.8f));
        var p = Flecks(new PlaneMesh { Size = new Vector2(3, 3) }, 0.9f);
        p.Amount = 90;
        p.Lifetime = 0.9;
        p.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box;
        p.EmissionBoxExtents = new Vector3(8, 0, 2);
        p.Direction = new Vector3(0, 0, -1);
        p.Spread = 35;
        p.Flatness = 1;
        p.InitialVelocityMin = 6;
        p.InitialVelocityMax = 14;
        p.ScaleAmountCurve = grow;
        return p;
    }

    // A one-shot ring of spray flying out flat over the water
    internal static CpuParticles3D Spray()
    {
        var p = Flecks(new PlaneMesh { Size = new Vector2(4, 4) }, 1);
        p.OneShot = true;
        p.Emitting = false;
        p.Explosiveness = 1;
        p.Lifetime = 0.6;
        p.Direction = new Vector3(1, 0, 0);
        p.Spread = 180;
        p.Flatness = 1;
        p.InitialVelocityMin = 25;
        return p;
    }

    private static CpuParticles3D Trail()
    {
        var p = Flecks(new SphereMesh { Radius = 1.2f, Height = 2.4f, RadialSegments = 6, Rings = 3 }, 1);
        p.Amount = 80;
        p.Lifetime = 0.5;
        p.Emitting = false;
        p.Direction = new Vector3(0, 0.3f, -1);
        p.Spread = 20;
        p.InitialVelocityMin = 20;
        p.InitialVelocityMax = 40;
        p.Color = new Color(0.6f, 0.95f, 1f);
        return p;
    }

    // Small white bubbles rising and fading
    private static CpuParticles3D Bubbles()
    {
        var p = Flecks(new SphereMesh { Radius = 0.8f, Height = 1.6f, RadialSegments = 6, Rings = 3 }, 1);
        p.Amount = 24;
        p.Lifetime = 0.8;
        p.Emitting = false;
        p.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box;
        p.EmissionBoxExtents = new Vector3(6, 1, 3);
        p.Direction = Vector3.Up;
        p.Spread = 10;
        p.InitialVelocityMin = 8;
        p.InitialVelocityMax = 16;
        return p;
    }

    // Unshaded, fading flecks that stay where they're left
    private static CpuParticles3D Flecks(Mesh mesh, float alpha)
    {
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
        });
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, alpha));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        return new CpuParticles3D
        {
            Mesh = mesh, LocalCoords = false, Gravity = Vector3.Zero, ColorRamp = fade,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>A ring of foam on the water round something floating.</summary>
    public static MeshInstance3D Ring(float radius)
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1, 1, 1, 0.85f), CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        return new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = radius - 1.2f, OuterRadius = radius, Rings = 32, RingSegments = 4, Material = mat },
            Scale = new Vector3(1, 0.15f, 1), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }
}

/// <summary>Thrown Poké Balls: the game's thrown-ball picture spinning through its three frames, trailing white sparks.</summary>
internal sealed class ThrownBallLooks(Node3D parent, Texture2D ball)
{
    private readonly List<(Sprite3D Sprite, CpuParticles3D Trail)> _looks = [];

    /// <summary>Shows a ball at each of <paramref name="balls"/> (where, and frames since thrown).</summary>
    public void Place(IEnumerable<(Vector3 At, int Frames)> balls)
    {
        int n = 0;
        foreach (var (at, frames) in balls)
        {
            if (n == _looks.Count)
            {
                var s = new Sprite3D
                {
                    Texture = ball, Vframes = 3, PixelSize = 1f, TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Shaded = false, AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
                };
                var trail = new CpuParticles3D
                {
                    Mesh = new SphereMesh { Radius = 0.9f, Height = 1.8f, RadialSegments = 6, Rings = 3, Material = WhiteFade() },
                    Amount = 30, Lifetime = 0.35, LocalCoords = false, Gravity = Vector3.Zero, Spread = 180, InitialVelocityMin = 0,
                    InitialVelocityMax = 3, ColorRamp = Fade(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };
                parent.AddChild(s);
                parent.AddChild(trail);
                _looks.Add((s, trail));
            }
            var (sprite, sparks) = _looks[n++];
            if (!sprite.Visible)
            {
                sprite.Position = at;
                sprite.ResetPhysicsInterpolation();
            }
            sprite.Visible = true;
            sprite.Position = at;
            sprite.Frame = frames / 4 % 3;
            sparks.Position = at;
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
