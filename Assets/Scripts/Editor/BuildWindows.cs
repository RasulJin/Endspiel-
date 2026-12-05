using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Jam.Editor
{
    // The jam build: Windows x64, Mono (IL2CPP for Windows can't be built on a Mac), the Table scene.
    //   unity run <project> -- -executeMethod Jam.Editor.BuildWindows.Run   ->  Builds/Endspiel/Endspiel.exe
    public static class BuildWindows
    {
        public const string Exe = "Builds/Endspiel/Endspiel.exe";

        public const string Mac = "Builds/EndspielMac/Endspiel.app";   // to play on the team's own Mac

        public static void RunMac() => Build(Mac, BuildTarget.StandaloneOSX);
        public static void Run() => Build(Exe, BuildTarget.StandaloneWindows64);

        static void Build(string path, BuildTarget target)
        {
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.bundleVersion = "1.0";
            PlayerSettings.resizableWindow = true;
            PlayerSettings.defaultScreenWidth = 1600;   // in a window
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.runInBackground = true;      // Alt+Tab doesn't cut off a question to the Lich's mind
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { AssetDatabase.LoadAssetAtPath<UnityEngine.Texture2D>("Assets/Icon.png") }, IconKind.Any);   // Tools/icon.py
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.Exception($"BuildWindows: {report.summary.result}, {report.summary.totalErrors} errors");
            UnityEngine.Debug.Log($"BuildWindows: {path}, {report.summary.totalSize / (1024 * 1024)} MB");
        }
    }
}
