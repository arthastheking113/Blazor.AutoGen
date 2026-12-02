using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestNamedContracts;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

public class OrderBook : IOrderBook
{
    private static readonly ConcurrentDictionary<int, Entry> Entries = new();
    private static int _next = 100;

    public Task<Entry?> GetAsync(int id) => Task.FromResult(id == 0 ? null : new Entry(id, $"entry {id}", id));
    public Task<Entry[]> FindByName(string name) => Task.FromResult(new[] { new Entry(1, name, 1) });
    public Task<Entry[]> ListAsync(int[] ids) => Task.FromResult(ids.Select(i => new Entry(i, $"entry {i}", i)).ToArray());
    public Task<Entry[]> SearchAsync(string? text, int page) => Task.FromResult(new[] { new Entry(page, text ?? "(none)", 0) });
    public Task<int> CountAsync() => Task.FromResult(42);
    public Task<Entry[]> GetByFilterAsync(EntryFilter filter) => Task.FromResult(new[] { new Entry(0, filter.Text ?? "", filter.MinimumQuantity) });
    public Task<bool> DeleteAsync(int id) => Task.FromResult(Entries.TryRemove(id, out _) || id > 0);

    public Task RemoveAllAsync()
    {
        Entries.Clear();
        return Task.CompletedTask;
    }

    public Task<Entry> UpdateAsync(Entry entry) => Task.FromResult(Entries[entry.Id] = entry);
    public Task<Entry> ReplaceAsync(int id, Entry entry) => Task.FromResult(Entries[id] = entry with { Id = id });
    public Task<Entry> PatchNameAsync(int id, string name) => Task.FromResult(new Entry(id, name, 0));
    public Task<Entry> CreateAsync(string name, int quantity) => Task.FromResult(new Entry(Interlocked.Increment(ref _next), name, quantity));
    public Task<string> Getaway() => Task.FromResult("away");
    public Task<Entry> GetOrCreateAsync(string name) => Task.FromResult(new Entry(1, name, 0));
}

/// <summary>
/// [assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.FromName)] in a separate contracts library: the
/// client project (TestClient) and the server project (these tests) both read it from there and agree over HTTP.
/// </summary>
public sealed class NamedMethodTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private readonly CountingHandler _seen = new();
    private IOrderBook _book = null!;

    public async Task InitializeAsync()
    {
        _app = await StartAsync();
        _book = _app.ClientServices(httpClient: _ => Clients.Over(_app, _seen)).GetRequiredService<IOrderBook>();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private string Last => $"{_seen.Seen[^1].Method} {_seen.Seen[^1].RequestUri!.PathAndQuery}{(_seen.Seen[^1].Content is null ? "" : " +body")}";

    private const string Route = "/_remote/TestNamedContracts.IOrderBook/";

    [Fact]
    public async Task Read_words_become_GETs_with_the_parameters_in_the_query_string()
    {
        Assert.Equal(new Entry(5, "entry 5", 5), await _book.GetAsync(5));
        Assert.Equal($"GET {Route}GetAsync?id=5", Last);
        Assert.Null(await _book.GetAsync(0));

        Assert.Equal("ada", (await _book.FindByName("ada")).Single().Name);
        Assert.Equal($"GET {Route}FindByName?name=ada", Last);

        Assert.Equal(new Entry(3, "(none)", 0), (await _book.SearchAsync(null, 3)).Single());
        Assert.Equal($"GET {Route}SearchAsync?page=3", Last);

        Assert.Equal(42, await _book.CountAsync());
        Assert.Equal($"GET {Route}CountAsync", Last);
    }

    [Fact]
    public async Task A_read_word_with_a_DTO_parameter_stays_POST()
    {
        Assert.Equal(new Entry(0, "x", 2), (await _book.GetByFilterAsync(new EntryFilter("x", 2))).Single());
        Assert.Equal($"POST {Route}GetByFilterAsync +body", Last);
    }

    [Fact]
    public async Task A_read_word_with_a_collection_parameter_stays_POST()
    {
        // A collection would fit in a query string, but a long one would overflow the URL. Only an explicit
        // [Remote(Method = RemoteHttpMethod.Get)] sends it there.
        Assert.Equal([1, 2], (await _book.ListAsync([1, 2])).Select(e => e.Id));
        Assert.Equal($"POST {Route}ListAsync +body", Last);
    }

    [Fact]
    public async Task Delete_and_Remove_become_DELETE_Update_and_Replace_PUT_and_Patch_PATCH()
    {
        Assert.True(await _book.DeleteAsync(3));
        Assert.Equal($"DELETE {Route}DeleteAsync?id=3", Last);

        await _book.RemoveAllAsync();
        Assert.Equal($"DELETE {Route}RemoveAllAsync", Last);

        Assert.Equal(new Entry(7, "pen", 2), await _book.UpdateAsync(new Entry(7, "pen", 2)));
        Assert.Equal($"PUT {Route}UpdateAsync +body", Last);

        Assert.Equal(new Entry(8, "ink", 1), await _book.ReplaceAsync(8, new Entry(0, "ink", 1)));
        Assert.Equal($"PUT {Route}ReplaceAsync +body", Last);

        Assert.Equal(new Entry(9, "cap", 0), await _book.PatchNameAsync(9, "cap"));
        Assert.Equal($"PATCH {Route}PatchNameAsync +body", Last);
    }

    [Fact]
    public async Task Other_names_and_explicit_methods_stay_POST()
    {
        Assert.Equal("pad", (await _book.CreateAsync("pad", 3)).Name);
        Assert.Equal($"POST {Route}CreateAsync +body", Last);

        Assert.Equal("away", await _book.Getaway());
        Assert.Equal($"POST {Route}Getaway +body", Last);

        Assert.Equal("box", (await _book.GetOrCreateAsync("box")).Name);
        Assert.Equal($"POST {Route}GetOrCreateAsync +body", Last);
    }

    [Theory]
    [InlineData("GET", "GetAsync?id=1", HttpStatusCode.OK)]
    [InlineData("POST", "GetAsync", HttpStatusCode.MethodNotAllowed)]   // the name made it a GET, and only a GET
    [InlineData("DELETE", "DeleteAsync?id=1", HttpStatusCode.OK)]
    [InlineData("GET", "DeleteAsync?id=1", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "UpdateAsync", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "Getaway", HttpStatusCode.MethodNotAllowed)]
    public async Task The_server_maps_each_endpoint_with_the_method_the_client_uses(string method, string path, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), Route + path);
        if (method == "POST") request.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        Assert.Equal(expected, (await _app.GetTestClient().SendAsync(request)).StatusCode);
    }
}
