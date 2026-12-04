using System.Collections.Generic;
using System.Linq;
using Jam.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Jam
{
    // The fight's screen: health over every figure, the picked piece's card with its two abilities, the bag on the left,
    // action points and the end-turn button, banners.
    public class Hud : MonoBehaviour
    {
        BattleView view;
        Battle battle;
        Run run;
        Transform root, bars, floats, modal;
        Text title, ap, gold, banner, tip;
        Image bannerBox, tipBox, deployBox;
        Image[] pips;
        Text enemyAp;
        Image[] enemyPips;
        Image enemyBox, itemBox;
        float itemTill;
        public bool ItemShown => itemBox.gameObject.activeSelf;
        Button end, castle;
        RectTransform card, info, bag, cardBox;
        float bannerTill;
        public bool Blocking => modal != null;
        public Button EndButton => end;
        public string BannerText => banner.text;
        readonly Dictionary<int, Bar> barOf = new();

        sealed class Bar
        {
            public RectTransform Root;
            public Image Fill, Back;
            public Text Hp, Note;
        }

        public static Hud Create(Transform parent, BattleView view, string title, Run run)
        {
            var root = Ui.Canvas(parent, "Hud", 10);
            var h = root.gameObject.AddComponent<Hud>();
            h.root = root; h.view = view; h.battle = view.Battle; h.run = run;
            h.Build(title);
            return h;
        }

        void Build(string hall)
        {
            bars = Full("Bars");
            floats = Full("Floats");

            var top = Ui.Framed(root, "Top", new Vector2(0f, 1f), new Vector2(225f, -48f), new Vector2(410f, 72f), new Color(0.95f, 0.7f, 0.35f, 0.5f), false);
            title = Ui.Label(top.transform, Ui.Mid, new Vector2(0f, 12f), new Vector2(390f, 40f), 28, Ui.Cream, hall, bold: true);
            gold = Ui.Label(top.transform, Ui.Mid, new Vector2(0f, -18f), new Vector2(390f, 30f), 21, Ui.Gold);

            Ui.Button(root, "Menu", new Vector2(0f, 1f), new Vector2(505f, -48f), new Vector2(130f, 56f), "Меню", 24, () => view.AskMenu(), Ui.Grey);

            Ui.Button(root, "Journal", new Vector2(0f, 1f), new Vector2(105f, -122f), new Vector2(170f, 52f), "Журнал", 24, ToggleJournal, Ui.Grey);

            goal = Ui.Label(root, new Vector2(0f, 1f), new Vector2(345f, -122f), new Vector2(290f, 40f), 22, Ui.Cream, "", TextAnchor.MiddleLeft, true);
            goal.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            hintBox = Ui.Framed(root, "Hint", new Vector2(0.5f, 1f), new Vector2(0f, -165f), new Vector2(860f, 124f), LichGreen);
            hint = Ui.Label(hintBox.transform, Ui.Mid, new Vector2(-70f, 0f), new Vector2(650f, 100f), 24, Ui.Cream);
            Ui.Button(hintBox.transform, "HintOk", Ui.Mid, new Vector2(335f, 0f), new Vector2(140f, 60f), "Понятно", 22, () => { hintStep++; RefreshHint(); }, Ui.Grey);
            hintBox.gameObject.SetActive(false);

            bannerBox = Ui.Art(root, "Banner", "ribbon", new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(940f, 84f), Color.white);
            banner = Ui.Label(bannerBox.transform, Ui.Mid, Vector2.zero, new Vector2(715f, 72f), 42, Ui.Cream, bold: true);
            banner.verticalOverflow = VerticalWrapMode.Truncate;
            banner.resizeTextForBestFit = true;
            banner.resizeTextMaxSize = 42;
            bannerBox.gameObject.SetActive(false);

            cardBox = Ui.Rect(root, "CardBox", new Vector2(0f, 0f), new Vector2(380f, 102f), new Vector2(740f, 190f));
            info = Ui.Rect(root, "Info", new Vector2(1f, 1f), new Vector2(-215f, -270f), new Vector2(400f, 260f));
            bag = Ui.Rect(root, "Bag", new Vector2(0f, 0.5f), new Vector2(64f, 40f), new Vector2(100f, 460f));

            var apBox = Ui.Framed(root, "Ap", new Vector2(1f, 0f), new Vector2(-470f, 62f), new Vector2(330f, 92f), new Color(0.95f, 0.7f, 0.35f, 0.5f), false);
            ap = Ui.Label(apBox.transform, Ui.Mid, new Vector2(0f, 22f), new Vector2(310f, 40f), 26, Ui.Cream, bold: true);
            pips = Ui.Gems(apBox.transform, Defs.ApMax, -16f, 34f, 36f);

            end = Ui.Button(root, "EndTurn", new Vector2(1f, 0f), new Vector2(-155f, 62f), new Vector2(280f, 92f), "Конец хода", 36, () => view.EndTurn());
            castle = Ui.Button(root, "Castle", new Vector2(1f, 0f), new Vector2(-155f, 152f), new Vector2(280f, 66f), "Рокировка · 1 ОД", 25, () => view.Castle(), Ui.Blue);
            Ui.Hover(castle.gameObject, () => Tip("Герцог и Паладин меняются местами.\nРаз за зал. Между ними должно быть пусто."), () => Tip(null));

            enemyBox = Ui.Framed(root, "EnemyAp", new Vector2(1f, 1f), new Vector2(-215f, -62f), new Vector2(400f, 100f), Ui.Red, false);
            enemyAp = Ui.Label(enemyBox.transform, Ui.Mid, new Vector2(0f, 24f), new Vector2(384f, 40f), 26, Ui.Cream, "", bold: true);
            enemyPips = Ui.Gems(enemyBox.transform, Defs.ApMax, -18f, 36f, 38f);
            Ui.Hover(enemyBox.gameObject, () => Tip("Общие очки всех врагов: ход 1, удар 2, предмет 1.\nВ свой ход враги получают ещё " + Defs.ApPerTurn + ", как и ты. Больше " + Defs.ApMax + " не копится."), () => Tip(null));

            itemBox = Ui.Framed(root, "ItemUsed", new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(760f, 160f), Ui.Red, false);
            itemBox.gameObject.SetActive(false);

            deployBox = Ui.Framed(root, "Deploy", new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(820f, 150f), Ui.Gold);
            Ui.Label(deployBox.transform, Ui.Mid, new Vector2(-130f, 0f), new Vector2(520f, 120f), 26, Ui.Cream, "Расставь отряд. Нажми на фигуру,\nпотом на клетку в её ряду.");
            Ui.Button(deployBox.transform, "Ready", Ui.Mid, new Vector2(270f, 0f), new Vector2(230f, 90f), "К бою", 38, () => view.Ready());

            tipBox = Ui.Framed(root, "Tip", new Vector2(0.5f, 0f), new Vector2(0f, 420f), new Vector2(720f, 136f), Ui.Grey, false);
            tip = Ui.Label(tipBox.transform, Ui.Mid, Vector2.zero, new Vector2(670f, 120f), 25, Ui.Cream);
            tipBox.gameObject.SetActive(false);
            BuildJournal();
            Refresh();
        }

        // ---- the goal, and a few hints in the very first fight

        static readonly Color LichGreen = Palette.Hex("#8FE08A");
        Text goal, hint;
        Image hintBox;
        int hintStep;
        static bool hintsSeen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void FreshHints() => hintsSeen = false;

        public bool HintShown => hintBox.gameObject.activeSelf;

        static readonly string[] Hints =
        {
            "Победи всех врагов и береги Герцога. Выбери фигуру:\nзелёное — куда пойти, красное — кого ударить.",
            "Наведи на врага. Жёлтое — его ход. Красная рамка —\nкого он достанет, если потратит все очки.",
            "Ход стоит 1 ОД, атака 2. Остаток копится, до 9 ОД.\nЗакончил — нажми «Конец хода».",
        };

        void RefreshHint()
        {
            if (run == null || run.Hall != 1 || !Settings.Hints || hintsSeen) { hintBox.gameObject.SetActive(false); return; }
            if (battle.Phase != Phase.Player || view.Busy) { hintBox.gameObject.SetActive(false); return; }
            if (hintStep == 0 && battle.Ap < Defs.ApPerTurn || hintStep == 1 && battle.Turn > 1 || hintStep == 2 && battle.Turn > 2) hintStep++;
            if (hintStep >= Hints.Length) hintsSeen = true;   // once in a launch is enough
            hintBox.gameObject.SetActive(hintStep < Hints.Length);
            if (hintStep < Hints.Length) hint.text = Hints[hintStep];
        }

        // ---- the journal: what has happened in this fight, in words

        const int JournalMax = 150;
        readonly List<string> journal = new();
        Image journalBox;
        Text journalText;
        ScrollRect journalScroll;
        public bool JournalOpen => journalBox.gameObject.activeSelf;
        public IReadOnlyList<string> JournalLines => journal;

        void BuildJournal()
        {
            journalBox = Ui.Framed(root, "JournalBox", new Vector2(0f, 0.5f), new Vector2(360f, 90f), new Vector2(680f, 580f), Ui.Grey);
            Ui.Label(journalBox.transform, Ui.Mid, new Vector2(0f, 250f), new Vector2(400f, 44f), 30, Ui.Cream, "Журнал боя", bold: true);
            Ui.Button(journalBox.transform, "JournalClose", Ui.Mid, new Vector2(245f, 250f), new Vector2(120f, 46f), "Закрыть", 20, ToggleJournal, Ui.Grey);
            var port = Ui.Box(journalBox.transform, "Port", Ui.Mid, new Vector2(0f, -22f), new Vector2(624f, 480f), new Color(0f, 0f, 0f, 0.25f), true);
            port.gameObject.AddComponent<RectMask2D>();
            journalText = Ui.Label(port.transform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(594f, 0f), 22, Ui.Cream, "", TextAnchor.UpperLeft);
            journalText.rectTransform.pivot = new Vector2(0.5f, 1f);
            journalScroll = port.gameObject.AddComponent<ScrollRect>();
            journalScroll.content = journalText.rectTransform;
            journalScroll.viewport = port.rectTransform;
            journalScroll.horizontal = false;
            journalScroll.movementType = ScrollRect.MovementType.Clamped;
            journalScroll.scrollSensitivity = 30f;
            journalBox.gameObject.SetActive(false);
        }

        public void Write(BattleEvent e)
        {
            string line = battle.Tell(e);
            if (line.Length == 0) return;
            var u = battle.Get(e.Type == Ev.Item && e.Other >= 0 ? e.Other : e.Unit);
            string colour = e.Type == Ev.Turn ? "#F2C14E" : u == null ? "#F4E9D8" : u.Born == Side.Player ? "#A9E08A" : "#FF9A86";
            journal.Add("<color=" + colour + ">" + line + "</color>");
            if (journal.Count > JournalMax) journal.RemoveAt(0);
            if (JournalOpen) FillJournal();
        }

        public void ToggleJournal()
        {
            journalBox.gameObject.SetActive(!JournalOpen);
            if (JournalOpen) { journalBox.transform.SetAsLastSibling(); FillJournal(); }
        }

        // The newest is at the bottom, and that's where it opens.
        void FillJournal()
        {
            journalText.text = journal.Count > 0 ? string.Join("\n", journal) : "Пока ничего не произошло.";
            journalText.rectTransform.sizeDelta = new Vector2(594f, journalText.preferredHeight + 10f);
            journalScroll.verticalNormalizedPosition = 0f;
        }

        Transform Full(string name)
        {
            var rt = Ui.Rect(root, name, Ui.Mid, Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        public void ShowDeploy(bool on) => deployBox.gameObject.SetActive(on);

        public void Banner(string text, Color c, float seconds)
        {
            banner.text = text;
            banner.color = c;
            bannerBox.gameObject.SetActive(true);
            bannerTill = Time.unscaledTime + seconds / BattleView.Speed;
        }

        public void Tip(string text)
        {
            tipBox.gameObject.SetActive(!string.IsNullOrEmpty(text));
            if (text != null) tip.text = text;
        }

        // ---- refreshing

        public void Refresh()
        {
            RefreshTop();
            RefreshHint();
            EnemyAp(battle.EnemyAp);
            RefreshInfo();
            RefreshCard();
            RefreshBag();
        }

        public void RefreshTop()
        {
            bool fight = battle.Phase != Phase.Deploy;
            ShowDeploy(!fight && !view.Busy);
            end.gameObject.SetActive(fight);
            castle.gameObject.SetActive(fight && !battle.CastleUsed);
            enemyBox.gameObject.SetActive(fight);
            castle.interactable = !view.Busy && battle.CanCastle();
            end.interactable = !view.Busy && battle.Phase == Phase.Player;
            ap.transform.parent.gameObject.SetActive(fight);
            ap.text = "Очки действия: " + battle.Ap;
            Ui.Light(pips, battle.Ap, Ui.Gold);
            int foes = battle.Units.Count(u => u.Alive && u.Born == Side.Enemy);
            goal.text = foes > 0 ? "Победи врагов: " + foes : "";
            gold.text = (run != null ? "Золото: " + run.Gold + "    " : "") + (fight ? "Ход " + battle.Turn : "");
        }

        // The enemies' points, as they stand at this moment of the playback.
        public void EnemyAp(int n)
        {
            int more = battle.Phase == Phase.Player && !view.Busy ? battle.EnemyApNext - n : 0;
            enemyAp.text = "Очки врага: " + n + (more > 0 ? "  (+" + more + " в его ход)" : "");
            Ui.Light(enemyPips, n, Ui.Red);
        }

        // The seconds left before the turn ends by itself; 0: it doesn't.
        public void EndLabel(int seconds) => end.GetComponentInChildren<Text>().text = seconds > 0 ? "Конец хода: " + seconds : "Конец хода";

        // An enemy has used a thing: what it is, what it does, on whom.
        public void ShowItem(ItemId item, string who, string on, float seconds)
        {
            foreach (Transform c in itemBox.transform) if (c.name == "Face") Destroy(c.gameObject);
            var face = Ui.Rect(itemBox.transform, "Face", Ui.Mid, Vector2.zero, new Vector2(754f, 154f));
            Ui.Picture(face.transform, Ui.Mid, new Vector2(-300f, 0f), 120f, "Item" + item);
            Ui.Label(face.transform, Ui.Mid, new Vector2(60f, 46f), new Vector2(580f, 44f), 28, Ui.Cream, who + ": " + Defs.Items[item].Name, bold: true);
            BestFit(face.transform.GetChild(face.transform.childCount - 1).GetComponent<Text>(), 18, 29);
            Ui.Label(face.transform, Ui.Mid, new Vector2(70f, 2f), new Vector2(600f, 56f), 23, Ui.Cream, Defs.Items[item].Text);
            Ui.Label(face.transform, Ui.Mid, new Vector2(70f, -48f), new Vector2(600f, 34f), 23, Ui.Gold, on);
            itemBox.gameObject.SetActive(true);
            itemTill = Time.unscaledTime + seconds / BattleView.Speed;
        }

        // What the pointer is over: who it is and what it's about to do.
        public void RefreshInfo()
        {
            Ui.Wipe(info);
            var u = view.Hovered;
            if (u == null || !u.Alive || view.Busy) return;
            var box = Ui.Framed(info, "Box", Ui.Mid, Vector2.zero, new Vector2(400f, 230f), u.Side == Side.Enemy ? Ui.Red : Ui.Gold, false);
            Ui.Label(box.transform, Ui.Mid, new Vector2(0f, 85f), new Vector2(380f, 44f), 32, Ui.Cream, u.Def.Name, bold: true);
            Ui.Label(box.transform, Ui.Mid, new Vector2(0f, 47f), new Vector2(380f, 34f), 23, Ui.Gold, "Здоровье " + u.Hp + " из " + u.MaxHp + "    " + DamageText(u));
            Ui.Label(box.transform, Ui.Mid, new Vector2(0f, 2f), new Vector2(370f, 60f), 21, Ui.Cream, u.Def.Role);
            Ui.Label(box.transform, Ui.Mid, new Vector2(0f, -70f), new Vector2(370f, 74f), 20, Ui.Blue, StatusLine(u));
            if (u.Kind == Kind.Captain && battle.CaptainItems.Count > 0)
            {
                var b2 = Ui.Framed(info, "Bag", Ui.Mid, new Vector2(0f, -165f), new Vector2(400f, 84f), Ui.Red, false);
                Ui.Label(b2.transform, Ui.Mid, Vector2.zero, new Vector2(380f, 76f), 21, Ui.Cream, "Несёт: " + string.Join(", ", battle.CaptainItems.Select(i => Defs.Items[i].Name)));
            }
        }

        string DamageText(Unit u)
        {
            if (u.Def.Damage <= 0) return "Не бьёт";
            int bonus = u.OrderBonus + u.TurnBonus;
            return u.Kind == Kind.Bishop ? "Урон " + (Defs.ShotMin + bonus) + "–" + (Defs.ShotMax + bonus) : "Урон " + (u.Def.Damage + bonus);
        }

        string StatusLine(Unit u)
        {
            var s = new List<string>();
            if (view.Selected is { } by && battle.CanAttack(by) && battle.AttackOptions(by).Any(o => o.target == u)) s.Add("твой удар снимет " + battle.AttackDamage(by, u.Cell));
            if (u.Subdued) s.Add("подчинён до конца хода");
            if (u.FreeMoves > 0) s.Add("бесплатных ходов: " + u.FreeMoves);
            if (u.Stunned > 0) s.Add("оглушён");
            if (u.Exhausted > 0) s.Add("лежит ещё " + (u.Exhausted) + " х.");
            if (u.AggroBy >= 0) s.Add("бьёт только Паладина");
            if (u.Shackled > 0) s.Add("кандалы");
            if (u.LinkTurns > 0 && battle.Get(u.LinkId) is { } p) s.Add("связан: " + p.Def.Name);
            if (u.Cloaked) s.Add("спрятан");
            if (u.Thorns) s.Add("острые углы");
            if (u.Guard) s.Add("урон вдвое меньше");
            if (u.Reincarnation) s.Add("возродится");
            if (u.OrderBonus + u.TurnBonus > 0) s.Add("+" + (u.OrderBonus + u.TurnBonus) + " к урону");
            if (u.Heir) s.Add("наследник");
            foreach (var r in u.RestTill.Keys.Where(a => battle.QueenRests(u, a) > 0)) s.Add(Defs.Abilities[r].Name + " отдыхает " + battle.QueenRests(u, r) + " х.");
            foreach (var i in u.Intents)
                s.Add(i.Type switch { IntentType.Birth => "родит отродье", IntentType.Raise => "поднимет павшего", _ => battle.AimsAtKing(u, i) ? "шах Герцогу" : "взрыв на " + i.Damage + " в свой ход" });
            return string.Join(", ", s);
        }

        void RefreshCard()
        {
            Ui.Wipe(cardBox);
            Tip(null);   // the button under the pointer is being remade
            var u = view.Selected;
            if (u == null || u.Side != Side.Player || battle.Phase == Phase.Deploy) return;
            var abilities = battle.AbilitiesOf(u).ToList();
            float tall = abilities.Count == 0 ? 190f : abilities.Count * 92f + 52f;
            var box = Ui.Framed(cardBox, "Card", Ui.Mid, new Vector2(0f, tall / 2f - 94f), new Vector2(750f, tall), Ui.Cream);
            Ui.Label(box.transform, Ui.Mid, new Vector2(-255f, 66f), new Vector2(210f, 44f), 34, Ui.Cream, u.Def.Name, bold: true);
            Ui.Label(box.transform, Ui.Mid, new Vector2(-255f, 30f), new Vector2(210f, 30f), 22, Ui.Red, "Здоровье " + u.Hp + "/" + u.MaxHp);
            Ui.Label(box.transform, Ui.Mid, new Vector2(-255f, 0f), new Vector2(210f, 30f), 22, Ui.Gold, DamageText(u));
            Ui.Label(box.transform, Ui.Mid, new Vector2(-255f, -50f), new Vector2(216f, 70f), 20, Ui.Cream,
                u.Attacked ? "Уже атаковал в этом ходу" : "Ход " + battle.MoveCost(u) + " ОД\n" + (u.Def.Damage > 0 ? "Атака 2 ОД" : ""));
            for (int n = 0; n < abilities.Count; n++) AbilityButton(box.transform, u, abilities[n], n, tall);
        }

        void AbilityButton(Transform parent, Unit u, Ability a, int n, float tall)
        {
            var d = Defs.Abilities[a];
            int lvl = battle.Level(a);
            string block = battle.AbilityBlock(u, a);
            var at = new Vector2(104f, tall / 2f - 72f - n * 92f);
            var rim = Ui.Plate(parent, "Ability" + n, Ui.Mid, at, new Vector2(470f, 86f), view.Aiming == a ? Ui.Blue : block == null ? Ui.Gold : Ui.Off);
            Ui.Label(rim.transform, Ui.Mid, new Vector2(-38f, 23f), new Vector2(364f, 34f), 24, block == null ? Ui.Cream : Ui.Grey, d.Name + (lvl > 1 ? " +" : ""), TextAnchor.MiddleLeft, true);
            Ui.Label(rim.transform, Ui.Mid, new Vector2(-38f, -13f), new Vector2(364f, 46f), 20, block == null ? Ui.Cream : Ui.Red, block ?? (lvl > 1 ? d.Better : d.Text), TextAnchor.MiddleLeft);
            BestFit(rim.transform.GetChild(rim.transform.childCount - 1).GetComponent<Text>(), 16, 21);
            Ui.Label(rim.transform, Ui.Mid, new Vector2(187f, 0f), new Vector2(90f, 60f), 25, Ui.Gold, lvl == 0 ? "—" : battle.AbilityCost(u, a) + " ОД", bold: true);
            var b = Ui.Live(rim.gameObject);
            b.interactable = block == null && !view.Busy;
            b.onClick.AddListener(() => { Sfx.Play("click"); view.Aim(a); });
            Ui.Hover(rim.gameObject, () => Tip(d.Name + ": " + d.Text + (lvl > 1 ? "\nУлучшено: " + d.Better : "") + (a == Ability.Explosion && lvl > 0 && battle.Ap >= d.Cost ? "\nСейчас: " + battle.Ap + " ОД, урон " + (Defs.ExplosionDamage(battle.Ap) + u.TurnBonus) : "")), () => Tip(null));
        }

        static void BestFit(Text t, int min, int max)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = min;
            t.resizeTextMaxSize = max;
            t.verticalOverflow = VerticalWrapMode.Truncate;
        }

        void RefreshBag()
        {
            Ui.Wipe(bag);
            if (battle.Items.Count == 0) return;
            Ui.Label(bag, Ui.Mid, new Vector2(0f, 236f), new Vector2(110f, 30f), 20, Ui.Grey, "Вещи · 1 ОД");
            for (int i = 0; i < battle.Items.Count; i++)
            {
                var item = battle.Items[i];
                string block = battle.ItemBlock(item);
                var rim = Ui.Framed(bag, "Item" + i, Ui.Mid, new Vector2(0f, 165f - i * 112f), new Vector2(100f, 100f), view.Holding == item ? Ui.Blue : block == null ? TierColour(item) : Ui.Off);
                var pic = Ui.Picture(rim.transform, Ui.Mid, Vector2.zero, 84f, "Item" + item);
                if (block != null) pic.color = new Color(1f, 1f, 1f, 0.45f);
                var b = Ui.Live(rim.gameObject);
                b.interactable = block == null && !view.Busy;
                b.onClick.AddListener(() => { Sfx.Play("click"); view.Hold(item); });
                Ui.Hover(rim.gameObject, () => Tip(Defs.Items[item].Name + "\n" + Defs.Items[item].Text + (block != null ? "\n" + block : "")), () => Tip(null));
            }
        }

        public static Color TierColour(ItemId item) => Defs.Items[item].Tier switch { 1 => Ui.Cream, 2 => Ui.Blue, _ => Ui.Gold };

        // ---- health bars, floating numbers

        void LateUpdate()
        {
            if (bannerBox.gameObject.activeSelf && Time.unscaledTime > bannerTill) bannerBox.gameObject.SetActive(false);
            if (itemBox.gameObject.activeSelf && Time.unscaledTime > itemTill) itemBox.gameObject.SetActive(false);
            end.interactable = !view.Busy && battle.Phase == Phase.Player;
            if (view.Busy) castle.interactable = false;
            foreach (var u in battle.Units)
            {
                view.Figures.TryGetValue(u.Id, out var f);
                bool show = f != null && !f.Dead && f.gameObject.activeSelf && (u.Alive || f.ShownHp > 0);
                if (!barOf.TryGetValue(u.Id, out var b)) { if (!show) continue; barOf[u.Id] = b = NewBar(u); }
                b.Root.gameObject.SetActive(show);
                if (!show) continue;
                var p = OnScreen(f.Head + Vector3.up * 0.12f);
                b.Root.gameObject.SetActive(p.z > 0f);
                b.Root.anchoredPosition = p;
                bool king = u.Kind == Kind.King;
                float k = f.MaxHp > 0 ? Mathf.Clamp01(f.ShownHp / (float)f.MaxHp) : 0f;
                b.Fill.rectTransform.sizeDelta = new Vector2(72f * k, 16f);
                b.Fill.rectTransform.anchoredPosition = new Vector2(-36f + 36f * k, 0f);
                b.Hp.text = king ? "" : f.ShownHp.ToString();
                b.Back.enabled = b.Fill.enabled = !king;
                if (view.Busy && b.Note.text != null && battle.Phase != Phase.Deploy) continue;   // what comes next isn't shown before it has been played
                b.Note.text = Note(u);
                b.Note.color = u.Side == Side.Enemy && u.Intents.Count > 0 && u.Stunned == 0 && u.AggroBy < 0 ? Palette.Hex("#FF8A70") : Ui.Blue;
            }
            foreach (var id in barOf.Keys.Where(id => battle.Get(id) == null).ToList()) { Destroy(barOf[id].Root.gameObject); barOf.Remove(id); }
        }

        // A point of the world on this canvas, from its bottom left corner; z < 0 behind the camera.
        Vector3 OnScreen(Vector3 world)
        {
            var p = view.Cam.WorldToViewportPoint(world);
            var r = ((RectTransform)root).rect;
            return new Vector3(p.x * r.width, p.y * r.height, p.z);
        }

        string Note(Unit u)
        {
            if (u.Subdued) return "подчинён";
            if (u.Stunned > 0) return "оглушён";
            if (u.FreeMoves > 0) return "ходов даром: " + u.FreeMoves;
            if (u.Exhausted > 0) return "выдохся";
            if (u.AggroBy >= 0) return "агро";
            var s = new List<string>();
            foreach (var i in u.Intents) s.Add(i.Type == IntentType.Birth ? "родит" : i.Type == IntentType.Raise ? "поднимет" : battle.AimsAtKing(u, i) ? "шах" : "взрыв " + i.Damage);
            if (u.Cloaked) s.Add("спрятан");
            if (u.Thorns) s.Add("шипы");
            if (u.Shackled > 0) s.Add("кандалы");
            if (u.LinkTurns > 0) s.Add("связан");
            if (u.Reincarnation) s.Add("возродится");
            if (u.OrderBonus + u.TurnBonus > 0) s.Add("+" + (u.OrderBonus + u.TurnBonus));
            return string.Join(" · ", s.Take(2));
        }

        Bar NewBar(Unit u)
        {
            var rt = Ui.Rect(bars, "Bar " + u.Id, Vector2.zero, Vector2.zero, new Vector2(70f, 16f));
            var b = new Bar { Root = rt };
            b.Back = Ui.Art(rt, "Back", "channel", Ui.Mid, Vector2.zero, new Vector2(84f, 28f), Color.white, 7f);
            b.Fill = Ui.Art(rt, "Fill", "fill", Ui.Mid, Vector2.zero, new Vector2(72f, 16f), u.Born == Side.Player ? Palette.Hex("#3E8F3A") : Palette.Hex("#B8322A"));
            b.Hp = Ui.Label(rt, Ui.Mid, new Vector2(0f, 0f), new Vector2(78f, 24f), 21, Color.white, bold: true);
            b.Hp.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            b.Note = Ui.Label(rt, Ui.Mid, new Vector2(0f, 24f), new Vector2(220f, 26f), 22, Ui.Red, bold: true);
            b.Note.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.95f);
            return b;
        }

        public void Float(Vector3 world, string text, Color c, int size)
        {
            var p = OnScreen(world);
            if (Time.time - lastFloat > 0.5f || Vector2.Distance(p, lastAt) > 160f) stacked = 0; else stacked++;
            lastFloat = Time.time;
            lastAt = p;
            p += Vector3.up * 40f * stacked;   // several words over one figure go one over another
            var t = Ui.Label(floats, Vector2.zero, p, new Vector2(340f, 60f), size, c, text, bold: true);
            t.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.95f);
            StartCoroutine(Rise(t));
        }

        float lastFloat;
        Vector2 lastAt;
        int stacked;

        System.Collections.IEnumerator Rise(Text t)
        {
            var at = t.rectTransform.anchoredPosition;
            for (float k = 0f; k < 1f; k += Time.deltaTime / 1.1f)
            {
                t.rectTransform.anchoredPosition = at + Vector2.up * 70f * k;
                var c = t.color;
                c.a = 1f - k * k;
                t.color = c;
                yield return null;
            }
            Destroy(t.gameObject);
        }

        // ---- questions

        Transform Modal(string text, float height)
        {
            CloseModal();
            var shade = Ui.Box(root, "Modal", Ui.Mid, Vector2.zero, new Vector2(4000f, 4000f), new Color(0f, 0f, 0f, 0.55f), true);
            modal = shade.transform;
            var box = Ui.Framed(shade.transform, "Box", Ui.Mid, Vector2.zero, new Vector2(900f, height), Ui.Gold);
            Ui.Label(box.transform, Ui.Mid, new Vector2(0f, height / 2f - 65f), new Vector2(840f, 90f), 34, Ui.Cream, text, bold: true);
            return box.transform;
        }

        void CloseModal() { if (modal != null) Destroy(modal.gameObject); modal = null; }

        public void AskSands()
        {
            var box = Modal((battle.KingAlone ? Battle.AloneText : "Герцог пал") + ". Разбить Пески времени\nи вернуться на два хода назад?", 320f);
            Ui.Button(box, "Yes", Ui.Mid, new Vector2(-170f, -60f), new Vector2(300f, 110f), "Вернуться", 34, () => { CloseModal(); view.UseSands(); }, Ui.Blue);
            Ui.Button(box, "No", Ui.Mid, new Vector2(170f, -60f), new Vector2(300f, 110f), "Конец забега", 30, () => { CloseModal(); view.AcceptLoss(); }, Ui.Grey);
        }
    }
}
