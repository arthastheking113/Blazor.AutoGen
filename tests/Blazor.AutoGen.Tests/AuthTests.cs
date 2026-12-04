using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

public class NoAuthenticationTests
{
    [Fact]
    public async Task Unprotected_methods_work_in_an_app_without_any_auth_setup()
    {
        // No AddAuthentication, no AddAuthorization, no UseAuthorization.
        await using var app = await StartAsync();

        Assert.Equal(5, await app.Client<ICalculator>().AddAsync(2, 3));
        Assert.Equal("public", await app.Client<ISecureService>().PublicAsync());
    }

    [Fact]
    public async Task Authorize_without_authorization_middleware_fails_loudly_instead_of_running_unprotected()
    {
        await using var app = await StartAsync();
        // ASP.NET Core refuses to run an endpoint that has [Authorize] metadata when no authorization middleware exists.
        Assert.Equal(500, await StatusOf(() => app.Client<ISecureService>().WhoAmIAsync()));
    }
}

public class HeaderSchemeAuthorizationTests
{
    [Fact]
    public async Task Authorize_requires_a_signed_in_user()
    {
        await using var app = await StartWithHeaderAuthAsync();

        Assert.Equal(401, await StatusOf(() => app.Client<ISecureService>().WhoAmIAsync()));
        Assert.Equal("ada", await app.Client<ISecureService>(As("ada")).WhoAmIAsync());
        Assert.Equal("public", await app.Client<ISecureService>().PublicAsync());
    }

    [Fact]
    public async Task Roles_are_enforced()
    {
        await using var app = await StartWithHeaderAuthAsync();

        Assert.Equal(403, await StatusOf(() => app.Client<ISecureService>(As("bob", "user")).AdminAsync()));
        Assert.Equal("ada", await app.Client<ISecureService>(As("ada", "admin")).AdminAsync());
        Assert.Equal("eve", await app.Client<ISecureService>(As("eve", "editor")).AdminOrEditorAsync());
        Assert.Equal(403, await StatusOf(() => app.Client<ISecureService>(As("bob", "user")).AdminOrEditorAsync()));
    }

    [Fact]
    public async Task Policies_are_enforced()
    {
        await using var app = await StartWithHeaderAuthAsync();

        Assert.Equal(403, await StatusOf(() => app.Client<ISecureService>(As("kid", age: 12)).AdultAsync()));
        Assert.Equal("ada", await app.Client<ISecureService>(As("ada", age: 36)).AdultAsync());
    }

    [Fact]
    public async Task Authorize_on_the_implementation_method_is_enforced()
    {
        await using var app = await StartWithHeaderAuthAsync();

        Assert.Equal(401, await StatusOf(() => app.Client<ISecureService>().ProtectedByImplementationAsync()));
        Assert.Equal(403, await StatusOf(() => app.Client<ISecureService>(As("bob", "user")).ProtectedByImplementationAsync()));
        Assert.Equal("ada", await app.Client<ISecureService>(As("ada", "auditor")).ProtectedByImplementationAsync());
    }

    [Fact]
    public async Task Authorize_on_the_implementation_class_with_AllowAnonymous_on_an_interface_method()
    {
        await using var app = await StartWithHeaderAuthAsync();

        Assert.Equal(401, await StatusOf(() => app.Client<ILockedService>().SecretAsync()));
        Assert.Equal("secret", await app.Client<ILockedService>(As("ada")).SecretAsync());
        Assert.Equal("open", await app.Client<ILockedService>().OpenAsync());
    }

    [Fact]
    public async Task Fallback_policy_protects_methods_without_attributes()
    {
        await using var app = await StartWithHeaderAuthAsync(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        Assert.Equal(401, await StatusOf(() => app.Client<ICalculator>().AddAsync(1, 1)));
        Assert.Equal(2, await app.Client<ICalculator>(As("ada")).AddAsync(1, 1));
        Assert.Equal("open", await app.Client<ILockedService>().OpenAsync()); // [AllowAnonymous] still wins
    }

    [Fact]
    public async Task RequireAuthorization_on_the_returned_group_protects_everything()
    {
        await using var app = await StartWithHeaderAuthAsync(map: a => a.MapRemoteServices().RequireAuthorization());

        Assert.Equal(401, await StatusOf(() => app.Client<ICalculator>().AddAsync(1, 1)));
        Assert.Equal(2, await app.Client<ICalculator>(As("ada")).AddAsync(1, 1));
    }

    [Fact]
    public async Task Authorize_on_an_implementation_registered_by_hand_is_enforced()
    {
        // The generator can't see HiddenCalculator (private, like a class in another project), so only the
        // registration says which class runs. Its [Authorize] must still protect the endpoints.
        await using var app = await StartAsync(b =>
        {
            b.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null);
            b.Services.AddAuthorization();
            b.Services.AddScoped<ICalculator, HiddenCalculator>();
        });

        Assert.Equal(401, await StatusOf(() => app.Client<ICalculator>().AddAsync(1, 1)));
        Assert.Equal(2, await app.Client<ICalculator>(As("ada")).AddAsync(1, 1));
    }

