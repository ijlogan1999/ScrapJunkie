using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Ucc
{
    class VersionDefine { public string Name, Expression, Define; }

    class Asmdef
    {
        public string Path, Dir, Name;
        public List<string> References = new List<string>();
        public List<string> IncludePlatforms = new List<string>(), ExcludePlatforms = new List<string>();
        public List<string> DefineConstraints = new List<string>();
        public List<VersionDefine> VersionDefines = new List<VersionDefine>();
        public bool AllowUnsafe, NoEngineReferences, AutoReferenced = true, OverrideReferences;
        public string ParseError;

        public bool EditorOnly => IncludePlatforms.Count == 1 && IncludePlatforms[0] == "Editor";

        public static Asmdef Load(string path)
        {
            var a = new Asmdef { Path = path, Dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) };
            a.Name = System.IO.Path.GetFileNameWithoutExtension(path);
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                var r = doc.RootElement;
                if (r.TryGetProperty("name", out var n)) a.Name = n.GetString();
                a.References = Strs(r, "references");
                a.IncludePlatforms = Strs(r, "includePlatforms");
                a.ExcludePlatforms = Strs(r, "excludePlatforms");
                a.DefineConstraints = Strs(r, "defineConstraints");
                a.AllowUnsafe = Bool(r, "allowUnsafeCode", false);
                a.NoEngineReferences = Bool(r, "noEngineReferences", false);
                a.AutoReferenced = Bool(r, "autoReferenced", true);
                a.OverrideReferences = Bool(r, "overrideReferences", false);
                if (r.TryGetProperty("versionDefines", out var vd) && vd.ValueKind == JsonValueKind.Array)
                    foreach (var v in vd.EnumerateArray())
                        a.VersionDefines.Add(new VersionDefine
                        {
                            Name = v.TryGetProperty("name", out var x) ? x.GetString() : "",
                            Expression = v.TryGetProperty("expression", out var y) ? y.GetString() : "",
                            Define = v.TryGetProperty("define", out var z) ? z.GetString() : ""
                        });
            }
            catch (Exception e) { a.ParseError = e.Message; }
            return a;
        }

        static List<string> Strs(JsonElement r, string key)
        {
            var l = new List<string>();
            if (r.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array)
                foreach (var e in v.EnumerateArray()) if (e.ValueKind == JsonValueKind.String) l.Add(e.GetString());
            return l;
        }
        static bool Bool(JsonElement r, string key, bool def) =>
            r.TryGetProperty(key, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False) ? v.GetBoolean() : def;

        /// <summary>The .cs files that belong to this asmdef: everything below its folder that is not below a nested asmdef.</summary>
        public List<string> Sources()
        {
            var nested = Directory.GetFiles(Dir, "*.asmdef", SearchOption.AllDirectories)
                .Select(f => System.IO.Path.GetDirectoryName(f)).Where(d => d != Dir).Select(d => d + System.IO.Path.DirectorySeparatorChar).ToList();
            return Directory.GetFiles(Dir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !nested.Any(n => f.StartsWith(n)))
                .Where(f => !HiddenForUnity(f.Substring(Dir.Length)))
                .OrderBy(f => f, StringComparer.Ordinal).ToList();
        }

        /// <summary>Unity ignores folders/files starting with '.' or ending with '~'.</summary>
        public static bool HiddenForUnity(string relPath)
        {
            foreach (var part in relPath.Split('/', '\\'))
                if (part.Length > 0 && (part[0] == '.' || part[part.Length - 1] == '~')) return true;
            return false;
        }

        public List<string> EvalVersionDefines(Dictionary<string, string> packages)
        {
            var l = new List<string>();
            foreach (var v in VersionDefines)
            {
                string have;
                if (v.Name == "Unity") have = Defines.UnityVersion;
                else if (!packages.TryGetValue(v.Name, out have)) continue;
                if (VersionExpr.Matches(have, v.Expression) && !string.IsNullOrEmpty(v.Define)) l.Add(v.Define);
            }
            return l;
        }
    }

    static class VersionExpr
    {
        static long[] Parse(string s)
        {
            var r = new long[3];
            var parts = s.Trim().Split('.');
            for (int i = 0; i < 3 && i < parts.Length; i++)
            {
                string digits = new string(parts[i].TakeWhile(char.IsDigit).ToArray());
                r[i] = digits.Length > 0 ? long.Parse(digits) : 0;
            }
            return r;
        }
        static int Cmp(string a, string b)
        {
            var x = Parse(a); var y = Parse(b);
            for (int i = 0; i < 3; i++) if (x[i] != y[i]) return x[i] < y[i] ? -1 : 1;
            return 0;
        }
        public static bool Matches(string have, string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return true;
            expr = expr.Trim();
            if (expr[0] == '[' || expr[0] == '(')
            {
                bool loInc = expr[0] == '[', hiInc = expr[expr.Length - 1] == ']';
                var inner = expr.Substring(1, expr.Length - 2).Split(',');
                if (inner.Length == 1) return Cmp(have, inner[0]) == 0;
                if (inner[0].Trim().Length > 0) { int c = Cmp(have, inner[0]); if (c < 0 || (c == 0 && !loInc)) return false; }
                if (inner[1].Trim().Length > 0) { int c = Cmp(have, inner[1]); if (c > 0 || (c == 0 && !hiInc)) return false; }
                return true;
            }
            return Cmp(have, expr) >= 0;
        }
    }
}
