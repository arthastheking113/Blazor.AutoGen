using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

public class TenantOrders : ITenantOrders
{
    public Task<string> GetAsync(string tenant, int id, bool verbose) => Task.FromResult($"{tenant}:{id}:{verbose}");
    public Task<string> PutAsync(string tenant, int id, Item item) => Task.FromResult($"{tenant}:{id}:{item.Name}x{item.Quantity}");
    public Task<bool> DeleteAsync(string tenant, int id) => Task.FromResult(id > 0);
    public Task<string> OnAsync(string tenant, DateOnly day, Shade shade, string note) => Task.FromResult($"{tenant}:{day:O}:{shade}:{note}");
    public Task<string> KeyAsync(string tenant, Guid? key) => Task.FromResult($"{tenant}:{key}");
    public Task<string> CaseAsync(string tenant, int id) => Task.FromResult($"{tenant}:{id}");
    public Task<string> SummaryAsync(string tenant) => Task.FromResult($"{tenant}:summary");
}

public class StreamingService : IStreamingService
{
    public static TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async IAsyncEnumerable<Item> ItemsAsync(int count, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        for (var i = 0; i < count; i++)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new Item("item" + i, i);
        }
    }

    public async IAsyncEnumerable<int> NumbersAsync(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            await Task.Yield();
            yield return i;
        }
    }

    public async IAsyncEnumerable<string> TagAsync(string tag)
    {
        await Task.Yield();
        yield return tag;
    }

    public async IAsyncEnumerable<int> UntilReleasedAsync()
    {
        yield return 1;
        await Release.Task;
        yield return 2;
    }

    public IAsyncEnumerable<int>? NullItemsAsync() => null;

    public async IAsyncEnumerable<int> RangeAsync(int count)
    {
        await Task.CompletedTask;
        for (var i = 0; i < count; i++) yield return i;
    }

    public async IAsyncEnumerable<int> FailsFirstAsync()
    {
        await Task.Yield(); // (not a timer: on a busy machine the endpoint's own of a second, after which it answers 200, could come first)
        throw new InvalidOperationException("no items for you");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    public static TaskCompletionSource LateStart = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async IAsyncEnumerable<int> LateStartAsync()
    {
        await LateStart.Task;
        yield return 1;
    }

    public static TaskCompletionSource TicksEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async IAsyncEnumerable<int> TicksAsync()
    {
        try
        {
            for (var i = 0; ; i++)
            {
                await Task.Delay(20);
                yield return i;
            }
        }
        finally { TicksEnded.TrySetResult(); }
    }

    public Task<Stream> DownloadAsync(string text) => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(text)));
    public ValueTask<Stream?> NothingAsync() => new((Stream?)null);
    public Task<RemoteFile> ExportAsync(string text, string name, string? type) =>
        Task.FromResult(new RemoteFile(new MemoryStream(Encoding.UTF8.GetBytes(text)), name, type));
    public ValueTask<RemoteFile?> FileAsync(string name) =>
        new(name == "none" ? null : new RemoteFile(new ForwardOnlyStream(Encoding.UTF8.GetBytes(name)), name + ".txt", "text/plain; charset=utf-8", name.Length));

    public async Task<string> UploadAsync(Stream content, string label) => $"{label}:{await new StreamReader(content).ReadToEndAsync()}";

    public async Task<string> ImportAsync(Stream content, IAsyncEnumerable<int> rows)
    {
        var sum = 0;
        await foreach (var row in rows) sum += row;
        return $"{await new StreamReader(content).ReadToEndAsync()}:{sum}";
    }

    public async Task<string> UploadOptionalAsync(string label, Stream? content) =>
        content is null ? $"{label}:none" : $"{label}:{await new StreamReader(content).ReadToEndAsync()}";

    public async Task<string> UploadFileAsync(string folder, IBrowserFile file, Item meta)
    {
        using var reader = new StreamReader(file.OpenReadStream(file.Size));
        return $"{folder}/{file.Name}:{file.ContentType}:{file.Size}:{file.LastModified:yyyy-MM-dd}:{meta.Name}:{await reader.ReadToEndAsync()}";
    }
}

