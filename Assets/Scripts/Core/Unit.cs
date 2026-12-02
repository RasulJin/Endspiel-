namespace Jam.Core
{
    public enum Team { Heroes, Master }

    public class Unit
    {
        public const int Actions = 2;
        public readonly string Id;
        public readonly Team Team;
        public readonly int MaxHp;
        public Cell Cell;
        public int Hp;
        public int ActionsLeft = Actions;
        public bool Alive => Hp > 0;

        public Unit(string id, Team team, Cell cell, int maxHp)
        {
            Id = id; Team = team; Cell = cell; MaxHp = Hp = maxHp;
        }
    }
}
