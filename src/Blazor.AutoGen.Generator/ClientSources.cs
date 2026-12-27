using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    /// <summary>One type a project declares, as code for the projects that reference it: its name, and itself in its namespaces with their usings.</summary>
    /// <param name="HasCode">Not an interface that only says what others do: a project of those records nothing.</param>
    internal sealed record ClientSourceModel(string Type, string Code, bool HasCode = true);

    /// <summary>The code of some of a project's types: a file of its own, so an edit writes one of them again.</summary>
    internal sealed record ClientSourceGroup(int Number, EquatableArray<ClientSourceModel> Types);

    /// <summary>
    /// The code of a project's data types, for [ClientOnly] methods of the projects that reference it: compiled code keeps
    /// none a script could be made from. The project that uses a type's methods, operators or static fields translates them as
    /// if the types were its own, in a compilation where they are (see With). Without comments; nothing of it is run or compiled there.
    /// </summary>
    internal static class ClientSources
    {
        internal const string TypeName = "ClientSources";
        internal const string PathPrefix = "<Blazor.AutoGen>/";

        // Not data: what derives from these is a page, a table's context, an endpoint.
        private static readonly string[] Frameworks = { "ComponentBase", "LayoutComponentBase", "OwningComponentBase", "DbContext", "Controller", "ControllerBase", "Hub", "Attribute", "BackgroundService", "PageModel", "JsonSerializerContext", "Migration" };

        /// <summary>Whether a node is a type to record: declared in a namespace or a file, with code data types may use.</summary>
        public static bool IsRecorded(SyntaxNode node)
        {
            if (node is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax) || node.Parent is not (BaseNamespaceDeclarationSyntax or CompilationUnitSyntax)) return false;
            var modifiers = ((MemberDeclarationSyntax)node).Modifiers;
            if (modifiers.Any(m => m.Text == "file")) return false;
            if (node is not TypeDeclarationSyntax type) return true;
            var bases = type.BaseList?.Types.Select(b => Last(b.Type)) ?? Enumerable.Empty<string>();
            if (bases.Any(b => Frameworks.Contains(b) || b.EndsWith("DbContext", StringComparison.Ordinal))) return false;
            // (Of a static class, what sets the app up is left out: see Read.)
            if (!IsStatic(type) || Has(type, "ClientOnly") || Has(type, "BrowserType")) return type.Identifier.ValueText != "Program";
            // (What's left of a class that sets the app up is for that.)
            return type.Members.All(IsUsable) ? type.Members.Count > 0 : type.Members.Any(m => m is MethodDeclarationSyntax && IsUsable(m));
        }

        private static bool IsStatic(TypeDeclarationSyntax type) => type.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword));

        // What sets up a server or an app: no script calls it.
        private static readonly string[] Hosts = { "IServiceCollection", "WebApplication", "WebApplicationBuilder", "IApplicationBuilder", "IEndpointRouteBuilder", "RouteGroupBuilder", "IHost", "IHostBuilder", "IHostApplicationBuilder", "WebAssemblyHostBuilder", "MauiAppBuilder", "ModelBuilder", "HttpContext" };
        private static bool IsUsable(MemberDeclarationSyntax m) => m is not MethodDeclarationSyntax method
            || method.Identifier.ValueText != "Main" && !method.ParameterList.Parameters.Any(p => p.Type is { } t && Hosts.Contains(Last(t is NullableTypeSyntax n ? n.ElementType : t)));

        private static bool Has(TypeDeclarationSyntax type, string attribute) =>
            type.AttributeLists.SelectMany(a => a.Attributes).Any(a => Last(a.Name) is var name && (name == attribute || name == attribute + "Attribute"));

        private static string Last(TypeSyntax name) => name switch
        {
            QualifiedNameSyntax q => Last(q.Right),
            AliasQualifiedNameSyntax a => Last(a.Name),
            SimpleNameSyntax s => s.Identifier.ValueText,
            _ => "",
        };

        // By the tree: it depends on nothing else, and the pipeline asks for every type again at each edit of any file.
        private static readonly ConditionalWeakTable<SyntaxTree, System.Collections.Concurrent.ConcurrentDictionary<int, ClientSourceModel>> Reads = new();

        public static ClientSourceModel Read(SyntaxNode node, CancellationToken ct) =>
            Reads.GetValue(node.SyntaxTree, static _ => new()).GetOrAdd(node.SpanStart, _ => ReadCode(node, ct));

        private static ClientSourceModel ReadCode(SyntaxNode node, CancellationToken ct)
        {
            var name = node switch { TypeDeclarationSyntax t => t.Identifier.ValueText + (t.Arity > 0 ? "`" + t.Arity : ""), BaseTypeDeclarationSyntax e => e.Identifier.ValueText, _ => ((DelegateDeclarationSyntax)node).Identifier.ValueText };
            var code = Text(node is ClassDeclarationSyntax c && IsStatic(c) && !Has(c, "ClientOnly") && !Has(c, "BrowserType")
                ? c.WithMembers(SyntaxFactory.List(c.Members.Where(IsUsable))) : node);
            // (Each namespace with the usings in it, where they are: what they name depends on it.)
            for (var p = node.Parent; p is not null; p = p.Parent)
            {
                ct.ThrowIfCancellationRequested();
                var (externs, usings) = p switch { BaseNamespaceDeclarationSyntax n => (n.Externs, n.Usings), CompilationUnitSyntax u => (u.Externs, u.Usings), _ => (default, default) };
                code = string.Concat(externs.Select(Text)) + string.Concat(usings.Where(u => !u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)).Select(Text)) + code;
                if (p is not BaseNamespaceDeclarationSyntax ns) continue;
                code = "namespace " + ns.Name + "\n{\n" + code + "}\n";
                name = ns.Name + "." + name;
            }
            return new ClientSourceModel(name, code, node is not InterfaceDeclarationSyntax i || i.Members.Any(m => !m.IsKind(SyntaxKind.MethodDeclaration) || m is MethodDeclarationSyntax { Body: not null } or MethodDeclarationSyntax { ExpressionBody: not null }));
        }

        /// <summary>A global using, for the types of every file.</summary>
        public static string GlobalUsing(UsingDirectiveSyntax u) => Text(u.WithGlobalKeyword(default));

        // Code without its comments, directives and disabled parts; its strings as they are.
        private static string Text(SyntaxNode node)
        {
            var sb = new StringBuilder();
            foreach (var token in node.DescendantTokens())
            {
                Trivia(token.LeadingTrivia, token);
                // (A name 'field' that isn't C# 14's keyword, which it would be in a property where a newer C# reads it.)
                sb.Append(token.IsKind(SyntaxKind.IdentifierToken) && token.Text == "field" ? "@field" : token.Text);
                Trivia(token.TrailingTrivia, token);
            }
            return sb.Append('\n').ToString();

            void Trivia(SyntaxTriviaList list, SyntaxToken of)
            {
                if (list.Count == 0) return;
                for (var p = of.Parent; p is not null and not StatementSyntax and not MemberDeclarationSyntax; p = p.Parent)
                    if (p is InterpolatedStringExpressionSyntax) { sb.Append(list.ToFullString()); return; }
                var line = false;
                foreach (var t in list) line |= t.IsKind(SyntaxKind.EndOfLineTrivia) || t.IsDirective || t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || t.IsKind(SyntaxKind.DisabledTextTrivia);
                var last = sb.Length == 0 ? '\n' : sb[sb.Length - 1];
                if (last == '\n' || last == ' ' && !line) return;
                if (last == ' ') sb.Length--;
                sb.Append(line ? '\n' : ' ');
            }
        }

        /// <summary>
        /// The types in groups: one, or for a project with many, some by their names, so an edit's is written again and the others stay.
        /// </summary>
        public static IEnumerable<ClientSourceGroup> Groups(IReadOnlyCollection<ClientSourceModel> types)
        {
            const int Few = 100, Many = 16;
            static int Of(string name) { var hash = 17; foreach (var c in name) hash = unchecked(hash * 31 + c); return (hash & int.MaxValue) % Many; }
            return types.GroupBy(t => types.Count <= Few ? 0 : Of(t.Type)).OrderBy(g => g.Key)
                .Select(g => new ClientSourceGroup(g.Key, new EquatableArray<ClientSourceModel>(g.OrderBy(t => t.Type, StringComparer.Ordinal).ThenBy(t => t.Code, StringComparer.Ordinal))));
        }

        // The rows of the carrier: ("", "nullable checked C#1400", the global usings), and each group ("*", "", its types' code, compressed: as
        // text it would double the DLL).
        public static string EmitGlobals(string globals, bool nullable, bool overflow, int language)
        {
            var sb = new StringBuilder("// <auto-generated/> by Blazor.AutoGen\n");
            ClientOnly.Carrier(sb, TypeName, "the code of this project's data types and static classes, for [ClientOnly] methods", new[] { Row("", (nullable ? "nullable " : "") + (overflow ? "checked " : "") + "C#" + language.ToString(System.Globalization.CultureInfo.InvariantCulture), globals) });
            return sb.ToString();
        }

        public static string EmitGroup(ClientSourceGroup group) =>
            "// <auto-generated/> by Blazor.AutoGen\nnamespace " + ClientOnly.CarrierNamespace + "\n{\n    [" + Row("*", "", Pack(group.Types)) + "]\n    public static partial class " + TypeName + " { }\n}\n";

        private static string Row(string type, string kind, string text) =>
            "global::Blazor.AutoGen.ClientDefaultAttribute(" + string.Join(", ", new[] { type, kind, text }.Select(s => SymbolDisplay.FormatLiteral(s, quote: true))) + ")";

        private static string Pack(IEnumerable<ClientSourceModel> types)
        {
            using var bytes = new MemoryStream();
            using (var writer = new BinaryWriter(new DeflateStream(bytes, CompressionLevel.Optimal, leaveOpen: true), Encoding.UTF8))
                foreach (var t in types) { writer.Write(t.Type); writer.Write(t.Code); }
            return Convert.ToBase64String(bytes.ToArray());
        }

        private static IEnumerable<ClientSourceModel> Unpack(string text)
        {
            var found = new List<ClientSourceModel>();
            using var bytes = new MemoryStream();
            using (var packed = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress)) packed.CopyTo(bytes);
            bytes.Position = 0;
            using var reader = new BinaryReader(bytes, Encoding.UTF8);
            while (bytes.Position < bytes.Length) found.Add(new ClientSourceModel(reader.ReadString(), reader.ReadString()));
            return found;
        }

        private sealed class Merged { public readonly Dictionary<string, List<Compilation>> Compilations = new(StringComparer.Ordinal); }

        // (One for the compilation, whatever number of classes asks; each project's code parsed once while its reference stays.)
        private static readonly ConditionalWeakTable<Compilation, Merged> Compilations = new();
        private static readonly ConditionalWeakTable<MetadataReference, Tuple<ParseOptions?, List<(string Name, string Code, SyntaxTree Tree)>>> Parsed = new();

        /// <summary>
        /// The compilation with the recorded types of the projects it references as its own; none when they recorded none. First
        /// one where those are all it sees of these projects: an extension method would be there twice, and C# take neither.
        /// Then one with what they didn't record too.
        /// </summary>
        /// <param name="framework">The framework's types to add, whose code is in ClientFramework.</param>
        public static IReadOnlyList<Compilation> With(Compilation compilation, IReadOnlyCollection<string> framework, CancellationToken ct)
        {
            var merged = Compilations.GetValue(compilation, _ => new Merged());
            var key = string.Join(",", framework);
            lock (merged)
            {
                if (!merged.Compilations.TryGetValue(key, out var made)) merged.Compilations[key] = made = Merge(compilation, framework, ct);
                return made;
            }
        }

        /// <summary>Lets go of a compilation's merged ones (see JsTranslator.Forget).</summary>
        public static void Forget(Compilation compilation)
        {
            JsTranslator.Forget(compilation);
            Compilations.Remove(compilation);
        }

        private static readonly ConditionalWeakTable<Compilation, Compilation> Originals = new();

        /// <summary>What a compilation with framework types written again was made from; null for another.</summary>
        public static Compilation? Original(Compilation merged) => Originals.TryGetValue(merged, out var original) ? original : null;

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Type, CSharpParseOptions? Options), SyntaxTree> Written = new();

        private static Tuple<ParseOptions?, List<(string Name, string Code, SyntaxTree Tree)>> ParsedOf(MetadataReference reference, IAssemblySymbol assembly, CSharpParseOptions? options, CancellationToken ct)
        {
            if (Parsed.TryGetValue(reference, out var parsed) && Equals(parsed.Item1, options)) return parsed;
            parsed = Tuple.Create((ParseOptions?)options, Parse(assembly, options, ct));
            Parsed.Remove(reference);
            return Parsed.GetValue(reference, _ => parsed);
        }

        /// <summary>Whether a compilation has the code of a type of .NET's, written again.</summary>
        public static bool HasFramework(Compilation compilation, string type) => compilation.SyntaxTrees.Any(t => t.FilePath == PathPrefix + ClientFramework.Project + "/" + type);

        /// <summary>Whether another project recorded the code of a type of its own (not a nested one).</summary>
        public static bool Has(Compilation compilation, IAssemblySymbol assembly, string type, CancellationToken ct) =>
            compilation.GetMetadataReference(assembly) is { } reference && ParsedOf(reference, assembly, compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions, ct).Item2.Any(t => t.Name == type);

        private static List<Compilation> Merge(Compilation compilation, IReadOnlyCollection<string> framework, CancellationToken ct)
        {
            var options = compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions;
            var trees = new List<SyntaxTree>();
            var from = new List<MetadataReference>();
            var known = new Dictionary<string, List<(string Code, SyntaxTree Tree)>>(StringComparer.Ordinal); // (a type's name, and its code: one tree, or a partial one's)
            var notes = new Notes();
            foreach (var reference in compilation.References)
            {
                ct.ThrowIfCancellationRequested();
                if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly) continue;
                var parsed = ParsedOf(reference, assembly, options, ct);
                // A type two projects have, or this one too, internal in each: one compilation holds the first's. A file both compile
                // is the same; where they differ, the code of this project that names it can't be translated here (see Clash).
                var mine = new List<SyntaxTree>();
                var others = new List<string>();
                foreach (var type in parsed.Item2.GroupBy(t => t.Name))
                {
                    var code = type.Select(t => t.Tree.ToString()).ToList();
                    if (compilation.Assembly.GetTypeByMetadataName(type.Key) is { } own)
                    {
                        if (!own.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).Select(n => Read(n, ct).Code).OrderBy(x => x, StringComparer.Ordinal)
                                .SequenceEqual(type.Select(t => t.Code).OrderBy(x => x, StringComparer.Ordinal))) others.Add(type.Key);
                    }
                    else if (!known.TryGetValue(type.Key, out var first)) { known[type.Key] = type.Select(t => (t.Code, t.Tree)).ToList(); mine.AddRange(type.Select(t => t.Tree)); }
                    else if (!first.Select(t => t.Code).SequenceEqual(type.Select(t => t.Code))) others.Add(type.Key);
                    else foreach (var t in first) notes.In(t.Tree).Add(assembly.Name);
                }
                if (others.Count > 0) NoteClashes(notes, mine, others, parsed.Item2.Where(t => others.Contains(t.Name)).Select(t => t.Tree), ct);
                trees.AddRange(mine);
                if (mine.Count > 0) from.Add(reference);
            }
            if (trees.Count == 0 && framework.Count == 0) return new List<Compilation>();
            var merged = compilation.AddSyntaxTrees(trees.Concat(framework.Select(f => Written.GetOrAdd((f, options), static x => CSharpSyntaxTree.ParseText(ClientFramework.Code(x.Type), x.Options, PathPrefix + ClientFramework.Project + "/" + x.Type, Encoding.UTF8)))));
            var made = new List<Compilation> { merged };
            if (from.Count > 0) made.Insert(0, from.Aggregate(merged, (c, r) => c.ReplaceReference(r, r.WithAliases(new[] { "BlazorAutoGenCompiled" }))));
            foreach (var m in made) Noted.Add(m, notes);
            var types = JsTranslator.TypesNamed.Of(compilation);
            for (var i = 0; i < made.Count; i++) types.Take(i + " " + string.Join(",", framework), made[i]);
            if (framework.Count > 0) foreach (var m in made) Originals.Add(m, compilation);
            return made;
        }

        private static List<(string, string, SyntaxTree)> Parse(IAssemblySymbol assembly, CSharpParseOptions? options, CancellationToken ct)
        {
            var found = new List<(string, string, SyntaxTree)>();
            var rows = ClientOnly.Carried(assembly, TypeName).Where(a => a.ConstructorArguments.Length == 3)
                .Select(a => (Type: a.ConstructorArguments[0].Value as string ?? "", Kind: a.ConstructorArguments[1].Value as string ?? "", Text: a.ConstructorArguments[2].Value as string ?? "")).ToList();
            var (_, kind, globals) = rows.FirstOrDefault(r => r.Type.Length == 0);
            var language = kind?.Split(' ').FirstOrDefault(k => k.StartsWith("C#", StringComparison.Ordinal)) is { } said && int.TryParse(said.Substring(2), out var version) ? version : 0;
            var newer = options is not null && language > (int)options.LanguageVersion ? $"'{assembly.Name}' is C# {language / 100}, which reads some code otherwise than this project's C# {(int)options.LanguageVersion / 100}: set <LangVersion>{language / 100}</LangVersion> here too" : null;
            var n = 0;
            foreach (var t in rows.Where(r => r.Type == "*").SelectMany(r => Unpack(r.Text)).OrderBy(t => t.Type, StringComparer.Ordinal).ThenBy(t => t.Code, StringComparer.Ordinal))
            {
                var tree = CSharpSyntaxTree.ParseText((kind?.Contains("nullable") == true ? "#nullable enable\n" : "") + globals + t.Code, options, PathPrefix + assembly.Name + "/" + t.Type + "/" + n++, Encoding.UTF8, ct);
                if (kind?.Contains("checked") == true) Checked.Add(tree, tree);
                if (newer is not null) Newer.Add(tree, newer);
                found.Add((t.Type, t.Code, tree));
            }
            return found;
        }

        // The code of projects with a newer C# than the one that reads it here, and what to do then.
        private static readonly ConditionalWeakTable<SyntaxTree, string> Newer = new();

        /// <summary>What to do about a recorded tree of a project with a newer C# than this one's; null for another.</summary>
        public static string? IsNewer(SyntaxTree tree) => Newer.TryGetValue(tree, out var why) ? why : null;

        /// <summary>The same for a property of another project's type, whose code is here or only recorded.</summary>
        public static string? NewerIn(Compilation compilation, IPropertySymbol p, CancellationToken ct) =>
            p.DeclaringSyntaxReferences.Length > 0 ? IsNewer(p.DeclaringSyntaxReferences[0].SyntaxTree)
            : compilation.GetMetadataReference(p.ContainingAssembly) is { } reference
                ? ParsedOf(reference, p.ContainingAssembly, compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions, ct).Item2.Select(t => IsNewer(t.Tree)).FirstOrDefault(n => n is not null) : null;

        private static readonly ConditionalWeakTable<IAssemblySymbol, HashSet<string>> FileLocals = new();
        // (What C# calls such a type in a DLL: "<File>F" and a hash, "__Name".)
        private static readonly System.Text.RegularExpressions.Regex Mangled = new("^<[^>]*>F[0-9A-F]+__");

        /// <summary>The 'file' type of another project that its recorded code names, if any: what isn't recorded.</summary>
        public static string? FileLocal(Compilation compilation, string project, SyntaxNode code)
        {
            if (compilation.SourceModule.ReferencedAssemblySymbols.FirstOrDefault(a => a.Name == project) is not { } assembly) return null;
            var names = FileLocals.GetValue(assembly, static a => { var found = new HashSet<string>(StringComparer.Ordinal); Find(a.GlobalNamespace, found); return found; });
            return names.Count == 0 ? null : code.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Select(n => n.Identifier.ValueText).FirstOrDefault(names.Contains);

            static void Find(INamespaceSymbol ns, HashSet<string> found)
            {
                foreach (var t in ns.GetTypeMembers()) if (Mangled.IsMatch(t.MetadataName)) found.Add(t.Name);
                foreach (var inner in ns.GetNamespaceMembers()) Find(inner, found);
            }
        }

        // The code of projects where integers that overflow throw.
        private static readonly ConditionalWeakTable<SyntaxTree, object> Checked = new();

        /// <summary>Whether a project's recorded code is compiled with overflow checks there.</summary>
        public static bool IsChecked(SyntaxTree tree) => Checked.TryGetValue(tree, out _);

        // What's known of a compilation's recorded code: the projects that have a tree's type too, the same; and the names of the types
        // that others here have too, which another tree of its project can't be told from.
        private sealed class Notes
        {
            public readonly Dictionary<SyntaxTree, HashSet<string>> Projects = new();
            public readonly Dictionary<SyntaxTree, Dictionary<string, string>> Clashing = new();
            public readonly System.Collections.Concurrent.ConcurrentDictionary<SyntaxTree, string> Clashes = new();
            public HashSet<string> In(SyntaxTree tree) => Projects.TryGetValue(tree, out var found) ? found : Projects[tree] = new HashSet<string>(StringComparer.Ordinal);
        }

        private static readonly ConditionalWeakTable<Compilation, Notes> Noted = new();

        /// <summary>Whether a project compiles the file a tree's type is from too.</summary>
        public static bool IsIn(Compilation compilation, SyntaxTree tree, string project) => Noted.TryGetValue(compilation, out var notes) && notes.Projects.TryGetValue(tree, out var projects) && projects.Contains(project);

        /// <summary>Why recorded code can't be translated here: it names a type of its project's that another here has too; null when it can.</summary>
        public static string? Clash(Compilation compilation, SyntaxTree tree, CancellationToken ct)
        {
            if (!Noted.TryGetValue(compilation, out var notes) || !notes.Clashing.TryGetValue(tree, out var names)) return null;
            return notes.Clashes.GetOrAdd(tree, _ => Find()) is { Length: > 0 } why ? why : null;

            string Find()
            {
                var model = JsTranslator.ModelIn(compilation, tree);
                foreach (var name in tree.GetRoot(ct).DescendantNodes().OfType<SimpleNameSyntax>())
                {
                    if (!names.TryGetValue(name.Identifier.ValueText, out var type)) continue;
                    // (string.Join isn't an extension method Join, nor a property Status an enum.)
                    var symbol = model.GetSymbolInfo(name, ct).Symbol;
                    if (symbol is not null and not IMethodSymbol { MethodKind: MethodKind.ReducedExtension }
                        && !((symbol as INamedTypeSymbol ?? (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } || symbol.IsStatic ? symbol.ContainingType : null)) is { } named && names.ContainsValue(Name(named.OriginalDefinition)))) continue;
                    return $"it uses '{type}', and another project here has a type of that name too: the script can't tell them apart; rename one";
                }
                return "";
            }

            static string Name(INamedTypeSymbol t) => t.ContainingType is { } outer ? Name(outer) + "+" + t.MetadataName : t.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + t.MetadataName : t.MetadataName;
        }

        private static void NoteClashes(Notes notes, List<SyntaxTree> trees, List<string> types, IEnumerable<SyntaxTree> declared, CancellationToken ct)
        {
            // (By its name, or for its extension methods by theirs.)
            var names = types.GroupBy(t => t.Substring(t.LastIndexOf('.') + 1).Split('`')[0]).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            foreach (var m in declared.SelectMany(t => t.GetRoot(ct).DescendantNodes().OfType<MethodDeclarationSyntax>()))
                if (m.ParameterList.Parameters.FirstOrDefault()?.Modifiers.Any(SyntaxKind.ThisKeyword) == true && !names.ContainsKey(m.Identifier.ValueText)) names[m.Identifier.ValueText] = types.First(t => t.EndsWith(((TypeDeclarationSyntax)m.Parent!).Identifier.ValueText, StringComparison.Ordinal));
            foreach (var tree in trees) notes.Clashing[tree] = names;
        }

        /// <summary>The project a tree's code was recorded by; null for this project's own.</summary>
        public static string? ProjectOf(SyntaxTree tree) =>
            tree.FilePath.StartsWith(PathPrefix, StringComparison.Ordinal) ? tree.FilePath.Substring(PathPrefix.Length).Split('/')[0] : null;
    }
}
