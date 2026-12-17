using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Game
{
    // ====================================================================== menu widgets

    public sealed class MenuEntry
    {
        public string Label;
        public Func<string> Value;          // optional right-hand value text
        public Action OnConfirm;            // confirm pressed
        public Action<int> OnAdjust;        // left (-1) / right (+1)
        public Func<Color> Tint;            // optional label color
        public string Hint;                 // shown in the hint line while focused
        internal RectTransform Rt; internal Image Bg; internal Text LabelText, ValueText;
    }

    /// <summary>A vertical, controller-navigable list of comic-style buttons. No EventSystem needed.</summary>
    public sealed class MenuList
    {
        public readonly List<MenuEntry> Items = new List<MenuEntry>();
        public int Index;
        public RectTransform Root;
        public Color Accent = UiKit.Yellow;
        float width, itemHeight; int fontSize;
        float punch;

        public MenuEntry Add(string label, Action onConfirm, Func<string> value = null, Action<int> onAdjust = null, string hint = null)
        {
            var it = new MenuEntry { Label = label, OnConfirm = onConfirm, Value = value, OnAdjust = onAdjust, Hint = hint };
            Items.Add(it);
            return it;
        }

        public void Build(Transform parent, Vector2 anchor, Vector2 pos, float w, float h, int font)
        {
            width = w; itemHeight = h; fontSize = font;
            Root = UiKit.Rect("MenuList", parent, anchor, new Vector2(0.5f, 1f), pos, new Vector2(w, h * Items.Count));
            for (int i = 0; i < Items.Count; i++)
            {
                MenuEntry it = Items[i];
                it.Rt = UiKit.Rect("Item" + i, Root, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -h * (i + 0.5f)), new Vector2(w, h - 8f));
                it.Bg = UiKit.AddImage(it.Rt, UiKit.Paper, ProcTex.PanelSprite, true);
                bool hasValue = it.Value != null;
                it.LabelText = UiKit.Label("Label", it.Rt, new Vector2(hasValue ? 0f : 0.5f, 0.5f), new Vector2(hasValue ? 0f : 0.5f, 0.5f),
                    new Vector2(hasValue ? 28f : 0f, 2f), new Vector2(hasValue ? w * 0.6f : w, h), it.Label, font, Color.white, hasValue ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
                if (hasValue)
                    it.ValueText = UiKit.Label("Value", it.Rt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-28f, 2f), new Vector2(w * 0.5f, h), "", font, UiKit.Yellow, TextAnchor.MiddleRight);
            }
            Refresh();
        }

        public MenuEntry Current { get { return Items.Count > 0 ? Items[Mathf.Clamp(Index, 0, Items.Count - 1)] : null; } }

        /// <summary>Handles navigation. Returns true if the input was used.</summary>
        public bool Update(MenuInput m, AudioSystem audio, float dt)
        {
            punch = Mathf.MoveTowards(punch, 0f, dt * 6f);
            bool used = false;
            if (Items.Count == 0) return false;
            if (m.Up) { Index = (Index + Items.Count - 1) % Items.Count; audio.PlayUi("ui_navigate"); punch = 1f; used = true; }
            else if (m.Down) { Index = (Index + 1) % Items.Count; audio.PlayUi("ui_navigate"); punch = 1f; used = true; }
            MenuEntry it = Items[Index];
            if ((m.Left || m.Right) && it.OnAdjust != null) { it.OnAdjust(m.Right ? 1 : -1); audio.PlayUi("ui_navigate"); punch = 0.6f; used = true; }
            else if (m.Confirm)
            {
                if (it.OnConfirm != null) { audio.PlayUi("ui_select"); it.OnConfirm(); }
                else if (it.OnAdjust != null) { audio.PlayUi("ui_navigate"); it.OnAdjust(1); }
                else audio.PlayUi("ui_error");
                punch = 1f; used = true;
            }
            Refresh();
            return used;
        }

        public void Refresh()
        {
            for (int i = 0; i < Items.Count; i++)
            {
                MenuEntry it = Items[i];
                if (it.Rt == null) continue;
                bool sel = i == Index;
                it.Bg.color = sel ? Accent : new Color(0.16f, 0.15f, 0.26f, 0.92f);
                it.LabelText.text = it.Label;
                it.LabelText.color = it.Tint != null ? it.Tint() : Color.white;
                if (it.ValueText != null)
                {
                    string v = it.Value();
                    it.ValueText.text = it.OnAdjust != null && sel ? "<  " + v + "  >" : v;
                    it.ValueText.color = sel ? Color.white : UiKit.Yellow;
                }
                float s = sel ? 1.06f + punch * 0.06f : 1f;
                it.Rt.localScale = new Vector3(s, s, 1f);
                it.Rt.localRotation = Quaternion.Euler(0f, 0f, sel ? -1.2f : 0f);
            }
        }
    }

    /// <summary>Shared 3D backdrop for menus: camera pose, floor, and up to two preview robots.</summary>
    public static class MenuStage
    {
        static GameObject world;
        static readonly RobotView[] robots = new RobotView[2];
        static readonly string[] robotIds = new string[2];
        static readonly bool[] robotAlt = new bool[2];
        static readonly float[] clipTime = new float[2];
        static readonly string[] clips = { "idle", "idle" };
        static float spin;

        public static void Show(GameApp app, Color background)
        {
            Camera cam = app.MainCamera;
            cam.transform.position = new Vector3(0f, 1.35f, -9.2f);
            cam.transform.rotation = Quaternion.identity;
            cam.fieldOfView = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            Mats.SetLight(new Vector3(-0.45f, 0.75f, -0.5f), new Color(1f, 0.97f, 0.9f), new Color(0.5f, 0.5f, 0.75f));
            if (world == null)
            {
                world = new GameObject("MenuWorld");
                MeshUtil.Primitive(PrimitiveType.Cylinder, "Floor", world.transform, new Vector3(0f, -0.1f, 0.5f), new Vector3(16f, 0.1f, 7f), Mats.SharedToon(new Color(0.2f, 0.18f, 0.36f), 0f, 0f));
            }
            world.SetActive(true);
        }

        public static void Hide()
        {
            SetRobot(0, null, false, 0f, 1);
            SetRobot(1, null, false, 0f, -1);
            if (world != null) world.SetActive(false);
        }

        /// <summary>Shows (or clears with null) a preview robot in slot 0 or 1.</summary>
        public static void SetRobot(int slot, string robotId, bool alt, float x, int facing)
        {
            if (robots[slot] != null && (robotIds[slot] != robotId || robotAlt[slot] != alt))
            {
                robots[slot].Destroy(); robots[slot] = null; robotIds[slot] = null;
            }
            if (robotId == null || world == null) return;
            if (robots[slot] == null)
            {
                robots[slot] = new RobotView(world.transform, robotId, alt, "Preview_" + robotId);
                robotIds[slot] = robotId; robotAlt[slot] = alt;
                clipTime[slot] = 0f;
            }
            robots[slot].Root.transform.position = new Vector3(x, 0f, 0f);
            robots[slot].SetFacing(facing);
        }

        public static void SetClip(int slot, string clip)
        {
            if (clips[slot] != clip) { clips[slot] = clip; clipTime[slot] = 0f; }
        }

        public static void Update(float dt)
        {
            spin += dt;
            for (int i = 0; i < 2; i++)
            {
                if (robots[i] == null) continue;
                clipTime[i] += dt * 60f;
                robots[i].Preview(clips[i], clipTime[i], dt);
            }
        }
    }

    /// <summary>Common pieces of a menu screen: title strip, hint line, backdrop decoration.</summary>
    public abstract class MenuScreenBase : UIScreen
    {
        protected Text Hint;
        protected float Age;

        protected void Header(string title, Color color)
        {
            Image strip = UiKit.Image("Strip", Root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-40f, -40f), new Vector2(980f, 130f), color, ProcTex.PanelSprite, true);
            strip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -2f);
            UiKit.Label("Title", strip.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(90f, 0f), new Vector2(860f, 120f), title, 84, Color.white, TextAnchor.MiddleLeft);
            Image dots = UiKit.Image("Dots", Root, new Vector2(1f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(900f, 500f), new Color(color.r, color.g, color.b, 0.35f), ProcTex.HalftoneFadeSprite);
            dots.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
            dots.rectTransform.pivot = new Vector2(0f, 1f);
            Hint = UiKit.Label("Hint", Root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(1800f, 50f), "", 30, new Color(1f, 1f, 1f, 0.9f));
        }

        protected const string NavHint = "MOVE: W A S D / ARROWS / D-PAD     CONFIRM: L (U, ENTER, PAD X)     BACK: M (I, BACKSPACE, PAD Y)";

        protected MenuInput In { get { return App.Input.MenuAny; } }

        protected void Back()
        {
            App.Audio.PlayUi("ui_back");
            if (App.StackCount > 1) App.Pop();
        }
    }

    // ====================================================================== flow state

    public sealed class ArcadeRun
    {
        public int Robot;
        public int[] Opponents;
        public int Index;
        public int Continues;
    }

    /// <summary>What the player chose on the way to a match, plus helpers that start matches.</summary>
    public static class GameFlow
    {
        public static MatchMode Mode = MatchMode.VersusCpu;
        public static int Robot0, Robot1 = 1, Stage;
        public static ArcadeRun Arcade;

        public static Difficulty CpuLevel(GameApp app, int bonus = 0)
        {
            return (Difficulty)Mathf.Clamp(app.Settings.CpuDifficulty + bonus, 0, 2);
        }

        public static uint NewSeed() { return (uint)(DateTime.Now.Ticks & 0x7fffffff) | 1u; }

        public static MatchSetup BuildSetup(GameApp app)
        {
            var s = new MatchSetup { Robot0 = Robot0, Robot1 = Robot1, Stage = Stage, Mode = Mode, Seed = NewSeed() };
            if (Mode == MatchMode.VersusCpu) s.Input1 = new CpuInput(app.Data, 1, CpuLevel(app), s.Seed ^ 0x5bd1e995u);
            else if (Mode == MatchMode.Training) s.Input1 = new TrainingDummyInput(app, s.Seed ^ 0x5bd1e995u);
            else if (Mode == MatchMode.Arcade && Arcade != null)
            {
                s.Robot0 = Arcade.Robot;
                s.Robot1 = Arcade.Opponents[Arcade.Index];
                s.Stage = Arcade.Index % 2;
                s.Input1 = new CpuInput(app.Data, 1, CpuLevel(app, Arcade.Index >= 4 ? 1 : 0), s.Seed ^ 0x5bd1e995u);
            }
            return s;
        }

        public static void StartMatch(GameApp app)
        {
            MatchSetup setup = BuildSetup(app);
            app.Transition(() => { MenuStage.Hide(); app.SetRoot(new MatchScreen(setup)); });
        }

        public static void StartArcade(GameApp app, int robot)
        {
            int n = app.Data.Robots.Count;
            var order = new List<int>();
            for (int i = 1; i <= n; i++) order.Add((robot + i) % n);     // everyone else in roster order, mirror match last
            Arcade = new ArcadeRun { Robot = robot, Opponents = order.ToArray(), Index = 0 };
            Mode = MatchMode.Arcade;
            app.Transition(() => app.SetRoot(new ArcadeIntroScreen()));
        }

        public static void ToMainMenu(GameApp app)
        {
            Arcade = null;
            app.Transition(() => app.SetRoot(new MainMenuScreen()));
        }

        public static void ToCharacterSelect(GameApp app)
        {
            app.Transition(() => { app.SetRoot(new MainMenuScreen()); app.Push(new ModeSelectScreen()); app.Push(new CharacterSelectScreen()); });
        }
    }

    // ====================================================================== title

    public sealed class TitleScreen : MenuScreenBase
    {
        RectTransform logo; Text press; int demoRobot;
        float swapTimer;

        public override void OnEnter()
        {
            MenuStage.Show(App, new Color(0.13f, 0.45f, 0.95f));
            Image dots = UiKit.Image("Dots", Root, new Vector2(0f, 0f), new Vector2(0f, 0f), Vector2.zero, new Vector2(1100f, 600f), new Color(1f, 0.85f, 0.1f, 0.5f), ProcTex.HalftoneFadeSprite);
            dots.raycastTarget = false;
            Image burst = UiKit.Image("Burst", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-360f, 150f), new Vector2(1250f, 720f), UiKit.Yellow, ProcTex.BurstSprite);
            logo = burst.rectTransform;
            UiKit.Label("Scrap", logo, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-30f, 70f), new Vector2(1100f, 220f), "SCRAP", 230, UiKit.Red).transform.localRotation = Quaternion.Euler(0f, 0f, 4f);
            UiKit.Label("Circuit", logo, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(40f, -110f), new Vector2(1100f, 220f), "CIRCUIT", 190, UiKit.Cyan).transform.localRotation = Quaternion.Euler(0f, 0f, 4f);
            UiKit.Label("Tag", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-360f, -190f), new Vector2(1100f, 60f), "LOSE A ROUND.  BOLT ON AN UPGRADE.  BUILD A MONSTER.", 40, Color.white);
            press = UiKit.Label("Press", Root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(1200f, 80f), "PRESS ANY BUTTON", 64, UiKit.Yellow);
            if (App.LoadError != null)
                UiKit.Label("Error", Root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(1800f, 60f), "DATA ERROR: " + App.LoadError, 30, UiKit.Red);
            demoRobot = (int)(DateTime.Now.Ticks % 6);
            ShowDemo();
        }

        void ShowDemo()
        {
            if (App.Data == null) return;
            demoRobot %= App.Data.Robots.Count;
            MenuStage.SetRobot(0, App.Data.Robots[demoRobot].Id, false, 3.6f, -1);
            MenuStage.SetClip(0, "idle");
        }

        public override void OnResume() { MenuStage.Show(App, new Color(0.13f, 0.45f, 0.95f)); ShowDemo(); }

        public override void OnUpdate(float dt)
        {
            Age += dt; swapTimer += dt;
            MenuStage.Update(dt);
            logo.localScale = Vector3.one * (1f + 0.02f * Mathf.Sin(Age * 3f));
            logo.localRotation = Quaternion.Euler(0f, 0f, -5f + Mathf.Sin(Age * 1.3f));
            UiKit.SetAlpha(press, 0.55f + 0.45f * Mathf.Sin(Age * 5f));
            if (swapTimer > 4f) { swapTimer = 0f; demoRobot++; ShowDemo(); }
            if (App.Data == null) return;
            MenuInput m = In;
            bool any = m.Confirm || m.Start || App.Input.Players[0].AnyPressed || App.Input.Players[1].AnyPressed;
            if (any && Age > 0.4f)
            {
                App.Audio.PlayUi("ui_select");
                App.Transition(() => App.SetRoot(new MainMenuScreen()));
            }
        }
    }

    // ====================================================================== main menu and mode select

    public sealed class MainMenuScreen : MenuScreenBase
    {
        readonly MenuList list = new MenuList();
        int robot;

        public override void OnEnter()
        {
            MenuStage.Show(App, new Color(0.95f, 0.35f, 0.25f));
            Header("SCRAP CIRCUIT", UiKit.Blue);
            list.Add("PLAY", () => App.Push(new ModeSelectScreen()));
            list.Add("SETTINGS", () => App.Push(new SettingsScreen()));
            list.Add("HOW TO PLAY", () => App.Push(new HowToPlayScreen(-1)));
            list.Add("QUIT", Quit);
            list.Build(Root, new Vector2(0f, 0.5f), new Vector2(420f, 230f), 560f, 112f, 60);
            Hint.text = NavHint;
            robot = (int)(DateTime.Now.Ticks % App.Data.Robots.Count);
            ShowRobot();
        }

        void ShowRobot()
        {
            MenuStage.SetRobot(1, null, false, 0f, -1);
            MenuStage.SetRobot(0, App.Data.Robots[robot].Id, false, 2.6f, -1);
            MenuStage.SetClip(0, "idle");
        }

        public override void OnResume() { MenuStage.Show(App, new Color(0.95f, 0.35f, 0.25f)); ShowRobot(); }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public override void OnUpdate(float dt)
        {
            MenuStage.Update(dt);
            MenuInput m = In;
            list.Update(m, App.Audio, dt);
        }
    }

    public sealed class ModeSelectScreen : MenuScreenBase
    {
        readonly MenuList list = new MenuList();
        Text blurb;
        static readonly string[] DiffNames = { "EASY", "NORMAL", "HARD" };
        static readonly string[] Blurbs =
        {
            "Fight the CPU. First to 5 rounds. The loser of each round bolts on an upgrade.",
            "Two players on any mix of keyboard and gamepads.",
            "Beat all six robots in a row.",
            "Practice with a dummy: hitboxes, frame data, input display and every upgrade."
        };

        public override void OnEnter()
        {
            Header("CHOOSE A MODE", UiKit.Red);
            list.Accent = UiKit.Red;
            list.Add("VERSUS CPU", () => Pick(MatchMode.VersusCpu), () => DiffNames[Mathf.Clamp(App.Settings.CpuDifficulty, 0, 2)], AdjustDifficulty);
            list.Add("LOCAL VERSUS", () => Pick(MatchMode.Versus));
            list.Add("ARCADE", () => Pick(MatchMode.Arcade), () => DiffNames[Mathf.Clamp(App.Settings.CpuDifficulty, 0, 2)], AdjustDifficulty);
            list.Add("TRAINING", () => Pick(MatchMode.Training));
            list.Build(Root, new Vector2(0f, 0.5f), new Vector2(470f, 230f), 700f, 112f, 54);
            blurb = UiKit.Paragraph("Blurb", Root, new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(130f, -250f), new Vector2(700f, 160f), "", 36, Color.white);
            Hint.text = NavHint + "     LEFT/RIGHT: CPU DIFFICULTY";
        }

        void AdjustDifficulty(int d)
        {
            App.Settings.CpuDifficulty = (App.Settings.CpuDifficulty + d + 3) % 3;
            App.Settings.Save();
        }

        void Pick(MatchMode mode)
        {
            GameFlow.Mode = mode;
            GameFlow.Arcade = null;
            App.Push(new CharacterSelectScreen());
        }

        public override void OnUpdate(float dt)
        {
            MenuStage.Update(dt);
            MenuInput m = In;
            if (m.Cancel) { Back(); return; }
            list.Update(m, App.Audio, dt);
            blurb.text = Blurbs[Mathf.Clamp(list.Index, 0, Blurbs.Length - 1)];
        }
    }

    // ====================================================================== character select

    public sealed class CharacterSelectScreen : MenuScreenBase
    {
        readonly int[] cursor = new int[2];
        readonly bool[] locked = new bool[2];
        readonly RectTransform[] marker = new RectTransform[2];
        readonly Text[] nameText = new Text[2], infoText = new Text[2], deviceText = new Text[2], readyText = new Text[2];
        RectTransform[] tiles;
        int count;
        bool twoHumans, pickOpponent;
        float lockFlash;

        public override void OnEnter()
        {
            count = App.Data.Robots.Count;
            twoHumans = GameFlow.Mode == MatchMode.Versus;
            pickOpponent = GameFlow.Mode == MatchMode.VersusCpu || GameFlow.Mode == MatchMode.Training;
            cursor[0] = Mathf.Clamp(GameFlow.Robot0, 0, count - 1);
            cursor[1] = Mathf.Clamp(GameFlow.Robot1, 0, count - 1);
            MenuStage.Show(App, new Color(0.16f, 0.14f, 0.34f));
            Header("CHOOSE YOUR ROBOT", UiKit.Purple);

            tiles = new RectTransform[count];
            float tileW = 210f, gap = 18f, total = count * tileW + (count - 1) * gap;
            for (int i = 0; i < count; i++)
            {
                RobotDef r = App.Data.Robots[i];
                Color sig = RobotLook.Signature(r.Id);
                Image tile = UiKit.Panel("Tile" + i, Root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(-total / 2f + tileW / 2f + i * (tileW + gap), 100f), new Vector2(tileW, 150f), sig);
                tiles[i] = tile.rectTransform;
                UiKit.Label("Name", tile.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 14f), new Vector2(tileW, 70f), r.Name, 52, Color.white);
                UiKit.Label("Role", tile.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -36f), new Vector2(tileW, 40f), (r.Role ?? "").ToUpperInvariant(), 24, UiKit.Ink, TextAnchor.MiddleCenter, false);
            }
            for (int p = 0; p < 2; p++)
            {
                Color col = p == 0 ? UiKit.Red : UiKit.Blue;
                Image mk = UiKit.Image("Marker" + p, Root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(120f, 64f), col, ProcTex.PanelSprite, true);
                marker[p] = mk.rectTransform;
                UiKit.Label("T", mk.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(120f, 60f), p == 0 ? "P1" : (twoHumans ? "P2" : "CPU"), 40, Color.white);
                float side = p == 0 ? 0f : 1f; float sx = p == 0 ? 60f : -60f;
                TextAnchor align = p == 0 ? TextAnchor.UpperLeft : TextAnchor.UpperRight;
                nameText[p] = UiKit.Label("Name" + p, Root, new Vector2(side, 1f), new Vector2(side, 1f), new Vector2(sx, -200f), new Vector2(700f, 110f), "", 110, col, align);
                infoText[p] = UiKit.Paragraph("Info" + p, Root, new Vector2(side, 1f), new Vector2(side, 1f), new Vector2(sx, -320f), new Vector2(520f, 330f), "", 28, Color.white, align);
                deviceText[p] = UiKit.Label("Device" + p, Root, new Vector2(side, 0f), new Vector2(side, 0f), new Vector2(sx, 280f), new Vector2(600f, 40f), "", 26, new Color(1f, 1f, 1f, 0.8f), p == 0 ? TextAnchor.LowerLeft : TextAnchor.LowerRight);
                readyText[p] = UiKit.Label("Ready" + p, Root, new Vector2(side, 0.5f), new Vector2(side, 0.5f), new Vector2(p == 0 ? 330f : -330f, -150f), new Vector2(400f, 90f), "READY!", 80, UiKit.Yellow);
                readyText[p].transform.localRotation = Quaternion.Euler(0f, 0f, p == 0 ? 8f : -8f);
            }
            if (GameFlow.Mode == MatchMode.Arcade) { marker[1].gameObject.SetActive(false); nameText[1].text = ""; }
            Hint.text = twoHumans ? "EACH PLAYER: LEFT/RIGHT TO CHOOSE, L TO LOCK IN, M TO GO BACK"
                : "LEFT/RIGHT TO CHOOSE, L TO LOCK IN, M TO GO BACK" + (pickOpponent ? "   (THEN CHOOSE THE OPPONENT)" : "");
            RefreshAll();
        }

        public override void OnResume() { MenuStage.Show(App, new Color(0.16f, 0.14f, 0.34f)); locked[0] = locked[1] = false; RefreshAll(); }

        bool Uses(int p) { return p == 0 || GameFlow.Mode != MatchMode.Arcade; }

        void RefreshAll()
        {
            for (int p = 0; p < 2; p++)
            {
                if (!Uses(p)) { MenuStage.SetRobot(p, null, false, 0f, 1); readyText[p].gameObject.SetActive(false); deviceText[p].text = ""; infoText[p].text = ""; continue; }
                RobotDef r = App.Data.Robots[cursor[p]];
                bool alt = p == 1 && cursor[0] == cursor[1];
                MenuStage.SetRobot(p, r.Id, alt, p == 0 ? -2.7f : 2.7f, p == 0 ? 1 : -1);
                MenuStage.SetClip(p, locked[p] ? "win" : "idle");
                nameText[p].text = r.Name;
                infoText[p].text = Describe(r);
                readyText[p].gameObject.SetActive(locked[p]);
                deviceText[p].text = p == 1 && !twoHumans ? "CPU" : App.Input.DeviceLabel(p);
                marker[p].anchoredPosition = tiles[cursor[p]].anchoredPosition + new Vector2(p == 0 ? -45f : 45f, 165f);
            }
        }

        string Describe(RobotDef r)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("<color=#FFD61A>").Append((r.Role ?? "").ToUpperInvariant()).Append("</color>   HEALTH ").Append(r.Health).Append('\n');
            for (int n = 1; n <= 4; n++)
            {
                MoveDef mv = UiKit.SpecialMove(App.Data, r.Index, n);
                if (mv == null) continue;
                sb.Append(n == 1 ? "<color=#33F2FF>" : "<color=#9a9ab0>").Append(UiKit.SpecialInput(n)).Append("  ").Append(mv.Name);
                if (n > 1) sb.Append("  (card)");
                sb.Append("</color>\n");
            }
            int sup = r.Slots[(int)Slot.Super];
            if (sup >= 0) sb.Append("<color=#FF40BF>L+M+H  ").Append(App.Data.Moves[sup].Name).Append("</color>");
            return sb.ToString();
        }

        public override void OnUpdate(float dt)
        {
            Age += dt;
            MenuStage.Update(dt);
            lockFlash = Mathf.MoveTowards(lockFlash, 0f, dt * 4f);
            for (int p = 0; p < 2; p++)
            {
                if (!Uses(p)) continue;
                // Who controls this cursor: its own player in local versus, otherwise player 1 (after locking their own robot).
                MenuInput m;
                if (twoHumans) m = App.Input.Menu(p);
                else if (p == 0) m = locked[0] ? new MenuInput() : In;
                else m = locked[0] && pickOpponent ? In : new MenuInput();
                if (p == 1 && !twoHumans && justLocked) { m = new MenuInput(); }
                if (!locked[p])
                {
                    if (m.Left) { cursor[p] = (cursor[p] + count - 1) % count; App.Audio.PlayUi("ui_navigate"); RefreshAll(); }
                    if (m.Right) { cursor[p] = (cursor[p] + 1) % count; App.Audio.PlayUi("ui_navigate"); RefreshAll(); }
                    if (m.Confirm) { locked[p] = true; App.Audio.PlayUi("ui_select"); lockFlash = 1f; if (p == 0) justLocked = true; RefreshAll(); }
                    else if (m.Cancel)
                    {
                        if (p == 1 && !twoHumans) { locked[0] = false; App.Audio.PlayUi("ui_back"); RefreshAll(); }
                        else { Back(); return; }
                    }
                }
                else if (m.Cancel && twoHumans) { locked[p] = false; App.Audio.PlayUi("ui_back"); RefreshAll(); }
                float s = 1f + 0.06f * Mathf.Sin(Age * 8f + p);
                marker[p].localScale = new Vector3(s, s, 1f);
            }
            justLocked = false;
            // In CPU modes, backing out after both are locked is handled by the transition below.
            bool done = locked[0] && (GameFlow.Mode == MatchMode.Arcade || locked[1]);
            if (done && !App.InTransition)
            {
                GameFlow.Robot0 = cursor[0]; GameFlow.Robot1 = cursor[1];
                if (GameFlow.Mode == MatchMode.Arcade) GameFlow.StartArcade(App, cursor[0]);
                else { locked[0] = locked[1] = false; App.Push(new StageSelectScreen()); }
            }
        }
        bool justLocked;
    }

    // ====================================================================== stage select

    public sealed class StageSelectScreen : MenuScreenBase
    {
        int index;
        readonly RectTransform[] cards = new RectTransform[3];

        public override void OnEnter()
        {
            Header("CHOOSE A STAGE", UiKit.Orange);
            index = Mathf.Clamp(GameFlow.Stage, 0, 1);
            for (int i = 0; i < 3; i++)
            {
                Color tint = i < 2 ? StageBuilder.Tints[i] : UiKit.Grey;
                Image card = UiKit.Panel("Stage" + i, Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 560f, -40f), new Vector2(500f, 420f), tint);
                cards[i] = card.rectTransform;
                UiKit.Image("Dots", card.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(440f, 240f), new Color(1f, 1f, 1f, 0.35f), ProcTex.HalftoneFadeSprite);
                UiKit.Label("Name", card.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(460f, 160f), i < 2 ? StageBuilder.Names[i].Replace(" ", "\n") : "RANDOM", 64, Color.white);
                UiKit.Paragraph("Blurb", card.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(430f, 90f), i < 2 ? StageBuilder.Blurbs[i] : "Let the scrap decide.", 28, UiKit.Ink, TextAnchor.MiddleCenter);
            }
            Hint.text = "LEFT/RIGHT TO CHOOSE, L TO START, M TO GO BACK";
        }

        public override void OnUpdate(float dt)
        {
            Age += dt;
            MenuStage.Update(dt);
            MenuInput m = In;
            if (m.Cancel) { Back(); return; }
            if (m.Left) { index = (index + 2) % 3; App.Audio.PlayUi("ui_navigate"); }
            if (m.Right) { index = (index + 1) % 3; App.Audio.PlayUi("ui_navigate"); }
            for (int i = 0; i < 3; i++)
            {
                float s = i == index ? 1.08f + 0.02f * Mathf.Sin(Age * 6f) : 0.92f;
                cards[i].localScale = new Vector3(s, s, 1f);
                cards[i].localRotation = Quaternion.Euler(0f, 0f, i == index ? -2f : 0f);
            }
            if (m.Confirm && !App.InTransition)
            {
                App.Audio.PlayUi("ui_select");
                GameFlow.Stage = index < 2 ? index : (int)(DateTime.Now.Ticks % 2);
                GameFlow.StartMatch(App);
            }
        }
    }

    // ====================================================================== settings and rebinding

    public sealed class SettingsScreen : MenuScreenBase
    {
        readonly MenuList list = new MenuList();
        readonly List<Vector2Int> resolutions = new List<Vector2Int>();
        int resIndex;
        public override bool IsOverlay { get { return overlay; } }
        readonly bool overlay;

        public SettingsScreen(bool overMatch = false) { overlay = overMatch; }

        static string Pct(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }

        public override void OnEnter()
        {
            if (overlay) UiKit.AddImage(UiKit.Fill("Dim", Root), new Color(0.05f, 0.04f, 0.12f, 0.88f));
            Header("SETTINGS", UiKit.Green);
            GameSettings s = App.Settings;
            list.Accent = UiKit.Green;
            list.Add("MASTER VOLUME", null, () => Pct(s.MasterVolume), d => { s.MasterVolume = Step(s.MasterVolume, d); Apply(); });
            list.Add("SOUND EFFECTS", null, () => Pct(s.SfxVolume), d => { s.SfxVolume = Step(s.SfxVolume, d); Apply(); App.Audio.Play("hit_medium_1", 0.8f); });
            list.Add("MENU SOUNDS", null, () => Pct(s.UiVolume), d => { s.UiVolume = Step(s.UiVolume, d); Apply(); });
            list.Add("AMBIENCE", null, () => Pct(s.AmbienceVolume), d => { s.AmbienceVolume = Step(s.AmbienceVolume, d); Apply(); });
            list.Add("MUSIC (NONE YET)", null, () => Pct(s.MusicVolume), d => { s.MusicVolume = Step(s.MusicVolume, d); Apply(); });
            BuildResolutions();
            list.Add("RESOLUTION", null, ResolutionText, d => { resIndex = (resIndex + d + resolutions.Count) % resolutions.Count; s.ResolutionWidth = resolutions[resIndex].x; s.ResolutionHeight = resolutions[resIndex].y; s.Save(); s.ApplyVideo(); });
            list.Add("FULLSCREEN", null, () => s.Fullscreen ? "ON" : "OFF", d => { s.Fullscreen = !s.Fullscreen; s.Save(); s.ApplyVideo(); });
            list.Add("SCREEN SHAKE", null, () => s.ScreenShake ? "ON" : "OFF", d => { s.ScreenShake = !s.ScreenShake; s.Save(); });
            list.Add("INPUT DISPLAY IN MATCHES", null, () => s.InputDisplay ? "ON" : "OFF", d => { s.InputDisplay = !s.InputDisplay; s.Save(); });
            list.Add("PLAYER 1 DEVICE", null, () => App.Input.DeviceLabel(0), d => CycleDevice(0, d));
            list.Add("PLAYER 2 DEVICE", null, () => App.Input.DeviceLabel(1), d => CycleDevice(1, d));
            list.Add("PLAYER 1 CONTROLS", () => App.Push(new RebindScreen(0, overlay)), () => "REBIND");
            list.Add("PLAYER 2 CONTROLS", () => App.Push(new RebindScreen(1, overlay)), () => "REBIND");
            list.Build(Root, new Vector2(0.5f, 1f), new Vector2(0f, -190f), 1100f, 62f, 34);
            Hint.text = "UP/DOWN: SELECT     LEFT/RIGHT: CHANGE     M: BACK";
        }

        static float Step(float v, int d) { return Mathf.Clamp01(Mathf.Round((v + d * 0.1f) * 10f) / 10f); }

        void Apply() { App.Settings.Save(); App.Audio.ApplyVolumes(); }

        void BuildResolutions()
        {
            resolutions.Clear();
            resolutions.Add(new Vector2Int(0, 0));
            Resolution[] all = Screen.resolutions;
            for (int i = 0; i < all.Length; i++)
            {
                var r = new Vector2Int(all[i].width, all[i].height);
                if (r.x >= 1024 && !resolutions.Contains(r)) resolutions.Add(r);
            }
            resIndex = Mathf.Max(0, resolutions.IndexOf(new Vector2Int(App.Settings.ResolutionWidth, App.Settings.ResolutionHeight)));
        }

        string ResolutionText()
        {
            Vector2Int r = resolutions[Mathf.Clamp(resIndex, 0, resolutions.Count - 1)];
            return r.x == 0 ? "NATIVE" : r.x + " x " + r.y;
        }

        void CycleDevice(int player, int d)
        {
            // Options: Auto (keyboard + a gamepad), keyboard only, then each connected gamepad alone.
            var pads = UnityEngine.InputSystem.Gamepad.all;
            int options = 2 + pads.Count;
            PlayerControls pc = App.Input.Players[player];
            int cur = pc.Mode == DeviceMode.Auto ? 0 : pc.Mode == DeviceMode.KeyboardOnly ? 1 : 2 + Mathf.Max(0, InputManager.IndexOfPad(pc.Pad));
            cur = (cur + d + options) % options;
            if (cur == 0) App.Input.Assign(player, DeviceMode.Auto, null);
            else if (cur == 1) App.Input.Assign(player, DeviceMode.KeyboardOnly, null);
            else App.Input.Assign(player, DeviceMode.GamepadOnly, pads[cur - 2]);
        }

        public override void OnUpdate(float dt)
        {
            if (!overlay) MenuStage.Update(dt);
            MenuInput m = In;
            if (m.Cancel) { App.Settings.Save(); Back(); return; }
            list.Update(m, App.Audio, dt);
        }
    }

    public sealed class RebindScreen : MenuScreenBase
    {
        readonly int player; readonly bool overlay;
        readonly MenuList list = new MenuList();
        bool gamepadColumn;
        Text column, waiting;
        int skipFrames;
        public override bool IsOverlay { get { return overlay; } }

        public RebindScreen(int player, bool overlay) { this.player = player; this.overlay = overlay; }

        static readonly string[] Nice = { "UP", "DOWN", "LEFT", "RIGHT", "LIGHT (L)", "MEDIUM (M)", "HEAVY (H)", "SPECIAL (S)", "START / PAUSE" };

        public override void OnEnter()
        {
            if (overlay) UiKit.AddImage(UiKit.Fill("Dim", Root), new Color(0.05f, 0.04f, 0.12f, 0.95f));
            Header("PLAYER " + (player + 1) + " CONTROLS", player == 0 ? UiKit.Red : UiKit.Blue);
            PlayerControls pc = App.Input.Players[player];
            for (int i = 0; i < PlayerControls.ActionNames.Length; i++)
            {
                int action = i;
                list.Add(Nice[i], () => Begin(action), () => pc.BindingName(action, gamepadColumn).ToUpperInvariant());
            }
            list.Add("RESET TO DEFAULTS", () => { pc.ResetBindings(); });
            list.Build(Root, new Vector2(0.5f, 1f), new Vector2(0f, -250f), 1000f, 68f, 38);
            column = UiKit.Label("Column", Root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -185f), new Vector2(1000f, 50f), "", 40, UiKit.Yellow);
            waiting = UiKit.Label("Waiting", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(1400f, 160f), "", 70, UiKit.Yellow);
            waiting.gameObject.SetActive(false);
            Hint.text = "L: REBIND     LEFT/RIGHT: KEYBOARD OR GAMEPAD COLUMN     M: BACK     (ESCAPE CANCELS A REBIND)";
        }

        void Begin(int action)
        {
            PlayerControls pc = App.Input.Players[player];
            waiting.text = "PRESS A " + (gamepadColumn ? "GAMEPAD BUTTON" : "KEY") + " FOR " + Nice[action];
            waiting.gameObject.SetActive(true);
            list.Root.gameObject.SetActive(false);
            pc.StartRebind(action, gamepadColumn, ok =>
            {
                waiting.gameObject.SetActive(false);
                list.Root.gameObject.SetActive(true);
                skipFrames = 12;        // ignore the key that was just bound so it does not also navigate
                App.Audio.PlayUi(ok ? "ui_select" : "ui_back");
            });
        }

        public override void OnUpdate(float dt)
        {
            if (!overlay) MenuStage.Update(dt);
            column.text = gamepadColumn ? "<  GAMEPAD  >" : "<  KEYBOARD  >";
            if (App.Input.Players[player].Rebinding) return;
            if (skipFrames > 0) { skipFrames--; list.Refresh(); return; }
            MenuInput m = In;
            if (m.Cancel) { Back(); return; }
            if (m.Left || m.Right) { gamepadColumn = !gamepadColumn; App.Audio.PlayUi("ui_navigate"); }
            m.Left = m.Right = false;
            list.Update(m, App.Audio, dt);
        }
    }

    // ====================================================================== how to play / move list

    /// <summary>Controls reference. With a robot index it also lists that robot's moves from the data.</summary>
    public sealed class HowToPlayScreen : MenuScreenBase
    {
        readonly int robot; readonly uint upgrades;
        public override bool IsOverlay { get { return robot >= 0; } }

        public HowToPlayScreen(int robot, uint upgrades = 0) { this.robot = robot; this.upgrades = upgrades; }

        public override void OnEnter()
        {
            if (robot >= 0) UiKit.AddImage(UiKit.Fill("Dim", Root), new Color(0.05f, 0.04f, 0.12f, 0.93f));
            Header(robot >= 0 ? App.Data.Robots[robot].Name + " MOVE LIST" : "HOW TO PLAY", UiKit.Cyan);
            var left = new System.Text.StringBuilder();
            left.Append("<color=#FFD61A>BASICS</color>\n");
            left.Append("Move with the directions. Four attack buttons:\nLight (L), Medium (M), Heavy (H), Special (S).\n");
            left.Append("Hold BACK to block. DOWN-BACK blocks low.\nOverheads must be blocked standing.\n");
            left.Append("Chain L > M > H, then cancel into a special.\n\n");
            left.Append("<color=#FFD61A>PRESS TOGETHER</color>\n");
            left.Append("L+M   Grab (L+M also escapes a grab)\n");
            left.Append("M+H   Dash (hold back for a back dash)\n");
            left.Append("L+H   Parry\n");
            left.Append("L+M+H   Super (full meter)\n\n");
            left.Append("<color=#FFD61A>DEFAULT KEYS</color>\n");
            left.Append("P1: W A S D + U I O J      P2: arrows + numpad 4 5 6 1\n");
            left.Append("Gamepad: d-pad or stick + X Y RB A (L M H S)\n");
            UiKit.Paragraph("Left", Root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(80f, -200f), new Vector2(860f, 800f), left.ToString(), 32, Color.white);

            var right = new System.Text.StringBuilder();
            if (robot >= 0)
            {
                RobotDef r = App.Data.Robots[robot];
                right.Append("<color=#FFD61A>SPECIALS</color>\n");
                for (int n = 1; n <= 4; n++)
                {
                    MoveDef mv = UiKit.SpecialMove(App.Data, robot, n);
                    if (mv == null) continue;
                    right.Append(UiKit.SpecialInput(n)).Append("   ").Append(mv.Name).Append(n > 1 ? "  (needs its card)" : "").Append('\n');
                    if (!string.IsNullOrEmpty(mv.Desc)) right.Append("<color=#b8b8d0>      ").Append(mv.Desc).Append("</color>\n");
                }
                int sup = r.Slots[(int)Slot.Super];
                if (sup >= 0) right.Append("L+M+H   ").Append(App.Data.Moves[sup].Name).Append('\n');
                right.Append('\n');
            }
            right.Append("<color=#FFD61A>UPGRADE MOVES</color>\n");
            for (int u = 0; u < (int)Upgrade.Count; u++)
            {
                UpgradeDef d = App.Data.Upgrades[u];
                if (d == null || string.IsNullOrEmpty(d.Input)) continue;
                bool owned = (upgrades & (1u << u)) != 0;
                right.Append(owned ? "<color=#59EB4D>" : "<color=#b8b8d0>").Append(d.Input).Append("   ").Append(d.Name).Append("</color>\n");
            }
            right.Append("\n<color=#FFD61A>THE TWIST</color>\nAfter every round the LOSER picks 1 of 3 upgrade\ncards. Up to 4 per match. Special moves 2 to 4\nare unlocked by cards too.");
            UiKit.Paragraph("Right", Root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-80f, -200f), new Vector2(880f, 820f), right.ToString(), 30, Color.white);
            Hint.text = "M OR L: BACK";
        }

        public override void OnUpdate(float dt)
        {
            if (robot < 0) MenuStage.Update(dt);
            MenuInput m = In;
            if (m.Cancel || m.Confirm || m.Start) Back();
        }
    }
}
