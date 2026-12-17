using System;
using System.Linq;
using ScrapCircuit.Sim;
using Xunit;
using static ScrapCircuit.Tests.Rig;

namespace ScrapCircuit.Tests
{
    public class UpgradeTests
    {
        static Rig With(Upgrade u, int x0 = 0, int x1 = 900, string r0 = "volt", string r1 = "volt")
        {
            var r = new Rig(r0, r1).Place(x0, x1);
            r.Sim.SetUpgrade(0, u, true);
            return r;
        }

        static void Hit(Rig r, int button, int want)
        {
            r.Step(button);
            Assert.True(r.Until(() => r.Count(EventType.Hit) >= want, 40), "hit " + want + " did not connect");
        }

        [Fact]
        public void RocketBoostersGiveOneAirDashPerJump()
        {
            var no = new Rig().Place(0, 5000);
            no.Step(U, 0, 15); no.Step(M | H);
            Assert.Equal(FState.Air, no.P1.State);

            var r = With(Upgrade.RocketBoosters, 0, 5000);
            r.Step(U, 0, 15);
            int x = r.P1.X, y = r.P1.Y;
            r.Step(M | H);
            Assert.Equal(FState.AirDash, r.P1.State);
            r.Step(0, 0, 11);
            Assert.Equal(y, r.P1.Y);
            Assert.True(r.P1.X - x >= 150 * 11);
            r.Step(0, 0, 3);
            r.Step(M | H); r.Step();
            Assert.NotEqual(FState.AirDash, r.P1.State);   // only one per jump
            Assert.Equal(1, r.Count(EventType.AirDash));
            r.Until(() => r.P1.State == FState.Idle, 100);
            r.Step(U | Lf, 0, 15); r.Step(Lf | M | H);
            Assert.Equal(FState.AirDash, r.P1.State);
            Assert.True(r.P1.Vx < 0);
        }

        [Fact]
        public void GrappleClawPullsTheOpponentIn()
        {
            var no = new Rig().Place(0, 3000);
            no.Step(M | H | S);
            Assert.NotEqual("grapple", no.MoveName(0));

            var r = With(Upgrade.GrappleClaw, 0, 3000);
            r.Step(M | H | S);
            Assert.Equal("grapple", r.MoveName(0));
            r.Step(0, 0, 70);
            Assert.True(r.Saw(EventType.Hit));
            Assert.InRange(r.P2.X, 760, 1300);
            Assert.Equal(970, r.P2.Health);
        }

        [Fact]
        public void EmpBurstCostsHalfMeterAndBlastsAway()
        {
            var r = With(Upgrade.EmpBurst, 0, 900);
            r.Step(L | M | S);
            Assert.Equal("throw", r.MoveName(0));      // no meter: falls back to the L+M pair
            var e = With(Upgrade.EmpBurst, 0, 900);
            e.Sim.SetMeter(0, 700);
            e.Step(L | M | S);
            Assert.Equal("emp", e.MoveName(0));
            Assert.Equal(200, e.P1.Meter);
            e.Step(0, 0, 50);
            Assert.True(e.P2.X > 2000);
            Assert.True(e.P2.Health < 1000);
        }

        [Fact]
        public void EmpBurstErasesProjectiles()
        {
            var r = With(Upgrade.EmpBurst, 0, 2500);
            r.Sim.SetMeter(0, 1000);
            r.Step(0, S);
            r.Until(() => r.ActorCount("volt.fireball") == 1 && r.St.A.First(a => a.Active).X < 1500, 100);
            r.Step(L | M | S); r.Step(0, 0, 20);
            Assert.Equal(0, r.ActorCount("volt.fireball"));
            Assert.Equal(1000, r.P1.Health);
        }

