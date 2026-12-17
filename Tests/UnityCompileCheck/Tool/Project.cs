using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Ucc
{
    class Unit
    {
        public string Name; public Asmdef Asmdef; public List<string> Files = new List<string>();
        public bool EditorOnly;
    }

    static class Project
    {
        static readonly string[] FlavorNames = { "editor", "player-win64", "player-webgl" };
        static readonly HashSet<string> AlwaysShown = new HashSet<string> { "CS0618", "CS0612", "CS0619", "UCC1002", "UCC3002", "UCC3003" };

        public static Dictionary<string, string> GuidMap()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in new[] { Paths.Src, Path.Combine(Paths.Repo, "Assets"), Path.Combine(Paths.Repo, "Packages") })
            {
                if (!Directory.Exists(root)) continue;
                foreach (var meta in Directory.GetFiles(root, "*.asmdef.meta", SearchOption.AllDirectories))
                {
                    string asmdef = meta.Substring(0, meta.Length - 5);
                    if (!File.Exists(asmdef)) continue;
                    var line = File.ReadLines(meta).FirstOrDefault(l => l.StartsWith("guid:"));
                    if (line != null) map[line.Substring(5).Trim()] = Asmdef.Load(asmdef).Name;
                }
            }
            return map;
        }

        public static List<Unit> Discover(List<Diag> diags)
        {
            string assets = Path.Combine(Paths.Repo, "Assets");
            var units = new List<Unit>();
            if (!Directory.Exists(assets)) return units;
            var asmdefs = Directory.GetFiles(assets, "*.asmdef", SearchOption.AllDirectories)
                .Where(f => !Asmdef.HiddenForUnity(f.Substring(assets.Length))).Select(Asmdef.Load).ToList();
            foreach (var a in asmdefs)
            {
                if (a.ParseError != null) diags.Add(new Diag { File = a.Path, Line = 1, Col = 1, Error = true, Id = "UCC3000", Message = "asmdef is not valid JSON: " + a.ParseError });
                units.Add(new Unit { Name = a.Name, Asmdef = a, EditorOnly = a.EditorOnly });
            }
            foreach (var g in units.GroupBy(u => u.Name).Where(g => g.Count() > 1))
                diags.Add(new Diag { File = g.First().Asmdef.Path, Line = 1, Col = 1, Error = true, Id = "UCC3000", Message = "duplicate assembly name '" + g.Key + "'" });
            foreach (var g in units.GroupBy(u => u.Asmdef.Dir).Where(g => g.Count() > 1))
                diags.Add(new Diag { File = g.First().Asmdef.Path, Line = 1, Col = 1, Error = true, Id = "UCC3000", Message = "more than one .asmdef in the same folder" });
            var loose = new Unit { Name = "Assembly-CSharp" };
            var looseEd = new Unit { Name = "Assembly-CSharp-Editor", EditorOnly = true };
            foreach (var f in Directory.GetFiles(assets, "*.cs", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
            {
                string rel = f.Substring(assets.Length);
                if (Asmdef.HiddenForUnity(rel)) continue;
                Unit owner = null; int best = -1;
                foreach (var u in units)
                    if (f.StartsWith(u.Asmdef.Dir + Path.DirectorySeparatorChar) && u.Asmdef.Dir.Length > best) { owner = u; best = u.Asmdef.Dir.Length; }
                if (owner == null) owner = rel.Split('/', '\\').Contains("Editor") ? looseEd : loose;
                owner.Files.Add(f);
            }
            if (loose.Files.Count > 0) units.Add(loose);
            if (looseEd.Files.Count > 0) units.Add(looseEd);
            return units;
        }

        public static int Run(Dictionary<string, string> installed)
        {
            var global = new List<Diag>();
            var units = Discover(global);
            var guids = GuidMap();
            var byName = new Dictionary<string, Unit>();
            foreach (var u in units) byName[u.Name] = u;
            var pkgNames = new HashSet<string>(Packages.All.Select(p => p.AsmName));

            // what the notes say must exist
            foreach (var want in new[] { "ScrapCircuit.Sim", "ScrapCircuit.Game", "ScrapCircuit.Editor" })
                if (!byName.ContainsKey(want))
                    Log.Info("  note: assembly definition '" + want + "' (docs/UNITY_NOTES.md) does not exist yet");

            // dependency order
            var ordered = new List<Unit>(); var state = new Dictionary<Unit, int>();
            void Visit(Unit u)
            {
                if (state.TryGetValue(u, out int s)) { if (s == 1) global.Add(new Diag { File = u.Asmdef?.Path, Line = 1, Col = 1, Error = true, Id = "UCC3000", Message = "cyclic asmdef references involving '" + u.Name + "'" }); return; }
                state[u] = 1;
                foreach (var r in RefNames(u, units, guids)) if (byName.TryGetValue(r, out var dep) && dep != u) Visit(dep);
                state[u] = 2; ordered.Add(u);
            }
            foreach (var u in units) Visit(u);

            var merged = new Dictionary<string, (Diag d, List<string> flavors)>();
            void Add(Diag d, string flavor)
            {
                string key = d.ToString();
                if (!merged.TryGetValue(key, out var e)) merged[key] = e = (d, new List<string>());
                if (flavor != null && !e.flavors.Contains(flavor)) e.flavors.Add(flavor);
            }
            foreach (var d in global) Add(d, null);

            var summary = new List<string>();
            var off = new List<string>(); Program.EngineRefsFor(false, installed, off);
            Log.Info("  built-in modules not enabled by Packages/manifest.json (their types are unavailable): " + (off.Count == 0 ? "none" : string.Join(", ", off.Distinct())));
            for (int fi = 0; fi < 3; fi++)
            {
                var flavor = (Flavor)fi; bool editor = flavor == Flavor.Editor;
                var built = new Dictionary<string, CSharpCompilation>();
                foreach (var u in ordered)
                {
                    if (u.EditorOnly && !editor) continue;
                    if (u.Files.Count == 0) { if (editor) summary.Add("  " + u.Name + ": no source files yet"); continue; }
                    var defines = Defines.Unity6(flavor);
                    if (u.Asmdef != null)
                    {
                        defines.AddRange(u.Asmdef.EvalVersionDefines(installed));
                        if (u.Asmdef.DefineConstraints.Any(c => c.StartsWith("!") ? defines.Contains(c.Substring(1)) : !defines.Contains(c))) continue;
                    }
                    var refs = new List<string>(); var extra = new List<MetadataReference>();
                    var local = new List<Diag>();
                    if (u.Asmdef != null && u.Asmdef.NoEngineReferences) refs.AddRange(Program.NetStandard);
                    else refs.AddRange(Program.EngineRefsFor(editor, installed));
                    var declared = new HashSet<string>();
                    foreach (var r in RefNames(u, units, guids))
                    {
                        declared.Add(r);
                        if (byName.TryGetValue(r, out var dep))
                        {
                            if (built.TryGetValue(r, out var dc)) extra.Add(dc.ToMetadataReference());
                            else if (dep.EditorOnly && !editor)
                                local.Add(new Diag { File = u.Asmdef?.Path, Line = 1, Col = 1, Error = false, Id = "UCC3003", Message = "'" + u.Name + "' references the editor-only assembly '" + r + "', which does not exist in player builds" });
                        }
                        else if (pkgNames.Contains(r))
                        {
                            string p = Packages.RefPath(r, flavor);
                            if (File.Exists(p)) refs.Add(p);
                        }
                        else if (editor)
                            local.Add(new Diag { File = u.Asmdef?.Path, Line = 1, Col = 1, Error = false, Id = "UCC3002", Message = "reference '" + r + "' is not an assembly this harness can provide (known: project asmdefs, " + string.Join(", ", pkgNames) + "); code using it cannot be checked" });
                    }
                    var trees = Compiler.Parse(u.Files, defines);
                    var comp = Compiler.Create(u.Name, trees, refs, u.Asmdef != null && u.Asmdef.AllowUnsafe, false, null, extra);
                    var diags = Compiler.ToDiags(comp.GetDiagnostics());
                    built[u.Name] = comp;
                    int errs = diags.Count(d => d.Error);
                    if (errs > 0 && u.Asmdef != null)
                    {
                        // would an undeclared package/project reference fix errors?
                        foreach (var cand in pkgNames.Concat(byName.Keys).Distinct())
                        {
                            if (declared.Contains(cand) || cand == u.Name) continue;
                            var refs2 = new List<string>(refs); var extra2 = new List<MetadataReference>(extra);
                            if (pkgNames.Contains(cand)) { string p = Packages.RefPath(cand, flavor); if (!File.Exists(p)) continue; refs2.Add(p); }
                            else if (built.TryGetValue(cand, out var bc)) extra2.Add(bc.ToMetadataReference()); else continue;
                            int e2 = Compiler.Create(u.Name, trees, refs2, u.Asmdef.AllowUnsafe, false, null, extra2).GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error);
                            if (e2 < errs)
                                local.Add(new Diag { File = u.Asmdef.Path, Line = 1, Col = 1, Error = true, Id = "UCC3001", Message = "asmdef '" + u.Name + "' is missing a reference to '" + cand + "' (" + (errs - e2) + " of " + errs + " compile errors disappear when it is added)" });
                        }
                    }
                    List<Diag> apiDiags = new List<Diag>();
                    if (fi < 2 && !(u.Asmdef != null && u.Asmdef.NoEngineReferences)) apiDiags = Program.Api.CheckUsages(comp);
                    foreach (var d in diags.Concat(local).Concat(apiDiags)) Add(d, FlavorNames[fi]);
                    summary.Add("  " + u.Name + " [" + FlavorNames[fi] + "]: " + u.Files.Count + " files, " + (errs + local.Count(d => d.Error) + apiDiags.Count(d => d.Error)) + " errors, " +
                        (diags.Count - errs + apiDiags.Count(d => !d.Error)) + " warnings");
                }
            }

            var all = merged.Values.OrderBy(e => e.d.File ?? "", StringComparer.Ordinal).ThenBy(e => e.d.Line).ThenBy(e => e.d.Col).ToList();
            int errors = 0, warnings = 0, hidden = 0;
            foreach (var e in all)
            {
                string tag = e.flavors.Count == 0 || e.flavors.Count == 3 ? "" : "  [only in: " + string.Join(", ", e.flavors) + "]";
                if (e.d.Error) { errors++; Log.Info(e.d + tag); }
                else
                {
                    warnings++;
                    if (Program.ShowWarnings || AlwaysShown.Contains(e.d.Id)) Log.Info(e.d + tag); else hidden++;
                }
            }
            foreach (var s in summary) Log.Info(s);
            Log.Info("  project total: " + errors + " error(s), " + warnings + " warning(s)" + (hidden > 0 ? " (" + hidden + " non-obsolete warnings hidden; pass --warnings to list)" : ""));
            return errors;
        }

        static List<string> RefNames(Unit u, List<Unit> units, Dictionary<string, string> guids)
        {
            var l = new List<string>();
            if (u.Asmdef == null)
            {
                // predefined assemblies reference every auto-referenced asmdef and package assembly
                foreach (var o in units) if (o.Asmdef != null && o.Asmdef.AutoReferenced && (!o.EditorOnly || u.EditorOnly)) l.Add(o.Name);
                foreach (var p in Packages.All) if (!p.EditorOnly || u.EditorOnly) l.Add(p.AsmName);
                if (u.Name == "Assembly-CSharp-Editor") l.Add("Assembly-CSharp");
                return l;
            }
            foreach (var r in u.Asmdef.References)
            {
                if (r.StartsWith("GUID:", StringComparison.OrdinalIgnoreCase))
                    l.Add(guids.TryGetValue(r.Substring(5), out var n) ? n : r);
                else l.Add(r);
            }
            return l;
        }
    }
}
