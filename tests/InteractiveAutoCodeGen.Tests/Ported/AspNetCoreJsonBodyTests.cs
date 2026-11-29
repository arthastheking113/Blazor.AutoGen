// Scenarios ported from dotnet/aspnetcore:
//   src/Http/Http.Extensions/test/HttpRequestJsonExtensionsTests.cs
//   src/Http/Http.Extensions/test/HttpResponseJsonExtensionsTests.cs
//   src/Http/Http.Extensions/test/RequestDelegateGenerator/RequestDelegateCreationTests.JsonBody.cs
// Here they run against the generated endpoints instead of the framework helpers, to show the endpoints keep the same
// contract. Original tests: Licensed to the .NET Foundation under one or more agreements. The .NET Foundation licenses
// them under the MIT license. See THIRD-PARTY-NOTICES.md.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InteractiveAutoCodeGen.Tests.TestApp;

namespace InteractiveAutoCodeGen.Tests.Ported;

public sealed class AspNetCoreJsonBodyTests : IAsyncLifetime
{
    private const string Add = "/_remote/TestClient.ICalculator/AddAsync";
    private const string Echo = "/_remote/TestClient.ICalculator/EchoAsync";
    private const string EchoNull = "/_remote/TestClient.IAdvancedService/EchoNullAsync";
    private const string Reset = "/_remote/TestClient.ICalculator/ResetAsync";
    private const string Required = "/_remote/TestClient.Ported.IConformanceService/RequiredAsync";
    private const string Cjk = "我在北京"; // non-ASCII text, as in the aspnetcore tests

    private WebApplication _app = null!;

    public async Task InitializeAsync() => _app = await StartAsync();
    public async Task DisposeAsync() => await _app.DisposeAsync();

    private static ByteArrayContent Body(byte[] bytes, string? contentType)
    {
        var content = new ByteArrayContent(bytes);
        if (contentType is not null) content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        return content;
    }

    private async Task<(HttpStatusCode Status, string? ContentType, string Body)> Post(string route, HttpContent content)
    {
        var response = await _app.GetTestClient().PostAsync(route, content);
        return (response.StatusCode, response.Content.Headers.ContentType?.ToString(), await response.Content.ReadAsStringAsync());
    }

    // HttpRequestJsonExtensionsTests.HasJsonContentType: every row, through a generated endpoint.
    // true = treated as JSON (the call succeeds); false = 415 Unsupported Media Type.
    [Theory]
    [InlineData(null, false)]
    [InlineData("application/xml", false)]
    [InlineData("text/json", false)]
    [InlineData("text/json; charset=utf-8", false)]
    [InlineData("application/json", true)]
    [InlineData("application/json; charset=utf-8", true)]
    [InlineData("application/ld+json", true)]
    [InlineData("APPLICATION/JSON", true)]
    [InlineData("APPLICATION/JSON; CHARSET=UTF-8", true)]
    [InlineData("APPLICATION/LD+JSON", true)]
    [InlineData("application/json;charset=utf-8", true)]
    [InlineData("application/json;  charset=utf-16", true)]
    [InlineData("application/json; foo=bar", true)]
    [InlineData("application/json ; charset=utf-8", true)]
    [InlineData("application/json;", true)]
    [InlineData("application/jsonx", false)]
    [InlineData("application/json+x", false)]
    [InlineData("application/+json", true)]
    [InlineData("application/vnd.api+json; charset=utf-8", true)]
    [InlineData("application/json, text/plain", false)]
    [InlineData("application/ld+json ", true)]
    [InlineData("application/ld json", false)]
    [InlineData("/json", false)]
    [InlineData("application/", false)]
    [InlineData("*/*", false)]
    public async Task Json_content_types_are_accepted_exactly_like_ASP_NET_Core(string? contentType, bool isJson)
    {
        var encoding = contentType?.Contains("utf-16", StringComparison.OrdinalIgnoreCase) == true ? Encoding.Unicode : Encoding.UTF8;
        var (status, _, body) = await Post(Add, Body(encoding.GetBytes("""{"a":2,"b":3}"""), contentType));

        if (isJson)
        {
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal("5", body);
        }
        else Assert.Equal(HttpStatusCode.UnsupportedMediaType, status);
    }

