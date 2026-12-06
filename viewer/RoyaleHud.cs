// The battle royale's HUD in the viewer test, in the race HUD's style: no windows, straight over the picture, on the GBA's
// 240x160 grid enlarged to the window, in Emerald's own font. Health top left, the map top right with the circle now and the
// next one, the time until the circle moves under the map, riders left bottom left with the boosts held over them as the
// race shows them and Electrode held over those, Poké Balls and dives held bottom right.
// Out of the round: the place, and B to leave.
using Godot;

public partial class RoyaleHud : Control
{
    private static readonly Color Ink = Color.Color8(56, 56, 56), You = Color.Color8(230, 32, 32);
    private static readonly Color Green = Color.Color8(112, 248, 168), Yellow = Color.Color8(248, 224, 56), Red = Color.Color8(248, 88, 56);
    private static readonly Color Empty = Color.Color8(80, 104, 88), Label = Color.Color8(248, 216, 64);
    private static readonly Color Bubble = Color.Color8(120, 184, 248), NextRing = Color.Color8(248, 224, 56);

    private Texture2D? _font, _ball, _electrode;
    private readonly Dictionary<char, (int Glyph, int Width)> _glyphs = [];
    private ImageTexture? _map;
    private SubViewport? _shot;
    private int _shotFrames;
    private Rect2 _area;

    // What to show, set each frame
    private float _health;
    private string _timer = "", _left = "";
    private int _dives, _balls, _electrodes, _boosts;
    private bool _out;
    private Vector2 _you;
    private (Vector2 At, float Radius) _circle, _next;
    private readonly List<Vector2> _others = [];

