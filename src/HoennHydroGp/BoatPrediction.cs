// A player's own boat on their PC, driven ahead of the server's answers. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>
/// Runs a player's own boat at once on what they press, with the server's own rules. Every frame the server sends is a round trip
/// old, so the boat is set to it and the frames the server hadn't seen yet are run again.
/// </summary>
internal abstract class BoatPrediction
{
    // Frames of controls kept: more than any delay a round can be played with
    private const int Kept = 240;

    // The server now and then uses two of the PC's frames in one of its own, or one twice. The usual difference between its clock and the
    // PC's says which frame an answer is for, or the boat would jump a frame back and forth
    private const int Usual = 31;

    private readonly Queue<(int Frame, uint Number, ushort Keys)> _frames = new();
    private readonly Queue<int> _ahead = new();
    private int _frame;

    /// <summary>The server's last answer with the player's later frames run on it, which is what they see.</summary>
    public abstract BoatRace Boat { get; }

    /// <summary>Whether the round is on and the player still in it, so that the boat may move.</summary>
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

    /// <summary>Moves the boat on by a frame, as the server will.</summary>
    protected abstract void Run(ushort keys);

    /// <summary>
    /// Sets the boat to the server's with <paramref name="load"/> and runs the frames since again. <paramref name="clock"/> is the round's at that
    /// frame. Returns how far that moved the boat, in pixels, for the view to ease out.
    /// </summary>
    protected (float X, float Y) Correct(int clock, uint controlsNumber, bool isRacing, Action load)
    {
        var before = Boat.Ship;
        bool wasRacing = IsRacing;
        IsRacing = isRacing;
        load();
        int seen = _frames.LastOrDefault(sent => sent.Number <= controlsNumber).Frame;
        if (!IsRacing)
        {
            _ahead.Clear();
        }
        else if (seen > 0)
        {
            _ahead.Enqueue(seen - clock);
            if (_ahead.Count > Usual)
            {
                _ahead.Dequeue();
            }

            seen = clock + _ahead.Order().ElementAt(_ahead.Count / 2);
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
}