        [Fact]
        public void ShockwaveStompSendsALowGroundWave()
        {
            var no = new Rig().Place(0, 3000);
            no.Step(D | M | H);
            Assert.Equal(FState.Dash, no.P1.State);

            var r = With(Upgrade.ShockwaveStomp, 3000, 6620);
            r.Step(D | M | H, Rt);
            Assert.Equal("stomp", r.MoveName(0));
            r.Step(0, Rt, 70);                         // standing guard loses to the low wave
            Assert.Equal(1, r.Count(EventType.Hit));
            Assert.Equal(945, r.P2.Health);

            var c = With(Upgrade.ShockwaveStomp, 3000, 6620);
            c.Step(D | M | H, D | Rt); c.Step(0, D | Rt, 70);
            Assert.True(c.Saw(EventType.Block)); Assert.False(c.Saw(EventType.Hit));
        }

        [Fact]
        public void TurretDeploysFiresAndIsLimitedToOne()
        {
            var no = new Rig().Place(0, 4000);
            no.Step(D | L | H);
            Assert.Equal("parry", no.MoveName(0));

            var r = With(Upgrade.Turret, 0, 4000);
            r.Step(D | L | H);
            Assert.Equal("turret", r.MoveName(0));
            r.Step(0, 0, 45);
            Assert.Equal(1, r.ActorCount(ActorKind.Turret));
            r.Step(0, 0, 200);
            Assert.True(r.P2.Health < 1000, "turret shot should have hit");
            int firstId = r.St.A.First(a => a.Active && Rig.Data.Actors[a.Def].Kind == ActorKind.Turret).Id;
            r.Step(Rt, 0, 20);
            r.Step(D | L | H); r.Step(0, 0, 45);
            Assert.Equal(1, r.ActorCount(ActorKind.Turret));
            Assert.NotEqual(firstId, r.St.A.First(a => a.Active && Rig.Data.Actors[a.Def].Kind == ActorKind.Turret).Id);
        }

        [Fact]
        public void TurretCanBeDestroyed()
        {
            var r = With(Upgrade.Turret, 0, 2200);
            r.Step(D | L | H); r.Step(0, 0, 45);
            Assert.Equal(1, r.ActorCount(ActorKind.Turret));
            r.Step(0, Lf, 10);
            r.Step(0, D | M); r.Step(0, D, 20);
            Assert.Equal(0, r.ActorCount(ActorKind.Turret));
        }

        [Fact]
        public void ChainLinkAddsAFourthFinishingHit()
        {
            var no = new Rig().Place(0, 800);
            Hit(no, L, 1); Hit(no, M, 2); Hit(no, H, 3);
            no.Step(H); no.Step(0, 0, 14);
            Assert.Equal("5H", no.MoveName(0));

            var r = With(Upgrade.ChainLink, 0, 800);
            Hit(r, L, 1); Hit(r, M, 2); Hit(r, H, 3);
            r.Step(H);
            Assert.True(r.Until(() => r.MoveName(0) == "chain4", 20), "finisher did not start");
            Assert.True(r.Until(() => r.Count(EventType.Hit) == 4, 30), "finisher did not connect");
            Assert.Equal(4, r.P2.ComboHits);
            Assert.Equal(FState.AirHit, r.P2.State);
        }

        [Fact]
        public void ChainLinkFinisherNeedsTheFullChain()
        {
            var r = With(Upgrade.ChainLink, 0, 800);
            Hit(r, H, 1);
            r.Step(H); r.Step(0, 0, 14);
            Assert.Equal("5H", r.MoveName(0));
        }

        [Fact]
        public void LauncherModMakesCrouchingHeavyLaunch()
        {
            var no = new Rig().Place(0, 800);
            no.Step(D | H); no.Until(() => no.Saw(EventType.Hit), 30, D);
            Assert.Equal(FState.HitStun, no.P2.State);

            var r = With(Upgrade.LauncherMod, 0, 800);
            r.Step(D | H); r.Until(() => r.Saw(EventType.Hit), 30, D);
            Assert.Equal(FState.AirHit, r.P2.State);
            int peak = 0;
            r.Until(() => { peak = Math.Max(peak, r.P2.Y); return r.P2.State == FState.Knockdown; }, 200);
            Assert.True(peak > 1200, "launch should be high enough to juggle");
        }

