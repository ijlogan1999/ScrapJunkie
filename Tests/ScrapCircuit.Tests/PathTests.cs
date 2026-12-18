using System.Linq;
using ScrapCircuit.Sim;
using Xunit;

namespace ScrapCircuit.Tests
{
    /// <summary>The one-robot design: SCRAPPER starts blank and grows along a path through its card picks.</summary>
    public class PathTests
    {
        static GameData D { get { return Rig.Data; } }

        static void KillP2(Rig r)
        {
            Assert.True(r.Until(() => r.St.M.Phase == Phase.Fight, 600));
            r.P2.Health = 1;
            r.Place(-300, 300);
            Assert.True(r.Until(() => r.St.M.Phase != Phase.Fight, 240, Rig.M));
        }

        static void PickCard(Rig r, int index)
        {
            Assert.Equal(Phase.CardPick, r.St.M.Phase);
            r.Step(0, 0, 30);
            for (int i = 0; i < 3; i++) { r.Step(0, Rig.Lf); r.Step(); }
            for (int i = 0; i < index; i++) { r.Step(0, Rig.Rt); r.Step(); }
            Assert.Equal(index, r.St.M.Cursor);
            r.Step(0, Rig.L);
        }

        [Fact]
        public void DataHasSixPathsWithFourSpecialsAndASuperEach()
        {
            Assert.Equal(6, D.Paths.Count);
            Assert.Equal(6, D.Paths.Select(p => p.Id).Distinct().Count());
            foreach (PathDef p in D.Paths)
            {
                Assert.True(p.Super >= 0, p.Id + " has no super");
                for (int n = 1; n <= 4; n++)
                {
                    CardDef c = D.Card(GameData.SpecialCardId(p.Index, n));
                    Assert.NotNull(c);
                    Assert.True(c.IsSpecial); Assert.Equal(p.Index, c.Path); Assert.True(c.Move >= 0);
                    Assert.False(string.IsNullOrEmpty(c.Name));
                }
            }
            // Every universal upgrade belongs to a path, and every path has at least two of them.
            for (int u = 0; u < (int)Upgrade.Count; u++) Assert.InRange(D.Card(u).Path, 0, 5);
            foreach (PathDef p in D.Paths) Assert.True(D.Cards.Count(c => !c.IsSpecial && c.Path == p.Index) >= 2, p.Id);
            Assert.Equal(15 + 24, D.Cards.Count);
        }

        [Fact]
        public void ScrapperStartsWithNoSpecialsAndNoPath()
        {
            var r = new Rig("scrap", "scrap");
            Assert.Equal(-1, r.P1.Path);
            Assert.Equal(0, BuildRules.SpecialCount(r.P1));
            for (int n = 1; n <= 4; n++) { Assert.Equal(-1, r.Sim.SpecialFor(0, n, false)); Assert.Equal(-1, r.Sim.SpecialFor(0, n, true)); }
            Assert.True(r.Sim.SuperFor(0, false) >= 0);
            Assert.Equal("Scrap Storm", D.Moves[r.Sim.SuperFor(0, false)].Name);
            // Pressing Special with nothing installed does nothing.
            r.Place(-800, 800);
            r.Step(Rig.S); r.Step(0, 0, 3);
            Assert.Equal(-1, r.P1.Move);
        }

        [Fact]
        public void FirstCardSetsThePathAndItsSuper()
        {
            for (int path = 0; path < 6; path++)
            {
                var r = new Rig("scrap", "scrap");
                r.Sim.SetCard(0, GameData.SpecialCardId(path, 1), true);
                Assert.Equal(path, r.P1.Path);
                Assert.Equal(D.Paths[path].Super, r.Sim.SuperFor(0, false));
                Assert.Equal(D.Card(GameData.SpecialCardId(path, 1)).Move, r.P1.SpMove(1));
                // A later card from another path does not change the path.
                int other = (path + 1) % 6;
                r.Sim.SetCard(0, GameData.SpecialCardId(other, 1), true);
                Assert.Equal(path, r.P1.Path);
                Assert.Equal(D.Card(GameData.SpecialCardId(other, 1)).Move, r.P1.SpMove(2));
                Assert.Equal(D.Paths[path].Super, r.Sim.SuperFor(0, false));
            }
        }

        [Fact]
        public void SpecialsFillSlotsInPickOrderAndStopAtFour()
        {
            var r = new Rig("scrap", "scrap");
            int[] cards = { GameData.SpecialCardId(0, 2), GameData.SpecialCardId(1, 1), GameData.SpecialCardId(2, 3), GameData.SpecialCardId(4, 1) };
            for (int i = 0; i < 4; i++)
            {
                Assert.True(r.Sim.CardAvailable(0, D.Card(cards[i])));
                r.Sim.SetCard(0, cards[i], true);
                Assert.Equal(D.Card(cards[i]).Move, r.P1.SpMove(i + 1));
                Assert.False(r.Sim.CardAvailable(0, D.Card(cards[i])));
            }
            Assert.False(r.Sim.CardAvailable(0, D.Card(GameData.SpecialCardId(5, 1))));
            // Removing one frees its slot; the next special takes that slot.
            r.Sim.SetCard(0, cards[1], false);
            Assert.False(r.P1.Unlocked(2));
            r.Sim.SetCard(0, GameData.SpecialCardId(5, 1), true);
            Assert.Equal(D.Card(GameData.SpecialCardId(5, 1)).Move, r.P1.SpMove(2));
        }

