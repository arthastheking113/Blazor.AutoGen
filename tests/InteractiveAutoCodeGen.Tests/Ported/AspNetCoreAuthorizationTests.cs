// Scenarios ported from dotnet/aspnetcore, src/Security/Authorization/test/AuthorizationMiddlewareTests.cs and
// PolicyEvaluatorTests.cs. The originals drive AuthorizationMiddleware with mocked endpoints; here the same policies and
// metadata are applied to generated endpoints in a real app, and the outcome is the HTTP status the client sees
// (challenge = 401, forbid = 403, allowed = 200). The user from the originals' GetHttpContext is reproduced through the
// test header scheme: Permission=CanViewPage, roles Administrator and User, name "John".
// Original tests: Licensed to the .NET Foundation under one or more agreements. The .NET Foundation licenses them under
// the MIT license. See THIRD-PARTY-NOTICES.md.

using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TestClient;
using TestClient.Ported;
using Xunit;
using static InteractiveAutoCodeGen.Tests.TestApp;

namespace InteractiveAutoCodeGen.Tests.Ported;

public class AspNetCoreAuthorizationTests
{
    /// <summary>The user from AuthorizationMiddlewareTests.GetHttpContext.</summary>
    private static Action<HttpClient> John(string? claims = "Permission=CanViewPage", int? age = null) => http =>
    {
        As("John", "Administrator,User", age)(http);
        if (claims is not null) http.DefaultRequestHeaders.Add("X-Claims", claims);
    };

    private static Task<WebApplication> Start(Action<AuthorizationOptions>? policies = null, Action<IServiceCollection>? services = null,
        Func<WebApplication, RouteGroupBuilder>? map = null) =>
        StartAsync(b =>
        {
            b.Services.AddAuthentication(HeaderAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.SchemeName, null)
                .AddScheme<AuthenticationSchemeOptions, FailingHandler>("whatever", null) // a scheme John is not signed in with
                .AddScheme<AuthenticationSchemeOptions, FailingHandler>("Fails", null);
            b.Services.AddAuthorization(o => policies?.Invoke(o));
            services?.Invoke(b.Services);
        }, map);

    private static Task<int> Status(WebApplication app, Func<IAuthorizationScenarios, Task<string>> call, Action<HttpClient>? user = null) =>
        StatusOf(() => call(app.Client<IAuthorizationScenarios>(user)));

