// The course's first pictures, before anyone sees it. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

using Godot;

namespace EmeraldExpansion.Mods.WaterRace.View;

/// <summary>
/// Draws the course a few times in a world and a picture of its own while the window still covers the view. The first picture of so
/// many meshes takes the graphics card long, and it would hold the race up on its first frame. The pictures are the HUD's map.
/// </summary>
internal sealed class WarmUp
{
    // The map is drawn this many times larger than it is shown, up to a picture this wide
    private const int Detail = 8, Widest = 1536;

    // Pictures drawn before the map is taken, so that all of the course is in it
    private const int Pictures = 3;

    private readonly Node3D _course;
    private readonly SubViewport _view;
    private readonly Vector2I _map;
    private int _drawn;

    /// <summary>Draws <paramref name="course"/>, for a map of <paramref name="area"/>, in the course's units, that is <paramref name="map"/> pixels large.</summary>
    public WarmUp(Node3D course, Rect2 area, Vector2I map)
    {
        (_course, _map) = (course, map);
        _view = new SubViewport
        {
            OwnWorld3D = true, Size = map * Math.Clamp(Widest / map.X, 1, Detail), RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        var middle = area.GetCenter();
        // Straight above, with no haze
        _view.AddChild(new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = area.Size.Y, Near = 10, Far = 8000, Current = true,
            Position = new Vector3(middle.X, 4000, middle.Y), RotationDegrees = new Vector3(-90, 0, 0),
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Color.Color8(150, 200, 245),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.7f,
            },
        });
        _view.AddChild(new DirectionalLight3D { LightEnergy = 0.55f, ShadowEnabled = true, RotationDegrees = new Vector3(-55, -30, 0) });
        _view.AddChild(course);
    }

    public Node Node => _view;

    /// <summary>Whether enough has been drawn. Ask once a picture.</summary>
    public bool IsDone => ++_drawn > Pictures;

    /// <summary>Lets the course go and gives the map.</summary>
    public Texture2D Finish()
    {
        using var picture = _view.GetTexture().GetImage();
        picture.Resize(_map.X, _map.Y, Image.Interpolation.Lanczos);
        _view.RemoveChild(_course);
        _view.QueueFree();
        return ImageTexture.CreateFromImage(picture);
    }
}
