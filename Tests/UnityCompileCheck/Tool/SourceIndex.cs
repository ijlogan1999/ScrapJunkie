using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Ucc
{
    class SrcMember
    {
        public string Kind;            // method ctor property field event indexer
        public string[] ParamTypes;    // simplified type names
        public bool Obsolete, ObsoleteError; public string ObsoleteMessage;
        public bool Public;
        public string File; public int Line;
    }

    class SrcType
    {
        public string FullName;
        public List<string> Bases = new List<string>();
        public Dictionary<string, List<SrcMember>> Members = new Dictionary<string, List<SrcMember>>();
        public bool Obsolete, ObsoleteError; public string ObsoleteMessage;
        public string File;
        public bool AnyCtor;
        public bool Public;      // declared public/protected in at least one part
    }

    /// <summary>
    /// Syntax-only index of the declarations in a Unity source tree (UnityCsReference at the target version).
    /// Preprocessor conditionals are stripped first so that every #if branch is indexed: the index answers
    /// "is this API declared anywhere in the real 6000.3 source", it is never compiled.
    /// </summary>
    class SourceIndex
    {
        public Dictionary<string, SrcType> Types = new Dictionary<string, SrcType>();
        public Dictionary<string, List<SrcType>> BySimpleName = new Dictionary<string, List<SrcType>>();
        public int FileCount;

        public static SourceIndex Build(IEnumerable<string> dirs)
        {
            var idx = new SourceIndex();
            var files = dirs.Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories)).ToList();
            idx.FileCount = files.Count;
            var po = new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.None);
            var bag = new ConcurrentBag<List<SrcType>>();
            System.Threading.Tasks.Parallel.ForEach(files, f =>
            {
                string text = StripConditionals(File.ReadAllText(f));
                var tree = CSharpSyntaxTree.ParseText(text, po, f);
                var list = new List<SrcType>();
                Walk(tree.GetRoot(), "", list, f);
                bag.Add(list);
            });
            foreach (var list in bag)
                foreach (var t in list)
                {
                    if (!idx.Types.TryGetValue(t.FullName, out var ex)) { idx.Types[t.FullName] = t; continue; }
                    ex.Bases.AddRange(t.Bases);
                    ex.Public |= t.Public;
                    ex.Obsolete |= t.Obsolete; ex.ObsoleteError |= t.ObsoleteError; ex.AnyCtor |= t.AnyCtor;
                    if (ex.ObsoleteMessage == null) ex.ObsoleteMessage = t.ObsoleteMessage;
                    foreach (var kv in t.Members)
                    {
                        if (!ex.Members.TryGetValue(kv.Key, out var ml)) ex.Members[kv.Key] = ml = new List<SrcMember>();
                        ml.AddRange(kv.Value);
                    }
                }
            foreach (var t in idx.Types.Values)
            {
                string simple = t.FullName.Substring(t.FullName.LastIndexOf('.') + 1);
                if (!idx.BySimpleName.TryGetValue(simple, out var l)) idx.BySimpleName[simple] = l = new List<SrcType>();
                l.Add(t);
            }
            return idx;
        }

        static string StripConditionals(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (var line in text.Split('\n'))
            {
                string t = line.TrimStart();
                if (t.StartsWith("#if") || t.StartsWith("#elif") || t.StartsWith("#else") || t.StartsWith("#endif") || t.StartsWith("#error") || t.StartsWith("#define") || t.StartsWith("#undef") || t.StartsWith("#pragma") || t.StartsWith("#nullable"))
                    sb.Append('\n');
                else sb.Append(line).Append('\n');
            }
            return sb.ToString();
        }

        static void Walk(SyntaxNode node, string prefix, List<SrcType> outp, string file)
        {
            foreach (var child in node.ChildNodes())
            {
                switch (child)
                {
                    case BaseNamespaceDeclarationSyntax ns:
                        Walk(ns, prefix + ns.Name.ToString().Replace(" ", "") + ".", outp, file);
                        break;
                    case BaseTypeDeclarationSyntax td:
                        {
                            int arity = td is TypeDeclarationSyntax tds && tds.TypeParameterList != null ? tds.TypeParameterList.Parameters.Count : 0;
                            var t = new SrcType { FullName = prefix + td.Identifier.Text + (arity > 0 ? "`" + arity : ""), File = file };
                            t.Public = IsPublic(td.Modifiers, td.Parent is InterfaceDeclarationSyntax);
                            ReadObsolete(td.AttributeLists, out t.Obsolete, out t.ObsoleteError, out t.ObsoleteMessage);
                            if (td.BaseList != null) foreach (var b in td.BaseList.Types) t.Bases.Add(Simplify(b.Type.ToString()));
                            bool iface = td is InterfaceDeclarationSyntax;
                            if (td is EnumDeclarationSyntax ed)
                                foreach (var em in ed.Members) Add(t, em.Identifier.Text, "field", null, em.AttributeLists, true, em, file);
                            if (td is TypeDeclarationSyntax tdecl)
                            {
                                if (td is RecordDeclarationSyntax rec && rec.ParameterList != null) t.AnyCtor = true;
                                foreach (var m in tdecl.Members) AddMember(t, m, iface, file);
                                Walk(td, t.FullName + ".", outp, file);
                            }
                            outp.Add(t);
                            break;
                        }
                    case DelegateDeclarationSyntax dd:
                        {
                            int arity = dd.TypeParameterList != null ? dd.TypeParameterList.Parameters.Count : 0;
                            var t = new SrcType { FullName = prefix + dd.Identifier.Text + (arity > 0 ? "`" + arity : ""), File = file };
                            t.Public = IsPublic(dd.Modifiers, dd.Parent is InterfaceDeclarationSyntax);
                            ReadObsolete(dd.AttributeLists, out t.Obsolete, out t.ObsoleteError, out t.ObsoleteMessage);
                            t.Bases.Add("Delegate");
                            outp.Add(t);
                            break;
                        }
                }
            }
        }

        static bool IsPublic(SyntaxTokenList mods, bool iface) =>
            iface || mods.Any(m => m.IsKind(SyntaxKind.PublicKeyword) || m.IsKind(SyntaxKind.ProtectedKeyword));

        static void AddMember(SrcType t, MemberDeclarationSyntax m, bool iface, string file)
        {
            switch (m)
            {
                case MethodDeclarationSyntax md:
                    Add(t, md.Identifier.Text, "method", md.ParameterList.Parameters, md.AttributeLists, IsPublic(md.Modifiers, iface) || md.ExplicitInterfaceSpecifier != null, md, file);
                    break;
                case ConstructorDeclarationSyntax cd:
                    if (!cd.Modifiers.Any(x => x.IsKind(SyntaxKind.StaticKeyword)))
                    {
                        t.AnyCtor = true;
                        Add(t, ".ctor", "ctor", cd.ParameterList.Parameters, cd.AttributeLists, IsPublic(cd.Modifiers, iface), cd, file);
                    }
                    break;
                case PropertyDeclarationSyntax pd:
                    Add(t, pd.Identifier.Text, "property", null, pd.AttributeLists, IsPublic(pd.Modifiers, iface) || pd.ExplicitInterfaceSpecifier != null, pd, file);
                    break;
                case IndexerDeclarationSyntax id:
                    Add(t, "this[]", "indexer", id.ParameterList.Parameters, id.AttributeLists, IsPublic(id.Modifiers, iface), id, file);
                    break;
                case FieldDeclarationSyntax fd:
                    foreach (var v in fd.Declaration.Variables) Add(t, v.Identifier.Text, "field", null, fd.AttributeLists, IsPublic(fd.Modifiers, iface), fd, file);
                    break;
                case EventFieldDeclarationSyntax ef:
                    foreach (var v in ef.Declaration.Variables) Add(t, v.Identifier.Text, "event", null, ef.AttributeLists, IsPublic(ef.Modifiers, iface), ef, file);
                    break;
                case EventDeclarationSyntax ev:
                    Add(t, ev.Identifier.Text, "event", null, ev.AttributeLists, IsPublic(ev.Modifiers, iface), ev, file);
                    break;
            }
        }

        static void Add(SrcType t, string name, string kind, SeparatedSyntaxList<ParameterSyntax>? ps, SyntaxList<AttributeListSyntax> attrs, bool pub, SyntaxNode node, string file)
        {
            var sm = new SrcMember { Kind = kind, Public = pub, File = file, Line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1 };
            if (ps != null) sm.ParamTypes = ps.Value.Select(p => p.Type != null ? Simplify(p.Type.ToString()) : "?").ToArray();
            ReadObsolete(attrs, out sm.Obsolete, out sm.ObsoleteError, out sm.ObsoleteMessage);
            if (!t.Members.TryGetValue(name, out var l)) t.Members[name] = l = new List<SrcMember>();
            l.Add(sm);
        }

        static void ReadObsolete(SyntaxList<AttributeListSyntax> lists, out bool obsolete, out bool error, out string msg)
        {
            obsolete = false; error = false; msg = null;
            foreach (var al in lists)
                foreach (var a in al.Attributes)
                {
                    string n = a.Name.ToString();
                    if (n.EndsWith("Attribute")) n = n.Substring(0, n.Length - 9);
                    n = n.Substring(n.LastIndexOf('.') + 1);
                    if (n != "Obsolete") continue;
                    obsolete = true;
                    var args = a.ArgumentList?.Arguments;
                    if (args != null && args.Value.Count > 0) msg = args.Value[0].Expression.ToString().Trim('@', '"');
                    if (args != null)
                        foreach (var arg in args.Value.Skip(1))
                            if (arg.Expression.IsKind(SyntaxKind.TrueLiteralExpression)) error = true;
                }
        }

        /// <summary>Type name reduced to something comparable across source and metadata: no namespaces, no whitespace, keyword aliases.</summary>
        public static string Simplify(string type)
        {
            var sb = new StringBuilder();
            var token = new StringBuilder();
            void Flush()
            {
                if (token.Length == 0) return;
                string tk = token.ToString();
                int dot = tk.LastIndexOf('.');
                if (dot >= 0) tk = tk.Substring(dot + 1);
                int col = tk.LastIndexOf("::");
                if (col >= 0) tk = tk.Substring(col + 2);
                switch (tk)
                {
                    case "Single": tk = "float"; break; case "Int32": tk = "int"; break; case "Boolean": tk = "bool"; break;
                    case "String": tk = "string"; break; case "Object": tk = "object"; break; case "Double": tk = "double"; break;
                    case "Int64": tk = "long"; break; case "UInt32": tk = "uint"; break; case "Byte": tk = "byte"; break;
                    case "UInt64": tk = "ulong"; break; case "Int16": tk = "short"; break; case "UInt16": tk = "ushort"; break;
                    case "Char": tk = "char"; break; case "SByte": tk = "sbyte"; break; case "Void": tk = "void"; break;
                }
                sb.Append(tk);
                token.Clear();
            }
            foreach (char c in type)
            {
                if (char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == ':') token.Append(c);
                else { Flush(); if (!char.IsWhiteSpace(c)) sb.Append(c); }
            }
            Flush();
            return sb.ToString();
        }

        public SrcType Find(string fullName) => Types.TryGetValue(fullName, out var t) ? t : null;

        /// <summary>Finds a member by name in the type or (by simple base name) in any of its bases.</summary>
        public List<SrcMember> FindMember(SrcType t, string name, HashSet<string> seen = null)
        {
            seen = seen ?? new HashSet<string>();
            if (t == null || !seen.Add(t.FullName)) return null;
            if (t.Members.TryGetValue(name, out var l)) return l;
            foreach (var b in t.Bases)
            {
                string simple = b; int lt = simple.IndexOf('<');
                int arity = 0;
                if (lt >= 0) { arity = simple.Count(c => c == ',' ) + 1; simple = simple.Substring(0, lt); }
                string key = simple + (arity > 0 ? "`" + arity : "");
                if (!BySimpleName.TryGetValue(key, out var cands)) continue;
                foreach (var c in cands)
                {
                    var r = FindMember(c, name, seen);
                    if (r != null) return r;
                }
            }
            return null;
        }
    }
}
