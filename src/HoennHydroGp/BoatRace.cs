// The race itself, ported from Infinite Turbo Boat's example.c, math.h and lut.c (Stephan van den Heuvel and Casey Banner, Global
// Game Jam 2015, CC BY-NC-SA 3.0). The numbers and their fixed-point math are the original's. What changed: the original's L and R,
// which moved the camera for testing, are left out, and so are the engine sounds, because the game's own music owns the sound
// channels they used. Added: the turn eases with speed (a stopped boat comes round faster), B brakes, or drifts in a turn, and
// boosts and the turbo fire on a quick triple tap of the engine, and a Poké Ball's hit slows the boat or spins it out.

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>A fixed-point vector, 8 fractional bits, as the original's <c>VECTOR</c>.</summary>
internal record struct Vec(int X, int Y, int Z)
{
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec operator -(Vec a) => new(-a.X, -a.Y, -a.Z);

    public Vec Times(int s) => new(Fixed.Mul(X, s), Fixed.Mul(Y, s), Fixed.Mul(Z, s));
    public int SquaredLength => Fixed.Mul(X, X) + Fixed.Mul(Y, Y) + Fixed.Mul(Z, Z);

    // vector_rotate_y: the angle is in degrees, and a negative one counts back from 360
    public Vec RotateY(int degrees)
    {
        int angle = degrees < 0 ? 360 + degrees : degrees;
        int m1 = Fixed.Cos(angle), m2 = -Fixed.Sin(angle), m3 = -m2, m4 = m1;
        return new(Fixed.Mul(X, m1) + Fixed.Mul(Z, m3), Y, Fixed.Mul(X, m2) + Fixed.Mul(Z, m4));
    }
}

/// <summary>The original's fixed-point helpers and lookup tables (math.h, lut.c).</summary>
internal static class Fixed
{
    public static int Mul(int a, int b) => (a * b) >> 8;

    public static int Sin(int degrees) => SinTable[Math.Clamp(degrees, 0, 359)];

    public static int Cos(int degrees) => CosTable[Math.Clamp(degrees, 0, 359)];

    // lut_div: DIV_LUT[n], 0x10000 / n, with 0xffffffff for n = 0
    public static uint Div(int n) => DivTable[n];

    // SIN_LUT, COS_LUT and DIV_LUT from lut.c, copied as they are
    private static readonly short[] SinTable =
    [
        0,4,8,13,17,22,26,31,35,40,44,48,53,57,61,66,70,74,79,83,87,91,95,100,104,108,112,116,120,124,127,131,135,139,143,146,150,
        154,157,161,164,167,171,174,177,181,184,187,190,193,196,198,201,204,207,209,212,214,217,219,221,223,226,228,230,232,233,
        235,237,238,240,242,243,244,246,247,248,249,250,251,252,252,253,254,254,255,255,255,255,255,256,255,255,255,255,255,254,
        254,253,252,252,251,250,249,248,247,246,244,243,242,240,238,237,235,233,232,230,228,226,223,221,219,217,214,212,209,207,
        204,201,198,196,193,190,187,184,181,177,174,171,167,164,161,157,154,150,146,143,139,135,131,127,124,120,116,112,108,104,
        100,95,91,87,83,79,74,70,66,61,57,53,48,44,40,35,31,26,22,17,13,8,4,0,-4,-8,-13,-17,-22,-26,-31,-35,-40,-44,-48,-53,-57,
        -61,-66,-70,-74,-79,-83,-87,-91,-95,-100,-104,-108,-112,-116,-120,-124,-128,-131,-135,-139,-143,-146,-150,-154,-157,-161,
        -164,-167,-171,-174,-177,-181,-184,-187,-190,-193,-196,-198,-201,-204,-207,-209,-212,-214,-217,-219,-221,-223,-226,-228,
        -230,-232,-233,-235,-237,-238,-240,-242,-243,-244,-246,-247,-248,-249,-250,-251,-252,-252,-253,-254,-254,-255,-255,-255,
        -255,-255,-256,-255,-255,-255,-255,-255,-254,-254,-253,-252,-252,-251,-250,-249,-248,-247,-246,-244,-243,-242,-240,-238,
        -237,-235,-233,-232,-230,-228,-226,-223,-221,-219,-217,-214,-212,-209,-207,-204,-201,-198,-196,-193,-190,-187,-184,-181,
        -177,-174,-171,-167,-164,-161,-157,-154,-150,-146,-143,-139,-135,-131,-128,-124,-120,-116,-112,-108,-104,-100,-95,-91,-87,
        -83,-79,-74,-70,-66,-61,-57,-53,-48,-44,-40,-35,-31,-26,-22,-17,-13,-8,-4,
    ];

