namespace ScrapCircuit.Sim
{
    /// <summary>Actors: projectiles, mines, drones, turrets, shockwaves, echo hits, explosions, beams.</summary>
    public sealed partial class GameSim
    {
        public const int DroneHover = 0, DroneAttack = 1, DroneRecall = 2, DroneRise = 3, DroneMove = 4;
        public const int MineArming = 0, MineArmed = 1, MineFuse = 2;

        static bool ProjectileLike(ActorKind k) { return k == ActorKind.Projectile || k == ActorKind.Arc || k == ActorKind.Wave; }

        int FindActor(int owner, ActorKind kind)
        {
            for (int i = 0; i < S.A.Length; i++)
                if (S.A[i].Active && S.A[i].Owner == owner && Data.Actors[S.A[i].Def].Kind == kind) return i;
            return -1;
        }

        /// <summary>Returns the actor slot, or -1 if it could not spawn.</summary>
        int SpawnActor(int def, int owner, int x, int y, int facing)
        {
            var d = Data.Actors[def];
            if (d.Max > 0)
            {
                int count = 0, oldest = -1;
                for (int i = 0; i < S.A.Length; i++)
                    if (S.A[i].Active && S.A[i].Owner == owner && S.A[i].Def == def)
                    {
                        count++;
                        if (oldest < 0 || S.A[i].Id < S.A[oldest].Id) oldest = i;
                    }
                if (count >= d.Max)
                {
                    if (!d.Replace) { Emit(EventType.Fizzle, owner, x, y, def); return -1; }
                    Despawn(oldest, false);
                }
            }
            int slot = -1;
            for (int i = 0; i < S.A.Length; i++) if (!S.A[i].Active) { slot = i; break; }
            if (slot < 0) return -1;

            bool grounded = d.Kind == ActorKind.Wave || d.Kind == ActorKind.Mine || d.Kind == ActorKind.Turret;
            bool fixedPlace = grounded || d.Kind == ActorKind.Drone;
            var a = new ActorState
            {
                Active = true, Id = ++S.M.NextActorId, Def = def, Owner = owner, Facing = facing,
                X = fixedPlace ? Fx.Clamp(x, -T.StageHalf + 300, T.StageHalf - 300) : x,
                Y = grounded ? 0 : d.Kind == ActorKind.Drone ? d.HoverY : y,
                Vx = d.Vx * facing, Vy = d.Vy, HitsLeft = d.Hits, Hp = d.Hp, Damage = -1
            };
            // Projectiles and beams fired by a light or medium super carry that tier's reduced damage.
            if (d.HasHit && owner >= 0 && owner < 2)
            {
                int tier = TierScale(ref S.F[owner]);
                if (tier != 1000) a.Damage = Fx.Max(1, Fx.Permille(Fx.Permille(d.Hit.Damage, tier), 1000 + S.F[owner].StPower));
            }
            if (d.AimAtTarget)
            {
                ref FighterState o = ref S.F[1 - owner];
                Aim(o.X - a.X, o.Y + 900 - a.Y, d.Speed > 0 ? d.Speed : Fx.Abs(d.Vx), out a.Vx, out a.Vy);
                if (a.Vx != 0) a.Facing = a.Vx > 0 ? 1 : -1;
            }
            S.A[slot] = a;
            Emit(EventType.Spawn, owner, a.X, a.Y, def, a.Id);
            return slot;
        }

        static void Aim(int dx, int dy, int speed, out int vx, out int vy)
        {
            int len = Fx.Sqrt((long)dx * dx + (long)dy * dy);
            if (len == 0) { vx = speed; vy = 0; return; }
            vx = (int)((long)dx * speed / len); vy = (int)((long)dy * speed / len);
        }

        void Despawn(int i, bool destroyed)
        {
            ref ActorState a = ref S.A[i];
            if (!a.Active) return;
            Emit(EventType.ActorGone, destroyed ? 1 : 0, a.X, a.Y, a.Def, a.Id);
            a.Active = false;
        }

        void Explode(int i)
        {
            ref ActorState a = ref S.A[i];
            var d = Data.Actors[a.Def];
            int owner = a.Owner, x = a.X, y = a.Y, facing = a.Facing;
            Despawn(i, true);
            if (d.ExplodeActor >= 0) SpawnActor(d.ExplodeActor, owner, x, y, facing);
        }

