using System;
using System.Collections.Generic;

namespace Jam.Core
{
    public readonly struct Cell : IEquatable<Cell>
    {
        public readonly int X, Y;
        public Cell(int x, int y) { X = x; Y = y; }
        public bool Equals(Cell o) => X == o.X && Y == o.Y;
        public override bool Equals(object o) => o is Cell c && Equals(c);
        public override int GetHashCode() => X * 397 ^ Y;
        public int Distance(Cell o) => Math.Abs(X - o.X) + Math.Abs(Y - o.Y);
        public int Near(Cell o) => Math.Max(Math.Abs(X - o.X), Math.Abs(Y - o.Y));   // in king's moves
        public Cell Plus(int dx, int dy) => new Cell(X + dx, Y + dy);
        public override string ToString() => $"({X},{Y})";
    }

    // The dungeon map on the table: width x height cells, some walled off. Moves go to the 4 neighbours.
    public class Grid
    {
        public readonly int Width, Height;
        readonly HashSet<Cell> blocked = new();
        readonly HashSet<Cell> stairs = new();
        readonly Dictionary<Cell, int> levels = new();
        static readonly (int dx, int dy)[] Steps = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        public Grid(int width, int height) { Width = width; Height = height; }

        public bool InBounds(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < Width && c.Y < Height;
        public void Block(Cell c) => blocked.Add(c);
        public bool IsBlocked(Cell c) => blocked.Contains(c);
        // A chasm or a slime pool: nobody walks there, but shots and sight pass over it.
        readonly HashSet<Cell> holes = new();
        public void Hole(Cell c) { blocked.Add(c); holes.Add(c); }
        public bool IsHole(Cell c) => holes.Contains(c);
        public bool StopsSight(Cell c) => blocked.Contains(c) && !holes.Contains(c);
        public void SetLevel(Cell c, int level) => levels[c] = level;
        public int Level(Cell c) => levels.TryGetValue(c, out var l) ? l : 0;
        public void SetStair(Cell c) => stairs.Add(c);
        public bool IsStair(Cell c) => stairs.Contains(c);

        // Same floor level, or one level apart where the lower cell is a stair.
        bool Step(Cell a, Cell b)
        {
            int d = Level(b) - Level(a);
            return d == 0 || (d == 1 && IsStair(a)) || (d == -1 && IsStair(b));
        }

        // Can a figure step from a to the touching cell b: straight as above, diagonally only on one level.
        public bool CanStep(Cell a, Cell b)
        {
            if (!InBounds(b) || IsBlocked(b) || a.Near(b) != 1) return false;
            return a.Distance(b) == 1 ? Step(a, b) : Level(a) == Level(b);
        }

        public IEnumerable<Cell> Neighbours(Cell c)
        {
            foreach (var (dx, dy) in Steps)
            {
                var n = new Cell(c.X + dx, c.Y + dy);
                if (InBounds(n) && !IsBlocked(n) && Step(c, n)) yield return n;
            }
        }

        // Every cell within `steps` moves of `from`, not through walls or occupied cells; `from` itself excluded.
        public IReadOnlyCollection<Cell> Reach(Cell from, int steps, Func<Cell, bool> occupied)
        {
            var seen = new Dictionary<Cell, int> { [from] = 0 };
            var queue = new Queue<Cell>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                if (seen[c] == steps) continue;
                foreach (var n in Neighbours(c))
                {
                    if (seen.ContainsKey(n) || occupied(n)) continue;
                    seen[n] = seen[c] + 1;
                    queue.Enqueue(n);
                }
            }
            seen.Remove(from);
            return seen.Keys;
        }

        // Shortest path from `from` (excluded) to `to` (included); empty if there is none. `to` may be occupied (an attack target).
        public IReadOnlyList<Cell> Path(Cell from, Cell to, Func<Cell, bool> occupied)
        {
            var prev = new Dictionary<Cell, Cell>();
            var queue = new Queue<Cell>();
            queue.Enqueue(from);
            prev[from] = from;
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                if (c.Equals(to)) break;
                foreach (var n in Neighbours(c))
                {
                    if (prev.ContainsKey(n) || (occupied(n) && !n.Equals(to))) continue;
                    prev[n] = c;
                    queue.Enqueue(n);
                }
            }
            var path = new List<Cell>();
            if (!prev.ContainsKey(to) || from.Equals(to)) return path;
            for (var c = to; !c.Equals(from); c = prev[c]) path.Add(c);
            path.Reverse();
            return path;
        }
    }
}
