namespace ScrapCircuit.Sim
{
    public sealed partial class GameSim
    {
        struct Act
        {
            public int Type;    // 0 nothing, 1 move, 2 dash, 3 back dash, 4 air dash
            public int Move, Rank;
        }

        static Act Nothing(int rank) { return new Act { Type = 0, Move = -1, Rank = rank }; }
        static Act MoveAct(int move, int rank) { return move >= 0 ? new Act { Type = 1, Move = move, Rank = rank } : Nothing(rank); }
        static int Rank(int chord) { return Fx.Min(3, Fx.PopCount(chord & Btn.Attack)); }

        // ---------------------------------------------------------------- commands

        /// <summary>Press detection, chord building (3-frame window) and the 5-frame buffer.</summary>
        void ReadCommands(int p)
        {
            ref FighterState f = ref S.F[p];
            if (f.TechTimer > 0) f.TechTimer--;
            if (f.ChordTimer > 0) f.ChordTimer--;
            if (!InputsLive(p)) { f.BufTimer = 0; f.ChordTimer = 0; return; }

            int pressed = In(p) & ~In(p, 1) & Btn.Attack;
            if (pressed != 0)
            {
                if (f.ChordTimer > 0) f.ChordMask |= pressed;
                else { f.ChordMask = pressed; f.ChordTimer = T.ChordWindow; }
                f.BufMask = f.ChordMask;
                f.BufDir = EffIn(p) & (Btn.Left | Btn.Right | Btn.Down);
                f.BufTimer = T.BufferFrames;
                if ((f.ChordMask & (Btn.L | Btn.M)) == (Btn.L | Btn.M)) f.TechTimer = T.TechBuffer;
            }
            else if (f.BufTimer > 0 && f.Hitstop == 0 && S.M.SuperFreeze == 0) f.BufTimer--;
        }

        int MoveFor(RobotDef r, Slot s, bool air) { return air ? r.AirSlots[(int)s] : r.Slots[(int)s]; }

        /// <summary>Maps a chord to an action. Priority: 3 buttons, then pairs, then single buttons.</summary>
        Act Resolve(int p, int mask)
        {
            ref FighterState f = ref S.F[p];
            var r = Data.Robots[f.Robot];
            // Directions count if held now or when the buttons were pressed, so a buffered forward + H stays forward + H.
            int inp = EffIn(p) | f.BufDir;
            bool air = f.Airborne;
            bool down = (inp & Btn.Down) != 0;
            bool back = (inp & (f.Facing > 0 ? Btn.Left : Btn.Right)) != 0;
            bool L = (mask & Btn.L) != 0, M = (mask & Btn.M) != 0, H = (mask & Btn.H) != 0, Sp = (mask & Btn.S) != 0;
            int n = Fx.PopCount(mask & Btn.Attack);

            if (n >= 3)
            {
                if (L && M && H)
                {
                    int mv = SuperFor(p, air);
                    if (mv >= 0 && f.Meter >= Data.Moves[mv].MeterCost) return MoveAct(mv, 3);
                }
                else if (L && M && Sp)
                {
                    int mv = MoveFor(r, Slot.Emp, air);
                    if (f.Has(Upgrade.EmpBurst) && mv >= 0 && f.Meter >= Data.Moves[mv].MeterCost) return MoveAct(mv, 3);
                }
                else if (M && H && Sp)
                {
                    int mv = MoveFor(r, Slot.Grapple, air);
                    if (f.Has(Upgrade.GrappleClaw) && mv >= 0) return MoveAct(mv, 3);
                }
            }
            if (n >= 2)
            {
                if (L && M) return air ? Nothing(2) : MoveAct(r.Slots[(int)Slot.Throw], 2);
                if (M && H)
                {
                    if (air) return f.Has(Upgrade.RocketBoosters) && !f.AirDashUsed ? new Act { Type = 4, Move = -1, Rank = 2 } : Nothing(2);
                    if (down && f.Has(Upgrade.ShockwaveStomp)) return MoveAct(r.Slots[(int)Slot.Stomp], 2);
                    return new Act { Type = back ? 3 : 2, Move = -1, Rank = 2 };
                }
                if (L && H)
                {
                    if (air) return Nothing(2);
                    if (down && f.Has(Upgrade.Turret)) return MoveAct(r.Slots[(int)Slot.Turret], 2);
                    return MoveAct(r.Slots[(int)Slot.Parry], 2);
                }
                if (Sp)
                {
                    int num = L ? 2 : M ? 3 : 4;
                    if (!f.Unlocked(num)) return Nothing(2);     // locked specials do nothing
                    return MoveAct(SpecialFor(p, num, air), 2);
                }
            }
            if (Sp) return MoveAct(SpecialFor(p, 1, air), 1);
            int b = H ? 2 : M ? 1 : L ? 0 : -1;
            if (b < 0) return Nothing(0);
            if (!air && !down && b > 0)
            {
                // Part moves: forward + H is the arms, forward + M the legs, back + H the head, back + M the torso.
                bool fwd = (inp & (f.Facing > 0 ? Btn.Right : Btn.Left)) != 0;
                int body = fwd && !back ? (b == 2 ? BodySlot.Arms : BodySlot.Legs) : back && !fwd ? (b == 2 ? BodySlot.Head : BodySlot.Chest) : -1;
                int pm = body >= 0 ? PartMove(p, body) : -1;
                if (pm >= 0) return MoveAct(pm, 1);
            }
            Slot slot = (air ? Slot.JL : down ? Slot.S2L : Slot.S5L) + b;
            return MoveAct(MoveFor(r, slot, air), 1);
        }

