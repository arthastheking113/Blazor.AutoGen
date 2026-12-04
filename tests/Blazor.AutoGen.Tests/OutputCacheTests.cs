using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

/// <summary>[OutputCache] on the implementation works like on a hand-written endpoint: it is endpoint metadata.</summary>
public sealed class OutputCacheTests
{
    private sealed class CachedItems : ItemsService, IItemsService
    {
        public static int Calls;
        [OutputCache(Duration = 60)]
        public new Task<int> CountAsync() => Task.FromResult(Interlocked.Increment(ref Calls));
    }

    [Fact]
    public async Task OutputCache_on_the_implementation_serves_repeated_GETs_from_the_cache()
    {
        await using var app = await StartAsync(
            b => { b.Services.AddOutputCache(); b.Services.AddScoped<IItemsService, CachedItems>(); },
            pipeline: a => a.UseOutputCache());
        var http = app.GetTestClient();

        var first = await http.GetStringAsync("/api/items/CountAsync");
        var second = await http.GetStringAsync("/api/items/CountAsync");

        Assert.Equal(first, second);
        Assert.Equal(1, CachedItems.Calls); // the service ran once
    }
}
