using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ScrapCircuit.Sim;

namespace ScrapCircuit.Game
{
    /// <summary>
    /// Helpers for building the comic-style uGUI in code. Reference resolution is 1920x1080; positions are
    /// anchored offsets in reference pixels. No EventSystem is used: menus are driven by MenuInput.
    /// </summary>
    public static class UiKit
    {
        public static readonly Color Ink = new Color(0.06f, 0.05f, 0.10f, 1f);
        public static readonly Color Paper = new Color(1f, 0.97f, 0.88f, 1f);
        public static readonly Color Yellow = new Color(1f, 0.84f, 0.10f, 1f);
        public static readonly Color Red = new Color(0.95f, 0.18f, 0.20f, 1f);
        public static readonly Color Blue = new Color(0.12f, 0.55f, 1f, 1f);
        public static readonly Color Cyan = new Color(0.20f, 0.95f, 1f, 1f);
        public static readonly Color Green = new Color(0.35f, 0.92f, 0.30f, 1f);
        public static readonly Color Orange = new Color(1f, 0.55f, 0.10f, 1f);
        public static readonly Color Magenta = new Color(1f, 0.25f, 0.75f, 1f);
        public static readonly Color Purple = new Color(0.55f, 0.30f, 0.95f, 1f);
        public static readonly Color Grey = new Color(0.45f, 0.45f, 0.5f, 1f);

