using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ScrapCircuit.Sim;
using Xunit;

namespace ScrapCircuit.Tests
{
    /// <summary>The real six-robot roster in canonical order, plus a small training-mode driver.</summary>
    public sealed class Arena
    {
        public const int U = Btn.Up, D = Btn.Down, Lf = Btn.Left, Rt = Btn.Right, L = Btn.L, M = Btn.M, H = Btn.H, S = Btn.S;
        public static readonly string[] Roster = { "volt", "crusher", "signal", "hive", "bulwark", "glitch" };

        static GameData cached;
        public static GameData Data
        {
            get
            {
                if (cached != null) return cached;
                string d = Rig.DataDir;
                return cached = GameData.Load(File.ReadAllText(Path.Combine(d, "universal.json")), Roster.Select(r => File.ReadAllText(Path.Combine(d, r + ".json"))));
            }
        }

        public readonly GameSim Sim;
        public readonly List<SimEvent> Log = new List<SimEvent>();
        public ref FighterState P1 { get { return ref Sim.S.F[0]; } }
        public ref FighterState P2 { get { return ref Sim.S.F[1]; } }

        public Arena(string r0, string r1 = "volt", int x0 = -500, int x1 = 500)
        {
            Sim = new GameSim(Data, new MatchConfig { Robot0 = Data.RobotIndex(r0), Robot1 = Data.RobotIndex(r1), Training = true, Seed = 5 });
            Sim.Training.Dummy = DummyMode.Controlled;
            Sim.Training.InfiniteHealth = false;
            for (int n = 2; n <= 4; n++) { Sim.SetUnlock(0, n, true); Sim.SetUnlock(1, n, true); }
            P1.X = x0; P2.X = x1; P1.Facing = 1; P2.Facing = -1;
        }

        public void Step(int a = 0, int b = 0, int n = 1) { for (int i = 0; i < n; i++) { Sim.Step(a, b); Log.AddRange(Sim.Events); } }
        public bool Until(Func<bool> cond, int max = 600, int a = 0, int b = 0)
        {
            for (int i = 0; i < max; i++) { if (cond()) return true; Step(a, b); }
            return cond();
        }
        public bool Saw(EventType t, int player = -1) { return Log.Any(e => e.Type == t && (player < 0 || e.Player == player)); }
        public int Count(EventType t, int player = -1) { return Log.Count(e => e.Type == t && (player < 0 || e.Player == player)); }
        public int ActorDef(string id) { return Data.Actors.First(a => a.Id == id).Index; }
        public int Actors(ActorKind k, int owner = 0) { return Sim.S.A.Count(a => a.Active && a.Owner == owner && Data.Actors[a.Def].Kind == k); }
        public int FindActor(ActorKind k, int owner = 0)
        {
            for (int i = 0; i < Sim.S.A.Length; i++) if (Sim.S.A[i].Active && Sim.S.A[i].Owner == owner && Data.Actors[Sim.S.A[i].Def].Kind == k) return i;
            return -1;
        }
        public string Slot(int p) { var m = Sim.CurrentMove(p); return m == null ? null : m.SlotName; }
        public int MaxHealth(int p) { return Sim.Robot(p).Health; }
    }

    public class RosterTests
    {
        const int L = Btn.L, M = Btn.M, H = Btn.H, S = Btn.S, U = Btn.Up, D = Btn.Down, Lf = Btn.Left, Rt = Btn.Right;