        [Fact]
        public void LauncherModEnablesAJuggleFollowUp()
        {
            var r = With(Upgrade.LauncherMod, 0, 800);
            r.Step(D | H); r.Until(() => r.Saw(EventType.Hit), 30, D);
            r.Until(() => r.P1.State == FState.Idle, 60);
            r.Step(H);
            Assert.True(r.Until(() => r.Count(EventType.Hit) == 2, 40), "follow-up should juggle");
            Assert.Equal(2, r.P2.ComboHits);
        }

        [Fact]
        public void WallSplatBouncesNearTheWallOncePerCombo()
        {
            var no = new Rig().Place(5600, 6400);
            Hit(no, H, 1);
            Assert.False(no.Saw(EventType.WallSplat));

            var r = With(Upgrade.WallSplat, 5600, 6400);
            Hit(r, H, 1);
            Assert.True(r.Saw(EventType.WallSplat));
            Assert.Equal(FState.AirHit, r.P2.State);
            Assert.True(r.P2.Vx < 0, "bounces back toward the attacker");
            r.Until(() => r.P1.State == FState.Idle, 60);
            Hit(r, H, 2);
            Assert.Equal(1, r.Count(EventType.WallSplat));

            var mid = With(Upgrade.WallSplat, 0, 800);
            Hit(mid, H, 1);
            Assert.False(mid.Saw(EventType.WallSplat));
            var light = With(Upgrade.WallSplat, 5600, 6400);
            Hit(light, L, 1);
            Assert.False(light.Saw(EventType.WallSplat));
        }

        [Fact]
        public void CancelCircuitAllowsOneSpecialToSpecialCancelPerCombo()
        {
            var r = With(Upgrade.CancelCircuit, 0, 2400);
            r.Sim.SetUnlock(0, 3, true); r.Sim.SetUnlock(0, 2, true);
            r.Step(M | S);
            Assert.True(r.Until(() => r.Saw(EventType.Hit), 40));
            r.Step(L | S);
            Assert.True(r.Until(() => r.MoveName(0) == "sp2", 20));
            Assert.True(r.P1.CancelCircuitUsed);
            Assert.True(r.Until(() => r.Count(EventType.Hit) == 2, 20));
            r.Step(S); r.Step(0, 0, 14);
            Assert.Equal("sp2", r.MoveName(0));        // second cancel in the same combo is refused
            Assert.True(r.Until(() => r.P1.State == FState.Idle, 200));
            r.Step();
            Assert.False(r.P1.CancelCircuitUsed);
        }

        [Fact]
        public void EchoStrikeRepeatsEveryThirdHit()
        {
            var r = With(Upgrade.EchoStrike, 0, 800);
            Hit(r, L, 1); Hit(r, M, 2);
            Assert.Equal(0, r.ActorCount(ActorKind.Echo));
            Hit(r, H, 3);
            Assert.Equal(1, r.ActorCount(ActorKind.Echo));
            Assert.True(r.Until(() => r.Count(EventType.Hit) == 4, 60));
            Assert.Equal(4, r.P2.ComboHits);
            var hits = r.Log.Where(e => e.Type == EventType.Hit).Select(e => e.B).ToArray();
            Assert.Equal(Fx.Max(1, Fx.Permille(85 / 2, 700)), hits[3]);     // half of the 3rd hit's base damage, scaled as hit 4
            r.Step(0, 0, 60);
            Assert.Equal(0, r.ActorCount(ActorKind.Echo));
        }

        [Fact]
        public void OverclockIsFasterButTakesMoreDamage()
        {
            var r = With(Upgrade.Overclock, 0, 6000);
            r.Step(Rt, 0, 40);
            Assert.Equal(55 * 50, r.P1.X);
            var a = With(Upgrade.Overclock, 0, 3000);
            a.Step(H);
            int frames = 0;
            a.Until(() => { frames++; return a.P1.State == FState.Idle; }, 60);
            Assert.True(frames < 34 && frames >= 26, "5H should recover about 25% sooner, took " + frames);

            var d = new Rig().Place(0, 900);
            d.Sim.SetUpgrade(1, Upgrade.Overclock, true);
            d.Step(L); d.Step(0, 0, 8);
            Assert.Equal(1000 - 36, d.P2.Health);
        }

