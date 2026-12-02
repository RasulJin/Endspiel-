using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jam.PlayTests
{
    // What the first frames of the running game showed to be wrong.
    public class LookPlayTests
    {
        Table table;

        [SetUp]
        public void SetUp() => table = TableBootstrap.Build(TableBootstrap.LoadLevel("level1"));

        [TearDown]
        public void TearDown() => Object.Destroy(table.Root.gameObject);

        [UnityTest]
        public IEnumerator MoveOutline_IsClosed()
        {
            table.Input.ClickCell(table.Match.Units.First(u => u.Id == "warrior").Cell);
            yield return null;
            var ends = new List<Vector3>();
            foreach (var t in table.Root.GetComponentsInChildren<Transform>().Where(t => t.name == "Edge"))
            {
                var s = t.localScale;
                var half = s.x > s.z ? new Vector3(s.x / 2f, 0f, 0f) : new Vector3(0f, 0f, s.z / 2f);
                ends.Add(t.position + half);
                ends.Add(t.position - half);
            }
            Assert.Greater(ends.Count, 8);
            int loose = 0;
            for (int i = 0; i < ends.Count; i++)
                if (!ends.Where((e, j) => j / 2 != i / 2).Any(e => Vector2.Distance(new Vector2(e.x, e.z), new Vector2(ends[i].x, ends[i].z)) < 0.08f)) loose++;
            Assert.AreEqual(0, loose, $"{loose} of {ends.Count} strip ends meet nothing");
        }

        [UnityTest]
        public IEnumerator RevealedFloor_IsSeenFromTheCamera()
        {
            yield return null;
            var rig = table.Camera.GetComponent<TableCamera>();
            var hidden = new List<Cell>();
            int n = 0;
            foreach (var c in table.Level.Revealed.Where(c => LevelMap.Walkable(table.Level.Map.At(c.X, c.Y))))
            {
                n++;
                var p = table.Level.ToWorld(c);
                rig.Board = new Bounds(p, new Vector3(8f, 0f, 8f));
                rig.Snap();
                var from = table.Camera.transform.position;
                if (!table.Level.TryCell(new Ray(from, (p - from).normalized), out var got) || !got.Equals(c)) hidden.Add(c);
            }
            Assert.LessOrEqual(hidden.Count, n / 20, $"{hidden.Count} of {n} hidden: {string.Join(" ", hidden)}");
        }

        [UnityTest]
        public IEnumerator HeroCards_ShowActionsLeft()
        {
            yield return null;
            var warrior = table.Match.Units.First(u => u.Id == "warrior");
            Assert.AreEqual(3, table.Hud.CardCount);
            Assert.AreEqual(2, table.Hud.PipsLit(warrior));
            table.Input.ClickCell(warrior.Cell);
            table.Input.ClickCell(new Cell(3, 4));
            yield return null;
            Assert.AreEqual(1, table.Hud.PipsLit(warrior));
        }
    }
}
