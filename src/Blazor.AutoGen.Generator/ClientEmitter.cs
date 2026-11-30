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
            sb.AppendLine("namespace Blazor.AutoGen.Generated");
            sb.AppendLine("{");
            sb.Append(RemoteHttp);

            foreach (var i in interfaces)
            {
                var proxy = i.SafeName + "_RemoteClient";
                sb.AppendLine($$"""

                    [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                    internal sealed class {{proxy}} : {{i.Fqn}}
                    {
                        private readonly global::Blazor.AutoGen.Generated.RemoteHttp _http;

                        public {{proxy}}(global::Blazor.AutoGen.Generated.RemoteHttp http) { _http = http; }
                """);

                foreach (var m in i.Methods)
                {
                    var signature = $"{m.RefReturn}{m.ReturnType} {i.Fqn}.{m.Name}{m.TypeParameters}({Shared.Parameters(m)})";
                    if (!m.IsRemote)
                    {
                        sb.AppendLine($$"""

                                {{signature}} =>
                                    throw new global::System.NotSupportedException("{{i.RouteName}}.{{m.Name}} is not [Remote]; it can only be called on the server.");
                        """);
                        continue;
                    }

                    var payload = Shared.Payload(m).ToList();
                    var inQuery = Routes.InQuery(m.HttpMethod);
                    var request = m.Key + "_Request";
                    var query = m.Key + "_Query";
                    var names = m.Key + "_Parameters";
                    var ct = m.Parameters.FirstOrDefault(p => p.IsCancellationToken)?.Name ?? "default";
                    var arguments = payload.Count == 0
                        ? "global::System.Array.Empty<object?>()"
                        : "new object?[] { " + string.Join(", ", payload.Select(p => p.Name)) + " }";
                    var resultType = m.ResultTypeOf is null ? "null" : $"typeof({m.ResultTypeOf})";
                    var route = m.Key + "_Route";
                    var verb = Shared.HttpMethod(m.HttpMethod);
                    var label = $"\"{i.RouteName}.{m.Name}\"";
                    // Body methods build a typed request object; query methods build the query string (no '?').
                    var build = inQuery
                        ? $"{query}({string.Join(", ", payload.Select((p, n) => $"({p.Type})__args[{n}]!"))})"
                        : $"new {request} {{ {string.Join(", ", payload.Select((p, n) => $"{p.Name} = ({p.Type})__args[{n}]!"))} }}";
                    var typed = inQuery
                        ? $"{query}({string.Join(", ", payload.Select(p => p.Name))})"
                        : "new " + request + " { " + string.Join(", ", payload.Select(p => $"{p.Name} = {p.Name}")) + " }";
                    // Fast path (no filters): typed request and typed read, like hand-written code; no boxing, no context.
                    var call = inQuery ? "QueryAsync" : "CallAsync";
                    var typeArguments = (inQuery, m.ResultType) switch
                    {
                        (true, null) => "",
                        (true, _) => $"<{m.ResultType}>",
                        (false, null) => $"<{request}>",
                        (false, _) => $"<{request}, {m.ResultType}>",
                    };
                    var fast = $"this._http.{call}{typeArguments}({verb}, {route}, {label}, {typed}, {ct})";
                    // Filter path: the shared InvokeAsync helpers, not an async method per proxy method. Each async method
                    // compiles to a state machine class, which is most of a proxy's size in a WebAssembly download.
                    var invokeTypes = m.ResultType is null ? "" : $"<{(inQuery ? "string" : request)}, {m.ResultType}>";
                    var filtered = $"this._http.InvokeAsync{invokeTypes}(\"{i.RouteName}\", \"{m.Name}\", {verb}, {route}, {names}, {arguments}, static __args => {build}, {(inQuery ? "true" : "false")}, {resultType}, {ct})";
                    // The proxy method is not async either: it hands back the chosen path's task directly.
                    var choose = $"this._http.HasFilters ? {filtered} : {fast}";
                    var expression = m.Kind switch
                    {
                        ReturnKind.ValueTask => $"new global::System.Threading.Tasks.ValueTask({choose})",
                        ReturnKind.ValueTaskOfT => $"new global::System.Threading.Tasks.ValueTask<{m.ResultType}>({choose})",
                        _ => choose,
                    };
                    var nameList = payload.Count == 0
                        ? "global::System.Array.Empty<string>()"
                        : "new[] { " + string.Join(", ", payload.Select(p => "\"" + p.Name.TrimStart('@') + "\"")) + " }";

                    sb.AppendLine($$"""

                            {{signature}} =>
                                {{expression}};

                            private static readonly string[] {{names}} = {{nameList}};
                            private static readonly global::System.Uri {{route}} = new("{{m.Route}}", global::System.UriKind.Relative);
                    """);
                    if (inQuery)
                        EmitQuery(sb, query, payload);
                    else
                        sb.AppendLine($$"""

                                private sealed class {{request}}
                                {
                        {{Shared.Properties(m, "            ")}}
                                }
                        """);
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
                    public async global::System.Threading.Tasks.Task<TResult> CallAsync<TRequest, TResult>(global::System.Net.Http.HttpMethod method,
                        global::System.Uri route, string name, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(method, route)
                        {
                            Content = global::System.Net.Http.Json.JsonContent.Create(request, options: _json),
                        };
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        EnsureSuccess(response, name);
                        return (await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<TResult>(
                            response.Content, _json, cancellationToken).ConfigureAwait(false))!;
                    }

                    public async global::System.Threading.Tasks.Task CallAsync<TRequest>(global::System.Net.Http.HttpMethod method,
                        global::System.Uri route, string name, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(method, route)
                        {
                            Content = global::System.Net.Http.Json.JsonContent.Create(request, options: _json),
                        };
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        EnsureSuccess(response, name);
                    }

                    // GET and DELETE: the arguments are in the query string and there is no body.
                    public async global::System.Threading.Tasks.Task<TResult> QueryAsync<TResult>(global::System.Net.Http.HttpMethod method,
                        global::System.Uri route, string name, string query, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(method, WithQuery(route, query));
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        EnsureSuccess(response, name);
                        return (await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<TResult>(
                            response.Content, _json, cancellationToken).ConfigureAwait(false))!;
                    }

                    public async global::System.Threading.Tasks.Task QueryAsync(global::System.Net.Http.HttpMethod method,
                        global::System.Uri route, string name, string query, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(method, WithQuery(route, query));
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        EnsureSuccess(response, name);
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

                    private static void EnsureSuccess(global::System.Net.Http.HttpResponseMessage response, string name)
                    {
                        if (!response.IsSuccessStatusCode)
                            throw new global::System.Net.Http.HttpRequestException(
                                $"Remote call {name} failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
                    }

                    // Everything here is per call (context, pipeline, messages), so one RemoteHttp serves concurrent calls.
                    // The filter path of a method with a result: one shared generic method instead of an async helper per
                    // proxy method, which keeps the generated code (and the WebAssembly download) small.
                    public async global::System.Threading.Tasks.Task<TResult> InvokeAsync<TRequest, TResult>(
                        string interfaceName, string methodName, global::System.Net.Http.HttpMethod method, global::System.Uri route,
                        string[] parameterNames, object?[] arguments, global::System.Func<object?[], TRequest> buildRequest, bool inQuery,
                        global::System.Type? resultType, global::System.Threading.CancellationToken cancellationToken) =>
                        (TResult)(await InvokeAsync(interfaceName, methodName, method, route, parameterNames, arguments, buildRequest, inQuery,
                            resultType, cancellationToken).ConfigureAwait(false))!;

                    // inQuery: buildRequest returns the query string (GET, DELETE) instead of the JSON body object.
                    public global::System.Threading.Tasks.Task<object?> InvokeAsync<TRequest>(
                        string interfaceName, string methodName, global::System.Net.Http.HttpMethod method, global::System.Uri route,
                        string[] parameterNames, object?[] arguments, global::System.Func<object?[], TRequest> buildRequest, bool inQuery,
                        global::System.Type? resultType, global::System.Threading.CancellationToken cancellationToken)
                    {
                        var template = new global::System.Net.Http.HttpRequestMessage(method, route);
                        var context = new global::Blazor.AutoGen.RemoteCallContext(
                            interfaceName, methodName, parameterNames, arguments, resultType, template, _services, cancellationToken);

                        global::Blazor.AutoGen.RemoteCallDelegate pipeline = c => SendAsync(c, buildRequest, inQuery);
                        for (var i = _filters.Length - 1; i >= 0; i--)
                        {
                            var filter = _filters[i];
                            var next = pipeline;
                            pipeline = c => filter.InvokeAsync(c, next);
                        }
                        return pipeline(context);
                    }

                    private async global::System.Threading.Tasks.Task<object?> SendAsync<TRequest>(
                        global::Blazor.AutoGen.RemoteCallContext context, global::System.Func<object?[], TRequest> buildRequest, bool inQuery)
                    {
                        // A fresh message per send (copied from the template) so filters can retry. The arguments are
                        // read here, after the filters ran, so a filter's changes to them are what gets sent.
                        var template = context.Request;
                        var request = buildRequest(context.Arguments);
                        var uri = inQuery && template.RequestUri is not null ? WithQuery(template.RequestUri, (string)(object)request!) : template.RequestUri;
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
                        if (!inQuery)
                            message.Content = global::System.Net.Http.Json.JsonContent.Create(request, options: _json);

                        using var response = await _client.SendAsync(message, context.CancellationToken).ConfigureAwait(false);
                        EnsureSuccess(response, context.InterfaceName + "." + context.MethodName);
                        return context.ResultType is null
                            ? null
                            : await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync(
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
