using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Blazor.AutoGen.Tests;

/// <summary>Route naming, overloads, duplicate detection, controller conflicts and convention suggestions.</summary>
public class RouteTests
{
    // Controllers go in their own namespace with their own using: MVC has a [Remote] attribute of its own
    // (remote validation), so importing both namespaces in one scope makes [Remote] ambiguous (CS0104).
    private static string Web(string controllers) => "namespace Web { using Microsoft.AspNetCore.Mvc; " + controllers + " }\n";

    private static (Compilation Output, IReadOnlyList<Diagnostic> Diagnostics) Run(string source, ProjectKind kind, params MetadataReference[] extra)
    {
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(source, kind, extra: extra), out var output, out var diagnostics);
        return (output, diagnostics);
    }

    private static string Generated(Compilation output, string suffix) =>
        output.SyntaxTrees.Single(t => t.FilePath.EndsWith(suffix)).ToString();

    private static List<string> ServerRoutes(Compilation output) =>
        Regex.Matches(Generated(output, "Server.g.cs"), "Map(?:Post|Methods)\\(group, \"([^\"]*)\"").Select(m => m.Groups[1].Value).Order().ToList();

    private static List<string> ClientRoutes(Compilation output) =>
        Regex.Matches(Generated(output, "Client.g.cs"), "RemoteMethod<[^>]+> __m\\d+ = new\\(\\s*\"([^\"]*)\"").Select(m => m.Groups[1].Value).Order().ToList();

    /// <summary>The HTTP method the generated client sends for <paramref name="route"/>: GET, POST...</summary>
    private static string ClientMethod(string client, string route) =>
        Regex.Match(client, "= new\\(\\s*\"" + Regex.Escape(route) + "\", global::System\\.Net\\.Http\\.HttpMethod\\.(\\w+)").Groups[1].Value.ToUpperInvariant();

    /// <summary>Client and server compute the same routes, they are the expected ones, and everything compiles.</summary>
    private static void AssertRoutes(string source, params string[] expected)
    {
        var server = Run(source, ProjectKind.Server);
        var client = Run(source, ProjectKind.BlazorWasm);
        foreach (var (output, diagnostics) in new[] { server, client })
        {
            var problems = diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning)
                .Concat(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)).ToList();
            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }
        Assert.Equal(expected.Order().ToList(), ServerRoutes(server.Output));
        Assert.Equal(ServerRoutes(server.Output), ClientRoutes(client.Output));
    }

    private static List<Diagnostic> Diagnostics(string source, ProjectKind kind = ProjectKind.Server, params MetadataReference[] extra)
    {
        // The test source itself must compile, or the generator sees error types and the test proves nothing.
        var sourceErrors = GeneratorTests.Compile(source, kind, extra: extra).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(sourceErrors.Count == 0, string.Join("\n", sourceErrors));
        return Run(source, kind, extra).Diagnostics.ToList();
    }

    // ---- Naming ----

    [Fact]
    public void Default_routes_are_unchanged() => AssertRoutes(
        "namespace App { [Remote] public interface IOrders { Task ListAsync(); Task<int> CountAsync(int x); } }",
        "_remote/App.IOrders/ListAsync", "_remote/App.IOrders/CountAsync");

    [Fact]
    public void Interface_route_prefixes_every_method_and_method_routes_are_relative_or_absolute() => AssertRoutes("""
        namespace App
        {
            [Remote("api/orders")]
            public interface IOrders
            {
                Task ListAsync();
                [Remote("recent")] Task RecentAsync();
                [Remote(Route = "/api/v2/orders/export")] Task ExportAsync();
                [Remote("~/legacy/orders")] Task LegacyAsync();
            }
        }
        """,
        "api/orders/ListAsync", "api/orders/recent", "api/v2/orders/export", "legacy/orders");

    [Fact]
    public void Method_only_remote_with_its_own_absolute_route() => AssertRoutes(
        "public interface IReports { [Remote(\"/api/reports/daily\")] Task<int> DailyAsync(); Task<int> RebuildAsync(); }",
        "api/reports/daily");

    [Theory]
    [InlineData("api/[service]/[method]", "RemoteRouteCasing.KebabCase", true, "api/weather/get-forecast", "api/http-client-stats/get-url")]
    [InlineData("api/[service]/[method]", "RemoteRouteCasing.LowerCase", true, "api/weather/getforecast", "api/httpclientstats/geturl")]
    [InlineData("api/[service]/[method]", "RemoteRouteCasing.AsIs", true, "api/Weather/GetForecast", "api/HTTPClientStats/GetURL")]
    [InlineData("api/[service]/[method]", "RemoteRouteCasing.AsIs", false, "api/Weather/GetForecastAsync", "api/HTTPClientStats/GetURLAsync")]
    [InlineData("v1/[controller]/[action]", "RemoteRouteCasing.KebabCase", true, "v1/weather/get-forecast", "v1/http-client-stats/get-url")]
    [InlineData("rpc/[service]", "RemoteRouteCasing.KebabCase", true, "rpc/weather/get-forecast", "rpc/http-client-stats/get-url")]
    public void Assembly_convention_names_every_interface(string template, string casing, bool stripAsync, string weather, string stats) => AssertRoutes($$"""
        [assembly: RemoteConvention("{{template}}", Casing = {{casing}}, StripAsyncSuffix = {{(stripAsync ? "true" : "false")}})]
        namespace App
        {
            [Remote] public interface IWeatherService { Task<int> GetForecastAsync(int days); }
            [Remote] public interface IHTTPClientStats { Task<int> GetURLAsync(); }
        }
        """, weather, stats);

    [Fact]
    public void Convention_combines_with_interface_and_method_routes() => AssertRoutes("""
        [assembly: RemoteConvention("api/[service]/[method]", Casing = RemoteRouteCasing.KebabCase)]
        namespace App
        {
            [Remote("api/v9/wx")] public interface IWeatherService { Task<int> GetForecastAsync(); }
            [Remote] public interface IOrderService { [Remote("now")] Task<int> CurrentAsync(); [Remote("/x/y")] Task<int> OtherAsync(); }
        }
        """,
        "api/v9/wx/get-forecast", "api/order/now", "x/y");

    // ---- Overloads ----

    [Fact]
    public void Overloads_get_distinct_routes_and_compile_on_both_sides() => AssertRoutes("""
        namespace App
        {
            [Remote] public interface ISearch
            {
                Task<string> FindAsync();
                Task<string> FindAsync(string name);
                Task<string> FindAsync(int id, int page, CancellationToken ct = default);
                [Remote("by-tag")] Task<string> FindAsync(Guid tag);
            }
        }
        """,
        "_remote/App.ISearch/FindAsync", "_remote/App.ISearch/FindAsync-name", "_remote/App.ISearch/FindAsync-id-page", "_remote/App.ISearch/by-tag");

    [Fact]
    public void Overload_suffix_follows_the_convention_casing() => AssertRoutes("""
        [assembly: RemoteConvention("api/[service]/[method]", Casing = RemoteRouteCasing.KebabCase)]
        namespace App { [Remote] public interface ISearchService { Task<string> FindAsync(string fullName); Task<string> FindAsync(int itemId); } }
        """,
        "api/search/find-full-name", "api/search/find-item-id");

    [Fact]
    public void A_server_only_overload_does_not_change_the_remote_route() => AssertRoutes(
        "namespace App { public interface ISearch { [Remote] Task<string> FindAsync(string name); Task<string> FindAsync(int id); } }",
        "_remote/App.ISearch/FindAsync");

    [Fact]
    public void Server_picks_the_right_overload_for_endpoint_metadata()
    {
        var server = Generated(Run("namespace App { [Remote] public interface ISearch { Task FindAsync(string name); Task FindAsync(int id, CancellationToken ct); } }", ProjectKind.Server).Output, "Server.g.cs");
        Assert.Contains("Metadata(type_App_ISearch, typeof(global::App.ISearch), \"FindAsync\", new global::System.Type[] { typeof(string) }", server);
        Assert.Contains("Metadata(type_App_ISearch, typeof(global::App.ISearch), \"FindAsync\", new global::System.Type[] { typeof(int), typeof(global::System.Threading.CancellationToken) }", server);
    }

    // ---- Duplicates ----

    [Fact]
    public void Overloads_with_the_same_parameter_names_collide_and_are_reported()
    {
        var diagnostics = Diagnostics("namespace App { [Remote] public interface ISearch { Task FindAsync(int id); Task FindAsync(string id); } }");
        var duplicates = diagnostics.Where(d => d.Id == "BAG011").ToList();
        Assert.Equal(2, duplicates.Count);
        Assert.All(duplicates, d => Assert.True(d.Location.IsInSource));
        Assert.Contains("_remote/App.ISearch/FindAsync-id", duplicates[0].GetMessage());
    }

    [Theory]
    [InlineData("[Remote(\"api/x\")] public interface IA { [Remote(\"go\")] Task GoAsync(); } [Remote] public interface IB { [Remote(\"/api/x/go\")] Task OtherAsync(); }")]
    [InlineData("[Remote(\"api/X/\")] public interface IA { [Remote(\"GO\")] Task GoAsync(); } [Remote] public interface IB { [Remote(\"/api/x/go\")] Task OtherAsync(); }")]
    [InlineData("[Remote(\"api/x\")] public interface IA { [Remote(\"go\")] Task GoAsync(); [Remote(\"/api/x/go\")] Task AgainAsync(); }")]
    public void Duplicate_routes_are_errors_compared_case_insensitively(string source)
    {
        var duplicates = Diagnostics(source).Where(d => d.Id == "BAG011").ToList();
        Assert.Equal(2, duplicates.Count);
        Assert.All(duplicates, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.All(duplicates, d => Assert.True(d.Location.IsInSource));
    }

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void Duplicates_across_projects_are_reported_on_the_local_interface(ProjectKind kind)
    {
        var contracts = GeneratorTests.Compile("namespace Shared { [Remote(\"api/shared\")] public interface IShared { Task GoAsync(); } }", ProjectKind.Contracts, name: "Shared");
        using var image = new MemoryStream();
        Assert.True(contracts.Emit(image).Success);

        var duplicates = Diagnostics("namespace Host { [Remote] public interface ILocal { [Remote(\"/api/shared/GoAsync\")] Task MineAsync(); } }",
            kind, MetadataReference.CreateFromImage(image.ToArray())).Where(d => d.Id == "BAG011").ToList();

        var only = Assert.Single(duplicates);
        Assert.True(only.Location.IsInSource);
        Assert.Contains("IShared.GoAsync", only.GetMessage());
    }

    // ---- Invalid routes ----

    [Theory]
    [InlineData("[Remote(\"api/{id?}\")] public interface I { Task GoAsync(int id); }")] // optional parameters aren't supported
    [InlineData("[Remote] public interface I { [Remote(\"a/{*rest}\")] Task GoAsync(string rest); }")] // nor catch-all ones
    [InlineData("[Remote] public interface I { [Remote(\"a/{id=1}\")] Task GoAsync(int id); }")] // nor defaults
    [InlineData("[Remote] public interface I { [Remote(\"a/{x}{y}\")] Task GoAsync(int x, int y); }")] // nor two in a row
    [InlineData("[Remote(\"\")] public interface I { Task GoAsync(); }")]
    [InlineData("[Remote] public interface I { [Remote(\"a b\")] Task GoAsync(); }")]
    [InlineData("[Remote] public interface I { [Remote(\"a?b=1\")] Task GoAsync(); }")]
    [InlineData("[Remote] public interface I { [Remote(\"a//b\")] Task GoAsync(); }")]
    [InlineData("[Remote] public interface I { [Remote(\"a\\\"b\")] Task GoAsync(); }")] // a quote would break the generated string literal
    [InlineData("[Remote] public interface I { [Remote(\"a/../b\")] Task GoAsync(); }")] // the client's URI would resolve it away
    [InlineData("[Remote(\"./api\")] public interface I { Task GoAsync(); }")]
    public void Routes_must_be_valid_paths(string source) =>
        Assert.Contains(Diagnostics(source), d => d.Id == "BAG013" && d.Severity == DiagnosticSeverity.Error);

    [Theory]
    [InlineData("[Remote] public interface I { [Remote(\"a/{x}\")] Task GoAsync(int y); }")]                // no such parameter
    [InlineData("[Remote] public interface I { [Remote(\"a/{x}/{x}\")] Task GoAsync(int x); }")]            // twice
    [InlineData("[Remote] public interface I { [Remote(\"a/{x}\")] Task GoAsync(int[] x); }")]              // not a single value
    [InlineData("[Remote] public interface I { [Remote(\"a/{x}\")] Task GoAsync(System.IO.Stream x); }")]   // a file
    [InlineData("[Remote(\"t/{tenant}\")] public interface I { Task GoAsync(int id); }")]                   // the interface's, too
    [InlineData("[Remote] public interface I { [Remote(\"a/{ID}\")] Task GoAsync(int id, int Id); }")]      // only matches ignoring case, twice
    [InlineData("[Remote] public interface I { [Remote(\"a/{id}/{ID}\")] Task GoAsync(int id, int ID); }")] // ASP.NET Core: the same name twice
    public void Route_parameters_must_name_a_simple_parameter(string source) =>
        Assert.Contains(Diagnostics(source), d => d.Id == "BAG021" && d.Severity == DiagnosticSeverity.Error);

    [Fact]
    public void Route_parameters_bind_on_both_sides() => AssertRoutes(
        """
        namespace App
        {
            [Remote("api/{tenant}/orders")]
            public interface IOrders
            {
                [Remote(RemoteHttpMethod.Get, "{id:int}")] Task<int> GetAsync(string tenant, int id);
                [Remote(RemoteHttpMethod.Delete, "{id:int}")] Task DeleteAsync(string tenant, int id);
                [Remote("{id:int}/lines/{line}")] Task AddAsync(string tenant, int id, int line, string text);
            }
        }
        """,
        "api/{tenant}/orders/{id:int}", "api/{tenant}/orders/{id:int}", "api/{tenant}/orders/{id:int}/lines/{line}");

    [Fact]
    public void A_route_name_prefers_the_parameter_of_its_exact_case()
    {
        const string source = "namespace App { [Remote] public interface I { [Remote(RemoteHttpMethod.Get, \"a/{Id}\")] Task<int> GoAsync(string id, int Id); } }";
        AssertRoutes(source, "_remote/App.I/a/{Id}");
        // The path is built from int Id; string id goes in the query.
        Assert.Matches(@"private static string __p\d+\(int Id\)", Generated(Run(source, ProjectKind.BlazorWasm).Output, "Client.g.cs"));
    }

    [Fact]
    public void Routes_that_differ_only_in_parameter_names_are_duplicates() =>
        Assert.Contains(Diagnostics("[Remote] public interface I { [Remote(RemoteHttpMethod.Get, \"a/{id:int}\")] Task<int> AAsync(int id); [Remote(RemoteHttpMethod.Get, \"a/{KEY:INT}\")] Task<int> BAsync(int key); }"),
            d => d.Id == "BAG011");

    // "5" passes both constraints at the same rank: ASP.NET Core throws AmbiguousMatchException.
    [Fact]
    public void Number_constraints_overlap() =>
        Assert.Contains(Diagnostics("[Remote] public interface I { [Remote(RemoteHttpMethod.Get, \"a/{id:int}\")] Task<int> AAsync(int id); [Remote(RemoteHttpMethod.Get, \"a/{id:long}\")] Task<int> BAsync(long id); }"),
            d => d.Id == "BAG011");

    // ASP.NET Core ranks a constrained parameter above a plain one, so a/5 goes to {id:int} and a/x to {name}.
    [Fact]
    public void A_constrained_parameter_is_not_a_duplicate_of_a_plain_one() =>
        Assert.DoesNotContain(Diagnostics("[Remote] public interface I { [Remote(RemoteHttpMethod.Get, \"a/{id:int}\")] Task<int> AAsync(int id); [Remote(RemoteHttpMethod.Get, \"a/{name}\")] Task<int> BAsync(string name); }"),
            d => d.Id == "BAG011");

    [Fact]
    public void A_file_parameter_keeps_a_get_name_on_post() =>
        Assert.Contains(Diagnostics("namespace App { [Remote] public interface I { Task GetFileAsync(System.IO.Stream content); } }", ProjectKind.BlazorWasm),
            d => d.Id == "BAG017");

    [Fact]
    public void Unknown_convention_tokens_are_invalid_routes() =>
        Assert.Contains(Diagnostics("[assembly: RemoteConvention(\"api/[area]/[method]\")] [Remote] public interface IThing { Task GoAsync(); }"), d => d.Id == "BAG013");

    // ---- Controller conflicts ----

    // POST explicitly: "List" would make it a GET, and these tests are about POST controller actions.
    private const string Remote = "namespace App { [Remote] public interface IOrderService { [Remote(\"/api/orders/list\", Method = RemoteHttpMethod.Post)] Task ListAsync(); } }";

    [Theory]
    [InlineData("[ApiController, Route(\"api/[controller]\")] public class OrdersController : ControllerBase { [HttpPost(\"list\")] public IActionResult List() => Ok(); }")]
    [InlineData("[ApiController, Route(\"api/[controller]\")] public class OrdersController : ControllerBase { [Route(\"list\")] public IActionResult List() => Ok(); }")]
    [InlineData("[ApiController, Route(\"api/[controller]\")] public class OrdersController : ControllerBase { [AcceptVerbs(\"GET\", \"POST\", Route = \"list\")] public IActionResult List() => Ok(); }")]
    [InlineData("[Route(\"api/[controller]/[action]\")] public class OrdersController : ControllerBase { [HttpPost] public Task<IActionResult> ListAsync() => null!; }")]
    [InlineData("[Route(\"x\")] public class OrdersController : ControllerBase { [HttpPost(\"~/API/Orders/List\")] public IActionResult Anything() => Ok(); }")]
    [InlineData("public class OrdersController : ControllerBase { [HttpPost(\"api/orders/list\")] public IActionResult List() => Ok(); }")]
    [InlineData("[ApiController] public class Orders : ControllerBase { [HttpPost(\"/api/orders/list\")] public IActionResult List() => Ok(); }")]
    [InlineData("[Route(\"api/[controller]\")] public abstract class ApiBase : ControllerBase { } public class OrdersController : ApiBase { [HttpPost(\"list\")] public IActionResult List() => Ok(); }")]
    // No suffix and no attributes of its own: a controller only through the base class's [Controller].
    [InlineData("[Controller] public abstract class ApiBase { } public class Orders : ApiBase { [HttpPost(\"/api/orders/list\")] public void List() { } }")]
    // An action inherited from a base controller is this controller's too.
    [InlineData("[Route(\"api/[controller]\")] public abstract class ApiBase : ControllerBase { [HttpPost(\"list\")] public IActionResult List() => Ok(); } public class OrdersController : ApiBase { }")]
    // An override without attributes keeps the base method's [HttpPost].
    [InlineData("public abstract class ApiBase : ControllerBase { [HttpPost(\"/api/orders/list\")] public virtual IActionResult List() => Ok(); } public class OrdersController : ApiBase { public override IActionResult List() => Ok(); }")]
    // The attributes live on the other half of a partial class.
    [InlineData("[ApiController, Route(\"api/orders\")] public partial class Orders : ControllerBase { } public partial class Orders { [HttpPost(\"list\")] public IActionResult List() => Ok(); }")]
    // A 'new' method doesn't hide the base action from MVC: both are actions.
    [InlineData("public abstract class ApiBase : ControllerBase { [HttpPost(\"/api/orders/list\")] public IActionResult List() => Ok(); } public class OrdersController : ApiBase { [HttpPost(\"/api/orders/other\")] public new IActionResult List() => Ok(); }")]
    // [ActionName] fills [action].
    [InlineData("[Route(\"api/orders/[action]\")] public class OrdersController : ControllerBase { [HttpPost, ActionName(\"List\")] public IActionResult Whatever() => Ok(); }")]
    public void Remote_routes_that_a_controller_POST_also_matches_are_errors(string controller)
    {
        var conflict = Assert.Single(Diagnostics(Web(controller) + Remote), d => d.Id == "BAG012");
        Assert.Equal(DiagnosticSeverity.Error, conflict.Severity);
        Assert.True(conflict.Location.IsInSource);
        Assert.Contains("IOrderService.ListAsync", conflict.GetMessage());
    }

    [Theory]
    [InlineData("[ApiController, Route(\"api/[controller]\")] public class OrdersController : ControllerBase { [HttpGet(\"list\")] public IActionResult List() => Ok(); }")]
    [InlineData("[ApiController, Route(\"api/[controller]\")] public class OrdersController : ControllerBase { [HttpPost(\"{id}\")] public IActionResult Get(string id) => Ok(); }")]
    [InlineData("[ApiController, Route(\"api/[controller]\")] public class OrdersController : ControllerBase { [NonAction, HttpPost(\"list\")] public IActionResult List() => Ok(); }")]
    [InlineData("[NonController, Route(\"api/orders\")] public class OrdersController : ControllerBase { [HttpPost(\"list\")] public IActionResult List() => Ok(); }")]
    [InlineData("[ApiController, Route(\"api/[controller]\")] public class OrdersController : ControllerBase { [HttpPost(\"list2\")] public IActionResult List() => Ok(); }")]
    [InlineData("public class OrdersController : Controller { public IActionResult List() => View(); }")] // conventional routing
    [InlineData("[NonController] public partial class OrdersController : ControllerBase { } public partial class OrdersController { [HttpPost(\"/api/orders/list\")] public IActionResult List() => Ok(); }")]
    // An override with its own route attributes replaces the base method's; one without takes the first declaration's, not those in between.
    [InlineData("public abstract class ApiBase : ControllerBase { [HttpPost(\"/api/orders/list\")] public virtual IActionResult List() => Ok(); } public class OrdersController : ApiBase { [HttpPost(\"/api/orders/other\")] public override IActionResult List() => Ok(); }")]
    [InlineData("public abstract class B0 : ControllerBase { [HttpPost(\"/api/orders/other\")] public virtual IActionResult List() => Ok(); } public abstract class B1 : B0 { [HttpPost(\"/api/orders/list\")] public override IActionResult List() => Ok(); } public class OrdersController : B1 { public override IActionResult List() => Ok(); }")]
    // Not actions to MVC: object's methods, IDisposable.Dispose, generic methods.
    [InlineData("[Route(\"api/orders/list\")] public class OrdersController : ControllerBase, System.IDisposable { public override string ToString() => \"\"; public void Dispose() { } }")]
    [InlineData("[Route(\"api/orders\")] public class OrdersController : ControllerBase { [HttpPost(\"list\")] public IActionResult List<T>() => Ok(); }")]
    public void Routes_that_do_not_collide_are_fine(string controller) =>
        Assert.DoesNotContain(Diagnostics(Web(controller) + Remote), d => d.Id == "BAG012");

    [Theory]
    [InlineData("[HttpGet(\"list\")]", "Get", true)]
    [InlineData("[HttpGet(\"list\")]", "Delete", false)]
    [InlineData("[HttpDelete(\"list\")]", "Delete", true)]
    [InlineData("[HttpPut(\"list\")]", "Put", true)]
    [InlineData("[AcceptVerbs(\"patch\", Route = \"list\")]", "Patch", true)]   // verbs compared case-insensitively
    [InlineData("[Route(\"list\")]", "Patch", true)]                            // no verb attribute: any method
    [InlineData("[HttpGet, Route(\"list\")]", "Get", true)]                      // [Route] with the verbs of the action
    [InlineData("[HttpGet, Route(\"list\")]", "Put", false)]
    [InlineData("[HttpPatch(\"list\")]", "Post", false)]
    [InlineData("[HttpHead(\"list\")]", "Get", false)]
    public void Controller_conflicts_take_the_HTTP_method_into_account(string action, string method, bool conflict)
    {
        var controller = $"[ApiController, Route(\"api/[controller]\")] public class OrdersController : ControllerBase {{ {action} public IActionResult List() => Ok(); }}";
        var remote = $"namespace App {{ [Remote] public interface IOrderService {{ [Remote(RemoteHttpMethod.{method}, \"/api/orders/list\")] Task ListAsync(); }} }}";
        var found = Diagnostics(Web(controller) + remote).Where(d => d.Id == "BAG012").ToList();
        Assert.Equal(conflict ? 1 : 0, found.Count);
        if (conflict) Assert.Contains($"{method.ToUpperInvariant()} route of controller action", found[0].GetMessage());
    }

    // ---- HTTP methods ----

    [Fact]
    public void Http_methods_come_from_the_method_then_the_interface_then_default_to_POST()
    {
        const string source = """
            namespace App
            {
                [Remote(Method = RemoteHttpMethod.Get)]
                public interface IA
                {
                    Task A();
                    [Remote(RemoteHttpMethod.Delete)] Task B();
                    [Remote("x")] Task C();                           // a route alone keeps the interface's GET
                    [Remote(Method = RemoteHttpMethod.Post)] Task D();
                }
                public interface IB
                {
                    [Remote] Task E();
                    [Remote(RemoteHttpMethod.Put, "f")] Task F();
                    [Remote(Route = "g", Method = RemoteHttpMethod.Patch)] Task G();
                }
            }
            """;
        var server = Generated(Run(source, ProjectKind.Server).Output, "Server.g.cs");
        var client = Generated(Run(source, ProjectKind.BlazorWasm).Output, "Client.g.cs");
        Assert.Empty(Diagnostics(source));

        foreach (var (route, method) in new[] { ("_remote/App.IA/A", "GET"), ("_remote/App.IA/B", "DELETE"), ("_remote/App.IA/x", "GET"),
                     ("_remote/App.IB/f", "PUT"), ("_remote/App.IB/g", "PATCH") })
            Assert.Contains($"MapMethods(group, \"{route}\", new[] {{ \"{method}\" }}", server);
        Assert.Contains("MapPost(group, \"_remote/App.IA/D\"", server);
        Assert.Contains("MapPost(group, \"_remote/App.IB/E\"", server);

        foreach (var (route, method) in new[] { ("_remote/App.IA/A", "GET"), ("_remote/App.IA/B", "DELETE"), ("_remote/App.IA/x", "GET"),
                     ("_remote/App.IA/D", "POST"), ("_remote/App.IB/E", "POST"), ("_remote/App.IB/f", "PUT"), ("_remote/App.IB/g", "PATCH") })
            Assert.Equal(method, ClientMethod(client, route));
    }

    // ---- HTTP methods from names (opt-in) ----

    private const string FromName = "[assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.FromName)]\n";

    private static void AssertMapped(string server, string route, string method) =>
        Assert.Contains(method == "POST" ? $"MapPost(group, \"{route}\"" : $"MapMethods(group, \"{route}\", new[] {{ \"{method}\" }}", server);

    [Fact]
    public void FromName_picks_the_HTTP_method_from_the_first_word_and_keeps_the_default_routes()
    {
        var source = FromName + """
            namespace App
            {
                public record Item(string Name);
                public enum Status { A }
                [Remote]
                public interface IShop
                {
                    Task<Item?> GetAsync(int id);
                    Task<Item[]> FindByName(string name);
                    Task<Item[]> List();
                    Task<Item[]> SearchAsync(string? text, int page, int size, Status? status, CancellationToken ct);
                    Task<int> CountAsync();
                    Task<Item> FetchAsync(Guid id);
                    Task<Item[]> LoadAll(int[] ids);
                    Task Get2Async(int id);
                    Task DeleteAsync(Guid id);
                    Task RemoveItem(int id);
                    Task UpdateAsync(Item item);                   // PUT whatever the parameters: they go in the body
                    Task ReplaceAsync(int id, Item item);
                    Task PatchName(int id, string name);
                    Task<Item> CreateAsync(Item item);
                    Task Getaway();                                // the word is "Getaway", not "Get"
                    Task Listen();
                    Task Updater();
                    [Remote(Method = RemoteHttpMethod.Post)] Task<Item> GetOrCreateAsync(string name); // explicit wins
                }
            }
            """;
        // A collection stays in the body unless the method asks for GET explicitly: a long one overflows the URL.
        var info = Assert.Single(Diagnostics(source));
        Assert.Equal("BAG017", info.Id);
        Assert.Contains("'IShop.LoadAll' starts with 'Load', which RemoteHttpMethodInference.FromName makes GET, but parameter 'ids' is a collection", info.GetMessage());
        var server = Generated(Run(source, ProjectKind.Server).Output, "Server.g.cs");
        foreach (var (name, method) in new[]
                 {
                     ("GetAsync", "GET"), ("FindByName", "GET"), ("List", "GET"), ("SearchAsync", "GET"), ("CountAsync", "GET"),
                     ("FetchAsync", "GET"), ("LoadAll", "POST"), ("Get2Async", "GET"), ("DeleteAsync", "DELETE"), ("RemoveItem", "DELETE"),
                     ("UpdateAsync", "PUT"), ("ReplaceAsync", "PUT"), ("PatchName", "PATCH"), ("CreateAsync", "POST"),
                     ("Getaway", "POST"), ("Listen", "POST"), ("Updater", "POST"), ("GetOrCreateAsync", "POST"),
                 })
            AssertMapped(server, "_remote/App.IShop/" + name, method);

        var client = Generated(Run(source, ProjectKind.BlazorWasm).Output, "Client.g.cs"); // the client agrees
        foreach (var (name, method) in new[] { ("GetAsync", "GET"), ("DeleteAsync", "DELETE"), ("UpdateAsync", "PUT"), ("GetOrCreateAsync", "POST") })
            Assert.Equal(method, ClientMethod(client, "_remote/App.IShop/" + name));
    }

    [Theory]
    [InlineData("", "GET", "DELETE", "PUT")]                                                                 // the default
    [InlineData("[assembly: RemoteConvention(\"api/[service]/[method]\")]", "GET", "DELETE", "PUT")]       // a template alone keeps it
    [InlineData("[assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.FromName)]", "GET", "DELETE", "PUT")]
    [InlineData("[assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)]", "POST", "POST", "POST")] // the opt-out
    [InlineData("[assembly: RemoteConvention(\"api/[service]/[method]\", HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)]", "POST", "POST", "POST")]
    public void Method_names_pick_the_HTTP_method_by_default_and_HttpMethods_Post_turns_it_off(string convention, string get, string delete, string update)
    {
        var source = convention + "\nnamespace App { [Remote] public interface IShopService { Task<int> GetAsync(int id); Task DeleteAsync(int id); Task UpdateAsync(int id); } }";
        Assert.DoesNotContain(Diagnostics(source), d => d.Severity >= DiagnosticSeverity.Warning);
        var server = Generated(Run(source, ProjectKind.Server).Output, "Server.g.cs");
        var client = Generated(Run(source, ProjectKind.BlazorWasm).Output, "Client.g.cs");
        foreach (var (name, method) in new[] { ("GetAsync", get), ("DeleteAsync", delete), ("UpdateAsync", update) })
        {
            var route = convention.Contains("[service]") ? "api/Shop/" + name.Replace("Async", "") : "_remote/App.IShopService/" + name;
            AssertMapped(server, route, method);
            Assert.Equal(method, ClientMethod(client, route)); // the client agrees
        }
    }

    [Fact]
    public void FromName_keeps_POST_and_says_why_when_a_parameter_cannot_go_in_a_query_string()
    {
        var source = FromName + """
            namespace App
            {
                public record Filter(string Text);
                [Remote]
                public interface IShop
                {
                    Task<int[]> GetOrdersAsync(Filter filter);
                    Task RemoveAsync(int id, Dictionary<string, string> reason);
                }
            }
            """;
        var info = Diagnostics(source).Where(d => d.Id == "BAG017").Select(d => (d.Severity, Message: d.GetMessage(), d.Location.IsInSource)).ToList();
        Assert.Equal(2, info.Count);
        Assert.All(info, d => Assert.Equal((DiagnosticSeverity.Info, true), (d.Severity, d.IsInSource)));
        Assert.Contains(info, d => d.Message.StartsWith("'IShop.GetOrdersAsync' starts with 'Get', which RemoteHttpMethodInference.FromName makes GET, but parameter 'filter'"));
        Assert.Contains(info, d => d.Message.StartsWith("'IShop.RemoveAsync' starts with 'Remove', which RemoteHttpMethodInference.FromName makes DELETE, but parameter 'reason'"));

        var server = Generated(Run(source, ProjectKind.Server).Output, "Server.g.cs");
        AssertMapped(server, "_remote/App.IShop/GetOrdersAsync", "POST");
        AssertMapped(server, "_remote/App.IShop/RemoveAsync", "POST");
    }

    [Fact]
    public void An_HTTP_method_on_the_interface_wins_over_FromName()
    {
        var source = FromName + "namespace App { public record Filter(string Text); [Remote(Method = RemoteHttpMethod.Post)] public interface IShop { Task<int> GetAsync(int id); Task<int> GetByFilter(Filter f); } }";
        Assert.Empty(Diagnostics(source)); // no BAG017 either: the name isn't consulted
        var server = Generated(Run(source, ProjectKind.Server).Output, "Server.g.cs");
        AssertMapped(server, "_remote/App.IShop/GetAsync", "POST");
    }

    [Fact]
    public void FromName_works_with_a_route_template()
    {
        var source = "[assembly: RemoteConvention(\"api/[service]/[method]\", Casing = RemoteRouteCasing.KebabCase, HttpMethodInference = RemoteHttpMethodInference.FromName)]\n"
                     + "namespace App { [Remote] public interface IWeatherService { Task<int> GetForecastAsync(DateOnly day); Task SaveForecastAsync(int value); } }";
        var server = Generated(Run(source, ProjectKind.Server).Output, "Server.g.cs");
        AssertMapped(server, "api/weather/get-forecast", "GET");
        AssertMapped(server, "api/weather/save-forecast", "POST");
    }

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void FromName_is_read_from_the_assembly_that_declares_the_interface(ProjectKind kind)
    {
        var contracts = GeneratorTests.Compile(FromName + "namespace Shared { [Remote] public interface IShared { Task<int> GetAsync(int id); } }", ProjectKind.Contracts, name: "Shared");
        using var image = new MemoryStream();
        Assert.True(contracts.Emit(image).Success);

        // The host has no convention of its own; the interface still gets the contracts library's GET.
        var output = GeneratorTests.Compile("namespace Host { public class Unused { } }", kind, extra: [MetadataReference.CreateFromImage(image.ToArray())]);
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(output, out var generated, out _);
        if (kind == ProjectKind.Server) AssertMapped(Generated(generated, "Server.g.cs"), "_remote/Shared.IShared/GetAsync", "GET");
        else Assert.Equal("GET", ClientMethod(Generated(generated, "Client.g.cs"), "_remote/Shared.IShared/GetAsync"));
    }

    [Fact]
    public void The_same_route_with_different_HTTP_methods_is_not_a_duplicate() =>
        Assert.DoesNotContain(Diagnostics("""
            namespace App
            {
                [Remote("api/items")]
                public interface IItems
                {
                    [Remote(RemoteHttpMethod.Get, "one")] Task<int> Get(int id);
                    [Remote(RemoteHttpMethod.Delete, "one")] Task Delete(int id);
                    [Remote(RemoteHttpMethod.Put, "one")] Task Put(int id);
                    [Remote("one")] Task Post(int id);
                }
            }
            """), d => d.Id == "BAG011");

    [Fact]
    public void The_same_route_and_HTTP_method_is_a_duplicate()
    {
        var duplicates = Diagnostics("""
            namespace App
            {
                [Remote("api/items")]
                public interface IItems
                {
                    [Remote(RemoteHttpMethod.Get, "one")] Task<int> A(int id);
                    [Remote(RemoteHttpMethod.Get, "ONE")] Task<int> B(int id);
                }
            }
            """).Where(d => d.Id == "BAG011").ToList();
        Assert.Equal(2, duplicates.Count);
        Assert.StartsWith("GET route 'api/items/", duplicates[0].GetMessage());
    }

    [Fact]
    public void Controller_checks_only_run_in_the_server_project() =>
        Assert.DoesNotContain(Diagnostics(Remote, ProjectKind.BlazorWasm), d => d.Id is "BAG012" or "BAG014");

    [Fact]
    public void An_alias_resolves_the_clash_with_MVCs_own_Remote_attribute()
    {
        // In a file that imports both namespaces, the alias wins over MVC's remote-validation [Remote].
        const string source = """
            using Microsoft.AspNetCore.Mvc;
            using RemoteAttribute = Blazor.AutoGen.RemoteAttribute;
            namespace App { [Remote("api/clash")] public interface IClash { Task GoAsync(); } }
            """;
        Assert.DoesNotContain(Diagnostics(source), d => d.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("api/clash/GoAsync", ServerRoutes(Run(source, ProjectKind.Server).Output));
    }

    // ---- Following the controllers' naming ----

    [Theory]
    [InlineData("[Route(\"api/[controller]\")] public class OrdersController : ControllerBase { }", "api/[service]/[method]", "")]
    [InlineData("[Route(\"api/v2/[controller]\")] public class OrdersController : ControllerBase { }", "api/v2/[service]/[method]", "")]
    [InlineData("[Route(\"api/order-items\")] public class OrderItemsController : ControllerBase { }", "api/[service]/[method]", "Casing = Blazor.AutoGen.RemoteRouteCasing.KebabCase")]
    [InlineData("[Route(\"api/orders\")] public class OrdersController : ControllerBase { }", "api/[service]/[method]", "Casing = Blazor.AutoGen.RemoteRouteCasing.LowerCase")]
    public void Suggests_a_convention_that_matches_the_controllers(string controller, string template, string casing)
    {
        var suggestion = Assert.Single(Diagnostics(Web(controller) + "namespace App { [Remote] public interface IOrderService { Task ListAsync(); } }"), d => d.Id == "BAG014");
        Assert.Equal(DiagnosticSeverity.Info, suggestion.Severity);
        Assert.Contains($"RemoteConvention(\"{template}\"", suggestion.GetMessage());
        if (casing.Length > 0) Assert.Contains(casing, suggestion.GetMessage());
        else Assert.DoesNotContain("Casing", suggestion.GetMessage());
        Assert.Contains("Test", suggestion.GetMessage()); // the assembly that declares the interfaces
    }

    [Theory]
    [InlineData("[assembly: RemoteConvention(\"api/[service]/[method]\")]")]
    [InlineData("")]
    public void No_suggestion_once_routes_are_chosen_or_without_controllers(string convention)
    {
        var controller = convention.Length > 0 ? Web("[Route(\"api/[controller]\")] public class OrdersController : ControllerBase { }") : "";
        Assert.DoesNotContain(Diagnostics(convention + controller + "namespace App { [Remote] public interface IOrderService { Task ListAsync(); } }"), d => d.Id == "BAG014");
    }

    [Fact]
    public void Following_the_suggestion_gives_controller_shaped_routes() => AssertRoutes("""
        [assembly: RemoteConvention("api/[service]/[method]", Casing = RemoteRouteCasing.LowerCase)]
        namespace App { [Remote] public interface IOrderService { Task<int> ListAsync(); Task<int> ByCustomerAsync(int customerId); } }
        """,
        "api/order/list", "api/order/bycustomer");
}
