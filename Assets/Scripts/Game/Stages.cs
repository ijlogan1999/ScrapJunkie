using System.Collections.Generic;
using UnityEngine;
using ScrapCircuit.Sim;
using SimEventType = ScrapCircuit.Sim.EventType;

namespace ScrapCircuit.Game
{
    /// <summary>A built stage: scenery plus its moving elements. Fighters stand on the plane z = 0; the camera
    /// sits at negative z, so scenery is placed at positive z in layers.</summary>
    public sealed class StageView
    {
        public GameObject Root;
        public int Index;
        internal readonly List<Mover> Movers = new List<Mover>();
        internal readonly List<Material> Pulsers = new List<Material>();
        internal readonly List<Color> PulseColors = new List<Color>();
        float time, excite;

        internal sealed class Mover
        {
            public Transform T, ArmL, ArmR;
            public int Kind;                 // 0 crane swing, 1 crowd bot, 2 cloud drift, 3 slow bob, 4 spin, 5 spotlight sweep
            public Vector3 Home;
            public float Phase, Speed, Amount;
        }

        public void HandleEvent(SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.Hit: if (e.A >= 2) excite = Mathf.Max(excite, 0.6f); break;
                case SimEventType.ThrowHit: case SimEventType.WallSplat: case SimEventType.Parry: excite = Mathf.Max(excite, 0.8f); break;
                case SimEventType.SuperFlash: case SimEventType.KO: excite = 1.5f; break;
            }
        }