    /// <summary>
    /// Loads the font and the ball picture from <paramref name="pictures"/> and takes the map's picture of
    /// <paramref name="area"/> (course units, x and z), seen from straight above.
    /// </summary>
    public void Load(string pictures, Rect2 area)
    {
        _font = ImageTexture.CreateFromImage(Image.LoadFromFile(pictures.PathJoin("royale-font.png")));
        _ball = ImageTexture.CreateFromImage(Image.LoadFromFile(pictures.PathJoin("ball.png")));
        _electrode = ImageTexture.CreateFromImage(Image.LoadFromFile(pictures.PathJoin("electrode-icon.png")));
        var json = Json.ParseString(Godot.FileAccess.GetFileAsString(pictures.PathJoin("royale-font.json"))).AsGodotDictionary();
        foreach (var (k, v) in json)
        {
            var a = v.AsGodotArray();
            _glyphs[k.AsString()[0]] = ((int)a[0], (int)a[1]);
        }
        TextureFilter = TextureFilterEnum.Nearest;
        Size = new Vector2(240, 160);
        _area = area;
        _shot = new SubViewport { Size = new Vector2I(512, 384), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Color.Color8(150, 200, 245),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.7f,
        };
        var cam = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Size = area.Size.Y, Near = 10, Far = 8000, Environment = env,
            Position = new Vector3(area.Position.X + area.Size.X / 2, 4000, area.Position.Y + area.Size.Y / 2),
        };
        cam.Current = true;
        _shot.AddChild(cam);
        AddChild(_shot);
        cam.LookAt(cam.Position + Vector3.Down, Vector3.Forward);
    }

    /// <summary>Called each frame with the round as the player sees it.</summary>
    internal void Show(RoyaleHudState state)
    {
        var (health, framesToMove, left, riders, dives, balls, electrodes, boosts, place, you, others, circle, next) = state;
        _health = Mathf.Clamp(health, 0, 1);
        int seconds = (framesToMove + 59) / 60;
        _timer = framesToMove > 0 ? $"{seconds / 60}:{seconds % 60:00}" : "";
        _out = place > 0;
        _left = _out ? $"{place}{Suffix(place)}/{riders}" : $"{left}/{riders}";
        (_dives, _balls, _electrodes, _boosts) = (dives, balls, electrodes, boosts);
        _you = ToMap(you);
        _others.Clear();
        foreach (var o in others) _others.Add(ToMap(o));
        _circle = (ToMap(circle.At), circle.Radius / _area.Size.X * 64);
        _next = (ToMap(next.At), next.Radius / _area.Size.X * 64);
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

    private static string Suffix(int n) =>
        n % 10 == 1 && n % 100 != 11 ? "st" : n % 10 == 2 && n % 100 != 12 ? "nd" : n % 10 == 3 && n % 100 != 13 ? "rd" : "th";

    private Vector2 _grid = new(240, 160);

    private Vector2 ToMap(Vector2 p) => new((p.X - _area.Position.X) / _area.Size.X * 64, (p.Y - _area.Position.Y) / _area.Size.Y * 48);

    private int Width(string s) => s.Sum(c => _glyphs.TryGetValue(c, out var g) ? g.Width : 0);

    private void Text(int x, int y, string s, Color tint)
    {
        if (_font is null) return;
        foreach (char c in s)
        {
            if (!_glyphs.TryGetValue(c, out var g)) continue;
            DrawTextureRectRegion(_font, new Rect2(x, y, 16, 16), new Rect2(g.Glyph % 16 * 16, g.Glyph / 16 * 16, 16, 16), tint);
            x += g.Width;
        }
    }

    public override void _Draw()
    {
        int right = (int)_grid.X, bottom = (int)_grid.Y;
        // Health: Emerald's battle HP bar, green, yellow under half, red under a fifth
        DrawRect(new Rect2(6, 10, 64, 9), Ink);
        Text(8, 5, "HP", Label);
        DrawRect(new Rect2(21, 12, 47, 5), Empty);
        var fill = _health > 0.5f ? Green : _health > 0.2f ? Yellow : Red;
        if (_health > 0) DrawRect(new Rect2(21, 12, Mathf.Max(1, Mathf.Round(47 * _health)), 5), fill);
        // The map in a dark grey frame, 2 pixels from the top right corner, with the circles
        DrawRect(new Rect2(right - 68, 2, 66, 50), Ink);
        var at = new Vector2(right - 67, 3);
        if (_map != null) DrawTextureRect(_map, new Rect2(at, new Vector2(64, 48)), false);
        var clip = new Rect2(at, new Vector2(64, 48));
        Dotted(at + _next.At, _next.Radius, clip);
        Ring(at + _circle.At, _circle.Radius, clip);
        foreach (var o in _others)
        {
            var p = at + o;
            if (clip.HasPoint(p)) DrawRect(new Rect2(Mathf.Floor(p.X), Mathf.Floor(p.Y), 2, 1), Colors.White);
        }
        if (!_out)
        {
            var d = (at + _you).Clamp(at + Vector2.One, at + new Vector2(62, 46));
            DrawRect(new Rect2(Mathf.Floor(d.X) - 1, Mathf.Floor(d.Y) - 1, 3, 3), You);
        }
        // The time until the circle moves, under the map
        if (_timer != "") Text(right - 35 - Width(_timer) / 2, 52, _timer, Colors.White);
        // Riders left (or the place), bottom left
        Text(6, bottom - 20, _left, Colors.White);
        if (_out)
        {
            const string leave = "B Leave";
            Text(right - 6 - Width(leave), bottom - 20, leave, Colors.White);
            return;
        }
        // Dives: two bubble slots; Poké Balls held, to their left
        for (int i = 0; i < 2; i++)
        {
            var c = new Vector2(right - 26 + i * 14, bottom - 12);
            if (i < _dives)
            {
                DrawCircle(c, 6, Ink);
                DrawCircle(c, 5, Bubble);
                DrawRect(new Rect2(c.X - 3, c.Y - 4, 2, 2), Colors.White);
            }
            else
            {
                DrawArc(c, 5.5f, 0, Mathf.Tau, 24, Ink, 1);
                DrawArc(c, 4.5f, 0, Mathf.Tau, 24, Color.Color8(200, 200, 200), 1);
            }
        }
        if (_ball != null)
        {
            for (int i = 0, x = right - 50; i < _balls; i++, x -= 16)
                DrawTextureRectRegion(_ball, new Rect2(x, bottom - 20, 16, 16), new Rect2(0, 0, 16, 16));
        }
        // Electrode held: its party menu icon, 16 x 16 like the balls, bottom left over the boosts
        if (_electrode != null && _electrodes > 0)
            DrawTextureRect(_electrode, new Rect2(5, bottom - 53, 16, 16), false);
        // Boosts held, as the race shows them: three arrows over the riders left, yellow for each one held, dim for the rest
        for (int i = 0; i < 3; i++)
            Sprite(Arrow, 7 + i * 6, bottom - 33, i < _boosts ? Lit : Dim);
    }

    /// <summary>The race HUD's boost arrow, 5 x 7 pixels, and its colours (lit when held, dim when not).</summary>
    public static readonly string[] Arrow = ["##...", ".##..", "..##.", "...##", "..##.", ".##..", "##..."];
    public static readonly Color Lit = Color.Color8(255, 210, 60), Dim = Color.Color8(168, 178, 222);

    // A picture from rows of '#', with a 1-pixel dark outline as the HUD's text has
    private void Sprite(string[] rows, int x, int y, Color fill)
    {
        var dots = Dots(rows).ToList();
        foreach (var (c, r) in dots) DrawRect(new Rect2(x + c - 1, y + r - 1, 3, 3), Ink);
        foreach (var (c, r) in dots) DrawRect(new Rect2(x + c, y + r, 1, 1), fill);
    }

    /// <summary>The (column, row) of every '#' in a picture drawn as rows of text.</summary>
    public static IEnumerable<(int Column, int Row)> Dots(string[] rows) =>
        rows.Index().SelectMany(row => row.Item.Index().Where(c => c.Item == '#').Select(c => (c.Index, row.Index)));

    private void Ring(Vector2 c, float r, Rect2 clip)
    {
        int n = Math.Max(16, (int)(r * 8));
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Tau * i / n;
            var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (clip.HasPoint(p)) DrawRect(new Rect2(Mathf.Floor(p.X), Mathf.Floor(p.Y), 1, 1), Colors.White);
        }
    }

    private void Dotted(Vector2 c, float r, Rect2 clip)
    {
        for (int i = 0; i < 12; i++)
        {
            float a = Mathf.Tau * i / 12;
            var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (clip.HasPoint(p)) DrawRect(new Rect2(Mathf.Floor(p.X), Mathf.Floor(p.Y), 1, 1), NextRing);
        }
    }
}

/// <summary>
/// What the HUD shows: health (0 to 1), frames until the circle moves, riders left of those at the start, what the player
/// holds, their place once out (0 while in), and the player, the other riders and the circles in course units (x, z).
/// </summary>
internal readonly record struct RoyaleHudState(float Health, int FramesToMove, int Left, int Riders, int Dives, int Balls,
    int Electrodes, int Boosts, int Place, Vector2 You, IEnumerable<Vector2> Others, (Vector2 At, float Radius) Circle,
    (Vector2 At, float Radius) Next);
