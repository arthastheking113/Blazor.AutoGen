using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using TestContracts;
using Xunit;

namespace Blazor.AutoGen.Tests;

/// <summary>
/// [ClientOnly] methods that call [Remote] interfaces: TestClient.RemoteFromBrowser runs with the .NET clients and, in node, as
/// JavaScript, against one real server, which must get the same requests and give both the same results.
/// </summary>
public class ClientOnlyRemoteTests : IAsyncLifetime
{
    private readonly ConcurrentQueue<string> _requests = new();
    private WebApplication _app = null!;
    private ServiceProvider _client = null!;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync(b => b.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0"), pipeline: a => a.Use(async (context, next) =>
        {
            context.Request.EnableBuffering();
            var body = await new StreamReader(context.Request.Body, leaveOpen: true).ReadToEndAsync();
            context.Request.Body.Position = 0;
            _requests.Enqueue($"{context.Request.Method} {context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestFeature>()!.RawTarget} {context.Request.Headers["X-Blazor-AutoGen"]} {context.Request.ContentType} {(body.Length == 0 ? "" : System.Text.Json.Nodes.JsonNode.Parse(body)!.ToJsonString())}"); // (whatever its escapes)
            await next();
        }));
        var address = new Uri(_app.Urls.First() + "/");
        _client = _app.ClientServices(httpClient: _ => new HttpClient { BaseAddress = address });
    }

    public async Task DisposeAsync()
    {
        await _client.DisposeAsync();
        await _app.DisposeAsync();
    }

    private T Client<T>() where T : notnull => _client.GetRequiredService<T>();

    [Fact]
    public Task Query_strings_bodies_and_results_are_the_dotnet_clients() =>
        Same("Queries", () => RemoteFromBrowser.Queries(Client<IItemsService>(), Client<IAdvancedService>()));

    [Fact]
    public Task Routes_overloads_inherited_methods_and_other_projects_names_are_the_dotnet_clients() =>
        Same("Routed", () => RemoteFromBrowser.Routed(Client<ITenantOrders>(), Client<ICatalogService>(), Client<IInventoryService>(), Client<IPersonRepository>(), Client<Outer.INestedService>(), Client<IReportService>()));

    [Fact]
    public Task Errors_and_cancellation_are_the_dotnet_clients() =>
        Same("Failures", () => RemoteFromBrowser.Failures(Client<IFaultService>(), Client<IItemsService>(), Client<ICalculator>(), Client<IPersonRepository>(), Client<IAdvancedService>()));

    [Fact]
    public Task Streamed_items_are_the_dotnet_clients() =>
        Same("Streams", () => RemoteFromBrowser.Streams(Client<IStreamingService>(), Client<IFaultService>()));

    // The requests in the order they came, but for those made at once (Task.WhenAll), which come in any order: neighbors to one
    // endpoint, put in the order of their bodies.
    private string[] Sent()
    {
        var all = _requests.ToArray();
        static string Endpoint(string request) => string.Join(' ', request.Split(' ').Take(2));
        for (var i = 0; i < all.Length;)
        {
            var end = i + 1;
            while (end < all.Length && Endpoint(all[end]) == Endpoint(all[i])) end++;
            Array.Sort(all, i, end - i, StringComparer.Ordinal);
            i = end;
        }
        return all;
    }

    private async Task Same(string method, Func<Task<string>> dotnet)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; // (node's Intl has no numbers here: see InNode)
        try
        {
            var expected = await dotnet();
            var sent = Sent();
            _requests.Clear();
            var script = "{ const f = fetch; globalThis.fetch = (u, i) => f(new URL(u, '" + _app.Urls.First() + "/'), i); }\n" + BlazorAutoGenScripts.Script
                         + "\nBlazorAutoGen.Test = { Run: () => BlazorAutoGen['TestClient.RemoteFromBrowser']." + method + "(1, 1, 1, 1, 1, 1) };";
            if (await Task.Run(() => ClientOnlyTests.InNode(script, "Test")) is not { } result) return; // no node here
            Assert.Equal(expected.Replace("\r\n", "\n"), result);
            Assert.Equal(sent, Sent());
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }
}
