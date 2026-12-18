using System.Collections.Generic;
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
            Assert.Equal("Scrap", D.Moves[r.Sim.SuperFor(0, false)].Name);
            // Pressing Special with nothing installed does nothing.
            r.Place(-800, 800);
            r.Step(Rig.S); r.Step(0, 0, 3);
            Assert.Equal(-1, r.P1.Move);
        }

        /// <summary>A special of another path that goes in a different body slot than the given card.</summary>
        static int OtherSlotSpecial(int notPath, int notBody, int notBody2 = -1)
        {
            foreach (CardDef c in D.Cards)
                if (c.IsSpecial && c.Path != notPath && c.Body != notBody && c.Body != notBody2 && c.Requires < 0) return c.Id;
            return -1;
        }

        [Fact]
        public void FirstPartSetsTheGuaranteedTypeAndLaterPartsDoNotChangeIt()
        {
            for (int path = 0; path < 6; path++)
            {
                var r = new Rig("scrap", "scrap");
                CardDef core = D.Card(D.CoreCard(path));
                r.Sim.SetCard(0, core.Id, true);
                Assert.Equal(path, r.P1.Path);
                Assert.Equal(core.Move, r.P1.SpMove(1));
                Assert.Equal(core.Id, r.P1.Part(BodySlot.Chest));
                CardDef other = D.Card(OtherSlotSpecial(path, BodySlot.Chest));
                r.Sim.SetCard(0, other.Id, true);
                Assert.Equal(path, r.P1.Path);
                Assert.Equal(other.Move, r.P1.SpMove(2));
            }
        }

        static CardDef PartOf(int path, int body) { return D.Cards.First(c => c.IsSpecial && c.Path == path && c.Body == body); }

        static string SegName(Rig r, int seg) { int i = r.Sim.SuperSegment(0, seg); return i < 0 ? null : D.Moves[i].Name; }

        [Fact]
        public void SuperSegmentsComeFromTorsoArmsAndLegs()
        {
            var r = new Rig("scrap", "scrap");
            // Stock robot: its own basic start, middle and end.
            Assert.Equal("Scrap", SegName(r, 0)); Assert.Equal("Storm", SegName(r, 1)); Assert.Equal("Slam", SegName(r, 2));
            Assert.Equal(r.Sim.SuperSegment(0, 0), r.Sim.SuperFor(0, false));

            int grappler = D.PathIndex("grappler"), striker = D.PathIndex("striker"), trickster = D.PathIndex("trickster"), tank = D.PathIndex("tank");
            foreach (PathDef p in D.Paths) { Assert.True(p.Super >= 0 && p.SuperMid >= 0 && p.SuperEnd >= 0, p.Id + " is missing a super segment"); }
            // A head changes nothing.
            r.Sim.SetCard(0, PartOf(tank, BodySlot.Head).Id, true);
            Assert.Equal("Scrap", SegName(r, 0)); Assert.Equal("Storm", SegName(r, 1)); Assert.Equal("Slam", SegName(r, 2));
            // Torso = start, arms = middle, legs = end, each from that part's own type.
            r.Sim.SetCard(0, PartOf(grappler, BodySlot.Chest).Id, true);
            Assert.Equal(D.Paths[grappler].Super, r.Sim.SuperSegment(0, 0));
            Assert.Equal("Storm", SegName(r, 1));
            r.Sim.SetCard(0, PartOf(striker, BodySlot.Arms).Id, true);
            Assert.Equal(D.Paths[striker].SuperMid, r.Sim.SuperSegment(0, 1));
            r.Sim.SetCard(0, PartOf(trickster, BodySlot.Legs).Id, true);
            Assert.Equal(D.Paths[trickster].SuperEnd, r.Sim.SuperSegment(0, 2));
            Assert.Equal("Junkyard", SegName(r, 0)); Assert.Equal("Thunder", SegName(r, 1)); Assert.Equal("Rush", SegName(r, 2));
            // An upgrade part counts too, and removing a part brings the basic segment back.
            CardDef armsUpgrade = D.Cards.First(c => !c.IsSpecial && c.Body == BodySlot.Arms && c.Path != striker);
            r.Sim.SetCard(0, armsUpgrade.Id, true);
            Assert.Equal(D.Paths[armsUpgrade.Path].SuperMid, r.Sim.SuperSegment(0, 1));
            r.Sim.SetCard(0, armsUpgrade.Id, false);
            Assert.Equal("Storm", SegName(r, 1));
            // All 21 segment moves are distinct.
            var all = D.Paths.SelectMany(p => new[] { p.Super, p.SuperMid, p.SuperEnd }).Concat(new[] { D.Robots[D.RobotIndex("scrap")].Slots[(int)Slot.Super], D.Robots[D.RobotIndex("scrap")].SuperMid, D.Robots[D.RobotIndex("scrap")].SuperEnd }).ToList();
            Assert.Equal(21, all.Distinct().Count());
        }

        /// <summary>Builds P1 from a torso, arms and legs type (-1 = stock), fires the super and reports what happened.</summary>
        static (int damage, List<int> moves, int meterAfterStart) RunSuper(int torso, int arms, int legs, int dist, int p2Input = 0)
        {
            var r = new Rig("scrap", "scrap");
            r.Place(-dist / 2, dist / 2);
            if (torso >= 0) r.Sim.SetCard(0, PartOf(torso, BodySlot.Chest).Id, true);
            if (arms >= 0) r.Sim.SetCard(0, PartOf(arms, BodySlot.Arms).Id, true);
            if (legs >= 0) r.Sim.SetCard(0, PartOf(legs, BodySlot.Legs).Id, true);
            r.Sim.SetMeter(0, D.T.MeterMax);
            int hp = r.P2.Health;
            var moves = new List<int>();
            r.Step(Rig.L | Rig.M | Rig.H, p2Input);
            int meter = -1;
            for (int i = 0; i < 420; i++)
            {
                r.Step(0, p2Input);
                if (r.P1.Move >= 0 && (moves.Count == 0 || moves[moves.Count - 1] != r.P1.Move)) { moves.Add(r.P1.Move); if (meter < 0) meter = r.P1.Meter; }
            }
            return (hp - r.P2.Health, moves, meter);
        }

        [Fact]
        public void SuperChainsStartMiddleEndForEveryCombinationOfParts()
        {
            var seen = new HashSet<string>();
            for (int torso = -1; torso < 6; torso++)
                for (int arms = -1; arms < 6; arms++)
                    for (int legs = -1; legs < 6; legs++)
                    {
                        var res = RunSuper(torso, arms, legs, 800);
                        string label = "torso " + torso + " arms " + arms + " legs " + legs;
                        Assert.True(res.moves.Count == 3, label + ": performed " + res.moves.Count + " segments");
                        var rig = new Rig("scrap", "scrap");
                        int scrap = D.RobotIndex("scrap");
                        Assert.Equal(torso < 0 ? D.Robots[scrap].Slots[(int)Slot.Super] : D.Paths[torso].Super, res.moves[0]);
                        Assert.Equal(arms < 0 ? D.Robots[scrap].SuperMid : D.Paths[arms].SuperMid, res.moves[1]);
                        Assert.Equal(legs < 0 ? D.Robots[scrap].SuperEnd : D.Paths[legs].SuperEnd, res.moves[2]);
                        // Every segment has to land: the total is more than any two segments could do.
                        Assert.InRange(res.damage, 150, 520);
                        seen.Add(string.Join(",", res.moves));
                    }
            Assert.Equal(7 * 7 * 7, seen.Count);      // a different super for every combination of parts
        }

        [Fact]
        public void SuperCostsTheWholeMeterOnceAndSegmentsAreFree()
        {
            var res = RunSuper(D.PathIndex("striker"), D.PathIndex("tank"), D.PathIndex("trickster"), 800);
            Assert.Equal(3, res.moves.Count);
            Assert.InRange(res.meterAfterStart, 0, 80);
            foreach (int m in res.moves.Skip(1)) { Assert.Equal(0, D.Moves[m].MeterCost); Assert.Equal(0, D.Moves[m].SuperFreeze); }
            Assert.Equal(D.T.MeterMax, D.Moves[res.moves[0]].MeterCost);
        }

        [Fact]
        public void WhiffedSuperStopsAfterItsStart()
        {
            // From far away the start misses, so the middle and end never come out.
            for (int torso = -1; torso < 6; torso++)
            {
                if (torso == D.PathIndex("zoner")) continue;      // the zoner start is a full-screen lance
                var res = RunSuper(torso, 0, 0, 5200);
                Assert.Equal(0, res.damage);
                Assert.Single(res.moves);
            }
            // The zoner's lance connects from range and the attacker closes in for the rest.
            var far = RunSuper(D.PathIndex("zoner"), -1, -1, 3000);
            Assert.Equal(3, far.moves.Count);
            Assert.True(far.damage > 150, "zoner chain from range did " + far.damage);
        }

        [Fact]
        public void BlockedSuperStillRunsItsChainButDoesLittleDamage()
        {
            var open = RunSuper(-1, -1, -1, 800);
            var blocked = RunSuper(-1, -1, -1, 800, Rig.Rt);     // P2 faces left, so right is back
            Assert.True(blocked.moves.Count >= 2, "blocked chain stopped after " + blocked.moves.Count);
            Assert.True(blocked.damage < open.damage / 3, blocked.damage + " vs " + open.damage);
        }

        [Fact]
        public void EveryPathHasOnePartForEachBodySlot()
        {
            foreach (PathDef p in D.Paths)
            {
                var bodies = Enumerable.Range(1, 4).Select(n => D.Card(GameData.SpecialCardId(p.Index, n)).Body).OrderBy(x => x).ToArray();
                Assert.Equal(new[] { BodySlot.Head, BodySlot.Arms, BodySlot.Chest, BodySlot.Legs }, bodies);
            }
            foreach (CardDef c in D.Cards) Assert.InRange(c.Body, 0, BodySlot.Count - 1);
            for (int b = 0; b < BodySlot.Count; b++) Assert.True(D.Cards.Count(c => c.Body == b) >= 6, "few parts for " + BodySlot.Names[b]);
            // The chest is always taken by the first pick (a core), so no upgrade may live there.
            Assert.DoesNotContain(D.Cards, c => !c.IsSpecial && c.Body == BodySlot.Chest);
        }

        [Fact]
        public void SpecialsFillSlotsInPickOrderOnePartPerBodySlot()
        {
            var r = new Rig("scrap", "scrap");
            // One special part per body slot, each from a different path.
            var cards = new int[4];
            for (int b = 0; b < 4; b++) cards[b] = D.Cards.First(c => c.IsSpecial && c.Body == b && c.Requires < 0 && c.Path == (b + 1) % 6).Id;
            for (int i = 0; i < 4; i++)
            {
                Assert.True(r.Sim.CardAvailable(0, D.Card(cards[i])));
                r.Sim.SetCard(0, cards[i], true);
                Assert.Equal(D.Card(cards[i]).Move, r.P1.SpMove(i + 1));
                Assert.Equal(cards[i], r.P1.Part(i));
                Assert.False(r.Sim.CardAvailable(0, D.Card(cards[i])));
            }
            Assert.Equal(4, r.P1.PartCount);
            // Every body slot is taken, so nothing is available any more.
            Assert.DoesNotContain(D.Cards, c => r.Sim.CardAvailable(0, c));
            // Removing a part frees its body slot and its special slot.
            r.Sim.SetCard(0, cards[1], false);
            Assert.False(r.P1.Unlocked(2));
            Assert.Equal(-1, r.P1.Part(1));
            int arms = D.Cards.First(c => c.IsSpecial && c.Body == BodySlot.Arms && c.Id != cards[1] && c.Requires < 0).Id;
            r.Sim.SetCard(0, arms, true);
            Assert.Equal(D.Card(arms).Move, r.P1.SpMove(2));
        }

        [Fact]
        public void InstallingIntoAnOccupiedBodySlotReplacesThePart()
        {
            var r = new Rig("scrap", "scrap");
            CardDef a = D.Cards.First(c => c.IsSpecial && c.Body == BodySlot.Arms && c.Requires < 0);
            CardDef b = D.Cards.First(c => !c.IsSpecial && c.Body == BodySlot.Arms);
            r.Sim.SetCard(0, a.Id, true);
            Assert.False(r.Sim.CardAvailable(0, b));          // never offered: the arms are taken
            r.Sim.SetCard(0, b.Id, true);                     // the training editor may still swap it
            Assert.Equal(b.Id, r.P1.Part(BodySlot.Arms));
            Assert.False(r.Sim.HasCard(0, a.Id));
            Assert.True(r.P1.Has(b.Upgrade));
            Assert.Equal(0, BuildRules.SpecialCount(r.P1));
            Assert.Equal(1, r.P1.PartCount);
        }

        [Fact]
        public void PartsAddTheirPathStats()
        {
            int grappler = D.PathIndex("grappler"), trickster = D.PathIndex("trickster");
            var r = new Rig("scrap", "scrap");
            for (int s = 0; s < Stat.Count; s++) Assert.Equal(0, r.P1.StatValue(s));
            for (int n = 1; n <= 4; n++) r.Sim.SetCard(0, GameData.SpecialCardId(grappler, n), true);
            for (int s = 0; s < Stat.Count; s++) Assert.Equal(4 * D.Paths[grappler].Stats[s], r.P1.StatValue(s));
            Assert.True(r.P1.StPower > 0 && r.P1.StSpeed < 0 && r.P1.StWeight > 0);
            // Full grappler with a trickster head: not as slow.
            int slow = r.P1.StSpeed;
            CardDef head = D.Cards.First(c => c.Path == trickster && c.Body == BodySlot.Head && c.IsSpecial);
            r.Sim.SetCard(0, head.Id, true);
            Assert.Equal(3 * D.Paths[grappler].Stats[Stat.Speed] + D.Paths[trickster].Stats[Stat.Speed], r.P1.StSpeed);
            Assert.True(r.P1.StSpeed > slow);
            Assert.Equal(grappler, r.P1.Path);
            // Stats survive a round reset and go away with the parts.
            r.Sim.SetCard(0, head.Id, false);
            Assert.Equal(3 * D.Paths[grappler].Stats[Stat.Speed], r.P1.StSpeed);
        }

        static int WalkDistance(int path, int frames)
        {
            var r = new Rig("scrap", "scrap");
            r.Place(-3000, 3000);
            if (path >= 0) for (int n = 1; n <= 4; n++) r.Sim.SetCard(0, GameData.SpecialCardId(path, n), true);
            int x = r.P1.X;
            r.Step(Rig.Rt, 0, frames);
            return r.P1.X - x;
        }

        [Fact]
        public void SpeedStatChangesWalkSpeed()
        {
            int stock = WalkDistance(-1, 30), heavy = WalkDistance(D.PathIndex("grappler"), 30), light = WalkDistance(D.PathIndex("trickster"), 30);
            Assert.True(heavy < stock && stock < light, heavy + " < " + stock + " < " + light);
            // Roughly the advertised 20% slower and 28% faster.
            Assert.InRange(heavy * 100 / stock, 76, 84);
            Assert.InRange(light * 100 / stock, 124, 132);
        }

        static int JabDamage(int atkPath, int vicPath)
        {
            var r = new Rig("scrap", "scrap");
            if (atkPath >= 0) for (int n = 1; n <= 4; n++) r.Sim.SetCard(0, GameData.SpecialCardId(atkPath, n), true);
            if (vicPath >= 0) for (int n = 1; n <= 4; n++) r.Sim.SetCard(1, GameData.SpecialCardId(vicPath, n), true);
            r.Place(-350, 350);
            int hp = r.P2.Health;
            r.Step(Rig.H);
            r.Until(() => r.P2.Health < hp, 60);
            return hp - r.P2.Health;
        }

        [Fact]
        public void PowerAndArmorStatsChangeDamage()
        {
            int stock = JabDamage(-1, -1);
            Assert.True(stock > 0);
            int strong = JabDamage(D.PathIndex("grappler"), -1), armored = JabDamage(-1, D.PathIndex("tank")), fragile = JabDamage(-1, D.PathIndex("trickster"));
            Assert.True(strong > stock, strong + " > " + stock);
            Assert.True(armored < stock, armored + " < " + stock);
            Assert.True(fragile > stock, fragile + " > " + stock);
        }

        [Fact]
        public void WeightStatChangesPushback()
        {
            System.Func<int, int> shove = path =>
            {
                var r = new Rig("scrap", "scrap");
                if (path >= 0) for (int n = 1; n <= 4; n++) r.Sim.SetCard(1, GameData.SpecialCardId(path, n), true);
                r.Place(-350, 350);
                int hp = r.P2.Health;
                r.Step(Rig.H);
                r.Until(() => r.P2.Health < hp, 60);
                r.Step(0, 0, 40);
                return r.P2.X;
            };
            int stock = shove(-1), heavy = shove(D.PathIndex("tank")), light = shove(D.PathIndex("trickster"));
            Assert.True(heavy < stock && stock < light, heavy + " < " + stock + " < " + light);
        }

        [Fact]
        public void OffersOnlyHoldPartsForEmptyBodySlots()
        {
            for (uint seed = 1; seed <= 80; seed++)
            {
                var r = new Rig("scrap", "scrap", training: false, seed: seed, roundsToWin: 9);
                for (int round = 1; round <= 4; round++)
                {
                    KillP2(r);
                    Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 600));
                    var cards = BuildRules.CheckOffer(r.Sim);
                    foreach (int id in cards) Assert.Equal(-1, r.P2.Part(D.Card(id).Body));
                    PickCard(r, (int)((seed * 7 + (uint)round) % 3));
                    Assert.Equal(round, r.P2.PartCount);
                }
                // Four parts, four body slots: the build is complete.
                Assert.Equal(4, r.P2.PartCount);
            }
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
                        Assert.All(cards, id => Assert.Equal(id, D.CoreCard(D.Card(id).Path)));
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
        public void PickingACoreOnlyChangesTheTorso()
        {
            var r = new Rig("scrap", "scrap", training: false, seed: 5);
            KillP2(r);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 600));
            int core = r.St.M.Offer(0);
            PickCard(r, 0);
            Assert.Equal(core, r.P2.Part(BodySlot.Chest));
            Assert.Equal(-1, r.P2.Part(BodySlot.Head));
            Assert.Equal(-1, r.P2.Part(BodySlot.Arms));
            Assert.Equal(-1, r.P2.Part(BodySlot.Legs));
            Assert.Equal(D.Card(core).Path, r.P2.Path);
            foreach (PathDef p in D.Paths) Assert.True(D.CoreCard(p.Index) >= 0, p.Id + " has no core");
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
            r.Sim.SetCard(0, D.CoreCard(2), true);
            r.Sim.SetCard(0, PartOf(1, BodySlot.Arms).Id, true);
            int sp = r.P1.SpMove(1), sup = r.Sim.SuperFor(0, false), midSeg = r.Sim.SuperSegment(0, 1);
            Assert.Equal(D.Paths[2].Super, sup); Assert.Equal(D.Paths[1].SuperMid, midSeg);
            KillP2(r);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 600));
            PickCard(r, 0);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.Fight, 600));
            Assert.Equal(sp, r.P1.SpMove(1));
            Assert.Equal(2, r.P1.Path);
            Assert.Equal(sup, r.Sim.SuperFor(0, false));
            Assert.Equal(midSeg, r.Sim.SuperSegment(0, 1));
        }

        [Fact]
        public void BuiltScrappersAreDeterministic()
        {
            int scrap = D.RobotIndex("scrap");
            for (int path = 0; path < 6; path++)
            {
                int[] b0 = { D.CoreCard(path) }, b1 = { D.CoreCard((path + 3) % 6) };
                var a = AutoMatch.Run(D, scrap, scrap, Difficulty.Expert, Difficulty.Hard, (uint)(40 + path), build0: b0, build1: b1);
                var b = AutoMatch.Run(D, scrap, scrap, Difficulty.Expert, Difficulty.Hard, (uint)(40 + path), build0: b0, build1: b1);
                Assert.Null(a.SoftLock);
                Assert.Equal(a.Frames, b.Frames); Assert.Equal(a.Winner, b.Winner);
                Assert.Equal(a.Picks[0], b.Picks[0]); Assert.Equal(a.Picks[1], b.Picks[1]);
            }
        }
    }
}
