// A player's own boat on their PC, driven ahead of the server's answers. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Runs a player's own boat at once on what they press, with the server's own rules. Every frame the server sends is a round trip
/// old, so the boat is set to it and the frames the server hadn't seen yet are run again. Everything but the driving, such as hits
/// and boosts earned, comes only from the server.
/// </summary>
/// <param name="isWall">The course's walls (<see cref="BoatRace"/>).</param>
/// <param name="diveDrag">Speed a diver keeps each frame, out of 256 (<see cref="ItemRules.DiveDrag"/>).</param>
internal sealed class RacePrediction(Func<int, int, bool> isWall, int diveDrag)
{
    // Frames of controls kept: more than any delay a race can be played with
    private const int Kept = 240;

    // The server now and then uses two of the PC's frames in one of its own, or one twice. The usual difference between its clock and the
    // PC's says which frame an answer is for, or the boat would jump a frame back and forth
    private const int Usual = 31;

    private readonly Queue<(int Frame, uint Number, ushort Keys)> _frames = new();
    private readonly Queue<int> _ahead = new();
    private int _frame;
    private int _diving;

    /// <summary>The server's last answer with the player's later frames run on it, which is what they see.</summary>
    public BoatRace Boat { get; } = new(isWall);

    /// <summary>Whether the race is on, so that the boat may move.</summary>
    public bool IsRacing { get; private set; }

    /// <summary>One frame, with the keys held and the number of the controls they went to the server in.</summary>
    public void Step(ushort keys, uint number)
    {
        _frames.Enqueue((++_frame, number, keys));
        if (_frames.Count > Kept)
        {
            _frames.Dequeue();
        }

        if (IsRacing)
        {
            Run(keys);
        }
    }

    /// <summary>
    /// Sets the boat right by a frame from the server. Returns how far that moved it, in pixels, for the view to ease out.
    /// </summary>
    public (float X, float Y) Correct(RaceFrame frame, RacerOwn own, bool isOut)
    {
        var before = Boat.Ship;
        bool wasRacing = IsRacing;
        IsRacing = frame.Phase == RacePhase.Racing && !isOut;
        Boat.Load(own.Boat);
        _diving = own.DivingFrames;
        int seen = _frames.LastOrDefault(sent => sent.Number <= own.ControlsNumber).Frame;
        if (!IsRacing)
        {
            _ahead.Clear();
        }
        else if (seen > 0)
        {
            _ahead.Enqueue(seen - frame.Clock);
            if (_ahead.Count > Usual)
            {
                _ahead.Dequeue();
            }

            seen = frame.Clock + _ahead.Order().ElementAt(_ahead.Count / 2);
            foreach (var (at, _, keys) in _frames)
            {
                if (at > seen)
                {
                    Run(keys);
                }
            }
        }

        return wasRacing ? ((Boat.Ship.X - before.X) / 256f, (Boat.Ship.Z - before.Z) / 256f) : default;
    }

    private void Run(ushort keys)
    {
        Boat.Step(keys);
        if (_diving > 0)
        {
            _diving--;
            Boat.Velocity = Boat.Velocity.Times(diveDrag);
        }
    }
}
