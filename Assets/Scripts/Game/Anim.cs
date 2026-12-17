using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace ScrapCircuit.Game
{
    /// <summary>Animated joints of the contract rig.</summary>
    public enum J
    {
        Hips, Torso, Head, ShL, ShR, UaL, UaR, FaL, FaR, HaL, HaR, ThL, ThR, SnL, SnR, FtL, FtR, Count
    }

    public enum Ease { Linear, In, Out, InOut, Snap, Overshoot, Hold }

    /// <summary>
    /// A full-body key pose: joint Euler angles (degrees, relative to the rest pose) plus whole-body values.
    /// Axis convention after import: rotating about X swings a limb forward (negative) or back (positive),
    /// about Z sideways (positive = toward the robot's right), about Y twists. Torso/head: positive X leans forward.
    /// </summary>
    public sealed class Pose
    {
        public readonly Vector3[] Rot = new Vector3[(int)J.Count];
        public float X, Y;            // root offset in metres for a 2 m robot (X = forward), scaled by robot height
        public float Pitch, Yaw, Roll; // whole-body rotation (pitch forward positive)
        public float Squash = 1f;     // vertical scale; width compensates
        public float Ground = 1f;     // 1 = plant the lowest foot on the floor, 0 = free (air, knockdown)

        public Pose Clone()
        {
            var p = new Pose();
            p.CopyFrom(this);
            return p;
        }

        public void CopyFrom(Pose o)
        {
            Array.Copy(o.Rot, Rot, Rot.Length);
            X = o.X; Y = o.Y; Pitch = o.Pitch; Yaw = o.Yaw; Roll = o.Roll; Squash = o.Squash; Ground = o.Ground;
        }

        public static void Lerp(Pose a, Pose b, float t, Pose into)
        {
            for (int i = 0; i < into.Rot.Length; i++) into.Rot[i] = Vector3.LerpUnclamped(a.Rot[i], b.Rot[i], t);
            into.X = Mathf.LerpUnclamped(a.X, b.X, t);
            into.Y = Mathf.LerpUnclamped(a.Y, b.Y, t);
            into.Pitch = Mathf.LerpUnclamped(a.Pitch, b.Pitch, t);
            into.Yaw = Mathf.LerpUnclamped(a.Yaw, b.Yaw, t);
            into.Roll = Mathf.LerpUnclamped(a.Roll, b.Roll, t);
            into.Squash = Mathf.LerpUnclamped(a.Squash, b.Squash, t);
            into.Ground = Mathf.Lerp(a.Ground, b.Ground, t);
        }

        static readonly string[] JointKeys = { "hips", "torso", "head", "shl", "shr", "ual", "uar", "fal", "far", "hal", "har", "thl", "thr", "snl", "snr", "ftl", "ftr" };

        /// <summary>
        /// Applies a pose string on top of this pose. Tokens are separated by spaces: "uar:-85,0,10" sets a joint
        /// (one number = X only), and x: y: pitch: yaw: roll: sq: g: set the whole-body values. Feet are levelled
        /// automatically (foot X = -(thigh X + shin X)) unless a foot token is given.
        /// </summary>
        public Pose Apply(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return this;
            bool footL = false, footR = false;
            string[] tokens = spec.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int t = 0; t < tokens.Length; t++)
            {
                int colon = tokens[t].IndexOf(':');
                if (colon <= 0) continue;
                string key = tokens[t].Substring(0, colon);
                string[] nums = tokens[t].Substring(colon + 1).Split(',');
                float a = Num(nums, 0), b = Num(nums, 1), c = Num(nums, 2);
                switch (key)
                {
                    case "x": X = a; continue;
                    case "y": Y = a; continue;
                    case "pitch": Pitch = a; continue;
                    case "yaw": Yaw = a; continue;
                    case "roll": Roll = a; continue;
                    case "sq": Squash = a; continue;
                    case "g": Ground = a; continue;
                }
                int j = Array.IndexOf(JointKeys, key);
                if (j < 0) { Debug.LogWarning("Unknown pose token: " + tokens[t]); continue; }
                Rot[j] = nums.Length == 1 ? new Vector3(a, Rot[j].y, Rot[j].z) : new Vector3(a, b, c);
                if (j == (int)J.FtL) footL = true;
                if (j == (int)J.FtR) footR = true;
            }
            if (!footL) Rot[(int)J.FtL] = new Vector3(-(Rot[(int)J.ThL].x + Rot[(int)J.SnL].x), 0f, 0f);
            if (!footR) Rot[(int)J.FtR] = new Vector3(-(Rot[(int)J.ThR].x + Rot[(int)J.SnR].x), 0f, 0f);
            return this;
        }

        static float Num(string[] nums, int i)
        {
            if (i >= nums.Length) return 0f;
            float v;
            return float.TryParse(nums[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0f;
        }
    }

    public struct PoseKey
    {
        public float T;
        public Pose Pose;
        public Ease Ease;     // how this key is approached from the previous one
    }

    /// <summary>
    /// A clip is a list of key poses. For move clips, time is in "phase" units synced to the move's frame data:
    /// 0..1 = startup, 1..2 = active, 2..3 = recovery. For state clips, time is in frames (optionally looping).
    /// </summary>
    public sealed class Clip
    {
        public string Name;
        public readonly List<PoseKey> Keys = new List<PoseKey>();
        public bool Loop;
        public float Length;     // for looping state clips, in frames

        public void Evaluate(float t, Pose into)
        {
            int n = Keys.Count;
            if (n == 0) return;
            if (Loop && Length > 0f) t = Mathf.Repeat(t, Length);
            if (t <= Keys[0].T || n == 1) { into.CopyFrom(Keys[0].Pose); return; }
            if (t >= Keys[n - 1].T) { into.CopyFrom(Keys[n - 1].Pose); return; }
            int i = 1;
            while (i < n - 1 && Keys[i].T < t) i++;
            PoseKey a = Keys[i - 1], b = Keys[i];
            float u = Mathf.InverseLerp(a.T, b.T, t);
            Pose.Lerp(a.Pose, b.Pose, Shape(b.Ease, u), into);
        }

        public static float Shape(Ease e, float u)
        {
            switch (e)
            {
                case Ease.In: return u * u;
                case Ease.Out: return 1f - (1f - u) * (1f - u);
                case Ease.InOut: return u * u * (3f - 2f * u);
                case Ease.Snap: { float k = 1f - u; return 1f - k * k * k * k; }
                case Ease.Overshoot: { float k = u - 1f; return 1f + 2.2f * k * k * k + 1.2f * k * k; }
                case Ease.Hold: return u >= 1f ? 1f : 0f;
                default: return u;
            }
        }
    }

    /// <summary>
    /// All animation clips, built in code from pose strings. Clips are shared by every robot; a per-robot
    /// stance offset (RobotStance) is added on top for personality. Add a clip with Move(...) or State(...),
    /// then reference it from a move's "anim" field in the JSON data.
    /// </summary>
    public static class AnimLibrary
    {
        static readonly Dictionary<string, Clip> clips = new Dictionary<string, Clip>();
        static readonly Dictionary<string, Pose> bases = new Dictionary<string, Pose>();
        static bool built;

        // Base poses that keys are written on top of.
        public const string STAND = "stand", CROUCH = "crouch", AIR = "air";

        public static Clip Get(string name)
        {
            Build();
            Clip c;
            return name != null && clips.TryGetValue(name, out c) ? c : null;
        }

        public static bool Has(string name) { Build(); return name != null && clips.ContainsKey(name); }

        public static Pose Base(string name) { Build(); return bases[name]; }

        static Pose P(string baseName, string spec) { return bases[baseName].Clone().Apply(spec); }

        static PoseKey K(float t, string baseName, string spec, Ease ease = Ease.InOut)
        {
            return new PoseKey { T = t, Pose = P(baseName, spec), Ease = ease };
        }

        /// <summary>Registers a move clip (time in phase units 0..3).</summary>
        public static Clip Move(string name, params PoseKey[] keys)
        {
            var c = new Clip { Name = name };
            c.Keys.AddRange(keys);
            clips[name] = c;
            return c;
        }

        /// <summary>Registers a state clip (time in frames).</summary>
        public static Clip State(string name, bool loop, float length, params PoseKey[] keys)
        {
            var c = new Clip { Name = name, Loop = loop, Length = length };
            c.Keys.AddRange(keys);
            clips[name] = c;
            return c;
        }

        static void Alias(string name, string existing) { clips[name] = clips[existing]; }

        /// <summary>
        /// Picks a clip for a move. Exact name first, then keyword matching on the anim name, then a fallback by
        /// move kind / stance / level so data with unknown anim names still animates sensibly.
        /// </summary>
        public static Clip ForMove(string anim, int kind, int level, bool crouch, bool air)
        {
            Build();
            Clip c;
            if (!string.IsNullOrEmpty(anim))
            {
                if (clips.TryGetValue(anim, out c)) return c;
                string a = anim.ToLowerInvariant();
                for (int i = 0; i < Keywords.Length; i += 2)
                    if (a.Contains(Keywords[i]) && clips.TryGetValue(Keywords[i + 1], out c)) { clips[anim] = c; return c; }
            }
            string fb;
            if (kind == 3) fb = "throw";
            else if (kind == 2) fb = "super";
            else if (kind == 1) fb = air ? "air_heavy" : "cast";
            else if (kind == 4) fb = "deploy";
            else if (air) fb = level <= 0 ? "air_jab" : level == 1 ? "air_kick" : "air_heavy";
            else if (crouch) fb = level <= 0 ? "crouch_jab" : level == 1 ? "crouch_kick" : "crouch_upper";
            else fb = level <= 0 ? "jab" : level == 1 ? "straight" : "heavy_punch";
            return clips[fb];
        }

        // keyword -> clip, checked in order
        static readonly string[] Keywords =
        {
            "command_grab", "command_grab", "run_grab", "run_grab", "running", "run_grab", "grab", "command_grab",
            "uppercut", "uppercut", "upper", "crouch_upper", "launcher", "crouch_upper",
            "spin", "spin_kick", "overhead", "overhead", "chop", "overhead", "hammer", "overhead",
            "slide", "slide", "sweep", "crouch_kick", "low", "crouch_kick",
            "teleport", "teleport", "blink", "teleport", "warp", "teleport", "swap", "teleport",
            "counter", "counter", "stance", "counter", "feint", "feint", "fake", "feint",
            "vent", "emp", "steam", "emp", "burst", "emp", "pulse", "emp",
            "slam", "slam", "stomp", "stomp", "quake", "slam", "pound", "slam",
            "charge", "charge", "bash", "charge", "rush", "dash_strike", "tackle", "charge", "ram", "charge",
            "laser", "laser", "beam", "laser", "cannon", "laser",
            "arc", "arc_shot", "lob", "arc_shot", "mortar", "arc_shot",
            "mine", "deploy", "deploy", "deploy", "drone", "command", "command", "command", "recall", "command", "point", "command",
            "shot", "fireball", "fire", "fireball", "blast", "fireball", "throw", "throw",
            "kick", "kick", "knee", "kick", "claw", "heavy_punch", "swipe", "heavy_punch", "punch", "straight", "jab", "jab",
            "air", "air_kick", "super", "super"
        };

        static void Build()
        {
            if (built) return;
            built = true;

            // ---------------------------------------------------------------- base poses
            var zero = new Pose();
            bases["zero"] = zero;
            bases[STAND] = new Pose().Apply("hips:0,-18,0 torso:7,-8,0 head:-2,22,0 ual:-38,0,-8 fal:-98 uar:-22,0,10 far:-112 thl:-24 snl:32 thr:16 snr:20");
            bases[CROUCH] = new Pose().Apply("hips:0,-18,0 torso:20,-8,0 head:-14,22,0 ual:-45,0,-8 fal:-112 uar:-30,0,10 far:-118 thl:-82 snl:118 thr:-48 snr:112");
            bases[AIR] = new Pose().Apply("g:0 torso:6 head:-4 ual:-30,0,-14 fal:-80 uar:-16,0,16 far:-95 thl:-48 snl:70 thr:-12 snr:50 ftl:20 ftr:25");

            // ---------------------------------------------------------------- locomotion and states
            State("idle", true, 56f,
                K(0, STAND, ""),
                K(28, STAND, "torso:10,-8,0 ual:-34,0,-8 uar:-18,0,10 thl:-27 snl:38 thr:18 snr:25 sq:0.985"),
                K(56, STAND, ""));
            State("walk_f", true, 28f,
                K(0, STAND, "thl:-36 snl:22 thr:26 snr:30 torso:10,-8,0"),
                K(7, STAND, "thl:-10 snl:50 thr:8 snr:12 torso:9,-8,0 sq:1.02"),
                K(14, STAND, "thl:22 snl:28 thr:-34 snr:26 torso:10,-8,0"),
                K(21, STAND, "thl:4 snl:14 thr:-12 snr:55 torso:9,-8,0 sq:1.02"),
                K(28, STAND, "thl:-36 snl:22 thr:26 snr:30 torso:10,-8,0"));
            State("walk_b", true, 32f,
                K(0, STAND, "thl:-30 snl:30 thr:22 snr:24 torso:2,-8,0"),
                K(8, STAND, "thl:-8 snl:16 thr:2 snr:48 torso:3,-8,0 sq:1.015"),
                K(16, STAND, "thl:16 snl:24 thr:-26 snr:34 torso:2,-8,0"),
                K(24, STAND, "thl:-4 snl:48 thr:-6 snr:16 torso:3,-8,0 sq:1.015"),
                K(32, STAND, "thl:-30 snl:30 thr:22 snr:24 torso:2,-8,0"));
            State("crouch", true, 60f,
                K(0, CROUCH, ""), K(30, CROUCH, "torso:23,-8,0 sq:0.985"), K(60, CROUCH, ""));
            State("prejump", false, 0f,
                K(0, STAND, ""), K(4, CROUCH, "sq:0.82 ual:20,0,-20 uar:25,0,20 fal:-40 far:-40", Ease.Out));
            State("jump_rise", false, 0f,
                K(0, AIR, "sq:1.14 thl:-10 snl:20 thr:10 snr:30 ual:-150,0,-20 uar:-140,0,20 fal:-30 far:-30", Ease.Snap),
                K(10, AIR, "sq:1.04"));
            State("jump_fall", false, 0f,
                K(0, AIR, "ual:-60,0,-50 uar:-50,0,50 fal:-40 far:-40 thl:-30 snl:40 thr:10 snr:30 sq:1.03"));
            State("land", false, 0f,
                K(0, CROUCH, "sq:0.80 ual:-10,0,-35 uar:-5,0,35 fal:-50 far:-50", Ease.Snap), K(6, STAND, "", Ease.Overshoot));
            State("dash", false, 0f,
                K(0, STAND, "pitch:8 sq:0.94", Ease.Snap),
                K(3, STAND, "pitch:26 torso:22,-8,0 ual:50,0,-18 uar:60,0,18 fal:-30 far:-30 thl:-58 snl:60 thr:44 snr:35 sq:1.06", Ease.Snap),
                K(13, STAND, "pitch:20 torso:18,-8,0 ual:45,0,-18 uar:50,0,18 fal:-35 far:-35 thl:30 snl:50 thr:-50 snr:55"),
                K(18, STAND, "pitch:-4", Ease.Overshoot));
            State("backdash", false, 0f,
                K(0, STAND, "pitch:-6 sq:0.94", Ease.Snap),
                K(3, STAND, "pitch:-18 torso:-10,-8,0 ual:-70,0,-20 uar:-60,0,20 fal:-50 far:-50 thl:-40 snl:20 thr:-10 snr:60 y:0.12 g:0 sq:1.05", Ease.Snap),
                K(14, STAND, "pitch:-10 torso:-4,-8,0 thl:-30 snl:40 thr:10 snr:40 y:0.04 g:0"),
                K(19, STAND, "pitch:4 sq:0.95", Ease.Out));
            State("airdash", false, 0f,
                K(0, AIR, "pitch:20", Ease.Snap),
                K(3, AIR, "pitch:62 torso:10 head:-40 ual:40,0,-20 uar:50,0,20 fal:-10 far:-10 thl:20 snl:15 thr:35 snr:30 sq:1.1", Ease.Snap),
                K(14, AIR, "pitch:35"));
            State("recover", false, 0f, K(0, CROUCH, "sq:0.9"), K(10, STAND, "", Ease.Out));

            // ---------------------------------------------------------------- reactions
            State("hit_high", false, 0f,
                K(0, STAND, "pitch:-16 torso:-28,20,0 head:-35,-20,0 ual:-70,0,-45 uar:-60,0,50 fal:-60 far:-50 sq:0.93 x:-0.05", Ease.Snap),
                K(5, STAND, "pitch:-12 torso:-22,15,0 head:-25,-10,0 ual:-60,0,-35 uar:-50,0,40 fal:-70 far:-60"),
                K(22, STAND, "pitch:-3 torso:0,-4,0", Ease.InOut));
            State("hit_gut", false, 0f,
                K(0, STAND, "pitch:6 torso:42,-10,0 head:25,10,0 ual:-20,0,-30 uar:-10,0,32 fal:-100 far:-100 thl:-40 snl:55 thr:-5 snr:45 sq:0.9 x:-0.05", Ease.Snap),
                K(6, STAND, "pitch:5 torso:34,-10,0 head:18 ual:-25,0,-25 uar:-15,0,28 fal:-95 far:-100 thl:-36 snl:50 thr:0 snr:40"),
                K(24, STAND, "torso:12,-8,0", Ease.InOut));
            State("hit_crouch", false, 0f,
                K(0, CROUCH, "pitch:-10 torso:-6,10,0 head:-30 ual:-60,0,-40 uar:-50,0,44 sq:0.9", Ease.Snap),
                K(20, CROUCH, "torso:16,-8,0", Ease.InOut));
            State("air_hit", true, 40f,
                K(0, AIR, "pitch:-50 torso:-20 head:-30 ual:-120,0,-40 uar:-110,0,45 fal:-20 far:-25 thl:-50 snl:30 thr:-25 snr:50"),
                K(20, AIR, "pitch:-80 torso:-14 head:-20 ual:-140,0,-50 uar:-125,0,50 fal:-30 far:-20 thl:-35 snl:45 thr:-45 snr:30"),
                K(40, AIR, "pitch:-50 torso:-20 head:-30 ual:-120,0,-40 uar:-110,0,45 fal:-20 far:-25 thl:-50 snl:30 thr:-25 snr:50"));
            State("knockdown", false, 0f,
                K(0, AIR, "pitch:-88 y:-0.55 torso:-10 head:-20 ual:-150,0,-50 uar:-140,0,55 thl:-40 snl:50 thr:-15 snr:30 sq:0.86", Ease.Snap),
                K(5, AIR, "pitch:-84 y:-0.42 torso:6 head:10 ual:-120,0,-60 uar:-110,0,60 thl:-50 snl:60 thr:-30 snr:40 sq:1.04", Ease.Out),
                K(11, AIR, "pitch:-90 y:-0.62 torso:-4 head:-10 ual:-100,0,-70 uar:-95,0,70 fal:-20 far:-20 thl:-12 snl:14 thr:-4 snr:8", Ease.In));
            State("getup", false, 0f,
                K(0, AIR, "pitch:-90 y:-0.62 torso:-4 head:-10 ual:-100,0,-70 uar:-95,0,70 fal:-20 far:-20 thl:-12 snl:14 thr:-4 snr:8"),
                K(0.5f, AIR, "pitch:-40 y:-0.45 torso:40 head:10 ual:20,0,-30 uar:25,0,30 fal:-30 far:-30 thl:-95 snl:120 thr:-80 snr:115", Ease.InOut),
                K(0.8f, CROUCH, "sq:0.92", Ease.InOut),
                K(1f, STAND, "", Ease.Overshoot));
            State("block_stand", false, 0f,
                K(0, STAND, "pitch:-5 torso:2,-20,0 head:8,25,0 ual:-80,0,26 fal:-118,0,0 uar:-72,0,-22 far:-122 thl:-30 snl:40 thr:22 snr:26 x:-0.04 sq:0.96", Ease.Snap),
                K(4, STAND, "pitch:-2 torso:4,-20,0 head:8,25,0 ual:-78,0,24 fal:-116 uar:-70,0,-20 far:-120 thl:-28 snl:38 thr:20 snr:24"));
            State("block_crouch", false, 0f,
                K(0, CROUCH, "pitch:-4 torso:14,-20,0 head:0,25,0 ual:-72,0,26 fal:-124 uar:-64,0,-22 far:-128 sq:0.95", Ease.Snap),
                K(4, CROUCH, "torso:16,-20,0 head:0,25,0 ual:-70,0,24 fal:-122 uar:-62,0,-20 far:-126"));
            State("thrown", true, 20f,
                K(0, AIR, "pitch:-35 y:0.25 torso:-12 head:-24 ual:-100,0,-60 uar:-90,0,64 fal:-30 far:-30 thl:-20 snl:40 thr:10 snr:55"),
                K(10, AIR, "pitch:-42 y:0.30 torso:-6 head:-14 ual:-110,0,-50 uar:-100,0,54 fal:-40 far:-20 thl:-5 snl:55 thr:-10 snr:40"),
                K(20, AIR, "pitch:-35 y:0.25 torso:-12 head:-24 ual:-100,0,-60 uar:-90,0,64 fal:-30 far:-30 thl:-20 snl:40 thr:10 snr:55"));
            State("throwing", false, 0f,      // time 0..1 = grab to slam, 1..2 = recovery
                K(0, STAND, "torso:20,0,0 ual:-80,0,10 uar:-80,0,-10 fal:-30 far:-30 thl:-40 snl:45 thr:20 snr:30"),
                K(0.55f, STAND, "pitch:-10 torso:-18 head:-10 ual:-165,0,-10 uar:-165,0,10 fal:-15 far:-15 thl:-20 snl:30 thr:10 snr:20 sq:1.08", Ease.Out),
                K(0.8f, STAND, "pitch:-14 torso:-24 ual:-175,0,-10 uar:-175,0,10 sq:1.1", Ease.InOut),
                K(1f, STAND, "pitch:18 torso:46 head:20 ual:-50,0,-6 uar:-50,0,6 fal:-10 far:-10 thl:-70 snl:80 thr:-10 snr:60 sq:0.9", Ease.Snap),
                K(1.4f, STAND, "pitch:14 torso:40 ual:-45,0,-6 uar:-45,0,6 fal:-15 far:-15 thl:-64 snl:75 thr:-8 snr:55"),
                K(2f, STAND, "", Ease.InOut));
            State("stunned", true, 30f,
                K(0, STAND, "pitch:-10 torso:-14,24,0 head:-20,-30,10 ual:-20,0,-40 uar:-120,0,50 fal:-40 far:-70 thl:-30 snl:30 thr:26 snr:14"),
                K(15, STAND, "pitch:-6 torso:-8,10,0 head:-10,10,-10 ual:-30,0,-50 uar:-100,0,40 fal:-50 far:-60 thl:-26 snl:34 thr:22 snr:20"),
                K(30, STAND, "pitch:-10 torso:-14,24,0 head:-20,-30,10 ual:-20,0,-40 uar:-120,0,50 fal:-40 far:-70 thl:-30 snl:30 thr:26 snr:14"));
            State("ko", false, 0f,
                K(0, AIR, "pitch:-90 y:-0.62 torso:-8 head:-25,30,0 ual:-130,0,-75 uar:-60,0,80 fal:-30 far:-60 thl:-30 snl:50 thr:8 snr:10 roll:6"));
            State("win", true, 50f,
                K(0, STAND, "hips:0,-40,0 torso:-6,-20,0 head:-14,50,0 uar:-170,0,14 far:-30 ual:-20,0,-30 fal:-110 thl:-18 snl:20 thr:10 snr:12"),
                K(8, STAND, "hips:0,-40,0 torso:-10,-20,0 head:-18,50,0 uar:-178,0,10 far:-8 ual:-20,0,-30 fal:-110 thl:-14 snl:14 thr:8 snr:8 sq:1.04", Ease.Snap),
                K(25, STAND, "hips:0,-40,0 torso:-4,-20,0 head:-12,50,0 uar:-160,0,18 far:-50 ual:-24,0,-30 fal:-105 thl:-20 snl:24 thr:12 snr:14 sq:0.98"),
                K(50, STAND, "hips:0,-40,0 torso:-6,-20,0 head:-14,50,0 uar:-170,0,14 far:-30 ual:-20,0,-30 fal:-110 thl:-18 snl:20 thr:10 snr:12"));
            State("intro", false, 0f,
                K(0, CROUCH, "torso:40 head:30 ual:10,0,-10 uar:10,0,10 fal:-20 far:-20 sq:0.9"),
                K(40, CROUCH, "torso:30 head:10 sq:0.95", Ease.InOut),
                K(60, STAND, "torso:-6 head:-10 ual:-60,0,-40 uar:-60,0,40 fal:-120 far:-120 sq:1.06", Ease.Snap),
                K(80, STAND, "", Ease.Overshoot));

            // ---------------------------------------------------------------- normals (phase: 0-1 startup, 1-2 active, 2-3 recovery)
            Move("jab",
                K(0, STAND, ""),
                K(0.6f, STAND, "torso:6,6,0 ual:-30,0,-10 fal:-125 x:-0.03", Ease.Out),
                K(1f, STAND, "torso:8,-34,0 ual:-88,0,6 fal:-4 x:0.10 hips:0,-30,0 sq:1.02", Ease.Snap),
                K(2f, STAND, "torso:8,-30,0 ual:-86,0,6 fal:-10 x:0.09 hips:0,-28,0"),
                K(3f, STAND, "", Ease.InOut));
            Move("straight",
                K(0, STAND, ""),
                K(0.65f, STAND, "torso:4,34,0 hips:0,8,0 uar:-10,0,24 far:-135 ual:-60,0,-10 fal:-70 x:-0.08 thr:22 snr:26", Ease.Out),
                K(1f, STAND, "torso:14,-52,0 hips:0,-46,0 uar:-92,0,-4 far:-2 ual:-10,0,-22 fal:-120 x:0.22 thl:-40 snl:42 thr:30 snr:12 sq:1.03", Ease.Snap),
                K(1.5f, STAND, "torso:15,-56,0 hips:0,-48,0 uar:-94,0,-4 far:0 ual:-8,0,-22 fal:-122 x:0.24 thl:-42 snl:44 thr:32 snr:12", Ease.Overshoot),
                K(2f, STAND, "torso:13,-48,0 hips:0,-42,0 uar:-90,0,-4 far:-8 ual:-12,0,-22 fal:-118 x:0.22 thl:-40 snl:42 thr:30 snr:12"),
                K(3f, STAND, "", Ease.InOut));
            Move("heavy_punch",
                K(0, STAND, ""),
                K(0.7f, STAND, "pitch:-8 torso:-4,58,0 hips:0,22,0 uar:30,0,40 far:-120 ual:-80,0,-20 fal:-50 x:-0.16 thl:-14 snl:24 thr:30 snr:40 sq:0.94", Ease.Out),
                K(1f, STAND, "pitch:14 torso:24,-70,0 hips:0,-56,0 uar:-100,0,-18 far:-2 ual:20,0,-30 fal:-110 x:0.38 thl:-56 snl:60 thr:44 snr:8 sq:1.07", Ease.Snap),
                K(1.6f, STAND, "pitch:16 torso:26,-76,0 hips:0,-58,0 uar:-104,0,-20 far:0 ual:24,0,-30 fal:-112 x:0.40 thl:-58 snl:62 thr:46 snr:8", Ease.Overshoot),
                K(2.3f, STAND, "pitch:12 torso:22,-60,0 hips:0,-50,0 uar:-80,0,-10 far:-30 ual:10,0,-26 fal:-110 x:0.34 thl:-50 snl:56 thr:38 snr:14"),
                K(3f, STAND, "", Ease.InOut));
            Move("kick",
                K(0, STAND, ""),
                K(0.6f, STAND, "pitch:-6 torso:-4,20,0 thr:-70 snr:110 ual:-50,0,-20 uar:-10,0,30 x:-0.04", Ease.Out),
                K(1f, STAND, "pitch:-14 torso:-12,30,0 thr:-98 snr:4 ftr:20 ual:-60,0,-30 fal:-80 uar:20,0,36 far:-60 thl:-8 snl:14 x:0.14 sq:1.03", Ease.Snap),
                K(2f, STAND, "pitch:-12 torso:-10,28,0 thr:-94 snr:10 ftr:20 ual:-58,0,-30 fal:-82 uar:18,0,34 far:-62 thl:-8 snl:14 x:0.13"),
                K(2.5f, STAND, "thr:-60 snr:100 torso:0,10,0"),
                K(3f, STAND, "", Ease.InOut));
            Move("crouch_jab",
                K(0, CROUCH, ""),
                K(0.6f, CROUCH, "ual:-30,0,-10 fal:-130 x:-0.02", Ease.Out),
                K(1f, CROUCH, "torso:26,-30,0 ual:-64,0,6 fal:-6 x:0.10", Ease.Snap),
                K(2f, CROUCH, "torso:25,-28,0 ual:-62,0,6 fal:-12 x:0.09"),
                K(3f, CROUCH, "", Ease.InOut));
            Move("crouch_kick",
                K(0, CROUCH, ""),
                K(0.6f, CROUCH, "pitch:-6 torso:10,20,0 thr:-90 snr:125 ual:20,0,-30 fal:-40", Ease.Out),
                K(1f, CROUCH, "pitch:-16 torso:4,34,0 thr:-84 snr:6 ftr:30 thl:-96 snl:128 ual:40,0,-40 fal:-20 uar:-20,0,30 x:0.20 sq:0.97", Ease.Snap),
                K(2f, CROUCH, "pitch:-14 torso:6,32,0 thr:-82 snr:10 ftr:30 thl:-94 snl:126 ual:38,0,-40 fal:-24 uar:-20,0,30 x:0.19"),
                K(3f, CROUCH, "", Ease.InOut));
            Move("crouch_upper",
                K(0, CROUCH, ""),
                K(0.7f, CROUCH, "torso:34,40,0 uar:40,0,30 far:-90 sq:0.86 thl:-96 snl:126 thr:-64 snr:122", Ease.Out),
                K(1f, STAND, "pitch:-6 torso:-14,-40,0 head:-20,30,0 uar:-168,0,-6 far:-18 ual:10,0,-34 fal:-100 thl:-10 snl:12 thr:8 snr:6 sq:1.14 x:0.08", Ease.Snap),
                K(1.7f, STAND, "pitch:-8 torso:-16,-44,0 head:-22,30,0 uar:-174,0,-6 far:-10 ual:12,0,-34 fal:-100 thl:-8 snl:10 thr:8 snr:6 sq:1.1 x:0.08", Ease.Overshoot),
                K(2.4f, STAND, "torso:4,-20,0 uar:-110,0,0 far:-60 sq:0.98"),
                K(3f, CROUCH, "", Ease.InOut));
            Move("air_jab",
                K(0, AIR, ""),
                K(1f, AIR, "pitch:14 torso:12,-30,0 ual:-70,0,6 fal:-8 thl:-60 snl:90 thr:-30 snr:80", Ease.Snap),
                K(2f, AIR, "pitch:14 torso:12,-28,0 ual:-68,0,6 fal:-12 thl:-60 snl:90 thr:-30 snr:80"),
                K(3f, AIR, "", Ease.InOut));
            Move("air_kick",
                K(0, AIR, ""),
                K(0.6f, AIR, "thr:-80 snr:110 torso:10", Ease.Out),
                K(1f, AIR, "pitch:-20 torso:-4,24,0 thr:-70 snr:4 ftr:30 thl:-10 snl:95 ual:-70,0,-40 uar:10,0,40 sq:1.04", Ease.Snap),
                K(2f, AIR, "pitch:-18 torso:-4,22,0 thr:-68 snr:8 ftr:30 thl:-12 snl:92 ual:-68,0,-40 uar:10,0,40"),
                K(3f, AIR, "", Ease.InOut));
            Move("air_heavy",
                K(0, AIR, ""),
                K(0.7f, AIR, "pitch:-22 torso:-24 ual:-172,0,-10 uar:-172,0,10 fal:-40 far:-40 thl:-20 snl:80 thr:-10 snr:90 sq:1.08", Ease.Out),
                K(1f, AIR, "pitch:30 torso:36 head:10 ual:-60,0,-4 uar:-60,0,4 fal:-4 far:-4 thl:-70 snl:60 thr:-50 snr:70 sq:0.96", Ease.Snap),
                K(2f, AIR, "pitch:32 torso:38 head:10 ual:-52,0,-4 uar:-52,0,4 fal:-6 far:-6 thl:-72 snl:62 thr:-52 snr:72"),
                K(3f, AIR, "", Ease.InOut));
            Move("overhead",
                K(0, STAND, ""),
                K(0.35f, STAND, "pitch:-8 torso:-18 ual:-168,0,-10 uar:-168,0,10 fal:-50 far:-50 y:0.18 g:0 thl:-40 snl:70 thr:-10 snr:60 sq:1.08", Ease.Out),
                K(0.8f, STAND, "pitch:-10 torso:-22 ual:-176,0,-10 uar:-176,0,10 fal:-40 far:-40 y:0.30 g:0 thl:-50 snl:80 thr:-20 snr:70 sq:1.1"),
                K(1f, STAND, "pitch:16 torso:40 head:14 ual:-58,0,-4 uar:-58,0,4 fal:-4 far:-4 thl:-60 snl:70 thr:10 snr:40 sq:0.92 x:0.16", Ease.Snap),
                K(2f, STAND, "pitch:16 torso:42 head:14 ual:-52,0,-4 uar:-52,0,4 fal:-6 far:-6 thl:-60 snl:70 thr:10 snr:40 sq:0.92 x:0.16"),
                K(3f, STAND, "", Ease.InOut));
            Move("slide",
                K(0, CROUCH, ""),
                K(0.6f, CROUCH, "pitch:-20 torso:0 sq:0.9", Ease.Out),
                K(1f, AIR, "pitch:-62 y:-0.62 torso:20 head:30 thr:-30 snr:6 ftr:30 thl:-70 snl:110 ual:60,0,-30 uar:40,0,30 fal:-30 far:-30", Ease.Snap),
                K(2f, AIR, "pitch:-60 y:-0.62 torso:20 head:30 thr:-28 snr:8 ftr:30 thl:-72 snl:112 ual:58,0,-30 uar:38,0,30 fal:-30 far:-30"),
                K(2.6f, CROUCH, "pitch:-10 sq:0.92", Ease.InOut),
                K(3f, CROUCH, "", Ease.InOut));

            // ---------------------------------------------------------------- throws, specials, supers
            Move("throw",
                K(0, STAND, ""),
                K(0.5f, STAND, "torso:-4 ual:-60,0,-50 uar:-60,0,50 fal:-60 far:-60 x:-0.05", Ease.Out),
                K(1f, STAND, "pitch:10 torso:22 ual:-84,0,14 uar:-84,0,-14 fal:-24 far:-24 x:0.22 thl:-50 snl:52 thr:34 snr:14 sq:1.03", Ease.Snap),
                K(2f, STAND, "pitch:10 torso:22 ual:-82,0,18 uar:-82,0,-18 fal:-40 far:-40 x:0.22 thl:-50 snl:52 thr:34 snr:14"),
                K(2.5f, STAND, "pitch:14 torso:30 ual:-60,0,10 uar:-60,0,-10 fal:-70 far:-70 x:0.26 thl:-52 snl:56 thr:34 snr:16 sq:0.96"),
                K(3f, STAND, "", Ease.InOut));
            Move("command_grab",
                K(0, STAND, ""),
                K(0.6f, STAND, "pitch:-6 torso:-10 ual:-80,0,-70 uar:-80,0,70 fal:-40 far:-40 sq:1.06 x:-0.06", Ease.Out),
                K(1f, STAND, "pitch:16 torso:30 ual:-86,0,20 uar:-86,0,-20 fal:-30 far:-30 x:0.30 thl:-60 snl:60 thr:40 snr:12 sq:0.97", Ease.Snap),
                K(2f, STAND, "pitch:16 torso:30 ual:-84,0,24 uar:-84,0,-24 fal:-44 far:-44 x:0.30 thl:-60 snl:60 thr:40 snr:12"),
                K(2.4f, STAND, "pitch:20 torso:38 ual:-50,0,10 uar:-50,0,-10 fal:-80 far:-80 x:0.32 sq:0.94"),
                K(3f, STAND, "", Ease.InOut));
            Move("run_grab",
                K(0, STAND, ""),
                K(0.25f, STAND, "pitch:24 torso:20 ual:-70,0,-40 uar:-70,0,40 fal:-50 far:-50 thl:-60 snl:60 thr:44 snr:30", Ease.Snap),
                K(0.5f, STAND, "pitch:24 torso:20 ual:-76,0,-44 uar:-76,0,44 fal:-44 far:-44 thl:36 snl:50 thr:-56 snr:60"),
                K(0.75f, STAND, "pitch:24 torso:20 ual:-70,0,-40 uar:-70,0,40 fal:-50 far:-50 thl:-60 snl:60 thr:44 snr:30"),
                K(1f, STAND, "pitch:18 torso:30 ual:-86,0,20 uar:-86,0,-20 fal:-30 far:-30 x:0.20 thl:-60 snl:60 thr:40 snr:12", Ease.Snap),
                K(2f, STAND, "pitch:18 torso:30 ual:-84,0,24 uar:-84,0,-24 fal:-44 far:-44 x:0.20 thl:-60 snl:60 thr:40 snr:12"),
                K(3f, STAND, "", Ease.InOut));
            Move("fireball",
                K(0, STAND, ""),
                K(0.45f, STAND, "pitch:-6 torso:0,50,0 hips:0,20,0 uar:30,0,30 far:-100 ual:30,0,-30 fal:-100 x:-0.10 sq:0.95", Ease.Out),
                K(0.85f, STAND, "pitch:-8 torso:-2,56,0 hips:0,22,0 uar:36,0,30 far:-104 ual:36,0,-30 fal:-104 x:-0.12 sq:0.93"),
                K(1f, STAND, "pitch:10 torso:16,-30,0 hips:0,-34,0 uar:-86,0,-12 far:-6 ual:-80,0,12 fal:-10 x:0.20 thl:-46 snl:50 thr:34 snr:10 sq:1.05", Ease.Snap),
                K(2.2f, STAND, "pitch:8 torso:14,-28,0 hips:0,-32,0 uar:-84,0,-12 far:-10 ual:-78,0,12 fal:-14 x:0.18 thl:-44 snl:48 thr:32 snr:12", Ease.Overshoot),
                K(3f, STAND, "", Ease.InOut));
            Alias("cast", "fireball");
            Move("laser",
                K(0, STAND, ""),
                K(0.6f, STAND, "torso:0,30,0 uar:-40,0,10 far:-120 ual:-60,0,-10 fal:-90 x:-0.05", Ease.Out),
                K(1f, STAND, "pitch:-4 torso:6,-50,0 hips:0,-40,0 uar:-90,0,-6 far:0 ual:-84,0,30 fal:-70 thl:-36 snl:40 thr:28 snr:14 x:0.04", Ease.Snap),
                K(1.3f, STAND, "pitch:-10 torso:2,-50,0 hips:0,-40,0 uar:-96,0,-6 far:-8 ual:-84,0,30 fal:-70 thl:-36 snl:40 thr:28 snr:14 x:-0.04", Ease.Snap),
                K(2.4f, STAND, "pitch:-4 torso:6,-48,0 hips:0,-40,0 uar:-88,0,-6 far:-4 ual:-80,0,30 fal:-74 thl:-36 snl:40 thr:28 snr:14"),
                K(3f, STAND, "", Ease.InOut));
            Move("arc_shot",
                K(0, STAND, ""),
                K(0.6f, STAND, "pitch:-4 torso:4,30,0 uar:-20,0,10 far:-130 sq:0.95", Ease.Out),
                K(1f, STAND, "pitch:-16 torso:-14,-40,0 hips:0,-30,0 head:-20,30,0 uar:-140,0,-6 far:0 ual:-40,0,-30 fal:-90 thl:-30 snl:44 thr:26 snr:20 sq:1.03", Ease.Snap),
                K(2.3f, STAND, "pitch:-12 torso:-10,-38,0 hips:0,-30,0 head:-16,30,0 uar:-134,0,-6 far:-8 ual:-40,0,-30 fal:-90 thl:-30 snl:44 thr:26 snr:20"),
                K(3f, STAND, "", Ease.InOut));
            Move("uppercut",
                K(0, STAND, ""),
                K(0.7f, CROUCH, "torso:30,44,0 uar:44,0,30 far:-80 sq:0.82", Ease.Snap),
                K(1f, AIR, "pitch:-8 torso:-16,-50,0 head:-24,40,0 uar:-172,0,-6 far:-12 ual:14,0,-34 fal:-106 thl:-70 snl:100 thr:6 snr:10 sq:1.16 yaw:-30", Ease.Snap),
                K(2f, AIR, "pitch:-12 torso:-18,-60,0 head:-26,40,0 uar:-178,0,-6 far:-6 ual:16,0,-34 fal:-106 thl:-76 snl:104 thr:8 snr:10 sq:1.08 yaw:-70"),
                K(2.6f, AIR, "pitch:0 yaw:-20 torso:6 uar:-90,0,10 far:-60"),
                K(3f, AIR, "", Ease.InOut));
            Move("dash_strike",
                K(0, STAND, ""),
                K(0.3f, STAND, "pitch:-8 torso:-2,50,0 uar:34,0,36 far:-110 ual:-70,0,-20 fal:-60 sq:0.92 x:-0.10", Ease.Out),
                K(0.9f, STAND, "pitch:30 torso:20,30,0 uar:40,0,30 far:-100 ual:-60,0,-20 fal:-80 thl:-64 snl:66 thr:50 snr:30 sq:1.08", Ease.Snap),
                K(1f, STAND, "pitch:22 torso:24,-64,0 hips:0,-50,0 uar:-98,0,-14 far:0 ual:30,0,-30 fal:-100 thl:-60 snl:62 thr:48 snr:8 x:0.30 sq:1.08", Ease.Snap),
                K(2f, STAND, "pitch:20 torso:24,-66,0 hips:0,-52,0 uar:-100,0,-14 far:0 ual:32,0,-30 fal:-100 thl:-60 snl:62 thr:48 snr:8 x:0.30", Ease.Overshoot),
                K(3f, STAND, "", Ease.InOut));
            Move("charge",
                K(0, STAND, ""),
                K(0.35f, STAND, "pitch:-10 torso:-6,30,0 ual:-20,0,-30 uar:-20,0,30 fal:-120 far:-120 sq:0.9 x:-0.12", Ease.Out),
                K(0.9f, STAND, "pitch:30 torso:24,-40,0 hips:0,-40,0 shl:0,0,10 ual:-50,0,30 fal:-110 uar:30,0,30 far:-90 thl:-64 snl:66 thr:50 snr:30 sq:1.05", Ease.Snap),
                K(1f, STAND, "pitch:34 torso:28,-56,0 hips:0,-50,0 ual:-60,0,36 fal:-100 uar:40,0,30 far:-80 thl:-60 snl:62 thr:52 snr:10 x:0.26 sq:1.08", Ease.Snap),
                K(2f, STAND, "pitch:32 torso:28,-58,0 hips:0,-50,0 ual:-60,0,36 fal:-100 uar:40,0,30 far:-80 thl:36 snl:50 thr:-56 snr:60 x:0.26"),
                K(3f, STAND, "", Ease.InOut));
            Move("spin_kick",
                K(0, AIR, "g:1"),
                K(0.6f, AIR, "torso:10,40,0 thr:-60 snr:100 ual:-60,0,-50 uar:-50,0,50 sq:0.92 yaw:40", Ease.Out),
                K(1f, AIR, "pitch:-14 torso:-4,20,0 thr:-92 snr:4 ftr:30 thl:-14 snl:100 ual:-80,0,-70 uar:-60,0,70 fal:-20 far:-20 yaw:-120 sq:1.04", Ease.Snap),
                K(1.5f, AIR, "pitch:-14 torso:-4,20,0 thr:-92 snr:4 ftr:30 thl:-14 snl:100 ual:-80,0,-70 uar:-60,0,70 fal:-20 far:-20 yaw:-480", Ease.Linear),
                K(2f, AIR, "pitch:-14 torso:-4,20,0 thr:-96 snr:0 ftr:30 thl:-14 snl:100 ual:-80,0,-70 uar:-60,0,70 fal:-20 far:-20 yaw:-840", Ease.Linear),
                K(2.5f, AIR, "yaw:-1060 thr:-50 snr:80", Ease.Out),
                K(3f, AIR, "yaw:-1080", Ease.InOut));
            Move("slam",
                K(0, STAND, ""),
                K(0.6f, STAND, "pitch:-14 torso:-26 ual:-170,0,-16 uar:-170,0,16 fal:-30 far:-30 y:0.25 g:0 thl:-50 snl:90 thr:-30 snr:80 sq:1.1", Ease.Out),
                K(0.9f, STAND, "pitch:-16 torso:-30 ual:-178,0,-16 uar:-178,0,16 fal:-20 far:-20 y:0.36 g:0 thl:-56 snl:96 thr:-36 snr:86 sq:1.12"),
                K(1f, CROUCH, "pitch:10 torso:44 head:10 ual:-40,0,-10 uar:-40,0,10 fal:-10 far:-10 sq:0.78", Ease.Snap),
                K(2.2f, CROUCH, "pitch:8 torso:40 head:10 ual:-36,0,-10 uar:-36,0,10 fal:-14 far:-14 sq:0.9", Ease.Overshoot),
                K(3f, STAND, "", Ease.InOut));
            Move("stomp",
                K(0, STAND, ""),
                K(0.7f, STAND, "pitch:-8 torso:-8,10,0 thr:-96 snr:100 ual:-80,0,-40 uar:-90,0,40 fal:-60 far:-60 sq:1.06", Ease.Out),
                K(1f, STAND, "pitch:8 torso:26 thr:-40 snr:30 thl:-30 snl:60 ual:10,0,-40 uar:20,0,40 fal:-30 far:-30 sq:0.84 x:0.12", Ease.Snap),
                K(2f, STAND, "pitch:6 torso:22 thr:-38 snr:30 thl:-30 snl:56 ual:6,0,-36 uar:14,0,36 fal:-34 far:-34 sq:0.94 x:0.12", Ease.Overshoot),
                K(3f, STAND, "", Ease.InOut));
            Move("teleport",
                K(0, STAND, ""),
                K(0.9f, CROUCH, "sq:0.55 torso:40 head:30 ual:-20,0,30 uar:-20,0,-30 fal:-130 far:-130", Ease.Out),
                K(1f, CROUCH, "sq:1.5 torso:10", Ease.Snap),
                K(2f, CROUCH, "sq:0.7 torso:30", Ease.Snap),
                K(3f, STAND, "", Ease.Overshoot));
            Move("counter",
                K(0, STAND, ""),
                K(0.8f, STAND, "pitch:-4 torso:-4,-30,0 hips:0,-34,0 ual:-70,0,30 fal:-100 uar:-10,0,30 far:-130 head:4,40,0 thl:-34 snl:44 thr:26 snr:30 sq:0.96", Ease.Snap),
                K(2f, STAND, "pitch:-5 torso:-5,-32,0 hips:0,-34,0 ual:-72,0,30 fal:-98 uar:-12,0,30 far:-128 head:4,40,0 thl:-34 snl:44 thr:26 snr:30 sq:0.96"),
                K(3f, STAND, "", Ease.InOut));
            Move("feint",
                K(0, STAND, ""),
                K(0.6f, STAND, "pitch:8 torso:10,30,0 uar:10,0,30 far:-130 x:0.06 sq:0.95", Ease.Snap),
                K(1.5f, STAND, "pitch:-6 torso:-4,-10,0 x:-0.04 sq:1.03", Ease.Snap),
                K(3f, STAND, "", Ease.InOut));
            Move("command",
                K(0, STAND, ""),
                K(0.6f, STAND, "torso:-4,30,0 uar:-150,0,10 far:-90 head:-10,20,0", Ease.Out),
                K(1f, STAND, "pitch:6 torso:10,-40,0 hips:0,-30,0 uar:-84,0,-10 far:-2 har:0,0,0 ual:-10,0,-30 fal:-120 x:0.08 sq:1.03", Ease.Snap),
                K(2.2f, STAND, "pitch:5 torso:9,-38,0 hips:0,-30,0 uar:-82,0,-10 far:-6 ual:-10,0,-30 fal:-118 x:0.07", Ease.Overshoot),
                K(3f, STAND, "", Ease.InOut));
            Move("super",
                K(0, STAND, ""),
                K(0.3f, STAND, "pitch:-10 torso:-10,60,0 hips:0,26,0 uar:40,0,40 far:-110 ual:40,0,-40 fal:-110 x:-0.16 sq:0.9 thl:-10 snl:26 thr:34 snr:46", Ease.Snap),
                K(0.9f, STAND, "pitch:-12 torso:-12,64,0 hips:0,28,0 uar:46,0,40 far:-114 ual:46,0,-40 fal:-114 x:-0.18 sq:0.88 thl:-10 snl:26 thr:34 snr:46"),
                K(1f, STAND, "pitch:8 torso:14,-20,0 hips:0,-24,0 uar:-88,0,-14 far:-4 ual:-84,0,14 fal:-6 x:0.16 thl:-50 snl:56 thr:40 snr:10 sq:1.08", Ease.Snap),
                K(1.5f, STAND, "pitch:4 torso:10,-20,0 hips:0,-24,0 uar:-90,0,-14 far:-2 ual:-86,0,14 fal:-4 x:0.08 thl:-48 snl:56 thr:40 snr:12 sq:1.02"),
                K(2f, STAND, "pitch:6 torso:12,-20,0 hips:0,-24,0 uar:-88,0,-14 far:-4 ual:-84,0,14 fal:-6 x:0.10 thl:-50 snl:56 thr:40 snr:10 sq:1.04"),
                K(2.4f, STAND, "pitch:2 torso:20,-10,0 uar:-50,0,-6 far:-40 ual:-46,0,6 fal:-40 sq:0.96"),
                K(3f, STAND, "", Ease.InOut));

            // ---------------------------------------------------------------- universal moves
            Move("parry",
                K(0, STAND, ""),
                K(1f, STAND, "pitch:4 torso:6,-44,0 hips:0,-30,0 ual:-96,0,40 fal:-80,0,0 uar:-30,0,24 far:-130 head:0,40,0 x:0.06 sq:1.04", Ease.Snap),
                K(1.6f, STAND, "pitch:4 torso:6,-46,0 hips:0,-30,0 ual:-100,0,44 fal:-76 uar:-30,0,24 far:-130 head:0,40,0 x:0.06"),
                K(2.4f, STAND, "pitch:2 torso:8,-20,0 ual:-70,0,10 fal:-60 x:0.03"),
                K(3f, STAND, "", Ease.InOut));
            Move("emp",
                K(0, STAND, ""),
                K(0.7f, CROUCH, "torso:40 head:30 ual:-20,0,40 uar:-20,0,-40 fal:-130 far:-130 sq:0.8", Ease.Out),
                K(1f, STAND, "pitch:-6 torso:-16 head:-24 ual:-110,0,-80 uar:-110,0,80 fal:-10 far:-10 thl:-30,0,-14 snl:20 thr:-30,0,14 snr:20 sq:1.14", Ease.Snap),
                K(2f, STAND, "pitch:-6 torso:-14 head:-22 ual:-104,0,-84 uar:-104,0,84 fal:-14 far:-14 thl:-30,0,-14 snl:20 thr:-30,0,14 snr:20 sq:1.06", Ease.Overshoot),
                K(3f, STAND, "", Ease.InOut));
            Move("grapple",
                K(0, STAND, ""),
                K(0.6f, STAND, "pitch:-6 torso:0,50,0 uar:20,0,30 far:-120 ual:-70,0,-10 fal:-70 x:-0.08", Ease.Out),
                K(1f, STAND, "pitch:6 torso:12,-56,0 hips:0,-44,0 uar:-90,0,-6 far:0 ual:0,0,-26 fal:-110 thl:-44 snl:46 thr:32 snr:12 x:0.12 sq:1.03", Ease.Snap),
                K(2f, STAND, "pitch:5 torso:12,-54,0 hips:0,-44,0 uar:-90,0,-6 far:-4 ual:0,0,-26 fal:-110 thl:-44 snl:46 thr:32 snr:12 x:0.12"),
                K(2.4f, STAND, "pitch:-8 torso:-4,20,0 uar:-30,0,10 far:-120 x:-0.04", Ease.Snap),
                K(3f, STAND, "", Ease.InOut));
            Move("deploy",
                K(0, STAND, ""),
                K(0.6f, CROUCH, "torso:36 head:20 uar:-50,0,-10 far:-40 ual:-50,0,10 fal:-40", Ease.Out),
                K(1f, CROUCH, "torso:44 head:24 uar:-70,0,-10 far:-10 ual:-70,0,10 fal:-10 x:0.06", Ease.Snap),
                K(2f, CROUCH, "torso:40 head:20 uar:-64,0,-10 far:-20 ual:-64,0,10 fal:-20 x:0.05"),
                K(3f, STAND, "", Ease.InOut));
            Move("chain_finisher",
                K(0, STAND, ""),
                K(0.6f, CROUCH, "torso:30,50,0 uar:50,0,30 far:-70 ual:-70,0,-20 sq:0.84 pitch:8", Ease.Out),
                K(1f, STAND, "pitch:-10 torso:-18,-60,0 hips:0,-40,0 head:-20,40,0 uar:-160,0,-10 far:-10 ual:20,0,-36 fal:-100 thl:-80 snl:96 thr:6 snr:8 y:0.14 g:0 sq:1.14 x:0.14", Ease.Snap),
                K(2f, STAND, "pitch:-12 torso:-20,-66,0 hips:0,-42,0 head:-22,40,0 uar:-166,0,-10 far:-6 ual:22,0,-36 fal:-100 thl:-84 snl:100 thr:8 snr:8 y:0.20 g:0 sq:1.08 x:0.14", Ease.Overshoot),
                K(2.6f, STAND, "torso:0,-20,0 uar:-90,0,0 far:-70 sq:0.94"),
                K(3f, STAND, "", Ease.InOut));
        }

        /// <summary>Additive stance offsets per robot for personality (applied on top of every clip).</summary>
        public static Pose RobotStance(string robotId)
        {
            var p = new Pose();
            p.Squash = 0f; p.Ground = 0f;   // additive pose: only Rot is used
            switch (robotId)
            {
                case "crusher": p.Apply("torso:10 head:-6 ual:0,0,-16 uar:0,0,16 fal:14 far:14 thl:0,0,-8 thr:0,0,8 ftl:0 ftr:0"); break;
                case "signal": p.Apply("torso:-6 head:4 ual:6,0,0 uar:-10,0,0 far:18 ftl:0 ftr:0"); break;
                case "hive": p.Apply("torso:4 ual:0,0,-6 uar:0,0,6 head:0,0,6 ftl:0 ftr:0"); break;
                case "bulwark": p.Apply("torso:6 head:-4 ual:-14,0,-12 fal:-10 uar:0,0,14 thl:0,0,-10 thr:0,0,10 ftl:0 ftr:0"); break;
                case "glitch": p.Apply("torso:14 head:-12 ual:10,0,-4 uar:-12,0,6 far:20 thl:-8 snl:10 thr:-6 snr:10 ftl:-2 ftr:-4"); break;
                default: p.Apply("ftl:0 ftr:0"); break;
            }
            return p;
        }
    }
}
