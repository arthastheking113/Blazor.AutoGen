using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// [ClientOnly] classes: reads one (shape checks, translation, helpers), writes the C# part with its Js helpers and
    /// the assembly attribute carrying its script, and builds the bundle the server serves.
    /// </summary>
    internal static class ClientOnly
    {
        internal const string ScriptAttributeName = "Blazor.AutoGen.ClientScriptAttribute";
        internal const string Route = "_blazor-autogen/client.js";

        private static readonly SymbolDisplayFormat TypeFormat =
            SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

        public static ClientOnlyModel Read(INamedTypeSymbol type, Compilation compilation, CancellationToken ct)
        {
            // A failure here is this class's: thrown, it would take the project's [Remote] code with it.
            try { return ReadClass(type, compilation, ct); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                return new ClientOnlyModel("", type.Name, JsTranslator.ScriptName(type), null, "", false, default, new EquatableArray<DiagnosticInfo>(new[] { new DiagnosticInfo(Diagnostics.InvalidClientOnly.Id,
                    LocationInfo.From(type), new EquatableArray<string>(new[] { $"[ClientOnly] class '{type.ToDisplayString()}' couldn't be translated, a bug in Blazor.AutoGen: {e.GetType().Name}: {e.Message} Please report it at https://github.com/arthastheking113/Blazor.AutoGen/issues" })) }));
            }
        }

        /// <summary>
        /// The scripts of referenced projects' classes that must be made again here: a class is translated with the types its project
        /// knows, and tells objects apart by those (<see cref="ClientScriptModel.Kinds"/>). Where a project here has others that code
        /// in the browser names, it's translated once more from its recorded C#, in a compilation that has every project's (see ClientSources).
        /// </summary>
        public static RetoldModel Retell(ClientInput input, CancellationToken ct)
        {
            var compilation = input.Compilation;
            var carried = compilation.SourceModule.ReferencedAssemblySymbols.Where(JsTranslator.IsAppAssembly).SelectMany(a => FromAssembly(a).Select(s => (Assembly: a, Script: s)))
                .Where(x => x.Script.Kinds is { Length: > 0 }).ToList();
            input.Carries = carried.Count > 0;
            if (carried.Count == 0 || !carried.Any(x => JsTranslator.Stranger(compilation, x.Script.Kinds!, ct) is not null)) return new RetoldModel(default, default);
            var scripts = new List<ClientScriptModel>();
            var problems = new List<DiagnosticInfo>();
            var all = ClientSources.With(compilation, Array.Empty<string>(), ct);
            foreach (var merged in all) JsTranslator.IsWhole(merged);
            foreach (var (assembly, script) in carried)
            {
                ct.ThrowIfCancellationRequested();
                ClientOnlyModel? made = null;
                INamedTypeSymbol? stranger = null;
                foreach (var merged in all)
                {
                    if (JsTranslator.ScriptClass(merged, script.Name) is not { } type || JsTranslator.Stranger(merged, script.Kinds!, ct) is not { } found) continue;
                    stranger ??= found;
                    var again = Read(type, merged, ct);
                    if (made is null || again.Script is not null) made = again;
                    if (made.Script is not null) break;
                }
                if (stranger is null) continue;
                if (made?.Script is { } better) { scripts.Add(new ClientScriptModel(script.Name, better, Tag: Tag(script.Name, script.Script))); continue; }
                var why = made?.Diagnostics.FirstOrDefault(d => d.Id == Diagnostics.NotTranslatable.Id);
                var here = compilation.Assembly.GetTypeByMetadataName(JsTranslator.MetadataName(stranger));
                problems.Add(new DiagnosticInfo(Diagnostics.NotTranslatable.Id, here is null ? null : LocationInfo.From(here), new EquatableArray<string>(new[]
                {
                    script.Name, $"'{assembly.Name}' doesn't know '{stranger.ToDisplayString()}', which its script would take for another type, and with it the class can't be translated: " + (why is null ? "its code isn't recorded" : "'" + why.Arguments.First() + "': " + why.Arguments.ElementAt(1)), "",
                })));
            }
            return new RetoldModel(new EquatableArray<ClientScriptModel>(scripts), new EquatableArray<DiagnosticInfo>(problems));
        }

        private static ClientOnlyModel ReadClass(INamedTypeSymbol type, Compilation compilation, CancellationToken ct)
        {
            var diagnostics = new List<DiagnosticInfo>();
            var name = type.ToDisplayString();
            void Problem(ISymbol at, string message) =>
                diagnostics.Add(new DiagnosticInfo(Diagnostics.InvalidClientOnly.Id, LocationInfo.From(at), new EquatableArray<string>(new[] { message })));

            var partial = type.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).OfType<TypeDeclarationSyntax>()
                .Any(d => d.Modifiers.Any(m => m.IsKind(SyntaxKind.PartialKeyword)));
            var fileLocal = type.IsFileLocal;
            var canEmit = type.IsStatic && partial && type.ContainingType is null && !type.IsGenericType && !fileLocal && type.TypeKind == TypeKind.Class && type.Name != "Js"
                          && !type.GetMembers("Js").Any(m => !m.IsImplicitlyDeclared); // (both reported below)
            if (type.TypeKind != TypeKind.Class || !type.IsStatic || !partial)
                Problem(type, $"[ClientOnly] class '{name}' must be a 'static partial class': the generator adds its Js helpers to it.");
            if (type.ContainingType is not null || type.IsGenericType || fileLocal)
                Problem(type, $"[ClientOnly] class '{name}' can't be nested, generic or file-local.");
            if (type.Name == "Js")
                Problem(type, $"[ClientOnly] class '{name}' can't be named Js: the generator adds a Js class to it. Rename it.");

            var methods = new List<IMethodSymbol>();
            // (What's in an extension block is written out where it's called: see JsTranslator.ExtensionBlock.)
            foreach (var member in type.GetMembers())
            {
                if (member.DeclaringSyntaxReferences.Any(r => r.GetSyntax(ct).AncestorsAndSelf().Any(JsTranslator.IsExtensionBlock)) || member is INamedTypeSymbol { Name: "" }) continue;
                switch (member)
                {
                    case IMethodSymbol { MethodKind: MethodKind.Ordinary } m:
                        if (JsTranslator.GeneratedRegex(m) is not null) { } // made where it's called
                        else if (m.IsGenericMethod) { } // written out where it's called, for the types it's called with
                        else if (m.IsPartialDefinition && m.PartialImplementationPart is null && JsTranslator.Dropped(m)) { } // C# drops its calls
                        else if (m.IsPartialDefinition && m.PartialImplementationPart is null) Problem(m, $"[ClientOnly] method '{name}.{m.Name}' needs a body to translate.");
                        else methods.Add(m);
                        break;
                    // (Its state is the page's: see StaticValue. A type nested here is one of its own, a static class a part of this one.)
                    default:
                        break;
                }
                if (member.Name == "Js" && !member.IsImplicitlyDeclared)
                    Problem(member, $"'{name}.Js' clashes with the generated Js class; rename it.");
            }
            // Source order, so the script reads like the class.
            methods = methods.OrderBy(m => m.Locations.FirstOrDefault()?.SourceTree?.FilePath, System.StringComparer.Ordinal)
                .ThenBy(m => m.Locations.FirstOrDefault()?.SourceSpan.Start ?? 0).ToList();
            var (script, translation, kinds) = JsTranslator.Translate(type, methods, compilation, ct);
            // It uses code of another project's data types: again, with that code (see ClientSources).
            var (framework, needed) = (new List<string>(), new List<string>());
            for (var first = true; translation.Any(d => d.Id == Diagnostics.NotTranslatable.Id); first = false)
            {
            // (And with the framework's types it names whose code is in ClientFramework; those of code found so, next.)
            var known = framework.Count;
            framework = framework.Union(needed).Union(ClientFramework.Named(translation.SelectMany(d => d.Arguments))).OrderBy(x => x, System.StringComparer.Ordinal).ToList();
            if (!first && framework.Count == known) break;
            var tried = false;
            foreach (var merged in ClientSources.With(compilation, framework, ct))
            {
                if (!translation.Any(d => d.Id == Diagnostics.NotTranslatable.Id)) break;
                var here = methods.SelectMany(m => m.DeclaringSyntaxReferences).Select(r => r.GetSyntax(ct)).Select(s => JsTranslator.ModelIn(merged, s.SyntaxTree).GetDeclaredSymbol(s, ct)).OfType<IMethodSymbol>()
                    .Where(m => m.PartialImplementationPart is null).ToList();
                if (here.Count > 0)
                {
                    var again = JsTranslator.Translate(here[0].ContainingType, here, merged, ct);
                    // (What that code needs of the framework's, even when it's no better yet.)
                    needed.AddRange(ClientFramework.Named(again.Diagnostics.SelectMany(d => d.Arguments)));
                    static int Errors(List<DiagnosticInfo> found) => found.Count(d => d.Id == Diagnostics.NotTranslatable.Id);
                    // (What only says that the code is elsewhere, or isn't found, is no reason once it's here.)
                    static int Vague(List<DiagnosticInfo> found) => found.Count(d => d.Id == Diagnostics.NotTranslatable.Id && (d.Arguments.Any(a => a.Contains(JsTranslator.Elsewhere) || a.Contains(JsTranslator.ItDependsOnT) || a.Contains("The call is ambiguous between") || a.Contains(JsTranslator.Unresolved) && !a.Contains("<LangVersion>"))
                        // (Nor is a type of .NET's not being here, once it is: what it has no member for is.)
                        || !d.Arguments.Any(a => a.StartsWith(JsTranslator.NotTheirs, System.StringComparison.Ordinal)) && ClientFramework.Named(d.Arguments).Any()));
                    var (before, after) = (Vague(translation), Vague(again.Diagnostics));
                    // (foreach over a type that isn't gone through here: what depends on it can't be resolved, and isn't told.)
                    static bool Theirs(List<DiagnosticInfo> found) => found.Any(d => d.Arguments.Any(a => a.StartsWith(JsTranslator.NotTheirs, System.StringComparison.Ordinal)));
                    if (after >= before && Theirs(again.Diagnostics) && !Theirs(translation)) { again.Diagnostics.RemoveAll(d => d.Arguments.Any(a => a.Contains(JsTranslator.Unresolved))); after = Vague(again.Diagnostics); }
                    if (Errors(again.Diagnostics) == 0 || after < before || after == before && (framework.Count > 0 && !tried ? Errors(again.Diagnostics) <= Errors(translation) : Errors(again.Diagnostics) < Errors(translation))) (script, translation, kinds) = again;
                    tried = true; // (The next one sees a library's extension methods twice: it has to be better.)
                }
            }
            }
            diagnostics.AddRange(translation);

            var helpers = new List<HelperModel>();
            var signatures = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var m in methods.Where(m => m.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal))
            {
                var parameters = new List<HelperParameter>();
                IParameterSymbol? unsupported = null;
                foreach (var p in m.Parameters)
                {
                    if (p.RefKind != RefKind.None) { unsupported = p; break; }
                    var special = p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) switch // Element? too
                    {
                        "global::Blazor.AutoGen.Browser.Element" => "this",
                        "global::Blazor.AutoGen.Browser.Event" => "event",
                        _ => JsTranslator.IsRemoteClient(p.Type) ? JsTranslator.ClientValue(p.Type) : null,
                    };
                    var encoder = special is null ? Encoder(p.Type) : null;
                    if (special is null && encoder is null) { unsupported = p; break; }
                    parameters.Add(new HelperParameter(Identifier(p.Name), (p.IsParams ? "params " : "") + p.Type.ToDisplayString(TypeFormat), encoder, special, special is null ? CSharpDefault(p) : null));
                }
                if (unsupported is not null)
                {
                    diagnostics.Add(new DiagnosticInfo(Diagnostics.NoClientOnlyHelper.Id, LocationInfo.From(unsupported),
                        new EquatableArray<string>(new[] { $"{type.Name}.{m.Name}", type.Name, unsupported.Name })));
                    continue;
                }
                // (Element and Event parameters aren't on the helper: F(Element) and F() would both be Js.F().)
                var signature = m.Name + "(" + string.Join(", ", m.Parameters.Where((_, i) => parameters[i].Special is null).Select(p => p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)));
                if (!signatures.Add(signature))
                {
                    Problem(m, $"[ClientOnly] method '{name}.{m.Name}' has an overload with the same helper, {type.Name}.Js.{m.Name}: Element and Event parameters aren't on it. Rename one.");
                    continue;
                }
                helpers.Add(new HelperModel(m.Name, JsTranslator.JsName(m), new EquatableArray<HelperParameter>(parameters), m.DeclaredAccessibility == Accessibility.Internal));
            }

            var hasErrors = diagnostics.Any(d => d.Id != Diagnostics.NoClientOnlyHelper.Id && d.Id != Diagnostics.UnknownInitializers.Id);
            return new ClientOnlyModel(
                type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "",
                type.Name, JsTranslator.ScriptName(type), hasErrors ? null : JsMinifier.Minify(script), kinds, canEmit,
                new EquatableArray<HelperModel>(helpers), new EquatableArray<DiagnosticInfo>(diagnostics));
        }

        // C# that writes a parameter's value as a JavaScript literal, or null when it has no literal form.
        private static string? Encoder(ITypeSymbol type)
        {
            const string Literal = "global::Blazor.AutoGen.Browser.JsLiteral.";
            if (type is IArrayTypeSymbol { Rank: 1 } array)
                return Encoder(array.ElementType) is { } item ? Literal + "Array({v}, static v => " + item.Replace("{v}", "v") + ")" : null;
            var t = type is INamedTypeSymbol n && n.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ? n.TypeArguments[0] : type;
            if (t.TypeKind == TypeKind.Enum) return Literal + "Enum({v})";
            return t.SpecialType switch
            {
                SpecialType.System_String => Literal + "String({v})",
                SpecialType.System_Char => Literal + "Char({v})",
                SpecialType.System_Boolean => Literal + "Bool({v})",
                SpecialType.System_Int32 or SpecialType.System_Int16 or SpecialType.System_SByte or SpecialType.System_Byte
                    or SpecialType.System_UInt16 or SpecialType.System_UInt32 => Literal + "Number((long?){v})",
                SpecialType.System_Int64 or SpecialType.System_UInt64 => Literal + "BigInt({v})",
                SpecialType.System_Double or SpecialType.System_Single => Literal + "Number((double?){v})",
                _ => null,
            };
        }

        private static string? CSharpDefault(IParameterSymbol p)
        {
            if (!p.HasExplicitDefaultValue) return null;
            var value = p.ExplicitDefaultValue;
            if (value is null) return "default!"; // (string s = null, in a project without nullable annotations)
            // Cast to the type itself, not its Nullable: (int)(5) is a constant, (int?)(5) isn't (CS1736).
            var underlying = p.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : p.Type;
            var type = underlying.ToDisplayString(TypeFormat);
            if (underlying.TypeKind == TypeKind.Enum)
                return $"({type})({System.Convert.ToString(value, CultureInfo.InvariantCulture)})";
            return value switch
            {
                string s => SymbolDisplay.FormatLiteral(s, quote: true),
                char c => SymbolDisplay.FormatLiteral(c, quote: true),
                bool b => b ? "true" : "false",
                double d => double.IsNaN(d) ? "double.NaN" : double.IsPositiveInfinity(d) ? "double.PositiveInfinity" : double.IsNegativeInfinity(d) ? "double.NegativeInfinity" : d.ToString("R", CultureInfo.InvariantCulture) + "d",
                float f => float.IsNaN(f) ? "float.NaN" : float.IsPositiveInfinity(f) ? "float.PositiveInfinity" : float.IsNegativeInfinity(f) ? "float.NegativeInfinity" : f.ToString("R", CultureInfo.InvariantCulture) + "f",
                System.IFormattable n => $"({type})({n.ToString(null, CultureInfo.InvariantCulture)})",
                _ => "default",
            };
        }

        private static string Identifier(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

        /// <summary>The C# for this project's [ClientOnly] classes: their Js helpers, and their scripts as attributes of a generated type.</summary>
        /// <param name="served">Whether this project serves its own script. Another's script is in the server's code, which
        /// Hot Reload doesn't update for an edit here: a constant that changes with the script makes it restart the app.</param>
        public static string Emit(IReadOnlyList<ClientOnlyModel> models, bool served)
        {
            var sb = new StringBuilder(Shared.Header);
            if (models.Any(m => m.Script is not null))
                Carrier(sb, ScriptsType, "the scripts of this project's [ClientOnly] classes", models.Where(m => m.Script is not null).Select(m =>
                    "global::Blazor.AutoGen.ClientScriptAttribute(" + SymbolDisplay.FormatLiteral(m.ScriptName, quote: true) + ", " + SymbolDisplay.FormatLiteral(m.Script!, quote: true) + (m.Kinds.Length == 0 ? "" : ", Kinds = " + SymbolDisplay.FormatLiteral(m.Kinds, quote: true)) + ")"),
                    served ? "" : "        /// <summary>Changes with the scripts, so that Hot Reload restarts the app that serves them.</summary>\n        public const string Version = \""
                                  + Version(string.Concat(models.Select(m => m.Script))) + "\";\n");
            foreach (var m in models.Where(m => m.CanEmit))
            {
                var indent = m.Namespace.Length == 0 ? "" : "    ";
                if (m.Namespace.Length > 0) sb.Append("namespace ").Append(m.Namespace).Append("\n{\n");
                sb.Append(indent).Append("static partial class ").Append(Identifier(m.Name)).Append('\n').Append(indent).Append("{\n");
                sb.Append(indent).Append("    /// <summary>The JavaScript that calls each [ClientOnly] method in the browser, for an HTML event attribute:\n");
                sb.Append(indent).Append("    /// <c>onclick=\"@(").Append(m.Name).Append(".Js.Method(...))\"</c>. Runs without the server; needs the script from MapRemoteServices() on the page.</summary>\n");
                sb.Append(indent).Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"Blazor.AutoGen\", null)]\n");
                sb.Append(indent).Append("    public static class Js\n").Append(indent).Append("    {\n");
                var tag = SymbolDisplay.FormatLiteral("," + JsTranslator.Str(Tag(m.ScriptName, m.Script ?? "")) + ")", quote: true);
                foreach (var h in m.Helpers)
                {
                    var parameters = string.Join(", ", h.Parameters.Where(p => p.Special is null)
                        .Select(p => p.Type + " " + p.Name + (p.Default is null ? "" : " = " + p.Default)));
                    var call = SymbolDisplay.FormatLiteral(Entry(m.ScriptName, h.Script), quote: true);
                    var args = h.Parameters.Select(p => p.Special is not null ? SymbolDisplay.FormatLiteral(p.Special, quote: true) : p.Encoder!.Replace("{v}", p.Name)).ToList();
                    var body = args.Count == 0
                        ? call + " + " + tag
                        : call + " + \",\" + " + string.Join(" + \",\" + ", args) + " + " + tag;
                    // An internal method's helper is internal: its parameter types may be.
                    sb.Append(indent).Append(h.Internal ? "        internal static string " : "        public static string ").Append(Identifier(h.Name)).Append('(').Append(parameters).Append(") => ").Append(body).Append(";\n");
                }
                sb.Append(indent).Append("    }\n").Append(indent).Append("}\n");
                if (m.Namespace.Length > 0) sb.Append("}\n");
            }
            return sb.ToString();
        }

        /// <summary>
        /// A property initializer or a constructor of a public data type, as JavaScript, for its assembly to record: null
        /// when the type isn't one other assemblies can read as JSON, the initializer can't be translated, or the
        /// constructor only gives the properties their initial values.
        /// </summary>
        public static IEnumerable<ClientDefaultModel> ReadDefault(SyntaxNode syntax, SemanticModel model, CancellationToken ct)
        {
            if (syntax is TypeDeclarationSyntax { ParameterList: null, BaseList: null } plain and not (RecordDeclarationSyntax or StructDeclarationSyntax) && !plain.Members.Any(m => m is FieldDeclarationSyntax)) return Array.Empty<ClientDefaultModel>(); // (only shows that the project has data types)
            try { return ReadValues(syntax, model, ct).Concat(ReadHiddenJson(syntax, model, ct)).ToList(); }
            catch (Exception e) when (e is not OperationCanceledException) { return new[] { NotRecorded }; } // (see Read)
        }

        /// <summary>The record that says a project's data types aren't recorded.</summary>
        internal static readonly ClientDefaultModel NotRecorded = new("", "", "!not recorded");

        // A member in the type's JSON that other projects don't see whole: [JsonInclude] or [JsonExtensionData] on one that
        // isn't public, or on a public property whose setter isn't.
        private static IEnumerable<ClientDefaultModel> ReadHiddenJson(SyntaxNode syntax, SemanticModel model, CancellationToken ct)
        {
            if (syntax is not (PropertyDeclarationSyntax or FieldDeclarationSyntax) || syntax is not MemberDeclarationSyntax { AttributeLists.Count: > 0 } member) yield break;
            foreach (var symbol in member is FieldDeclarationSyntax fields ? fields.Declaration.Variables.Select(v => model.GetDeclaredSymbol(v, ct)) : new[] { model.GetDeclaredSymbol(member, ct) })
                if (symbol is { IsStatic: false } && IsRecordedType(symbol.ContainingType)
                    && (symbol.DeclaredAccessibility != Accessibility.Public || symbol is IPropertySymbol { SetMethod: { DeclaredAccessibility: not Accessibility.Public } } or IPropertySymbol { GetMethod: { DeclaredAccessibility: not Accessibility.Public } })
                    && symbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() is "System.Text.Json.Serialization.JsonIncludeAttribute" or "System.Text.Json.Serialization.JsonExtensionDataAttribute"))
                    yield return new ClientDefaultModel(JsTranslator.MetadataName(symbol.ContainingType), JsTranslator.HiddenJsonKey, $"!'{symbol.ContainingType.Name}.{symbol.Name}' isn't public, or its setter isn't, and is in its JSON, which the browser's JSON doesn't do");
        }

        private static ClientDefaultModel[] ReadValues(SyntaxNode syntax, SemanticModel model, CancellationToken ct)
        {
            var values = ReadValuesCore(syntax, model, ct);
            // What a record's or a struct's equality compares that another project doesn't see (once, from its first declaration).
            return syntax is TypeDeclarationSyntax && model.GetDeclaredSymbol(syntax, ct) is INamedTypeSymbol type && (type.IsRecord || type.TypeKind == TypeKind.Struct)
                && type.DeclaringSyntaxReferences[0] is var first && first.SyntaxTree == syntax.SyntaxTree && first.Span == syntax.Span && IsRecordedType(type)
                && JsTranslator.RecordedEqualityScript(type, syntax.SyntaxTree, model.Compilation, ct) is { } equality
                    ? values.Concat(new[] { new ClientDefaultModel(JsTranslator.MetadataName(type), JsTranslator.EqualityRecordKey, equality) }).ToArray() : values;
        }

        private static ClientDefaultModel[] ReadValuesCore(SyntaxNode syntax, SemanticModel model, CancellationToken ct)
        {
            var none = Array.Empty<ClientDefaultModel>();
            // A constructor that runs code (see JsTranslator.Plain): its body, as a function, or why it can't be one.
            if (syntax is ConstructorDeclarationSyntax or TypeDeclarationSyntax)
            {
                var ctor = syntax is TypeDeclarationSyntax td
                    ? (model.GetDeclaredSymbol(td, ct) as INamedTypeSymbol)?.InstanceConstructors.FirstOrDefault(c => c.DeclaringSyntaxReferences.Any(r => r.GetSyntax(ct) == td))
                    : model.GetDeclaredSymbol(syntax, ct) as IMethodSymbol;
                // The constructor the compiler writes for class Circle : Shape, where Shape's own isn't one other projects see.
                if (ctor is null && syntax is TypeDeclarationSyntax { ParameterList: null, BaseList: not null } && model.GetDeclaredSymbol(syntax, ct) is INamedTypeSymbol { TypeKind: TypeKind.Class } derived
                    && IsRecordedType(derived) && JsTranslator.IsRecordedData(derived, model.Compilation, ct) && JsTranslator.HasUnseenBase(derived))
                    return ReadImplicit(derived, syntax, model, ct);
                // (And for one with fields, whose values other projects don't see. A private property records it too, below.)
                if (ctor is null && syntax is TypeDeclarationSyntax { ParameterList: null } && model.GetDeclaredSymbol(syntax, ct) is INamedTypeSymbol { TypeKind: TypeKind.Class } holder
                    && holder.GetMembers().Any(m => m is IFieldSymbol { IsStatic: false, IsImplicitlyDeclared: false }) && IsRecordedType(holder) && JsTranslator.IsRecordedData(holder, model.Compilation, ct))
                    return ReadImplicit(holder, syntax, model, ct);
                if (ctor is { IsStatic: true } && IsRecordedType(ctor.ContainingType) && JsTranslator.IsRecordedData(ctor.ContainingType, model.Compilation, ct) && JsTranslator.RecordedStaticConstructor(ctor.ContainingType, model.Compilation, ct) is { } unrun)
                    return new[] { new ClientDefaultModel(JsTranslator.MetadataName(ctor.ContainingType), JsTranslator.StaticConstructorKey, unrun) };
                if (ctor is null || ctor.IsStatic || !IsRecordedType(ctor.ContainingType) || !JsTranslator.IsRecordedData(ctor.ContainingType, model.Compilation, ct)) return none;
                // A non-public one only when System.Text.Json reads the type with it ([JsonConstructor]): other projects
                // can't see it in metadata, so its parameters are recorded too (".json").
                var json = ctor.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonConstructorAttribute");
                // Public ones, protected ones (a derived type calls them, an abstract base's included), and a
                // [JsonConstructor] of any access.
                // (And internal ones, where the assembly shows them to others.)
                var visible = ctor.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal
                              || ctor.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedAndInternal && ShowsInternals(ctor.ContainingAssembly);
                if (!visible && !json) return none;
                if (JsTranslator.RecordedConstructorScript(ctor, model.Compilation, ct, always: !visible) is not { } body) return none;
                var type = JsTranslator.MetadataName(ctor.ContainingType);
                var key = JsTranslator.ConstructorKey(ctor);
                var made = new ClientDefaultModel(type, key, body);
                if (visible) return new[] { made };
                var parameters = ctor.Parameters.Select(x => x.Name + "\u0002" + (x.HasExplicitDefaultValue ? JsTranslator.RecordedArgument(x, model.Compilation, ct) : ""));
                return new[] { made, new ClientDefaultModel(type, JsTranslator.JsonConstructorKey, string.Join("\u0001", new[] { key }.Concat(parameters))) };
            }
            if (syntax is not PropertyDeclarationSyntax property || model.GetDeclaredSymbol(property, ct) is not IPropertySymbol { IsStatic: false, IsIndexer: false, GetMethod: not null } p
                || !IsRecordedType(p.ContainingType)) return none;
            if (p.DeclaredAccessibility == Accessibility.Public) return ReadProperty(p, model, ct);
            // Not public: its value comes with the constructor, the one the compiler writes included. What a derived type in
            // another project sees of it is recorded as a public one's is.
            if (!JsTranslator.Hidden(p) || !JsTranslator.IsRecordedData(p.ContainingType, model.Compilation, ct)) return none;
            var seen = p.DeclaredAccessibility == Accessibility.Private ? none : ReadProperty(p, model, ct);
            // (Once, from the type's first such property.)
            return p.ContainingType.TypeKind == TypeKind.Class && SymbolEqualityComparer.Default.Equals(p, p.ContainingType.GetMembers().OfType<IPropertySymbol>().First(x => JsTranslator.Hidden(x) && x.GetMethod is not null))
                ? seen.Concat(ReadImplicit(p.ContainingType, property, model, ct)).ToArray() : seen;
        }

        private static ClientDefaultModel[] ReadImplicit(INamedTypeSymbol type, SyntaxNode at, SemanticModel model, CancellationToken ct) =>
            type.InstanceConstructors.FirstOrDefault(c => c.IsImplicitlyDeclared && c.Parameters.Length == 0) is { } implicitOne
            && JsTranslator.RecordedConstructorScript(implicitOne, model.Compilation, ct, at: at) is { } initial
                ? new[] { new ClientDefaultModel(JsTranslator.MetadataName(type), JsTranslator.ConstructorKey(implicitOne), initial) } : Array.Empty<ClientDefaultModel>();

        private static ClientDefaultModel[] ReadProperty(IPropertySymbol p, SemanticModel model, CancellationToken ct)
        {
            // A settable property whose accessors run code: other projects can't keep what it does ("set:Name").
            if (JsTranslator.HasAccessorCode(p, ct))
                return new[] { new ClientDefaultModel(JsTranslator.MetadataName(p.ContainingType), JsTranslator.SetterKey(p), "!its accessors run code") };
            // A computed get-only property (not virtual): its getter is .NET code the app can't keep ("code:Name").
            if (p.SetMethod is null && !p.IsVirtual && !p.IsOverride && !p.IsAbstract && JsTranslator.RunsCode(p, ct))
                return new[] { new ClientDefaultModel(JsTranslator.MetadataName(p.ContainingType), JsTranslator.ComputedKey(p), JsTranslator.RecordedComputedScript(p, model.Compilation, ct)) };
            // A virtual computed property: its getter, which an object of the type made in another project carries.
            if (JsTranslator.IsRecordedData(p.ContainingType, model.Compilation, ct) && JsTranslator.RecordedGetterScript(p, model.Compilation, ct) is { } getter)
                return new[] { new ClientDefaultModel(JsTranslator.MetadataName(p.ContainingType), JsTranslator.GetterKey(p), getter) };
            return JsTranslator.RecordedDefault(p, model.Compilation, ct) is { } script ? new[] { new ClientDefaultModel(JsTranslator.MetadataName(p.ContainingType), p.Name, script) } : Array.Empty<ClientDefaultModel>();
        }

        // A data type other assemblies can read as JSON: a public one, or an internal one of an assembly that shows its own
        // to others ([InternalsVisibleTo]).
        private static bool IsRecordedType(INamedTypeSymbol type) =>
            RecordedTypes.GetValue(type.ContainingAssembly, static _ => new(SymbolEqualityComparer.Default)).GetOrAdd(type, static t => ReadIsRecordedType((INamedTypeSymbol)t));

        // By assembly symbol, which lives as long as its compilation: asked for every property of a type.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IAssemblySymbol, System.Collections.Concurrent.ConcurrentDictionary<ISymbol, bool>> RecordedTypes = new();

        private static bool ShowsInternals(IAssemblySymbol assembly) => assembly.GetAttributes().Any(a =>
            a.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.InternalsVisibleToAttribute");

        private static bool ReadIsRecordedType(INamedTypeSymbol type)
        {
            for (var t = type; t is not null; t = t.ContainingType)
                if (t.DeclaredAccessibility != Accessibility.Public
                    && !(t.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedOrInternal && ShowsInternals(type.ContainingAssembly))) return false; // (a generic one by its open name: Page`1)
            if (type.IsStatic || type.TypeKind is not (TypeKind.Class or TypeKind.Struct) || JsTranslator.IsClientOnly(type) || JsTranslator.IsBrowserType(type))
                return false;
            // Data derives from object or from the app's own types: not a component, a controller, an exception, a DbContext.
            for (var b = type.BaseType; b is not null && b.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType); b = b.BaseType)
                if (!JsTranslator.IsAppCode(b)) return false;
            return true;
        }

        /// <summary>
        /// The types whose attributes carry a project's scripts and records to the projects that reference it. Attributes
        /// of a type, not of the assembly: Hot Reload updates those when code changes, and restarts the app for the
        /// assembly's. Public, as reference assemblies may leave out internal types.
        /// </summary>
        internal const string ScriptsType = "ClientScripts", DefaultsType = "ClientDefaults", CarrierNamespace = "Blazor.AutoGen.Generated";

        internal static void Carrier(StringBuilder sb, string type, string holds, IEnumerable<string> attributes, string body = "")
        {
            sb.Append("namespace ").Append(CarrierNamespace).Append("\n{\n    /// <summary>Generated: ").Append(holds).Append(", for the projects that reference it. Not for your code.</summary>\n");
            foreach (var a in attributes) sb.Append("    [").Append(a).Append("]\n");
            sb.Append("    [global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n    [global::System.CodeDom.Compiler.GeneratedCode(\"Blazor.AutoGen\", null)]\n")
                .Append("    public static ").Append(type == ClientSources.TypeName ? "partial " : "").Append("class ").Append(type).Append("\n    {\n").Append(body).Append("    }\n}\n");
        }

        /// <summary>Whether an assembly was compiled with a Blazor.AutoGen that records its data types (or says it doesn't).</summary>
        internal static bool Records(IAssemblySymbol assembly) => assembly.GetTypeByMetadataName(CarrierNamespace + "." + DefaultsType) is not null
            || assembly.GetTypeByMetadataName(CarrierNamespace + "." + ClientSources.TypeName) is not null; // (types with nothing that runs when they are made)

        /// <summary>The attributes a referenced assembly carries (see Carrier); none when it has no such type.</summary>
        internal static IEnumerable<AttributeData> Carried(IAssemblySymbol assembly, string type) =>
            assembly.GetTypeByMetadataName(CarrierNamespace + "." + type)?.GetAttributes() ?? Enumerable.Empty<AttributeData>();

        /// <summary>
        /// Recorded with the rest, for type "": how the scripts are written. Raise it when a value's JavaScript changes, or a helper
        /// they call goes (1.2.0, which recorded none, wrote a decimal as a number and called $now).
        /// </summary>
        internal const string FormatKey = "format", Format = "2";

        /// <summary>The C# that records this project's data types' initializers: [ClientDefault(type, property, script)].</summary>
        public static string EmitDefaults(IReadOnlyList<ClientDefaultModel> defaults)
        {
            // (No #nullable: this file is written in every project with data types, whatever its C# version.)
            var sb = new StringBuilder("// <auto-generated/> by Blazor.AutoGen\n");
            Carrier(sb, DefaultsType, "what this project's data types do when they are made", (defaults.All(d => d.Type.Length == 0) ? defaults : defaults.Prepend(new ClientDefaultModel("", FormatKey, Format))).Select(d =>
                "global::Blazor.AutoGen.ClientDefaultAttribute(" + SymbolDisplay.FormatLiteral(d.Type, quote: true) + ", " + SymbolDisplay.FormatLiteral(d.Property, quote: true) + ", " + SymbolDisplay.FormatLiteral(d.Script, quote: true) + ")"));
            return sb.ToString();
        }

        /// <summary>The script served to the browser: every class's script, in one function that shares <c>$B</c>.</summary>
        public static string Bundle(IReadOnlyList<ClientScriptModel> scripts)
        {
            var code = new StringBuilder(EntryRuntime);
            foreach (var s in scripts) code.Append(s.Script);
            // $B is this script's own: a page may load a newer one next to it (see EntryRuntime), whose classes only call each other.
            code.Append("Object.assign($G, $B);\n$G.$at = { ...$G.$at");
            foreach (var s in scripts) code.Append(", ").Append(JsTranslator.Str(s.Tag ?? Tag(s.Name, s.Script))).Append(": $B[").Append(JsTranslator.Str(s.Name)).Append(']');
            code.Append(" };\n");
            var sb = new StringBuilder("\"use strict\";\n(($G, $B) => {\n");
            foreach (var helper in HelpersFor(code.ToString())) sb.Append(BigNumber.Replace(helper, "$1n").Replace("new Error(", "Error("));
            return JsMinifier.Shorten(JsMinifier.Minify(sb.Append(code).Append("})(globalThis.BlazorAutoGen ??= {}, {});\n").ToString()), HelperByName.Keys.Append("$report"));
        }

        private static readonly System.Text.RegularExpressions.Regex BigNumber = new(@"(?<![\w$.])BigInt\(([0-9]+)\)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        // The runtime's helpers the code needs, in the runtime's order: those it names, and the helpers those name, and so
        // on; of a class, the members something names. A name in a string or a comment only adds what nobody calls, never
        // leaves anything out.
        internal static IEnumerable<string> HelpersFor(string code)
        {
            var needed = new HashSet<Helper>();
            var members = new HashSet<HelperMember>();
            var named = new HashSet<string>(StringComparer.Ordinal);
            var waiting = new Dictionary<string, List<HelperMember>>(StringComparer.Ordinal); // (by name, those nothing has named yet)
            var pending = new Stack<(IEnumerable<string> Uses, IEnumerable<string> Properties)>();
            pending.Push((Names(code), PropertyNames(code)));
            while (pending.Count > 0)
            {
                var (uses, properties) = pending.Pop();
                foreach (var name in properties)
                {
                    if (!named.Add(name) || !waiting.TryGetValue(name, out var called)) continue;
                    foreach (var m in called) Take(m);
                }
                foreach (var name in uses)
                {
                    if (!HelperByName.TryGetValue(name, out var helper) || !needed.Add(helper)) continue;
                    pending.Push((helper.Uses, helper.Properties));
                    foreach (var m in helper.Members)
                    {
                        if (named.Contains(m.Name)) { Take(m); continue; }
                        if (!waiting.TryGetValue(m.Name, out var list)) waiting[m.Name] = list = new List<HelperMember>();
                        list.Add(m);
                    }
                }
            }
            return Helpers.Where(needed.Contains).Select(h => h.Members.Count == 0 ? h.Code : h.With(members));

            void Take(HelperMember m) { if (members.Add(m)) pending.Push((m.Uses, m.Properties)); }
        }

        // Every name code may ask an object for: a.b, a?.b, { b } = a, and a["b"], where "b" may be anywhere.
        private static readonly System.Text.RegularExpressions.Regex PropertyName =
            new(@"(?:\.\s*|[{,]\s*)([A-Za-z_]\w*)|[""'`]([A-Za-z_]\w*)[""'`]", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        private static IReadOnlyList<string> PropertyNames(string code) =>
            PropertyName.Matches(code).Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Distinct().ToList();

        // $name, not part of a longer name (a$b, $b$c).
        private static readonly System.Text.RegularExpressions.Regex HelperName =
            new(@"(?<![\w$])\$[A-Za-z_][A-Za-z0-9_]*(?![\w$])", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        private static IEnumerable<string> Names(string code) =>
            HelperName.Matches(code).Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).Distinct();

        /// <summary>A top-level statement of the runtime: what it declares and the helpers it names (its members' own apart).</summary>
        internal sealed class Helper
        {
            private readonly IReadOnlyList<(string Text, HelperMember? Member)> _parts;

            public Helper(string code, IReadOnlyList<string> declares)
            {
                (Code, Declares) = (code, declares);
                _parts = Parts(code);
                Members = _parts.Where(p => p.Member is not null).Select(p => p.Member!).ToList();
                var kept = Members.Count == 0 ? code : string.Concat(_parts.Where(p => p.Member is null).Select(p => p.Text));
                (Uses, Properties) = (Names(kept).Where(n => !declares.Contains(n)).ToList(), PropertyNames(kept));
            }

            public string Code { get; }
            public IReadOnlyList<string> Declares { get; }
            public IReadOnlyList<string> Uses { get; }
            public IReadOnlyList<string> Properties { get; }
            public IReadOnlyList<HelperMember> Members { get; }

            /// <summary>The class with these members, and those it always has.</summary>
            public string With(HashSet<HelperMember> members) => string.Concat(_parts.Where(p => p.Member is null || members.Contains(p.Member)).Select(p => p.Text));

            // A class of the runtime by its members, each of which starts a line, two spaces in. What JavaScript itself calls stays.
            private static IReadOnlyList<(string, HelperMember?)> Parts(string code)
            {
                var lines = code.Split('\n');
                var parts = new List<(string, HelperMember?)>();
                if (!lines[0].EndsWith("= class {", StringComparison.Ordinal)) return parts;
                for (var i = 0; i < lines.Length;)
                {
                    var from = i++;
                    var m = MemberStart.Match(lines[from]);
                    if (m.Success) while (i < lines.Length && (lines[i].StartsWith("   ", StringComparison.Ordinal) || lines[i].StartsWith("  }", StringComparison.Ordinal))) i++;
                    var text = string.Join("\n", lines.Skip(from).Take(i - from)) + (i < lines.Length ? "\n" : "");
                    parts.Add((text, m.Success && m.Groups[1].Value is not ("constructor" or "toString" or "toJSON" or "valueOf" or "then") ? new HelperMember(m.Groups[1].Value, Names(text).ToList(), PropertyNames(text)) : null));
                }
                return parts;
            }

            private static readonly System.Text.RegularExpressions.Regex MemberStart = new(@"^  (?:get |set )?([A-Za-z_]\w*)\(", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        }

        /// <summary>A method or property of a class of the runtime, which a script has when something in it has its name.</summary>
        internal sealed class HelperMember
        {
            public HelperMember(string name, IReadOnlyList<string> uses, IReadOnlyList<string> properties) => (Name, Uses, Properties) = (name, uses, properties);
            public string Name { get; }
            public IReadOnlyList<string> Uses { get; }
            public IReadOnlyList<string> Properties { get; }
        }

        // The runtime split into its top-level statements, each starting a line with const or let.
        internal static readonly IReadOnlyList<Helper> Helpers = Split(Runtime);

        private static readonly Dictionary<string, Helper> HelperByName =
            Helpers.SelectMany(h => h.Declares.Select(d => (d, h))).ToDictionary(x => x.d, x => x.h, StringComparer.Ordinal);

        private static IReadOnlyList<Helper> Split(string runtime)
        {
            var lines = runtime.Replace("\r\n", "\n").Split('\n');
            var chunks = new List<StringBuilder>();
            foreach (var line in lines)
            {
                if (line.StartsWith("const $", StringComparison.Ordinal) || line.StartsWith("let $", StringComparison.Ordinal)) chunks.Add(new StringBuilder());
                if (chunks.Count == 0) { if (line.Trim().Length > 0) throw new InvalidOperationException("the runtime starts with: " + line); continue; }
                chunks[chunks.Count - 1].Append(line).Append('\n');
            }
            // Declared: the first name, and any more in the same statement's first line ("const $a = ..., $b = ...").
            var declared = new System.Text.RegularExpressions.Regex(@"^(?:const|let) (\$\w+)|, (\$\w+) = ", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            return chunks.Select(c =>
            {
                var code = c.ToString();
                var first = code.Substring(0, code.IndexOf('\n'));
                var declares = declared.Matches(first).Cast<System.Text.RegularExpressions.Match>()
                    .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToList();
                return new Helper(code, declares);
            }).ToList();
        }

        /// <summary>
        /// The start of what a Js helper returns, up to the method's arguments:
        /// <c>(globalThis.BlazorAutoGen??{...}).$run("Ns.Class","Method"</c>. It goes through <c>$run</c>, which reports
        /// an error instead of leaving it uncaught; and when the script isn't on the page, it says what to add.
        /// </summary>
        public static string Entry(string scriptName, string method) =>
            "(globalThis.BlazorAutoGen??{$run:()=>console.error(" + JsTranslator.Str(MissingScript) + ")}).$run("
            + JsTranslator.Str(scriptName) + "," + JsTranslator.Str(method);

        internal const string MissingScript = "[ClientOnly] The script isn't on this page: add <script src=\"@BlazorAutoGenScripts.Src\"></script> to App.razor.";

        // Where HTML attributes call in. A method that throws, or whose promise fails, goes to BlazorAutoGen.onError(error,
        // "Ns.Class.Method") when the app sets one, and to console.error otherwise: never an uncaught error or an unhandled
        // rejection. Calls between [ClientOnly] methods don't come through here, so their try/catch works as in .NET.
        // A tab left open while the app is updated: an enhanced navigation brings the new page, but the browser runs no script
        // again. So the new script is loaded then, next to the old one ($G is the page's, $B each script's own), and a call
        // finds the version of the class it was made for by the tag it ends with ($G.$at): the new page's calls the new one,
        // and those of WebAssembly components, which run the old app until the page is reloaded, the old one.
        private const string EntryRuntime =
            "const $report = (e, c, m) => {\n" +
            "  const h = $G.onError;\n" +
            "  const log = x => { if (x) console.error(x); console.error(\"[ClientOnly] \" + c + \".\" + m + \" failed:\", e); };\n" +
            "  if (typeof h !== \"function\") return log();\n" +
            "  try { h(e, c + \".\" + m)?.then?.(undefined, log); } catch (x) { log(x); }\n" +
            "};\n" +
            "$G.$run = (c, m, ...a) => {\n" +
            "  const z = a[a.length - 1], v = typeof z === \"string\" && /^\\$v[0-9a-f]{8}$/.test(z) && z, w = v && !$G.$at[v] && $G.$load(v);\n" +
            "  if (w) return w.then(() => $G.$run(c, m, ...a));\n" +
            "  if (v) a.pop();\n" +
            "  const f = ($G.$at[v] ?? $G[c])?.[m];\n" +
            "  if (typeof f !== \"function\") { $report(new Error(c + \".\" + m + \" isn't in the loaded script: reload the page, or check that the server project references the project that declares \" + c + \".\"), c, m); return; }\n" +
            "  try { const r = f(...a); return r != null && typeof r.then === \"function\" ? r.then(undefined, e => $report(e, c, m)) : r; }\n" +
            "  catch (e) { $report(e, c, m); }\n" +
            "};\n" +
            // Loads the page's script tag's script when it isn't the last one loaded; for v, a version nothing loaded has, once.
            // (u: the last one's address, w: the load under way, o: the versions asked for. The page's first script's stays.)
            "$G.$load ??= (d => {\n" +
            "  let t = d?.currentScript, u = t?.src, k = t?.nonce ?? \"\", w, o = {};\n" +
            "  const l = v => {\n" +
            "    if (w) return v ? w : w.then(() => l());\n" +
            "    const s = d?.querySelector('script[src*=\"_blazor-autogen/client.js\"]')?.src;\n" +
            "    if (!s || (v ? o[v] : s === u)) return;\n" +
            "    if (v) o[v] = 1; else o = {};\n" +
            "    return w = new Promise(r => {\n" +
            "      const n = d.createElement(\"script\");\n" +
            "      n.onload = n.onerror = () => r(n.remove()); n.nonce = k; n.src = s; d.head.append(n);\n" +
            "    }).catch(() => { }).then(() => { w = 0; u = s; });\n" +
            "  };\n" +
            "  globalThis.Blazor?.addEventListener?.(\"enhancedload\", () => l());\n" +
            "  return l;\n" +
            "})(globalThis.document);\n";

        // What the translated code calls where an operator alone can't do what .NET does: integer division and remainder
        // (which throw on zero and on int.MinValue / -1), string arguments that .NET refuses when null or empty, and
        // throw as an expression, and the copy C# makes of a struct.
        private const string Runtime =
            "const $throw = e => { throw e; };\n" +
            // string.Join: a null separator is none, null items throw .NET's ArgumentNullException (p: the parameter's name).
            "const $join = (s, v, p, f) => { if (v == null) throw new Error(\"Value cannot be null. (Parameter '\" + p + \"')\"); v = $chars(v); v = [...v]; return (f ? v.map(x => f(x)) : v).join(s ?? \"\"); };\n" +
            // What a catch sees: a null dereference (JavaScript's TypeError on null or undefined, in any engine's words, some
            // of which name the list version's Symbol instead, or throw null) as .NET's NullReferenceException. An error
            // from other JavaScript (JsObject's calls, $ext) keeps its own message ($keep).
            "const $nre = e => e == null || e instanceof TypeError && !e.$$k && /null|undefined|not a function|not iterable|Symbol/.test(e.message) ? new Error(\"Object reference not set to an instance of an object.\") : e;\n" +
            "const $keep = e => { if (e instanceof Error) e.$$k = 1; return e; };\n" +
            // JsObject.Call/Invoke (n: the method's name, null to call o itself): undefined is null, and what the other
            // JavaScript throws keeps its message; a null o is a null dereference.
            "const $ext = (o, n, a) => { if (o == null) throw $nre(); const f = n === null ? o : o[n]; if (typeof f !== \"function\") throw $keep(new TypeError((n ?? \"the value\") + \" is not a function\")); try { return f.apply(n === null ? void 0 : o, a) ?? null; } catch (e) { throw $keep(e); } };\n" +
            "const $extAsync = (o, n, a) => Promise.resolve($ext(o, n, a)).then(v => v ?? null, e => { throw $keep(e); });\n" +
            "const $copy = s => s == null ? s : { ...s };\n" +
            "const $toInt = (x, min, max) => x == null ? x : Number.isNaN(x) ? 0 : Math.min(Math.max(Math.trunc(x), min), max) + 0;\n" +
            "const $text = v => v == null ? \"\" : typeof v === \"number\" ? $num(v) : typeof v === \"boolean\" ? (v ? \"True\" : \"False\") : String(v);\n" +
            "const $int = (a, b) => { if (b === 0) throw new Error(\"Attempted to divide by zero.\"); if (a === -2147483648 && b === -1) throw new Error(\"Arithmetic operation resulted in an overflow.\"); };\n" +
            "const $div = (a, b) => { $int(a, b); return Math.trunc(a / b) + 0; };\n" +
            "const $mod = (a, b) => { $int(a, b); return a % b + 0; };\n" +
            // Indexes and lengths, checked with .NET's exceptions (list: a List<T>'s message, else an array's or a string's).
            "const $range = (i, n, list) => { if (i >= 0 && i < n) return i; throw new Error(list ? \"Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')\" : \"Index was outside the bounds of the array.\"); };\n" +
            // k: 0 an array or a string, 1 a List<T>, 2 an IList<T> (or IReadOnlyList<T>...). Through an interface the
            // message is a list's even for an array, as .NET's is; a write moves the version of a list only (which has one
            // from the start when made here, see $newList), not of an array behind the interface.
            "const $versioned = (a, k) => k === 1 || k === 2 && $ver in a;\n" +
            "const $at = (a, i, k) => a[$range(i, a.length, k)];\n" +
            "const $Ref = class { constructor(a, i, k) { this.a = a; this.i = i; this.k = k; } get v() { return $at(this.a, this.i, this.k); } set v(x) { const a = this.a; $range(this.i, a.length, this.k); if ($versioned(a, this.k)) $bump(a); a[this.i] = x; } };\n" +
            "const $ref = (a, i, k) => new $Ref(a, i, k);\n" +
            // (A null text or list throws first, whatever the arguments: its length is read before they are checked.)
            "const $sub = (s, i, n) => {\n" +
            "  const l = s.length;\n" +
            // A number in a message is in the current culture, as .NET writes it ('−1' in Swedish).
            "  if (i < 0) throw new Error(\"startIndex ('\" + $numI(i) + \"') must be a non-negative value. (Parameter 'startIndex')\\nActual value was \" + $numI(i) + \".\");\n" +
            "  if (i > l) throw new Error(\"startIndex cannot be larger than length of string. (Parameter 'startIndex')\");\n" +
            "  if (n === undefined) return s.substring(i);\n" +
            "  if (n < 0) throw new Error(\"length ('\" + $numI(n) + \"') must be a non-negative value. (Parameter 'length')\\nActual value was \" + $numI(n) + \".\");\n" +
            "  if (i + n > l) throw new Error(\"Index and length must refer to a location within the string. (Parameter 'length')\");\n" +
            "  return s.substr(i, n);\n" +
            "};\n" +
            // A list's version, which every change to it moves, as .NET's List<T> keeps one (a symbol: JSON and spreads
            // leave it out).
            "const $ver = Symbol(\"version\");\n" +
            "const $bump = l => { l[$ver] = (l[$ver] | 0) + 1; return l; };\n" +
            // copy: of a struct item.
            "const $addRange = (l, v, copy) => { if (v?.[$qIs] && !v.$qView && l.length >= 0) { for (const x of v) $bump(l).push(copy ? copy(x) : x); return; } let a = [...$chars(l.length >= 0 && $notNull(v, \"collection\"))]; if (copy) a = a.map(copy); if (a.length) { $bump(l); for (const x of a) l.push(x); } };\n" +
            "const $chars = v => typeof v === \"string\" ? v.split(\"\") : v;\n" +
            // The index is checked first: a call that throws hasn't changed the list.
            "const $removeAt = (l, i) => { $range(i, l.length, 1); $bump(l).splice(i, 1); };\n" +
            // List<T>'s and Array's Find (how: 0), FindLast (1), FindIndex (2) and FindLastIndex (3), from a start for
            // FindIndex; d: the default for none; c: a struct's copy, for the predicate.
            "const $find = (l, f, how, d, c, from) => {\n" +
            "  if (from !== undefined && (from < 0 || from > l.length)) throw new Error(\"Index was out of range. Must be non-negative and less than or equal to the size of the collection. (Parameter 'startIndex')\");\n" +
            "  $notNull(f, \"match\"); const last = how & 1;\n" +
            "  for (let i = last ? l.length - 1 : from ?? 0; last ? i >= 0 : i < l.length; last ? i-- : i++) if (f(c ? c(l[i]) : l[i])) return how & 2 ? i : l[i];\n" +
            "  return how & 2 ? -1 : d;\n" +
            "};\n" +
            "const $findAll = (l, f, c) => { $notNull(f, \"match\"); return l.filter(x => f(c ? c(x) : x)); };\n" +
            "const $trueForAll = (l, f, c) => { $notNull(f, \"match\"); for (let i = 0; i < l.length; i++) if (!f(c ? c(l[i]) : l[i])) return false; return true; };\n" +
            "const $convertAll = (l, f, c) => { $notNull(f, \"converter\"); const r = []; for (let i = 0; i < l.length; i++) r.push(f(c ? c(l[i]) : l[i])); return r; };\n" +
            // RemoveAll by .NET's steps: what the predicate sees of the list as it goes, and the version moved if one went.
            "const $removeAll = (l, f, c) => {\n" +
            "  $notNull(f, \"match\"); const t = x => f(c ? c(x) : x);\n" +
            "  let k = 0; while (k < l.length && !t(l[k])) k++;\n" +
            "  if (k >= l.length) return 0;\n" +
            "  let i = k + 1;\n" +
            "  while (i < l.length) { while (i < l.length && t(l[i])) i++; if (i < l.length) l[k++] = l[i++]; }\n" +
            "  const n = l.length - k; $bump(l).length = k; return n;\n" +
            "};\n" +
            "const $forEach = (l, f, c) => { $notNull(f, \"action\"); const v = l[$ver]; for (let i = 0; i < l.length; i++) { if (l[$ver] !== v) break; f(c ? c(l[i]) : l[i]); } if (l[$ver] !== v) throw new Error(\"Collection was modified; enumeration operation may not execute.\"); };\n" +
            "const $rangeArgs = (l, i, n, of) => { if (i < 0) throw new Error(\"Non-negative number required. (Parameter 'index')\"); if (n < 0) throw new Error(\"Non-negative number required. (Parameter '\" + (of ?? \"count\") + \"')\"); if (l.length - i < n) throw new Error(\"Offset and length were out of bounds for the array or count is greater than the number of elements from index to the end of the source collection.\"); };\n" +
            "const $getRange = (l, i, n) => { $rangeArgs(l, i, n); return $newList(l.slice(i, i + n)); };\n" +
            "const $removeRange = (l, i, n) => { $rangeArgs(l, i, n); if (n > 0) $bump(l).splice(i, n); };\n" +
            // A list or an array is inserted at once, a query item by item (as .NET's InsertRange does an ICollection<T>, or not).
            "const $insertRange = (l, i, v, copy) => {\n" +
            "  $notNull(v, \"collection\");\n" +
            "  if (i < 0 || i > l.length) throw new Error(\"Index was out of range. Must be non-negative and less than or equal to the size of the collection. (Parameter 'index')\");\n" +
            "  if (Array.isArray(v)) { let a = [...v]; if (copy) a = a.map(copy); if (a.length) $bump(l).splice(i, 0, ...a); }\n" +
            "  else for (const x of $chars(v)) $insert(l, i++, copy ? copy(x) : x);\n" +
            "};\n" +
            "const $lastIndexOf = (a, x) => { for (let i = a.length - 1; i >= 0; i--) if (a[i] === x || a[i] !== a[i] && x !== x) return i; return -1; };\n" +
            // a[^i]: from the end; a[i..j] of a string (0, as Substring), an array (1) or a list (2, as GetRange).
            "const $fromEnd = (a, i, k) => a[$range(a.length - i, a.length, k)];\n" +
            "const $slice = (a, i, ie, j, je, k) => {\n" +
            "  const n = a.length; if (ie) i = n - i; if (je) j = n - j;\n" +
            "  if (k === 0) return $sub(a, i, j - i);\n" +
            "  if (k === 2) return $getRange(a, i, j - i);\n" +
            "  if (j < 0 || j > n || i < 0 || i > j) throw new Error(\"Specified argument was out of the range of valid values. (Parameter 'length')\");\n" +
            "  return a.slice(i, j);\n" +
            "};\n" +
            "const $wi = (l, i, k) => { $range(i, l.length, k); if ($versioned(l, k)) $bump(l); return i; };\n" +
            // a[i] = x: the array, the index and x are evaluated, then the array and the index checked, as .NET does.
            "const $set = (a, i, k, x) => { $range(i, a.length, k); if ($versioned(a, k)) $bump(a); return a[i] = x; };\n" +
            // A data type's = Guid.NewGuid() and = DateTime.UtcNow. (crypto.randomUUID needs HTTPS, getRandomValues doesn't.)
            "const $newGuid = () => \"10000000-1000-4000-8000-100000000000\".replace(/[018]/g, c => (c ^ crypto.getRandomValues(new Uint8Array(1))[0] & 15 >> c / 4).toString(16));\n" +
            // The element of an array, read when called: a[i].X = F() writes what a[i] is once F has run.
            "const $slot = (a, i) => { $range(i, a.length); return () => a[i]; };\n" +
            "const $newList = a => { if (!($ver in a)) a[$ver] = 0; return a; };\n" +
            // JSON read: the value once shape has made it what System.Text.Json makes (see JsTranslator.JsonShape).
            "const $json = (p, shape) => p.then(v => shape(v, \"$\"));\n" +
            // A JSON value checked against its .NET type, as System.Text.Json reads it: k is i(nteger, with its range),
            // e(num, a number in its underlying range), d(ouble), f(loat), m (decimal), b(ool), s(tring), c(har), o(bject), l(ist or
            // array). A number may come as a string ("5", "+5", "1e3", "NaN"), not with spaces. Null and undefined pass.
            // (Three helpers, by kind, so a script carries only the ones its types need.)
            // An unsigned integer (u) has no sign, not even "-0"; a number from a string must be finite ("1e400" isn't a
            // double). A string (s, c) can't hold half a surrogate pair.
            "const $jvInt = (v, k, type, path, min = -2147483648, max = 2147483647) => {\n" +
            "  if (v == null) return v;\n" +
            "  if (typeof v === \"string\" && k !== \"e\") { if (!(k === \"u\" ? /^\\d+$/ : /^[+-]?\\d+$/).test(v)) throw $jsonNull(type, path); v = Number(v); }\n" +
            "  if (typeof v !== \"number\" || !Number.isInteger(v) || v < min || v > max || !min && Object.is(v, -0)) throw $jsonNull(type, path);\n" +
            "  return v + 0;\n" +
            "};\n" +
            "const $jvReal = (v, k, type, path) => {\n" +
            "  if (v == null) return v;\n" +
            "  const s = typeof v === \"string\";\n" +
            "  if (s) { if (!/^([+-]?(\\d+\\.?\\d*|\\.\\d+)([eE][+-]?\\d+)?|NaN|-?Infinity)$/.test(v)) throw $jsonNull(type, path); }\n" +
            "  else if (typeof v !== \"number\") throw $jsonNull(type, path);\n" +
            "  const n = k === \"f\" ? Math.fround(Number(v)) : Number(v);\n" +
            "  if (k === \"m\" ? !(Math.abs(n) <= 79228162514264337593543950335) : s && !Number.isFinite(n) && /\\d/.test(v)) throw $jsonNull(type, path);\n" +
            "  return n;\n" +
            "};\n" +
            // A Guid: its "D" form only, in either case, written in lower case.
            "const $jvGuid = (v, k, type, path) => { if (v == null) return v; if (typeof v !== \"string\" || !/^[\\da-f]{8}(-[\\da-f]{4}){3}-[\\da-f]{12}$/i.test(v)) throw $jsonNull(type, path); return v.toLowerCase(); };\n" +
            "const $jv = (v, k, type, path) => {\n" +
            "  if (v == null) return v;\n" +
            "  const ok = k === \"b\" ? typeof v === \"boolean\" : k === \"s\" || k === \"c\" ? typeof v === \"string\" && (k === \"s\" || v.length === 1)\n" +
            "      && !/[\\ud800-\\udbff](?![\\udc00-\\udfff])|(^|[^\\ud800-\\udbff])[\\udc00-\\udfff]/.test(v)\n" +
            "    : k === \"l\" ? Array.isArray(v) : typeof v === \"object\" && !Array.isArray(v);\n" +
            "  if (!ok) throw $jsonNull(type, path);\n" +
            "  return v;\n" +
            "};\n" +
            // A JSON object as .NET reads a data type (see JsTranslator.JsonShape). props: [name, read, 1 for a constructor
            // parameter]. Names match as fold folds them (ASCII ones as .NET's OrdinalIgnoreCase does, $fa; others with
            // the invariant upper case, $ci); the last of a name wins, each one read. The constructor's parameters are read
            // first, then the object is made (make), then the others are read and set; a missing required one throws.
            "const $fa = k => /^[\\x00-\\x7f]*$/.test(k) ? k.toUpperCase() : k;\n" +
            "const $pk = k => /[. '\\/\"\\[\\]()\\t\\n\\r\\f\\b\\\\\\u0085\\u2028\\u2029]/.test(k) ? \"['\" + k + \"']\" : \".\" + k;\n" +
            // (Made once per type: the names, and each key's folded form, are looked up, not recomputed.) A missing
            // required property throws before a constructor with parameters runs, and after a parameterless one.
            "const $obj = (fold, props, make, type, req) => {\n" +
            "  const at = new Map(props.map(x => [fold(x[3] ?? x[0]), x])), params = props.some(x => x[2]), folded = new Map();\n" +
            "  const find = k => { let u = folded.get(k); if (u === undefined) { if (folded.size > 4096) folded.clear(); folded.set(k, u = fold(k)); } return at.get(u); };\n" +
            "  return (v, p) => {\n" +
            "    if (v == null) return v;\n" +
            "    const keys = Object.keys(v), j = Object.create(null);\n" +
            "    const read = ph => { for (const k of keys) { const x = find(k); if (x && (x[2] | 0) === ph) j[x[0]] = x[1] ? x[1](v[k], p + $pk(k)) : v[k]; } };\n" +
            "    const check = () => { if (req) $required(new Set(keys.map(k => { const x = find(k); return x && (x[3] ?? x[0]); })), type, req); };\n" +
            "    read(1);\n" +
            "    if (params) check();\n" +
            "    const o = make(j);\n" +
            "    read(0);\n" +
            "    for (const k of keys) { const x = find(k); if (x && !x[2]) o[x[0]] = j[x[0]]; }\n" +
            "    if (!params) check();\n" +
            "    return o;\n" +
            "  };\n" +
            "};\n" +
            // A read (value, path) of a JSON value as .NET reads a type: null, where it can't hold one, throws; check
            // ($jvInt, $jvReal, $jv) checks its kind; inner reads what's inside.
            "const $rd = (check, k, type, n, inner, min, max) => (x, q) => { if (x === null && !n) throw $jsonNull(type, q); if (check) x = check(x, k, type, q, min, max); return inner ? inner(x, q) : x; };\n" +
            // A JSON array's items as .NET reads them (read), a list's with a version (l).
            "const $items = (read, l) => (v, p) => { if (Array.isArray(v)) { if (l) $newList(v); if (read) v.forEach((x, i) => { v[i] = read(x, p + \"[\" + i + \"]\"); }); } return v; };\n" +
            // What .NET writes (see JsTranslator.JsonWrite): props [name, write, skip (1: when null; or a test for the default)].
            "const $out = (v, props) => { if (v == null) return v; const o = {}; for (const [k, w, c, g] of props) { const x = g ? g(v) : v[k]; if (c === 1 ? x == null : c && c(x)) continue; o[k] = w ? w(x) : x; } return o; };\n" +
            "const $fin = x => { if (x != null && !Number.isFinite(x)) throw new Error(\".NET number values such as positive and negative infinity cannot be written as valid JSON. To make it work when using 'JsonSerializer', consider specifying 'JsonNumberHandling.AllowNamedFloatingPointLiterals' (see https://learn.microsoft.com/dotnet/api/system.text.json.serialization.jsonnumberhandling).\"); return x; };\n" +
            // .NET writes half a surrogate pair as U+FFFD.
            "const $wstr = s => s == null ? s : s.replace(/[\\ud800-\\udbff][\\udc00-\\udfff]|[\\ud800-\\udfff]/g, m => m[1] ? m : \"\\ufffd\");\n" +
            "const $f32 = x => { if ($fin(x) == null) return x; const a = $short(Math.abs(Math.fround(x))); return x < 0 ? -a : a; };\n" +
            "const $jsonNull = (type, path) => new Error(\"The JSON value could not be converted to \" + type + \". Path: \" + path + \".\");\n" +
            "const $required = (seen, type, keys) => { const missing = keys.filter(k => !seen.has(k)); if (missing.length) throw new Error(\"JSON deserialization for type '\" + type + \"' was missing required properties including: \" + missing.map(k => \"'\" + k + \"'\").join(\", \") + \".\"); };\n" +
            "const $remove = (l, x) => { const i = $indexOf(l, x); if (i >= 0) $bump(l).splice(i, 1); return i >= 0; };\n" +
            // CompareTo of numbers and bools, and Sort()'s order: null first, then NaN.
            "const $compare = (a, b) => a == null || b == null ? (b == null) - (a == null) : a < b ? -1 : a > b ? 1 : a === b ? 0 : (b !== b) - (a !== a);\n" +
            // string.CompareOrdinal, and string.Compare ignoring case (ci): the first difference, or of the lengths.
            "const $ordinal = (a, b, ci) => {\n" +
            "  if (a == null || b == null) return (b == null) - (a == null);\n" +
            "  if (ci) { a = $ci(a); b = $ci(b); }\n" +
            "  const n = Math.min(a.length, b.length), at = (s, i) => s.charCodeAt(i) || 0, pair = (s, i) => s.codePointAt(i) > 0xffff;\n" +
            "  for (let i = 0; i < n; i++) if (a[i] !== b[i] || ci && pair(a, i) !== pair(b, i)) return ci && pair(a, i) !== pair(b, i) ? (pair(a, i) ? 1 : -1) : at(a, i) - at(b, i);\n" +
            // (.NET reads two chars at a time, the \0 after an odd length too: "a" and "ab" differ by -98, "ab" and "abc" by -1.)
            "  return !ci && (n % 2 || !n) && at(a, n) - at(b, n) || a.length - b.length;\n" +
            "};\n" +
            // List.Sort, step by step as .NET's: it isn't stable, and items that compare equal must end up in the same order.
            // (ArraySortHelper<T>: insertion sort up to 16, else quicksort by a median of three, else heapsort.)
            // (double and float without a comparer: .NET first moves the NaNs to the front, swapping, then sorts the rest,
            // which orders 0 and -0 its own way.)
            "const $sort = (l, compare, type, array, nans, from = 0, count = l.length) => {\n" +
            "  const wrong = () => $ex(\"ArgumentException\", new Error(\"Unable to sort because the IComparer.Compare() method returns inconsistent results. Either a value does not compare equal to itself, or one value repeatedly compared to another value yields different results. IComparer: 'System.Comparison`1[\" + type + \"]'.\"));\n" +
            "  const c = (a, b) => { try { return compare(a, b); } catch (e) { throw e?.message === \"Index was outside the bounds of the array.\" ? wrong() : $uncompared(e); } };\n" +
            "  const swap = (i, j) => { const t = l[i]; l[i] = l[j]; l[j] = t; }, order = (i, j) => { if (c(l[i], l[j]) > 0) swap(i, j); };\n" +
            "  const heap = (o, n) => {\n" +
            "    const down = (i, n) => {\n" +
            "      const d = l[o + i - 1];\n" +
            "      while (i <= n >> 1) { let k = 2 * i; if (k < n && c(l[o + k - 1], l[o + k]) < 0) k++; if (!(c(d, l[o + k - 1]) < 0)) break; l[o + i - 1] = l[o + k - 1]; i = k; }\n" +
            "      l[o + i - 1] = d;\n" +
            "    };\n" +
            "    for (let i = n >> 1; i >= 1; i--) down(i, n);\n" +
            "    for (let i = n; i > 1; i--) { swap(o, o + i - 1); down(1, i - 1); }\n" +
            "  };\n" +
            "  const intro = (o, n, depth) => {\n" +
            "    while (n > 1) {\n" +
            "      if (n === 2) { order(o, o + 1); return; }\n" +
            "      if (n === 3) { order(o, o + 1); order(o, o + 2); order(o + 1, o + 2); return; }\n" +
            "      if (n <= 16) { for (let i = o; i < o + n - 1; i++) { const t = l[i + 1]; let j = i; while (j >= o && c(t, l[j]) < 0) { l[j + 1] = l[j]; j--; } l[j + 1] = t; } return; }\n" +
            "      if (depth-- === 0) { heap(o, n); return; }\n" +
            "      const hi = o + n - 1, m = o + (n - 1 >> 1);\n" +
            "      order(o, m); order(o, hi); order(m, hi);\n" +
            "      const p = l[m]; swap(m, hi - 1);\n" +
            "      let a = o, b = hi - 1;\n" +
            "      while (a < b) {\n" +
            "        do { if (++a > hi) throw wrong(); } while (c(l[a], p) < 0);\n" +
            "        do { if (--b < o) throw wrong(); } while (c(p, l[b]) < 0);\n" +
            "        if (a >= b) break;\n" +
            "        swap(a, b);\n" +
            "      }\n" +
            "      if (a !== hi - 1) swap(a, hi - 1);\n" +
            "      intro(a + 1, o + n - a - 1, depth);\n" +
            "      n = a - o;\n" +
            "    }\n" +
            "  };\n" +
            "  let o = from; const end = from + count;\n" +
            "  if (nans && count > 1) for (let i = from; i < end; i++) if (l[i] !== l[i]) swap(o++, i);\n" +
            "  intro(o, end - o, 2 * (32 - Math.clz32(end - o)));\n" +
            "  if (!array) $bump(l); // (an array has no version: a foreach over it carries on)\n" +
            "};\n" +
            "const $grows = (l, clears) => { if (l[$ro]) $readOnly(); if ($ver in l) return l; throw $ex(\"NotSupportedException\", new Error(clears ? \"Collection is read-only.\" : \"Collection was of a fixed size.\")); };\n" +
            // list.AsReadOnly(): the list as it is at each time, which can't be changed through it. (What it says of itself, by symbols, is its own.)
            "const $ro = Symbol(\"read-only\"), $readOnly = () => { throw $ex(\"NotSupportedException\", new Error(\"Collection is read-only.\")); };\n" +
            "const $roOf = l => { $self(l); const own = { [$ro]: 1 }; return new Proxy(l, { get: (t, k) => k in own && typeof k === \"symbol\" ? own[k] : t[k], has: (t, k) => k in t || typeof k === \"symbol\" && k in own, set: (t, k, v) => { if (typeof k !== \"symbol\") $readOnly(); own[k] = v; return true; }, deleteProperty: $readOnly }); };\n" +
            // Which object a collection is, where empty arrays are one in .NET ([], Array.Empty<T>(), an empty ToArray()).
            "const $eid = o => Array.isArray(o) && !o.length && !($ver in o) && !o[$ro] ? -1 : typeof o === \"object\" ? $id(o) : o;\n" +
            "const $turnPart = (l, i, n) => { $rangeArgs(l, i, n, \"length\"); for (let j = i + n - 1; i < j; i++, j--) [l[i], l[j]] = [l[j], l[i]]; };\n" +
            "const $noView = v => { throw $ex(\"NotSupportedException\", new Error(\"Mutating a \" + v.view + \" collection derived from a dictionary is not allowed.\")); };\n" +
            "const $sortPart = (l, i, n, compare, nans) => { $rangeArgs(l, i, n, $ver in l ? \"count\" : \"length\"); if (n > 1) $sort(l, compare, undefined, true, nans, i, n); if ($ver in l) $bump(l); };\n" +
            "const $insert = (l, i, x) => { if (!(i <= l.length && i >= 0)) throw new Error(\"Index must be within the bounds of the List. (Parameter 'index')\"); $bump(l).splice(i, 0, x); };\n" +
            "const $cap = n => { if (n < 0) throw new Error(\"Non-negative number required. (Parameter 'capacity')\"); };\n" +
            "const $hashCap = n => ($cap(n), n);\n" +
            "const $newArray = (n, f) => { if (n < 0) throw new Error(\"Arithmetic operation resulted in an overflow.\"); return Array.from(Array(n), f); };\n" +
            // A list's items, throwing as .NET's enumerator does when the list is changed meanwhile (its version or length).
            "const $each = l => !Array.isArray(l) ? l : { [Symbol.iterator]() {\n" +
            "  let i = 0; const n = l.length, v = l[$ver];\n" +
            "  return { next() {\n" +
            "    if (l.length !== n || l[$ver] !== v) throw new Error(\"Collection was modified; enumeration operation may not execute.\");\n" +
            "    return i < n ? { value: l[i++], done: false } : { value: undefined, done: true };\n" +
            "  } };\n" +
            "} };\n" +
            // LINQ (System.Linq.Enumerable), as .NET runs it: the operators that return a sequence are lazy, and run their source again each time they are enumerated (a list changed meanwhile is read as it is then, and one changed while it's enumerated throws: $each); the others run at once. Null arguments throw as .NET's do, eagerly, named as .NET names them. A string's items are its UTF-16 chars.
            "const $qEnd = { value: undefined, done: true };\n" +
            "const $qSrc = (s, p) => $chars($notNull(s, p ?? \"source\"));\n" +
            // ($qIs marks a query: given to a browser API, $qJs makes it an array.)
            "const $qIs = Symbol(\"query\");\n" +
            "const $qLazy = f => ({ [Symbol.iterator]: f, [$qIs]: 1 });\n" +
            // An operator over one source: f is given the source's iterator, once per enumeration, and returns next().
            "const $qPipe = (s, f) => $qLazy(() => { const it = $each(s)[Symbol.iterator](); return $qOpen([it], f(it)); });\n" +
            // An operator's iterator over others: it ends them when it ends, stops or throws, as .NET disposes them. (A list's has no
            // end, nor what reads one: nothing is added there. any: one that has may come later.)
            "const $qOpen = (its, next, any) => {\n" +
            "  if (!any && !its.some(i => i.return)) return { next };\n" +
            "  const end = () => { for (const i of its.splice(0)) i?.return?.(); };\n" +
            "  return { next() { let r; if (!its.length) return $qEnd; try { r = next(); } catch (e) { end(); throw e; } if (r.done) end(); return r; }, return(v) { end(); return { value: v, done: true }; } };\n" +
            "};\n" +
            "const $qIter = s => $each(s)[Symbol.iterator]();\n" +
            "const $qWhere = (s, f) => { s = $qSrc(s); $notNull(f, \"predicate\"); return $qPipe(s, it => { let i = 0; return () => { for (let r; !(r = it.next()).done;) if (f(r.value, i++)) return r; return $qEnd; }; }); };\n" +
            // (Select of a list, or of a part of one, keeps a part: Skip and Take of it read the list by index, as .NET's do; not
            // Select with an index, which .NET reads as a sequence.)
            "const $qSelect = (s, f, indexed) => { const p = !indexed && ($qView($notNull(s, \"source\")) ?? s.$qPart); s = $chars(s); $notNull(f, \"selector\"); const o = $qPipe(s, it => { let i = 0; return () => { const r = it.next(); return r.done ? $qEnd : { value: f(r.value, i++), done: false }; }; }); if (p) o.$qPart = { n: p.n, at: i => f(p.at(i), i) }; return o; };\n" +
            // g: SelectMany's resultSelector, when given.
            "const $qSelectMany = (s, f, g) => {\n" +
            "  s = $qSrc(s); $notNull(f, g === undefined ? \"selector\" : \"collectionSelector\"); if (g !== undefined) $notNull(g, \"resultSelector\");\n" +
            "  return $qLazy(() => { let i = 0, x, inner = null; const it = $qIter(s), its = [it]; return $qOpen(its, () => { for (;;) {\n" +
            "    if (inner) { const r = inner.next(); if (!r.done) return g === undefined ? r : { value: g(x, r.value), done: false }; inner = null; its.shift(); }\n" +
            "    const o = it.next(); if (o.done) return $qEnd; x = o.value; its.unshift(inner = $qIter($chars(f(x, i++))));\n" +
            "  } }, 1); });\n" +
            "};\n" +
            // What .NET reads as a list (IList<T>): an array, a List<T>, and Range, Repeat, and Skip and Take of one. Its count and items,
            // read when asked: Skip and Take of one read it by index, as it is then, without the version check (.NET's ListPartition),
            // and Last looks for its last match from its end. (Not a string: .NET reads one as a sequence.)
            "const $qView = s => Array.isArray(s) ? { n: () => s.length, at: i => s[i] } : s.$qView;\n" +
            "const $qViewed = (v, part) => { const o = $qLazy(() => { let i = 0; return { next: () => i < v.n() ? { value: v.at(i++), done: false } : $qEnd }; }); if (part) o.$qPart = v; else o.$qView = v; return o; };\n" +
            "const $qTake = (s, n) => { const l = $qView($notNull(s, \"source\")), v = l ?? s.$qPart; if (v) return $qViewed({ n: () => Math.max(0, Math.min(v.n(), n)), at: v.at }, !l); s = $chars(s.$qSome?.() ?? s); return $qPipe(s, it => { let k = n; return () => k-- > 0 ? it.next() : $qEnd; }); };\n" +
            "const $qSkip = (s, n) => { const l = $qView($notNull(s, \"source\")), v = l ?? s.$qPart; if (v) { const k = Math.max(n, 0); return $qViewed({ n: () => Math.max(0, v.n() - k), at: i => v.at(i + k) }, !l); } s = $chars(s.$qSome?.() ?? s); return $qPipe(s, it => { let k = n; return () => { for (; k > 0; k--) if (it.next().done) { k = 0; return $qEnd; } return it.next(); }; }); };\n" +
            "const $qTakeWhile = (s, f) => { s = $qSrc(s); $notNull(f, \"predicate\"); return $qPipe(s, it => { let i = 0, on = true; return () => { if (!on) return $qEnd; const r = it.next(); if (r.done || !f(r.value, i++)) { on = false; return $qEnd; } return r; }; }); };\n" +
            "const $qSkipWhile = (s, f) => { s = $qSrc(s); $notNull(f, \"predicate\"); return $qPipe(s, it => { let i = 0, on = true; return () => { for (let r; !(r = it.next()).done;) { if (on && f(r.value, i++)) continue; on = false; return r; } return $qEnd; }; }); };\n" +
            "const $qConcat = (s, t) => {\n" +
            "  s = $qSrc(s, \"first\"); t = $qSrc(t, \"second\");\n" +
            "  return $qLazy(() => { const its = [$qIter(s)]; let second = false; return $qOpen(its, () => { for (;;) { const r = its[0].next(); if (!r.done || second) return r; second = true; its[0] = $qIter(t); } }, 1); });\n" +
            "};\n" +
            "const $qAppend = (s, x, before) => { s = $qSrc(s); if (before) return $qConcat([x], s); const o = $qConcat(s, [x]); o.$qTail = [x]; return o; };\n" +
            // Equal as .NET's default equality has it for the items allowed here: NaN equals NaN, null equals a missing value. key: OrdinalIgnoreCase's.
            "const $qSame = (a, b) => a === b || a !== a && b !== b || a == null && b == null;\n" +
            "const $qKey = (x, key) => x == null ? null : key ? key(x) : x;\n" +
            "const $qDistinct = (s, key) => { s = $qSrc(s); return $qPipe(s, it => { const seen = new Set(); return () => { for (let r; !(r = it.next()).done;) { const k = $qKey(r.value, key); if (!seen.has(k)) { seen.add(k); return r; } } return $qEnd; }; }); };\n" +
            "const $qReverse = s => { s = $qSrc(s); return $qLazy(() => [...$each(s)].reverse()[Symbol.iterator]()); };\n" +
            // d: [the default].
            "const $qDefaultIfEmpty = (s, d) => { s = $qSrc(s); return $qLazy(() => { const it = $qIter(s); let first = true, end; return $qOpen([it], () => { if (end) return $qEnd; const r = it.next(); if (first) { first = false; if (r.done) { end = 1; return { value: d[0], done: false }; } } return r; }); }); };\n" +
            // OrderBy and ThenBy: stable, each key computed once per item (the first key's for all items, then the next's), as .NET does. keys: [selector, descending, compare].
            "const $qCompareKeys = (keys, a, b) => { for (let j = 0; j < keys.length; j++) { const c = keys[j][2](a[j], b[j]); if (c) return keys[j][1] ? -c : c; } return 0; };\n" +
            "const $qSorted = (s, keys, some) => {\n" +
            "  const o = $qLazy(() => {\n" +
            // ($qSome: for some of its items, where .NET doesn't sort them all, and what a comparison throws isn't inside another exception.)
            // (.NET asks one item for its key only where it's read as a sequence.)
            "    const a = [...$each(s)], ks = keys.map(k => a.map(x => k[0](x))), ix = a.map((_, i) => i);\n" +
            "    try { ix.sort((x, y) => $qCompareKeys(keys, ks.map(k => k[x]), ks.map(k => k[y])) || x - y); } catch (e) { throw some ? e : $uncompared(e); }\n" +
            "    return ix.map(i => a[i])[Symbol.iterator]();\n" +
            "  });\n" +
            "  o.$qSource = s; o.$qKeys = keys; o.$qSome = () => $qSorted(s, keys, 1); return o;\n" +
            "};\n" +
            "const $qOrderBy = (s, f, desc, c) => $qSorted($qSrc(s), [[$notNull(f, \"keySelector\"), desc, c ?? $compare]]);\n" +
            "const $qThenBy = (o, f, desc, c) => $qSorted($notNull(o, \"source\").$qSource, [...o.$qKeys, [$notNull(f, \"keySelector\"), desc, c ?? $compare]]);\n" +
            "const $qToArray = s => { s = $qSrc(s); if (s.$qKeys) { const a = [...$each(s.$qSource)]; if (a.length < 2) return a; s = $qSorted(a, s.$qKeys); } return [...$each(s)]; };\n" +
            "const $qToList = s => $newList($qToArray(s));\n" +
            "const $qCount = (s, f) => { s = $qSrc(s); if (!f && s.$qKeys) s = s.$qSource; if (f === undefined && Array.isArray(s)) return s.length; if (f !== undefined) $notNull(f, \"predicate\"); let n = 0; for (const x of $each(s)) if (f === undefined || f(x)) n++; return n; };\n" +
            "const $qAny = (s, f) => { s = $qSrc(s); if (!f && s.$qKeys) s = s.$qSource; if (f !== undefined) $notNull(f, \"predicate\"); for (const x of $each(s)) if (f === undefined || f(x)) return true; return false; };\n" +
            "const $qAll = (s, f) => { s = $qSrc(s); $notNull(f, \"predicate\"); for (const x of $each(s)) if (!f(x)) return false; return true; };\n" +
            "const $qContains = (s, v, key, own) => { s = $qSrc(s); if (own && s.has && (s.s || !(s instanceof $Hash))) return s.has(v); v = $qKey(v, key); for (const x of $each(s)) if ($qSame($qKey(x, key), v)) return true; return false; };\n" +
            "const $qSequenceEqual = (s, t, key) => {\n" +
            "  s = $qSrc(s, \"first\"); t = $qSrc(t, \"second\");\n" +
            "  if (Array.isArray(s) && Array.isArray(t) && s.length !== t.length) return false;\n" +
            "  const a = $qIter(s), b = $qIter(t);\n" +
            "  try { for (;;) { const x = a.next(), y = b.next(); if (x.done || y.done) return x.done && y.done; if (!$qSame($qKey(x.value, key), $qKey(y.value, key))) return false; } } finally { b.return?.(); a.return?.(); }\n" +
            "};\n" +
            // MemoryExtensions' searches of a span (an array, or a string's chars): how 0 IndexOf, 1 LastIndexOf, 2 StartsWith,
            // 3 EndsWith, of an item or (seq) of a run of items, found as Contains finds them.
            "const $qFind = (s, v, how, seq, key) => {\n" +
            "  const items = x => (typeof x === \"string\" ? x.split(\"\") : x).map(y => $qKey(y, key));\n" +
            "  const a = items(s), b = seq ? items(v) : [$qKey(v, key)], at = i => b.every((x, j) => $qSame(a[i + j], x));\n" +
            "  if (how > 1) return b.length <= a.length && at(how === 2 ? 0 : a.length - b.length);\n" +
            "  if (how === 0) { for (let i = 0; i + b.length <= a.length; i++) if (at(i)) return i; return -1; }\n" +
            "  for (let i = a.length - b.length; i >= 0; i--) if (at(i)) return i;\n" +
            "  return -1;\n" +
            "};\n" +
            // First, Last, Single and their OrDefault: f the predicate (undefined: none), d [the default] (undefined: throw).
            "const $qNone = (f, d) => { if (d) return d[0]; throw new Error(f === undefined ? \"Sequence contains no elements\" : \"Sequence contains no matching element\"); };\n" +
            "const $qFirst = (s, f, d) => { s = $qSrc(s); if (f !== undefined) $notNull(f, \"predicate\"); for (const x of $each(s.$qSome?.() ?? s)) if (f === undefined || f(x)) return x; return $qNone(f, d); };\n" +
            // (A list's last match is looked for from its end, as .NET does, a string's from its start, and a sorted query's in its
            // source's order, keeping the last of the greatest.)
            "const $qLast = (s, f, d) => {\n" +
            "  const v = $qView($notNull(s, \"source\")); if (f !== undefined) $notNull(f, \"predicate\");\n" +
            "  if (v) { for (let i = v.n() - 1; i >= 0; i--) { const x = v.at(i); if (f === undefined || f(x)) return x; } return $qNone(f, d); }\n" +
            "  if (s.$qKeys) { let found = false, m, mk; for (const x of $each(s.$qSource)) if (f === undefined || f(x)) { const k = s.$qKeys.map(q => q[0](x)); if (!found || $qCompareKeys(s.$qKeys, k, mk) >= 0) { found = true; m = x; mk = k; } } return found ? m : $qNone(f, d); }\n" +
            "  if (s.$qTail && f === undefined) return s.$qTail[0]; s = $chars(s);\n" +
            "  let found = false, m; for (const x of $each(s)) if (f === undefined || f(x)) { found = true; m = x; } return found ? m : $qNone(f, d);\n" +
            "};\n" +
            "const $qSingle = (s, f, d) => {\n" +
            "  s = $qSrc(s); if (f !== undefined) $notNull(f, \"predicate\");\n" +
            "  let found = false, v;\n" +
            "  for (const x of $each(s)) if (f === undefined || f(x)) { if (found) throw new Error(f === undefined ? \"Sequence contains more than one element\" : \"Sequence contains more than one matching element\"); found = true; v = x; }\n" +
            "  return found ? v : $qNone(f, d);\n" +
            "};\n" +
            // An array's or a list's index is checked as its indexer checks it; another sequence's as Enumerable's own.
            "const $qElementAt = (s, i, d) => {\n" +
            "  const listed = Array.isArray($notNull(s, \"source\")); s = $chars(s.$qSome?.() ?? s);\n" +
            "  if (listed) { if (i >= 0 && i < s.length) return s[i]; if (d) return d[0]; throw new Error(\"Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')\"); }\n" +
            "  if (i >= 0) for (const x of $each(s)) if (i-- === 0) return x;\n" +
            "  if (d) return d[0]; throw new Error(\"Specified argument was out of the range of valid values. (Parameter 'index')\");\n" +
            "};\n" +
            // Sum and Average: kind 1 int (checked: an overflow throws), 2 float (added as doubles, then rounded), else double. Nulls are left out.
            "const $qSum = (s, f, kind) => {\n" +
            "  s = $qSrc(s); if (f !== undefined) $notNull(f, \"selector\");\n" +
            "  let t = 0;\n" +
            "  for (const x of $each(s)) { const v = f === undefined ? x : f(x); if (v == null) continue; t += v; if (kind === 1 && (t > 2147483647 || t < -2147483648)) throw new Error(\"Arithmetic operation resulted in an overflow.\"); }\n" +
            "  return kind === 2 ? Math.fround(t) : t;\n" +
            "};\n" +
            "const $qAverage = (s, f, kind, nullable) => {\n" +
            "  s = $qSrc(s); if (f !== undefined) $notNull(f, \"selector\");\n" +
            "  let t = 0, n = 0;\n" +
            "  for (const x of $each(s)) { const v = f === undefined ? x : f(x); if (v == null) continue; t += v; n++; }\n" +
            "  if (!n) { if (nullable) return null; throw new Error(\"Sequence contains no elements\"); }\n" +
            "  return kind === 2 ? Math.fround(t / n) : t / n;\n" +
            "};\n" +
            // Min and Max by $compare (or the comparer passed): NaN below every number (Min returns at the first), nulls left out.
            "const $qMinMax = (s, f, max, nullable, c = $compare) => {\n" +
            "  s = $qSrc(s); if (f !== undefined) $notNull(f, \"selector\");\n" +
            "  let found = false, m;\n" +
            "  for (const x of $each(s)) {\n" +
            "    const v = f === undefined ? x : f(x);\n" +
            "    if (v == null && nullable) continue;\n" +
            "    if (!max && v !== v) return v;\n" +
            "    if (!found || (max ? c(v, m) > 0 : c(v, m) < 0)) { found = true; m = v; }\n" +
            "  }\n" +
            "  if (found) return m; if (nullable) return null; throw new Error(\"Sequence contains no elements\");\n" +
            "};\n" +
            // A [Flags] enum's value as .NET writes it: its name, or its flags' names from the largest down, written smallest first; a
            // number when they don't make it up.
            "const $flags = (v, ns, vs) => { let i = vs.indexOf(v); if (i >= 0) return ns[i]; let r = v; const out = []; for (i = vs.length - 1; i >= 0 && r; i--) if (vs[i] && (typeof r === \"bigint\" ? r & vs[i] : (r & vs[i]) >>> 0) === vs[i]) { r -= vs[i]; out.unshift(ns[i]); } return r || !out.length ? $numI(v) : out.join(\", \"); };\n" +
            // .NET's sizes for a set's slots (HashHelpers.GetPrime), which decide when copying a set keeps its gaps.
            "const $prime = n => { for (const p of [3,7,11,17,23,29,37,47,59,71,89,107,131,163,197,239,293,353,431,521,631,761,919,1103,1327,1597,1931,2333,2801,3371,4049,4861,5839,7013,8419,10103,12143,14591,17519,21023,25229,30293,36353,43627,52361,62851,75431,90523,108631,130363,156437,187751,225307,270371,324449,389357,467237,560689,672827,807403,968897,1162687,1395263,1674319,2009191,2411033,2893249,3471899,4166287,4999559,5999471,7199369]) if (p >= n) return p; for (let i = n | 1; ; i += 2) if ((i - 1) % 101) { let ok = true; for (let j = 3; j * j <= i; j += 2) if (i % j === 0) { ok = false; break; } if (ok) return i; } };\n" +
            // Values .NET compares by their members (records, structs, tuples, anonymous types): $keyed's function, made once for
            // a type, gives equal ones the same text ($vk); an object inside, compared by reference, is numbered ($id).
            "const $kf = {};\n" +
            "const $keyed = (type, make) => $kf[type] ??= make();\n" +
            "const $ids = new WeakMap(); let $lastId = 0;\n" +
            "const $id = o => { if (o == null) return null; let n = $ids.get(o); if (!n) $ids.set(o, n = ++$lastId); return n; };\n" +
            "const $vk = (...p) => \"(\" + p.map(x => x == null ? \"~\" : typeof x === \"string\" ? JSON.stringify(x) : typeof x === \"boolean\" ? x ? \"T\" : \"F\" : String(x === 0 ? 0 : x)).join() + \")\";\n" +
            "const $vIndex = (a, x, key, last) => { const k = key(x); for (let i = last ? a.length - 1 : 0; last ? i >= 0 : i < a.length; last ? i-- : i++) if (key(a[i]) === k) return i; return -1; };\n" +
            "const $vRemove = (l, x, key) => { const i = $vIndex(l, x, key); if (i >= 0) $bump(l).splice(i, 1); return i >= 0; };\n" +
            // Dictionary<TKey, TValue> and HashSet<T> (s) as .NET keeps them: entries in slots, a removed one's slot taken again
            // by the next add (the latest removed first), which is the order foreach gives. ci: what gives equal keys
            // one value ($ci: OrdinalIgnoreCase; $keyed's: by members). Adding a key moves the version, which a foreach checks; removing and clearing don't. A pair is
            // { key, value }, as .NET's JSON (web defaults) writes a KeyValuePair.
            "const $Hash = class {\n" +
            "  constructor(ci, s, t, c) { this.ci = ci; this.s = s; this.t = t; this.c = c || 0; this.k = []; this.v = []; this.u = []; this.f = []; this.n = 0; this.m = new Map(); this[$ver] = 0; }\n" +
            "  at(k) { if (!this.s) $notNull(k, \"key\"); return this.m.get(this.ci && k != null ? this.ci(k) : k); }\n" +
            "  get length() { return this.n - this.f.length; }\n" +
            "  put(k, x, how) {\n" +
            "    const i = this.at(k);\n" +
            "    if (i !== undefined) { if (how === 1) throw new Error(\"An item with the same key has already been added. Key: \" + (this.t ?? $text)(k)); if (!how) this.v[i] = x; return false; }\n" +
            "    const j = this.f.length ? this.f.pop() : this.n++;\n" +
            "    this.k[j] = k; this.v[j] = x; this.u[j] = 1; this.m.set(this.ci && k != null ? this.ci(k) : k, j); this[$ver]++; return true;\n" +
            "  }\n" +
            "  get(k) { const i = this.at(k); if (i === undefined) throw new Error(\"The given key '\" + (this.t ?? $text)(k) + \"' was not present in the dictionary.\"); return this.v[i]; }\n" +
            "  has(k) { return this.at(k) !== undefined; }\n" +
            "  hasValue(x, key) { for (let i = 0; i < this.n; i++) if (this.u[i] && (key ? key(this.v[i]) === key(x) : $qSame(this.v[i], x))) return true; return false; }\n" +
            "  tryGet(k, set, d) { const i = this.at(k); if (set) set(i === undefined ? d : this.v[i]); return i !== undefined; }\n" +
            "  getOr(k, d) { const i = this.at(k); return i === undefined ? d : this.v[i]; }\n" +
            "  del(k) { const i = this.at(k); if (i === undefined) return false; this.m.delete(this.ci && k != null ? this.ci(k) : k); this.u[i] = 0; this.k[i] = this.v[i] = undefined; this.f.push(i); return true; }\n" +
            "  clear() { if (this.n) { this.x = Math.max(this.x | 0, this.n); this.k = []; this.v = []; this.u = []; this.f = []; this.n = 0; this.m.clear(); } }\n" +
            "  walk(f) { const v = this[$ver]; let i = 0; return { next: () => { if (this[$ver] !== v) throw new Error(\"Collection was modified; enumeration operation may not execute.\"); while (i < this.n && !this.u[i]) i++; return i < this.n ? { value: f(i++), done: false } : { value: undefined, done: true }; }, [Symbol.iterator]() { return this; } }; }\n" +
            "  [Symbol.iterator]() { return this.s ? this.walk(i => this.k[i]) : this.walk(i => ({ key: this.k[i], value: this.v[i] })); }\n" +
            // (As a library takes it: a dictionary as an object, a set as an array.)
            "  $js() { if (this.s) return [...this]; const o = {}; for (const p of this) o[p.key] = p.value; return o; }\n" +
            "  view(w) { const d = this; return this[w ? \"vv\" : \"kv\"] ??= { view: w ? \"value\" : \"key\", has: w ? undefined : k => d.has(k), get length() { return d.length; }, [Symbol.iterator]: () => d.walk(i => (w ? d.v : d.k)[i]) }; }\n" +
            "};\n" +
            // d[k] written: compound assignments read it, then write it.
            "const $HashRef = class { constructor(d, k) { this.d = d; this.k = k; } get v() { return this.d.get(this.k); } set v(x) { this.d.put(this.k, x, 0); } };\n" +
            "const $hashRef = (d, k) => new $HashRef(d, k);\n" +
            // new Dictionary(source) and new HashSet(source): a dictionary's pairs added (a key twice throws), a set's items.
            // (The slots .NET has made room for: what was asked for, and twice as many each time they were full. x: the most used before a Clear.)
            "const $slots = d => { let c = d.c ? $prime(d.c) : 0; const n = Math.max(d.n, d.x | 0); while (c < n) c = c ? $prime(2 * c) : 3; return c; };\n" +
            "const $hashFill = (d, src, p) => {\n" +
            "  $notNull(src, p);\n" +
            "  for (const x of src) d.put(x.key, x.value, 1); return d;\n" +
            "};\n" +
            "const $setFill = (d, src, p) => {\n" +
            "  $notNull(src, p);\n" +
            "  // (From a set of the same comparer, .NET takes its slots as they are, when its capacity is enough; then from a\n" +
            "  // collection with a count, makes room for it first, and trims what's far too much.)\n" +
            "  if (src instanceof $Hash && src.s && (src.ci || 0) === (d.ci || 0)) {\n" +
            "    if (!src.length) return d;\n" +
            "    const c = $slots(src); if ($prime(2 * (src.length + 1)) >= c) { d.k = [...src.k]; d.v = [...src.v]; d.u = [...src.u]; d.f = [...src.f]; d.n = src.n; d.c = c; d.m = new Map(src.m); return d; }\n" +
            "    d.c = src.length;\n" +
            "  } else if ((Array.isArray(src) || src instanceof $Hash) && src.length) d.c = src.length;\n" +
            "  for (const x of $chars(src)) d.put(x, undefined, 2);\n" +
            "  if (d.length && Math.floor($slots(d) / d.length) > 3) d.c = d.length;\n" +
            "  return d;\n" +
            "};\n" +
            // HashSet's set operations, by .NET's steps (IntersectWith removes in the slots' order).
            "const $setWith = (d, o, how) => {\n" +
            "  $notNull(o, \"other\");\n" +
            "  if (how === 0) { for (const x of $chars(o)) d.put(x, undefined, 2); return; }\n" +
            "  if (how === 1) { if (o === d) d.clear(); else for (const x of $chars(o)) d.del(x); return; }\n" +
            "  if (how === 3) {\n" +
            "    if (o === d) return d.clear();\n" +
            "    if (o instanceof $Hash && o.ci === d.ci) { for (const x of $chars(o)) d.del(x) || d.put(x, undefined, 2); return; }\n" +
            "    const add = new Set(), end = new Set(); for (const x of $chars(o)) { const i = d.at(x); if (i !== undefined) add.has(i) || end.add(i); else { d.put(x, undefined, 2); add.add(d.at(x)); } }\n" +
            "    for (const i of [...end].sort((a, b) => a - b)) d.del(d.k[i]); return;\n" +
            "  }\n" +
            "  if (!d.length || o === d) return;\n" +
            "  if ((Array.isArray(o) || o instanceof $Hash) && !o.length) { d.clear(); return; }\n" +
            "  const keep = new Set(); for (const x of $chars(o)) { const i = d.at(x); if (i !== undefined) keep.add(i); }\n" +
            "  for (let i = 0; i < d.n; i++) if (d.u[i] && !keep.has(i)) d.del(d.k[i]);\n" +
            "};\n" +
            "const $setIs = (d, o, how) => {\n" +
            "  $notNull(o, \"other\");\n" +
            "  const other = new $Hash(d.ci, 1); for (const x of $chars(o)) other.put(x, undefined, 2);\n" +
            "  const all = (a, b) => { for (const x of a) if (!b.has(x)) return false; return true; };\n" +
            "  if (how === 0) { for (const x of other) if (d.has(x)) return true; return false; }\n" +
            "  if (how === 1) return d.length === other.length && all(d, other);\n" +
            "  if (how > 3) return how === 4 ? d.length < other.length && all(d, other) : d.length > other.length && all(other, d);\n" +
            "  return how === 2 ? all(d, other) : all(other, d);\n" +
            "};\n" +
            "const $removeWhere = (d, f) => { $notNull(f, \"match\"); let n = 0; for (let i = 0; i < d.n; i++) if (d.u[i] && f(d.k[i])) { d.del(d.k[i]); n++; } return n; };\n" +
            // LINQ's: ToDictionary (a key twice throws), ToHashSet, GroupBy (lazy: groups in the order of their keys' first
            // items, a group an array with its Key), DistinctBy, MinBy and MaxBy, Union, Intersect and Except (and By), Chunk.
            "const $qToDictionary = (s, k, e, ci, t) => { s = $qSrc(s); $notNull(k, \"keySelector\"); if (e !== undefined) $notNull(e, \"elementSelector\"); const d = new $Hash(ci, 0, t); for (const x of $each(s)) { const key = k(x); d.put(key, e === undefined ? x : e(x), 1); } return d; };\n" +
            "const $qToHashSet = (s, ci) => $setFill(new $Hash(ci, 1), $qSrc(s), \"source\");\n" +
            "const $qGroupBy = (s, k, e, r, ci) => {\n" +
            "  s = $qSrc(s); $notNull(k, \"keySelector\"); if (e !== undefined) $notNull(e, \"elementSelector\"); if (r !== undefined) $notNull(r, \"resultSelector\");\n" +
            "  return $qLazy(() => {\n" +
            "    const m = new Map(), gs = [];\n" +
            "    for (const x of $each(s)) { const key = k(x), id = ci && key != null ? ci(key) : key; let g = m.get(id); if (!g) { g = []; g.Key = key; m.set(id, g); gs.push(g); } g.push(e === undefined ? x : e(x)); }\n" +
            "    return (r === undefined ? gs : gs.map(g => r(g.Key, g)))[Symbol.iterator]();\n" +
            "  });\n" +
            "};\n" +
            "const $qDistinctBy = (s, k, ci) => { s = $qSrc(s); $notNull(k, \"keySelector\"); return $qPipe(s, it => { const seen = new Set(); return () => { for (let r; !(r = it.next()).done;) { const key = $qKey(k(r.value), ci); if (!seen.has(key)) { seen.add(key); return r; } } return $qEnd; }; }); };\n" +
            "const $qMinBy = (s, k, max, nullItem, nullKey, c = $compare) => {\n" +
            "  s = $qSrc(s); $notNull(k, \"keySelector\");\n" +
            "  const it = $qIter(s); try { let r = it.next();\n" +
            "  if (r.done) { if (nullItem) return null; throw new Error(\"Sequence contains no elements\"); }\n" +
            "  let value = r.value, key = k(value);\n" +
            "  if (nullKey && key == null) { const first = value; do { r = it.next(); if (r.done) return first; value = r.value; key = k(value); } while (key == null); }\n" +
            "  while (!(r = it.next()).done) { const nk = k(r.value); if (nullKey && nk == null) continue; const c2 = c(nk, key); if (max ? c2 > 0 : c2 < 0) { key = nk; value = r.value; } }\n" +
            "  return value; } finally { it.return?.(); }\n" +
            "};\n" +
            // how: 0 Union, 1 Intersect, 2 Except; k: the By's key selector.
            "const $qSetOp = (s, t, how, k, ci) => {\n" +
            "  s = $qSrc(s, \"first\"); $notNull(t, \"second\"); if (k !== undefined) $notNull(k, \"keySelector\");\n" +
            "  const id = x => $qKey(x, ci);\n" +
            "  const key = x => $qKey(k === undefined ? x : k(x), ci);\n" +
            "  if (how === 0) return $qPipe($qConcat(s, $qSrc(t, \"second\")), it => { const seen = new Set(); return () => { for (let r; !(r = it.next()).done;) { const v = key(r.value); if (!seen.has(v)) { seen.add(v); return r; } } return $qEnd; }; });\n" +
            "  return $qLazy(() => { const set = new Set(); for (const x of $each($chars(t))) set.add(id(x)); const it = $qIter(s); return $qOpen([it], () => { for (let r; !(r = it.next()).done;) { const v = key(r.value); if (how === 1 ? set.delete(v) : !set.has(v) && set.add(v)) return r; } return $qEnd; }); });\n" +
            "};\n" +
            "const $qChunk = (s, n) => { s = $qSrc(s); if (n < 1) throw new Error(\"Specified argument was out of the range of valid values. (Parameter 'size')\"); return $qPipe(s, it => { let end; return () => { const c = []; for (let r; !end && c.length < n;) if (!(end = (r = it.next()).done)) c.push(r.value); return c.length ? { value: c, done: false } : $qEnd; }; }); };\n" +
            // Join (a key's inner items kept in order, null keys never matching), LeftJoin and RightJoin (none: [the default of the side
            // that may be missing], and 1 for RightJoin, which goes through the inner items), and GroupJoin: the lookup is made when the first outer item is read.
            "const $qLookup = (s, k, ci, e) => { const m = new Map(), gs = []; for (const x of $each(s)) { const key = k(x), id = ci && key != null ? ci(key) : key ?? null; let g = m.get(id); if (!g) { g = []; g.Key = key; m.set(id, g); gs.push(g); } g.push(e ? e(x) : x); } return { m, gs, of: key => key == null ? undefined : m.get(ci ? ci(key) : key) }; };\n" +
            "const $qJoin = (o, i, ok, ik, f, ci, none) => {\n" +
            "  o = $qSrc(o, \"outer\"); i = $qSrc(i, \"inner\"); $notNull(ok, \"outerKeySelector\"); $notNull(ik, \"innerKeySelector\"); $notNull(f, \"resultSelector\");\n" +
            "  const right = none && none.length > 1, a = right ? i : o, b = right ? o : i, ak = right ? ik : ok, bk = right ? ok : ik;\n" +
            "  return $qLazy(() => { const it = $qIter(a); let l, x, g = [], n = 0; return $qOpen([it], () => { for (;;) {\n" +
            "    if (n < g.length) { const y = g[n++]; return { value: right ? f(y, x) : f(x, y), done: false }; }\n" +
            "    const r = it.next(); if (r.done) return $qEnd;\n" +
            "    l ??= $qLookup(b, bk, ci); if (!none && !l.gs.some(g => g.Key != null)) return $qEnd; x = r.value; g = l.of(ak(x)) ?? (none ? [none[0]] : []); n = 0;\n" +
            "  } }); });\n" +
            "};\n" +
            "const $qGroupJoin = (o, i, ok, ik, f, ci) => {\n" +
            "  o = $qSrc(o, \"outer\"); i = $qSrc(i, \"inner\"); $notNull(ok, \"outerKeySelector\"); $notNull(ik, \"innerKeySelector\"); $notNull(f, \"resultSelector\");\n" +
            "  return $qPipe(o, it => { let l; return () => { const r = it.next(); if (r.done) return $qEnd; l ??= $qLookup(i, ik, ci); return { value: f(r.value, l.of(ok(r.value)) ?? []), done: false }; }; });\n" +
            "};\n" +
            "const $qToLookup = (s, k, e, ci) => { s = $qSrc(s); $notNull(k, \"keySelector\"); if (e !== undefined) $notNull(e, \"elementSelector\"); const l = $qLookup(s, k, ci, e), at = key => l.m.get(ci && key != null ? ci(key) : key ?? null); return { get length() { return l.gs.length; }, has: key => !!at(key), get: key => at(key) ?? [], [Symbol.iterator]: () => l.gs[Symbol.iterator](), [$qIs]: 1 }; };\n" +
            // CountBy and AggregateBy: pairs in the order of their keys' first items.
            "const $qAggregateBy = (s, k, seed, f, ci, made) => { s = $qSrc(s); $notNull(k, \"keySelector\"); $notNull(f, \"func\"); return $qLazy(() => { const d = new $Hash(ci); for (const x of $each(s)) { const key = k(x), i = d.at(key); d.put(key, f(i === undefined ? made ? seed(key) : seed : d.v[i], x), 0); } return d[Symbol.iterator](); }); };\n" +
            "const $qAggregate = (s, f) => { s = $qSrc(s); $notNull(f, \"func\"); const it = $qIter(s); let r = it.next(); if (r.done) throw new Error(\"Sequence contains no elements\"); let a = r.value; try { while (!(r = it.next()).done) a = f(a, r.value); } finally { it.return?.(); } return a; };\n" +
            "const $qFold = (s, a, f, g) => { s = $qSrc(s); $notNull(f, \"func\"); if (g !== undefined) $notNull(g, \"resultSelector\"); for (const x of $each(s)) a = f(a, x); return g === undefined ? a : g(a); };\n" +
            "const $qZip = (s, t, f, name = \"second\") => {\n" +
            "  s = $qSrc(s, \"first\"); t = $qSrc(t, name); $notNull(f, \"resultSelector\");\n" +
            "  return $qLazy(() => { const a = $qIter(s), b = $qIter(t); return $qOpen([b, a], () => { const x = a.next(); if (x.done) return $qEnd; const y = b.next(); return y.done ? $qEnd : { value: f(x.value, y.value), done: false }; }); });\n" +
            "};\n" +
            "const $qRange = (start, n) => { if (n < 0 || start + n - 1 > 2147483647) throw new Error(\"Specified argument was out of the range of valid values. (Parameter 'count')\"); return $qViewed({ n: () => n, at: i => start + i }); };\n" +
            "const $qRepeat = (x, n) => { if (n < 0) throw new Error(\"Specified argument was out of the range of valid values. (Parameter 'count')\"); return $qViewed({ n: () => n, at: () => x }); };\n" +
            // Structs: a sequence's items copied as they're read, and a delegate given copies (cs: each parameter's copy, or null).
            "const $qCopies = (s, c) => { if (s == null) return s; const o = $qPipe($chars(s), it => () => { const r = it.next(); return r.done ? $qEnd : { value: c(r.value), done: false }; }); const v = $qView(s); if (v) o.$qView = { n: v.n, at: i => c(v.at(i)) }; return o; };\n" +
            // A value given to a browser API (JsObject.Call, Set...): its queries, wherever they are in it (an argument, an array,
            // an object's property), as arrays, which a library expects. An array or a plain object is copied only if it holds one.
            "const $qJs = (v, seen = new Set()) => {\n" +
            "  if (typeof v === \"bigint\") return Number(v.toString());\n" +
            "  if (v == null || typeof v !== \"object\" || seen.has(v)) return v;\n" +
            "  if ($bv in v) return $qJs($bare(v), seen);\n" +
            "  if (v.$js) return $qJs(v.$js(), seen);\n" +
            "  if (v[$qIs]) return [...v].map(x => $qJs(x, seen));\n" +
            "  const list = Array.isArray(v), proto = Object.getPrototypeOf(v);\n" +
            "  if (!list && proto !== Object.prototype && proto !== null) return v;\n" +
            "  seen.add(v); let copy = null;\n" +
            "  for (const k of list ? v.keys() : Object.keys(v)) { const x = v[k], y = $qJs(x, seen); if (y !== x) (copy ??= list ? [...v] : { ...v })[k] = y; }\n" +
            "  return copy ?? v;\n" +
            "};\n" +
            "const $qCopying = (f, cs) => f == null ? f : (...a) => f(...a.map((x, i) => cs[i] ? cs[i](x) : x));\n" +
            // Math where .NET throws, or gives another value.
            "const $abs = (x, min) => { if (x === min) throw new Error(\"Negating the minimum value of a twos complement number is invalid.\"); return Math.abs(x); };\n" +
            "const $mathSign = x => { if (Number.isNaN(x)) throw $ex(\"ArithmeticException\", new Error(\"Function does not accept floating point Not-a-Number values.\")); return Math.sign(x) + 0; };\n" +
            "const $clamp = (x, min, max, f = $num) => { if (min > max) throw new Error(\"'\" + f(min) + \"' cannot be greater than \" + f(max) + \".\"); return x < min ? min : x > max ? max : x; };\n" +
            // Math.Round: mode 0 to even, 1 away from zero, 2 toward zero, 3 down, 4 up (MidpointRounding's numbers).
            "const $round = (x, digits, mode = 0) => {\n" +
            "  if (digits < 0 || digits > 15) throw new Error(\"Rounding digits must be between 0 and 15, inclusive. (Parameter 'digits')\");\n" +
            "  if (!Number.isFinite(x) || digits !== undefined && Math.abs(x) >= 1e16) return x;\n" +
            "  const p = 10 ** (digits ?? 0), v = x * p, a = Math.abs(v), f = Math.floor(a), d = a - f;\n" +
            "  const r = mode === 1 ? Math.floor(a + 0.49999999999999994) : mode === 2 ? f : mode === 3 || mode === 4 ? Math.abs(mode === 3 ? Math.floor(v) : Math.ceil(v)) : d > 0.5 || d === 0.5 && f % 2 ? f + 1 : f;\n" +
            "  return (v < 0 || Object.is(v, -0) ? -r : r) / p;\n" +
            "};\n" +
            "const $pow = (x, y) => x === 1 || x === -1 && (y === Infinity || y === -Infinity) ? 1 : Math.pow(x, y);\n" +
            // IndexOf finds as Equals does: NaN finds NaN.
            "const $indexOf = (a, x) => a.findIndex(v => v === x || v !== v && x !== x);\n" +
            // Strings as .NET treats them: its white space (U+0085 is, U+FEFF isn't), padding that refuses a negative
            // width, null equal to undefined, and case changed one char for one (ß stays, final sigma is σ), in the
            // current culture (the browser's language) or the invariant one. Greek letters with iota subscript become
            // their title-case letter, as .NET's simple mapping has it; İ lower-cases to i and ı upper-cases to I, except invariantly (where they stay).
            "const $wsClass = \"[\\\\t-\\\\r \\\\x85\\\\xa0\\\\u1680\\\\u2000-\\\\u200a\\\\u2028\\\\u2029\\\\u202f\\\\u205f\\\\u3000]\";\n" +
            "const $wsStart = new RegExp(\"^\" + $wsClass + \"+\"), $wsEnd = new RegExp($wsClass + \"+$\"), $wsAll = new RegExp(\"^\" + $wsClass + \"*$\");\n" +
            "const $trim = (s, how) => { if (how & 1) s = s.replace($wsStart, \"\"); if (how & 2) s = s.replace($wsEnd, \"\"); return s; };\n" +
            // Split and Trim by chars: none (null or empty) is .NET's white space.
            "const $wsOne = new RegExp(\"^\" + $wsClass + \"$\");\n" +
            "const $isSep = (c, cs) => cs == null || !cs.length ? $wsOne.test(c) : cs.includes(c);\n" +
            "const $splitAny = (s, cs) => { const r = []; let from = 0; for (let i = 0; i < s.length; i++) if ($isSep(s[i], cs)) { r.push(s.slice(from, i)); from = i + 1; } r.push(s.slice(from)); return r; };\n" +
            "const $trimAny = (s, cs, how) => { let a = 0, b = s.length; if (how & 1) while (a < b && $isSep(s[a], cs)) a++; if (how & 2) while (b > a && $isSep(s[b - 1], cs)) b--; return s.slice(a, b); };\n" +
            // Split with a count and options (1 RemoveEmptyEntries, 2 TrimEntries), by .NET's steps (SplitInternal): seps is
            // the chars (none: white space) or, strs, the strings, the first of them that matches at a place (none: white space).
            "const $split = (s, seps, count, opt, strs) => {\n" +
            "  const l = s.length;\n" +
            "  if (count < 0) throw new Error(\"count ('\" + $numI(count) + \"') must be a non-negative value. (Parameter 'count')\\nActual value was \" + $numI(count) + \".\");\n" +
            "  if (opt & ~3) throw new Error(\"Value of flags is invalid. (Parameter 'options')\");\n" +
            "  const one = () => { if (count === 0) return []; const c = opt & 2 ? $trim(s, 3) : s; return opt & 1 && !c.length ? [] : [c]; };\n" +
            "  if (strs && (seps == null || !seps.length)) { strs = false; seps = null; }\n" +
            "  if (count <= 1 || !l) return one();\n" +
            "  const at = [], len = [];\n" +
            "  for (let i = 0; i < l; ) {\n" +
            "    let n = 0;\n" +
            "    if (!strs) n = $isSep(s[i], seps) ? 1 : 0; else for (const x of seps) if (x != null && x.length && s.startsWith(x, i)) { n = x.length; break; }\n" +
            "    if (n) { at.push(i); len.push(n); i += n; } else i++;\n" +
            "  }\n" +
            "  if (!at.length) return one();\n" +
            "  const r = []; let from = 0;\n" +
            "  if (!opt) { const k = Math.min(at.length, count - 1); for (let i = 0; i < k; i++) { r.push(s.slice(from, at[i])); from = at[i] + len[i]; } r.push(s.slice(from)); return r; }\n" +
            "  const part = (a, b) => opt & 2 ? $trim(s.slice(a, b), 3) : s.slice(a, b);\n" +
            "  for (let i = 0; i < at.length; i++) {\n" +
            "    const e = part(from, at[i]);\n" +
            "    if (e.length || !(opt & 1)) r.push(e);\n" +
            "    from = at[i] + len[i];\n" +
            "    if (r.length === count - 1) { if (opt & 1) while (++i < at.length) { if (part(from, at[i]).length) break; from = at[i] + len[i]; } break; }\n" +
            "  }\n" +
            "  const e = part(from); if (e.length || !(opt & 1)) r.push(e);\n" +
            "  return r;\n" +
            "};\n" +
            // IndexOf from a start (and for a count), LastIndexOf back from one, with .NET's checks; ci: ignoring case.
            "const $indexFrom = (s, v, i, n, ci) => {\n" +
            "  const l = s.length;\n" +
            "  if (i >>> 0 > l || i < 0) throw new Error(\"Index was out of range. Must be non-negative and less than or equal to the size of the collection. (Parameter 'startIndex')\");\n" +
            "  if (n === undefined) n = l - i; else if (n < 0 || n > l - i) throw new Error(\"Count must be positive and count must refer to a location within the string/array/collection. (Parameter 'count')\");\n" +
            "  if (ci) { s = $ci(s); v = $ci(v); }\n" +
            "  return s.slice(0, i + n).indexOf(v, i);\n" +
            "};\n" +
            "const $lastIndexFrom = (s, c, i, n) => {\n" +
            "  if (!s.length) return -1;\n" +
            "  if (i < 0 || i >= s.length) throw new Error(\"Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'startIndex')\");\n" +
            "  if (n === undefined) n = i + 1; else if (n < 0 || n > i + 1) throw new Error(\"Count must be positive and count must refer to a location within the string/array/collection. (Parameter 'count')\");\n" +
            "  const r = s.lastIndexOf(c, i); return r > i - n ? r : -1;\n" +
            "};\n" +
            "const $indexAny = (s, cs, last) => { $notNull(cs, \"anyOf\"); for (let i = last ? s.length - 1 : 0; last ? i >= 0 : i < s.length; last ? i-- : i++) if (cs.includes(s[i])) return i; return -1; };\n" +
            // char.IsDigit(s, i) and the others of a string's char.
            "const $charAt = (s, i) => { $notNull(s, \"s\"); if (i < 0 || i >= s.length) throw new Error(\"Specified argument was out of the range of valid values. (Parameter 'index')\"); return s[i]; };\n" +
            // Uri.EscapeDataString: all but A-Z a-z 0-9 - _ . ~ as UTF-8, half a surrogate pair as U+FFFD.
            "const $escData = s => { $notNull(s, \"stringToEscape\"); let w = \"\"; for (let i = 0; i < s.length; i++) { const c = s.charCodeAt(i); if (c >= 0xd800 && c < 0xdc00 && i + 1 < s.length && (s.charCodeAt(i + 1) & 0xfc00) === 0xdc00) { w += s[i] + s[++i]; } else w += c >= 0xd800 && c < 0xe000 ? \"\\ufffd\" : s[i]; } return encodeURIComponent(w).replace(/[!'()*]/g, c => \"%\" + c.charCodeAt(0).toString(16).toUpperCase()); };\n" +
            "const $blank = s => s == null || $wsAll.test(s);\n" +
            "const $pad = (s, n, c, left) => { if (s.length >= 0 && n < 0) throw new Error(\"totalWidth ('\" + $numI(n) + \"') must be a non-negative value. (Parameter 'totalWidth')\\nActual value was \" + $numI(n) + \".\"); return left ? s.padStart(n, c) : s.padEnd(n, c); };\n" +
            "const $eq = (a, b, ci) => (a ?? null) === (b ?? null) || !!ci && a != null && b != null && $ci(a) === $ci(b);\n" +
            // Case: .NET's own simple mappings, one code point for one (UpperRuns, LowerRuns): the browser's one-for-one
            // mapping of a code point, corrected where .NET's differs (UpperDiff, LowerDiff: a full mapping such as ß to SS,
            // which .NET doesn't do, letters .NET's Unicode doesn't case yet, µ...). In the current culture (the browser's
            // language) ı upper-cases to I and İ lower-cases to i, and Turkish and Azeri also map i to İ and I to ı;
            // invariantly they stay.
            "const $upperRuns = \"" + UpperDiff + "\";\n" +
            "const $lowerRuns = \"" + LowerDiff + "\";\n" +
            "const $one = (c, up) => { const t = String.fromCodePoint(c), r = up ? t.toUpperCase() : t.toLowerCase(), d = r.codePointAt(0); return r.length === (d > 0xffff ? 2 : 1) ? d : c; };\n" +
            "const $caseMap = runs => { const m = new Map(); for (const run of runs.split(\";\")) { if (!run) continue; const [a, n, st, d] = run.split(\" \"); let c = parseInt(a, 36); const delta = parseInt(d, 36); for (let k = n ? parseInt(n, 36) : 1; k > 0; k--, c += st ? 2 : 1) m.set(c, c + delta); } return m; };\n" +
            "let $upper;\n" +
            "let $lower;\n" +
            "let $tr;\n" +
            "const $turkish = () => $tr ??= (() => { try { return /^(tr|az)\\b/i.test(new Intl.NumberFormat().resolvedOptions().locale); } catch (e) { return false; } })();\n" +
            "const $case = (s, up, inv, ordinal) => {\n" +
            "  if ((inv || !$turkish()) && /^[\\x00-\\x7f]*$/.test(s)) return up ? s.toUpperCase() : s.toLowerCase();\n" +
            "  const m = up ? ($upper ??= $caseMap($upperRuns)) : ($lower ??= $caseMap($lowerRuns));\n" +
            "  let r = \"\";\n" +
            // By index, a code point at a time (some engines' for...of on a string yields whole graphemes).
            "  for (let i = 0; i < s.length; i++) {\n" +
            "    let c = s.codePointAt(i);\n" +
            "    if (c > 0xffff) i++;\n" +
            "    if (!inv && up && c === 0x131) c = 0x49;\n" +
            "    else if (!inv && !up && c === 0x130) c = 0x69;\n" +
            "    else if (!inv && (up ? c === 0x69 : c === 0x49) && $turkish()) c = up ? 0x130 : 0x131;\n" +
            "    else if (!(ordinal && c === 0x17f)) { let t = m.get(c); if (t === undefined) m.set(c, t = $one(c, up)); c = t; }\n" +
            "    r += String.fromCodePoint(c);\n" +
            "  }\n" +
            "  return r;\n" +
            "};\n" +
            // OrdinalIgnoreCase: the invariant upper case, except ſ (U+017F), which .NET doesn't take for s.
            "const $ci = s => $case(s, true, true, true);\n" +
            // An exception's Message as .NET makes it (see JsTranslator.ExceptionMessage), and as code reads it.
            "const $exMsg = (m, d, p, a, o) => { let s = m ?? d; if (o) s += \"\\nObject name: '\" + o + \"'.\"; if (p) s += \" (Parameter '\" + p + \"')\"; if (a != null) s += \"\\nActual value was \" + $text(a) + \".\"; return s; };\n" +
            "const $message = e => e instanceof Error ? e.message : String(e);\n" +
            // Arguments .NET refuses, and reads that throw, with its messages.
            "const $notNull = (v, p) => { if (v == null) throw new Error(\"Value cannot be null. (Parameter '\" + p + \"')\"); return v; };\n" +
            "const $nonEmpty = (s, p) => { if ($notNull(s, p) === \"\") throw new Error(\"The value cannot be an empty string. (Parameter '\" + p + \"')\"); return s; };\n" +
            "const $self = s => { if (s == null) throw new Error(\"Object reference not set to an instance of an object.\"); return s; };\n" +
            "const $value = v => { if (v == null) throw new Error(\"Nullable object must have a value.\"); return v; };\n" +
            "const $fround = x => x == null ? x : Math.fround(x);\n" +
            "const $code = c => c == null ? c : c.charCodeAt(0);\n" +
            // t: the value as .NET writes it when $text can't tell (an enum's name, a float's digits).
            "const $noMatch = (v, t) => new Error(\"Non-exhaustive switch expression failed to match its input.\" + (v == null ? \"\" : \"\\nUnmatched value was \" + (t ?? $text(v)) + \".\"));\n" +
            // Task.Delay(-1) waits for ever; Task.WhenAll lets every task finish, then throws the failure that came first.
            "const $delay = ms => { if (ms < -1) throw new Error(\"The value needs to be either -1 (signifying an infinite timeout), 0 or a positive integer. (Parameter 'millisecondsDelay')\"); return ms === 0 ? $done : $finishes(new Promise(r => { if (ms !== -1) setTimeout(r, ms); })); };\n" +
            // What's known of a task: d, it has finished; v, its result; e, what it failed with (one, or a Task.WhenAll's all). An async
            // method's says so when its code ends ($async, $fail); any other ($finishes) once the browser says so. An await goes on at once
            // for one that has, ($ready(task) ? $w : await $w), as .NET does, or throws its failure. A null task throws, as .NET's await does.
            // (What it failed with is said where it's awaited, not by the browser as an unhandled rejection: .NET says nothing.)
            "const $finished = new WeakMap();\n" +
            "const $quiet = () => {};\n" +
            "const $settle = (p, s) => { p.catch($quiet); $finished.set(p, s); return p; };\n" +
            "const $finish = (p, v) => $settle(p, { d: 1, v });\n" +
            "const $finishes = p => { const s = {}; p.then(v => { s.v = v; s.d = 1; }, e => { s.e = [e]; s.d = 1; }); return $settle(p, s); };\n" +
            "const $async = f => { const s = {}; return $settle(f(s), s); };\n" +
            "const $fail = (s, e) => { s.e = [e]; return e; };\n" +
            "const $done = $finish(Promise.resolve());\n" +
            "const $task = t => t ?? $throw($nre());\n" +
            "const $state = t => $finished.get($task(t)) ?? $finished.get($finishes(t));\n" +
            "const $ready = t => { const s = $finished.get($task(t)); if (s?.d) { if (s.e) throw s.e[0]; $w = s.v; return true; } $w = t; return false; };\n" +
            "let $w;\n" +
            // byIndex: the Task<T> overloads, which throw the failure of the first task in their order instead.
            "const $whenAll = (ps, byIndex) => {\n" +
            "  if (ps == null) throw new Error(\"Value cannot be null. (Parameter 'tasks')\");\n" +
            "  const a = [...ps];\n" +
            "  if (a.some(p => p == null)) throw new Error(\"The tasks argument included a null value. (Parameter 'tasks')\");\n" +
            // All finished: a finished task, failed with the first failure in the tasks' order when one failed.
            // (A failure wins over a cancellation: the task is failed then, not cancelled.)
            "  const end = l => { const bad = l.filter(p => $state(p).e), f = bad.filter(p => $status(p) === 7); return bad[0] && { d: 1, e: (f[0] ? f : bad.slice(0, 1)).flatMap(p => $state(p).e), f: !!f[0] }; };\n" +
            "  if (a.every(p => $state(p).d)) {\n" +
            "    const s = end(a), v = a.map(p => $state(p).v);\n" +
            "    return s ? $settle(Promise.reject(s.e[0]), s) : $finish(Promise.resolve(v), v);\n" +
            "  }\n" +
            "  const s = {};\n" +
            "  return $settle(new Promise((ok, fail) => {\n" +
            "    const out = new Array(a.length); let left = a.length; const bad = [];\n" +
            "    if (left === 0) { ok(out); return; }\n" +
            "    a.forEach((p, i) => Promise.resolve(p).then(v => { out[i] = v; }, () => bad.push(p))\n" +
            "      .then(() => { if (--left === 0) { s.d = 1; if (bad[0]) fail(Object.assign(s, end(byIndex ? a : bad)).e[0]); else ok(s.v = out); } }));\n" +
            "  }), s);\n" +
            "};\n" +
            Numbers + "\n" + ClientWide.Script + "\n" + ClientDates.Script;

        // The simple case mappings (one code point for one) of .NET 10 in the browser, which cases through the ICU it bundles,
        // ICU 68 (Unicode 13.0): written from .NET 10 on Windows (ICU 64, Unicode 12.1) and the three pairs Unicode 13 added
        // (U+A7C7/A7C8, A7C9/A7CA, A7F5/A7F6), the last runs. As runs "start count step delta;" in base 36: count 1 and
        // step 1 left empty, step 2 written "2". ClientOnlyTests checks them against the running .NET (allowing for its ICU).
        internal const string UpperRuns = "2p q  -w;51   kn;68 n  -w;6w 7  -w;73   3d;75 o 2 -1;8j 3 2 -1;8q 8 2 -1;97 n 2 -1;ai 3 2 -1;an   -8c;ao   5f;ar 2 2 -1;aw   -1;b0   -1;b6   -1;b9   2p;bd   -1;be   4j;bi   3m;bl 3 2 -1;bs   -1;bx   -1;c0   -1;c4 2 2 -1;c9   -1;cd   -1;cf   1k;cl   -1;cm   -2;co   -1;cp   -2;cr   -1;cs   -2;cu 8 2 -1;d9   -27;db 9 2 -1;du   -1;dv   -2;dx   -1;e1 k 2 -1;f7 9 2 -1;fw   -1;fz 2  8cf;g2   -1;g7 5 2 -1;gg   8bj;gh   8bg;gi   8bi;gj   -5u;gk   -5q;gm 2  -5p;gp   -5m;gr   -5n;gs   wnj;gw   -5p;gx   wnf;gz   -5r;h1   wmg;h2   wn8;h4   -5t;h5   -5v;h6   wn8;h7   8af;h8   wn5;hb   -5v;hd   8al;he   -5x;hh   -5y;hp   89z;hs   -62;hu   wn7;hv   -62;hz   wmi;i0   -62;i1   -1x;i2 2  -61;i4   -1z;ia   -63;il   wlx;im   wlu;n9   2c;oh 2 2 -1;on   -1;or 3  3m;q4   -12;q5 3  -11;q9 h  -w;qq   -v;qr 9  -w;r0   -1s;r1 2  -1r;r4   -1q;r5   -1l;r9   -1b;ra   -1i;rb   -8;rd c 2 -1;s0   -2e;s1   -28;s2   7;s3   -38;s5   -2o;s8   -1;sb   -1;ts w  -w;uo g  -28;v5 h 2 -1;wb r 2 -1;xu 7 2 -1;y7   -f;y9 1c 2 -1;129 12  -1c;3bk 17  2bk;3ct 3  2bk;3y0 6  -8;5mo   -4tq;5mp   -4tp;5mq   -4tg;5mr 2  -4te;5mt   -4tf;5mu   -4t8;5mv   -4rp;5mw   r7m;5tl   r9g;5tp   2xy;5u6   raw;5xd 23 2 -1;61n   -1n;61t 1c 2 -1;64g 8  8;64w 6  8;65c 8  8;65s 8  8;668 6  8;66p 4 2 8;674 8  8;67k 2  22;67m 4  2e;67q 2  2s;67s 2  3k;67u 2  34;67w 2  3i;680 8  8;68g 8  8;68w 8  8;69c 2  8;69f   9;69q   -5k5;69v   9;6a8 2  8;6ao 2  8;6at   7;6b7   9;6ku   -s;6ls g  -g;6mc   -1;79s q  -q;8q8 1b  -1c;8rl   -1;8rp   -8bv;8rq   -8bs;8rs 3 2 -1;8s3   -1;8s6   -1;8sh 1e 2 -1;8vg 2 2 -1;8vn   -1;8w0 12  -5ls;8x3   -5ls;8x9   -5ls;wu9 n 2 -1;ww1 e 2 -1;x0j 7 2 -1;x0z v 2 -1;x2y 2 2 -1;x33 5 2 -1;x3g   -1;x3l 2 2 -1;x3o   1c;x3r a 2 -1;x4l 6 2 -1;x4z   -1;xub   -ps;xv4 28  -tzk;1ef5 q  -w;1fe0 14  -14;1fiw 10  -14;1h34 1f  -1s;1jgg w  -w;20dc w  -w;2oma y  -y;x54 2 2 -1;x6e   -1;";

        // Where the browser's one-for-one mapping of a code point (String.toUpperCase, kept as it is when it gives more
        // than one) differs from UpperRuns and LowerRuns, as the same runs: written from node 24 (ICU 78, Unicode 17), whose
        // newer letters map here to themselves, as .NET's Unicode 13 leaves them; and Unicode 13's three pairs, for engines
        // a version behind. ClientOnlyTests checks them with node.
        internal const string UpperDiff = "8h   0;bf   0;h0   0;5my   0;680 8  8;68g 8  8;68w 8  8;69f   9;69v   9;6b7   9;8rj   0;x4x   0;x59 8 2 0;1fo7 b  0;1foj f  0;1foz 7  0;1fp7 2  0;1h80 m  0;20fv p  0;x54   -1;x56   -1;x6e   -1";

        internal const string LowerDiff = "5mx   0;8q7   0;x4w   0;x57 2  0;x5a 8 2 0;1fn4 b  0;1fng f  0;1fnw 7  0;1fo4 2  0;1h74 m  0;20f4 p  0;x53   1;x55   1;x6d   1";

        internal const string LowerRuns = "1t q  w;5c n  w;60 7  w;74 o 2 1;8i 3 2 1;8p 8 2 1;96 n 2 1;ag   -3d;ah 3 2 1;ap   5u;aq 2 2 1;au   5q;av   1;ax 2  5p;az   1;b2   27;b3   5m;b4   5n;b5   1;b7   5p;b8   5r;ba   5v;bb   5t;bc   1;bg   5v;bh   5x;bj   5y;bk 3 2 1;bq   62;br   1;bt   62;bw   1;by   62;bz   1;c1 2  61;c3 2 2 1;c7   63;c8   1;cc   1;ck   2;cl   1;cn   2;co   1;cq   2;cr 9 2 1;da 9 2 1;dt   2;du 2 2 1;dy   -2p;dz   -1k;e0 k 2 1;f4   -3m;f6 9 2 1;fu   8bv;fv   1;fx   -4j;fy   8bs;g1   1;g3   -5f;g4   1x;g5   1z;g6 5 2 1;og 2 2 1;om   1;ov   38;p2   12;p4 3  11;p8   1s;pa 2  1r;pd h  w;pv 9  w;r3   8;rc c 2 1;s4   -1o;s7   1;s9   -7;sa   1;sd 3  -3m;sg g  28;sw w  w;v4 h 2 1;wa r 2 1;xs   f;xt 7 2 1;y8 1c 2 1;10x 12  1c;3a8 12  5ls;3bb   5ls;3bh   5ls;3vk 28  tzk;3xs 6  8;5n4 17  -2bk;5od 3  -2bk;5xc 23 2 1;61q   -5vj;61s 1c 2 1;64o 8  -8;654 6  -8;65k 8  -8;660 8  -8;66g 6  -8;66x 4 2 -8;67c 8  -8;688 8  -8;68o 8  -8;694 8  -8;69k 2  -8;69m 2  -22;69o   -9;6a0 4  -2e;6a4   -9;6ag 2  -8;6ai 2  -2s;6aw 2  -8;6ay 2  -34;6b0   -7;6bc 2  -3k;6be 2  -3i;6bg   -9;6jq   -5st;6ju   -6gv;6jv   -6di;6k2   s;6lc g  g;6mb   1;792 q  q;8ow 1b  1c;8rk   1;8rm   -8af;8rn   -2xy;8ro   -89z;8rr 3 2 1;8rx   -8bg;8ry   -8al;8rz   -8bj;8s0   -8bi;8s2   1;8s5   1;8se 2  -8cf;8sg 1e 2 1;8vf 2 2 1;8vm   1;wu8 n 2 1;ww0 e 2 1;x0i 7 2 1;x0y v 2 1;x2x 2 2 1;x31   -r9g;x32 5 2 1;x3f   1;x3h   -wmg;x3k 2 2 1;x3q a 2 1;x4a   -wn8;x4b   -wnj;x4c   -wnf;x4d   -wn5;x4e   -wn8;x4g   -wlu;x4h   -wmi;x4i   -wlx;x4j   ps;x4k 6 2 1;x4y   1;x50   -1c;x51   -wn7;x52   -raw;1ee9 q  w;1fcw 14  14;1fhs 10  14;1h1c 1f  1s;1jfk w  w;20cg w  w;2olc y  y;x53 2 2 1;x6d   1;";
        // Numbers as text, and text as numbers, the way .NET does it in the browser: in the current culture, which is the
        // browser's language (read once from Intl), or the invariant culture when the code asks for it. Text is .NET's
        // shortest round-trip form: "1.5" (or "1,5"), "1E+17", "1E-05", "-0", "∞" or "Infinity", "NaN".
        private const string Numbers = """
            const $invariant = { d: ".", g: ",", m: "-", p: "+", inf: "Infinity", nan: "NaN" };
            let $current;
            const $culture = inv => inv ? $invariant : $current ??= (() => {
              try {
                const f = new Intl.NumberFormat(), c = { ...$invariant };
                for (const p of f.formatToParts(-1234567.5)) { // (Italian and Spanish don't group four digits)
                  if (p.type === "decimal") c.d = p.value;
                  else if (p.type === "group") c.g = p.value === "\u202f" ? "\u00a0" : p.value; // as .NET has it (French)
                }
                c.m = f.format(-1).replace(f.format(1), ""); // with the direction mark of Hebrew's, Arabic's and Persian's signs
                c.p = c.m.replace(/[-\u2212]/, "+");
                c.inf = f.format(Infinity);
                c.nan = f.format(NaN);
                return c;
              } catch (e) { return $invariant; }
            })();
            const $fmt = (x, inv, big) => {
              if (x == null) return "";
              const c = $culture(inv);
              if (Number.isNaN(x)) return c.nan;
              const a = Math.abs(x);
              let s;
              if (a === Infinity) s = c.inf;
              else if (a !== 0 && (a >= big || a < 1e-4)) {
                const [m, e] = a.toExponential().split("e");
                const n = Math.abs(Number(e));
                s = m.replace(".", c.d) + "E" + (e[0] === "-" ? c.m : c.p) + (n < 10 ? "0" : "") + n;
              } else s = String(a).replace(".", c.d);
              return (x < 0 || Object.is(x, -0) ? c.m : "") + s;
            };
            const $num = (x, inv) => $fmt(x, inv, 1e17);
            // Standard formats: F and N (grouped) with n decimals, D (n digits at least), X and x (hex, a negative one as its
            // two's complement in h hex digits: its type's), as .NET writes them: the exact value rounded to the nearest, and
            // a value exactly halfway to the even digit (0.125 is 0.12), as .NET does since .NET Core 2.1.
            const $format = (x, f, n, inv, h) => {
              if (x == null) return "";
              const c = $culture(inv);
              if (f === "X" || f === "x" || f === "B") { const s = (x < 0 ? x + 2 ** (4 * h) : x).toString(f === "B" ? 2 : 16).padStart(n, "0"); return f === "X" ? s.toUpperCase() : s; }
              if (f === "D") return (x < 0 ? c.m : "") + String(Math.abs(x)).padStart(n, "0");
              if (Number.isNaN(x)) return c.nan;
              const neg = x < 0 || !h && Object.is(x, -0), a = Math.abs(x);
              if (a === Infinity) return (neg ? c.m : "") + c.inf;
              const [i, d] = (a < 1e21 ? $tie(a, n) ?? a.toFixed(n) : $whole(a) + (n ? "." + "0".repeat(n) : "")).split(".");
              return (neg ? c.m : "") + (f === "N" ? $group(i, c) : i) + (d ? c.d + d : "");
            };
            // A positive double as m * 2^e, exactly: m a BigInt.
            const $bits = a => {
              const v = new DataView(new ArrayBuffer(8)); v.setFloat64(0, a);
              const hi = v.getUint32(0), x = hi >>> 20 & 0x7ff;
              return [BigInt(hi & 0xfffff | (x ? 0x100000 : 0)) << BigInt(32) | BigInt(v.getUint32(4)), (x || 1) - 1075];
            };
            // A double of 1e21 or more (a whole number), all its digits.
            const $whole = a => { const [m, e] = $bits(a); return (m << BigInt(e)).toString(); };
            // a with n decimals when it's exactly halfway between two (toFixed takes the larger): the even one; else null.
            const $tie = (a, n) => {
              const [m, e] = $bits(a), ten = BigInt(10);
              if (e >= 0) return null;
              const q = m * ten ** BigInt(n + 1), d = BigInt(2) ** BigInt(-e);
              if (q % d) return null;
              let k = q / d;
              if (k % ten !== BigInt(5)) return null;
              k /= ten; if (k % BigInt(2)) k += BigInt(1);
              const t = k.toString().padStart(n + 1, "0");
              return n ? t.slice(0, -n) + "." + t.slice(-n) : t;
            };
            // (The sizes of the digit groups, from the right, read when first needed: India's 3 then 2.)
            const $group = (i, c) => {
              if (!c.gs) { c.gs = [3]; if (c !== $invariant) try { const g = new Intl.NumberFormat().formatToParts(123456789012).filter(p => p.type === "integer").map(p => p.value.length); if (g.length > 1) c.gs = [g[g.length - 1], g[g.length - 2]]; } catch (e) { } }
              const [a, b = a] = c.gs;
              if (i.length <= a) return i;
              let r = i.slice(-a);
              for (i = i.slice(0, -a); i.length > b; i = i.slice(0, -b)) r = i.slice(-b) + c.g + r;
              return i + c.g + r;
            };
            // {x,w}: padded with spaces to w, on the left (or the right, for a negative w).
            const $align = (s, w) => w < 0 ? String(s).padEnd(-w) : String(s).padStart(w);
            const $numI = (x, inv) => x == null ? "" : x < 0 ? $culture(inv).m + String(x).slice(1) : String(x); // not -x: an engine may keep -2147483648 as an int32, whose negation overflows
            // A positive float's fewest digits that read back as it (0.1, not 0.100000001). Halfway between two (3333333.25),
            // .NET takes the even digit and toPrecision the larger one.
            const $short = a => {
              for (let p = 1; p <= 9; p++) {
                const s = a.toPrecision(p), t = Number(s), h = a.toPrecision(p + 1);
                if (Math.fround(t) !== a) continue;
                const u = /[13579](e|$)/.test(s) && /5(e|$)/.test(h) && Number(h) === a ? Number((2 * a - t).toPrecision(p)) : t;
                return Math.fround(u) === a ? u : t;
              }
              return a;
            };
            // A float, E+ from 1E+09.
            const $numF = (x, inv) => {
              if (x == null || !Number.isFinite(x)) return $fmt(x, inv, 1e9);
              const f = Math.fround(x), n = $short(Math.abs(f));
              return $fmt(f < 0 || Object.is(f, -0) ? -n : n, inv, 1e9);
            };
            const $ws = /^[\t-\r ]+|[\t-\r ]+$/g;
            const $bad = s => new Error("The input string '" + s + "' was not in a correct format.");
            // A number's sign as - or +. .NET takes a bare one for a sign of one character (Swedish's U+2212) only: "!" isn't a number.
            const $sign = (t, c) => t.startsWith(c.m) ? "-" + t.slice(c.m.length) : t.startsWith(c.p) ? "+" + t.slice(c.p.length) : c.m[1] && /^[+-]/.test(t) ? "!" : t;
            const $parseInt = (s, inv) => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              const t = $sign(String(s).replace(/\0+$/, "").replace($ws, ""), $culture(inv)); // .NET ignores trailing NULs
              if (!/^[+-]?\d+$/.test(t)) throw $bad(s);
              const n = Number(t) + 0;
              if (n < -2147483648 || n > 2147483647) throw new Error("Value was either too large or too small for an Int32.");
              return n;
            };
            // TryParse: set gives the variable the value, or 0 when the text isn't one.
            const $tryParse = (parse, s, inv, set, zero = 0) => { let v = zero, ok = true; try { v = parse(s, inv); } catch (e) { ok = false; } if (set) set(v); return ok; };
            const $parseDouble = (s, inv) => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              const c = $culture(inv), t = $sign(String(s).replace(/\0+$/, "").replace($ws, ""), c).replace(/^([^e]*e)(.+)/i, (_, a, b) => a + $sign(b, c)), k = t.indexOf(c.d);
              // Group separators only among the integer digits: not after the decimal separator, nor in the exponent.
              const e = k < 0 ? t.search(/[eE]/) : -1, head = k >= 0 ? t.slice(0, k) : e >= 0 ? t.slice(0, e) : t;
              if (head.replace(/^[+-]/, "").startsWith(c.g)) throw $bad(s); // a group separator comes after a digit
              if (c.d !== "." && c.g !== "." && t.includes(".")) throw $bad(s); // "1.5" isn't a number in French
              let i = head.split(c.g).join("");
              if (/^[+-] /.test(i)) throw $bad(s);
              if (c.g === "\u00a0" || c.g === "\u202f") i = i.replace(/ /g, ""); // .NET takes a typed space for either no-break space
              const n = i + (k >= 0 ? "." + t.slice(k + c.d.length) : e >= 0 ? t.slice(e) : "");
              if (/^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?$/.test(n)) return Number(n);
              if (/\0$/.test(s)) throw $bad(s); // NULs only after digits
              // Around these .NET trims any white space, a no-break space too.
              const w = s.trim(), z = $sign(w, c), u = z.replace(/^[+-]/, "").toLowerCase();
              // Only the culture's own symbols: "Infinity" invariantly, "\u221e" in most languages.
              if (z[0] === "-" && !w.startsWith(c.m)) throw $bad(s);
              if (u === c.inf.toLowerCase()) return z[0] === "-" ? -Infinity : Infinity;
              if (u === c.nan.toLowerCase()) return NaN;
              throw $bad(s);
            };

            """;

        /// <summary>
        /// A class's version, the last argument of the calls its Js helpers write. Last, and not in the class's name: a script
        /// of 1.3.1 or before, still running in an open tab, ignores it, and a library built with one has calls without it.
        /// </summary>
        public static string Tag(string name, string script) => "$v" + Version(name + "\n" + script).Substring(0, 8);

        /// <summary>A short, stable hash of the bundle (FNV-1a, 64 bits), for its URL and ETag.</summary>
        public static string Version(string bundle)
        {
            var hash = 14695981039346656037UL;
            foreach (var c in bundle)
            {
                hash ^= c;
                hash *= 1099511628211UL;
            }
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>The scripts a referenced assembly carries: [ClientScript(name, script)].</summary>
        public static IEnumerable<ClientScriptModel> FromAssembly(IAssemblySymbol assembly) =>
            Carried(assembly, ScriptsType)
                .Where(a => a.AttributeClass?.ToDisplayString() == ScriptAttributeName && a.ConstructorArguments.Length == 2)
                .Select(a => (Name: a.ConstructorArguments[0].Value as string, Script: a.ConstructorArguments[1].Value as string, Kinds: a.NamedArguments.FirstOrDefault(n => n.Key == "Kinds").Value.Value as string))
                .Where(x => x.Name is not null && x.Script is not null)
                .Select(x => new ClientScriptModel(x.Name!, x.Script!, x.Kinds));
    }
}