        [Fact]
        public void OverclockNeverSkipsActiveFrames()
        {
            for (int offset = 0; offset < 4; offset++)
            {
                var r = With(Upgrade.Overclock, 0, 900);
                r.Step(0, 0, offset);
                r.Step(L); r.Step(0, 0, 10);
                Assert.Equal(970, r.P2.Health);
            }
        }

        [Fact]
        public void RicochetCoreBouncesOnceAndCanHitItsOwner()
        {
            var no = new Rig().Place(5500, 6200);
            no.P2.Invuln = 1000;
            no.Step(S); no.Step(0, 0, 80);
            Assert.Equal(1000, no.P1.Health); Assert.False(no.Saw(EventType.ActorBounce));

            var r = With(Upgrade.RicochetCore, 5500, 6200);
            r.P2.Invuln = 1000;
            r.Step(S); r.Step(0, 0, 80);
            Assert.Equal(1, r.Count(EventType.ActorBounce));
            Assert.Equal(940, r.P1.Health);

            var far = With(Upgrade.RicochetCore, 6000, 6600);
            far.P2.Invuln = 1000;
            far.Step(S); far.Step(0, 0, 14);
            far.P1.X = -6000;                        // owner out of the way: it must not bounce a second time
            far.Step(0, 0, 200);
            Assert.Equal(1, far.Count(EventType.ActorBounce));
            Assert.Equal(0, far.ActorCount("volt.fireball"));
        }

        [Fact]
        public void MagnetArmsPullOnHitInBothDirections()
        {
            var r = With(Upgrade.MagnetArms, 0, 1000);
            r.Step(M); r.Step(0, 0, 40);
            Assert.True(r.P2.X < 1000, "opponent is pulled toward the attacker");
            var d = With(Upgrade.MagnetArms, 0, 1000);
            d.Step(0, M); d.Step(0, 0, 40);
            Assert.True(d.P1.X > 0, "the magnet owner is pulled toward whoever hits them");
            var plain = new Rig().Place(0, 1000);
            plain.Step(M); plain.Step(0, 0, 40);
            Assert.True(plain.P2.X > 1000);
        }

        [Fact]
        public void BerserkerPlatingArmorsAttacksButCannotBlock()
        {
            var r = With(Upgrade.BerserkerPlating, 0, 900);
            r.Step(H); r.Step(0, 0, 3);
            r.Step(0, L);
            r.Step(0, 0, 30);
            Assert.Equal(1, r.Count(EventType.ArmorHit));
            Assert.Equal(970, r.P1.Health);
            Assert.Equal(915, r.P2.Health);          // the armored heavy still landed

            var two = With(Upgrade.BerserkerPlating, 0, 900);
            two.Sim.SetUnlock(1, 4, true);
            two.Step(H, H | S); two.Step(0, 0, 40);
            Assert.Equal(1, two.Count(EventType.ArmorHit));   // only one hit is absorbed

            var b = With(Upgrade.BerserkerPlating, 0, 900);
            b.Step(Lf, L); b.Step(Lf, 0, 8);
            Assert.True(b.Saw(EventType.Hit)); Assert.False(b.Saw(EventType.Block));
        }

        [Fact]
        public void ArmorDoesNotStopThrowsOrSupers()
        {
            var r = With(Upgrade.BerserkerPlating, 0, 800);
            r.Step(H, L | M); r.Step(0, 0, 60);
            Assert.True(r.Saw(EventType.Grab));
            var s = With(Upgrade.BerserkerPlating, 0, 2500);
            s.Sim.SetMeter(1, 1000);
            s.Step(0, L | M | H);
            s.Until(() => s.St.M.SuperFreeze == 0 && s.P2.MoveFrame >= 6, 100);
            s.Step(H); s.Step(0, 0, 80);
            Assert.False(s.Saw(EventType.ArmorHit));
            Assert.True(s.P1.Health < 800);
        }

