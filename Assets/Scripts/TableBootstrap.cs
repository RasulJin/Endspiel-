using Jam.Core;
using Grid = Jam.Core.Grid;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Jam
{
    public sealed class Table
    {
        public Transform Root;
        public Camera Camera;
        public BoardView Board;
        public Match Match;
        public Transform MasterSeat; // across the table from the player, where the Master's hands come from
    }

    // Builds the game from code into the empty Table scene: the tavern, the map on the table, the camera.
    public static class TableBootstrap
    {
        public const string SceneName = "Table";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnLoad()
        {
            if (SceneManager.GetActiveScene().name == SceneName) Build(NewRoom1());
        }

        // Room 1 for the prep: an 8 x 6 map, a few walls, the three heroes on the left, one ghoul on the right.
        public static Match NewRoom1()
        {
            var grid = new Grid(8, 6);
            grid.Block(new Cell(3, 2));
            grid.Block(new Cell(3, 3));
            grid.Block(new Cell(5, 4));
            var units = new[]
            {
                new Unit("warrior", Team.Heroes, new Cell(0, 3), 6),
                new Unit("thief", Team.Heroes, new Cell(0, 2), 6),
                new Unit("priestess", Team.Heroes, new Cell(0, 1), 6),
                new Unit("ghoul", Team.Master, new Cell(7, 3), 4),
            };
            return new Match(grid, units, new Dice(System.Environment.TickCount));
        }

        public static Table Build(Match match)
        {
            var root = new GameObject("Table").transform;
            var board = new GameObject("Board").AddComponent<BoardView>();
            board.transform.SetParent(root, false);
            board.Init(match.Grid);

            var camGo = new GameObject("Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(root, false);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var rig = camGo.AddComponent<TableCamera>();
            var view = board.Bounds;
            view.Expand(new Vector3(3f, 0f, 3f)); // the table's edge and the candle in frame round the map
            rig.Board = view;
            rig.Snap();

            Tavern.Build(root, board.Bounds);
            var seat = new GameObject("MasterSeat").transform;
            seat.SetParent(root, false);
            seat.position = board.Bounds.center + new Vector3(0f, 1.5f, board.Bounds.extents.z + 2.5f);

            return new Table { Root = root, Camera = cam, Board = board, Match = match, MasterSeat = seat };
        }
    }
}