    private static readonly short[] CosTable =
    [
        256,255,255,255,255,255,254,254,253,252,252,251,250,249,248,247,246,244,243,242,240,238,237,235,233,232,230,228,226,223,
        221,219,217,214,212,209,207,204,201,198,196,193,190,187,184,181,177,174,171,167,164,161,157,154,150,146,143,139,135,131,
        128,124,120,116,112,108,104,100,95,91,87,83,79,74,70,66,61,57,53,48,44,40,35,31,26,22,17,13,8,4,0,-4,-8,-13,-17,-22,-26,
        -31,-35,-40,-44,-48,-53,-57,-61,-66,-70,-74,-79,-83,-87,-91,-95,-100,-104,-108,-112,-116,-120,-124,-127,-131,-135,-139,
        -143,-146,-150,-154,-157,-161,-164,-167,-171,-174,-177,-181,-184,-187,-190,-193,-196,-198,-201,-204,-207,-209,-212,-214,
        -217,-219,-221,-223,-226,-228,-230,-232,-233,-235,-237,-238,-240,-242,-243,-244,-246,-247,-248,-249,-250,-251,-252,-252,
        -253,-254,-254,-255,-255,-255,-255,-255,-256,-255,-255,-255,-255,-255,-254,-254,-253,-252,-252,-251,-250,-249,-248,-247,
        -246,-244,-243,-242,-240,-238,-237,-235,-233,-232,-230,-228,-226,-223,-221,-219,-217,-214,-212,-209,-207,-204,-201,-198,
        -196,-193,-190,-187,-184,-181,-177,-174,-171,-167,-164,-161,-157,-154,-150,-146,-143,-139,-135,-131,-128,-124,-120,-116,
        -112,-108,-104,-100,-95,-91,-87,-83,-79,-74,-70,-66,-61,-57,-53,-48,-44,-40,-35,-31,-26,-22,-17,-13,-8,-4,0,4,8,13,17,22,
        26,31,35,40,44,48,53,57,61,66,70,74,79,83,87,91,95,100,104,108,112,116,120,124,128,131,135,139,143,146,150,154,157,161,
        164,167,171,174,177,181,184,187,190,193,196,198,201,204,207,209,212,214,217,219,221,223,226,228,230,232,233,235,237,238,
        240,242,243,244,246,247,248,249,250,251,252,252,253,254,254,255,255,255,255,255,
    ];

