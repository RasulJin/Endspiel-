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
        static GameObject Model(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

        static void Put(string path, Vector3 at, float yaw = 0f)
        {
            var m = Model(path);
            if (m == null) { Debug.LogWarning("TableShot: missing " + path); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(m);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f) * go.transform.rotation);
        }

        // An art preview until the game places the models itself: tiles on every cell, walls on the walled cells, the heroes and
        // the ghoul on stone bases, a door at the back, the candle and the table under it all.
        static void LayOut(Table table)
        {
            var grid = table.Match.Grid;
            for (int x = 0; x < grid.Width; x++)
            for (int y = 0; y < grid.Height; y++)
            {
                var c = new Jam.Core.Cell(x, y);
                var at = table.Board.ToWorld(c) + Vector3.down * 0.12f;
                if (grid.IsBlocked(c)) Put("Assets/Art/Props/" + ((x + y) % 2 == 0 ? "Wall" : "WallBroken") + ".fbx", at);
                else Put("Assets/Art/Props/Tile" + ((x + y) % 2 == 0 ? (x % 2) : 2 + (y % 2)) + ".fbx", at);
            }
            foreach (var u in table.Match.Units)
            {
                var at = table.Board.ToWorld(u.Cell);
                Put("Assets/Art/Props/Base.fbx", at);
                string hero = u.Id == "warrior" ? "Warrior" : u.Id == "thief" ? "Thief" : u.Id == "priestess" ? "Priestess" : null;
                if (hero != null) Put("Assets/Art/Figures/" + hero + ".fbx", at + Vector3.up * 0.11f, 180f);
            }
            Put("Assets/Art/Props/Door.fbx", table.Board.ToWorld(new Jam.Core.Cell(5, 5)) + new Vector3(0f, -0.12f, 1f), 0f);
            Put("Assets/Art/Props/Table.fbx", table.Board.Bounds.center + Vector3.down * 3.63f);
        }

        public static void Take()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-shotdir");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Screenshots";
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var table = TableBootstrap.Build(TableBootstrap.NewRoom1());
            LayOut(table);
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
