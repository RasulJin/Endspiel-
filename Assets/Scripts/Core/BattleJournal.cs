namespace Jam.Core
{
    // The fight told in words, one line for one event; empty for what isn't worth telling.
    public sealed partial class Battle
    {
        public string Tell(BattleEvent e)
        {
            string Name(int id) => Get(id) is { } u ? u.Def.Name : "Кто-то";
            string who = Name(e.Unit), other = Name(e.Other);
            switch (e.Type)
            {
                case Ev.Turn: return e.Text == "Ход врага" ? "— Ход врага —" : "— Ход " + Turn + ": твой —";
                case Ev.Move: return who + ": ход на " + e.From.Near(e.To) + " кл.";
                case Ev.Push: return who + " отлетает";
                case Ev.Swap: return e.Other >= 0 ? who + " и " + other + " меняются местами" : who + " переносится";
                case Ev.Attack: return who + " бьёт. Цель: " + other;
                case Ev.Shot: return e.Other >= 0 ? who + " стреляет. Цель: " + other : who + " стреляет в камень: рикошет";
                case Ev.Bounce: return "Рикошет. Цель: " + other;
                case Ev.Blast: return who + ": удар по области";
                case Ev.Hit: return who + ": урон " + e.Amount + ", осталось " + e.Hp;
                case Ev.Heal: return who + ": лечение " + e.Amount + ", стало " + e.Hp;
                case Ev.Die: return who + " погибает";
                case Ev.Revive: return who + " возрождается, здоровье " + e.Hp;
                case Ev.Spawn: return "Появляется " + who;
                case Ev.Transform: return e.Text;
                case Ev.Status: return who + ": " + e.Text.ToLower();
                case Ev.Item:
                    string thing = "«" + e.Text + "»";
                    if (e.Other < 0) return "Твоя вещь " + thing + ". Цель: " + who;
                    return other + " применяет " + thing + (e.Unit == e.Other ? " на себя" : ". Цель: " + who);
                case Ev.Roll: return e.Text + ": " + e.Amount + " ОД";
                case Ev.Restore: return "Пески времени: два хода назад";
                case Ev.Ap: return "Отряд: " + e.Text;
                case Ev.Say: return e.Text.Contains(":") ? e.Text : who + ": «" + e.Text + "»";
                case Ev.Miss: return who + ": " + e.Text.ToLower();
                case Ev.Intent: return who + " " + e.Text;
                case Ev.Lose: return e.Text;
                case Ev.Win: return "Победа!";
                default: return "";
            }
        }
    }
}
