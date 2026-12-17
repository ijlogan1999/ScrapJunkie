using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace Ucc
{
    /// <summary>
    /// Proves on every run that the harness itself works: Sample/Runtime and Sample/Editor must compile clean
    /// (they exercise uGUI, Input System and URP volume APIs), and every file in Sample/MustFail must be
    /// rejected with the diagnostic it declares in an "// EXPECT: id" comment.
    /// </summary>
    static class SelfTest
    {
        static readonly string[] RuntimePkgs = { "UnityEngine.UI", "Unity.InputSystem", "Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.Universal.Runtime" };
        static readonly string[] EditorPkgs = { "UnityEditor.UI", "Unity.RenderPipelines.Core.Editor", "Unity.RenderPipelines.Universal.Editor" };

        static List<string> Refs(Flavor f, bool withEditorPkgs)
        {
            var refs = new List<string>(Program.EngineRefs(f == Flavor.Editor));
            foreach (var p in RuntimePkgs) refs.Add(Packages.RefPath(p, f));
            if (withEditorPkgs) foreach (var p in EditorPkgs) refs.Add(Packages.RefPath(p, f));
            return refs;
        }

        public static int Run(Dictionary<string, string> installed)
        {
            int failures = 0;
            string dir = Path.Combine(Paths.Harness, "Sample");
            var runtime = Files(Path.Combine(dir, "Runtime")); var editor = Files(Path.Combine(dir, "Editor")); var mustFail = Files(Path.Combine(dir, "MustFail"));
            MetadataReference runtimeEditorRef = null;
            foreach (Flavor f in Enum.GetValues(typeof(Flavor)))
            {
                var comp = Compiler.Create("Sample.Runtime", Compiler.Parse(runtime, Defines.Unity6(f)), Refs(f, false), false, false);
                var diags = Compiler.ToDiags(comp.GetDiagnostics());
                if (f != Flavor.PlayerWebGL) diags.AddRange(Program.Api.CheckUsages(comp));
                foreach (var d in diags.Where(d => d.Error)) { failures++; Log.Info(d + "  [" + f + "]"); }
                if (f == Flavor.Editor) runtimeEditorRef = comp.ToMetadataReference();
            }
            {
                var comp = Compiler.Create("Sample.Editor", Compiler.Parse(editor, Defines.Unity6(Flavor.Editor)), Refs(Flavor.Editor, true), false, false, null, new[] { runtimeEditorRef });
                var diags = Compiler.ToDiags(comp.GetDiagnostics());
                diags.AddRange(Program.Api.CheckUsages(comp));
                foreach (var d in diags.Where(d => d.Error)) { failures++; Log.Info(d.ToString()); }
            }
            Log.Info("  positive samples: " + runtime.Count + " runtime + " + editor.Count + " editor file(s), " + (failures == 0 ? "compile clean in editor, win64 player and WebGL player configurations" : failures + " UNEXPECTED errors"));
            int caught = 0;
            foreach (var file in mustFail)
            {
                string text = File.ReadAllText(file);
                var expect = Regex.Matches(text, @"//\s*EXPECT:\s*(\w+)").Select(m => m.Groups[1].Value).Distinct().ToList();
                var flavor = text.Contains("// FLAVOR: player") ? Flavor.PlayerWin : Flavor.Editor;
                var comp = Compiler.Create("Sample.MustFail", Compiler.Parse(new[] { file }, Defines.Unity6(flavor)), Refs(flavor, flavor == Flavor.Editor), false, false);
                var diags = Compiler.ToDiags(comp.GetDiagnostics());
                diags.AddRange(Program.Api.CheckUsages(comp));
                var ids = new HashSet<string>(diags.Where(d => d.Error).Select(d => d.Id));
                var missing = expect.Where(e => !ids.Contains(e)).ToList();
                if (expect.Count == 0 || missing.Count > 0)
                {
                    failures++;
                    Log.Info(Paths.Rel(file) + "(1,1): error UCC0002: harness self-test: expected this file to be rejected with " + string.Join(",", expect) + " but got [" + string.Join(",", ids) + "]");
                }
                else caught++;
            }
            Log.Info("  negative samples: " + caught + "/" + mustFail.Count + " rejected with the expected diagnostics");
            return failures;
        }

        static List<string> Files(string d) => Directory.Exists(d) ? Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories).OrderBy(x => x).ToList() : new List<string>();
    }
}
