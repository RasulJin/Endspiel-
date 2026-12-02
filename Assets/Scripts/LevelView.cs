using System.Collections.Generic;
using Jam.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Jam
{
    // Builds a level diorama from its LevelMap with the Blender kit (ArtLibrary), by the same rules as
    // Tools/Blender/level.py: walls are solid rock as tall as the highest floor beside them needs, faced in masonry toward
    // the floor and the void, battlemented along open edges; about 15 % of walls caved in, 15 % broken down to half height,
    // 15 % with knocked-out blocks (same hash as level.py); doors in stone frames with a lintel; floors raised on brick
    // plinths 0.96 m per level; props, braziers and wall torches with fire. Cells not yet revealed are dark rock to wall
    // height (the fog of war); walls on the camera's near side are cut down so the floor shows.
    public class LevelView : MonoBehaviour
    {
        public const float Step = 0.96f, WallH = 3.2f, NearWallH = 0.7f, TileH = 0.12f, FigureScale = 1.3f;
        static readonly (int dx, int dy, float yaw)[] Sides = { (0, -1, 0f), (0, 1, 180f), (1, 0, -90f), (-1, 0, 90f) };

        public LevelMap Map { get; private set; }
        public HashSet<Cell> Revealed { get; private set; }
        public Dictionary<Cell, GameObject> Floors { get; } = new();
        public Bounds Bounds => new(transform.position + Vector3.up * Step, new Vector3(Map.Width, 2f * Step, Map.Height));

        ArtLibrary art;
        System.Random rng;
        Material fogMat, beamMat;

        // The party sees every floor cell it can walk to without opening a door (a ledge is seen over).
        public static HashSet<Cell> Reveal(LevelMap map, IEnumerable<Cell> from)
        {
            var seen = new HashSet<Cell>();
            var queue = new Queue<Cell>();
            foreach (var c in from) if (seen.Add(c)) queue.Enqueue(c);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var (dx, dy, _) in Sides)
                {
                    var n = new Cell(c.X + dx, c.Y + dy);
                    if (Floor(map.At(n.X, n.Y)) && seen.Add(n)) queue.Enqueue(n);
                }
            }
            return seen;
        }

        static bool IsWall(char c) => "TOdKD".IndexOf(c) >= 0;
        static bool IsDoor(char c) => "dKD".IndexOf(c) >= 0;
        static bool Floor(char c) => c != ' ' && !IsWall(c);

        public Vector3 Centre(Cell c) => transform.TransformPoint(new Vector3(c.X - (Map.Width - 1) / 2f, 0f, c.Y - (Map.Height - 1) / 2f));
        public float Top(Cell c) => TileH + Step * Map.Level(c.X, c.Y);
        public Vector3 ToWorld(Cell c) => Centre(c) + Vector3.up * Top(c);

        // The floor cell a ray from the camera lands on: tried from the highest floor level down, and only if no wall stands
        // between the camera and that point (clicking "through" a wall does nothing).
        public bool TryCell(Ray ray, out Cell cell)
        {
            cell = default;
            for (int lvl = 9; lvl >= 0; lvl--)
            {
                var plane = new Plane(Vector3.up, transform.position + Vector3.up * (TileH + Step * lvl));
                if (!plane.Raycast(ray, out float d)) continue;
                var local = transform.InverseTransformPoint(ray.GetPoint(d));
                var c = new Cell(Mathf.RoundToInt(local.x + (Map.Width - 1) / 2f), Mathf.RoundToInt(local.z + (Map.Height - 1) / 2f));
                if (!Floor(Map.At(c.X, c.Y)) || Map.Level(c.X, c.Y) != lvl) continue;
                if (Blocked(ray, d)) return false;
                cell = c;
                return true;
            }
            return false;
        }

        bool Blocked(Ray ray, float distance)
        {
            for (float t = 0.5f; t < distance - 0.1f; t += 0.1f)
            {
                var p = transform.InverseTransformPoint(ray.GetPoint(t));
                int x = Mathf.RoundToInt(p.x + (Map.Width - 1) / 2f), y = Mathf.RoundToInt(p.z + (Map.Height - 1) / 2f);
                if (p.y < WallTop(x, y) - 0.05f) return true;   // walls, rock fill and fog of war alike
            }
            return false;
        }

        float[,] wallTop;
        float WallTop(int x, int y) => x < 0 || y < 0 || x >= Map.Width || y >= Map.Height ? 0f : wallTop[x, y];

        public GameObject Put(string name, Vector3 at, float yaw = 0f)
        {
            var model = art != null ? art.Get(name) : null;
            if (model == null) { Debug.LogWarning("LevelView: missing " + name); return null; }
            var go = Instantiate(model, transform);
            go.name = name;
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f) * model.transform.rotation);
            return go;
        }

        // Stretch a placed model along the world's up axis (the FBX roots carry Blender's axis turn, so local Y isn't up).
        public static void ScaleUp(GameObject go, float k)
        {
            var up = go.transform.InverseTransformDirection(Vector3.up);
            var s = Vector3.one;
            if (Mathf.Abs(up.x) > 0.5f) s.x = k; else if (Mathf.Abs(up.y) > 0.5f) s.y = k; else s.z = k;
            go.transform.localScale = s;
        }

        public static void Tint(GameObject go, Color c)
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", c);
                r.SetPropertyBlock(block);
            }
        }

        static Material Unlit(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", c);
            return m;
        }

        void Fog(Vector3 at, float top)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Unseen";
            DestroyCollider(go);
            go.transform.SetParent(transform, false);
            go.transform.position = at + Vector3.up * (top / 2f);
            go.transform.localScale = new Vector3(1f, top, 1f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = fogMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void DestroyCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(col); else DestroyImmediate(col);
        }

        // the exit's marker: a tall shaft of cold light over the cell, seen even through the unexplored dark
        void Beam(Vector3 at)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "ExitBeam";
            DestroyCollider(go);
            go.transform.SetParent(transform, false);
            go.transform.position = at + Vector3.up * 7f;
            go.transform.localScale = new Vector3(0.6f, 7f, 0.6f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = beamMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public void Fire(Vector3 at, float size)
        {
            var l = new GameObject("Fire").AddComponent<Light>();
            l.transform.SetParent(transform, false);
            l.type = LightType.Point;
            l.color = Palette.Candle;
            l.intensity = 3f;
            l.range = 6.5f;
            l.shadows = size > 0.5f ? LightShadows.Soft : LightShadows.None;   // braziers only: torches would overflow the atlas
            l.transform.position = at;
            var flame = new GameObject("Flame", typeof(MeshFilter), typeof(MeshRenderer));
            flame.transform.SetParent(transform, false);
            flame.transform.position = at + Vector3.up * 0.05f;
            flame.transform.localScale = new Vector3(size, size * 1.3f, 1f);
            flame.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var r = flame.GetComponent<MeshRenderer>();
            r.sharedMaterial = Tavern.Flame();
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public void Build(LevelMap map, HashSet<Cell> revealed)
        {
            Map = map; Revealed = revealed;
            art = ArtLibrary.Load();
            rng = new System.Random(7);
            fogMat = Unlit(Palette.Hex("#0D0A12"));
            beamMat = Unlit(Palette.Hex("#5FE0D0") * 2.5f);
            int w = map.Width, h = map.Height;
            char Raw(int x, int y) => map.At(x, y);
            // inside the map's rectangle every gap is rock: the level is one block of stone
            char At(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? ' ' : Raw(x, y) == ' ' ? 'T' : Raw(x, y);
            float TopXY(int x, int y) => TileH + Step * map.Level(x, y);
            bool Seen(int x, int y) => revealed.Contains(new Cell(x, y));
            bool NextToSeen(int x, int y) => Seen(x + 1, y) || Seen(x - 1, y) || Seen(x, y + 1) || Seen(x, y - 1);
            float HighestBeside(int x, int y)
            {
                float t = TileH;
                foreach (var (dx, dy, _) in Sides)
                    if (Floor(At(x + dx, y + dy))) t = Mathf.Max(t, TopXY(x + dx, y + dy));
                return t;
            }

            // wall tops: real walls from the floor beside them; rock fill rises to the highest wall round it (as level.py)
            wallTop = new float[w, h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                wallTop[x, y] = Raw(x, y) == ' ' ? TileH + WallH : IsWall(At(x, y)) && !IsDoor(At(x, y)) ? HighestBeside(x, y) + WallH : 0f;
            for (int pass = 0; pass < w + h; pass++)
            {
                bool changed = false;
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    if (Raw(x, y) != ' ') continue;
                    foreach (var (dx, dy, _) in Sides)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h || wallTop[nx, ny] <= wallTop[x, y] + 1e-4f) continue;
                        wallTop[x, y] = wallTop[nx, ny];
                        changed = true;
                    }
                }
                if (!changed) break;
            }

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = At(x, y);
                if (c == ' ') continue;
                var cell = new Cell(x, y);
                var at = Centre(cell);

                if (!Floor(c) && !IsDoor(c))
                {
                    float top = wallTop[x, y];
                    bool nearSide = Floor(At(x, y + 1)) && !Floor(At(x, y - 1));   // floor only beyond it: cut down so we see in
                    if (nearSide) top = HighestBeside(x, y) + NearWallH;
                    if (!Floor(At(x, y - 1)))   // nothing of it faces the player: keep it under the line of sight to the floor beyond
                        for (int k = 1; k <= 4; k++)
                            if (Seen(x, y + k)) top = Mathf.Min(top, TopXY(x, y + k) + 0.5f + (k - 1) * 1.3f);
                    wallTop[x, y] = top;
                    bool anySeen = NextToSeen(x, y) || Seen(x + 1, y + 1) || Seen(x - 1, y + 1) || Seen(x + 1, y - 1) || Seen(x - 1, y - 1);
                    if (!anySeen && Raw(x, y) != ' ') { Fog(at, top); continue; }
                    bool byDoor = IsDoor(At(x + 1, y)) || IsDoor(At(x - 1, y)) || IsDoor(At(x, y + 1)) || IsDoor(At(x, y - 1));
                    int kind = (((x * 73856093) ^ (y * 19349663)) % 20 + 20) % 20;   // same hash and split as Tools/Blender/level.py
                    bool caved = !byDoor && (c == 'O' || kind < 3);
                    bool half = !byDoor && !caved && Raw(x, y) != ' ' && kind >= 3 && kind < 6;
                    bool broken = !caved && !half && kind >= 6 && kind < 9;
                    if (half)
                    {
                        Put("HalfWall" + (1 + (x + y) % 2), at + Vector3.up * (HighestBeside(x, y) - TileH), (x * 5 + y) % 4 * 90f);
                        wallTop[x, y] = HighestBeside(x, y) + 1.2f;
                        continue;
                    }
                    if (caved)
                    {
                        Put(rng.NextDouble() < 0.5 ? "Ruin1" : "Ruin2", at + Vector3.up * (HighestBeside(x, y) - TileH), rng.Next(4) * 90f);
                        wallTop[x, y] = HighestBeside(x, y) + 1.5f;
                        foreach (var (dx, dy, _) in Sides)
                            if (Seen(x + dx, y + dy) && At(x + dx, y + dy) == '.')
                            {
                                Put("RubblePile", ToWorld(new Cell(x + dx, y + dy)), rng.Next(4) * 90f);
                                break;
                            }
                        continue;
                    }
                    var mass = Put("MassWall", at);
                    if (mass != null) ScaleUp(mass, top / 3.24f);
                    foreach (var (dx, dy, yaw) in Sides)
                        if (!IsWall(At(x + dx, y + dy)))
                        {
                            int mk = ((x * 5 + y * 3 + dx + 2 * dy) % 5 + 5) % 5;
                            Put(broken || mk == 4 ? "MerlonsBroken" + (1 + mk % 2) : "Merlons" + (1 + mk % 3), at + Vector3.up * top, yaw);
                        }
                    foreach (var (dx, dy, yaw) in Sides)
                    {
                        if (At(x + dx, y + dy) == ' ')   // the level's outer side, toward the void: faced too
                        {
                            var outer = Put("FaceWall" + (1 + (x + y) % 2), at + new Vector3(dx * 0.5f, TileH, dy * 0.5f), yaw);
                            if (outer != null) ScaleUp(outer, (top - TileH) / 3.2f);
                            continue;
                        }
                        if (!Seen(x + dx, y + dy)) continue;
                        float floorTop = TopXY(x + dx, y + dy);
                        int pick = (x * 7 + y * 3) % 6;
                        var face = Put(nearSide ? "FaceLow" : broken ? "FaceBroken" + (1 + pick % 2) : pick == 0 ? "FaceNiche" : "FaceWall" + (1 + pick % 2),
                                       at + new Vector3(dx * 0.5f, floorTop, dy * 0.5f), yaw);
                        if (face != null && nearSide) ScaleUp(face, (top - floorTop) / 0.7f);
                        if (dy == -1 && !nearSide)   // toward the player: torches, banners, chains
                        {
                            double roll = rng.NextDouble();
                            var front = at + new Vector3(0f, floorTop - TileH, -0.57f);
                            if (roll < 0.35)
                            {
                                var torch = Put("Torch", front + Vector3.up * 1.35f, yaw);
                                if (torch != null) torch.transform.localScale *= 1.3f;
                                Fire(front + new Vector3(0f, 1.35f + 0.62f * 1.3f, -0.34f * 1.3f), 0.4f);   // the flame at kit.TORCH_TIP
                            }
                            else if (roll < 0.5) Put("Banner", front + Vector3.up * 1.0f, yaw);
                            else if (roll < 0.62) Put("Chains", front + Vector3.up * 2.2f, yaw);
                        }
                    }
                    continue;
                }
                if (IsDoor(c))
                {
                    int lv = Mathf.Max(Mathf.Max(map.Level(x + 1, y), map.Level(x - 1, y)), Mathf.Max(map.Level(x, y + 1), map.Level(x, y - 1)));
                    float floorTop = TileH + Step * lv;
                    for (int k = 0; k < lv * 2; k++) Put("Plinth", at + Vector3.up * 0.48f * k);
                    wallTop[x, y] = floorTop + WallH;
                    bool alongX = IsWall(At(x + 1, y)) || IsWall(At(x - 1, y));
                    Put(c == 'K' ? "LockedDoor" : c == 'D' ? "Door" : "InnerDoor", at + Vector3.up * floorTop, alongX ? 0f : 90f);
                    var lintel = Put("MassWall", at + Vector3.up * (floorTop + 1.9f));
                    if (lintel != null) ScaleUp(lintel, (WallH - 1.9f) / 3.24f);
                    if (c == 'K')
                    {
                        var icon = Put("LockIcon", at + Vector3.up * (floorTop + WallH + 0.8f), 0f);
                        if (icon != null) { icon.transform.localScale = Vector3.one * 2.2f; Tint(icon, new Color(1.6f, 1.3f, 0.7f)); }
                    }
                    continue;
                }
                if (!Seen(x, y))
                {
                    wallTop[x, y] = TopXY(x, y) + WallH;
                    Fog(at, wallTop[x, y]);
                    if (c == 'E') Beam(at);
                    continue;
                }

                int lvl = map.Level(x, y);
                for (int k = 0; k < lvl * 2; k++) Put("Plinth", at + Vector3.up * 0.48f * k);
                var floorAt = at + Vector3.up * Step * lvl;
                var surface = floorAt + Vector3.up * TileH;
                GameObject floorGo;
                if (LevelMap.IsStair(c)) floorGo = Put("StairsTall", floorAt, c == '^' ? 180f : c == 'v' ? 0f : c == '>' ? -90f : 90f);
                else if (c == ',')
                {
                    floorGo = Put("Planks", floorAt);
                    if (floorGo != null) Tint(floorGo, new Color(0.4f, 0.4f, 0.45f));   // torchlight burned it to a fire orange
                }
                else
                {
                    floorGo = Put("Tile" + ((x + y) % 4), floorAt);
                    if (c == 'P') Put("Pillar", floorAt);
                    if (c == 'F') { Put("Brazier", surface); Fire(surface + Vector3.up * 1.1f, 0.55f); }
                    if (c == 'c') Put("Crate", surface + new Vector3(0.1f, 0f, 0.1f), rng.Next(40) - 20);
                    if (c == 'o') Put("Barrel", surface);
                    if (c == 'x') Put("Bones", surface, rng.Next(360));
                    if (c == 'n') Put("Candles", surface, rng.Next(360));
                    if (c == 'g') Put("Gold", surface, rng.Next(360));
                    if (c == 'E') Beam(at);
                }
                if (floorGo != null) Floors[cell] = floorGo;
                Put("EdgeRock" + (1 + rng.Next(3)), at, rng.Next(4) * 90f);
            }
            for (int k = 0; k < 18; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = w * 0.6f + (float)rng.NextDouble() * 4f;
                Put("FloatRock" + (1 + rng.Next(2)), transform.position + new Vector3(Mathf.Cos(a) * r, -1f - (float)rng.NextDouble() * 3f, Mathf.Sin(a) * r * 0.75f), rng.Next(360));
            }
        }

        // A figure model on a cell (heroes face the far side, enemies the player); enemies are a tinted stand-in for now.
        // The cells a selected hero can go to, outlined like Demeo's: a glowing strip along every edge of the set that does not
        // border another cell in it, just over the floor. An empty set clears it.
        public int HighlightCount { get; private set; }
        Transform highlight;
        Material glowMat, fillMat;

        public void Highlight(IEnumerable<Cell> cells)
        {
            if (highlight != null) { if (Application.isPlaying) Destroy(highlight.gameObject); else DestroyImmediate(highlight.gameObject); }
            var set = new HashSet<Cell>(cells);
            HighlightCount = set.Count;
            if (set.Count == 0) return;
            highlight = new GameObject("Highlight").transform;
            highlight.SetParent(transform, false);
            if (glowMat == null) glowMat = Unlit(Palette.Hex("#FFE9A0") * 2.2f);
            if (fillMat == null)
            {
                fillMat = new Material(Shader.Find("Sprites/Default"));
                fillMat.color = new Color(1f, 0.9f, 0.55f, 0.14f);
            }
            const float In = 0.42f, Thick = 0.06f;   // the line runs 8 cm inside the cell's edge
            foreach (var c in set)
            {
                var centre = ToWorld(c) + Vector3.up * 0.03f;
                int lvl = Map.Level(c.X, c.Y);
                bool Has(int x, int y) => set.Contains(new Cell(x, y)) && Map.Level(x, y) == lvl;
                var fill = GameObject.CreatePrimitive(PrimitiveType.Quad);
                fill.name = "Fill";
                DestroyCollider(fill);
                fill.transform.SetParent(highlight, false);
                fill.transform.position = centre;
                fill.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                var fr = fill.GetComponent<Renderer>();
                fr.sharedMaterial = fillMat;
                fr.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var (dx, dy, _) in Sides)
                {
                    if (Has(c.X + dx, c.Y + dy)) continue;
                    // along the edge, each end: turns the corner (In), runs on into the next cell (0.5), or reaches past it to
                    // meet the line of the cell that closes an inner corner (1 - In)
                    float End(int sx, int sy) => !Has(c.X + sx, c.Y + sy) ? In : Has(c.X + sx + dx, c.Y + sy + dy) ? 1f - In : 0.5f;
                    int ax = dy != 0 ? 1 : 0, ay = dx != 0 ? 1 : 0;
                    float plus = End(ax, ay), minus = End(-ax, -ay);
                    var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    strip.name = "Edge";
                    DestroyCollider(strip);
                    strip.transform.SetParent(highlight, false);
                    strip.transform.position = centre + new Vector3(dx * In + ax * (plus - minus) / 2f, 0f, dy * In + ay * (plus - minus) / 2f);
                    strip.transform.localScale = ax == 1 ? new Vector3(plus + minus, 0.03f, Thick) : new Vector3(Thick, 0.03f, plus + minus);
                    var r = strip.GetComponent<Renderer>();
                    r.sharedMaterial = glowMat;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }

        public GameObject PlaceFigure(string model, Cell c, bool key)
        {
            var f = Put(model ?? "Thief", ToWorld(c), model == null ? 180f : 0f);
            if (f == null) return null;
            f.transform.localScale = Vector3.one * FigureScale;
            f.AddComponent<Figurine>().Rest = art.Get(model ?? "Thief").transform.rotation;
            if (model == null)   // the stand-in must read against the dark floor: pale, with a red rim
            {
                var block = new MaterialPropertyBlock();
                foreach (var r in f.GetComponentsInChildren<Renderer>())
                {
                    r.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", new Color(1.9f, 2.3f, 2.1f));
                    block.SetColor("_RimColor", new Color(1.6f, 0.15f, 0.1f));
                    block.SetFloat("_RimPower", 2.2f);
                    r.SetPropertyBlock(block);
                }
            }
            if (key)
            {
                var k = Put("Key", ToWorld(c) + Vector3.up * 2.3f);
                if (k != null)
                {
                    k.transform.SetParent(f.transform, true);
                    k.transform.rotation = Quaternion.Euler(-90f, 0f, 0f) * k.transform.rotation;
                    k.transform.localScale = Vector3.one * 2.2f / FigureScale;
                    Tint(k, new Color(1.6f, 1.3f, 0.7f));
                }
            }
            return f;
        }
    }
}
