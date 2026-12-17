using System;
using System.Collections.Generic;
using System.Text;

namespace ScrapCircuit.Sim
{
    /// <summary>Minimal JSON reader (objects, arrays, strings, integers, bools, null, // comments).
    /// Integers only: the simulation is fixed-point, so decimals are rejected on purpose.</summary>
    public sealed class JsonValue
    {
        public enum Kind { Null, Int, Str, Bool, Arr, Obj }
        public Kind Type;
        public long Num;
        public string Text;
        public List<JsonValue> Items;
        public Dictionary<string, JsonValue> Map;
        public List<string> Keys;

        static readonly List<JsonValue> Empty = new List<JsonValue>();

        public JsonValue this[string key]
        {
            get { JsonValue v; return Map != null && Map.TryGetValue(key, out v) ? v : null; }
        }
        public bool Has(string key) { return Map != null && Map.ContainsKey(key); }
        public int AsInt { get { return Type == Kind.Bool ? (int)Num : (int)Num; } }
        public int Int(string key, int def = 0) { var v = this[key]; return v == null || v.Type == Kind.Null ? def : (int)v.Num; }
        public string Str(string key, string def = null) { var v = this[key]; return v == null || v.Type != Kind.Str ? def : v.Text; }
        public bool Bool(string key, bool def = false) { var v = this[key]; return v == null || v.Type == Kind.Null ? def : v.Num != 0; }
        public List<JsonValue> Arr(string key) { var v = this[key]; return v == null || v.Items == null ? Empty : v.Items; }
        public int At(int i, int def = 0) { return Items != null && i < Items.Count ? (int)Items[i].Num : def; }

        public static JsonValue Parse(string text)
        {
            int i = 0;
            var v = ParseValue(text, ref i);
            Skip(text, ref i);
            if (i != text.Length) throw Err(text, i, "trailing characters");
            return v;
        }

        static Exception Err(string s, int i, string msg)
        {
            int line = 1;
            for (int k = 0; k < i && k < s.Length; k++) if (s[k] == '\n') line++;
            return new FormatException("JSON error at line " + line + ": " + msg);
        }

        static void Skip(string s, ref int i)
        {
            while (i < s.Length)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF') i++;
                else if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; }
                else break;
            }
        }

        static JsonValue ParseValue(string s, ref int i)
        {
            Skip(s, ref i);
            if (i >= s.Length) throw Err(s, i, "unexpected end");
            char c = s[i];
            if (c == '{')
            {
                var o = new JsonValue { Type = Kind.Obj, Map = new Dictionary<string, JsonValue>(), Keys = new List<string>() };
                i++; Skip(s, ref i);
                if (s[i] == '}') { i++; return o; }
                while (true)
                {
                    Skip(s, ref i);
                    if (s[i] != '"') throw Err(s, i, "expected key");
                    string key = ParseString(s, ref i);
                    Skip(s, ref i);
                    if (s[i] != ':') throw Err(s, i, "expected ':'");
                    i++;
                    var val = ParseValue(s, ref i);
                    if (o.Map.ContainsKey(key)) throw Err(s, i, "duplicate key " + key);
                    o.Map[key] = val; o.Keys.Add(key);
                    Skip(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return o; }
                    throw Err(s, i, "expected ',' or '}'");
                }
            }
            if (c == '[')
            {
                var a = new JsonValue { Type = Kind.Arr, Items = new List<JsonValue>() };
                i++; Skip(s, ref i);
                if (s[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Items.Add(ParseValue(s, ref i));
                    Skip(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return a; }
                    throw Err(s, i, "expected ',' or ']'");
                }
            }
            if (c == '"') return new JsonValue { Type = Kind.Str, Text = ParseString(s, ref i) };
            if (Match(s, i, "true")) { i += 4; return new JsonValue { Type = Kind.Bool, Num = 1 }; }
            if (Match(s, i, "false")) { i += 5; return new JsonValue { Type = Kind.Bool, Num = 0 }; }
            if (Match(s, i, "null")) { i += 4; return new JsonValue { Type = Kind.Null }; }
            if (c == '-' || (c >= '0' && c <= '9'))
            {
                bool neg = c == '-';
                if (neg) i++;
                long n = 0; int digits = 0;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') { n = n * 10 + (s[i] - '0'); i++; digits++; }
                if (digits == 0) throw Err(s, i, "bad number");
                if (i < s.Length && (s[i] == '.' || s[i] == 'e' || s[i] == 'E')) throw Err(s, i, "decimals are not allowed (fixed-point data uses integers)");
                return new JsonValue { Type = Kind.Int, Num = neg ? -n : n };
            }
            throw Err(s, i, "unexpected character '" + c + "'");
        }

        static bool Match(string s, int i, string word) { return string.CompareOrdinal(s, i, word, 0, word.Length) == 0; }

        static string ParseString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (i < s.Length && s[i] != '"')
            {
                char c = s[i++];
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'u') { sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; }
                    else sb.Append(e);
                }
                else sb.Append(c);
            }
            if (i >= s.Length) throw Err(s, i, "unterminated string");
            i++;
            return sb.ToString();
        }
    }
}