        bool ActorHitActive(ref ActorState a, ActorDef d)
        {
            if (!d.HasHit || a.HitsLeft <= 0) return false;
            switch (d.Kind)
            {
                case ActorKind.Projectile: case ActorKind.Arc: case ActorKind.Wave: case ActorKind.Beam:
                    return a.Age > d.Startup;
                case ActorKind.Echo: case ActorKind.Explosion:
                    return a.Age > d.Startup && a.Age <= d.Startup + d.Active;
                case ActorKind.Drone:
                    return a.Mode == DroneAttack || a.Mode == DroneRecall;
            }
            return false;
        }

        void TickActors()
        {
            for (int i = 0; i < S.A.Length; i++)
            {
                ref ActorState a = ref S.A[i];
                if (!a.Active) continue;
                var d = Data.Actors[a.Def];
                ref FighterState own = ref S.F[a.Owner];
                ref FighterState opp = ref S.F[1 - a.Owner];
                a.Age++;
                if (a.HitCooldown > 0) a.HitCooldown--;
                if (a.HurtCooldown > 0) a.HurtCooldown--;

                switch (d.Kind)
                {
                    case ActorKind.Projectile: case ActorKind.Arc: case ActorKind.Wave: case ActorKind.Beam:
                        a.X += a.Vx; a.Y += a.Vy; a.Vy -= d.Gravity;
                        if (d.Gravity > 0 && a.Y <= 0) { a.Y = 0; Explode(i); break; }
                        if (a.X > T.StageHalf || a.X < -T.StageHalf)
                        {
                            if (own.Has(Upgrade.RicochetCore) && !a.Bounced && d.Kind != ActorKind.Beam && a.Vx != 0)
                            {
                                // Ricochet Core: bounce once; after that it can hit its owner too.
                                a.X = Fx.Clamp(a.X, -T.StageHalf, T.StageHalf);
                                a.Vx = -a.Vx; a.Facing = -a.Facing; a.Bounced = true; a.HitOwner = true;
                                Emit(EventType.ActorBounce, a.Owner, a.X, a.Y, a.Def, a.Id);
                            }
                            else { Despawn(i, false); break; }
                        }
                        if (a.Age >= d.Life) Despawn(i, false);
                        break;

                    case ActorKind.Echo: case ActorKind.Explosion:
                        if (a.Age >= Fx.Max(d.Life, d.Startup + d.Active)) Despawn(i, false);
                        break;

                    case ActorKind.Mine:
                        if (a.Mode == MineArming) { if (a.Age >= d.ArmTime) a.Mode = MineArmed; }
                        else if (a.Mode == MineArmed)
                        {
                            if (Fx.Abs(opp.X - a.X) <= d.TriggerRange && opp.Y < 700 && opp.State != FState.KO) { a.Mode = MineFuse; a.Timer = d.Fuse; }
                        }
                        else if (--a.Timer <= 0) { Explode(i); break; }
                        if (a.Age >= d.Life) Despawn(i, false);
                        break;

                    case ActorKind.Turret:
                        a.Facing = opp.X >= a.X ? 1 : -1;
                        if (d.FireInterval > 0 && ++a.Timer >= d.FireInterval)
                        {
                            a.Timer = 0;
                            if (d.FireActor >= 0 && S.M.Phase == Phase.Fight) SpawnActor(d.FireActor, a.Owner, a.X + a.Facing * 300, a.Y + d.HoverY, a.Facing);
                        }
                        if (a.Age >= d.Life) Despawn(i, false);
                        break;

                    case ActorKind.Drone:
                        TickDrone(i);
                        break;
                }
            }
        }

        void TickDrone(int i)
        {
            ref ActorState a = ref S.A[i];
            var d = Data.Actors[a.Def];
            ref FighterState own = ref S.F[a.Owner];
            ref FighterState opp = ref S.F[1 - a.Owner];
            if (a.Mode != DroneAttack) a.Facing = opp.X >= a.X ? 1 : -1;
            switch (a.Mode)
            {
                case DroneHover:
                    a.Vx = 0; a.Vy = 0;
                    if (d.FireInterval > 0 && ++a.Timer >= d.FireInterval)
                    {
                        a.Timer = 0;
                        if (d.FireActor >= 0 && S.M.Phase == Phase.Fight) SpawnActor(d.FireActor, a.Owner, a.X, a.Y, a.Facing);
                    }
                    break;
                case DroneAttack:
                    a.X += a.Vx; a.Y = Fx.Max(300, a.Y + a.Vy);
                    if (++a.Timer >= d.AttackFrames) { a.Mode = DroneRise; a.Timer = 0; }
                    break;
                case DroneRise:
                    a.Y = Fx.Min(d.HoverY, a.Y + 40);
                    if (a.Y >= d.HoverY) { a.Mode = DroneHover; a.Timer = 0; }
                    break;
                case DroneRecall:
                {
                    int dx = own.X - a.X, dy = own.Y + 1000 - a.Y;
                    if (Fx.Abs(dx) < 400 && Fx.Abs(dy) < 600)
                    {
                        Despawn(i, false);
                        own.DroneRebuild = 45;
                        return;
                    }
                    Aim(dx, dy, d.Speed * 3 / 2, out a.Vx, out a.Vy);
                    a.X += a.Vx; a.Y += a.Vy;
                    break;
                }
                case DroneMove:
                {
                    int dx = a.Tx - a.X, step = Fx.Max(1, d.Speed);
                    if (Fx.Abs(dx) <= step) { a.X = a.Tx; a.Mode = a.Y < d.HoverY ? DroneRise : DroneHover; }
                    else a.X += Fx.Sign(dx) * step;
                    break;
                }
            }
            a.X = Fx.Clamp(a.X, -T.StageHalf + 300, T.StageHalf - 300);
        }