        [Fact]
        public void AllSixRobotsLoadInCanonicalOrderWithEverySlot()
        {
            var d = Arena.Data;
            Assert.Equal(Arena.Roster, d.Robots.Select(r => r.Id).ToArray());
            foreach (var r in d.Robots)
            {
                for (Slot s = Slot.S5L; s <= Slot.S2H; s++) Assert.True(r.Slots[(int)s] >= 0, r.Id + " missing " + s);
                for (Slot s = Slot.JL; s <= Slot.JH; s++) Assert.True(r.AirSlots[(int)s] >= 0, r.Id + " missing " + s);
                for (Slot s = Slot.Throw; s <= Slot.Chain4; s++) Assert.True(r.Slots[(int)s] >= 0, r.Id + " missing " + s);
                for (int n = 1; n <= 4; n++)
                {
                    Assert.True(r.HasSpecial(n));
                    var m = d.Moves[r.Slots[(int)Slot.Sp1 + n - 1]];
                    Assert.False(string.IsNullOrEmpty(m.Desc), m.Id + " needs card text");
                    Assert.NotEqual(m.SlotName, m.Name);
                }
                var sup = d.Moves[r.Slots[(int)Slot.Super]];
                Assert.Equal(MoveKind.Super, sup.Kind);
                Assert.Equal(d.T.MeterMax, sup.MeterCost);
                Assert.False(string.IsNullOrEmpty(sup.Desc));
                foreach (var kv in r.MoveByName) Assert.False(string.IsNullOrEmpty(d.Moves[kv.Value].Anim));
            }
        }

        [Fact]
        public void ArchetypeStatsMatchTheSpec()
        {
            var d = Arena.Data;
            RobotDef R(string id) { return d.Robots[d.RobotIndex(id)]; }
            Assert.Equal(d.Robots.Max(r => r.Health), R("bulwark").Health);
            Assert.Equal(d.Robots.Min(r => r.Health), R("glitch").Health);
            Assert.Equal(d.Robots.Min(r => r.WalkF), R("bulwark").WalkF);
            Assert.Equal(d.Robots.Max(r => r.WalkF), R("glitch").WalkF);
            Assert.True(R("crusher").WalkF < R("volt").WalkF);
            int ThrowDmg(string id) { return d.Moves[R(id).Slots[(int)Slot.Throw]].Hit.Damage; }
            Assert.Equal(d.Robots.Max(r => d.Moves[r.Slots[(int)Slot.Throw]].Hit.Damage), ThrowDmg("crusher"));
            // Signal is weak up close: its normals do the least damage of the cast's mid-weights.
            int Dmg(string id, Slot s) { return d.Moves[R(id).Slots[(int)s]].Hit.Damage; }
            Assert.True(Dmg("signal", Slot.S5M) < Dmg("volt", Slot.S5M) && Dmg("signal", Slot.S5H) < Dmg("volt", Slot.S5H));
            // Frame data sanity for every move: nothing instant except the super grab, nothing absurdly plus on block.
            foreach (var m in d.Moves)
            {
                Assert.True(m.Total >= 1 && m.Total < 140, m.Id);
                if (m.Hitboxes.Length > 0 && m.Kind == MoveKind.Normal) { Assert.True(m.Startup >= 3, m.Id); Assert.True(m.AdvantageOnBlock <= 3, m.Id + " is too plus on block"); }
            }
        }

        [Theory]
        [InlineData("volt"), InlineData("crusher"), InlineData("signal"), InlineData("hive"), InlineData("bulwark"), InlineData("glitch")]
        public void LockedSpecialsDoNothingAndSpecialOneWorks(string robot)
        {
            var a = new Arena(robot, "volt", -3000, 3000);
            for (int n = 2; n <= 4; n++) a.Sim.SetUnlock(0, n, false);
            foreach (int chord in new[] { L | S, M | S, H | S })
            {
                a.Step(chord); a.Step(0, 0, 3);
                Assert.Equal(FState.Idle, a.P1.State);
            }
            Assert.False(a.Saw(EventType.MoveStart, 0));
            a.Step(S); a.Step();
            Assert.Equal("sp1", a.Slot(0));
        }

        [Theory]
        [InlineData("volt", 1500), InlineData("crusher", 1000), InlineData("signal", 3000), InlineData("hive", 2500), InlineData("bulwark", 1500), InlineData("glitch", 1200)]
        public void EverySuperCostsFullMeterAndHurts(string robot, int dist)
        {
            var broke = new Arena(robot, "volt", -3000, 3000);
            broke.Step(L | M | H); broke.Step(0, 0, 5);
            Assert.False(broke.Saw(EventType.SuperFlash));      // no meter, no super
            var a = new Arena(robot, "volt", -dist / 2, dist - dist / 2);
            a.Sim.SetMeter(0, 1000);
            a.Step(L | M | H);
            Assert.True(a.Saw(EventType.SuperFlash, 0));
            Assert.Equal(0, a.P1.Meter);
            a.Step(0, 0, 260);
            Assert.True(a.MaxHealth(1) - a.P2.Health >= 200, robot + " super did only " + (a.MaxHealth(1) - a.P2.Health));
            Assert.True(a.Until(() => a.P1.State == FState.Idle, 200));
        }

