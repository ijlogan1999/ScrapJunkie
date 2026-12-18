using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ScrapCircuit.Sim;
using SimEventType = ScrapCircuit.Sim.EventType;
using SimRect = ScrapCircuit.Sim.Rect;

namespace ScrapCircuit.Game
{
    /// <summary>
    /// Training and debug overlays: hitbox/hurtbox display, input display (with button pairs), frame data readout,
    /// combo damage, plus the dummy/infinite/upgrade toggles that the training menu drives.
    /// Hotkeys (training mode): F1 hitboxes, F2 inputs, F3 frame data, F4 dummy mode, F5 reset position,
    /// F6 infinite meter, F7 infinite health, F8 frame step while paused.
    /// </summary>
    public sealed class TrainingTools
    {
        public bool ShowHitboxes, ShowInputs, ShowFrameData;
        /// <summary>Set false when a menu wants to own the function keys.</summary>
        public bool HotkeysEnabled = true;

        readonly MatchRunner match;
        readonly GameSim sim;
        readonly RectTransform root, boxLayer;
        readonly List<Image> boxes = new List<Image>();
        int boxCount;
        readonly Text inputText, frameText, helpText;
        readonly SimRect[] rectBuf = new SimRect[8];

        struct InputEntry { public int Bits, Frames; }
        readonly List<InputEntry> history = new List<InputEntry>();
        string lastMoveInfo = "", lastComboInfo = "";
        int resetPreset;

        public bool IsTraining { get { return match.Setup.Mode == MatchMode.Training; } }

        public TrainingTools(MatchRunner m, RectTransform uiRoot)
        {
            match = m; sim = m.Sim;
            root = UiKit.Fill("Training", uiRoot);
            boxLayer = UiKit.Fill("Boxes", root);
            inputText = UiKit.Label("Inputs", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -190f), new Vector2(420f, 620f), "", 30, Color.white, TextAnchor.UpperLeft);
            frameText = UiKit.Label("FrameData", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(900f, 110f), "", 30, Color.white, TextAnchor.LowerCenter);
            helpText = UiKit.Label("Help", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(1500f, 70f), "", 24, new Color(1f, 1f, 1f, 0.85f), TextAnchor.UpperCenter);
            ShowInputs = m.App.Settings.InputDisplay || IsTraining;
            ShowFrameData = IsTraining;
            if (IsTraining)
            {
                sim.Training.Dummy = DummyMode.Stand;
                sim.Training.InfiniteHealth = true;
            }
        }

        // ------------------------------------------------------------ API for the training menu

        public DummyMode Dummy { get { return sim.Training.Dummy; } set { sim.Training.Dummy = value; } }
        public bool InfiniteHealth { get { return sim.Training.InfiniteHealth; } set { sim.Training.InfiniteHealth = value; } }
        public bool InfiniteMeter { get { return sim.Training.InfiniteMeter; } set { sim.Training.InfiniteMeter = value; } }

        public void CycleDummy()
        {
            int next = ((int)sim.Training.Dummy + 1) % 6;
            sim.Training.Dummy = (DummyMode)next;
        }

        public static string DummyName(DummyMode d)
        {
            switch (d)
            {
                case DummyMode.Controlled: return "CPU / PLAYER 2";
                case DummyMode.Stand: return "STAND";
                case DummyMode.Crouch: return "CROUCH";
                case DummyMode.Jump: return "JUMP";
                case DummyMode.BlockAll: return "BLOCK ALL";
                default: return "BLOCK AFTER FIRST HIT";
            }
        }

        /// <summary>preset: 0 mid-screen, 1 player cornered left, 2 dummy cornered right.</summary>
        public void ResetPositions(int preset)
        {
            sim.ResetPositions(preset);
            match.Camera.Snap(sim, match.Robots);
        }

        public void SetUpgrade(int player, Upgrade u, bool on) { sim.SetUpgrade(player, u, on); }
        public bool HasUpgrade(int player, Upgrade u) { return sim.S.F[player].Has(u); }
        public void SetCard(int player, int card, bool on) { sim.SetCard(player, card, on); }
        public bool HasCard(int player, int card) { return sim.HasCard(player, card); }
        public bool CanTake(int player, int card) { CardDef c = sim.Data.Card(card); return c != null && sim.CardAvailable(player, c); }
        /// <summary>Sets the build's path (-1 = none): swaps the chassis and the super.</summary>
        public void SetPath(int player, int path) { sim.SetPath(player, path); }
        public int Path(int player) { return sim.S.F[player].Path; }
        /// <summary>Strips every card and the path: back to a blank SCRAPPER.</summary>
        public void ClearBuild(int player)
        {
            for (int i = 0; i < sim.Data.Cards.Count; i++) sim.SetCard(player, sim.Data.Cards[i].Id, false);
            sim.SetPath(player, -1);
        }
        public void FillMeter(int player) { sim.SetMeter(player, sim.T.MeterMax); }

