using System.Collections.Generic;

namespace ScrapCircuit.Sim
{
    public enum DummyMode { Controlled, Stand, Crouch, Jump, BlockAll, BlockAfterFirstHit }

    /// <summary>Training-mode settings. Player 1 (index 1) is the dummy.</summary>
    public sealed class TrainingOptions
    {
        public DummyMode Dummy = DummyMode.Stand;
        public bool InfiniteHealth = true, InfiniteMeter;
    }

    public sealed class MatchConfig
    {
        public int Robot0, Robot1;
        public uint Seed = 1;
        public bool Training;
        public int RoundsToWin, RoundSeconds;   // 0 = use tuning defaults
    }

    /// <summary>
    /// Deterministic 60 Hz fighting simulation. State changes only through Step(inputs).
    /// Card ids: 0..14 = Upgrade enum, 100 + n = unlock Special n.
    /// </summary>
    public sealed partial class GameSim
    {
        public readonly GameData Data;
        public readonly MatchConfig Config;
        public readonly Tuning T;
        public readonly TrainingOptions Training = new TrainingOptions();
        public readonly List<SimEvent> Events = new List<SimEvent>();
        public GameState S = new GameState();

        public const int UnlockCardBase = 100;

        public GameSim(GameData data, MatchConfig config)
        {
            Data = data; Config = config; T = data.T;
            StartMatch();
        }

        public int RoundsToWin { get { return Config.RoundsToWin > 0 ? Config.RoundsToWin : T.RoundsToWin; } }
        public int RoundFrames { get { return (Config.RoundSeconds > 0 ? Config.RoundSeconds : T.RoundSeconds) * 60; } }
        public RobotDef Robot(int p) { return Data.Robots[S.F[p].Robot]; }
        public MoveDef CurrentMove(int p) { return S.F[p].Move >= 0 ? Data.Moves[S.F[p].Move] : null; }

        public GameState Save() { return S.Clone(); }
        public void Load(GameState snapshot) { S.CopyFrom(snapshot); }

        public void StartMatch()
        {
            S = new GameState();
            S.M.Rng = Config.Seed == 0 ? 1u : Config.Seed;
            S.M.MatchWinner = -1;
            for (int p = 0; p < 2; p++)
            {
                S.F[p].Robot = p == 0 ? Config.Robot0 : Config.Robot1;
                S.F[p].Unlocks = 1 << 1;
            }
            StartRound();
            if (Config.Training) S.M.Phase = Phase.Fight;
        }

        void StartRound()
        {
            S.M.Round++;
            for (int i = 0; i < S.A.Length; i++) S.A[i] = default(ActorState);
            for (int p = 0; p < 2; p++) ResetFighter(p, p == 0 ? -T.StartX : T.StartX);
            S.M.Phase = Phase.Intro; S.M.PhaseTimer = T.IntroFrames;
            S.M.RoundTimer = RoundFrames; S.M.RoundWinner = -1; S.M.SuperFreeze = 0;
        }

        void ResetFighter(int p, int x)
        {
            FighterState o = S.F[p];
            var r = Data.Robots[o.Robot];
            var f = new FighterState
            {
                Robot = o.Robot, Wins = o.Wins, Meter = o.Meter, Upgrades = o.Upgrades, Unlocks = o.Unlocks, UpgradeCount = o.UpgradeCount,
                X = x, Facing = x <= 0 ? 1 : -1, Move = -1,
                Health = Fx.Max(r.Health - o.CarryDamage, Fx.Permille(r.Health, T.CarryHealthFloor))
            };
            S.F[p] = f;
        }

        void Emit(EventType type, int player, int x = 0, int y = 0, int a = 0, int b = 0)
        {
            Events.Add(new SimEvent { Type = type, Player = player, X = x, Y = y, A = a, B = b });
        }

        uint NextRandom()
        {
            uint x = S.M.Rng;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            S.M.Rng = x;
            return x;
        }
        int RandomRange(int n) { return n <= 1 ? 0 : (int)(NextRandom() % (uint)n); }

        // ---------------------------------------------------------------- input history

        void PushInput(int p, int bits) { S.Hist[p * GameState.HistLen + (S.M.Frame & (GameState.HistLen - 1))] = (ushort)bits; }
        /// <summary>Raw input of player p, `back` frames ago (0 = this frame).</summary>
        public int In(int p, int back = 0) { return S.Hist[p * GameState.HistLen + ((S.M.Frame - back) & (GameState.HistLen - 1))]; }
        bool InputsLive(int p) { return S.M.Phase == Phase.Fight || (S.M.Phase == Phase.KO && S.F[p].Health > 0); }
        int EffIn(int p) { return InputsLive(p) ? In(p) : 0; }

