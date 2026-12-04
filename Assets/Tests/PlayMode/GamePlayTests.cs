using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jam.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Jam.PlayTests
{
    // The real game, clicked through its own buttons and cells. With the environment variable JAM_SHOTS=<dir> it also saves
    // pictures of what the player sees.
    public class GamePlayTests
    {
        Game game;
        static string Shots => System.Environment.GetEnvironmentVariable("JAM_SHOTS");

        [SetUp]
        public void SetUp()
        {
            Settings.Volatile = true;   // tests don't touch what the player has chosen
            Settings.Reset();
            Hud.FreshHints();
            BattleView.Speed = 12f;
            BattleView.AutoEnd = 9999f;   // the tests end their turns themselves
            LichMind.Fresh();
            game = Game.Create(7);
        }

        [TearDown]
        public void TearDown()
        {
            BattleView.AutoEnd = 4f;
            BattleView.Speed = 1f;
            LichMind.Fresh();
            if (game != null) Object.Destroy(game.gameObject);
        }

        public static void Shot(Game game, string name)
        {
            if (string.IsNullOrEmpty(Shots)) return;
            Directory.CreateDirectory(Shots);
            const int W = 1600, H = 900;
            var cam = game.Cam;
            var rt = new RenderTexture(W, H, 24);
            cam.targetTexture = rt;
            if (game.Rig.enabled) game.Rig.Snap();
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude).Where(c => c.isRootCanvas).OrderBy(c => c.sortingOrder).ToList();
            float d = 1f;
            foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = d; d -= 0.2f; }
            Canvas.ForceUpdateCanvases();
            foreach (var m in game.GetComponentsInChildren<MonoBehaviour>()) if (m is Hud || m is Game) m.SendMessage("LateUpdate");
            Canvas.ForceUpdateCanvases();
            cam.Render(); cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(Shots, name + ".png"), tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            foreach (var c in canvases) c.renderMode = RenderMode.ScreenSpaceOverlay;
            Object.Destroy(tex);
        }

        Button Find(string name) => game.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == name);

        void Press(string name)
        {
            var b = Find(name);
            Assert.NotNull(b, "button " + name + " on screen " + game.ScreenName);
            Assert.IsTrue(b.interactable, name);
            b.onClick.Invoke();
        }

        IEnumerator Settle(float max = 30f)
        {
            float till = Time.realtimeSinceStartup + max;
            yield return null;
            while (game.View != null && game.View.Busy && Time.realtimeSinceStartup < till) yield return null;
            Assert.IsTrue(game.View == null || !game.View.Busy, "the fight never settled");
            yield return null;
        }

        IEnumerator ToFight()
        {
            yield return null;
            Press("Start");
            yield return null;
            foreach (var b in game.GetComponentsInChildren<Button>().Where(b => b.name == "Take").Take(1)) b.onClick.Invoke();
            yield return null;
            Press("Go");
            yield return new WaitForSeconds(0.5f);
            Assert.NotNull(game.View);
        }

        [UnityTest]
        public IEnumerator Title_Help_Ability_ThenTheFight()
        {
            yield return new WaitForSeconds(0.2f);
            Assert.AreEqual("title", game.ScreenName);
            Shot(game, "01_title");
            Press("How");
            yield return null;
            Shot(game, "02_help");
            Press("Back");
            yield return null;
            Press("Start");
            yield return null;
            Shot(game, "03_ability");
            game.GetComponentsInChildren<Button>().First(b => b.name == "Take").onClick.Invoke();
            yield return null;
            Shot(game, "04_remember");
            Press("Go");
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(Phase.Deploy, game.View.Battle.Phase);
            Assert.AreEqual(6 + game.Level.Map.Foes.Count, game.View.Figures.Count);
            Shot(game, "05_deploy");
        }

        [UnityTest]
        public IEnumerator Settings_OpenFromTheTitle_ChangeAndReset()
        {
            yield return new WaitForSeconds(0.2f);
            Press("Settings");
            yield return null;
            Assert.AreEqual("settings", game.ScreenName);
            game.GetComponentsInChildren<Slider>().First(x => x.name == "Master").value = 0.25f;
            Assert.AreEqual(0.25f, AudioListener.volume, 0.001f);
            for (int i = 0; i < 5; i++) { Press("Tab" + i); yield return null; Shot(game, "02_settings" + i); }
            Press("Tab2"); yield return null;
            Press("AutoEndMore"); yield return null;
            Assert.IsFalse(Settings.AutoEnd);
            Press("SpeedMore"); yield return null;
            Assert.AreEqual(1.5f, BattleView.Speed);
            Press("Reset"); yield return null;
            Assert.IsTrue(Settings.AutoEnd);
            Assert.AreEqual(1f, AudioListener.volume);
            Press("Back"); yield return null;
            Assert.AreEqual("title", game.ScreenName);
        }

        [Test]
        public void Brain_AnyServiceCanBeChosen_AKeyNeverGoesInTheOpen()
        {
            Brain.Choose(1);
            Assert.AreEqual("нет ключа", Brain.Missing, "tests never see the real key");
            Brain.SetKey(" sk-one\n");
            Assert.AreEqual("sk-one", Brain.Key);
            Assert.IsNull(Brain.Missing);
            StringAssert.Contains("json_schema", LichMind.Body("r", "s"));
            Brain.Choose(2);   // each service has its own key
            Assert.IsFalse(Brain.HasKey);
            Assert.AreEqual("не указана модель", Brain.Missing);
            Brain.SetModel("some-model");
            Brain.SetKey("two");
            Assert.IsNull(Brain.Missing);
            StringAssert.DoesNotContain("json_schema", LichMind.Body("r", "s"));
            StringAssert.DoesNotContain("two", LichMind.Body("r", "s"));
            Brain.Choose(Brain.Services.Length - 1);
            Brain.SetModel("m");
            Brain.SetKey("three");
            Brain.SetUrl("http://example.com/v1");
            Assert.AreEqual("адрес должен начинаться с https://", Brain.Missing);
            Brain.SetUrl("http://localhost:1234/v1/chat/completions");
            Assert.IsNull(Brain.Missing);
            Brain.Choose(0);
            Assert.IsFalse(LichMind.On);
            Brain.Choose(1);
            Assert.AreEqual("sk-one", Brain.Key);
        }

        [Test]
        public void Brain_AnswersOfBothKinds_AreUnderstood()
        {
            var o = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<EnemyOption>> { [3] = new() { new EnemyOption(), new EnemyOption() } };
            string inner = LichMind.Quote("```json\n{\"orders\":[{\"enemy\":3,\"option\":1}],\"line\":\"Бойся\"}\n```");
            var got = LichMind.Read("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":" + inner + "}}]}", o, out var line);
            Assert.AreSame(o[3][1], got[3]);
            Assert.AreEqual("Бойся", line);
            Assert.AreSame(o[3][1], LichMind.Read("{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":" + inner + "}]}", o, out _)[3]);
            Assert.IsNull(LichMind.Read("{\"choices\":[{\"message\":{\"content\":\"не знаю\"}}]}", o, out _));
        }

        [UnityTest]
        public IEnumerator Menu_OpensOverTheScreensBetweenFights_AndComesBack()
        {
            yield return null;
            Press("Start"); yield return null;
            Assert.AreEqual("ability", game.ScreenName);
            Press("MenuOver"); yield return null;
            Assert.AreEqual("menu", game.ScreenName);
            Press("Settings"); yield return null;
            Press("Back"); yield return null;
            Press("Resume"); yield return null;
            Assert.AreEqual("ability", game.ScreenName);
            typeof(Run).GetProperty("Auction").SetValue(game.Run, new Auction(game.Run));
            game.Run.Items.AddRange(new[] { ItemId.Hammer, ItemId.Cloak, ItemId.Sands, ItemId.Stick });
            typeof(Run).GetProperty("Gold").SetValue(game.Run, 60);
            game.ShowAuction(); yield return null;
            Assert.IsTrue(Find("Bid0").GetComponentInChildren<Text>().text.StartsWith("Сумка полна"));
            Press("MenuOver"); yield return null;
            Press("Resume"); yield return null;
            Assert.AreEqual("auction", game.ScreenName);
        }

        [UnityTest]
        public IEnumerator Hints_AreShownInTheFirstFight_Once()
        {
            yield return ToFight();
            var v = game.View;
            v.Ready();
            yield return Settle();
            Assert.IsTrue(v.Hud.HintShown);
            for (int i = 0; i < 3; i++) { Press("HintOk"); yield return null; }
            Assert.IsFalse(v.Hud.HintShown);
            Assert.IsTrue(Settings.Hints, "the next launch shows them again");
        }

        [Test]
        public void Lich_WithoutAMind_SpeaksForItself_NeverTheSameTwiceRunning()
        {
            Assert.GreaterOrEqual(LichMind.Lines.Length, 15);
            var b = new Battle(new Jam.Core.Grid(8, 8), 1);
            b.Add(Side.Player, Kind.King, new Cell(0, 0));
            b.Add(Side.Enemy, Kind.Swordsman, new Cell(7, 7));
            string last = "";
            int said = 0;
            for (int i = 0; i < 200; i++)
            {
                string line = LichMind.Canned(b, 0);
                if (line.Length == 0) continue;
                said++;
                Assert.AreNotEqual(last, line);
                last = line;
            }
            Assert.Greater(said, 15);
            Assert.Less(said, 90);
        }

        [UnityTest]
        public IEnumerator Pause_Settings_AndBackToTheFight()
        {
            yield return ToFight();
            game.ShowMenu();
            yield return null;
            Press("Settings"); yield return null;
            Press("Back"); yield return null;
            Assert.AreEqual("menu", game.ScreenName);
            Press("ToTitle"); yield return null;
            Assert.AreEqual("ask", game.ScreenName);
            Press("No"); yield return null;
            Press("Resume"); yield return null;
            Assert.AreEqual("", game.ScreenName);
            Assert.NotNull(game.View);
        }

        // Heard, not just started: one listener, recordings for the sounds of the fight, the ambience playing.
        [UnityTest]
        public IEnumerator Sounds_AreRecordings_AndCanBeHeard()
        {
            yield return null;
            Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length);
            foreach (var name in new[] { "step", "hit", "shot", "bounce", "blast", "heal", "die", "spawn", "status", "check", "turn", "coin", "door", "vane", "wind", "dark", "time", "click", "win", "lose", "rocks", "chain", "whisper", "drip" })
                Assert.AreEqual(2, Sfx.Takes(name).Length, name);
            foreach (var name in Sfx.Noises) Assert.Greater(Sfx.Takes(name).Length, 0, name);
            var loops = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude).Where(a => a.loop).ToList();
            Assert.AreEqual(3, loops.Count);
            Assert.IsTrue(loops.All(a => a.isPlaying && a.volume > 0f && a.spatialBlend == 0f));
            Sfx.Play("hit");
            yield return null;
            Assert.IsTrue(Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude).Any(a => a.name == "Sfx" && a.isPlaying && a.GetComponent<AudioReverbFilter>() != null));
        }

        [UnityTest]
        public IEnumerator Fight_VaneThenMovesAndEndTurn()
        {
            yield return ToFight();
            var v = game.View;
            var king = v.Battle.King;
            var corner = new Cell(v.Level.Map.StartX, v.Level.Map.StartY);
            v.ClickCell(king.Cell);
            v.ClickCell(corner);
            yield return Settle();
            Assert.AreEqual(corner, king.Cell);
            v.Ready();
            if (!string.IsNullOrEmpty(Shots)) { BattleView.Speed = 1f; yield return new WaitForSeconds(1.2f); Shot(game, "06_vane"); BattleView.Speed = 12f; }
            yield return Settle();
            Assert.AreEqual(Phase.Player, v.Battle.Phase);
            var rook = v.Battle.Units.First(u => u.Kind == Kind.Rook);
            v.ClickCell(rook.Cell);
            yield return null;
            Assert.AreSame(rook, v.Selected);
            Assert.Greater(v.Overlay.Cells("move").Count, 0);
            Shot(game, "07_rook");
            var bishop = v.Battle.Units.First(u => u.Kind == Kind.Bishop);
            v.ClickCell(bishop.Cell);
            yield return null;
            Shot(game, "08_bishop");
            // an enemy that can't be hit shows where it can go
            var foe = v.Battle.Alive(Side.Enemy).First(e => !v.Battle.AttackOptions(bishop).Any(o => o.target == e));
            v.ClickCell(foe.Cell);
            yield return null;
            Assert.AreSame(foe, v.Watched);
            Assert.Greater(v.Overlay.Cells("enemy").Count, 0);
            Shot(game, "08b_enemy");
            v.Select(king);
            yield return null;
            v.Select(bishop);
            yield return null;
            var to = v.Battle.MoveOptions(bishop).First();
            int ap = v.Battle.Ap;
            v.ClickCell(to);
            yield return Settle();
            Assert.AreEqual(to, bishop.Cell);
            Assert.AreEqual(ap - 1, v.Battle.Ap);
            for (int i = 0; i < 2 && v.Battle.Phase == Phase.Player; i++)
            {
                v.EndTurn();
                if (!v.Busy) v.EndTurn();   // a check asks twice
                yield return Settle();
            }
            Shot(game, "09_threats");
        }

        [UnityTest]
        public IEnumerator EveryHall_BuildsAndShowsItsFight()
        {
            yield return ToFight();
            for (int hall = 1; hall <= 4; hall++)
            {
                game.BuildHall(hall);
                game.StartFight();
                yield return new WaitForSeconds(0.2f);
                Shot(game, "hall" + hall + "_deploy");
                foreach (var f in game.View.Figures.Values)
                    Assert.Greater(f.GetComponentsInChildren<Renderer>().Length, 0, f.name);
                foreach (var u in game.View.Battle.Units)
                    Assert.IsFalse(game.View.Battle.Board.IsBlocked(u.Cell), u.Kind + " stands in a pillar in hall " + hall);
                game.Rig.Zoom(1.7f); for (int i = 0; i < 60; i++) yield return null; Shot(game, "hall" + hall + "_wide"); game.Rig.Zoom(1f);
                foreach (float yaw in new[] { 1f, -2f }) { game.Rig.Turn((int)yaw); for (int i = 0; i < 90; i++) yield return null; Shot(game, "hall" + hall + "_turn" + (int)yaw); }
            }
        }

        // The whole run, the enemies cut down by force, so every screen between the fights is seen.
        [UnityTest, Timeout(240000)]
        public IEnumerator WholeRun_ThroughEveryScreen()
        {
            yield return ToFight();
            for (int step = 0; step < 4; step++)
            {
                var v = game.View;
                Assert.AreEqual(step + 1, game.Run.Hall);
                v.Ready();
                yield return Settle();
                if (step == 2 || step == 3) Shot(game, "hall" + (step + 1) + "_fight");
                var b = v.Battle;
                var rook = b.Units.First(u => u.Kind == Kind.Rook);
                foreach (var e in b.Alive(Side.Enemy).ToList()) e.Hp = 0;
                var last = b.Units.First(u => u.Side == Side.Enemy);
                last.Hp = 1;
                var spot = b.Cells().First(c => b.Free(c) && Put(b, rook, last, c));
                b.TryAttack(rook, last);
                Assert.AreEqual(Phase.Won, b.Phase);
                v.EndTurn();
                v.ClickCell(new Cell(0, 0));
                game.SendMessage("FightOver");
                yield return null;
                if (step == 3) break;
                Assert.AreEqual("spoils", game.ScreenName);
                Shot(game, "spoils" + (step + 1));
                if (Find("Next") != null) Press("Next");
                else { game.GetComponentsInChildren<Button>().First(x => x.name == "Take").onClick.Invoke(); yield return null; Press("Go"); }
                yield return null;
                if (game.ScreenName == "auction")
                {
                    Shot(game, "auction1");
                    var bid = game.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name.StartsWith("Bid") && x.interactable);
                    if (bid != null) bid.onClick.Invoke();
                    yield return null;
                    if (game.ScreenName == "remember") { Press("Go"); yield return null; }
                    Shot(game, "auction2");
                    Press("Leave");
                    yield return null;
                }
                Assert.AreEqual("doors", game.ScreenName);
                yield return new WaitForSeconds(0.8f);
                Shot(game, "doors" + (step + 1));
                Press("Door" + (step == 0 ? 2 : 0));
                yield return new WaitForSeconds(1.5f);
                Assert.NotNull(game.View);
            }
            Assert.AreEqual("end", game.ScreenName);
            Shot(game, "end_won");
            game.ShowEnd(false);
            yield return null;
            Shot(game, "end_lost");
        }

        // Claude's answer is obeyed; rubbish and no network leave the enemies to their own mind, and the game goes on.
        [UnityTest, Timeout(120000)]
        public IEnumerator Lich_AnswersAreObeyed_FailuresAreNotNoticed()
        {
            yield return ToFight();
            var v = game.View;
            v.Ready();
            yield return Settle();
            Brain.SetKey("sk-test");
            string asked = "";
            LichMind.Fake = body =>
            {
                asked = body;
                string told = System.Text.RegularExpressions.Regex.Match(body, "враг (\\d+): ").Groups[1].Value;   // one it was asked about
                return "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"thinking\",\"text\":\"\"},{\"type\":\"text\",\"text\":" +
                    LichMind.Quote("{\"orders\":[{\"enemy\":" + told + ",\"option\":0},{\"enemy\":999,\"option\":0}],\"line\":\"Вам не уйти\"}") + "}]}";
            };
            v.EndTurn(); if (!v.Busy) v.EndTurn();
            yield return Settle();
            Assert.IsTrue(asked.Contains("claude-opus-5-5"));
            Assert.IsFalse(asked.Contains("sk-test"), "the key is never in the body");
            Assert.AreEqual(1, LichMind.Answers);
            Assert.AreEqual(Phase.Player, v.Battle.Phase);

            LichMind.Fake = _ => "rubbish";
            LogAssert.ignoreFailingMessages = true;
            v.EndTurn(); if (!v.Busy) v.EndTurn();
            yield return Settle();
            Assert.AreEqual(1, LichMind.Answers);
            Assert.AreNotEqual(Phase.Enemy, v.Battle.Phase);

            LichMind.Fake = null;
            Brain.Choose(Brain.Services.Length - 1);
            Brain.SetUrl("https://127.0.0.1:9/");   // nobody answers there
            Brain.SetModel("x");
            if (v.Battle.Phase == Phase.Player) { v.EndTurn(); if (!v.Busy) v.EndTurn(); yield return Settle(); }
            Assert.AreNotEqual(Phase.Enemy, v.Battle.Phase);
            LogAssert.ignoreFailingMessages = false;
        }

        // Random clicks on everything in every hall: nothing may break, and what is on screen must match the rules.
        [UnityTest]
        public IEnumerator LastPointSpentByAPawn_TheTurnStillPasses()
        {
            yield return ToFight();
            var v = game.View;
            var b = v.Battle;
            v.Ready(); yield return Settle();
            int turn = b.Turn;
            var pawn = b.Alive(Side.Player).First(u => u.Kind == Kind.Pawn && b.MoveOptions(u).Count > 0);
            typeof(Battle).GetProperty("Ap").SetValue(b, 1);
            v.Select(pawn);
            v.ClickCell(b.MoveOptions(pawn)[0]);
            yield return Settle();
            Assert.AreEqual(0, b.Ap);
            BattleView.AutoEnd = 1f;
            yield return new WaitForSeconds(1.5f);
            yield return Settle();
            Assert.AreEqual(turn + 1, b.Turn);
        }

        [UnityTest]
        public IEnumerator NoPointsLeft_TheTurnPassesByItself()
        {
            yield return ToFight();
            var v = game.View;
            var b = v.Battle;
            if (b.Phase == Phase.Deploy) { v.Ready(); yield return Settle(); }
            BattleView.AutoEnd = 1f;
            int turn = b.Turn;
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(turn, b.Turn, "there are points left");
            typeof(Battle).GetProperty("Ap").SetValue(b, 0);
            var knight = b.Alive(Side.Player).First(u => u.Kind == Kind.Knight);
            knight.FreeMoves = 1;
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(turn, b.Turn, "a free move is left");
            knight.FreeMoves = 0;
            var pawn = b.Alive(Side.Player).First(u => u.Kind == Kind.Pawn);
            v.Select(pawn);
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(turn, b.Turn, "a pawn that may be sacrificed is picked");
            v.Select(null);
            v.Hud.ToggleJournal();
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(turn, b.Turn, "the journal is open");
            v.Hud.ToggleJournal();
            yield return new WaitForSeconds(1.3f);
            yield return Settle();
            Assert.AreEqual(turn + 1, b.Turn);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator RandomClicks_NeverBreak([Values(1, 2, 3, 4)] int hall)
        {
            BattleView.Speed = 40f;
            yield return ToFight();
            var rng = new System.Random(hall);
            foreach (var a in Defs.Abilities.Keys) game.Run.Levels[a] = 1 + rng.Next(2);
            game.Run.Items.Clear();
            game.Run.Items.AddRange(new[] { ItemId.Kiznaiver, ItemId.Teleport, ItemId.Sands, ItemId.Stick });
            while (game.Run.Hall < hall) typeof(Run).GetProperty("Hall").SetValue(game.Run, hall);
            game.Run.CaptainItems.AddRange(new[] { ItemId.Thorns, ItemId.Cloak });
            game.Run.Learned.AddRange(new[] { Ability.Explosion, Ability.Stun, Ability.Trample });
            game.BuildHall(hall);
            game.StartFight();
            var v = game.View;
            v.Ready();
            yield return Settle();
            var b = v.Battle;
            b.King.Reincarnation = true;
            for (int n = 0; n < 140 && b.Phase == Phase.Player; n++)
            {
                switch (rng.Next(5))
                {
                    case 0:
                        var mine = b.Alive(Side.Player).ToList();
                        v.Select(mine[rng.Next(mine.Count)]);
                        break;
                    case 1:
                        if (v.Selected != null) v.Aim(b.AbilitiesOf(v.Selected).ElementAt(rng.Next(b.AbilitiesOf(v.Selected).Count())));
                        break;
                    case 2:
                        if (b.Items.Count > 0 && rng.Next(3) == 0) v.Hold(b.Items[rng.Next(b.Items.Count)]);
                        break;
                    default:
                        var glow = v.Overlay.Cells("move").Concat(v.Overlay.Cells("attack")).Concat(v.Overlay.Cells("aim")).ToList();
                        if (glow.Count > 0) v.ClickCell(glow[rng.Next(glow.Count)]);
                        break;
                }
                yield return Settle();
                if (b.King != null) b.King.Reincarnation = true;   // keeps the fight going
                if (b.Ap < 2 && b.Phase == Phase.Player) { v.EndTurn(); if (!v.Busy) v.EndTurn(); yield return Settle(); }
                if (b.Phase is Phase.Won or Phase.Lost) continue;
                foreach (var u in b.Units.Where(u => u.Alive))
                {
                    Assert.IsTrue(v.Figures.ContainsKey(u.Id), u.Kind + " has no figure");
                    var f = v.Figures[u.Id];
                    Assert.IsTrue(f.gameObject.activeSelf, u.Kind + " is hidden");
                    Assert.Less(Vector3.Distance(f.transform.position, v.Level.BoardToWorld(u.Cell)), 0.02f, u.Kind + " stands in the wrong place");
                    Assert.AreEqual(u.Hp, f.ShownHp);
                }
                foreach (var u in b.Units.Where(u => !u.Alive && v.Figures.ContainsKey(u.Id))) Assert.IsFalse(v.Figures[u.Id].gameObject.activeSelf, "a dead " + u.Kind + " stands");
                if (n == 40 || n == 110) Shot(game, "random" + hall + "_" + n);
            }
            Debug.Log($"hall {hall}: {b.Phase}, turn {b.Turn}, {b.Log.Count} events");
        }

        static bool Put(Battle b, Unit rook, Unit foe, Cell c)
        {
            var home = foe.Cell;
            foe.Cell = c;
            if (b.AttackOptions(rook).Any(o => o.target == foe)) return true;
            foe.Cell = home;
            return false;
        }
    }
}
