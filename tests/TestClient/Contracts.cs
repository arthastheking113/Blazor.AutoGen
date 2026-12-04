using Blazor.AutoGen;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace TestClient;

public record Person(string Name, int Age);

// Basic: every method remote, common return shapes.
[Remote]
public interface ICalculator
{
    Task<int> AddAsync(int a, int b, CancellationToken cancellationToken = default);
    ValueTask<Person?> FindAsync(string name);
    Task ResetAsync();
    ValueTask<int> CountAsync();
    Task<string> EchoAsync(string @class);
    // A default interface method: not remote; an implementation's own version wins, in-process guard or not.
    string Describe() => "calculator";
}

// Per-method opt-in.
public interface IAccountService
{
    [Remote, Authorize] Task<string> WhoAmIAsync();
    [Remote] Task<string> PingAsync();
    Task<int> ServerOnlyAsync();
}

// Every authorization shape on one interface.
[Remote]
public interface ISecureService
{
    Task<string> PublicAsync();
    [Authorize] Task<string> WhoAmIAsync();
    [Authorize(Roles = "admin")] Task<string> AdminAsync();
    [Authorize(Roles = "admin,editor")] Task<string> AdminOrEditorAsync();
    [Authorize(Policy = "Adult")] Task<string> AdultAsync();
    [Authorize(AuthenticationSchemes = "Bearer")] Task<string> BearerOnlyAsync();
    Task<string> ProtectedByImplementationAsync(); // [Authorize] lives on the server implementation
}

// C# does not allow [Authorize] on an interface; the implementation class carries it instead
// (see LockedService in the tests), and one method is opened up again here.
[Remote]
public interface ILockedService
{
    Task<string> SecretAsync();
    [AllowAnonymous] Task<string> OpenAsync();
}

// Repository-style contract: methods inherited from a closed generic interface, [Authorize] on one of them.
public interface IRepository<T>
{
    Task<T?> GetAsync(int id);
    [Authorize] Task<List<T>> ListAsync();
}

[Remote]
public interface IPersonRepository : IRepository<Person>
{
    Task<int> CountAsync();
}

// Advanced payloads.
public enum Status { Active, Archived }
public record Page<T>(IReadOnlyList<T> Items, int Total);
public record Order(Guid Id, DateTimeOffset Created, DateOnly Due, decimal Total, Status Status, Dictionary<string, int> Lines, Order? Parent);

[Remote]
public interface IAdvancedService
{
    Task<Page<Order>> SearchAsync(string? text, Status? status, int[] ids, Dictionary<string, string> tags, int page = 1, CancellationToken cancellationToken = default);
    Task<Status> EchoStatusAsync(Status status);
    Task<byte[]> EchoBytesAsync(byte[] data);
    Task<string?> EchoNullAsync(string? value);
    Task<List<Person>> ManyParametersAsync(string a, int b, long c, double d, bool e, Guid f, DateTime g, TimeSpan h, char i, Person j);
    Task FailAsync(string message);
    Task<int> WaitForeverAsync(CancellationToken cancellationToken);
}

public static class Outer
{
    // Nested type.
    [Remote]
    public interface INestedService
    {
        Task<string> HelloAsync(string name = "world");
    }
}

// What a real client Program.cs does. This project has no NavigationManager, so the HttpClient
// is a required parameter, as in a Blazor Hybrid app.
public static class ClientSetup
{
    public static IServiceCollection AddTestClients(
        this IServiceCollection services,
        Func<IServiceProvider, HttpClient> httpClient,
        Action<System.Text.Json.JsonSerializerOptions>? configureJson = null) =>
        services.AddRemoteClients(httpClient, configureJson);
}
