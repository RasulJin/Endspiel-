using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Jam.Editor
{
    // The project settings the tavern's light needs, set from code (ProjectSetup.Run calls it):
    // SSAO on the game's URP renderer; the depth texture soft particles fade against; point-light shadows at 512 a face, so the
    // two shadowed fires' 12 faces fit the 2048 atlas and URP need not halve them (a light's own tier can't be set outside
    // Play Mode, where BoardShot renders); the sky and effect shaders always in a build (their materials are made at runtime,
    // so nothing else pulls them in); exponential fog kept in a build (the Table scene is empty until TableBootstrap fills it, so
    // automatic fog stripping would drop it).
    public static class RendererSetup
    {
        const string RendererPath = "Assets/Settings/PC_Renderer.asset", PipelinePath = "Assets/Settings/PC_RPAsset.asset";
        static readonly string[] Shaders = { "Assets/Shaders/AshenSky.shader", "Assets/Shaders/AshenFx.shader", "Assets/Shaders/AshenLit.shader" };

        public static void Run()
        {
            Ssao(AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath));

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            pipeline.supportsCameraDepthTexture = true;
            var tiers = new SerializedObject(pipeline); // High is the tier a light gets by default
            tiers.FindProperty("m_AdditionalLightsShadowResolutionTierHigh").intValue = 512;
            tiers.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);

            var graphics = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var always = graphics.FindProperty("m_AlwaysIncludedShaders");
            // the game's own shaders, plus URP Unlit, which the fog of war, the exit beam and the move outline make at runtime
            foreach (var shader in Shaders.Select(AssetDatabase.LoadAssetAtPath<Shader>).Append(Shader.Find("Universal Render Pipeline/Unlit")))
            {
                if (Enumerable.Range(0, always.arraySize).Any(i => always.GetArrayElementAtIndex(i).objectReferenceValue == shader)) continue;
                always.InsertArrayElementAtIndex(always.arraySize);
                always.GetArrayElementAtIndex(always.arraySize - 1).objectReferenceValue = shader;
            }
            graphics.FindProperty("m_FogStripping").intValue = 1; // custom: keep what is ticked
            graphics.FindProperty("m_FogKeepExp").boolValue = true;
            graphics.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("RendererSetup: SSAO, depth texture, 512 point-light shadows, always-included shaders, exponential fog kept");
        }

        // The renderer's SSAO, added if it has none, on, and tuned: it darkens only the ambient fill in the shade (AshenLit).
        public static void Ssao(UniversalRendererData renderer)
        {
            var ssao = renderer.rendererFeatures.OfType<ScreenSpaceAmbientOcclusion>().FirstOrDefault();
            if (ssao == null)
            {
                ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ssao.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(ssao, renderer);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out _, out long id);
                var data = new SerializedObject(renderer);
                foreach (var (list, value) in new[] { ("m_RendererFeatures", (Object)ssao), ("m_RendererFeatureMap", null) })
                {
                    var p = data.FindProperty(list);
                    p.InsertArrayElementAtIndex(p.arraySize);
                    var e = p.GetArrayElementAtIndex(p.arraySize - 1);
                    if (value != null) e.objectReferenceValue = value;
                    else e.longValue = id;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            ssao.SetActive(true);
            var settings = new SerializedObject(ssao);
            settings.FindProperty("m_Settings.Intensity").floatValue = 0.5f;
            settings.FindProperty("m_Settings.Radius").floatValue = 0.3f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(renderer);
        }
    }
}
