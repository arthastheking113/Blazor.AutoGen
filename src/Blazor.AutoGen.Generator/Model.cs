using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

// The pipeline model holds only strings and value types so Roslyn can cache it between edits.
namespace Blazor.AutoGen.Generator
{
    internal enum ReturnKind { Unsupported, Task, TaskOfT, ValueTask, ValueTaskOfT, AsyncEnumerable }

    internal sealed record Capabilities(
        bool IsServer,
        bool IsClient,
        bool HasServerBaseUri,   // NavigationManager.BaseUri is the server's address (not Blazor Hybrid)
        bool HasAuthenticationState,
        bool HasDisableCookieRedirect,
        bool HasCookieAuthentication,
        bool HasSkipStatusCodePages,
        bool Supported = true,   // the target has the .NET 8 APIs the generated code for this kind of project uses
        bool FromReference = false,  // a referenced assembly's generated extensions are visible here and cover it all: use those
        string? VisibleCopy = null, // the referenced assembly whose generated extensions are visible here (InternalsVisibleTo)
        bool HasParameterBindingMetadata = false); // ASP.NET Core 9+: ApiExplorer reads parameters from IParameterBindingMetadata

    internal sealed record InterfaceModel(
        string Fqn,          // global::Ns.IFoo
        string RouteName,    // Ns.IFoo
        string SafeName,     // Ns_IFoo
        bool HasErrors,
        EquatableArray<MethodModel> Methods,
        EquatableArray<DiagnosticInfo> Diagnostics,
        EquatableArray<RouteInfo> Routes,   // for duplicate checks; stripped before emitting
        string AssemblyName,
        bool DefaultNaming,                 // no [Remote(route)] on the interface and no RemoteConvention
        string TypeName,                    // IFoo
        string? InterfaceRoute,             // [Remote("...")] on the interface
        Convention? Convention,             // [assembly: RemoteConvention] of the declaring assembly
        LocationInfo? Location,
        EquatableArray<MethodModel> Defaults = default); // public default interface methods: the guard forwards them to the class

    internal sealed record MethodModel(
        string Name,
        string Key,          // unique per interface: Name, or Name_2 for overloads (set by Routes.Finish)
        string Route,        // final route, no leading '/' (set by Routes.Finish)
        string? DeclaredRoute, // [Remote("...")] on the method
        LocationInfo? Location,
        bool IsRemote,
        ReturnKind Kind,
        string ReturnType,   // as written in the signature
        string? ResultType,  // T of Task<T> / ValueTask<T>, or the item type of IAsyncEnumerable<T>
        string? ResultTypeOf, // T without nullable reference annotations, for typeof(T)
        string RefReturn,    // "", "ref " or "ref readonly "
        string TypeParameters, // "" or "<T, U>" (non-remote methods only)
        string Constraints,    // "" or " where T : class where U : default", for an explicit implementation
        EquatableArray<ParameterModel> Parameters,
        string HttpMethod = "POST", // POST, GET, PUT, PATCH or DELETE
        bool StreamResult = false, // Task<Stream> / ValueTask<Stream>: the response body itself, not JSON
        string Declaring = "",     // the interface that declares it (the remote interface itself, or one it inherits), as Fqn
        string DeclaringTypeOf = "", // the same without nullable annotations, for typeof()
        bool FileResult = false,   // Task<RemoteFile>: like StreamResult (also set), plus the file name and content type
        bool Excluded = false,     // [Remote(Exclude = true)]: not remote; the [RemoteClient] class must implement it
        string ClientKey = "",     // matched against the [RemoteClient] class's methods (RemoteGenerator.ClientKey)
        string Identifier = "",    // the name as C# writes it (@lock for a keyword); Name stays as is for strings and routes
        EquatableArray<string> Hides = default); // interfaces (as Fqn) whose same-signature method this one hides: implemented too

    /// <summary>
    /// A class marked [RemoteClient(typeof(IFoo))]: the generated client of IFoo is emitted as (a part of) it.
    /// </summary>
    /// <param name="Members">Signature keys (see ClientKeys) of the methods the class implements itself.</param>
    /// <param name="Problem">Why the class can't be used (BAG026), or null.</param>
    internal sealed record ClientClassModel(string InterfaceFqn, string Namespace, string Name, string Fqn,
        EquatableArray<string> Members, string? Problem, LocationInfo? Location, EquatableArray<string> Notes,
        bool CanStub = false,  // a partial, non-nested, non-generic, non-static class: while BAG026 stands, it gets stand-ins
        bool StubHttpClient = false, bool StubServices = false); // which stand-ins: the members the class doesn't declare itself

    /// <param name="Scalar">How the value is written as text (a route value), or null when it isn't a simple value.</param>
    /// <param name="File">"stream" for Stream, "browser" for IBrowserFile: sent as a multipart file part. Null otherwise.</param>
    /// <param name="InRoute">The value fills a {parameter} of the route (set by Routes.Finish).</param>
    internal sealed record ParameterModel(string Name, string Type, string TypeOf, string Modifier, bool IsCancellationToken,
        QueryInfo? Query = null, QueryInfo? Scalar = null, string? File = null, bool InRoute = false);

    /// <summary>How a GET or DELETE parameter travels in the query string.</summary>
    /// <param name="Kind">string, bool, char, integer, float, guid, enum, datetime, datetimeoffset, dateonly, timeonly or timespan.</param>
    /// <param name="Element">The value type without nullable annotations, e.g. int or global::System.Guid.</param>
    /// <param name="Optional">The value may be absent: Nullable&lt;T&gt; or string.</param>
    /// <param name="Collection">"" for one value, "array" for T[] and the interfaces it implements, "list" for List&lt;T&gt;.</param>
    /// <param name="Flags">An enum with [Flags]: values it doesn't define (combinations) are valid.</param>
    internal sealed record QueryInfo(string Kind, string Element, bool Optional, string Collection, bool Flags = false);

