using System.Linq;
using System.Reflection;
using Jam.Core;
using NUnit.Framework;

namespace Jam.Tests
{
    // The rules of 4 December, evening: the finishing blow, the bosses, the masters of the six halls, every monster's trait,
    // the teammate's list.
    public class EveningRulesTests
    {
        static Cell C(int x, int y) => new Cell(x, y);
        static Battle New(int size = 8, HallPlan plan = null) => new Battle(new Grid(size, size), 1, null, null, null, plan ?? HallPlan.Plain(1));
        static void Call(Battle b, string method, params object[] args) =>
            typeof(Battle).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(b, args);

        [Test]
        public void Kill_GivesTheNextPoint()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var n = b.Add(Side.Player, Kind.Knight, C(3, 3));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(4, 5));
            b.Add(Side.Enemy, Kind.Archer, C(0, 7));
            b.Start(Side.Player);
            foe.Hp = 1;
            int ap = b.Ap;
            Assert.IsTrue(b.TryAttack(n, foe));
            Assert.AreEqual(ap - Defs.AttackCost + Battle.KillBonus, b.Ap);
        }

        [Test]
        public void Queen_RaisesTheFallenInHerCircle_OnceAndAsHers()
        {
            var b = New(12);
            b.KingTargetsMax = 0;
            b.Add(Side.Player, Kind.King, C(11, 0));
            var n = b.Add(Side.Player, Kind.Knight, C(2, 6));
            n.Hp = n.MaxHp = 60;   // it stands in her circle after the kill: it must not fall there too
            var r = b.Add(Side.Player, Kind.Rook, C(9, 3));
            var near = b.Add(Side.Enemy, Kind.Swordsman, C(3, 8));
            var far = b.Add(Side.Enemy, Kind.Swordsman, C(9, 1));
            b.Add(Side.Enemy, Kind.Queen, C(2, 10));
            b.Start(Side.Player);
            near.Hp = far.Hp = 1;
            Assert.IsTrue(b.TryAttack(n, near));
            Assert.IsTrue(b.TryAttack(r, far));
            Assert.IsTrue(Battle.InAura(b.Units.First(u => u.Kind == Kind.Queen), C(3, 8)));
            b.EndTurn();
            var risen = b.Units.Where(u => u.Risen).ToList();
            Assert.AreEqual(1, risen.Count, "only the one that fell in her circle");
            Assert.AreEqual(Side.Enemy, risen[0].Side);
        }

        [Test]
        public void Queen_UsesTwoMovesATurn()
        {
            int most = 0;
            for (int seed = 0; seed < 10; seed++)
            {
                var b = new Battle(new Grid(12, 12), seed) { QueenMoves = new[] { Ability.Order, Ability.Aggro, Ability.Gallop }.ToList() };
                b.Add(Side.Player, Kind.King, C(11, 0));
                b.Add(Side.Player, Kind.Rook, C(3, 3));
                b.Add(Side.Enemy, Kind.Queen, C(4, 7));
                b.Start(Side.Player);
                for (int t = 0; t < 4 && b.Phase == Phase.Player; t++)
                {
                    int from = b.Log.Count;
                    b.EndTurn();
                    most = System.Math.Max(most, b.Log.Skip(from).Count(e => e.Type == Ev.Say && e.Text.StartsWith("Герцогиня: ")));
                }
            }
            Assert.AreEqual(Battle.QueenPerTurn, most);
        }

        [Test]
        public void DeathKnight_ShowsHisScythe_AndItLandsNextTurn()
        {
            var b = New();
            b.KingTargetsMax = 0;
            b.Add(Side.Player, Kind.King, C(7, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(3, 3));
            var dk = b.Add(Side.Enemy, Kind.DeathKnight, C(3, 6));
            b.Start(Side.Enemy);
            Assert.IsTrue(dk.Intents.Any(i => i.Type == IntentType.Blast && i.Range == Battle.ScytheRange), "shown, not struck");
            int hp = rook.Hp;
            Assert.AreEqual(hp, rook.MaxHp, "nobody is hurt before the player's first turn");
            b.EndTurn();
            Assert.LessOrEqual(rook.Hp, hp - Battle.ScytheDamage);
        }

        [Test]
        public void Pawn_CallsItselfToTheNearestRelic_AndBecomesIt()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var pawn = b.Add(Side.Player, Kind.Pawn, C(0, 1));
            var knight = b.Add(Side.Player, Kind.Knight, C(5, 5));
            b.Add(Side.Enemy, Kind.Swordsman, C(0, 7));
            b.Start(Side.Player);
            knight.Hp = 0;
            Call(b, "Die", knight, null);
            CollectionAssert.AreEqual(new[] { C(5, 5) }, b.AbilityTargets(pawn, Ability.Call));
            Assert.IsTrue(b.TryAbility(pawn, Ability.Call, C(5, 5)));
            Assert.AreEqual(Kind.Knight, pawn.Kind);
            Assert.AreEqual(C(5, 5), pawn.Cell);
        }

        // A shot into the ground flies no farther than a bounce does (4 cells), or it reached any enemy from any distance.
        [Test]
        public void Ricochet_IntoTheGround_FliesNoFartherThanABounce()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var s = b.Add(Side.Player, Kind.Bishop, C(0, 0));
            b.Add(Side.Enemy, Kind.Swordsman, C(6, 3));
            b.Start(Side.Player);
            var targets = b.AbilityTargets(s, Ability.Ricochet);
            CollectionAssert.Contains(targets, C(4, 4));
            CollectionAssert.DoesNotContain(targets, C(5, 5));
            CollectionAssert.DoesNotContain(targets, C(6, 6));
        }

        [Test]
        public void Ricochet_BouncesOffAnEmptyCell_IntoTheEnemyItSees()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var s = b.Add(Side.Player, Kind.Bishop, C(0, 0));
            var foe = b.Add(Side.Enemy, Kind.Swordsman, C(5, 3));
            foe.Hp = foe.MaxHp = 20;
            b.Start(Side.Player);
            CollectionAssert.Contains(b.AbilityTargets(s, Ability.Ricochet), C(2, 2));
            CollectionAssert.AreEqual(new[] { foe }, b.RicochetChain(C(2, 2)));
            Assert.IsTrue(b.TryAbility(s, Ability.Ricochet, C(2, 2)));
            Assert.AreEqual(20 - b.RicochetDamage(s), foe.Hp, "the whole blow: the empty cell took none of it");
        }

        [Test]
        public void EveryMonster_HasItsOwnTrait_ToldOnItsCard()
        {
            foreach (var k in new[] { Kind.Swordsman, Kind.Archer, Kind.Slime, Kind.SmallSlime, Kind.Incubator, Kind.Mage, Kind.Necromancer, Kind.Captain, Kind.Queen, Kind.DeathKnight, Kind.Warden })
                StringAssert.Contains("Врождённ", Defs.Kinds[k].Role, k.ToString());
        }

        [Test]
        public void Traits_Bonebreaker_Archer_Warlock_Pack_Plate()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var rook = b.Add(Side.Player, Kind.Rook, C(3, 3));
            var sword = b.Add(Side.Enemy, Kind.Swordsman, C(3, 4));
            var archer = b.Add(Side.Enemy, Kind.Archer, C(3, 7));
            var mage = b.Add(Side.Enemy, Kind.Mage, C(0, 7));
            var dk = b.Add(Side.Enemy, Kind.DeathKnight, C(6, 6));
            var s1 = b.Add(Side.Enemy, Kind.SmallSlime, C(2, 3));
            b.Add(Side.Enemy, Kind.SmallSlime, C(4, 3));
            b.Start(Side.Player);

            Call(b, "Damage", sword, rook, 4, false, false);
            Assert.AreEqual(rook.MaxHp - 4, rook.Hp, "a healthy one takes the plain blow");
            rook.Hp = 10;
            Call(b, "Damage", sword, rook, 4, false, false);
            Assert.AreEqual(10 - 4 - Battle.FinishBonus, rook.Hp, "the wounded: finished harder");

            Call(b, "Damage", archer, rook, 1, false, false);
            Assert.AreEqual(1, rook.Shackled, "pinned: its next move costs more");

            mage.Hp = 3;
            Call(b, "Damage", mage, rook, 2, false, false);
            Assert.AreEqual(4, mage.Hp, "the warlock drinks half of what it spills");

            rook.Hp = 20;
            Call(b, "Damage", s1, rook, 3, false, false);
            Assert.AreEqual(20 - 3 - 1, rook.Hp, "the pack: +1 for the other one beside");

            Call(b, "Damage", rook, dk, 3, false, false);
            Assert.AreEqual(dk.MaxHp - 3 + Battle.Armour, dk.Hp, "his plate takes one off");
        }

        [Test]
        public void Warden_CallsABonebreakerEveryThirdTurn()
        {
            var b = New();
            b.KingTargetsMax = 0;
            b.Add(Side.Player, Kind.King, C(7, 0));
            b.Add(Side.Player, Kind.Rook, C(0, 0));
            b.Add(Side.Enemy, Kind.Warden, C(4, 7));
            b.Start(Side.Player);
            for (int t = 0; t < Battle.AlarmEvery && b.Phase == Phase.Player; t++) b.EndTurn();
            Assert.AreEqual(1, b.Units.Count(u => u.Alive && u.Called && u.Kind == Kind.Swordsman));
        }

        [Test]
        public void Priestess_RaisesFromAGrave_UnlessAFigureStandsOnIt()
        {
            var plan = new HallPlan();
            plan.Graves.Add(C(1, 5));
            plan.Graves.Add(C(5, 5));
            var b = New(8, plan);
            b.KingTargetsMax = 0;
            b.Add(Side.Player, Kind.King, C(7, 0));
            b.Add(Side.Player, Kind.Rook, C(5, 5)).Hp = 28;
            b.Add(Side.Enemy, Kind.Necromancer, C(3, 7));
            b.Start(Side.Player);
            for (int t = 0; t < 6 && b.Phase == Phase.Player && !b.Units.Any(u => u.Called); t++) b.EndTurn();   // she raises every other turn, when she has the points
            Assert.AreEqual(1, b.Units.Count(u => u.Alive && u.Called && u.Kind == Kind.Swordsman), "one risen, from the open grave");
            CollectionAssert.DoesNotContain(b.Graves, C(5, 5), "the grave the rook stood on is sealed for good");
        }

        [Test]
        public void InnateTricks_AreNotWrittenDown()
        {
            var run = new Run(4);
            run.Choose(run.Offers[0]);
            var b = run.Enter(new Grid(8, 8));
            var me = b.Alive(Side.Player).First();
            for (int i = 0; i < Run.Seal; i++) b.Log.Add(new BattleEvent { Type = Ev.Say, Unit = me.Id, Text = Defs.Abilities[Ability.Step].Name });
            foreach (var e in b.Alive(Side.Enemy).ToList()) e.Hp = 0;
            typeof(Battle).GetProperty("Phase").SetValue(b, Phase.Won);
            run.Finish();
            Assert.IsFalse(run.Uses.ContainsKey(Defs.Abilities[Ability.Step].Name), "three steps are no lesson: they don't shut the hidden hall");
        }

        [Test]
        public void TheDemoKey_GoesStraightToTheArchlich()
        {
            var run = new Run(6);
            run.JumpToSecret();
            Assert.AreEqual(Stage.Decoded, run.Stage);
            run.EnterSecret();
            Assert.AreEqual(Run.SecretHall, run.Hall);
            Assert.AreEqual(Kind.Algorithm, run.Muster(run.Hall)[0], "the Archlich waits in his hall");
        }

        [Test]
        public void NoRewardDoors_BeforeTheThrone()
        {
            var run = new Run(5);
            run.Uses["Лечение"] = Run.Seal;
            for (int guard = 0; guard < 10 && run.Hall < Run.LastHall; guard++)
            {
                if (run.Stage == Stage.Start) run.Choose(run.Offers[0]);
                var b = run.Enter(new Grid(8, 8));
                foreach (var e in b.Alive(Side.Enemy).ToList()) e.Hp = 0;
                typeof(Battle).GetProperty("Phase").SetValue(b, Phase.Won);
                run.Finish();
                while (run.Offers.Count > 0) run.Choose(run.Offers[0]);
                run.LeaveSpoils();
                if (run.Stage == Stage.Auction) run.LeaveAuction();
                if (run.Hall == 5) Assert.AreEqual(0, run.Doors.Count, "the throne is next: no reward that would never come, no skull");
                run.OpenDoor(0);
            }
            Assert.AreEqual(Run.LastHall, run.Hall);
        }


        [Test]
        public void Queen_GetsNoSkeleton_FromAFigureThatRisesByItsStone()
        {
            var b = New(12);
            b.KingTargetsMax = 0;
            b.Add(Side.Player, Kind.King, C(11, 0));
            var n = b.Add(Side.Player, Kind.Knight, C(3, 8));
            b.Add(Side.Player, Kind.Rook, C(9, 0));
            b.Add(Side.Enemy, Kind.Queen, C(2, 10));
            b.Start(Side.Player);
            n.MaxHp = 80;   // back with half: it must outlive the enemies' turn beside her
            n.Reincarnation = true;
            n.Hp = 0;
            Call(b, "Die", n, null);
            b.EndTurn();
            Assert.IsTrue(n.Alive, "back by its stone");
            Assert.IsFalse(b.Units.Any(u => u.Risen), "the stone brings it back itself; the Queen gets nothing");
        }

        [Test]
        public void TheScreen_PromisesWhatTheBlowTakes_PlateIncluded()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var n = b.Add(Side.Player, Kind.Knight, C(3, 3));
            var dk = b.Add(Side.Enemy, Kind.DeathKnight, C(4, 5));
            b.Start(Side.Player);
            int promised = b.ExpectedDamage(n, dk);
            Assert.AreEqual(b.AttackDamage(n, dk.Cell) - Battle.Armour, promised);
            Assert.IsTrue(b.TryAttack(n, dk));
            Assert.AreEqual(dk.MaxHp - promised, dk.Hp);
        }

        [Test]
        public void Lich_SpeaksOfTheFallen_AndNeverSaysTheSameTwice()
        {
            var b = New();
            b.Add(Side.Player, Kind.King, C(7, 0));
            var n = b.Add(Side.Player, Kind.Knight, C(3, 3));
            b.Add(Side.Player, Kind.Rook, C(0, 0));
            b.Add(Side.Enemy, Kind.Swordsman, C(0, 7));
            b.Start(Side.Player);
            var voice = new LichVoice(1);
            int from = b.Log.Count;
            n.Hp = 0;
            Call(b, "Die", n, null);
            var first = voice.Next(b, 5, 0, from, "");
            Assert.IsNotEmpty(first, "a figure fell: he has a word for it");
            var lines = new System.Collections.Generic.HashSet<string> { first };
            typeof(Battle).GetProperty("Turn").SetValue(b, 3);   // a story waits for the second turn
            for (int i = 0; i < 40; i++)
            {
                var l = voice.Next(b, 5, b.Log.Count, b.Log.Count, "");
                if (l != "") Assert.IsTrue(lines.Add(l), "said twice: " + l);
            }
            Assert.IsTrue(lines.Any(l => LichVoice.Stories[4].Contains(l)), "the hall's own story, once");
        }

        [Test]
        public void Lich_LastWord_NamesTheTrickYouLeanedOn()
        {
            var run = new Run(1);
            run.Uses["Рикошет"] = 5;
            run.Uses["Лечение"] = 2;
            StringAssert.Contains("Рикошет", LichVoice.Verdict(run, false));
            StringAssert.Contains("Места хватит", LichVoice.Verdict(run, false));
            StringAssert.Contains("«Рикошет» теперь и мой", LichVoice.Verdict(run, true));
            StringAssert.Contains("без единого заклинания", LichVoice.Verdict(new Run(2), false));
        }

        [Test]
        public void Pupil_DoesNotForesee_TheMasterDoes()
        {
            foreach (var (mind, foresees) in new[] { (Mind.Apprentice, false), (Mind.Master, true) })
            {
                var b = New();
                b.MindLevel = mind;
                b.Add(Side.Player, Kind.King, C(7, 0));
                b.Add(Side.Player, Kind.Rook, C(2, 2));
                b.Add(Side.Enemy, Kind.Swordsman, C(2, 6));
                b.Add(Side.Enemy, Kind.Archer, C(5, 7));
                b.Start(Side.Player);
                b.EndTurn();
                Assert.AreEqual(foresees, b.Foreseen.Length > 0 || b.Chosen != Battle.Stances[0], mind.ToString());
            }
        }

        [Test]
        public void EveryMind_MeetsTheSameEnemies()
        {
            var kinds = new[] { Mind.Apprentice, Mind.Master, Mind.Grandmaster }
                .Select(m => { var r = new Run(7) { Mind = m }; return string.Join(",", r.Muster(3).OrderBy(k => k)); }).ToList();
            Assert.AreEqual(1, kinds.Distinct().Count(), "a different mind, not more monsters");
        }

        static void Win(Run run)
        {
            var b = run.Enter(new Grid(8, 8));
            foreach (var e in b.Alive(Side.Enemy).ToList()) e.Hp = 0;
            typeof(Battle).GetProperty("Phase").SetValue(b, Phase.Won);
            run.Finish();
        }

        [Test]
        public void SecretEnd_OpensOnlyForOneTheLichCouldNotWriteDown()
        {
            var run = new Run(5);
            typeof(Run).GetProperty("Hall").SetValue(run, Run.LastHall);
            run.Uses["Лечение"] = 2;   // never three times
            Win(run);
            Assert.AreEqual(Stage.Decoded, run.Stage, "the voice goes on: Дешифровка");
            run.EnterSecret();
            Assert.AreEqual(Run.SecretHall, run.Hall);
            var foes = run.Muster(run.Hall);
            Assert.AreEqual(Kind.Algorithm, foes[0]);
            CollectionAssert.IsSubsetOf(new[] { Kind.ShadowRook, Kind.ShadowKnight, Kind.ShadowBishop, Kind.ShadowPawn }, foes, "your own squad, in black");
            Win(run);
            Assert.AreEqual(Stage.Won, run.Stage);

            var plain = new Run(6);
            typeof(Run).GetProperty("Hall").SetValue(plain, Run.LastHall);
            plain.Uses["Лечение"] = Run.Seal;   // written down
            Win(plain);
            Assert.AreEqual(Stage.Won, plain.Stage, "the Lich had you on record: the plain end");
        }

        [Test]
        public void WhatYouRepeat_TheDuchessAnswersWith()
        {
            var run = new Run(8);
            run.Uses["Рикошет"] = Run.Seal;
            typeof(Run).GetProperty("Hall").SetValue(run, Run.LastHall);
            var b = run.Enter(new Grid(8, 8));
            CollectionAssert.Contains(b.QueenMoves, Ability.Ricochet, "sealed by use, never bought");
        }

        [Test]
        public void ScytheClock_CountsTheEnemyTurnsLeft()
        {
            var b = New();
            b.KingTargetsMax = 0;
            b.Add(Side.Player, Kind.King, C(7, 0));
            b.Add(Side.Player, Kind.Rook, C(3, 3));
            var dk = b.Add(Side.Enemy, Kind.DeathKnight, C(3, 6));
            Assert.AreEqual(0, b.ScytheIn(dk), "ready before the first sweep");
            b.Start(Side.Enemy);
            Assert.AreEqual(1, b.ScytheIn(dk), "after a sweep: one turn of rest");
        }

        [Test]
        public void Portrait_NamesTheStyleAndTheBestFigure()
        {
            var run = new Run(9);
            run.Uses["Лечение"] = 9;
            run.KillsBy[Kind.Knight] = 4;
            StringAssert.Contains("Целитель", run.Portrait());
            StringAssert.Contains("Всадник", run.Portrait());
        }

        [Test]
        public void Chasm_StopsFeet_NotArrows()
        {
            var g = new Grid(5, 5);
            g.Hole(C(2, 2));
            var b = new Battle(g, 1);
            Assert.IsTrue(b.Sees(C(2, 0), C(2, 4)), "a shot flies over the chasm");
            Assert.IsFalse(b.Free(C(2, 2)), "nobody stands in it");
            var w = new Grid(5, 5);
            w.Block(C(2, 2));
            Assert.IsFalse(new Battle(w, 1).Sees(C(2, 0), C(2, 4)), "a wall still hides");
        }

        [Test]
        public void SixHalls_EachWithItsOwnMasterAndRule()
        {
            Assert.AreEqual(6, Run.LastHall);
            CollectionAssert.AllItemsAreUnique(Enumerable.Range(1, Run.LastHall).Select(Run.Master));
            for (int h = 1; h <= Run.LastHall; h++)
            {
                CollectionAssert.Contains(new Run(h).Muster(h), Run.Master(h));
                Assert.IsNotEmpty(Run.HallRule(h));
            }
        }
    }
}