        // ------------------------------------------------------------ CRUSHER

        [Fact]
        public void Crusher_CommandGrabBeatsBlockAndCannotBeTeched()
        {
            var a = new Arena("crusher", "volt", 0, 1000);
            a.Step(S, Rt);
            Assert.True(a.Until(() => a.Saw(EventType.Grab, 0), 30, 0, Rt), "command grab should catch a blocking opponent");
            for (int i = 0; i < 30; i++) { a.Step(0, L | M); a.Step(0, 0); }
            a.Step(0, 0, 60);
            Assert.False(a.Saw(EventType.Tech));
            Assert.True(a.Saw(EventType.ThrowHit, 1));
            int normalThrow = Arena.Data.Moves[a.Sim.Robot(0).Slots[(int)Slot.Throw]].Hit.Damage;
            Assert.True(a.MaxHealth(1) - a.P2.Health > normalThrow);
        }

        [Fact]
        public void Crusher_NormalThrowCanBeTeched()
        {
            var a = new Arena("crusher", "volt", 0, 1000);
            a.Step(L | M);
            Assert.True(a.Until(() => a.Saw(EventType.Grab, 0), 30));
            a.Step(0, L | M); a.Step(0, 0, 5);
            Assert.True(a.Saw(EventType.Tech));
        }

        [Fact]
        public void Crusher_RunningGrabChasesFromRange()
        {
            var a = new Arena("crusher", "volt", -2000, 1000);
            a.Step(L | S);
            Assert.True(a.Until(() => a.Saw(EventType.Grab, 0), 60), "running grab should cover 3 m");
            Assert.True(a.P1.X > -500);
            a.Step(0, 0, 80);
            Assert.True(a.Saw(EventType.ThrowHit, 1));
        }

        [Fact]
        public void Crusher_ChargeArmorsThroughAJab()
        {
            var a = new Arena("crusher", "volt", 0, 1100);
            a.Step(M | S); a.Step(0, 0, 4);
            a.Step(0, L); a.Step(0, 0, 40);
            Assert.True(a.Saw(EventType.ArmorHit, 0));
            Assert.True(a.Saw(EventType.Hit, 1), "the charge should still connect");
            Assert.True(a.P1.Health < a.MaxHealth(0), "armor still takes the damage");
        }

        [Fact]
        public void Crusher_GroundSlamIsLow()
        {
            var stand = new Arena("crusher", "volt", 5420, 6620);
            stand.Step(H | S, Rt); stand.Step(0, Rt, 40);
            Assert.True(stand.Saw(EventType.Hit, 1));
            var crouch = new Arena("crusher", "volt", 5420, 6620);
            crouch.Step(H | S, Rt | D); crouch.Step(0, Rt | D, 40);
            Assert.True(crouch.Saw(EventType.Block, 1));
            Assert.False(crouch.Saw(EventType.Hit, 1));
        }

        [Fact]
        public void Crusher_SuperGrabIsInstantAndUnblockable()
        {
            var a = new Arena("crusher", "volt", 0, 1000);
            a.Sim.SetMeter(0, 1000);
            a.Step(L | M | H, Rt);
            a.Step(0, U | Rt, 150);        // holding up after the flash does not escape
            Assert.True(a.Saw(EventType.ThrowHit, 1));
            Assert.Equal(a.MaxHealth(1) - Arena.Data.Moves[a.Sim.Robot(0).Slots[(int)Slot.Super]].Hit.Damage, a.P2.Health);
        }

        // ------------------------------------------------------------ SIGNAL

        [Fact]
        public void Signal_LaserCrossesTheScreen()
        {
            var a = new Arena("signal", "volt", -3000, 3000);
            a.Step(S);
            Assert.True(a.Until(() => a.Saw(EventType.Hit, 1), 90));
            Assert.Equal(1, a.Count(EventType.Spawn, 0));
        }