        void TryExecute(int p)
        {
            ref FighterState f = ref S.F[p];
            if (f.BufTimer <= 0) return;
            bool free = f.State == FState.Idle || f.State == FState.Air || (f.State == FState.AirDash && f.StateFrame >= T.AirDashActFrame);
            MoveDef cur = f.State == FState.Attack ? Data.Moves[f.Move] : null;
            bool inStartup = cur != null && f.Contact == 0 && f.MoveFrame <= cur.Startup && cur.Kind != MoveKind.Super;
            bool kara = f.ActChord != 0 && f.BufMask != f.ActChord && (f.BufMask & f.ActChord) == f.ActChord && f.ActAge <= T.KaraFrames
                        && (inStartup || f.State == FState.Dash || f.State == FState.BackDash || f.State == FState.AirDash);
            bool canCancel = cur != null && f.Contact != 0 && f.ContactAge <= T.CancelWindow;
            bool feintable = inStartup && !cur.Feint;
            if (!free && !kara && !canCancel && !feintable) return;

            Act a = Resolve(p, f.BufMask);
            if (free)
            {
                f.BufTimer = 0;
                if (a.Type != 0) StartAct(p, a, false);
                return;
            }
            if (kara && a.Rank > Rank(f.ActChord))
            {
                // A bigger chord completed within the window: replace the action that the first press started.
                f.BufTimer = 0;
                if (a.Type != 0) StartAct(p, a, false);
                else { f.Move = -1; f.ActChord = 0; f.State = f.Y > 0 ? FState.Air : FState.Idle; f.StateFrame = 0; }
                return;
            }
            if (a.Type != 1) return;
            MoveDef t = Data.Moves[a.Move];
            if (canCancel)
            {
                if (cur.Kind == MoveKind.Normal && cur.Level == 2 && !cur.IsChain4 && f.ChainCount >= 3 && f.Has(Upgrade.ChainLink)
                    && t.Kind == MoveKind.Normal && t.Level == 2 && Robot(p).Slots[(int)Slot.Chain4] >= 0)
                {
                    a.Move = Robot(p).Slots[(int)Slot.Chain4];
                    t = Data.Moves[a.Move];
                }
                if (CancelAllowed(ref f, cur, t)) { f.BufTimer = 0; StartAct(p, a, true); return; }
            }
            if (feintable && t.Feint) { f.BufTimer = 0; StartAct(p, a, true); }
        }

