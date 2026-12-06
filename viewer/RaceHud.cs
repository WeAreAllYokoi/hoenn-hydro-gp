// The race's HUD in the viewer test: no windows, straight over the picture. Time since the start
// top left, the map of the race area top right, the place bottom left. Drawn on the GBA's 240x160 grid, enlarged to the
// window, in Emerald's own font (hud-font.png and hud-font.json, written by the course builder from the game's data).
using Godot;

public partial class RaceHud : Control
{
    // The map covers course-maps.json blocks 480-720 across and 122-302 down: Mossdeep's south shore, Routes 127-131, Pacifidlog
    private const float MapX = 480 * 16, MapZ = 122 * 16, MapW = 240 * 16, MapH = 180 * 16;
    // The finish flag: Pacifidlog, course-maps.json block (500, 280)
    private static readonly Vector2 Finish = new(500 * 16, 280 * 16);
    private static readonly Color Ink = Color.Color8(56, 56, 56), You = Color.Color8(230, 32, 32);

    private Texture2D? _font;
    private readonly Dictionary<char, (int Glyph, int Width)> _glyphs = [];
    private ImageTexture? _map;
    private SubViewport? _shot;
    private int _shotFrames;
    private string _time = "0:00.00", _place = "1st/1";
    private Vector2 _you;

    public void Load(string folder)
    {
        var img = Image.LoadFromFile(folder.PathJoin("hud-font.png"));
        _font = ImageTexture.CreateFromImage(img);
        var json = Json.ParseString(Godot.FileAccess.GetFileAsString(folder.PathJoin("hud-font.json"))).AsGodotDictionary();
        foreach (var (k, v) in json)
        {
            var a = v.AsGodotArray();
            _glyphs[k.AsString()[0]] = ((int)a[0], (int)a[1]);
        }
        TextureFilter = TextureFilterEnum.Nearest;
        Size = new Vector2(240, 160);
        MapShot();
    }

    // The map: the race area seen from straight above once, with no haze, then shrunk to 64 x 48
    private void MapShot()
    {
        _shot = new SubViewport { Size = new Vector2I(512, 384), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Color.Color8(150, 200, 245),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.7f,
        };
        var cam = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = MapH, Near = 10, Far = 8000, Environment = env,
            Position = new Vector3(MapX + MapW / 2, 4000, MapZ + MapH / 2),
        };
        cam.Current = true;
        _shot.AddChild(cam);
        AddChild(_shot);
        cam.LookAt(cam.Position + Vector3.Down, Vector3.Forward);
    }

    /// <summary>Called each frame: seconds since the start, the place, the boat's position in the course's units.</summary>
    public void Show(double seconds, int place, int racers, Vector3 boat)
    {
        int cs = (int)(seconds * 100);
        _time = $"{cs / 6000}:{cs / 100 % 60:00}.{cs % 100:00}";
        _place = $"{place}{(place % 10 == 1 && place != 11 ? "st" : place % 10 == 2 && place != 12 ? "nd" : place % 10 == 3 && place != 13 ? "rd" : "th")}/{racers}";
        _you = ToMap(new Vector2(boat.X, boat.Z));
        // Follow the window: the largest whole-pixel enlargement of the GBA's 240x160 that fits, then the HUD's grid grows
        // to the window's shape so the time and place stay at the left edge and the map in the top right corner
        var win = GetViewport().GetVisibleRect().Size;
        float k = Mathf.Max(1, Mathf.Floor(Mathf.Min(win.X / 240, win.Y / 160)));
        Scale = new Vector2(k, k);
        _grid = win / k;
        if (_shot != null && ++_shotFrames == 30)
        {
            var img = _shot.GetTexture().GetImage();
            img.Resize(64, 48, Image.Interpolation.Lanczos);
            _map = ImageTexture.CreateFromImage(img);
            _shot.QueueFree();
            _shot = null;
        }
        QueueRedraw();
    }

    private Vector2 _grid = new(240, 160);

    /// <summary>Boosts held: three arrows over the place, yellow for each one held, dim for the rest.</summary>
    public int Boosts { get; set; }
    private static readonly Color Lit = Color.Color8(255, 210, 60), Dim = Color.Color8(168, 178, 222);
    // The arrow, 5 x 7 pixels, drawn with a 1-pixel dark outline as the HUD's text is
    private static readonly string[] Arrow = ["##...", ".##..", "..##.", "...##", "..##.", ".##..", "##..."];

    private void Sprite(string[] rows, int x, int y, Color fill)
    {
        for (int pass = 0; pass < 2; pass++)
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    if (rows[r][c] != '#') continue;
                    if (pass == 0)
                        DrawRect(new Rect2(x + c - 1, y + r - 1, 3, 3), Ink);
                    else
                        DrawRect(new Rect2(x + c, y + r, 1, 1), fill);
                }
    }

    private static Vector2 ToMap(Vector2 p) => new(Mathf.Floor((p.X - MapX) / MapW * 64), Mathf.Floor((p.Y - MapZ) / MapH * 48));

    private void Text(int x, int y, string s)
    {
        if (_font is null)
        {
            return;
        }

        foreach (char c in s)
        {
            if (!_glyphs.TryGetValue(c, out var g)) continue;
            DrawTextureRectRegion(_font, new Rect2(x, y, 16, 16), new Rect2(g.Glyph % 16 * 16, g.Glyph / 16 * 16, 16, 16));
            x += g.Width;
        }
    }

    public override void _Draw()
    {
        Text(6, 4, _time);
        Text(6, (int)_grid.Y - 20, _place);
        for (int i = 0; i < 3; i++)
            Sprite(Arrow, 7 + i * 6, (int)_grid.Y - 33, i < Boosts ? Lit : Dim);
        // The map in a dark grey frame, 1 pixel wide, 2 pixels from the top right corner
        int right = (int)_grid.X;
        DrawRect(new Rect2(right - 68, 2, 66, 50), Ink);
        var at = new Vector2(right - 67, 3);
        if (_map != null) DrawTextureRect(_map, new Rect2(at, new Vector2(64, 48)), false);
        // The finish: a chequered flag on a pole
        var f = at + ToMap(Finish);
        DrawRect(new Rect2(f.X, f.Y - 7, 1, 8), Ink);
        for (int j = 0; j < 3; j++)
            for (int i = 0; i < 4; i++)
                DrawRect(new Rect2(f.X + 1 + i, f.Y - 7 + j, 1, 1), (i + j) % 2 == 1 ? Ink : Colors.White);
        // The racer: a 3 x 3 dot, kept inside the map
        var d = (at + _you).Clamp(at + Vector2.One, at + new Vector2(62, 46));
        DrawRect(new Rect2(d.X - 1, d.Y - 1, 3, 3), You);
    }
}
