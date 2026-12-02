using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Jam.Editor
{
    // Fills Resources/ArtLibrary.asset with every model in Assets/Art/Props and Assets/Art/Figures (ProjectSetup runs it;
    // run again after exporting new parts from Blender):  unity run <project> -- -executeMethod Jam.Editor.ArtLibrarySync.Run
    public static class ArtLibrarySync
    {
        const string Path = "Assets/Resources/ArtLibrary.asset";
        static readonly string[] Folders = { "Assets/Art/Props", "Assets/Art/Figures" };

        public static void Run()
        {
            AssetDatabase.Refresh();
            var library = AssetDatabase.LoadAssetAtPath<ArtLibrary>(Path);
            if (library == null)
            {
                Directory.CreateDirectory("Assets/Resources");
                library = ScriptableObject.CreateInstance<ArtLibrary>();
                AssetDatabase.CreateAsset(library, Path);
            }
            library.models = AssetDatabase.FindAssets("t:Model", Folders.Where(AssetDatabase.IsValidFolder).ToArray())
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, System.StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<GameObject>).Where(m => m != null).ToArray();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log($"ArtLibrarySync: {library.models.Length} models");
        }
    }
}
