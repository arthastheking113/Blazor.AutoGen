using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Blazor.AutoGen
{
    /// <summary>
    /// Runs around every call a generated proxy makes, like ASP.NET Core middleware. Register any number
    /// with DI (<c>services.AddScoped&lt;IRemoteCallFilter, MyFilter&gt;()</c>); they run in registration order.
    /// A filter can change <see cref="RemoteCallContext.Arguments"/> or <see cref="RemoteCallContext.Request"/>
    /// before calling next, inspect or replace the result after, catch exceptions,
    /// or call next again to retry.
    /// </summary>
    /// <remarks>Filters are resolved once per DI scope (in WebAssembly, once for the app), transient ones included, and
    /// shared by concurrent calls, so keep them free of per-call state.
    /// Per-call data belongs in <see cref="RemoteCallContext.Items"/>.</remarks>
    public interface IRemoteCallFilter
    {
        /// <summary>Handles one call. Return the result (null for methods without one).</summary>
        Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next);
    }

    /// <summary>The rest of the pipeline: later filters, then the HTTP call itself.</summary>
    public delegate Task<object?> RemoteCallDelegate(RemoteCallContext context);

    /// <summary>One call through a generated proxy. A new instance is created per call.</summary>
    public sealed class RemoteCallContext
    {
        private readonly string[] _parameterNames;

        /// <summary>Created by generated code; not meant to be called by apps, and may gain parameters.</summary>
        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public RemoteCallContext(string interfaceName, string methodName, string[] parameterNames, object?[] arguments,
            Type? resultType, HttpRequestMessage request, IServiceProvider services, CancellationToken cancellationToken)
        {
            InterfaceName = interfaceName;
            MethodName = methodName;
            _parameterNames = parameterNames;
            Arguments = arguments;
            ResultType = resultType;
            Request = request;
            Services = services;
            CancellationToken = cancellationToken;
        }

        /// <summary>Full name of the [Remote] interface, for example <c>MyApp.Client.IOrderService</c>.</summary>
        public string InterfaceName { get; }

        /// <summary>The method being called, for example <c>GetOrdersAsync</c>.</summary>
        public string MethodName { get; }

        /// <summary>Names of the sent parameters, in order. CancellationToken parameters are not included.</summary>
        public IReadOnlyList<string> ParameterNames => _parameterNames;

        /// <summary>
        /// The values that will be sent, in <see cref="ParameterNames"/> order. Replace an entry (or change the
        /// object it points to) before calling next to change what the server receives. Keep the parameter's type.
        /// </summary>
        public object?[] Arguments { get; }

        /// <summary>Gets or sets an argument by parameter name.</summary>
        public object? this[string parameterName]
        {
            get => Arguments[IndexOf(parameterName)];
            set => Arguments[IndexOf(parameterName)] = value;
        }

        /// <summary>
        /// The type the method returns inside Task/ValueTask (null for Task/ValueTask without a result), or
        /// IAsyncEnumerable&lt;T&gt; itself for a streaming method, whose result is the items.
        /// </summary>
        public Type? ResultType { get; }

        /// <summary>
        /// Template for the HTTP request: change its headers, options, version or URI. Each send copies it into a new
        /// message with the JSON body (for GET and DELETE, the query string, added after any query already on the URI)
        /// built from <see cref="Arguments"/>, so retrying by calling next again is safe. A Stream argument is sent again
        /// from where it was when the call was made; one that can't seek, and an IBrowserFile, can be sent only once. Route parameters fill the path from the arguments
        /// unless you replace the URI.
        /// </summary>
        public HttpRequestMessage Request { get; }

        /// <summary>The client's scoped service provider.</summary>
        public IServiceProvider Services { get; }

        /// <summary>The token passed to the method (or none). Filters may replace it, for example to add a timeout.</summary>
        public CancellationToken CancellationToken { get; set; }

        /// <summary>Per-call storage for filters to share data.</summary>
        public IDictionary<object, object?> Items => _items ??= new Dictionary<object, object?>();

        private Dictionary<object, object?>? _items;

        private int IndexOf(string parameterName)
        {
            var index = Array.IndexOf(_parameterNames, parameterName);
            if (index < 0) throw new ArgumentException($"{InterfaceName}.{MethodName} has no sent parameter '{parameterName}'.", nameof(parameterName));
            return index;
        }
    }
}
