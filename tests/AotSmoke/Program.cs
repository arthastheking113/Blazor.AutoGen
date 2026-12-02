using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using Blazor.AutoGen;
using Microsoft.Extensions.DependencyInjection;

// A canned server on HttpListener (which NativeAOT supports): it answers by path and echoes what it was sent, so the
// checks below cover the client's requests as well as its reads.
var listener = new HttpListener();
listener.Prefixes.Add("http://127.0.0.1:5199/");
listener.Start();
_ = Task.Run(async () =>
{
    while (true)
    {
        var context = await listener.GetContextAsync();
        var path = context.Request.Url!.AbsolutePath;
        var body = await new StreamReader(context.Request.InputStream).ReadToEndAsync();
        var reply = path switch
        {
            "/api/orders/7" => $$"""{"id":7,"name":"verbose={{context.Request.QueryString["verbose"]}}"}""",
            "/api/orders/create" => System.Text.Json.JsonSerializer.Serialize(body, AppJson.Default.String), // the body, as a JSON string
            "/api/orders/stream" => """[{"id":1,"name":"a"} ,{"id":2,"name":"b"}]""",
            "/api/orders/download" => "raw bytes",
            _ => "null",
        };
        context.Response.ContentType = path.EndsWith("download") ? "application/octet-stream" : "application/json";
        await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(reply));
        context.Response.Close();
    }
});

var orders = new ServiceCollection()
    .AddRemoteClients(_ => new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5199/") },
        json => json.TypeInfoResolverChain.Add(AppJson.Default))
    .BuildServiceProvider()
    .GetRequiredService<IOrders>();

Check(await orders.GetAsync(7, verbose: true) == new Order(7, "verbose=true"), "GET with a route value and a query");
Check(await orders.CreateAsync(new Order(1, "pen")) == """{"order":{"id":1,"name":"pen"}}""", "POST with a JSON body");
var items = new List<Order>();
await foreach (var item in orders.StreamAsync()) items.Add(item);
Check(items.SequenceEqual([new Order(1, "a"), new Order(2, "b")]), "IAsyncEnumerable<T>");
using (var stream = await orders.DownloadAsync())
    Check(await new StreamReader(stream).ReadToEndAsync() == "raw bytes", "Task<Stream>");
Console.WriteLine("NativeAOT smoke test passed.");
return 0;

static void Check(bool ok, string what)
{
    if (ok) return;
    Console.Error.WriteLine($"FAILED: {what}");
    Environment.Exit(1);
}

public record Order(int Id, string Name);

[Remote("api/orders")]
public interface IOrders
{
    [Remote(RemoteHttpMethod.Get, "{id}")] Task<Order> GetAsync(int id, bool verbose);
    [Remote("create")] Task<string> CreateAsync(Order order);
    [Remote("stream")] IAsyncEnumerable<Order> StreamAsync();
    [Remote("download")] Task<Stream> DownloadAsync();
}

// The app's own types; the generated request types bring their own metadata.
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Order))]
[JsonSerializable(typeof(string))]
internal partial class AppJson : JsonSerializerContext;
