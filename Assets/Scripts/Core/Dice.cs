using System;

namespace Jam.Core
{
    // A d20 throw: the die's face and what's added to it. A natural 20 always succeeds, a natural 1 always fails.
    public readonly struct Roll
    {
        public readonly int Natural, Modifier;
        public Roll(int natural, int modifier) { Natural = natural; Modifier = modifier; }
        public int Total => Natural + Modifier;
        public bool IsCrit => Natural == 20;
        public bool IsFumble => Natural == 1;
        public bool Beats(int target) => IsCrit || (!IsFumble && Total >= target);
    }

    public class Dice
    {
        readonly Random random;
        public Dice(int seed) { random = new Random(seed); }
        public Roll D20(int modifier = 0) => new Roll(random.Next(1, 21), modifier);
    }
}
