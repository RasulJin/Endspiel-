using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jam.Core;
using NUnit.Framework;
using UnityEngine;

namespace Jam.Tests
{
    // The fighting locations' maps (hall1..hall4, made by Tools/halls.py) and the level built from them.
    public class HallTests
    {
        static readonly string[] Halls = { "hall1", "hall2", "hall3", "hall4" };
        GameObject root;

        static LevelMap Load(string hall) => LevelMap.Parse(File.ReadAllText("Assets/Resources/Levels/" + hall + ".txt"));
        static IEnumerable<Cell> Field(LevelMap m)
        {
            for (int y = 0; y < m.Height; y++) for (int x = 0; x < m.Width; x++) if (LevelMap.Walkable(m.At(x, y))) yield return new Cell(x, y);
        }

        LevelView Build(LevelMap map)
        {
            root = new GameObject("Hall");
            var level = new GameObject("Level").AddComponent<LevelView>();
            level.transform.SetParent(root.transform, false);
            level.Build(map, new HashSet<Cell>());
            VoidStage.Build(root.transform, level);
            return level;
        }

        [TearDown]
        public void TearDown() { if (root != null) Object.DestroyImmediate(root); }

        [Test]
        public void Field_IsMuchBiggerThanABoard_AndNotASquare([ValueSource(nameof(Halls))] string hall)
        {
            var m = Load(hall);
            Assert.IsTrue(m.IsHall);
            int n = Field(m).Count();
            Assert.Greater(n, 150);
            Assert.Less(n, 0.8f * m.Width * m.Height, "rooms and passages, not one big rectangle");
        }

        [Test]
        public void EveryCell_CanBeReached([ValueSource(nameof(Halls))] string hall)
        {
            var m = Load(hall);
            var g = m.ToGrid();
            var from = new Cell(m.StartX, m.StartY);
            Assert.IsFalse(g.IsBlocked(from));
            var reach = new HashSet<Cell>(g.Reach(from, 999, _ => false)) { from };
            foreach (var c in Field(m)) Assert.IsTrue(reach.Contains(c), c.ToString());
        }

        [Test]
        public void Squad_Enemies_Lamps_AndDoors_AreInPlace([ValueSource(nameof(Halls))] string hall)
        {
            var m = Load(hall);
            var p = HallPlan.From(m);
            for (int x = 0; x < 8; x++) for (int y = 0; y < 2; y++) Assert.IsTrue(LevelMap.Walkable(m.At(m.StartX + x, m.StartY + y)), $"start {x},{y}");
            foreach (var (kind, c) in p.Foes) Assert.IsTrue(LevelMap.Walkable(m.At(c.X, c.Y)), $"{kind} {c}");
            Assert.GreaterOrEqual(p.Lamps.Count, 4);
            Assert.AreEqual(3, m.Doors.Count);
            foreach (var d in m.Doors) Assert.IsTrue(m.At(d.X, d.Y) == 'G' && m.At(d.X + 1, d.Y) == 'G');
        }

        [Test]
        public void Braziers_LeaveLightAndShadow([ValueSource(nameof(Halls))] string hall)
        {
            var m = Load(hall);
            var b = new Battle(m.ToGrid(), 1, null, null, null, HallPlan.From(m));
            b.PlaceLamps();
            int lit = Field(m).Count(b.IsWhite), all = Field(m).Count();
            Assert.Greater(lit, all * 0.3f);
            Assert.Less(lit, all);
        }

        [Test]
        public void BuiltFloor_StandsAtItsHeight_AndIsClickable([ValueSource(nameof(Halls))] string hall)
        {
            var map = Load(hall);
            var level = Build(map);
            foreach (var c in Field(map))
            {
                Assert.IsTrue(level.Floors.TryGetValue(c, out var floor) && floor != null, $"no floor at {c}");
                var at = level.BoardToWorld(c);
                Assert.AreEqual(LevelView.TileH + LevelView.Step * (map.Level(c.X, c.Y) + (LevelMap.IsStair(map.At(c.X, c.Y)) ? 0.5f : 0f)), at.y, 0.001f, c.ToString());
                Assert.IsTrue(level.TryBoardCell(new Ray(at + Vector3.up * 6f, Vector3.down), out var below), c.ToString());
                Assert.AreEqual(c, below);
            }
            Assert.IsFalse(level.TryBoardCell(new Ray(new Vector3(60f, 5f, 0f), Vector3.down), out _));
            Assert.Less(root.GetComponentsInChildren<Renderer>().Length, 1900);
            Assert.LessOrEqual(root.GetComponentsInChildren<Light>().Count(l => l.shadows != LightShadows.None), 3);
        }

        [Test]
        public void Doors_HavePoints_AndOpen([ValueSource(nameof(Halls))] string hall)
        {
            var level = Build(Load(hall));
            Assert.AreEqual(3, level.DoorPoints.Count);
            Light[] Lit() => root.GetComponentsInChildren<Light>().Where(l => l.name == "GateLight" && l.enabled).ToArray();
            Assert.AreEqual(0, Lit().Length);
            level.OpenDoor(1);
            Assert.AreEqual(1, Lit().Length);
        }

        [Test]
        public void Emerge_GoesDark_AndComesBack([ValueSource(nameof(Halls))] string hall)
        {
            var level = Build(Load(hall));
            var before = level.Fires.Select(f => f.intensity).ToArray();
            level.Emerge(0f);
            Assert.IsTrue(level.Fires.All(f => f.intensity == 0f));
            level.Emerge(1f);
            CollectionAssert.AreEqual(before, level.Fires.Select(f => f.intensity).ToArray());
        }

        [Test]
        public void Vane_StandsOnAWall_NotWhereFiguresWalk([Values(1, 2, 3, 4)] int hall)
        {
            var map = LevelMap.Parse(System.IO.File.ReadAllText("Assets/Resources/Levels/hall" + hall + ".txt"));
            var p = System.Array.ConvertAll(map.Theme["vane"].Split(','), int.Parse);
            Assert.IsFalse(LevelMap.Walkable(map.At(p[0], p[1])));
        }
    }
}
