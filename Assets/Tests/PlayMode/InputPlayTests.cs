using System.Collections;
using System.Linq;
using Jam.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jam.PlayTests
{
    // Level 1: the warrior starts on (3,3) in the start room; (3,4) is open floor, (2,3) a brazier, (0,3) a wall,
    // the thief stands on (2,2), the enemies are far off in the hall.
    public class InputPlayTests
    {
        Table table;
        Unit warrior;

        [SetUp]
        public void SetUp()
        {
            table = TableBootstrap.Build(TableBootstrap.LoadLevel("level1"));
            warrior = table.Match.Units.First(u => u.Id == "warrior");
        }

        [TearDown]
        public void TearDown() => Object.Destroy(table.Root.gameObject);

        IEnumerator Settle()
        {
            yield return null;
            while (table.Figures.Values.Any(f => f != null && f.GetComponent<Figurine>().Busy)) yield return null;
        }

        [UnityTest]
        public IEnumerator ClickHero_HighlightsReach()
        {
            table.Input.ClickCell(warrior.Cell);
            yield return null;
            Assert.AreSame(warrior, table.Input.Selected);
            Assert.Greater(table.Level.HighlightCount, 0);
            Assert.AreEqual(table.Match.MoveOptions(warrior).Count, table.Level.HighlightCount);
        }

        [UnityTest]
        public IEnumerator ClickReachableCell_MovesFigurine_SpendsAction()
        {
            table.Input.ClickCell(warrior.Cell);
            table.Input.ClickCell(new Cell(3, 4));
            yield return Settle();
            Assert.AreEqual(new Cell(3, 4), warrior.Cell);
            Assert.AreEqual(1, warrior.ActionsLeft);
            var at = table.Figures[warrior].transform.position;
            var want = table.Level.ToWorld(new Cell(3, 4));
            Assert.Less(Vector3.Distance(at, want), 0.01f);
        }

        [UnityTest]
        public IEnumerator ClickBlockedOrFar_NothingHappens()
        {
            table.Input.ClickCell(warrior.Cell);
            table.Input.ClickCell(new Cell(2, 3));    // brazier
            table.Input.ClickCell(new Cell(0, 3));    // wall
            table.Input.ClickCell(new Cell(17, 4));   // an enemy, far away
            yield return Settle();
            Assert.AreEqual(new Cell(3, 3), warrior.Cell);
            Assert.AreEqual(2, warrior.ActionsLeft);
            Assert.IsTrue(table.Match.Units.Where(u => u.Team == Team.Master).All(u => u.Hp == TableBootstrap.EnemyHp));
        }

        [UnityTest]
        public IEnumerator ClicksDuringHop_Ignored()
        {
            table.Input.ClickCell(warrior.Cell);
            table.Input.ClickCell(new Cell(3, 4));
            table.Input.ClickCell(new Cell(3, 5));
            yield return Settle();
            Assert.AreEqual(new Cell(3, 4), warrior.Cell);
            Assert.AreEqual(1, warrior.ActionsLeft);
        }

        [UnityTest]
        public IEnumerator HeroWithNoActions_SelectableButCannotMove()
        {
            warrior.ActionsLeft = 0;
            table.Input.ClickCell(warrior.Cell);
            table.Input.ClickCell(new Cell(3, 4));
            yield return Settle();
            Assert.AreSame(warrior, table.Input.Selected);
            Assert.AreEqual(0, table.Level.HighlightCount);
            Assert.AreEqual(new Cell(3, 3), warrior.Cell);
        }

        [UnityTest]
        public IEnumerator CameraFollowsTheParty()
        {
            // where the camera looks (its centre ray on the floor) moves north with the party; its distance may grow
            float Focus()
            {
                var ray = table.Camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float d);
                return ray.GetPoint(d).z;
            }
            float before = Focus();
            table.Input.ClickCell(warrior.Cell);
            table.Input.ClickCell(new Cell(3, 6));
            yield return Settle();
            yield return null;
            Assert.Greater(Focus(), before + 0.3f);
        }
    }
}
