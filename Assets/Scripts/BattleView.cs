using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Jam
{
    // One fight on screen: the figures, the player's hand (pick a piece, then a glowing cell), and the playback of what the
    // rules say happened. All rules live in Jam.Core.Battle.
    public class BattleView : MonoBehaviour
    {
        public Battle Battle { get; private set; }
        public LevelView Level { get; private set; }
        public TableCamera Rig;
        public Camera Cam;
        public Hud Hud { get; private set; }
        public BoardOverlay Overlay { get; private set; }
        public Fx Fx { get; private set; }
        public Dictionary<int, Figurine> Figures { get; } = new();
        public Unit Selected { get; private set; }
        public Ability? Aiming { get; private set; }
        public ItemId? Holding { get; private set; }
        public Unit Hovered { get; private set; }
        public Unit Watched { get; private set; }   // an enemy whose reach is shown
        public bool Busy { get; private set; }
        public static float Speed = 1f;    // tests play faster
        public static float AutoEnd = 4f;  // seconds until a turn with no points left ends by itself
        float idle;
        bool picked;   // a figure was picked after the points had run out, not left picked by its last move
        public Func<bool> Paused = () => false;   // a menu is open over the fight

        // The player's turn begins: the king in check, otherwise where the two sides are closest.
        public void LookHome()
        {
            if (Battle.King is not { Alive: true } k) return;
            var pairs = from p in Battle.Alive(Side.Player) from e in Battle.Alive(Side.Enemy) orderby p.Cell.Distance(e.Cell) select (p, e);
            var (mine, foe) = pairs.FirstOrDefault();
            var at = Level.BoardToWorld(k.Cell);
            if (mine != null && !Battle.Check) at = mine.Cell.Near(foe.Cell) <= 8 ? (At(mine.Cell) + At(foe.Cell)) / 2f : At(mine.Cell);
            Rig.Focus(at);
        }
        public event Action Over;          // the fight is done and played out
        public event Action Menu;
        public void AskMenu() => Menu?.Invoke();
        Cell? teleport;                    // the figure a teleport stone was pointed at
        int played;
        bool over, warned;

        public static BattleView Create(Transform parent, LevelView level, Battle battle, Camera cam, TableCamera rig, string title, Run run)
        {
            var v = new GameObject("Battle").AddComponent<BattleView>();
            v.transform.SetParent(parent, false);
            v.Battle = battle;
            v.Level = level;
            v.Cam = cam;
            v.Rig = rig;
            v.Overlay = BoardOverlay.Create(level);
            v.Fx = Fx.Create(v.transform);
            v.RefreshLight();
            foreach (var u in battle.Units) v.Place(u);
            v.Hud = Hud.Create(v.transform, v, title, run);
            v.played = battle.Log.Count;
            v.Refresh();
            return v;
        }

        Figurine Place(Unit u)
        {
            var f = Figurine.Create(Level, u, Level.BoardToWorld(u.Cell));
            Figures[u.Id] = f;
            f.SetColour(Battle.IsWhite(u.Cell));
            return f;
        }

        readonly Dictionary<Cell, Relic> relics = new();

        // The relics of the fallen, as the rules have them now.
        void RefreshRelics()
        {
            foreach (var c in relics.Keys.Where(c => !Battle.Relics.TryGetValue(c, out var k) || relics[c].Kind != k).ToList()) { Destroy(relics[c].gameObject); relics.Remove(c); }
            foreach (var p in Battle.Relics) if (!relics.ContainsKey(p.Key)) relics[p.Key] = Relic.Create(Level, p.Value, At(p.Key));
        }

        // The floor's light and shadow and every figure's colour: only for the eyes.
        public void RefreshLight()
        {
            Level.SetLight(Battle.IsWhite);
            foreach (var u in Battle.Units) if (u.Alive) Recolour(u.Id, u.Cell);
        }

        // ---- the start: the vane decides

        public void Ready()
        {
            if (Busy || Battle.Phase != Phase.Deploy) return;
            StartCoroutine(SpinVane());
        }

        IEnumerator SpinVane()
        {
            Busy = true;
            Select(null);
            Hud.ShowDeploy(false);
            bool mine = Battle.Random.Next(2) == 0;
            var at = Level.BoardToWorld(Battle.King.Cell) + new Vector3(0f, 0f, 2.6f);
            var post = Level.Put("VanePost", at);
            var arrow = Level.Put("VaneArrow", at + Vector3.up * 1.25f);
            foreach (var go in new[] { post, arrow }) if (go != null) go.transform.localScale *= 2f;
            if (arrow != null) arrow.transform.position = at + Vector3.up * 2.34f;
            Hud.Banner("Флюгер решает, кто ходит первым", Ui.Cream, 2.4f);
            var rest = arrow != null ? arrow.transform.rotation : Quaternion.identity;
            float end = 360f * 4f + (mine ? 0f : 180f);   // it lies pointing at the player
            float seconds = 2.4f / Speed, tick = 0f;
            for (float t = 0f; t < 1f; t += Time.deltaTime / seconds)
            {
                float angle = end * (1f - Mathf.Pow(1f - t, 3f)) + Mathf.Sin(t * 22f) * 14f * (1f - t);
                if (arrow != null) arrow.transform.rotation = Quaternion.Euler(0f, angle, 0f) * rest;
                if (angle - tick > 45f) { tick = angle; Sfx.Play("vane"); }
                yield return null;
            }
            if (arrow != null) arrow.transform.rotation = Quaternion.Euler(0f, end, 0f) * rest;
            Hud.Banner(mine ? "Первым ходишь ты" : "Первым ходит враг", mine ? Ui.Gold : Ui.Red, 1.4f);
            Sfx.Play("turn");
            yield return Wait(1.1f);
            if (post != null) Destroy(post);
            if (arrow != null) Destroy(arrow);
            Battle.Start(mine ? Side.Player : Side.Enemy);
            yield return Playback();
            Busy = false;
        }

        static WaitForSeconds Wait(float s) => new(s / Speed);

        // ---- the hand

        public void Select(Unit u)
        {
            Selected = u;
            picked = u != null && Battle.Phase == Phase.Player && Battle.Ap == 0;
            if (u != null && Rig != null && Rig.Away(Level.BoardToWorld(u.Cell))) Rig.Focus(Level.BoardToWorld(u.Cell));
            Watched = null;
            Aiming = null;
            Holding = null;
            teleport = null;
            warned = false;
            Refresh();
        }

        public void Aim(Ability a)
        {
            if (Busy || Selected == null || Battle.AbilityBlock(Selected, a) != null) return;
            Holding = null;
            var targets = Battle.AbilityTargets(Selected, a);
            if (targets.Count == 1 && targets[0].Equals(Selected.Cell))   // only itself: the first click asks, the second does
            {
                if (Aiming == a) { Do(() => Battle.TryAbility(Selected, a, Selected.Cell)); return; }
            }
            Aiming = Aiming == a ? null : a;
            Refresh();
        }

        public void Hold(ItemId item)
        {
            if (Busy || Battle.ItemBlock(item) != null) return;
            Aiming = null;
            teleport = null;
            if (item == ItemId.Sands && Holding == item) { Do(() => Battle.TryItem(item, Battle.King.Cell)); return; }
            Holding = Holding == item ? null : item;
            Refresh();
        }

        public void Castle()
        {
            if (Busy || !Battle.CanCastle()) return;
            Do(() => Battle.TryCastle());
        }

        public void EndTurn()
        {
            if (Busy || Battle.Phase != Phase.Player) return;
            if (Battle.Check && !warned)
            {
                warned = true;
                Hud.Banner("ШАХ! Герцог погибнет. Нажми ещё раз, чтобы закончить ход", Ui.Red, 2.5f);
                Sfx.Play("check");
                return;
            }
            Selected = null; Aiming = null; Holding = null; teleport = null;
            Refresh();   // the card and the numbers of this turn go, the next ones come when it begins
            warned = false;
            StartCoroutine(EnemyTurn());
        }

        public void UseSands() { if (Battle.CanSaveWithSands) { over = false; Do(() => Battle.SaveWithSands()); } }

        // Give up the sands: the king stays dead.
        public void AcceptLoss() { if (!over) { over = true; Over?.Invoke(); } }

        public void ClickCell(Cell c)
        {
            if (Busy) return;
            var unit = Battle.At(c);
            if (Battle.Phase == Phase.Deploy)
            {
                if (Selected != null && Battle.TryDeploy(Selected, c)) { StartCoroutine(Run()); Select(null); Sfx.Play("step"); }
                else Select(unit != null && unit.Side == Side.Player ? unit : null);
                return;
            }
            if (Battle.Phase != Phase.Player) return;
            if (Holding is { } item)
            {
                if (item == ItemId.Teleport && teleport == null)
                {
                    if (Battle.ItemTargets(item).Contains(c)) { teleport = c; Refresh(); } else Select(null);
                    return;
                }
                if (item == ItemId.Teleport) { var from = teleport.Value; Do(() => Battle.TryItem(item, from, c)); return; }
                Do(() => Battle.TryItem(item, c));
                return;
            }
            if (Aiming is { } a && Selected != null)
            {
                if (Battle.AbilityTargets(Selected, a).Contains(c)) { Do(() => Battle.TryAbility(Selected, a, c)); return; }
                Aiming = null;
                Refresh();
                return;
            }
            if (unit != null && unit.Side == Side.Player) { Select(unit); Sfx.Play("click"); return; }
            if (unit != null && (Selected == null || !Battle.AttackOptions(Selected).Any(o => o.target == unit))) { Select(null); Watched = unit; Sfx.Play("click"); Refresh(); return; }
            if (Selected == null) { Watched = null; Refresh(); return; }
            if (unit != null)
            {
                if (Battle.CanAttack(Selected)) Do(() => Battle.TryAttack(Selected, unit));
                else Hud.Banner(Selected.Exhausted > 0 ? "Выдохся" : Selected.Stunned > 0 ? "Оглушён" : Selected.Attacked ? "Уже атаковал в этом ходу" : "Мало ОД", Ui.Red, 0.8f);
            }
            else if (Battle.MoveOptions(Selected).Contains(c)) { if (!Do(() => Battle.TryMove(Selected, c))) Hud.Banner(Selected.Exhausted > 0 ? "Выдохся" : Selected.Stunned > 0 ? "Оглушён" : "Мало ОД", Ui.Red, 0.8f); }
            else Select(null);
        }

        bool Do(Func<bool> action)
        {
            if (Busy) return false;
            bool done = action();
            if (!done) { Refresh(); return false; }
            warned = false;
            Aiming = null; Holding = null; teleport = null;
            StartCoroutine(Run());
            return true;
        }

        // Their blows land; meanwhile the Lich's mind thinks; then they move as it says (or as they think best themselves).
        IEnumerator EnemyTurn()
        {
            Busy = true;
            int from = Battle.Log.Count;
            bool goes = Battle.EnemyStrikes();
            var ask = goes ? LichMind.Ask(this, Battle) : null;
            yield return Playback();
            if (goes)
            {
                if (ask != null)
                {
                    for (float t = 0f; !ask.Done && t < LichMind.Patience; t += Time.unscaledDeltaTime)
                    {
                        if (t > 0.3f) Hud.Banner("Лич думает" + new string('.', 1 + (int)(t * 2f) % 3), Palette.Hex("#8FE08A"), 0.5f);
                        yield return null;
                    }
                    if (!ask.Done) LichMind.TooLate(ask);
                    if (ask.Line.Length > 0) { Hud.Banner("Лич: «" + ask.Line + "»", Palette.Hex("#8FE08A"), 2.6f); yield return Wait(1.6f); }
                }
                Battle.EnemyMoves(ask != null && ask.Done ? ask.Orders : null);
                yield return Playback();
                if (ask == null || ask.Line.Length == 0)
                {
                    string line = LichMind.Canned(Battle, from);
                    if (line.Length > 0 && Battle.Phase == Phase.Player && !Battle.Check) Hud.Banner("Лич: «" + line + "»", Palette.Hex("#8FE08A"), 2.6f);
                }
            }
            Finished();
        }

        IEnumerator Run()
        {
            Busy = true;
            yield return Playback();
            Finished();
        }

        void Finished()
        {
            Busy = false;
            if (Battle.Phase is Phase.Won or Phase.Lost && !over)
            {
                if (Battle.CanSaveWithSands) Hud.AskSands();
                else { over = true; Over?.Invoke(); }
            }
        }

        // ---- what glows

        public void Refresh()
        {
            Glowing();
            Hud?.Refresh();
        }

        void Glowing()
        {
            if (Selected != null) Selected = Battle.Get(Selected.Id);
            if (Selected != null && !Selected.Alive) Selected = null;
            if (Watched != null) Watched = Battle.Get(Watched.Id);
            var none = new Cell[0];
            bool mine = Battle.Phase == Phase.Player && !Busy;
            var moves = none.AsEnumerable(); var hits = none.AsEnumerable(); var aim = none.AsEnumerable(); var zone = none.AsEnumerable();
            var poor = none.AsEnumerable(); var reach = none.AsEnumerable(); var enemy = none.AsEnumerable(); var hint = none.AsEnumerable();
            if (Battle.Phase == Phase.Deploy && !Busy && Selected != null)
                moves = Battle.Cells().Where(c => Battle.CanStandAtStart(Selected, c));
            else if (mine && Holding is { } item)
                aim = item == ItemId.Teleport && teleport != null ? Battle.TeleportCells(Battle.At(teleport.Value)) : Battle.ItemTargets(item);
            else if (mine && Selected != null && Aiming is { } a)
            {
                aim = Battle.AbilityTargets(Selected, a);
                if (a == Ability.Aggro) zone = Battle.AggroTargets(Selected).Select(u => u.Cell);
                else if (hover is { } h && aim.Contains(h))
                {
                    if (a == Ability.Explosion) zone = Battle.Cells().Where(c => c.Distance(h) <= Battle.BlastRadius && !Battle.Board.IsBlocked(c));
                    if (a == Ability.Trample) zone = Battle.Alive(Side.Enemy).Where(e => e.Cell.Near(h) == 1).Select(e => e.Cell);
                    if (a == Ability.Ricochet) zone = Battle.BounceChain(Battle.At(h), Battle.RicochetBounces, Side.Enemy).Select(u => u.Cell);
                }
            }
            else if (mine && Selected != null)
            {
                if (Battle.CanAct(Selected) && Battle.Ap >= Battle.MoveCost(Selected)) moves = Battle.MoveOptions(Selected); else poor = Battle.MoveOptions(Selected);
                if (Battle.CanAttack(Selected)) { hits = Battle.AttackOptions(Selected).Select(o => o.target.Cell); reach = Battle.AttackZone(Selected); }
            }
            else if (mine && Watched != null && Watched.Alive) { enemy = Battle.EnemyReach(Watched); reach = Battle.EnemyThreat(Watched).Except(enemy); }
            else if (mine && Hovered != null && Hovered.Alive)
            {
                hint = Hovered.Side == Side.Player ? Battle.MoveOptions(Hovered) : Battle.EnemyReach(Hovered);
                if (Hovered.Side == Side.Enemy) reach = Battle.EnemyThreat(Hovered).Except(hint);   // its blows aren't shown ahead
            }
            Overlay.Set("move", moves.ToList(), Glow.Move);
            bool king = mine && Selected != null && Selected.Kind == Kind.King && Aiming == null && Holding == null;
            Overlay.Set("deadly", king ? moves.Where(Battle.KingDies).ToList() : new List<Cell>(), Glow.Attack);
            Overlay.Set("poor", poor.ToList(), Glow.Poor);
            var steps = moves.ToList();
            Overlay.Set("zone", reach.Where(c => !steps.Contains(c)).ToList(), Glow.Zone);   // a red rim on a green cell only confuses
            Overlay.Set("enemy", enemy.ToList(), Glow.Enemy);
            Overlay.Set("hint", hint.ToList(), Glow.Hint);
            Overlay.Set("attack", hits.Concat(zone).Distinct().ToList(), Glow.Attack);
            Overlay.Set("aim", aim.ToList(), Glow.Ability);
            Overlay.Set("selected", Selected != null ? new[] { Selected.Cell } : Watched != null && Watched.Alive ? new[] { Watched.Cell } : none, Glow.Selected);
            ShowThreats();
        }

        void ShowThreats()
        {
            var danger = new HashSet<Cell>();
            var lines = new List<(Vector3, Vector3, Color)>();
            var checkers = Battle.Checkers();
            foreach (var u in Battle.Alive(Side.Enemy).Where(u => Battle.WillAct(u)))
                foreach (var i in u.Intents)
                {
                    var cells = Battle.ShownCells(u, i);
                    foreach (var c in cells) danger.Add(c);
                    if (cells.Count > 0 && i.Type != IntentType.Ring)
                        lines.Add((Level.BoardToWorld(u.Cell) + Vector3.up * 0.7f, Level.BoardToWorld(i.Type == IntentType.Blast ? i.Target : cells[cells.Count - 1]) + Vector3.up * 0.12f,
                            checkers.Contains(u) ? Ui.Red : new Color(0.9f, 0.35f, 0.2f, 0.75f)));
                }
            foreach (var u in Battle.Units.Where(u => u.Alive && u.LinkTurns > 0 && u.LinkId > u.Id))   // the kiznaiver's thread
                if (Battle.Get(u.LinkId) is { Alive: true } p) lines.Add((Level.BoardToWorld(u.Cell) + Vector3.up * 0.5f, Level.BoardToWorld(p.Cell) + Vector3.up * 0.5f, Palette.Hex("#FF7AD0")));
            Overlay.Set("danger", danger.ToList(), Glow.Danger);
            Overlay.Set("check", checkers.Count > 0 ? new[] { Battle.King.Cell } : new Cell[0], Glow.Check);
            Overlay.Lines(lines);
        }

        // ---- playing back what happened

        Vector3 At(Cell c) => Level.BoardToWorld(c);
        // what's worth turning the camera to
        static bool Looks(BattleEvent e) => e.Unit >= 0 && e.Type is Ev.Move or Ev.Attack or Ev.Shot or Ev.Hit or Ev.Blast or Ev.Spawn or Ev.Swap or Ev.Die or Ev.Transform or Ev.Revive;
        Figurine Fig(int id) => id >= 0 && Figures.TryGetValue(id, out var f) && f != null ? f : null;
        Vector3 Chest(int id, Cell c) => (Fig(id) != null ? Fig(id).transform.position : At(c)) + Vector3.up * 0.6f;

        IEnumerator Playback()
        {
            foreach (var layer in new[] { "poor", "zone", "enemy", "hint", "deadly" }) Overlay.Clear(layer);
            Overlay.Clear("move"); Overlay.Clear("attack"); Overlay.Clear("aim"); Overlay.Clear("selected"); Overlay.Clear("check");
            Overlay.Lines(new (Vector3, Vector3, Color)[0]);
            bool enemyShown = false;
            while (played < Battle.Log.Count)
            {
                var e = Battle.Log[played++];
                var f = Fig(e.Unit);
                Hud.Write(e);
                if (Looks(e) && Rig.Away(At(e.To))) { Rig.Focus(At(e.To)); yield return Wait(0.3f); }
                switch (e.Type)
                {
                    case Ev.Turn:
                        enemyShown = e.Text == "Ход врага";
                        if (enemyShown) { Overlay.Clear("danger"); Hud.Banner(e.Text, Ui.Red, 0.8f); yield return Wait(0.55f); }
                        else { Hud.Banner(e.Text, Ui.Gold, 0.8f); Sfx.Play("turn"); LookHome(); Hud.RefreshTop(); }
                        break;
                    case Ev.Move:
                    case Ev.Push:
                        if (f == null) break;
                        Sfx.Play("step");
                        float far = Vector3.Distance(f.transform.position, At(e.To));
                        var walk = e.Type == Ev.Move && Battle.Get(e.Unit) is { Born: Side.Enemy } w && w.Kind != Kind.Queen ? Battle.Board.Path(e.From, e.To, _ => false) : null;
                        if (walk != null && walk.Count > 1)   // round the corners, not through the walls
                            foreach (var c in walk) yield return f.HopTo(At(c), 0.16f / Speed, 0.25f);
                        else yield return f.HopTo(At(e.To), Mathf.Clamp(far * 0.09f, 0.2f, 0.5f) / Speed, e.Type == Ev.Push ? 0.1f : f.Kind == Kind.Knight ? 1.3f : Figurine.HopHeight);
                        Recolour(e.Unit, e.To);
                        break;
                    case Ev.Swap:
                        Say(e.Unit, e.Text, Ui.Blue);
                        Sfx.Play("step");
                        var g = Fig(e.Other);
                        if (g != null) StartCoroutine(g.HopTo(At(e.From), 0.5f / Speed, 1f));
                        if (f != null) yield return f.HopTo(At(e.To), 0.5f / Speed, 1.6f);
                        Recolour(e.Unit, e.To);
                        if (g != null) { yield return Wait(0.08f); Recolour(e.Other, e.From); }
                        break;
                    case Ev.Attack:
                        if (f != null) yield return f.Lunge(At(e.To), 0.3f / Speed);
                        break;
                    case Ev.Shot:
                    case Ev.Bounce:
                        Sfx.Play(e.Type == Ev.Shot ? "shot" : "bounce");
                        yield return Fx.Bolt(e.Type == Ev.Shot ? Chest(e.Unit, e.From) : At(e.From) + Vector3.up * 0.6f, At(e.To) + Vector3.up * 0.6f, BoltColour(e.Unit), 14f * Speed);
                        break;
                    case Ev.Blast:
                        Sfx.Play("blast", e.Cells.Length > 9 ? 1f : 0.5f);
                        yield return Fx.Blast(At(e.To) + Vector3.up * 0.3f, e.Cells.Length > 9 ? 2.4f : 1.3f, Palette.Hex("#FF8A3C"), Rig);
                        break;
                    case Ev.Hit:
                        if (f == null) break;
                        f.ShownHp = e.Hp;
                        Sfx.Play("hit");
                        Float(f, "-" + e.Amount, Ui.Red, 46);
                        Fx.Sparks(f.transform.position + Vector3.up * 0.6f, Palette.Hex("#FFB070"), 8);
                        yield return f.Shake(0.22f / Speed);
                        break;
                    case Ev.Heal:
                        if (f == null) break;
                        f.ShownHp = e.Hp;
                        Sfx.Play("heal");
                        Float(f, "+" + e.Amount, Ui.Green, 44);
                        Fx.Sparks(f.transform.position + Vector3.up * 0.5f, Ui.Green, 10, 1.6f);
                        yield return Wait(0.3f);
                        break;
                    case Ev.Die:
                        if (f == null) break;
                        Sfx.Play("die");
                        yield return f.Die(0.5f / Speed);
                        if (Battle.Relics.ContainsKey(e.To)) RefreshRelics();
                        break;
                    case Ev.Revive:
                        if (f == null) break;
                        f.ShownHp = e.Hp;
                        Sfx.Play("heal");
                        Float(f, e.Text, Ui.Gold, 36);
                        Fx.Sparks(f.transform.position + Vector3.up * 0.5f, Ui.Gold, 18);
                        yield return f.Appear();
                        break;
                    case Ev.Spawn:
                        var born = Battle.Get(e.Unit);
                        if (born == null) break;
                        Sfx.Play("spawn");
                        var nf = Place(born);
                        nf.ShownHp = e.Hp;
                        nf.transform.position = At(e.To);
                        yield return nf.Appear();
                        break;
                    case Ev.Transform:
                        if (f == null) break;
                        Sfx.Play("win");
                        RefreshRelics();
                        f.Body(Level, Battle.Get(e.Unit));
                        f.SetColour(Battle.IsWhite(e.To));
                        f.ShownHp = e.Hp;
                        Fx.Sparks(f.transform.position + Vector3.up * 0.6f, Ui.Gold, 24, 3.2f);
                        Hud.Banner(e.Text, Ui.Gold, 1.4f);
                        yield return f.Appear();
                        break;
                    case Ev.Status:
                        Sfx.Play("status", 0.6f);
                        Say(e.Unit, e.Text, Ui.Blue);
                        yield return Wait(0.18f);
                        break;
                    case Ev.Item:
                        Sfx.Play("status");
                        if (Battle.Get(e.Other) is { Born: Side.Enemy } user)
                        {
                            var on = Battle.Get(e.Unit);
                            if (Fig(e.Other) is { } who && Rig.Away(who.transform.position)) Rig.Focus(who.transform.position);
                            Hud.ShowItem((ItemId)e.Amount, user.Def.Name + " применяет", on == null || on == user ? "На себя" : "На кого: " + on.Def.Name, 2.4f);
                            if (Fig(e.Other) is { } uf) Fx.Sparks(uf.transform.position + Vector3.up * 0.7f, Ui.Red, 16, 2.2f);
                            yield return Wait(2f);
                            break;
                        }
                        Hud.Banner(e.Text, Ui.Blue, 1.1f);
                        yield return Wait(0.5f);
                        break;
                    case Ev.Restore:
                        Sfx.Play("time");
                        Hud.Banner("Пески времени: два хода назад", Ui.Blue, 1.6f);
                        Rebuild();
                        RefreshLight();
                        yield return Wait(0.8f);
                        break;
                    case Ev.EnemyAp:
                        Hud.EnemyAp(e.Amount);
                        break;
                    case Ev.Ap:
                        Say(e.Unit, e.Text, Ui.Gold);
                        Sfx.Play("coin");
                        Hud.RefreshTop();
                        yield return Wait(0.25f);
                        break;
                    case Ev.Say:
                        if (e.Text.StartsWith("Лич") || e.Text.StartsWith("Маршал") || e.Text.StartsWith("Трофей")) { Hud.Banner(e.Text, Palette.Hex("#8FE08A"), 1.5f); yield return Wait(0.7f); }
                        else Say(e.Unit, e.Text, Ui.Cream);
                        break;
                    case Ev.Miss:
                        if (f != null) { yield return f.Lunge(At(e.To), 0.25f / Speed); Float(f, e.Text, Ui.Grey, 32); }
                        break;
                    case Ev.Lose:
                        Sfx.Play("lose");
                        Hud.Banner(e.Text, Ui.Red, 2f);
                        yield return Wait(1f);
                        break;
                    case Ev.Win:
                        Sfx.Play("win");
                        Hud.Banner("Победа!", Ui.Gold, 2f);
                        yield return Wait(1f);
                        break;
                }
            }
            foreach (var u in Battle.Units) if (Fig(u.Id) is { } fig) fig.ShownHp = u.Hp;
            RefreshRelics();
            RefreshLight();
            Busy = false;
            Refresh();
            if (Battle.Phase == Phase.Player && Battle.Check && enemyCheck != Battle.Turn)
            {
                enemyCheck = Battle.Turn;
                Hud.Banner("ШАХ!", Ui.Red, 1.4f);
                Sfx.Play("check");
            }
            Busy = true;   // the caller lets go
        }

        int enemyCheck = -1;

        Color BoltColour(int unit)
        {
            var u = Battle.Get(unit);
            return u == null || u.Born == Side.Player ? Palette.Hex("#8FD8FF") : u.Kind == Kind.Necromancer || u.Kind == Kind.Queen ? Palette.Hex("#9CFF8A") : Palette.Hex("#FFB060");
        }

        void Recolour(int id, Cell c)
        {
            var u = Battle.Get(id);
            if (u != null && (u.Born == Side.Player || u.Kind == Kind.Queen) && Fig(id) is { } f) f.SetColour(Battle.IsWhite(c));
        }

        void Rebuild()
        {
            foreach (var f in Figures.Values) if (f != null) Destroy(f.gameObject);
            Figures.Clear();
            foreach (var u in Battle.Units.Where(u => u.Alive)) Place(u);
        }

        void Say(int id, string text, Color c) { if (text.Length > 0 && Fig(id) is { } f) Float(f, text, c, 32); }
        void Float(Figurine f, string text, Color c, int size) => Hud.Float(f.Head + Vector3.up * 0.25f, text, c, size);

        // No points left: the turn passes on by itself. Not while there are free moves to make, the king is in check (a sacrifice
        // may still save him, and nobody should lose to a timer) or something is open over the fight.
        public bool Spent => Settings.AutoEnd && Battle.Phase == Phase.Player && !Busy && Battle.Ap == 0 && !Battle.Check
            && !Battle.Alive(Side.Player).Any(u => u.FreeMoves > 0 && Battle.CanAct(u) && Battle.MoveOptions(u).Count > 0);

        void CountDown()
        {
            if (!Spent) { if (idle > 0f) { idle = 0f; Hud.EndLabel(0); } return; }
            if (Mouse.current is { } m && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)) idle = 0.01f;   // the player is still busy
            if (Hud.Blocking || Hud.JournalOpen || Aiming != null || Paused()
                || picked && Selected is { Kind: Kind.Pawn } p && Battle.AbilityBlock(p, Ability.Sacrifice) == null)   // a sacrifice may be on the player's mind
            { Hud.EndLabel(0); return; }   // it waits
            idle += Time.deltaTime;
            if (idle < AutoEnd) { Hud.EndLabel(Mathf.CeilToInt(AutoEnd - idle)); return; }
            idle = 0f;
            Hud.EndLabel(0);
            EndTurn();
        }

        // ---- the mouse

        Cell? hover;

        void Update()
        {
            if (!Busy) foreach (var u in Battle.Units) if (Fig(u.Id) is { } f && !f.Dead) f.Pose(u);   // not before it has been played
            CountDown();
            var mouse = Mouse.current;
            if (mouse == null || Hud.Blocking || Paused()) return;
            var pos = mouse.position.ReadValue();
            bool ui = PointerOverUi(pos);
            Cell? now = ui ? null : Pick(pos);
            if (!Equals(now, hover))
            {
                hover = now;
                Hovered = hover is { } h ? Battle.At(h) : null;
                if (!Busy) Glowing(); Hud.RefreshInfo();
            }
            Cell? relic = now is { } rc && Battle.Relics.ContainsKey(rc) ? rc : null;
            if (!Equals(relic, hoverRelic))
            {
                hoverRelic = relic;
                Hud.Tip(relic is { } at ? "Реликвия: " + Defs.Kinds[Battle.Relics[at]].Name + "\nЛатник, который встанет сюда, займёт место павшего" : null);
            }
            if (mouse.leftButton.wasPressedThisFrame && !ui && now != null) ClickCell(now.Value);
            if (mouse.rightButton.wasReleasedThisFrame && !Rig.Dragging && !Busy) { if (Aiming != null || Holding != null) { Aiming = null; Holding = null; teleport = null; Refresh(); } else Select(null); }
            var keys = Keyboard.current;
            if (keys == null || Busy) return;
            if (keys.escapeKey.wasPressedThisFrame) { if (Selected != null || Watched != null || Holding != null) Select(null); else AskMenu(); }
            if (keys.jKey.wasPressedThisFrame) Hud.ToggleJournal();
            if (keys.spaceKey.wasPressedThisFrame) { if (Battle.Phase == Phase.Deploy) Ready(); else EndTurn(); }
            int key = keys.digit1Key.wasPressedThisFrame ? 0 : keys.digit2Key.wasPressedThisFrame ? 1 : keys.digit3Key.wasPressedThisFrame ? 2 : -1;
            if (key >= 0 && Selected != null && key < Battle.AbilitiesOf(Selected).Count()) Aim(Battle.AbilitiesOf(Selected).ElementAt(key));
        }

        Cell? hoverRelic;

        // A figure under the pointer wins over the floor behind it.
        public Cell? Pick(Vector2 pos)
        {
            Unit best = null;
            float bestD = 1f;
            foreach (var u in Battle.Units.Where(u => u.Alive))
            {
                if (Fig(u.Id) is not { } f) continue;
                var foot = Cam.WorldToScreenPoint(f.transform.position);
                var head = Cam.WorldToScreenPoint(f.Head);
                if (foot.z <= 0f) continue;
                float tall = Vector2.Distance(foot, head), wide = Mathf.Max(14f, tall * 0.42f);
                var mid = (Vector2)(foot + head) / 2f;
                float d = Mathf.Max(Mathf.Abs(pos.x - mid.x) / wide, Mathf.Abs(pos.y - mid.y) / Mathf.Max(14f, tall * 0.5f));
                if (d < bestD) { bestD = d; best = u; }
            }
            var floor = Level.TryBoardCell(Cam.ScreenPointToRay(pos), out var cell) ? cell : (Cell?)null;
            if (best == null) return floor;
            // while choosing a cell, a glowing floor cell under the pointer is what was meant
            if (floor is { } fl && !fl.Equals(best.Cell) && (Overlay.Cells("move").Contains(fl) || Overlay.Cells("aim").Contains(fl)) && bestD > 0.55f) return fl;
            return best.Cell;
        }

        static readonly List<RaycastResult> results = new();
        public static bool PointerOverUi(Vector2 pos)
        {
            if (EventSystem.current == null) return false;
            results.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = pos }, results);
            return results.Count > 0;
        }
    }
}