        public void Update(float dt)
        {
            time += dt;
            excite = Mathf.MoveTowards(excite, 0f, dt * 0.5f);
            for (int i = 0; i < Movers.Count; i++)
            {
                Mover m = Movers[i];
                if (m.T == null) continue;
                float t = time * m.Speed + m.Phase;
                switch (m.Kind)
                {
                    case 0: m.T.localRotation = Quaternion.Euler(0f, Mathf.Sin(t) * m.Amount, 0f); break;
                    case 1:
                    {
                        float hype = 1f + excite * 2.5f;
                        float hop = Mathf.Abs(Mathf.Sin(t * (1f + excite))) * m.Amount * hype;
                        m.T.localPosition = m.Home + new Vector3(0f, hop, 0f);
                        float wave = Mathf.Sin(t * 2.3f) * 35f * hype;
                        if (m.ArmL != null) m.ArmL.localRotation = Quaternion.Euler(-150f + wave, 0f, 0f);
                        if (m.ArmR != null) m.ArmR.localRotation = Quaternion.Euler(-150f - wave, 0f, 0f);
                        break;
                    }
                    case 2:
                    {
                        Vector3 p = m.Home;
                        p.x = Mathf.Repeat(m.Home.x + time * m.Speed + 60f, 120f) - 60f;
                        m.T.localPosition = p;
                        break;
                    }
                    case 3: m.T.localPosition = m.Home + new Vector3(0f, Mathf.Sin(t) * m.Amount, 0f); break;
                    case 4: m.T.localRotation = Quaternion.Euler(0f, t * m.Amount, 0f); break;
                    case 5: m.T.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t) * m.Amount); break;
                }
            }
            for (int i = 0; i < Pulsers.Count; i++)
            {
                float k = 0.65f + 0.35f * Mathf.Sin(time * 3f + i * 1.7f) + excite * 0.5f;
                Color c = PulseColors[i] * k; c.a = PulseColors[i].a;
                Pulsers[i].SetColor(Mats.ColorId, c);
            }
        }
    }

    /// <summary>Builds the two stages from the Prop_* models (with primitive fallbacks) and procedural layers.</summary>
    public static class StageBuilder
    {
        public static readonly string[] Names = { "SUN-BAKED SCRAPYARD", "NEON CIRCUIT ARENA" };
        public static readonly string[] Blurbs =
        {
            "Blue sky, hot sand and giant junk robots.",
            "A roaring robot crowd under neon lights."
        };
        public static readonly Color[] Tints = { new Color(1f, 0.72f, 0.2f), new Color(0.75f, 0.25f, 1f) };

        static Color C(float r, float g, float b, float a = 1f) { return new Color(r, g, b, a); }

        public static StageView Build(int stage, Transform parent, Camera cam)
        {
            var view = new StageView { Index = stage };
            view.Root = new GameObject(stage == 1 ? "Stage_Arena" : "Stage_Scrapyard");
            view.Root.transform.SetParent(parent, false);
            if (stage == 1) BuildArena(view, cam); else BuildScrapyard(view, cam);
            return view;
        }

        // ------------------------------------------------------------ helpers

        static GameObject Prop(StageView v, string model, Vector3 pos, float yaw, float scale, Color fallback, Vector3 fallbackSize)
        {
            GameObject prefab = Resources.Load<GameObject>("Models/" + model);
            GameObject go;
            if (prefab != null)
            {
                go = Object.Instantiate(prefab, v.Root.transform, false);
                Mats.Toonify(go, null, 0.03f * Mathf.Max(1f, scale), true);
                go.transform.localScale = go.transform.localScale * scale;
            }
            else
            {
                go = MeshUtil.Primitive(PrimitiveType.Cube, model, v.Root.transform, Vector3.zero, fallbackSize * scale, Mats.SharedToon(fallback, 0f, 0.04f));
                pos += new Vector3(0f, fallbackSize.y * scale * 0.5f, 0f);
            }
            go.name = model;
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return go;
        }

        static GameObject Layer(StageView v, string name, float z, float y, float w, float h, Color top, Color bottom, int queue, Texture2D tex = null, bool additive = false)
        {
            Material m = Mats.NewSprite(tex != null ? tex : ProcTex.White, additive, queue);
            GameObject q = MeshUtil.QuadObject(name, v.Root.transform, w, h, top, bottom, m);
            q.transform.localPosition = new Vector3(0f, y, z);
            return q;
        }

        static GameObject Glow(StageView v, string name, Vector3 pos, float size, Color col, bool pulse)
        {
            Material m = Mats.NewSprite(ProcTex.SoftCircle, true, 2950);
            m.SetColor(Mats.ColorId, col);
            GameObject q = MeshUtil.QuadObject(name, v.Root.transform, size, size, Color.white, Color.white, m);
            q.transform.localPosition = pos - new Vector3(0f, size * 0.5f, 0f);
            if (pulse) { v.Pulsers.Add(m); v.PulseColors.Add(col); }
            return q;
        }

        static void Ground(StageView v, Color top, Color side, Color stripe)
        {
            MeshUtil.Primitive(PrimitiveType.Cube, "Ground", v.Root.transform, new Vector3(0f, -0.5f, 6f), new Vector3(90f, 1f, 30f), Mats.SharedToon(top, 0f, 0f));
            MeshUtil.Primitive(PrimitiveType.Cube, "GroundFront", v.Root.transform, new Vector3(0f, -1.6f, -3.2f), new Vector3(90f, 3f, 0.4f), Mats.SharedToon(side, 0f, 0f));
            // lane stripes at the walls and a center mark so spacing reads
            for (int i = -1; i <= 1; i++)
                MeshUtil.Primitive(PrimitiveType.Cube, "Stripe", v.Root.transform, new Vector3(i * 7.4f, 0.005f, 0.4f), new Vector3(i == 0 ? 0.12f : 0.3f, 0.02f, 4.5f), Mats.SharedToon(stripe, 0f, 0f));
        }

        static void Camera(Camera cam, Color bg)
        {
            if (cam == null) return;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;
        }

        // ------------------------------------------------------------ scrapyard

        static void BuildScrapyard(StageView v, Camera cam)
        {
            Camera(cam, C(0.25f, 0.62f, 1f));
            Mats.SetLight(new Vector3(-0.45f, 0.8f, -0.45f), C(1f, 0.96f, 0.85f), C(0.55f, 0.6f, 0.8f));
            Layer(v, "Sky", 120f, -30f, 500f, 170f, C(0.10f, 0.42f, 0.98f), C(0.75f, 0.93f, 1f), 1000);
            Glow(v, "Sun", new Vector3(-34f, 44f, 118f), 46f, C(1f, 0.95f, 0.6f, 1f), false);
            Glow(v, "SunCore", new Vector3(-34f, 44f, 117f), 16f, C(1.6f, 1.5f, 1.1f, 1f), false);

            // clouds
            for (int i = 0; i < 7; i++)
            {
                float h = ProcTex.Hash(i * 3.1f), h2 = ProcTex.Hash(i * 7.7f + 1f);
                Material m = Mats.NewSprite(ProcTex.SoftCircle, false, 1010);
                m.SetColor(Mats.ColorId, C(1f, 1f, 1f, 0.9f));
                GameObject c = MeshUtil.QuadObject("Cloud", v.Root.transform, 22f + h * 16f, 5f + h2 * 4f, Color.white, Color.white, m);
                var home = new Vector3(-60f + i * 17f, 22f + h2 * 16f, 100f - h * 20f);
                c.transform.localPosition = home;
                v.Movers.Add(new StageView.Mover { T = c.transform, Kind = 2, Home = home, Speed = 0.4f + h * 0.5f });
            }

            // distant mesas and scrap hills (flat color layers for depth)
            Layer(v, "Mesa", 70f, -2f, 260f, 16f, C(0.98f, 0.62f, 0.36f), C(0.95f, 0.50f, 0.30f), 1020, ProcTex.White);
            Layer(v, "Dunes", 42f, -2f, 200f, 7f, C(1f, 0.78f, 0.40f), C(0.98f, 0.66f, 0.30f), 1030);

            Ground(v, C(0.98f, 0.80f, 0.45f), C(0.80f, 0.52f, 0.25f), C(1f, 0.93f, 0.70f));

            Prop(v, "Prop_JunkRobotA", new Vector3(-13f, 0f, 22f), 160f, 1f, C(0.9f, 0.45f, 0.2f), new Vector3(8f, 14f, 6f));
            Prop(v, "Prop_JunkRobotB", new Vector3(14f, 0f, 27f), 205f, 1f, C(0.2f, 0.7f, 0.75f), new Vector3(8f, 17f, 6f));
            GameObject crane = Prop(v, "Prop_Crane", new Vector3(1f, 0f, 16f), 180f, 1f, C(1f, 0.8f, 0.1f), new Vector3(2f, 13f, 2f));
            Transform arm = MeshUtil.FindDeep(crane.transform, "Crane_Arm");
            if (arm != null) v.Movers.Add(new StageView.Mover { T = arm, Kind = 0, Speed = 0.25f, Amount = 22f });

            Prop(v, "Prop_ScrapPile", new Vector3(-7.5f, 0f, 8f), 200f, 1.2f, C(0.6f, 0.5f, 0.45f), new Vector3(5f, 3f, 4f));
            Prop(v, "Prop_ScrapPile", new Vector3(9.5f, 0f, 10f), 130f, 1.5f, C(0.6f, 0.5f, 0.45f), new Vector3(5f, 3f, 4f));
            Prop(v, "Prop_ScrapPile", new Vector3(22f, 0f, 14f), 20f, 1.8f, C(0.6f, 0.5f, 0.45f), new Vector3(5f, 3f, 4f));
            Prop(v, "Prop_ScrapPile", new Vector3(-24f, 0f, 13f), 300f, 1.7f, C(0.6f, 0.5f, 0.45f), new Vector3(5f, 3f, 4f));
            Prop(v, "Prop_CarStack", new Vector3(-16f, 0f, 9f), 170f, 1f, C(0.2f, 0.6f, 0.9f), new Vector3(6f, 4f, 3f));
            Prop(v, "Prop_CarStack", new Vector3(17f, 0f, 8f), 190f, 1f, C(0.9f, 0.3f, 0.3f), new Vector3(6f, 4f, 3f));
            Prop(v, "Prop_CarStack", new Vector3(4.5f, 0f, 11f), 184f, 0.9f, C(0.3f, 0.8f, 0.4f), new Vector3(6f, 4f, 3f));
            for (int i = -6; i <= 6; i++)
                Prop(v, "Prop_Fence", new Vector3(i * 4.24f, 0f, 5.2f), 180f, 1f, C(0.55f, 0.6f, 0.65f), new Vector3(4.2f, 3f, 0.2f));

            // heat haze band near the horizon
            Layer(v, "Haze", 40f, 0f, 200f, 5f, C(1f, 0.9f, 0.7f, 0f), C(1f, 0.9f, 0.7f, 0.55f), 2900);
        }

        // ------------------------------------------------------------ neon arena

        static void BuildArena(StageView v, Camera cam)
        {
            Camera(cam, C(0.10f, 0.05f, 0.26f));
            Mats.SetLight(new Vector3(-0.3f, 0.85f, -0.5f), C(1f, 0.95f, 1f), C(0.50f, 0.42f, 0.85f));
            Layer(v, "Sky", 120f, -30f, 500f, 170f, C(0.07f, 0.03f, 0.22f), C(0.55f, 0.16f, 0.75f), 1000);
            Layer(v, "Dots", 110f, 0f, 320f, 60f, C(1f, 0.4f, 0.9f, 0.0f), C(1f, 0.4f, 0.9f, 0.35f), 1005, ProcTex.Halftone);

            Ground(v, C(0.20f, 0.22f, 0.50f), C(0.10f, 0.10f, 0.30f), C(0.2f, 1f, 1f));
            // glowing ring floor panels
            for (int i = -3; i <= 3; i++)
            {
                Color col = i % 2 == 0 ? C(0.2f, 1f, 1f) : C(1f, 0.3f, 0.8f);
                MeshUtil.Primitive(PrimitiveType.Cube, "Panel", v.Root.transform, new Vector3(i * 4.6f, 0.004f, 3.6f), new Vector3(3.6f, 0.02f, 0.25f), Mats.SharedToon(col, 2.2f, 0f));
            }

            Prop(v, "Prop_Jumbotron", new Vector3(0f, 3.5f, 24f), 180f, 1.3f, C(0.2f, 0.2f, 0.35f), new Vector3(11f, 8f, 1f));
            Glow(v, "JumboGlow", new Vector3(0f, 16f, 23f), 26f, C(0.3f, 0.9f, 1f, 0.5f), true);

            for (int i = -3; i <= 3; i++)
            {
                float x = i * 10f;
                Prop(v, "Prop_ArenaStand", new Vector3(x, 0f, 12.5f), 180f, 1f, C(0.25f, 0.2f, 0.5f), new Vector3(10f, 6f, 6f));
                // five rows of spectators per stand segment
                for (int r = 0; r < 5; r++)
                {
                    for (int k = 0; k < 6; k++)
                    {
                        float h = ProcTex.Hash(i * 31f + r * 7f + k * 1.3f);
                        var home = new Vector3(x - 4.1f + k * 1.64f + (r % 2) * 0.5f, 0.55f + r * 1.18f, 9.9f + r * 1.2f);
                        Color body = Color.HSVToRGB(Mathf.Repeat(h * 5.3f, 1f), 0.75f, 1f);
                        GameObject bot = CrowdBot(v, home, body);
                        Transform armL = MeshUtil.FindDeep(bot.transform, "Arm_L"), armR = MeshUtil.FindDeep(bot.transform, "Arm_R");
                        v.Movers.Add(new StageView.Mover { T = bot.transform, ArmL = armL, ArmR = armR, Kind = 1, Home = home, Phase = h * 20f, Speed = 2.5f + h * 2f, Amount = 0.10f + h * 0.08f });
                    }
                }
            }

            for (int s = -1; s <= 1; s += 2)
            {
                for (int k = 0; k < 2; k++)
                {
                    var p = new Vector3(s * (9.5f + k * 11f), 0f, 7.2f + k * 1.2f);
                    Prop(v, "Prop_ArenaPylon", p, 180f, 1f, C(0.3f, 0.3f, 0.5f), new Vector3(1.5f, 8.9f, 1.5f));
                    Glow(v, "PylonGlow", p + new Vector3(0f, 9.5f, -0.5f), 9f, k == 0 ? C(0.2f, 1f, 1f, 0.8f) : C(1f, 0.3f, 0.85f, 0.8f), true);
                }
            }

            // sweeping spotlights
            for (int i = 0; i < 4; i++)
            {
                Material m = Mats.NewSprite(ProcTex.SoftCircle, true, 2940);
                Color col = i % 2 == 0 ? C(0.3f, 0.9f, 1f, 0.22f) : C(1f, 0.4f, 0.9f, 0.22f);
                m.SetColor(Mats.ColorId, col);
                var pivot = new GameObject("Spot").transform;
                pivot.SetParent(v.Root.transform, false);
                pivot.localPosition = new Vector3(-18f + i * 12f, 24f, 20f);
                GameObject q = MeshUtil.QuadObject("Beam", pivot, 5f, 30f, Color.white, Color.white, m);
                q.transform.localPosition = new Vector3(0f, -30f, 0f);
                v.Movers.Add(new StageView.Mover { T = pivot, Kind = 5, Phase = i * 1.9f, Speed = 0.5f + i * 0.07f, Amount = 28f });
                v.Pulsers.Add(m); v.PulseColors.Add(col);
            }
        }

        static GameObject CrowdBot(StageView v, Vector3 pos, Color body)
        {
            GameObject prefab = Resources.Load<GameObject>("Models/Prop_CrowdBot");
            GameObject go;
            if (prefab != null)
            {
                go = Object.Instantiate(prefab, v.Root.transform, false);
                Mats.Toonify(go, new[] { body, new Color(0.15f, 0.14f, 0.25f), new Color(1f, 1f, 0.6f) }, 0.02f, true);
            }
            else
            {
                go = new GameObject("CrowdBot");
                go.transform.SetParent(v.Root.transform, false);
                MeshUtil.Primitive(PrimitiveType.Capsule, "Body", go.transform, new Vector3(0f, 0.7f, 0f), new Vector3(0.7f, 0.7f, 0.6f), Mats.SharedToon(body, 0f, 0.02f));
            }
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            return go;
        }
    }
}