    private static readonly uint[] DivTable =
    [
        0xFFFFFFFFu,0x10000u,0x8000u,0x5555u,0x4000u,0x3333u,0x2aaau,0x2492u,0x2000u,0x1c71u,0x1999u,0x1745u,0x1555u,0x13b1u,
        0x1249u,0x1111u,0x1000u,0xf0fu,0xe38u,0xd79u,0xcccu,0xc30u,0xba2u,0xb21u,0xaaau,0xa3du,0x9d8u,0x97bu,0x924u,0x8d3u,0x888u,
        0x842u,0x800u,0x7c1u,0x787u,0x750u,0x71cu,0x6ebu,0x6bcu,0x690u,0x666u,0x63eu,0x618u,0x5f4u,0x5d1u,0x5b0u,0x590u,0x572u,
        0x555u,0x539u,0x51eu,0x505u,0x4ecu,0x4d4u,0x4bdu,0x4a7u,0x492u,0x47du,0x469u,0x456u,0x444u,0x432u,0x421u,0x410u,0x400u,
        0x3f0u,0x3e0u,0x3d2u,0x3c3u,0x3b5u,0x3a8u,0x39bu,0x38eu,0x381u,0x375u,0x369u,0x35eu,0x353u,0x348u,0x33du,0x333u,0x329u,
        0x31fu,0x315u,0x30cu,0x303u,0x2fau,0x2f1u,0x2e8u,0x2e0u,0x2d8u,0x2d0u,0x2c8u,0x2c0u,0x2b9u,0x2b1u,0x2aau,0x2a3u,0x29cu,
        0x295u,0x28fu,0x288u,0x282u,0x27cu,0x276u,0x270u,0x26au,0x264u,0x25eu,0x259u,0x253u,0x24eu,0x249u,0x243u,0x23eu,0x239u,
        0x234u,0x230u,0x22bu,0x226u,0x222u,0x21du,0x219u,0x214u,0x210u,0x20cu,0x208u,0x204u,0x200u,0x1fcu,0x1f8u,0x1f4u,0x1f0u,
        0x1ecu,0x1e9u,0x1e5u,0x1e1u,0x1deu,0x1dau,0x1d7u,0x1d4u,0x1d0u,0x1cdu,0x1cau,0x1c7u,0x1c3u,0x1c0u,0x1bdu,0x1bau,0x1b7u,
        0x1b4u,0x1b2u,0x1afu,0x1acu,0x1a9u,0x1a6u,0x1a4u,0x1a1u,0x19eu,0x19cu,0x199u,0x197u,0x194u,0x192u,0x18fu,0x18du,0x18au,
        0x188u,0x186u,0x183u,0x181u,0x17fu,0x17du,0x17au,0x178u,0x176u,0x174u,0x172u,0x170u,0x16eu,0x16cu,0x16au,0x168u,0x166u,
        0x164u,0x162u,0x160u,0x15eu,0x15cu,0x15au,0x158u,0x157u,0x155u,0x153u,0x151u,0x150u,0x14eu,0x14cu,0x14au,0x149u,0x147u,
        0x146u,0x144u,0x142u,0x141u,0x13fu,0x13eu,0x13cu,0x13bu,0x139u,0x138u,0x136u,0x135u,0x133u,0x132u,0x130u,0x12fu,0x12eu,
        0x12cu,0x12bu,0x129u,0x128u,0x127u,0x125u,0x124u,0x123u,0x121u,0x120u,0x11fu,0x11eu,0x11cu,0x11bu,0x11au,0x119u,0x118u,
        0x116u,0x115u,0x114u,0x113u,0x112u,0x111u,0x10fu,0x10eu,0x10du,0x10cu,0x10bu,0x10au,0x109u,0x108u,0x107u,0x106u,0x105u,
        0x104u,0x103u,0x102u,0x101u,
    ];
}

/// <summary>
/// One player's run on a course: the boat, the camera and the clock. <paramref name="isWall"/> answers whether a pixel of the course
/// is a wall; the course is Emerald's own map, 8 of the race's pixels to a block (WaterRaceMod.Scale).
/// </summary>
internal sealed class BoatRace
{
    private readonly Func<int, int, bool> _isWall;

    public BoatRace(Func<int, int, bool> isWall) => _isWall = isWall;

    private const int ShipSpeed = 8;
    private const int Mode7D = 160;
    private const int Frames = 7200;

    // Full speed, 1.5 pixels a frame in 8.8 fixed point (the speed the drag cap holds the boat to)
    private const int FullSpeed = 384;
    private int _turnFine;

    // Speed kept each frame while braking alone, out of 256; the most a full-strength drift takes off each frame; and the
    // frames a drift takes to reach full strength
    private const int BrakeDrag = 251, DriftDrag = 3, DriftBuild = 120;
    private int _driftFrames, _drift;

    // Keys, as REG_KEYINPUT has them
    public const ushort KeyA = 1, KeyB = 2, KeyStart = 8, KeyRight = 16, KeyLeft = 32;

    public Vec Camera, PreRotateCamera, Ship, Velocity;
    public int CameraDegrees, SkyboxScroll, AngleOffset, FramesLeft, Laps;
    public int CameraSin, CameraCos;
    public bool EngineOn, IsOver, Flash;