        int ApplyDummy(int bits)
        {
            switch (Training.Dummy)
            {
                case DummyMode.Controlled: return bits;
                case DummyMode.Crouch: return Btn.Down;
                case DummyMode.Jump: return Btn.Up;
                default: return 0;
            }
        }

        // ---------------------------------------------------------------- step

        /// <summary>Advance exactly one frame (1/60 s).</summary>
        public void Step(InputFrame p0, InputFrame p1)
        {
            Events.Clear();
            S.M.Frame++;
            PushInput(0, p0.Bits);
            PushInput(1, Config.Training ? ApplyDummy(p1.Bits) : p1.Bits);

            switch (S.M.Phase)
            {
                case Phase.Intro:
                    if (S.M.PhaseTimer == T.IntroFrames) Emit(EventType.RoundStart, 0, 0, 0, S.M.Round);
                    if (--S.M.PhaseTimer <= 0) { S.M.Phase = Phase.Fight; Emit(EventType.Fight, 0); }
                    break;
                case Phase.Fight:
                    FightFrame();
                    break;
                case Phase.KO:
                    S.M.PhaseTimer--;
                    // Slow-motion final blow: the world advances every third frame at first.
                    if (S.M.PhaseTimer < T.KoFrames - T.KoSlowFrames || S.M.PhaseTimer % 3 == 0) FightFrame();
                    if (S.M.PhaseTimer <= 0) EnterRoundEnd();
                    break;
                case Phase.RoundEnd:
                    FightFrame();
                    if (--S.M.PhaseTimer <= 0) AfterRoundEnd();
                    break;
                case Phase.CardPick:
                    CardPickFrame();
                    break;
            }
        }

        void FightFrame()
        {
            ReadCommands(0); ReadCommands(1);
            if (S.M.SuperFreeze > 0) { S.M.SuperFreeze--; return; }

            for (int p = 0; p < 2; p++)
            {
                ref FighterState f = ref S.F[p];
                if (f.ThrowProtect > 0) f.ThrowProtect--;
                if (f.Invuln > 0) f.Invuln--;
                if (f.DroneRebuild > 0) f.DroneRebuild--;
                if (f.DummyGuard > 0) f.DummyGuard--;
                CheckTech(p);
                if (f.Hitstop > 0) { f.Hitstop--; continue; }
                TickFighter(p);
                if (OverclockExtraTick(p)) TickFighter(p);
            }
            ResolveBodies();
            TickActors();
            ResolveHits();
            ResolveBodies();

            if (Config.Training)
            {
                if (Training.InfiniteMeter) { S.F[0].Meter = T.MeterMax; S.F[1].Meter = T.MeterMax; }
                return;
            }
            if (S.M.Phase != Phase.Fight) return;

            bool k0 = S.F[0].Health <= 0, k1 = S.F[1].Health <= 0;
            if (k0 || k1) { BeginKO(k0 && k1 ? 2 : k0 ? 1 : 0); return; }
            if (--S.M.RoundTimer <= 0)
            {
                int h0 = S.F[0].Health * 1000 / Robot(0).Health, h1 = S.F[1].Health * 1000 / Robot(1).Health;
                S.M.RoundWinner = h0 > h1 ? 0 : h1 > h0 ? 1 : 2;
                Emit(EventType.TimeUp, S.M.RoundWinner);
                EnterRoundEnd();
            }
        }

