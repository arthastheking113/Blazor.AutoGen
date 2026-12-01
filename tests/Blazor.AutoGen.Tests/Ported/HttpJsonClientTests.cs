// Scenarios ported from dotnet/runtime, src/libraries/System.Net.Http.Json/tests/FunctionalTests:
//   HttpContentJsonExtensionsTests.cs, JsonContentTests.cs, HttpClientJsonExtensionsTests.cs (Person test data from TestClasses.cs)
// Here a stub handler plays the server, so every response shape from those tests is fed to the generated proxy.
// Original tests: Licensed to the .NET Foundation under one or more agreements. The .NET Foundation licenses them under
// the MIT license. See THIRD-PARTY-NOTICES.md.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;

namespace Blazor.AutoGen.Tests.Ported;

public class HttpJsonClientTests
{
    // TestClasses.Person.Create(): the exact values (including escaped non-ASCII) from the runtime tests.
    private const string PersonJson = """{"name":"R. Daneel Olivaw","age":19230}""";
    private static readonly Person Daneel = new("R. Daneel Olivaw", 19230);

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Seen { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (Seen) Seen.Add((request, body));
            return await respond(request, cancellationToken);
        }
    }

    private static HttpResponseMessage Respond(HttpStatusCode status, byte[] body, string? contentType)
    {
        var content = new ByteArrayContent(body);
        if (contentType is not null) content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        return new HttpResponseMessage(status) { Content = content };
    }

    private static T Proxy<T>(StubHandler handler, Action<HttpClient>? configure = null) where T : notnull
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://stub/") };
        configure?.Invoke(http);
        return new ServiceCollection().AddTestClients(_ => http).BuildServiceProvider().GetRequiredService<T>();
    }

    private static ICalculator Calculator(HttpStatusCode status, byte[] body, string? contentType) =>
        Proxy<ICalculator>(new StubHandler((_, _) => Task.FromResult(Respond(status, body, contentType))));

    // HttpClientJsonExtensionsTests.TestPostAsJsonAsync: POST, exact content type, web-default body, strict numbers.
    [Fact]
    public async Task Requests_are_POST_application_json_utf8_with_web_defaults()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Respond(HttpStatusCode.OK, "5"u8.ToArray(), "application/json")));
        await Proxy<ICalculator>(handler).AddAsync(2, 3);

        var (request, body) = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("application/json; charset=utf-8", request.Content!.Headers.ContentType!.ToString());
        Assert.Equal("""{"a":2,"b":3}""", body); // camelCase, numbers not quoted (readable with Strict number handling)
        JsonSerializer.Deserialize<Dictionary<string, int>>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web) { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict });
    }

    // HttpContentJsonExtensionsTests.TestVariousMediaTypes: the response media type is not checked, only the charset.
    [Theory]
    [InlineData("application/json")]
    [InlineData("Application/Json")]
    [InlineData("application/foo+json")]
    [InlineData("application/foo+Json")]
    [InlineData("appLiCaTiOn/a+JsOn")]
    [InlineData("application/json-custom")]
    [InlineData("asdf/ghjk")]
    public async Task Any_response_media_type_with_a_json_body_is_read(string mediaType)
    {
        var person = await Calculator(HttpStatusCode.OK, Encoding.UTF8.GetBytes(PersonJson), $"{mediaType}; charset=\"utf-8\"").FindAsync("x");
        Assert.Equal(Daneel, person);
    }

    // Not ported: an HTML page with 200 (a login page, a SPA fallback) means the call never reached its endpoint.
    [Fact]
    public async Task An_HTML_page_is_reported_as_a_missed_endpoint_not_a_JSON_error()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            Calculator(HttpStatusCode.OK, "<!DOCTYPE html><html></html>"u8.ToArray(), "text/html; charset=utf-8").FindAsync("x").AsTask());
        Assert.Equal(HttpStatusCode.OK, error.StatusCode);
        Assert.Contains("TestClient.ICalculator.FindAsync got 200 OK with text/html, not JSON", error.Message);
        Assert.Contains("MapRemoteServices()", error.Message);
    }

    // A method without a result would otherwise treat the page as success and silently do nothing.
    [Fact]
    public async Task An_HTML_page_fails_a_call_without_a_result_too()
    {
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            Calculator(HttpStatusCode.OK, "<!DOCTYPE html><html></html>"u8.ToArray(), "text/html").ResetAsync());
        Assert.Contains("TestClient.ICalculator.ResetAsync got 200 OK with text/html, not JSON", error.Message);
    }

    // A problem details body the client can't read still gives the status code. The problem type's metadata is generated,
    // so options from configureJson (a source-generated resolver without it) still read it.
    [Theory]
    [InlineData("{not json", false, "failed: 400 BadRequest.")]
    [InlineData("""{"detail":"x"}""", true, "failed: 400 BadRequest. x")]
    public async Task An_unreadable_problem_body_keeps_the_status_code(string body, bool resolverWithoutProblem, string end)
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Respond(HttpStatusCode.BadRequest, Encoding.UTF8.GetBytes(body), "application/problem+json")));
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://stub/") };
        var calculator = new ServiceCollection()
            .AddTestClients(_ => http, resolverWithoutProblem ? o => o.TypeInfoResolver = new WithoutProblem() : null)
            .BuildServiceProvider().GetRequiredService<ICalculator>();
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => calculator.ResetAsync());
        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        Assert.EndsWith(end, error.Message);
    }

    private sealed class WithoutProblem : System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver
    {
        private readonly System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver _inner = new();
        public System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type, System.Text.Json.JsonSerializerOptions options) =>
            type.Name == "Problem" ? null : _inner.GetTypeInfo(type, options);
    }

    // TestGetFromJsonQuotedCharSetAsync and TestGetFromJsonAsyncTextPlainUtf16Async
    [Theory]
    [InlineData("application/json; charset=\"utf-8\"", "utf-8")]
    [InlineData("application/json; charset=utf-16", "utf-16")]
    public async Task Response_charsets_are_honoured(string contentType, string encoding)
    {
        var bytes = Encoding.GetEncoding(encoding).GetBytes("""{"name":"Horní Dolní","age":1}""".Replace("\\u00ed", "í"));
        var person = await Calculator(HttpStatusCode.OK, bytes, contentType).FindAsync("x");
        Assert.Equal("Horní Dolní", person!.Name);
    }

    // TestGetFromJsonThrowOnInvalidCharSetAsync: InvalidOperationException wrapping ArgumentException.
    [Fact]
    public async Task An_invalid_response_charset_throws_InvalidOperationException()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Calculator(HttpStatusCode.OK, Encoding.UTF8.GetBytes(PersonJson), "application/json; charset=\"foo-bar\"").FindAsync("x").AsTask());
        Assert.IsAssignableFrom<ArgumentException>(error.InnerException);
    }

    // HttpContentReturnValueIsNull
    [Fact]
    public async Task A_null_body_gives_a_null_result() =>
        Assert.Null(await Calculator(HttpStatusCode.OK, "null"u8.ToArray(), "application/json").FindAsync("x"));

    // TestReadFromJsonNoMessageBodyAsync: an empty body is a JsonException, not null.
    [Fact]
    public async Task An_empty_body_for_a_method_with_a_result_is_a_JsonException()
    {
        var error = await Assert.ThrowsAsync<JsonException>(() => Calculator(HttpStatusCode.OK, [], "application/json").FindAsync("x").AsTask());
        Assert.Contains("Path: $ | LineNumber: 0 | BytePositionInLine: 0", error.Message);
    }

    [Fact]
    public async Task Methods_without_a_result_ignore_the_body() =>
        await Calculator(HttpStatusCode.NoContent, [], null).ResetAsync();

    // EnsureDefaultJsonSerializerOptionsAsync: reads use web defaults (case-insensitive, numbers from strings).
    [Theory]
    [InlineData("""{"name":"R. Daneel Olivaw","age":"19230"}""")]
    [InlineData("""{"NAME":"R. Daneel Olivaw","AGE":19230}""")]
    [InlineData("""{"Name":"R. Daneel Olivaw","Age":19230,"unknown":true}""")]
    public async Task Responses_are_read_with_web_defaults(string json) =>
        Assert.Equal(Daneel, await Calculator(HttpStatusCode.OK, Encoding.UTF8.GetBytes(json), "application/json").FindAsync("x"));

    // TestGetFromJsonAsyncUnsuccessfulResponseAsync (500) and TestDeleteFromJsonAsync (202 is a success).
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.NotFound, true)]
    [InlineData(HttpStatusCode.Accepted, false)]
    [InlineData(HttpStatusCode.OK, false)]
    public async Task Non_success_statuses_throw_HttpRequestException_with_the_status(HttpStatusCode status, bool throws)
    {
        var call = () => Calculator(status, Encoding.UTF8.GetBytes(PersonJson), "application/json").FindAsync("x").AsTask();
        if (!throws) { Assert.Equal(Daneel, await call()); return; }
        var error = await Assert.ThrowsAsync<HttpRequestException>(call);
        Assert.Equal(status, error.StatusCode);
    }

    // GetFromJsonAsync_EnforcesMaxResponseContentBufferSize
    [Theory]
    [InlineData(100, 100, false)]
    [InlineData(100, 101, true)]
    [InlineData(100_000, 100_001, true)]
    public async Task MaxResponseContentBufferSize_is_enforced(int limit, int contentLength, bool throws)
    {
        var json = "\"" + new string('a', contentLength - 2) + "\"";
        var handler = new StubHandler((_, _) => Task.FromResult(Respond(HttpStatusCode.OK, Encoding.UTF8.GetBytes(json), "application/json")));
        var calculator = Proxy<ICalculator>(handler, http => http.MaxResponseContentBufferSize = limit);

        if (!throws) { Assert.Equal(contentLength - 2, (await calculator.EchoAsync("x")).Length); return; }
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => calculator.EchoAsync("x"));
        Assert.Contains(limit.ToString(), error.Message);
    }

    // GetFromJsonAsync_EnforcesTimeout: TaskCanceledException with a TimeoutException inside.
    [Fact]
    public async Task HttpClient_Timeout_is_enforced()
    {
        var handler = new StubHandler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; });
        var calculator = Proxy<ICalculator>(handler, http => http.Timeout = TimeSpan.FromMilliseconds(100));

        var error = await Assert.ThrowsAsync<TaskCanceledException>(() => calculator.FindAsync("x").AsTask());
        Assert.IsType<TimeoutException>(error.InnerException);
        Assert.Contains("HttpClient.Timeout", error.Message);
    }

    // JsonContent is serialized when sent and can be sent again (what retries and token refresh rely on).
    [Fact]
    public async Task The_request_body_can_be_sent_twice_by_a_retrying_handler()
    {
        var bodies = new List<string>();
        var retry = new RetryHandler(bodies) { InnerHandler = new StubHandler((_, _) => Task.FromResult(Respond(HttpStatusCode.OK, "5"u8.ToArray(), "application/json"))) };
        var http = new HttpClient(retry) { BaseAddress = new Uri("http://stub/") };
        var calculator = new ServiceCollection().AddTestClients(_ => http).BuildServiceProvider().GetRequiredService<ICalculator>();

        Assert.Equal(5, await calculator.AddAsync(2, 3));
        Assert.Equal(["""{"a":2,"b":3}""", """{"a":2,"b":3}"""], bodies);
    }

    private sealed class RetryHandler(List<string> bodies) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            (await base.SendAsync(request, cancellationToken)).Dispose();
            bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return await base.SendAsync(request, cancellationToken);
        }
    }
}
