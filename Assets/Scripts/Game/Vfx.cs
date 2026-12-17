using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ScrapCircuit.Sim;
using SimEventType = ScrapCircuit.Sim.EventType;

namespace ScrapCircuit.Game
{
    /// <summary>
    /// Lightweight sprite-particle system (one dynamic mesh per texture/blend pair) plus the mapping from sim
    /// events to effects: hit sparks sized by strength, block sparks, debris, dust, trails, super flash, KO bursts.
    /// All textures are procedural.
    /// </summary>
    public sealed class VfxSystem
    {
        struct Particle
        {
            public Vector3 Pos; public Vector2 Vel;
            public float Gravity, Drag, Size0, Size1, Rot, RotVel, Life, Age, Stretch;
            public Color C0, C1;
        }

        sealed class Batch
        {
            public readonly List<Particle> Parts = new List<Particle>(128);
            public readonly Mesh Mesh = new Mesh();
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<Color> cols = new List<Color>();
            readonly List<int> tris = new List<int>();

            public Batch(Transform parent, string name, Texture2D tex, bool additive, int queue)
            {
                var go = new GameObject("Vfx_" + name);
                go.transform.SetParent(parent, false);
                Mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = Mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = Mats.NewSprite(tex, additive, queue);
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            public void Update(float dt)
            {
                verts.Clear(); uvs.Clear(); cols.Clear(); tris.Clear();
                for (int i = Parts.Count - 1; i >= 0; i--)
                {
                    Particle p = Parts[i];
                    p.Age += dt;
                    if (p.Age >= p.Life) { Parts[i] = Parts[Parts.Count - 1]; Parts.RemoveAt(Parts.Count - 1); continue; }
                    p.Vel.y -= p.Gravity * dt;
                    p.Vel *= Mathf.Max(0f, 1f - p.Drag * dt);
                    p.Pos += new Vector3(p.Vel.x, p.Vel.y, 0f) * dt;
                    if (p.Pos.y < 0.02f && p.Gravity > 0f) { p.Pos.y = 0.02f; p.Vel.y = -p.Vel.y * 0.4f; p.Vel.x *= 0.6f; }
                    p.Rot += p.RotVel * dt;
                    Parts[i] = p;

                    float k = p.Age / p.Life;
                    float size = Mathf.Lerp(p.Size0, p.Size1, k);
                    Color c = Color.Lerp(p.C0, p.C1, k);
                    float rot = p.Rot;
                    float sx = size, sy = size;
                    if (p.Stretch > 0f)
                    {
                        rot = Mathf.Atan2(p.Vel.y, p.Vel.x);
                        sx = size * (1f + p.Stretch * p.Vel.magnitude * 0.12f);
                        sy = size * 0.35f;
                    }
                    float cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
                    Vector3 ax = new Vector3(cs, sn, 0f) * (sx * 0.5f), ay = new Vector3(-sn, cs, 0f) * (sy * 0.5f);
                    int b = verts.Count;
                    verts.Add(p.Pos - ax - ay); verts.Add(p.Pos + ax - ay); verts.Add(p.Pos + ax + ay); verts.Add(p.Pos - ax + ay);
                    uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
                    cols.Add(c); cols.Add(c); cols.Add(c); cols.Add(c);
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1); tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
                }
                Mesh.Clear();
                if (verts.Count == 0) return;
                Mesh.SetVertices(verts);
                Mesh.SetUVs(0, uvs);
                Mesh.SetColors(cols);
                Mesh.SetTriangles(tris, 0);
                Mesh.bounds = new Bounds(new Vector3(0f, 5f, 0f), new Vector3(200f, 100f, 50f));
            }
        }

        readonly Batch sparks, stars, glows, rings, debris, puffs, bolts, bursts;