        bool OverclockExtraTick(int p)
        {
            ref FighterState f = ref S.F[p];
            if (!f.Has(Upgrade.Overclock) || S.M.Frame % T.OverclockPeriod != 0 || f.Hitstop > 0) return false;
            switch (f.State)
            {
                case FState.Idle: case FState.PreJump: case FState.Air: case FState.Land: case FState.Recover:
                case FState.Dash: case FState.BackDash: case FState.AirDash:
                    return true;
                case FState.Attack:
                    // Never skip an active frame: speed up startup and recovery only.
                    var mv = Data.Moves[f.Move];
                    if (mv.Throw != null && f.MoveFrame >= mv.FirstActive && f.MoveFrame <= mv.LastActive) return false;
                    for (int i = 0; i < mv.Hitboxes.Length; i++)
                        if (f.MoveFrame >= mv.Hitboxes[i].From && f.MoveFrame <= mv.Hitboxes[i].To) return false;
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- rounds, cards, match

        void BeginKO(int winner)
        {
            S.M.RoundWinner = winner;
            S.M.Phase = Phase.KO; S.M.PhaseTimer = T.KoFrames;
            for (int p = 0; p < 2; p++)
            {
                ref FighterState f = ref S.F[p];
                if (f.Health > 0) continue;
                f.Health = 0;
                if (f.State == FState.Thrown || f.State == FState.Throwing) f.State = FState.Idle;
                if (!(f.Y > 0))
                {
                    int away = S.F[1 - p].X <= f.X ? 1 : -1;
                    f.Vx = away * T.KnockdownVx; f.Vy = T.KnockdownVy + 30;
                }
                f.State = FState.AirHit; f.StateFrame = 0; f.Move = -1; f.PushVx = 0;
                if (f.Has(Upgrade.SelfDestruct) && Data.SelfDestructActor >= 0)
                    SpawnActor(Data.SelfDestructActor, p, f.X, f.Y, f.Facing);
            }
            Emit(EventType.KO, winner == 2 ? 2 : 1 - winner, S.F[winner == 2 ? 0 : 1 - winner].X, S.F[winner == 2 ? 0 : 1 - winner].Y);
        }

        void EnterRoundEnd()
        {
            int w = S.M.RoundWinner;
            if (w == 0 || w == 2) S.F[0].Wins++;
            if (w == 1 || w == 2) S.F[1].Wins++;
            S.M.Phase = Phase.RoundEnd; S.M.PhaseTimer = T.RoundEndFrames;
            Emit(EventType.RoundEnd, w);
        }

        void AfterRoundEnd()
        {
            int n = RoundsToWin, w0 = S.F[0].Wins, w1 = S.F[1].Wins;
            if (w0 >= n && w1 >= n && w0 == w1) { S.F[0].Wins = S.F[1].Wins = n - 1; StartRound(); return; }   // decider
            if (w0 >= n || w1 >= n)
            {
                S.M.MatchWinner = w0 > w1 ? 0 : 1;
                S.M.Phase = Phase.MatchEnd;
                Emit(EventType.MatchEnd, S.M.MatchWinner);
                return;
            }
            int w = S.M.RoundWinner;
            if (w < 2 && S.F[1 - w].UpgradeCount < T.MaxUpgrades && BuildOffer(1 - w))
            {
                S.M.Phase = Phase.CardPick; S.M.PhaseTimer = T.CardFrames;
                Emit(EventType.CardOffer, S.M.Picker);
                return;
            }
            StartRound();
        }

        /// <summary>Exactly one special-unlock card while specials are locked, plus unowned universal upgrades.</summary>
        bool BuildOffer(int p)
        {
            ref FighterState f = ref S.F[p];
            var r = Data.Robots[f.Robot];
            int count = 0, o0 = -1, o1 = -1, o2 = -1;

            int locked = 0, lockedMask = 0;
            for (int n = 2; n <= 4; n++) if (r.HasSpecial(n) && !f.Unlocked(n)) { locked++; lockedMask |= 1 << n; }
            if (locked > 0)
            {
                int pick = RandomRange(locked);
                for (int n = 2; n <= 4; n++)
                    if ((lockedMask & (1 << n)) != 0 && pick-- == 0) { o0 = UnlockCardBase + n; count = 1; }
            }
            uint pool = 0; int poolCount = 0;
            for (int u = 0; u < (int)Upgrade.Count; u++) if (!f.Has((Upgrade)u)) { pool |= 1u << u; poolCount++; }
            while (count < 3 && poolCount > 0)
            {
                int pick = RandomRange(poolCount);
                for (int u = 0; u < (int)Upgrade.Count; u++)
                {
                    if ((pool & (1u << u)) == 0 || pick-- != 0) continue;
                    pool &= ~(1u << u); poolCount--;
                    if (count == 0) o0 = u; else if (count == 1) o1 = u; else o2 = u;
                    count++;
                    break;
                }
            }
            if (count == 0) return false;
            S.M.Picker = p; S.M.Offer0 = o0; S.M.Offer1 = o1; S.M.Offer2 = o2; S.M.OfferCount = count;
            S.M.Cursor = count > 1 ? 1 : 0;
            return true;
        }

        void CardPickFrame()
        {
            int p = S.M.Picker;
            int cur = In(p), prev = In(p, 1), pressed = cur & ~prev;
            S.M.PhaseTimer--;
            if ((pressed & Btn.Left) != 0 && S.M.Cursor > 0) { S.M.Cursor--; Emit(EventType.CardMove, p, 0, 0, S.M.Cursor); }
            if ((pressed & Btn.Right) != 0 && S.M.Cursor < S.M.OfferCount - 1) { S.M.Cursor++; Emit(EventType.CardMove, p, 0, 0, S.M.Cursor); }
            bool confirm = (pressed & Btn.L) != 0 && S.M.PhaseTimer < T.CardFrames - T.CardGrace;
            bool timeout = S.M.PhaseTimer <= 0;
            if (!confirm && !timeout) return;
            int card = S.M.Offer(S.M.Cursor);
            ApplyCard(p, card);
            S.F[p].UpgradeCount++;
            Emit(EventType.CardPicked, p, 0, 0, card, timeout && !confirm ? 1 : 0);
            StartRound();
        }

        void ApplyCard(int p, int card)
        {
            if (card >= UnlockCardBase) S.F[p].Unlocks |= 1 << (card - UnlockCardBase);
            else S.F[p].Upgrades |= 1u << card;
        }

        // ---------------------------------------------------------------- training / debug API

        /// <summary>preset: 0 = mid-screen, 1 = P1 cornered on the left, 2 = P2 cornered on the right.</summary>
        public void ResetPositions(int preset = 0)
        {
            int limit = T.StageHalf - 400;
            int x0 = preset == 1 ? -limit : preset == 2 ? limit - 1800 : -T.StartX;
            int x1 = preset == 1 ? -limit + 1800 : preset == 2 ? limit : T.StartX;
            for (int i = 0; i < S.A.Length; i++) S.A[i] = default(ActorState);
            for (int p = 0; p < 2; p++)
            {
                int meter = S.F[p].Meter;
                ResetFighter(p, p == 0 ? x0 : x1);
                S.F[p].Meter = meter;
                S.F[p].Facing = p == 0 ? 1 : -1;
            }
        }

        public void SetUpgrade(int p, Upgrade u, bool on)
        {
            if (on) S.F[p].Upgrades |= 1u << (int)u; else S.F[p].Upgrades &= ~(1u << (int)u);
        }

        /// <summary>Lock or unlock Special n (2..4).</summary>
        public void SetUnlock(int p, int n, bool on)
        {
            if (n < 2 || n > 4) return;
            if (on) S.F[p].Unlocks |= 1 << n; else S.F[p].Unlocks &= ~(1 << n);
        }

        public void SetMeter(int p, int meter) { S.F[p].Meter = Fx.Clamp(meter, 0, T.MeterMax); }
        public void SetHealth(int p, int health) { S.F[p].Health = Fx.Clamp(health, 1, Robot(p).Health); }

        // ---------------------------------------------------------------- queries for presentation / AI

        public Rect Hurtbox(int p)
        {
            ref FighterState f = ref S.F[p];
            var r = Data.Robots[f.Robot];
            int w, h;
            if (f.Y > 0) { w = r.AirW; h = r.AirH; }
            else if (f.Crouching) { w = r.CrouchW; h = r.CrouchH; }
            else { w = r.StandW; h = r.StandH; }
            return new Rect(f.X - w / 2, f.Y, f.X + w / 2, f.Y + h);
        }

        /// <summary>Fills buf with the fighter's hitboxes active this frame; returns how many.</summary>
        public int ActiveHitboxes(int p, Rect[] buf)
        {
            ref FighterState f = ref S.F[p];
            if (f.State != FState.Attack || f.Move < 0) return 0;
            var mv = Data.Moves[f.Move];
            int n = 0;
            for (int i = 0; i < mv.Hitboxes.Length && n < buf.Length; i++)
            {
                var hb = mv.Hitboxes[i];
                if (f.MoveFrame >= hb.From && f.MoveFrame <= hb.To) buf[n++] = Rect.FromBox(f.X, f.Y, f.Facing, hb.X, hb.Y, hb.W, hb.H);
            }
            return n;
        }

        public bool ActorHitbox(int i, out Rect rect)
        {
            ref ActorState a = ref S.A[i];
            rect = default(Rect);
            if (!a.Active) return false;
            var d = Data.Actors[a.Def];
            if (!d.HasHit) return false;
            rect = Rect.FromBox(a.X, a.Y, a.Facing, d.BoxX, d.BoxY, d.BoxW, d.BoxH);
            return ActorHitActive(ref a, d);
        }

        public bool ActorHurtbox(int i, out Rect rect)
        {
            ref ActorState a = ref S.A[i];
            rect = default(Rect);
            if (!a.Active) return false;
            var d = Data.Actors[a.Def];
            if (d.Hp <= 0) return false;
            rect = Rect.FromBox(a.X, a.Y, a.Facing, d.HurtX, d.HurtY, d.HurtW, d.HurtH);
            return true;
        }

        /// <summary>True when the fighter could start a new action this frame.</summary>
        public bool Actionable(int p)
        {
            FState s = S.F[p].State;
            return S.F[p].Hitstop == 0 && (s == FState.Idle || s == FState.Air);
        }
    }
}
