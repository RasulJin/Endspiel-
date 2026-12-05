using System.Collections.Generic;

namespace Jam.Core
{
    public enum IntentType { Strike, Shot, Blast, Ring, Birth, Raise }

    // What an enemy has shown it will do next: never changes once declared.
    public sealed class Intent
    {
        public readonly IntentType Type;
        public readonly Cell Target;    // Strike: the cell; Blast: the centre
        public readonly int Dx, Dy;     // Shot: the direction
        public readonly int Range;      // Shot: how far; Blast: the radius
        public readonly int Damage;
        public readonly bool Bounces;   // the Queen's ricochet
        public Intent(IntentType type, Cell target, int damage, int dx = 0, int dy = 0, int range = 0, bool bounces = false)
        { Type = type; Target = target; Damage = damage; Dx = dx; Dy = dy; Range = range; Bounces = bounces; }
    }

    public class Unit
    {
        public readonly int Id;
        public readonly Side Born;            // whose it is
        public Side Side;                     // whom it serves now: the king may subdue an enemy for a turn
        public Kind Kind;
        public int Slot = -1;                 // the player's roster place
        public Cell Cell;
        public int Hp, MaxHp;
        public bool Attacked, UsedAbility;    // once a turn each
        public int Stunned, Exhausted, Shackled, FreeMoves, LinkTurns, LinkId = -1, AggroBy = -1, Counter;
        public int OrderBonus, TurnBonus;
        public bool Moved;                    // a pawn's first move may be two cells
        public int HealNext;                  // the second half of a Heal: when its side's next turn begins
        public int Idle;                      // an enemy: its turns in a row without a step or a blow
        public bool StunImmune, Cloaked, Thorns, Guard, Reincarnation, Heir, Called, Risen;   // risen: the Queen's skeleton, never twice
        public List<Intent> Intents = new();
        public Dictionary<Ability, int> RestTill = new();   // the Queen's: the turn from which she may use it again

        public bool Alive => Hp > 0;
        public bool Subdued => Side != Born;
        public KindDef Def => Defs.Kinds[Kind];

        public Unit(int id, Side side, Kind kind, Cell cell, int hp = 0)
        {
            Id = id; Born = Side = side; Kind = kind; Cell = cell;
            MaxHp = Def.Hp;
            Hp = hp > 0 ? hp : MaxHp;
        }

        public Unit Clone()
        {
            var u = (Unit)MemberwiseClone();
            u.Intents = new List<Intent>(Intents);
            u.RestTill = new Dictionary<Ability, int>(RestTill);
            return u;
        }
    }
}
