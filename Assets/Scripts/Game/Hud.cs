using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ScrapCircuit.Sim;
using SimEventType = ScrapCircuit.Sim.EventType;

namespace ScrapCircuit.Game
{
    /// <summary>
    /// In-match HUD built in code: health bars with delayed drain, meter, round pips, timer, combo counter, upgrade
    /// icons, special slots (locked ones greyed out), banners, comic onomatopoeia popups, speed lines, the super
    /// panel and the upgrade card picker.
    /// </summary>
    public sealed class Hud
    {
        sealed class Side
        {
            public Image Health, Drain, Meter, MeterGlow;
            public Text Name, MeterText, Combo, ComboDamage, Stats;
            public Image[] Pips;
            public Image[] SlotBg = new Image[4];
            public Text[] SlotText = new Text[4];
            public RectTransform Icons, ComboRoot;
            public float DrainValue = 1f, ComboShow, ComboPunch;
            public uint ShownUpgrades = 0xffffffff; public int ShownUnlocks = -1;
            public int LastCombo, ShownReady = -1;
        }

        sealed class Popup
        {
            public RectTransform Rt; public Text Label; public Image Burst;
            public float Age, Life; public Vector3 World; public Vector2 Drift; public float Scale, Tilt;
        }

        readonly MatchRunner match;
        readonly GameSim sim;
        public readonly RectTransform Root;
        readonly Side[] sides = { new Side(), new Side() };
        readonly Text timer;
        readonly RectTransform bannerRt; readonly Text banner; readonly Text bannerSub;
        float bannerAge = 99f, bannerLife = 1f;
        readonly List<Popup> popups = new List<Popup>();
        readonly RectTransform popupLayer;
        readonly Image speedLines, flash;
        float speedAlpha, flashAlpha;
        readonly RectTransform superPanel; readonly Text superName; readonly Image superLines; readonly CanvasGroup superGroup;
        float superTime;
        int lastTimerSecond = -1;

        // card picker
        /// <summary>Set false to hide the built-in card picker (when a custom one is shown instead).</summary>
        public bool ShowCardPicker = true;
        readonly RectTransform cardRoot; readonly CanvasGroup cardGroup;
        readonly RectTransform[] cards = new RectTransform[3];
        readonly Text cardHeader, cardTimer;
        int cardsBuiltFor = -1;

        static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);

        public Hud(MatchRunner m, RectTransform uiRoot)
        {
            match = m; sim = m.Sim;
            Root = UiKit.Fill("Hud", uiRoot);

            speedLines = UiKit.AddImage(UiKit.Fill("SpeedLines", Root), new Color(1f, 1f, 1f, 0f), ProcTex.SpeedLinesSprite);
            popupLayer = UiKit.Fill("Popups", Root);

            for (int p = 0; p < 2; p++) BuildSide(p);

            Image timerBg = UiKit.Image("TimerBg", Root, TopCenter, TopCenter, new Vector2(0f, -28f), new Vector2(150f, 130f), UiKit.Yellow, ProcTex.HexSprite);
            timer = UiKit.Label("Timer", timerBg.transform, Center, Center, new Vector2(0f, 4f), new Vector2(150f, 100f), "99", 76, Color.white);

            bannerRt = UiKit.Rect("Banner", Root, Center, Center, new Vector2(0f, 120f), new Vector2(1600f, 300f));
            banner = UiKit.Label("Text", bannerRt, Center, Center, Vector2.zero, new Vector2(1600f, 220f), "", 190, UiKit.Yellow);
            bannerSub = UiKit.Label("Sub", bannerRt, Center, Center, new Vector2(0f, -150f), new Vector2(1600f, 80f), "", 64, Color.white);
            bannerRt.gameObject.SetActive(false);

            // Super cinematic panel: a skewed comic band with speed lines and the move name.
            superPanel = UiKit.Rect("SuperPanel", Root, Center, Center, new Vector2(0f, -300f), new Vector2(2400f, 240f));
            superPanel.localRotation = Quaternion.Euler(0f, 0f, -6f);
            UiKit.AddImage(UiKit.Fill("Ink", superPanel), UiKit.Ink);
            RectTransform inner = UiKit.Rect("Inner", superPanel, Center, Center, Vector2.zero, new Vector2(2400f, 210f));
            UiKit.AddImage(inner, UiKit.Yellow);
            superLines = UiKit.AddImage(UiKit.Fill("Lines", inner), new Color(1f, 1f, 1f, 0.55f), ProcTex.HLinesSprite);
            superLines.type = Image.Type.Tiled;
            superName = UiKit.Label("Name", superPanel, Center, Center, Vector2.zero, new Vector2(1800f, 200f), "", 150, Color.white);
            superGroup = UiKit.Group(superPanel.gameObject);
            superGroup.alpha = 0f;

            flash = UiKit.AddImage(UiKit.Fill("Flash", Root), new Color(1f, 1f, 1f, 0f));

            // Card picker
            cardRoot = UiKit.Fill("CardPicker", Root);
            cardGroup = UiKit.Group(cardRoot.gameObject);
            UiKit.AddImage(UiKit.Fill("Dim", cardRoot), new Color(0.05f, 0.04f, 0.1f, 0.72f));
            cardHeader = UiKit.Label("Header", cardRoot, TopCenter, TopCenter, new Vector2(0f, -70f), new Vector2(1700f, 120f), "", 92, UiKit.Yellow);
            cardTimer = UiKit.Label("Timer", cardRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(1500f, 70f), "", 52, Color.white);
            cardRoot.gameObject.SetActive(false);
        }

