using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Headless
{
    /// <summary>
    /// Headless CPU-vs-CPU match runner. Usage: dotnet run --project Tests/Headless -c Release -- [--quick] [--seeds N] [--mix hh,nn,he,eh,ee]
    /// Exits non-zero on any crash, soft-lock or suspected infinite combo.
    /// </summary>
    public static class Program
    {
        // One playable robot ("scrap"); the six kits supply each path's specials and super.
        public static readonly string[] Files = { "scrap", "volt", "crusher", "signal", "hive", "bulwark", "glitch" };
        public static string[] Roster = new string[0]; // path ids, filled from the data

        static string DataDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Resources", "Data"))) dir = dir.Parent;
            if (dir == null) throw new InvalidOperationException("repo root not found");
            return Path.Combine(dir.FullName, "Assets", "Resources", "Data");
        }

        public static GameData LoadData()
        {
            string d = DataDir();
            return GameData.Load(File.ReadAllText(Path.Combine(d, "universal.json")), Files.Select(r => File.ReadAllText(Path.Combine(d, r + ".json"))));
        }

        static Difficulty Diff(char c) { return c == 'e' ? Difficulty.Easy : c == 'v' ? Difficulty.Novice : c == 'i' ? Difficulty.Intermediate : c == 'n' ? Difficulty.Hard : Difficulty.Expert; }

        sealed class Cell
        {
            public int Games, Wins0, Rounds, Timeouts, Draws, MaxHits, MaxDmg, MaxPm;
            public long FightFrames;
        }

        /// <summary>
        /// Plays one CPU-driven online match over a real UDP socket: run one process with --net-host PORT and another
        /// with --net-join ADDRESS[:PORT]. Both print the same RESULT line when the two games stayed identical.
        /// </summary>
        static int NetMatch(GameData data, int scrap, UdpLink link, bool host)
        {
            var lobby = new NetLobby(link, host, data.Fingerprint, 20261219, 2);
            Console.WriteLine(host ? "hosting on port " + link.LocalPort + ", waiting for a joiner" : "joining");
            for (int t = 0; lobby.State == LobbyState.Connecting; t++)
            {
                lobby.Tick();
                System.Threading.Thread.Sleep(2);
                if (t > 15000) { Console.WriteLine("no connection after 30 seconds"); return 2; }
            }
            if (lobby.State == LobbyState.Failed) { Console.WriteLine("refused: " + lobby.Error); return 2; }
            int me = host ? 0 : 1;
            var sim = new GameSim(data, new MatchConfig { Robot0 = scrap, Robot1 = scrap, Seed = lobby.Seed, RoundsToWin = lobby.RoundsToWin });
            var net = new RollbackSession(sim, me, link) { InputDelay = lobby.InputDelay, MatchId = lobby.MatchId, InputLog = new List<ushort>() };
            var cpu = new CpuPlayer(data, me, Difficulty.Hard, (uint)(500 + me));
            int after = 0;
            for (int t = 0; t < 60 * 60 * 10 && after < 300; t++)
            {
                net.Tick(cpu.Think(sim).Bits);
                if (sim.S.M.Phase == Phase.MatchEnd) after++;
                if (net.SilentTicks > 1500) { Console.WriteLine("connection lost"); return 2; }
                System.Threading.Thread.Sleep(1);
            }
            const int upTo = 2000;
            uint h = 2166136261u;
            for (int i = 0; i < upTo * 2 && i < net.InputLog.Count; i++) h = (h ^ net.InputLog[i]) * 16777619u;
            Console.WriteLine("RESULT wins " + sim.S.F[0].Wins + "-" + sim.S.F[1].Wins + " inputs(first " + upTo + " frames) " + h.ToString("x8") + " desync " + net.Desynced);
            Console.WriteLine("  frames " + net.Frame + ", rollbacks " + net.Rollbacks + ", longest " + net.MaxRollbackFrames + " frames, waits " + net.Waits);
            link.Dispose();
            return net.Desynced ? 1 : 0;
        }

        public static int Main(string[] args)
        {
            bool quick = args.Contains("--quick");
            int seeds = quick ? 1 : 4;
            string[] mixes = quick ? new[] { "hh", "he" } : new[] { "hh", "nn", "ee", "he", "eh", "hn" };
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--seeds") seeds = int.Parse(args[i + 1]);
                if (args[i] == "--mix") mixes = args[i + 1].Split(',');
            }
            var data = LoadData();
            Roster = data.Paths.Select(x => x.Id).ToArray();
            int n = Roster.Length;
            int scrap = data.RobotIndex("scrap");
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--net-host") return NetMatch(data, scrap, UdpLink.Listen(int.Parse(args[i + 1])), true);
                if (args[i] == "--net-join") return NetMatch(data, scrap, UdpLink.Connect(args[i + 1]), false);
            }
            if (scrap < 0) throw new InvalidOperationException("scrap robot missing");
            var jobs = new List<(int a, int b, string mix, uint seed)>();
            foreach (var mix in mixes)
                for (int a = 0; a < n; a++)
                    for (int b = 0; b < n; b++)
                        for (int s = 0; s < seeds; s++)
                            jobs.Add((a, b, mix, (uint)(1000 + s * 7919 + a * 131 + b * 17 + mix[0] * 3 + mix[1])));

            var results = new MatchStats[jobs.Count];
            var errors = new string[jobs.Count];
            Parallel.For(0, jobs.Count, i =>
            {
                var j = jobs[i];
                try { results[i] = AutoMatch.Run(data, scrap, scrap, Diff(j.mix[0]), Diff(j.mix[1]), j.seed, build0: new[] { data.CoreCard(j.a) }, build1: new[] { data.CoreCard(j.b) }); }
                catch (Exception ex) { errors[i] = ex.ToString(); }
            });

            int crashes = 0, softlocks = 0, infinites = 0, cardTimeouts = 0;
            var problems = new List<string>();
            var picks = new Dictionary<string, Dictionary<int, int>>();
            foreach (var mix in mixes)
            {
                var cells = new Cell[n, n];
                for (int i = 0; i < jobs.Count; i++)
                {
                    var j = jobs[i];
                    if (j.mix != mix) continue;
                    string tag = Roster[j.a] + " vs " + Roster[j.b] + " [" + mix + "] seed " + j.seed;
                    if (errors[i] != null) { crashes++; problems.Add("CRASH " + tag + ": " + errors[i].Split('\n')[0]); continue; }
                    var r = results[i];
                    if (r.SoftLock != null) { softlocks++; problems.Add("SOFTLOCK " + tag + ": " + r.SoftLock); }
                    // Many-hit supers (drone swarms) reach high hit counts for modest damage; only long AND damaging combos are suspect.
                    if (r.MaxComboPermille > 600 || r.MaxComboHits > 40 || (r.MaxComboHits > 25 && r.MaxComboPermille > 450))
                    { infinites++; problems.Add("COMBO " + tag + ": " + r.MaxComboHits + " hits, " + r.MaxComboDamage + " dmg (" + r.MaxComboPermille / 10 + "%)"); }
                    cardTimeouts += r.CardTimeouts;
                    var c = cells[j.a, j.b] ?? (cells[j.a, j.b] = new Cell());
                    c.Games++; if (r.Winner == 0) c.Wins0++;
                    c.Rounds += r.Rounds; c.Timeouts += r.Timeouts; c.Draws += r.Draws; c.FightFrames += r.FightFrames;
                    c.MaxHits = Math.Max(c.MaxHits, r.MaxComboHits); c.MaxDmg = Math.Max(c.MaxDmg, r.MaxComboDamage); c.MaxPm = Math.Max(c.MaxPm, r.MaxComboPermille);
                    for (int p = 0; p < 2; p++)
                    {
                        string robot = Roster[p == 0 ? j.a : j.b];
                        if (!picks.ContainsKey(robot)) picks[robot] = new Dictionary<int, int>();
                        foreach (int card in r.Picks[p]) { picks[robot].TryGetValue(card, out int cnt); picks[robot][card] = cnt + 1; }
                    }
                }
                Console.WriteLine();
                Console.WriteLine("=== " + Name(mix[0]) + " (rows, P1) vs " + Name(mix[1]) + " (columns, P2): P1 win % | avg round s | time-outs | max combo hits/dmg%");
                Console.Write("".PadRight(11));
                for (int b = 0; b < n; b++) Console.Write(Roster[b].PadRight(22));
                Console.WriteLine();
                long allFight = 0; int allRounds = 0, allTimeouts = 0, allWins = 0, allGames = 0;
                for (int a = 0; a < n; a++)
                {
                    Console.Write(Roster[a].PadRight(11));
                    for (int b = 0; b < n; b++)
                    {
                        var c = cells[a, b];
                        if (c == null || c.Games == 0) { Console.Write("-".PadRight(22)); continue; }
                        string s = (c.Wins0 * 100 / c.Games).ToString().PadLeft(3) + "% " + (c.FightFrames / 60.0 / Math.Max(1, c.Rounds)).ToString("0").PadLeft(2) + "s t" + c.Timeouts + " c" + c.MaxHits + "/" + c.MaxPm / 10 + "%";
                        Console.Write(s.PadRight(22));
                        allFight += c.FightFrames; allRounds += c.Rounds; allTimeouts += c.Timeouts; allWins += c.Wins0; allGames += c.Games;
                    }
                    Console.WriteLine();
                }
                Console.WriteLine("    overall: P1 wins " + allWins * 100 / Math.Max(1, allGames) + "% of " + allGames + " matches, avg round " + (allFight / 60.0 / Math.Max(1, allRounds)).ToString("0.0") + " s, time-outs " + allTimeouts + "/" + allRounds + " rounds");
                // per-robot win rate (both sides), mirror matches excluded
                Console.Write("    win rate by starting core: ");
                for (int a = 0; a < n; a++)
                {
                    int w = 0, g = 0;
                    for (int b = 0; b < n; b++)
                    {
                        if (a == b) continue;
                        if (cells[a, b] != null) { w += cells[a, b].Wins0; g += cells[a, b].Games; }
                        if (cells[b, a] != null) { w += cells[b, a].Games - cells[b, a].Wins0; g += cells[b, a].Games; }
                    }
                    Console.Write(Roster[a] + " " + w * 100 / Math.Max(1, g) + "%  ");
                }
                Console.WriteLine();
            }

            Console.WriteLine();
            Console.WriteLine("=== Card picks by starting path (the starting core is pre-applied, not counted)");
            foreach (var kv in picks)
            {
                var parts = kv.Value.OrderByDescending(x => x.Value).Select(x => data.Card(x.Key).Name + ":" + x.Value);
                Console.WriteLine(kv.Key.PadRight(11) + string.Join(" ", parts));
            }

            Console.WriteLine();
            Console.WriteLine("=== Move usage per match (all difficulties, both players)");
            var uses = new long[(int)Slot.Count]; long airDashes = 0, parries = 0, techs = 0; int ok = 0;
            foreach (var r in results) { if (r == null) continue; ok++; for (int i = 0; i < uses.Length; i++) uses[i] += r.SlotUses[i]; airDashes += r.AirDashes; parries += r.Parries; techs += r.Techs; }
            var line = new List<string>();
            for (int i = 0; i < uses.Length; i++) line.Add(GameData.SlotNames[i] + " " + (uses[i] / (double)Math.Max(1, ok)).ToString("0.0"));
            Console.WriteLine(string.Join("  ", line) + "  airdash " + (airDashes / (double)Math.Max(1, ok)).ToString("0.0") + "  parry-success " + (parries / (double)Math.Max(1, ok)).ToString("0.0") + "  tech " + (techs / (double)Math.Max(1, ok)).ToString("0.0"));
            Console.WriteLine();
            foreach (var p in problems.Take(60)) Console.WriteLine(p);
            Console.WriteLine("matches " + jobs.Count + ", crashes " + crashes + ", soft-locks " + softlocks + ", suspect combos " + infinites + ", card time-outs " + cardTimeouts);
            return crashes + softlocks + infinites > 0 ? 1 : 0;
        }

        static string Name(char c) { return Diff(c).ToString(); }
    }
}
