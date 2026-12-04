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

        static float StairYaw(char c) => c == '^' ? 0f : c == 'v' ? 180f : c == '>' ? 90f : -90f;   // the model rises toward +Z
        static bool IsWall(char c) => "TOdKDWh".IndexOf(c) >= 0;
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
            if (map.IsHall) { BuildHall(); return; }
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
                if (LevelMap.IsStair(c)) floorGo = Put("StairsTall", floorAt, StairYaw(c));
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

        // ------------------------------------------------------------------------------------------------ battle halls
        //
        // A level with a [board] is a hall: everything is revealed, walls are as tall as their [height] digit (levels of Step)
        // and nothing is random but the choice of stone. Its map also uses: 'W' wall, 'h' broken low wall, 'O' caved corner,
        // 'G' the two cells of a gate (a passage under an arch), 'S' a board cell taken by an obstacle (a [props] model).
        // The field's cells are the hall's own paving, tinted by light and shadow (SetLight).

        public const float GateClear = 2.75f;   // over this height a gate's cells are wall again
        public List<Light> Fires { get; } = new();
        public IReadOnlyList<Vector3> DoorPoints => doorPoints;
        readonly List<Vector3> doorPoints = new();

        sealed class Gate { public Transform Left, Right; public GameObject Seal; public Light Light; public Renderer Glow; public bool Open; }
        readonly List<Gate> gates = new();

        // A standing thing (wall cell, column, statue) that a turned camera may have to look through.
        sealed class Stack { public Vector3 At; public float Base, Top, Hide; public List<Renderer> Parts = new(); public Renderer Stub; }
        readonly List<Stack> stacks = new();

        Transform bucket;   // hall pieces hang here, so the level's own children stay few
        readonly Dictionary<string, Material> mats = new();
        Material stone;

        public Vector3 BoardCentre => transform.position + Vector3.up * TileH;

        // A cell figures can stand on: the whole location's floor is the field.
        public bool IsField(Cell c) => Map.IsHall && LevelMap.Walkable(Map.At(c.X, c.Y));

        // ---- light and shadow on the field

        static readonly Color LitTint = new(1.24f, 1.13f, 0.98f), DarkTint = new(0.74f, 0.73f, 0.9f);

        // Cells in the light are warm, those in the shadow dark and cold; at the edge they run into one another.
        public void SetLight(System.Func<Cell, bool> lit)
        {
            var block = new MaterialPropertyBlock();
            foreach (var (c, go) in Floors)
            {
                if (go == null) continue;
                float k = go.name == "Planks" ? 0.42f : 1f;   // the boards burn out in torchlight
                block.SetColor("_BaseColor", Color.Lerp(DarkTint, LitTint, Bright(c, lit)) * k);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(block);
            }
        }

        readonly List<Vector3> torches = new();   // on the walls: they always burn, and the floor by them is bright

        float ByTorch(Cell c)
        {
            var at = ToWorld(c);
            float best = 0f;
            foreach (var t in torches) best = Mathf.Max(best, 1f - (Vector2.Distance(new Vector2(t.x, t.z), new Vector2(at.x, at.z)) - 1f) / 2.5f);
            return 0.8f * Mathf.Clamp01(best);
        }

        // 0 dark, 1 lit: mostly the cell's own side, a little of its neighbours'; the torches add theirs.
        float Bright(Cell c, System.Func<Cell, bool> lit)
        {
            if (!IsField(c)) return Mathf.Max(ByTorch(c), Around(c, lit) ? 1f : 0f);
            float sum = 0f, n = 0f;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                var o = c.Plus(dx, dy);
                if (dx == 0 && dy == 0 || !IsField(o)) continue;
                n++;
                if (lit(o)) sum++;
            }
            float around = n > 0f ? sum / n : lit(c) ? 1f : 0f;
            return Mathf.Max(ByTorch(c), Mathf.Lerp(lit(c) ? 1f : 0f, around, 0.42f));
        }

        // a cell nobody can stand on (a pillar's, a brazier's) takes after the lit floor beside it
        bool Around(Cell c, System.Func<Cell, bool> lit)
        {
            foreach (var (dx, dy, _) in Sides) if (IsField(c.Plus(dx, dy)) && lit(c.Plus(dx, dy))) return true;
            return false;
        }

        void BuildLamps()
        {
            int n = 0;
            foreach (var c in HallPlan.From(Map).Lamps)
            {
                var at = ToWorld(c);
                var st = new Stack { At = at };
                H("Brazier", at, 0f, st, 1.15f);
                var colour = Palette.Theme(Map, "fire", "#FF9A4A");
                FireAt(at + Vector3.up * 1.1f * 1.15f, 0.75f, colour, 4.4f, 8.5f, n < 2, st);
                n++;
            }
            if (Map.Theme.TryGetValue("vane", out var where))
            {
                var p = System.Array.ConvertAll(where.Split(','), int.Parse);
                var c = new Cell(p[0], p[1]);
                var post = Centre(c) + Vector3.up * (wallTop[c.X, c.Y] > 0f ? wallTop[c.X, c.Y] : Top(c));
                H("VanePost", post, 0f, null, 1.3f);
                H("VaneArrow", post + Vector3.up * 1.17f * 1.3f, 0f, null, 1.3f);
            }
        }

        // The floor's surface at a board cell's middle (half way up on a stair).
        public Vector3 BoardToWorld(Cell board)
        {
            var c = board;
            return ToWorld(c) + Vector3.up * (LevelMap.IsStair(Map.At(c.X, c.Y)) ? Step / 2f : 0f);
        }

        // The board cell under a ray: the highest floor is tried first.
        public bool TryBoardCell(Ray ray, out Cell board)
        {
            board = default;
            if (Map == null || !Map.IsHall) return false;
            for (int half = 6; half >= 0; half--)
            {
                float top = TileH + Step * half / 2f;
                if (!new Plane(Vector3.up, transform.position + Vector3.up * top).Raycast(ray, out float d)) continue;
                var p = transform.InverseTransformPoint(ray.GetPoint(d));
                var b = new Cell(Mathf.RoundToInt(p.x + (Map.Width - 1) / 2f), Mathf.RoundToInt(p.z + (Map.Height - 1) / 2f));
                if (!IsField(b)) continue;
                if (Mathf.Abs(BoardToWorld(b).y - transform.position.y - top) > 0.01f) continue;
                board = b;
                return true;
            }
            return false;
        }

        // The gate's leaves swing in and the passage behind it lights up.
        public void OpenDoor(int index)
        {
            if (index < 0 || index >= gates.Count || gates[index].Open) return;
            var g = gates[index];
            g.Open = true;
            if (g.Seal != null) g.Seal.SetActive(false);
            if (Application.isPlaying) StartCoroutine(Swing(g)); else SetGate(g, 1f);
        }

        System.Collections.IEnumerator Swing(Gate g)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.9f) { SetGate(g, Mathf.SmoothStep(0f, 1f, t)); yield return null; }
            SetGate(g, 1f);
        }

        void SetGate(Gate g, float k)
        {
            var rest = art.Get("GateLeaf").transform.rotation;
            if (g.Left != null) g.Left.rotation = Quaternion.Euler(0f, -105f * k, 0f) * rest;
            if (g.Right != null) g.Right.rotation = Quaternion.Euler(0f, 180f + 105f * k, 0f) * rest;
            g.Light.enabled = k > 0f;
            g.Light.intensity = 3.5f * k;
            g.Glow.enabled = k > 0f;
        }

        // ---- the hall coming out of the dark

        sealed class Blaze { public bool Off; public float Intensity, Near; public Transform Flame; public Vector3 Size; }
        readonly List<Blaze> blazes = new();
        Light key;
        float emerged = 1f, keyLevel, fogLevel;
        Color sky, equator, ground, fogColor;
        const float FogInDark = 0.3f;

        // VoidStage tells the hall what full light is.
        public void Lit(Light sun)
        {
            key = sun;
            keyLevel = sun.intensity;
            sky = RenderSettings.ambientSkyColor; equator = RenderSettings.ambientEquatorColor; ground = RenderSettings.ambientGroundColor;
            fogLevel = RenderSettings.fogDensity; fogColor = RenderSettings.fogColor;
            if (emerged < 1f) Emerge(emerged);
        }

        // k = 0: the hall is dark; 1: lit. Fires come up one after another from the near side to the far one; the fog of the
        // void thins and the ambient light rises with them.
        public void Emerge(float k)
        {
            emerged = k = Mathf.Clamp01(k);
            for (int i = 0; i < Fires.Count; i++)
            {
                var b = blazes[i];
                float f = b.Off ? 0f : k >= 1f ? 1f : Mathf.SmoothStep(0f, 1f, (k - 0.1f - 0.6f * b.Near) / 0.25f);
                if (Fires[i] != null) Fires[i].intensity = b.Intensity * f;
                if (b.Flame != null) b.Flame.localScale = b.Size * f;
            }
            if (key == null) return;
            key.intensity = k >= 1f ? keyLevel : keyLevel * k * k;
            RenderSettings.ambientSkyColor = k >= 1f ? sky : sky * (k * k);
            RenderSettings.ambientEquatorColor = k >= 1f ? equator : equator * (k * k);
            RenderSettings.ambientGroundColor = k >= 1f ? ground : ground * (k * k);
            RenderSettings.fogDensity = k >= 1f ? fogLevel : Mathf.Lerp(FogInDark, fogLevel, Mathf.Sqrt(k));
            RenderSettings.fogColor = k >= 1f ? fogColor : fogColor * Mathf.Lerp(0.15f, 1f, k);
            var cam = Camera.main;
            if (cam != null) cam.backgroundColor = RenderSettings.fogColor;
        }

        // ---- seeing the board from any side

        void LateUpdate()
        {
            if (Map == null || !Map.IsHall) return;
            var cam = Camera.main;
            if (cam != null) Cut(cam.transform.position, Time.deltaTime * 4f);
        }

        // Standing things between the eye and the board burn away (down to a stub for walls) and come back when it moves on;
        // `by` is how much of that happens in this call (1: all of it).
        public void Cut(Vector3 eye, float by)
        {
            var centre = BoardCentre;
            MaterialPropertyBlock block = null;
            // from the player's own side the walls are built low enough to see over: only a turned view looks through them
            var cam = Camera.main;
            bool turned = cam != null && Mathf.Abs(Mathf.DeltaAngle(cam.transform.eulerAngles.y, 0f)) > 12f;
            foreach (var s in stacks)
            {
                float goal = turned && Hides(s, eye, centre) ? 1f : 0f;
                if (s.Hide == goal) continue;
                s.Hide = Mathf.MoveTowards(s.Hide, goal, by);
                block ??= new MaterialPropertyBlock();
                block.SetFloat("_Dissolve", s.Hide);
                foreach (var r in s.Parts)
                {
                    if (r == null) continue;
                    r.SetPropertyBlock(s.Hide > 0f ? block : null);
                    if (r.shadowCastingMode == ShadowCastingMode.Off) r.enabled = s.Hide < 1f;
                    else r.shadowCastingMode = s.Hide >= 1f ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                }
                if (s.Stub != null) s.Stub.enabled = s.Hide > 0f;
            }
        }

        bool Hides(Stack s, Vector3 eye, Vector3 board)
        {
            for (int i = 1; i <= 6; i++)
            {
                float y = Mathf.Lerp(Mathf.Max(s.Base, board.y), s.Top, i / 6f);
                if (y < board.y + 0.5f || eye.y <= y + 0.1f) continue;
                float k = (eye.y - board.y) / (eye.y - y);   // where the eye sees this point against the board's plane
                float x = eye.x + (s.At.x - eye.x) * k - board.x, z = eye.z + (s.At.z - eye.z) * k - board.z;
                var c = new Cell(Mathf.RoundToInt(x + (Map.Width - 1) / 2f), Mathf.RoundToInt(z + (Map.Height - 1) / 2f));
                var own = new Cell(Mathf.RoundToInt(s.At.x - transform.position.x + (Map.Width - 1) / 2f), Mathf.RoundToInt(s.At.z - transform.position.z + (Map.Height - 1) / 2f));
                if (IsField(c) && c.Distance(own) > 1) return true;
            }
            return false;
        }

        // ---- building

        // Models that glow by themselves: in the shade they keep this colour instead of the plum.
        static readonly (string name, string shade, float k)[] Glowing =
        {
            ("SlimePool", "#4E9A34", 0.8f), ("Pod", "#3E6A26", 0.7f), ("Mushrooms", "#8AF0A0", 1.0f), ("Crystal", "#8A4AE8", 1.2f), ("Lantern", "#FFB050", 0.9f),
        };

        Material Mat(string key, System.Action<Material> set)
        {
            if (mats.TryGetValue(key, out var m)) return m;
            m = new Material(stone) { name = "Hall " + key };
            set(m);
            return mats[key] = m;
        }

        Material MaterialFor(string model)
        {
            foreach (var (name, shade, k) in Glowing)
                if (model.StartsWith(name))
                    return Mat(name, m =>
                    {
                        m.SetColor("_ShadeColor", Palette.Hex(shade) * k);
                        if (name == "SlimePool") m.SetColor("_BaseColor", new Color(0.6f, 0.6f, 0.6f));   // the glow lights beside it burn it out
                    });
            if (model == "RuneRing" && !mats.ContainsKey(model)) mats[model] = Unlit(Palette.Theme(Map, "glow", "#9A6AD8") * 1.35f);
            return mats.TryGetValue(model, out var own) ? own : stone;
        }

        GameObject H(string name, Vector3 at, float yaw = 0f, Stack stack = null, float scale = 1f, Material material = null)
        {
            var go = Put(name, at, yaw);
            if (go == null) return null;
            go.transform.SetParent(bucket, true);
            if (scale != 1f) go.transform.localScale *= scale;
            var m = material != null ? material : MaterialFor(name);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterial = m;
                stack?.Parts.Add(r);
            }
            return go;
        }

        Stack Standing(Vector3 at, float bottom, float top)
        {
            var s = new Stack { At = at, Base = transform.position.y + bottom, Top = transform.position.y + top };
            stacks.Add(s);
            return s;
        }

        // Masonry on one side of a wall from height y0 to y1, in as few pieces as keeps the stones their size.
        void FaceStack(Vector3 at, float yaw, float y0, float y1, int pick, Stack s)
        {
            while (y1 - y0 > 0.05f)
            {
                float h = y1 - y0;
                string name = h < 1.2f ? "FaceLow" : h < 2.5f ? "FaceTall" + (1 + pick % 2) : pick % 7 == 0 && s != null && y0 > TileH + 0.1f ? "FaceBroken1" : "FaceWall" + (1 + pick % 2);
                float full = h < 1.2f ? 0.7f : h < 2.5f ? 1.9f : 3.2f, piece = h < 4f ? h : 3.2f;
                var go = H(name, at + Vector3.up * y0, yaw, s);
                if (go != null) ScaleUp(go, piece / full);
                y0 += piece;
                pick += 3;
            }
        }

        Light FireAt(Vector3 at, float size, Color colour, float intensity, float range, bool shadows, Stack s)
        {
            var l = new GameObject("Fire").AddComponent<Light>();
            l.transform.SetParent(bucket, false);
            l.transform.position = at + Vector3.up * 0.25f;
            l.type = LightType.Point;
            l.color = colour;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            Transform flame = null;
            if (size > 0f)
            {
                flame = new GameObject("Flame", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                flame.SetParent(bucket, false);
                flame.position = at + Vector3.up * size * 0.5f;   // its foot (the quad's lower edge) just under the coals
                flame.localScale = new Vector3(size, size * 1.4f, 1f);
                flame.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                var r = flame.GetComponent<MeshRenderer>();
                r.sharedMaterial = FlameMat(colour);
                r.shadowCastingMode = ShadowCastingMode.Off;
                s?.Parts.Add(r);
            }
            Fires.Add(l);
            blazes.Add(new Blaze { Intensity = intensity, Near = Mathf.Clamp01((at.z - transform.position.z) / Map.Height + 0.5f), Flame = flame, Size = flame != null ? flame.localScale : Vector3.zero });
            return l;
        }

        // Tavern's flame, recoloured when this fire isn't the usual amber.
        Material FlameMat(Color c)
        {
            string key = "Flame" + ColorUtility.ToHtmlStringRGB(c);
            if (mats.TryGetValue(key, out var m)) return m;
            m = Tavern.Flame();
            if (c.r < c.g || c.r < c.b)
            {
                m.SetColor("_Core", Color.Lerp(c, Color.white, 0.65f));
                m.SetColor("_Mid", Color.Lerp(c, Color.white, 0.15f));
                m.SetColor("_Edge", c * 0.75f);
            }
            return mats[key] = m;
        }

        static int Hash(int x, int y) => (((x * 73856093) ^ (y * 19349663)) & 0x7fffffff) >> 3;

        void BuildHall()
        {
            bucket = new GameObject("Hall").transform;
            bucket.SetParent(transform, false);
            stone = new Material(art.Get("Tile0").GetComponentInChildren<Renderer>().sharedMaterial) { name = "Hall stone" };
            stone.SetColor("_ShadeColor", Palette.Theme(Map, "shade", "#4A3550"));
            int w = Map.Width, h = Map.Height;
            char At(int x, int y) => Map.At(x, y);
            bool Wall(int x, int y) => "WO".IndexOf(At(x, y)) >= 0;
            float TopXY(int x, int y) => TileH + Step * Map.Level(x, y);
            float FloorBeside(int x, int y)
            {
                float t = TileH;
                foreach (var (dx, dy, _) in Sides)
                    if (Floor(At(x + dx, y + dy)) && !Wall(x + dx, y + dy) && At(x + dx, y + dy) != 'h' && At(x + dx, y + dy) != 'w') t = Mathf.Max(t, TopXY(x + dx, y + dy));
                return t;
            }
            float WallAt(int x, int y) => Wall(x, y) ? TileH + Step * Mathf.Max(1, Map.Level(x, y)) : 0f;

            wallTop = new float[w, h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = At(x, y);
                if (c == ' ') continue;
                var cell = new Cell(x, y);
                var at = Centre(cell);
                int pick = Hash(x, y);
                bool edge = false;
                foreach (var (dx, dy, _) in Sides) edge |= At(x + dx, y + dy) == ' ';
                if (edge)
                {
                    H("EdgeRock" + (1 + pick % 3), at, pick % 4 * 90f);
                    if (pick % 5 == 0) H("Cliff" + (1 + pick % 2), at + Vector3.down * 0.35f, pick % 4 * 90f);
                }

                if (c == 'w')   // a low parapet, so the floor behind it is seen
                {
                    float foot = FloorBeside(x, y), top = foot + 0.42f;
                    wallTop[x, y] = top;
                    var mass = H("MassWall", at);
                    if (mass != null) ScaleUp(mass, top / 3.24f);
                    foreach (var (dx, dy, yaw) in Sides)
                    {
                        char n = At(x + dx, y + dy);
                        if (Wall(x + dx, y + dy) || n == 'w') continue;
                        float low = n == ' ' ? 0f : TopXY(x + dx, y + dy);
                        if (low < top - 0.05f) FaceStack(at + new Vector3(dx * 0.5f, 0f, dy * 0.5f), yaw, low, top, pick + dx + 2 * dy + 4, null);
                        if (n == ' ' || dy != 0) H("Merlons" + (1 + pick % 3), at + Vector3.up * top, yaw);
                    }
                    continue;
                }
                if (c == 'h')
                {
                    float foot = FloorBeside(x, y) - TileH;
                    wallTop[x, y] = foot + 1f;
                    var s = Standing(at, foot, foot + 1.2f);
                    var go = H("HalfWall1", at + Vector3.up * foot, pick % 4 * 90f, s);
                    if (go != null) ScaleUp(go, 0.62f);
                    if (foot > 0.1f) ScaleUp(H("MassWall", at), foot / 3.24f);
                    continue;
                }
                if (Wall(x, y))
                {
                    float top = WallAt(x, y), foot = FloorBeside(x, y);
                    wallTop[x, y] = top;
                    var s = Standing(at, foot, top + 0.3f);
                    if (top > foot + 1f)
                    {
                        var stub = H("MassWall", at);
                        ScaleUp(stub, (foot + 0.35f) / 3.24f);
                        s.Stub = stub.GetComponentInChildren<Renderer>();
                        s.Stub.enabled = false;
                    }
                    var mass = H("MassWall", at, 0f, s);
                    if (mass != null) ScaleUp(mass, top / 3.24f);
                    foreach (var (dx, dy, yaw) in Sides)
                    {
                        int nx = x + dx, ny = y + dy;
                        char n = At(nx, ny);
                        float low = n == ' ' ? 0f : n == 'G' ? TopXY(nx, ny) : Wall(nx, ny) ? WallAt(nx, ny) : n == 'h' || n == 'w' ? FloorBeside(nx, ny) : TopXY(nx, ny);
                        if (low < top - 0.05f) FaceStack(at + new Vector3(dx * 0.5f, 0f, dy * 0.5f), yaw, low, top, pick + dx + 2 * dy + 4, s);
                        if (!Wall(nx, ny) && n != 'G' || low < top - 0.6f && n != 'G')
                            H(c == 'O' || (pick + dx) % 4 == 0 ? "MerlonsBroken" + (1 + pick % 2) : "Merlons" + (1 + pick % 3), at + Vector3.up * top, yaw, s);
                    }
                    if (c == 'O') H("Ruin" + (1 + pick % 2), at + Vector3.up * top, pick % 4 * 90f, s);
                    continue;
                }

                int lvl = Map.Level(x, y);
                var floorAt = at + Vector3.up * Step * lvl;
                if (c == 'G')   // the passage under the arch, wall again above it
                {
                    float top = 0f;
                    for (int d = 1; d <= 3 && top == 0f; d++) top = Mathf.Max(WallAt(x - d, y), WallAt(x + d, y));
                    wallTop[x, y] = top;
                    float under = floorAt.y - at.y + GateClear;
                    var s = Standing(at, under, top + 0.3f);
                    var over = H("MassWall", at + Vector3.up * under, 0f, s);
                    if (over != null) ScaleUp(over, (top - under) / 3.24f);
                    foreach (var (dx, dy, yaw) in Sides)
                        if (dy != 0 && At(x, y + dy) != 'G' && !Wall(x, y + dy))
                        {
                            FaceStack(at + new Vector3(0f, 0f, dy * 0.5f), yaw, under, top, pick, s);
                            H("Merlons" + (1 + pick % 3), at + Vector3.up * top, yaw, s);
                        }
                    H("Paver" + pick % 4, floorAt);
                    if (lvl > 0) ScaleUp(H("MassWall", at), Step * lvl / 3.24f);
                    continue;
                }

                // raised floors stand on brick, where a lower neighbour shows it
                bool shows = false;
                foreach (var (dx, dy, _) in Sides) shows |= At(x + dx, y + dy) == ' ' || !Wall(x + dx, y + dy) && Map.Level(x + dx, y + dy) < lvl;
                if (shows) for (int k = 0; k < lvl * 2; k++) H("Plinth", at + Vector3.up * 0.48f * k, pick % 2 * 180f);

                GameObject floorGo;
                if (LevelMap.IsStair(c))
                    floorGo = H("StairsTall", floorAt, StairYaw(c));
                else if (c == ',') floorGo = H("Planks", floorAt, 0f, null, 1f, Mat("planks", m => m.SetColor("_BaseColor", new Color(0.6f, 0.55f, 0.55f))));
                else floorGo = H("Tile" + (x + y) % 4, floorAt);   // big slabs, as in the first dungeon
                if (floorGo != null) Floors[cell] = floorGo;
            }
            foreach (var d in Map.Doors) BuildGate(d);
            BuildLamps();
            int shadowed = 2;
            foreach (var p in Map.Props) BuildProp(p, ref shadowed);

            for (int k = 0; k < 26; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = w * 0.58f + (float)rng.NextDouble() * 6f;
                H("FloatRock" + (1 + rng.Next(2)), transform.position + new Vector3(Mathf.Cos(a) * r, -3f + (float)rng.NextDouble() * 5f, Mathf.Sin(a) * r * 0.8f), rng.Next(360), null, 0.7f + (float)rng.NextDouble() * 1.4f);
            }
            for (int k = 0; k < 6; k++)
            {
                float a = (k + 0.5f) / 6f * Mathf.PI * 2f;
                H("FloatIsle", transform.position + new Vector3(Mathf.Cos(a) * (w * 0.5f + 5f), -2.5f + k % 3 * 1.2f, Mathf.Sin(a) * (h * 0.5f + 4.5f)), rng.Next(360), null, 0.8f + 0.25f * (k % 3));
            }
        }

        void BuildGate(Cell d)
        {
            float floor = TileH + Step * Map.Level(d.X, d.Y);
            var foot = Centre(d) + new Vector3(0.5f, floor, -0.5f);   // between its two cells, on the wall's face
            doorPoints.Add(foot + Vector3.back * 0.4f);
            var s = Standing(foot, floor, floor + 3.2f);
            H("GateFrame", foot, 0f, s);
            var g = new Gate();
            g.Left = H("GateLeaf", foot + new Vector3(-0.62f, 0f, 0.08f), 0f, s)?.transform;
            g.Right = H("GateLeaf", foot + new Vector3(0.62f, 0f, 0.08f), 180f, s)?.transform;
            if (Map.Theme.TryGetValue("doors", out var state) && state == "sealed") g.Seal = H("GateSeal", foot, 0f, s);
            var l = new GameObject("GateLight").AddComponent<Light>();
            l.transform.SetParent(bucket, false);
            l.transform.position = foot + new Vector3(0f, 1.5f, 0.9f);
            l.type = LightType.Point;
            l.color = Palette.Theme(Map, "gate", "#FFD090");
            l.range = 5f;
            g.Light = l;
            var glow = GameObject.CreatePrimitive(PrimitiveType.Quad);   // the light at the passage's end
            glow.name = "GateGlow";
            DestroyCollider(glow);
            glow.transform.SetParent(bucket, false);
            glow.transform.position = foot + new Vector3(0f, 1.2f, 1.75f);
            glow.transform.localScale = new Vector3(3.4f, 4.6f, 1f);
            g.Glow = glow.GetComponent<Renderer>();
            g.Glow.sharedMaterial = VoidStage.Dot(l.color, 1.05f, 0.05f);
            g.Glow.shadowCastingMode = ShadowCastingMode.Off;
            gates.Add(g);
            SetGate(g, 0f);
        }

        // "Brazier", "Torch", "Candles" and "Lantern" bring their fire; "Light" is a light with no flame (its colour the theme's
        // glow); anything else is a model. Torches, banners and the like have their backs on the wall, so x y is on its face.
        void BuildProp(LevelProp p, ref int shadowed)
        {
            var cell = new Cell(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y));
            var at = Centre(new Cell(0, 0)) + new Vector3(p.X, 0f, p.Y);
            bool free = p.Model == "Cliff1" || p.Model == "Cliff2" || p.Model == "FloatIsle";
            float floor = free || !Floor(Map.At(cell.X, cell.Y)) ? 0f : Top(cell);
            at += Vector3.up * (floor + p.Up);
            int hash = p.Model.IndexOf('#');   // "Brazier#7EE04A": its fire is of that colour
            string name = hash < 0 ? p.Model : p.Model.Substring(0, hash);
            var fire = hash >= 0 ? Palette.Hex(p.Model.Substring(hash)) : Palette.Theme(Map, name == "Light" ? "glow" : "fire", "#FF9A4A");
            if (name == "Light") { FireAt(at, 0f, fire, 2.2f * p.Scale, 5.5f, false, null); return; }
            if (art.Get(name) == null) { Debug.LogWarning("LevelView: no prop " + name); return; }
            var s = IsField(cell) || Map.At(cell.X, cell.Y) == 'S' ? null : new Stack { At = at };
            bool cold = fire.r < fire.g || fire.r < fire.b;   // red coals don't burn violet
            var go = H(name, at, p.Yaw, s, p.Scale, name == "Brazier" && cold ? Mat("ColdBrazier", m => m.SetColor("_BaseColor", new Color(0.5f, 0.55f, 0.75f))) : null);
            if (s != null && go.GetComponentInChildren<Renderer>() is { } body && body.bounds.max.y > transform.position.y + 1.2f)
            {
                s.Base = transform.position.y + floor + p.Up;
                s.Top = body.bounds.max.y;
                stacks.Add(s);
            }
            var turn = Quaternion.Euler(0f, p.Yaw, 0f);
            if (name == "Brazier") FireAt(at + Vector3.up * 1.1f * p.Scale, 0.75f * p.Scale, fire, 3.2f, 8f, shadowed++ < 2, s);
            if (name == "Torch") FireAt(at + turn * new Vector3(0f, 0.62f, -0.34f) * p.Scale, 0.5f * p.Scale, fire, 4f, 6.5f, false, s);
            if (name == "Torch") torches.Add(at);
            if (name == "Candles") FireAt(at + Vector3.up * 0.28f * p.Scale, 0.16f, fire, 1.1f, 2.5f, false, s);
            if (name == "Lantern") FireAt(at + turn * new Vector3(0f, 0.1f, -0.36f), 0f, fire, 1.8f, 5f, false, s);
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
    }
}
