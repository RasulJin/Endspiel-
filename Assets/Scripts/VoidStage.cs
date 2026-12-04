using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Jam
{
    // The void round a level: dim cool light with warm fires doing the rest, fog, the grade; round a battle hall also glows in
    // the dark below and behind it and embers in the air. A hall's [theme] may set: void, sky, equator, ground (ambient), key,
    // keyLight, haze, ember, exposure.
    public static class VoidStage
    {
        public static readonly Color Void = Palette.Hex("#1E1426");

        public static void Build(Transform root, LevelView level)
        {
            var map = level.Map;
            float Number(string key, float fallback) =>
                map.Theme.TryGetValue(key, out var v) ? float.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : fallback;
            float ambient = map.IsHall ? 2f : 1f;   // every room of a hall is seen well
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.Theme(map, "sky", "#5A5878") * ambient;
            RenderSettings.ambientEquatorColor = Palette.Theme(map, "equator", "#3E3A52") * ambient;
            RenderSettings.ambientGroundColor = Palette.Theme(map, "ground", "#2A1E2A") * ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = Palette.Theme(map, "void", "#1E1426");
            RenderSettings.fogDensity = 0.015f;
            RenderSettings.skybox = null;

            var key = new GameObject("Key").AddComponent<Light>();
            key.transform.SetParent(root, false);
            key.type = LightType.Directional;
            key.color = Palette.Theme(map, "key", "#8E9CC8");
            key.intensity = Number("keyLight", map.IsHall ? 0.9f : 0.45f);
            key.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(50f, 150f, 0f);

            var volume = new GameObject("Post").AddComponent<Volume>();
            volume.transform.SetParent(root, false);
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = profile;
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.1f);
            bloom.intensity.Override(0.6f);
            profile.Add<Vignette>().intensity.Override(map.IsHall ? 0.32f : 0.4f);
            var adjust = profile.Add<ColorAdjustments>();
            exposure = adjust;
            exposureBase = Number("exposure", 0.8f);
            Brighten();
            adjust.contrast.Override(8f);
            adjust.saturation.Override(14f);

            if (!map.IsHall) return;
            Haze(root, level, Palette.Theme(map, "haze", "#5A2E5E"));
            Embers(root, level, Palette.Theme(map, "ember", "#FF9A4A"));
            level.Lit(key);
            if (UnityEngine.Camera.main != null) UnityEngine.Camera.main.backgroundColor = RenderSettings.fogColor;
        }

        static ColorAdjustments exposure;
        static float exposureBase;

        // The brightness chosen in the settings.
        public static void Brighten() { if (exposure != null) exposure.postExposure.Override(exposureBase + Settings.Brightness); }

        public static Material Dot(Color color, float intensity, float soft = 2f)
        {
            var m = new Material(Shader.Find("AshenGambit/Fx")) { name = "Glow" };
            m.SetFloat("_Shape", 0f);
            m.SetColor("_Color", color);
            m.SetFloat("_Intensity", intensity);
            m.SetFloat("_Softness", 1f);
            m.SetFloat("_SoftDistance", soft);
            m.SetFloat("_Additive", 1f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            return m;
        }

        // Soft glows: wide ones under the hall, upright ones behind the far wall that its towers stand out against.
        static void Haze(Transform root, LevelView level, Color color)
        {
            Material low = Dot(color, 0.16f), back = Dot(color, 0.35f);
            float w = level.Map.Width, h = level.Map.Height;
            void Card(Material mat, Vector3 at, Quaternion turn, float x, float y)
            {
                var go = new GameObject("Haze", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(level.transform.position + at, turn);
                go.transform.localScale = new Vector3(x, y, 1f);
                go.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            var flat = Quaternion.Euler(90f, 0f, 0f);
            Card(low, new Vector3(0f, -9f, 0f), flat, w * 2.6f, h * 2.6f);
            Card(low, new Vector3(-w * 0.55f, -6f, h * 0.2f), flat, w * 1.1f, h * 1.2f);
            Card(low, new Vector3(w * 0.55f, -6f, -h * 0.1f), flat, w * 1.1f, h * 1.2f);
            Card(back, new Vector3(0f, 4f, h * 0.5f + 5f), Quaternion.identity, w * 2.2f, 24f);
        }

        static void Embers(Transform root, LevelView level, Color color)
        {
            var go = new GameObject("Embers");
            go.transform.SetParent(root, false);
            go.transform.position = level.BoardCentre;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 10f;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            main.startColor = color;
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 14f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(level.Map.Width, 1f, level.Map.Height);
            var rise = ps.velocityOverLifetime;
            rise.enabled = true;
            rise.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            rise.y = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            rise.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.15f, 1f), new Keyframe(1f, 0f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Dot(Color.white, 1.6f, 0.1f);
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        public static void Camera(Camera cam)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fog ? RenderSettings.fogColor : Void;   // Build sets the fog first
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }
    }
}
