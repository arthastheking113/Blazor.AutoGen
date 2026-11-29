// Scenario contracts ported from the ASP.NET Core authorization tests in dotnet/aspnetcore
// (src/Security/Authorization/test/AuthorizationMiddlewareTests.cs, PolicyEvaluatorTests.cs).
// Original tests: Licensed to the .NET Foundation under one or more agreements. The .NET Foundation licenses them under
// the MIT license. See THIRD-PARTY-NOTICES.md.

using InteractiveAutoCodeGen;
using Microsoft.AspNetCore.Authorization;

namespace TestClient.Ported;

/// <summary>An attribute that carries its own requirement (IAuthorizationRequirementData, .NET 8+).</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class MinimumAgeAttribute(int age) : AuthorizeAttribute, IAuthorizationRequirement, IAuthorizationRequirementData
{
    public int Age { get; } = age;
    public IEnumerable<IAuthorizationRequirement> GetRequirements() { yield return this; }
}

[Remote("api/authz")]
public interface IAuthorizationScenarios
{
    Task<string> OpenAsync();                                     // no attributes
    [Authorize] Task<string> AuthorizedAsync();                   // default policy
    [Authorize(AuthenticationSchemes = "whatever")] Task<string> OtherSchemeAsync();
    [Authorize(Policy = "Permission")] Task<string> PermissionAsync();
    [Authorize(Policy = "Dynamic:CanViewPage")] Task<string> DynamicPolicyAsync();
    [MinimumAge(21)] Task<string> MinimumAgeAsync();
    [Authorize(Policy = "Resource")] Task<string> ResourceAsync();
    [Authorize, AllowAnonymous] Task<string> AuthorizeAndAllowAnonymousAsync();
}
