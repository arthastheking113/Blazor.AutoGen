using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

// ---- Reusable client-side building blocks ----

public sealed class LambdaFilter(Func<RemoteCallContext, RemoteCallDelegate, Task<object?>> invoke) : IRemoteCallFilter
{
    public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next) => invoke(context, next);
}

public sealed class HeaderHandler(string name, string value) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.TryAddWithoutValidation(name, value);
        return base.SendAsync(request, cancellationToken);
    }
}

public sealed class CountingHandler : DelegatingHandler
{
    public int Count;
    public readonly List<HttpRequestMessage> Seen = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Count);
        lock (Seen) Seen.Add(request);
        return base.SendAsync(request, cancellationToken);
    }
}

/// <summary>Fails the first <paramref name="failures"/> requests with 503.</summary>
public sealed class FlakyHandler(int failures) : DelegatingHandler
{
    private int _left = failures;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Interlocked.Decrement(ref _left) >= 0
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))
            : base.SendAsync(request, cancellationToken);
}

/// <summary>What HttpClientHandler does with UseCookies: stores Set-Cookie and sends Cookie.</summary>
public sealed class CookieHandler(CookieContainer cookies) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var header = cookies.GetCookieHeader(request.RequestUri!);
        if (header.Length > 0) request.Headers.Add("Cookie", header);
        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var values))
            foreach (var value in values) cookies.SetCookies(request.RequestUri!, value);
        return response;
    }
}

/// <summary>
/// The usual token-refresh handler: attach the current token; on 401 refresh once (even under concurrency)
/// and resend the same request.
/// </summary>
public sealed class RefreshingTokenHandler(Func<Task<string>> refresh, string initialToken) : DelegatingHandler
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private volatile string _token = initialToken;
    public int Refreshes;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var used = _token;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", used);
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized) return response;

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_token == used) { _token = await refresh(); Interlocked.Increment(ref Refreshes); }
        }
        finally { _lock.Release(); }

        response.Dispose();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        return await base.SendAsync(request, cancellationToken); // the generated JSON body can be sent again
    }
}

internal static class Clients
{
    public static HttpClient Over(WebApplication app, params DelegatingHandler[] handlers)
    {
        HttpMessageHandler inner = app.GetTestServer().CreateHandler();
        for (var i = handlers.Length - 1; i >= 0; i--) { handlers[i].InnerHandler = inner; inner = handlers[i]; }
        return new HttpClient(inner) { BaseAddress = new Uri("http://localhost/") };
    }
}

// ---- HttpClient configuration ----

