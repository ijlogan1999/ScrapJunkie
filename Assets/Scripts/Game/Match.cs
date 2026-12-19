using System;
using System.Collections.Generic;
using UnityEngine;
using ScrapCircuit.Sim;
using SimEventType = ScrapCircuit.Sim.EventType;

namespace ScrapCircuit.Game
{
    public enum MatchMode { Training, Versus, VersusCpu, Arcade, Online }

    /// <summary>Supplies one player's input for each sim frame. Humans, CPU AI and replays all implement this.</summary>
    public interface IInputSource
    {
        InputFrame Poll(GameSim sim, int player);
    }

    public sealed class HumanInput : IInputSource
    {
        readonly PlayerControls controls;
        public HumanInput(PlayerControls c) { controls = c; }
        public InputFrame Poll(GameSim sim, int player) { return new InputFrame(controls.Bits); }
    }

    public sealed class NoInput : IInputSource
    {
        public InputFrame Poll(GameSim sim, int player) { return InputFrame.None; }
    }

    public sealed class MatchSetup
    {
        public int Robot0, Robot1;
        public int Stage;                    // 0 scrapyard, 1 neon arena
        public MatchMode Mode = MatchMode.Versus;
        public IInputSource Input0, Input1;  // null = human player 1 / human player 2
        public uint Seed;                    // 0 = from the clock
        public int RoundsToWin, RoundSeconds;   // 0 = defaults from tuning
        public string Title0, Title1;        // optional name overrides for the HUD
        public int[] Build0, Build1;         // cards a fighter starts with (arcade opponents); null = blank SCRAPPER
        public OnlineMatch Online;           // set for an online match: the link and which side is local
    }

    /// <summary>
    /// Runs one match: owns the GameSim, steps it at a fixed 60 Hz from real time (never passing deltaTime into
    /// the sim), and drives all views from the sim state and events.
    /// </summary>
    public sealed class MatchRunner
    {
        public const float Tick = 1f / 60f;

        public readonly GameApp App;
        public readonly MatchSetup Setup;
        public readonly GameSim Sim;
        public readonly GameObject World;
        public readonly RobotView[] Robots = new RobotView[2];
        public readonly CameraRig Camera;
        public readonly VfxSystem Vfx;
        public readonly ActorViews Actors;
        public readonly StageView Stage;
        public readonly Hud Hud;
        public readonly TrainingTools Training;
        public readonly IInputSource[] Inputs = new IInputSource[2];

        public bool Paused;
        /// <summary>Online matches run through this: local input in, rollback handled inside. Null offline.</summary>
        public readonly RollbackSession Net;
        /// <summary>Online only: send no buttons while a menu covers the match (the match itself never pauses).</summary>
        public bool InputBlocked;
        bool Frozen { get { return Paused && Net == null; } }
        /// <summary>Raised for every sim event, after the built-in views handled it.</summary>
        public event Action<SimEvent> OnEvent;
        public int LastInput0, LastInput1;

        float accumulator;
        Phase lastPhase = Phase.Intro;

