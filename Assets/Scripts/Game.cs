using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Jam
{
    // The whole run on screen: title, the first ability, halls, spoils, doors, the auction, the end. Built from code into the
    // empty Table scene.
    public partial class Game : MonoBehaviour
    {
        public const string SceneName = "Table";
        public Run Run { get; private set; }
        public BattleView View { get; private set; }
        public LevelView Level { get; private set; }
        public TableCamera Rig { get; private set; }
        public Camera Cam { get; private set; }
        public string ScreenName { get; private set; } = "";
        Transform ui, hallRoot;
        Image fade;
        RectTransform screen;
        readonly List<(RectTransform rt, Vector3 world)> doorTags = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OnLoad()
        {
            if (SceneManager.GetActiveScene().name != SceneName) return;
            Settings.Apply();
            Create();
        }

        static Mind chosenMind = Mind.Master;

        public static Game Create(int seed = 0)
        {
            var g = new GameObject("Game").AddComponent<Game>();
            g.Run = new Run(seed != 0 ? seed : Environment.TickCount) { Mind = chosenMind };   // the mind chosen on the title stays chosen
            g.ui = Ui.Canvas(g.transform, "Screens", 20);
            SecretWords.NewRun();
            SecretWords.Stamped += g.ShowStamp;
            g.screen = Ui.Rect(g.ui, "Screen", Ui.Mid, Vector2.zero, new Vector2(1920f, 1080f));
            g.fade = Ui.Box(g.ui, "Fade", Ui.Mid, Vector2.zero, new Vector2(5000f, 5000f), Color.clear);
            g.BuildHall(1);
            Sfx.Ambience();
            g.ShowTitle();
            return g;
        }

        // ---- the hall

        public void BuildHall(int hall)
        {
            if (hallRoot != null) { hallRoot.gameObject.SetActive(false); Destroy(hallRoot.gameObject); }
            hallRoot = new GameObject("Hall").transform;
            hallRoot.SetParent(transform, false);
            var map = LevelMap.Parse(HallText(hall));
            Level = new GameObject("Level").AddComponent<LevelView>();
            Level.transform.SetParent(hallRoot, false);
            var all = new HashSet<Cell>();
            for (int y = 0; y < map.Height; y++) for (int x = 0; x < map.Width; x++) all.Add(new Cell(x, y));
            Level.Build(map, all);
            VoidStage.Build(hallRoot, Level);
            var camGo = new GameObject("Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(hallRoot, false);
            camGo.AddComponent<AudioListener>();
            Cam = camGo.AddComponent<Camera>();
            VoidStage.Camera(Cam);
            Rig = camGo.AddComponent<TableCamera>();
            Rig.Frame(Level);
            Rig.Snap();
        }

        // The hall's map for this run: one of the generated ones (hall2_3...), or the hand-made one when there are none.
        string HallText(int hall)
        {
            int count = 1;
            while (Resources.Load<TextAsset>("Levels/hall" + hall + "_" + count) != null) count++;
            int v = Run.Variant(count);
            return Resources.Load<TextAsset>(v == 0 ? "Levels/hall" + hall : "Levels/hall" + hall + "_" + v).text;
        }

        public void StartFight()
        {
            Clear();
            var battle = Run.Enter(Level.Map.ToGrid(), HallPlan.From(Level.Map));
            View = BattleView.Create(hallRoot, Level, battle, Cam, Rig, Run.HallName(Run.Hall), Run);
            View.Over += FightOver;
            View.Menu += ShowMenu;
            View.Paused = () => ScreenName != "";
            if (Run.Hall <= Run.LastHall) LichShade.Create(Level);   // the voice of the run has a body over the table (not in the hidden hall: she has fallen)
            else LichShade.Create(null);
            View.Hud.Title(Run.HallName(Run.Hall), Run.HallRule(Run.Hall), Ui.Gold, 5.5f);   // what makes this hall unlike the others: still up when the dark has lifted
            string line = LichLine(Run.Hall);
            View.Hud.Banner(line, Palette.Hex("#8FE08A"), 4f);
        }

        public static string LichLine(int hall) => "Архилич: «" + LichVoice.Entry[Math.Clamp(hall, 1, LichVoice.Entry.Length) - 1] + "»";

        IEnumerator Emerge()
        {
            Level.Emerge(0f);
            fade.color = Color.black;
            for (float t = 0f; t < 1f; t += Time.deltaTime / (3f / BattleView.Speed))   // slow enough to watch the fires come up
            {
                fade.color = new Color(0f, 0f, 0f, 1f - Mathf.SmoothStep(0f, 1f, t * 1.6f));
                Level.Emerge(Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            fade.color = Color.clear;
            Level.Emerge(1f);
        }

        void FightOver()
        {
            if (View != null && View.Fx != null) View.Fx.DropDie();   // no die over the screens between the fights
            Run.Finish();
            if (View != null) View.Hud.gameObject.SetActive(false);
            if (Run.Stage == Stage.Lost) ShowEnd(false);
            else if (Run.Stage == Stage.Won) ShowEnd(true);
            else if (Run.Stage == Stage.Decoded) ShowDecode();
            else ShowSpoils();
        }

        // A secret word at work: a stamp in the corner, pressed in and gone.
        void ShowStamp(string word)
        {
            if (this == null || ui == null) return;
            var box = Ui.Framed(ui, "Stamp", new Vector2(0f, 1f), new Vector2(260f, -122f), new Vector2(380f, 124f), Ui.Red);   // the top-left corner: above every window, off the fight's middle
            Ui.Label(box.transform, Ui.Mid, new Vector2(0f, 30f), new Vector2(340f, 30f), 22, Ui.Cream, "секретное слово");
            Ui.Label(box.transform, Ui.Mid, new Vector2(0f, -12f), new Vector2(340f, 56f), 40, Ui.Red, word.ToUpperInvariant(), bold: true);
            box.transform.localRotation = Quaternion.Euler(0f, 0f, -7f);
            Sfx.Play("coin", 0.5f);
            StartCoroutine(Press(box.transform));
        }

        static IEnumerator Press(Transform box)
        {
            for (float t = 0f; t < 1f && box != null; t += Time.unscaledDeltaTime / 0.25f) { box.localScale = Vector3.one * Mathf.Lerp(1.7f, 1f, t * t); yield return null; }
            yield return new WaitForSecondsRealtime(2.2f);
            for (float t = 0f; t < 1f && box != null; t += Time.unscaledDeltaTime / 0.4f) { box.localScale = Vector3.one * (1f - t); yield return null; }
            if (box != null) Destroy(box.gameObject);
        }

        // ---- screens

        void Clear()
        {
            Ui.Wipe(screen);
            doorTags.Clear();
            ScreenName = "";
        }

        RectTransform Page(string name, string head, string sub, Vector2 size, float shade = 0.6f)
        {
            Clear();
            ScreenName = name;
            Ui.Box(screen, "Shade", Ui.Mid, Vector2.zero, new Vector2(5000f, 5000f), new Color(0.02f, 0.01f, 0.03f, shade), true);
            var box = Ui.Framed(screen, "Page", Ui.Mid, Vector2.zero, size, Ui.Gold);
            Ui.Label(box.transform, Ui.Mid, new Vector2(0f, size.y / 2f - 60f), new Vector2(size.x - 60f, 70f), 48, Ui.Gold, head, bold: true);
            Ui.Divider(box.transform, new Vector2(0f, size.y / 2f - 100f), Mathf.Min(620f, size.x - 120f), Ui.Gold);
            if (sub != null) Ui.Label(box.transform, Ui.Mid, new Vector2(0f, size.y / 2f - 138f), new Vector2(size.x - 80f, 60f), 26, Ui.Cream, sub);
            return (RectTransform)box.transform;
        }

        // The story in four lines, one after another; a click goes on at once.
        public static readonly string[] Intro =
        {
            "Герцогиня ушла под землю искать лекарство от смерти. Нашла того, кто им торгует.",
            "Лич не убивает гостей сразу. Он их изучает — и каждый следующий умирает быстрее.",
            "Через месяц из подземелья донёсся чужой голос. Он звал Герцога по имени.",
            "Герцог взял пятерых и спустился. Голос ждал.",
        };

        public void ShowIntro()
        {
            var p = Page("intro", "Эндшпиль", null, new Vector2(1400f, 660f), 0.85f);
            MenuOver(ShowIntro);
            var lines = new List<Text>();
            for (int i = 0; i < Intro.Length; i++)
            {
                var t = Ui.Label(p, Ui.Mid, new Vector2(0f, 150f - i * 92f), new Vector2(1250f, 86f), i == Intro.Length - 1 ? 36 : 32, i == Intro.Length - 1 ? Ui.Gold : Ui.Cream, Intro[i]);
                t.color = new Color(t.color.r, t.color.g, t.color.b, 0f);
                lines.Add(t);
            }
            Ui.Button(p, "Go", Ui.Mid, new Vector2(0f, -258f), new Vector2(340f, 84f), "В подземелье", 34, ShowFirstAbility);
            StartCoroutine(Reveal(lines));
        }

        static IEnumerator Reveal(List<Text> lines)
        {
            foreach (var t in lines)
            {
                for (float k = 0f; k < 1f && t != null; k += Time.unscaledDeltaTime / 0.8f) { t.color = new Color(t.color.r, t.color.g, t.color.b, k); yield return null; }
                if (t == null) yield break;   // gone on already
                t.color = new Color(t.color.r, t.color.g, t.color.b, 1f);
                float said = Sfx.Voice(t.text);
                yield return new WaitForSecondsRealtime(Mathf.Max(1.1f, said + 0.3f));   // the next line waits for the voice: it never cuts it
            }
        }

        // The secret end: she has fallen, but the voice goes on. Дешифровка.
        public static readonly string[] Decode =
        {
            "Герцогиня вздохнула — сама, впервые за год. Но голос под троном не умолк.",
            "«Ты сломал мою куклу. Я не сержусь: она всё равно устала.»",
            "«Каждого, кто приходит, я читаю, как книгу. Тебя не смог: ты ни разу не повторился.»",
            "«Спускайся. Архилич больше не прячется за чужими спинами.»",
        };

        public void ShowDecode()
        {
            var p = Page("decode", "Дешифровка", null, new Vector2(1400f, 660f), 0.9f);
            SecretWords.Stamp("Дешифровка");
            var lines = new List<Text>();
            for (int i = 0; i < Decode.Length; i++)
            {
                var t = Ui.Label(p, Ui.Mid, new Vector2(0f, 150f - i * 92f), new Vector2(1250f, 86f), 30, i == 0 ? Ui.Cream : Palette.Hex("#9FE8FF"), Decode[i]);
                t.color = new Color(t.color.r, t.color.g, t.color.b, 0f);
                lines.Add(t);
            }
            Ui.Button(p, "Go", Ui.Mid, new Vector2(0f, -258f), new Vector2(380f, 84f), "Спуститься", 34, () => { Clear(); Run.EnterSecret(); BuildHall(Run.Hall); StartFight(); StartCoroutine(Emerge()); });
            Sfx.Play("dark");
            StartCoroutine(Reveal(lines));
        }

        public void ShowFirstAbility()
        {
            var p = Page("ability", "Выбери первую способность", "Всё, что выберешь, выучит и Герцогиня.", new Vector2(1500f, 790f));
            MenuOver(ShowFirstAbility);
            AbilityCards(p, Run.Offers, a => { Run.Choose(a); Remember(a, () => { StartFight(); StartCoroutine(Emerge()); }); });
            Decline(p, -340f, () => { Clear(); StartFight(); StartCoroutine(Emerge()); });
        }

        // Not learning is a choice too: the Queen won't have it either.
        void Decline(Transform p, float y, Action then)
        {
            Ui.Button(p, "Decline", Ui.Mid, new Vector2(0f, y), new Vector2(560f, 56f), "Не учить: Герцогиня не узнает · +" + Run.DeclineGold + " золота", 24, () => { Sfx.Play("coin"); Run.Decline(); then(); }, Ui.Grey);
        }

        void AbilityCards(Transform p, List<Ability> offers, Action<Ability> pick)
        {
            for (int i = 0; i < offers.Count; i++)
            {
                var a = offers[i];
                var d = Defs.Abilities[a];
                int lvl = Run.Levels[a];
                var card = Ui.Framed(p, "Offer" + i, Ui.Mid, new Vector2((i - (offers.Count - 1) / 2f) * 450f, -60f), new Vector2(420f, 460f), Ui.Cream);
                Ui.Label(card.transform, Ui.Mid, new Vector2(0f, 185f), new Vector2(390f, 40f), 25, Ui.Grey, Defs.Kinds[d.Owner].Name);
                Ui.Label(card.transform, Ui.Mid, new Vector2(0f, 130f), new Vector2(390f, 60f), 44, Ui.Cream, d.Name, bold: true);
                Ui.Label(card.transform, Ui.Mid, new Vector2(0f, 80f), new Vector2(390f, 40f), 26, lvl == 0 ? Ui.Green : Ui.Blue, (lvl == 0 ? "Новая" : "Улучшение") + " · " + (a == Ability.Explosion ? "от " : "") + d.Cost + " ОД", bold: true);
                Ui.Label(card.transform, Ui.Mid, new Vector2(0f, -25f), new Vector2(370f, 170f), 27, Ui.Cream, lvl == 0 ? d.Text : d.Text + "\n\nСтанет: " + d.Better);
                Ui.Button(card.transform, "Take", Ui.Mid, new Vector2(0f, -175f), new Vector2(300f, 78f), "Выбрать", 32, () => pick(a));
            }
        }

        // A new trick goes straight on (the page «Лич: запомню и это» got in the player's way).
        void Remember(Ability a, Action then) { Clear(); then(); }

        public void ShowSpoils()
        {
            bool choose = Run.Offers.Count > 0;
            var p = Page("spoils", "Зал пройден", "+" + Run.WinGold + " золота. Всего: " + Run.Gold + ".", choose ? new Vector2(1500f, 800f) : new Vector2(1100f, 560f), 0.5f);
            MenuOver(ShowSpoils);
            if (Run.Skull) Ui.Label(p, Ui.Mid, new Vector2(0f, p.sizeDelta.y / 2f - 185f), new Vector2(900f, 40f), 26, Ui.Red, "Дверь с черепом: награда двойная", bold: true);
            if (choose) { AbilityCards(p, Run.Offers.ToList(), a => { Run.Choose(a); Remember(a, Next); }); Decline(p, -345f, Next); return; }
            if (Run.HallReward == Reward.Gold) { Ui.Picture(p, Ui.Mid, new Vector2(0f, 10f), 170f, "IconGold"); Ui.Label(p, Ui.Mid, new Vector2(0f, -100f), new Vector2(900f, 50f), 30, Ui.Gold, "И ещё " + Run.DoorGold * (Run.Skull ? 2 : 1) + " золота"); }
            else if (Run.Found.Count == 0) Ui.Label(p, Ui.Mid, Vector2.zero, new Vector2(900f, 60f), 30, Ui.Grey, "Сундук: сумка уже полна");
            for (int i = 0; i < Run.Found.Count && Run.HallReward == Reward.Chest; i++)
            {
                var item = Run.Found[i];
                float x = (i - (Run.Found.Count - 1) / 2f) * 460f;
                Ui.Picture(p, Ui.Mid, new Vector2(x, 40f), 150f, "Item" + item);
                Ui.Label(p, Ui.Mid, new Vector2(x, -62f), new Vector2(440f, 40f), 29, Hud.TierColour(item), Defs.Items[item].Name, bold: true);
                Ui.Label(p, Ui.Mid, new Vector2(x, -115f), new Vector2(420f, 70f), 21, Ui.Cream, Defs.Items[item].Text);
            }
            Ui.Button(p, "Next", Ui.Mid, new Vector2(0f, -215f), new Vector2(320f, 84f), "Дальше", 36, Next);
        }

        void Next()
        {
            if (Run.Stage == Stage.Spoils && Run.Offers.Count > 0) { ShowSpoils(); return; }   // the skull's second ability
            Run.LeaveSpoils();
            if (Run.Stage == Stage.Auction) ShowAuction(); else ShowDoors();
        }

        // ---- the auction

        public void ShowAuction()
        {
            SecretWords.Stamp("Аукцион");
            var a = Run.Auction;
            var p = Page("auction", "Аукцион скупщика", a.Said, new Vector2(1780f, 900f), 0.55f);
            MenuOver(ShowAuction);
            Ui.Label(p, Ui.Mid, new Vector2(-600f, 255f), new Vector2(460f, 40f), 30, Ui.Gold, "Твоё золото: " + Run.Gold, bold: true);
            Ui.Label(p, Ui.Mid, new Vector2(600f, 255f), new Vector2(460f, 40f), 30, Ui.Red, "Деньги скупщика: " + a.Free, bold: true);
            Ui.Label(p, Ui.Mid, new Vector2(0f, 255f), new Vector2(720f, 60f), 22, Ui.Cream, "Перебей скупщика — вещь твоя, иначе он возьмёт её в бой.\nНавык — по твёрдой цене, только для тебя.");
            for (int i = 0; i < a.Lots.Count; i++)
            {
                var lot = a.Lots[i];
                bool item = lot.Item != null;
                string name = item ? Defs.Items[lot.Item.Value].Name : Defs.Abilities[lot.Ability.Value].Name;
                string text = item ? Defs.Items[lot.Item.Value].Text
                    : Defs.Kinds[Defs.Abilities[lot.Ability.Value].Owner].Name + ". " + (Run.Levels[lot.Ability.Value] == 0 || lot.Sold ? Defs.Abilities[lot.Ability.Value].Text : "Улучшение: " + Defs.Abilities[lot.Ability.Value].Better);
                var card = Ui.Framed(p, "Lot" + i, Ui.Mid, new Vector2((i - (a.Lots.Count - 1) / 2f) * 342f, -30f), new Vector2(326f, 510f), lot.Sold ? Ui.Green : lot.ToCaptain ? Ui.Red : item ? Hud.TierColour(lot.Item.Value) : Ui.Grey);
                Ui.Picture(card.transform, Ui.Mid, new Vector2(0f, 165f), 140f, item ? "Item" + lot.Item : "IconAbility");
                Ui.Label(card.transform, Ui.Mid, new Vector2(0f, 72f), new Vector2(276f, 50f), 24, Ui.Cream, name, bold: true);
                Ui.Label(card.transform, Ui.Mid, new Vector2(0f, -2f), new Vector2(276f, 110f), 21, Ui.Cream, text);
                if (lot.Sold) { Ui.Label(card.transform, Ui.Mid, new Vector2(0f, -150f), new Vector2(300f, 60f), 36, Ui.Green, "Твоё", bold: true); continue; }
                if (lot.ToCaptain) { Ui.Label(card.transform, Ui.Mid, new Vector2(0f, -150f), new Vector2(300f, 60f), 34, Ui.Red, item ? "У скупщика" : "Пропала", bold: true); continue; }
                Ui.Label(card.transform, Ui.Mid, new Vector2(0f, -82f), new Vector2(300f, 36f), 24, Ui.Red, (item ? "Скупщик даёт " + lot.Bid : "Твёрдая цена"), bold: true);
                var bid = Ui.Button(card.transform, "Bid" + i, Ui.Mid, new Vector2(0f, -136f), new Vector2(264f, 66f), (item ? "Дать " : "Купить за ") + lot.Answer, 30, () => { Sfx.Play("coin"); if (a.Bid(lot)) { if (lot.Ability is { } got) { Remember(got, ShowAuction); return; } } ShowAuction(); });
                bid.interactable = a.CanBid(lot);
                // the price stays on the button; why it can't be paid goes under it
                string why = item && Run.Items.Count >= Defs.MaxItems ? "Сумка полна" : Run.Gold < lot.Answer ? "Мало золота" : item && !a.CanRaise(lot) ? "Спорить ему не на что" : "";
                if (lot.Raised) Ui.Button(card.transform, "Yield" + i, Ui.Mid, new Vector2(0f, -204f), new Vector2(264f, 54f), "Уступить", 25, () => { a.Yield(lot); ShowAuction(); }, Ui.Grey);
                if (why.Length > 0) Ui.Label(card.transform, Ui.Mid, new Vector2(0f, lot.Raised ? -248f : -203f), new Vector2(300f, 40f), 21, bid.interactable ? Ui.Grey : Ui.Red, why);
            }
            Ui.Button(p, "Leave", Ui.Mid, new Vector2(0f, -370f), new Vector2(420f, 86f), "Закончить торги", 34, () => { Run.LeaveAuction(); ShowDoors(); });
        }

        // ---- doors

        public void ShowDoors()
        {
            Clear();
            ScreenName = "doors";
            if (View != null) { Destroy(View.Overlay.gameObject); Destroy(View.gameObject); View = null; }
            Rig.LookAtDoors(true);
            var head = Ui.Framed(screen, "Head", Ui.Mid, new Vector2(0f, 455f), new Vector2(960f, 96f), Ui.Gold, false);
            Ui.Label(head.transform, Ui.Mid, Vector2.zero, new Vector2(930f, 90f), 34, Ui.Cream, Run.Doors.Count > 0 ? "Выбери дверь. Награда — после боя за ней." : "Последняя дверь. За ней Падшая герцогиня.", bold: true);
            MenuOver(ShowDoors);
            var points = Level.DoorPoints;
            int n = Math.Max(1, Run.Doors.Count);
            for (int i = 0; i < n; i++)
            {
                int door = n == 1 ? 1 : n == 2 ? i * 2 : i, choice = i;
                bool skull = i == Run.SkullDoor;
                var tag = Ui.Framed(screen, "Door" + i, Ui.Mid, new Vector2((door - 1) * 420f, 120f), new Vector2(Run.Doors.Count == 0 ? 320f : 250f, Run.Doors.Count == 0 ? 100f : skull ? 310f : 220f), skull ? Ui.Red : Ui.Gold);
                string icon = Run.Doors.Count == 0 ? null : "Icon" + Run.Doors[i];
                string text = Run.Doors.Count == 0 ? "Тронный зал" : Run.Doors[i] switch { Reward.Gold => "Золото", Reward.Chest => "Сундук", _ => "Способность" };
                float up = skull ? 40f : 0f;
                if (icon != null) Ui.Picture(tag.transform, Ui.Mid, new Vector2(0f, 34f + up), 112f, icon);
                Ui.Label(tag.transform, Ui.Mid, new Vector2(0f, icon == null ? 0f : -58f + up), new Vector2(236f, 50f), 31, Ui.Gold, text, bold: true);
                if (skull)
                {
                    Ui.Label(tag.transform, Ui.Mid, new Vector2(0f, -100f), new Vector2(230f, 64f), 23, Ui.Red, "Врагов больше\nНаграда ×2", bold: true);
                }
                var b = Ui.Live(tag.gameObject);
                b.onClick.AddListener(() => StartCoroutine(GoThrough(door, choice)));
                if (door < points.Count) doorTags.Add(((RectTransform)tag.transform, points[door] + Vector3.up * 2.9f));
            }
        }

        bool going;
        IEnumerator GoThrough(int door, int choice)
        {
            if (going) yield break;
            going = true;
            Sfx.Play("door");
            Clear();
            Level.OpenDoor(door);
            var from = Cam.transform.position;
            var to = door < Level.DoorPoints.Count ? Level.DoorPoints[door] + new Vector3(0f, 1.6f, -1.5f) : from;
            var rot = Cam.transform.rotation;
            Rig.enabled = false;
            for (float t = 0f; t < 1f; t += Time.deltaTime / (1.5f / BattleView.Speed))
            {
                float k = Mathf.SmoothStep(0f, 1f, t);
                Cam.transform.SetPositionAndRotation(Vector3.Lerp(from, to, k), Quaternion.Slerp(rot, Quaternion.Euler(8f, 0f, 0f), k));
                fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01((t - 0.55f) / 0.4f));
                yield return null;
            }
            fade.color = Color.black;
            Run.OpenDoor(choice);
            BuildHall(Run.Hall);
            StartFight();
            going = false;
            yield return Emerge();
        }

        void LateUpdate()
        {
            var r = ((RectTransform)ui).rect;
            foreach (var (rt, world) in doorTags)
            {
                var p = Cam.WorldToViewportPoint(world);
                if (p.z <= 0f) continue;
                var at = new Vector2((p.x - 0.5f) * r.width, (p.y - 0.5f) * r.height);
                rt.anchoredPosition = new Vector2(Mathf.Clamp(at.x, -800f, 800f), Mathf.Clamp(at.y, -400f, 270f));
            }
        }

        // ---- the end

        // The Lich's last word on this run: what the player leaned on.
        string LastWord(bool won) => LichVoice.Verdict(Run, won);

        public void ShowEnd(bool won)
        {
            bool secret = Run.Hall > Run.LastHall;
            var p = Page("end", won ? (secret ? "Архилич повержен" : "Герцогиня жива") : Run.Battle.KingAlone ? Battle.AloneText : "Герцог пал", null, new Vector2(1100f, 720f), 0.65f);
            Ui.Label(p, Ui.Mid, new Vector2(0f, 150f), new Vector2(980f, 170f), 30, Ui.Cream, won
                ? (secret
                    ? "Архилич рассыпался, как старый пергамент. Герцогиня открывает глаза,\nсмотрит на павших, потом на Герцога. «Твой ход», — говорит она. Своим голосом."
                    : "Герцогиня жива — но спит и во сне шепчет чужим голосом. Тело ты отбил, разум Лич унёс с собой. Тот, кого он не сможет прочесть, его найдёт.")
                : "Отряд пал в зале «" + Run.HallName(Run.Hall) + "».\nЛич выучил тебя наизусть. Следующему Герцогу будет труднее.");
            Ui.Label(p, Ui.Mid, new Vector2(0f, 40f), new Vector2(980f, 36f), 24, Ui.Gold,
                "Залов пройдено: " + Run.HallsCleared + " из " + Run.Route.Length + "    Врагов сражено: " + Run.Kills + "    Своих потеряно: " + Run.Fallen + "    Ходов: " + Run.Turns);
            Ui.Label(p, Ui.Mid, new Vector2(0f, 2f), new Vector2(980f, 36f), 24, Ui.Cream, Run.Portrait());
            if (Run.Learned.Count > 0)
                Ui.Label(p, Ui.Mid, new Vector2(0f, -34f), new Vector2(980f, 34f), 21, Ui.Grey, "Выучено за забег: " + string.Join(", ", Run.Learned.Select(a => Defs.Abilities[a].Name)));
            Ui.Label(p, Ui.Mid, new Vector2(0f, -100f), new Vector2(1000f, 80f), 24, secret ? Palette.Hex("#9FE8FF") : Palette.Hex("#8FE08A"),
                secret ? (won ? "Архилич: «" + LichVoice.ArchWin + "»" : "Архилич: «" + LichVoice.ArchLose + "»") : "Архилич: «" + LastWord(won) + "»", bold: true);
            Sfx.Voice(secret ? (won ? LichVoice.ArchWin : LichVoice.ArchLose) : won ? "" : LichVoice.LastLine);
            Ui.Button(p, "Again", Ui.Mid, new Vector2(0f, -200f), new Vector2(380f, 84f), "Новый забег", 36, Restart);
            Ui.Button(p, "ToTitle", Ui.Mid, new Vector2(0f, -284f), new Vector2(300f, 52f), "В главное меню", 24, ToTitle, Ui.Grey);
        }
    }
}
