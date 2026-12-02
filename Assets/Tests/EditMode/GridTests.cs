using System.Linq;
using Jam.Core;
using NUnit.Framework;

namespace Jam.Tests
{
    public class GridTests
    {
        static bool None(Cell c) => false;

        [Test]
        public void Reach_OpenGrid_ManhattanDiamond()
        {
            var g = new Grid(8, 6);
            Assert.AreEqual(4, g.Reach(new Cell(3, 3), 1, None).Count);
            Assert.AreEqual(12, g.Reach(new Cell(3, 3), 2, None).Count);
        }

        [Test]
        public void Reach_StopsAtWallsAndUnits()
        {
            var g = new Grid(8, 6);
            g.Block(new Cell(4, 3));
            var reach = g.Reach(new Cell(3, 3), 1, c => c.Equals(new Cell(2, 3)));
            Assert.AreEqual(2, reach.Count);
            Assert.IsFalse(reach.Contains(new Cell(3, 3)));
        }

        [Test]
        public void Reach_ClipsToBounds() => Assert.AreEqual(2, new Grid(8, 6).Reach(new Cell(0, 0), 1, None).Count);

        [Test]
        public void Path_GoesAroundWall()
        {
            var g = new Grid(8, 6);
            g.Block(new Cell(1, 0));
            g.Block(new Cell(1, 1));
            var path = g.Path(new Cell(0, 0), new Cell(2, 0), None);
            Assert.AreEqual(6, path.Count); // (0,1)(0,2)(1,2)(2,2)(2,1)(2,0)
            Assert.AreEqual(new Cell(2, 0), path.Last());
            Assert.IsFalse(path.Any(g.IsBlocked));
        }

        [Test]
        public void Path_Unreachable_Empty()
        {
            var g = new Grid(3, 3);
            g.Block(new Cell(1, 0)); g.Block(new Cell(1, 1)); g.Block(new Cell(1, 2));
            Assert.IsEmpty(g.Path(new Cell(0, 0), new Cell(2, 0), None));
        }
    }
}
