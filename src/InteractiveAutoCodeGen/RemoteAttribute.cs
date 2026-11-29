using System;

namespace InteractiveAutoCodeGen
{
    /// <summary>
    /// Marks an interface, or individual methods of an interface, as callable from Blazor WebAssembly.
    /// The generator then emits an HttpClient proxy in the client project and a minimal API endpoint
    /// in the server project. On the interface, every method is remote; on a method, only that method is.
    /// </summary>
    /// <example>
    /// <code>
    /// [Remote("api/orders")]               // every method under api/orders/...
    /// public interface IOrderService
    /// {
    ///     Task&lt;Order[]&gt; ListAsync();          // POST api/orders/ListAsync (or as the RemoteConvention says)
    ///     [Remote("recent")]                 // POST api/orders/recent
    ///     Task&lt;Order[]&gt; RecentAsync();
    ///     [Remote("/api/v2/orders/export")]  // leading '/': absolute, ignores the interface route
    ///     Task&lt;byte[]&gt; ExportAsync();
    /// }
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Interface | AttributeTargets.Method, Inherited = false)]
    public sealed class RemoteAttribute : Attribute
    {
        /// <summary>Uses the default route (or the assembly's <see cref="RemoteConventionAttribute"/>).</summary>
        public RemoteAttribute() { }

        /// <summary>Sets the route: a prefix on an interface, the endpoint itself on a method.</summary>
        public RemoteAttribute(string route) => Route = route;

        /// <summary>
        /// On an interface: the route prefix for all of its methods. On a method: the endpoint route, relative to
        /// the interface's route, or absolute when it starts with '/'. Literal paths only, no {parameters}.
        /// </summary>
        public string? Route { get; set; }
    }

    /// <summary>
    /// Route naming for every [Remote] interface declared in this assembly, for example to match your MVC
    /// controllers. Put it in the project that declares the interfaces (usually the .Client project), so the
    /// client and the server compute the same URLs.
    /// </summary>
    /// <example><c>[assembly: RemoteConvention("api/[service]/[method]", Casing = RemoteRouteCasing.KebabCase)]</c>
    /// turns <c>IWeatherService.GetForecastAsync</c> into <c>POST api/weather/get-forecast</c>.</example>
    [AttributeUsage(AttributeTargets.Assembly, Inherited = false)]
    public sealed class RemoteConventionAttribute : Attribute
    {
        /// <summary>
        /// <paramref name="template"/> may use [service] (the interface name without the leading I and a trailing
        /// "Service") and [method] (the method name, without a trailing "Async" unless <see cref="StripAsyncSuffix"/>
        /// is false). [controller] and [action] work as aliases.
        /// </summary>
        public RemoteConventionAttribute(string template) => Template = template;

        /// <summary>The route template, for example <c>api/[service]/[method]</c>.</summary>
        public string Template { get; }

        /// <summary>How [service], [method] and method routes are cased. Default: as written.</summary>
        public RemoteRouteCasing Casing { get; set; }

        /// <summary>Drop a trailing "Async" from method names, as ASP.NET Core MVC does for actions. Default: true.</summary>
        public bool StripAsyncSuffix { get; set; } = true;
    }

    /// <summary>Casing applied by <see cref="RemoteConventionAttribute"/>.</summary>
    public enum RemoteRouteCasing
    {
        /// <summary>GetForecast</summary>
        AsIs,
        /// <summary>getforecast</summary>
        LowerCase,
        /// <summary>get-forecast</summary>
        KebabCase,
    }
}
