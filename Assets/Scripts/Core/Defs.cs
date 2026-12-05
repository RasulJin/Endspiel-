using System;
using System.Collections.Generic;

namespace Jam.Core
{
    public enum Side { Player, Enemy }
    public enum Kind { King, Knight, Bishop, Rook, Pawn, Swordsman, Archer, Slime, SmallSlime, Incubator, Mage, Necromancer, Captain, Queen, DeathKnight, Warden, ShadowRook, ShadowKnight, ShadowBishop, ShadowPawn, Algorithm }
    public enum Ability { Heal, Order, Aggro, Stun, Ricochet, Explosion, Gallop, Trample, Sacrifice, Dash, Step, Submit, Call }
    // How well the Lich plays: the same enemies, a different mind.
    public enum Mind { Apprentice, Master, Grandmaster }
    public enum ItemId { Hammer, Shackles, Stick, Inspiration, Teleport, Cloak, Thorns, Sands, Kiznaiver, Reincarnation }

    public sealed class KindDef
    {
        public readonly string Name, Role;
        public readonly int Hp, Damage, Speed;
        public KindDef(string name, int hp, int damage, int speed, string role) { Name = name; Hp = hp; Damage = damage; Speed = speed; Role = role; }
    }

    public sealed class AbilityDef
    {
        public readonly Kind Owner;
        public readonly bool White, Innate;   // innate: always there, never learned or improved, any number of times a turn
        public readonly int Cost;
        public readonly string Name, Text, Better;   // what it does, and what level 2 adds
        public AbilityDef(Kind owner, bool white, int cost, string name, string text, string better, bool innate = false)
        { Owner = owner; White = white; Innate = innate; Cost = cost; Name = name; Text = text; Better = better; }
    }

    public sealed class ItemDef
    {
        public readonly int Tier, Price;
        public readonly string Name, Text;
        public ItemDef(int tier, string name, string text) { Tier = tier; Price = tier == 1 ? 6 : tier == 2 ? 10 : 16; Name = name; Text = text; }
    }

    // Every name, number and description of the game, in one place: the balance is tuned here.
    public static class Defs
    {
        public const int ApPerTurn = 5, ApMax = 9, AttackCost = 2, MoveCost = 1, ItemCost = 1, CastleCost = 1, MaxItems = 4;

        public static readonly Dictionary<Kind, KindDef> Kinds = new()
        {
            [Kind.King] = new("Герцог", 1, 0, 1, "Поддержка. Не бьёт. Гибнет от одного удара."),
            [Kind.Rook] = new("Паладин", 28, 2, 4, "Защита. Ходит по прямой до 4 клеток. Удар на 2 по трём клеткам перед собой."),
            [Kind.Bishop] = new("Чародей", 10, 5, 4, "Маг. Ходит по диагонали до 4 клеток, бьёт издалека: чем дальше, тем сильнее."),
            [Kind.Knight] = new("Всадник", 12, 5, 0, "Прыгун. Перепрыгивает всех."),
            [Kind.Pawn] = new("Латник", 8, 4, 1, "Встанет на реликвию павшей фигуры — станет ею."),
            [Kind.Swordsman] = new("Костолом", 5, 4, 4, "Бьёт соседнюю клетку. Врождённое «Добить»: +2 урона по фигуре, у которой меньше половины здоровья."),
            [Kind.Archer] = new("Могильный стрелок", 4, 4, 3, "Стреляет по линии до 5 клеток. Можно заслонить. Врождённое «Пригвоздить»: подстреленная фигура следующий ход ходит за 2 ОД."),
            [Kind.Slime] = new("Большое отродье", 6, 3, 2, "Врождённое «Деление»: погибнув, делится на два Отродья. «Поглощение»: глотает фигуру рядом, если у неё 8 здоровья или меньше, и лопается на три."),
            [Kind.SmallSlime] = new("Отродье", 3, 6, 3, "Маленькое, но злое. Врождённое «Стая»: +1 урона за каждое другое Отродье рядом с целью."),
            [Kind.Incubator] = new("Инкубатор", 8, 0, 0, "Врождённое «Выводок»: рождает отродье раз в 2 хода. Сломай его."),
            [Kind.Mage] = new("Чернокнижник", 9, 5, 3, "Бьёт крестом из 5 клеток. Врождённое «Кровопийца»: лечится на половину нанесённого урона."),
            [Kind.Necromancer] = new("Костяная жрица", 12, 2, 2, "Хозяйка склепа. Врождённое «Подъём»: раз в 2 хода поднимает скелета из могилы или из павшего врага. Встань на могилу — запечатаешь её."),
            [Kind.Captain] = new("Скупщик душ", 18, 7, 4, "Врождённое «Чужой рюкзак»: применяет вещи с аукциона. Убит — вещи твои."),
            [Kind.Queen] = new("Падшая герцогиня", 67, 7, 4, "Владеет всем, чему научился ты: два приёма за ход. Врождённое «Круг мёртвых»: кто падёт в 5 клетках от неё, в конце хода встанет её скелетом. Падёт она — падут и её мёртвые."),
            [Kind.Warden] = new("Старший дозорный", 10, 5, 3, "Хозяин сторожевого зала. Стреляет по линии до 5 клеток. Врождённое «Рог тревоги»: пока он жив, каждые 3 хода в зал входит Костолом."),
            // the secret end: the mind of magic, and your own squad in black
            [Kind.Algorithm] = new("Архилич", 50, 7, 4, "Тот, кто держал Герцогиню. Ходит как ферзь. Врождённое «Зеркало»: владеет всеми твоими приёмами, два за ход."),
            [Kind.ShadowRook] = new("Чёрный Паладин", 20, 4, 4, "Зеркало твоего Паладина. Врождённое «Отражение»: бьёт любую соседнюю клетку."),
            [Kind.ShadowKnight] = new("Чёрный Всадник", 12, 5, 1, "Зеркало твоего Всадника. Врождённое «Отражение»: прыгает ходом коня."),
            [Kind.ShadowBishop] = new("Чёрный Чародей", 9, 5, 4, "Зеркало твоего Чародея. Врождённое «Отражение»: стреляет по диагоналям."),
            [Kind.ShadowPawn] = new("Чёрный Латник", 7, 4, 2, "Зеркало твоего Латника. Врождённое «Отражение»: бьёт соседние клетки."),
            [Kind.DeathKnight] = new("Рыцарь смерти", 45, 8, 4, "Страж перед тронным залом. Бьёт любую соседнюю клетку. Через ход заносит косу: всё в 2 клетках от него, 12 урона. Врождённое «Латы»: каждый удар по нему на 2 слабее."),
        };

