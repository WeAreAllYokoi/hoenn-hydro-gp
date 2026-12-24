// The rings along the course, and the start line. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>
/// The race's rings, drawn with the Watercraft Kit's gates, the last with its finish gate. Only the next few show, and the very next is
/// green.
/// </summary>
internal sealed class RaceRings
{
    private const float Size = 11;

    // A ring with items is this much wider, so that all three just fit inside its gate
    private const float ItemWidth = 1.5f;
    private const int Shown = 5;

    // The course turns by more than this where it comes back the way it went: the rings after that stay hidden until then, or a
    // player would see the way back too early
    private const float TurnsBack = 90;

    private static readonly StandardMaterial3D NextTint = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        AlbedoColor = new Color(0.2f, 1f, 0.35f, 0.75f),
    };

    private readonly List<(Node3D Gate, List<MeshInstance3D> Meshes, float Heading)> _rings = [];
    private int _next = -1;

    /// <summary>
    /// The rings at <paramref name="places"/>, under <paramref name="parent"/>, with the gates in <paramref name="kit"/>. Those numbered in
    /// <paramref name="withItems"/> are wide.
    /// </summary>
    public RaceRings(Node3D parent, string kit, IEnumerable<(Vector3 At, float Heading)> places, IReadOnlySet<int> withItems)
    {
        Node3D ring = Model(Path.Combine(kit, "gate.glb")), finish = Model(Path.Combine(kit, "gate-finish.glb"));
        var all = places.ToList();
        foreach (var (i, (at, heading)) in all.Index())
        {
            var gate = (Node3D)(i == all.Count - 1 ? finish : ring).Duplicate();
            (gate.Position, gate.Scale, gate.RotationDegrees) = (at, new Vector3(withItems.Contains(i) ? ItemWidth : 1, 1, 1) * Size, new Vector3(0, -heading, 0));
            parent.AddChild(gate);
            _rings.Add((gate, [.. gate.FindChildren("*", "MeshInstance3D", owned: false).Cast<MeshInstance3D>()], heading));
        }

        // They were only copied from
        ring.Free();
        finish.Free();
        Show(0);
    }

    /// <summary>Shows the rings from <paramref name="next"/> on.</summary>
    public void Show(int next)
    {
        if (next == _next)
        {
            return;
        }

        _next = next;
        int last = Math.Min(next + Shown, _rings.Count) - 1;
        for (int i = next; i < last; i++)
        {
            if (Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(_rings[i].Heading), Mathf.DegToRad(_rings[i + 1].Heading))) > Mathf.DegToRad(TurnsBack))
            {
                last = i;
            }
        }

        foreach (var (i, (gate, meshes, _)) in _rings.Index())
        {
            gate.Visible = i >= next && i <= last;
            foreach (var mesh in meshes)
            {
                mesh.MaterialOverlay = i == next ? NextTint : null;
            }
        }
    }

    /// <summary>The line the racers start behind: a chequered band on the water, across the course at <paramref name="at"/>.</summary>
    public static MeshInstance3D StartLine(Vector3 at)
    {
        const float width = 120, depth = 8;
        using var squares = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        Color dark = new(0.1f, 0.1f, 0.12f);
        squares.SetPixel(0, 0, Colors.White);
        squares.SetPixel(1, 1, Colors.White);
        squares.SetPixel(1, 0, dark);
        squares.SetPixel(0, 1, dark);
        return new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(width, depth) }, Position = at + Vector3.Up * 0.6f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = ImageTexture.CreateFromImage(squares), TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                Uv1Scale = new Vector3(width / depth, 1, 1), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
    }

    /// <summary>A model of the kit's.</summary>
    internal static Node3D Model(string file)
    {
        using var document = new GltfDocument();
        using var state = new GltfState();
        var error = document.AppendFromFile(file, state);
        return error == Error.Ok && document.GenerateScene(state) is Node3D scene ? scene : throw new InvalidDataException($"{file} can't be loaded: {error}");
    }
}
