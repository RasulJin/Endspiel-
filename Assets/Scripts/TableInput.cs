using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using UnityEngine;
using UnityEngine.EventSystems;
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
        public bool Animating { get; private set; }   // the Master's turn or a die in the air: the hand waits
        public const float MasterBeat = 0.6f;

        static readonly Dictionary<string, string> Names = new() { ["warrior"] = "Воин", ["thief"] = "Вор", ["priestess"] = "Жрица" };
        readonly Queue<(Unit target, Roll roll)> rolls = new();
        public bool Busy => Animating || Table.Figures.Values.Any(f => f != null && f.GetComponent<Figurine>().Busy);

        void Start()
        {
            Table.Match.Attacked += (target, roll) => rolls.Enqueue((target, roll));
            if (Table.Hud != null) Table.Hud.EndTurn.onClick.AddListener(ClickEndTurn);
        }

        // The player is done: the Master's creatures act one by one (moves hop, blows throw the die), then it's the
        // player's turn again — or the party has fallen.
        public void ClickEndTurn()
        {
            if (Busy || Table.Match.Phase != Phase.Player) return;
            Table.Level.Highlight(new Cell[0]);
            Table.Match.EndPlayerTurn();
            StartCoroutine(MasterTurn());
        }

        IEnumerator MasterTurn()
        {
            Animating = true;
            Table.Hud?.Say("Ход Мастера…");
            rolls.Clear();
            yield return new WaitForSeconds(MasterBeat);   // a beat, so his turn is felt even when nothing of his can act
            var before = Table.Match.Units.ToDictionary(u => u, u => u.Cell);
            Table.Match.RunMasterTurn();
            foreach (var u in Table.Match.Units.Where(u => u.Team == Team.Master))
                if (!before[u].Equals(u.Cell) && Table.Figures.TryGetValue(u, out var fig) && fig != null)
                    yield return fig.GetComponent<Figurine>().HopTo(Table.Level.ToWorld(u.Cell));
            yield return ShowRolls();
            Table.Hud?.Say(Table.Match.Phase == Phase.Over ? "Отряд пал" : "");
            if (Selected != null) Table.Hud?.Actions(Names.GetValueOrDefault(Selected.Id, Selected.Id), Selected.ActionsLeft);
            Animating = false;
        }

        IEnumerator ShowRolls()
        {
            while (rolls.Count > 0)
            {
                var (target, roll) = rolls.Dequeue();
                var at = Table.Level.ToWorld(target.Cell);
                yield return Table.Dice.Show(roll, at + new Vector3(-0.8f, 1.2f, -0.8f), at + new Vector3(-0.35f, 0f, -0.35f), Table.Camera);
                if (!target.Alive && Table.Figures.TryGetValue(target, out var fig) && fig != null) fig.SetActive(false);
            }
        }

        public void ClickCell(Cell c)
        {
            var match = Table.Match;
            if (Busy || match.Phase != Phase.Player) return;
            var unit = match.At(c);
            if (unit != null && unit.Team == Team.Heroes)
            {
                Selected = unit;
                Table.Level.Highlight(match.MoveOptions(unit));
                Table.Hud?.Actions(Names.GetValueOrDefault(unit.Id, unit.Id), unit.ActionsLeft);
                return;
            }
            if (Selected == null) return;
            if (unit != null && unit.Team == Team.Master)
            {
                rolls.Clear();
                if (match.TryAttack(Selected, unit, out _)) { AfterAction(); StartCoroutine(Throw()); }
                return;
            }
            if (!match.MoveOptions(Selected).Contains(c)) return;
            match.TryMove(Selected, c);
            StartCoroutine(Table.Figures[Selected].GetComponent<Figurine>().HopTo(Table.Level.ToWorld(c)));
            AfterAction();
        }

        IEnumerator Throw()
        {
            Animating = true;
            yield return ShowRolls();
            Animating = false;
        }

        void AfterAction()
        {
            Table.Hud?.Actions(Names.GetValueOrDefault(Selected.Id, Selected.Id), Selected.ActionsLeft);
            Table.Level.Highlight(Table.Match.MoveOptions(Selected));
            var rig = Table.Camera.GetComponent<TableCamera>();
            if (rig != null) rig.Board = TableBootstrap.PartyBounds(Table);
        }

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            HandlePointer(mouse.position.ReadValue());
        }

        // A click at this screen point; true if it reached the board (the UI swallows its own clicks).
        public bool HandlePointer(Vector2 pos)
        {
            if (PointerOverUi(pos)) return false;
            var unit = FigureAt(pos, 40f);   // a figure under the pointer wins over the floor behind it
            if (unit != null) { ClickCell(unit.Cell); return true; }
            if (Table.Level.TryCell(Table.Camera.ScreenPointToRay(pos), out var cell)) { ClickCell(cell); return true; }
            return true;
        }

        static readonly List<RaycastResult> hits = new();

        // By position, not IsPointerOverGameObject, which depends on the UI module having processed this frame's press.
        public bool PointerOverUi(Vector2 pos)
        {
            if (EventSystem.current == null) return false;
            hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pos }, hits);
            return hits.Any(h => h.module is UnityEngine.UI.GraphicRaycaster && h.gameObject.GetComponentInParent<UnityEngine.UI.Selectable>() != null);
        }

        public Unit FigureAt(Vector2 pos, float radius)
        {
            Unit best = null;
            float bestD = radius;
            foreach (var (unit, fig) in Table.Figures)
            {
                if (fig == null || !unit.Alive || !Table.Level.Revealed.Contains(unit.Cell)) continue;
                var p = Table.Camera.WorldToScreenPoint(fig.transform.position + Vector3.up * 0.6f);
                if (p.z <= 0f) continue;
                float d = Vector2.Distance(new Vector2(p.x, p.y), pos);
                if (d < bestD) { bestD = d; best = unit; }
            }
            return best;
        }
    }
}
