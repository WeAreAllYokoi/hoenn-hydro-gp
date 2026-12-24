// The race's test drive (development): the race a game server runs (SharedRace.cs) and the view a player's PC draws, as TestDrive.cs puts them
// together. COURSE_RACE=drive drives with the keyboard or a controller; pilot lets a stand-in drive.
//
// COURSE_RIVALS: stand-in racers (7). COURSE_SEED: another number, other items and stand-ins (5). COURSE_LIMIT: the race's seconds (240).
// COURSE_RING: every racer starts at this ring. COURSE_ASK=1: "Leave the RACE?" shows all the time.
// COURSE_RECORD=<file.csv> writes the boat's way every 10 frames, for rings_from_line.py.
using ADMG101.ModApi.Godot;
using ADMG101.ModApi.Views;
using EmeraldExpansion.Mods.WaterRace;
using EmeraldExpansion.Mods.WaterRace.View;
using Godot;

public partial class RaceDrive : TestDrive
{
    private sealed record Run(RaceCourse Course, SharedRace Race, List<RacePilot> Pilots);

    private Run? _run;
    private StreamWriter? _record;

    internal override (IViewScene View, byte[] Opening) Start()
    {
        if (_record is null && OS.GetEnvironment("COURSE_RECORD") is { Length: > 0 } record)
        {
            _record = new StreamWriter(record) { AutoFlush = true };
            _record.WriteLine("frame,x,z,heading");
        }

        var course = new RaceCourse(Files.Walls(), Files.Rings);
        int racers = 1 + Number("COURSE_RIVALS", 7), seed = Number("COURSE_SEED", 5);
        var race = new SharedRace(course, racers, Number("COURSE_LIMIT", 240) * SharedRace.FramesPerSecond, seed);
        var rings = course.Rings.Select(ring => (ring.X, ring.Y)).ToList();
        List<RacePilot> pilots = [.. Enumerable.Range(1, racers).Select(i => new RacePilot(rings, course.Walls.IsWall, seed + i))];
        if (Number("COURSE_RING", 0) is > 0 and var ring)
        {
            for (int i = 0; i < racers; i++)
            {
                race.SkipTo(i, Math.Max(0, ring - i / 3), i);
                pilots[i].SkipTo(Math.Max(0, ring - i / 3));
            }
        }

        _run = new Run(course, race, pilots);
        return (RaceView.Create(Files), new RaceOpening(0, [.. Enumerable.Range(0, racers).Select(i => Look with { Name = StandIns.Name(i) })]).Pack());
    }

    internal override byte[] Serve(ViewControls controls, uint number, bool isWaiting)
    {
        var (course, race, pilots) = _run ?? throw new InvalidOperationException("No race has begun.");
        if (!isWaiting)
        {
            var keys = new ushort[pilots.Count];
            for (int i = 0; i < keys.Length && !race.IsCountingDown; i++)
            {
                keys[i] = i == 0 && !IsPilot ? RaceControls.Keys(controls) : pilots[i].Keys(race.Items, race.Rider(i), race.Frame);
            }

            race.Step(keys);
            if (IsPilot)
            {
                Controls = StandIns.Controls(keys[0], (RaceItems.KeyThrow, ViewButtons.RightShoulder), (RaceItems.KeyDive, ViewButtons.LeftShoulder));
            }
        }

        if (_record is not null && !race.IsCountingDown && race.Frame % 10 == 0)
        {
            var ((x, y), walls) = (race.Rider(0).At, course.Walls);
            _record.WriteLine(FormattableString.Invariant($"{race.Frame},{walls.Left * 16 + x * 2:F1},{walls.Top * 16 + y * 2:F1},{race.Rider(0).Boat.CameraDegrees}"));
        }

        var frame = race.Snapshot();
        frame = isWaiting ? frame with { Phase = RacePhase.Waiting } : frame;
        var me = race.Rider(0);
        var asked = OS.GetEnvironment("COURSE_ASK") == "1" ? LeaveQuestion.Yes : LeaveQuestion.None;
        return [.. frame.Pack(), .. new RacerOwn(number, asked, me.Balls, me.Dives, me.DivingFrames, me.Boat.Save()).Pack()];
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        _record?.Dispose();
    }
}

/// <summary>The stand-ins' names, and the controls that a stand-in at the player's wheel holds.</summary>
internal static class StandIns
{
    private static readonly string[] s_names = ["ROWAN", "KAI", "RENA", "TOMAS", "LUCIA", "OREN", "JUNE", "PIA", "MIRA", "THEO", "NOVA", "FINN", "IRIS", "HUGO", "WREN", "ABEL"];

    private static ushort s_before;

    public static string Name(int i) => s_names[i % s_names.Length];

    /// <summary>The controls that give these keys, with <paramref name="buttons"/> besides the boat's own.</summary>
    public static ViewControls Controls(ushort keys, params (ushort Key, ViewButtons Button)[] buttons)
    {
        ViewButtons held = 0;
        var presses = new int[13];
        foreach (var (key, button) in ((ushort, ViewButtons)[])[(BoatRace.KeyA, ViewButtons.Bottom), (BoatRace.KeyB, ViewButtons.Left), .. buttons])
        {
            if ((keys & key) != 0)
            {
                held |= button;
                presses[System.Numerics.BitOperations.TrailingZeroCount((int)button)] = (s_before & key) == 0 ? 1 : 0;
            }
        }

        s_before = keys;
        return new ViewControls(held, presses, ((keys & BoatRace.KeyRight) != 0 ? 1 : (keys & BoatRace.KeyLeft) != 0 ? -1 : 0, 0), (0, 0), 0, (keys & BoatRace.KeyBoost) != 0 ? 1 : 0);
    }
}
