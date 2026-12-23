using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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
                var own = name;
                _ownPending.Enqueue(sb => write(own, sb));
            }
            return "$C." + name;
        }

        private void OwnMembers(StringBuilder body)
        {
            while (_ownPending.Count > 0) _ownPending.Dequeue()(body);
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
            if (!CanOwn) return Get() is { } inline ? "(" + inline + ")" : null;
            return OwnName("get " + p.OriginalDefinition.ToDisplayString() + " of " + p.ContainingType.ToDisplayString(), (name, sb) =>
            {
                if (Get() is { } get) sb.Append("  ").Append(name).Append(": ").Append(get).Append(",\n");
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
            var declaration = Source(m).Select(r => r.GetSyntax(_ct)).OfType<BaseMethodDeclarationSyntax>().FirstOrDefault(d => d.Body is not null || d.ExpressionBody is not null);
            if (!CanOwn) { Error(node, NotInBrowser(m)); return null; }
            if (declaration is null || m.IsGenericMethod || m.ContainingType.IsGenericType)
            {
                Error(node, m.IsGenericMethod || m.ContainingType.IsGenericType ? $"'{m.ContainingType.Name}.{m.Name}' is generic, which isn't supported for a data type's method; put it in a [ClientOnly] class"
                    : $"'{m.ContainingType.Name}.{m.Name}' is compiled in another project, which doesn't record its data types' methods; put it in a [ClientOnly] class there");
                return null;
            }
            return OwnName(m.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), (name, sb) => Apart(m.IsStatic ? null : "$this", () =>
            {
                Use(declaration.SyntaxTree);
                foreach (var p in m.Parameters) CheckType(p.Type, declaration.ParameterList.Parameters[p.Ordinal], $"parameter '{p.Name}'");
                var parameters = Parameters(m.Parameters, declaration.ParameterList);
                var w = new Writer(1);
                w.Line($"{(m.IsAsync ? "async " : "")}{name}({(m.IsStatic ? parameters : parameters.Length == 0 ? "$this" : "$this, " + parameters)}) {{");
                w.Indent++;
                Body(m, declaration.Body, declaration.ExpressionBody?.Expression, w);
                w.Indent--;
                w.Line("},");
                sb.Append(w);
                return true;
            }));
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
            var target = type.IsValueType ? self : "$self(" + self + ")";
            var all = new[] { target }.Concat(args);
            if (Overriding(m, node) is not { } table) return OwnMethod(m, node) is { } own ? own + "(" + string.Join(", ", all) + ")" : "undefined";
            return table.Length == 0 ? "undefined" : "$virtual(" + table + ", " + string.Join(", ", all) + ")";
        }

        // { "Circle": $C.$m0, ... }: the method each type has, for one that's overridden (or an interface's). Null when there's only
        // one; "" when reported.
        private string? Overriding(IMethodSymbol m, SyntaxNode node)
        {
            var open = m.ContainingType.TypeKind == TypeKind.Interface;
            if (!open && !(m.IsVirtual || m.IsAbstract || m.IsOverride)) return null;
            var types = Tagged(m.ContainingType).Where(t => !t.IsAbstract).ToList();
            var methods = types.Select(t => (Type: t, Method: open ? t.FindImplementationForInterfaceMember(m) is IMethodSymbol found ? Override(t, found) ?? found : null : Override(t, m))).ToList();
            if (!open && !m.IsAbstract && methods.All(x => SymbolEqualityComparer.Default.Equals(x.Method, m))) return null;
            if (methods.Count == 0) { Error(node, $"no type here has '{m.ContainingType.Name}.{m.Name}'"); return ""; }
            var entries = new List<string>();
            foreach (var (t, method) in methods)
            {
                if (method is null || !IsDto(method.ContainingType)) { Error(node, $"'{t.Name}' has '{m.Name}' from .NET code that can't be translated"); return ""; }
                if (OwnMethod(method, node) is not { } own) return "";
                entries.Add(Str(Tag(t)) + ": " + own);
            }
            return "{ " + string.Join(", ", entries) + " }";
        }

        private static IMethodSymbol? Override(INamedTypeSymbol type, IMethodSymbol m)
        {
            var root = m;
            while (root.OverriddenMethod is { } up) root = up;
            for (INamedTypeSymbol? t = type; t is not null; t = t.BaseType)
                foreach (var x in t.GetMembers(m.Name).OfType<IMethodSymbol>())
                    for (IMethodSymbol? o = x; o is not null; o = o.OverriddenMethod)
                        if (SymbolEqualityComparer.Default.Equals(o, root)) return x;
            return null;
        }

        private bool IsOwnOperator(ISymbol? symbol) =>
            symbol is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } m && IsAppCode(m.ContainingType) && IsDto(m.ContainingType);

        // A user-defined operator or conversion: the function of its operands. Null when it isn't a data type's.
        private string? OwnOperator(ISymbol? symbol, SyntaxNode node, params string[] operands) =>
            IsOwnOperator(symbol) && symbol is IMethodSymbol m ? OwnMethod(m, node) is { } own ? own + "(" + string.Join(", ", operands) + ")" : "undefined" : null;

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
            if (t.TypeKind == TypeKind.Interface)
                return AppTypes().Where(x => x.AllInterfaces.Contains(t, SymbolEqualityComparer.Default)).ToList();
            Below(t, _ => false); // (fills _derived)
            return new[] { t }.Concat(_derived.TryGetValue(t, out var below) ? below : Enumerable.Empty<INamedTypeSymbol>()).ToList();
        }

        // The types that derive from another or implement an interface, in this compilation and what it references (but .NET). A
        // compiled assembly's are looked up once: its symbol is the same for every keystroke.
        private List<INamedTypeSymbol> AppTypes() => _appTypes ??= new[] { _compilation.Assembly }.Concat(_compilation.SourceModule.ReferencedAssemblySymbols
                .Where(a => !a.Name.StartsWith("System", StringComparison.Ordinal) && !a.Name.StartsWith("Microsoft", StringComparison.Ordinal) && a.Name is not ("mscorlib" or "netstandard")))
            .SelectMany(a => AssemblyTypes.GetValue(a, x => AllTypes(x.GlobalNamespace).Where(t => t.TypeKind is TypeKind.Class or TypeKind.Struct && (t.Interfaces.Length > 0 || t.BaseType is { SpecialType: SpecialType.None })).ToList())).ToList();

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
            if (IsException(to)) return "$isx(" + code + ", [" + string.Join(", ", ExceptionTypes(to).Select(ShortName).Select(Str)) + "])";
            if (to is INamedTypeSymbol n && IsAppCode(n) && (n.TypeKind == TypeKind.Interface || IsDto(n)) && Tagged(n) is var types && types.Where(t => !t.IsAbstract).All(IsTagged) && types.Count > 0)
                return "$isa(" + code + ", [" + string.Join(", ", types.Where(t => !t.IsAbstract).Select(t => Str(Tag(t)))) + "])";
            why = "type tests work between your classes and records that derive from one another (or implement an interface of yours), and on exceptions: another JavaScript value doesn't carry its .NET type";
            return null;
        }

        // System.ArgumentException as the script has it: ArgumentException (it's written at every throw).
        private static string ShortName(string type) => type.StartsWith("System.", StringComparison.Ordinal) && type.IndexOf('.', 7) < 0 ? type.Substring(7) : type;

        // The exceptions a catch of one catches: it and those deriving from it, .NET's and the app's.
        private IEnumerable<string> ExceptionTypes(ITypeSymbol type) =>
            FrameworkExceptions.Where(n => _compilation.GetTypeByMetadataName(n) is { } t && (SymbolEqualityComparer.Default.Equals(t, type) || Bases(t).Any(b => SymbolEqualityComparer.Default.Equals(b, type))))
                .Concat(AppTypes().Where(t => IsException(t) && (SymbolEqualityComparer.Default.Equals(t, type) || Bases(t).Any(b => SymbolEqualityComparer.Default.Equals(b, type)))).Select(MetadataName))
                .Concat(new[] { MetadataName((INamedTypeSymbol)type) }).Distinct();

        // Those the script throws itself (see $xt), and the usual ones code throws.
        private static readonly string[] FrameworkExceptions =
        {
            "System.ArgumentException", "System.ArgumentNullException", "System.ArgumentOutOfRangeException", "System.ArithmeticException", "System.DivideByZeroException", "System.OverflowException", "System.FormatException",
            "System.IndexOutOfRangeException", "System.InvalidCastException", "System.InvalidOperationException", "System.NullReferenceException", "System.NotSupportedException", "System.NotImplementedException", "System.ObjectDisposedException",
            "System.Collections.Generic.KeyNotFoundException", "System.TimeoutException", "System.UnauthorizedAccessException", "System.OperationCanceledException", "System.Threading.Tasks.TaskCanceledException", "System.ApplicationException",
            "System.IO.IOException", "System.IO.FileNotFoundException", "System.Net.Http.HttpRequestException", "System.Text.Json.JsonException", "System.ComponentModel.DataAnnotations.ValidationException", "System.Runtime.CompilerServices.SwitchExpressionException",
        };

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
                if (!any) tests.Add("$isx(" + error + ", [" + string.Join(", ", ExceptionTypes(type!).Select(ShortName).Select(Str)) + "])");
                if (c.Filter is not null) tests.Add(Wrap(Expr(c.Filter.FilterExpression)));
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
