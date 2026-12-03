using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TestClient;
using TestClient.Deep.Nested.Space;
using TestContracts;

namespace Blazor.AutoGen.Tests;

// ---- Server-side implementations: the only place the logic is written. ----

public class Calculator : ICalculator
{
    public Task<int> AddAsync(int a, int b, CancellationToken cancellationToken = default) => Task.FromResult(a + b);
    public ValueTask<Person?> FindAsync(string name) => new(name == "ada" ? new Person("Ada", 36) : null);
    public Task ResetAsync() => Task.CompletedTask;
    public ValueTask<int> CountAsync() => new(42);
    public Task<string> EchoAsync(string @class) => Task.FromResult(@class);
}

public class AccountService(AuthenticationStateProvider auth) : IAccountService
{
    public async Task<string> WhoAmIAsync() => (await auth.GetAuthenticationStateAsync()).User.Identity?.Name ?? "nobody";
    public Task<string> PingAsync() => Task.FromResult("pong");
    public Task<int> ServerOnlyAsync() => Task.FromResult(7);
}

public class SecureService(AuthenticationStateProvider auth) : ISecureService
{
    private async Task<string> Name() => (await auth.GetAuthenticationStateAsync()).User.Identity?.Name ?? "anonymous";
    public Task<string> PublicAsync() => Task.FromResult("public");
    public Task<string> WhoAmIAsync() => Name();
    public Task<string> AdminAsync() => Name();
    public Task<string> AdminOrEditorAsync() => Name();
    public Task<string> AdultAsync() => Name();
    public Task<string> BearerOnlyAsync() => Name();
    [Microsoft.AspNetCore.Authorization.Authorize(Roles = "auditor")] public Task<string> ProtectedByImplementationAsync() => Name();
}

public class PersonRepository : IPersonRepository
{
    public Task<Person?> GetAsync(int id) => Task.FromResult(id == 1 ? new Person("Ada", 36) : null);
    public Task<List<Person>> ListAsync() => Task.FromResult(new List<Person> { new("Ada", 36) });
    public Task<int> CountAsync() => Task.FromResult(1);
}

[Microsoft.AspNetCore.Authorization.Authorize]
public class LockedService : ILockedService
{
    public Task<string> SecretAsync() => Task.FromResult("secret");
    public Task<string> OpenAsync() => Task.FromResult("open");
}

public class AdvancedService : IAdvancedService
{
    public Task<Page<Order>> SearchAsync(string? text, Status? status, int[] ids, Dictionary<string, string> tags, int page = 1, CancellationToken cancellationToken = default)
    {
        var parent = new Order(Guid.Empty, DateTimeOffset.UnixEpoch, new DateOnly(2026, 1, 1), 1.5m, Status.Archived, new() { ["root"] = 1 }, null);
        var orders = ids.Select(id => new Order(new Guid(id, 0, 0, new byte[8]), DateTimeOffset.UnixEpoch.AddDays(id), new DateOnly(2026, 12, 31),
            id * 10.25m, status ?? Status.Active, new Dictionary<string, int>(tags.Select(t => KeyValuePair.Create(t.Key + text, page))), parent)).ToList();
        return Task.FromResult(new Page<Order>(orders, orders.Count));
    }

    public Task<Status> EchoStatusAsync(Status status) => Task.FromResult(status);
    public Task<byte[]> EchoBytesAsync(byte[] data) => Task.FromResult(data);
    public Task<string?> EchoNullAsync(string? value) => Task.FromResult(value);

    public Task<List<Person>> ManyParametersAsync(string a, int b, long c, double d, bool e, Guid f, DateTime g, TimeSpan h, char i, Person j) =>
        Task.FromResult(new List<Person> { new($"{a}|{b}|{c}|{d}|{e}|{f}|{g:O}|{h}|{i}", 0), j });

    public Task FailAsync(string message) => throw new InvalidOperationException(message);

    public async Task<int> WaitForeverAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return 0;
    }
}

public class JsonService : IJsonService
{
    public Task<SharedDto> EchoSharedAsync(SharedDto dto) => Task.FromResult(dto);
    public Task<Status> EchoStatusAsync(Status status) => Task.FromResult(status);
    public Task<Dictionary<string, decimal>> EchoNumbersAsync(Dictionary<string, decimal> values) => Task.FromResult(values);
    public Task<int> ReadNewtonsoftOnlyAsync(NewtonsoftOnlyDto dto) => Task.FromResult(dto.Number);
}

public class NestedService : Outer.INestedService
{
    public Task<string> HelloAsync(string name = "world") => Task.FromResult($"hello {name}");
}

public class DeepService : IDeepService
{
    public Task<int[]> RangeAsync(int start, int count) => Task.FromResult(Enumerable.Range(start, count).ToArray());
}

public class InventoryService : IInventoryService
{
    public Task<StockItem[]> GetStockAsync(string[] skus) => Task.FromResult(skus.Select((s, i) => new StockItem(s, i)).ToArray());
    public Task<StockItem[]> GetStockAsync(string warehouse, int minimum) => Task.FromResult(new[] { new StockItem(warehouse, minimum) });
}

public class CatalogService : ICatalogService
{
    public Task<string> FindAsync(string name) => Task.FromResult($"by name {name}");
    public Task<string> FindAsync(int id, int page) => Task.FromResult($"by id {id} page {page}");
    public Task<string> FindAsync() => Task.FromResult("all");
    public Task<string> LookupAsync(string key) => Task.FromResult($"lookup {key}");
    public Task<string> SearchAsync(string query) => Task.FromResult($"search {query}");
}

