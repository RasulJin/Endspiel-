using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jam.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Jam.Editor
{
    // Pictures of the battle halls as the game builds them (LevelView + VoidStage + TableCamera), 1600 x 900, from several sides:
    //   unity run <project> -- -executeMethod Jam.Editor.HallShot.Take -shotdir <dir> [-halls hall1,hall2] [-views game,top]
    // game: the game's own camera; close: zoomed in; left, right: turned 45 degrees; back: turned 180; low: cinematic;
    // top: from above; doors: the gates open; dark: Emerge(0.5).
    public static class HallShot
    {
        static readonly string[] Views = { "game", "close", "left", "right", "back", "low", "top", "doors", "dark" };

        public static void Take()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var args = System.Environment.GetCommandLineArgs();
            string Arg(string key, string fallback) { int i = System.Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
            string dir = Arg("-shotdir", "Screenshots/halls");
            Directory.CreateDirectory(dir);
            foreach (var hall in Arg("-halls", "hall1,hall2,hall3,hall4").Split(','))
            foreach (var view in Arg("-views", string.Join(",", Views)).Split(','))
                Shot(hall, view, Path.Combine(dir, hall + "_" + view + ".png"));
        }

        static void Piece(LevelView level, string name, int x, int y, bool player)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Figures/" + name + ".fbx");
            if (model == null) return;
            var go = Object.Instantiate(model, level.transform);
            go.transform.SetPositionAndRotation(level.BoardToWorld(new Cell(x, y)), Quaternion.Euler(0f, player ? 180f : 0f, 0f) * model.transform.rotation);
            go.transform.localScale = Vector3.one * 1.15f;
        }

        static void Shot(string hall, string view, string path)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var map = LevelMap.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/Levels/" + hall + ".txt").text);
            var root = new GameObject("Table").transform;
            var level = new GameObject("Level").AddComponent<LevelView>();
            level.transform.SetParent(root, false);
            var all = new HashSet<Cell>();
            for (int y = 0; y < map.Height; y++) for (int x = 0; x < map.Width; x++) if (LevelMap.Walkable(map.At(x, y))) all.Add(new Cell(x, y));
            level.Build(map, all);
            VoidStage.Build(root, level);
            var cam = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            VoidStage.Camera(cam);
            const int W = 1600, H = 900;
            cam.aspect = (float)W / H;
            var rig = cam.gameObject.AddComponent<TableCamera>();
            rig.Frame(level);
            if (view == "close") rig.Zoom(0.6f);
            if (view == "left") rig.Turn(1);
            if (view == "right") rig.Turn(-1);
            if (view == "back") rig.Turn(4);
            rig.Snap();
            if (view == "low")
            {
                var b = level.BoardCentre;
                cam.fieldOfView = 46f;
                cam.transform.position = b + new Vector3(-5.5f, 3.4f, -8.8f);
                cam.transform.LookAt(b + new Vector3(0.6f, 1.2f, 3.5f));
            }
            if (view == "top") cam.transform.SetPositionAndRotation(new Vector3(0f, 30f, 0f), Quaternion.Euler(90f, 0f, 0f));
            if (view == "doors") { rig.LookAtDoors(true); rig.Snap(); }
            if (view == "doors") for (int i = 0; i < level.DoorPoints.Count; i++) level.OpenDoor(i);
            if (view == "dark") level.Emerge(0.5f);
            if (view != "top" && view != "low") level.Cut(cam.transform.position, 1f);
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>()) ps.Simulate(8f, true, true);
            // pieces where a fight starts, for scale and light: the player's turned away from the camera
            Piece(level, "KingWhite", 4, 0, true); Piece(level, "RookWhite", 0, 0, true); Piece(level, "KnightWhite", 6, 0, true);
            Piece(level, "BishopWhite", 2, 0, true); Piece(level, "PawnWhite", 3, 1, true); Piece(level, "PawnWhite", 5, 1, true);
            Piece(level, "Swordsman", 2, 6, false); Piece(level, "Archer", 5, 7, false); Piece(level, "Slime", 4, 5, false); Piece(level, "Captain", 3, 7, false);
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
            var lights = Object.FindObjectsByType<Light>();
            Debug.Log($"HallShot: {path} renderers {Object.FindObjectsByType<Renderer>().Length} lights {lights.Length} shadowed {lights.Count(l => l.shadows != LightShadows.None)}");
        }
    }
}
