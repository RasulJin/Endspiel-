using Jam.Core;
using NUnit.Framework;

namespace Jam.Tests
{
    public class DiceTests
    {
        [Test]
        public void D20_AlwaysOneToTwenty()
        {
            var dice = new Dice(1);
            bool one = false, twenty = false;
            for (int i = 0; i < 10000; i++)
            {
                var r = dice.D20();
                Assert.That(r.Natural, Is.InRange(1, 20));
                one |= r.Natural == 1;
                twenty |= r.Natural == 20;
            }
            Assert.IsTrue(one && twenty);
        }

        [Test]
        public void Roll_CritAndFumbleIgnoreModifier()
        {
            Assert.IsTrue(new Roll(20, -10).Beats(8));
            Assert.IsFalse(new Roll(1, 30).Beats(8));
            Assert.IsTrue(new Roll(5, 3).Beats(8));
            Assert.IsFalse(new Roll(5, 2).Beats(8));
        }
    }
}
