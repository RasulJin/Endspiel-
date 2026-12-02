using System.Linq;
using Jam.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Jam
{
    // The player's hand: click a hero to pick it up (its reach glows), click a glowing cell to move it there (one action),
    // click an enemy next to it to strike (one action). Clicks are ignored while a figure is moving or outside the
    // player's phase. ClickCell is what the mouse and the tests both call.
    public class TableInput : MonoBehaviour
    {
        public Table Table;
        public Unit Selected { get; private set; }

        bool Busy => Table.Figures.Values.Any(f => f != null && f.GetComponent<Figurine>().Busy);

        public void ClickCell(Cell c)
        {
            var match = Table.Match;
            if (Busy || match.Phase != Phase.Player) return;
            var unit = match.At(c);
            if (unit != null && unit.Team == Team.Heroes)
            {
                Selected = unit;
                Table.Level.Highlight(match.MoveOptions(unit));
                return;
            }
            if (Selected == null) return;
            if (unit != null && unit.Team == Team.Master)
            {
                if (match.TryAttack(Selected, unit, out _)) AfterAction();
                return;
            }
            if (!match.MoveOptions(Selected).Contains(c)) return;
            match.TryMove(Selected, c);
            StartCoroutine(Table.Figures[Selected].GetComponent<Figurine>().HopTo(Table.Level.ToWorld(c)));
            AfterAction();
        }

        void AfterAction()
        {
            Table.Level.Highlight(Table.Match.MoveOptions(Selected));
            var rig = Table.Camera.GetComponent<TableCamera>();
            if (rig != null) rig.Board = TableBootstrap.PartyBounds(Table);
        }

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            var pos = mouse.position.ReadValue();
            // a figure under the pointer wins over the floor behind it
            foreach (var (unit, fig) in Table.Figures)
            {
                if (fig == null || !unit.Alive) continue;
                var p = Table.Camera.WorldToScreenPoint(fig.transform.position + Vector3.up * 0.6f);
                if (p.z > 0f && Vector2.Distance(new Vector2(p.x, p.y), pos) < 40f) { ClickCell(unit.Cell); return; }
            }
            if (Table.Level.TryCell(Table.Camera.ScreenPointToRay(pos), out var cell)) ClickCell(cell);
        }
    }
}
