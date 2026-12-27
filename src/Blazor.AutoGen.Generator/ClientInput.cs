using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// What the scripts of a project's [ClientOnly] classes are made from: the classes (one of them, or all), and the compilation, of
    /// which their code may use anything. Translating takes a while, so an edit a script can't depend on keeps it: one inside a method,
    /// in a file that what the class runs can't reach (see <see cref="Comparer"/>).
    /// </summary>
    internal sealed class ClientInput
    {
        public ClientInput(ImmutableArray<SyntaxNode> classes, Compilation compilation, bool whole = false) : this(classes, classes, new Files(compilation), whole) { }

        private ClientInput(ImmutableArray<SyntaxNode> classes, ImmutableArray<SyntaxNode> all, Files files, bool whole) => (Classes, All, Of, Whole) = (classes, all, files, whole);

        public ImmutableArray<SyntaxNode> Classes { get; }

        // Every [ClientOnly] class of the project.
        private ImmutableArray<SyntaxNode> All { get; }

        private Files Of { get; }

        public Compilation Compilation => Of.Compilation;

        /// <summary>Scripts of other projects' classes are made too: what this one references matters even when it has none.</summary>
        public bool Whole { get; }

        /// <summary>Whether a referenced project has scripts that may be made again here: then the types the browser's code names matter.</summary>
        public bool Carries { get; set; } = true;

        /// <summary>One for each class.</summary>
        public static IEnumerable<ClientInput> Each(ImmutableArray<SyntaxNode> classes, Compilation compilation)
        {
            var files = new Files(compilation);
            var each = classes.Select(c => new ClientInput(ImmutableArray.Create(c), classes, files, whole: false)).ToList();
            foreach (var one in each) one._others = each;
            return each;
        }

        private IReadOnlyList<ClientInput> _others = Array.Empty<ClientInput>();

        // Whether an earlier one stands for this one.
        private bool _kept;

        // What making the script asked about every [ClientOnly] class: with more than which types they name, all their code counts.
        private JsTranslator.Asks _asked;

        private Tuple<ClientOnlyModel?>? _made;

        /// <summary>The class's script. The first one asked for makes those of the others that changed too, some at a time.</summary>
        public ClientOnlyModel? Read(CancellationToken ct)
        {
            if (_made is null) Together(_others.Where(o => o == this || !o._kept && o._made is null).ToList(), ct);
            return _made!.Item1;
        }

        private void Make(CancellationToken ct)
        {
            JsTranslator.Asked = JsTranslator.Asks.Nothing;
            var type = JsTranslator.ModelIn(Compilation, Classes[0].SyntaxTree).GetDeclaredSymbol(Classes[0], ct) as INamedTypeSymbol;
            var made = Tuple.Create(type is null ? null : ClientOnly.Read(type, Compilation, ct));
            _asked = JsTranslator.Asked;
            _made = made;
        }

        private static void Together(List<ClientInput> work, CancellationToken ct) => Each(work.Count, i => work[i].Make(ct), ct);

        /// <summary>Does some things at a time. (On threads of their own, with room for code that nests as deeply as it may on the compiler's.)</summary>
        internal static void Each(int count, Action<int> work, CancellationToken ct)
        {
            const int Most = 4;
            var next = -1;
            Exception? failed = null;
            var here = Thread.CurrentThread;
            var threads = Enumerable.Range(1, Math.Max(0, Math.Min(count, Most) - 1)).Select(_ => new Thread(Some, 16 * 1024 * 1024) { IsBackground = true, CurrentCulture = here.CurrentCulture, CurrentUICulture = here.CurrentUICulture }).ToList();
            foreach (var t in threads) t.Start();
            Some();
            foreach (var t in threads) t.Join();
            ct.ThrowIfCancellationRequested();
            if (failed is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();

            void Some()
            {
                try
                {
                    for (int i; failed is null && (i = Interlocked.Increment(ref next)) < count;) work(i);
                }
                catch (Exception e) { failed = e; }
            }
        }

        /// <summary>Two inputs give the same scripts when they differ only inside methods of files out of the browser's reach.</summary>
        public sealed class Comparer : IEqualityComparer<ClientInput>
        {
            public static readonly Comparer Instance = new();

            public int GetHashCode(ClientInput obj) => obj.Classes.Length;

            public bool Equals(ClientInput? x, ClientInput? y)
            {
                if (ReferenceEquals(x, y)) return true;
                if (x is null || y is null || !Same(x, y)) return false;
                x._kept = y._kept = true;
                return true;
            }

            private static bool Same(ClientInput x, ClientInput y)
            {
                if (!x.Classes.SequenceEqual(y.Classes)) return false;
                if (x.Classes.IsEmpty) return !x.Whole || x.Of.References.SequenceEqual(y.Of.References, ByReference.Instance) && (!x.Carries || x.Of.InBrowser.SetEquals(y.Of.InBrowser));
                if (y.Of.Since(x.Of) is not { } changed) return false;
                if (changed.Count == 0) return true;
                var reach = x.Reached;
                return !reach.All && changed.All(c => !reach.Trees.Contains(c.Was) && !FileNames.Of(c.Now).Renames && !reach.Options.Overlaps(FileNames.Of(c.Now).All))
                    && (x._asked != JsTranslator.Asks.Types && !x.Whole || x.Of.InBrowser is { } types && types.SetEquals(y.Of.InBrowser!));
            }
        }

        private sealed class ByReference : IEqualityComparer<MetadataReference>
        {
            public static readonly ByReference Instance = new();
            public bool Equals(MetadataReference? x, MetadataReference? y) => ReferenceEquals(x, y);
            public int GetHashCode(MetadataReference obj) => RuntimeHelpers.GetHashCode(obj);
        }

        // A compilation's files, kept for the next one to be compared with; the compilation itself, with all it has found out, isn't.
        private sealed class Files
        {
            private readonly WeakReference<Compilation> _compilation;
            private readonly string? _name;
            private readonly CompilationOptions _options;
            private readonly ConditionalWeakTable<Files, Tuple<List<(SyntaxTree Was, SyntaxTree Now)>?>> _since = new(); // (weak: each would keep the one before it, and its files)
            private Names? _names;
            private HashSet<string>? _inBrowser;

            public Files(Compilation compilation)
            {
                Known = JsTranslator.TypesNamed.Of(compilation);
                _compilation = new WeakReference<Compilation>(compilation);
                (_name, _options) = (compilation.AssemblyName, compilation.Options);
                Trees = compilation.SyntaxTrees.ToImmutableArray();
                References = compilation.References.ToImmutableArray();
            }

            public ImmutableArray<SyntaxTree> Trees { get; }

            public ImmutableArray<MetadataReference> References { get; }

            public Compilation Compilation
            {
                get
                {
                    if (_compilation.TryGetTarget(out var known)) return known;
                    var again = CSharpCompilation.Create(_name, Trees, References, (CSharpCompilationOptions)_options);
                    _compilation.SetTarget(again);
                    Known.Take(again);
                    return again;
                }
            }

            // The types each declaration names, which an edit inside methods elsewhere doesn't change.
            private JsTranslator.TypesNamed Known { get; set; }

            /// <summary>The types the browser's code names.</summary>
            public HashSet<string> InBrowser => _inBrowser ??= JsTranslator.NamedInBrowser(Compilation);

            public Names Named => _names ??= new Names(Compilation, Trees);

            // The files changed since: null when more did than what's in their methods.
            public List<(SyntaxTree Was, SyntaxTree Now)>? Since(Files old)
            {
                lock (_since) return _since.GetValue(old, o => Tuple.Create(Changed(o))).Item1;
            }

            private List<(SyntaxTree, SyntaxTree)>? Changed(Files old)
            {
                if (old._name != _name || !old._options.Equals(_options) || !old.References.SequenceEqual(References, ByReference.Instance) || old.Trees.Length != Trees.Length) return null;
                var changed = new List<(SyntaxTree, SyntaxTree)>();
                foreach (var (was, now) in old.Trees.Zip(Trees, (p, q) => (p, q)))
                {
                    if (ReferenceEquals(was, now)) continue;
                    // (An object says which type it is where any code asks for it.)
                    if (was.FilePath != now.FilePath || !was.Options.Equals(now.Options) || !Alike(was.GetRoot(), now.GetRoot()) || !JsTranslator.TestsIn(was).SetEquals(JsTranslator.TestsIn(now))) return null;
                    changed.Add((was, now));
                }
                Known = old.Known;
                if (_compilation.TryGetTarget(out var here)) Known.Take(here);
                return changed;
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

        // Which files have a name.
        private sealed class Names
        {
            public readonly Dictionary<string, List<SyntaxTree>> Declaring = new(StringComparer.Ordinal), Deriving = new(StringComparer.Ordinal);

            // Those that count whatever a class names: they have to do with a referenced project's types, or nothing need name what they have.
            public readonly List<SyntaxTree> Always = new();

            public readonly bool Renames;

            public Names(Compilation compilation, ImmutableArray<SyntaxTree> trees)
            {
                if (Renames = trees.Any(t => FileNames.Of(t).Renames)) return;
                var elsewhere = new HashSet<string>(compilation.SourceModule.ReferencedAssemblySymbols.Where(JsTranslator.IsAppAssembly).SelectMany(a => TypeNames.GetValue(a, NamesIn)), StringComparer.Ordinal);
                foreach (var tree in trees)
                {
                    var names = FileNames.Of(tree);
                    if (names.Always || names.Declared.Any(elsewhere.Contains) || names.Bases.Any(elsewhere.Contains)) Always.Add(tree);
                    foreach (var n in names.Declared) Of(Declaring, n).Add(tree);
                    foreach (var n in names.Bases) Of(Deriving, n).Add(tree);
                }

                static List<SyntaxTree> Of(Dictionary<string, List<SyntaxTree>> all, string name) => all.TryGetValue(name, out var found) ? found : all[name] = new List<SyntaxTree>();
            }
        }

        private Reach? _reach;

        private Reach Reached => _reach is { } known && known.Asked == _asked ? known : _reach = new Reach(Of, _asked > JsTranslator.Asks.Types ? All : Classes, _asked);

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

            public readonly JsTranslator.Asks Asked;

            public Reach(Files files, ImmutableArray<SyntaxNode> classes, JsTranslator.Asks asked)
            {
                Asked = asked;
                var has = files.Named;
                if (All = has.Renames) return;
                var named = new HashSet<string>(StringComparer.Ordinal);
                var types = new HashSet<string>(StringComparer.Ordinal); // (those declared, whose deriving types count)
                var next = new Stack<SyntaxTree>(classes.Select(c => c.SyntaxTree).Concat(has.Always));
                while (next.Count > 0)
                {
                    var tree = next.Pop();
                    if (!Trees.Add(tree)) continue;
                    var names = FileNames.Of(tree);
                    foreach (var n in names.All.Concat(names.Declared)) // (declared: the other parts of a partial type)
                        if (named.Add(n) && has.Declaring.TryGetValue(n, out var declaring)) foreach (var t in declaring) next.Push(t);
                    foreach (var n in names.Derivable)
                        if (types.Add(n) && has.Deriving.TryGetValue(n, out var deriving)) foreach (var t in deriving) next.Push(t);
                    Options.UnionWith(names.Options);
                }
                if (Options.Count == 0) return;
                foreach (var tree in files.Trees)
                    if (Options.Overlaps(FileNames.Of(tree).All)) Trees.Add(tree);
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
