using System;
using Jam.Core;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Jam
{
    // The title, the pause, the settings, the help: everything around a run.
    public partial class Game
    {
        static readonly Color LichGreen = Palette.Hex("#8FE08A");

        public void ShowTitle()
        {
            Clear();
            ScreenName = "title";
            Ui.Box(screen, "Shade", Ui.Mid, Vector2.zero, new Vector2(5000f, 5000f), new Color(0.02f, 0.01f, 0.03f, 0.22f), true);
            Ui.Art(screen, "Vignette", "vignette", Ui.Mid, Vector2.zero, new Vector2(2500f, 1500f), Color.white);
            Ui.Art(screen, "Side", "side", Ui.Mid, new Vector2(-460f, 0f), new Vector2(1500f, 1600f), Color.white);
            const float X = -560f;
            Ui.Art(screen, "Glow", "glow", Ui.Mid, new Vector2(X, 290f), new Vector2(1000f, 520f), new Color(1f, 0.55f, 0.2f, 0.16f));
            foreach (var (text, y, size) in new[] { ("ЭНДШПИЛЬ", 320f, 112), ("ENDSPIEL", 226f, 46) })
            {
                var t = Ui.Label(screen, Ui.Mid, new Vector2(X, y), new Vector2(800f, 120f), size, Ui.Gold, text, bold: true);
                t.gameObject.AddComponent<Outline>().effectColor = new Color(0.12f, 0.05f, 0.03f, 0.9f);
            }
            Ui.Divider(screen, new Vector2(X, 168f), 640f, Ui.Gold);
            Ui.Label(screen, Ui.Mid, new Vector2(X, 92f), new Vector2(640f, 120f), 26, Ui.Cream,
                "Лич учится на каждом твоём ходе.\nВсё, что выучишь ты, выучит\nи Герцогиня.");
            float at = -10f;
            void Item(string name, string text, Action go, Color c, float tall = 78f) { Ui.Button(screen, name, Ui.Mid, new Vector2(X, at), new Vector2(430f, tall), text, tall > 80f ? 38 : 30, go, c); at -= tall + 16f; }
            Item("Start", "Начать", ShowIntro, Ui.Gold, 96f);   // six halls, the Duchess at the end
            Item("Mind", "Разум Лича: " + Defs.MindName(Run.Mind), () => { Run.Mind = chosenMind = (Mind)(((int)Run.Mind + 1) % 3); ShowTitle(); }, LichGreen, 70f);   // the same enemies, a different mind
            Ui.Outlined(Ui.Label(screen, Ui.Mid, new Vector2(X, at + 22f), new Vector2(520f, 60f), 20, Ui.Cream, Defs.MindText(Run.Mind)));
            at -= 36f;
            Item("Settings", "Настройки", () => ShowSettings(ShowTitle), Ui.Cream, 60f);
            Item("How", "Как играть", () => ShowHelp(ShowTitle), Ui.Cream, 60f);
            Item("Quit", "Выход", () => Ask("Выйти из игры?", "Выйти", Quit, ShowTitle), Ui.Grey, 60f);
            Ui.Outlined(Ui.Label(screen, Ui.Mid, new Vector2(X, -528f), new Vector2(760f, 26f), 19, LichMind.On ? LichGreen : Ui.Cream, LichMind.State));
            if (Run.ForceSecret) Ui.Label(screen, Ui.Mid, new Vector2(X, 470f), new Vector2(760f, 30f), 20, Palette.Hex("#9FE8FF"), "Дешифровка: тайный финал откроется");
        }

        // ---- the pause

        int menuAt = -1;   // the frame it was last opened or closed
        Action escape;     // what Esc does on the screen that is open now

        void Update()
        {
            var keys = UnityEngine.InputSystem.Keyboard.current;
            if (keys != null && keys.f12Key.wasPressedThisFrame && ScreenName == "title" && !Run.ForceSecret)
            {   // the demo's key: straight to the decoding and the Algorithm (for the jury's three minutes)
                Run.JumpToSecret();
                Sfx.Play("time");
                ShowDecode();
            }
            if (keys == null || !keys.escapeKey.wasPressedThisFrame || Time.frameCount <= menuAt) return;
            if (ScreenName is not ("menu" or "settings" or "help" or "ask" or "ability" or "remember" or "spoils" or "doors" or "auction") || escape == null || going) return;
            menuAt = Time.frameCount;
            escape();
        }

        public void ShowMenu()
        {
            if (menuAt == Time.frameCount && ScreenName == "") return;   // the same Esc has just closed it
            menuAt = Time.frameCount;
            resume = Clear;
            Pause();
        }

        Action resume;   // what the pause goes back to: the fight, or the screen it was opened over

        // A menu button on a screen between the fights; again: shows that screen anew.
        void MenuOver(Action again)
        {
            escape = () => { resume = again; Pause(); };
            Ui.Button(screen, "MenuOver", Ui.Mid, new Vector2(-865f, 492f), new Vector2(150f, 60f), "Меню", 25, () => escape(), Ui.Grey);
        }

        void Pause()
        {
            var p = Page("menu", "Пауза", null, new Vector2(640f, 800f));
            escape = resume;
            float at = 220f;
            void Item(string name, string text, Action go, Color c, float tall = 74f) { Ui.Button(p, name, Ui.Mid, new Vector2(0f, at), new Vector2(430f, tall), text, 29, go, c); at -= tall + 15f; }
            Item("Resume", "Продолжить", resume, Ui.Gold, 88f);
            Item("Settings", "Настройки", () => ShowSettings(Pause), Ui.Cream);
            Item("How", "Как играть", () => ShowHelp(Pause), Ui.Cream);
            Item("Again", "Новый забег", () => Ask("Бросить этот забег и начать новый?", "Начать новый", Restart, Pause), Ui.Cream);
            Item("ToTitle", "В главное меню", () => Ask("Бросить этот забег и выйти в меню?", "Выйти в меню", ToTitle, Pause), Ui.Cream);
            Item("Quit", "Выйти из игры", () => Ask("Выйти из игры? Забег не сохранится.", "Выйти", Quit, Pause), Ui.Grey);
            Ui.Label(p, Ui.Mid, new Vector2(0f, -355f), new Vector2(580f, 40f), 19, LichMind.On ? LichGreen : Ui.Grey, LichMind.State);
        }

        void Ask(string question, string yes, Action go, Action back)
        {
            var p = Page("ask", question, null, new Vector2(1000f, 360f));
            escape = back;
            Ui.Button(p, "Yes", Ui.Mid, new Vector2(-190f, -70f), new Vector2(340f, 92f), yes, 30, go, Ui.Red);
            Ui.Button(p, "No", Ui.Mid, new Vector2(190f, -70f), new Vector2(340f, 92f), "Нет", 30, back);
        }

        void ToTitle() { Destroy(gameObject); Create(); }
        void Restart()
        {
            var old = Run;
            Destroy(gameObject);
            var g = Create();
            g.Run.Mind = old.Mind;
            g.Run.ForceSecret = old.ForceSecret;
            g.ShowFirstAbility();
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---- how to play

        void ShowHelp(Action back)
        {
            var p = Page("help", "Как играть", null, new Vector2(1560f, 960f));
            escape = back;
            var parts = new[]
            {
                ("Цель и ход", "Победи всех врагов в зале. Шесть залов, у каждого свой хозяин;\nв последнем ждёт Герцогиня. В начале хода кубик даёт 3–8 очков действия (ОД), остаток\nкопится до 9. Ход 1 ОД, атака 2, вещь 1."),
                ("Герцог", "Сам не бьёт и гибнет от одного удара. Удар по нему виден\nзаранее: это ШАХ. Уйди, заслони или убей того, кто грозит.\nЕсли Герцог остался один, это поражение."),
                ("Взрыв", "Тратит все ОД. При 4 ОД урон 8, при 9 ОД — 12.\nЗадевает и своих. Способности отдыхают 1–2 хода,\nно за ход можно применить несколько разных."),
                ("Павшие", "Где пал Всадник, Чародей или Паладин, лежит реликвия.\nЛатник, который встанет на неё, станет этой фигурой.\nВ следующем зале павшие вернутся с 1/4 здоровья."),
                ("Падшая герцогиня", "Всё, чему научишься ты, выучит и Герцогиня.\nПриём, повторённый трижды, Лич запоминает — им ответят тебе.\nЧто не купишь на аукционе, заберёт скупщик."),
            };
            for (int i = 0; i < parts.Length; i++)
            {
                var at = new Vector2(i % 2 == 0 ? -372f : 372f, 215f - i / 2 * 222f);
                var box = Ui.Framed(p, "Part", Ui.Mid, at, new Vector2(728f, 206f), new Color(0.95f, 0.7f, 0.35f, 0.45f), false);
                Ui.Label(box.transform, Ui.Mid, new Vector2(0f, 66f), new Vector2(660f, 44f), 30, Ui.Gold, parts[i].Item1, bold: true);
                Ui.Label(box.transform, Ui.Mid, new Vector2(0f, -22f), new Vector2(670f, 124f), 23, Ui.Cream, parts[i].Item2);
            }
            Ui.Button(p, "Back", Ui.Mid, new Vector2(0f, -415f), new Vector2(320f, 78f), "Понятно", 32, back);
        }

        // ---- the settings

        string brainState;

        System.Collections.IEnumerator TestBrain(Action back)
        {
            int was = Brain.Index;
            brainState = "Спрашиваю...";
            ShowSettings(back);
            yield return LichMind.Test(s => brainState = s);
            if (ScreenName == "settings" && tab == 3 && Brain.Index == was) ShowSettings(back);
            brainState = null;
        }

        static readonly string[] Tabs = { "Звук", "Экран", "Игра", "ИИ врагов", "Клавиши" };
        int tab;

        public void ShowSettings(Action back)
        {
            var p = Page("settings", "Настройки", null, new Vector2(1320f, 920f));
            escape = back;
            for (int i = 0; i < Tabs.Length; i++)
            {
                int n = i;
                Ui.Button(p, "Tab" + i, Ui.Mid, new Vector2((i - 2f) * 244f, 285f), new Vector2(232f, 68f), Tabs[i], 28, () => { tab = n; ShowSettings(back); }, i == tab ? Ui.Gold : Ui.Grey);
            }
            float y = 180f;
            void Name(string name, string hint)
            {
                Ui.Label(p, Ui.Mid, new Vector2(-330f, y + (hint == null ? 0f : 13f)), new Vector2(560f, 44f), 28, Ui.Cream, name, TextAnchor.MiddleLeft, true);
                if (hint != null) Ui.Label(p, Ui.Mid, new Vector2(-330f, y - 19f), new Vector2(560f, 34f), 22, Palette.Hex("#CFC4CC"), hint, TextAnchor.MiddleLeft);
            }
            void Slider(string id, string name, float min, float max, float value, Func<float, string> text, Action<float> set, string hint = null)
            {
                Name(name, hint);
                var shown = Ui.Label(p, Ui.Mid, new Vector2(540f, y), new Vector2(120f, 44f), 26, Ui.Gold, text(value), bold: true);
                Ui.Slide(p, id, new Vector2(250f, y), 430f, min, max, value, v => { set(v); shown.text = text(v); Settings.Changed(); });
                y -= tab == 1 ? 78f : 88f;   // the screen tab has the most rows
            }
            void Choice(string id, string name, string[] values, int at, Action<int> set, string hint = null)
            {
                Name(name, hint);
                Ui.Label(p, Ui.Mid, new Vector2(320f, y), new Vector2(330f, 44f), 26, Ui.Gold, values[at], bold: true);
                void Go(int by) { set((at + by + values.Length) % values.Length); Settings.Changed(); ShowSettings(back); }
                Ui.Button(p, id + "Less", Ui.Mid, new Vector2(110f, y), new Vector2(64f, 60f), "‹", 34, () => Go(-1));
                Ui.Button(p, id + "More", Ui.Mid, new Vector2(530f, y), new Vector2(64f, 60f), "›", 34, () => Go(1));
                y -= tab == 1 ? 78f : 88f;   // the screen tab has the most rows
            }
            void Flag(string id, string name, bool on, Action<bool> set, string hint = null) => Choice(id, name, new[] { "Нет", "Да" }, on ? 1 : 0, i => set(i == 1), hint);
            string Percent(float v) => Mathf.RoundToInt(v * 100f) + "%";

            switch (tab)
            {
                case 0:
                    Slider("Master", "Общая громкость", 0f, 1f, Settings.Master, Percent, v => Settings.Master = v);
                    Slider("Music", "Музыка", 0f, 1f, Settings.Music, Percent, v => Settings.Music = v);
                    Slider("Effects", "Звуки боя и кнопок", 0f, 1f, Settings.Effects, Percent, v => Settings.Effects = v);
                    Slider("Ambient", "Звуки подземелья", 0f, 1f, Settings.Ambient, Percent, v => Settings.Ambient = v, "Гул, огонь, капли, цепи, шёпот");
                    break;
                case 1:
                    var sizes = Settings.Resolutions();
                    Choice("Window", "Режим", new[] { "Весь экран", "Окно" }, Settings.Window ? 1 : 0, i => { Settings.Window = i == 1; Settings.ApplyScreen(); });
                    Choice("Size", "Разрешение", sizes.Select(r => r.Length == 0 ? "Как в системе" : r.Replace("x", " × ")).ToArray(), Mathf.Max(0, sizes.IndexOf(Settings.Resolution)), i => { Settings.Resolution = sizes[i]; Settings.ApplyScreen(); });
                    Slider("Brightness", "Яркость", -0.8f, 0.8f, Settings.Brightness, v => (v > 0f ? "+" : "") + Mathf.RoundToInt(v * 100f), v => Settings.Brightness = v);
                    Choice("UiScale", "Размер интерфейса", new[] { "Мелкий", "Обычный", "Крупный" }, Settings.UiScale < 0.95f ? 0 : Settings.UiScale > 1.02f ? 2 : 1, i => Settings.UiScale = new[] { 0.88f, 1f, 1.05f }[i]);
                    Flag("UiWhole", "Интерфейс целиком в окне", Settings.UiWhole, v => Settings.UiWhole = v, "Для окна не 16:9. «Нет»: крупнее, но края могут срезаться");
                    Flag("VSync", "Вертикальная синхронизация", Settings.VSync, v => Settings.VSync = v, "Без рывков картинки");
                    int[] fps = { 0, 30, 60, 120 };
                    Choice("Fps", "Предел кадров в секунду", fps.Select(f => f == 0 ? "Нет" : f.ToString()).ToArray(), Mathf.Max(0, Array.IndexOf(fps, Settings.Fps)), i => Settings.Fps = fps[i], "Работает без синхронизации");
                    break;
                case 2:
                    float[] speeds = { 1f, 1.5f, 2f };
                    Choice("Speed", "Скорость боя", new[] { "Обычная", "Быстрая", "Очень быстрая" }, Mathf.Max(0, Array.IndexOf(speeds, Settings.Speed)), i => Settings.Speed = speeds[i]);
                    Flag("AutoEnd", "Передавать ход самому", Settings.AutoEnd, v => Settings.AutoEnd = v, "Через 2 секунды после последнего ОД");
                    Flag("Hints", "Подсказки новичку", Settings.Hints, v => Settings.Hints = v, "В первом бою");
                    Flag("Shake", "Тряска камеры", Settings.Shake, v => Settings.Shake = v);
                    Slider("Camera", "Скорость камеры", 0.4f, 2f, Settings.CameraSpeed, Percent, v => Settings.CameraSpeed = v);
                    break;
                case 3:
                    void Field(string id, string name, string value, string empty, bool secret, Action<string> set, string hint = null)
                    {
                        Name(name, hint);
                        Ui.Field(p, id, new Vector2(320f, y), 540f, value, empty, secret, set);
                        y -= tab == 1 ? 78f : 88f;   // the screen tab has the most rows
                    }
                    Choice("Brain", "Кто думает за врагов", Brain.Services.Select(x => x.Name).ToArray(), Brain.Index, Brain.Choose);
                    if (Brain.Chosen.Id == "off") { Ui.Label(p, Ui.Mid, new Vector2(0f, y - 20f), new Vector2(1000f, 80f), 26, Ui.Cream, "Врагами управляет сама игра. Интернет и ключ не нужны."); break; }
                    if (Brain.OwnUrl) Field("BrainUrl", "Адрес", Brain.Url, "https://...", false, Brain.SetUrl, "Любой сервис, похожий на OpenAI");
                    Field("BrainModel", "Модель", Brain.Model, "имя модели", false, Brain.SetModel, Brain.Claude ? "Пусто — " + Brain.Chosen.Model : "Имя возьми на сайте сервиса");
                    if (!Brain.Local) Field("BrainKey", "Ключ", "", Brain.HasKey ? "ключ есть, скрыт" : "вставь ключ: Ctrl+V", true, v => { if (v.Length > 0) Brain.SetKey(v); }, "Хранится только на этом компьютере");
                    var state = Ui.Label(p, Ui.Mid, new Vector2(170f, y), new Vector2(700f, 60f), 24, Brain.Missing == null ? LichGreen : Ui.Grey, brainState ?? (Brain.Missing == null ? "Всё заполнено. Нажми «Проверить»" : "Не готово: " + Brain.Missing));
                    if (Brain.OwnKey) Ui.Button(p, "BrainWipe", Ui.Mid, new Vector2(-430f, y - 82f), new Vector2(320f, 62f), "Стереть ключ", 25, () => { Brain.SetKey(""); ShowSettings(back); }, Ui.Red);
                    Ui.Button(p, "BrainTest", Ui.Mid, new Vector2(-430f, y), new Vector2(320f, 68f), "Проверить", 28, () => StartCoroutine(TestBrain(back)));
                    break;
                default:
                    foreach (var (key, what) in new[] { ("Левая кнопка", "выбрать, пойти, ударить"), ("Правая кнопка", "отмена; тянуть — двигать камеру"), ("Колесо", "ближе и дальше"), ("Q и E", "повернуть камеру"), ("Стрелки", "двигать камеру"), ("1, 2, 3", "способности фигуры"), ("Пробел", "конец хода"), ("J", "журнал боя"), ("Esc", "снять выбор, меню") })
                    {
                        Ui.Label(p, Ui.Mid, new Vector2(-250f, y), new Vector2(400f, 44f), 27, Ui.Gold, key, TextAnchor.MiddleRight, true);
                        Ui.Label(p, Ui.Mid, new Vector2(270f, y), new Vector2(560f, 44f), 26, Ui.Cream, what, TextAnchor.MiddleLeft);
                        y -= 54f;
                    }
                    break;
            }
            Ui.Button(p, "Back", Ui.Mid, new Vector2(170f, -395f), new Vector2(320f, 76f), "Готово", 30, back);
            Ui.Button(p, "Reset", Ui.Mid, new Vector2(-170f, -395f), new Vector2(320f, 76f), "Сбросить всё", 26, () => { Settings.Reset(); ShowSettings(back); }, Ui.Grey);
        }
    }
}
