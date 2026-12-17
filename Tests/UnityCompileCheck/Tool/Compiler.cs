using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

namespace Ucc
{
    enum Flavor { Editor, PlayerWin, PlayerWebGL }

    static class Defines
    {
        public const string UnityVersion = "6000.3.9";

        /// <summary>Scripting defines Unity 6000.3 sets for a project using the Input System and .NET Standard 2.1.</summary>
        public static List<string> Unity6(Flavor f)
        {
            var d = new List<string>();
            for (int m = 3; m <= 6; m++) d.Add("UNITY_5_" + m + "_OR_NEWER");
            for (int y = 2017; y <= 2023; y++)
                for (int m = 1; m <= (y == 2023 ? 3 : 4); m++) d.Add("UNITY_" + y + "_" + m + "_OR_NEWER");
            for (int m = 0; m <= 3; m++) d.Add("UNITY_6000_" + m + "_OR_NEWER");
            d.AddRange(new[] { "UNITY_6000", "UNITY_6000_3", "UNITY_6000_3_9", "UNITY_64",
                "ENABLE_INPUT_SYSTEM", "NET_STANDARD", "NET_STANDARD_2_0", "NET_STANDARD_2_1", "NETSTANDARD", "NETSTANDARD2_1",
                "CSHARP_7_3_OR_NEWER", "UNITY_ASSERTIONS" });
            switch (f)
            {
                case Flavor.Editor:
                    d.AddRange(new[] { "UNITY_EDITOR", "UNITY_EDITOR_64", "UNITY_EDITOR_WIN", "UNITY_STANDALONE", "UNITY_STANDALONE_WIN",
                        "ENABLE_MONO", "DEBUG", "TRACE" });
                    break;
                case Flavor.PlayerWin:
                    d.AddRange(new[] { "UNITY_STANDALONE", "UNITY_STANDALONE_WIN", "ENABLE_MONO" });
                    break;
                case Flavor.PlayerWebGL:
                    d.AddRange(new[] { "UNITY_WEBGL", "ENABLE_IL2CPP" });
                    break;
            }
            return d;
        }
    }

    class Diag
    {
        public string File; public int Line, Col; public string Id, Message; public bool Error;
        public override string ToString() =>
            (File != null ? Paths.Rel(File) + "(" + Line + "," + Col + "): " : "") + (Error ? "error " : "warning ") + Id + ": " + Message;
    }

    static class Compiler
    {
        public static CSharpParseOptions ParseOptions(IEnumerable<string> defines) =>
            new CSharpParseOptions(LanguageVersion.CSharp9, DocumentationMode.None, SourceCodeKind.Regular, defines);

