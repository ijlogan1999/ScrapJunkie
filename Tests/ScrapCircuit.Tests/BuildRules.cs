using System.Collections.Generic;
using System.Linq;
using ScrapCircuit.Sim;
using Xunit;

namespace ScrapCircuit.Tests
{
    /// <summary>Shared checks for the path-based card rules.</summary>
    public static class BuildRules
    {
        public static int SpecialCount(FighterState f) { int n = 0; for (int i = 1; i <= 4; i++) if (f.Unlocked(i)) n++; return n; }

        public static void UnlockAll(GameSim sim, int p) { for (int n = 2; n <= 4; n++) sim.SetUnlock(p, n, true); }

        /// <summary>Checks the current CardPick offer against the rules and returns the offered card ids.</summary>
        public static List<int> CheckOffer(GameSim sim)
        {
            var m = sim.S.M;
            int p = m.Picker;
            FighterState f = sim.S.F[p];
            var cards = Enumerable.Range(0, m.OfferCount).Select(m.Offer).ToList();
            Assert.Equal(3, cards.Count);
            Assert.Equal(3, cards.Distinct().Count());
            foreach (int id in cards)
            {
                CardDef c = sim.Data.Card(id);
                Assert.NotNull(c);
                Assert.True(sim.CardAvailable(p, c), "offered an unavailable card " + id);
                Assert.False(sim.HasCard(p, id));
            }
            if (f.Path < 0 && SpecialCount(f) < 4)
            {
                // First part of a build: three cores (chest parts) from three different paths.
                foreach (int id in cards) { Assert.True(GameData.IsSpecialCard(id)); Assert.Equal(BodySlot.Chest, sim.Data.Card(id).Body); }
                Assert.Equal(3, cards.Select(id => sim.Data.Card(id).Path).Distinct().Count());
            }
            else
            {
                bool pathHasCards = sim.Data.Cards.Any(c => c.Path == f.Path && sim.CardAvailable(p, c));
                if (pathHasCards) Assert.Equal(f.Path, sim.Data.Card(cards[0]).Path);
            }
            return cards;
        }
    }
}
