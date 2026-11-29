// Server-side implementations for the scenarios ported from dotnet/runtime and dotnet/aspnetcore tests.
// See THIRD-PARTY-NOTICES.md.

using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Components.Authorization;
using TestClient.Ported;

namespace InteractiveAutoCodeGen.Tests.Ported;

/// <summary>Echoes every value back, so a test can compare "through the wire" with a direct System.Text.Json round trip.</summary>
public class ConformanceService : IConformanceService
{
    public Task<RequiredPerson> RequiredAsync(RequiredPerson value) => Task.FromResult(value);
    public Task<InitOnly> InitOnlyAsync(InitOnly value) => Task.FromResult(value);
    public Task<Animal> AnimalAsync(Animal value) => Task.FromResult(value);
    public Task<List<Animal>> AnimalsAsync(List<Animal> value) => Task.FromResult(value);
    public Task<Shape> ShapeAsync(Shape value) => Task.FromResult(value);
    public Task<Bag> BagAsync(Bag value) => Task.FromResult(value);
    public Task<WithOverflow> OverflowAsync(WithOverflow value) => Task.FromResult(value);
    public Task<WithJsonObjectOverflow> JsonObjectOverflowAsync(WithJsonObjectOverflow value) => Task.FromResult(value);
    public Task<WithCtor> CtorAsync(WithCtor value) => Task.FromResult(value);
    public Task<PositionalRecord> RecordAsync(PositionalRecord value) => Task.FromResult(value);
    public Task<Numbers> NumbersAsync(Numbers value) => Task.FromResult(value);
    public Task<double> DoubleAsync(double value) => Task.FromResult(value);
    public Task<Values> ValuesAsync(Values value) => Task.FromResult(value);
    public Task<Collections> CollectionsAsync(Collections value) => Task.FromResult(value);
    public Task<Keys> KeysAsync(Keys value) => Task.FromResult(value);
    public Task<NullableDto> NullableAsync(NullableDto value) => Task.FromResult(value);
    public Task<HasType> UnsupportedAsync(HasType value) => Task.FromResult(value);
    public Task<Node> NodeAsync(Node value) => Task.FromResult(value);
    public Task<string> TextAsync(string value) => Task.FromResult(value);
    public Task<JsonElement> ElementAsync(JsonElement value) => Task.FromResult(value);
    public Task<JsonNode?> JsonNodeAsync(JsonNode? value) => Task.FromResult(value);
}

public class AuthorizationScenarios(AuthenticationStateProvider auth) : IAuthorizationScenarios
{
    private async Task<string> Name() => (await auth.GetAuthenticationStateAsync()).User.Identity?.Name ?? "anonymous";
    public Task<string> OpenAsync() => Name();
    public Task<string> AuthorizedAsync() => Name();
    public Task<string> OtherSchemeAsync() => Name();
    public Task<string> PermissionAsync() => Name();
    public Task<string> DynamicPolicyAsync() => Name();
    public Task<string> MinimumAgeAsync() => Name();
    public Task<string> ResourceAsync() => Name();
    public Task<string> AuthorizeAndAllowAnonymousAsync() => Name();
}