    // Boosts (not in the original). Every third ring in a row earns one (AddBoost), up to MaxBoosts. A quick triple tap of
    // the engine, or a press of KeyBoost, uses one as a small boost, or, with all three held, uses them all as the turbo:
    // faster, and for longer.
    public const ushort KeyBoost = 0x1000;
    public const int MaxBoosts = 3;
    private const int BoostLength = 45, TurboLength = 75, TapWindow = 24;
    // The extra push each frame as a multiple of the engine's, in 8.8 fixed point: twice it for a boost, four times for the
    // turbo
    private const int BoostPush = 2 << 8, TurboPush = 4 << 8;

    /// <summary>Boosts held, 0 to <see cref="MaxBoosts"/>.</summary>
    public int Boosts { get; private set; }
    /// <summary>Frames of boost left; <see cref="Turbo"/> says whether it's the turbo.</summary>
    public int BoostFrames { get; private set; }
    public bool Turbo { get; private set; }
    /// <summary>Set for the one frame a boost or the turbo fires.</summary>
    public bool Fired { get; private set; }
    private int _tapFrame, _taps;
    private ushort _lastKeys;

    /// <summary>Gives the racer a boost, if they hold fewer than <see cref="MaxBoosts"/>.</summary>
    public void AddBoost() => Boosts = Math.Min(Boosts + 1, MaxBoosts);

    // Hits (not in the original), for the race's Poké Balls. A hit slows the boat for SlowLength frames. Hits less than
    // StackWindow frames apart stack, each slowing harder: the boat keeps 256 - StackDrag x hits of every 256 of its speed
    // each frame (248, then 240). The third stacked hit spins it out: it stops where it is for SpinLength frames, then
    // drives on at once and can't be hit for SafeLength frames.
    public const int SlowLength = 30, StackWindow = 120, SpinLength = 60, SafeLength = 90, SpinHits = 3;
    private const int StackDrag = 8;

    /// <summary>Hits stacked now (0 once StackWindow frames pass with no hit).</summary>
    public int Hits { get; private set; }
    public int SlowFrames { get; private set; }
    /// <summary>Frames of a spin-out left; the boat stands still and its keys do nothing.</summary>
    public int SpinFrames { get; private set; }
    /// <summary>Frames after a spin-out when the boat can't be hit.</summary>
    public int SafeFrames { get; private set; }
    public bool CanBeHit => SpinFrames == 0 && SafeFrames == 0;
    private int _sinceHit = StackWindow;

    /// <summary>A hit: slows the boat, or spins it out on the third stacked hit. Does nothing while it can't be hit.</summary>
    public void Hit()
    {
        if (!CanBeHit) return;
        Hits = _sinceHit < StackWindow ? Hits + 1 : 1;
        _sinceHit = 0;
        if (Hits < SpinHits)
        {
            SlowFrames = SlowLength;
            return;
        }
        (Hits, SlowFrames, SpinFrames, Velocity) = (0, 0, SpinLength, default);
        (BoostFrames, Turbo) = (0, false);
    }

    // A frame of the hits' timers, before the boat moves; true while it's spinning out
    private bool Hurt()
    {
        if (_sinceHit < StackWindow && ++_sinceHit == StackWindow) Hits = 0;
        if (SafeFrames > 0) SafeFrames--;
        if (SpinFrames > 0)
        {
            Velocity = default;
            if (--SpinFrames == 0) SafeFrames = SafeLength;
            return true;
        }
        if (SlowFrames > 0)
        {
            Velocity = Velocity.Times(256 - StackDrag * Hits);
            SlowFrames--;
        }
        return false;
    }

    // Counts presses of the engine: three within TapWindow frames fire a boost, or the turbo with all three held. A press
    // of KeyBoost fires one at once.
    private void Tapped(ushort keys)
    {
        Fired = false;
        _tapFrame++;
        bool press = (keys & KeyA) != 0 && (_lastKeys & KeyA) == 0;
        bool boost = (keys & KeyBoost) != 0 && (_lastKeys & KeyBoost) == 0;
        _lastKeys = keys;
        if (boost)
        {
            _taps = 0;
            Fire();
            return;
        }
        if (!press) return;
        _taps = _tapFrame <= TapWindow ? _taps + 1 : 1;
        if (_taps == 1) _tapFrame = 0;
        if (_taps < 3) return;
        _taps = 0;
        Fire();
    }

