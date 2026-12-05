using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    public enum Stage { Start, Battle, Spoils, Doors, Auction, Won, Lost, Decoded }   // decoded: the secret end is open
    public enum Reward { Gold, Chest, Ability }

    public sealed class RosterSlot
    {
        public readonly Kind Kind;
        public int Hp;
        public RosterSlot(Kind kind) { Kind = kind; Hp = Defs.Kinds[kind].Hp; }
    }

    // One run: six halls, each with its own trick and master: the watch, the brood, the crypt -> auction -> the armoury, the Death Knight, the Queen.
    public sealed class Run
    {
        public const int SecretHall = 7;   // the Algorithm's own: only for one it could not write down
        public const int StartGold = 6, WinGold = 8, DoorGold = 12, LastHall = 6, DeclineGold = 6, SkullPoints = 2;
        public readonly Random Random;
        public readonly Dictionary<Ability, int> Levels = new();
        public readonly List<Ability> Learned = new();      // opened or improved in this run, in order: the Queen's moves
        public readonly HashSet<Ability> Recorded = new();  // used at least once: the Lich has seen it (only for the screen)
        public int Kills { get; private set; }   // the run told at its end: enemies destroyed, own figures fallen, turns played
        public int Fallen { get; private set; }
        public int Turns { get; private set; }
        public readonly Dictionary<string, int> Uses = new();   // how often each ability was used in the run: the Lich's last word
        public readonly Dictionary<Kind, int> KillsBy = new();   // whose blows took the enemies: the player's portrait at the end
        public readonly Dictionary<Ability, int> TaughtIn = new();   // the hall each one was learned in (the Queen's card tells it)
        public const int Seal = 3;   // used this often, an ability is the Lich's too: the Queen answers with it

        // The abilities the Lich has written down by watching: used Seal times or more in the run.
        public List<Ability> Sealed => Defs.Abilities.Where(p => Uses.TryGetValue(p.Value.Name, out int n) && n >= Seal).Select(p => p.Key).ToList();

        // How the player played, in a word, and the figure that took the most.
        public string Portrait()
        {
            var (fav, _) = Favourite();
            string style = fav == "Лечение" ? "Целитель" : Uses.TryGetValue("Жертва", out int s) && s >= 2 ? "Жертвенник" : Fallen == 0 ? "Бережливый"
                : Kills >= Math.Max(1, Turns) ? "Агрессор" : "Тактик";
            var best = KillsBy.OrderByDescending(p => p.Value).Select(p => (Kind?)p.Key).FirstOrDefault();
            return "Твой стиль: " + style + (best is { } k ? ". Больше всех врагов взял " + Defs.Kinds[k].Name + " (" + KillsBy[k] + ")." : ".");
        }

        // The trick the player leaned on most, and how often.
        public (string name, int times) Favourite() => Uses.Count == 0 ? (null, 0) : Uses.OrderByDescending(p => p.Value).Select(p => (p.Key, p.Value)).First();
        public readonly List<ItemId> Items = new();
        public readonly List<ItemId> CaptainItems = new();
        public readonly List<RosterSlot> Roster = new()
        { new(Kind.Rook), new(Kind.Knight), new(Kind.Bishop), new(Kind.King), new(Kind.Pawn), new(Kind.Pawn) };
        static readonly int[] Columns = { 1, 2, 5, 4, 3, 5 };   // where each stands first

        public int Hall { get; private set; } = 1;

        // The halls of a run, in order.
        public static readonly int[] Trial = { 1, 2, 3, 4, 5, 6 };
        public int[] Route { get; } = Trial;
        public bool ForceSecret;   // the demo's key: the secret end without the condition

        // The secret end opens for one the Lich could not write down: no ability used Seal times in the whole run.
        public bool Unreadable => Favourite().times < Seal;

        public void EnterSecret() { if (Stage == Stage.Decoded) Hall = SecretHall; }

        // The demo's key: from the title straight to the decoding, the squad as it starts.
        public void JumpToSecret() { if (Stage != Stage.Start) return; ForceSecret = true; Stage = Stage.Decoded; }

        public Mind Mind { get; set; } = Mind.Master;   // how well the Lich plays: the same enemies at every level, a different mind
        public int Step => Math.Max(0, Array.IndexOf(Route, Hall));                         // halls behind on this route
        public int HallsCleared => Stage == Stage.Won || Hall > LastHall ? Route.Length : Step;   // in the hidden hall the whole route is behind
        public int Gold { get; private set; } = StartGold;
        public Stage Stage { get; private set; } = Stage.Start;
        public Reward HallReward { get; private set; } = Reward.Chest;   // what the current hall gives
        public Battle Battle { get; private set; }
        public Auction Auction { get; private set; }
        public List<ItemId> Found { get; } = new();        // spoils to show
        public List<Ability> Offers { get; private set; }   // abilities to choose one of; empty when there are none
        public List<Reward> Doors { get; private set; } = new();
        public int SkullDoor { get; private set; } = -1;   // which door has the skull: more enemies, twice the reward
        public bool Skull { get; private set; }            // the current hall is behind it
        int morePicks;                                     // abilities still to choose after this one

        public readonly int Seed;

        public Run(int seed)
        {
            Seed = seed;
            Random = new Random(seed);
            foreach (var a in Defs.Abilities) Levels[a.Key] = a.Value.White ? 1 : 0;
            Offers = Pick(Defs.Abilities.Keys.Where(a => !Defs.Abilities[a].White).ToList(), 3);
        }

        List<T> Pick<T>(List<T> from, int n) => from.OrderBy(_ => Random.Next()).Take(n).ToList();

        // A closed ability opens, an open one improves.
        public void Learn(Ability a)
        {
            Levels[a] = Math.Min(2, Levels[a] + 1);
            if (!Learned.Contains(a)) Learned.Add(a);
            if (!TaughtIn.ContainsKey(a)) TaughtIn[a] = Hall;
        }

        public bool Choose(Ability a)
        {
            if (!Offers.Contains(a)) return false;
            Offers = morePicks-- > 0 ? AbilityOffers(3).Where(x => x != a).ToList() : new List<Ability>();
            if (Offers.Count == 0) morePicks = 0;
            Learn(a);
            return true;
        }

        // The Queen learns whatever the player does: the player may give the ability up for gold.
        public bool Decline()
        {
            if (Offers.Count == 0) return false;
            Offers = new List<Ability>();
            morePicks = 0;
            Gold += DeclineGold;
            return true;
        }

        // ---- halls

        public static string HallName(int hall) => hall switch
        {
            1 => "Сторожевой зал", 2 => "Логово инкубатора", 3 => "Костяной склеп", 4 => "Оружейная скупщика", 5 => "Застава Рыцаря смерти", 6 => "Тронный зал Герцогини", _ => "Чертог Архилича",
        };

        // What makes the hall unlike the others, told when it opens.
        public static string HallRule(int hall) => hall switch
        {
            1 => "Пока жив Старший дозорный, каждые 3 хода приходит Костолом",
            2 => "Пещера в лужах слизи: их не пройти, но выстрел летит над ними. Логово кишит отродьями",
            3 => "Тесные камеры и узкие проходы. Жрица поднимает мёртвых из могил; встань на могилу — запечатаешь",
            4 => "Ряды ящиков. Скупщик бьёт вещами, которые ты не купил",
            5 => "Застава над пропастью: к Рыцарю смерти ведут два моста. Через ход он заносит косу",
            6 => "Колоннада и трон. Кто падёт рядом с Герцогиней, встанет её скелетом",
            _ => "Твой отряд против чёрных двойников. Архилич владеет всеми твоими приёмами",
        };

        // Which of a hall's maps this run fights in: 0 the hand-made one, 1.. the generated ones (Tools/halls.py).
        public int Variant(int count) => count <= 1 ? 0 : (int)((uint)(Seed * 31 + Hall * 7919) % (uint)count);

        // The enemies of a hall, new every time: what must be there, and the rest bought with the hall's points.
        public static readonly (Kind kind, int price)[] Recruits = { (Kind.Swordsman, 1), (Kind.Archer, 1), (Kind.Slime, 1), (Kind.Mage, 2) };

        public List<Kind> Muster(int hall)
        {
            var kinds = new List<Kind>();
            if (hall >= SecretHall)   // your own squad in black, the mind of magic as its king
                return new List<Kind> { Kind.Algorithm }.Concat(Roster.Where(r => r.Kind != Kind.King).Select(r => r.Kind switch
                    { Kind.Rook => Kind.ShadowRook, Kind.Knight => Kind.ShadowKnight, Kind.Bishop => Kind.ShadowBishop, _ => Kind.ShadowPawn })).ToList();
            int points = hall switch { 1 => 4, 2 => 3, 3 => 3, 4 => 3, 5 => 2, _ => 2 } + (Skull ? SkullPoints : 0);   // the first hall isn't a walk
            kinds.Add(Master(hall));
            while (points > 0)
            {
                var can = Recruits.Where(r => r.price <= points && (r.kind != Kind.Mage || hall >= 3)).ToList();
                var (kind, price) = can[Random.Next(can.Count)];
                kinds.Add(kind);
                points -= price;
            }
            return kinds;
        }

        // Each hall's own master: the mini-bosses, the Death Knight, the Queen.
        public static Kind Master(int hall) => hall switch
        {
            1 => Kind.Warden, 2 => Kind.Incubator, 3 => Kind.Necromancer, 4 => Kind.Captain, 5 => Kind.DeathKnight, 6 => Kind.Queen, _ => Kind.Algorithm,
        };

        // Where they wait: five to nine steps from the squad, apart from each other, the leader the farthest.
        static List<Cell> Posts(Grid board, HallPlan plan, Random rng, int n, bool near)
        {
            var from = new Cell(plan.StartX + plan.StartWidth / 2, plan.StartY);
            var steps = new Dictionary<Cell, int> { [from] = 0 };
            var queue = new Queue<Cell>();
            queue.Enqueue(from);
            while (queue.Count > 0) { var c = queue.Dequeue(); foreach (var x in board.Neighbours(c)) if (!steps.ContainsKey(x)) { steps[x] = steps[c] + 1; queue.Enqueue(x); } }
            // in the far part of the hall (the first halls: from a third of the way, into the fight at once), apart from each other
            int most = steps.Where(p => p.Key.Y >= plan.StartY + Battle.DeployRows).Select(p => p.Value).DefaultIfEmpty(10).Max();
            var posts = new List<Cell>();
            foreach (double part in near ? new[] { 0.35, 0.2, 0.0 } : new[] { 0.6, 0.45, 0.3, 0.0 })
            {
                int far = Math.Max(5, (int)(most * part));
                var pool = steps.Where(p => p.Value >= far && p.Key.Y >= plan.StartY + Battle.DeployRows).Select(p => p.Key).OrderBy(_ => rng.Next()).ToList();
                foreach (var c in pool) if (posts.Count < n && posts.All(o => o.Near(c) >= 2)) posts.Add(c);
                if (posts.Count >= n) break;
            }
            return posts.OrderByDescending(c => steps[c]).ToList();
        }

        public Battle Enter(Grid board, HallPlan plan = null)
        {
            plan ??= HallPlan.Plain(Hall);
            Stage = Stage.Battle;
            Offers = new List<Ability>();
            var b = new Battle(board, Random.Next(), Levels, Items, Hall == 4 ? CaptainItems : new List<ItemId>(), plan) { KingTargetsMax = Hall >= 2 ? 2 : 1, DiceMin = Defs.DiceMin, DiceMax = Defs.DiceMax, MindLevel = Mind };
            b.PlaceLamps();
            for (int i = 0; i < Roster.Count; i++)
            {
                var r = Roster[i];
                var cell = FreeInRow(b, plan.StartX + Columns[i], plan.StartY + (r.Kind == Kind.Pawn ? 1 : 0));
                b.Add(Side.Player, r.Kind, cell, r.Hp).Slot = i;
            }
            var kinds = plan.Fixed ? plan.Foes.Select(f => f.kind).ToList() : Muster(Hall);
            if (plan.Brood) kinds.AddRange(new[] { Kind.SmallSlime, Kind.SmallSlime });   // a slime den
            var posts = plan.Fixed ? plan.Foes.Select(f => f.cell).ToList() : Posts(board, plan, Random, kinds.Count, Hall <= 2);
            var own = plan.Foes.Where(f => f.kind == kinds[0]).Select(f => (Cell?)f.cell).FirstOrDefault();
            if (!plan.Fixed && own is { } seat && posts.Count > 0 && !posts.Skip(1).Contains(seat) && board.InBounds(seat) && !board.IsBlocked(seat))
                posts[0] = seat;   // the master where the hall's drawing seats him: the Queen at her throne, the knight on his dais
            else if (!plan.Fixed && kinds.Count > 1 && posts.Count == kinds.Count && kinds[0] == Kind.Incubator)
                (posts[0], posts[posts.Count / 2]) = (posts[posts.Count / 2], posts[0]);   // it never moves: midway, not in the farthest corner
            for (int i = 0; i < kinds.Count; i++)
                b.Add(Side.Enemy, kinds[i], i < posts.Count ? FreeInRow(b, posts[i].X, posts[i].Y) : FreeInRow(b, plan.Foes[0].cell.X, plan.Foes[0].cell.Y));
            if (Hall >= SecretHall)
                b.QueenMoves = Defs.Abilities.Keys.Where(a => Levels[a] > 0 && a is not (Ability.Step or Ability.Submit or Ability.Call)).ToList();   // all of yours
            if (Hall == LastHall)
            {
                b.QueenMoves = Learned.Concat(Sealed.Where(a => a is not (Ability.Step or Ability.Submit or Ability.Call))).Distinct().ToList();   // learned, and what she saw you repeat
                foreach (var q in b.Units.Where(u => u.Kind == Kind.Queen))
                    q.Counter = Math.Max(0, Learned.Count - 1);   // she opens with the last thing you learned
            }
            return Battle = b;
        }

        static Cell FreeInRow(Battle b, int x, int y)
        {
            foreach (int dx in new[] { 0, 1, -1, 2, -2, 3, -3, 4, -4, 5, -5 })
                if (b.Free(new Cell(x + dx, y))) return new Cell(x + dx, y);
            return new Cell(x, y);
        }

        public static (Kind, int, int)[] Wave(int hall) => hall switch
        {
            1 => new[] { (Kind.Swordsman, 2, 6), (Kind.Swordsman, 5, 6), (Kind.Archer, 4, 7) },
            2 => new[] { (Kind.Incubator, 4, 6), (Kind.Slime, 2, 6), (Kind.Archer, 6, 7) },
            3 => new[] { (Kind.Necromancer, 4, 7), (Kind.Swordsman, 2, 6), (Kind.Archer, 6, 7) },
            4 => new[] { (Kind.Captain, 4, 6), (Kind.Archer, 6, 7), (Kind.Mage, 1, 7) },
            5 => new[] { (Kind.DeathKnight, 4, 6), (Kind.Swordsman, 6, 6), (Kind.Archer, 2, 7) },
            _ => new[] { (Kind.Queen, 4, 6), (Kind.Swordsman, 6, 6) },
        };

        // Call when the battle is over.
        public void Finish()
        {
            if (Stage != Stage.Battle) return;
            if (Battle.Phase is Phase.Lost or Phase.Won)
            {
                Kills += Battle.Units.Count(u => u.Born == Side.Enemy && !u.Alive);
                Fallen += Battle.Units.Count(u => u.Born == Side.Player && !u.Alive);
                Turns += Battle.Turn;
                foreach (var e in Battle.Log.Where(e => e.Type == Ev.Say && Battle.Get(e.Unit) is { Born: Side.Player } && Defs.Abilities.Values.Any(a => a.Name == e.Text && !a.Innate)))   // the innate ones are no lesson: she never takes them
                    Uses[e.Text] = Uses.TryGetValue(e.Text, out int n) ? n + 1 : 1;
                foreach (var e in Battle.Log.Where(e => e.Type == Ev.Die && Battle.Get(e.Unit) is { Born: Side.Enemy } && Battle.Get(e.Other) is { Born: Side.Player }))
                {
                    var k = Battle.Get(e.Other).Kind;
                    KillsBy[k] = KillsBy.TryGetValue(k, out int m) ? m + 1 : 1;
                }
            }
            if (Battle.Phase == Phase.Lost) { Stage = Stage.Lost; return; }
            if (Battle.Phase != Phase.Won) return;
            foreach (var u in Battle.Units.Where(u => u.Slot >= 0))
            {
                var r = Roster[u.Slot];
                int max = Defs.Kinds[r.Kind].Hp;
                r.Hp = u.Alive && !u.Heir ? Math.Min(max, u.Hp + max / 6) : u.Alive ? max : Math.Max(1, max / 4);   // the fallen are back with a quarter
            }
            if (Hall == LastHall && (ForceSecret || Unreadable)) { Stage = Stage.Decoded; return; }   // the voice is still there: the secret end
            if (Hall >= LastHall) { Stage = Stage.Won; return; }
            Gold += WinGold;
            Found.Clear();
            Offers = new List<Ability>();
            int twice = Skull ? 2 : 1;
            if (HallReward == Reward.Gold) Gold += DoorGold * twice;
            if (HallReward == Reward.Chest)
                foreach (var item in Pick(Defs.Items.Where(i => i.Value.Tier <= Math.Min(Hall, 3) && i.Value.Tier >= Math.Min(Hall, 3) - 1).Select(i => i.Key).ToList(), 2 * twice))
                {
                    if (Items.Count >= Defs.MaxItems) break;
                    Items.Add(item);
                    Found.Add(item);
                }
            if (HallReward == Reward.Ability) { Offers = AbilityOffers(3); morePicks = twice - 1; }
            Stage = Stage.Spoils;
        }

        List<Ability> AbilityOffers(int n) => Pick(Defs.Abilities.Keys.Where(a => Levels[a] < 2 && !Defs.Abilities[a].Innate).ToList(), n);

        // The spoils are taken: an auction after hall 3, before the armoury, otherwise straight to the doors.
        public void LeaveSpoils()
        {
            if (Stage != Stage.Spoils || Offers.Count > 0) return;
            if (Hall == 3) { Auction = new Auction(this); Stage = Stage.Auction; }
            else ShowDoors();
        }

        public void LeaveAuction()
        {
            if (Stage != Stage.Auction) return;
            CaptainItems.Clear();
            CaptainItems.AddRange(Auction.Close());
            ShowDoors();
        }

        void ShowDoors()
        {
            Stage = Stage.Doors;
            bool last = Route[Math.Min(Step + 1, Route.Length - 1)] >= LastHall;   // the next is the throne: its reward would never come
            Doors = last ? new List<Reward>() : Hall switch
            {
                1 or 2 => new List<Reward> { Reward.Gold, Reward.Chest, Reward.Ability },
                3 or 4 => new List<Reward> { Reward.Chest, Reward.Ability },   // gold is no use after the only auction
                _ => new List<Reward>(),                                       // one sealed door, to the Queen
            };
            SkullDoor = Doors.Count > 0 ? Random.Next(Doors.Count) : -1;
        }

        public void OpenDoor(int index)
        {
            if (Stage != Stage.Doors) return;
            index = Math.Max(0, Math.Min(index, Doors.Count - 1));
            if (Doors.Count > 0) HallReward = Doors[index];
            Skull = Doors.Count > 0 && index == SkullDoor;
            Hall = Route[Math.Min(Step + 1, Route.Length - 1)];
        }

        public bool Spend(int gold)
        {
            if (gold > Gold) return false;
            Gold -= gold;
            return true;
        }

        public List<Ability> AuctionAbility() => AbilityOffers(1);
    }

    public sealed class Lot
    {
        public ItemId? Item;
        public Ability? Ability;
        public int Bid;                 // the captain's current bid
        public bool Raised, Sold, ToCaptain;
        public int Answer => Bid + 1;   // what the player must pay
    }

    // The captain has bid on every lot. The player outbids him by one; he may raise once, if his purse allows; whoever
    // gives up loses the lot. Everything the player
    // doesn't buy is his at the end, and he brings it to the next hall. No money left: he can't outbid any more.
    public sealed class Auction
    {
        public const int StartPurse = 24, Raise = 2, ItemMarkup = 2, SkillPrice = 14;   // the skill is the trader's fixed price: he never bids on it
        public readonly List<Lot> Lots = new();
        public int Purse { get; private set; } = StartPurse;
        public string Said { get; private set; } = "Скупщик: «Плати больше. Или это достанется мне.»";
        readonly Run run;

        public Auction(Run run)
        {
            this.run = run;
            foreach (int tier in new[] { 2, 2, 3 })
            {
                var pool = Defs.Items.Where(i => i.Value.Tier == tier && Lots.All(l => l.Item != i.Key)).Select(i => i.Key).ToList();
                var item = pool[run.Random.Next(pool.Count)];
                Lots.Add(new Lot { Item = item, Bid = Defs.Items[item].Price + ItemMarkup - 1 });
            }
            var a = run.AuctionAbility();
            if (a.Count > 0) Lots.Add(new Lot { Ability = a[0], Bid = SkillPrice - 1 });
        }

        // What he has raised on and may still have to pay for; and how many things that would be.
        int Promised => Lots.Where(l => l.Raised && !l.Sold && !l.ToCaptain).Sum(l => l.Bid);
        public int Free => Purse - Promised;   // what he can still bargain with
        public bool CanRaise(Lot l) => l.Ability == null && !l.Raised && Free >= l.Answer + Raise - 1;   // has he the money to outbid
        public bool CanBid(Lot l) => !l.Sold && !l.ToCaptain && run.Gold >= l.Answer && (l.Item == null || run.Items.Count < Defs.MaxItems);

        // True if the lot is the player's now; false if the captain raised.
        public bool Bid(Lot l)
        {
            if (!CanBid(l)) return false;
            if (CanRaise(l) && run.Random.Next(100) < 50)
            {
                l.Raised = true;
                l.Bid = l.Answer + Raise - 1;
                Said = "Скупщик: «Даю " + l.Bid + "!»";
                return false;
            }
            run.Spend(l.Answer);
            l.Sold = true;
            if (l.Item != null) run.Items.Add(l.Item.Value); else run.Learn(l.Ability.Value);
            Said = Free < 1 ? "Скупщик: «Забирай. Мой кошелёк пуст.»" : "Скупщик: «Забирай. Пожалеешь.»";
            return true;
        }

        // The player gives the lot up after a raise: the captain must pay for it.
        public void Yield(Lot l)
        {
            if (l.Sold || l.ToCaptain || !l.Raised) return;
            Purse -= l.Bid;
            l.ToCaptain = true;
            Said = "Скупщик: «Моё!»";
        }

        public List<ItemId> Close()
        {
            foreach (var l in Lots.Where(l => !l.Sold && l.Item != null)) l.ToCaptain = true;
            return Lots.Where(l => l.ToCaptain && l.Item != null).Select(l => l.Item.Value).ToList();
        }
    }
}
