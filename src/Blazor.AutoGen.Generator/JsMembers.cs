using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    // What a data type does beside holding data: its computed properties, methods and operators, written into the script of the
    // class that uses them as functions of the object ($C.$m0($this, ...)); and which type an object is, for the types of a
    // hierarchy (a tag, $ty, that its creation sets), for type tests, overrides and catches.
    internal sealed partial class JsTranslator
    {
        private ExpressionSyntax? _operand; // what a conversion the app defines converts, being translated
        private readonly Dictionary<string, string> _own = new(StringComparer.Ordinal); // the script's name of each, by key
        private readonly Queue<Action<StringBuilder>> _ownPending = new();

        // The name in $C of a function written once, after the class's methods (write: its body's code, as a member of the object).
        private string OwnName(string key, Action<string, StringBuilder> write)
        {
            _callsOwn = true;
            if (!_own.TryGetValue(key, out var name))
            {
                _own[key] = name = "$m" + _own.Count;
                var (own, asked) = (name, _asked);
                _ownPending.Enqueue(sb => { _asked = asked; write(own, sb); });
            }
            return "$C." + name;
        }

        // What's translated here and all it asks for, now. Null when something can't be: then the class is translated again without it
        // (see Translate), as a name, a static or an object it asked for may be written already. Not when it lacks a type of .NET's
        // whose code can still be added: that error has it added (see ClientOnly).
        private string? Tried(string what, Func<string> translate, Action<string?>? because = null)
        {
            if (_cant.TryGetValue(what, out var known)) { because?.Invoke(known); return null; }
            var (pending, errors) = (_ownPending.ToArray(), _diagnostics.Count);
            var others = PendingStatics();
            _ownPending.Clear();
            var body = new StringBuilder();
            var made = translate();
            // (Not inside the constructors being written: what's pending is a function of its own, which may make the same objects.)
            var (constructing, constructed) = (_constructing.ToList(), _constructed);
            _constructing.Clear();
            // (And the static fields it reads: those asked for before aren't its.)
            do
                while (_ownPending.Count > 0 && _diagnostics.Count == errors) { var next = _ownPending.Dequeue(); Apart<object?>(null, () => { next(body); return null; }); }
            while (_diagnostics.Count == errors && TranslateStatics(others));
            _constructing.UnionWith(constructing);
            _constructed = constructed;
            _ownPending.Clear();
            foreach (var p in pending) _ownPending.Enqueue(p);
            if (_diagnostics.Count == errors) { _ownReady.Append(body); return made; }
            if (Addable(errors)) return made;
            _cant[what] = known = _diagnostics[errors].Arguments.ElementAtOrDefault(1);
            _again = true;
            _diagnostics.RemoveRange(errors, _diagnostics.Count - errors);
            because?.Invoke(known);
            return null;
        }

        // Whether an initializer can be translated, with the functions it calls where they're written here.
        private void Trial(string what, Func<string> translate, Action<string?> failed) { if (CanOwn) Tried(what, translate, failed); else Quietly(translate, failed); }

        // Whether an error since then names a type of .NET's whose code can still be added.
        private bool Addable(int errors) => ClientFramework.Named(_diagnostics.Skip(errors).SelectMany(d => d.Arguments)).Any(t => !ClientSources.HasFramework(_compilation, t));

        private Dictionary<string, string?> _cant = new(StringComparer.Ordinal); // what Tried couldn't translate, and why
        private bool _again;

        private readonly StringBuilder _ownReady = new();

        private void OwnMembers(StringBuilder body)
        {
            do
                while (_ownPending.Count > 0) _ownPending.Dequeue()(body);
            while (TranslateStatics() || _ownPending.Count > 0);
            body.Append(_ownReady);
            WriteStatics(body);
        }

        // Whether a data type's member can be a function of this script: it's written in one (not in what a project records for others).
        private bool CanOwn => _class is not null && !_recording;

        // Runs what translates another declaration, with a state of its own.
        private T Apart<T>(string? self, Func<T> translate)
        {
            var saved = (_model, _self, _binding, _bindingType, _guard, _concrete, _outs, _tracked);
            _tracked = false;
            (_self, _binding, _bindingType, _guard, _concrete) = (self, null, null, false, null);
            _outs = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
            var catches = _catches.ToArray();
            _catches.Clear();
            try { return translate(); }
            finally
            {
                (_model, _self, _binding, _bindingType, _guard, _concrete, _outs, _tracked) = saved;
                _catches.Clear();
                foreach (var c in Enumerable.Reverse(catches)) _catches.Push(c);
            }
        }

        // ---------------------------------------------------------------- computed properties

        // A computed property (not virtual, whose getter the object carries) as a function of the object; null, reported, when its
        // code can't be translated.
        private string? Computed(IPropertySymbol p, SyntaxNode node)
        {
            string? Get()
            {
                if (Source(p).Length > 0) return Apart("$this", () => GetterFunction(p, node)) is { } get ? "($this) => (" + get + ")()" : null;
                var script = RecordedScript(p.ContainingType, ComputedKey(p));
                if (script is null || script.StartsWith("!", StringComparison.Ordinal))
                {
                    Error(node, script is { Length: > 1 } && script != "!computed" ? $"'{p.ContainingType.Name}.{p.Name}' is computed by code that can't be translated: {script.Substring(1)}"
                        : $"'{p.ContainingType.Name}.{p.Name}' is computed by .NET code, which isn't in the browser (its project was built with another version of Blazor.AutoGen); compute it in this method from the properties it reads");
                    return null;
                }
                return script;
            }
            var closed = (INamedTypeSymbol)Closed(p.ContainingType);
            // (Its getter is written later, when what the T of the code that reads it stands for is gone.)
            if (!SymbolEqualityComparer.Default.Equals(closed, p.ContainingType) && closed.GetMembers(p.Name).OfType<IPropertySymbol>().FirstOrDefault(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, p.OriginalDefinition)) is { } given) p = given;
            if (!CanOwn)
            {
                // (Written out wherever it's read, in what's recorded for other projects: Net of Tax of Gross, each read twice, would double at every
                // level. Past a few, those projects translate the type's own code, where each is a function: see ClientSources.)
                if (++_inlined > 8) { Error(node, $"'{p.ContainingType.Name}.{p.Name}' is one of many computed properties read here"); return null; }
                return Closing(closed, null, Get) is { } inline ? "(" + inline + ")" : null;
            }
            return OwnName("get " + p.OriginalDefinition.ToDisplayString() + " of " + closed.ToDisplayString(), (name, sb) =>
            {
                if (Closing(closed, null, Get) is { } get) sb.Append("  ").Append(name).Append(": ").Append(get).Append(",\n");
            });
        }

        private int _inlined;

        /// <summary>A computed property's getter for its project to record ("code:Name"), or "!" and why it can't be translated.</summary>
        public static string RecordedComputedScript(IPropertySymbol p, Compilation compilation, System.Threading.CancellationToken ct)
        {
            var t = new JsTranslator(compilation, ct) { _recording = true, _forEachT = Open(p.ContainingType) };
            var node = p.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).First();
            t.Use(node.SyntaxTree);
            string? get;
            try { get = t.GetterFunction(p, node); }
            catch (InsufficientExecutionStackException) { return "!" + TooDeep; }
            if (get is null || t._diagnostics.Count > 0) return "!" + (t._diagnostics.FirstOrDefault()?.Arguments.ElementAtOrDefault(1) ?? "it can't be translated");
            return JsMinifier.Minify("($this) => (" + get + ")()");
        }

        // ---------------------------------------------------------------- methods and operators

        // A data type's own method, or an operator of it, as a function: of the object first, for an instance's. Null, reported,
        // when it can't be one.
        private string? OwnMethod(IMethodSymbol m, SyntaxNode node)
        {
            m = OfBlock(m);
            m = m.PartialImplementationPart ?? m;
            SyntaxNode? declaration = null;
            BaseParameterListSyntax? list = null;
            BlockSyntax? block = null;
            ExpressionSyntax? expression = null;
            foreach (var d in Source(m).Concat(m.OriginalDefinition.PartialImplementationPart is { } written ? Source(written) : Enumerable.Empty<SyntaxReference>()).Select(r => r.GetSyntax(_ct)))
            {
                (list, block, expression) = d switch
                {
                    BaseMethodDeclarationSyntax x => (x.ParameterList, x.Body, x.ExpressionBody?.Expression),
                    // (An indexer's accessor: its body, or the indexer's own expression.)
                    AccessorDeclarationSyntax x => (d.FirstAncestorOrSelf<IndexerDeclarationSyntax>()?.ParameterList, x.Body, x.ExpressionBody?.Expression),
                    ArrowExpressionClauseSyntax x => (d.FirstAncestorOrSelf<IndexerDeclarationSyntax>()?.ParameterList, null, x.Expression),
                    _ => ((BaseParameterListSyntax?)null, (BlockSyntax?)null, (ExpressionSyntax?)null),
                };
                if (block is null && expression is null) continue;
                declaration = d;
                break;
            }
            if (!CanOwn) { Error(node, NotInBrowser(m)); return null; }
            if (ClientSources.ProjectOf(node.SyntaxTree) is null) _asked = node;
            if (m.IsStatic && Unrun(m.ContainingType) is { } unrun) { Error(node, unrun); return null; }
            if (declaration is not null && ClientSources.Clash(_compilation, declaration.SyntaxTree, _ct) is { } clash) { Error(node, $"'{m.ContainingType.Name}.{m.Name}' can't be translated: " + clash); return null; }
            // { get; set => field = value.Trim(); }: the one without code reads, or sets, the field.
            if (declaration is null && m.AssociatedSymbol is IPropertySymbol auto && UsesField(auto))
            {
                var kept = SlotAccess(auto);
                var gets = SymbolEqualityComparer.Default.Equals(auto.GetMethod?.OriginalDefinition, m.OriginalDefinition);
                return OwnName("auto " + (gets ? "get " : "set ") + auto.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), (name, sb) =>
                    sb.Append("  ").Append(name).Append(gets ? "($this) { return $this" + kept + "; },\n" : "($this, $v) { $this" + kept + " = " + (IsStructDto(auto.Type) ? Copy(auto.Type, "$v") : "$v") + "; },\n"));
            }
            if (declaration is null)
            {
                Error(node, Source(m.ContainingType).Length > 0 ? $"'{m.ContainingType.Name}.{m.Name}' is written by the compiler, and isn't translated"
                    : IsFramework(m.ContainingType.ContainingNamespace?.ToDisplayString()) ? $"'{m.ContainingType.ToDisplayString()}.{m.Name}' has no JavaScript equivalent"
                    : $"'{m.ContainingType.Name}.{m.Name}' {NotRecordedThere}");
                return null;
            }
            var closed = Closed(m);
            if (CantClose(closed) is { } open) { Error(node, open); return null; }
            m = m.OriginalDefinition.PartialImplementationPart ?? m.OriginalDefinition;
            var extended = Extended(m, declaration);
            // (Where it's asked for, T may stand for something: it's written later, from its own types.)
            return OwnName(closed.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + (closed.IsGenericMethod ? "<" + string.Join(",", closed.TypeArguments.Select(TypeText)) : ""), (name, sb) => Closing(closed.ContainingType, closed, () => Apart(m.IsStatic || extended is not null ? null : "$this", () =>
            {
                Use(declaration.SyntaxTree);
                foreach (var p in m.Parameters.Where(p => p.Ordinal < list?.Parameters.Count)) CheckType(p.Type, list!.Parameters[p.Ordinal], $"parameter '{p.Name}'");
                var parameters = Parameters(m.Parameters, list);
                var w = new Writer(1);
                w.Line($"{Head(m)}{name}({(extended is not null ? extended + (parameters.Length == 0 ? "" : ", " + parameters) : m.IsStatic ? parameters : parameters.Length == 0 ? "$this" : "$this, " + parameters)}) {{");
                w.Indent++;
                // (.NET runs a struct's iterator and async method on a copy of it.)
                if (extended is null && m is { IsStatic: false, ContainingType.IsValueType: true } && (m.IsAsync || Yields(block))) w.Line("$this = " + Copy(m.ContainingType, "$this") + ";");
                Tracked(m, w, () => Body(m, block, expression, w));
                w.Indent--;
                w.Line("},");
                sb.Append(w);
                return true;
            })));
        }

        // C# 14's extension(string s) { ... }, which the Roslyn this is built with has no name for.
        internal static bool IsExtensionBlock(SyntaxNode? n) => n?.GetType().Name is "ExtensionBlockDeclarationSyntax" or "ExtensionDeclarationSyntax";

        private bool InExtensionBlock(ISymbol m) => m.ContainingType is { TypeKind: > TypeKind.FunctionPointer, ContainingType: not null };

        // TextExtensions.Shorten(text, 5): the method C# makes of an extension block's member is that member here, whose code it is.
        private static IMethodSymbol OfBlock(IMethodSymbol m)
        {
            if (!m.IsStatic || m.ContainingType is not { IsStatic: true, TypeKind: TypeKind.Class } holder || m.OriginalDefinition.DeclaringSyntaxReferences.FirstOrDefault() is not { } code) return m;
            foreach (var block in holder.GetTypeMembers().Where(t => t.TypeKind > TypeKind.FunctionPointer))
                if (block.GetMembers().OfType<IMethodSymbol>().FirstOrDefault(x => x.DeclaringSyntaxReferences.Any(r => r.SyntaxTree == code.SyntaxTree && r.Span == code.Span)) is { } member)
                {
                    var given = m.TypeArguments.ToArray();
                    if (block.Arity > 0) member = block.Construct(given.Take(block.Arity).ToArray()).GetMembers().OfType<IMethodSymbol>().First(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, member));
                    return member.Arity > 0 ? member.Construct(given.Skip(block.Arity).ToArray()) : member;
                }
            return m;
        }

        // The name of what such a block's member extends, its function's first parameter; null for another member, or a static one.
        private string? Extended(IMethodSymbol m, SyntaxNode declaration) =>
            !m.IsStatic && m.ContainingType.Name.Length == 0 && declaration.Ancestors().FirstOrDefault(IsExtensionBlock) is TypeDeclarationSyntax { ParameterList: { Parameters.Count: 1 } on } ? Name(on.Parameters[0].Identifier.ValueText) : null;

        // text.Shorten(5), text.Words, of an extension block: a call of its function, with what it extends first.
        private string ExtensionCall(IMethodSymbol m, string? self, List<string> args, SyntaxNode node)
        {
            if (!m.IsStatic)
            {
                if (self is null) return Error(node, "the object can't be resolved");
                if (self.Length > 0 && self[0] == Binding) { _guard = true; self = self.Substring(1); }
                args.Insert(0, self);
            }
            if (Source(m.OriginalDefinition) is not { Length: > 0 } code) return Error(node, NotInBrowser(m));
            if (!m.IsStatic && code[0].GetSyntax(_ct).Ancestors().FirstOrDefault(IsExtensionBlock) is TypeDeclarationSyntax { ParameterList: { Parameters.Count: 1 } on } && on.Parameters[0].Modifiers.Any(SyntaxKind.RefKeyword) && !on.Parameters[0].Modifiers.Any(SyntaxKind.ReadOnlyKeyword))
                return Error(node, $"'{m.Name}' extends a ref '{on.Parameters[0].Type}', which an extension block can't in the browser; write a method with a ref parameter");
            return OwnMethod(m, node) is { } made ? made + "(" + string.Join(", ", args) + ")" : "undefined";
        }

        // obj.Method(args) of a data type (or through an interface it implements): the method the object's own type has. Null when
        // the method isn't a data type's.
        private string? OwnCall(IMethodSymbol m, string? self, List<string> args, SyntaxNode node)
        {
            var type = m.ContainingType;
            if (IsRemote(m) || type.IsStatic && !IsPartOf(type) || !IsAppCode(type) || !(IsDto(type) || type.IsStatic || type.TypeKind == TypeKind.Interface && !type.AllInterfaces.Concat(new[] { type }).Any(IsRemoteInterface))) return null;
            if (m.IsStatic) return OwnMethod(m, node) is { } made ? made + "(" + string.Join(", ", args) + ")" : "undefined";
            if (self is null) self = _self;
            if (self is null) return Error(node, "the object can't be resolved");
            if (self.Length > 0 && self[0] == Binding) { _guard = true; self = self.Substring(1); }
            var target = !type.IsValueType ? "$self(" + self + ")" : OnCopy(node, m) ? Copy(type, self) : self;
            // p.F.Add(p.Next()): Next may put another struct where F is, and .NET calls Add on the one there then.
            if (type.IsValueType && node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: var place } } called && IsPlace(place) && called.ArgumentList.Arguments.Any(a => StructMayBeReplaced(place, a.Expression)))
                return OwnMethod(m, node) is { } there ? "(($e, ...$x) => " + there + "($e(), ...$x))(" + string.Join(", ", new[] { Place(place) }.Concat(args)) + ")" : "undefined";
            var all = new[] { target }.Concat(args);
            // base.M() is the base's own, whatever the object is.
            var atBase = node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } } or MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } or ElementAccessExpressionSyntax { Expression: BaseExpressionSyntax };
            // (A converter of JSON is just the one its attribute names, see JsonConverting: not another one of the same T.)
            if (m.IsAbstract && ClientSources.ProjectOf(node.SyntaxTree) == ClientFramework.Project && node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: var by } }
                && _model.GetTypeInfo(by, _ct).Type is ITypeParameterSymbol { ConstraintTypes.Length: > 0 } just && Closed(just) is INamedTypeSymbol exact && Override(exact, Closed(m).ConstructedFrom) is { } known)
                return OwnMethod(known, node) is { } its ? its + "(" + string.Join(", ", all) + ")" : "undefined";
            if (atBase || Overriding(m, node) is not { } table) return OwnMethod(m, node) is { } own ? own + "(" + string.Join(", ", all) + ")" : "undefined";
            if (type.TypeKind == TypeKind.Interface && Tagged(type).Any(t => t.TypeKind == TypeKind.Interface)) all = new[] { "$client(" + target + ")" }.Concat(args);
            return table.Length == 0 ? "undefined" : "$virtual(" + table + ", " + string.Join(", ", all) + ")";
        }

        // names.Select(shop.Price), names.Select(Shop.Tidy): a data type's own method as a function; its object is read (and a struct
        // copied) here, once. Null for another method.
        private string? OwnGroup(IMethodSymbol m, SyntaxNode node)
        {
            if (m.MethodKind != MethodKind.Ordinary || m.ReducedFrom is not null || m.ContainingType.IsStatic && !IsPartOf(m.ContainingType) || !IsAppCode(m.ContainingType) || !(IsDto(m.ContainingType) || m.ContainingType.IsStatic || m.ContainingType.TypeKind == TypeKind.Interface)
                || m.Parameters.Any(p => p.RefKind != RefKind.None)) return null;
            var receiver = (node as MemberAccessExpressionSyntax)?.Expression;
            if (receiver is BaseExpressionSyntax) return null;
            var names = m.Parameters.Select((_, i) => "$a" + i).ToList();
            var args = m.Parameters.Select((p, i) => IsStructDto(p.Type) ? Copy(p.Type, names[i]) : names[i]).ToList();
            if (OwnCall(m, m.IsStatic ? null : "$o", args, node) is not { } call) return null;
            var function = "(" + string.Join(", ", names) + ") => " + call;
            // (The same one each time it's named, which RemoveEventListener needs; a struct is boxed anew each time, in .NET too.)
            var key = Str(Closed(m).ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + (m.IsGenericMethod ? "<" + string.Join(",", Closed(m).TypeArguments.Select(TypeText)) : ""));
            if (m.IsStatic) return "$handler($B, " + key + ", " + function + ")";
            var self = receiver is null ? _self : Expr(receiver);
            if (self is null) return Error(node, "the object can't be resolved");
            return m.ContainingType.IsValueType ? "(($o) => " + function + ")(" + Copy(m.ContainingType, self) + ")" : "(($o) => $handler($o, " + key + ", " + function + "))($target(" + self + "))";
        }

        // obj[i] of a type with an indexer of its own.
        private string OwnIndexer(IPropertySymbol p, ElementAccessExpressionSyntax ea, bool write)
        {
            if (ea.ArgumentList.Arguments.Count == 1 && UnwrapParens(ea.ArgumentList.Arguments[0].Expression) is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression } fromEnd
                && p.Parameters.Length == 1 && p.Parameters[0].Type.SpecialType == SpecialType.System_Int32)
                return OwnFromEnd(ea, fromEnd, _model.GetTypeInfo(ea.Expression, _ct).Type, write, Expr(ea.Expression)) ?? Error(ea, "this indexer can't be translated");
            if (Dispatched(p) && ea.Expression is not BaseExpressionSyntax || p.ContainingType.TypeKind == TypeKind.Interface)
            {
                if (_model.GetOperation(ea, _ct) is not IPropertyReferenceOperation through) return Error(ea, "this indexer can't be translated");
                var given0 = Arguments(through.Arguments, ea.ArgumentList);
                if (!write) return OwnCall(p.GetMethod!, Expr(ea.Expression), given0, ea) ?? Error(ea, "this indexer can't be translated");
                var names = given0.Select((_, i) => "$" + i).ToList();
                string? Way(IMethodSymbol? m, IEnumerable<string> with) => m is null ? "null" : OwnCall(m, "$o", with.ToList(), ea) is { } made ? "(" + string.Join(", ", new[] { "$o" }.Concat(with)) + ") => " + made : null;
                return Way(p.GetMethod, names) is { } gets && Way(p.SetMethod, names.Concat(new[] { "$v" })) is { } sets ? "$indexed(" + gets + ", " + sets + ", " + string.Join(", ", new[] { Expr(ea.Expression) }.Concat(given0)) + ").v" : Error(ea, "this indexer can't be translated");
            }
            if (!IsDto(p.ContainingType) || _model.GetOperation(ea, _ct) is not IPropertyReferenceOperation operation) return Error(ea, "this indexer can't be translated");
            if (write && p.ContainingType.IsValueType && ea.Parent is AssignmentExpressionSyntax { Right: var given } && StructMayBeReplaced(ea.Expression, given))
                return Error(ea, "assign it to a local first: the value may replace the struct it's written to");
            var self = Expr(ea.Expression);
            if (p.ContainingType.IsValueType && !write && p.GetMethod is { } reads && OnCopy(ea, reads)) self = Copy(p.ContainingType, self);
            var args = string.Concat(Arguments(operation.Arguments, ea.ArgumentList).Select(a => ", " + a));
            string? get = null;
            if (p.GetMethod is { } getter && (get = OwnMethod(getter, ea)) is null) return "undefined";
            if (!write) return get + "(" + (p.ContainingType.IsValueType ? self : "$self(" + self + ")") + args + ")";
            if (p.SetMethod is not { } setter) return Error(ea, $"'{p.ContainingType.Name}'s indexer has no setter");
            return OwnMethod(setter, ea) is { } set ? "$indexed(" + (get ?? "null") + ", " + set + ", " + self + args + ").v" : "undefined";
        }

        // c[^1] and c[1..3] of a type with a Count or a Length: C# reads that once and calls the indexer by int, or Slice. Null for another.
        private string? OwnFromEnd(ExpressionSyntax ea, ExpressionSyntax index, ITypeSymbol? type, bool write, string receiver)
        {
            if (type is not INamedTypeSymbol named || !IsAppCode(named) || !IsDto(named) || named.IsValueType && (write || !named.IsReadOnly)) return null;
            IEnumerable<ISymbol> All(string name) => Bases(named).SelectMany(b => b.GetMembers(name));
            if (All("Length").Concat(All("Count")).OfType<IPropertySymbol>().FirstOrDefault(p => !p.IsStatic && p.GetMethod is not null && p.Type.SpecialType == SpecialType.System_Int32) is not { } length) return null;
            var size = Source(length.GetMethod!).Length > 0 && !IsAuto(length) ? OwnCall(length.GetMethod!, "$o", new List<string>(), ea) ?? (OwnMethod(length.GetMethod!, ea) is { } counts ? counts + "($o)" : null) : "$o[" + ObjectName(length) + "]";
            if (size is null) return "undefined";
            if (index is PrefixUnaryExpressionSyntax end)
            {
                if (Bases(named).SelectMany(b => b.GetMembers()).OfType<IPropertySymbol>().FirstOrDefault(p => p.IsIndexer && p.Parameters.Length == 1 && p.Parameters[0].Type.SpecialType == SpecialType.System_Int32) is not { GetMethod: { } reads } by) return null;
                string? Of(IMethodSymbol accessor, params string[] with) => OwnCall(accessor, "$o", with.ToList(), ea) ?? (OwnMethod(accessor, ea) is { } own ? own + "($o, " + string.Join(", ", with) + ")" : null);
                if (!write) return Of(reads, "$i") is { } read ? "(($o, $n) => { const $i = " + size + " - $n; return " + read + "; })($self(" + receiver + "), " + Expr(end.Operand) + ")" : "undefined";
                if (by.SetMethod is not { } sets) return Error(ea, $"'{named.Name}'s indexer has no setter");
                if (!IsSimple(receiver)) return Error(ea, "assign it to a local first: a[^i] = x reads it twice");
                return Of(reads, "$i") is { } got && Of(sets, "$i", "$v") is { } put
                    ? "$indexed(($o, $i) => " + got + ", ($o, $i, $v) => " + put + ", " + receiver + ", (($o, $n) => " + size + " - $n)($self(" + receiver + "), " + Expr(end.Operand) + ")).v" : "undefined";
            }
            if (write) return Error(ea, "a range can't be assigned to");
            if (All("Slice").OfType<IMethodSymbol>().FirstOrDefault(s => !s.IsStatic && s.Parameters.Length == 2 && s.Parameters.All(p => p.Type.SpecialType == SpecialType.System_Int32)) is not { } slice) return null;
            var range = (RangeExpressionSyntax)index;
            // (An end that is an int isn't checked, as C# doesn't: Slice sees what it's given.)
            string? Side(ExpressionSyntax? e, string all) => e is null ? all
                : UnwrapParens(e) is PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.IndexExpression } from ? size + " - " + Wrap(Expr(from.Operand))
                : _model.GetTypeInfo(e, _ct).Type?.SpecialType == SpecialType.System_Int32 ? Expr(e) : null;
            if (Side(range.LeftOperand, "0") is not { } start || Side(range.RightOperand, size) is not { } stop) return Error(index, "a range of Index values isn't supported here; write its numbers");
            var cut = OwnCall(slice, "$o", new List<string> { "$s", "$e - $s" }, ea) ?? (OwnMethod(slice, ea) is { } cuts ? cuts + "($o, $s, $e - $s)" : null);
            return cut is null ? "undefined" : "(($o) => { const $s = " + start + ", $e = " + stop + "; return " + cut + "; })($self(" + receiver + "))";
        }

        // Whether a struct's method that may change it is called on a copy: of what a property or an indexer gives, not on a variable
        // (a foreach's own too: it can't be assigned, but its methods change it) or an array's element. (What a call gives is a copy already.)
        private bool OnCopy(SyntaxNode call, IMethodSymbol m)
        {
            if (m.IsReadOnly || m.ContainingType.IsReadOnly) return false;
            // (A getter: only one that may change something.)
            if (m.MethodKind == MethodKind.PropertyGet && !(m.AssociatedSymbol is IPropertySymbol got && (Source(got).Length == 0 || Source(got).SelectMany(r => r.GetSyntax(_ct).DescendantNodes())
                    .Any(n => n is AssignmentExpressionSyntax or InvocationExpressionSyntax || n.Kind() is SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression or SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression)))) return false;
            var receiver = call is InvocationExpressionSyntax inv ? inv.Expression switch
            {
                MemberAccessExpressionSyntax ma => ma.Expression,
                MemberBindingExpressionSyntax => call.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault()?.Expression,
                _ => null,
            } : (call is MemberBindingExpressionSyntax ? call.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault()?.Expression : (call as MemberAccessExpressionSyntax)?.Expression) ?? (call as ElementAccessExpressionSyntax)?.Expression;
            if (receiver is null || Fresh(receiver)) return false;
            return call is MemberBindingExpressionSyntax or InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax } || !IsPlace(receiver);
        }

        // Whether an expression is a variable (a local, a field of one, an array's element), whose struct a method may change.
        private bool IsPlace(ExpressionSyntax e)
        {
            e = UnwrapParens(e);
            if (e is ThisExpressionSyntax or BaseExpressionSyntax) return true;
            if (Refers(e)) return e is ConditionalExpressionSyntax || _model.GetSymbolInfo(e, _ct).Symbol is not (IMethodSymbol { ReturnsByRefReadonly: true } or IPropertySymbol { ReturnsByRefReadonly: true });
            if (e is ElementAccessExpressionSyntax ea && _model.GetTypeInfo(ea.Expression, _ct).Type is var many && (many is IArrayTypeSymbol || IsSpan(many) && many!.Name == "Span")) return true;
            return _model.GetSymbolInfo(e, _ct).Symbol switch
            {
                ILocalSymbol { RefKind: RefKind.None or RefKind.Ref } or IParameterSymbol { RefKind: RefKind.None or RefKind.Ref or RefKind.Out } => true,
                IFieldSymbol { IsReadOnly: true } fixedField when !(e.FirstAncestorOrSelf<ConstructorDeclarationSyntax>() is { } made && SymbolEqualityComparer.Default.Equals(_model.GetDeclaredSymbol(made, _ct)?.ContainingType, fixedField.ContainingType)) => false,
                IFieldSymbol f => e is not MemberAccessExpressionSyntax ma || f.ContainingType.IsReferenceType || IsPlace(ma.Expression)
                    // (A using's or a foreach's variable: its own methods change it, but it's read only, so its fields are copied.)
                    && !(_model.GetSymbolInfo(UnwrapParens(ma.Expression), _ct).Symbol is ILocalSymbol { RefKind: not RefKind.Ref } local && (local.IsForEach || local.IsUsing)),
                _ => false,
            };
        }

        // { "Circle": $C.$m0, ... }: the method each type has, for one that's overridden (or an interface's). Null when there's only
        // one; "" when reported.
        private string? Overriding(IMethodSymbol m, SyntaxNode node)
        {
            m = Closed(m);
            var open = m.ContainingType.TypeKind == TypeKind.Interface;
            if (!open && !(m.IsVirtual || m.IsAbstract || m.IsOverride)) return null;
            var types = Tagged(m.ContainingType).Where(t => !t.IsAbstract || t.TypeKind == TypeKind.Interface).ToList();
            var methods = types.Select(t => (Type: t, Method: t.TypeKind == TypeKind.Interface ? m : open ? Implementation(t, m.ConstructedFrom) is IMethodSymbol found ? Override(t, found) ?? found : null : Override(t, m.ConstructedFrom))).ToList();
            if (!open && !m.IsAbstract && methods.All(x => SymbolEqualityComparer.Default.Equals(x.Method, m.ConstructedFrom))) { NoteKinds(m.ContainingType, types, m.Name); return null; }
            NoteKinds(m.ContainingType, types);
            // (A generic method's, for the same types.)
            if (m.IsGenericMethod) methods = methods.Select(x => (x.Type, x.Method?.ConstructedFrom.Construct(m.TypeArguments.ToArray()))).ToList();
            if (methods.Count == 0 && ForOthers(m.ContainingType)) return "{ }";
            if (methods.Count == 0) { Error(node, $"no class of this app that the browser can make implements '{m.ContainingType.Name}.{m.Name}' (an interface marked [Remote] is called on the server)"); return ""; }
            var entries = new List<string>();
            foreach (var (t, method) in methods)
            {
                if (t.TypeKind == TypeKind.Interface)
                {
                    if (RemoteFunction(t, m, node) is not { } sent) return "";
                    entries.Add(Str(Tag(t)) + ": " + sent);
                    continue;
                }
                if (method is null || !IsDto(method.ContainingType) && !(method.ContainingType.TypeKind == TypeKind.Interface && IsAppCode(method.ContainingType) && !method.IsAbstract)) { Error(node, $"'{t.Name}' has '{m.Name}' from .NET code that can't be translated"); return ""; }
                if (OwnMethod(method, node) is not { } own) return "";
                entries.Add(Str(Tag(t)) + ": " + own);
            }
            return "{ " + string.Join(", ", entries) + " }";
        }

        // item.Id, of an interface of the app's: the property of the object's own type.
        private string Through(IPropertySymbol p, string self, bool write, SyntaxNode node)
        {
            var types = Tagged(p.ContainingType).Where(t => !t.IsAbstract).ToList();
            NoteKinds(p.ContainingType, types);
            p = (IPropertySymbol)AsClosed(p);
            if (types.Count == 0 && ForOthers(p.ContainingType)) return "$virtual({ }, " + self + ")";
            if (types.Count == 0) return Error(node, $"no type here implements '{p.ContainingType.Name}'");
            // (By its own name on the object, where an override's setter is too.)
            bool Settable(INamedTypeSymbol t, IPropertySymbol own) => own.ContainingType.TypeKind != TypeKind.Interface && own.ExplicitInterfaceImplementations.IsEmpty && Access(own) == Access(p) && (IsData(own) || Coded(own) || Dispatched(own) && !own.IsAbstract && IsDto(t));
            string Unsettable(INamedTypeSymbol t, IPropertySymbol? own) => $"'{p.ContainingType.Name}.{p.Name}' can't be set through the interface here: " + (own is null || own.ContainingType.TypeKind == TypeKind.Interface ? "its setter is the interface's own"
                : own.ExplicitInterfaceImplementations.Length > 0 ? $"'{t.Name}' implements it explicitly" : $"of the one in '{t.Name}'") + "; set it with a method of the interface";
            if (self[0] == Binding) { _guard = true; self = self.Substring(1); }
            var reads = new List<(string Tag, string Read)>();
            // (A struct has no setter of JavaScript's: its own is called, the others' values are set.)
            if (write && types.Any(t => t.IsValueType && Implementation(t, p) is IPropertySymbol { SetMethod: not null } put && Coded(put)))
            {
                var ways = new List<string>();
                foreach (var t in types)
                {
                    if (Implementation(t, p) is not IPropertySymbol { SetMethod: { } sets } put || !(Settable(t, put) || t.IsValueType && Coded(put))) return Error(node, Unsettable(t, Implementation(t, p) as IPropertySymbol));
                    var way = t.IsValueType && Coded(put) ? OwnMethod(sets, node) : "($o, $v) => { $o" + Access(put) + " = $v; }";
                    if (way is null) return "undefined";
                    ways.Add(Str(Tag(t)) + ": " + way);
                }
                return "$indexed(" + (p.GetMethod is null ? "null" : "$o => " + Through(p, "$o", false, node)) + ", ($o, $v) => $virtual({ " + string.Join(", ", ways) + " }, $o, $v), " + self + ").v";
            }
            foreach (var t in types)
            {
                if (Implementation(t, p) is not IPropertySymbol own) return Error(node, $"'{t.Name}' has '{p.Name}' from code that can't be translated");
                if (write)
                {
                    // (Its own property, by its name: JavaScript's setter where it's code.)
                    if (!Settable(t, own)) return Error(node, Unsettable(t, own));
                    continue;
                }
                if (own.IsVirtual || own.IsAbstract || own.IsOverride)
                    own = Bases(t).SelectMany(b => b.GetMembers(own.Name).OfType<IPropertySymbol>()).FirstOrDefault(x => x.IsOverride) ?? own;
                var read = own.ContainingType.TypeKind != TypeKind.Interface && (IsData(own) || Getter(own)) ? "$o => $o" + Access(own) : Computed(own, node);
                if (read is null) return "undefined";
                reads.Add((Str(Tag(t)), read));
            }
            if (write) return "$self(" + self + ")" + Access(p);
            return reads.All(r => r.Read == reads[0].Read) && reads[0].Read.StartsWith("$o => $o", StringComparison.Ordinal) ? self + reads[0].Read.Substring(8)
                : "$virtual({ " + string.Join(", ", reads.Select(r => r.Tag + ": " + r.Read)) + " }, " + self + ")";
        }

        // An object of a class that enumerates itself is a sequence of JavaScript's: its iterator runs its GetEnumerator; and one that
        // is an IEnumerator<T> has the methods $En has. False, reported, when one can't be translated.
        private bool DefineEnumeration(INamedTypeSymbol type, Writer w, SyntaxNode node)
        {
            if (!CanOwn || type.IsValueType) return true;
            if (Source(type).Length == 0) return true;
            if (Enumerates(type) is { } get)
            {
                if (Iterated(get, "this", node) is not { } iterated) return false;
                w.Line("Object.defineProperty($this, Symbol.iterator, { value() { return " + iterated + "; } });");
            }
            var defined = new List<string>();
            if (type.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_Collections_IEnumerator))
            {
                if (Moves(type, node) is not { } parts) return false;
                defined.Add("$move: { value() { return " + parts.Move + "(this); } }, $cur: { get() { return (" + parts.Current + ")(this); } }");
            }
            foreach (var (of, what, end) in new[] { ("System.IDisposable", "Dispose", "$end"), ("System.IAsyncDisposable", "DisposeAsync", "$endAsync") })
                if (type.AllInterfaces.FirstOrDefault(i => i.ToDisplayString() == of) is { } through && type.FindImplementationForInterfaceMember(through.GetMembers(what)[0]) is IMethodSymbol found)
                {
                    if (Ends(type, Override(type, found) ?? found, what, node) is not { } own) return false;
                    defined.Add(end + ": { value() { return " + own + "(this); } }");
                }
            if (defined.Count > 0) w.Line("Object.defineProperties($this, { " + string.Join(", ", defined) + " });");
            return true;
        }

        // The function a Dispose is. (One of another project's that can't be: who makes such an object may never dispose it. It throws.)
        private string? Ends(INamedTypeSymbol type, IMethodSymbol dispose, string what, SyntaxNode node)
        {
            if (Source(dispose).FirstOrDefault()?.SyntaxTree is not { } tree || ClientSources.ProjectOf(tree) is null) return OwnMethod(dispose, node);
            string? why = null;
            return Tried(dispose.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), () => OwnMethod(dispose, node) ?? "", reason => why = reason) ?? "(() => { throw " + Typed("System.NotSupportedException", "new Error(" + Str($"'{type.Name}.{what}' can't run in the browser: {why}") + ")") + "; })";
        }

        // Whether a type's code is in the project it comes from, and not here yet: an error gets it (see ClientOnly's merging).
        private bool Fetchable(INamedTypeSymbol t)
        {
            if (!CanOwn || !IsAppCode(t) || Source(t).Length > 0 || t.ContainingAssembly is not { } there || SymbolEqualityComparer.Default.Equals(there, _compilation.Assembly)) return false;
            while (t.ContainingType is { } outer) t = outer;
            return ClientSources.Has(_compilation, there, MetadataName(t.OriginalDefinition), _ct);
        }

        // Whether a type's objects have what isn't a property of theirs: how they end, and what they go through.
        private static bool Keeps(INamedTypeSymbol t) => t.AllInterfaces.Any(i => i.ToDisplayString() is "System.IDisposable" or "System.IAsyncDisposable" or "System.Collections.IEnumerable" or "System.Collections.IEnumerator");

        // What a GetEnumerator of the app's gives, as an iterator of JavaScript's; null, reported, when it can't be translated.
        private string? Iterated(IMethodSymbol get, string self, SyntaxNode node)
        {
            if (OwnMethod(get, node) is not { } own) return null;
            var each = "";
            // (An enumerator of the app's: a struct has no methods on it.)
            if (get.ReturnType is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } by && IsAppCode(by))
            {
                if (Moves(by, node) is not { } parts) return null;
                var end = Bases(by).SelectMany(b => b.GetMembers("Dispose")).OfType<IMethodSymbol>().FirstOrDefault(x => x.Parameters.Length == 0) is { } dispose ? OwnMethod(dispose, node) : null;
                each = ", " + parts.Move + ", " + parts.Current + (end is null ? "" : ", " + end);
            }
            return "$iterate(" + own + "(" + self + ")" + each + ")";
        }

        // A struct of the app's that enumerates itself: a value has no methods on it, so it's a sequence only where it's used as one.
        private IMethodSymbol? StructSequence(ITypeSymbol? type) =>
            CanOwn && type is INamedTypeSymbol { TypeKind: TypeKind.Struct } && Closed(type) is INamedTypeSymbol own && IsAppCode(own) && IsDto(own) && Source(own).Length > 0 ? Enumerates(own) : null;

        // Such a struct, a copy of it, as a sequence of JavaScript's; any other value as it is.
        private string Sequenced(ITypeSymbol? type, string code, SyntaxNode node) =>
            StructSequence(type) is { } get && Iterated(get, "$s", node) is { } iterated ? "(($s) => $qLazy(() => " + iterated + "))(" + Copy(type!, code) + ")" : code;

        // The functions that move an enumerator of the app's and read its Current; null, reported, when it has none that can be translated.
        private (string Move, string Current)? Moves(INamedTypeSymbol type, SyntaxNode node)
        {
            var move = Bases(type).SelectMany(b => b.GetMembers("MoveNext")).OfType<IMethodSymbol>().FirstOrDefault(x => !x.IsStatic && x.Parameters.Length == 0);
            var current = Bases(type).SelectMany(b => b.GetMembers("Current")).OfType<IPropertySymbol>().FirstOrDefault();
            if (move is null || current is null) { Error(node, $"'{type.Name}' needs a public MoveNext and Current to be enumerated here"); return null; }
            if (OwnMethod(move, node) is not { } moves) return null;
            var read = IsData(current) || Getter(current) ? "$e => $e" + Access(current) : Computed(current, node);
            return read is null ? null : (moves, ByReference(current) ? "($e => (" + read + ")($e).v)" : "(" + read + ")");
        }

        // The GetEnumerator a foreach over a class of the app's runs; null when it has none.
        private IMethodSymbol? Enumerates(INamedTypeSymbol type) =>
            Bases(type).SelectMany(b => b.GetMembers("GetEnumerator")).OfType<IMethodSymbol>().FirstOrDefault(m => !m.IsStatic && m.Parameters.Length == 0 && m.DeclaredAccessibility == Accessibility.Public)
            ?? Bases(type).SelectMany(b => b.GetMembers()).OfType<IMethodSymbol>().FirstOrDefault(m => m.ExplicitInterfaceImplementations.Any(x => x.Name == "GetEnumerator" && x.ContainingType.IsGenericType));

        private IMethodSymbol? Override(INamedTypeSymbol type, IMethodSymbol m)
        {
            var root = m;
            while (root.OverriddenMethod is { } up) root = up;
            for (INamedTypeSymbol? t = type; t is not null; t = t.BaseType)
                foreach (var x in t.GetMembers(m.Name).OfType<IMethodSymbol>())
                    for (IMethodSymbol? o = x; o is not null; o = o.OverriddenMethod)
                        if (SymbolEqualityComparer.Default.Equals(o.OriginalDefinition, root.OriginalDefinition) && Same(o.ContainingType, root.ContainingType)) return x;
            return null;
        }

        private bool IsOwnOperator(ISymbol? symbol) => IsOfNumber(symbol) ||
            symbol is IMethodSymbol m && (m.MethodKind is MethodKind.UserDefinedOperator or MethodKind.Conversion || IsExplicitOperator(m)) && IsAppCode(m.ContainingType) && (IsDto(m.ContainingType) || m is { ContainingType.TypeKind: TypeKind.Interface } && (!m.IsAbstract || !m.IsStatic));

        // static Money IAdditionOperators<Money, Money, Money>.operator +(Money a, Money b)
        private static bool IsExplicitOperator(IMethodSymbol m) => m is { IsStatic: true, MethodKind: MethodKind.ExplicitInterfaceImplementation } && LastName(m).StartsWith("op_", StringComparison.Ordinal);

        private static string LastName(ISymbol s) => s.Name.Substring(s.Name.LastIndexOf('.') + 1);

        // A user-defined operator or conversion: the function of its operands. Null when it isn't a data type's.
        private string? OwnOperator(ISymbol? symbol, SyntaxNode node, params string[] operands) =>
            IsOwnOperator(symbol) && symbol is IMethodSymbol m ? OwnMethod(m, node) is { } own ? own + "(" + string.Join(", ", operands) + ")" : "undefined" : null;

        // An operator of a data type's called with these: lifted where C# lifts it (operands that may be null, given to an operator
        // of values): null when one is, or for a comparison false.
        private string OperatorCall(IMethodSymbol m, SyntaxNode node, string[] operands, ITypeSymbol?[] types)
        {
            var lifted = m.Parameters.Any(p => p.Type.IsValueType && !IsNullable(p.Type)) && types.Any(IsNullable) && m.Parameters.All(p => p.Type.IsValueType && !IsNullable(p.Type));
            if (!lifted) return OwnOperator(m, node, operands) ?? "undefined";
            var names = operands.Select((_, i) => i == 0 ? "$a" : "$b").ToArray();
            var call = OwnOperator(m, node, names) ?? "undefined";
            var none = string.Join(" || ", names.Select(n => n + " == null"));
            return "((" + string.Join(", ", names) + ") => " + none + " ? " + LastName(m) switch
            {
                "op_Equality" => "$a == $b",
                "op_Inequality" => "$a != $b",
                "op_LessThan" or "op_GreaterThan" or "op_LessThanOrEqual" or "op_GreaterThanOrEqual" => "false",
                _ => "null",
            } + " : " + call + ")(" + string.Join(", ", operands) + ")";
        }

        // A value converted by an operator the app defines: to what the operator takes first, and from what it gives to what's asked
        // for (long x = money, whose operator gives an int). A null of a nullable type stays null.
        private string OwnConversion(IMethodSymbol conversion, string code, ITypeSymbol? from, ITypeSymbol? to, SyntaxNode node)
        {
            conversion = OfInterface(conversion);
            var takes = conversion.Parameters[0].Type;
            var lifted = IsNullable(from) && !IsNullable(takes) && takes.IsValueType;
            var value = lifted ? "$a" : code;
            var given = lifted ? Underlying(from) : from;
            var operand = Numeric(value, given, takes);
            if (OwnOperator(conversion, node, operand) is not { } made) return UserOperator(node, conversion) ?? "undefined";
            var result = Numeric(made, conversion.ReturnType, to);
            return !lifted ? result : IsNullable(to) || to is { IsReferenceType: true } ? "(($a) => $a == null ? null : " + result + ")(" + code + ")" : "(($a) => " + result + ")($value(" + code + "))";

            // (A standard conversion, explicit in a cast: (long)money, (Money)1.5.)
            string Numeric(string x, ITypeSymbol? a, ITypeSymbol? b) =>
                a is null || b is null || SymbolEqualityComparer.Default.Equals(a, b) || !(IsNumeric(a) || IsWide(Underlying(a)) || IsChar(a) || Underlying(a)?.TypeKind == TypeKind.Enum) || !b.IsValueType ? Converted(x, a, b)
                : _compilation.ClassifyConversion(a, b).IsImplicit ? Converted(x, a, b) : CastValue(node, x, a, b);
        }

        // The type an operand has once C# has converted it by an operator the app defines; else its own.
        private ITypeSymbol? TypeOf(ExpressionSyntax e)
        {
            var info = _model.GetTypeInfo(e, _ct);
            return _model.GetConversion(e, _ct) is { IsUserDefined: true, MethodSymbol: { } conversion } && IsAppCode(conversion.ContainingType) ? info.ConvertedType : info.Type;
        }

        // ---------------------------------------------------------------- which type an object is

        // (A generic type's with the types it's of: Box`1[System.Int32]. An error's class is told by $g: see ExceptionTest.)
        private string Tag(INamedTypeSymbol t) => t.IsGenericType && !IsException(t) && Closed(t) is INamedTypeSymbol closed ? OfTypes(closed) : MetadataName(t);

        private static string OfTypes(INamedTypeSymbol t)
        {
            var given = new List<ITypeSymbol>();
            for (var x = t; x is not null; x = x.ContainingType) given.InsertRange(0, x.TypeArguments);
            return MetadataName(t) + "[" + string.Join(",", given.Select(ClrTypeName)) + "]";
        }

        // The generic types of the app's that objects are made of here, by their tags; and whether what's translated depended on them
        // (an object seen as something that doesn't say what they're of): it's translated again then, until there are no more.
        private Dictionary<string, INamedTypeSymbol> _made = new(StringComparer.Ordinal);
        private bool _askedMade;

        private IEnumerable<INamedTypeSymbol> Made(INamedTypeSymbol open)
        {
            if (!_askedMade)
            {
                _askedMade = true;
                // (Other [ClientOnly] classes', whose objects may come here.)
                foreach (var type in OfAll(MadeAnywhere, _ => AllMade())) NoteMade(type);
            }
            return _made.Values.Where(t => SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, open.OriginalDefinition)).ToList();
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, List<INamedTypeSymbol>> MadeAnywhere = new();

        // The closed generic types that code in the browser can have objects of: Box<T> in a method called with an int is a Box<int>, made
        // there or not (JSON makes one for GetJson<Box<int>>, new T() and default(T) do; other types of the app's all count too). What
        // each generic type and method is used with, until nothing new comes of it. A method counts for the types it's called on (a
        // Parser<T> whose Many() makes a Parser<List<T>> has no end otherwise), but where something other than a call by name may run it.
        private List<INamedTypeSymbol> AllMade()
        {
            const int Most = 2000;
            var found = new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);
            var given = new Dictionary<ISymbol, (List<ITypeSymbol[]> Sets, HashSet<string> Known)>(SymbolEqualityComparer.Default); // (what a definition's T's are)
            var uses = new List<MadeUse>();
            var noted = new HashSet<(ISymbol, ISymbol?)>();
            var unnamed = new HashSet<string>(AppTypes().SelectMany(t => t.AllInterfaces).Select(i => i.OriginalDefinition).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).SelectMany(i => i.MemberNames), StringComparer.Ordinal)
            {
                "GetEnumerator", "GetAsyncEnumerator", "MoveNext", "MoveNextAsync", "Dispose", "DisposeAsync", "GetAwaiter", "GetResult", "Deconstruct", "Add", "Slice",
            };
            var saved = _closed;
            foreach (var node in InBrowser())
            {
                var model = Model(node.SyntaxTree);
                foreach (var e in node.DescendantNodes())
                {
                    _ct.ThrowIfCancellationRequested();
                    var symbol = e is BaseObjectCreationExpressionSyntax ? model.GetTypeInfo(e, _ct).Type : e is SimpleNameSyntax ? model.GetSymbolInfo(e, _ct).Symbol : null;
                    if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } made) symbol = made.ContainingType;
                    if (symbol is null) continue;
                    var within = new Lazy<List<(ISymbol Of, List<ITypeParameterSymbol> Types)>>(() => Within(model.GetEnclosingSymbol(e.SpanStart, _ct)));
                    if (symbol is IMethodSymbol m)
                    {
                        if (m.ReducedFrom is not null) m = m.GetConstructedReducedFrom() ?? m;
                        if (Direct(m)) Use(m, Given(m.ContainingType).Concat(m.TypeArguments), within);
                        else if (m.IsGenericMethod) Use(m, m.TypeArguments, within);
                    }
                    for (var t = symbol as INamedTypeSymbol ?? symbol.ContainingType; t is not null; t = t.ContainingType)
                    {
                        if (!t.IsUnboundGenericType) Use(t, Given(t), within);
                        foreach (var b in Bases(t).Skip(1)) Use(b, Given(b), within);
                    }
                }
            }
            try
            {
                for (var (more, count) = (true, 0); more && count < Most;)
                {
                    more = false;
                    foreach (var use in uses)
                        foreach (var map in New(use))
                        {
                            _ct.ThrowIfCancellationRequested();
                            _closed = map;
                            var closed = use.Types.Select(Closed).ToArray();
                            if (closed.Any(c => Open(c) || Depth(c) > 10)) continue;
                            var of = Definition(use.Of);
                            if (!given.TryGetValue(of, out var sets)) given[of] = sets = (new List<ITypeSymbol[]>(), new HashSet<string>(StringComparer.Ordinal));
                            if (sets.Known.Add(string.Join(",", closed.Select(ClrTypeName)))) { sets.Sets.Add(closed); more = true; if (++count >= Most) break; }
                            if (use.Of is INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct, IsAbstract: false, IsStatic: false } type && Closed(type) is INamedTypeSymbol one && !Open(one) && !found.ContainsKey(OfTypes(one))) { found[OfTypes(one)] = one; more = true; }
                        }
                }
            }
            finally { _closed = saved; }
            return found.Values.ToList();

            void Use(ISymbol of, IEnumerable<ITypeSymbol> types, Lazy<List<(ISymbol Of, List<ITypeParameterSymbol> Types)>> within)
            {
                if (!(of is IMethodSymbol x ? IsAppCode(x.ContainingType) : IsAppCode((INamedTypeSymbol)of))) return;
                var list = types.ToArray();
                if (list.Length == 0) return;
                var around = list.Any(Open) ? within.Value : new();
                if (noted.Add((of, around.Count > 0 ? around[0].Of : null))) uses.Add(new MadeUse(of, list, around));
            }

            // Whether only a call by its name runs a method: no override, no interface's member, nothing C# calls by itself.
            bool Direct(IMethodSymbol m) => m is { MethodKind: MethodKind.Ordinary, IsVirtual: false, IsAbstract: false, IsOverride: false, ExplicitInterfaceImplementations.Length: 0 } && m.ContainingType.TypeKind != TypeKind.Interface && !unnamed.Contains(m.Name);

            static ISymbol Definition(ISymbol s) => s.OriginalDefinition is IMethodSymbol { PartialDefinitionPart: { } declared } ? declared : s.OriginalDefinition;

            // The types a type is of, those around it included.
            static IEnumerable<ITypeSymbol> Given(INamedTypeSymbol? t) => t is null ? Enumerable.Empty<ITypeSymbol>() : Given(t.ContainingType).Concat(t.TypeArguments);

            // The generic definitions around code, each with the T's it says.
            List<(ISymbol Of, List<ITypeParameterSymbol> Types)> Within(ISymbol? s)
            {
                var around = new List<(ISymbol, List<ITypeParameterSymbol>)>();
                for (; s is not null and not INamespaceSymbol; s = s.ContainingSymbol)
                {
                    var direct = s is IMethodSymbol x && Direct(x);
                    if (!direct && s is not (INamedTypeSymbol or IMethodSymbol { IsGenericMethod: true })) continue;
                    var types = (direct || s is INamedTypeSymbol ? Given((s as INamedTypeSymbol ?? s.ContainingType).OriginalDefinition) : Enumerable.Empty<ITypeSymbol>())
                        .Concat(s is IMethodSymbol m ? m.TypeParameters : Enumerable.Empty<ITypeSymbol>()).OfType<ITypeParameterSymbol>().ToList();
                    if (types.Count > 0) around.Add((Definition(s), types));
                    if (direct || s is INamedTypeSymbol) break;
                }
                return around;
            }

            // What the T's around a use are, but for what it has been asked with.
            List<Dictionary<ISymbol, ITypeSymbol>> New(MadeUse use)
            {
                var sets = use.Within.Select(w => given.TryGetValue(w.Of, out var known) ? known.Sets : new List<ITypeSymbol[]>()).ToList();
                var size = sets.Count == 0 ? 1 : sets.Sum(s => s.Count);
                var maps = new List<Dictionary<ISymbol, ITypeSymbol>>();
                if (size == use.Done) return maps;
                if (sets.Count == 1) sets[0] = sets[0].Skip(use.Done).ToList();
                use.Done = size;
                maps.Add(new(SymbolEqualityComparer.Default));
                for (var i = 0; i < sets.Count; i++)
                    maps = maps.SelectMany(map => sets[i].Select(set =>
                    {
                        var more = new Dictionary<ISymbol, ITypeSymbol>(map, SymbolEqualityComparer.Default);
                        for (var k = 0; k < set.Length; k++) more[use.Within[i].Types[k]] = set[k];
                        return more;
                    })).ToList();
                return maps;
            }
        }

        private sealed class MadeUse
        {
            public MadeUse(ISymbol of, ITypeSymbol[] types, List<(ISymbol Of, List<ITypeParameterSymbol> Types)> within) => (Of, Types, Within) = (of, types, within);

            public readonly ISymbol Of;
            public readonly ITypeSymbol[] Types;
            public readonly List<(ISymbol Of, List<ITypeParameterSymbol> Types)> Within;
            public int Done; // (how many of the sets around it were taken)
        }

        // One type, whatever a tuple's names are.
        private bool Same(ITypeSymbol a, ITypeSymbol b) => SymbolEqualityComparer.Default.Equals(a, b) || _compilation.ClassifyConversion(a, b).IsIdentity;

        // Whether a type is another, derives from it or implements it: an IOut<Dog> is an IOut<Animal> too (out T).
        private bool Is(INamedTypeSymbol x, INamedTypeSymbol of) => Bases(x).Concat(x.AllInterfaces).Any(b => Seen(b, of));

        private bool Seen(INamedTypeSymbol b, INamedTypeSymbol of) => SymbolEqualityComparer.Default.Equals(b, of)
            || SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, of.OriginalDefinition) && _compilation.ClassifyConversion(b, of) is var c && (c.IsIdentity || of.TypeKind == TypeKind.Interface && c is { IsImplicit: true, IsReference: true });

        // What a type has for an interface's member, seen as that interface or as one it can be (see Seen).
        private ISymbol? Implementation(INamedTypeSymbol t, ISymbol member)
        {
            if (t.FindImplementationForInterfaceMember(member) is { } own) return own;
            return t.AllInterfaces.FirstOrDefault(i => Seen(i, member.ContainingType)) is { } through && through.GetMembers(member.Name).FirstOrDefault(x => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, member.OriginalDefinition)) is { } there
                ? t.FindImplementationForInterfaceMember(there) : null;
        }

        private void NoteMade(INamedTypeSymbol t)
        {
            if (t.IsGenericType && Closed(t) is INamedTypeSymbol closed && !Open(closed) && Depth(closed) <= 10) _made[OfTypes(closed)] = closed;
        }

        private static bool Open(ITypeSymbol t) => t is ITypeParameterSymbol || t is IArrayTypeSymbol a && Open(a.ElementType) || t is INamedTypeSymbol n && (n.TypeArguments.Any(Open) || n.ContainingType is { } outer && Open(outer));

        // A type as another compilation of the same project has it.
        private static ITypeSymbol In(Compilation compilation, ITypeSymbol t)
        {
            if (t is IArrayTypeSymbol a) return compilation.CreateArrayTypeSymbol(In(compilation, a.ElementType), a.Rank);
            if (t is not INamedTypeSymbol n || n.IsAnonymousType) return t;
            if (n.IsTupleType && n.TupleElements.Length > 1) return compilation.CreateTupleTypeSymbol(System.Collections.Immutable.ImmutableArray.CreateRange(n.TupleElements.Select(e => In(compilation, e.Type))), System.Collections.Immutable.ImmutableArray.CreateRange(n.TupleElements.Select(e => (string?)e.Name)));
            var there = n.ContainingType is { IsGenericType: true } outer ? ((INamedTypeSymbol)In(compilation, outer)).GetTypeMembers(n.Name, n.Arity).FirstOrDefault() : compilation.GetTypeByMetadataName(FullMetadataName(n.OriginalDefinition));
            return there is null ? t : n.Arity == 0 ? there : there.Construct(n.TypeArguments.Select(x => In(compilation, x)).ToArray());
        }

        // Whether an object of this type says which it is: a class (or record) that derives from another, that another derives
        // from, or that implements an interface of the app's. Others are only ever what their static type says.
        private bool IsTagged(INamedTypeSymbol t) => (t.TypeKind == TypeKind.Class || t.TypeKind == TypeKind.Struct && !IsTuple(t)) && !t.IsAnonymousType && IsDto(t)
            && (_varied.ContainsKey(Tag(t)) || t.IsValueType ? _varied.ContainsKey(Tag(t)) || TestedFor(t) || t.AllInterfaces.Any(IsAppCode) : TestedFor(t) || t.AllInterfaces.Any(i => i.Arity == 0 && OfFramework(i)) || DtoBase(t) is not null || t.AllInterfaces.Any(IsAppCode) || Below(t, _ => true));

        private string AsTagged(INamedTypeSymbol t, string code)
        {
            if (!IsTagged(t)) return code;
            NoteMade(t);
            return "$as(" + Str(Tag(t)) + ", " + code + ")";
        }

        // The types an object seen as t can be: t and those deriving from it, or that implement it.
        private List<INamedTypeSymbol> Tagged(INamedTypeSymbol t)
        {
            IEnumerable<INamedTypeSymbol> found;
            var varies = t.TypeKind == TypeKind.Interface && t.OriginalDefinition.TypeParameters.Any(p => p.Variance != VarianceKind.None);
            if (t.IsGenericType && Closed(t) is INamedTypeSymbol closed)
                found = (t.TypeKind == TypeKind.Interface ? Enumerable.Empty<INamedTypeSymbol>() : new[] { closed })
                    .Concat(AppTypes().Where(x => Bases(x).Skip(1).Concat(x.AllInterfaces).Any(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, closed.OriginalDefinition)))
                        .SelectMany(x => Open(x) ? !varies && As(x, closed) is { } one ? new[] { one } : Made(x).Where(y => Is(y, closed)) : Is(x, closed) ? new[] { x } : Enumerable.Empty<INamedTypeSymbol>()).Where(x => !SymbolEqualityComparer.Default.Equals(x, closed)));
            else if (t.TypeKind == TypeKind.Interface)
                found = AppTypes().Where(x => x.AllInterfaces.Contains(t, SymbolEqualityComparer.Default)).SelectMany(Each);
            else
            {
                Below(t, _ => false); // (fills _derived)
                found = new[] { t }.Concat(_derived.TryGetValue(t, out var below) ? below.SelectMany(Each) : Enumerable.Empty<INamedTypeSymbol>());
            }
            // (A class that implements a [Remote] interface is the server's: none is made in the browser. Its clients may be here.)
            if (t.TypeKind == TypeKind.Interface)
                found = found.Where(x => !x.AllInterfaces.Any(IsRemoteInterface)).Concat(RemoteClients().Where(c => Is(c, (INamedTypeSymbol)Closed(t))));
            return found.GroupBy(OfTypes, StringComparer.Ordinal).Select(g => g.First()).ToList();

            IEnumerable<INamedTypeSymbol> Each(INamedTypeSymbol x) => Open(x) ? x.IsAbstract ? Enumerable.Empty<INamedTypeSymbol>() : Made(x) : new[] { x };
        }

        // A type that derives from (or implements) a closed generic one, itself closed: Repo<T> : IRepo<T> as an IRepo<int> is
        // Repo<int>. Null when it doesn't.
        private INamedTypeSymbol? As(INamedTypeSymbol x, INamedTypeSymbol closed)
        {
            foreach (var b in Bases(x).Skip(1).Concat(x.AllInterfaces).Where(b => SymbolEqualityComparer.Default.Equals(b.OriginalDefinition, closed.OriginalDefinition)))
            {
                var made = x;
                if (x.Arity > 0)
                {
                    var given = x.TypeParameters.Select(p => Enumerable.Range(0, b.Arity).Where(i => SymbolEqualityComparer.Default.Equals(b.TypeArguments[i], p)).Select(i => closed.TypeArguments[i]).FirstOrDefault()).ToArray();
                    if (given.Any(g => g is null)) continue;
                    made = x.Construct(given!);
                }
                if (Bases(made).Concat(made.AllInterfaces).Any(i => Same(i, closed))) return made;
            }
            return null;
        }

        // The types that derive from another or implement an interface, in this compilation and what it references (but .NET). A
        // compiled assembly's are looked up once: its symbol is the same for every keystroke.
        private List<INamedTypeSymbol> AppTypes() => _appTypes ??= new[] { _compilation.Assembly }.Concat(_compilation.SourceModule.ReferencedAssemblySymbols.Where(IsAppAssembly))
            .SelectMany((a, i) => AssemblyTypes.GetValue(a, x => AllTypes(x.GlobalNamespace).Where(t => t.CanBeReferencedByName && t.TypeKind is TypeKind.Class or TypeKind.Struct && (t.Interfaces.Length > 0 || t.BaseType is { SpecialType: SpecialType.None })).ToList())
                // (One whose code is here too is that one: see ClientSources.)
                .Where(t => i == 0 || _compilation.Assembly.GetTypeByMetadataName(MetadataName(t)) is not { } here || ClientSources.ProjectOf(here.DeclaringSyntaxReferences[0].SyntaxTree) is null))
            // (Of those whose code is here, what the browser's code names: an interface may have a class of the server's too. An exception may come from there.)
            .Where(t => Source(t).Length == 0 || IsException(t) || WrittenAgain(t) || InTheBrowser().Contains(MetadataName(t))).ToList();

        internal static bool IsAppAssembly(IAssemblySymbol a) => !a.Name.StartsWith("System", StringComparison.Ordinal) && !a.Name.StartsWith("Microsoft", StringComparison.Ordinal) && a.Name is not ("mscorlib" or "netstandard");

        private List<INamedTypeSymbol>? _appTypes;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IAssemblySymbol, List<INamedTypeSymbol>> AssemblyTypes = new();

        // Whether a value (code) is a T (and not null), as JavaScript code; null, with why, when its type can't be told.
        private string? TypeTest(string code, ITypeSymbol? input, ITypeSymbol to, out string? why)
        {
            why = null;
            to = Closed(to);
            input = input is null ? null : Closed(input);
            if (input is not null && (SymbolEqualityComparer.Default.Equals(to.WithNullableAnnotation(NullableAnnotation.NotAnnotated), input.WithNullableAnnotation(NullableAnnotation.NotAnnotated))
                                      || SymbolEqualityComparer.Default.Equals(to, Underlying(input)))) return code + " != null";
            // (Any value of a type that derives from T is one.)
            if (input is INamedTypeSymbol { TypeKind: TypeKind.Class } && !Untyped(input) && _compilation.ClassifyConversion(input, to) is { IsReference: true, IsImplicit: true }) return code + " != null";
            // (Anything may be held as an object: only an error says which exception it is.)
            if (IsException(to)) return IsObject(input) ? "($e => $e instanceof Error && " + ExceptionTest("$e", to) + ")(" + code + ")" : ExceptionTest(code, to);
            if (OfFramework(to)) return FrameworkTest(code, input, (INamedTypeSymbol)to);
            // A value's own type is known: T x; x is int, in code written out for each T.
            if (input is { IsValueType: true } && to.TypeKind != TypeKind.Interface) return "(" + code + ", " + (_compilation.ClassifyConversion(input, to).IsBoxing ? "true" : "false") + ")";
            if ((IsObject(input) || input is not null && OfFramework(input)) && IsString(to)) return "typeof " + code + " === \"string\"";
            if (IsObject(input) && to is { IsValueType: true } && Underlying(to) is { } boxed && !(boxed is INamedTypeSymbol { TypeKind: TypeKind.Struct } own && IsAppCode(own) && IsDto(own)))
                return "$isa(" + code + ", [" + Str(ClrTypeName(boxed)) + "])";
            // (A collection held as object says which it is. One whose items .NET takes for others' says it isn't known here.)
            if (IsObject(input) && Gathers(to))
            {
                AskHeld();
                bool Text(ITypeSymbol? s) => s is not null && IsString(s);
                var fits = _boxed.Where(b => b.Value is not INamedTypeSymbol { IsAnonymousType: true } && _compilation.ClassifyConversion(b.Value, to) is { IsImplicit: true } c && (c.IsReference || c.IsIdentity)).ToList();
                if (fits.All(b => Gathers(b.Value)))
                {
                    bool Alike(ITypeSymbol t) => ElementType(t) is var one && ElementType(to) is var other && (SymbolEqualityComparer.Default.Equals(one, other) || Text(one)) || t is INamedTypeSymbol { TypeArguments.Length: 2 };
                    return "$isc(" + code + ", [" + string.Join(", ", fits.Where(b => Alike(b.Value) && !Gathered(b.Value)).Select(b => Str(b.Key))) + "], [" + string.Join(", ", fits.Where(b => !Alike(b.Value)).Select(b => Str(b.Key))) + "], "
                        + (_compilation.ClassifyConversion(_compilation.GetSpecialType(SpecialType.System_String), to) is { IsImplicit: true, IsReference: true } ? "true" : "false") + ")";
                }
            }
            if (to is INamedTypeSymbol n && IsAppCode(n) && (n.TypeKind == TypeKind.Interface || IsDto(n)) && Tagged(n).Where(t => !t.IsAbstract || t.TypeKind == TypeKind.Interface).ToList() is { Count: > 0 } types && types.All(t => t.TypeKind == TypeKind.Interface || IsTagged(t)))
            {
                NoteKinds(n, types);
                return "$isa(" + (types.Any(t => t.TypeKind == TypeKind.Interface) ? "$client(" + code + ")" : code) + ", [" + string.Join(", ", types.Select(t => Str(Tag(t)))) + "])";
            }
            // (A T that stands for a type that's never the other: x is int, where T is string.)
            if (input is not null && !Untyped(input) && input is not ITypeParameterSymbol && !_compilation.ClassifyConversion(input, to).Exists) return "(" + code + ", false)";
            why = to is INamedTypeSymbol { TypeKind: TypeKind.Interface } unmade && IsAppCode(unmade) ? $"nothing that the browser's code makes implements '{unmade.Name}', so an object can't say whether it does; make one here, or ask for a property of your base class"
                : to is INamedTypeSymbol { TypeKind: TypeKind.Interface } theirs && !IsAppCode(theirs) && !Gathers(to) ? $"a value here says which type it is, not that it's an '{to.Name}': ask for the types themselves, value is int or double or DateTime"
                : "type tests work between your classes and records that derive from one another (or implement an interface of yours), and on exceptions: another JavaScript value doesn't carry its .NET type";
            return null;
        }

        // An interface of .NET's that says what a value can do (IFormattable, IComparable, IDisposable, IEnumerable), or Enum and ValueType.
        private static bool OfFramework(ITypeSymbol t) => t is INamedTypeSymbol n && !IsAppCode(n) && !Gathers(n) && (n.SpecialType is SpecialType.System_Enum or SpecialType.System_ValueType || n.TypeKind == TypeKind.Interface
            && n.ContainingNamespace.ToDisplayString() is "System" or "System.Collections" or "System.Numerics" && n.Name is not ("IServiceProvider" or "IObservable" or "IObserver" or "IProgress" or "IAsyncResult"));

        // Whether a value is one: its own type says so, or it's asked which of those that are it is.
        private string FrameworkTest(string code, ITypeSymbol? input, INamedTypeSymbol to)
        {
            if (input is not null && !Untyped(input) && (Fits(Underlying(input)!, to) || input.IsValueType || input.IsSealed)) return Fits(Underlying(input)!, to) ? "(" + code + ") != null" : "(" + code + ", false)";
            var names = BoxedTypes.Select(n => _compilation.GetTypeByMetadataName(n)).OfType<INamedTypeSymbol>().Where(t => Fits(t, to)).Select(t => t.ToDisplayString(ClrNames)).Concat(Fitting(to).Select(b => b.Key)).Distinct().ToList();
            if (input is not null && !IsObject(input) && input.TypeKind != TypeKind.Interface) names.RemoveAll(BoxedTypes.Contains); // (a Shape is no int)
            var enums = _compilation.GetSpecialType(SpecialType.System_Enum) is var all && (Fits(all, to) || SymbolEqualityComparer.Default.Equals(all, to));
            var tuples = to.TypeArguments.Length == 0 && _compilation.GetTypeByMetadataName("System.ValueTuple`2") is { } two && Fits(two, to);
            var ends = to.ToDisplayString() switch { "System.IDisposable" => "$end", "System.IAsyncDisposable" => "$endAsync", _ => null };
            if (ends is not null && Fitting(to).Values.OfType<INamedTypeSymbol>().FirstOrDefault(Fetchable) is { } far) return Error(_model.SyntaxTree.GetRoot(_ct), $"'{far.Name}' {NotRecordedThere}");
            return "(($o) => $o != null && (" + (enums ? "($bv in Object($o) && $o.u !== $o[$ty]) || " : "") + (tuples ? "$clr($o)?.startsWith(\"System.ValueTuple`\") || " : "") + (ends is null ? "" : "$o." + ends + " !== void 0 || ")
                + "$isc($o, [" + string.Join(", ", names.Select(Str)) + "], [], " + (Fits(_compilation.GetSpecialType(SpecialType.System_String), to) ? "true" : "false") + ", " + (ends is not null || to.SpecialType == SpecialType.System_Collections_IEnumerable ? "1" : to.ContainingNamespace?.ToDisplayString() == "System.Collections" ? "0" : "2") + ")))(" + code + ")";
        }

        private bool Fits(ITypeSymbol t, INamedTypeSymbol to) => _compilation.ClassifyConversion(Genuine(t), to) is { IsImplicit: true, IsUserDefined: false } or { IsBoxing: true };

        // .NET's own type for one that's written again here, which may not say all that .NET's is.
        private ITypeSymbol Genuine(ITypeSymbol t) => t is INamedTypeSymbol { IsTupleType: false } again && WrittenAgain(again) && _compilation.SourceModule.ReferencedAssemblySymbols.Select(a => a.GetTypeByMetadataName(FullMetadataName(again.OriginalDefinition))).FirstOrDefault(x => x is not null) is { } real
            ? real.Arity == 0 ? real : real.Construct(again.TypeArguments.ToArray()) : t;

        // The types that are one of .NET's interfaces, by the names their objects say: the app's, whatever they're seen as, and what's held as object.
        private Dictionary<string, ITypeSymbol> Fitting(INamedTypeSymbol to)
        {
            AskHeld();
            var found = _boxed.Where(b => b.Value is not INamedTypeSymbol { TypeKind: TypeKind.Enum } && Fits(b.Value, to)).ToDictionary(b => b.Key, b => b.Value, StringComparer.Ordinal);
            if (to.TypeKind != TypeKind.Interface) return found;
            var types = Tagged(to).Concat(AppTypes().Where(t => WrittenAgain(t) && !Open(t) && Fits(t, to))).Where(t => t.TypeKind is TypeKind.Class or TypeKind.Struct && !t.IsAbstract && !Open(t)).ToList();
            NoteKinds(to, types);
            foreach (var t in types) { found[Tag(t)] = t; if (IsException(t)) found[ShortName(MetadataName(t))] = t; }
            return found;
        }

        // A value known only as an object, seen as a plain IEnumerable: each of its items as object, by the collection's own type.
        private string PlainOf(string code, ITypeSymbol to)
        {
            if (to.SpecialType != SpecialType.System_Collections_IEnumerable) return code;
            var node = _model.SyntaxTree.GetRoot(_ct);
            var ways = Fitting((INamedTypeSymbol)to).Where(b => ItemsOf(b.Value) is not null).OrderBy(b => b.Key, StringComparer.Ordinal).ToList()
                .Select(b => (b.Key, Item: Closed(ItemsOf(b.Value)!), b.Value)).Where(b => Held(b.Item, _compilation.ObjectType))
                .Select(b => Str(b.Key) + ": $c => $qSelect(" + Sequenced(b.Value, "$c", node) + ", $v => " + Box("$v", b.Item) + ")").ToList();
            return "(($o) => typeof $o === \"string\" ? $qSelect($chars($o), $v => " + Box("$v", _compilation.GetSpecialType(SpecialType.System_Char)) + ")" + (ways.Count == 0 ? "" : " : $o != null && Object.hasOwn($o, $ty) ? ({ " + string.Join(", ", ways) + " }[$o[$ty]] ?? ($c => $c))($o)") + " : $o)(" + code + ")";
        }

        private static ITypeSymbol? ItemsOf(ITypeSymbol t) => t is IArrayTypeSymbol a ? a.ElementType
            : t.AllInterfaces.Concat(t is INamedTypeSymbol self ? new[] { self } : Array.Empty<INamedTypeSymbol>()).FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0];

        private static bool PlainList(ITypeSymbol to) => to is INamedTypeSymbol { TypeKind: TypeKind.Interface, Arity: 0, Name: "ICollection" or "IList" or "IDictionary" } && to.ContainingNamespace.ToDisplayString() == "System.Collections";

        private static string PlainListReason(ITypeSymbol to) => $"what's in an '{to.Name}' doesn't say its type in the browser; ask for its own type (value is List<int> list), or for an IEnumerable, which gives each item as an object";

        private static readonly SymbolDisplayFormat ClrNames = new(typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

        private static readonly string[] BoxedTypes = { "System.Boolean", "System.Char", "System.SByte", "System.Byte", "System.Int16", "System.UInt16", "System.Int32", "System.UInt32", "System.Int64", "System.UInt64", "System.Single", "System.Double",
            "System.Decimal", "System.DateTime", "System.DateTimeOffset", "System.DateOnly", "System.TimeOnly", "System.TimeSpan", "System.Guid" };

        // System.ArgumentException as the script has it: ArgumentException (it's written at every throw).
        private static string ShortName(string type) => type.StartsWith("System.", StringComparison.Ordinal) && type.IndexOf('.', 7) < 0 ? type.Substring(7) : type;

        // Whether an error is this exception. One of a generic type says which in $g: "ApiException`1[System.Int32]".
        private string ExceptionTest(string code, ITypeSymbol type)
        {
            if (Closed(type) is not INamedTypeSymbol { IsGenericType: true } closed) NoteKinds((INamedTypeSymbol)Closed(type), AppTypes().Where(t => !Open(t) && Is(t, (INamedTypeSymbol)Closed(type))));
            else NoteKinds(closed, AppTypes().Select(x => As(x, closed)).OfType<INamedTypeSymbol>().Append(closed));
            if (Closed(type) is not INamedTypeSymbol { IsGenericType: true } closed2) return "$isx(" + code + ", [" + string.Join(", ", ExceptionTypes(type).Select(ShortName).Select(Str)) + "])";
            var types = new[] { closed2 }.Concat(AppTypes().Select(x => As(x, closed2)).OfType<INamedTypeSymbol>()).Select(t => t.IsGenericType ? GenericError(t) : ShortName(MetadataName(t))).Distinct();
            return "(($e) => [" + string.Join(", ", types.Select(Str)) + "].includes($e?.$g ?? $xt($e)))(" + code + ")";
        }

        private static string GenericError(INamedTypeSymbol t) => MetadataName(t) + "[" + string.Join(",", t.TypeArguments.Select(a => a.ToDisplayString())) + "]";

        // The exceptions a catch of one catches: it and those deriving from it, .NET's and the app's.
        private IEnumerable<string> ExceptionTypes(ITypeSymbol type) =>
            FrameworkExceptions.Where(n => _compilation.GetTypeByMetadataName(n) is { } t && (SymbolEqualityComparer.Default.Equals(t, type) || Bases(t).Any(b => SymbolEqualityComparer.Default.Equals(b, type))))
                .Concat(AppTypes().Where(t => IsException(t) && !(type is INamedTypeSymbol { IsGenericType: true }) && (SymbolEqualityComparer.Default.Equals(t, type) || Bases(t).Any(b => SymbolEqualityComparer.Default.Equals(b, type)))).Select(MetadataName))
                .Concat(new[] { MetadataName((INamedTypeSymbol)type) }).Distinct();

        // Those the script throws itself (see $xt), and the usual ones code throws.
        private static readonly string[] FrameworkExceptions =
        {
            "System.ArgumentException", "System.ArgumentNullException", "System.ArgumentOutOfRangeException", "System.ArithmeticException", "System.DivideByZeroException", "System.OverflowException", "System.FormatException",
            "System.IndexOutOfRangeException", "System.InvalidCastException", "System.InvalidOperationException", "System.NullReferenceException", "System.NotSupportedException", "System.NotImplementedException", "System.ObjectDisposedException",
            "System.Collections.Generic.KeyNotFoundException", "System.TimeoutException", "System.UnauthorizedAccessException", "System.OperationCanceledException", "System.Threading.Tasks.TaskCanceledException", "System.ApplicationException",
            "System.IO.IOException", "System.IO.FileNotFoundException", "System.Net.Http.HttpRequestException", "System.Net.Http.HttpIOException", "System.Text.Json.JsonException", "System.ComponentModel.DataAnnotations.ValidationException", "System.Runtime.CompilerServices.SwitchExpressionException",
            "System.IO.DirectoryNotFoundException", "System.IO.EndOfStreamException", "System.IO.PathTooLongException", "System.IO.DriveNotFoundException", "System.IO.FileLoadException", "System.IO.InvalidDataException",
            "System.Net.WebException", "System.Net.ProtocolViolationException", "System.NotFiniteNumberException", "System.Globalization.CultureNotFoundException", "System.PlatformNotSupportedException", "System.UriFormatException",
            "System.RankException", "System.Diagnostics.UnreachableException", "System.ArrayTypeMismatchException", "System.DuplicateWaitObjectException", "System.MissingMemberException", "System.MissingMethodException", "System.MissingFieldException", "System.Security.SecurityException",
        };

        // e.Message == "x" && retry, retries < 3
        private static bool CantThrow(ExpressionSyntax filter) => filter.DescendantNodesAndSelf().OfType<ExpressionSyntax>().All(n =>
            n is IdentifierNameSyntax or LiteralExpressionSyntax or ParenthesizedExpressionSyntax or PrefixUnaryExpressionSyntax
            || n is BinaryExpressionSyntax && !n.IsKind(SyntaxKind.DivideExpression) && !n.IsKind(SyntaxKind.ModuloExpression)
            || n is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax, Name.Identifier.ValueText: "Message" });

        // try with catches by type or with filters: the first whose type and filter fit; else the error goes on.
        private void Catches(TryStatementSyntax t, Writer w)
        {
            var raw = "$e" + _temp++;
            var error = "$x" + _temp++;
            w.Line($"}} catch ({raw}) {{");
            w.Indent++;
            w.Line($"const {error} = $nre({raw});");
            var named = t.Catches.Select(c => c.Declaration is { } d && _model.GetDeclaredSymbol(d, _ct) is ILocalSymbol local ? local : null).ToList();
            foreach (var local in named.OfType<ILocalSymbol>()) OutName(local, apart: true);
            if (named.Any(l => l is not null)) w.Line("let " + string.Join(", ", named.OfType<ILocalSymbol>().Select(l => LocalName(l) + " = " + error)) + ";");
            if (t.Catches.Select(c => c.Filter?.FilterExpression).OfType<ExpressionSyntax>().SelectMany(f => Outs(f)).ToList() is { Count: > 0 } outs) w.Line(DeclareOuts(outs, apart: true));
            var open = true; // whether an error may still fit none
            for (var i = 0; i < t.Catches.Count; i++)
            {
                var c = t.Catches[i];
                var type = c.Declaration is null ? null : _model.GetTypeInfo(c.Declaration.Type, _ct).Type;
                var any = type is null || type.ToDisplayString() == "System.Exception";
                var tests = new List<string>();
                if (!any) tests.Add(ExceptionTest(error, type!));
                // (A filter that throws doesn't fit: the error it was asked about goes on.)
                if (c.Filter is not null) tests.Add(CantThrow(c.Filter.FilterExpression) ? Wrap(Expr(c.Filter.FilterExpression)) : "(() => { try { return " + Expr(c.Filter.FilterExpression) + "; } catch { return false; } })()");
                w.Line((i == 0 ? "" : "} else ") + (tests.Count == 0 ? i == 0 ? "{" : "{" : "if (" + string.Join(" && ", tests) + ") {"));
                _catches.Push(raw);
                Embedded(c.Block, w);
                _catches.Pop();
                if (tests.Count == 0) { open = false; break; }
            }
            w.Line(open ? "} else throw " + raw + ";" : "}");
            w.Indent--;
        }
    }
}