        void BuildSide(int p)
        {
            Side s = sides[p];
            float dir = p == 0 ? -1f : 1f;                      // which way this side extends from the center
            Vector2 inner = new Vector2(p == 0 ? 1f : 0f, 1f);    // pivot at the edge nearest the timer
            RobotDef robot = sim.Robot(p);
            Color sig = RobotLook.FighterColor(sim, p);

            // Health
            Image frame = UiKit.Panel("HealthFrame" + p, Root, TopCenter, inner, new Vector2(dir * 86f, -48f), new Vector2(800f, 64f), UiKit.Ink);
            frame.rectTransform.localRotation = Quaternion.Euler(0f, 0f, dir * 1.2f);
            RectTransform bar = UiKit.Rect("Bar", frame.transform, Center, Center, Vector2.zero, new Vector2(776f, 40f));
            UiKit.AddImage(UiKit.Fill("Back", bar), new Color(0.2f, 0.12f, 0.2f, 1f));
            s.Drain = Filled(UiKit.Fill("Drain", bar), UiKit.Red, p);
            s.Health = Filled(UiKit.Fill("Health", bar), UiKit.Yellow, p);
            Image dots = UiKit.AddImage(UiKit.Fill("Dots", bar), new Color(1f, 1f, 1f, 0.16f), ProcTex.AsSprite(ProcTex.Halftone));
            dots.type = Image.Type.Tiled;
            string title = p == 0 ? match.Setup.Title0 : match.Setup.Title1;
            s.Name = UiKit.Label("Name", frame.transform, new Vector2(p == 0 ? 0f : 1f, 0f), new Vector2(p == 0 ? 0f : 1f, 1f),
                new Vector2(-dir * 14f, -2f), new Vector2(500f, 50f), string.IsNullOrEmpty(title) ? robot.Name : title, 44, sig,
                p == 0 ? TextAnchor.UpperLeft : TextAnchor.UpperRight);

            // Round pips
            int rounds = sim.RoundsToWin;
            s.Pips = new Image[rounds];
            for (int i = 0; i < rounds; i++)
            {
                Image ring = UiKit.Image("Pip", frame.transform, new Vector2(p == 0 ? 1f : 0f, 0f), Center,
                    new Vector2(dir * (26f + i * 40f) + (p == 0 ? -0f : 0f), -24f), new Vector2(34f, 34f), UiKit.Ink, ProcTex.DiscSprite);
                s.Pips[i] = UiKit.Image("Fill", ring.transform, Center, Center, Vector2.zero, new Vector2(24f, 24f), UiKit.Grey, ProcTex.DiscSprite);
            }

            // Meter (bottom corner)
            Vector2 corner = new Vector2(p == 0 ? 0f : 1f, 0f);
            Image mFrame = UiKit.Panel("MeterFrame" + p, Root, corner, corner, new Vector2(-dir * 50f, 40f), new Vector2(520f, 50f), UiKit.Ink);
            RectTransform mBar = UiKit.Rect("Bar", mFrame.transform, Center, Center, Vector2.zero, new Vector2(498f, 28f));
            UiKit.AddImage(UiKit.Fill("Back", mBar), new Color(0.12f, 0.12f, 0.2f, 1f));
            s.Meter = Filled(UiKit.Fill("Fill", mBar), UiKit.Cyan, 1 - p);
            s.MeterGlow = UiKit.AddImage(UiKit.Fill("Glow", mBar), new Color(1f, 1f, 1f, 0f));
            s.MeterText = UiKit.Label("Text", mFrame.transform, Center, Center, new Vector2(0f, 1f), new Vector2(498f, 40f), "", 30, Color.white);

            // Special slots
            for (int n = 0; n < 4; n++)
            {
                float x = -dir * (50f + n * 128f);
                Image bg = UiKit.Panel("Slot" + n, Root, corner, corner, new Vector2(x, 100f), new Vector2(120f, 54f), UiKit.Yellow);
                s.SlotBg[n] = bg;
                s.SlotText[n] = UiKit.Label("T", bg.transform, Center, Center, new Vector2(0f, 1f), new Vector2(120f, 50f), UiKit.SpecialInput(n + 1), 32, Color.white);
            }

            // Upgrade icons
            s.Icons = UiKit.Rect("Icons" + p, Root, corner, corner, new Vector2(-dir * 50f, 164f), new Vector2(520f, 70f));

            // Stat totals of the installed body parts
            s.Stats = UiKit.Label("Stats" + p, Root, corner, corner, new Vector2(-dir * 50f, 240f), new Vector2(820f, 34f), "", 26, Color.white,
                p == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);

            // Combo counter (shown on the attacker's side)
            Vector2 mid = new Vector2(p == 0 ? 0f : 1f, 0.5f);
            s.ComboRoot = UiKit.Rect("Combo" + p, Root, mid, mid, new Vector2(-dir * 70f, 150f), new Vector2(420f, 200f));
            s.ComboRoot.localRotation = Quaternion.Euler(0f, 0f, -dir * 5f);
            TextAnchor align = p == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            s.Combo = UiKit.Label("Hits", s.ComboRoot, Center, Center, new Vector2(0f, 30f), new Vector2(420f, 120f), "", 110, UiKit.Yellow, align);
            s.ComboDamage = UiKit.Label("Dmg", s.ComboRoot, Center, Center, new Vector2(0f, -50f), new Vector2(420f, 50f), "", 40, Color.white, align);
            s.ComboRoot.gameObject.SetActive(false);
        }