        static Font font;
        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.Load<Font>("Fonts/Bangers-Regular");
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static Canvas CreateCanvas(string name, Transform parent, int sortOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        /// <summary>Creates a RectTransform child. anchor is both min and max (point anchoring), pos is the offset
        /// of the pivot from that anchor.</summary>
        public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchor; rt.anchorMax = anchor; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        /// <summary>A RectTransform stretched over its whole parent.</summary>
        public static RectTransform Fill(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Image(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color color, Sprite sprite = null, bool sliced = false)
        {
            RectTransform rt = Rect(name, parent, anchor, pivot, pos, size);
            return AddImage(rt, color, sprite, sliced);
        }

        public static Image AddImage(RectTransform rt, Color color, Sprite sprite = null, bool sliced = false)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : ProcTex.WhiteSprite;
            img.color = color;
            img.raycastTarget = false;
            if (sliced) { img.type = UnityEngine.UI.Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f; }
            return img;
        }

        /// <summary>A comic panel: white rounded box with a thick ink border, tinted.</summary>
        public static Image Panel(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color tint)
        {
            return Image(name, parent, anchor, pivot, pos, size, tint, ProcTex.PanelSprite, true);
        }

        public static Text Label(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
            string text, int fontSize, Color color, TextAnchor align = TextAnchor.MiddleCenter, bool outline = true)
        {
            RectTransform rt = Rect(name, parent, anchor, pivot, pos, size);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            if (outline)
            {
                var o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = Ink;
                float w = Mathf.Max(2f, fontSize * 0.06f);
                o.effectDistance = new Vector2(w, -w);
                var s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = Ink;
                s.effectDistance = new Vector2(w * 1.6f, -w * 1.6f);
            }
            return t;
        }

        /// <summary>Wrapping body text (no outline by default).</summary>
        public static Text Paragraph(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size,
            string text, int fontSize, Color color, TextAnchor align = TextAnchor.UpperLeft)
        {
            Text t = Label(name, parent, anchor, pivot, pos, size, text, fontSize, color, align, false);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        public static void SetAlpha(Graphic g, float a) { Color c = g.color; c.a = a; g.color = c; }

        public static CanvasGroup Group(GameObject go)
        {
            var g = go.GetComponent<CanvasGroup>();
            if (g == null) g = go.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false; g.interactable = false;
            return g;
        }

        // ------------------------------------------------------------ game-specific widgets

        public static Color CategoryColor(string category)
        {
            if (category == "move") return Blue;
            if (category == "combo") return Green;
            if (category == "wild") return Magenta;
            return Yellow;
        }

        static readonly string[] UpgradeCodes = { "RB", "GC", "EMP", "SW", "TU", "CL", "LM", "WS", "CC", "ES", "OC", "RC", "MA", "BP", "SD" };
        public static string UpgradeCode(int upgrade) { return upgrade >= 0 && upgrade < UpgradeCodes.Length ? UpgradeCodes[upgrade] : "?"; }

        /// <summary>Short badge text for a card: upgrade code, or the initials of a special move.</summary>
        public static string CardCode(GameData data, int cardId)
        {
            CardDef c = data.Card(cardId);
            if (c == null) return "?";
            if (!c.IsSpecial) return UpgradeCode(cardId);
            string code = "";
            string[] words = (c.Name ?? "").Split(' ', '-');
            for (int i = 0; i < words.Length && code.Length < 3; i++) if (words[i].Length > 0 && char.IsLetter(words[i][0])) code += char.ToUpperInvariant(words[i][0]);
            return code.Length > 0 ? code : "SP";
        }

        /// <summary>Hex badge icon for a card id (0..14 = upgrade, 100+ = a path's special move), tinted by its path.</summary>
        public static RectTransform CardIcon(Transform parent, GameData data, int cardId, Vector2 anchor, Vector2 pos, float size)
        {
            CardDef c = data.Card(cardId);
            Color tint = c != null ? RobotLook.PathColor(data, c.Path) : Grey;
            string code = CardCode(data, cardId);
            Image bg = Image("Icon", parent, anchor, new Vector2(0.5f, 0.5f), pos, new Vector2(size, size), tint, ProcTex.HexSprite);
            Label("Code", bg.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(size, size),
                code, Mathf.RoundToInt(size * (code.Length > 2 ? 0.30f : 0.40f)), Color.white);
            return (RectTransform)bg.transform;
        }

        /// <summary>The button pair that performs the special in slot n (1..4).</summary>
        public static string SpecialInput(int n) { return n == 1 ? "S" : n == 2 ? "L+S" : n == 3 ? "M+S" : "H+S"; }

        public static string CardName(GameData data, int cardId)
        {
            CardDef c = data.Card(cardId);
            return c != null && !string.IsNullOrEmpty(c.Name) ? c.Name : "Upgrade";
        }

        public static string CardDesc(GameData data, int cardId)
        {
            CardDef c = data.Card(cardId);
            if (c == null) return "";
            return !string.IsNullOrEmpty(c.Desc) ? c.Desc : c.IsSpecial ? "Installs a new special move." : "";
        }

        public static string CardDownside(GameData data, int cardId)
        {
            CardDef c = data.Card(cardId);
            return c != null ? (c.Downside ?? "") : "";
        }

        /// <summary>The input a card adds. A special lands in the fighter's first free slot, so it depends on the build.</summary>
        public static string CardInput(GameSim sim, int player, int cardId)
        {
            CardDef c = sim.Data.Card(cardId);
            if (c == null) return "";
            if (!c.IsSpecial) return c.Input ?? "";
            FighterState f = sim.S.F[player];
            int owned = f.SlotOfMove(c.Move);
            if (owned != 0) return SpecialInput(owned);
            for (int n = 1; n <= 4; n++) if (!f.Unlocked(n)) return SpecialInput(n);
            return "";
        }

        public static string PathName(GameData data, int path)
        {
            return path >= 0 && path < data.Paths.Count ? (data.Paths[path].Name ?? data.Paths[path].Id).ToUpperInvariant() : "";
        }

        /// <summary>The move in a fighter's special slot n (1..4), or null when the slot is empty.</summary>
        public static MoveDef SlotMove(GameSim sim, int player, int n)
        {
            int idx = sim.S.F[player].SpMove(n);
            return idx >= 0 ? sim.Data.Moves[idx] : null;
        }

        /// <summary>Special n (1..4) of a path's kit, or null.</summary>
        public static MoveDef PathSpecial(GameData data, int path, int n)
        {
            CardDef c = data.Card(GameData.SpecialCardId(path, n));
            return c != null && c.Move >= 0 ? data.Moves[c.Move] : null;
        }

        /// <summary>The super segment a type grants: 0 start (torso), 1 middle (arms), 2 end (legs).</summary>
        public static MoveDef PathSuperSegment(GameData data, int path, int seg)
        {
            if (path < 0 || path >= data.Paths.Count) return null;
            int i = seg == 0 ? data.Paths[path].Super : seg == 1 ? data.Paths[path].SuperMid : data.Paths[path].SuperEnd;
            return i >= 0 ? data.Moves[i] : null;
        }

        /// <summary>The input of the move a body slot grants: arms forward+H, legs forward+M, head back+H, torso back+M.</summary>
        public static string PartMoveInput(int body)
        {
            return body == BodySlot.Arms ? "Forward + H" : body == BodySlot.Legs ? "Forward + M" : body == BodySlot.Head ? "Back + H" : "Back + M";
        }

        /// <summary>The move a part of this type gives in this body slot, or null.</summary>
        public static MoveDef PathPartMove(GameData data, int path, int body)
        {
            if (path < 0 || path >= data.Paths.Count || body < 0 || body > 3) return null;
            int i = data.Paths[path].PartMoves[body];
            return i >= 0 ? data.Moves[i] : null;
        }

        /// <summary>Which super segment a body slot supplies, or -1 for the head.</summary>
        public static int SuperSegmentOfBody(int body) { return body == BodySlot.Chest ? 0 : body == BodySlot.Arms ? 1 : body == BodySlot.Legs ? 2 : -1; }

        /// <summary>The name of a fighter's whole super: its start, middle and end words in order ("JUNKYARD THUNDER RUSH").</summary>
        public static string SuperName(GameSim sim, int player)
        {
            var sb = new System.Text.StringBuilder();
            for (int seg = 0; seg < 3; seg++)
            {
                int i = sim.SuperSegment(player, seg);
                if (i < 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(sim.Data.Moves[i].Name);
            }
            return sb.Length > 0 ? sb.ToString() : "SUPER";
        }

        public static MoveDef PathSuper(GameData data, int path)
        {
            if (path < 0 || path >= data.Paths.Count || data.Paths[path].Super < 0) return null;
            return data.Moves[data.Paths[path].Super];
        }
    }

    /// <summary>Signature colors per robot: body, accent, emissive. Alt palettes are used for mirror matches.</summary>
    public static class RobotLook
    {
        public static readonly string[] Ids = { "volt", "crusher", "signal", "hive", "bulwark", "glitch" };
        public static readonly string[] Models = { "Volt", "Crusher", "Signal", "Hive", "Bulwark", "Glitch" };

        static Color C(float r, float g, float b) { return new Color(r, g, b, 1f); }

        static readonly Color[][] Main =
        {
            new[] { C(1.00f, 0.80f, 0.05f), C(0.08f, 0.30f, 0.95f), C(0.20f, 0.95f, 1.00f) },
            new[] { C(0.90f, 0.12f, 0.12f), C(0.20f, 0.22f, 0.30f), C(1.00f, 0.55f, 0.05f) },
            new[] { C(0.95f, 0.95f, 0.98f), C(0.85f, 0.10f, 0.65f), C(1.00f, 0.30f, 0.70f) },
            new[] { C(1.00f, 0.52f, 0.05f), C(0.12f, 0.11f, 0.14f), C(1.00f, 0.80f, 0.15f) },
            new[] { C(0.05f, 0.65f, 0.62f), C(0.98f, 0.93f, 0.78f), C(0.65f, 1.00f, 0.15f) },
            new[] { C(0.52f, 0.20f, 0.90f), C(0.10f, 0.09f, 0.14f), C(0.50f, 1.00f, 0.10f) }
        };

        static readonly Color[][] Alt =
        {
            new[] { C(0.95f, 0.95f, 0.95f), C(0.90f, 0.15f, 0.20f), C(1.00f, 0.85f, 0.20f) },
            new[] { C(0.15f, 0.35f, 0.85f), C(0.95f, 0.90f, 0.80f), C(0.30f, 1.00f, 0.90f) },
            new[] { C(0.15f, 0.16f, 0.22f), C(0.10f, 0.80f, 0.90f), C(0.30f, 1.00f, 0.90f) },
            new[] { C(0.30f, 0.80f, 0.30f), C(0.95f, 0.92f, 0.85f), C(1.00f, 0.40f, 0.80f) },
            new[] { C(0.85f, 0.35f, 0.10f), C(0.20f, 0.20f, 0.25f), C(1.00f, 0.85f, 0.20f) },
            new[] { C(0.90f, 0.15f, 0.35f), C(0.95f, 0.95f, 0.98f), C(0.20f, 0.90f, 1.00f) }
        };

        /// <summary>Bare metal: SCRAPPER before it has chosen a path.</summary>
        public const string BaseId = "scrap";
        static readonly Color[] ScrapMain = { C(0.66f, 0.67f, 0.70f), C(0.26f, 0.27f, 0.32f), C(0.95f, 0.97f, 1.00f) };
        static readonly Color[] ScrapAlt = { C(0.55f, 0.36f, 0.24f), C(0.20f, 0.18f, 0.18f), C(1.00f, 0.62f, 0.20f) };

        /// <summary>Which robot look a fighter shows: its path's kit once it has a path, otherwise its own.</summary>
        public static string LookFor(GameSim sim, int p)
        {
            FighterState f = sim.S.F[p];
            if (f.Path >= 0 && f.Path < sim.Data.Paths.Count && !string.IsNullOrEmpty(sim.Data.Paths[f.Path].KitId)) return sim.Data.Paths[f.Path].KitId;
            return sim.Data.Robots[f.Robot].Id;
        }

        /// <summary>Fills looks[BodySlot] with the robot model each of a fighter's body parts comes from.</summary>
        public static void PartLooks(GameSim sim, int p, string[] looks)
        {
            FighterState f = sim.S.F[p];
            string stock = sim.Data.Robots[f.Robot].Id;
            for (int b = 0; b < BodySlot.Count; b++)
            {
                CardDef c = sim.Data.Card(f.Part(b));
                looks[b] = c != null && c.Path >= 0 && c.Path < sim.Data.Paths.Count && !string.IsNullOrEmpty(sim.Data.Paths[c.Path].KitId)
                    ? sim.Data.Paths[c.Path].KitId : stock;
            }
        }

        public static readonly string[] BodyNames = { "HEAD", "ARMS", "CHEST", "LEGS" };
        static readonly string[] StatNames = { "SPEED", "POWER", "ARMOR", "WEIGHT", "CHARGE" };

        /// <summary>"+6% POWER  -5% SPEED": the stats a part adds, biggest first. Rich text colors good and bad.</summary>
        public static string StatLine(int[] stats, bool color = true)
        {
            var sb = new System.Text.StringBuilder();
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < Stat.Count && i < stats.Length; i++)
                {
                    int v = stats[i];
                    if (v == 0 || (pass == 0) != (v > 0)) continue;
                    if (sb.Length > 0) sb.Append("   ");
                    // Weight is neither good nor bad: heavy is hard to shove, light flies further.
                    string col = i == Stat.Weight ? "#B8B8D0" : v > 0 ? "#59EB4D" : "#F22E33";
                    if (color) sb.Append("<color=").Append(col).Append('>');
                    sb.Append(v > 0 ? "+" : "-").Append((Mathf.Abs(v) + 5) / 10).Append("% ").Append(StatNames[i]);
                    if (color) sb.Append("</color>");
                }
            return sb.ToString();
        }

        public static Color PathColor(GameData data, int path)
        {
            if (path < 0 || path >= data.Paths.Count) return ScrapMain[0];
            return Signature(data.Paths[path].KitId);
        }

        public static Color FighterColor(GameSim sim, int p) { return Signature(LookFor(sim, p)); }

        public static int IndexOf(string robotId)
        {
            for (int i = 0; i < Ids.Length; i++) if (Ids[i] == robotId) return i;
            return -1;
        }

        public static string ModelName(string robotId)
        {
            int i = IndexOf(robotId);
            if (i >= 0) return Models[i];
            return string.IsNullOrEmpty(robotId) ? "Volt" : char.ToUpperInvariant(robotId[0]) + robotId.Substring(1);
        }

        public static Color[] Palette(string robotId, bool alt)
        {
            int i = IndexOf(robotId);
            if (robotId == BaseId) return alt ? ScrapAlt : ScrapMain;
            if (i < 0) return alt ? Alt[0] : Main[0];
            return alt ? Alt[i] : Main[i];
        }

        public static Color Signature(string robotId) { return Palette(robotId, false)[0]; }
    }
}