        public VfxSystem(Transform parent)
        {
            var root = new GameObject("Vfx").transform;
            root.SetParent(parent, false);
            puffs = new Batch(root, "Puffs", ProcTex.Puff, false, 3010);
            debris = new Batch(root, "Debris", ProcTex.White, false, 3020);
            bursts = new Batch(root, "Bursts", ProcTex.BigBurst, false, 3030);
            glows = new Batch(root, "Glows", ProcTex.SoftCircle, true, 3040);
            rings = new Batch(root, "Rings", ProcTex.Ring, true, 3041);
            sparks = new Batch(root, "Sparks", ProcTex.Streak, true, 3042);
            stars = new Batch(root, "Stars", ProcTex.Star, true, 3043);
            bolts = new Batch(root, "Bolts", ProcTex.Bolt, true, 3044);
        }

        public void Update(float dt)
        {
            puffs.Update(dt); debris.Update(dt); bursts.Update(dt); glows.Update(dt);
            rings.Update(dt); sparks.Update(dt); stars.Update(dt); bolts.Update(dt);
        }

        static Color Hdr(Color c, float mul) { return new Color(c.r * mul, c.g * mul, c.b * mul, c.a); }
        static Color Fade(Color c) { c.a = 0f; return c; }
        static float R(float a, float b) { return Random.Range(a, b); }

        void Emit(Batch b, Vector3 pos, Vector2 vel, float size0, float size1, float life, Color c0, Color c1,
            float gravity = 0f, float drag = 0f, float rot = 0f, float rotVel = 0f, float stretch = 0f)
        {
            if (b.Parts.Count > 900) return;
            b.Parts.Add(new Particle
            {
                Pos = pos, Vel = vel, Size0 = size0, Size1 = size1, Life = life, C0 = c0, C1 = c1,
                Gravity = gravity, Drag = drag, Rot = rot, RotVel = rotVel, Stretch = stretch
            });
        }

        // ------------------------------------------------------------ building blocks (public for menus/actors)

        /// <summary>Impact spark burst. level 0..4 scales size, count and reach. dir = +1/-1 pushes sparks that way.</summary>
        public void HitSpark(Vector3 pos, int level, Color color, int dir)
        {
            float s = 0.7f + 0.35f * level;
            pos.z = -0.4f;
            Emit(bursts, pos, Vector2.zero, 0.5f * s, 1.5f * s, 0.14f, Color.white, Fade(Color.white), 0f, 0f, R(0f, 6f));
            Emit(stars, pos, Vector2.zero, 0.6f * s, 2.0f * s, 0.2f, Hdr(color, 2.5f), Fade(color), 0f, 0f, R(0f, 6f), 3f);
            Emit(glows, pos, Vector2.zero, 1.6f * s, 2.6f * s, 0.22f, Hdr(color, 1.4f), Fade(color));
            Emit(rings, pos, Vector2.zero, 0.4f * s, 2.4f * s, 0.25f, Hdr(Color.white, 1.5f), Fade(color));
            int n = 6 + level * 4;
            for (int i = 0; i < n; i++)
            {
                float a = R(-1.2f, 1.2f) + (dir >= 0 ? 0f : Mathf.PI);
                float sp = R(5f, 12f) * s;
                Emit(sparks, pos, new Vector2(Mathf.Cos(a), Mathf.Sin(a) + 0.3f) * sp, R(0.25f, 0.45f) * s, 0.05f, R(0.18f, 0.4f),
                    Hdr(Color.Lerp(color, Color.white, 0.5f), 3f), Fade(color), 14f, 2.5f, 0f, 0f, 1f);
            }
            if (level >= 2) Debris(pos, 3 + level * 2, dir, new Color(0.25f, 0.25f, 0.3f));
        }

