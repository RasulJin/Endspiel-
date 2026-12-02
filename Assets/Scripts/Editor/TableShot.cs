using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Jam.Editor
{
    // A 1920x1080 frame of the table as the game opens, for looking at without Play Mode:
    //   unity run <project> -- -executeMethod Jam.Editor.TableShot.Take -shotdir <dir>
    public static class TableShot
    {
        public static void Take()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-shotdir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Screenshots";
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var table = TableBootstrap.Build(TableBootstrap.NewRoom1());
            const int w = 1920, h = 1080;
            var cam = table.Camera;
            cam.aspect = (float)w / h;
            cam.GetComponent<TableCamera>().Snap();
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, "table.png"), tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Debug.Log("TableShot: " + Path.Combine(dir, "table.png"));
        }
    }
}
