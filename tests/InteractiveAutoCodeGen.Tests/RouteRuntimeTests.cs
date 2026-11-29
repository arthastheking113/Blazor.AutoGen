using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using TestContracts;
using Xunit;
using static InteractiveAutoCodeGen.Tests.TestApp;

namespace InteractiveAutoCodeGen.Tests;

/// <summary>Custom routes, conventions and overloads over real HTTP: the proxy and the endpoint must agree.</summary>
public sealed class RouteRuntimeTests : IAsyncLifetime
{
    private WebApplication _app = null!;

    public async Task InitializeAsync() => _app = await StartAsync(
        b => b.Services.AddControllers().AddApplicationPart(typeof(SharedController).Assembly),
        a => { a.MapControllers(); return a.MapRemoteServices(); });

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task<(HttpStatusCode Status, string Body)> Post(string route, string json)
    {
        var response = await _app.GetTestClient().PostAsync(route, new StringContent(json, Encoding.UTF8, "application/json"));
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Overloads_each_reach_their_own_implementation()
    {
        var catalog = _app.Client<ICatalogService>();

        Assert.Equal("by name ada", await catalog.FindAsync("ada"));
        Assert.Equal("by id 7 page 2", await catalog.FindAsync(7, 2));
        Assert.Equal("all", await catalog.FindAsync());
    }

    [Theory]
    [InlineData("/api/catalog/FindAsync-name", """{"name":"ada"}""", "\"by name ada\"")]
    [InlineData("/api/catalog/FindAsync-id-page", """{"id":7,"page":2}""", "\"by id 7 page 2\"")]
    [InlineData("/api/catalog/FindAsync", "{}", "\"all\"")]
    [InlineData("/api/catalog/by-key", """{"key":"k"}""", "\"lookup k\"")]
    [InlineData("/api/search/everything", """{"query":"q"}""", "\"search q\"")]
    [InlineData("/api/reports/daily", """{"day":"2026-11-28"}""", "28")]
    [InlineData("/API/Catalog/BY-KEY/", """{"key":"k"}""", "\"lookup k\"")] // routing is case-insensitive
    public async Task Endpoints_are_mapped_at_the_declared_routes(string route, string body, string expected)
    {
        var (status, response) = await Post(route, body);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(expected, response);
    }

    [Fact]
    public async Task Relative_and_absolute_method_routes_work_through_the_proxy()
    {
        Assert.Equal("lookup k", await _app.Client<ICatalogService>().LookupAsync("k"));
        Assert.Equal("search q", await _app.Client<ICatalogService>().SearchAsync("q"));
        Assert.Equal(28, await _app.Client<IReportService>().DailyAsync(new DateOnly(2026, 11, 28)));
        await Assert.ThrowsAsync<NotSupportedException>(() => _app.Client<IReportService>().RebuildAsync());
    }

    [Fact]
    public async Task The_assembly_convention_names_routes_like_a_controller()
    {
        Assert.Equal(HttpStatusCode.OK, (await Post("/api/inventory/get-stock-skus", """{"skus":["a"]}""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Post("/api/inventory/get-stock-warehouse-minimum", """{"warehouse":"w","minimum":3}""")).Status);
        Assert.Equal([new StockItem("w", 3)], await _app.Client<IInventoryService>().GetStockAsync("w", 3));
    }

    [Theory]
    [InlineData("/_remote/TestClient.ICatalogService/FindAsync")]
    [InlineData("/_remote/TestContracts.IInventoryService/GetStockAsync")]
    [InlineData("/api/catalog/LookupAsync")]
    public async Task Default_routes_are_not_mapped_once_a_route_is_declared(string route) =>
        Assert.Equal(HttpStatusCode.NotFound, (await Post(route, "{}")).Status);

    [Fact]
    public async Task Controllers_and_remote_endpoints_share_the_api_prefix_in_one_app()
    {
        Assert.Contains("\"full_name\":\"Ada\"", (await Post("/api/shared", """{"full_name":"Ada"}""")).Body);
        Assert.Equal("by name ada", await _app.Client<ICatalogService>().FindAsync("ada"));
    }
}

public class RouteHostingTests
{
    [Fact]
    public async Task Group_conventions_still_cover_endpoints_with_custom_routes()
    {
        await using var app = await StartWithHeaderAuthAsync(map: a => a.MapRemoteServices().RequireAuthorization());

        Assert.Equal(401, await StatusOf(() => app.Client<ICatalogService>().SearchAsync("q")));
        Assert.Equal("search q", await app.Client<ICatalogService>(As("ada")).SearchAsync("q"));
    }

    [Fact]
    public async Task Custom_routes_work_under_a_parent_group()
    {
        await using var app = await StartAsync(map: a => a.MapGroup("/v2").MapRemoteServices());

        Assert.Equal("search q", await app.Client<ICatalogService>(baseAddress: "http://localhost/v2/").SearchAsync("q"));
        Assert.Equal("by id 1 page 1", await app.Client<ICatalogService>(baseAddress: "http://localhost/v2/").FindAsync(1, 1));
    }
}