        bool CancelAllowed(ref FighterState f, MoveDef cur, MoveDef t)
        {
            switch (t.Kind)
            {
                case MoveKind.Normal:
                    return cur.Kind == MoveKind.Normal && cur.CancelChain && (t.Level > cur.Level || (t.IsChain4 && !cur.IsChain4)
                        || (t.IsCommand && !cur.IsCommand && t.Level >= cur.Level));
                case MoveKind.Special:
                    if (cur.Kind == MoveKind.Normal) return cur.CancelSpecial;
                    return cur.Kind == MoveKind.Special && f.Has(Upgrade.CancelCircuit) && !f.CancelCircuitUsed && t.Index != cur.Index;
                case MoveKind.Super:
                    return (cur.Kind == MoveKind.Normal || cur.Kind == MoveKind.Special) && cur.CancelSuper;
            }
            return false;
        }

        void StartAct(int p, Act a, bool cancel)
        {
            ref FighterState f = ref S.F[p];
            int chord = f.BufMask;
            if (a.Type == 1)
            {
                StartMove(p, a.Move, cancel);
                // L+M+H begins the super chain at its first segment.
                f.SuperSeg = Data.Moves[a.Move].Kind == MoveKind.Super ? 1 : 0;
            }
            else if (a.Type == 4) StartAirDash(p);
            else StartDash(p, a.Type == 3);
            f.ActChord = chord; f.ActAge = 0;
        }

        void FaceOpponent(int p)
        {
            int dx = S.F[1 - p].X - S.F[p].X;
            if (dx != 0) S.F[p].Facing = dx > 0 ? 1 : -1;
        }

        void StartMove(int p, int idx, bool cancel)
        {
            ref FighterState f = ref S.F[p];
            var mv = Data.Moves[idx];
            MoveDef cur = f.State == FState.Attack && f.Move >= 0 ? Data.Moves[f.Move] : null;
            if (cancel && cur != null && cur.Kind == MoveKind.Special && mv.Kind == MoveKind.Special) f.CancelCircuitUsed = true;
            f.ChainCount = mv.Kind == MoveKind.Normal ? (cancel && cur != null && cur.Kind == MoveKind.Normal ? f.ChainCount + 1 : 1) : 0;
            if (!cancel && f.Y == 0) FaceOpponent(p);
            f.State = FState.Attack; f.StateFrame = 0;
            f.Move = idx; f.MoveFrame = 0; f.MoveHitMask = 0; f.Contact = 0; f.ContactAge = 0;
            // Combo assist: a normal started while the opponent is reeling steps in far enough to reach them.
            FState os = S.F[1 - p].State;
            f.ComboPull = mv.Kind == MoveKind.Normal && (os == FState.HitStun || os == FState.AirHit);
            f.JumpCancel = false;
            f.ArmorLeft = mv.ArmorHits > 0 ? mv.ArmorHits : (f.Has(Upgrade.BerserkerPlating) && mv.HasHit ? 1 : 0);
            f.Crouching = mv.Crouch;
            f.Meter -= mv.MeterCost;
            if (f.Meter < 0) f.Meter = 0;
            AddMeter(p, mv.MeterGain);
            Emit(EventType.MoveStart, p, f.X, f.Y, idx);
            if (mv.SuperFreeze > 0)
            {
                S.M.SuperFreeze = mv.SuperFreeze; S.M.SuperOwner = p;
                Emit(EventType.SuperFlash, p, f.X, f.Y, idx);
            }
        }

        void StartDash(int p, bool back)
        {
            ref FighterState f = ref S.F[p];
            FaceOpponent(p);
            f.State = back ? FState.BackDash : FState.Dash; f.StateFrame = 0; f.Move = -1; f.Crouching = false;
            Emit(back ? EventType.BackDash : EventType.Dash, p, f.X, f.Y);
        }