        [Fact]
        public void SelfDestructExplodesOnKoAndDamageCarriesToNextRound()
        {
            var r = new Rig(training: false);
            r.SkipIntro(); r.Place(0, 900);
            r.Sim.SetUpgrade(1, Upgrade.SelfDestruct, true);
            r.P2.Health = 1;
            r.Step(L);
            Assert.True(r.Until(() => r.St.M.Phase == Phase.KO, 30));
            Assert.Equal(1, r.ActorCount(ActorKind.Explosion));
            Assert.True(r.Until(() => r.St.M.Phase == Phase.RoundEnd, 400));
            Assert.Equal(1, r.P1.Wins); Assert.Equal(0, r.P2.Wins);     // the KO still counts
            Assert.Equal(1000, r.P1.Health);
            Assert.Equal(250, r.P1.CarryDamage);
            r.Until(() => r.St.M.Phase == Phase.CardPick, 400);
            r.Step(0, 0, 25); r.Step(0, L);
            Assert.Equal(750, r.P1.Health);
            Assert.Equal(0, r.P1.CarryDamage);
        }

        [Fact]
        public void SelfDestructCanBeBlocked()
        {
            var r = new Rig(training: false);
            r.SkipIntro(); r.Place(0, 900);
            r.Sim.SetUpgrade(1, Upgrade.SelfDestruct, true);
            r.P2.Health = 1;
            r.Step(L);
            r.Until(() => r.St.M.Phase == Phase.RoundEnd, 400, Lf);
            Assert.True(r.Saw(EventType.Block));
            Assert.Equal(0, r.P1.CarryDamage);
            Assert.Equal(1, r.P1.Wins);
        }

        [Fact]
        public void UpgradeInputsAreUniqueAndDocumented()
        {
            var inputs = Rig.Data.Upgrades.Where(u => u.Category == "move").Select(u => u.Input).ToList();
            Assert.Equal(5, inputs.Count);
            Assert.Equal(5, inputs.Distinct().Count());
            Assert.All(inputs, i => Assert.False(string.IsNullOrEmpty(i)));
            Assert.All(Rig.Data.Upgrades.Where(u => u.Category == "wild"), u => Assert.False(string.IsNullOrEmpty(u.Downside)));
        }
    }

    /// <summary>Engine features the other five robots need, driven by two small test robots.</summary>
    public class EngineFeatureTests
    {
        [Fact]
        public void DroneDeploysAutoFiresAndCanBeDestroyed()
        {
            var r = new Rig("hivetest", "volt").Place(0, 3000);
            r.Step(S); r.Step(0, 0, 14);
            Assert.Equal(1, r.ActorCount(ActorKind.Drone));
            var drone = r.St.A.First(a => a.Active);
            Assert.Equal(1200, drone.X); Assert.Equal(1400, drone.Y);
            r.Step(0, 0, 150);
            Assert.True(r.P2.Health < 1000, "drone auto-fire should hit");
            r.Place(0, 1900);
            r.Step(0, L); r.Step(0, 0, 10);
            Assert.Equal(0, r.ActorCount(ActorKind.Drone));
            Assert.True(r.P1.DroneRebuild > 250);
            r.Until(() => r.P1.State == FState.Idle, 60);
            r.Log.Clear();
            r.Step(S); r.Step(0, 0, 40);
            Assert.True(r.Saw(EventType.Fizzle));
            Assert.Equal(0, r.ActorCount(ActorKind.Drone));
            r.Step(0, 0, 300);
            r.Step(S); r.Step(0, 0, 40);
            Assert.Equal(1, r.ActorCount(ActorKind.Drone));
        }