        public static readonly Dictionary<Ability, AbilityDef> Abilities = new()
        {
            [Ability.Heal] = new(Kind.King, true, 2, "Лечение", "Лечит союзника на 6 сейчас и ещё на 6 в начале следующего хода. Отдыхает 2 хода.", "6+6 становится 10+10."),
            [Ability.Order] = new(Kind.King, false, 1, "Приказ", "Следующий удар союзника в этом ходу +3 урона.", "Бонус +5."),
            [Ability.Aggro] = new(Kind.Rook, true, 2, "Агро", "Враги в радиусе 2 бьют только Паладина.", "Радиус 3, урон по Паладину вдвое меньше."),
            [Ability.Stun] = new(Kind.Rook, false, 2, "Стан", "Враг в радиусе 2 пропускает ход.", "Ещё и 3 урона."),
            [Ability.Ricochet] = new(Kind.Bishop, true, 3, "Рикошет", "7 урона цели, потом отскок в ближайшего врага: 50%.", "Два отскока."),
            [Ability.Explosion] = new(Kind.Bishop, false, 4, "Взрыв", "Тратит все ОД (от 4). Урон 8–12 всем в зоне, своим тоже. Чародей лежит 2 хода. Раз за зал.", "Своих не задевает."),
            [Ability.Gallop] = new(Kind.Knight, true, 2, "Галоп", "До конца хода 3 хода Всадника бесплатно.", "4 бесплатных хода."),
            [Ability.Trample] = new(Kind.Knight, false, 2, "Топот", "Прыжок: 4 урона всем врагам рядом и толчок.", "6 урона."),
            [Ability.Sacrifice] = new(Kind.Pawn, true, 0, "Жертва", "Латник гибнет, отряд получает 3 ОД. Вернётся в следующем зале.", "Даёт 4 ОД."),
            [Ability.Dash] = new(Kind.Pawn, false, 1, "Рывок", "На 2–3 клетки по прямой в любую сторону.", "На 2–4 клетки."),
            [Ability.Step] = new(Kind.Bishop, true, 1, "Шаг", "Врождённая. Одна клетка в любую сторону.", "", true),
            [Ability.Call] = new(Kind.Pawn, true, 3, "Зов павшего", "Врождённая. Переносится на ближайшую реликвию павшего союзника и становится им.", "", true),
            [Ability.Submit] = new(Kind.King, true, 2, "Подчинение", "Врождённая. Враг рядом служит тебе до конца хода: ходи и бей им. Не действует на хозяев залов и Герцогиню. Раз за зал.", "", true),
        };