/// <summary>A file as InputFile would hand it to a component.</summary>
public sealed class TestBrowserFile(string name, string contentType, string text) : IBrowserFile
{
    private readonly byte[] _bytes = Encoding.UTF8.GetBytes(text);
    public string Name => name;
    public DateTimeOffset LastModified => new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
    public long Size => _bytes.Length;
    public string ContentType => contentType;
    public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
        Size > maxAllowedSize ? throw new IOException("too big") : new MemoryStream(_bytes);
}

public sealed class ForwardOnlyStream(byte[] data) : MemoryStream(data)
{
    public override bool CanSeek => false;
}

public sealed class StreamingTests : IAsyncLifetime
{
    private WebApplication _app = null!;

    public async Task InitializeAsync() => _app = await StartAsync();

    public async Task DisposeAsync() => await _app.DisposeAsync();

    /// <summary>Both ways through the proxy: the fast path, and the filter path (a filter that only passes the call on).</summary>
    private IEnumerable<T> Clients<T>() where T : notnull
    {
        yield return _app.Client<T>();
        yield return _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter, PassThrough>()).GetRequiredService<T>();
    }

    private sealed class PassThrough : IRemoteCallFilter
    {
        public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next) => next(context);
    }

    // ---- Route parameters ----

    [Fact]
    public async Task Route_parameters_fill_the_path_and_the_rest_travels_as_before()
    {
        foreach (var orders in Clients<ITenantOrders>())
        {
            Assert.Equal("acme:5:True", await orders.GetAsync("acme", 5, verbose: true));
            Assert.Equal("acme:7:pen x2".Replace(" ", ""), await orders.PutAsync("acme", 7, new Item("pen", 2)));
            Assert.True(await orders.DeleteAsync("acme", 3));
            Assert.Equal("a b?&c:2026-12-01:Blue:hi", await orders.OnAsync("a b?&c", new DateOnly(2026, 12, 1), Shade.Blue, "hi"));
            var key = Guid.NewGuid();
            Assert.Equal($"acme:{key}", await orders.KeyAsync("acme", key));
            Assert.Equal("acme:9", await orders.CaseAsync("acme", 9));
        }
    }

    [Fact]
    public async Task Route_values_that_cant_be_a_segment_throw_before_sending()
    {
        var orders = _app.Client<ITenantOrders>();
        await Assert.ThrowsAsync<ArgumentException>(() => orders.GetAsync("", 1, false));
        await Assert.ThrowsAsync<ArgumentException>(() => orders.GetAsync("..", 1, false));
        await Assert.ThrowsAsync<ArgumentException>(() => orders.GetAsync("a/b", 1, false)); // ASP.NET Core can't decode %2F in a route value
        await Assert.ThrowsAsync<ArgumentException>(() => orders.KeyAsync("acme", null));
    }

    [Fact]
    public async Task A_route_value_that_cant_be_sent_faults_the_returned_task_after_the_filters_ran()
    {
        foreach (var service in Clients<ITenantOrders>())
        {
            var task = service.GetAsync("a/b", 1, false); // doesn't throw here
            await Assert.ThrowsAsync<ArgumentException>(() => task);
        }
        foreach (var service in Clients<IStreamingService>())
        {
            var items = service.TagAsync(".."); // nor here: when enumeration starts
            await Assert.ThrowsAsync<ArgumentException>(async () => { await foreach (var _ in items) { } });
        }

        // A filter sees the call, and may fix the value.
        var fixing = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new Change("tenant", "acme"))).GetRequiredService<ITenantOrders>();
        Assert.Equal("acme:1:False", await fixing.GetAsync("a/b", 1, false));
        var tags = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new Change("tag", "ok"))).GetRequiredService<IStreamingService>();
        var seen = new List<string>();
        await foreach (var tag in tags.TagAsync("..")) seen.Add(tag);
        Assert.Equal(["ok"], seen);

        // A filter that extends the URI it got (the route template, while the value is bad) still gets the real path.
        var extending = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new Extend())).GetRequiredService<ITenantOrders>();
        await Assert.ThrowsAsync<ArgumentException>(() => extending.GetAsync("a/b", 1, false));
        var fixedAndExtended = _app.ClientServices(s =>
        {
            s.AddSingleton<IRemoteCallFilter>(new Change("tenant", "acme"));
            s.AddSingleton<IRemoteCallFilter>(new Extend());
        }).GetRequiredService<ITenantOrders>();
        Assert.Equal("acme:1:False", await fixedAndExtended.GetAsync("a/b", 1, false));

        // Nor does one that rewrites it some other way (here: an absolute path): the template never goes out.
        var prefixing = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new Prefix())).GetRequiredService<ITenantOrders>();
        await Assert.ThrowsAsync<ArgumentException>(() => prefixing.GetAsync("a/b", 1, false));
        var fixedAndPrefixed = _app.ClientServices(s =>
        {
            s.AddSingleton<IRemoteCallFilter>(new Change("tenant", "acme"));
            s.AddSingleton<IRemoteCallFilter>(new Prefix());
        }).GetRequiredService<ITenantOrders>();
        Assert.Equal("acme:1:False", await fixedAndPrefixed.GetAsync("a/b", 1, false));

        // Nor one that escapes it on the way ({tenant} as %7Btenant%7D in an absolute URI).
        var absolute = _app.ClientServices(s =>
        {
            s.AddSingleton<IRemoteCallFilter>(new Change("tenant", "acme"));
            s.AddSingleton<IRemoteCallFilter>(new Absolute());
        }).GetRequiredService<ITenantOrders>();
        Assert.Equal("acme:1:False", await absolute.GetAsync("a/b", 1, false));
    }

    // Makes the URI it gets absolute, which escapes '{' and '}'.
    private sealed class Absolute : IRemoteCallFilter
    {
        public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            context.Request.RequestUri = new Uri(new Uri(new Uri("http://localhost/"), context.Request.RequestUri!).AbsoluteUri);
            return next(context);
        }
    }

    // Makes the URI it gets an absolute path.
    private sealed class Prefix : IRemoteCallFilter
    {
        public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            context.Request.RequestUri = new Uri("/" + context.Request.RequestUri!.OriginalString, UriKind.Relative);
            return next(context);
        }
    }

    // Appends a query value of its own to whatever URI it gets; the generated query comes after it.
    private sealed class Extend : IRemoteCallFilter
    {
        public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            context.Request.RequestUri = new Uri(context.Request.RequestUri!.OriginalString + "?trace=1", UriKind.Relative);
            return next(context);
        }
    }

    [Theory]
    [InlineData("/api/tenants/acme/orders/5?verbose=true", HttpStatusCode.OK)]
    [InlineData("/api/tenants/acme/orders/x?verbose=true", HttpStatusCode.BadRequest)] // not a number: 400 with the reason
    [InlineData("/api/tenants/acme/orders/keys/not-a-guid", HttpStatusCode.NotFound)]  // the route's :guid constraint
    public async Task Route_values_are_parsed_on_the_server(string uri, HttpStatusCode status)
    {
        var response = await _app.GetTestClient().GetAsync(uri);
        Assert.Equal(status, response.StatusCode);
        if (status == HttpStatusCode.BadRequest)
            Assert.Contains("Route value 'id' must be a valid number.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_filter_that_changes_a_route_argument_changes_the_path()
    {
        var orders = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new Change("id", 42))).GetRequiredService<ITenantOrders>();
        Assert.Equal("acme:42:False", await orders.GetAsync("acme", 1, false));
    }

    private sealed class Change(string name, object value) : IRemoteCallFilter
    {
        public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            context[name] = value;
            return next(context);
        }
    }

    // ---- IAsyncEnumerable<T> ----

    [Fact]
    public async Task Async_enumerables_stream_their_items()
    {
        foreach (var service in Clients<IStreamingService>())
        {
            var items = new List<Item>();
            await foreach (var item in service.ItemsAsync(3)) items.Add(item);
            Assert.Equal([new Item("item0", 0), new Item("item1", 1), new Item("item2", 2)], items);

            var numbers = new List<int>();
            await foreach (var n in service.NumbersAsync(4)) numbers.Add(n);
            Assert.Equal([1, 2, 3, 4], numbers);

            await foreach (var _ in service.NullItemsAsync()!) Assert.Fail("a null sequence arrives empty");
        }
    }

    [Fact]
    public async Task A_producer_that_never_waits_is_flushed_in_pieces_and_still_reads_back()
    {
        // ~600 KB of numbers written without a pause: flushed every 16 KB, a space between pieces.
        foreach (var service in Clients<IStreamingService>())
        {
            var expected = 0;
            await foreach (var n in service.RangeAsync(100_000)) Assert.Equal(expected++, n);
            Assert.Equal(100_000, expected);
        }
    }

    [Fact]
    public async Task A_producer_that_fails_before_its_first_item_is_a_500()
    {
        foreach (var service in Clients<IStreamingService>())
        {
            var error = await Assert.ThrowsAsync<HttpRequestException>(async () => { await foreach (var _ in service.FailsFirstAsync()) { } });
            Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
        }
    }

    [Fact]
    public async Task A_producer_slow_to_start_gets_its_headers_after_a_second()
    {
        StreamingService.LateStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/stream/LateStartAsync") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        // The producer hasn't yielded anything, yet the 200 and its headers arrive. (The wait only ends a hang: a busy CI
        // runner once took more than 10 seconds to run the endpoint's one-second timer.)
        using var response = await _app.GetTestClient().SendAsync(request, HttpCompletionOption.ResponseHeadersRead).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        StreamingService.LateStart.SetResult();
        Assert.Equal("[1]", (await response.Content.ReadAsStringAsync()).Replace(" ", ""));
    }

    [Fact]
    public async Task Item_responses_a_filter_drops_are_disposed()
    {
        var retry = new Retry();
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(retry)).GetRequiredService<IStreamingService>();
        var items = new List<Item>();
        await foreach (var item in service.ItemsAsync(2)) items.Add(item);
        Assert.Equal(2, items.Count);
        // The first attempt's items were never read; their response went with the call.
        await Assert.ThrowsAnyAsync<ObjectDisposedException>(async () =>
        {
            await foreach (var _ in (IAsyncEnumerable<Item>)retry.Dropped!) { }
        });
    }

    [Fact]
    public async Task A_filter_that_returns_null_items_gives_an_empty_sequence()
    {
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter, ReturnsNull>()).GetRequiredService<IStreamingService>();
        await foreach (var _ in service.ItemsAsync(2)) Assert.Fail("null from a filter arrives empty");
    }

    private sealed class ReturnsNull : IRemoteCallFilter
    {
        public Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next) => Task.FromResult<object?>(null);
    }

    [Fact]
    public async Task Stream_responses_a_filter_drops_are_disposed()
    {
        var retry = new Retry();
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(retry)).GetRequiredService<IStreamingService>();
        await using var stream = await service.DownloadAsync("hello");
        Assert.Equal("hello", await new StreamReader(stream).ReadToEndAsync());
        // The first attempt's stream was never read; its response went with the call (TestHost reports that as aborted).
        var error = await Assert.ThrowsAnyAsync<Exception>(() => ((Stream)retry.Dropped!).ReadAsync(new byte[1]).AsTask());
        Assert.True(error is ObjectDisposedException or IOException, error.ToString());
    }

    [Fact]
    public async Task A_stream_a_filter_wraps_keeps_its_response()
    {
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter, RetryAndWrap>()).GetRequiredService<IStreamingService>();
        await using var stream = await service.DownloadAsync("hello");
        // After a retry there's no telling which response the wrapper reads: all of them go with the stream.
        Assert.Equal("OwningStream", stream.GetType().Name);
        Assert.Equal("hello", await new StreamReader(stream).ReadToEndAsync());
    }

    [Fact]
    public async Task A_stream_a_filter_wraps_from_an_earlier_attempt_still_reads()
    {
        var filter = new WrapFirst();
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(filter)).GetRequiredService<IStreamingService>();
        var stream = await service.DownloadAsync("hello");
        Assert.Equal("hello", await new StreamReader(stream).ReadToEndAsync());
        await stream.DisposeAsync();
        // Disposing the stream disposed the responses too, the unread retry's included.
        var error = await Assert.ThrowsAnyAsync<Exception>(() => filter.Second!.ReadAsync(new byte[1]).AsTask());
        Assert.True(error is ObjectDisposedException or IOException, error.ToString());
    }

    [Fact]
    public async Task A_stream_a_filter_wraps_without_a_retry_is_the_filters_own()
    {
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter, Wrap>()).GetRequiredService<IStreamingService>();
        await using var stream = await service.DownloadAsync("hello");
        Assert.IsType<BufferedStream>(stream);
        Assert.Equal("hello", await new StreamReader(stream).ReadToEndAsync());
    }

    private sealed class WrapFirst : IRemoteCallFilter
    {
        public Stream? Second;

        public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            var first = (Stream)(await next(context))!;
            Second = (Stream)(await next(context))!;
            return new BufferedStream(first);
        }
    }

    private sealed class Wrap : IRemoteCallFilter
    {
        public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next) =>
            new BufferedStream((Stream)(await next(context))!);
    }

    private sealed class RetryAndWrap : IRemoteCallFilter
    {
        public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            await next(context); // dropped: its response is disposed
            return new BufferedStream((Stream)(await next(context))!);
        }
    }

    private sealed class Retry : IRemoteCallFilter
    {
        public object? Dropped;

        public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            Dropped = await next(context);
            return await next(context);
        }
    }

    [Fact]
    public async Task Items_arrive_before_the_server_has_produced_them_all()
    {
        StreamingService.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var items = _app.Client<IStreamingService>().UntilReleasedAsync().GetAsyncEnumerator();
        // The server holds item 2 back until item 1 has reached the client: a buffered response would never get here.
        Assert.True(await items.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, items.Current);
        StreamingService.Release.SetResult();
        Assert.True(await items.MoveNextAsync());
        Assert.Equal(2, items.Current);
        Assert.False(await items.MoveNextAsync());
    }

    [Fact]
    public async Task A_producer_is_disposed_when_the_client_goes_away_mid_stream()
    {
        // The client leaves while the producer makes its next item: the server's flush fails, and the producer must still
        // be disposed (its finally run), not left running, which async iterators refuse to be disposed in.
        StreamingService.TicksEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var seen = 0;
        await foreach (var _ in _app.Client<IStreamingService>().TicksAsync())
            if (++seen == 3) break;
        await StreamingService.TicksEnded.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Nothing_is_sent_until_enumeration_starts()
    {
        var calls = 0;
        var service = _app.ClientServices(httpClient: _ => new HttpClient(new Counting(() => calls++, _app.GetTestServer().CreateHandler())) { BaseAddress = new Uri("http://localhost/") })
            .GetRequiredService<IStreamingService>();
        var items = service.ItemsAsync(2);
        Assert.Equal(0, calls);
        await foreach (var _ in items) { }
        Assert.Equal(1, calls);
    }

    private sealed class Counting(Action onSend, HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            onSend();
            return base.SendAsync(request, cancellationToken);
        }
    }

    // ---- Stream results ----

    [Fact]
    public async Task Stream_results_are_the_response_body()
    {
        foreach (var service in Clients<IStreamingService>())
        {
            await using (var stream = await service.DownloadAsync("héllo"))
                Assert.Equal("héllo", await new StreamReader(stream).ReadToEndAsync());
            Assert.Null(await service.NothingAsync());
        }

        var raw = await _app.GetTestClient().PostAsync("/api/stream/DownloadAsync", new StringContent("""{"text":"x"}""", Encoding.UTF8, "application/json"));
        Assert.Equal("application/octet-stream", raw.Content.Headers.ContentType?.MediaType);
        Assert.Equal(1, raw.Content.Headers.ContentLength);
    }

    // ---- File results ----

    [Fact]
    public async Task File_results_carry_their_name_media_type_and_length()
    {
        foreach (var service in Clients<IStreamingService>())
        {
            await using (var file = await service.ExportAsync("a,b", "résumé 2026.csv", "text/csv"))
            {
                Assert.Equal("résumé 2026.csv", file.FileName);
                Assert.Equal("text/csv", file.ContentType);
                Assert.Equal(3, file.Length);
                Assert.Equal("a,b", await new StreamReader(file.Content).ReadToEndAsync());
            }
            await using (var file = await service.ExportAsync("x", "", null))
            {
                Assert.Null(file.FileName);
                Assert.Equal("application/octet-stream", file.ContentType);
            }
            // Any media type is the answer to a file, HTML too (the client's "got HTML, not JSON" check doesn't apply).
            await using (var file = await service.ExportAsync("<b>hi</b>", "page.html", "text/html"))
            {
                Assert.Equal("text/html", file.ContentType);
                Assert.Equal("<b>hi</b>", await new StreamReader(file.Content).ReadToEndAsync());
            }
            await using (var file = await service.ExportAsync("x", "../../etc/evil.txt", null))
                Assert.Equal("evil.txt", file.FileName); // a name, never a path
            // GET with a route value; a stream that can't seek, with its length given.
            await using (var file = (await service.FileAsync("notes"))!)
            {
                Assert.Equal("notes.txt", file.FileName);
                Assert.Equal("text/plain; charset=utf-8", file.ContentType);
                Assert.Equal(5, file.Length);
                Assert.Equal("notes", await new StreamReader(file.Content).ReadToEndAsync());
            }
            Assert.Null(await service.FileAsync("none"));
        }

        var raw = await _app.GetTestClient().GetAsync("/api/stream/files/r%C3%A9sum%C3%A9");
        var disposition = raw.Content.Headers.ContentDisposition!;
        Assert.Equal("attachment", disposition.DispositionType);
        Assert.Equal("résumé.txt", disposition.FileNameStar);
        Assert.NotNull(disposition.FileName); // an ASCII fallback for clients that don't read filename*
        Assert.Equal("nosniff", Assert.Single(raw.Headers.GetValues("X-Content-Type-Options")));
        // A client on another origin can read the file name.
        Assert.Equal("Content-Disposition", Assert.Single(raw.Headers.GetValues("Access-Control-Expose-Headers")));
        // HTML from the service, with no name: still an attachment, never rendered as the app's own page.
        var html = await _app.GetTestClient().PostAsync("/api/stream/ExportAsync", new StringContent(
            """{"text":"<script>alert(1)</script>","name":"","type":"text/html"}""", Encoding.UTF8, "application/json"));
        Assert.Equal("attachment", html.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("nosniff", Assert.Single(html.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal(HttpStatusCode.NoContent, (await _app.GetTestClient().GetAsync("/api/stream/files/none")).StatusCode);
    }

    [Fact]
    public async Task A_file_with_a_media_type_that_doesnt_parse_goes_out_as_octet_stream()
    {
        await using var file = await _app.Client<IStreamingService>().ExportAsync("x", "a.bin", "not a media type");
        Assert.Equal("application/octet-stream", file.ContentType);
        Assert.Throws<ArgumentOutOfRangeException>(() => new RemoteFile(Stream.Null, length: -1));
    }

    [Fact]
    public async Task A_login_or_fallback_page_is_no_file()
    {
        // HTML without the Content-Disposition every RemoteFile response has: the request didn't reach its endpoint.
        var service = _app.ClientServices(httpClient: _ => new HttpClient(new HtmlPage()) { BaseAddress = new Uri("http://localhost/") })
            .GetRequiredService<IStreamingService>();
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => service.ExportAsync("x", "a.txt", null));
        Assert.Contains("text/html", error.Message);
    }

    private sealed class HtmlPage : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>sign in</html>", Encoding.UTF8, "text/html") });
    }

    [Fact]
    public async Task A_file_a_filter_wraps_after_a_retry_keeps_its_responses()
    {
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter, RetryAndWrapFile>()).GetRequiredService<IStreamingService>();
        await using var file = await service.ExportAsync("hello", "h.txt", "text/plain");
        Assert.Equal("OwningStream", file.Content.GetType().Name);
        Assert.Equal("h.txt", file.FileName);
        Assert.Equal("hello", await new StreamReader(file.Content).ReadToEndAsync());
    }

    private sealed class RetryAndWrapFile : IRemoteCallFilter
    {
        public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
        {
            await next(context); // dropped
            var file = (RemoteFile)(await next(context))!;
            return new RemoteFile(new BufferedStream(file.Content), file.FileName, file.ContentType, file.Length);
        }
    }

    // ---- Uploads ----

    [Fact]
    public async Task Streams_and_browser_files_upload_as_multipart()
    {
        foreach (var service in Clients<IStreamingService>())
        {
            var data = new MemoryStream("data"u8.ToArray());
            Assert.Equal("label:data", await service.UploadAsync(data, "label"));
            Assert.True(data.CanRead, "the caller's stream stays open, as in-process");
            Assert.Equal("x:none", await service.UploadOptionalAsync("x", null));
            Assert.Equal("x:y", await service.UploadOptionalAsync("x", new MemoryStream("y"u8.ToArray())));
            Assert.Equal("docs/résumé.txt:text/plain:4:2026-11-30:meta:text",
                await service.UploadFileAsync("docs", new TestBrowserFile("résumé.txt", "text/plain", "text"), new Item("meta", 1)));
        }
    }

    [Fact]
    public async Task A_resent_upload_rewinds_a_seekable_stream_and_refuses_one_that_cant_seek()
    {
        // The handler reads the body once before sending it, as a redirect or an auth challenge would.
        var service = _app.ClientServices(httpClient: _ => Blazor.AutoGen.Tests.Clients.Over(_app, new ReadFirst())).GetRequiredService<IStreamingService>();
        var seekable = new MemoryStream("xxdata"u8.ToArray()) { Position = 2 };
        Assert.Equal("label:data", await service.UploadAsync(seekable, "label"));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => service.UploadAsync(new ForwardOnly("data"u8.ToArray()), "label"));
        Assert.Contains("already sent", error.ToString());
    }

    [Fact]
    public async Task An_upload_can_carry_a_stream_of_items()
    {
        static async IAsyncEnumerable<int> Rows() { yield return 1; await Task.Yield(); yield return 2; }
        foreach (var service in Clients<IStreamingService>())
            Assert.Equal("data:3", await service.ImportAsync(new MemoryStream("data"u8.ToArray()), Rows()));
    }

    [Fact]
    public async Task A_file_name_with_control_characters_is_sent_without_them()
    {
        await using var file = await _app.Client<IStreamingService>().ExportAsync("x", "a\r\nb\t.txt", null);
        Assert.Equal("ab.txt", file.FileName);
    }

    // "./" keeps "{tenant}:summary" a relative path; a filter that makes the URI absolute drops it, and the changed
    // route value still goes out.
    [Fact]
    public async Task A_colon_route_is_rebuilt_after_a_filter_makes_the_uri_absolute()
    {
        Assert.Equal("acme:summary", await _app.ClientServices().GetRequiredService<ITenantOrders>().SummaryAsync("acme"));
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new LambdaFilter((c, next) =>
        {
            c["tenant"] = "zeta";
            c.Request.RequestUri = new Uri(new Uri("http://localhost/"), c.Request.RequestUri!);
            return next(c);
        }))).GetRequiredService<ITenantOrders>();
        Assert.Equal("zeta:summary", await service.SummaryAsync("acme"));
    }
    [Fact]
    public async Task A_filter_that_changes_a_route_value_and_the_uri_sends_both()
    {
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new LambdaFilter((c, next) =>
        {
            c["id"] = 7;
            c.Request.RequestUri = new Uri(c.Request.RequestUri!.OriginalString + "?extra=1", UriKind.Relative);
            return next(c);
        }))).GetRequiredService<ITenantOrders>();
        Assert.Equal("acme:7:True", await service.GetAsync("acme", 5, true));
    }

    [Fact]
    public async Task A_filter_retry_resends_a_seekable_stream_and_refuses_one_that_cant_seek()
    {
        // The filter sends twice and keeps the second answer: the server must get the whole body both times.
        var service = _app.ClientServices(s => s.AddSingleton<IRemoteCallFilter>(new LambdaFilter(async (c, next) =>
        {
            await next(c);
            return await next(c);
        }))).GetRequiredService<IStreamingService>();
        var seekable = new MemoryStream("xxdata"u8.ToArray()) { Position = 2 };
        Assert.Equal("label:data", await service.UploadAsync(seekable, "label"));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => service.UploadAsync(new ForwardOnly("data"u8.ToArray()), "label"));
        Assert.Contains("already sent", error.ToString());
    }

    private sealed class ReadFirst : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await request.Content!.CopyToAsync(Stream.Null, cancellationToken);
            return await base.SendAsync(request, cancellationToken);
        }
    }

    private sealed class ForwardOnly(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    [Fact]
    public async Task Uploads_without_the_client_header_are_refused()
    {
        // A form on another site can post multipart/form-data with the user's cookies, but can't add a custom header.
        var form = new MultipartFormDataContent
        {
            { new StringContent("""{"label":"x"}"""), "json" },
            { new StreamContent(new MemoryStream("data"u8.ToArray())), "content", "content" },
        };
        var http = _app.GetTestClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync("/api/stream/UploadAsync", form)).StatusCode);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/stream/UploadAsync")
        {
            Content = new MultipartFormDataContent { { new StringContent("""{"label":"x"}"""), "json" } },
        };
        request.Headers.Add("X-Blazor-AutoGen", "1");
        var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("File 'content' is missing.", await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await http.PostAsync("/api/stream/UploadAsync", new StringContent("""{"label":"x"}""", Encoding.UTF8, "application/json"))).StatusCode);
    }

    // ---- Source-generated JSON only (NativeAOT, or reflection turned off) ----

    [Fact]
    public async Task Calls_work_with_only_source_generated_metadata()
    {
        // TypeInfoResolver set, so no reflection-based fallback: every type must come from WireContext or the generated
        // request metadata, as in a NativeAOT app.
        static void SourceGenerated(System.Text.Json.JsonSerializerOptions o) => o.TypeInfoResolver = WireContext.Default;
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(o => SourceGenerated(o.Json)));
        var calculator = app.Client<ICalculator>(json: SourceGenerated);
        Assert.Equal(5, await calculator.AddAsync(2, 3));
        Assert.Equal(new Person("Ada", 36), await calculator.FindAsync("ada"));
        Assert.Equal("hi", await calculator.EchoAsync("hi"));
    }
}