        /// <summary>Advances one frame while the match is paused.</summary>
        public void FrameStep() { if (match.Paused) match.StepOnce(); }

        // ------------------------------------------------------------ per-step bookkeeping

        public void AfterStep()
        {
            int bits = match.LastInput0;
            if (history.Count > 0 && history[0].Bits == bits)
            {
                InputEntry e = history[0];
                if (e.Frames < 999) e.Frames++;
                history[0] = e;
            }
            else
            {
                history.Insert(0, new InputEntry { Bits = bits, Frames = 1 });
                if (history.Count > 16) history.RemoveAt(history.Count - 1);
            }
        }

        public void HandleEvent(SimEvent e)
        {
            if (e.Type == SimEventType.MoveStart && e.Player == 0)
            {
                MoveDef mv = e.A >= 0 && e.A < sim.Data.Moves.Count ? sim.Data.Moves[e.A] : null;
                if (mv != null)
                {
                    var sb = new StringBuilder();
                    sb.Append(string.IsNullOrEmpty(mv.Name) ? mv.Id : mv.Name).Append("   ");
                    sb.Append("STARTUP ").Append(mv.Startup).Append("  ACTIVE ").Append(mv.Active).Append("  RECOVERY ").Append(mv.Recovery);
                    if (mv.Hitboxes.Length > 0)
                    {
                        sb.Append("\nDAMAGE ").Append(mv.Hit.Damage);
                        sb.Append("   ON HIT ").Append(Signed(mv.AdvantageOnHit)).Append("   ON BLOCK ").Append(Signed(mv.AdvantageOnBlock));
                        sb.Append("   ").Append(mv.Hit.Guard == Guard.Low ? "LOW" : mv.Hit.Guard == Guard.High ? "OVERHEAD" : mv.Hit.Guard == Guard.Unblockable ? "UNBLOCKABLE" : "MID");
                    }
                    lastMoveInfo = sb.ToString();
                }
            }
            else if (e.Type == SimEventType.ComboEnd && e.Player == 1 && e.A > 0)
            {
                lastComboInfo = "LAST COMBO: " + e.A + " HITS, " + e.B + " DAMAGE";
            }
        }

        static string Signed(int v) { return v > 0 ? "+" + v : v.ToString(); }

        // ------------------------------------------------------------ per-frame

        public void Update(float dt)
        {
            if (IsTraining && HotkeysEnabled)
            {
                if (InputManager.KeyDown(Key.F1)) ShowHitboxes = !ShowHitboxes;
                if (InputManager.KeyDown(Key.F2)) ShowInputs = !ShowInputs;
                if (InputManager.KeyDown(Key.F3)) ShowFrameData = !ShowFrameData;
                if (InputManager.KeyDown(Key.F4)) CycleDummy();
                if (InputManager.KeyDown(Key.F5)) { ResetPositions(resetPreset); resetPreset = (resetPreset + 1) % 3; }
                if (InputManager.KeyDown(Key.F6)) InfiniteMeter = !InfiniteMeter;
                if (InputManager.KeyDown(Key.F7)) InfiniteHealth = !InfiniteHealth;
                if (InputManager.KeyDown(Key.F8)) FrameStep();
            }

            helpText.gameObject.SetActive(IsTraining);
            if (IsTraining)
            {
                helpText.text = "DUMMY: " + DummyName(sim.Training.Dummy)
                    + "    INF HEALTH " + (InfiniteHealth ? "ON" : "OFF") + "    INF METER " + (InfiniteMeter ? "ON" : "OFF")
                    + "\nF1 HITBOXES   F2 INPUTS   F3 FRAME DATA   F4 DUMMY   F5 RESET   F6 METER   F7 HEALTH   START: MENU";
            }

            inputText.gameObject.SetActive(ShowInputs);
            if (ShowInputs) inputText.text = BuildInputText();

            frameText.gameObject.SetActive(ShowFrameData);
            if (ShowFrameData) frameText.text = lastMoveInfo + (lastComboInfo.Length > 0 ? "\n" + lastComboInfo : "");

            DrawBoxes();
        }