    [Fact]
    public async Task Authorize_on_the_discovered_class_does_not_apply_when_another_class_is_registered()
    {
        // LockedService has [Authorize] on the class; the app replaces it with one that doesn't.
        await using var app = await StartAsync(b =>
        {
            b.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null);
            b.Services.AddAuthorization();
            b.Services.AddScoped<ILockedService, PublicLockedService>();
        });

        Assert.Equal("public secret", await app.Client<ILockedService>().SecretAsync());
    }

    [Authorize]
    private sealed class HiddenCalculator : Calculator;

    private sealed class PublicLockedService : ILockedService
    {
        public Task<string> SecretAsync() => Task.FromResult("public secret");
        public Task<string> OpenAsync() => Task.FromResult("open");
    }

    [Fact]
    public async Task Group_policy_and_method_roles_combine()
    {
        await using var app = await StartWithHeaderAuthAsync(map: a => a.MapRemoteServices().RequireAuthorization("Adult"));

        Assert.Equal(403, await StatusOf(() => app.Client<ISecureService>(As("kid", "admin", 12)).AdminAsync()));
        Assert.Equal(403, await StatusOf(() => app.Client<ISecureService>(As("bob", "user", 40)).AdminAsync()));
        Assert.Equal("ada", await app.Client<ISecureService>(As("ada", "admin", 36)).AdminAsync());
    }
}

public class CookieAuthenticationTests
{
    private static Task<WebApplication> StartAsync() => StartWithCookiesAsync();

    private static async Task<Action<HttpClient>> SignIn(WebApplication app, string name, string? role = null)
    {
        var response = await app.GetTestClient().GetAsync($"/login?name={name}&role={role}");
        var cookie = response.Headers.GetValues("Set-Cookie").First().Split(';')[0];
        return http => http.DefaultRequestHeaders.Add("Cookie", cookie);
    }

    [Fact]
    public async Task Signed_out_call_gets_401_not_a_302_to_the_login_page()
    {
        await using var app = await StartAsync();

        var raw = await app.GetTestClient().PostAsync("/_remote/TestClient.ISecureService/WhoAmIAsync", JsonContent());
        Assert.Equal(HttpStatusCode.Unauthorized, raw.StatusCode);
    }

    [Fact]
    public async Task Signed_in_cookie_reaches_the_service()
    {
        await using var app = await StartAsync();

        Assert.Equal("ada", await app.Client<ISecureService>(await SignIn(app, "ada")).WhoAmIAsync());
        Assert.Equal("ada", await app.Client<IAccountService>(await SignIn(app, "ada")).WhoAmIAsync());
    }

    [Fact]
    public async Task Wrong_role_gets_403_not_a_302_to_access_denied()
    {
        await using var app = await StartAsync();

        var raw = await app.GetTestClient().SendAsync(new HttpRequestMessage(HttpMethod.Post, "/_remote/TestClient.ISecureService/AdminAsync")
        {
            Content = JsonContent(),
            Headers = { { "Cookie", (await app.GetTestClient().GetAsync("/login?name=bob&role=user")).Headers.GetValues("Set-Cookie").First().Split(';')[0] } },
        });
        Assert.Equal(HttpStatusCode.Forbidden, raw.StatusCode);
        Assert.Equal("ada", await app.Client<ISecureService>(await SignIn(app, "ada", "admin")).AdminAsync());
    }

    [Fact]
    public async Task An_events_type_from_DI_still_runs_and_remote_calls_still_get_401()
    {
        await using var app = await StartWithCookiesAsync(b =>
        {
            b.Services.AddSingleton<CountingEvents>();
            b.Services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, o => o.EventsType = typeof(CountingEvents));
        });

