using System.Net.Http.Json;
using BenchmarkDotNet.Attributes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TestClient;

namespace InteractiveAutoCodeGen.Benchmarks;

public class Calculator : ICalculator
{
    public Task<int> AddAsync(int a, int b, CancellationToken cancellationToken = default) => Task.FromResult(a + b);
    public ValueTask<Person?> FindAsync(string name) => new(new Person(name, 36));
    public Task ResetAsync() => Task.CompletedTask;
    public ValueTask<int> CountAsync() => new(42);
    public Task<string> EchoAsync(string @class) => Task.FromResult(@class);
}

/// <summary>
/// Cost per call. Baselines = the endpoint + HttpClient code you would write by hand today.
/// Compare with Kestrel = true. Over the in-memory TestServer some cases land in a ~2x slower mode
/// from thread scheduling inside TestServer: CPU traces (dotnet-trace) of the slow and fast cases
/// showed the same work, and the same calls timed in a plain loop cost the same.
/// </summary>
[MemoryDiagnoser]
public class RuntimeBenchmarks
{
    private record AddRequest(int A, int B);
    private record FindRequest(string Name);

    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private ICalculator _proxy = null!;
    private ICalculator _filtered = null!;
    private ICalculator _direct = null!;

    /// <summary>false = in-memory TestServer (no network); true = real Kestrel on loopback with a socket HttpClient.</summary>
    [Params(false, true)]
    public bool Kestrel { get; set; }

    [GlobalSetup]
    public async Task Setup()
    {
        var builder = WebApplication.CreateBuilder();
        if (Kestrel) builder.WebHost.UseKestrel(o => o.Listen(System.Net.IPAddress.Loopback, 0));
        else builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddRemoteServices();
        _app = builder.Build();

        // What you write by hand without the generator.
        _app.MapPost("/hand/add", (AddRequest r, ICalculator calculator, CancellationToken ct) => calculator.AddAsync(r.A, r.B, ct));
        _app.MapPost("/hand/find", (FindRequest r, ICalculator calculator) => calculator.FindAsync(r.Name));
        _app.MapRemoteServices();
        await _app.StartAsync();

        _http = Kestrel
            ? new HttpClient { BaseAddress = new Uri(_app.Urls.First() + "/") }
            : _app.GetTestClient();
        _proxy = new ServiceCollection().AddTestClients(_ => _http).BuildServiceProvider().GetRequiredService<ICalculator>();
        _filtered = new ServiceCollection()
            .AddSingleton<IRemoteCallFilter, PassThroughFilter>()
            .AddSingleton<IRemoteCallFilter, PassThroughFilter>()
            .AddTestClients(_ => _http).BuildServiceProvider().GetRequiredService<ICalculator>();
        _direct = new Calculator();
    }

    [GlobalCleanup]
    public async Task Cleanup() => await _app.DisposeAsync();

    [Benchmark(Baseline = true, Description = "Hand-written: int")]
    public async Task<int> HandWritten()
    {
        using var response = await _http.PostAsJsonAsync("/hand/add", new AddRequest(1, 2));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<int>();
    }

    [Benchmark(Description = "Generated: int")]
    public Task<int> Generated() => _proxy.AddAsync(1, 2);

    [Benchmark(Description = "Hand-written: record")]
    public async Task<Person?> HandWrittenRecord()
    {
        using var response = await _http.PostAsJsonAsync("/hand/find", new FindRequest("ada"));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Person?>();
    }

    [Benchmark(Description = "Generated: record")]
    public async Task<Person?> GeneratedRecord() => await _proxy.FindAsync("ada");

    [Benchmark(Description = "Generated: int + 2 filters")]
    public Task<int> GeneratedWithFilters() => _filtered.AddAsync(1, 2);

    [Benchmark(Description = "In-process (server render, no HTTP)")]
    public Task<int> InProcess() => _direct.AddAsync(1, 2);

    private sealed class PassThroughFilter : IRemoteCallFilter
    {
        public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            context.Request.Headers.TryAddWithoutValidation("X-Trace", "1");
            return next(context);
        }
    }
}
