using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    public enum Phase { Deploy, Player, Enemy, Won, Lost }
    public enum Ev { Turn, Move, Attack, Shot, Bounce, Blast, Hit, Heal, Die, Spawn, Revive, Transform, Swap, Push, Status, Item, Restore, Ap, EnemyAp, Say, Miss, Intent, Lose, Win }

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
        public readonly Random Random;
        public readonly Dictionary<Ability, int> Levels;   // the player's: 0 closed, 1 open, 2 improved
        public readonly List<ItemId> Items;                // the player's, shared with the run
        public readonly List<ItemId> CaptainItems;
        public List<Unit> Units { get; private set; } = new();
        public List<BattleEvent> Log { get; } = new();
        public Phase Phase { get; private set; } = Phase.Deploy;
        public int Ap { get; private set; }
        public int EnemyAp { get; private set; }   // the enemies' own points, by the same rules: 5 at the start and 5 more each turn
        bool enemyGains;                            // the first turn's points are the start's
        public int Turn { get; private set; }
        public int KingTargetsMax = 1;
        public bool CastleUsed { get; private set; }
        public bool ExplosionUsed { get; private set; }
        public bool SubmitUsed { get; private set; }
        int nextId;
        List<Cell> fallen = new();   // where enemies died, for the necromancer

        sealed class Snapshot
        {
            public List<Unit> Units;
            public List<Cell> Fallen;
            public Dictionary<Cell, Kind> Relics;
            public int Ap, EnemyAp, Turn, NextId, KingAimed;
            public bool Castle, Explosion, Submit, EnemyGains;
        }
        readonly List<Snapshot> history = new();

        public Battle(Grid board, int seed, Dictionary<Ability, int> levels = null, List<ItemId> items = null, List<ItemId> captainItems = null, HallPlan plan = null)
        {
            Board = board;
            this.plan = plan ?? new HallPlan { StartWidth = board.Width };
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

        public bool CanStandAtStart(Unit u, Cell c) =>
            c.Y == u.Cell.Y && c.X >= plan.StartX && c.X < plan.StartX + plan.StartWidth && Board.InBounds(c) && !Board.IsBlocked(c) && (At(c) == null || At(c).Side == Side.Player);

        // The vane has stopped: whoever it points at goes first. Enemies going first only move and show their blows.
        public void Start(Side first)
        {
            if (Phase != Phase.Deploy) return;
            EnemyAp = Defs.ApPerTurn;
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
            Ap = Math.Min(Defs.ApMax, Ap + Defs.ApPerTurn);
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
            Phase = Phase.Enemy;
            Emit(Ev.Turn, null, null, 0, "Ход врага");
            return EnemyPhase();
        }

        // The second half: the enemies move and strike; a blow at the king is only shown, and lands after the player's turn. Orders: what the mind above them wants of each (by unit id).
        public void EnemyMoves(Dictionary<int, EnemyOption> orders = null)
        {
            if (Phase != Phase.Enemy) return;
            this.orders = orders;
            obeyed.Clear();
            EnemiesMoveAndShow();
            this.orders = null;
            if (rewound || Phase != Phase.Enemy) return;   // the captain's sands: it's the player's turn of two turns ago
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
                case Kind.Queen: return All.SelectMany(d => Slide(u.Cell, d.dx, d.dy, u.Def.Speed));
                case Kind.Knight: return Jumps.Select(j => u.Cell.Plus(j.dx, j.dy));
                case Kind.King: return All.Select(d => u.Cell.Plus(d.dx, d.dy)).Where(c => Board.CanStep(u.Cell, c));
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
                        if (!Board.InBounds(n) || Board.IsBlocked(n) || (!ranged && !Board.CanStep(c, n))) break;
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
            bool shot = u.Kind is Kind.Bishop or Kind.Archer or Kind.Queen or Kind.Necromancer;
            var e = Emit(shot ? Ev.Shot : Ev.Attack, u, target, damage);
            e.To = cell;
            settling = true;   // the capture is played before the victory
            Damage(u, target, damage);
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
            if (target.Guard) amount = (amount + 1) / 2;
            var p = shared ? null : Partner(target);
            int other = p != null ? amount / 2 : 0;
            amount -= other;
            target.Hp = target.Kind == Kind.King ? 0 : Math.Max(0, target.Hp - amount);
            Emit(Ev.Hit, target, source, amount);
            if (target.Thorns && !reflected && source != null && source.Alive && source != target) Damage(target, source, amount, true, true);
            if (target.Hp <= 0) Die(target, source);
            if (other > 0) Damage(source, p, other, true, reflected);
        }

        void Die(Unit u, Unit by)
        {
            if (u.Reincarnation)
            {
                u.Reincarnation = false;
                u.Hp = Math.Max(1, u.MaxHp / 2);
                Emit(Ev.Revive, u, null, u.Hp, "Реинкарнация");
                return;
            }
            u.Intents.Clear();
            LeaveRelic(u);
            Emit(Ev.Die, u, by);
            foreach (var o in Units.Where(o => o.LinkId == u.Id)) { o.LinkId = -1; o.LinkTurns = 0; }
            u.LinkId = -1; u.LinkTurns = 0;
            if (u.Born == Side.Enemy)
            {
                u.Side = u.Born;
                if (u.Kind is Kind.Swordsman or Kind.Archer or Kind.Mage) fallen.Add(u.Cell);
                if (u.Kind == Kind.Slime) Split(u);
                if (u.Kind == Kind.Captain)
                {
                    foreach (var item in CaptainItems)
                        if (Items.Count < Defs.MaxItems) { Items.Add(item); Emit(Ev.Say, u, null, 0, "Трофей: " + Defs.Items[item].Name); }
                    CaptainItems.Clear();
                }
            }
            CheckEnd();
        }

        void Split(Unit slime)
        {
            var cells = new[] { slime.Cell }.Concat(All.Select(d => slime.Cell.Plus(d.dx, d.dy))).Where(Free).Take(2).ToList();
            foreach (var c in cells) Emit(Ev.Spawn, Add(Side.Enemy, Kind.SmallSlime, c), slime);
        }

        // A king left without his squad can't win: the fight is lost. (A fight that began with him alone goes on.)
        public const string AloneText = "Герцог остался один";
        public bool KingAlone => King is { Alive: true } k && Units.Any(u => u.Born == Side.Player && u != k) && !Units.Any(u => u.Alive && u.Born == Side.Player && u != k);

        void CheckEnd()
        {
            if (settling || Phase is Phase.Won or Phase.Lost or Phase.Deploy) return;
            var king = King;
            if (king != null && !king.Alive) { Phase = Phase.Lost; Emit(Ev.Lose, king, null, 0, "Герцог пал"); return; }
            if (!Units.Any(u => u.Alive && u.Born == Side.Enemy)) { Phase = Phase.Won; Emit(Ev.Win); return; }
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