        static Image Filled(RectTransform rt, Color color, int originRight)
        {
            Image img = UiKit.AddImage(rt, color);
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = originRight == 0 ? (int)Image.OriginHorizontal.Right : (int)Image.OriginHorizontal.Left;
            img.fillAmount = 1f;
            return img;
        }

        // ------------------------------------------------------------ public effects API

        /// <summary>Big center-screen announcement ("ROUND 1", "FIGHT!", "K.O.!").</summary>
        readonly int[] statBuf = new int[Stat.Count];

        /// <summary>Both fighters are SCRAPPER, so a winner is named by who controls it (or its arcade title).</summary>
        string WinnerName(int p)
        {
            string title = p == 0 ? match.Setup.Title0 : match.Setup.Title1;
            if (!string.IsNullOrEmpty(title)) return title;
            if (p == 1 && match.Setup.Mode != MatchMode.Versus) return "CPU";
            return "PLAYER " + (p + 1);
        }

        public void Banner(string text, Color color, float seconds, string sub = "")
        {
            banner.text = text; banner.color = color; bannerSub.text = sub;
            bannerAge = 0f; bannerLife = seconds;
            bannerRt.gameObject.SetActive(true);
        }

        /// <summary>Comic onomatopoeia popup at a world position.</summary>
        public void PopupText(Vector3 world, string text, Color color, float scale)
        {
            Popup pop = null;
            for (int i = 0; i < popups.Count; i++) if (popups[i].Age >= popups[i].Life) { pop = popups[i]; break; }
            if (pop == null)
            {
                if (popups.Count >= 14) return;
                pop = new Popup();
                pop.Rt = UiKit.Rect("Popup", popupLayer, Vector2.zero, Center, Vector2.zero, new Vector2(400f, 200f));
                pop.Burst = UiKit.Image("Burst", pop.Rt, Center, Center, Vector2.zero, new Vector2(360f, 260f), Color.white, ProcTex.BurstSprite);
                pop.Label = UiKit.Label("Text", pop.Rt, Center, Center, new Vector2(0f, 4f), new Vector2(400f, 160f), "", 88, Color.white);
                popups.Add(pop);
            }
            pop.Label.text = text; pop.Label.color = color;
            pop.Burst.color = Color.Lerp(color, Color.white, 0.75f);
            pop.World = world + new Vector3(Random.Range(-0.25f, 0.25f), Random.Range(0.3f, 0.7f), 0f);
            pop.Drift = new Vector2(Random.Range(-40f, 40f), Random.Range(40f, 90f));
            pop.Age = 0f; pop.Life = 0.55f + 0.1f * scale; pop.Scale = scale; pop.Tilt = Random.Range(-14f, 14f);
            pop.Rt.gameObject.SetActive(true);
            pop.Rt.SetAsLastSibling();
        }

