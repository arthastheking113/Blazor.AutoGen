using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

public class ValidatedService : IValidatedService
{
    public Task<string> PlaceAsync(NewOrder order, int priority) => Task.FromResult($"{order.Customer}:{order.Lines.Count}:{priority}");
    public Task<string> FindAsync(string code, int page, string? text) => Task.FromResult($"{code}:{page}:{text}");
    public Task<int> CountAsync(Dictionary<string, Line> lines) => Task.FromResult(lines.Count);
    public Task<string> PingAsync(CancellationToken cancellationToken = default) => Task.FromResult("pong");
    public Task<decimal> TotalAsync(Money price) => Task.FromResult(price.Amount);
    public async Task<string> AttachAsync(Stream file, int count) => $"{await new StreamReader(file).ReadToEndAsync()}x{count}";
    public Task<int> BatchAsync(Batch batch) => Task.FromResult(batch.Lines.Count);
    public Task<string> StampAsync(Stamped stamped) => Task.FromResult(stamped.Code ?? "");
    public Task<string> ShipAsync(Parcel parcel) => Task.FromResult($"{parcel.Label}:{parcel.Weight}");

    public Task<int> PickyAsync(Picky picky) => Task.FromResult(picky.N);

    public async Task<int> CountLinesAsync(IAsyncEnumerable<Line> lines)
    {
        var count = 0;
        await foreach (var _ in lines) count++;
        return count;
    }
}

/// <summary>RemoteServerOptions.ValidateRequests and DescribeEndpoints.</summary>
public sealed class ValidationAndDescriptionTests
{
    private static readonly NewOrder Valid = new() { Customer = "ada", Lines = [new Line(2, "pen")] };

    private static Task<WebApplication> StartValidating() => StartAsync(); // on by default

