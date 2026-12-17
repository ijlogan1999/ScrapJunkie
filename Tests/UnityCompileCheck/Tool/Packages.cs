using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis;

namespace Ucc
{
    /// <summary>Unity packages whose REAL source (cloned by fetch.sh) is compiled into reference assemblies.</summary>
    class PackageAsm
    {
        public string AsmName;      // assembly / asmdef name
        public string AsmdefPath;   // relative to cache/src
        public string[] Deps;       // other package assemblies it references (asmdef GUID references resolved by hand)
        public bool EditorOnly;
    }

    static class Packages
    {
        public static readonly PackageAsm[] All =
        {
            new PackageAsm { AsmName = "UnityEngine.UI", AsmdefPath = "uGUI/com.unity.ugui/Runtime/UGUI/UnityEngine.UI.asmdef", Deps = new string[0] },
            new PackageAsm { AsmName = "Unity.InputSystem", AsmdefPath = "InputSystem/Packages/com.unity.inputsystem/InputSystem/Unity.InputSystem.asmdef", Deps = new[] { "UnityEngine.UI" } },
            new PackageAsm { AsmName = "Unity.RenderPipelines.Core.Runtime", AsmdefPath = "Graphics/Packages/com.unity.render-pipelines.core/Runtime/Unity.RenderPipelines.Core.Runtime.asmdef", Deps = new[] { "UnityEngine.UI", "Unity.InputSystem" } },
            new PackageAsm { AsmName = "Unity.RenderPipelines.GPUDriven.Runtime", AsmdefPath = "Graphics/Packages/com.unity.render-pipelines.core/Runtime/GPUDriven/Unity.RenderPipelines.GPUDriven.Runtime.asmdef", Deps = new[] { "Unity.RenderPipelines.Core.Runtime" } },
            new PackageAsm { AsmName = "Unity.RenderPipelines.Universal.Runtime", AsmdefPath = "Graphics/Packages/com.unity.render-pipelines.universal/Runtime/Unity.RenderPipelines.Universal.Runtime.asmdef", Deps = new[] { "UnityEngine.UI", "Unity.InputSystem", "Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.GPUDriven.Runtime" } },
            new PackageAsm { AsmName = "UnityEditor.UI", AsmdefPath = "uGUI/com.unity.ugui/Editor/UGUI/UnityEditor.UI.asmdef", Deps = new[] { "UnityEngine.UI" }, EditorOnly = true },
            new PackageAsm { AsmName = "Unity.RenderPipelines.Core.Editor", AsmdefPath = "Graphics/Packages/com.unity.render-pipelines.core/Editor/Unity.RenderPipelines.Core.Editor.asmdef", Deps = new[] { "UnityEngine.UI", "Unity.RenderPipelines.Core.Runtime" }, EditorOnly = true },
            new PackageAsm { AsmName = "Unity.RenderPipelines.Universal.Editor", AsmdefPath = "Graphics/Packages/com.unity.render-pipelines.universal/Editor/Unity.RenderPipelines.Universal.Editor.asmdef", Deps = new[] { "UnityEngine.UI", "Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.GPUDriven.Runtime", "Unity.RenderPipelines.Core.Editor", "Unity.RenderPipelines.Universal.Runtime" }, EditorOnly = true },
        };