        var raw = await app.GetTestClient().PostAsync("/_remote/TestClient.ISecureService/WhoAmIAsync", JsonContent());
        Assert.Equal(HttpStatusCode.Unauthorized, raw.StatusCode);
        Assert.Equal("ada", await app.Client<ISecureService>(await SignIn(app, "ada")).WhoAmIAsync());
        Assert.Equal(1, app.Services.GetRequiredService<CountingEvents>().SignIns);
    }

    [Fact]
    public async Task A_cookie_event_set_after_AddRemoteServices_still_runs()
    {
        var signIns = 0;
        await using var app = await StartWithCookiesAsync(b =>
        {
            b.Services.AddRemoteServices();
            b.Services.PostConfigure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, o => o.Events.OnSigningIn = _ =>
            {
                Interlocked.Increment(ref signIns);
                return Task.CompletedTask;
            });
        });

        var raw = await app.GetTestClient().PostAsync("/_remote/TestClient.ISecureService/WhoAmIAsync", JsonContent());
        Assert.Equal(HttpStatusCode.Unauthorized, raw.StatusCode);
        Assert.Equal("ada", await app.Client<ISecureService>(await SignIn(app, "ada")).WhoAmIAsync());
        Assert.Equal(1, signIns);
    }

    [Fact]
    public async Task A_later_cookie_event_that_calls_the_one_it_replaced_reaches_the_apps()
    {
        var app_ = 0;
        var later = 0;
        await using var app = await StartWithCookiesAsync(b =>
        {
            b.Services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, o => o.Events.OnSigningIn = _ =>
            {
                Interlocked.Increment(ref app_);
                return Task.CompletedTask;
            });
            b.Services.AddRemoteServices();
            b.Services.PostConfigure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, o =>
            {
                var previous = o.Events.OnSigningIn;
                o.Events.OnSigningIn = c =>
                {
                    Interlocked.Increment(ref later);
                    return previous(c);
                };
            });
        });

        Assert.Equal("ada", await app.Client<ISecureService>(await SignIn(app, "ada")).WhoAmIAsync());
        Assert.Equal((1, 1), (app_, later));
    }

    private sealed class CountingEvents : CookieAuthenticationEvents
    {
        public int SignIns;
        public override Task SigningIn(CookieSigningInContext context)
        {
            Interlocked.Increment(ref SignIns);
            return base.SigningIn(context);
        }
    }

    private static StringContent JsonContent() => new("{}", System.Text.Encoding.UTF8, "application/json");
}

public class JwtBearerTests
{
    private static void AddJwt(AuthenticationBuilder auth) => auth.AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new()
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            IssuerSigningKey = JwtKey,
            NameClaimType = "name",
            RoleClaimType = "role",
        };
    });

    [Fact]
    public async Task Bearer_tokens_authenticate_and_carry_roles()
    {
        await using var app = await StartAsync(b =>
        {
            AddJwt(b.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme));
            b.Services.AddAuthorization();
        });

        Assert.Equal(401, await StatusOf(() => app.Client<ISecureService>().WhoAmIAsync()));
        Assert.Equal(401, await StatusOf(() => app.Client<ISecureService>(Bearer("not-a-token")).WhoAmIAsync()));
        Assert.Equal("ada", await app.Client<ISecureService>(Bearer(Token("ada"))).WhoAmIAsync());
        Assert.Equal(403, await StatusOf(() => app.Client<ISecureService>(Bearer(Token("bob", "user"))).AdminAsync()));
        Assert.Equal("ada", await app.Client<ISecureService>(Bearer(Token("ada", "admin"))).AdminAsync());
    }

    [Fact]
    public async Task Multiple_schemes_cookie_by_default_and_bearer_where_asked()
    {
        await using var app = await StartAsync(b =>
        {
            AddJwt(b.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie());
            b.Services.AddAuthorization();
        });

        // [Authorize(AuthenticationSchemes = "Bearer")] uses the bearer scheme even though cookies are the default.
        Assert.Equal("ada", await app.Client<ISecureService>(Bearer(Token("ada"))).BearerOnlyAsync());
        Assert.Equal(401, await StatusOf(() => app.Client<ISecureService>().BearerOnlyAsync()));
        // Plain [Authorize] uses the default (cookie) scheme, so a bearer token alone is not enough there.
        Assert.Equal(401, await StatusOf(() => app.Client<ISecureService>(Bearer(Token("ada"))).WhoAmIAsync()));
    }

    [Fact]
    public async Task Policy_with_both_schemes_accepts_either()
    {
        await using var app = await StartAsync(b =>
        {
            AddJwt(b.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null));
            b.Services.AddAuthorization(o => o.DefaultPolicy = new AuthorizationPolicyBuilder(HeaderAuthHandler.SchemeName, JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser().Build());
        });

        Assert.Equal("ada", await app.Client<ISecureService>(As("ada")).WhoAmIAsync());
        Assert.Equal("bob", await app.Client<ISecureService>(Bearer(Token("bob"))).WhoAmIAsync());
        Assert.Equal(401, await StatusOf(() => app.Client<ISecureService>().WhoAmIAsync()));
    }
}

