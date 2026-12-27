using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    // The members of generic data types (Stack<T>.Push, Result<T>.Map<U>): translated once for each set of types they're used
    // with. The code is read as it's written, with T unknown: what depends on T is asked for by Closed (a default, a text,
    // what's equal), and what isn't asked for is refused, as a value of an unknown type is anywhere.
    internal sealed partial class JsTranslator
    {
        private Dictionary<ISymbol, ITypeSymbol> _closed = new(SymbolEqualityComparer.Default);

        // A type with the type parameters of the code being translated replaced by what they stand for.
        private ITypeSymbol Closed(ITypeSymbol type)
        {
            if (_closed.Count == 0) return type;
            switch (type)
            {
                case ITypeParameterSymbol p: return _closed.TryGetValue(p.OriginalDefinition, out var given) ? given : type;
                case IArrayTypeSymbol a: return _compilation.CreateArrayTypeSymbol(Closed(a.ElementType), a.Rank);
                case INamedTypeSymbol { IsAnonymousType: false } n when n.TypeArguments.Length > 0 || n.ContainingType is { IsGenericType: true }:
                    var outer = n.ContainingType is { IsGenericType: true } ? ((INamedTypeSymbol)Closed(n.ContainingType)).GetTypeMembers(n.Name, n.Arity).First() : n.OriginalDefinition;
                    if (n.Arity == 0) return outer;
                    return outer.Construct(n.TypeArguments.Select(Closed).ToArray());
                case INamedTypeSymbol { IsAnonymousType: true } made when made.GetMembers().OfType<IPropertySymbol>().ToList() is var had && had.Any(p => !SymbolEqualityComparer.Default.Equals(Closed(p.Type), p.Type)):
                    return _compilation.CreateAnonymousTypeSymbol(System.Collections.Immutable.ImmutableArray.CreateRange(had.Select(p => Closed(p.Type))), System.Collections.Immutable.ImmutableArray.CreateRange(had.Select(p => p.Name)));
                default: return type;
            }
        }

        // What a generic type records for other projects is one script for every T: only what's the same for all of them, whatever
        // T is (Items.Count, Error is null, Items = items). The rest is refused: those projects translate its code, for the T they use.
        private bool _forEachT;
        internal const string FileLocal = "is in a 'file' class of another project, whose code isn't recorded for this one: make that class internal";
        internal const string ItDependsOnT = "it depends on the types it's used with";

        private bool DependsOnT(ExpressionSyntax e, TypeInfo info)
        {
            bool Varies(ITypeSymbol? t) => t is not null && Open(Closed(t));
            var type = info.Type;
            var outer = Outermost(e);
            // x is null, x != null.
            bool IsNull(ExpressionSyntax x) => UnwrapParens(x) is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NullLiteralExpression };
            bool AskedForNull() => outer.Parent switch
            {
                BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } b => IsNull(b.Left == outer ? b.Right : b.Left),
                IsPatternExpressionSyntax { Pattern: ConstantPatternSyntax { Expression: var c } } => IsNull(c),
                IsPatternExpressionSyntax { Pattern: UnaryPatternSyntax { Pattern: ConstantPatternSyntax { Expression: var c } } } => IsNull(c),
                _ => false,
            };
            switch (e)
            {
                case TypeOfExpressionSyntax of when Varies(_model.GetTypeInfo(of.Type, _ct).Type):
                case QueryExpressionSyntax when Varies(type):
                    return true;
                case IsPatternExpressionSyntax or SwitchExpressionSyntax or BinaryExpressionSyntax { RawKind: (int)SyntaxKind.IsExpression or (int)SyntaxKind.AsExpression }
                    when e.DescendantNodes(n => n is not AnonymousFunctionExpressionSyntax).OfType<TypeSyntax>().Any(t => _model.GetSymbolInfo(t, _ct).Symbol is ITypeSymbol named && Varies(named)):
                    return true;
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } b
                    when !IsNull(b.Left) && !IsNull(b.Right) && (Varies(_model.GetTypeInfo(b.Left, _ct).Type) || Varies(_model.GetTypeInfo(b.Right, _ct).Type)):
                    return true;
                case InvocationExpressionSyntax call when _model.GetSymbolInfo(call, _ct).Symbol is IMethodSymbol m
                    && !(m.Name is "ToList" or "ToArray" or "Any" or "Count" or "Add" or "AddRange" && !IsAppCode(m.ContainingType) && !IsHash(Closed(m.ContainingType)))
                    && (m.TypeArguments.Any(Varies) || Varies(m.ContainingType) || (call.Expression switch { MemberAccessExpressionSyntax on => on.Expression, _ => null }) is { } receiver && Varies(_model.GetTypeInfo(receiver, _ct).Type)):
                    return true;
            }
            if (!Varies(type) || AskedForNull()) return false;
            var t = Closed(type!);
            if (outer.Parent is InterpolationSyntax || info.ConvertedType is { } to && !Varies(to)) return true;
            if (e is BaseObjectCreationExpressionSyntax or CollectionExpressionSyntax && t is INamedTypeSymbol made && !IsList(made) && made.TypeKind != TypeKind.Interface && !IsAppCode(made)) return true;
            if (t.IsReferenceType && t is not ITypeParameterSymbol) return false;
            // A T itself: only one given, kept once as it is (Value = value).
            if (e is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } && e.Parent is ExpressionStatementSyntax or ArrowExpressionClauseSyntax) return false;
            if (outer.Parent is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } into && into.Left == outer) return false;
            bool Kept(SyntaxNode? at) => at is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Parent: ExpressionStatementSyntax or ArrowExpressionClauseSyntax } or EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax };
            return !(e is IdentifierNameSyntax name && Kept(outer.Parent) && _model.GetSymbolInfo(e, _ct).Symbol is IParameterSymbol { RefKind: RefKind.None } given && SymbolEqualityComparer.Default.Equals(type, info.ConvertedType)
                && given.ContainingSymbol.DeclaringSyntaxReferences.Select(r => r.GetSyntax(_ct)).SelectMany(d => d.DescendantNodes()).OfType<IdentifierNameSyntax>()
                    .Count(i => i.Identifier.ValueText == name.Identifier.ValueText && (Kept(i.Parent) && (i.Parent is not AssignmentExpressionSyntax a || a.Right == i))) == 1);
        }

        // The method as its closed type has it.
        private IMethodSymbol Closed(IMethodSymbol m)
        {
            if (_closed.Count == 0) return m;
            var made = m;
            if (m.ContainingType.IsGenericType && Closed(m.ContainingType) is INamedTypeSymbol type)
                made = type.GetMembers(m.Name).OfType<IMethodSymbol>().FirstOrDefault(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, m.OriginalDefinition.PartialDefinitionPart ?? m.OriginalDefinition)) ?? m; // (a lambda isn't among them)
            return m.IsGenericMethod ? (made.IsDefinition || made.ContainingType.IsGenericType ? made.OriginalDefinition.ContainingType.IsGenericType ? made.ConstructedFrom : made.OriginalDefinition : made.ConstructedFrom).Construct(m.TypeArguments.Select(Closed).ToArray()) : made;
        }

        // Whether a type is made of one of these type parameters.
        private static bool Names(ITypeSymbol t, Dictionary<ISymbol, ITypeSymbol> parameters) => t switch
        {
            ITypeParameterSymbol => parameters.ContainsKey(t),
            IArrayTypeSymbol a => Names(a.ElementType, parameters),
            INamedTypeSymbol { IsAnonymousType: true } made => made.GetMembers().OfType<IPropertySymbol>().Any(p => Names(p.Type, parameters)),
            INamedTypeSymbol n => n.TypeArguments.Any(x => Names(x, parameters)) || n.ContainingType is { } outer && Names(outer, parameters),
            _ => false,
        };

        // Runs what translates a member of a type (and a generic method), whose type parameters stand for these.
        private T Closing<T>(INamedTypeSymbol type, IMethodSymbol? method, Func<T> translate)
        {
            var map = new Dictionary<ISymbol, ITypeSymbol>(SymbolEqualityComparer.Default);
            void Add(System.Collections.Immutable.ImmutableArray<ITypeParameterSymbol> parameters, System.Collections.Immutable.ImmutableArray<ITypeSymbol> arguments)
            {
                for (var i = 0; i < parameters.Length; i++)
                    if (!SymbolEqualityComparer.Default.Equals(parameters[i], arguments[i])) map[parameters[i]] = Closed(arguments[i]);
            }
            for (var t = type; t is not null; t = t.ContainingType) Add(t.OriginalDefinition.TypeParameters, t.TypeArguments);
            if (method is { IsGenericMethod: true })
            {
                Add(method.OriginalDefinition.TypeParameters, method.TypeArguments);
                if (method.OriginalDefinition.PartialImplementationPart is { } written) Add(written.TypeParameters, method.TypeArguments); // (its T is another symbol)
            }
            // (Box<T>'s Numbered makes a Box<(int, T)>: while T isn't known, as in what's recorded for other projects, T would stand for what has a
            // T in it, without end; so would Pair<A, B>.Swapped. They translate the type's own code, where it is: see ClientSources.)
            if (map.Values.Any(v => Names(v, map)) && type.DeclaringSyntaxReferences.FirstOrDefault() is { } own)
            {
                Error(own.GetSyntax(_ct), $"'{type.Name}' makes one of types that depend on its own");
                return default!;
            }
            var saved = _closed;
            _closed = map;
            try { return translate(); }
            finally { _closed = saved; }
        }

        /// <summary>A partial method without a body, whose calls C# drops.</summary>
        public static bool Dropped(IMethodSymbol m) => m.OriginalDefinition is { IsPartialDefinition: true, PartialImplementationPart: null, ReturnsVoid: true } d
            && d.DeclaringSyntaxReferences.Select(r => r.GetSyntax()).OfType<MethodDeclarationSyntax>().Any(x => !x.Modifiers.Any(k => k.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword));

        // A local function by its name in the script: a generic one's for the types it's used with here.
        private string LocalFunction(IMethodSymbol m, SyntaxNode node)
        {
            if (!m.IsGenericMethod) return Name(m.Name);
            var given = m.TypeArguments.Select(Closed).ToList();
            if (given.Any(t => Depth(t) > 10)) return Error(node, $"'{m.Name}' calls itself with ever more types; JavaScript would need one of each");
            var sets = LocalSets(node)[m.OriginalDefinition];
            var i = sets.FindIndex(s => s.SequenceEqual(given, SymbolEqualityComparer.Default));
            return i < 0 ? Error(node, "the types this generic local function is called with can't be told") : LocalFunctionName(m, i, sets.Count);
        }

        private static string LocalFunctionName(IMethodSymbol m, int i, int count) => count == 1 ? Name(m.Name) : m.Name + "$" + (i + 1);

        private static Dictionary<ISymbol, ITypeSymbol> With(Dictionary<ISymbol, ITypeSymbol> closed, IMethodSymbol m, IReadOnlyList<ITypeSymbol> given)
        {
            var map = new Dictionary<ISymbol, ITypeSymbol>(closed, SymbolEqualityComparer.Default);
            for (var i = 0; i < given.Count; i++) map[m.OriginalDefinition.TypeParameters[i]] = given[i];
            return map;
        }

        private readonly Dictionary<string, Dictionary<ISymbol, List<List<ITypeSymbol>>>> _localSets = new(StringComparer.Ordinal);

        // The types each generic local function around here is called with, in the member that has it: by its other code, and by the
        // functions themselves, for each set of theirs.
        private Dictionary<ISymbol, List<List<ITypeSymbol>>> LocalSets(SyntaxNode at)
        {
            var member = at.Ancestors().OfType<MemberDeclarationSyntax>().First();
            var given = _closed.Where(x => x.Key.ContainingSymbol is not IMethodSymbol { MethodKind: MethodKind.LocalFunction }).ToDictionary(x => x.Key, x => x.Value, SymbolEqualityComparer.Default);
            var key = _compilation.SyntaxTrees.TakeWhile(t => t != member.SyntaxTree).Count() + ":" + member.SpanStart + ":" + string.Join(",", given.Select(x => x.Key.Name + "=" + TypeText(x.Value)).OrderBy(x => x, StringComparer.Ordinal));
            if (_localSets.TryGetValue(key, out var known)) return known;
            var found = _localSets[key] = new Dictionary<ISymbol, List<List<ITypeSymbol>>>(SymbolEqualityComparer.Default);
            var model = Model(member.SyntaxTree);
            foreach (var f in member.DescendantNodes().OfType<LocalFunctionStatementSyntax>().Where(f => f.TypeParameterList is not null)) found[model.GetDeclaredSymbol(f, _ct)!] = new();
            var uses = member.DescendantNodes().OfType<SimpleNameSyntax>().Where(n => found.Keys.Any(f => f.Name == n.Identifier.ValueText))
                .Select(n => (Node: n, Method: model.GetSymbolInfo(n, _ct).Symbol as IMethodSymbol)).Where(x => x.Method is { MethodKind: MethodKind.LocalFunction, IsGenericMethod: true }).ToList();
            var saved = _closed;
            for (var more = true; more;)
            {
                more = false;
                foreach (var (node, method) in uses)
                {
                    IEnumerable<Dictionary<ISymbol, ITypeSymbol>> within = new[] { given };
                    foreach (var f in node.Ancestors().OfType<LocalFunctionStatementSyntax>().Where(f => f.TypeParameterList is not null))
                        if (model.GetDeclaredSymbol(f, _ct) is IMethodSymbol around) within = within.SelectMany(w => found[around].ToList().Select(s => With(w, around, s))).ToList();
                    foreach (var map in within.ToList())
                    {
                        _closed = map;
                        var types = method!.TypeArguments.Select(Closed).ToList();
                        if (types.Any(t => Depth(t) > 10) || found[method.OriginalDefinition].Count >= 100 || found[method.OriginalDefinition].Any(s => s.SequenceEqual(types, SymbolEqualityComparer.Default))) continue;
                        found[method.OriginalDefinition].Add(types);
                        more = true;
                    }
                }
            }
            _closed = saved;
            return found;
        }

        // A member as its closed type has it: what's found out about a generic type's holds for these types only.
        private ISymbol AsClosed(ISymbol member) => member.ContainingType is { IsGenericType: true } type && Closed(type) is INamedTypeSymbol closed
            ? closed.GetMembers(member.Name).FirstOrDefault(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, member.OriginalDefinition)) ?? member : member.OriginalDefinition;

        // Why a generic data type's method can't be written out for these types; null when it can.
        private string? CantClose(IMethodSymbol m)
        {
            var given = new List<ITypeSymbol>();
            for (var t = m.ContainingType; t is not null; t = t.ContainingType) given.AddRange(t.TypeArguments);
            if (m.IsGenericMethod) given.AddRange(m.TypeArguments);
            var name = $"'{m.ContainingType.Name}.{m.Name}'";
            if (given.Any(t => Depth(t) > 10)) return $"{name} calls itself with ever more types; JavaScript would need one of each";
            return null;
        }

        // a.CompareTo(b) of a T: IComparable<T>, as what T stands for orders itself. Null for another call.
        private string? ByOrder(IMethodSymbol m, InvocationExpressionSyntax inv)
        {
            if (m.Name != "CompareTo" || m.ContainingType.OriginalDefinition.ToDisplayString() != "System.IComparable<T>" || inv.Expression is not MemberAccessExpressionSyntax { Expression: var self }
                || _model.GetTypeInfo(self, _ct).Type is not ITypeParameterSymbol p || Closed(p) is ITypeParameterSymbol and var _) return null;
            var type = Closed(p);
            if (Ordered(type, false) is { } why || IsNullable(type) && (why = "a nullable value has no CompareTo") is not null) return Error(inv, why);
            var order = type.SpecialType switch
            {
                SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16 => "(($a, $b) => $a - $b)", // (their difference, as .NET's do)
                SpecialType.System_Char => "(($a, $b) => $a.charCodeAt(0) - $b.charCodeAt(0))",
                _ => OwnOrder(type) ?? "$compare",
            };
            return order + "(" + (type.IsReferenceType ? "$self(" + Expr(self) + ")" : Expr(self)) + ", " + Expr(inv.ArgumentList.Arguments[0].Expression) + ")";
        }

        // The names classes are tested or cast by in a tree: (Button)sender, o is Money m. (Read once for a tree.)
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SyntaxTree, HashSet<string>> Tests = new();

        internal static HashSet<string> TestsIn(SyntaxTree tree)
        {
            return Tests.GetValue(tree, x => new HashSet<string>(x.GetRoot().DescendantNodes().SelectMany(n => n switch
                {
                    UsingDirectiveSyntax { Alias: not null, Name: { } real } => new[] { Last(real) }, // (o is Alias)
                    CastExpressionSyntax cast => new[] { Last(cast.Type) },
                    ForEachStatementSyntax { Type: { IsVar: false } each } => new[] { Last(each) },
                    BinaryExpressionSyntax b when b.Kind() is SyntaxKind.IsExpression or SyntaxKind.AsExpression => new[] { Last(b.Right) },
                    DeclarationPatternSyntax d => new[] { Last(d.Type) },
                    TypePatternSyntax p => new[] { Last(p.Type) },
                    RecursivePatternSyntax { Type: { } r } => new[] { Last(r) },
                    ConstantPatternSyntax k => new[] { Last(k.Expression) }, // (o is Money, in a pattern)
                    GenericNameSyntax { Identifier.ValueText: "OfType" or "Cast" } g => g.TypeArgumentList.Arguments.Select(Last),
                    _ => Enumerable.Empty<string>(),
                }).Where(name => name.Length > 0).Select(name => x.GetRoot().DescendantNodes().OfType<TypeParameterSyntax>().Any(p => p.Identifier.ValueText == name) ? "*" : name), StringComparer.Ordinal)); // (e is T: any may be asked)

            static string Last(ExpressionSyntax e) => e switch
            {
                NullableTypeSyntax n => Last(n.ElementType),
                QualifiedNameSyntax q => q.Right.Identifier.ValueText,
                AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
                SimpleNameSyntax s => s.Identifier.ValueText,
                MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
                _ => "",
            };
        }

        // Whether code of the type's project tests for it, or casts to it: an object of one says which type it is (see IsTagged).
        private bool TestedFor(INamedTypeSymbol t)
        {
            if (Source(t).Length == 0) return false;
            if (_tested is not { } names)
            {
                _tested = names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var tree in _compilation.SyntaxTrees)
                    names.UnionWith(TestsIn(tree));
            }
            return names.Contains(t.Name) || names.Contains("*");
        }

        private HashSet<string>? _tested;

        // EqualityComparer<T>.Default.Equals(a, b). Null for another call.
        private string? DefaultComparer(IMethodSymbol m, InvocationExpressionSyntax inv)
        {
            // object.Equals(a, b) of two values of one type is what that type's equality is.
            if (m is { Name: "Equals", IsStatic: true, Parameters.Length: 2, ContainingType.SpecialType: SpecialType.System_Object })
            {
                if (inv.ArgumentList.Arguments.Count == 2 && inv.ArgumentList.Arguments.Any(a => IsNullLiteral(a.Expression) || IsObject(TypeOf(a.Expression)))) return "$oeq(" + AsObject(inv.ArgumentList.Arguments[0].Expression) + ", " + AsObject(inv.ArgumentList.Arguments[1].Expression) + ")";
                var pair = inv.ArgumentList.Arguments;
                if (pair.Any(a => a.NameColon is not null) || _model.GetTypeInfo(pair[0].Expression, _ct).Type is not { } left || _model.GetTypeInfo(pair[1].Expression, _ct).Type is not { } right) return null;
                (left, right) = (Closed(left), Closed(right));
                if (left.SpecialType == SpecialType.System_Object || !SymbolEqualityComparer.Default.Equals(Underlying(left), Underlying(right))) return Error(inv, "object.Equals works here on two values of one type (a value of object doesn't carry its .NET type)");
                var (by, not) = Equality(Underlying(left)!);
                return not is not null ? Error(inv, not) : "(($a, $b) => $a == null || $b == null ? $a == $b : " + (by is null ? "$qSame($a, $b)" : "(($k) => $k($a) === $k($b))(" + by + ")") + ")(" + Expr(pair[0].Expression) + ", " + Expr(pair[1].Expression) + ")";
            }
            // a.Equals(b) of two T's: as what T stands for is equal.
            if (m is { Name: "Equals", IsStatic: false, Parameters.Length: 1 } && inv.Expression is MemberAccessExpressionSyntax { Expression: var of } && _model.GetTypeInfo(of, _ct).Type is { } open and (ITypeParameterSymbol or { TypeKind: TypeKind.Interface }) && Closed(open) is var known and not ITypeParameterSymbol
                && !IsNullable(known) && _model.GetTypeInfo(inv.ArgumentList.Arguments[0].Expression, _ct).Type is { } other && (open is ITypeParameterSymbol ? SymbolEqualityComparer.Default.Equals(other, open) : OnlyObjects(open) && (OnlyObjects(other) || other.TypeKind == TypeKind.Class && IsDto((INamedTypeSymbol)other))))
            {
                var (value, unequal) = Equality(known);
                return unequal is not null ? Error(inv, unequal) : "(($a, $b) => $b != null && " + (value is null ? "$qSame($a, $b)" : "(($k) => $k($a) === $k($b))(" + value + ")") + ")($self(" + Expr(of) + "), " + Expr(inv.ArgumentList.Arguments[0].Expression) + ")";
            }
            if (m is { Name: "Equals", IsStatic: false, Parameters.Length: 1, ContainingType.SpecialType: SpecialType.System_Object } && inv.Expression is MemberAccessExpressionSyntax { Expression: var list } && _model.GetTypeInfo(list, _ct).Type is { } gathers
                && (Collected(gathers = Closed(gathers)) || gathers is IArrayTypeSymbol || IsList(gathers) || IsHash(gathers)))
                return "($eid($self(" + Expr(list) + ")) === $eid(" + Expr(inv.ArgumentList.Arguments[0].Expression) + "))";
            // Of two objects of a class of the app's that has no Equals: whether they're the same one.
            if (m is { Name: "Equals", IsStatic: false, Parameters.Length: 1, ContainingType.SpecialType: SpecialType.System_Object } && inv.Expression is MemberAccessExpressionSyntax { Expression: var one } && _model.GetTypeInfo(one, _ct).Type is { } its
                && Closed(its) is INamedTypeSymbol { TypeKind: TypeKind.Class, IsAnonymousType: false } own && IsAppCode(own) && IsDto(own) && inv.ArgumentList.Arguments[0].Expression is var given)
            {
                if (IsNullLiteral(given)) return "($self(" + Expr(one) + "), false)";
                var (value, unequal) = Equality(own);
                if (unequal is not null) return Error(inv, unequal);
                if (value is null && _model.GetTypeInfo(given, _ct).Type is { IsReferenceType: true }) return "$qSame($self(" + Expr(one) + "), " + Expr(given) + ")";
            }
            if (m.Name != "Equals" || m.Parameters.Length != 2 || m.ContainingType.OriginalDefinition.ToDisplayString() != "System.Collections.Generic.EqualityComparer<T>"
                || inv.Expression is not MemberAccessExpressionSyntax { Expression: var comparer } || _model.GetSymbolInfo(comparer, _ct).Symbol is not IPropertySymbol { Name: "Default" }) return null;
            var (key, why) = Equality(Underlying(Closed(m.ContainingType.TypeArguments[0]))!);
            if (why is not null) return Error(inv, why);
            var args = inv.ArgumentList.Arguments;
            if (args.Any(a => a.NameColon is not null)) return Error(inv, "pass the two values without names");
            return "(($a, $b) => $a == null || $b == null ? $a == $b : " + (key is null ? "$qSame($a, $b)" : "(($k) => $k($a) === $k($b))(" + key + ")") + ")(" + Expr(args[0].Expression) + ", " + Expr(args[1].Expression) + ")";
        }
    }
}
