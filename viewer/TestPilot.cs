// The test drive's pilot (COURSE_RACE=pilot): it holds the keys a player would to follow the islands course's line. Part of the race
// mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>Steers a boat along the islands course from Mossdeep City to Pacifidlog Town, for the test drive's recordings.</summary>
internal sealed class TestPilot
{
    // Overworld pixels for each of the race's
    private const int Scale = 2;

    // The course's line in the overworld's pixels from the course's corner, a point every three blocks
    private static readonly (int X, int Y)[] Line =
    [
        (3208, 1320), (3167, 1345), (3124, 1370), (3082, 1396), (3045, 1427), (3018, 1467), (2998, 1512), (2988, 1560),
        (2984, 1610), (2986, 1660), (2994, 1707), (3004, 1755), (3015, 1802), (3035, 1847), (3057, 1892), (3064, 1942),
        (3064, 1992), (3064, 2042), (3064, 2092), (3064, 2142), (3064, 2192), (3064, 2242), (3064, 2292), (3064, 2342),
        (3064, 2392), (3065, 2442), (3071, 2492), (3088, 2540), (3115, 2580), (3147, 2617), (3180, 2652), (3215, 2686),
        (3253, 2719), (3291, 2750), (3327, 2783), (3354, 2826), (3362, 2874), (3348, 2922), (3321, 2962), (3289, 2999),
        (3255, 3037), (3233, 3082), (3226, 3129), (3224, 3179), (3229, 3229), (3240, 3277), (3260, 3322), (3293, 3359),
        (3341, 3368), (3294, 3381), (3244, 3384), (3194, 3388), (3147, 3397), (3102, 3416), (3059, 3442), (3019, 3471),
        (2979, 3503), (2939, 3535), (2899, 3565), (2857, 3588), (2809, 3602), (2759, 3598), (2712, 3585), (2664, 3568),
        (2617, 3560), (2567, 3558), (2519, 3550), (2469, 3549), (2422, 3556), (2372, 3560), (2322, 3565), (2274, 3581),
        (2229, 3600), (2184, 3617), (2137, 3630), (2089, 3638), (2039, 3640), (1989, 3636), (1942, 3625), (1897, 3605),
        (1852, 3583), (1802, 3576), (1752, 3576), (1702, 3578), (1654, 3590), (1607, 3604), (1557, 3608), (1507, 3608),
        (1457, 3608), (1407, 3608), (1357, 3601), (1310, 3585), (1261, 3576), (1212, 3576), (1163, 3577), (1113, 3582),
        (1065, 3596), (1020, 3618), (975, 3636), (925, 3640), (875, 3640), (825, 3640), (775, 3640), (728, 3628),
        (685, 3605), (643, 3579), (600, 3555), (555, 3539), (508, 3530), (458, 3528), (410, 3528), (408, 3528),    ];

    private int _next = 1, _stuckFor, _backingOff, _lastX, _lastY;

    public bool IsDone => _next >= Line.Length;

    /// <summary>
    /// The keys to hold this frame: aim at the first point of the line at least four blocks ahead, turn toward it, and push only
    /// when facing it, since the boat can't turn tightly at speed. Stuck on a rock, it turns away and goes round.
    /// </summary>
    public ushort Keys((int X, int Y) boat, int degrees)
    {
        // The line is in the overworld's pixels; the race's are half as big
        boat = (boat.X * Scale, boat.Y * Scale);
        if (IsDone)
        {
            return 0;
        }

        int nearest = _next;
        for (int i = _next; i < Math.Min(Line.Length, _next + 8); i++)
        {
            nearest = Distance(boat, Line[i]) < Distance(boat, Line[nearest]) ? i : nearest;
        }

        _next = Distance(boat, Line[nearest]) < 48 ? nearest + 1 : nearest;
        if (IsDone)
        {
            return 0;
        }

        _stuckFor = boat.X == _lastX && boat.Y == _lastY ? _stuckFor + 1 : 0;
        (_lastX, _lastY) = boat;
        if (_stuckFor > 30 && _backingOff == 0)
        {
            (_backingOff, _stuckFor) = (130, 0);
        }

        if (_backingOff > 0)
        {
            _backingOff--;
            return _backingOff > 40 ? BoatRace.KeyLeft : BoatRace.KeyA;
        }

        int aim = _next;
        while (aim + 1 < Line.Length && Distance(boat, Line[aim]) < 64)
        {
            aim++;
        }

        var (x, y) = Line[aim];
        double wanted = Math.Atan2(x - boat.X, -(y - boat.Y)) * 180 / Math.PI;
        double error = ((wanted - degrees) % 360 + 540) % 360 - 180;
        ushort keys = error > 1 ? BoatRace.KeyRight : error < -1 ? BoatRace.KeyLeft : (ushort)0;
        return Math.Abs(error) < 25 ? (ushort)(keys | BoatRace.KeyA) : keys;
    }

    private static double Distance((int X, int Y) boat, (int X, int Y) point) => Math.Sqrt(Math.Pow(point.X - boat.X, 2)
        + Math.Pow(point.Y - boat.Y, 2));
}
