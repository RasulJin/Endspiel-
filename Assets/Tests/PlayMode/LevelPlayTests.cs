using System.Collections;
using System.Linq;
using Jam.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jam.PlayTests
{
    public class LevelPlayTests
    {
        Table table;

        [TearDown]
        public void TearDown()
        {
            if (table != null) Object.Destroy(table.Root.gameObject);
        }

        [UnityTest]
        public IEnumerator Build_Level1_NoMissingModels()
        {
            table = TableBootstrap.Build(TableBootstrap.LoadLevel("level1"));
            yield return null;
            LogAssert.NoUnexpectedReceived();   // LevelView warns "missing <model>" for every model the library lacks
            Assert.Greater(table.Root.GetComponentsInChildren<Renderer>().Length, 500);
        }

        [UnityTest]
        public IEnumerator RevealedFloorCells_HaveFloor()
        {
            table = TableBootstrap.Build(TableBootstrap.LoadLevel("level1"));
            yield return null;
            var map = table.Level.Map;
            int checkedCells = 0;
            foreach (var c in table.Level.Revealed)
            {
                if (!LevelMap.Walkable(map.At(c.X, c.Y))) continue;
                Assert.IsTrue(table.Level.Floors.ContainsKey(c), $"no floor at {c}");
                checkedCells++;
            }
            Assert.Greater(checkedCells, 20);
        }

        [UnityTest]
        public IEnumerator ToWorld_RaisedCellIsHigher()
        {
            table = TableBootstrap.Build(TableBootstrap.LoadLevel("level1"));
            yield return null;
            // level 1 floor (the gallery) above level 0 (the start room)
            Assert.AreEqual(1, table.Level.Map.Level(2, 9));
            Assert.AreEqual(0, table.Level.Map.Level(2, 7));
            Assert.Greater(table.Level.ToWorld(new Cell(2, 9)).y, table.Level.ToWorld(new Cell(2, 7)).y + 0.9f);
        }

        [UnityTest]
        public IEnumerator Camera_FramesParty()
        {
            table = TableBootstrap.Build(TableBootstrap.LoadLevel("level1"));
            yield return null;
            foreach (var aspect in new[] { 16f / 9f, 16f / 10f, 4f / 3f })
            {
                table.Camera.aspect = aspect;
                table.Camera.GetComponent<TableCamera>().Snap();
                foreach (var hero in table.Match.Units.Where(u => u.Team == Team.Heroes))
                {
                    var p = table.Camera.WorldToViewportPoint(table.Level.ToWorld(hero.Cell));
                    Assert.That(p.x, Is.InRange(0.05f, 0.95f), $"{hero.Id} x at {aspect}");
                    Assert.That(p.y, Is.InRange(0.05f, 0.95f), $"{hero.Id} y at {aspect}");
                }
            }
        }
    }
}
