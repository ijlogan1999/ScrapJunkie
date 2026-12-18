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
        /// <summary>Optional cards each fighter starts the match with (pre-built opponents, tests). They do not
        /// count toward the per-match upgrade limit.</summary>
        public int[] Build0, Build1;
    }

    /// <summary>
    /// Deterministic 60 Hz fighting simulation. State changes only through Step(inputs).
    /// Card ids: 0..14 = Upgrade enum, 100 + path * 4 + (n - 1) = special n of a path (see GameData.Cards).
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
                // A robot that defines its own specials (the path kits, when fielded directly) starts with Special 1.
                // The base robot defines none: every special comes from a card.
                var r = Data.Robots[S.F[p].Robot];
                if (r.SpecialMove[1] >= 0) S.F[p].SetSp(1, r.SpecialMove[1]);
                int[] build = p == 0 ? Config.Build0 : Config.Build1;
                if (build != null) for (int i = 0; i < build.Length; i++) ApplyCard(p, build[i]);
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
                Robot = o.Robot, Wins = o.Wins, Meter = o.Meter, Upgrades = o.Upgrades, UpgradeCount = o.UpgradeCount,
                Sp1 = o.Sp1, Sp2 = o.Sp2, Sp3 = o.Sp3, Sp4 = o.Sp4, SuperP1 = o.SuperP1, PathP1 = o.PathP1, SuperLightP1 = o.SuperLightP1, SuperMedP1 = o.SuperMedP1,
                PartHead = o.PartHead, PartArms = o.PartArms, PartChest = o.PartChest, PartLegs = o.PartLegs,
                StSpeed = o.StSpeed, StPower = o.StPower, StArmor = o.StArmor, StWeight = o.StWeight, StCharge = o.StCharge,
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

        readonly int[] cardBuf = new int[64];

        /// <summary>True when the fighter could take this part now: not owned, its body slot still holds the stock
        /// part, its prerequisite is installed, and for a special there is a free special slot.</summary>
        public bool CardAvailable(int p, CardDef c)
        {
            ref FighterState f = ref S.F[p];
            if (f.Part(c.Body) >= 0) return false;
            if (c.IsSpecial)
            {
                if (c.Move < 0 || f.SlotOfMove(c.Move) != 0) return false;
                if (f.Unlocked(1) && f.Unlocked(2) && f.Unlocked(3) && f.Unlocked(4)) return false;
                if (c.Requires >= 0) { CardDef req = Data.Card(c.Requires); if (req == null || f.SlotOfMove(req.Move) == 0) return false; }
                return true;
            }
            return !f.Has(c.Upgrade);
        }

        int Candidates(int p, int path, bool firstPick, int ex0, int ex1)
        {
            int n = 0;
            for (int i = 0; i < Data.Cards.Count && n < cardBuf.Length; i++)
            {
                CardDef c = Data.Cards[i];
                if (c.Id == ex0 || c.Id == ex1) continue;
                if (path >= 0 && c.Path != path) continue;
                // The first part of a match is always a core: a path's chest piece. Only the torso changes.
                if (firstPick && !(c.IsSpecial && c.Requires < 0 && c.Body == BodySlot.Chest)) continue;
                if (CardAvailable(p, c)) cardBuf[n++] = c.Id;
            }
            return n;
        }

        /// <summary>
        /// Before a fighter has a path: three cores (chest parts) from three different paths. After that: one
        /// guaranteed card from the fighter's own path plus two drawn at random from the whole pool.
        /// </summary>
        bool BuildOffer(int p)
        {
            ref FighterState f = ref S.F[p];
            int o0 = -1, o1 = -1, o2 = -1, count = 0, n;
            bool first = f.Path < 0;
            if (!first)
            {
                n = Candidates(p, f.Path, false, -1, -1);
                if (n > 0) { o0 = cardBuf[RandomRange(n)]; count = 1; }
            }
            for (int pass = 0; pass < 2 && count < 3; pass++)
            {
                // pass 0 keeps the first-pick rule; pass 1 fills any gap from the whole pool
                while (count < 3)
                {
                    n = Candidates(p, -1, first && pass == 0, count > 0 ? o0 : -1, count > 1 ? o1 : -1);
                    if (n == 0) break;
                    int card = cardBuf[RandomRange(n)];
                    if (count == 0) o0 = card; else if (count == 1) o1 = card; else o2 = card;
                    count++;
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

        /// <summary>Installs a body part: whatever was in its body slot comes off first.</summary>
        void ApplyCard(int p, int card)
        {
            CardDef c = Data.Card(card);
            if (c == null) return;
            ref FighterState f = ref S.F[p];
            int old = f.Part(c.Body);
            if (old == card) return;
            if (old >= 0) RemoveCard(p, old);
            if (c.IsSpecial)
            {
                if (f.SlotOfMove(c.Move) == 0)
                {
                    int slot = 0;
                    for (int n = 4; n >= 1; n--) if (!f.Unlocked(n)) slot = n;      // first free slot
                    if (slot == 0) return;                                           // four specials already
                    f.SetSp(slot, c.Move);
                }
            }
            else f.Upgrades |= 1u << card;
            f.SetPart(c.Body, card);
            // The first part with a path decides which type of part is guaranteed in later offers.
            if (f.Path < 0 && c.Path >= 0) f.PathP1 = c.Path + 1;
            RecomputeStats(p);
        }

        void RemoveCard(int p, int card)
        {
            CardDef c = Data.Card(card);
            if (c == null) return;
            ref FighterState f = ref S.F[p];
            if (c.IsSpecial) { int slot = f.SlotOfMove(c.Move); if (slot != 0) f.SetSp(slot, -1); }
            else f.Upgrades &= ~(1u << card);
            if (f.Part(c.Body) == card) f.SetPart(c.Body, -1);
            RecomputeStats(p);
        }

        /// <summary>Stat totals are the sum over the installed parts, clamped to +/- Stat.Limit.</summary>
        void RecomputeStats(int p)
        {
            ref FighterState f = ref S.F[p];
            int sp = 0, pw = 0, ar = 0, wt = 0, ch = 0;
            for (int b = 0; b < BodySlot.Count; b++)
            {
                CardDef c = Data.Card(f.Part(b));
                if (c == null) continue;
                sp += c.Stats[Stat.Speed]; pw += c.Stats[Stat.Power]; ar += c.Stats[Stat.Armor]; wt += c.Stats[Stat.Weight]; ch += c.Stats[Stat.Charge];
            }
            f.StSpeed = Fx.Clamp(sp, -Stat.Limit, Stat.Limit); f.StPower = Fx.Clamp(pw, -Stat.Limit, Stat.Limit);
            f.StArmor = Fx.Clamp(ar, -Stat.Limit, Stat.Limit); f.StWeight = Fx.Clamp(wt, -Stat.Limit, Stat.Limit);
            f.StCharge = Fx.Clamp(ch, -Stat.Limit, Stat.Limit);
            // Supers follow the parts: torso = heavy, arms = light, legs = medium, each from that part's type.
            f.SuperP1 = PartSuper(f.Part(BodySlot.Chest)) + 1;
            f.SuperLightP1 = PartSuper(f.Part(BodySlot.Arms)) + 1;
            f.SuperMedP1 = PartSuper(f.Part(BodySlot.Legs)) + 1;
        }

        int PartSuper(int card)
        {
            CardDef c = Data.Card(card);
            return c != null && c.Path >= 0 && c.Path < Data.Paths.Count ? Data.Paths[c.Path].Super : -1;
        }

        /// <summary>Meter a super of this tier costs.</summary>
        public int SuperCost(int tier, MoveDef m)
        {
            return tier == SuperTier.Light ? T.SuperLightCost : tier == SuperTier.Medium ? T.SuperMedCost : m.MeterCost;
        }

        /// <summary>Damage of a super of this tier, as permille of the full super.</summary>
        public int SuperDamageScale(int tier)
        {
            return tier == SuperTier.Light ? T.SuperLightDamage : tier == SuperTier.Medium ? T.SuperMedDamage : 1000;
        }

        /// <summary>Damage scale for hits of the move a fighter is performing (1000 unless it is a light or medium super).</summary>
        int TierScale(ref FighterState f)
        {
            if (f.SuperTier == SuperTier.Heavy || f.State != FState.Attack && f.State != FState.Throwing) return 1000;
            if (f.Move < 0 || Data.Moves[f.Move].Kind != MoveKind.Super) return 1000;
            return SuperDamageScale(f.SuperTier);
        }

        /// <summary>A movement speed after the fighter's Speed stat.</summary>
        int Spd(ref FighterState f, int v) { return v * (1000 + f.StSpeed) / 1000; }

        /// <summary>Training/debug: install or remove any part. Installing replaces the part in the same body slot.</summary>
        public void SetCard(int p, int card, bool on)
        {
            if (Data.Card(card) == null) return;
            if (on) ApplyCard(p, card); else RemoveCard(p, card);
        }

        public bool HasCard(int p, int card)
        {
            CardDef c = Data.Card(card);
            if (c == null) return false;
            return c.IsSpecial ? S.F[p].SlotOfMove(c.Move) != 0 : S.F[p].Has(c.Upgrade);
        }

        /// <summary>Training/debug: set or clear (-1) the part type that is guaranteed in the build's offers.</summary>
        public void SetPath(int p, int path)
        {
            S.F[p].PathP1 = path + 1;
        }

        /// <summary>The move a fighter's special slot n (1..4) performs on the ground or in the air, or -1.</summary>
        public int SpecialFor(int p, int n, bool air)
        {
            int idx = S.F[p].SpMove(n);
            if (idx < 0) return -1;
            MoveDef m = Data.Moves[idx];
            return air ? m.AirVersion : (m.GroundOk ? idx : -1);
        }

        /// <summary>The fighter's heavy super (L+M+H): its torso's, or the robot's own basic super with a stock torso.</summary>
        public int SuperFor(int p, bool air) { return SuperFor(p, SuperTier.Heavy, air); }

        /// <summary>The super of a tier (SuperTier), or -1. Light comes from the arms, medium from the legs.</summary>
        public int SuperFor(int p, int tier, bool air)
        {
            ref FighterState f = ref S.F[p];
            int v = tier == SuperTier.Light ? f.SuperLightP1 : tier == SuperTier.Medium ? f.SuperMedP1 : f.SuperP1;
            if (v > 0) { MoveDef m = Data.Moves[v - 1]; return air ? m.AirVersion : (m.GroundOk ? v - 1 : -1); }
            if (tier != SuperTier.Heavy) return -1;
            var r = Data.Robots[f.Robot];
            return air ? r.AirSlots[(int)Slot.Super] : r.Slots[(int)Slot.Super];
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
            S.F[p].SetSp(n, on ? Robot(p).SpecialMove[n] : -1);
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
