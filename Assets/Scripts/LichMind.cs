using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Jam.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Jam
{
    // The Lich's mind: an artificial one (Claude by default; which one, and its key: see Brain) chooses what every enemy does,
    // out of what the rules allow it. No key, no network, a late or a wrong answer: the enemies think for themselves (Battle's
    // own mind), so the game never waits long and always works offline.
    public static class LichMind
    {
        public static float Patience => Brain.Local ? 40f : 12f;   // seconds to wait for an answer
        const int MaxOptions = 5, MaxFails = 3;
        public static string LastError { get; private set; } = "";
        public static int Answers { get; private set; }
        public static Func<string, string> Fake;   // tests answer instead of the network
        static int fails;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Fresh() { fails = 0; Answers = 0; LastError = ""; Fake = null; Brain.Forget(); }
        public static void Retry() { fails = 0; LastError = ""; }

        public static bool On => fails < MaxFails && (Fake != null || Brain.Missing == null);
        public static string State => Brain.Chosen.Id == "off" ? "Враги думают сами" : On ? "Врагами думает " + Brain.Chosen.Name
            : Brain.Missing != null ? "Враги думают сами (" + Brain.Chosen.Name + ": " + Brain.Missing + ")" : Brain.Chosen.Name + " не отвечает (" + LastError + "), враги думают сами";

        // One question: asked when the enemy's blows have landed, answered (or not) while they are played back.
        public sealed class Question
        {
            public bool Done;
            public Dictionary<int, EnemyOption> Orders;   // null: think for yourselves
            public string Line = "";
            public bool Late;
        }

        public static Question Ask(MonoBehaviour host, Battle battle)
        {
            if (!On) return null;
            var options = battle.Alive(Side.Enemy).Select(u => (u, list: battle.Options(u, MaxOptions))).Where(x => x.list.Count > 1).ToList();
            if (options.Count == 0) return null;
            var q = new Question();
            host.StartCoroutine(Send(q, Body(Rules + Form, Describe(battle, options)), options.ToDictionary(x => x.u.Id, x => x.list)));
            return q;
        }

        static IEnumerator Send(Question q, string body, Dictionary<int, List<EnemyOption>> options)
        {
            if (Fake != null) { yield return null; q.Orders = Read(Fake(body), options, out q.Line); if (q.Orders == null) Fail("ответ не понят", false); else Answers++; q.Done = true; yield break; }
            using var web = Request(body);
            float from = Time.realtimeSinceStartup;
            yield return web.SendWebRequest();
            if (web.result != UnityWebRequest.Result.Success) { if (!q.Late) Fail(Why(web), web.responseCode is 401 or 403); }
            else
            {
                q.Orders = Read(web.downloadHandler.text, options, out q.Line);
                if (q.Late) { }
                else if (q.Orders == null) Fail("ответ не понят", false);
                else { fails = 0; Answers++; LastError = ""; Debug.Log($"Lich: answered in {Time.realtimeSinceStartup - from:0.0} s, {q.Orders.Count} orders"); }
            }
            q.Done = true;
        }

        // The game didn't wait for it any longer: that's a failure too, or a slow mind would hold up every turn.
        public static void TooLate(Question q) { q.Late = true; Fail("отвечает слишком долго", false); }

        // What the Lich says by itself, now and then, when no artificial mind speaks for it.
        static int lastLine = -1, quiet;
        public static string Canned(Battle b, int from)
        {
            bool died = false, hurt = false, lost = false;
            for (int i = Mathf.Min(from, b.Log.Count); i < b.Log.Count; i++)
            {
                var u = b.Get(b.Log[i].Unit);
                if (u == null) continue;
                died |= b.Log[i].Type == Ev.Die && u.Born == Side.Player;
                lost |= b.Log[i].Type == Ev.Die && u.Born == Side.Enemy;
                hurt |= b.Log[i].Type == Ev.Hit && u.Born == Side.Player;
            }
            if (!died && (quiet++ % 3 != 0 || UnityEngine.Random.value < 0.4f)) return "";
            int first = died ? 0 : b.Alive(Side.Enemy).Any(e => e.Kind == Kind.Queen) ? 4 : lost ? 7 : hurt ? 10 : 13, n = died ? 4 : 3;
            int k = first + UnityEngine.Random.Range(0, n);
            if (k == lastLine) k = first + (k - first + 1) % n;
            lastLine = k;
            return Lines[k];
        }

        public static readonly string[] Lines =
        {
            "Одной фигурой меньше", "Я запомню, как она пала", "Твой Герцог всё ближе к одиночеству", "Павших я считаю. Их всё больше",
            "Маршал бьёт твоими же приёмами", "Всё, чему ты учился, вернулось к тебе", "Маршал больше не помнит тебя",
            "Слуга пал. Я поднимал и не таких", "Забирай его. Мне хватит остальных", "Ты учишься. И я тоже",
            "Больно? Это только первый урок", "Я вижу, кого ты бережёшь", "Ещё удар, и строй рассыплется",
            "Я жду. У камня много времени", "Тишина выдаёт твой страх", "Каждый твой шаг я записал",
        };

        static UnityWebRequest Request(string body)
        {
            var web = new UnityWebRequest(Brain.Url, "POST");
            web.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            web.downloadHandler = new DownloadHandlerBuffer();
            web.redirectLimit = 0;   // the key goes to the chosen address and nowhere else
            web.timeout = Mathf.CeilToInt(Patience) + 3;
            web.SetRequestHeader("content-type", "application/json");
            if (Brain.Claude)
            {
                web.SetRequestHeader("x-api-key", Brain.Key);
                web.SetRequestHeader("anthropic-version", "2026-10-21");
                if (Fallbacks) web.SetRequestHeader("anthropic-beta", "server-side-fallback-2026-07-01");
            }
            else if (Brain.HasKey) web.SetRequestHeader("authorization", "Bearer " + Brain.Key);
            return web;
        }

        static string Why(UnityWebRequest web) => web.responseCode switch
        {
            401 or 403 => "ключ не подошёл", 404 => "нет такой модели или адреса", 429 => "кончился лимит", 400 => "запрос не принят",
            > 0 => "ошибка " + web.responseCode, _ => "нет связи",
        };

        // For the settings: one tiny question, to see that everything is filled in right.
        public static IEnumerator Test(Action<string> done)
        {
            if (Brain.Missing != null) { done("Не готово: " + Brain.Missing); yield break; }
            using var web = Request(Body("Ответь только JSON.", "Верни {\"orders\":[],\"line\":\"готов\"}"));
            float from = Time.realtimeSinceStartup;
            yield return web.SendWebRequest();
            if (web.result != UnityWebRequest.Result.Success) done("Не вышло: " + Why(web));
            else if (Text(web.downloadHandler.text) == null) done("Ответ пришёл, но непонятный");
            else { Retry(); done($"Работает, ответ за {Time.realtimeSinceStartup - from:0.0} с"); }
        }

        static void Fail(string why, bool forGood)
        {
            fails = forGood ? MaxFails : fails + 1;
            LastError = why;
            Debug.LogWarning("Lich: " + why + ", the enemies think for themselves");   // never the key, never the answer's text
        }

        // ---- what Claude is told

        const string Form = " Ответь только JSON вида {\"orders\":[{\"enemy\":номер врага,\"option\":номер варианта}],\"line\":\"реплика\"}, без пояснений.";

        const string Rules = "Ты — Лич, злой разум подземелья в пошаговой тактике. Ты управляешь всеми врагами игрока и хочешь погубить его Герцога. " +
            "У всех твоих врагов вместе общий запас очков действия (ОД): ход врага 1, удар 2, цена указана у каждого варианта. Приказы выполняются в том порядке, в каком ты их дал, пока хватает очков; на кого не хватило, тот стоит. " +
            "Правила: удар по фигуре срабатывает сразу (и убивает сразу), а удар по Герцогу (шах) только показывается и сработает после хода игрока. У игрока 5-9 очков действия на ход: ход фигуры 1, атака 2. " +
            "Герцог гибнет от одного удара. Каждому врагу дан список вариантов: выбери номер одного. " +
            "Действуй как хороший тактик: нападайте вместе; добивайте раненых; шах Герцогу заставляет игрока тратить очки; " +
            "не ставь слабого врага под удар без пользы (число опасности — сколько урона игрок может ему нанести). " +
            "Не своди всё к отступлению: нападай, когда это выгодно. Первыми поставь самые важные приказы. Очки не копи: у кого после приказа остались очки и кто ещё не бил, сам подойдёт и ударит, кроме тех, кому велено отступить. Оставшийся без фигур Герцог — поражение игрока, поэтому каждая убитая фигура ведёт к победе; особенно опасен для тебя их целитель Герцог, ставь ему шах, когда можно. " +
            "line — одна короткая реплика Лича игроку по-русски, до 60 знаков, в характере злого мага, про то, что происходит; не раскрывай, кто куда ударит.";

        static string Name(Cell c) => "(" + c.X + "," + c.Y + ")";

        public static string Describe(Battle b, List<(Unit u, List<EnemyOption> list)> options)
        {
            var s = new StringBuilder();
            s.AppendLine("Ход " + b.Turn + ". ОД у твоих врагов: " + b.EnemyApNext + ".");
            s.AppendLine("Фигуры игрока:");
            foreach (var p in b.Alive(Side.Player))
                s.AppendLine("- " + p.Def.Name + " " + Name(p.Cell) + ", здоровье " + p.Hp + "/" + p.MaxHp + ", урон " + (p.Kind == Kind.Bishop ? Defs.ShotMin + "-" + Defs.ShotMax : b.AttackDamage(p, p.Cell).ToString()) + (p.Exhausted > 1 || p.Stunned > 0 ? ", не может уйти" : ", мест для хода " + b.MoveOptions(p).Count) + (p.Cloaked ? ", спрятан" : "") + (p.Thorns ? ", возвращает урон" : ""));
            foreach (var r in b.Relics) s.AppendLine("Реликвия " + Defs.Kinds[r.Value].Name + " " + Name(r.Key) + ": латник игрока, встав туда, станет этой фигурой. Не пускай латника.");
            s.AppendLine("Враги (твои) и варианты:");
            foreach (var (u, list) in options)
            {
                s.AppendLine("враг " + u.Id + ": " + u.Def.Name + " " + Name(u.Cell) + ", здоровье " + u.Hp + "/" + u.MaxHp);
                for (int i = 0; i < list.Count; i++)
                {
                    var o = list[i];
                    string to = o.Cell.Equals(u.Cell) ? "стоять" : "идти " + Name(o.Cell);
                    string hit = o.Intent == null ? (o.Back ? "отступить" : "без удара") : "удар " + o.Intent.Damage + " в " + o.Victim.Def.Name + (o.Victim.Kind == Kind.King ? " (шах)" : o.Kills ? " (убьёт)" : "");
                    s.AppendLine("  " + i + ") " + to + ", " + hit + ", цена " + o.Cost + " ОД, опасность " + o.Risk);
                }
            }
            return s.ToString();
        }

        const string Schema = "{\"type\":\"object\",\"properties\":{\"orders\":{\"type\":\"array\",\"items\":{\"type\":\"object\",\"properties\":{\"enemy\":{\"type\":\"integer\"},\"option\":{\"type\":\"integer\"}},\"required\":[\"enemy\",\"option\"],\"additionalProperties\":false}},\"line\":{\"type\":\"string\"}},\"required\":[\"orders\",\"line\"],\"additionalProperties\":false}";

        // Haiku takes no fallbacks.
        static bool Fallbacks => !Brain.Model.Contains("haiku");

        public static string Body(string rules, string state) => Brain.Claude
            ? "{\"model\":" + Quote(Brain.Model) + ",\"max_tokens\":4000" + (Fallbacks ? ",\"fallbacks\":\"default\"" : "") + ",\"output_config\":{\"effort\":\"low\",\"format\":{\"type\":\"json_schema\",\"schema\":" + Schema + "}}" +
              ",\"system\":" + Quote(rules) + ",\"messages\":[{\"role\":\"user\",\"content\":" + Quote(state) + "}]}"
            : "{\"model\":" + Quote(Brain.Model) + ",\"messages\":[{\"role\":\"system\",\"content\":" + Quote(rules) + "},{\"role\":\"user\",\"content\":" + Quote(state) + "}]}";

        public static string Quote(string s)
        {
            var b = new StringBuilder("\"");
            foreach (char c in s)
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else b.Append(c);
            return b.Append('"').ToString();
        }

        // ---- what Claude answers

        [Serializable] class Reply { public string stop_reason; public Block[] content; public Choice[] choices; }
        [Serializable] class Choice { public Said message; }
        [Serializable] class Said { public string content; }
        [Serializable] class Block { public string type, text; }
        [Serializable] class Answer { public Order[] orders; public string line; }
        [Serializable] class Order { public int enemy = -1, option = -1; }

        // The JSON inside an answer, whoever sent it; null when there is none.
        static string Text(string json)
        {
            try
            {
                var reply = JsonUtility.FromJson<Reply>(json);
                string text = null;
                if (reply?.content != null && reply.content.Length > 0) text = reply.stop_reason == "end_turn" ? reply.content.LastOrDefault(c => c.type == "text")?.text : null;   // not a refusal or a cut answer
                else if (reply?.choices != null && reply.choices.Length > 0) text = reply.choices[0].message?.content;
                if (string.IsNullOrEmpty(text)) return null;
                int a = text.IndexOf('{'), b = text.LastIndexOf('}');   // some wrap it in words or a code fence
                return a >= 0 && b > a ? text.Substring(a, b - a + 1) : null;
            }
            catch (Exception) { return null; }
        }

        // Only what is on the lists counts; null when there is nothing to obey.
        public static Dictionary<int, EnemyOption> Read(string json, Dictionary<int, List<EnemyOption>> options, out string line)
        {
            line = "";
            try
            {
                var text = Text(json);
                if (text == null) return null;
                var a = JsonUtility.FromJson<Answer>(text);
                if (a?.orders == null) return null;
                var got = new Dictionary<int, EnemyOption>();
                foreach (var o in a.orders)
                    if (o != null && options.TryGetValue(o.enemy, out var list) && o.option >= 0 && o.option < list.Count) got[o.enemy] = list[o.option];
                line = Clean(a.line);
                return got.Count > 0 ? got : null;
            }
            catch (Exception) { return null; }
        }

        // It is shown on screen: one short plain line.
        static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            s = s.Replace('\n', ' ').Replace('\r', ' ').Replace("<", "").Replace(">", "").Trim().Trim('"', '«', '»').Trim();
            return s.Length > 80 ? s.Substring(0, 77).TrimEnd() + "..." : s;
        }
    }
}
