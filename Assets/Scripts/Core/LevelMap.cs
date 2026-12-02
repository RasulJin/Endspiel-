using System;
using System.Collections.Generic;

namespace Jam.Core
{
    public sealed class LevelFigure
    {
        public readonly string Model;   // null: an enemy
        public readonly int X, Y;
        public readonly bool Key;
        public LevelFigure(string model, int x, int y, bool key) { Model = model; X = x; Y = y; Key = key; }
    }

    // A level as written in Assets/Resources/Levels/*.txt: a [map] of cells (top row = far side), a [height] map of floor
    // levels 0-9, and [figures] lines "Model x y key|-" ("enemy" = a Master's creature). Shared with the Unity preview and
    // Tools/Blender/level.py. Here y = 0 is the player's (bottom) row.
    public sealed class LevelMap
    {
        public int Width { get; }
        public int Height { get; }
        public IReadOnlyList<LevelFigure> Figures { get; }
        readonly string[] map, heights;   // stored top row first, as in the file

        LevelMap(string[] map, string[] heights, List<LevelFigure> figures)
        {
            this.map = map; this.heights = heights; Figures = figures;
            Height = map.Length;
            Width = map.Length == 0 ? 0 : map[0].Length;
        }

        public static LevelMap Parse(string text)
        {
            var map = new List<string>(); var heights = new List<string>(); var figs = new List<LevelFigure>();
            string section = null;
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                if (raw.StartsWith("#")) continue;
                if (raw.StartsWith("[")) { section = raw.Trim(); continue; }
                if (section == "[map]") map.Add(raw);
                else if (section == "[height]") heights.Add(raw);
                else if (section == "[figures]" && raw.Trim().Length > 0)
                {
                    var p = raw.Trim().Split(' ');
                    figs.Add(new LevelFigure(p[0] == "enemy" ? null : p[0], int.Parse(p[1]), int.Parse(p[2]), p.Length > 3 && p[3] == "key"));
                }
            }
            while (map.Count > 0 && map[map.Count - 1].Trim().Length == 0) map.RemoveAt(map.Count - 1);
            int w = 0;
            foreach (var r in map) w = Math.Max(w, r.Length);
            while (heights.Count < map.Count) heights.Add("");
            for (int i = 0; i < map.Count; i++) { map[i] = map[i].PadRight(w); heights[i] = heights[i].PadRight(w); }
            return new LevelMap(map.ToArray(), heights.GetRange(0, map.Count).ToArray(), figs);
        }

        public char At(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? ' ' : map[Height - 1 - y][x];

        public int Level(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return 0;
            char c = heights[Height - 1 - y][x];
            return c >= '0' && c <= '9' ? c - '0' : 0;
        }

        public static bool Walkable(char c) => ".,^v><xngE".IndexOf(c) >= 0;
        public static bool IsStair(char c) => "^v><".IndexOf(c) >= 0;

        public Grid ToGrid()
        {
            var g = new Grid(Width, Height);
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var c = new Cell(x, y);
                g.SetLevel(c, Level(x, y));
                if (!Walkable(At(x, y))) g.Block(c);
                if (IsStair(At(x, y))) g.SetStair(c);
            }
            return g;
        }
    }
}
