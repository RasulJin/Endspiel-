using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Jam.Editor
{
    // Board and prop models (Tools/Blender, painted into vertex colours) keep their colours, share one AshenLit material with
    // _VERTEX_COLOR, carry smoothed normals in UV3 for the ink outline Figurines
    // (Assets/Art/Hero, Meshy, textured FBX) keep their submeshes and vertices and get an AshenLit material of their own
    // (<name>.mat beside them) reading the texture named after them (<name>*.png), no vertex colour, smoothed normals in UV3,
    // and are listed too. Character models import as Humanoid.
    public class ModelImport : AssetPostprocessor
    {
        const string MaterialPath = "Assets/Art/AshenLitVertex.mat", ShaderPath = "Assets/Shaders/AshenLit.shader";
        static readonly string[] Folders = { "Assets/Art/Props", "Assets/Art/Figures" };
        const string HeroFolder = "Assets/Art/Hero";
        static readonly string[] Listed = Folders.Append(HeroFolder).ToArray();

        static bool Painted(string path) => In(Folders, path);
        static bool InLibrary(string path) => In(Listed, path);
        static bool Hero(string path) => In(new[] { HeroFolder }, path);
        static string HeroMaterial(string model) => Path.ChangeExtension(model, ".mat");
        // A hero's texture can read paler than the painted masonry round it in the game's light; its base colour tints it into
        // the scene (the statue toward wall_stone).
        static readonly Dictionary<string, Color> HeroTint = new();
        static bool In(string[] folders, string path) =>
            folders.Any(f => path.StartsWith(f + "/")) && path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            var model = (ModelImporter)assetImporter;
            if (Hero(assetPath))
            {
                model.materialImportMode = ModelImporterMaterialImportMode.None;
                model.animationType = ModelImporterAnimationType.None;
                model.importAnimation = false;
                model.importCameras = model.importLights = false;
                context.DependsOnArtifact(HeroMaterial(assetPath));
                return;
            }
            if (!Painted(assetPath)) return;
            model.bakeAxisConversion = true; // Blender's axes baked into the mesh: identity transforms in Unity
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.animationType = ModelImporterAnimationType.None;
            model.importAnimation = false;
            model.importCameras = model.importLights = model.importBlendShapes = false;
            context.DependsOnArtifact(MaterialPath);
        }

        void OnPostprocessModel(GameObject root)
        {
            if (Hero(assetPath))
            {
                var heroMaterial = AssetDatabase.LoadAssetAtPath<Material>(HeroMaterial(assetPath));
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var filter = r.GetComponent<MeshFilter>();
                    var mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : filter != null ? filter.sharedMesh : null;
                    if (mesh == null) continue;
                    SmoothNormalsToUV3(mesh);
                    if (heroMaterial != null) r.sharedMaterials = Enumerable.Repeat(heroMaterial, mesh.subMeshCount).ToArray();
                }
                return;
            }
            if (!Painted(assetPath)) return;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh.subMeshCount > 1) // one submesh per palette material from Blender; the colours are in the vertices
                {
                    var all = mesh.triangles;
                    mesh.subMeshCount = 1;
                    mesh.triangles = all;
                }
                SmoothNormalsToUV3(mesh);
            }
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material != null)
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                    r.sharedMaterials = new[] { material };
        }

        // The outline pushes the hull out along these: one normal per position, so hard edges don't open gaps in the ink.
        static void SmoothNormalsToUV3(Mesh mesh)
        {
            var v = mesh.vertices;
            var n = mesh.normals;
            var sum = new Dictionary<Vector3, Vector3>();
            for (int i = 0; i < v.Length; i++)
                sum[v[i]] = (sum.TryGetValue(v[i], out var s) ? s : Vector3.zero) + n[i];
            mesh.SetUVs(3, v.Select(p => sum[p].normalized).ToList());
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(p => InLibrary(p) || p.StartsWith(HeroFolder + "/") || p == ShaderPath || p == MaterialPath)) return;
            if (SyncMaterial(imported.Contains(ShaderPath)))
                foreach (var p in Models(Folders)) AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
            if (imported.Any(p => p.StartsWith(HeroFolder + "/") && !p.EndsWith(".mat")) || imported.Contains(ShaderPath))
                foreach (var p in Models(new[] { HeroFolder }))
                    if (SyncHeroMaterial(p)) AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
        }

        static string[] Models(string[] within)
        {
            var folders = within.Where(AssetDatabase.IsValidFolder).ToArray();
            return folders.Length == 0 ? new string[0] : AssetDatabase.FindAssets("t:Model", folders)
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => In(within, p)).OrderBy(p => p, System.StringComparer.Ordinal).ToArray();
        }

        // The shared material is the shader's defaults plus _VERTEX_COLOR, always: made when missing, and reset to the
        // defaults whenever the shader is imported, so the shader is the one place to tune them (its GUID stays). True if it
        // was made (models imported before it existed need a re-import).
        static bool SyncMaterial(bool shaderChanged)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null) return false;
            bool missing = !File.Exists(MaterialPath);
            var material = missing ? new Material(shader) { name = "AshenLitVertex" } : AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null || (!missing && !shaderChanged)) return false;
            if (!missing)
            {
                var defaults = new Material(shader);
                material.CopyPropertiesFromMaterial(defaults);
                Object.DestroyImmediate(defaults);
            }
            material.SetFloat("_VertexColor", 1f);
            material.EnableKeyword("_VERTEX_COLOR");
            if (missing) AssetDatabase.CreateAsset(material, MaterialPath);
            else
            {
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            return missing;
        }

        // A hero's own material: the shader's defaults, no vertex colour, its texture as _BaseMap, its tint as _BaseColor. True
        // if it was made or changed (the model then needs a re-import to take it).
        static bool SyncHeroMaterial(string model)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null) return false;
            string name = Path.GetFileNameWithoutExtension(model), path = HeroMaterial(model);
            var texture = AssetDatabase.FindAssets("t:Texture2D " + name, new[] { HeroFolder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p).StartsWith(name)).OrderBy(p => p, System.StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<Texture2D>).FirstOrDefault();
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool made = material == null;
            if (made) material = new Material(shader) { name = name };
            var tint = HeroTint.TryGetValue(name, out var c) ? c : Color.white;
            if (!made && material.shader == shader && material.GetTexture("_BaseMap") == texture && material.GetColor("_BaseColor") == tint) return false;
            material.shader = shader;
            material.SetFloat("_VertexColor", 0f);
            material.DisableKeyword("_VERTEX_COLOR");
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", tint);
            if (made) AssetDatabase.CreateAsset(material, path);
            else
            {
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }
            return true;
        }
    }
}
