using System;
using System.Collections.Generic;
using System.Linq;
using ScrapCircuit.Sim;
using Xunit;
using static ScrapCircuit.Tests.Rig;

namespace ScrapCircuit.Tests
{
    /// <summary>QA pass: edge cases that the milestone tests did not pin down. A failing test here is a bug report.</summary>
    static class Qa
    {
        public sealed class Lcg
        {
            ulong s;
            public Lcg(ulong seed) { s = seed * 6364136223846793005UL + 1442695040888963407UL; }
            public int Next(int n) { s = s * 6364136223846793005UL + 1442695040888963407UL; return (int)((s >> 33) % (ulong)n); }
        }

        static readonly int[] Dirs = { 0, Lf, Rt, Rt, D, U, D | Lf, D | Rt, U | Rt, U | Lf, Lf };
        static readonly int[] Buttons = { L, M, H, S, L | M, M | H, L | H, L | S, M | S, H | S, L | M | H, L | M | S, M | H | S, D | M | H, D | L | H };

        public static int[] RandomInputs(ulong seed, int frames, int buttonEvery = 9)
        {
            var rng = new Lcg(seed);
            var res = new int[frames];
            int dir = 0, hold = 0;
            for (int i = 0; i < frames; i++)
            {
                if (hold-- <= 0) { dir = Dirs[rng.Next(Dirs.Length)]; hold = rng.Next(25); }
                int b = rng.Next(buttonEvery) == 0 ? Buttons[rng.Next(Buttons.Length)] : 0;
                res[i] = dir | b;
            }
            return res;
        }

        public const uint AllUpgradeBits = (1u << (int)Upgrade.Count) - 1;

        /// <summary>A sim on the real six-robot roster.</summary>
        public static GameSim Real(int r0, int r1, bool training = false, uint seed = 1, int rounds = 0, int seconds = 0)
        {
            var sim = new GameSim(Arena.Data, new MatchConfig { Robot0 = r0, Robot1 = r1, Training = training, Seed = seed, RoundsToWin = rounds, RoundSeconds = seconds });
            sim.Training.Dummy = DummyMode.Controlled;
            sim.Training.InfiniteHealth = false;
            return sim;
        }

        public static void GiveEverything(GameSim sim, bool berserker = true)
        {
            for (int p = 0; p < 2; p++)
            {
                sim.S.F[p].Upgrades = berserker ? AllUpgradeBits : AllUpgradeBits & ~(1u << (int)Upgrade.BerserkerPlating);
                sim.S.F[p].Unlocks = 0x1E;
                sim.S.F[p].Meter = 1000;
            }
        }

        public static bool StepUntil(GameSim sim, Func<bool> cond, int max, int a = 0, int b = 0, List<SimEvent> log = null)
        {
            for (int i = 0; i < max; i++)
            {
                if (cond()) return true;
                sim.Step(a, b);
                if (log != null) log.AddRange(sim.Events);
            }
            return cond();
        }
    }

    // ============================================================================================ input edge cases

    public class QaInputTests
    {
        /// <summary>Spec: buttons pressed together within a 3-frame window form a pair. The second button arriving on the
        /// same frame, or 1 or 2 frames later, must give the pair action, whichever button came first.</summary>
        [Theory]
        [InlineData(L, M, 0)] [InlineData(L, M, 1)] [InlineData(L, M, 2)]
        [InlineData(M, L, 1)] [InlineData(M, L, 2)]
        [InlineData(M, H, 0)] [InlineData(M, H, 1)] [InlineData(M, H, 2)]
        [InlineData(H, M, 1)] [InlineData(H, M, 2)]
        [InlineData(L, H, 0)] [InlineData(L, H, 1)] [InlineData(L, H, 2)]
        [InlineData(H, L, 1)] [InlineData(H, L, 2)]
        public void PairWithinTheWindowGivesThePairAction(int first, int second, int gap)
        {
            var r = new Rig().Place(0, 3000);
            if (gap > 0) { r.Step(first, 0, gap); }
            r.Step(first | second);
            r.Step(first | second);
            int pair = first | second;
            if (pair == (L | M)) Assert.Equal("throw", r.MoveName(0));
            else if (pair == (L | H)) Assert.Equal("parry", r.MoveName(0));
            else Assert.Equal(FState.Dash, r.P1.State);
            r.Step(0, 0, 80);
            // exactly one action came out of the whole sequence that survived (the kara-replaced normal is not a second action)
            Assert.Equal(FState.Idle, r.P1.State);
        }

        /// <summary>The same for the special pairs once they are unlocked, from either button.</summary>
        [Theory]
        [InlineData(L, 0)] [InlineData(L, 1)] [InlineData(L, 2)]
        [InlineData(M, 0)] [InlineData(M, 1)] [InlineData(M, 2)]
        [InlineData(H, 0)] [InlineData(H, 1)] [InlineData(H, 2)]
        public void SpecialPairsWithinTheWindow(int button, int gap)
        {
            string slot = button == L ? "sp2" : button == M ? "sp3" : "sp4";
            foreach (bool specialFirst in new[] { false, true })
            {
                var r = new Rig().Place(0, 3000);
                r.Sim.S.F[0].Unlocks = 0x1E;
                int first = specialFirst ? S : button;
                if (gap > 0) r.Step(first, 0, gap);
                r.Step(button | S);
                Assert.True(r.MoveName(0) == slot, "gap " + gap + " specialFirst " + specialFirst + ": got " + r.MoveName(0) + " state " + r.P1.State);
            }
        }

        /// <summary>3 and 4 frames apart are two separate presses. Neither may be eaten: the first comes out at once and the
        /// second is used as soon as the rules allow it (here: a chain cancel when the jab connects).</summary>
        [Theory]
        [InlineData(3)] [InlineData(4)]
        public void PressesThreeOrFourFramesApartAreSeparateAndTheSecondIsNotEaten(int gap)
        {
            var r = new Rig().Place(0, 900);
            r.Step(L);
            r.Step(0, 0, gap - 1);
            r.Step(M);
            Assert.Equal("5L", r.MoveName(0));                 // not a grab: outside the chord window
            Assert.False(r.Saw(EventType.Grab));
            Assert.True(r.Until(() => r.MoveName(0) == "5M", 12), "the medium press was eaten (gap " + gap + ")");
            r.Step(0, 0, 60);
            Assert.Equal(2, r.Count(EventType.Hit));           // jab, then the chained medium
        }

