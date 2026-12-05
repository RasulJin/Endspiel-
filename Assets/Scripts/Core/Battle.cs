using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    public enum Phase { Deploy, Player, Enemy, Won, Lost }
    public enum Ev { Turn, Move, Attack, Shot, Bounce, Blast, Hit, Heal, Die, Spawn, Revive, Transform, Swap, Push, Status, Item, Restore, Ap, EnemyAp, Roll, Say, Miss, Intent, Lose, Win }

    // One thing that happened, for the screen to play back in order.
    public sealed class BattleEvent
    {
        public Ev Type;
        public int Unit = -1, Other = -1, Amount, Hp;
        public Cell From, To;
        public string Text = "";
        public Cell[] Cells = Array.Empty<Cell>();
    }

    // A fight on the 8x8 board: chess moves, 5 action points a turn for the whole squad, enemies who show their blows ahead.
    // Pure rules, no Unity. This part: the state, the player's moves and attacks, damage, turns.
    public sealed partial class Battle
    {
        public int Width => Board.Width;
        public int Height => Board.Height;
        int Far => Math.Max(Width, Height);
        readonly HallPlan plan;
        static readonly (int dx, int dy)[] Straight = { (1, 0), (-1, 0), (0, 1), (0, -1) };
        static readonly (int dx, int dy)[] Diagonal = { (1, 1), (1, -1), (-1, 1), (-1, -1) };
        static readonly (int dx, int dy)[] All = Straight.Concat(Diagonal).ToArray();
        static readonly (int dx, int dy)[] Jumps = { (1, 2), (2, 1), (-1, 2), (-2, 1), (1, -2), (2, -1), (-1, -2), (-2, -1) };

        public readonly Grid Board;
        public Random Random { get; private set; }
        public readonly Dictionary<Ability, int> Levels;   // the player's: 0 closed, 1 open, 2 improved
        public List<ItemId> Items { get; private set; }               // the player's, shared with the run
        public List<ItemId> CaptainItems { get; private set; }
        public List<Unit> Units { get; private set; } = new();
        public List<BattleEvent> Log { get; private set; } = new();
        public Phase Phase { get; private set; } = Phase.Deploy;
        public int Ap { get; private set; }
        public int EnemyAp { get; private set; }   // the enemies' own points, by the same rules: 5 at the start and 5 more each turn
        bool enemyGains;                            // the first turn's points are the start's
        public int DiceMin = Defs.ApPerTurn, DiceMax = Defs.ApPerTurn;   // a run throws a die; tests keep the points fixed
        public bool RerollUsed { get; private set; }   // once a hall, before anything is done that turn
        int apBeforeRoll, apAfterRoll;
        bool lichSpoke;                                // one line of the Lich's a turn

        // The turn's points: a die, unless they're fixed.
        int Throw(Side side)
        {
            int r = DiceMax > DiceMin ? Defs.DiceFaces[Random.Next(Defs.DiceFaces.Length)] : DiceMin;
            if (DiceMax > DiceMin) Emit(Ev.Roll, null, null, r, side == Side.Player ? "Кубик" : "Кубик врага");
            return r;
        }
        public int Turn { get; private set; }
        public int KingTargetsMax = 1;
        public Mind MindLevel = Mind.Master;   // how well the Lich plays this fight
        public bool CastleUsed { get; private set; }
        public bool ExplosionUsed { get; private set; }
        public bool SubmitUsed { get; private set; }
        int nextId;
        List<Cell> fallen = new();   // where enemies died and the crypt's graves, for the priestess
        public IReadOnlyList<Cell> Graves => fallen;

        sealed class Snapshot
        {
            public List<Unit> Units;
            public List<Cell> Fallen;
            public Dictionary<Cell, Kind> Relics;
            public int Ap, EnemyAp, Turn, NextId, KingAimed;
            public bool Castle, Explosion, Submit, EnemyGains;
        }
        List<Snapshot> history = new();

        public Battle(Grid board, int seed, Dictionary<Ability, int> levels = null, List<ItemId> items = null, List<ItemId> captainItems = null, HallPlan plan = null)
        {
            Board = board;
            this.plan = plan ?? new HallPlan { StartWidth = board.Width };
            fallen.AddRange(this.plan.Graves);   // the crypt's graves: the priestess raises from them
            Random = new Random(seed);
            Levels = levels ?? Defs.Abilities.Keys.ToDictionary(a => a, a => 1);
            Items = items ?? new List<ItemId>();
            CaptainItems = captainItems ?? new List<ItemId>();
        }

        // ---- state

        public Unit Add(Side side, Kind kind, Cell cell, int hp = 0)
        {
            var u = new Unit(nextId++, side, kind, cell, hp);
            Units.Add(u);
            return u;
        }

        public Unit Get(int id) => Units.FirstOrDefault(u => u.Id == id);
        public Unit At(Cell c) => Units.FirstOrDefault(u => u.Alive && u.Cell.Equals(c));
        public IEnumerable<Unit> Alive(Side side) => Units.Where(u => u.Alive && u.Side == side);
        public Unit King => Units.FirstOrDefault(u => u.Side == Side.Player && u.Kind == Kind.King);
        public int Level(Ability a) => Levels.TryGetValue(a, out var l) ? l : 0;
        public bool Free(Cell c) => Board.InBounds(c) && !Board.IsBlocked(c) && At(c) == null;
        Unit Partner(Unit u) => u.LinkTurns > 0 && u.LinkId >= 0 && Get(u.LinkId) is { Alive: true } p ? p : null;
        IEnumerable<Unit> WithPartner(Unit u) { yield return u; var p = Partner(u); if (p != null) yield return p; }

        BattleEvent Emit(Ev type, Unit u = null, Unit other = null, int amount = 0, string text = "", Cell[] cells = null)
        {
            var e = new BattleEvent { Type = type, Unit = u?.Id ?? -1, Other = other?.Id ?? -1, Amount = amount, Hp = u?.Hp ?? 0, Text = text, Cells = cells ?? Array.Empty<Cell>() };
            if (u != null) e.From = e.To = u.Cell;
            Log.Add(e);
            return e;
        }

        void MoveTo(Unit u, Cell to, Ev type = Ev.Move)
        {
            var from = u.Cell;
            u.Cell = to;
            var e = Emit(type, u);
            e.From = from;
            Snap(u);
        }

        // The kiznaiver's thread breaks when the two end up more than 2 cells apart, whatever moved them.
        void Snap(Unit u)
        {
            var p = Partner(u);
            if (p == null || p.Cell.Near(u.Cell) <= 2) return;
            foreach (var x in new[] { u, p }) { x.LinkId = -1; x.LinkTurns = 0; Emit(Ev.Status, x, null, 0, "Связь порвалась"); }
        }

        // ---- before the fight

        // Swap or move a figure within its own row (figures row 0, pawns row 1).
        public bool TryDeploy(Unit u, Cell to)
        {
            if (Phase != Phase.Deploy || u.Side != Side.Player || !CanStandAtStart(u, to)) return false;
            var other = At(to);
            if (other != null && other.Side != Side.Player) return false;
            var from = u.Cell;
            if (other != null && other != u) MoveTo(other, from);
            MoveTo(u, to);
            return true;
        }

        // Before the fight a figure may stand anywhere in the squad's three rows: its own two and one more ahead.
        public const int DeployRows = 3;
        public bool CanStandAtStart(Unit u, Cell c) =>
            c.Y >= plan.StartY && c.Y < plan.StartY + DeployRows && c.X >= plan.StartX && c.X < plan.StartX + plan.StartWidth && Board.InBounds(c) && !Board.IsBlocked(c) && (At(c) == null || At(c).Side == Side.Player);

        // The vane has stopped: whoever it points at goes first. Enemies going first only move and show their blows.
        public void Start(Side first)
        {
            if (Phase != Phase.Deploy) return;
            if (first == Side.Player) enemyGains = true;   // their die is thrown in their own turn, not before the player's
            else EnemyAp = Throw(Side.Enemy);
            if (first == Side.Enemy)
            {
                Phase = Phase.Enemy;
                EnemiesMoveAndShow();
            }
            StartPlayerTurn();
        }

        void StartPlayerTurn()
        {
            if (Phase == Phase.Won || Phase == Phase.Lost) return;
            Phase = Phase.Player;
            Turn++;
            apBeforeRoll = Ap;
            Ap = apAfterRoll = Math.Min(Defs.ApMax, Ap + Throw(Side.Player));
            foreach (var u in Alive(Side.Player).Where(u => u.HealNext > 0).ToList()) { HealUnit(u, u.HealNext); u.HealNext = 0; }   // the Heal's second half
            foreach (var u in Alive(Side.Player))
            {
                u.Attacked = u.UsedAbility = false;
                u.Cloaked = u.Thorns = u.Guard = false;
                u.FreeMoves = 0;
                if (u.Exhausted > 0) u.Exhausted--;
            }
            Save();
            Emit(Ev.Turn, null, null, Ap, "Твой ход");
        }

        public bool CanReroll => Phase == Phase.Player && !RerollUsed && DiceMax > DiceMin && Ap == apAfterRoll;

        // A bad throw is a choice, not a grudge: throw again, once a hall.
        public bool Reroll()
        {
            if (!CanReroll) return false;
            RerollUsed = true;
            Ap = apAfterRoll = Math.Min(Defs.ApMax, apBeforeRoll + Throw(Side.Player));
            return true;
        }

        void Lich(string line)
        {
            if (lichSpoke) return;
            lichSpoke = true;
            Emit(Ev.Say, null, null, 0, "Архилич: «" + line + "»");
        }

        public void EndTurn() { if (EnemyStrikes()) EnemyMoves(); }

        // The first half of the enemy's turn: the shown blows land. True if the fight goes on and the enemies still have to move.
        public bool EnemyStrikes()
        {
            if (Phase != Phase.Player) return false;
            foreach (var u in Units.Where(u => u.Subdued))   // the subdued come to themselves
            {
                u.Side = u.Born;
                u.TurnBonus = u.OrderBonus = 0;
                u.Cloaked = u.Thorns = false;
                if (u.Alive) Emit(Ev.Status, u, null, 0, "Очнулся");
            }
            foreach (var u in Alive(Side.Player))
            {
                u.OrderBonus = u.TurnBonus = u.FreeMoves = 0;
                if (u.Stunned > 0) u.Stunned--;
                if (u.Shackled > 0) u.Shackled--;
            }
            Revive();   // the player's turn has ended
            CheckEnd();
            if (Phase is Phase.Won or Phase.Lost) return false;
            Phase = Phase.Enemy;
            lichSpoke = false;
            Emit(Ev.Turn, null, null, 0, "Ход врага");
            if (enemyGains) { EnemyAp = Math.Min(Defs.ApMax, EnemyAp + Throw(Side.Enemy)); Emit(Ev.EnemyAp, null, null, EnemyAp); }
            return EnemyPhase();
        }

        // The second half: the enemies move and strike; a blow at the king is only shown, and lands after the player's turn. Orders: what the mind above them wants of each (by unit id).
        public void EnemyMoves(Dictionary<int, EnemyOption> orders = null)
        {
            if (Phase != Phase.Enemy) return;
            fallen.RemoveAll(c => At(c) is { Side: Side.Player });   // a grave the squad stands on is sealed: nothing rises from it again
            if (!foresight && Foresee && MindLevel != Mind.Apprentice) (stance, orders) = Think(orders);   // tries each way on a copy against the player's likely answer
            this.orders = orders;
            obeyed.Clear();
            EnemiesMoveAndShow();
            this.orders = null;
            if (rewound || Phase != Phase.Enemy) return;   // the captain's sands: it's the player's turn of two turns ago
            Revive();   // the enemies' turn has ended
            CheckEnd();
            if (Phase != Phase.Enemy) return;
            foreach (var u in Units.Where(u => u.LinkTurns > 0).ToList())
                if (--u.LinkTurns == 0) { u.LinkId = -1; }
            StartPlayerTurn();
        }

        // ---- moving

        public bool CanAct(Unit u) => Phase == Phase.Player && u.Alive && u.Side == Side.Player && u.Exhausted == 0 && u.Stunned == 0;
        public int MoveCost(Unit u) => u.FreeMoves > 0 ? 0 : Defs.MoveCost + (u.Shackled > 0 ? 1 : 0);

        public List<Cell> MoveOptions(Unit u)
        {
            return u.Subdued ? EnemyReach(u) : Tied(u, Geometric(u).Where(Free).ToList());
        }

        IEnumerable<Cell> Geometric(Unit u)
        {
            switch (u.Kind)
            {
                case Kind.Rook: return Straight.SelectMany(d => Slide(u.Cell, d.dx, d.dy, u.Def.Speed));
                case Kind.Bishop: return Diagonal.SelectMany(d => Slide(u.Cell, d.dx, d.dy, u.Def.Speed));
                case Kind.Queen:
                case Kind.Algorithm: return All.SelectMany(d => Slide(u.Cell, d.dx, d.dy, u.Def.Speed));
                case Kind.Knight:
                case Kind.ShadowKnight: return Jumps.Select(j => u.Cell.Plus(j.dx, j.dy));
                case Kind.King: return All.Select(d => u.Cell.Plus(d.dx, d.dy)).Where(c => Board.CanStep(u.Cell, c));
                case Kind.Pawn when u.Born == Side.Player && !u.Moved:
                    // its first move may take it two cells, as in chess, but any way: the passages turn
                    return Straight.SelectMany(d => Slide(u.Cell, d.dx, d.dy, 2));
                default: return Straight.Select(d => u.Cell.Plus(d.dx, d.dy)).Where(c => Board.CanStep(u.Cell, c));
            }
        }

        // Free cells along a line until something stands in the way.
        IEnumerable<Cell> Slide(Cell from, int dx, int dy, int range)
        {
            var c = from;
            for (int i = 0; i < range; i++)
            {
                var n = c.Plus(dx, dy);
                if (!Board.CanStep(c, n) || At(n) != null) yield break;
                yield return n;
                c = n;
            }
        }

        public bool TryMove(Unit u, Cell to)
        {
            if (!CanAct(u) || Ap < MoveCost(u) || !MoveOptions(u).Contains(to)) return false;
            Ap -= MoveCost(u);
            if (u.FreeMoves > 0) u.FreeMoves--;
            u.Moved = true;
            MoveTo(u, to);
            CheckHeir(u);
            return true;
        }

        // ---- attacking

        // What u could hit now: the enemy and the cell u strikes from.
        public List<(Unit target, Cell from)> AttackOptions(Unit u)
        {
            var list = new List<(Unit, Cell)>();
            if (u.Subdued)   // it strikes as it does when it is free
            {
                foreach (var i in Blows(u))
                    foreach (var t in i.Type == IntentType.Blast ? new List<Unit> { At(i.Target) } : HitCells(u, i).Select(At).ToList())
                        if (t != null && Hittable(u, t) && list.All(o => o.Item1 != t) && !(i.Type == IntentType.Blast && AimsAtKing(u, i))) list.Add((t, u.Cell));
                return list;
            }
            void Line((int dx, int dy)[] dirs, bool ranged)
            {
                foreach (var (dx, dy) in dirs)
                {
                    var c = u.Cell;
                    for (int far = ranged ? Far : u.Def.Speed; far > 0; far--)   // running up is a move too: no farther than one
                    {
                        var n = c.Plus(dx, dy);
                        if (!Board.InBounds(n) || (ranged ? Board.StopsSight(n) : Board.IsBlocked(n) || !Board.CanStep(c, n))) break;
                        var t = At(n);
                        if (t != null)
                        {
                            if (Hittable(u, t)) list.Add((t, ranged ? u.Cell : c));
                            break;
                        }
                        c = n;
                    }
                }
            }
            switch (u.Kind)
            {
                case Kind.Rook: Line(Straight, false); break;
                case Kind.Bishop: Line(Diagonal, true); break;
                case Kind.Knight: foreach (var (dx, dy) in Jumps) Near(u.Cell.Plus(dx, dy), false); break;
                case Kind.King: break;   // he never strikes
                default: foreach (var (dx, dy) in Diagonal) Near(u.Cell.Plus(dx, dy), true); break;
            }
            void Near(Cell c, bool step)
            {
                var t = At(c);
                if (t != null && Hittable(u, t) && (!step || Board.CanStep(u.Cell, c))) list.Add((t, u.Cell));
            }
            return list;
        }

        static bool Hittable(Unit by, Unit t) => t.Side != by.Side && !t.Cloaked;

        public int AttackDamage(Unit u, Cell at)
        {
            int bonus = u.OrderBonus + u.TurnBonus;
            if (u.Kind != Kind.Bishop) return u.Def.Damage + bonus;
            return Defs.ShotDamage(u.Cell.Near(at)) + bonus;
        }

        // What a blow will take off this target, as the screen tells it (his plate included).
        public int ExpectedDamage(Unit u, Unit t) => t.Kind == Kind.DeathKnight ? Math.Max(1, AttackDamage(u, t.Cell) - Armour) : AttackDamage(u, t.Cell);

        public bool CanAttack(Unit u) => CanAct(u) && !u.Attacked && Ap >= Defs.AttackCost;

        // A subdued mage's blow: the cross of five cells, everyone in it.
        void MageBlast(Unit u, Cell at, int damage)
        {
            Execute(u, new Intent(IntentType.Blast, at, damage, range: 1));
            CheckEnd();
        }

        bool settling;

        public bool TryAttack(Unit u, Unit target)
        {
            if (!CanAttack(u)) return false;
            var options = AttackOptions(u).Where(o => o.target == target).ToList();
            if (options.Count == 0) return false;
            Ap -= Defs.AttackCost;
            u.Attacked = true;
            int damage = AttackDamage(u, target.Cell);
            u.OrderBonus = 0;
            var cell = target.Cell;
            if (!options[0].from.Equals(u.Cell)) MoveTo(u, options[0].from);
            if (u.Kind == Kind.Mage) { MageBlast(u, cell, damage); return true; }
            bool shot = u.Kind is Kind.Bishop or Kind.Archer or Kind.Queen or Kind.Necromancer or Kind.Warden or Kind.Algorithm or Kind.ShadowBishop;
            var e = Emit(shot ? Ev.Shot : Ev.Attack, u, target, damage);
            e.To = cell;
            settling = true;   // the capture is played before the victory
            Damage(u, target, damage);
            if (u.Kind == Kind.Rook && !u.Subdued)   // the paladin's sweep: the two cells beside the target too
            {
                int dx = Math.Sign(cell.X - u.Cell.X), dy = Math.Sign(cell.Y - u.Cell.Y);
                foreach (var side in new[] { cell.Plus(-dy, dx), cell.Plus(dy, -dx) })
                    if (At(side) is { } t && Hittable(u, t) && t.Alive) Damage(u, t, damage);
            }
            if (u.Alive && !target.Alive && !shot && !u.Subdued && Free(cell)) MoveTo(u, cell);   // a capture, as in chess
            settling = false;
            CheckHeir(u);
            CheckEnd();
            return true;
        }

        // ---- castling

        public bool CanCastle()
        {
            var king = King;
            return king != null && CanAct(king) && !CastleUsed && Ap >= Defs.CastleCost && CastleRook() != null;
        }

        public Unit CastleRook()
        {
            var king = King;
            if (king == null || !king.Alive) return null;
            foreach (var r in Alive(Side.Player).Where(u => u.Kind == Kind.Rook && u.Stunned == 0))
            {
                if (r.Cell.X != king.Cell.X && r.Cell.Y != king.Cell.Y) continue;
                int dx = Math.Sign(r.Cell.X - king.Cell.X), dy = Math.Sign(r.Cell.Y - king.Cell.Y);
                var c = king.Cell.Plus(dx, dy);
                bool clear = true;
                for (; !c.Equals(r.Cell); c = c.Plus(dx, dy)) clear &= Free(c);
                if (clear) return r;
            }
            return null;
        }

        public bool TryCastle()
        {
            if (!CanCastle()) return false;
            var rook = CastleRook();
            Ap -= Defs.CastleCost;
            CastleUsed = true;
            SwapCells(King, rook, "Рокировка!");
            return true;
        }

        void SwapCells(Unit a, Unit b, string text)
        {
            (a.Cell, b.Cell) = (b.Cell, a.Cell);
            var e = Emit(Ev.Swap, a, b, 0, text);
            e.From = b.Cell; e.To = a.Cell;
            Snap(a);
            Snap(b);
        }

        // ---- the heir: where a knight, a bishop or a rook fell, its relic lies; the pawn that steps there takes its place

        Dictionary<Cell, Kind> relics = new();
        public IReadOnlyDictionary<Cell, Kind> Relics => relics;

        void LeaveRelic(Unit u)
        {
            if (u.Side == Side.Player && u.Kind is Kind.Knight or Kind.Bishop or Kind.Rook) relics[u.Cell] = u.Kind;
        }

        void CheckHeir(Unit u)
        {
            if (!u.Alive || u.Side != Side.Player || u.Kind != Kind.Pawn || !relics.TryGetValue(u.Cell, out var kind)) return;
            relics.Remove(u.Cell);
            u.Kind = kind;
            u.Heir = true;
            u.MaxHp = u.Def.Hp;
            u.Hp = Math.Max(u.Hp, u.MaxHp / 2);
            Emit(Ev.Transform, u, null, 0, "Наследник: " + u.Def.Name);
        }

        // ---- damage and death

        void Damage(Unit source, Unit target, int amount, bool shared = false, bool reflected = false)
        {
            if (target == null || !target.Alive || amount <= 0 || Phase is Phase.Won or Phase.Lost) return;
            if (target.Kind == Kind.King && Phase == Phase.Enemy && source != null && source.Side == Side.Enemy && !checking.Contains(source.Id))
            { Emit(Ev.Miss, target, source, 0, "Уцелел"); return; }   // only a check that was shown can kill the king
            if (target.Cloaked && !shared) { Emit(Ev.Miss, target, source, 0, "Спрятан"); return; }
            bool blow = !shared && !reflected && source != null;
            if (blow && source.Side == Side.Enemy && target.Side == Side.Player) amount += Innate(source, target);
            if (blow && target.Kind == Kind.DeathKnight) amount = Math.Max(1, amount - Armour);   // his plate
            if (target.Guard) amount = (amount + 1) / 2;
            var p = shared ? null : Partner(target);
            int other = p != null ? amount / 2 : 0;
            amount -= other;
            target.Hp = target.Kind == Kind.King ? 0 : Math.Max(0, target.Hp - amount);
            Emit(Ev.Hit, target, source, amount);
            if (target.Thorns && !reflected && source != null && source.Alive && source != target) Damage(target, source, amount, true, true);
            if (blow && source.Side == Side.Enemy && source.Alive)
            {
                if (source.Kind == Kind.Archer && target.Alive && target.Side == Side.Player && target.Kind != Kind.King) { target.Shackled = Math.Max(target.Shackled, 1); Emit(Ev.Status, target, source, 0, "Пригвождён"); }
                if (source.Kind == Kind.Mage && source.Hp < source.MaxHp) HealUnit(source, (amount + 1) / 2);   // drinks what it spills
            }
            if (target.Hp <= 0) Die(target, source);
            if (other > 0) Damage(source, p, other, true, reflected);
        }

        // ---- every monster's own trait (its role text tells it)
        public const int Armour = 2, FinishBonus = 2;

        // What an enemy's own trait adds to its blow.
        int Innate(Unit by, Unit t) => by.Kind switch
        {
            Kind.Swordsman when t.Hp * 2 < t.MaxHp => FinishBonus,   // the bonebreaker finishes the wounded
            Kind.SmallSlime => Around(t.Cell).Select(At).Count(o => o != null && o != by && o.Alive && o.Kind == Kind.SmallSlime && o.Side == Side.Enemy),   // the pack
            _ => 0,
        };

        public const int KillBonus = 1;

        void Die(Unit u, Unit by)
        {
            if (u.Reincarnation && u.Kind == Kind.King)
            {
                u.Reincarnation = false;
                u.Hp = Math.Max(1, u.MaxHp / 2);
                Emit(Ev.Revive, u, null, u.Hp, "Реинкарнация");
                return;
            }
            u.Intents.Clear();
            if (u.Reincarnation) { u.Reincarnation = false; reviving.Add(u.Id); }   // back when this turn ends, and only itself
            else
            {
                LeaveRelic(u);
                if (QueenReach(u) is { } q) { rising.Add(u.Cell); Emit(Ev.Status, u, q, 0, "Встанет скелетом"); }
            }
            Emit(Ev.Die, u, by);
            if (by is { Side: Side.Player } && u.Born == Side.Enemy && Phase == Phase.Player)
            {
                Ap = Math.Min(Defs.ApMax, Ap + KillBonus);   // the finishing blow: a kill buys the next one
                Emit(Ev.Status, by, null, 0, "Добивание: +" + KillBonus + " ОД");
            }
            foreach (var o in Units.Where(o => o.LinkId == u.Id)) { o.LinkId = -1; o.LinkTurns = 0; }
            u.LinkId = -1; u.LinkTurns = 0;
            if (u.Born == Side.Enemy)
            {
                u.Side = u.Born;
                if (u.Kind is Kind.Swordsman or Kind.Archer or Kind.Mage && !u.Called && !u.Risen) fallen.Add(u.Cell);
                if (u.Kind == Kind.Slime) Split(u);
                if (u.Kind == Kind.Captain)
                {
                    foreach (var item in CaptainItems)
                        if (Items.Count < Defs.MaxItems) { Items.Add(item); Emit(Ev.Say, u, null, 0, "Трофей: " + Defs.Items[item].Name); }
                    CaptainItems.Clear();
                }
                if (u.Kind is Kind.Queen or Kind.Algorithm && !reviving.Contains(u.Id)) Release(u);
            }
            CheckEnd();
        }

        // The Lich's hold is broken: the dead it moved fall with their mistress, nothing rises or splits.
        void Release(Unit by)
        {
            rising.Clear();
            reviving.RemoveAll(id => Get(id)?.Born == Side.Enemy);
            foreach (var o in Units.Where(o => o.Alive && o.Born == Side.Enemy).ToList())
            {
                o.Hp = 0;
                o.Intents.Clear();
                Emit(Ev.Die, o, by);
            }
        }

        List<int> reviving = new();   // fallen with a reincarnation stone: they rise when the turn ends
        List<Cell> rising = new();    // fallen near the Queen: her skeletons when the turn ends
        public const int QueenAura = 5;

        // The Queen whose circle the fallen lies in, if any: anyone but the king, her and her called ones, and not twice.
        Unit QueenReach(Unit u) => u.Kind is Kind.King or Kind.Queen || u.Risen || u.Called ? null
            : Units.FirstOrDefault(q => q.Alive && q.Kind == Kind.Queen && InAura(q, u.Cell));

        public static bool InAura(Unit q, Cell c) => (q.Cell.X - c.X) * (q.Cell.X - c.X) + (q.Cell.Y - c.Y) * (q.Cell.Y - c.Y) <= QueenAura * QueenAura + QueenAura;   // a round circle, five cells across

        void Revive()
        {
            foreach (var id in reviving.ToList())
            {
                var u = Get(id);
                reviving.Remove(id);
                if (u == null || u.Alive) continue;
                var cell = Free(u.Cell) ? u.Cell : Cells().Where(Free).OrderBy(c => c.Distance(u.Cell)).Cast<Cell?>().FirstOrDefault();
                if (cell == null) continue;
                u.Cell = cell.Value;
                u.Hp = Math.Max(1, u.MaxHp / 2);
                Emit(Ev.Revive, u, null, u.Hp, "Реинкарнация");
            }
            var queen = Units.FirstOrDefault(q => q.Alive && q.Kind == Kind.Queen);
            if (queen != null && rising.Count > 0) Emit(Ev.Say, queen, null, 0, "Архилич: «Вставай. Тебя ещё не отпустили.»");
            foreach (var at in rising)
            {
                if (queen == null) break;   // she has fallen: they stay down
                var cell = Free(at) ? at : Cells().Where(Free).OrderBy(c => c.Distance(at)).Cast<Cell?>().FirstOrDefault();
                if (cell == null) continue;
                var s = Add(Side.Enemy, Kind.Swordsman, cell.Value);
                s.Risen = true;
                Emit(Ev.Spawn, s, queen);
            }
            rising.Clear();
        }

        void Split(Unit slime)
        {
            var cells = new[] { slime.Cell }.Concat(All.Select(d => slime.Cell.Plus(d.dx, d.dy))).Where(Free).Take(slime.Counter >= 3 ? 3 : 2).ToList();   // three if it had swallowed someone
            foreach (var c in cells) Emit(Ev.Spawn, Add(Side.Enemy, Kind.SmallSlime, c), slime);
        }

        // A king left without his squad can't win: the fight is lost. (A fight that began with him alone goes on.)
        public const string AloneText = "Герцог остался один";
        public bool KingAlone => King is { Alive: true } k && Units.Any(u => u.Born == Side.Player && u != k) && !Units.Any(u => u.Alive && u.Born == Side.Player && u != k)
            && !reviving.Any(id => Get(id)?.Born == Side.Player);

        void CheckEnd()
        {
            if (settling || Phase is Phase.Won or Phase.Lost or Phase.Deploy) return;
            var king = King;
            if (king != null && !king.Alive) { Phase = Phase.Lost; Emit(Ev.Lose, king, null, 0, "Герцог пал"); return; }
            if (!Units.Any(u => u.Alive && u.Born == Side.Enemy) && !reviving.Any(id => Get(id)?.Born == Side.Enemy)) { Phase = Phase.Won; Emit(Ev.Win); return; }
            if (KingAlone) { Phase = Phase.Lost; Emit(Ev.Lose, king, null, 0, AloneText); }
        }

        void HealUnit(Unit u, int amount)
        {
            int before = u.Hp;
            u.Hp = Math.Min(u.MaxHp, u.Hp + amount);
            Emit(Ev.Heal, u, null, u.Hp - before);
        }

        // ---- rewinding time

        void Save() => history.Add(new Snapshot
        {
            Units = Units.Select(u => u.Clone()).ToList(), Fallen = new List<Cell>(fallen), Ap = Ap, EnemyAp = EnemyAp, EnemyGains = enemyGains, Turn = Turn, NextId = nextId,
            Relics = new Dictionary<Cell, Kind>(relics), Castle = CastleUsed, Explosion = ExplosionUsed, Submit = SubmitUsed, KingAimed = kingAimed,
        });

        public bool CanRewind => history.Count > 0;

        // Two turns back (or to the first turn). Items aren't part of the state: spent ones stay spent.
        void Rewind()
        {
            int i = Math.Max(0, history.Count - 3);
            var s = history[i];
            history.RemoveRange(i + 1, history.Count - i - 1);
            Units = s.Units.Select(u => u.Clone()).ToList();
            fallen = new List<Cell>(s.Fallen);
            rising.Clear();   // the fallen of the undone turns stay undone: no skeleton for them
            Ap = s.Ap; EnemyAp = s.EnemyAp; enemyGains = s.EnemyGains; Turn = s.Turn; relics = new Dictionary<Cell, Kind>(s.Relics);
            CastleUsed = s.Castle; ExplosionUsed = s.Explosion; SubmitUsed = s.Submit;
            kingAimed = s.KingAimed;
            Phase = Phase.Player;
            Emit(Ev.Restore, null, null, 0, "Пески времени");
        }

        // The king has fallen but the sands are still in the bag.
        public bool CanSaveWithSands => Phase == Phase.Lost && CanRewind && Items.Contains(ItemId.Sands);

        public bool SaveWithSands()
        {
            if (!CanSaveWithSands) return false;
            Items.Remove(ItemId.Sands);
            Rewind();
            return true;
        }
    }
}