        public void BlockSpark(Vector3 pos, int level, int dir)
        {
            float s = 0.6f + 0.2f * level;
            pos.z = -0.4f;
            Color c = new Color(0.5f, 0.8f, 1f, 1f);
            Emit(rings, pos, Vector2.zero, 0.3f * s, 1.6f * s, 0.18f, Hdr(c, 2f), Fade(c));
            Emit(glows, pos, Vector2.zero, 1.0f * s, 1.4f * s, 0.12f, Hdr(c, 1.2f), Fade(c));
            for (int i = 0; i < 5 + level * 2; i++)
            {
                float a = R(-0.9f, 0.9f) + (dir >= 0 ? 0f : Mathf.PI);
                Emit(sparks, pos, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R(4f, 8f), 0.22f, 0.03f, R(0.12f, 0.25f),
                    Hdr(c, 3f), Fade(c), 8f, 3f, 0f, 0f, 1f);
            }
        }

        public void Debris(Vector3 pos, int count, int dir, Color color)
        {
            for (int i = 0; i < count; i++)
            {
                float a = R(0.2f, 1.4f);
                float sp = R(3f, 8f);
                var vel = new Vector2(Mathf.Cos(a) * sp * (dir >= 0 ? 1f : -1f) * R(0.3f, 1f), Mathf.Sin(a) * sp);
                Color c = Color.Lerp(color, UiKit.Yellow, R(0f, 0.4f));
                Emit(debris, pos, vel, R(0.05f, 0.12f), R(0.04f, 0.08f), R(0.5f, 0.9f), c, c, 22f, 0.5f, R(0f, 6f), R(-20f, 20f));
            }
        }

        public void Dust(Vector3 pos, int count, float size)
        {
            pos.y = Mathf.Max(pos.y, 0.05f); pos.z = -0.3f;
            Color c = new Color(1f, 0.95f, 0.8f, 0.75f);
            for (int i = 0; i < count; i++)
            {
                float dir = (i & 1) == 0 ? 1f : -1f;
                Emit(puffs, pos + new Vector3(R(-0.15f, 0.15f), R(0f, 0.1f), 0f), new Vector2(dir * R(1f, 3.2f), R(0.3f, 1.2f)) * size,
                    0.25f * size, 0.75f * size, R(0.3f, 0.5f), c, Fade(c), -0.5f, 3f, R(0f, 6f), R(-3f, 3f));
            }
        }

        public void Trail(Vector3 pos, Color color, float size)
        {
            pos.z = 0.05f;
            Emit(glows, pos, new Vector2(R(-0.3f, 0.3f), R(-0.3f, 0.3f)), size * 2.4f, size * 0.4f, 0.22f, Hdr(color, 1.6f), Fade(color));
        }

        public void Zap(Vector3 pos, Color color, float size)
        {
            pos.z = -0.4f;
            for (int i = 0; i < 4; i++)
                Emit(bolts, pos + new Vector3(R(-0.4f, 0.4f), R(-0.4f, 0.4f), 0f) * size, Vector2.zero, size * R(0.8f, 1.5f), size * 0.6f,
                    R(0.08f, 0.2f), Hdr(color, 3f), Fade(color), 0f, 0f, R(0f, 6.28f));
        }

        public void Shockwave(Vector3 pos, Color color, float size)
        {
            pos.z = -0.3f;
            Emit(rings, pos, Vector2.zero, size * 0.3f, size * 3f, 0.35f, Hdr(color, 2f), Fade(color));
            Emit(rings, pos, Vector2.zero, size * 0.1f, size * 2f, 0.45f, Hdr(Color.white, 1.5f), Fade(color));
        }

        /// <summary>Crescent swoosh in front of an attacker on the first active frame: reads as a smear frame.</summary>
        public void Swoosh(Vector3 pos, int dir, int level, Color color)
        {
            pos.z = -0.35f;
            float s = 0.9f + 0.4f * level;
            Emit(sparks, pos, new Vector2(dir * 9f, 0f), 1.1f * s, 0.6f * s, 0.10f, Hdr(Color.white, 1.3f), Fade(color), 0f, 6f, 0f, 0f, 0.6f);
        }

