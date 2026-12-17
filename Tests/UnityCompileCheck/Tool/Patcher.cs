using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Ucc
{
    /// <summary>
    /// Merges hand-written Unity 6 API shims into copies of the (older) NuGet Unity reference assemblies.
    ///
    /// A shim assembly is ordinary C# compiled against the unpatched references. It contains
    ///  * new types (Unity 6 types that the old references lack). They stay in the shim assembly, which is
    ///    passed to later compilations as one more reference;
    ///  * internal classes named <c>Foo__Patch</c> in the namespace of an existing Unity type <c>Foo</c>.
    ///    Their members are copied into <c>Foo</c> inside the copied reference assembly (bodies are
    ///    replaced by "throw null": these are compile-time references only). A member with the same name
    ///    and parameter types as an existing one replaces it (used to change abstract/virtual).
    /// </summary>
    static class Patcher
    {
        const string Suffix = "__Patch";

        static ReaderParameters Reader(IEnumerable<string> dlls)
        {
            var res = new DefaultAssemblyResolver();
            foreach (var d in dlls.Select(Path.GetDirectoryName).Distinct()) res.AddSearchDirectory(d);
            return new ReaderParameters { AssemblyResolver = res, ReadingMode = ReadingMode.Immediate, InMemory = true };
        }

        class Ctx
        {
            public ModuleDefinition Shim, Target;
            public TypeDefinition PatchType, TargetType;
            public Dictionary<string, TypeDefinition> PatchMap;   // patch type full name -> target type
            public MethodDefinition NewMethod;
        }

        public static List<string> Apply(string shimDll, IEnumerable<string> inputDlls, string outDir)
        {
            var log = new List<string>();
            Directory.CreateDirectory(outDir);
            inputDlls = inputDlls.ToList();
            var rp = Reader(inputDlls.Append(shimDll).Concat(Program.NetStandard));
            var shim = ModuleDefinition.ReadModule(shimDll, rp);
            var modules = inputDlls.Select(p => (path: p, mod: ModuleDefinition.ReadModule(p, rp))).ToList();
            var types = new Dictionary<string, TypeDefinition>();
            foreach (var m in modules)
                foreach (var t in m.mod.Types)
                    if (!types.ContainsKey(t.FullName)) types[t.FullName] = t;

            var patchMap = new Dictionary<string, TypeDefinition>();
            var patches = shim.Types.Where(t => t.Name.EndsWith(Suffix)).ToList();
            foreach (var p in patches)
            {
                string target = (string.IsNullOrEmpty(p.Namespace) ? "" : p.Namespace + ".") + p.Name.Substring(0, p.Name.Length - Suffix.Length);
                if (!types.TryGetValue(target, out var tt))
                    throw new Exception("shim patch " + p.FullName + ": target type " + target + " not found in the reference assemblies");
                if (p.HasNestedTypes && p.NestedTypes.Any(n => !n.Name.StartsWith("<")))
                    throw new Exception("shim patch " + p.FullName + ": nested types are not supported, declare them as new top-level types");
                patchMap[p.FullName] = tt;
            }
            var dirty = new HashSet<ModuleDefinition>();
            foreach (var p in patches)
            {
                var tt = patchMap[p.FullName];
                var ctx = new Ctx { Shim = shim, Target = tt.Module, PatchType = p, TargetType = tt, PatchMap = patchMap };
                dirty.Add(tt.Module);
                var methodMap = new Dictionary<MethodDefinition, MethodDefinition>();
                foreach (var m in p.Methods)
                {
                    if (m.IsConstructor && (m.IsStatic || !m.HasParameters)) continue;   // implicit ctor of the patch class
                    methodMap[m] = CopyMethod(ctx, m, log);
                }
                foreach (var f in p.Fields)
                {
                    if (f.Name.StartsWith("<")) continue;   // auto-property backing field
                    var old = tt.Fields.FirstOrDefault(x => x.Name == f.Name);
                    if (old != null) tt.Fields.Remove(old);
                    var nf = new FieldDefinition(f.Name, f.Attributes, Map(ctx, f.FieldType));
                    if (f.HasConstant) nf.Constant = f.Constant;
                    tt.Fields.Add(nf);
                    log.Add(tt.FullName + " :: field " + f.Name);
                }
                foreach (var pr in p.Properties)
                {
                    var old = tt.Properties.FirstOrDefault(x => x.Name == pr.Name && x.Parameters.Count == pr.Parameters.Count);
                    if (old != null) tt.Properties.Remove(old);
                    var np = new PropertyDefinition(pr.Name, pr.Attributes, Map(ctx, pr.PropertyType));
                    if (pr.GetMethod != null) np.GetMethod = methodMap[pr.GetMethod];
                    if (pr.SetMethod != null) np.SetMethod = methodMap[pr.SetMethod];
                    tt.Properties.Add(np);
                }
                foreach (var ev in p.Events)
                {
                    var old = tt.Events.FirstOrDefault(x => x.Name == ev.Name);
                    if (old != null) tt.Events.Remove(old);
                    var ne = new EventDefinition(ev.Name, ev.Attributes, Map(ctx, ev.EventType));
                    if (ev.AddMethod != null) ne.AddMethod = methodMap[ev.AddMethod];
                    if (ev.RemoveMethod != null) ne.RemoveMethod = methodMap[ev.RemoveMethod];
                    tt.Events.Add(ne);
                }
            }
            foreach (var m in modules)
            {
                string dst = Path.Combine(outDir, Path.GetFileName(m.path));
                if (dirty.Contains(m.mod)) m.mod.Write(dst);
                else File.Copy(m.path, dst, true);
            }
            foreach (var m in modules) m.mod.Dispose();
            shim.Dispose();
            return log;
        }

        // ------------------------------------------------------------------------------------------
        // The NuGet "UnityEngine.Modules" package is a PUBLICIZED build (every internal/private/protected
        // member was made public, for modding). Left alone, game code calling engine internals would
        // compile here and fail in Unity. Real accessibility is restored from
        //  1. the monolithic, non-publicized UnityEngine.dll of the Unity3D.SDK package (2021.1), matched
        //     by type and member signature;
        //  2. for types/members that 2021.1 does not have, the 6000.3 source index (non-public there
        //     => internal here).
        // ------------------------------------------------------------------------------------------
        public static List<string> Depublicize(IEnumerable<string> inputDlls, string truthDll, SourceIndex index, string outDir)
        {
            var log = new List<string>();
            Directory.CreateDirectory(outDir);
            inputDlls = inputDlls.ToList();
            var rp = Reader(inputDlls.Concat(Program.NetStandard));
            var truth = ModuleDefinition.ReadModule(truthDll);
            var truthTypes = new Dictionary<string, TypeDefinition>();
            void Collect(TypeDefinition t) { truthTypes[t.FullName] = t; foreach (var n in t.NestedTypes) Collect(n); }
            foreach (var t in truth.Types) Collect(t);
            int fromSdk = 0, fromIndex = 0, unknown = 0;
            foreach (var path in inputDlls)
            {
                var mod = ModuleDefinition.ReadModule(path, rp);
                void Fix(TypeDefinition t)
                {
                    if (t.Name.StartsWith("<")) return;
                    if (truthTypes.TryGetValue(t.FullName, out var tt))
                    {
                        t.Attributes = (t.Attributes & ~TypeAttributes.VisibilityMask) | (tt.Attributes & TypeAttributes.VisibilityMask);
                        var tm = new Dictionary<string, MethodDefinition>();
                        foreach (var m in tt.Methods) tm[MKey(m)] = m;
                        var tf = tt.Fields.ToDictionary(f => f.Name, f => f);
                        foreach (var m in t.Methods)
                        {
                            if (tm.TryGetValue(MKey(m), out var x)) { m.Attributes = (m.Attributes & ~MethodAttributes.MemberAccessMask) | (x.Attributes & MethodAttributes.MemberAccessMask); fromSdk++; }
                            else FixFromIndex(t, m.IsConstructor ? ".ctor" : PropName(m), a => m.Attributes = (m.Attributes & ~MethodAttributes.MemberAccessMask) | a, m.Parameters.Count, m.IsSpecialName && !m.IsConstructor);
                        }
                        foreach (var f in t.Fields)
                        {
                            if (tf.TryGetValue(f.Name, out var x)) { f.Attributes = (f.Attributes & ~FieldAttributes.FieldAccessMask) | (x.Attributes & FieldAttributes.FieldAccessMask); fromSdk++; }
                            else FixFromIndex(t, f.Name, a => f.Attributes = (f.Attributes & ~FieldAttributes.FieldAccessMask) | (FieldAttributes)(ushort)a, -1, false);
                        }
                    }
                    else
                    {
                        var st = index.Find(IndexKey(t));
                        if (st != null && !st.Public)
                        {
                            t.Attributes = (t.Attributes & ~TypeAttributes.VisibilityMask) | (t.IsNested ? TypeAttributes.NestedAssembly : TypeAttributes.NotPublic);
                            fromIndex++;
                        }
                        else if (st == null) unknown++;
                        foreach (var m in t.Methods) FixFromIndex(t, m.IsConstructor ? ".ctor" : PropName(m), a => m.Attributes = (m.Attributes & ~MethodAttributes.MemberAccessMask) | a, m.Parameters.Count, m.IsSpecialName && !m.IsConstructor);
                        foreach (var f in t.Fields) FixFromIndex(t, f.Name, a => f.Attributes = (f.Attributes & ~FieldAttributes.FieldAccessMask) | (FieldAttributes)(ushort)a, -1, false);
                    }
                    foreach (var n in t.NestedTypes) Fix(n);
                }
                void FixFromIndex(TypeDefinition t, string name, Action<MethodAttributes> setAssembly, int paramCount, bool accessor)
                {
                    var st = index.Find(IndexKey(t));
                    if (st == null) { unknown++; return; }
                    if (!st.Members.TryGetValue(name, out var cands)) { unknown++; return; }
                    var c2 = cands;
                    if (paramCount >= 0 && !accessor)
                    {
                        var same = cands.Where(c => c.ParamTypes != null && c.ParamTypes.Length == paramCount).ToList();
                        if (same.Count > 0) c2 = same;
                    }
                    if (c2.All(c => !c.Public)) { setAssembly(MethodAttributes.Assembly); fromIndex++; }
                }
                foreach (var t in mod.Types) Fix(t);
                mod.Write(Path.Combine(outDir, Path.GetFileName(path)));
                mod.Dispose();
            }
            truth.Dispose();
            log.Add("accessibility restored: " + fromSdk + " members from the non-publicized 2021.1 UnityEngine.dll, " + fromIndex + " made internal from the 6000.3 source index, " + unknown + " left as shipped (not found in either)");
            return log;
        }

        static string PropName(MethodDefinition m)
        {
            if (m.IsSpecialName && (m.Name.StartsWith("get_") || m.Name.StartsWith("set_"))) return m.Name == "get_Item" || m.Name == "set_Item" ? "this[]" : m.Name.Substring(4);
            if (m.IsSpecialName && m.Name.StartsWith("add_")) return m.Name.Substring(4);
            if (m.IsSpecialName && m.Name.StartsWith("remove_")) return m.Name.Substring(7);
            return m.Name;
        }

        static string IndexKey(TypeDefinition t)
        {
            string n = t.Name;
            if (t.IsNested) return IndexKey(t.DeclaringType) + "." + n;
            return (string.IsNullOrEmpty(t.Namespace) ? "" : t.Namespace + ".") + n;
        }

        static string MKey(MethodDefinition m) =>
            m.Name + "`" + m.GenericParameters.Count + "(" + string.Join(",", m.Parameters.Select(p => p.ParameterType.FullName)) + "):" + m.ReturnType.FullName;

        static string SigKey(MethodDefinition m) =>
            m.Name + "`" + m.GenericParameters.Count + "(" + string.Join(",", m.Parameters.Select(p => Normalize(p.ParameterType.FullName))) + ")";

        static string Normalize(string typeName) => typeName.Replace(Suffix, "");

        static MethodDefinition CopyMethod(Ctx ctx, MethodDefinition m, List<string> log)
        {
            var tt = ctx.TargetType;
            string key = SigKey(m);
            var old = tt.Methods.FirstOrDefault(x => SigKey(x) == key);
            if (old != null) tt.Methods.Remove(old);
            var nm = new MethodDefinition(m.Name, m.Attributes, ctx.Target.TypeSystem.Void) { ImplAttributes = m.ImplAttributes };
            ctx.NewMethod = nm;
            foreach (var gp in m.GenericParameters)
                nm.GenericParameters.Add(new GenericParameter(gp.Name, nm) { Attributes = gp.Attributes });
            for (int i = 0; i < m.GenericParameters.Count; i++)
                foreach (var c in m.GenericParameters[i].Constraints)
                    nm.GenericParameters[i].Constraints.Add(new GenericParameterConstraint(Map(ctx, c.ConstraintType)));
            nm.ReturnType = Map(ctx, m.ReturnType);
            foreach (var p in m.Parameters)
            {
                var np = new ParameterDefinition(p.Name, p.Attributes, Map(ctx, p.ParameterType));
                if (p.HasConstant) np.Constant = p.Constant;
                foreach (var ca in p.CustomAttributes)
                    if (ca.AttributeType.Name == "ParamArrayAttribute" || ca.AttributeType.Name == "IsReadOnlyAttribute")
                        np.CustomAttributes.Add(new CustomAttribute(MapMethod(ctx, ca.Constructor)));
                nm.Parameters.Add(np);
            }
            foreach (var ca in m.CustomAttributes)
            {
                if (ca.AttributeType.Name == "ObsoleteAttribute" || ca.AttributeType.Name == "ExtensionAttribute")
                {
                    var na = new CustomAttribute(MapMethod(ctx, ca.Constructor));
                    foreach (var a in ca.ConstructorArguments) na.ConstructorArguments.Add(new CustomAttributeArgument(Map(ctx, a.Type), a.Value));
                    nm.CustomAttributes.Add(na);
                }
            }
            if (!m.IsAbstract)
            {
                nm.Body = new MethodBody(nm);
                var il = nm.Body.GetILProcessor();
                il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Throw);
            }
            tt.Methods.Add(nm);
            ctx.NewMethod = null;
            if (!m.IsSpecialName || m.IsConstructor) log.Add(tt.FullName + " :: " + (old != null ? "replaced " : "") + key);
            return nm;
        }

        static MethodReference MapMethod(Ctx ctx, MethodReference m)
        {
            var r = new MethodReference(m.Name, Map(ctx, m.ReturnType), Map(ctx, m.DeclaringType)) { HasThis = m.HasThis, ExplicitThis = m.ExplicitThis, CallingConvention = m.CallingConvention };
            foreach (var p in m.Parameters) r.Parameters.Add(new ParameterDefinition(Map(ctx, p.ParameterType)));
            return r;
        }

        static TypeReference Map(Ctx ctx, TypeReference t)
        {
            switch (t)
            {
                case GenericParameter gp:
                    if (gp.Type == GenericParameterType.Method) return ctx.NewMethod.GenericParameters[gp.Position];
                    return ctx.TargetType.GenericParameters[gp.Position];
                case ByReferenceType br: return new ByReferenceType(Map(ctx, br.ElementType));
                case ArrayType at: return new ArrayType(Map(ctx, at.ElementType), at.Rank);
                case PointerType pt: return new PointerType(Map(ctx, pt.ElementType));
                case RequiredModifierType rm: return new RequiredModifierType(Map(ctx, rm.ModifierType), Map(ctx, rm.ElementType));
                case OptionalModifierType om: return new OptionalModifierType(Map(ctx, om.ModifierType), Map(ctx, om.ElementType));
                case GenericInstanceType gi:
                    var ni = new GenericInstanceType(Map(ctx, gi.ElementType));
                    foreach (var a in gi.GenericArguments) ni.GenericArguments.Add(Map(ctx, a));
                    return ni;
            }
            if (t.IsNested)
            {
                var outer = Map(ctx, t.DeclaringType);
                if (outer is TypeDefinition od)
                {
                    var nd = od.NestedTypes.FirstOrDefault(n => n.Name == t.Name);
                    if (nd == null) throw new Exception("nested type " + t.FullName + " not found in target");
                    return nd;
                }
                return new TypeReference(t.Namespace, t.Name, ctx.Target, null, t.IsValueType) { DeclaringType = outer };
            }
            // primitives
            var ts = ctx.Target.TypeSystem;
            switch (t.MetadataType)
            {
                case MetadataType.Void: return ts.Void;
                case MetadataType.Boolean: return ts.Boolean;
                case MetadataType.Int32: return ts.Int32;
                case MetadataType.Single: return ts.Single;
                case MetadataType.String: return ts.String;
                case MetadataType.Object: return ts.Object;
                case MetadataType.Double: return ts.Double;
                case MetadataType.Int64: return ts.Int64;
                case MetadataType.UInt32: return ts.UInt32;
                case MetadataType.UInt64: return ts.UInt64;
                case MetadataType.Byte: return ts.Byte;
                case MetadataType.Char: return ts.Char;
                case MetadataType.Int16: return ts.Int16;
                case MetadataType.UInt16: return ts.UInt16;
                case MetadataType.SByte: return ts.SByte;
                case MetadataType.IntPtr: return ts.IntPtr;
                case MetadataType.UIntPtr: return ts.UIntPtr;
            }
            if (ctx.PatchMap.TryGetValue(t.FullName, out var mapped))
                return mapped.Module == ctx.Target ? mapped : ctx.Target.ImportReference(mapped);
            string scopeName;
            if (t.Scope is ModuleDefinition) scopeName = ctx.Shim.Assembly.Name.Name;         // a new type defined in the shim
            else scopeName = ((AssemblyNameReference)t.Scope).Name;
            if (scopeName == ctx.Target.Assembly.Name.Name)
            {
                var local = ctx.Target.GetType(t.Namespace, t.Name);
                if (local == null) throw new Exception("type " + t.FullName + " not found in " + scopeName);
                return local;
            }
            var asmRef = ctx.Target.AssemblyReferences.FirstOrDefault(a => a.Name == scopeName);
            if (asmRef == null)
            {
                Version v = t.Scope is AssemblyNameReference anr ? anr.Version : ctx.Shim.Assembly.Name.Version;
                asmRef = new AssemblyNameReference(scopeName, v);
                if (t.Scope is AssemblyNameReference anr2 && anr2.PublicKeyToken != null) asmRef.PublicKeyToken = anr2.PublicKeyToken;
                ctx.Target.AssemblyReferences.Add(asmRef);
            }
            return new TypeReference(t.Namespace, t.Name, ctx.Target, asmRef, t.IsValueType);
        }
    }
}
