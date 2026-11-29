using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace InteractiveAutoCodeGen.Generator
{
    internal static class Diagnostics
    {
        private const string Category = "InteractiveAutoCodeGen";

        private static DiagnosticDescriptor Error(string id, string title, string message) =>
            new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

        private static DiagnosticDescriptor Warning(string id, string title, string message) =>
            new(id, title, message, Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor MustBeAsync = Error("IACG001",
            "Remote method must be asynchronous",
            "Remote method '{0}' must return Task, Task<T>, ValueTask or ValueTask<T>");

        public static readonly DiagnosticDescriptor NoGenericMethods = Error("IACG002",
            "Remote method cannot be generic",
            "Remote method '{0}' cannot have type parameters");


        public static readonly DiagnosticDescriptor NoRefParameters = Error("IACG004",
            "Remote method parameters cannot be ref, out or in",
            "Parameter '{0}' of a remote method cannot be ref, out or in");

        public static readonly DiagnosticDescriptor NoGenericInterfaces = Error("IACG005",
            "Remote interface cannot be generic",
            "Remote interface '{0}' cannot have type parameters");

        public static readonly DiagnosticDescriptor MethodsOnly = Error("IACG006",
            "Remote interface can only declare methods",
            "Remote interface '{0}' declares a property or event; only methods are supported");

        public static readonly DiagnosticDescriptor NoBaseInterfaces = Error("IACG007",
            "Remote interface cannot inherit other interfaces",
            "Remote interface '{0}' inherits another interface; declare all methods on '{0}' itself");

        public static readonly DiagnosticDescriptor NotSerializable = Warning("IACG008",
            "Remote type will not survive JSON",
            "'{0}' uses object, dynamic, a tuple, a stack, Stream, IQueryable or a Newtonsoft JToken; it works on the server but is lost, reordered (stacks reverse on every hop) or fails when sent to WebAssembly as System.Text.Json");

        public static readonly DiagnosticDescriptor MultipleImplementations = Warning("IACG009",
            "Several implementations of a remote interface",
            "'{0}' has several implementations in this project; AddRemoteServices() does not register it, register one yourself");

        public static readonly DiagnosticDescriptor NewtonsoftAttributes = Warning("IACG010",
            "Newtonsoft.Json attributes are ignored on the wire",
            "'{0}' uses type '{1}', which has Newtonsoft.Json attributes; remote calls use System.Text.Json, which ignores them. They take effect in server rendering, but private setters, renamed properties and Newtonsoft constructors can lose data once WebAssembly takes over. Add the System.Text.Json equivalent next to each one.");

        // IACG003 (overloads not allowed) was retired: overloads now get distinct routes, and IACG011 catches clashes.

        public static readonly DiagnosticDescriptor DuplicateRoute = Error("IACG011",
            "Duplicate remote endpoint route",
            "Route '{0}' of '{1}' is also used by {2}; routes are compared case-insensitively. Give one of them its own route with [Remote(\"...\")].");

        public static readonly DiagnosticDescriptor ControllerConflict = Error("IACG012",
            "Remote endpoint route conflicts with a controller action",
            "Route '{0}' of '{1}' is also a POST route of controller action {2}; both would match the same request. Give the remote method its own route with [Remote(\"...\")].");

        public static readonly DiagnosticDescriptor InvalidRoute = Error("IACG013",
            "Remote route must be a literal path",
            "Route '{0}' of '{1}' must be a non-empty literal path: no {{parameters}}, [tokens], '?', '#', spaces or empty segments (parameters travel in the JSON body)");

        public static readonly DiagnosticDescriptor ConventionSuggestion = new("IACG014",
            "Remote endpoints can follow your controller route naming",
            "Controllers in this project use routes like '{0}', while remote endpoints use '_remote/...'. To give them the same shape, add [assembly: InteractiveAutoCodeGen.RemoteConvention(\"{1}\"{2})] to {3}, the project that declares the [Remote] interfaces.",
            Category, DiagnosticSeverity.Info, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor JsonObjectExtensionData = Warning("IACG015",
            "[JsonExtensionData] JsonObject is broken in System.Text.Json 10",
            "'{0}' uses type '{1}', whose [JsonExtensionData] property is a JsonObject; System.Text.Json 10 writes it as invalid JSON (fixed in .NET 11). Use Dictionary<string, JsonElement> instead.");

        public static readonly Dictionary<string, DiagnosticDescriptor> ById = new()
        {
            [JsonObjectExtensionData.Id] = JsonObjectExtensionData,
            [DuplicateRoute.Id] = DuplicateRoute,
            [ControllerConflict.Id] = ControllerConflict,
            [InvalidRoute.Id] = InvalidRoute,
            [ConventionSuggestion.Id] = ConventionSuggestion,
            [NewtonsoftAttributes.Id] = NewtonsoftAttributes,
            [MustBeAsync.Id] = MustBeAsync,
            [NoGenericMethods.Id] = NoGenericMethods,
            [NoRefParameters.Id] = NoRefParameters,
            [NoGenericInterfaces.Id] = NoGenericInterfaces,
            [MethodsOnly.Id] = MethodsOnly,
            [NoBaseInterfaces.Id] = NoBaseInterfaces,
            [NotSerializable.Id] = NotSerializable,
            [MultipleImplementations.Id] = MultipleImplementations,
        };
    }
}