    // Uses a boost, or all three as the turbo, unless none is held or one is running
    private void Fire()
    {
        if (Boosts == 0 || BoostFrames > 0) return;
        Turbo = Boosts == MaxBoosts;
        Boosts = Turbo ? 0 : Boosts - 1;
        BoostFrames = Turbo ? TurboLength : BoostLength;
        Fired = true;
    }

    /// <summary>
    /// The start of a run, as AgbMain sets it up: the boat at pixel (<paramref name="x"/>, <paramref name="y"/>) heading
    /// <paramref name="degrees"/> (0 is up the map, 180 down it), the camera 19 pixels behind it and 18 up, as the original's.
    /// </summary>
    public void Reset(int x, int y, int degrees)
    {
        Ship = new(x << 8, 0, y << 8);
        PreRotateCamera = Ship + new Vec(0, 18 << 8, 19 << 8);
        CameraDegrees = degrees;
        Camera = (PreRotateCamera - Ship).RotateY(-CameraDegrees) + Ship;
        Velocity = default;
        (SkyboxScroll, AngleOffset) = (0, 0);
        (CameraSin, CameraCos) = (0, 0);
        (FramesLeft, Laps, IsOver, Flash) = (Frames, 0, false, false);
        EngineOn = false;
        (_turnFine, _driftFrames, _drift) = (0, 0, 0);
        (Boosts, BoostFrames, Turbo, Fired, _taps, _tapFrame, _lastKeys) = (0, 0, false, false, 0, 0, 0);
        (Hits, SlowFrames, SpinFrames, SafeFrames, _sinceHit) = (0, 0, 0, 0, StackWindow);
    }

    /// <summary>One frame of the main loop, with the keys held.</summary>
    public void Step(ushort keys)
    {
        CameraDegrees = (CameraDegrees % 360 + 360) % 360;
        // Spinning out, the keys do nothing, and one held through it counts as a press only when pressed again
        ushort held = keys;
        bool spinning = Hurt();
        if (spinning) keys = 0;

        // The original turns a degree a frame at any speed. Here the turn eases with speed along a cosine, so a slow boat
        // comes round faster with no sudden change: 3 degrees a frame at a standstill down to 1 at full speed. Degrees are
        // counted in 256ths so the fraction carries from frame to frame.
        int speed = Math.Min((int)Math.Sqrt(Velocity.SquaredLength << 8), FullSpeed);
        int fine = 512 + Fixed.Cos(speed * 180 / FullSpeed);
        // Braking while steering is a drift. Its strength builds along a cosine over DriftBuild frames, so a drift starts
        // gentle and keeps the boat's speed, and a long one comes round up to twice as fast (and slows a little more)
        _driftFrames = (keys & KeyB) != 0 && (keys & (KeyLeft | KeyRight)) != 0 ? Math.Min(_driftFrames + 1, DriftBuild) : 0;
        _drift = (256 - Fixed.Cos(_driftFrames * 180 / DriftBuild)) / 2;
        fine = fine * (256 + _drift) / 256;

        int wanted = ((keys & KeyRight) != 0 ? fine : 0) - ((keys & KeyLeft) != 0 ? fine : 0);
        _turnFine += wanted;
        int turn = _turnFine / 256;
        _turnFine -= turn * 256;
        if (wanted == 0)
        {
            _turnFine = 0;
        }

        if ((keys & KeyLeft) != 0)
        {
            AngleOffset -= 2;
        }

        if ((keys & KeyRight) != 0)
        {
            AngleOffset += 2;
        }

        CameraDegrees += turn;
        SkyboxScroll += turn;

        CameraDegrees = (CameraDegrees % 360 + 360) % 360;

        AngleOffset += AngleOffset > 0 ? -1 : AngleOffset < 0 ? 1 : 0;
        AngleOffset = Math.Min(AngleOffset, 15);

        if (spinning) (Fired, _lastKeys) = (false, held);
        else Tapped(keys);
        UpdateShip(keys);
        UpdateCamera();
        CheckForCollisions();
        UpdateLaps();
        CameraSin = Fixed.Sin(CameraDegrees);
        CameraCos = Fixed.Cos(CameraDegrees);
        AngleOffset = Math.Max(AngleOffset, -15);
    }

