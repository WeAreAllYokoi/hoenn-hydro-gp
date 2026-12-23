// The way over the water, ramps included, for the battle royale's stand-in riders. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

/// <summary>The shortest way to one place from anywhere round it, by water and over a round's ramps, in blocks.</summary>
internal sealed class SeaRoutes
{
    // How far from the place the ways are known, in blocks, and what a ramp costs for each block it crosses: it is faster than the water
    private const int Reach = 130, Size = Reach * 2 + 1;
    private const float RampCost = 0.6f;

    private readonly float[] _way = new float[Size * Size];
    private readonly int[] _ramp = new int[Size * Size];
    private readonly int _left, _top;

    public SeaRoutes(Func<int, int, bool> isWall, IReadOnlyList<Ramp> ramps, float x, float y)
    {
        (_left, _top) = ((int)MathF.Floor(x / 8) - Reach, (int)MathF.Floor(y / 8) - Reach);
        Array.Fill(_way, float.PositiveInfinity);
        Array.Fill(_ramp, -1);
        // Ramps by the cell they land in, since the ways are found from the place back
        var landings = ramps.Index().ToLookup(r => Cell(r.Item.At(r.Item.Length + 8, 0)),
            r => (r.Index, Foot: Cell(r.Item.At(-8, 0)), Cost: r.Item.Length / 8 * RampCost));
        var next = new PriorityQueue<int, float>();
        void Come(int cell, float way, int ramp)
        {
            if (way >= _way[cell]) return;
            (_way[cell], _ramp[cell]) = (way, ramp);
            next.Enqueue(cell, way);
        }

        Come(Cell((x, y)), 0, -1);
        while (next.TryDequeue(out int cell, out float way))
        {
            if (way > _way[cell]) continue;
            int column = cell % Size, row = cell / Size;
            foreach (var (index, foot, cost) in landings[cell]) if (foot >= 0) Come(foot, way + cost, index);
            for (int side = 0; side < 8; side++)
            {
                var (dx, dy) = Step(side);
                if (column + dx is < 1 or >= Size - 1 || row + dy is < 1 or >= Size - 1) continue;
                // A little water to each side, so that a boat doesn't scrape along the land
                int bx = (_left + column + dx) * 8 + 4, by = (_top + row + dy) * 8 + 4;
                if (isWall(bx, by)) continue;
                bool isTight = isWall(bx - 8, by) || isWall(bx + 8, by) || isWall(bx, by - 8) || isWall(bx, by + 8);
                Come(cell + dx + dy * Size, way + (dx != 0 && dy != 0 ? 1.41f : 1) * (isTight ? 3 : 1), -1);
            }
        }
    }

    /// <summary>Where to head for from here: some blocks on along the way, or up a ramp (its number, else -1). None where no way is known.</summary>
    public (float X, float Y, int Ramp)? From(float x, float y, IReadOnlyList<Ramp> ramps)
    {
        int cell = Cell((x, y));
        if (cell < 0 || float.IsInfinity(_way[cell])) return null;
        for (int on = 0; on < 6; on++)
        {
            if (_ramp[cell] is >= 0 and var index)
            {
                // Line up with it first, then up it
                var (along, across) = ramps[index].Of(x, y);
                var at = ramps[index].At(MathF.Abs(across) > 12 && along > -24 && along < 0 ? -30 : 16, 0);
                return (at.X, at.Y, index);
            }

            int best = Enumerable.Range(0, 8).Select(side => cell + Step(side).X + Step(side).Y * Size)
                .Where(c => c >= 0 && c < _way.Length).MinBy(c => _way[c]);
            if (_way[best] >= _way[cell]) break;
            cell = best;
        }

        return ((_left + cell % Size) * 8 + 4, (_top + cell / Size) * 8 + 4, -1);
    }

    private static (int X, int Y) Step(int side) => side switch
    {
        0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), 3 => (0, -1), 4 => (1, 1), 5 => (1, -1), 6 => (-1, 1), _ => (-1, -1),
    };

    private int Cell((float X, float Y) at)
    {
        int column = (int)MathF.Floor(at.X / 8) - _left, row = (int)MathF.Floor(at.Y / 8) - _top;
        return column is < 1 or >= Size - 1 || row is < 1 or >= Size - 1 ? -1 : row * Size + column;
    }
}
