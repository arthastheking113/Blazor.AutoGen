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
        Regex.Matches(Generated(output, "Server.g.cs"), "MapPost\\(group, \"([^\"]*)\"").Select(m => m.Groups[1].Value).Order().ToList();

    private static List<string> ClientRoutes(Compilation output) =>
        Regex.Matches(Generated(output, "Client.g.cs"), "Uri \\w+_Route = new\\(\"([^\"]*)\"").Select(m => m.Groups[1].Value).Order().ToList();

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
        Assert.Contains("Metadata(type_App_ISearch, \"FindAsync\", new global::System.Type[] { typeof(string) }", server);
        Assert.Contains("Metadata(type_App_ISearch, \"FindAsync\", new global::System.Type[] { typeof(int), typeof(global::System.Threading.CancellationToken) }", server);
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
    [InlineData("[Remote(\"api/{id}\")] public interface I { Task GoAsync(); }")]
    [InlineData("[Remote(\"\")] public interface I { Task GoAsync(); }")]
    [InlineData("[Remote] public interface I { [Remote(\"a b\")] Task GoAsync(); }")]
    [InlineData("[Remote] public interface I { [Remote(\"a?b=1\")] Task GoAsync(); }")]
    [InlineData("[Remote] public interface I { [Remote(\"a//b\")] Task GoAsync(); }")]
    public void Routes_must_be_literal_paths(string source) =>
        Assert.Contains(Diagnostics(source), d => d.Id == "BAG013" && d.Severity == DiagnosticSeverity.Error);

    [Fact]
    public void Unknown_convention_tokens_are_invalid_routes() =>
        Assert.Contains(Diagnostics("[assembly: RemoteConvention(\"api/[area]/[method]\")] [Remote] public interface IThing { Task GoAsync(); }"), d => d.Id == "BAG013");

    // ---- Controller conflicts ----

    private const string Remote = "namespace App { [Remote] public interface IOrderService { [Remote(\"/api/orders/list\")] Task ListAsync(); } }";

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
    // The attributes live on the other half of a partial class.
    [InlineData("[ApiController, Route(\"api/orders\")] public partial class Orders : ControllerBase { } public partial class Orders { [HttpPost(\"list\")] public IActionResult List() => Ok(); }")]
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
    public void Routes_that_do_not_collide_are_fine(string controller) =>
        Assert.DoesNotContain(Diagnostics(Web(controller) + Remote), d => d.Id == "BAG012");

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
