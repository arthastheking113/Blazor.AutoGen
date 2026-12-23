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

        private void OwnMembers(StringBuilder body)
        {
            do
                while (_ownPending.Count > 0) _ownPending.Dequeue()(body);
            while (TranslateStatics() || _ownPending.Count > 0);
            WriteStatics(body);
        }

        // Whether a data type's member can be a function of this script: it's written in one (not in what a project records for others).
        private bool CanOwn => _class is not null && !_recording;

        // Runs what translates another declaration, with a state of its own.
        private T Apart<T>(string? self, Func<T> translate)
        {
            var saved = (_model, _self, _binding, _bindingType, _guard, _concrete, _outs);
            (_self, _binding, _bindingType, _guard, _concrete) = (self, null, null, false, null);
            _outs = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
            var catches = _catches.ToArray();
            _catches.Clear();
            try { return translate(); }
            finally
            {
                (_model, _self, _binding, _bindingType, _guard, _concrete, _outs) = saved;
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
            if (!CanOwn) return Closing(closed, null, Get) is { } inline ? "(" + inline + ")" : null;
            return OwnName("get " + p.OriginalDefinition.ToDisplayString() + " of " + closed.ToDisplayString(), (name, sb) =>
            {
                if (Closing(closed, null, Get) is { } get) sb.Append("  ").Append(name).Append(": ").Append(get).Append(",\n");
            });
        }

        /// <summary>A computed property's getter for its project to record ("code:Name"), or "!" and why it can't be translated.</summary>
        public static string RecordedComputedScript(IPropertySymbol p, Compilation compilation, System.Threading.CancellationToken ct)
        {
            var t = new JsTranslator(compilation, ct) { _recording = true };
            var node = p.DeclaringSyntaxReferences.Select(r => r.GetSyntax(ct)).First();
            t.Use(node.SyntaxTree);
            string? get;
            try { get = t.GetterFunction(p, node); }
            catch (InsufficientExecutionStackException) { return "!" + TooDeep; }
            if (get is null || t._diagnostics.Count > 0) return "!" + (t._diagnostics.FirstOrDefault()?.Arguments.LastOrDefault() ?? "it can't be translated");
            return JsMinifier.Minify("($this) => (" + get + ")()");
        }

        // ---------------------------------------------------------------- methods and operators

        // A data type's own method, or an operator of it, as a function: of the object first, for an instance's. Null, reported,
        // when it can't be one.
        private string? OwnMethod(IMethodSymbol m, SyntaxNode node)
        {
            m = m.PartialImplementationPart ?? m;
            SyntaxNode? declaration = null;
            BaseParameterListSyntax? list = null;
            BlockSyntax? block = null;
            ExpressionSyntax? expression = null;
            foreach (var d in Source(m).Select(r => r.GetSyntax(_ct)))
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
            if (declaration is null)
            {
                Error(node, Source(m.ContainingType).Length > 0 ? $"'{m.ContainingType.Name}.{m.Name}' is written by the compiler, and isn't translated"
                    : $"'{m.ContainingType.Name}.{m.Name}' is compiled in another project, which doesn't record its data types' methods; put it in a [ClientOnly] class there");
                return null;
            }
            var closed = Closed(m);
            if (CantClose(closed) is { } open) { Error(node, open); return null; }
            m = m.OriginalDefinition;
            // (Where it's asked for, T may stand for something: it's written later, from its own types.)
            return OwnName(closed.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) + (closed.IsGenericMethod ? "<" + string.Join(",", closed.TypeArguments.Select(TypeText)) : ""), (name, sb) => Closing(closed.ContainingType, closed, () => Apart(m.IsStatic ? null : "$this", () =>
            {
                Use(declaration.SyntaxTree);
                foreach (var p in m.Parameters.Where(p => p.Ordinal < list?.Parameters.Count)) CheckType(p.Type, list!.Parameters[p.Ordinal], $"parameter '{p.Name}'");
                var parameters = Parameters(m.Parameters, list);
                var w = new Writer(1);
                w.Line($"{(m.IsAsync ? "async " : "")}{name}({(m.IsStatic ? parameters : parameters.Length == 0 ? "$this" : "$this, " + parameters)}) {{");
                w.Indent++;
                // (.NET runs a struct's iterator and async method on a copy of it.)
                if (m is { IsStatic: false, ContainingType.IsValueType: true } && (m.IsAsync || Yields(block))) w.Line("$this = " + Copy(m.ContainingType, "$this") + ";");
                Body(m, block, expression, w);
                w.Indent--;
                w.Line("},");
                sb.Append(w);
                return true;
            })));
        }

        // obj.Method(args) of a data type (or through an interface it implements): the method the object's own type has. Null when
        // the method isn't a data type's.
        private string? OwnCall(IMethodSymbol m, string? self, List<string> args, SyntaxNode node)
        {
            var type = m.ContainingType;
            if (IsRemote(m) || type.IsStatic || !IsAppCode(type) || !(IsDto(type) || type.TypeKind == TypeKind.Interface && !type.AllInterfaces.Concat(new[] { type }).Any(IsRemoteInterface))) return null;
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
            var atBase = node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax } };
            if (atBase || Overriding(m, node) is not { } table) return OwnMethod(m, node) is { } own ? own + "(" + string.Join(", ", all) + ")" : "undefined";
            return table.Length == 0 ? "undefined" : "$virtual(" + table + ", " + string.Join(", ", all) + ")";
        }

        // names.Select(shop.Price), names.Select(Shop.Tidy): a data type's own method as a function; its object is read (and a struct
        // copied) here, once. Null for another method.
        private string? OwnGroup(IMethodSymbol m, SyntaxNode node)
        {
            if (m.MethodKind != MethodKind.Ordinary || m.ReducedFrom is not null || m.ContainingType.IsStatic || !IsAppCode(m.ContainingType) || !(IsDto(m.ContainingType) || m.ContainingType.TypeKind == TypeKind.Interface)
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
            if (Dispatched(p) || p.ContainingType.TypeKind == TypeKind.Interface) return Error(ea, $"'{p.ContainingType.Name}'s indexer is virtual or an interface's, which isn't supported; write a method");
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
            if (e is ElementAccessExpressionSyntax ea && _model.GetTypeInfo(ea.Expression, _ct).Type is IArrayTypeSymbol) return true;
            return _model.GetSymbolInfo(e, _ct).Symbol switch
            {
                ILocalSymbol { IsUsing: false } or IParameterSymbol { RefKind: RefKind.None or RefKind.Ref or RefKind.Out } => true,
                IFieldSymbol { IsReadOnly: true } fixedField when !(e.FirstAncestorOrSelf<ConstructorDeclarationSyntax>() is { } made && SymbolEqualityComparer.Default.Equals(_model.GetDeclaredSymbol(made, _ct)?.ContainingType, fixedField.ContainingType)) => false,
                IFieldSymbol f => e is not MemberAccessExpressionSyntax ma || f.ContainingType.IsReferenceType || IsPlace(ma.Expression),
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
            var types = Tagged(m.ContainingType).Where(t => !t.IsAbstract).ToList();
            var methods = types.Select(t => (Type: t, Method: open ? t.FindImplementationForInterfaceMember(m.ConstructedFrom) is IMethodSymbol found ? Override(t, found) ?? found : null : Override(t, m.ConstructedFrom))).ToList();
            if (!open && !m.IsAbstract && methods.All(x => SymbolEqualityComparer.Default.Equals(x.Method, m.ConstructedFrom))) return null;
            // (A generic method's, for the same types.)
            if (m.IsGenericMethod) methods = methods.Select(x => (x.Type, x.Method?.ConstructedFrom.Construct(m.TypeArguments.ToArray()))).ToList();
            if (methods.Count == 0) { Error(node, $"no type here has '{m.ContainingType.Name}.{m.Name}'"); return ""; }
            var entries = new List<string>();
            foreach (var (t, method) in methods)
            {
                if (method is null || !IsDto(method.ContainingType) && !(method.ContainingType.TypeKind == TypeKind.Interface && IsAppCode(method.ContainingType) && !method.IsAbstract)) { Error(node, $"'{t.Name}' has '{m.Name}' from .NET code that can't be translated"); return ""; }
                if (OwnMethod(method, node) is not { } own) return "";
                entries.Add(Str(Tag(t)) + ": " + own);
            }
            return "{ " + string.Join(", ", entries) + " }";
        }

        // item.Id, of an interface of the app's: the property of the object's own type.
        private string Through(IPropertySymbol p, string self, bool write, SyntaxNode node)
        {
            if (write) return Error(node, $"'{p.ContainingType.Name}.{p.Name}' can't be set through the interface here; set it on the object's own type");
            var types = Tagged(p.ContainingType).Where(t => !t.IsAbstract).ToList();
            p = (IPropertySymbol)AsClosed(p);
            if (types.Count == 0) return Error(node, $"no type here implements '{p.ContainingType.Name}'");
            if (self[0] == Binding) { _guard = true; self = self.Substring(1); }
            var reads = new List<(string Tag, string Read)>();
            foreach (var t in types)
            {
                if (t.FindImplementationForInterfaceMember(p) is not IPropertySymbol own) return Error(node, $"'{t.Name}' has '{p.Name}' from code that can't be translated");
                if (own.IsVirtual || own.IsAbstract || own.IsOverride)
                    own = Bases(t).SelectMany(b => b.GetMembers(own.Name).OfType<IPropertySymbol>()).FirstOrDefault(x => x.IsOverride) ?? own;
                var read = own.ContainingType.TypeKind != TypeKind.Interface && (IsData(own) || Getter(own)) ? "$o => $o" + Access(own) : Computed(own, node);
                if (read is null) return "undefined";
                reads.Add((Str(Tag(t)), read));
            }
            return reads.All(r => r.Read == reads[0].Read) && reads[0].Read.StartsWith("$o => $o", StringComparison.Ordinal) ? self + reads[0].Read.Substring(8)
                : "$virtual({ " + string.Join(", ", reads.Select(r => r.Tag + ": " + r.Read)) + " }, " + self + ")";
        }

        private static IMethodSymbol? Override(INamedTypeSymbol type, IMethodSymbol m)
        {
            var root = m;
            while (root.OverriddenMethod is { } up) root = up;
            for (INamedTypeSymbol? t = type; t is not null; t = t.BaseType)
                foreach (var x in t.GetMembers(m.Name).OfType<IMethodSymbol>())
                    for (IMethodSymbol? o = x; o is not null; o = o.OverriddenMethod)
                        if (SymbolEqualityComparer.Default.Equals(o.ConstructedFrom, root.ConstructedFrom)) return x;
            return null;
        }

        private bool IsOwnOperator(ISymbol? symbol) =>
            symbol is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } m && IsAppCode(m.ContainingType) && IsDto(m.ContainingType);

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
            return "((" + string.Join(", ", names) + ") => " + none + " ? " + m.Name switch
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

        private static string Tag(INamedTypeSymbol t) => MetadataName(t);

        // Whether an object of this type says which it is: a class (or record) that derives from another, that another derives
        // from, or that implements an interface of the app's. Others are only ever what their static type says.
        private bool IsTagged(INamedTypeSymbol t) => t.TypeKind == TypeKind.Class && !t.IsAnonymousType && IsDto(t)
            && (DtoBase(t) is not null || t.AllInterfaces.Any(IsAppCode) || Below(t, _ => true));

        private string AsTagged(INamedTypeSymbol t, string code) => IsTagged(t) ? "$as(" + Str(Tag(t)) + ", " + code + ")" : code;

        // The types an object seen as t can be: t and those deriving from it, or that implement it.
        private List<INamedTypeSymbol> Tagged(INamedTypeSymbol t)
        {
            if (t.IsGenericType && Closed(t) is INamedTypeSymbol closed)
                return (t.TypeKind == TypeKind.Interface ? Enumerable.Empty<INamedTypeSymbol>() : new[] { closed })
                    .Concat(AppTypes().Select(x => As(x, closed)).OfType<INamedTypeSymbol>().Where(x => !SymbolEqualityComparer.Default.Equals(x, closed))).ToList();
            if (t.TypeKind == TypeKind.Interface)
                return AppTypes().Where(x => x.AllInterfaces.Contains(t, SymbolEqualityComparer.Default)).ToList();
            Below(t, _ => false); // (fills _derived)
            return new[] { t }.Concat(_derived.TryGetValue(t, out var below) ? below : Enumerable.Empty<INamedTypeSymbol>()).ToList();
        }

        // A type that derives from (or implements) a closed generic one, itself closed: Repo<T> : IRepo<T> as an IRepo<int> is
        // Repo<int>. Null when it doesn't.
        private static INamedTypeSymbol? As(INamedTypeSymbol x, INamedTypeSymbol closed)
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
                if (Bases(made).Concat(made.AllInterfaces).Any(i => SymbolEqualityComparer.Default.Equals(i, closed))) return made;
            }
            return null;
        }

        // The types that derive from another or implement an interface, in this compilation and what it references (but .NET). A
        // compiled assembly's are looked up once: its symbol is the same for every keystroke.
        private List<INamedTypeSymbol> AppTypes() => _appTypes ??= new[] { _compilation.Assembly }.Concat(_compilation.SourceModule.ReferencedAssemblySymbols
                .Where(a => !a.Name.StartsWith("System", StringComparison.Ordinal) && !a.Name.StartsWith("Microsoft", StringComparison.Ordinal) && a.Name is not ("mscorlib" or "netstandard")))
            .SelectMany((a, i) => AssemblyTypes.GetValue(a, x => AllTypes(x.GlobalNamespace).Where(t => t.TypeKind is TypeKind.Class or TypeKind.Struct && (t.Interfaces.Length > 0 || t.BaseType is { SpecialType: SpecialType.None })).ToList())
                // (One whose code is here too is that one: see ClientSources.)
                .Where(t => i == 0 || _compilation.Assembly.GetTypeByMetadataName(MetadataName(t)) is not { } here || ClientSources.ProjectOf(here.DeclaringSyntaxReferences[0].SyntaxTree) is null)).ToList();

        private List<INamedTypeSymbol>? _appTypes;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IAssemblySymbol, List<INamedTypeSymbol>> AssemblyTypes = new();

        // Whether a value (code) is a T (and not null), as JavaScript code; null, with why, when its type can't be told.
        private string? TypeTest(string code, ITypeSymbol? input, ITypeSymbol to, out string? why)
        {
            why = null;
            if (input is not null && (SymbolEqualityComparer.Default.Equals(to.WithNullableAnnotation(NullableAnnotation.NotAnnotated), input.WithNullableAnnotation(NullableAnnotation.NotAnnotated))
                                      || SymbolEqualityComparer.Default.Equals(to, Underlying(input)))) return code + " != null";
            // (Any value of a type that derives from T is one.)
            if (input is INamedTypeSymbol { TypeKind: TypeKind.Class } && !Untyped(input) && _compilation.ClassifyConversion(input, to) is { IsReference: true, IsImplicit: true }) return code + " != null";
            if (IsException(to)) return ExceptionTest(code, to);
            if (to is INamedTypeSymbol n && IsAppCode(n) && (n.TypeKind == TypeKind.Interface || IsDto(n)) && Tagged(n) is var types && types.Where(t => !t.IsAbstract).All(IsTagged) && types.Count > 0)
                return "$isa(" + code + ", [" + string.Join(", ", types.Where(t => !t.IsAbstract).Select(t => Str(Tag(t)))) + "])";
            why = "type tests work between your classes and records that derive from one another (or implement an interface of yours), and on exceptions: another JavaScript value doesn't carry its .NET type";
            return null;
        }

        // System.ArgumentException as the script has it: ArgumentException (it's written at every throw).
        private static string ShortName(string type) => type.StartsWith("System.", StringComparison.Ordinal) && type.IndexOf('.', 7) < 0 ? type.Substring(7) : type;

        // Whether an error is this exception. One of a generic type says which in $g: "ApiException`1[System.Int32]".
        private string ExceptionTest(string code, ITypeSymbol type)
        {
            if (Closed(type) is not INamedTypeSymbol { IsGenericType: true } closed) return "$isx(" + code + ", [" + string.Join(", ", ExceptionTypes(type).Select(ShortName).Select(Str)) + "])";
            var types = new[] { closed }.Concat(AppTypes().Select(x => As(x, closed)).OfType<INamedTypeSymbol>()).Select(t => t.IsGenericType ? GenericError(t) : ShortName(MetadataName(t))).Distinct();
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
            "System.IO.IOException", "System.IO.FileNotFoundException", "System.Net.Http.HttpRequestException", "System.Text.Json.JsonException", "System.ComponentModel.DataAnnotations.ValidationException", "System.Runtime.CompilerServices.SwitchExpressionException",
            "System.IO.DirectoryNotFoundException", "System.IO.EndOfStreamException", "System.IO.PathTooLongException", "System.IO.DriveNotFoundException", "System.IO.FileLoadException", "System.IO.InvalidDataException",
            "System.Net.WebException", "System.Net.ProtocolViolationException", "System.NotFiniteNumberException", "System.Globalization.CultureNotFoundException", "System.PlatformNotSupportedException", "System.UriFormatException",
            "System.RankException", "System.ArrayTypeMismatchException", "System.DuplicateWaitObjectException", "System.MissingMemberException", "System.MissingMethodException", "System.MissingFieldException", "System.Security.SecurityException",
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
