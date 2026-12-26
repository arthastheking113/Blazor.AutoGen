using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Blazor.AutoGen.Generator
{
    internal static class Diagnostics
    {
        private const string Category = "Blazor.AutoGen";

        private static DiagnosticDescriptor Error(string id, string title, string message) =>
            new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

        private static DiagnosticDescriptor Warning(string id, string title, string message) =>
            new(id, title, message, Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor MustBeAsync = Error("BAG001",
            "Remote method must be asynchronous",
            "Remote method '{0}' must return Task, Task<T>, ValueTask, ValueTask<T> or IAsyncEnumerable<T>");

        public static readonly DiagnosticDescriptor NoGenericMethods = Error("BAG002",
            "Remote method cannot be generic",
            "Remote method '{0}' cannot have type parameters");


        public static readonly DiagnosticDescriptor NoRefParameters = Error("BAG004",
            "Remote method parameters cannot be ref, out or in",
            "Parameter '{0}' of a remote method cannot be ref, out or in");

        public static readonly DiagnosticDescriptor NoGenericInterfaces = Error("BAG005",
            "Remote interface cannot be generic",
            "Remote interface '{0}' cannot have type parameters");

        public static readonly DiagnosticDescriptor MethodsOnly = Error("BAG006",
            "Remote interface can only declare methods",
            "Remote interface '{0}' declares a property or event; only methods are supported");

        // BAG007 (no inherited interfaces) was retired: inherited methods, closed generic bases included, are remote too.

        public static readonly DiagnosticDescriptor NotSerializable = Warning("BAG008",
            "Remote type will not survive JSON",
            "'{0}' uses object, dynamic, a tuple, a stack, a Stream inside JSON (a Stream or IBrowserFile parameter, or a Task<Stream> result, is fine), IQueryable or a Newtonsoft JToken, itself or in a property of a DTO it sends; it works on the server but is lost, reordered (stacks reverse on every hop) or fails when sent to WebAssembly as System.Text.Json");

        public static readonly DiagnosticDescriptor MultipleImplementations = Warning("BAG009",
            "Several implementations of a remote interface",
            "'{0}' has several implementations in this project; AddRemoteServices() does not register it, register one yourself");

        public static readonly DiagnosticDescriptor NewtonsoftAttributes = Warning("BAG010",
            "Newtonsoft.Json attributes are ignored on the wire",
            "'{0}' uses type '{1}', which has Newtonsoft.Json attributes; remote calls use System.Text.Json, which ignores them. They take effect in server rendering, but private setters, renamed properties and Newtonsoft constructors can lose data once WebAssembly takes over. Add the System.Text.Json equivalent next to each one.");

        // BAG003 (overloads not allowed) was retired: overloads now get distinct routes, and BAG011 catches clashes.

        public static readonly DiagnosticDescriptor DuplicateRoute = Error("BAG011",
            "Duplicate remote endpoint route",
            "{3} route '{0}' of '{1}' is also used by {2}; routes are compared case-insensitively. Give one of them its own route with [Remote(\"...\")], or another HTTP method.");

        public static readonly DiagnosticDescriptor ControllerConflict = Error("BAG012",
            "Remote endpoint route conflicts with a controller action",
            "Route '{0}' of '{1}' is also a {3} route of controller action {2}; both would match the same request. Give the remote method its own route with [Remote(\"...\")].");

        public static readonly DiagnosticDescriptor InvalidRoute = Error("BAG013",
            "Remote route must be a path",
            "Route '{0}' of '{1}' must be a non-empty path of literal segments and {{parameter}} or {{parameter:constraint}} tokens: no [tokens], '?', '#', spaces, empty, '.' or '..' segments, or optional, default or catch-all parameters");

        public static readonly DiagnosticDescriptor ConventionSuggestion = new("BAG014",
            "Remote endpoints can follow your controller route naming",
            "Controllers in this project use routes like '{0}', while remote endpoints use '_remote/...'. To give them the same shape, add [assembly: Blazor.AutoGen.RemoteConvention(\"{1}\"{2})] to {3}, the project that declares the [Remote] interfaces.",
            Category, DiagnosticSeverity.Info, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor JsonObjectExtensionData = Warning("BAG015",
            "[JsonExtensionData] JsonObject is broken before System.Text.Json 11",
            "'{0}' uses type '{1}', whose [JsonExtensionData] property is a JsonObject; System.Text.Json 8, 9 and 10 write it as invalid JSON (fixed in .NET 11). Use Dictionary<string, JsonElement> instead.");

        public static readonly DiagnosticDescriptor NotQueryable = Error("BAG016",
            "GET and DELETE parameters must be simple values",
            "Parameter '{0}' of {1} method '{2}' travels in the query string, so it must be a string, number, bool, char, enum, Guid, DateTime, DateTimeOffset, DateOnly, TimeOnly or TimeSpan (nullable allowed), or an array or list of them. Use POST, PUT or PATCH to send it in the JSON body.");

        public static readonly DiagnosticDescriptor StaysPost = new("BAG017",
            "Remote method stays POST: a parameter doesn't belong in a query string",
            "'{0}' starts with '{1}', which RemoteHttpMethodInference.FromName makes {2}, but parameter '{3}' {4}, so the method stays POST. Set [Remote(Method = ...)] on it to choose explicitly.",
            Category, DiagnosticSeverity.Info, isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor NeedsNet8 = Error("BAG018",
            "Blazor.AutoGen needs .NET 8 or later",
            "This project declares or references [Remote] interfaces, but its target framework lacks the .NET 8 APIs the generated {0} code uses ({1} is missing), so no code was generated. Target net8.0 or later, or set <BlazorAutoGenEnabled>false</BlazorAutoGenEnabled> to keep only the diagnostics.");

        public static readonly DiagnosticDescriptor AbstractType = Warning("BAG020",
            "Interface or abstract type can't be read back from JSON",
            "'{0}' uses type '{1}', an interface or abstract class; System.Text.Json writes it but can't read it back, so the call fails once WebAssembly takes over. Send a concrete type, or add [JsonDerivedType] for each derived type (or a [JsonConverter]).");

        public static readonly DiagnosticDescriptor RouteParameter = Error("BAG021",
            "Route parameter must name a simple parameter of the method",
            "Route '{0}' of '{1}' has {{{2}}}, which must name one of the method's parameters, once, whose type is a string, number, bool, char, enum, Guid, DateTime, DateTimeOffset, DateOnly, TimeOnly or TimeSpan");

        public static readonly DiagnosticDescriptor VisibleGeneratedCopy = Warning("BAG022",
            "Remote interface declared next to visible generated code",
            "'{0}' is declared in this project, which can also see the code Blazor.AutoGen generated in '{1}' (InternalsVisibleTo), so this project generates its own copy and calls to {2} here are ambiguous (CS0121). Declare '{0}' in '{1}' or in a library it references, or set <BlazorAutoGenEnabled>false</BlazorAutoGenEnabled> in this project to use only the code generated in '{1}'.");

        public static readonly DiagnosticDescriptor Inaccessible = Error("BAG023",
            "Remote interface must be visible to the rest of its project",
            "Remote interface '{0}' is private, protected or file-local (itself or a type it is nested in), so the generated proxy and endpoints can't implement or call it. Make it internal or public.");

        public static readonly DiagnosticDescriptor ParameterNameCase = Error("BAG024",
            "Remote method parameter names must differ in more than case",
            "Parameters '{0}' and '{1}' of remote method '{2}' differ only in case; JSON names and query keys are matched case-insensitively, so every call would fail. Rename one.");

        public static readonly DiagnosticDescriptor MissingClientMethod = Error("BAG025",
            "Excluded method has no client implementation",
            "'{0}' is [Remote(Exclude = true)], so its client side is yours to write, and the client of '{1}' doesn't have it: add '{2}' to {3}");

        public static readonly DiagnosticDescriptor InvalidClientSetup = Error("BAG026",
            "Invalid [RemoteClient] class or Exclude",
            "{0}");

        public static readonly DiagnosticDescriptor AmbiguousInheritedMethod = Error("BAG027",
            "Remote interface inherits one method from two interfaces",
            "Remote interface '{0}' inherits two '{1}' methods with the same parameters ({2}), so a call to it is ambiguous and the generated code can't pick one. Declare it on '{0}' with 'new' to make it one method, or rename one of them.");

        public static readonly DiagnosticDescriptor UnsupportedMember = Error("BAG028",
            "Remote interface member can't be generated",
            "{0}");
        public static readonly DiagnosticDescriptor MisplacedRemote = Warning("BAG029",
            "[Remote] outside an interface has no effect",
            "[Remote] on '{0}' has no effect: it only works on an interface or an interface method. Put it on the interface the class implements, or remove it.");

        public static readonly DiagnosticDescriptor InvalidRemoteException = Error("BAG030",
            "Invalid [RemoteException] type",
            "{0}");

        public static readonly DiagnosticDescriptor InvalidClientOnly = Error("BAG031",
            "Invalid [ClientOnly] class",
            "{0}");

        public static readonly DiagnosticDescriptor NotTranslatable = Error("BAG032",
            "Code can't be translated to JavaScript",
            "'{0}' can't run in the browser: {1}");

        public static readonly DiagnosticDescriptor NoClientOnlyHelper = Warning("BAG033",
            "[ClientOnly] method gets no Js helper",
            "'{0}' gets no {1}.Js helper: parameter '{2}' can't be written in an HTML attribute (strings, chars, bools, numbers but decimal, enums and arrays of them can, and Element and Event take this and event). Other [ClientOnly] methods can still call it: make it private if only this class does.");

        public static readonly DiagnosticDescriptor ClientScriptNotServed = Warning("BAG034",
            "[ClientOnly] script isn't served",
            "This app has [ClientOnly] methods ({0}) but never calls MapRemoteServices(), which serves their script; call app.MapRemoteServices() and add <script src=\"@BlazorAutoGenScripts.Src\"></script> to App.razor");

        public static readonly DiagnosticDescriptor UnknownInitializers = Warning("BAG035",
            "[ClientOnly] code uses a data type whose initializers aren't known",
            "'{0}' is compiled in '{1}', which doesn't use Blazor.AutoGen (or uses an older version), so what its data types do when they are made isn't known: in the browser, their initializers, parameterless constructors and computed properties give 0, false or null. Add the Blazor.AutoGen package to '{1}', or suppress this warning if its types have none of those.");

        public static readonly Dictionary<string, DiagnosticDescriptor> ById = new()
        {
            [UnknownInitializers.Id] = UnknownInitializers,
            [InvalidClientOnly.Id] = InvalidClientOnly,
            [NotTranslatable.Id] = NotTranslatable,
            [NoClientOnlyHelper.Id] = NoClientOnlyHelper,
            [ClientScriptNotServed.Id] = ClientScriptNotServed,
            [InvalidRemoteException.Id] = InvalidRemoteException,
            [MisplacedRemote.Id] = MisplacedRemote,
            [AmbiguousInheritedMethod.Id] = AmbiguousInheritedMethod,
            [UnsupportedMember.Id] = UnsupportedMember,
            [MissingClientMethod.Id] = MissingClientMethod,
            [InvalidClientSetup.Id] = InvalidClientSetup,
            [VisibleGeneratedCopy.Id] = VisibleGeneratedCopy,
            [RouteParameter.Id] = RouteParameter,
            [AbstractType.Id] = AbstractType,
            [NeedsNet8.Id] = NeedsNet8,
            [StaysPost.Id] = StaysPost,
            [NotQueryable.Id] = NotQueryable,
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
            [Inaccessible.Id] = Inaccessible,
            [ParameterNameCase.Id] = ParameterNameCase,
            [NotSerializable.Id] = NotSerializable,
            [MultipleImplementations.Id] = MultipleImplementations,
        };
    }
}
