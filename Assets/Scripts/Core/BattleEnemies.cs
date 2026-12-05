using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    // The enemies: the shown blows at the king land, then everyone moves and strikes at once. Only a blow at the king is shown ahead.
    public sealed partial class Battle
    {
        public const int ArcherRange = 5, MageRange = 4, QueenRange = 5, MaxBrood = 3;
        public List<Ability> QueenMoves = new();   // what the player learned in the run; the Queen uses one a turn, then it rests
        bool rewound;
        int kingAimed = -9;      // the turn the king was last aimed at: he gets a rest between checks
        bool kingOpen;
        HashSet<int> checking = new();   // who had the king in check when the player ended the turn: nobody else may kill him

        // ---- what the shown blows would hit

        // The cells an intent would strike if it happened now.
        public List<Cell> HitCells(Unit u, Intent i)
        {
            switch (i.Type)
            {
                case IntentType.Strike: return u.Cell.Near(i.Target) == 1 && Board.CanStep(u.Cell, i.Target) ? new List<Cell> { i.Target } : new List<Cell>();
                case IntentType.Shot:
                    var t = FirstOnLine(u.Cell, i.Dx, i.Dy, i.Range);
                    return t != null ? new List<Cell> { t.Cell } : new List<Cell>();
                case IntentType.Blast: return Cells().Where(c => c.Distance(i.Target) <= i.Range && !Board.IsBlocked(c)).ToList();
                case IntentType.Ring: return Around(u.Cell).ToList();
                default: return new List<Cell>();
            }
        }

        // For the screen: the whole threatened area, a shot's empty line included.
        public List<Cell> ShownCells(Unit u, Intent i)
        {
            if (i.Type != IntentType.Shot) return HitCells(u, i);
            var list = new List<Cell>();
            var c = u.Cell;
            for (int k = 0; k < i.Range; k++)
            {
                c = c.Plus(i.Dx, i.Dy);
                if (!Board.InBounds(c) || Board.StopsSight(c)) break;
                list.Add(c);
                if (At(c) != null) break;
            }
            return list;
        }

        public bool WillAct(Unit u) => u.Alive && u.Side == Side.Enemy && u.Stunned == 0 && u.AggroBy < 0;

        // Who threatens the king now: the check.
        public List<Unit> Checkers()
        {
            var king = King;
            if (king == null || !king.Alive || king.Cloaked) return new List<Unit>();
            return Alive(Side.Enemy).Where(u => WillAct(u) && u.Intents.Any(i => HitCells(u, i).Contains(king.Cell))).ToList();
        }

        public bool Check => Checkers().Count > 0;

        // ---- the enemies' points: one pool for all of them, spent by the player's prices

        public const int AlarmEvery = 3, MaxAlarm = 3, BirthCost = 2, QueenRest = 1, QueenPerTurn = 2, Swallow = 8, ScytheRange = 2, ScytheDamage = 12;   // the Queen rests this many turns from an ability she has used
        // What they'll have to move with: in their turn the die has been thrown; before it, the most it could give.
        public int EnemyApNext => Phase != Phase.Player || !enemyGains ? EnemyAp : Math.Min(Defs.ApMax, EnemyAp + DiceMax);

        bool free;   // a taunted enemy's move and blow: the rook's aggro doesn't spend the enemies' points
        void Pay(int points)
        {
            if (points == 0 || free && points > 0) return;
            EnemyAp = Math.Max(0, Math.Min(Defs.ApMax, EnemyAp - points));
            Emit(Ev.EnemyAp, null, null, EnemyAp);
        }

        // Walks there if it isn't there already, and pays for the move.
        void Walk(Unit u, Cell to)
        {
            if (to.Equals(u.Cell)) return;
            Pay(MoveCost(u));
            if (u.FreeMoves > 0) u.FreeMoves--;
            MoveTo(u, to);
        }

        int WalkCost(Unit u, Cell to) => to.Equals(u.Cell) ? 0 : MoveCost(u);

        // ---- the enemy's turn

        bool EnemyPhase()
        {
            rewound = false;
            checking = new HashSet<int>(Checkers().Select(u => u.Id));
            foreach (var u in Alive(Side.Enemy)) { u.Cloaked = u.Thorns = u.Guard = false; }
            foreach (var u in Alive(Side.Enemy).ToList())
            {
                if (!u.Alive || u.Stunned > 0) continue;
                if (u.AggroBy < 0)   // a taunted one forgets what it showed
                    foreach (var i in u.Intents.ToList())
                    {
                        if (!u.Alive) break;
                        Execute(u, i);
                        if (Phase != Phase.Enemy) return false;
                    }
                u.Intents.Clear();
                if (Phase != Phase.Enemy) return false;
            }
            return true;
        }

        void Execute(Unit u, Intent i)
        {
            if (i.Type == IntentType.Birth)
            {
                var c = Around(u.Cell).Where(Free).OrderBy(x => x.Y).ThenBy(_ => Random.Next()).Cast<Cell?>().FirstOrDefault();
                if (c != null) { var s = Add(Side.Enemy, Kind.SmallSlime, c.Value); s.Called = true; Emit(Ev.Spawn, s, u); }
                return;
            }
            if (i.Type == IntentType.Raise)
            {
                int k = fallen.FindIndex(Free);
                if (k < 0) return;
                var s = Add(Side.Enemy, Kind.Swordsman, fallen[k], 4);
                s.Called = true;
                fallen.RemoveAt(k);
                Emit(Ev.Spawn, s, u);
                return;
            }
            var cells = HitCells(u, i);
            if (i.Type is IntentType.Blast or IntentType.Ring)
            {
                var e = Emit(Ev.Blast, u, null, i.Damage, "", cells.ToArray());
                e.To = i.Type == IntentType.Blast ? i.Target : u.Cell;
                bool spares = u.Kind == Kind.Queen && i.Type == IntentType.Blast && Level(Ability.Explosion) > 1;   // her explosion is the player's
                settling = true;
                foreach (var t in cells.Select(At).Where(t => t != null && t != u && !(spares && t.Side == u.Side)).ToList())
                    Damage(u, t, i.Damage);
                settling = false;
                CheckEnd();
                return;
            }
            var target = cells.Count > 0 ? At(cells[0]) : null;
            if (target == null)
            {
                var e = Emit(Ev.Miss, u, null, 0, "Мимо");
                e.To = i.Type == IntentType.Strike ? i.Target : u.Cell.Plus(i.Dx, i.Dy);
                return;
            }
            if (i.Bounces && target.Side != u.Side) { Ricochet(u, target, i.Damage, 1, Side.Player); return; }
            var ev = Emit(i.Type == IntentType.Shot ? Ev.Shot : Ev.Attack, u, target, i.Damage);
            ev.To = target.Cell;
            Damage(u, target, i.Damage);
        }

        void EnemiesMoveAndShow()
        {
            enemyGains = true;
            kingOpen = Turn - kingAimed >= 2;
            MapThreats();
            var ready = new List<Unit>();
            foreach (var u in Alive(Side.Enemy).ToList())
            {
                if (u.Stunned > 0)
                {
                    Emit(Ev.Status, u, null, 0, "Пропускает ход");
                    u.Stunned--;
                    u.StunImmune = true;
                    u.Intents.Clear();
                    u.AggroBy = -1;
                    continue;
                }
                u.StunImmune = false;
                u.Attacked = false;
                u.TurnBonus = u.OrderBonus = 0;
                ready.Add(u);
            }
            checking.Clear();
            var stood = ready.ToDictionary(u => u.Id, u => u.Cell);
            foreach (var u in ready.ToList())
            {
                Before(u);
                if (rewound || Phase != Phase.Enemy) return;
            }
            var left = ready.Where(u => u.Alive).ToList();
            // the taunted go at the rook first, and it costs the others nothing
            foreach (var u in left.Where(u => Taunter(u) != null).ToList())
            {
                left.Remove(u);
                free = true;
                Act(u);
                free = false;
                if (Phase != Phase.Enemy) return;
            }
            // first what was ordered (by the mind above, or found by looking ahead), in that order
            if (orders != null)
                foreach (var id in orders.Keys.ToList())
                {
                    var u = left.FirstOrDefault(x => x.Id == id);
                    if (u == null || EnemyAp <= 0) continue;
                    left.Remove(u);
                    Act(u);
                    if (Phase != Phase.Enemy) return;
                }
            // then the team's blow among the rest: a figure two or three of them can finish now
            for (int round = 0; round < (MindLevel == Mind.Apprentice ? 0 : 3) && EnemyAp >= Defs.AttackCost; round++)   // a pupil doesn't gang up
            {
                var (target, who) = Focus(left);
                if (target == null) break;
                if (who.Count >= 2) Lich("Сначала " + (target.Kind == Kind.King ? "Герцог" : target.Def.Name) + ". Остальных я подберу потом.");
                foreach (var u in who)
                {
                    if (!target.Alive || Phase != Phase.Enemy) break;
                    var p = Plans(u).Where(x => x.foes.Contains(target) && !AimsAtKing(u, x.intent)).OrderByDescending(x => x.intent.Damage).ThenBy(x => x.steps).FirstOrDefault();
                    if (p.intent == null) continue;
                    left.Remove(u);
                    Walk(u, p.cell);
                    Strike(u, p.intent);
                }
                if (Phase != Phase.Enemy) return;
            }
            // a check, and then the net round the king: his ways out shut, as a chess player mates
            if (orders == null && MindLevel != Mind.Apprentice && kingOpen && King is { Alive: true, Cloaked: false } && !Check)
            {
                var c = left.Where(u => u.Alive && u.Def.Damage > 0 && Taunter(u) == null)
                    .SelectMany(u => Plans(u).Where(p => p.foes.Any(f => f.Kind == Kind.King)).Select(p => (u, p)))
                    .OrderByDescending(x => x.p.score).FirstOrDefault();
                if (c.u != null) { left.Remove(c.u); Walk(c.u, c.p.cell); Strike(c.u, c.p.intent); }
            }
            Net(left);
            if (Phase != Phase.Enemy) return;
            // then whoever has the most to gain goes first, while the points last
            while (left.Count > 0 && EnemyAp > 0)
            {
                var u = orders != null ? orders.Keys.Select(id => left.FirstOrDefault(x => x.Id == id)).FirstOrDefault(x => x != null) : null;
                u ??= left.Select(x => (x, gain: Gain(x))).OrderByDescending(p => p.gain).First().x;
                left.Remove(u);
                Act(u);
                if (Phase != Phase.Enemy) return;
            }
            // points aren't kept for later: those who haven't struck yet go on, as long as it leads anywhere
            for (bool more = true; more && EnemyAp > 0; )
            {
                int before = Log.Count;
                foreach (var u in ready.Where(u => u.Def.Damage > 0 && !Holds(u)).ToList())
                {
                    if (!u.Alive || u.Attacked || u.Intents.Count > 0 || EnemyAp <= 0) continue;
                    Act(u);
                    if (Phase != Phase.Enemy) return;
                }
                more = Log.Count > before;
            }
            foreach (var u in ready.Where(u => u.Alive).ToList())
            {
                if (u.Kind == Kind.Captain) UseCaptainItem(u, true);   // the stick shoots from where he has stopped
                if (Phase != Phase.Enemy) return;
                if (u.Shackled > 0) u.Shackled--;
                u.FreeMoves = 0;
                u.AggroBy = -1;
                u.Idle = u.Cell.Equals(stood[u.Id]) && !u.Attacked && u.Intents.Count == 0 ? u.Idle + 1 : 0;
            }
            if (Check) kingAimed = Turn;
        }

        // Told by the mind above to stay back or where it is: it doesn't go on by itself when points are left.
        bool Holds(Unit u) => orders != null && orders.TryGetValue(u.Id, out var o) && o.Back;

        // Things done before anyone moves: the captain's bag, the Queen's ability.
        void Before(Unit u)
        {
            if (u.Kind == Kind.Captain) for (int k = CaptainItems.Count; k > 0 && !rewound; k--) UseCaptainItem(u, false);
            if (u.Kind is Kind.Queen or Kind.Algorithm) QueenBefore(u);
            if (u.Kind == Kind.Warden && Turn > 0 && Turn % AlarmEvery == 0 && u.Counter < Turn) { u.Counter = Turn; Alarm(u); }   // the horn, whatever he does next
        }

        double Gain(Unit u)
        {
            if (u.Kind == Kind.Incubator) return 5;
            if (u.Kind == Kind.Necromancer && fallen.Any(Free)) return 7;
            if (u.Attacked || u.Intents.Count > 0) return -1;   // the Queen, after an explosion
            return Plans(u).Select(p => p.score).DefaultIfEmpty(0).Max();
        }

        void Act(Unit u)
        {
            if (!u.Alive) return;   // fell during this very turn: a sacrifice, a blast of his own side
            switch (u.Kind)
            {
                case Kind.Incubator:
                    if (++u.Counter % 2 == 1 && EnemyAp >= BirthCost && Alive(Side.Enemy).Count(s => s.Kind == Kind.SmallSlime && s.Called) < MaxBrood)
                    { Pay(BirthCost); Show(u, new Intent(IntentType.Birth, u.Cell, 0)); }
                    return;
                case Kind.Slime when !u.Attacked && (free || EnemyAp >= Defs.AttackCost)
                        && Around(u.Cell).Select(At).FirstOrDefault(t => t is { Side: Side.Player, Cloaked: false } && t.Kind != Kind.King && t.Hp <= Swallow) is { } meal:
                    Pay(Defs.AttackCost);
                    u.Attacked = true;
                    Emit(Ev.Status, u, meal, 0, "Поглощает");
                    Damage(u, meal, meal.Hp * 2);   // swallowed whole, a guard or not
                    if (Phase != Phase.Enemy || !u.Alive) return;
                    u.Counter = 3;   // full: it bursts into three
                    u.Hp = 0;
                    Die(u, null);
                    return;
                case Kind.DeathKnight:   // every other turn at most; Counter: the turn of his last sweep, plus one
                    if ((u.Counter == 0 || Turn + 1 - u.Counter >= 2) && Scythe(u)) { u.Counter = Turn + 1; return; }
                    break;
                case Kind.Necromancer:
                    if (Turn > 0 && Turn % 2 == 0 && EnemyAp >= BirthCost && fallen.Any(Free)) { Pay(BirthCost); Show(u, new Intent(IntentType.Raise, u.Cell, 0)); return; }   // every other turn
                    break;
            }
            if (u.Attacked || u.Intents.Count > 0) return;
            if (!Obey(u))
            {
                var best = Plans(u).OrderByDescending(p => p.score).FirstOrDefault();
                if (best.intent != null)
                {
                    Walk(u, best.cell);
                    Strike(u, best.intent);
                }
                else if (Taunter(u) is { } rook) { if (free || EnemyAp >= MoveCost(u)) Approach(u, rook); }
                else if (Speed(u) > 0 && EnemyAp >= MoveCost(u) && StepTo(u) is { } to) Walk(u, to);
            }
            if (u.Kind is Kind.Queen or Kind.Algorithm && u.Alive && Phase == Phase.Enemy) QueenAfter(u);   // a trample or a sacrifice needs no blow first
        }

        // The warden's horn: a bonebreaker comes in at the far end of the hall, free.
        void Alarm(Unit u)
        {
            if (Alive(Side.Enemy).Count(e => e.Called && e.Kind == Kind.Swordsman) >= MaxAlarm) return;
            var c = Cells().Where(Free).OrderByDescending(x => x.Y).ThenBy(x => Math.Abs(x.X - u.Cell.X)).Cast<Cell?>().FirstOrDefault();
            if (c == null) return;
            var s = Add(Side.Enemy, Kind.Swordsman, c.Value);
            s.Called = true;
            Emit(Ev.Say, u, null, 0, "Дозорный трубит в рог!");
            Emit(Ev.Spawn, s, u);
        }

        // How many enemy turns until the Death Knight may sweep again (0: the next one).
        public int ScytheIn(Unit u) => u.Counter == 0 ? 0 : Math.Max(0, u.Counter + 1 - Turn);

        // The Death Knight's sweep: up close to the most figures, then everything within two cells of him, shown a turn ahead.
        bool Scythe(Unit u)
        {
            int Hit(Cell c) => Alive(Side.Player).Count(p => !p.Cloaked && p.Cell.Distance(c) <= ScytheRange);
            var spots = new List<Cell> { u.Cell };
            if (free || EnemyAp >= MoveCost(u) + Defs.AttackCost) spots.AddRange(EnemyCells(u));
            var at = spots.OrderByDescending(Hit).ThenBy(c => c.Distance(u.Cell)).First();
            if (Hit(at) == 0 || !free && EnemyAp < Defs.AttackCost + WalkCost(u, at)) return false;
            Walk(u, at);
            Pay(Defs.AttackCost);
            u.Attacked = true;
            Show(u, new Intent(IntentType.Blast, u.Cell, ScytheDamage, range: ScytheRange));
            return true;
        }

        // Pays for a blow. At the king: shows it, so that he can be saved. At anyone else: strikes at once.
        void Strike(Unit u, Intent i, bool paid = false)
        {
            if (!paid) Pay(Defs.AttackCost);
            u.Attacked = true;
            if (AimsAtKing(u, i)) { Show(u, i); return; }
            Execute(u, Boosted(u, i));
        }

        public bool AimsAtKing(Unit u, Intent i) => King is { Alive: true, Cloaked: false } k && HitCells(u, i).Contains(k.Cell);
        Unit Taunter(Unit u) => u.AggroBy >= 0 && Get(u.AggroBy) is { Alive: true, Cloaked: false } r ? r : null;

        static Intent Boosted(Unit u, Intent i) => u.TurnBonus + u.OrderBonus == 0 || i.Damage == 0 ? i
            : new Intent(i.Type, i.Target, i.Damage + u.TurnBonus + u.OrderBonus, i.Dx, i.Dy, i.Range, i.Bounces);

        void Show(Unit u, Intent i)
        {
            i = Boosted(u, i);
            u.Intents.Add(i);
            Emit(Ev.Intent, u, null, i.Damage, i.Type is IntentType.Birth or IntentType.Raise ? "готовится" : AimsAtKing(u, i) ? "объявляет шах" : i.Type == IntentType.Blast ? (u.Kind == Kind.DeathKnight ? "заносит косу" : "готовит взрыв") : "отрезает путь");
        }

        int Speed(Unit u) => u.Def.Speed;

        List<Cell> EnemyCells(Unit u)
        {
            var cells = u.Kind is Kind.Queen or Kind.Algorithm or Kind.ShadowKnight ? Geometric(u).Where(Free).ToList() : Board.Reach(u.Cell, Speed(u), c => At(c) != null).ToList();
            Tied(u, cells).Add(u.Cell);
            return cells;
        }

        void Approach(Unit u, Unit prey)
        {
            var steps = StepsFrom(prey.Cell);   // round the walls, not through them
            var best = EnemyCells(u).OrderBy(c => steps.TryGetValue(c, out int s) ? s : 999).ThenBy(c => c.Distance(u.Cell)).First();
            Walk(u, best);
        }

        Dictionary<Cell, int> StepsFrom(Cell from)
        {
            var seen = new Dictionary<Cell, int> { [from] = 0 };
            var queue = new Queue<Cell>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var n in Board.Neighbours(c)) if (!seen.ContainsKey(n)) { seen[n] = seen[c] + 1; queue.Enqueue(n); }
            }
            return seen;
        }

        // Every blow u could show from every cell it can reach, with how good it is.
        List<(Cell cell, Intent intent, Unit victim, int steps, double score, List<Unit> foes)> Plans(Unit u)
        {
            var list = new List<(Cell, Intent, Unit, int, double, List<Unit>)>();
            if (u.Def.Damage <= 0 || Turn == 0) return list;   // nobody is hurt before the player's first turn
            var taunt = Taunter(u);
            var home = u.Cell;
            int aimed = Alive(Side.Enemy).Count(e => e != u && e.Intents.Any(i => King != null && HitCells(e, i).Contains(King.Cell)));
            foreach (var cell in EnemyCells(u))
            {
                if (!planning && !free && EnemyAp < WalkCost(u, cell) + Defs.AttackCost) continue;
                double fork = MindLevel == Mind.Grandmaster && Threatened(u, cell) >= 2 ? 2.5 : 0;   // two under its blow: one of them falls next turn
                u.Cell = cell;   // try it from there; put back below
                foreach (var intent in Blows(u))
                {
                    var hit = HitCells(u, intent).Select(At).Where(t => t != null && t != u).ToList();
                    var foes = hit.Where(t => t.Side == Side.Player && !t.Cloaked).ToList();
                    if (foes.Count == 0) continue;
                    if (taunt != null && (!foes.Contains(taunt) || foes.Any(t => t.Kind == Kind.King))) continue;
                    if (foes.Any(t => t.Kind == Kind.King) && (!kingOpen || aimed >= KingTargetsMax)) continue;
                    double score = 0;
                    foreach (var t in foes) score += Worth(u, t, intent);
                    score -= hit.Count(t => t.Side == Side.Enemy) * 10;
                    score += Guards(cell) + fork;
                    score -= 0.15 * home.Distance(cell) + Risk(u, cell);
                    if (!cell.Equals(home)) score -= 0.6;   // a point a friend could use
                    score += Random.NextDouble();
                    list.Add((cell, intent, foes[0], home.Distance(cell), score, foes));
                }
            }
            u.Cell = home;
            return list;
        }

        IEnumerable<Intent> Blows(Unit u)
        {
            int d = u.Def.Damage;
            switch (u.Kind)
            {
                case Kind.Slime:
                case Kind.SmallSlime:
                case Kind.DeathKnight:
                case Kind.ShadowRook:
                case Kind.ShadowKnight:
                case Kind.ShadowPawn:
                    foreach (var (dx, dy) in All) yield return new Intent(IntentType.Strike, u.Cell.Plus(dx, dy), d);
                    break;
                case Kind.Archer:
                case Kind.Warden:
                    foreach (var (dx, dy) in All) yield return new Intent(IntentType.Shot, u.Cell, d, dx, dy, ArcherRange);
                    break;
                case Kind.Necromancer:
                    foreach (var (dx, dy) in All) yield return new Intent(IntentType.Shot, u.Cell, d, dx, dy, MageRange);
                    break;
                case Kind.Queen:
                case Kind.Algorithm:
                    foreach (var (dx, dy) in All) yield return new Intent(IntentType.Shot, u.Cell, d, dx, dy, QueenRange, bounces: queenRicochet);
                    break;
                case Kind.ShadowBishop:
                    foreach (var (dx, dy) in Diagonal) yield return new Intent(IntentType.Shot, u.Cell, d, dx, dy, ArcherRange);
                    break;
                case Kind.Mage:
                    foreach (var p in Alive(u.Side == Side.Player ? Side.Enemy : Side.Player)) if (p.Cell.Near(u.Cell) <= MageRange && Sees(u.Cell, p.Cell)) yield return new Intent(IntentType.Blast, p.Cell, d, range: 1);
                    break;
                default:
                    foreach (var (dx, dy) in Straight) yield return new Intent(IntentType.Strike, u.Cell.Plus(dx, dy), d);
                    break;
            }
        }

        // ---- the captain's bag

        void UseCaptainItem(Unit u, bool stick)
        {
            if (Turn == 0) return;   // nothing is used before the player's first turn
            foreach (var item in CaptainItems.Where(i => i == ItemId.Stick == stick).ToList())
            {
                var t = CaptainTarget(u, item, out var to);
                if (t == null) continue;
                if (EnemyAp < Defs.ItemCost ) return;
                Pay(Defs.ItemCost);
                CaptainItems.Remove(item);
                if (item == ItemId.Sands) { Apply(item, Side.Enemy, u, default, u); rewound = true; return; }
                Apply(item, Side.Enemy, t, to, u);
                return;
            }
        }

        // The fight has come to him: somebody may strike him, or he is about to strike.
        bool Pressed(Unit u) => Danger(u.Cell) > 0 || Alive(Side.Player).Any(h => h.Kind != Kind.King && !h.Cloaked && h.Cell.Distance(u.Cell) <= Speed(u) + 1);

        Unit CaptainTarget(Unit u, ItemId item, out Cell to)
        {
            to = default;
            var heroes = Alive(Side.Player).Where(h => !h.Cloaked).ToList();
            switch (item)
            {
                case ItemId.Hammer: return Alive(Side.Enemy).Where(e => e.Kind != Kind.Incubator && e.Hp * 2 <= e.MaxHp).OrderByDescending(e => e.MaxHp).FirstOrDefault();
                case ItemId.Inspiration: return heroes.Any(h => h.Cell.Distance(u.Cell) <= Speed(u) + 1) ? u : null;
                case ItemId.Cloak: return Pressed(u) && !u.Thorns ? u : null;     // kept for when it matters, and one at a time
                case ItemId.Thorns: return Pressed(u) && !u.Cloaked ? u : null;
                case ItemId.Reincarnation: return Turn <= 1 ? u : null;
                case ItemId.Shackles: return heroes.Where(h => h.Kind is Kind.Rook or Kind.Knight).OrderByDescending(h => h.Hp).FirstOrDefault();
                case ItemId.Stick: return ShotTargets(u.Cell, Far, Side.Enemy).Where(h => h.Kind != Kind.King).OrderBy(h => h.Hp).FirstOrDefault();
                case ItemId.Kiznaiver: return heroes.Where(h => LinkPartner(h) != null).OrderByDescending(h => h.MaxHp).FirstOrDefault();
                case ItemId.Sands: return u.Hp * 2 <= u.MaxHp && history.Count > 1 ? u : null;
                case ItemId.Teleport:
                    var prey = heroes.Where(h => h.Kind is Kind.Bishop or Kind.Pawn or Kind.Knight).OrderBy(h => h.Hp).FirstOrDefault();
                    if (prey == null) return null;
                    var cells = Straight.Select(d => prey.Cell.Plus(d.dx, d.dy)).Where(c => Free(c) && c.Near(u.Cell) <= 6).ToList();
                    if (cells.Count == 0) return null;
                    to = cells[0];
                    return u;
            }
            return null;
        }

        // ---- the Queen

        bool queenRicochet;
        Ability? queenMove;

        void QueenBefore(Unit q)
        {
            queenRicochet = false;
            queenMove = null;
            if (!q.Called && q.Hp * 2 <= q.MaxHp)
            {
                q.Called = true;
                Emit(Ev.Say, q, null, 0, q.Kind == Kind.Algorithm ? "Архилич: «Пешки. У меня их всегда больше.»" : "Архилич: «Вставайте, двое. Она устала.»");
                foreach (var c in Cells().Where(Free).OrderBy(c => c.Distance(q.Cell)).ThenByDescending(c => c.Y).Take(2).ToList())
                {
                    var s = Add(Side.Enemy, q.Kind == Kind.Algorithm ? Kind.ShadowPawn : Kind.Swordsman, c);
                    s.Called = true;
                    Emit(Ev.Spawn, s, q);
                }
            }
            if (Turn == 0) return;   // nobody is hurt before the player's first turn
            // the next one in order that has rested, is paid for and has a use; the second-blow ones wait for the first blow
            int from = q.Counter, used = 0;
            for (int k = 0; k < QueenMoves.Count && used < QueenPerTurn; k++)
            {
                var a = QueenMoves[(from + k) % QueenMoves.Count];
                if (QueenRests(q, a) > 0 || EnemyAp < AbilityCost(q, a)) continue;
                if (a is Ability.Trample or Ability.Dash or Ability.Sacrifice) { queenMove ??= a; continue; }   // only if it comes to it: not one of her two
                if (QueenDoes(q, a)) used++;
            }
        }

        public int QueenRests(Unit q, Ability a) => q.RestTill.TryGetValue(a, out int t) ? Math.Max(0, t - Turn) : 0;

        // Pays, says what it is and sends the ability to rest.
        int Learned(Unit q, Ability a)
        {
            int cost = AbilityCost(q, a);   // from the enemies' points, as the player pays from his: free tricks made her unbeatable (bot: 0-7%)
            Pay(cost);
            q.RestTill[a] = Turn + 1 + QueenRest;
            q.Counter = QueenMoves.IndexOf(a) + 1;
            Emit(Ev.Say, q, null, (int)a + 1, (q.Kind == Kind.Algorithm ? "Архилич: " : "Герцогиня: ") + Defs.Abilities[a].Name);   // the amount says which, for the card
            return cost;
        }

        bool QueenDoes(Unit q, Ability a)
        {
            int v = Defs.Value(a, Math.Max(1, Level(a)));
            switch (a)
            {
                case Ability.Heal:
                    if (q.Hp >= q.MaxHp) return false;
                    Learned(q, a); HealUnit(q, v / 2); return true;   // half of the player's, or the fight may never end
                case Ability.Order: Learned(q, a); q.OrderBonus = v; return true;
                case Ability.Aggro: Learned(q, a); q.Guard = true; Emit(Ev.Status, q, null, 0, "Урон вдвое меньше"); return true;
                case Ability.Ricochet: Learned(q, a); queenRicochet = true; return true;
                case Ability.Stun:
                    var t = Alive(Side.Player).Where(h => h.Kind != Kind.King && !h.Cloaked && h.Cell.Near(q.Cell) <= 2 && Sees(q.Cell, h.Cell)).OrderBy(h => h.Cell.Near(q.Cell)).FirstOrDefault();
                    if (t == null) return false;
                    Learned(q, a); t.Stunned = 1; Emit(Ev.Status, t, q, 0, "Оглушён"); return true;
                case Ability.Gallop: Learned(q, a); q.FreeMoves = v; Emit(Ev.Status, q, null, 0, "Галоп"); return true;
                case Ability.Explosion:   // the player's own, but with a warning: the same reach, the same area, all the points
                    var heroes = Alive(Side.Player).Where(h => !h.Cloaked).ToList();
                    int Hit(Cell x) => heroes.Count(h => h.Cell.Distance(x) <= BlastRadius);
                    var c = Cells().Where(x => !Board.IsBlocked(x) && x.Near(q.Cell) <= ExplosionRange && x.Distance(q.Cell) > BlastRadius && Sees(q.Cell, x)
                            && (King == null || x.Distance(King.Cell) > BlastRadius) && Hit(x) >= Math.Min(2, heroes.Count - 1) && Hit(x) > 0)
                        .OrderByDescending(Hit).Cast<Cell?>().FirstOrDefault();
                    if (c == null) return false;
                    int power = Defs.ExplosionDamage(Learned(q, a));
                    q.Attacked = true;   // at once: shown a moment before it lands, no time to run
                    Execute(q, new Intent(IntentType.Blast, c.Value, power, range: BlastRadius));
                    return true;
            }
            return false;
        }

        // The abilities that show a second blow come after the first one is chosen.
        void QueenAfter(Unit q)
        {
            if (queenMove is not { } a) return;
            queenMove = null;
            int v = Defs.Value(a, Math.Max(1, Level(a)));
            if (a == Ability.Trample)
            {
                if (!Around(q.Cell).Select(At).Any(t => t is { Side: Side.Player }) || King != null && King.Cell.Near(q.Cell) <= 1 && !kingOpen) return;
                Learned(q, a);
                var ring = new Intent(IntentType.Ring, q.Cell, v);
                if (AimsAtKing(q, ring)) Show(q, ring); else Execute(q, ring);
                return;
            }
            Intent Second() => Blows(q).FirstOrDefault(i => HitCells(q, i).Select(At).Any(t => t != null && t.Side == Side.Player && t.Kind != Kind.King && !t.Cloaked));
            if (a == Ability.Sacrifice)
            {   // only to pay for a blow she has, and never the hall's master: the weakest of hers goes
                if (EnemyAp >= Defs.AttackCost || EnemyAp + v < Defs.AttackCost || Second() == null) return;
                var m = Alive(Side.Enemy).Where(e => e != q && !Defs.Boss(e.Kind)).OrderBy(e => e.Hp).FirstOrDefault();
                if (m == null) return;
                Learned(q, a);
                m.Hp = 0;
                Die(m, null);
                Pay(-v);
            }
            if (a == Ability.Dash)
            {
                if (EnemyAp < Defs.AttackCost || Second() == null) return;   // nothing to gain
                Learned(q, a);
            }
            if (EnemyAp < Defs.AttackCost || Phase != Phase.Enemy) return;
            var second = Second();
            if (second == null) return;
            if (a == Ability.Dash) second = new Intent(second.Type, second.Target, second.Damage / 2, second.Dx, second.Dy, second.Range, second.Bounces);   // a dash buys only half a blow
            Strike(q, second);
        }
    }
}