public class ReportService : IReportService
{
    public Task<int> DailyAsync(DateOnly day) => Task.FromResult(day.Day);
    public Task<int> RebuildAsync() => Task.FromResult(1);
}

// ---- Authentication handler for tests: X-User, X-Roles (comma separated) and X-Age headers. ----

public class HeaderAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Header";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-User", out var user)) return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new List<Claim> { new(ClaimTypes.Name, user.ToString()) };
        claims.AddRange(Request.Headers["X-Roles"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries).Select(r => new Claim(ClaimTypes.Role, r)));
        if (Request.Headers.TryGetValue("X-Age", out var age)) claims.Add(new Claim("age", age.ToString()));
        // X-Claims: "type=value,type=value"
        claims.AddRange(Request.Headers["X-Claims"].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.Split('=', 2)).Select(p => new Claim(p[0], p.Length > 1 ? p[1] : "")));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}

// ---- Host and client helpers. ----

public static class TestApp
{
    public static readonly SymmetricSecurityKey JwtKey = new(Encoding.UTF8.GetBytes("interactive-auto-codegen-test-signing-key"));

    /// <summary>Starts a TestServer app. AddRemoteServices + a Blazor server AuthenticationStateProvider are always registered.</summary>
    public static async Task<WebApplication> StartAsync(
        Action<WebApplicationBuilder>? configure = null,
        Func<WebApplication, RouteGroupBuilder>? map = null,
        Action<WebApplication>? pipeline = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        configure?.Invoke(builder);
        builder.Services.AddRemoteServices();
        builder.Services.AddScoped<AuthenticationStateProvider, ServerAuthenticationStateProvider>();

        var app = builder.Build();
        // Stands in for UseExceptionHandler: unhandled server errors become a 500, as in production.
        app.Use(async (context, next) =>
        {
            try { await next(); }
            catch (Exception) when (!context.Response.HasStarted) { context.Response.StatusCode = 500; }
        });
        pipeline?.Invoke(app);
        (map ?? (a => a.MapRemoteServices()))(app);
        await app.StartAsync();
        return app;
    }

    public static Task<WebApplication> StartWithHeaderAuthAsync(
        Action<Microsoft.AspNetCore.Authorization.AuthorizationOptions>? authorization = null,
        Func<WebApplication, RouteGroupBuilder>? map = null) =>
        StartAsync(b =>
        {
            b.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null);
            b.Services.AddAuthorization(o =>
            {
                o.AddPolicy("Adult", p => p.RequireAssertion(c => int.TryParse(c.User.FindFirst("age")?.Value, out var age) && age >= 18));
                authorization?.Invoke(o);
            });
        }, map);

    /// <summary>A client-side service provider, like the WebAssembly app's, talking to <paramref name="app"/>.</summary>
    public static T Client<T>(this WebApplication app, Action<HttpClient>? setup = null, Action<JsonSerializerOptions>? json = null, string? baseAddress = null)
        where T : notnull
    {
        var http = app.GetTestClient();
        if (baseAddress is not null) http.BaseAddress = new Uri(baseAddress);
        setup?.Invoke(http);
        return new ServiceCollection().AddTestClients(_ => http, json).BuildServiceProvider().GetRequiredService<T>();
    }

    /// <summary>
    /// A client-side service provider (like the WebAssembly app's) with your own registrations: filters,
    /// IHttpClientFactory clients, handlers. <paramref name="httpClient"/> defaults to the TestServer client.
    /// </summary>
    public static ServiceProvider ClientServices(this WebApplication app,
        Action<IServiceCollection>? configure = null,
        Func<IServiceProvider, HttpClient>? httpClient = null,
        Action<JsonSerializerOptions>? json = null)
    {
        var services = new ServiceCollection();
        configure?.Invoke(services);
        var testClient = httpClient is null ? app.GetTestClient() : null;
        return services.AddTestClients(httpClient ?? (_ => testClient!), json).BuildServiceProvider();
    }

    /// <summary>Cookie authentication plus GET /login?name=..&amp;role=.. that signs in.</summary>
    public static Task<WebApplication> StartWithCookiesAsync(Action<WebApplicationBuilder>? configure = null) => StartAsync(
        b =>
        {
            b.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
            b.Services.AddAuthorization();
            configure?.Invoke(b);
        },
        app =>
        {
            app.MapGet("/login", async (Microsoft.AspNetCore.Http.HttpContext context, string name, string? role) =>
            {
                var claims = new List<Claim> { new(ClaimTypes.Name, name) };
                if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
                await context.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(claims, Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)));
            });
            return app.MapRemoteServices();
        });

    public static Action<HttpClient> As(string user, string? roles = null, int? age = null) => http =>
    {
        http.DefaultRequestHeaders.Add("X-User", user);
        if (roles is not null) http.DefaultRequestHeaders.Add("X-Roles", roles);
        if (age is not null) http.DefaultRequestHeaders.Add("X-Age", age.ToString());
    };

    public static string Token(string name, string? role = null)
    {
        var claims = new Dictionary<string, object> { ["name"] = name };
        if (role is not null) claims["role"] = role;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Claims = claims,
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(JwtKey, SecurityAlgorithms.HmacSha256),
        });
    }

    public static Action<HttpClient> Bearer(string token) =>
        http => http.DefaultRequestHeaders.Authorization = new("Bearer", token);

    public static async Task<int> StatusOf(Func<Task> call)
    {
        try { await call(); return 200; }
        catch (HttpRequestException e) { return (int?)e.StatusCode ?? -1; }
    }
}