        void StartAirDash(int p)
        {
            ref FighterState f = ref S.F[p];
            int inp = EffIn(p);
            bool back = (inp & (f.Facing > 0 ? Btn.Left : Btn.Right)) != 0;
            f.State = FState.AirDash; f.StateFrame = 0; f.Move = -1; f.AirDashUsed = true;
            f.Vx = (back ? -f.Facing : f.Facing) * Spd(ref f, Robot(p).AirDashSpeed); f.Vy = 0;
            Emit(EventType.AirDash, p, f.X, f.Y);
        }

        void AddMeter(int p, int amount)
        {
            ref FighterState f = ref S.F[p];
            if (amount <= 0 || f.Meter >= T.MeterMax) return;
            f.Meter += Fx.Max(1, Fx.Permille(amount, 1000 + f.StCharge));
            if (f.Meter >= T.MeterMax) { f.Meter = T.MeterMax; Emit(EventType.MeterFull, p, f.X, f.Y); }
        }

        void SetIdle(ref FighterState f)
        {
            f.State = FState.Idle; f.StateFrame = 0; f.Move = -1; f.ActChord = 0; f.ChainCount = 0;
        }

        // ---------------------------------------------------------------- tick

        void TickFighter(int p)
        {
            PreTransition(p);
            if (InputsLive(p) && TryJumpCancel(p)) { UpdateState(p); Integrate(p); return; }
            if (InputsLive(p)) TryExecute(p);
            UpdateState(p);
            Integrate(p);
        }

        /// <summary>Holding up after a launcher lands cancels its recovery into a jump that chases the opponent.</summary>
        bool TryJumpCancel(int p)
        {
            ref FighterState f = ref S.F[p];
            if (f.State != FState.Attack || !f.JumpCancel || f.Contact != 1 || f.ContactAge > T.CancelWindow || f.Y != 0) return false;
            if ((EffIn(p) & Btn.Up) == 0) return false;
            f.State = FState.PreJump; f.StateFrame = 0; f.Move = -1; f.ActChord = 0; f.Vx = 0; f.Crouching = false;
            f.JumpCancel = false; f.ChaseJump = true;
            return true;
        }

        /// <summary>Expire finished states first, so a fighter is actionable on the exact frame it recovers.</summary>
        void PreTransition(int p)
        {
            ref FighterState f = ref S.F[p];
            var r = Data.Robots[f.Robot];
            switch (f.State)
            {
                case FState.HitStun: case FState.BlockStun: case FState.Getup:
                    if (f.StateTimer <= 0) { SetIdle(ref f); f.ThrowProtect = T.ThrowProtect; f.Crouching = false; }
                    else f.StateTimer--;
                    break;
                case FState.Land: case FState.Recover: case FState.Stunned:
                    if (f.StateTimer <= 0) SetIdle(ref f); else f.StateTimer--;
                    break;
                case FState.Knockdown:
                    if (f.StateTimer <= 0)
                    {
                        if (f.Health <= 0 && !Config.Training) { f.State = FState.KO; f.StateFrame = 0; }
                        else { f.State = FState.Getup; f.StateFrame = 0; f.StateTimer = T.GetupFrames; f.Invuln = T.GetupFrames + 1; }
                    }
                    else f.StateTimer--;
                    break;
                case FState.Attack:
                    if (f.MoveFrame >= Data.Moves[f.Move].Total)
                    {
                        if (f.Y > 0) { f.State = FState.Air; f.StateFrame = 0; f.Move = -1; }
                        else SetIdle(ref f);
                    }
                    break;
                case FState.Dash:
                    if (f.StateFrame >= r.DashFFrames) { SetIdle(ref f); f.Vx = 0; }
                    break;
                case FState.BackDash:
                    if (f.StateFrame >= r.DashBFrames) { SetIdle(ref f); f.Vx = 0; }
                    break;
                case FState.AirDash:
                    if (f.StateFrame >= r.AirDashFrames) { f.State = FState.Air; f.StateFrame = 0; f.Vx /= 2; }
                    break;
            }
        }

        bool DoubleTap(int p, int dirBit)
        {
            if ((In(p) & dirBit) == 0 || (In(p, 1) & dirBit) != 0) return false;
            for (int i = 2; i <= T.DoubleTapWindow; i++)
                if ((In(p, i) & dirBit) != 0) return true;
            return false;
        }