        [Fact]
        public void Signal_ArcShotLandsAtRange()
        {
            var a = new Arena("signal", "volt", -3000, 1600);
            a.Step(L | S);
            a.Step(0, 0, 25);
            Assert.Equal(1, a.Actors(ActorKind.Arc));
            int arc = a.FindActor(ActorKind.Arc);
            Assert.True(a.Sim.S.A[arc].Y > 1700, "arc shot should rise first");
            Assert.True(a.Until(() => a.P2.Health < a.MaxHealth(1), 120));
        }

        [Fact]
        public void Signal_MineTriggersOnlyByProximity()
        {
            var a = new Arena("signal", "volt", -3000, 3000);
            a.Step(M | S); a.Step(0, 0, 120);
            Assert.Equal(1, a.Actors(ActorKind.Mine));
            Assert.Equal(a.MaxHealth(1), a.P2.Health);
            int mineX = a.Sim.S.A[a.FindActor(ActorKind.Mine)].X;
            Assert.Equal(-3000 + 1300, mineX);
            Assert.True(a.Until(() => a.P2.Health < a.MaxHealth(1), 300, 0, Lf), "walking into the mine should set it off");
            Assert.True(Math.Abs(a.P2.X - mineX) < 1200);
            Assert.Equal(0, a.Actors(ActorKind.Mine));
        }

        [Fact]
        public void Signal_TeleportsBackward()
        {
            var a = new Arena("signal", "volt", 0, 1200);
            a.Step(H | S); a.Step(0, 0, 12);
            Assert.Equal(-3200, a.P1.X);
            Assert.True(a.Saw(EventType.Teleport, 0));
            var corner = new Arena("signal", "volt", -6000, -4800);
            corner.Step(H | S); corner.Step(0, 0, 12);
            Assert.True(corner.P1.X >= -Arena.Data.T.StageHalf, "teleport stays inside the stage");
        }

        // ------------------------------------------------------------ HIVE

        [Fact]
        public void Hive_DroneDeploysShootsAndRepositions()
        {
            var a = new Arena("hive", "volt", -2000, 2000);
            a.Step(S); a.Step(0, 0, 25);
            Assert.Equal(1, a.Actors(ActorKind.Drone));
            int di = a.FindActor(ActorKind.Drone);
            Assert.Equal(-700, a.Sim.S.A[di].X);
            Assert.True(a.Until(() => a.Saw(EventType.ActorHit, 1), 240), "the drone should shoot on its own");
            a.Until(() => a.P1.State == FState.Idle, 60);
            a.P1.X = -3500;
            a.Step(S); a.Step(0, 0, 60);
            Assert.Equal(1, a.Actors(ActorKind.Drone));
            Assert.Equal(-2200, a.Sim.S.A[di].X);
        }

        [Fact]
        public void Hive_AttackCommandDivesAtTheOpponent()
        {
            var a = new Arena("hive", "volt", -2000, 1500);
            a.Step(S); a.Step(0, 0, 25);
            int drone = a.ActorDef("hive.drone");
            a.Log.Clear();
            a.Step(L | S);
            Assert.True(a.Until(() => a.Log.Any(e => e.Type == EventType.ActorHit && e.Player == 1 && e.A == drone), 70), "drone dive should hit");
            Assert.True(a.Until(() => a.Sim.S.A[a.FindActor(ActorKind.Drone)].Mode == GameSim.DroneHover, 120), "drone returns to hovering");
        }

        [Fact]
        public void Hive_RecallHitsOnTheWayHomeThenRebuildsQuickly()
        {
            var a = new Arena("hive", "volt", -2000, 3000);
            a.Step(S); a.Step(0, 0, 25);
            int drone = a.ActorDef("hive.drone");
            a.P1.X = -3500; a.P2.X = -1800; a.P2.Facing = -1;
            a.Log.Clear();
            a.Step(M | S);
            Assert.True(a.Until(() => a.Actors(ActorKind.Drone) == 0, 150));
            Assert.Contains(a.Log, e => e.Type == EventType.ActorHit && e.Player == 1 && e.A == drone);
            Assert.InRange(a.P1.DroneRebuild, 1, 45);
        }

