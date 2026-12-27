using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    internal sealed partial class JsTranslator
    {
        // ---------------------------------------------------------------- JsonSerializer (the types' reading and writing: JsonShape, JsonWrite)

        // How the JSON being translated is written and read. Http's is .NET's for the web: camelCase names in any case, numbers from
        // strings. JsonSerializer's own isn't, unless its options say so, and its text is the value: escapes and numbers as .NET writes them.
        private sealed class JsonHow
        {
            public bool Camel, AnyCase, FromText, Indented, Text;
            public string? Unknown; // the option that isn't known here
        }

        private static readonly JsonHow Web = new() { Camel = true, AnyCase = true, FromText = true };
        private JsonHow _json = Web;

        // A property's name in the JSON's text; the object in the browser has it as JsonName.
        private string TextName(IPropertySymbol p) =>
            _json.Camel || p.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonPropertyNameAttribute") ? JsonName(p) : p.Name;

        private string? JsonText(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (m.ContainingType.ToDisplayString() != "System.Text.Json.JsonSerializer" || operation is null) return null;
            var writes = m.Name == "Serialize";
            if (!writes && m.Name != "Deserialize" || m.TypeArguments.Length != 1 || m.Parameters.Length != 2 || m.Parameters[1].Type.Name != "JsonSerializerOptions"
                || !writes && !IsString(m.Parameters[0].Type))
                return Error(inv, NotInBrowser(m) + "; Serialize(value) and Deserialize<T>(text), with or without options, have");
            var how = new JsonHow { Text = true };
            if (ArgumentSyntaxFor(operation, 1) is { } options && !IsNullLiteral(options) && !JsonOptions(options, how, 0))
                return Error(options, (how.Unknown is { } unknown ? $"'{unknown}' isn't supported here with this value; the options can be " : "the options must be written in the call, or be a static readonly field of this project that nothing changes: ") + "JsonSerializerOptions.Web, or new JsonSerializerOptions { ... } with constant WriteIndented, "
                    + "PropertyNameCaseInsensitive, NumberHandling (AllowReadingFromString) and PropertyNamingPolicy (JsonNamingPolicy.CamelCase)");
            var value = Arguments(operation.Arguments.Where(a => a.Parameter?.Ordinal == 0), inv.ArgumentList).Single();
            var (saved, wide) = (_json, _wide);
            _json = how;
            _wide = false;
            try
            {
                if (writes)
                {
                    var writer = JsonWrite(Closed(m.TypeArguments[0]), inv);
                    return "$jsonText(" + (_wide ? "$stringify" : "JSON.stringify") + "((" + (writer is null ? value : writer + "(" + value + ")") + ") ?? null" + (how.Indented ? _wide ? ", 2" : ", null, 2" : "") + "))";
                }
                var shape = JsonShape(Closed(m.TypeArguments[0]), inv);
                var parsed = "$jsonParse(" + value + (_wide ? ", $raw" : "") + ")";
                return shape is null ? parsed : "(" + shape + ")(" + parsed + ", \"$\")";
            }
            finally { (_json, _wide) = (saved, wide); }
        }

        // What the options say, where they're written; false for one that isn't known here.
        private bool JsonOptions(ExpressionSyntax e, JsonHow how, int depth)
        {
            e = UnwrapParens(e);
            void ForWeb() => (how.Camel, how.AnyCase, how.FromText) = (true, true, true);
            switch (ModelOf(e).GetSymbolInfo(e, _ct).Symbol)
            {
                case IPropertySymbol { IsStatic: true, Name: "Web" or "Default" } known when known.ContainingType.Name == "JsonSerializerOptions":
                    if (known.Name == "Web") ForWeb();
                    return true;
                case IFieldSymbol { IsStatic: true, IsReadOnly: true } f when depth < 4:
                    // (Another project's may change where that isn't recorded, but for a private one.)
                    return Source(f).FirstOrDefault() is { } code && (ClientSources.ProjectOf(code.SyntaxTree) is null || f.DeclaredAccessibility == Accessibility.Private) && code.GetSyntax(_ct) is VariableDeclaratorSyntax { Initializer.Value: { } made } && !Changed(f) && JsonOptions(made, how, depth + 1);
            }
            if (e is not BaseObjectCreationExpressionSyntax creation || ModelOf(e).GetTypeInfo(e, _ct).Type?.ToDisplayString() != "System.Text.Json.JsonSerializerOptions") return false;
            if (creation.ArgumentList is { Arguments.Count: > 0 } given)
            {
                if (given.Arguments.Count != 1 || ModelOf(e).GetConstantValue(given.Arguments[0].Expression, _ct) is not { HasValue: true, Value: int defaults }) return false;
                if (defaults == 1) ForWeb(); else if (defaults != 0) return false;
            }
            foreach (var set in creation.Initializer?.Expressions ?? default)
            {
                if (set is not AssignmentExpressionSyntax { Left: IdentifierNameSyntax name, Right: var right }) return false;
                var constant = ModelOf(e).GetConstantValue(right, _ct);
                switch (name.Identifier.ValueText)
                {
                    case "WriteIndented" when constant is { HasValue: true, Value: bool on }: how.Indented = on; break;
                    case "PropertyNameCaseInsensitive" when constant is { HasValue: true, Value: bool on }: how.AnyCase = on; break;
                    case "NumberHandling" when constant is { HasValue: true, Value: int numbers } && numbers is 0 or 1: how.FromText = numbers == 1; break;
                    case "PropertyNamingPolicy" when constant is { HasValue: true, Value: null }: how.Camel = false; break;
                    case "PropertyNamingPolicy" when ModelOf(e).GetSymbolInfo(right, _ct).Symbol is IPropertySymbol { Name: "CamelCase", ContainingType.Name: "JsonNamingPolicy" }: how.Camel = true; break;
                    default: how.Unknown = name.Identifier.ValueText; return false;
                }
            }
            return true;
        }

        // Whether options kept in a field may be changed after they're made (X.WriteIndented = true, Configure(X), X = ...): they're
        // used in another way than given to a method that reads or writes JSON.
        private bool Changed(IFieldSymbol f)
        {
            foreach (var tree in _compilation.SyntaxTrees)
            {
                if (tree.GetText(_ct).ToString().IndexOf(f.Name, StringComparison.Ordinal) < 0) continue;
                foreach (var name in tree.GetRoot(_ct).DescendantNodes().OfType<IdentifierNameSyntax>().Where(x => x.Identifier.ValueText == f.Name))
                {
                    ExpressionSyntax used = name.Parent is MemberAccessExpressionSyntax of && of.Name == name ? of : name;
                    var called = (used.Parent as ArgumentSyntax)?.Parent?.Parent is InvocationExpressionSyntax call
                        ? (call.Expression is MemberAccessExpressionSyntax on ? on.Name : call.Expression as SimpleNameSyntax)?.Identifier.ValueText ?? "" : "";
                    if (called.StartsWith("Serialize", StringComparison.Ordinal) || called.StartsWith("Deserialize", StringComparison.Ordinal) || called.EndsWith("JsonAsync", StringComparison.Ordinal)) continue;
                    if (SymbolEqualityComparer.Default.Equals(ModelOf(name).GetSymbolInfo(name, _ct).Symbol, f)) return true;
                }
            }
            return false;
        }

        private SemanticModel ModelOf(SyntaxNode node) => node.SyntaxTree == _model.SyntaxTree ? _model : Model(node.SyntaxTree);
    }
}