    [Fact]
    public async Task Validation_can_be_turned_off()
    {
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(o => o.ValidateRequests = false));
        Assert.Equal(":0:0", await app.Client<IValidatedService>().PlaceAsync(new NewOrder(), 0));
    }

    [Fact]
    public async Task Valid_requests_reach_the_service()
    {
        await using var app = await StartValidating();
        var service = app.Client<IValidatedService>();
        Assert.Equal("ada:1:5", await service.PlaceAsync(Valid, 5));
        Assert.Equal("abcd:1:x", await service.FindAsync("abcd", 1, "x"));
        Assert.Equal(1, await service.CountAsync(new() { ["a"] = new Line(1, "x") }));
        Assert.Equal("pong", await service.PingAsync());
    }

    [Fact]
    public async Task Invalid_bodies_get_400_with_errors_by_json_path()
    {
        await using var app = await StartValidating();
        var order = new NewOrder { Reference = "toolong", Lines = [new Line(2, "pen"), new Line(0, null)], Box = new Box(0) };

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => app.Client<IValidatedService>().PlaceAsync(order, 11));
        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        Assert.Contains("order.customer: The Customer field is required.", error.Message);
        Assert.Contains("priority: The field priority must be between 1 and 10.", error.Message);

        var errors = await Errors(await app.GetTestClient().PostAsync("/api/validated/PlaceAsync",
            new StringContent(JsonSerializer.Serialize(new { order, priority = 11 }, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json")));
        Assert.Equal(["order.box.size", "order.customer", "order.lines[1].quantity", "order.lines[1].sku", "order.ref", "priority"], errors.Keys.Order());
    }

    [Fact]
    public async Task IValidatableObject_runs_once_the_attributes_pass()
    {
        await using var app = await StartValidating();
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => app.Client<IValidatedService>().PlaceAsync(new NewOrder { Customer = "ada" }, 1));
        Assert.Contains("order.lines: An order needs a line.", error.Message);
    }

    [Fact]
    public async Task Query_route_and_dictionary_values_are_validated()
    {
        await using var app = await StartValidating();
        var errors = await Errors(await app.GetTestClient().GetAsync("/api/validated/find/abcde?page=0"));
        Assert.Equal(["code", "page", "text"], errors.Keys.Order());

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => app.Client<IValidatedService>().CountAsync(new() { ["a"] = new Line(0, "x") }));
        Assert.Contains("lines[a].quantity:", error.Message);
    }

    [Fact]
    public async Task Computed_properties_arent_walked_and_files_arent_validated_as_values()
    {
        await using var app = await StartValidating();
        var service = app.Client<IValidatedService>();
        // Each read of Negated/Doubled/Halved is a new struct: walking them would never end in practice. (Raw JSON: the
        // client's serializer would follow them too.)
        var response = await app.GetTestClient().PostAsync("/api/validated/TotalAsync",
            new StringContent("""{"price":{"amount":1.5}}""", Encoding.UTF8, "application/json")).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("1.5", await response.Content.ReadAsStringAsync());
        // [Required] on a file: the file part is there, so it passes; the other parameters are still checked.
        Assert.Equal("datax2", await service.AttachAsync(new MemoryStream("data"u8.ToArray()), 2));
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => service.AttachAsync(new MemoryStream("data"u8.ToArray()), 9));
        Assert.Contains("count:", error.Message);
        Assert.DoesNotContain("file:", error.Message);
    }

    [Fact]
    public async Task Members_filled_through_the_constructor_or_JsonInclude_are_validated()
    {
        await using var app = await StartValidating();
        var service = app.Client<IValidatedService>();
        Assert.Equal(1, await service.BatchAsync(new Batch([new Line(1, "a")], new Line(2, "b")) { Extra = new Line(3, "c") }));

        var errors = await Errors(await app.GetTestClient().PostAsync("/api/validated/BatchAsync", new StringContent(
            """{"batch":{"lines":[{"quantity":0,"sku":"a"}],"first":{"quantity":1},"extra":{"quantity":100,"sku":"x"}}}""", Encoding.UTF8, "application/json")));
        Assert.Equal(["batch.extra.quantity", "batch.first.sku", "batch.lines[0].quantity"], errors.Keys.Order());
    }

    [Fact]
    public async Task Rules_on_positional_record_parameters_are_validated()
    {
        await using var app = await StartValidating();
        var service = app.Client<IValidatedService>();
        Assert.Equal("box:3", await service.ShipAsync(new Parcel(3, "box")));
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => service.ShipAsync(new Parcel(0, null)));
        Assert.Contains("parcel.weight:", error.Message);
        Assert.Contains("parcel.label: The Parcel label field is required.", error.Message); // the parameter's [Display] name
    }

    [Fact]
    public async Task The_items_of_an_IAsyncEnumerable_parameter_are_validated_and_still_reach_the_service()
    {
        await using var app = await StartValidating();
        var http = app.GetTestClient();
        var ok = await http.PostAsync("/api/validated/CountLinesAsync", new StringContent(
            """{"lines":[{"quantity":1,"sku":"a"},{"quantity":2,"sku":"b"}]}""", Encoding.UTF8, "application/json"));
        Assert.Equal("2", await ok.Content.ReadAsStringAsync()); // read for validation, and again by the service
        var errors = await Errors(await http.PostAsync("/api/validated/CountLinesAsync", new StringContent(
            """{"lines":[{"quantity":1,"sku":"a"},{"quantity":0,"sku":"b"}]}""", Encoding.UTF8, "application/json")));
        Assert.Equal(["lines[1].quantity"], errors.Keys);
    }

    [Fact]
    public async Task A_value_a_DTO_constructor_refuses_is_a_400_not_a_500()
    {
        await using var app = await StartValidating();
        var response = await app.GetTestClient().PostAsync("/api/validated/PickyAsync",
            new StringContent("""{"picky":{"n":-1}}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("n can't be negative.", await response.Content.ReadAsStringAsync());
        Assert.Equal(2, await app.Client<IValidatedService>().PickyAsync(new Picky(2)));
    }

    [Fact]
    public void The_validation_budget_must_be_positive() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new RemoteServerOptions { MaxValidatedObjects = 0 });

    [Fact]
    public async Task Members_json_doesnt_fill_arent_validated()
    {
        await using var app = await StartValidating();
        var service = app.Client<IValidatedService>();
        // [JsonIgnore] [Required], a computed [Required] and an ignored invalid object: none can be sent, none fails.
        Assert.Equal("abc", await service.StampAsync(new Stamped { Code = "abc" }));
        // The rules of what is sent still apply, with the [Display] name.
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => service.StampAsync(new Stamped { Code = "abcd" }));
        Assert.Contains("stamped.code: The field Stock code must be a string with a maximum length of 3.", error.Message);
    }

    [Fact]
    public async Task Requests_too_large_to_validate_fail_instead_of_passing_unchecked()
    {
        await using var app = await StartValidating();
        // 100,000 valid lines, then an invalid one past the budget: it must not slip through.
        var lines = string.Concat(Enumerable.Repeat("""{"quantity":1,"sku":"a"},""", 100_000));
        var response = await app.GetTestClient().PostAsync("/api/validated/PlaceAsync", new StringContent(
            $$"""{"order":{"customer":"ada","lines":[{{lines}}{"quantity":0,"sku":"a"}]},"priority":1}""", Encoding.UTF8, "application/json"));
        Assert.Equal(["$"], (await Errors(response)).Keys);
    }

    [Fact]
    public async Task The_validation_budget_can_be_raised_for_bulk_requests()
    {
        var big = string.Concat(Enumerable.Repeat("""{"quantity":1,"sku":"a"},""", 150_000));
        var bulk = $$"""{"order":{"customer":"ada","lines":[{{big}}{"quantity":1,"sku":"a"}]},"priority":1}""";
        await using (var app = await StartAsync(b => b.Services.AddRemoteServices(o => o.MaxValidatedObjects = 200_000)))
        {
            var response = await app.GetTestClient().PostAsync("/api/validated/PlaceAsync", new StringContent(bulk, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    private static async Task<Dictionary<string, string[]>> Errors(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(400, json.RootElement.GetProperty("status").GetInt32());
        return json.RootElement.GetProperty("errors").Deserialize<Dictionary<string, string[]>>()!;
    }

    // ---- DescribeEndpoints ----

    private static IReadOnlyList<ApiDescription> Descriptions(WebApplication app) =>
        app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items.SelectMany(g => g.Items).ToList();

    [Fact]
    public async Task Endpoints_are_left_out_of_api_descriptions_by_default()
    {
        await using var app = await StartAsync(b => b.Services.AddEndpointsApiExplorer());
        Assert.Empty(Descriptions(app));
    }

    [Fact]
    public async Task Described_endpoints_show_the_parameters_as_they_travel()
    {
        await using var app = await StartAsync(b =>
        {
            b.Services.AddEndpointsApiExplorer();
            b.Services.AddRemoteServices(o => o.DescribeEndpoints = true);
        });
        var all = Descriptions(app);
        ApiDescription Find(string method, string path) => all.Single(d => d.HttpMethod == method && d.RelativePath == path);
        string Sources(ApiDescription d) => string.Join(", ", d.ParameterDescriptions.Select(p => $"{p.Name}:{p.Source.Id}"));

        var get = Find("GET", "api/tenants/{tenant}/orders/{id}");
        Assert.Equal("tenant:Path, id:Path, verbose:Query", Sources(get));
        Assert.Equal(typeof(string), get.SupportedResponseTypes.Single(r => r.StatusCode == 200).Type);
        Assert.Contains("ITenantOrders", get.ActionDescriptor.EndpointMetadata.OfType<ITagsMetadata>().SelectMany(t => t.Tags));

        var put = Find("PUT", "api/tenants/{tenant}/orders/{id:int}");
        Assert.Equal("tenant:Path, id:Path, __body:Body", Sources(put));
        var body = put.ParameterDescriptions.Single(p => p.Source == BindingSource.Body).Type;
        Assert.Equal(["item"], body.GetProperties().Select(p => p.Name)); // one property per body parameter
        Assert.Contains(put.SupportedRequestFormats, f => f.MediaType == "application/json");

        var upload = Find("POST", "api/stream/files/{folder}");
        Assert.Equal(["folder", "json", "file"], upload.ParameterDescriptions.Select(p => p.Name));
        Assert.Equal(BindingSource.Path, upload.ParameterDescriptions[0].Source);
        Assert.All(upload.ParameterDescriptions.Skip(1), p => Assert.True(p.Source.IsFromRequest && p.Source != BindingSource.Body && p.Source != BindingSource.Query, p.Source.Id));
        Assert.Contains(upload.SupportedRequestFormats, f => f.MediaType == "multipart/form-data");

        var reset = all.Single(d => d.RelativePath == "_remote/TestClient.ICalculator/ResetAsync");
        Assert.Equal(204, reset.SupportedResponseTypes.Single().StatusCode);
        var file = Find("GET", "api/stream/files/{name}"); // ValueTask<RemoteFile?>: null is 204
        Assert.Equal([200, 204], file.SupportedResponseTypes.Select(r => r.StatusCode).Order());
        var collections = Find("GET", "api/items/CollectionsAsync"); // missing collections arrive empty: optional
        Assert.All(collections.ParameterDescriptions, p => Assert.False(p.IsRequired, p.Name));
        var download = Find("POST", "api/stream/ExportAsync");
        Assert.Contains(download.SupportedResponseTypes.Single().ApiResponseFormats, f => f.MediaType == "application/octet-stream");

        // The 405 fallbacks aren't endpoints of their own in the document.
        Assert.DoesNotContain(all, d => d.HttpMethod is null);
    }
}