public class HttpClientConfigurationTests
{
    [Fact]
    public async Task Named_IHttpClientFactory_client_with_its_own_handlers_and_base_address()
    {
        await using var app = await StartWithHeaderAuthAsync(map: a => a.MapGroup("/api/v2").MapRemoteServices());
        var counter = new CountingHandler();

        using var services = app.ClientServices(
            s => s.AddHttpClient("remote", c => c.BaseAddress = new Uri("http://localhost/api/v2/"))
                .AddHttpMessageHandler(() => new HeaderHandler("X-User", "from-factory"))
                .AddHttpMessageHandler(() => counter)
                .ConfigurePrimaryHttpMessageHandler(() => app.GetTestServer().CreateHandler()),
            httpClient: sp => sp.GetRequiredService<IHttpClientFactory>().CreateClient("remote"));

        Assert.Equal("from-factory", await services.GetRequiredService<ISecureService>().WhoAmIAsync());
        Assert.Equal(1, counter.Count);
        Assert.Equal("http://localhost/api/v2/_remote/TestClient.ISecureService/WhoAmIAsync", counter.Seen[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task Default_headers_and_timeout_of_your_HttpClient_apply()
    {
        await using var app = await StartWithHeaderAuthAsync();
        // A client each: under the short timeout, a call that must succeed could be canceled on a slow machine.
        HttpClient Http(TimeSpan? timeout = null)
        {
            var http = Clients.Over(app);
            http.DefaultRequestHeaders.Add("X-User", "from-defaults");
            if (timeout is { } t) http.Timeout = t;
            return http;
        }
        using var services = app.ClientServices(httpClient: _ => Http());
        Assert.Equal("from-defaults", await services.GetRequiredService<ISecureService>().WhoAmIAsync());

        using var impatient = app.ClientServices(httpClient: _ => Http(TimeSpan.FromMilliseconds(300)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => impatient.GetRequiredService<IAdvancedService>().WaitForeverAsync(default));
    }

    [Fact]
    public async Task Reuse_an_HttpClient_you_already_registered()
    {
        await using var app = await StartAsync();
        using var services = app.ClientServices(s => s.AddScoped(_ => Clients.Over(app, new HeaderHandler("X-Ignored", "1"))),
            httpClient: sp => sp.GetRequiredService<HttpClient>());

        Assert.Equal(3, await services.GetRequiredService<ICalculator>().AddAsync(1, 2));
    }
}

// ---- Interception: IRemoteCallFilter ----

public class RemoteCallFilterTests
{
    private static async Task<(WebApplication App, ServiceProvider Client, CountingHandler Counter)> StartAsync(params IRemoteCallFilter[] filters)
    {
        var app = await StartWithHeaderAuthAsync();
        var counter = new CountingHandler();
        var client = app.ClientServices(s => { foreach (var f in filters) s.AddSingleton(f); }, httpClient: _ => Clients.Over(app, counter));
        return (app, client, counter);
    }

    [Fact]
    public async Task A_filter_that_throws_before_awaiting_fails_the_returned_task_not_the_call()
    {
        var (app, client, _) = await StartAsync(new LambdaFilter((_, _) => throw new InvalidOperationException("no")));
        await using var _app = app;
        var calculator = client.GetRequiredService<ICalculator>();
        var reset = calculator.ResetAsync(); // Task without a result: doesn't throw here
        Assert.Equal("no", (await Assert.ThrowsAsync<InvalidOperationException>(() => reset)).Message);
    }

    [Fact]
    public async Task A_filter_result_that_doesnt_fit_the_method_names_it()
    {
        var (app, client, _) = await StartAsync(new LambdaFilter((_, _) => Task.FromResult<object?>(null)));
        await using var _app = app;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetRequiredService<ICalculator>().AddAsync(1, 2));
        Assert.Contains("TestClient.ICalculator.AddAsync", error.Message);
        Assert.Null(await client.GetRequiredService<ICalculator>().FindAsync("x")); // null is fine where the result can be null
    }

    [Fact]
    public async Task Filter_sees_the_call_and_can_change_arguments_before_sending()
    {
        RemoteCallContext? seen = null;
        var (app, client, _) = await StartAsync(new LambdaFilter((context, next) =>
        {
            seen = context;
            context["a"] = (int)context["a"]! * 10; // by name
            context.Arguments[1] = 1;                // or by position
            return next(context);
        }));
        await using var _app = app;

        Assert.Equal(21, await client.GetRequiredService<ICalculator>().AddAsync(2, 3));
        Assert.Equal("TestClient.ICalculator", seen!.InterfaceName);
        Assert.Equal("AddAsync", seen.MethodName);
        Assert.Equal(["a", "b"], seen.ParameterNames); // CancellationToken is not a sent parameter
        Assert.Equal(typeof(int), seen.ResultType);
        Assert.Throws<ArgumentException>(() => seen["missing"]);
    }

    [Fact]
    public async Task Filter_can_mutate_an_object_argument()
    {
        var (app, client, _) = await StartAsync(new LambdaFilter((context, next) =>
        {
            ((Dictionary<string, string>)context["tags"]!)["added-by-filter"] = "x";
            return next(context);
        }));
        await using var _app = app;

        var page = await client.GetRequiredService<IAdvancedService>().SearchAsync("", null, [1], new() { ["original"] = "y" });
        Assert.Contains("added-by-filter", page.Items[0].Lines.Keys);
        Assert.Contains("original", page.Items[0].Lines.Keys);
    }

    [Fact]
    public async Task Filter_can_set_headers_and_request_options()
    {
        var key = new HttpRequestOptionsKey<string>("fetch-credentials"); // e.g. what SetBrowserRequestCredentials sets
        var (app, client, counter) = await StartAsync(new LambdaFilter((context, next) =>
        {
            context.Request.Headers.Add("X-User", "from-filter");
            context.Request.Options.Set(key, "include");
            return next(context);
        }));
        await using var _app = app;

        Assert.Equal("from-filter", await client.GetRequiredService<ISecureService>().WhoAmIAsync());
        Assert.True(counter.Seen[0].Options.TryGetValue(key, out var value) && value == "include");
    }

    [Fact]
    public async Task Filters_run_in_registration_order_around_the_call()
    {
        var log = new List<string>();
        IRemoteCallFilter Named(string name) => new LambdaFilter(async (c, next) =>
        {
            log.Add(name + ">");
            var result = await next(c);
            log.Add("<" + name);
            return result;
        });
        var (app, client, _) = await StartAsync(Named("A"), Named("B"));
        await using var _app = app;

        await client.GetRequiredService<ICalculator>().ResetAsync();
        Assert.Equal(["A>", "B>", "<B", "<A"], log);
    }

    [Fact]
    public async Task Filter_can_replace_the_result_or_skip_the_server_entirely()
    {
        var (app, client, counter) = await StartAsync(new LambdaFilter(async (c, next) =>
            c.MethodName == "CountAsync" ? 1000 : (int)(await next(c))! + 1));
        await using var _app = app;

        var calculator = client.GetRequiredService<ICalculator>();
        Assert.Equal(6, await calculator.AddAsync(2, 3));
        Assert.Equal(1000, await calculator.CountAsync());
        Assert.Equal(1, counter.Count); // CountAsync never reached the server
    }

    [Fact]
    public async Task Filter_can_catch_failures_and_retry()
    {
        await using var app = await TestApp.StartAsync();
        var attempts = 0;
        using var client = app.ClientServices(
            s => s.AddSingleton<IRemoteCallFilter>(new LambdaFilter(async (c, next) =>
            {
                for (var attempt = 1; ; attempt++)
                {
                    Interlocked.Increment(ref attempts);
                    try { return await next(c); }
                    catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < 3) { }
                }
            })),
            httpClient: _ => Clients.Over(app, new FlakyHandler(2)));

        Assert.Equal(5, await client.GetRequiredService<ICalculator>().AddAsync(2, 3));
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task Filter_can_replace_the_cancellation_token()
    {
        var (app, client, _) = await StartAsync(new LambdaFilter((c, next) =>
        {
            c.CancellationToken = new CancellationTokenSource(TimeSpan.FromMilliseconds(200)).Token;
            return next(c);
        }));
        await using var _app = app;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetRequiredService<IAdvancedService>().WaitForeverAsync(default));
    }

    [Fact]
    public async Task Scoped_filters_can_use_scoped_services()
    {
        await using var app = await StartWithHeaderAuthAsync();
        using var client = app.ClientServices(s =>
        {
            s.AddScoped<CurrentUser>();
            s.AddScoped<IRemoteCallFilter, UserHeaderFilter>();
        });

        using var scope = client.CreateScope();
        scope.ServiceProvider.GetRequiredService<CurrentUser>().Name = "scoped-ada";
        Assert.Equal("scoped-ada", await scope.ServiceProvider.GetRequiredService<ISecureService>().WhoAmIAsync());
    }

    private sealed class CurrentUser { public string? Name { get; set; } }

    private sealed class UserHeaderFilter(CurrentUser user) : IRemoteCallFilter
    {
        public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            if (user.Name is not null) context.Request.Headers.Add("X-User", user.Name);
            return next(context);
        }
    }
}

// ---- Cookies and token refresh ----

public class CookieAndTokenTests
{
    [Fact]
    public async Task Cookies_set_by_the_server_are_sent_on_later_remote_calls()
    {
        await using var app = await StartWithCookiesAsync();
        var http = Clients.Over(app, new CookieHandler(new CookieContainer()));

        Assert.Equal(401, await StatusOf(() => app.ClientServices(httpClient: _ => http).GetRequiredService<ISecureService>().WhoAmIAsync()));
        (await http.GetAsync("/login?name=ada")).EnsureSuccessStatusCode();
        using var services = app.ClientServices(httpClient: _ => http);
        Assert.Equal("ada", await services.GetRequiredService<ISecureService>().WhoAmIAsync());
    }

