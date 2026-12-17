using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Ucc
{
    static class Program
    {
        const string ToolVersion = "ucc-7";
        const string ModulesVersion = "2021.3.33", SdkVersion = "2021.1.14.1";

        static List<string> netstandard, engineRefs, editorRefs;
        static SourceIndex index;
        static ApiCheck api;
        static bool showWarnings;

        static int Main(string[] args)
        {
            try { return Run(args); }
            catch (Exception e)
            {
                Console.WriteLine("UnityCompileCheck: HARNESS FAILURE: " + e);
                return 3;
            }
        }

        static int Run(string[] args)
        {
            Paths.Init(args[0]);
            if (args.Contains("--lint")) return Lint.Run();
            Log.Verbose = args.Contains("--verbose");
            showWarnings = args.Contains("--warnings");
            bool sampleOnly = args.Contains("--sample-only");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int failures = 0;

            Log.Info("== UnityCompileCheck: target Unity " + Defines.UnityVersion + " (C# 9, .NET Standard 2.1) ==");
            Log.Info("-- 1. real 6000.3 engine source index (UnityCsReference) --");
            string csref = Path.Combine(Paths.Src, "UnityCsReference");
            if (!Directory.Exists(csref)) { Log.Info("UnityCsReference clone missing; run fetch.sh"); return 2; }
            index = SourceIndex.Build(new[] { Path.Combine(csref, "Runtime"), Path.Combine(csref, "Modules"), Path.Combine(csref, "Editor") });
            var allow = new HashSet<string>();
            string allowFile = Path.Combine(Paths.Harness, "api-allow.txt");
            if (File.Exists(allowFile))
                foreach (var l in File.ReadAllLines(allowFile))
                {
                    string t = l.Split('#')[0].Trim();
                    if (t.Length > 0) allow.Add(t);
                }
            api = new ApiCheck(index, allow);
            Log.Info("  indexed " + index.Types.Count + " types from " + index.FileCount + " source files");
            Log.Info("-- 2. engine/editor reference assemblies (NuGet " + ModulesVersion + " modules + " + SdkVersion + " UnityEditor, patched with Shims/) --");
            if (!PrepareEngine()) return 2;

            foreach (var (name, comp) in shimCompilations)
            {
                var sd = api.CheckShimDeclarations(comp);
                foreach (var d in sd.Where(d => d.Error)) Log.Info(d.ToString());
                int bad = sd.Count(d => d.Error);
                Log.Info("  " + name + ": " + (bad == 0 ? "all declarations confirmed against the 6000.3 source" : bad + " declarations NOT confirmed"));
                failures += bad;
            }

            Log.Info("-- 3. package reference assemblies compiled from real package source --");
            var installed = Packages.Installed(out string instSrc);
            Log.Info("  installed packages for versionDefines: " + instSrc);
            string seed = ToolVersion + engineStamp;
            var rep = new List<string>();
            bool pk = Packages.BuildAll(Flavor.Editor, editorRefs, installed, seed, rep);
            pk &= Packages.BuildAll(Flavor.PlayerWin, engineRefs, installed, seed, rep);
            foreach (var r in rep) Log.Info(r);
            if (!pk) return 2;

            Log.Info("-- 4. harness self-test (Sample/) --");
            failures += SelfTest.Run(installed);

            if (!sampleOnly)
            {
                Log.Info("-- 5. project assemblies (asmdef split under Assets/) --");
                failures += Project.Run(installed);
            }
            Log.Info("");
            Log.Info(failures == 0 ? "UnityCompileCheck: PASS (" + sw.ElapsedMilliseconds / 1000 + " s). Read README.md for what a pass does and does not prove."
                : "UnityCompileCheck: FAIL, " + failures + " error(s) (" + sw.ElapsedMilliseconds / 1000 + " s)");
            return failures == 0 ? 0 : 1;
        }

        public static string engineStamp;
        public static List<(string, CSharpCompilation)> shimCompilations = new List<(string, CSharpCompilation)>();

        public static List<string> EngineRefs(bool editor) => editor ? editorRefs : engineRefs;

        // Built-in modules that are optional packages (com.unity.modules.*). Any other engine module is always present.
        static readonly string[] OptionalModules = { "accessibility", "ai", "androidjni", "animation", "assetbundle", "audio", "cloth", "director",
            "imageconversion", "imgui", "jsonserialize", "particlesystem", "physics", "physics2d", "screencapture", "terrain", "terrainphysics",
            "tilemap", "ui", "uielements", "umbra", "unityanalytics", "unitywebrequest", "unitywebrequestassetbundle", "unitywebrequestaudio",
            "unitywebrequesttexture", "unitywebrequestwww", "vehicles", "video", "vr", "wind", "xr", "subsystems" };

        /// <summary>Engine references limited to the built-in modules the project's manifest (plus package dependencies) enables.</summary>
        public static List<string> EngineRefsFor(bool editor, Dictionary<string, string> installed, List<string> disabled = null)
        {
            var res = new List<string>();
            foreach (var r in EngineRefs(editor))
            {
                string n = Path.GetFileNameWithoutExtension(r);
                if (n.StartsWith("UnityEngine.") && n.EndsWith("Module"))
                {
                    string mod = n.Substring(12, n.Length - 12 - 6).ToLowerInvariant();
                    if (mod == "uielementsnative") mod = "uielements";
                    if (mod == "unityanalyticscommon" || mod == "unityconnect" || mod == "performancereporting") mod = "unityanalytics";
                    if (OptionalModules.Contains(mod) && !installed.ContainsKey("com.unity.modules." + mod)) { disabled?.Add(mod); continue; }
                }
                res.Add(r);
            }
            return res;
        }
        public static List<string> NetStandard => netstandard;
        public static ApiCheck Api => api;
        public static bool ShowWarnings => showWarnings;

        static bool PrepareEngine()
        {
            netstandard = Directory.GetFiles(Paths.NuGet("NETStandard.Library.Ref", "2.1.0", "ref", "netstandard2.1"), "*.dll").OrderBy(x => x).ToList();
            var modules = Directory.GetFiles(Paths.NuGet("UnityEngine.Modules", ModulesVersion, "lib", "net45"), "*.dll").OrderBy(x => x).ToList();
            string editorDll = Paths.NuGet("Unity3D.SDK", SdkVersion, "lib", "UnityEditor.dll");

            string engineDir = Path.Combine(Paths.Refs, "engine"), editorDir = Path.Combine(Paths.Refs, "editor-engine"), shimDir = Path.Combine(Paths.Refs, "shim");
            Directory.CreateDirectory(shimDir);
            var engShimSrc = ShimSources("Engine"); var edShimSrc = ShimSources("Editor");
            engineStamp = Hashing.Of(new[] { ToolVersion, ModulesVersion, SdkVersion, Hashing.OfFiles(engShimSrc), Hashing.OfFiles(edShimSrc), Hashing.OfFiles(Directory.GetFiles(Path.Combine(Paths.Harness, "Tool"), "*.cs")) });
            string stampFile = Path.Combine(Paths.Refs, "engine.stamp");
            bool cached = File.Exists(stampFile) && File.ReadAllText(stampFile) == engineStamp;

            var supp = new[] { "CS0067", "CS0649", "CS0169", "CS0414", "CS0626", "CS0108", "CS0114", "CS0660", "CS0661", "CS0659" };
            var defs = Defines.Unity6(Flavor.Editor);
            var shimDlls = new List<string>();
            var patchLog = new List<string>();

            // engine shim layers: each is compiled against the references as patched by the previous layers
            string sdkEngine = Paths.NuGet("Unity3D.SDK", SdkVersion, "lib", "UnityEngine.dll");
            string l0 = Path.Combine(Paths.Refs, "engine-L0");
            if (!cached) patchLog.AddRange(Patcher.Depublicize(modules, sdkEngine, index, l0));
            var current = Directory.GetFiles(l0, "*.dll").OrderBy(x => x).ToList();
            foreach (var layer in Layers("Engine"))
            {
                string nm = "UnityEngine.Unity6Shims." + Path.GetFileName(layer);
                string dll = Path.Combine(shimDir, nm + ".dll");
                var comp = Compiler.Create(nm, Compiler.Parse(Directory.GetFiles(layer, "*.cs", SearchOption.AllDirectories), defs), current.Concat(shimDlls).Concat(netstandard), true, false, supp);
                var ds = Compiler.Build(comp, dll, out bool ok);
                foreach (var d in ds.Where(d => d.Error)) Log.Info(d.ToString());
                if (!ok) { Log.Info("engine shims do not compile (" + Paths.Rel(layer) + ")"); return false; }
                shimCompilations.Add((Paths.Rel(layer), comp));
                string outDir = Path.Combine(Paths.Refs, "engine-" + Path.GetFileName(layer));
                if (!cached) patchLog.AddRange(Patcher.Apply(dll, current, outDir));
                current = Directory.GetFiles(outDir, "*.dll").OrderBy(x => x).ToList();
                shimDlls.Add(dll);
            }
            engineRefs = new List<string>(current);
            engineRefs.AddRange(shimDlls);
            engineRefs.AddRange(netstandard);

            // editor shim layers
            var curEd = new List<string> { editorDll };
            var edShimDlls = new List<string>();
            foreach (var layer in Layers("Editor"))
            {
                string nm = "UnityEditor.Unity6Shims." + Path.GetFileName(layer);
                string dll = Path.Combine(shimDir, nm + ".dll");
                var comp = Compiler.Create(nm, Compiler.Parse(Directory.GetFiles(layer, "*.cs", SearchOption.AllDirectories), defs), engineRefs.Concat(curEd).Concat(edShimDlls), true, false, supp);
                var ds = Compiler.Build(comp, dll, out bool ok);
                foreach (var d in ds.Where(d => d.Error)) Log.Info(d.ToString());
                if (!ok) { Log.Info("editor shims do not compile (" + Paths.Rel(layer) + ")"); return false; }
                shimCompilations.Add((Paths.Rel(layer), comp));
                string outDir = Path.Combine(Paths.Refs, "editor-engine-" + Path.GetFileName(layer));
                if (!cached) patchLog.AddRange(Patcher.Apply(dll, curEd, outDir));
                curEd = Directory.GetFiles(outDir, "*.dll").OrderBy(x => x).ToList();
                edShimDlls.Add(dll);
            }
            editorRefs = new List<string>(engineRefs);
            editorRefs.AddRange(curEd);
            editorRefs.AddRange(edShimDlls);
            if (!cached)
            {
                File.WriteAllLines(Path.Combine(Paths.Refs, "engine.patched.txt"), patchLog);
                File.WriteAllText(stampFile, engineStamp);
            }
            int np = File.ReadAllLines(Path.Combine(Paths.Refs, "engine.patched.txt")).Length;
            Log.Info("  " + File.ReadAllLines(Path.Combine(Paths.Refs, "engine.patched.txt")).FirstOrDefault());
            Log.Info("  " + modules.Count + " engine modules + UnityEditor.dll, " + (np - 1) + " shim members merged, shim source files: " + engShimSrc.Count + " engine, " + edShimSrc.Count + " editor" + (cached ? "  (cached)" : ""));
            return true;
        }

        static List<string> Layers(string sub)
        {
            string d = Path.Combine(Paths.Harness, "Shims", sub);
            return Directory.Exists(d) ? Directory.GetDirectories(d).OrderBy(x => x, StringComparer.Ordinal).ToList() : new List<string>();
        }

        static List<string> ShimSources(string sub)
        {
            string d = Path.Combine(Paths.Harness, "Shims", sub);
            return Directory.Exists(d) ? Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories).OrderBy(x => x).ToList() : new List<string>();
        }
    }
}
