using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// What the scripts of a project's [ClientOnly] classes are made from: the classes, and the compilation, of which their code may
    /// use anything. Translating takes a while, so an edit no script can depend on keeps them: one inside a method, in a file that
    /// nothing the browser runs can reach (see <see cref="Comparer"/>).
    /// </summary>
    internal sealed class ClientInput
    {
        public ClientInput(ImmutableArray<SyntaxNode> classes, Compilation compilation, bool whole = false) => (Classes, Compilation, Whole) = (classes, compilation, whole);

        public ImmutableArray<SyntaxNode> Classes { get; }

        public Compilation Compilation { get; }

        /// <summary>Scripts of other projects' classes are made too: what this one references matters even when it has none.</summary>
        public bool Whole { get; }

        /// <summary>Two inputs give the same scripts when they differ only inside methods of files out of the browser's reach.</summary>
        public sealed class Comparer : IEqualityComparer<ClientInput>
        {
            public static readonly Comparer Instance = new();

            public int GetHashCode(ClientInput obj) => obj.Classes.Length;

            public bool Equals(ClientInput? x, ClientInput? y)
            {
                if (ReferenceEquals(x, y)) return true;
                if (x is null || y is null || !x.Classes.SequenceEqual(y.Classes)) return false;
                if (x.Classes.IsEmpty) return !x.Whole || x.Compilation.References.Count() == y.Compilation.References.Count() && x.Compilation.References.Zip(y.Compilation.References, ReferenceEquals).All(same => same);
                var (a, b) = (x.Compilation, y.Compilation);
                if (ReferenceEquals(a, b)) return true;
                if (a.AssemblyName != b.AssemblyName || !a.Options.Equals(b.Options) || a.References.Count() != b.References.Count() || !a.References.Zip(b.References, ReferenceEquals).All(same => same)
                    || a.SyntaxTrees.Count() != b.SyntaxTrees.Count()) return false;
                Reach? reach = null;
                foreach (var (was, now) in a.SyntaxTrees.Zip(b.SyntaxTrees, (p, q) => (p, q)))
                {
                    if (ReferenceEquals(was, now)) continue;
                    if (was.FilePath != now.FilePath || !was.Options.Equals(now.Options)) return false;
                    reach ??= Reaches.GetValue(a, _ => new Reach(x));
                    if (reach.All || reach.Trees.Contains(was) || FileNames.Of(now).Renames || FileNames.Of(now).All.Overlaps(reach.Options) || !Alike(was.GetRoot(), now.GetRoot())
                        // (An object says which type it is where any code asks for it.)
                        || !JsTranslator.TestsIn(was).SetEquals(JsTranslator.TestsIn(now))) return false;
                }
                return true;
            }

            // Whether two files declare the same, whatever is in their methods. (With a directive, #if or #nullable, it isn't asked.)
            private static bool Alike(SyntaxNode a, SyntaxNode b)
            {
                if (a.ContainsDirectives || b.ContainsDirectives) return a.IsEquivalentTo(b);
                if (a.RawKind != b.RawKind) return false;
                if (a is not (CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)) return SyntaxFactory.AreEquivalent(a, b, topLevel: true);
                var (left, right) = (Parts(a), Parts(b));
                return left.Count == right.Count && left.Zip(right, Alike).All(same => same);
            }

            // (Program.cs's statements are a method's.)
            private static List<SyntaxNode> Parts(SyntaxNode node) => node.ChildNodes().Where(n => n is not GlobalStatementSyntax).ToList();
        }

        private static readonly ConditionalWeakTable<Compilation, Reach> Reaches = new();

        // The files whose code a script may come from or depend on, by the names in them alone: a file is one where it declares a type
        // or an extension method that another names, another part of a type another declares, or a type that derives from one another
        // declares or a referenced project has. More than there are, never fewer.
        private sealed class Reach
        {
            public readonly HashSet<SyntaxTree> Trees = new();

            // JsonSerializerOptions kept in fields: any code that changes them does so for the scripts too.
            public readonly HashSet<string> Options = new(StringComparer.Ordinal);

            // A name that matters here is written as another: names tell nothing then, and every edit counts.
            public readonly bool All;

            public Reach(ClientInput input)
            {
                var files = input.Compilation.SyntaxTrees.Select(t => (Tree: t, Names: FileNames.Of(t))).ToList();
                if (All = files.Any(f => f.Names.Renames)) return;
                var elsewhere = new HashSet<string>(input.Compilation.SourceModule.ReferencedAssemblySymbols.Where(JsTranslator.IsAppAssembly).SelectMany(a => TypeNames.GetValue(a, NamesIn)), StringComparer.Ordinal);
                var named = new HashSet<string>(StringComparer.Ordinal);
                var types = new HashSet<string>(StringComparer.Ordinal); // (those declared, whose deriving types count)
                foreach (var c in input.Classes) Add(c.SyntaxTree, FileNames.Of(c.SyntaxTree));
                for (var more = true; more;)
                {
                    more = false;
                    foreach (var (tree, names) in files)
                        if (!Trees.Contains(tree) && (names.Always || names.Declared.Overlaps(named) || names.Declared.Overlaps(elsewhere) || names.Bases.Overlaps(types) || names.Bases.Overlaps(elsewhere))) { Add(tree, names); more = true; }
                }
                foreach (var (tree, names) in files)
                    if (names.All.Overlaps(Options)) Trees.Add(tree);

                void Add(SyntaxTree tree, FileNames names)
                {
                    Trees.Add(tree);
                    named.UnionWith(names.All);
                    named.UnionWith(names.Declared); // (the other parts of a partial type)
                    types.UnionWith(names.Derivable);
                    Options.UnionWith(names.Options);
                }
            }
        }

        // The types of a referenced project, but for its [Remote] interfaces (see Derivable).
        private static readonly ConditionalWeakTable<IAssemblySymbol, HashSet<string>> TypeNames = new();

        private static HashSet<string> NamesIn(IAssemblySymbol assembly)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var next = new Stack<INamespaceOrTypeSymbol>(new[] { assembly.GlobalNamespace });
            while (next.Count > 0)
                foreach (var x in next.Pop().GetMembers().OfType<INamespaceOrTypeSymbol>())
                {
                    next.Push(x);
                    if (x is INamedTypeSymbol t && !(t.TypeKind == TypeKind.Interface && t.GetAttributes().Any(a => a.AttributeClass?.Name == "RemoteAttribute"))) names.Add(t.Name);
                }
            return names;
        }

        // The names in a file. (Read once for each.)
        private sealed class FileNames
        {
            private static readonly ConditionalWeakTable<SyntaxTree, FileNames> Known = new();

            public static FileNames Of(SyntaxTree tree) => Known.GetValue(tree, static t => new FileNames(t.GetRoot()));

            public readonly HashSet<string> All = new(StringComparer.Ordinal);
            public readonly HashSet<string> Declared = new(StringComparer.Ordinal);  // types and extension methods
            public readonly HashSet<string> Derivable = new(StringComparer.Ordinal); // types, but for [Remote] interfaces: what implements one is the server's
            public readonly HashSet<string> Bases = new(StringComparer.Ordinal);     // the names in its types' base lists
            public readonly HashSet<string> Options = new(StringComparer.Ordinal);

            // Whether it counts with nothing naming what it has: a global using, a [RemoteException], an extension method that C# calls
            // by itself (foreach, await, a query), a C# 14 extension block.
            public readonly bool Always;

            // Whether it calls what's looked for here by its name something else: using Json = System.Text.Json.JsonSerializerOptions.
            public readonly bool Renames;

            private static readonly HashSet<string> Unnamed = new(StringComparer.Ordinal)
            {
                "GetEnumerator", "GetAsyncEnumerator", "GetAwaiter", "Deconstruct", "Add", "Dispose", "DisposeAsync",
                "Where", "Select", "SelectMany", "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending", "GroupBy", "Join", "GroupJoin", "Cast",
            };

            private FileNames(SyntaxNode root)
            {
                foreach (var node in root.DescendantNodes())
                    switch (node)
                    {
                        case SimpleNameSyntax name:
                            All.Add(name.Identifier.ValueText);
                            break;
                        case BaseTypeDeclarationSyntax type:
                            Declared.Add(type.Identifier.ValueText);
                            if (!(type is InterfaceDeclarationSyntax && Has(type.AttributeLists, "Remote"))) Derivable.Add(type.Identifier.ValueText);
                            if (type.BaseList is { } bases) Bases.UnionWith(bases.DescendantNodes().OfType<SimpleNameSyntax>().Select(n => n.Identifier.ValueText));
                            Always |= Has(type.AttributeLists, "RemoteException") || type.GetType().Name.StartsWith("Extension", StringComparison.Ordinal);
                            break;
                        case DelegateDeclarationSyntax of:
                            Declared.Add(of.Identifier.ValueText);
                            break;
                        case MethodDeclarationSyntax { ParameterList.Parameters: { Count: > 0 } parameters } method when parameters[0].Modifiers.Any(SyntaxKind.ThisKeyword):
                            Declared.Add(method.Identifier.ValueText);
                            Always |= Unnamed.Contains(method.Identifier.ValueText);
                            break;
                        case UsingDirectiveSyntax u:
                            Always |= u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword);
                            Renames |= u.Alias is not null && u.DescendantNodes().OfType<SimpleNameSyntax>().Any(n => n.Identifier.ValueText is "JsonSerializerOptions" or "RemoteExceptionAttribute" or "RemoteAttribute");
                            break;
                        case BaseFieldDeclarationSyntax { Declaration: var kept } when kept.Type.ToString().Contains("JsonSerializerOptions"):
                            Options.UnionWith(kept.Variables.Select(v => v.Identifier.ValueText));
                            break;
                        case PropertyDeclarationSyntax p when p.Type.ToString().Contains("JsonSerializerOptions"):
                            Options.Add(p.Identifier.ValueText);
                            break;
                    }
            }

            private static bool Has(SyntaxList<AttributeListSyntax> lists, string attribute) => lists.SelectMany(l => l.Attributes)
                .Select(a => a.Name is QualifiedNameSyntax q ? q.Right : a.Name is AliasQualifiedNameSyntax g ? g.Name : a.Name).OfType<SimpleNameSyntax>()
                .Any(n => n.Identifier.ValueText == attribute || n.Identifier.ValueText == attribute + "Attribute");
        }
    }
}