        [Fact]
        public void DroneAttackRecallSwapAndReposition()
        {
            var r = new Rig("hivetest", "volt").Place(0, 4000);
            for (int n = 2; n <= 4; n++) r.Sim.SetUnlock(0, n, true);
            r.Step(L | S); r.Step(0, 0, 30);
            Assert.True(r.Saw(EventType.Fizzle));              // no drone yet
            r.Step(S); r.Step(0, 0, 40);
            r.Step(L | S); r.Step(0, 0, 60);
            Assert.Equal(950, r.P2.Health);                    // drone dive hit (sting shots have not fired yet or missed)
            r.Until(() => r.St.A.Any(a => a.Active && a.Mode == GameSim.DroneHover && Rig.Data.Actors[a.Def].Kind == ActorKind.Drone), 100);
            int droneX = r.St.A.First(a => a.Active && Rig.Data.Actors[a.Def].Kind == ActorKind.Drone).X;
            r.Until(() => r.P1.State == FState.Idle, 60);
            r.Step(H | S); r.Step(0, 0, 12);
            Assert.Equal(droneX, r.Log.Last(e => e.Type == EventType.Teleport).A);
            Assert.InRange(r.P1.X, droneX - 400, droneX + 400);   // may be nudged by body collision
            r.Until(() => r.P1.State == FState.Idle, 60);
            r.Step(S); r.Step(0, 0, 60);                       // S with a drone out repositions it
            var d = r.St.A.First(a => a.Active && Rig.Data.Actors[a.Def].Kind == ActorKind.Drone);
            Assert.InRange(d.X, Fx.Clamp(r.P1.X + r.P1.Facing * 1200, -6700, 6700) - 400, Fx.Clamp(r.P1.X + r.P1.Facing * 1200, -6700, 6700) + 400);
            r.Until(() => r.P1.State == FState.Idle, 60);
            r.Step(M | S);
            Assert.True(r.Until(() => r.ActorCount(ActorKind.Drone) == 0, 200));
            Assert.InRange(r.P1.DroneRebuild, 1, 60);
        }

        [Fact]
        public void MineArmsThenExplodesOnProximity()
        {
            var r = new Rig("mixtest", "volt").Place(0, 4000);
            r.Step(S); r.Step(0, 0, 60);
            Assert.Equal(1, r.ActorCount(ActorKind.Mine));
            Assert.Equal(GameSim.MineArmed, r.St.A.First(a => a.Active).Mode);
            r.Step(0, Lf, 60);
            Assert.True(r.Saw(EventType.ActorHit));
            Assert.Equal(920, r.P2.Health);
            Assert.Equal(0, r.ActorCount(ActorKind.Mine));
        }

        [Fact]
        public void MineIsReplacedWhenASecondIsPlaced()
        {
            var r = new Rig("mixtest", "volt").Place(0, 6000);
            r.Step(S); r.Step(0, 0, 40);
            r.Step(Rt, 0, 20);
            r.Step(S); r.Step(0, 0, 40);
            Assert.Equal(1, r.ActorCount(ActorKind.Mine));
        }

        [Fact]
        public void TeleportBehindSwitchesSides()
        {
            var r = new Rig("mixtest", "volt").Place(0, 2000);
            r.Sim.SetUnlock(0, 2, true);
            r.Step(L | S); r.Step(0, 0, 12);
            Assert.Equal(2800, r.P1.X);
            Assert.Equal(-1, r.P1.Facing);
            Assert.True(r.Saw(EventType.Teleport));
            var wall = new Rig("mixtest", "volt").Place(4000, 6400);
            wall.Sim.SetUnlock(0, 2, true);
            wall.Step(L | S); wall.Step(0, 0, 12);
            Assert.True(wall.P1.X < 6400);                     // no room behind: appears in front
        }

        [Fact]
        public void CounterStanceTriggersOnStrikes()
        {
            var r = new Rig("mixtest", "volt").Place(0, 900);
            r.Sim.SetUnlock(0, 3, true);
            r.Step(M | S); r.Step(0, 0, 6);
            r.Step(0, M); r.Step(0, 0, 40);
            Assert.True(r.Saw(EventType.Counter));
            Assert.Equal(900, r.P1.Health);
            Assert.Equal(900, r.P2.Health);
            var whiff = new Rig("mixtest", "volt").Place(0, 900);
            whiff.Sim.SetUnlock(0, 3, true);
            whiff.Step(M | S); whiff.Step(0, 0, 30);
            whiff.Step(0, H); whiff.Step(0, 0, 20);
            Assert.True(whiff.P1.Health < 900, "counter stance must be punishable after its window");
        }

