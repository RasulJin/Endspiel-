using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Jam
{
    // The void round a level: dim cool light with warm fires doing the rest, plum fog, the grade, and the Master's giant
    // mechanical hand reaching in from the dark over the level's far-left corner.
    public static class VoidStage
    {
        public static readonly Color Void = Palette.Hex("#1E1426");

        public static void Build(Transform root, LevelView level)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.Hex("#5A5878");
            RenderSettings.ambientEquatorColor = Palette.Hex("#3E3A52");
            RenderSettings.ambientGroundColor = Palette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = Void;
            RenderSettings.fogDensity = 0.015f;
            RenderSettings.skybox = null;

            var key = new GameObject("Key").AddComponent<Light>();
            key.transform.SetParent(root, false);
            key.type = LightType.Directional;
            key.color = Palette.Hex("#8E9CC8");
            key.intensity = 0.45f;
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
            profile.Add<Vignette>().intensity.Override(0.4f);
            var adjust = profile.Add<ColorAdjustments>();
            adjust.postExposure.Override(0.8f);
            adjust.contrast.Override(8f);
            adjust.saturation.Override(14f);

            int w = level.Map.Width, h = level.Map.Height;
            var hand = level.Put("MasterHand", level.transform.position + new Vector3(-w * 0.55f, 5.5f, h * 0.55f));
            if (hand != null)
            {
                hand.transform.localScale = Vector3.one * 5f;
                hand.transform.rotation = Quaternion.Euler(-20f, 130f, -15f) * hand.transform.rotation;
                LevelView.Tint(hand, new Color(0.5f, 0.45f, 0.5f));   // sunk in the void's dark: dimmer than the lit level
            }
        }

        public static void Camera(Camera cam)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Void;
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }
    }
}