        [Fact]
        public void Hive_SwapTradesPlaces()
        {
            var a = new Arena("hive", "volt", -2000, 3000);
            a.Step(S); a.Step(0, 0, 25);
            int di = a.FindActor(ActorKind.Drone);
            int droneX = a.Sim.S.A[di].X, hiveX = a.P1.X;
            a.Until(() => a.P1.State == FState.Idle, 60);
            a.Step(H | S); a.Step(0, 0, 10);
            Assert.Equal(droneX, a.P1.X);
            Assert.Equal(hiveX, a.Sim.S.A[di].X);
        }

        [Fact]
        public void Hive_DroneCanBeDestroyedAndRebuildsOverTime()
        {
            var a = new Arena("hive", "volt", -2000, 2000);
            a.Step(S); a.Step(0, 0, 25);
            int di = a.FindActor(ActorKind.Drone);
            a.P2.X = a.Sim.S.A[di].X + 800;
            a.Step(0, H); a.Step(0, 0, 20);
            Assert.Equal(0, a.Actors(ActorKind.Drone));
            int rebuild = Arena.Data.Actors[a.ActorDef("hive.drone")].Rebuild;
            Assert.InRange(a.P1.DroneRebuild, rebuild - 25, rebuild);
            a.P2.X = 3000;
            a.Until(() => a.P1.State == FState.Idle && a.P2.State == FState.Idle, 60);
            a.Log.Clear();
            a.Step(S); a.Step(0, 0, 40);
            Assert.True(a.Saw(EventType.Fizzle, 0));
            Assert.Equal(0, a.Actors(ActorKind.Drone));
            a.Step(0, 0, rebuild);
            a.Step(S); a.Step(0, 0, 25);
            Assert.Equal(1, a.Actors(ActorKind.Drone));
        }

        // ------------------------------------------------------------ BULWARK

        [Fact]
        public void Bulwark_HeavyNormalsHaveSuperArmorButLightsDoNot()
        {
            var a = new Arena("bulwark", "volt", 0, 1250);
            a.Step(H); a.Step(0, 0, 3);
            a.Step(0, L); a.Step(0, 0, 30);
            Assert.True(a.Saw(EventType.ArmorHit, 0));
            Assert.True(a.Saw(EventType.Hit, 1), "the heavy should still land after absorbing the jab");

            var b = new Arena("bulwark", "volt", 0, 1250);
            b.Step(L, L); b.Step(0, 0, 20);
            Assert.False(b.Saw(EventType.ArmorHit, 0));
            Assert.True(b.Saw(EventType.Hit, 0));

            foreach (Slot s in new[] { Slot.S5H, Slot.S2H })
                Assert.True(Arena.Data.Moves[a.Sim.Robot(0).Slots[(int)s]].ArmorHits > 0);
            Assert.True(Arena.Data.Moves[a.Sim.Robot(0).AirSlots[(int)Slot.JH]].ArmorHits > 0);
        }

        [Fact]
        public void Bulwark_ShieldBashSmashesProjectiles()
        {
            bool worked = false;
            for (int wait = 0; wait <= 24 && !worked; wait++)
            {
                var a = new Arena("bulwark", "volt", 0, 3200);
                a.Step(0, S); a.Step(0, 0, wait);
                a.Step(S); a.Step(0, 0, 50);
                bool destroyed = a.Log.Any(e => e.Type == EventType.ActorGone && e.Player == 1);
                worked = destroyed && !a.Saw(EventType.Hit, 0) && !a.Saw(EventType.Block, 0) && a.P1.Health == a.MaxHealth(0);
            }
            Assert.True(worked, "shield bash should be able to destroy a fireball without taking damage");
        }

        [Fact]
        public void Bulwark_CounterStanceRetaliates()
        {
            var a = new Arena("bulwark", "volt", 0, 1250);
            a.Step(M | S); a.Step(0, 0, 5);
            a.Step(0, L); a.Step(0, 0, 50);
            Assert.True(a.Saw(EventType.Counter, 0));
            Assert.Equal(a.MaxHealth(0), a.P1.Health);
            Assert.True(a.MaxHealth(1) - a.P2.Health >= 100);

            var whiff = new Arena("bulwark", "volt", 0, 1250);
            whiff.Step(M | S); whiff.Step(0, 0, 30);
            whiff.Step(0, L); whiff.Step(0, 0, 20);
            Assert.True(whiff.Saw(EventType.Hit, 0), "the stance is punishable after its window");
        }