        [Fact]
        public void InstalledSpecialComesOutOnItsSlotInput()
        {
            var r = new Rig("scrap", "scrap");
            r.Sim.SetCard(0, GameData.SpecialCardId(0, 1), true);   // slot 1: S
            r.Sim.SetCard(0, GameData.SpecialCardId(4, 1), true);   // slot 2: L+S
            r.Place(-900, 900);
            r.Step(Rig.S);
            Assert.True(r.Until(() => r.P1.Move == r.P1.SpMove(1), 12));
            Assert.True(r.Until(() => r.P1.Move < 0, 240));
            r.Step(Rig.L | Rig.S);
            Assert.True(r.Until(() => r.P1.Move == r.P1.SpMove(2), 12));
        }

        [Fact]
        public void DroneCommandsNeedTheDroneFirst()
        {
            int hive = D.PathIndex("puppeteer");
            var r = new Rig("scrap", "scrap");
            for (int n = 2; n <= 4; n++) Assert.False(r.Sim.CardAvailable(0, D.Card(GameData.SpecialCardId(hive, n))));
            r.Sim.SetCard(0, GameData.SpecialCardId(hive, 1), true);
            for (int n = 2; n <= 4; n++) Assert.True(r.Sim.CardAvailable(0, D.Card(GameData.SpecialCardId(hive, n))));
        }

        [Fact]
        public void FirstPickOffersThreeSignatureMovesThenOnePathCardIsGuaranteed()
        {
            for (uint seed = 1; seed <= 60; seed++)
            {
                var r = new Rig("scrap", "scrap", training: false, seed: seed, roundsToWin: 9);
                for (int round = 1; round <= 4; round++)
                {
                    KillP2(r);
                    Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 600));
                    var cards = BuildRules.CheckOffer(r.Sim);
                    if (round == 1)
                    {
                        Assert.Equal(-1, r.P2.Path);
                        Assert.All(cards, id => Assert.Equal(0, (id - GameData.SpecialCardBase) % 4));
                    }
                    else Assert.Equal(r.P2.Path, D.Card(cards[0]).Path);
                    int pick = (int)((seed + (uint)round) % 3);
                    int card = cards[pick];
                    PickCard(r, pick);
                    Assert.True(r.Sim.HasCard(1, card));
                    if (round == 1) Assert.Equal(D.Card(card).Path, r.P2.Path);
                    Assert.Equal(round, r.P2.UpgradeCount);
                }
            }
        }

        [Fact]
        public void RandomSlotsDrawFromEveryPath()
        {
            // Over many seeds the two random slots must show cards from the fighter's own path and from other paths.
            bool own = false, other = false;
            for (uint seed = 1; seed <= 120 && !(own && other); seed++)
            {
                var r = new Rig("scrap", "scrap", training: false, seed: seed);
                r.SkipIntro();
                r.Sim.SetCard(1, GameData.SpecialCardId(1, 1), true);
                KillP2(r);
                Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 600));
                var cards = BuildRules.CheckOffer(r.Sim);
                for (int i = 1; i < 3; i++) { if (D.Card(cards[i]).Path == 1) own = true; else other = true; }
            }
            Assert.True(own, "random slots never offered the fighter's own path");
            Assert.True(other, "random slots never offered another path");
        }

        [Fact]
        public void StartingBuildsAreAppliedAndDoNotUseUpPicks()
        {
            var cfg = new MatchConfig
            {
                Robot0 = D.RobotIndex("scrap"), Robot1 = D.RobotIndex("scrap"), Seed = 3,
                Build1 = new[] { GameData.SpecialCardId(3, 1), GameData.SpecialCardId(3, 2), (int)Upgrade.EchoStrike }
            };
            var sim = new GameSim(D, cfg);
            Assert.Equal(-1, sim.S.F[0].Path);
            Assert.Equal(3, sim.S.F[1].Path);
            Assert.Equal(2, BuildRules.SpecialCount(sim.S.F[1]));
            Assert.True(sim.S.F[1].Has(Upgrade.EchoStrike));
            Assert.Equal(0, sim.S.F[1].UpgradeCount);
        }

        [Fact]
        public void BuildSurvivesRoundResets()
        {
            var r = new Rig("scrap", "scrap", training: false, roundsToWin: 9);
            r.SkipIntro();
            r.Sim.SetCard(0, GameData.SpecialCardId(2, 1), true);
            int sp = r.P1.SpMove(1), sup = r.Sim.SuperFor(0, false);
            KillP2(r);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 600));
            PickCard(r, 0);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.Fight, 600));
            Assert.Equal(sp, r.P1.SpMove(1));
            Assert.Equal(2, r.P1.Path);
            Assert.Equal(sup, r.Sim.SuperFor(0, false));
        }

        [Fact]
        public void BuiltScrappersAreDeterministic()
        {
            int scrap = D.RobotIndex("scrap");
            for (int path = 0; path < 6; path++)
            {
                int[] b0 = { GameData.SpecialCardId(path, 1) }, b1 = { GameData.SpecialCardId((path + 3) % 6, 1) };
                var a = AutoMatch.Run(D, scrap, scrap, Difficulty.Hard, Difficulty.Normal, (uint)(40 + path), build0: b0, build1: b1);
                var b = AutoMatch.Run(D, scrap, scrap, Difficulty.Hard, Difficulty.Normal, (uint)(40 + path), build0: b0, build1: b1);
                Assert.Null(a.SoftLock);
                Assert.Equal(a.Frames, b.Frames); Assert.Equal(a.Winner, b.Winner);
                Assert.Equal(a.Picks[0], b.Picks[0]); Assert.Equal(a.Picks[1], b.Picks[1]);
            }
        }
    }
}
