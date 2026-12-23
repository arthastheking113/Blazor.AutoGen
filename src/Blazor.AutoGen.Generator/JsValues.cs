using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    // What .NET knows of a value from its type and a JavaScript object doesn't: how it's equal to another (records, structs,
    // tuples and anonymous types, by their members), and its text. Both come from the static type, as functions written into the
    // script. And tuples: { Item1, Item2... } objects, copied as the structs they are, and taken apart by JavaScript's destructuring.
    internal sealed partial class JsTranslator
    {
        private static bool IsTuple(ITypeSymbol? t) => Underlying(t) is INamedTypeSymbol { IsTupleType: true };

        private static IEnumerable<IFieldSymbol> Elements(ITypeSymbol tuple) => ((INamedTypeSymbol)Underlying(tuple)!).TupleElements;

        private static string ItemName(IFieldSymbol f) => (f.CorrespondingTupleField ?? f).Name;

        private static string TypeId(ITypeSymbol t) =>
            t.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + (t.ContainingAssembly is { } a ? ", " + a.Name : "");

        private static IEnumerable<INamedTypeSymbol> Bases(ITypeSymbol type)
        {
            for (var t = type as INamedTypeSymbol; t is not null && t.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType); t = t.BaseType) yield return t;
        }

        // ---------------------------------------------------------------- equality

        // The function that gives a value a key such that two are equal in .NET (EqualityComparer<T>.Default) when their keys
        // are (null: the value is its own key), or why there's none.
        private (string? Key, string? Why) Equality(ITypeSymbol type)
        {
            if (Unkeyed(type) is { } why) return (null, why);
            if (OwnKey(type) is { } own) return (own, null);
            if (!ByMembers(type)) return (null, null);
            var code = KeyCode(type, new Dictionary<string, string>(StringComparer.Ordinal), out var inner);
            return inner is not null ? (null, inner) : ("$keyed(" + Str(TypeId(type)) + ", () => " + code + ")", null);
        }

        private string? EqualityKey(ITypeSymbol? type) => type is null ? null : Equality(type).Key;

        private bool ByMembers(ITypeSymbol t) => IsStructDto(t) || t.IsAnonymousType || Underlying(t) is { IsRecord: true };

        private string? Unkeyed(ITypeSymbol item)
        {
            if (IsDelegate(item)) return DelegateEquality;
            if (Untyped(item)) return UntypedReason;
            if (IsTuple(item)) return null;
            // (A record equals only one of its own type, which the object doesn't carry.)
            if (item is INamedTypeSymbol { IsRecord: true } record && Below(record, _ => true))
                return $"records of types deriving from '{record.Name}' may be among these, and records of two types aren't equal in .NET: a JavaScript object doesn't carry its type; compare their properties";
            if (HasOwnEquals(Underlying(item)!) && !(Underlying(item)!.IsRecord && !OwnRecordEquals(Underlying(item)!)) || EqualsBelow(item))
                return $"'{item.ToDisplayString()}' (or a type deriving from it) defines Equals: .NET finds it by value with that code, which isn't in the browser; compare its properties";
            if (item.IsValueType && !IsStructDto(item) && !IsNumeric(item) && !IsWide(Underlying(item)) && !IsTime(item) && !IsBool(item) && !IsChar(item) && Underlying(item) is { TypeKind: not TypeKind.Enum } framework
                && framework.ToDisplayString() is not "System.Guid")
                return $"'{item.ToDisplayString()}' items are found by value in .NET, and here they are JSON's text or objects, which one value may have several of";
            return null;
        }

        // A record whose Equals is written in its source, not made by the compiler (as every record's otherwise is).
        private bool OwnRecordEquals(ITypeSymbol t) => Bases(t).Any(b => b.GetMembers("Equals").OfType<IMethodSymbol>()
            .Any(m => m.DeclaringSyntaxReferences.Any(r => r.GetSyntax(_ct) is MethodDeclarationSyntax)));

        // ($v) => its members' keys as one text. making: the types being written, for one that holds itself (a tree of records).
        private string KeyCode(ITypeSymbol type, Dictionary<string, string> making, out string? why)
        {
            why = null;
            var id = TypeId(Underlying(type)!);
            if (making.TryGetValue(id, out var known)) return known;
            var name = making[id] = "$k" + making.Count;
            List<(ITypeSymbol Type, string Access)> members;
            if (IsTuple(type)) members = Elements(type).Select(f => (f.Type, "." + ItemName(f))).ToList();
            else
            {
                var t = (INamedTypeSymbol)Underlying(type)!;
                if (Bases(t).SelectMany(b => b.GetMembers().OfType<IFieldSymbol>()).FirstOrDefault(f => !f.IsStatic && !f.IsImplicitlyDeclared) is { } field)
                {
                    why = $"'{field.ContainingType.Name}.{field.Name}' is a field, which takes part in .NET's equality and isn't in the JavaScript object; make it a property";
                    return "0";
                }
                members = Members(t).Where(IsData).Select(p => (p.Type, Access(p))).ToList();
            }
            var parts = new List<string>();
            foreach (var (memberType, access) in members)
            {
                if (Unkeyed(memberType) is { } inner) { why = $"'{type.ToDisplayString()}' has '{access.TrimStart('.')}': {inner}"; return "0"; }
                if (ByMembers(memberType))
                {
                    parts.Add(KeyCode(memberType, making, out why) + "($v" + access + ")");
                    if (why is not null) return "0";
                }
                else if (OwnKey(memberType) is { } own) parts.Add(own + "($v" + access + ")");
                else parts.Add(memberType.IsValueType || IsString(memberType) ? "$v" + access : "$id($v" + access + ")");
            }
            making.Remove(id);
            return "(function " + name + "($v) { return $v == null ? null : $vk(" + string.Join(", ", parts) + "); })";
        }

        // a == b of records, record structs and tuples (whose elements are compared by ==, not Equals: NaN isn't NaN). Null for others.
        private string? ValueEquality(BinaryExpressionSyntax b)
        {
            ITypeSymbol? TypeOf(ExpressionSyntax e) => _model.GetTypeInfo(e, _ct) is var info ? info.Type ?? info.ConvertedType : null;
            var (left, right) = (TypeOf(b.Left), TypeOf(b.Right));
            if (left is null || right is null) return null;
            var not = b.IsKind(SyntaxKind.NotEqualsExpression);
            if (IsTuple(left) && IsTuple(right))
                return IsNullable(left) || IsNullable(right) ? Error(b, "== of tuples that may be null isn't supported; test them for null first")
                    : (not ? "!" : "") + "(($a, $b) => " + Pairwise(left, right, "$a", "$b", b) + ")(" + Expr(b.Left) + ", " + Expr(b.Right) + ")";
            if (Underlying(left) is not { IsRecord: true } && Underlying(right) is not { IsRecord: true }) return null;
            if (!_compilation.ClassifyConversion(Underlying(left)!, Underlying(right)!).IsIdentity) return Error(b, "records of two types are compared by their .NET types too, which JavaScript objects don't carry; compare their properties");
            var (key, why) = Equality(left);
            if (why is not null) return Error(b, why);
            return "(($k, $a, $b) => $k($a) " + (not ? "!==" : "===") + " $k($b))(" + key + ", " + Expr(b.Left) + ", " + Expr(b.Right) + ")";
        }

        private string Pairwise(ITypeSymbol left, ITypeSymbol right, string a, string b, SyntaxNode node)
        {
            var parts = new List<string>();
            foreach (var (x, y) in Elements(left).Zip(Elements(right), (x, y) => (x, y)))
            {
                var (p, q) = (a + "." + ItemName(x), b + "." + ItemName(y));
                if (IsTuple(x.Type) && IsTuple(y.Type) && !IsNullable(x.Type) && !IsNullable(y.Type)) { parts.Add(Pairwise(x.Type, y.Type, p, q, node)); continue; }
                if (IsChar(x.Type) != IsChar(y.Type)) return Error(node, "a char and a number aren't compared inside tuples; compare the elements");
                var (key, why) = Equality(x.Type);
                if (IsWide(Underlying(x.Type)) != IsWide(Underlying(y.Type))) why = "tuples of these types can't be compared here; compare the elements";
                if (OwnKey(x.Type) is not null && why is null) key = null;
                if (why is null && key is not null && (Underlying(x.Type) is not { IsRecord: true } || !SymbolEqualityComparer.Default.Equals(Underlying(x.Type), Underlying(y.Type))))
                    why = "tuples of these types can't be compared here; compare the elements";
                if (why is not null) return Error(node, why);
                if (OwnKey(x.Type) is { } own) { parts.Add(own + "(" + p + ") === " + own + "(" + q + ")"); continue; }
                parts.Add(key is not null ? key + "(" + p + ") === " + key + "(" + q + ")" : "(" + p + " ?? null) === (" + q + " ?? null)");
            }
            return "(" + string.Join(" && ", parts) + ")";
        }

        // ---------------------------------------------------------------- text

        // The function that writes a value of this type as its ToString() does (null as ""), or why there's none.
        private (string? Write, string? Why) TextOf(ITypeSymbol type)
        {
            var code = TextCode(type, new Dictionary<string, string>(StringComparer.Ordinal), out var why);
            return why is null ? (code, null) : (null, why);
        }

        // An enum's value as its member's name (or its flags' names), a value without one as its number; null: see FlagsText.
        private static string? EnumText(INamedTypeSymbol e) => OneNameEach(e) ? "($v => $v == null ? \"\" : " + EnumNames(e) + "[$v] ?? $numI($v))" : FlagsText(e);

        private string TextCode(ITypeSymbol type, Dictionary<string, string> making, out string? why)
        {
            why = null;
            var t = Underlying(type)!;
            if (IsString(t) || IsChar(t) || IsBool(t)) return "$text";
            if (t is INamedTypeSymbol { TypeKind: TypeKind.Enum } e)
            {
                if (EnumText(e) is { } named) return named;
                why = $"'{e.Name}' has members of one value (or negative flags), which .NET names in a way JavaScript can't; cast it to int or use a switch";
                return "0";
            }
            if (IsNumeric(t) || IsWide(t)) return NumberText(t);
            if (IsTime(t)) return "($v => " + TimeText(TimeOf(t), "$v", "\"\"", "false") + ")";
            if (t.ToDisplayString() == "System.Guid") return "$text";
            if (TextDefault(t) is not null || Untyped(t) || IsDelegate(t) || IsBrowserType(t) || IsTask(t))
            {
                why = $"'{type.ToDisplayString()}' has no text form in JavaScript";
                return "0";
            }
            var id = TypeId(t);
            if (making.TryGetValue(id, out var known)) return known;
            if (IsTuple(t)) return Written("(", Elements(t).Select(f => ("", f.Type, "." + ItemName(f))), ")", out why);
            if (t is INamedTypeSymbol { IsAnonymousType: true } a)
                return Written("{ ", a.GetMembers().OfType<IPropertySymbol>().Select(p => (p.Name + " = ", p.Type, Access(p))), " }", out why);
            if (t is INamedTypeSymbol n && IsAppCode(n))
            {
                if (Bases(n).FirstOrDefault(b => b.GetMembers().OfType<IMethodSymbol>().Any(m => m.Name is "ToString" or "PrintMembers" && !m.IsStatic
                        && (b.IsRecord ? m.DeclaringSyntaxReferences.Any(r => r.GetSyntax(_ct) is MethodDeclarationSyntax) : m.Name == "ToString" && m.Parameters.Length == 0))) is { } own)
                {
                    var written = own.GetMembers("ToString").OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == 0 && Source(m).Length > 0);
                    if (CanOwn && written is not null && !own.IsGenericType && !Below(n, _ => true) && OwnMethod(written, written.DeclaringSyntaxReferences[0].GetSyntax(_ct)) is { } mine) return "($v => $v == null ? \"\" : " + mine + "($v))";
                    why = $"'{own.Name}' writes itself with .NET code (ToString), which isn't in the browser; write its properties";
                    return "0";
                }
                if (Below(n, _ => true))
                {
                    why = $"a value of a type deriving from '{n.Name}' writes its own type's name (and a record its properties), and a JavaScript object doesn't carry its type; write its properties";
                    return "0";
                }
                if (n.IsRecord)
                {
                    if (Bases(n).SelectMany(b => b.GetMembers()).Any(m => m is IFieldSymbol { IsStatic: false, IsImplicitlyDeclared: false, DeclaredAccessibility: Accessibility.Public } or IPropertySymbol { IsOverride: true, Name: not "EqualityContract" }))
                    {
                        why = $"'{n.Name}' has public fields or overridden properties, which its text shows in .NET's own order; write its properties";
                        return "0";
                    }
                    var printed = Bases(n).Reverse().SelectMany(b => b.GetMembers().OfType<IPropertySymbol>())
                        .Where(p => !p.IsStatic && !p.IsIndexer && p.DeclaredAccessibility == Accessibility.Public && p.GetMethod is not null).ToList();
                    // (A computed one is written too, by its getter.)
                    foreach (var p in printed)
                        if (!IsData(p) && !Getter(p) && (!CanOwn || Source(p).Length == 0 && RecordedScript(p.ContainingType, ComputedKey(p)) is not { } known2 || Source(p).Length == 0 && RecordedScript(p.ContainingType, ComputedKey(p))!.StartsWith("!", StringComparison.Ordinal)))
                        {
                            why = $"'{n.Name}.{p.Name}' is computed by .NET code, and the record's text shows it; write the properties";
                            return "0";
                        }
                    return Written(n.Name + " { ", printed.Select(p => (p.Name + " = ", p.Type, IsData(p) || Getter(p) ? Access(p) : "\u0003" + Computed(p, p.DeclaringSyntaxReferences.Select(r => r.GetSyntax(_ct)).FirstOrDefault() ?? _model.SyntaxTree.GetRoot(_ct)))), printed.Count > 0 ? " }" : "}", out why);
                }
            }
            if (IsBuilder(t)) return "($v => $v?.s ?? \"\")";
            // Any other class or struct writes its type's name; a query, one of .NET's internal types.
            if (t is IArrayTypeSymbol || IsList(t) || IsHash(t) || t is INamedTypeSymbol m2 && IsAppCode(m2)) return "($v => $v == null ? \"\" : " + Str(ClrTypeName(t)) + ")";
            why = $"'{type.ToDisplayString()}' has no text form in JavaScript";
            return "0";

            string Written(string start, IEnumerable<(string Label, ITypeSymbol Type, string Access)> members, string end, out string? bad)
            {
                bad = null;
                var name = making[id] = "$t" + making.Count;
                var parts = new List<string>();
                foreach (var (label, memberType, access) in members)
                {
                    parts.Add(label + "${" + TextCode(memberType, making, out bad) + (access[0] == '\u0003' ? "(" + access.Substring(1) + "($v))}" : "($v" + access + ")}"));
                    if (bad is not null) { bad = $"'{type.ToDisplayString()}' has '{access.TrimStart('.')}': {bad}"; return "0"; }
                }
                making.Remove(id);
                return "(function " + name + "($v) { return $v == null ? \"\" : `" + start + string.Join(", ", parts) + end + "`; })";
            }
        }

        // ---------------------------------------------------------------- tuples and deconstruction

        private string Tuple(TupleExpressionSyntax t)
        {
            var info = _model.GetTypeInfo(t, _ct);
            if (!IsTuple(info.ConvertedType) && !IsTuple(info.Type)) return Error(t, "the tuple's type can't be resolved");
            return "{ " + string.Join(", ", t.Arguments.Select((a, i) => "Item" + (i + 1).ToString(CultureInfo.InvariantCulture) + ": " + Wrap(Value(a.Expression)))) + " }";
        }

        // The members a value is taken apart into: a tuple's items, a record's positional properties, a pair's key and value.
        // Null when .NET code does it (your own Deconstruct).
        private List<(ITypeSymbol Type, string Name)>? Parts(ITypeSymbol? type, int count)
        {
            if (Underlying(type) is not INamedTypeSymbol t) return null;
            if (IsTuple(t)) return Elements(t).Select(f => (f.Type, ItemName(f))).ToList() is { } items && items.Count == count ? items : null;
            if (t.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.KeyValuePair<TKey, TValue>")
                return count == 2 ? new List<(ITypeSymbol, string)> { (t.TypeArguments[0], "key"), (t.TypeArguments[1], "value") } : null;
            if (!t.IsRecord) return null;
            var deconstruct = t.GetMembers("Deconstruct").OfType<IMethodSymbol>().Where(m => m.Parameters.Length == count).ToList();
            if (deconstruct.Count != 1 || deconstruct[0].DeclaringSyntaxReferences.Any(r => r.GetSyntax(_ct) is MethodDeclarationSyntax)) return null;
            var parts = new List<(ITypeSymbol, string)>();
            foreach (var p in deconstruct[0].Parameters)
            {
                if (Bases(t).SelectMany(b => b.GetMembers(p.Name).OfType<IPropertySymbol>()).FirstOrDefault() is not { } property || !IsData(property)) return null;
                parts.Add((property.Type, PropertyKey(property)));
            }
            return parts;
        }

        private static string Dot(string owner, string name) => owner + (name[0] == '[' ? name : name[0] == '"' ? "[" + name + "]" : "." + name);

        private static List<SyntaxNode>? TargetsOf(SyntaxNode node) => node switch
        {
            TupleExpressionSyntax t => t.Arguments.Select(a => (SyntaxNode)a.Expression).ToList(),
            DeclarationExpressionSyntax { Designation: ParenthesizedVariableDesignationSyntax p } => p.Variables.Select(v => (SyntaxNode)v).ToList(),
            ParenthesizedVariableDesignationSyntax p => p.Variables.Select(v => (SyntaxNode)v).ToList(),
            _ => null,
        };

        // { Item1: a, Item2: { Item1: b } }: a deconstruction's targets, as JavaScript's.
        private string Targets(List<SyntaxNode> targets, ITypeSymbol? type, SyntaxNode whole)
        {
            if (Parts(type, targets.Count) is not { } parts)
            {
                Error(whole, "deconstruction works on tuples, records' positional properties and key/value pairs: another type's Deconstruct is .NET code, which isn't in the browser");
                return "{ }";
            }
            var written = new List<string>();
            for (var i = 0; i < targets.Count; i++)
            {
                var (from, name) = parts[i];
                var target = targets[i];
                if (target is DiscardDesignationSyntax or DeclarationExpressionSyntax { Designation: DiscardDesignationSyntax }
                    || target is IdentifierNameSyntax && _model.GetSymbolInfo(target, _ct).Symbol is IDiscardSymbol) continue;
                if (TargetsOf(target) is { } nested) { written.Add(name + ": " + Targets(nested, from, whole)); continue; }
                if (target is DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax single }) target = single;
                ITypeSymbol? to;
                string code;
                if (target is SingleVariableDesignationSyntax && _model.GetDeclaredSymbol(target, _ct) is ILocalSymbol local)
                {
                    if (!_outs.Contains(local)) { Error(target, "a variable can't be declared here; declare it in a statement"); continue; }
                    (to, code) = (local.Type, LocalName(local));
                }
                else if (target is ExpressionSyntax e) (to, code) = (_model.GetTypeInfo(e, _ct).Type, Target(e));
                else { Error(target, "this can't be assigned to"); continue; }
                if (to is not null && (Converted("$v", from, to) != "$v" || _compilation.ClassifyConversion(from, to) is { IsImplicit: false } or { IsUserDefined: true }))
                    Error(target, $"'{from.ToDisplayString()}' is converted to '{to.ToDisplayString()}' here, which a deconstruction doesn't do in JavaScript; assign it by itself");
                written.Add(name + ": " + code);
            }
            return "{ " + string.Join(", ", written) + " }";
        }

        // (a, b) = value, var (a, b) = value: the value first (its structs copied), then each target in turn.
        private string Deconstruct(AssignmentExpressionSyntax a)
        {
            var info = _model.GetTypeInfo(a.Right, _ct);
            var type = info.Type ?? info.ConvertedType;
            var targets = TargetsOf(a.Left)!;
            return "(" + Targets(targets, type, a) + " = " + PartsCopied(type, targets.Count, Value(a.Right)) + ")";
        }

        // A record's or a pair's structs are copied into the variables; a tuple is copied whole.
        private string PartsCopied(ITypeSymbol? type, int count, string value) =>
            !IsTuple(type) && Parts(type, count) is { } parts && parts.Any(p => IsStructDto(p.Type))
                ? "(($v) => ({ " + string.Join(", ", parts.Select(p => p.Name + ": " + (IsStructDto(p.Type) ? Copy(p.Type, Dot("$v", p.Name)) : Dot("$v", p.Name)))) + " }))(" + value + ")"
                : value;

        // foreach (var (k, v) in pairs): each item taken apart into the body's own variables.
        private void ForEachParts(ForEachVariableStatementSyntax fe, Writer w)
        {
            if (fe.AwaitKeyword != default) { Error(fe, "'await foreach' isn't supported"); return; }
            var item = _model.GetForEachStatementInfo(fe).ElementType;
            var each = "$it" + _temp++;
            var items = _model.GetTypeInfo(fe.Expression, _ct).Type is IArrayTypeSymbol ? Wrap(Expr(fe.Expression)) : "$each(" + Expr(fe.Expression) + ")";
            w.Line($"for (const {each} of {items}) {{");
            w.Indent++;
            if (DeclareOuts(Outs(fe.Variable)) is { Length: > 0 } declared) w.Line(declared);
            var targets = TargetsOf(fe.Variable) ?? new List<SyntaxNode>();
            w.Line("(" + Targets(targets, item, fe) + " = " + (IsTuple(item) ? Copy(item!, each) : PartsCopied(item, targets.Count, each)) + ");");
            w.Indent--;
            Embedded(fe.Statement, w);
            w.Line("}");
        }

        // The type a pattern is tested on. (Roslyn gives no operation for 'var (a, b)' by itself.)
        private ITypeSymbol? InputOf(SyntaxNode pattern) => pattern.Parent switch
        {
            SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax s } => _model.GetTypeInfo(s.GoverningExpression, _ct).Type,
            IsPatternExpressionSyntax i => _model.GetTypeInfo(i.Expression, _ct).Type,
            CasePatternSwitchLabelSyntax { Parent.Parent: SwitchStatementSyntax s } => _model.GetTypeInfo(s.Expression, _ct).Type,
            PatternSyntax and not (RecursivePatternSyntax or ListPatternSyntax) and var outer => InputOf(outer),
            ListPatternSyntax l => InputOf(l) is { } list ? IsString(list) ? _compilation.GetSpecialType(SpecialType.System_Char) : ElementType(list) : null,
            SubpatternSyntax { Parent: PositionalPatternClauseSyntax { Parent: RecursivePatternSyntax r } clause } sub => Parts(InputOf(r), clause.Subpatterns.Count) is { } parts ? parts[clause.Subpatterns.IndexOf(sub)].Type : null,
            SubpatternSyntax { ExpressionColon: { } member } => _model.GetTypeInfo(member.Expression, _ct).Type ?? (_model.GetSymbolInfo(member.Expression, _ct).Symbol as IPropertySymbol)?.Type,
            _ => null,
        };

        // (1, > 2) and Point(1, _): each part's pattern, on the member it's taken apart into. Null: see Parts.
        private List<string>? Positional(string subject, ITypeSymbol input, PositionalPatternClauseSyntax clause) =>
            Parts(input, clause.Subpatterns.Count) is not { } parts ? null
                : clause.Subpatterns.Select((p, i) => p.Pattern is DiscardPatternSyntax ? null : Held(Dot(subject, parts[i].Name), p.Pattern, IsNullable(parts[i].Type))).OfType<string>().ToList();

        // x.ToString() and x.Equals(y) of the types above; null for others.
        private string? ByType(IMethodSymbol symbol, IInvocationOperationView call)
        {
            if (symbol.IsStatic || call.Receiver is not { } receiver || _model.GetTypeInfo(receiver, _ct).Type is not { } type) return null;
            string Self() => type.IsValueType ? call.Self : "$self(" + call.Self + ")"; // null.ToString() throws
            if (symbol.Name == "ToString" && symbol.Parameters.Length == 0 && !IsException(type)
                && (ByMembers(type) || Underlying(type)!.TypeKind == TypeKind.Enum || type is INamedTypeSymbol { TypeKind: TypeKind.Class } app && IsAppCode(app) && IsDto(app)))
            {
                var (write, why) = TextOf(type);
                return write is null ? Error(call.Node, why!) : write + "(" + Self() + ")";
            }
            if (symbol.Name != "Equals" || symbol.Parameters.Length != 1 || IsNullable(type) || call.Argument is not { } other
                || !(ByMembers(type) || IsNumeric(type) || IsWide(type) || IsBool(type) || IsChar(type) || type.TypeKind == TypeKind.Enum)) return null;
            if (IsNullLiteral(other)) return "((" + Self() + "), false)";
            // (An identity conversion: a tuple's names don't matter.)
            if (_model.GetTypeInfo(other, _ct).Type is not { } given || !_compilation.ClassifyConversion(given, type).IsIdentity) return Error(other, "Equals with a value of another type isn't supported; convert it first");
            var (key, unequal) = Equality(type);
            if (unequal is not null) return Error(call.Node, unequal);
            return key is null ? "$qSame(" + Self() + ", " + Expr(other) + ")" : "(($k, $a, $b) => $k($a) === $k($b))(" + key + ", " + Self() + ", " + Expr(other) + ")";
        }

        private readonly struct IInvocationOperationView
        {
            public IInvocationOperationView(SyntaxNode node, ExpressionSyntax? receiver, string self, ExpressionSyntax? argument) => (Node, Receiver, Self, Argument) = (node, receiver, self, argument);
            public SyntaxNode Node { get; }
            public ExpressionSyntax? Receiver { get; }
            public string Self { get; }
            public ExpressionSyntax? Argument { get; }
        }
    }
}
