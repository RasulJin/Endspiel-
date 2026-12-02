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
        static readonly string[] Maze =
        {
            "OTTTTTTO     TTTTTTTTTO ",
            "T....x.T     T.g.E....T ",
            "T.F....T     T......g.T ",
            "T......T     T..F..c..T ",
            "T...n..T     T........T ",
            "OTTdTTTTTTO  TTTTKTTTTO ",
            "Tx........TTTTTTT^TTTT  ",
            "T....F...............T  ",
            "T.......n.TTT......o.T  ",
            "TT^^TTTTTTT O........T  ",
            " T..T       Tg.......T  ",
            " T..T       T..P..P..T  ",
            "TT..TTT     T........T  ",
            "Tn....TTTTTTT...F....T  ",
            "T.F......,..T........T  ",
            "T......,,...d..P..P..T  ",
            "T....xTTTTTTT.......cT  ",
            "OTTTTTO     OTTTTTTTTO  ",
        };

        static readonly string[] MazeHeight =
        {
            "                        ",
            " 111111       22222222  ",
            " 111111       22222222  ",
            " 111111       22222222  ",
            " 111111       22222222  ",
            "                        ",
            " 111111111       1      ",
            " 11111111111111111111   ",
            " 111111111   11111111   ",
            "  00         00000000   ",
            "  00         00000000   ",
            "  00         00000000   ",
            "  00         00000000   ",
            " 00000       00000000   ",
            " 00000000000 00000000   ",
            " 00000000000 00000000   ",
            " 00000       00000000   ",
            "                        ",
        };

        const float Step = 0.96f, WallH = 2.4f, NearWallH = 0.25f, FigureScale = 1.65f;   // a figure ~1.4 cells tall, walls ~1.7 figures (Fable's Demeo read)
        static System.Random rng;
        static float camYaw;   // the shot's camera yaw: walls are cut away on the side it looks from
        static Material fogMat, beamMat;

        static GameObject Put(string name, Vector3 at, float yaw = 0f)
        {
            var m = AssetDatabase.LoadAssetAtPath<GameObject>(name.Contains("/") ? name : "Assets/Art/Props/" + name + ".fbx");
            if (m == null) { Debug.LogWarning("VoidShot: missing " + name); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(m);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation);
            if (!name.Contains("/Figures/"))
            {
                var block = new MaterialPropertyBlock();
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    r.GetPropertyBlock(block);
                    block.SetFloat("_OutlineWidth", 0.004f);
                    block.SetFloat("_HatchStrength", 0f);
                    r.SetPropertyBlock(block);
                }
            }
            return go;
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
            char At(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? ' ' : map[h - 1 - y][x];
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
                foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0), (1, 1), (1, -1), (-1, 1), (-1, -1) })
                    if (Floor(At(x + dx, y + dy))) t = Mathf.Max(t, Top(x + dx, y + dy));
                return t;
            }

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = At(x, y);
                if (c == ' ') continue;
                var at = Cell(x, y);
                
                if (!Floor(c) && !IsDoor(c))
                {
                    // wall or tower: solid rock as tall as the highest floor beside it needs, faces only toward seen floor
                    float top = HighestBeside(x, y) + WallH;
                    // cut away toward the camera: a wall with floor only behind it (farther) is kept low so we see in
                    // "near" relative to where the camera looks from: floor lies beyond the wall, none on the camera's side
                    var fwd = new Vector2(Mathf.Sin(camYaw * Mathf.Deg2Rad), Mathf.Cos(camYaw * Mathf.Deg2Rad));
                    bool beyond = false, before = false;
                    foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
                    {
                        if (!Floor(At(x + dx, y + dy))) continue;
                        float d = Vector2.Dot(new Vector2(dx, dy), fwd);
                        if (d > 0.3f) beyond = true;
                        if (d < -0.3f) before = true;
                    }
                    bool nearSide = beyond && !before;
                    if (nearSide) top = HighestBeside(x, y) + NearWallH;
                    bool anySeen = NextToSeen(x, y) || Seen(x + 1, y + 1) || Seen(x - 1, y + 1) || Seen(x + 1, y - 1) || Seen(x - 1, y - 1);
                    if (!anySeen) { Block(at + Vector3.up * (top / 2f), new Vector3(1f, top, 1f), fogMat, "Unseen"); continue; }
                    { var m = Put("MassWall", at); if (m != null) m.transform.localScale = new Vector3(1f, top / 3.24f, 1f); }   // no towers: a dungeon cut in rock has no outside
                    foreach (var (dx, dy, yawF) in new[] { (0, -1, 0f), (0, 1, 180f), (1, 0, -90f), (-1, 0, 90f) })
                    {
                        if (!Seen(x + dx, y + dy)) continue;
                        float floorTop = Top(x + dx, y + dy);
                        var side = at + new Vector3(dx * 0.5f, floorTop, dy * 0.5f);
                        int pick = (x * 7 + y * 3) % 6;
                        var face = Put(nearSide ? "FaceLow" : pick == 0 ? "FaceNiche" : "FaceWall" + (1 + pick % 2), side, yawF);
                        if (face != null) face.transform.localScale = new Vector3(1f, nearSide ? (top - floorTop) / 0.7f : WallH / 3.2f, 1f);
                        if (nearSide) continue;   // nothing hangs on a cut-away wall
                        if (dy == -1)   // toward the player: torches, banners, chains, cobwebs
                        {
                            double roll = rng.NextDouble();
                            var front = at + new Vector3(0f, floorTop - 0.12f, -0.57f);
                            if (roll < 0.18) { Put("Torch", front + Vector3.up * 1.3f, 180f); Fire(front + new Vector3(0f, 1.8f, -0.28f), 0.45f, false); }
                            else if (roll < 0.3) Put("Banner", front + Vector3.up * 0.8f, 180f);
                            else if (roll < 0.4) Put("Chains", front + Vector3.up * 1.7f, 180f);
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
                    if (lintel != null) lintel.transform.localScale = new Vector3(1f, Mathf.Max(0.05f, WallH - 1.9f) / 3.24f, 1f);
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
            }
            // the level is cut into a chunk of rock: a ring of massif 3 cells wide round it, low on the camera's side so it never
            // hides the play, high and ragged behind; only the ring's outer edge crumbles into the void
            var look = new Vector2(Mathf.Sin(camYaw * Mathf.Deg2Rad), Mathf.Cos(camYaw * Mathf.Deg2Rad));
            for (int y = -3; y < h + 3; y++)
            for (int x = -3; x < w + 3; x++)
            {
                if (At(x, y) != ' ') continue;
                int dist = 99;
                for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    if (At(x + dx, y + dy) != ' ') dist = Mathf.Min(dist, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));
                if (dist > 3) continue;
                var at = Cell(x, y);
                float side = Vector2.Dot(new Vector2(x - (w - 1) / 2f, y - (h - 1) / 2f).normalized, look);
                float lump = Mathf.PerlinNoise(x * 0.31f + 3.7f, y * 0.31f + 1.3f);   // smooth, not a different height every cell
                float top = side < -0.15f ? 0.05f + lump * 0.15f : 0.6f + lump * 2.2f - dist * 0.25f;
                var m = Put("MassWall", at);
                if (m != null) { m.transform.localScale = new Vector3(1f, top / 3.2f, 1f); Tint(m, Palette.Hex("#3A4450")); }
                if (dist == 3) Put("EdgeRock" + (1 + rng.Next(3)), at, rng.Next(4) * 90f);
            }
            for (int k = 0; k < 18; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = w * 0.6f + 4f + (float)rng.NextDouble() * 4f;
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
            var party = new (string, int, int, bool)[] { ("Warrior", 3, 3, false), ("Thief", 2, 2, false), ("Priestess", 4, 2, false), (null, 17, 4, true), (null, 14, 6, false) };
            // the game's view: 50 deg down, turned 28 deg, ~10 cells across, centred on the party
            Shot(Maze, MazeHeight, party, new Vector3(-7.5f, 0.3f, -4.8f), 10f, 50f, 28f, Path.Combine(dir, "level_game.png"));
            Shot(Maze, MazeHeight, party, new Vector3(3f, 0.8f, -1f), 11f, 50f, 28f, Path.Combine(dir, "level_game_hall.png"));
            Shot(Maze, MazeHeight, party, Vector3.zero, 0f, 50f, 20f, Path.Combine(dir, "level_maze.png"));   // zoomed out
            if (System.Array.IndexOf(args, "-debugtop") >= 0) Shot(Maze, MazeHeight, party, new Vector3(-8.5f, 0f, -6f), 14f, 89f, 28f, Path.Combine(dir, "debug_top.png"));
        }

        static void Shot(string[] map, string[] heights, (string, int, int, bool)[] figures, Vector3 focus, float distance, float pitch, float yaw, string path)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            rng = new System.Random(7);
            camYaw = yaw;
            fogMat = new Material(Shader.Find("AshenGambit/AshenLit"));   // unexplored = uncut rock: the wall tops' dark stone
            fogMat.SetColor("_BaseColor", Palette.Hex("#1A2229"));
            fogMat.SetFloat("_OutlineWidth", 0.004f);
            fogMat.SetFloat("_HatchStrength", 0f);
            beamMat = Unlit(Palette.Hex("#5FE0D0") * 2.5f);
            Build(map, heights, figures);
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-debugtop") >= 0)
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    if (r.bounds.min.x < -12.6f || r.bounds.min.z < -9.6f || r.bounds.size.y > 4f)
                        Debug.Log($"VSOUT {r.transform.root.name} {r.name} min={r.bounds.min} size={r.bounds.size} scale={r.transform.root.localScale} rot={r.transform.root.eulerAngles}");
            Lights();
            Master(map[0].Length, map.Length);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Hex("#12161E");
            cam.fieldOfView = 40f;
            cam.farClipPlane = 300f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var bounds = new Bounds(focus, new Vector3(map[0].Length * 1.2f + 1f, 0f, map.Length * 1.2f + 1f));
            const int W = 1920, H = 1080;
            cam.aspect = (float)W / H;
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            if (distance <= 0f) distance = TableCamera.FitDistance(bounds, 40f, cam.aspect, pitch);   // 0 = fit the whole level
            cam.transform.SetPositionAndRotation(focus - rot * Vector3.forward * distance, rot);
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

        static void Fire(Vector3 at) => Fire(at, 0.55f, true);

        // warm light only as small accents: 3 m reach, shadows only from braziers
        static void Fire(Vector3 at, float size, bool shadows)
        {
            var l = new GameObject("Fire").AddComponent<Light>();
            l.type = LightType.Point;
            l.color = Palette.Candle;
            l.intensity = 1.8f;
            l.range = 3f;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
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
            RenderSettings.ambientSkyColor = Palette.Hex("#5C7088");
            RenderSettings.ambientEquatorColor = Palette.Hex("#3A4856");
            RenderSettings.ambientGroundColor = Palette.Hex("#1E242C");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = Palette.Hex("#141A22");
            RenderSettings.fogDensity = 0.012f;
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = Palette.Hex("#A8C0E0");
            key.intensity = 0.95f;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = 0.6f;
            key.transform.rotation = Quaternion.Euler(55f, 140f, 0f);
            var volume = new GameObject("Post").AddComponent<Volume>();
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.6f);
            profile.Add<Vignette>().intensity.Override(0.25f);
            var adjust = profile.Add<ColorAdjustments>();
            adjust.postExposure.Override(0.6f);
            adjust.contrast.Override(6f);
            adjust.saturation.Override(0f);
        }

    }
}
