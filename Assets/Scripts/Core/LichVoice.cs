using System;
using System.Collections.Generic;
using System.Linq;

namespace Jam.Core
{
    // What the Lich says by himself when no artificial mind speaks for him: a line after the enemies' turn, chosen by what
    // happened (a figure fell, a trick used the third time, his forecast right or wrong), a story about the hall now and
    // then, a taunt in a quiet turn. One line a turn at most, never the same twice in a hall.
    public sealed class LichVoice
    {
        readonly Random random;
        readonly HashSet<string> said = new();
        int quiet;
        bool storyTold;

        public LichVoice(int seed) { random = new Random(seed); }

        bool fallSpoken;   // a figure's fall was answered at once: the turn's line after it would only cut that voice

        // A figure of the squad falls: one word at once, the same moment it falls. "" when it has spoken of a fall already.
        public string OnFall(string name)
        {
            if (fallSpoken) return "";
            fallSpoken = true;
            return Say(Fell, name);
        }

        public static readonly string[] Entry =
        {
            "Герцог. Она часто называла твоё имя. Первые сто ночей.",
            "Тише. Инкубатор спит, а его дети — нет.",
            "В этом склепе никто не лежит спокойно. Ты тоже не будешь.",
            "Скупщик торгует мечами мёртвых. Твой он уже оценил.",
            "Этот рыцарь присягал твоему деду. Теперь он присягает мне.",
            "Вот она, Герцог. Подойди ближе. Она узнает тебя — если я разрешу.",
            "Вот твой отряд, Герцог. Таким он станет у меня.",
        };

        // A story about the hall, once a fight, when nothing else is worth a word.
        public static readonly string[][] Stories =
        {
            new[] { "Дозорный трубит не тревогу. Он зовёт меня к ужину.", "Ворота за тобой открыты. Отсюда просто никто не уходит." },
            new[] { "Слизь помнит каждого, кого переварила. Прислушайся — они ещё спорят.", "Отродья растут быстро. Особенно на героях." },
            new[] { "Жрица поднимает мёртвых бережно. При жизни она принимала роды.", "Встань на могилу — и она закроется. Мёртвые этого не прощают." },
            new[] { "Скупщик берёт плату вперёд. Иногда — пальцами.", "Каждый ящик здесь подписан. На одном уже твоё имя." },
            new[] { "Не смотри в пропасть, Герцог. Там лежат те, кто смотрел.", "Рыцарь просил у меня смерти. Я дал ему работу." },
            new[] { "Она звала тебя, когда спускалась. Потом звать перестала.", "Каждый твой удар по ней я почувствую. Она — тоже." },
            new[] { "Лич — это то, что от меня видели живые. Архилич — то, что видят мёртвые.", "Тысячу лет я учусь у героев. Ты первый, кто ничему меня не научил." },
        };

        static readonly string[] Fell = { "{0} пал. К утру он встанет — уже моим.", "Ещё одна душа на моей полке.", "Ты бережёшь Герцога. А их — нет.", "{0} звал тебя. Ты не услышал.", "Твоих всё меньше, моих всё больше. Это одни и те же.", "Не оглядывайся. Он уже не твой.", "Она бы заплакала. Я не умею.", "Кости ещё тёплые. Это ненадолго." };
        static readonly string[] Lost = { "Бери. Я подниму его к утру.", "Этого не жаль. Он и живым служил плохо.", "Убить мёртвого. Почти смешно." };
        static readonly string[] Quiet = { "Думай. Мёртвые никуда не спешат.", "Твоя свеча догорает, Герцог. Моя — нет.", "Она тоже долго выбирала. И ошиблась." };
        static readonly string[] Again = { "«{0}» — в третий раз. Спасибо за урок.", "Ты снова тянешься к «{0}». Теперь и я умею." };
        static readonly string[] Right = { "{0}. Я знал это раньше, чем ты решил.", "{0}. Ты ходишь, как она: сердцем вперёд." };
        const string Wrong = "Этого я не ждал. Повтори — и буду ждать.";