    // HasEndpointWithoutAuth_AnonymousUser_Allows: a default policy only applies to endpoints that ask for authorization.
    [Fact]
    public async Task Endpoint_without_metadata_ignores_the_default_policy()
    {
        await using var app = await Start(o => o.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        Assert.Equal("anonymous", await app.Client<IAuthorizationScenarios>().OpenAsync());
    }

    // HasEndpointWithFallbackWithoutAuth_AnonymousUser_Challenges
    [Fact]
    public async Task Endpoint_without_metadata_uses_the_fallback_policy()
    {
        await using var app = await Start(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        Assert.Equal(401, await Status(app, s => s.OpenAsync()));
        Assert.Equal(200, await Status(app, s => s.OpenAsync(), John()));
    }

    // HasEndpointWithOnlyFallbackAuth_AnonymousUser_Allows: [Authorize] uses the default policy, not the fallback.
    [Fact]
    public async Task Authorize_uses_the_default_policy_not_the_fallback()
    {
        await using var app = await Start(o =>
        {
            o.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAssertion(_ => true).Build();
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });
        Assert.Equal(200, await Status(app, s => s.AuthorizedAsync()));
    }

    // HasEndpointWithAuth_AnonymousUser_Challenges / HasEndpointWithAuth_AuthenticatedUser_Allows
    [Fact]
    public async Task Authorize_challenges_anonymous_and_allows_authenticated_users()
    {
        await using var app = await Start();
        Assert.Equal(401, await Status(app, s => s.AuthorizedAsync()));
        Assert.Equal("John", await app.Client<IAuthorizationScenarios>(John()).AuthorizedAsync());
    }

    // HasEndpointWithAuth_ChallengesAuthenticationSchemes: [Authorize(AuthenticationSchemes = "whatever")] only
    // authenticates with that scheme, so a user signed in with another scheme is challenged.
    [Fact]
    public async Task AuthenticationSchemes_on_the_attribute_limit_which_schemes_count()
    {
        await using var app = await Start();
        Assert.Equal(401, await Status(app, s => s.OtherSchemeAsync(), John())); // signed in, but not with "whatever"
        Assert.Equal(401, await Status(app, s => s.OtherSchemeAsync()));
    }

    // HasEndpointWithAuthAndAllowAnonymous_AnonymousUser_Allows
    [Fact]
    public async Task AllowAnonymous_next_to_Authorize_allows_anonymous_users()
    {
        await using var app = await Start();
        Assert.Equal("anonymous", await app.Client<IAuthorizationScenarios>().AuthorizeAndAllowAnonymousAsync());
    }

    // Invoke_ValidClaimShouldNotFail / Invoke_SingleValidClaimShouldSucceed / Invoke_InvalidClaimShouldForbid /
    // Invoke_RequireUnknownRoleShouldForbid
    [Theory]
    [InlineData("claim:CanViewPage", 200)]
    [InlineData("claim:CanViewComment,CanViewPage", 200)]
    [InlineData("claim:CanViewComment", 403)]
    [InlineData("role:Wut", 403)]
    [InlineData("role:Administrator", 200)]
    public async Task Claim_and_role_requirements(string requirement, int expected)
    {
        var (kind, values) = (requirement.Split(':')[0], requirement.Split(':')[1].Split(','));
        await using var app = await Start(o => o.AddPolicy("Permission", p =>
        {
            if (kind == "claim") p.RequireClaim("Permission", values); else p.RequireRole(values);
        }));

        Assert.Equal(expected, await Status(app, s => s.PermissionAsync(), John()));
        Assert.Equal(401, await Status(app, s => s.PermissionAsync())); // anonymous: challenged, not forbidden
    }

    // HasEndpointWithAuth_AnonymousUser_ChallengePerScheme / Invoke_AuthSchemesFailShouldSetEmptyPrincipalOnContext
    [Fact]
    public async Task A_policy_whose_scheme_fails_challenges()
    {
        await using var app = await Start(o => o.AddPolicy("Permission", p => p.AddAuthenticationSchemes("Fails").RequireAuthenticatedUser()));
        Assert.Equal(401, await Status(app, s => s.PermissionAsync(), John()));
    }

    // OnAuthorizationAsync_WillCallPolicyProvider / WillCallCustomPolicyProvider: policies resolved by a custom provider.
    [Fact]
    public async Task Policies_from_a_custom_IAuthorizationPolicyProvider_are_used()
    {
        await using var app = await Start(services: s => s.AddSingleton<IAuthorizationPolicyProvider, DynamicPolicyProvider>());

        Assert.Equal(200, await Status(app, s => s.DynamicPolicyAsync(), John()));
        Assert.Equal(403, await Status(app, s => s.DynamicPolicyAsync(), John(claims: "Permission=Other")));
        Assert.Equal(401, await Status(app, s => s.DynamicPolicyAsync()));
    }

    // CanApplyRequirementAttributeDirectlyToEndpoint / CanApplyAuthorizeRequirementAttributeDirectlyToEndpoint:
    // an attribute implementing IAuthorizationRequirementData on the interface method.
    [Theory]
    [InlineData(30, 200)]
    [InlineData(21, 200)]
    [InlineData(12, 403)]
    public async Task Requirement_attributes_on_interface_methods_are_enforced(int age, int expected)
    {
        await using var app = await Start(services: s => s.AddSingleton<IAuthorizationHandler, MinimumAgeHandler>());

        Assert.Equal(expected, await Status(app, s => s.MinimumAgeAsync(), John(age: age)));
        Assert.Equal(401, await Status(app, s => s.MinimumAgeAsync()));
    }

    // AuthZResourceCanBeHttpContextAndHaveEndpoint: the resource handed to handlers is the HttpContext of the generated
    // endpoint.
    [Fact]
    public async Task Handlers_receive_the_HttpContext_and_the_generated_endpoint()
    {
        string? seen = null;
        await using var app = await Start(o => o.AddPolicy("Resource", p => p.RequireAssertion(c =>
        {
            seen = c.Resource is HttpContext http ? http.GetEndpoint()?.DisplayName : null;
            return true;
        })));

        Assert.Equal(200, await Status(app, s => s.ResourceAsync(), John()));
        Assert.Contains("api/authz/ResourceAsync", seen);
    }

    // CanApplyPolicyDirectlyToEndpoint: an AuthorizationPolicy object as endpoint metadata, through the returned group.
    [Fact]
    public async Task A_policy_object_applied_to_the_group_is_enforced()
    {
        var policy = new AuthorizationPolicyBuilder().RequireClaim("Permission", "CanViewPage").Build();
        await using var app = await Start(map: a => a.MapRemoteServices().RequireAuthorization(policy));

        Assert.Equal(401, await Status(app, s => s.OpenAsync()));
        Assert.Equal(403, await Status(app, s => s.OpenAsync(), John(claims: "Permission=Other")));
        Assert.Equal(200, await Status(app, s => s.OpenAsync(), John()));
        Assert.Equal(200, await StatusOf(() => app.Client<ICalculator>(John()).AddAsync(1, 1))); // every remote endpoint
    }

    // PolicyEvaluatorTests.AuthorizeSucceedsEvenIfAuthenticationFails / AuthorizeChallengesIfAuthenticationFails /
    // AuthorizeForbidsIfAuthenticationSuceeds
    [Theory]
    [InlineData(true, false, 200)]  // policy passes, authentication fails -> allowed
    [InlineData(false, false, 401)] // policy fails, not authenticated -> challenge
    [InlineData(false, true, 403)]  // policy fails, authenticated -> forbid
    public async Task Policy_evaluation_outcomes(bool policyPasses, bool authenticated, int expected)
    {
        await using var app = await Start(o => o.AddPolicy("Permission", p => p.RequireAssertion(_ => policyPasses)));
        Assert.Equal(expected, await Status(app, s => s.PermissionAsync(), authenticated ? John() : null));
    }

    private sealed class DynamicPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
    {
        public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName) =>
            policyName.StartsWith("Dynamic:")
                ? new AuthorizationPolicyBuilder().RequireClaim("Permission", policyName["Dynamic:".Length..]).Build()
                : await base.GetPolicyAsync(policyName);
    }

    private sealed class MinimumAgeHandler : AuthorizationHandler<MinimumAgeAttribute>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, MinimumAgeAttribute requirement)
        {
            if (int.TryParse(context.User.FindFirst("age")?.Value, out var age) && age >= requirement.Age) context.Succeed(requirement);
            return Task.CompletedTask;
        }
    }

    private sealed class FailingHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, Microsoft.Extensions.Logging.ILoggerFactory logger, System.Text.Encodings.Web.UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Fail("Sad."));
    }
}
