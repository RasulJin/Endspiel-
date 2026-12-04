using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    public enum Stage { Start, Battle, Spoils, Doors, Auction, Won, Lost }
    public enum Reward { Gold, Chest, Ability }

    public sealed class RosterSlot
    {
        public readonly Kind Kind;
        public int Hp;
        public RosterSlot(Kind kind) { Kind = kind; Hp = Defs.Kinds[kind].Hp; }
    }

    // One run: hall 1 -> doors -> hall 2 -> auction -> doors -> hall 3 -> the Queen.
    public sealed class Run
    {
        public const int StartGold = 6, WinGold = 8, DoorGold = 12, LastHall = 4;
        public readonly Random Random;
        public readonly Dictionary<Ability, int> Levels = new();
        public readonly List<Ability> Learned = new();      // opened or improved in this run, in order: the Queen's moves
        public readonly List<ItemId> Items = new();
        public readonly List<ItemId> CaptainItems = new();
        public readonly List<RosterSlot> Roster = new()
        { new(Kind.Rook), new(Kind.Knight), new(Kind.Bishop), new(Kind.King), new(Kind.Pawn), new(Kind.Pawn) };
        static readonly int[] Columns = { 1, 2, 5, 4, 3, 5 };   // where each stands first

        public int Hall { get; private set; } = 1;
        public int Gold { get; private set; } = StartGold;
        public Stage Stage { get; private set; } = Stage.Start;
        public Reward HallReward { get; private set; } = Reward.Chest;   // what the current hall gives
        public Battle Battle { get; private set; }
        public Auction Auction { get; private set; }
        public List<ItemId> Found { get; } = new();        // spoils to show
        public List<Ability> Offers { get; private set; }   // abilities to choose one of; empty when there are none
        public List<Reward> Doors { get; private set; } = new();

        public Run(int seed)
        {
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
        }

        public bool Choose(Ability a)
        {
            if (!Offers.Contains(a)) return false;
            Offers = new List<Ability>();
            Learn(a);
            return true;
        }

        // ---- halls

        public static string HallName(int hall) => hall switch { 1 => "Сторожевой зал", 2 => "Логово инкубатора", 3 => "Оружейная скупщика", _ => "Тронный зал маршала" };

        public Battle Enter(Grid board, HallPlan plan = null)
        {
            plan ??= HallPlan.Plain(Hall);
            Stage = Stage.Battle;
            Offers = new List<Ability>();
            var b = new Battle(board, Random.Next(), Levels, Items, Hall == 3 ? CaptainItems : new List<ItemId>(), plan) { KingTargetsMax = Hall >= 2 ? 2 : 1 };
            b.PlaceLamps();
            for (int i = 0; i < Roster.Count; i++)
            {
                var r = Roster[i];
                var cell = FreeInRow(b, plan.StartX + Columns[i], plan.StartY + (r.Kind == Kind.Pawn ? 1 : 0));
                b.Add(Side.Player, r.Kind, cell, r.Hp).Slot = i;
            }
            foreach (var (kind, cell) in plan.Foes) b.Add(Side.Enemy, kind, FreeInRow(b, cell.X, cell.Y));
            if (Hall == LastHall) b.QueenMoves = new List<Ability>(Learned);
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
            3 => new[] { (Kind.Captain, 4, 6), (Kind.Archer, 6, 7), (Kind.Mage, 1, 7) },
            _ => new[] { (Kind.Queen, 4, 6), (Kind.Swordsman, 6, 6) },
        };

        // Call when the battle is over.
        public void Finish()
        {
            if (Stage != Stage.Battle) return;
            if (Battle.Phase == Phase.Lost) { Stage = Stage.Lost; return; }
            if (Battle.Phase != Phase.Won) return;
            foreach (var u in Battle.Units.Where(u => u.Slot >= 0))
            {
                var r = Roster[u.Slot];
                int max = Defs.Kinds[r.Kind].Hp;
                r.Hp = u.Alive && !u.Heir ? Math.Min(max, u.Hp + max / 6) : u.Alive ? max : Math.Max(1, max / 4);   // the fallen are back with a quarter
            }
            if (Hall == LastHall) { Stage = Stage.Won; return; }
            Gold += WinGold;
            Found.Clear();
            Offers = new List<Ability>();
            if (HallReward == Reward.Gold) Gold += DoorGold;
            if (HallReward == Reward.Chest)
                foreach (var item in Pick(Defs.Items.Where(i => i.Value.Tier <= Hall && i.Value.Tier >= Hall - 1).Select(i => i.Key).ToList(), 2))
                {
                    if (Items.Count >= Defs.MaxItems) break;
                    Items.Add(item);
                    Found.Add(item);
                }
            if (HallReward == Reward.Ability) Offers = AbilityOffers(3);
            Stage = Stage.Spoils;
        }

        List<Ability> AbilityOffers(int n) => Pick(Defs.Abilities.Keys.Where(a => Levels[a] < 2 && !Defs.Abilities[a].Innate).ToList(), n);

        // The spoils are taken: an auction after hall 2, otherwise straight to the doors.
        public void LeaveSpoils()
        {
            if (Stage != Stage.Spoils || Offers.Count > 0) return;
            if (Hall == 2) { Auction = new Auction(this); Stage = Stage.Auction; }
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
            Doors = Hall switch
            {
                1 => new List<Reward> { Reward.Gold, Reward.Chest, Reward.Ability },
                2 => new List<Reward> { Reward.Chest, Reward.Ability },   // gold is no use after the only auction
                _ => new List<Reward>(),                                  // one sealed door, to the Queen
            };
        }

        public void OpenDoor(int index)
        {
            if (Stage != Stage.Doors) return;
            if (Doors.Count > 0) HallReward = Doors[Math.Max(0, Math.Min(index, Doors.Count - 1))];
            Hall++;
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
        public const int StartPurse = 24, Raise = 2;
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
                Lots.Add(new Lot { Item = item, Bid = Defs.Items[item].Price - 1 });
            }
            var a = run.AuctionAbility();
            if (a.Count > 0) Lots.Add(new Lot { Ability = a[0], Bid = 13 });
        }

        // What he has raised on and may still have to pay for; and how many things that would be.
        int Promised => Lots.Where(l => l.Raised && !l.Sold && !l.ToCaptain).Sum(l => l.Bid);
        public int Free => Purse - Promised;   // what he can still bargain with
        public bool CanRaise(Lot l) => !l.Raised && Free >= l.Answer + Raise - 1;   // has he the money to outbid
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
