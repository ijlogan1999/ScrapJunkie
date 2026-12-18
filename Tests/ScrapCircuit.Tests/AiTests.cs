using System.Collections.Generic;
using System.Linq;
using ScrapCircuit.Sim;
using Xunit;

namespace ScrapCircuit.Tests
{
    public class AiTests
    {
        static GameData Data { get { return Arena.Data; } }

        [Fact]
        public void CpuMatchesAreDeterministic()
        {
            var a = AutoMatch.Run(Data, 0, 5, Difficulty.Expert, Difficulty.Hard, 1234, 3);
            var b = AutoMatch.Run(Data, 0, 5, Difficulty.Expert, Difficulty.Hard, 1234, 3);
            Assert.Equal(a.Checksum, b.Checksum);
            Assert.Equal(a.Frames, b.Frames);
            Assert.Equal(a.Winner, b.Winner);
            var c = AutoMatch.Run(Data, 0, 5, Difficulty.Expert, Difficulty.Hard, 99, 3);
            Assert.NotEqual(a.Checksum, c.Checksum);
        }

        [Fact]
        public void QuickBatchFinishesCleanly()
        {
            int n = Data.Robots.Count;
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    var r = AutoMatch.Run(Data, a, b, Difficulty.Expert, Difficulty.Hard, (uint)(50 + a * 7 + b), 2);
                    string tag = Data.Robots[a].Id + " vs " + Data.Robots[b].Id;
                    Assert.True(r.SoftLock == null, tag + ": " + r.SoftLock);
                    Assert.True(r.Winner == 0 || r.Winner == 1, tag);
                    Assert.True(r.MaxComboHits <= 25, tag + " combo hits " + r.MaxComboHits);
                    Assert.True(r.MaxComboPermille <= 600, tag + " combo " + r.MaxComboPermille);
                }
        }

        [Fact]
        public void CpuAlwaysPicksItsCardBeforeTheTimer()
        {
            int picks = 0;
            foreach (Difficulty d in new[] { Difficulty.Easy, Difficulty.Hard, Difficulty.Expert })
                for (int r = 0; r < Data.Robots.Count; r++)
                {
                    var st = AutoMatch.Run(Data, r, (r + 2) % Data.Robots.Count, d, d, (uint)(300 + r), 4);
                    Assert.Equal(0, st.CardTimeouts);
                    picks += st.Picks[0].Count + st.Picks[1].Count;
                    foreach (var list in st.Picks)
                    {
                        Assert.True(list.Count <= Data.T.MaxUpgrades);
                        Assert.Equal(list.Count, list.Distinct().Count());
                    }
                }
            Assert.True(picks > 40);
        }

        [Fact]
        public void CpuTakesASpecialUnlockFirst()
        {
            int first = 0, total = 0;
            for (uint s = 0; s < 12; s++)
            {
                var st = AutoMatch.Run(Data, (int)(s % 6), (int)((s + 1) % 6), Difficulty.Expert, Difficulty.Expert, 700 + s, 3);
                foreach (var list in st.Picks) if (list.Count > 0) { total++; if (list[0] >= GameSim.UnlockCardBase) first++; }
            }
            Assert.True(first * 10 >= total * 8, first + "/" + total);
        }

        [Fact]
        public void HardBeatsEasy()
        {
            int wins = 0, games = 0;
            for (int a = 0; a < 6; a++)
                for (uint s = 0; s < 4; s++)
                {
                    bool hardIsP1 = s % 2 == 0;
                    var st = AutoMatch.Run(Data, a, (a + 1 + (int)s) % 6, hardIsP1 ? Difficulty.Expert : Difficulty.Easy, hardIsP1 ? Difficulty.Easy : Difficulty.Expert, 900 + s * 13 + (uint)a, 3);
                    games++;
                    if (st.Winner == (hardIsP1 ? 0 : 1)) wins++;
                }
            Assert.True(wins * 100 >= games * 85, "Hard won " + wins + " of " + games);
        }

        [Fact]
        public void NormalBeatsEasyMoreOftenThanNot()
        {
            int wins = 0, games = 0;
            for (int a = 0; a < 6; a++)
                for (uint s = 0; s < 4; s++)
                {
                    var st = AutoMatch.Run(Data, a, (a + 2) % 6, Difficulty.Hard, Difficulty.Easy, 400 + s * 5 + (uint)a, 3);
                    games++; if (st.Winner == 0) wins++;
                }
            Assert.True(wins * 100 >= games * 65, "Normal won " + wins + " of " + games);
        }

