using System.Collections.Generic;

namespace ScrapCircuit.Sim
{
    /// <summary>What the CPU knows about one move, derived from its frame data (never hand-written per robot).</summary>
    public struct MoveInfo
    {
        public bool Strike, Throw, Techable, Proj, Low, High, Launch, Invuln, Armor, Counter, Feint, Push, Behind;
        public int First, Last, Reach, Top, Damage, Travel;
        public int SpawnKind;       // ActorKind of a spawned actor, or -1
        public int SpawnActor;      // actor def index, or -1
        public int ProjSpeed;
        public int DroneCmd;        // DroneCmd + 1, or 0
        public int Teleport;        // 0 none, 1 rel, 2 dir, 3 behind
        public int TeleportDist;
        public bool Attack { get { return Strike || Throw || Proj; } }
    }

    /// <summary>Per-GameData analysis cache shared by all CPU players.</summary>
    public sealed class AiTables
    {
        public readonly MoveInfo[] Moves;
        static readonly Dictionary<GameData, AiTables> cache = new Dictionary<GameData, AiTables>();

        public static AiTables For(GameData data)
        {
            lock (cache)
            {
                AiTables t;
                if (!cache.TryGetValue(data, out t)) { t = new AiTables(data); cache[data] = t; }
                return t;
            }
        }

        AiTables(GameData data)
        {
            Moves = new MoveInfo[data.Moves.Count];
            for (int i = 0; i < Moves.Length; i++) Moves[i] = Analyze(data, data.Moves[i]);
        }

        /// <summary>Forward distance the fighter has moved by the given move frame.</summary>
        public static int Travel(MoveDef m, int frame)
        {
            int x = 0;
            for (int k = 1; k <= frame; k++)
            {
                int vx = 0; bool has = false;
                for (int i = 0; i < m.Motions.Length; i++)
                    if (k >= m.Motions[i].From && k <= m.Motions[i].To) { vx = m.Motions[i].Vx; has = true; }
                if (has) x += vx;
            }
            for (int i = 0; i < m.Effects.Length; i++)
                if (m.Effects[i].Type == EffectType.Vel && m.Effects[i].Frame < frame) x += m.Effects[i].A * (frame - m.Effects[i].Frame);
            return x;
        }

        static MoveInfo Analyze(GameData data, MoveDef m)
        {
            var mi = new MoveInfo { SpawnKind = -1, SpawnActor = -1, First = 999, Reach = -99999 };
            int groups = 0;
            for (int i = 0; i < m.Hitboxes.Length; i++)
            {
                var hb = m.Hitboxes[i];
                mi.Strike = true;
                if (hb.From < mi.First) mi.First = hb.From;
                if (hb.To > mi.Last) mi.Last = hb.To;
                int travel = Travel(m, hb.From);
                if (hb.X + hb.W + travel > mi.Reach) { mi.Reach = hb.X + hb.W + travel; mi.Travel = travel; }
                if (hb.Y + hb.H > mi.Top) mi.Top = hb.Y + hb.H;
                if (hb.X < -400) mi.Behind = true;
                if ((groups & (1 << hb.Group)) == 0) { groups |= 1 << hb.Group; mi.Damage += hb.Hit.Damage; }
                if (i == 0) { mi.Low = hb.Hit.Guard == Guard.Low; mi.High = hb.Hit.Guard == Guard.High; }
                if (hb.Hit.Launch || hb.Hit.Knockdown) mi.Launch = true;
                if (hb.Hit.Pushback >= 200) mi.Push = true;
            }
            if (m.Throw != null)
            {
                mi.Throw = true; mi.Techable = m.Throw.Techable;
                mi.First = m.FirstActive; mi.Last = m.LastActive;
                mi.Travel = Travel(m, m.LastActive);
                mi.Reach = m.Throw.Range + mi.Travel;
                mi.Damage = m.Hit.Damage;
            }
            for (int i = 0; i < m.Effects.Length; i++)
            {
                var e = m.Effects[i];
                if (e.Type == EffectType.Spawn && e.Actor >= 0)
                {
                    var a = data.Actors[e.Actor];
                    if (mi.SpawnActor < 0) { mi.SpawnKind = (int)a.Kind; mi.SpawnActor = e.Actor; }
                    bool shot = a.Kind == ActorKind.Projectile || a.Kind == ActorKind.Arc || a.Kind == ActorKind.Wave || a.Kind == ActorKind.Beam;
                    if (shot && a.HasHit)
                    {
                        if (!mi.Proj) { mi.First = System.Math.Min(mi.First, e.Frame); mi.ProjSpeed = a.Vx != 0 ? a.Vx : a.Speed; if (a.Hit.Guard == Guard.Low) mi.Low = true; }
                        mi.Proj = true;
                        mi.Damage += a.Hit.Damage * a.Hits;
                        if (a.Hit.Launch) mi.Launch = true;
                    }
                }
                else if (e.Type == EffectType.Drone) mi.DroneCmd = (int)e.Cmd + 1;
                else if (e.Type == EffectType.Teleport) { mi.Teleport = (int)e.Mode + 1; mi.TeleportDist = e.A; }
            }
            mi.Invuln = m.InvulnTo > 0 && m.InvulnFrom <= 2;
            mi.Armor = m.ArmorHits > 0;
            mi.Counter = m.CounterTo > 0;
            mi.Feint = m.Feint;
            if (mi.First == 999) mi.First = m.FirstActive;
            if (mi.Last == 0) mi.Last = m.LastActive;
            return mi;
        }
    }
}
