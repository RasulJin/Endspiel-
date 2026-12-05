using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    // The player's abilities and everyone's items.
    public sealed partial class Battle
    {
        public const int BounceRange = 4, ExplosionRange = 4, BlastRadius = 2;

        // An explosion takes every point there is, but no fewer than its price.
        public int AbilityCost(Unit u, Ability a) => a switch
        {
            Ability.Explosion => Math.Max(Defs.Abilities[a].Cost, u.Side == Side.Player ? Ap : EnemyAp),
            Ability.Step => Defs.Abilities[a].Cost + (u.Shackled > 0 ? 1 : 0),
            _ => Defs.Abilities[a].Cost,
        };

        public IEnumerable<Ability> AbilitiesOf(Unit u) =>
            u.Born == Side.Player && Defs.HasAbilities(u.Kind)
                ? new[] { Defs.White(u.Kind), Defs.Black(u.Kind) }.Concat(Defs.Abilities.Where(a => a.Value.Innate && a.Value.Owner == u.Kind).Select(a => a.Key)) : Array.Empty<Ability>();

        // Why it can't be used now; null when it can.
        public string AbilityBlock(Unit u, Ability a)
        {
            if (Level(a) == 0) return "Ещё не открыта";
            if (!CanAct(u)) return u.Exhausted > 0 ? "Выдохся" : u.Stunned > 0 ? "Оглушён" : "Не твой ход";
            if (a == Ability.Explosion && ExplosionUsed || a == Ability.Submit && SubmitUsed) return "Раз за зал";
            if (Resting(u, a) > 0) return "Перезарядка: " + Resting(u, a) + " х.";
            if (a == Ability.Sacrifice && Units.Count(x => x.Alive && x.Born == Side.Player && x.Kind != Kind.King) == 1) return "Герцог останется один";
            if (Ap < AbilityCost(u, a)) return "Мало ОД";
            if (AbilityTargets(u, a).Count == 0) return "Нет цели";
            return null;
        }

        // Turns until the ability can be used again: several different ones may go in one turn, each then rests.
        public int Resting(Unit u, Ability a) => u.RestTill.TryGetValue(a, out int t) ? Math.Max(0, t - Turn) : 0;

        public List<Cell> AbilityTargets(Unit u, Ability a)
        {
            int lvl = Level(a);
            switch (a)
            {
                case Ability.Heal: return Alive(Side.Player).Where(t => t.Hp < t.MaxHp).Select(t => t.Cell).ToList();
                case Ability.Order: return Alive(Side.Player).Where(t => t != u).Select(t => t.Cell).ToList();
                case Ability.Aggro: return AggroTargets(u).Any() ? new List<Cell> { u.Cell } : new List<Cell>();
                case Ability.Stun: return Alive(Side.Enemy).Where(t => t.Cell.Near(u.Cell) <= 2 && Sees(u.Cell, t.Cell) && !t.StunImmune && t.Stunned == 0 && !t.Cloaked && t.Kind != Kind.Incubator).Select(t => t.Cell).ToList();
                case Ability.Ricochet: return AttackOptions(u).Select(o => o.target.Cell).Concat(Banks(u)).ToList();
                case Ability.Explosion:
                    return Cells().Where(c => c.Near(u.Cell) <= ExplosionRange && !Board.IsBlocked(c) && Sees(u.Cell, c)
                        && Alive(Side.Enemy).Any(e => e.Cell.Distance(c) <= BlastRadius)
                        && (lvl > 1 || King == null || King.Cell.Distance(c) > BlastRadius)).ToList();
                case Ability.Gallop: return new List<Cell> { u.Cell };
                case Ability.Submit: return Alive(Side.Enemy).Where(t => t.Cell.Near(u.Cell) == 1 && !Defs.Boss(t.Kind) && t.Stunned == 0 && !t.Cloaked).Select(t => t.Cell).ToList();
                case Ability.Trample: return MoveOptions(u);
                case Ability.Sacrifice: return new List<Cell> { u.Cell };
                case Ability.Call: return relics.Keys.Where(Free).OrderBy(c => c.Distance(u.Cell)).Take(1).ToList();
                case Ability.Step: return Tied(u, Around(u.Cell).Where(c => Free(c) && Board.CanStep(u.Cell, c)).ToList());
                case Ability.Dash:
                    var list = new List<Cell>();
                    foreach (var (dx, dy) in Straight)   // any way: the passages turn
                    {
                        var run = Slide(u.Cell, dx, dy, Defs.Value(a, lvl)).ToList();
                        for (int i = 1; i < run.Count; i++) list.Add(run[i]);
                    }
                    return Tied(u, list);
            }
            return new List<Cell>();
        }

        // The kiznaiver's thread holds.
        List<Cell> Tied(Unit u, List<Cell> cells)
        {
            var p = Partner(u);
            if (p != null) cells.RemoveAll(c => c.Near(p.Cell) > 2);
            return cells;
        }

        public IEnumerable<Unit> AggroTargets(Unit rook) =>
            Alive(Side.Enemy).Where(e => e.Cell.Near(rook.Cell) <= Defs.Value(Ability.Aggro, Math.Max(1, Level(Ability.Aggro))) && e.Kind != Kind.Incubator);

        // Empty cells on the bishop's lines that a ricochet can bounce off into an enemy it sees from there.
        IEnumerable<Cell> Banks(Unit u)
        {
            if (u.Kind != Kind.Bishop) yield break;
            foreach (var (dx, dy) in Diagonal)
            {
                var c = u.Cell;
                for (int far = BounceRange; far > 0; far--)   // into the ground no farther than a bounce flies
                {
                    var n = c.Plus(dx, dy);
                    if (!Board.InBounds(n) || Board.StopsSight(n) || At(n) != null) break;
                    if (!Board.IsHole(n) && Rebound(n) != null) yield return n;   // over a chasm it flies on; it bounces off stone
                    c = n;
                }
            }
        }

        public Unit Rebound(Cell from) => Alive(Side.Enemy).Where(t => !t.Cloaked && t.Cell.Near(from) <= BounceRange && Sees(from, t.Cell))
            .OrderBy(t => t.Cell.Near(from)).ThenBy(t => t.Cell.Distance(from)).ThenBy(t => t.Id).FirstOrDefault();

        // Where a ricochet goes after its first target (for the screen's line too).
        public List<Unit> BounceChain(Unit first, int bounces, Side side)
        {
            if (first == null) return new List<Unit>();
            var chain = new List<Unit> { first };
            for (int i = 0; i < bounces; i++)
            {
                var last = chain[chain.Count - 1];
                var next = Alive(side).Where(t => !chain.Contains(t) && !t.Cloaked && !(side == Side.Player && t.Kind == Kind.King) && t.Cell.Near(last.Cell) <= BounceRange && Sees(last.Cell, t.Cell))
                    .OrderBy(t => t.Cell.Near(last.Cell)).ThenBy(t => t.Cell.Distance(last.Cell)).ThenBy(t => t.Id).FirstOrDefault();
                if (next == null) break;
                chain.Add(next);
            }
            return chain;
        }

        // Whom a ricochet aimed at this cell hits, in order: the one standing there, or off the empty cell the first it finds.
        public List<Unit> RicochetChain(Cell at) => At(at) is { } t ? BounceChain(t, RicochetBounces, Side.Enemy) : BounceChain(Rebound(at), RicochetBounces - 1, Side.Enemy);

        public int RicochetDamage(Unit u) => Defs.Value(Ability.Ricochet, 1) + u.OrderBonus + u.TurnBonus;
        public int RicochetBounces => Level(Ability.Ricochet) > 1 ? 2 : 1;

        // No wall between two cells (figures don't count).
        public bool Sees(Cell a, Cell b)
        {
            int dx = b.X - a.X, dy = b.Y - a.Y, n = Math.Max(Math.Abs(dx), Math.Abs(dy)) * 4;
            for (int i = 1; i < n; i++)
            {
                var p = new Cell((int)Math.Floor(a.X + dx * i / (double)n + 0.5), (int)Math.Floor(a.Y + dy * i / (double)n + 0.5));
                if (!p.Equals(a) && !p.Equals(b) && Board.InBounds(p) && Board.StopsSight(p)) return false;
            }
            return true;
        }

        public IEnumerable<Cell> Cells()
        {
            for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) yield return new Cell(x, y);
        }

        public bool TryAbility(Unit u, Ability a, Cell at)
        {
            if (!AbilitiesOf(u).Contains(a) || AbilityBlock(u, a) != null || !AbilityTargets(u, a).Contains(at)) return false;
            int cost = AbilityCost(u, a);
            Ap -= cost;
            if (Defs.Cooldown(a) > 0) u.RestTill[a] = Turn + Defs.Cooldown(a);
            int lvl = Level(a), v = Defs.Value(a, lvl);
            var t = At(at);
            Emit(Ev.Say, u, null, 0, Defs.Abilities[a].Name);
            switch (a)
            {
                case Ability.Heal: foreach (var x in WithPartner(t).ToList()) { HealUnit(x, v); x.HealNext += v; } break;
                case Ability.Order: foreach (var x in WithPartner(t).ToList()) { x.OrderBonus = v; Emit(Ev.Status, x, u, 0, "+" + v + " к атаке"); } break;
                case Ability.Aggro:
                    foreach (var e in AggroTargets(u).ToList()) { e.AggroBy = u.Id; Emit(Ev.Status, e, u, 0, "Агро"); }
                    if (lvl > 1) u.Guard = true;
                    break;
                case Ability.Stun:
                    foreach (var x in WithPartner(t).ToList()) StunUnit(x);
                    if (v > 0) Damage(u, t, v + u.TurnBonus);
                    break;
                case Ability.Ricochet:
                    if (t == null)
                    {   // off the empty cell: the first enemy it finds from there takes the full blow
                        var shot = Emit(Ev.Shot, u, null, 0);
                        shot.From = u.Cell; shot.To = at;
                        Ricochet(u, Rebound(at), RicochetDamage(u), RicochetBounces - 1, Side.Enemy, at);
                    }
                    else Ricochet(u, t, RicochetDamage(u), RicochetBounces, Side.Enemy);
                    u.OrderBonus = 0;
                    break;
                case Ability.Explosion:
                    ExplosionUsed = true;
                    Explode(u, at, Defs.ExplosionDamage(cost) + u.TurnBonus, lvl > 1);
                    u.Exhausted = 3;   // this turn's end doesn't count: two whole turns lying down
                    if (u.Alive) Emit(Ev.Status, u, null, 0, "Выдохся");
                    break;
                case Ability.Gallop: u.FreeMoves = v; Emit(Ev.Status, u, null, 0, v + (v > 4 ? " бесплатных ходов" : " бесплатных хода")); break;
                case Ability.Submit:
                    SubmitUsed = true;
                    t.Side = Side.Player;
                    t.Intents.Clear();
                    t.AggroBy = -1;
                    t.Attacked = t.UsedAbility = false;
                    Emit(Ev.Status, t, u, 0, "Подчинён");
                    break;
                case Ability.Trample:
                    MoveTo(u, at);
                    Emit(Ev.Blast, u, null, 0, "", Around(at).ToArray());
                    foreach (var e in Alive(Side.Enemy).Where(e => e.Cell.Near(at) == 1).ToList())
                    {
                        Damage(u, e, v + u.TurnBonus);
                        if (e.Alive && e.Kind != Kind.Incubator) Push(e, e.Cell.X - at.X, e.Cell.Y - at.Y);
                    }
                    break;
                case Ability.Sacrifice:
                    u.Reincarnation = false;
                    u.Hp = 0;
                    Die(u, null);
                    Ap = Math.Min(Defs.ApMax, Ap + v);
                    Emit(Ev.Ap, u, null, v, "+" + v + " ОД");
                    break;
                case Ability.Dash:
                case Ability.Step: MoveTo(u, at); CheckHeir(u); break;
                case Ability.Call: MoveTo(u, at, Ev.Swap); CheckHeir(u); break;
            }
            CheckEnd();
            return true;
        }

        void StunUnit(Unit x)
        {
            if (x.StunImmune) return;
            x.Stunned = 1;
            Emit(Ev.Status, x, null, 0, "Оглушён");
        }

        void Ricochet(Unit by, Unit first, int damage, int bounces, Side side, Cell? bank = null)
        {
            var chain = BounceChain(first, bounces, side);
            var from = bank ?? by.Cell;
            for (int i = 0; i < chain.Count; i++)
            {
                var e = Emit(i == 0 && bank == null ? Ev.Shot : Ev.Bounce, by, chain[i], i == 0 ? damage : damage / 2);
                e.From = from; e.To = chain[i].Cell;
                from = chain[i].Cell;
                Damage(by, chain[i], i == 0 ? damage : damage / 2);
            }
        }

        void Explode(Unit by, Cell centre, int damage, bool sparesOwn)
        {
            var e = Emit(Ev.Blast, by, null, damage, "Взрыв!", Cells().Where(c => c.Distance(centre) <= BlastRadius && !Board.IsBlocked(c)).ToArray());
            e.To = centre;
            settling = true;   // everyone in it is hit before the fight is judged
            foreach (var t in Units.Where(t => t.Alive && t.Cell.Distance(centre) <= BlastRadius && !(sparesOwn && t.Side == by.Side)).ToList())
                Damage(by, t, damage);
            settling = false;
            CheckEnd();
        }

        IEnumerable<Cell> Around(Cell c) => All.Select(d => c.Plus(d.dx, d.dy)).Where(n => Board.InBounds(n) && !Board.IsBlocked(n));

        void Push(Unit u, int dx, int dy)
        {
            var to = u.Cell.Plus(Math.Sign(dx), Math.Sign(dy));
            if (Free(to) && Board.Level(to) <= Board.Level(u.Cell)) MoveTo(u, to, Ev.Push);
        }

        // ---- items

        // Cells the player may point an item at; two-step items (teleport) first pick the figure.
        public List<Cell> ItemTargets(ItemId item)
        {
            var own = Alive(Side.Player).ToList();
            switch (item)
            {
                case ItemId.Hammer: return own.Where(u => u.Hp < u.MaxHp).Select(u => u.Cell).ToList();
                case ItemId.Shackles: return Alive(Side.Enemy).Where(u => u.Kind != Kind.Incubator && !u.Cloaked).Select(u => u.Cell).ToList();
                case ItemId.Stick: return own.SelectMany(u => ShotTargets(u.Cell, Far, Side.Player)).Select(u => u.Cell).Distinct().ToList();
                case ItemId.Teleport: return own.Where(u => TeleportCells(u).Count > 0).Select(u => u.Cell).ToList();
                case ItemId.Sands: return history.Count > 0 && King != null ? new List<Cell> { King.Cell } : new List<Cell>();
                case ItemId.Kiznaiver:
                    return Units.Where(u => u.Alive && LinkPartner(u) != null).Select(u => u.Cell).ToList();
                case ItemId.Reincarnation: return Turn == 1 ? own.Where(u => !u.Reincarnation).Select(u => u.Cell).ToList() : new List<Cell>();
                default: return own.Select(u => u.Cell).ToList();
            }
        }

        public List<Cell> TeleportCells(Unit u)
        {
            var p = Partner(u);
            return Cells().Where(c => Free(c) && c.Near(u.Cell) <= 6 && (p == null || c.Near(p.Cell) <= 2)).ToList();
        }

        // The king is never linked: someone else's wound would kill him.
        public Unit LinkPartner(Unit u)
        {
            if (u.Kind == Kind.King || u.LinkTurns > 0) return null;
            return Alive(u.Side).Where(o => o != u && o.Kind != Kind.King && o.LinkTurns == 0 && o.Cell.Near(u.Cell) <= 2)
                .OrderBy(o => o.Cell.Near(u.Cell)).ThenBy(o => o.Cell.Distance(u.Cell)).ThenBy(o => o.Id).FirstOrDefault();
        }

        public IEnumerable<Unit> ShotTargets(Cell from, int range, Side shooter)
        {
            foreach (var (dx, dy) in All)
            {
                var t = FirstOnLine(from, dx, dy, range);
                if (t != null && t.Side != shooter && !t.Cloaked) yield return t;
            }
        }

        Unit FirstOnLine(Cell from, int dx, int dy, int range)
        {
            var c = from;
            for (int i = 0; i < range; i++)
            {
                c = c.Plus(dx, dy);
                if (!Board.InBounds(c) || Board.StopsSight(c)) return null;
                var t = At(c);
                if (t != null) return t;
            }
            return null;
        }

        public string ItemBlock(ItemId item)
        {
            if (!Items.Contains(item)) return "Нет предмета";
            if (Phase != Phase.Player) return "Не твой ход";
            if (Ap < Defs.ItemCost) return "Мало ОД";
            if (item == ItemId.Reincarnation && Turn > 1) return "Только на 1 ходу";
            return ItemTargets(item).Count == 0 ? "Нет цели" : null;
        }

        public bool TryItem(ItemId item, Cell at, Cell to = default)
        {
            if (ItemBlock(item) != null || !ItemTargets(item).Contains(at)) return false;
            var t = At(at);
            if (item == ItemId.Teleport && !TeleportCells(t).Contains(to)) return false;
            Ap -= Defs.ItemCost;
            Items.Remove(item);
            Apply(item, Side.Player, t, to);
            if (item == ItemId.Teleport && t != null) CheckHeir(t);
            CheckEnd();
            return true;
        }

        // One code for both sides.
        void Apply(ItemId item, Side by, Unit t, Cell to = default, Unit user = null)
        {
            Emit(Ev.Item, t ?? user, user, (int)item, Defs.Items[item].Name);
            switch (item)
            {
                case ItemId.Hammer: foreach (var x in WithPartner(t).ToList()) HealUnit(x, 6); break;
                case ItemId.Shackles: foreach (var x in WithPartner(t).ToList()) { x.Shackled = 2; Emit(Ev.Status, x, null, 0, "Кандалы"); } break;
                case ItemId.Inspiration: foreach (var x in WithPartner(t).ToList()) { x.TurnBonus += 2; Emit(Ev.Status, x, null, 0, "+2 урона"); } break;
                case ItemId.Cloak: foreach (var x in WithPartner(t).ToList()) { x.Cloaked = true; Emit(Ev.Status, x, null, 0, "Спрятан"); } break;
                case ItemId.Thorns: foreach (var x in WithPartner(t).ToList()) { x.Thorns = true; Emit(Ev.Status, x, null, 0, "Острые углы"); } break;
                case ItemId.Reincarnation: foreach (var x in WithPartner(t).ToList()) { x.Reincarnation = true; Emit(Ev.Status, x, null, 0, "Реинкарнация"); } break;
                case ItemId.Teleport: MoveTo(t, to, Ev.Swap); break;
                case ItemId.Kiznaiver:
                    var p = LinkPartner(t);
                    if (p == null) break;
                    t.LinkId = p.Id; p.LinkId = t.Id;
                    t.LinkTurns = p.LinkTurns = 2;
                    Emit(Ev.Status, t, p, 0, "Связаны");
                    Emit(Ev.Status, p, t, 0, "Связаны");
                    break;
                case ItemId.Stick:
                    var shooter = user ?? Alive(Side.Player).First(u => ShotTargets(u.Cell, Far, Side.Player).Contains(t));
                    var e = Emit(Ev.Shot, shooter, t, 4);
                    e.To = t.Cell;
                    Damage(shooter, t, 4);   // a kill gives its point as every finishing blow does
                    break;
                case ItemId.Sands: Rewind(); break;
            }
        }
    }
}
