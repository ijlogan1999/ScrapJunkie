using System;
using ScrapCircuit.Sim;
using Xunit;

namespace ScrapCircuit.Tests
{
    /// <summary>Pins the playtest rules: a light that connects always leads to medium and heavy, and Down + Heavy launches.</summary>
    public class ComboFeelTests
    {
        const int L = Rig.L, M = Rig.M, H = Rig.H, D = Rig.D, U = Rig.U;

        static bool Press(Rig r, int btn, int hold = 0)
        {
            int before = r.Count(EventType.Hit);
            r.Step(btn);
            r.Until(() => r.Count(EventType.Hit) > before, 40, hold);
            bool hit = r.Count(EventType.Hit) > before;
            r.Step(hold, 0, 2);
            return hit;
        }

        [Theory]
        [InlineData(0, 0, 0)]
        [InlineData(D, D, D)]
        [InlineData(0, 0, D)]
        public void LightMediumHeavyConnectsWheneverTheLightDoes(int d1, int d2, int d3)
        {
            for (int dist = 760; dist <= 1700; dist += 20)
            {
                var r = new Rig("scrap", "scrap").Place(0, dist);
                if (!Press(r, d1 | L, d1)) continue;
                Assert.True(Press(r, d2 | M, d2), "medium dropped at " + dist);
                Assert.True(Press(r, d3 | H, d3), "heavy dropped at " + dist);
                Assert.Equal(3, r.P2.ComboHits);
            }
        }

        [Fact]
        public void DownHeavyLaunchesWithoutAnyUpgrade()
        {
            var r = new Rig("scrap", "scrap").Place(0, 800);
            Assert.True(Press(r, D | H, D));
            Assert.Equal(FState.AirHit, r.P2.State);
        }

        [Fact]
        public void LauncherJumpCancelsIntoAnAirCombo()
        {
            foreach (int dist in new[] { 760, 1000, 1300 })
            {
                var r = new Rig("scrap", "scrap").Place(0, dist);
                Assert.True(Press(r, L)); Assert.True(Press(r, M));
                int before = r.Count(EventType.Hit);
                r.Step(D | H); r.Until(() => r.Count(EventType.Hit) > before, 40, D);
                Assert.True(r.Until(() => r.P1.State == FState.Air, 20, U), "launcher should cancel into a jump");
                r.Step(0, 0, 3);
                Assert.True(Press(r, L), "air light at " + dist);
                Assert.True(Press(r, M), "air medium at " + dist);
                Assert.True(Press(r, H), "air heavy at " + dist);
                Assert.Equal(6, r.P2.ComboHits);
            }
        }

        [Fact]
        public void NoJumpCancelWhenTheLauncherIsBlockedOrWhiffs()
        {
            var r = new Rig("scrap", "scrap").Place(0, 3000);
            r.Step(D | H); r.Step(U, 0, 12);
            Assert.Equal(FState.Attack, r.P1.State);
        }
    }
}
