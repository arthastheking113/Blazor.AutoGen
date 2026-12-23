using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    // What an object keeps that isn't in its JSON: the fields of a data type, and the parameters of its primary constructor its
    // members use, which .NET keeps in the object too. Each is a property of the JavaScript object named by a symbol, as a
    // private property is (see ObjectName): copies keep it, JSON.stringify and the browser's libraries don't see it.
    internal sealed partial class JsTranslator
    {
        // One of them. Name: what an object initializer or 'with' calls it (a field's; a parameter has none).
        private sealed class Slot
        {
            public ISymbol Symbol = null!;
            public ITypeSymbol Type = null!;
            public string Access = "";
            public string? Name;
        }

        /// <summary>A field each object of a data type has, not one the compiler makes for a property or an event.</summary>
        private bool IsOwnField(ISymbol? s) => s is IFieldSymbol { IsStatic: false, IsImplicitlyDeclared: false, AssociatedSymbol: null } f && !IsTuple(f.ContainingType)
            && !f.Name.EndsWith(">k__BackingField", System.StringComparison.Ordinal) && f.ContainingType is { } t && IsDto(t) && !t.IsAnonymousType;

        // A property or a field of an object.
        private bool IsMemberValue(ISymbol? s) => s is IPropertySymbol { IsStatic: false } || IsOwnField(s);

        private static string SlotAccess(ISymbol s) => "[Symbol.for(" + Str(MetadataName(s is IFieldSymbol f ? f.ContainingType : s.ContainingSymbol.ContainingType) + "." + (s is IFieldSymbol ? "" : "(") + s.Name) + ")]";

        private Slot SlotOf(ISymbol s) => new() { Symbol = s, Type = s is IFieldSymbol f ? f.Type : ((IParameterSymbol)s).Type, Access = SlotAccess(s), Name = s is IFieldSymbol ? s.Name : null };

        // The type's own, in the order written; those of its bases too, first.
        private IEnumerable<Slot> OwnSlots(INamedTypeSymbol type) =>
            Captured(type).Concat(type.GetMembers().Where(m => IsOwnField(m) && !UnusedField((IFieldSymbol)m))).Select(SlotOf);

        private List<Slot> Slots(INamedTypeSymbol type) =>
            type.IsAnonymousType || !IsDto(type) ? new List<Slot>() : Bases(type).Reverse().SelectMany(OwnSlots).ToList();

        private readonly Dictionary<ISymbol, List<ISymbol>> _captured = new(SymbolEqualityComparer.Default);

        // The parameters of its primary constructor that its members use after it has run.
        private List<ISymbol> Captured(INamedTypeSymbol type)
        {
            if (_captured.TryGetValue(type, out var known)) return known;
            var found = new List<ISymbol>();
            var parts = Source(type).Select(r => r.GetSyntax(_ct)).OfType<TypeDeclarationSyntax>().ToList();
            var primary = type.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length > 0 && c.DeclaringSyntaxReferences.Any(r => r.GetSyntax(_ct) is TypeDeclarationSyntax));
            if (primary is not null)
                foreach (var p in primary.Parameters)
                    // (An initializer reads them while the constructor runs.)
                    if (parts.SelectMany(t => t.Members).Any(m => m is not (BaseTypeDeclarationSyntax or FieldDeclarationSyntax or EventFieldDeclarationSyntax)
                            && m.DescendantNodes(n => n is not EqualsValueClauseSyntax { Parent: PropertyDeclarationSyntax }).OfType<IdentifierNameSyntax>()
                                .Any(id => id.Identifier.ValueText == p.Name && Model(id.SyntaxTree).GetSymbolInfo(id, _ct).Symbol is IParameterSymbol x && SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, p.OriginalDefinition))))
                        found.Add(p);
            return _captured[type] = found;
        }

        // The access of a primary constructor's parameter the object keeps; null for one that's only a parameter.
        private string? CapturedAccess(IParameterSymbol p) =>
            _self is not null && p.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor } ctor && Captured(ctor.ContainingType).Any(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, p.OriginalDefinition))
                ? _self + SlotAccess(p) : null;

        // A private field no code that runs here uses (see Unused).
        private bool UnusedField(IFieldSymbol f)
        {
            if (f.DeclaredAccessibility != Accessibility.Private || Source(f).Length == 0) return false;
            var key = AsClosed(f);
            if (_unused.TryGetValue(key, out var known)) return known;
            var init = FieldInitializer(f);
            return _unused[key] = (init is null || Model(init.SyntaxTree).GetConstantValue(init.Value, _ct).HasValue || Untranslated(f))
                && !UsedByCode(f, new List<SyntaxNode>());
        }

        // Whether a constructor, a property or a method the browser may run names a member of the type.
        private bool UsedByCode(ISymbol s, List<SyntaxNode> own) =>
            Source(s.ContainingType).Select(r => r.GetSyntax(_ct)).SelectMany(t => t.DescendantNodes())
                .Where(n => n is ConstructorDeclarationSyntax or IndexerDeclarationSyntax or FieldDeclarationSyntax or PropertyDeclarationSyntax && !own.Contains(n)
                            || n is BaseMethodDeclarationSyntax method and not ConstructorDeclarationSyntax && MayBeCalled(method))
                .Any(n => n.DescendantNodes().OfType<IdentifierNameSyntax>().Any(id => id.Identifier.ValueText == s.Name));

        private EqualsValueClauseSyntax? FieldInitializer(IFieldSymbol f) =>
            Source(f).Select(r => r.GetSyntax(_ct)).OfType<VariableDeclaratorSyntax>().FirstOrDefault()?.Initializer;

        // A field's initializer; null when it has none, or (Untranslated) one the browser can't run, which reading it reports.
        private string? FieldValue(IFieldSymbol f)
        {
            if (FieldInitializer(f) is not { } init || Untranslated(f)) return null;
            Use(init.SyntaxTree);
            return FieldCode(f, init);
        }

        private string? FieldCode(IFieldSymbol f, EqualsValueClauseSyntax init) =>
            init.Value.IsKind(SyntaxKind.DefaultLiteralExpression) || init.Value is DefaultExpressionSyntax
                ? Underlying(f.Type) is ITypeParameterSymbol ? null : Default(f.Type, null) : Value(init.Value);

        private bool Untranslated(IFieldSymbol f)
        {
            if (FieldInitializer(f) is not { } init) return false;
            var key = AsClosed(f);
            if (_untranslated.TryGetValue(key, out var known)) return known;
            _untranslated[key] = false; // (a type whose field makes another of it)
            var saved = _model;
            Use(init.SyntaxTree);
            var failed = false;
            Closing(key.ContainingType, null, () => { Quietly(() => FieldCode(f, init) ?? "", _ => failed = true); return true; });
            _model = saved;
            return _untranslated[key] = failed;
        }

        private readonly Dictionary<ISymbol, bool> _untranslated = new(SymbolEqualityComparer.Default);

        // obj.field, or field in the type's own code (self: the object).
        private string Field(IFieldSymbol f, string? self, bool write, SyntaxNode node)
        {
            if (self is null) return Error(node, $"'{f.Name}' has no receiver");
            if (Unrecorded(f.ContainingType)) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' is a field of a type compiled in '{f.ContainingAssembly.Name}', whose project doesn't record its data types");
            if (!write && Untranslated(f)) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' has an initializer that can't run in the browser");
            var access = Substitute("{this}" + SlotAccess(f), self, new List<string>(), node);
            // (An object made where the field isn't seen, a default struct of another project's, doesn't have it.)
            return _recording && !write && f.Type.IsValueType && !IsNullable(f.Type) ? "(" + access + " ?? " + Default(f.Type, null) + ")" : access;
        }

        // A static readonly field, or a table: made when it's first read, one for the page ($B.$s), as .NET's is one for the app.
        private string StaticField(IFieldSymbol f, SyntaxNode node)
        {
            if (!f.IsReadOnly) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' is a field that can be set, state the browser and .NET wouldn't share; make it readonly or a constant");
            if (Source(f).Length == 0 || !CanOwn) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' is compiled in another project, which doesn't record its static fields; give it to the browser through a [ClientOnly] method there");
            if (FieldInitializer(f) is not { } init) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' gets its value in a static constructor, which isn't translated; give it an initializer");
            if (f.ContainingType.IsGenericType) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' is a generic type's, one for each type it's used with; put it in another class");
            return StaticValue(f, f.Type, init, node);
        }

        // $once keeps it for the page, and what its initializer throws, as .NET does.
        private string StaticValue(ISymbol s, ITypeSymbol type, EqualsValueClauseSyntax init, SyntaxNode node)
        {
            // .NET sets a type's static fields in the order they're written: one read before that is still its type's zero.
            foreach (var id in init.DescendantNodes(n => n is not AnonymousFunctionExpressionSyntax).OfType<IdentifierNameSyntax>())
                if (Model(id.SyntaxTree).GetSymbolInfo(id, _ct).Symbol is { IsStatic: true } other and (IFieldSymbol { IsConst: false } or IPropertySymbol) && SymbolEqualityComparer.Default.Equals(other.ContainingType, s.ContainingType)
                    && other.DeclaringSyntaxReferences.FirstOrDefault() is { } at && at.SyntaxTree == init.SyntaxTree && at.Span.Start >= init.Parent!.SpanStart && (other is IFieldSymbol || !RunsCode((IPropertySymbol)other, _ct)))
                    return Error(node, $"'{s.ContainingType.Name}.{s.Name}' reads '{other.Name}', which .NET sets after it, and so reads as zero or null; write '{other.Name}' first");
            var name = s.ContainingType.ToDisplayString() + "." + s.Name;
            return OwnName("static " + name, (own, sb) => Apart(null, () =>
            {
                Use(init.SyntaxTree);
                var code = init.Value.IsKind(SyntaxKind.DefaultLiteralExpression) || init.Value is DefaultExpressionSyntax ? Default(type, null) : Value(init.Value);
                sb.Append("  ").Append(own).Append(": () => $once(").Append(Str(name)).Append(", ").Append(Str(s.ContainingType.ContainingType is null ? s.ContainingType.ToDisplayString() : s.ContainingType.Name))
                    .Append(", () => ").Append(Wrap(code)).Append("),\n");
                return true;
            })) + "()";
        }
    }
}
