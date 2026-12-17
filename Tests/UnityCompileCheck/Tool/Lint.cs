using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Ucc
{
    /// <summary>Static checks for things the C# compiler accepts but Unity (or the project rules) will not. See README.</summary>
    static class Lint
    {
        static readonly List<Diag> diags = new List<Diag>();
        static void Err(string file, int line, string id, string msg) => diags.Add(new Diag { File = file, Line = line, Col = 1, Error = true, Id = id, Message = msg });
        static void Warn(string file, int line, string id, string msg) => diags.Add(new Diag { File = file, Line = line, Col = 1, Error = false, Id = id, Message = msg });

        public static int Run()
        {
            var ns = Directory.GetFiles(Paths.NuGet("NETStandard.Library.Ref", "2.1.0", "ref", "netstandard2.1"), "*.dll").ToList();
            Log.Info("== Unity lint (static checks; see Tests/UnityCompileCheck/README.md) ==");
            var simComp = SimPurity(ns);
            JsonData(simComp);
            ResourcePaths(ns);
            Shaders();
            ProjectFiles();
            int errors = 0, warnings = 0;
            foreach (var d in diags.OrderBy(d => d.Id.Substring(0, 5), StringComparer.Ordinal).ThenBy(d => d.File ?? "", StringComparer.Ordinal).ThenBy(d => d.Line))
            {
                Log.Info(d.ToString());
                if (d.Error) errors++; else warnings++;
            }
            Log.Info("");
            Log.Info(errors == 0 ? "Unity lint: PASS (" + warnings + " warning(s))" : "Unity lint: FAIL, " + errors + " error(s), " + warnings + " warning(s)");
            return errors == 0 ? 0 : 1;
        }

        static int LineOf(SyntaxNode n) => n.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

        // ---- L1: the sim assembly must be engine-free, float-free and deterministic --------------------
        static CSharpCompilation SimPurity(List<string> ns)
        {
            string dir = Path.Combine(Paths.Repo, "Assets", "Scripts", "Sim");
            if (!Directory.Exists(dir)) { Err(null, 0, "UCL100", "Assets/Scripts/Sim does not exist"); return null; }
            var files = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).OrderBy(x => x).ToList();
            var asmdefPath = Path.Combine(dir, "ScrapCircuit.Sim.asmdef");
            if (!File.Exists(asmdefPath)) Err(asmdefPath, 1, "UCL101", "ScrapCircuit.Sim.asmdef is missing");
            else
            {
                var a = Asmdef.Load(asmdefPath);
                if (!a.NoEngineReferences) Err(asmdefPath, 1, "UCL101", "the sim asmdef must set \"noEngineReferences\": true");
                if (a.References.Count > 0) Err(asmdefPath, 1, "UCL101", "the sim asmdef must not reference other assemblies (" + string.Join(", ", a.References) + ")");
            }
            var comp = Compiler.Create("ScrapCircuit.Sim", Compiler.Parse(files, new[] { "NET_STANDARD_2_1" }), ns, false, false);
            foreach (var d in Compiler.ToDiags(comp.GetDiagnostics()).Where(d => d.Error)) diags.Add(d);
            int flagged = 0;
            foreach (var tree in comp.SyntaxTrees)
            {
                var model = comp.GetSemanticModel(tree);
                var seenLines = new HashSet<string>();
                void Flag(SyntaxNode n, string id, string msg, bool error = true)
                {
                    int line = LineOf(n);
                    if (!seenLines.Add(id + ":" + line)) return;
                    flagged++;
                    if (error) Err(tree.FilePath, line, id, msg); else Warn(tree.FilePath, line, id, msg);
                }
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    if (node is UsingDirectiveSyntax u && (u.Name.ToString().StartsWith("UnityEngine") || u.Name.ToString().StartsWith("UnityEditor")))
                        Flag(node, "UCL102", "sim code must not use " + u.Name);
                    if (node is IdentifierNameSyntax idn && (idn.Identifier.Text == "UnityEngine" || idn.Identifier.Text == "UnityEditor"))
                        Flag(node, "UCL102", "sim code must not reference " + idn.Identifier.Text);
                    if (node is LiteralExpressionSyntax lit && lit.IsKind(SyntaxKind.NumericLiteralExpression) && (lit.Token.Value is float || lit.Token.Value is double || lit.Token.Value is decimal))
                        Flag(node, "UCL103", "floating-point literal '" + lit.Token.Text + "' in sim code (fixed-point integers only)");
                    ITypeSymbol type = null;
                    if (node is TypeSyntax ts && !(node.Parent is QualifiedNameSyntax) && !(node.Parent is MemberAccessExpressionSyntax)) type = model.GetTypeInfo(ts).Type ?? model.GetSymbolInfo(ts).Symbol as ITypeSymbol;
                    else if (node is ExpressionSyntax ex) type = model.GetTypeInfo(ex).Type;
                    if (type != null)
                    {
                        if (type.SpecialType == SpecialType.System_Single || type.SpecialType == SpecialType.System_Double || type.SpecialType == SpecialType.System_Decimal)
                            Flag(node, "UCL103", "'" + type.ToDisplayString() + "' value in sim code: `" + Trunc(node.ToString()) + "` (fixed-point integers only)");
                        string full = type.ToDisplayString();
                        if (full == "System.Random") Flag(node, "UCL104", "System.Random in sim code (use the state's deterministic RNG)");
                        if (full == "System.DateTime" || full == "System.Diagnostics.Stopwatch" || full == "System.Guid" || full.StartsWith("System.Threading."))
                            Flag(node, "UCL104", "non-deterministic type " + full + " in sim code");
                    }
                    if (node is MemberAccessExpressionSyntax ma)
                    {
                        var sym = model.GetSymbolInfo(ma).Symbol;
                        if (sym != null && sym.ContainingType != null)
                        {
                            string ct = sym.ContainingType.ToDisplayString();
                            if (ct == "System.Math" && sym is IMethodSymbol mm && (mm.ReturnType.SpecialType == SpecialType.System_Double || mm.ReturnType.SpecialType == SpecialType.System_Decimal))
                                Flag(node, "UCL103", "System.Math." + sym.Name + " returns floating point in sim code");
                            if (ct == "System.MathF") Flag(node, "UCL103", "System.MathF in sim code");
                            if (ct == "System.Environment" && (sym.Name == "TickCount" || sym.Name == "TickCount64")) Flag(node, "UCL104", "Environment." + sym.Name + " in sim code");
                            if (sym.Name == "GetHashCode" && sym.ContainingType.SpecialType == SpecialType.System_String)
                                Flag(node, "UCL104", "string.GetHashCode() is randomized per process: never let it influence sim state");
                        }
                    }
                    if (node is ForEachStatementSyntax fe)
                    {
                        var t = model.GetTypeInfo(fe.Expression).Type;
                        string tn = t?.OriginalDefinition.ToDisplayString() ?? "";
                        if (tn.StartsWith("System.Collections.Generic.Dictionary<") || tn.StartsWith("System.Collections.Generic.HashSet<"))
                            Flag(node, "UCL105", "foreach over " + t.ToDisplayString() + ": hash-container iteration order must not drive sim logic (fine for load-time data only)", false);
                    }
                }
            }
            Log.Info("  L1 sim purity: " + files.Count + " files under Assets/Scripts/Sim, " + flagged + " finding(s)");
            return comp;
        }

        static string Trunc(string s) { s = s.Replace("\n", " ").Replace("\r", ""); return s.Length > 60 ? s.Substring(0, 60) + "..." : s; }

        // ---- L2: data files must load with the sim's own parser -------------------------------------
        static void JsonData(CSharpCompilation simComp)
        {
            string dir = Path.Combine(Paths.Repo, "Assets", "Resources", "Data");
            if (!Directory.Exists(dir)) { Err(null, 0, "UCL200", "Assets/Resources/Data does not exist"); return; }
            var files = Directory.GetFiles(dir, "*.json").OrderBy(x => x).ToList();
            if (simComp == null) return;
            Assembly asm;
            using (var ms = new MemoryStream())
            {
                var res = simComp.Emit(ms);
                if (!res.Success) { Err(null, 0, "UCL200", "sim does not compile; data files not checked"); return; }
                asm = Assembly.Load(ms.ToArray());
            }
            var jsonValue = asm.GetType("ScrapCircuit.Sim.JsonValue"); var gameData = asm.GetType("ScrapCircuit.Sim.GameData");
            var parse = jsonValue?.GetMethod("Parse", new[] { typeof(string) });
            var load = gameData?.GetMethod("Load", BindingFlags.Public | BindingFlags.Static);
            if (parse == null || load == null) { Err(null, 0, "UCL200", "sim API changed: JsonValue.Parse(string) / GameData.Load not found; update Lint.cs"); return; }
            int ok = 0;
            foreach (var f in files)
            {
                try { parse.Invoke(null, new object[] { File.ReadAllText(f) }); ok++; }
                catch (TargetInvocationException e) { Err(f, 1, "UCL201", "does not parse with ScrapCircuit.Sim.JsonValue.Parse: " + e.InnerException.Message); }
            }
            string universal = Path.Combine(dir, "universal.json");
            if (!File.Exists(universal)) { Err(universal, 1, "UCL202", "universal.json is missing"); return; }
            var robots = files.Where(f => f != universal).ToList();
            int robotCount = 0;
            try
            {
                object data = load.Invoke(null, new object[] { File.ReadAllText(universal), robots.Select(File.ReadAllText).ToList() });
                var rf = gameData.GetField("Robots") ?? (MemberInfo)gameData.GetProperty("Robots") as MemberInfo;
                object rv = rf is FieldInfo fi ? fi.GetValue(data) : rf is PropertyInfo pi ? pi.GetValue(data) : null;
                if (rv is System.Collections.ICollection col) robotCount = col.Count;
            }
            catch (TargetInvocationException e) { Err(universal, 1, "UCL203", "GameData.Load(universal, all robot files) throws: " + e.InnerException.GetType().Name + ": " + e.InnerException.Message); }
            // each robot alone too, so the message names the broken file
            foreach (var r in robots)
            {
                try { load.Invoke(null, new object[] { File.ReadAllText(universal), new List<string> { File.ReadAllText(r) } }); }
                catch (TargetInvocationException e) { Err(r, 1, "UCL203", "GameData.Load(universal, this file) throws: " + e.InnerException.GetType().Name + ": " + e.InnerException.Message); }
            }
            Log.Info("  L2 data: " + ok + "/" + files.Count + " JSON files parse with the sim parser; GameData.Load built " + robotCount + " robot(s)");
        }

        // ---- L3: Resources.Load / Shader.Find paths ------------------------------------------------
        static void ResourcePaths(List<string> ns)
        {
            string assets = Path.Combine(Paths.Repo, "Assets");
            var resourceRoots = Directory.Exists(assets) ? Directory.GetDirectories(assets, "Resources", SearchOption.AllDirectories).ToList() : new List<string>();
            var codeDirs = new[] { Path.Combine(assets, "Scripts", "Game"), Path.Combine(assets, "Scripts", "Editor") }.Where(Directory.Exists).ToList();
            var files = codeDirs.SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories)).OrderBy(x => x).ToList();
            var comp = Compiler.Create("lint", Compiler.Parse(files, Defines.Unity6(Flavor.Editor)), ns, false, false);
            var shaderNames = new Dictionary<string, string>();
            if (Directory.Exists(assets))
                foreach (var sh in Directory.GetFiles(assets, "*.shader", SearchOption.AllDirectories))
                {
                    var m = Regex.Match(File.ReadAllText(sh), "^\\s*Shader\\s+\"([^\"]+)\"", RegexOptions.Multiline);
                    if (m.Success) shaderNames[m.Groups[1].Value] = sh;
                }
            var pkgShaders = new HashSet<string>();
            string urpShaders = Path.Combine(Paths.Src, "Graphics", "Packages", "com.unity.render-pipelines.universal", "Shaders");
            if (Directory.Exists(urpShaders))
                foreach (var sh in Directory.GetFiles(urpShaders, "*.shader", SearchOption.AllDirectories))
                {
                    var m = Regex.Match(File.ReadAllText(sh), "^\\s*Shader\\s+\"([^\"]+)\"", RegexOptions.Multiline);
                    if (m.Success) pkgShaders.Add(m.Groups[1].Value);
                }
            var builtin = new HashSet<string> { "Sprites/Default", "UI/Default", "Hidden/Internal-Colored", "Unlit/Color", "Unlit/Texture", "Unlit/Transparent", "Standard", "Skybox/Procedural", "Hidden/InternalErrorShader", "GUI/Text Shader", "Legacy Shaders/Particles/Additive" };
            int loads = 0, okc = 0, dynamic = 0;
            foreach (var tree in comp.SyntaxTrees)
            {
                var model = comp.GetSemanticModel(tree);
                foreach (var inv in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (!(inv.Expression is MemberAccessExpressionSyntax ma)) continue;
                    string target = ma.Expression.ToString(); string method = ma.Name.Identifier.Text;
                    bool isRes = (target == "Resources" || target.EndsWith(".Resources")) && (method == "Load" || method == "LoadAll" || method == "LoadAsync");
                    bool isShader = (target == "Shader" || target.EndsWith(".Shader")) && method == "Find";
                    if (!isRes && !isShader) continue;
                    if (inv.ArgumentList.Arguments.Count == 0) continue;
                    var arg = inv.ArgumentList.Arguments[0].Expression;
                    string value = ConstPrefix(model, arg, out bool complete);
                    int line = LineOf(inv);
                    loads++;
                    if (isShader)
                    {
                        if (!complete) { dynamic++; continue; }
                        if (shaderNames.TryGetValue(value, out var shFile))
                        {
                            okc++;
                            if (!resourceRoots.Any(r => shFile.StartsWith(r + Path.DirectorySeparatorChar)))
                                Warn(tree.FilePath, line, "UCL303", "Shader.Find(\"" + value + "\"): " + Paths.Rel(shFile) + " is not under a Resources folder, so a player build strips it unless a material references it or it is in Always Included Shaders");
                        }
                        else if (pkgShaders.Contains(value))
                        {
                            okc++;
                            Warn(tree.FilePath, line, "UCL304", "Shader.Find(\"" + value + "\") is a URP package shader: it exists in the editor, but a player build only contains it if a material in the build references it or it is listed in Graphics > Always Included Shaders (otherwise Find returns null in the build)");
                        }
                        else if (builtin.Contains(value))
                        {
                            okc++;
                            if (value != "Sprites/Default" && value != "UI/Default" && value != "Hidden/Internal-Colored")
                                Warn(tree.FilePath, line, "UCL304", "Shader.Find(\"" + value + "\") is a built-in shader that is not always included in player builds and is not URP-compatible");
                        }
                        else Err(tree.FilePath, line, "UCL302", "Shader.Find(\"" + value + "\"): no .shader file under Assets declares this name" + (pkgShaders.Count > 0 ? " and URP 17.3 has no shader with this name" : ""));
                        continue;
                    }
                    if (value == null) { dynamic++; Warn(tree.FilePath, line, "UCL305", "Resources." + method + " with a fully dynamic path `" + Trunc(arg.ToString()) + "`: cannot be checked"); continue; }
                    if (value.EndsWith(".png") || value.EndsWith(".json") || value.EndsWith(".fbx") || value.EndsWith(".wav") || value.EndsWith(".ttf") || value.EndsWith(".shader") || value.EndsWith(".prefab") || value.EndsWith(".asset"))
                        Err(tree.FilePath, line, "UCL301", "Resources path \"" + value + "\" must not include a file extension");
                    if (value.StartsWith("/") || value.Contains("\\") || value.StartsWith("Assets/") || value.Contains("Resources/"))
                        Err(tree.FilePath, line, "UCL301", "Resources path \"" + value + "\" must be relative to a Resources folder and use forward slashes");
                    if (complete)
                    {
                        bool found = false;
                        foreach (var r in resourceRoots)
                        {
                            string p = Path.Combine(r, value.Replace('/', Path.DirectorySeparatorChar));
                            string d = Path.GetDirectoryName(p), n = Path.GetFileName(p);
                            if (method == "LoadAll" && (Directory.Exists(p) || value == "")) { found = true; break; }
                            if (Directory.Exists(d) && Directory.GetFiles(d, n + ".*").Any(f => !f.EndsWith(".meta") && Path.GetFileNameWithoutExtension(f) == n)) { found = true; break; }
                        }
                        if (found) okc++;
                        else Err(tree.FilePath, line, "UCL300", "Resources." + method + "(\"" + value + "\"): no such asset under any Resources folder (" + string.Join(", ", resourceRoots.Select(Paths.Rel)) + ")");
                    }
                    else
                    {
                        dynamic++;
                        int slash = value.LastIndexOf('/');
                        string folder = slash >= 0 ? value.Substring(0, slash) : "";
                        string prefix = slash >= 0 ? value.Substring(slash + 1) : value;
                        var matches = new List<string>();
                        foreach (var r in resourceRoots)
                        {
                            string d = Path.Combine(r, folder.Replace('/', Path.DirectorySeparatorChar));
                            if (Directory.Exists(d)) matches.AddRange(Directory.GetFiles(d).Where(f => !f.EndsWith(".meta") && Path.GetFileName(f).StartsWith(prefix)));
                        }
                        if (matches.Count == 0)
                            Err(tree.FilePath, line, "UCL306", "Resources." + method + "(\"" + value + "\" + ...): no asset under any Resources folder starts with this path, so every load returns null" + (folder.Length > 0 ? " (folder Resources/" + folder + " " + (resourceRoots.Any(r => Directory.Exists(Path.Combine(r, folder))) ? "is empty" : "does not exist") + ")" : ""));
                    }
                }
            }
            Log.Info("  L3 resource paths: " + loads + " Resources.Load/Shader.Find call(s) in Game+Editor code, " + okc + " constant path(s) resolved, " + dynamic + " dynamic");
        }

        /// <summary>Constant value of a string expression, or its constant prefix when it is `"const" + something`.</summary>
        static string ConstPrefix(SemanticModel model, ExpressionSyntax e, out bool complete)
        {
            var cv = model.GetConstantValue(e);
            if (cv.HasValue && cv.Value is string s) { complete = true; return s; }
            complete = false;
            if (e is BinaryExpressionSyntax b && b.IsKind(SyntaxKind.AddExpression))
            {
                string left = ConstPrefix(model, b.Left, out bool lc);
                return left;
            }
            if (e is InterpolatedStringExpressionSyntax isx)
            {
                var sb = new StringBuilder();
                foreach (var c in isx.Contents) { if (c is InterpolatedStringTextSyntax t) sb.Append(t.TextToken.ValueText); else break; }
                return sb.Length > 0 ? sb.ToString() : null;
            }
            if (e is ParenthesizedExpressionSyntax p) return ConstPrefix(model, p.Expression, out _);
            return null;
        }

        // ---- L4: ShaderLab structure ---------------------------------------------------------------
        static readonly HashSet<string> UrpLightModes = new HashSet<string> { "UniversalForward", "UniversalForwardOnly", "SRPDefaultUnlit", "ShadowCaster", "DepthOnly",
            "DepthNormals", "DepthNormalsOnly", "Meta", "Universal2D", "UniversalGBuffer", "MotionVectors", "XRMotionVectors", "LightweightForward" };

        static string StripComments(string text)
        {
            var sb = new StringBuilder(text.Length);
            int i = 0; bool inStr = false;
            while (i < text.Length)
            {
                char c = text[i];
                if (inStr) { sb.Append(c); if (c == '"') inStr = false; else if (c == '\n') inStr = false; i++; continue; }
                if (c == '"') { inStr = true; sb.Append(c); i++; continue; }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { while (i < text.Length && text[i] != '\n') i++; continue; }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/')) { if (text[i] == '\n') sb.Append('\n'); i++; }
                    i += 2; continue;
                }
                sb.Append(c); i++;
            }
            return sb.ToString();
        }

        static void Shaders()
        {
            string assets = Path.Combine(Paths.Repo, "Assets");
            var files = Directory.Exists(assets) ? Directory.GetFiles(assets, "*.shader", SearchOption.AllDirectories).OrderBy(x => x).ToList() : new List<string>();
            string pkgRoot = Path.Combine(Paths.Src, "Graphics");
            bool havePkgs = Directory.Exists(Path.Combine(pkgRoot, "Packages", "com.unity.render-pipelines.universal", "ShaderLibrary"));
            var names = new Dictionary<string, string>();
            foreach (var f in files)
            {
                string raw = File.ReadAllText(f);
                string text = StripComments(raw);
                var lines = text.Split('\n');
                int LineAt(int idx) => text.Take(idx).Count(c => c == '\n') + 1;

                // balanced delimiters (strings skipped)
                var stack = new Stack<(char c, int line)>(); int ln = 1; bool inStr = false; bool bad = false;
                foreach (char c in text)
                {
                    if (c == '\n') { ln++; inStr = false; continue; }
                    if (c == '"') { inStr = !inStr; continue; }
                    if (inStr) continue;
                    if (c == '{' || c == '(' || c == '[') stack.Push((c, ln));
                    else if (c == '}' || c == ')' || c == ']')
                    {
                        char want = c == '}' ? '{' : c == ')' ? '(' : '[';
                        if (stack.Count == 0) { Err(f, ln, "UCL400", "unmatched '" + c + "'"); bad = true; break; }
                        var top = stack.Pop();
                        if (top.c != want) { Err(f, ln, "UCL400", "'" + c + "' closes '" + top.c + "' opened on line " + top.line); bad = true; break; }
                    }
                }
                if (!bad && stack.Count > 0) { var top = stack.Peek(); Err(f, top.line, "UCL400", "'" + top.c + "' is never closed"); }

                var nameM = Regex.Match(text, "^\\s*Shader\\s+\"([^\"]+)\"", RegexOptions.Multiline);
                if (!nameM.Success) { Err(f, 1, "UCL401", "no `Shader \"Name\"` declaration"); continue; }
                string name = nameM.Groups[1].Value;
                if (names.TryGetValue(name, out var other)) Err(f, 1, "UCL401", "shader name \"" + name + "\" is also declared in " + Paths.Rel(other));
                names[name] = f;
                if (!Regex.IsMatch(text, "\\bSubShader\\b")) Err(f, 1, "UCL401", "no SubShader block");

                int hp = Regex.Matches(text, "\\bHLSLPROGRAM\\b").Count, he = Regex.Matches(text, "\\bENDHLSL\\b").Count, hi = Regex.Matches(text, "\\bHLSLINCLUDE\\b").Count;
                if (hp + hi != he) Err(f, 1, "UCL402", "HLSLPROGRAM/HLSLINCLUDE (" + (hp + hi) + ") and ENDHLSL (" + he + ") counts differ");
                if (Regex.IsMatch(text, "\\bCGPROGRAM\\b|\\bCGINCLUDE\\b")) Warn(f, 1, "UCL403", "CGPROGRAM/CGINCLUDE pulls in the built-in pipeline's HLSLSupport/UnityCG; URP shaders should use HLSLPROGRAM");
                if (!Regex.IsMatch(text, "\"RenderPipeline\"\\s*=\\s*\"UniversalPipeline\"")) Warn(f, 1, "UCL404", "no SubShader tag \"RenderPipeline\" = \"UniversalPipeline\"");

                // passes
                var passStarts = Regex.Matches(text, "(?m)^\\s*Pass\\s*(\\{|$)").Select(m => m.Index).ToList();
                if (passStarts.Count == 0) Err(f, 1, "UCL401", "no Pass block");
                var modes = new List<string>();
                for (int i = 0; i < passStarts.Count; i++)
                {
                    int start = passStarts[i], end = i + 1 < passStarts.Count ? passStarts[i + 1] : text.Length;
                    string body = text.Substring(start, end - start); int pl = LineAt(start);
                    var lm = Regex.Match(body, "\"LightMode\"\\s*=\\s*\"([^\"]*)\"");
                    string mode = lm.Success ? lm.Groups[1].Value : "SRPDefaultUnlit";
                    if (lm.Success && !UrpLightModes.Contains(mode)) Err(f, pl, "UCL405", "pass LightMode \"" + mode + "\" is not a light mode URP 17 renders (known: " + string.Join(", ", UrpLightModes.Take(8)) + ", ...)");
                    if (modes.Contains(mode)) Err(f, pl, "UCL406", "second pass with LightMode \"" + mode + "\" in the same shader: URP draws only one pass per LightMode, this pass never renders" + (lm.Success ? "" : " (a pass without a LightMode tag counts as SRPDefaultUnlit)"));
                    modes.Add(mode);
                    if (Regex.IsMatch(body, "\\bHLSLPROGRAM\\b"))
                    {
                        foreach (var stage in new[] { "vertex", "fragment" })
                        {
                            var pm = Regex.Match(body, "#pragma\\s+" + stage + "\\s+(\\w+)");
                            if (!pm.Success) { Err(f, pl, "UCL407", "pass \"" + mode + "\" has no #pragma " + stage); continue; }
                            string fn = pm.Groups[1].Value;
                            if (!Regex.IsMatch(text, "\\b" + Regex.Escape(fn) + "\\s*\\(")) Err(f, pl, "UCL407", "#pragma " + stage + " " + fn + ": no function named " + fn + " in this file");
                        }
                    }
                    else Err(f, pl, "UCL407", "pass \"" + mode + "\" has no HLSLPROGRAM block");
                }

                // includes
                foreach (Match m in Regex.Matches(text, "#include(_with_pragmas)?\\s+\"([^\"]+)\""))
                {
                    string inc = m.Groups[2].Value; int il = LineAt(m.Index);
                    if (inc.StartsWith("Packages/"))
                    {
                        if (inc.StartsWith("Packages/com.unity.render-pipelines.universal/") || inc.StartsWith("Packages/com.unity.render-pipelines.core/"))
                        {
                            if (havePkgs && !File.Exists(Path.Combine(pkgRoot, inc))) Err(f, il, "UCL408", "#include \"" + inc + "\" does not exist in URP/Core RP 17.3");
                        }
                        else Warn(f, il, "UCL408", "#include \"" + inc + "\": package not available to the lint, not checked");
                    }
                    else if (!File.Exists(Path.Combine(Path.GetDirectoryName(f), inc)) && !File.Exists(Path.Combine(Paths.Repo, inc)))
                    {
                        if (inc == "UnityCG.cginc" || inc.EndsWith(".cginc")) Warn(f, il, "UCL403", "#include \"" + inc + "\" is a built-in pipeline include; mixing it with URP's Core.hlsl causes redefinition errors");
                        else Err(f, il, "UCL408", "#include \"" + inc + "\" not found next to the shader or from the project root");
                    }
                }

                // what docs/UNITY_NOTES.md promises
                if (name == "ScrapCircuit/Toon")
                {
                    if (!modes.Contains("UniversalForward") && !modes.Contains("UniversalForwardOnly")) Err(f, 1, "UCL409", "ScrapCircuit/Toon needs a URP forward pass (LightMode UniversalForward)");
                    if (!modes.Contains("SRPDefaultUnlit")) Err(f, 1, "UCL409", "ScrapCircuit/Toon needs the inverted-hull outline pass with LightMode SRPDefaultUnlit (docs/UNITY_NOTES.md)");
                    else
                    {
                        int oi = modes.IndexOf("SRPDefaultUnlit");
                        int start = passStarts[oi], end = oi + 1 < passStarts.Count ? passStarts[oi + 1] : text.Length;
                        if (!Regex.IsMatch(text.Substring(start, end - start), "\\bCull\\s+Front\\b")) Err(f, LineAt(start), "UCL409", "the outline pass must use `Cull Front` (inverted hull)");
                    }
                    if (!modes.Contains("ShadowCaster")) Warn(f, 1, "UCL410", "ScrapCircuit/Toon has no ShadowCaster pass: robots using it cast no shadows");
                    if (!modes.Contains("DepthOnly")) Warn(f, 1, "UCL410", "ScrapCircuit/Toon has no DepthOnly pass: it is missing from the camera depth texture / depth prepass");
                }
                // properties referenced with the URP names must be declared in the SRP batcher buffer to batch
                if (Regex.IsMatch(text, "\\bCBUFFER_START\\s*\\(\\s*UnityPerMaterial\\s*\\)") == false && Regex.IsMatch(text, "\\bProperties\\b"))
                    Warn(f, 1, "UCL411", "no CBUFFER_START(UnityPerMaterial): the shader is not SRP Batcher compatible (works, but slower)");
            }
            foreach (var want in new[] { "ScrapCircuit/Toon" })
                if (!names.ContainsKey(want)) Err(null, 0, "UCL409", "shader \"" + want + "\" (docs/UNITY_NOTES.md) is not declared by any .shader under Assets");
            Log.Info("  L4 shaders: " + files.Count + " .shader file(s) checked" + (havePkgs ? " (package #include paths verified against URP/Core RP 17.3 source)" : " (package #include paths NOT verified: run fetch.sh)"));
        }

        // ---- L5: project files -----------------------------------------------------------------------
        static void ProjectFiles()
        {
            string pv = Path.Combine(Paths.Repo, "ProjectSettings", "ProjectVersion.txt");
            if (!File.Exists(pv)) Warn(pv, 1, "UCL500", "ProjectSettings/ProjectVersion.txt does not exist yet");
            else if (!Regex.IsMatch(File.ReadAllText(pv), "m_EditorVersion:\\s*6000\\.3\\.")) Err(pv, 1, "UCL500", "m_EditorVersion is not a 6000.3.x version");
            string manifest = Path.Combine(Paths.Repo, "Packages", "manifest.json");
            if (!File.Exists(manifest)) Warn(manifest, 1, "UCL501", "Packages/manifest.json does not exist yet");
            else
            {
                var inst = Packages.Installed(out string src);
                if (src.Contains("UNPARSEABLE")) Err(manifest, 1, "UCL501", src);
                void Need(string pkg, string prefix)
                {
                    if (!inst.TryGetValue(pkg, out var v)) Err(manifest, 1, "UCL501", "dependency " + pkg + " is missing");
                    else if (!v.StartsWith(prefix)) Err(manifest, 1, "UCL501", pkg + " is " + v + ", docs/UNITY_NOTES.md says " + prefix + "x");
                }
                Need("com.unity.render-pipelines.universal", "17.3."); Need("com.unity.inputsystem", "1.14."); Need("com.unity.ugui", "2.0.");
            }
            string assets = Path.Combine(Paths.Repo, "Assets");
            if (Directory.Exists(assets))
            {
                foreach (var a in Directory.GetFiles(assets, "*.asmdef", SearchOption.AllDirectories))
                {
                    var ad = Asmdef.Load(a);
                    if (ad.ParseError != null) Err(a, 1, "UCL502", "asmdef is not valid JSON: " + ad.ParseError);
                    string rel = a.Substring(assets.Length);
                    if (rel.Split('/', '\\').Contains("Editor") && !ad.EditorOnly) Err(a, 1, "UCL502", "asmdef inside an Editor folder must set includePlatforms to [\"Editor\"], or player builds try to compile UnityEditor code");
                }
                // a MonoBehaviour/ScriptableObject can only be stored in a scene, prefab or asset when its file is named after the class
                foreach (var f in Directory.GetFiles(assets, "*.cs", SearchOption.AllDirectories))
                {
                    var text = File.ReadAllText(f);
                    if (text.Length > 0 && text[0] == '\uFEFF' && text.Length > 1 && text[1] == '\uFEFF') Warn(f, 1, "UCL503", "double byte-order mark");
                    if (text.Contains("\r\n") && text.Replace("\r\n", "").Contains("\n")) Warn(f, 1, "UCL503", "mixed line endings (Unity logs a warning for every such file)");
                }
            }
            Log.Info("  L5 project files: ProjectVersion, manifest, asmdefs, source file encoding checked");
        }
    }
}