        static int WinPct(Difficulty hi, Difficulty lo)
        {
            GameData D = Rig.Data; int scrap = D.RobotIndex("scrap"), wins = 0, games = 0;
            for (uint s = 0; s < 24; s++)
            {
                bool hiIsP1 = s % 2 == 0;
                var st = AutoMatch.Run(D, scrap, scrap, hiIsP1 ? hi : lo, hiIsP1 ? lo : hi, 3100 + s * 17, 3);
                games++; if (st.Winner == (hiIsP1 ? 0 : 1)) wins++;
            }
            return wins * 100 / games;
        }

        [Fact]
        public void FiveDifficultyStepsRampUpWithoutACliff()
        {
            var levels = new[] { Difficulty.Easy, Difficulty.Novice, Difficulty.Intermediate, Difficulty.Hard, Difficulty.Expert };
            var report = new System.Text.StringBuilder();
            for (int i = 1; i < levels.Length; i++)
            {
                int pct = WinPct(levels[i], levels[i - 1]);
                report.Append(levels[i]).Append(" beats ").Append(levels[i - 1]).Append(' ').Append(pct).Append("%; ");
                Assert.True(pct >= 50, levels[i] + " should not lose to " + levels[i - 1] + ": " + pct + "%");
            }
            System.IO.File.WriteAllText("/tmp/ramp.txt", report.ToString());
            Assert.True(WinPct(Difficulty.Intermediate, Difficulty.Easy) >= 65, "two steps up should win clearly");
        }

        static void RunFrames(GameSim sim, CpuPlayer a, CpuPlayer b, int frames, List<int> log)
        {
            for (int i = 0; i < frames; i++)
            {
                InputFrame ia = a.Think(sim), ib = b.Think(sim);
                if (log != null) { log.Add(ia.Bits); log.Add(ib.Bits); }
                sim.Step(ia, ib);
            }
        }

        [Fact]
        public void CpuStateSnapshotsWithTheGame()
        {
            var sim = new GameSim(Data, new MatchConfig { Robot0 = 3, Robot1 = 2, Seed = 77 });
            var a = new CpuPlayer(Data, 0, Difficulty.Expert, 5);
            var b = new CpuPlayer(Data, 1, Difficulty.Hard, 6);
            RunFrames(sim, a, b, 700, null);
            var snap = sim.Save(); var sa = a.Clone(); var sb = b.Clone();
            var first = new List<int>();
            RunFrames(sim, a, b, 900, first);
            ulong sum = sim.S.Checksum();
            sim.Load(snap);
            var second = new List<int>();
            RunFrames(sim, sa, sb, 900, second);
            Assert.Equal(first, second);
            Assert.Equal(sum, sim.S.Checksum());
        }

        [Fact]
        public void CpuNeverReadsTheOpponentsInputs()
        {
            // Two games in identical states except for the opponent's recorded input history must get identical CPU output.
            var sim = new GameSim(Data, new MatchConfig { Robot0 = 0, Robot1 = 5, Seed = 3 });
            var a = new CpuPlayer(Data, 0, Difficulty.Expert, 11);
            var b = new CpuPlayer(Data, 1, Difficulty.Expert, 12);
            for (int f = 0; f < 1500; f++)
            {
                var twin = new GameSim(Data, new MatchConfig { Robot0 = 0, Robot1 = 5, Seed = 3 });
                twin.Load(sim.Save());
                for (int i = 0; i < GameState.HistLen; i++) twin.S.Hist[GameState.HistLen + i] ^= 0xFF;   // scramble P2's inputs
                InputFrame real = a.Clone().Think(sim), other = a.Clone().Think(twin);
                Assert.Equal(real.Bits, other.Bits);
                sim.Step(a.Think(sim), b.Think(sim));
                if (sim.S.M.Phase == Phase.MatchEnd) break;
            }
        }

