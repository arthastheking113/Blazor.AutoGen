using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    // Everyday parts of .NET and C# that take more than a template: out and ref parameters, string.Format, StringBuilder, Queue,
    // Stack and iterators.
    internal sealed partial class JsTranslator
    {
        // ---------------------------------------------------------------- out and ref

        // A parameter passed by reference is { v }: what's read and written through it is the caller's variable.
        private static bool ByRef(IParameterSymbol p) => p.RefKind is RefKind.Out or RefKind.Ref;

        // What an out or ref argument gives: the caller's own { v } for its by-ref parameter, an element's $ref, or an object that
        // reads and writes the variable.
        private string RefArgument(ExpressionSyntax? e, SyntaxNode node)
        {
            e = e is null ? null : UnwrapParens(e);
            if (e is DeclarationExpressionSyntax { Designation: DiscardDesignationSyntax } || e is not null && _model.GetSymbolInfo(e, _ct).Symbol is IDiscardSymbol) return "{ v: null }";
            if (e is ConditionalExpressionSyntax { WhenTrue: RefExpressionSyntax yes, WhenFalse: RefExpressionSyntax no } either) return "(" + Condition(either.Condition) + " ? " + RefArgument(yes.Expression, yes) + " : " + RefArgument(no.Expression, no) + ")";
            if (e is not null && Refers(e) && Expr(e) is var refers && refers.EndsWith(".v", StringComparison.Ordinal)) return refers.Substring(0, refers.Length - 2);
            if (e is ElementAccessExpressionSyntax element && ElementAccess(element, write: true, byRef: true) is { } written && written.EndsWith(").v", StringComparison.Ordinal))
                // (.NET takes an array element's address, and so checks the index, before the call.)
                return written.StartsWith("$ref(", StringComparison.Ordinal) ? "($r => ($r.v, $r))(" + written.Substring(0, written.Length - 2) + ")" : written.Substring(0, written.Length - 2);
            if (e is { RawKind: FieldExpression } && FieldKeyword(e) is var backing) return _self is { } mine && backing.StartsWith(mine, StringComparison.Ordinal) ? "(($h) => (" + Accessors("$h" + backing.Substring(mine.Length)) + "))(" + mine + ")" : backing;
            var symbol = e switch
            {
                DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax declared } => _model.GetDeclaredSymbol(declared, _ct),
                IdentifierNameSyntax id => _model.GetSymbolInfo(id, _ct).Symbol,
                _ => null,
            };
            // An object's field: the object held, as C# takes the field's address once. (In a struct: what's in the struct's place.)
            if (e is MemberAccessExpressionSyntax inside && _model.GetSymbolInfo(e, _ct).Symbol is IFieldSymbol { ContainingType.IsValueType: true } part && IsOwnField(part))
                return "(($h) => (" + Accessors("$h()" + SlotAccess(part)) + "))(" + Place(inside.Expression) + ")";
            if (e is MemberAccessExpressionSyntax ofTuple && _model.GetSymbolInfo(e, _ct).Symbol is IFieldSymbol { ContainingType.IsTupleType: true } item)
                return "(($h) => (" + Accessors("$h()." + ItemName(item)) + "))(" + Place(ofTuple.Expression) + ")";
            if (e is IdentifierNameSyntax or MemberAccessExpressionSyntax && _model.GetSymbolInfo(e, _ct).Symbol is IFieldSymbol field && IsOwnField(field))
                return "(($h) => (" + Accessors("$h" + SlotAccess(field)) + "))(" + (e is MemberAccessExpressionSyntax through ? "$self(" + Expr(through.Expression) + ")" : _self ?? "$this") + ")";
            if (e is not null && _model.GetSymbolInfo(e, _ct).Symbol is IFieldSymbol { IsStatic: true, IsConst: false } shared && IsAppCode(shared.ContainingType)) return Accessors(StaticField(shared, e));
            if (symbol is IParameterSymbol kept && CapturedAccess(kept) is { } keptAccess) return "(($h) => (" + Accessors("$h" + keptAccess.Substring(_self!.Length)) + "))(" + _self + ")";
            if (symbol is IParameterSymbol p) return ByRef(p) ? Name(p.Name) : Accessors(Name(p.Name));
            if (symbol is not ILocalSymbol local) return Error(e ?? node, "what's given by reference is a variable, a parameter, a field, an element, or what a method of yours returns by reference");
            if (e is DeclarationExpressionSyntax && !_outs.Contains(local)) return Error(e, "an out variable can't be declared here; declare it in a statement");
            if (local.RefKind != RefKind.None && !_plainRefs.Contains(local)) return LocalName(local);
            return Accessors(LocalName(local));

            static string Accessors(string name) => "{ get v() { return " + name + "; }, set v($x) { " + name + " = $x; } }";
        }

        // ---------------------------------------------------------------- string.Format

        // string.Format("{0:N2} of {1}", a, b): an interpolated string, its format known when it's built. Null for another method.
        private string? Format(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (!(m.Name == "Format" && m.ContainingType.SpecialType == SpecialType.System_String || m.Name == "AppendFormat") || operation is null) return null;
            ExpressionSyntax? format = null;
            var invariant = "false";
            var values = new List<ExpressionSyntax>();
            foreach (var a in operation.Arguments.OrderBy(a => a.Parameter?.Ordinal))
            {
                if (a.Parameter is not { } p) continue;
                if (p.Name == "provider") { if (Written(a) is { } provider) invariant = Provider(provider); }
                else if (p.Name == "format") format = Written(a);
                else if (a.ArgumentKind == ArgumentKind.Explicit)
                {
                    // (The array written here: its values, whose types are known.)
                    if (p.Type is IArrayTypeSymbol && Written(a) is { } array && (UnwrapParens(array) switch { ArrayCreationExpressionSyntax x => x.Initializer, ImplicitArrayCreationExpressionSyntax x => x.Initializer, _ => null }) is { } items)
                    {
                        values.AddRange(items.Expressions);
                        continue;
                    }
                    if (p.Type is IArrayTypeSymbol || Written(a) is { } many && _model.GetTypeInfo(many, _ct).Type is IArrayTypeSymbol) return Error(inv, "string.Format with an array of values isn't supported; pass them one by one, or write $\"...\"");
                    if (Written(a) is { } value) values.Add(value);
                }
                else if (a.ArgumentKind != ArgumentKind.DefaultValue) values.AddRange(inv.ArgumentList.Arguments.Skip(p.Ordinal).Select(x => x.Expression));
            }
            if (format is null || _model.GetConstantValue(format, _ct) is not { HasValue: true, Value: string text }) return Error(inv, "string.Format needs a constant format here; write $\"...\"");
            return InCulture(invariant, inv, Filled);

            string Filled(string invariant)
            {
                var used = new List<int>();
                var sb = new StringBuilder("`");
                for (var i = 0; i < text.Length;)
                {
                    if (text[i] is '{' or '}' && i + 1 < text.Length && text[i + 1] == text[i]) { sb.Append(Plainly(text[i].ToString())); i += 2; continue; }
                    if (text[i] == '{')
                    {
                        var hole = Regex.Match(text.Substring(i), @"^\{\s*(\d+)\s*(?:,\s*(-?\d+)\s*)?(?::((?:[^{}])*))?\}");
                        if (!hole.Success || int.Parse(hole.Groups[1].Value, CultureInfo.InvariantCulture) is var at && at >= values.Count) return Error(format, "the format has a hole .NET would throw a FormatException for");
                        at = int.Parse(hole.Groups[1].Value, CultureInfo.InvariantCulture);
                        used.Add(at);
                        var shown = hole.Groups[3].Success ? FormatNumber(values[at], hole.Groups[3].Value, invariant, values[at]) : Shown(values[at], invariant);
                        if (hole.Groups[2].Success) shown = "$align(" + shown + ", " + hole.Groups[2].Value + ")";
                        sb.Append("${").Append(shown).Append('}');
                        i += hole.Length;
                        continue;
                    }
                    if (text[i] == '}') return Error(format, "the format has a } .NET would throw a FormatException for");
                    sb.Append(Plainly(text[i].ToString()));
                    i++;
                }
                // (Each value is evaluated once, in order: one used twice, or not at all, or out of order must not be able to tell.)
                if (!used.SequenceEqual(Enumerable.Range(0, values.Count)) && !values.All(IsPure)) return Error(inv, "assign the values to locals first: they aren't used once each, in order");
                return sb.Append('`').ToString();
            }
        }

        private static string Plainly(string text) =>
            Surrogates(text.Replace("\\", "\\\\").Replace("`", "\\`").Replace("$", "\\$").Replace("\r", "\\r").Replace("\n", "\\n"));

        // ---------------------------------------------------------------- StringBuilder

        private static bool IsBuilder(ITypeSymbol? t) => t?.ToDisplayString() is "System.Text.StringBuilder" or "System.Text.StringBuilder?";

        // sb.Append($"..."), AppendLine($"..."): through a handler, passed by reference, in C#. Null for another call.
        private string? Interpolated(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (!IsBuilder(m.ContainingType) || m.Parameters.Length == 0 || m.Parameters[m.Parameters.Length - 1].Type.Name != "AppendInterpolatedStringHandler" || inv.Expression is not MemberAccessExpressionSyntax ma) return null;
            var each = inv.ArgumentList.Arguments;
            var given = each.Last().Expression;
            string? culture = null;
            if (m.Parameters.Length != 1 || each.Count != 1)
            {
                if (m.Parameters.Length != 2 || each.Count != 2 || each.Any(x => x.NameColon is not null) || UnwrapParens(given) is not InterpolatedStringExpressionSyntax) return Error(inv, $"append the text with its culture: sb.{m.Name}(string.Create(CultureInfo.InvariantCulture, $\"...\"))");
                culture = Provider(each[0].Expression);
            }
            var builder = Wrap(Expr(ma.Expression));
            if (culture is null) return Whole(null);
            var code = InCulture(culture, given, Whole);
            // (The builder first: what's before the dot may change what holds the culture.)
            if (!code.StartsWith("(($in) =>", StringComparison.Ordinal)) return code;
            var receiver = builder;
            builder = "$sb";
            return "(($sb, $in) => " + Whole("$in") + ")(" + receiver + ", " + culture + ")";

            string Whole(string? culture)
            {
                string By(Func<string> write) { _cultureNext = culture; return write(); }
                var line = m.Name == "AppendLine" ? " + \"\\n\"" : "";
                // Piece by piece, as .NET's handler appends them: what's before a hole that throws, or reads the builder, is in it.
                if (UnwrapParens(given) is InterpolatedStringExpressionSyntax text && text.Contents.OfType<InterpolationSyntax>().Any(h => h.Expression is not (IdentifierNameSyntax or LiteralExpressionSyntax))
                    && !text.DescendantNodes().Any(n => n is AwaitExpressionSyntax)) // (with an await in it, C# makes the whole text first)
                    return builder + string.Concat(text.Contents.Select(c => ".add(" + By(() => Interpolated(text, c)) + ")")) + (line.Length > 0 ? ".add(\"\\n\")" : "");
                return builder + ".add(" + By(() => Expr(given)) + line + ")";
            }
        }

        // A StringBuilder's methods: what's appended is written as .NET writes it, by its type. Null for another type's.
        private string? BuilderCall(IMethodSymbol m, string? self, List<string> args, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (!IsBuilder(m.ContainingType) || self is null) return null;
            if (self.Length > 0 && self[0] == Binding) { _guard = true; self = self.Substring(1); }
            ExpressionSyntax? Given(int i) => ArgumentSyntaxFor(operation, i);
            var types = string.Join(",", m.Parameters.Select(p => p.Type is IArrayTypeSymbol a ? a.ElementType.Name + "[]" : p.Type.Name));
            string Shown(int i) => Given(i) is { } e ? Wrap(IsBuilder(_model.GetTypeInfo(e, _ct).Type) ? Wrap(Expr(e)) + "?.s ?? \"\"" : e is InterpolatedStringExpressionSyntax ? Expr(e) : Text(e)) : "\"\"";
            var code = (m.Name, m.Parameters.Length) switch
            {
                ("Append", 1) when types is not ("Char[]" or "ReadOnlyMemory" or "ReadOnlySpan") => ".add(" + Shown(0) + ")",
                ("Append", 1) when types == "Char[]" => ".add((" + args[0] + " ?? []).join(\"\"))",
                ("Insert", 2) when types == "Int32,Char[]" => ".insert(" + args[0] + ", (" + args[1] + " ?? []).join(\"\"))",
                ("Append", 2) when types == "Char,Int32" => ".add(" + args[0] + ".repeat($nonNeg(" + args[1] + ", \"repeatCount\")))",
                ("Append", 3) when types == "String,Int32,Int32" => ".add($sub(" + args[0] + ", " + args[1] + ", " + args[2] + "))",
                // (A line ends with \n, Environment.NewLine of .NET in the browser.)
                ("AppendLine", 0) => ".add(\"\\n\")",
                ("AppendLine", 1) => ".add(" + Shown(0) + " + \"\\n\")",
                ("Insert", 2) when types is not ("Int32,Char[]" or "Int32,ReadOnlySpan") => ".insert(" + args[0] + ", " + Shown(1) + ")",
                ("Remove", 2) => ".remove(" + args[0] + ", " + args[1] + ")",
                ("Replace", 2) when types == "String,String" => ".set({s}.split($nonEmpty(" + args[0] + ", \"oldValue\")).join(" + Wrap(args[1]) + " ?? \"\"))",
                ("Replace", 2) => ".set({s}.split(" + args[0] + ").join(" + args[1] + "))",
                ("Clear", 0) => ".set(\"\")",
                ("ToString", 0) => ".s",
                ("ToString", 2) => ".sub(" + args[0] + ", " + args[1] + ")",
                _ => null,
            };
            if (code is null) return Error(inv, $"StringBuilder.{m.Name} with these arguments isn't supported" + (m.Name == "AppendJoin" ? "; write Append(string.Join(separator, ...))" : ""));
            return code.Contains("{s}") ? "(($b) => $b" + code.Replace("{s}", "$b.s") + ")(" + self + ")" : self + code;
        }

        // ---------------------------------------------------------------- Queue and Stack

        private static bool IsDeque(ITypeSymbol? t) => t?.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.Queue<T>" or "System.Collections.Generic.Stack<T>";

        private string NewDeque(INamedTypeSymbol type, IMethodSymbol? ctor, List<string> args, BaseObjectCreationExpressionSyntax oc)
        {
            if (oc.Initializer is not null) return Error(oc.Initializer, "a Queue or a Stack has no initializer in C#");
            var stack = type.Name == "Stack" ? "true" : "false";
            var given = ctor?.Parameters.FirstOrDefault();
            if (given is null) return "new $Deque(" + stack + ")";
            if (given.Type.SpecialType == SpecialType.System_Int32) return "($cap(" + args[0] + "), new $Deque(" + stack + "))";
            return "new $Deque(" + stack + ", " + Items(oc.ArgumentList is { } list ? _model.GetTypeInfo(list.Arguments[0].Expression, _ct).Type : null, "$notNull(" + args[0] + ", \"collection\")") + (IsStructDto(type.TypeArguments[0]) ? ", $v => " + Copy(type.TypeArguments[0], "$v") : "") + ")";
        }

        // q.TryDequeue(out var x), TryPeek, s.TryPop: x is the item, or T's default. Null for another method.
        private string? DequeTry(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv) =>
            IsDeque(m.ContainingType) && m.Name is "TryDequeue" or "TryPeek" or "TryPop" && inv.Expression is MemberAccessExpressionSyntax ma
                ? Wrap(Expr(ma.Expression)) + ".tryTake(" + (m.Name == "TryPeek" ? "true" : "false") + ", " + (OutTarget(ArgumentSyntaxFor(operation, 0), inv) is { Length: > 0 } set ? m.Name == "TryPeek" && IsStructDto(m.ContainingType.TypeArguments[0]) ? "$x => (" + set.Substring(2) + ")(" + Copy(m.ContainingType.TypeArguments[0], "$x") + ")" : set.Substring(2) : "null") + ", " + Default(m.ContainingType.TypeArguments[0], inv) + ")"
                : null;

        private bool _cloneCast; // (int[])a.Clone(): the cast needn't ask what it is

        // Array.Copy(a, b, n), a.CopyTo(b, i), list.CopyTo(b), Array.Resize(ref a, n) and (T[])a.Clone(). Null for another method.
        private string? ArrayMove(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (operation is null || !(m.ContainingType.SpecialType == SpecialType.System_Array && m.Name is "Copy" or "CopyTo" or "Resize" or "Clone" || m.Name == "CopyTo" && IsList(m.ContainingType))) return null;
            var given = operation.Arguments.OrderBy(a => a.Parameter?.Ordinal).Select(Written).OfType<ExpressionSyntax>().ToList();
            var receiver = m.IsStatic ? null : (inv.Expression as MemberAccessExpressionSyntax)?.Expression;
            if (given.Count != m.Parameters.Length || !m.IsStatic && receiver is null || m.Parameters.Any(p => p.Type.SpecialType == SpecialType.System_Int64)) return null;
            ITypeSymbol? Item(ExpressionSyntax e) => ElementType(_model.GetTypeInfo(e, _ct).Type);
            if (Item(receiver ?? given[0]) is not { } item) return null;
            var copy = IsStructDto(item) ? "$v => " + Copy(item, "$v") : null;
            var self = receiver is null ? "" : "$self(" + Expr(receiver) + ")";
            // An array of more dimensions: its items are in .a, row by row, as Copy counts them.
            int Rank(ExpressionSyntax e) => _model.GetTypeInfo(e, _ct).Type is IArrayTypeSymbol a ? a.Rank : 1;
            var rank = Rank(receiver ?? given[0]);
            if (rank > 1 && m.Name == "Clone") return "(($g) => new $Grid($g.d, $g.a" + (copy is null ? ".slice()" : ".map(" + copy + ")") + "))(" + self + ")";
            if (m.Name == "Copy" && Rank(given[m.Parameters.Length == 3 ? 1 : 2]) != rank || rank > 1 && m.Name == "CopyTo") return Error(inv, "arrays of different dimensions aren't copied to each other: .NET throws a RankException");
            if (m.Name == "Clone")
            {
                var made = self + (copy is null ? ".slice()" : ".map(" + copy + ")");
                var told = inv.Expression is MemberAccessExpressionSyntax { Expression: var of } && !_cloneCast ? _model.GetTypeInfo(of, _ct).Type : null;
                return told is IArrayTypeSymbol ? Box(made, told) : made;
            }
            if (m.Name == "Resize") return "$resize(" + RefArgument(given[0], inv) + ", " + Expr(given[1]) + ", () => " + Wrap(Default(item, inv)) + ")";
            var args = given.Select(g => Expr(g) is var each && Rank(g) > 1 ? Wrap(each) + "?.a" : each).ToList();
            // from, its start, to, its start, how many (null: all)
            var (to, moves) = (m.IsStatic, args.Count) switch
            {
                (true, 5) => (given[2], args),
                (true, _) => (given[1], new List<string> { args[0], "0", args[1], "0", args[2] }),
                (_, 4) => (given[1], new List<string> { self, args[0], args[1], args[2], args[3] }),
                _ => (given[0], new List<string> { self, "0", args[0], args.Count > 1 ? args[1] : "0", "null" }),
            };
            if (!SymbolEqualityComparer.Default.Equals(Item(to), item)) return Error(inv, "copy between arrays of one type here; convert the items with Select");
            var listed = !m.IsStatic && args.Count == 4;
            return "$arrCopy(" + string.Join(", ", moves) + (copy is null && !listed ? "" : ", " + (copy ?? "null")) + (listed ? ", true" : "") + ")";
        }

        // ---------------------------------------------------------------- the framework's members written again (ClientMembers)

        // The C# that stands for a framework member with no template of its own; null when there's none (yet: see ClientFramework.Named).
        private IMethodSymbol? StandIn(ISymbol member)
        {
            var asked = member is IMethodSymbol { ReducedFrom: { } extension } ? extension : member;
            if (asked is { IsStatic: true, ContainingType: { } numbers } && OfNumber(asked, numbers) is { } known && !(member is IMethodSymbol written && MethodTemplate(written, _model.SyntaxTree.GetRoot(_ct)) is not null)) return known;
            if (!CanOwn || ClientSources.Original(_compilation) is null || asked.ContainingType is not { } of || WrittenAgain(of) || IsAppCode(of) || member is IMethodSymbol mine && MethodTemplate(mine, _model.SyntaxTree.GetRoot(_ct)) is not null) return null;
            var definition = of.OriginalDefinition;
            var name = MetadataName(definition).Replace('.', '_').Replace('`', '_').Replace('+', '_');
            if (_compilation.GetTypeByMetadataName(ClientMembers.Namespace + "." + name) is not { } holder) return null;
            static string Shown(ITypeSymbol t) => t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            var parameters = (asked as IMethodSymbol)?.OriginalDefinition.Parameters ?? ((IPropertySymbol)asked).OriginalDefinition.Parameters;
            var wanted = (asked.IsStatic ? new string[0] : new[] { Shown(definition) }).Concat(parameters.Select(p => p.RefKind + Shown(p.Type))).ToList();
            var arguments = of.TypeArguments.Concat((member as IMethodSymbol)?.TypeArguments ?? Enumerable.Empty<ITypeSymbol>()).ToArray();
            var found = holder.GetMembers(asked.Name).OfType<IMethodSymbol>().FirstOrDefault(m => m.DeclaredAccessibility == Accessibility.Public && m.TypeParameters.Length == arguments.Length
                && m.Parameters.Select((p, i) => i == 0 && !asked.IsStatic ? Shown(p.Type) : p.RefKind + Shown(p.Type)).SequenceEqual(wanted));
            return found is null || arguments.Length == 0 ? found : found.Construct(arguments);
        }

        // A number type's member for generic code (T.Zero, T.CreateChecked(x), a + b), as ClientGeneric writes it: s, of the interface or of the type itself.
        private IMethodSymbol? OfNumber(ISymbol s, ITypeSymbol type)
        {
            if (!CanOwn || !IsNumeric(type) && !IsWide(type) || type.SpecialType == SpecialType.None || _compilation.GetTypeByMetadataName(ClientMembers.Namespace + "." + ClientGeneric.Prefix + type.Name) is not { } holder) return null;
            var name = s.Name.Substring(s.Name.LastIndexOf('.') + 1); // (System.Numerics.INumberBase<System.Int32>.Zero)
            var parameters = (s as IMethodSymbol)?.Parameters ?? (s as IPropertySymbol)?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty;
            // (T.CreateChecked<int>(x): written for each type it may be given.)
            if (s is IMethodSymbol { TypeArguments: { Length: 1 } from }) return holder.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(m.Parameters[0].Type, Closed(from[0])));
            return holder.GetMembers(name).OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == parameters.Length
                && m.Parameters.Zip(parameters, (x, y) => (x, y)).All(p => p.y.RefKind == RefKind.None && SymbolEqualityComparer.Default.Equals(p.x.Type, Closed(p.y.Type))));
        }

        private bool IsOfNumber(ISymbol? s) => s is IMethodSymbol { ContainingType: { IsStatic: true } t } && t.Name.StartsWith(ClientGeneric.Prefix, StringComparison.Ordinal) && WrittenAgain(t);

        private string StandInCall(IMethodSymbol m, string? self, List<string> args, SyntaxNode node)
        {
            if (self is { Length: > 0 } && self[0] == Binding) { _guard = true; self = self.Substring(1); }
            if (self is not null) args.Insert(0, m.Parameters[0].Type.IsValueType || Attribute(m, TemplateAttributeName) is not null ? self : "$self(" + self + ")");
            return MethodTemplate(m, node) is { } template ? CallTemplate(template, null, args, node) : OwnMethod(m, node) is { } made ? made + "(" + string.Join(", ", args) + ")" : "undefined";
        }

        // ---------------------------------------------------------------- iterators

        private static bool Yields(SyntaxNode? body) =>
            body is not null && body.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)).Any(n => n is YieldStatementSyntax);

        // An iterator's body: a sequence that runs it from its start each time it's enumerated, on its own copies of the parameters.
        private void Iterator(IMethodSymbol m, BlockSyntax body, Writer w)
        {
            var enumerator = m.ReturnType.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerator_T;
            var later = m.ReturnType.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IAsyncEnumerable<T>";
            if (!enumerator && !later && m.ReturnType.OriginalDefinition.SpecialType != SpecialType.System_Collections_Generic_IEnumerable_T) Error(body, "an iterator returns IEnumerable<T> here");
            var ofStruct = _self == "$this" && m is { IsStatic: false, ContainingType.IsValueType: true };
            var names = string.Join(", ", (ofStruct ? new[] { "$this" } : new string[0]).Concat(m.Parameters.Select(p => Name(p.Name))));
            w.Line("return " + (enumerator ? "new $En(" : "") + (later ? "$later(() => (async function* (" : "$qLazy(() => (function* (") + names + ") {");
            w.Indent++;
            Statements(body.Statements, w);
            w.Indent--;
            w.Line("})(" + string.Join(", ", (ofStruct ? new[] { Copy(m.ContainingType, "$this") } : new string[0]).Concat(m.Parameters.Select(p => IsStructDto(p.Type) ? Copy(p.Type, Name(p.Name)) : Name(p.Name)))) + "))" + (enumerator ? ")" : "") + ";");
        }

        private static readonly Dictionary<string, string> Collections = MakeCollections();

        private static Dictionary<string, string> MakeCollections()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (type, add, take, tryTake) in new[] { ("Queue", "Enqueue", "Dequeue", "TryDequeue"), ("Stack", "Push", "Pop", "TryPop") })
            {
                var t = "System.Collections.Generic." + type + "<T>.";
                d[t + add + "(T)"] = "{this}.add({0})";
                d[t + take + "()"] = "{this}.take()";
                d[t + "Peek()"] = "{this}.peek()";
                d[t + "Count"] = "{this}.length";
                d[t + "Contains(T)"] = "$qContains({this}, {0})";
                d[t + "Clear()"] = "{this}.clear()";
                d[t + "ToArray()"] = "[...{this}]";
            }
            foreach (var x in new[] { "List", "HashSet", "Queue", "Stack", "Dictionary", "IEnumerable", "IList", "IReadOnlyList", "ICollection", "IReadOnlyCollection" })
                d["System.Collections.Generic." + x + (x == "Dictionary" ? "<TKey, TValue>" : "<T>") + ".GetEnumerator()"] = "new $En($notNull({this}))";
            foreach (var x in new[] { "System.Collections.IEnumerator", "System.Collections.Generic.IEnumerator<T>", "System.Collections.Generic.List<T>.Enumerator", "System.Collections.Generic.HashSet<T>.Enumerator", "System.Collections.Generic.Dictionary<TKey, TValue>.Enumerator", "System.Collections.Generic.Queue<T>.Enumerator", "System.Collections.Generic.Stack<T>.Enumerator" })
                (d[x + ".MoveNext()"], d[x + ".Current"], d[x + ".Dispose()"]) = ("{this}.$move()", "{this}.$cur", "{this}.$end()");
            (d["System.IDisposable.Dispose()"], d["System.IAsyncDisposable.DisposeAsync()"]) = ("{this}.$end()", "{this}.$endAsync()");
            d["System.Text.StringBuilder.Length"] = "{this}.length";
            return d;
        }
    }
}
