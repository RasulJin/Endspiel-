using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Jam
{
    // The room round the table, built from code: floor, walls with a window onto the dusk sky (AshenSky as the skybox), the
    // table under the map, one candle at its edge (flame card, flickering amber light that casts the shadows), the dusk's light
    // through the window, plum fog and the post-processing of AshenGambit's courtyard (Atmosphere.Post).
    public static class Tavern
    {
        public const float FogDensity = 0.03f, CandleIntensity = 3f, CandleRange = 14f;
        const int IgnoreRaycast = 2;

        public static void Build(Transform root, Bounds board)
        {
            var room = new GameObject("Tavern").transform;
            room.SetParent(root, false);
            float tableY = board.min.y - 0.05f;
            Box(room, "Table", new Vector3(board.center.x, tableY - 0.15f, board.center.z), new Vector3(board.size.x + 3f, 0.3f, board.size.z + 3f), Palette.TableWood);
            Box(room, "Map", new Vector3(board.center.x, tableY + 0.01f, board.center.z), new Vector3(board.size.x + 0.4f, 0.02f, board.size.z + 0.4f), Palette.Map);
            float floorY = tableY - 4f, w = board.size.x + 16f, d = board.size.z + 16f, h = 12f;
            Box(room, "Floor", new Vector3(board.center.x, floorY - 0.1f, board.center.z), new Vector3(w, 0.2f, d), Palette.Floor);
            var c = board.center;
            Box(room, "WallLeft", new Vector3(c.x - w / 2f, floorY + h / 2f, c.z), new Vector3(0.4f, h, d), Palette.Wall);
            Box(room, "WallRight", new Vector3(c.x + w / 2f, floorY + h / 2f, c.z), new Vector3(0.4f, h, d), Palette.Wall);
            // the back wall with a window (a gap 6 m wide, 4 m tall) onto the sky
            float back = c.z + d / 2f, winW = 6f, winBottom = floorY + 5f, winTop = winBottom + 4f;
            Box(room, "WallBackLeft", new Vector3(c.x - (w + winW) / 4f, floorY + h / 2f, back), new Vector3((w - winW) / 2f, h, 0.4f), Palette.Wall);
            Box(room, "WallBackRight", new Vector3(c.x + (w + winW) / 4f, floorY + h / 2f, back), new Vector3((w - winW) / 2f, h, 0.4f), Palette.Wall);
            Box(room, "WallBackBelow", new Vector3(c.x, (floorY + winBottom) / 2f, back), new Vector3(winW, winBottom - floorY, 0.4f), Palette.Wall);
            Box(room, "WallBackAbove", new Vector3(c.x, (winTop + floorY + h) / 2f, back), new Vector3(winW, floorY + h - winTop, 0.4f), Palette.Wall);

            Sky();
            Dusk(room, new Vector3(c.x, winBottom + 2f, back));
            Candle(room, new Vector3(board.max.x + 0.8f, tableY, board.max.z + 0.6f));
            Post(root);
            foreach (var t in room.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = IgnoreRaycast;
        }

        static void Box(Transform parent, string name, Vector3 at, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = at;
            go.transform.localScale = size;
            Kill(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = Lit(color);
        }

        // Destroy works only in Play Mode; the editor's screenshot builds the room outside it.
        public static void Kill(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        public static Material Lit(Color color)
        {
            var m = new Material(Shader.Find("AshenGambit/AshenLit")) { name = "Lit " + ColorUtility.ToHtmlStringRGB(color) };
            m.SetColor("_BaseColor", color);
            return m;
        }

        static void Sky()
        {
            var sky = new Material(Shader.Find("AshenGambit/Sky")) { name = "Sky" };
            sky.SetVector("_MoonDir", Quaternion.Euler(-8f, -20f, 0f) * Vector3.forward);
            sky.SetFloat("_MoonRadius", 5f);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.AmbientSky * 0.6f;
            RenderSettings.ambientEquatorColor = Palette.AmbientEquator * 0.6f;
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = Palette.Fog;
            RenderSettings.fogDensity = FogDensity;
        }

        // Dusk light falling in through the window, soft and low, toward the table.
        static void Dusk(Transform room, Vector3 window)
        {
            var dusk = new GameObject("DuskLight").AddComponent<Light>();
            dusk.transform.SetParent(room, false);
            dusk.type = LightType.Directional;
            dusk.color = Palette.Dusk;
            dusk.intensity = 0.6f;
            dusk.shadows = LightShadows.None;
            dusk.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -0.6f, -1f));
            RenderSettings.sun = dusk;
        }

        static void Candle(Transform room, Vector3 at)
        {
            var candle = new GameObject("Candle").transform;
            candle.SetParent(room, false);
            candle.position = at;
            var wax = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wax.name = "Wax";
            Kill(wax.GetComponent<Collider>());
            wax.transform.SetParent(candle, false);
            wax.transform.localPosition = Vector3.up * 0.35f;
            wax.transform.localScale = new Vector3(0.25f, 0.35f, 0.25f);
            wax.GetComponent<Renderer>().sharedMaterial = Lit(Palette.Hex("#E8D8B0"));

            var flame = new GameObject("Flame", typeof(MeshFilter), typeof(MeshRenderer));
            flame.transform.SetParent(candle, false);
            flame.transform.localPosition = Vector3.up * 0.9f;
            flame.transform.localScale = new Vector3(0.22f, 0.32f, 1f);
            flame.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var r = flame.GetComponent<MeshRenderer>();
            r.sharedMaterial = Flame();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            var lamp = new GameObject("CandleLight").AddComponent<Light>();
            lamp.transform.SetParent(candle, false);
            lamp.transform.localPosition = Vector3.up * 2.2f;
            lamp.type = LightType.Point;
            lamp.color = Palette.Candle;
            lamp.intensity = CandleIntensity;
            lamp.range = CandleRange;
            lamp.shadows = LightShadows.Soft;
            lamp.gameObject.AddComponent<Flicker>();
        }

        // AshenGambit's flame card (Atmosphere.Fx, shape 1).
        public static Material Flame()
        {
            var m = new Material(Shader.Find("AshenGambit/Fx")) { name = "Flame" };
            m.SetFloat("_Shape", 1f);
            m.SetColor("_Color", Color.white);
            m.SetFloat("_Intensity", 1.25f);
            m.SetFloat("_Softness", 1f);
            m.SetFloat("_SoftDistance", 0.15f);
            m.SetFloat("_Additive", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            return m;
        }

        // AshenGambit's grade (Atmosphere.Post): ACES, cool violet shade, amber light, bloom, vignette, grain.
        static void Post(Transform root)
        {
            var volume = new GameObject("Post").AddComponent<Volume>();
            volume.transform.SetParent(root, false);
            volume.isGlobal = true;
            volume.priority = 10f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Tavern";
            volume.sharedProfile = profile;
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var grade = profile.Add<ShadowsMidtonesHighlights>();
            grade.shadows.Override(new Vector4(0.94f, 0.96f, 1.1f, 0f));
            grade.highlights.Override(new Vector4(1.08f, 0.99f, 0.86f, 0f));
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.6f);
            profile.Add<Vignette>().intensity.Override(0.35f);
            profile.Add<FilmGrain>().intensity.Override(0.1f);
            var adjust = profile.Add<ColorAdjustments>();
            adjust.postExposure.Override(0.9f);
            adjust.contrast.Override(8f);
            adjust.saturation.Override(12f);
        }
    }
}
