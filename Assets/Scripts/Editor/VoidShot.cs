using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Jam.Editor
{
    // Frames of a level as the game builds it (TableBootstrap + LevelView, the same code the game runs), for looking at
    // without Play Mode:  unity run <project> -- -executeMethod Jam.Editor.VoidShot.Take -shotdir <dir> [-level level1]
    // level_maze.png — the whole level; level_maze_close.png — closer; level_game.png — the game's own camera on the party.
    public static class VoidShot
    {
        public static void Take()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var args = System.Environment.GetCommandLineArgs();
            string Arg(string key, string fallback) { int i = System.Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
            string dir = Arg("-shotdir", "Screenshots"), level = Arg("-level", "level1");
            Directory.CreateDirectory(dir);
            Shot(level, 1f, Vector3.zero, Path.Combine(dir, "level_maze.png"));
            Shot(level, 0.5f, new Vector3(-5f, 0f, -3f), Path.Combine(dir, "level_maze_close.png"));
            Shot(level, -1f, Vector3.zero, Path.Combine(dir, "level_game.png"));
        }

        static void Shot(string level, float zoom, Vector3 focus, string path)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var table = TableBootstrap.Build(TableBootstrap.LoadLevel(level));
            var cam = table.Camera;
            const int W = 1920, H = 1080;
            cam.aspect = (float)W / H;
            if (zoom > 0f)
            {
                var map = table.Level.Map;
                var bounds = new Bounds(focus, new Vector3(map.Width * 1.2f + 1f, 0f, map.Height * 1.2f + 1f));
                var rot = Quaternion.Euler(52f, 15f, 0f);
                Object.DestroyImmediate(cam.GetComponent<TableCamera>());
                cam.transform.SetPositionAndRotation(bounds.center + Vector3.up * 2f - rot * Vector3.forward * TableCamera.FitDistance(bounds, 40f, cam.aspect, 52f) * zoom, rot);
            }
            else cam.GetComponent<TableCamera>().Snap();
            var rt = new RenderTexture(W, H, 24);
            cam.targetTexture = rt;
            cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Debug.Log("VoidShot: " + path);
        }
    }
}