    /// <param name="Method">The HTTP method: POST, GET, PUT, PATCH, DELETE, HEAD or OPTIONS; "*" for a controller action that takes any.</param>
    internal sealed record RouteInfo(string Route, string Display, LocationInfo? Location, string Method);

    /// <summary>An MVC controller in this project: its class route templates and its attribute routes, one per HTTP method.</summary>
    internal sealed record ControllerInfo(string Name, EquatableArray<string> ClassTemplates, EquatableArray<RouteInfo> Routes, LocationInfo? Location);

    internal sealed record ClassInfo(EquatableArray<ImplementationModel> Implementations, ControllerInfo? Controller);

    internal sealed record ImplementationModel(string InterfaceFqn, string ClassFqn, LocationInfo? Location);

    /// <summary>A [RemoteException] type: the endpoints send it as problem details, the client throws it again.</summary>
    /// <param name="Id">The name on the wire: the type's full name, without global::.</param>
    /// <param name="Depth">Base types above it, so catches go most derived first.</param>
    /// <param name="Problem">Why it can't be used (BAG030), or null.</param>
    internal sealed record ExceptionModel(string Fqn, string Id, int Status, int Depth, string? Problem, LocationInfo? Location);

    /// <summary>A [ClientOnly] class: its translated script (null while it has errors) and the Js helpers of its methods.</summary>
    /// <param name="Kinds">Which types the script tells apart (JsTranslator.NoteKinds), for the projects that call it.</param>
    /// <param name="CanEmit">A static partial, non-nested, non-generic class: it can take the generated part with the helpers.</param>
    internal sealed record ClientOnlyModel(string Namespace, string Name, string ScriptName, string? Script, string Kinds, bool CanEmit,
        EquatableArray<HelperModel> Helpers, EquatableArray<DiagnosticInfo> Diagnostics);

    /// <summary>Referenced projects' [ClientOnly] classes translated again with the types of all, and what couldn't be (see ClientOnly.Retell).</summary>
    internal sealed record RetoldModel(EquatableArray<ClientScriptModel> Scripts, EquatableArray<DiagnosticInfo> Diagnostics);

    /// <summary>A [ClientOnly] method's Js helper: a C# method returning the JavaScript that calls it.</summary>
    internal sealed record HelperModel(string Name, string Script, EquatableArray<HelperParameter> Parameters, bool Internal = false);

    /// <param name="Encoder">C# that writes the value as JavaScript, with {v} for the parameter; null for Element and Event.</param>
    /// <param name="Special">"this" or "event": the parameter isn't on the helper, the attribute passes it.</param>
    internal sealed record HelperParameter(string Name, string Type, string? Encoder, string? Special, string? Default);

    /// <summary>A [ClientOnly] class's script, by the class's full name.</summary>
    /// <param name="Tag">What its Js helpers' calls end with (see ClientOnly.Tag), where that isn't this script's own: one translated again.</param>
    internal sealed record ClientScriptModel(string Name, string Script, string? Kinds = null, string? Tag = null);

    /// <summary>A data type's property initializer, as JavaScript, for its assembly to record (ClientDefaultAttribute).</summary>
    internal sealed record ClientDefaultModel(string Type, string Property, string Script);

    internal sealed record DiagnosticInfo(string Id, LocationInfo? Location, EquatableArray<string> Arguments);

    internal sealed record LocationInfo(string Path, TextSpan Span, LinePositionSpan LineSpan)
    {
        public Location ToLocation() => Location.Create(Path, Span, LineSpan);

        /// <param name="symbol">The symbol to point at.</param>
        /// <param name="lineSpan">False skips computing line/column, which is costly on the per-keystroke path;
        /// diagnostics are mapped back to the real tree by path and span anyway.</param>
        public static LocationInfo? From(ISymbol symbol, bool lineSpan = true)
        {
            var location = symbol.Locations.FirstOrDefault(l => l.IsInSource);
            return location?.SourceTree is null
                ? null
                : new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, lineSpan ? location.GetLineSpan().Span : default);
        }
    }

    internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
        where T : IEquatable<T>
    {
        private readonly T[]? _items;

        public EquatableArray(IEnumerable<T> items) => _items = items.ToArray();

        /// <summary>Takes ownership of <paramref name="items"/> without copying; the caller must not change it afterwards.</summary>
        public EquatableArray(T[] items) => _items = items;

        public int Count => _items?.Length ?? 0;

        public ReadOnlySpan<T> AsSpan() => _items;

        // Roslyn compares every model on every keystroke, so equality and hashing avoid LINQ and boxed enumerators.
        public bool Equals(EquatableArray<T> other)
        {
            ReadOnlySpan<T> left = _items, right = other._items;
            if (left.Length != right.Length) return false;
            var comparer = EqualityComparer<T>.Default;
            for (var i = 0; i < left.Length; i++)
                if (!comparer.Equals(left[i], right[i])) return false;
            return true;
        }

        public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

        public override int GetHashCode()
        {
            var hash = 17;
            foreach (var item in AsSpan()) hash = unchecked(hash * 31 + (item?.GetHashCode() ?? 0));
            return hash;
        }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(_items ?? Array.Empty<T>())).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

namespace System.Runtime.CompilerServices
{
    // Lets netstandard2.0 compile records.
    internal static class IsExternalInit { }
}
