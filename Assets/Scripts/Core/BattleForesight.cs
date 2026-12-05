using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    // How the enemies read the player. Before they move they try each way of fighting on a copy of the fight, let the
    // player answer on it as well as he can (blows and abilities alike), and take the way that leaves him the least.
    public sealed partial class Battle
    {
        public sealed class Stance
        {
            public string Name;
            public double Care = 1, Spread;   // how much they fear the player's blows; how far apart they keep
            public bool Gather;               // nobody walks alone into reach
        }

        public static readonly Stance[] Stances =
        {
            new() { Name = "как обычно" },
            new() { Name = "осторожно", Care = 2.5, Gather = true },
            new() { Name = "напролом", Care = 0.3 },
            new() { Name = "врассыпную", Spread = 2.5 },
        };

        Stance stance = Stances[0];
        bool foresight;   // a copy that only weighs: it doesn't look ahead itself
        public static bool Foresee = true;   // ponytail: a global switch, only for the tests that play hundreds of whole runs
        public const int ForesightDice = 6;   // the throw the player is expected to get

        // What the enemies expect the player to do on their chosen way, and what they chose: for the mind above and the tests.
        public string Foreseen { get; private set; } = "";
        // The very first thing the player is expected to do next turn, shown to him as the Lich's guess: who, and where to.
        public (int who, Cell at)? ForeseenMove { get; private set; }
        public int ForeseenTurn { get; private set; } = -1;
        (int, Cell)? firstMove;
        public Stance Chosen => stance;

        // A copy to think on: its own units, dice and log; nothing on the screen moves.
        Battle Sim(int seed)
        {
            var b = (Battle)MemberwiseClone();
            b.Units = Units.Select(u => u.Clone()).ToList();
            b.Log = new List<BattleEvent>();
            b.history = new List<Snapshot>();
            b.Random = new Random(seed);
            b.Items = new List<ItemId>(Items);
            b.CaptainItems = new List<ItemId>(CaptainItems);
            b.fallen = new List<Cell>(fallen);
            b.relics = new Dictionary<Cell, Kind>(relics);
            b.reviving = new List<int>(reviving);
            b.rising = new List<Cell>(rising);
            b.checking = new HashSet<int>(checking);
            b.obeyed = new HashSet<int>(obeyed);
            b.threats = new();
            b.QueenMoves = new List<Ability>(QueenMoves);
            b.DiceMin = b.DiceMax = ForesightDice;
            b.foresight = true;
            return b;
        }

        // Each way played out on a copy: the enemies' move, the player's best answer, the checks that land after it.
        (Stance, Dictionary<int, EnemyOption>) Think(Dictionary<int, EnemyOption> orders)
        {
            if (!Alive(Side.Player).Any() || !Alive(Side.Enemy).Any()) return (Stances[0], orders);
            Stance best = Stances[0];
            double bestHarm = double.MinValue;
            List<string> expected = null;
            (int, Cell)? guess = null;
            foreach (var st in Stances)
            {
                var (harm, said, move) = Rollout(st, orders);
                expected ??= said;
                if (harm > bestHarm + 0.5) { bestHarm = harm; best = st; guess = move; }   // a tie keeps the plainer way
                else if (st == Stances[0]) guess = move;
            }
            Foreseen = string.Join(", ", expected);
            ForeseenMove = guess;
            ForeseenTurn = Turn + 1;
            if (best != Stances[0]) Lich(Taunt(best, expected));
            else if (Feared.Take(2).Select(n => "«" + n + "»").FirstOrDefault(expected.Contains) is { } trick)
                Lich(trick + " уже у тебя в пальцах. Я подожду.");   // the plain way already keeps clear of it: still, he should know it was read
            return (best, orders);
        }

        // One way played out: the enemies' move, the player's best answer, the checks that land after it. How good for
        // the enemies, and what the player used.
        (double harm, List<string> said, (int, Cell)? move) Rollout(Stance st, Dictionary<int, EnemyOption> orders)
        {
            var s = Sim(Turn * 7919 + EnemyAp * 31 + Units.Count);   // the real dice stay untouched
            s.stance = st;
            s.EnemyMoves(orders);
            var said = s.Phase == Phase.Player ? s.PlayerAnswers() : new List<string>();
            var move = s.firstMove;
            if (s.Phase == Phase.Player) s.EnemyStrikes();
            return (Harm(s), said, move);
        }

        // For the mind above: each way played out.
        public List<string> Forecast()
        {
            if (Phase != Phase.Enemy || foresight || !Alive(Side.Player).Any()) return new List<string>();
            return Stances.Select(st =>
            {
                var (harm, said, _) = Rollout(st, null);
                return "если враги пойдут «" + st.Name + "», игрок ответит: " + (said.Count > 0 ? string.Join(", ", said) : "ничем опасным") + "; итог для тебя " + (int)Math.Round(harm) + " (больше — лучше)";
            }).ToList();
        }

        // The ability he is likeliest to hurt them with, named; the worst first.
        static readonly string[] Feared = { "Взрыв", "Рикошет", "Топот", "Стан", "Приказ", "Галоп", "Рывок", "Шаг", "Лечение" };

        static string Taunt(Stance chosen, List<string> expected)
        {
            string skill = Feared.Select(n => "«" + n + "»").FirstOrDefault(expected.Contains);
            string seen = skill != null ? skill + " уже у тебя в пальцах. " : expected.Count > 0 ? (expected[0].StartsWith("удар по ") ? "Ты смотришь на цель: " + expected[0].Substring(8) : "Ты задумал: " + expected[0]) + ". " : "";
            return seen + (chosen.Spread > 0 ? "Рассыпьтесь. Пусть бьёт в пустоту." : chosen.Gather ? "Назад. Пусть сам придёт к нам." : "У него пустые руки. Вперёд.");
        }

        // How much worse the player is off in the copy than now, by the enemies' count.
        double Harm(Battle s)
        {
            if (s.Phase == Phase.Lost) return 1000;
            double h = s.Phase == Phase.Won ? -1000 : 0;
            foreach (var u in Units.Where(u => u.Alive))
            {
                var t = s.Get(u.Id);
                bool dead = t == null || !t.Alive;
                int lost = u.Hp - (dead ? 0 : t.Hp);
                if (u.Born == Side.Player) h += lost + (dead ? (u.Kind == Kind.King ? 500 : 12) : 0);
                else h -= lost + (dead ? (u.Kind is Kind.Queen or Kind.Captain or Kind.Incubator or Kind.Algorithm ? 20 : 8) : 0);
            }
            h += 3 * s.Units.Count(x => x.Alive && x.Born == Side.Enemy && Get(x.Id) == null);   // the brood, the raised
            if (s.Check) h += 4;
            return h;
        }

        // ---- the player, as the enemies imagine him

        // A good player's turn: each step the thing that hurts the enemies most, a move first if need be. What he used, in words.
        List<string> PlayerAnswers()
        {
            var said = new List<string>();
            firstMove = null;
            for (int step = 0; step < 10 && Phase == Phase.Player && Ap > 0; step++)
            {
                var (act, what) = BestChoice(-1, true);
                int before = Log.Count;
                if (act == null || !act(this)) break;
                if (firstMove == null && Log.Skip(before).FirstOrDefault(x => x.Type is Ev.Attack or Ev.Shot or Ev.Move && Get(x.Unit) is { Born: Side.Player }) is { } e)
                    firstMove = (e.Unit, e.Type == Ev.Move ? e.To : Get(e.Other)?.Cell ?? e.To);
                if (what != null && !said.Contains(what)) said.Add(what);
            }
            return said;
        }

        (Func<Battle, bool> act, string what) BestChoice(int only, bool enablers)
        {
            double now = Score(), best = 0.6;
            (Func<Battle, bool>, string) pick = (null, null);
            foreach (var c in Choices(only, enablers).ToList())
            {
                var t = Sim(Turn);
                int ap = t.Ap;
                if (!c.act(t)) continue;
                double gain = t.Score() - now;
                if (c.follower >= 0 && t.Phase == Phase.Player)   // a step that only opens the way: worth what it opens
                {
                    var (next, _) = t.BestChoice(c.follower, false);
                    var u = t.Sim(Turn);
                    if (next == null || !next(u)) continue;
                    gain = u.Score() - now;
                }
                gain -= 0.3 * Math.Max(0, ap - t.Ap);   // the points matter: a cheaper way to the same is better
                if (gain > best) { best = gain; pick = (c.act, c.what); }
            }
            return pick;
        }

        // The player's count: the enemies' wounds and deaths, his own, and the checks on his king.
        double Score()
        {
            if (Phase == Phase.Won) return 1000;
            double s = 0;
            foreach (var u in Units)
            {
                double hurt = u.Alive ? u.MaxHp - u.Hp : u.MaxHp + (u.Born == Side.Enemy ? 10 : 15);
                s += u.Born == Side.Enemy ? hurt : -0.8 * hurt;
            }
            return s - 6 * Checkers().Count;
        }

        // Everything worth weighing: a blow or an ability, from where the figure stands or after one move. Follower: who
        // strikes after an ability that only opens the way (a gallop, a dash, an order).
        IEnumerable<(Func<Battle, bool> act, string what, int follower)> Choices(int only, bool enablers)
        {
            var list = new List<(Func<Battle, bool>, string, int)>();
            foreach (var h in Alive(Side.Player).Where(u => CanAct(u) && (only < 0 || u.Id == only)).ToList())
            {
                int id = h.Id;
                var home = h.Cell;
                var spots = new List<Cell?> { null };
                if (Ap >= MoveCost(h) + 1) spots.AddRange(MoveOptions(h).Select(c => (Cell?)c));
                foreach (var spot in spots)
                {
                    if (spot is { } c) h.Cell = c;
                    if (!h.Attacked && h.Kind != Kind.King)
                        foreach (var (t, _) in AttackOptions(h)) { int tid = t.Id; list.Add((b => Go(b, id, spot) && b.TryAttack(b.Get(id), b.Get(tid)), "удар по " + t.Def.Name, -1)); }
                    foreach (var a in AbilitiesOf(h))
                    {
                        bool opens = a is Ability.Gallop or Ability.Dash or Ability.Step or Ability.Order;
                        if (spot != null && a is not (Ability.Stun or Ability.Ricochet)) continue;   // the rest don't care where he stood
                        if (opens && !enablers || AbilityBlock(h, a) != null) continue;
                        foreach (var at in Aims(h, a))
                        {
                            var cell = at;
                            int follower = !opens ? -1 : a == Ability.Order ? At(cell)?.Id ?? -1 : id;
                            if (opens && follower < 0) continue;
                            list.Add((b => Go(b, id, spot) && b.TryAbility(b.Get(id), a, cell), "«" + Defs.Abilities[a].Name + "»", follower));
                        }
                    }
                    if (h.Kind == Kind.King && spot != null && Check) list.Add((b => Go(b, id, spot), null, -1));   // out of check
                    h.Cell = home;
                }
            }
            return list;
        }

        static bool Go(Battle b, int id, Cell? spot) => spot is not { } c || b.TryMove(b.Get(id), c);

        // The targets worth trying, not every cell there is.
        IEnumerable<Cell> Aims(Unit h, Ability a)
        {
            // ponytail: the bounce off an empty cell isn't foreseen (too many cells to try on every step); add when the
            // enemy turn has time to spare
            if (a == Ability.Ricochet) return AttackOptions(h).Select(o => o.target.Cell);
            var all = AbilityTargets(h, a);
            int Foes(Cell c, int r) => Alive(Side.Enemy).Count(e => e.Cell.Distance(c) <= r);
            switch (a)
            {
                case Ability.Heal: return all.Select(c => At(c)).Where(t => t != null).OrderBy(t => t.Hp - t.MaxHp).Take(1).Select(t => t.Cell);
                case Ability.Explosion: return all.OrderByDescending(c => Foes(c, BlastRadius)).Take(2);
                case Ability.Trample: return all.Where(c => Foes(c, 1) > 0).OrderByDescending(c => Foes(c, 1)).Take(3);
                case Ability.Order: return all.Where(c => At(c) is { Kind: not Kind.King } t && CanAct(t) && !t.Attacked).Take(4);
                case Ability.Dash: case Ability.Step: return all.Take(12);
                case Ability.Stun: case Ability.Gallop: return all;
                default: return Array.Empty<Cell>();   // the subduing, the taunt, the sacrifice: too twisted to foresee
            }
        }
    }
}
