using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Jam.Editor
{
    // Art preview of a level diorama floating in the void (docs/art-refs/05-level-void.png), built from the Blender kit:
    //   unity run <project> -- -executeMethod Jam.Editor.VoidShot.Take -shotdir <dir>
    // Map legend (row 0 = the player's side): T tall wall, B broken tall wall, W wall, L low wall, A arch, D door,
    // P pillar, F brazier, . floor, space = nothing.
    public static class VoidShot
    {
        static readonly string[] Map =
        {
            "TTBTTDTTBT",
            "T...F....T",
            "T........B",
            "WWW.A.WWWW",
            "T........T",
            "B.....F..T",
            "L........L",
            "LLL....LLL",
        };

        static GameObject Put(string name, Vector3 at, float yaw = 0f, Transform parent = null)
        {
            var m = AssetDatabase.LoadAssetAtPath<GameObject>(name.Contains("/") ? name : "Assets/Art/Props/" + name + ".fbx");
            if (m == null) { Debug.LogWarning("VoidShot: missing " + name); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(m, parent);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation);
            return go;
        }

        public static void Take()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-shotdir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Screenshots";
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            int w = Map[0].Length, h = Map.Length;
            var rng = new System.Random(7);
            Vector3 Cell(int x, int y) => new Vector3(x - (w - 1) / 2f, 0f, y - (h - 1) / 2f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = Map[h - 1 - y][x];
                if (c == ' ') continue;
                var at = Cell(x, y);
                float yaw = (x == 0 || x == w - 1) && y > 0 && y < h - 1 ? 90f : 0f;
                switch (c)
                {
                    case 'T': Put("WallTall", at, yaw); break;
                    case 'B': Put("WallTallBroken", at, yaw); break;
                    case 'W': Put("Wall", at, yaw); break;
                    case 'L': Put("WallLow", at, yaw); break;
                    case 'A': Put("Arch", at); break;
                    case 'D': Put("Door", at, 180f); break;
                    case 'P': Put("Pillar", at); break;
                    case 'F': Put("Tile" + ((x + y) % 4), at); Put("Brazier", at + Vector3.up * 0.12f); Fire(at + Vector3.up * 1.2f); break;
                    default: Put("Tile" + ((x + y) % 4), at); break;
                }
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                Put("EdgeRock" + (1 + rng.Next(3)), at, rng.Next(4) * 90f);
                if (!edge && rng.NextDouble() < 0.5) Put("EdgeRock" + (1 + rng.Next(3)), at + Vector3.down * 0.3f, rng.Next(4) * 90f);
            }
            Put("Banner", Cell(3, h - 1) + new Vector3(0f, 0.5f, -0.5f), 180f);
            Put("Banner", Cell(7, h - 1) + new Vector3(0f, 0.5f, -0.5f), 180f);
            for (int k = 0; k < 14; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = 7f + (float)rng.NextDouble() * 4f;
                Put("FloatRock" + (1 + rng.Next(2)), new Vector3(Mathf.Cos(a) * r, -1f - (float)rng.NextDouble() * 3f, Mathf.Sin(a) * r * 0.8f), rng.Next(360));
            }
            var heroes = new[] { ("Warrior", 3, 1), ("Thief", 4, 1), ("Priestess", 5, 1) };
            foreach (var (name, x, y) in heroes)
            {
                Put("Base", Cell(x, y) + Vector3.up * 0.12f, 0f);
                Put("Assets/Art/Figures/" + name + ".fbx", Cell(x, y) + Vector3.up * 0.23f, 180f);
            }
            Put("Base", Cell(3, 6) + Vector3.up * 0.12f);
            Put("Base", Cell(7, 5) + Vector3.up * 0.12f);

            Lights();
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Hex("#2E1A30");
            cam.fieldOfView = 40f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var bounds = new Bounds(Vector3.zero, new Vector3(w + 2f, 0f, h + 2f));
            const int W = 1920, H = 1080;
            cam.aspect = (float)W / H;
            var rot = Quaternion.Euler(55f, 0f, 0f);
            cam.transform.SetPositionAndRotation(bounds.center - rot * Vector3.forward * TableCamera.FitDistance(bounds, 40f, cam.aspect, 55f), rot);
            var rt = new RenderTexture(W, H, 24);
            cam.targetTexture = rt;
            cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, "void.png"), tex.EncodeToPNG());
            Debug.Log("VoidShot: " + Path.Combine(dir, "void.png"));
        }

        static void Fire(Vector3 at)
        {
            var l = new GameObject("Fire").AddComponent<Light>();
            l.type = LightType.Point;
            l.color = Palette.Candle;
            l.intensity = 1.6f;
            l.range = 5f;
            l.shadows = LightShadows.Soft;
            l.transform.position = at;
        }

        static void Lights()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.AmbientSky * 0.7f;
            RenderSettings.ambientEquatorColor = Palette.AmbientEquator * 0.7f;
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = Palette.Hex("#2E1A30");
            RenderSettings.fogDensity = 0.02f;
            var moon = new GameObject("Key").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = Palette.Hex("#C9A0C8");
            moon.intensity = 0.45f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(50f, 150f, 0f);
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
            adjust.postExposure.Override(0.4f);
            adjust.contrast.Override(8f);
            adjust.saturation.Override(12f);
        }
    }
}
