using System;
using System.Linq;
using ScrapCircuit.Sim;
using Xunit;

namespace ScrapCircuit.Tests
{
    /// <summary>Every body part grants a command normal: arms forward+H, legs forward+M, head back+H, torso back+M.</summary>
    public class PartMoveTests
    {
        const int L = Rig.L, M = Rig.M, H = Rig.H, Fwd = Rig.Rt, Back = Rig.Lf;
        static GameData D { get { return Rig.Data; } }

        static CardDef Part(int path, int body)
        {
            return D.Cards.First(c => c.Path == path && c.Body == body && c.IsSpecial);
        }

        static int Input(int body)
        {
            return body == BodySlot.Arms ? Fwd | H : body == BodySlot.Legs ? Fwd | M : body == BodySlot.Head ? Back | H : Back | M;
        }

        [Fact]
        public void BaseRobotAndEveryTypeHaveAMoveForEachBodySlot()
        {
            RobotDef scrap = D.Robots[D.RobotIndex("scrap")];
            for (int b = 0; b < 4; b++)
            {
                Assert.True(scrap.PartMoves[b] >= 0, "scrap " + GameData.PartMoveKeys[b]);
                foreach (PathDef p in D.Paths)
                {
                    Assert.True(p.PartMoves[b] >= 0, p.Id + " " + GameData.PartMoveKeys[b]);
                    Assert.NotEqual(D.Moves[scrap.PartMoves[b]].Name, D.Moves[p.PartMoves[b]].Name);
                }
            }
            // 28 moves, all with different names.
            var names = D.Paths.SelectMany(p => p.PartMoves).Concat(scrap.PartMoves).Select(i => D.Moves[i].Name).ToList();
            Assert.Equal(28, names.Distinct().Count());
        }

        [Fact]
        public void StockPartsUseTheBaseMovesOnTheirInputs()
        {
            for (int b = 0; b < 4; b++)
            {
                var r = new Rig("scrap", "scrap").Place(0, 3000);
                r.Step(Input(b));
                Assert.Equal(GameData.PartMoveKeys[b], r.MoveName(0));
                Assert.Equal("scrap." + GameData.PartMoveKeys[b], r.Move(0).Id);
            }
        }

        [Fact]
        public void FittingAPartSwapsOnlyThatSlotsMove()
        {
            foreach (PathDef p in D.Paths)
                for (int b = 0; b < 4; b++)
                {
                    var r = new Rig("scrap", "scrap").Place(0, 3000);
                    r.Sim.SetCard(0, Part(p.Index, b).Id, true);
                    for (int other = 0; other < 4; other++)
                    {
                        int want = other == b ? p.PartMoves[b] : D.Robots[r.P1.Robot].PartMoves[other];
                        Assert.Equal(want, r.Sim.PartMove(0, other));
                    }
                    r.Step(Input(b));
                    Assert.Equal(p.PartMoves[b], r.P1.Move);
                }
        }

        [Fact]
        public void UpgradePartsGrantTheirTypesMoveToo()
        {
            foreach (CardDef c in D.Cards.Where(c => !c.IsSpecial && c.Path >= 0))
            {
                var r = new Rig("scrap", "scrap");
                r.Sim.SetCard(0, c.Id, true);
                Assert.Equal(D.Paths[c.Path].PartMoves[c.Body], r.Sim.PartMove(0, c.Body));
            }
        }

        [Fact]
        public void EveryPartMoveCanHitAStandingOpponent()
        {
            RobotDef scrap = D.Robots[D.RobotIndex("scrap")];
            for (int b = 0; b < 4; b++)
                for (int pi = -1; pi < D.Paths.Count; pi++)
                {
                    bool hit = false;
                    for (int dist = 800; dist <= 2000 && !hit; dist += 300)
                    {
                        var r = new Rig("scrap", "scrap").Place(0, dist);
                        if (pi >= 0) r.Sim.SetCard(0, Part(pi, b).Id, true);
                        r.Step(Input(b));
                        hit = r.Until(() => r.Saw(EventType.Hit), 60);
                    }
                    Assert.True(hit, (pi < 0 ? "scrap" : D.Paths[pi].Id) + " " + GameData.PartMoveKeys[b] + " never hits");
                }
        }

        [Fact]
        public void GrapplerArmsShootAGrappleThatDragsTheOpponentIn()
        {
            int grappler = D.Paths.First(p => p.Id == "grappler").Index;
            var r = new Rig("scrap", "scrap").Place(0, 2600);
            r.Sim.SetCard(0, Part(grappler, BodySlot.Arms).Id, true);
            r.Step(Fwd | H);
            Assert.True(r.Until(() => r.Saw(EventType.Hit), 40), "grapple shot should reach across the screen");
            r.Until(() => r.P1.State == FState.Idle, 80);
            Assert.True(Math.Abs(r.P2.X - r.P1.X) < 1100, "opponent should be dragged close, gap " + Math.Abs(r.P2.X - r.P1.X));
        }

        [Fact]
        public void StrikerArmsLaunch()
        {
            int striker = D.Paths.First(p => p.Id == "striker").Index;
            var r = new Rig("scrap", "scrap").Place(0, 900);
            r.Sim.SetCard(0, Part(striker, BodySlot.Arms).Id, true);
            r.Step(Fwd | H);
            Assert.True(r.Until(() => r.Saw(EventType.Hit), 40));
            Assert.Equal(FState.AirHit, r.P2.State);
        }

        [Fact]
        public void HeavyChainsIntoTheArmsMove()
        {
            var r = new Rig("scrap", "scrap").Place(0, 900);
            foreach (int b in new[] { L, M, H, Fwd | H })
            {
                int before = r.Count(EventType.Hit);
                r.Step(b);
                Assert.True(r.Until(() => r.Count(EventType.Hit) > before, 40), "dropped at hit " + (before + 1));
                r.Step(0, 0, 2);
            }
            Assert.Equal(4, r.P2.ComboHits);
        }

        [Fact]
        public void PlainNormalsStillComeOutWithNoDirection()
        {
            var r = new Rig("scrap", "scrap").Place(0, 3000);
            r.Step(H);
            Assert.Equal("5H", r.MoveName(0));
            var c = new Rig("scrap", "scrap").Place(0, 3000);
            c.Step(Rig.D | Fwd | H);
            Assert.Equal("2H", c.MoveName(0));
        }
    }
}
