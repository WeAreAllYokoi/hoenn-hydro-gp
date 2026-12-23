// The 3D course as Godot nodes, from the files the setup built (src/CourseBuilder/love/main.lua). Part of the race mod,
// CC BY-NC-SA 3.0 (LICENSE.md).

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>
/// Loads a built course into one node: every map's meshes, the scenery, and the sea out to the horizon. It uses no node that is
/// in a scene, so it can run on a thread of its own; add what it returns on the main thread.
/// </summary>
/// <param name="folder">The course's folder.</param>
/// <param name="shader">A shader's source by its name (<c>foliage</c>, <c>waterfall</c>, <c>sky</c>).</param>
/// <param name="hasScenery">False leaves out the trees and rocks that stand on land, for the sea floor.</param>
internal sealed class CourseLoader(string folder, Func<string, string> shader, bool hasScenery = true)
{
    /// <summary>One block of the maps, in Godot's units.</summary>
    public const float Block = 16;

    // The flat edge of tree crowns over paths, cut for the voxel mod's own camera: it floats from any other, and the tree models
    // make whole crowns
    private const string HiddenLayer = "canopy";

    // A mesh with an anchor for each vertex: foliage, which turns to the camera, and the waterfall, which runs down its tiles
    private const int AnchoredStride = 9;

    // What a map's list names: a mesh, a model at many places, or a scenery model at many places
    private abstract record Item;

    private sealed record Look(string Layer, string Image, int Stride);

    private sealed record Drawn(Look Look, string Mesh) : Item;

    private sealed record DrawnMany(Look Look, string Model, string Instances) : Item;

    private sealed record Standing(string Scenery, IReadOnlyList<float[]> Places) : Item;

    private readonly MovingWater _water = new(folder);
    private readonly ConcurrentDictionary<string, Lazy<Texture2D>> _textures = new();
    private readonly ConcurrentDictionary<string, Lazy<ArrayMesh>> _meshes = new();
    private readonly ConcurrentDictionary<string, Lazy<(List<(Mesh Mesh, Transform3D At)> Parts, float Height)>> _scenery = new();
    private readonly ConcurrentDictionary<string, Lazy<Shader>> _shaders = new();

    /// <summary>The water of what was loaded.</summary>
    public MovingWater Water => _water;

    /// <summary>Loads the course, whose maps <paramref name="places"/> (course-maps.json) puts in blocks.</summary>
    public Node3D Load(string places, CancellationToken cancellation = default)
    {
        using var placed = JsonDocument.Parse(places);
        // Whichever fails must leave nothing of the other behind: Godot frees no node by itself
        var sea = Sea();
        try
        {
            var root = LoadMaps(placed.RootElement.EnumerateObject().Select(map => (map.Name, map.Value[0].GetInt32(), map.Value[1].GetInt32())), cancellation);
            root.AddChild(sea);
            return root;
        }
        catch
        {
            sea.Free();
            throw;
        }
    }

    /// <summary>Loads maps alone, each at its place in blocks, with no sea past them.</summary>
    public Node3D LoadMaps(IEnumerable<(string Id, int X, int Y)> maps, CancellationToken cancellation = default)
    {
        var items = maps.SelectMany(map => Items(map.Id).Select(item => (map.X, map.Y, Item: item))).ToList();
        var nodes = new Node3D[items.Count];
        try
        {
            Parallel.For(0, items.Count, new ParallelOptions { CancellationToken = cancellation }, i =>
            {
                var (x, y, item) = items[i];
                nodes[i] = item switch
                {
                    Drawn one => new MeshInstance3D { Mesh = MeshOf(one.Mesh, one.Look.Stride), MaterialOverride = Material(one.Look) },
                    DrawnMany many => ManyOf(many),
                    Standing standing => Scenery(standing),
                    _ => throw new InvalidOperationException($"{item} can't be drawn."),
                };
                nodes[i].Position = new Vector3(x * Block, 0, y * Block);
            });
        }
        catch
        {
            // Stopped partway: Godot frees no node by itself
            Array.ForEach(nodes, node => node?.Free());
            throw;
        }

        var root = new Node3D { Name = "Course" };
        foreach (var node in nodes)
        {
            root.AddChild(node);
        }

        return root;
    }