        void UpdateState(int p)
        {
            ref FighterState f = ref S.F[p];
            var r = Data.Robots[f.Robot];
            int inp = EffIn(p);
            f.StateFrame++;
            if (f.ActAge < 100) f.ActAge++;

            switch (f.State)
            {
                case FState.Idle:
                {
                    if (f.ComboHits > 0)
                    {
                        Emit(EventType.ComboEnd, p, f.X, f.Y, f.ComboHits, f.ComboDamage);
                        if (Config.Training && Training.InfiniteHealth) f.Health = r.Health;
                    }
                    f.ComboHits = 0; f.ComboDamage = 0; f.Juggle = 0; f.EchoCount = 0; f.WallSplatUsed = false;
                    f.CancelCircuitUsed = false; f.AirDashUsed = false;
                    FaceOpponent(p);
                    int fwdBit = f.Facing > 0 ? Btn.Right : Btn.Left, backBit = f.Facing > 0 ? Btn.Left : Btn.Right;
                    if ((inp & Btn.Up) != 0)
                    {
                        f.State = FState.PreJump; f.StateFrame = 0; f.Vx = 0; f.Crouching = false;
                    }
                    else if ((inp & Btn.Down) != 0) { f.Crouching = true; f.Vx = 0; }
                    else
                    {
                        f.Crouching = false;
                        if (InputsLive(p) && DoubleTap(p, fwdBit)) { StartDash(p, false); f.ActChord = 0; goto case FState.Dash; }
                        if (InputsLive(p) && DoubleTap(p, backBit)) { StartDash(p, true); f.ActChord = 0; goto case FState.BackDash; }
                        f.Vx = (inp & fwdBit) != 0 ? f.Facing * Spd(ref f, r.WalkF) : (inp & backBit) != 0 ? -f.Facing * Spd(ref f, r.WalkB) : 0;
                    }
                    break;
                }
                case FState.PreJump:
                    f.Vx = 0;
                    if (f.StateFrame >= T.PreJumpFrames)
                    {
                        int dir = (inp & Btn.Right) != 0 ? 1 : (inp & Btn.Left) != 0 ? -1 : 0;
                        if (f.ChaseJump) { FaceOpponent(p); if (dir == 0) dir = f.Facing; f.ChaseJump = false; }
                        f.State = FState.Air; f.StateFrame = 0; f.Vy = r.JumpVy; f.Vx = dir * Spd(ref f, r.JumpVx); f.AirDashUsed = false;
                        Emit(EventType.Jump, p, f.X, f.Y);
                    }
                    break;
                case FState.Dash:
                    f.Vx = f.Facing * Spd(ref f, r.DashFSpeed);
                    break;
                case FState.BackDash:
                    f.Vx = -f.Facing * Spd(ref f, r.DashBSpeed);
                    break;
                case FState.AirDash:
                    f.Vy = 0;
                    break;
                case FState.Attack:
                    UpdateAttack(p);
                    break;
                case FState.Throwing:
                    UpdateThrowing(p);
                    break;
                case FState.Thrown:
                    UpdateThrown(p);
                    break;
                case FState.HitStun: case FState.BlockStun: case FState.Land: case FState.Recover: case FState.Stunned:
                case FState.Knockdown: case FState.Getup: case FState.KO:
                    if (f.Y == 0) f.Vx = 0;
                    break;
            }
        }

