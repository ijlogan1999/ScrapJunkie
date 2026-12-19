using System;
using System.Collections.Generic;
using ScrapCircuit.Sim;
using Xunit;

namespace ScrapCircuit.Tests
{
    /// <summary>Two full copies of the game play a CPU match against each other over a fake network.</summary>
    public class RollbackTests
    {
        static GameData D { get { return Rig.Data; } }

        sealed class Peer
        {
            public GameSim Sim; public RollbackSession Net; public CpuPlayer Cpu;
            public Peer(int player, FakeNetwork net, uint seed)
            {
                int scrap = D.RobotIndex("scrap");
                Sim = new GameSim(D, new MatchConfig { Robot0 = scrap, Robot1 = scrap, Seed = seed, RoundsToWin = 2 });
                Net = new RollbackSession(Sim, player, net.Link(player)) { InputLog = new List<ushort>() };
                Cpu = new CpuPlayer(D, player, Difficulty.Hard, seed * 7 + (uint)player);
            }
            public void Tick() { Net.Tick(Cpu.Think(Sim).Bits); }
        }

        static ulong Replay(List<ushort> log, int frames, uint seed)
        {
            int scrap = D.RobotIndex("scrap");
            var sim = new GameSim(D, new MatchConfig { Robot0 = scrap, Robot1 = scrap, Seed = seed, RoundsToWin = 2 });
            for (int f = 0; f < frames; f++) sim.Step(new InputFrame(log[f * 2]), new InputFrame(log[f * 2 + 1]));
            return sim.S.Checksum();
        }

        /// <summary>Plays until the match ends, then lets both sides settle and checks each against an offline replay.</summary>
        static void Play(uint seed, int delay, int jitter, int loss, int dup, int lateStart, int hitchEvery, out Peer a, out Peer b)
        {
            var net = new FakeNetwork(seed * 31 + 5) { Delay = delay, Jitter = jitter, LossPercent = loss, DuplicatePercent = dup };
            a = new Peer(0, net, seed); b = new Peer(1, net, seed);
            int t = 0;
            for (; t < 60 * 60 * 8; t++)
            {
                net.Advance();
                a.Tick();
                // The second machine starts late and stutters now and then, like a real one.
                if (t >= lateStart && (hitchEvery == 0 || t % hitchEvery > 2)) b.Tick();
                if (a.Sim.S.M.Phase == Phase.MatchEnd && b.Sim.S.M.Phase == Phase.MatchEnd && a.Net.ConfirmedFrames > 600) break;
            }
            Assert.Equal(Phase.MatchEnd, a.Sim.S.M.Phase);
            Assert.Equal(Phase.MatchEnd, b.Sim.S.M.Phase);
            Assert.False(a.Net.Desynced, "A saw a desync at frame " + a.Net.DesyncFrame);
            Assert.False(b.Net.Desynced, "B saw a desync at frame " + b.Net.DesyncFrame);

            // Perfect network from here: each side reaches a tick with nothing predicted.
            net.Delay = 0; net.Jitter = 0; net.LossPercent = 0; net.DuplicatePercent = 0;
            bool okA = false, okB = false;
            for (int i = 0; i < 200 && !(okA && okB); i++)
            {
                net.Advance();
                if (!okA) { a.Net.Tick(0); okA = a.Net.PredictedFrames == 0 && a.Net.LastRollbackFrames == 0; }
                if (!okB) { b.Net.Tick(0); okB = b.Net.PredictedFrames == 0 && b.Net.LastRollbackFrames == 0; }
                if (okA && !okB) a.Net.Tick(0);
                if (okB && !okA) b.Net.Tick(0);
                okA = a.Net.PredictedFrames == 0; okB = b.Net.PredictedFrames == 0;
            }
            Assert.True(okA && okB, "both sides should settle");
            Assert.Equal(Replay(a.Net.InputLog, a.Net.Frame, seed), a.Sim.S.Checksum());
            Assert.Equal(Replay(b.Net.InputLog, b.Net.Frame, seed), b.Sim.S.Checksum());
            int common = Math.Min(a.Net.InputLog.Count, b.Net.InputLog.Count);
            for (int i = 0; i < common; i++) Assert.True(a.Net.InputLog[i] == b.Net.InputLog[i], "input logs differ at frame " + i / 2);
            Assert.Equal(a.Sim.S.F[0].Wins, b.Sim.S.F[0].Wins);
        }

        [Fact]
        public void PerfectNetworkNeverRollsBack()
        {
            Peer a, b;
            Play(11, 1, 0, 0, 0, 0, 0, out a, out b);
            Assert.Equal(0, a.Net.Rollbacks + b.Net.Rollbacks);
        }

        [Theory]
        [InlineData(21u, 3, 0, 0, 0)]        // about 100 ms round trip
        [InlineData(22u, 5, 2, 5, 2)]        // about 200 ms, jitter, some loss
        [InlineData(23u, 2, 4, 20, 10)]      // bad wifi: heavy jitter and loss
        [InlineData(24u, 7, 1, 10, 0)]       // very far away
        public void LaggyMatchesStayIdenticalOnBothSides(uint seed, int delay, int jitter, int loss, int dup)
        {
            Peer a, b;
            Play(seed, delay, jitter, loss, dup, 9, 211, out a, out b);
            Assert.True(a.Net.Rollbacks + b.Net.Rollbacks > 0, "lag should cause rollbacks");
            Assert.True(a.Net.MaxRollbackFrames <= a.Net.MaxPrediction && b.Net.MaxRollbackFrames <= b.Net.MaxPrediction);
        }

        [Fact]
        public void SilenceStopsTheGameInsteadOfGuessingForever()
        {
            var net = new FakeNetwork(3) { Delay = 2 };
            Peer a = new Peer(0, net, 5), b = new Peer(1, net, 5);
            for (int t = 0; t < 120; t++) { net.Advance(); a.Tick(); b.Tick(); }
            int frame = a.Net.Frame;
            for (int t = 0; t < 120; t++) { net.Advance(); a.Tick(); }     // B goes silent
            Assert.True(a.Net.Frame - frame <= a.Net.MaxPrediction + a.Net.InputDelay + 2, "A ran " + (a.Net.Frame - frame) + " frames alone");
            Assert.True(a.Net.SilentTicks > 100);
            for (int t = 0; t < 60; t++) { net.Advance(); a.Tick(); b.Tick(); }   // B comes back
            Assert.True(a.Net.Frame > frame + 40, "the game should resume");
            Assert.False(a.Net.Desynced || b.Net.Desynced);
        }

        [Fact]
        public void ACorruptedSimIsReportedAsADesync()
        {
            var net = new FakeNetwork(4) { Delay = 2 };
            Peer a = new Peer(0, net, 6), b = new Peer(1, net, 6);
            for (int t = 0; t < 300; t++) { net.Advance(); a.Tick(); b.Tick(); if (t == 150) b.Sim.S.F[0].Health -= 1; }
            Assert.True(a.Net.Desynced || b.Net.Desynced);
        }

        [Fact]
        public void BothSidesStayWithinAFrameOrTwoOfEachOther()
        {
            var net = new FakeNetwork(8) { Delay = 3, Jitter = 1 };
            Peer a = new Peer(0, net, 9), b = new Peer(1, net, 9);
            for (int t = 0; t < 1200; t++) { net.Advance(); a.Tick(); if (t >= 20) b.Tick(); }
            Assert.True(Math.Abs(a.Net.Frame - b.Net.Frame) <= 3, "A " + a.Net.Frame + " B " + b.Net.Frame);
        }
    }
}