        void DroneCommand(int p, DroneCmd cmd, int x, int y)
        {
            ref FighterState f = ref S.F[p];
            ref FighterState o = ref S.F[1 - p];
            var r = Data.Robots[f.Robot];
            int di = FindActor(p, ActorKind.Drone);
            Emit(EventType.DroneCmd, p, f.X, f.Y, (int)cmd);
            if (cmd == DroneCmd.Deploy)
            {
                int tx = Fx.Clamp(f.X + f.Facing * x, -T.StageHalf + 300, T.StageHalf - 300);
                if (di >= 0) { S.A[di].Mode = DroneMove; S.A[di].Tx = tx; }
                else if (f.DroneRebuild > 0 || (r.DroneActor < 0 && Data.DefaultDrone < 0)) Emit(EventType.Fizzle, p, f.X, f.Y);
                else SpawnActor(r.DroneActor >= 0 ? r.DroneActor : Data.DefaultDrone, p, tx, y, f.Facing);
                return;
            }
            if (di < 0) { Emit(EventType.Fizzle, p, f.X, f.Y); return; }
            ref ActorState a = ref S.A[di];
            var d = Data.Actors[a.Def];
            switch (cmd)
            {
                case DroneCmd.Attack:
                    Aim(o.X - a.X, o.Y + 900 - a.Y, d.Speed, out a.Vx, out a.Vy);
                    a.Facing = a.Vx >= 0 ? 1 : -1;
                    a.Mode = DroneAttack; a.Timer = 0; a.HitsLeft = d.Hits; a.HitCooldown = 0;
                    break;
                case DroneCmd.Recall:
                    a.Mode = DroneRecall; a.HitsLeft = d.Hits; a.HitCooldown = 0;
                    break;
                case DroneCmd.Swap:
                {
                    int limit = T.StageHalf - r.BodyHalf, fx = f.X;
                    f.X = Fx.Clamp(a.X, -limit, limit); a.X = fx;
                    FaceOpponent(p);
                    Emit(EventType.Teleport, p, fx, f.Y, f.X);
                    break;
                }
            }
        }

        void DamageActor(int i, int attacker)
        {
            ref ActorState a = ref S.A[i];
            var d = Data.Actors[a.Def];
            a.HurtCooldown = 12;
            if (--a.Hp > 0) return;
            if (d.Kind == ActorKind.Drone) S.F[a.Owner].DroneRebuild = d.Rebuild;
            Despawn(i, true);
        }

        /// <summary>A fighter's strike can destroy opposing drones/turrets and nullify projectiles.</summary>
        void StrikesVsActors(int p)
        {
            ref FighterState f = ref S.F[p];
            if (f.State != FState.Attack || f.Move < 0) return;
            var mv = Data.Moves[f.Move];
            for (int h = 0; h < mv.Hitboxes.Length; h++)
            {
                var hb = mv.Hitboxes[h];
                if (f.MoveFrame < hb.From || f.MoveFrame > hb.To) continue;
                Rect box = Rect.FromBox(f.X, f.Y, f.Facing, hb.X, hb.Y, hb.W, hb.H);
                for (int i = 0; i < S.A.Length; i++)
                {
                    ref ActorState a = ref S.A[i];
                    if (!a.Active || a.Owner == p) continue;
                    var d = Data.Actors[a.Def];
                    if (d.Hp > 0 && a.HurtCooldown == 0 && box.Overlaps(Rect.FromBox(a.X, a.Y, a.Facing, d.HurtX, d.HurtY, d.HurtW, d.HurtH)))
                    {
                        if (f.Hitstop < 4) f.Hitstop = 4;
                        DamageActor(i, p);
                    }
                    else if (hb.Hit.Nullify && ProjectileLike(d.Kind) && box.Overlaps(Rect.FromBox(a.X, a.Y, a.Facing, d.BoxX, d.BoxY, d.BoxW, d.BoxH)))
                        Despawn(i, true);
                }
            }
        }