        [Fact]
        public void FeintCancelsAMoveDuringStartup()
        {
            var r = new Rig("mixtest", "volt").Place(0, 900);
            r.Sim.SetUnlock(0, 4, true);
            r.Step(H); r.Step(0, 0, 6);
            Assert.Equal("5H", r.MoveName(0));
            r.Step(H | S);
            Assert.Equal("sp4", r.MoveName(0));
            r.Step(0, 0, 13);
            Assert.Equal(FState.Idle, r.P1.State);
            Assert.Equal(1000, r.P2.Health);
            var late = new Rig("mixtest", "volt").Place(0, 3000);
            late.Sim.SetUnlock(0, 4, true);
            late.Step(H); late.Step(0, 0, 16);
            late.Step(H | S); late.Step();
            Assert.Equal("5H", late.MoveName(0));              // too late: already active
        }

        [Fact]
        public void CommandGrabSuperCannotBeTeched()
        {
            var r = new Rig("mixtest", "volt").Place(0, 800);
            r.Sim.SetMeter(0, 1000);
            r.Step(L | M | H);
            for (int i = 0; i < 100; i++) r.Step(0, i % 2 == 0 ? (L | M) : 0);
            Assert.True(r.Saw(EventType.Grab) || r.P2.Health == 1000);
            var still = new Rig("mixtest", "volt").Place(0, 800);
            still.Sim.SetMeter(0, 1000);
            still.Step(L | M | H);
            still.Until(() => still.Saw(EventType.Grab), 80);
            for (int i = 0; i < 12; i++) still.Step(0, i % 2 == 0 ? (L | M) : 0);
            still.Step(0, 0, 80);
            Assert.False(still.Saw(EventType.Tech));
            Assert.Equal(700, still.P2.Health);
        }

        [Fact]
        public void RunningGrabTravelsThenGrabs()
        {
            var r = new Rig("mixtest", "volt").Place(0, 2600);
            r.Step(L | M); r.Step(0, 0, 40);
            Assert.True(r.Saw(EventType.Grab));
            Assert.True(r.P1.X > 1000);
            r.Step(0, 0, 60);
            Assert.Equal(850, r.P2.Health);
        }

        [Fact]
        public void PerMoveArmorAbsorbsOneHit()
        {
            var r = new Rig("mixtest", "volt").Place(0, 900);
            r.Step(H); r.Step(0, 0, 3);
            r.Step(0, L); r.Step(0, 0, 30);
            Assert.Equal(1, r.Count(EventType.ArmorHit));
            Assert.Equal(870, r.P1.Health);
            Assert.Equal(910, r.P2.Health);
        }

        [Fact]
        public void SlideIsLowAndKnocksDown()
        {
            var r = new Rig("mixtest", "volt").Place(0, 2000);
            r.Step(D | M, Rt); r.Step(0, Rt, 30);
            Assert.True(r.Saw(EventType.Hit));
            Assert.True(r.Until(() => r.P2.State == FState.Knockdown, 60));
        }

        [Fact]
        public void ArcShotFliesInAnArcAndExplodesOnTheGround()
        {
            var r = new Rig("mixtest", "volt").Place(0, 6000);
            r.Step(D | H); r.Step(D, 0, 12);
            Assert.Equal(1, r.ActorCount(ActorKind.Arc));
            int peak = 0;
            r.Until(() => { foreach (var a in r.St.A) if (a.Active) peak = Math.Max(peak, a.Y); return r.ActorCount(ActorKind.Arc) == 0; }, 200);
            Assert.True(peak > 2200);
            Assert.Equal(1, r.ActorCount(ActorKind.Explosion));
        }

        [Fact]
        public void OnlyDefinedSpecialsAreOfferedAsUnlockCards()
        {
            var robot = Rig.Data.Robots[Rig.Data.RobotIndex("hivetest")];
            Assert.True(robot.HasSpecial(2) && robot.HasSpecial(3) && robot.HasSpecial(4));
            Assert.True(robot.DroneActor >= 0);
            Assert.True(robot.Slots[(int)Slot.Throw] >= 0, "falls back to the universal throw");
            Assert.True(robot.Slots[(int)Slot.Super] < 0);
            var r = new Rig("hivetest", "volt").Place(0, 3000);
            r.Sim.SetMeter(0, 1000);
            r.Step(L | M | H);
            Assert.Equal("throw", r.MoveName(0));
        }
    }
}
