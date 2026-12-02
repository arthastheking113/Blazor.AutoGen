using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

/// <summary>AddRemoteServices(o => o.CompressResponses = true): Brotli or gzip for large responses, only when the client asks.</summary>
public class CompressionTests
{
    /// <summary>Asks for compression and decompresses, like a browser (or HttpClientHandler.AutomaticDecompression).</summary>
    private sealed class Decompressing(string acceptEncoding) : DelegatingHandler
    {
        public readonly List<(string? Encoding, long? Length, string Vary)> Seen = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (acceptEncoding.Length > 0) request.Headers.TryAddWithoutValidation("Accept-Encoding", acceptEncoding);
            var response = await base.SendAsync(request, cancellationToken);
            var encoding = response.Content.Headers.ContentEncoding.SingleOrDefault();
            lock (Seen) Seen.Add((encoding, response.Content.Headers.ContentLength, string.Join(",", response.Headers.Vary)));
            if (encoding is null) return response;

            var compressed = await response.Content.ReadAsStreamAsync(cancellationToken);
            Stream reader = encoding == "br" ? new BrotliStream(compressed, CompressionMode.Decompress) : new GZipStream(compressed, CompressionMode.Decompress);
            var content = new StreamContent(reader);
            content.Headers.ContentType = response.Content.Headers.ContentType;
            response.Content = content;
            return response;
        }
    }

    private static Task<WebApplication> StartCompressedAsync(Action<WebApplication>? pipeline = null, Action<WebApplicationBuilder>? configure = null) =>
        StartAsync(b => { configure?.Invoke(b); b.Services.AddRemoteServices(o => o.CompressResponses = true); }, pipeline: pipeline);

    private static readonly int[] Ids = Enumerable.Range(1, 60).ToArray();

    private static Task<Page<Order>> Search(WebApplication app, DelegatingHandler handler) =>
        app.ClientServices(httpClient: _ => Clients.Over(app, handler)).GetRequiredService<IAdvancedService>()
            .SearchAsync("x", Status.Active, Ids, new() { ["k"] = "v" });

    [Theory]
    [InlineData("br", "br")]
    [InlineData("gzip, deflate, br", "br")]       // Brotli preferred whatever the order
    [InlineData("gzip, deflate", "gzip")]
    [InlineData("br;q=0, gzip", "gzip")]          // q=0 means "not this one"
    [InlineData("GZIP;q=0.5", "gzip")]
    [InlineData("gzip;q=0", null)]
    [InlineData("deflate", null)]
    [InlineData("", null)]                        // a client that doesn't ask gets plain JSON
    public async Task Large_responses_use_the_best_encoding_the_client_accepts(string acceptEncoding, string? expected)
    {
        await using var app = await StartCompressedAsync();
        var handler = new Decompressing(acceptEncoding);

        var page = await Search(app, handler);

        Assert.Equal(60, page.Total);
        Assert.Equal(Ids, page.Items.Select(o => o.Id.ToByteArray()[0] | o.Id.ToByteArray()[1] << 8));
        var (encoding, length, vary) = Assert.Single(handler.Seen);
        Assert.Equal(expected, encoding);
        Assert.Equal("Accept-Encoding", vary);
        Assert.NotNull(length);
    }

    [Fact]
    public async Task Compression_makes_a_large_response_much_smaller()
    {
        await using var app = await StartCompressedAsync();
        var plain = new Decompressing("");
        var brotli = new Decompressing("br");

        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(await Search(app, plain)), System.Text.Json.JsonSerializer.Serialize(await Search(app, brotli)));

        var plainLength = plain.Seen.Single().Length!.Value;
        var brotliLength = brotli.Seen.Single().Length!.Value;
        Assert.True(plainLength > 10_000, $"plain {plainLength}");
        Assert.True(brotliLength * 4 < plainLength, $"plain {plainLength}, br {brotliLength}");
    }

    [Fact]
    public async Task Responses_under_1_KB_are_sent_as_they_are()
    {
        await using var app = await StartCompressedAsync();
        var handler = new Decompressing("br, gzip");
        Assert.Equal(5, await app.ClientServices(httpClient: _ => Clients.Over(app, handler)).GetRequiredService<ICalculator>().AddAsync(2, 3));
        Assert.Equal(((string?)null, (long?)1, "Accept-Encoding"), handler.Seen.Single());
    }

    [Fact]
    public async Task GET_endpoints_are_compressed_too()
    {
        await using var app = await StartCompressedAsync();
        var handler = new Decompressing("gzip");
        var ids = Enumerable.Range(1, 400).ToArray();
        var result = await app.ClientServices(httpClient: _ => Clients.Over(app, handler)).GetRequiredService<IItemsService>()
            .CollectionsAsync(ids, [], [], []);
        Assert.Equal(ids, result.Ids);
        Assert.Equal("gzip", handler.Seen.Single().Encoding);
    }

    // Random CJK text stays raw UTF-8 on the wire (relaxed escaping), and nearly every byte is >= 0x80, which gzip's fast
    // level codes in 9 bits: the output is larger than the input, close to the pooled buffer's size bound. (Base64 wouldn't
    // do: its 64 symbols compress by a quarter.) .NET 8's zlib still finds a little to compress; zlib-ng (.NET 9+) doesn't.
    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    public async Task Incompressible_responses_round_trip(string encoding)
    {
        await using var app = await StartCompressedAsync();
        var handler = new Decompressing(encoding);
        var random = new Random(7);
        var text = string.Create(100_000, random, (chars, r) => { for (var i = 0; i < chars.Length; i++) chars[i] = (char)r.Next(0x4E00, 0xA000); });

        var echoed = await app.ClientServices(httpClient: _ => Clients.Over(app, handler)).GetRequiredService<IAdvancedService>().EchoNullAsync(text);

        Assert.Equal(text, echoed);
        var seen = handler.Seen.Single();
        Assert.Equal(encoding, seen.Encoding);
        if (encoding == "gzip" && Environment.Version.Major >= 9) Assert.True(seen.Length > Encoding.UTF8.GetByteCount(text), $"gzip output {seen.Length} should exceed the input");
    }

    [Fact]
    public async Task It_is_off_by_default()
    {
        await using var app = await StartAsync();
        var handler = new Decompressing("br, gzip");
        Assert.Equal(60, (await Search(app, handler)).Total);
        Assert.Equal((null, ""), (handler.Seen.Single().Encoding, handler.Seen.Single().Vary));
    }

    [Fact]
    public async Task Raw_compressed_bytes_decode_to_the_same_JSON_with_the_same_content_type()
    {
        await using var app = await StartCompressedAsync();
        var body = $$"""{"text":"x","status":0,"ids":[{{string.Join(",", Ids)}}],"tags":{},"page":1}""";

        async Task<(byte[] Bytes, HttpContentHeaders Headers)> Post(string? acceptEncoding)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/_remote/TestClient.IAdvancedService/SearchAsync")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            if (acceptEncoding is not null) request.Headers.Add("Accept-Encoding", acceptEncoding);
            var response = await app.GetTestClient().SendAsync(request); // TestServer's client doesn't decompress
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadAsByteArrayAsync(), response.Content.Headers);
        }

        var plain = await Post(null);
        var brotli = await Post("br");
        using var decoded = new MemoryStream();
        await new BrotliStream(new MemoryStream(brotli.Bytes), CompressionMode.Decompress).CopyToAsync(decoded);

        Assert.Equal(Encoding.UTF8.GetString(plain.Bytes), Encoding.UTF8.GetString(decoded.ToArray()));
        Assert.Equal("application/json; charset=utf-8", brotli.Headers.ContentType!.ToString());
        Assert.Equal(brotli.Bytes.Length, brotli.Headers.ContentLength);
    }

    [Fact]
    public async Task Compressed_responses_work_through_the_filter_pipeline()
    {
        await using var app = await StartCompressedAsync();
        var handler = new Decompressing("br");
        var filtered = 0;
        var client = app.ClientServices(
            s => s.AddSingleton<IRemoteCallFilter>(new LambdaFilter((context, next) => { Interlocked.Increment(ref filtered); return next(context); })),
            httpClient: _ => Clients.Over(app, handler));

        Assert.Equal(60, (await client.GetRequiredService<IAdvancedService>().SearchAsync("x", null, Ids, [])).Total);
        Assert.Equal(1, filtered);
        Assert.Equal("br", handler.Seen.Single().Encoding);
    }

    [Fact]
    public async Task Compression_works_with_custom_wire_JSON_options_on_both_sides()
    {
        static void SkipNulls(System.Text.Json.JsonSerializerOptions o) =>
            o.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(o => { SkipNulls(o.Json); o.CompressResponses = true; }));
        var handler = new Decompressing("gzip");
        var client = app.ClientServices(httpClient: _ => Clients.Over(app, handler), json: SkipNulls);

        var page = await client.GetRequiredService<IAdvancedService>().SearchAsync(null, null, Ids, []);
        Assert.Equal(60, page.Total);
        Assert.Equal("gzip", handler.Seen.Single().Encoding);

        // The nulls really are left out of the compressed body.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/_remote/TestClient.IAdvancedService/SearchAsync")
        {
            Content = new StringContent($$"""{"ids":[{{string.Join(",", Ids)}}],"tags":{},"page":1}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Accept-Encoding", "gzip");
        var raw = await app.GetTestClient().SendAsync(request);
        using var json = new StreamReader(new GZipStream(await raw.Content.ReadAsStreamAsync(), CompressionMode.Decompress));
        Assert.DoesNotContain("null", await json.ReadToEndAsync());
    }

    [Fact]
    public async Task An_app_that_also_uses_UseResponseCompression_does_not_compress_twice()
    {
        await using var app = await StartCompressedAsync(
            pipeline: a => a.UseResponseCompression(),
            configure: b => b.Services.AddResponseCompression());
        var handler = new Decompressing("br");

        Assert.Equal(60, (await Search(app, handler)).Total); // decoding once gives valid JSON
        Assert.Equal("br", handler.Seen.Single().Encoding);
    }
}
