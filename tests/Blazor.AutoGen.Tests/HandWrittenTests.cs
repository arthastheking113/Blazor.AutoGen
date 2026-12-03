using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

public class HandWrittenService : IHandWrittenService
{
    public Task<string> GeneratedAsync(string name) => Task.FromResult($"generated {name}");
    public Task<string> HandWrittenAsync(int id) => Task.FromResult($"in-process {id}");
}

/// <summary>[Remote(Exclude = true)] methods, written by hand in a [RemoteClient] class.</summary>
public sealed class HandWrittenTests
{
    [Fact]
    public async Task Generated_and_hand_written_methods_live_in_one_client()
    {
        await using var app = await StartAsync(map: a =>
        {
            a.MapGet("api/hand/custom/{id:int}", (int id) => $"custom {id}");
            return a.MapRemoteServices();
        });
        var service = app.Client<IHandWrittenService>();
        Assert.Equal("HandWrittenClient", service.GetType().Name);
        Assert.Equal("generated ada", await service.GeneratedAsync("ada"));
        Assert.Equal("custom 7", await service.HandWrittenAsync(7));

        // The excluded method has no generated endpoint.
        var response = await app.GetTestClient().PostAsync("/api/hand/HandWrittenAsync", System.Net.Http.Json.JsonContent.Create(new { id = 7 }));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
