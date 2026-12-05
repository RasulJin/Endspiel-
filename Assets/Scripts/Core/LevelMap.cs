using System;
using System.Collections.Generic;
using System.Globalization;

namespace Jam.Core
{
    public sealed class LevelFigure
    {
        public readonly string Model;   // null: an enemy
        public readonly int X, Y;
        public readonly bool Key;
        public LevelFigure(string model, int x, int y, bool key) { Model = model; X = x; Y = y; Key = key; }
    }

    // A model of a battle hall's [props] line: where it stands in map cells (fractions allowed), its turn, height over the
    // floor there and size.
    public sealed class LevelProp
    {
        public readonly string Model;
        public readonly float X, Y, Yaw, Up, Scale;
        public LevelProp(string model, float x, float y, float yaw, float up, float scale) { Model = model; X = x; Y = y; Yaw = yaw; Up = up; Scale = scale; }
    }

    // A level as written in Assets/Resources/Levels/*.txt: a [map] of cells (top row = far side), a [height] map of floor
    // levels 0-9, and [figures] lines "Model x y key|-" ("enemy" = a Master's creature). Shared with the Unity preview and
    // Tools/Blender/level.py. Here y = 0 is the player's (bottom) row.
    // A fighting location adds [start] "x y width" (the squad's two rows), [foes] lines "Kind x y", [doors] lines "x y" (the left one of each gate's
    // two cells, left to right), [theme] lines "key value", and [props] lines "Model x y [yaw [up [scale]]]" ("~" before the
    // name: also mirrored about the board's middle).
    public sealed class LevelMap
    {
        public int Width { get; }
        public int Height { get; }
        public IReadOnlyList<LevelFigure> Figures { get; }
        public bool IsHall { get; private set; }        // a fighting location: every floor cell of it is the field
        public int StartX { get; private set; }
        public int StartY { get; private set; }
        public int StartWidth { get; private set; }
        public IReadOnlyList<(Kind kind, Cell cell)> Foes { get; private set; } = new (Kind, Cell)[0];
        public IReadOnlyList<Cell> Doors { get; private set; } = new Cell[0];
        public IReadOnlyList<LevelProp> Props { get; private set; } = new LevelProp[0];
        public IReadOnlyDictionary<string, string> Theme { get; private set; } = new Dictionary<string, string>();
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
            var doors = new List<Cell>(); var props = new List<LevelProp>(); var theme = new Dictionary<string, string>();
            var mirrored = new List<LevelProp>();
            int[] start = null;
            var foes = new List<(Kind, Cell)>();
            string section = null;
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                if (raw.StartsWith("#") && section != "[map]" && section != "[height]") continue;   // a comment; map rows are taken whole
                if (raw.StartsWith("[")) { section = raw.Trim(); continue; }
                if (section == "[map]") map.Add(raw);
                else if (section == "[height]") heights.Add(raw);
                else if (section == "[figures]" && raw.Trim().Length > 0)
                {
                    var p = raw.Trim().Split(' ');
                    figs.Add(new LevelFigure(p[0] == "enemy" ? null : p[0], int.Parse(p[1]), int.Parse(p[2]), p.Length > 3 && p[3] == "key"));
                }
                else if (raw.Trim().Length == 0) continue;
                else if (section == "[start]") start = Array.ConvertAll(Words(raw), int.Parse);
                else if (section == "[foes]")
                {
                    var p = Words(raw);
                    foes.Add(((Kind)Enum.Parse(typeof(Kind), p[0]), new Cell(int.Parse(p[1]), int.Parse(p[2]))));
                }
                else if (section == "[doors]")
                {
                    var p = Words(raw);
                    doors.Add(new Cell(int.Parse(p[0]), int.Parse(p[1])));
                }
                else if (section == "[theme]")
                {
                    var p = Words(raw);
                    if (p.Length > 1) theme[p[0]] = p[1];
                }
                else if (section == "[props]")
                {
                    var p = Words(raw);
                    float F(int i, float d) => p.Length > i ? float.Parse(p[i], CultureInfo.InvariantCulture) : d;
                    bool mirror = p[0].StartsWith("~");
                    var prop = new LevelProp(mirror ? p[0].Substring(1) : p[0], F(1, 0f), F(2, 0f), F(3, 0f), F(4, 0f), F(5, 1f));
                    props.Add(prop);
                    if (mirror) mirrored.Add(prop);
                }
            }
            while (map.Count > 0 && map[map.Count - 1].Trim().Length == 0) map.RemoveAt(map.Count - 1);
            int w = 0;
            foreach (var r in map) w = Math.Max(w, r.Length);
            while (heights.Count < map.Count) heights.Add("");
            for (int i = 0; i < map.Count; i++) { map[i] = map[i].PadRight(w); heights[i] = heights[i].PadRight(w); }
            foreach (var p in mirrored)
                props.Add(new LevelProp(p.Model, w - 1 - p.X, p.Y, -p.Yaw, p.Up, p.Scale));
            return new LevelMap(map.ToArray(), heights.GetRange(0, map.Count).ToArray(), figs)
            {
                IsHall = start != null, StartX = start?[0] ?? 0, StartY = start?[1] ?? 0, StartWidth = start?[2] ?? 0, Foes = foes, Doors = doors, Props = props, Theme = theme
            };
        }

        static string[] Words(string line) => line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        public char At(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? ' ' : map[Height - 1 - y][x];

        public int Level(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return 0;
            char c = heights[Height - 1 - y][x];
            return c >= '0' && c <= '9' ? c - '0' : 0;
        }

        public static bool Walkable(char c) => ".,^v><xngEr".IndexOf(c) >= 0;
        public static bool IsStair(char c) => "^v><".IndexOf(c) >= 0;

        public Grid ToGrid()
        {
            var g = new Grid(Width, Height);
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var c = new Cell(x, y);
                g.SetLevel(c, Level(x, y));
                if (At(x, y) is ' ' or '~') g.Hole(c);   // the void below, a pool: shots fly over
                else if (!Walkable(At(x, y))) g.Block(c);
                if (IsStair(At(x, y))) g.SetStair(c);
            }
            return g;
        }
    }
}
