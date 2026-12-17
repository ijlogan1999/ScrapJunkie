using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Ucc
{
    /// <summary>
    /// Version-skew guard. The engine/editor reference assemblies from NuGet are Unity 2021, the target is
    /// Unity 6000.3. Every UnityEngine/UnityEditor symbol the game code binds to is therefore looked up in
    /// the real 6000.3 C# source (UnityCsReference): it must be declared there (same type, member name and
    /// parameter count) and must not be [Obsolete(..., error: true)]. The same lookup verifies every
    /// hand-written shim declaration.
    /// </summary>
    class ApiCheck
    {
        readonly SourceIndex idx;
        readonly HashSet<string> allow;
        public ApiCheck(SourceIndex idx, HashSet<string> allow) { this.idx = idx; this.allow = allow; }

        public static bool IsEngineAssembly(IAssemblySymbol a)
        {
            if (a == null) return false;
            string n = a.Name;
            if (n.Contains(".Unity6Shims")) return true;
            return n == "UnityEngine" || n == "UnityEditor" || (n.StartsWith("UnityEngine.") && n.EndsWith("Module")) || (n.StartsWith("UnityEditor.") && n.EndsWith("Module"));
        }

        static string TypeKey(INamedTypeSymbol t)
        {
            var parts = new List<string>();
            for (var c = t; c != null; c = c.ContainingType)
            {
                string nm = c.Name;
                if (nm.EndsWith("__Patch")) nm = nm.Substring(0, nm.Length - 7);
                parts.Add(nm + (c.Arity > 0 ? "`" + c.Arity : ""));
            }
            parts.Reverse();
            string ns = t.ContainingNamespace != null && !t.ContainingNamespace.IsGlobalNamespace ? t.ContainingNamespace.ToDisplayString() + "." : "";
            return ns + string.Join(".", parts);
        }

        static readonly SymbolDisplayFormat ParamFmt = new SymbolDisplayFormat(
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameOnly,
            genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
            miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

        /// <summary>Returns null when fine, otherwise (isError, message).</summary>
        public (bool error, string msg)? Check(ISymbol sym)
        {
            sym = sym.OriginalDefinition;
            if (sym is IMethodSymbol ms0)
            {
                if (ms0.ReducedFrom != null) sym = ms0.ReducedFrom.OriginalDefinition;
                if (ms0.AssociatedSymbol != null) sym = ms0.AssociatedSymbol.OriginalDefinition;
                else if (ms0.MethodKind == MethodKind.UserDefinedOperator || ms0.MethodKind == MethodKind.Conversion || ms0.MethodKind == MethodKind.BuiltinOperator
                    || ms0.MethodKind == MethodKind.DelegateInvoke || ms0.MethodKind == MethodKind.Destructor) return null;
            }
            var type = sym as INamedTypeSymbol ?? sym.ContainingType;
            if (type == null) return null;
            type = type.OriginalDefinition;
            string tkey = TypeKey(type);
            string id = sym is INamedTypeSymbol ? tkey : tkey + "." + sym.Name;
            if (allow.Contains(id)) return null;
            var st = idx.Find(tkey);
            if (st == null)
                return (true, "type '" + tkey + "' is in the old reference assemblies but is not declared in the Unity 6000.3 source (removed or renamed?)");
            if (!st.Public && !(sym is INamedTypeSymbol nts0 && nts0.Name.EndsWith("__Patch")))
                return (true, "type '" + tkey + "' is not public in the Unity 6000.3 source (the NuGet reference modules are publicized builds)");
            if (sym is INamedTypeSymbol)
            {
                if (st.ObsoleteError) return (true, "type '" + tkey + "' is [Obsolete(error)] in Unity 6000.3: " + st.ObsoleteMessage);
                if (st.Obsolete) return (false, "type '" + tkey + "' is obsolete in Unity 6000.3: " + st.ObsoleteMessage);
                return null;
            }
            if (type.TypeKind == TypeKind.Delegate) return null;
            string name = sym.Name;
            int? paramCount = null; string[] ptypes = null;
            if (sym is IMethodSymbol ms)
            {
                if (ms.MethodKind == MethodKind.Constructor)
                {
                    name = ".ctor";
                    if (ms.Parameters.Length == 0 && (type.IsValueType || !st.AnyCtor)) return null;   // implicit default ctor
                }
                else if (ms.MethodKind == MethodKind.StaticConstructor) return null;
                paramCount = ms.Parameters.Length;
                ptypes = ms.Parameters.Select(p => SourceIndex.Simplify(p.Type.ToDisplayString(ParamFmt))).ToArray();
            }
            else if (sym is IPropertySymbol ps && ps.IsIndexer)
            {
                name = "this[]"; paramCount = ps.Parameters.Length;
            }
            var found = idx.FindMember(st, name);
            if (found == null)
                return (true, "'" + id + "' is not declared in the Unity 6000.3 source (removed or renamed since the 2021 reference assemblies?)");
            var cands = found;
            if (paramCount != null)
            {
                cands = found.Where(m => m.ParamTypes != null && m.ParamTypes.Length == paramCount.Value).ToList();
                if (cands.Count == 0)
                    return (true, "'" + id + "' has no overload with " + paramCount + " parameter(s) in the Unity 6000.3 source (found: " +
                        string.Join(" | ", found.Select(m => "(" + string.Join(", ", m.ParamTypes ?? new string[0]) + ")").Distinct().Take(6)) + ")");
                if (ptypes != null)
                {
                    var exact = cands.Where(m => Same(m.ParamTypes, ptypes)).ToList();
                    if (exact.Count > 0) cands = exact;
                }
            }
            if (cands.All(m => !m.Public))
                return (true, "'" + id + "' is not public in the Unity 6000.3 source (the NuGet reference modules are publicized builds)");
            if (cands.All(m => m.ObsoleteError)) return (true, "'" + id + "' is [Obsolete(error)] in Unity 6000.3: " + cands[0].ObsoleteMessage);
            if (cands.All(m => m.Obsolete)) return (false, "'" + id + "' is obsolete in Unity 6000.3: " + cands[0].ObsoleteMessage);
            return null;
        }

        static bool Same(string[] a, string[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                string x = a[i].Replace("ref", "").Replace("out", "").Replace("in", "").Replace("params", "");
                string y = b[i].Replace("ref", "").Replace("out", "").Replace("in", "").Replace("params", "");
                if (x != y) return false;
            }
            return true;
        }

        /// <summary>Checks every engine/editor symbol referenced from the trees of a compilation.</summary>
        public List<Diag> CheckUsages(CSharpCompilation comp)
        {
            var seen = new Dictionary<ISymbol, Location>(SymbolEqualityComparer.Default);
            foreach (var tree in comp.SyntaxTrees)
            {
                var model = comp.GetSemanticModel(tree);
                foreach (var node in tree.GetRoot().DescendantNodes())
                {
                    ISymbol s = null;
                    if (node is SimpleNameSyntax || node is BaseObjectCreationExpressionSyntax || node is ElementAccessExpressionSyntax
                        || node is ConstructorInitializerSyntax || node is AttributeSyntax || node is PredefinedTypeSyntax)
                        s = model.GetSymbolInfo(node).Symbol;
                    if (s == null) continue;
                    if (s is ILocalSymbol || s is IParameterSymbol || s is INamespaceSymbol || s is ITypeParameterSymbol || s is IRangeVariableSymbol || s is ILabelSymbol) continue;
                    var od = s.OriginalDefinition;
                    if (!IsEngineAssembly(od.ContainingAssembly)) continue;
                    if (!seen.ContainsKey(od)) seen[od] = node.GetLocation();
                    if (od.ContainingType != null && !seen.ContainsKey(od.ContainingType.OriginalDefinition)) seen[od.ContainingType.OriginalDefinition] = node.GetLocation();
                }
            }
            var res = new List<Diag>();
            foreach (var kv in seen)
            {
                var r = Check(kv.Key);
                if (r == null) continue;
                var ls = kv.Value.GetLineSpan();
                res.Add(new Diag { File = ls.Path, Line = ls.StartLinePosition.Line + 1, Col = ls.StartLinePosition.Character + 1, Error = r.Value.error, Id = r.Value.error ? "UCC1001" : "UCC1002", Message = r.Value.msg });
            }
            return res.OrderBy(d => d.File, StringComparer.Ordinal).ThenBy(d => d.Line).ToList();
        }

        /// <summary>Verifies every public declaration of a shim assembly against the index.</summary>
        public List<Diag> CheckShimDeclarations(CSharpCompilation shim)
        {
            var res = new List<Diag>();
            void Visit(INamespaceOrTypeSymbol n)
            {
                foreach (var m in n.GetMembers())
                {
                    if (m is INamespaceSymbol ns) { Visit(ns); continue; }
                    if (m.IsImplicitlyDeclared) continue;
                    bool patchType = m is INamedTypeSymbol pt && pt.Name.EndsWith("__Patch");
                    bool visible = m.DeclaredAccessibility == Accessibility.Public || m.DeclaredAccessibility == Accessibility.Protected || m.DeclaredAccessibility == Accessibility.ProtectedOrInternal;
                    if (!visible && !patchType) continue;
                    if (m is IMethodSymbol mm && (mm.AssociatedSymbol != null)) continue;
                    if (m is IFieldSymbol ff && ff.AssociatedSymbol != null) continue;
                    var r = Check(m);
                    if (r != null && (r.Value.error || !IsObsoleteDeclared(m)))
                    {
                        var loc = m.Locations.FirstOrDefault(l => l.IsInSource);
                        var d = new Diag { Error = r.Value.error, Id = "UCC2001", Message = "shim declaration not confirmed by the 6000.3 source: " + r.Value.msg };
                        if (loc != null) { var ls = loc.GetLineSpan(); d.File = ls.Path; d.Line = ls.StartLinePosition.Line + 1; d.Col = ls.StartLinePosition.Character + 1; }
                        res.Add(d);
                    }
                    if (m is INamedTypeSymbol t) Visit(t);
                }
            }
            Visit(shim.Assembly.GlobalNamespace);
            return res;
        }

        static bool IsObsoleteDeclared(ISymbol s) => s.GetAttributes().Any(a => a.AttributeClass?.Name == "ObsoleteAttribute");
    }
}
