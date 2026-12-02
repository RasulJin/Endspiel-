using Jam.Core;
using Grid = Jam.Core.Grid;
using UnityEngine;

namespace Jam
{
    // The dungeon map lying on the table: cell (x, y) is a 1 m square, the grid centred on this transform.
    public class BoardView : MonoBehaviour
    {
        public const float CellSize = 1f;
        public Grid Grid { get; private set; }

        public void Init(Grid grid) => Grid = grid;

        public Vector3 ToWorld(Cell c) => transform.TransformPoint(new Vector3(
            (c.X - (Grid.Width - 1) * 0.5f) * CellSize, 0f, (c.Y - (Grid.Height - 1) * 0.5f) * CellSize));

        public Bounds Bounds => new(transform.position, new Vector3(Grid.Width * CellSize, 0f, Grid.Height * CellSize));
    }
}
