using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Tests
{
    /// <summary>Test harness: loads the real data files plus two engine-test robots and drives a GameSim.</summary>
    public sealed class Rig
    {
        public const int U = Btn.Up, D = Btn.Down, Lf = Btn.Left, Rt = Btn.Right, L = Btn.L, M = Btn.M, H = Btn.H, S = Btn.S;

        static GameData cached;
        public static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Resources", "Data"))) dir = dir.Parent;
            if (dir == null) throw new InvalidOperationException("repo root not found");
            return dir.FullName;
        }

        public static string DataDir { get { return Path.Combine(RepoRoot(), "Assets", "Resources", "Data"); } }

        public static GameData Data
        {
            get
            {
                if (cached != null) return cached;
                string testDir = Path.Combine(RepoRoot(), "Tests", "ScrapCircuit.Tests");
                var robots = new List<string> { File.ReadAllText(Path.Combine(DataDir, "volt.json")) };
                robots.Add(File.ReadAllText(Path.Combine(testDir, "hivetest.json")));
                robots.Add(File.ReadAllText(Path.Combine(testDir, "mixtest.json")));
                // The path kits and the base robot come after the engine-test robots so existing indices stay put.
                foreach (string kit in new[] { "crusher", "signal", "hive", "bulwark", "glitch", "scrap" })
                    robots.Add(File.ReadAllText(Path.Combine(DataDir, kit + ".json")));
                return cached = GameData.Load(File.ReadAllText(Path.Combine(DataDir, "universal.json")), robots);
            }
        }

        public readonly GameSim Sim;
        public readonly List<SimEvent> Log = new List<SimEvent>();
        public GameState St { get { return Sim.S; } }
        public ref FighterState P1 { get { return ref Sim.S.F[0]; } }
        public ref FighterState P2 { get { return ref Sim.S.F[1]; } }

        /// <summary>Training rig by default: starts in the Fight phase, no KO, dummy controlled by test inputs.</summary>
        public Rig(string r0 = "volt", string r1 = "volt", bool training = true, uint seed = 7, int roundsToWin = 0, int roundSeconds = 0)
        {
            var cfg = new MatchConfig { Robot0 = Data.RobotIndex(r0), Robot1 = Data.RobotIndex(r1), Training = training, Seed = seed, RoundsToWin = roundsToWin, RoundSeconds = roundSeconds };
            Sim = new GameSim(Data, cfg);
            Sim.Training.Dummy = DummyMode.Controlled;
            Sim.Training.InfiniteHealth = false;
        }

        public Rig Place(int x0, int x1)
        {
            P1.X = x0; P2.X = x1; P1.Facing = x1 >= x0 ? 1 : -1; P2.Facing = -P1.Facing;
            return this;
        }

        public void Step(int a = 0, int b = 0, int n = 1)
        {
            for (int i = 0; i < n; i++) { Sim.Step(a, b); Log.AddRange(Sim.Events); }
        }

        /// <summary>Press for one frame, then release for one frame.</summary>
        public void Tap(int a, int b = 0) { Step(a, b); }

        public bool Until(Func<bool> cond, int max = 600, int a = 0, int b = 0)
        {
            for (int i = 0; i < max; i++) { if (cond()) return true; Step(a, b); }
            return cond();
        }

        public void SkipIntro() { Until(() => St.M.Phase == Phase.Fight, 400); }
        public int Count(EventType t) { return Log.Count(e => e.Type == t); }
        public bool Saw(EventType t) { return Log.Any(e => e.Type == t); }
        public MoveDef Move(int p) { return Sim.CurrentMove(p); }
        public string MoveName(int p) { var m = Sim.CurrentMove(p); return m == null ? null : m.SlotName; }
        public MoveDef Def(string robot, string slot) { return Data.Moves[Data.FindMove(robot, slot)]; }
        public int ActorCount(string id) { int def = Data.Actors.First(a => a.Id == id).Index; return St.A.Count(a => a.Active && a.Def == def); }
        public int ActorCount(ActorKind k) { return St.A.Count(a => a.Active && Data.Actors[a.Def].Kind == k); }
    }
}
