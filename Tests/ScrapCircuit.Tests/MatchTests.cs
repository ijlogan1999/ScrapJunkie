using System;
using System.Collections.Generic;
using System.Linq;
using ScrapCircuit.Sim;
using Xunit;
using static ScrapCircuit.Tests.Rig;

namespace ScrapCircuit.Tests
{
    public class MatchFlowTests
    {
        /// <summary>P1 jabs a 1-health P2 to end the round.</summary>
        static void KillP2(Rig r)
        {
            r.SkipIntro();
            r.Place(0, 900);
            r.P2.Health = 1;
            r.Step(L);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.KO, 30));
        }

        static void CheckOffer(Rig r, int picker)
        {
            var m = r.St.M;
            var f = r.St.F[picker];
            var robot = Rig.Data.Robots[f.Robot];
            var cards = Enumerable.Range(0, m.OfferCount).Select(m.Offer).ToList();
            Assert.Equal(cards.Count, cards.Distinct().Count());
            bool hasLocked = Enumerable.Range(2, 3).Any(n => robot.HasSpecial(n) && !f.Unlocked(n));
            Assert.Equal(hasLocked ? 1 : 0, cards.Count(c => c >= GameSim.UnlockCardBase));
            foreach (int c in cards)
            {
                if (c >= GameSim.UnlockCardBase) { Assert.True(robot.HasSpecial(c - 100)); Assert.False(f.Unlocked(c - 100)); }
                else { Assert.InRange(c, 0, 14); Assert.False(f.Has((Upgrade)c)); }
            }
            Assert.Equal(3, m.OfferCount);
        }

        [Fact]
        public void RoundIntroThenFight()
        {
            var r = new Rig(training: false);
            Assert.Equal(Phase.Intro, r.St.M.Phase);
            r.Step(L, L, 10);
            Assert.Null(r.MoveName(0));
            r.SkipIntro();
            Assert.True(r.Saw(EventType.RoundStart)); Assert.True(r.Saw(EventType.Fight));
            Assert.Equal(-1500, r.P1.X); Assert.Equal(1500, r.P2.X);
            Assert.Equal(99 * 60, r.St.M.RoundTimer);
        }

        [Fact]
        public void KoLeadsToSlowMoRoundEndAndLoserCardPick()
        {
            var r = new Rig(training: false);
            KillP2(r);
            Assert.True(r.Saw(EventType.KO));
            Assert.Equal(0, r.St.M.RoundWinner);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.RoundEnd, 400));
            Assert.Equal(1, r.P1.Wins); Assert.Equal(0, r.P2.Wins);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 400));
            Assert.Equal(1, r.St.M.Picker);
            CheckOffer(r, 1);
            Assert.Equal(1, r.St.M.Cursor);
            r.Step(0, 0, 30);
            r.Step(0, Rt); r.Step();
            Assert.Equal(2, r.St.M.Cursor);
            r.Step(0, Rt); r.Step();
            Assert.Equal(2, r.St.M.Cursor);
            r.Step(0, Lf); r.Step(); r.Step(0, Lf); r.Step();
            Assert.Equal(0, r.St.M.Cursor);
            int card = r.St.M.Offer(0);
            r.Step(L); r.Step();                 // the winner cannot pick
            Assert.Equal(Phase.CardPick, r.St.M.Phase);
            r.Step(0, L);
            Assert.Equal(Phase.Intro, r.St.M.Phase);
            Assert.Equal(2, r.St.M.Round);
            Assert.Equal(1, r.P2.UpgradeCount); Assert.Equal(0, r.P1.UpgradeCount);
            Assert.True(card >= 100 ? r.P2.Unlocked(card - 100) : r.P2.Has((Upgrade)card));
            var ev = r.Log.Last(e => e.Type == EventType.CardPicked);
            Assert.Equal(card, ev.A); Assert.Equal(1, ev.Player);
            Assert.Equal(1000, r.P2.Health); Assert.Equal(0, r.ActorCount(ActorKind.Projectile));
        }

        [Fact]
        public void OfferRulesHoldAcrossSeedsAndOwnedUpgrades()
        {
            for (uint seed = 1; seed <= 150; seed++)
            {
                var r = new Rig(training: false, seed: seed);
                r.SkipIntro();
                // Give the future loser a pseudo-random set of owned upgrades and unlocks.
                uint owned = seed * 2654435761u % (1u << 15);
                if (Fx.PopCount((int)owned) > 12) owned &= 0xFFF;
                r.P2.Upgrades = owned;
                if (seed % 3 == 0) r.P2.Unlocks |= 1 << 2;
                if (seed % 5 == 0) r.P2.Unlocks |= (1 << 3) | (1 << 4);
                if (seed % 15 == 0) r.P2.Unlocks |= 1 << 2;
                KillP2(r);
                Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 600));
                CheckOffer(r, 1);
            }
        }

        [Fact]
        public void CardTimerAutoPicksAfterFifteenSeconds()
        {
            var r = new Rig(training: false);
            KillP2(r);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 600));
            int card = r.St.M.Offer(r.St.M.Cursor);
            r.Step(0, 0, 899);
            Assert.Equal(Phase.CardPick, r.St.M.Phase);
            r.Step();
            Assert.Equal(Phase.Intro, r.St.M.Phase);
            Assert.Equal(1, r.Log.Last(e => e.Type == EventType.CardPicked).B);
            Assert.True(card >= 100 ? r.P2.Unlocked(card - 100) : r.P2.Has((Upgrade)card));
        }

        [Fact]
        public void AtMostFourUpgradesPerPlayer()
        {
            var r = new Rig(training: false, roundsToWin: 9);
            for (int round = 1; round <= 6; round++)
            {
                KillP2(r);
                Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick || r.St.M.Phase == Phase.Intro, 600));
                if (round <= 4)
                {
                    Assert.Equal(Phase.CardPick, r.St.M.Phase);
                    r.Step(0, 0, 25); r.Step(0, L);
                    Assert.Equal(round, r.P2.UpgradeCount);
                }
                else Assert.Equal(Phase.Intro, r.St.M.Phase);
            }
            Assert.Equal(4, r.P2.UpgradeCount);
            Assert.Equal(4, Fx.PopCount((int)r.P2.Upgrades) + Fx.PopCount(r.P2.Unlocks) - 1);
        }

        [Fact]
        public void UpgradesPersistAndStackForTheWholeMatch()
        {
            var r = new Rig(training: false);
            KillP2(r);
            r.Until(() => r.St.M.Phase == Phase.CardPick, 600);
            r.Step(0, 0, 25); r.Step(0, L);
            uint up1 = r.P2.Upgrades; int un1 = r.P2.Unlocks;
            KillP2(r);
            r.Until(() => r.St.M.Phase == Phase.CardPick, 600);
            r.Step(0, 0, 25); r.Step(0, L);
            Assert.Equal(up1, r.P2.Upgrades & up1); Assert.Equal(un1, r.P2.Unlocks & un1);
            Assert.Equal(2, r.P2.UpgradeCount);
        }

        [Fact]
        public void FirstToFiveWinsTheMatch()
        {
            var r = new Rig(training: false);
            for (int i = 0; i < 5; i++)
            {
                KillP2(r);
                r.Until(() => r.St.M.Phase == Phase.CardPick || r.St.M.Phase == Phase.MatchEnd, 600);
                if (r.St.M.Phase == Phase.CardPick) { r.Step(0, 0, 25); r.Step(0, L); }
            }
            Assert.Equal(Phase.MatchEnd, r.St.M.Phase);
            Assert.Equal(0, r.St.M.MatchWinner); Assert.Equal(5, r.P1.Wins);
            Assert.True(r.Saw(EventType.MatchEnd));
            ulong sum = r.St.Checksum();
            r.Step(L, L, 30);
            Assert.Equal(Phase.MatchEnd, r.St.M.Phase);
            Assert.Equal(5, r.P1.Wins);
            Assert.NotEqual(0UL, sum);
        }

        [Fact]
        public void TimeUpGoesToHigherHealthAndDrawGivesBothAPip()
        {
            var r = new Rig(training: false, roundSeconds: 1);
            r.SkipIntro();
            r.P1.Health = 500;
            r.Step(0, 0, 60);
            Assert.True(r.Saw(EventType.TimeUp));
            Assert.Equal(1, r.St.M.RoundWinner); Assert.Equal(1, r.P2.Wins);

            var d = new Rig(training: false, roundSeconds: 1);
            d.SkipIntro();
            d.Step(0, 0, 60);
            Assert.Equal(2, d.St.M.RoundWinner);
            Assert.Equal(1, d.P1.Wins); Assert.Equal(1, d.P2.Wins);
            Assert.True(d.Until(() => d.St.M.Phase == Phase.Intro, 300));   // no card pick on a draw
            Assert.Equal(0, d.P1.UpgradeCount + d.P2.UpgradeCount);
        }

        [Fact]
        public void DoubleKoAtMatchPointPlaysADecider()
        {
            var r = new Rig(training: false);
            r.SkipIntro();
            r.P1.Wins = 4; r.P2.Wins = 4;
            r.Place(0, 900); r.P1.Health = 1; r.P2.Health = 1;
            r.Step(L, L);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.Intro, 600));
            Assert.Equal(4, r.P1.Wins); Assert.Equal(4, r.P2.Wins);
            Assert.Equal(-1, r.St.M.MatchWinner);
        }

        [Fact]
        public void MeterCarriesBetweenRoundsButHealthResets()
        {
            var r = new Rig(training: false);
            r.SkipIntro(); r.Place(0, 900);
            r.Step(M); r.Step(0, 0, 40);
            int meter = r.P1.Meter;
            Assert.True(meter > 0);
            KillP2(r);
            r.Until(() => r.St.M.Phase == Phase.CardPick, 600);
            r.Step(0, 0, 25); r.Step(0, L);
            Assert.True(r.P1.Meter >= meter);
            Assert.Equal(1000, r.P1.Health); Assert.Equal(1000, r.P2.Health);
        }
    }

    public class TrainingTests
    {
        [Fact]
        public void DummyModes()
        {
            var r = new Rig().Place(0, 900);
            r.Sim.Training.Dummy = DummyMode.Crouch;
            r.Step(0, U, 5);
            Assert.True(r.P2.Crouching);
            r.Sim.Training.Dummy = DummyMode.Jump;
            r.Step(0, 0, 10);
            Assert.True(r.P2.Y > 0);
            r.Sim.Training.Dummy = DummyMode.Stand;
            r.Step(0, L | M, 80);
            Assert.Equal(FState.Idle, r.P2.State);
        }

        [Fact]
        public void BlockAllBlocksHighAndLowAutomatically()
        {
            var r = new Rig("mixtest", "volt").Place(0, 900);
            r.Sim.Training.Dummy = DummyMode.BlockAll;
            r.Step(M); r.Step(0, 0, 40);          // overhead
            r.Step(D | M); r.Step(D, 0, 40);      // sliding low
            r.Step(L); r.Step(0, 0, 30);
            Assert.Equal(1000, r.P2.Health);
            Assert.Equal(3, r.Count(EventType.Block));
        }

        [Fact]
        public void BlockAfterFirstHitLetsOneHitThroughThenGuards()
        {
            var r = new Rig().Place(0, 900);
            r.Sim.Training.Dummy = DummyMode.BlockAfterFirstHit;
            r.Step(L);
            r.Until(() => r.P1.State == FState.Idle, 60);
            r.Until(() => r.P2.State == FState.Idle, 60);
            r.Step(M); r.Step(0, 0, 30);
            Assert.Equal(1, r.Count(EventType.Hit)); Assert.Equal(1, r.Count(EventType.Block));
        }

        [Fact]
        public void InfiniteHealthRefillsAfterCombosAndNeverKOs()
        {
            var r = new Rig().Place(0, 900);
            r.Sim.Training.InfiniteHealth = true;
            r.P2.Health = 20;
            r.Step(H); r.Step(0, 0, 20);
            Assert.Equal(1, r.P2.Health);
            Assert.Equal(Phase.Fight, r.St.M.Phase);
            r.Step(0, 0, 60);
            Assert.Equal(1000, r.P2.Health);
        }

        [Fact]
        public void InfiniteMeterAndPositionReset()
        {
            var r = new Rig().Place(3000, 5000);
            r.Sim.Training.InfiniteMeter = true;
            r.Step();
            Assert.Equal(1000, r.P1.Meter);
            r.Step(L | M | H); r.Step(0, 0, 150);
            Assert.Equal(1000, r.P1.Meter);
            r.Sim.ResetPositions();
            Assert.Equal(-1500, r.P1.X); Assert.Equal(1500, r.P2.X);
            r.Sim.ResetPositions(1);
            Assert.True(r.P1.X < -6000 && r.P2.X < -4000);
            r.Sim.ResetPositions(2);
            Assert.True(r.P2.X > 6000);
        }

        [Fact]
        public void UpgradesAndUnlocksCanBeToggledAtRuntime()
        {
            var r = new Rig();
            for (int u = 0; u < (int)Upgrade.Count; u++)
            {
                r.Sim.SetUpgrade(0, (Upgrade)u, true); Assert.True(r.P1.Has((Upgrade)u));
                r.Sim.SetUpgrade(0, (Upgrade)u, false); Assert.False(r.P1.Has((Upgrade)u));
            }
            for (int n = 2; n <= 4; n++)
            {
                r.Sim.SetUnlock(1, n, true); Assert.True(r.P2.Unlocked(n));
                r.Sim.SetUnlock(1, n, false); Assert.False(r.P2.Unlocked(n));
            }
            Assert.True(r.P1.Unlocked(1));
        }

        [Fact]
        public void HitboxQueriesForTheTrainingDisplay()
        {
            var r = new Rig().Place(0, 900);
            var buf = new Rect[8];
            r.Step(L); r.Step(0, 0, 3);
            Assert.Equal(0, r.Sim.ActiveHitboxes(0, buf));
            r.Step();
            Assert.Equal(1, r.Sim.ActiveHitboxes(0, buf));
            Assert.Equal(250, buf[0].X0); Assert.Equal(1000, buf[0].X1);
            Assert.Equal(1900, r.Sim.Hurtbox(1).Y1);
        }
    }

    public class DeterminismTests
    {
        sealed class Lcg
        {
            ulong s;
            public Lcg(ulong seed) { s = seed; }
            public int Next(int n) { s = s * 6364136223846793005UL + 1442695040888963407UL; return (int)((s >> 33) % (ulong)n); }
        }

        /// <summary>Pseudo-random but realistic inputs: directions held for a while, buttons mashed in chords.</summary>
        static int[] RandomInputs(ulong seed, int frames)
        {
            var rng = new Lcg(seed);
            var res = new int[frames];
            int dir = 0, hold = 0;
            for (int i = 0; i < frames; i++)
            {
                if (hold-- <= 0) { dir = new[] { 0, Lf, Rt, Rt, D, U, D | Lf, D | Rt, U | Rt, Lf }[rng.Next(10)]; hold = rng.Next(25); }
                int b = 0;
                if (rng.Next(10) == 0) b = new[] { L, M, H, S, L | M, M | H, L | H, L | S, M | S, H | S, L | M | H, L | M | S, M | H | S, D }[rng.Next(14)];
                res[i] = dir | b;
            }
            return res;
        }

        static List<ulong> Run(ulong inputSeed, int frames, Action<Rig> setup = null)
        {
            var r = new Rig(training: false, seed: 99);
            if (setup != null) setup(r);
            int[] a = RandomInputs(inputSeed, frames), b = RandomInputs(inputSeed * 31 + 5, frames);
            var sums = new List<ulong>();
            for (int i = 0; i < frames; i++) { r.Sim.Step(a[i], b[i]); sums.Add(r.St.Checksum()); }
            return sums;
        }

        static void AllUpgrades(Rig r)
        {
            for (int p = 0; p < 2; p++)
            {
                r.Sim.S.F[p].Upgrades = (1u << 15) - 1 & ~(1u << (int)Upgrade.BerserkerPlating);
                r.Sim.S.F[p].Unlocks = 0x1E;
                r.Sim.S.F[p].Meter = 1000;
            }
        }

        [Theory]
        [InlineData(1UL)] [InlineData(2UL)] [InlineData(12345UL)]
        public void SameInputsGiveIdenticalStateFor3600Frames(ulong seed)
        {
            var a = Run(seed, 3600, AllUpgrades);
            var b = Run(seed, 3600, AllUpgrades);
            Assert.Equal(a, b);
            Assert.NotEqual(a, Run(seed + 1000, 3600, AllUpgrades));
            Assert.True(a.Distinct().Count() > 3000);
        }

        [Fact]
        public void RandomMatchesActuallyExerciseTheGame()
        {
            var r = new Rig(training: false, seed: 5);
            r.Sim.S.F[0].Unlocks = r.Sim.S.F[1].Unlocks = 0x1E;
            int[] a = RandomInputs(77, 6000), b = RandomInputs(78, 6000);
            for (int i = 0; i < 6000; i++) r.Step(a[i], b[i]);
            string stats = string.Join(" ", r.Log.GroupBy(e => e.Type).Select(g => g.Key + "=" + g.Count()));
            Assert.True(r.Count(EventType.Hit) > 20, stats);
            Assert.True(r.Count(EventType.Block) > 0, stats);
            Assert.True(r.Count(EventType.Spawn) > 5, stats);
            Assert.True(r.Saw(EventType.Grab), stats);
            Assert.True(r.Saw(EventType.RoundEnd) || r.P1.Health < 1000 || r.P2.Health < 1000);
        }

        [Fact]
        public void SnapshotRestoreMidMatchReplaysIdentically()
        {
            var r = new Rig(training: false, seed: 3);
            AllUpgrades(r);
            int[] a = RandomInputs(11, 2400), b = RandomInputs(12, 2400);
            for (int i = 0; i < 1000; i++) r.Sim.Step(a[i], b[i]);
            GameState snap = r.Sim.Save();
            ulong at1000 = r.St.Checksum();
            var first = new List<ulong>();
            for (int i = 1000; i < 2400; i++) { r.Sim.Step(a[i], b[i]); first.Add(r.St.Checksum()); }
            Assert.Equal(at1000, snap.Checksum());          // the snapshot is independent of the live state
            r.Sim.Load(snap);
            Assert.Equal(at1000, r.St.Checksum());
            var second = new List<ulong>();
            for (int i = 1000; i < 2400; i++) { r.Sim.Step(a[i], b[i]); second.Add(r.St.Checksum()); }
            Assert.Equal(first, second);
        }

        [Fact]
        public void RollbackStyleResimulationMatches()
        {
            // Simulate ahead with a guessed input, roll back 7 frames, resimulate with the real input.
            var live = new Rig(training: false, seed: 8);
            var truth = new Rig(training: false, seed: 8);
            int[] a = RandomInputs(21, 1500), b = RandomInputs(22, 1500);
            var history = new Queue<GameState>();
            for (int i = 0; i < 1500; i++)
            {
                truth.Sim.Step(a[i], b[i]);
                history.Enqueue(live.Sim.Save());
                live.Sim.Step(a[i], 0);              // predicted: remote player does nothing
                if (history.Count == 8)
                {
                    live.Sim.Load(history.Dequeue());
                    int start = i - 7;
                    history.Clear();
                    for (int k = start; k <= i; k++) { if (k > start) history.Enqueue(live.Sim.Save()); live.Sim.Step(a[k], b[k]); }
                    Assert.Equal(truth.St.Checksum(), live.St.Checksum());
                    history.Clear();
                }
            }
        }

        [Fact]
        public void ChecksumCoversEveryField()
        {
            var r = new Rig();
            ulong baseSum = r.St.Checksum();
            r.P2.CarryDamage = 5; Assert.NotEqual(baseSum, r.St.Checksum()); r.P2.CarryDamage = 0;
            r.P1.TechTimer = 1; Assert.NotEqual(baseSum, r.St.Checksum()); r.P1.TechTimer = 0;
            r.St.M.Rng ^= 1; Assert.NotEqual(baseSum, r.St.Checksum()); r.St.M.Rng ^= 1;
            r.St.Hist[40] = 3; Assert.NotEqual(baseSum, r.St.Checksum()); r.St.Hist[40] = 0;
            Assert.Equal(baseSum, r.St.Checksum());
        }

        [Fact]
        public void SimAssemblyHasNoFloatingPointFieldsOrUnityReferences()
        {
            var asm = typeof(GameSim).Assembly;
            Assert.DoesNotContain(asm.GetReferencedAssemblies(), n => n.Name.StartsWith("Unity"));
            foreach (var t in asm.GetTypes())
                foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    Assert.False(f.FieldType == typeof(float) || f.FieldType == typeof(double), t.Name + "." + f.Name + " is floating point");
        }
    }
}
