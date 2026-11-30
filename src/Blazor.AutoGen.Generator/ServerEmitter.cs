using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Blazor.AutoGen.Generator
{
    internal static class ServerEmitter
    {
        public static string Emit(IReadOnlyList<InterfaceModel> interfaces, IReadOnlyList<ImplementationModel> registrations, Capabilities caps)
        {
            var sb = new StringBuilder();
            sb.AppendLine(Shared.Header);
            sb.AppendLine("""
                namespace Microsoft.AspNetCore.Builder
                {
                    [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                    internal static class BlazorAutoGenServerExtensions
                    {
                        /// <summary>
                        /// Registers the implementation of every [Remote] interface found in this project as scoped.
                        /// An interface you have already registered is left alone.
                        /// </summary>
                        /// <param name="services">The service collection.</param>
                        /// <param name="configureJson">Adjusts the wire JSON options. The endpoints deliberately ignore the app-wide
                        /// ConfigureHttpJsonOptions / MVC (Newtonsoft) settings; pass the same method to the client's AddRemoteClients().</param>
                        /// <param name="compressResponses">Compresses remote endpoint responses of 1 KB or more with Brotli (or gzip,
                        /// when that's all the client accepts), for clients that send Accept-Encoding. Only these endpoints are
                        /// affected, over HTTPS too. Off by default: over HTTPS, compressing a response that contains both a secret and
                        /// text an attacker controls can leak the secret (BREACH). See the README's "Smaller responses" section.</param>
                        /// <param name="refuseCrossSiteRequests">GET and DELETE endpoints answer 403 to a request the browser marks as
                        /// cross-site that isn't a CORS fetch (a link, form, img or script on another site), so another site can't
                        /// make a signed-in user's browser call them (CSRF). On by default. Turn it off only if other sites must reach
                        /// these endpoints with plain links or embeds, and no GET or DELETE method changes data.</param>
                        public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection AddRemoteServices(
                            this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services,
                            global::System.Action<global::System.Text.Json.JsonSerializerOptions>? configureJson = null,
                            bool compressResponses = false,
                            bool refuseCrossSiteRequests = true)
                        {
                            var json = NewJson();
                            configureJson?.Invoke(json);
                            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(services, new WireJson(json, compressResponses, refuseCrossSiteRequests, services));
                """);
            foreach (var r in registrations)
                sb.AppendLine($"            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<{r.InterfaceFqn}, {r.ClassFqn}>(services);");
            sb.AppendLine("""
                            return services;
                        }

                        /// <summary>
                        /// Maps one endpoint for every [Remote] method, at its route and with its HTTP method (POST unless
                        /// [Remote(Method = ...)] says otherwise). Attributes on the interface
                        /// and its methods (such as [Authorize]) become endpoint metadata. Returns the route group so
                        /// you can add conventions to all of them, for example .RequireAuthorization().
                        /// </summary>
                        public static global::Microsoft.AspNetCore.Routing.RouteGroupBuilder MapRemoteServices(
                            this global::Microsoft.AspNetCore.Routing.IEndpointRouteBuilder endpoints)
                        {
                            var group = global::Microsoft.AspNetCore.Builder.EndpointRouteBuilderExtensions.MapGroup(endpoints, "");
                            global::Microsoft.AspNetCore.Http.OpenApiRouteHandlerBuilderExtensions.ExcludeFromDescription(group);
                """);
            if (caps.HasDisableCookieRedirect)
                sb.AppendLine("            global::Microsoft.AspNetCore.Builder.CookieRedirectEndpointConventionBuilderExtensions.DisableCookieRedirect(group);");
            if (caps.HasSkipStatusCodePages) // UseStatusCodePagesWithReExecute (in the Blazor template) must not turn API errors into HTML pages
                sb.AppendLine("            global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(group, new global::Microsoft.AspNetCore.Mvc.SkipStatusCodePagesAttribute());");

            sb.AppendLine("            var registered = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<WireJson>(endpoints.ServiceProvider)?.Services;");
            // Without AddRemoteServices() the registrations can't be read: a class registered by hand (from another project, say)
            // would silently lose its [Authorize], leaving the endpoints open. One warning for the app, not one per interface.
            if (interfaces.Count > 0)
                sb.AppendLine("            if (registered is null) Warn(endpoints.ServiceProvider, \"AddRemoteServices() was not called, so the classes registered for remote interfaces are unknown and attributes such as [Authorize] on them may not be read. Call AddRemoteServices(), or put them on the interface methods or the route group (MapRemoteServices().RequireAuthorization()).\");");
            var implementations = registrations.ToDictionary(r => r.InterfaceFqn, r => r.ClassFqn);
            foreach (var i in interfaces)
            {
                sb.AppendLine($"            var type_{i.SafeName} = typeof({i.Fqn});");
                var declared = implementations.TryGetValue(i.Fqn, out var cls) ? $"typeof({cls})" : "null";
                var implementation = $"impl_{i.SafeName}";
                sb.AppendLine($"            var {implementation} = Implementation(endpoints.ServiceProvider, registered, type_{i.SafeName}, {declared});");
                foreach (var m in i.Methods.Where(m => m.IsRemote))
                {
                    var map = m.HttpMethod == "POST"
                        ? $"MapPost(group, \"{m.Route}\", "
                        : $"MapMethods(group, \"{m.Route}\", new[] {{ \"{m.HttpMethod}\" }}, ";
                    sb.AppendLine($$"""
                                    global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(
                                        global::Microsoft.AspNetCore.Builder.EndpointRouteBuilderExtensions.{{map}}(global::Microsoft.AspNetCore.Http.RequestDelegate){{Handler(i, m)}}),
                                        Metadata(type_{{i.SafeName}}, "{{m.Name}}", {{ParameterTypes(m)}}, {{implementation}}));
                        """);
                }
            }

            // A request with another HTTP method gets 405 and an Allow header from an endpoint in the group, so the
            // group's conventions apply (SkipStatusCodePages above). Routing's own 405 isn't in the group, and an app
            // with UseStatusCodePagesWithReExecute (the Blazor template) would turn it into its error page. The
            // endpoint takes any method at the lowest priority: the remote endpoint and any endpoint of yours on the
            // same path (a controller's GET, say) still win for their methods.
            foreach (var route in interfaces.SelectMany(i => i.Methods).Where(m => m.IsRemote)
                         .GroupBy(m => Routes.Comparable(m.Route)).OrderBy(g => g.Key, System.StringComparer.Ordinal))
            {
                var allow = string.Join(", ", route.Select(m => m.HttpMethod).Distinct().OrderBy(x => x, System.StringComparer.Ordinal));
                sb.AppendLine($$"""
                                MethodNotAllowed(group, "{{route.First().Route}}", "{{allow}}");
                    """);
            }

            sb.AppendLine("""
                            return group;
                        }

                        private static void MethodNotAllowed(global::Microsoft.AspNetCore.Routing.IEndpointRouteBuilder group, string route, string allow)
                        {
                            var endpoint = global::Microsoft.AspNetCore.Builder.EndpointRouteBuilderExtensions.Map(group, route, context =>
                            {
                                context.Response.StatusCode = 405;
                                context.Response.Headers.Allow = allow;
                                return global::System.Threading.Tasks.Task.CompletedTask;
                            });
                            global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithDisplayName(endpoint, "405 " + route);
                            endpoint.Add(static b => ((global::Microsoft.AspNetCore.Routing.RouteEndpointBuilder)b).Order = int.MaxValue);
                        }

                        // Endpoint metadata = attributes on the interface method, plus the implementation class and
                        // method found by AddRemoteServices (C# does not allow [Authorize] on an interface itself).
                        private static object[] Metadata(global::System.Type contract, string method, global::System.Type[] parameterTypes, global::System.Type? implementation)
                        {
                            var contractMethod = contract.GetMethod(method, parameterTypes)!; // parameter types pick the right overload
                            var metadata = new global::System.Collections.Generic.List<object>(contract.GetCustomAttributes(true));
                            metadata.AddRange(contractMethod.GetCustomAttributes(true));
                            if (implementation is not null)
                            {
                                metadata.AddRange(implementation.GetCustomAttributes(true));
                                var map = implementation.GetInterfaceMap(contract);
                                metadata.AddRange(map.TargetMethods[global::System.Array.IndexOf(map.InterfaceMethods, contractMethod)].GetCustomAttributes(true));
                            }
                            return metadata.ToArray();
                        }

                        // The class the app actually registered for the contract, so its attributes ([Authorize]...) become
                        // endpoint metadata even when it lives in another project or was registered by hand. Falls back to the
                        // class this project declares when the registrations can't be read (no AddRemoteServices(), a factory).
                        private static global::System.Type? Implementation(global::System.IServiceProvider provider,
                            global::Microsoft.Extensions.DependencyInjection.IServiceCollection? services, global::System.Type contract, global::System.Type? declared)
                        {
                            if (global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<global::Microsoft.Extensions.DependencyInjection.IServiceProviderIsService>(provider) is { } check
                                && !check.IsService(contract))
                            {
                                Warn(provider, "{Interface} is not registered in DI, so every call to its remote endpoints fails with 500. Register an implementation, for example services.AddScoped<IMyService, MyService>().", contract);
                                return declared;
                            }
                            if (services is null) return declared; // MapRemoteServices() has already warned
                            for (var i = services.Count - 1; i >= 0; i--) // the last registration is the one DI resolves
                            {
                                var descriptor = services[i];
                                if (descriptor.ServiceType != contract || descriptor.IsKeyedService) continue;
                                if ((descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType()) is { } type) return type;
                                Warn(provider, "{Interface} is registered with a factory, so attributes such as [Authorize] on its implementation class are not read. Put them on the interface methods or the route group (MapRemoteServices().RequireAuthorization()).", contract);
                                return declared;
                            }
                            return declared;
                        }

                        private static void Warn(global::System.IServiceProvider provider, string message, global::System.Type? contract = null)
                        {
                            if (global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<global::Microsoft.Extensions.Logging.ILoggerFactory>(provider) is { } loggers)
                                global::Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(loggers.CreateLogger("Blazor.AutoGen"), message, contract is null ? global::System.Array.Empty<object?>() : new object?[] { contract.FullName });
                        }

                        private sealed class WireJson
                        {
                            public WireJson(global::System.Text.Json.JsonSerializerOptions options, bool compress, bool refuseCrossSite,
                                global::Microsoft.Extensions.DependencyInjection.IServiceCollection? services)
                            {
                                Options = options;
                                Compress = compress;
                                RefuseCrossSite = refuseCrossSite;
                                Services = services;
                            }
                            public global::System.Text.Json.JsonSerializerOptions Options { get; }
                            public bool Compress { get; }
                            public bool RefuseCrossSite { get; }
                            // The app's registrations, read once by MapRemoteServices() to find each contract's implementation.
                            public global::Microsoft.Extensions.DependencyInjection.IServiceCollection? Services { get; }
                        }

                        // Used when the app registers services itself instead of calling AddRemoteServices().
                        private static readonly WireJson DefaultWire = new(NewJson(), false, true, null);

                        // The same defaults ASP.NET Core uses for minimal APIs: web settings, and no escaping of non-ASCII text,
                        // since responses are not embedded in HTML.
                        private static global::System.Text.Json.JsonSerializerOptions NewJson() =>
                            new(global::System.Text.Json.JsonSerializerDefaults.Web) { Encoder = global::System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

                        private static WireJson Wire(global::Microsoft.AspNetCore.Http.HttpContext context) =>
                            global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<WireJson>(context.RequestServices) ?? DefaultWire;

                        private static global::System.Threading.Tasks.Task WriteAsync<T>(global::Microsoft.AspNetCore.Http.HttpContext context, T value, WireJson wire) =>
                            wire.Compress
                                ? WriteCompressedAsync(context, global::System.Text.Json.JsonSerializer.SerializeToUtf8Bytes<T>(value, wire.Options))
                                : global::Microsoft.AspNetCore.Http.HttpResponseJsonExtensions.WriteAsJsonAsync<T>(context.Response, value, wire.Options, context.RequestAborted);

                        // AddRemoteServices(compressResponses: true). Small bodies aren't worth it: compression has a fixed cost
                        // and can even make a few bytes larger.
                        private const int MinimumCompressedSize = 1024;

                        private static async global::System.Threading.Tasks.Task WriteCompressedAsync(global::Microsoft.AspNetCore.Http.HttpContext context, byte[] json)
                        {
                            var response = context.Response;
                            response.ContentType = "application/json; charset=utf-8";
                            global::Microsoft.AspNetCore.Http.HeaderDictionaryExtensions.Append(response.Headers, "Vary", "Accept-Encoding"); // caches must not give a compressed body to a client that can't read it
                            var encoding = json.Length < MinimumCompressedSize ? null : ChooseEncoding(context.Request.Headers.AcceptEncoding);
                            if (encoding is null)
                            {
                                response.ContentLength = json.Length;
                                await response.Body.WriteAsync(json, context.RequestAborted);
                                return;
                            }
                            // Compressed into a pooled buffer big enough for the worst case, so a large response doesn't allocate
                            // (and grow) a second array per request. Gzip's bound is zlib's deflateBound plus its 18-byte wrapper.
                            var bound = encoding == "br"
                                ? global::System.IO.Compression.BrotliEncoder.GetMaxCompressedLength(json.Length)
                                : json.Length + (json.Length >> 3) + (json.Length >> 6) + 64;
                            var rented = global::System.Buffers.ArrayPool<byte>.Shared.Rent(bound);
                            try
                            {
                                int length;
                                using (var buffer = new global::System.IO.MemoryStream(rented, 0, rented.Length, writable: true))
                                {
                                    using (global::System.IO.Stream compressor = encoding == "br"
                                               ? new global::System.IO.Compression.BrotliStream(buffer, global::System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true)
                                               : new global::System.IO.Compression.GZipStream(buffer, global::System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
                                        compressor.Write(json, 0, json.Length);
                                    length = (int)buffer.Position;
                                }
                                response.Headers.ContentEncoding = encoding;
                                response.ContentLength = length;
                                await response.Body.WriteAsync(new global::System.ReadOnlyMemory<byte>(rented, 0, length), context.RequestAborted);
                            }
                            finally
                            {
                                global::System.Buffers.ArrayPool<byte>.Shared.Return(rented);
                            }
                        }

                        // "br" when accepted, else "gzip", else null. Honors q=0 ("br;q=0" means not br).
                        private static string? ChooseEncoding(global::Microsoft.Extensions.Primitives.StringValues acceptEncoding)
                        {
                            string? found = null;
                            foreach (var header in acceptEncoding)
                            {
                                if (header is null) continue;
                                foreach (var item in header.Split(','))
                                {
                                    var parts = item.Split(';');
                                    var name = parts[0].Trim();
                                    var refused = false;
                                    for (var i = 1; i < parts.Length; i++)
                                    {
                                        var parameter = parts[i].Trim();
                                        if (parameter.StartsWith("q=", global::System.StringComparison.OrdinalIgnoreCase)
                                            && double.TryParse(parameter.Substring(2), global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out var q)
                                            && q <= 0)
                                            refused = true;
                                    }
                                    if (refused) continue;
                                    if (string.Equals(name, "br", global::System.StringComparison.OrdinalIgnoreCase)) return "br";
                                    if (string.Equals(name, "gzip", global::System.StringComparison.OrdinalIgnoreCase)) found = "gzip";
                                }
                            }
                            return found;
                        }

                        private static async global::System.Threading.Tasks.Task<T?> ReadAsync<T>(global::Microsoft.AspNetCore.Http.HttpContext context, global::System.Text.Json.JsonSerializerOptions json)
                            where T : class
                        {
                            if (!global::Microsoft.AspNetCore.Http.HttpRequestJsonExtensions.HasJsonContentType(context.Request) || !KnownCharset(context.Request.ContentType))
                            {
                                await Problem(context, 415, "The request body must be JSON (Content-Type: application/json).");
                                return null;
                            }
                            try
                            {
                                var request = await global::Microsoft.AspNetCore.Http.HttpRequestJsonExtensions.ReadFromJsonAsync<T>(context.Request, json, context.RequestAborted);
                                if (request is null) await Problem(context, 400, "The request body is empty or null.");
                                return request;
                            }
                            catch (global::System.Text.Json.JsonException e)
                            {
                                // The message names the JSON path and what was expected there: the caller's own input, safe to echo.
                                await Problem(context, 400, e.Message);
                                return null;
                            }
                        }

                        // Errors the endpoint itself detects (bad JSON, a missing query value) as RFC 9457 problem details, so
                        // the generated client can say what was wrong. The client reads "detail" into its exception message.
                        private static global::System.Threading.Tasks.Task Problem(global::Microsoft.AspNetCore.Http.HttpContext context, int status, string detail)
                        {
                            context.Response.StatusCode = status;
                            return global::Microsoft.AspNetCore.Http.HttpResponseJsonExtensions.WriteAsJsonAsync(context.Response,
                                new global::Microsoft.AspNetCore.Mvc.ProblemDetails { Status = status, Title = status switch { 415 => "Unsupported Media Type", 403 => "Forbidden", _ => "Bad Request" }, Detail = detail },
                                (global::System.Text.Json.JsonSerializerOptions?)null, "application/problem+json", context.RequestAborted);
                        }

                        // Fetch Metadata: browsers say where a request comes from. The generated client calls with fetch(), whose mode is
                        // cors or same-origin; a link, form, <img> or <script> on another site is navigate or no-cors. Refusing those keeps
                        // another site from making the user's browser call a GET or DELETE endpoint with the user's cookies (CSRF; JSON
                        // bodies already protect the other methods). Requests without the headers (non-browser clients, old browsers) and
                        // ones the user made directly (Sec-Fetch-Site: none, such as typing the URL) pass.
                        private static bool CrossSiteNonCors(global::Microsoft.AspNetCore.Http.HttpContext context)
                        {
                            var headers = context.Request.Headers;
                            var site = headers["Sec-Fetch-Site"];
                            return (site == "cross-site" || site == "same-site") && headers["Sec-Fetch-Mode"] != "cors";
                        }

                        // A charset ASP.NET Core cannot decode passes HasJsonContentType but makes ReadFromJsonAsync throw
                        // InvalidOperationException; answer 415 Unsupported Media Type instead of a 500.
                        private static bool KnownCharset(string? contentType)
                        {
                            // What the generated client sends: skip parsing the header a second time.
                            if (string.Equals(contentType, "application/json; charset=utf-8", global::System.StringComparison.OrdinalIgnoreCase)
                                || string.Equals(contentType, "application/json", global::System.StringComparison.OrdinalIgnoreCase))
                                return true;
                            if (!global::Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var parsed) || !parsed.Charset.HasValue)
                                return true;
                            var charset = parsed.Charset.Value!;
                            if (string.Equals(charset, "utf-8", global::System.StringComparison.OrdinalIgnoreCase)) return true;
                            try { global::System.Text.Encoding.GetEncoding(charset); return true; }
                            catch (global::System.ArgumentException) { return false; }
                        }

                        // Gives the service the same AuthenticationStateProvider view of the user it gets inside a circuit.
                        private static void SetUser(global::Microsoft.AspNetCore.Http.HttpContext context)
                        {
                """);
            if (caps.HasAuthenticationState)
                sb.AppendLine("""
                                if (global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<global::Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>(context.RequestServices)
                                    is global::Microsoft.AspNetCore.Components.Authorization.IHostEnvironmentAuthenticationStateProvider host)
                                {
                                    host.SetAuthenticationState(global::System.Threading.Tasks.Task.FromResult(
                                        new global::Microsoft.AspNetCore.Components.Authorization.AuthenticationState(context.User)));
                                }
                    """);
            sb.AppendLine("        }");

            foreach (var i in interfaces)
                foreach (var m in i.Methods.Where(m => m.IsRemote))
                    EmitHandler(sb, i, m);

            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string Handler(InterfaceModel i, MethodModel m) => $"{i.SafeName}_{m.Key}";

        private static string ParameterTypes(MethodModel m) =>
            m.Parameters.Count == 0
                ? "global::System.Type.EmptyTypes"
                : "new global::System.Type[] { " + string.Join(", ", m.Parameters.Select(p => $"typeof({p.TypeOf})")) + " }";

        private static void EmitHandler(StringBuilder sb, InterfaceModel i, MethodModel m)
        {
            if (Routes.InQuery(m.HttpMethod))
            {
                EmitQueryHandler(sb, i, m);
                return;
            }
            var request = Handler(i, m) + "_Request";
            var args = string.Join(", ", m.Parameters.Select(p => p.IsCancellationToken ? "context.RequestAborted" : "request." + p.Name));
            var respond = Respond(m, args);

            sb.AppendLine($$"""

                        private static async global::System.Threading.Tasks.Task {{Handler(i, m)}}(global::Microsoft.AspNetCore.Http.HttpContext context)
                        {
                            var wire = Wire(context);
                            var json = wire.Options;
                            var request = await ReadAsync<{{request}}>(context, json);
                            if (request is null) return;
                            SetUser(context);
                            var service = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<{{i.Fqn}}>(context.RequestServices);
                            {{respond}}
                        }

                        // A member the class doesn't have (a renamed parameter, sent by a client built before the rename) is a 400,
                        // not a silent default value.
                        [global::System.Text.Json.Serialization.JsonUnmappedMemberHandling(global::System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
                        private sealed class {{request}}
                        {
                {{Shared.Properties(m, "            ")}}
                        }
                """);
        }

        private static string Respond(MethodModel m, string args)
        {
            var invoke = $"service.{m.Name}({args})";
            return m.ResultType is null
                ? $"await {invoke};\n            context.Response.StatusCode = 204;"
                : $"var result = await {invoke};\n            await WriteAsync<{m.ResultType}>(context, result, wire);";
        }

        /// <summary>
        /// GET and DELETE: each parameter is read from the query string (names compared case-insensitively) and parsed
        /// with the invariant culture, the inverse of the client's formatting. A missing required value, a value that
        /// doesn't parse, or a repeated single value answers 400. A missing optional value is null; a missing
        /// collection is empty.
        /// </summary>
        private static void EmitQueryHandler(StringBuilder sb, InterfaceModel i, MethodModel m)
        {
            var lines = new List<string>
            {
                "if (wire.RefuseCrossSite && CrossSiteNonCors(context)) { await Problem(context, 403, \"Cross-site requests must use fetch with CORS; links, forms and embedded resources from another site are refused.\"); return; }",
                "var __query = context.Request.Query;",
            };
            var args = new List<string>();
            var parameters = m.Parameters.AsSpan();
            for (var n = 0; n < parameters.Length; n++)
            {
                var p = parameters[n];
                if (p.IsCancellationToken) { args.Add("context.RequestAborted"); continue; }
                var q = p.Query!;
                var key = p.Name.TrimStart('@');
                // The 400's detail says which parameter was wrong and what it must be.
                var valid = q.Kind == "string" ? "" : $" and be a valid {(q.Kind is "integer" or "float" ? "number" : q.Kind)}";
                var problem = q.Collection.Length > 0
                    ? $"Query parameter '{key}' has an item that isn't a valid {(q.Kind is "integer" or "float" ? "number" : q.Kind)}."
                    : q.Optional
                        ? $"Query parameter '{key}' must appear at most once{valid}."
                        : $"Query parameter '{key}' is required, must appear once{valid}.";
                var BadRequest = $"{{ await Problem(context, 400, \"{problem}\"); return; }}";
                var raw = $"__s{n}";
                var value = $"__p{n}";
                lines.Add($"var {raw} = __query[\"{key}\"];");
                if (q.Collection.Length > 0)
                {
                    lines.Add($"var __a{n} = new {q.Element}[{raw}.Count];");
                    lines.Add(q.Kind == "string"
                        ? $"for (var __j = 0; __j < __a{n}.Length; __j++) __a{n}[__j] = {raw}[__j]!;"
                        : $"for (var __j = 0; __j < __a{n}.Length; __j++) if (!{TryParse(q, $"{raw}[__j]", $"out __a{n}[__j]")}) {BadRequest}");
                    lines.Add(q.Collection == "list"
                        ? $"var {value} = new global::System.Collections.Generic.List<{q.Element}>(__a{n});"
                        : $"var {value} = __a{n};");
                }
                else if (q.Kind == "string")
                {
                    lines.Add($"if ({raw}.Count > 1) {BadRequest}");
                    lines.Add($"var {value} = {raw}.Count == 1 ? {raw}[0] : null;");
                }
                else if (q.Optional)
                {
                    lines.Add($"if ({raw}.Count > 1) {BadRequest}");
                    lines.Add($"{q.Element}? {value} = null;");
                    lines.Add($"if ({raw}.Count == 1) {{ if (!{TryParse(q, $"{raw}[0]", $"out var __t{n}")}) {BadRequest} {value} = __t{n}; }}");
                }
                else
                    lines.Add($"if ({raw}.Count != 1 || !{TryParse(q, $"{raw}[0]", $"out var {value}")}) {BadRequest}");
                // A string parameter declared non-nullable still gets null when the client sent none, as over JSON.
                args.Add(q.Kind == "string" && q.Collection.Length == 0 ? value + "!" : value);
            }

            sb.AppendLine($$"""

                        private static async global::System.Threading.Tasks.Task {{Handler(i, m)}}(global::Microsoft.AspNetCore.Http.HttpContext context)
                        {
                            var wire = Wire(context);
                """);
            foreach (var line in lines)
                sb.AppendLine("            " + line);
            // GET answers may hold one user's data; without this a shared cache could keep them (browsers mostly don't).
            if (m.HttpMethod == "GET")
                sb.AppendLine("            context.Response.Headers.CacheControl = \"no-store\";");
            sb.AppendLine($$"""
                            SetUser(context);
                            var service = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<{{i.Fqn}}>(context.RequestServices);
                            {{Respond(m, string.Join(", ", args))}}
                        }
                """);
        }

        private static string TryParse(QueryInfo q, string input, string output)
        {
            const string Styles = "global::System.Globalization.DateTimeStyles";
            return q.Kind switch
            {
                "integer" => $"{q.Element}.TryParse({input}, global::System.Globalization.NumberStyles.Integer, {Shared.Invariant}, {output})",
                "float" => $"{q.Element}.TryParse({input}, global::System.Globalization.NumberStyles.Float, {Shared.Invariant}, {output})",
                "enum" => $"global::System.Enum.TryParse<{q.Element}>({input}, true, {output})",
                "datetime" => $"{q.Element}.TryParse({input}, {Shared.Invariant}, {Styles}.RoundtripKind, {output})",
                "datetimeoffset" or "dateonly" or "timeonly" => $"{q.Element}.TryParse({input}, {Shared.Invariant}, {Styles}.None, {output})",
                "timespan" => $"{q.Element}.TryParse({input}, {Shared.Invariant}, {output})",
                _ => $"{q.Element}.TryParse({input}, {output})", // bool, char, Guid
            };
        }
    }
}
