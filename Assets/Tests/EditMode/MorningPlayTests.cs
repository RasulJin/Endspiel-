using System.Linq;
using System.Reflection;
using Jam.Core;
using NUnit.Framework;

namespace Jam.Tests
{
    // What the player found playing on 5 December, morning: the Duchess's dead fall with her; her called two stay down.
    public class MorningPlayTests
    {
        static Cell C(int x, int y) => new Cell(x, y);

        [Test]
        public void Duchess_Falls_AndHerDeadFallWithHer()
        {
            var b = new Battle(new Grid(12, 12), 1, null, null, null, HallPlan.Plain(1));
            b.Add(Side.Player, Kind.King, C(11, 0));
            var n = b.Add(Side.Player, Kind.Knight, C(2, 6));
            b.Add(Side.Enemy, Kind.Swordsman, C(9, 9));
            b.Add(Side.Enemy, Kind.Slime, C(0, 11));
            var q = b.Add(Side.Enemy, Kind.Queen, C(3, 8));
            b.Start(Side.Player);
            q.Hp = 1;
            Assert.IsTrue(b.TryAttack(n, q));
            Assert.AreEqual(0, b.Units.Count(u => u.Alive && u.Born == Side.Enemy), "the Lich's hold is broken");
            Assert.IsFalse(b.Units.Any(u => u.Kind == Kind.SmallSlime), "nothing splits");
            Assert.AreEqual(Phase.Won, b.Phase);
        }

        [Test]
        public void Duchess_CalledTwo_DontRiseAgain()
        {
            var b = new Battle(new Grid(12, 12), 1, null, null, null, HallPlan.Plain(1));
            b.KingTargetsMax = 0;
            b.Add(Side.Player, Kind.King, C(11, 0));
            var n = b.Add(Side.Player, Kind.Knight, C(9, 3));
            n.Hp = n.MaxHp = 60;
            var q = b.Add(Side.Enemy, Kind.Queen, C(2, 10));
            b.Start(Side.Player);
            q.Hp = q.MaxHp / 2;
            b.EndTurn();
            var called = b.Units.Where(u => u.Born == Side.Enemy && u.Kind == Kind.Swordsman).ToList();
            Assert.AreEqual(2, called.Count, "two at half strength");
            Assert.IsTrue(called.All(u => u.Called));
            Assert.IsTrue(Battle.InAura(q, called[0].Cell));
            var reach = typeof(Battle).GetMethod("QueenReach", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNull(reach.Invoke(b, new object[] { called[0] }), "her circle does not raise them");
        }
        [Test]
        public void Heal_HalfNow_HalfWhenTheNextTurnBegins_ThenRestsTwo()
        {
            var b = new Battle(new Grid(12, 12), 1, null, null, null, HallPlan.Plain(1));
            b.KingTargetsMax = 0;
            var king = b.Add(Side.Player, Kind.King, C(5, 0));
            var r = b.Add(Side.Player, Kind.Rook, C(6, 0));
            b.Add(Side.Enemy, Kind.Swordsman, C(11, 11));
            b.Start(Side.Player);
            r.Hp = 4;
            Assert.IsTrue(b.TryAbility(king, Ability.Heal, r.Cell));
            Assert.AreEqual(4 + 6, r.Hp, "six now");
            Assert.AreEqual(2, b.Resting(king, Ability.Heal));
            b.EndTurn();
            Assert.AreEqual(4 + 12, r.Hp, "six more when the next turn begins");
        }

        [Test]
        public void Auction_TheSkill_HasTheTradersFixedPrice_AndHeNeverBidsOnIt()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var run = new Run(seed);
                typeof(Run).GetProperty("Gold").SetValue(run, 60);
                var a = new Auction(run);
                var skill = a.Lots.FirstOrDefault(l => l.Ability != null);
                if (skill == null) continue;
                Assert.AreEqual(Auction.SkillPrice, skill.Answer);
                Assert.IsFalse(a.CanRaise(skill));
                Assert.IsTrue(a.Bid(skill), "his money can't take it from the player");
                foreach (var l in a.Lots.Where(l => l.Item != null)) Assert.AreEqual(Defs.Items[l.Item.Value].Price + Auction.ItemMarkup, l.Answer, "his three lots cost more");
                return;
            }
            Assert.Fail("no auction with a skill");
        }
        [Test]
        public void Rook_HitsTwo_OnTheThreeCellsInFront()
        {
            var b = new Battle(new Grid(8, 8), 1, null, null, null, HallPlan.Plain(1));
            b.Add(Side.Player, Kind.King, C(7, 0));
            var r = b.Add(Side.Player, Kind.Rook, C(3, 1));
            var front = b.Add(Side.Enemy, Kind.Swordsman, C(3, 3));
            var left = b.Add(Side.Enemy, Kind.Swordsman, C(2, 3));
            var right = b.Add(Side.Enemy, Kind.Swordsman, C(4, 3));
            var behind = b.Add(Side.Enemy, Kind.Swordsman, C(3, 4));
            b.Start(Side.Player);
            int hp = front.Hp;
            Assert.IsTrue(b.TryAttack(r, front));
            Assert.AreEqual(2, Defs.Kinds[Kind.Rook].Damage);
            Assert.AreEqual(hp - 2, front.Hp);
            Assert.AreEqual(hp - 2, left.Hp);
            Assert.AreEqual(hp - 2, right.Hp);
            Assert.AreEqual(hp, behind.Hp, "only the row in front");
        }
    }
}
