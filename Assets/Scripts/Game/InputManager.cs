using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Game
{
    /// <summary>Which devices a player listens to.</summary>
    public enum DeviceMode { Auto, KeyboardOnly, GamepadOnly, None }

    /// <summary>One frame of menu navigation for a player (edge-triggered, with key repeat on directions).</summary>
    public struct MenuInput
    {
        public bool Up, Down, Left, Right, Confirm, Cancel, Start, Alt;
        public bool Any { get { return Up || Down || Left || Right || Confirm || Cancel || Start || Alt; } }
    }

    /// <summary>One player's controls: an action map built in code, rebindable, saved to disk.</summary>
    public sealed class PlayerControls
    {
        public static readonly string[] ActionNames = { "Up", "Down", "Left", "Right", "L", "M", "H", "S", "Start" };
        public static readonly int[] ActionBits = { Btn.Up, Btn.Down, Btn.Left, Btn.Right, Btn.L, Btn.M, Btn.H, Btn.S, 0 };

        public readonly int Index;
        public readonly InputActionMap Map;
        public readonly InputAction[] Actions = new InputAction[ActionNames.Length];
        public DeviceMode Mode = DeviceMode.Auto;
        public Gamepad Pad;                       // assigned gamepad (null = none)

        readonly bool[] held = new bool[ActionNames.Length];
        readonly bool[] pressed = new bool[ActionNames.Length];
        readonly float[] repeatAt = new float[4];
        MenuInput menu;

        static readonly string[][] KeyDefaults =
        {
            new[] { "<Keyboard>/w", "<Keyboard>/s", "<Keyboard>/a", "<Keyboard>/d", "<Keyboard>/u", "<Keyboard>/i", "<Keyboard>/o", "<Keyboard>/j", "<Keyboard>/escape" },
            new[] { "<Keyboard>/upArrow", "<Keyboard>/downArrow", "<Keyboard>/leftArrow", "<Keyboard>/rightArrow", "<Keyboard>/numpad4", "<Keyboard>/numpad5", "<Keyboard>/numpad6", "<Keyboard>/numpad1", "<Keyboard>/numpadEnter" }
        };
        static readonly string[] PadDefaults =
        {
            "<Gamepad>/dpad/up", "<Gamepad>/dpad/down", "<Gamepad>/dpad/left", "<Gamepad>/dpad/right",
            "<Gamepad>/buttonWest", "<Gamepad>/buttonNorth", "<Gamepad>/rightShoulder", "<Gamepad>/buttonSouth", "<Gamepad>/start"
        };
        static readonly string[] StickDefaults = { "<Gamepad>/leftStick/up", "<Gamepad>/leftStick/down", "<Gamepad>/leftStick/left", "<Gamepad>/leftStick/right" };

        public PlayerControls(int index)
        {
            Index = index;
            Map = new InputActionMap("P" + (index + 1));
            for (int i = 0; i < ActionNames.Length; i++)
            {
                InputAction a = Map.AddAction(ActionNames[i], InputActionType.Button);
                a.AddBinding(KeyDefaults[index][i], groups: "Keyboard");      // binding 0: keyboard
                a.AddBinding(PadDefaults[i], groups: "Gamepad");              // binding 1: gamepad
                if (i < 4) a.AddBinding(StickDefaults[i], groups: "Gamepad"); // binding 2: left stick (directions)
                Actions[i] = a;
            }
            LoadBindings();
            Map.Enable();
        }

        string BindingsPath { get { return Path.Combine(Application.persistentDataPath, "bindings_p" + (Index + 1) + ".json"); } }

        public void SaveBindings()
        {
            try { File.WriteAllText(BindingsPath, Map.SaveBindingOverridesAsJson()); }
            catch (Exception e) { Debug.LogWarning("Could not save bindings: " + e.Message); }
        }

        public void LoadBindings()
        {
            try
            {
                if (File.Exists(BindingsPath)) Map.LoadBindingOverridesFromJson(File.ReadAllText(BindingsPath));
            }
            catch (Exception e) { Debug.LogWarning("Could not load bindings: " + e.Message); }
        }

        public void ResetBindings()
        {
            Map.RemoveAllBindingOverrides();
            SaveBindings();
        }

        /// <summary>Human-readable name of the current binding ("W", "Button West"...).</summary>
        public string BindingName(int action, bool gamepad)
        {
            try
            {
                return Actions[action].GetBindingDisplayString(gamepad ? 1 : 0);
            }
            catch (Exception) { return "?"; }
        }

        InputActionRebindingExtensions.RebindingOperation rebind;
        public bool Rebinding { get { return rebind != null; } }

        /// <summary>Starts an interactive rebind of one action. Escape cancels. onDone(true) when a new control was bound.</summary>
        public void StartRebind(int action, bool gamepad, Action<bool> onDone)
        {
            CancelRebind();
            InputAction a = Actions[action];
            Map.Disable();
            rebind = a.PerformInteractiveRebinding(gamepad ? 1 : 0)
                .WithControlsHavingToMatchPath(gamepad ? "<Gamepad>" : "<Keyboard>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.1f)
                .OnComplete(op => FinishRebind(true, onDone))
                .OnCancel(op => FinishRebind(false, onDone));
            rebind.Start();
        }

        void FinishRebind(bool ok, Action<bool> onDone)
        {
            if (rebind != null) { rebind.Dispose(); rebind = null; }
            Map.Enable();
            if (ok) SaveBindings();
            if (onDone != null) onDone(ok);
        }

        public void CancelRebind()
        {
            if (rebind != null) rebind.Cancel();
        }

        /// <summary>Restricts the map to this player's devices.</summary>
        public void ApplyDevices()
        {
            var list = new List<InputDevice>();
            if ((Mode == DeviceMode.Auto || Mode == DeviceMode.KeyboardOnly) && Keyboard.current != null) list.Add(Keyboard.current);
            if ((Mode == DeviceMode.Auto || Mode == DeviceMode.GamepadOnly) && Pad != null) list.Add(Pad);
            Map.devices = new ReadOnlyArray<InputDevice>(list.ToArray());
        }

        /// <summary>Samples the devices once per rendered frame.</summary>
        public void Poll(float now)
        {
            bool active = Mode != DeviceMode.None && !Rebinding;
            for (int i = 0; i < Actions.Length; i++)
            {
                bool h = active && Actions[i].IsPressed();
                pressed[i] = h && !held[i];
                held[i] = h;
            }
            menu = new MenuInput();
            for (int d = 0; d < 4; d++)
            {
                bool fire = pressed[d];
                if (pressed[d]) repeatAt[d] = now + 0.40f;
                else if (held[d] && now >= repeatAt[d]) { fire = true; repeatAt[d] = now + 0.11f; }
                if (d == 0) menu.Up = fire; else if (d == 1) menu.Down = fire; else if (d == 2) menu.Left = fire; else menu.Right = fire;
            }
            menu.Confirm = pressed[4] || pressed[7];     // L or S
            menu.Cancel = pressed[5];                    // M
            menu.Alt = pressed[6];                       // H
            menu.Start = pressed[8];
            // Gamepad B / Circle always works as Back in menus, whatever M is bound to.
            if (active && Pad != null && Mode != DeviceMode.KeyboardOnly && Pad.buttonEast.wasPressedThisFrame) menu.Cancel = true;
        }

        /// <summary>Current gameplay input bits (SOCD cleaned: left+right = neutral, up+down = up).</summary>
        public int Bits
        {
            get
            {
                int b = 0;
                for (int i = 0; i < 8; i++) if (held[i]) b |= ActionBits[i];
                swallow &= b;          // a swallowed button comes back once it has been released
                b &= ~swallow;
                if ((b & (Btn.Left | Btn.Right)) == (Btn.Left | Btn.Right)) b &= ~(Btn.Left | Btn.Right);
                if ((b & (Btn.Up | Btn.Down)) == (Btn.Up | Btn.Down)) b &= ~Btn.Down;
                return b;
            }
        }

        int swallow;
        /// <summary>Ignores the attack buttons that are held right now until they are released, so the press that
        /// closed a menu does not also attack.</summary>
        public void SwallowHeld()
        {
            swallow = 0;
            for (int i = 4; i < 8; i++) if (held[i]) swallow |= ActionBits[i];
        }

        public bool Held(int action) { return held[action]; }
        public bool Pressed(int action) { return pressed[action]; }
        public bool StartPressed { get { return pressed[8]; } }
        public MenuInput Menu { get { return menu; } }
        public bool AnyPressed { get { for (int i = 0; i < pressed.Length; i++) if (pressed[i]) return true; return false; } }
    }

    /// <summary>Owns both players' controls, assigns gamepads, and exposes merged menu input.</summary>
    public sealed class InputManager
    {
        public readonly PlayerControls[] Players = { new PlayerControls(0), new PlayerControls(1) };
        MenuInput keyboardMenu;

        public InputManager()
        {
            AutoAssign();
            InputSystem.onDeviceChange += OnDeviceChange;
        }

        public void Dispose()
        {
            InputSystem.onDeviceChange -= OnDeviceChange;
            for (int i = 0; i < Players.Length; i++) Players[i].Map.Disable();
        }

        void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (change == InputDeviceChange.Added || change == InputDeviceChange.Removed
                || change == InputDeviceChange.Disconnected || change == InputDeviceChange.Reconnected)
                AutoAssign();
        }

        /// <summary>Default assignment: P1 = keyboard (WASD side) + first gamepad, P2 = keyboard (arrow side) + second gamepad.
        /// Explicit choices made with Assign are kept while their gamepad stays connected.</summary>
        public void AutoAssign()
        {
            var pads = Gamepad.all;
            for (int p = 0; p < 2; p++)
            {
                PlayerControls pc = Players[p];
                bool stillThere = false;
                if (pc.Pad != null)
                    for (int i = 0; i < pads.Count; i++) if (pads[i] == pc.Pad) stillThere = true;
                if (!stillThere) pc.Pad = null;
            }
            for (int p = 0; p < 2; p++)
            {
                PlayerControls pc = Players[p];
                if (pc.Pad == null && pc.Mode != DeviceMode.KeyboardOnly && pc.Mode != DeviceMode.None)
                {
                    for (int i = 0; i < pads.Count; i++)
                    {
                        if (pads[i] != Players[1 - p].Pad) { pc.Pad = pads[i]; break; }
                    }
                }
                pc.ApplyDevices();
            }
        }

        /// <summary>Explicit device choice for a player (used by the character select "press a button to join").</summary>
        public void Assign(int player, DeviceMode mode, Gamepad pad)
        {
            PlayerControls pc = Players[player];
            pc.Mode = mode;
            if (mode == DeviceMode.KeyboardOnly || mode == DeviceMode.None) pc.Pad = null;
            else if (pad != null)
            {
                if (Players[1 - player].Pad == pad) { Players[1 - player].Pad = null; Players[1 - player].ApplyDevices(); }
                pc.Pad = pad;
            }
            pc.ApplyDevices();
            AutoAssign();
        }

        /// <summary>Cycles a player's device: keyboard + gamepad, keyboard only, then each connected gamepad alone.</summary>
        public void CycleDevice(int player, int d)
        {
            var pads = Gamepad.all;
            int options = 2 + pads.Count;
            PlayerControls pc = Players[player];
            int cur = pc.Mode == DeviceMode.Auto ? 0 : pc.Mode == DeviceMode.KeyboardOnly ? 1 : 2 + Mathf.Max(0, IndexOfPad(pc.Pad));
            cur = (cur + d + options) % options;
            if (cur == 0) Assign(player, DeviceMode.Auto, null);
            else if (cur == 1) Assign(player, DeviceMode.KeyboardOnly, null);
            else Assign(player, DeviceMode.GamepadOnly, pads[cur - 2]);
        }

        /// <summary>Short description of what a player is using, for UI.</summary>
        public string DeviceLabel(int player)
        {
            PlayerControls pc = Players[player];
            if (pc.Mode == DeviceMode.None) return "NONE";
            string kb = player == 0 ? "KEYBOARD (WASD)" : "KEYBOARD (ARROWS)";
            if (pc.Mode == DeviceMode.KeyboardOnly || pc.Pad == null) return pc.Mode == DeviceMode.GamepadOnly ? "NO GAMEPAD" : kb;
            string pad = "GAMEPAD " + (IndexOfPad(pc.Pad) + 1);
            return pc.Mode == DeviceMode.GamepadOnly ? pad : kb + " + " + pad;
        }

        public static int IndexOfPad(Gamepad pad)
        {
            var pads = Gamepad.all;
            for (int i = 0; i < pads.Count; i++) if (pads[i] == pad) return i;
            return -1;
        }

        public void Poll()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < Players.Length; i++) Players[i].Poll(now);
            // Convenience keys that always work in menus regardless of bindings.
            keyboardMenu = new MenuInput();
            Keyboard k = Keyboard.current;
            if (k != null && !Players[0].Rebinding && !Players[1].Rebinding)
            {
                keyboardMenu.Confirm = k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame;
                keyboardMenu.Cancel = k.backspaceKey.wasPressedThisFrame;
            }
        }

        public MenuInput Menu(int player) { return Players[player].Menu; }

        /// <summary>Menu input merged from both players plus Enter/Space/Backspace.</summary>
        public MenuInput MenuAny
        {
            get
            {
                MenuInput a = Players[0].Menu, b = Players[1].Menu, m = new MenuInput();
                m.Up = a.Up || b.Up; m.Down = a.Down || b.Down; m.Left = a.Left || b.Left; m.Right = a.Right || b.Right;
                m.Confirm = a.Confirm || b.Confirm || keyboardMenu.Confirm;
                m.Cancel = a.Cancel || b.Cancel || keyboardMenu.Cancel;
                m.Start = a.Start || b.Start; m.Alt = a.Alt || b.Alt;
                return m;
            }
        }

        public static bool KeyDown(Key key)
        {
            Keyboard k = Keyboard.current;
            return k != null && k[key].wasPressedThisFrame;
        }
    }
}
