using System.Collections.Generic;
using System.Linq;
using System.Text;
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
            Closing(key.ContainingType, null, () => { Quietly(() => FieldCode(f, init) ?? "", why => { failed = true; if (why is not null) _whyNot[key] = why; }); return true; });
            _model = saved;
            return _untranslated[key] = failed;
        }

        private readonly Dictionary<ISymbol, string> _whyNot = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<ISymbol, bool> _untranslated = new(SymbolEqualityComparer.Default);

        // obj.field, or field in the type's own code (self: the object).
        private string Field(IFieldSymbol f, string? self, bool write, SyntaxNode node)
        {
            if (self is null) return Error(node, $"'{f.Name}' has no receiver");
            if (Unrecorded(f.ContainingType)) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' is a field of a type compiled in '{f.ContainingAssembly.Name}', whose project doesn't record its data types");
            if (!write && Untranslated(f)) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' has an initializer that can't run in the browser" + (_whyNot.TryGetValue(AsClosed(f), out var why) ? ": " + why : ""));
            var access = Substitute("{this}" + SlotAccess(f), self, new List<string>(), node);
            // (An object made where the field isn't seen, a default struct of another project's, doesn't have it.)
            return _recording && !write && f.Type.IsValueType && !IsNullable(f.Type) ? "(" + access + " ?? " + Default(f.Type, null) + ")" : access;
        }

        // A static readonly field, or a table: made when it's first read, one for the page ($B.$s), as .NET's is one for the app.
        private string StaticField(IFieldSymbol f, SyntaxNode node)
        {
            if (!f.IsReadOnly) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' is a field that can be set, state the browser and .NET wouldn't share; make it readonly or a constant");
            if (Source(f).Length == 0 || !CanOwn) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' is compiled in another project, which doesn't record its static fields; give it to the browser through a [ClientOnly] method there");
            if (FieldInitializer(f) is null) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' gets its value in a static constructor, which isn't translated; give it an initializer");
            if (f.ContainingType.IsGenericType) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' is a generic type's, one for each type it's used with; put it in another class");
            return StaticValue(f, node);
        }

        // The static state of a type this script reads: the fields (and static T X { get; } = ...) it names, and those made by the
        // type's own code, which may read or fill the others.
        private sealed class Statics
        {
            public INamedTypeSymbol Type = null!;
            public string Name = "";
            public readonly Dictionary<ISymbol, string?> Values = new(SymbolEqualityComparer.Default); // (null: not translated yet)
        }

        private readonly Dictionary<ISymbol, Statics> _statics = new(SymbolEqualityComparer.Default);

        // $C.$m3().Red: .NET makes a type's static fields in the order they're written, all when one is first used, and so does $static,
        // once for the page.
        private string StaticValue(ISymbol s, SyntaxNode node)
        {
            var type = s.ContainingType;
            if (type.StaticConstructors.Any(c => !c.IsImplicitlyDeclared)) return Error(node, $"'{type.Name}' has a static constructor, which isn't translated; give its static fields initializers");
            _callsOwn = true;
            if (!_statics.TryGetValue(type, out var state))
            {
                _statics[type] = state = new Statics { Type = type, Name = "$m" + _own.Count };
                _own["statics of " + type.ToDisplayString()] = state.Name;
                foreach (var x in type.GetMembers().Where(IsStaticValue))
                    if (MadeByItself(type, StaticInitializer(x)!.Value)) state.Values[x] = null;
            }
            if (!state.Values.ContainsKey(s)) state.Values[s] = null;
            return "$C." + state.Name + "()." + Name(s.Name);
        }

        private EqualsValueClauseSyntax? StaticInitializer(ISymbol s) => s switch
        {
            IFieldSymbol { IsConst: false, IsReadOnly: true, AssociatedSymbol: null } f => FieldInitializer(f),
            IPropertySymbol { SetMethod: null, IsIndexer: false } p when !RunsCode(p, _ct) => Initializer(p),
            _ => null,
        };

        private bool IsStaticValue(ISymbol s) => s.IsStatic && StaticInitializer(s) is not null;

        // Whether an initializer runs code of the type itself (Red = new("red"), in Color), or of one deriving from it or nested in it.
        private bool MadeByItself(INamedTypeSymbol type, ExpressionSyntax value)
        {
            return value.DescendantNodesAndSelf(n => n is not AnonymousFunctionExpressionSyntax).OfType<ExpressionSyntax>().Any(e =>
                e is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or IdentifierNameSyntax && Model(e.SyntaxTree).GetSymbolInfo(e, _ct).Symbol is { } called
                && called is IMethodSymbol or IPropertySymbol { IsStatic: true } && !IsStaticValue(called) && (Within(called.ContainingType) || Bases(called.ContainingType).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, type.OriginalDefinition))));

            bool Within(INamedTypeSymbol? t) => t is not null && (SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, type.OriginalDefinition) || Within(t.ContainingType));
        }

        // Translates the values asked for since it last did; whether there were any.
        private bool TranslateStatics()
        {
            var any = false;
            foreach (var state in _statics.Values.ToList())
                foreach (var s in state.Values.Where(v => v.Value is null).Select(v => v.Key).ToList())
                {
                    any = true;
                    var init = StaticInitializer(s)!;
                    var type = s is IFieldSymbol f ? f.Type : ((IPropertySymbol)s).Type;
                    state.Values[s] = Apart(null, () =>
                    {
                        Use(init.SyntaxTree);
                        return init.Value.IsKind(SyntaxKind.DefaultLiteralExpression) || init.Value is DefaultExpressionSyntax ? Default(type, null) : Value(init.Value);
                    });
                }
            return any;
        }

        private void WriteStatics(StringBuilder sb)
        {
            foreach (var state in _statics.Values)
            {
                var order = state.Type.GetMembers().Where(IsStaticValue).ToList();
                var slot = "$s" + state.Name.Substring(2);
                sb.Append("  ").Append(state.Name).Append(": () => $C.").Append(slot).Append(" ?? $static(").Append(Str(state.Type.ToDisplayString())).Append(", ")
                    .Append(Str(state.Type.ContainingType is null ? state.Type.ToDisplayString() : state.Type.Name)).Append(", $C, ").Append(Str(slot)).Append(", () => [")
                    .Append(string.Join(", ", state.Values.OrderBy(v => order.IndexOf(v.Key)).Select(v =>
                        "[" + Str(Name(v.Key.Name)) + ", " + Default(v.Key is IFieldSymbol f ? f.Type : ((IPropertySymbol)v.Key).Type, null) + ", () => " + Wrap(v.Value!) + "]")))
                    .Append("]),\n");
            }
        }
    }
}
