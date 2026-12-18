using System.Collections.Generic;
using UnityEngine;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Game
{
    /// <summary>
    /// Presentation of one robot: model (FBX or primitive placeholder), toon materials, procedural animation
    /// driven by the sim state, upgrade attachments, hit flash and afterimages. Reads sim state, never writes it.
    /// </summary>
    public sealed class RobotView
    {
        public readonly GameObject Root;          // world position (feet), no rotation
        public readonly Transform FacingNode;     // yaw for facing
        public readonly Transform PoseNode;       // whole-body pose offsets, squash and stretch
        public GameObject Model { get; private set; }
        /// <summary>The robot look currently shown. Changes when the fighter's path changes.</summary>
        public string RobotId { get; private set; }
        public float Height { get; private set; }
        public Color[] Palette { get; private set; }
        public bool AltPalette { get; private set; }
        public bool UsingPlaceholder { get; private set; }

        static readonly string[] JointNames =
        {
            "Hips", "Torso", "Head", "Shoulder_L", "Shoulder_R", "UpperArm_L", "UpperArm_R", "Forearm_L", "Forearm_R",
            "Hand_L", "Hand_R", "Thigh_L", "Thigh_R", "Shin_L", "Shin_R", "Foot_L", "Foot_R"
        };

        readonly Transform[] joints = new Transform[(int)J.Count];
        readonly Quaternion[] rest = new Quaternion[(int)J.Count];
        Pose stance;
        readonly Pose target = new Pose(), shown = new Pose(), from = new Pose();
        List<Material> materials = new List<Material>();
        float restAnkle, heightScale;
        Clip clip;
        float blend = 1f, blendFrames = 3f;
        float flashAmount; Color flashColor = Color.white;
        uint shownUpgrades; int shownBuild = -1;
        readonly List<GameObject> attachments = new List<GameObject>();
        readonly List<Color> emissiveColors = new List<Color>();   // parallel to materials
        float time;
        public float TurnToCamera = 22f;

        public RobotView(Transform parent, string robotId, bool altPalette, string name)
        {
            Root = new GameObject(name);
            Root.transform.SetParent(parent, false);
            FacingNode = new GameObject("Facing").transform;
            FacingNode.SetParent(Root.transform, false);
            PoseNode = new GameObject("Pose").transform;
            PoseNode.SetParent(FacingNode, false);
            target.CopyFrom(AnimLibrary.Base(AnimLibrary.STAND));
            shown.CopyFrom(target);
            SetFacing(1);
            SetLook(robotId, altPalette);
        }

        /// <summary>Shows one whole robot look (menus, previews).</summary>
        public void SetLook(string robotId, bool altPalette)
        {
            SetBuild(new[] { robotId, robotId, robotId, robotId }, robotId, altPalette, altPalette);
        }

        static int BodyOfJoint(int j)
        {
            if (j <= (int)J.Torso) return BodySlot.Chest;
            if (j == (int)J.Head) return BodySlot.Head;
            return j <= (int)J.HaR ? BodySlot.Arms : BodySlot.Legs;
        }

        static bool IsJointName(string name)
        {
            for (int i = 0; i < JointNames.Length; i++) if (JointNames[i] == name) return true;
            return false;
        }

        string buildKey; int syncedParts;
        readonly string[] partLooks = new string[BodySlot.Count];

        /// <summary>
        /// Assembles the robot from body parts: looks[BodySlot] names the robot model each part comes from
        /// ("scrap" = stock bare metal, otherwise a path's kit). The chest model supplies the skeleton; heads,
        /// arms and legs from other models are grafted onto it joint by joint. All models share the contract
        /// hierarchy (docs/ART_CONTRACT.md), which is what makes mixing possible. Called again mid-match
        /// whenever a fighter installs a part. colorLook picks the player color and stance.
        /// </summary>
        public void SetBuild(string[] looks, string colorLook, bool altStock, bool altParts)
        {
            string key = looks[0] + "/" + looks[1] + "/" + looks[2] + "/" + looks[3] + "/" + colorLook + (altStock ? "/s" : "") + (altParts ? "/p" : "");
            if (Model != null && key == buildKey) return;
            buildKey = key;
            for (int i = 0; i < attachments.Count; i++) Object.Destroy(attachments[i]);
            attachments.Clear();
            for (int i = 0; i < materials.Count; i++) Object.Destroy(materials[i]);
            materials = new List<Material>();
            emissiveColors.Clear();
            if (Model != null) { Model.SetActive(false); Object.Destroy(Model); }
            shownUpgrades = 0; shownBuild = -1;

            RobotId = colorLook; AltPalette = altParts;
            Palette = RobotLook.Palette(colorLook, colorLook == RobotLook.BaseId ? altStock : altParts);
            PoseNode.localPosition = Vector3.zero; PoseNode.localRotation = Quaternion.identity; PoseNode.localScale = Vector3.one;

            UsingPlaceholder = false;
            string chest = looks[BodySlot.Chest];
            Model = LoadPart(chest, altStock, altParts);
            Model.name = "Model";
            // Graft the other body slots from their own models.
            for (int body = 0; body < BodySlot.Count; body++)
            {
                if (body == BodySlot.Chest || looks[body] == chest) continue;
                bool done = false;
                for (int prev = 0; prev < body; prev++) if (prev != BodySlot.Chest && looks[prev] == looks[body]) done = true;
                if (done) continue;      // that donor was already grafted for an earlier slot
                GameObject donor = LoadPart(looks[body], altStock, altParts);
                for (int j = 0; j < JointNames.Length; j++)
                {
                    int slot = BodyOfJoint(j);
                    if (slot == BodySlot.Chest || looks[slot] != looks[body]) continue;
                    Transform to = MeshUtil.FindDeep(Model.transform, JointNames[j]);
                    Transform from = MeshUtil.FindDeep(donor.transform, JointNames[j]);
                    if (to == null || from == null) continue;
                    bool interior = to.parent != null && IsJointName(to.parent.name) && BodyOfJoint(System.Array.IndexOf(JointNames, to.parent.name)) == slot;
                    Graft(to, from, interior);
                }
                donor.SetActive(false);
                Object.Destroy(donor);
            }

            for (int i = 0; i < joints.Length; i++)
            {
                joints[i] = MeshUtil.FindDeep(Model.transform, JointNames[i]);
                rest[i] = joints[i] != null ? joints[i].localRotation : Quaternion.identity;
            }
            // Mixed legs and hips can leave the feet above or below the floor: stand the robot on it.
            float low = LowestPoint();
            Model.transform.localPosition -= new Vector3(0f, low, 0f);
            // Every build shares one set of hurtboxes, so pull very tall and very short builds toward a common height.
            float measured = MeasureHeight();
            float wanted = 2f + (measured - 2f) * 0.45f;
            float k = wanted / measured;
            Model.transform.localScale = Model.transform.localScale * k;
            Model.transform.localPosition = Model.transform.localPosition * k;
            Height = wanted;
            heightScale = Height / 2f;
            Transform foot = joints[(int)J.FtL];
            restAnkle = foot != null ? foot.position.y - Root.transform.position.y : 0.1f;
            stance = AnimLibrary.RobotStance(looks[BodySlot.Chest]);
            ApplyPose(true, 0f);
        }

        /// <summary>Instantiates one robot model under the pose node with its toon materials (tracked for cleanup).</summary>
        GameObject LoadPart(string look, bool altStock, bool altParts)
        {
            GameObject go;
            bool placeholder = false;
            GameObject prefab = Resources.Load<GameObject>("Models/" + RobotLook.ModelName(look));
            if (prefab != null) go = Object.Instantiate(prefab, PoseNode, false);
            else
            {
                placeholder = true; UsingPlaceholder = true;
                go = PlaceholderRig.Build(RobotLook.IndexOf(look));
                go.transform.SetParent(PoseNode, false);
            }
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            // Stock parts are bare metal (grey for player 1, rust for player 2). Path parts keep the artist's
            // colors unless both fighters are on the same path, when player 2 gets the alternate palette.
            bool stock = look == RobotLook.BaseId;
            bool alt = stock ? altStock : altParts;
            Color[] palette = stock || alt || placeholder ? RobotLook.Palette(look, alt) : null;
            List<Material> made = Mats.Toonify(go, palette, 0.022f, false);
            for (int i = 0; i < made.Count; i++)
            {
                materials.Add(made[i]);
                emissiveColors.Add(made[i].name == "Emissive" ? Mats.ReadColor(made[i], RobotLook.Palette(look, alt)[2]) : Color.black);
            }
            return go;
        }

        /// <summary>Makes joint 'to' look like joint 'from': its mesh, materials, decorations and sockets.</summary>
        static void Graft(Transform to, Transform from, bool interior)
        {
            MeshFilter mfFrom = from.GetComponent<MeshFilter>(), mfTo = to.GetComponent<MeshFilter>();
            MeshRenderer mrFrom = from.GetComponent<MeshRenderer>(), mrTo = to.GetComponent<MeshRenderer>();
            if (mfFrom != null && mrFrom != null)
            {
                if (mfTo == null) mfTo = to.gameObject.AddComponent<MeshFilter>();
                if (mrTo == null) mrTo = to.gameObject.AddComponent<MeshRenderer>();
                mfTo.sharedMesh = mfFrom.sharedMesh;
                mrTo.sharedMaterials = mrFrom.sharedMaterials;
                mrTo.enabled = true;
                mrTo.shadowCastingMode = mrFrom.shadowCastingMode;
                mrTo.receiveShadows = mrFrom.receiveShadows;
            }
            else if (mrTo != null) mrTo.enabled = false;

            // Decorations and sockets (every child that is not a joint) travel with the part.
            var drop = new List<Transform>();
            for (int i = 0; i < to.childCount; i++) if (!IsJointName(to.GetChild(i).name)) drop.Add(to.GetChild(i));
            for (int i = 0; i < drop.Count; i++) { drop[i].gameObject.SetActive(false); drop[i].SetParent(null, false); Object.Destroy(drop[i].gameObject); }
            var take = new List<Transform>();
            for (int i = 0; i < from.childCount; i++) if (!IsJointName(from.GetChild(i).name)) take.Add(from.GetChild(i));
            for (int i = 0; i < take.Count; i++) take[i].SetParent(to, false);

            to.localRotation = from.localRotation;
            to.localScale = from.localScale;
            // Inside a part the donor's proportions apply; where a part meets another the host decides the mount point.
            if (interior) to.localPosition = from.localPosition;
        }

        float LowestPoint()
        {
            var rends = Model.GetComponentsInChildren<Renderer>();
            float low = float.MaxValue;
            for (int i = 0; i < rends.Length; i++) if (rends[i].enabled) low = Mathf.Min(low, rends[i].bounds.min.y - Root.transform.position.y);
            return low < 1000f ? low : 0f;
        }

        float MeasureHeight()
        {
            var rends = Model.GetComponentsInChildren<Renderer>();
            float top = 0f;
            for (int i = 0; i < rends.Length; i++) if (rends[i].enabled) top = Mathf.Max(top, rends[i].bounds.max.y - Root.transform.position.y);
            return top > 0.5f ? top : 2f;
        }

        public Transform Joint(J j) { return joints[(int)j]; }
        public Transform Find(string name) { return MeshUtil.FindDeep(Model.transform, name); }
        public Vector3 Position { get { return Root.transform.position; } }
        public Vector3 Chest { get { return Root.transform.position + new Vector3(0f, Height * 0.6f, 0f); } }

        public void Destroy()
        {
            for (int i = 0; i < materials.Count; i++) Object.Destroy(materials[i]);
            Object.Destroy(Root);
        }

        public void SetFacing(int facing)
        {
            float yaw = facing >= 0 ? 90f + TurnToCamera : -90f - TurnToCamera;
            FacingNode.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        public void Flash(Color color, float amount)
        {
            flashColor = color;
            flashAmount = Mathf.Max(flashAmount, amount);
        }

        // ------------------------------------------------------------ sim-driven update

        /// <summary>Call once per rendered frame after the sim stepped.</summary>
        public void Sync(GameSim sim, int p, float dt)
        {
            FighterState f = sim.S.F[p];
            RobotDef def = sim.Data.Robots[f.Robot];
            time += dt;

            // A part was installed (or changed in training): reassemble the robot from its parts.
            int parts = f.PartHead + f.PartArms * 211 + f.PartChest * 44521 + f.PartLegs * 9393931 + f.PathP1 * 7 + sim.S.F[0].PathP1 * 13 + f.Robot * 31 + 1;
            if (parts != syncedParts)
            {
                bool first = syncedParts == 0;
                syncedParts = parts;
                RobotLook.PartLooks(sim, p, partLooks);
                string keyBefore = buildKey;
                SetBuild(partLooks, RobotLook.LookFor(sim, p), p == 1, p == 1 && f.Path >= 0 && f.Path == sim.S.F[0].Path);
                if (!first && buildKey != keyBefore) Flash(Color.white, 1f);
            }

            float shake = 0f;
            bool reeling = f.State == FState.HitStun || f.State == FState.AirHit || f.State == FState.BlockStun;
            if (f.Hitstop > 0 && reeling) shake = ((sim.S.M.Frame & 1) == 0 ? 0.035f : -0.035f);
            Root.transform.position = new Vector3(f.X / 1000f + shake, f.Y / 1000f, p == 0 ? -0.18f : 0.18f);
            SetFacing(f.Facing);

            float t;
            Clip next = Choose(sim, p, ref f, def, out t, out float fade);
            if (next != clip)
            {
                clip = next;
                from.CopyFrom(shown);
                blend = fade <= 0f ? 1f : 0f;
                blendFrames = Mathf.Max(fade, 0.01f);
            }
            if (clip != null) clip.Evaluate(t, target);
            if (blend < 1f)
            {
                blend = Mathf.Min(1f, blend + dt * 60f / blendFrames);
                Pose.Lerp(from, target, blend, shown);
            }
            else shown.CopyFrom(target);

            bool airborne = f.Y > 0;
            ApplyPose(!airborne, dt);
            UpdateLook(sim, ref f, dt);
        }

        Clip Choose(GameSim sim, int p, ref FighterState f, RobotDef def, out float t, out float fade)
        {
            Tuning T = sim.T;
            int frame = sim.S.M.Frame;
            fade = 3f;
            t = f.StateFrame;
            Phase phase = sim.S.M.Phase;
            switch (f.State)
            {
                case FState.Idle:
                    if (phase == Phase.Intro) { t = T.IntroFrames - sim.S.M.PhaseTimer; return AnimLibrary.Get("intro"); }
                    if ((phase == Phase.RoundEnd || phase == Phase.MatchEnd || phase == Phase.CardPick) && sim.S.M.RoundWinner == p)
                    { t = frame; fade = 8f; return AnimLibrary.Get("win"); }
                    t = frame;
                    if (f.Crouching) return AnimLibrary.Get("crouch");
                    if (f.Vx != 0) return AnimLibrary.Get(Fx.Sign(f.Vx) == f.Facing ? "walk_f" : "walk_b");
                    fade = 5f;
                    return AnimLibrary.Get("idle");
                case FState.PreJump: fade = 1f; return AnimLibrary.Get("prejump");
                case FState.Air:
                    fade = 4f;
                    return AnimLibrary.Get(f.Vy > 20 ? "jump_rise" : "jump_fall");
                case FState.Land: fade = 0f; return AnimLibrary.Get("land");
                case FState.Recover: fade = 2f; return AnimLibrary.Get("recover");
                case FState.Dash: fade = 0f; t = f.StateFrame * 18f / Mathf.Max(1, def.DashFFrames); return AnimLibrary.Get("dash");
                case FState.BackDash: fade = 0f; t = f.StateFrame * 19f / Mathf.Max(1, def.DashBFrames); return AnimLibrary.Get("backdash");
                case FState.AirDash: fade = 0f; t = f.StateFrame * 14f / Mathf.Max(1, def.AirDashFrames); return AnimLibrary.Get("airdash");
                case FState.Attack:
                {
                    MoveDef mv = f.Move >= 0 ? sim.Data.Moves[f.Move] : null;
                    if (mv == null) return AnimLibrary.Get("idle");
                    fade = 1.5f;
                    t = MovePhase(mv, f.MoveFrame);
                    return AnimLibrary.ForMove(mv.Anim, (int)mv.Kind, mv.Level, mv.Crouch || f.Crouching, f.Y > 0);
                }
                case FState.HitStun:
                    fade = 0f;
                    if (f.Crouching) return AnimLibrary.Get("hit_crouch");
                    return AnimLibrary.Get((f.ComboHits & 1) == 1 ? "hit_high" : "hit_gut");
                case FState.AirHit: fade = 1f; t = frame; return AnimLibrary.Get("air_hit");
                case FState.BlockStun: fade = 0f; return AnimLibrary.Get(f.Crouching ? "block_crouch" : "block_stand");
                case FState.Knockdown: fade = 0f; return AnimLibrary.Get("knockdown");
                case FState.Getup: fade = 0f; t = f.StateFrame / (float)Mathf.Max(1, T.GetupFrames); return AnimLibrary.Get("getup");
                case FState.Throwing:
                {
                    fade = 2f;
                    MoveDef mv = f.Move >= 0 ? sim.Data.Moves[f.Move] : null;
                    int hit = mv != null && mv.Throw != null ? mv.Throw.HitFrame : 20;
                    int rec = mv != null && mv.Throw != null ? mv.Throw.Recovery : 20;
                    t = f.StateFrame < hit ? f.StateFrame / (float)Mathf.Max(1, hit) : 1f + (f.StateFrame - hit) / (float)Mathf.Max(1, rec);
                    return AnimLibrary.Get("throwing");
                }
                case FState.Thrown: fade = 2f; t = frame; return AnimLibrary.Get("thrown");
                case FState.Stunned: fade = 1f; t = frame; return AnimLibrary.Get("stunned");
                case FState.KO:
                    fade = 2f;
                    if (f.Y > 0) { t = frame; return AnimLibrary.Get("air_hit"); }
                    return AnimLibrary.Get("ko");
            }
            return AnimLibrary.Get("idle");
        }

        /// <summary>Maps a move frame to clip phase: 0..1 startup, 1..2 active, 2..3 recovery.</summary>
        public static float MovePhase(MoveDef mv, int moveFrame)
        {
            float f = moveFrame;
            if (f <= mv.Startup) return mv.Startup > 0 ? f / mv.Startup : 1f;
            f -= mv.Startup;
            if (f <= mv.Active) return 1f + (mv.Active > 1 ? (f - 1f) / (mv.Active - 1f) : 0f) * 0.999f;
            f -= mv.Active;
            return 2f + (mv.Recovery > 0 ? Mathf.Clamp01(f / mv.Recovery) : 1f);
        }

        // ------------------------------------------------------------ preview (character select, results)

        /// <summary>Poses the robot from a named clip without a sim (for menus). Time is in frames or phase units.</summary>
        public void Preview(string clipName, float t, float dt)
        {
            time += dt;
            Clip c = AnimLibrary.Get(clipName) ?? AnimLibrary.Get("idle");
            c.Evaluate(t, shown);
            ApplyPose(shown.Ground > 0.5f, dt);
            PulseEmissive(1f, 2f);
            DecayFlash(dt);
        }

        // ------------------------------------------------------------ pose application

        void ApplyPose(bool grounded, float dt)
        {
            for (int i = 0; i < joints.Length; i++)
            {
                if (joints[i] == null) continue;
                joints[i].localRotation = rest[i] * Quaternion.Euler(shown.Rot[i] + stance.Rot[i]);
            }
            float sq = Mathf.Clamp(shown.Squash, 0.4f, 1.8f);
            float w = 1f / Mathf.Sqrt(sq);
            PoseNode.localScale = new Vector3(w, sq, w);
            Quaternion q = Quaternion.Euler(shown.Pitch, shown.Yaw, shown.Roll);
            bool plant = grounded && shown.Ground > 0.5f;
            Vector3 pos = Vector3.zero;
            if (!plant)
            {
                var center = new Vector3(0f, Height * 0.5f, 0f);
                pos = center - q * center;
            }
            pos += new Vector3(0f, shown.Y * heightScale, shown.X * heightScale);
            PoseNode.localRotation = q;
            PoseNode.localPosition = pos;
            if (plant)
            {
                Transform fl = joints[(int)J.FtL], fr = joints[(int)J.FtR];
                if (fl != null && fr != null)
                {
                    float lowest = Mathf.Min(fl.position.y, fr.position.y) - Root.transform.position.y;
                    float shift = Mathf.Clamp(restAnkle - lowest, -1.5f, 0.6f);
                    PoseNode.localPosition = pos + new Vector3(0f, shift, 0f);
                }
            }
        }

        // ------------------------------------------------------------ look: flash, glow, upgrades

        void UpdateLook(GameSim sim, ref FighterState f, float dt)
        {
            if (f.Upgrades != shownUpgrades || BuildKey(ref f) != shownBuild) RebuildAttachments(sim, ref f);
            bool full = f.Meter >= sim.T.MeterMax;
            float speed = f.Has(Upgrade.Overclock) ? 9f : full ? 6f : 2f;
            float boost = full ? 1.6f : 1f;
            if (f.Has(Upgrade.SelfDestruct) && Mathf.Repeat(time, 1.2f) < 0.12f) Flash(new Color(1f, 0.1f, 0.05f), 0.35f);
            PulseEmissive(boost, speed);
            DecayFlash(dt);
        }

        static int BuildKey(ref FighterState f) { return f.Sp1 + f.Sp2 * 257 + f.Sp3 * 66049 + f.Sp4 * 16974593; }

        void PulseEmissive(float boost, float speed)
        {
            float pulse = 2.4f + 0.9f * Mathf.Sin(time * speed);
            for (int i = 0; i < materials.Count; i++)
                if (materials[i].name == "Emissive") materials[i].SetColor("_EmissionColor", emissiveColors[i] * pulse * boost);
        }

        void DecayFlash(float dt)
        {
            var c = flashColor; c.a = flashAmount;
            for (int i = 0; i < materials.Count; i++) materials[i].SetColor(Mats.FlashId, c);
            flashAmount = Mathf.MoveTowards(flashAmount, 0f, dt * 6f);
        }

        void RebuildAttachments(GameSim sim, ref FighterState f)
        {
            shownUpgrades = f.Upgrades; shownBuild = BuildKey(ref f);
            for (int i = 0; i < attachments.Count; i++) Object.Destroy(attachments[i]);
            attachments.Clear();
            if (f.Has(Upgrade.RocketBoosters)) Attach("Att_Boosters", "Socket_Back", 1f);
            if (f.Has(Upgrade.GrappleClaw)) Attach("Att_GrappleClaw", "Socket_Arm_R", 1f);
            if (f.Has(Upgrade.MagnetArms)) { Attach("Att_MagnetArms", "Socket_Arm_L", 1f); if (!f.Has(Upgrade.GrappleClaw)) Attach("Att_MagnetArms", "Socket_Arm_R", 1f); }
            if (f.Has(Upgrade.BerserkerPlating)) { Attach("Att_ArmorPlating", "Socket_Shoulder_L", 1f); Attach("Att_ArmorPlating", "Socket_Shoulder_R", 1f); }
            if (f.Has(Upgrade.EmpBurst)) Attach("Att_EmpEmitter", "Socket_Head", 1f);
            if (f.Has(Upgrade.Turret)) Attach("Att_Turret", f.Has(Upgrade.RocketBoosters) ? "Socket_Shoulder_R" : "Socket_Back", 0.4f);

            // Upgrades without a dedicated part show as glowing studs on the chest, colored by category.
            int stud = 0;
            Transform torso = joints[(int)J.Torso];
            if (torso == null) return;
            for (int u = 0; u < (int)Upgrade.Count; u++)
            {
                var up = (Upgrade)u;
                if (!f.Has(up)) continue;
                if (up == Upgrade.RocketBoosters || up == Upgrade.GrappleClaw || up == Upgrade.MagnetArms || up == Upgrade.BerserkerPlating
                    || up == Upgrade.EmpBurst || up == Upgrade.Turret) continue;
                UpgradeDef def = sim.Data.Upgrades[u];
                AddStud(torso, stud++, UiKit.CategoryColor(def != null ? def.Category : ""));
            }
            // One light per installed special, in the color of the path it came from.
            for (int n = 1; n <= 4; n++)
            {
                int mv = f.SpMove(n);
                if (mv < 0) continue;
                Color c = UiKit.Yellow;
                for (int i = 0; i < sim.Data.Cards.Count; i++)
                    if (sim.Data.Cards[i].IsSpecial && sim.Data.Cards[i].Move == mv) { c = RobotLook.PathColor(sim.Data, sim.Data.Cards[i].Path); break; }
                AddStud(torso, stud++, c);
            }
        }

        void Attach(string model, string socket, float scale)
        {
            Transform s = Find(socket);
            if (s == null) return;
            GameObject prefab = Resources.Load<GameObject>("Models/" + model);
            GameObject go;
            if (prefab != null)
            {
                go = Object.Instantiate(prefab, s, false);
                Mats.Toonify(go, null, 0.015f, true);
            }
            else
            {
                go = MeshUtil.Primitive(PrimitiveType.Cube, model, s, Vector3.zero, Vector3.one * 0.25f, Mats.SharedToon(Palette[1]));
            }
            go.name = model;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;
            attachments.Add(go);
        }

        void AddStud(Transform torso, int index, Color color)
        {
            Transform back = Find("Socket_Back");
            Transform anchor = back != null ? back : torso;
            float h = heightScale;
            var pos = new Vector3((-0.18f + 0.12f * (index % 4)) * h, (0.10f - 0.12f * (index / 4)) * h, back != null ? -0.04f * h : 0f);
            GameObject go = MeshUtil.Primitive(PrimitiveType.Sphere, "UpgradeLight", anchor, pos, Vector3.one * 0.09f * h, Mats.SharedToon(color, 3f, 0.01f));
            attachments.Add(go);
        }

        // ------------------------------------------------------------ afterimages

        static Material ghostMat;

        /// <summary>Leaves a fading additive copy of the current pose behind (dashes, teleports, echo strikes).</summary>
        public void SpawnGhost(Color color, float life = 0.28f)
        {
            if (ghostMat == null) ghostMat = Mats.NewSprite(ProcTex.White, true, 3100);
            GameObject ghost = Object.Instantiate(Model, Model.transform.position, Model.transform.rotation);
            ghost.name = "Afterimage";
            ghost.transform.localScale = Model.transform.lossyScale;
            var rends = ghost.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < rends.Length; i++)
            {
                var mats = new Material[rends[i].sharedMaterials.Length];
                for (int k = 0; k < mats.Length; k++) mats[k] = ghostMat;
                rends[i].sharedMaterials = mats;
            }
            ghost.AddComponent<GhostFade>().Init(color, life);
        }
    }

    /// <summary>Fades and removes an afterimage.</summary>
    public sealed class GhostFade : MonoBehaviour
    {
        Color color; float life, age;
        Renderer[] rends;
        MaterialPropertyBlock block;

        public void Init(Color c, float lifetime)
        {
            color = c; life = lifetime;
            rends = GetComponentsInChildren<Renderer>();
            block = new MaterialPropertyBlock();
            Apply(0.55f);
        }

        void Apply(float alpha)
        {
            var c = color; c.a = alpha;
            block.SetColor(Mats.ColorId, c);
            for (int i = 0; i < rends.Length; i++) rends[i].SetPropertyBlock(block);
        }

        void Update()
        {
            age += Time.unscaledDeltaTime;
            if (age >= life) { Destroy(gameObject); return; }
            Apply(0.55f * (1f - age / life));
        }
    }

    /// <summary>Builds a primitive robot with the contract hierarchy, used until/if a model FBX is missing.</summary>
    public static class PlaceholderRig
    {
        static readonly float[] Heights = { 2.0f, 2.4f, 2.1f, 1.9f, 2.4f, 1.8f };
        static readonly float[] Bulk = { 1.0f, 1.5f, 0.8f, 1.0f, 1.5f, 0.8f };

        public static GameObject Build(int robotIndex)
        {
            float h = robotIndex >= 0 && robotIndex < Heights.Length ? Heights[robotIndex] : 2f;
            float b = robotIndex >= 0 && robotIndex < Bulk.Length ? Bulk[robotIndex] : 1f;
            float s = h / 2f;
            Material body = new Material(Mats.Toon) { name = "Body" };
            Material accent = new Material(Mats.Toon) { name = "Accent" };
            Material emissive = new Material(Mats.Toon) { name = "Emissive" };

            var root = new GameObject("Root");
            Transform hips = Part("Hips", root.transform, new Vector3(0, 0.95f, 0) * s, new Vector3(0.5f * b, 0.22f, 0.32f * b) * s, Vector3.zero, accent, PrimitiveType.Cube);
            Transform torso = Part("Torso", hips, new Vector3(0, 0.12f, 0) * s, new Vector3(0.62f * b, 0.6f, 0.4f * b) * s, new Vector3(0, 0.32f, 0) * s, body, PrimitiveType.Cube);
            Transform head = Part("Head", torso, new Vector3(0, 0.64f, 0) * s, new Vector3(0.32f, 0.3f, 0.32f) * s, new Vector3(0, 0.16f, 0) * s, body, PrimitiveType.Cube);
            MeshUtil.Primitive(PrimitiveType.Cube, "Visor", head, new Vector3(0, 0.17f, 0.15f) * s, new Vector3(0.26f, 0.08f, 0.06f) * s, emissive);
            Empty("Socket_Head", head, new Vector3(0, 0.32f, 0) * s);
            Empty("Socket_Back", torso, new Vector3(0, 0.36f, -0.22f * b) * s);
            MeshUtil.Primitive(PrimitiveType.Sphere, "Core", torso, new Vector3(0, 0.36f, 0.2f * b) * s, Vector3.one * 0.16f * s, emissive);
            for (int side = -1; side <= 1; side += 2)
            {
                string sfx = side < 0 ? "_L" : "_R";
                Transform sh = Part("Shoulder" + sfx, torso, new Vector3(side * 0.42f * b, 0.52f, 0) * s, Vector3.one * 0.26f * b * s, Vector3.zero, accent, PrimitiveType.Sphere);
                Empty("Socket_Shoulder" + sfx, sh, new Vector3(0, 0.14f * b, 0) * s);
                Transform ua = Part("UpperArm" + sfx, sh, Vector3.zero, new Vector3(0.16f * b, 0.36f, 0.16f * b) * s, new Vector3(0, -0.2f, 0) * s, body, PrimitiveType.Cube);
                Transform fa = Part("Forearm" + sfx, ua, new Vector3(0, -0.4f, 0) * s, new Vector3(0.2f * b, 0.36f, 0.2f * b) * s, new Vector3(0, -0.18f, 0) * s, accent, PrimitiveType.Cube);
                Empty("Socket_Arm" + sfx, fa, new Vector3(side * 0.12f * b, -0.18f, 0) * s);
                Part("Hand" + sfx, fa, new Vector3(0, -0.38f, 0) * s, Vector3.one * 0.2f * b * s, new Vector3(0, -0.08f, 0) * s, body, PrimitiveType.Sphere);
                Transform th = Part("Thigh" + sfx, hips, new Vector3(side * 0.17f * b, -0.08f, 0) * s, new Vector3(0.2f * b, 0.42f, 0.22f * b) * s, new Vector3(0, -0.2f, 0) * s, body, PrimitiveType.Cube);
                Transform shin = Part("Shin" + sfx, th, new Vector3(0, -0.42f, 0) * s, new Vector3(0.18f * b, 0.36f, 0.2f * b) * s, new Vector3(0, -0.18f, 0) * s, accent, PrimitiveType.Cube);
                Part("Foot" + sfx, shin, new Vector3(0, -0.38f, 0) * s, new Vector3(0.22f * b, 0.1f, 0.4f) * s, new Vector3(0, -0.02f, 0.08f) * s, body, PrimitiveType.Cube);
            }
            return root;
        }

        static Transform Part(string name, Transform parent, Vector3 pivot, Vector3 size, Vector3 meshOffset, Material mat, PrimitiveType type)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pivot;
            MeshUtil.Primitive(type, name + "_Mesh", go.transform, meshOffset, size, mat);
            return go.transform;
        }

        static void Empty(string name, Transform parent, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
        }
    }
}
