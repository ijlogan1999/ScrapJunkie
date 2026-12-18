using System;
using System.Reflection;

namespace ScrapCircuit.Sim
{
    public enum FState
    {
        Idle, PreJump, Air, Land, Recover, Dash, BackDash, AirDash, Attack,
        HitStun, AirHit, BlockStun, Knockdown, Getup, Throwing, Thrown, Stunned, KO
    }

    public enum Phase { Intro, Fight, KO, RoundEnd, CardPick, MatchEnd }

    /// <summary>Everything about one fighter. Pure value type so snapshots are a plain copy.</summary>
    public struct FighterState
    {
        public int Robot, X, Y, Vx, Vy, Facing, Health, Meter, Wins;
        public FState State;
        public int StateFrame, StateTimer;
        public int Move, MoveFrame, MoveHitMask, Contact, ContactAge, ArmorLeft, ChainCount;
        public int Hitstop, PushVx;
        public bool ComboPull, JumpCancel, ChaseJump;
        public bool Crouching, AirDashUsed, CancelCircuitUsed, WallSplatUsed, ThrowBack;
        public int ComboHits, ComboDamage, Juggle, EchoCount;      // tracked on the fighter being hit
        public int ThrowProtect, Invuln, TechTimer, DummyGuard;
        public int BufDir;      // directions held when the buffered buttons were pressed
        public int BufMask, BufTimer, ChordMask, ChordTimer, ActChord, ActAge;
        public uint Upgrades;
        public int UpgradeCount, DroneRebuild, CarryDamage;
        /// <summary>Special slots 1..4 (S, L+S, M+S, H+S), the build's super and its path. Each is stored +1 so that
        /// 0 means "none" (an empty slot, the robot's own super, no path yet).</summary>
        public int Sp1, Sp2, Sp3, Sp4, SuperP1, PathP1;
        /// <summary>The super is one chain of three segments. SuperP1 is its start (from the torso), SuperMidP1 its
        /// middle (arms) and SuperEndP1 its end (legs); each is a move index + 1, 0 = the robot's own basic segment.</summary>
        public int SuperMidP1, SuperEndP1;
        /// <summary>Which segment of the super chain is being performed: 0 none, 1 start, 2 middle, 3 end.</summary>
        public int SuperSeg;
        /// <summary>The body part installed in each body slot (card id + 1, 0 = stock part).</summary>
        public int PartHead, PartArms, PartChest, PartLegs;
        /// <summary>Stat totals of the installed parts, as permille offsets from stock (see Stat).</summary>
        public int StSpeed, StPower, StArmor, StWeight, StCharge;

        /// <summary>Card id of the part in a body slot (BodySlot), or -1 when the slot still holds the stock part.</summary>
        public int Part(int body) { return (body == 0 ? PartHead : body == 1 ? PartArms : body == 2 ? PartChest : body == 3 ? PartLegs : 0) - 1; }
        public void SetPart(int body, int card) { int v = card + 1; if (body == 0) PartHead = v; else if (body == 1) PartArms = v; else if (body == 2) PartChest = v; else if (body == 3) PartLegs = v; }
        public int PartCount { get { return (PartHead > 0 ? 1 : 0) + (PartArms > 0 ? 1 : 0) + (PartChest > 0 ? 1 : 0) + (PartLegs > 0 ? 1 : 0); } }
        public int StatValue(int stat) { return stat == 0 ? StSpeed : stat == 1 ? StPower : stat == 2 ? StArmor : stat == 3 ? StWeight : stat == 4 ? StCharge : 0; }

        public bool Has(Upgrade u) { return (Upgrades & (1u << (int)u)) != 0; }
        /// <summary>Move index in special slot n (1..4), or -1 when the slot is empty (locked).</summary>
        public int SpMove(int n) { return (n == 1 ? Sp1 : n == 2 ? Sp2 : n == 3 ? Sp3 : n == 4 ? Sp4 : 0) - 1; }
        public void SetSp(int n, int move) { int v = move + 1; if (n == 1) Sp1 = v; else if (n == 2) Sp2 = v; else if (n == 3) Sp3 = v; else if (n == 4) Sp4 = v; }
        /// <summary>Special slot n (1..4) holds a move.</summary>
        public bool Unlocked(int n) { return SpMove(n) >= 0; }
        /// <summary>The upgrade path this build committed to with its first card (0..5), or -1.</summary>
        public int Path { get { return PathP1 - 1; } }
        public int SlotOfMove(int move) { for (int n = 1; n <= 4; n++) if (SpMove(n) == move) return n; return 0; }
        public bool Airborne { get { return Y > 0 || State == FState.Air || State == FState.AirDash || State == FState.AirHit; } }
    }

    public struct ActorState
    {
        public bool Active, Bounced, HitOwner;
        public int Id, Def, Owner, X, Y, Vx, Vy, Facing, Age, HitsLeft, HitCooldown, HurtCooldown, Hp, Mode, Timer, Tx, Damage;
    }

    public struct MatchState
    {
        public int Frame;
        public Phase Phase;
        public int PhaseTimer, RoundTimer, Round, RoundWinner, MatchWinner;
        public int Picker, Offer0, Offer1, Offer2, OfferCount, Cursor;
        public int SuperFreeze, SuperOwner, NextActorId;
        public uint Rng;

        public int Offer(int i) { return i == 0 ? Offer0 : i == 1 ? Offer1 : Offer2; }
    }

    /// <summary>The complete simulation state. Clone/CopyFrom give rollback-ready snapshots.</summary>
    public sealed class GameState
    {
        public const int MaxActors = 24, HistLen = 32;
        public MatchState M;
        public FighterState[] F = new FighterState[2];
        public ActorState[] A = new ActorState[MaxActors];
        public ushort[] Hist = new ushort[2 * HistLen];

        public GameState Clone() { var s = new GameState(); s.CopyFrom(this); return s; }

        public void CopyFrom(GameState o)
        {
            M = o.M;
            Array.Copy(o.F, F, F.Length);
            Array.Copy(o.A, A, A.Length);
            Array.Copy(o.Hist, Hist, Hist.Length);
        }

        static readonly FieldInfo[] MatchFields = Fields(typeof(MatchState));
        static readonly FieldInfo[] FighterFields = Fields(typeof(FighterState));
        static readonly FieldInfo[] ActorFields = Fields(typeof(ActorState));

        static FieldInfo[] Fields(Type t)
        {
            var f = t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Array.Sort(f, (a, b) => string.CompareOrdinal(a.Name, b.Name));
            return f;
        }

        static ulong Mix(ulong h, long v) { unchecked { h ^= (ulong)v; h *= 1099511628211UL; return h; } }

        static ulong HashStruct(ulong h, object boxed, FieldInfo[] fields)
        {
            for (int i = 0; i < fields.Length; i++) h = Mix(h, Convert.ToInt64(fields[i].GetValue(boxed)));
            return h;
        }

        /// <summary>FNV-style hash over every field of the state (reflection based, so new fields are always covered).
        /// For tests and desync detection, not for per-frame use in the hot path.</summary>
        public ulong Checksum()
        {
            ulong h = 14695981039346656037UL;
            h = HashStruct(h, M, MatchFields);
            for (int i = 0; i < F.Length; i++) h = HashStruct(h, F[i], FighterFields);
            for (int i = 0; i < A.Length; i++) h = A[i].Active ? HashStruct(h, A[i], ActorFields) : Mix(h, -1);
            for (int i = 0; i < Hist.Length; i++) h = Mix(h, Hist[i]);
            return h;
        }
    }
}
