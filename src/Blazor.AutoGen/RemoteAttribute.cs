using System;

namespace Blazor.AutoGen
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
    ///     Task&lt;Order[]&gt; ListAsync();          // GET api/orders/ListAsync: List... is a GET (or as the RemoteConvention says)
    ///     [Remote("recent")]                 // POST api/orders/recent
    ///     Task&lt;Order[]&gt; RecentAsync();
    ///     [Remote("/api/v2/orders/export")]  // leading '/': absolute, ignores the interface route
    ///     Task&lt;byte[]&gt; ExportAsync();
    /// }
    ///
    /// [Remote("api/products", Method = RemoteHttpMethod.Get)] // every method is a GET unless it says otherwise
    /// public interface IProductService
    /// {
    ///     Task&lt;Product[]&gt; SearchAsync(string? text, int page); // GET api/products/SearchAsync?text=...&amp;page=2
    ///     [Remote(RemoteHttpMethod.Put)]
    ///     Task SaveAsync(Product product);                       // PUT, product in the JSON body
    ///     [Remote(RemoteHttpMethod.Delete, "remove")]
    ///     Task RemoveAsync(Guid id);                             // DELETE api/products/remove?id=...
    ///     [Remote("{id:int}")]
    ///     Task&lt;Product&gt; GetByIdAsync(int id);                    // GET api/products/42: a route parameter
    ///     IAsyncEnumerable&lt;Product&gt; StreamAsync();               // items arrive as the server produces them
    ///     [Remote(RemoteHttpMethod.Post)]
    ///     Task ImportAsync(Stream csv);                          // multipart upload; Task&lt;Stream&gt; downloads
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

        /// <summary>Uses the default route with the given HTTP method.</summary>
        public RemoteAttribute(RemoteHttpMethod method) => Method = method;

        /// <summary>Sets the HTTP method and the route.</summary>
        public RemoteAttribute(RemoteHttpMethod method, string route)
        {
            Method = method;
            Route = route;
        }

        /// <summary>
        /// On an interface: the route prefix for all of its methods. On a method: the endpoint route, relative to
        /// the interface's route, or absolute when it starts with '/'. A {name} or {name:constraint} segment takes the
        /// method's parameter of that name, which must be a single simple value; optional, default and catch-all
        /// parameters aren't supported.
        /// </summary>
        public string? Route { get; set; }

        /// <summary>
        /// The HTTP method of the endpoint. <see cref="RemoteHttpMethod.Post"/> (the default),
        /// <see cref="RemoteHttpMethod.Put"/> and <see cref="RemoteHttpMethod.Patch"/> send the parameters as a JSON
        /// body. <see cref="RemoteHttpMethod.Get"/> and <see cref="RemoteHttpMethod.Delete"/> send them in the query
        /// string, so each parameter must be a string, number, bool, char, enum, Guid, DateTime, DateTimeOffset,
        /// DateOnly, TimeOnly or TimeSpan (nullable allowed), or an array or list of them. Route parameters go in the
        /// path whatever the method; Stream and IBrowserFile parameters need POST, PUT or PATCH (multipart).
        /// On an interface it is the default for its methods; a method that sets its own wins.
        /// </summary>
        public RemoteHttpMethod Method { get; set; }

        /// <summary>
        /// On a method of a [Remote] interface: leave it out. It gets no endpoint and no generated client code; its
        /// client side is yours to write, in an internal partial class marked
        /// <c>[RemoteClient(typeof(IYourService))]</c> in the client project. The build fails (BAG025) until that
        /// class has the method. Map its server endpoint yourself. Not allowed on an interface (BAG026).
        /// </summary>
        public bool Exclude { get; set; }
    }

    /// <summary>
    /// Makes this class the generated client (proxy) of a [Remote] interface, so you can write methods the generator
    /// leaves out (<c>[Remote(Exclude = true)]</c>) next to the generated ones. The class must be an internal,
    /// non-nested, non-generic <c>partial</c> class in the project that generates the client (the .Client project, a
    /// Blazor Hybrid app...). The generator adds the interface, a constructor, the remote methods, and two private
    /// properties for your methods: <c>HttpClient</c> (the one the generated methods use) and <c>Services</c> (the
    /// scope's service provider). Call filters don't run around the methods you write.
    /// </summary>
    /// <example>
    /// <code>
    /// [RemoteClient(typeof(IOrderService))]
    /// internal partial class OrderServiceClient
    /// {
    ///     public Task&lt;byte[]&gt; ExportAsync(int year) => HttpClient.GetByteArrayAsync($"api/orders/export/{year}");
    /// }
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class RemoteClientAttribute : Attribute
    {
        /// <param name="contract">The [Remote] interface this class is the client of.</param>
        public RemoteClientAttribute(Type contract) => Contract = contract;

        /// <summary>The [Remote] interface this class is the client of.</summary>
        public Type Contract { get; }
    }

    /// <summary>
    /// Lets this exception reach the WebAssembly client as itself, so <c>catch (OrderConflictException)</c> works in
    /// every render mode. When a remote endpoint's service throws it (or a type derived from it that isn't marked
    /// itself), the endpoint answers <see cref="StatusCode"/> with problem details carrying the message, and the
    /// generated client throws a new instance of the same type with that message. Only the message travels: no stack
    /// trace, inner exception or other properties. Unmarked exceptions stay a 500 without details.
    /// </summary>
    /// <remarks>
    /// The type must be public, not abstract or generic, derive from <see cref="Exception"/> and have a public
    /// constructor that takes only the message (BAG030). Declare it where the client and server both see it, usually the
    /// .Client project. The client only creates types it knew at compile time; it never resolves a type name it receives.
    /// Mark only exceptions whose message is safe for the caller to read.
    /// </remarks>
    /// <example>
    /// <code>
    /// [RemoteException(StatusCode = 409)]
    /// public sealed class OrderConflictException(string message) : Exception(message);
    /// </code>
    /// </example>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class RemoteExceptionAttribute : Attribute
    {
        /// <summary>The HTTP status code the endpoint answers with, from 400 to 599. Default: 400.</summary>
        public int StatusCode { get; set; } = 400;
    }

    /// <summary>The HTTP method of a remote endpoint. See <see cref="RemoteAttribute.Method"/>.</summary>
    public enum RemoteHttpMethod
    {
        /// <summary>POST, parameters in a JSON body. The default when the method name doesn't pick another.</summary>
        Post,
        /// <summary>GET, parameters in the query string.</summary>
        Get,
        /// <summary>PUT, parameters in a JSON body.</summary>
        Put,
        /// <summary>PATCH, parameters in a JSON body.</summary>
        Patch,
        /// <summary>DELETE, parameters in the query string.</summary>
        Delete,
    }

    /// <summary>
    /// Route naming and HTTP methods for every [Remote] interface declared in this assembly, for example to match
    /// your MVC controllers. Put it in the project that declares the interfaces (usually the .Client project), so
    /// the client and the server compute the same URLs and methods.
    /// </summary>
    /// <example><c>[assembly: RemoteConvention("api/[service]/[method]", Casing = RemoteRouteCasing.KebabCase)]</c>
    /// turns <c>IWeatherService.GetForecastAsync</c> into <c>POST api/weather/get-forecast</c>.
    /// <c>[assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)]</c> keeps the default
    /// routes and makes every method POST unless it says otherwise.</example>
    [AttributeUsage(AttributeTargets.Assembly, Inherited = false)]
    public sealed class RemoteConventionAttribute : Attribute
    {
        /// <summary>Keeps the default routes; use it to set only <see cref="HttpMethodInference"/>.</summary>
        public RemoteConventionAttribute() { }

        /// <summary>
        /// <paramref name="template"/> may use [service] (the interface name without the leading I and a trailing
        /// "Service") and [method] (the method name, without a trailing "Async" unless <see cref="StripAsyncSuffix"/>
        /// is false). [controller] and [action] work as aliases.
        /// </summary>
        public RemoteConventionAttribute(string template) => Template = template;

        /// <summary>The route template, for example <c>api/[service]/[method]</c>; null keeps the default routes.</summary>
        public string? Template { get; }

        /// <summary>How [service], [method] and method routes are cased. Default: as written. Needs a template.</summary>
        public RemoteRouteCasing Casing { get; set; }

        /// <summary>
        /// Drop a trailing "Async" from method names, as ASP.NET Core MVC does for actions. Default: true. Needs a
        /// template.
        /// </summary>
        public bool StripAsyncSuffix { get; set; } = true;

        /// <summary>
        /// How methods without a <see cref="RemoteAttribute.Method"/> (on the method or its interface) get their
        /// HTTP method. Default: <see cref="RemoteHttpMethodInference.FromName"/>.
        /// </summary>
        public RemoteHttpMethodInference HttpMethodInference { get; set; }
    }

    /// <summary>See <see cref="RemoteConventionAttribute.HttpMethodInference"/>.</summary>
    public enum RemoteHttpMethodInference
    {
        /// <summary>
        /// The method name decides, by its first word: Get, Find, List, Search, Count, Fetch and Load are GET;
        /// Delete and Remove are DELETE; Update and Replace are PUT; Patch is PATCH; anything else is POST.
        /// A word only counts when the name continues with an uppercase letter, digit or underscore, or ends there (GetAsync, not
        /// Getaway). GET and DELETE need every parameter to be a single simple value (a collection could make the URL
        /// too long); otherwise the method stays POST
        /// and the build reports BAG017 (info) saying why. The default. Give any Get/Find/List... method that changes
        /// data [Remote(Method = RemoteHttpMethod.Post)]: with cookie authentication, another site can make a
        /// browser send a GET.
        /// </summary>
        FromName = 0,

        /// <summary>
        /// Every method is POST unless it says otherwise, whatever its name. Use it to keep
        /// endpoints from changing, or when Get/Find/List... methods may change data.
        /// </summary>
        AlwaysPost = 1,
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