        [Fact]
        public void HardCpuBlocksAndPunishesMoreThanEasy()
        {
            // The same scripted pressure (repeated slow heavies) against each difficulty: Hard should take far less damage.
            int Damage(Difficulty d)
            {
                int total = 0;
                for (uint s = 1; s <= 6; s++)
                {
                    var sim = new GameSim(Data, new MatchConfig { Robot0 = 0, Robot1 = 0, Seed = s, Training = true });
                    sim.Training.Dummy = DummyMode.Controlled; sim.Training.InfiniteHealth = false;
                    var cpu = new CpuPlayer(Data, 1, d, s);
                    sim.S.F[0].X = -600; sim.S.F[1].X = 600;
                    for (int f = 0; f < 900; f++)
                    {
                        int mine = f % 50 == 0 ? Btn.H : f % 50 < 30 ? 0 : Btn.Right;
                        sim.Step(mine, cpu.Think(sim));
                    }
                    total += sim.Robot(1).Health - sim.S.F[1].Health;
                }
                return total;
            }
            int easy = Damage(Difficulty.Easy), hard = Damage(Difficulty.Expert);
            Assert.True(hard * 2 < easy, "damage taken: easy " + easy + ", hard " + hard);
        }

        [Fact]
        public void CpuUsesUpgradeMoves()
        {
            var used = new HashSet<string>();
            for (uint s = 0; s < 8; s++)
            {
                var sim = new GameSim(Data, new MatchConfig { Robot0 = (int)(s % 6), Robot1 = (int)((s + 3) % 6), Seed = 40 + s });
                foreach (Upgrade u in new[] { Upgrade.RocketBoosters, Upgrade.GrappleClaw, Upgrade.EmpBurst, Upgrade.ShockwaveStomp, Upgrade.Turret, Upgrade.ChainLink })
                    sim.SetUpgrade(0, u, true);
                var a = new CpuPlayer(Data, 0, Difficulty.Expert, 31 + s);
                var b = new CpuPlayer(Data, 1, Difficulty.Hard, 32 + s);
                for (int f = 0; f < 150000 && sim.S.M.Phase != Phase.MatchEnd; f++)
                {
                    sim.Step(a.Think(sim), b.Think(sim));
                    foreach (var e in sim.Events)
                    {
                        if (e.Player != 0) continue;
                        if (e.Type == EventType.MoveStart) used.Add(Data.Moves[e.A].SlotName);
                        if (e.Type == EventType.AirDash) used.Add("airdash");
                    }
                }
            }
            foreach (string slot in new[] { "emp", "grapple", "stomp", "turret", "chain4", "airdash" })
                Assert.True(used.Contains(slot), "CPU never used " + slot);
        }

        [Fact]
        public void CpuUsesItsToolkit()
        {
            // Over a batch of matches every robot's CPU uses all four specials, its super and throws.
            for (int r = 0; r < 6; r++)
            {
                var used = new HashSet<string>();
                for (uint s = 0; s < 6; s++)
                {
                    // The robot fields its own kit: its path's other three specials are pre-built so the whole toolkit is in play.
                    int path = Data.Paths.FindIndex(pd => pd.Kit == r);
                    var build = new[] { GameData.SpecialCardId(path, 2), GameData.SpecialCardId(path, 3), GameData.SpecialCardId(path, 4) };
                    var sim = new GameSim(Data, new MatchConfig { Robot0 = r, Robot1 = (r + 1 + (int)s) % 6, Seed = 60 + s, Build0 = build });
                    var a = new CpuPlayer(Data, 0, Difficulty.Expert, 21 + s);
                    var b = new CpuPlayer(Data, 1, Difficulty.Expert, 22 + s);
                    for (int f = 0; f < 150000 && sim.S.M.Phase != Phase.MatchEnd; f++)
                    {
                        sim.Step(a.Think(sim), b.Think(sim));
                        foreach (var e in sim.Events)
                            if (e.Type == EventType.MoveStart && e.Player == 0) used.Add(Data.Moves[e.A].SlotName.Replace("_air", "").Replace("seg_start", "super"));   // a torso part's super start is the super
                    }
                }
                foreach (string slot in new[] { "sp1", "sp2", "sp3", "sp4", "super", "throw", "5L", "5M", "5H" })
                    Assert.True(used.Contains(slot), Data.Robots[r].Id + " CPU never used " + slot);
            }
        }
    }
}
