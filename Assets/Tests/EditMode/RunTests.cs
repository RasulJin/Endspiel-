using System;
using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using NUnit.Framework;

namespace Jam.Tests
{
    public class RunTests
    {
        [OneTimeSetUp] public void Quick() => Battle.Foresee = false;   // hundreds of whole runs; the look-ahead has its own tests
        [OneTimeTearDown] public void Back() => Battle.Foresee = true;

        // A simple player: gets the king out of check, hits what it can, walks up. Used to see that a whole run works.
        static void Play(Battle b, Random rng, int maxTurns = 40)
        {
            b.Start(rng.Next(2) == 0 ? Side.Player : Side.Enemy);
            while (b.Phase == Phase.Player && b.Turn < maxTurns)
            {
                for (int guard = 0; guard < 30 && b.Phase == Phase.Player; guard++)
                {
                    if (b.Check && EscapeCheck(b)) continue;
                    if (Hit(b)) continue;
                    if (guard < 12 && UseSomething(b, rng)) continue;
                    if (b.Ap > 1 && Walk(b, rng)) continue;
                    break;
                }
                if (b.Phase == Phase.Player) b.EndTurn();
                if (b.CanSaveWithSands) b.SaveWithSands();
            }
        }

        static bool EscapeCheck(Battle b)
        {
            foreach (var u in b.Alive(Side.Player).ToList())
                foreach (var (t, _) in b.AttackOptions(u).ToList())
                    if (b.Checkers().Contains(t) && t.Hp <= b.AttackDamage(u, t.Cell) && b.TryAttack(u, t)) return true;
            var king = b.King;
            if (b.CanAct(king) && b.Ap >= b.MoveCost(king))
            {
                var home = king.Cell;
                var danger = new HashSet<Cell>(b.Alive(Side.Enemy).Where(b.WillAct).SelectMany(e => e.Intents.SelectMany(i => b.ShownCells(e, i))));
                foreach (var c in b.MoveOptions(king).OrderBy(c => c.Y))
                    if (!danger.Contains(c)) return b.TryMove(king, c);
            }
            if (b.CanCastle()) return b.TryCastle();
            return false;
        }

        static bool Hit(Battle b)
        {
            var best = b.Alive(Side.Player).Where(u => b.CanAttack(u) && (u.Kind != Kind.King || b.Alive(Side.Player).Count() < 3)).SelectMany(u => b.AttackOptions(u).Select(o => (u, o.target)))
                .OrderBy(p => p.target.Hp - b.AttackDamage(p.u, p.target.Cell)).Select(p => ((Unit, Unit)?)p).FirstOrDefault();
            return best != null && b.TryAttack(best.Value.Item1, best.Value.Item2);
        }

        static bool UseSomething(Battle b, Random rng)
        {
            if (rng.Next(3) > 0) return false;
            foreach (var item in b.Items.ToList())
                if (b.ItemBlock(item) == null && item != ItemId.Sands)
                {
                    var ts = b.ItemTargets(item);
                    var t = ts[rng.Next(ts.Count)];
                    var to = item == ItemId.Teleport ? b.TeleportCells(b.At(t))[0] : default;
                    if (b.TryItem(item, t, to)) return true;
                }
            foreach (var u in b.Alive(Side.Player).ToList())
                foreach (var a in b.AbilitiesOf(u))
                    if (a != Ability.Sacrifice && b.AbilityBlock(u, a) == null)
                    {
                        var ts = b.AbilityTargets(u, a);
                        if (b.TryAbility(u, a, ts[rng.Next(ts.Count)])) return true;
                    }
            return false;
        }

        static bool Walk(Battle b, Random rng)
        {
            var foe = b.Alive(Side.Enemy).FirstOrDefault();
            var u = b.Alive(Side.Player).Where(x => b.CanAct(x) && !x.Attacked && (x.Kind != Kind.King || b.Alive(Side.Player).Count() < 3)).OrderBy(_ => rng.Next()).FirstOrDefault();
            if (u == null || foe == null) return false;
            var opts = b.MoveOptions(u);
            if (opts.Count == 0) return false;
            var home = u.Cell;   // a cell it can strike from, else a nearer one
            Cell? good = null;
            foreach (var c in opts) { u.Cell = c; if (b.AttackOptions(u).Count > 0) good = c; }
            u.Cell = home;
            return b.TryMove(u, good ?? opts.OrderBy(c => c.Distance(foe.Cell)).First());
        }