        public MatchRunner(GameApp app, MatchSetup setup, RectTransform uiRoot)
        {
            App = app; Setup = setup;
            GameData data = app.Data;
            var cfg = new MatchConfig
            {
                Robot0 = Mathf.Clamp(setup.Robot0, 0, data.Robots.Count - 1),
                Robot1 = Mathf.Clamp(setup.Robot1, 0, data.Robots.Count - 1),
                Seed = setup.Seed != 0 ? setup.Seed : (uint)(DateTime.Now.Ticks & 0x7fffffff) | 1u,
                Training = setup.Mode == MatchMode.Training,
                RoundsToWin = setup.RoundsToWin,
                RoundSeconds = setup.RoundSeconds,
                Build0 = setup.Build0,
                Build1 = setup.Build1
            };
            Sim = new GameSim(data, cfg);
            if (setup.Online != null)
                Net = new RollbackSession(Sim, setup.Online.Local, setup.Online.Link) { InputDelay = setup.Online.InputDelay, MatchId = setup.Online.MatchId };
            Inputs[0] = setup.Input0 ?? new HumanInput(app.Input.Players[0]);
            Inputs[1] = setup.Input1 ?? new HumanInput(app.Input.Players[1]);

            Mats.BeginScope();
            World = new GameObject("MatchWorld");
            Stage = StageBuilder.Build(setup.Stage, World.transform, app.MainCamera);
            // Each view assembles itself from the fighter's parts on its first Sync (see RobotView.SetBuild).
            Robots[0] = new RobotView(World.transform, data.Robots[cfg.Robot0].Id, false, "P1 " + data.Robots[cfg.Robot0].Name);
            Robots[1] = new RobotView(World.transform, data.Robots[cfg.Robot1].Id, true, "P2 " + data.Robots[cfg.Robot1].Name);
            Vfx = new VfxSystem(World.transform);
            Actors = new ActorViews(World.transform, this);
            Camera = new CameraRig(app.MainCamera, Sim.T.StageHalf / 1000f);
            Camera.ShakeEnabled = app.Settings.ScreenShake;
            Hud = new Hud(this, uiRoot);
            Training = new TrainingTools(this, uiRoot);
            app.Audio.SetAmbience(setup.Stage == 1 ? "amb_arena" : "amb_scrapyard");
            Camera.Snap(Sim, Robots);
            SyncViews(0f);
        }

        public void Dispose()
        {
            App.Audio.SetAmbience(null);
            Camera.Release();
            for (int p = 0; p < 2; p++) if (Robots[p] != null) Robots[p].Destroy();
            UnityEngine.Object.Destroy(World);
            Mats.EndScope();
        }

        /// <summary>Advances the simulation by real time and updates every view. Call once per rendered frame.</summary>
        public void Update(float dt)
        {
            if (!Frozen)
            {
                accumulator += Mathf.Min(dt, 0.1f);
                int steps = 0;
                while (accumulator >= Tick && steps < 4)
                {
                    accumulator -= Tick;
                    steps++;
                    StepOnce();
                }
                if (steps == 4) accumulator = 0f;
            }
            Training.Update(dt);
            SyncViews(Frozen ? 0f : dt);
        }

        /// <summary>Advance exactly one sim frame (also used by training frame-step).</summary>
        public void StepOnce()
        {
            if (Net != null)
            {
                // The local player always uses the player 1 controls, whichever side they fight on.
                int bits = InputBlocked ? 0 : App.Input.Players[0].Bits;
                if (Net.Local == 0) LastInput0 = bits; else LastInput1 = bits;
                bool stepped = Net.Tick(bits);
                List<SimEvent> shown = Net.Presented;
                for (int i = 0; i < shown.Count; i++) Dispatch(shown[i]);
                if (stepped) { Footsteps(); lastPhase = Sim.S.M.Phase; }
                return;
            }
            InputFrame i0 = Inputs[0].Poll(Sim, 0);
            InputFrame i1 = Inputs[1].Poll(Sim, 1);
            LastInput0 = i0.Bits; LastInput1 = i1.Bits;
            Sim.Step(i0, i1);
            Training.AfterStep();
            var events = Sim.Events;
            for (int i = 0; i < events.Count; i++) Dispatch(events[i]);
            Footsteps();
            lastPhase = Sim.S.M.Phase;
        }

        void Dispatch(SimEvent e)
        {
            Vfx.HandleEvent(this, e);
            App.Audio.HandleEvent(Sim, e);
            Camera.HandleEvent(this, e);
            Hud.HandleEvent(e);
            Stage.HandleEvent(e);
            Actors.HandleEvent(e);
            Training.HandleEvent(e);
            if (OnEvent != null) OnEvent(e);
        }