        public void Explosion(Vector3 pos, float size, Color color)
        {
            pos.z = -0.4f;
            Emit(bursts, pos, Vector2.zero, size * 0.6f, size * 2.2f, 0.22f, Color.white, Fade(UiKit.Yellow), 0f, 0f, R(0f, 6f));
            Emit(glows, pos, Vector2.zero, size * 2f, size * 4f, 0.4f, Hdr(color, 2.5f), Fade(color));
            Shockwave(pos, color, size);
            for (int i = 0; i < 18; i++)
            {
                float a = R(0f, 6.28f);
                Emit(sparks, pos, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R(6f, 16f), 0.4f, 0.05f, R(0.3f, 0.6f), Hdr(color, 3f), Fade(color), 10f, 2f, 0f, 0f, 1f);
            }
            for (int i = 0; i < 8; i++)
                Emit(puffs, pos + new Vector3(R(-0.5f, 0.5f), R(-0.3f, 0.5f), 0f) * size, new Vector2(R(-2f, 2f), R(0.5f, 3f)), size * 0.5f, size * 1.4f,
                    R(0.5f, 0.9f), new Color(0.25f, 0.22f, 0.3f, 0.8f), new Color(0.25f, 0.22f, 0.3f, 0f), -1f, 2f, R(0f, 6f), R(-2f, 2f));
            Debris(pos, 12, 1, new Color(0.2f, 0.2f, 0.25f));
            Debris(pos, 12, -1, new Color(0.2f, 0.2f, 0.25f));
        }

        // ------------------------------------------------------------ sim events

