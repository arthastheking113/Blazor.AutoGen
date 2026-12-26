using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    // Query syntax (from x in xs where ... select ...), clause by clause as the C# specification rewrites it into calls of
    // Enumerable's methods. Several range variables travel as one object, which each clause's function takes apart: ({ x, y }) => ...
    internal sealed partial class JsTranslator
    {
        private string Query(QueryExpressionSyntax query)
        {
            var from = query.FromClause;
            if (Clause(from) is { } wrong) return wrong;
            var source = Source(from.Expression);
            var names = new List<string> { Name(from.Identifier.ValueText) };
            return QueryBody(query.Body, source, names);
        }

        // What the lambda of a clause takes: x, or { x, y }.
        private static string Row(List<string> names) => names.Count == 1 ? names[0] : "{ " + string.Join(", ", names) + " }";
        private static string Function(List<string> names, string code) => "(" + Row(names) + ") => " + (code.StartsWith("{", StringComparison.Ordinal) ? "(" + code + ")" : code);

        // The items of a clause's source: structs are copied, as .NET's are.
        private string Source(ExpressionSyntax e)
        {
            var type = _model.GetTypeInfo(e, _ct).Type;
            var item = type switch { IArrayTypeSymbol a => a.ElementType, INamedTypeSymbol { TypeArguments.Length: 1 } n when !IsString(n) => n.TypeArguments[0], _ => null };
            var code = Expr(e);
            return item is not null && IsStructDto(item) ? "$qCopies(" + code + ", $v => " + Copy(item, "$v") + ")" : code;
        }

        // Why a clause can't be translated: it isn't Enumerable's method, or it casts the items; null when it can.
        private string? Clause(QueryClauseSyntax clause)
        {
            var info = _model.GetQueryClauseInfo(clause, _ct);
            foreach (var symbol in new[] { info.OperationInfo.Symbol, info.CastInfo.Symbol })
                if (symbol is IMethodSymbol m && Refused(m, clause) is { } refused) return refused;
            var (typed, expression) = clause switch
            {
                FromClauseSyntax f => (f.Type, f.Expression),
                JoinClauseSyntax j => (j.Type, j.InExpression),
                _ => (null, null),
            };
            if (typed is not null && _model.GetTypeInfo(typed, _ct).Type is { } to && _model.GetTypeInfo(expression!, _ct).Type is { } given
                && !(ElementType(given) is { } item && _compilation.ClassifyConversion(item, to) is { IsImplicit: true, IsUserDefined: false, IsNumeric: false }))
                return Error(typed, "a range variable of another type than the items casts each one, which isn't supported in a query: write 'from x in items.Cast<T>()' or OfType<T>()");
            return null;
        }

        private string? Refused(IMethodSymbol m, SyntaxNode node) =>
            (m.ReducedFrom ?? m).ContainingType.ToDisplayString() == "System.Linq.Enumerable" ? null : Error(node, IsAppCode(m.ContainingType) ? $"query syntax works on lists, arrays and LINQ's results, not on '{m.ContainingType.Name}', which has its own {m.Name}: call that as a method"
                : $"'{m.ContainingType.ToDisplayString()}.{m.Name}' is .NET code, which isn't in the browser: query syntax works on lists, arrays and LINQ's results");

        private string QueryBody(QueryBodySyntax body, string source, List<string> names)
        {
            for (var k = 0; k < body.Clauses.Count; k++)
            {
                var clause = body.Clauses[k];
                if (clause is not OrderByClauseSyntax && Clause(clause) is { } wrong) return wrong;
                switch (clause)
                {
                    case WhereClauseSyntax w:
                        source = "$qWhere(" + source + ", " + Function(names, Expr(w.Condition)) + ")";
                        break;
                    case LetClauseSyntax l:
                        var let = Name(l.Identifier.ValueText);
                        source = "$qSelect(" + source + ", " + Function(names, "{ " + string.Join(", ", names) + ", " + let + ": " + Wrap(Value(l.Expression)) + " }") + ")";
                        names.Add(let);
                        break;
                    case FromClauseSyntax f:
                    {
                        var inner = Source(f.Expression);
                        var added = Name(f.Identifier.ValueText);
                        source = "$qSelectMany(" + source + ", " + Function(names, inner) + ", " + Pair(names, added) + ")";
                        names.Add(added);
                        break;
                    }
                    case JoinClauseSyntax j:
                    {
                        if (_model.GetTypeInfo(j.LeftExpression, _ct).ConvertedType is { } key && JoinKey(key) is { } byValue) return Error(j.LeftExpression, byValue);
                        var added = Name(j.Identifier.ValueText);
                        var inner = Source(j.InExpression);
                        var left = Function(names, Expr(j.LeftExpression));
                        var right = Function(new List<string> { added }, Expr(j.RightExpression));
                        if (j.Into is { } into) added = Name(into.Identifier.ValueText);
                        source = (j.Into is null ? "$qJoin(" : "$qGroupJoin(") + source + ", " + inner + ", " + left + ", " + right + ", " + Pair(names, added) + (EqualityKey(_model.GetTypeInfo(j.LeftExpression, _ct).ConvertedType) is { } joinKey ? ", " + joinKey : "") + ")";
                        names.Add(added);
                        break;
                    }
                    case OrderByClauseSyntax o:
                        for (var i = 0; i < o.Orderings.Count; i++)
                        {
                            var ordering = o.Orderings[i];
                            if (_model.GetSymbolInfo(ordering, _ct).Symbol is IMethodSymbol m && Refused(m, ordering) is { } refused) return refused;
                            if (_model.GetTypeInfo(ordering.Expression, _ct).Type is { } ordered && Ordered(ordered, false) is { } why)
                                return Error(ordering.Expression, why);
                            source = (i == 0 ? "$qOrderBy(" : "$qThenBy(") + source + ", " + Function(names, Expr(ordering.Expression)) + ", " + (ordering.AscendingOrDescendingKeyword.IsKind(SyntaxKind.DescendingKeyword) ? "true" : "false")
                                + (OwnOrder(_model.GetTypeInfo(ordering.Expression, _ct).Type) is { } own ? ", " + own : "") + ")";
                        }
                        break;
                    default:
                        return Error(clause, "this query clause isn't supported");
                }
            }
            switch (body.SelectOrGroup)
            {
                case SelectClauseSyntax s:
                    if (_model.GetSymbolInfo(s, _ct).Symbol is IMethodSymbol select && Refused(select, s) is { } refusedSelect) return refusedSelect;
                    // (select x alone after other clauses adds no call in C#; one more changes nothing here.)
                    source = "$qSelect(" + source + ", " + Function(names, Value(s.Expression)) + ")";
                    break;
                case GroupClauseSyntax g:
                    if (_model.GetSymbolInfo(g, _ct).Symbol is IMethodSymbol group && Refused(group, g) is { } refusedGroup) return refusedGroup;
                    if (_model.GetTypeInfo(g.ByExpression, _ct).Type is { } by && ByValue(by) is { } groupedByValue) return Error(g.ByExpression, groupedByValue);
                    source = "$qGroupBy(" + source + ", " + Function(names, Expr(g.ByExpression)) + ", " + Function(names, Value(g.GroupExpression)) + (EqualityKey(_model.GetTypeInfo(g.ByExpression, _ct).Type) is { } groupKey ? ", undefined, " + groupKey : "") + ")";
                    break;
            }
            return body.Continuation is { } next ? QueryBody(next.Body, source, new List<string> { Name(next.Identifier.ValueText) }) : source;

            static string Pair(List<string> names, string added) => "(" + Row(names) + ", " + added + ") => ({ " + string.Join(", ", names) + ", " + added + " })";
        }

        // Join's keys are found as .NET's default equality finds them. Why a type's can't be; null when they can.
        private string? JoinKey(ITypeSymbol key) => ByValue(key);

        // new Order { Items = { a, b }, Address = { City = "x" } }: what the braces say is added to, or set on, the value the
        // object's own initializer made.
        // (And what's written after such braces and could tell: set when they're done, as C# does.)
        private bool IsNested(ExpressionSyntax x) => IsBraces(x) || x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax, Right: var later } && x.Parent is InitializerExpressionSyntax all
            && all.Expressions.TakeWhile(e => e != x).Any(IsBraces) && (!Unseen(later) || Touched(later, all));

        private static bool IsBraces(ExpressionSyntax x) =>
            x is AssignmentExpressionSyntax { Right: InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ObjectInitializerExpression or (int)SyntaxKind.CollectionInitializerExpression } };

        // Whether the nested braces may change a variable the value reads, or run something before a division by zero.
        private static string NotSet(ExpressionSyntax x) => x is AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax } ? "an element can't be set in this initializer; set it after making the object" : "only 'Property = value' is supported in an object initializer";

        private bool Touched(ExpressionSyntax later, InitializerExpressionSyntax initializer)
        {
            var braces = initializer.Expressions.Where(IsBraces).ToList();
            bool Changes(SyntaxNode n) => n is InvocationExpressionSyntax or AssignmentExpressionSyntax { Left: not IdentifierNameSyntax { Parent.Parent: InitializerExpressionSyntax } } or BaseObjectCreationExpressionSyntax or DeclarationExpressionSyntax
                || n is PostfixUnaryExpressionSyntax { RawKind: not (int)SyntaxKind.SuppressNullableWarningExpression } || n.IsKind(SyntaxKind.PreIncrementExpression) || n.IsKind(SyntaxKind.PreDecrementExpression);
            if (!braces.Any(b => b.DescendantNodes().Any(Changes))) return false;
            if (later.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => b.Kind() is SyntaxKind.DivideExpression or SyntaxKind.ModuloExpression && !_model.GetConstantValue(b.Right, _ct).HasValue)) return true;
            if (braces.SelectMany(b => b.DescendantNodes().OfType<SingleVariableDesignationSyntax>()).Any(d => later.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(n => n.Identifier.ValueText == d.Identifier.ValueText))) return true;
            var read = later.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Select(n => _model.GetSymbolInfo(n, _ct).Symbol).Where(s => s is ILocalSymbol or IParameterSymbol).Select(s => s!).ToList();
            if (read.Count == 0) return false;
            // (Written in the braces, or by a function they may call.)
            var body = initializer.Ancestors().LastOrDefault(a => a is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or PropertyDeclarationSyntax or GlobalStatementSyntax) ?? initializer;
            return body.DescendantNodes().Any(n => (n switch
                {
                    AssignmentExpressionSyntax a => a.Left.DescendantNodesAndSelf(),
                    PostfixUnaryExpressionSyntax u => u.Operand.DescendantNodesAndSelf(),
                    PrefixUnaryExpressionSyntax u when u.IsKind(SyntaxKind.PreIncrementExpression) || u.IsKind(SyntaxKind.PreDecrementExpression) => u.Operand.DescendantNodesAndSelf(),
                    ArgumentSyntax { RefKindKeyword.RawKind: not 0 } g => g.Expression.DescendantNodesAndSelf(),
                    _ => Enumerable.Empty<SyntaxNode>(),
                }).OfType<IdentifierNameSyntax>().Any(i => read.Contains(_model.GetSymbolInfo(i, _ct).Symbol, SymbolEqualityComparer.Default))
                && n.Ancestors().Any(a => a is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax || braces.Contains(a)));
        }

        private string Nested(string made, InitializerExpressionSyntax? initializer)
        {
            if (initializer is null || !initializer.Expressions.Any(IsNested)) return made;
            var o = "$o" + _temp++;
            var steps = new List<string>();
            foreach (var x in initializer.Expressions.Where(IsNested))
                if (IsBraces(x)) Fill(o, (AssignmentExpressionSyntax)x, steps); else Put(o, (AssignmentExpressionSyntax)x, steps);
            if (HasAwait(initializer)) return Error(initializer, "assign the awaited values to locals first: a nested initializer can't await");
            return "((" + o + ") => (" + string.Join(", ", steps.Concat(new[] { o })) + "))(" + made + ")";
        }

        private void Put(string owner, AssignmentExpressionSyntax a, List<string> steps) =>
            steps.Add(Member(a.Left, null, write: true, receiverCode: owner) + " = " + (_model.GetTypeInfo(a.Left, _ct).Type is { } t ? DataValue(t, a.Right) : Value(a.Right)));

        private void Fill(string owner, AssignmentExpressionSyntax set, List<string> steps)
        {
            var braces = (InitializerExpressionSyntax)set.Right;
            var type = _model.GetTypeInfo(set.Left, _ct).Type;
            var target = Member(set.Left, null, write: false, receiverCode: owner);
            if (type is null) { Error(set, "the property's type can't be resolved"); return; }
            if (braces.IsKind(SyntaxKind.ObjectInitializerExpression) && !IsHash(type) && !(type.TypeKind == TypeKind.Interface && IsDictionary(type)))
            {
                if (IsStructDto(type)) { Error(set, "a struct's property can't be set in place"); return; }
                foreach (var x in braces.Expressions)
                    if (IsBraces(x)) Fill(target, (AssignmentExpressionSyntax)x, steps);
                    else if (x is AssignmentExpressionSyntax { Left: IdentifierNameSyntax } a) Put(target, a, steps);
                    else Error(x, NotSet(x));
                return;
            }
            foreach (var x in braces.Expressions)
                if (type.TypeKind == TypeKind.Interface && IsDictionary(type) && HashAdd("$self(" + target + ")", x, false) is { } put) steps.Add(put);
                else if (type is INamedTypeSymbol { TypeKind: TypeKind.Interface, TypeArguments.Length: 1 } some && some.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IList<T>" or "System.Collections.Generic.ICollection<T>" or "System.Collections.Generic.ISet<T>" && x is not (InitializerExpressionSyntax or AssignmentExpressionSyntax))
                    steps.Add("(($l, $x) => Array.isArray($l) ? $bump($grows($l)).push($x) : $l instanceof $Hash ? $l.put($x, undefined, 2) : $throw($untold(\"what it is\")))($self(" + target + "), " + DataValue(some.TypeArguments[0], x) + ")");
                else if (type is INamedTypeSymbol dto && IsDto(dto) && _model.GetCollectionInitializerSymbolInfo(x, _ct).Symbol is IMethodSymbol { ReducedFrom: null } added && (x is InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ComplexElementInitializerExpression } many ? many.Expressions.ToList() : new List<ExpressionSyntax> { x }) is var given
                         && added.Parameters.Length == given.Count && !added.Parameters.Any(p => p.IsParams) && OwnCall(added, "$self(" + target + ")", given.Select((g, i) => DataValue(added.Parameters[i].Type, g)).ToList(), x) is { } call) steps.Add(call);
                else if (IsHash(type) && HashAdd(target, x, ((INamedTypeSymbol)type).TypeArguments.Length == 1) is { } add) steps.Add(add);
                else if (IsList(type) && x is not InitializerExpressionSyntax) steps.Add("$bump(" + target + ").push(" + Value(x) + ")");
                else Error(x, $"a nested {{ ... }} can't add to a '{type.ToDisplayString()}' here; add to it once the object is made");
        }

        // One element of a dictionary's or a set's initializer; null for a form they don't have.
        private string? HashAdd(string hash, ExpressionSyntax x, bool set) => x switch
        {
            InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ComplexElementInitializerExpression, Expressions: { Count: 2 } pair } when !set =>
                hash + ".put(" + Value(pair[0]) + ", " + Value(pair[1]) + ", 1)",
            AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax { ArgumentList.Arguments: { Count: 1 } at }, Right: var value } when !set && value is not InitializerExpressionSyntax =>
                hash + ".put(" + Value(at[0].Expression) + ", " + Value(value) + ", 0)",
            not (InitializerExpressionSyntax or AssignmentExpressionSyntax) when set => hash + ".put(" + Value(x) + ", undefined, 2)",
            _ => null,
        };
    }
}