// Prerendering and Interactive Server call the service in-process, without the endpoint: a guard runs the same checks.
public class InProcessAuthorizationTests
{
    private static async Task<T> InProcess<T>(WebApplication app, ClaimsPrincipal? user, Func<IServiceProvider, Task<T>> call)
    {
        await using var scope = app.Services.CreateAsyncScope();
        if (user is not null) // what a render or circuit does; a background job leaves it unset
            ((Microsoft.AspNetCore.Components.Authorization.IHostEnvironmentAuthenticationStateProvider)scope.ServiceProvider
                .GetRequiredService<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>())
                .SetAuthenticationState(Task.FromResult(new Microsoft.AspNetCore.Components.Authorization.AuthenticationState(user)));
        return await call(scope.ServiceProvider);
    }

    private static ClaimsPrincipal User(string name, string? role = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, name) };
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());

    [Fact]
    public async Task Authorize_is_enforced_for_in_process_calls()
    {
        await using var app = await StartWithHeaderAuthAsync();
        static Task<string> WhoAmI(IServiceProvider sp) => sp.GetRequiredService<ISecureService>().WhoAmIAsync();

        Assert.Equal("ada", await InProcess(app, User("ada"), WhoAmI));
        var refused = await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, Anonymous, WhoAmI));
        Assert.Contains("ISecureService.WhoAmIAsync", refused.Message);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, null, WhoAmI)); // no user set: nobody
        Assert.Equal("public", await InProcess(app, Anonymous, sp => sp.GetRequiredService<ISecureService>().PublicAsync()));
    }

    [Fact]
    public async Task Roles_policies_implementation_attributes_and_AllowAnonymous_apply_in_process()
    {
        await using var app = await StartWithHeaderAuthAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, User("bob", "user"), sp => sp.GetRequiredService<ISecureService>().AdminAsync()));
        Assert.Equal("ada", await InProcess(app, User("ada", "admin"), sp => sp.GetRequiredService<ISecureService>().AdminAsync()));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, User("kid"), sp => sp.GetRequiredService<ISecureService>().AdultAsync()));
        // [Authorize(Roles = "auditor")] on the implementation method
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, User("bob", "user"), sp => sp.GetRequiredService<ISecureService>().ProtectedByImplementationAsync()));
        Assert.Equal("ada", await InProcess(app, User("ada", "auditor"), sp => sp.GetRequiredService<ISecureService>().ProtectedByImplementationAsync()));
        // [Authorize] on the implementation class, [AllowAnonymous] on one interface method
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, Anonymous, sp => sp.GetRequiredService<ILockedService>().SecretAsync()));
        Assert.Equal("secret", await InProcess(app, User("ada"), sp => sp.GetRequiredService<ILockedService>().SecretAsync()));
        Assert.Equal("open", await InProcess(app, Anonymous, sp => sp.GetRequiredService<ILockedService>().OpenAsync()));
    }

    [Fact]
    public async Task Authorize_on_an_inherited_method_applies_in_process_and_over_HTTP()
    {
        await using var app = await StartWithHeaderAuthAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, Anonymous, sp => sp.GetRequiredService<IPersonRepository>().ListAsync()));
        Assert.Single(await InProcess(app, User("ada"), sp => sp.GetRequiredService<IPersonRepository>().ListAsync()));
        Assert.Equal(401, await StatusOf(() => app.Client<IPersonRepository>().ListAsync()));
        Assert.Single(await app.Client<IPersonRepository>(As("ada")).ListAsync());
        Assert.Equal(new Person("Ada", 36), await app.Client<IPersonRepository>().GetAsync(1));
        Assert.Equal(1, await app.Client<IPersonRepository>().CountAsync());
    }

    [Fact]
    public async Task AuthorizeInProcessCalls_false_turns_the_check_off()
    {
        // The first AddRemoteServices() call's options win, as for the other options.
        await using var app = await StartAsync(b =>
        {
            b.Services.AddRemoteServices(o => o.AuthorizeInProcessCalls = false);
            b.Services.AddAuthorization();
        });
        Assert.Equal("anonymous", await InProcess(app, Anonymous, sp => sp.GetRequiredService<ISecureService>().WhoAmIAsync()));
    }

    // An ASP.NET Core 8 requirement attribute (IAuthorizationRequirementData), as endpoints apply it.
    [AttributeUsage(AttributeTargets.Method)]
    private sealed class AdaOnlyAttribute : Attribute, Microsoft.AspNetCore.Authorization.IAuthorizationRequirementData
    {
        public IEnumerable<Microsoft.AspNetCore.Authorization.IAuthorizationRequirement> GetRequirements() =>
            [new Microsoft.AspNetCore.Authorization.Infrastructure.NameAuthorizationRequirement("ada")];
    }

    private sealed class AdaCalculator : ICalculator
    {
        [AdaOnly] public Task<int> AddAsync(int a, int b, CancellationToken cancellationToken = default) => Task.FromResult(a + b);
        public ValueTask<Person?> FindAsync(string name) => new((Person?)null);
        public Task ResetAsync() => Task.CompletedTask;
        public ValueTask<int> CountAsync() => new(0);
        public Task<string> EchoAsync(string @class) => Task.FromResult(@class);
        public string Describe() => "ada's";
    }

    [Fact]
    public async Task Requirement_attributes_apply_in_process_and_default_methods_reach_the_class()
    {
        await using var app = await StartAsync(b =>
        {
            b.Services.AddScoped<ICalculator, AdaCalculator>();
            b.Services.AddAuthorization();
        });
        Assert.Equal(3, await InProcess(app, User("ada"), sp => sp.GetRequiredService<ICalculator>().AddAsync(1, 2)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, User("bob"), sp => sp.GetRequiredService<ICalculator>().AddAsync(1, 2)));
        // Through the guard, the class's own Describe, not the interface's default.
        Assert.Equal("ada's", await InProcess(app, User("bob"), sp => Task.FromResult(sp.GetRequiredService<ICalculator>().Describe())));
    }

    [Microsoft.AspNetCore.Authorization.Authorize]
    private sealed class LockedCalculator : ICalculator
    {
        public Task<int> AddAsync(int a, int b, CancellationToken cancellationToken = default) => Task.FromResult(a + b);
        public ValueTask<Person?> FindAsync(string name) => new((Person?)null);
        public Task ResetAsync() => Task.CompletedTask;
        public ValueTask<int> CountAsync() => new(0);
        public Task<string> EchoAsync(string @class) => Task.FromResult(@class);
    }

    [Fact]
    public async Task A_factory_registration_keeps_its_class_Authorize_over_HTTP()
    {
        // The endpoint can't read a factory's class, so it has the discovered Calculator's metadata (no [Authorize]); the
        // in-process guard, which knows the real class, still refuses a caller its [Authorize] doesn't allow.
        await using var app = await StartAsync(b =>
        {
            b.Services.AddScoped<ICalculator>(_ => new LockedCalculator());
            b.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null);
            b.Services.AddAuthorization();
        });
        Assert.Equal(401, await StatusOf(() => app.Client<ICalculator>().AddAsync(1, 2)));
        Assert.Equal(3, await app.Client<ICalculator>(As("ada")).AddAsync(1, 2));
        // Checked before the request is read: a caller it refuses gets 401, not the body's 400.
        var raw = await app.GetTestClient().PostAsync("/_remote/TestClient.ICalculator/AddAsync",
            new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, raw.StatusCode);
    }

    [Microsoft.AspNetCore.Authorization.Authorize(AuthenticationSchemes = "Nobody")]
    private sealed class OtherSchemeCalculator : ICalculator
    {
        public Task<int> AddAsync(int a, int b, CancellationToken cancellationToken = default) => Task.FromResult(a + b);
        public ValueTask<Person?> FindAsync(string name) => new((Person?)null);
        public Task ResetAsync() => Task.CompletedTask;
        public ValueTask<int> CountAsync() => new(0);
        public Task<string> EchoAsync(string @class) => Task.FromResult(@class);
    }

    // A scheme that never authenticates anyone.
    private sealed class NobodyHandler(Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions> options,
        Microsoft.Extensions.Logging.ILoggerFactory logger, System.Text.Encodings.Web.UrlEncoder encoder)
        : Microsoft.AspNetCore.Authentication.AuthenticationHandler<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<Microsoft.AspNetCore.Authentication.AuthenticateResult> HandleAuthenticateAsync() =>
            Task.FromResult(Microsoft.AspNetCore.Authentication.AuthenticateResult.NoResult());
    }

    [Fact]
    public async Task A_factory_class_Authorize_authenticates_with_its_own_schemes()
    {
        // The default scheme signs ada in, but the class wants a user from "Nobody": the request's default user doesn't count.
        await using var app = await StartAsync(b =>
        {
            b.Services.AddScoped<ICalculator>(_ => new OtherSchemeCalculator());
            b.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null)
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, NobodyHandler>("Nobody", null);
            b.Services.AddAuthorization();
        });
        Assert.NotEqual(200, await StatusOf(() => app.Client<ICalculator>(As("ada")).AddAsync(1, 2)));
    }

    // Wants a Header-scheme user with the admin role; reports the request's user it is called with.
    [Microsoft.AspNetCore.Authorization.Authorize(AuthenticationSchemes = HeaderAuthHandler.SchemeName, Roles = "admin")]
    private sealed class HeaderAdminCalculator(Microsoft.AspNetCore.Http.IHttpContextAccessor http) : ICalculator
    {
        public Task<int> AddAsync(int a, int b, CancellationToken cancellationToken = default) => Task.FromResult(a + b);
        public ValueTask<Person?> FindAsync(string name) => new((Person?)null);
        public Task ResetAsync() => Task.CompletedTask;
        public ValueTask<int> CountAsync() => new(0);
        public Task<string> EchoAsync(string @class) => Task.FromResult(http.HttpContext!.User.Identity?.Name ?? "nobody");
    }

    [Fact]
    public async Task A_factory_class_scheme_user_decides_403_and_is_the_user_the_service_sees()
    {
        // "Nobody" is the default scheme, so the request's own user is anonymous; the class's Header scheme signs ada in.
        await using var app = await StartAsync(b =>
        {
            b.Services.AddHttpContextAccessor();
            b.Services.AddScoped<ICalculator>(sp => new HeaderAdminCalculator(sp.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>()));
            b.Services.AddAuthentication("Nobody")
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null)
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, NobodyHandler>("Nobody", null);
            b.Services.AddAuthorization();
        });
        Assert.Equal(401, await StatusOf(() => app.Client<ICalculator>().AddAsync(1, 2)));
        Assert.Equal(403, await StatusOf(() => app.Client<ICalculator>(As("ada")).AddAsync(1, 2)));
        Assert.Equal("ada", await app.Client<ICalculator>(As("ada", "admin")).EchoAsync("x"));
    }

    // Reads the user in its constructor: the endpoint must hand over the request's user before it creates the service.
    private sealed class UserCalculator(Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider provider) : ICalculator
    {
        private readonly Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState> _state = provider.GetAuthenticationStateAsync();
        public Task<int> AddAsync(int a, int b, CancellationToken cancellationToken = default) => Task.FromResult(a + b);
        public ValueTask<Person?> FindAsync(string name) => new((Person?)null);
        public Task ResetAsync() => Task.CompletedTask;
        public ValueTask<int> CountAsync() => new(0);
        public async Task<string> EchoAsync(string @class) => (await _state).User.Identity?.Name ?? "nobody";
    }

    [Fact]
    public async Task A_service_that_reads_the_user_in_its_constructor_sees_the_request_user()
    {
        await using var app = await StartAsync(b =>
        {
            b.Services.AddScoped<ICalculator, UserCalculator>();
            b.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null);
            b.Services.AddAuthorization();
        });
        Assert.Equal("ada", await app.Client<ICalculator>(As("ada")).EchoAsync("x"));
    }

    // A provider that knows nothing of the request (as in an API host): the endpoint hands the guard the request's user.
    private sealed class NobodyProvider : Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider
    {
        public override Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new Microsoft.AspNetCore.Components.Authorization.AuthenticationState(new System.Security.Claims.ClaimsPrincipal()));
    }

    [Fact]
    public async Task A_factory_registration_sees_the_request_user_whatever_the_AuthenticationStateProvider()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddScoped<ICalculator>(_ => new LockedCalculator());
        builder.Services.AddScoped<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider, NobodyProvider>();
        builder.Services.AddRemoteServices();
        builder.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null);
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.MapRemoteServices();
        await app.StartAsync();

        Assert.Equal(3, await app.Client<ICalculator>(As("ada")).AddAsync(1, 2));
        Assert.Equal(401, await StatusOf(() => app.Client<ICalculator>().AddAsync(1, 2)));
    }

    // StrictAuthorization: a registration whose [Authorize] rules can't all be applied stops the app at startup.
    [Fact]
    public async Task StrictAuthorization_refuses_a_factory_registration()
    {
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(b =>
        {
            b.Services.AddScoped<ILockedService>(_ => new DisposableLocked());
            b.Services.AddRemoteServices(o => o.StrictAuthorization = true);
            b.Services.AddAuthorization();
        }));
        Assert.Contains("registered with a factory", e.Message);
    }

    [Fact]
    public async Task StrictAuthorization_refuses_a_singleton()
    {
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(b =>
        {
            b.Services.AddSingleton<ILockedService, DisposableLocked>();
            b.Services.AddRemoteServices(o => o.StrictAuthorization = true);
        }));
        Assert.Contains("singleton", e.Message);
    }

    [Fact]
    public async Task StrictAuthorization_refuses_a_registration_made_after_AddRemoteServices()
    {
        // Built by hand: StartAsync calls AddRemoteServices() again after configure, which would guard it.
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddRemoteServices(o => o.StrictAuthorization = true);
        builder.Services.AddScoped<ILockedService, DisposableLocked>();
        builder.Services.AddAuthorization();
        await using var app = builder.Build();

        var e = Assert.Throws<InvalidOperationException>(() => app.MapRemoteServices());
        Assert.Contains("after AddRemoteServices()", e.Message);
    }

    // AddRemoteServices() itself refuses it, so an Interactive Server app that never calls MapRemoteServices() is covered.
    [Fact]
    public void StrictAuthorization_refuses_a_singleton_without_MapRemoteServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILockedService, DisposableLocked>();
        var e = Assert.Throws<InvalidOperationException>(() => services.AddRemoteServices(o => o.StrictAuthorization = true));
        Assert.Contains("singleton", e.Message);
    }

    // Nothing to skip: a singleton with no [Authorize] anywhere is fine, strict or not.
    [Fact]
    public async Task StrictAuthorization_accepts_a_singleton_without_Authorize()
    {
        await using var app = await StartAsync(b =>
        {
            b.Services.AddSingleton<ILockedService, OpenLocked>();
            b.Services.AddRemoteServices(o => o.StrictAuthorization = true);
        });
        Assert.Equal("anyone", await InProcess(app, Anonymous, sp => sp.GetRequiredService<ILockedService>().SecretAsync()));
    }

    [Fact]
    public async Task Without_StrictAuthorization_the_same_registrations_only_warn()
    {
        await using var app = await StartAsync(b =>
        {
            b.Services.AddSingleton<ILockedService, DisposableLocked>();
            b.Services.AddScoped<ISecureService>(sp => new SecureService(sp.GetRequiredService<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>()));
            b.Services.AddAuthorization();
        });
        Assert.Equal("open", await InProcess(app, Anonymous, sp => sp.GetRequiredService<ILockedService>().OpenAsync()));
    }

    [Fact]
    public async Task Registrations_made_before_AddRemoteServices_are_guarded_and_still_disposed()
    {
        await using var app = await StartAsync(b =>
        {
            b.Services.AddScoped<ILockedService, DisposableLocked>();
            b.Services.AddAuthorization();
        });
        DisposableLocked.Disposed = 0;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => InProcess(app, Anonymous, sp => sp.GetRequiredService<ILockedService>().SecretAsync()));
        Assert.Equal(1, DisposableLocked.Disposed);
    }

    private sealed class OpenLocked : ILockedService
    {
        public Task<string> SecretAsync() => Task.FromResult("anyone");
        public Task<string> OpenAsync() => Task.FromResult("open");
    }

    [Microsoft.AspNetCore.Authorization.Authorize]
    private sealed class DisposableLocked : ILockedService, IDisposable
    {
        public static int Disposed;
        public Task<string> SecretAsync() => Task.FromResult("mine");
        public Task<string> OpenAsync() => Task.FromResult("open");
        public void Dispose() => Disposed++;
    }
}
