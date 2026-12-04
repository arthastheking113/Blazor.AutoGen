using System.Text.Json.Serialization;
using Blazor.AutoGen;
using Microsoft.AspNetCore.Components.Forms;

namespace TestClient;

// Route parameters, in the interface's route too: every method has a tenant.
[Remote("api/tenants/{tenant}/orders")]
public interface ITenantOrders
{
    [Remote(RemoteHttpMethod.Get, "{id}")] Task<string> GetAsync(string tenant, int id, bool verbose);          // the rest in the query
    [Remote(RemoteHttpMethod.Put, "{id:int}")] Task<string> PutAsync(string tenant, int id, Item item);         // the rest in the body
    [Remote(RemoteHttpMethod.Delete, "{id}")] Task<bool> DeleteAsync(string tenant, int id);
    [Remote("on/{day}/{shade}")] Task<string> OnAsync(string tenant, DateOnly day, Shade shade, string note);
    [Remote(RemoteHttpMethod.Get, "keys/{key:guid}")] Task<string> KeyAsync(string tenant, Guid? key);
    [Remote(RemoteHttpMethod.Get, "case/{ID}")] Task<string> CaseAsync(string tenant, int id);                 // names match case-insensitively
    [Remote(RemoteHttpMethod.Get, "/{tenant}:summary")] Task<string> SummaryAsync(string tenant);              // a ':' in the first segment
}

[Remote("api/stream")]
public interface IStreamingService
{
    IAsyncEnumerable<Item> ItemsAsync(int count, CancellationToken cancellationToken = default);
    [Remote(RemoteHttpMethod.Get, "numbers/{count}")] IAsyncEnumerable<int> NumbersAsync(int count);
    [Remote(RemoteHttpMethod.Get, "tags/{tag}")] IAsyncEnumerable<string> TagAsync(string tag);
    IAsyncEnumerable<int> UntilReleasedAsync();   // yields 1, then waits until the test releases it
    IAsyncEnumerable<int>? NullItemsAsync();
    IAsyncEnumerable<int> RangeAsync(int count);  // produced without ever waiting
    IAsyncEnumerable<int> FailsFirstAsync();      // waits, then throws before its first item
    IAsyncEnumerable<int> LateStartAsync();       // waits until the test releases it, then yields 1
    IAsyncEnumerable<int> TicksAsync();           // endless, waits between items, ignores cancellation

    Task<Stream> DownloadAsync(string text);
    ValueTask<Stream?> NothingAsync();
    Task<RemoteFile> ExportAsync(string text, string name, string? type);
    [Remote(RemoteHttpMethod.Get, "files/{name}")] ValueTask<RemoteFile?> FileAsync(string name);

    Task<string> UploadAsync(Stream content, string label);
    Task<string> ImportAsync(Stream content, IAsyncEnumerable<int> rows); // a file next to a stream of items
    Task<string> UploadOptionalAsync(string label, Stream? content);
    [Remote("files/{folder}")] Task<string> UploadFileAsync(string folder, IBrowserFile file, Item meta);
}

// Everything a ICalculator round trip needs, for options that only use source-generated metadata (as NativeAOT does).
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Person))]
public partial class WireContext : JsonSerializerContext;