        [Fact]
        public void ThreeButtonChordRolledOneFrameApartInAnyOrder()
        {
            int[][] orders = { new[] { L, M, H }, new[] { H, M, L }, new[] { M, L, H }, new[] { M, H, L }, new[] { L, H, M }, new[] { H, L, M } };
            foreach (var o in orders)
            {
                var r = new Rig().Place(0, 3000);
                r.Sim.SetMeter(0, 1000);
                r.Step(o[0]); r.Step(o[0] | o[1]); r.Step(o[0] | o[1] | o[2]);
                Assert.True(r.MoveName(0) == "super", "order " + string.Join(",", o) + " gave " + r.MoveName(0) + " / " + r.P1.State);
                Assert.Equal(0, r.P1.Meter);
            }
        }

        [Fact]
        public void HeldButtonsNeverRetrigger()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L, 0, 200);
            Assert.Equal(1, r.Count(EventType.MoveStart));

            var pair = new Rig().Place(0, 3000);
            pair.Step(L | M, 0, 200);
            Assert.Equal(1, pair.Count(EventType.MoveStart));

            var dash = new Rig().Place(-3000, 3000);
            dash.Step(M | H, 0, 200);
            Assert.Equal(1, dash.Count(EventType.Dash));
            Assert.Equal(0, dash.Count(EventType.MoveStart));