        /// <summary>Packages (name -> version) assumed installed when evaluating asmdef versionDefines.</summary>
        public static Dictionary<string, string> Installed(out string source)
        {
            var d = new Dictionary<string, string>();
            string manifest = Path.Combine(Paths.Repo, "Packages", "manifest.json");
            if (File.Exists(manifest))
            {
                source = "Packages/manifest.json";
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(manifest), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    if (doc.RootElement.TryGetProperty("dependencies", out var deps))
                        foreach (var p in deps.EnumerateObject()) d[p.Name] = p.Value.GetString();
                }
                catch (Exception e) { source = "Packages/manifest.json (UNPARSEABLE: " + e.Message + ")"; }
            }
            else
            {
                source = "built-in default (no Packages/manifest.json yet)";
                foreach (var n in new[] { "com.unity.modules.audio", "com.unity.modules.particlesystem", "com.unity.modules.ui", "com.unity.modules.imgui",
                    "com.unity.modules.animation", "com.unity.modules.uielements", "com.unity.modules.jsonserialize", "com.unity.modules.imageconversion" }) d[n] = "1.0.0";
                d["com.unity.render-pipelines.universal"] = "17.3.0"; d["com.unity.inputsystem"] = "1.14.2"; d["com.unity.ugui"] = "2.0.0";
            }
            // transitive dependencies of the packages whose package.json we have
            var pj = new Dictionary<string, string>
            {
                { "com.unity.ugui", "uGUI/com.unity.ugui/package.json" },
                { "com.unity.inputsystem", "InputSystem/Packages/com.unity.inputsystem/package.json" },
                { "com.unity.render-pipelines.core", "Graphics/Packages/com.unity.render-pipelines.core/package.json" },
                { "com.unity.render-pipelines.universal", "Graphics/Packages/com.unity.render-pipelines.universal/package.json" },
            };
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (var kv in pj)
                {
                    if (!d.ContainsKey(kv.Key)) continue;
                    string f = Path.Combine(Paths.Src, kv.Value);
                    if (!File.Exists(f)) continue;
                    using var doc = JsonDocument.Parse(File.ReadAllText(f));
                    if (doc.RootElement.TryGetProperty("dependencies", out var deps))
                        foreach (var p in deps.EnumerateObject())
                            if (!d.ContainsKey(p.Name)) { d[p.Name] = p.Value.GetString(); grew = true; }
                }
            }
            return d;
        }

        public static string RefPath(string asmName, Flavor f) =>
            Path.Combine(Paths.Refs, f == Flavor.Editor ? "editor" : "player", asmName + ".dll");

        /// <summary>Builds (or reuses) the reference assembly of every package for the given flavor. Returns false on failure.</summary>
        public static bool BuildAll(Flavor flavor, List<string> engineRefs, Dictionary<string, string> installed, string stampSeed, List<string> report)
        {
            bool editor = flavor == Flavor.Editor;
            Directory.CreateDirectory(Path.GetDirectoryName(RefPath("x", flavor)));
            bool ok = true;
            foreach (var p in All)
            {
                if (p.EditorOnly && !editor) continue;
                string asmdefPath = Path.Combine(Paths.Src, p.AsmdefPath);
                if (!File.Exists(asmdefPath)) { report.Add("MISSING source for " + p.AsmName + " (" + p.AsmdefPath + "); run fetch.sh"); ok = false; continue; }
                var asmdef = Asmdef.Load(asmdefPath);
                var files = asmdef.Sources();
                var defines = Defines.Unity6(flavor);
                defines.AddRange(asmdef.EvalVersionDefines(installed));
                string outPath = RefPath(p.AsmName, flavor);
                string logPath = outPath + ".pruned.txt";
                var refs = new List<string>(engineRefs);
                foreach (var dep in p.Deps) refs.Add(RefPath(dep, flavor));
                string stamp = Hashing.Of(new[] { stampSeed, Hashing.OfFiles(files), string.Join(";", defines), string.Join(";", refs.Select(r => r + File.GetLastWriteTimeUtc(r).Ticks)) });
                string stampPath = outPath + ".stamp";
                if (File.Exists(outPath) && File.Exists(stampPath) && File.ReadAllText(stampPath) == stamp)
                {
                    report.Add(Summary(p, flavor, files.Count, File.Exists(logPath) ? File.ReadAllLines(logPath).Length : 0, true));
                    continue;
                }
                var trees = Compiler.Parse(files, defines);
                var pruned = new List<string>();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool built = Compiler.BuildReferenceFromSource(p.AsmName, trees, refs, outPath, pruned, out var remaining);
                File.WriteAllLines(logPath, pruned);
                if (!built)
                {
                    ok = false;
                    report.Add("FAILED to build reference assembly " + p.AsmName + " (" + flavor + "): " + remaining.Count + " unresolved declaration errors");
                    foreach (var d in remaining.Take(15)) report.Add("    " + d);
                    if (File.Exists(stampPath)) File.Delete(stampPath);
                    continue;
                }
                File.WriteAllText(stampPath, stamp);
                report.Add(Summary(p, flavor, files.Count, pruned.Count, false) + "  " + sw.ElapsedMilliseconds + " ms");
            }
            return ok;
        }

        static string Summary(PackageAsm p, Flavor f, int files, int pruned, bool cached) =>
            "  " + (f == Flavor.Editor ? "editor" : "player") + "/" + p.AsmName + ".dll  from " + files + " real source files, " + pruned + " declarations pruned" + (cached ? "  (cached)" : "");
    }
}
