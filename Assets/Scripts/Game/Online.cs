using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Game
{
    /// <summary>What an online match needs on top of a normal MatchSetup.</summary>
    public sealed class OnlineMatch
    {
        public UdpLink Link;
        public int Local;           // which fighter this machine controls: the host is 0 (left), the joiner 1 (right)
        public int InputDelay = 2;
        public ushort MatchId;
    }

    /// <summary>
    /// The connection to the other player. It outlives a single match so a rematch reuses it.
    /// Direct connection only: one player hosts on a UDP port, the other joins by address.
    /// </summary>
    public static class OnlineFlow
    {
        public static UdpLink Link;
        public static bool Host;
        public static string JoinAddress = "";

        public static bool Supported { get { return Application.platform != RuntimePlatform.WebGLPlayer; } }

        public static void Close()
        {
            if (Link != null) { Link.Dispose(); Link = null; }
        }

        /// <summary>Leave the current match (telling the other side) and go to the online menu with a message.</summary>
        public static void LeaveMatch(GameApp app, RollbackSession net, string message)
        {
            if (net != null) net.SendBye();
            Close();
            ToOnlineMenu(app, message);
        }

        public static void ToOnlineMenu(GameApp app, string message)
        {
            app.Transition(() =>
            {
                app.SetRoot(new MainMenuScreen());
                app.Push(new ModeSelectScreen());
                app.Push(new OnlineMenuScreen(message));
            });
        }

        /// <summary>This computer's IPv4 addresses, for the host to read out to the joiner.</summary>
        public static List<string> LocalAddresses()
        {
            var list = new List<string>();
            try
            {
                foreach (IPAddress a in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) list.Add(a.ToString());
            }
            catch (Exception) { }
            return list;
        }

        public static MatchSetup BuildSetup(GameApp app, NetLobby lobby)
        {
            int scrap = GameFlow.BaseRobot(app.Data);
            int local = Host ? 0 : 1;
            return new MatchSetup
            {
                Robot0 = scrap, Robot1 = scrap, Mode = MatchMode.Online, Seed = lobby.Seed, RoundsToWin = lobby.RoundsToWin,
                Stage = (int)(lobby.Seed % 2u),
                Title0 = local == 0 ? "YOU" : "RIVAL", Title1 = local == 1 ? "YOU" : "RIVAL",
                Online = new OnlineMatch { Link = Link, Local = local, InputDelay = lobby.InputDelay, MatchId = lobby.MatchId }
            };
        }
    }

    // ====================================================================== online menu

    public sealed class OnlineMenuScreen : MenuScreenBase
    {
        readonly MenuList list = new MenuList();
        string message;

        public OnlineMenuScreen(string message = null) { this.message = message; }

        public override void OnEnter()
        {
            Header("ONLINE VERSUS", UiKit.Purple);
            list.Accent = UiKit.Purple;
            list.Add("HOST A MATCH", HostMatch);
            list.Add("JOIN A MATCH", () => App.Push(new OnlineJoinScreen()));
            list.Add("HOW TO CONNECT", () => App.Push(new OnlineHelpScreen()));
            list.Build(Root, new Vector2(0f, 0.5f), new Vector2(470f, 230f), 700f, 112f, 54);
            UiKit.Paragraph("Blurb", Root, new Vector2(0f, 0.5f), new Vector2(0f, 1f), new Vector2(130f, -170f), new Vector2(760f, 200f),
                "Play a friend over the internet. One of you hosts, the other joins with the host's address.", 36, Color.white);
            if (!string.IsNullOrEmpty(message))
                UiKit.Paragraph("Message", Root, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-120f, 120f), new Vector2(760f, 300f), message, 40, UiKit.Yellow);
            Hint.text = NavHint;
        }

        void HostMatch()
        {
            if (!OnlineFlow.Supported) { App.Pop(); App.Push(new OnlineMenuScreen("Online play is not available in the web build.")); return; }
            OnlineFlow.Close();
            try { OnlineFlow.Link = UdpLink.Listen(UdpLink.DefaultPort); }
            catch (Exception e)
            {
                Debug.LogWarning("Could not host: " + e.Message);
                App.Pop(); App.Push(new OnlineMenuScreen("Could not open port " + UdpLink.DefaultPort + ". Is another copy of the game already hosting on this computer?"));
                return;
            }
            OnlineFlow.Host = true;
            App.Push(new OnlineConnectScreen());
        }

        public override void OnUpdate(float dt)
        {
            MenuStage.Update(dt);
            MenuInput m = In;
            if (m.Cancel) { Back(); return; }
            list.Update(m, App.Audio, dt);
        }
    }

    public sealed class OnlineHelpScreen : MenuScreenBase
    {
        public override void OnEnter()
        {
            Header("HOW TO CONNECT", UiKit.Purple);
            string text =
                "<color=#FFD61A>BOTH PLAYERS</color>\nUse the exact same build of the game.\n\n" +
                "<color=#FFD61A>EASIEST: A VIRTUAL LAN APP</color>\nBoth install a free app such as Tailscale or ZeroTier and join the same network.\n" +
                "The host picks HOST A MATCH and reads out the address that app gave their computer.\nThe other player picks JOIN A MATCH and types it in.\n\n" +
                "<color=#FFD61A>WITHOUT AN APP</color>\nThe host forwards UDP port " + UdpLink.DefaultPort + " on their router to their computer and\n" +
                "gives the joiner their public internet address.\n\n" +
                "<color=#FFD61A>SAME HOUSE OR SAME COMPUTER</color>\nUse the host's local address, or 127.0.0.1 for two copies on one computer.\n\n" +
                "The host plays on the left. Nobody can pause an online match.";
            UiKit.Paragraph("Text", Root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(110f, -210f), new Vector2(1700f, 800f), text, 34, Color.white);
            Hint.text = "BACK: M (I, BACKSPACE, PAD Y)";
        }

        public override void OnUpdate(float dt)
        {
            MenuStage.Update(dt);
            MenuInput m = In;
            if (m.Cancel || m.Confirm) Back();
        }
    }

    // ====================================================================== join: type the host's address

    public sealed class OnlineJoinScreen : MenuScreenBase
    {
        Text field, error;
        string text = "";
        bool hooked;

        public override void OnEnter()
        {
            Header("JOIN A MATCH", UiKit.Purple);
            text = !string.IsNullOrEmpty(OnlineFlow.JoinAddress) ? OnlineFlow.JoinAddress : (App.Settings.LastOnlineAddress ?? "");
            UiKit.Label("Ask", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 190f), new Vector2(1500f, 70f), "TYPE THE HOST'S ADDRESS", 56, Color.white);
            Image box = UiKit.Panel("Box", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1100f, 130f), UiKit.Ink);
            field = UiKit.Label("Field", box.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060f, 110f), "", 72, UiKit.Yellow, TextAnchor.MiddleCenter, false);
            UiKit.Label("Eg", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(1500f, 50f),
                "For example 100.64.0.5 or 192.168.1.20. Add :port only if the host changed it.", 32, new Color(1f, 1f, 1f, 0.8f));
            error = UiKit.Label("Error", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -150f), new Vector2(1600f, 60f), "", 40, UiKit.Red);
            Hint.text = "ENTER: CONNECT     ESC: BACK     CTRL+V: PASTE     BACKSPACE: DELETE";
            if (Keyboard.current != null) { Keyboard.current.onTextInput += OnChar; hooked = true; }
        }

        public override void OnExit()
        {
            if (hooked && Keyboard.current != null) Keyboard.current.onTextInput -= OnChar;
            hooked = false;
        }

        void OnChar(char c)
        {
            if (!IsTop || Age < 0.2f || text.Length >= 60) return;      // the key press that opened this screen is not text
            if (char.IsLetterOrDigit(c) || c == '.' || c == ':' || c == '-') text += c;
        }

        public override void OnUpdate(float dt)
        {
            MenuStage.Update(dt);
            Age += dt;
            Keyboard k = Keyboard.current;
            if (k != null)
            {
                if (k.backspaceKey.wasPressedThisFrame && text.Length > 0) text = text.Substring(0, text.Length - 1);
                if ((k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed) && k.vKey.wasPressedThisFrame)
                {
                    string clip = GUIUtility.systemCopyBuffer ?? "";
                    foreach (char c in clip.Trim()) if (text.Length < 60 && (char.IsLetterOrDigit(c) || c == '.' || c == ':' || c == '-')) text += c;
                }
                if (k.escapeKey.wasPressedThisFrame) { Back(); return; }
                if (Age > 0.2f && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) { Connect(); return; }
            }
            field.text = text + ((int)(Age * 2f) % 2 == 0 ? "_" : " ");
        }

        void Connect()
        {
            if (!OnlineFlow.Supported) { error.text = "Online play is not available in the web build."; return; }
            OnlineFlow.Close();
            try { OnlineFlow.Link = UdpLink.Connect(text); }
            catch (Exception e)
            {
                error.text = e is ArgumentException ? e.Message.ToUpperInvariant() : "COULD NOT FIND THAT ADDRESS";
                App.Audio.PlayUi("ui_back");
                return;
            }
            OnlineFlow.Host = false;
            OnlineFlow.JoinAddress = text;
            App.Settings.LastOnlineAddress = text;
            App.Settings.Save();
            App.Audio.PlayUi("ui_select");
            App.Push(new OnlineConnectScreen());
        }
    }

    // ====================================================================== waiting room: handshake, then the match

    /// <summary>
    /// Runs the handshake on the current link. The host waits for a joiner; the joiner keeps knocking until the
    /// host answers. Used for the first match and again for every rematch.
    /// </summary>
    public sealed class OnlineConnectScreen : MenuScreenBase
    {
        NetLobby lobby;
        Text status, detail;
        float acc;
        bool started;

        public override void OnEnter()
        {
            Application.runInBackground = true;
            Header(OnlineFlow.Host ? "HOSTING" : "JOINING", UiKit.Purple);
            status = UiKit.Label("Status", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(1700f, 90f), "", 64, Color.white);
            detail = UiKit.Paragraph("Detail", Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, 60f), new Vector2(1500f, 500f), "", 38, new Color(1f, 1f, 1f, 0.9f), TextAnchor.UpperCenter);
            Hint.text = "BACK: M (I, BACKSPACE, PAD Y)";
            if (OnlineFlow.Link == null) { status.text = "NO CONNECTION"; return; }
            lobby = new NetLobby(OnlineFlow.Link, OnlineFlow.Host, App.Data.Fingerprint, GameFlow.NewSeed(), 0, 2);
            if (OnlineFlow.Host)
            {
                List<string> mine = OnlineFlow.LocalAddresses();
                string addresses = mine.Count > 0 ? string.Join("     ", mine.ToArray()) : "(none found)";
                detail.text = "This computer's addresses:\n<color=#FFD61A>" + addresses + "</color>\n\nPort " + OnlineFlow.Link.LocalPort +
                    " (UDP). Give the joiner the address they can reach:\nyour virtual LAN address, or your public address if you forwarded the port.";
            }
            else detail.text = "Host: <color=#FFD61A>" + OnlineFlow.JoinAddress + "</color>";
        }

        public override void OnUpdate(float dt)
        {
            MenuStage.Update(dt);
            Age += dt;
            MenuInput m = In;
            if (m.Cancel && !started)
            {
                // Backing out of the waiting room drops the connection.
                OnlineFlow.Close();
                Back();
                return;
            }
            if (lobby == null || started) return;
            acc += Mathf.Min(dt, 0.1f);
            while (acc >= MatchRunner.Tick) { acc -= MatchRunner.Tick; lobby.Tick(); }

            string dots = new string('.', 1 + (int)(Age * 2f) % 3);
            if (lobby.State == LobbyState.Failed) { status.text = "CANNOT PLAY"; status.color = UiKit.Red; detail.text = lobby.Error; return; }
            if (lobby.State == LobbyState.Connected)
            {
                started = true;
                status.text = "CONNECTED!"; status.color = UiKit.Green;
                MatchSetup setup = OnlineFlow.BuildSetup(App, lobby);
                App.Audio.PlayUi("ui_select");
                App.Transition(() => { MenuStage.Hide(); App.SetRoot(new MatchScreen(setup)); });
                return;
            }
            if (OnlineFlow.Host) status.text = lobby.PeerSeen ? "OPPONENT FOUND" + dots : "WAITING FOR AN OPPONENT" + dots;
            else
            {
                status.text = "CONNECTING" + dots;
                if (Age > 8f && detail.text.IndexOf("No answer") < 0)
                    detail.text += "\n\nNo answer yet. Check the address, that the host is on the HOSTING screen,\nand that the host's port or virtual LAN app is set up.";
            }
        }
    }
}
