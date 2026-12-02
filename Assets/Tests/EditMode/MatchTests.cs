using System.Linq;
using Jam.Core;
using NUnit.Framework;

namespace Jam.Tests
{
    public class MatchTests
    {
        static Unit Hero(string id, int x, int y) => new Unit(id, Team.Heroes, new Cell(x, y), 6);
        static Unit Foe(string id, int x, int y) => new Unit(id, Team.Master, new Cell(x, y), 4);

        // The first seed whose first d20 lands in [lo, hi].
        static int SeedFirst(int lo, int hi)
        {
            for (int s = 0; ; s++) { var n = new Dice(s).D20().Natural; if (n >= lo && n <= hi) return s; }
        }

        [Test]
        public void Move_SpendsOneAction_AndBlocksSecondPastZero()
        {
            var h = Hero("warrior", 0, 0);
            var m = new Match(new Grid(8, 6), new[] { h }, new Dice(0));
            Assert.IsTrue(m.TryMove(h, new Cell(2, 0)));
            Assert.AreEqual(1, h.ActionsLeft);
            Assert.IsTrue(m.TryMove(h, new Cell(2, 2)));
            Assert.AreEqual(0, h.ActionsLeft);
            Assert.IsEmpty(m.MoveOptions(h));
            Assert.IsFalse(m.TryMove(h, new Cell(3, 2)));
            Assert.AreEqual(new Cell(2, 2), h.Cell);
        }

        [Test]
        public void Move_ToOccupiedOrUnreachable_FalseAndNoActionSpent()
        {
            var h = Hero("warrior", 0, 0);
            var t = Hero("thief", 1, 0);
            var grid = new Grid(8, 6);
            grid.Block(new Cell(0, 1));
            var m = new Match(grid, new[] { h, t }, new Dice(0));
            Assert.IsFalse(m.TryMove(h, new Cell(1, 0)));  // occupied
            Assert.IsFalse(m.TryMove(h, new Cell(0, 1)));  // wall
            Assert.IsFalse(m.TryMove(h, new Cell(7, 5)));  // too far
            Assert.AreEqual(2, h.ActionsLeft);
            Assert.AreEqual(new Cell(0, 0), h.Cell);
        }

        [Test]
        public void Orders_IgnoredOutsidePlayerPhase()
        {
            var h = Hero("warrior", 0, 0);
            var m = new Match(new Grid(8, 6), new[] { h, Foe("ghoul", 7, 5) }, new Dice(0));
            m.EndPlayerTurn();
            Assert.AreEqual(Phase.Master, m.Phase);
            Assert.IsFalse(m.TryMove(h, new Cell(1, 0)));
            Assert.IsEmpty(m.MoveOptions(h));
        }

        [Test]
        public void Attack_OnlyAdjacent_HitDealsTwo()
        {
            var h = Hero("warrior", 0, 0);
            var near = Foe("ghoul", 1, 0);
            var far = Foe("ghoul2", 5, 5);
            var m = new Match(new Grid(8, 6), new[] { h, near, far }, new Dice(SeedFirst(8, 20)));
            Roll seen = default;
            m.Attacked += (target, r) => seen = r;
            Assert.IsFalse(m.TryAttack(h, far, out _));
            Assert.AreEqual(2, h.ActionsLeft);
            Assert.IsTrue(m.TryAttack(h, near, out var roll));
            Assert.IsTrue(roll.Beats(8));
            Assert.AreEqual(roll.Natural, seen.Natural);
            Assert.AreEqual(2, near.Hp);
            Assert.AreEqual(1, h.ActionsLeft);
        }

        [Test]
        public void MasterTurn_EnemyStepsTowardNearestHero_ThenResetsActions()
        {
            var h = Hero("warrior", 0, 0);
            var f = Foe("ghoul", 5, 0);
            var m = new Match(new Grid(8, 6), new[] { h, f }, new Dice(0));
            m.TryMove(h, new Cell(0, 1));
            m.EndPlayerTurn();
            m.RunMasterTurn();
            Assert.AreEqual(1, f.Cell.Distance(new Cell(5, 0)));
            Assert.Less(f.Cell.Distance(h.Cell), new Cell(5, 0).Distance(h.Cell));
            Assert.AreEqual(Phase.Player, m.Phase);
            Assert.AreEqual(2, h.ActionsLeft);
        }

        [Test]
        public void MasterTurn_AdjacentEnemyAttacks()
        {
            var h = Hero("warrior", 0, 0);
            var f = Foe("ghoul", 1, 0);
            var m = new Match(new Grid(8, 6), new[] { h, f }, new Dice(SeedFirst(8, 20)));
            m.EndPlayerTurn();
            m.RunMasterTurn();
            Assert.AreEqual(new Cell(1, 0), f.Cell);
            Assert.AreEqual(4, h.Hp);
        }

        [Test]
        public void MasterTurn_AllHeroesDead_PhaseOver()
        {
            var h = Hero("warrior", 0, 0);
            h.Hp = 2;
            var f = Foe("ghoul", 1, 0);
            var m = new Match(new Grid(8, 6), new[] { h, f }, new Dice(SeedFirst(8, 20)));
            m.EndPlayerTurn();
            m.RunMasterTurn();
            Assert.IsFalse(h.Alive);
            Assert.AreEqual(Phase.Over, m.Phase);
        }
    }
}
