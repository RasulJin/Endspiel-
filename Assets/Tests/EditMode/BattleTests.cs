using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using NUnit.Framework;

namespace Jam.Tests
{
    public class BattleTests
    {
        static Cell C(int x, int y) => new Cell(x, y);
        static Battle New(params ItemId[] items) => new Battle(new Grid(8, 8), 1, null, items.ToList(), null, HallPlan.Plain(1));

        static (Battle b, Unit king, Unit foe) Duel(Kind kind, Cell at, Cell foeAt, Kind foeKind = Kind.Swordsman, params ItemId[] items)
        {
            var b = New(items);
            var king = b.Add(Side.Player, Kind.King, C(7, 0));
            b.Add(Side.Player, kind, at);
            var foe = b.Add(Side.Enemy, foeKind, foeAt);
            if (foeKind == Kind.Swordsman) foe.Hp = foe.MaxHp = 8;   // round numbers, whatever the balance
            b.Start(Side.Player);
            return (b, king, foe);
        }

        // The enemies only do what they have shown.
        static void NoPoints(Battle b) => typeof(Battle).GetProperty("EnemyAp").SetValue(b, 0);

        static Unit Hero(Battle b, Kind k) => b.Units.First(u => u.Side == Side.Player && u.Kind == k);

        [Test]
        public void Moves_FollowChess()
        {
            var b = New();
            var r = b.Add(Side.Player, Kind.Rook, C(0, 0));
            var n = b.Add(Side.Player, Kind.Knight, C(4, 4));
            var s = b.Add(Side.Player, Kind.Bishop, C(3, 0));
            var p = b.Add(Side.Player, Kind.Pawn, C(6, 6));
            Assert.AreEqual(2 + 4, b.MoveOptions(r).Count);   // the bishop on (3,0) stops it
            Assert.AreEqual(8, b.MoveOptions(n).Count);
            Assert.AreEqual(3 + 4, b.MoveOptions(s).Count);
            Assert.AreEqual(4, b.MoveOptions(p).Count);
        }

        [Test]
        public void Turn_GivesFive_LeftoverCarriesToNine()
        {
            var (b, _, _) = Duel(Kind.Rook, C(0, 0), C(0, 7));
            Assert.AreEqual(5, b.Ap);
            Assert.IsTrue(b.TryMove(Hero(b, Kind.Rook), C(1, 0)));
            Assert.AreEqual(4, b.Ap);
            b.EndTurn();
            Assert.AreEqual(9, b.Ap);
        }

        [Test]
        public void Attack_OncePerTurn_CostsTwo_RookRunsUp()
        {
            var (b, _, foe) = Duel(Kind.Rook, C(0, 0), C(0, 4));
            var r = Hero(b, Kind.Rook);
            Assert.IsTrue(b.TryAttack(r, foe));
            Assert.AreEqual(C(0, 3), r.Cell);
            Assert.AreEqual(8 - Defs.Kinds[Kind.Rook].Damage, foe.Hp);
            Assert.AreEqual(3, b.Ap);
            Assert.IsFalse(b.TryAttack(r, foe));
        }

        [Test]
        public void Kill_TakesTheCell_AndWins()
        {
            var (b, _, foe) = Duel(Kind.Rook, C(0, 0), C(0, 4));
            foe.Hp = 3;
            b.TryAttack(Hero(b, Kind.Rook), foe);
            Assert.AreEqual(C(0, 4), Hero(b, Kind.Rook).Cell);
            Assert.AreEqual(Phase.Won, b.Phase);
        }

        [Test]
        public void King_DiesFromOneBlow()
        {
            var b = New();
            var king = b.Add(Side.Player, Kind.King, C(0, 0));
            var foe = b.Add(Side.Enemy, Kind.SmallSlime, C(1, 1));
            b.Start(Side.Player);
            foe.Intents.Add(new Intent(IntentType.Strike, C(0, 0), 2));
            Assert.IsTrue(b.Check);
            b.EndTurn();
            Assert.AreEqual(Phase.Lost, b.Phase);
            Assert.IsFalse(king.Alive);
        }

        [Test]
        public void Blow_MissesIfTheTargetLeft()
        {
            var b = New();
            var king = b.Add(Side.Player, Kind.King, C(0, 0));
            var foe = b.Add(Side.Enemy, Kind.SmallSlime, C(1, 1));
            b.Start(Side.Player);
            foe.Intents.Add(new Intent(IntentType.Strike, C(0, 0), 2));
            Assert.IsTrue(b.TryMove(king, C(1, 0)));
            Assert.IsFalse(b.Check);
            b.EndTurn();
            Assert.IsTrue(king.Alive);
        }

        [Test]
        public void Shot_IsBlockedByAFigureInTheWay()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(0, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(1, 2));
            var archer = b.Add(Side.Enemy, Kind.Archer, C(0, 4));
            b.Start(Side.Player);
            archer.Intents.Add(new Intent(IntentType.Shot, archer.Cell, 3, 0, -1, 5));
            Assert.IsTrue(b.Check);
            b.TryMove(rook, C(0, 2));
            Assert.IsFalse(b.Check);
            int hp = rook.Hp;
            NoPoints(b);
            b.EndTurn();
            Assert.AreEqual(hp - 3, rook.Hp);
        }

        // ---- light is only for the eyes

        [Test]
        public void Light_FallsFromTheBraziers_ButChangesNoRule()
        {
            var grid = new Grid(8, 8);
            grid.Block(C(1, 1));
            var b = new Battle(grid, 1);
            b.Lamps.Add(C(-1, 1));
            var rook = b.Add(Side.Player, Kind.Rook, C(0, 1));
            Assert.IsTrue(b.IsWhite(rook.Cell));
            Assert.IsFalse(b.IsWhite(C(3, 1)), "behind a pillar");
            int aggro = b.AbilityCost(rook, Ability.Aggro), stun = b.AbilityCost(rook, Ability.Stun);
            rook.Cell = C(7, 7);
            Assert.IsFalse(b.IsWhite(rook.Cell));
            Assert.AreEqual(aggro, b.AbilityCost(rook, Ability.Aggro));
            Assert.AreEqual(stun, b.AbilityCost(rook, Ability.Stun));
        }

