using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    public enum Phase { Player, Master, Over }

    // One room's fight: the player's heroes act (2 actions each), then the Master's monsters. Prep numbers, tuned at the jam.
    public class Match
    {
        public const int MoveRange = 4, HitTarget = 8, Damage = 2;

        readonly Grid grid;
        readonly Dice dice;
        readonly List<Unit> units;
        public Phase Phase { get; private set; } = Phase.Player;
        public IReadOnlyList<Unit> Units => units;
        public Grid Grid => grid;
        public event Action<Unit, Roll> Attacked; // the target and the throw

        public Match(Grid grid, IEnumerable<Unit> units, Dice dice)
        {
            this.grid = grid; this.dice = dice; this.units = units.ToList();
        }

        public Unit At(Cell c) => units.FirstOrDefault(u => u.Alive && u.Cell.Equals(c));
        bool Occupied(Cell c) => At(c) != null;
        bool CanAct(Unit u) => Phase == Phase.Player && u.Team == Team.Heroes && u.Alive && u.ActionsLeft > 0;

        public IReadOnlyCollection<Cell> MoveOptions(Unit u) =>
            CanAct(u) ? grid.Reach(u.Cell, MoveRange, Occupied) : Array.Empty<Cell>();

        public bool TryMove(Unit u, Cell to)
        {
            if (!MoveOptions(u).Contains(to)) return false;
            u.Cell = to;
            u.ActionsLeft--;
            return true;
        }

        public bool TryAttack(Unit u, Unit target, out Roll roll)
        {
            roll = default;
            if (!CanAct(u) || target == null || !target.Alive || target.Team == u.Team || u.Cell.Distance(target.Cell) != 1) return false;
            roll = Strike(target);
            u.ActionsLeft--;
            return true;
        }

        Roll Strike(Unit target)
        {
            var roll = dice.D20();
            if (roll.Beats(HitTarget)) target.Hp = Math.Max(0, target.Hp - Damage);
            Attacked?.Invoke(target, roll);
            return roll;
        }

        public void EndPlayerTurn()
        {
            if (Phase == Phase.Player) Phase = Phase.Master;
        }

        // Each living monster hits an adjacent hero, or else takes one step toward the nearest one.
        public void RunMasterTurn()
        {
            if (Phase != Phase.Master) return;
            foreach (var foe in units.Where(u => u.Alive && u.Team == Team.Master).ToList())
            {
                var heroes = units.Where(u => u.Alive && u.Team == Team.Heroes).ToList();
                if (heroes.Count == 0) break;
                var adjacent = heroes.FirstOrDefault(h => h.Cell.Distance(foe.Cell) == 1);
                if (adjacent != null) { Strike(adjacent); continue; }
                var path = heroes.Select(h => grid.Path(foe.Cell, h.Cell, Occupied)).Where(p => p.Count > 0)
                    .OrderBy(p => p.Count).FirstOrDefault();
                if (path != null && path.Count > 1) foe.Cell = path[0];
            }
            if (!units.Any(u => u.Alive && u.Team == Team.Heroes)) { Phase = Phase.Over; return; }
            foreach (var h in units.Where(u => u.Team == Team.Heroes)) h.ActionsLeft = Unit.Actions;
            Phase = Phase.Player;
        }
    }
}