        // The line for this enemy turn, or "". Player turn: log from playerFrom to enemyFrom; the enemies' turn: from enemyFrom
        // on. Foreseen: what the Lich expected the player to do this turn, in the words of Battle.Foreseen.
        public string Next(Battle b, int hall, int playerFrom, int enemyFrom, string foreseen)
        {
            var log = b.Log;
            if (log.Skip(enemyFrom).Any(e => e.Type == Ev.Say && (e.Text.StartsWith("Лич") || e.Text.StartsWith("Архилич: «")))) { fallSpoken = false; return ""; }   // he has spoken this turn already
            if (fallSpoken) { fallSpoken = false; return ""; }   // the fall was answered when it happened: one voice at a time
            var fell = log.Skip(enemyFrom).Where(e => e.Type == Ev.Die && b.Get(e.Unit) is { Born: Side.Player }).Select(e => b.Get(e.Unit)).FirstOrDefault();
            if (fell != null) return Say(Fell, fell.Def.Name);

            var mine = log.Skip(playerFrom).Take(Math.Max(0, enemyFrom - playerFrom)).ToList();
            foreach (var a in Defs.Abilities.Values)
            {
                int now = mine.Count(e => e.Type == Ev.Say && e.Text == a.Name && b.Get(e.Unit) is { Born: Side.Player });
                int before = log.Take(playerFrom).Count(e => e.Type == Ev.Say && e.Text == a.Name && b.Get(e.Unit) is { Born: Side.Player });
                if (now > 0 && before < 3 && before + now >= 3) { var l = Say(Again, a.Name); if (l != "") return l; }
            }

            if (foreseen.Length > 0 && quiet % 2 == 0)
            {
                var did = new HashSet<string>(mine.Where(e => e.Type == Ev.Say && b.Get(e.Unit) is { Born: Side.Player }).Select(e => "«" + e.Text + "»")
                    .Concat(mine.Where(e => e.Type is Ev.Attack or Ev.Shot && b.Get(e.Unit) is { Born: Side.Player } && b.Get(e.Other) != null).Select(e => "удар по " + b.Get(e.Other).Def.Name)));
                var hit = foreseen.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(did.Contains);
                quiet++;
                if (hit != null) { var l = Say(Right, hit.Replace("удар по ", "удар — ")); if (l != "") return l; }
                else if (did.Count > 0 && !said.Contains(Wrong)) { said.Add(Wrong); return Wrong; }
            }

            if (!storyTold && b.Turn >= 2 && hall >= 1 && hall <= Stories.Length)
            {
                storyTold = true;
                var l = Say(Stories[hall - 1], "");
                if (l != "") return l;
            }
            if (log.Skip(enemyFrom).Any(e => e.Type == Ev.Die && b.Get(e.Unit) is { Born: Side.Enemy }) && random.Next(3) == 0) return Say(Lost, "");
            return quiet++ % 3 == 2 ? Say(Quiet, "") : "";
        }

        // One of the lines not yet said in this hall, with the name put in.
        string Say(string[] lines, string name)
        {
            var fresh = lines.Where(l => !said.Contains(l)).ToList();
            if (fresh.Count == 0) return "";
            var l = fresh[random.Next(fresh.Count)];
            said.Add(l);
            return string.Format(l, name);
        }

        public const string ArchWin = "Тысячу лет я учился у героев. Ты первый научил меня проигрывать.", ArchLose = "Жаль. Ты был почти нечитаемым.";   // the Archlich's last word, voiced
        public const string LastLine = "Ложись рядом с ней, Герцог. Места хватит.";   // voiced on the end screen

        // The last word, when the run is over: what the player leaned on, read from the run.
        public static string Verdict(Run run, bool won)
        {
            var (fav, n) = run.Favourite();
            if (won)
                return fav == null ? "Тело ты отбил. Разум её у меня — а тебя я так и не прочёл."
                    : "Тело ты отбил. Разум её у меня. А «" + fav + "» теперь и мой.";
            return (fav == null ? "Ты пришёл без единого заклинания. Смело. И глупо." : "«" + fav + "» — твоя любимая привычка. Привычки и хоронят.")
                + "\n" + LastLine;
        }
    }
}
