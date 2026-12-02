using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Jam.Editor
{
    // The jam build: Windows x64, Mono (IL2CPP for Windows can't be built on a Mac), the Table scene.
    //   unity run <project> -- -executeMethod Jam.Editor.BuildWindows.Run   ->  Builds/Windows/PiecesOfMind.exe
    public static class BuildWindows
    {
        public const string Exe = "Builds/Windows/PiecesOfMind.exe";

        public static void Run()
        {
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = Exe,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new System.Exception($"BuildWindows: {report.summary.result}, {report.summary.totalErrors} errors");
            UnityEngine.Debug.Log($"BuildWindows: {Exe}, {report.summary.totalSize / (1024 * 1024)} MB");
        }
    }
}
