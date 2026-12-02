using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Jam.Editor
{
    // One-time project settings, from code: unity run <project> -- -executeMethod Jam.Editor.ProjectSetup.Run
    // The game's name, Mono for Standalone (Windows builds from a Mac can't use IL2CPP), the empty Table scene that
    // TableBootstrap fills at runtime as the only scene in the build, and RendererSetup's URP settings.
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Table.unity";

        public static void Run()
        {
            PlayerSettings.productName = "Pieces of Mind";
            PlayerSettings.companyName = "DungeonJam";
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            if (!System.IO.File.Exists(ScenePath))
            {
                System.IO.Directory.CreateDirectory("Assets/Scenes");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            RendererSetup.Run();
            ArtLibrarySync.Run();
            AssetDatabase.SaveAssets();
            Debug.Log("ProjectSetup: name, Mono, Table scene, renderer settings");
        }
    }
}
