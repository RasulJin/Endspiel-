using System.Collections;
using System.Linq;
using Jam.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jam.PlayTests
{
    public class RoundPlayTests
    {
        Table table;

        [SetUp]
        public void SetUp() => table = TableBootstrap.Build(TableBootstrap.LoadLevel("level1"));

        [TearDown]
        public void TearDown() => Object.Destroy(table.Root.gameObject);

        IEnumerator Idle(float timeout = 15f)
        {
            yield return null;
            float t = 0f;
            while (table.Input.Busy && t < timeout) { t += Time.deltaTime; yield return null; }
            Assert.IsFalse(table.Input.Busy, "still busy");
        }

        [UnityTest]
        public IEnumerator FullRound_EndTurn_MasterActs_ControlReturns()
        {
            var warrior = table.Match.Units.First(u => u.Id == "warrior");
            table.Input.ClickCell(warrior.Cell);
            table.Input.ClickCell(new Cell(3, 4));
            yield return Idle();
            table.Input.ClickEndTurn();
            Assert.IsTrue(table.Input.Animating);
            StringAssert.Contains("Мастер", table.Hud.Message);
            yield return Idle();
            Assert.AreEqual(Phase.Player, table.Match.Phase);
            Assert.IsTrue(table.Match.Units.Where(u => u.Team == Team.Heroes).All(u => u.ActionsLeft == Unit.Actions));
            StringAssert.DoesNotContain("Мастер", table.Hud.Message);
        }

        [UnityTest]
        public IEnumerator Attack_ShowsDie_WithMatchResult()
        {
            var warrior = table.Match.Units.First(u => u.Id == "warrior");
            var enemy = table.Match.Units.First(u => u.Team == Team.Master && u.Cell.Equals(new Cell(14, 6)));
            warrior.Cell = new Cell(13, 6);
            Roll rolled = default;
            table.Match.Attacked += (target, roll) => rolled = roll;
            table.Input.ClickCell(warrior.Cell);
            table.Input.ClickCell(enemy.Cell);
            yield return Idle();
            Assert.AreNotEqual(0, rolled.Natural);
            Assert.AreEqual(rolled.Natural, table.Dice.LastShown);
        }

        [UnityTest]
        public IEnumerator AllHeroesDead_ShowsGameOver()
        {
            foreach (var u in table.Match.Units.Where(u => u.Team == Team.Heroes)) u.Hp = 0;
            table.Input.ClickEndTurn();
            yield return Idle();
            Assert.AreEqual(Phase.Over, table.Match.Phase);
            StringAssert.Contains("Отряд пал", table.Hud.Message);
        }
    }
}
