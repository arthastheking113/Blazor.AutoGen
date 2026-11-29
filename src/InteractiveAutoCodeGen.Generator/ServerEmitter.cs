using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace InteractiveAutoCodeGen.Generator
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
                    [global::System.CodeDom.Compiler.GeneratedCode("InteractiveAutoCodeGen", null)]
                    internal static class InteractiveAutoCodeGenServerExtensions
                    {
                        /// <summary>
                        /// Registers the implementation of every [Remote] interface found in this project as scoped.
                        /// An interface you have already registered is left alone.
                        /// </summary>
                        /// <param name="services">The service collection.</param>
                        /// <param name="configureJson">Adjusts the wire JSON options. The endpoints deliberately ignore the app-wide
                        /// ConfigureHttpJsonOptions / MVC (Newtonsoft) settings; pass the same method to the client's AddRemoteClients().</param>
                        public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection AddRemoteServices(
                            this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services,
                            global::System.Action<global::System.Text.Json.JsonSerializerOptions>? configureJson = null)
                        {
                            var json = NewJson();
                            configureJson?.Invoke(json);
                            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(services, new WireJson(json));
                """);
            foreach (var r in registrations)
                sb.AppendLine($"            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<{r.InterfaceFqn}, {r.ClassFqn}>(services);");
            sb.AppendLine("""
                            return services;
                        }

                        /// <summary>
                        /// Maps one POST endpoint under /_remote for every [Remote] method. Attributes on the interface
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

            var implementations = registrations.ToDictionary(r => r.InterfaceFqn, r => r.ClassFqn);
            foreach (var i in interfaces)
            {
                sb.AppendLine($"            var type_{i.SafeName} = typeof({i.Fqn});");
                var implementation = implementations.TryGetValue(i.Fqn, out var cls) ? $"typeof({cls})" : "null";
                foreach (var m in i.Methods.Where(m => m.IsRemote))
                {
                    sb.AppendLine($$"""
                                    global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(
                                        global::Microsoft.AspNetCore.Builder.EndpointRouteBuilderExtensions.MapPost(group, "{{m.Route}}", (global::Microsoft.AspNetCore.Http.RequestDelegate){{Handler(i, m)}}),
                                        Metadata(type_{{i.SafeName}}, "{{m.Name}}", {{ParameterTypes(m)}}, {{implementation}}));
                        """);
                }
            }

            sb.AppendLine("""
                            return group;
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


                        private sealed class WireJson
                        {
                            public WireJson(global::System.Text.Json.JsonSerializerOptions options) { Options = options; }
                            public global::System.Text.Json.JsonSerializerOptions Options { get; }
                        }

                        // Used when the app registers services itself instead of calling AddRemoteServices().
                        private static readonly global::System.Text.Json.JsonSerializerOptions DefaultJson = NewJson();

                        // The same defaults ASP.NET Core uses for minimal APIs: web settings, and no escaping of non-ASCII text,
                        // since responses are not embedded in HTML.
                        private static global::System.Text.Json.JsonSerializerOptions NewJson() =>
                            new(global::System.Text.Json.JsonSerializerDefaults.Web) { Encoder = global::System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

                        private static global::System.Text.Json.JsonSerializerOptions Json(global::Microsoft.AspNetCore.Http.HttpContext context) =>
                            global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<WireJson>(context.RequestServices)?.Options ?? DefaultJson;

                        private static async global::System.Threading.Tasks.Task<T?> ReadAsync<T>(global::Microsoft.AspNetCore.Http.HttpContext context, global::System.Text.Json.JsonSerializerOptions json)
                            where T : class
                        {
                            if (!global::Microsoft.AspNetCore.Http.HttpRequestJsonExtensions.HasJsonContentType(context.Request) || !KnownCharset(context.Request.ContentType))
                            {
                                context.Response.StatusCode = 415;
                                return null;
                            }
                            try
                            {
                                var request = await global::Microsoft.AspNetCore.Http.HttpRequestJsonExtensions.ReadFromJsonAsync<T>(context.Request, json, context.RequestAborted);
                                if (request is null) context.Response.StatusCode = 400;
                                return request;
                            }
                            catch (global::System.Text.Json.JsonException)
                            {
                                context.Response.StatusCode = 400;
                                return null;
                            }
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
            var request = Handler(i, m) + "_Request";
            var args = string.Join(", ", m.Parameters.Select(p => p.IsCancellationToken ? "context.RequestAborted" : "request." + p.Name));
            var invoke = $"service.{m.Name}({args})";
            var respond = m.ResultType is null
                ? $"await {invoke};\n            context.Response.StatusCode = 204;"
                : $"var result = await {invoke};\n            await global::Microsoft.AspNetCore.Http.HttpResponseJsonExtensions.WriteAsJsonAsync<{m.ResultType}>(context.Response, result, json, context.RequestAborted);";

            sb.AppendLine($$"""

                        private static async global::System.Threading.Tasks.Task {{Handler(i, m)}}(global::Microsoft.AspNetCore.Http.HttpContext context)
                        {
                            var json = Json(context);
                            var request = await ReadAsync<{{request}}>(context, json);
                            if (request is null) return;
                            SetUser(context);
                            var service = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<{{i.Fqn}}>(context.RequestServices);
                            {{respond}}
                        }

                        private sealed class {{request}}
                        {
                {{Shared.Properties(m, "            ")}}
                        }
                """);
        }
    }
}
