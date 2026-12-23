using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    /// <summary>One type a project declares, as code for the projects that reference it: its name, the usings it's under, itself.</summary>
    internal sealed record ClientSourceModel(string Type, string Usings, string Code, bool IsData = false);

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
        private static readonly string[] Frameworks = { "ComponentBase", "DbContext", "Controller", "ControllerBase", "Hub", "Attribute", "BackgroundService", "PageModel", "JsonSerializerContext", "Migration" };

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
            return !IsStatic(type) || Has(type, "ClientOnly") || Has(type, "BrowserType") || type.Members.Any(IsUsable);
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

        public static ClientSourceModel Read(SyntaxNode node, CancellationToken ct)
        {
            var usings = new List<string>();
            var names = new List<string>();
            for (var p = node.Parent; p is not null; p = p.Parent)
            {
                ct.ThrowIfCancellationRequested();
                var here = p switch { BaseNamespaceDeclarationSyntax n => n.Usings, CompilationUnitSyntax u => u.Usings, _ => default };
                usings.InsertRange(0, here.Where(u => !u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)).Select(Text));
                if (p is BaseNamespaceDeclarationSyntax ns) names.Insert(0, ns.Name.ToString());
            }
            var name = node switch { TypeDeclarationSyntax t => t.Identifier.ValueText + (t.Arity > 0 ? "`" + t.Arity : ""), BaseTypeDeclarationSyntax e => e.Identifier.ValueText, _ => ((DelegateDeclarationSyntax)node).Identifier.ValueText };
            var code = node is ClassDeclarationSyntax c && IsStatic(c) && !Has(c, "ClientOnly") && !Has(c, "BrowserType")
                ? c.WithMembers(SyntaxFactory.List(c.Members.Where(IsUsable))) : node;
            return new ClientSourceModel(string.Join(".", names.Concat(new[] { name })), string.Concat(usings), Text(code),
                node is TypeDeclarationSyntax and not InterfaceDeclarationSyntax && (!IsStatic((TypeDeclarationSyntax)node)
                || !Has((TypeDeclarationSyntax)node, "ClientOnly") && !Has((TypeDeclarationSyntax)node, "BrowserType") && ((TypeDeclarationSyntax)node).Members.Any(x => x is MethodDeclarationSyntax && IsUsable(x))));
        }

        /// <summary>A global using, for the types of every file.</summary>
        public static string GlobalUsing(UsingDirectiveSyntax u) => Text(u.WithGlobalKeyword(default));

        // Code without its comments, directives and disabled parts; its strings as they are.
        private static string Text(SyntaxNode node)
        {
            var sb = new StringBuilder();
            foreach (var token in node.DescendantTokens())
            {
                var inText = token.Parent?.AncestorsAndSelf().OfType<InterpolatedStringExpressionSyntax>().Any() == true;
                Trivia(token.LeadingTrivia, inText);
                sb.Append(token.Text);
                Trivia(token.TrailingTrivia, inText);
            }
            return sb.Append('\n').ToString();

            void Trivia(SyntaxTriviaList list, bool asIs)
            {
                if (list.Count == 0) return;
                if (asIs) { sb.Append(list.ToFullString()); return; }
                var line = list.Any(t => t.IsKind(SyntaxKind.EndOfLineTrivia) || t.IsDirective || t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) || t.IsKind(SyntaxKind.DisabledTextTrivia));
                var last = sb.Length == 0 ? '\n' : sb[sb.Length - 1];
                if (last == '\n' || last == ' ' && !line) return;
                if (last == ' ') sb.Length--;
                sb.Append(line ? '\n' : ' ');
            }
        }

        public static string Emit(IEnumerable<ClientSourceModel> sources, string globals, bool nullable, bool overflow)
        {
            static string Quote(string s) => SymbolDisplay.FormatLiteral(s, quote: true);
            var sb = new StringBuilder("// <auto-generated/> by Blazor.AutoGen\n");
            ClientOnly.Carrier(sb, TypeName, "the code of this project's data types, for [ClientOnly] methods", new[] { new ClientSourceModel("", globals, (nullable ? "nullable " : "") + (overflow ? "checked " : "")) }
                .Concat(sources).Select(s => "global::Blazor.AutoGen.ClientDefaultAttribute(" + Quote(s.Type) + ", " + Quote(s.Usings) + ", " + Quote(s.Code) + ")"));
            return sb.ToString();
        }

        private sealed class Merged { public readonly Dictionary<string, List<Compilation>> Compilations = new(StringComparer.Ordinal); }

        // (One for the compilation, whatever number of classes asks; each project's code parsed once while its reference stays.)
        private static readonly ConditionalWeakTable<Compilation, Merged> Compilations = new();
        private static readonly ConditionalWeakTable<MetadataReference, Tuple<ParseOptions?, List<(string Name, SyntaxTree Tree)>>> Parsed = new();

        /// <summary>
        /// The compilation with the recorded types of the projects it references as its own; none when they recorded none. Then
        /// one where those are all it sees of these projects: an extension method would be there twice, and C# take neither.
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

        private static readonly ConditionalWeakTable<Compilation, Compilation> Originals = new();

        /// <summary>What a compilation with framework types written again was made from; null for another.</summary>
        public static Compilation? Original(Compilation merged) => Originals.TryGetValue(merged, out var original) ? original : null;

        private static List<Compilation> Merge(Compilation compilation, IReadOnlyCollection<string> framework, CancellationToken ct)
        {
            var options = compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions;
            var trees = new List<SyntaxTree>();
            var from = new List<MetadataReference>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var reference in compilation.References)
            {
                ct.ThrowIfCancellationRequested();
                if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly) continue;
                if (!Parsed.TryGetValue(reference, out var parsed) || !Equals(parsed.Item1, options))
                {
                    parsed = Tuple.Create((ParseOptions?)options, Parse(assembly, options, ct));
                    Parsed.Remove(reference);
                    Parsed.GetValue(reference, _ => parsed);
                }
                // (A type two projects have, or this one too: the first's.)
                var mine = parsed.Item2.Where(t => !known.Contains(t.Name) && compilation.Assembly.GetTypeByMetadataName(t.Name) is null).ToList();
                trees.AddRange(mine.Select(t => t.Tree));
                if (mine.Count > 0) from.Add(reference);
                foreach (var t in mine) known.Add(t.Name);
            }
            if (trees.Count == 0 && framework.Count == 0) return new List<Compilation>();
            var merged = compilation.AddSyntaxTrees(trees.Concat(framework.Select(f => CSharpSyntaxTree.ParseText(ClientFramework.Code(f), options, PathPrefix + ClientFramework.Project + "/" + f, Encoding.UTF8, ct))));
            var made = new List<Compilation> { merged };
            if (from.Count > 0) made.Add(from.Aggregate(merged, (c, r) => c.ReplaceReference(r, r.WithAliases(new[] { "BlazorAutoGenCompiled" }))));
            if (framework.Count > 0) foreach (var m in made) Originals.Add(m, compilation);
            return made;
        }

        private static List<(string, SyntaxTree)> Parse(IAssemblySymbol assembly, CSharpParseOptions? options, CancellationToken ct)
        {
            var found = new List<(string, SyntaxTree)>();
            var rows = ClientOnly.Carried(assembly, TypeName).Where(a => a.ConstructorArguments.Length == 3)
                .Select(a => (Type: a.ConstructorArguments[0].Value as string ?? "", Usings: a.ConstructorArguments[1].Value as string ?? "", Code: a.ConstructorArguments[2].Value as string ?? "")).ToList();
            var all = rows.FirstOrDefault(r => r.Type.Length == 0);
            // (Where integers that overflow throw, the script's wouldn't.)
            if (all.Code?.Contains("checked") == true) return found;
            var n = 0;
            foreach (var (type, usings, code) in rows.Where(r => r.Type.Length > 0))
            {
                var dot = type.LastIndexOf('.');
                var body = dot < 0 ? code : "namespace " + type.Substring(0, dot) + "\n{\n" + code + "}\n";
                found.Add((type, CSharpSyntaxTree.ParseText((all.Code?.Contains("nullable") == true ? "#nullable enable\n" : "") + all.Usings + usings + body, options, PathPrefix + assembly.Name + "/" + type + "/" + n++, Encoding.UTF8, ct)));
            }
            return found;
        }

        /// <summary>The project a tree's code was recorded by; null for this project's own.</summary>
        public static string? ProjectOf(SyntaxTree tree) =>
            tree.FilePath.StartsWith(PathPrefix, StringComparison.Ordinal) ? tree.FilePath.Substring(PathPrefix.Length).Split('/')[0] : null;
    }
}
