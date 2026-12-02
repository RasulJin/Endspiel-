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
    //   floors: . stone   , planks   " dirt and grass   ^ raised ledge (+0.5 m)   s stairs up to the ledge beyond   = plank bridge
    //   walls:  T tall   B tall broken   W wall   L low   A arch   D door (exit)   P pillar
    //   on a stone floor: F brazier   c crate   o barrel   k bush   r rubble        space: nothing (the void)
    public static class VoidShot
    {
        static readonly string[] Small =
        {
            "   TTDTT ",
            "   T.F.T ",
            "TTBT...B ",
            "T..A..cT ",
            "T\"\"T,,,W ",
            "T\"k.,,.L ",
            "L...,,.L ",
            "LL..LLL  ",
        };

        static readonly string[] Big =
        {
            "TTTTTBTT        ",
            "T..F...T  TTDTTT",
            "T.^^^..T  T..F.T",
            "T.^^^..B  T....T",
            "T.sss..TTTT.c..B",
            "T......A......oT",
            "T.c....TTTT....T",
            "B..r...T  T\"\"..T",
            "T,,,,,,T  T\"k\".L",
            "L,,,,,,=====..\"L",
            "L....kLL  L....L",
            "LL..LLL   LL.LLL",
        };

        const float Ledge = 0.48f;
        static System.Random rng;

        static GameObject Put(string name, Vector3 at, float yaw = 0f)
        {
            var m = AssetDatabase.LoadAssetAtPath<GameObject>(name.Contains("/") ? name : "Assets/Art/Props/" + name + ".fbx");
            if (m == null) { Debug.LogWarning("VoidShot: missing " + name); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(m);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation);
            return go;
        }

        static bool IsWall(char c) => "TBWLAD".IndexOf(c) >= 0;

        static void Build(string[] map, (string fig, int x, int y)[] figures)
        {
            int w = map[0].Length, h = map.Length;
            foreach (var row in map) Debug.Assert(row.Length == w, "VoidShot: ragged map row " + row);
            char At(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? ' ' : map[h - 1 - y][x];
            Vector3 Cell(int x, int y) => new Vector3(x - (w - 1) / 2f, 0f, y - (h - 1) / 2f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = At(x, y);
                if (c == ' ') continue;
                var at = Cell(x, y);
                bool vertical = IsWall(At(x, y + 1)) || IsWall(At(x, y - 1));
                bool horizontal = IsWall(At(x + 1, y)) || IsWall(At(x - 1, y));
                float yaw = vertical && !horizontal ? 90f : 0f;
                string floor = "Tile" + ((x + y) % 4);
                if ("TBW".IndexOf(c) >= 0)   // cut away toward the player: low walls near, medium in the middle, tall only far
                    c = y < h * 0.34f ? 'L' : y < h * 0.62f ? (c == 'B' ? 'b' : 'W') : c;
                switch (c)
                {
                    case 'T': Put("WallTall", at, yaw); break;
                    case 'B': Put("WallTallBroken", at, yaw); break;
                    case 'W': Put("Wall", at, yaw); break;
                    case 'L': Put("WallLow", at, yaw); break;
                    case 'A': Put("Arch", at, yaw); break;
                    case 'D': Put("Door", at, 180f); break;
                    case 'P': Put("Pillar", at); break;
                    case ',': Put("Planks", at); break;
                    case '"': Put("Dirt" + (1 + (x * 7 + y) % 2), at, rng.Next(4) * 90f); break;
                    case '^': Put("Raised", at); break;
                    case 's': Put("Stairs", at, 180f); break;
                    case '=': Put("Bridge", at + Vector3.up * 0.0f, 90f); break;
                    case 'b': Put("WallBroken", at, yaw); break;
                    default:
                        Put(floor, at);
                        var top = at + Vector3.up * 0.12f;
                        if (c == 'F') { Put("Brazier", top); Fire(top + Vector3.up * 1.1f); }
                        if (c == 'c') Put("Crate", top + new Vector3(0.1f, 0f, 0.1f), rng.Next(40) - 20);
                        if (c == 'o') Put("Barrel", top);
                        if (c == 'k') Put("Bush" + (1 + rng.Next(2)), top, rng.Next(360));
                        if (c == 'r') Put("Rubble", top, rng.Next(360));
                        break;
                }
                if (c != '=')
                {
                    Put("EdgeRock" + (1 + rng.Next(3)), at, rng.Next(4) * 90f);
                    if (rng.NextDouble() < 0.4) Put("EdgeRock" + (1 + rng.Next(3)), at + Vector3.down * 0.35f, rng.Next(4) * 90f);
                }
                // a banner now and then on a far wall's face
                if (c == 'T' && At(x, y - 1) == '.' && rng.NextDouble() < 0.35) Put("Banner", at + new Vector3(0f, 0.6f, -0.5f), 180f);
            }
            for (int k = 0; k < 16; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = w * 0.6f + (float)rng.NextDouble() * 4f;
                Put("FloatRock" + (1 + rng.Next(2)), new Vector3(Mathf.Cos(a) * r, -1f - (float)rng.NextDouble() * 3f, Mathf.Sin(a) * r * 0.75f), rng.Next(360));
            }
            foreach (var (fig, x, y) in figures)
            {
                float lift = At(x, y) == '^' ? Ledge : 0f;
                var at = Cell(x, y) + Vector3.up * (0.12f + lift);
                Put("Base", at);
                if (fig != null) Put("Assets/Art/Figures/" + fig + ".fbx", at + Vector3.up * 0.11f, 180f);
            }
        }

        public static void Take()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-shotdir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Screenshots";
            Directory.CreateDirectory(dir);
            Shot(Small, new[] { ("Warrior", 3, 1), ("Thief", 2, 2), ("Priestess", 5, 1), ((string)null, 5, 5) }, 6f, Path.Combine(dir, "level_small.png"));
            Shot(Big, new[] { ("Warrior", 3, 1), ("Thief", 2, 3), ("Priestess", 4, 2), ((string)null, 3, 9), ((string)null, 12, 8) }, 6f, Path.Combine(dir, "level_big.png"));
        }

        static void Shot(string[] map, (string, int, int)[] figures, float margin, string path)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            rng = new System.Random(7);
            Build(map, figures);
            Lights();
            Master(map[0].Length, map.Length);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Hex("#2E1A30");
            cam.fieldOfView = 40f;
            cam.farClipPlane = 300f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var bounds = new Bounds(Vector3.zero, new Vector3(map[0].Length * 1.25f + 1f, 0f, map.Length * 1.25f + 1f)); // room for the yaw and the walls
            const int W = 1920, H = 1080;
            cam.aspect = (float)W / H;
            var rot = Quaternion.Euler(52f, 20f, 0f);
            cam.transform.SetPositionAndRotation(bounds.center - rot * Vector3.forward * TableCamera.FitDistance(bounds, 40f, cam.aspect, 52f), rot);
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
            foreach (var sx in new[] { -1f, 1f })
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

        static void Fire(Vector3 at)
        {
            var l = new GameObject("Fire").AddComponent<Light>();
            l.type = LightType.Point;
            l.color = Palette.Candle;
            l.intensity = 1.8f;
            l.range = 5f;
            l.shadows = LightShadows.Soft;
            l.transform.position = at;
            var flame = new GameObject("Flame", typeof(MeshFilter), typeof(MeshRenderer));
            flame.transform.position = at + Vector3.up * 0.05f;
            flame.transform.localScale = new Vector3(0.55f, 0.7f, 1f);
            flame.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var r = flame.GetComponent<MeshRenderer>();
            r.sharedMaterial = Tavern.Flame();
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void Lights()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.AmbientSky * 0.8f;
            RenderSettings.ambientEquatorColor = Palette.AmbientEquator * 0.8f;
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = Palette.Hex("#2E1A30");
            RenderSettings.fogDensity = 0.015f;
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = Palette.Hex("#D8B8D0");
            key.intensity = 0.55f;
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
            adjust.postExposure.Override(0.5f);
            adjust.contrast.Override(8f);
            adjust.saturation.Override(14f);
        }
    }
}
