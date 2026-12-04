using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    // What a location holds besides its floor and walls: where the squad starts, where the enemies stand, the braziers and the
    // enemies. Without a map (tests) it's a plain 8 x 8 field.
    public sealed class HallPlan
    {
        public readonly List<Cell> Lamps = new();
        public readonly List<(Kind kind, Cell cell)> Foes = new();
        public int StartX = 0, StartY = 0, StartWidth = 8;   // figures in row StartY, pawns in the row above

        public static HallPlan Plain(int hall)
        {
            var p = new HallPlan();
            foreach (var c in new[] { new Cell(-1, 1), new Cell(-1, 6), new Cell(8, 1), new Cell(8, 6) }) p.Lamps.Add(c);
            foreach (var (kind, x, y) in Run.Wave(hall)) p.Foes.Add((kind, new Cell(x, y)));
            return p;
        }

        public static HallPlan From(LevelMap map)
        {
            var p = new HallPlan { StartX = map.StartX, StartY = map.StartY, StartWidth = map.StartWidth };
            p.Foes.AddRange(map.Foes);
            for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                if (map.At(x, y) == 'F') p.Lamps.Add(new Cell(x, y));
            }
            return p;
        }
    }
}
