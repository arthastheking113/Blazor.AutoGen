using System.Collections.Immutable;
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    // What's held as object: a value is boxed with its type ($box), an object says the type it was given as ($seen).
    internal sealed partial class JsTranslator
    {
        // object, ValueType, Enum, and .NET's interfaces of single values (IComparable, IFormattable): what a value is boxed as.
        private static bool IsObject(ITypeSymbol? t) => t is { SpecialType: SpecialType.System_Object or SpecialType.System_ValueType or SpecialType.System_Enum, TypeKind: not TypeKind.Dynamic }
            || t is INamedTypeSymbol { TypeKind: TypeKind.Interface, Name: "IComparable" or "IFormattable" or "IConvertible" or "IEquatable" } i && i.ContainingNamespace.ToDisplayString() == "System";

        // Whether a conversion makes a value or an object of the app's one held as object.
        private bool Held(ITypeSymbol? from, ITypeSymbol? to)
        {
            if (from is null || to is null || !IsObject(to = Closed(to)) || IsObject(from = Closed(from))) return false;
            return Gathers(from) || Enumerated(from) is not null || from.IsValueType && from.TypeKind is TypeKind.Struct or TypeKind.Enum || from is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } app && (IsAppCode(app) || app.IsAnonymousType) && IsDto(app) && !IsException(app);
        }

        // An array, a List, a HashSet or a Dictionary; and what's seen as one of their interfaces, whose own type isn't known (it says so).
        private static bool Gathers(ITypeSymbol t) => t is IArrayTypeSymbol { Rank: 1 } || IsList(t) || IsHash(t) || Gathered(t);

        private static bool Gathered(ITypeSymbol t) => t is INamedTypeSymbol { TypeKind: TypeKind.Interface } i && i.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IEnumerable<T>" or "System.Collections.Generic.ICollection<T>"
            or "System.Collections.Generic.IReadOnlyCollection<T>" or "System.Collections.Generic.IList<T>" or "System.Collections.Generic.IReadOnlyList<T>" or "System.Collections.Generic.IDictionary<TKey, TValue>" or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>";

        private static string HeldAs(ITypeSymbol t) => t is INamedTypeSymbol { IsAnonymousType: true } a ? "<>f__AnonymousType[" + string.Join(",", a.GetMembers().OfType<IPropertySymbol>().Select(p => p.Name + " " + ClrTypeName(p.Type))) + "]"
            : (Gathered(t) ? "\u0001" : "") + ClrTypeName(t);

        // What .NET gives as a type of its own that says only what it holds (rows.OrderBy(...), a dictionary's Keys, a Queue): as the IEnumerable<T>
        // it is, which is how it's sent.
        private ITypeSymbol? Enumerated(ITypeSymbol t) => t.OriginalDefinition.ToDisplayString() is "System.Linq.IOrderedEnumerable<TElement>" or "System.Linq.IGrouping<TKey, TElement>" or "System.Collections.ObjectModel.ReadOnlyCollection<T>"
            or "System.Collections.Generic.Dictionary<TKey, TValue>.KeyCollection" or "System.Collections.Generic.Dictionary<TKey, TValue>.ValueCollection" or "System.Collections.Generic.Queue<T>" or "System.Collections.Generic.Stack<T>"
            ? t.AllInterfaces.FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T) : null;

        private string Box(string code, ITypeSymbol from)
        {
            from = Closed(from);
            from = Enumerated(from) ?? from;
            if (Gathers(from))
            {
                NoteHeld(from);
                return "$seen(" + Str(HeldAs(from)) + ", " + code + ", " + (Gathered(from) ? "undefined, undefined" : "() => " + Str(ClrTypeName(from)) + ", 0") + ")";
            }
            if (IsNullable(from)) return "(($a) => $a == null ? null : " + Box("$a", Underlying(from)!) + ")(" + code + ")";
            var (text, key, equality) = Says(from);
            // (What's in another project's code is asked for by an error: see ClientOnly's merging.)
            if ((text is null && from.TypeKind != TypeKind.Interface || equality.Why is not null) && ClientSources.Original(_compilation) is null && from.ContainingAssembly is { } there && !SymbolEqualityComparer.Default.Equals(there, _compilation.Assembly)
                && IsAppCode((INamedTypeSymbol)from) && there.GetTypeByMetadataName(ClientOnly.CarrierNamespace + "." + ClientSources.TypeName) is not null) return Error(_model.SyntaxTree.GetRoot(_ct), equality.Why ?? TextOf(from).Why!);
            if (from is INamedTypeSymbol own && IsDto(own) && !own.IsTupleType && (own.IsReferenceType || IsAppCode(own)))
            {
                NoteMade(own);
                NoteHeld(own);
                return "$seen(" + Str(own.IsAnonymousType ? HeldAs(own) : Tag(own)) + ", " + (own.IsValueType ? Ending(own, Copy(own, code)) : code) + ", " + (text ?? "undefined") + ", " + key + ")";
            }
            NoteHeld(from);
            // (A library gets a DateOnly, a TimeOnly or a TimeSpan as its JSON's text, see TicksText.)
            var sent = IsTime(from) && TimeOf(from) is not (Time.DateTime or Time.Offset) ? JsonWrite(from, _model.SyntaxTree.GetRoot(_ct)) : null;
            return "$box(" + Str(ClrTypeName(from)) + ", " + (IsTuple(from) ? Copy(from, code) : code) + ", " + (text ?? "undefined") + ", " + key
                + (from is INamedTypeSymbol { EnumUnderlyingType: { } under } ? ", " + Str(ClrTypeName(under)) : sent is not null ? ", undefined, " + sent : "") + ")";
        }

        // (A struct has no methods on it: as object, its Dispose goes with it.)
        private string Ending(INamedTypeSymbol own, string code)
        {
            foreach (var (of, what, end) in new[] { ("System.IDisposable", "Dispose", "$end"), ("System.IAsyncDisposable", "DisposeAsync", "$endAsync") })
                if (own.AllInterfaces.FirstOrDefault(i => i.ToDisplayString() == of) is { } through && own.FindImplementationForInterfaceMember(through.GetMembers(what)[0]) is IMethodSymbol found && (Source(own).Length > 0 || Fetchable(own)) && Ends(own, found, what, _model.SyntaxTree.GetRoot(_ct)) is { } ends)
                    code = "Object.defineProperty(" + code + ", \"" + end + "\", { value() { return " + ends + "(this); } })";
            return code;
        }

        // How a type's values are written and compared where they're held as object.
        private (string? Text, string Key, (string? Key, string? Why) Equality) Says(ITypeSymbol from)
        {
            if (from.TypeKind == TypeKind.Interface) return (null, "undefined", default);
            var equality = Equality(from);
            // (An Equals(object) of the app's is asked itself: it may find another type equal.)
            if (from is INamedTypeSymbol own && IsAppCode(own) && IsDto(own) && Bases(own).TakeWhile(b => b.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType)).SelectMany(b => b.GetMembers("Equals")).OfType<IMethodSymbol>()
                .FirstOrDefault(m => m.IsOverride && m.Parameters.Length == 1 && m.Parameters[0].Type.SpecialType == SpecialType.System_Object && Handwritten(m)) is { } asks && Source(asks) is { Length: > 0 } code
                && OwnCall(asks, "$a", new List<string> { "$b" }, code[0].GetSyntax(_ct)) is { } asked)
                return (TextOf(from).Write, "{ eq: ($a, $b) => " + asked + " }", equality);
            return (TextOf(from).Write, from.IsReferenceType && !(from is INamedTypeSymbol { IsAnonymousType: true }) && !RecordType(from) && !HasOwnEquals(from) ? "0" : equality is (var by, null) ? by ?? "$v => $v" : "undefined", equality);
        }

        // The types whose values are held as object here, by the names they say: JSON of an object writes each by its own type. And
        // those held so without a conversion of each (a List<Order> as an IReadOnlyList<object>), whose objects are made saying their type.
        // Whether what's translated depended on them, as with _made: it's translated again then.
        private Dictionary<string, ITypeSymbol> _boxed = new(StringComparer.Ordinal);
        private Dictionary<string, ITypeSymbol> _varied = new(StringComparer.Ordinal);
        private bool _askedHeld;

        private void NoteHeld(ITypeSymbol t)
        {
            if (IsPair(t) && !Open(t)) _boxed[ClrTypeName(t)] = t;
            else if (WideEnum(t) is not null && !IsNullable(t)) _boxed[ClrTypeName(t)] = t;
            else if ((Gathers(t) || t is INamedTypeSymbol { IsAnonymousType: true }) && !Open(t)) _boxed[HeldAs(t)] = t;
            else if (t is INamedTypeSymbol { IsTupleType: false, IsAnonymousType: false } own && (IsAppCode(own) && IsDto(own) && own.TypeKind != TypeKind.Interface || own.TypeKind == TypeKind.Enum && (StringEnumType(own) || ConverterOf(own) is not null)) && !Open(own))
                _boxed[own.TypeKind == TypeKind.Enum ? ClrTypeName(own) : Tag(own)] = own;
        }

        // The types of the app's that a conversion makes object of without converting each: IEnumerable<Order> to IEnumerable<object>,
        // Func<Order> to Func<object>, Action<object> to Action<Order>, or a method to such a delegate.
        private void Varied(ITypeSymbol? from, IMethodSymbol? method, ITypeSymbol? to, HashSet<ITypeSymbol> found, int depth = 0)
        {
            if (to is not INamedTypeSymbol { IsGenericType: true } || depth > 6) return;
            to = Closed(to);
            from = from is null ? null : Closed(from);
            if (SymbolEqualityComparer.Default.Equals(from, to)) return;
            void Pair(ITypeSymbol a, ITypeSymbol b)
            {
                (a, b) = (Closed(a), Closed(b));
                if (SymbolEqualityComparer.Default.Equals(a, b)) return;
                if (a.IsReferenceType && Held(a, b)) found.Add(a); else Varied(a, null, b, found, depth + 1);
            }
            if (to is INamedTypeSymbol { DelegateInvokeMethod: { } invoke })
            {
                if ((method ?? (from as INamedTypeSymbol)?.DelegateInvokeMethod) is not { } given) return;
                if (method is not null) given = Closed(given);
                foreach (var (a, b) in invoke.Parameters.Zip(given.Parameters, (a, b) => (a, b))) Pair(a.Type, b.Type);
                if (!invoke.ReturnsVoid && !given.ReturnsVoid) Pair(given.ReturnType, invoke.ReturnType);
            }
            else if (from is not null && to is INamedTypeSymbol { TypeKind: TypeKind.Interface, Name: not ("IComparer" or "IEqualityComparer" or "IComparable" or "IEquatable") } wanted && wanted.OriginalDefinition.TypeParameters.Any(p => p.Variance != VarianceKind.None))
                foreach (var one in from.AllInterfaces.Concat(from is INamedTypeSymbol self ? new[] { self } : Array.Empty<INamedTypeSymbol>()).Where(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, wanted.OriginalDefinition)))
                    for (var i = 0; i < one.TypeArguments.Length; i++)
                        if (one.OriginalDefinition.TypeParameters[i].Variance == VarianceKind.Out) Pair(one.TypeArguments[i], wanted.TypeArguments[i]);
                        else if (one.OriginalDefinition.TypeParameters[i].Variance == VarianceKind.In) Pair(wanted.TypeArguments[i], one.TypeArguments[i]);
        }

        // An expression whose objects are held as object from here on: how they're written and compared is told, by the types they say.
        private string AsVaried(ExpressionSyntax e, TypeInfo info, Func<string> code)
        {
            if (info.ConvertedType is not INamedTypeSymbol { IsGenericType: true, TypeKind: TypeKind.Interface or TypeKind.Delegate } to || e is AnonymousFunctionExpressionSyntax) return code();
            var found = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
            Varied(info.Type, info.Type is null && to.TypeKind == TypeKind.Delegate ? _model.GetSymbolInfo(e, _ct).Symbol as IMethodSymbol : null, to, found);
            return found.Count == 0 ? code() : Told(found, code());
        }

        private string Told(IEnumerable<ITypeSymbol> types, string code)
        {
            var kinds = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var t in types.OfType<INamedTypeSymbol>().Where(t => !t.IsAnonymousType && IsAppCode(t)).SelectMany(t => (t.TypeKind == TypeKind.Interface ? Tagged(t) : Tagged(t).Append(t)).Where(x => !x.IsAbstract && x.TypeKind != TypeKind.Interface)))
            {
                NoteHeld(t);
                _varied[Tag(t)] = t;
                var (text, key, _) = Says(t);
                kinds[Tag(t)] = "[" + (text ?? "undefined") + ", " + key + "]";
            }
            return kinds.Count == 0 ? code : "$know({ " + string.Join(", ", kinds.Select(k => Str(k.Key) + ": " + k.Value)) + " }, " + code + ")";
        }

        // The value of a box known to be of this type (a nullable one: of the type under it).
        // f.ToString("N2", culture), c.CompareTo(other) of a value known only as an IFormattable or an IComparable: as the types of the app's that
        // are held say it, or else as ClientMembers writes it for .NET's. Null for another call.
        private string? ThroughFramework(IMethodSymbol m, InvocationExpressionSyntax inv)
        {
            if (!CanOwn || m.ContainingType.ToDisplayString() is not ("System.IFormattable" or "System.IComparable") || (inv.Expression as MemberAccessExpressionSyntax)?.Expression is var of && of is null && !(inv.Expression is MemberBindingExpressionSyntax && _binding is not null)
                || (of is null ? _bindingType : _model.GetTypeInfo(of, _ct).Type) is not { TypeKind: TypeKind.Interface or TypeKind.TypeParameter } by
                || StandIn(m) is not { } theirs || _model.GetOperation(inv, _ct) is not IInvocationOperation call) return null;
            var given = m.Parameters.Select((_, i) => "$x[" + i + "]").ToList();
            var ways = new List<string>();
            foreach (var held in Fitting(m.ContainingType).Values.OfType<INamedTypeSymbol>().Where(t => t.TypeKind is TypeKind.Class or TypeKind.Struct && IsAppCode(t) && IsDto(t)).GroupBy(Tag).Select(g => g.First()).OrderBy(t => Tag(t), StringComparer.Ordinal).ToList())
                if (held.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, m.ContainingType)) && held.FindImplementationForInterfaceMember(m) is IMethodSymbol its && OwnCall(Override(held, its) ?? its, "$o", given, inv) is { } made)
                    ways.Add("$isa($o, [" + Str(Tag(held)) + "]) ? " + made + " : ");
            var theirsCall = StandInCall(theirs, "$o", given, inv);
            return "(($o, ...$x) => " + string.Concat(ways) + theirsCall + ")(" + string.Join(", ", new[] { "$self(" + (of is null ? _binding : Held(by, _compilation.ObjectType) ? Box(Expr(of), by) : Expr(of)) + ")" }.Concat(Arguments(call.Arguments, inv.ArgumentList))) + ")";
        }

        private string Unboxed(string code, ITypeSymbol to, bool copy = true) => Underlying(to) is not { IsValueType: true } value ? code
            : value is INamedTypeSymbol own && !own.IsTupleType && IsAppCode(own) && IsDto(own) ? copy ? Copy(own, code) : code : code + "[$bv]";

        // (int)o, (Color)o, (Point)o, (int?)o.
        private string? Unbox(string code, ITypeSymbol to, ITypeSymbol? named = null)
        {
            to = Closed(to);
            if (IsNullable(to)) return "(($a) => $a == null ? null : " + Unbox("$a", Underlying(to)!, to) + ")(" + code + ")";
            if (to is INamedTypeSymbol own && !own.IsTupleType && IsAppCode(own) && IsDto(own)) return Copy(own, "$unbox(" + code + ", " + Str(Tag(own)) + ", null, " + Str(ClrTypeName(named ?? to)) + ")");
            var under = to is INamedTypeSymbol { EnumUnderlyingType: { } u } ? u : IntRange(to) is not null || Underlying(to)?.SpecialType is SpecialType.System_Int64 or SpecialType.System_UInt64 ? to : null;
            return "$unbox(" + code + ", " + Str(ClrTypeName(to)) + (named is null && under is null ? "" : ", " + (under is null ? "null" : Str(ClrTypeName(under)))) + (named is null ? "" : ", " + Str(ClrTypeName(named))) + ")";
        }

        // An expression as the object it's compared with as one.
        private string AsObject(ExpressionSyntax e) => TypeOf(e) is { } type && !IsNullLiteral(e) && Held(type, _compilation.ObjectType) ? Box(ExprCore(e, false), type) : Expr(e);

        private static ExpressionSyntax Outermost(ExpressionSyntax e)
        {
            while (e.Parent is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression }) e = (ExpressionSyntax)e.Parent;
            return e;
        }

        private ArgumentSyntax? InnerArgument(ExpressionSyntax e) => Outermost(e).Parent as ArgumentSyntax;

        // Whether the object is one only for .NET's own method or operator, whose translation reads the value as it is: "" + 5,
        // string.Format("{0}", 5), Console.WriteLine(5). (A state is given back: see Task.ContinueWith.)
        // The parameter an argument is for. (Roslyn has no operation of its own for one written (x) or x!: see Written.)
        private IParameterSymbol? ParameterOf(ArgumentSyntax argument) => (_model.GetOperation(argument, _ct) as IArgumentOperation)?.Parameter
            ?? (argument.Parent?.Parent is ExpressionSyntax call ? (_model.GetOperation(call, _ct) switch { IInvocationOperation i => i.Arguments, IObjectCreationOperation o => o.Arguments, _ => ImmutableArray<IArgumentOperation>.Empty })
                .FirstOrDefault(a => a.ArgumentKind == ArgumentKind.Explicit && argument.Span.Contains(a.Syntax.Span))?.Parameter : null);

        private bool AsItIs(ExpressionSyntax e)
        {
            e = Outermost(e);
            if (e.Parent is BinaryExpressionSyntax { RawKind: not (int)SyntaxKind.CoalesceExpression } or InterpolationSyntax || e.Parent is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.AddAssignmentExpression } adds && adds.Right == e) return true;
            // (string.Format(f, new object[] { a, b }): written out like string.Format(f, a, b).)
            if (e.Parent is InitializerExpressionSyntax { Parent: ArrayCreationExpressionSyntax { Parent: ArgumentSyntax list } } && list.Parent?.Parent is InvocationExpressionSyntax formats
                && (_model.GetSymbolInfo(formats, _ct).Symbol as IMethodSymbol) is { Name: "Format" or "AppendFormat" } f && !IsAppCode(f.ContainingType)) return true;
            if (e.Parent is not ArgumentSyntax argument || ParameterOf(argument) is not { } p
                && (argument.Parent?.Parent is not ExpressionSyntax call || (_model.GetSymbolInfo(call, _ct).Symbol as IMethodSymbol)?.Parameters.LastOrDefault() is not { IsParams: true } rest || (p = rest) is null)) return false;
            return p.Name != "state" && p.ContainingSymbol is IMethodSymbol m && (IsObject(p.OriginalDefinition.Type) || p.IsParams && ((p.OriginalDefinition.Type as IArrayTypeSymbol)?.ElementType ?? (p.OriginalDefinition.Type as INamedTypeSymbol)?.TypeArguments.FirstOrDefault()) is { } item && IsObject(item))
                && m.MethodKind != MethodKind.DelegateInvoke && (!IsAppCode(m.ContainingType) || IsBrowserType(m.ContainingType) || Attribute(m.OriginalDefinition, TemplateAttributeName) is not null) && !WrittenAgain(m.ContainingType) && StandIn(m) is null;
        }
    }
}