        void Footsteps()
        {
            if (Sim.S.M.Phase != Phase.Fight) return;
            for (int p = 0; p < 2; p++)
            {
                FighterState f = Sim.S.F[p];
                if (f.State == FState.Idle && f.Vx != 0 && !f.Crouching && f.Y == 0 && (Sim.S.M.Frame + p * 7) % 14 == 0)
                    App.Audio.PlayVar("footstep", 0.3f);
            }
        }

        void SyncViews(float dt)
        {
            for (int p = 0; p < 2; p++) Robots[p].Sync(Sim, p, dt);
            Actors.Sync(dt);
            Vfx.Update(dt);
            Stage.Update(dt);
            Camera.Update(Sim, Robots, dt);
            Hud.Update(dt);
        }

        public Color PlayerColor(int p) { return Robots[p].Palette[2]; }
        public static Vector3 ToWorld(int x, int y, float z = 0f) { return new Vector3(x / 1000f, y / 1000f, z); }
    }

    /// <summary>
    /// Side-view fight camera: frames both fighters, zooms with their distance, stays inside the stage, shakes on
    /// impacts, and swings in for super cinematics while the sim is in its super freeze.
    /// </summary>
    public sealed class CameraRig
    {
        public readonly Camera Cam;
        public bool ShakeEnabled = true;
        readonly float stageHalf;
        Vector3 focus = new Vector3(0f, 1.4f, 0f);
        float dist = 9f;
        float shake, roll;
        float cineBlend, cineTime; int cinePlayer = -1, cineStyle;
        float koZoom;
        const float HalfWidthPerDist = 0.47f;      // tan(horizontal half FOV) at 16:9 with 30 degrees vertical

        public CameraRig(Camera cam, float stageHalfMetres)
        {
            Cam = cam; stageHalf = stageHalfMetres;
            cam.fieldOfView = 30f;
        }

        public void Release() { Cam.transform.rotation = Quaternion.identity; }

        public void Shake(float amount) { if (ShakeEnabled) shake = Mathf.Max(shake, amount); }

        /// <summary>Starts a super cinematic: the camera swings to a low close-up of the player for the given time.
        /// style 0 = low hero angle, 1 = over-the-shoulder, 2 = top-down slam.</summary>
        public void PlayCinematic(int player, int style, float seconds)
        {
            cinePlayer = player; cineStyle = style; cineTime = seconds;
        }

        public bool InCinematic { get { return cineTime > 0f; } }

        public void HandleEvent(MatchRunner m, SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.Hit: Shake(0.04f + 0.05f * e.A); break;
                case SimEventType.Block: Shake(0.015f + 0.015f * e.A); break;
                case SimEventType.ThrowHit: Shake(0.22f); break;
                case SimEventType.WallSplat: Shake(0.25f); break;
                case SimEventType.Knockdown: Shake(0.08f); break;
                case SimEventType.ActorHit: Shake(0.06f); break;
                case SimEventType.KO: Shake(0.4f); koZoom = 1f; break;
                case SimEventType.RoundStart: koZoom = 0f; break;
                case SimEventType.SuperFlash:
                    PlayCinematic(e.Player, m.Sim.S.F[e.Player].Robot % 3, Mathf.Max(0.3f, m.Sim.S.M.SuperFreeze / 60f));
                    break;
            }
        }

        void Desired(GameSim sim, out Vector3 f, out float d)
        {
            FighterState a = sim.S.F[0], b = sim.S.F[1];
            float ax = a.X / 1000f, bx = b.X / 1000f;
            float sep = Mathf.Abs(ax - bx);
            float top = Mathf.Max(a.Y, b.Y) / 1000f;
            d = Mathf.Clamp((sep * 0.5f + 1.9f) / HalfWidthPerDist, 8.6f, 15.5f);
            if (sim.S.M.Phase == Phase.KO) d = Mathf.Lerp(d, 7.6f, koZoom * 0.6f);
            float half = d * HalfWidthPerDist * Mathf.Min(1f, Cam.aspect / 1.7778f);
            float limit = Mathf.Max(0f, stageHalf + 0.9f - half);
            float x = Mathf.Clamp((ax + bx) * 0.5f, -limit, limit);
            float y = 1.35f + Mathf.Max(0f, top - 1.2f) * 0.45f + (d - 8.6f) * 0.06f;
            f = new Vector3(x, y, 0f);
        }

