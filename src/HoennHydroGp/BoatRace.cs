// The race itself, ported from Infinite Turbo Boat's example.c, math.h and lut.c (Stephan van den Heuvel and Casey Banner, Global
// Game Jam 2015, CC BY-NC-SA 3.0). The numbers and their fixed-point math are the original's. What changed: the original's L and R,
// which moved the camera for testing, are left out, and so are the engine sounds, because the game's own music owns the sound
// channels they used. So are the Mode 7 picture, since the course is drawn in 3D, and the clock and laps, since the race keeps its
// own (SharedRace.cs). Added: the water holds the boat sideways, steering has strengths, the turn eases with speed (a stopped boat
// comes round faster), B brakes, or drifts in a turn, and boosts and the turbo fire on a quick triple tap of the engine, a wall
// throws the boat back harder, and a Poké Ball's hit slows the boat or spins it out.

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

    // SIN_LUT and COS_LUT from lut.c, copied as they are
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
}

/// <summary>
/// One player's run on a course: the boat and the camera. <paramref name="isWall"/> answers whether a pixel of the course is a
/// wall; the course is Emerald's own map, 8 of the race's pixels to a block.
/// </summary>
internal sealed class BoatRace
{
    private readonly Func<int, int, bool> _isWall;

    public BoatRace(Func<int, int, bool> isWall) => _isWall = isWall;

    // How much of its sideways motion the water takes from the boat each frame, out of 256: in a turn, so that at full speed it goes where it
    // points a quarter of a second after it, and in a drift, which slides
    private const int Grip = 8, DriftGrip = 2;

    private const int ShipSpeed = 8;

    // Full speed, 1.5 pixels a frame in 8.8 fixed point (the speed the drag cap holds the boat to)
    private const int FullSpeed = 384;
    private int _turnFine;

    // How far the boat leans in a turn, in degrees
    private const int MostLean = 15;

    // Speed kept each frame while braking alone, out of 256; the most a full-strength drift takes off each frame; and the
    // frames a drift takes to reach full strength
    private const int BrakeDrag = 251, DriftDrag = 3, DriftBuild = 120;
    private int _driftFrames, _drift;

    // Keys, as REG_KEYINPUT has them
    public const ushort KeyA = 1, KeyB = 2, KeyRight = 16, KeyLeft = 32;

    // How hard KeyLeft or KeyRight steers, in eighths, in the top three bits; none of them set is all the way, as a key on a keyboard is
    private const int SteerShift = 13;
    public const int FullSteer = 8;

    /// <summary>The keys that steer, <paramref name="eighths"/> hard: to the left when negative.</summary>
    public static ushort Steer(int eighths) => eighths == 0 ? (ushort)0
        : (ushort)((eighths < 0 ? KeyLeft : KeyRight) | Math.Min(Math.Abs(eighths), FullSteer) % FullSteer << SteerShift);

    // The other way: eighths, to the left when negative
    private static int Steering(ushort keys)
    {
        int eighths = keys >> SteerShift is > 0 and var part ? part : FullSteer;
        return ((keys & KeyRight) != 0 ? eighths : 0) - ((keys & KeyLeft) != 0 ? eighths : 0);
    }

    // Braking in a turn. A stick a little off its middle doesn't make one, or it would keep the brake from stopping the boat
    private static bool IsDrift(ushort keys) => (keys & KeyB) != 0 && Math.Abs(Steering(keys)) >= LeastDrift;

    private const int LeastDrift = 2;

    /// <summary>All the keys <see cref="Steer"/> uses.</summary>
    public const ushort SteerKeys = KeyLeft | KeyRight | FullSteer - 1 << SteerShift;

    public Vec Camera, PreRotateCamera, Ship, Velocity;
    public int CameraDegrees, AngleOffset;
    public bool EngineOn;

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

    /// <summary>Starts a small boost that uses none of those held, as a landing off a ramp does. A turbo that is running goes on.</summary>
    public void BoostFree()
    {
        if (Turbo && BoostFrames > 0) return;
        (BoostFrames, Turbo, Fired) = (BoostLength, false, true);
    }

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

    /// <summary>How many values <see cref="Save"/> gives.</summary>
    public const int SavedSize = 29;

    /// <summary>
    /// Everything the boat's next frame depends on, for <see cref="Load"/>: a boat that loads it and gets the same keys goes the same
    /// way, on the same course.
    /// </summary>
    public int[] Save() =>
    [
        Camera.X, Camera.Y, Camera.Z, PreRotateCamera.X, PreRotateCamera.Y, PreRotateCamera.Z, Ship.X, Ship.Y, Ship.Z, Velocity.X, Velocity.Y, Velocity.Z,
        CameraDegrees, AngleOffset, EngineOn ? 1 : 0, _turnFine, _driftFrames, _drift, Boosts, BoostFrames, Turbo ? 1 : 0, _tapFrame, _taps, _lastKeys,
        Hits, SlowFrames, SpinFrames, SafeFrames, _sinceHit,
    ];