            var sp = new Rig().Place(0, 3000);
            sp.Step(S, 0, 300);
            Assert.Equal(1, sp.Count(EventType.MoveStart));
        }

        [Fact]
        public void AButtonHeldFromLongAgoDoesNotJoinALaterPress()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L, 0, 60);                       // jab came out and recovered; L is still down
            Assert.Equal(FState.Idle, r.P1.State);
            r.Step(L | M);                          // only M is new
            Assert.Equal("5M", r.MoveName(0));
            r.Step(L | M, 0, 60);
            Assert.False(r.Saw(EventType.Grab));
            Assert.Equal(2, r.Count(EventType.MoveStart));
        }

        [Fact]
        public void ButtonsHeldThroughTheIntroDoNotFireWhenTheRoundStarts()
        {
            var r = new Rig(training: false);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.Fight, 400, L | M | H, S));
            r.Step(L | M | H, S, 30);
            Assert.Equal(0, r.Count(EventType.MoveStart));
            Assert.Equal(0, r.Count(EventType.Dash));
        }

        [Fact]
        public void BufferedCancelSurvivesHitStopLongerThanTheBuffer()
        {
            var r = new Rig().Place(0, 1000);
            r.Step(H);
            Assert.True(r.Until(() => r.Saw(EventType.Hit), 20));
            Assert.True(r.P1.Hitstop >= Rig.Data.T.BufferFrames, "heavy hit-stop should be longer than the buffer for this test");
            r.Step(S);                               // tapped on the first frozen frame
            r.Step(0, 0, r.P1.Hitstop + 3);
            Assert.True(r.MoveName(0) == "sp1", "special pressed during hit-stop was dropped: " + r.MoveName(0));
        }

        [Fact]
        public void PressDuringSuperFreezeIsKeptForTheDefender()
        {
            var r = new Rig().Place(0, 3000);
            r.Sim.SetMeter(0, 1000);
            r.Step(L | M | H);
            Assert.True(r.St.M.SuperFreeze > 10);
            r.Step(0, 0, 3);
            r.Step(0, Lf | M | H);                   // P2 faces left: forward dash input during the freeze
            r.Step(0, 0, r.St.M.SuperFreeze + 2);
            Assert.True(r.P2.State == FState.Dash || r.Saw(EventType.Dash), "P2 state " + r.P2.State);
        }

        [Fact]
        public void BufferWindowIsFiveFramesNotMore()
        {
            int total = new Rig().Def("volt", "5L").Total;
            for (int early = 1; early <= 8; early++)
            {
                var r = new Rig().Place(0, 3000);
                r.Step(L);                           // frame 1 of the jab
                r.Step(0, 0, total - 1 - early);     // the M press lands `early` frames before the first actionable frame
                r.Step(M);
                r.Step(0, 0, early + 2);
                bool fired = r.MoveName(0) == "5M";
                Assert.True(fired == (early <= 5), "press " + early + " frames early: fired=" + fired);
            }
        }

        [Fact]
        public void ThreeButtonChordsFallBackToTheirPair()
        {
            // L+M+S without EMP -> grab
            var a = new Rig().Place(0, 3000); a.Step(L | M | S); Assert.Equal("throw", a.MoveName(0));
            // EMP owned but not enough meter -> grab; with meter -> EMP
            var b = new Rig().Place(0, 3000); b.Sim.SetUpgrade(0, Upgrade.EmpBurst, true); b.Sim.SetMeter(0, 499); b.Step(L | M | S);
            Assert.Equal("throw", b.MoveName(0)); Assert.Equal(499, b.P1.Meter);
            var b2 = new Rig().Place(0, 3000); b2.Sim.SetUpgrade(0, Upgrade.EmpBurst, true); b2.Sim.SetMeter(0, 500); b2.Step(L | M | S);
            Assert.Equal("emp", b2.MoveName(0)); Assert.Equal(0, b2.P1.Meter);
            // M+H+S without the claw -> dash
            var c = new Rig().Place(0, 3000); c.Step(M | H | S); Assert.Equal(FState.Dash, c.P1.State);
            var c2 = new Rig().Place(0, 3000); c2.Sim.SetUpgrade(0, Upgrade.GrappleClaw, true); c2.Step(M | H | S); Assert.Equal("grapple", c2.MoveName(0));
            // L+H+S has no 3-button meaning -> parry
            var d = new Rig().Place(0, 3000); d.Step(L | H | S); Assert.Equal("parry", d.MoveName(0));
            // all four with a full meter -> super; without -> grab
            var e = new Rig().Place(0, 3000); e.Sim.SetMeter(0, 1000); e.Step(L | M | H | S); Assert.Equal("super", e.MoveName(0));
            var f = new Rig().Place(0, 3000); f.Step(L | M | H | S); Assert.Equal("throw", f.MoveName(0));
        }

        [Fact]
        public void DownVersionsOfPairsNeedTheirUpgrade()
        {
            var a = new Rig().Place(0, 3000); a.Step(D | M | H); Assert.Equal(FState.Dash, a.P1.State);
            var b = new Rig().Place(0, 3000); b.Step(D | L | H); Assert.Equal("parry", b.MoveName(0));
            var c = new Rig().Place(0, 3000); c.Sim.SetUpgrade(0, Upgrade.ShockwaveStomp, true); c.Step(D | M | H); Assert.Equal("stomp", c.MoveName(0));
            var d = new Rig().Place(0, 3000); d.Sim.SetUpgrade(0, Upgrade.Turret, true); d.Step(D | L | H); Assert.Equal("turret", d.MoveName(0));
        }

        /// <summary>Every robot, every normal: a pair completed 2 frames late must still replace the normal (no fast normal
        /// may make chords unreliable).</summary>
        [Fact]
        public void LatePairReplacesEveryRobotsNormals()
        {
            var bad = new List<string>();
            for (int robot = 0; robot < Arena.Data.Robots.Count; robot++)
                foreach (int first in new[] { L, M })
                    foreach (bool crouch in new[] { false, true })
                        for (int gap = 1; gap <= 2; gap++)
                        {
                            GameSim sim = Qa.Real(robot, 0, true);
                            sim.S.F[0].X = -3000; sim.S.F[1].X = 3000;
                            int dir = crouch ? D : 0;
                            for (int i = 0; i < gap; i++) sim.Step(dir | first, 0);
                            sim.Step(dir | L | M, 0);
                            MoveDef mv = sim.CurrentMove(0);
                            if (mv == null || mv.SlotName != "throw")
                                bad.Add(Arena.Data.Robots[robot].Id + (crouch ? " 2" : " 5") + (first == L ? "L" : "M") + " gap " + gap + " -> " + (mv == null ? "nothing" : mv.SlotName));
                        }
            Assert.True(bad.Count == 0, string.Join("; ", bad));
        }
    }

    // ============================================================================================ combat edge cases

    public class QaCombatTests
    {
        [Fact]
        public void CornerPushbackMovesTheAttackerOnHitAndOnBlock()
        {
            foreach (bool block in new[] { false, true })
            {
                var corner = new Rig().Place(5720, 6620);
                var mid = new Rig().Place(0, 900);
                foreach (Rig rig in new[] { corner, mid })
                {
                    // the training dummy guards without walking, so only pushback changes the spacing
                    if (block) rig.Sim.Training.Dummy = DummyMode.BlockAll;
                    rig.Step(M); rig.Step(0, 0, 45);
                }
                Assert.True(block ? corner.Saw(EventType.Block) : corner.Saw(EventType.Hit));
                Assert.Equal(6620, corner.P2.X);
                Assert.True(corner.P1.X < 5720, "attacker was not pushed out of the corner (block=" + block + ")");
                int gapCorner = corner.P2.X - corner.P1.X, gapMid = mid.P2.X - mid.P1.X;
                Assert.True(Math.Abs(gapCorner - gapMid) <= 60, "corner spacing " + gapCorner + " vs mid-screen " + gapMid + " (block=" + block + ")");
            }
        }

        [Fact]
        public void LeftCornerPushbackIsMirrored()
        {
            var r = new Rig().Place(-5720, -6620);
            r.Step(M); r.Step(0, 0, 40);
            Assert.True(r.Saw(EventType.Hit));
            Assert.Equal(-6620, r.P2.X);
            Assert.True(r.P1.X > -5720);
        }

        [Fact]
        public void ProjectileInTheCornerDoesNotPushTheShooter()
        {
            var r = new Rig().Place(3000, 6620);
            r.Step(S); r.Step(0, 0, 80);
            Assert.True(r.Saw(EventType.ActorHit));
            Assert.Equal(3000, r.P1.X);
            Assert.Equal(6620, r.P2.X);
        }

        /// <summary>Blocking is by where the attacker is, not where the defender was facing a moment ago.</summary>
        [Theory]
        [InlineData(Lf, true)]          // attacker is on the right now: hold left
        [InlineData(Rt, false)]         // the old "back" direction no longer blocks
        [InlineData(D | Lf, false)]     // jumping attacks are overheads
        public void CrossUpMustBeBlockedAwayFromTheAttacker(int hold, bool blocks)
        {
            var r = new Rig().Place(-1500, 0);
            // put P1 in the air just past P2's head, falling, as at the end of a cross-up jump
            r.P1.X = 180; r.P1.Y = 900; r.P1.Vy = -20; r.P1.Vx = 0; r.P1.State = FState.Air; r.P1.Facing = -1;
            r.Step(H, hold);
            Assert.True(r.Until(() => r.Saw(EventType.Hit) || r.Saw(EventType.Block) || r.P1.Y == 0, 30, 0, hold));
            Assert.True(r.Saw(EventType.Hit) || r.Saw(EventType.Block), "the cross-up attack never touched");
            Assert.Equal(blocks, r.Saw(EventType.Block));
        }

        [Fact]
        public void StrikeAndThrowActiveOnTheSameFrameResolveOneWayOnly()
        {
            int s = new Rig().Def("volt", "5L").Startup, t = new Rig().Def("volt", "throw").Startup;
            Assert.True(s <= t);
            foreach (bool swap in new[] { false, true })
            {
                var r = swap ? new Rig().Place(800, 0) : new Rig().Place(0, 800);
                int thrower = swap ? 1 : 0, striker = 1 - thrower;
                for (int i = 0; i <= t; i++)
                {
                    int tb = i == 0 ? L | M : 0, sb = i == t - s ? L : 0;
                    if (swap) r.Step(sb, tb); else r.Step(tb, sb);
                }
                r.Step(0, 0, 70);
                bool grabbed = r.Log.Any(e => e.Type == EventType.Grab && e.Player == thrower);
                bool throwerHit = r.Log.Any(e => e.Type == EventType.Hit && e.Player == thrower);
                Assert.True(grabbed ^ throwerHit, "swap=" + swap + " grabbed=" + grabbed + " throwerHit=" + throwerHit);
                // documented rule: a strike that connects on the same frame beats the throw, for either player
                Assert.True(throwerHit, "swap=" + swap + ": the throw beat a same-frame strike");
                Assert.Equal(1000, r.St.F[striker].Health);
            }
        }

        [Fact]
        public void ThrowOneFrameEarlierThanTheStrikeWins()
        {
            int s = new Rig().Def("volt", "5L").Startup, t = new Rig().Def("volt", "throw").Startup;
            foreach (bool swap in new[] { false, true })
            {
                var r = swap ? new Rig().Place(800, 0) : new Rig().Place(0, 800);
                int thrower = swap ? 1 : 0;
                for (int i = 0; i <= t + 1; i++)
                {
                    int tb = i == 0 ? L | M : 0, sb = i == t - s + 1 ? L : 0;
                    if (swap) r.Step(sb, tb); else r.Step(tb, sb);
                }
                r.Step(0, 0, 70);
                Assert.True(r.Log.Any(e => e.Type == EventType.Grab && e.Player == thrower), "swap=" + swap);
                Assert.Equal(1000, r.St.F[thrower].Health);
                Assert.True(r.St.F[1 - thrower].Health < 1000);
            }
        }

        [Fact]
        public void SimultaneousThrowsBreakEvenlyForBothPlayers()
        {
            var r = new Rig().Place(-400, 400);
            r.Step(L | M, L | M); r.Step(0, 0, 80);
            Assert.True(r.Saw(EventType.Tech));
            Assert.Equal(1000, r.P1.Health); Assert.Equal(1000, r.P2.Health);
            Assert.Equal(-r.P1.X, r.P2.X);                   // pushed apart symmetrically: no player-1 advantage
            Assert.Equal(r.P1.State, r.P2.State);
        }

        [Fact]
        public void SimultaneousIdenticalActionsStaySymmetric()
        {
            foreach (int input in new[] { L, M, H, D | M, S, L | M, Rt })
            {
                var r = new Rig().Place(-450, 450);
                int mirrored = (input & ~(Lf | Rt)) | ((input & Rt) != 0 ? Lf : 0) | ((input & Lf) != 0 ? Rt : 0);
                r.Step(input, mirrored, 2); r.Step(0, 0, 100);
                Assert.True(r.P1.Health == r.P2.Health, "input " + input + ": health " + r.P1.Health + " vs " + r.P2.Health);
                Assert.True(r.P1.X == -r.P2.X, "input " + input + ": x " + r.P1.X + " vs " + r.P2.X);
                Assert.True(r.P1.Meter == r.P2.Meter, "input " + input + ": meter " + r.P1.Meter + " vs " + r.P2.Meter);
            }
        }

        [Fact]
        public void ParriedProjectileGivesMeterAndLeavesTheShooterFree()
        {
            var r = new Rig().Place(0, 2500);
            r.Step(0, S);
            r.Until(() => r.ActorCount("volt.fireball") == 1 && r.St.A.First(a => a.Active).X < 900, 100);
            int before = r.P1.Meter;
            r.Step(L | H);
            Assert.True(r.Until(() => r.Saw(EventType.Parry), 10));
            Assert.Equal(before + Rig.Data.T.ParryMeter, r.P1.Meter);
            Assert.NotEqual(FState.Stunned, r.P2.State);     // only strikes lock the attacker
            Assert.Equal(0, r.ActorCount("volt.fireball"));
            Assert.True(r.Until(() => r.Sim.Actionable(0), Rig.Data.T.ParryHitstop + Rig.Data.T.ParryRecover + 2), "parry success must recover fast");
            Assert.Equal(1000, r.P1.Health);
        }

        /// <summary>Parrying the first hit of a multi-hit beam must not leave the defender eating the rest of it.</summary>
        [Fact]
        public void ParryingAMultiHitBeamStopsTheWholeBeam()
        {
            int parried = 0;
            var failures = new List<string>();
            for (int delay = 0; delay < 90; delay++)
            {
                var r = new Rig().Place(0, 2500);
                r.Sim.SetMeter(1, 1000);
                r.Step(0, L | M | H);
                for (int i = 0; i < delay; i++) r.Step();
                r.Step(L | H);
                r.Step(0, 0, 200);
                if (!r.Saw(EventType.Parry)) continue;
                parried++;
                if (r.P1.Health != 1000) failures.Add("parry at delay " + delay + " still lost " + (1000 - r.P1.Health) + " health");
            }
            Assert.True(parried > 0, "the super beam could not be parried with any timing");
            Assert.True(failures.Count == 0, string.Join("; ", failures));
        }

        [Fact]
        public void MeterIsCappedAndMeterFullFiresOnce()
        {
            var r = new Rig().Place(0, 900);
            r.Sim.SetMeter(0, 990); r.Sim.SetMeter(1, 995);
            for (int i = 0; i < 6; i++) { r.Step(M); r.Step(0, 0, 50); r.Place(0, 900); }
            Assert.Equal(1000, r.P1.Meter); Assert.Equal(1000, r.P2.Meter);
            Assert.Equal(1, r.Log.Count(e => e.Type == EventType.MeterFull && e.Player == 0));
            Assert.Equal(1, r.Log.Count(e => e.Type == EventType.MeterFull && e.Player == 1));
            r.Sim.SetMeter(0, 5000); Assert.Equal(1000, r.P1.Meter);
            r.Sim.SetMeter(0, -5); Assert.Equal(0, r.P1.Meter);
        }

        [Fact]
        public void SuperNeedsExactlyAFullBar()
        {
            var r = new Rig().Place(0, 3000);
            r.Sim.SetMeter(0, 999);
            r.Step(L | M | H);
            Assert.NotEqual("super", r.MoveName(0));
            Assert.Equal(999, r.P1.Meter);
        }
    }

    // ============================================================================================ rounds and cards

    public class QaMatchTests
    {
        static void EndRound(GameSim sim, int loser, List<SimEvent> log)
        {
            Assert.True(Qa.StepUntil(sim, () => sim.S.M.Phase == Phase.Fight, 600, 0, 0, log));
            sim.S.F[loser].Health = 0;
            Assert.True(Qa.StepUntil(sim, () => sim.S.M.Phase != Phase.Fight, 5, 0, 0, log));
            Assert.True(Qa.StepUntil(sim, () => sim.S.M.Phase != Phase.KO && sim.S.M.Phase != Phase.RoundEnd, 600, 0, 0, log));
        }

        [Fact]
        public void RoundLastsExactlyTheConfiguredTimeAndTimeUpIsNotAKo()
        {
            var r = new Rig(training: false, roundSeconds: 3);
            r.SkipIntro();
            r.P2.Health = 700;
            int frames = 0;
            while (r.St.M.Phase == Phase.Fight && frames < 1000) { r.Step(); frames++; }
            Assert.Equal(180, frames);
            Assert.True(r.Saw(EventType.TimeUp)); Assert.False(r.Saw(EventType.KO));
            Assert.Equal(Phase.RoundEnd, r.St.M.Phase);
            Assert.Equal(0, r.St.M.RoundWinner);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.CardPick, 300));
            Assert.Equal(1, r.St.M.Picker);
        }

        [Fact]
        public void TimeUpComparesHealthPercentNotRawHealth()
        {
            GameSim sim = Qa.Real(Arena.Data.RobotIndex("bulwark"), Arena.Data.RobotIndex("glitch"), false, 3, 0, 1);
            var log = new List<SimEvent>();
            Qa.StepUntil(sim, () => sim.S.M.Phase == Phase.Fight, 400);
            int bMax = sim.Robot(0).Health, gMax = sim.Robot(1).Health;
            Assert.True(bMax > gMax);
            sim.S.F[0].Health = gMax;                 // Bulwark has lost health, Glitch is untouched but has fewer points
            Qa.StepUntil(sim, () => sim.S.M.Phase != Phase.Fight, 100, 0, 0, log);
            Assert.Equal(1, sim.S.M.RoundWinner);
        }

        [Fact]
        public void TimeUpMidActionLeavesNoStateBehindInTheNextRound()
        {
            var r = new Rig(training: false, roundSeconds: 2);
            r.SkipIntro();
            r.Sim.SetMeter(0, 1000);
            r.Place(0, 2500);
            r.Step(0, 0, 60);
            r.Step(S, U | Lf);                        // fireball out, P2 jumping when the clock runs out
            r.Step(0, U | Lf, 40);
            r.Step(L | M | H);                        // and a super freeze in progress
            Assert.True(r.Until(() => r.St.M.Phase == Phase.Intro && r.St.M.Round == 2, 2000), "phase " + r.St.M.Phase);
            Assert.Equal(0, r.St.A.Count(a => a.Active));
            Assert.Equal(0, r.St.M.SuperFreeze);
            for (int p = 0; p < 2; p++)
            {
                FighterState f = r.St.F[p];
                Assert.Equal(FState.Idle, f.State); Assert.Equal(0, f.Y); Assert.Equal(0, f.Vx); Assert.Equal(0, f.Vy);
                Assert.Equal(0, f.Hitstop); Assert.Equal(-1, f.Move); Assert.Equal(0, f.ComboHits);
                Assert.Equal(p == 0 ? -1500 : 1500, f.X);
            }
            r.SkipIntro();
            r.Step(0, 0, 30);
            Assert.Equal(FState.Idle, r.P1.State); Assert.Equal(FState.Idle, r.P2.State);
        }

        [Fact]
        public void KoOnTheLastFrameOfTheClockIsAKo()
        {
            var r = new Rig(training: false, roundSeconds: 1);
            r.SkipIntro();
            r.Place(0, 900);
            r.P2.Health = 1;
            int startup = r.Def("volt", "5L").Startup;
            r.Step(0, 0, 60 - startup - 1);              // a press on frame t connects on frame t + startup: here frame 60, the last one
            r.Step(L); r.Step(0, 0, startup + 2);
            Assert.True(r.Saw(EventType.KO), "the hit on the final frame did not count");
            Assert.False(r.Saw(EventType.TimeUp));
            Assert.True(r.Until(() => r.St.M.Phase == Phase.RoundEnd, 300));
            Assert.Equal(1, r.P1.Wins); Assert.Equal(0, r.P2.Wins);
        }

        [Fact]
        public void DoubleKoMidMatchGivesBothAPipAndNoCard()
        {
            var r = new Rig(training: false);
            r.SkipIntro();
            r.Place(-450, 450);
            r.P1.Health = 1; r.P2.Health = 1;
            r.Step(L, L); r.Step(0, 0, 10);
            Assert.Equal(Phase.KO, r.St.M.Phase);
            Assert.Equal(2, r.St.M.RoundWinner);
            Assert.Contains(r.Log, e => e.Type == EventType.KO && e.Player == 2);
            bool sawCards = false;
            for (int i = 0; i < 600 && !(r.St.M.Phase == Phase.Intro && r.St.M.Round == 2); i++) { r.Step(); sawCards |= r.St.M.Phase == Phase.CardPick; }
            Assert.Equal(2, r.St.M.Round);
            Assert.False(sawCards);
            Assert.Equal(1, r.P1.Wins); Assert.Equal(1, r.P2.Wins);
            Assert.Equal(0, r.P1.UpgradeCount + r.P2.UpgradeCount);
            Assert.Equal(1000, r.P1.Health); Assert.Equal(1000, r.P2.Health);
        }

        [Fact]
        public void DoubleKoNeverEndsTheMatchInADraw()
        {
            var r = new Rig(training: false, roundsToWin: 2);
            for (int round = 0; round < 6 && r.St.M.Phase != Phase.MatchEnd; round++)
            {
                r.SkipIntro();
                if (round < 3) { r.P1.Health = 0; r.P2.Health = 0; }      // three double KOs in a row
                else r.P2.Health = 0;
                r.Step();
                Assert.True(r.Until(() => r.St.M.Phase == Phase.Intro || r.St.M.Phase == Phase.MatchEnd || r.St.M.Phase == Phase.CardPick, 600));
                if (r.St.M.Phase == Phase.CardPick) Assert.True(r.Until(() => r.St.M.Phase != Phase.CardPick, 1000));
            }
            Assert.Equal(Phase.MatchEnd, r.St.M.Phase);
            Assert.Equal(0, r.St.M.MatchWinner);
            Assert.True(r.P1.Wins > r.P2.Wins);
        }

        /// <summary>Plays whole matches on the real roster by scripted KOs and checks every offer.</summary>
        [Fact]
        public void OfferCompositionHoldsForEveryRobotAcrossManySeeds()
        {
            GameData data = Arena.Data;
            var seenUpgrade = new int[(int)Upgrade.Count];
            var seenUnlock = new Dictionary<int, int>();
            var distinctOffers = new HashSet<string>();
            int offers = 0;
            for (int robot = 0; robot < data.Robots.Count; robot++)
                for (uint seed = 1; seed <= 60; seed++)
                {
                    GameSim sim = Qa.Real(robot, (robot + 1) % data.Robots.Count, false, seed * 2654435761u + (uint)robot);
                    var log = new List<SimEvent>();
                    for (int round = 0; round < 5; round++)
                    {
                        EndRound(sim, 0, log);                 // player 0 loses every round
                        FighterState f = sim.S.F[0];
                        if (round == 4) { Assert.Equal(Phase.MatchEnd, sim.S.M.Phase); break; }
                        Assert.Equal(Phase.CardPick, sim.S.M.Phase);
                        Assert.Equal(0, sim.S.M.Picker);
                        Assert.Equal(3, sim.S.M.OfferCount);
                        var cards = new[] { sim.S.M.Offer0, sim.S.M.Offer1, sim.S.M.Offer2 };
                        Assert.Equal(3, cards.Distinct().Count());
                        RobotDef def = data.Robots[robot];
                        bool locked = Enumerable.Range(2, 3).Any(n => def.HasSpecial(n) && !f.Unlocked(n));
                        Assert.Equal(locked ? 1 : 0, cards.Count(c => c >= GameSim.UnlockCardBase));
                        foreach (int c in cards)
                        {
                            if (c >= GameSim.UnlockCardBase)
                            {
                                int n = c - GameSim.UnlockCardBase;
                                Assert.InRange(n, 2, 4); Assert.True(def.HasSpecial(n)); Assert.False(f.Unlocked(n));
                                int k; seenUnlock.TryGetValue(robot * 10 + n, out k); seenUnlock[robot * 10 + n] = k + 1;
                            }
                            else { Assert.InRange(c, 0, (int)Upgrade.Count - 1); Assert.False(f.Has((Upgrade)c)); seenUpgrade[c]++; }
                        }
                        distinctOffers.Add(string.Join(",", cards));
                        offers++;
                        // choose a different slot each time, by seed, after the confirm grace period
                        int want = (int)((seed + (uint)round) % 3);
                        for (int i = 0; i < 25; i++) sim.Step(0, 0);
                        while (sim.S.M.Cursor > want) { sim.Step(Lf, 0); sim.Step(0, 0); }
                        while (sim.S.M.Cursor < want) { sim.Step(Rt, 0); sim.Step(0, 0); }
                        int before = f.UpgradeCount;
                        sim.Step(L, 0);
                        Assert.Equal(Phase.Intro, sim.S.M.Phase);
                        f = sim.S.F[0];
                        Assert.Equal(before + 1, f.UpgradeCount);
                        Assert.Equal(f.UpgradeCount, Fx.PopCount((int)f.Upgrades) + Fx.PopCount(f.Unlocks >> 2));
                        Assert.True(f.UpgradeCount <= 4);
                        Assert.Equal(0, sim.S.F[1].UpgradeCount);      // the winner never gets a card
                    }
                    Assert.Equal(4, sim.S.F[0].UpgradeCount);
                }
            for (int u = 0; u < seenUpgrade.Length; u++) Assert.True(seenUpgrade[u] > 0, "upgrade " + (Upgrade)u + " was never offered in " + offers + " offers");
            for (int robot = 0; robot < data.Robots.Count; robot++)
                for (int n = 2; n <= 4; n++)
                    Assert.True(seenUnlock.ContainsKey(robot * 10 + n), data.Robots[robot].Id + " special " + n + " was never offered");
            Assert.True(distinctOffers.Count > offers / 4, "offers barely vary: " + distinctOffers.Count + " distinct in " + offers);
            // no universal upgrade is starved: each should show up at a broadly similar rate
            Assert.True(seenUpgrade.Max() <= seenUpgrade.Min() * 3, "offer rates are lopsided: " + string.Join(" ", seenUpgrade));
        }

        [Fact]
        public void AfterFourUpgradesTheLoserGetsNoMoreCards()
        {
            GameSim sim = Qa.Real(0, 1, false, 9, 9);
            var log = new List<SimEvent>();
            for (int round = 0; round < 8; round++)
            {
                EndRound(sim, 0, log);
                if (round < 4)
                {
                    Assert.Equal(Phase.CardPick, sim.S.M.Phase);
                    for (int i = 0; i < 25; i++) sim.Step(0, 0);
                    sim.Step(L, 0);
                }
                else Assert.Equal(Phase.Intro, sim.S.M.Phase);
            }
            Assert.Equal(4, sim.S.F[0].UpgradeCount);
            Assert.Equal(4, log.Count(e => e.Type == EventType.CardOffer));
        }

        [Fact]
        public void TheWinnerCannotMoveOrConfirmTheLosersCards()
        {
            GameSim sim = Qa.Real(2, 4, false, 4);
            EndRound(sim, 1, new List<SimEvent>());
            Assert.Equal(1, sim.S.M.Picker);
            int cursor = sim.S.M.Cursor;
            for (int i = 0; i < 40; i++) { sim.Step(i % 2 == 0 ? Lf | L : Rt | L, 0); }
            Assert.Equal(Phase.CardPick, sim.S.M.Phase);
            Assert.Equal(cursor, sim.S.M.Cursor);
        }

        [Fact]
        public void ConfirmHeldFromTheRoundDoesNotInstantlyPickACard()
        {
            GameSim sim = Qa.Real(0, 0, false, 4);
            var log = new List<SimEvent>();
            Assert.True(Qa.StepUntil(sim, () => sim.S.M.Phase == Phase.Fight, 600));
            sim.S.F[1].Health = 0;
            // the loser mashes and then holds L through the KO and into the card screen
            Assert.True(Qa.StepUntil(sim, () => sim.S.M.Phase == Phase.CardPick, 900, 0, L, log));
            for (int i = 0; i < 120; i++) sim.Step(0, L);
            Assert.Equal(Phase.CardPick, sim.S.M.Phase);
            sim.Step(0, 0); sim.Step(0, L);
            Assert.Equal(Phase.Intro, sim.S.M.Phase);
        }
    }

    // ============================================================================================ snapshots and determinism

    public class QaDeterminismTests
    {
        static void RunCpu(GameSim sim, CpuPlayer a, CpuPlayer b, int frames, List<ulong> sums)
        {
            for (int i = 0; i < frames; i++)
            {
                InputFrame ia = a.Think(sim), ib = b.Think(sim);
                sim.Step(ia, ib);
                if (sums != null) sums.Add(sim.S.Checksum());
            }
        }

        [Theory]
        [InlineData(0, 5, Difficulty.Hard, Difficulty.Hard)]
        [InlineData(3, 2, Difficulty.Normal, Difficulty.Hard)]
        [InlineData(1, 4, Difficulty.Easy, Difficulty.Normal)]
        [InlineData(5, 5, Difficulty.Hard, Difficulty.Easy)]
        [InlineData(2, 3, Difficulty.Easy, Difficulty.Easy)]
        public void CpuMatchWithEveryUpgradeIsDeterministicFor3600Frames(int r0, int r1, Difficulty d0, Difficulty d1)
        {
            var runs = new List<List<ulong>>();
            for (int run = 0; run < 2; run++)
            {
                GameSim sim = Qa.Real(r0, r1, false, 4242);
                Qa.GiveEverything(sim);
                var sums = new List<ulong>();
                RunCpu(sim, new CpuPlayer(Arena.Data, 0, d0, 17), new CpuPlayer(Arena.Data, 1, d1, 18), 3600, sums);
                runs.Add(sums);
            }
            Assert.Equal(runs[0], runs[1]);
            Assert.True(runs[0].Distinct().Count() > 2500);
        }

        [Theory]
        [InlineData(1UL)] [InlineData(77UL)] [InlineData(31337UL)]
        public void RandomInputsWithEveryUpgradeIncludingBerserkerAreDeterministic(ulong seed)
        {
            var runs = new List<List<ulong>>();
            for (int run = 0; run < 2; run++)
            {
                GameSim sim = Qa.Real((int)(seed % 6), (int)(seed / 7 % 6), false, (uint)seed);
                Qa.GiveEverything(sim);
                int[] a = Qa.RandomInputs(seed, 3600), b = Qa.RandomInputs(seed * 31 + 5, 3600);
                var sums = new List<ulong>();
                for (int i = 0; i < 3600; i++) { sim.Step(a[i], b[i]); sums.Add(sim.S.Checksum()); }
                runs.Add(sums);
            }
            Assert.Equal(runs[0], runs[1]);
        }

        /// <summary>Snapshots taken at awkward moments (card pick, super freeze, hit-stop, KO slow motion, actors alive) and at
        /// random frames must restore to a state that replays bit-identically, CPU state included.</summary>
        [Theory]
        [InlineData(0, 2, 11u)] [InlineData(3, 5, 12u)] [InlineData(4, 1, 13u)]
        public void SnapshotRestoreAtAwkwardMoments(int r0, int r1, uint seed)
        {
            GameSim sim = Qa.Real(r0, r1, false, seed);
            for (int p = 0; p < 2; p++) sim.S.F[p].Meter = 1000;
            var a = new CpuPlayer(Arena.Data, 0, Difficulty.Hard, seed * 3 + 1);
            var b = new CpuPlayer(Arena.Data, 1, Difficulty.Hard, seed * 3 + 2);
            var rng = new Qa.Lcg(seed);
            var kinds = new Dictionary<string, int>();
            int cooldown = 0;
            for (int frame = 0; frame < 30000 && sim.S.M.Phase != Phase.MatchEnd; frame++)
            {
                string kind = null;
                if (cooldown-- <= 0)
                {
                    MatchState m = sim.S.M;
                    if (m.Phase == Phase.CardPick && !kinds.ContainsKey("card")) kind = "card";
                    else if (m.Phase == Phase.CardPick && m.PhaseTimer < Arena.Data.T.CardFrames - 5 && !kinds.ContainsKey("card-late")) kind = "card-late";
                    else if (m.SuperFreeze > 0 && Get(kinds, "freeze") < 3) kind = "freeze";
                    else if (m.Phase == Phase.KO && Get(kinds, "ko") < 2) kind = "ko";
                    else if (m.Phase == Phase.RoundEnd && Get(kinds, "roundend") < 2) kind = "roundend";
                    else if (m.Phase == Phase.Intro && Get(kinds, "intro") < 2) kind = "intro";
                    else if ((sim.S.F[0].Hitstop > 0 || sim.S.F[1].Hitstop > 0) && Get(kinds, "hitstop") < 4) kind = "hitstop";
                    else if (sim.S.A.Count(x => x.Active) >= 2 && Get(kinds, "actors") < 4) kind = "actors";
                    else if (rng.Next(400) == 0) kind = "random";
                }
                if (kind != null)
                {
                    kinds[kind] = Get(kinds, kind) + 1;
                    cooldown = 20;
                    GameState snap = sim.Save();
                    CpuPlayer sa = a.Clone(), sb = b.Clone();
                    ulong at = sim.S.Checksum();
                    var first = new List<ulong>();
                    RunCpu(sim, a, b, 240, first);
                    GameState end = sim.Save(); CpuPlayer ea = a.Clone(), eb = b.Clone();
                    Assert.Equal(at, snap.Checksum());
                    sim.Load(snap);
                    Assert.Equal(at, sim.S.Checksum());
                    var second = new List<ulong>();
                    RunCpu(sim, sa, sb, 240, second);
                    Assert.True(first.SequenceEqual(second), "replay after a '" + kind + "' snapshot at frame " + frame + " diverged at +" + FirstDiff(first, second));
                    sim.Load(end); a = ea; b = eb;
                    frame += 240;
                    continue;
                }
                InputFrame ia = a.Think(sim), ib = b.Think(sim);
                sim.Step(ia, ib);
            }
            Assert.True(kinds.ContainsKey("card"), "never reached a card pick: " + Describe(kinds));
            Assert.True(kinds.ContainsKey("freeze"), "never reached a super freeze: " + Describe(kinds));
            Assert.True(kinds.ContainsKey("ko") && kinds.ContainsKey("hitstop"), Describe(kinds));
        }

        static int Get(Dictionary<string, int> d, string k) { int v; d.TryGetValue(k, out v); return v; }
        static string Describe(Dictionary<string, int> d) { return string.Join(" ", d.Select(kv => kv.Key + "=" + kv.Value)); }
        static int FirstDiff(List<ulong> x, List<ulong> y) { for (int i = 0; i < x.Count; i++) if (x[i] != y[i]) return i; return -1; }

        [Fact]
        public void RestoringIntoAFreshSimGivesTheSameFuture()
        {
            GameSim sim = Qa.Real(5, 3, false, 21);
            Qa.GiveEverything(sim);
            int[] a = Qa.RandomInputs(5, 1500), b = Qa.RandomInputs(6, 1500);
            for (int i = 0; i < 700; i++) sim.Step(a[i], b[i]);
            GameState snap = sim.Save();
            GameSim other = Qa.Real(5, 3, false, 999);        // different seed and history: everything must come from the snapshot
            for (int i = 0; i < 50; i++) other.Step(L, M);
            other.Load(snap);
            for (int i = 700; i < 1500; i++)
            {
                sim.Step(a[i], b[i]); other.Step(a[i], b[i]);
                Assert.True(sim.S.Checksum() == other.S.Checksum(), "diverged at frame " + i);
            }
        }
    }

    // ============================================================================================ fuzz: invariants and soft-locks

    public class QaFuzzTests
    {
        static string Check(GameSim sim, bool forcedUpgrades)
        {
            Tuning T = sim.T;
            for (int p = 0; p < 2; p++)
            {
                FighterState f = sim.S.F[p];
                RobotDef r = sim.Robot(p);
                int limit = T.StageHalf - r.BodyHalf;
                if (f.Health > r.Health) return "health above max";
                if (f.Meter < 0 || f.Meter > T.MeterMax) return "meter " + f.Meter;
                if (f.X < -limit || f.X > limit) return "outside the walls x=" + f.X;
                if (f.Y < 0) return "below the floor y=" + f.Y;
                if (f.Y > 6000) return "flew off the top y=" + f.Y;
                if (f.Hitstop < 0 || f.Hitstop > 40) return "hitstop " + f.Hitstop;
                if (f.State == FState.Attack && (f.Move < 0 || f.Move >= sim.Data.Moves.Count)) return "attack without a move";
                if (f.Facing != 1 && f.Facing != -1) return "facing " + f.Facing;
                if (f.ComboHits > 40) return "combo of " + f.ComboHits;
                if (!forcedUpgrades && f.UpgradeCount > T.MaxUpgrades) return "upgrade count " + f.UpgradeCount;
            }
            if (Fx.Abs(sim.S.F[0].X - sim.S.F[1].X) > T.MaxSeparation + 400) return "separation " + Fx.Abs(sim.S.F[0].X - sim.S.F[1].X);
            if (sim.S.M.SuperFreeze < 0 || sim.S.M.SuperFreeze > 120) return "super freeze " + sim.S.M.SuperFreeze;
            return null;
        }

        [Fact]
        public void RandomMashingNeverBreaksInvariantsOnAnyPairing()
        {
            int n = Arena.Data.Robots.Count;
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                {
                    GameSim sim = Qa.Real(a, b, false, (uint)(100 + a * 6 + b));
                    Qa.GiveEverything(sim, (a + b) % 2 == 0);
                    int[] ia = Qa.RandomInputs((ulong)(a * 100 + b), 2400, 5), ib = Qa.RandomInputs((ulong)(a * 100 + b + 5000), 2400, 5);
                    for (int i = 0; i < 2400; i++)
                    {
                        sim.Step(ia[i], ib[i]);
                        string bad = Check(sim, true);
                        Assert.True(bad == null, Arena.Data.Robots[a].Id + " vs " + Arena.Data.Robots[b].Id + " frame " + i + ": " + bad);
                    }
                }
        }

        /// <summary>After any amount of mashing, letting go of the controls must bring both fighters back to neutral.</summary>
        [Fact]
        public void LettingGoAlwaysReturnsBothFightersToIdle()
        {
            int n = Arena.Data.Robots.Count;
            var stuck = new List<string>();
            for (int a = 0; a < n; a++)
                for (int b = 0; b < n; b++)
                    for (int cut = 0; cut < 6; cut++)
                    {
                        GameSim sim = Qa.Real(a, b, true, (uint)(7 + a * 6 + b));
                        Qa.GiveEverything(sim, cut % 2 == 0);
                        sim.Training.InfiniteMeter = true;
                        int len = 150 + cut * 173;
                        int[] ia = Qa.RandomInputs((ulong)(a * 100 + b + cut * 7919), len, 4), ib = Qa.RandomInputs((ulong)(a * 100 + b + 5000 + cut * 104729), len, 4);
                        for (int i = 0; i < len; i++) sim.Step(ia[i], ib[i]);
                        bool ok = false;
                        for (int i = 0; i < 900 && !ok; i++)
                        {
                            sim.Step(0, 0);
                            ok = sim.S.F[0].State == FState.Idle && sim.S.F[1].State == FState.Idle && sim.S.F[0].Y == 0 && sim.S.F[1].Y == 0
                                 && sim.S.F[0].Hitstop == 0 && sim.S.F[1].Hitstop == 0 && sim.S.M.SuperFreeze == 0;
                        }
                        if (!ok)
                            stuck.Add(Arena.Data.Robots[a].Id + " vs " + Arena.Data.Robots[b].Id + " after " + len + "f: P1 " + sim.S.F[0].State + " y" + sim.S.F[0].Y
                                      + " P2 " + sim.S.F[1].State + " y" + sim.S.F[1].Y);
                    }
            Assert.True(stuck.Count == 0, stuck.Count + " stuck states, e.g. " + string.Join("; ", stuck.Take(4)));
        }

        /// <summary>A real (non-training) match driven by mashing must always make progress to a result.</summary>
        [Fact]
        public void MashedMatchesAlwaysFinish()
        {
            for (int k = 0; k < 12; k++)
            {
                GameSim sim = Qa.Real(k % 6, (k * 5 + 1) % 6, false, (uint)(k + 1), 2, 20);
                var rngA = Qa.RandomInputs((ulong)k + 1, 40000, 4); var rngB = Qa.RandomInputs((ulong)k + 900, 40000, 4);
                int i = 0;
                for (; i < 40000 && sim.S.M.Phase != Phase.MatchEnd; i++)
                {
                    sim.Step(rngA[i], rngB[i]);
                    string bad = Check(sim, false);
                    Assert.True(bad == null, "match " + k + " frame " + i + ": " + bad);
                }
                Assert.True(sim.S.M.Phase == Phase.MatchEnd, "match " + k + " did not finish in 40000 frames (phase " + sim.S.M.Phase + ", round " + sim.S.M.Round + ")");
                Assert.InRange(sim.S.M.MatchWinner, 0, 1);
                Assert.True(sim.S.F[0].UpgradeCount <= 4 && sim.S.F[1].UpgradeCount <= 4);
            }
        }
    }
}
