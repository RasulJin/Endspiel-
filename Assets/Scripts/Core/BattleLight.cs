using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    // What the screen asks about the field. Light is only for the eyes: the braziers light the floor, pillars and rooks cast
    // shadows, a figure looks white in the light and black in the shadow. No rule depends on it.
    public sealed partial class Battle
    {
        public const int LampRange = 5;
        public readonly List<Cell> Lamps = new();
        bool[] lit;
        string litFor;

        public void PlaceLamps() => Lamps.AddRange(plan.Lamps);

        // Worked out again only when a rook has moved.
        public bool IsWhite(Cell c)
        {
            if (Lamps.Count == 0) return true;
            if (!Board.InBounds(c)) return false;
            var key = string.Join(",", Units.Where(u => u.Alive && u.Kind == Kind.Rook).Select(u => u.Cell.ToString()));
            if (key != litFor) { lit = Shine(); litFor = key; }
            return lit[c.Y * Width + c.X];
        }

        bool[] Shine()
        {
            var map = new bool[Width * Height];
            var rooks = new HashSet<Cell>(Units.Where(u => u.Alive && u.Kind == Kind.Rook).Select(u => u.Cell));
            foreach (var l in Lamps)
                for (int y = Math.Max(0, l.Y - LampRange); y <= Math.Min(Height - 1, l.Y + LampRange); y++)
                for (int x = Math.Max(0, l.X - LampRange); x <= Math.Min(Width - 1, l.X + LampRange); x++)
                    if (!map[y * Width + x] && Reaches(l, new Cell(x, y), rooks)) map[y * Width + x] = true;
            return map;
        }

        bool Reaches(Cell lamp, Cell c, HashSet<Cell> rooks)
        {
            int dx = c.X - lamp.X, dy = c.Y - lamp.Y;
            if (dx * dx + dy * dy > LampRange * LampRange) return false;
            int n = Math.Max(Math.Abs(dx), Math.Abs(dy)) * 8;
            for (int i = 1; i < n; i++)
            {
                var p = new Cell((int)Math.Floor(lamp.X + dx * i / (double)n + 0.5), (int)Math.Floor(lamp.Y + dy * i / (double)n + 0.5));
                if (p.Equals(c) || p.Equals(lamp) || !Board.InBounds(p)) continue;
                if (rooks.Contains(p) || Board.IsBlocked(p) && !Lamps.Contains(p)) return false;
            }
            return true;
        }

        // Would the king stand under a blow there?
        public bool KingDies(Cell c)
        {
            var king = King;
            if (king == null || !king.Alive || king.Cloaked) return false;
            var home = king.Cell;
            king.Cell = c;
            bool dies = Check;
            king.Cell = home;
            return dies;
        }

        // Everything u could strike if an enemy stood there.
        public List<Cell> AttackZone(Unit u)
        {
            var list = new List<Cell>();
            if (u.Subdued) return Blows(u).SelectMany(i => ShownCells(u, i)).Distinct().ToList();
            void Line((int dx, int dy)[] dirs, bool ranged)
            {
                foreach (var (dx, dy) in dirs)
                {
                    var c = u.Cell;
                    for (int far = ranged ? Far : u.Def.Speed; far > 0; far--)
                    {
                        var n = c.Plus(dx, dy);
                        if (!Board.InBounds(n) || (ranged ? Board.StopsSight(n) : Board.IsBlocked(n) || !Board.CanStep(c, n))) break;
                        if (At(n) is { } t) { if (t.Side != u.Side) list.Add(n); break; }
                        list.Add(n);
                        c = n;
                    }
                }
            }
            void Touch((int dx, int dy)[] steps, bool step)
            {
                foreach (var (dx, dy) in steps)
                {
                    var n = u.Cell.Plus(dx, dy);
                    if (Board.InBounds(n) && !Board.IsBlocked(n) && (!step || Board.CanStep(u.Cell, n)) && At(n)?.Side != u.Side) list.Add(n);
                }
            }
            switch (u.Kind)
            {
                case Kind.Rook: Line(Straight, false); break;
                case Kind.Bishop: Line(Diagonal, true); break;
                case Kind.Knight: Touch(Jumps, false); break;
                case Kind.Pawn: Touch(Diagonal, true); break;
            }
            return list;
        }

        // Where an enemy could get to on its next move.
        public List<Cell> EnemyReach(Unit u) => u.Born == Side.Enemy && u.Stunned == 0 ? EnemyCells(u).Where(c => !c.Equals(u.Cell)).ToList() : new List<Cell>();

        // Where an enemy could get to in its whole turn, if it took all the points: they may move more than once.
        // left: how many points it must still have there.
        List<Cell> EnemyWalk(Unit u, int left)
        {
            var home = u.Cell;
            var seen = new HashSet<Cell> { home };
            var edge = new List<Cell> { home };
            for (int ap = EnemyApNext - left; edge.Count > 0 && ap >= MoveCost(u); ap -= MoveCost(u))
            {
                var next = new List<Cell>();
                foreach (var c in edge)
                {
                    u.Cell = c;
                    foreach (var n in EnemyCells(u)) if (seen.Add(n)) next.Add(n);
                    u.Cell = home;
                }
                edge = next;
            }
            return seen.ToList();
        }

        public List<Cell> EnemyReachAll(Unit u) => u.Born == Side.Enemy && u.Stunned == 0 && u.Def.Speed > 0 ? EnemyWalk(u, 0).Where(c => !c.Equals(u.Cell)).ToList() : new List<Cell>();

        // Every cell an enemy could strike in its turn: its blows aren't shown ahead.
        public HashSet<Cell> EnemyThreat(Unit u)
        {
            var zone = new HashSet<Cell>();
            if (u.Born != Side.Enemy || u.Stunned > 0 || u.Def.Damage <= 0 || EnemyApNext < Defs.AttackCost) return zone;
            var home = u.Cell;
            foreach (var c in EnemyWalk(u, Defs.AttackCost))
            {
                u.Cell = c;
                if (u.Kind == Kind.Mage)
                {
                    for (int dx = -MageRange; dx <= MageRange; dx++) for (int dy = -MageRange; dy <= MageRange; dy++)
                    {
                        var x = c.Plus(dx, dy);
                        if (!zone.Contains(x) && Board.InBounds(x) && !Board.IsBlocked(x) && Sees(c, x)) zone.Add(x);
                    }
                }
                else foreach (var i in Blows(u)) foreach (var x in ShownCells(u, i)) zone.Add(x);
                u.Cell = home;
            }
            zone.Remove(home);
            return zone;
        }
    }
}
