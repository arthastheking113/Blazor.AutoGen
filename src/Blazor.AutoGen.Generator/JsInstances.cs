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
    // Overloads and generic methods of [ClientOnly] classes, as members of a JavaScript object, which has one per name.
    internal sealed partial class JsTranslator
    {
        /// <summary>
        /// A method's name in its class's script: its own, or for an overload its own and its parameters' types. An overload
        /// is counted among the methods at least as visible as it: a call from another project, which doesn't see the
        /// private ones, has to come to the same name.
        /// </summary>
        public static string JsName(IMethodSymbol m)
        {
            m = m.OriginalDefinition;
            var level = Level(m);
            var overloaded = m.ContainingType.GetMembers(m.Name).OfType<IMethodSymbol>()
                .Any(x => x.MethodKind == MethodKind.Ordinary && !x.IsGenericMethod && Level(x) >= level && !SymbolEqualityComparer.Default.Equals(x, m) && !IsOtherPart(x, m));
            return overloaded ? m.Name + "$" + string.Join("$", m.Parameters.Select(p => Plain(TypeKey(p.Type)) + (p.RefKind == RefKind.None ? "" : "_r"))) : m.Name;

            static int Level(IMethodSymbol m) => m.DeclaredAccessibility switch { Accessibility.Public => 2, Accessibility.Internal => 1, _ => 0 };
            static bool IsOtherPart(IMethodSymbol a, IMethodSymbol b) =>
                SymbolEqualityComparer.Default.Equals(a.PartialDefinitionPart ?? a, b.PartialDefinitionPart ?? b);
        }

        // A type's name as part of a JavaScript name: each other character by its code, so that two types never share one.
        private static string Plain(string type)
        {
            var sb = new StringBuilder();
            foreach (var c in type)
                if (c < 128 && char.IsLetterOrDigit(c)) sb.Append(c);
                else sb.Append('_').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append('_');
            return sb.ToString();
        }

        private const int MaxInstances = 200;
        private const string OriginKind = "BAG.origin";

        // A generic method for one set of type arguments: a method of its own, written with the types in their place.
        private sealed class Instance
        {
            public string Key = "", Name = "", Js = "", With = "";
            public SyntaxTree Tree = null!, Origin = null!;
            public IMethodSymbol Definition = null!;
        }

        private Dictionary<string, Instance> _instances = new(StringComparer.Ordinal);
        private readonly Dictionary<string, IMethodSymbol> _wanted = new(StringComparer.Ordinal); // generic [ClientOnly] methods called that aren't written out yet: Translate does, then starts over

        private static string InstanceKey(IMethodSymbol m)
        {
            m = m.ReducedFrom is null ? m : m.GetConstructedReducedFrom() ?? m;
            return m.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + " <" + string.Join(",", m.TypeArguments.Select(TypeText));
        }

        private static readonly SymbolDisplayFormat InstanceFormat = SymbolDisplayFormat.FullyQualifiedFormat
            .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

        private static string TypeText(ITypeSymbol t) => t.ToDisplayString(InstanceFormat);

        // Whether a T of a method's is an interface's with static members (T : INumber<T>): a + b of two bytes is a byte then, and T.Zero is
        // the interface's, which with byte written in T's place they aren't. Such a method is translated as a data type's is, from its own code.
        internal static bool ByStatics(IMethodSymbol m) => m.OriginalDefinition.TypeParameters.Any(p => p.ConstraintTypes.OfType<INamedTypeSymbol>()
            .SelectMany(c => c.AllInterfaces.Concat(new[] { c })).Any(i => i.TypeKind == TypeKind.Interface && i.GetMembers().Any(x => x.IsStatic && (x.IsAbstract || x.IsVirtual))));

        // The generic methods the class's methods call, each with the types it's called with, as methods written out in a
        // compilation of their own; and those they call in turn.
        private static (Compilation, Dictionary<string, Instance>) Instantiate(IReadOnlyList<SyntaxNode> bodies, IEnumerable<IMethodSymbol> wanted, Compilation compilation, CancellationToken ct)
        {
            var found = new Dictionary<string, Instance>(StringComparer.Ordinal);
            var pending = bodies.ToList();
            var asked = wanted.ToList(); // (by the data types' own members)
            while (pending.Count > 0 || asked.Count > 0)
            {
                var added = new List<Instance>();
                foreach (var m in asked) Add(m);
                asked.Clear();
                foreach (var body in pending)
                {
                    ct.ThrowIfCancellationRequested();
                    var model = JsTranslator.ModelIn(compilation, body.SyntaxTree);
                    foreach (var name in body.DescendantNodes().OfType<SimpleNameSyntax>())
                    {
                        if (model.GetSymbolInfo(name, ct).Symbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ReducedExtension, IsGenericMethod: true } m || !IsClientOnly(m.ContainingType)) continue;
                        Add(m);
                    }
                }
                void Add(IMethodSymbol m)
                {
                    m = m.ReducedFrom is null ? m : m.GetConstructedReducedFrom() ?? m;
                    if (ByStatics(m)) return;
                    var key = InstanceKey(m);
                    if (found.Count >= MaxInstances || found.ContainsKey(key) || m.TypeArguments.Any(HasNoName) || m.TypeArguments.Any(t => Depth(t) > 10)) return;
                    if (Written(m) is not { } declaration) return;
                    var made = new Instance
                    {
                        Key = key, Name = m.Name + "__bag" + found.Count, Js = m.Name + "$" + (found.Count + 1), Origin = declaration.SyntaxTree, Definition = m.OriginalDefinition,
                        With = string.Join(", ", m.OriginalDefinition.TypeParameters.Select((p, i) => p.Name + " = " + m.TypeArguments[i].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat))),
                    };
                    made.Tree = JsTranslator.Written(declaration, made.Name, m, JsTranslator.ModelIn(compilation, declaration.SyntaxTree), ct);
                    found[key] = made;
                    added.Add(made);
                }
                if (added.Count == 0) break;
                compilation = compilation.AddSyntaxTrees(added.Select(a => a.Tree));
                pending = added.Select(a => (SyntaxNode)a.Tree.GetRoot(ct)).ToList();
            }
            return (compilation, found);

            // (A partial method's code is in its other part.)
            MethodDeclarationSyntax? Written(IMethodSymbol m) => (m.OriginalDefinition.PartialImplementationPart ?? m.OriginalDefinition).DeclaringSyntaxReferences
                .Select(r => r.GetSyntax(ct)).OfType<MethodDeclarationSyntax>().FirstOrDefault(d => d.Body is not null || d.ExpressionBody is not null);
        }

        // How deep types are in types: a method that calls itself with a List<T> of its T has no last one.
        // (As deep as can be when it's made of hundreds: (T, T) of (T, T) of ... doubles at each level.)
        private static int Depth(ITypeSymbol type)
        {
            var left = 200;
            int Of(ITypeSymbol t) => --left < 0 ? 0 : t is IArrayTypeSymbol a ? 1 + Of(a.ElementType) : t is INamedTypeSymbol n ? Math.Max(n.TypeArguments.Length > 0 ? 1 + n.TypeArguments.Max(Of) : 0, n.ContainingType is { } outer ? Of(outer) : 0) : 0;
            var depth = Of(type);
            return left < 0 ? 100 : depth;
        }

        // An anonymous type, or one that holds one (or a type parameter), can't be written in C#.
        private static bool HasNoName(ITypeSymbol t) => t switch
        {
            IArrayTypeSymbol a => HasNoName(a.ElementType),
            INamedTypeSymbol n => n.IsAnonymousType || n.TypeArguments.Any(HasNoName),
            ITypeParameterSymbol => true,
            _ => false,
        };

        // The method's file with nothing else in it: its usings and namespaces, and the class with this method, its type
        // parameters replaced. Each expression and statement keeps where it came from, for the errors.
        private static SyntaxTree Written(MethodDeclarationSyntax declaration, string name, IMethodSymbol m, SemanticModel model, CancellationToken ct)
        {
            var method = (MethodDeclarationSyntax)new TypeArgumentWriter(m, model, ct).Visit(declaration)!;
            method = method.WithIdentifier(SyntaxFactory.Identifier(name).WithTriviaFrom(method.Identifier)).WithTypeParameterList(null)
                .WithConstraintClauses(default).WithAttributeLists(default).WithExplicitInterfaceSpecifier(null)
                .WithModifiers(SyntaxFactory.TokenList(method.Modifiers.Where(x => !x.IsKind(SyntaxKind.PartialKeyword))));
            method = method.WithParameterList(method.ParameterList.WithParameters(SyntaxFactory.SeparatedList(
                method.ParameterList.Parameters.Select(p => p.WithModifiers(SyntaxFactory.TokenList(p.Modifiers.Where(x => !x.IsKind(SyntaxKind.ThisKeyword))))),
                method.ParameterList.Parameters.GetSeparators())));
            MemberDeclarationSyntax inner = method;
            foreach (var outer in declaration.Ancestors())
                switch (outer)
                {
                    case TypeDeclarationSyntax t:
                        inner = ((TypeDeclarationSyntax)t.WithMembers(SyntaxFactory.SingletonList(inner))).WithAttributeLists(default);
                        break;
                    case BaseNamespaceDeclarationSyntax n:
                        inner = n is FileScopedNamespaceDeclarationSyntax f ? f.WithMembers(SyntaxFactory.SingletonList(inner)) : ((NamespaceDeclarationSyntax)n).WithMembers(SyntaxFactory.SingletonList(inner));
                        break;
                    case CompilationUnitSyntax unit:
                        return CSharpSyntaxTree.Create(unit.WithMembers(SyntaxFactory.SingletonList(inner)).WithAttributeLists(default)
                            .WithUsings(SyntaxFactory.List(unit.Usings.Where(u => !u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)))), (CSharpParseOptions)declaration.SyntaxTree.Options, name + ".cs");
                }
            throw new InvalidOperationException("a method outside a file");
        }

        private sealed class TypeArgumentWriter : CSharpSyntaxRewriter
        {
            private readonly IMethodSymbol _method;
            private readonly SemanticModel _model;
            private readonly CancellationToken _ct;

            public TypeArgumentWriter(IMethodSymbol method, SemanticModel model, CancellationToken ct) => (_method, _model, _ct) = (method, model, ct);

            private ITypeSymbol? Argument(SyntaxNode node) =>
                node is IdentifierNameSyntax && _model.GetSymbolInfo(node, _ct).Symbol is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } p
                && _method.OriginalDefinition.TypeParameters.FirstOrDefault(x => x.Name == p.Name) is { } own ? _method.TypeArguments[own.Ordinal] : null;

            public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node) =>
                Argument(node) is { } t ? SyntaxFactory.ParseTypeName(TypeText(t)).WithTriviaFrom(node) : base.VisitIdentifierName(node);

            private bool NoValue(ExpressionSyntax e) => _model.GetConstantValue(e, _ct) is { HasValue: true, Value: null } || e.IsKind(SyntaxKind.DefaultLiteralExpression);

            // a == b of T's compares references, whatever == the type defines: C# chose it by T.
            public override SyntaxNode? VisitBinaryExpression(BinaryExpressionSyntax node)
            {
                var visited = base.VisitBinaryExpression(node);
                if (visited is not BinaryExpressionSyntax b || !(node.IsKind(SyntaxKind.EqualsExpression) || node.IsKind(SyntaxKind.NotEqualsExpression)) || NoValue(node.Left) || NoValue(node.Right)) return visited;
                if (_model.GetTypeInfo(node.Left, _ct).Type is not ITypeParameterSymbol && _model.GetTypeInfo(node.Right, _ct).Type is not ITypeParameterSymbol) return visited;
                if (_model.GetSymbolInfo(node, _ct).Symbol is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator }) return visited;
                var call = (InvocationExpressionSyntax)SyntaxFactory.ParseExpression("object.ReferenceEquals(a, b)");
                call = call.WithArgumentList(SyntaxFactory.ArgumentList(SyntaxFactory.SeparatedList(new[] { SyntaxFactory.Argument(b.Left.WithoutTrivia()), SyntaxFactory.Argument(b.Right.WithoutTrivia()) })));
                ExpressionSyntax made = node.IsKind(SyntaxKind.EqualsExpression) ? call : SyntaxFactory.PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, call);
                return SyntaxFactory.ParenthesizedExpression(made).WithTriviaFrom(node);
            }

            // T? of a T without 'struct' is T itself for a value type: int, not int?.
            public override SyntaxNode? VisitNullableType(NullableTypeSyntax node)
            {
                if (Argument(node.ElementType) is { } t)
                {
                    var structs = _method.OriginalDefinition.TypeParameters.First(p => p.Name == ((IdentifierNameSyntax)node.ElementType).Identifier.ValueText).HasValueTypeConstraint;
                    if (!structs && t.IsValueType || TypeText(t).EndsWith("?", StringComparison.Ordinal)) return SyntaxFactory.ParseTypeName(TypeText(t)).WithTriviaFrom(node);
                }
                return base.VisitNullableType(node);
            }

            public override SyntaxNode? VisitTypeParameterConstraintClause(TypeParameterConstraintClauseSyntax node) => node; // (dropped: see Written)

            public override SyntaxNode? Visit(SyntaxNode? node)
            {
                var visited = base.Visit(node);
                return node is ExpressionSyntax or StatementSyntax or PatternSyntax or ParameterSyntax && visited is not null
                    ? visited.WithAdditionalAnnotations(new SyntaxAnnotation(OriginKind, node.SpanStart.ToString(CultureInfo.InvariantCulture) + "," + node.Span.Length.ToString(CultureInfo.InvariantCulture)))
                    : visited;
            }
        }

        // The method an override overrides, first of all.
        private static IMethodSymbol First(IMethodSymbol m)
        {
            while (m.OverriddenMethod is { } up) m = up;
            return m;
        }

        private Instance? InstanceOf(SyntaxTree tree) => _instances.Count == 0 ? null : _instances.Values.FirstOrDefault(i => i.Tree == tree);

        // Where the code of an instance was written.
        private static LocationInfo? Origin(SyntaxNode node, Instance instance)
        {
            var at = node.AncestorsAndSelf().SelectMany(n => n.GetAnnotations(OriginKind)).Select(a => a.Data).FirstOrDefault() is { } data
                ? data.Split(',') : null;
            var span = at is null ? instance.Definition.DeclaringSyntaxReferences[0].Span
                : new Microsoft.CodeAnalysis.Text.TextSpan(int.Parse(at[0], CultureInfo.InvariantCulture), int.Parse(at[1], CultureInfo.InvariantCulture));
            return new LocationInfo(instance.Origin.FilePath, span, instance.Origin.GetLineSpan(span).Span);
        }

        // The instances' own methods, after the class's. One C# itself refuses with these types (x == null of an int), or
        // where an overload of yours would be chosen by the type (C# chose it by T), is an error.
        private void Instances(StringBuilder body)
        {
            foreach (var i in _instances.Values)
            {
                var declaration = i.Tree.GetRoot(_ct).DescendantNodes().OfType<MethodDeclarationSyntax>().First();
                Use(i.Tree);
                if (_model.GetDiagnostics(declaration.Span, _ct).FirstOrDefault(d => d.DefaultSeverity == DiagnosticSeverity.Error) is { } wrong)
                {
                    Error(i.Tree.GetRoot(_ct).FindNode(wrong.Location.SourceSpan), "with these types it isn't C#: " + wrong.GetMessage(CultureInfo.InvariantCulture));
                    continue;
                }
                var original = i.Origin.GetRoot(_ct);
                var originalModel = ModelIn(_compilation, i.Origin);
                foreach (var call in declaration.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if (call.GetAnnotations(OriginKind).Select(a => a.Data).FirstOrDefault()?.Split(',') is not { Length: 2 } at) continue;
                    var written = original.FindNode(new Microsoft.CodeAnalysis.Text.TextSpan(int.Parse(at[0], CultureInfo.InvariantCulture), int.Parse(at[1], CultureInfo.InvariantCulture)), getInnermostNodeForTie: false)
                        .DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault();
                    if (written is null || _model.GetSymbolInfo(call, _ct).Symbol is not IMethodSymbol now || originalModel.GetSymbolInfo(written, _ct).Symbol is not IMethodSymbol then) continue;
                    if (!then.IsStatic && then.ContainingType.TypeKind == TypeKind.Class && IsAppCode(then.ContainingType) && !SymbolEqualityComparer.Default.Equals(First(now).OriginalDefinition, First(then).OriginalDefinition))
                        Error(call, $"C# calls '{then.ContainingType.Name}.{then.Name}', chosen for the type parameter, and '{now.ContainingType.Name}' hides it with its own; give them different names");
                    if (IsClientOnly(then.ContainingType) && !SymbolEqualityComparer.Default.Equals((now.ReducedFrom ?? now).OriginalDefinition, (then.ReducedFrom ?? then).OriginalDefinition))
                        Error(call, "C# calls the overload chosen for a type parameter, not for the type it stands for; give the overloads different names");
                }
                if (_model.GetDeclaredSymbol(declaration, _ct) is { } m) Method(m, body, i.Js);
            }
        }
    }
}