        public static List<SyntaxTree> Parse(IEnumerable<string> files, IEnumerable<string> defines)
        {
            var po = ParseOptions(defines);
            var bag = new System.Collections.Concurrent.ConcurrentBag<SyntaxTree>();
            System.Threading.Tasks.Parallel.ForEach(files, f =>
                bag.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(f), po, f, Encoding.UTF8)));
            return bag.OrderBy(t => t.FilePath, StringComparer.Ordinal).ToList();
        }

        static readonly Dictionary<string, MetadataReference> refCache = new Dictionary<string, MetadataReference>();
        public static MetadataReference Ref(string path)
        {
            lock (refCache)
            {
                string key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
                if (!refCache.TryGetValue(key, out var r)) refCache[key] = r = MetadataReference.CreateFromFile(path);
                return r;
            }
        }

        public static CSharpCompilation Create(string asmName, IEnumerable<SyntaxTree> trees, IEnumerable<string> refs,
            bool allowUnsafe, bool ignoreAccess, IEnumerable<string> suppress = null, IEnumerable<MetadataReference> extraRefs = null)
        {
            var opts = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: allowUnsafe,
                optimizationLevel: OptimizationLevel.Debug, concurrentBuild: true, deterministic: true,
                assemblyIdentityComparer: DesktopAssemblyIdentityComparer.Default);
            var sup = new Dictionary<string, ReportDiagnostic> { { "CS1701", ReportDiagnostic.Suppress }, { "CS1702", ReportDiagnostic.Suppress }, { "CS1705", ReportDiagnostic.Suppress } };
            if (suppress != null) foreach (var s in suppress) sup[s] = ReportDiagnostic.Suppress;
            opts = opts.WithSpecificDiagnosticOptions(sup);
            if (ignoreAccess)
            {
                opts = opts.WithMetadataImportOptions(MetadataImportOptions.All);
                var p = typeof(CSharpCompilationOptions).GetProperty("TopLevelBinderFlags", BindingFlags.Instance | BindingFlags.NonPublic);
                // BinderFlags.IgnoreAccessibility = 1 << 22
                p.SetValue(opts, (uint)1 << 22);
            }
            var all = refs.Distinct().Select(Ref).ToList();
            if (extraRefs != null) all.AddRange(extraRefs);
            return CSharpCompilation.Create(asmName, trees, all, opts);
        }

        public static List<Diag> ToDiags(IEnumerable<Diagnostic> ds)
        {
            var list = new List<Diag>();
            foreach (var d in ds)
            {
                if (d.Severity != DiagnosticSeverity.Error && d.Severity != DiagnosticSeverity.Warning) continue;
                var x = new Diag { Id = d.Id, Message = d.GetMessage(), Error = d.Severity == DiagnosticSeverity.Error };
                if (d.Location.IsInSource)
                {
                    var ls = d.Location.GetLineSpan();
                    x.File = ls.Path; x.Line = ls.StartLinePosition.Line + 1; x.Col = ls.StartLinePosition.Character + 1;
                }
                list.Add(x);
            }
            return list.OrderBy(d => d.File, StringComparer.Ordinal).ThenBy(d => d.Line).ThenBy(d => d.Col).ToList();
        }

        /// <summary>Full compile (bodies included) and emit to outPath.</summary>
        public static List<Diag> Build(CSharpCompilation comp, string outPath, out bool ok)
        {
            using var ms = new MemoryStream();
            var res = comp.Emit(ms);
            ok = res.Success;
            if (ok && outPath != null) File.WriteAllBytes(outPath, ms.ToArray());
            return ToDiags(res.Diagnostics);
        }

        // ------------------------------------------------------------------------------------------
        // Reference assembly from real package source.
        //
        // Emits metadata only (method bodies are never bound), so the result is the package's real
        // declared API. Declarations that cannot be resolved against the available references (for
        // example a signature that mentions a Unity 6 engine type missing from the 2021.3 reference
        // modules, or a Burst/Collections type) are PRUNED and logged. Pruning only ever removes API,
        // so game code that compiles against the result uses declarations that really exist in the
        // package source; game code that needs a pruned declaration fails loudly instead.
        // ------------------------------------------------------------------------------------------
        public static bool BuildReferenceFromSource(string asmName, List<SyntaxTree> trees, List<string> refs, string outPath,
            List<string> prunedLog, out List<Diag> remaining)
        {
            remaining = new List<Diag>();
            for (int iter = 0; iter < 60; iter++)
            {
                var comp = Create(asmName, trees, refs, allowUnsafe: true, ignoreAccess: true);
                var errors = comp.GetDeclarationDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
                if (errors.Count == 0)
                {
                    using var ms = new MemoryStream();
                    var res = comp.Emit(ms, options: new EmitOptions(metadataOnly: true, includePrivateMembers: true));
                    errors = res.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
                    if (res.Success)
                    {
                        File.WriteAllBytes(outPath, ms.ToArray());
                        return true;
                    }
                }
                int removed = 0;
                var byTree = errors.Where(e => e.Location.IsInSource).GroupBy(e => e.Location.SourceTree);
                var replace = new Dictionary<SyntaxTree, SyntaxTree>();
                foreach (var g in byTree)
                {
                    var root = g.Key.GetRoot();
                    var kill = new HashSet<SyntaxNode>();
                    foreach (var e in g)
                    {
                        var node = PruneTarget(root, e);
                        if (node == null) continue;
                        if (kill.Add(node))
                            prunedLog.Add(asmName + ": " + Describe(node) + "   <- " + e.Id + " " + e.GetMessage() + "  [" + Path.GetFileName(g.Key.FilePath) + ":" + (e.Location.GetLineSpan().StartLinePosition.Line + 1) + "]");
                    }
                    // drop nodes nested inside other removed nodes
                    var top = kill.Where(n => !n.Ancestors().Any(kill.Contains)).ToList();
                    if (top.Count == 0) continue;
                    removed += top.Count;
                    var newRoot = root.RemoveNodes(top, SyntaxRemoveOptions.KeepUnbalancedDirectives);
                    replace[g.Key] = g.Key.WithRootAndOptions(newRoot, g.Key.Options);
                }
                if (removed == 0)
                {
                    remaining = ToDiags(errors);
                    return false;
                }
                trees = trees.Select(t => replace.TryGetValue(t, out var n) ? n : t).ToList();
            }
            remaining.Add(new Diag { Id = "UCC0001", Error = true, Message = "pruning did not converge for " + asmName });
            return false;
        }

        static SyntaxNode PruneTarget(SyntaxNode root, Diagnostic e)
        {
            var node = root.FindNode(e.Location.SourceSpan, getInnermostNodeForTie: true);
            // An unresolvable attribute: drop only the attribute (list), keep the member.
            var attr = node.AncestorsAndSelf().OfType<AttributeListSyntax>().FirstOrDefault();
            if (attr != null) return attr;
            var usingDir = node.AncestorsAndSelf().OfType<UsingDirectiveSyntax>().FirstOrDefault();
            if (usingDir != null) return usingDir;
            // "does not implement interface member": drop the interface from the base list, keep the type.
            if (e.Id == "CS0535" || e.Id == "CS0738" || e.Id == "CS0737")
            {
                var bt = node.AncestorsAndSelf().OfType<BaseTypeSyntax>().FirstOrDefault();
                if (bt != null && bt.Parent is BaseListSyntax bl) return bl.Types.Count == 1 ? (SyntaxNode)bl : bt;
            }
            // An unresolvable interface in a base list: drop that entry only (the type keeps its real members but
            // loses the interface). Recognised by the I-prefix convention or by not being the first entry.
            if (e.Id == "CS0246" || e.Id == "CS0234" || e.Id == "CS0426" || e.Id == "CS0308")
            {
                var bt = node.AncestorsAndSelf().OfType<BaseTypeSyntax>().FirstOrDefault();
                if (bt != null && bt.Parent is BaseListSyntax bl)
                {
                    string nm = bt.Type.ToString(); nm = nm.Substring(nm.LastIndexOf('.') + 1);
                    bool looksInterface = nm.Length > 1 && nm[0] == 'I' && char.IsUpper(nm[1]);
                    if (looksInterface || bl.Types.IndexOf(bt) > 0) return bl.Types.Count == 1 ? (SyntaxNode)bl : bt;
                }
            }
            foreach (var a in node.AncestorsAndSelf())
            {
                if (a is EnumMemberDeclarationSyntax) return a;
                if (a is MemberDeclarationSyntax m && !(a is BaseNamespaceDeclarationSyntax) && !(a is GlobalStatementSyntax))
                    return m;   // member, or the whole type when the error is in its header
            }
            return null;
        }

        static string Describe(SyntaxNode n)
        {
            string owner = string.Join(".", n.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.Text));
            string self;
            switch (n)
            {
                case BaseTypeDeclarationSyntax t: self = "type " + t.Identifier.Text; break;
                case DelegateDeclarationSyntax d: self = "delegate " + d.Identifier.Text; break;
                case MethodDeclarationSyntax m: self = m.Identifier.Text + m.ParameterList.ToString().Replace("\n", " ").Replace("\r", ""); break;
                case ConstructorDeclarationSyntax c: self = "ctor" + c.ParameterList.ToString().Replace("\n", " ").Replace("\r", ""); break;
                case PropertyDeclarationSyntax p: self = "property " + p.Identifier.Text; break;
                case FieldDeclarationSyntax f: self = "field " + string.Join(",", f.Declaration.Variables.Select(v => v.Identifier.Text)); break;
                case EventFieldDeclarationSyntax ef: self = "event " + string.Join(",", ef.Declaration.Variables.Select(v => v.Identifier.Text)); break;
                case AttributeListSyntax al: self = "attribute " + al.ToString().Trim(); break;
                case UsingDirectiveSyntax u: self = u.ToString().Trim(); break;
                case BaseTypeSyntax b: self = "base " + b.ToString().Trim(); break;
                case BaseListSyntax b2: self = "bases " + b2.ToString().Trim(); break;
                default: self = n.Kind().ToString(); break;
            }
            if (self.Length > 160) self = self.Substring(0, 160) + "...";
            return (owner.Length > 0 ? owner + " :: " : "") + self;
        }
    }
}
