using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

/// <summary>
/// The wrong HTTP method gets 405 and an Allow header, also in an app that turns error statuses into pages, as the
/// Blazor template does with UseStatusCodePagesWithReExecute.
/// </summary>
public sealed class MethodNotAllowedTests : IAsyncLifetime
{
    private WebApplication _app = null!;

    public async Task InitializeAsync() => _app = await StartAsync(
        pipeline: a =>
        {
            a.UseStatusCodePages(async context => await context.HttpContext.Response.WriteAsync("an error page"));
            a.MapGet("/_remote/TestClient.ICalculator/AddAsync", () => "my own GET"); // your endpoint on a remote route
        });

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task<(HttpStatusCode Status, string Allow, string Body)> Send(string method, string uri, string? json = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), uri);
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await _app.GetTestClient().SendAsync(request);
        return (response.StatusCode, string.Join(", ", response.Content.Headers.Allow), await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("POST", "/api/items/CountAsync", "GET")]                          // POST to a GET endpoint
    [InlineData("HEAD", "/api/items/CountAsync", "GET")]
    [InlineData("PUT", "/api/items/all", "DELETE")]
    [InlineData("DELETE", "/_remote/TestClient.IAdvancedService/EchoNullAsync", "POST")] // to a POST endpoint
    [InlineData("POST", "/api/items/item", "DELETE, GET, PATCH, PUT")]            // one route, four methods
    [InlineData("OPTIONS", "/API/Items/Item/", "DELETE, GET, PATCH, PUT")]         // routes compare case-insensitively
    public async Task The_wrong_method_gets_405_with_the_allowed_methods_and_no_error_page(string method, string uri, string allow)
    {
        var (status, actualAllow, body) = await Send(method, uri);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, status);
        Assert.Equal(allow, actualAllow);
        Assert.Equal("", body);
    }

    [Fact]
    public async Task The_right_method_still_reaches_the_endpoint()
    {
        Assert.Equal((HttpStatusCode.OK, "", "3"), await Send("GET", "/api/items/CountAsync"));
        Assert.Equal((HttpStatusCode.OK, "", "\"get 5\""), await Send("GET", "/api/items/item?id=5"));
        Assert.Equal((HttpStatusCode.OK, "", "\"put 5 pen 2\""), await Send("PUT", "/api/items/item", """{"id":5,"item":{"name":"pen","quantity":2}}"""));
    }

    [Fact]
    public async Task Your_own_endpoint_on_the_same_path_wins_for_its_method()
    {
        Assert.Equal((HttpStatusCode.OK, "", "my own GET"), await Send("GET", "/_remote/TestClient.ICalculator/AddAsync"));
        Assert.Equal((HttpStatusCode.OK, "", "5"), await Send("POST", "/_remote/TestClient.ICalculator/AddAsync", """{"a":2,"b":3}"""));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Send("DELETE", "/_remote/TestClient.ICalculator/AddAsync")).Status);
    }

    [Fact]
    public async Task Other_errors_of_remote_endpoints_still_skip_the_error_page()
    {
        // Problem details from the endpoint, not the app's error page.
        var (status, _, body) = await Send("GET", "/api/items/item?id=abc");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("Query parameter 'id'", body);
        (status, _, body) = await Send("PUT", "/api/items/item");
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, status);
        Assert.Contains("must be JSON", body);
    }

    [Fact]
    public async Task Paths_that_are_not_remote_routes_are_left_alone()
    {
        var (status, _, body) = await Send("POST", "/api/items/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal("an error page", body);
    }
}