        string BuildInputText()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < history.Count; i++)
            {
                InputEntry e = history[i];
                string d = DirText(e.Bits), b = ButtonText(e.Bits);
                if (d.Length == 0 && b.Length == 0) d = ".";
                sb.Append(e.Frames.ToString().PadLeft(3)).Append("  ").Append(d);
                if (b.Length > 0) sb.Append(d.Length > 0 ? " " : "").Append(b);
                string action = ChordName(e.Bits);
                if (action.Length > 0) sb.Append("  (").Append(action).Append(")");
                sb.Append('\n');
            }
            return sb.ToString();
        }

        public static string DirText(int bits)
        {
            string v = (bits & Btn.Up) != 0 ? "UP" : (bits & Btn.Down) != 0 ? "DOWN" : "";
            string h = (bits & Btn.Left) != 0 ? "LEFT" : (bits & Btn.Right) != 0 ? "RIGHT" : "";
            return v.Length > 0 && h.Length > 0 ? v + "-" + h : v + h;
        }

        public static string ButtonText(int bits)
        {
            var sb = new StringBuilder();
            if ((bits & Btn.L) != 0) sb.Append("L");
            if ((bits & Btn.M) != 0) sb.Append(sb.Length > 0 ? "+M" : "M");
            if ((bits & Btn.H) != 0) sb.Append(sb.Length > 0 ? "+H" : "H");
            if ((bits & Btn.S) != 0) sb.Append(sb.Length > 0 ? "+S" : "S");
            return sb.ToString();
        }

        /// <summary>Name of the universal action a button combination performs (for the input display).</summary>
        public static string ChordName(int bits)
        {
            int a = bits & Btn.Attack;
            bool down = (bits & Btn.Down) != 0;
            if ((a & (Btn.L | Btn.M | Btn.H)) == (Btn.L | Btn.M | Btn.H)) return "SUPER";
            if (a == (Btn.L | Btn.M | Btn.S)) return "EMP";
            if (a == (Btn.M | Btn.H | Btn.S)) return "GRAPPLE";
            if (a == (Btn.L | Btn.M)) return "GRAB";
            if (a == (Btn.M | Btn.H)) return down ? "DASH / STOMP" : "DASH";
            if (a == (Btn.L | Btn.H)) return down ? "PARRY / TURRET" : "PARRY";
            if (a == (Btn.L | Btn.S)) return "SPECIAL 2";
            if (a == (Btn.M | Btn.S)) return "SPECIAL 3";
            if (a == (Btn.H | Btn.S)) return "SPECIAL 4";
            if (a == Btn.S) return "SPECIAL 1";
            return "";
        }

        // ------------------------------------------------------------ hitbox display

        void DrawBoxes()
        {
            boxCount = 0;
            if (ShowHitboxes)
            {
                for (int p = 0; p < 2; p++)
                {
                    FighterState f = sim.S.F[p];
                    bool invuln = f.Invuln > 0;
                    Box(sim.Hurtbox(p), invuln ? new Color(1f, 1f, 1f, 0.25f) : new Color(0.2f, 0.9f, 0.3f, 0.30f));
                    int n = sim.ActiveHitboxes(p, rectBuf);
                    for (int i = 0; i < n; i++) Box(rectBuf[i], new Color(1f, 0.1f, 0.1f, 0.45f));
                }
                for (int i = 0; i < sim.S.A.Length; i++)
                {
                    if (!sim.S.A[i].Active) continue;
                    SimRect r;
                    if (sim.ActorHurtbox(i, out r)) Box(r, new Color(0.2f, 0.7f, 1f, 0.30f));
                    if (sim.ActorHitbox(i, out r)) Box(r, new Color(1f, 0.55f, 0.1f, 0.45f));
                }
            }
            for (int i = boxCount; i < boxes.Count; i++)
                if (boxes[i].gameObject.activeSelf) boxes[i].gameObject.SetActive(false);
        }

        void Box(SimRect r, Color color)
        {
            Image img;
            if (boxCount < boxes.Count) img = boxes[boxCount];
            else
            {
                img = UiKit.Image("Box", boxLayer, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.one, color);
                boxes.Add(img);
            }
            boxCount++;
            Vector2 a = match.Camera.WorldToCanvas(new Vector3(r.X0 / 1000f, r.Y0 / 1000f, 0f));
            Vector2 b = match.Camera.WorldToCanvas(new Vector3(r.X1 / 1000f, r.Y1 / 1000f, 0f));
            img.rectTransform.anchoredPosition = new Vector2(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y));
            img.rectTransform.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
            img.color = color;
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
        }
    }
}
