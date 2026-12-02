using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TestClient;
using TestClient.Deep.Nested.Space;
using TestContracts;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

public sealed class RoundTripTests : IAsyncLifetime
{
    private WebApplication _app = null!;

    public async Task InitializeAsync() => _app = await StartWithHeaderAuthAsync();

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task Basic_calls_round_trip_through_the_generated_proxy()
    {
        var calculator = _app.Client<ICalculator>();

        Assert.Equal(5, await calculator.AddAsync(2, 3));
        Assert.Equal(new Person("Ada", 36), await calculator.FindAsync("ada"));
        Assert.Null(await calculator.FindAsync("bob"));
        await calculator.ResetAsync();
        Assert.Equal(42, await calculator.CountAsync());
        Assert.Equal("hi", await calculator.EchoAsync("hi"));
    }

    [Fact]
    public void Server_resolves_the_real_implementations_in_process()
    {
        // A guard wraps each one for [Authorize] on in-process calls (AuthorizeInProcessCalls); its Inner is the class.
        using var scope = _app.Services.CreateScope();
        static object Unwrap(object service) => service.GetType().GetField("Inner")?.GetValue(service) ?? service;
        Assert.IsType<Calculator>(Unwrap(scope.ServiceProvider.GetRequiredService<ICalculator>()));
        Assert.IsType<AccountService>(Unwrap(scope.ServiceProvider.GetRequiredService<IAccountService>()));
        Assert.IsType<InventoryService>(Unwrap(scope.ServiceProvider.GetRequiredService<IInventoryService>()));
        Assert.IsType<NestedService>(Unwrap(scope.ServiceProvider.GetRequiredService<Outer.INestedService>()));
    }

    [Fact]
    public async Task Per_method_opt_in_keeps_other_methods_on_the_server()
    {
        Assert.Equal("pong", await _app.Client<IAccountService>().PingAsync());
        Assert.Equal("ada", await _app.Client<IAccountService>(As("ada")).WhoAmIAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => _app.Client<IAccountService>().ServerOnlyAsync());

        // No endpoint exists for the server-only method.
        var raw = await _app.GetTestClient().PostAsync("/_remote/TestClient.IAccountService/ServerOnlyAsync", Json("{}"));
        Assert.Equal(HttpStatusCode.NotFound, raw.StatusCode);
    }

    [Fact]
    public async Task Interfaces_from_a_shared_contracts_library_nested_types_and_deep_namespaces()
    {
        Assert.Equal(new[] { new StockItem("a", 0), new StockItem("b", 1) }, await _app.Client<IInventoryService>().GetStockAsync(["a", "b"]));
        Assert.Equal("hello world", await _app.Client<Outer.INestedService>().HelloAsync());
        Assert.Equal("hello ada", await _app.Client<Outer.INestedService>().HelloAsync("ada"));
        Assert.Equal(new[] { 3, 4, 5 }, await _app.Client<IDeepService>().RangeAsync(3, 3));
    }

    [Fact]
    public async Task Complex_payloads_survive_the_wire()
    {
        var service = _app.Client<IAdvancedService>();

        var page = await service.SearchAsync("x", Status.Archived, [1, 2], new() { ["k"] = "v" }, page: 7);
        Assert.Equal(2, page.Total);
        Assert.Equal(20.50m, page.Items[1].Total);
        Assert.Equal(Status.Archived, page.Items[0].Status);
        Assert.Equal(7, page.Items[0].Lines["kx"]);
        Assert.Equal(new DateOnly(2026, 12, 31), page.Items[0].Due);
        Assert.Equal(DateTimeOffset.UnixEpoch.AddDays(2), page.Items[1].Created);
        Assert.Equal(Status.Archived, page.Items[0].Parent!.Status);

        Assert.Equal(Status.Archived, await service.EchoStatusAsync(Status.Archived));
        Assert.Equal(new byte[] { 0, 1, 255 }, await service.EchoBytesAsync([0, 1, 255]));
        Assert.Null(await service.EchoNullAsync(null));
        Assert.Equal("", await service.EchoNullAsync(""));

        var guid = Guid.NewGuid();
        var when = new DateTime(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc);
        var many = await service.ManyParametersAsync("a", 1, long.MaxValue, 1.5, true, guid, when, TimeSpan.FromMinutes(90), 'z', new Person("P", 9));
        Assert.Equal($"a|1|{long.MaxValue}|1.5|True|{guid}|{when:O}|01:30:00|z", many[0].Name);
        Assert.Equal(new Person("P", 9), many[1]);
    }

