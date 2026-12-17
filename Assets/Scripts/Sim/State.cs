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
        public bool Crouching, AirDashUsed, CancelCircuitUsed, WallSplatUsed, ThrowBack;
        public int ComboHits, ComboDamage, Juggle, EchoCount;      // tracked on the fighter being hit
        public int ThrowProtect, Invuln, TechTimer, DummyGuard;
        public int BufMask, BufTimer, ChordMask, ChordTimer, ActChord, ActAge;
        public uint Upgrades;
        public int Unlocks, UpgradeCount, DroneRebuild, CarryDamage;

        public bool Has(Upgrade u) { return (Upgrades & (1u << (int)u)) != 0; }
        /// <summary>Special n (1..4) is unlocked. Special 1 always is.</summary>
        public bool Unlocked(int n) { return (Unlocks & (1 << n)) != 0; }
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
