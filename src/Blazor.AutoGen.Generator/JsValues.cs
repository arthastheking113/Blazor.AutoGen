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
            type = Closed(type);
            if (OwnEquality(type) is { } mine) return mine;
            if (OnlyObjects(type)) { NoteKinds((INamedTypeSymbol)type, Tagged((INamedTypeSymbol)type), "Equals"); return (null, null); }
            if (Unkeyed(type) is { } why) return (null, why);
            if (type is IArrayTypeSymbol || Collected(type)) return ("$eid", null);
            if (OwnKey(type) is { } own) return (own, null);
            if (!ByMembers(type) && !Faced(type)) return (null, null);
            var making = new Making();
            var code = making.Whole(KeyCode(type, making, out var inner));
            return inner is not null ? (null, inner) : code.Contains("$uniq(") ? (Uniques(code), null) : ("$keyed(" + Str(TypeId(type)) + ", () => " + code + ")", null);
        }

        // A type whose Equals is code of the app's: values get the number of the first equal one the key function has seen (found
        // by GetHashCode, as .NET's collections do), so one function's keys are compared with each other only. Null for others.
        private (string? Key, string? Why)? OwnEquality(ITypeSymbol type)
        {
            if (!CanOwn || Underlying(type) is not INamedTypeSymbol t || IsTuple(t) || t.IsAnonymousType || !IsAppCode(t) || !IsDto(t) || Source(t).Length == 0) return null;
            var all = Tagged(t).SelectMany(Bases).ToList();
            NoteKinds(t, Tagged(t), "Equals");
            var written = all.SelectMany(b => b.GetMembers("Equals")).OfType<IMethodSymbol>().Where(m => !m.IsStatic && m.Parameters.Length == 1 && Handwritten(m)).ToList();
            if (written.Count == 0) return null;
            // IEquatable<T>'s, else object's: what EqualityComparer<T>.Default calls.
            var equatable = t.AllInterfaces.FirstOrDefault(i => i.OriginalDefinition.ToDisplayString() == "System.IEquatable<T>" && SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], t));
            var equals = (equatable is null ? null : t.FindImplementationForInterfaceMember(equatable.GetMembers("Equals")[0]) as IMethodSymbol)
                ?? Bases(t).SelectMany(b => b.GetMembers("Equals")).OfType<IMethodSymbol>().FirstOrDefault(m => m.IsOverride && m.Parameters.Length == 1 && m.Parameters[0].Type.SpecialType == SpecialType.System_Object);
            var hash = Bases(t).SelectMany(b => b.GetMembers("GetHashCode")).OfType<IMethodSymbol>().FirstOrDefault(m => m.IsOverride && m.Parameters.Length == 0 && Handwritten(m));
            if (equals is null || !Handwritten(equals) && !t.IsRecord) return (null, $"a type deriving from '{t.Name}' defines Equals, by which .NET finds it by value; define it in '{t.Name}' too");
            if (hash is null) return (null, $"'{t.Name}' defines Equals and not GetHashCode: .NET finds it by value in some collections and not in others; define both");
            var at = Source(hash).FirstOrDefault()?.GetSyntax(_ct) ?? _model.SyntaxTree.GetRoot(_ct);
            if (OwnCall(hash, "$v", new List<string>(), at) is not { } hashed || OwnCall(equals, "$a", new List<string> { t.IsValueType ? Copy(t, "$b") : "$b" }, at) is not { } same) return null;
            return ("$uniq($v => " + hashed + ", ($a, $b) => " + same + ")", null);
        }

        // A key made of others: those of types with Equals of their own made once for the function, not at each call of it.
        private static string Uniques(string code)
        {
            var made = new List<string>();
            for (int i; (i = code.IndexOf("$uniq(", StringComparison.Ordinal)) >= 0;)
            {
                var (depth, end) = (0, i + 5);
                do { if (code[end] == '(') depth++; else if (code[end] == ')') depth--; else if (code[end] == '"') while (code[++end] != '"') if (code[end] == '\\') end++; end++; } while (depth > 0);
                var name = "$u" + made.Count;
                var one = code.Substring(i, end - i);
                made.Add("const " + name + " = " + one.Replace("$uniq(", "$uni\u0001q(") + ";");
                code = code.Replace(one, name); // (the same one everywhere: what's equal has one number)
            }
            return "(() => { " + string.Join(" ", made).Replace("$uni\u0001q(", "$uniq(") + " return " + code + "; })()";
        }

        // x.GetHashCode(): an int's own value; a text's is any number in .NET too, another in each run.
        private string Hashed(ITypeSymbol type, string code, SyntaxNode node)
        {
            type = Closed(type);
            var t = Underlying(type)!;
            if (IsBool(t)) return "+!!" + Wrap(code);
            if (IsChar(t)) return "(($c) => $c == null ? 0 : $c.charCodeAt(0) * 65537 | 0)(" + code + ")";
            if (t.SpecialType == SpecialType.System_Double) return "$hcReal(" + code + ")";
            if (IntRange(t) is not null) return "(((" + code + ") ?? 0) | 0)";
            // (A long's halves, a float's bits: also the order an immutable set or dictionary keeps them in.)
            if (t.SpecialType is SpecialType.System_Int64 or SpecialType.System_UInt64) return "(($v) => $v == null ? 0 : Number(BigInt.asIntN(32, $v ^ $v >> 32n)))(" + code + ")";
            if (IsFloat(t)) return "(($v) => $v == null ? 0 : new Int32Array(new Float32Array([$v === 0 ? 0 : $v]).buffer)[0])(" + code + ")";
            if (t.TypeKind == TypeKind.Enum) return "$hc(" + code + ")";
            // (Their ticks, and what a decimal and a Guid are in memory: an immutable set or dictionary keeps them in this order.)
            if (IsTime(t)) return "$hcTime(" + code + ")";
            if (IsDecimalType(t)) return "$hcDec(" + code + ")";
            if (ClrTypeName(t) == "System.Guid") return "$hcGuid(" + code + ")";
            var (key, why) = Equality(type);
            if (why is not null && (!Untyped(t) || Faced(t))) return Error(node, why);
            if (OwnEquality(type) is { Key: not null } && t is INamedTypeSymbol own && Bases(own).SelectMany(b => b.GetMembers("GetHashCode")).OfType<IMethodSymbol>().FirstOrDefault(m => m.IsOverride && Handwritten(m)) is { } mine)
                return "(($v) => $v == null ? 0 : " + OwnCall(mine, "$v", new List<string>(), node) + ")(" + code + ")";
            return key is not null ? "$hc(" + key + "(" + code + "))" : t.IsValueType || IsString(t) ? "$hc(" + code + ")" : "$hc($id(" + code + "))";
        }

        // HashCode.Combine(a, b), EqualityComparer<T>.Default.GetHashCode(a), StringComparer.OrdinalIgnoreCase.GetHashCode(s). Null for others.
        private string? Hashing(IMethodSymbol m, InvocationExpressionSyntax inv)
        {
            var args = inv.ArgumentList.Arguments;
            var of = m.ContainingType.OriginalDefinition.ToDisplayString();
            if (m.Name == "Combine" && of == "System.HashCode")
                return "$hcMix(" + string.Join(", ", args.Select((a, i) => Hashed(m.TypeArguments[i], Value(a.Expression), a))) + ")";
            // text.GetHashCode(StringComparison.OrdinalIgnoreCase)
            if (m.Name == "GetHashCode" && !m.IsStatic && IsString(m.ContainingType) && args.Count == 1 && inv.Expression is MemberAccessExpressionSyntax { Expression: var text }
                && _model.GetConstantValue(args[0].Expression, _ct) is { HasValue: true, Value: int how } && how is 4 or 5) return "$hc(" + (how == 5 ? "$ci" : "") + "($self(" + Expr(text) + ")))";
            if (m.Name != "GetHashCode" || m.Parameters.Length != 1 || inv.Expression is not MemberAccessExpressionSyntax { Expression: var by } || _model.GetSymbolInfo(by, _ct).Symbol is not IPropertySymbol p) return null;
            if (of == "System.Collections.Generic.EqualityComparer<T>" && p.Name == "Default") return Hashed(m.ContainingType.TypeArguments[0], Value(args[0].Expression), inv);
            return p.ContainingType.ToDisplayString() == "System.StringComparer" && p.Name is "Ordinal" or "OrdinalIgnoreCase" && IsString(_model.GetTypeInfo(args[0].Expression, _ct).Type)
                ? "$hc(" + (p.Name == "Ordinal" ? "" : "$ci") + "($notNull(" + Value(args[0].Expression) + ", \"obj\")))" : null;
        }

        private string? EqualityKey(ITypeSymbol? type) => type is null ? null : Equality(type).Key;

        private bool ByMembers(ITypeSymbol t) => IsPair(t) || IsStructDto(t) || t.IsAnonymousType || RecordType(Underlying(t));

        // A record, or a record struct (which one compiled elsewhere shows only by the == the compiler wrote for it).
        private static bool RecordType(ITypeSymbol? t) => t is { IsRecord: true } || t is INamedTypeSymbol { TypeKind: TypeKind.Struct, DeclaringSyntaxReferences.Length: 0, SpecialType: SpecialType.None } s
            && s.OriginalDefinition.GetMembers("op_Equality").Any(Generated);

        // Whether the compiler wrote a member, by its source or by the mark it leaves in an assembly.
        private static bool Generated(ISymbol m) => m.IsImplicitlyDeclared
            || m.DeclaringSyntaxReferences.Length == 0 && m.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.CompilerGeneratedAttribute");

        // Whether someone wrote this member of a record (Equals, ToString), which the compiler otherwise does.
        private bool Handwritten(IMethodSymbol m) => m.DeclaringSyntaxReferences.Length > 0
            ? m.DeclaringSyntaxReferences.Any(r => r.GetSyntax(_ct) is MethodDeclarationSyntax) : m.ContainingType.DeclaringSyntaxReferences.Length == 0 && !Generated(m);

        // What a record's or a struct's equality is, for its project to record where another doesn't see all it compares (a private
        // property): the function of its key, or "!" and why there's none.
        internal const string EqualityRecordKey = "equals";

        internal static string? RecordedEqualityScript(INamedTypeSymbol type, SyntaxTree at, Compilation compilation, System.Threading.CancellationToken ct)
        {
            if (!(type.IsRecord || type.TypeKind == TypeKind.Struct)) return null;
            if (!Bases(type).SelectMany(b => b.GetMembers()).Any(m => !m.IsStatic && !m.IsImplicitlyDeclared
                    && m.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal)
                    && (m is IFieldSymbol || m is IPropertySymbol { IsIndexer: false } p && p.Name != "EqualityContract" && p.ExplicitInterfaceImplementations.Length == 0))
                && !type.InstanceConstructors.Any(c => c.Parameters.Length > 0 && c.DeclaringSyntaxReferences.Any(r => r.GetSyntax(ct) is TypeDeclarationSyntax) && !type.IsRecord)) return null;
            if (type.IsGenericType) return $"!'{type.Name}' is generic and compares something that isn't public, which its project doesn't record";
            var t = new JsTranslator(compilation, ct) { _recording = true };
            t.Use(at);
            if (t.Unkeyed(type) is { } unkeyed) return "!" + unkeyed;
            var making = new Making();
            var code = making.Whole(t.KeyCode(type, making, out var why));
            return why is not null ? "!" + why : t._diagnostics.Count > 0 ? "!it has properties the browser can't compare" : JsMinifier.Minify(code);
        }

        // An interface of the app's that only classes implement whose objects equal themselves alone (as [Remote] clients do).
        // An interface of the app's that a record, a struct or a class with an Equals may be seen as: each is compared its own way.
        private bool Faced(ITypeSymbol? type) => type is INamedTypeSymbol { TypeKind: TypeKind.Interface } t && CanOwn && IsAppCode(t) && !OnlyObjects(t) && !IsRemoteInterface(t);

        private bool OnlyObjects(ITypeSymbol? type) => type is INamedTypeSymbol { TypeKind: TypeKind.Interface } t && CanOwn && IsAppCode(t)
            && Tagged(t).All(x => x.TypeKind == TypeKind.Interface || x.TypeKind == TypeKind.Class && !x.IsRecord && !HasOwnEquals(x));

        // A list, an array or a query seen as an interface (IReadOnlyList<string>): .NET compares which one it is, as of a List. (Not of chars,
        // which a text may be, nor where a collection of the app's own that has an Equals may be one.)
        private bool Collected(ITypeSymbol? t) => t is INamedTypeSymbol i && (Gathered(i) || i.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.ISet<T>" or "System.Collections.Generic.IReadOnlySet<T>") && !i.TypeArguments.Any(IsChar)
            && !AppTypes().Any(x => x.AllInterfaces.Any(b => b.SpecialType == SpecialType.System_Collections_IEnumerable) && HasOwnEquals(x));

        // Whether a constructor of the type names the field, so may give it another object.
        private bool UsedByConstructor(INamedTypeSymbol t, IFieldSymbol f) =>
            Source(t).SelectMany(r => r.GetSyntax(_ct).DescendantNodes()).OfType<ConstructorDeclarationSyntax>().Any(c => c.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => n.Identifier.ValueText == f.Name));

        private string? Unkeyed(ITypeSymbol item)
        {
            if (IsDelegate(item)) return DelegateEquality;
            if (Collected(item)) return null;
            if (OnlyObjects(item) || Faced(item)) return null; // (see KeyCode)
            if (Untyped(item)) return UntypedReason;
            if (item.ToDisplayString() == "System.Type") return "a Type isn't found by value in the browser; use its name: typeof(T).Name";
            if (IsTuple(item) || IsPair(item) && !IsNullable(item)) return null;
            // (A record equals only one of its own type, which the objects of a family say: see KeyCode.)
            if (!CanOwn && item is INamedTypeSymbol { IsRecord: true } record && Below(record, _ => true))
                return $"records of types deriving from '{record.Name}' may be among these, and records of two types aren't equal in .NET: a JavaScript object doesn't carry its type; compare their properties";
            if (HasOwnEquals(Underlying(item)!) && !(RecordType(Underlying(item)) && !OwnRecordEquals(Underlying(item)!)) || EqualsBelow(item))
                return $"'{item.ToDisplayString()}' (or a type deriving from it) defines Equals: .NET finds it by value with that code, which isn't in the browser; compare its properties";
            if (item.IsValueType && !IsStructDto(item) && !IsNumeric(item) && !IsWide(Underlying(item)) && !IsTime(item) && !IsBool(item) && !IsChar(item) && Underlying(item) is { TypeKind: not TypeKind.Enum } framework
                && framework.ToDisplayString() is not "System.Guid")
                return $"'{item.ToDisplayString()}' items are found by value in .NET, and here they are JSON's text or objects, which one value may have several of";
            return null;
        }

        // A record whose Equals is written in its source, not made by the compiler (as every record's otherwise is).
        private bool OwnRecordEquals(ITypeSymbol t) => Bases(t).Any(b => b.GetMembers("Equals").OfType<IMethodSymbol>().Any(Handwritten));

        // ($v) => its members' keys as one text. making: the types being written, for one that holds itself (a tree of records).
        private string KeyCode(ITypeSymbol type, Making making, out string? why, bool exact = false)
        {
            why = null;
            // (A type of a family's, compared as itself, is another function than the family's.)
            var id = TypeId(Underlying(type)!) + (exact && Below((INamedTypeSymbol)Underlying(type)!, _ => true) ? "!" : "");
            if (making.TryGetValue(id, out var known)) return known;
            if (making.Depth > 30) { why = $"'{type.ToDisplayString().Split('<')[0]}' holds types of itself without end"; return "0"; }
            // An interface: the type of what's seen as it, and what that type compares.
            if (Faced(type))
            {
                var face = (INamedTypeSymbol)type;
                NoteKinds(face, Tagged(face), "Equals");
                var by = making.Start(id, "$k");
                var ways = new List<string>();
                var shared = new List<string>();
                foreach (var one in Tagged(face).Where(x => !x.IsAbstract))
                {
                    // (Classes that inherit one Equals are compared by it with one another: a cat and a dog of one Id.)
                    var above = one.IsRecord || one.IsValueType ? null : Bases(one).LastOrDefault(b => b.GetMembers("Equals").OfType<IMethodSymbol>().Any(m => m.IsOverride && m.Parameters.Length == 1 && Handwritten(m)));
                    if (above is not null && !SymbolEqualityComparer.Default.Equals(above, one)) shared.Add(Str(Tag(one)) + ": " + Str(Tag(above)));
                    var (its, unlike) = OwnEquality(above ?? one) is { } mine ? mine : (null, Unkeyed(one));
                    if (unlike is null && its is null) its = ByMembers(one) ? KeyCode(one, making, out unlike, exact: true) : "$id";
                    if (unlike is not null) { why = $"'{face.Name}' may be a '{one.Name}': {unlike}"; return "0"; }
                    ways.Add(Str(Tag(one)) + ": " + its);
                }
                return making.End(by, "$v == null ? null : $vk(" + (shared.Count == 0 ? "$v[$ty]" : "({ " + string.Join(", ", shared) + " })[$v[$ty]] ?? $v[$ty]") + ", $virtual({ " + string.Join(", ", ways) + " }, $v))");
            }
            // A record others derive from: its own type's name, and what that type compares.
            if (!exact && type is INamedTypeSymbol { IsRecord: true, TypeKind: TypeKind.Class, IsAnonymousType: false } root) NoteKinds(root, Tagged(root));
            if (!exact && type is INamedTypeSymbol { IsRecord: true, TypeKind: TypeKind.Class } family && Below(family, _ => true))
            {
                var each = making.Start(id, "$k");
                var table = new List<string>();
                foreach (var one in Tagged(family).Where(x => !x.IsAbstract))
                {
                    table.Add(Str(Tag(one)) + ": " + KeyCode(one, making, out why, exact: true));
                    if (why is not null) return "0";
                }
                return making.End(each, "$v == null ? null : $vk($v[$ty]" + (family.IsAbstract ? "" : " ?? " + Str(Tag(family))) + ", $virtual({ " + string.Join(", ", table) + " }, $v))");
            }
            if (!IsTuple(type) && Underlying(type) is INamedTypeSymbol { IsAnonymousType: false } named && RecordedScript(named, EqualityRecordKey) is { } recorded)
            {
                if (recorded.StartsWith("!", StringComparison.Ordinal)) { why = recorded.Substring(1); return "0"; }
                return "(" + recorded + ")";
            }
            var name = making.Start(id, "$k");
            List<(ITypeSymbol Type, string Access)> members;
            var locks = new HashSet<string>(StringComparer.Ordinal); // readonly object _lock = new(): a plain object, equal to itself only
            if (IsTuple(type)) members = Elements(type).Select(f => (f.Type, "." + ItemName(f))).ToList();
            else if (IsPair(type)) members = new() { (((INamedTypeSymbol)type).TypeArguments[0], ".key"), (((INamedTypeSymbol)type).TypeArguments[1], ".value") };
            else
            {
                var t = (INamedTypeSymbol)Underlying(type)!;
                members = Members(t).Where(IsData).Select(p => (p.Type, Access(p))).Concat(Slots(t).Select(s => (s.Type, s.Access))).ToList();
                foreach (var f in Bases(t).SelectMany(b => b.GetMembers()).OfType<IFieldSymbol>())
                    if (f is { IsReadOnly: true, IsStatic: false, Type.SpecialType: SpecialType.System_Object } && FieldInitializer(f)?.Value is ImplicitObjectCreationExpressionSyntax or ObjectCreationExpressionSyntax { Type: PredefinedTypeSyntax }
                        && !UsedByConstructor(f.ContainingType, f)) locks.Add(SlotAccess(f));
            }
            var parts = new List<string>();
            foreach (var (memberType, access) in members)
            {
                if (locks.Contains(access)) { parts.Add("$id($v" + access + ")"); continue; }
                if (OwnEquality(memberType) is { } mine)
                {
                    if (mine.Why is { } unlike) { why = unlike; return "0"; }
                    parts.Add(mine.Key + "($v" + access + ")");
                    continue;
                }
                if (Unkeyed(memberType) is { } inner) { why = $"'{type.ToDisplayString()}' has '{System.Text.RegularExpressions.Regex.Replace(access.TrimStart('.'), @"^\[Symbol\.for\(""(?:.*\.)?(\w+)""\)\]$", "$1")}': {inner}"; return "0"; }
                if (ByMembers(memberType) || Faced(memberType))
                {
                    parts.Add(KeyCode(memberType, making, out why) + "($v" + access + ")");
                    if (why is not null) return "0";
                }
                else if (OwnKey(memberType) is { } own) parts.Add(own + "($v" + access + ")");
                else parts.Add(memberType.IsValueType || IsString(memberType) ? "$v" + access : (memberType is IArrayTypeSymbol || Collected(memberType) ? "$eid($v" : "$id($v") + access + ")");
            }
            return making.End(name, "$v == null ? null : $vk(" + string.Join(", ", parts) + ")");
        }

        // a == b of records, record structs and tuples (whose elements are compared by ==, not Equals: NaN isn't NaN). Null for others.
        private string? ValueEquality(BinaryExpressionSyntax b)
        {
            var (left, right) = (TypeOf(b.Left) ?? _model.GetTypeInfo(b.Left, _ct).ConvertedType, TypeOf(b.Right) ?? _model.GetTypeInfo(b.Right, _ct).ConvertedType);
            if (left is null || right is null) return null;
            // (Of a T with an ==: the one the compiler wrote for the record T stands for.)
            if (left is ITypeParameterSymbol && right is ITypeParameterSymbol && OperatorOf(b) is { ContainingType.TypeKind: not TypeKind.Interface } of && Generated(of)) (left, right) = (Closed(left), Closed(right));
            var not = b.IsKind(SyntaxKind.NotEqualsExpression);
            if (IsTuple(left) && IsTuple(right))
                return IsNullable(left) || IsNullable(right) ? Error(b, "== of tuples that may be null isn't supported; test them for null first")
                    : (not ? "!" : "") + "(($a, $b) => " + Pairwise(left, right, "$a", "$b", b) + ")(" + Expr(b.Left) + ", " + Expr(b.Right) + ")";
            if (!RecordType(Underlying(left)) && !RecordType(Underlying(right))) return null;
            // (circle == shape: as two shapes.)
            if (!_compilation.ClassifyConversion(Underlying(left)!, Underlying(right)!).IsIdentity)
            {
                var both = left.IsReferenceType && right.IsReferenceType ? _compilation.ClassifyConversion(left, right).IsImplicit ? right : _compilation.ClassifyConversion(right, left).IsImplicit ? left : null : null;
                if (both is null || !RecordType(both)) return Error(b, "records of two types are compared by their .NET types too, which JavaScript objects don't carry; compare their properties");
                left = both;
            }
            var (key, why) = Equality(left);
            if (why is not null) return Error(b, why);
            return "(($k, $a, $b) => $k($a) " + (not ? "!==" : "===") + " $k($b))(" + key + ", " + Expr(b.Left) + ", " + Expr(b.Right) + ")";
        }

        private string Pairwise(ITypeSymbol left, ITypeSymbol right, string a, string b, SyntaxNode node)
        {
            var parts = new List<string>();
            (left, right) = (Closed(left), Closed(right));
            foreach (var (x, y) in Elements(left).Zip(Elements(right), (x, y) => (x, y)))
            {
                var (p, q) = (a + "." + ItemName(x), b + "." + ItemName(y));
                if (IsTuple(x.Type) && IsTuple(y.Type) && !IsNullable(x.Type) && !IsNullable(y.Type)) { parts.Add(Pairwise(x.Type, y.Type, p, q, node)); continue; }
                if (IsChar(x.Type) != IsChar(y.Type)) return Error(node, "a char and a number aren't compared inside tuples; compare the elements");
                var (key, why) = Equality(x.Type);
                if (IsWide(Underlying(x.Type)) != IsWide(Underlying(y.Type))) why = "tuples of these types can't be compared here; compare the elements";
                if ((OwnKey(x.Type) is not null || key == "$eid" && (y.Type is IArrayTypeSymbol || Collected(y.Type))) && why is null) key = null;
                if (why is null && key is not null && (!RecordType(Underlying(x.Type)) || !SymbolEqualityComparer.Default.Equals(Underlying(x.Type), Underlying(y.Type))))
                    why = "tuples of these types can't be compared here; compare the elements";
                if (why is not null) return Error(node, why);
                if (OwnKey(x.Type) is { } own) { parts.Add(own + "(" + p + ") === " + own + "(" + q + ")"); continue; }
                if (key is null && why is null && (x.Type is IArrayTypeSymbol || Collected(x.Type))) key = "$eid";
                parts.Add(key is not null ? key + "(" + p + ") === " + key + "(" + q + ")" : "(" + p + " ?? null) === (" + q + " ?? null)");
            }
            return "(" + string.Join(" && ", parts) + ")";
        }

        // ---------------------------------------------------------------- text

        // The functions of the types a text or a key is made of, each written once however many members are of its type, and
        // called by name (so a type may hold itself). Whole: the function asked for, with those it calls.
        private sealed class Making
        {
            private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
            private readonly List<(string Name, string Code)> _made = new();
            public int Depth { get; private set; }

            public bool TryGetValue(string id, out string name) => _names.TryGetValue(id, out name!);

            public string Start(string id, string prefix)
            {
                Depth++;
                return _names[id] = prefix + _names.Count.ToString(CultureInfo.InvariantCulture);
            }

            public string End(string name, string code)
            {
                Depth--;
                _made.Add((name, code));
                return name;
            }

            public string Whole(string code) =>
                _made.Count == 0 ? code
                : _made.Count == 1 && _made[0].Name == code ? "(function " + code + "($v) { return " + _made[0].Code + "; })"
                : "(() => { const " + string.Join(", ", _made.Select(m => m.Name + " = $v => " + m.Code)) + "; return " + code + "; })()";
        }

        // The function that writes a value of this type as its ToString() does (null as ""), or why there's none.
        private (string? Write, string? Why) TextOf(ITypeSymbol type)
        {
            type = Closed(type);
            var making = new Making();
            var code = making.Whole(TextCode(type, making, out var why));
            return why is null ? (code, null) : (null, why);
        }

        // An enum's value as its member's name (or its flags' names), a value without one as its number; null: see FlagsText.
        private static string? EnumText(INamedTypeSymbol e) => OneNameEach(e) ? "($v => $v == null ? \"\" : " + EnumNames(e) + "[$v] ?? $numI($v))" : FlagsText(e);

        private string TextCode(ITypeSymbol type, Making making, out string? why, bool exact = false)
        {
            why = null;
            var t = Underlying(type)!;
            if (IsObject(t)) return "$strs";
            if (IsString(t) || IsChar(t) || IsBool(t)) return "$text";
            if (IsView(t) && IsChar(ElementType(t))) return "$spanText";
            if (IsRegex(t, "Match") || IsRegex(t, "Group") || IsRegex(t, "Capture")) return "($v => $v == null ? \"\" : $v.v)";
            if (t is INamedTypeSymbol { TypeKind: TypeKind.Enum } e)
            {
                if (EnumText(e) is { } named) return named;
                why = $"'{e.Name}' has members of one value (or flags with a negative one), which .NET names in a way JavaScript can't; cast it to int or use a switch";
                return "0";
            }
            if (IsNumeric(t) || IsWide(t)) return NumberText(t);
            if (IsTime(t)) return TimeOf(t) == Time.Span ? "($v => " + TimeText(Time.Span, "$v", "\"\"", "false") + ")" : "(($v, $i) => " + TimeText(TimeOf(t), "$v", "\"\"", "$i === true") + ")";
            if (t.ToDisplayString() == "System.Guid") return "$text";
            if (t is INamedTypeSymbol { IsGenericType: true } pair && pair.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.KeyValuePair<TKey, TValue>")
            {
                var of = TextCode(pair.TypeArguments[0], making, out why);
                if (why is not null) return "0";
                var to = TextCode(pair.TypeArguments[1], making, out why);
                return why is not null ? "0" : "($v => $v == null ? \"\" : \"[\" + " + of + "($v.key) + \", \" + " + to + "($v.value) + \"]\")";
            }
            if (IsIndex(t)) return "$indexText";
            if (IsRange(t)) return "($r => $indexText($r.Start) + \"..\" + $indexText($r.End))";
            if (TextDefault(t) is not null || Untyped(t) && !(t is INamedTypeSymbol { TypeKind: TypeKind.Interface } faced && IsAppCode(faced) && CanOwn && Tagged(faced).Any(x => !x.IsAbstract)) || IsDelegate(t) || IsBrowserType(t) || IsTask(t))
            {
                why = $"'{type.ToDisplayString()}' has no text form in JavaScript" + (Gathered(t) ? ", as it may be a list, an array or a query, each with a name of its own in .NET; write its items (string.Join), or declare it as a List<T> or an array" : IsException(t) ? ": .NET writes its stack trace too; write its Message (and GetType().Name)" : "");
                return "0";
            }
            var id = TypeId(t) + (exact && Below((INamedTypeSymbol)t, _ => true) ? "!" : "");
            if (making.TryGetValue(id, out var known)) return known;
            if (making.Depth > 30) { why = $"'{type.ToDisplayString().Split('<')[0]}' holds types of itself without end"; return "0"; }
            if (IsTuple(t)) return Written("(", Elements(t).Select(f => ("", f.Type, "." + ItemName(f))), ")", out why);
            if (t is INamedTypeSymbol { IsAnonymousType: true } a)
                return Written("{ ", a.GetMembers().OfType<IPropertySymbol>().Select(p => (p.Name + " = ", p.Type, Access(p))), " }", out why);
            // An object of a type others derive from (or an interface's) says which it is, and writes itself as that one does.
            if (!exact && t is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface, IsAnonymousType: false } root && IsAppCode(root)) NoteKinds(root, Tagged(root), Bases(root).Any(b => b.IsRecord || b.GetMembers("ToString").Any(m => m.IsOverride)) ? "ToString" : ""); // (else its own name)
            if (!exact && CanOwn && t is INamedTypeSymbol { IsAnonymousType: false } family && IsAppCode(family) && (family.TypeKind == TypeKind.Interface || IsDto(family) && Below(family, _ => true)))
            {
                var table = new List<string>();
                var self = making.Start(id, "$t");
                foreach (var each in Tagged(family).Where(x => !x.IsAbstract))
                {
                    table.Add(Str(Tag(each)) + ": " + TextCode(each, making, out why, exact: true));
                    if (why is not null) return "0";
                }
                return making.End(self, "$v == null ? \"\" : $virtual({ " + string.Join(", ", table) + " }, $v)");
            }
            if (t is INamedTypeSymbol n && IsAppCode(n))
            {
                if (!exact && Below(n, _ => true))
                {
                    why = $"a value of a type deriving from '{n.Name}' writes its own type's name (and a record its properties), and a JavaScript object doesn't carry its type; write its properties";
                    return "0";
                }
                if (Bases(n).FirstOrDefault(b => b.GetMembers().OfType<IMethodSymbol>().Any(m => m.Name is "ToString" or "PrintMembers" && !m.IsStatic
                        && (RecordType(b) ? Handwritten(m) : m.Name == "ToString" && m.Parameters.Length == 0))) is { } own)
                {
                    var written = own.GetMembers("ToString").OfType<IMethodSymbol>().FirstOrDefault(m => m.Parameters.Length == 0 && Source(m).Length > 0);
                    if (CanOwn && written is not null && OwnMethod(written, written.DeclaringSyntaxReferences[0].GetSyntax(_ct)) is { } mine) return "($v => $v == null ? \"\" : " + mine + "($v))";
                    why = $"'{own.Name}' writes itself with .NET code (ToString), which isn't in the browser; write its properties";
                    return "0";
                }
                if (RecordType(n))
                {
                    var shown = Bases(n).Reverse().SelectMany(b => b.GetMembers()).Where(m => m.DeclaredAccessibility == Accessibility.Public
                        && (m is IPropertySymbol { IsStatic: false, IsIndexer: false, GetMethod: not null } || IsOwnField(m)) && m is not IPropertySymbol { IsOverride: true })
                        // (An overridden one where its base has it, with the value the object's own type gives.)
                        .Select(m => m is IPropertySymbol { IsStatic: false } p && (p.IsVirtual || p.IsAbstract) ? Bases(n).SelectMany(b => b.GetMembers(p.Name)).OfType<IPropertySymbol>().FirstOrDefault(x => Overrides(x, p)) ?? p : m).ToList();
                    static bool Overrides(IPropertySymbol x, IPropertySymbol p)
                    {
                        for (var o = x; o is not null; o = o.OverriddenProperty) if (SymbolEqualityComparer.Default.Equals(o, p)) return true;
                        return false;
                    }
                    var printed = shown.OfType<IPropertySymbol>().ToList();
                    // (A computed one is written too, by its getter.)
                    foreach (var p in printed)
                        if (!IsData(p) && !Getter(p) && (!CanOwn || Source(p).Length == 0 && RecordedScript(p.ContainingType, ComputedKey(p)) is not { } known2 || Source(p).Length == 0 && RecordedScript(p.ContainingType, ComputedKey(p))!.StartsWith("!", StringComparison.Ordinal)))
                        {
                            why = $"'{n.Name}.{p.Name}' is computed by .NET code, and the record's text shows it; write the properties";
                            return "0";
                        }
                    if (Bases(n).Any(b => Source(b).Length == 0 && new[] { SymbolKind.Field, SymbolKind.Property }.All(k => shown.Any(m => m.Kind == k && SymbolEqualityComparer.Default.Equals(m.ContainingType, b)))))
                    {
                        why = $"'{n.Name}' has public fields beside its properties and is compiled in another project, where the order its text shows them in isn't known; make them properties";
                        return "0";
                    }
                    return Written(n.Name + " { ", shown.Select(m => m is IFieldSymbol f ? (f.Name + " = ", f.Type, SlotAccess(f)) : m is not IPropertySymbol p ? default : (p.Name + " = ", p.Type, IsData(p) || Getter(p) ? Access(p) : "\u0003" + Computed(p, p.DeclaringSyntaxReferences.Select(r => r.GetSyntax(_ct)).FirstOrDefault() ?? _model.SyntaxTree.GetRoot(_ct)))), shown.Count > 0 ? " }" : "}", out why);
                }
            }
            if (IsBuilder(t)) return "($v => $v?.s ?? \"\")";
            // Any other class or struct writes its type's name; a query, one of .NET's internal types.
            if (t is IArrayTypeSymbol || IsList(t) || IsHash(t) || t is INamedTypeSymbol m2 && IsAppCode(m2)) return "($v => $v == null ? \"\" : " + Str(ClrTypeName(t)) + ")";
            why = $"'{type.ToDisplayString()}' has no text form in JavaScript" + (IsException(t) ? ": .NET writes its stack trace too; write its Message (and GetType().Name)" : "");
            return "0";

            string Written(string start, IEnumerable<(string Label, ITypeSymbol Type, string Access)> members, string end, out string? bad)
            {
                bad = null;
                var name = making.Start(id, "$t");
                var parts = new List<string>();
                foreach (var (label, memberType, access) in members)
                {
                    parts.Add(label + "${" + TextCode(memberType, making, out bad) + (access[0] == '\u0003' ? "(" + access.Substring(1) + "($v))}" : "($v" + access + ")}"));
                    if (bad is not null) { bad = $"'{type.ToDisplayString()}' has '{access.TrimStart('.')}': {bad}"; return "0"; }
                }
                return making.End(name, "$v == null ? \"\" : `" + start + string.Join(", ", parts) + end + "`");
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
            // Your own Deconstruct: what it gives, as a tuple's items (see PartsCopied).
            if (OwnDeconstruct(t, count) is { } mine) return mine.Parameters.Select((p, i) => (p.Type, "Item" + (i + 1).ToString(CultureInfo.InvariantCulture))).ToList();
            if (!t.IsRecord) return null;
            // (Its own, or the nearest base's.)
            var deconstruct = Bases(t).Select(b => b.GetMembers("Deconstruct").OfType<IMethodSymbol>().Where(m => m.Parameters.Length == count).ToList()).FirstOrDefault(x => x.Count > 0) ?? new List<IMethodSymbol>();
            if (deconstruct.Count != 1 || deconstruct[0].DeclaringSyntaxReferences.Any(r => r.GetSyntax(_ct) is MethodDeclarationSyntax)) return null;
            var parts = new List<(ITypeSymbol, string)>();
            foreach (var p in deconstruct[0].Parameters)
            {
                if (Bases(t).SelectMany(b => b.GetMembers(p.Name).OfType<IPropertySymbol>()).FirstOrDefault() is not { } property || !IsData(property)) return null;
                parts.Add((property.Type, PropertyKey(property)));
            }
            return parts;
        }

        private IMethodSymbol? OwnDeconstruct(INamedTypeSymbol t, int count) => !CanOwn || !IsAppCode(t) || !IsDto(t) ? null
            : Bases(t).SelectMany(b => b.GetMembers("Deconstruct").OfType<IMethodSymbol>()).FirstOrDefault(m => !m.IsStatic && !m.IsGenericMethod
                && m.Parameters.Length == count && m.Parameters.All(p => p.RefKind == RefKind.Out) && Source(m).Any(r => r.GetSyntax(_ct) is MethodDeclarationSyntax));

        private static string Dot(string owner, string name) => owner + (name[0] == '[' ? name : name[0] == '"' ? "[" + name + "]" : "." + name);

        private static List<SyntaxNode>? TargetsOf(SyntaxNode node) => node switch
        {
            TupleExpressionSyntax t => t.Arguments.Select(a => (SyntaxNode)a.Expression).ToList(),
            DeclarationExpressionSyntax { Designation: ParenthesizedVariableDesignationSyntax p } => p.Variables.Select(v => (SyntaxNode)v).ToList(),
            ParenthesizedVariableDesignationSyntax p => p.Variables.Select(v => (SyntaxNode)v).ToList(),
            _ => null,
        };

        // { Item1: a, Item2: { Item1: b } }: a deconstruction's targets, as JavaScript's.
        private string Targets(List<SyntaxNode> targets, ITypeSymbol? type, SyntaxNode whole, ExpressionSyntax? given = null)
        {
            if (Parts(type, targets.Count) is not { } parts)
            {
                Error(whole, "deconstruction works on tuples, records' positional properties and key/value pairs, and types with a Deconstruct method of their own; " + (IsTime(whole is AssignmentExpressionSyntax { Right: var taken } ? _model.GetTypeInfo(taken, _ct).Type : null) ? "read this one's members: d.Year, d.Month, d.Day" : "read this one's members"));
                return "{ }";
            }
            var written = new List<string>();
            for (var i = 0; i < targets.Count; i++)
            {
                var (from, name) = parts[i];
                var target = targets[i];
                // ((long a, long b) = (0, 1): C# converts each value of a tuple written out as it's evaluated.)
                var part = given is null ? null : UnwrapParens(given) is TupleExpressionSyntax written0 && written0.Arguments.Count == targets.Count ? written0.Arguments[i].Expression : null;
                if (part is not null && _model.GetTypeInfo(part, _ct).ConvertedType is { } made && TargetsOf(target) is null) from = made;
                if (target is DiscardDesignationSyntax or DeclarationExpressionSyntax { Designation: DiscardDesignationSyntax }
                    || target is IdentifierNameSyntax && _model.GetSymbolInfo(target, _ct).Symbol is IDiscardSymbol) continue;
                if (TargetsOf(target) is { } inner && Underlying(from) is INamedTypeSymbol within && !IsTuple(within) && OwnDeconstruct(within, inner.Count) is not null) { Error(target, "a Deconstruct of yours inside another isn't supported; take that part apart by itself"); continue; }
                if (TargetsOf(target) is { } nested) { written.Add(name + ": " + Targets(nested, from, whole, part)); continue; }
                if (target is DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax single }) target = single;
                ITypeSymbol? to;
                string code;
                if (target is SingleVariableDesignationSyntax && _model.GetDeclaredSymbol(target, _ct) is ILocalSymbol local)
                {
                    if (!_outs.Contains(local)) { Error(target, "a variable can't be declared here; declare it in a statement"); continue; }
                    (to, code) = (local.Type, LocalName(local));
                }
                else if (target is ExpressionSyntax e) (to, code) = (_model.GetTypeInfo(e, _ct).Type, _heldTargets.TryGetValue(UnwrapParens(e), out var place) ? place : Target(e));
                else { Error(target, "this can't be assigned to"); continue; }
                if (to is not null && _compilation.ClassifyConversion(from, to) is { IsImplicit: false } or { IsUserDefined: true })
                    Error(target, $"'{from.ToDisplayString()}' is converted to '{to.ToDisplayString()}' by code of a type's own here, which a deconstruction doesn't run in JavaScript; assign it by itself");
                // ((long a, decimal b) = (1, 2): a place that converts what's put there.)
                else if (to is not null && Converted("$x", from, to) is var converted && converted != "$x") code = "({ set v($x) { " + code + " = " + converted + "; } }).v";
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
            if (!HoldTargets(a, targets, out var holders)) return "undefined";
            var assigned = "(" + Targets(targets, type, a, a.Right) + " = " + PartsCopied(type, targets.Count, Value(a.Right), a) + ")";
            return holders.Count == 0 ? assigned
                : "((" + string.Join(", ", holders.Select(h => h.Name)) + ") => " + assigned + ")(" + string.Join(", ", holders.Select(h => h.Code)) + ")";
        }

        // The targets of a deconstruction that are held, as JavaScript writes to them (see HoldTargets).
        private readonly Dictionary<ExpressionSyntax, string> _heldTargets = new();

        // (i, a[i]) = (2, 9): C# reads where each target is (its object, its index) before the value, and before it sets any; JavaScript
        // reads each as it sets it. Those where that can tell are held. False when reported.
        private bool HoldTargets(AssignmentExpressionSyntax a, List<SyntaxNode> targets, out List<(string Name, string Code)> holders)
        {
            holders = new List<(string, string)>();
            var all = new List<ExpressionSyntax>();
            void Flatten(IEnumerable<SyntaxNode> nodes)
            {
                foreach (var n in nodes)
                    if (TargetsOf(n) is { } inner) Flatten(inner);
                    else if (n is ExpressionSyntax e and not DeclarationExpressionSyntax) all.Add(UnwrapParens(e));
            }
            Flatten(targets);
            var set = new HashSet<ISymbol>(all.Select(e => _model.GetSymbolInfo(e, _ct).Symbol).OfType<ISymbol>(), SymbolEqualityComparer.Default);
            var runs = MayRunCode(a.Right);
            foreach (var e in all)
            {
                var where = e switch
                {
                    MemberAccessExpressionSyntax ma => new[] { ma.Expression },
                    ElementAccessExpressionSyntax at => new[] { at.Expression }.Concat(at.ArgumentList.Arguments.Select(x => x.Expression)).ToArray(),
                    _ => Array.Empty<ExpressionSyntax>(),
                };
                // (A local no other target sets, an index that's a constant: read later, they are the same.)
                bool Moves(SyntaxNode x) => x is InvocationExpressionSyntax or ElementAccessExpressionSyntax or AssignmentExpressionSyntax or PostfixUnaryExpressionSyntax
                    || x is SimpleNameSyntax && _model.GetSymbolInfo(x, _ct).Symbol is { } s && (set.Contains(s) || IsMemberValue(s) && all.Count > 1);
                if (where.Length == 0 || !runs && !where.SelectMany(x => x.DescendantNodesAndSelf()).Any(Moves)) continue;
                if (a.Right.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any())
                {
                    Error(a.Right, "assign it to a local first: the value awaits, and C# reads where the targets are before it");
                    return false;
                }
                var name = "$h" + _temp++;
                if (e is MemberAccessExpressionSyntax m && IsMemberValue(_model.GetSymbolInfo(m, _ct).Symbol))
                {
                    holders.Add((name, Wrap(Expr(m.Expression))));
                    _heldTargets[e] = Member(m, m.Expression, write: true, receiverCode: name);
                }
                else if (e is ElementAccessExpressionSyntax ea && ElementAccess(ea, write: true, byRef: true) is { } held && held.EndsWith(").v", StringComparison.Ordinal))
                {
                    holders.Add((name, held.Substring(0, held.Length - 2)));
                    _heldTargets[e] = name + ".v";
                }
                else
                {
                    Error(e, "assign the parts one by one: C# reads where this target is before the value");
                    return false;
                }
            }
            return true;
        }

        // A record's or a pair's structs are copied into the variables; a tuple is copied whole.
        private string PartsCopied(ITypeSymbol? type, int count, string value, SyntaxNode node) =>
            Underlying(type) is INamedTypeSymbol own && !IsTuple(own) && OwnDeconstruct(own, count) is { } mine ? OwnCall(mine, "$o", mine.Parameters.Select((_, i) => "$a[" + i.ToString(CultureInfo.InvariantCulture) + "]").ToList(), node) is { } takes
                ? "(($o, $a) => (" + takes + ", { " + string.Join(", ", mine.Parameters.Select((_, i) => "Item" + (i + 1).ToString(CultureInfo.InvariantCulture) + ": $a[" + i.ToString(CultureInfo.InvariantCulture) + "].v")) + " }))(" + value
                  + ", [" + string.Join(", ", mine.Parameters.Select(_ => "{ v: undefined }")) + "])" : "undefined"
            : !IsTuple(type) && Parts(type, count) is { } parts && parts.Any(p => IsStructDto(p.Type))
                ? "(($v) => ({ " + string.Join(", ", parts.Select(p => p.Name + ": " + (IsStructDto(p.Type) ? Copy(p.Type, Dot("$v", p.Name)) : Dot("$v", p.Name)))) + " }))(" + value + ")"
                : value;

        // foreach (var (k, v) in pairs): each item taken apart into the body's own variables.
        private void ForEachParts(ForEachVariableStatementSyntax fe, Writer w)
        {
            var collection = _model.GetTypeInfo(fe.Expression, _ct).Type;
            if (OwnSequence(collection) is { } mine) { Error(fe.Expression, mine); return; }
            if (collection is not null && IsDictionary(collection) && UnreadDictionary(collection) is { } unread) Error(fe.Expression, unread);
            var item = _model.GetForEachStatementInfo(fe).ElementType;
            var each = "$it" + _temp++;
            var items = _model.GetTypeInfo(fe.Expression, _ct).Type is IArrayTypeSymbol || fe.AwaitKeyword != default ? "$self(" + Expr(fe.Expression) + ")" : "$each(" + Sequenced(collection, Expr(fe.Expression), fe.Expression) + ")";
            w.Line(Labeled(fe) + $"for{(fe.AwaitKeyword != default ? " await" : "")} (const {each} of {items}) {{");
            w.Indent++;
            if (DeclareOuts(Outs(fe.Variable)) is { Length: > 0 } declared) w.Line(declared);
            var targets = TargetsOf(fe.Variable) ?? new List<SyntaxNode>();
            w.Line("(" + Targets(targets, item, fe) + " = " + (IsTuple(item) ? Copy(item!, each) : PartsCopied(item, targets.Count, each, fe)) + ");");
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
            ListPatternSyntax l => InputOf(l) is { } list ? IsString(list) ? _compilation.GetSpecialType(SpecialType.System_Char) : ElementType(list)
                ?? (list is INamedTypeSymbol own ? Bases(own).Concat(own.AllInterfaces).SelectMany(b => b.GetMembers().OfType<IPropertySymbol>()).FirstOrDefault(p => p.IsIndexer && p.Parameters.Length == 1 && p.Parameters[0].Type.ToDisplayString() is "int" or "System.Index")?.Type : null) : null,
            SubpatternSyntax { Parent: PositionalPatternClauseSyntax { Parent: RecursivePatternSyntax r } clause } sub => Parts(InputOf(r), clause.Subpatterns.Count) is { } parts ? parts[clause.Subpatterns.IndexOf(sub)].Type : null,
            SubpatternSyntax { ExpressionColon: { } member } => _model.GetTypeInfo(member.Expression, _ct).Type ?? (_model.GetSymbolInfo(member.Expression, _ct).Symbol as IPropertySymbol)?.Type,
            _ => null,
        };

        // (1, > 2) and Point(1, _): each part's pattern, on the member it's taken apart into. Null: see Parts.
        private List<string>? Positional(string subject, ITypeSymbol input, PositionalPatternClauseSyntax clause) =>
            (Parts(input, clause.Subpatterns.Count) ?? (Underlying(input) is INamedTypeSymbol { IsRecord: true } r ? Bases(r).Skip(1).Select(b => Parts(b, clause.Subpatterns.Count)).FirstOrDefault(p => p is not null) : null)) is not { } parts ? null
                : clause.Subpatterns.Select((p, i) => p.Pattern is DiscardPatternSyntax ? null : Held(Dot(subject, parts[i].Name), p.Pattern, IsNullable(parts[i].Type))).OfType<string>().ToList();

        // The type whose member this code is in.
        private INamedTypeSymbol? SelfType(SyntaxNode node) => node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } t ? _model.GetDeclaredSymbol(t, _ct) : null;

        // x.ToString() and x.Equals(y) of the types above; null for others.
        private string? ByType(IMethodSymbol symbol, IInvocationOperationView call)
        {
            if (symbol.IsStatic || (call.Type ?? (call.Receiver is { } receiver ? _model.GetTypeInfo(receiver, _ct).Type : null)) is not { } type) return null;
            // value.ToString() of a T: as what it stands for writes itself.
            if (type is ITypeParameterSymbol && symbol.Name == "ToString" && symbol.Parameters.Length == 0 && Closed(type) is not ITypeParameterSymbol and var known)
                return TextOf(known) is { Write: { } shown } ? shown + "($self(" + call.Self + "))" : Error(call.Node, TextOf(known).Why!);
            if (IsObject(Closed(type)) && call.Node is InvocationExpressionSyntax { Expression: not MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } })
            {
                if (symbol.Name == "ToString" && symbol.Parameters.Length == 0) return "$str(" + call.Self + ")";
                if (symbol.Name == "Equals" && symbol.Parameters.Length == 1 && call.Argument is { } with) return "$oeq($self(" + call.Self + "), " + AsObject(with) + ")";
                if (symbol.Name == "GetHashCode") return Error(call.Node, UntypedReason);
            }
            // base.ToString(): the base's own, whatever the object is.
            if (symbol.Name == "ToString" && symbol.Parameters.Length == 0 && call.Node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } } && SelfType(call.Node) is { } at && IsDto(at))
                return IsAppCode(symbol.ContainingType)
                    ? Handwritten(symbol) ? OwnMethod(symbol, call.Node) is { } above ? above + "(" + _self + ")" : "undefined"
                        : Error(call.Node, $"'{symbol.ContainingType.Name}' writes itself with the properties of the types deriving from it too; write them out")
                    : IsTagged(at) || at.IsGenericType ? Error(call.Node, "object's ToString writes the name of the object's own type; write it out") : Str(ClrTypeName(at));
            if (symbol.Name == "GetHashCode" && symbol.Parameters.Length == 0 && !(IsAppCode(symbol.ContainingType) && Handwritten(symbol)))
                return call.Node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } } ? symbol.ContainingType.SpecialType == SpecialType.System_Object ? "$hc($id(" + _self + "))" : null
                    : IsNullable(type) ? Hashed(type, call.Self, call.Node) : Hashed(type, type.IsValueType ? call.Self : "$self(" + call.Self + ")", call.Node);
            // Equals of the app's own.
            if (symbol.Name == "Equals" && symbol.Parameters.Length == 1 && IsAppCode(symbol.ContainingType) && CanOwn && Handwritten(symbol)) return null;
            string Self() => type.IsValueType ? call.Self : "$self(" + call.Self + ")"; // null.ToString() throws
            // 5.Equals(value), of what's held as object.
            if (symbol.Name == "Equals" && symbol.Parameters.Length == 1 && symbol.Parameters[0].Type.SpecialType == SpecialType.System_Object && !IsNullable(type) && call.Argument is { } held && IsObject(TypeOf(held)) && (type.IsValueType || IsString(type) || RecordType(type)))
                return "$oeq(" + (Held(type, _compilation.ObjectType) ? Box(Self(), type) : Self()) + ", " + Expr(held) + ")";
            if (symbol.Name == "ToString" && symbol.Parameters.Length == 0 && !IsException(type)
                && (ByMembers(type) || Underlying(type)!.TypeKind == TypeKind.Enum || type is INamedTypeSymbol { TypeKind: TypeKind.Class } app && IsAppCode(app) && IsDto(app) || Closed(type) is INamedTypeSymbol { TypeKind: TypeKind.Interface } face && IsAppCode(face)))
            {
                var (write, why) = TextOf(type);
                return write is null ? Error(call.Node, why!) : write + "(" + Self() + ")";
            }
            if (symbol.Name != "Equals" || symbol.Parameters.Length != 1 || IsNullable(type) || call.Argument is not { } other
                || !(ByMembers(type) || Faced(type) || OnlyObjects(type) || IsNumeric(type) || IsWide(type) || IsBool(type) || IsChar(type) || type.TypeKind == TypeKind.Enum)) return null;
            if (IsNullLiteral(other)) return "((" + Self() + "), false)";
            // (An identity conversion: a tuple's names don't matter.)
            // (A record of a type deriving from it, or the other way round: as two of the base.)
            if (_model.GetTypeInfo(other, _ct).Type is not { } given) return Error(other, "Equals with a value of another type isn't supported; convert it first");
            if (RecordType(type) && type.IsReferenceType && RecordType(given) && _compilation.ClassifyConversion(type, given) is { IsImplicit: true, IsReference: true }) type = given;
            else if (!(_compilation.ClassifyConversion(given, type) is var same && (same.IsIdentity || type.TypeKind == TypeKind.Interface && same is { IsImplicit: true } and ({ IsReference: true } or { IsBoxing: true }) || RecordType(type) && same is { IsImplicit: true, IsReference: true }))) return Error(other, "Equals with a value of another type isn't supported; convert it first");
            var (key, unequal) = Equality(type);
            if (unequal is not null) return Error(call.Node, unequal);
            return key is null && OnlyObjects(type) ? "(" + Self() + " === " + Expr(other) + ")" : key is null ? "$qSame(" + Self() + ", " + Expr(other) + ")" : "(($k, $a, $b) => $k($a) === $k($b))(" + key + ", " + Self() + ", " + Expr(other) + ")";
        }

        private readonly struct IInvocationOperationView
        {
            public IInvocationOperationView(SyntaxNode node, ExpressionSyntax? receiver, string self, ExpressionSyntax? argument, ITypeSymbol? type = null) => (Node, Receiver, Self, Argument, Type) = (node, receiver, self, argument, type);
            public ITypeSymbol? Type { get; }
            public SyntaxNode Node { get; }
            public ExpressionSyntax? Receiver { get; }
            public string Self { get; }
            public ExpressionSyntax? Argument { get; }
        }
    }
}