        public void Snap(GameSim sim, RobotView[] robots)
        {
            Desired(sim, out focus, out dist);
            Apply(0f, robots);
        }

        public void Update(GameSim sim, RobotView[] robots, float dt)
        {
            Vector3 f; float d;
            Desired(sim, out f, out d);
            float k = 1f - Mathf.Exp(-dt * 7f);
            focus = Vector3.Lerp(focus, f, k);
            dist = Mathf.Lerp(dist, d, 1f - Mathf.Exp(-dt * 4f));
            if (cineTime > 0f) { cineTime -= dt; cineBlend = Mathf.MoveTowards(cineBlend, 1f, dt * 9f); }
            else cineBlend = Mathf.MoveTowards(cineBlend, 0f, dt * 5f);
            koZoom = Mathf.MoveTowards(koZoom, 0f, dt * 0.35f);
            Apply(dt, robots);
        }

        void Apply(float dt, RobotView[] robots)
        {
            Vector3 pos = focus + new Vector3(0f, 0.35f, -dist);
            Vector3 look = focus;
            float targetRoll = 0f;
            if (cineBlend > 0f && cinePlayer >= 0 && cinePlayer < robots.Length && robots[cinePlayer] != null)
            {
                RobotView r = robots[cinePlayer];
                float side = r.FacingNode.localEulerAngles.y < 180f ? 1f : -1f;    // +1 when facing right
                Vector3 chest = r.Chest;
                Vector3 cpos, clook = chest;
                if (cineStyle == 1) { cpos = chest + new Vector3(-side * 1.6f, 0.5f, -3.2f); clook = chest + new Vector3(side * 1.5f, -0.1f, 0f); targetRoll = -side * 6f; }
                else if (cineStyle == 2) { cpos = chest + new Vector3(side * 0.8f, 2.4f, -3.6f); targetRoll = side * 5f; }
                else { cpos = chest + new Vector3(side * 2.3f, -0.75f, -3.4f); targetRoll = side * 9f; }
                float e = cineBlend * cineBlend * (3f - 2f * cineBlend);
                pos = Vector3.Lerp(pos, cpos, e);
                look = Vector3.Lerp(look, clook, e);
                targetRoll *= e;
            }
            roll = Mathf.Lerp(roll, targetRoll, dt <= 0f ? 1f : 1f - Mathf.Exp(-dt * 10f));
            if (shake > 0.0005f)
            {
                float t = Time.unscaledTime * 55f;
                pos += new Vector3(Mathf.Sin(t * 1.3f) + Mathf.Sin(t * 2.9f), Mathf.Cos(t * 1.7f) + Mathf.Sin(t * 3.7f), 0f) * shake * 0.5f;
                shake = Mathf.MoveTowards(shake, 0f, dt * (0.6f + shake * 4f));
            }
            Cam.transform.position = pos;
            Cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
        }