        public void SpeedLines(float strength) { speedAlpha = Mathf.Max(speedAlpha, strength); }
        public void ScreenFlash(float strength) { flashAlpha = Mathf.Max(flashAlpha, strength); }

        /// <summary>Shows the comic panel band with a move name for the given time (super cinematics).</summary>
        public void SuperPanel(string name, Color color, float seconds)
        {
            superName.text = name.ToUpperInvariant() + "!";
            superPanel.GetChild(1).GetComponent<Image>().color = color;
            superTime = seconds;
        }

        // ------------------------------------------------------------ events

        static readonly string[][] HitWords =
        {
            new[] { "TINK!", "PAK!", "TAK!" },
            new[] { "CLANK!", "BONK!", "WHAK!" },
            new[] { "KRAK!", "WHAM!", "KLONG!" },
            new[] { "BZZT!", "ZAP!", "KRAKOOM!" },
            new[] { "THOOM!", "KABOOM!", "KRAK-A-THOOM!" }
        };

        public void HandleEvent(SimEvent e)
        {
            int p = Mathf.Clamp(e.Player, 0, 1);
            Vector3 at = MatchRunner.ToWorld(e.X, e.Y);
            Vector3 chest = match.Robots[p].Chest;
            switch (e.Type)
            {
                case SimEventType.RoundStart:
                    Banner("ROUND " + e.A, UiKit.Yellow, 1.1f, sim.Robot(0).Name + "  VS  " + sim.Robot(1).Name);
                    break;
                case SimEventType.Fight: Banner("FIGHT!", UiKit.Red, 0.8f); SpeedLines(0.8f); break;
                case SimEventType.Hit:
                {
                    int lvl = Mathf.Clamp(e.A, 0, 4);
                    string[] words = HitWords[lvl];
                    Color c = lvl >= 3 ? match.PlayerColor(1 - p) : lvl == 2 ? UiKit.Red : lvl == 1 ? UiKit.Orange : UiKit.Yellow;
                    PopupText(at.sqrMagnitude > 0.01f ? at : chest, words[Random.Range(0, words.Length)], c, 0.55f + 0.2f * lvl);
                    if (lvl >= 2) SpeedLines(0.25f + 0.15f * lvl);
                    if (lvl >= 4) ScreenFlash(0.35f);
                    break;
                }
                case SimEventType.Block: if (e.A >= 2) PopupText(chest, "TING!", UiKit.Cyan, 0.55f); break;
                case SimEventType.ArmorHit: PopupText(chest, "ARMOR!", UiKit.Orange, 0.7f); break;
                case SimEventType.Parry: PopupText(chest, "PARRY!", UiKit.Cyan, 1f); SpeedLines(0.6f); break;
                case SimEventType.Counter: PopupText(chest, "COUNTER!", UiKit.Magenta, 1f); SpeedLines(0.6f); break;
                case SimEventType.Tech: PopupText(chest, "TECH!", Color.white, 0.8f); break;
                case SimEventType.ThrowHit: PopupText(chest, "SLAM!", UiKit.Red, 1.1f); SpeedLines(0.5f); break;
                case SimEventType.WallSplat: PopupText(chest, "SPLAT!", UiKit.Orange, 1.1f); SpeedLines(0.6f); break;
                case SimEventType.ActorHit: PopupText(chest, "ZAP!", match.PlayerColor(1 - p), 0.7f); break;
                case SimEventType.Dash:
                case SimEventType.AirDash: SpeedLines(0.18f); break;
                case SimEventType.SuperFlash:
                {
                    MoveDef mv = e.A >= 0 && e.A < sim.Data.Moves.Count ? sim.Data.Moves[e.A] : null;
                    SuperPanel((sim.S.F[p].SuperTier == SuperTier.Light ? "LIGHT " : sim.S.F[p].SuperTier == SuperTier.Medium ? "MEDIUM " : "")
                        + (mv != null && !string.IsNullOrEmpty(mv.Name) ? mv.Name : "SUPER"), RobotLook.FighterColor(sim, p),
                        Mathf.Max(0.5f, sim.S.M.SuperFreeze / 60f + 0.2f));
                    ScreenFlash(0.7f); SpeedLines(1f);
                    break;
                }
                case SimEventType.KO:
                    Banner(e.Player == 2 ? "DOUBLE K.O.!" : "K.O.!", UiKit.Red, 2.2f);
                    ScreenFlash(0.9f); SpeedLines(1f);
                    break;
                case SimEventType.TimeUp: Banner("TIME UP!", UiKit.Orange, 1.6f); break;
                case SimEventType.RoundEnd:
                    if (e.Player == 2) Banner("DRAW!", Color.white, 1.4f);
                    else
                    {
                        bool perfect = sim.S.F[e.Player].Health >= sim.Robot(e.Player).Health;
                        Banner(WinnerName(e.Player) + " WINS!", RobotLook.FighterColor(sim, e.Player), 1.4f, perfect ? "PERFECT!" : "");
                        if (perfect) match.App.Audio.Play("perfect", 1f, 0f);
                    }
                    break;
                case SimEventType.MatchEnd:
                    Banner(WinnerName(p) + " TAKES THE MATCH!", UiKit.Yellow, 4f, UiKit.PathName(sim.Data, sim.S.F[p].Path));
                    break;
                case SimEventType.ComboEnd:
                    sides[1 - p].ComboShow = Mathf.Min(sides[1 - p].ComboShow, 0.9f);
                    break;
            }
        }

