using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Blazor.AutoGen.Generator
{
    internal sealed partial class JsTranslator
    {
        // ---------------------------------------------------------------- [Remote] interfaces: a call is the request the .NET client sends

        /// <summary>Whether a value of this type is a [Remote] interface's client. In the browser it's nothing but its calls.</summary>
        public static bool IsRemoteClient(ITypeSymbol? t) => t is INamedTypeSymbol { TypeKind: TypeKind.Interface } i && IsRemoteInterface(i);

        // products.GetAsync(5), with products an IProductService: a fetch of the method's endpoint, its route, query string, body and
        // errors as the generated .NET client's. Null for another call.
        private string? RemoteCall(IMethodSymbol m, IInvocationOperation? operation, InvocationExpressionSyntax inv)
        {
            if (m.IsStatic || m.ReducedFrom is not null || m.ContainingType.TypeKind != TypeKind.Interface || operation is null) return null;
            // (A method the interface inherits is called on the interface.)
            var (receiver, on) = inv.Expression switch
            {
                MemberAccessExpressionSyntax x => (x.Expression, _model.GetTypeInfo(x.Expression, _ct).Type),
                MemberBindingExpressionSyntax => (null, _bindingType),
                _ => ((ExpressionSyntax?)null, (ITypeSymbol?)null),
            };
            if (on is null || Closed(on) is not INamedTypeSymbol service || !IsRemoteClient(service)) return null;
            string? self;
            if (receiver is not null) self = Expr(receiver);
            else (self, _guard) = (_binding, true);
            var args = Arguments(operation, inv);
            // (It may be the client of an interface that derives from this one, which has endpoints of its own.)
            var ways = new List<string>();
            var each = new[] { service }.Concat(RemoteClients().Where(c => !SymbolEqualityComparer.Default.Equals(c, service) && c.AllInterfaces.Contains(service, SymbolEqualityComparer.Default))).ToList();
            foreach (var c in each)
                if (RemoteFunction(c, m, inv) is { } way) ways.Add(each.Count == 1 ? way : Str(Tag(c)) + ": " + way);
                else return "undefined";
            return each.Count == 1 ? "(" + ways[0] + ")(" + string.Join(", ", new[] { self }.Concat(args)) + ")"
                : "$virtual({ " + string.Join(", ", ways) + " }, " + string.Join(", ", new[] { "$client(" + self + ")" }.Concat(args)) + ")";
        }

        // The [Remote] interfaces whose clients a script can be given: those the [ClientOnly] methods take.
        private List<INamedTypeSymbol> RemoteClients() => _remoteClients ??= new[] { _compilation.Assembly }
            .Concat(_compilation.SourceModule.ReferencedAssemblySymbols.Where(a => !a.Name.StartsWith("System", StringComparison.Ordinal) && !a.Name.StartsWith("Microsoft", StringComparison.Ordinal) && a.Name is not ("mscorlib" or "netstandard")))
            .SelectMany(a => RemotesTaken.GetValue(a, x => AllTypes(x.GlobalNamespace).Where(IsClientOnly).SelectMany(t => t.GetMembers().OfType<IMethodSymbol>()).SelectMany(m => m.Parameters).Select(p => p.Type)
                .Where(IsRemoteClient).Select(t => (INamedTypeSymbol)t.WithNullableAnnotation(NullableAnnotation.None)).ToList()))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).ToList();

        private List<INamedTypeSymbol>? _remoteClients;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IAssemblySymbol, List<INamedTypeSymbol>> RemotesTaken = new();

        /// <summary>What a script has for a [Remote] interface's client: its name, as JavaScript.</summary>
        public static string ClientValue(ITypeSymbol service) => "'" + ClrTypeName(service).Replace("\\", "\\\\").Replace("'", "\\'") + "'";

        // The request a [Remote] interface's method is, as a function of the client and the arguments; null when reported.
        private string? RemoteFunction(INamedTypeSymbol service, IMethodSymbol m, SyntaxNode inv)
        {
            var before = _diagnostics.Count;
            var made = RemoteFunctionCore(service, m, inv);
            return _diagnostics.Count > before ? null : made;
        }

        private string RemoteFunctionCore(INamedTypeSymbol service, IMethodSymbol m, SyntaxNode inv)
        {
            var name = $"'{service.Name}.{m.Name}'";
            if (Compiled(service) is not { } declared || RemoteGenerator.Build(declared, false, _ct) is not { HasErrors: false } built) return Error(inv, $"'{service.Name}' has errors of its own (see them)");
            var model = Routes.Finish(built);
            var key = RemoteGenerator.ClientKey(m.OriginalDefinition, m.Name);
            var closedKey = RemoteGenerator.ClientKey(m, m.Name);
            var method = model.Methods.FirstOrDefault(x => x.ClientKey == closedKey) ?? model.Methods.FirstOrDefault(x => x.ClientKey == key);
            if (method is null && !m.IsAbstract) return Error(inv, $"{name} has its code in the interface, which .NET runs without asking the server; for the browser, make it an extension method: static ... {m.Name}(this {service.Name} service, ...)");
            if (method is null) return Error(inv, $"{name} isn't one of the methods the server answers");
            if (method.Excluded) return Error(inv, $"{name} is [Remote(Exclude = true)]: its client is .NET code you wrote; call its endpoint with Http");
            if (!method.IsRemote) return Error(inv, $"{name} isn't [Remote]: only the server can call it");
            if (method.Parameters.Any(p => p.File == "browser")) return Error(inv, $"{name} takes an IBrowserFile, which only Blazor's InputFile gives; take a Stream, and pass the bytes of a file the user picked: new MemoryStream(await element.Files[0].ReadAsync())");
            // (A Stream of ours: see ClientTypes' Streams.)
            var streams = method.StreamResult || method.Parameters.Any(p => p.File is not null) ? _compilation.GetTypeByMetadataName("System.IO.AnswerStream") : null;
            if (streams is null && (method.StreamResult || method.Parameters.Any(p => p.File is not null))) return Error(inv, $"{name} has a stream: 'System.IO.Stream'");
            string Streaming(string way) => OwnMethod(streams!.GetMembers(way).OfType<IMethodSymbol>().First(), inv) ?? "undefined";

            var names = m.Parameters.Select((_, i) => "$" + i).ToList();
            var (query, body, token) = (new List<string>(), new List<string>(), (string?)null);
            var texts = new Dictionary<string, string>(StringComparer.Ordinal);
            var wide = _wide;
            var writesWide = false;
            var inQuery = Routes.InQuery(method.HttpMethod);
            var files = new List<string>();
            for (var i = 0; i < method.Parameters.Count; i++)
            {
                var p = method.Parameters.AsSpan()[i];
                var type = Closed(m.Parameters[i].Type);
                var plain = p.Name.TrimStart('@');
                if (p.IsCancellationToken)
                {
                    token = names[i]; // (none: null)
                }
                else if (p.File is not null) files.Add("[" + Str(plain) + ", " + Streaming("Rest") + "(" + names[i] + ")]");
                else if (p.InRoute) texts[p.Name] = WireText(type, names[i], inv);
                else if (inQuery)
                {
                    var many = p.Query is { Collection.Length: > 0 };
                    // (A nullable collection that's empty says so, unless of strings: see ClientEmitter.EmitQuery.)
                    query.Add("[" + Str(Uri.EscapeDataString(plain)) + ", " + (many ? names[i] + " == null ? null : Array.from(" + names[i] + ", $v => " + WireText(ElementType(Underlying(type)!)!, "$v", inv) + ")" : WireText(type, names[i], inv))
                              + (many && p.Type.EndsWith("?", StringComparison.Ordinal) && p.Query!.Kind != "string" ? ", 1]" : "]"));
                }
                else
                {
                    _wide = false;
                    var writer = JsonWrite(type, inv);
                    writesWide |= _wide;
                    body.Add(Str(plain) + ": " + (writer is null ? names[i] : writer + "(" + names[i] + ")") + " ?? null");
                }
            }
            string? read = null;
            if (method.StreamResult) read = method.FileResult ? "(...$f) => " + Streaming("File") + "(...$f)" : "$f => " + Streaming("Of") + "($f)";
            else if (method.ResultType is not null)
            {
                var result = Closed(((INamedTypeSymbol)m.ReturnType).TypeArguments[0]);
                _wide = false;
                var shape = JsonShape(result, inv);
                var parsed = "$jsonParse($t" + (_wide ? ", $raw)" : ")");
                read = "$t => " + (shape is null ? parsed : "(" + shape + ")(" + parsed + ", \"$\")");
            }
            _wide = wide;
            var url = RemotePath(method.Route, method.Parameters, texts) + (query.Count > 0 ? " + $query([" + string.Join(", ", query) + "])" : "");
            // (The arguments are read here, once and in order; what can't be sent of them fails the task, as in .NET.)
            var parts = new List<string?>
            {
                Str(model.RouteName + "." + method.Name), Str(method.HttpMethod), "() => " + url,
                inQuery ? "null" : "() => " + (files.Count > 0 ? "$form([" + string.Join(", ", files) + "], " : "") + (writesWide ? "$stringify" : "JSON.stringify") + "({ " + string.Join(", ", body) + " })" + (files.Count > 0 ? ")" : ""),
                RemoteExceptions(inv), read ?? "null", token,
            };
            if (token is null) parts.RemoveAt(parts.Count - 1);
            return "(" + string.Join(", ", new[] { "$s" }.Concat(names)) + ") => ($self($s), " + (method.Kind == ReturnKind.AsyncEnumerable ? "$remoteItems(" : method.StreamResult ? "$remoteBytes(" + (method.FileResult ? "true, " : "false, ") : "$remote(") + string.Join(", ", parts) + ")" + ")";
        }

        // The interface as its own project compiled it: its routes come from that project's name rules (RemoteConvention).
        private INamedTypeSymbol? Compiled(INamedTypeSymbol service)
        {
            if (service.DeclaringSyntaxReferences.FirstOrDefault() is not { } code || ClientSources.ProjectOf(code.SyntaxTree) is not { } project) return service;
            return _compilation.References.Select(r => _compilation.GetAssemblyOrModuleSymbol(r)).OfType<IAssemblySymbol>().Where(a => a.Name == project)
                .Select(a => a.GetTypeByMetadataName(FullMetadataName(service))).FirstOrDefault(t => t is not null);
        }

        private static string FullMetadataName(INamedTypeSymbol t) =>
            t.ContainingType is { } outer ? FullMetadataName(outer) + "+" + t.MetadataName
            : t.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() + "." + t.MetadataName : t.MetadataName;

        // A value as the text of a route or a query string (see ClientEmitter.Format); null of a null.
        private string WireText(ITypeSymbol type, string value, SyntaxNode node)
        {
            var t = Underlying(type)!;
            string text;
            if (IsString(t) || IsChar(t) || t.ToDisplayString() == "System.Guid") return value;
            if (t.TypeKind == TypeKind.Enum)
            {
                var (write, why) = TextOf(t);
                if (write is null) return Error(node, why!);
                text = write + "(" + value + ")";
            }
            else if (IsBool(t)) text = "String(" + value + ")";
            else if (IsTime(t)) text = TimeText(TimeOf(t), value, TimeOf(t) == Time.Span ? "\"\"" : "\"O\"", "true");
            else if (IsNumeric(t) || IsWide(t)) text = NumberText(t) + "(" + value + ", true)";
            else return Error(node, $"'{t.ToDisplayString()}' can't be sent from the browser in a route or a query string");
            return IsNullable(type) ? "(" + value + " == null ? null : " + text + ")" : text;
        }

        // The route with its {parameters} filled: "api/orders/" + $segment(...).
        private static string RemotePath(string route, EquatableArray<ParameterModel> parameters, Dictionary<string, string> texts)
        {
            var routed = parameters.Where(p => p.InRoute).ToList();
            var parts = new List<string>();
            var literal = new StringBuilder(ClientEmitter.Relative(route) == route ? "" : "./");
            for (var i = 0; i < route.Length; i++)
            {
                var end = route[i] == '{' ? route.IndexOf('}', i) : -1;
                if (end < 0) { literal.Append(route[i]); continue; }
                if (literal.Length > 0) parts.Add(Str(literal.ToString()));
                literal.Clear();
                var key = route.Substring(i + 1, end - i - 1).Split(':')[0];
                Routes.Match(routed, key, out var p);
                parts.Add("$segment(" + texts[p.Name] + ", " + Str(key) + ")");
                i = end;
            }
            if (literal.Length > 0 || parts.Count == 0) parts.Add(Str(literal.ToString()));
            return string.Join(" + ", parts);
        }

        // The app's [RemoteException] types by the name the server sends, each a function of its message: once for the script.
        private string RemoteExceptions(SyntaxNode node)
        {
            var types = AppTypes().Select(t => (Type: t, Mark: t.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "Blazor.AutoGen.RemoteExceptionAttribute")))
                .Where(x => x.Mark is not null && RemoteGenerator.ReadException(x.Type, x.Mark, false).Problem is null).Select(x => x.Type)
                .GroupBy(t => t.ToDisplayString()).Select(g => g.First()).OrderBy(t => t.ToDisplayString(), StringComparer.Ordinal).ToList();
            if (types.Count == 0) return "null";
            return OwnName("remote exceptions", (name, sb) =>
            {
                sb.Append("  ").Append(name).Append(": {\n");
                foreach (var t in types)
                {
                    var ctor = t.InstanceConstructors.First(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 1 && IsString(c.Parameters[0].Type));
                    // What it starts with is in the script only when code here names it: nothing else can read it. And one that no code
                    // names, whose constructor can't run here, is still that exception, with the message the server sent.
                    var named = NamedHere(t);
                    string Made() => Apart(null, () => MakeException(t, ctor, "$x", node, named));
                    var made = named ? Made() : Tried(t.ToDisplayString(), Made) ?? Typed(MetadataName(t), "new Error($x)");
                    sb.Append("    ").Append(Str(t.ToDisplayString())).Append(": $x => ").Append(made).Append(",\n");
                }
                sb.Append("  },\n");
            });
        }

        // Whether code that runs in the browser names a type, or one it derives from (its own members may read what it holds).
        private bool NamedHere(INamedTypeSymbol type)
        {
            _namedTypes ??= new HashSet<string>(InBrowser().SelectMany(n => n.DescendantNodes().OfType<SimpleNameSyntax>()).Select(n => n.Identifier.ValueText), StringComparer.Ordinal);
            return Bases(type).Where(IsAppCode).Concat(type.AllInterfaces.Where(IsAppCode)).Any(b => _namedTypes.Contains(b.Name))
                || Bases(type).Where(IsAppCode).SelectMany(b => b.GetMembers()).Any(m => m.IsOverride && m.Name is "Message" or "ToString");
        }

        private HashSet<string>? _namedTypes;

        private string MakeException(INamedTypeSymbol type, IMethodSymbol ctor, string message, SyntaxNode node, bool whole)
        {
            if (!whole)
            {
                _messageOnly = true;
                try { return Typed(MetadataName(type), "new Error(" + ExceptionMessage(type, ctor, new[] { message }, new ITypeSymbol?[] { ctor.Parameters[0].Type }, node, 0) + ")"); }
                finally { _messageOnly = false; }
            }
            if (IsDto(type)) return Construct(type, ctor, new[] { message }, node);
            var (outer, sets) = (_exceptionSets, new List<string>());
            _exceptionSets = sets;
            var made = Typed(MetadataName(type), "new Error(" + ExceptionMessage(type, ctor, new[] { message }, new ITypeSymbol?[] { ctor.Parameters[0].Type }, node, 0) + ")");
            _exceptionSets = outer;
            return sets.Count == 0 ? made : "Object.assign(" + made + ", { " + string.Join(", ", sets) + " })";
        }
    }
}