        [Test]
        public void Waiting_KillsNobody()
        {
            var b = New();
            b.PlaceLamps();
            b.Add(Side.Player, Kind.King, C(7, 0));
            b.Add(Side.Enemy, Kind.Incubator, C(0, 7));
            b.Start(Side.Player);
            for (int i = 0; i < 40; i++) { foreach (var s in b.Alive(Side.Enemy).Where(u => u.Kind == Kind.SmallSlime).ToList()) s.Hp = 0; b.EndTurn(); }
            Assert.AreEqual(Phase.Player, b.Phase);
        }

        // ---- the enemies' points

        [Test]
        public void EnemyPoints_StartLikeOurs_AndGrowLikeOurs()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var foe = b.Add(Side.Enemy, Kind.Incubator, C(0, 7));
            b.Start(Side.Player);
            Assert.AreEqual(5, b.EnemyAp);
            foe.Counter = 1;                       // a turn without a birth
            b.EndTurn();
            Assert.AreEqual(5, b.EnemyAp, "the first turn's points are the start's");
            foe.Counter = 1;
            b.EndTurn();
            Assert.AreEqual(Defs.ApMax, b.EnemyAp);
            b.EndTurn();                           // now it shows a birth
            Assert.AreEqual(Defs.ApMax - Battle.BirthCost, b.EnemyAp);
        }

        [Test]
        public void EnemyPoints_AreSpentByOurPrices()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var b = new Battle(new Grid(8, 8), seed);
                b.Add(Side.Player, Kind.King, C(7, 0));
                b.Add(Side.Player, Kind.Rook, C(3, 2));
                b.Add(Side.Player, Kind.Knight, C(4, 2));
                for (int x = 1; x < 6; x++) b.Add(Side.Enemy, Kind.Swordsman, C(x, 6));
                b.Start(Side.Player);
                b.EndTurn();
                int spent = b.Log.Where(e => e.Type == Ev.EnemyAp).Select(e => e.Amount).DefaultIfEmpty(0).First() - b.EnemyAp;
                int moves = b.Log.Count(e => e.Type == Ev.Move), blows = b.Log.Count(e => e.Type is Ev.Intent or Ev.Attack);
                Assert.AreEqual(moves * Defs.MoveCost + blows * Defs.AttackCost, spent, "seed " + seed);
                Assert.GreaterOrEqual(b.EnemyAp, 0);
            }
        }

        [Test]
        public void EnemyPoints_ComeBackWithTheSands()
        {
            var (b, king, _) = Duel(Kind.Rook, C(0, 0), C(7, 7), Kind.Incubator, ItemId.Sands);
            b.EndTurn();
            b.EndTurn();
            Assert.AreNotEqual(5, b.EnemyAp);
            Assert.IsTrue(b.TryItem(ItemId.Sands, king.Cell));
            Assert.AreEqual(5, b.EnemyAp);
        }

        [Test]
        public void Captain_PaysForHisThings()
        {
            var b = new Battle(new Grid(8, 8), 1, null, null, new List<ItemId> { ItemId.Thorns, ItemId.Cloak });
            b.Add(Side.Player, Kind.King, C(0, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(0, 1));
            var cap = b.Add(Side.Enemy, Kind.Captain, C(7, 7));
            b.Start(Side.Enemy);
            Assert.AreEqual(0, b.Log.Count(e => e.Type == Ev.Item), "not before the player's first turn");
            cap.Cell = C(7, 7);
            b.EndTurn();
            Assert.AreEqual(0, b.Log.Count(e => e.Type == Ev.Item), "kept while nobody is near");
            cap.Cell = C(4, 4);
            rook.Cell = C(4, 5);
            b.EndTurn();
            Assert.AreEqual(1, b.Log.Count(e => e.Type == Ev.Item), "one of the two at a time");
            Assert.IsTrue(b.Log.Where(e => e.Type == Ev.Item).All(e => b.Get(e.Other).Kind == Kind.Captain), "the screen must know who used it");
            Assert.AreEqual(1, b.CaptainItems.Count);
        }

        // Whatever an enemy does to a figure in its turn was inside the zone the screen showed.
        [Test]
        public void EnemyThreat_CoversEverythingItCanDo()
        {
            int blows = 0;
            foreach (var kind in new[] { Kind.Swordsman, Kind.Archer, Kind.Mage, Kind.Captain, Kind.SmallSlime, Kind.Queen })
            for (int seed = 0; seed < 25; seed++)
            {
                var b = new Battle(new Grid(24, 9), seed);
                b.Add(Side.Player, Kind.King, C(0, 0));
                b.Add(Side.Player, Kind.Rook, C(1, 1));
                var prey = b.Add(Side.Player, Kind.Pawn, C(14 + seed % 7, 4));
                var foe = b.Add(Side.Enemy, kind, C(23, 4));
                b.Start(Side.Player);
                for (int t = 0; t < 4 && b.Phase == Phase.Player && prey.Alive; t++)
                {
                    var zone = b.EnemyThreat(foe);
                    var reach = b.EnemyReachAll(foe);
                    var from = foe.Cell;
                    int log = b.Log.Count;
                    b.EndTurn();
                    foreach (var e in b.Log.Skip(log).Where(e => e.Type is Ev.Attack or Ev.Shot or Ev.Hit))
                    {
                        if (e.Type == Ev.Hit && e.Unit != prey.Id) continue;
                        blows++;
                        Assert.IsTrue(zone.Contains(e.Type == Ev.Hit ? prey.Cell : e.To), kind + " seed " + seed);
                    }
                    Assert.IsTrue(foe.Cell.Equals(from) || reach.Contains(foe.Cell), kind + " walked out of its reach");
                }
            }
            Assert.Greater(blows, 30);
        }

        [Test]
        public void Queen_SecondBlowAfterADash_IsHalf()
        {
            int seen = 0;
            for (int seed = 0; seed < 30; seed++)
            {
                var b = QueenFight(seed, Ability.Dash);
                int full = Defs.Kinds[Kind.Queen].Damage;
                b.Start(Side.Player);
                typeof(Battle).GetProperty("EnemyAp").SetValue(b, Defs.ApMax);   // enough for both blows
                b.EndTurn();
                int said = b.Log.FindIndex(e => e.Type == Ev.Say && e.Text == "Маршал: Рывок");
                if (said < 0) continue;
                seen++;
                Assert.AreEqual(full / 2, b.Log.Skip(said).First(e => e.Type == Ev.Shot).Amount, "a dash is paid for only with a second blow");
            }
            Assert.Greater(seen, 0);
        }

        [Test]
        public void Queen_StunsOnlyNearby()
        {
            var b = QueenFight(1, Ability.Stun);
            b.Units.First(u => u.Kind == Kind.Queen).Cell = C(11, 8);
            b.Start(Side.Player);
            b.EndTurn();
            Assert.IsFalse(b.Log.Any(e => e.Type == Ev.Say && e.Text == "Маршал: Стан"));
        }

        [Test]
        public void Orders_AreCarriedOutOnce_ThenPointsLeftAreUsed_UnlessToldToStayBack()
        {
            foreach (bool back in new[] { false, true })
            {
                var b = new Battle(new Grid(24, 8), 1);
                b.Add(Side.Player, Kind.King, C(0, 0));
                var rook = b.Add(Side.Player, Kind.Rook, C(22, 0));
                var foe = b.Add(Side.Enemy, Kind.SmallSlime, C(22, 7));
                b.Start(Side.Player);
                Assert.IsTrue(b.EnemyStrikes());
                b.EnemyMoves(new Dictionary<int, EnemyOption> { [foe.Id] = new EnemyOption { Cell = C(22, 4), Back = back } });
                if (back) Assert.AreEqual(C(22, 4), foe.Cell); else Assert.Less(rook.Hp, rook.MaxHp);
            }
        }

        [Test]
        public void Queen_HealsHalfOfWhatThePlayerDoes()
        {
            var b = QueenFight(1, Ability.Heal);
            var q = b.Units.First(u => u.Kind == Kind.Queen);
            q.Hp = 12;
            b.Start(Side.Player);
            b.EndTurn();
            Assert.AreEqual(Defs.Value(Ability.Heal, 1) / 2, b.Log.Where(e => e.Type == Ev.Heal).Sum(e => e.Amount));
        }

        // ---- how far the rook and the bishop go, the bishop's own step

        [Test]
        public void RookAndBishop_GoFourCells()
        {
            var b = new Battle(new Grid(12, 12), 1);
            var rook = b.Add(Side.Player, Kind.Rook, C(0, 0));
            var bishop = b.Add(Side.Player, Kind.Bishop, C(11, 0));
            Assert.AreEqual(8, b.MoveOptions(rook).Count);
            Assert.AreEqual(4, b.MoveOptions(bishop).Count);
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(0, 5));
            Assert.IsEmpty(b.AttackOptions(rook), "running up is no longer than a move");
            foe.Cell = C(0, 4);
            Assert.AreEqual(1, b.AttackOptions(rook).Count);
            foe.Cell = C(1, 10);
            Assert.AreEqual(1, b.AttackOptions(bishop).Count, "the bishop's shot is as long as it was");
        }

        [Test]
        public void Step_IsInnate_AnyWay_CostsTwo_AsOftenAsThePointsLast()
        {
            var (b, _, _) = Duel(Kind.Bishop, C(3, 3), C(0, 7));
            var s = Hero(b, Kind.Bishop);
            CollectionAssert.Contains(b.AbilitiesOf(s).ToList(), Ability.Step);
            Assert.AreEqual(8, b.AbilityTargets(s, Ability.Step).Count);
            Assert.IsTrue(b.TryAbility(s, Ability.Step, C(3, 4)));
            Assert.AreEqual(C(3, 4), s.Cell);
            Assert.AreEqual(3, b.Ap);
            Assert.IsFalse(s.UsedAbility);
            Assert.IsTrue(b.TryAbility(s, Ability.Step, C(4, 4)));
            Assert.AreEqual("Мало ОД", b.AbilityBlock(s, Ability.Step));
            Assert.AreEqual(Ability.Ricochet, Defs.White(Kind.Bishop));
        }

        [Test]
        public void Explosion_TakesAllThePoints_AndGrowsWithThem()
        {
            CollectionAssert.AreEqual(new[] { 8, 9, 10, 10, 11, 12 }, Enumerable.Range(4, 6).Select(Defs.ExplosionDamage));
            foreach (int ap in new[] { 3, 4, 9 })
            {
                var (b, _, foe) = Duel(Kind.Bishop, C(3, 3), C(3, 6), Kind.Queen);
                typeof(Battle).GetProperty("Ap").SetValue(b, ap);
                var s = Hero(b, Kind.Bishop);
                int hp = foe.Hp;
                Assert.AreEqual(ap >= 4, b.TryAbility(s, Ability.Explosion, foe.Cell));
                Assert.AreEqual(ap >= 4 ? 0 : ap, b.Ap);
                Assert.AreEqual(ap >= 4 ? hp - Defs.ExplosionDamage(ap) : hp, foe.Hp);
            }
        }

        // ---- the Queen

        static Battle QueenFight(int seed, params Ability[] moves)
        {
            var b = new Battle(new Grid(12, 12), seed) { QueenMoves = moves.ToList() };
            b.Add(Side.Player, Kind.King, C(11, 0));
            b.Add(Side.Player, Kind.Rook, C(3, 3), 18);
            b.Add(Side.Player, Kind.Knight, C(4, 3), 12);
            b.Add(Side.Enemy, Kind.Queen, C(4, 7));
            return b;
        }

        [Test]
        public void Queen_RestsFromAnAbilityBeforeUsingItAgain()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var b = QueenFight(seed, Ability.Order, Ability.Stun);
                b.Start(Side.Enemy);
                var used = new Dictionary<string, int>();
                int from = 0;
                for (int t = 0; t < 10 && b.Phase == Phase.Player; t++)
                {
                    var said = b.Log.Skip(from).Where(e => e.Type == Ev.Say && e.Text.StartsWith("Маршал: ")).Select(e => e.Text).ToList();
                    from = b.Log.Count;
                    Assert.LessOrEqual(said.Count, 1);
                    foreach (var s in said)
                    {
                        if (used.TryGetValue(s, out int last)) Assert.Greater(t - last, Battle.QueenRest, s);
                        used[s] = t;
                    }
                    b.EndTurn();
                }
                Assert.Greater(used.Count, 0);
            }
        }

        [Test]
        public void Queen_ExplodesLikeThePlayer()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var b = QueenFight(seed, Ability.Explosion);
                var q = b.Units.First(u => u.Kind == Kind.Queen);
                var rook = Hero(b, Kind.Rook);
                var knight = Hero(b, Kind.Knight);
                b.Start(Side.Player);
                b.EndTurn();
                Assert.IsFalse(b.Log.Any(e => e.Type == Ev.Blast), "shown first");
                var shown = q.Intents.Single(x => x.Type == IntentType.Blast);
                Assert.AreEqual(Battle.BlastRadius, shown.Range);
                Assert.LessOrEqual(shown.Target.Near(q.Cell), Battle.ExplosionRange);
                Assert.AreEqual(Defs.ExplosionDamage(5), shown.Damage);
                Assert.AreEqual(0, b.EnemyAp);
                int rookHp = rook.Hp, knightHp = knight.Hp;
                bool rookIn = rook.Cell.Distance(shown.Target) <= Battle.BlastRadius;
                knight.Cell = C(11, 8);   // whoever leaves isn't hurt
                NoPoints(b);
                typeof(Battle).GetField("enemyGains", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(b, false);
                b.EndTurn();
                Assert.IsTrue(b.Log.Any(e => e.Type == Ev.Blast));
                Assert.AreEqual(rookIn ? Defs.ExplosionDamage(5) : 0, rookHp - rook.Hp);
                Assert.AreEqual(knightHp, knight.Hp);
            }
        }

        [Test]
        public void King_IsAimedAtNoMoreThanEverySecondTurn()
        {
            for (int seed = 0; seed < 30; seed++)
            {
                var b = new Battle(new Grid(8, 8), seed);
                var king = b.Add(Side.Player, Kind.King, C(4, 0));
                b.Add(Side.Player, Kind.Rook, C(0, 0));
                b.Add(Side.Enemy, Kind.Archer, C(4, 5));
                b.Add(Side.Enemy, Kind.Archer, C(2, 5));
                b.Start(Side.Enemy);
                bool before = false;
                for (int t = 0; t < 6 && b.Phase == Phase.Player; t++)
                {
                    Assert.IsFalse(before && b.Check, "two checks running");
                    before = b.Check;
                    foreach (var e in b.Alive(Side.Enemy)) e.Intents.RemoveAll(i => b.HitCells(e, i).Contains(king.Cell));
                    b.EndTurn();
                }
            }
        }

        [Test]
        public void EnemyRicochet_NeverBouncesIntoTheKing()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(1, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(0, 0));
            Assert.AreEqual(1, b.BounceChain(rook, 2, Side.Player).Count);
        }

        [Test]
        public void AttackZone_AndEnemyReach()
        {
            var b = New();
            var bishop = b.Add(Side.Player, Kind.Bishop, C(0, 0));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(3, 3));
            CollectionAssert.AreEquivalent(new[] { C(1, 1), C(2, 2), C(3, 3) }, b.AttackZone(bishop));
            int speed = Defs.Kinds[Kind.Swordsman].Speed;
            Assert.AreEqual(b.Cells().Count(c => c.Distance(foe.Cell) <= speed && b.At(c) == null), b.EnemyReach(foe).Count);
        }

        [Test]
        public void Heal_And_Order()
        {
            var (b, king, foe) = Duel(Kind.Rook, C(0, 0), C(0, 1));
            var r = Hero(b, Kind.Rook);
            r.Hp = 10;
            Assert.IsTrue(b.TryAbility(king, Ability.Heal, r.Cell));
            Assert.AreEqual(10 + Defs.Value(Ability.Heal, 1), r.Hp);
            king.UsedAbility = false;
            typeof(Battle).GetProperty("Ap").SetValue(b, 5);
            Assert.IsTrue(b.TryAbility(king, Ability.Order, r.Cell));
            b.TryAttack(r, foe);
            Assert.AreEqual(System.Math.Max(0, 8 - Defs.Kinds[Kind.Rook].Damage - Defs.Value(Ability.Order, 1)), foe.Hp);
            Assert.AreEqual(0, r.OrderBonus);
        }

        [Test]
        public void Aggro_MakesEnemyHitTheRook()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(0, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(2, 1));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(0, 1));
            b.Start(Side.Player);
            foe.Intents.Add(new Intent(IntentType.Strike, C(0, 0), 4));
            Assert.IsTrue(b.TryAbility(rook, Ability.Aggro, rook.Cell));
            Assert.IsFalse(b.Check);
            b.EndTurn();
            Assert.AreEqual(Phase.Player, b.Phase);
            Assert.AreEqual(rook.MaxHp - Defs.Kinds[Kind.Swordsman].Damage, rook.Hp);
        }

        [Test]
        public void Stun_SkipsTheTurn_NotTwiceInARow()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(0, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(2, 2));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(2, 3));
            b.Start(Side.Player);
            foe.Intents.Add(new Intent(IntentType.Strike, C(2, 2), 4));
            Assert.IsTrue(b.TryAbility(rook, Ability.Stun, foe.Cell));
            b.EndTurn();
            Assert.AreEqual(rook.MaxHp, rook.Hp);
            Assert.IsEmpty(foe.Intents);
            Assert.IsFalse(b.AbilityTargets(rook, Ability.Stun).Contains(foe.Cell));
        }

        [Test]
        public void Ricochet_BouncesForHalf()
        {
            var (b, _, foe) = Duel(Kind.Bishop, C(0, 0), C(4, 4));
            var second = b.Add(Side.Enemy, Kind.Swordsman, C(6, 5), 8);
            Assert.IsTrue(b.TryAbility(Hero(b, Kind.Bishop), Ability.Ricochet, foe.Cell));
            int shot = Defs.Value(Ability.Ricochet, 1);
            Assert.AreEqual(8 - shot, foe.Hp);
            Assert.AreEqual(8 - shot / 2, second.Hp);
        }

        [Test]
        public void Explosion_HitsOwn_OncePerHall_LiesTwoTurns()
        {
            var b = new Battle(new Grid(8, 8), 1);
            b.Add(Side.Player, Kind.King, C(0, 0));
            var bishop = b.Add(Side.Player, Kind.Bishop, C(4, 4));
            var pawn = b.Add(Side.Player, Kind.Pawn, C(4, 6));
            var foe = b.Add(Side.Enemy, Kind.Captain, C(4, 7));
            b.Start(Side.Player);
            Assert.IsTrue(b.TryAbility(bishop, Ability.Explosion, C(4, 7)));
            Assert.AreEqual(foe.MaxHp - Defs.ExplosionDamage(5), foe.Hp);
            Assert.IsFalse(pawn.Alive);
            Assert.IsFalse(b.CanAct(bishop));
            b.EndTurn(); Assert.IsFalse(b.CanAct(bishop));
            b.EndTurn(); Assert.IsFalse(b.CanAct(bishop));
            b.EndTurn(); if (bishop.Alive) Assert.IsTrue(b.CanAct(bishop));
        }

        [Test]
        public void Explosion_NeverOverTheKing()
        {
            var (b, king, _) = Duel(Kind.Bishop, C(5, 2), C(6, 2));
            foreach (var c in b.AbilityTargets(Hero(b, Kind.Bishop), Ability.Explosion)) Assert.Greater(c.Distance(king.Cell), 2);
        }

        [Test]
        public void Trample_CostsTwo_HitsAndPushes()
        {
            var (b, _, foe) = Duel(Kind.Knight, C(1, 0), C(2, 3));
            var n = Hero(b, Kind.Knight);
            Assert.IsTrue(b.TryAbility(n, Ability.Trample, C(2, 2)));
            Assert.AreEqual(3, b.Ap);
            Assert.AreEqual(8 - Defs.Value(Ability.Trample, 1), foe.Hp);
            Assert.AreEqual(C(2, 4), foe.Cell);
        }

        [Test]
        public void Gallop_CostsTwo_GivesThreeFreeMoves_ThisTurnOnly()
        {
            var (b, _, _) = Duel(Kind.Knight, C(1, 0), C(7, 7), Kind.Incubator);
            var n = Hero(b, Kind.Knight);
            Assert.IsTrue(b.TryAbility(n, Ability.Gallop, n.Cell));
            for (int i = 0; i < 3; i++) { Assert.IsTrue(b.TryMove(n, b.MoveOptions(n)[0])); Assert.AreEqual(3, b.Ap); }
            Assert.IsTrue(b.TryMove(n, b.MoveOptions(n)[0]));
            Assert.AreEqual(2, b.Ap, "the fourth is paid for");
            b.EndTurn();
            Assert.AreEqual(0, n.FreeMoves);
        }

        // ---- the king: never strikes, subdues

        [Test]
        public void King_NeverStrikes()
        {
            var b = New();
            var king = b.Add(Side.Player, Kind.King, C(3, 3));
            b.Add(Side.Enemy, Kind.Swordsman, C(3, 4));
            b.Start(Side.Player);
            Assert.IsEmpty(b.AttackOptions(king));
            Assert.IsEmpty(b.AttackZone(king));
        }

        [Test]
        public void Submit_OneCellAway_TheEnemyFightsForUs_OneTurn_OncePerHall()
        {
            var b = New();
            var king = b.Add(Side.Player, Kind.King, C(3, 3));
            var sword = b.Add(Side.Enemy, Kind.Swordsman, C(4, 4));
            var far = b.Add(Side.Enemy, Kind.Archer, C(4, 6));
            b.Start(Side.Player);
            CollectionAssert.AreEqual(new[] { sword.Cell }, b.AbilityTargets(king, Ability.Submit));
            Assert.IsTrue(b.TryAbility(king, Ability.Submit, sword.Cell));
            Assert.AreEqual(3, b.Ap);
            Assert.IsTrue(b.TryMove(sword, C(4, 5)));
            int hp = far.Hp;
            Assert.IsTrue(b.TryAttack(sword, far));
            Assert.AreEqual(Mathf0(hp - sword.Def.Damage), far.Hp);
            Assert.IsFalse(b.TryAttack(sword, far));
            Assert.AreEqual("Раз за зал", b.AbilityBlock(king, Ability.Submit));
            b.EndTurn();
            Assert.AreEqual(Side.Enemy, sword.Side);
            Assert.AreEqual(Phase.Player, b.Phase);
        }

        static int Mathf0(int x) => System.Math.Max(0, x);

        [Test]
        public void Submit_TheLastEnemy_IsNoVictory()
        {
            var b = New();
            var king = b.Add(Side.Player, Kind.King, C(3, 3));
            b.Add(Side.Player, Kind.Rook, C(0, 0));
            var foe = b.Add(Side.Enemy, Kind.Captain, C(4, 4));
            b.Start(Side.Player);
            Assert.IsTrue(b.TryAbility(king, Ability.Submit, foe.Cell));
            Assert.AreEqual(Phase.Player, b.Phase);
            Assert.IsEmpty(b.AttackOptions(Hero(b, Kind.Rook)), "ours don't strike it while it serves");
        }

        [Test]
        public void KingLeftAlone_IsALoss_TheSandsCanSave()
        {
            var b = New(ItemId.Sands);
            b.Add(Side.Player, Kind.King, C(0, 0));
            var pawn = b.Add(Side.Player, Kind.Pawn, C(6, 4), 1);
            b.Add(Side.Enemy, Kind.Swordsman, C(6, 5));
            b.Start(Side.Player);
            Assert.AreEqual("Герцог останется один", b.AbilityBlock(pawn, Ability.Sacrifice));
            b.EndTurn();
            Assert.IsFalse(pawn.Alive);
            Assert.AreEqual(Phase.Lost, b.Phase);
            Assert.IsTrue(b.KingAlone);
            Assert.AreEqual(Battle.AloneText, b.Log.Last(e => e.Type == Ev.Lose).Text);
            Assert.IsTrue(b.SaveWithSands());
            Assert.AreEqual(Phase.Player, b.Phase);
            Assert.IsFalse(b.KingAlone);
        }

        [Test]
        public void LastFigureAndLastEnemy_FallTogether_IsAVictory()
        {
            var b = New(ItemId.Thorns);
            b.Add(Side.Player, Kind.King, C(0, 0));
            var pawn = b.Add(Side.Player, Kind.Pawn, C(6, 4), 1);
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(6, 5), 1);
            b.Start(Side.Player);
            foe.Intents.Add(new Intent(IntentType.Strike, pawn.Cell, 4));
            Assert.IsTrue(b.TryItem(ItemId.Thorns, pawn.Cell));
            b.EndTurn();
            Assert.IsFalse(foe.Alive);
            Assert.AreEqual(Phase.Won, b.Phase);
        }

        [Test]
        public void Explosion_TakingTheLastFigureAndTheLastEnemy_IsAVictory()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(0, 0));
            var bishop = b.Add(Side.Player, Kind.Bishop, C(4, 4), 1);
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(4, 6), 1);
            b.Start(Side.Player);
            Assert.IsTrue(b.TryAbility(bishop, Ability.Explosion, C(4, 5)));
            Assert.IsFalse(bishop.Alive);
            Assert.IsFalse(foe.Alive);
            Assert.AreEqual(Phase.Won, b.Phase);
        }

        [Test]
        public void Bishop_HitsHarderFromAfar()
        {
            CollectionAssert.AreEqual(new[] { 2, 3, 4, 5, 6, 7, 7 }, Enumerable.Range(1, 7).Select(Defs.ShotDamage));
            var (b, _, foe) = Duel(Kind.Bishop, C(0, 0), C(1, 1), Kind.Queen);
            int hp = foe.Hp;
            Assert.IsTrue(b.TryAttack(Hero(b, Kind.Bishop), foe));
            Assert.AreEqual(hp - 2, foe.Hp);
        }

        // ---- blows at once, the king warned

        [Test]
        public void Enemies_StrikeAtOnce_ButOnlyShowAtTheKing()
        {
            for (int seed = 0; seed < 30; seed++)
            {
                var b = new Battle(new Grid(8, 8), seed);
                var king = b.Add(Side.Player, Kind.King, C(0, 0));
                var pawn = b.Add(Side.Player, Kind.Pawn, C(6, 4));
                b.Add(Side.Enemy, Kind.Swordsman, C(6, 5));
                b.Add(Side.Enemy, Kind.Swordsman, C(1, 3));
                b.Start(Side.Player);
                b.EndTurn();
                Assert.AreEqual(Phase.Player, b.Phase);
                Assert.IsTrue(king.Alive);
                foreach (var e in b.Alive(Side.Enemy)) foreach (var i in e.Intents)
                    Assert.IsTrue(b.HitCells(e, i).Contains(king.Cell), "only a check is shown ahead");
                Assert.Less(pawn.Hp, pawn.MaxHp, "the pawn was struck at once, seed " + seed);
            }
        }

        [Test]
        public void Enemies_DontKeepPointsTheyCouldStrikeWith()
        {
            for (int seed = 0; seed < 30; seed++)
            {
                var b = new Battle(new Grid(24, 8), seed);
                b.Add(Side.Player, Kind.King, C(0, 0));
                var rook = b.Add(Side.Player, Kind.Rook, C(22, 0));
                var foe = b.Add(Side.Enemy, Kind.SmallSlime, C(22, 7));   // two moves and a blow away
                b.Start(Side.Player);
                b.EndTurn();
                Assert.Less(rook.Hp, rook.MaxHp, "seed " + seed);
                Assert.AreEqual(5 - 2 * Defs.MoveCost - Defs.AttackCost, b.EnemyAp, foe.Cell.ToString());
            }
        }

        [Test]
        public void Journal_TellsWhatHappened()
        {
            var (b, _, foe) = Duel(Kind.Rook, C(0, 0), C(0, 3));
            b.TryAttack(Hero(b, Kind.Rook), foe);
            var lines = b.Log.Select(b.Tell).Where(l => l.Length > 0).ToList();
            CollectionAssert.Contains(lines, "Паладин бьёт. Цель: Костолом");
            CollectionAssert.Contains(lines, "Костолом: урон 3, осталось 5");
        }

        [Test]
        public void Sacrifice_GivesThree_EachPawn()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(0, 0));
            var p1 = b.Add(Side.Player, Kind.Pawn, C(2, 1));   // white: free
            var p2 = b.Add(Side.Player, Kind.Pawn, C(4, 1));
            b.Add(Side.Player, Kind.Rook, C(0, 7));
            b.Add(Side.Enemy, Kind.Swordsman, C(7, 7));
            b.Start(Side.Player);
            Assert.IsTrue(b.TryAbility(p1, Ability.Sacrifice, p1.Cell));
            Assert.AreEqual(8, b.Ap);
            Assert.IsFalse(p1.Alive);
            Assert.AreEqual(1, b.Alive(Side.Player).Count(u => u.Kind == Kind.Pawn));
            Assert.IsTrue(b.TryAbility(p2, Ability.Sacrifice, p2.Cell));
            Assert.AreEqual(9, b.Ap);
            Assert.IsFalse(p2.Alive);
        }

        [Test]
        public void Dash_And_Heir()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var pawn = b.Add(Side.Player, Kind.Pawn, C(3, 3));
            var knight = b.Add(Side.Player, Kind.Knight, C(3, 5), 1);
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(3, 6));
            b.Start(Side.Player);
            foe.Intents.Clear();
            foe.Intents.Add(new Intent(IntentType.Strike, C(3, 5), 6));
            b.EndTurn();
            Assert.IsFalse(knight.Alive);
            Assert.AreEqual(Kind.Knight, b.Relics[C(3, 5)]);
            foe.Cell = C(0, 7);   // off the relic, if it has gone there to guard it
            pawn.Hp = 2;
            Assert.IsTrue(b.TryAbility(pawn, Ability.Dash, C(3, 5)));
            Assert.AreEqual(Kind.Knight, pawn.Kind);
            Assert.AreEqual(Defs.Kinds[Kind.Knight].Hp / 2, pawn.Hp);
            Assert.AreEqual(0, b.Relics.Count);
        }

        [Test]
        public void Relic_ComesBackWithTheSands_OnlyPawnsTakeIt()
        {
            var b = New(ItemId.Sands);
            var king = b.Add(Side.Player, Kind.King, C(7, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(3, 5), 1);
            var bishop = b.Add(Side.Player, Kind.Bishop, C(1, 3));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(3, 6));
            b.Start(Side.Player);
            foe.Intents.Clear();
            foe.Intents.Add(new Intent(IntentType.Strike, C(3, 5), 6));
            b.EndTurn();
            Assert.AreEqual(1, b.Relics.Count);
            foe.Cell = C(0, 7);
            Assert.IsTrue(b.TryMove(bishop, C(3, 5)));
            Assert.AreEqual(Kind.Bishop, bishop.Kind);
            Assert.AreEqual(1, b.Relics.Count);
            Assert.IsTrue(b.TryItem(ItemId.Sands, king.Cell));
            Assert.AreEqual(0, b.Relics.Count);
        }

        [Test]
        public void Castle_SwapsKingAndRook_Once()
        {
            var (b, king, _) = Duel(Kind.Rook, C(0, 0), C(0, 7));
            Assert.IsTrue(b.TryCastle());
            Assert.AreEqual(C(0, 0), king.Cell);
            Assert.IsFalse(b.TryCastle());
        }

        [Test]
        public void Slime_SplitsInTwo()
        {
            var (b, _, foe) = Duel(Kind.Rook, C(0, 0), C(0, 4), Kind.Slime);
            foe.Hp = 2;
            b.TryAttack(Hero(b, Kind.Rook), foe);
            Assert.AreEqual(2, b.Alive(Side.Enemy).Count(u => u.Kind == Kind.SmallSlime));
            Assert.AreEqual(Phase.Player, b.Phase);
        }

        [Test]
        public void Incubator_SpawnsUpToThree_AndMustBreak()
        {
            var (b, king, foe) = Duel(Kind.Rook, C(6, 0), C(0, 7), Kind.Incubator);
            for (int i = 0; i < 14 && b.Phase == Phase.Player; i++)
            {
                foreach (var s in b.Alive(Side.Enemy).Where(u => u.Kind == Kind.SmallSlime)) s.Intents.Clear();
                b.EndTurn();
                Assert.LessOrEqual(b.Alive(Side.Enemy).Count(u => u.Kind == Kind.SmallSlime), 3);
            }
            Assert.IsTrue(b.Units.Any(u => u.Kind == Kind.SmallSlime));
        }

        // ---- items

        [Test]
        public void Item_HammerHeals_CostsOne_AndIsSpent()
        {
            var (b, _, _) = Duel(Kind.Rook, C(0, 0), C(0, 7), Kind.Swordsman, ItemId.Hammer);
            var r = Hero(b, Kind.Rook);
            r.Hp = 5;
            Assert.IsTrue(b.TryItem(ItemId.Hammer, r.Cell));
            Assert.AreEqual(11, r.Hp);
            Assert.AreEqual(4, b.Ap);
            Assert.IsEmpty(b.Items);
        }

        [Test]
        public void Item_Stick_GivesApOnKill()
        {
            var (b, _, foe) = Duel(Kind.Rook, C(0, 0), C(0, 7), Kind.Archer, ItemId.Stick);
            b.Add(Side.Enemy, Kind.Swordsman, C(5, 7));
            foe.Hp = 4;
            Assert.IsTrue(b.TryItem(ItemId.Stick, foe.Cell));
            Assert.IsFalse(foe.Alive);
            Assert.AreEqual(5, b.Ap);
        }

        [Test]
        public void Item_Cloak_HidesFromABlow()
        {
            var b = New(ItemId.Cloak);
            var king = b.Add(Side.Player, Kind.King, C(0, 0));
            var foe = b.Add(Side.Enemy, Kind.SmallSlime, C(1, 1));
            b.Start(Side.Player);
            foe.Intents.Add(new Intent(IntentType.Strike, C(0, 0), 2));
            b.TryItem(ItemId.Cloak, king.Cell);
            Assert.IsFalse(b.Check);
            b.EndTurn();
            Assert.IsTrue(king.Alive);
            Assert.IsFalse(king.Cloaked);
        }

        [Test]
        public void Item_Thorns_ReturnAllDamage()
        {
            var b = New(ItemId.Thorns);
            b.Add(Side.Player, Kind.King, C(7, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(0, 0));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(0, 1));
            b.Start(Side.Player);
            foe.Intents.Add(new Intent(IntentType.Strike, C(0, 0), 4));
            b.TryItem(ItemId.Thorns, rook.Cell);
            NoPoints(b);
            b.EndTurn();
            Assert.AreEqual(rook.MaxHp - 4, rook.Hp);
            Assert.AreEqual(foe.MaxHp - 4, foe.Hp);
        }

        [Test]
        public void Item_Kiznaiver_SharesDamage_NotTheKing()
        {
            var (b, king, foe) = Duel(Kind.Rook, C(0, 0), C(0, 4), Kind.Swordsman, ItemId.Kiznaiver);
            var foe2 = b.Add(Side.Enemy, Kind.Swordsman, C(1, 5), 8);
            Assert.IsFalse(b.ItemTargets(ItemId.Kiznaiver).Contains(king.Cell));
            Assert.IsTrue(b.TryItem(ItemId.Kiznaiver, foe.Cell));
            b.TryAttack(Hero(b, Kind.Rook), foe);
            int blow = Defs.Kinds[Kind.Rook].Damage;
            Assert.AreEqual(8 - (blow - blow / 2), foe.Hp);
            Assert.AreEqual(8 - blow / 2, foe2.Hp);
        }

        [Test]
        public void Item_Reincarnation_FirstTurnOnly_RevivesHalf()
        {
            var (b, _, foe) = Duel(Kind.Rook, C(0, 0), C(0, 7), Kind.Swordsman, ItemId.Reincarnation, ItemId.Reincarnation);
            var r = Hero(b, Kind.Rook);
            Assert.IsTrue(b.TryItem(ItemId.Reincarnation, r.Cell));
            b.EndTurn();
            Assert.AreEqual("Только на 1 ходу", b.ItemBlock(ItemId.Reincarnation));
            r.Hp = 1;
            foe.Cell = C(0, 1);
            foe.Intents.Clear();
            foe.Intents.Add(new Intent(IntentType.Strike, r.Cell, 4));
            b.EndTurn();
            Assert.AreEqual(14, b.Log.Single(e => e.Type == Ev.Revive).Hp);
            Assert.IsTrue(r.Alive);
        }

        [Test]
        public void Item_Sands_BringBackHpAndTheDead_NotItems()
        {
            var (b, king, foe) = Duel(Kind.Rook, C(0, 0), C(7, 7), Kind.Swordsman, ItemId.Sands, ItemId.Hammer);
            var r = Hero(b, Kind.Rook);
            r.Hp = 10;
            b.TryItem(ItemId.Hammer, r.Cell);
            b.EndTurn();
            r.Hp = 0;
            Assert.IsTrue(b.TryItem(ItemId.Sands, king.Cell));
            Assert.IsTrue(Hero(b, Kind.Rook).Alive);
            Assert.AreEqual(1, b.Turn);
            Assert.IsEmpty(b.Items);
        }

        [Test]
        public void Sands_OfferedWhenTheKingFalls()
        {
            var b = New(ItemId.Sands);
            b.Add(Side.Player, Kind.King, C(0, 0));
            var foe = b.Add(Side.Enemy, Kind.SmallSlime, C(1, 1));
            b.Start(Side.Player);
            foe.Intents.Add(new Intent(IntentType.Strike, C(0, 0), 2));
            b.EndTurn();
            Assert.IsTrue(b.CanSaveWithSands);
            Assert.IsTrue(b.SaveWithSands());
            Assert.AreEqual(Phase.Player, b.Phase);
            Assert.IsTrue(b.King.Alive);
        }

        [Test]
        public void Item_Shackles_MakeEveryMoveDearer_TeleportMoves()
        {
            var (b, _, foe) = Duel(Kind.Rook, C(0, 0), C(0, 7), Kind.Swordsman, ItemId.Shackles, ItemId.Teleport);
            b.TryItem(ItemId.Shackles, foe.Cell);
            Assert.IsTrue(b.TryItem(ItemId.Teleport, C(0, 0), C(5, 3)));
            Assert.AreEqual(C(5, 3), Hero(b, Kind.Rook).Cell);
            Assert.AreEqual(2, b.MoveCost(foe));
        }

        [Test]
        public void EnemyFirst_NobodyIsHurtBeforeThePlayersTurn()
        {
            var b = New();
            var king = b.Add(Side.Player, Kind.King, C(3, 0));
            b.Add(Side.Enemy, Kind.Archer, C(3, 4));
            b.Add(Side.Enemy, Kind.Swordsman, C(3, 2));
            b.Start(Side.Enemy);
            Assert.AreEqual(Phase.Player, b.Phase);
            Assert.IsTrue(king.Alive);
            Assert.IsFalse(b.Check);
            Assert.IsFalse(b.Log.Any(e => e.Type == Ev.Hit));
        }

        [Test]
        public void Deploy_OnlyInItsOwnRow()
        {
            var b = New();
            var king = b.Add(Side.Player, Kind.King, C(3, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(0, 0));
            Assert.IsFalse(b.TryDeploy(king, C(3, 1)));
            Assert.IsTrue(b.TryDeploy(king, C(0, 0)));
            Assert.AreEqual(C(3, 0), rook.Cell);
        }

        // The archer aims at the pawn standing before the king; a swordsman kills the pawn first. No check was shown: the king lives.
        [Test]
        public void King_DiesOnlyFromACheckThatWasShown()
        {
            var b = New();
            var king = b.Add(Side.Player, Kind.King, C(0, 0));
            var pawn = b.Add(Side.Player, Kind.Pawn, C(0, 2), 1);
            b.Add(Side.Player, Kind.Rook, C(7, 0));
            var sword = b.Add(Side.Enemy, Kind.Swordsman, C(1, 2));
            var archer = b.Add(Side.Enemy, Kind.Archer, C(0, 4));
            b.Start(Side.Player);
            sword.Intents.Clear(); archer.Intents.Clear();
            sword.Intents.Add(new Intent(IntentType.Strike, C(0, 2), 6));
            archer.Intents.Add(new Intent(IntentType.Shot, archer.Cell, 5, 0, -1, 5));
            Assert.IsFalse(b.Check);
            b.EndTurn();
            Assert.IsFalse(pawn.Alive);
            Assert.IsTrue(king.Alive);
            Assert.AreEqual(Phase.Player, b.Phase);
        }

        [Test]
        public void Kiznaiver_ThreadBreaksBeyondTwoCells()
        {
            var b = New(ItemId.Kiznaiver);
            b.Add(Side.Player, Kind.King, C(7, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(0, 0));
            var pawn = b.Add(Side.Player, Kind.Pawn, C(1, 0));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(0, 4));
            b.Start(Side.Player);
            Assert.IsTrue(b.TryItem(ItemId.Kiznaiver, rook.Cell));
            Assert.AreEqual(2, rook.LinkTurns);
            Assert.IsTrue(b.TryAttack(rook, foe));   // runs up the whole file
            Assert.AreEqual(0, rook.LinkTurns);
            Assert.AreEqual(0, pawn.LinkTurns);
        }

        [Test]
        public void Capture_IsPlayedBeforeTheVictory()
        {
            var (b, _, foe) = Duel(Kind.Rook, C(0, 0), C(0, 4));
            foe.Hp = 1;
            Assert.IsTrue(b.TryAttack(Hero(b, Kind.Rook), foe));
            Assert.AreEqual(Phase.Won, b.Phase);
            Assert.AreEqual(Ev.Win, b.Log.Last().Type);
        }

        [Test]
        public void Orders_AreObeyed_WhenTheRulesAllow()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            b.Add(Side.Player, Kind.Rook, C(0, 2));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(3, 6));
            b.Start(Side.Player);
            Assert.IsTrue(b.EnemyStrikes());
            var options = b.Options(foe, 5);
            Assert.Greater(options.Count, 1);
            var back = options.Last();
            b.EnemyMoves(new Dictionary<int, EnemyOption> { [foe.Id] = back });
            Assert.AreEqual(back.Cell, foe.Cell);
            Assert.AreEqual(Phase.Player, b.Phase);
        }

        [Test]
        public void Orders_AgainstTheRules_AreIgnored()
        {
            var b = new Battle(new Grid(24, 8), 1);
            var king = b.Add(Side.Player, Kind.King, C(23, 0));
            b.Add(Side.Player, Kind.Rook, C(0, 2));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(3, 6));
            b.Start(Side.Player);
            Assert.IsTrue(b.EnemyStrikes());
            // straight to the king across the whole field: too far
            b.EnemyMoves(new Dictionary<int, EnemyOption> { [foe.Id] = new EnemyOption { Cell = C(23, 1), Intent = new Intent(IntentType.Strike, king.Cell, 99) } });
            Assert.AreNotEqual(C(23, 1), foe.Cell);
            Assert.IsTrue(foe.Intents.All(i => i.Damage < 99));
        }

        [Test]
        public void Enemies_DontStandInTheirOwnFire()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var b = new Battle(new Grid(8, 8), seed, null, null, null, HallPlan.Plain(1));
                b.Add(Side.Player, Kind.King, C(7, 0));
                b.Add(Side.Player, Kind.Rook, C(2, 1));
                b.Add(Side.Player, Kind.Pawn, C(4, 1));
                b.Add(Side.Enemy, Kind.Archer, C(2, 6));
                b.Add(Side.Enemy, Kind.Swordsman, C(3, 7));
                b.Start(Side.Player);
                b.EndTurn();
                if (b.Phase != Phase.Player) continue;
                foreach (var e in b.Alive(Side.Enemy)) foreach (var i in e.Intents)
                    Assert.IsFalse(b.HitCells(e, i).Select(b.At).Any(t => t != null && t.Side == Side.Enemy), "seed " + seed);
            }
        }
    }
}