        void ActorsVsActors()
        {
            for (int i = 0; i < S.A.Length; i++)
            {
                if (!S.A[i].Active) continue;
                for (int j = i + 1; j < S.A.Length; j++)
                {
                    ref ActorState a = ref S.A[i];
                    ref ActorState b = ref S.A[j];
                    if (!a.Active) break;
                    if (!b.Active || a.Owner == b.Owner) continue;
                    var da = Data.Actors[a.Def]; var db = Data.Actors[b.Def];
                    bool ha = ActorHitActive(ref a, da) && da.Kind != ActorKind.Echo, hb = ActorHitActive(ref b, db) && db.Kind != ActorKind.Echo;
                    if (!ha && !hb) continue;
                    Rect ra = Rect.FromBox(a.X, a.Y, a.Facing, da.BoxX, da.BoxY, da.BoxW, da.BoxH);
                    Rect rb = Rect.FromBox(b.X, b.Y, b.Facing, db.BoxX, db.BoxY, db.BoxW, db.BoxH);
                    if (ha && hb && ra.Overlaps(rb) && (ProjectileLike(da.Kind) || ProjectileLike(db.Kind)))
                    {
                        Emit(EventType.Clash, 0, (a.X + b.X) / 2, (a.Y + b.Y) / 2);
                        bool pa = ProjectileLike(da.Kind), pb = ProjectileLike(db.Kind);
                        if (pb && --b.HitsLeft <= 0) Despawn(j, true);
                        if (pa && --a.HitsLeft <= 0) Despawn(i, true);
                        continue;
                    }
                    if (ha && db.Hp > 0 && b.HurtCooldown == 0 && ra.Overlaps(Rect.FromBox(b.X, b.Y, b.Facing, db.HurtX, db.HurtY, db.HurtW, db.HurtH)))
                    {
                        DamageActor(j, a.Owner);
                        if (ProjectileLike(da.Kind) && --a.HitsLeft <= 0) Despawn(i, true);
                    }
                    else if (hb && da.Hp > 0 && a.HurtCooldown == 0 && rb.Overlaps(Rect.FromBox(a.X, a.Y, a.Facing, da.HurtX, da.HurtY, da.HurtW, da.HurtH)))
                    {
                        DamageActor(i, b.Owner);
                        if (b.Active && ProjectileLike(db.Kind) && --b.HitsLeft <= 0) Despawn(j, true);
                    }
                }
            }
        }

        void ActorsVsFighters()
        {
            for (int i = 0; i < S.A.Length; i++)
            {
                ref ActorState a = ref S.A[i];
                if (!a.Active || a.HitCooldown > 0) continue;
                var d = Data.Actors[a.Def];
                if (!ActorHitActive(ref a, d)) continue;
                Rect box = Rect.FromBox(a.X, a.Y, a.Facing, d.BoxX, d.BoxY, d.BoxW, d.BoxH);
                for (int vic = 0; vic < 2; vic++)
                {
                    if (vic == a.Owner && !a.HitOwner) continue;
                    Rect hurt = Hurtbox(vic);
                    if (!box.Overlaps(hurt)) continue;
                    ref FighterState v = ref S.F[vic];
                    int dir = a.Vx != 0 ? Fx.Sign(a.Vx) : (v.X >= a.X ? 1 : -1);
                    HitInfo h = d.Hit;
                    int cx = (Fx.Max(box.X0, hurt.X0) + Fx.Min(box.X1, hurt.X1)) / 2, cy = (Fx.Max(box.Y0, hurt.Y0) + Fx.Min(box.Y1, hurt.Y1)) / 2;
                    int res = ApplyHit(a.Owner, vic, ref h, dir, i, a.Damage, d.Kind == ActorKind.Echo, cx, cy);
                    if (res == HitMiss) continue;
                    Emit(EventType.ActorHit, vic, cx, cy, a.Def, a.Id);
                    a.HitCooldown = d.HitInterval;
                    if (res == HitParried || res == HitCountered) a.HitsLeft = 0; else a.HitsLeft--;
                    if (a.HitsLeft <= 0 && ProjectileLike(d.Kind)) Despawn(i, true);
                    break;
                }
            }
        }
    }
}
