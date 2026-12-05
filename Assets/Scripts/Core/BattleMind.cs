using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    // One thing an enemy could do this turn: go to a cell, and show a blow from there (or none).
    public sealed class EnemyOption
    {
        public Cell Cell;
        public Intent Intent;   // null: only moves
        public Unit Victim;
        public int Risk;        // the damage the player could deal it there
        public int Cost;        // points
        public bool Kills, Back;   // Back: keeps away from the player's blows
    }

    // How the enemies think. By themselves they weigh blows against danger, fight together, don't shoot their own and don't
    // walk one by one into the player's reach. A mind above them (Claude, see LichMind) may choose for each from its options.
    public sealed partial class Battle
    {
        Dictionary<int, EnemyOption> orders;
        HashSet<int> obeyed = new();   // who has done what it was told this turn
        bool planning;   // only weighing: the points aren't counted
        Dictionary<Cell, List<(int id, int damage, bool afterMove)>> threats = new();

        // ---- what the player could hit next turn, at once or after one move

        void MapThreats()
        {
            threats = new();
            foreach (var p in Alive(Side.Player).Where(p => p.Exhausted <= 1 && p.Kind != Kind.King))
            {
                var home = p.Cell;
                int damage = p.Kind == Kind.Bishop ? p.Def.Damage : AttackDamage(p, home);
                var now = new HashSet<Cell>(AttackZone(p));
                var later = new HashSet<Cell>();
                foreach (var c in MoveOptions(p)) { p.Cell = c; foreach (var z in AttackZone(p)) later.Add(z); p.Cell = home; }
                foreach (var c in now) Add(c, (p.Id, damage, false));
                foreach (var c in later) if (!now.Contains(c)) Add(c, (p.Id, damage, true));
            }
            void Add(Cell c, (int, int, bool) t) { if (!threats.TryGetValue(c, out var l)) threats[c] = l = new(); l.Add(t); }
        }

        // The two hardest blows that could land there: that's about what five action points buy.
        int Danger(Cell c) => threats.TryGetValue(c, out var l) ? l.OrderByDescending(t => t.damage).Take(2).Sum(t => t.damage) : 0;

        double Risk(Unit u, Cell c)
        {
            double risk = InAllyFire(u, c) ? 16 : 0;
            if (stance.Spread > 0) risk += stance.Spread * Around(c).Count(x => At(x) is { Side: Side.Enemy } e && e != u);   // one blast, one ricochet: not all of them
            int d = Danger(c);
            if (d == 0) return risk;
            double care = u.Kind switch { Kind.Archer or Kind.Mage or Kind.Necromancer or Kind.Warden => 0.4, Kind.Captain or Kind.Queen => 0.15, _ => 0.2 };
            if (MindLevel == Mind.Apprentice || Alive(Side.Enemy).Count() <= 2 || Turn > 10) care *= 0.3;   // the last ones, a long fight, a pupil: nothing to wait for
            return risk + stance.Care * care * (Math.Min(d, u.Hp) + (d >= u.Hp ? 6 : 0));
        }

        // Where another enemy's shown blow will land: standing there gets you hit by your own.
        bool InAllyFire(Unit u, Cell c) => Alive(Side.Enemy).Any(e => e != u && e.Intents.Any(i => ShownCells(e, i).Contains(c)));

        // Standing on a relic keeps a pawn from it.
        double Guards(Cell c) => relics.ContainsKey(c) && Alive(Side.Player).Any(p => p.Kind == Kind.Pawn && p.Cell.Distance(c) <= 6) ? 1.5 : 0;

        // How many of the player's figures this enemy would have under its blow from that cell: two at once is a fork.
        int Threatened(Unit u, Cell c)
        {
            var home = u.Cell;
            u.Cell = c;
            int n = Blows(u).SelectMany(i => HitCells(u, i)).Select(At).Where(t => t is { Side: Side.Player, Cloaked: false } && t.Kind != Kind.King).Distinct().Count();
            u.Cell = home;
            return n;
        }

        // ---- how good a blow is

        double Worth(Unit u, Unit t, Intent i)
        {
            if (t.Kind == Kind.King) return 14;
            double w = Math.Min(i.Damage, t.Hp) + (t.Hp <= i.Damage ? 5 : 0) + (t.Thorns ? -8 : 0);
            if (t.Guard) w -= 2;
            w += 2.0 * (t.MaxHp - t.Hp) / t.MaxHp;                              // the wounded first
            if (t.Hp > i.Damage && t.Hp <= 2 * i.Damage) w += 2;                // a friend may finish it
            if (t.Kind == Kind.Pawn && relics.Keys.Any(r => r.Distance(t.Cell) <= 3)) w += 3;   // about to inherit
            return w;
        }

        // ---- the team's blow

        // The figure worth most that some of these can finish this turn with the points they have, and who strikes (the
        // weaker blows first, the finisher last). Each one's best blow at it from any cell it can reach.
        public (Unit target, List<Unit> who) Focus(List<Unit> left)
        {
            Unit best = null;
            List<Unit> bestWho = null;
            double bestValue = 0;
            foreach (var t in Alive(Side.Player).Where(t => !t.Cloaked && t.Kind != Kind.King && !t.Thorns))
            {
                var offers = new List<(Unit u, int damage, int cost)>();
                foreach (var u in left.Where(u => u.Alive && u.Def.Damage > 0 && !u.Attacked && u.Intents.Count == 0 && Taunter(u) == null))
                {
                    var p = Plans(u).Where(x => x.foes.Contains(t) && !AimsAtKing(u, x.intent)).OrderByDescending(x => x.intent.Damage).ThenBy(x => x.steps).FirstOrDefault();
                    if (p.intent != null) offers.Add((u, p.intent.Damage + u.OrderBonus + u.TurnBonus, WalkCost(u, p.cell) + Defs.AttackCost));
                }
                int sum = 0, points = EnemyAp;
                var who = new List<Unit>();
                foreach (var o in offers.OrderByDescending(o => o.damage).ThenBy(o => o.cost))
                {
                    if (sum >= t.Hp || o.cost > points) continue;
                    sum += t.Guard ? (o.damage + 1) / 2 : o.damage;
                    points -= o.cost;
                    who.Add(o.u);
                }
                if (sum < t.Hp) continue;
                double value = t.MaxHp + t.Def.Damage * 1.5 - (EnemyAp - points) * 0.5 + (relics.Keys.Any(r => r.Distance(t.Cell) <= 3) && t.Kind == Kind.Pawn ? 4 : 0);
                if (value > bestValue) { bestValue = value; best = t; bestWho = who; }
            }
            if (best == null) return (null, null);
            bestWho.Reverse();   // the weaker blows first, the finisher last
            return (best, bestWho);
        }

        // For the mind above: who can be finished now, and by whom.
        public List<string> KillPlans()
        {
            kingOpen = Turn - kingAimed >= 2;
            MapThreats();
            planning = false;
            var left = Alive(Side.Enemy).Where(u => u.Stunned == 0).ToList();
            var plans = new List<string>();
            var (t, who) = Focus(left);
            if (t != null) plans.Add(t.Def.Name + " " + t.Cell + " (здоровье " + t.Hp + "): добьют враги " + string.Join(", ", who.Select(u => u.Id)) + ", поставь их приказы первыми");
            return plans;
        }

        // ---- the mating net

        // A lone check is easy to step out of. With the king in check, the others shut his ways out: each shows a blow on a
        // free cell he could flee to (it lands after the player's turn on whoever stands there), the one shutting most first.
        void Net(List<Unit> left)
        {
            if (MindLevel == Mind.Apprentice) return;   // a pupil checks, but doesn't mate
            var king = King;
            if (king == null || !king.Alive || !Check) return;
            var shut = new HashSet<Cell>(Alive(Side.Enemy).SelectMany(e => e.Intents.SelectMany(i => ShownCells(e, i))));
            var ways = Around(king.Cell).Where(c => Board.CanStep(king.Cell, c) && Free(c) && !shut.Contains(c)).ToList();
            bool netted = false;
            while (ways.Count > 0 && EnemyAp >= Defs.AttackCost)
            {
                (Unit u, Cell cell, Intent i, int n, int cost) best = default;
                foreach (var u in left.Where(u => u.Alive && !u.Attacked && u.Intents.Count == 0 && u.Def.Damage > 0 && u.Kind != Kind.Mage && Taunter(u) == null))
                {
                    var home = u.Cell;
                    foreach (var cell in EnemyCells(u))
                    {
                        int cost = WalkCost(u, cell) + Defs.AttackCost;
                        if (EnemyAp < cost) continue;
                        u.Cell = cell;
                        foreach (var i in Blows(u))
                        {
                            var cells = ShownCells(u, i);
                            if (cells.Contains(king.Cell) || cells.Any(c => At(c) is { Side: Side.Enemy })) continue;
                            int n = cells.Count(ways.Contains);
                            if (n > best.n || n == best.n && n > 0 && cost < best.cost) best = (u, cell, i, n, cost);
                        }
                        u.Cell = home;
                    }
                }
                if (best.n == 0) break;
                left.Remove(best.u);
                Walk(best.u, best.cell);
                Pay(Defs.AttackCost);
                best.u.Attacked = true;
                Show(best.u, best.i);
                foreach (var c in ShownCells(best.u, best.i)) ways.Remove(c);
                netted = true;
            }
            if (netted) Lich(ways.Count == 0 ? "Все двери закрыты, Герцог. Я проверил." : "Туда не ступай. Там уже стою я.");
        }

        // ---- where to go with nobody to hit

        // Nearer to the prey, but not alone into the player's reach: out of it, the first turns are spent gathering.
        Cell? StepTo(Unit u)
        {
            var steps = StepsFrom(u.Cell);
            var prey = Alive(Side.Player).Where(p => !p.Cloaked)
                .OrderBy(p => (steps.TryGetValue(p.Cell, out int s) ? s : 999) + p.Hp / 6.0 - (p.Kind == Kind.King ? 2 : 0)).FirstOrDefault();
            if (prey == null) return null;
            var way = StepsFrom(prey.Cell);
            bool bold = u.Idle >= 2;   // two turns standing: it comes on, danger or not (the player saw them "stuck")
            bool gather = !bold && stance.Gather && Turn <= 5 && !Defs.Boss(u.Kind) && Alive(Side.Enemy).Count(e => e.Def.Damage > 0) > 1;   // not one by one into the player's reach
            double Cost(Cell c)
            {
                double cost = way.TryGetValue(c, out int s) ? s : 999;
                if (bold) return cost;
                cost += Risk(u, c) * (gather ? 1.2 : 0.5) - Guards(c);
                if (gather && Danger(c) >= u.Hp) cost += 4;
                if (MindLevel != Mind.Apprentice && Danger(c) >= u.Hp) cost += 5;   // no walking up to die without a blow (the bot: the knight's hall 30% -> 23%)
                if (MindLevel == Mind.Grandmaster && Threatened(u, c) >= 2) cost -= 2.5;   // a fork for next turn
                return cost;
            }
            return EnemyCells(u).OrderBy(Cost).ThenBy(c => c.Distance(u.Cell)).Cast<Cell?>().FirstOrDefault();
        }

        // ---- the mind above

        // The best things this enemy could do now, from which a mind above may choose. The first is what it would do by itself.
        public List<EnemyOption> Options(Unit u, int max)
        {
            var list = new List<EnemyOption>();
            if (!u.Alive || u.Stunned > 0 || u.Def.Damage <= 0) return list;
            kingOpen = Turn - kingAimed >= 2;
            MapThreats();
            planning = true;   // the points come when they move
            foreach (var p in Plans(u).OrderByDescending(p => p.score))
            {
                if (list.Count >= max) break;
                if (list.Count(o => o.Victim == p.victim) >= 2) continue;   // different choices, not one blow from ten cells
                list.Add(Option(u, p.cell, p.intent, p.victim));
            }
            planning = false;
            if (Speed(u) > 0 && StepTo(u) is { } to) list.Add(Option(u, to, null, null));
            var back = EnemyCells(u).Where(c => !InAllyFire(u, c)).OrderBy(Danger).ThenBy(c => c.Distance(u.Cell)).Cast<Cell?>().FirstOrDefault();
            if (back != null && list.All(o => o.Intent != null || !o.Cell.Equals(back.Value)))
            {
                var away = Option(u, back.Value, null, null);
                away.Back = true;
                list.Add(away);
            }
            return list;
        }

        EnemyOption Option(Unit u, Cell c, Intent i, Unit victim) => new()
        {
            Cell = c, Intent = i, Victim = victim, Risk = Danger(c), Cost = WalkCost(u, c) + (i != null ? Defs.AttackCost : 0),
            Kills = i != null && victim != null && victim.Hp <= i.Damage,
        };

        // Does as told, if it is still possible after the others have moved; false: think for yourself.
        bool Obey(Unit u)
        {
            if (orders == null || Taunter(u) != null || !orders.TryGetValue(u.Id, out var o) || !obeyed.Add(u.Id)) return false;
            if (!o.Cell.Equals(u.Cell) && !EnemyCells(u).Contains(o.Cell)) return false;
            if (EnemyAp < WalkCost(u, o.Cell) + (o.Intent != null ? Defs.AttackCost : 0)) return false;
            if (o.Intent == null) { Walk(u, o.Cell); return true; }
            var home = u.Cell;
            u.Cell = o.Cell;
            var i = new Intent(o.Intent.Type, o.Intent.Target, u.Def.Damage, o.Intent.Dx, o.Intent.Dy, o.Intent.Range, u.Kind == Kind.Queen && queenRicochet);
            var hit = HitCells(u, i).Select(At).Where(t => t != null && t != u).ToList();
            int aimed = Alive(Side.Enemy).Count(e => e != u && e.Intents.Any(x => King != null && HitCells(e, x).Contains(King.Cell)));
            bool fine = hit.Any(t => t.Side == Side.Player && !t.Cloaked) && (!hit.Contains(King) || kingOpen && aimed < KingTargetsMax);
            u.Cell = home;
            if (!fine) return false;
            Walk(u, o.Cell);
            Strike(u, i);
            return true;
        }
    }
}
