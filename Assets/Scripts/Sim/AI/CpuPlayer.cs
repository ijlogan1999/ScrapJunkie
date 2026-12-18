using System;

namespace ScrapCircuit.Sim
{
    public enum Difficulty { Easy, Normal, Hard }

    /// <summary>
    /// CPU opponent. It is an input source: call Think(sim) once per frame before GameSim.Step and feed the result in.
    /// It only looks at public game state (never the opponent's inputs or input history), sees the opponent's actions
    /// through a reaction-delay buffer, and uses its own seeded RNG, so matches are deterministic and replayable.
    /// All of its state lives in this object; Clone() gives a snapshot for rollback.
    /// </summary>
    public sealed class CpuPlayer
    {
        public readonly int P;
        public readonly Difficulty Level;
        readonly GameData data;
        readonly AiTables tab;

        // ---- difficulty profile (percent chances unless noted)
        readonly int delay, blockPct, guardPct, comboPct, punishPct, antiAirPct, techPct, parryPct, idlePct, evadePct, meatyPct;

        struct Obs
        {
            public FState State;
            public int Move, MoveFrame, Y, Serial, JumpSerial;
        }

        // ---- snapshot-able state
        uint rng;
        Obs[] obs = new Obs[32];
        int obsHead, serial, jumpSerial;
        FState lastOppState; int lastOppMove = -1, lastOppMoveFrame;
        int[] q = new int[48];
        int qLen, qPos; bool qSoft;
        int lastOut;
        int seenSerial = -1; bool blockRoll, guardRoll, parryRoll, punishRoll, evadeRoll, counterRoll, reversalRoll;
        int seenJump = -1; bool aaRoll;
        int seenActor = -1, actorPlan;
        int wait, airPlan, droneCd, oppBlocked, followId, thrownFrames, techAt;
        bool techRoll;
        int cardTarget = -1, cardDelay, cardTick;

        // scratch (not state)
        readonly int[] cAct = new int[40], cW = new int[40];
        int cN;

        const int Fwd = Btn.Right, Back = Btn.Left;     // relative directions inside the queue
        const int ActWalkF = 100, ActWalkB = 101, ActDashF = 102, ActDashB = 103, ActJumpF = 104, ActJumpB = 105, ActWait = 106,
                  ActFeintMix = 107, ActBlinkBack = 108, ActJumpN = 109;

        public CpuPlayer(GameData data, int player, Difficulty level, uint seed)
        {
            this.data = data; P = player; Level = level;
            tab = AiTables.For(data);
            rng = seed * 2654435761u + (uint)(player * 7919 + 1);
            if (rng == 0) rng = 1;
            switch (level)
            {
                case Difficulty.Easy:
                    delay = 24; blockPct = 35; guardPct = 50; comboPct = 30; punishPct = 20; antiAirPct = 15; techPct = 8; parryPct = 0; idlePct = 55; evadePct = 10; meatyPct = 10;
                    break;
                case Difficulty.Normal:
                    delay = 14; blockPct = 68; guardPct = 75; comboPct = 70; punishPct = 60; antiAirPct = 50; techPct = 30; parryPct = 3; idlePct = 25; evadePct = 35; meatyPct = 40;
                    break;
                default:
                    delay = 8; blockPct = 90; guardPct = 92; comboPct = 95; punishPct = 92; antiAirPct = 85; techPct = 55; parryPct = 12; idlePct = 6; evadePct = 65; meatyPct = 70;
                    break;
            }
        }

        public CpuPlayer Clone()
        {
            var c = (CpuPlayer)MemberwiseClone();
            c.obs = (Obs[])obs.Clone();
            c.q = (int[])q.Clone();
            return c;
        }

        // ---------------------------------------------------------------- rng / queue helpers

        int Rand(int n)
        {
            uint x = rng; x ^= x << 13; x ^= x >> 17; x ^= x << 5; rng = x;
            return n <= 1 ? 0 : (int)(x % (uint)n);
        }
        bool Roll(int pct) { return Rand(100) < pct; }

        void Clear() { qLen = 0; qPos = 0; qSoft = false; }
        void Enq(int rel, int frames = 1) { for (int i = 0; i < frames && qLen < q.Length; i++) q[qLen++] = rel; }

        /// <summary>Queue a button press with a clean press edge, optionally while holding directions.</summary>
        void Press(int chord, int hold = 0)
        {
            Clear();
            int dirs = chord & Btn.Dir;
            if ((lastOut & chord & Btn.Attack) != 0) Enq(dirs | hold);
            Enq(chord | hold);
            Enq(dirs | hold);
        }

        static int Chord(Slot s)
        {
            switch (s)
            {
                case Slot.S5L: case Slot.JL: return Btn.L;
                case Slot.S5M: case Slot.JM: return Btn.M;
                case Slot.S5H: case Slot.JH: return Btn.H;
                case Slot.S2L: return Btn.Down | Btn.L;
                case Slot.S2M: return Btn.Down | Btn.M;
                case Slot.S2H: return Btn.Down | Btn.H;
                case Slot.Throw: return Btn.L | Btn.M;
                case Slot.Sp1: return Btn.S;
                case Slot.Sp2: return Btn.L | Btn.S;
                case Slot.Sp3: return Btn.M | Btn.S;
                case Slot.Sp4: return Btn.H | Btn.S;
                case Slot.Super: return Btn.L | Btn.M | Btn.H;
                case Slot.Parry: return Btn.L | Btn.H;
                case Slot.Emp: return Btn.L | Btn.M | Btn.S;
                case Slot.Grapple: return Btn.M | Btn.H | Btn.S;
                case Slot.Stomp: return Btn.Down | Btn.M | Btn.H;
                case Slot.Turret: return Btn.Down | Btn.L | Btn.H;
            }
            return 0;
        }

        // ---------------------------------------------------------------- entry point

