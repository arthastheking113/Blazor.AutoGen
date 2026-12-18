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
            var diagnostics = new List<DiagnosticInfo>();
            var name = type.ToDisplayString();
            void Problem(ISymbol at, string message) =>
                diagnostics.Add(new DiagnosticInfo(Diagnostics.InvalidClientOnly.Id, LocationInfo.From(at), new EquatableArray<string>(new[] { message })));

            var partial = type.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).OfType<TypeDeclarationSyntax>()
                .Any(d => d.Modifiers.Any(m => m.IsKind(SyntaxKind.PartialKeyword)));
            var fileLocal = type.IsFileLocal;
            var canEmit = type.IsStatic && partial && type.ContainingType is null && !type.IsGenericType && !fileLocal && type.TypeKind == TypeKind.Class;
            if (type.TypeKind != TypeKind.Class || !type.IsStatic || !partial)
                Problem(type, $"[ClientOnly] class '{name}' must be a 'static partial class': the generator adds its Js helpers to it.");
            if (type.ContainingType is not null || type.IsGenericType || fileLocal)
                Problem(type, $"[ClientOnly] class '{name}' can't be nested, generic or file-local.");

            var methods = new List<IMethodSymbol>();
            foreach (var member in type.GetMembers())
            {
                switch (member)
                {
                    case IMethodSymbol { MethodKind: MethodKind.Ordinary } m:
                        if (m.IsGenericMethod) Problem(m, $"[ClientOnly] method '{name}.{m.Name}' can't be generic: JavaScript has no type arguments.");
                        else if (m.IsExtensionMethod) Problem(m, $"[ClientOnly] method '{name}.{m.Name}' can't be an extension method.");
                        else if (m.IsPartialDefinition && m.PartialImplementationPart is null) Problem(m, $"[ClientOnly] method '{name}.{m.Name}' needs a body to translate.");
                        else methods.Add(m);
                        break;
                    case IMethodSymbol { MethodKind: MethodKind.StaticConstructor } m:
                        Problem(m, $"[ClientOnly] class '{name}' can't have a static constructor: it keeps no state.");
                        break;
                    case IMethodSymbol:
                        break; // accessors: their property is reported
                    case IFieldSymbol { IsConst: true }:
                    case IFieldSymbol { IsImplicitlyDeclared: true }:
                        break;
                    default:
                        if (!member.IsImplicitlyDeclared)
                            Problem(member, $"'{name}.{member.Name}': a [ClientOnly] class holds only methods and constants, since nothing it keeps would be shared between the browser and .NET.");
                        break;
                }
                if (member.Name == "Js" && !member.IsImplicitlyDeclared)
                    Problem(member, $"'{name}.Js' clashes with the generated Js class; rename it.");
            }
            foreach (var group in methods.GroupBy(m => m.Name).Where(g => g.Count() > 1))
                foreach (var m in group)
                    Problem(m, $"[ClientOnly] method '{name}.{m.Name}' is overloaded: a JavaScript object has one member per name. Rename one.");

            // Source order, so the script reads like the class.
            methods = methods.OrderBy(m => m.Locations.FirstOrDefault()?.SourceTree?.FilePath, System.StringComparer.Ordinal)
                .ThenBy(m => m.Locations.FirstOrDefault()?.SourceSpan.Start ?? 0).ToList();
            var (script, translation) = JsTranslator.Translate(type, methods, compilation, ct);
            diagnostics.AddRange(translation);

            var helpers = new List<HelperModel>();
            foreach (var m in methods.Where(m => m.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal))
            {
                var parameters = new List<HelperParameter>();
                IParameterSymbol? unsupported = null;
                foreach (var p in m.Parameters)
                {
                    var special = p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) switch // Element? too
                    {
                        "global::Blazor.AutoGen.Browser.Element" => "this",
                        "global::Blazor.AutoGen.Browser.Event" => "event",
                        _ => null,
                    };
                    var encoder = special is null ? Encoder(p.Type) : null;
                    if (special is null && encoder is null) { unsupported = p; break; }
                    parameters.Add(new HelperParameter(Identifier(p.Name), p.Type.ToDisplayString(TypeFormat), encoder, special, special is null ? CSharpDefault(p) : null));
                }
                if (unsupported is not null)
                {
                    diagnostics.Add(new DiagnosticInfo(Diagnostics.NoClientOnlyHelper.Id, LocationInfo.From(unsupported),
                        new EquatableArray<string>(new[] { $"{type.Name}.{m.Name}", type.Name, unsupported.Name })));
                    continue;
                }
                helpers.Add(new HelperModel(m.Name, new EquatableArray<HelperParameter>(parameters)));
            }

            var hasErrors = diagnostics.Any(d => d.Id != Diagnostics.NoClientOnlyHelper.Id);
            return new ClientOnlyModel(
                type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "",
                type.Name, JsTranslator.ScriptName(type), hasErrors ? null : JsMinifier.Minify(script), canEmit,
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
                SpecialType.System_Double or SpecialType.System_Single => Literal + "Number((double?){v})",
                _ => null,
            };
        }

        private static string? CSharpDefault(IParameterSymbol p)
        {
            if (!p.HasExplicitDefaultValue) return null;
            var value = p.ExplicitDefaultValue;
            if (value is null) return "default";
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

        /// <summary>The C# for this project's [ClientOnly] classes: their Js helpers, and their scripts as assembly attributes.</summary>
        public static string Emit(IReadOnlyList<ClientOnlyModel> models)
        {
            var sb = new StringBuilder(Shared.Header);
            foreach (var m in models.Where(m => m.Script is not null))
                sb.Append("[assembly: global::Blazor.AutoGen.ClientScriptAttribute(").Append(SymbolDisplay.FormatLiteral(m.ScriptName, quote: true))
                    .Append(", ").Append(SymbolDisplay.FormatLiteral(m.Script!, quote: true)).Append(")]\n");
            foreach (var m in models.Where(m => m.CanEmit))
            {
                var indent = m.Namespace.Length == 0 ? "" : "    ";
                if (m.Namespace.Length > 0) sb.Append("namespace ").Append(m.Namespace).Append("\n{\n");
                sb.Append(indent).Append("static partial class ").Append(m.Name).Append('\n').Append(indent).Append("{\n");
                sb.Append(indent).Append("    /// <summary>The JavaScript that calls each [ClientOnly] method in the browser, for an HTML event attribute:\n");
                sb.Append(indent).Append("    /// <c>onclick=\"@(").Append(m.Name).Append(".Js.Method(...))\"</c>. Runs without the server; needs the script from MapRemoteServices() on the page.</summary>\n");
                sb.Append(indent).Append("    [global::System.CodeDom.Compiler.GeneratedCode(\"Blazor.AutoGen\", null)]\n");
                sb.Append(indent).Append("    public static class Js\n").Append(indent).Append("    {\n");
                foreach (var h in m.Helpers)
                {
                    var parameters = string.Join(", ", h.Parameters.Where(p => p.Special is null)
                        .Select(p => p.Type + " " + p.Name + (p.Default is null ? "" : " = " + p.Default)));
                    var call = SymbolDisplay.FormatLiteral(Entry(m.ScriptName, h.Name), quote: true);
                    var args = h.Parameters.Select(p => p.Special is not null ? SymbolDisplay.FormatLiteral(p.Special, quote: true) : p.Encoder!.Replace("{v}", p.Name)).ToList();
                    var body = args.Count == 0
                        ? SymbolDisplay.FormatLiteral(Entry(m.ScriptName, h.Name) + ")", quote: true)
                        : call + " + \",\" + " + string.Join(" + \",\" + ", args) + " + \")\"";
                    sb.Append(indent).Append("        public static string ").Append(Identifier(h.Name)).Append('(').Append(parameters).Append(") => ").Append(body).Append(";\n");
                }
                sb.Append(indent).Append("    }\n").Append(indent).Append("}\n");
                if (m.Namespace.Length > 0) sb.Append("}\n");
            }
            return sb.ToString();
        }

        /// <summary>The script served to the browser: every class's script, in one function that shares <c>$B</c>.</summary>
        public static string Bundle(IReadOnlyList<ClientScriptModel> scripts)
        {
            var code = new StringBuilder(EntryRuntime);
            foreach (var s in scripts) code.Append(s.Script);
            var sb = new StringBuilder("\"use strict\";\n(($B) => {\n");
            foreach (var helper in HelpersFor(code.ToString())) sb.Append(helper);
            return JsMinifier.Minify(sb.Append(code).Append("})(globalThis.BlazorAutoGen ??= {});\n").ToString());
        }

        // The runtime's helpers the code needs, in the runtime's order: those it names, and the helpers those name, and so
        // on. A name in a string or a comment only adds a helper nobody calls, never leaves one out.
        internal static IEnumerable<string> HelpersFor(string code)
        {
            var needed = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>(Names(code));
            while (pending.Count > 0)
            {
                var name = pending.Pop();
                if (!HelperByName.TryGetValue(name, out var helper)) continue;
                foreach (var declared in helper.Declares) needed.Add(declared);
                if (!needed.Add(helper.Code)) continue;
                foreach (var used in helper.Uses) pending.Push(used);
            }
            return Helpers.Where(h => needed.Contains(h.Code)).Select(h => h.Code);
        }

        // $name, not part of a longer name (a$b, $b$c).
        private static readonly System.Text.RegularExpressions.Regex HelperName =
            new(@"(?<![\w$])\$[A-Za-z_][A-Za-z0-9_]*(?![\w$])", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        private static IEnumerable<string> Names(string code) =>
            HelperName.Matches(code).Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).Distinct();

        /// <summary>A top-level statement of the runtime: what it declares and the helpers it names.</summary>
        internal sealed class Helper
        {
            public Helper(string code, IReadOnlyList<string> declares, IReadOnlyList<string> uses) => (Code, Declares, Uses) = (code, declares, uses);
            public string Code { get; }
            public IReadOnlyList<string> Declares { get; }
            public IReadOnlyList<string> Uses { get; }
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
                return new Helper(code, declares, Names(code).Where(n => !declares.Contains(n)).ToList());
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
        private const string EntryRuntime =
            "const $report = (e, c, m) => {\n" +
            "  const h = $B.onError;\n" +
            "  if (typeof h === \"function\") { try { h(e, c + \".\" + m); return; } catch (x) { console.error(x); } }\n" +
            "  console.error(\"[ClientOnly] \" + c + \".\" + m + \" failed:\", e);\n" +
            "};\n" +
            "$B.$run = (c, m, ...a) => {\n" +
            "  const f = $B[c]?.[m];\n" +
            "  if (typeof f !== \"function\") { $report(new Error(c + \".\" + m + \" isn't in the loaded script: reload the page, or check that the server project references the project that declares \" + c + \".\"), c, m); return; }\n" +
            "  try { const r = f(...a); return r != null && typeof r.then === \"function\" ? r.then(undefined, e => $report(e, c, m)) : r; }\n" +
            "  catch (e) { $report(e, c, m); }\n" +
            "};\n";

        // What the translated code calls where an operator alone can't do what .NET does: integer division and remainder
        // (which throw on zero and on int.MinValue / -1), string arguments that .NET refuses when null or empty, and
        // throw as an expression, and the copy C# makes of a struct.
        private const string Runtime =
            "const $throw = e => { throw e; };\n" +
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
            "const $ref = (a, i, k) => { $range(i, a.length, k); if ($versioned(a, k)) $bump(a); return { get v() { return a[i]; }, set v(x) { a[i] = x; } }; };\n" +
            "const $sub = (s, i, n) => {\n" +
            // A number in a message is in the current culture, as .NET writes it ('−1' in Swedish).
            "  if (i < 0) throw new Error(\"startIndex ('\" + $numI(i) + \"') must be a non-negative value. (Parameter 'startIndex')\\nActual value was \" + $numI(i) + \".\");\n" +
            "  if (i > s.length) throw new Error(\"startIndex cannot be larger than length of string. (Parameter 'startIndex')\");\n" +
            "  if (n === undefined) return s.substring(i);\n" +
            "  if (n < 0) throw new Error(\"length ('\" + $numI(n) + \"') must be a non-negative value. (Parameter 'length')\\nActual value was \" + $numI(n) + \".\");\n" +
            "  if (i + n > s.length) throw new Error(\"Index and length must refer to a location within the string. (Parameter 'length')\");\n" +
            "  return s.substr(i, n);\n" +
            "};\n" +
            // A list's version, which every change to it moves, as .NET's List<T> keeps one (a symbol: JSON and spreads
            // leave it out).
            "const $ver = Symbol(\"version\");\n" +
            "const $bump = l => { l[$ver] = (l[$ver] | 0) + 1; return l; };\n" +
            // The index is checked first: a call that throws hasn't changed the list.
            "const $removeAt = (l, i) => { $range(i, l.length, 1); $bump(l).splice(i, 1); };\n" +
            "const $wi = (l, i, k) => { $range(i, l.length, k); if ($versioned(l, k)) $bump(l); return i; };\n" +
            "const $newList = a => { a[$ver] = 0; return a; };\n" +
            "const $insert = (l, i, x) => { if (!(i >= 0 && i <= l.length)) throw new Error(\"Index must be within the bounds of the List. (Parameter 'index')\"); $bump(l).splice(i, 0, x); };\n" +
            "const $cap = n => { if (n < 0) throw new Error(\"Non-negative number required. (Parameter 'capacity')\"); };\n" +
            "const $newArray = (n, f) => { if (n < 0) throw new Error(\"Arithmetic operation resulted in an overflow.\"); return Array.from(Array(n), f); };\n" +
            // A list's items, throwing as .NET's enumerator does when the list is changed meanwhile (its version or length).
            "const $each = l => !Array.isArray(l) ? l : { [Symbol.iterator]() {\n" +
            "  let i = 0; const n = l.length, v = l[$ver];\n" +
            "  return { next() {\n" +
            "    if (l.length !== n || l[$ver] !== v) throw new Error(\"Collection was modified; enumeration operation may not execute.\");\n" +
            "    return i < n ? { value: l[i++], done: false } : { value: undefined, done: true };\n" +
            "  } };\n" +
            "} };\n" +
            // Math where .NET throws, or gives another value.
            "const $abs = (x, min) => { if (x === min) throw new Error(\"Negating the minimum value of a twos complement number is invalid.\"); return Math.abs(x); };\n" +
            "const $mathSign = x => { if (Number.isNaN(x)) throw new Error(\"Function does not accept floating point Not-a-Number values.\"); return Math.sign(x) + 0; };\n" +
            "const $clamp = (x, min, max) => { if (min > max) throw new Error(\"'\" + $num(min) + \"' cannot be greater than \" + $num(max) + \".\"); return x < min ? min : x > max ? max : x; };\n" +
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
            "const $blank = s => s == null || $wsAll.test(s);\n" +
            "const $pad = (s, n, c, left) => { if (n < 0) throw new Error(\"totalWidth ('\" + $numI(n) + \"') must be a non-negative value. (Parameter 'totalWidth')\\nActual value was \" + $numI(n) + \".\"); return left ? s.padStart(n, c) : s.padEnd(n, c); };\n" +
            "const $eq = (a, b, ci) => (a ?? null) === (b ?? null) || !!ci && a != null && b != null && $ci(a) === $ci(b);\n" +
            "const $iota = c => { const k = c.charCodeAt(0); return k >= 0x1f80 && k <= 0x1fa7 && (k & 15) < 8 ? String.fromCharCode(k + 8) : k === 0x1fb3 || k === 0x1fc3 || k === 0x1ff3 ? String.fromCharCode(k + 9) : c; };\n" +
            "const $case = (s, up, inv) => {\n" +
            "  let r = \"\";\n" +
            "  for (const c of s) {\n" +
            "    if (!up && c === \"\\u0130\") { r += inv ? c : \"i\"; continue; }\n" +
            "    if (up && c === \"\\u0131\") { r += inv ? c : \"I\"; continue; }\n" +
            "    let m = up ? (inv ? c.toUpperCase() : c.toLocaleUpperCase()) : (inv ? c.toLowerCase() : c.toLocaleLowerCase());\n" +
            "    if (m.length !== c.length) m = up ? c.toUpperCase() : c.toLowerCase();\n" +
            "    if (m.length !== c.length) m = up ? $iota(c) : c;\n" +
            "    r += m;\n" +
            "  }\n" +
            "  return r;\n" +
            "};\n" +
            "const $ci = s => $case(s, true, true);\n" +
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
            "const $delay = ms => { if (ms < -1) throw new Error(\"The value needs to be either -1 (signifying an infinite timeout), 0 or a positive integer. (Parameter 'millisecondsDelay')\"); return new Promise(r => { if (ms !== -1) setTimeout(r, ms); }); };\n" +
            // byIndex: the Task<T> overloads, which throw the failure of the first task in their order instead.
            "const $whenAll = (ps, byIndex) => new Promise((ok, fail) => {\n" +
            "  const a = [...ps], out = new Array(a.length); let left = a.length, first = -1, failure;\n" +
            "  if (left === 0) { ok(out); return; }\n" +
            "  a.forEach((p, i) => Promise.resolve(p).then(v => { out[i] = v; }, e => { if (first < 0 || byIndex && i < first) { first = i; failure = e; } })\n" +
            "    .then(() => { if (--left === 0) first >= 0 ? fail(failure) : ok(out); }));\n" +
            "});\n" +
            Numbers;

        // Numbers as text, and text as numbers, the way .NET does it in the browser: in the current culture, which is the
        // browser's language (read once from Intl), or the invariant culture when the code asks for it. Text is .NET's
        // shortest round-trip form: "1.5" (or "1,5"), "1E+17", "1E-05", "-0", "∞" or "Infinity", "NaN".
        private const string Numbers = """
            const $invariant = { d: ".", g: ",", m: "-", inf: "Infinity", nan: "NaN" };
            let $current;
            const $culture = inv => inv ? $invariant : $current ??= (() => {
              try {
                const f = new Intl.NumberFormat(), c = { ...$invariant };
                for (const p of f.formatToParts(-1234.5)) {
                  if (p.type === "decimal") c.d = p.value;
                  else if (p.type === "group") c.g = p.value;
                  else if (p.type === "minusSign") c.m = p.value;
                }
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
                s = m.replace(".", c.d) + "E" + (e[0] === "-" ? c.m : "+") + (n < 10 ? "0" : "") + n;
              } else s = String(a).replace(".", c.d);
              return (x < 0 || Object.is(x, -0) ? c.m : "") + s;
            };
            const $num = (x, inv) => $fmt(x, inv, 1e17);
            const $numI = (x, inv) => x == null ? "" : x < 0 ? $culture(inv).m + String(x).slice(1) : String(x); // not -x: an engine may keep -2147483648 as an int32, whose negation overflows
            // A float: the fewest digits that read back as the same float (0.1f, not 0.100000001), E+ from 1E+09.
            const $numF = (x, inv) => {
              if (x == null || !Number.isFinite(x)) return $fmt(x, inv, 1e9);
              const f = Math.fround(x), a = Math.abs(f);
              let n = a;
              for (let p = 1; p <= 9; p++) { const t = Number(a.toPrecision(p)); if (Math.fround(t) === a) { n = t; break; } }
              return $fmt(f < 0 || Object.is(f, -0) ? -n : n, inv, 1e9);
            };
            const $ws = /^[\t-\r ]+|[\t-\r ]+$/g;
            const $bad = s => new Error("The input string '" + s + "' was not in a correct format.");
            const $sign = (t, c) => c.m !== "-" && t.startsWith(c.m) ? "-" + t.slice(c.m.length) : t;
            const $parseInt = (s, inv) => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              const t = $sign(String(s).replace($ws, ""), $culture(inv));
              if (!/^[+-]?\d+$/.test(t)) throw $bad(s);
              const n = Number(t) + 0;
              if (n < -2147483648 || n > 2147483647) throw new Error("Value was either too large or too small for an Int32.");
              return n;
            };
            const $parseDouble = (s, inv) => {
              if (s == null) throw new Error("Value cannot be null. (Parameter 's')");
              const c = $culture(inv), t = $sign(String(s).replace($ws, ""), c), k = t.indexOf(c.d);
              if ((k < 0 ? t : t.slice(0, k)).replace(/^[+-]/, "").startsWith(c.g)) throw $bad(s); // a group separator comes after a digit
              if (c.d !== "." && c.g !== "." && t.includes(".")) throw $bad(s); // "1.5" isn't a number in French
              let i = (k < 0 ? t : t.slice(0, k)).split(c.g).join("");
              if (c.g === "\u00a0" || c.g === "\u202f") i = i.replace(/ /g, ""); // .NET takes a typed space for either no-break space
              const n = i + (k < 0 ? "" : "." + t.slice(k + c.d.length));
              if (/^[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?$/.test(n)) return Number(n);
              const u = t.replace(/^[+-]/, "").toLowerCase();
              // Only the culture's own symbols: "Infinity" invariantly, "\u221e" in most languages.
              if (u === c.inf.toLowerCase()) return t[0] === "-" ? -Infinity : Infinity;
              if (u === c.nan.toLowerCase()) return NaN;
              throw $bad(s);
            };

            """;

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

        /// <summary>[assembly: ClientScript(name, script)] attributes of a referenced assembly.</summary>
        public static IEnumerable<ClientScriptModel> FromAssembly(IAssemblySymbol assembly) =>
            assembly.GetAttributes()
                .Where(a => a.AttributeClass?.ToDisplayString() == ScriptAttributeName && a.ConstructorArguments.Length == 2)
                .Select(a => (Name: a.ConstructorArguments[0].Value as string, Script: a.ConstructorArguments[1].Value as string))
                .Where(x => x.Name is not null && x.Script is not null)
                .Select(x => new ClientScriptModel(x.Name!, x.Script!));
    }
}
