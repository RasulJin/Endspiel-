using System.Collections;
using System.Linq;
using Jam.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Jam.PlayTests
{
    public class TavernPlayTests
    {
        Table table;

        [TearDown]
        public void TearDown()
        {
            if (table != null) Object.Destroy(table.Root.gameObject);
        }

        [UnityTest]
        public IEnumerator Build_HasCameraLightAndVolume()
        {
            table = TableBootstrap.Build(TableBootstrap.NewRoom1());
            yield return null;
            Assert.NotNull(table.Camera);
            var candles = table.Root.GetComponentsInChildren<Flicker>();
            Assert.AreEqual(1, candles.Length);
            Assert.AreNotEqual(LightShadows.None, candles[0].GetComponent<Light>().shadows);
            Assert.IsTrue(table.Root.GetComponentsInChildren<Volume>().Any(v => v.isGlobal));
        }

        [UnityTest]
        public IEnumerator Camera_FitsWholeGrid_AtCommonAspects()
        {
            table = TableBootstrap.Build(TableBootstrap.NewRoom1());
            yield return null;
            var grid = table.Match.Grid;
            var corners = new[] { new Cell(0, 0), new Cell(grid.Width - 1, 0), new Cell(0, grid.Height - 1), new Cell(grid.Width - 1, grid.Height - 1) };
            foreach (var aspect in new[] { 16f / 9f, 16f / 10f, 4f / 3f })
            {
                table.Camera.aspect = aspect;
                table.Camera.GetComponent<TableCamera>().Snap();
                foreach (var c in corners)
                foreach (var dx in new[] { -0.5f, 0.5f })
                foreach (var dz in new[] { -0.5f, 0.5f })
                {
                    var p = table.Camera.WorldToViewportPoint(table.Board.ToWorld(c) + new Vector3(dx, 0f, dz));
                    Assert.That(p.x, Is.InRange(0.02f, 0.98f), $"aspect {aspect} cell {c} x");
                    Assert.That(p.y, Is.InRange(0.02f, 0.98f), $"aspect {aspect} cell {c} y");
                }
            }
        }
    }
}
