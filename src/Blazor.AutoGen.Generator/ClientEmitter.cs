using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Blazor.AutoGen.Generator
{
    internal static class ClientEmitter
    {
        private const string Nl = "\n";

        public static string Emit(IReadOnlyList<InterfaceModel> interfaces, Capabilities caps, IReadOnlyList<ClientClassModel> clients,
            IReadOnlyList<ClientClassModel> stubs, IReadOnlyList<ExceptionModel> exceptions)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Shared.Header);
            sb.AppendLine("#pragma warning disable CS8618 // request fields are always set by the proxy");
            sb.AppendLine("namespace Blazor.AutoGen.Generated");
            sb.AppendLine("{");
            // Helpers only some methods need, emitted only then: the app assembly isn't trimmed, so anything here stays
            // in the WebAssembly download, along with the framework code it uses (multipart, streaming JSON).
            var remote = interfaces.SelectMany(i => i.Methods).Where(m => m.IsRemote).ToList();
            var anyRouted = remote.Any(m => m.Parameters.Any(p => p.InRoute));
            var remoteHttp = Splice(Splice(RemoteHttp, "route-start", anyRouted ? RouteStart : null), "route-rebuild", anyRouted ? RouteRebuild : null);
            var rethrows = exceptions.Count > 0;
            remoteHttp = Splice(Splice(Splice(remoteHttp, "exception-field", rethrows ? ExceptionField : null),
                "exception-info", rethrows ? ExceptionInfo : null), "exception-rebuild", rethrows ? ExceptionRebuild : null);
            sb.Append(remoteHttp);
            if (remote.Any(m => m.Kind == ReturnKind.AsyncEnumerable)) sb.Append(ItemHelpers);
            if (remote.Any(m => m.StreamResult)) sb.Append(Splice(StreamHelpers, "file-owned", remote.Any(m => m.FileResult) ? FileOwned : null));
            if (remote.Any(m => m.FileResult)) sb.Append(FileHelpers);
            if (clients.Count > 0) sb.Append(ClientClassHelpers);
            if (remote.Any(m => m.Parameters.Any(p => p.File is not null))) sb.Append(UploadHelpers);
            if (remote.Any(m => m.Parameters.Any(p => p.InRoute))) sb.Append(RouteHelpers);
            if (remote.Any(m => m.Kind == ReturnKind.AsyncEnumerable && (m.Parameters.Any(p => p.InRoute) || Routes.InQuery(m.HttpMethod) && CanRefuse(m))))
                sb.Append(FailHelpers);
            sb.AppendLine("    }");
            if (rethrows)
                sb.Append($$"""

                    // [RemoteException] types, by the name the server sends. Only these are created: a name is never resolved to a type.
                    [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                    internal static class RemoteExceptions
                    {
                        public static global::System.Exception? Create(string id, string message) => id switch
                        {
            {{string.Concat(exceptions.Select(x => $"                \"{x.Id}\" => new {x.Fqn}(message),{Nl}"))}}                _ => null,
                        };
                    }

            """);
            sb.AppendLine("}");

            // Request types, for the JSON metadata resolver below: (type, metadata method).
            var requestTypes = new List<(string Type, string Info)>();

            foreach (var i in interfaces)
            {
                // The proxy: a generated class, or the app's [RemoteClient] class, which writes the methods the generator
                // leaves out ([Remote(Exclude = true)]) and gets the rest from here.
                var own = clients.FirstOrDefault(c => c.InterfaceFqn == i.Fqn);
                var proxy = own?.Name ?? i.SafeName + "_RemoteClient";
                var proxyFqn = own?.Fqn ?? "global::Blazor.AutoGen.Generated." + proxy;
                var ns = own is null ? "Blazor.AutoGen.Generated" : own.Namespace;
                if (ns.Length > 0) sb.AppendLine($"namespace {ns}\n{{");
                // Generated members have short names (__m0, __R0...): every name is stored in the assembly the
                // browser downloads, once per method. Comments name the method each one belongs to.
                sb.AppendLine(own is null
                    ? $$"""

                        [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                        internal sealed class {{proxy}} : {{i.Fqn}}
                        {
                    """
                    : $$"""

                        partial class {{proxy}} : {{i.Fqn}}
                        {
                            /// <summary>The HttpClient the generated methods use, for the ones you write.</summary>
                            private global::System.Net.Http.HttpClient HttpClient => this.__http.Client;

                            /// <summary>The client's scoped service provider.</summary>
                            private global::System.IServiceProvider Services => this.__http.Services;

                    """);
                sb.AppendLine($$"""
                            private readonly global::Blazor.AutoGen.Generated.RemoteHttp __http;

                            public {{proxy}}(global::Blazor.AutoGen.Generated.RemoteHttp http) { __http = http; }

                            private const string __i = "{{i.RouteName}}";
                    """);

                var n = 0;
                foreach (var m in i.Methods)
                {
                    // The [RemoteClient] class writes this one itself: an excluded method, a server-only one it implements, or a
                    // remote one it shouldn't (BAG026 says so; leaving it out here keeps that the only error).
                    if (own is not null && own.Members.Contains(m.ClientKey))
                    {
                        // Its methods hide others' ('new'): those still need implementing, unless the class does it itself.
                        EmitHidden(sb, m, hidden => own.Members.Contains(hidden + "|" + m.ClientKey));
                        continue;
                    }
                    if (!m.IsRemote)
                    {
                        sb.AppendLine($$"""

                                {{m.RefReturn}}{{m.ReturnType}} {{m.Declaring}}.{{m.Identifier}}{{m.TypeParameters}}({{Shared.Parameters(m)}}){{m.Constraints}} =>
                                    throw new global::System.NotSupportedException("{{i.RouteName}}.{{m.Name}} is not [Remote]; it can only be called on the server.");
                        """);
                        EmitHidden(sb, m);
                        continue;
                    }

                    var payload = Shared.Payload(m).ToList();
                    var inQuery = Routes.InQuery(m.HttpMethod);
                    // What the typed request carries: the query string's parameters, or the body's (JSON fields and files).
                    var sent = payload.Where(p => !p.InRoute).ToList();
                    var files = sent.Where(p => p.File is not null).ToList();
                    var routed = payload.Any(p => p.InRoute);
                    var method = $"__m{n}";
                    var request = $"__R{n}";
                    var query = $"__q{n}";
                    var build = $"__b{n}";
                    var path = $"__p{n}";
                    var content = $"__c{n}";
                    var requestType = inQuery ? "string" : request;
                    var ct = m.Parameters.FirstOrDefault(p => p.IsCancellationToken)?.Name ?? "default";
                    var arguments = payload.Count == 0
                        ? "global::System.Array.Empty<object?>()"
                        : "new object?[] { " + string.Join(", ", payload.Select(p => p.Name)) + " }";
                    string Arg(ParameterModel p) => $"({p.Type})a[{payload.IndexOf(p)}]!";
                    var items = m.Kind == ReturnKind.AsyncEnumerable;
                    var resultType = m.ResultTypeOf is null ? "null"
                        : items ? $"typeof(global::System.Collections.Generic.IAsyncEnumerable<{m.ResultTypeOf}>)"
                        : $"typeof({m.ResultTypeOf})";
                    var names = string.Join(",", payload.Select(p => p.Name.TrimStart('@')));
                    // Body methods build a typed request object; query methods build the query string (no '?').
                    var typed = inQuery
                        ? $"{query}({string.Join(", ", sent.Select(p => p.Name))})"
                        : $"new {request} {{ {string.Join(", ", sent.Select(p => $"{p.Name} = {p.Name}"))} }}";
                    var fromArguments = inQuery
                        ? $"{query}({string.Join(", ", sent.Select(Arg))})"
                        : $"new {request} {{ {string.Join(", ", sent.Select(p => $"{p.Name} = {Arg(p)}"))} }}";
                    // A route's path (into __u) and a query string that can refuse a value (a null string in a collection,
                    // into __s) are built first, so a value that can't be sent faults the returned task instead of
                    // throwing from the call.
                    var uri = routed ? "__u" : $"{method}.Route";
                    var checkedQuery = inQuery && CanRefuse(m);
                    var query0 = typed;
                    if (checkedQuery) typed = "__s";
                    // Fast path (no filters): typed request and typed read, like hand-written code; no boxing, no context.
                    var fast = m switch
                    {
                        { Kind: ReturnKind.AsyncEnumerable } => $"this.__http.ItemsAsync<{requestType}, {m.ResultType}>({method}, {uri}, {typed}, {ct})",
                        { FileResult: true } => $"this.__http.FileAsync<{requestType}, {m.ResultType}>({method}, {uri}, {typed}, {ct})",
                        { StreamResult: true } => $"this.__http.StreamAsync<{requestType}, {m.ResultType}>({method}, {uri}, {typed}, {ct})",
                        { ResultType: null } => $"this.__http.CallAsync({method}, {uri}, {typed}, {ct})",
                        _ => $"this.__http.CallAsync<{requestType}, {m.ResultType}>({method}, {uri}, {typed}, {ct})",
                    };
                    // Filter path: the shared InvokeAsync helpers with the method's descriptor.
                    var filtered = m switch
                    {
                        { Kind: ReturnKind.AsyncEnumerable } => $"this.__http.InvokeItemsAsync<{requestType}, {m.ResultType}>({method}, {arguments}, {ct})",
                        { StreamResult: true } => $"this.__http.InvokeStreamAsync<{requestType}, {m.ResultType}>({method}, {arguments}, {ct})",
                        { ResultType: null } => $"this.__http.InvokeAsync({method}, {arguments}, {ct})",
                        _ => $"this.__http.InvokeAsync<{requestType}, {m.ResultType}>({method}, {arguments}, {ct})",
                    };
                    // The proxy method is not async: it hands back the chosen path's task (or stream of items) directly.
                    string Wrap(string task) => m.Kind switch
                    {
                        ReturnKind.ValueTask => $"new global::System.Threading.Tasks.ValueTask({task})",
                        ReturnKind.ValueTaskOfT => $"new global::System.Threading.Tasks.ValueTask<{m.ResultType}>({task})",
                        _ => task,
                    };
                    var expression = Wrap($"this.__http.HasFilters ? {filtered} : {fast}");
                    // The filter path builds the path and query after the filters ran (they may change the arguments);
                    // the fast path builds them here, and a value that can't be sent is a faulted task.
                    var fail = items ? $"global::Blazor.AutoGen.Generated.RemoteHttp.Fail<{m.ResultType}>(__e)"
                        : m.ResultType is null ? "global::System.Threading.Tasks.Task.FromException(__e)"
                        : $"global::System.Threading.Tasks.Task.FromException<{m.ResultType}>(__e)";
                    var declare = (routed ? " global::System.Uri __u;" : "") + (checkedQuery ? " string __s;" : "");
                    var assign = (routed ? $" __u = new global::System.Uri({path}({string.Join(", ", payload.Where(p => p.InRoute).Select(p => p.Name))}), global::System.UriKind.Relative);" : "")
                                 + (checkedQuery ? $" __s = {query0};" : "");
                    var body = routed || checkedQuery
                        ? $$"""

                                    {
                                        if (this.__http.HasFilters) return {{Wrap(filtered)}};
                                       {{declare}}
                                        try {{{assign}} }
                                        catch (global::System.ArgumentException __e) { return {{Wrap(fail)}}; }
                                        return {{Wrap(fast)}};
                                    }
                            """
                        : $" =>\n            {expression};";
                    // A public method implements the interface method implicitly, so its stored name is just the method
                    // name. Explicit implementation (stored as Namespace.IInterface.Method) only where a public member
                    // with that name could clash.
                    var signature = ImplementImplicitly(m.Name, proxy, own is not null)
                        ? $"public {m.ReturnType} {m.Identifier}({Shared.Parameters(m)})"
                        : $"{m.ReturnType} {m.Declaring}.{m.Identifier}({Shared.Parameters(m)})";

                    // Only what differs from the defaults is passed, to keep each method's descriptor small.
                    var options = new List<string>();
                    if (items) options.Add($"read: static (r, j, c) => global::System.Threading.Tasks.Task.FromResult<object?>(global::Blazor.AutoGen.Generated.RemoteHttp.ReadItems<{m.ResultType}>(r, j, c))");
                    else if (m.StreamResult) options.Add(m.FileResult ? "read: global::Blazor.AutoGen.Generated.RemoteHttp.ReadFile" : "read: global::Blazor.AutoGen.Generated.RemoteHttp.ReadStream");
                    if (routed) options.Add($"path: static a => {path}({string.Join(", ", payload.Where(p => p.InRoute).Select(Arg))})");
                    if (files.Count > 0) options.Add($"content: {content}");
                    if (items || m.StreamResult) options.Add("streams: true");
                    if (m.FileResult) options.Add("anyContent: true");

                    sb.AppendLine($$"""

                            // {{m.Name}}: {{m.HttpMethod}} {{m.Route}}
                            {{signature}}{{body}}

                            private static readonly global::Blazor.AutoGen.Generated.RemoteMethod<{{requestType}}> {{method}} = new(
                                "{{Relative(m.Route)}}", {{Shared.HttpMethod(m.HttpMethod)}}, __i, "{{m.Name}}", "{{names}}",
                                new global::System.Func<object?[], {{requestType}}>({{build}}), {{(inQuery ? "true" : "false")}}, {{resultType}}{{string.Concat(options.Select(o => ", " + o))}});

                            private static {{requestType}} {{build}}(object?[] a) => {{fromArguments}};
                    """);
                    if (!signature.StartsWith("public ")) EmitHidden(sb, m); // implicit covers the hidden ones by itself
                    if (routed)
                        EmitPath(sb, path, m.Route, payload);
                    if (inQuery)
                        EmitQuery(sb, query, sent);
                    else
                    {
                        var json = sent.Where(p => p.File is null).ToList();
                        sb.AppendLine($$"""

                                internal sealed class {{request}}
                                {
                        {{string.Join("\n", sent.Select(p => $"            public {p.Type} {p.Name};"))}}
                                }

                                // JSON metadata written out, so sending the request needs no reflection (NativeAOT, trimming).
                                internal static global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<{{request}}> __j{{n}}(global::System.Text.Json.JsonSerializerOptions o) =>
                                    global::Blazor.AutoGen.Generated.RemoteHttp.Object<{{request}}>(o, null{{string.Concat(json.Select(p => $",\n                global::Blazor.AutoGen.Generated.RemoteHttp.Field<{request}, {p.Type}>(o, \"{p.Name.TrimStart('@')}\", static r => (({request})r).{p.Name})"))}});
                        """);
                        requestTypes.Add(($"{proxyFqn}.{request}", $"{proxyFqn}.__j{n}"));
                        if (files.Count > 0)
                            EmitContent(sb, content, request, files);
                    }
                    n++;
                }
                sb.AppendLine("    }");
                if (ns.Length > 0) sb.AppendLine("}");
            }

            // [RemoteClient] classes that aren't the client while a diagnostic stands (BAG026, or their interface has errors):
            // the properties their own code uses, so that code keeps compiling and the diagnostic is the error to fix.
            sb.Append(Stubs(stubs.Concat(clients.Where(c => !interfaces.Any(i => i.Fqn == c.InterfaceFqn)))));

            // Hands System.Text.Json the metadata of the request types; everything else goes to the app's resolvers.
            sb.AppendLine("namespace Blazor.AutoGen.Generated\n{");
            sb.AppendLine("""

                    [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                    internal sealed class RemoteJson : global::System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver
                    {
                        public global::System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(global::System.Type type, global::System.Text.Json.JsonSerializerOptions options)
                        {
                            if (type == typeof(Problem)) return Problem.Info(options);
                """);
            foreach (var (type, info) in requestTypes)
                sb.AppendLine($"            if (type == typeof({type})) return {info}(options);");
            sb.AppendLine("""
                            return null;
                        }
                    }
                """);
            sb.AppendLine("}");

            // Without a server base address (Blazor Hybrid, plain DI hosts) the HttpClient is a required
            // parameter, so a missing one is a compile error rather than calls to the wrong host.
            var hasDefault = caps.HasServerBaseUri;
            var httpClientParam = hasDefault
                ? "global::System.Func<global::System.IServiceProvider, global::System.Net.Http.HttpClient>? httpClient = null"
                : "global::System.Func<global::System.IServiceProvider, global::System.Net.Http.HttpClient> httpClient";
            var client = hasDefault
                ? "httpClient is not null ? httpClient(sp) : new global::System.Net.Http.HttpClient { BaseAddress = new global::System.Uri(global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Microsoft.AspNetCore.Components.NavigationManager>(sp).BaseUri) }"
                : "httpClient(sp)";
            var httpClientDoc = hasDefault
                ? "Defaults to a client pointed at the app's base address."
                : "Required here: this project has no server base address to default to (for example a Blazor Hybrid app, whose base address is the WebView's own).";

            sb.AppendLine($$"""

                namespace Microsoft.Extensions.DependencyInjection
                {
                    [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                    internal static class BlazorAutoGenClientExtensions
                    {
                        /// <summary>
                        /// Registers an HttpClient proxy for every [Remote] interface. Calls go to the server's
                        /// MapRemoteServices() endpoints through every registered IRemoteCallFilter, in order.
                        /// Existing registrations of an interface are kept.
                        /// </summary>
                        /// <param name="services">The service collection.</param>
                        /// <param name="httpClient">Creates the HttpClient for remote calls, once per scope. Use it for a named
                        /// IHttpClientFactory client, custom handlers, timeouts or another base address.
                        /// {{httpClientDoc}}</param>
                        /// <param name="configureJson">Adjusts the wire JSON options. Make the same changes in the server's AddRemoteServices(o => ...) on o.Json.
                        /// For NativeAOT, or with reflection turned off, add your source-generated context here:
                        /// <c>o => o.TypeInfoResolverChain.Add(AppJsonContext.Default)</c>.</param>
                        public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection AddRemoteClients(
                            this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services,
                            {{httpClientParam}},
                            global::System.Action<global::System.Text.Json.JsonSerializerOptions>? configureJson = null)
                        {
                            // One options instance for the app: System.Text.Json caches per instance and is thread-safe once in use.
                            var json = new global::System.Text.Json.JsonSerializerOptions(global::System.Text.Json.JsonSerializerDefaults.Web);
                            configureJson?.Invoke(json);
                            global::Blazor.AutoGen.Generated.RemoteHttp.Configure(json, new global::Blazor.AutoGen.Generated.RemoteJson());
                            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped(services, sp =>
                                new global::Blazor.AutoGen.Generated.RemoteHttp(
                                    {{client}},
                                    json,
                                    global::System.Linq.Enumerable.ToArray(global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices<global::Blazor.AutoGen.IRemoteCallFilter>(sp)),
                                    sp{{(hasDefault ? ", httpClient is null" : "")}}));
                """);
            foreach (var i in interfaces)
                sb.AppendLine($"            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<{i.Fqn}, {clients.FirstOrDefault(c => c.InterfaceFqn == i.Fqn)?.Fqn ?? $"global::Blazor.AutoGen.Generated.{i.SafeName}_RemoteClient"}>(services);");
            sb.AppendLine("""
                            return services;
                        }
                    }
                }
                """);
            return sb.ToString();
        }

        // A query string that refuses a value: a collection of strings, whose null items can't be sent.
        private static bool CanRefuse(MethodModel m) =>
            m.Parameters.Any(p => !p.InRoute && p.Query is { Kind: "string", Collection.Length: > 0 });

        /// <summary>
        /// Stand-in HttpClient and Services (whichever the class doesn't declare) for [RemoteClient] classes that aren't
        /// the client, so the code written against them compiles and the Blazor.AutoGen error is the one to fix.
        /// </summary>
        public static string Stubs(IEnumerable<ClientClassModel> classes)
        {
            var sb = new StringBuilder();
            foreach (var stub in classes.Where(c => c.CanStub && (c.StubHttpClient || c.StubServices)))
            {
                var error = $"throw new global::System.InvalidOperationException(\"{stub.Name} isn't the generated client: see the Blazor.AutoGen error on it.\")";
                if (stub.Namespace.Length > 0) sb.AppendLine($"namespace {stub.Namespace}\n{{");
                sb.AppendLine($"    partial class {stub.Name}\n    {{");
                if (stub.StubHttpClient) sb.AppendLine($"        private global::System.Net.Http.HttpClient HttpClient => {error};");
                if (stub.StubServices) sb.AppendLine($"        private global::System.IServiceProvider Services => {error};");
                sb.AppendLine("    }");
                if (stub.Namespace.Length > 0) sb.AppendLine("}");
            }
            return sb.ToString();
        }

        // Members an implicit implementation could clash with: object's, the proxy's own, and the generated ones (__...).
        // An explicit implementation covers one interface's declaration: a method the implemented one hides ('new', same
        // signature) is forwarded to it.
        internal static void EmitHidden(StringBuilder sb, MethodModel m, System.Func<string, bool>? skip = null)
        {
            var args = string.Join(", ", m.Parameters.Select(p => (p.Modifier == "ref readonly " ? "in " : p.Modifier) + p.Name));
            var call = m.RefReturn.Length > 0 ? "ref " : "";
            foreach (var hidden in m.Hides)
                if (skip?.Invoke(hidden) != true)
                    sb.AppendLine($"        {m.RefReturn}{m.ReturnType} {hidden}.{m.Identifier}{m.TypeParameters}({Shared.Parameters(m)}){m.Constraints} => {call}(({m.Declaring})this).{m.Identifier}{m.TypeParameters}({args});");
        }

        private static bool ImplementImplicitly(string name, string proxy, bool ownClass) =>
            name is not ("ToString" or "Equals" or "GetHashCode" or "GetType" or "Finalize" or "MemberwiseClone" or "ReferenceEquals")
            && name != proxy && !name.StartsWith("__")
            && !(ownClass && name is "HttpClient" or "Services"); // the [RemoteClient] class's generated properties

        /// <summary>
        /// The path of a route with {parameters}: the literal parts as written, each value formatted like a query value
        /// and escaped as one path segment. A null or empty value, "." or ".." can't be a segment and throws.
        /// </summary>
        // A ':' in the first segment ("books:search", "{id}:cancel") would make the path parse as an absolute URI with
        // that scheme; "./" keeps it relative, and HttpClient drops it when it joins the base address.
        internal static string Relative(string route)
        {
            var slash = route.IndexOf('/');
            var first = System.Text.RegularExpressions.Regex.Replace(slash < 0 ? route : route.Substring(0, slash), @"\{[^}]*\}", "");
            return first.Contains(":") ? "./" + route : route;
        }

        private static void EmitPath(StringBuilder sb, string name, string route, IReadOnlyList<ParameterModel> payload)
        {
            var routed = payload.Where(p => p.InRoute).ToList();
            var parts = new List<string>();
            var literal = new StringBuilder();
            for (var i = 0; i < route.Length; i++)
            {
                var end = route[i] == '{' ? route.IndexOf('}', i) : -1;
                if (end < 0) { literal.Append(route[i]); continue; }
                if (literal.Length > 0) parts.Add($"\"{literal}\"");
                literal.Clear();
                var token = route.Substring(i + 1, end - i - 1);
                var key = token.Split(':')[0];
                Routes.Match(routed, key, out var p);
                var s = p.Scalar!;
                var value = s.Kind == "string" ? p.Name
                    : s.Optional ? $"({p.Name}.HasValue ? {Format(s.Kind, p.Name + ".Value")} : null)"
                    : Format(s.Kind, p.Name);
                parts.Add($"global::Blazor.AutoGen.Generated.RemoteHttp.Segment({value}, \"{key}\")");
                i = end;
            }
            if (literal.Length > 0) parts.Add($"\"{literal}\"");
            if (Relative(route) != route) parts.Insert(0, "\"./\"");
            sb.AppendLine($$"""

                        private static string {{name}}({{string.Join(", ", routed.Select(p => $"{p.Type} {p.Name}"))}}) =>
                            {{string.Join(" + ", parts)}};
                """);
        }

        /// <summary>
        /// A body with files: multipart/form-data with the JSON fields in a part named "json" and one file part per
        /// Stream or IBrowserFile parameter, named after it. A null file is left out.
        /// </summary>
        private static void EmitContent(StringBuilder sb, string name, string request, IReadOnlyList<ParameterModel> files)
        {
            sb.AppendLine($$"""

                        private static global::System.Net.Http.HttpContent {{name}}({{request}} r, global::System.Text.Json.JsonSerializerOptions o)
                        {
                            var c = global::Blazor.AutoGen.Generated.RemoteHttp.Multipart(r, o);
                """);
            foreach (var p in files)
            {
                var key = p.Name.TrimStart('@');
                sb.AppendLine(p.File == "stream"
                    ? $"            if (r.{p.Name} is {{ }} __f_{key}) c.Add(new global::Blazor.AutoGen.Generated.RemoteHttp.StreamPart(__f_{key}), \"{key}\", \"{key}\");"
                    : $"            if (r.{p.Name} is {{ }} __f_{key}) c.Add(global::Blazor.AutoGen.Generated.RemoteHttp.File(__f_{key}.OpenReadStream(__f_{key}.Size), __f_{key}.ContentType, __f_{key}.LastModified), \"{key}\", __f_{key}.Name is {{ Length: > 0 }} __n_{key} ? __n_{key} : \"{key}\");");
            }
            sb.AppendLine("""
                            return c;
                        }
                """);
        }

        /// <summary>
        /// The query string of a GET or DELETE call, without the '?': name=value pairs in parameter order, values
        /// formatted with the invariant culture in a form the server parses back exactly (dates as ISO 8601 "O",
        /// TimeSpan as "c", enums by name). A null value is left out; a collection repeats its name once per item.
        /// </summary>
        private static void EmitQuery(StringBuilder sb, string name, IReadOnlyList<ParameterModel> payload)
        {
            var parameters = string.Join(", ", payload.Select(p => $"{p.Type} {p.Name}"));
            if (payload.Count == 0)
            {
                sb.AppendLine($"\n        private static string {name}() => \"\";");
                return;
            }

            sb.AppendLine($$"""

                        private static string {{name}}({{parameters}})
                        {
                            var __blazorAutoGenQuery = new global::System.Text.StringBuilder();
                """);
            for (var n = 0; n < payload.Count; n++)
            {
                var p = payload[n];
                var q = p.Query!;
                var key = System.Uri.EscapeDataString(p.Name.TrimStart('@'));
                string Append(string value) => $"global::Blazor.AutoGen.Generated.RemoteHttp.Append(__blazorAutoGenQuery, \"{key}\", {value});";
                string statement;
                if (q.Collection.Length > 0)
                {
                    var item = q.Kind == "string"
                        ? $"__blazorAutoGenItem{n} ?? throw new global::System.ArgumentException(\"A null item can't be sent in a query string.\", \"{p.Name.TrimStart('@')}\")"
                        : Format(q.Kind, $"__blazorAutoGenItem{n}");
                    // A nullable collection: null is left out (it arrives as null), and an empty one of values that aren't
                    // strings is sent as one empty value (it arrives empty). Strings can't mark it: "" is an item.
                    statement = p.Type.EndsWith("?") && q.Kind != "string"
                        ? $"if ({p.Name} is not null) {{ var __blazorAutoGenAny{n} = false; foreach (var __blazorAutoGenItem{n} in {p.Name}) {{ __blazorAutoGenAny{n} = true; {Append(item)} }} if (!__blazorAutoGenAny{n}) {Append("\"\"")} }}"
                        : $"if ({p.Name} is not null) foreach (var __blazorAutoGenItem{n} in {p.Name}) {Append(item)}";
                }
                else if (q.Kind == "string")
                    statement = $"if ({p.Name} is not null) {Append(p.Name)}";
                else if (q.Optional)
                    statement = $"if ({p.Name} is {{ }} __blazorAutoGenValue{n}) {Append(Format(q.Kind, $"__blazorAutoGenValue{n}"))}";
                else
                    statement = Append(Format(q.Kind, p.Name));
                sb.AppendLine("            " + statement);
            }
            sb.AppendLine("""
                            return __blazorAutoGenQuery.ToString();
                        }
                """);
        }

        private static string Format(string kind, string value) => kind switch
        {
            "string" => value,
            "bool" => $"({value} ? \"true\" : \"false\")",
            "integer" or "float" => $"{value}.ToString({Shared.Invariant})",
            "datetime" or "datetimeoffset" or "dateonly" or "timeonly" => $"{value}.ToString(\"O\", {Shared.Invariant})",
            "timespan" => $"{value}.ToString(\"c\", {Shared.Invariant})",
            _ => $"{value}.ToString()", // char, Guid ("D"), enum (name, or number when undefined)
        };

        private const string RemoteHttp = """
                // Everything a remote method's calls need that doesn't change between calls, created once per method.
                [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                internal sealed class RemoteMethod<TRequest>
                {
                    public readonly global::System.Uri Route;
                    public readonly global::System.Net.Http.HttpMethod Method;
                    public readonly string InterfaceName;
                    public readonly string Name;
                    public readonly string[] ParameterNames;
                    public readonly global::System.Func<object?[], TRequest> Build; // from the arguments, for the filter path
                    public readonly bool InQuery;                                   // GET, DELETE: Build makes the query string
                    public readonly global::System.Type? ResultType;
                    // Reads a Stream or IAsyncEnumerable result on the filter path, and owns (disposes) the response; null for JSON.
                    public readonly global::System.Func<global::System.Net.Http.HttpResponseMessage, global::System.Text.Json.JsonSerializerOptions, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task<object?>>? Read;
                    public readonly global::System.Func<object?[], string>? Path;   // a route with {parameters}: the path from the arguments
                    public readonly global::System.Func<TRequest, global::System.Text.Json.JsonSerializerOptions, global::System.Net.Http.HttpContent>? Content; // files: multipart
                    public readonly bool Streams;                                   // read the response as it arrives (Stream, IAsyncEnumerable)
                    public readonly bool AnyContent;                                // RemoteFile: any media type is the answer (text/html too)

                    public RemoteMethod(string route, global::System.Net.Http.HttpMethod method, string interfaceName, string name,
                        string parameterNames, global::System.Func<object?[], TRequest> build, bool inQuery, global::System.Type? resultType,
                        global::System.Func<global::System.Net.Http.HttpResponseMessage, global::System.Text.Json.JsonSerializerOptions, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task<object?>>? read = null,
                        global::System.Func<object?[], string>? path = null,
                        global::System.Func<TRequest, global::System.Text.Json.JsonSerializerOptions, global::System.Net.Http.HttpContent>? content = null,
                        bool streams = false, bool anyContent = false)
                    {
                        Route = new global::System.Uri(route, global::System.UriKind.Relative);
                        Method = method;
                        InterfaceName = interfaceName;
                        Name = name;
                        ParameterNames = parameterNames.Length == 0 ? global::System.Array.Empty<string>() : parameterNames.Split(',');
                        Build = build;
                        InQuery = inQuery;
                        ResultType = resultType;
                        Read = read;
                        Path = path;
                        Content = content;
                        Streams = streams;
                        AnyContent = anyContent;
                    }
                }

                // The parts of an RFC 9457 problem details body a failed call's message uses.
                [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                internal sealed class Problem
                {
                    public string? Title;
                    public string? Detail;
                    //@exception-field

                    public static global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<Problem> Info(global::System.Text.Json.JsonSerializerOptions o) =>
                        RemoteHttp.Object<Problem>(o, static () => new Problem(),
                            RemoteHttp.Field<Problem, string?>(o, "title", static p => ((Problem)p).Title, static (p, v) => ((Problem)p).Title = v),
                            RemoteHttp.Field<Problem, string?>(o, "detail", static p => ((Problem)p).Detail, static (p, v) => ((Problem)p).Detail = v)
                            //@exception-info
                            );
                }

                [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                internal sealed class RemoteHttp : global::System.IDisposable
                {
                    private readonly global::System.Net.Http.HttpClient _client;
                    private readonly global::System.Text.Json.JsonSerializerOptions _json;
                    private readonly global::Blazor.AutoGen.IRemoteCallFilter[] _filters;
                    private readonly global::System.IServiceProvider _services;
                    private readonly bool _ownsClient;

                    // What Blazor WebAssembly's SetBrowserResponseStreamingEnabled(true) sets: hand the body over as it arrives.
                    private static readonly global::System.Net.Http.HttpRequestOptionsKey<bool> BrowserStreaming = new("WebAssemblyEnableStreamingResponse");

                    // Sent with every call. A custom header can't be sent cross-site without a CORS preflight, so the endpoints
                    // require it on uploads (multipart/form-data, which a form on another site could also send) and on cross-site
                    // GET and DELETE requests (CSRF).
                    public const string Header = "X-Blazor-AutoGen";

                    public RemoteHttp(global::System.Net.Http.HttpClient client, global::System.Text.Json.JsonSerializerOptions json,
                        global::Blazor.AutoGen.IRemoteCallFilter[] filters, global::System.IServiceProvider services, bool ownsClient = false)
                    {
                        _client = client;
                        _json = json;
                        _filters = filters;
                        _services = services;
                        _ownsClient = ownsClient;
                    }

                    // The default client (no httpClient factory) belongs to the scope; one the app's factory made is the app's.
                    public void Dispose()
                    {
                        if (_ownsClient) _client.Dispose();
                    }

                    public bool HasFilters => _filters.Length != 0;

            """ + Shared.JsonHelpers + """
                    // Fast path, used when no IRemoteCallFilter is registered: one message, typed body, typed read.
                    public async global::System.Threading.Tasks.Task<TResult> CallAsync<TRequest, TResult>(
                        RemoteMethod<TRequest> method, global::System.Uri uri, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = Message(method, uri, request);
                        using var response = await SendAsync(message, false, method.InterfaceName, method.Name, cancellationToken).ConfigureAwait(false);
                        return (await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<TResult>(
                            response.Content, Info<TResult>(_json), cancellationToken).ConfigureAwait(false))!;
                    }

                    public async global::System.Threading.Tasks.Task CallAsync<TRequest>(
                        RemoteMethod<TRequest> method, global::System.Uri uri, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = Message(method, uri, request);
                        using var response = await SendAsync(message, false, method.InterfaceName, method.Name, cancellationToken).ConfigureAwait(false);
                    }

                    // The request: the query string on the URI (GET, DELETE), or a JSON body, or multipart when it has files.
                    private global::System.Net.Http.HttpRequestMessage Message<TRequest>(RemoteMethod<TRequest> method, global::System.Uri? uri, TRequest request)
                    {
                        var message = method.InQuery
                            ? new global::System.Net.Http.HttpRequestMessage(method.Method, uri is null ? null : WithQuery(uri, (string)(object)request!))
                            : new global::System.Net.Http.HttpRequestMessage(method.Method, uri)
                            {
                                Content = method.Content is null
                                    ? global::System.Net.Http.Json.JsonContent.Create(request, Info<TRequest>(_json))
                                    : method.Content(request, _json),
                            };
                        message.Headers.TryAddWithoutValidation(Header, "1");
                        return message;
                    }

                    // Sends, and checks the answer is a success from the endpoint. The caller owns the response.
                    private async global::System.Threading.Tasks.Task<global::System.Net.Http.HttpResponseMessage> SendAsync(global::System.Net.Http.HttpRequestMessage message,
                        bool streams, string interfaceName, string name, global::System.Threading.CancellationToken cancellationToken, bool anyContent = false)
                    {
                        if (streams) message.Options.Set(BrowserStreaming, true);
                        var response = await _client.SendAsync(message,
                            streams ? global::System.Net.Http.HttpCompletionOption.ResponseHeadersRead : global::System.Net.Http.HttpCompletionOption.ResponseContentRead,
                            cancellationToken).ConfigureAwait(false);
                        try
                        {
                            if (!response.IsSuccessStatusCode) throw await FailureAsync(response, interfaceName, name, cancellationToken).ConfigureAwait(false);
                            // A RemoteFile may be any media type, HTML too, but always comes with Content-Disposition: without it, a login or
                            // fallback page answered, as for JSON results.
                            if (!anyContent || response.Content.Headers.ContentDisposition is null) EnsureJson(response, interfaceName, name);
                            return response;
                        }
                        catch
                        {
                            response.Dispose();
                            throw;
                        }
                    }

                    public static void Append(global::System.Text.StringBuilder query, string name, string value)
                    {
                        if (query.Length > 0) query.Append('&');
                        query.Append(name).Append('=').Append(global::System.Uri.EscapeDataString(value));
                    }

                    // Keeps a query a filter may already have put on the URI.
                    private static global::System.Uri WithQuery(global::System.Uri route, string query)
                    {
                        if (query.Length == 0) return route;
                        var original = route.OriginalString;
                        return new global::System.Uri(original + (original.IndexOf('?') < 0 ? "?" : "&") + query, global::System.UriKind.RelativeOrAbsolute);
                    }

                    // A success that is an HTML page (a login or fallback page, a proxy's answer) means the request never reached
                    // its endpoint. Say so, instead of a JsonException about '<' or, for a method without a result, a call that
                    // silently did nothing (the endpoints answer those with an empty 204). Other media types are read as JSON,
                    // as System.Net.Http.Json does.
                    private static void EnsureJson(global::System.Net.Http.HttpResponseMessage response, string interfaceName, string name)
                    {
                        var media = response.Content.Headers.ContentType?.MediaType;
                        if (!string.Equals(media, "text/html", global::System.StringComparison.OrdinalIgnoreCase))
                            return;
                        throw new global::System.Net.Http.HttpRequestException(
                            $"Remote call {interfaceName}.{name} got {(int)response.StatusCode} {response.StatusCode} with {media}, not JSON, so the request probably didn't reach its remote endpoint: a login page, a fallback page or a proxy answered. Check that the server calls MapRemoteServices() and that the HttpClient's BaseAddress points at it.",
                            null, response.StatusCode);
                    }

                    // Only runs when a call failed, so the message costs nothing on success. A problem details body
                    // (RFC 9457, what ASP.NET Core's AddProblemDetails() and the generated endpoints send) adds its
                    // detail, or else its title, to the message.
                    private async global::System.Threading.Tasks.Task<global::System.Exception> FailureAsync(
                        global::System.Net.Http.HttpResponseMessage response, string interfaceName, string name, global::System.Threading.CancellationToken cancellationToken)
                    {
                        var message = $"Remote call {interfaceName}.{name} failed: {(int)response.StatusCode} {response.StatusCode}.";
                        if (string.Equals(response.Content.Headers.ContentType?.MediaType, "application/problem+json", global::System.StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                // Through the serializer the client already uses: JsonDocument would add its own code to the download.
                                var problem = await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<Problem>(response.Content, Info<Problem>(_json), cancellationToken).ConfigureAwait(false);
                                //@exception-rebuild
                                if ((problem?.Detail ?? problem?.Title) is { } detail)
                                    message += " " + (detail.Length > 1000 ? detail.Substring(0, 1000) + "..." : detail);
                            }
                            // An unreadable body never hides the status code: bad JSON or a dropped connection.
                            catch (global::System.Exception e) when (e is not global::System.OperationCanceledException) { }
                        }
                        return new global::System.Net.Http.HttpRequestException(message, null, response.StatusCode);
                    }

                    // The filter path of a method with a result: one shared generic method, not an async helper per proxy
                    // method, which keeps the generated code (and the WebAssembly download) small.
                    public async global::System.Threading.Tasks.Task<TResult> InvokeAsync<TRequest, TResult>(
                        RemoteMethod<TRequest> method, object?[] arguments, global::System.Threading.CancellationToken cancellationToken)
                    {
                        var result = await InvokeAsync(method, arguments, cancellationToken).ConfigureAwait(false);
                        // A filter's own result must fit the method: say which method, not a bare NullReference or InvalidCast.
                        return result is TResult typed ? typed
                            : result is null && default(TResult) is null ? default!
                            : throw new global::System.InvalidOperationException($"A filter returned {result?.GetType().ToString() ?? "null"} for {method.InterfaceName}.{method.Name}, which returns {typeof(TResult)}.");
                    }

                    // Everything here is per call (context, pipeline, messages), so one RemoteHttp serves concurrent calls.
                    // owned collects the responses a Read hands on unread (Stream, IAsyncEnumerable) with what it made of
                    // each, for the caller to dispose.
                    public global::System.Threading.Tasks.Task<object?> InvokeAsync<TRequest>(
                        RemoteMethod<TRequest> method, object?[] arguments, global::System.Threading.CancellationToken cancellationToken,
                        global::System.Collections.Generic.List<(global::System.Net.Http.HttpResponseMessage Response, object? Result)>? owned = null)
                    {
                        var start = method.Route;
                        //@route-start
                        var template = new global::System.Net.Http.HttpRequestMessage(method.Method, start);
                        var context = new global::Blazor.AutoGen.RemoteCallContext(
                            method.InterfaceName, method.Name, method.ParameterNames, arguments, method.ResultType, template, _services, cancellationToken);

                        // Stream arguments where they are now: each send of this call (a filter's retry) starts them there again.
                        var streams = method.Content is null ? null : Streams(arguments);
                        global::Blazor.AutoGen.RemoteCallDelegate pipeline = c => SendAsync(c, method, start, owned, streams);
                        for (var i = _filters.Length - 1; i >= 0; i--)
                        {
                            var filter = _filters[i];
                            var next = pipeline;
                            pipeline = c => filter.InvokeAsync(c, next);
                        }
                        // A filter that throws before its first await fails the returned task, as an async one does, not the call.
                        try { return pipeline(context); }
                        catch (global::System.OperationCanceledException e) { return global::System.Threading.Tasks.Task.FromCanceled<object?>(e.CancellationToken.IsCancellationRequested ? e.CancellationToken : new global::System.Threading.CancellationToken(true)); }
                        catch (global::System.Exception e) { return global::System.Threading.Tasks.Task.FromException<object?>(e); }
                    }

                    // The Stream arguments of an upload, with where each starts (-1: it can't seek).
                    private static (global::System.IO.Stream Stream, long Start)[]? Streams(object?[] arguments)
                    {
                        global::System.Collections.Generic.List<(global::System.IO.Stream, long)>? found = null;
                        foreach (var a in arguments)
                            if (a is global::System.IO.Stream s) (found ??= new()).Add((s, s.CanSeek ? s.Position : -1));
                        return found?.ToArray();
                    }

                    // Before each send: a seekable stream goes back to where the call found it; one that can't seek is sent
                    // once, and sending it again throws, as StreamContent does (-2: sent).
                    private static void Rewind((global::System.IO.Stream Stream, long Start)[] streams, object?[] arguments)
                    {
                        for (var i = 0; i < streams.Length; i++)
                        {
                            if (global::System.Array.IndexOf(arguments, streams[i].Stream) < 0) continue; // a filter replaced it
                            if (streams[i].Start >= 0) streams[i].Stream.Position = streams[i].Start;
                            else if (streams[i].Start == -2) throw new global::System.InvalidOperationException("The stream was already sent and can't be read again.");
                            else streams[i].Start = -2;
                        }
                    }

                    private async global::System.Threading.Tasks.Task<object?> SendAsync<TRequest>(
                        global::Blazor.AutoGen.RemoteCallContext context, RemoteMethod<TRequest> method, global::System.Uri start,
                        global::System.Collections.Generic.List<(global::System.Net.Http.HttpResponseMessage Response, object? Result)>? owned,
                        (global::System.IO.Stream Stream, long Start)[]? streams)
                    {
                        if (streams is not null) Rewind(streams, context.Arguments);
                        // A fresh message per send (copied from the template) so filters can retry. The arguments are
                        // read here, after the filters ran, so a filter's changes to them are what gets sent; route values
                        // too, unless a filter replaced the URI.
                        var template = context.Request;
                        var uri = template.RequestUri;
                        //@route-rebuild
                        using var message = Message(method, uri, method.Build(context.Arguments));
                        message.Method = template.Method;
                        message.Version = template.Version;
                        message.VersionPolicy = template.VersionPolicy;
                        if (template.Headers.NonValidated.Count > 0)
                            foreach (var header in template.Headers)
                                message.Headers.TryAddWithoutValidation(header.Key, header.Value);
                        var options = (global::System.Collections.Generic.IDictionary<string, object?>)template.Options;
                        if (options.Count > 0)
                            foreach (var option in options)
                                ((global::System.Collections.Generic.IDictionary<string, object?>)message.Options)[option.Key] = option.Value;

                        var response = await SendAsync(message, method.Streams, context.InterfaceName, context.MethodName, context.CancellationToken, method.AnyContent).ConfigureAwait(false);
                        if (method.Read is not null)
                        {
                            var result = await method.Read(response, _json, context.CancellationToken).ConfigureAwait(false);
                            if (owned is not null)
                                lock (owned) owned.Add((response, result));
                            return result;
                        }
                        using (response)
                        {
                            if (context.ResultType is null) return null;
                            // The metadata System.Text.Json already has for the type: no reflection, no per-method reader.
                            return await global::System.Text.Json.JsonSerializer.DeserializeAsync(
                                await response.Content.ReadAsStreamAsync(context.CancellationToken).ConfigureAwait(false),
                                _json.GetTypeInfo(context.ResultType), context.CancellationToken).ConfigureAwait(false);
                        }
                    }

            """;

        private const string ItemHelpers = """
                    // IAsyncEnumerable<T>: the request goes out when enumeration starts, and each item is handed over as it arrives.
                    public async global::System.Collections.Generic.IAsyncEnumerable<T> ItemsAsync<TRequest, T>(
                        RemoteMethod<TRequest> method, global::System.Uri uri, TRequest request,
                        [global::System.Runtime.CompilerServices.EnumeratorCancellation] global::System.Threading.CancellationToken cancellationToken = default)
                    {
                        global::System.Net.Http.HttpResponseMessage response;
                        using (var message = Message(method, uri, request))
                            response = await SendAsync(message, true, method.InterfaceName, method.Name, cancellationToken).ConfigureAwait(false);
                        await foreach (var item in global::System.Threading.Tasks.TaskAsyncEnumerableExtensions.ConfigureAwait(ReadItems<T>(response, _json, cancellationToken), false))
                            yield return item;
                    }

                    public static async global::System.Collections.Generic.IAsyncEnumerable<T> ReadItems<T>(global::System.Net.Http.HttpResponseMessage response,
                        global::System.Text.Json.JsonSerializerOptions json, [global::System.Runtime.CompilerServices.EnumeratorCancellation] global::System.Threading.CancellationToken cancellationToken = default)
                    {
                        using (response)
                            await foreach (var item in global::System.Threading.Tasks.TaskAsyncEnumerableExtensions.ConfigureAwait(
                                               global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsAsyncEnumerable<T>(response.Content, Info<T>(json), cancellationToken), false))
                                yield return item!;
                    }

                    // The filter path of IAsyncEnumerable<T>: the filters run when enumeration starts; their result is the items.
                    // Every response the pipeline got is disposed at the end, also one a filter dropped (a retry, a replaced result).
                    public async global::System.Collections.Generic.IAsyncEnumerable<T> InvokeItemsAsync<TRequest, T>(
                        RemoteMethod<TRequest> method, object?[] arguments,
                        [global::System.Runtime.CompilerServices.EnumeratorCancellation] global::System.Threading.CancellationToken cancellationToken = default)
                    {
                        var owned = new global::System.Collections.Generic.List<(global::System.Net.Http.HttpResponseMessage Response, object? Result)>();
                        try
                        {
                            // A filter's null is no items, as the server answers a null sequence.
                            var items = (global::System.Collections.Generic.IAsyncEnumerable<T>?)await InvokeAsync(method, arguments, cancellationToken, owned).ConfigureAwait(false);
                            if (items is null) yield break;
                            await foreach (var item in global::System.Threading.Tasks.TaskAsyncEnumerableExtensions.WithCancellation(items, cancellationToken).ConfigureAwait(false))
                                yield return item;
                        }
                        finally
                        {
                            lock (owned)
                                foreach (var (response, _) in owned) response.Dispose();
                        }
                    }

            """;

        private const string StreamHelpers = """
                    // Task<Stream>: the response body itself. Disposing the stream ends the response.
                    public async global::System.Threading.Tasks.Task<TResult> StreamAsync<TRequest, TResult>(
                        RemoteMethod<TRequest> method, global::System.Uri uri, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = Message(method, uri, request);
                        var response = await SendAsync(message, true, method.InterfaceName, method.Name, cancellationToken).ConfigureAwait(false);
                        return (TResult)(await ReadStream(response, _json, cancellationToken).ConfigureAwait(false))!;
                    }

                    // The filter path of Task<Stream>. A response whose stream isn't the call's result (a filter retried) is
                    // disposed; the result's own stream ends its response. When the result is none of them, a filter wrapped
                    // one (for progress or decompression): with a single response that one is kept; after a retry there's no
                    // telling which, so the wrapper comes back inside an OwningStream that disposes them all with it.
                    public async global::System.Threading.Tasks.Task<TResult> InvokeStreamAsync<TRequest, TResult>(
                        RemoteMethod<TRequest> method, object?[] arguments, global::System.Threading.CancellationToken cancellationToken)
                    {
                        var owned = new global::System.Collections.Generic.List<(global::System.Net.Http.HttpResponseMessage Response, object? Result)>();
                        object? result = null;
                        try
                        {
                            result = await InvokeAsync(method, arguments, cancellationToken, owned).ConfigureAwait(false);
                        }
                        finally
                        {
                            lock (owned)
                            {
                                var keep = owned.FindIndex(o => ReferenceEquals(o.Result, result));
                                if (keep < 0 && result is global::System.IO.Stream wrapper && owned.Count > 0)
                                {
                                    if (owned.Count == 1) keep = 0;
                                    else
                                    {
                                        result = new OwningStream(wrapper, owned.ConvertAll(o => o.Response));
                                        owned.Clear();
                                    }
                                }
                                //@file-owned
                                for (var i = 0; i < owned.Count; i++)
                                    if (i != keep) owned[i].Response.Dispose();
                            }
                        }
                        return (TResult)result!;
                    }

                    // A filter's stream, with the responses it may be reading: they go when it is disposed.
                    public sealed class OwningStream : global::System.IO.Stream
                    {
                        private readonly global::System.IO.Stream _inner;
                        private readonly global::System.Collections.Generic.List<global::System.Net.Http.HttpResponseMessage> _responses;

                        public OwningStream(global::System.IO.Stream inner, global::System.Collections.Generic.List<global::System.Net.Http.HttpResponseMessage> responses)
                        {
                            _inner = inner;
                            _responses = responses;
                        }

                        /// <summary>The stream the filter returned.</summary>
                        public global::System.IO.Stream Inner => _inner;
                        public override bool CanRead => _inner.CanRead;
                        public override bool CanSeek => _inner.CanSeek;
                        public override bool CanWrite => _inner.CanWrite;
                        public override long Length => _inner.Length;
                        public override long Position { get => _inner.Position; set => _inner.Position = value; }
                        public override void Flush() => _inner.Flush();
                        public override global::System.Threading.Tasks.Task FlushAsync(global::System.Threading.CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);
                        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
                        public override int Read(global::System.Span<byte> buffer) => _inner.Read(buffer);
                        public override global::System.Threading.Tasks.Task<int> ReadAsync(byte[] buffer, int offset, int count, global::System.Threading.CancellationToken cancellationToken) => _inner.ReadAsync(buffer, offset, count, cancellationToken);
                        public override global::System.Threading.Tasks.ValueTask<int> ReadAsync(global::System.Memory<byte> buffer, global::System.Threading.CancellationToken cancellationToken = default) => _inner.ReadAsync(buffer, cancellationToken);
                        public override global::System.Threading.Tasks.Task CopyToAsync(global::System.IO.Stream destination, int bufferSize, global::System.Threading.CancellationToken cancellationToken) => _inner.CopyToAsync(destination, bufferSize, cancellationToken);
                        public override long Seek(long offset, global::System.IO.SeekOrigin origin) => _inner.Seek(offset, origin);
                        public override void SetLength(long value) => _inner.SetLength(value);
                        public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);
                        public override void Write(global::System.ReadOnlySpan<byte> buffer) => _inner.Write(buffer);
                        public override global::System.Threading.Tasks.Task WriteAsync(byte[] buffer, int offset, int count, global::System.Threading.CancellationToken cancellationToken) => _inner.WriteAsync(buffer, offset, count, cancellationToken);
                        public override global::System.Threading.Tasks.ValueTask WriteAsync(global::System.ReadOnlyMemory<byte> buffer, global::System.Threading.CancellationToken cancellationToken = default) => _inner.WriteAsync(buffer, cancellationToken);

                        protected override void Dispose(bool disposing)
                        {
                            if (disposing)
                            {
                                _inner.Dispose();
                                foreach (var response in _responses) response.Dispose();
                            }
                            base.Dispose(disposing);
                        }

                        public override async global::System.Threading.Tasks.ValueTask DisposeAsync()
                        {
                            await _inner.DisposeAsync().ConfigureAwait(false);
                            Dispose(true);
                            global::System.GC.SuppressFinalize(this);
                        }
                    }

                    // 204 (the server's answer to a null stream) is null.
                    public static async global::System.Threading.Tasks.Task<object?> ReadStream(global::System.Net.Http.HttpResponseMessage response,
                        global::System.Text.Json.JsonSerializerOptions json, global::System.Threading.CancellationToken cancellationToken)
                    {
                        if (response.StatusCode == global::System.Net.HttpStatusCode.NoContent)
                        {
                            response.Dispose();
                            return null;
                        }
                        try { return await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false); }
                        catch { response.Dispose(); throw; }
                    }

            """;

        // Spliced into RemoteHttp and StreamHelpers at their //@ markers, only for apps whose methods need them: the app
        // assembly isn't trimmed, so whatever is emitted stays in the WebAssembly download.
        private const string RouteStart = """
                                // A route value a path segment can't carry leaves the route template here; SendAsync builds the
                                // path again after the filters ran (they may fix the value), and throws then, in the returned task.
                                if (method.Path is not null)
                                    try { start = new global::System.Uri(method.Path(arguments), global::System.UriKind.Relative); }
                                    catch (global::System.ArgumentException) { }
            """;

        private const string RouteRebuild = """
                                if (method.Path is not null && ReferenceEquals(uri, start))
                                    uri = new global::System.Uri(method.Path(context.Arguments), global::System.UriKind.Relative);
                                // A filter changed the URI (added a query or a prefix, made it absolute...): build the path again from
                                // the arguments as the filters left them, and put it where the first one (or the route template, when
                                // a value couldn't be sent before the filters) is. A value that still can't be sent throws here, so the
                                // template never goes out.
                                else if (method.Path is not null && uri is not null)
                                {
                                    var path = method.Path(context.Arguments);
                                    var text = uri.OriginalString;
                                    var pattern = start.OriginalString;
                                    // "./" (a ':' in the first segment) is gone once a filter makes the URI absolute: look for the rest.
                                    if (pattern.StartsWith("./", global::System.StringComparison.Ordinal) && path.StartsWith("./", global::System.StringComparison.Ordinal))
                                    {
                                        pattern = pattern.Substring(2);
                                        path = path.Substring(2);
                                    }
                                    var at = text.IndexOf(pattern, global::System.StringComparison.Ordinal);
                                    if (at < 0) // escaped on the way ({id} as %7Bid%7D: UriBuilder, AbsoluteUri)
                                    {
                                        pattern = pattern.Replace("{", "%7B").Replace("}", "%7D");
                                        at = text.IndexOf(pattern, global::System.StringComparison.OrdinalIgnoreCase);
                                    }
                                    // Not found at all: the filter replaced the URI with one of its own, which is sent as it is.
                                    if (at >= 0)
                                        uri = new global::System.Uri(text.Substring(0, at) + path + text.Substring(at + pattern.Length), global::System.UriKind.RelativeOrAbsolute);
                                }
            """;

        // A RemoteFile a filter rebuilt around one of several responses' streams (after a retry): they all go with its content.
        private const string FileOwned = """
                                        if (keep < 0 && result is global::Blazor.AutoGen.RemoteFile file && owned.Count > 0)
                                        {
                                            if (owned.Count == 1) keep = 0;
                                            else
                                            {
                                                result = new global::Blazor.AutoGen.RemoteFile(new OwningStream(file.Content, owned.ConvertAll(o => o.Response)), file.FileName, file.ContentType, file.Length);
                                                owned.Clear();
                                            }
                                        }
            """;

        // [RemoteException] support, only for apps that mark exception types.
        private const string ExceptionField = """
                    public string? Exception;
            """;

        private const string ExceptionInfo = """
                            , RemoteHttp.Field<Problem, string?>(o, "exception", static p => ((Problem)p).Exception, static (p, v) => ((Problem)p).Exception = v)
            """;

        private const string ExceptionRebuild = """
                                // A [RemoteException] the service threw: the same type again, with its message.
                                if (problem?.Exception is { } id && RemoteExceptions.Create(id, problem.Detail ?? "") is { } thrown)
                                    return thrown;
            """;

        private static string Splice(string code, string marker, string? replacement) =>
            System.Text.RegularExpressions.Regex.Replace(code, @"[ \t]*//@" + marker + @"\r?\n", replacement is null ? "" : replacement + "\n");

        private const string ClientClassHelpers = """
                    // For the methods a [RemoteClient] class writes itself.
                    public global::System.Net.Http.HttpClient Client => _client;
                    public global::System.IServiceProvider Services => _services;

            """;

        private const string FileHelpers = """
                    // Task<RemoteFile>: the body as the file's stream, with its name and media type. Disposing the file ends the response.
                    public async global::System.Threading.Tasks.Task<TResult> FileAsync<TRequest, TResult>(
                        RemoteMethod<TRequest> method, global::System.Uri uri, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = Message(method, uri, request);
                        var response = await SendAsync(message, true, method.InterfaceName, method.Name, cancellationToken, anyContent: true).ConfigureAwait(false);
                        return (TResult)(await ReadFile(response, _json, cancellationToken).ConfigureAwait(false))!;
                    }

                    // 204 (the server's answer to a null file) is null. The name is Content-Disposition's filename* (UTF-8), else its filename.
                    public static async global::System.Threading.Tasks.Task<object?> ReadFile(global::System.Net.Http.HttpResponseMessage response,
                        global::System.Text.Json.JsonSerializerOptions json, global::System.Threading.CancellationToken cancellationToken)
                    {
                        if (response.StatusCode == global::System.Net.HttpStatusCode.NoContent)
                        {
                            response.Dispose();
                            return null;
                        }
                        try
                        {
                            var headers = response.Content.Headers;
                            var name = headers.ContentDisposition?.FileNameStar ?? headers.ContentDisposition?.FileName;
                            if (name is { Length: > 1 } && name[0] == '"' && name[name.Length - 1] == '"') name = name.Substring(1, name.Length - 2);
                            // A name, never a path: a server (or a proxy) could send "../x" or "C:\x".
                            if (name is not null) name = name.Substring(name.LastIndexOfAny(new[] { '/', '\\', ':' }) + 1) is { Length: > 0 } n && n is not ("." or "..") ? n : null;
                            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                            return new global::Blazor.AutoGen.RemoteFile(stream, name, headers.ContentType?.ToString(), headers.ContentLength);
                        }
                        catch { response.Dispose(); throw; }
                    }

            """;

        private const string UploadHelpers = """
                    // A body with files: the JSON fields in a part named "json", then a part per file.
                    public static global::System.Net.Http.MultipartFormDataContent Multipart<TRequest>(TRequest request, global::System.Text.Json.JsonSerializerOptions json)
                    {
                        var content = new global::System.Net.Http.MultipartFormDataContent();
                        content.Add(global::System.Net.Http.Json.JsonContent.Create(request, Info<TRequest>(json)), "json");
                        return content;
                    }

                    // A Stream argument's part. Unlike StreamContent it leaves the stream open: the caller owns it, as when
                    // the service runs in-process (Blazor Server). A seekable stream is sent from where it was when the
                    // call was made, also when the handler sends the body again (a redirect, an auth challenge); one that
                    // can't seek is sent once, and sending it again throws, as StreamContent does.
                    public sealed class StreamPart : global::System.Net.Http.HttpContent
                    {
                        private readonly global::System.IO.Stream _stream;
                        private readonly long _start;
                        private bool _sent;

                        public StreamPart(global::System.IO.Stream stream)
                        {
                            _stream = stream;
                            _start = stream.CanSeek ? stream.Position : -1;
                        }

                        protected override global::System.Threading.Tasks.Task SerializeToStreamAsync(global::System.IO.Stream stream, global::System.Net.TransportContext? context) =>
                            SerializeToStreamAsync(stream, context, default);

                        protected override global::System.Threading.Tasks.Task SerializeToStreamAsync(global::System.IO.Stream stream, global::System.Net.TransportContext? context, global::System.Threading.CancellationToken cancellationToken)
                        {
                            if (_start >= 0) _stream.Position = _start;
                            else if (_sent) throw new global::System.InvalidOperationException("The stream was already sent and can't be read again.");
                            _sent = true;
                            return _stream.CopyToAsync(stream, cancellationToken);
                        }

                        protected override bool TryComputeLength(out long length)
                        {
                            length = _start >= 0 ? _stream.Length - _start : 0;
                            return _start >= 0;
                        }
                    }

                    // An IBrowserFile's part: its content type and last-modified time travel as the part's headers.
                    public static global::System.Net.Http.StreamContent File(global::System.IO.Stream stream, string? contentType, global::System.DateTimeOffset lastModified)
                    {
                        var part = new global::System.Net.Http.StreamContent(stream);
                        if (global::System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var type)) part.Headers.ContentType = type;
                        part.Headers.LastModified = lastModified;
                        return part;
                    }

            """;

        private const string RouteHelpers = """
                    // One path segment of a route with {parameters}. "." and ".." would move the request to another path, and
                    // ASP.NET Core leaves an escaped '/' (%2F) undecoded in route values, so the server couldn't read it back.
                    public static string Segment(string? value, string name) =>
                        value is null or "" or "." or ".." || value.IndexOf('/') >= 0
                            ? throw new global::System.ArgumentException($"Route value '{name}' can't be null, empty, '.' or '..', or contain '/'; send such values in the query string or body.", name)
                            : global::System.Uri.EscapeDataString(value);

            """;

        private const string FailHelpers = """
                    // A stream of items whose call failed before it was sent: the error comes when enumeration starts.
                    public static async global::System.Collections.Generic.IAsyncEnumerable<T> Fail<T>(global::System.Exception error)
                    {
                        await global::System.Threading.Tasks.Task.CompletedTask.ConfigureAwait(false);
                        global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
                        yield break;
                    }

            """;
    }

    internal static class Shared
    {
        /// <summary>System.Text.Json metadata helpers, emitted into the client's RemoteHttp and the server's extension class.</summary>
        public const string JsonHelpers = """
                    // The generated request types' metadata first, then the app's resolvers. With none (the default), the
                    // reflection-based resolver System.Text.Json would have used, unless the app turned reflection off.
                    [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Only when reflection is on, as System.Text.Json does by default.")]
                    [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Only when reflection is on, as System.Text.Json does by default.")]
                    public static void Configure(global::System.Text.Json.JsonSerializerOptions json, global::System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver generated)
                    {
                        if (json.TypeInfoResolver is null && global::System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault)
                            json.TypeInfoResolver = new global::System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver();
                        json.TypeInfoResolverChain.Insert(0, generated);
                    }

                    public static global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> Info<T>(global::System.Text.Json.JsonSerializerOptions json) =>
                        (global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)json.GetTypeInfo(typeof(T));

                    public static global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> Object<T>(global::System.Text.Json.JsonSerializerOptions options,
                        global::System.Func<T>? create, params global::System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] properties) where T : class =>
                        WithOptionsNumberHandling(global::System.Text.Json.Serialization.Metadata.JsonMetadataServices.CreateObjectInfo<T>(options, new global::System.Text.Json.Serialization.Metadata.JsonObjectInfoValues<T>
                        {
                            ObjectCreator = create,
                            PropertyMetadataInitializer = _ => properties,
                        }));

                    // Metadata services default the type to strict number handling; follow the options instead, as reflection does.
                    private static global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> WithOptionsNumberHandling<T>(global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info)
                    {
                        info.NumberHandling = null;
                        return info;
                    }

                    public static global::System.Text.Json.Serialization.Metadata.JsonPropertyInfo Field<TOwner, T>(global::System.Text.Json.JsonSerializerOptions options, string name,
                        global::System.Func<object, T?> get, global::System.Action<object, T?>? set = null) =>
                        global::System.Text.Json.Serialization.Metadata.JsonMetadataServices.CreatePropertyInfo<T>(options, new global::System.Text.Json.Serialization.Metadata.JsonPropertyInfoValues<T>
                        {
                            IsProperty = true,
                            IsPublic = true,
                            DeclaringType = typeof(TOwner),
                            Getter = get,
                            Setter = set,
                            PropertyName = name,
                        });

            """;

        // CS0612/CS0618: an [Obsolete] remote method still gets its endpoint and proxy, for clients that haven't updated.
        public const string Header = "// <auto-generated/> by Blazor.AutoGen\n#nullable enable\n#pragma warning disable CS1591, CS0612, CS0618, CS8613, CS8616, CS8617\n"; // 86xx: nullability the interfaces' own methods differ in

        public static string Parameters(MethodModel m) =>
            string.Join(", ", m.Parameters.Select(p => $"{p.Modifier}{p.Type} {p.Name}"));

        public const string Invariant = "global::System.Globalization.CultureInfo.InvariantCulture";

        /// <summary>The sent parameters: all but CancellationToken.</summary>
        public static IEnumerable<ParameterModel> Payload(MethodModel m) => m.Parameters.Where(p => !p.IsCancellationToken);

        /// <summary>The parameters in a JSON body: not in the route, not files.</summary>
        public static IEnumerable<ParameterModel> Json(MethodModel m) => Payload(m).Where(p => !p.InRoute && p.File is null);

        public static string HttpMethod(string method) => method switch
        {
            "GET" => "global::System.Net.Http.HttpMethod.Get",
            "PUT" => "global::System.Net.Http.HttpMethod.Put",
            "PATCH" => "global::System.Net.Http.HttpMethod.Patch",
            "DELETE" => "global::System.Net.Http.HttpMethod.Delete",
            _ => "global::System.Net.Http.HttpMethod.Post",
        };

        public static string Properties(MethodModel m, string indent) =>
            string.Join("\n", Json(m).Select(p => $"{indent}public {p.Type} {p.Name} {{ get; set; }} = default!;"));
    }
}
