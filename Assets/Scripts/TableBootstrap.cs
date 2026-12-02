using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jam
{
    public sealed class Table
    {
        public Transform Root;
        public Camera Camera;
        public LevelView Level;
        public Match Match;
        public Dictionary<Unit, GameObject> Figures = new();
        public TableInput Input;
        public Hud Hud;
        public D20View Dice;
    }

    // Builds the game from code into the empty Table scene: the level diorama from its map, the void round it, the party
    // and the Master's creatures, the camera on the party. (The tavern, Tavern.cs, is the intro, built at the jam.)
    public static class TableBootstrap
    {
        public const string SceneName = "Table";
        public const int HeroHp = 6, EnemyHp = 4;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnLoad()
        {
            if (SceneManager.GetActiveScene().name == SceneName) Build(LoadLevel("level1"));
        }

        public static LevelMap LoadLevel(string name) => LevelMap.Parse(Resources.Load<TextAsset>("Levels/" + name).text);

        public static Table Build(LevelMap map)
        {
            var root = new GameObject("Table").transform;
            var units = new List<Unit>();
            int enemies = 0;
            foreach (var f in map.Figures)
                units.Add(f.Model != null
                    ? new Unit(f.Model.ToLowerInvariant(), Team.Heroes, new Cell(f.X, f.Y), HeroHp)
                    : new Unit("enemy" + ++enemies, Team.Master, new Cell(f.X, f.Y), EnemyHp));
            var match = new Match(map.ToGrid(), units, new Dice(System.Environment.TickCount));

            var level = new GameObject("Level").AddComponent<LevelView>();
            level.transform.SetParent(root, false);
            var heroes = units.Where(u => u.Team == Team.Heroes).Select(u => u.Cell).ToList();
            level.Build(map, LevelView.Reveal(map, heroes));
            VoidStage.Build(root, level);

            var table = new Table { Root = root, Level = level, Match = match };
            foreach (var u in units)
            {
                var fig = map.Figures.First(f => f.X == u.Cell.X && f.Y == u.Cell.Y);
                var go = level.PlaceFigure(fig.Model, u.Cell, fig.Key);
                if (go != null) go.GetComponent<Figurine>().Unit = u;
                table.Figures[u] = go;
            }

            var camGo = new GameObject("Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(root, false);
            var cam = camGo.AddComponent<Camera>();
            VoidStage.Camera(cam);
            var rig = camGo.AddComponent<TableCamera>();
            rig.Board = PartyBounds(table);
            rig.Snap();
            table.Camera = cam;
            table.Hud = Hud.Create(root);
            table.Dice = new GameObject("Dice").AddComponent<D20View>();
            table.Dice.transform.SetParent(root, false);
            table.Input = root.gameObject.AddComponent<TableInput>();
            table.Input.Table = table;
            table.Hud.Fill(match, table.Input);
            return table;
        }

        // What the camera keeps in frame: the party's cells with three cells round them.
        public static Bounds PartyBounds(Table table)
        {
            var b = new Bounds();
            bool first = true;
            foreach (var u in table.Match.Units.Where(u => u.Team == Team.Heroes && u.Alive))
            {
                var p = table.Level.ToWorld(u.Cell);
                if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
            }
            b.Expand(new Vector3(6f, 0f, 6f));
            b.size = new Vector3(b.size.x, 0f, b.size.z);
            return b;
        }
    }
}