        public static (Run run, List<int> turns) PlayRun(int seed)
        {
            var rng = new Random(seed);
            var run = new Run(seed);
            var turns = new List<int>();
            run.Choose(run.Offers[0]);
            while (run.Stage != Stage.Won && run.Stage != Stage.Lost)
            {
                switch (run.Stage)
                {
                    case Stage.Start: case Stage.Battle:
                        var b = run.Enter(new Grid(8, 8));
                        Play(b, rng);
                        turns.Add(b.Turn);
                        if (b.Phase == Phase.Player) { Report(b, run); return (run, turns); }   // the bot got stuck: no result
                        run.Finish();
                        break;
                    case Stage.Spoils:
                        if (run.Offers.Count > 0) run.Choose(run.Offers[0]);
                        run.LeaveSpoils();
                        break;
                    case Stage.Auction:
                        foreach (var l in run.Auction.Lots) if (!run.Auction.Bid(l) && l.Raised && !run.Auction.Bid(l)) run.Auction.Yield(l);
                        run.LeaveAuction();
                        break;
                    case Stage.Doors:
                        run.OpenDoor(rng.Next(3));
                        turns.Add(-run.Hall);
                        b = run.Enter(new Grid(8, 8));
                        Play(b, rng);
                        turns.Add(b.Turn);
                        if (b.Phase == Phase.Player) { Report(b, run); return (run, turns); }
                        run.Finish();
                        break;
                }
            }
            return (run, turns);
        }

        static int reports;
        static void Report(Battle b, Run run)
        {
            if (reports++ < 6) TestContext.Progress.WriteLine($"stuck in hall {run.Hall}: " + string.Join(" ", b.Units.Where(u => u.Alive).Select(u => $"{u.Kind}{u.Cell}{u.Hp}")));
        }

        [Test]
        public void WholeRuns_NeverBreak()
        {
            int won = 0, lost = 0, stuck = 0;
            var lostIn = new int[Run.LastHall + 1];
            var sum = new int[Run.LastHall + 1]; var n = new int[Run.LastHall + 1];
            for (int seed = 0; seed < 200; seed++)
            {
                var (run, turns) = PlayRun(seed);
                if (run.Stage == Stage.Won) won++; else if (run.Stage == Stage.Lost) { lost++; lostIn[run.Hall]++; } else stuck++;
                int hall = 1;
                foreach (var t in turns) if (t < 0) hall = -t; else { sum[hall] += t; n[hall]++; }
            }
            TestContext.Progress.WriteLine($"won {won}, lost {lost} (by hall {string.Join(",", lostIn)}), stuck {stuck}; turns by hall " +
                string.Join(", ", Enumerable.Range(1, 4).Select(h => n[h] == 0 ? "-" : (sum[h] / (float)n[h]).ToString("0.0"))));
            Assert.Less(stuck, 20, $"won {won}, lost {lost} ({string.Join(",", lostIn)}), stuck {stuck}");
        }

        [Test]
        public void Start_OffersThreeBlackAbilities_ChoiceOpensIt()
        {
            var run = new Run(3);
            Assert.AreEqual(3, run.Offers.Count);
            Assert.IsTrue(run.Offers.All(a => run.Levels[a] == 0));
            var a = run.Offers[1];
            run.Choose(a);
            Assert.AreEqual(1, run.Levels[a]);
            CollectionAssert.AreEqual(new[] { a }, run.Learned);
        }

        [Test]
        public void Win_GivesGoldAndChest_ThenDoors()
        {
            var run = new Run(1);
            run.Choose(run.Offers[0]);
            var b = run.Enter(new Grid(8, 8));
            Win(b);
            run.Finish();
            Assert.AreEqual(Stage.Spoils, run.Stage);
            Assert.AreEqual(14, run.Gold);
            Assert.AreEqual(2, run.Items.Count);
            run.LeaveSpoils();
            Assert.AreEqual(3, run.Doors.Count);
            run.OpenDoor(0);
            Assert.AreEqual(Reward.Gold, run.HallReward);
            Assert.AreEqual(2, run.Hall);
        }

