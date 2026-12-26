using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    internal sealed partial class JsTranslator
    {
        // ---------------------------------------------------------------- regular expressions (see JsRegex)

        private const string RegexSpace = "System.Text.RegularExpressions.";

        private static bool IsRegex(ITypeSymbol? t, string name) => t?.ToDisplayString() is { } full && full.TrimEnd('?') == RegexSpace + name;

        private static readonly Dictionary<string, string> Regexes = new(StringComparer.Ordinal)
        {
            [RegexSpace + "Group.Success"] = "$self({this}).ok",
            [RegexSpace + "Group.Name"] = "{this}.name",
            [RegexSpace + "Capture.Value"] = "$self({this}).v",
            [RegexSpace + "Capture.Index"] = "{this}.i",
            [RegexSpace + "Capture.Length"] = "{this}.v.length",
            [RegexSpace + "Capture.ToString()"] = "$self({this}).v",
            [RegexSpace + "Match.Groups"] = "$self({this}).g",
            [RegexSpace + "Match.Empty"] = "$rxNone",
            [RegexSpace + "Match.NextMatch()"] = "$self({this}).next()",
            [RegexSpace + "Match.Result(string)"] = "$rxResult({this}, $notNull({0}, \"replacement\"))",
            [RegexSpace + "GroupCollection.Count"] = "{this}.length",
            [RegexSpace + "GroupCollection.ContainsKey(string)"] = "{this}.some($g => $g.name === {0})",
            [RegexSpace + "MatchCollection.Count"] = "{this}.length",
            [RegexSpace + "Regex.Escape(string)"] = "$rxEscape({0})",
            [RegexSpace + "Regex.IsMatch(string)"] = "{this}.at({0}, 0).ok",
            [RegexSpace + "Regex.Match(string)"] = "{this}.at({0}, 0)",
            [RegexSpace + "Regex.Matches(string)"] = "{this}.all({0})",
            [RegexSpace + "Regex.Count(string)"] = "{this}.all({0}).length",
            [RegexSpace + "Regex.Replace(string, string)"] = "{this}.replace({0}, {1})",
            [RegexSpace + "Regex.Replace(string, string, int)"] = "{this}.replace({0}, {1}, {2})",
            [RegexSpace + "Regex.Replace(string, " + RegexSpace + "MatchEvaluator)"] = "{this}.replace({0}, $notNull({1}, \"evaluator\"))",
            [RegexSpace + "Regex.Replace(string, " + RegexSpace + "MatchEvaluator, int)"] = "{this}.replace({0}, $notNull({1}, \"evaluator\"), {2})",
            [RegexSpace + "Regex.Split(string)"] = "{this}.split({0})",
            [RegexSpace + "Regex.Split(string, int)"] = "{this}.split({0}, {1})",
        };

        // Regex.IsMatch(s, "..."): as new Regex("...").IsMatch(s); one [GeneratedRegex] makes. Null for others.
        private string? RegexCall(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (GeneratedRegex(m) is { } generated)
                return GeneratedCode(generated, inv);
            if (!m.IsStatic || !IsRegex(m.ContainingType, "Regex") || m.Name == "Escape" || operation is null) return null;
            if (m.Parameters.Length < 2 || m.Parameters[1].Name != "pattern" || m.Parameters.Any(p => p.Type.Name is "ReadOnlySpan" or "TimeSpan")) return Error(inv, NotInBrowser(m));
            string? pattern = null;
            var options = 0;
            var rest = new List<string>();
            // (A replacement, or its function, comes after the text.)
            foreach (var p in m.Parameters)
            {
                var given = ArgumentSyntaxFor(operation, p.Ordinal);
                if (given is null) return Error(inv, "unsupported argument");
                if (p.Name == "pattern") { if (!Constant(given, out pattern)) return "undefined"; }
                else if (p.Name == "options") { if (_model.GetConstantValue(given, _ct) is { HasValue: true, Value: int o }) options = o; else return Error(given, "a regular expression's options must be a constant here"); }
                else rest.Add(Expr(given));
            }
            var key = RegexSpace + "Regex." + m.Name + "(" + string.Join(", ", m.Parameters.Where(p => p.Name is not ("pattern" or "options")).Select(p => TypeKey(p.Type))) + ")";
            return Regexes.TryGetValue(key, out var template) ? CallTemplate(template, RegexCode(pattern, options, inv), rest, inv) : Error(inv, NotInBrowser(m));
        }

        // What a method, or a property, marked [GeneratedRegex] gives.
        private string GeneratedCode(AttributeData generated, SyntaxNode inv)
        {
            // (Its cases are the invariant culture's, unless it names another.)
            var culture = generated.ConstructorArguments.Length > 2 ? generated.ConstructorArguments[generated.ConstructorArguments.Length - 1].Value as string : null;
            if (!string.IsNullOrEmpty(culture)) return Error(inv, "a [GeneratedRegex] with a culture's name isn't supported; leave it out, and its cases are the invariant culture's");
            return RegexCode(generated.ConstructorArguments[0].Value as string, generated.ConstructorArguments.Skip(1).FirstOrDefault() is { Kind: TypedConstantKind.Enum, Value: int how } ? how | 512 : 512, inv);
        }

        public static AttributeData? GeneratedRegex(ISymbol m) => m.GetAttributes().FirstOrDefault(a => IsRegex(a.AttributeClass, "GeneratedRegexAttribute") && a.ConstructorArguments.Length > 0);

        private bool Constant(ExpressionSyntax e, out string? text)
        {
            text = _model.GetConstantValue(e, _ct) is { HasValue: true, Value: string s } ? s : null;
            if (text is null) Error(e, "a regular expression must be a constant here: it's made into the browser's when the app is built");
            return text is not null;
        }

        // new Regex("..."), new Regex("...", options)
        private string NewRegex(ObjectCreation given)
        {
            if (given.Node.ArgumentList is not { Arguments: { Count: 1 or 2 } args }) return Error(given.Node, "this constructor of Regex isn't supported; use new Regex(pattern) or new Regex(pattern, options)");
            if (!Constant(args[0].Expression, out var pattern)) return "undefined";
            var options = 0;
            if (args.Count == 2)
                if (_model.GetConstantValue(args[1].Expression, _ct) is { HasValue: true, Value: int o }) options = o;
                else return Error(args[1], "a regular expression's options must be a constant here");
            return RegexCode(pattern, options, given.Node);
        }

        private readonly struct ObjectCreation
        {
            public ObjectCreation(BaseObjectCreationExpressionSyntax node) => Node = node;
            public BaseObjectCreationExpressionSyntax Node { get; }
        }

        private string RegexCode(string? pattern, int options, SyntaxNode node)
        {
            if (pattern is null) return Error(node, "a regular expression can't be null");
            var (source, groups, why) = JsRegex.Read(pattern, options);
            if (why is not null) return Error(node, $"the regular expression has {why}, which the browser's don't do as .NET's; write it another way");
            return "$rx(" + Str(source) + ", " + "[" + string.Join(", ", groups.Select(g => "[" + g.Number.ToString(CultureInfo.InvariantCulture) + ", " + Str(g.Name) + "]")) + "], " + Str(pattern) + ")";
        }
    }
}
