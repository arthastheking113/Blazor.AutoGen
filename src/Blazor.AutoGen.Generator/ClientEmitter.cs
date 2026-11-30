using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Blazor.AutoGen.Generator
{
    internal static class ClientEmitter
    {
        public static string Emit(IReadOnlyList<InterfaceModel> interfaces, Capabilities caps)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Shared.Header);
            sb.AppendLine("#pragma warning disable CS8618 // request fields are always set by the proxy");
            sb.AppendLine("namespace Blazor.AutoGen.Generated");
            sb.AppendLine("{");
            sb.Append(RemoteHttp);

            foreach (var i in interfaces)
            {
                var proxy = i.SafeName + "_RemoteClient";
                // Generated members have short names (__m0, __R0...): every name is stored in the assembly the
                // browser downloads, once per method. Comments name the method each one belongs to.
                sb.AppendLine($$"""

                    [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                    internal sealed class {{proxy}} : {{i.Fqn}}
                    {
                        private readonly global::Blazor.AutoGen.Generated.RemoteHttp __http;

                        public {{proxy}}(global::Blazor.AutoGen.Generated.RemoteHttp http) { __http = http; }

                        private const string __i = "{{i.RouteName}}";
                """);

                var n = 0;
                foreach (var m in i.Methods)
                {
                    if (!m.IsRemote)
                    {
                        sb.AppendLine($$"""

                                {{m.RefReturn}}{{m.ReturnType}} {{i.Fqn}}.{{m.Name}}{{m.TypeParameters}}({{Shared.Parameters(m)}}) =>
                                    throw new global::System.NotSupportedException("{{i.RouteName}}.{{m.Name}} is not [Remote]; it can only be called on the server.");
                        """);
                        continue;
                    }

                    var payload = Shared.Payload(m).ToList();
                    var inQuery = Routes.InQuery(m.HttpMethod);
                    var method = $"__m{n}";
                    var request = $"__R{n}";
                    var query = $"__q{n}";
                    var build = $"__b{n}";
                    var requestType = inQuery ? "string" : request;
                    var ct = m.Parameters.FirstOrDefault(p => p.IsCancellationToken)?.Name ?? "default";
                    var arguments = payload.Count == 0
                        ? "global::System.Array.Empty<object?>()"
                        : "new object?[] { " + string.Join(", ", payload.Select(p => p.Name)) + " }";
                    var resultType = m.ResultTypeOf is null ? "null" : $"typeof({m.ResultTypeOf})";
                    var names = string.Join(",", payload.Select(p => p.Name.TrimStart('@')));
                    // Body methods build a typed request object; query methods build the query string (no '?').
                    var typed = inQuery
                        ? $"{query}({string.Join(", ", payload.Select(p => p.Name))})"
                        : $"new {request} {{ {string.Join(", ", payload.Select(p => $"{p.Name} = {p.Name}"))} }}";
                    var fromArguments = inQuery
                        ? $"{query}({string.Join(", ", payload.Select((p, k) => $"({p.Type})a[{k}]!"))})"
                        : $"new {request} {{ {string.Join(", ", payload.Select((p, k) => $"{p.Name} = ({p.Type})a[{k}]!"))} }}";
                    // Fast path (no filters): typed request and typed read, like hand-written code; no boxing, no context.
                    var fast = (inQuery, m.ResultType) switch
                    {
                        (true, null) => $"this.__http.QueryAsync({method}, {typed}, {ct})",
                        (true, _) => $"this.__http.QueryAsync<{m.ResultType}>({method}, {typed}, {ct})",
                        (false, null) => $"this.__http.CallAsync({method}, {typed}, {ct})",
                        (false, _) => $"this.__http.CallAsync<{request}, {m.ResultType}>({method}, {typed}, {ct})",
                    };
                    // Filter path: the shared InvokeAsync helpers with the method's descriptor.
                    var filtered = m.ResultType is null
                        ? $"this.__http.InvokeAsync({method}, {arguments}, {ct})"
                        : $"this.__http.InvokeAsync<{requestType}, {m.ResultType}>({method}, {arguments}, {ct})";
                    // The proxy method is not async: it hands back the chosen path's task directly.
                    var choose = $"this.__http.HasFilters ? {filtered} : {fast}";
                    var expression = m.Kind switch
                    {
                        ReturnKind.ValueTask => $"new global::System.Threading.Tasks.ValueTask({choose})",
                        ReturnKind.ValueTaskOfT => $"new global::System.Threading.Tasks.ValueTask<{m.ResultType}>({choose})",
                        _ => choose,
                    };
                    // A public method implements the interface method implicitly, so its stored name is just the method
                    // name. Explicit implementation (stored as Namespace.IInterface.Method) only where a public member
                    // with that name could clash.
                    var signature = ImplementImplicitly(m.Name, proxy)
                        ? $"public {m.ReturnType} {m.Name}({Shared.Parameters(m)})"
                        : $"{m.ReturnType} {i.Fqn}.{m.Name}({Shared.Parameters(m)})";

                    sb.AppendLine($$"""

                            // {{m.Name}}: {{m.HttpMethod}} {{m.Route}}
                            {{signature}} =>
                                {{expression}};

                            private static readonly global::Blazor.AutoGen.Generated.RemoteMethod<{{requestType}}> {{method}} = new(
                                "{{m.Route}}", {{Shared.HttpMethod(m.HttpMethod)}}, __i, "{{m.Name}}", "{{names}}",
                                new global::System.Func<object?[], {{requestType}}>({{build}}), {{(inQuery ? "true" : "false")}}, {{resultType}});

                            private static {{requestType}} {{build}}(object?[] a) => {{fromArguments}};
                    """);
                    if (inQuery)
                        EmitQuery(sb, query, payload);
                    else
                        sb.AppendLine($$"""

                                private sealed class {{request}}
                                {
                        {{RequestFields(payload)}}
                                }
                        """);
                    n++;
                }
                sb.AppendLine("    }");
            }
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
                        /// <param name="configureJson">Adjusts the wire JSON options. Pass the same method to the server's AddRemoteServices().</param>
                        public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection AddRemoteClients(
                            this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services,
                            {{httpClientParam}},
                            global::System.Action<global::System.Text.Json.JsonSerializerOptions>? configureJson = null)
                        {
                            // One options instance for the app: System.Text.Json caches per instance and is thread-safe once in use.
                            var json = new global::System.Text.Json.JsonSerializerOptions(global::System.Text.Json.JsonSerializerDefaults.Web);
                            configureJson?.Invoke(json);
                            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped(services, sp =>
                                new global::Blazor.AutoGen.Generated.RemoteHttp(
                                    {{client}},
                                    json,
                                    global::System.Linq.Enumerable.ToArray(global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices<global::Blazor.AutoGen.IRemoteCallFilter>(sp)),
                                    sp));
                """);
            foreach (var i in interfaces)
                sb.AppendLine($"            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<{i.Fqn}, global::Blazor.AutoGen.Generated.{i.SafeName}_RemoteClient>(services);");
            sb.AppendLine("""
                            return services;
                        }
                    }
                }
                """);
            return sb.ToString();
        }

        // Members an implicit implementation could clash with: object's, the proxy's own, and the generated ones (__...).
        private static bool ImplementImplicitly(string name, string proxy) =>
            name is not ("ToString" or "Equals" or "GetHashCode" or "GetType" or "Finalize" or "MemberwiseClone" or "ReferenceEquals")
            && name != proxy && !name.StartsWith("__");

        // Fields, not auto-properties: a property compiles to a getter, a setter and a backing field, each with its own
        // metadata and attributes. [JsonInclude] makes System.Text.Json write the fields.
        private static string RequestFields(IReadOnlyList<ParameterModel> payload) =>
            string.Join("\n", payload.Select(p => $"            [global::System.Text.Json.Serialization.JsonInclude] public {p.Type} {p.Name};"));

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
                            var __q = new global::System.Text.StringBuilder();
                """);
            for (var n = 0; n < payload.Count; n++)
            {
                var p = payload[n];
                var q = p.Query!;
                var key = System.Uri.EscapeDataString(p.Name.TrimStart('@'));
                string Append(string value) => $"global::Blazor.AutoGen.Generated.RemoteHttp.Append(__q, \"{key}\", {value});";
                string statement;
                if (q.Collection.Length > 0)
                {
                    var item = q.Kind == "string"
                        ? $"__e{n} ?? throw new global::System.ArgumentException(\"A null item can't be sent in a query string.\", \"{p.Name.TrimStart('@')}\")"
                        : Format(q.Kind, $"__e{n}");
                    statement = $"if ({p.Name} is not null) foreach (var __e{n} in {p.Name}) {Append(item)}";
                }
                else if (q.Kind == "string")
                    statement = $"if ({p.Name} is not null) {Append(p.Name)}";
                else if (q.Optional)
                    statement = $"if ({p.Name} is {{ }} __v{n}) {Append(Format(q.Kind, $"__v{n}"))}";
                else
                    statement = Append(Format(q.Kind, p.Name));
                sb.AppendLine("            " + statement);
            }
            sb.AppendLine("""
                            return __q.ToString();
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

                    public RemoteMethod(string route, global::System.Net.Http.HttpMethod method, string interfaceName, string name,
                        string parameterNames, global::System.Func<object?[], TRequest> build, bool inQuery, global::System.Type? resultType)
                    {
                        Route = new global::System.Uri(route, global::System.UriKind.Relative);
                        Method = method;
                        InterfaceName = interfaceName;
                        Name = name;
                        ParameterNames = parameterNames.Length == 0 ? global::System.Array.Empty<string>() : parameterNames.Split(',');
                        Build = build;
                        InQuery = inQuery;
                        ResultType = resultType;
                    }
                }

                // The parts of an RFC 9457 problem details body a failed call's message uses.
                [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                internal sealed class Problem
                {
                    [global::System.Text.Json.Serialization.JsonInclude] public string? Title = null; // set by the JSON reader
                    [global::System.Text.Json.Serialization.JsonInclude] public string? Detail = null;
                }

                [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                internal sealed class RemoteHttp
                {
                    private readonly global::System.Net.Http.HttpClient _client;
                    private readonly global::System.Text.Json.JsonSerializerOptions _json;
                    private readonly global::Blazor.AutoGen.IRemoteCallFilter[] _filters;
                    private readonly global::System.IServiceProvider _services;

                    public RemoteHttp(global::System.Net.Http.HttpClient client, global::System.Text.Json.JsonSerializerOptions json,
                        global::Blazor.AutoGen.IRemoteCallFilter[] filters, global::System.IServiceProvider services)
                    {
                        _client = client;
                        _json = json;
                        _filters = filters;
                        _services = services;
                    }

                    public bool HasFilters => _filters.Length != 0;

                    // Fast path, used when no IRemoteCallFilter is registered: one message, typed body, typed read.
                    public async global::System.Threading.Tasks.Task<TResult> CallAsync<TRequest, TResult>(
                        RemoteMethod<TRequest> method, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(method.Method, method.Route)
                        {
                            Content = global::System.Net.Http.Json.JsonContent.Create(request, options: _json),
                        };
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode) throw await FailureAsync(response, method.InterfaceName, method.Name, cancellationToken).ConfigureAwait(false);
                        EnsureJson(response, method.InterfaceName, method.Name);
                        return (await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<TResult>(
                            response.Content, _json, cancellationToken).ConfigureAwait(false))!;
                    }

                    public async global::System.Threading.Tasks.Task CallAsync<TRequest>(
                        RemoteMethod<TRequest> method, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(method.Method, method.Route)
                        {
                            Content = global::System.Net.Http.Json.JsonContent.Create(request, options: _json),
                        };
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode) throw await FailureAsync(response, method.InterfaceName, method.Name, cancellationToken).ConfigureAwait(false);
                        EnsureJson(response, method.InterfaceName, method.Name);
                    }

                    // GET and DELETE: the arguments are in the query string and there is no body.
                    public async global::System.Threading.Tasks.Task<TResult> QueryAsync<TResult>(
                        RemoteMethod<string> method, string query, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(method.Method, WithQuery(method.Route, query));
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode) throw await FailureAsync(response, method.InterfaceName, method.Name, cancellationToken).ConfigureAwait(false);
                        EnsureJson(response, method.InterfaceName, method.Name);
                        return (await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<TResult>(
                            response.Content, _json, cancellationToken).ConfigureAwait(false))!;
                    }

                    public async global::System.Threading.Tasks.Task QueryAsync(
                        RemoteMethod<string> method, string query, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(method.Method, WithQuery(method.Route, query));
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode) throw await FailureAsync(response, method.InterfaceName, method.Name, cancellationToken).ConfigureAwait(false);
                        EnsureJson(response, method.InterfaceName, method.Name);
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
                    private async global::System.Threading.Tasks.Task<global::System.Net.Http.HttpRequestException> FailureAsync(
                        global::System.Net.Http.HttpResponseMessage response, string interfaceName, string name, global::System.Threading.CancellationToken cancellationToken)
                    {
                        var message = $"Remote call {interfaceName}.{name} failed: {(int)response.StatusCode} {response.StatusCode}.";
                        if (string.Equals(response.Content.Headers.ContentType?.MediaType, "application/problem+json", global::System.StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                // Through the serializer the client already uses: JsonDocument would add its own code to the download.
                                var problem = await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<Problem>(response.Content, _json, cancellationToken).ConfigureAwait(false);
                                if ((problem?.Detail ?? problem?.Title) is { } detail)
                                    message += " " + (detail.Length > 1000 ? detail.Substring(0, 1000) + "..." : detail);
                            }
                            // An unreadable body never hides the status code: bad JSON, a dropped connection, or options from
                            // configureJson that can't read Problem (a source-generated resolver without it, a naming policy...).
                            catch (global::System.Exception e) when (e is not global::System.OperationCanceledException) { }
                        }
                        return new global::System.Net.Http.HttpRequestException(message, null, response.StatusCode);
                    }

                    // The filter path of a method with a result: one shared generic method, not an async helper per proxy
                    // method, which keeps the generated code (and the WebAssembly download) small.
                    public async global::System.Threading.Tasks.Task<TResult> InvokeAsync<TRequest, TResult>(
                        RemoteMethod<TRequest> method, object?[] arguments, global::System.Threading.CancellationToken cancellationToken) =>
                        (TResult)(await InvokeAsync(method, arguments, cancellationToken).ConfigureAwait(false))!;

                    // Everything here is per call (context, pipeline, messages), so one RemoteHttp serves concurrent calls.
                    public global::System.Threading.Tasks.Task<object?> InvokeAsync<TRequest>(
                        RemoteMethod<TRequest> method, object?[] arguments, global::System.Threading.CancellationToken cancellationToken)
                    {
                        var template = new global::System.Net.Http.HttpRequestMessage(method.Method, method.Route);
                        var context = new global::Blazor.AutoGen.RemoteCallContext(
                            method.InterfaceName, method.Name, method.ParameterNames, arguments, method.ResultType, template, _services, cancellationToken);

                        global::Blazor.AutoGen.RemoteCallDelegate pipeline = c => SendAsync(c, method);
                        for (var i = _filters.Length - 1; i >= 0; i--)
                        {
                            var filter = _filters[i];
                            var next = pipeline;
                            pipeline = c => filter.InvokeAsync(c, next);
                        }
                        return pipeline(context);
                    }

                    private async global::System.Threading.Tasks.Task<object?> SendAsync<TRequest>(
                        global::Blazor.AutoGen.RemoteCallContext context, RemoteMethod<TRequest> method)
                    {
                        // A fresh message per send (copied from the template) so filters can retry. The arguments are
                        // read here, after the filters ran, so a filter's changes to them are what gets sent.
                        var template = context.Request;
                        var request = method.Build(context.Arguments);
                        var uri = method.InQuery && template.RequestUri is not null ? WithQuery(template.RequestUri, (string)(object)request!) : template.RequestUri;
                        using var message = new global::System.Net.Http.HttpRequestMessage(template.Method, uri)
                        {
                            Version = template.Version,
                            VersionPolicy = template.VersionPolicy,
                        };
                        if (template.Headers.NonValidated.Count > 0)
                            foreach (var header in template.Headers)
                                message.Headers.TryAddWithoutValidation(header.Key, header.Value);
                        var options = (global::System.Collections.Generic.IDictionary<string, object?>)template.Options;
                        if (options.Count > 0)
                            foreach (var option in options)
                                ((global::System.Collections.Generic.IDictionary<string, object?>)message.Options)[option.Key] = option.Value;
                        if (!method.InQuery)
                            message.Content = global::System.Net.Http.Json.JsonContent.Create(request, options: _json);

                        using var response = await _client.SendAsync(message, context.CancellationToken).ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode) throw await FailureAsync(response, context.InterfaceName, context.MethodName, context.CancellationToken).ConfigureAwait(false);
                        EnsureJson(response, context.InterfaceName, context.MethodName);
                        if (context.ResultType is null) return null;
                        return await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync(
                                response.Content, context.ResultType, _json, context.CancellationToken).ConfigureAwait(false);
                    }
                }

            """;
    }

    internal static class Shared
    {
        public const string Header = "// <auto-generated/> by Blazor.AutoGen\n#nullable enable\n#pragma warning disable CS1591\n";

        public static string Parameters(MethodModel m) =>
            string.Join(", ", m.Parameters.Select(p => $"{p.Modifier}{p.Type} {p.Name}"));

        public const string Invariant = "global::System.Globalization.CultureInfo.InvariantCulture";

        public static IEnumerable<ParameterModel> Payload(MethodModel m) => m.Parameters.Where(p => !p.IsCancellationToken);

        public static string HttpMethod(string method) => method switch
        {
            "GET" => "global::System.Net.Http.HttpMethod.Get",
            "PUT" => "global::System.Net.Http.HttpMethod.Put",
            "PATCH" => "global::System.Net.Http.HttpMethod.Patch",
            "DELETE" => "global::System.Net.Http.HttpMethod.Delete",
            _ => "global::System.Net.Http.HttpMethod.Post",
        };

        public static string Properties(MethodModel m, string indent) =>
            string.Join("\n", Payload(m).Select(p => $"{indent}public {p.Type} {p.Name} {{ get; set; }} = default!;"));
    }
}