        public Vector2 WorldToCanvas(Vector3 world)
        {
            Vector3 sp = Cam.WorldToScreenPoint(world);
            float scale = 1080f / Mathf.Max(1, Screen.height);
            // CanvasScaler matches width/height 50/50; convert using the blended scale factor.
            float sw = Screen.width / 1920f, sh = Screen.height / 1080f;
            float factor = Mathf.Pow(sw, 0.5f) * Mathf.Pow(sh, 0.5f);
            scale = factor > 0f ? 1f / factor : scale;
            return new Vector2(sp.x * scale, sp.y * scale);
        }
    }

    /// <summary>Views for the sim's actors: projectiles, beams, mines, drones, turrets, shockwaves, explosions.</summary>
    public sealed class ActorViews
    {
        sealed class View
        {
            public GameObject Go;
            public int Def, Owner;
            public Transform Spin, Glow;
            public Material GlowMat;
            public bool Seen;
            public float Age;
        }

        readonly Transform root;
        readonly MatchRunner match;
        readonly Dictionary<int, View> views = new Dictionary<int, View>();
        readonly List<int> dead = new List<int>();

        public ActorViews(Transform parent, MatchRunner m)
        {
            match = m;
            root = new GameObject("Actors").transform;
            root.SetParent(parent, false);
        }

        public void HandleEvent(SimEvent e) { }

        public void Sync(float dt)
        {
            GameSim sim = match.Sim;
            foreach (var kv in views) kv.Value.Seen = false;
            for (int i = 0; i < sim.S.A.Length; i++)
            {
                ActorState a = sim.S.A[i];
                if (!a.Active) continue;
                View v;
                if (!views.TryGetValue(a.Id, out v) || v.Def != a.Def)
                {
                    if (v != null) UnityEngine.Object.Destroy(v.Go);
                    v = Create(sim, a);
                    views[a.Id] = v;
                }
                v.Seen = true;
                v.Age += dt;
                UpdateView(sim, v, a, dt);
            }
            dead.Clear();
            foreach (var kv in views) if (!kv.Value.Seen) dead.Add(kv.Key);
            for (int i = 0; i < dead.Count; i++)
            {
                UnityEngine.Object.Destroy(views[dead[i]].Go);
                views.Remove(dead[i]);
            }
        }

        View Create(GameSim sim, ActorState a)
        {
            ActorDef d = sim.Data.Actors[a.Def];
            var v = new View { Def = a.Def, Owner = a.Owner };
            v.Go = new GameObject("Actor_" + d.Id);
            v.Go.transform.SetParent(root, false);
            Color col = match.PlayerColor(Mathf.Clamp(a.Owner, 0, 1));
            string vis = (d.Visual ?? d.Id ?? "").ToLowerInvariant();
            switch (d.Kind)
            {
                case ActorKind.Turret:
                    Model(v, "Att_Turret", 1f, PrimitiveType.Cylinder, col);
                    v.Spin = MeshUtil.FindDeep(v.Go.transform, "Turret_Head");
                    break;
                case ActorKind.Drone:
                    Model(v, "HiveDrone", 1f, PrimitiveType.Sphere, col);
                    break;
                case ActorKind.Mine:
                    Model(v, "Fx_Mine", 1f, PrimitiveType.Cylinder, col);
                    Halo(v, col, 0.5f, ProcTex.SoftCircle);
                    break;
                case ActorKind.Beam:
                {
                    float len = d.BoxW / 1000f, h = Mathf.Max(0.2f, d.BoxH / 1000f);
                    v.GlowMat = Mats.NewSprite(ProcTex.Streak, true, 3050);
                    GameObject outer = MeshUtil.QuadObject("Beam", v.Go.transform, 1f, 1f, Color.white, Color.white, v.GlowMat);
                    outer.transform.localScale = new Vector3(len * 1.1f, h * 2.2f, 1f);
                    outer.transform.localPosition = new Vector3(d.BoxX / 1000f + len * 0.5f, -h * 1.1f + (d.BoxY + d.BoxH * 0.5f) / 1000f, 0f);
                    v.Glow = outer.transform;
                    Material coreMat = Mats.NewSprite(ProcTex.White, true, 3051);
                    coreMat.SetColor(Mats.ColorId, new Color(2f, 2f, 2f, 1f));
                    GameObject core = MeshUtil.QuadObject("Core", v.Go.transform, 1f, 1f, Color.white, Color.white, coreMat);
                    core.transform.localScale = new Vector3(len, h * 0.35f, 1f);
                    core.transform.localPosition = new Vector3(d.BoxX / 1000f + len * 0.5f, (d.BoxY + d.BoxH * 0.5f) / 1000f - h * 0.175f, -0.01f);
                    break;
                }
                case ActorKind.Wave:
                    Halo(v, col, 1.4f, ProcTex.Streak).localPosition = new Vector3(0f, 0.25f, 0f);
                    Halo(v, Color.white, 0.7f, ProcTex.Star).localPosition = new Vector3(0f, 0.2f, 0f);
                    break;
                case ActorKind.Echo:
                    Halo(v, col, 2.2f, ProcTex.Ring).localPosition = new Vector3(0f, 1f, 0f);
                    break;
                case ActorKind.Explosion:
                    Halo(v, new Color(1f, 0.6f, 0.15f), 1f, ProcTex.BigBurst).localPosition = new Vector3(0f, 1f, 0f);
                    break;
                default:
                {
                    float size = Mathf.Max(0.18f, Mathf.Min(d.BoxW, d.BoxH) / 1000f * 0.8f);
                    GameObject ball = MeshUtil.Primitive(PrimitiveType.Sphere, "Ball", v.Go.transform, Vector3.zero, Vector3.one * size, Mats.NewToon(col, 3.5f, 0.012f));
                    v.Spin = ball.transform;
                    Halo(v, col, size * 3.2f, vis.Contains("fire") ? ProcTex.Star : ProcTex.SoftCircle);
                    break;
                }
            }
            return v;
        }

        void Model(View v, string model, float scale, PrimitiveType fallback, Color col)
        {
            GameObject prefab = Resources.Load<GameObject>("Models/" + model);
            GameObject go;
            if (prefab != null)
            {
                go = UnityEngine.Object.Instantiate(prefab, v.Go.transform, false);
                Mats.Toonify(go, null, 0.015f, true);
            }
            else go = MeshUtil.Primitive(fallback, model, v.Go.transform, new Vector3(0f, 0.2f, 0f), Vector3.one * 0.4f, Mats.SharedToon(col, 0.5f));
            go.transform.localScale *= scale;
        }

        Transform Halo(View v, Color col, float size, Texture2D tex)
        {
            v.GlowMat = Mats.NewSprite(tex, true, 3050);
            col.a = 0.9f;
            v.GlowMat.SetColor(Mats.ColorId, col * 1.6f);
            GameObject q = MeshUtil.QuadObject("Glow", v.Go.transform, 1f, 1f, Color.white, Color.white, v.GlowMat);
            q.transform.localScale = Vector3.one * size;
            // QuadObject pivots at the bottom center; wrap so the glow is centered.
            var holder = new GameObject("GlowPivot").transform;
            holder.SetParent(v.Go.transform, false);
            q.transform.SetParent(holder, false);
            q.transform.localPosition = new Vector3(0f, -size * 0.5f, 0f);
            v.Glow = holder;
            return holder;
        }

        void UpdateView(GameSim sim, View v, ActorState a, float dt)
        {
            ActorDef d = sim.Data.Actors[a.Def];
            Transform t = v.Go.transform;
            t.position = new Vector3(a.X / 1000f, a.Y / 1000f, 0f);
            Color col = match.PlayerColor(Mathf.Clamp(a.Owner, 0, 1));
            float time = v.Age;
            switch (d.Kind)
            {
                case ActorKind.Turret:
                    if (v.Spin != null) v.Spin.localRotation = Quaternion.Euler(0f, a.Facing >= 0 ? 90f : -90f, 0f);
                    break;
                case ActorKind.Drone:
                {
                    t.position += new Vector3(0f, Mathf.Sin(time * 5f) * 0.06f, 0f);
                    t.rotation = Quaternion.Euler(a.Mode == GameSim.DroneAttack ? 35f : 8f, a.Facing >= 0 ? 90f : -90f, 0f);
                    Transform wl = MeshUtil.FindDeep(t, "Wing_L"), wr = MeshUtil.FindDeep(t, "Wing_R");
                    if (wl != null) wl.localRotation = Quaternion.Euler(0f, time * 1800f, 0f);
                    if (wr != null) wr.localRotation = Quaternion.Euler(0f, -time * 1800f, 0f);
                    if ((sim.S.M.Frame & 3) == 0 && a.Mode != GameSim.DroneHover)
                        match.Vfx.Trail(t.position, col, 0.12f);
                    break;
                }
                case ActorKind.Mine:
                {
                    float rate = a.Mode == GameSim.MineFuse ? 30f : a.Mode == GameSim.MineArmed ? 5f : 0f;
                    float blink = rate > 0f ? Mathf.Max(0f, Mathf.Sin(time * rate)) : 0.15f;
                    if (v.GlowMat != null) v.GlowMat.SetColor(Mats.ColorId, new Color(1f, 0.2f, 0.2f, 1f) * (0.4f + blink * 2f));
                    if (v.Glow != null) v.Glow.localPosition = new Vector3(0f, 0.2f, -0.2f);
                    break;
                }
                case ActorKind.Beam:
                {
                    t.localScale = new Vector3(a.Facing >= 0 ? 1f : -1f, 1f, 1f);
                    float flick = 0.85f + 0.3f * Mathf.Sin(time * 70f);
                    if (v.GlowMat != null) v.GlowMat.SetColor(Mats.ColorId, col * 2.2f * flick);
                    if (v.Glow != null) { Vector3 s = v.Glow.localScale; v.Glow.localScale = new Vector3(s.x, (d.BoxH / 1000f) * 2.2f * flick, 1f); }
                    if ((sim.S.M.Frame & 1) == 0)
                        match.Vfx.Trail(t.position + new Vector3(a.Facing * UnityEngine.Random.Range(0.5f, d.BoxW / 1000f), UnityEngine.Random.Range(-0.3f, 0.3f), 0f), col, 0.18f);
                    break;
                }
                case ActorKind.Wave:
                    t.localScale = new Vector3(a.Facing >= 0 ? 1f : -1f, 0.9f + 0.25f * Mathf.Sin(time * 40f), 1f);
                    if ((sim.S.M.Frame & 1) == 0) match.Vfx.Dust(t.position, 1, 0.5f);
                    break;
                case ActorKind.Echo:
                {
                    float k = Mathf.Clamp01(a.Age / (float)Mathf.Max(1, d.Startup));
                    if (v.Glow != null) v.Glow.localScale = Vector3.one * Mathf.Lerp(1.8f, 0.5f, k);
                    if (v.GlowMat != null) v.GlowMat.SetColor(Mats.ColorId, col * (0.6f + 1.8f * k));
                    break;
                }
                case ActorKind.Explosion:
                {
                    float k = Mathf.Clamp01((a.Age - d.Startup) / (float)Mathf.Max(1, d.Active + 6));
                    float size = a.Age < d.Startup ? 0.3f + 0.2f * Mathf.Sin(time * 50f) : Mathf.Lerp(0.6f, d.BoxW / 1000f * 1.1f, Mathf.Sqrt(k));
                    if (v.Glow != null) v.Glow.localScale = Vector3.one * size;
                    if (v.GlowMat != null) v.GlowMat.SetColor(Mats.ColorId, new Color(1f, 0.65f, 0.2f, 1f) * (a.Age < d.Startup ? 1f : 2.5f * (1f - k)));
                    break;
                }
                default:
                    if (v.Spin != null) v.Spin.Rotate(0f, 0f, -720f * dt * (a.Facing >= 0 ? 1f : -1f));
                    if (v.Glow != null)
                    {
                        float pulse = 1f + 0.18f * Mathf.Sin(time * 30f);
                        v.Glow.localScale = Vector3.one * pulse;
                        v.Glow.localRotation = Quaternion.Euler(0f, 0f, time * 240f);
                    }
                    if ((sim.S.M.Frame & 1) == 0) match.Vfx.Trail(t.position, col, 0.16f);
                    break;
            }
        }
    }
}