        /// <summary>Returns this player's input for the next GameSim.Step.</summary>
        public InputFrame Think(GameSim sim)
        {
            int outBits = ThinkBits(sim);
            lastOut = outBits;
            return new InputFrame(outBits);
        }

        int ThinkBits(GameSim sim)
        {
            var S = sim.S;
            if (S.M.Phase == Phase.CardPick) return CardInput(sim);
            cardTarget = -1;
            Observe(sim);
            if (S.M.Phase != Phase.Fight) { Clear(); wait = 0; airPlan = 0; return 0; }
            if (droneCd > 0) droneCd--;
            if (oppBlocked > 0) oppBlocked--;
            int rel = Decide(sim);
            // relative -> absolute: Fwd means toward the opponent
            if (S.F[1 - P].X < S.F[P].X || (S.F[1 - P].X == S.F[P].X && S.F[P].Facing < 0))
            {
                int dirs = rel & (Btn.Left | Btn.Right);
                rel &= ~(Btn.Left | Btn.Right);
                if ((dirs & Fwd) != 0) rel |= Btn.Left;
                if ((dirs & Back) != 0) rel |= Btn.Right;
            }
            return rel;
        }

        void Observe(GameSim sim)
        {
            ref FighterState o = ref sim.S.F[1 - P];
            if (o.State == FState.Attack && (lastOppState != FState.Attack || o.Move != lastOppMove || o.MoveFrame < lastOppMoveFrame)) serial++;
            bool air = o.State == FState.Air || o.State == FState.PreJump;
            bool wasAir = lastOppState == FState.Air || lastOppState == FState.PreJump;
            if (air && !wasAir) jumpSerial++;
            if (o.State == FState.BlockStun) oppBlocked = 150;
            lastOppState = o.State; lastOppMove = o.Move; lastOppMoveFrame = o.MoveFrame;
            obsHead = (obsHead + 1) & 31;
            obs[obsHead] = new Obs { State = o.State, Move = o.Move, MoveFrame = o.MoveFrame, Y = o.Y, Serial = serial, JumpSerial = jumpSerial };
        }

        // ---------------------------------------------------------------- move lookup

        int Usable(GameSim sim, Slot s, bool air)
        {
            ref FighterState f = ref sim.S.F[P];
            var r = sim.Robot(P);
            int idx;
            if (s >= Slot.Sp1 && s <= Slot.Sp4) idx = sim.SpecialFor(P, s - Slot.Sp1 + 1, air);
            else if (s == Slot.Super) idx = sim.SuperFor(P, air);
            else idx = air ? r.AirSlots[(int)s] : r.Slots[(int)s];
            if (idx < 0) return -1;
            var m = data.Moves[idx];
            if (f.Meter < m.MeterCost) return -1;
            switch (s)
            {
                case Slot.Emp: return f.Has(Upgrade.EmpBurst) ? idx : -1;
                case Slot.Grapple: return f.Has(Upgrade.GrappleClaw) ? idx : -1;
                case Slot.Stomp: return f.Has(Upgrade.ShockwaveStomp) ? idx : -1;
                case Slot.Turret: return f.Has(Upgrade.Turret) ? idx : -1;
            }
            return idx;
        }

        int OwnActors(GameSim sim, int def)
        {
            int n = 0;
            for (int i = 0; i < sim.S.A.Length; i++) if (sim.S.A[i].Active && sim.S.A[i].Owner == P && sim.S.A[i].Def == def) n++;
            return n;
        }

        int OwnActorOfKind(GameSim sim, ActorKind k)
        {
            for (int i = 0; i < sim.S.A.Length; i++)
                if (sim.S.A[i].Active && sim.S.A[i].Owner == P && data.Actors[sim.S.A[i].Def].Kind == k) return i;
            return -1;
        }

        static readonly Slot[] GroundAttacks =
        {
            Slot.S5L, Slot.S5M, Slot.S5H, Slot.S2L, Slot.S2M, Slot.S2H, Slot.Sp1, Slot.Sp2, Slot.Sp3, Slot.Sp4, Slot.Super, Slot.Throw, Slot.Grapple
        };