        void UpdateAttack(int p)
        {
            ref FighterState f = ref S.F[p];
            var mv = Data.Moves[f.Move];
            int k = ++f.MoveFrame;
            if (f.SuperSeg > 0 && k == Fx.Min(mv.LastActive + T.SuperLinkFrames, mv.Total) && TryChainSuper(p)) return;
            if (f.Contact != 0) f.ContactAge++;
            bool air = f.Y > 0 || f.Vy > 0;
            if (!air) f.Vx = 0;
            for (int i = 0; i < mv.Motions.Length; i++)
                if (k >= mv.Motions[i].From && k <= mv.Motions[i].To) f.Vx = f.Facing * mv.Motions[i].Vx;
            if (f.ComboPull && k <= mv.Startup && mv.Hitboxes.Length > 0)
            {
                ref FighterState v = ref S.F[1 - p];
                Rect hurt = Hurtbox(1 - p);
                int reach = mv.Hitboxes[0].X + mv.Hitboxes[0].W + (hurt.X1 - hurt.X0) / 2 - T.ComboPullMargin;
                int gap = Fx.Abs(v.X - f.X);
                if (gap > reach)
                {
                    int limit = T.StageHalf - Robot(p).BodyHalf;
                    f.X = Fx.Clamp(f.X + (v.X > f.X ? 1 : -1) * Fx.Min(T.ComboPullSpeed, gap - reach), -limit, limit);
                }
            }
            for (int i = 0; i < mv.Effects.Length; i++)
                if (mv.Effects[i].Frame == k) DoEffect(p, mv.Effects[i]);
            if (k == mv.FirstActive && mv.HasHit) Emit(EventType.Swing, p, f.X, f.Y, mv.Level);
        }

        /// <summary>
        /// The super is a chain: start (torso), middle (arms), end (legs). When a segment's active frames are over
        /// and it connected (hit or blocked), the next segment starts straight away. After a clean hit the attacker
        /// is also placed in front of the opponent so segments of different reach still link up.
        /// </summary>
        bool TryChainSuper(int p)
        {
            ref FighterState f = ref S.F[p];
            ref FighterState v = ref S.F[1 - p];
            int seg = f.SuperSeg;
            MoveDef cur = Data.Moves[f.Move];
            int next = cur.Kind == MoveKind.Super && seg < 3 ? SuperSegment(p, seg) : -1;
            bool hit = v.State == FState.HitStun || v.State == FState.AirHit;
            bool connected = hit || v.State == FState.BlockStun;
            if (next < 0 || !connected || f.Y > 0 || !Data.Moves[next].GroundOk) { f.SuperSeg = 0; return false; }
            MoveDef nm = Data.Moves[next];
            if (hit)
            {
                int dir = v.X >= f.X ? 1 : -1;
                int limit = T.StageHalf - Robot(p).BodyHalf;
                int to = Fx.Clamp(v.X - dir * T.SuperTrackDist, -limit, limit);
                if (Fx.Abs(to - f.X) > 400) Emit(EventType.Teleport, p, f.X, f.Y, to);
                f.X = to; f.Facing = dir; f.PushVx = 0;
                // Keep a grounded opponent reeling until the next segment can reach them.
                if (v.State == FState.HitStun && v.StateTimer < nm.Startup + 4) v.StateTimer = nm.Startup + 4;
            }
            StartMove(p, next, true);
            f.SuperSeg = seg + 1;
            return true;
        }

        void DoEffect(int p, EffectDef e)
        {
            ref FighterState f = ref S.F[p];
            ref FighterState o = ref S.F[1 - p];
            switch (e.Type)
            {
                case EffectType.Vel:
                    f.Vx = f.Facing * e.A; f.Vy = e.B;
                    break;
                case EffectType.Spawn:
                    SpawnActor(e.Actor, p, f.X + f.Facing * e.A, f.Y + e.B, f.Facing);
                    break;
                case EffectType.Teleport:
                {
                    int from = f.X, limit = T.StageHalf - Robot(p).BodyHalf;
                    if (e.Mode == TeleportMode.Rel) f.X += f.Facing * e.A;
                    else if (e.Mode == TeleportMode.Dir)
                    {
                        bool back = (EffIn(p) & (f.Facing > 0 ? Btn.Left : Btn.Right)) != 0;
                        f.X += (back ? -f.Facing : f.Facing) * e.A;
                    }
                    else
                    {
                        int side = o.X >= f.X ? 1 : -1;
                        f.X = o.X + side * e.A;
                        if (f.X > limit || f.X < -limit) f.X = o.X - side * e.A;   // no room behind: stay in front
                        else f.Facing = -side;
                    }
                    f.X = Fx.Clamp(f.X, -limit, limit);
                    Emit(EventType.Teleport, p, from, f.Y, f.X);
                    break;
                }
                case EffectType.Drone:
                    DroneCommand(p, e.Cmd, e.A, e.B);
                    break;
                case EffectType.Event:
                    Emit(EventType.Custom, p, f.X, f.Y, e.A);
                    break;
            }
        }

