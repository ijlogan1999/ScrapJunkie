using System;
using System.IO;
using System.Linq;
using ScrapCircuit.Sim;
using Xunit;
using static ScrapCircuit.Tests.Rig;

namespace ScrapCircuit.Tests
{
    public class DataTests
    {
        [Fact]
        public void FrameDataComesFromJson()
        {
            var m = Rig.Data.Moves[Rig.Data.FindMove("volt", "5L")];
            Assert.Equal(4, m.Startup); Assert.Equal(3, m.Active); Assert.Equal(7, m.Recovery);
            Assert.Equal(14, m.Total); Assert.Equal(30, m.Hit.Damage); Assert.Equal(15, m.Hit.Hitstun);
            Assert.Equal(11, m.Hit.Blockstun); Assert.Equal(45, m.Hit.Pushback);
            Assert.Equal(Guard.Low, Rig.Data.Moves[Rig.Data.FindMove("volt", "2M")].Hit.Guard);
            Assert.Equal(Guard.High, Rig.Data.Moves[Rig.Data.FindMove("volt", "jH")].Hit.Guard);
        }

        [Fact]
        public void EditingJsonChangesFrameDataWithoutCode()
        {
            string volt = File.ReadAllText(Path.Combine(Rig.DataDir, "volt.json")).Replace("\"startup\": 4, \"active\": 3, \"recovery\": 7, \"damage\": 30", "\"startup\": 9, \"active\": 3, \"recovery\": 7, \"damage\": 31");
            var d = GameData.Load(File.ReadAllText(Path.Combine(Rig.DataDir, "universal.json")), new[] { volt });
            var m = d.Moves[d.FindMove("volt", "5L")];
            Assert.Equal(9, m.Startup); Assert.Equal(31, m.Hit.Damage);
        }

        [Fact]
        public void EveryVoltSlotAndUniversalMoveExists()
        {
            var r = Rig.Data.Robots[Rig.Data.RobotIndex("volt")];
            for (int s = 0; s < (int)Slot.Count; s++) Assert.True(r.Slots[s] >= 0 || r.AirSlots[s] >= 0, "missing slot " + (Slot)s);
            Assert.True(r.AirSlots[(int)Slot.Sp4] >= 0);
            Assert.Equal(15, Rig.Data.Upgrades.Length);
            Assert.All(Rig.Data.Upgrades, u => Assert.False(string.IsNullOrEmpty(u.Name)));
        }

        [Fact]
        public void JsonParserHandlesCommentsAndRejectsDecimals()
        {
            var j = JsonValue.Parse("{ // comment\n \"a\": [1, -2, 3], \"b\": \"x\\ny\", \"c\": true, \"d\": null }");
            Assert.Equal(-2, j["a"].At(1)); Assert.Equal("x\ny", j.Str("b")); Assert.True(j.Bool("c")); Assert.Equal(5, j.Int("d", 5));
            Assert.Throws<FormatException>(() => JsonValue.Parse("{\"a\": 1.5}"));
            Assert.Throws<FormatException>(() => JsonValue.Parse("{\"a\": 1} x"));
        }

        [Fact]
        public void FixedPointHelpers()
        {
            Assert.Equal(5, Fx.Sqrt(25)); Assert.Equal(1000, Fx.Sqrt(1000000)); Assert.Equal(3, Fx.Sqrt(15));
            Assert.Equal(80, Fx.Permille(100, 800)); Assert.Equal(3, Fx.PopCount(Btn.L | Btn.M | Btn.H));
            Assert.True(Rect.FromBox(0, 0, -1, 100, 0, 200, 100).X1 == -100);
        }
    }

    public class HitTests
    {
        [Fact]
        public void JabHitsExactlyOnFrameStartupPlusOne()
        {
            var r = new Rig().Place(0, 900);
            r.Step(L);
            r.Step(0, 0, 3);
            Assert.Equal(1000, r.P2.Health);
            Assert.Equal(4, r.P1.MoveFrame);
            r.Step();
            Assert.Equal(970, r.P2.Health);
            Assert.Equal(FState.HitStun, r.P2.State);
            Assert.Equal(6, r.P2.Hitstop); Assert.Equal(6, r.P1.Hitstop);
        }

