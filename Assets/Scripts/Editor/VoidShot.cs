using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Jam.Editor
{
    // Art preview of level dioramas floating in the void, built from the Blender kit (Assets/Art/Props):
    //   unity run <project> -- -executeMethod Jam.Editor.VoidShot.Take -shotdir <dir>
    // Map legend (top row = the far side, bottom row = the player's side):
    //   floors: . stone   , planks   u puddle   = plank bridge (over the void)   ^ v > < stairs rising one step toward far / near / +x / -x
    //   walls:  T tall   L low   A arch   D door (exit)   d door between zones   K locked door (needs a key)   P pillar
    //   on a floor: F brazier   c crate   o barrel   x bones   r rubble   k key        space: nothing (the void)
    // A height map beside it gives each floor cell's level, 0-2: each level is 0.96 m up, on two plinths of brick per level.
    // Zones behind closed doors stay dark until opened: the preview darkens every cell the party can't walk to without a door.
    public static class VoidShot
    {
        static readonly string[] Small =
        {
            "   TTDTT ",
            "   T.F.T ",
            "TTTT...T ",
            "T..A..cT ",
            "TuuT,,,T ",
            "Tux.,,.L ",
            "L...,,.L ",
            "LL..LLL  ",
        };

        static readonly string[] Big =
        {
            "TTTTDTTTTT TTTTTTTTTTT",
            "T........T T..P.c.P..T",
            "T.P....P.T T.........T",
            "T........T T...^^^...T",
            "T....F.k.T T.F.....F.T",
            "T........T T.........T",
            "T.P....P.T TTTTTKTTTTT",
            "T,......,T T.........T",
            "T,......,T T.......o.T",
            "T..^^^...T T...^^....T",
            "T........T T.......uuT",
            "T.F...r..T T.x..o....T",
            "T......... T......  .T",
            "T.........=d......  .T",
            "T..x...c.. T.F.......T",
            "T........T T.........T",
            "TTTTTTTTTT TTTTTTTTTTT",
        };

        static readonly string[] BigHeight =
        {
            "                      ",
            " 11111111   112222211 ",
            " 11111111   112222211 ",
            " 11111111   111111111 ",
            " 11111111   111111111 ",
            " 11111111   111111111 ",
            " 11111111             ",
            " 11111111   111111111 ",
            " 11111111   111111111 ",
            " 00000000   000000000 ",
            " 00000000   000000000 ",
            " 00000000   000000000 ",
            " 000000000  000000  0 ",
            " 0000000000 000000  0 ",
            " 000000000  000000000 ",
            " 00000000   000000000 ",
            "                      ",
        };

        const float Step = 0.96f, FigureScale = 1.3f;
        static bool dark;   // the cell being built is in a zone not yet opened
        static readonly Color Unseen = new Color(0.1f, 0.09f, 0.13f);
        static System.Random rng;

        static GameObject Put(string name, Vector3 at, float yaw = 0f)
        {
            var m = AssetDatabase.LoadAssetAtPath<GameObject>(name.Contains("/") ? name : "Assets/Art/Props/" + name + ".fbx");
            if (m == null) { Debug.LogWarning("VoidShot: missing " + name); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(m);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation);
            if (dark)
            {
                var block = new MaterialPropertyBlock();
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    r.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", Unseen);
                    r.SetPropertyBlock(block);
                }
            }
            return go;
        }

        static bool IsWall(char c) => "TLADdK".IndexOf(c) >= 0;
        static bool IsDoor(char c) => "DdK".IndexOf(c) >= 0;
        static bool IsStair(char c) => "^v><".IndexOf(c) >= 0;

        static void Build(string[] map, string[] heights, (string fig, int x, int y)[] figures)
        {
            int w = map[0].Length, h = map.Length;
            foreach (var row in map) Debug.Assert(row.Length == w, "VoidShot: ragged map row " + row);
            char At(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? ' ' : map[h - 1 - y][x];
            int Lvl(int x, int y) => heights == null || x < 0 || y < 0 || x >= w || y >= h || !char.IsDigit(heights[h - 1 - y][x]) ? 0 : heights[h - 1 - y][x] - '0';
            float Top(int x, int y) => 0.12f + Step * Lvl(x, y);   // the floor's surface
            Vector3 Cell(int x, int y) => new Vector3(x - (w - 1) / 2f, 0f, y - (h - 1) / 2f);
            var seen = new bool[w, h];
            var queue = new System.Collections.Generic.Queue<(int, int)>();
            foreach (var (_, fx, fy) in figures) { seen[fx, fy] = true; queue.Enqueue((fx, fy)); }
            while (queue.Count > 0)
            {
                var (qx, qy) = queue.Dequeue();
                foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
                {
                    int nx = qx + dx, ny = qy + dy;
                    char n = At(nx, ny);
                    if (n == ' ' || IsWall(n) || seen[nx, ny]) continue;
                    seen[nx, ny] = true;
                    queue.Enqueue((nx, ny));
                }
            }
            bool Seen(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && seen[x, y];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = At(x, y);
                if (c == ' ') continue;
                var at = Cell(x, y);
                dark = IsWall(c) ? !(Seen(x + 1, y) || Seen(x - 1, y) || Seen(x, y + 1) || Seen(x, y - 1)) : !Seen(x, y);
                if (c == 'T' && y < h * 0.25f) c = 'L';   // cut away toward the player so we see in
                if (c == 'T' || c == 'L')
                {
                    // a wall cell is solid rock: a mass one cell square with a dark top, as tall as the highest floor beside
                    // it needs, and a face of big stone blocks on every side that looks onto floor, standing on that floor
                    bool low = c == 'L';
                    float high = 0.12f;
                    foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (1, 0), (-1, 0) })
                        if (At(x + dx, y + dy) != ' ' && !IsWall(At(x + dx, y + dy))) high = Mathf.Max(high, Top(x + dx, y + dy));
                    var m = Put(low ? "MassLow" : "MassTall", at);
                    if (m != null) m.transform.localScale = new Vector3(1f, (high - 0.12f + (low ? 0.74f : 1.94f)) / (low ? 0.74f : 1.94f), 1f);
                    foreach (var (dx, dy, yawF) in new[] { (0, -1, 0f), (0, 1, 180f), (1, 0, -90f), (-1, 0, 90f) })
                    {
                        char n = At(x + dx, y + dy);
                        if (n == ' ' || IsWall(n)) continue;
                        float floorTop = Top(x + dx, y + dy);
                        var side = at + new Vector3(dx * 0.5f, floorTop, dy * 0.5f);
                        Put(low ? "FaceLow" : "FaceTall" + (1 + (x + y) % 2), side, yawF);
                        if (!low && dy == -1)   // on a face toward the player: torches, now and then a banner or chains
                        {
                            double roll = rng.NextDouble();
                            var front = at + new Vector3(0f, floorTop - 0.12f, -0.57f);
                            if (roll < 0.4) { Put("Torch", front + Vector3.up * 1.3f, 180f); Fire(front + new Vector3(0f, 1.8f, -0.28f), 0.4f); }
                            else if (roll < 0.58) Put("Banner", front + Vector3.up * 0.55f, 180f);
                            else if (roll < 0.72) Put("Chains", front + Vector3.up * 1.6f, 180f);
                        }
                    }
                }
                else if (IsDoor(c))
                {
                    int lv = Mathf.Max(Mathf.Max(Lvl(x + 1, y), Lvl(x - 1, y)), Mathf.Max(Lvl(x, y + 1), Lvl(x, y - 1)));
                    for (int k = 0; k < lv * 2; k++) Put("Plinth", at + Vector3.up * 0.48f * k);
                    bool alongX = IsWall(At(x + 1, y)) || IsWall(At(x - 1, y));
                    Put(c == 'K' ? "LockedDoor" : "InnerDoor", at + Vector3.up * (Step * lv + 0.12f), alongX ? 0f : 90f);
                }
                else if (c == 'A') Put("Arch", at);
                else
                {
                    int lvl = Lvl(x, y);
                    for (int k = 0; k < lvl * 2; k++) Put("Plinth", at + Vector3.up * 0.48f * k);
                    var floorAt = at + Vector3.up * Step * lvl;
                    var top = floorAt + Vector3.up * 0.12f;
                    if (IsStair(c)) Put("StairsTall", floorAt, c == '^' ? 180f : c == 'v' ? 0f : c == '>' ? -90f : 90f);
                    else if (c == ',') Put("Planks", floorAt);
                    else if (c == 'u') Put("Puddle", floorAt, rng.Next(4) * 90f);
                    else if (c == '=') Put("Bridge", floorAt, 90f);
                    else
                    {
                        Put("Tile" + ((x + y) % 4), floorAt);
                        if (c == 'P') Put("Pillar", floorAt);
                        if (c == 'F') { Put("Brazier", top); Fire(top + Vector3.up * 1.1f); }
                        if (c == 'c') Put("Crate", top + new Vector3(0.1f, 0f, 0.1f), rng.Next(40) - 20);
                        if (c == 'o') Put("Barrel", top);
                        if (c == 'x') Put("Bones", top, rng.Next(360));
                        if (c == 'r') Put("Rubble", top, rng.Next(360));
                        if (c == 'k') Put("Key", top, 30f);
                    }
                }
                if (c != '=')
                {
                    Put("EdgeRock" + (1 + rng.Next(3)), at, rng.Next(4) * 90f);
                    if (rng.NextDouble() < 0.4) Put("EdgeRock" + (1 + rng.Next(3)), at + Vector3.down * 0.35f, rng.Next(4) * 90f);
                }
            }
            for (int k = 0; k < 18; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = w * 0.6f + (float)rng.NextDouble() * 4f;
                Put("FloatRock" + (1 + rng.Next(2)), new Vector3(Mathf.Cos(a) * r, -1f - (float)rng.NextDouble() * 3f, Mathf.Sin(a) * r * 0.75f), rng.Next(360));
            }
            dark = false;
            foreach (var (fig, x, y) in figures)
            {
                var f = Put("Assets/Art/Figures/" + fig + ".fbx", Cell(x, y) + Vector3.up * Top(x, y), 0f);   // no base: the user's call
                if (f != null) f.transform.localScale = Vector3.one * FigureScale;
            }
        }

        public static void Take()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-shotdir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Screenshots";
            Directory.CreateDirectory(dir);
            Shot(Small, null, new[] { ("Warrior", 3, 1), ("Thief", 2, 2), ("Priestess", 5, 1) }, 1f, Vector3.zero, Path.Combine(dir, "level_small.png"));
            var party = new[] { ("Warrior", 4, 4), ("Thief", 2, 3), ("Priestess", 5, 2) };
            Shot(Big, BigHeight, party, 1f, Vector3.zero, Path.Combine(dir, "level_big.png"));
            Shot(Big, BigHeight, party, 0.5f, new Vector3(-3f, 0f, 1f), Path.Combine(dir, "level_big_close.png"));
        }

        static void Shot(string[] map, string[] heights, (string, int, int)[] figures, float zoom, Vector3 focus, string path)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            rng = new System.Random(7);
            Build(map, heights, figures);
            Lights();
            Master(map[0].Length, map.Length);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Hex("#1E1426");
            cam.fieldOfView = 40f;
            cam.farClipPlane = 300f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var bounds = new Bounds(focus, new Vector3(map[0].Length * 1.25f + 1f, 0f, map.Length * 1.25f + 1f)); // room for the yaw and the walls
            const int W = 1920, H = 1080;
            cam.aspect = (float)W / H;
            var rot = Quaternion.Euler(46f, 18f, 0f);
            cam.transform.SetPositionAndRotation(bounds.center - rot * Vector3.forward * TableCamera.FitDistance(bounds, 40f, cam.aspect, 46f) * zoom, rot);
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
            if (dark) return;   // an unopened zone's fires aren't lit yet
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