        /// <summary>Highest-value attack that reaches and becomes active within maxStartup frames. Returns Slot.Count if none.</summary>
        Slot BestAttack(GameSim sim, int dist, int need, int maxStartup, bool oppThrowable, int minTop, bool combo)
        {
            Slot best = Slot.Count; int bestScore = -1;
            ref FighterState o = ref sim.S.F[1 - P];
            for (int i = 0; i < GroundAttacks.Length; i++)
            {
                Slot s = GroundAttacks[i];
                int idx = Usable(sim, s, false);
                if (idx < 0) continue;
                MoveInfo mi = tab.Moves[idx];
                if (!mi.Attack || mi.Top < minTop && !mi.Proj) continue;
                int startup = mi.First, score;
                if (mi.Throw)
                {
                    if (combo || !oppThrowable || dist > mi.Reach - 60) continue;
                    score = mi.Damage - 10;
                }
                else if (mi.Strike)
                {
                    if (mi.Reach < need) continue;
                    score = mi.Damage + (s <= Slot.S2H ? 70 : 0);
                }
                else
                {
                    if (mi.ProjSpeed > 0) startup += dist / mi.ProjSpeed;
                    if (mi.SpawnActor >= 0 && data.Actors[mi.SpawnActor].Max > 0 && OwnActors(sim, mi.SpawnActor) >= data.Actors[mi.SpawnActor].Max) continue;
                    score = mi.Damage;
                }
                if (startup > maxStartup) continue;
                if (s == Slot.Super && !(o.Health <= mi.Damage * 2 || mi.Damage >= bestScore)) continue;
                if (minTop > 0 && mi.Invuln) score += 100;
                score += Rand(25);
                if (score > bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        // ---------------------------------------------------------------- main decision

        int Decide(GameSim sim)
        {
            var S = sim.S;
            ref FighterState me = ref S.F[P];
            ref FighterState op = ref S.F[1 - P];
            var myR = Style(sim); var opR = sim.Robot(1 - P);
            Obs ob = obs[(obsHead - delay) & 31];
            int dist = Fx.Abs(op.X - me.X);
            int need = dist - opR.StandW / 2 + 80;

            // ---- being thrown: maybe tech
            if (me.State == FState.Thrown)
            {
                if (thrownFrames == 0) { techRoll = Roll(techPct); techAt = 2 + Rand(7); }
                thrownFrames++;
                Clear();
                if (techRoll && thrownFrames == techAt) return (lastOut & (Btn.L | Btn.M)) != 0 ? 0 : Btn.L | Btn.M;
                if (techRoll && thrownFrames == techAt + 1 && (lastOut & (Btn.L | Btn.M)) == 0) return Btn.L | Btn.M;
                return 0;
            }
            thrownFrames = 0;

            // ---- per-opponent-move rolls (decided once when the move is first seen through the delay)
            if (ob.Serial != seenSerial)
            {
                seenSerial = ob.Serial;
                blockRoll = Roll(blockPct); guardRoll = Roll(guardPct); parryRoll = Roll(parryPct);
                punishRoll = Roll(punishPct); evadeRoll = Roll(evadePct); counterRoll = Roll(Level == Difficulty.Easy ? 5 : 30);
                reversalRoll = Roll(Level == Difficulty.Easy ? 4 : Level == Difficulty.Normal ? 10 : 16);
            }
            if (ob.JumpSerial != seenJump) { seenJump = ob.JumpSerial; aaRoll = Roll(antiAirPct); }

            bool canGuard = (me.State == FState.Idle || me.State == FState.BlockStun || me.State == FState.HitStun) && me.Y == 0 && !me.Has(Upgrade.BerserkerPlating);
            bool hardBusy = qPos < qLen && !qSoft;

            // ---- defense against strikes
            if (ob.State == FState.Attack && ob.Move >= 0 && op.State == FState.Attack && op.Move == ob.Move)
            {
                MoveInfo mi = tab.Moves[ob.Move];
                int est = ob.MoveFrame + delay;
                bool inReach = mi.Reach + 300 >= dist - myR.StandW / 2 || (ob.Y > 0 && dist < 1500);
                if (mi.Strike && est <= mi.Last + 2 && inReach && canGuard && !hardBusy)
                {
                    if (blockRoll)
                    {
                        Clear();
                        if (me.State == FState.Idle && est < mi.First - 1)
                        {
                            if (parryRoll && mi.First >= 10 && est >= mi.First - 5 && est <= mi.First - 3 && me.Meter < sim.T.MeterMax) { Press(Chord(Slot.Parry)); return Pop(); }
                            int ctr = FindSpecial(sim, 5);
                            if (counterRoll && ctr >= 0 && mi.First >= 9 && est <= mi.First - 4 && op.Y == 0) { counterRoll = false; Press(Chord((Slot)ctr)); return Pop(); }
                            int rev = FindSpecial(sim, 12);     // invulnerable reversal through the attack
                            if (reversalRoll && rev >= 0 && tab.Moves[Usable(sim, (Slot)rev, false)].Reach >= need - 100)
                            { reversalRoll = false; Press(Chord((Slot)rev)); return Pop(); }
                        }
                        bool low = mi.Low || (!mi.High && ob.Y == 0);
                        if (!guardRoll && (mi.Low || mi.High)) low = !low;
                        if (ob.Y > 0) low = !guardRoll;
                        return Back | (low ? Btn.Down : 0);
                    }
                }
                else if (mi.Throw && !mi.Techable && est < mi.First && mi.Reach + 200 >= dist && me.State == FState.Idle && !hardBusy && evadeRoll && me.Y == 0)
                {
                    Clear(); Enq(Btn.Up | Back, 3); qSoft = false; airPlan = 0;
                    return Pop();
                }
            }

            // ---- defense against actors (projectiles, mines, drones, explosions)
            if (canGuard && !hardBusy)
            {
                int g = ActorDefense(sim, ref me, dist);
                if (g >= 0) return g;
            }

            if (qPos < qLen) return Pop();

            if (me.State == FState.HitStun || me.State == FState.BlockStun)
                return me.Has(Upgrade.BerserkerPlating) ? 0 : Back | Btn.Down;      // keep guarding through gaps

            if (me.State == FState.Attack) return ComboFollowUp(sim, ref me, ref op, need, dist);
            if (me.State == FState.Air || me.State == FState.AirDash) return AirLogic(sim, ref me, ref op, dist, need);
            if (me.State != FState.Idle) return 0;

            if (wait > 0) { wait--; return 0; }

            // ---- punish recovery / stuns
            int free = 0;
            if (ob.State == FState.Attack && ob.Move >= 0 && op.State == FState.Attack && op.Move == ob.Move)
            {
                MoveInfo mi = tab.Moves[ob.Move];
                int est = ob.MoveFrame + delay;
                if (est > mi.Last && op.Y == 0) free = data.Moves[ob.Move].Total - est;
            }
            else if (op.State == FState.Stunned && ob.State == FState.Stunned) free = op.StateTimer;
            if (free > 3 && punishRoll)
            {
                Slot s = BestAttack(sim, dist, need, free, true, 0, false);
                if (s != Slot.Count) { Press(Chord(s)); return Pop(); }
            }

            // ---- anti-air
            bool oppAir = ob.Y > 0 && op.Y > 0 && (op.State == FState.Air || op.State == FState.Attack || op.State == FState.AirDash);
            if (oppAir && dist < 2400)
            {
                bool closing = (op.X < me.X) == (op.Vx > 0) && op.Vx != 0;
                if (aaRoll && closing && op.Y > 500 && op.Vy < 60)
                {
                    Slot s = BestAttack(sim, dist, need - 200, 13, false, 1900, false);
                    if (s != Slot.Count)
                    {
                        MoveInfo mi = tab.Moves[Usable(sim, s, false)];
                        int closeSpeed = Fx.Abs(op.Vx) * mi.First;
                        if (dist - closeSpeed <= mi.Reach + opR.AirW / 2) { Press(Chord(s)); return Pop(); }
                    }
                }
                if (closing && dist < 1500 && !me.Has(Upgrade.BerserkerPlating)) return Roll(blockPct) || blockRoll ? Back : 0;
            }

            // ---- opponent on the floor: set up a meaty or back off
            if (op.State == FState.Knockdown || op.State == FState.Getup)
            {
                int rem = op.State == FState.Knockdown ? op.StateTimer + sim.T.GetupFrames + 2 : op.StateTimer + 1;
                int idx = Usable(sim, Slot.S5M, false);
                if (idx >= 0)
                {
                    MoveInfo mi = tab.Moves[idx];
                    int want = mi.Reach - opR.StandW / 2 - 150;
                    if (dist > want + myR.WalkF * 2 && rem > mi.First) { qSoft = true; return Fwd; }
                    if (rem <= mi.First && rem >= mi.First - 1 && mi.Reach >= need && Roll(meatyPct)) { Press(Chord(Roll(50) ? Slot.S5M : Slot.S2M)); return Pop(); }
                    if (rem > mi.First) return myR.AiZone > 300 && dist < myR.AiRange ? Back : 0;
                }
                if (myR.AiZone > 300 && rem > 20) return Neutral(sim, ref me, ref op, dist, need, true);
                return 0;
            }

            return Neutral(sim, ref me, ref op, dist, need, false);
        }

        int Pop()
        {
            if (qPos >= qLen) return 0;
            int v = q[qPos++];
            if (qPos >= qLen) { qLen = 0; qPos = 0; qSoft = false; }
            return v;
        }

        /// <summary>Finds an unlocked special by trait: 1 projectile, 2 mine, 3 teleport back, 4 teleport dir/behind, 5 counter,
        /// 6 push, 7 overhead, 8 low strike (slides and ground slams), 9 command grab, 10 advancing strike, 11 feint, 12 invulnerable strike. -1 if none.</summary>
        int FindSpecial(GameSim sim, int trait)
        {
            int found = -1, count = 0;
            for (Slot s = Slot.Sp1; s <= Slot.Sp4; s++)
            {
                int idx = Usable(sim, s, false);
                if (idx < 0) continue;
                MoveInfo mi = tab.Moves[idx];
                bool ok = false;
                switch (trait)
                {
                    case 1: ok = mi.Proj && mi.SpawnKind != (int)ActorKind.Arc; break;
                    case 2: ok = mi.SpawnKind == (int)ActorKind.Mine; break;
                    case 3: ok = mi.Teleport == 1 && mi.TeleportDist < 0; break;
                    case 4: ok = mi.Teleport >= 2; break;
                    case 5: ok = mi.Counter; break;
                    case 6: ok = mi.Push && mi.Behind; break;
                    case 7: ok = mi.Strike && mi.High; break;
                    case 8: ok = mi.Strike && mi.Low; break;
                    case 9: ok = mi.Throw && !mi.Techable; break;
                    case 10: ok = mi.Strike && mi.Travel >= 600 && !mi.Low && !mi.High; break;
                    case 11: ok = mi.Feint; break;
                    case 12: ok = mi.Strike && mi.Invuln; break;
                    case 13: ok = mi.Proj && mi.SpawnKind == (int)ActorKind.Arc; break;
                }
                // several specials can share a trait (e.g. two advancing strikes): pick one at random
                if (ok && (++count == 1 || Rand(count) == 0)) found = (int)s;
            }
            return found;
        }

        // ---------------------------------------------------------------- actors

        /// <summary>Returns guard/evade input against incoming actors, or -1 if nothing threatens.</summary>
        int ActorDefense(GameSim sim, ref FighterState me, int dist)
        {
            var S = sim.S;
            var myR = Style(sim);
            for (int i = 0; i < S.A.Length; i++)
            {
                ref ActorState a = ref S.A[i];
                if (!a.Active || (a.Owner == P && !a.HitOwner)) continue;
                var d = data.Actors[a.Def];
                if (!d.HasHit || a.HitsLeft <= 0 || a.Age < delay / 2) continue;
                int dx = me.X - a.X, adx = Fx.Abs(dx);
                int tti = 999; bool low = d.Hit.Guard == Guard.Low;
                switch (d.Kind)
                {
                    case ActorKind.Projectile: case ActorKind.Wave:
                        if (a.Vx != 0 && (dx > 0) == (a.Vx > 0))
                        {
                            if (Fx.Abs(a.Y + d.BoxY + d.BoxH / 2 - (me.Y + 900)) > 1400 + Fx.Abs(a.Vy) * 10) break;
                            tti = Fx.Max(0, adx - myR.StandW / 2 - d.BoxW / 2) / Fx.Abs(a.Vx);
                        }
                        break;
                    case ActorKind.Arc:
                        if (a.Vy < 0 && Fx.Abs(a.X + a.Vx * (a.Y / Fx.Max(1, -a.Vy)) - me.X) < 900) tti = a.Y / Fx.Max(1, -a.Vy) / 2;
                        break;
                    case ActorKind.Beam: case ActorKind.Echo: case ActorKind.Explosion:
                    {
                        Rect box = Rect.FromBox(a.X, a.Y, a.Facing, d.BoxX, d.BoxY, d.BoxW, d.BoxH);
                        Rect hurt = sim.Hurtbox(P);
                        hurt.X0 -= 200; hurt.X1 += 200;
                        if (box.Overlaps(hurt)) tti = 0;
                        break;
                    }
                    case ActorKind.Drone:
                        if ((a.Mode == GameSim.DroneAttack || a.Mode == GameSim.DroneRecall) && adx < 1500) tti = adx / Fx.Max(1, d.Speed);
                        break;
                }
                if (tti > 26) continue;
                if (a.Id != seenActor)
                {
                    seenActor = a.Id;
                    bool straight = d.Kind == ActorKind.Projectile || d.Kind == ActorKind.Wave;
                    actorPlan = !Roll(blockPct) ? 3 : straight && Roll(evadePct / 2) && dist > 1800 ? 1 : straight && Roll(parryPct * 2) ? 2 : 0;
                }
                if (actorPlan == 3) continue;
                if (actorPlan == 1 && me.State == FState.Idle && tti >= 10 && tti <= 16 && a.Vy == 0)
                {
                    Clear(); Enq(Btn.Up | Fwd, 3); airPlan = 1;
                    return Pop();
                }
                if (actorPlan == 2 && me.State == FState.Idle && tti >= 3 && tti <= 5) { Press(Chord(Slot.Parry)); return Pop(); }
                if (tti > 14) continue;
                Clear();
                // hold away from the source of the hit
                int dir = a.Vx != 0 ? Fx.Sign(a.Vx) : (me.X >= a.X ? 1 : -1);
                int abs = dir > 0 ? Btn.Right : Btn.Left;
                bool oppLeft = sim.S.F[1 - P].X < me.X || (sim.S.F[1 - P].X == me.X && me.Facing < 0);
                int rel = (abs == Btn.Right) == oppLeft ? Back : Fwd;
                return rel | (low || (d.Hit.Guard == Guard.Mid && guardRoll) ? Btn.Down : 0);
            }
            return -1;
        }

        // ---------------------------------------------------------------- offense

        int ComboFollowUp(GameSim sim, ref FighterState me, ref FighterState op, int need, int dist)
        {
            if (me.Move < 0) return 0;
            var cur = data.Moves[me.Move];
            int id = sim.S.M.Frame - me.StateFrame;
            // Fake-out: Glitch sometimes cancels a heavy's startup into a throw or low.
            if (me.Contact == 0)
            {
                if (airPlan == 2 && cur.Level == 2 && me.MoveFrame >= 4 && me.MoveFrame < cur.Startup - 1)
                {
                    airPlan = 0;
                    int fe = FindSpecial(sim, 11);
                    if (fe >= 0) { Press(Chord((Slot)fe)); Enq(0, 8); Enq(Roll(50) ? Chord(Slot.Throw) : Chord(Slot.S2M)); Enq(0); return Pop(); }
                }
                return 0;
            }
            if (followId == id || me.ContactAge > 6) return 0;
            followId = id;
            bool hit = me.Contact == 1;
            if (!Roll(hit ? comboPct : comboPct * 2 / 3)) return 0;
            int pushed = need + 120;

            if (hit)
            {
                int sup = Usable(sim, Slot.Super, false);
                if (sup >= 0 && cur.CancelSuper && cur.Kind != MoveKind.Super && !tab.Moves[sup].Throw && (cur.Level >= 1 || Roll(40))
                    && (tab.Moves[sup].Proj || tab.Moves[sup].Reach >= pushed))
                { Press(Chord(Slot.Super)); return Pop(); }
                // No full super to spend: end the combo with the medium (legs) or light (arms) super instead.
                if (sup < 0 && cur.CancelSuper && cur.Kind != MoveKind.Super && cur.Level >= 1 && Roll(60))
                {
                    for (int tier = SuperTier.Medium; tier >= SuperTier.Light; tier--)
                    {
                        int idx = sim.SuperFor(P, tier, false);
                        if (idx < 0 || me.Meter < sim.SuperCost(tier, data.Moves[idx]) || tab.Moves[idx].Throw) continue;
                        if (!(tab.Moves[idx].Proj || tab.Moves[idx].Reach >= pushed)) continue;
                        Press(tier == SuperTier.Medium ? Btn.L | Btn.M | Btn.H | Btn.S : Btn.L | Btn.H | Btn.S);
                        return Pop();
                    }
                }
            }
            if (cur.Kind == MoveKind.Normal && me.Y == 0)
            {
                if (cur.Level < 2 && cur.CancelChain)
                {
                    Slot a = cur.Level == 0 ? Slot.S5M : Slot.S5H, b = cur.Level == 0 ? Slot.S2M : Slot.S2H;
                    if (Roll(50)) { Slot t = a; a = b; b = t; }
                    if (!hit && Level != Difficulty.Easy && Roll(35)) return MixupCancel(sim, pushed);
                    int ia = Usable(sim, a, false), ib = Usable(sim, b, false);
                    if (ia >= 0 && tab.Moves[ia].Reach >= pushed) { Press(Chord(a)); return Pop(); }
                    if (ib >= 0 && tab.Moves[ib].Reach >= pushed) { Press(Chord(b)); return Pop(); }
                }
                else if (hit && cur.Level == 2 && !cur.IsChain4 && me.ChainCount >= 3 && me.Has(Upgrade.ChainLink)) { Press(Btn.H); return Pop(); }
                if (!cur.CancelSpecial) return 0;
                if (!hit) return Roll(50) ? MixupCancel(sim, pushed) : 0;
                return SpecialEnder(sim, pushed, dist, cur.Index);
            }
            if (cur.Kind == MoveKind.Special && hit && me.Has(Upgrade.CancelCircuit) && !me.CancelCircuitUsed) return SpecialEnder(sim, pushed, dist, cur.Index);
            return 0;
        }

        int SpecialEnder(GameSim sim, int need, int dist, int notMove)
        {
            Slot best = Slot.Count; int bestScore = 0;
            for (Slot s = Slot.Sp1; s <= Slot.Grapple; s++)
            {
                if (s == Slot.Super || s == Slot.Parry || s == Slot.Emp) continue;
                int idx = Usable(sim, s, false);
                if (idx < 0 || idx == notMove) continue;
                MoveInfo mi = tab.Moves[idx];
                if (mi.Throw || !(mi.Strike || mi.Proj) || mi.First > 18) continue;
                if (mi.Strike && mi.Reach < need) continue;
                if (mi.Proj && mi.SpawnActor >= 0 && data.Actors[mi.SpawnActor].Max > 0 && OwnActors(sim, mi.SpawnActor) >= data.Actors[mi.SpawnActor].Max) continue;
                int score = mi.Damage + Rand(30) - mi.First;
                if (score > bestScore) { bestScore = score; best = s; }
            }
            if (best == Slot.Count) return 0;
            Press(Chord(best));
            return Pop();
        }

        /// <summary>On block: cancel into an overhead, a low or a safe projectile to keep the opponent guessing.</summary>
        int MixupCancel(GameSim sim, int need)
        {
            int pick = Rand(3);
            for (int k = 0; k < 3; k++)
            {
                int trait = (pick + k) % 3 == 0 ? 7 : (pick + k) % 3 == 1 ? 8 : 1;
                int s = FindSpecial(sim, trait);
                if (s < 0) continue;
                MoveInfo mi = tab.Moves[Usable(sim, (Slot)s, false)];
                if (mi.Strike && mi.Reach < need) continue;
                Press(Chord((Slot)s));
                return Pop();
            }
            return 0;
        }

        int AirLogic(GameSim sim, ref FighterState me, ref FighterState op, int dist, int need)
        {
            if (me.State == FState.Air && airPlan == 1 && me.Has(Upgrade.RocketBoosters) && !me.AirDashUsed && dist > 1700 && me.Vy < 60 && me.Vy > -20)
            { Press(Btn.M | Btn.H, Fwd); return Pop(); }
            if (airPlan != 1) return 0;
            Slot s = dist < 1100 && Roll(30) ? Slot.JM : Slot.JH;
            int idx = Usable(sim, s, true);
            if (idx < 0) return 0;
            MoveInfo mi = tab.Moves[idx];
            int closing = Fx.Abs(me.Vx) * mi.First;
            bool descending = me.Vy < 30;
            if (descending && me.Y < 1700 && me.Y > 250 && dist - closing <= mi.Reach + sim.Robot(1 - P).StandW / 2 && op.State != FState.Knockdown)
            {
                airPlan = 0;
                Press(Chord(s));
                return Pop();
            }
            return 0;
        }

        void Add(int act, int weight) { if (weight > 0 && cN < cAct.Length) { cAct[cN] = act; cW[cN++] = weight; } }

        int Neutral(GameSim sim, ref FighterState me, ref FighterState op, int dist, int need, bool setupOnly)
        {
            var myR = Style(sim); var opR = sim.Robot(1 - P);
            int aggro = myR.AiAggro, zone = myR.AiZone, want = myR.AiRange;
            bool cornered = Fx.Abs(me.X) > sim.T.StageHalf - 1400 && Fx.Abs(me.X) > Fx.Abs(op.X);
            bool oppGround = op.Y == 0 && op.State != FState.AirHit;
            bool oppThrowable = oppGround && (op.State == FState.Idle || op.State == FState.Dash || op.State == FState.Attack || op.State == FState.Land);
            if (me.Health * 3 < op.Health * 2 && zone < 300) aggro += 150;       // behind on life: press harder
            if (sim.S.M.RoundTimer < 15 * 60 && me.Health * 1000 / myR.Health < op.Health * 1000 / opR.Health) { aggro = 1000; zone = 0; want = 1000; }
            cN = 0;

            if (!setupOnly && Roll(idlePct)) { wait = 4 + Rand(14); return Roll(50) ? 0 : Roll(50) ? Fwd : Back; }

            // ---- drone management (data-driven: any robot with a drone actor)
            if (myR.DroneActor >= 0)
            {
                int di = OwnActorOfKind(sim, ActorKind.Drone);
                for (Slot s = Slot.Sp1; s <= Slot.Sp4; s++)
                {
                    int idx = Usable(sim, s, false);
                    if (idx < 0 || tab.Moves[idx].DroneCmd == 0 || droneCd > 0) continue;
                    DroneCmd cmd = (DroneCmd)(tab.Moves[idx].DroneCmd - 1);
                    if (di < 0) { if (cmd == DroneCmd.Deploy && me.DroneRebuild == 0 && dist > 1300) Add((int)s, 900); continue; }
                    ref ActorState dr = ref sim.S.A[di];
                    int dd = Fx.Abs(op.X - dr.X);
                    bool between = (op.X - me.X) * (dr.X - op.X) > 0;     // opponent stands between me and the drone
                    if (dr.Mode != GameSim.DroneHover) continue;
                    if (cmd == DroneCmd.Attack && dd < 2600 && dist > 900) Add((int)s, 500);
                    else if (cmd == DroneCmd.Recall && between && dist > 900) Add((int)s, 350);
                    else if (cmd == DroneCmd.Swap && cornered && Fx.Abs(dr.X) < Fx.Abs(me.X) - 1500) Add((int)s, 400);
                    else if (cmd == DroneCmd.Swap && between && dist < 2200) Add((int)s, 180);          // cross-up
                    else if (cmd == DroneCmd.Swap && dist < 1300 && Fx.Abs(dr.X - me.X) > 2500 && me.Health < op.Health) Add((int)s, 150);   // escape
                    else if (cmd == DroneCmd.Deploy && (dd > 4500 || between) && dist > 1500) Add((int)s, 250);
                }
            }

            // ---- set-ups that want distance
            int mine = FindSpecial(sim, 2);
            if (mine >= 0 && OwnActorOfKind(sim, ActorKind.Mine) < 0 && dist > 2200) Add(mine, 350);
            if (Usable(sim, Slot.Turret, false) >= 0 && OwnActorOfKind(sim, ActorKind.Turret) < 0 && dist > 2600) Add((int)Slot.Turret, 400);

            // ---- zoning
            int shot = FindSpecial(sim, 1);
            if (shot >= 0 && dist > 2000)
            {
                MoveInfo mi = tab.Moves[Usable(sim, (Slot)shot, false)];
                if (data.Actors[mi.SpawnActor].Max == 0 || OwnActors(sim, mi.SpawnActor) < data.Actors[mi.SpawnActor].Max) Add(shot, 150 + zone);
            }
            int arc = FindSpecial(sim, 13);
            if (arc >= 0 && dist > 2800 && dist < 5200)
            {
                MoveInfo mi = tab.Moves[Usable(sim, (Slot)arc, false)];
                if (OwnActors(sim, mi.SpawnActor) == 0) Add(arc, 100 + zone / 2);
            }
            if (Usable(sim, Slot.Stomp, false) >= 0 && dist > 1500 && dist < 5500 && oppGround) Add((int)Slot.Stomp, 200 + zone / 3);
            if (Usable(sim, Slot.Grapple, false) >= 0 && dist > 1600 && dist < 3300 && oppGround) Add((int)Slot.Grapple, 150 + aggro / 3);
            if (setupOnly) { if (cN == 0) return 0; return Execute(sim, Choose(), ref me); }

            // ---- too close for a zoner: make space
            bool crowded = zone > 300 && dist < want - 1200;
            if (crowded || (cornered && dist < 1800))
            {
                int tb = FindSpecial(sim, 3);
                if (tb >= 0) Add(tb, cornered ? 150 : 400);
                int push = FindSpecial(sim, 6);
                if (push >= 0 && dist < 1500) Add(push, 350);
                if (Usable(sim, Slot.Emp, false) >= 0 && dist < 1500) Add((int)Slot.Emp, 200);
                if (!cornered) { Add(ActDashB, 250); Add(ActWalkB, 300); Add(ActJumpB, 120); }
                else { Add(ActJumpF, 200); int bl = FindSpecial(sim, 4); if (bl >= 0) Add(bl, 300); }
            }
            if (Usable(sim, Slot.Emp, false) >= 0 && dist < 1500 && !crowded) Add((int)Slot.Emp, me.Health < op.Health ? 110 : 50);
            int push2 = FindSpecial(sim, 6);
            if (push2 >= 0 && dist < 1400 && zone <= 300) Add(push2, 60);

            // ---- close range offense
            int closeW = zone > 300 ? 350 : 300 + aggro;
            int strikes = 0;
            for (Slot s = Slot.S5L; s <= Slot.S2H; s++)
            {
                int idx = Usable(sim, s, false);
                if (idx < 0) continue;
                MoveInfo mi = tab.Moves[idx];
                if (mi.Reach < need) continue;
                bool tip = mi.Reach < need + 350;
                Add((int)s, closeW * (tip ? 3 : 2) / (2 + mi.First / 5));
                strikes++;
            }
            if (oppThrowable && op.ThrowProtect == 0)
            {
                int th = Usable(sim, Slot.Throw, false);
                if (th >= 0 && dist <= tab.Moves[th].Reach - 60) Add((int)Slot.Throw, (oppBlocked > 0 ? 420 : 190) + aggro / 4);
                int cg = FindSpecial(sim, 9);
                if (cg >= 0)
                {
                    MoveInfo mi = tab.Moves[Usable(sim, (Slot)cg, false)];
                    if (dist <= mi.Reach - 60) Add(cg, mi.Travel > 0 ? 250 : 500 + (oppBlocked > 0 ? 300 : 0));
                }
                int sup = Usable(sim, Slot.Super, false);
                if (sup >= 0 && tab.Moves[sup].Throw && dist <= tab.Moves[sup].Reach - 60 && op.State != FState.PreJump) Add((int)Slot.Super, 900);
            }
            int oh = FindSpecial(sim, 7);
            if (oh >= 0 && tab.Moves[Usable(sim, (Slot)oh, false)].Reach >= need) Add(oh, 120 + aggro / 4 + (oppBlocked > 0 ? 150 : 0));
            int lo = FindSpecial(sim, 8);
            if (lo >= 0 && tab.Moves[Usable(sim, (Slot)lo, false)].Reach >= need)
            {
                bool slam = tab.Moves[Usable(sim, (Slot)lo, false)].Behind;      // slow ground slams are a rare surprise, slides a staple
                if (slam) Add(lo, 45); else if (dist > 900) Add(lo, 120 + aggro / 4);
            }
            int adv = FindSpecial(sim, 10);
            if (adv >= 0)
            {
                MoveInfo mi = tab.Moves[Usable(sim, (Slot)adv, false)];
                if (mi.Reach >= need && mi.Reach < need + 1500 && strikes < 3) Add(adv, 100 + aggro / 4 + (mi.Armor ? 100 : 0));
            }
            int blink = FindSpecial(sim, 4);
            if (blink >= 0 && dist > 800 && dist < 1900) Add(blink, 140);
            if (FindSpecial(sim, 11) >= 0 && strikes > 0 && Usable(sim, Slot.S5H, false) >= 0 && tab.Moves[Usable(sim, Slot.S5H, false)].Reach >= need) Add(ActFeintMix, 130);
            int ctr = FindSpecial(sim, 5);
            if (ctr >= 0 && dist < 1700 && Level != Difficulty.Easy) Add(ctr, 35);
            int dp = FindSpecial(sim, 12);
            if (dp >= 0 && tab.Moves[Usable(sim, (Slot)dp, false)].Reach >= need && Level != Difficulty.Hard) Add(dp, 40);

            // ---- movement
            if (dist > want + 400)
            {
                int far = zone > 300 ? 150 : 300 + aggro;
                Add(ActWalkF, far);
                if (dist > 2600) Add(ActDashF, far / 2);
                if (dist > 1500 && dist < 3400) Add(ActJumpF, 60 + aggro / 5);
                if (dist >= 3400 && me.Has(Upgrade.RocketBoosters)) Add(ActJumpF, 150 + aggro / 4);     // jump + air dash covers the gap
            }
            else if (dist < want - 600 && zone > 300) { Add(ActWalkB, 300); Add(ActDashB, 120); }
            else
            {
                Add(ActWalkF, 120 + aggro / 4); Add(ActWalkB, 90 + zone / 4); Add(ActWait, 80);
                if (dist > 1400 && dist < 3200) Add(ActJumpF, 30 + aggro / 8);
                if (strikes == 0 && zone <= 300) Add(ActWalkF, 200 + aggro / 2);
            }
            if (cN == 0) return 0;
            return Execute(sim, Choose(), ref me);
        }

        int Choose()
        {
            int total = 0;
            for (int i = 0; i < cN; i++) total += cW[i];
            int r = Rand(total);
            for (int i = 0; i < cN; i++) { r -= cW[i]; if (r < 0) return cAct[i]; }
            return cAct[cN - 1];
        }

        int Execute(GameSim sim, int act, ref FighterState me)
        {
            switch (act)
            {
                case ActWalkF: Clear(); Enq(Fwd, 6 + Rand(14)); qSoft = true; return Pop();
                case ActWalkB: Clear(); Enq(Back, 5 + Rand(12)); qSoft = true; return Pop();
                case ActWait: wait = 3 + Rand(10); return 0;
                case ActDashF: Press(Btn.M | Btn.H, Fwd); return Pop();
                case ActDashB: Press(Btn.M | Btn.H, Back); return Pop();
                case ActJumpF: Clear(); Enq(Btn.Up | Fwd, 6); airPlan = 1; return Pop();
                case ActJumpB: Clear(); Enq(Btn.Up | Back, 6); airPlan = 0; return Pop();
                case ActJumpN: Clear(); Enq(Btn.Up, 6); airPlan = 1; return Pop();
                case ActFeintMix: Press(Btn.H); airPlan = 2; return Pop();
            }
            Slot s = (Slot)act;
            int idx = Usable(sim, s, false);
            int hold = 0;
            if (idx >= 0)
            {
                MoveInfo mi = tab.Moves[idx];
                if (mi.DroneCmd != 0) droneCd = 50 + Rand(60);
                // direction-selectable teleports: mostly go through the opponent, sometimes bail out
                if (mi.Teleport == 2) hold = Roll(25) ? Back : Fwd;
            }
            Press(Chord(s), hold);
            return Pop();
        }

        // ---------------------------------------------------------------- upgrade cards

        int CardInput(GameSim sim)
        {
            var M = sim.S.M;
            Clear(); wait = 0;
            if (M.Picker != P) return 0;
            if (cardTarget < 0)
            {
                cardTarget = PickCard(sim);
                cardDelay = sim.T.CardGrace + 10 + Rand(Level == Difficulty.Easy ? 90 : 40);
                cardTick = 0;
            }
            cardTick++;
            if (cardTick < cardDelay || (cardTick & 1) == 0) return 0;      // tap on odd ticks, release on even ones
            if (M.Cursor < cardTarget) return Btn.Right;
            if (M.Cursor > cardTarget) return Btn.Left;
            return Btn.L;
        }

        /// <summary>Play-style hints: the path's kit once the build has a path, otherwise the robot itself.</summary>
        RobotDef Style(GameSim sim)
        {
            int path = sim.S.F[P].Path;
            if (path >= 0 && path < data.Paths.Count && data.Paths[path].Kit >= 0)
            {
                // The kit's style (keep-away, rushdown...) is built around its first special. Until the build
                // owns that move, play the plain robot's style: a zoner core alone has nothing to zone with.
                RobotDef kit = data.Robots[data.Paths[path].Kit];
                if (kit.SpecialMove[1] >= 0 && sim.S.F[P].SlotOfMove(kit.SpecialMove[1]) != 0) return kit;
            }
            return sim.Robot(P);
        }

        /// <summary>Scores the offered cards for this build. Returns the offer index to take.</summary>
        public int PickCard(GameSim sim)
        {
            var M = sim.S.M;
            ref FighterState me = ref sim.S.F[P];
            var r = Style(sim);
            int best = 0, bestScore = int.MinValue;
            bool hasShot = false; int specials = 0;
            for (int n = 1; n <= 4; n++)
            {
                int mv = me.SpMove(n);
                if (mv < 0) continue;
                specials++;
                if (tab.Moves[mv].Proj) hasShot = true;
            }
            for (int i = 0; i < M.OfferCount; i++)
            {
                int id = M.Offer(i), score;
                CardDef card = data.Card(id);
                if (card == null) continue;
                if (card.IsSpecial) score = specials == 0 ? 95 : specials == 1 ? 80 : specials == 2 ? 62 : 50;   // a build needs moves first
                else
                {
                    switch (card.Upgrade)
                    {
                        case Upgrade.RocketBoosters: score = 45 + r.AiAggro / 40; break;
                        case Upgrade.GrappleClaw: score = 50 + r.AiAggro / 25; break;
                        case Upgrade.EmpBurst: score = 40 + r.AiZone / 25; break;
                        case Upgrade.ShockwaveStomp: score = 55 + r.AiZone / 40; break;
                        case Upgrade.Turret: score = 50 + r.AiZone / 20; break;
                        case Upgrade.ChainLink: score = 60 + r.AiAggro / 40; break;
                        case Upgrade.LauncherMod: score = 55 + r.AiAggro / 50; break;
                        case Upgrade.WallSplat: score = 55 + r.AiAggro / 50; break;
                        case Upgrade.CancelCircuit: score = specials >= 2 ? 60 : 20; break;
                        case Upgrade.EchoStrike: score = 60; break;
                        case Upgrade.Overclock: score = 55; break;
                        case Upgrade.RicochetCore: score = hasShot ? 50 : 5; break;
                        case Upgrade.MagnetArms: score = r.AiZone > 300 ? 5 : 35 + r.AiAggro / 25; break;
                        case Upgrade.BerserkerPlating: score = r.AiZone > 300 ? 8 : 40; break;
                        case Upgrade.SelfDestruct: score = 35; break;
                        default: score = 30; break;
                    }
                }
                if (me.Path >= 0 && card.Path == me.Path) score += 18;      // lean into the chosen path
                score += Rand(Level == Difficulty.Easy ? 80 : 20);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return best;
        }
    }
}
