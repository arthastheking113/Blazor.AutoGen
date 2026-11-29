using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static InteractiveAutoCodeGen.Tests.TestApp;

namespace InteractiveAutoCodeGen.Tests;

/// <summary>
/// One proxy (and one RemoteHttp) is shared by everything in a scope, and in WebAssembly the whole app is one
/// scope, so concurrent calls must never see each other's arguments, results, headers or users.
/// </summary>
public class ConcurrencyTests
{
    private const int Calls = 500;

    [Fact]
    public async Task Parallel_calls_through_one_proxy_keep_their_own_arguments_and_results()
    {
        await using var app = await StartAsync();
        using var client = app.ClientServices();
        var calculator = client.GetRequiredService<ICalculator>();
        var advanced = client.GetRequiredService<IAdvancedService>();

        var sums = Task.WhenAll(Enumerable.Range(0, Calls).Select(i => Task.Run(() => calculator.AddAsync(i, i))));
        var pages = Task.WhenAll(Enumerable.Range(1, 100).Select(i => Task.Run(() => advanced.SearchAsync($"t{i}", null, [i], new() { ["k"] = "v" }, i))));

        Assert.Equal(Enumerable.Range(0, Calls).Select(i => i * 2), await sums);
        var results = await pages;
        for (var i = 1; i <= 100; i++) Assert.Equal(i, results[i - 1].Items[0].Lines[$"kt{i}"]);
    }

    [Fact]
    public async Task A_shared_filter_never_mixes_up_concurrent_calls()
    {
        await using var app = await StartAsync();
        using var client = app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new LambdaFilter(async (c, next) =>
        {
            var a = (int)c["a"]!;
            c.Items["original"] = a;
            await Task.Yield();             // interleave with other calls
            c["a"] = a + 1000;
            var result = (int)(await next(c))!;
            return result - (int)c.Items["original"]!; // = 1000 + b, only if this call's own data was used
        })));
        var calculator = client.GetRequiredService<ICalculator>();

        var results = await Task.WhenAll(Enumerable.Range(0, Calls).Select(i => Task.Run(() => calculator.AddAsync(i, i))));
        Assert.Equal(Enumerable.Range(0, Calls).Select(i => 1000 + i), results);
    }

    [Fact]
    public async Task Many_scopes_starting_at_once_share_the_json_options_safely()
    {
        await using var app = await StartAsync();
        using var client = app.ClientServices(); // fresh options, so first use happens concurrently below

        var results = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(async () =>
        {
            using var scope = client.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ICalculator>().FindAsync(i % 2 == 0 ? "ada" : $"x{i}");
        })));

        for (var i = 0; i < results.Length; i++)
            if (i % 2 == 0) Assert.Equal(new Person("Ada", 36), results[i]); else Assert.Null(results[i]);
    }

    [Fact]
    public async Task Concurrent_requests_from_different_users_each_see_their_own_user_on_the_server()
    {
        await using var app = await StartWithHeaderAuthAsync();
        var clients = Enumerable.Range(0, 20).Select(u => app.Client<ISecureService>(As($"user{u}"))).ToArray();

        var calls = Enumerable.Range(0, Calls).Select(i => (User: i % 20, Task: Task.Run(() => clients[i % 20].WhoAmIAsync()))).ToList();
        await Task.WhenAll(calls.Select(c => c.Task));

        Assert.All(calls, c => Assert.Equal($"user{c.User}", c.Task.Result));
    }
}
