using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Game
{
    // ====================================================================== input sources

    /// <summary>CPU opponent. It only looks at the public sim state, never at the human's inputs.</summary>
    public sealed class CpuInput : IInputSource
    {
        public readonly CpuPlayer Cpu;
        public CpuInput(GameData data, int player, Difficulty level, uint seed) { Cpu = new CpuPlayer(data, player, level, seed); }
        public InputFrame Poll(GameSim sim, int player) { return Cpu.Think(sim); }
    }

    /// <summary>Player 2 in training: either the second human's controls or a CPU, switchable at any time.</summary>
    public sealed class TrainingDummyInput : IInputSource
    {
        public bool UseCpu;
        readonly GameApp app; readonly uint seed;
        CpuPlayer cpu; int cpuLevel = -1;

        public TrainingDummyInput(GameApp app, uint seed) { this.app = app; this.seed = seed; }

        public InputFrame Poll(GameSim sim, int player)
        {
            if (!UseCpu) return new InputFrame(app.Input.Players[1].Bits);
            if (cpu == null || cpuLevel != app.Settings.CpuDifficulty)
            {
                cpuLevel = app.Settings.CpuDifficulty;
                cpu = new CpuPlayer(app.Data, player, GameFlow.CpuLevel(app), seed);
            }
            return cpu.Think(sim);
        }
    }

    // ====================================================================== the match screen

    public sealed class MatchScreen : UIScreen
    {
        public MatchRunner Runner;
        readonly MatchSetup setup;
        float endTimer;
        bool resultsShown;

        public MatchScreen(MatchSetup setup) { this.setup = setup; }

        public override void OnEnter()
        {
            MenuStage.Hide();
            Runner = new MatchRunner(App, setup, Root);
            SwallowHeld();
        }

        /// <summary>Called when the pause menu or another overlay closes.</summary>
        public override void OnResume() { SwallowHeld(); }

        void SwallowHeld()
        {
            App.Input.Players[0].SwallowHeld();
            App.Input.Players[1].SwallowHeld();
        }

        public override void OnExit()
        {
            if (Runner != null) { Runner.Dispose(); Runner = null; }
        }

        public override void OnUpdate(float dt)
        {
            if (Runner == null) return;
            Runner.Paused = false;
            Runner.InputBlocked = false;
            Runner.Update(dt);
            if (Runner.Net != null && WatchOnline(dt)) return;
            for (int p = 0; p < 2; p++)
            {
                if (App.Input.Menu(p).Start && !App.InTransition)
                {
                    App.Audio.PlayUi("ui_select");
                    App.Push(new PauseScreen(this, p));
                    return;
                }
            }
            CheckEnd(dt);
        }

        public override void OnBackgroundUpdate(float dt)
        {
            if (Runner == null) return;
            Runner.InputBlocked = true;
            Runner.Update(dt);
            if (Runner.Net != null) WatchOnline(dt);
        }

        Text netStatus, netBanner;
        float quiet;
        bool leaving;

        /// <summary>Online upkeep: connection status on screen, and leaving when the other side is gone. True if leaving.</summary>
        bool WatchOnline(float dt)
        {
            RollbackSession net = Runner.Net;
            if (leaving || OnlineFlow.Link == null) return true;      // already on the way out
            if (netStatus == null)
            {
                netStatus = UiKit.Label("NetStatus", Root, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, 16f), new Vector2(700f, 36f), "", 24, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleLeft);
                netBanner = UiKit.Label("NetBanner", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 260f), new Vector2(1500f, 80f), "", 56, UiKit.Yellow);
            }
            bool over = Runner.Sim.S.M.Phase == Phase.MatchEnd;
            bool silent = net.SilentTicks < 0 || net.SilentTicks > 45;
            quiet = silent ? quiet + dt : 0f;
            netStatus.text = "ONLINE   guessing " + net.PredictedFrames + "f   rollbacks " + net.Rollbacks + " (longest " + net.MaxRollbackFrames + "f)";
            netBanner.text = !over && quiet > 0.75f ? "WAITING FOR OPPONENT..." : "";
            if (over) return false;         // results and rematch take it from here
            string why = net.Desynced ? "The two games went out of sync (frame " + net.DesyncFrame + "). This is a bug worth reporting."
                       : net.PeerLeft ? "Your opponent left the match."
                       : quiet > 10f ? "Connection lost." : null;
            if (why == null) return false;
            leaving = true;
            OnlineFlow.LeaveMatch(App, net, why);
            return true;
        }

        void CheckEnd(float dt)
        {
            if (resultsShown || Runner.Sim.S.M.Phase != Phase.MatchEnd) return;
            endTimer += dt;
            if (endTimer < 3.2f) return;
            resultsShown = true;
            int winner = Runner.Sim.S.M.MatchWinner;
            if (setup.Mode == MatchMode.Arcade && GameFlow.Arcade != null && winner == 0)
            {
                ArcadeRun run = GameFlow.Arcade;
                run.Index++;
                if (run.Index >= run.Opponents.Length) App.Transition(() => App.SetRoot(new ArcadeEndingScreen()));
                else App.Transition(() => App.SetRoot(new ArcadeIntroScreen()));
                return;
            }
            App.Push(new ResultsScreen(this, winner));
        }
    }

    // ====================================================================== pause

    public sealed class PauseScreen : MenuScreenBase
    {
        readonly MatchScreen match; readonly int pauser;
        readonly MenuList list = new MenuList();
        public override bool IsOverlay { get { return true; } }

        public PauseScreen(MatchScreen match, int pauser) { this.match = match; this.pauser = pauser; }

        public override void OnEnter()
        {
            match.Runner.Paused = true;
            UiKit.AddImage(UiKit.Fill("Dim", Root), new Color(0.05f, 0.04f, 0.12f, 0.72f));
            MatchRunner r = match.Runner;
            if (r.Net != null)
            {
                // Online: the fight keeps running behind this menu.
                Header("MENU (MATCH NOT PAUSED)", UiKit.Purple);
                list.Add("RESUME", Resume);
                list.Add("MOVE LIST", () => App.Push(new HowToPlayScreen(r.Sim, r.Net.Local)));
                list.Add("LEAVE MATCH", () => OnlineFlow.LeaveMatch(App, r.Net, null));
                list.Build(Root, new Vector2(0.5f, 0.5f), new Vector2(0f, 200f), 640f, 96f, 50);
                Hint.text = NavHint;
                return;
            }
            Header("PAUSED", pauser == 0 ? UiKit.Red : UiKit.Blue);
            list.Add("RESUME", Resume);
            if (r.Setup.Mode == MatchMode.Training) list.Add("TRAINING OPTIONS", () => App.Push(new TrainingMenuScreen(match)));
            list.Add("MOVE LIST", () => App.Push(new HowToPlayScreen(r.Sim, pauser)));
            list.Add("SETTINGS", () => App.Push(new SettingsScreen(true)));
            list.Add("RESTART MATCH", () => App.Transition(() => App.SetRoot(new MatchScreen(GameFlow.BuildSetup(App)))));
            list.Add("ROBOT BAY", () => GameFlow.ToRobotBay(App));
            list.Add("MAIN MENU", () => GameFlow.ToMainMenu(App));
            list.Build(Root, new Vector2(0.5f, 0.5f), new Vector2(0f, 300f), 640f, 96f, 50);
            Hint.text = NavHint;
        }

        void Resume()
        {
            match.Runner.Paused = false;
            App.Pop();
        }

        public override void OnResume()
        {
            if (match.Runner != null)
            {
                match.Runner.Paused = true;
                match.Runner.Camera.ShakeEnabled = App.Settings.ScreenShake;
            }
        }

        public override void OnUpdate(float dt)
        {
            MenuInput m = App.Input.MenuAny;
            if (m.Cancel || m.Start) { App.Audio.PlayUi("ui_back"); Resume(); return; }
            list.Update(m, App.Audio, dt);
        }
    }

    // ====================================================================== training menu

    public sealed class TrainingMenuScreen : MenuScreenBase
    {
        readonly MatchScreen match;
        readonly MenuList list = new MenuList();
        int resetPreset;
        public override bool IsOverlay { get { return true; } }

        public TrainingMenuScreen(MatchScreen match) { this.match = match; }

        static readonly string[] DummyNames = { "STAND", "CROUCH", "JUMP", "BLOCK ALL", "BLOCK AFTER FIRST HIT", "CPU", "PLAYER 2" };
        static readonly string[] ResetNames = { "CENTER", "LEFT CORNER", "RIGHT CORNER" };

        int DummyIndex
        {
            get
            {
                TrainingTools t = match.Runner.Training;
                var src = match.Runner.Inputs[1] as TrainingDummyInput;
                switch (t.Dummy)
                {
                    case DummyMode.Stand: return 0;
                    case DummyMode.Crouch: return 1;
                    case DummyMode.Jump: return 2;
                    case DummyMode.BlockAll: return 3;
                    case DummyMode.BlockAfterFirstHit: return 4;
                    default: return src != null && src.UseCpu ? 5 : 6;
                }
            }
            set
            {
                TrainingTools t = match.Runner.Training;
                var src = match.Runner.Inputs[1] as TrainingDummyInput;
                DummyMode[] modes = { DummyMode.Stand, DummyMode.Crouch, DummyMode.Jump, DummyMode.BlockAll, DummyMode.BlockAfterFirstHit, DummyMode.Controlled, DummyMode.Controlled };
                t.Dummy = modes[value];
                if (src != null) src.UseCpu = value == 5;
            }
        }

        static string OnOff(bool b) { return b ? "ON" : "OFF"; }

        public override void OnEnter()
        {
            UiKit.AddImage(UiKit.Fill("Dim", Root), new Color(0.05f, 0.04f, 0.12f, 0.9f));
            Header("TRAINING OPTIONS", UiKit.Orange);
            TrainingTools t = match.Runner.Training;
            list.Accent = UiKit.Orange;
            list.Add("DUMMY", null, () => DummyNames[DummyIndex], d => DummyIndex = (DummyIndex + d + DummyNames.Length) % DummyNames.Length);
            list.Add("HITBOX / HURTBOX DISPLAY", null, () => OnOff(t.ShowHitboxes), d => t.ShowHitboxes = !t.ShowHitboxes);
            list.Add("INPUT DISPLAY", null, () => OnOff(t.ShowInputs), d => t.ShowInputs = !t.ShowInputs);
            list.Add("FRAME DATA AND COMBO DAMAGE", null, () => OnOff(t.ShowFrameData), d => t.ShowFrameData = !t.ShowFrameData);
            list.Add("INFINITE HEALTH", null, () => OnOff(t.InfiniteHealth), d => t.InfiniteHealth = !t.InfiniteHealth);
            list.Add("INFINITE METER", null, () => OnOff(t.InfiniteMeter), d => t.InfiniteMeter = !t.InfiniteMeter);
            list.Add("RESET POSITIONS", () => { t.ResetPositions(resetPreset); }, () => ResetNames[resetPreset], d => resetPreset = (resetPreset + d + 3) % 3);
            list.Add("FILL BOTH METERS", () => { t.FillMeter(0); t.FillMeter(1); });
            list.Add("PLAYER 1 UPGRADES AND SPECIALS", () => App.Push(new TrainingUpgradesScreen(match, 0)), () => match.Runner.Sim.S.F[0].UpgradeCount + " ON");
            list.Add("DUMMY UPGRADES AND SPECIALS", () => App.Push(new TrainingUpgradesScreen(match, 1)), () => match.Runner.Sim.S.F[1].UpgradeCount + " ON");
            list.Build(Root, new Vector2(0.5f, 1f), new Vector2(0f, -200f), 1150f, 76f, 40);
            Hint.text = "LEFT/RIGHT: CHANGE     L: DO IT     M: BACK     HOTKEYS IN PLAY: F1 BOXES  F2 INPUTS  F3 FRAMES  F4 DUMMY  F5 RESET  F6 METER  F7 HEALTH  F8 FRAME STEP";
            Hint.fontSize = 22;
        }

        public override void OnUpdate(float dt)
        {
            MenuInput m = App.Input.MenuAny;
            if (m.Cancel || m.Start) { Back(); return; }
            list.Update(m, App.Audio, dt);
        }
    }

    public sealed class TrainingUpgradesScreen : MenuScreenBase
    {
        readonly MatchScreen match; readonly int player;
        readonly MenuList list = new MenuList();
        Text desc;
        public override bool IsOverlay { get { return true; } }

        public TrainingUpgradesScreen(MatchScreen match, int player) { this.match = match; this.player = player; }

        public override void OnEnter()
        {
            UiKit.AddImage(UiKit.Fill("Dim", Root), new Color(0.05f, 0.04f, 0.12f, 0.95f));
            GameSim sim = match.Runner.Sim;
            TrainingTools t = match.Runner.Training;
            GameData data = App.Data;
            Header((player == 0 ? "PLAYER 1" : "DUMMY") + " BUILD", player == 0 ? UiKit.Red : UiKit.Blue);
            list.Accent = UiKit.Magenta;
            int paths = data.Paths.Count;
            MenuEntry pathItem = list.Add("CORE TYPE", null, () => t.Path(player) < 0 ? "NONE" : UiKit.PathName(data, t.Path(player)),
                d => t.SetPath(player, (t.Path(player) + 1 + (d < 0 ? -1 : 1) + paths + 1) % (paths + 1) - 1));
            pathItem.Hint = "Which type of part is guaranteed in offers. In a match your core sets it. Supers come from the torso, arms and legs.";
            MenuEntry clear = list.Add("CLEAR BUILD", () => t.ClearBuild(player));
            clear.Hint = "Back to a stock SCRAPPER: no parts, no path.";
            for (int p = 0; p < paths; p++)
            {
                int path = p;
                for (int n = 1; n <= 4; n++)
                {
                    int card = GameData.SpecialCardId(p, n);
                    CardDef c = data.Card(card);
                    if (c == null) continue;
                    MenuEntry it = list.Add(UiKit.PathName(data, p) + " " + RobotLook.BodyNames[c.Body] + ": " + c.Name.ToUpperInvariant(), null,
                        () => t.HasCard(player, card) ? UiKit.CardInput(sim, player, card) : "OFF",
                        d => t.SetCard(player, card, !t.HasCard(player, card)));
                    it.Hint = UiKit.CardDesc(data, card) + "   " + RobotLook.StatLine(c.Stats) + "   <color=#9a9ab0>Replaces whatever is in that body slot.</color>";
                    it.Tint = () => RobotLook.PathColor(data, path);
                }
            }
            for (int u = 0; u < (int)Upgrade.Count; u++)
            {
                int card = u;
                UpgradeDef def = App.Data.Upgrades[u];
                CardDef c = data.Card(u);
                if (def == null || c == null) continue;
                MenuEntry it = list.Add(UiKit.PathName(data, c.Path) + " " + RobotLook.BodyNames[c.Body] + ": " + def.Name.ToUpperInvariant(), null,
                    () => t.HasCard(player, card) ? "ON" : "OFF", d => t.SetCard(player, card, !t.HasCard(player, card)));
                it.Hint = def.Desc + (string.IsNullOrEmpty(def.Input) ? "" : "   [" + def.Input + "]") + "   " + RobotLook.StatLine(c.Stats)
                    + (string.IsNullOrEmpty(def.Downside) ? "" : "   <color=#F22E33>" + def.Downside + "</color>");
                int path = c.Path;
                it.Tint = () => RobotLook.PathColor(data, path);
            }
            list.MaxVisible = 16;
            list.Build(Root, new Vector2(0.5f, 1f), new Vector2(0f, -180f), 1100f, 45f, 28);
            desc = UiKit.Label("Desc", Root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1800f, 44f), "", 30, Color.white);
            Hint.text = "UP/DOWN: SCROLL     LEFT/RIGHT OR L: TOGGLE     M: BACK";
            Hint.fontSize = 24;
        }

        public override void OnUpdate(float dt)
        {
            MenuInput m = App.Input.MenuAny;
            if (m.Cancel || m.Start) { Back(); return; }
            list.Update(m, App.Audio, dt);
            MenuEntry cur = list.Current;
            desc.text = cur != null && cur.Hint != null ? cur.Hint : "";
        }
    }

    // ====================================================================== results

    public sealed class ResultsScreen : MenuScreenBase
    {
        readonly MatchScreen match; readonly int winner;
        readonly MenuList list = new MenuList();
        RectTransform banner;
        public override bool IsOverlay { get { return true; } }

        public ResultsScreen(MatchScreen match, int winner) { this.match = match; this.winner = winner; }

        public override void OnEnter()
        {
            GameSim sim = match.Runner.Sim;
            MatchSetup setup = match.Runner.Setup;
            UiKit.AddImage(UiKit.Fill("Dim", Root), new Color(0.05f, 0.04f, 0.12f, 0.6f));
            bool arcadeLoss = setup.Mode == MatchMode.Arcade;
            bool draw = winner < 0 || winner > 1;
            string[] names = { PlayerName(setup, 0), PlayerName(setup, 1) };
            string who = draw ? "DRAW" : names[winner] + " WINS!";
            if (!draw && setup.Mode == MatchMode.Versus) who = "PLAYER " + (winner + 1) + " WINS!";
            if (!draw && (setup.Mode == MatchMode.VersusCpu || arcadeLoss)) who = winner == 0 ? "YOU WIN!" : "YOU LOSE";
            RollbackSession net = match.Runner.Net;
            if (!draw && net != null) who = winner == net.Local ? "YOU WIN!" : "YOU LOSE";
            Color col = draw ? UiKit.Grey : winner == 0 ? UiKit.Red : UiKit.Blue;
            Image burst = UiKit.Image("Burst", Root, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -190f), new Vector2(1300f, 420f), UiKit.Yellow, ProcTex.BurstSprite);
            banner = burst.rectTransform;
            UiKit.Label("Who", banner, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200f, 200f), who, 150, col);
            UiKit.Label("Score", Root, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -400f), new Vector2(900f, 80f),
                names[0] + "  " + sim.S.F[0].Wins + " - " + sim.S.F[1].Wins + "  " + names[1], 60, Color.white);

            for (int p = 0; p < 2; p++)
            {
                float side = p == 0 ? 0f : 1f;
                Image panel = UiKit.Panel("Build" + p, Root, new Vector2(side, 0.5f), new Vector2(side, 0.5f), new Vector2(p == 0 ? 70f : -70f, -170f), new Vector2(520f, 420f), new Color(0.16f, 0.15f, 0.26f, 0.95f));
                UiKit.Label("Title", panel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(480f, 56f), names[p] + "'S BUILD", 44, p == 0 ? UiKit.Red : UiKit.Blue);
                UiKit.Paragraph("List", panel.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(480f, 320f), BuildText(sim, p), 28, Color.white, TextAnchor.UpperCenter);
            }

            if (net != null)
            {
                // Rematch: both players go back to the waiting room on the same connection.
                list.Add("REMATCH", () =>
                {
                    if (net.PeerLeft) OnlineFlow.LeaveMatch(App, null, "Your opponent left.");
                    else App.Transition(() => { App.SetRoot(new MainMenuScreen()); App.Push(new ModeSelectScreen()); App.Push(new OnlineMenuScreen()); App.Push(new OnlineConnectScreen()); });
                });
                list.Add("LEAVE", () => OnlineFlow.LeaveMatch(App, net, null));
            }
            else if (arcadeLoss)
            {
                list.Add("CONTINUE", () => { GameFlow.Arcade.Continues++; App.Transition(() => App.SetRoot(new MatchScreen(GameFlow.BuildSetup(App)))); });
                list.Add("GIVE UP", () => GameFlow.ToMainMenu(App));
            }
            else
            {
                list.Add("REMATCH", () => App.Transition(() => App.SetRoot(new MatchScreen(GameFlow.BuildSetup(App)))));
                list.Add("ROBOT BAY", () => GameFlow.ToRobotBay(App));
                list.Add("MAIN MENU", () => GameFlow.ToMainMenu(App));
            }
            list.Build(Root, new Vector2(0.5f, 0f), new Vector2(0f, 60f + 92f * list.Items.Count), 560f, 92f, 48);
            Header("RESULTS", col);
            Hint.text = "";
            bool lost = net != null ? winner != net.Local : winner == 1 && setup.Mode != MatchMode.Versus;
            if (!draw && lost) App.Audio.Play("match_lose", 0.9f, 0f);
            App.Audio.Play("crowd_cheer", 1f, 0f);
        }

        static string PlayerName(MatchSetup setup, int p)
        {
            string title = p == 0 ? setup.Title0 : setup.Title1;
            if (!string.IsNullOrEmpty(title)) return title;
            if (p == 1 && setup.Mode != MatchMode.Versus) return "CPU";
            return "PLAYER " + (p + 1);
        }

        static string BuildText(GameSim sim, int p)
        {
            var sb = new System.Text.StringBuilder();
            FighterState f = sim.S.F[p];
            string path = UiKit.PathName(sim.Data, f.Path);
            if (path.Length > 0) sb.Append("<color=#33F2FF>").Append(path).Append(" CORE</color>\n");
            for (int b = 0; b < BodySlot.Count; b++)
            {
                CardDef c = sim.Data.Card(f.Part(b));
                sb.Append("<color=#9a9ab0>").Append(RobotLook.BodyNames[b]).Append(":</color>  ");
                if (c == null) sb.Append("<color=#70708a>stock</color>\n");
                else sb.Append(c.IsSpecial ? "<color=#FFD61A>" : "<color=#FFFFFF>").Append(c.Name).Append("</color>\n");
            }
            int[] stats = { f.StSpeed, f.StPower, f.StArmor, f.StWeight, f.StCharge };
            sb.Append('\n').Append(RobotLook.StatLine(stats));
            return sb.ToString();
        }

        public override void OnUpdate(float dt)
        {
            Age += dt;
            float k = Mathf.Clamp01(Age / 0.18f);
            banner.localScale = Vector3.one * Mathf.Lerp(2.2f, 1f + 0.02f * Mathf.Sin(Age * 5f), k);
            banner.localRotation = Quaternion.Euler(0f, 0f, -3f);
            if (Age < 0.5f) return;
            list.Update(App.Input.MenuAny, App.Audio, dt);
        }
    }

    // ====================================================================== arcade

    public sealed class ArcadeIntroScreen : MenuScreenBase
    {
        static readonly string[] Taunts =
        {
            "\"I've got the spark. You've got the scrap.\"",
            "\"Come closer. I only want a hug.\"",
            "\"You are out of range. You will stay out of range.\"",
            "\"We outnumber you. All of us are me.\"",
            "\"Push all you like. Walls don't move.\"",
            "\"Now you see m-m-me...\""
        };

        public override void OnEnter()
        {
            ArcadeRun run = GameFlow.Arcade;
            GameData data = App.Data;
            int path = run.Opponents[run.Index];
            PathDef foe = data.Paths[path];
            MenuStage.Show(App, StageBuilder.Tints[run.Index % 2] * 0.55f);
            MenuStage.SetRobot(0, RobotLook.BaseId, false, -2.9f, 1);
            MenuStage.SetRobot(1, foe.KitId, false, 2.9f, -1);
            MenuStage.SetClip(0, "idle"); MenuStage.SetClip(1, "intro");
            Header("ARCADE  -  FIGHT " + (run.Index + 1) + " OF " + run.Opponents.Length, UiKit.Red);
            Image burst = UiKit.Image("Burst", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(460f, 360f), UiKit.Yellow, ProcTex.BurstSprite);
            UiKit.Label("VS", burst.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400f, 200f), "VS", 190, UiKit.Red);
            UiKit.Label("Me", Root, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(90f, 210f), new Vector2(700f, 120f), "SCRAPPER", 120, Color.white, TextAnchor.LowerLeft);
            UiKit.Label("Foe", Root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-90f, 210f), new Vector2(700f, 120f), UiKit.PathName(data, path), 120, RobotLook.PathColor(data, path), TextAnchor.LowerRight);
            int cards = GameFlow.ArcadeBuild(data, path, run.Index).Length;
            UiKit.Label("Role", Root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-90f, 160f), new Vector2(700f, 50f), "STARTS WITH " + cards + (cards == 1 ? " PART" : " PARTS") + " INSTALLED", 40, Color.white, TextAnchor.LowerRight);
            Image bubble = UiKit.Panel("Bubble", Root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1100f, 90f), UiKit.Paper);
            UiKit.Label("Taunt", bubble.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060f, 80f), Taunts[path % Taunts.Length], 40, UiKit.Ink, TextAnchor.MiddleCenter, false);
            Hint.text = "";
            App.Audio.PlayUi("card_reveal");
        }

        public override void OnUpdate(float dt)
        {
            Age += dt;
            MenuStage.Update(dt);
            MenuInput m = In;
            if (m.Cancel && Age > 0.3f) { GameFlow.ToMainMenu(App); return; }
            if ((Age > 4f || (m.Confirm && Age > 0.4f)) && !App.InTransition)
            {
                MatchSetup setup = GameFlow.BuildSetup(App);
                App.Transition(() => { MenuStage.Hide(); App.SetRoot(new MatchScreen(setup)); });
            }
        }
    }

    public sealed class ArcadeEndingScreen : MenuScreenBase
    {
        const string Ending = "SCRAPPER went in as spare parts and came out a champion.\nIt keeps the belt in the same drawer as everything else it has bolted on.";

        public override void OnEnter()
        {
            ArcadeRun run = GameFlow.Arcade;
            MenuStage.Show(App, new Color(1f, 0.75f, 0.15f));
            MenuStage.SetRobot(1, null, false, 0f, -1);
            MenuStage.SetRobot(0, RobotLook.BaseId, false, 2.8f, -1);
            MenuStage.SetClip(0, "win");
            Header("CIRCUIT CHAMPION!", UiKit.Red);
            UiKit.Label("Name", Root, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(100f, 170f), new Vector2(900f, 170f), "SCRAPPER", 190, UiKit.Yellow, TextAnchor.MiddleLeft);
            Image panel = UiKit.Panel("Story", Root, new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(90f, 60f), new Vector2(980f, 250f), UiKit.Paper);
            UiKit.Paragraph("Text", panel.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 200f), Ending, 36, UiKit.Ink, TextAnchor.MiddleLeft);
            string stats = "ALL " + (run != null ? run.Opponents.Length : 6) + " PATHS BEATEN" + (run != null && run.Continues > 0 ? "   CONTINUES USED: " + run.Continues : "   NO CONTINUES!");
            UiKit.Label("Stats", Root, new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(100f, -220f), new Vector2(980f, 60f), stats, 44, UiKit.Yellow, TextAnchor.MiddleLeft);
            UiKit.Label("Thanks", Root, new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(100f, -290f), new Vector2(980f, 50f), "THANKS FOR PLAYING SCRAP CIRCUIT", 34, Color.white, TextAnchor.MiddleLeft);
            Hint.text = "PRESS L TO RETURN TO THE MAIN MENU";
            App.Audio.Play("match_win", 1f, 0f);
            App.Audio.Play("crowd_cheer", 1f, 0f);
        }

        public override void OnUpdate(float dt)
        {
            Age += dt;
            MenuStage.Update(dt);
            MenuInput m = In;
            if (Age > 1.5f && (m.Confirm || m.Cancel || m.Start)) GameFlow.ToMainMenu(App);
        }
    }
}
