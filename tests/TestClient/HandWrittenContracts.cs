using Blazor.AutoGen;

namespace TestClient;

// One method left out of the generated code, written by hand in the [RemoteClient] class.
[Remote("api/hand")]
public interface IHandWrittenService
{
    Task<string> GeneratedAsync(string name);
    [Remote(Exclude = true)] Task<string> HandWrittenAsync(int id);
}

[RemoteClient(typeof(IHandWrittenService))]
internal partial class HandWrittenClient
{
    // The app maps this endpoint itself.
    public Task<string> HandWrittenAsync(int id) => HttpClient.GetStringAsync($"api/hand/custom/{id}");
}