        // ------------------------------------------------------------ per-frame

        public void Update(float dt)
        {
            for (int p = 0; p < 2; p++) UpdateSide(p, dt);

            int seconds = Mathf.CeilToInt(sim.S.M.RoundTimer / 60f);
            if (match.Setup.Mode == MatchMode.Training) { timer.text = "--"; timer.color = Color.white; }
            else
            {
                timer.text = seconds.ToString();
                timer.color = seconds <= 10 ? UiKit.Red : Color.white;
                if (seconds != lastTimerSecond)
                {
                    if (seconds <= 10 && seconds > 0 && sim.S.M.Phase == Phase.Fight && lastTimerSecond >= 0) match.App.Audio.PlayUi("timer_tick");
                    lastTimerSecond = seconds;
                }
            }

            // Banner: punch in, hold, fade.
            if (bannerRt.gameObject.activeSelf)
            {
                bannerAge += dt;
                float k = bannerAge / bannerLife;
                if (k >= 1f) bannerRt.gameObject.SetActive(false);
                else
                {
                    float punch = bannerAge < 0.12f ? Mathf.Lerp(2.4f, 1f, Clip.Shape(Ease.Snap, bannerAge / 0.12f)) : 1f + 0.03f * Mathf.Sin(bannerAge * 20f);
                    bannerRt.localScale = Vector3.one * punch;
                    bannerRt.localRotation = Quaternion.Euler(0f, 0f, -4f);
                    float a = k > 0.8f ? 1f - (k - 0.8f) / 0.2f : 1f;
                    UiKit.SetAlpha(banner, a); UiKit.SetAlpha(bannerSub, a);
                }
            }

            // Popups
            for (int i = 0; i < popups.Count; i++)
            {
                Popup pop = popups[i];
                if (pop.Age >= pop.Life) continue;
                pop.Age += dt;
                if (pop.Age >= pop.Life) { pop.Rt.gameObject.SetActive(false); continue; }
                float k = pop.Age / pop.Life;
                Vector2 pos = match.Camera.WorldToCanvas(pop.World) + pop.Drift * k;
                pop.Rt.anchoredPosition = pos;
                float sc = pop.Scale * (pop.Age < 0.08f ? Mathf.Lerp(0.2f, 1.25f, pop.Age / 0.08f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((pop.Age - 0.08f) / 0.1f)));
                pop.Rt.localScale = Vector3.one * sc;
                pop.Rt.localRotation = Quaternion.Euler(0f, 0f, pop.Tilt);
                float a = k > 0.7f ? 1f - (k - 0.7f) / 0.3f : 1f;
                UiKit.SetAlpha(pop.Label, a); UiKit.SetAlpha(pop.Burst, a * 0.95f);
            }

            speedAlpha = Mathf.MoveTowards(speedAlpha, 0f, dt * 2.6f);
            UiKit.SetAlpha(speedLines, Mathf.Clamp01(speedAlpha) * 0.75f);
            speedLines.rectTransform.localScale = Vector3.one * (1.15f + 0.1f * Mathf.Sin(Time.unscaledTime * 50f));
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, dt * 3.5f);
            UiKit.SetAlpha(flash, flashAlpha);

