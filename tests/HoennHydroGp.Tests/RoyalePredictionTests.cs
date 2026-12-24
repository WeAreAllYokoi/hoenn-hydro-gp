using EmeraldExpansion.Mods.WaterRace;
using Xunit;

namespace HoennHydroGp.Tests;

/// <summary>A rider's own PC, a delay away from the server's round.</summary>
public class RoyalePredictionTests
{
    private static readonly RoyaleCourse Course = new(Courses.Built.Walls, Courses.Read("course-maps.json"), Courses.Read("ramps.json"));
    private static readonly OpenSea Sea = new(Courses.Built.Walls, Courses.Read("course-maps.json"));
    private static readonly IReadOnlyList<Ramp> Ramps = Ramp.Read(Courses.Read("ramps.json"), Courses.Built.Walls);

    // A round trip of 100 ms: three frames there and three back
    private const int There = 3, Back = 3;

    [Fact]
    public void TheBoatIsWhereTheServerWillPutItUnlessSomeoneHitsIt()
    {
        var moves = new Dictionary<string, List<double>> { ["open"] = [], ["jump"] = [], ["ram"] = [], ["slowed"] = [], ["dive"] = [] };
        for (int seed = 0; seed < 12; seed++)
        {
            Play(seed, moves);
        }

        // Each on its own: most frames are open water, and would hide a ram or a jump that went wrong
        foreach (var (doing, moved) in moves)
        {
            moved.Sort();
            Assert.True(moved.Count >= 100, $"{doing}: {moved.Count} frames");
            // Whoever a ram is at may dive or go out, which the rammer's PC can't know yet
            int part = doing == "ram" ? 95 : 99;
            double most = moved[moved.Count * part / 100];
            Assert.True(most < 0.5, $"{doing}: {most:0.00} px at the {part}th of {moved.Count}, {moved[^1]:0.00} at most");
        }

        // Nobody else has a hand in a jump
        Assert.True(moves["jump"][^1] < 0.1, $"a jump moved {moves["jump"][^1]:0.00} px");
    }

    // A boat heading for a ramp whose foot it reaches in about 8 frames, and is on for longer than that
    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(300, 0, false)]
    [InlineData(12, 0, true)]
    [InlineData(0, 60, false)]
    public void ARampIsTakenOnlyWhileItIsUpAndTheRiderIsNotUnderWater(int sunkFrames, int divingFrames, bool isTaken)
    {
        var ramp = new Ramp(1000, 1000, 0, 100);
        var boat = new BoatRace((_, _) => false) { Ship = new Vec(1000 << 8, 0, 1016 << 8), Velocity = new Vec(0, 0, -2 << 8), CameraDegrees = 0 };
        var me = new RoyalePrediction((_, _) => false, [ramp]);
        me.Correct(new RoyaleFrame(RacePhase.Racing, 100, 0, 0, default, default, [new RiderNow(false, 0, 1000, 1016)], [], sunkFrames > 0 ? [(0, sunkFrames)] : []),
            new RiderOwn(0, 100, 0, 0, 0, divingFrames, 0, -1, 0, null, boat.Save()), isOut: false);
        bool hasJumped = false;
        for (uint frame = 1; frame <= 30; frame++)
        {
            me.Step(BoatRace.KeyA, frame);
            hasJumped |= me.Rider.Jump is not null;
        }

        Assert.Equal(isTaken, hasJumped);
    }

    private static void Play(int seed, Dictionary<string, List<double>> moves)
    {
        var round = Course.Round(new RoyaleSettings { CountdownFrames = 30, StartElectrodes = 1, StartDives = 2, StartBoosts = 2, StartBalls = 1 }, seed);
        var game = new RoyaleGame(round, 8, RoyaleCourse.Area);
        var pilots = Enumerable.Range(0, 8).Select(i => new RoyalePilot(seed * 10 + i)).ToArray();
        var me = new RoyalePrediction(Sea.IsWall, Ramps);
        var counted = new RoyaleControls[8];
        var sent = new Queue<RoyaleControls>(Enumerable.Repeat(default(RoyaleControls), There));
        var answers = new Queue<RoyaleShot?>(Enumerable.Repeat<RoyaleShot?>(null, Back));
        int quiet = 0;
        for (uint frame = 1; !game.IsOver && !round.Riders[0].IsOut && frame < 4000; frame++)
        {
            var controls = new RoyaleControls[8];
            for (int i = 0; i < 8; i++)
            {
                ushort keys = round.Riders[i].IsOut ? (ushort)0 : pilots[i].Keys(round, round.Riders[i]);
                counted[i] = new RoyaleControls((ushort)(keys & 0xFF), counted[i].Rams + On(keys, Royale.KeyRam), counted[i].Dives + On(keys, Royale.KeyDive),
                    counted[i].Throws + On(keys, Royale.KeyThrow), counted[i].Electrodes + On(keys, Royale.KeyElectrode), counted[i].Boosts + On(keys, BoatRace.KeyBoost), frame);
                controls[i] = counted[i];
            }

            // The PC drives at once. The server gets the same controls a little later
            ushort mine = (ushort)(counted[0].Held | (sent.Count > 0 && counted[0].Boosts > sent.Last().Boosts ? BoatRace.KeyBoost : 0));
            sent.Enqueue(counted[0]);
            controls[0] = sent.Dequeue();
            me.Step(mine, frame);

            int hitBy = round.Riders[0].LastHitFrame;
            bool rammed = round.Riders[0].IsRamming;
            game.Step(controls);
            // Quiet: since then nobody has touched them, and they haven't begun a ram, for a round trip and a bit
            bool isHit = round.Riders[0].LastHitFrame != hitBy || round.Riders[0].HitFrames <= 1 || round.Riders[0].IsRamming != rammed;
            quiet = isHit ? 0 : quiet + 1;
            answers.Enqueue(game.Snapshot(controls, isWaiting: false));
            if (answers.Dequeue() is not { } shot)
            {
                continue;
            }

            var (read, own, _, _) = RoyaleFrame.Unpack(shot.For(0, LeaveQuestion.None));
            bool wasRacing = me.IsRacing;
            var (x, y) = me.Correct(read, own, read.Riders[0].IsOut);
            if (wasRacing && me.IsRacing && quiet > There + Back + 2)
            {
                string doing = own.Jump is not null ? "jump" : own.RammingFrames > 0 ? "ram" : own.SlowFrames > 0 ? "slowed" : own.DivingFrames > 0 ? "dive" : "open";
                moves[doing].Add(Math.Sqrt(x * x + y * y));
            }
        }
    }

    private static int On(ushort keys, ushort key) => (keys & key) != 0 ? 1 : 0;
}