        public void HandleEvent(MatchRunner m, SimEvent e)
        {
            GameSim sim = m.Sim;
            int p = Mathf.Clamp(e.Player, 0, 1);
            FighterState f = sim.S.F[p];
            Vector3 feet = MatchRunner.ToWorld(f.X, f.Y);
            Vector3 at = MatchRunner.ToWorld(e.X, e.Y);
            Color own = m.PlayerColor(p), other = m.PlayerColor(1 - p);
            switch (e.Type)
            {
                case SimEventType.Hit:
                {
                    int dir = sim.S.F[1 - p].Facing;
                    HitSpark(at, e.A, other, dir);
                    m.Robots[p].Flash(Color.white, 0.55f + 0.1f * e.A);
                    if (e.A >= 3) Zap(at, other, 1.2f);
                    break;
                }
                case SimEventType.ActorHit:
                    HitSpark(m.Robots[p].Chest, 1, other, -f.Facing);
                    m.Robots[p].Flash(Color.white, 0.5f);
                    break;
                case SimEventType.Block:
                    BlockSpark(at.sqrMagnitude > 0.01f ? at : m.Robots[p].Chest + new Vector3(f.Facing * 0.5f, 0f, 0f), e.A, -f.Facing);
                    m.Robots[p].Flash(new Color(0.5f, 0.8f, 1f), 0.25f);
                    break;
                case SimEventType.ArmorHit:
                    Shockwave(m.Robots[p].Chest, UiKit.Orange, 0.8f);
                    m.Robots[p].Flash(UiKit.Orange, 0.6f);
                    break;
                case SimEventType.Parry:
                    Shockwave(m.Robots[p].Chest + new Vector3(f.Facing * 0.6f, 0f, 0f), UiKit.Cyan, 1.2f);
                    Zap(m.Robots[p].Chest + new Vector3(f.Facing * 0.6f, 0f, 0f), Color.white, 1f);
                    m.Robots[p].Flash(UiKit.Cyan, 0.7f);
                    break;
                case SimEventType.Counter:
                    Shockwave(m.Robots[p].Chest, UiKit.Magenta, 1.2f);
                    m.Robots[p].Flash(UiKit.Magenta, 0.7f);
                    break;
                case SimEventType.Swing:
                {
                    MoveDef mv = sim.CurrentMove(p);
                    float reach = 0.9f, height = m.Robots[p].Height * 0.6f;
                    if (mv != null && mv.Hitboxes.Length > 0)
                    {
                        HitboxDef hb = mv.Hitboxes[0];
                        reach = (hb.X + hb.W * 0.6f) / 1000f; height = (hb.Y + hb.H * 0.5f) / 1000f;
                    }
                    Swoosh(feet + new Vector3(f.Facing * reach * 0.7f, height, 0f), f.Facing, e.A, own);
                    break;
                }
                case SimEventType.Grab:
                    Emit(stars, m.Robots[p].Chest + new Vector3(f.Facing * 0.7f, 0f, -0.4f), Vector2.zero, 0.5f, 1.6f, 0.18f, Hdr(UiKit.Yellow, 2f), Fade(UiKit.Yellow));
                    break;
                case SimEventType.ThrowHit:
                    HitSpark(feet + new Vector3(0f, 0.3f, 0f), 3, other, 1);
                    Dust(feet, 8, 1.4f);
                    m.Robots[p].Flash(Color.white, 0.7f);
                    break;
                case SimEventType.Tech:
                    Shockwave((m.Robots[0].Chest + m.Robots[1].Chest) * 0.5f, Color.white, 1f);
                    break;
                case SimEventType.Jump: Dust(feet, 4, 0.8f); break;
                case SimEventType.Land: Dust(feet, 4, 0.9f); break;
                case SimEventType.Dash:
                case SimEventType.BackDash:
                    Dust(feet, 5, 1f);
                    m.Robots[p].SpawnGhost(own);
                    break;
                case SimEventType.AirDash:
                    Shockwave(m.Robots[p].Chest, own, 0.6f);
                    m.Robots[p].SpawnGhost(own);
                    break;
                case SimEventType.Knockdown: Dust(feet, 8, 1.3f); break;
                case SimEventType.Teleport:
                {
                    Vector3 from = at + new Vector3(0f, 1f, 0f);
                    Zap(from, own, 1.4f);
                    Shockwave(from, own, 0.8f);
                    m.Robots[p].SpawnGhost(own, 0.4f);
                    Zap(new Vector3(e.A / 1000f, 1f, 0f), own, 1.4f);
                    break;
                }
                case SimEventType.WallSplat:
                    Explosion(m.Robots[p].Chest, 0.9f, Color.white);
                    Debris(m.Robots[p].Chest, 14, -Fx.Sign(f.X), new Color(0.5f, 0.45f, 0.4f));
                    break;
                case SimEventType.MeterFull:
                    Shockwave(m.Robots[p].Chest, own, 1.5f);
                    Zap(m.Robots[p].Chest, own, 1.2f);
                    break;
                case SimEventType.SuperFlash:
                {
                    Vector3 c = m.Robots[p].Chest; c.z = -0.5f;
                    Emit(stars, c, Vector2.zero, 1f, 9f, 0.5f, Hdr(Color.white, 3f), Fade(own), 0f, 0f, 0f, 2f);
                    Emit(glows, c, Vector2.zero, 6f, 1f, 0.6f, Hdr(own, 2f), Fade(own));
                    for (int i = 0; i < 3; i++) Zap(c, own, 2f);
                    m.Robots[p].Flash(Color.white, 1f);
                    break;
                }
                case SimEventType.Spawn:
                {
                    ActorState a = FindActor(sim, e.B);
                    Vector3 sp = a.Active ? MatchRunner.ToWorld(a.X, a.Y) : m.Robots[p].Chest;
                    ActorKind kind = sim.Data.Actors[e.A].Kind;
                    if (kind == ActorKind.Explosion) break;       // drawn when it goes off (see ActorViews)
                    Emit(glows, new Vector3(sp.x, sp.y, -0.3f), Vector2.zero, 1.4f, 0.3f, 0.15f, Hdr(own, 2.5f), Fade(own));
                    if (kind == ActorKind.Wave) { Dust(sp, 8, 1.3f); Shockwave(sp + new Vector3(0f, 0.1f, 0f), own, 0.9f); }
                    if (kind == ActorKind.Turret || kind == ActorKind.Mine || kind == ActorKind.Drone) Dust(sp, 4, 0.7f);
                    break;
                }
                case SimEventType.ActorGone:
                {
                    ActorDef d = sim.Data.Actors[e.A];
                    Vector3 pos = at.sqrMagnitude > 0.01f ? at : feet + new Vector3(0f, 1f, 0f);
                    if (e.Player == 1 && (d.Kind == ActorKind.Drone || d.Kind == ActorKind.Turret || d.Kind == ActorKind.Mine))
                        Explosion(pos, 0.6f, UiKit.Orange);
                    break;
                }
                case SimEventType.ActorBounce:
                case SimEventType.Clash:
                    Shockwave(at.sqrMagnitude > 0.01f ? at : feet + new Vector3(0f, 1f, 0f), Color.white, 0.7f);
                    break;
                case SimEventType.KO:
                    for (int q = 0; q < 2; q++)
                    {
                        if (e.Player != q && e.Player != 2) continue;
                        Vector3 c = m.Robots[q].Chest;
                        Explosion(c, 1.3f, m.PlayerColor(1 - q));
                        Zap(c, Color.white, 2f);
                        m.Robots[q].Flash(Color.white, 1f);
                    }
                    break;
                case SimEventType.Custom:
                {
                    string name = e.A >= 0 && e.A < sim.Data.EventNames.Count ? sim.Data.EventNames[e.A] : "";
                    Vector3 c = m.Robots[p].Chest;
                    if (name.Contains("steam") || name.Contains("vent"))
                    {
                        for (int i = 0; i < 14; i++)
                            Emit(puffs, c + new Vector3(R(-0.4f, 0.4f), R(-0.6f, 0.4f), -0.3f), new Vector2(R(-6f, 6f), R(-0.5f, 3f)), 0.4f, 1.6f,
                                R(0.4f, 0.8f), new Color(1f, 1f, 1f, 0.8f), new Color(1f, 1f, 1f, 0f), -1.5f, 2.5f, R(0f, 6f), R(-2f, 2f));
                    }
                    else if (name.Contains("emp")) { Shockwave(c, UiKit.Cyan, 2f); Zap(c, UiKit.Cyan, 2f); }
                    else if (name.Contains("grapple")) Swoosh(c + new Vector3(f.Facing * 1.2f, 0f, 0f), f.Facing, 3, own);
                    else if (name.Contains("slam") || name.Contains("quake") || name.Contains("stomp")) { Dust(feet + new Vector3(f.Facing * 0.8f, 0f, 0f), 10, 1.5f); Shockwave(feet + new Vector3(f.Facing * 0.8f, 0.1f, 0f), own, 1.2f); }
                    else Zap(c, own, 1f);
                    break;
                }
                case SimEventType.MoveStart:
                {
                    MoveDef mv = e.A >= 0 && e.A < sim.Data.Moves.Count ? sim.Data.Moves[e.A] : null;
                    if (mv == null) break;
                    if (mv.Anim == "emp") { Shockwave(m.Robots[p].Chest, UiKit.Cyan, 2.2f); Zap(m.Robots[p].Chest, UiKit.Cyan, 2f); }
                    else if (mv.Kind == MoveKind.Special) Emit(glows, new Vector3(feet.x, m.Robots[p].Height * 0.6f + feet.y, -0.3f), Vector2.zero, 0.6f, 2.2f, 0.25f, Hdr(own, 1.6f), Fade(own));
                    break;
                }
            }
        }

        static ActorState FindActor(GameSim sim, int id)
        {
            for (int i = 0; i < sim.S.A.Length; i++) if (sim.S.A[i].Active && sim.S.A[i].Id == id) return sim.S.A[i];
            return default(ActorState);
        }
    }
}