    /// <summary>Makes this boat the one that was saved.</summary>
    public void Load(ReadOnlySpan<int> saved)
    {
        (Camera, PreRotateCamera) = (new(saved[0], saved[1], saved[2]), new(saved[3], saved[4], saved[5]));
        (Ship, Velocity) = (new(saved[6], saved[7], saved[8]), new(saved[9], saved[10], saved[11]));
        (CameraDegrees, AngleOffset, EngineOn, _turnFine, _driftFrames, _drift) = (saved[12], saved[13], saved[14] != 0, saved[15], saved[16], saved[17]);
        (Boosts, BoostFrames, Turbo, _tapFrame, _taps, _lastKeys) = (saved[18], saved[19], saved[20] != 0, saved[21], saved[22], (ushort)saved[23]);
        (Hits, SlowFrames, SpinFrames, SafeFrames, _sinceHit) = (saved[24], saved[25], saved[26], saved[27], saved[28]);
        Fired = false;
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
        AngleOffset = 0;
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
        int steer = Steering(keys);
        _driftFrames = IsDrift(keys) ? Math.Min(_driftFrames + 1, DriftBuild) : 0;
        _drift = (256 - Fixed.Cos(_driftFrames * 180 / DriftBuild)) / 2;
        fine = fine * (256 + _drift) / 256;

        fine = fine * Math.Abs(steer) / FullSteer;
        int wanted = fine * Math.Sign(steer);
        _turnFine += wanted;
        int turn = _turnFine / 256;
        _turnFine -= turn * 256;
        if (wanted == 0)
        {
            _turnFine = 0;
        }

        // The lean comes a degree a frame, and goes three times as fast when the boat turns the other way
        int lean = MostLean * steer / FullSteer, step = lean * AngleOffset < 0 ? 3 : 1;
        AngleOffset += Math.Clamp(lean - AngleOffset, -step, step);

        CameraDegrees += turn;

        CameraDegrees = (CameraDegrees % 360 + 360) % 360;

        if (spinning) (Fired, _lastKeys) = (false, held);
        else Tapped(keys);
        UpdateShip(keys);
        UpdateCamera();
        CheckForCollisions();
    }

    private void UpdateShip(ushort keys)
    {
        var heading = new Vec(0, 0, -ShipSpeed).RotateY(-CameraDegrees);
        // The brake (not in the original) is for drifting. In a turn it keeps the engine going and costs almost no speed:
        // the boat comes round twice as fast (Step) while its momentum carries it on the old way, so it slides. Held on a
        // straight it cuts the engine and stops the boat in about a second.
        bool braking = (keys & KeyB) != 0, drifting = IsDrift(keys);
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

        Hold(drifting);
        Velocity = Velocity.Times(254);
        if (Velocity.SquaredLength > cap)
        {
            Velocity = Velocity.Times(250);
        }

        Velocity = Velocity with { X = Velocity.X > 0 ? Velocity.X - 1 : Velocity.X + 1, Z = Velocity.Z > 0 ? Velocity.Z - 1 : Velocity.Z + 1 };
        Ship += Velocity;
        Velocity = Velocity with { Y = 0 };
    }

    // The water holds the boat sideways (not in the original): a part of what goes across its heading is taken, and the speed is kept, so
    // that a turn changes where the boat goes and not how fast. A boat going backwards, as off a wall, only loses
    private void Hold(bool drifting)
    {
        int grip = drifting ? DriftGrip : Grip;
        var ahead = new Vec(0, 0, -256).RotateY(-CameraDegrees);
        int along = Fixed.Mul(Velocity.X, ahead.X) + Fixed.Mul(Velocity.Z, ahead.Z);
        double before = Math.Sqrt((double)Velocity.X * Velocity.X + (double)Velocity.Z * Velocity.Z);
        Velocity -= new Vec(Held(Velocity.X - Fixed.Mul(ahead.X, along), grip), 0, Held(Velocity.Z - Fixed.Mul(ahead.Z, along), grip));
        double after = Math.Sqrt((double)Velocity.X * Velocity.X + (double)Velocity.Z * Velocity.Z);
        if (along > 0 && after > 0)
        {
            Velocity = new Vec((int)Math.Round(Velocity.X * before / after), 0, (int)Math.Round(Velocity.Z * before / after));
        }
    }

    // One more than its part, which is nothing for a small slide
    private static int Held(int sideways, int grip) => sideways * grip / 256 + Math.Sign(sideways);

    private void UpdateCamera()
    {
        PreRotateCamera += Velocity;
        Camera = (PreRotateCamera - Ship).RotateY(-CameraDegrees) + Ship;
    }

    /// <summary>Where the boat is on the course, in pixels.</summary>
    public (int X, int Y) Position => (Ship.X >> 8, Ship.Z >> 8);

    /// <summary>Speed kept off a wall, out of 256. The original kept half.</summary>
    public const int Bounce = 168;

    // check_for_collisions: on a wall, the boat goes back the way it came and bounces off
    private void CheckForCollisions()
    {
        if (_isWall(Ship.X >> 8, Ship.Z >> 8))
        {
            var back = -Velocity;
            Ship += back;
            PreRotateCamera += back;
            Velocity = back.Times(Bounce);
        }
    }
}
