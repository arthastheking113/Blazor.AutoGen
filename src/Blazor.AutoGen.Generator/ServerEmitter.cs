using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Blazor.AutoGen.Generator
{
    internal static class ServerEmitter
    {
        private const string Nl = "\n";

        public static string Emit(IReadOnlyList<InterfaceModel> interfaces, IReadOnlyList<ImplementationModel> registrations, Capabilities caps,
            IReadOnlyList<ExceptionModel> exceptions, IReadOnlyList<ClientScriptModel>? scripts = null, bool scriptErrors = false)
        {
            scripts ??= new List<ClientScriptModel>();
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
                        /// <param name="configure">Sets the wire JSON options (the same changes the client makes in AddRemoteClients()),
                        /// response compression and the cross-site check. See <see cref="global::Blazor.AutoGen.RemoteServerOptions"/>.</param>
                        public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection AddRemoteServices(
                            this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services,
                            global::System.Action<global::Blazor.AutoGen.RemoteServerOptions>? configure = null)
                        {
                            var options = new global::Blazor.AutoGen.RemoteServerOptions();
                            configure?.Invoke(options);
                            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddSingleton(services, new WireJson(NewJson(options), options.CompressResponses, options.RefuseCrossSiteRequests, services) { AuthorizeInProcess = options.AuthorizeInProcessCalls, Strict = options.StrictAuthorization, Validate = options.ValidateRequests, MaxValidated = options.MaxValidatedObjects, Describe = options.DescribeEndpoints });
                """);
            foreach (var r in registrations)
                sb.AppendLine($"            global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<{r.InterfaceFqn}, {r.ClassFqn}>(services);");
            // In-process calls (prerendering, Interactive Server) never reach the endpoint and its [Authorize]: a guard wraps
            // the registered implementation and runs the same checks against the AuthenticationStateProvider's user.
            var guards = caps.HasAuthenticationState && interfaces.Count > 0;
            if (guards)
            {
                // The first call's options win, as for the rest of them.
                sb.AppendLine("            var wire = Registered(services);");
                sb.AppendLine("            if (wire.AuthorizeInProcess)");
                sb.AppendLine("            {");
                foreach (var i in interfaces)
                    sb.AppendLine($"                Guard<{i.Fqn}>(services, wire, static (sp, inner) => new {i.SafeName}_Guard(sp, inner), {i.SafeName}_Guard.__Protects);");
                sb.AppendLine("            }");
            }
            // .NET 10 tells the cookie handler not to redirect API endpoints (DisableCookieRedirect, below). Before that it
            // answers a signed-out or forbidden call with a 302 to the login page; make it 401 and 403 for remote endpoints.
            var cookieFallback = caps.HasCookieAuthentication && !caps.HasDisableCookieRedirect;
            if (cookieFallback)
                sb.AppendLine("""
                                global::Microsoft.Extensions.DependencyInjection.OptionsServiceCollectionExtensions.PostConfigureAll<global::Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(services, static o =>
                                {
                                    // Wraps the app's events, also an EventsType (resolved per request, as the handler would).
                                    if (o.Events is RemoteCookieEvents) return; // AddRemoteServices called twice
                                    o.Events = new RemoteCookieEvents(o.Events, o.EventsType);
                                    o.EventsType = null;
                                });
                    """);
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
                            var registered = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<WireJson>(endpoints.ServiceProvider);
                            if (registered?.Describe != true) // RemoteServerOptions.DescribeEndpoints
                                global::Microsoft.AspNetCore.Http.OpenApiRouteHandlerBuilderExtensions.ExcludeFromDescription(group);
                """);
            if (caps.HasDisableCookieRedirect)
                sb.AppendLine("            global::Microsoft.AspNetCore.Builder.CookieRedirectEndpointConventionBuilderExtensions.DisableCookieRedirect(group);");
            else if (cookieFallback)
                sb.AppendLine("            global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(group, RemoteEndpoint.Instance);");
            if (caps.HasSkipStatusCodePages) // UseStatusCodePagesWithReExecute (in the Blazor template) must not turn API errors into HTML pages
                sb.AppendLine("            global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(group, new global::Microsoft.AspNetCore.Mvc.SkipStatusCodePagesAttribute());");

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
                sb.AppendLine($"            var {implementation} = Implementation(endpoints.ServiceProvider, registered, type_{i.SafeName}, {declared}, {(guards ? $"{i.SafeName}_Guard.__Protects" : "null")});");
                if (guards) sb.AppendLine($"            if (registered is not null) registered.Endpoints[type_{i.SafeName}] = {implementation};");
                foreach (var m in i.Methods.Where(m => m.IsRemote))
                {
                    var map = m.HttpMethod == "POST"
                        ? $"MapPost(group, \"{m.Route}\", "
                        : $"MapMethods(group, \"{m.Route}\", new[] {{ \"{m.HttpMethod}\" }}, ";
                    sb.AppendLine($$"""
                                    Describe(registered, global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(
                                        global::Microsoft.AspNetCore.Builder.EndpointRouteBuilderExtensions.{{map}}(global::Microsoft.AspNetCore.Http.RequestDelegate){{Handler(i, m)}}),
                                        Metadata(type_{{i.SafeName}}, typeof({{m.DeclaringTypeOf}}), "{{m.Name}}", {{ParameterTypes(m)}}, {{implementation}})),
                                        "{{Handler(i, m)}}_Shape", "{{i.TypeName}}", {{Produces(m)}}, {{Accepts(i, m)}});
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

            // The [ClientOnly] script, on the app's endpoints rather than the group: conventions added to the group
            // (RequireAuthorization, say) must not keep it from pages that anyone can open.
            if (scripts.Count > 0)
                sb.AppendLine("            MapClientScript(endpoints);");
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
                        // The method may be declared by an interface the contract inherits (declaring).
                        private static object[] Metadata(global::System.Type contract, global::System.Type declaring, string method, global::System.Type[] parameterTypes, global::System.Type? implementation)
                        {
                            var contractMethod = declaring.GetMethod(method, parameterTypes)!; // parameter types pick the right overload
                            var metadata = new global::System.Collections.Generic.List<object>(contract.GetCustomAttributes(true));
                            metadata.AddRange(contractMethod.GetCustomAttributes(true));
                            if (implementation is not null)
                            {
                                metadata.AddRange(implementation.GetCustomAttributes(true));
                                var map = implementation.GetInterfaceMap(declaring);
                                metadata.AddRange(map.TargetMethods[global::System.Array.IndexOf(map.InterfaceMethods, contractMethod)].GetCustomAttributes(true));
                            }
                            return metadata.ToArray();
                        }

                        // The class the app actually registered for the contract, so its attributes ([Authorize]...) become
                        // endpoint metadata even when it lives in another project or was registered by hand. Falls back to the
                        // class this project declares when the registrations can't be read (no AddRemoteServices(), a factory).
                        // protects: whether the class (null: unknown) has [Authorize] data for a remote method; null when
                        // AddRemoteServices() puts no in-process guards in place.
                        private static global::System.Type? Implementation(global::System.IServiceProvider provider,
                            WireJson? wire, global::System.Type contract, global::System.Type? declared, global::System.Func<global::System.Type?, bool>? protects)
                        {
                            var services = wire?.Services;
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
                                // A guard (AuthorizeInProcessCalls) stands for the class it wraps; null when that was a factory.
                                var guarded = wire!.Guarded.TryGetValue(descriptor, out var wrapped);
                                var type = guarded ? wrapped : descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType();
                                // Only when there is an [Authorize] to skip: a singleton without one loses nothing.
                                var inProcessUnchecked = protects is not null && wire.AuthorizeInProcess && !guarded && protects(type);
                                // A factory gets one message (it names the factory, the real cause), not one for each problem.
                                if (type is null)
                                {
                                    Unverifiable(provider, wire, "{Interface} is registered with a factory, so its endpoints can't read the attributes of the class it makes, such as [Authorize]."
                                        + (guarded
                                            ? " They are still checked for each call, endpoint calls included, by the in-process check of the class's [Authorize]; but endpoint-level authorization (schemes, route group conventions, OpenAPI) doesn't see them. Register the class itself (AddScoped<IMyService, MyService>()) or put the attributes on the interface methods."
                                            : " Put them on the interface methods or the route group (MapRemoteServices().RequireAuthorization()), or register the class itself (AddScoped<IMyService, MyService>()) before AddRemoteServices().")
                                        + (inProcessUnchecked ? " It is also registered as a singleton or after AddRemoteServices(), so [Authorize] isn't checked for its in-process calls (prerendering, Interactive Server)." : ""), contract);
                                    return declared;
                                }
                                if (inProcessUnchecked)
                                    Unverifiable(provider, wire, "{Interface} is registered as a singleton or after AddRemoteServices(), so [Authorize] isn't checked for its in-process calls (prerendering, Interactive Server). Register it as scoped or transient, before AddRemoteServices().", contract);
                                return type;
                            }
                            return declared;
                        }

                        // RemoteServerOptions.DescribeEndpoints. ApiExplorer reads an endpoint's parameters from a MethodInfo in its metadata:
                        // a generated method (shape) with the parameters as they travel (route, query, a JSON body object, multipart form
                        // parts). The response comes from produces metadata, the tag is the interface's name.
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The server isn't trimmed.")]
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The server isn't trimmed.")]
                        private static void Describe(WireJson? wire, global::Microsoft.AspNetCore.Builder.IEndpointConventionBuilder endpoint, string shape, string tag, object[] produces, object? accepts)
                        {
                            if (wire?.Describe != true) return;
                            var method = typeof(BlazorAutoGenServerExtensions).GetMethod(shape, global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Static)!;
                            global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(endpoint, method, new global::Microsoft.AspNetCore.Http.TagsAttribute(tag));
                            global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(endpoint, produces);
                            if (accepts is not null) global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(endpoint, accepts);
                """);
            // ASP.NET Core 9+ reads the parameters from IParameterBindingMetadata (what minimal APIs add), not the MethodInfo.
            if (caps.HasParameterBindingMetadata)
                sb.AppendLine("""
                                var nullability = new global::System.Reflection.NullabilityInfoContext();
                                foreach (var parameter in method.GetParameters())
                                    global::Microsoft.AspNetCore.Builder.RoutingEndpointConventionBuilderExtensions.WithMetadata(endpoint, new __Binding(parameter, nullability));
                            }

                            private sealed class __Binding : global::Microsoft.AspNetCore.Http.Metadata.IParameterBindingMetadata
                            {
                                public __Binding(global::System.Reflection.ParameterInfo parameter, global::System.Reflection.NullabilityInfoContext nullability)
                                {
                                    ParameterInfo = parameter;
                                    IsOptional = global::System.Nullable.GetUnderlyingType(parameter.ParameterType) is not null
                                                 || !parameter.ParameterType.IsValueType && nullability.Create(parameter).WriteState == global::System.Reflection.NullabilityState.Nullable;
                                }
                                public string Name => ParameterInfo.Name!;
                                // Route and query values are parsed from text; the body and files aren't.
                                public bool HasTryParse => ParameterInfo.GetCustomAttributes(typeof(__RouteValue), false).Length > 0 || ParameterInfo.GetCustomAttributes(typeof(__QueryValue), false).Length > 0;
                                public bool HasBindAsync => false;
                                public global::System.Reflection.ParameterInfo ParameterInfo { get; }
                                public bool IsOptional { get; }
                            }
                    """);
            else
                sb.AppendLine("        }");
            sb.AppendLine("""

                        [global::System.AttributeUsage(global::System.AttributeTargets.Parameter)]
                        private sealed class __RouteValue : global::System.Attribute, global::Microsoft.AspNetCore.Http.Metadata.IFromRouteMetadata { public string? Name => null; }
                        [global::System.AttributeUsage(global::System.AttributeTargets.Parameter)]
                        private sealed class __QueryValue : global::System.Attribute, global::Microsoft.AspNetCore.Http.Metadata.IFromQueryMetadata { public string? Name => null; }
                        [global::System.AttributeUsage(global::System.AttributeTargets.Parameter)]
                        private sealed class __BodyValue : global::System.Attribute, global::Microsoft.AspNetCore.Http.Metadata.IFromBodyMetadata { public bool AllowEmpty => false; }
                        [global::System.AttributeUsage(global::System.AttributeTargets.Parameter)]
                        private sealed class __FormValue : global::System.Attribute, global::Microsoft.AspNetCore.Http.Metadata.IFromFormMetadata
                        {
                            public __FormValue(string? name = null) { Name = name; }
                            public string? Name { get; }
                        }

                        // RemoteServerOptions.ValidateRequests: the DataAnnotations of one remote method's parameters, read on first use.
                        private sealed class Checks
                        {
                            private readonly global::System.Type _declaring;
                            private readonly string _method;
                            private readonly global::System.Type[] _types;
                            private (string Name, global::System.ComponentModel.DataAnnotations.ValidationAttribute[] Rules)[]? _parameters;

                            public Checks(global::System.Type declaring, string method, global::System.Type[] types)
                            {
                                _declaring = declaring;
                                _method = method;
                                _types = types;
                            }

                            // Whether a call can have anything to validate: a parameter with rules, or one whose type is walked
                            // (a DTO, a collection of them). Methods taking only numbers, strings, Guids... skip validation, with no
                            // allocation. Decided once: whether a type is walked doesn't depend on the JSON options.
                            private int _needed; // 0 unknown, 1 no, 2 yes
                            public bool Needed(global::System.Text.Json.JsonSerializerOptions json)
                            {
                                if (_needed == 0)
                                    _needed = global::System.Array.Exists(Parameters, p => p.Rules.Length > 0)
                                              || global::System.Array.Exists(_types, t => !NotValidated(t) && (t == typeof(object) || (t.IsInterface || t.IsAbstract) && !typeof(global::System.Collections.IEnumerable).IsAssignableFrom(t) || ShapeOf(t, json).Kind != 0)) ? 2 : 1; // an interface or base type (not a collection) may carry a DTO
                                return _needed == 2;
                            }

                            [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The server isn't trimmed.")]
                            public (string Name, global::System.ComponentModel.DataAnnotations.ValidationAttribute[] Rules)[] Parameters => _parameters ??= global::System.Array.ConvertAll(
                                _declaring.GetMethod(_method, _types)!.GetParameters(),
                                static p => (p.Name!, NotValidated(p.ParameterType)
                                    ? global::System.Array.Empty<global::System.ComponentModel.DataAnnotations.ValidationAttribute>()
                                    : (global::System.ComponentModel.DataAnnotations.ValidationAttribute[])global::System.Attribute.GetCustomAttributes(p, typeof(global::System.ComponentModel.DataAnnotations.ValidationAttribute), true)));

                            // Files and cancellation tokens aren't validated (the handler passes null for them; a missing file is a 400 already).
                            private static bool NotValidated(global::System.Type t) =>
                                t == typeof(global::System.Threading.CancellationToken) || typeof(global::System.IO.Stream).IsAssignableFrom(t)
                                || t.FullName == "Microsoft.AspNetCore.Components.Forms.IBrowserFile";
                        }

                        // How a type is validated: not at all (numbers, strings, framework types), item by item (collections), or as an
                        // object (its members' attributes, its own attributes and IValidatableObject, then its members). Read once per type.
                        private sealed class Shape
                        {
                            public static readonly Shape Skip = new(0, global::System.Array.Empty<Member>(), global::System.Array.Empty<global::System.ComponentModel.DataAnnotations.ValidationAttribute>());
                            public static readonly Shape Items = new(1, global::System.Array.Empty<Member>(), global::System.Array.Empty<global::System.ComponentModel.DataAnnotations.ValidationAttribute>());
                            public Shape(int kind, Member[] members, global::System.ComponentModel.DataAnnotations.ValidationAttribute[] rules) { Kind = kind; Members = members; Rules = rules; }
                            public int Kind { get; }  // 0 skip, 1 items, 2 object
                            public Member[] Members { get; }
                            public global::System.ComponentModel.DataAnnotations.ValidationAttribute[] Rules { get; } // the type's own
                        }

                        // A property or field JSON fills, with its wire name and rules.
                        private sealed class Member
                        {
                            public Member(global::System.Reflection.MemberInfo info, global::System.Type type, string name, string display, global::System.ComponentModel.DataAnnotations.ValidationAttribute[] rules)
                            { Info = info; Type = type; Name = name; Display = display; Rules = rules; }
                            public global::System.Reflection.MemberInfo Info { get; }
                            public global::System.Type Type { get; }
                            public string Name { get; }
                            public string Display { get; }
                            public global::System.ComponentModel.DataAnnotations.ValidationAttribute[] Rules { get; }
                            public object? Get(object o) => Info is global::System.Reflection.PropertyInfo p ? p.GetValue(o) : ((global::System.Reflection.FieldInfo)Info).GetValue(o);
                        }

                        // By JSON options (wire names, fields, creation handling depend on them; one process can host apps with
                        // different options), then by type. Weak, so an app's options and shapes go with it.
                        private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<global::System.Text.Json.JsonSerializerOptions, global::System.Collections.Concurrent.ConcurrentDictionary<global::System.Type, Shape>> Shapes = new();

                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "The server isn't trimmed.")]
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The server isn't trimmed.")]
                        private static Shape ShapeOf(global::System.Type type, global::System.Text.Json.JsonSerializerOptions json) => Shapes.GetValue(json, static _ => new()).GetOrAdd(type, static (key, json) =>
                        {
                            var t = global::System.Nullable.GetUnderlyingType(key) ?? key;
                            if (Plain(t)) return Shape.Skip;
                            // IAsyncEnumerable<T> (a parameter JSON reads as one array): its items, when they can hold rules.
                            if (AsyncItem(t) is { } asyncItem) return Plain(global::System.Nullable.GetUnderlyingType(asyncItem) ?? asyncItem) ? Shape.Skip : Shape.Items;
                            if (typeof(global::System.Collections.IEnumerable).IsAssignableFrom(t))
                            {
                                // Only collections of something validatable: a byte[] or List<int> isn't walked item by item.
                                var item = t.IsArray ? t.GetElementType() : null;
                                foreach (var i in t.GetInterfaces())
                                    if (i.IsGenericType && i.GetGenericTypeDefinition() == typeof(global::System.Collections.Generic.IEnumerable<>)) { item = i.GetGenericArguments()[0]; break; }
                                if (item is { IsGenericType: true } pair && pair.GetGenericTypeDefinition() == typeof(global::System.Collections.Generic.KeyValuePair<,>)) item = pair.GetGenericArguments()[1];
                                if (item is not null) item = global::System.Nullable.GetUnderlyingType(item) ?? item;
                                return item is not null && Plain(item) && !typeof(global::System.Collections.IEnumerable).IsAssignableFrom(item) ? Shape.Skip : Shape.Items;
                            }
                            if (Framework(t)) return Shape.Skip;
                            var bound = Bound(t);
                            var populate = json.PreferredObjectCreationHandling == global::System.Text.Json.Serialization.JsonObjectCreationHandling.Populate
                                           || Has<global::System.Text.Json.Serialization.JsonObjectCreationHandlingAttribute>(t, a => a.Handling == global::System.Text.Json.Serialization.JsonObjectCreationHandling.Populate);
                            var members = new global::System.Collections.Generic.List<Member>();
                            foreach (var p in t.GetProperties(global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.Instance))
                            {
                                if (!p.CanRead || p.GetIndexParameters().Length > 0) continue;
                                // What JSON fills: a settable property, [JsonInclude], a constructor parameter, or (with Populate)
                                // a read-only object or collection. Computed getters are never run (they may throw, or return a
                                // new object each time and never end), nor are their rules checked: the client can't set them.
                                var fills = p.GetSetMethod() is not null || Has<global::System.Text.Json.Serialization.JsonIncludeAttribute>(p) || bound.ContainsKey(p.Name)
                                            || !p.PropertyType.IsValueType && (populate || Has<global::System.Text.Json.Serialization.JsonObjectCreationHandlingAttribute>(p, a => a.Handling == global::System.Text.Json.Serialization.JsonObjectCreationHandling.Populate));
                                if (fills) Add(members, p, p.PropertyType, json, bound);
                            }
                            foreach (var f in t.GetFields(global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.Instance))
                                if ((json.IncludeFields || Has<global::System.Text.Json.Serialization.JsonIncludeAttribute>(f)) && (!f.IsInitOnly || bound.ContainsKey(f.Name)))
                                    Add(members, f, f.FieldType, json, bound);
                            return new Shape(2, members.ToArray(), (global::System.ComponentModel.DataAnnotations.ValidationAttribute[])global::System.Attribute.GetCustomAttributes(t, typeof(global::System.ComponentModel.DataAnnotations.ValidationAttribute), true));
                        }, json);

                        private static void Add(global::System.Collections.Generic.List<Member> members, global::System.Reflection.MemberInfo m, global::System.Type type, global::System.Text.Json.JsonSerializerOptions json,
                            global::System.Collections.Generic.Dictionary<string, global::System.Reflection.ParameterInfo> bound)
                        {
                            if (Has<global::System.Text.Json.Serialization.JsonIgnoreAttribute>(m, a => a.Condition == global::System.Text.Json.Serialization.JsonIgnoreCondition.Always)) return;
                            var name = (global::System.Attribute.GetCustomAttribute(m, typeof(global::System.Text.Json.Serialization.JsonPropertyNameAttribute)) as global::System.Text.Json.Serialization.JsonPropertyNameAttribute)?.Name
                                       ?? json.PropertyNamingPolicy?.ConvertName(m.Name) ?? m.Name;
                            bound.TryGetValue(m.Name, out var parameter);
                            var display = (global::System.Attribute.GetCustomAttribute(m, typeof(global::System.ComponentModel.DataAnnotations.DisplayAttribute)) as global::System.ComponentModel.DataAnnotations.DisplayAttribute)?.GetName()
                                          ?? (parameter is null ? null : (global::System.Attribute.GetCustomAttribute(parameter, typeof(global::System.ComponentModel.DataAnnotations.DisplayAttribute)) as global::System.ComponentModel.DataAnnotations.DisplayAttribute)?.GetName())
                                          ?? m.Name;
                            var rules = (global::System.ComponentModel.DataAnnotations.ValidationAttribute[])global::System.Attribute.GetCustomAttributes(m, typeof(global::System.ComponentModel.DataAnnotations.ValidationAttribute), true);
                            // A positional record's rules sit on its constructor parameter (record Line([Range(1, 9)] int Quantity)), as MVC reads them.
                            if (parameter is not null
                                && global::System.Attribute.GetCustomAttributes(parameter, typeof(global::System.ComponentModel.DataAnnotations.ValidationAttribute), true) is { Length: > 0 } more)
                            {
                                var all = new global::System.ComponentModel.DataAnnotations.ValidationAttribute[rules.Length + more.Length];
                                rules.CopyTo(all, 0);
                                more.CopyTo(all, rules.Length);
                                rules = all;
                            }
                            members.Add(new Member(m, type, name, display, rules));
                        }

                        private static bool Has<T>(global::System.Reflection.MemberInfo m, global::System.Func<T, bool>? test = null) where T : global::System.Attribute =>
                            global::System.Attribute.GetCustomAttribute(m, typeof(T)) is T a && (test is null || test(a));

                        // The constructor parameters (by name) JSON fills members through (matched ignoring case, as JSON does):
                        // a [JsonConstructor] one, else, for a class without a public parameterless constructor, its only public one.
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "The server isn't trimmed.")]
                        private static global::System.Collections.Generic.Dictionary<string, global::System.Reflection.ParameterInfo> Bound(global::System.Type t)
                        {
                            global::System.Reflection.ConstructorInfo? ctor = null;
                            foreach (var c in t.GetConstructors(global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Instance))
                                if (Has<global::System.Text.Json.Serialization.JsonConstructorAttribute>(c)) ctor = c;
                            if (ctor is null && !t.IsValueType)
                            {
                                var open = t.GetConstructors();
                                if (open.Length == 1 && open[0].GetParameters().Length > 0) ctor = open[0];
                            }
                            var names = new global::System.Collections.Generic.Dictionary<string, global::System.Reflection.ParameterInfo>(global::System.StringComparer.OrdinalIgnoreCase);
                            if (ctor is not null)
                                foreach (var p in ctor.GetParameters())
                                    if (p.Name is { } n) names[n] = p;
                            return names;
                        }

                        // Values with nothing to validate inside: numbers, strings, enums and framework types (Guid, DateTime, JsonElement...);
                        // object and framework collections are looked into.
                        private static bool Plain(global::System.Type t) =>
                            t.IsPrimitive || t.IsEnum || t.IsPointer || t == typeof(string) || t == typeof(decimal)
                            || Framework(t) && t != typeof(object) && !typeof(global::System.Collections.IEnumerable).IsAssignableFrom(t) && AsyncItem(t) is null;

                        // T of an IAsyncEnumerable<T>, or null.
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "The server isn't trimmed.")]
                        private static global::System.Type? AsyncItem(global::System.Type t)
                        {
                            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(global::System.Collections.Generic.IAsyncEnumerable<>)) return t.GetGenericArguments()[0];
                            foreach (var i in t.GetInterfaces())
                                if (i.IsGenericType && i.GetGenericTypeDefinition() == typeof(global::System.Collections.Generic.IAsyncEnumerable<>)) return i.GetGenericArguments()[0];
                            return null;
                        }

                        // The items of an IAsyncEnumerable<T> argument, to validate. JSON reads such a parameter into a list it
                        // enumerates again for the service, so reading it here takes nothing away.
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "The server isn't trimmed.")]
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The server isn't compiled ahead of time.")]
                        private static async global::System.Threading.Tasks.Task<object> BufferAsync(object items, global::System.Type item)
                        {
                            var list = new global::System.Collections.Generic.List<object?>();
                            var method = typeof(BlazorAutoGenServerExtensions).GetMethod(nameof(BufferItemsAsync), global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Static)!.MakeGenericMethod(item);
                            await (global::System.Threading.Tasks.Task)method.Invoke(null, new object[] { items, list })!;
                            return list;
                        }

                        private static async global::System.Threading.Tasks.Task BufferItemsAsync<T>(global::System.Collections.Generic.IAsyncEnumerable<T> items, global::System.Collections.Generic.List<object?> into)
                        {
                            await foreach (var each in items) into.Add(each);
                        }

                        private static bool Framework(global::System.Type t) =>
                            t.Namespace is { } ns && (ns == "System" || ns.StartsWith("System.") || ns == "Microsoft" || ns.StartsWith("Microsoft."));

                        // Validates the arguments of one call; false after answering 400 with validation problem details.
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The server isn't trimmed.")]
                        private static async global::System.Threading.Tasks.Task<bool> ValidAsync(global::Microsoft.AspNetCore.Http.HttpContext context, WireJson wire, Checks checks, object?[] arguments)
                        {
                            global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<string>>? errors = null;
                            var parameters = checks.Parameters;
                            // One budget for the whole request, not one per argument.
                            global::System.Collections.Generic.HashSet<object>? seen = null; // made when an object is walked
                            for (var i = 0; i < arguments.Length; i++)
                            {
                                var (name, rules) = parameters[i];
                                var value = arguments[i];
                                if (value is not null && ShapeOf(value.GetType(), wire.Options).Kind == 1 && AsyncItem(value.GetType()) is { } item) // cached check first
                                    value = await BufferAsync(value, item);
                                if (rules.Length > 0)
                                {
                                    var results = new global::System.Collections.Generic.List<global::System.ComponentModel.DataAnnotations.ValidationResult>();
                                    var validation = new global::System.ComponentModel.DataAnnotations.ValidationContext(arguments, context.RequestServices, null) { MemberName = name, DisplayName = name };
                                    if (!global::System.ComponentModel.DataAnnotations.Validator.TryValidateValue(value!, validation, results, rules))
                                        foreach (var r in results) AddError(ref errors, name, r.ErrorMessage);
                                }
                                if (value is not null && ShapeOf(value.GetType(), wire.Options).Kind != 0)
                                {
                                    seen ??= new global::System.Collections.Generic.HashSet<object>(global::System.Collections.Generic.ReferenceEqualityComparer.Instance);
                                    var path = new global::System.Collections.Generic.List<(string? Name, int Index, object? Key)> { (name, -1, null) };
                                    ValidateValue(value, path, context.RequestServices, wire.Options, ref errors, seen, wire.MaxValidated, 0);
                                }
                            }
                            if (errors is null) return true;
                            await ValidationProblem(context, errors);
                            return false;
                        }

                        // Recursive, like MVC's validation: the object's own rules, then its properties, collection items and dictionary values.
                        [global::System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The server isn't trimmed.")]
                        // path: the JSON path as segments (a name, an index or a dictionary key), made into text only for an error.
                        private static void ValidateValue(object value, global::System.Collections.Generic.List<(string? Name, int Index, object? Key)> path, global::System.IServiceProvider services, global::System.Text.Json.JsonSerializerOptions json,
                            ref global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<string>>? errors, global::System.Collections.Generic.HashSet<object> seen, int limit, int depth)
                        {
                            var shape = ShapeOf(value.GetType(), json);
                            if (shape.Kind == 0) return;
                            // The depth cap (JSON's own, so whatever it reads is walked) and the node budget (seen holds every object
                            // visited) bound the walk. Past either, the request fails: what isn't walked isn't validated.
                            if (depth >= (json.MaxDepth == 0 ? 64 : json.MaxDepth) || seen.Count >= limit)
                            {
                                if (errors?.ContainsKey("$") != true)
                                    AddError(ref errors, "$", $"The request holds too many objects (over {limit}) or is nested too deeply to validate. Send less, raise RemoteServerOptions.MaxValidatedObjects, or turn off RemoteServerOptions.ValidateRequests.");
                                return;
                            }
                            if (!seen.Add(value)) return;
                            if (shape.Kind == 1)
                            {
                                if (value is global::System.Collections.IDictionary dictionary)
                                {
                                    foreach (global::System.Collections.DictionaryEntry entry in dictionary)
                                        if (entry.Value is { } item)
                                            Descend(item, (null, -1, entry.Key), path, services, json, ref errors, seen, limit, depth);
                                    return;
                                }
                                // An IAsyncEnumerable<T> inside a DTO (only parameters are read ahead) isn't walked.
                                if (value is not global::System.Collections.IEnumerable sequence) return;
                                var index = 0;
                                foreach (var each in sequence)
                                {
                                    (string? Name, int Index, object? Key) at = (null, index++, null);
                                    var item = each;
                                    if (item is null) continue;
                                    // A pair of a generic dictionary that isn't an IDictionary (IReadOnlyDictionary): its value, at its key.
                                    var type = item.GetType();
                                    if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(global::System.Collections.Generic.KeyValuePair<,>))
                                    {
                                        at = (null, -1, type.GetProperty("Key")!.GetValue(item));
                                        item = type.GetProperty("Value")!.GetValue(item);
                                        if (item is null) continue;
                                    }
                                    Descend(item, at, path, services, json, ref errors, seen, limit, depth);
                                }
                                return;
                            }
                            // Like Validator.TryValidateObject, but over the members JSON fills (not computed or ignored ones): the
                            // members' rules, then, if they pass, the type's rules, then, if those pass, IValidatableObject.
                            global::System.Collections.Generic.List<global::System.ComponentModel.DataAnnotations.ValidationResult>? results = null;
                            var failed = false;
                            var values = shape.Members.Length == 0 ? global::System.Array.Empty<object?>() : new object?[shape.Members.Length];
                            for (var m = 0; m < shape.Members.Length; m++)
                            {
                                var member = shape.Members[m];
                                // Plain structs without rules aren't read (boxing them is all it would do); a nullable one is looked at as its value type.
                                var type = global::System.Nullable.GetUnderlyingType(member.Type) ?? member.Type;
                                if (member.Rules.Length == 0 && type.IsValueType && ShapeOf(type, json).Kind == 0) continue;
                                var child = values[m] = member.Get(value);
                                if (member.Rules.Length == 0) continue;
                                (results ??= new()).Clear();
                                var context = new global::System.ComponentModel.DataAnnotations.ValidationContext(value, services, null) { MemberName = member.Info.Name, DisplayName = member.Display };
                                if (!global::System.ComponentModel.DataAnnotations.Validator.TryValidateValue(child!, context, results, member.Rules))
                                {
                                    failed = true;
                                    var key = PathText(path, member.Name);
                                    foreach (var r in results) AddError(ref errors, key, r.ErrorMessage);
                                }
                            }
                            if (!failed && (shape.Rules.Length > 0 || value is global::System.ComponentModel.DataAnnotations.IValidatableObject))
                            {
                                (results ??= new()).Clear();
                                var context = new global::System.ComponentModel.DataAnnotations.ValidationContext(value, services, null);
                                if (shape.Rules.Length > 0 && !global::System.ComponentModel.DataAnnotations.Validator.TryValidateValue(value, context, results, shape.Rules))
                                    failed = true;
                                else if (value is global::System.ComponentModel.DataAnnotations.IValidatableObject validatable)
                                    foreach (var r in validatable.Validate(context))
                                        if (r != global::System.ComponentModel.DataAnnotations.ValidationResult.Success) results.Add(r);
                                foreach (var r in results)
                                {
                                    var any = false;
                                    foreach (var name in r.MemberNames)
                                    {
                                        any = true;
                                        var wireName = global::System.Array.Find(shape.Members, x => x.Info.Name == name)?.Name ?? json.PropertyNamingPolicy?.ConvertName(name) ?? name;
                                        AddError(ref errors, PathText(path, wireName), r.ErrorMessage);
                                    }
                                    if (!any) AddError(ref errors, PathText(path, null), r.ErrorMessage);
                                }
                            }
                            for (var m = 0; m < shape.Members.Length; m++)
                                if (values[m] is { } child)
                                    Descend(child, (shape.Members[m].Name, -1, null), path, services, json, ref errors, seen, limit, depth);
                        }

                        private static void Descend(object value, (string? Name, int Index, object? Key) segment, global::System.Collections.Generic.List<(string? Name, int Index, object? Key)> path,
                            global::System.IServiceProvider services, global::System.Text.Json.JsonSerializerOptions json,
                            ref global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<string>>? errors, global::System.Collections.Generic.HashSet<object> seen, int limit, int depth)
                        {
                            path.Add(segment);
                            ValidateValue(value, path, services, json, ref errors, seen, limit, depth + 1);
                            path.RemoveAt(path.Count - 1);
                        }

                        // order.lines[1].quantity, dictionary values as lines[key]; then the member name, if any.
                        private static string PathText(global::System.Collections.Generic.List<(string? Name, int Index, object? Key)> path, string? member)
                        {
                            var text = new global::System.Text.StringBuilder();
                            foreach (var (name, index, key) in path)
                            {
                                if (name is not null) text.Append(text.Length == 0 ? "" : ".").Append(name);
                                else if (index >= 0) text.Append('[').Append(index).Append(']');
                                else text.Append('[').Append(key).Append(']');
                            }
                            if (member is not null) text.Append(text.Length == 0 ? "" : ".").Append(member);
                            return text.ToString();
                        }

                        private static void AddError(ref global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<string>>? errors, string key, string? message)
                        {
                            errors ??= new global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<string>>(global::System.StringComparer.Ordinal);
                            if (!errors.TryGetValue(key, out var list)) errors[key] = list = new global::System.Collections.Generic.List<string>();
                            list.Add(message ?? "The value is invalid.");
                        }

                        // 400 as ASP.NET Core's ValidationProblemDetails: "errors" by JSON path, and a "detail" that lists them, which the
                        // generated client puts into its exception message.
                        private static async global::System.Threading.Tasks.Task ValidationProblem(global::Microsoft.AspNetCore.Http.HttpContext context,
                            global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<string>> errors)
                        {
                            var detail = new global::System.Text.StringBuilder();
                            foreach (var (key, messages) in errors)
                                foreach (var message in messages)
                                    detail.Append(detail.Length == 0 ? "" : " ").Append(key).Append(": ").Append(message);
                            var body = new global::System.Buffers.ArrayBufferWriter<byte>();
                            using (var writer = new global::System.Text.Json.Utf8JsonWriter(body, new global::System.Text.Json.JsonWriterOptions { Encoder = global::System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                            {
                                writer.WriteStartObject();
                                writer.WriteString("type", "https://tools.ietf.org/html/rfc9110#section-15.5.1");
                                writer.WriteString("title", "One or more validation errors occurred.");
                                writer.WriteNumber("status", 400);
                                writer.WriteString("detail", detail.ToString());
                                writer.WriteStartObject("errors");
                                foreach (var (key, messages) in errors)
                                {
                                    writer.WriteStartArray(key);
                                    foreach (var message in messages) writer.WriteStringValue(message);
                                    writer.WriteEndArray();
                                }
                                writer.WriteEndObject();
                                writer.WriteEndObject();
                            }
                            context.Response.StatusCode = 400;
                            context.Response.ContentType = "application/problem+json";
                            await context.Response.Body.WriteAsync(body.WrittenMemory, context.RequestAborted);
                        }

                        // A registration whose authorization can't be fully checked: an error with StrictAuthorization, else a warning.
                        private static void Unverifiable(global::System.IServiceProvider provider, WireJson wire, string message, global::System.Type contract)
                        {
                            if (wire.Strict)
                                throw new global::System.InvalidOperationException("Blazor.AutoGen: " + message.Replace("{Interface}", contract.FullName)
                                    + " RemoteServerOptions.StrictAuthorization makes this an error; turn it off to only log a warning.");
                            Warn(provider, message, contract);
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
                            // The guards AddRemoteServices() put in place of registrations, and the class each wraps (null: a factory).
                            public global::System.Collections.Generic.Dictionary<global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor, global::System.Type?> Guarded { get; } = new();
                            public bool AuthorizeInProcess { get; init; }
                            public bool Strict { get; init; }
                            public bool Validate { get; init; }
                            // The class each contract's endpoint metadata ([Authorize]) was read from (MapRemoteServices), so an
                            // endpoint keeps the in-process guard when the service is another class (a factory registration).
                            public global::System.Collections.Generic.Dictionary<global::System.Type, global::System.Type?> Endpoints { get; } = new();
                            public int MaxValidated { get; init; } = 100000;
                            public bool Describe { get; init; }
                        }

                        // Used when the app registers services itself instead of calling AddRemoteServices().
                        private static readonly WireJson DefaultWire = new(NewJson(new global::Blazor.AutoGen.RemoteServerOptions()), false, true, null) { Validate = true };

                        // The options' JSON (minimal API defaults plus the app's changes), with the request types' metadata ahead
                        // of the app's resolvers.
                        private static global::System.Text.Json.JsonSerializerOptions NewJson(global::Blazor.AutoGen.RemoteServerOptions options)
                        {
                            Configure(options.Json, new ServerJson());
                            return options.Json;
                        }

                        private static WireJson Wire(global::Microsoft.AspNetCore.Http.HttpContext context) =>
                            global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<WireJson>(context.RequestServices) ?? DefaultWire;

                        private static async global::System.Threading.Tasks.Task WriteAsync<T>(global::Microsoft.AspNetCore.Http.HttpContext context, T value, WireJson wire)
                        {
                            if (!wire.Compress)
                            {
                                await global::Microsoft.AspNetCore.Http.HttpResponseJsonExtensions.WriteAsJsonAsync<T>(context.Response, value, Info<T>(wire.Options), null, context.RequestAborted);
                                return;
                            }
                            // Into a pooled buffer: a large response would otherwise allocate a new array (on the large object heap) per request.
                            using var json = new PooledBuffer();
                            // The writer options the serializer itself derives from the JsonSerializerOptions, as WriteAsJsonAsync uses.
                            var writerOptions = new global::System.Text.Json.JsonWriterOptions
                            {
                                Encoder = wire.Options.Encoder,
                                Indented = wire.Options.WriteIndented,
                                MaxDepth = wire.Options.MaxDepth,
                                SkipValidation = true, // as the serializer's own writer: its output is valid by construction
                            #if NET9_0_OR_GREATER
                                IndentCharacter = wire.Options.IndentCharacter,
                                IndentSize = wire.Options.IndentSize,
                                NewLine = wire.Options.NewLine,
                            #endif
                            };
                            using (var writer = new global::System.Text.Json.Utf8JsonWriter(json, writerOptions))
                                global::System.Text.Json.JsonSerializer.Serialize(writer, value, Info<T>(wire.Options));
                            await WriteCompressedAsync(context, json.Written);
                        }

                        private sealed class PooledBuffer : global::System.Buffers.IBufferWriter<byte>, global::System.IDisposable
                        {
                            private byte[] _buffer = global::System.Buffers.ArrayPool<byte>.Shared.Rent(4096);
                            private int _length;

                            public global::System.ReadOnlyMemory<byte> Written => new(_buffer, 0, _length);
                            public void Advance(int count) => _length += count;
                            public global::System.Memory<byte> GetMemory(int sizeHint = 0)
                            {
                                Ensure(sizeHint); // first: it may swap the array
                                return new(_buffer, _length, _buffer.Length - _length);
                            }

                            public global::System.Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;

                            private void Ensure(int sizeHint)
                            {
                                if (sizeHint < 1) sizeHint = 1;
                                if (_buffer.Length - _length < sizeHint)
                                {
                                    var bigger = global::System.Buffers.ArrayPool<byte>.Shared.Rent(global::System.Math.Max(_buffer.Length * 2, _length + sizeHint));
                                    global::System.Buffer.BlockCopy(_buffer, 0, bigger, 0, _length);
                                    global::System.Buffers.ArrayPool<byte>.Shared.Return(_buffer);
                                    _buffer = bigger;
                                }
                            }

                            public void Dispose() => global::System.Buffers.ArrayPool<byte>.Shared.Return(_buffer);
                        }

                        // IAsyncEnumerable<T>: a JSON array whose items reach the client as they are produced: whatever is written
                        // is flushed before waiting for the next one (never compressed, which would hold items back). A null
                        // sequence is an empty array.
                        private static async global::System.Threading.Tasks.Task WriteItemsAsync<T>(global::Microsoft.AspNetCore.Http.HttpContext context,
                            global::System.Collections.Generic.IAsyncEnumerable<T>? items, WireJson wire)
                        {
                            await using var enumerator = items?.GetAsyncEnumerator(context.RequestAborted);
                            // Nothing is written before the first item, so a failure until then is still an ordinary error
                            // response (a 500 the client reports), not a 200 cut short. A producer slow to start doesn't hold the
                            // headers back, though (a proxy may give up on a response without them): after a second the array
                            // starts without it.
                            var first = enumerator?.MoveNextAsync() ?? default;
                            var start = false;
                            if (!first.IsCompleted)
                            {
                                var pending = first.AsTask();
                                // Cancelled once decided, so a fast producer doesn't leave the timer running.
                                using (var delay = global::System.Threading.CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted))
                                {
                                    start = await global::System.Threading.Tasks.Task.WhenAny(pending, global::System.Threading.Tasks.Task.Delay(1000, delay.Token)) != pending;
                                    delay.Cancel();
                                }
                                first = new global::System.Threading.Tasks.ValueTask<bool>(pending);
                            }
                            // Unless the array had to start, the first item is awaited before anything is written: a failure
                            // then leaves the response untouched for the host's 500.
                            var more = !start && await first;
                            context.Response.ContentType = "application/json; charset=utf-8";
                            var body = context.Response.BodyWriter;
                            var info = Info<T>(wire.Options);
                            using var writer = new global::System.Text.Json.Utf8JsonWriter(body, new global::System.Text.Json.JsonWriterOptions { Encoder = wire.Options.Encoder, Indented = wire.Options.WriteIndented });
                            writer.WriteStartArray();
                            var flushed = 0L;
                            if (start)
                            {
                                writer.Flush();
                                await FlushAsync(body, first, context.RequestAborted);
                                flushed = writer.BytesCommitted;
                                more = await first;
                            }
                            while (more)
                            {
                                global::System.Text.Json.JsonSerializer.Serialize(writer, enumerator!.Current, info);
                                var next = enumerator.MoveNextAsync();
                                // Also every 16 KB, so a producer that never waits doesn't buffer the whole response
                                // (and the pipe's backpressure slows it down to the client's pace).
                                if (!next.IsCompleted || writer.BytesCommitted + writer.BytesPending - flushed > 16384)
                                {
                                    writer.Flush();
                                    // A space ends the last token: without it a reader can't tell 1 from the start of 12.
                                    global::System.Buffers.BuffersExtensions.Write(body, new byte[] { 32 });
                                    await FlushAsync(body, next, context.RequestAborted);
                                    flushed = writer.BytesCommitted;
                                }
                                more = await next;
                            }
                            writer.WriteEndArray();
                            writer.Flush();
                        }

                        // Flushes while the producer makes its next item. If the flush fails (the client left), that item is
                        // awaited before the enumerator is disposed: disposing a running async iterator throws, and its
                        // finally blocks would never run.
                        private static async global::System.Threading.Tasks.Task FlushAsync(global::System.IO.Pipelines.PipeWriter body,
                            global::System.Threading.Tasks.ValueTask<bool> next, global::System.Threading.CancellationToken cancellationToken)
                        {
                            try
                            {
                                await body.FlushAsync(cancellationToken);
                            }
                            catch
                            {
                                try { await next; } catch { } // the flush's error is the one that matters
                                throw;
                            }
                        }

                        // Task<Stream>: the stream is the body, then disposed. A null stream is 204 No Content.
                        private static async global::System.Threading.Tasks.Task WriteStreamAsync(global::Microsoft.AspNetCore.Http.HttpContext context, global::System.IO.Stream? stream)
                        {
                            if (stream is null)
                            {
                                context.Response.StatusCode = 204;
                                return;
                            }
                            await using (stream)
                            {
                                context.Response.ContentType = "application/octet-stream";
                                if (stream.CanSeek) context.Response.ContentLength = stream.Length - stream.Position;
                                await stream.CopyToAsync(context.Response.Body, context.RequestAborted);
                            }
                        }

                        // Task<RemoteFile>: the file's stream is the body, its name and media type the headers, then it is disposed.
                        // A null file is 204 No Content. The name goes in both forms (filename and the UTF-8 filename*).
                        private static async global::System.Threading.Tasks.Task WriteFileAsync(global::Microsoft.AspNetCore.Http.HttpContext context, global::Blazor.AutoGen.RemoteFile? file)
                        {
                            if (file is null)
                            {
                                context.Response.StatusCode = 204;
                                return;
                            }
                            await using (file)
                            {
                                var stream = file.Content;
                                // A media type that doesn't parse (an upload's own header, say) would fail the response: octet-stream then.
                                context.Response.ContentType = global::Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(file.ContentType, out var media) ? media.ToString() : "application/octet-stream";
                                // Always an attachment, never sniffed: the content type may come from an upload, and a browser
                                // opening this URL must not render HTML (or script) as the app's own page.
                                var disposition = new global::Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("attachment");
                                // Control characters can't be in a header (a name taken from an upload may have them): left out.
                                var fileName = file.FileName is null ? null : new string(global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Where(file.FileName, c => c >= ' ' && c != '\u007f')));
                                if (!string.IsNullOrEmpty(fileName)) disposition.SetHttpFileName(fileName);
                                context.Response.Headers.ContentDisposition = disposition.ToString();
                                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                                // A client on another origin (CORS) only sees the headers a response exposes; the client needs
                                // Content-Disposition for the file name. (A CORS policy with its own WithExposedHeaders replaces this.)
                                global::Microsoft.AspNetCore.Http.HeaderDictionaryExtensions.Append(context.Response.Headers, "Access-Control-Expose-Headers", "Content-Disposition");
                                // A seekable stream's own length wins: a wrong Length would abort the response mid-body.
                                context.Response.ContentLength = stream.CanSeek ? stream.Length - stream.Position : file.Length;
                                await stream.CopyToAsync(context.Response.Body, context.RequestAborted);
                            }
                        }

                        // AddRemoteServices(o => o.CompressResponses = true). Small bodies aren't worth it: compression has a fixed cost
                        // and can even make a few bytes larger.
                        private const int MinimumCompressedSize = 1024;

                        private static async global::System.Threading.Tasks.Task WriteCompressedAsync(global::Microsoft.AspNetCore.Http.HttpContext context, global::System.ReadOnlyMemory<byte> json)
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
                                        compressor.Write(json.Span);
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
                                var request = await global::Microsoft.AspNetCore.Http.HttpRequestJsonExtensions.ReadFromJsonAsync<T>(context.Request, Info<T>(json), context.RequestAborted);
                                if (request is null) await Problem(context, 400, "The request body is empty or null.");
                                return request;
                            }
                            catch (global::System.Text.Json.JsonException e)
                            {
                                // The message names the JSON path and what was expected there: the caller's own input, safe to echo.
                                await Problem(context, 400, e.Message);
                                return null;
                            }
                            // A DTO's constructor or setter refused a value; or the JSON can't be read into the type (NotSupportedException:
                            // an abstract or polymorphic value without its $type, say). Both are the caller's input.
                            catch (global::System.Exception e) when (e is global::System.ArgumentException or global::System.NotSupportedException)
                            {
                                await Problem(context, 400, e.Message);
                                return null;
                            }
                            catch (global::Microsoft.AspNetCore.Http.BadHttpRequestException e) // past MaxRequestBodySize (413), too slow (408)
                            {
                                await Problem(context, e.StatusCode, e.Message);
                                return null;
                            }
                        }

                        // A body with files: multipart/form-data from the generated client, the JSON fields in its "json" part.
                        // Null after answering 4xx. The form (and its files) is read with ASP.NET Core's limits: FormOptions, and
                        // Kestrel's MaxRequestBodySize (30 MB by default).
                        private static async global::System.Threading.Tasks.Task<(T?, global::Microsoft.AspNetCore.Http.IFormCollection?)> ReadFormAsync<T>(global::Microsoft.AspNetCore.Http.HttpContext context, global::System.Text.Json.JsonSerializerOptions json)
                            where T : class
                        {
                            if (!context.Request.HasFormContentType || context.Request.ContentType?.StartsWith("multipart/form-data", global::System.StringComparison.OrdinalIgnoreCase) != true)
                            {
                                await Problem(context, 415, "The request body must be multipart/form-data.");
                                return (null, null);
                            }
                            // A form on another site can send multipart/form-data with the user's cookies; it can't add this header (CSRF).
                            if (!context.Request.Headers.ContainsKey("X-Blazor-AutoGen"))
                            {
                                await Problem(context, 403, "Uploads need the X-Blazor-AutoGen header, which the generated client sends; a form or link from another site can't.");
                                return (null, null);
                            }
                            try
                            {
                                var form = await context.Request.ReadFormAsync(context.RequestAborted);
                                if (form["json"] is not { Count: 1 } text)
                                {
                                    await Problem(context, 400, "The multipart body must have one part named \"json\" with the other parameters.");
                                    return (null, null);
                                }
                                // Async, as the JSON body is read: an IAsyncEnumerable<T> parameter can't be read synchronously.
                                using var part = new global::System.IO.MemoryStream(global::System.Text.Encoding.UTF8.GetBytes(text[0]!));
                                var request = await global::System.Text.Json.JsonSerializer.DeserializeAsync<T>(part, Info<T>(json), context.RequestAborted);
                                if (request is null) await Problem(context, 400, "The \"json\" part is empty or null.");
                                return (request, form);
                            }
                            catch (global::System.Text.Json.JsonException e)
                            {
                                await Problem(context, 400, e.Message);
                                return (null, null);
                            }
                            // A DTO's constructor or setter refused a value; or the JSON can't be read into the type (NotSupportedException:
                            // an abstract or polymorphic value without its $type, say). Both are the caller's input.
                            catch (global::System.Exception e) when (e is global::System.ArgumentException or global::System.NotSupportedException)
                            {
                                await Problem(context, 400, e.Message);
                                return (null, null);
                            }
                            catch (global::System.IO.InvalidDataException e) // a malformed body, or past FormOptions' limits
                            {
                                await Problem(context, 400, e.Message);
                                return (null, null);
                            }
                            catch (global::Microsoft.AspNetCore.Http.BadHttpRequestException e) // past MaxRequestBodySize: 413
                            {
                                await Problem(context, e.StatusCode, e.Message);
                                return (null, null);
                            }
                        }

                        // Errors the endpoint itself detects (bad JSON, a missing query value) as RFC 9457 problem details, so
                        // the generated client can say what was wrong. The client reads "detail" into its exception message.
                        private static async global::System.Threading.Tasks.Task Problem(global::Microsoft.AspNetCore.Http.HttpContext context, int status, string detail)
                        {
                            var body = new global::System.Buffers.ArrayBufferWriter<byte>();
                            using (var writer = new global::System.Text.Json.Utf8JsonWriter(body, new global::System.Text.Json.JsonWriterOptions { Encoder = global::System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                            {
                                writer.WriteStartObject();
                                writer.WriteString("title", status switch { 415 => "Unsupported Media Type", 403 => "Forbidden", 413 => "Payload Too Large", 408 => "Request Timeout", _ => "Bad Request" });
                                writer.WriteNumber("status", status);
                                writer.WriteString("detail", detail);
                                writer.WriteEndObject();
                            }
                            context.Response.StatusCode = status;
                            context.Response.ContentType = "application/problem+json";
                            await context.Response.Body.WriteAsync(body.WrittenMemory, context.RequestAborted);
                        }

                        // Fetch Metadata: browsers say where a request comes from. A cross-site or same-site request must carry the
                        // X-Blazor-AutoGen header, which the generated client sends: a link, form, <img> or <script> on another site
                        // can't add it, and a fetch() from another origin can only after a CORS preflight the app's policy allows. Even a
                        // CORS fetch without it would run a GET with the user's cookies (the browser only hides the answer), so it is
                        // refused too (CSRF; JSON bodies already protect the other methods). Requests without the headers (non-browser
                        // clients, old browsers) and ones the user made directly (Sec-Fetch-Site: none, such as typing the URL) pass.
                        private static bool CrossSiteWithoutHeader(global::Microsoft.AspNetCore.Http.HttpContext context)
                        {
                            var headers = context.Request.Headers;
                            var site = headers["Sec-Fetch-Site"];
                            return (site == "cross-site" || site == "same-site") && !headers.ContainsKey("X-Blazor-AutoGen");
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

            if (exceptions.Count > 0)
                sb.AppendLine($$"""

                        // [RemoteException] types, most derived first: the status, and the name the client knows the type by.
                        private static (int Status, string Id)? RemoteException(global::System.Exception e) => e switch
                        {
                {{string.Concat(exceptions.Select(x => $"            {x.Fqn} => ({x.Status}, \"{x.Id}\"),{Nl}"))}}            _ => null,
                        };

                        // Problem details with the exception's message and name, which the generated client turns back into it.
                        private static async global::System.Threading.Tasks.Task RemoteProblem(global::Microsoft.AspNetCore.Http.HttpContext context, int status, string id, string message)
                        {
                            var body = new global::System.Buffers.ArrayBufferWriter<byte>();
                            using (var writer = new global::System.Text.Json.Utf8JsonWriter(body, new global::System.Text.Json.JsonWriterOptions { Encoder = global::System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                            {
                                writer.WriteStartObject();
                                writer.WriteString("title", global::Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status));
                                writer.WriteNumber("status", status);
                                writer.WriteString("detail", message);
                                writer.WriteString("exception", id);
                                writer.WriteEndObject();
                            }
                            // A file or stream answer that failed on its first read set these already: the length would cut
                            // this body short (or abort it), and the name would make it a download.
                            context.Response.ContentLength = null;
                            context.Response.Headers.Remove("Content-Disposition");
                            context.Response.StatusCode = status;
                            context.Response.ContentType = "application/problem+json";
                            await context.Response.Body.WriteAsync(body.WrittenMemory, context.RequestAborted);
                        }
                """);

            var requests = new List<string>();
            foreach (var i in interfaces)
                foreach (var m in i.Methods.Where(m => m.IsRemote))
                    if (EmitHandler(sb, i, m, guards, exceptions.Count > 0) is { } request) requests.Add(request);

            // Hands System.Text.Json the metadata of the request types; everything else goes to the app's resolvers.
            sb.AppendLine("""

                        private sealed class ServerJson : global::System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver
                        {
                            public global::System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(global::System.Type type, global::System.Text.Json.JsonSerializerOptions options)
                            {
                """);
            foreach (var request in requests)
                sb.AppendLine($"                if (type == typeof({request})) return {request}_Info(options);");
            sb.AppendLine("""
                                return null;
                            }
                        }
                """);
            sb.AppendLine(Shared.JsonHelpers);
            if (cookieFallback)
                sb.AppendLine("""
                            // Marks remote endpoints, for the cookie handler's redirect events (before .NET 10).
                            private sealed class RemoteEndpoint { public static readonly RemoteEndpoint Instance = new(); }

                            private static bool IsRemote(global::Microsoft.AspNetCore.Http.HttpContext context) =>
                                global::Microsoft.AspNetCore.Http.EndpointHttpContextExtensions.GetEndpoint(context)?.Metadata.GetMetadata<RemoteEndpoint>() is not null;

                            private static global::System.Threading.Tasks.Task Status(global::Microsoft.AspNetCore.Http.HttpResponse response, int status)
                            {
                                response.StatusCode = status;
                                return global::System.Threading.Tasks.Task.CompletedTask;
                            }

                            // The app's cookie events, except that remote endpoints get 401 or 403 instead of a redirect. Each event's
                            // delegate starts out forwarding to the app's events, so one set later (a PostConfigure after
                            // AddRemoteServices) replaces it, and one that calls the delegate it replaced still reaches them.
                            private sealed class RemoteCookieEvents : global::Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationEvents
                            {
                                private readonly global::Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationEvents _events;
                                private readonly global::System.Type? _type;

                                public RemoteCookieEvents(global::Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationEvents events, global::System.Type? type)
                                {
                                    _events = events;
                                    _type = type;
                                    OnRedirectToLogin = c => App(c.HttpContext).RedirectToLogin(c);
                                    OnRedirectToAccessDenied = c => App(c.HttpContext).RedirectToAccessDenied(c);
                                    OnRedirectToLogout = c => App(c.HttpContext).RedirectToLogout(c);
                                    OnRedirectToReturnUrl = c => App(c.HttpContext).RedirectToReturnUrl(c);
                                    OnValidatePrincipal = c => App(c.HttpContext).ValidatePrincipal(c);
                                    OnCheckSlidingExpiration = c => App(c.HttpContext).CheckSlidingExpiration(c);
                                    OnSigningIn = c => App(c.HttpContext).SigningIn(c);
                                    OnSignedIn = c => App(c.HttpContext).SignedIn(c);
                                    OnSigningOut = c => App(c.HttpContext).SigningOut(c);
                                }

                                private global::Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationEvents App(global::Microsoft.AspNetCore.Http.HttpContext context) =>
                                    _type is null ? _events : (global::Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationEvents)global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService(context.RequestServices, _type);

                                public override global::System.Threading.Tasks.Task RedirectToLogin(global::Microsoft.AspNetCore.Authentication.RedirectContext<global::Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions> c) =>
                                    IsRemote(c.HttpContext) ? Status(c.Response, 401) : base.RedirectToLogin(c);
                                public override global::System.Threading.Tasks.Task RedirectToAccessDenied(global::Microsoft.AspNetCore.Authentication.RedirectContext<global::Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions> c) =>
                                    IsRemote(c.HttpContext) ? Status(c.Response, 403) : base.RedirectToAccessDenied(c);
                            }
                    """);
            if (interfaces.Any(i => i.Methods.Any(m => m.IsRemote && m.Parameters.Any(p => p.File == "browser"))))
                sb.AppendLine(BrowserFile);
            if (guards)
            {
                sb.AppendLine(GuardHelpers);
                foreach (var i in interfaces) EmitGuard(sb, i);
            }

            if (scripts.Count > 0)
                sb.AppendLine($$"""
                            private static void MapClientScript(global::Microsoft.AspNetCore.Routing.IEndpointRouteBuilder endpoints)
                            {
                                // The script is minified by the generator, and compressed here once, as small as Brotli and gzip make it
                                // (and again when Hot Reload changes it).
                                static global::System.Tuple<string, byte[], byte[], byte[]> Compress(string script)
                                {
                                    var plain = global::System.Text.Encoding.UTF8.GetBytes(script);
                                    return global::System.Tuple.Create(script, plain,
                                        Compressed(plain, static s => new global::System.IO.Compression.BrotliStream(s, global::System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true)),
                                        Compressed(plain, static s => new global::System.IO.Compression.GZipStream(s, global::System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true)));
                                }
                                var served = Compress(global::BlazorAutoGenScripts.Script);
                                var endpoint = global::Microsoft.AspNetCore.Builder.EndpointRouteBuilderExtensions.MapMethods(endpoints, "{{ClientOnly.Route}}", new[] { "GET", "HEAD" }, (global::Microsoft.AspNetCore.Http.RequestDelegate)(context =>
                                {
                                    var response = context.Response;
                                    var encoding = ChooseEncoding(context.Request.Headers.AcceptEncoding);
                                    var now = served;
                                    if (!ReferenceEquals(now.Item1, global::BlazorAutoGenScripts.Script)) served = now = Compress(global::BlazorAutoGenScripts.Script);
                                    // A strong ETag per representation: the Brotli, gzip and plain bytes differ.
                                    var etag = encoding == "br" ? "\"" + global::BlazorAutoGenScripts.Version + "-br\""
                                        : encoding == "gzip" ? "\"" + global::BlazorAutoGenScripts.Version + "-gzip\""
                                        : "\"" + global::BlazorAutoGenScripts.Version + "\"";
                                    response.Headers.ETag = etag;
                                    // The versioned URL (BlazorAutoGenScripts.Src) never changes content: browsers keep it. Any other is revalidated.
                                    response.Headers.CacheControl = context.Request.Query["v"] == global::BlazorAutoGenScripts.Version ? "public, max-age=31536000, immutable" : "no-cache";
                                    response.Headers["X-Content-Type-Options"] = "nosniff";
                                    global::Microsoft.AspNetCore.Http.HeaderDictionaryExtensions.Append(response.Headers, "Vary", "Accept-Encoding");
                                    // One or a list of ETags, weak ones (W/"...", after a compressing proxy) included, or *.
                                    var ifNoneMatch = context.Request.Headers.IfNoneMatch.ToString();
                                    if (ifNoneMatch.Contains(etag, global::System.StringComparison.Ordinal) || ifNoneMatch.Trim() == "*")
                                    {
                                        response.StatusCode = 304;
                                        return global::System.Threading.Tasks.Task.CompletedTask;
                                    }
                                    response.ContentType = "text/javascript; charset=utf-8";
                                    var bytes = encoding == "br" ? now.Item3 : encoding == "gzip" ? now.Item4 : now.Item2;
                                    if (encoding is not null) response.Headers.ContentEncoding = encoding;
                                    response.ContentLength = bytes.Length;
                                    return global::Microsoft.AspNetCore.Http.HttpMethods.IsHead(context.Request.Method)
                                        ? global::System.Threading.Tasks.Task.CompletedTask
                                        : response.Body.WriteAsync(bytes, 0, bytes.Length, context.RequestAborted);
                                }));
                                global::Microsoft.AspNetCore.Builder.AuthorizationEndpointConventionBuilderExtensions.AllowAnonymous(endpoint);
                                global::Microsoft.AspNetCore.Http.OpenApiRouteHandlerBuilderExtensions.ExcludeFromDescription(endpoint);
                            }

                            private static byte[] Compressed(byte[] data, global::System.Func<global::System.IO.Stream, global::System.IO.Stream> compressor)
                            {
                                using var buffer = new global::System.IO.MemoryStream();
                                using (var stream = compressor(buffer)) stream.Write(data, 0, data.Length);
                                return buffer.ToArray();
                            }
                    """);

            sb.AppendLine("    }");
            sb.AppendLine("}");
            // (Every [ClientOnly] class has errors: the script tag in App.razor still compiles, so they are the only ones shown.)
            if (scripts.Count > 0 || scriptErrors)
            {
                var bundle = scripts.Count > 0 ? ClientOnly.Bundle(scripts) : "";
                var version = ClientOnly.Version(bundle);
                sb.AppendLine($$"""

                    /// <summary>The script with this app's [ClientOnly] methods, translated to JavaScript, which MapRemoteServices() serves.</summary>
                    [global::System.CodeDom.Compiler.GeneratedCode("Blazor.AutoGen", null)]
                    internal static class BlazorAutoGenScripts
                    {
                        /// <summary>
                        /// The script's address, for App.razor: <c>&lt;script src="@BlazorAutoGenScripts.Src"&gt;&lt;/script&gt;</c>,
                        /// after blazor.web.js. It changes whenever the script does, so browsers can keep each version.
                        /// </summary>
                        public static string Src => "{{ClientOnly.Route}}?v={{version}}";

                        /// <summary>The script's version: a hash of its content.</summary>
                        public static string Version => "{{version}}";

                        /// <summary>The script.</summary>
                        public static string Script => {{Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(bundle, quote: true)}};
                    }
                    """);
            }
            return sb.ToString();
        }

        // An uploaded file as Blazor's IBrowserFile, so the service gets the same type InputFile gives it in a circuit.
        private const string BrowserFile = """
                    private sealed class FormBrowserFile : global::Microsoft.AspNetCore.Components.Forms.IBrowserFile
                    {
                        private readonly global::Microsoft.AspNetCore.Http.IFormFile _file;

                        public FormBrowserFile(global::Microsoft.AspNetCore.Http.IFormFile file)
                        {
                            _file = file;
                            LastModified = global::Microsoft.Net.Http.Headers.HeaderUtilities.TryParseDate(file.Headers.LastModified.ToString(), out var date) ? date : default;
                        }

                        public string Name => _file.FileName;
                        public global::System.DateTimeOffset LastModified { get; }
                        public long Size => _file.Length;
                        public string ContentType => _file.ContentType ?? "";

                        // Same contract as InputFile's: a file larger than maxAllowedSize throws.
                        public global::System.IO.Stream OpenReadStream(long maxAllowedSize = 512000, global::System.Threading.CancellationToken cancellationToken = default) =>
                            Size > maxAllowedSize
                                ? throw new global::System.IO.IOException($"Supplied file with size {Size} bytes exceeds the maximum of {maxAllowedSize} bytes.")
                                : _file.OpenReadStream();
                    }
            """;

        // The method's name with '_' escaped as "_1" (as SafeName does), and "__n" for the n-th overload, after a "__": no method
        // name (Guard, Get_Request, Find_2 next to Find overloads) can collide with another or with the generated members
        // (_Guard, _Request, _Info, _Shape, _Checks), since only these separators produce "__".
        private static string Handler(InterfaceModel i, MethodModel m) =>
            $"{i.SafeName}__{m.Name.Replace("_", "_1")}{(m.Key == m.Name ? "" : "__" + m.Key.Substring(m.Key.LastIndexOf('_') + 1))}";

        private const string ResolveService = "var service = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<{0}>(context.RequestServices);";

        /// <summary>
        /// With in-process guards, first thing in the handler: the service, unwrapped. The endpoint has already authorized
        /// the request against the metadata of the class it read; another class (a factory registration, one the endpoint
        /// couldn't see) has its [Authorize] checked here, against the request's user, before the request is read or
        /// validated, so a caller it refuses gets 401 or 403 and nothing about the request's rules.
        /// </summary>
        private static string Resolve(InterfaceModel i, MethodModel m, bool guards)
        {
            if (!guards) return "";
            var k = i.Methods.Where(x => x.IsRemote).ToList().IndexOf(m);
            // The user first: the service's constructor (or a factory) may read AuthenticationStateProvider.
            return "SetUser(context);\n            " + string.Format(ResolveService, i.Fqn) + $$"""

                            if (service is {{i.SafeName}}_Guard __g)
                            {
                                if (!wire.Endpoints.TryGetValue(typeof({{i.Fqn}}), out var __e) || __e != __g.Inner.GetType())
                                    try { await __g.__AuthorizeAsync({{k}}, "{{i.TypeName}}.{{m.Name}}", context); }
                                    catch (global::System.UnauthorizedAccessException e) when (e.Data.Contains(RefusedMarker))
                                    {
                                        context.Response.StatusCode = context.User.Identity?.IsAuthenticated == true ? 403 : 401;
                                        return;
                                    }
                                SetUser(context); // the user its schemes authenticated, if they differ from the default one
                                service = __g.Inner;
                            }
                """;
        }

        /// <summary>
        /// Calls the service and writes the answer. With in-process guards, a refusal by a guarded service it calls is 401 or 403.
        /// With [RemoteException] types, one the service throws before the answer started is problem details the client
        /// throws again.
        /// </summary>
        private static string Call(InterfaceModel i, MethodModel m, bool guards, bool catches, string args)
        {
            var call = Call(i, m, guards, args);
            if (!catches) return call;
            // JSON and items go through the response pipe, which holds what it was given until a flush, without
            // starting the response: problem details after it would be a corrupt body. Their content type is set just
            // before the first write, so none means nothing was written; one a middleware set earlier is cleared first (the
            // answer replaces it anyway). A file or stream is copied through Body, which flushes every write.
            var copied = m.FileResult || m.StreamResult;
            var unwritten = copied ? "" : " && context.Response.ContentType is null";
            var clear = copied ? "" : "context.Response.ContentType = null;\n            ";
            return $$"""
                {{clear}}try
                            {
                                {{call.Replace("\n", "\n    ")}}
                            }
                            catch (global::System.Exception e) when (!context.Response.HasStarted{{unwritten}} && RemoteException(e) is { } __x)
                            {
                                await RemoteProblem(context, __x.Status, __x.Id, e.Message);
                            }
                """;
        }

        private static string Call(InterfaceModel i, MethodModel m, bool guards, string args)
        {
            if (!guards) return string.Format(ResolveService, i.Fqn) + "\n            " + Respond(m, args);
            return $$"""
                try
                            {
                                {{Respond(m, args).Replace("\n", "\n    ")}}
                            }
                            catch (global::System.UnauthorizedAccessException e) when (e.Data.Contains(RefusedMarker) && !context.Response.HasStarted)
                            {
                                context.Response.StatusCode = context.User.Identity?.IsAuthenticated == true ? 403 : 401;
                            }
                """;
        }

        private const string GuardHelpers = """
                    // Key of the registration a guard wraps: the app's own, moved aside.
                    private static readonly object InnerKey = new();

                    private static WireJson Registered(global::Microsoft.Extensions.DependencyInjection.IServiceCollection services)
                    {
                        foreach (var d in services)
                            if (d.ServiceType == typeof(WireJson) && !d.IsKeyedService) return (WireJson)d.ImplementationInstance!;
                        throw new global::System.InvalidOperationException("Blazor.AutoGen: AddRemoteServices() registered no options.");
                    }

                    // Puts a guard in place of the last registration of T. That registration moves to a keyed one the guard
                    // resolves, so the container still creates and disposes it. Registrations made after AddRemoteServices()
                    // aren't guarded, nor are singletons: a singleton outlives every user and can't read a scope's.
                    private static void Guard<T>(global::Microsoft.Extensions.DependencyInjection.IServiceCollection services, WireJson wire,
                        global::System.Func<global::System.IServiceProvider, T, T> wrap, global::System.Func<global::System.Type?, bool> protects) where T : class
                    {
                        for (var i = services.Count - 1; i >= 0; i--)
                        {
                            var d = services[i];
                            if (d.ServiceType != typeof(T) || d.IsKeyedService) continue;
                            if (wire.Guarded.ContainsKey(d)) return;
                            if (d.Lifetime == global::Microsoft.Extensions.DependencyInjection.ServiceLifetime.Singleton)
                            {
                                // MapRemoteServices() warns about one that has [Authorize]. StrictAuthorization fails here already, so an
                                // app that never maps the endpoints (Interactive Server only) is covered for singletons registered before
                                // AddRemoteServices(); registrations made after it (and factories) are only seen by MapRemoteServices().
                                if (wire.Strict && protects(d.ImplementationType ?? d.ImplementationInstance?.GetType()))
                                    throw new global::System.InvalidOperationException($"Blazor.AutoGen: {typeof(T).FullName} is registered as a singleton, so [Authorize] isn't checked for its in-process calls (prerendering, Interactive Server). Register it as scoped or transient. RemoteServerOptions.StrictAuthorization makes this an error; turn it off to only log a warning.");
                                return;
                            }
                            if (d.ImplementationType is { } type)
                                services.Add(new global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor(typeof(T), InnerKey, type, d.Lifetime));
                            else if (d.ImplementationFactory is { } factory)
                                services.Add(new global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor(typeof(T), InnerKey, (sp, _) => factory(sp), d.Lifetime));
                            else return;
                            var guard = new global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor(typeof(T),
                                sp => wrap(sp, (T)global::Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions.GetRequiredKeyedService(sp, typeof(T), InnerKey)),
                                d.Lifetime);
                            services[i] = guard;
                            wire.Guarded[guard] = d.ImplementationType;
                            return;
                        }
                    }

                    // The authorization data that applies to a method, as for its endpoint: [Authorize] (IAuthorizeData) and
                    // requirement attributes (IAuthorizationRequirementData), from the interface method and the implementation
                    // class and method. Null when there is none, or [AllowAnonymous] is there.
                    private static object[]? Rule(global::System.Type contract, global::System.Type declaring,
                        string method, global::System.Type[] parameterTypes, global::System.Type? implementation)
                    {
                        var data = new global::System.Collections.Generic.List<object>();
                        foreach (var item in Metadata(contract, declaring, method, parameterTypes, implementation))
                        {
                            if (item is global::Microsoft.AspNetCore.Authorization.IAllowAnonymous) return null;
                            if (item is global::Microsoft.AspNetCore.Authorization.IAuthorizeData or global::Microsoft.AspNetCore.Authorization.IAuthorizationRequirementData) data.Add(item);
                        }
                        return data.Count == 0 ? null : data.ToArray();
                    }

                    private static async global::System.Threading.Tasks.Task AuthorizeAsync(global::System.IServiceProvider services,
                        object[] rule, string method, global::Microsoft.AspNetCore.Http.HttpContext? caller = null)
                    {
                        // As the authorization middleware builds an endpoint's policy: [Authorize] data, then the requirements.
                        var authorize = new global::System.Collections.Generic.List<global::Microsoft.AspNetCore.Authorization.IAuthorizeData>();
                        var requirements = new global::System.Collections.Generic.List<global::Microsoft.AspNetCore.Authorization.IAuthorizationRequirement>();
                        foreach (var item in rule)
                        {
                            if (item is global::Microsoft.AspNetCore.Authorization.IAuthorizeData a) authorize.Add(a);
                            if (item is global::Microsoft.AspNetCore.Authorization.IAuthorizationRequirementData r) requirements.AddRange(r.GetRequirements());
                        }
                        var policy = authorize.Count == 0 ? null : await global::Microsoft.AspNetCore.Authorization.AuthorizationPolicy.CombineAsync(
                            global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider>(services), authorize);
                        if (requirements.Count > 0)
                        {
                            var required = new global::Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().AddRequirements(requirements.ToArray()).Build();
                            policy = policy is null ? required : global::Microsoft.AspNetCore.Authorization.AuthorizationPolicy.Combine(policy, required);
                        }
                        // An endpoint call hands over its request: its user, or, for a policy that names authentication schemes,
                        // the user those schemes authenticate, as the authorization middleware would.
                        var user = caller is null ? await CurrentUserAsync(services) : caller.User;
                        if (caller is not null && policy is { AuthenticationSchemes.Count: > 0 })
                        {
                            // As PolicyEvaluator: a later scheme's identities first, and the result becomes the request's user
                            // (an empty one when no scheme authenticates), so 401/403 and the service see it too.
                            var identities = new global::System.Collections.Generic.List<global::System.Security.Claims.ClaimsIdentity>();
                            foreach (var scheme in policy.AuthenticationSchemes)
                            {
                                var authenticated = await global::Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.AuthenticateAsync(caller, scheme);
                                if (authenticated.Principal is not null) identities.InsertRange(0, authenticated.Principal.Identities);
                            }
                            user = new global::System.Security.Claims.ClaimsPrincipal(identities.Count > 0 ? identities : new[] { new global::System.Security.Claims.ClaimsIdentity() });
                            caller.User = user;
                        }
                        // The request as the resource, as the authorization middleware passes it to handlers.
                        var result = await global::Microsoft.AspNetCore.Authorization.AuthorizationServiceExtensions.AuthorizeAsync(
                            global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Microsoft.AspNetCore.Authorization.IAuthorizationService>(services),
                            user, caller, policy!);
                        if (!result.Succeeded)
                            throw Refused(
                                (user.Identity?.IsAuthenticated == true ? $"The user '{user.Identity.Name}' is not allowed to call " : "Sign in to call ") + method
                                + ". Its [Authorize] (on the interface method or the implementation) is checked for in-process calls too: prerendering and Interactive Server.");
                    }

                    // A refusal by the in-process [Authorize] check: an UnauthorizedAccessException for callers, told apart from the
                    // runtime's own (a file the process may not open), which an endpoint must not turn into 401/403.
                    private const string RefusedMarker = "Blazor.AutoGen.Refused";

                    private static global::System.UnauthorizedAccessException Refused(string message)
                    {
                        var e = new global::System.UnauthorizedAccessException(message);
                        e.Data[RefusedMarker] = true;
                        return e;
                    }

                    // The user of the render or circuit. Outside one (a controller, a background job): the request's when
                    // IHttpContextAccessor is registered, else nobody.
                    private static async global::System.Threading.Tasks.Task<global::System.Security.Claims.ClaimsPrincipal> CurrentUserAsync(global::System.IServiceProvider services)
                    {
                        if (global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<global::Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>(services) is { } provider)
                        {
                            try { return (await provider.GetAuthenticationStateAsync()).User; }
                            catch (global::System.InvalidOperationException) { } // the server's provider throws until a render or circuit sets the user
                        }
                        return global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<global::Microsoft.AspNetCore.Http.IHttpContextAccessor>(services)?.HttpContext?.User
                               ?? new global::System.Security.Claims.ClaimsPrincipal(new global::System.Security.Claims.ClaimsIdentity());
                    }
            """;

        /// <summary>
        /// The guard of one interface: a [Remote] method with [Authorize] data checks the current user, then calls the
        /// wrapped implementation; everything else goes straight through. Rules are read once per implementation class.
        /// </summary>
        private static void EmitGuard(StringBuilder sb, InterfaceModel i)
        {
            var guard = i.SafeName + "_Guard";
            var remote = i.Methods.Where(m => m.IsRemote).ToList();
            var rules = string.Join(",\n                    ", remote.Select(m =>
                $"BlazorAutoGenServerExtensions.Rule(typeof({i.Fqn}), typeof({m.DeclaringTypeOf}), \"{m.Name}\", {ParameterTypes(m)}, t)"));
            sb.AppendLine($$"""

                        private sealed class {{guard}} : {{i.Fqn}}
                        {
                            private static readonly global::System.Collections.Concurrent.ConcurrentDictionary<global::System.Type, object[]?[]> Rules = new();
                            private readonly global::System.IServiceProvider _services;
                            private readonly object[]?[] _rules;
                            public readonly {{i.Fqn}} Inner;

                            public {{guard}}(global::System.IServiceProvider services, {{i.Fqn}} inner)
                            {
                                _services = services;
                                Inner = inner;
                                _rules = Rules.GetOrAdd(inner.GetType(), static t => __Rules(t));
                            }

                            private static object[]?[] __Rules(global::System.Type? t) => new object[]?[]
                            {
                                {{rules}}
                            };

                            // Whether a remote method has [Authorize] data with this class (null: only the interface's is known).
                            public static bool __Protects(global::System.Type? t) => global::System.Array.Exists(__Rules(t), static r => r is not null);

                            // An endpoint's check of this class's [Authorize] for remote method k, against the request's user, before it
                            // reads the request; the endpoint then calls Inner.
                            public global::System.Threading.Tasks.Task __AuthorizeAsync(int k, string method, global::Microsoft.AspNetCore.Http.HttpContext caller) =>
                                _rules[k] is { } rule ? BlazorAutoGenServerExtensions.AuthorizeAsync(_services, rule, method, caller) : global::System.Threading.Tasks.Task.CompletedTask;
                """);
            var k = 0;
            foreach (var m in i.Methods)
            {
                var call = $"{m.Identifier}{m.TypeParameters}({string.Join(", ", m.Parameters.Select(p => CallModifier(p.Modifier) + p.Name))})";
                var signature = $"{m.RefReturn}{m.ReturnType} {m.Declaring}.{m.Identifier}{m.TypeParameters}({Shared.Parameters(m)}){m.Constraints}";
                ClientEmitter.EmitHidden(sb, m); // the methods it hides go through this one, and its check
                if (!m.IsRemote)
                {
                    // Through its own interface: a generic method another one hides would otherwise bind to the hiding one.
                    sb.AppendLine($"            {signature} => {(m.RefReturn.Length > 0 ? "ref " : "")}(({m.Declaring})this.Inner).{call};");
                    continue;
                }
                // Public, like the client proxy, so one method also covers an inherited method it hides (new); explicit
                // only where the name could clash with the guard's own members.
                if (m.Name is not ("ToString" or "Equals" or "GetHashCode" or "GetType" or "Finalize" or "MemberwiseClone" or "ReferenceEquals" or "Inner" or "Rules")
                    && !m.Name.StartsWith("_") && m.Name != guard)
                    signature = $"public {m.ReturnType} {m.Identifier}({Shared.Parameters(m)})";
                var label = $"{i.TypeName}.{m.Name}";
                var check = $"__a{k}";
                var parameters = Shared.Parameters(m);
                var arguments = string.Join(", ", m.Parameters.Select(p => p.Name));
                if (m.Kind == ReturnKind.AsyncEnumerable)
                {
                    sb.AppendLine($$"""

                                    {{signature}} => this._rules[{{k}}] is null ? this.Inner.{{call}} : this.{{check}}({{arguments}});

                                    private async {{m.ReturnType}} {{check}}({{parameters}}{{(parameters.Length == 0 ? "" : ", ")}}[global::System.Runtime.CompilerServices.EnumeratorCancellation] global::System.Threading.CancellationToken __ct = default)
                                    {
                                        await BlazorAutoGenServerExtensions.AuthorizeAsync(this._services, this._rules[{{k}}]!, "{{label}}");
                                        var __items = this.Inner.{{call}};
                                        if (__items is null) yield break;
                                        await foreach (var __item in global::System.Threading.Tasks.TaskAsyncEnumerableExtensions.WithCancellation(__items, __ct))
                                            yield return __item;
                                    }
                        """);
                }
                else
                {
                    var body = m.ResultType is null ? $"await this.Inner.{call};" : $"return await this.Inner.{call};";
                    sb.AppendLine($$"""

                                    {{signature}} => this._rules[{{k}}] is null ? this.Inner.{{call}} : this.{{check}}({{arguments}});

                                    private async {{m.ReturnType}} {{check}}({{parameters}})
                                    {
                                        await BlazorAutoGenServerExtensions.AuthorizeAsync(this._services, this._rules[{{k}}]!, "{{label}}");
                                        {{body}}
                                    }
                        """);
                }
                k++;
            }
            // Default interface methods: the class's own version, when it has one, not the interface's body.
            foreach (var m in i.Defaults)
            {
                var call = $"{m.Identifier}{m.TypeParameters}({string.Join(", ", m.Parameters.Select(p => CallModifier(p.Modifier) + p.Name))})";
                sb.AppendLine($"            {m.RefReturn}{m.ReturnType} {m.Declaring}.{m.Identifier}{m.TypeParameters}({Shared.Parameters(m)}){m.Constraints} => {(m.RefReturn.Length > 0 ? "ref " : "")}(({m.Declaring})this.Inner).{call};");
            }
            sb.AppendLine("        }");
        }

        // A ref readonly parameter is passed on with 'in'.
        private static string CallModifier(string modifier) => modifier == "ref readonly " ? "in " : modifier;


        private static string ParameterTypes(MethodModel m) =>
            m.Parameters.Count == 0
                ? "global::System.Type.EmptyTypes"
                : "new global::System.Type[] { " + string.Join(", ", m.Parameters.Select(p => $"typeof({p.TypeOf})")) + " }";

        /// <summary>Emits the endpoint's handler; returns its JSON request type, if it has one.</summary>
        private static string? EmitHandler(StringBuilder sb, InterfaceModel i, MethodModel m, bool guards, bool catches)
        {
            EmitChecks(sb, i, m);
            if (Routes.InQuery(m.HttpMethod))
            {
                EmitQueryHandler(sb, i, m, guards, catches);
                return null;
            }
            var request = Handler(i, m) + "_Request";
            var files = m.Parameters.Any(p => p.File is not null);
            var lines = new List<string>();
            var args = new List<string>();
            var parameters = m.Parameters.AsSpan();
            for (var n = 0; n < parameters.Length; n++)
            {
                var p = parameters[n];
                if (p.IsCancellationToken) args.Add("context.RequestAborted");
                else if (p.InRoute) args.Add(RouteValue(lines, p, n));
                else if (p.File is not null) args.Add(FormFile(lines, p, n));
                else args.Add("request." + p.Name);
            }

            sb.AppendLine($$"""

                        private static async global::System.Threading.Tasks.Task {{Handler(i, m)}}(global::Microsoft.AspNetCore.Http.HttpContext context)
                        {
                            var wire = Wire(context);
                            {{Resolve(i, m, guards)}}
                            var json = wire.Options;
                """);
            sb.AppendLine(files
                ? $"            var (request, form) = await ReadFormAsync<{request}>(context, json);"
                : $"            var request = await ReadAsync<{request}>(context, json);");
            sb.AppendLine("            if (request is null) return;");
            foreach (var line in lines)
                sb.AppendLine("            " + line);
            var json = Shared.Json(m).ToList();
            EmitValidation(sb, i, m, args);
            // ApiExplorer's view: route values, then the JSON body object, or the multipart form (its "json" part and the files).
            var shape = new List<string>();
            foreach (var p in m.Parameters)
                if (p.InRoute) shape.Add($"[__RouteValue] {p.Type} {p.Name}");
            if (files)
            {
                shape.Add("[__FormValue(\"json\")] string __json");
                foreach (var p in m.Parameters.Where(p => p.File is not null))
                    shape.Add($"[__FormValue(\"{p.Name.TrimStart('@')}\")] global::Microsoft.AspNetCore.Http.IFormFile{(p.Type.EndsWith("?") ? "?" : "")} {p.Name}");
            }
            else shape.Add($"[__BodyValue] {request} __body");
            sb.AppendLine($$"""
                            {{Call(i, m, guards, catches, string.Join(", ", args))}}
                        }

                        private sealed class {{request}}
                        {
                {{Shared.Properties(m, "            ")}}
                        }

                        // A member the class doesn't have (a renamed parameter, sent by a client built before the rename) is a 400,
                        // not a silent default value.
                        private static global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<{{request}}> {{request}}_Info(global::System.Text.Json.JsonSerializerOptions o)
                        {
                            var info = Object<{{request}}>(o, static () => new {{request}}(){{string.Concat(json.Select(p => $",\n                Field<{request}, {p.Type}>(o, \"{p.Name.TrimStart('@')}\", static r => (({request})r).{p.Name}, static (r, v) => (({request})r).{p.Name} = v!)"))}});
                            info.UnmappedMemberHandling = global::System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
                            return info;
                        }

                        private static void {{Handler(i, m)}}_Shape({{string.Join(", ", shape)}}) { }
                """);
            return request;
        }

        /// <summary>
        /// RemoteServerOptions.ValidateRequests: validates the values the handler is about to pass (all but
        /// CancellationTokens and files), after reading them and before the service runs.
        /// </summary>
        private static void EmitValidation(StringBuilder sb, InterfaceModel i, MethodModel m, List<string> args)
        {
            // The user first, so a validator that reads it (through the ValidationContext's services) sees the request's.
            sb.AppendLine("            SetUser(context);");
            var values = m.Parameters.Select((p, n) => p.IsCancellationToken || p.File is not null ? "null" : args[n]).ToList();
            if (values.All(v => v == "null")) return;
            sb.AppendLine($"            if (wire.Validate && {Handler(i, m)}_Checks.Needed(wire.Options) && !await ValidAsync(context, wire, {Handler(i, m)}_Checks, new object?[] {{ {string.Join(", ", values)} }})) return;");
        }

        private static void EmitChecks(StringBuilder sb, InterfaceModel i, MethodModel m)
        {
            if (m.Parameters.All(p => p.IsCancellationToken || p.File is not null)) return;
            sb.AppendLine($"        private static readonly Checks {Handler(i, m)}_Checks = new(typeof({m.DeclaringTypeOf}), \"{m.Name}\", {ParameterTypes(m)});");
        }

        // A query value the server lets be missing (a string arrives as null, a collection as empty) that isn't declared
        // nullable: optional in the description.
        private static bool LenientQuery(ParameterModel p) =>
            !p.InRoute && p.Query is { } q && (q.Kind == "string" || q.Collection.Length > 0) && !p.Type.EndsWith("?");

        private static string Accepts(InterfaceModel i, MethodModel m)
        {
            const string Metadata = "new global::Microsoft.AspNetCore.Http.Metadata.AcceptsMetadata";
            if (Routes.InQuery(m.HttpMethod)) return "null";
            return m.Parameters.Any(p => p.File is not null)
                ? $"{Metadata}(new[] {{ \"multipart/form-data\" }}, null, false)"
                : $"{Metadata}(new[] {{ \"application/json\" }}, typeof({Handler(i, m)}_Request), false)";
        }

        private static string Produces(MethodModel m)
        {
            const string Metadata = "new global::Microsoft.AspNetCore.Http.ProducesResponseTypeMetadata";
            var noContent = $"{Metadata}(204, typeof(void), global::System.Array.Empty<string>())";
            var produces = m switch
            {
                // A RemoteFile's media type is whatever the service sets, known only at run time; ProducesResponseTypeMetadata
                // refuses wildcards (*/*), so it is described as the default, application/octet-stream.
                { StreamResult: true } => $"{Metadata}(200, typeof(global::System.IO.Stream), new[] {{ \"application/octet-stream\" }})"
                                          + (m.ResultType!.EndsWith("?") ? ", " + noContent : ""), // a null stream or file is 204
                { ResultTypeOf: null } => noContent,
                { Kind: ReturnKind.AsyncEnumerable } => $"{Metadata}(200, typeof({m.ResultTypeOf}[]), new[] {{ \"application/json\" }})",
                _ => $"{Metadata}(200, typeof({m.ResultTypeOf}), new[] {{ \"application/json\" }})",
            };
            return $"new object[] {{ {produces} }}";
        }

        /// <summary>Reads a {parameter} of the route, parsed like a query value; a value that doesn't parse answers 400.</summary>
        private static string RouteValue(List<string> lines, ParameterModel p, int n)
        {
            var s = p.Scalar!;
            var key = p.Name.TrimStart('@');
            lines.Add($"var __r{n} = context.Request.RouteValues[\"{key}\"] as string;");
            if (s.Kind == "string")
            {
                lines.Add($"var __p{n} = __r{n}!;");
                return $"__p{n}";
            }
            var what = s.Kind is "integer" or "float" ? "number" : s.Kind;
            lines.Add($"if (__r{n} is null || !{TryParse(s, $"__r{n}", $"out var __p{n}")}) {{ await Problem(context, 400, \"Route value '{key}' must be a valid {what}.\"); return; }}");
            return $"__p{n}";
        }

        /// <summary>Reads a file part: a Stream, or an IBrowserFile. A missing file answers 400 unless the parameter is nullable.</summary>
        private static string FormFile(List<string> lines, ParameterModel p, int n)
        {
            var key = p.Name.TrimStart('@');
            lines.Add($"var __f{n} = form!.Files.GetFile(\"{key}\");");
            if (!p.Type.EndsWith("?"))
                lines.Add($"if (__f{n} is null) {{ await Problem(context, 400, \"File '{key}' is missing.\"); return; }}");
            return p.File == "stream"
                ? $"__f{n}?.OpenReadStream()!"
                : $"(__f{n} is null ? null : new FormBrowserFile(__f{n}))!";
        }

        private static string Respond(MethodModel m, string args)
        {
            var invoke = $"service.{m.Identifier}({args})";
            if (m.Kind == ReturnKind.AsyncEnumerable)
                return $"await WriteItemsAsync<{m.ResultType}>(context, {invoke}, wire);";
            if (m.FileResult)
                return $"await WriteFileAsync(context, await {invoke});";
            if (m.StreamResult)
                return $"await WriteStreamAsync(context, await {invoke});";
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
        private static void EmitQueryHandler(StringBuilder sb, InterfaceModel i, MethodModel m, bool guards, bool catches)
        {
            var lines = new List<string>
            {
                "if (wire.RefuseCrossSite && CrossSiteWithoutHeader(context)) { await Problem(context, 403, \"Cross-site requests must be CORS fetches with the X-Blazor-AutoGen header, as the generated client sends; links, forms and embedded resources from another site are refused.\"); return; }",
                "var __query = context.Request.Query;",
            };
            var args = new List<string>();
            var parameters = m.Parameters.AsSpan();
            for (var n = 0; n < parameters.Length; n++)
            {
                var p = parameters[n];
                if (p.IsCancellationToken) { args.Add("context.RequestAborted"); continue; }
                if (p.InRoute) { args.Add(RouteValue(lines, p, n)); continue; }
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
                    var build = new List<string>
                    {
                        $"var __a{n} = new {q.Element}[{raw}.Count];",
                        q.Kind == "string"
                            ? $"for (var __j = 0; __j < __a{n}.Length; __j++) __a{n}[__j] = {raw}[__j]!;"
                            : $"for (var __j = 0; __j < __a{n}.Length; __j++) if (!{TryParse(q, $"{raw}[__j]", $"out __a{n}[__j]")}) {BadRequest}",
                        q.Collection == "list" ? $"{value} = new global::System.Collections.Generic.List<{q.Element}>(__a{n});" : $"{value} = __a{n};",
                    };
                    var type = q.Collection == "list" ? $"global::System.Collections.Generic.List<{q.Element}>" : $"{q.Element}[]";
                    if (p.Type.EndsWith("?"))
                    {
                        // Nullable: missing is null (the client leaves a null collection out); one empty value is an empty
                        // collection of non-strings (how the client sends one).
                        lines.Add($"{type}? {value} = null;");
                        if (q.Kind != "string")
                            lines.Add($"if ({raw}.Count == 1 && string.IsNullOrEmpty({raw}[0])) {value} = {(q.Collection == "list" ? $"new {type}()" : $"global::System.Array.Empty<{q.Element}>()")};");
                        lines.Add($"{(q.Kind != "string" ? "else " : "")}if ({raw}.Count > 0) {{ {string.Join(" ", build)} }}");
                    }
                    else
                    {
                        // Not nullable: missing is an empty collection, as minimal APIs bind it.
                        lines.Add($"{type} {value};");
                        lines.AddRange(build);
                    }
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
                            {{lines[0]}}
                            {{Resolve(i, m, guards)}}
                """);
            foreach (var line in lines.Skip(1))
                sb.AppendLine("            " + line);
            // GET answers may hold one user's data; without this a shared cache could keep them (browsers mostly don't).
            if (m.HttpMethod == "GET")
                sb.AppendLine("            context.Response.Headers.CacheControl = \"no-store\";");
            EmitValidation(sb, i, m, args);
            // ApiExplorer's view: route values, then the query string's.
            var shape = m.Parameters.Where(p => !p.IsCancellationToken)
                .Select(p => $"[{(p.InRoute ? "__RouteValue" : "__QueryValue")}] {p.Type}{(LenientQuery(p) ? "?" : "")} {p.Name}");
            sb.AppendLine($$"""
                            {{Call(i, m, guards, catches, string.Join(", ", args))}}
                        }

                        private static void {{Handler(i, m)}}_Shape({{string.Join(", ", shape)}}) { }
                """);
        }

        // The variable an "out var x" or "out x[i]" argument writes.
        private static string Target(string output) => output.StartsWith("out var ") ? output.Substring(8) : output.Substring(4);

        private static string TryParse(QueryInfo q, string input, string output)
        {
            const string Styles = "global::System.Globalization.DateTimeStyles";
            return q.Kind switch
            {
                "integer" => $"{q.Element}.TryParse({input}, global::System.Globalization.NumberStyles.Integer, {Shared.Invariant}, {output})",
                "float" => $"{q.Element}.TryParse({input}, global::System.Globalization.NumberStyles.Float, {Shared.Invariant}, {output})",
                // A number or a combination parses too: only a [Flags] enum takes values it doesn't define, or "A, B" (which
                // could add up to a defined value).
                "enum" when q.Flags => $"global::System.Enum.TryParse<{q.Element}>({input}, true, {output})",
                "enum" => $"(global::System.MemoryExtensions.IndexOf(global::System.MemoryExtensions.AsSpan({input}), ',') < 0 && global::System.Enum.TryParse<{q.Element}>({input}, true, {output}) && global::System.Enum.IsDefined({Target(output)}))",
                "datetime" => $"{q.Element}.TryParse({input}, {Shared.Invariant}, {Styles}.RoundtripKind, {output})",
                "datetimeoffset" or "dateonly" or "timeonly" => $"{q.Element}.TryParse({input}, {Shared.Invariant}, {Styles}.None, {output})",
                "timespan" => $"{q.Element}.TryParse({input}, {Shared.Invariant}, {output})",
                _ => $"{q.Element}.TryParse({input}, {output})", // bool, char, Guid
            };
        }
    }
}
