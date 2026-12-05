using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jam
{
    public enum Glow { Hint, Move, Poor, Zone, Attack, Ability, Danger, Check, Selected, Enemy, Dead }

    // Coloured areas just over the field's floor: where you can go, whom you can hit, where the enemy will strike. An area is
    // one shape with one outline round all of it.
    public class BoardOverlay : MonoBehaviour
    {
        LevelView level;
        readonly Dictionary<Glow, (Material fill, Material line)> mats = new();
        readonly Dictionary<string, List<GameObject>> layers = new();
        readonly Dictionary<string, List<Cell>> shown = new();
        static readonly (int dx, int dy)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        public static BoardOverlay Create(LevelView level)
        {
            var o = new GameObject("Overlay").AddComponent<BoardOverlay>();
            o.transform.SetParent(level.transform, false);
            o.level = level;
            void Add(Glow g, string hex, float fill, float line)
            {
                var c = Palette.Hex(hex);
                var f = fill > 0f ? new Material(Shader.Find("Sprites/Default")) { color = new Color(c.r, c.g, c.b, fill), renderQueue = 3000 } : null;
                Material l = null;
                if (line > 0f)
                {
                    l = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                    l.SetColor("_BaseColor", c * line);
                }
                o.mats[g] = (f, l);
            }
            Add(Glow.Hint, "#CFE8D6", 0.10f, 0.7f);
            Add(Glow.Move, "#3FD07A", 0.34f, 1.7f);
            Add(Glow.Poor, "#8A8490", 0.28f, 0.6f);
            Add(Glow.Zone, "#FF6A4A", 0f, 0.75f);
            Add(Glow.Attack, "#FF4A2C", 0.55f, 2.4f);
            Add(Glow.Ability, "#2FA8FF", 0.42f, 2f);
            Add(Glow.Danger, "#E0302A", 0.42f, 0f);
            Add(Glow.Check, "#FF2020", 0.5f, 3f);
            Add(Glow.Selected, "#FFD040", 0.30f, 2.2f);
            Add(Glow.Enemy, "#FF9A3C", 0.26f, 1.6f);
            Add(Glow.Dead, "#B46BFF", 0.12f, 1.8f);   // where the dead rise: the Queen's circle, the crypt's graves
            return o;
        }

        public IReadOnlyList<Cell> Cells(string layer) => shown.TryGetValue(layer, out var l) ? l : new List<Cell>();

        public void Clear(string layer)
        {
            if (layers.TryGetValue(layer, out var old)) foreach (var go in old) { Destroy(go.GetComponent<MeshFilter>().sharedMesh); Destroy(go); }
            layers[layer] = new List<GameObject>();
            shown[layer] = new List<Cell>();
        }

        public void Set(string layer, IEnumerable<Cell> cells, Glow glow)
        {
            Clear(layer);
            var set = new HashSet<Cell>(cells);
            shown[layer] = set.ToList();
            if (set.Count == 0) return;
            float lift = 0.03f + 0.008f * (int)glow, thick = 0.05f, inset = glow == Glow.Zone ? 0.40f : 0.455f;
            var (fill, line) = mats[glow];
            if (fill != null) Add(layer, fill, set.Select(c => Quad(level.BoardToWorld(c) + Vector3.up * lift, 0.47f, 0.47f)));
            if (line == null) return;
            var strips = new List<Vector3[]>();
            foreach (var c in set)
            {
                var at = level.BoardToWorld(c) + Vector3.up * (lift + 0.004f);
                bool Joined(int x, int y) => set.Contains(c.Plus(x, y)) && Mathf.Abs(level.BoardToWorld(c.Plus(x, y)).y - level.BoardToWorld(c).y) < 0.05f;
                foreach (var (dx, dy) in Sides)
                {
                    if (Joined(dx, dy)) continue;
                    int ax = dy != 0 ? 1 : 0, ay = dx != 0 ? 1 : 0;
                    // each end turns the corner, or runs on to meet the next cell's line
                    float End(int s) => !Joined(s * ax, s * ay) ? inset : Joined(s * ax + dx, s * ay + dy) ? 1f - inset : 0.5f;
                    float plus = End(1), minus = End(-1);
                    var mid = at + new Vector3(dx * inset + ax * (plus - minus) / 2f, 0f, dy * inset + ay * (plus - minus) / 2f);
                    float half = (plus + minus) / 2f + thick / 2f;
                    strips.Add(Quad(mid, ax == 1 ? half : thick / 2f, ax == 1 ? thick / 2f : half));
                }
            }
            Add(layer, line, strips);
        }

        static Vector3[] Quad(Vector3 at, float hx, float hz) => new[]
        { at + new Vector3(-hx, 0f, -hz), at + new Vector3(-hx, 0f, hz), at + new Vector3(hx, 0f, hz), at + new Vector3(hx, 0f, -hz) };

        void Add(string layer, Material mat, IEnumerable<Vector3[]> quads)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            var white = new List<Color>();
            foreach (var q in quads)
            {
                int i = v.Count;
                foreach (var p in q) { v.Add(transform.InverseTransformPoint(p)); white.Add(Color.white); }
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            if (v.Count == 0) return;
            var m = new Mesh { vertices = v.ToArray(), triangles = t.ToArray(), colors = white.ToArray() };
            m.RecalculateNormals();
            m.RecalculateBounds();
            var go = new GameObject(layer, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = m;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            layers[layer].Add(go);
        }

        // Thin red lines from each enemy to what it will strike.
        readonly List<GameObject> lines = new();
        public void Lines(IEnumerable<(Vector3 from, Vector3 to, Color colour)> list)
        {
            foreach (var l in lines) Destroy(l);
            lines.Clear();
            foreach (var (from, to, colour) in list)
            {
                var r = new GameObject("Line").AddComponent<LineRenderer>();
                r.transform.SetParent(transform, false);
                r.sharedMaterial = mats[Glow.Attack].fill;
                r.positionCount = 12;
                for (int i = 0; i < 12; i++)
                {
                    float k = i / 11f;
                    r.SetPosition(i, Vector3.Lerp(from, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.5f);
                }
                r.startWidth = 0.05f;
                r.endWidth = 0.16f;
                r.startColor = r.endColor = colour;
                r.shadowCastingMode = ShadowCastingMode.Off;
                lines.Add(r.gameObject);
            }
        }
    }
}
