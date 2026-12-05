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
        public static float AutoEnd = 2f;  // seconds until a turn with no points left ends by itself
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
            v.run = run;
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
            if (Battle.Units.FirstOrDefault(u => u.Kind == Kind.Queen && u.Alive) is { } queen && Fig(queen.Id) is { } qf)
            {   // she is shown before the vane: the whole run led here
                float zoomWas = Rig.ZoomLevel;
                Rig.Focus(qf.transform.position);
                Rig.Zoom(zoomWas * 0.7f);
                Sfx.Play("queen");
                Fx.Wave(qf.transform.position + Vector3.up * 0.1f, Palette.Hex("#9CFF8A"), 1.6f, 36);
                Fx.Rising(qf.transform.position, Palette.Hex("#9CFF8A"), 24, 0.5f, 3f, 1.6f, 0.14f);
                Hud.Title("Падшая герцогиня", "Она во власти Лича. Победи — и освободи её", Palette.Hex("#9CFF8A"), 3f);
                yield return Wait(2.8f);
                Rig.Zoom(zoomWas);
                LookHome();
                yield return Wait(0.6f);
            }
            bool mine = Battle.Random.Next(2) == 0;
            var at = Level.BoardToWorld(Battle.King.Cell) + new Vector3(0f, 0f, 2.6f);
            var post = Level.Put("VanePost", at);
            var arrow = Level.Put("VaneArrow", at + Vector3.up * 1.25f);
            foreach (var go in new[] { post, arrow }) if (go != null) go.transform.localScale *= 2f;
            if (arrow != null) arrow.transform.position = at + Vector3.up * 2.34f;
            Hud.Banner("Магический флюгер решает, кто ходит первым", Ui.Cream, 2.4f);
            SecretWords.Stamp("Флюгер");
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
            if (Aiming == Ability.Heal && Rig != null)
            {   // whom to heal: the whole squad in sight
                var squad = Battle.Alive(Side.Player).Select(u => Level.BoardToWorld(u.Cell)).ToList();
                Rig.Focus((squad.Aggregate(Vector3.zero, (s, p) => s + p)) / squad.Count);
                Rig.Zoom(TableCamera.MaxZoom);
            }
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

        public void Reroll()
        {
            if (Busy || !Battle.CanReroll) return;
            Sfx.Play("click");
            Do(() => Battle.Reroll());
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
        int turnLog, guessShown = -1;   // where this player turn begins in the log; the turn whose guess was announced
        LichVoice voice;
        Run run;          // the hall's number for the Lich's stories (none in some tests)
        int playerFrom;   // where the player's last turn begins in the log

        IEnumerator EnemyTurn()
        {
            Busy = true;
            int from = Battle.Log.Count;
            string expected = Battle.Foreseen;   // what the Lich foresaw for the turn just played
            bool goes = Battle.EnemyStrikes();
            LichMind.Hall = run?.Hall ?? 1;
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
                    if (ask.Line.Length > 0) { Hud.Banner(Who + ask.Line + "»", Palette.Hex("#8FE08A"), 2.6f); yield return Wait(1.6f); }
                }
                Battle.EnemyMoves(ask != null && ask.Done ? ask.Orders : null);
                yield return Playback();
                if (ask == null || ask.Line.Length == 0)
                {
                    voice ??= new LichVoice(Battle.Turn * 31 + (run?.Hall ?? 1));
                    string line = voice.Next(Battle, run?.Hall ?? 1, playerFrom, from, expected);
                    if (line.Length > 0 && Battle.Phase == Phase.Player && !Battle.Check) Hud.Banner(Who + line + "»", Palette.Hex("#8FE08A"), 3.2f);
                }
            }
            playerFrom = turnLog = Battle.Log.Count;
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
                    if (a == Ability.Ricochet) zone = Battle.RicochetChain(h).Select(u => u.Cell);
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
            // the Lich's guess at this turn's first move, until the player makes one
            if (Battle.Phase == Phase.Player && Battle.ForeseenTurn == Battle.Turn && Battle.ForeseenMove is { } guess && !Battle.Log.Skip(turnLog).Any(x => Battle.Get(x.Unit) is { Born: Side.Player } && x.Type is Ev.Move or Ev.Attack or Ev.Shot or Ev.Say)
                && Fig(guess.who) is { } gf && Battle.Get(guess.who) is { Alive: true })
            {
                lines.Add((gf.transform.position + Vector3.up * 0.9f, At(guess.at) + Vector3.up * 0.15f, new Color(0.55f, 1f, 0.5f, 0.85f)));
                if (guessShown != Battle.Turn) { guessShown = Battle.Turn; Float(gf, "Лич ждёт этого", new Color(0.55f, 1f, 0.5f), 26); SecretWords.Stamp("Алгоритм"); }   // his foresight: the spell that reads the player
            }
            var queen = Battle.Alive(Side.Enemy).FirstOrDefault(u => u.Kind == Kind.Queen);
            Overlay.Set("aura", queen != null ? Battle.Cells().Where(c => Battle.InAura(queen, c) && !Battle.Board.IsBlocked(c)).ToList() : new List<Cell>(), Glow.Dead);
            Overlay.Set("graves", Battle.Alive(Side.Enemy).Any(u => u.Kind == Kind.Necromancer) ? Battle.Graves.ToList() : new List<Cell>(), Glow.Dead);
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
                        if (e.Type == Ev.Push) yield return f.HopTo(At(e.To), 0.2f / Speed, 0.1f);
                        else if (f.Kind == Kind.Knight && walk == null) yield return f.HopTo(At(e.To), Mathf.Clamp(far * 0.12f, 0.3f, 0.5f) / Speed, 1.1f);   // the knight leaps
                        else yield return f.Glide((walk != null && walk.Count > 1 ? walk : new List<Cell> { e.To }).Select(At).ToList(), 3.4f * Speed);   // round the corners, not through the walls
                        if (e.Type == Ev.Move) { Fx.Dust(At(e.To), new Color(0.55f, 0.48f, 0.42f, 0.6f), 5, 0.28f, 0.32f, 0.55f); Sfx.Play("land", 0.8f); }   // set down: a thud and a puff
                        Recolour(e.Unit, e.To);
                        break;
                    case Ev.Swap:
                        Say(e.Unit, e.Text, Ui.Blue);
                        Sfx.Play("step");
                        Fx.Flash(At(e.From) + Vector3.up * 0.6f, Palette.Hex("#C090FF"), 1.2f, 0.3f);
                        Fx.Flash(At(e.To) + Vector3.up * 0.6f, Palette.Hex("#C090FF"), 1.2f, 0.3f);
                        var g = Fig(e.Other);
                        if (g != null) StartCoroutine(g.HopTo(At(e.From), 0.5f / Speed, 1f));
                        if (f != null) yield return f.HopTo(At(e.To), 0.5f / Speed, 1.6f);
                        Recolour(e.Unit, e.To);
                        if (g != null) { yield return Wait(0.08f); Recolour(e.Other, e.From); }
                        break;
                    case Ev.Attack:
                        if (f != null) yield return f.Lunge(At(e.To), 0.3f / Speed);
                        var hitter = Battle.Get(e.Unit);
                        if (hitter?.Kind == Kind.Rook) Fx.Slam(At(e.To), Tint(hitter));
                        else yield return Fx.Slash(At(e.From), At(e.To), Tint(hitter));
                        break;
                    case Ev.Shot:
                    case Ev.Bounce:
                        if (e.Type == Ev.Bounce) SecretWords.Stamp("Рикошет");
                        Sfx.Play(e.Type == Ev.Shot ? "shot" : "bounce");
                        var shotFrom = e.Type == Ev.Shot ? Chest(e.Unit, e.From) : At(e.From) + Vector3.up * 0.6f;
                        if (Battle.Get(e.Unit) is { Kind: Kind.Archer }) yield return Fx.Arrow(shotFrom, At(e.To) + Vector3.up * 0.6f, Palette.Hex("#E8D2B0"), 20f * Speed);
                        else yield return Fx.Orb(shotFrom, At(e.To) + Vector3.up * 0.6f, BoltColour(e.Unit), 14f * Speed);
                        break;
                    case Ev.Blast:
                        Overlay.Set("blast", e.Cells.ToList(), Glow.Danger);   // the area burns red a moment: seen, but no time to run
                        Sfx.Play("check", 0.5f);
                        yield return Wait(0.45f);
                        Overlay.Clear("blast");
                        Sfx.Play("blast", e.Cells.Length > 9 ? 1f : 0.5f);
                        var blaster = Battle.Get(e.Unit);
                        if (blaster?.Kind == Kind.Mage) yield return Fx.Curse(e.Cells.Select(c => At(c)).ToArray(), At(e.To), Palette.Hex("#B070FF"));
                        else if (e.Cells.Length > 9 || e.Text.Length > 0) yield return Fx.Explosion(At(e.To) + Vector3.up * 0.3f, 2.4f, Palette.Hex("#FF8A3C"), Rig);
                        else yield return Fx.Stomp(At(e.To), Tint(blaster), Rig);
                        break;
                    case Ev.Hit:
                        if (f == null) break;
                        f.ShownHp = e.Hp;
                        bool kill = e.Hp <= 0;
                        if (Battle.Get(e.Unit) is { Kind: Kind.Queen } q && e.Hp > 0 && e.Hp <= q.MaxHp / 2 && e.Hp + e.Amount > q.MaxHp / 2)
                        {   // her fury: only for the eyes
                            Hud.Title("Ярость Лича", "Половина её сил потеряна", Palette.Hex("#9CFF8A"), 2f);
                            Sfx.Play("queen");
                            Fx.Wave(f.transform.position + Vector3.up * 0.1f, Palette.Hex("#9CFF8A"), 1.8f, 40);
                            Fx.Shake(Rig, 0.4f, 0.14f);
                        }
                        bool spell = Battle.Get(e.Other) is { Kind: Kind.Bishop or Kind.ShadowBishop or Kind.Mage or Kind.Necromancer or Kind.Queen or Kind.Algorithm };
                        Sfx.Play(spell ? "spell" : "hit", kill ? 1f : 0.85f);   // a mage's blow lands as magic, not steel
                        Float(f, "-" + e.Amount, kill ? Ui.Gold : Ui.Red, Mathf.Min(86, 44 + e.Amount * 3));
                        var chest = f.transform.position + Vector3.up * 0.6f;
                        Fx.Flash(chest, Palette.Hex("#FFE2B8"), kill ? 1.3f : 0.8f, 0.16f);
                        Fx.Embers(chest, Palette.Hex("#FFB070"), kill ? 22 : 10, kill ? 3.6f : 2.6f, 0.08f, 0.5f);
                        Fx.Shake(Rig, kill ? 0.32f : 0.14f, kill ? 0.16f : 0.04f + e.Amount * 0.006f);
                        Slow(kill ? 0.55f : 0.06f + e.Amount * 0.004f, kill ? 0.28f : 0.03f);   // a blow stops the world for a blink, a kill slows it
                        yield return f.Recoil(Fig(e.Other) is { } by ? by.transform.position : f.transform.position + f.transform.forward, 0.3f / Speed, kill ? 0.42f : 0.18f + e.Amount * 0.012f);
                        break;
                    case Ev.Heal:
                        if (f == null) break;
                        f.ShownHp = e.Hp;
                        Sfx.Play("heal");
                        Float(f, "+" + e.Amount, Ui.Green, 44);
                        Fx.Mend(f.transform.position, Palette.Hex("#A6F08A"));
                        yield return Wait(0.3f);
                        break;
                    case Ev.Die:
                        if (f == null) break;
                        Sfx.Play("die");
                        var soul = Battle.Get(e.Unit) is { Born: Side.Enemy } ? Palette.Hex("#8FE08A") : Palette.Hex("#FFE6B0");
                        Fx.Fall(f.transform.position, soul);
                        Fx.Wave(f.transform.position + Vector3.up * 0.1f, soul, 1.1f, 28);
                        Fx.Rising(f.transform.position, soul, 16, 0.35f, 2.2f, 1.1f, 0.12f);
                        bool ours = Battle.Get(e.Unit) is { Born: Side.Player };
                        if (ours)
                        {   // one word on the fall, at once; the turn's own line after it keeps quiet
                            voice ??= new LichVoice(Battle.Turn * 31 + (run?.Hall ?? 1));
                            string said = voice.OnFall(Battle.Get(e.Unit).Def.Name);
                            if (said != "") Hud.Banner(Who + said + "»", Palette.Hex("#8FE08A"), 1.8f);
                        }
                        yield return f.Die(0.5f / Speed);
                        int standing = Figures.Values.Count(x => x != null && !x.Dead && Battle.Get(x.UnitId) is { Born: Side.Player });
                        if (ours && standing <= 3 && standing > 0 && !lastStand && Battle.Phase is not (Phase.Lost or Phase.Won))
                        {
                            lastStand = true;
                            yield return Wait(0.6f);
                            Hud.Title("Последний рубеж", "В строю " + standing + (standing == 1 ? " фигура" : " фигуры"), Ui.Red, 2.2f);
                            Sfx.Play("stand");
                            Fx.Shake(Rig, 0.35f, 0.1f);
                            yield return Wait(1f);
                        }
                        if (Battle.Relics.ContainsKey(e.To)) RefreshRelics();
                        break;
                    case Ev.Revive:
                        if (f == null) break;
                        f.transform.position = At(e.To);   // it rises where it fell, or beside it
                        f.ShownHp = e.Hp;
                        Sfx.Play("heal");
                        Float(f, e.Text, Ui.Gold, 36);
                        Fx.Mend(f.transform.position, Ui.Gold);
                        yield return f.Appear();
                        break;
                    case Ev.Spawn:
                        var born = Battle.Get(e.Unit);
                        if (born == null) break;
                        if (Battle.Get(e.Other) is { Kind: Kind.Incubator }) SecretWords.Stamp("Инкубатор");
                        Sfx.Play("spawn");
                        var nf = Place(born);
                        nf.ShownHp = e.Hp;
                        nf.transform.position = At(e.To);
                        Fx.Dust(At(e.To), new Color(0.3f, 0.55f, 0.25f, 0.7f), 5, 0.3f, 0.45f, 0.8f);
                        Fx.Rising(At(e.To), Palette.Hex("#8FE08A"), 8, 0.3f, 1.2f, 0.8f, 0.09f);
                        yield return nf.Appear();
                        break;
                    case Ev.Transform:
                        if (f == null) break;
                        SecretWords.Stamp("Наследник");
                        Sfx.Play("win");
                        RefreshRelics();
                        f.Body(Level, Battle.Get(e.Unit));
                        f.SetColour(Battle.IsWhite(e.To));
                        f.ShownHp = e.Hp;
                        Fx.Rising(f.transform.position, Ui.Gold, 24, 0.4f, 2.6f, 1.2f, 0.12f);
                        Fx.Wave(f.transform.position, Ui.Gold, 0.9f, 18);
                        Hud.Banner(e.Text, Ui.Gold, 1.4f);
                        yield return f.Appear();
                        break;
                    case Ev.Status:
                        Sfx.Play("status", 0.6f);
                        Say(e.Unit, e.Text, Ui.Blue);
                        if (f != null) Spell(f, e.Text);
                        yield return Wait(0.18f);
                        break;
                    case Ev.Item:
                        Sfx.Play("status");
                        if (Battle.Get(e.Other) is { Born: Side.Enemy } user)
                        {
                            var on = Battle.Get(e.Unit);
                            if (Fig(e.Other) is { } who && Rig.Away(who.transform.position)) Rig.Focus(who.transform.position);
                            Hud.ShowItem((ItemId)e.Amount, user.Def.Name + " применяет", on == null || on == user ? "На себя" : "На кого: " + on.Def.Name, 2.4f);
                            if (Fig(e.Other) is { } uf) { Fx.Wave(uf.transform.position, Ui.Red, 0.8f, 16); Fx.Rising(uf.transform.position, Ui.Red, 12, 0.3f, 1.6f, 0.9f); }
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
                    case Ev.Roll:
                        yield return Fx.Die(Cam, e.Text == "Кубик", e.Amount, Speed);
                        break;
                    case Ev.EnemyAp:
                        Hud.EnemyAp(e.Amount);
                        break;
                    case Ev.Ap:
                        Say(e.Unit, e.Text, Ui.Gold);
                        Fx.Rising(At(e.To), Ui.Gold, 18, 0.3f, 2.4f, 1.1f, 0.11f);
                        Sfx.Play("coin");
                        Hud.RefreshTop();
                        yield return Wait(0.25f);
                        break;
                    case Ev.Say:
                        if (e.Text == "Жертва" && Battle.Get(e.Unit) is { Born: Side.Player }) SecretWords.Stamp("Жертва");
                        if (Battle.Get(e.Unit) is { Born: Side.Player } && Defs.Abilities.FirstOrDefault(d => d.Value.Name == e.Text).Key is var used && Defs.Abilities[used].Name == e.Text && !Defs.Abilities[used].Innate) Hud.Recorded(used);
                        if ((e.Text.StartsWith("Герцогиня: ") || e.Text.StartsWith("Архилич: ")) && e.Amount > 0)   // one of the player's own abilities
                        {
                            var learnt = (Ability)(e.Amount - 1);
                            Sfx.Play("status");
                            Hud.ShowLearned(learnt, 2.2f);
                            if (f != null) { Fx.Wave(f.transform.position, Ui.Red, 0.9f, 18); Fx.Rising(f.transform.position, Ui.Red, 14, 0.3f, 1.8f, 1f); }
                            yield return Wait(1.6f);
                            break;
                        }
                        if (e.Text.StartsWith("Лич") || e.Text.StartsWith("Архилич") || e.Text.StartsWith("Трофей")) { Hud.Banner(e.Text, Palette.Hex("#8FE08A"), 1.5f); yield return Wait(0.7f); }
                        else Say(e.Unit, e.Text, Ui.Cream);
                        break;
                    case Ev.Miss:
                        if (f != null) { yield return f.Lunge(At(e.To), 0.25f / Speed); Float(f, e.Text, Ui.Grey, 32); }
                        break;
                    case Ev.Lose:
                        Sfx.Play("lose");
                        var mate = Battle.Log.LastOrDefault(x => x.Type == Ev.Hit && Battle.Get(x.Unit) is { Kind: Kind.King });
                        if (mate != null && Battle.Get(mate.Other) is { } killer && Fig(killer.Id) is { } kf)
                        {   // the last frame: who took the duke
                            Rig.Focus(kf.transform.position);
                            Rig.Zoom(Mathf.Max(TableCamera.MinZoom, Rig.ZoomLevel * 0.7f));
                            Fx.Flash(kf.transform.position + Vector3.up, Ui.Red, 1.4f, 0.5f);
                            Hud.Title("Герцог пал", "Последний удар: " + killer.Def.Name, Ui.Red, 2.6f);
                            yield return Wait(2f);
                        }
                        else { Hud.Banner(e.Text, Ui.Red, 2f); yield return Wait(1f); }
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
                checkShown = true;
                Hud.Banner("ШАХ! Спаси Герцога", Ui.Red, 1.8f);
                Sfx.Play("check");
                if (Fig(Battle.King.Id) is { } kf)
                {
                    Rig.Focus(kf.transform.position);
                    Fx.Wave(kf.transform.position + Vector3.up * 0.1f, Ui.Red, 1.3f, 30);
                    Fx.Shake(Rig, 0.25f, 0.08f);
                }
            }
            Busy = true;   // the caller lets go
        }

        // Who speaks: the Lich, or in the hidden hall the Algorithm (a mind without a voice: its words are only written)
        string Who => "Архилич: «";   // the only one who speaks in the dungeon
        int enemyCheck = -1;
        bool checkShown, lastStand;   // the check is on the screen; the squad is down to three
        float beat;

        // While the king is in check his heart is heard; the moment he is out of it, the room breathes again. The music
        // grows with the danger: a check, three figures left, the Queen.
        void Alarm()
        {
            bool mine = Battle.Phase == Phase.Player;
            if (checkShown && mine && !Busy && !Battle.Check) { checkShown = false; Hud.Banner("Шах снят", Ui.Gold, 1.2f); Sfx.Play("heal"); }
            if (!mine) checkShown = false;
            if (checkShown && Time.unscaledTime > beat) { beat = Time.unscaledTime + 0.9f; Sfx.Play("heart"); }
            int left = Figures.Values.Count(f => f != null && !f.Dead && Battle.Get(f.UnitId) is { Born: Side.Player });
            Sfx.Danger = Battle.Phase is Phase.Won or Phase.Lost ? 0f
                : Mathf.Max(checkShown ? 1f : 0f, left <= 3 ? 0.75f : 0f, Battle.Units.Any(u => u.Kind == Kind.Queen && u.Alive) ? 0.5f : 0f);
            Hud.Alarm(checkShown);
        }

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

        // Each side and kind has its colour: ours warm gold, the bishop's magic blue; the enemies' ember red, the Queen's green.
        Color Tint(Unit u) => u == null ? Ui.Gold : u.Kind switch
        {
            Kind.Bishop => Palette.Hex("#8FD8FF"),
            Kind.Queen or Kind.Necromancer => Palette.Hex("#7CFF8A"),
            Kind.Mage => Palette.Hex("#B070FF"),
            Kind.Slime or Kind.SmallSlime => Palette.Hex("#9CE05A"),
            _ => u.Born == Side.Player ? Palette.Hex("#FFC46A") : Palette.Hex("#FF6A4A"),
        };

        // A spell or a state taking hold of a figure, by its name.
        void Spell(Figurine f, string what)
        {
            var at = f.transform.position;
            switch (what)
            {
                case "Оглушён": StartCoroutine(Fx.Circle(f.transform, f.Head + Vector3.up * 0.15f, Palette.Hex("#FFE08A"))); break;
                case "Подчинён": StartCoroutine(Fx.Circle(f.transform, f.Head + Vector3.up * 0.15f, Palette.Hex("#C090FF"), 1.1f)); Fx.Wave(at, Palette.Hex("#C090FF"), 0.8f, 16); break;
                case "Агро": Fx.Wave(at, Ui.Red, 0.7f, 14); break;
                case "Спрятан": Fx.Dust(at, Fx.SmokeColour, 8, 0.35f, 0.7f, 1f); break;
                case "Острые углы": Fx.Embers(at + Vector3.up * 0.6f, Ui.Red, 12, 2.4f, 0.07f, 0.5f); break;
                case "Связаны": Fx.Rising(at, Palette.Hex("#FF7AD0"), 10, 0.3f, 1.2f, 0.8f); break;
                case "Реинкарнация": Fx.Rising(at, Ui.Gold, 10, 0.3f, 1.4f, 0.9f); break;
                case "Кандалы": Fx.Dust(at, Fx.DustColour, 4, 0.25f, 0.35f, 0.6f); Fx.Embers(at + Vector3.up * 0.3f, Palette.Hex("#C8C0B8"), 8, 1.6f, 0.06f, 0.4f); break;
                default:
                    if (what.StartsWith("+")) Fx.Rising(at, Ui.Gold, 10, 0.3f, 1.4f, 0.8f);   // more damage, free moves
                    break;
            }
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

        // ---- the weight of a blow: the world slows (timeScale) for a moment, then comes back by itself
        float slowTill, slowScale = 1f;

        void Slow(float seconds, float scale)
        {
            if (Speed > 2f) return;   // the tests play fast
            if (Time.unscaledTime >= slowTill) slowScale = 1f;
            slowTill = Mathf.Max(slowTill, Time.unscaledTime + seconds);
            slowScale = Mathf.Min(slowScale, scale);
        }

        void OnDisable() { Time.timeScale = 1f; Sfx.Danger = 0f; }

        void Update()
        {
            Time.timeScale = Time.unscaledTime < slowTill ? slowScale : 1f;
            Alarm();
            if (!Busy) foreach (var u in Battle.Units) if (Fig(u.Id) is { } f && !f.Dead) f.Pose(u);   // not before it has been played
            foreach (var f in Figures.Values) if (f != null) f.Picked = !Busy && Selected != null && f.UnitId == Selected.Id;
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
            if (keys.xKey.wasPressedThisFrame) { Speed = Speed > 1.5f ? 1f : 2f; Hud.Banner(Speed > 1.5f ? "Скорость ×2" : "Скорость ×1", Ui.Cream, 1f); }   // the enemies' turn, quicker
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