    [Fact]
    public async Task Server_exceptions_surface_as_HttpRequestException_500()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => _app.Client<IAdvancedService>().FailAsync("boom"));
        Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
    }

    [Fact]
    public async Task Problem_details_from_your_exception_handler_reach_the_caller()
    {
        await using var app = await StartAsync(
            b => b.Services.AddProblemDetails().AddExceptionHandler<ConflictHandler>(),
            pipeline: a => a.UseExceptionHandler());

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => app.Client<IAdvancedService>().FailAsync("name already taken"));
        Assert.Equal(HttpStatusCode.Conflict, error.StatusCode);
        Assert.Equal("Remote call TestClient.IAdvancedService.FailAsync failed: 409 Conflict. name already taken", error.Message);
    }

    [Fact]
    public async Task Errors_the_endpoint_detects_say_what_was_wrong()
    {
        var http = _app.GetTestClient();
        var response = await http.PostAsync("/_remote/TestClient.IAdvancedService/EchoNullAsync", Json("""{"renamed":"x"}"""));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("renamed", await response.Content.ReadAsStringAsync());
    }

    private sealed class ConflictHandler(Microsoft.AspNetCore.Http.IProblemDetailsService problems) : Microsoft.AspNetCore.Diagnostics.IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
        {
            if (exception is not InvalidOperationException) return false;
            context.Response.StatusCode = 409;
            return await problems.TryWriteAsync(new() { HttpContext = context, ProblemDetails = { Status = 409, Detail = exception.Message } });
        }
    }

    [Fact]
    public async Task Cancelling_on_the_client_cancels_the_call()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _app.Client<IAdvancedService>().WaitForeverAsync(cts.Token));
    }

    [Fact]
    public async Task Endpoint_rejects_bad_input()
    {
        var http = _app.GetTestClient();
        const string route = "/_remote/TestClient.ICalculator/AddAsync";

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await http.PostAsync(route, new StringContent("2,3", Encoding.UTF8, "text/plain"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync(route, Json("{"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync(route, Json("null"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync(route, Json("{\"a\":\"not a number\"}"))).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await http.GetAsync(route)).StatusCode);
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");
}

public class HostingVariationTests
{
    [Fact]
    public async Task Your_own_registration_wins_over_AddRemoteServices()
    {
        await using var app = await StartAsync(b => b.Services.AddScoped<ICalculator, FixedCalculator>());
        Assert.Equal(-1, await app.Client<ICalculator>().AddAsync(2, 3));
    }

    [Fact]
    public async Task Works_under_a_path_base()
    {
        await using var app = await StartAsync(pipeline: a =>
        {
            a.UsePathBase("/app");
            a.UseRouting();
        });
        Assert.Equal(5, await app.Client<ICalculator>(baseAddress: "http://localhost/app/").AddAsync(2, 3));
    }

    [Fact]
    public async Task MapRemoteServices_can_be_called_without_AddRemoteServices_when_you_register_services_yourself()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddScoped<ICalculator, Calculator>();
        await using var app = builder.Build();
        app.MapRemoteServices();
        await app.StartAsync();

        Assert.Equal(5, await app.Client<ICalculator>().AddAsync(2, 3));
    }

    [Fact]
    public async Task MapRemoteServices_warns_at_startup_about_interfaces_nobody_registered()
    {
        var logs = new ListLogger();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(logs);
        builder.Services.AddScoped<ICalculator, Calculator>();
        await using var app = builder.Build();
        app.MapRemoteServices();

        Assert.Contains(logs.Messages, m => m.Contains("TestClient.IAccountService is not registered"));
        Assert.DoesNotContain(logs.Messages, m => m.Contains("TestClient.ICalculator is not registered"));
    }

    // Without AddRemoteServices() the registered class is unknown, so [Authorize] on a class registered by hand could be
    // missed and its endpoints left open. That must not happen silently.
    [Fact]
    public async Task MapRemoteServices_warns_when_AddRemoteServices_was_not_called()
    {
        var logs = new ListLogger();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(logs);
        builder.Services.AddScoped<ILockedService, LockedService>();
        await using var app = builder.Build();
        app.MapRemoteServices();

        Assert.Single(logs.Messages, m => m.Contains("AddRemoteServices() was not called")); // once for the app, not per interface
    }

    [Fact]
    public async Task MapRemoteServices_does_not_warn_about_attributes_when_AddRemoteServices_was_called()
    {
        var logs = new ListLogger();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(logs);
        builder.Services.AddRemoteServices();
        await using var app = builder.Build();
        app.MapRemoteServices();

        Assert.DoesNotContain(logs.Messages, m => m.Contains("AddRemoteServices() was not called"));
    }

    private sealed class ListLogger : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ILogger
    {
        public List<string> Messages { get; } = [];
        public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Messages) Messages.Add(formatter(state, exception));
        }
        public void Dispose() { }
    }

    private sealed class FixedCalculator : Calculator, ICalculator
    {
        Task<int> ICalculator.AddAsync(int a, int b, CancellationToken cancellationToken) => Task.FromResult(-1);
    }
}
