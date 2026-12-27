using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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

        private static string SlotAccess(ISymbol s) => "[Symbol.for(" + Str(MetadataName(s is IFieldSymbol or IEventSymbol or IPropertySymbol ? s.ContainingType : s.ContainingSymbol.ContainingType) + "." + (s is IFieldSymbol or IEventSymbol ? "" : s is IPropertySymbol ? "=" : "(") + s.Name) + ")]";

        // A property whose accessors use C# 14's 'field', a value of its own. (Its kind, to a compiler that has it.)
        private bool UsesField(IPropertySymbol p) => CanOwn && Source(p).Length > 0 && Declarations(p, _ct).Any(d => d.DescendantNodes().Any(n => n.RawKind == FieldExpression));
        private const int FieldExpression = 8757;

        // An auto-property that a class overriding it reads or writes as base.P: .NET keeps its value apart from the override's.
        private readonly Dictionary<IPropertySymbol, bool> _apart = new(SymbolEqualityComparer.Default);
        private bool KeptApart(IPropertySymbol p)
        {
            if (!CanOwn || p.IsStatic || p.IsAbstract || p.IsIndexer || !Dispatched(p) || Source(p).Length == 0 || !IsAuto(p)) return false;
            p = p.OriginalDefinition;
            if (_apart.TryGetValue(p, out var known)) return known;
            return _apart[p] = Below(p.ContainingType, d => d.GetMembers(p.Name).OfType<IPropertySymbol>().Any(x => x.IsOverride)
                && Source(d).Select(r => r.GetSyntax(_ct)).SelectMany(s => s.DescendantNodes()).OfType<MemberAccessExpressionSyntax>()
                    .Any(a => a.Expression is BaseExpressionSyntax && a.Name.Identifier.ValueText == p.Name && SymbolEqualityComparer.Default.Equals(Model(a.SyntaxTree).GetSymbolInfo(a, _ct).Symbol?.OriginalDefinition, p)));
        }

        private Slot SlotOf(ISymbol s) => new() { Symbol = s, Type = s is IFieldSymbol f ? f.Type : s is IEventSymbol e ? e.Type : s is IPropertySymbol p ? p.Type : ((IParameterSymbol)s).Type, Access = SlotAccess(s), Name = s is IFieldSymbol ? s.Name : null };

        // The type's own, in the order written; those of its bases too, first.
        private IEnumerable<Slot> OwnSlots(INamedTypeSymbol type) =>
            Captured(type).Concat(type.GetMembers().Where(m => IsOwnField(m) && !UnusedField((IFieldSymbol)m) || m is IEventSymbol { IsStatic: false } e && IsFieldLike(e) || m is IPropertySymbol { IsStatic: false } p && (UsesField(p) || KeptApart(p)))).Select(SlotOf);

        // public event Action? Changed; : one that keeps its handlers, not one with add and remove of its own.
        private bool IsFieldLike(IEventSymbol e) => CanOwn && !e.IsAbstract && Source(e).Any(r => r.GetSyntax(_ct) is VariableDeclaratorSyntax);

        // The place an event keeps its handlers in, of this object (or its class, for a static one).
        private string EventPlace(IEventSymbol e, string? self, SyntaxNode node) =>
            !IsFieldLike(e) ? Error(node, $"'{e.ContainingType.Name}.{e.Name}' keeps no handlers of its own here")
            : e.IsStatic ? StaticValue(e, node) : self is null ? Error(node, $"'{e.Name}' has no receiver") : Substitute("{this}" + SlotAccess(e), self, new List<string>(), node);

        // button.Clicked += handler, or -=.
        private string EventAssignment(AssignmentExpressionSyntax a, IEventSymbol e)
        {
            if (!IsAppCode(e.ContainingType) || Source(e).Length == 0 || !CanOwn) return Error(a, $"'{e.ContainingType.Name}.{e.Name}' " + (IsAppCode(e.ContainingType) ? Elsewhere : "is .NET's event, which the browser doesn't have (for an element's: Element.AddEventListener)"));
            var add = a.IsKind(SyntaxKind.AddAssignmentExpression);
            var how = add ? "$both" : "$less";
            var left = UnwrapParens(a.Left);
            var self = e.IsStatic ? null : left is MemberBindingExpressionSyntax ? _binding : left is MemberAccessExpressionSyntax { Expression: var of } ? of is BaseExpressionSyntax ? _self : Wrap(Expr(of)) : _self;
            if (!e.IsStatic && self is null) return Error(a, $"'{e.Name}' has no receiver");
            var handler = Value(a.Right);
            string Put(IEventSymbol own, string o, string h) => own.IsStatic ? EventPlace(own, null, a) + " = " + how + "(" + EventPlace(own, null, a) + ", " + h + ")"
                : IsFieldLike(own) ? o + SlotAccess(own) + " = " + how + "(" + o + SlotAccess(own) + ", " + h + ")"
                : (add ? own.AddMethod : own.RemoveMethod) is { } accessor && OwnMethod(accessor, a) is { } call ? call + "(" + o + ", " + h + ")" : "undefined";
            if (e.ContainingType.TypeKind == TypeKind.Interface)
            {
                var types = Tagged(e.ContainingType).Where(t => !t.IsAbstract).ToList();
                NoteKinds(e.ContainingType, types);
                if (types.Count == 0 && ForOthers(e.ContainingType)) return "$virtual({ }, $self(" + self + "), " + handler + ")";
                if (types.Count == 0) return Error(a, $"no type here implements '{e.ContainingType.Name}'");
                var puts = new List<string>();
                foreach (var t in types)
                    if (Implementation(t, e) is not IEventSymbol own || own.IsVirtual || own.IsAbstract || own.IsOverride) return Error(a, $"'{t.Name}.{e.Name}' is virtual, or code that can't be translated");
                    else puts.Add(Str(Tag(t)) + ": ($o, $h) => { " + Put(own, "$o", "$h") + "; }");
                return "$virtual({ " + string.Join(", ", puts) + " }, $self(" + self + "), " + handler + ")";
            }
            // A virtual event: the accessors of the object's own type. (base.E += h: the base's.)
            if ((e.IsVirtual || e.IsAbstract || e.IsOverride) && !(left is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax }))
            {
                IEventSymbol? On(INamedTypeSymbol t) => Bases(t).SelectMany(b => b.GetMembers(e.Name)).OfType<IEventSymbol>().FirstOrDefault(x =>
                {
                    for (var o = x; o is not null; o = o.OverriddenEvent) if (SymbolEqualityComparer.Default.Equals(o.OriginalDefinition, e.OriginalDefinition)) return true;
                    return false;
                });
                NoteKinds(e.ContainingType, Tagged(e.ContainingType), "add_" + e.Name);
                if (Below(e.ContainingType, d => d.GetMembers(e.Name).OfType<IEventSymbol>().Any(x => x.IsOverride)))
                {
                    var ways = new List<string>();
                    foreach (var t in Tagged(e.ContainingType).Where(t => !t.IsAbstract))
                        if (On(t) is { IsAbstract: false } own) ways.Add(Str(Tag(t)) + ": ($o, $h) => { " + Put(own, "$o", "$h") + "; }");
                    return ways.Count == 0 ? Error(a, $"no type here has '{e.ContainingType.Name}.{e.Name}'") : "$virtual({ " + string.Join(", ", ways) + " }, $self(" + self + "), " + handler + ")";
                }
                if (e.IsAbstract) return Error(a, $"no type here has '{e.ContainingType.Name}.{e.Name}'");
            }
            if (e.IsStatic) return IsFieldLike(e) ? Put(e, "", handler) : (add ? e.AddMethod : e.RemoveMethod) is { } put && OwnMethod(put, a) is { } made ? made + "(" + handler + ")" : "undefined";
            return "(($o, $h) => { " + Put(e, "$o", "$h") + "; })($self(" + self + "), " + handler + ")";
        }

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

        // default, or default(T) for a member of that type; not int? A = default(int), which is 0.
        private bool IsDefault(ExpressionSyntax value, ITypeSymbol type) => value is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression, Operand: var sure } ? IsDefault(sure, type) // (default!)
            : value.IsKind(SyntaxKind.DefaultLiteralExpression)
            || value is DefaultExpressionSyntax && _model.GetTypeInfo(value, _ct).Type is { } of && SymbolEqualityComparer.Default.Equals(of, type);

        private string? FieldCode(IFieldSymbol f, EqualsValueClauseSyntax init) =>
            IsDefault(init.Value, f.Type)
                ? Underlying(f.Type) is ITypeParameterSymbol ? null : Default(f.Type, null) : Value(init.Value);

        // Whether a member whose initializer can't be translated can't be left out here: in what's recorded for other projects, whose
        // code doesn't see why it's missing, one they can read; and one of a type whose T isn't known yet (new T[3]), which is known where
        // it's used. (Then they translate the type's own code: see ClientSources.)
        private bool Needed(INamedTypeSymbol type, ISymbol member) => Open(type) || _record && member.DeclaredAccessibility != Accessibility.Private;

        private bool Untranslated(IFieldSymbol f)
        {
            if (FieldInitializer(f) is not { } init) return false;
            var key = AsClosed(f);
            if (_untranslated.TryGetValue(key, out var known)) return known;
            _untranslated[key] = false; // (a type whose field makes another of it)
            if (Depth(key.ContainingType) > 10 && _trying.Contains(f.OriginalDefinition)) return _untranslated[key] = true; // (C<T>'s field makes a C<C<T>>)
            var first = _trying.Add(f.OriginalDefinition);
            var saved = _model;
            Use(init.SyntaxTree);
            var failed = false;
            Closing(key.ContainingType, null, () => { Trial("field " + key.ToDisplayString(), () => FieldCode(f, init) ?? "", why => { failed = true; if (why is not null) _whyNot[key] = why; }); return true; });
            _model = saved;
            if (first) _trying.Remove(f.OriginalDefinition);
            return _untranslated[key] = failed;
        }

        private bool _record; // what's translated is recorded for other projects (_recording: and is of the object itself, not one it makes)
        private readonly Dictionary<ISymbol, string> _whyNot = new(SymbolEqualityComparer.Default);
        private readonly HashSet<ISymbol> _trying = new(SymbolEqualityComparer.Default); // the fields Untranslated is finding out about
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
            if (Source(f).Length == 0 || !CanOwn) return Error(node, $"'{f.ContainingType.Name}.{f.Name}' {NotRecordedThere}");
            return StaticValue(f, node);
        }

        // The static state of a type this script reads: the fields (and static T X { get; } = ...) it names, and those made by the
        // type's own code, which may read or fill the others.
        private sealed class Statics
        {
            public INamedTypeSymbol Type = null!;
            public string Name = "";
            public string? Constructor;
            public readonly Dictionary<ISymbol, string?> Values = new(SymbolEqualityComparer.Default); // (null: not translated yet)
        }

        private readonly Dictionary<ISymbol, Statics> _statics = new(SymbolEqualityComparer.Default);

        // $C.$m3().Red: .NET makes a type's static fields in the order they're written, all when one is first used, and so does $static,
        // once for the page.
        // (static int IC<B>.Id { get; }: its name has the interface's.)
        private static string StaticName(ISymbol s) => s.Name.IndexOf('.') < 0 ? Name(s.Name) : "$x_" + Regex.Replace(s.Name, @"[^\w]", "_");

        private string StaticValue(ISymbol s, SyntaxNode node)
        {
            var type = s.ContainingType;
            type = (INamedTypeSymbol)Closed(type);
            if (Source(type).Select(r => ClientSources.Clash(_compilation, r.SyntaxTree, _ct)).FirstOrDefault(x => x is not null) is { } clash) return Error(node, $"'{type.Name}.{s.Name}' can't be translated: {clash}");
            if (StaticConstructor(type) is { } made && Reaches(made, type) is { } what) return Error(node, $"'{type.Name}' has a static constructor that uses {what}, which .NET runs when the type is first used in any way; do that in a method");
            s = type.GetMembers(s.Name).FirstOrDefault(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, s.OriginalDefinition)) ?? s; // (List<int>'s, of a List<T>)
            NoteStatic(s.OriginalDefinition, node);
            _callsOwn = true;
            if (!_statics.TryGetValue(type, out var state))
            {
                _statics[type] = state = new Statics { Type = type, Name = "$m" + _own.Count };
                _own["statics of " + type.ToDisplayString()] = state.Name;
                foreach (var x in type.GetMembers().Where(IsStaticValue))
                    if (StaticConstructor(type) is not null || StaticInitializer(x) is { } init && MadeByItself(type, init.Value)) state.Values[x] = null;
            }
            if (!state.Values.ContainsKey(s)) state.Values[s] = null;
            return "$C." + state.Name + "()." + StaticName(s);
        }

        private readonly Dictionary<ISymbol, (SyntaxNode Node, SyntaxNode? Asked)?> _staticReads = new(SymbolEqualityComparer.Default); // (null: something here sets it)

        private void NoteStatic(ISymbol s, SyntaxNode node)
        {
            if (s is not (IFieldSymbol { IsReadOnly: false } or IPropertySymbol { SetMethod: not null })) return;
            if (Sets(node)) _staticReads[s] = null;
            else if (!_staticReads.ContainsKey(s)) _staticReads[s] = (node, _asked);
        }

        // Whether a name is what an assignment, ++ or a ref argument writes.
        private static bool Sets(SyntaxNode node, SemanticModel? model = null)
        {
            while (node.Parent is MemberAccessExpressionSyntax ma && ma.Name == node || node.Parent is ParenthesizedExpressionSyntax or TupleExpressionSyntax || node.Parent is ArgumentSyntax { Parent: TupleExpressionSyntax }) node = node.Parent!;
            // (S.X = 1 and S.Up() change the struct a static holds.)
            if (node is not IdentifierNameSyntax { Parent: null } && node.Parent is MemberAccessExpressionSyntax on && on.Expression == node && model?.GetTypeInfo(node).Type is { IsValueType: true, SpecialType: SpecialType.None, TypeKind: TypeKind.Struct } held && !held.IsReadOnly)
                return Sets(on, model) || on.Parent is InvocationExpressionSyntax && model.GetSymbolInfo(on).Symbol is IMethodSymbol { IsReadOnly: false, IsStatic: false } called && IsAppCode(called.ContainingType);
            return node.Parent is AssignmentExpressionSyntax a && a.Left == node || node.Parent is ArgumentSyntax { RefKindKeyword.RawKind: not 0 } arg && !arg.RefKindKeyword.IsKind(SyntaxKind.InKeyword)
                || node.Parent?.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression or SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression;
        }

        // A static that code here reads and only .NET code sets (Config.Url, set in Program.cs): the page has its own, which would keep
        // its first value without a word. Refused, when it can be set outside its type or code there that isn't translated sets it.
        private void UnsetStatics()
        {
            // (What every [ClientOnly] class can run: its code, and that of the static classes and data types it names, and they name.)
            var own = new Lazy<List<SyntaxNode>>(() => InBrowser());
            foreach (var (s, read) in _staticReads.Select(x => (x.Key, x.Value)).ToList())
            {
                if (read is not { } at) continue;
                bool Set(IEnumerable<SyntaxNode> where) => where.SelectMany(n => n.DescendantNodes().OfType<IdentifierNameSyntax>())
                    .Any(n => n.Identifier.ValueText == s.Name && Sets(n, Model(n.SyntaxTree)) && n.FirstAncestorOrSelf<ConstructorDeclarationSyntax>()?.Modifiers.Any(SyntaxKind.StaticKeyword) != true
                              && SymbolEqualityComparer.Default.Equals(Model(n.SyntaxTree).GetSymbolInfo(n, _ct).Symbol?.OriginalDefinition, s));
                var setter = s is IPropertySymbol p ? p.SetMethod!.DeclaredAccessibility : s.DeclaredAccessibility;
                if (setter == Accessibility.Private && !Set(Source(s.ContainingType).Select(r => r.GetSyntax(_ct))) || Set(own.Value)) continue;
                _asked = at.Asked;
                Error(at.Node, $"nothing in the browser sets '{s.ContainingType.Name}.{s.Name}', and what .NET code sets it to isn't there: the page has a copy of its own; pass the value as a parameter, or, when only its initializer sets it, make it readonly or private");
            }
            _asked = null;
        }

        private List<SyntaxNode> InBrowser() => OfAll(Reached, _ => Reachable());

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, List<SyntaxNode>> Reached = new();

        private List<SyntaxNode> Reachable(HashSet<string>? all = null)
        {
            var found = new List<SyntaxNode>();
            var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            var next = AllTypes(_compilation.Assembly.GlobalNamespace).Where(IsClientOnly).ToList();
            var known = TypesNamed.Of(_compilation).In;
            seen.UnionWith(next);
            while (next.Count > 0)
            {
                var nodes = next.SelectMany(t => Source(t)).Select(r => r.GetSyntax(_ct)).ToList();
                found.AddRange(nodes);
                next.Clear();
                var unknown = nodes.Where(n => !known.TryGetValue(n, out _)).ToList();
                foreach (var tree in unknown.Select(n => n.SyntaxTree).Distinct()) Model(tree);
                ClientInput.Each(unknown.Count, i => known.GetValue(unknown[i], Named), _ct);
                foreach (var name in nodes.SelectMany(n => known.GetValue(n, Named)))
                {
                    all?.Add(name);
                    if (_compilation.Assembly.GetTypeByMetadataName(name) is { } of && Source(of).Length > 0 && seen.Add(of)) next.Add(of);
                }
            }
            return found;

            string[] Named(SyntaxNode node)
            {
                var model = Model(node.SyntaxTree);
                var types = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                foreach (var name in OurNames(_compilation, node.DescendantNodes(), theirs: true))
                    if (model.GetSymbolInfo(name, _ct).Symbol is { } s && ((s as INamedTypeSymbol ?? s.ContainingType)?.OriginalDefinition) is { } of && IsAppCode(of)) types.Add(of);
                return types.Cast<INamedTypeSymbol>().Select(MetadataName).Distinct().ToArray();
            }
        }

        private EqualsValueClauseSyntax? StaticInitializer(ISymbol s) => s switch
        {
            IFieldSymbol f => FieldInitializer(f),
            IPropertySymbol p => Initializer(p),
            IEventSymbol e => Source(e).Select(r => r.GetSyntax(_ct)).OfType<VariableDeclaratorSyntax>().FirstOrDefault()?.Initializer,
            _ => null,
        };

        // What a type keeps: a field, an auto-property, an event.
        private bool IsStaticValue(ISymbol s) => s.IsStatic && !s.IsImplicitlyDeclared && s switch
        {
            IFieldSymbol { IsConst: false, AssociatedSymbol: null } f => true,
            IPropertySymbol { IsIndexer: false } p => Source(p).Length > 0 && !RunsCode(p, _ct),
            IEventSymbol e => IsFieldLike(e),
            _ => false,
        };

        private ConstructorDeclarationSyntax? StaticConstructor(INamedTypeSymbol type) =>
            type.StaticConstructors.Where(c => !c.IsImplicitlyDeclared).SelectMany(c => Source(c)).Select(r => r.GetSyntax(_ct)).OfType<ConstructorDeclarationSyntax>().FirstOrDefault();

        // Something outside the type that a static constructor reads or changes, which would tell when it runs: here when a static
        // field is first used, in .NET also when an object is made or a method called. Null when there's nothing.
        private string? Reaches(ConstructorDeclarationSyntax made, INamedTypeSymbol type)
        {
            foreach (var id in made.DescendantNodes().OfType<SimpleNameSyntax>())
                if (Model(id.SyntaxTree).GetSymbolInfo(id, _ct).Symbol is { IsStatic: true } s and not INamedTypeSymbol && s.ContainingType is { } of && !SymbolEqualityComparer.Default.Equals(of.OriginalDefinition, type.OriginalDefinition)
                    && (IsAppCode(of) && s is not IFieldSymbol { IsConst: true } && of.TypeKind != TypeKind.Enum || IsBrowserType(of) || of.Name == "Console")) return $"'{of.Name}.{s.Name}'";
            return null;
        }

        private readonly Dictionary<ISymbol, string?> _changes = new(SymbolEqualityComparer.Default);

        internal const string StaticConstructorKey = "static";

        // Why a type whose static constructor changes something outside it (Registry.Add(...), Config.Mode = ...) can't be used: .NET runs it
        // when an object is first made or a static member first used, and the script only where a static field is read. Null when it changes nothing.
        private string? Unrun(INamedTypeSymbol type)
        {
            type = type.OriginalDefinition;
            if (Source(type).Length == 0) return RecordedScript(type, StaticConstructorKey) is { } recorded ? $"'{type.Name}' {recorded.Substring(1)}" : null;
            if (!_changes.TryGetValue(type, out var why)) _changes[type] = why = StaticConstructor(type) is { } made && Changes(made, type) is { } what ? "has a static constructor that changes " + what + ", which .NET runs when the type is first used in any way; do that in a method" : null;
            return why is null ? null : $"'{type.Name}' {why}";
        }

        /// <summary>The same, for the type's project to record; null when there's nothing to say.</summary>
        public static string? RecordedStaticConstructor(INamedTypeSymbol type, Compilation compilation, System.Threading.CancellationToken ct) =>
            new JsTranslator(compilation, ct).Unrun(type) is { } why ? "!" + why.Substring(type.Name.Length + 3) : null;

        // What of the app's a static constructor changes, itself or by the type's own methods: a static it sets, a method it calls for what it
        // does, a collection it adds to.
        private string? Changes(ConstructorDeclarationSyntax made, INamedTypeSymbol type)
        {
            var seen = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            string? In(SyntaxNode code)
            {
                var model = Model(code.SyntaxTree);
                foreach (var id in code.DescendantNodes(n => n is not AnonymousFunctionExpressionSyntax).OfType<SimpleNameSyntax>())
                {
                    if (model.GetSymbolInfo(id, _ct).Symbol is not (IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol) || model.GetSymbolInfo(id, _ct).Symbol is not { ContainingType: { } of } s) continue;
                    ExpressionSyntax whole = id.Parent is MemberAccessExpressionSyntax named && named.Name == id ? named : id;
                    var called = whole.Parent as InvocationExpressionSyntax;
                    if (SymbolEqualityComparer.Default.Equals(of.OriginalDefinition, type))
                    {
                        if (s is IMethodSymbol ? called is not null : s is IPropertySymbol && !IsStaticValue(s))
                            if (seen.Add(s.OriginalDefinition) && Source(s.OriginalDefinition).Select(r => In(r.GetSyntax(_ct))).FirstOrDefault(x => x is not null) is { } inner) return inner;
                        continue;
                    }
                    if (!s.IsStatic || s is IFieldSymbol { IsConst: true } || !(IsAppCode(of) || IsBrowserType(of) || of.Name == "Console")) continue;
                    var what = $"'{of.Name}.{s.Name}'";
                    // (One whose result is used is taken as only making it.)
                    if (s is IMethodSymbol) { if (called is not null && ForItself(called)) return what; continue; }
                    // Registry.All.Add(x), Registry.Map["a"] = x, Config.Mode = x
                    while (true)
                    {
                        if (Sets(whole, model)) return what;
                        if (whole.Parent is MemberAccessExpressionSyntax on && on.Expression == whole)
                        {
                            if (on.Parent is InvocationExpressionSyntax does)
                            {
                                if (model.GetSymbolInfo(on, _ct).Symbol is IMethodSymbol { IsStatic: false, ReducedFrom: null } m && (IsAppCode(m.ContainingType) ? ForItself(does) : Changing.IsMatch(m.Name))) return what;
                                break;
                            }
                            whole = on;
                        }
                        else if (whole.Parent is ElementAccessExpressionSyntax at && at.Expression == whole) whole = at;
                        else if (whole.Parent is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression }) whole = (ExpressionSyntax)whole.Parent;
                        else break;
                    }
                }
                return null;
            }
            bool ForItself(ExpressionSyntax call) => call.Parent is ExpressionStatementSyntax or ArrowExpressionClauseSyntax { Parent: ConstructorDeclarationSyntax };
            return In(made) ?? type.GetMembers().Where(IsStaticValue).Select(StaticInitializer).Select(i => i is null ? null : In(i.Value)).FirstOrDefault(x => x is not null);
        }

        // The methods of .NET's collections that change them.
        private static readonly Regex Changing = new("^(Try)?(Add|Remove|Clear|Insert|Push|Pop|Enqueue|Dequeue|Set|Sort|Reverse|Append|UnionWith|ExceptWith|IntersectWith|SymmetricExceptWith|Write)", RegexOptions.CultureInvariant);

        private static ITypeSymbol ValueType(ISymbol s) => s switch { IFieldSymbol f => f.Type, IPropertySymbol p => p.Type, _ => ((IEventSymbol)s).Type };

        // Whether an initializer runs code of the type itself (Red = new("red"), in Color), or of one deriving from it or nested in it.
        private bool MadeByItself(INamedTypeSymbol type, ExpressionSyntax value)
        {
            return value.DescendantNodesAndSelf(n => n is not AnonymousFunctionExpressionSyntax).OfType<ExpressionSyntax>().Any(e =>
                e is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or IdentifierNameSyntax && Model(e.SyntaxTree).GetSymbolInfo(e, _ct).Symbol is { } called
                && called is IMethodSymbol or IPropertySymbol { IsStatic: true } && !IsStaticValue(called) && (Within(called.ContainingType) || Bases(called.ContainingType).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, type.OriginalDefinition))));

            bool Within(INamedTypeSymbol? t) => t is not null && (SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, type.OriginalDefinition) || Within(t.ContainingType));
        }

        // The static values, and the types with a static constructor, asked for and not translated yet.
        private HashSet<ISymbol> PendingStatics() => new(_statics.Values.SelectMany(s => s.Values.Where(v => v.Value is null).Select(v => v.Key).Concat(s.Constructor is null ? new ISymbol[] { s.Type } : Array.Empty<ISymbol>())), SymbolEqualityComparer.Default);

        // Translates the values asked for since it last did, but for some; whether there were any.
        private bool TranslateStatics(HashSet<ISymbol>? but = null)
        {
            var any = false;
            foreach (var state in _statics.Values.ToList())
                foreach (var s in state.Values.Where(v => v.Value is null && but?.Contains(v.Key) != true).Select(v => v.Key).ToList())
                {
                    any = true;
                    var init = StaticInitializer(s);
                    var type = ValueType(s);
                    state.Values[s] = Closing(state.Type, null, () => Apart(null, () =>
                    {
                        if (init is null) return Default(type, null);
                        Use(init.SyntaxTree);
                        return IsDefault(init.Value, type) ? Default(type, null) : DataValue(type, init.Value);
                    }));
                }
            foreach (var state in _statics.Values.Where(s => s.Constructor is null && but?.Contains(s.Type) != true && StaticConstructor(s.Type) is not null).ToList())
            {
                any = true;
                var made = StaticConstructor(state.Type)!;
                state.Constructor = Closing(state.Type, null, () => Apart(null, () =>
                {
                    Use(made.SyntaxTree);
                    var w = new Writer(2);
                    if (made.Body is { } body) foreach (var s in body.Statements) Statement(s, w);
                    else w.Line(StatementOf(Expr(made.ExpressionBody!.Expression, statement: true)) + ";");
                    return "() => {\n" + w + "  }";
                }));
            }
            return any;
        }

        // A value that is made without running anything: a number, a text, an empty list or dictionary.
        private static readonly Regex RunsNothing = new(@"^\(?(-?[0-9][0-9.]*n?|""([^""\\]|\\.)*""|true|false|null|\[\]|\$newList\(\[\]\)|new \$Hash\([\w$, ]*\))\)?$", RegexOptions.CultureInvariant);

        private void WriteStatics(StringBuilder sb)
        {
            foreach (var state in _statics.Values)
            {
                var order = state.Type.GetMembers().Where(IsStaticValue).ToList();
                var slot = "$s" + state.Name.Substring(2);
                var plain = state.Constructor is null && state.Values.Values.All(v => v is null || RunsNothing.IsMatch(v));
                sb.Append("  ").Append(state.Name).Append(": () => $C.").Append(slot).Append(plain ? " ?? $statics(" : " ?? $static(").Append(Str(state.Type.ToDisplayString()));
                if (!plain) sb.Append(", ").Append(Str(state.Type.ContainingType is null ? state.Type.ToDisplayString() : state.Type.Name));
                sb.Append(", $C, ").Append(Str(slot)).Append(", () => [")
                    .Append(string.Join(", ", state.Values.OrderBy(v => order.IndexOf(v.Key)).Select(v =>
                        "[" + Str(StaticName(v.Key)) + ", " + Closing(state.Type, null, () => Default(ValueType(v.Key), null)) + (StaticInitializer(v.Key) is null ? "" : ", () => " + Wrap(v.Value!)) + "]")))
                    .Append("]").Append(state.Constructor is null ? "" : ", " + state.Constructor).Append("),\n");
            }
        }
    }
}
