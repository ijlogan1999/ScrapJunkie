namespace ScrapCircuit.Sim
{
    public sealed partial class GameSim
    {
        public const int HitMiss = 0, HitLanded = 1, HitBlocked = 2, HitParried = 3, HitArmored = 4, HitCountered = 5;

        // ---------------------------------------------------------------- detection

        void ResolveHits()
        {
            // Strikes: find both first so simultaneous hits trade.
            int m0 = S.F[0].Move, m1 = S.F[1].Move;
            int h0 = FindStrike(0), h1 = FindStrike(1);
            if (h0 >= 0) Strike(0, m0, h0);
            if (h1 >= 0) Strike(1, m1, h1);

            bool t0 = ThrowConnects(0), t1 = ThrowConnects(1);
            if (t0 && t1) TechBreak(0);
            else if (t0) StartThrow(0);
            else if (t1) StartThrow(1);

            StrikesVsActors(0); StrikesVsActors(1);
            ActorsVsActors();
            ActorsVsFighters();
        }

        int FindStrike(int p)
        {
            ref FighterState f = ref S.F[p];
            if (f.State != FState.Attack || f.Move < 0) return -1;
            var mv = Data.Moves[f.Move];
            if (mv.Hitboxes.Length == 0 || !CanBeHit(1 - p, false)) return -1;
            Rect hurt = Hurtbox(1 - p);
            for (int i = 0; i < mv.Hitboxes.Length; i++)
            {
                var hb = mv.Hitboxes[i];
                if (f.MoveFrame < hb.From || f.MoveFrame > hb.To || (f.MoveHitMask & (1 << hb.Group)) != 0) continue;
                if (Rect.FromBox(f.X, f.Y, f.Facing, hb.X, hb.Y, hb.W, hb.H).Overlaps(hurt)) return i;
            }
            return -1;
        }

        void Strike(int p, int moveIdx, int hbIdx)
        {
            ref FighterState f = ref S.F[p];
            ref FighterState o = ref S.F[1 - p];
            var mv = Data.Moves[moveIdx];
            var hb = mv.Hitboxes[hbIdx];
            HitInfo h = hb.Hit;
            // Down + Heavy always launches. Launcher Mod makes the standing Heavy launch as well.
            if (!h.Launch && (mv.IsCrouchHeavy || (mv.IsStandHeavy && f.Has(Upgrade.LauncherMod)))) { h.Launch = true; h.LaunchVx = T.LauncherVx; h.LaunchVy = T.LauncherVy; }
            int dir = o.X > f.X ? 1 : o.X < f.X ? -1 : f.Facing;
            Rect box = Rect.FromBox(f.X, f.Y, f.Facing, hb.X, hb.Y, hb.W, hb.H), hurt = Hurtbox(1 - p);
            int cx = (Fx.Max(box.X0, hurt.X0) + Fx.Min(box.X1, hurt.X1)) / 2, cy = (Fx.Max(box.Y0, hurt.Y0) + Fx.Min(box.Y1, hurt.Y1)) / 2;
            int res = ApplyHit(p, 1 - p, ref h, dir, -1, -1, false, cx, cy);
            if (res == HitMiss) return;
            // The attacker may have been hit by a trade or put into a counter this frame; only mark if still in that move.
            if (f.State == FState.Attack && f.Move == moveIdx)
            {
                f.MoveHitMask |= 1 << hb.Group;
                if (res == HitLanded || res == HitBlocked || res == HitArmored) { f.Contact = res == HitBlocked ? 2 : 1; f.ContactAge = 0; }
                // A launcher that lands from the ground can be cancelled into a jump to chase the opponent.
                if (res == HitLanded && h.Launch && f.Y == 0 && mv.Kind == MoveKind.Normal) f.JumpCancel = true;
            }
        }

        bool Throwable(int p)
        {
            ref FighterState f = ref S.F[p];
            if (f.Y > 0 || f.ThrowProtect > 0 || f.Invuln > 0) return false;
            switch (f.State)
            {
                case FState.Idle: case FState.Dash: case FState.Land: case FState.Recover: case FState.Stunned:
                    return true;
                case FState.BackDash:
                    return f.StateFrame > T.BackDashInvuln;
                case FState.Attack:
                    var mv = Data.Moves[f.Move];
                    return !(f.MoveFrame >= mv.InvulnFrom && f.MoveFrame <= mv.InvulnTo && mv.InvulnTo > 0) && f.Vy <= 0;
            }
            return false;
        }

        bool ThrowConnects(int p)
        {
            ref FighterState f = ref S.F[p];
            if (f.State != FState.Attack || f.Move < 0 || f.Hitstop > 0) return false;
            var mv = Data.Moves[f.Move];
            if (mv.Throw == null || f.MoveFrame < mv.FirstActive || f.MoveFrame > mv.LastActive || !Throwable(1 - p)) return false;
            int reach = (S.F[1 - p].X - f.X) * f.Facing;
            return reach >= -200 && reach <= mv.Throw.Range;
        }

        void StartThrow(int p)
        {
            ref FighterState f = ref S.F[p];
            ref FighterState o = ref S.F[1 - p];
            var mv = Data.Moves[f.Move];
            f.State = FState.Throwing; f.StateFrame = 0; f.Vx = 0; f.PushVx = 0;
            f.ThrowBack = mv.Throw.Techable && (EffIn(p) & (f.Facing > 0 ? Btn.Left : Btn.Right)) != 0;
            o.State = FState.Thrown; o.StateFrame = 0; o.StateTimer = T.TechWindow + 6; o.Move = -1; o.Vx = 0; o.Vy = 0; o.PushVx = 0; o.Crouching = false;
            f.Hitstop = o.Hitstop = 6;
            Emit(EventType.Grab, p, (f.X + o.X) / 2, 1100, f.Move);
        }

        // ---------------------------------------------------------------- hit application

        bool CanBeHit(int p, bool projectile)
        {
            ref FighterState f = ref S.F[p];
            if (f.Invuln > 0) return false;
            switch (f.State)
            {
                case FState.KO: case FState.Knockdown: case FState.Getup: case FState.Thrown:
                    return false;
                case FState.AirHit:
                    return f.Health > 0 && f.Juggle < T.JuggleLimit;
                case FState.BackDash:
                    return f.StateFrame > T.BackDashInvuln;
                case FState.Attack:
                    var mv = Data.Moves[f.Move];
                    if (mv.InvulnTo > 0 && f.MoveFrame >= mv.InvulnFrom && f.MoveFrame <= mv.InvulnTo) return false;
                    if (projectile && mv.ProjInvulnTo > 0 && f.MoveFrame >= mv.ProjInvulnFrom && f.MoveFrame <= mv.ProjInvulnTo) return false;
                    return true;
            }
            return true;
        }

        /// <summary>dir = +1 if the hit comes from the victim's left (pushes them right).</summary>
        bool CanBlock(int p, int dir, Guard guard, out bool low)
        {
            ref FighterState f = ref S.F[p];
            low = false;
            if (guard == Guard.Unblockable || f.Y > 0 || f.Has(Upgrade.BerserkerPlating)) return false;
            if (f.State != FState.Idle && f.State != FState.BlockStun) return false;
            if (Config.Training && p == 1 && (Training.Dummy == DummyMode.BlockAll || (Training.Dummy == DummyMode.BlockAfterFirstHit && f.DummyGuard > 0)))
            {
                low = guard == Guard.Low;
                return true;
            }
            int inp = EffIn(p);
            if ((inp & (dir > 0 ? Btn.Right : Btn.Left)) == 0) return false;
            low = (inp & Btn.Down) != 0;
            return guard == Guard.Mid || (guard == Guard.Low && low) || (guard == Guard.High && !low);
        }

        int ScaleDamage(int vic, int baseDamage, int level)
        {
            ref FighterState v = ref S.F[vic];
            int scale = T.Scaling[Fx.Min(v.ComboHits, T.Scaling.Length - 1)];
            if (level >= 4 && scale < T.SuperMinScale) scale = T.SuperMinScale;
            int dmg = Fx.Max(1, Fx.Permille(baseDamage, scale));
            if (v.Has(Upgrade.Overclock)) dmg = Fx.Permille(dmg, T.OverclockDamage);
            if (v.StArmor != 0) dmg = Fx.Max(1, Fx.Permille(dmg, 1000 - v.StArmor));
            return dmg;
        }

        void DealDamage(int vic, int dmg)
        {
            ref FighterState v = ref S.F[vic];
            if (S.M.Phase != Phase.Fight)
            {
                // Hits after the KO (Self-Destruct) cannot change the round: they carry into the next one.
                if (S.M.Phase == Phase.KO && v.Health > 0) v.CarryDamage += dmg;
                return;
            }
            v.Health -= dmg;
            if (Config.Training && v.Health < 1) v.Health = 1;
        }

        bool AtWall(int p, int dir)
        {
            int limit = T.StageHalf - Robot(p).BodyHalf;
            return dir > 0 ? S.F[p].X >= limit - 10 : S.F[p].X <= -limit + 10;
        }

        /// <summary>Applies one hit from fighter `atk` (or its actor) to fighter `vic`. Returns a Hit* result code.</summary>
        int ApplyHit(int atk, int vic, ref HitInfo h, int dir, int actor, int dmgOverride, bool isEcho, int cx, int cy)
        {
            ref FighterState v = ref S.F[vic];
            ref FighterState a = ref S.F[atk];
            bool strike = actor < 0, self = atk == vic;
            if (!CanBeHit(vic, !strike)) return HitMiss;
            // The attacker's Power stat scales the hit (an overridden damage, such as an echo, already includes it).
            int baseDmg = dmgOverride >= 0 ? dmgOverride : Fx.Permille(h.Damage, 1000 + a.StPower);
            int stop = T.Hitstop[Fx.Clamp(h.Level, 0, T.Hitstop.Length - 1)];

            if (v.State == FState.Attack)
            {
                var vm = Data.Moves[v.Move];
                if (vm.ParryTo > 0 && v.MoveFrame >= vm.ParryFrom && v.MoveFrame <= vm.ParryTo)
                {
                    v.State = FState.Recover; v.StateFrame = 0; v.StateTimer = T.ParryRecover; v.Move = -1;
                    v.Hitstop = T.ParryHitstop;
                    AddMeter(vic, T.ParryMeter);
                    if (strike && !self)
                    {
                        a.Hitstop = T.ParryHitstop; a.Move = -1; a.StateFrame = 0;
                        if (a.Y > 0) a.State = FState.Air;
                        else { a.State = FState.Stunned; a.StateTimer = T.ParryStun; a.Vx = 0; }
                    }
                    Emit(EventType.Parry, vic, cx, cy, h.Level);
                    return HitParried;
                }
                if (vm.CounterTo > 0 && v.MoveFrame >= vm.CounterFrom && v.MoveFrame <= vm.CounterTo && vm.CounterMove >= 0)
                {
                    Emit(EventType.Counter, vic, cx, cy, h.Level);
                    v.Hitstop = 0;
                    if (strike && !self) { a.Hitstop = 14; FaceOpponent(vic); StartMove(vic, vm.CounterMove, true); v.Invuln = 10; }
                    else { v.State = FState.Recover; v.StateFrame = 0; v.StateTimer = 6; v.Move = -1; }   // absorbs projectiles
                    return HitCountered;
                }
            }

            bool low;
            if (CanBlock(vic, dir, h.Guard, out low))
            {
                int chip = h.Chip > 0 ? Fx.Max(1, Fx.Permille(baseDmg, h.Chip)) : 0;
                if (chip > 0 && S.M.Phase == Phase.Fight) v.Health = Fx.Max(1, v.Health - chip);
                v.State = FState.BlockStun; v.StateFrame = 0; v.StateTimer = h.Blockstun; v.Crouching = low; v.Move = -1; v.Vx = 0;
                v.DummyGuard = h.Blockstun + 30;
                ApplyPush(atk, vic, dir, Fx.Permille(h.PushbackBlock, 1000 - v.StWeight), h.PullTo, strike && !self);
                v.Hitstop = stop;
                if (strike && !self) a.Hitstop = stop;
                if (!self) AddMeter(atk, Fx.Permille(baseDmg, T.MeterBlockAtk));
                AddMeter(vic, Fx.Permille(baseDmg, T.MeterBlockAtk));
                Emit(EventType.Block, vic, cx, cy, h.Level, chip);
                return HitBlocked;
            }

            if (v.State == FState.Attack && v.ArmorLeft > 0 && h.Level < 4)
            {
                var vm = Data.Moves[v.Move];
                bool window = vm.ArmorHits > 0 ? v.MoveFrame >= vm.ArmorFrom && v.MoveFrame <= vm.ArmorTo : v.MoveFrame <= vm.LastActive;
                if (window)
                {
                    int admg = ScaleDamage(vic, baseDmg, h.Level);
                    DealDamage(vic, admg);
                    v.ArmorLeft--;
                    v.Hitstop = stop;
                    if (strike && !self) a.Hitstop = stop;
                    if (!self) AddMeter(atk, Fx.Permille(admg, T.MeterHitAtk));
                    AddMeter(vic, Fx.Permille(admg, T.MeterHitVic));
                    Emit(EventType.ArmorHit, vic, cx, cy, h.Level, admg);
                    return HitArmored;
                }
            }

            // ---- clean hit
            int dmg = ScaleDamage(vic, baseDmg, h.Level);
            DealDamage(vic, dmg);
            v.ComboHits++; v.ComboDamage += dmg;
            if (!isEcho) v.EchoCount++;
            v.DummyGuard = 90;
            if (!self) AddMeter(atk, Fx.Permille(dmg, T.MeterHitAtk));
            AddMeter(vic, Fx.Permille(dmg, T.MeterHitVic));

            bool airborne = v.Y > 0 || v.State == FState.AirHit;
            bool launch = h.Launch || h.Knockdown || airborne;
            int lvx = h.Launch ? h.LaunchVx : airborne ? T.AirHitVx : T.KnockdownVx;
            int lvy = h.Launch ? h.LaunchVy : airborne ? T.AirHitVy : T.KnockdownVy;
            bool magnet = !self && (a.Has(Upgrade.MagnetArms) || v.Has(Upgrade.MagnetArms));
            // Heavy builds are shoved and launched less far, light builds further. Launch height is untouched.
            int push = Fx.Permille(h.Pushback, 1000 - v.StWeight);
            lvx = Fx.Permille(lvx, 1000 - v.StWeight);
            if (magnet) { push = -Fx.Permille(push, T.MagnetPull); lvx = -lvx / 2; }

            bool splat = false;
            if (!self && a.Has(Upgrade.WallSplat) && h.Level >= 2 && !v.WallSplatUsed)
            {
                int wall = dir > 0 ? T.StageHalf : -T.StageHalf;
                if (Fx.Abs(wall - v.X) <= T.WallSplatRange) splat = true;
            }
            if (h.WallBounce && !v.WallSplatUsed) splat = true;

            v.Move = -1; v.StateFrame = 0; v.Vx = 0; v.ThrowBack = false;
            if (splat)
            {
                // Bounce back off the wall toward the attacker for a follow-up.
                v.WallSplatUsed = true;
                v.State = FState.AirHit; v.Vx = -dir * T.WallSplatVx; v.Vy = T.WallSplatVy; v.PushVx = 0;
                v.X = dir > 0 ? T.StageHalf - Robot(vic).BodyHalf : -T.StageHalf + Robot(vic).BodyHalf;
                stop += 6;
                Emit(EventType.WallSplat, vic, v.X, v.Y + 1000);
            }
            else if (launch)
            {
                v.Juggle += h.Juggle;
                v.State = FState.AirHit; v.Vx = dir * lvx; v.Vy = Fx.Max(lvy, 10); v.PushVx = 0;
            }
            else
            {
                int stun = h.Hitstun - Fx.Max(0, v.ComboHits - T.HitstunDecayStart);
                v.State = FState.HitStun; v.StateTimer = Fx.Max(T.MinHitstun, stun);
                ApplyPush(atk, vic, dir, push, h.PullTo, strike && !self);
            }
            v.Crouching = v.Crouching && v.State == FState.HitStun;
            v.Hitstop = stop;
            if (strike && !self) a.Hitstop = stop;

            if (!self && !isEcho && a.Has(Upgrade.EchoStrike) && v.EchoCount % 3 == 0 && Data.EchoActor >= 0)
            {
                int id = SpawnActor(Data.EchoActor, atk, v.X, v.Y, dir);
                if (id >= 0) S.A[id].Damage = Fx.Max(1, Fx.Permille(baseDmg, T.EchoDelayDamage));
            }
            Emit(EventType.Hit, vic, cx, cy, h.Level, dmg);
            return HitLanded;
        }

        /// <summary>Ground pushback. In the corner the attacker slides back instead of the defender.</summary>
        void ApplyPush(int atk, int vic, int dir, int push, int pullTo, bool strike)
        {
            ref FighterState v = ref S.F[vic];
            ref FighterState a = ref S.F[atk];
            if (pullTo > 0 && atk != vic)
            {
                int dist = Fx.Abs(v.X - a.X);
                v.PushVx = dist > pullTo ? -dir * ((dist - pullTo) * (1000 - T.Friction) / 1000) : 0;
                return;
            }
            if (strike && push > 0 && AtWall(vic, dir) && a.Y == 0) { a.PushVx = -dir * push; v.PushVx = 0; }
            else v.PushVx = dir * push;
        }
    }
}