        [Fact]
        public void JabWhiffsOutOfRangeAndRecoversAfterTotalFrames()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L);
            Assert.Equal("5L", r.MoveName(0));
            r.Step(0, 0, 13);
            Assert.Equal(FState.Attack, r.P1.State);
            r.Step();
            Assert.Equal(FState.Idle, r.P1.State);
            Assert.Equal(1000, r.P2.Health);
            Assert.False(r.Saw(EventType.Hit));
            Assert.True(r.Saw(EventType.Swing));
        }

        [Theory]
        [InlineData("5L", L, 900)] [InlineData("5M", M, 900)] [InlineData("5H", H, 900)] [InlineData("2L", D | L, 900)] [InlineData("2M", D | M, 900)]
        public void FrameAdvantageOnHitMatchesData(string slot, int input, int dist)
        {
            var r = new Rig().Place(0, dist);
            r.Step(input);
            int f1 = -1, f2 = -1;
            for (int i = 0; i < 120 && (f1 < 0 || f2 < 0); i++)
            {
                r.Step((input & D));
                if (r.Saw(EventType.Hit))
                {
                    if (f1 < 0 && r.P1.State == FState.Idle) f1 = r.St.M.Frame;
                    if (f2 < 0 && r.P2.State == FState.Idle) f2 = r.St.M.Frame;
                }
            }
            Assert.True(f1 > 0 && f2 > 0);
            Assert.Equal(r.Def("volt", slot).AdvantageOnHit, f2 - f1);
        }

        [Fact]
        public void SimultaneousJabsTrade()
        {
            var r = new Rig().Place(0, 900);
            r.Step(L, L);
            r.Step(0, 0, 6);
            Assert.Equal(970, r.P1.Health); Assert.Equal(970, r.P2.Health);
        }

        [Fact]
        public void HitsBuildMeterAndComboCounter()
        {
            var r = new Rig().Place(0, 900);
            r.Step(L); r.Step(0, 0, 6);
            Assert.Equal(27, r.P1.Meter); Assert.Equal(18, r.P2.Meter);
            Assert.Equal(1, r.P2.ComboHits); Assert.Equal(30, r.P2.ComboDamage);
            r.Step(0, 0, 60);
            Assert.Equal(0, r.P2.ComboHits);
            Assert.True(r.Saw(EventType.ComboEnd));
        }

        [Fact]
        public void CornerPushesAttackerBackInsteadOfDefender()
        {
            var r = new Rig().Place(5800, 6620);
            r.Step(L); r.Step(0, 0, 30);
            Assert.Equal(6620, r.P2.X);
            Assert.True(r.P1.X < 5800);
            var mid = new Rig().Place(0, 900);
            mid.Step(L); mid.Step(0, 0, 30);
            Assert.True(mid.P2.X > 900); Assert.Equal(0, mid.P1.X);
        }

        [Fact]
        public void FightersCannotWalkThroughEachOtherOrWalls()
        {
            var r = new Rig().Place(0, 900);
            r.Step(Rt, Lf, 60);
            Assert.True(r.P2.X - r.P1.X >= 760);
            r.Step(Lf, Rt, 400);
            Assert.True(r.P1.X >= -7000 + 380 && r.P2.X <= 7000 - 380);
            Assert.True(r.P2.X - r.P1.X <= Rig.Data.T.MaxSeparation);
        }

        [Fact]
        public void JumpArcAndLanding()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(U | Rt, 0, 5);
            Assert.Equal(FState.Air, r.P1.State);
            Assert.True(r.Saw(EventType.Jump));
            int peak = 0;
            r.Until(() => { peak = Math.Max(peak, r.P1.Y); return r.P1.State == FState.Land; }, 100);
            Assert.True(peak > 2000, "jump should clear a standing robot");
            Assert.True(r.P1.X > 2000);
            r.Step(0, 0, 4);
            Assert.Equal(FState.Idle, r.P1.State);
        }

        [Fact]
        public void JumpingAttackIsOverheadAndCrossUpSwitchesFacing()
        {
            var r = new Rig().Place(0, 2600);
            r.Step(U | Rt, D | Rt, 5);
            r.Until(() => r.P1.Vy < 0 && r.P1.Y < 2100, 100, 0, D | Rt);
            r.Step(H, D | Rt);
            r.Step(0, D | Rt, 20);
            Assert.True(r.Saw(EventType.Hit), "crouch block must lose to a jump-in");
        }

        [Fact]
        public void KnockedDownFightersAreInvulnerableUntilTheyGetUp()
        {
            var r = new Rig().Place(0, 800);
            r.Step(L | M);
            Assert.True(r.Until(() => r.P2.State == FState.Knockdown, 200));
            int hp = r.P2.Health;
            r.Place(r.P2.X - 800, r.P2.X);
            r.Step(D | M); r.Step(D, 0, 14);
            Assert.Equal(hp, r.P2.Health);
            Assert.True(r.Until(() => r.P2.State == FState.Idle, 100));
        }

        [Fact]
        public void JuggleLimitMakesAirborneVictimInvulnerable()
        {
            var r = new Rig().Place(0, 900);
            r.P2.State = FState.AirHit; r.P2.Y = 800; r.P2.Juggle = 0;
            r.Step(L); r.Step(0, 0, 5);
            Assert.Equal(970, r.P2.Health);
            Assert.Equal(Rig.Data.T.DefaultJuggle, r.P2.Juggle);

            var lim = new Rig().Place(0, 900);
            lim.P2.State = FState.AirHit; lim.P2.Y = 800; lim.P2.Juggle = Rig.Data.T.JuggleLimit;
            lim.Step(L); lim.Step(0, 0, 5);
            Assert.Equal(1000, lim.P2.Health);
        }

        [Fact]
        public void HitstunDecaysInLongCombos()
        {
            var r = new Rig().Place(0, 900);
            r.Step(L); r.Step(0, 0, 3);
            r.P2.State = FState.HitStun; r.P2.StateTimer = 30; r.P2.ComboHits = 9;
            r.Step();
            Assert.Equal(15 - (10 - Rig.Data.T.HitstunDecayStart), r.P2.StateTimer);
            Assert.Equal(3, 1000 - r.P2.Health);   // 10th hit scales to 10%
        }

        [Fact]
        public void MultiHitSpecialHitsThreeTimes()
        {
            var r = new Rig().Place(0, 1000);
            r.Sim.SetUnlock(0, 4, true);
            r.Step(H | S);
            Assert.Equal("sp4", r.MoveName(0));
            r.Step(0, 0, 80);
            Assert.Equal(3, r.Count(EventType.Hit));
        }

        [Fact]
        public void UppercutIsInvulnerableOnStartup()
        {
            var r = new Rig().Place(0, 900);
            r.Sim.SetUnlock(0, 2, true);
            r.Step(0, L); r.Step(0, 0, 2);
            r.Step(L | S);
            r.Step(0, 0, 30);
            Assert.Equal(1000, r.P1.Health);
            Assert.True(r.P2.Health < 1000);
        }

        [Fact]
        public void FireballTravelsHitsAndIsLimitedToOne()
        {
            var r = new Rig().Place(-5000, 4000);
            r.Step(S); r.Step(0, 0, 44);
            Assert.Equal(1, r.ActorCount("volt.fireball"));
            r.Step(S); r.Step(0, 0, 20);
            Assert.Equal(1, r.ActorCount("volt.fireball"));
            Assert.True(r.Saw(EventType.Fizzle));
            r.Step(0, 0, 60);
            Assert.Equal(940, r.P2.Health);
            Assert.Equal(0, r.ActorCount("volt.fireball"));
            Assert.Equal(0, r.P1.Hitstop);
        }

        [Fact]
        public void OpposingFireballsClash()
        {
            var r = new Rig().Place(-3000, 3000);
            r.Step(S, S); r.Step(0, 0, 80);
            Assert.True(r.Saw(EventType.Clash));
            Assert.Equal(1000, r.P1.Health); Assert.Equal(1000, r.P2.Health);
        }

        [Fact]
        public void SuperFreezesTheScreenThenBeamHitsMultipleTimes()
        {
            var r = new Rig().Place(0, 3000);
            r.Sim.SetMeter(0, 1000);
            r.Step(L | M | H);
            Assert.Equal("super", r.MoveName(0)); Assert.Equal(0, r.P1.Meter);
            Assert.True(r.St.M.SuperFreeze > 0); Assert.True(r.Saw(EventType.SuperFlash));
            int frame = r.P1.MoveFrame;
            r.Step(0, 0, 10);
            Assert.Equal(frame, r.P1.MoveFrame);
            r.Step(0, 0, 120);
            Assert.Equal(6, r.Count(EventType.ActorHit));
            Assert.True(1000 - r.P2.Health > 200);
        }
    }

    public class InputTests
    {
        [Fact]
        public void SingleButtonsGiveStandingCrouchingAndJumpingNormals()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L); Assert.Equal("5L", r.MoveName(0)); r.Step(0, 0, 20);
            r.Step(M); Assert.Equal("5M", r.MoveName(0)); r.Step(0, 0, 30);
            r.Step(H); Assert.Equal("5H", r.MoveName(0)); r.Step(0, 0, 40);
            r.Step(D | L); Assert.Equal("2L", r.MoveName(0)); r.Step(D, 0, 20);
            r.Step(D | M); Assert.Equal("2M", r.MoveName(0)); r.Step(D, 0, 30);
            r.Step(D | H); Assert.Equal("2H", r.MoveName(0)); r.Step(0, 0, 40);
            r.Step(S); Assert.Equal("sp1", r.MoveName(0)); r.Step(0, 0, 150);
            r.Step(U, 0, 12);
            r.Step(M); Assert.Equal("jM", r.MoveName(0));
        }

        [Fact]
        public void PairPressedTogetherBeatsSingles()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L | M);
            Assert.Equal("throw", r.MoveName(0));
            r.Step(0, 0, 40);
            r.Step(L | H);
            Assert.Equal("parry", r.MoveName(0));
            r.Step(0, 0, 50);
            r.Step(M | H);
            Assert.Equal(FState.Dash, r.P1.State);
        }

        [Theory]
        [InlineData(1)] [InlineData(2)]
        public void PairCompletedWithinWindowUpgradesTheStartedNormal(int gap)
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L);
            Assert.Equal("5L", r.MoveName(0));
            if (gap == 2) r.Step(L);
            r.Step(L | M);
            Assert.Equal("throw", r.MoveName(0));
            Assert.Equal(1, r.P1.MoveFrame);
        }

        [Fact]
        public void PressesOutsideTheWindowAreSeparateInputs()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L); r.Step(L, 0, 2);
            r.Step(L | M);                     // M arrives on the 4th frame: too late for a chord
            Assert.True(r.MoveName(0) == "5L", "state " + r.P1.State + " chord " + r.P1.ChordMask + " act " + r.P1.ActChord + " buf " + r.P1.BufMask);
            r.Step(0, 0, 8);
            Assert.Equal("5L", r.MoveName(0));
            Assert.True(r.Until(() => r.P1.State == FState.Idle, 30));
            r.Step(0, 0, 10);
            Assert.Equal(1, r.Count(EventType.MoveStart));   // the late M was a separate press, too early to buffer
        }

        [Fact]
        public void ThreeButtonsBeatPairs()
        {
            var r = new Rig().Place(0, 3000);
            r.Sim.SetMeter(0, 1000);
            r.Step(L | M | H);
            Assert.Equal("super", r.MoveName(0));

            var roll = new Rig().Place(0, 3000);     // plinked one frame apart: L, then M, then H
            roll.Sim.SetMeter(0, 1000);
            roll.Step(L); Assert.Equal("5L", roll.MoveName(0));
            roll.Step(L | M); Assert.Equal("throw", roll.MoveName(0));
            roll.Step(L | M | H); Assert.Equal("super", roll.MoveName(0));

            var dash = new Rig().Place(0, 3000);     // M+H dash upgraded by a late L
            dash.Sim.SetMeter(0, 1000);
            dash.Step(M | H); Assert.Equal(FState.Dash, dash.P1.State);
            dash.Step(L | M | H); Assert.Equal("super", dash.MoveName(0));
        }

        [Fact]
        public void SuperWithoutMeterFallsBackToThePairAndNeverEatsTheInput()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L | M | H);
            Assert.Equal("throw", r.MoveName(0));
            var roll = new Rig().Place(0, 3000);
            roll.Step(L | M); roll.Step(L | M | H);
            Assert.Equal("throw", roll.MoveName(0));
            Assert.Equal(2, roll.P1.MoveFrame);   // not restarted
        }

        [Fact]
        public void LockedSpecialsDoNothingUntilUnlocked()
        {
            foreach (int pair in new[] { L | S, M | S, H | S })
            {
                var r = new Rig().Place(0, 3000);
                r.Step(pair); r.Step(pair);
                Assert.Equal(FState.Idle, r.P1.State);
                Assert.Null(r.MoveName(0));
                Assert.False(r.Saw(EventType.MoveStart));
            }
            var u = new Rig().Place(0, 3000);
            u.Sim.SetUnlock(0, 2, true); u.Sim.SetUnlock(0, 3, true); u.Sim.SetUnlock(0, 4, true);
            u.Step(L | S); Assert.Equal("sp2", u.MoveName(0)); u.Step(0, 0, 80);
            u.Step(M | S); Assert.Equal("sp3", u.MoveName(0)); u.Step(0, 0, 80);
            u.Step(H | S); Assert.Equal("sp4", u.MoveName(0));
        }

        [Fact]
        public void LockedSpecialPairDoesNotFallBackToTheNormalThatStartedIt()
        {
            var r = new Rig().Place(0, 900);
            r.Step(L); Assert.Equal("5L", r.MoveName(0));
            r.Step(L | S);
            Assert.Equal(FState.Idle, r.P1.State);
            r.Step(0, 0, 20);
            Assert.Equal(1000, r.P2.Health);
        }

        [Fact]
        public void DashInputs()
        {
            var r = new Rig().Place(0, 5000);
            r.Step(Lf | M | H);
            Assert.Equal(FState.BackDash, r.P1.State);
            r.Step(0, 0, 30);
            Assert.True(r.P1.X < -1500);
            r.Step(Rt); r.Step(); r.Step(Rt);
            Assert.Equal(FState.Dash, r.P1.State);
            r.Step(0, 0, 30);
            r.Step(Lf); r.Step(); r.Step(Lf);
            Assert.Equal(FState.BackDash, r.P1.State);
            Assert.Equal(1, r.Count(EventType.Dash)); Assert.Equal(2, r.Count(EventType.BackDash));
        }

        [Fact]
        public void HoldingADirectionIsNotADoubleTap()
        {
            var r = new Rig().Place(0, 5000);
            r.Step(Rt, 0, 30);
            Assert.Equal(FState.Idle, r.P1.State);
            Assert.Equal(30 * 55, r.P1.X);
        }

        [Fact]
        public void FiveFrameBufferFiresOnFirstActionableFrame()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(L); r.Step(0, 0, 9);        // frames 1..10 of a 14-frame jab
            r.Step(M);                         // frame 11: 4 frames before recovery ends
            r.Step(0, 0, 3);
            Assert.Equal("5L", r.MoveName(0));
            r.Step();
            Assert.Equal("5M", r.MoveName(0)); Assert.Equal(1, r.P1.MoveFrame);

            var early = new Rig().Place(0, 3000);
            early.Step(L); early.Step(0, 0, 6);
            early.Step(M);                     // frame 8: 7 frames early, outside the buffer
            early.Step(0, 0, 10);
            Assert.Equal(FState.Idle, early.P1.State);
        }

        [Fact]
        public void BufferedInputDuringHitstunComesOutOnRecovery()
        {
            var r = new Rig().Place(0, 900);
            r.Step(L);
            r.Until(() => r.Saw(EventType.Hit), 20);
            r.Until(() => r.P2.State == FState.HitStun && r.P2.StateTimer == 2 && r.P2.Hitstop == 0, 60);
            r.Step(0, M);
            Assert.Null(r.MoveName(1));
            r.Step(0, 0, 4);
            Assert.Equal("5M", r.MoveName(1));
        }

        [Fact]
        public void NoInputIsEatenWhenMashingAlternateButtons()
        {
            var r = new Rig().Place(0, 3000);
            int presses = 0;
            for (int i = 0; i < 40; i++)
            {
                bool wasIdle = r.P1.State == FState.Idle;
                r.Step(L);
                if (wasIdle) { presses++; Assert.Equal("5L", r.MoveName(0)); }
                r.Until(() => r.P1.State == FState.Idle, 40);
            }
            Assert.Equal(40, presses);
            Assert.Equal(40, r.Count(EventType.MoveStart));
        }

        [Fact]
        public void CrouchAndWalkStates()
        {
            var r = new Rig().Place(0, 3000);
            r.Step(D, 0, 3);
            Assert.True(r.P1.Crouching);
            Assert.Equal(1200, r.Sim.Hurtbox(0).Y1);
            r.Step(Lf, 0, 10);
            Assert.False(r.P1.Crouching);
            Assert.Equal(-420, r.P1.X);
        }
    }

    public class DefenseTests
    {
        [Fact]
        public void HoldingBackBlocksMids()
        {
            var r = new Rig().Place(0, 900);
            r.Step(M, Rt); r.Step(0, Rt, 10);
            Assert.True(r.Saw(EventType.Block)); Assert.False(r.Saw(EventType.Hit));
            Assert.Equal(1000, r.P2.Health);
            Assert.Equal(FState.BlockStun, r.P2.State);
            Assert.True(r.P1.Meter > 0);
        }

        [Fact]
        public void LowsMustBeBlockedCrouching()
        {
            var stand = new Rig().Place(0, 900);
            stand.Step(D | M, Rt); stand.Step(D, Rt, 12);
            Assert.True(stand.Saw(EventType.Hit));
            var crouch = new Rig().Place(0, 900);
            crouch.Step(D | M, D | Rt); crouch.Step(D, D | Rt, 12);
            Assert.True(crouch.Saw(EventType.Block)); Assert.False(crouch.Saw(EventType.Hit));
            Assert.True(crouch.P2.Crouching);
        }

        [Fact]
        public void OverheadsMustBeBlockedStanding()
        {
            var crouch = new Rig("mixtest", "volt").Place(0, 900);
            crouch.Step(M, D | Rt); crouch.Step(0, D | Rt, 16);
            Assert.True(crouch.Saw(EventType.Hit));
            var stand = new Rig("mixtest", "volt").Place(0, 900);
            stand.Step(M, Rt); stand.Step(0, Rt, 16);
            Assert.True(stand.Saw(EventType.Block)); Assert.False(stand.Saw(EventType.Hit));
        }

        [Fact]
        public void SpecialsDoChipDamageOnBlockButNormalsDoNot()
        {
            var r = new Rig().Place(0, 2500);
            r.Step(S, Rt); r.Step(0, Rt, 60);
            Assert.True(r.Saw(EventType.Block));
            Assert.Equal(1000 - 7, r.P2.Health);
            var n = new Rig().Place(0, 900);
            n.Step(H, Rt); n.Step(0, Rt, 20);
            Assert.Equal(1000, n.P2.Health);
        }

        [Fact]
        public void CannotBlockInTheAirOrWhileAttacking()
        {
            var r = new Rig().Place(0, 900);
            r.Step(0, H | Rt);
            r.Step(L, Rt); r.Step(0, Rt, 6);
            Assert.True(r.Saw(EventType.Hit));
        }

        [Fact]
        public void ThrowGrabsDamagesAndKnocksDown()
        {
            var r = new Rig().Place(0, 800);
            r.Step(L | M);
            r.Step(0, 0, 5);
            Assert.True(r.Saw(EventType.Grab));
            Assert.Equal(FState.Thrown, r.P2.State); Assert.Equal(FState.Throwing, r.P1.State);
            r.Step(0, 0, 60);
            Assert.True(r.Saw(EventType.ThrowHit));
            Assert.Equal(880, r.P2.Health);
            Assert.True(r.Until(() => r.P2.State == FState.Knockdown, 100));
            Assert.True(r.Until(() => r.P1.State == FState.Idle && r.P2.State == FState.Idle, 200));
        }

        [Fact]
        public void ThrowBeatsBlocking()
        {
            var r = new Rig().Place(0, 760);
            r.Step(L | M, D | Rt); r.Step(0, D | Rt, 60);
            Assert.Equal(880, r.P2.Health);
        }

        [Fact]
        public void ThrowTechAfterBeingGrabbed()
        {
            var r = new Rig().Place(0, 800);
            r.Step(L | M);
            r.Until(() => r.Saw(EventType.Grab), 20);
            r.Step(0, 0, 3);
            r.Step(0, L | M);
            r.Step(0, 0, 60);
            Assert.True(r.Saw(EventType.Tech)); Assert.False(r.Saw(EventType.ThrowHit));
            Assert.Equal(1000, r.P2.Health);
            Assert.True(r.P2.X - r.P1.X > 900);
            Assert.Equal(FState.Idle, r.P1.State); Assert.Equal(FState.Idle, r.P2.State);
        }

        [Fact]
        public void ThrowTechDuringTheOpponentsThrowStartup()
        {
            var r = new Rig().Place(0, 800);
            r.Step(L | M); r.Step();
            r.Step(0, L | M);
            r.Step(0, 0, 60);
            Assert.True(r.Saw(EventType.Tech));
            Assert.Equal(1000, r.P2.Health); Assert.Equal(1000, r.P1.Health);
        }

        [Fact]
        public void LateTechFails()
        {
            var r = new Rig().Place(0, 800);
            r.Step(L | M);
            r.Until(() => r.Saw(EventType.Grab), 20);
            r.Step(0, 0, 15);
            r.Step(0, L | M);
            r.Step(0, 0, 60);
            Assert.False(r.Saw(EventType.Tech));
            Assert.Equal(880, r.P2.Health);
        }

        [Fact]
        public void ThrowWhiffsOnJumpingAndHitstunnedOpponents()
        {
            var air = new Rig().Place(0, 800);
            air.Step(0, U, 6);
            air.Step(L | M, U); air.Step(0, 0, 10);
            Assert.False(air.Saw(EventType.Grab));

            var stun = new Rig().Place(0, 800);
            stun.Step(M);
            stun.Until(() => stun.Saw(EventType.Hit), 20);
            stun.P1.State = FState.Idle; stun.P1.Move = -1; stun.P1.Hitstop = 0; stun.P2.Hitstop = 0; stun.P2.StateTimer = 30; stun.P2.PushVx = 0;
            stun.Step(L | M); stun.Step(0, 0, 8);
            Assert.False(stun.Saw(EventType.Grab));
        }

        [Fact]
        public void ParryStopsAStrikeAndGivesBigAdvantage()
        {
            var r = new Rig().Place(0, 900);
            r.Step(0, M); r.Step(0, 0, 2);
            r.Step(L | H);
            Assert.Equal("parry", r.MoveName(0));
            r.Step(0, 0, 4);
            Assert.True(r.Saw(EventType.Parry)); Assert.False(r.Saw(EventType.Hit));
            Assert.Equal(1000, r.P1.Health);
            Assert.Equal(FState.Stunned, r.P2.State);
            Assert.Equal(Rig.Data.T.ParryMeter, r.P1.Meter);
            int f1 = -1, f2 = -1;
            for (int i = 0; i < 80 && f2 < 0; i++)
            {
                r.Step();
                if (f1 < 0 && r.P1.State == FState.Idle) f1 = r.St.M.Frame;
                if (f2 < 0 && r.P2.State == FState.Idle) f2 = r.St.M.Frame;
            }
            Assert.True(f2 - f1 >= 18, "parry should leave the defender at least +18");
        }

        [Fact]
        public void ParryDestroysProjectiles()
        {
            var r = new Rig().Place(0, 2500);
            r.Step(0, S);
            r.Until(() => r.ActorCount("volt.fireball") == 1 && r.St.A.First(a => a.Active).X < 900, 100);
            r.Step(L | H); r.Step(0, 0, 10);
            Assert.True(r.Saw(EventType.Parry));
            Assert.Equal(1000, r.P1.Health); Assert.Equal(0, r.ActorCount("volt.fireball"));
        }

        [Fact]
        public void WhiffedParryHasLongPunishableRecovery()
        {
            var r = new Rig().Place(0, 900);
            r.Step(L | H);
            r.Step(0, 0, 12);
            Assert.Equal("parry", r.MoveName(0));
            r.Step(0, M); r.Step(0, 0, 8);
            Assert.True(r.Saw(EventType.Hit));
            Assert.Equal(38, r.Def("volt", "parry").Total);
        }

        [Fact]
        public void ThrowBeatsParry()
        {
            var r = new Rig().Place(0, 800);
            r.Step(L | H, L | M); r.Step(0, 0, 60);
            Assert.True(r.Saw(EventType.Grab)); Assert.False(r.Saw(EventType.Parry));
            Assert.Equal(880, r.P1.Health);
        }

        [Fact]
        public void BackDashHasStartupInvulnerability()
        {
            var r = new Rig().Place(0, 900);
            r.Step(0, L); r.Step(0, 0, 2);
            r.Step(Lf | M | H); r.Step(0, 0, 10);
            Assert.Equal(1000, r.P1.Health);
        }
    }

    public class ComboTests
    {
        static void Chain(Rig r, params int[] buttons)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                r.Step(buttons[i]);
                int want = i + 1;
                Assert.True(r.Until(() => r.Count(EventType.Hit) >= want, 40), "hit " + want + " did not connect");
            }
        }

        [Fact]
        public void LightMediumHeavyChainIsATrueCombo()
        {
            var r = new Rig().Place(0, 800);
            Chain(r, L, M, H);
            Assert.Equal(3, r.P2.ComboHits);
            var hits = r.Log.Where(e => e.Type == EventType.Hit).Select(e => e.B).ToArray();
            Assert.Equal(new[] { 30, 55, 68 }, hits);     // third hit scaled to 80%
            Assert.Equal(1000 - 153, r.P2.Health);
        }

        [Fact]
        public void ChainsOnlyGoUpInStrengthAndNeedContact()
        {
            var r = new Rig().Place(0, 800);
            Chain(r, H);
            r.Step(L); r.Step(0, 0, 14);
            Assert.Equal("5H", r.MoveName(0));

            var whiff = new Rig().Place(0, 3000);
            whiff.Step(L); whiff.Step(0, 0, 2); whiff.Step(0, 0, 3); whiff.Step(M); whiff.Step(0, 0, 2);
            Assert.Equal("5L", whiff.MoveName(0));
        }

        [Fact]
        public void ChainsWorkOnBlock()
        {
            var r = new Rig().Place(0, 800);
            r.Step(L, Rt);
            r.Until(() => r.Saw(EventType.Block), 20, 0, Rt);
            r.Step(M, Rt); r.Step(0, Rt, 8);
            Assert.Equal("5M", r.MoveName(0));
        }

        [Fact]
        public void NormalsCancelIntoSpecialsOnHitAndBlock()
        {
            var r = new Rig().Place(0, 800);
            Chain(r, M);
            r.Step(S); r.Step(0, 0, 12);
            Assert.Equal("sp1", r.MoveName(0));
            var b = new Rig().Place(0, 800);
            b.Step(M, Rt);
            b.Until(() => b.Saw(EventType.Block), 20, 0, Rt);
            b.Step(S, Rt); b.Step(0, Rt, 12);
            Assert.Equal("sp1", b.MoveName(0));
        }

        [Fact]
        public void SpecialsDoNotCancelIntoSpecialsWithoutCancelCircuit()
        {
            var r = new Rig().Place(0, 2400);
            r.Sim.SetUnlock(0, 3, true);
            r.Step(M | S);
            Assert.True(r.Until(() => r.Saw(EventType.Hit), 40));
            r.Step(S); r.Step(0, 0, 10);
            Assert.Equal("sp3", r.MoveName(0));
        }

        [Fact]
        public void SpecialCancelsIntoSuper()
        {
            var r = new Rig().Place(0, 2400);
            r.Sim.SetUnlock(0, 3, true); r.Sim.SetMeter(0, 1000);
            r.Step(M | S);
            Assert.True(r.Until(() => r.Saw(EventType.Hit), 40));
            r.Step(L | M | H); r.Step(0, 0, 14);
            Assert.Equal("super", r.MoveName(0));
        }

        [Fact]
        public void LauncherThenJuggleEndsInKnockdown()
        {
            var r = new Rig().Place(0, 800);
            r.Sim.SetUnlock(0, 2, true);
            r.Step(L | S);
            Assert.True(r.Until(() => r.P2.State == FState.AirHit, 20));
            Assert.True(r.Until(() => r.P2.State == FState.Knockdown, 200));
            Assert.True(r.Saw(EventType.Knockdown));
            Assert.True(r.Until(() => r.P2.State == FState.Getup, 60));
            Assert.True(r.Until(() => r.P2.State == FState.Idle, 60));
        }
    }
}