        void UpdateThrowing(int p)
        {
            ref FighterState f = ref S.F[p];
            ref FighterState o = ref S.F[1 - p];
            var mv = Data.Moves[f.Move];
            f.Vx = 0;
            if (f.StateFrame == mv.Throw.HitFrame && o.State == FState.Thrown)
            {
                if (f.ThrowBack) f.Facing = -f.Facing;
                int limit = T.StageHalf - Robot(1 - p).BodyHalf;
                o.X = Fx.Clamp(f.X + f.Facing * (Robot(p).BodyHalf + Robot(1 - p).BodyHalf), -limit, limit);
                int dmg = ScaleDamage(1 - p, Fx.Permille(mv.Hit.Damage, 1000 + f.StPower), mv.Hit.Level);
                DealDamage(1 - p, dmg);
                o.ComboHits++; o.ComboDamage += dmg;
                AddMeter(p, Fx.Permille(dmg, T.MeterHitAtk)); AddMeter(1 - p, Fx.Permille(dmg, T.MeterHitVic));
                o.State = FState.AirHit; o.StateFrame = 0; o.PushVx = 0;
                o.Vx = f.Facing * (mv.Hit.Launch ? mv.Hit.LaunchVx : T.KnockdownVx);
                o.Vy = mv.Hit.Launch ? mv.Hit.LaunchVy : T.KnockdownVy;
                o.Juggle = T.JuggleLimit;      // throws end in a guaranteed knockdown, no juggle follow-ups
                f.Hitstop = o.Hitstop = T.Hitstop[2];
                Emit(EventType.ThrowHit, 1 - p, o.X, o.Y + 900, mv.Hit.Level, dmg);
            }
            if (f.StateFrame >= mv.Throw.HitFrame + mv.Throw.Recovery) SetIdle(ref f);
        }

        void UpdateThrown(int p)
        {
            ref FighterState f = ref S.F[p];
            ref FighterState o = ref S.F[1 - p];
            f.Vx = 0; f.Vy = 0;
            if (o.State != FState.Throwing) SetIdle(ref f);
        }

        /// <summary>Runs every frame (even in hit-stop) so the tech window is counted in real frames.</summary>
        void CheckTech(int p)
        {
            ref FighterState f = ref S.F[p];
            ref FighterState o = ref S.F[1 - p];
            if (f.State != FState.Thrown || o.State != FState.Throwing || f.StateTimer <= 0) return;
            f.StateTimer--;
            if (Data.Moves[o.Move].Throw.Techable && f.TechTimer > 0 && InputsLive(p)) TechBreak(p);
        }

        void TechBreak(int p)
        {
            for (int i = 0; i < 2; i++)
            {
                ref FighterState f = ref S.F[i];
                int away = S.F[1 - i].X > f.X || (S.F[1 - i].X == f.X && i == 0) ? -1 : 1;
                f.State = FState.Recover; f.StateFrame = 0; f.StateTimer = T.TechRecover; f.Move = -1;
                f.PushVx = away * T.TechPush; f.Vx = 0; f.TechTimer = 0; f.ThrowProtect = T.TechRecover + T.ThrowProtect; f.BufTimer = 0;
            }
            Emit(EventType.Tech, p, (S.F[0].X + S.F[1].X) / 2, 1100);
        }