    // Charsets ASP.NET Core can't decode pass the content-type check but would make ReadFromJsonAsync throw
    // InvalidOperationException ("... is not a known encoding"). The endpoint answers 415, not 500.
    [Theory]
    [InlineData("application/json; charset=invalid")]
    [InlineData("application/json; charset=foo-bar")]
    [InlineData("application/json; charset=")]
    public async Task Unknown_charsets_are_415_not_500(string contentType) =>
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Post(Add, Body("""{"a":2,"b":3}"""u8.ToArray(), contentType))).Status);

    // HttpRequestJsonExtensionsTests: ReadFromJsonAsyncGeneric_Utf16Encoding_ReturnValue
    [Fact]
    public async Task Utf16_bodies_are_transcoded()
    {
        var (status, _, body) = await Post(Echo, Body(Encoding.Unicode.GetBytes($$"""{"class": "{{Cjk}}"}"""), "application/json; charset=utf-16"));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal($"\"{Cjk}\"", body);
    }

    // ReadFromJsonAsyncGeneric_NoBodyContent_ThrowError + JsonBody "Returns400ForEmptyBody"; malformed and wrong-shape JSON.
    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("1")]
    [InlineData("[1,2]")]
    [InlineData("""{"a":"x"}""")]
    [InlineData("""{"a":1,"b":2,}""")] // trailing comma: rejected unless AllowTrailingCommas
    public async Task Empty_malformed_or_wrong_shape_bodies_are_400(string json) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Add, Body(Encoding.UTF8.GetBytes(json), "application/json"))).Status);

    // ReadFromJsonAsyncGeneric_WithOptions_ReturnValue (AllowTrailingCommas), via the wire JSON options.
    [Fact]
    public async Task Wire_options_apply_to_request_reading()
    {
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(o => o.AllowTrailingCommas = true));
        var response = await app.GetTestClient().PostAsync(Add, Body("""{"a":1,"b":2,}"""u8.ToArray(), "application/json"));
        Assert.Equal("3", await response.Content.ReadAsStringAsync());
    }

    // RequestDelegateCreationTests.JsonBody: JsonException_ShouldWriteViaProblemDetailsService (missing required member).
    [Fact]
    public async Task Missing_required_members_are_400() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(Required, Body("""{"value":{"lastName":"bar"}}"""u8.ToArray(), "application/json"))).Status);

    // HttpResponseJsonExtensionsTests: WriteAsJsonAsyncGeneric_SimpleValue_JsonResponse (content type with charset).
    [Fact]
    public async Task Responses_are_application_json_utf8()
    {
        var (status, contentType, body) = await Post(Add, Body("""{"a":0,"b":1}"""u8.ToArray(), "application/json"));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("application/json; charset=utf-8", contentType);
        Assert.Equal("1", body);
    }

    // WriteAsJsonAsyncGeneric_NullValue_JsonResponse
    [Fact]
    public async Task Null_results_are_written_as_null() =>
        Assert.Equal("null", (await Post(EchoNull, Body("""{"value":null}"""u8.ToArray(), "application/json"))).Body);

    // WriteAsJsonAsyncGeneric_ObjectWithStrings_CamcelCaseAndNotEscaped
    [Fact]
    public async Task Responses_use_camelCase_and_do_not_escape_non_ASCII()
    {
        var body = (await Post("/_remote/TestClient.IJsonService/EchoSharedAsync",
            Body(Encoding.UTF8.GetBytes($$$"""{"dto":{"full_name":"{{{Cjk}}}","itemCount":1}}"""), "application/json"))).Body;
        Assert.Contains($"\"full_name\":\"{Cjk}\"", body);
        Assert.Contains("\"itemCount\":1", body);
    }

    [Fact]
    public async Task Methods_without_a_result_answer_204_with_no_body()
    {
        var (status, _, body) = await Post(Reset, Body("{}"u8.ToArray(), "application/json"));
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal("", body);
    }

    // Found running the sample: the Blazor template's UseStatusCodePagesWithReExecute("/not-found") re-ran every empty
    // error response through a Razor page, so API callers got 400 + HTML instead of 415/400/401. Endpoints opt out.
    [Theory]
    [InlineData("text/plain", """{"a":1,"b":2}""", HttpStatusCode.UnsupportedMediaType)]
    [InlineData("application/json", "{", HttpStatusCode.BadRequest)]
    [InlineData("application/json; charset=invalid", """{"a":1,"b":2}""", HttpStatusCode.UnsupportedMediaType)]
    public async Task Status_code_pages_do_not_rewrite_remote_errors(string contentType, string body, HttpStatusCode expected)
    {
        await using var app = await StartAsync(pipeline: a =>
        {
            a.UseStatusCodePagesWithReExecute("/not-found");
            a.MapPost("/not-found", () => Microsoft.AspNetCore.Http.Results.Content("<html>not found</html>", "text/html", statusCode: 400));
        });
        var response = await app.GetTestClient().PostAsync(Add, Body(Encoding.UTF8.GetBytes(body), contentType));

        Assert.Equal(expected, response.StatusCode);
        Assert.DoesNotContain("html", await response.Content.ReadAsStringAsync());
    }

    // The endpoint reads Content-Length-delimited and chunked bodies alike.
    [Fact]
    public async Task Chunked_request_bodies_are_read()
    {
        var content = new StreamContent(new MemoryStream("""{"a":20,"b":22}"""u8.ToArray()));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var request = new HttpRequestMessage(HttpMethod.Post, Add) { Content = content };
        request.Headers.TransferEncodingChunked = true;
        var response = await _app.GetTestClient().SendAsync(request);
        Assert.Equal("42", await response.Content.ReadAsStringAsync());
    }
}