        [Fact]
        public void Bulwark_SteamVentShovesFarAway()
        {
            var a = new Arena("bulwark", "volt", 0, 1100);
            a.Step(H | S); a.Step(0, 0, 60);
            Assert.True(a.Saw(EventType.Hit, 1));
            Assert.True(a.P2.X - a.P1.X > 2400, "gap after steam vent: " + (a.P2.X - a.P1.X));
            Assert.True(a.MaxHealth(1) - a.P2.Health <= 40);
        }

        // ------------------------------------------------------------ GLITCH

        [Fact]
        public void Glitch_BlinkGoesThroughOrAway()
        {
            var a = new Arena("glitch", "volt", -500, 500);
            a.Step(S); a.Step(0, 0, 10);
            Assert.Equal(1600, a.P1.X);
            a.Until(() => a.P1.State == FState.Idle, 30);
            Assert.Equal(-1, a.P1.Facing);      // now behind the opponent, turned around

            var b = new Arena("glitch", "volt", -500, 500);
            b.Step(S | Lf, 0); b.Step(Lf, 0, 10);
            Assert.Equal(-2600, b.P1.X);
        }

        [Fact]
        public void Glitch_OverheadBeatsCrouchBlock()
        {
            var crouch = new Arena("glitch", "volt", 5620, 6620);
            crouch.Step(L | S, Rt | D); crouch.Step(0, Rt | D, 30);
            Assert.True(crouch.Saw(EventType.Hit, 1));
            var stand = new Arena("glitch", "volt", 5620, 6620);
            stand.Step(L | S, Rt); stand.Step(0, Rt, 30);
            Assert.True(stand.Saw(EventType.Block, 1));
            Assert.False(stand.Saw(EventType.Hit, 1));
            Assert.True(Arena.Data.Moves[stand.Sim.Robot(0).Slots[(int)Slot.Sp2]].Startup <= 20, "the overhead is meant to be fast");
        }

        [Fact]
        public void Glitch_SlideIsLowAndKnocksDown()
        {
            var stand = new Arena("glitch", "volt", 5120, 6620);
            stand.Step(M | S, Rt); stand.Step(0, Rt, 30);
            Assert.True(stand.Saw(EventType.Hit, 1));
            Assert.True(stand.Until(() => stand.Saw(EventType.Knockdown, 1), 60));
            var crouch = new Arena("glitch", "volt", 5120, 6620);
            crouch.Step(M | S, Rt | D); crouch.Step(0, Rt | D, 30);
            Assert.True(crouch.Saw(EventType.Block, 1));
            Assert.True(crouch.P1.X > 5120 + 400, "the slide travels");
        }

        [Fact]
        public void Glitch_FakeOutCancelsStartup()
        {
            var a = new Arena("glitch", "volt", 0, 900);
            a.Step(H); a.Step(0, 0, 3);
            Assert.Equal("5H", a.Slot(0));
            a.Step(H | S); a.Step();
            Assert.Equal("sp4", a.Slot(0));
            Assert.True(a.Until(() => a.P1.State == FState.Idle, 12), "feint recovers quickly");
            a.Step(0, 0, 20);
            Assert.False(a.Saw(EventType.Hit, 1));
            Assert.False(a.Saw(EventType.Swing, 0));

            // It cannot cancel a move that has already become active.
            var b = new Arena("glitch", "volt", 0, 900);
            b.Step(H); b.Step(0, 0, 10);
            b.Step(H | S); b.Step(0, 0, 3);
            Assert.True(b.Saw(EventType.Hit, 1));
        }

        [Fact]
        public void Glitch_SuperTeleportsAndHitsFromBothSides()
        {
            var a = new Arena("glitch", "volt", 0, 1200);
            a.Sim.SetMeter(0, 1000);
            a.Step(L | M | H); a.Step(0, 0, 120);
            Assert.True(a.Count(EventType.Teleport, 0) >= 2);
            Assert.True(a.Count(EventType.Hit, 1) >= 4);
        }
    }
}