        public static readonly Dictionary<ItemId, ItemDef> Items = new()
        {
            [ItemId.Hammer] = new(1, "Молоток", "Лечит фигуру на 6."),
            [ItemId.Shackles] = new(1, "Кандалы", "Каждый шаг врага стоит +1 ОД. 2 хода."),
            [ItemId.Stick] = new(1, "Палка-стрелялка", "4 урона по линии от любой фигуры. Убила — +1 ОД."),
            [ItemId.Inspiration] = new(1, "Вдохновение", "Урон фигуры +2 до конца хода."),
            [ItemId.Teleport] = new(2, "Камень телепортации", "Переносит фигуру на свободную клетку не дальше 6."),
            [ItemId.Cloak] = new(2, "Плащ-невидимка", "Прячет фигуру на следующий ход врага."),
            [ItemId.Thorns] = new(2, "Острые углы", "На 1 ход возвращает атакующему 100% урона."),
            [ItemId.Sands] = new(3, "Пески времени", "Отменяют 2 прошлых хода. Мёртвые оживают."),
            [ItemId.Kiznaiver] = new(3, "Кизнайвер", "Связывает с ближайшим союзником на 2 хода: урон пополам, эффекты на обоих, не дальше 2 клеток."),
            [ItemId.Reincarnation] = new(3, "Камень реинкарнации", "Только на 1 ходу. После смерти — возрождение с 50% здоровья."),
        };

        // How many turns an ability rests after use (1: once a turn). The explosion and the subduing stay once a hall.
        public static int Cooldown(Ability a) => a switch
        {
            Ability.Aggro or Ability.Stun or Ability.Gallop or Ability.Trample or Ability.Heal => 2,
            Ability.Sacrifice or Ability.Step => 0,
            _ => 1,
        };

        // The die thrown at the start of each turn, for both sides: 1d6 + 2.
        public const int DiceMin = 3, DiceMax = 8;
        // The die has twenty faces, the high ones rare: 3 x3, 4 x4, 5 x5, 6 x4, 7 x2, 8 x2 (5.2 on average).
        public static readonly int[] DiceFaces = { 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 5, 6, 6, 6, 6, 7, 7, 8, 8 };

        public static Ability White(Kind k) => Of(k, true);
        public static Ability Black(Kind k) => Of(k, false);

        static Ability Of(Kind k, bool white)
        {
            foreach (var p in Abilities) if (p.Value.Owner == k && p.Value.White == white && !p.Value.Innate) return p.Key;
            throw new KeyNotFoundException(k.ToString());
        }

        // The bishop's shot: the farther the target, the harder it hits.
        public const int ShotMin = 2, ShotMax = 7;
        public static int ShotDamage(int distance) => Math.Min(ShotMax, ShotMin + Math.Max(1, distance) - 1);

        // All the points go into an explosion: 4 of them make it whole, each one more adds a tenth, so 9 make one and a half.
        public static int ExplosionDamage(int ap) => (Value(Ability.Explosion, 1) * (10 + Math.Max(0, Math.Min(ap, ApMax) - Abilities[Ability.Explosion].Cost)) + 5) / 10;

        public static string MindName(Mind m) => m switch { Mind.Apprentice => "Ученик", Mind.Grandmaster => "Гроссмейстер", _ => "Мастер" };
        public static string MindText(Mind m) => m switch
        {
            Mind.Apprentice => "Лич ещё учится: не просчитывает твой ответ, не бьёт толпой и не плетёт сеть вокруг Герцога. Для первой партии.",
            Mind.Grandmaster => "Лич в полную силу: просчитывает твой ответ, плетёт сеть и ставит вилки. Врагов столько же — сильнее он только умом.",
            _ => "Лич просчитывает твой ответ на ход вперёд, плетёт сеть вокруг Герцога и не подставляет своих.",
        };

        public static bool HasAbilities(Kind k) => k <= Kind.Pawn;
        public static bool Boss(Kind k) => k is Kind.Queen or Kind.Captain or Kind.DeathKnight or Kind.Incubator or Kind.Necromancer or Kind.Warden or Kind.Algorithm;   // no subduing them

        // value of an ability at level 1 and 2
        public static int Value(Ability a, int level) => a switch
        {
            Ability.Heal => level > 1 ? 10 : 6,
            Ability.Order => level > 1 ? 5 : 3,
            Ability.Aggro => level > 1 ? 3 : 2,
            Ability.Stun => level > 1 ? 3 : 0,
            Ability.Ricochet => 7,
            Ability.Explosion => 8,
            Ability.Gallop => level > 1 ? 4 : 3,
            Ability.Trample => level > 1 ? 6 : 4,
            Ability.Sacrifice => level > 1 ? 4 : 3,
            Ability.Dash => level > 1 ? 4 : 3,
            _ => 0,
        };
    }
}