        [Test]
        public void Decline_GivesGold_AndNothingIsLearned()
        {
            var run = new Run(1);
            Assert.IsTrue(run.Decline());
            Assert.AreEqual(Run.StartGold + Run.DeclineGold, run.Gold);
            Assert.AreEqual(0, run.Offers.Count);
            CollectionAssert.IsEmpty(run.Learned, "the Queen won't have it either");
        }

        [Test]
        public void SkullDoor_MoreEnemies_TwiceTheReward()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var run = new Run(seed);
                run.Choose(run.Offers[0]);
                Win(run.Enter(new Grid(8, 8)));
                run.Finish();
                run.LeaveSpoils();
                Assert.That(run.SkullDoor, Is.InRange(0, 2));
                run.OpenDoor(run.SkullDoor);
                Assert.IsTrue(run.Skull);
                int with = Enumerable.Range(0, 30).Sum(_ => run.Muster(2).Count(k => k != Kind.Incubator));
                Assert.Greater(with, 30 * 3, "four points or more a hall: more than three helpers on average");
                if (run.HallReward == Reward.Gold)
                {
                    int before = run.Gold;
                    Win(run.Enter(new Grid(8, 8)));
                    run.Finish();
                    Assert.AreEqual(before + Run.WinGold + 2 * Run.DoorGold, run.Gold);
                }
                if (run.HallReward == Reward.Ability)
                {
                    Win(run.Enter(new Grid(8, 8)));
                    run.Finish();
                    Assert.IsTrue(run.Choose(run.Offers[0]));
                    Assert.Greater(run.Offers.Count, 0, "a second one to choose");
                    Assert.IsTrue(run.Choose(run.Offers[0]));
                    Assert.AreEqual(0, run.Offers.Count);
                }
            }
        }

        static void Win(Battle b)
        {
            b.Start(Side.Player);
            foreach (var e in b.Alive(Side.Enemy).ToList()) { e.Hp = 0; }
            var rook = b.Units.First(u => u.Kind == Kind.Rook);
            var last = b.Units.First(u => u.Side == Side.Enemy);
            last.Hp = 1;
            last.Cell = new Cell(rook.Cell.X, rook.Cell.Y + 1);
            foreach (var u in b.Units.Where(u => u.Side == Side.Player && u != rook && u.Cell.Equals(last.Cell))) u.Cell = new Cell(7, 5);
            Assert.IsTrue(b.TryAttack(rook, last));
        }

        [Test]
        public void TheFallen_AndTheSacrificed_ReturnWithAQuarter()
        {
            var run = new Run(1);
            run.Choose(run.Offers[0]);
            var b = run.Enter(new Grid(8, 8));
            var pawn = b.Units.First(u => u.Kind == Kind.Pawn);
            b.Start(Side.Player);
            Assert.IsTrue(b.TryAbility(pawn, Ability.Sacrifice, pawn.Cell));
            b.Units.First(u => u.Kind == Kind.Knight).Hp = 0;
            Win(b);
            run.Finish();
            run.LeaveSpoils();
            run.OpenDoor(0);
            b = run.Enter(new Grid(8, 8));
            Assert.AreEqual(2, b.Units.Count(u => u.Side == Side.Player && u.Kind == Kind.Pawn));
            Assert.AreEqual(2, b.Units.Where(u => u.Side == Side.Player && u.Kind == Kind.Pawn).Min(u => u.Hp));
            Assert.AreEqual(3, b.Units.First(u => u.Kind == Kind.Knight).Hp);
        }

        [Test]
        public void Auction_WhatThePlayerLeaves_IsTheCaptains()
        {
            for (int seed = 0; seed < 50; seed++)
            {
                var run = new Run(seed);
                typeof(Run).GetProperty("Gold").SetValue(run, 60);
                var a = new Auction(run);
                var mine = a.Lots.First(l => l.Item != null);
                for (int k = 0; k < 3 && !mine.Sold; k++) a.Bid(mine);
                Assert.IsTrue(mine.Sold);
                CollectionAssert.AreEquivalent(a.Lots.Where(l => l.Item != null && l != mine).Select(l => l.Item.Value), a.Close());
            }
        }

        [Test]
        public void Auction_WithoutMoney_TheCaptainCantOutbid()
        {
            for (int seed = 0; seed < 100; seed++)
            {
                var run = new Run(seed);
                typeof(Run).GetProperty("Gold").SetValue(run, 200);
                var a = new Auction(run);
                typeof(Auction).GetProperty("Purse").SetValue(a, 3);
                foreach (var l in a.Lots) { Assert.IsFalse(a.CanRaise(l)); if (a.CanBid(l)) Assert.IsTrue(a.Bid(l)); }
                Assert.AreEqual(3, a.Purse);
            }
        }

        [Test]
        public void Captain_DropsWhatHeDidNotUse()
        {
            var items = new List<ItemId>();
            var b = new Battle(new Grid(8, 8), 1, null, items, new List<ItemId> { ItemId.Hammer });
            b.Add(Side.Player, Kind.King, new Cell(7, 0));
            var rook = b.Add(Side.Player, Kind.Rook, new Cell(0, 0));
            var cap = b.Add(Side.Enemy, Kind.Captain, new Cell(0, 3));
            b.Start(Side.Player);
            cap.Hp = 2;
            b.TryAttack(rook, cap);
            CollectionAssert.AreEqual(new[] { ItemId.Hammer }, items);
        }

        [Test]
        public void EveryItem_WorksForTheCaptain()
        {
            foreach (var item in Defs.Items.Keys)
                for (int seed = 0; seed < 20; seed++)
                {
                    var b = new Battle(new Grid(8, 8), seed, null, null, new List<ItemId> { item });
                    b.Add(Side.Player, Kind.King, new Cell(4, 0));
                    b.Add(Side.Player, Kind.Rook, new Cell(0, 0));
                    b.Add(Side.Player, Kind.Bishop, new Cell(1, 0));
                    var cap = b.Add(Side.Enemy, Kind.Captain, new Cell(4, 6));
                    b.Start(Side.Enemy);
                    for (int t = 0; t < 4 && b.Phase == Phase.Player; t++) { cap = b.Get(cap.Id); if (t == 1) cap.Hp = 7; b.EndTurn(); }
                }
        }

        [Test]
        public void Queen_UsesWhatThePlayerLearned()
        {
            foreach (var a in Defs.Abilities.Keys.Where(a => !Defs.Abilities[a].Innate))
            {
                bool used = false;
                for (int seed = 0; seed < 20 && !used; seed++)
                {
                    var b = new Battle(new Grid(8, 8), seed) { QueenMoves = new List<Ability> { a } };
                    if (a == Ability.Sacrifice) b.DiceMin = b.DiceMax = 2 + seed % 2;   // she gives one of hers only to pay for a blow she can't afford
                    b.Add(Side.Player, Kind.King, new Cell(7, 0));
                    b.Add(Side.Player, Kind.Rook, new Cell(2, 4));
                    b.Add(Side.Player, Kind.Knight, new Cell(4, 5));
                    var q = b.Add(Side.Enemy, Kind.Queen, new Cell(4, 6));
                    q.Hp = q.MaxHp - 5;
                    b.Add(Side.Enemy, Kind.Swordsman, new Cell(6, 6));
                    b.Start(Side.Enemy);
                    for (int t = 0; t < 4 && b.Phase == Phase.Player; t++) b.EndTurn();
                    used = b.Log.Any(e => e.Type == Ev.Say && e.Text.Contains(Defs.Abilities[a].Name));
                }
                Assert.IsTrue(used, a.ToString());
            }
        }

        [Test]
        public void Auction_CaptainNeverOwesMoreThanHeHas()
        {
            for (int seed = 0; seed < 300; seed++)
            {
                var run = new Run(seed);
                typeof(Run).GetProperty("Gold").SetValue(run, 60);
                var a = new Auction(run);
                foreach (var l in a.Lots) a.Bid(l);
                foreach (var l in a.Lots) a.Yield(l);
                Assert.GreaterOrEqual(a.Purse, 0, "seed " + seed);
            }
        }
    }
}
