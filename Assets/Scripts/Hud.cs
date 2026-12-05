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
        Image bannerBox, tipBox, deployBox, alarm;
        Text titleBig, titleSmall;
        Image titleBand;
        float titleTill;
        Image[] pips;
        Text enemyAp;
        Image[] enemyPips;
        Image enemyBox, itemBox;
        float itemTill;
        public bool ItemShown => itemBox.gameObject.activeSelf;
        Button end, castle, reroll;
        Text taught;
        RectTransform card, info, bag, cardBox;
        float bannerTill;
        string typing;
        float typedFrom;
        public bool Blocking => modal != null;
        public Button EndButton => end;
        public string BannerText => banner.text;
        readonly Dictionary<int, Bar> barOf = new();

        sealed class Bar
        {
            public RectTransform Root;
            public Image Fill, Back;
            public Text Hp, Note, Threat;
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

            var top = Ui.Framed(root, "Top", new Vector2(0f, 1f), new Vector2(225f, -54f), new Vector2(410f, 86f), new Color(0.95f, 0.7f, 0.35f, 0.5f), false);
            title = Ui.Label(top.transform, Ui.Mid, new Vector2(0f, 14f), new Vector2(370f, 38f), 28, Ui.Cream, hall, bold: true);
            BestFit(title, 20, 28);   // «Застава Рыцаря смерти» fits on one line
            gold = Ui.Label(top.transform, Ui.Mid, new Vector2(0f, -20f), new Vector2(370f, 30f), 22, Ui.Gold);

            Ui.Button(root, "Menu", new Vector2(0f, 1f), new Vector2(505f, -48f), new Vector2(130f, 56f), "Меню", 24, () => view.AskMenu(), Ui.Grey);

            Ui.Button(root, "Journal", new Vector2(0f, 1f), new Vector2(105f, -122f), new Vector2(170f, 52f), "Журнал", 24, ToggleJournal, Ui.Grey);

            goal = Ui.Label(root, new Vector2(0f, 1f), new Vector2(345f, -122f), new Vector2(290f, 40f), 22, Ui.Cream, "", TextAnchor.MiddleLeft, true);
            goal.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
            hintBox = Ui.Framed(root, "Hint", new Vector2(0f, 0f), new Vector2(290f, 92f), new Vector2(560f, 166f), LichGreen);   // the free bottom-left corner: off the enemies and off the squad
            hint = Ui.Label(hintBox.transform, Ui.Mid, new Vector2(-80f, 0f), new Vector2(350f, 140f), 22, Ui.Cream);
            hint.resizeTextForBestFit = true; hint.resizeTextMinSize = 15; hint.resizeTextMaxSize = 22; hint.verticalOverflow = VerticalWrapMode.Truncate;
            Ui.Button(hintBox.transform, "HintOk", Ui.Mid, new Vector2(196f, 0f), new Vector2(140f, 60f), "Понятно", 22, () => { hintStep++; RefreshHint(); }, Ui.Grey);
            hintBox.gameObject.SetActive(false);

            // the red edge of the screen while the king is in check: under everything else
            alarm = Ui.Art(root, "Alarm", "alarm", Ui.Mid, Vector2.zero, Vector2.zero, new Color(1f, 0.1f, 0.08f, 0f));
            alarm.rectTransform.anchorMin = Vector2.zero;
            alarm.rectTransform.anchorMax = Vector2.one;
            alarm.rectTransform.offsetMin = alarm.rectTransform.offsetMax = Vector2.zero;
            alarm.raycastTarget = false;
            alarm.transform.SetAsFirstSibling();
            // a big moment's name across the middle of the screen
            titleBand = Ui.Box(root, "TitleBand", Ui.Mid, new Vector2(0f, 135f), new Vector2(1600f, 200f), Color.clear);   // under the title: it reads on any floor
            titleBig = Ui.Label(root, Ui.Mid, new Vector2(0f, 170f), new Vector2(1500f, 120f), 86, Ui.Red, "", bold: true);
            titleSmall = Ui.Label(root, Ui.Mid, new Vector2(0f, 92f), new Vector2(1400f, 50f), 32, Ui.Cream, "");
            foreach (var t in new[] { titleBig, titleSmall }) { t.raycastTarget = false; t.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f); }

            bannerBox = Ui.Art(root, "Banner", "ribbon", new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(940f, 84f), Color.white);
            banner = Ui.Label(bannerBox.transform, Ui.Mid, Vector2.zero, new Vector2(715f, 72f), 42, Ui.Cream, bold: true);
            banner.verticalOverflow = VerticalWrapMode.Truncate;
            banner.resizeTextForBestFit = true;
            banner.resizeTextMaxSize = 42;
            bannerBox.gameObject.SetActive(false);

            cardBox = Ui.Rect(root, "CardBox", new Vector2(0.5f, 0f), new Vector2(0f, 114f), new Vector2(760f, 170f));   // the chosen figure: a line and its abilities, bottom middle
            info = Ui.Rect(root, "Info", new Vector2(1f, 1f), new Vector2(-215f, -350f), new Vector2(400f, 260f));
            bag = Ui.Rect(root, "Bag", new Vector2(0f, 0.5f), new Vector2(64f, 40f), new Vector2(100f, 460f));

            var apBox = Ui.Framed(root, "Ap", new Vector2(1f, 0f), new Vector2(-480f, 64f), new Vector2(350f, 100f), new Color(0.95f, 0.7f, 0.35f, 0.5f), false);
            ap = Ui.Label(apBox.transform, Ui.Mid, new Vector2(0f, 22f), new Vector2(310f, 40f), 26, Ui.Cream, bold: true);
            pips = Ui.Gems(apBox.transform, Defs.ApMax, -14f, 31f, 33f);

            end = Ui.Button(root, "EndTurn", new Vector2(1f, 0f), new Vector2(-155f, 62f), new Vector2(280f, 92f), "Конец хода", 36, () => view.EndTurn());
            castle = Ui.Button(root, "Castle", new Vector2(1f, 0f), new Vector2(-155f, 152f), new Vector2(280f, 66f), "Рокировка · 1 ОД", 25, () => view.Castle(), Ui.Blue);
            Ui.Hover(castle.gameObject, () => Tip("Герцог и Паладин меняются местами.\nРаз за зал. Между ними должно быть пусто."), () => Tip(null));
            reroll = Ui.Button(root, "Reroll", new Vector2(1f, 0f), new Vector2(-155f, 228f), new Vector2(280f, 62f), "Перебросить кубик", 23, () => view.Reroll(), Ui.Grey);
            Ui.Hover(reroll.gameObject, () => Tip("Бросить кубик этого хода ещё раз. Раз за зал,\nпока ты ничего не сделал в этом ходу. Новый бросок может быть и хуже."), () => Tip(null));

            enemyBox = Ui.Framed(root, "EnemyAp", new Vector2(1f, 1f), new Vector2(-215f, -62f), new Vector2(400f, 100f), Ui.Red, false);
            enemyAp = Ui.Label(enemyBox.transform, Ui.Mid, new Vector2(0f, 24f), new Vector2(384f, 40f), 26, Ui.Cream, "", bold: true);
            enemyPips = Ui.Gems(enemyBox.transform, Defs.ApMax, -14f, 33f, 34f);
            Ui.Hover(enemyBox.gameObject, () => Tip("Общие очки всех врагов: ход 1, удар 2, предмет 1.\nВ свой ход враги бросают кубик, как и ты: ещё " + Defs.DiceMin + "–" + Defs.DiceMax + ". Больше " + Defs.ApMax + " не копится."), () => Tip(null));

            var taughtBox = Ui.Framed(root, "Taught", new Vector2(1f, 1f), new Vector2(-215f, -172f), new Vector2(400f, 100f), Ui.Red, false);
            taught = Ui.Label(taughtBox.transform, Ui.Mid, Vector2.zero, new Vector2(372f, 80f), 21, Ui.Cream, "");
            BestFit(taught, 14, 21);
            Ui.Hover(taughtBox.gameObject, () => Tip("Герцогиня бьёт тем, чему ты научился за забег.\nКаждый приём после применения отдыхает."), () => Tip(null));

            itemBox = Ui.Framed(root, "ItemUsed", new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(760f, 160f), Ui.Red, false);
            itemBox.gameObject.SetActive(false);

            deployBox = Ui.Framed(root, "Deploy", new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(820f, 150f), Ui.Gold);
            Ui.Label(deployBox.transform, Ui.Mid, new Vector2(-130f, 0f), new Vector2(520f, 120f), 26, Ui.Cream, "Расставь отряд: нажми на фигуру,\nпотом на клетку в трёх первых рядах.");
            Ui.Button(deployBox.transform, "Ready", Ui.Mid, new Vector2(270f, 0f), new Vector2(230f, 90f), "К бою", 38, () => view.Ready());

            tipBox = Ui.Framed(root, "Tip", new Vector2(1f, 0f), new Vector2(-625f, 245f), new Vector2(620f, 150f), Ui.Grey, false);   // over the points, by the buttons it talks about
            tip = Ui.Label(tipBox.transform, Ui.Mid, Vector2.zero, new Vector2(580f, 134f), 23, Ui.Cream);
            BestFit(tip, 17, 23);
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
            "Каждый ход кубик даёт 3–8 ОД. Ход 1 ОД, атака 2.\nОстаток копится, до 9. Закончил — «Конец хода».",
        };

        void RefreshHint()
        {
            if (run == null || run.Hall != 1 || !Settings.Hints || hintsSeen) { hintBox.gameObject.SetActive(false); return; }
            if (battle.Phase != Phase.Player || view.Busy) { hintBox.gameObject.SetActive(false); return; }
            if (hintStep == 0 && battle.Log.Any(e => e.Type is Ev.Move or Ev.Attack or Ev.Shot && battle.Get(e.Unit) is { Born: Side.Player }) || hintStep == 1 && battle.Turn > 1 || hintStep == 2 && battle.Turn > 2) hintStep++;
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
            string who = text.StartsWith("Лич: «") ? "Лич: «" : text.StartsWith("Архилич: «") ? "Архилич: «" : null;
            bool lich = who != null && text.EndsWith("»");
            float said = 0f;
            if (lich) { said = Sfx.Voice(text.Substring(who.Length, text.Length - who.Length - 1)); LichShade.Speak(); }   // the voice, where it was recorded; the eyes flare
            typing = lich ? text : null;   // the Lich's words come letter by letter
            typedFrom = Time.unscaledTime;
            banner.text = lich ? "" : text;
            banner.color = Ui.OverScene(c);
            bannerBox.gameObject.SetActive(true);
            bannerTill = Time.unscaledTime + Mathf.Max(seconds / BattleView.Speed, said + 0.6f);   // the subtitle lasts as long as the voice
        }

        public void Title(string big, string small, Color c, float seconds)
        {
            titleBig.text = big;
            titleBig.color = c;
            titleSmall.text = small;
            titleTill = Time.unscaledTime + seconds / BattleView.Speed;
        }

        bool alarmOn;
        public void Alarm(bool on) => alarmOn = on;

        // How often the player has used it in this run, this fight included.
        int Times(Ability a) => (run != null && run.Uses.TryGetValue(Defs.Abilities[a].Name, out int n) ? n : 0)
            + battle.Log.Count(e => e.Type == Ev.Say && e.Text == Defs.Abilities[a].Name && battle.Get(e.Unit) is { Born: Side.Player });

        // The Lich is seen writing: the first use of a learned ability, and any ability's third use (sealed: the Queen's now).
        public void Recorded(Ability a)
        {
            if (run == null) return;
            var box = taught.transform.parent;
            if (Times(a) == Run.Seal)
            {
                Title("ЗАПОМНЕНО: «" + Defs.Abilities[a].Name + "»", "Третий раз. Это применят против тебя в тронном зале", Palette.Hex("#8FE08A"), 2.6f);
                Sfx.Play("check", 0.5f);
                box.localScale = Vector3.one * 1.35f;
                return;
            }
            if (!run.Learned.Contains(a) || !run.Recorded.Add(a)) return;
            Title("Записано: «" + Defs.Abilities[a].Name + "»", "Это применят против тебя в тронном зале", Palette.Hex("#8FE08A"), 2.2f);
            Sfx.Play("time", 0.6f);
            box.localScale = Vector3.one * 1.25f;   // the plaque swells and settles: that is where it went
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
            reroll.gameObject.SetActive(fight && !battle.RerollUsed && battle.DiceMax > battle.DiceMin);
            reroll.interactable = !view.Busy && battle.CanReroll;
            var known = battle.QueenMoves.Count > 0 ? battle.QueenMoves : run != null ? run.Learned : new List<Ability>();   // from the first hall on: the hook is seen, not read about
            bool secret = run != null && run.Hall > Run.LastHall;   // the hidden hall: the Algorithm has them all, nothing is being written
            var watched = secret ? new List<Ability>() : Defs.Abilities.Keys.Where(a => !Defs.Abilities[a].Innate && !known.Contains(a) && Times(a) > 0 && Times(a) < Run.Seal).ToList();   // being written down
            taught.transform.parent.gameObject.SetActive(false);   // the player: it got in the way of the game
            taught.text = (secret ? "<b>Архилич владеет:</b>\n" : battle.QueenMoves.Count > 0 ? "<b>Этому её научил ты:</b>\n" : "<b>Герцогиня уже знает:</b>\n") + string.Join(", ", known.Select(a => Defs.Abilities[a].Name))
                + (watched.Count > 0 ? (known.Count > 0 ? "\n" : "") + "<b>Лич записывает:</b> " + string.Join(", ", watched.Select(a => Defs.Abilities[a].Name + " " + Times(a) + "/" + Run.Seal)) : "");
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
            enemyAp.text = "Очки врага: " + n + (more > 0 ? "  (+" + Defs.DiceMin + "–" + Defs.DiceMax + ")" : "");
            Ui.Light(enemyPips, n, Ui.Red);
        }

        // The seconds left before the turn ends by itself; 0: it doesn't.
        public void EndLabel(int seconds) => end.GetComponentInChildren<Text>().text = seconds > 0 ? "Конец хода: " + seconds : "Конец хода";

        // The turn's die: a stone tile by the points it adds to, the faces running and then settling.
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

        // The Queen strikes with what the player learned: show it as loudly as the captain's things.
        public void ShowLearned(Ability a, float seconds)
        {
            foreach (Transform c in itemBox.transform) if (c.name == "Face") Destroy(c.gameObject);
            var face = Ui.Rect(itemBox.transform, "Face", Ui.Mid, Vector2.zero, new Vector2(754f, 154f));
            Ui.Picture(face.transform, Ui.Mid, new Vector2(-300f, 0f), 120f, "IconAbility");
            Ui.Label(face.transform, Ui.Mid, new Vector2(60f, 46f), new Vector2(580f, 44f), 28, Ui.Cream, (run != null && run.Hall > Run.LastHall ? "Архилич" : "Герцогиня") + " применяет твой приём: " + Defs.Abilities[a].Name, bold: true);
            BestFit(face.transform.GetChild(face.transform.childCount - 1).GetComponent<Text>(), 18, 29);
            Ui.Label(face.transform, Ui.Mid, new Vector2(70f, 2f), new Vector2(600f, 56f), 23, Ui.Cream, Defs.Abilities[a].Text);
            Ui.Label(face.transform, Ui.Mid, new Vector2(70f, -48f), new Vector2(600f, 34f), 23, Ui.Gold,
                run != null && run.Hall > Run.LastHall ? "Архилич владеет всеми твоими приёмами"
                : run != null && run.TaughtIn.TryGetValue(a, out int hall) ? "Ты научил её этому в зале «" + Run.HallName(hall) + "»" : "Ты повторял это, пока она не запомнила");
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
            if (view.Selected is { } by && battle.CanAttack(by) && battle.AttackOptions(by).Any(o => o.target == u)) s.Add("твой удар снимет " + battle.ExpectedDamage(by, u));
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
            // who is chosen, in one line over the icons
            string costs = u.Attacked ? "уже атаковал" : "ход " + battle.MoveCost(u) + " ОД" + (u.Def.Damage > 0 ? " · удар 2 ОД" : "");
            var head = Ui.Box(cardBox, "Card", Ui.Mid, new Vector2(0f, 58f), new Vector2(760f, 40f), new Color(0.05f, 0.03f, 0.06f, 0.72f));
            Ui.Label(head.transform, Ui.Mid, Vector2.zero, new Vector2(740f, 36f), 23, Ui.Cream,
                "<b>" + u.Def.Name + "</b>   <color=#7FC46A>" + u.Hp + "/" + u.MaxHp + "</color>   <color=#F2B45A>" + DamageText(u) + "</color>   " + costs);
            for (int n = 0; n < abilities.Count; n++) AbilityButton(cardBox, u, abilities[n], n, abilities.Count);
        }

        // One ability: a square icon, the key that casts it, its price. The words are in the tip under the pointer.
        void AbilityButton(Transform parent, Unit u, Ability a, int n, int count)
        {
            const float Size = 100f, Gap = 16f;
            var d = Defs.Abilities[a];
            int lvl = battle.Level(a);
            string block = battle.AbilityBlock(u, a);
            var at = new Vector2((n - (count - 1) / 2f) * (Size + Gap), -18f);
            var rim = Ui.Plate(parent, "Ability" + n, Ui.Mid, at, new Vector2(Size, Size), view.Aiming == a ? Ui.Blue : block == null ? Ui.Gold : Ui.Off);
            var pic = Ui.Picture(rim.transform, Ui.Mid, Vector2.zero, 80f, "Ability" + a);
            if (block != null) pic.color = new Color(1f, 1f, 1f, 0.35f);
            var key = Ui.Box(rim.transform, "Key", Ui.Mid, new Vector2(-Size / 2f + 14f, Size / 2f - 14f), new Vector2(30f, 30f), new Color(0.05f, 0.03f, 0.06f, 0.9f));
            Ui.Label(key.transform, Ui.Mid, Vector2.zero, new Vector2(30f, 30f), 20, Ui.Cream, (n + 1).ToString(), bold: true);
            if (lvl > 1)
            {
                var plus = Ui.Box(rim.transform, "Better", Ui.Mid, new Vector2(Size / 2f - 14f, Size / 2f - 14f), new Vector2(30f, 30f), new Color(0.05f, 0.03f, 0.06f, 0.9f));
                Ui.Label(plus.transform, Ui.Mid, Vector2.zero, new Vector2(30f, 30f), 24, Ui.Green, "+", bold: true);
            }
            Ui.Label(rim.transform, Ui.Mid, new Vector2(0f, -Size / 2f - 15f), new Vector2(Size + 20f, 28f), 23, block == null ? Ui.Gold : Ui.Grey, lvl == 0 ? "—" : battle.AbilityCost(u, a) + " ОД", bold: true);
            var b = Ui.Live(rim.gameObject);
            b.interactable = block == null && !view.Busy;
            b.onClick.AddListener(() => { Sfx.Play("click"); view.Aim(a); });
            Ui.Hover(rim.gameObject, () => Tip("[" + (n + 1) + "] " + d.Name + (lvl > 1 ? " +" : "") + " · " + battle.AbilityCost(u, a) + " ОД\n" + (lvl > 1 ? d.Better : d.Text)
                + (block != null ? "\n<color=#E0483A>" + block + "</color>" : "")
                + (Defs.Cooldown(a) > 1 ? "\nПосле применения отдыхает " + Defs.Cooldown(a) + " хода" : "")
                + (a == Ability.Explosion && lvl > 0 && battle.Ap >= d.Cost ? "\nСейчас: " + battle.Ap + " ОД, урон " + (Defs.ExplosionDamage(battle.Ap) + u.TurnBonus) : "")), () => Tip(null));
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
            Ui.Outlined(Ui.Label(bag, Ui.Mid, new Vector2(0f, 236f), new Vector2(130f, 30f), 21, Ui.Cream, "Вещи · 1 ОД", bold: true));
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
            if (typing != null)
            {
                int n = Mathf.Min(typing.Length, 6 + (int)((Time.unscaledTime - typedFrom) * 45f * BattleView.Speed));
                banner.text = typing.Substring(0, n) + (n < typing.Length ? "<color=#00000000>" + typing.Substring(n) + "</color>" : "");   // the rest kept in place, unseen
                if (n >= typing.Length) typing = null;
            }
            float left = titleTill - Time.unscaledTime;   // the title fades out in its last half second
            foreach (var t in new[] { titleBig, titleSmall }) { var c = t.color; c.a = Mathf.Clamp01(left * 2f); t.color = c; }
            titleBand.color = new Color(0f, 0f, 0f, 0.5f * Mathf.Clamp01(left * 2f));
            var plaque = taught.transform.parent;
            plaque.localScale = Vector3.MoveTowards(plaque.localScale, Vector3.one, Time.unscaledDeltaTime * 0.5f);
            var a = alarm.color;
            a.a = Mathf.MoveTowards(a.a, alarmOn ? 0.3f + 0.14f * Mathf.Sin(Time.unscaledTime * 6.5f) : 0f, Time.unscaledDeltaTime * 2f);
            alarm.color = a;
            if (itemBox.gameObject.activeSelf && Time.unscaledTime > itemTill) itemBox.gameObject.SetActive(false);
            end.interactable = !view.Busy && battle.Phase == Phase.Player;
            var endText = end.GetComponentInChildren<Text>();
            if (battle.Phase == Phase.Enemy) endText.text = "Ход врага";
            else if (endText.text == "Ход врага") EndLabel(0);
            if (view.Busy) castle.interactable = false;
            // what the picked figure's blow would do to each enemy it can reach now: before the click, not after
            var sel = view.Selected;
            var reach = sel != null && !view.Busy && sel.Side == Side.Player && battle.CanAttack(sel) ? battle.AttackOptions(sel).Select(o => o.target).ToList() : null;
            foreach (var u in battle.Units)
            {
                view.Figures.TryGetValue(u.Id, out var f);
                bool show = f != null && !f.Dead && f.gameObject.activeSelf && (u.Alive || f.ShownHp > 0)
                    && (u.Born == Side.Enemy || u.Hp < u.MaxHp || u == view.Selected || u.Kind == Kind.King);   // your own at full health stay quiet: fewer plates over each other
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
                b.Hp.text = king ? "Герцог" : f.ShownHp.ToString();   // the one figure whose loss ends it all
                b.Hp.color = king ? Ui.Gold : Color.white;
                b.Hp.fontSize = king ? 27 : 22;   // the one name on the board: big enough over any floor
                b.Back.enabled = b.Fill.enabled = !king;
                if (reach != null && reach.Contains(u))
                {
                    int dmg = battle.ExpectedDamage(sel, u);
                    if (u.Guard) dmg = (dmg + 1) / 2;
                    bool kills = u.Kind == Kind.King || dmg >= u.Hp;
                    b.Threat.text = u.Thorns ? "шипы" : kills ? "убьёт" : "−" + dmg;
                    b.Threat.color = kills && !u.Thorns ? Ui.Gold : Ui.HotRed;
                    b.Threat.transform.localScale = Vector3.one * (kills ? 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 8f) : 1f);
                }
                else if (u.Kind == Kind.DeathKnight && u.Alive)
                {   // the scythe's clock, read before it falls
                    int wait = battle.ScytheIn(u);
                    b.Threat.text = wait == 0 ? "коса готова" : "коса через " + wait;
                    b.Threat.color = Ui.HotRed;
                }
                else b.Threat.text = "";
                if (view.Busy && b.Note.text != null && battle.Phase != Phase.Deploy) continue;   // what comes next isn't shown before it has been played
                b.Note.text = king ? "" : Note(u);   // the Duke's name stands alone: his own words piled on it in a check
                b.Note.color = u.Side == Side.Enemy && u.Intents.Count > 0 && u.Stunned == 0 && u.AggroBy < 0 ? Ui.HotRed : Ui.Sky;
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
            foreach (var i in u.Intents) s.Add(i.Type == IntentType.Birth ? "родит" : i.Type == IntentType.Raise ? "поднимет" : battle.AimsAtKing(u, i) ? "ШАХ" : "взрыв " + i.Damage);
            if (u.Cloaked) s.Add("спрятан");
            if (u.Thorns) s.Add("шипы");
            if (u.Shackled > 0) s.Add("кандалы");
            if (u.LinkTurns > 0) s.Add("связан");
            if (u.Reincarnation) s.Add("возродится");
            if (u.OrderBonus + u.TurnBonus > 0) s.Add("+" + (u.OrderBonus + u.TurnBonus));
            return s.FirstOrDefault() ?? "";   // one word over a head: the most urgent (a check, a blast) first
        }

        Bar NewBar(Unit u)
        {
            var rt = Ui.Rect(bars, "Bar " + u.Id, Vector2.zero, Vector2.zero, new Vector2(70f, 16f));
            var b = new Bar { Root = rt };
            b.Back = Ui.Art(rt, "Back", "channel", Ui.Mid, Vector2.zero, new Vector2(84f, 28f), Color.white, 7f);
            b.Fill = Ui.Art(rt, "Fill", "fill", Ui.Mid, Vector2.zero, new Vector2(72f, 16f), u.Born == Side.Player ? Palette.Hex("#3E8F3A") : Palette.Hex("#B8322A"));
            b.Hp = Ui.Label(rt, Ui.Mid, new Vector2(0f, 0f), new Vector2(130f, 24f), 21, Color.white, bold: true);
            Ui.Outlined(b.Hp);
            b.Note = Ui.Outlined(Ui.Label(rt, Ui.Mid, new Vector2(0f, 28f), new Vector2(200f, 30f), 26, Ui.HotRed, bold: true));
            b.Threat = Ui.Outlined(Ui.Label(rt, Ui.Mid, new Vector2(98f, 0f), new Vector2(120f, 30f), 26, Ui.Gold, "", TextAnchor.MiddleLeft, true));
            return b;
        }

        public void Float(Vector3 world, string text, Color c, int size)
        {
            var p = OnScreen(world);
            if (Time.time - lastFloat > 0.5f || Vector2.Distance(p, lastAt) > 160f) stacked = 0; else stacked++;
            lastFloat = Time.time;
            lastAt = p;
            p += Vector3.up * 40f * stacked;   // several words over one figure go one over another
            var t = Ui.Outlined(Ui.Label(floats, Vector2.zero, p, new Vector2(340f, 60f), size, Ui.OverScene(c), text, bold: true), 2.5f);
            t.font = Ui.BoldFace;   // the big words were in the thin title face: lost on a warm floor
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