    /// <summary>The sky, the distance haze and the sun.</summary>
    public IEnumerable<Node> Weather()
    {
        yield return new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = new ShaderMaterial { Shader = Shader("sky") } },
                // The haze touches the sky only lightly, so far islands fade but the clouds stay
                FogSkyAffect = 0.15f,
                FogEnabled = true,
                FogLightColor = Color.Color8(170, 210, 245),
                FogDensity = 0.00005f,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Colors.White,
                AmbientLightEnergy = 0.7f,
            },
        };
        yield return new DirectionalLight3D
        {
            LightEnergy = 0.55f, ShadowEnabled = true, DirectionalShadowMaxDistance = 1500, RotationDegrees = new Vector3(-55, -30, 0),
        };
    }

    private IEnumerable<Item> Items(string map)
    {
        using var list = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, map + ".json")));
        foreach (var item in list.RootElement.EnumerateArray())
        {
            JsonElement Needed(string name) => item.TryGetProperty(name, out var value) ? value
                : throw new InvalidDataException($"{map}.json has an item without \"{name}\".");
            string Text(string name) => Needed(name).GetString() ?? throw new InvalidDataException($"{map}.json has an item whose \"{name}\" is empty.");
            if (item.TryGetProperty("scenery", out _))
            {
                if (hasScenery)
                {
                    yield return new Standing(Text("scenery"),
                        [.. Needed("places").EnumerateArray().Select(place => place.EnumerateArray().Select(value => value.GetSingle()).ToArray())]);
                }
            }
            else if (Text("layer") is var layer && layer != HiddenLayer)
            {
                var look = new Look(layer, Text("image"), Needed("stride").GetInt32());
                yield return item.TryGetProperty("model", out _) ? new DrawnMany(look, Text("model"), Text("instances")) : new Drawn(look, Text("mesh"));
            }
        }
    }

    private MultiMeshInstance3D ManyOf(DrawnMany item)
    {
        var file = File.ReadAllBytes(Path.Combine(folder, item.Instances)).AsSpan();
        var at = MemoryMarshal.Cast<byte, Vector3>(file[4..]);
        return Many(MeshOf(item.Model, item.Look.Stride), at.Length, Material(item.Look), Transforms(at));
    }

    private static List<Transform3D> Transforms(ReadOnlySpan<Vector3> places)
    {
        var at = new List<Transform3D>(places.Length);
        foreach (var place in places)
        {
            at.Add(new Transform3D(Basis.Identity, place));
        }

        return at;
    }

    // One mesh drawn at many places at once
    private static MultiMeshInstance3D Many(Mesh mesh, int count, Material? material, List<Transform3D> at)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = count };
        for (int i = 0; i < count; i++)
        {
            many.SetInstanceTransform(i, at[i]);
        }

        return new MultiMeshInstance3D { Multimesh = many, MaterialOverride = material };
    }

    // One model at many places, each x, y, z, height and degrees about the upright: every mesh in it is scaled so that the whole
    // model stands that tall
    private Node3D Scenery(Standing item)
    {
        var (parts, height) = Once(_scenery, item.Scenery, SceneryModel);
        var root = new Node3D();
        foreach (var (mesh, inModel) in parts)
        {
            root.AddChild(Many(mesh, item.Places.Count, null, [.. item.Places.Select(p =>
                new Transform3D(new Basis(Vector3.Up, Mathf.DegToRad(p[4])).Scaled(Vector3.One * (p[3] / height)), new Vector3(p[0], p[1], p[2])) * inModel)]));
        }

        return root;
    }

    private (List<(Mesh Mesh, Transform3D At)> Parts, float Height) SceneryModel(string file)
    {
        using var document = new GltfDocument();
        using var state = new GltfState();
        var error = document.AppendFromFile(Path.Combine(folder, file), state);
        if (error != Error.Ok || document.GenerateScene(state) is not Node3D scene)
        {
            throw new InvalidDataException($"{file} can't be loaded: {error}");
        }

        var parts = new List<(Mesh Mesh, Transform3D At)>();
        Aabb? box = null;
        foreach (var node in scene.FindChildren("*", "MeshInstance3D", owned: false).Cast<MeshInstance3D>())
        {
            var at = Transform3D.Identity;
            for (Node? up = node; up is Node3D part && up != scene; up = up.GetParent())
            {
                at = part.Transform * at;
            }

            parts.Add((node.Mesh, at));
            var bounds = at * node.Mesh.GetAabb();
            box = box?.Merge(bounds) ?? bounds;
        }

        scene.Free();
        return (parts, Math.Max(0.01f, box?.Size.Y ?? 0));
    }

    // A mesh file: int32 vertices, int32 indices, then for each vertex its place, its place in the picture, its shade and, with
    // AnchoredStride, its anchor, as floats, and the int32 indices
    private ArrayMesh MeshOf(string file, int stride) => Once(_meshes, file, _ =>
    {
        var bytes = File.ReadAllBytes(Path.Combine(folder, file)).AsSpan();
        int vertices = BitConverter.ToInt32(bytes), indices = BitConverter.ToInt32(bytes[4..]);
        var values = MemoryMarshal.Cast<byte, float>(bytes.Slice(8, vertices * stride * sizeof(float)));
        var place = new Vector3[vertices];
        var picture = new Vector2[vertices];
        var shade = new Color[vertices];
        float[]? anchor = stride == AnchoredStride ? new float[vertices * 3] : null;
        for (int i = 0; i < vertices; i++)
        {
            var v = values.Slice(i * stride, stride);
            (place[i], picture[i], shade[i]) = (new Vector3(v[0], v[1], v[2]), new Vector2(v[3], v[4]), new Color(v[5], v[5], v[5]));
            if (anchor is not null)
            {
                v[6..9].CopyTo(anchor.AsSpan(i * 3));
            }
        }

        using var arrays = Surface(place, picture, shade, MemoryMarshal.Cast<byte, int>(bytes[(8 + vertices * stride * sizeof(float))..])[..indices].ToArray());
        if (anchor is not null)
        {
            arrays[(int)Mesh.ArrayType.Custom0] = anchor;
        }

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: anchor is null ? 0
            : (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift));
        return mesh;
    });

    private static Godot.Collections.Array Surface(Vector3[] place, Vector2[] picture, Color[] shade, int[] indices)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = place;
        arrays[(int)Mesh.ArrayType.TexUV] = picture;
        arrays[(int)Mesh.ArrayType.Color] = shade;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        return arrays;
    }

    private Material Material(Look look)
    {
        if (look.Stride == AnchoredStride)
        {
            var own = new ShaderMaterial { Shader = Shader(look.Layer == "waterfall" ? "waterfall" : "foliage") };
            own.SetShaderParameter("art", Picture(look.Image));
            return own;
        }

        var material = new StandardMaterial3D
        {
            AlbedoTexture = Picture(look.Image), TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, VertexColorUseAsAlbedo = true,
            // The builder's faces wind the other way from Godot's, so both sides are drawn
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 1,
        };
        _water.Add(material, look.Image);
        if (look.Layer is not ("under" or "water"))
        {
            (material.Transparency, material.AlphaScissorThreshold) = (BaseMaterial3D.TransparencyEnum.AlphaScissor, 0.5f);
        }

        return material;
    }

    // Past the built maps the sea goes on to the horizon: one plane just under their water, wearing the course's open-sea tile. It is
    // built like the maps' meshes, so the light treats it as it treats their water
    private MeshInstance3D Sea()
    {
        const float half = 40_000, tiles = 2 * half / Block;
        // On a block's corner, so that its tiles meet the maps' edge to edge
        var middle = new Vector3(10_880, -0.5f, 2_880);
        var mesh = new ArrayMesh();
        using var arrays = Surface(
            [middle + new Vector3(-half, 0, -half), middle + new Vector3(half, 0, -half), middle + new Vector3(half, 0, half), middle + new Vector3(-half, 0, half)],
            [new Vector2(0, 0), new Vector2(tiles, 0), new Vector2(tiles, tiles), new Vector2(0, tiles)],
            [Colors.White, Colors.White, Colors.White, Colors.White], [0, 1, 2, 0, 2, 3]);
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        var material = (StandardMaterial3D)Material(new Look("water", "sea.png", 6));
        material.TextureRepeat = true;
        return new MeshInstance3D { Mesh = mesh, MaterialOverride = material };
    }

    private Texture2D Picture(string file) => Once(_textures, file, name => EmeraldPictures.Load(Path.Combine(folder, name)));

    private Shader Shader(string name) => Once(_shaders, name, wanted => new Shader { Code = shader(wanted) });

    // Several maps share pictures, models and shaders, and are loaded at the same time
    private static T Once<T>(ConcurrentDictionary<string, Lazy<T>> kept, string name, Func<string, T> make) =>
        kept.GetOrAdd(name, wanted => new Lazy<T>(() => make(wanted))).Value;
}