    private static Task<WebApplication> StartJwtAsync() => StartAsync(b =>
    {
        b.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new()
                {
                    ValidateIssuer = false, ValidateAudience = false, IssuerSigningKey = JwtKey, NameClaimType = "name",
                };
            });
        b.Services.AddAuthorization();
    });

    [Fact]
    public async Task Handler_refreshes_an_expired_token_and_resends_the_call()
    {
        await using var app = await StartJwtAsync();
        var handler = new RefreshingTokenHandler(() => Task.FromResult(Token("ada")), initialToken: "expired");
        using var services = app.ClientServices(httpClient: _ => Clients.Over(app, handler));

        Assert.Equal("ada", await services.GetRequiredService<ISecureService>().WhoAmIAsync());
        Assert.Equal(1, handler.Refreshes);
    }

    [Fact]
    public async Task Concurrent_calls_with_an_expired_token_refresh_once_and_all_succeed()
    {
        await using var app = await StartJwtAsync();
        var handler = new RefreshingTokenHandler(async () => { await Task.Delay(50); return Token("ada"); }, initialToken: "expired");
        using var services = app.ClientServices(httpClient: _ => Clients.Over(app, handler));
        var secure = services.GetRequiredService<ISecureService>();

        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() => secure.WhoAmIAsync())));
        Assert.All(results, r => Assert.Equal("ada", r));
        Assert.Equal(1, handler.Refreshes);
    }

    [Fact]
    public async Task Filter_refreshes_the_token_and_retries_the_call()
    {
        await using var app = await StartJwtAsync();
        var token = "expired";
        using var services = app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new LambdaFilter(async (c, next) =>
        {
            c.Request.Headers.Authorization = new("Bearer", token);
            try { return await next(c); }
            catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.Unauthorized)
            {
                token = Token("ada");
                c.Request.Headers.Authorization = new("Bearer", token);
                return await next(c);
            }
        })));

        Assert.Equal("ada", await services.GetRequiredService<ISecureService>().WhoAmIAsync());
    }
}