        void Integrate(int p)
        {
            ref FighterState f = ref S.F[p];
            if (f.State == FState.Thrown) return;
            if (f.Y > 0 || f.Vy > 0)
            {
                f.X += f.Vx; f.Y += f.Vy;
                if (f.State != FState.AirDash) f.Vy -= Data.Robots[f.Robot].Gravity;
                if (f.Y <= 0) { f.Y = 0; f.Vy = 0; OnLand(p); }
            }
            else
            {
                f.X += f.Vx + f.PushVx;
                f.PushVx = f.PushVx * T.Friction / 1000;
            }
        }

        void OnLand(int p)
        {
            ref FighterState f = ref S.F[p];
            f.Vx = 0; f.PushVx = 0; f.AirDashUsed = false;
            switch (f.State)
            {
                case FState.Air: case FState.AirDash:
                    f.State = FState.Land; f.StateFrame = 0; f.StateTimer = T.LandFrames;
                    Emit(EventType.Land, p, f.X, 0);
                    break;
                case FState.Attack:
                    f.StateTimer = Data.Moves[f.Move].LandRecovery;
                    f.State = FState.Land; f.StateFrame = 0; f.Move = -1; f.Crouching = false;
                    Emit(EventType.Land, p, f.X, 0);
                    break;
                case FState.AirHit:
                    f.State = FState.Knockdown; f.StateFrame = 0; f.StateTimer = T.KnockdownFrames; f.Crouching = false;
                    Emit(EventType.Knockdown, p, f.X, 0);
                    break;
            }
        }

        // ---------------------------------------------------------------- bodies

        bool Collidable(ref FighterState f)
        {
            return f.State != FState.Knockdown && f.State != FState.KO && f.State != FState.Thrown && f.State != FState.Throwing;
        }

        void ClampToStage(int p)
        {
            int limit = T.StageHalf - Data.Robots[S.F[p].Robot].BodyHalf;
            S.F[p].X = Fx.Clamp(S.F[p].X, -limit, limit);
        }

        /// <summary>Walls, body push-apart and maximum separation.</summary>
        void ResolveBodies()
        {
            ref FighterState a = ref S.F[0];
            ref FighterState b = ref S.F[1];
            ClampToStage(0); ClampToStage(1);
            if (a.State == FState.Thrown && b.State == FState.Throwing) { HoldThrown(1, 0); return; }
            if (b.State == FState.Thrown && a.State == FState.Throwing) { HoldThrown(0, 1); return; }

            int ha = a.Y > 0 ? 900 : a.Crouching ? 1000 : 1500, hb = b.Y > 0 ? 900 : b.Crouching ? 1000 : 1500;
            bool overlapY = a.Y < b.Y + hb && b.Y < a.Y + ha;
            if (overlapY && Collidable(ref a) && Collidable(ref b))
            {
                int min = Robot(0).BodyHalf + Robot(1).BodyHalf, dx = b.X - a.X;
                if (Fx.Abs(dx) < min)
                {
                    int sign = dx > 0 ? 1 : dx < 0 ? -1 : a.Facing;
                    int push = min - Fx.Abs(dx);
                    a.X -= sign * (push / 2); b.X += sign * (push - push / 2);
                    int ax = a.X, bx = b.X;
                    ClampToStage(0); ClampToStage(1);
                    if (a.X != ax) b.X = a.X + sign * min;          // a hit a wall: b takes the whole push
                    else if (b.X != bx) a.X = b.X - sign * min;
                    ClampToStage(0); ClampToStage(1);
                }
            }
            int sep = Fx.Abs(b.X - a.X);
            if (sep > T.MaxSeparation)
            {
                int over = sep - T.MaxSeparation, s = b.X > a.X ? 1 : -1;
                a.X += s * (over / 2); b.X -= s * (over - over / 2);
            }
        }

        void HoldThrown(int thrower, int victim)
        {
            ref FighterState t = ref S.F[thrower];
            ref FighterState v = ref S.F[victim];
            int limit = T.StageHalf - Robot(victim).BodyHalf;
            v.X = Fx.Clamp(t.X + t.Facing * (Robot(thrower).BodyHalf + Robot(victim).BodyHalf), -limit, limit);
            v.Y = 0;
        }
    }
}
