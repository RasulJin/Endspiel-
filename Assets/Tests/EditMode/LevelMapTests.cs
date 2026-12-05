using System.IO;
using System.Linq;
using Jam.Core;
using NUnit.Framework;

namespace Jam.Tests
{
    public class LevelMapTests
    {
        static string Level1 => File.ReadAllText("Assets/Resources/Levels/level1.txt");

        // rows are given top (far) first, as in the file
        static LevelMap Tiny(string[] map, string[] heights) =>
            LevelMap.Parse("[map]\n" + string.Join("\n", map) + "\n[height]\n" + string.Join("\n", heights) + "\n[figures]\n");

        [Test]
        public void Parse_Level1_SizeAndFigures()
        {
            var m = LevelMap.Parse(Level1);
            Assert.AreEqual(24, m.Width);
            Assert.AreEqual(18, m.Height);
            Assert.AreEqual(5, m.Figures.Count);
            Assert.IsTrue(m.Figures.Any(f => f.Model == "Warrior" && f.X == 3 && f.Y == 3 && !f.Key));
            Assert.IsTrue(m.Figures.Any(f => f.Model == null && f.X == 17 && f.Y == 4 && f.Key));
        }

        [Test]
        public void ShortRows_PaddedWithSpace()
        {
            var m = Tiny(new[] { "...", "." }, new[] { "000", "0" });
            Assert.AreEqual(3, m.Width);
            Assert.AreEqual(' ', m.At(2, 0));
            Assert.AreEqual(' ', m.At(-1, 0));
            Assert.AreEqual('.', m.At(0, 1));
        }

        [Test]
        public void Walkable_PropsAndDoors()
        {
            foreach (var c in ".,^v><xngE") Assert.IsTrue(LevelMap.Walkable(c), c.ToString());
            foreach (var c in "TOdKDPFco ") Assert.IsFalse(LevelMap.Walkable(c), c.ToString());
        }

        [Test]
        public void Reach_UpStairs_NotUpLedge()
        {
            // far row (y=2) is a level-1 floor; middle row: a stair at x=0, plain level-0 floor at x=1 and 2
            var m = Tiny(new[] { "...", "^..", "..." }, new[] { "111", "000", "000" });
            var g = m.ToGrid();
            var reach = g.Reach(new Cell(1, 0), 4, c => false);
            Assert.IsTrue(reach.Contains(new Cell(0, 2)), "up the stair");
            var direct = g.Reach(new Cell(2, 1), 1, c => false);
            Assert.IsFalse(direct.Contains(new Cell(2, 2)), "not up a 1-level ledge without a stair");
        }

        [Test]
        public void Reach_DownStairs()
        {
            var m = Tiny(new[] { "...", "^..", "..." }, new[] { "111", "000", "000" });
            var reach = m.ToGrid().Reach(new Cell(2, 2), 6, c => false);   // 3 steps to the stair, 3 more to the far corner
            Assert.IsTrue(reach.Contains(new Cell(0, 1)));
            Assert.IsTrue(reach.Contains(new Cell(2, 0)));
        }

        // A prop that covers a whole walkable cell (a puddle slab, a rubble pile) hides the move highlight under it, yet the
        // cell can still be stepped on: such props stay off the field.
        [Test]
        public void NoWholeCellProp_HidesAWalkableCell()
        {
            var lib = ArtLibrary.Load();
            var bad = new System.Collections.Generic.List<string>();
            foreach (var file in Directory.GetFiles("Assets/Resources/Levels", "hall*.txt"))
            {
                var map = LevelMap.Parse(File.ReadAllText(file));
                foreach (var p in map.Props)
                {
                    int x = UnityEngine.Mathf.RoundToInt(p.X), y = UnityEngine.Mathf.RoundToInt(p.Y);
                    if (UnityEngine.Mathf.Abs(p.X - x) > 0.1f || UnityEngine.Mathf.Abs(p.Y - y) > 0.1f) continue;   // set in a corner
                    if (!LevelMap.Walkable(map.At(x, y)) || lib.Get(p.Model) is not { } model) continue;
                    var go = UnityEngine.Object.Instantiate(model);
                    var rs = go.GetComponentsInChildren<UnityEngine.Renderer>();
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    UnityEngine.Object.DestroyImmediate(go);
                    float w = b.size.x * p.Scale, d = b.size.z * p.Scale;   // a cell-sized slab or heap, not a long root or a flat carpet
                    if (w > 0.9f && w < 1.3f && d > 0.9f && d < 1.3f && b.max.y * p.Scale > 0.05f)
                        bad.Add(Path.GetFileName(file) + ": " + p.Model + " " + x + " " + y);
                }
            }
            Assert.IsEmpty(bad, string.Join("; ", bad));
        }
    }
}
