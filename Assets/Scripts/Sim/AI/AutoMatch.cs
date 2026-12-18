using System.Collections.Generic;

namespace ScrapCircuit.Sim
{
    public sealed class MatchStats
    {
        public int Winner = -1, Frames, Rounds, Timeouts, Draws, KoRounds;
        public long FightFrames;                 // frames spent in the Fight phase (for average round length)
        public int MaxComboHits, MaxComboDamage, MaxComboPermille;   // permille of the victim's max health (Overclock penalty excluded)
        public int[] Wins = new int[2];
        public string SoftLock;                  // null when the match ran cleanly
        public List<int>[] Picks = { new List<int>(), new List<int>() };
        public int CardTimeouts, AirDashes, Parries, Techs;
        public int[] SlotUses = new int[(int)Slot.Count];     // how often each move slot was started (both players)
        public ulong Checksum;
    }

    /// <summary>Runs a complete CPU-vs-CPU match headlessly and collects health-check statistics.</summary>
    public static class AutoMatch
    {
        public static MatchStats Run(GameData data, int robot0, int robot1, Difficulty d0, Difficulty d1, uint seed, int roundsToWin = 0, int frameCap = 150000, int[] build0 = null, int[] build1 = null)
        {
            var sim = new GameSim(data, new MatchConfig { Robot0 = robot0, Robot1 = robot1, Seed = seed, RoundsToWin = roundsToWin, Build0 = build0, Build1 = build1 });
            var a = new CpuPlayer(data, 0, d0, seed * 31 + 7);
            var b = new CpuPlayer(data, 1, d1, seed * 17 + 3);
            var st = new MatchStats();
            int lastHealth = -1, noDamage = 0;
            FState[] lastState = new FState[2]; int[] stateFrames = new int[2];

            while (sim.S.M.Phase != Phase.MatchEnd)
            {
                if (st.Frames >= frameCap) { st.SoftLock = "frame cap reached"; break; }
                sim.Step(a.Think(sim), b.Think(sim));
                st.Frames++;
                var S = sim.S;
                for (int i = 0; i < sim.Events.Count; i++)
                {
                    var e = sim.Events[i];
                    if (e.Type == EventType.TimeUp) st.Timeouts++;
                    else if (e.Type == EventType.KO) st.KoRounds++;
                    else if (e.Type == EventType.RoundEnd) { st.Rounds++; if (e.Player == 2) st.Draws++; }
                    else if (e.Type == EventType.AirDash) st.AirDashes++;
                    else if (e.Type == EventType.Parry) st.Parries++;
                    else if (e.Type == EventType.Tech) st.Techs++;
                    else if (e.Type == EventType.MoveStart)
                    {
                        string slot = data.Moves[e.A].SlotName;
                        if (slot.EndsWith("_air")) slot = slot.Substring(0, slot.Length - 4);
                        if (slot == "seg_start") slot = "super";      // a torso part's super start counts as the super
                        int si = System.Array.IndexOf(GameData.SlotNames, slot);
                        if (si >= 0) st.SlotUses[si]++;
                    }
                    else if (e.Type == EventType.CardPicked) { st.Picks[e.Player].Add(e.A); if (e.B != 0) st.CardTimeouts++; }
                }
                for (int p = 0; p < 2; p++)
                {
                    ref FighterState f = ref S.F[p];
                    if (f.ComboHits > st.MaxComboHits) st.MaxComboHits = f.ComboHits;
                    if (f.ComboDamage > st.MaxComboDamage) st.MaxComboDamage = f.ComboDamage;
                    int pm = f.ComboDamage * 1000 / sim.Robot(p).Health;
                    if (f.Has(Upgrade.Overclock)) pm = pm * 1000 / sim.T.OverclockDamage;   // don't count the victim's own Overclock penalty
                    if (pm > st.MaxComboPermille) st.MaxComboPermille = pm;
                }
                if (S.M.Phase != Phase.Fight) { noDamage = 0; stateFrames[0] = stateFrames[1] = 0; lastHealth = -1; continue; }
                st.FightFrames++;
                int health = S.F[0].Health + S.F[1].Health;
                if (health != lastHealth) { lastHealth = health; noDamage = 0; }
                else if (++noDamage > 1800 && st.SoftLock == null) st.SoftLock = "no damage for 30 s (round " + S.M.Round + ")";
                for (int p = 0; p < 2; p++)
                {
                    FState s = S.F[p].State;
                    if (s != lastState[p] || s == FState.Idle) { lastState[p] = s; stateFrames[p] = 0; }
                    else if (++stateFrames[p] > 600 && st.SoftLock == null) st.SoftLock = "P" + (p + 1) + " stuck in " + s + " (round " + S.M.Round + ")";
                }
                if (st.SoftLock != null) break;
            }
            st.Winner = sim.S.M.MatchWinner;
            st.Wins[0] = sim.S.F[0].Wins; st.Wins[1] = sim.S.F[1].Wins;
            st.Checksum = sim.S.Checksum();
            return st;
        }
    }
}
