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
                default: return type;
            }
        }

        // The method as its closed type has it.
        private IMethodSymbol Closed(IMethodSymbol m)
        {
            if (_closed.Count == 0) return m;
            var made = m;
            if (m.ContainingType.IsGenericType && Closed(m.ContainingType) is INamedTypeSymbol type)
                made = type.GetMembers(m.Name).OfType<IMethodSymbol>().First(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, m.OriginalDefinition));
            return m.IsGenericMethod ? (made.IsDefinition || made.ContainingType.IsGenericType ? made.OriginalDefinition.ContainingType.IsGenericType ? made.ConstructedFrom : made.OriginalDefinition : made.ConstructedFrom).Construct(m.TypeArguments.Select(Closed).ToArray()) : made;
        }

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
            if (method is { IsGenericMethod: true }) Add(method.OriginalDefinition.TypeParameters, method.TypeArguments);
            var saved = _closed;
            _closed = map;
            try { return translate(); }
            finally { _closed = saved; }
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

        // Whether code of the type's project tests for it, or casts to it: an object of one says which type it is (see IsTagged).
        private bool TestedFor(INamedTypeSymbol t)
        {
            if (Source(t).Length == 0) return false;
            var project = ClientSources.ProjectOf(Source(t)[0].SyntaxTree);
            if (!_tested.TryGetValue(project ?? "", out var names))
            {
                _tested[project ?? ""] = names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var tree in _compilation.SyntaxTrees)
                    if (ClientSources.ProjectOf(tree) == project)
                        names.UnionWith(Tests.GetValue(tree, x => new HashSet<string>(x.GetRoot().DescendantNodes().SelectMany(n => n switch
                        {
                            CastExpressionSyntax cast => new[] { Last(cast.Type) },
                            BinaryExpressionSyntax b when b.Kind() is SyntaxKind.IsExpression or SyntaxKind.AsExpression => new[] { Last(b.Right) },
                            DeclarationPatternSyntax d => new[] { Last(d.Type) },
                            TypePatternSyntax p => new[] { Last(p.Type) },
                            RecursivePatternSyntax { Type: { } r } => new[] { Last(r) },
                            ConstantPatternSyntax k => new[] { Last(k.Expression) }, // (o is Money, in a pattern)
                            GenericNameSyntax { Identifier.ValueText: "OfType" or "Cast" } g => g.TypeArgumentList.Arguments.Select(Last),
                            _ => Enumerable.Empty<string>(),
                        }).Where(name => name.Length > 0), StringComparer.Ordinal)));
            }
            return names.Contains(t.Name);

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

        private readonly Dictionary<string, HashSet<string>> _tested = new(StringComparer.Ordinal);

        // EqualityComparer<T>.Default.Equals(a, b). Null for another call.
        private string? DefaultComparer(IMethodSymbol m, InvocationExpressionSyntax inv)
        {
            if (m.Name != "Equals" || m.Parameters.Length != 2 || m.ContainingType.OriginalDefinition.ToDisplayString() != "System.Collections.Generic.EqualityComparer<T>"
                || inv.Expression is not MemberAccessExpressionSyntax { Expression: var comparer } || _model.GetSymbolInfo(comparer, _ct).Symbol is not IPropertySymbol { Name: "Default" }) return null;
            var (key, why) = Equality(Underlying(m.ContainingType.TypeArguments[0])!);
            if (why is not null) return Error(inv, why);
            var args = inv.ArgumentList.Arguments;
            if (args.Any(a => a.NameColon is not null)) return Error(inv, "pass the two values without names");
            return "(($a, $b) => $a == null || $b == null ? $a == $b : " + (key is null ? "$qSame($a, $b)" : "(($k) => $k($a) === $k($b))(" + key + ")") + ")(" + Expr(args[0].Expression) + ", " + Expr(args[1].Expression) + ")";
        }
    }
}
