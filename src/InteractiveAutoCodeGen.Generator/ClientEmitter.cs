using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace InteractiveAutoCodeGen.Generator
{
    internal static class ClientEmitter
    {
        public static string Emit(IReadOnlyList<InterfaceModel> interfaces, Capabilities caps)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Shared.Header);
            sb.AppendLine("namespace InteractiveAutoCodeGen.Generated");
            sb.AppendLine("{");
            sb.Append(RemoteHttp);

            foreach (var i in interfaces)
            {
                var proxy = i.SafeName + "_RemoteClient";
                sb.AppendLine($$"""

                    [global::System.CodeDom.Compiler.GeneratedCode("InteractiveAutoCodeGen", null)]
                    internal sealed class {{proxy}} : {{i.Fqn}}
                    {
                        private readonly global::InteractiveAutoCodeGen.Generated.RemoteHttp _http;

                        public {{proxy}}(global::InteractiveAutoCodeGen.Generated.RemoteHttp http) { _http = http; }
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
                    var request = m.Key + "_Request";
                    var names = m.Key + "_Parameters";
                    var ct = m.Parameters.FirstOrDefault(p => p.IsCancellationToken)?.Name ?? "default";
                    var arguments = payload.Count == 0
                        ? "global::System.Array.Empty<object?>()"
                        : "new object?[] { " + string.Join(", ", payload.Select(p => p.Name)) + " }";
                    var build = string.Join(", ", payload.Select((p, n) => $"{p.Name} = ({p.Type})__args[{n}]!"));
                    var resultType = m.ResultTypeOf is null ? "null" : $"typeof({m.ResultTypeOf})";
                    var route = m.Key + "_Route";
                    var typed = "new " + request + " { " + string.Join(", ", payload.Select(p => $"{p.Name} = {p.Name}")) + " }";
                    // Fast path (no filters): typed request and typed read, like hand-written code; no boxing, no context.
                    var fast = m.ResultType is null
                        ? $"this._http.CallAsync<{request}>({route}, \"{i.RouteName}.{m.Name}\", {typed}, {ct})"
                        : $"this._http.CallAsync<{request}, {m.ResultType}>({route}, \"{i.RouteName}.{m.Name}\", {typed}, {ct})";
                    var filtered = $"this._http.InvokeAsync(\"{i.RouteName}\", \"{m.Name}\", {route}, {names}, {arguments}, static __args => new {request} {{ {build} }}, {resultType}, {ct}).ConfigureAwait(false)";
                    // The proxy method is not async: it hands back the fast path's task directly (one state machine less per
                    // call) and only the filter path goes through an async helper.
                    var helper = m.Key + "_Filtered";
                    var taskType = m.ResultType is null ? "global::System.Threading.Tasks.Task" : $"global::System.Threading.Tasks.Task<{m.ResultType}>";
                    var argumentList = string.Join(", ", m.Parameters.Select(p => p.Name));
                    var choose = $"this._http.HasFilters ? {helper}({argumentList}) : {fast}";
                    var expression = m.Kind switch
                    {
                        ReturnKind.ValueTask => $"new global::System.Threading.Tasks.ValueTask({choose})",
                        ReturnKind.ValueTaskOfT => $"new global::System.Threading.Tasks.ValueTask<{m.ResultType}>({choose})",
                        _ => choose,
                    };
                    var helperBody = m.ResultType is null ? $"await {filtered};" : $"return ({m.ResultType})(await {filtered})!;";
                    var nameList = payload.Count == 0
                        ? "global::System.Array.Empty<string>()"
                        : "new[] { " + string.Join(", ", payload.Select(p => "\"" + p.Name.TrimStart('@') + "\"")) + " }";

                    sb.AppendLine($$"""

                            {{signature}} =>
                                {{expression}};

                            private async {{taskType}} {{helper}}({{Shared.Parameters(m)}})
                            {
                                {{helperBody}}
                            }

                            private static readonly string[] {{names}} = {{nameList}};
                            private static readonly global::System.Uri {{route}} = new("{{m.Route}}", global::System.UriKind.Relative);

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
                    [global::System.CodeDom.Compiler.GeneratedCode("InteractiveAutoCodeGen", null)]
                    internal static class InteractiveAutoCodeGenClientExtensions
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
                                new global::InteractiveAutoCodeGen.Generated.RemoteHttp(
                                    {{client}},
                                    json,
                                    global::System.Linq.Enumerable.ToArray(global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices<global::InteractiveAutoCodeGen.IRemoteCallFilter>(sp)),
                                    sp));
                """);
            foreach (var i in interfaces)
                sb.AppendLine($"            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<{i.Fqn}, global::InteractiveAutoCodeGen.Generated.{i.SafeName}_RemoteClient>(services);");
            sb.AppendLine("""
                            return services;
                        }
                    }
                }
                """);
            return sb.ToString();
        }

        private const string RemoteHttp = """
                [global::System.CodeDom.Compiler.GeneratedCode("InteractiveAutoCodeGen", null)]
                internal sealed class RemoteHttp
                {
                    private readonly global::System.Net.Http.HttpClient _client;
                    private readonly global::System.Text.Json.JsonSerializerOptions _json;
                    private readonly global::InteractiveAutoCodeGen.IRemoteCallFilter[] _filters;
                    private readonly global::System.IServiceProvider _services;

                    public RemoteHttp(global::System.Net.Http.HttpClient client, global::System.Text.Json.JsonSerializerOptions json,
                        global::InteractiveAutoCodeGen.IRemoteCallFilter[] filters, global::System.IServiceProvider services)
                    {
                        _client = client;
                        _json = json;
                        _filters = filters;
                        _services = services;
                    }

                    public bool HasFilters => _filters.Length != 0;

                    // Fast path, used when no IRemoteCallFilter is registered: one message, typed body, typed read.
                    public async global::System.Threading.Tasks.Task<TResult> CallAsync<TRequest, TResult>(
                        global::System.Uri route, string name, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(global::System.Net.Http.HttpMethod.Post, route)
                        {
                            Content = global::System.Net.Http.Json.JsonContent.Create(request, options: _json),
                        };
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        EnsureSuccess(response, name);
                        return (await global::System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<TResult>(
                            response.Content, _json, cancellationToken).ConfigureAwait(false))!;
                    }

                    public async global::System.Threading.Tasks.Task CallAsync<TRequest>(
                        global::System.Uri route, string name, TRequest request, global::System.Threading.CancellationToken cancellationToken)
                    {
                        using var message = new global::System.Net.Http.HttpRequestMessage(global::System.Net.Http.HttpMethod.Post, route)
                        {
                            Content = global::System.Net.Http.Json.JsonContent.Create(request, options: _json),
                        };
                        using var response = await _client.SendAsync(message, cancellationToken).ConfigureAwait(false);
                        EnsureSuccess(response, name);
                    }

                    private static void EnsureSuccess(global::System.Net.Http.HttpResponseMessage response, string name)
                    {
                        if (!response.IsSuccessStatusCode)
                            throw new global::System.Net.Http.HttpRequestException(
                                $"Remote call {name} failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
                    }

                    // Everything here is per call (context, pipeline, messages), so one RemoteHttp serves concurrent calls.
                    public global::System.Threading.Tasks.Task<object?> InvokeAsync<TRequest>(
                        string interfaceName, string methodName, global::System.Uri route, string[] parameterNames, object?[] arguments,
                        global::System.Func<object?[], TRequest> buildRequest, global::System.Type? resultType,
                        global::System.Threading.CancellationToken cancellationToken)
                    {
                        var template = new global::System.Net.Http.HttpRequestMessage(global::System.Net.Http.HttpMethod.Post, route);
                        var context = new global::InteractiveAutoCodeGen.RemoteCallContext(
                            interfaceName, methodName, parameterNames, arguments, resultType, template, _services, cancellationToken);

                        global::InteractiveAutoCodeGen.RemoteCallDelegate pipeline = c => SendAsync(c, buildRequest);
                        for (var i = _filters.Length - 1; i >= 0; i--)
                        {
                            var filter = _filters[i];
                            var next = pipeline;
                            pipeline = c => filter.InvokeAsync(c, next);
                        }
                        return pipeline(context);
                    }

                    private async global::System.Threading.Tasks.Task<object?> SendAsync<TRequest>(
                        global::InteractiveAutoCodeGen.RemoteCallContext context, global::System.Func<object?[], TRequest> buildRequest)
                    {
                        // A fresh message per send (copied from the template) so filters can retry.
                        var template = context.Request;
                        using var message = new global::System.Net.Http.HttpRequestMessage(template.Method, template.RequestUri)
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
                        message.Content = global::System.Net.Http.Json.JsonContent.Create(buildRequest(context.Arguments), options: _json);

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
        public const string Header = "// <auto-generated/> by InteractiveAutoCodeGen\n#nullable enable\n#pragma warning disable CS1591\n";

        public static string Parameters(MethodModel m) =>
            string.Join(", ", m.Parameters.Select(p => $"{p.Modifier}{p.Type} {p.Name}"));

        public static IEnumerable<ParameterModel> Payload(MethodModel m) => m.Parameters.Where(p => !p.IsCancellationToken);

        public static string Properties(MethodModel m, string indent) =>
            string.Join("\n", Payload(m).Select(p => $"{indent}public {p.Type} {p.Name} {{ get; set; }} = default!;"));
    }
}
