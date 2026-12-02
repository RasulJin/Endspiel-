using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Jam.Editor
{
    // Art preview of a level as the game will show it (after the Demeo video study, docs/research-local/demeo-video):
    //   unity run <project> -- -executeMethod Jam.Editor.VoidShot.Take -shotdir <dir>
    // A dense maze of narrow corridors and small rooms on up to three floor levels (0.96 m apart), walls 3.2 m (about three
    // figures) as solid rock with dark tops, towers over the corners; zones behind closed doors hidden under black masses until
    // opened; markers float over the locked door and the enemy carrying the key; a beam of light over the exit.
    // Map legend (top row = far side): . floor   , planks   ^ v > < stairs up one level toward far/near/+x/-x
    //   T wall   O tower   d door   K locked door   D exit door
    //   on a floor: F brazier   P pillar   c crate   o barrel   x bones   n candles   g gold   E exit (beam)
    public static class VoidShot
    {
        public const string LevelPath = "Assets/Resources/Levels/level1.txt";   // shared with Tools/Blender/level.py

        // [map] and [height] rows (top = far), [figures] lines "Model x y key|-" ("enemy" = a stand-in)
        static (string[] map, string[] heights, (string, int, int, bool)[] figures) Load(string path)
        {
            var map = new List<string>(); var heights = new List<string>(); var figs = new List<(string, int, int, bool)>();
            string section = null;
            foreach (var line in File.ReadAllLines(path))
            {
                if (line.StartsWith("#")) continue;
                if (line.StartsWith("[")) { section = line.Trim(); continue; }
                if (section == "[map]") map.Add(line);
                else if (section == "[height]") heights.Add(line);
                else if (section == "[figures]" && line.Trim().Length > 0)
                {
                    var p = line.Split(' ');
                    figs.Add((p[0] == "enemy" ? null : p[0], int.Parse(p[1]), int.Parse(p[2]), p[3] == "key"));
                }
            }
            int w = map[0].Length;
            for (int i = 0; i < map.Count; i++) { map[i] = map[i].PadRight(w); heights[i] = heights[i].PadRight(w); }
            return (map.ToArray(), heights.ToArray(), figs.ToArray());
        }

        const float Step = 0.96f, WallH = 3.2f, FigureScale = 1.3f;
        static System.Random rng;
        static Material fogMat, beamMat;

        static GameObject Put(string name, Vector3 at, float yaw = 0f)
        {
            var m = AssetDatabase.LoadAssetAtPath<GameObject>(name.Contains("/") ? name : "Assets/Art/Props/" + name + ".fbx");
            if (m == null) { Debug.LogWarning("VoidShot: missing " + name); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(m);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation);
            return go;
        }

        // Stretch a placed model along the world's up axis. The FBX roots carry Blender's axis turn, so their local Y is not
        // up: scaling localScale.y made walls thicker instead of taller.
        static void ScaleUp(GameObject go, float k)
        {
            var up = go.transform.InverseTransformDirection(Vector3.up);
            var s = Vector3.one;
            if (Mathf.Abs(up.x) > 0.5f) s.x = k; else if (Mathf.Abs(up.y) > 0.5f) s.y = k; else s.z = k;
            go.transform.localScale = s;
        }

        static void Tint(GameObject go, Color c)
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", c);
                r.SetPropertyBlock(block);
            }
        }

        static GameObject Block(Vector3 centre, Vector3 size, Material m, string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = centre;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static Material Unlit(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor("_BaseColor", c);
            return m;
        }

        static bool IsWall(char c) => "TOdKD".IndexOf(c) >= 0;
        static bool IsDoor(char c) => "dKD".IndexOf(c) >= 0;
        static bool IsStair(char c) => "^v><".IndexOf(c) >= 0;

        // figures: (model, x, y, carries the key); a null model is an enemy placeholder
        static void Build(string[] map, string[] heights, (string fig, int x, int y, bool key)[] figures)
        {
            int w = map[0].Length, h = map.Length;
            char Raw(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? ' ' : map[h - 1 - y][x];
            // void cells walled in on all sides (deep inside thick walls) are solid rock, not holes
            var outside = new bool[w + 2, h + 2];
            var flood = new Queue<(int, int)>();
            outside[0, 0] = true; flood.Enqueue((-1, -1));
            while (flood.Count > 0)
            {
                var (fx, fy) = flood.Dequeue();
                foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
                {
                    int nx = fx + dx, ny = fy + dy;
                    if (nx < -1 || ny < -1 || nx > w || ny > h || outside[nx + 1, ny + 1] || Raw(nx, ny) != ' ') continue;
                    outside[nx + 1, ny + 1] = true;
                    flood.Enqueue((nx, ny));
                }
            }
            // every void cell inside the map's rectangle is solid rock too: the level is one block of stone, no gaps between its parts
            char At(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? ' ' : Raw(x, y) == ' ' ? 'T' : Raw(x, y);
            int Lvl(int x, int y) => heights == null || x < 0 || y < 0 || x >= w || y >= h || !char.IsDigit(heights[h - 1 - y][x]) ? 0 : heights[h - 1 - y][x] - '0';
            float Top(int x, int y) => 0.12f + Step * Lvl(x, y);
            bool Floor(char c) => c != ' ' && !IsWall(c);
            Vector3 Cell(int x, int y) => new Vector3(x - (w - 1) / 2f, 0f, y - (h - 1) / 2f);

            // what the party can see: every floor cell reachable without opening a door (a 1 m ledge counts: you see over it)
            var seen = new bool[w, h];
            var queue = new Queue<(int, int)>();
            foreach (var f in figures) if (f.fig != null) { seen[f.x, f.y] = true; queue.Enqueue((f.x, f.y)); }
            while (queue.Count > 0)
            {
                var (qx, qy) = queue.Dequeue();
                foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
                {
                    int nx = qx + dx, ny = qy + dy;
                    if (!Floor(At(nx, ny)) || seen[nx, ny]) continue;
                    seen[nx, ny] = true;
                    queue.Enqueue((nx, ny));
                }
            }
            bool Seen(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && seen[x, y];
            bool NextToSeen(int x, int y) => Seen(x + 1, y) || Seen(x - 1, y) || Seen(x, y + 1) || Seen(x, y - 1);
            float HighestBeside(int x, int y)
            {
                float t = 0.12f;
                foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })   // side neighbours only: a diagonal ledge made lone pillars stick up
                    if (Floor(At(x + dx, y + dy))) t = Mathf.Max(t, Top(x + dx, y + dy));
                return t;
            }

            // rock fill rises to the highest wall round it, so its top never sinks into a pit (same as Tools/Blender/level.py)
            var fillTop = new float[w, h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                fillTop[x, y] = Raw(x, y) == ' ' ? 0.12f + WallH : IsWall(At(x, y)) && !IsDoor(At(x, y)) ? HighestBeside(x, y) + WallH : 0f;
            for (int pass = 0; pass < w + h; pass++)
            {
                bool changed = false;
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    if (Raw(x, y) != ' ') continue;
                    foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h || fillTop[nx, ny] <= fillTop[x, y] + 1e-4f) continue;
                        fillTop[x, y] = fillTop[nx, ny];
                        changed = true;
                    }
                }
                if (!changed) break;
            }
            float FillTop(int x, int y) => fillTop[x, y];

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = At(x, y);
                if (c == ' ') continue;
                var at = Cell(x, y);
                
                if (!Floor(c) && !IsDoor(c))
                {
                    // wall or tower: solid rock as tall as the highest floor beside it needs, faces only toward seen floor
                    float top = Raw(x, y) == ' ' ? FillTop(x, y) : HighestBeside(x, y) + WallH;
                    // cut away toward the camera: a wall with floor only behind it (farther) is kept low so we see in
                    bool nearSide = Floor(At(x, y + 1)) && !Floor(At(x, y - 1));
                    if (nearSide) top = HighestBeside(x, y) + 0.7f;
                    bool anySeen = NextToSeen(x, y) || Seen(x + 1, y + 1) || Seen(x - 1, y + 1) || Seen(x + 1, y - 1) || Seen(x - 1, y - 1);
                    if (!anySeen && Raw(x, y) != ' ') { Block(at + Vector3.up * (top / 2f), new Vector3(1f, top, 1f), fogMat, "Unseen"); continue; }   // solid rock inside thick walls is just wall
                    // caved in: the corner pieces (no towers — the user found them odd) and about one wall in eight, never
                    // next to a door; a caved-in wall is a heap of masonry, with a pile of its blocks on the floor beside it
                    bool byDoor = IsDoor(At(x + 1, y)) || IsDoor(At(x - 1, y)) || IsDoor(At(x, y + 1)) || IsDoor(At(x, y - 1));
                    int kind = (((x * 73856093) ^ (y * 19349663)) % 20 + 20) % 20;   // same hash and split as Tools/Blender/level.py
                    bool caved = !byDoor && (c == 'O' || kind < 3);
                    bool half = !byDoor && !caved && Raw(x, y) != ' ' && kind >= 3 && kind < 6;
                    bool broken = !caved && !half && kind >= 6 && kind < 9;
                    if (half)
                    {
                        Put("HalfWall" + (1 + (x + y) % 2), at + Vector3.up * (HighestBeside(x, y) - 0.12f), (x * 5 + y) % 4 * 90f);
                        continue;
                    }
                    if (caved)
                    {
                        float floorTop = HighestBeside(x, y);
                        Put(rng.NextDouble() < 0.5 ? "Ruin1" : "Ruin2", at + Vector3.up * (floorTop - 0.12f), rng.Next(4) * 90f);
                        foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
                            if (Seen(x + dx, y + dy) && At(x + dx, y + dy) == '.') { Put("RubblePile", Cell(x + dx, y + dy) + Vector3.up * Top(x + dx, y + dy), rng.Next(4) * 90f); break; }
                        continue;
                    }
                    { var m = Put("MassWall", at); if (m != null) ScaleUp(m, top / 3.24f); }
                    // the top: coping and battlements only along edges that look out; the rest of the top is plain dark rock
                    foreach (var (dx, dy, yawM) in new[] { (0, -1, 0f), (0, 1, 180f), (1, 0, -90f), (-1, 0, 90f) })
                        if (!IsWall(At(x + dx, y + dy)))
                        {
                            int mk = ((x * 5 + y * 3 + dx + 2 * dy) % 5 + 5) % 5;
                            Put(broken || mk == 4 ? "MerlonsBroken" + (1 + mk % 2) : "Merlons" + (1 + mk % 3), at + Vector3.up * top, yawM);
                        }
                    foreach (var (dx, dy, yawF) in new[] { (0, -1, 0f), (0, 1, 180f), (1, 0, -90f), (-1, 0, 90f) })
                    {
                        if (At(x + dx, y + dy) == ' ')   // the level's outer side, toward the void: faced too, so no bare slab shows
                        {
                            var outer = Put("FaceWall" + (1 + (x + y) % 2), at + new Vector3(dx * 0.5f, 0.12f, dy * 0.5f), yawF);
                            if (outer != null) ScaleUp(outer, (top - 0.12f) / 3.2f);
                            continue;
                        }
                        if (!Seen(x + dx, y + dy)) continue;
                        float floorTop = Top(x + dx, y + dy);
                        var side = at + new Vector3(dx * 0.5f, floorTop, dy * 0.5f);
                        int pick = (x * 7 + y * 3) % 6;
                        Put(broken ? "FaceBroken" + (1 + pick % 2) : pick == 0 ? "FaceNiche" : "FaceWall" + (1 + pick % 2), side, yawF);
                        if (dy == -1)   // toward the player: torches, banners, chains, cobwebs
                        {
                            double roll = rng.NextDouble();
                            var front = at + new Vector3(0f, floorTop - 0.12f, -0.57f);
                            if (roll < 0.35) { var tr = Put("Torch", front + Vector3.up * 1.35f, 180f); if (tr != null) tr.transform.localScale *= 1.3f; Fire(front + new Vector3(0f, 1.35f + 0.62f * 1.3f, -0.34f * 1.3f), 0.4f); }   // flame at kit.TORCH_TIP
                            else if (roll < 0.5) Put("Banner", front + Vector3.up * 1.0f, 180f);
                            else if (roll < 0.62) Put("Chains", front + Vector3.up * 2.2f, 180f);
                        }
                    }
                    continue;
                }
                if (IsDoor(c))
                {
                    int lv = Mathf.Max(Mathf.Max(Lvl(x + 1, y), Lvl(x - 1, y)), Mathf.Max(Lvl(x, y + 1), Lvl(x, y - 1)));
                    float floorTop = 0.12f + Step * lv;
                    for (int k = 0; k < lv * 2; k++) Put("Plinth", at + Vector3.up * 0.48f * k);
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
                if (!Seen(x, y)) { float top = Top(x, y) + WallH; Block(at + Vector3.up * (top / 2f), new Vector3(1f, top, 1f), fogMat, "Unseen"); if (c == 'E') Beam(at); continue; }

                int lvl = Lvl(x, y);
                for (int k = 0; k < lvl * 2; k++) Put("Plinth", at + Vector3.up * 0.48f * k);
                var floorAt = at + Vector3.up * Step * lvl;
                var surface = floorAt + Vector3.up * 0.12f;
                if (IsStair(c)) Put("StairsTall", floorAt, c == '^' ? 180f : c == 'v' ? 0f : c == '>' ? -90f : 90f);
                else if (c == ',') Put("Planks", floorAt);
                else
                {
                    Put("Tile" + ((x + y) % 4), floorAt);
                    if (c == 'P') Put("Pillar", floorAt);
                    if (c == 'F') { Put("Brazier", surface); Fire(surface + Vector3.up * 1.1f); }
                    if (c == 'c') Put("Crate", surface + new Vector3(0.1f, 0f, 0.1f), rng.Next(40) - 20);
                    if (c == 'o') Put("Barrel", surface);
                    if (c == 'x') Put("Bones", surface, rng.Next(360));
                    if (c == 'n') Put("Candles", surface, rng.Next(360));
                    if (c == 'g') Put("Gold", surface, rng.Next(360));
                    if (c == 'E') Beam(at);
                }
                Put("EdgeRock" + (1 + rng.Next(3)), at, rng.Next(4) * 90f);
            }
            for (int k = 0; k < 18; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = w * 0.6f + (float)rng.NextDouble() * 4f;
                Put("FloatRock" + (1 + rng.Next(2)), new Vector3(Mathf.Cos(a) * r, -1f - (float)rng.NextDouble() * 3f, Mathf.Sin(a) * r * 0.75f), rng.Next(360));
            }
            foreach (var (fig, x, y, key) in figures)
            {
                var at = Cell(x, y) + Vector3.up * Top(x, y);
                var f = Put("Assets/Art/Figures/" + (fig ?? "Thief") + ".fbx", at, fig == null ? 180f : 0f);   // no base: the user's call
                if (f == null) continue;
                f.transform.localScale = Vector3.one * FigureScale;
                if (fig == null) Tint(f, Palette.Hex("#7E9A8A"));   // an enemy stand-in until the enemy models exist
                if (key)
                {
                    var k = Put("Key", at + Vector3.up * 2.3f);
                    if (k != null) { k.transform.rotation = Quaternion.Euler(-90f, 0f, 0f) * k.transform.rotation; k.transform.localScale = Vector3.one * 2.2f; Tint(k, new Color(1.6f, 1.3f, 0.7f)); }
                }
            }
        }

        // the exit's marker: a tall shaft of cold light standing over the cell, seen even through the unexplored dark
        static void Beam(Vector3 at)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = at + Vector3.up * 7f;
            go.transform.localScale = new Vector3(0.6f, 7f, 0.6f);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = beamMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public static void Take()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-shotdir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Screenshots";
            Directory.CreateDirectory(dir);
            var (Maze, MazeHeight, party) = Load(LevelPath);
            Shot(Maze, MazeHeight, party, 1f, Vector3.zero, Path.Combine(dir, "level_maze.png"));
            Shot(Maze, MazeHeight, party, 0.5f, new Vector3(-5f, 0f, -3f), Path.Combine(dir, "level_maze_close.png"));
        }

        static void Shot(string[] map, string[] heights, (string, int, int, bool)[] figures, float zoom, Vector3 focus, string path)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            rng = new System.Random(7);
            fogMat = Unlit(Palette.Hex("#0D0A12"));
            beamMat = Unlit(Palette.Hex("#5FE0D0") * 2.5f);
            Build(map, heights, figures);
            Lights();
            Master(map[0].Length, map.Length);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Hex("#1E1426");
            cam.fieldOfView = 40f;
            cam.farClipPlane = 300f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var bounds = new Bounds(focus, new Vector3(map[0].Length * 1.2f + 1f, 0f, map.Length * 1.2f + 1f));
            const int W = 1920, H = 1080;
            cam.aspect = (float)W / H;
            var rot = Quaternion.Euler(52f, 15f, 0f);
            cam.transform.SetPositionAndRotation(bounds.center + Vector3.up * 2f - rot * Vector3.forward * TableCamera.FitDistance(bounds, 40f, cam.aspect, 52f) * zoom, rot);
            var rt = new RenderTexture(W, H, 24);
            cam.targetTexture = rt;
            cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            Debug.Log("VoidShot: " + path);
        }

        // The Master watching from the void: two amber eyes far behind the level and one giant hand reaching over its far-left
        // corner, both deep in the fog (docs/art-refs/05-level-void.png).
        static void Master(int w, int h)
        {
            foreach (var sx in new float[0])   // the eyes wait for the game camera to frame them
            {
                var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(eye.GetComponent<Collider>());
                eye.transform.position = new Vector3(sx * 1.6f + w * 0.08f, 3.5f, h * 0.5f + 6f);
                eye.transform.localScale = new Vector3(0.7f, 0.32f, 0.3f);
                eye.transform.rotation = Quaternion.Euler(0f, 0f, sx * -12f);
                var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                m.SetColor("_BaseColor", Palette.Hex("#FFB040") * 4f);
                var er = eye.GetComponent<Renderer>();
                er.sharedMaterial = m;
                er.shadowCastingMode = ShadowCastingMode.Off;
            }
            var hand = Put("Assets/Art/Figures/MasterHand.fbx", new Vector3(-w * 0.55f, 5.5f, h * 0.55f));
            if (hand != null)
            {
                hand.transform.localScale = Vector3.one * 5f;
                hand.transform.rotation = Quaternion.Euler(-20f, 130f, -15f) * hand.transform.rotation;
                var block = new MaterialPropertyBlock();   // sunk in the void's dark: dimmer than the lit level
                foreach (var r in hand.GetComponentsInChildren<Renderer>())
                {
                    r.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", new Color(0.5f, 0.45f, 0.5f));
                    r.SetPropertyBlock(block);
                }
            }
        }

        static void Fire(Vector3 at) => Fire(at, 0.55f);

        static void Fire(Vector3 at, float size)
        {
            var l = new GameObject("Fire").AddComponent<Light>();
            l.type = LightType.Point;
            l.color = Palette.Candle;
            l.intensity = 3f;
            l.range = 6.5f;
            l.shadows = LightShadows.Soft;
            l.transform.position = at;
            var flame = new GameObject("Flame", typeof(MeshFilter), typeof(MeshRenderer));
            flame.transform.position = at + Vector3.up * 0.05f;
            flame.transform.localScale = new Vector3(size, size * 1.3f, 1f);
            flame.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var r = flame.GetComponent<MeshRenderer>();
            r.sharedMaterial = Tavern.Flame();
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void Lights()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.Hex("#5A5878");
            RenderSettings.ambientEquatorColor = Palette.Hex("#3E3A52");
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = Palette.Hex("#1E1426");
            RenderSettings.fogDensity = 0.015f;
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = Palette.Hex("#8E9CC8");
            key.intensity = 0.45f;
            key.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(50f, 150f, 0f);
            var volume = new GameObject("Post").AddComponent<Volume>();
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.6f);
            profile.Add<Vignette>().intensity.Override(0.4f);
            var adjust = profile.Add<ColorAdjustments>();
            adjust.postExposure.Override(0.8f);
            adjust.contrast.Override(8f);
            adjust.saturation.Override(14f);
        }
    }
}