            superTime -= dt;
            superGroup.alpha = Mathf.MoveTowards(superGroup.alpha, superTime > 0f ? 1f : 0f, dt * 8f);
            if (superGroup.alpha > 0f)
            {
                superPanel.anchoredPosition = new Vector2((1f - superGroup.alpha) * -600f, -300f);
                superLines.rectTransform.anchoredPosition = new Vector2(Mathf.Repeat(Time.unscaledTime * 1800f, 256f), 0f);
                superName.rectTransform.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(Time.unscaledTime * 30f));
            }

            UpdateCards(dt);
        }

        void UpdateSide(int p, float dt)
        {
            Side s = sides[p];
            FighterState f = sim.S.F[p];
            RobotDef robot = sim.Robot(p);
            float hp = Mathf.Clamp01(f.Health / (float)robot.Health);
            s.Health.fillAmount = hp;
            s.Health.color = hp > 0.5f ? UiKit.Yellow : hp > 0.25f ? UiKit.Orange : Color.Lerp(UiKit.Red, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 14f));
            // The red bar waits while the fighter is still being comboed, then drains.
            bool comboed = f.ComboHits > 0;
            if (s.DrainValue < hp) s.DrainValue = hp;
            else if (!comboed) s.DrainValue = Mathf.MoveTowards(s.DrainValue, hp, dt * 0.6f);
            s.Drain.fillAmount = s.DrainValue;

            for (int i = 0; i < s.Pips.Length; i++) s.Pips[i].color = i < f.Wins ? UiKit.Yellow : UiKit.Grey;

            float meter = f.Meter / (float)sim.T.MeterMax;
            s.Meter.fillAmount = meter;
            bool full = meter >= 1f;
            s.Meter.color = full ? Color.Lerp(UiKit.Yellow, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f)) : UiKit.Cyan;
            // Which supers the meter can pay for right now (rebuilt only when that changes).
            int ready = (full ? 1 : 0)
                | (f.SuperLightP1 > 0 && f.Meter >= sim.T.SuperLightCost ? 2 : 0)
                | (f.SuperMedP1 > 0 && f.Meter >= sim.T.SuperMedCost ? 4 : 0);
            if (ready != s.ShownReady)
            {
                s.ShownReady = ready;
                s.MeterText.text = ready == 0 ? "" : ((ready & 1) != 0 ? "SUPER L+M+H" : "")
                    + ((ready & 4) != 0 ? ((ready & 1) != 0 ? "   " : "") + "MED L+M+H+S" : "")
                    + ((ready & 2) != 0 ? ((ready & 5) != 0 ? "   " : "") + "LIGHT L+H+S" : "");
                s.MeterText.fontSize = (ready & (ready - 1)) != 0 ? 20 : 30;
            }

            int buildKey = f.Sp1 + f.Sp2 * 257 + f.Sp3 * 66049 + f.Sp4 * 16974593 + f.PathP1 * 7
                + f.PartHead * 3 + f.PartArms * 331 + f.PartChest * 109561 + f.PartLegs * 36264691;
            if (buildKey != s.ShownUnlocks)
            {
                s.ShownUnlocks = buildKey;
                Color pathColor = RobotLook.FighterColor(sim, p);
                for (int n = 1; n <= 4; n++)
                {
                    bool unlocked = f.Unlocked(n);
                    s.SlotBg[n - 1].color = unlocked ? pathColor : new Color(0.4f, 0.4f, 0.45f, 0.55f);
                    s.SlotText[n - 1].color = unlocked ? Color.white : new Color(0.7f, 0.7f, 0.75f, 0.6f);
                    s.SlotText[n - 1].text = UiKit.SpecialInput(n);
                }
                // The name plate shows the path once one is chosen: "SCRAPPER  /  GRAPPLER".
                string title = p == 0 ? match.Setup.Title0 : match.Setup.Title1;
                string path = UiKit.PathName(sim.Data, f.Path);
                s.Name.text = !string.IsNullOrEmpty(title) ? title : path.Length > 0 ? robot.Name + "  /  " + path : robot.Name;
                s.Name.color = pathColor;
                statBuf[0] = f.StSpeed; statBuf[1] = f.StPower; statBuf[2] = f.StArmor; statBuf[3] = f.StWeight; statBuf[4] = f.StCharge;
                s.Stats.text = RobotLook.StatLine(statBuf);
            }

            if (f.Upgrades != s.ShownUpgrades)
            {
                s.ShownUpgrades = f.Upgrades;
                for (int i = s.Icons.childCount - 1; i >= 0; i--) Object.Destroy(s.Icons.GetChild(i).gameObject);
                int k = 0;
                float dir = p == 0 ? 1f : -1f;
                Vector2 anchor = new Vector2(p == 0 ? 0f : 1f, 0.5f);
                for (int u = 0; u < (int)Upgrade.Count; u++)
                {
                    if (!f.Has((Upgrade)u)) continue;
                    UiKit.CardIcon(s.Icons, sim.Data, u, anchor, new Vector2(dir * (34f + k * 72f), 0f), 68f);
                    k++;
                }
            }

            // Combo counter: hits taken by the OTHER fighter are shown on this side.
            FighterState victim = sim.S.F[1 - p];
            if (victim.ComboHits >= 2)
            {
                if (victim.ComboHits != s.LastCombo) s.ComboPunch = 1f;
                s.LastCombo = victim.ComboHits;
                s.ComboShow = 1.6f;
                s.Combo.text = victim.ComboHits + " HITS";
                s.ComboDamage.text = victim.ComboDamage + " DAMAGE";
            }
            else if (victim.ComboHits == 0) s.LastCombo = 0;
            s.ComboShow -= dt;
            s.ComboPunch = Mathf.MoveTowards(s.ComboPunch, 0f, dt * 7f);
            bool show = s.ComboShow > 0f;
            if (s.ComboRoot.gameObject.activeSelf != show) s.ComboRoot.gameObject.SetActive(show);
            if (show)
            {
                s.ComboRoot.localScale = Vector3.one * (1f + 0.35f * s.ComboPunch);
                float a = Mathf.Clamp01(s.ComboShow / 0.3f);
                UiKit.SetAlpha(s.Combo, a); UiKit.SetAlpha(s.ComboDamage, a);
            }
        }

        // ------------------------------------------------------------ card picker

        void UpdateCards(float dt)
        {
            MatchState ms = sim.S.M;
            bool show = ShowCardPicker && ms.Phase == Phase.CardPick;
            if (!show)
            {
                if (cardRoot.gameObject.activeSelf) { cardRoot.gameObject.SetActive(false); cardsBuiltFor = -1; }
                return;
            }
            int key = ms.Round * 4 + ms.Picker;
            if (cardsBuiltFor != key) { BuildCards(ms); cardsBuiltFor = key; cardGroup.alpha = 0f; }
            if (!cardRoot.gameObject.activeSelf) cardRoot.gameObject.SetActive(true);
            cardGroup.alpha = Mathf.MoveTowards(cardGroup.alpha, 1f, dt * 5f);
            cardTimer.text = "LEFT / RIGHT TO CHOOSE    L TO CONFIRM    " + Mathf.CeilToInt(ms.PhaseTimer / 60f);
            for (int i = 0; i < ms.OfferCount && i < cards.Length; i++)
            {
                if (cards[i] == null) continue;
                bool sel = i == ms.Cursor;
                float target = sel ? 1.1f : 0.92f;
                float sc = Mathf.Lerp(cards[i].localScale.x, target, 1f - Mathf.Exp(-dt * 16f));
                cards[i].localScale = Vector3.one * sc;
                float tilt = (i - 1) * -3f + (sel ? Mathf.Sin(Time.unscaledTime * 5f) * 1.5f : 0f);
                cards[i].localRotation = Quaternion.Euler(0f, 0f, tilt);
                cards[i].anchoredPosition = new Vector2((i - (ms.OfferCount - 1) * 0.5f) * 500f, sel ? 20f : -20f);
                var group = UiKit.Group(cards[i].gameObject);
                group.alpha = sel ? 1f : 0.75f;
            }
        }

        void BuildCards(MatchState ms)
        {
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i] != null) Object.Destroy(cards[i].gameObject);
                cards[i] = null;
            }
            int picker = Mathf.Clamp(ms.Picker, 0, 1);
            int myPath = sim.S.F[picker].Path;
            GameData data = sim.Data;
            cardHeader.text = "PLAYER " + (picker + 1) + (myPath < 0 ? ": CHOOSE YOUR CORE" : ": BOLT ON A PART");
            cardHeader.color = myPath < 0 ? UiKit.Yellow : RobotLook.PathColor(data, myPath);
            for (int i = 0; i < ms.OfferCount && i < cards.Length; i++)
            {
                int id = ms.Offer(i);
                CardDef def = data.Card(id);
                bool unlock = def != null && def.IsSpecial;
                string category = def != null ? (def.Category ?? "") : "";
                int cardPath = def != null ? def.Path : -1;
                Color tint = RobotLook.PathColor(data, cardPath);
                string pathName = UiKit.PathName(data, cardPath);
                RectTransform card = UiKit.Rect("Card" + i, cardRoot, Center, Center, Vector2.zero, new Vector2(440f, 680f));
                UiKit.AddImage(card, UiKit.Paper, ProcTex.PanelSprite, true);
                Image top = UiKit.Image("Top", card, TopCenter, TopCenter, new Vector2(0f, -14f), new Vector2(412f, 250f), tint, ProcTex.RoundSprite, true);
                Image dots = UiKit.AddImage(UiKit.Fill("Dots", top.transform), new Color(1f, 1f, 1f, 0.35f), ProcTex.HalftoneFadeSprite);
                dots.raycastTarget = false;
                UiKit.CardIcon(top.transform, data, id, Center, new Vector2(0f, 10f), 190f);
                UiKit.Label("Cat", card, TopCenter, TopCenter, new Vector2(0f, -22f), new Vector2(400f, 40f),
                    pathName + " " + RobotLook.BodyNames[Mathf.Clamp(def != null ? def.Body : 0, 0, 3)], 32, Color.white);
                // Torso, arms and legs also bring a super of their type.
                MoveDef partSuper = def != null && def.Body != BodySlot.Head ? UiKit.PathSuper(data, def.Path) : null;
                if (partSuper != null)
                    UiKit.Label("Super", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 140f), new Vector2(430f, 34f),
                        (def.Body == BodySlot.Chest ? "HEAVY SUPER: " : def.Body == BodySlot.Arms ? "LIGHT SUPER: " : "MEDIUM SUPER: ") + partSuper.Name.ToUpperInvariant(),
                        22, UiKit.Magenta, TextAnchor.MiddleCenter, false);
                if (def != null)
                    UiKit.Label("Stats", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 104f), new Vector2(430f, 40f), RobotLook.StatLine(def.Stats), 24, UiKit.Ink, TextAnchor.MiddleCenter, false);
                if (myPath >= 0 && cardPath == myPath)
                {
                    Image tag = UiKit.Image("Mine", card, TopCenter, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(230f, 44f), UiKit.Ink, ProcTex.RoundSprite, true);
                    UiKit.Label("T", tag.transform, Center, Center, new Vector2(0f, 1f), new Vector2(230f, 42f), "MATCHES YOUR CORE", 22, UiKit.Yellow, TextAnchor.MiddleCenter, false);
                }
                UiKit.Label("Name", card, TopCenter, TopCenter, new Vector2(0f, -272f), new Vector2(420f, 70f), UiKit.CardName(data, id).ToUpperInvariant(), 46, UiKit.Ink, TextAnchor.MiddleCenter, false);
                string input = UiKit.CardInput(sim, picker, id);
                if (!string.IsNullOrEmpty(input))
                {
                    Image pill = UiKit.Image("Input", card, TopCenter, TopCenter, new Vector2(0f, -346f), new Vector2(300f, 52f), UiKit.Ink, ProcTex.RoundSprite, true);
                    UiKit.Label("T", pill.transform, Center, Center, new Vector2(0f, 1f), new Vector2(300f, 50f), input.ToUpperInvariant(), 34, UiKit.Yellow, TextAnchor.MiddleCenter, false);
                }
                UiKit.Paragraph("Desc", card, TopCenter, TopCenter, new Vector2(0f, -410f), new Vector2(380f, 120f), UiKit.CardDesc(data, id), 30, UiKit.Ink, TextAnchor.UpperCenter);
                string down = UiKit.CardDownside(data, id);
                if (!string.IsNullOrEmpty(down))
                    UiKit.Paragraph("Down", card, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 22f), new Vector2(380f, 76f), down, 30, UiKit.Red, TextAnchor.LowerCenter);
                cards[i] = card;
            }
        }
    }
}