    /// <summary>The boat's tilt, for the sprite's rotation: abs_angle(-angle_offset).</summary>
    public int SpriteAngle => -AngleOffset < 0 ? 360 - AngleOffset : -AngleOffset;

    /// <summary>
    /// The background's affine values for scan line <paramref name="line"/>, as hbl_isr writes them: pa, pb, pc, pd, then x and y.
    /// </summary>
    public (short Pa, short Pb, short Pc, short Pd, int X, int Y) LineAffine(int line)
    {
        int yDiv = (int)((uint)(Camera.Y * (int)Fixed.Div(line + 1)) >> 12);
        int pa = (CameraCos * yDiv) >> 8;
        int pc = (CameraSin * yDiv) >> 8;
        int x = 120 * (pa >> 4), y = (Mode7D * pc) >> 4;
        int dx = Camera.X - x + y;
        x = 120 * (pc >> 4);
        y = (Mode7D * pa) >> 4;
        int dy = Camera.Z - x - y;
        return ((short)(pa >> 4), 0, (short)(pc >> 4), 256, dx, dy);
    }

    private void UpdateShip(ushort keys)
    {
        var heading = new Vec(0, 0, -ShipSpeed).RotateY(-CameraDegrees);
        // The brake (not in the original) is for drifting. In a turn it keeps the engine going and costs almost no speed:
        // the boat comes round twice as fast (Step) while its momentum carries it on the old way, so it slides. Held on a
        // straight it cuts the engine and stops the boat in about a second.
        bool braking = (keys & KeyB) != 0, drifting = braking && (keys & (KeyLeft | KeyRight)) != 0;
        EngineOn = (keys & KeyA) != 0 && (!braking || drifting);
        if (EngineOn)
        {
            Velocity += heading;
        }

        if (braking)
        {
            Velocity = Velocity.Times(drifting ? 256 - _drift * DriftDrag / 256 : BrakeDrag);
        }

        // A boost pushes harder and raises the speed cap, so with the engine held a small boost reaches about 1.8 times the
        // usual top speed and the turbo about 3 times
        int cap = (2 << 8) | 64;
        if (BoostFrames > 0)
        {
            BoostFrames--;
            Velocity += heading.Times(Turbo ? TurboPush : BoostPush);
            cap = Turbo ? cap * 5 : cap * 9 / 4;
        }

        Velocity = Velocity.Times(254);
        if (Velocity.SquaredLength > cap)
        {
            Velocity = Velocity.Times(250);
        }

        Velocity = Velocity with { X = Velocity.X > 0 ? Velocity.X - 1 : Velocity.X + 1, Z = Velocity.Z > 0 ? Velocity.Z - 1 : Velocity.Z + 1 };
        Ship += Velocity;
        Velocity = Velocity with { Y = 0 };
    }

    private void UpdateCamera()
    {
        PreRotateCamera += Velocity;
        Camera = (PreRotateCamera - Ship).RotateY(-CameraDegrees) + Ship;
    }

    /// <summary>Where the boat is on the course, in pixels.</summary>
    public (int X, int Y) Position => (Ship.X >> 8, Ship.Z >> 8);

    // check_for_collisions: on a wall, the boat goes back the way it came and bounces off at half speed
    private void CheckForCollisions()
    {
        if (_isWall(Ship.X >> 8, Ship.Z >> 8))
        {
            var back = -Velocity;
            Ship += back;
            PreRotateCamera += back;
            Velocity = back.Times(128);
        }
    }

    // The clock (the original's update_laps without its laps, which a course with a finish doesn't have)
    private void UpdateLaps()
    {
        if (FramesLeft != 0)
        {
            FramesLeft--;
        }
        else
        {
            Velocity = Velocity with { X = 0, Z = 0 };
            IsOver = true;
            Flash = !Flash;
        }
    }
}
