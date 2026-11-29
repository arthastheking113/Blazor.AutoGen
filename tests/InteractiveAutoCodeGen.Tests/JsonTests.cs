using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Serialization;
using TestClient;
using Xunit;
using static InteractiveAutoCodeGen.Tests.TestApp;

namespace InteractiveAutoCodeGen.Tests;

[ApiController]
[Route("api/shared")]
public class SharedController : ControllerBase
{
    [HttpPost]
    public SharedDto Post(SharedDto dto) => dto;
}

/// <summary>
/// The wire format belongs to the generated code: System.Text.Json with web defaults on both sides, plus
/// whatever you pass to AddRemoteClients/AddRemoteServices. App-wide settings (ConfigureHttpJsonOptions,
/// MVC with Newtonsoft) cannot change it, so one side can never silently disagree with the other.
/// </summary>
public class JsonTests
{
    /// <summary>The kind of shared configuration method a real app keeps in its .Client project.</summary>
    private static void SharedJson(JsonSerializerOptions options) => options.Converters.Add(new JsonStringEnumConverter());

    private static async Task<string> PostRaw(WebApplication app, string route, string json)
    {
        var response = await app.GetTestClient().PostAsync(route, new StringContent(json, Encoding.UTF8, "application/json"));
        return $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}";
    }

    [Fact]
    public async Task App_wide_System_Text_Json_settings_do_not_change_the_wire_format()
    {
        await using var app = await StartAsync(b => b.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            o.SerializerOptions.NumberHandling = JsonNumberHandling.WriteAsString;
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        }));
        using var client = app.ClientServices(); // default client options

        var page = await client.GetRequiredService<IAdvancedService>().SearchAsync("q", Status.Archived, [1, 2], new() { ["k"] = "v" });
        Assert.Equal(Status.Archived, page.Items[0].Status);
        Assert.Equal(20.50m, page.Items[1].Total);
        Assert.Equal(3, (await client.GetRequiredService<IJsonService>().EchoSharedAsync(new SharedDto { FullName = "Ada", ItemCount = 3 })).ItemCount);
    }

    [Fact]
    public async Task Newtonsoft_MVC_controllers_and_remote_calls_work_side_by_side_in_one_app()
    {
        await using var app = await StartAsync(
            b => b.Services.AddControllers()
                .AddApplicationPart(typeof(SharedController).Assembly)
                .AddNewtonsoftJson(o => o.SerializerSettings.ContractResolver = new DefaultContractResolver { NamingStrategy = new SnakeCaseNamingStrategy() }),
            a => { a.MapControllers(); return a.MapRemoteServices(); });

        // The MVC endpoint speaks Newtonsoft (snake_case)...
        var mvc = await PostRaw(app, "/api/shared", """{"full_name":"Ada","item_count":3,"secret":"s"}""");
        Assert.StartsWith("200 ", mvc);
        Assert.Contains("\"item_count\":3", mvc);
        Assert.DoesNotContain("secret", mvc);

        // ...while remote calls in the same app keep System.Text.Json web defaults.
        var echoed = await app.ClientServices().GetRequiredService<IJsonService>()
            .EchoSharedAsync(new SharedDto { FullName = "Ada", ItemCount = 3, Secret = "s" });
        Assert.Equal("Ada", echoed.FullName);
        Assert.Equal(3, echoed.ItemCount);
        Assert.Equal("", echoed.Secret); // ignored by both parsers
        Assert.Contains("\"full_name\":\"Ada\"", await PostRaw(app, "/_remote/TestClient.IJsonService/EchoSharedAsync", """{"dto":{"full_name":"Ada"}}"""));
    }

    [Fact]
    public async Task One_shared_configure_method_on_both_sides_customizes_the_wire()
    {
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(SharedJson));
        using var client = app.ClientServices(json: SharedJson);

        Assert.Equal(Status.Archived, await client.GetRequiredService<IJsonService>().EchoStatusAsync(Status.Archived));
        Assert.Equal("200 \"Archived\"", await PostRaw(app, "/_remote/TestClient.IJsonService/EchoStatusAsync", """{"status":"Archived"}"""));
    }

    [Fact]
    public async Task Configuring_only_one_side_fails_loudly_with_400_not_silently()
    {
        await using var app = await StartAsync(); // server: default (enums as numbers)
        using var client = app.ClientServices(json: SharedJson); // client: enums as strings

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetRequiredService<IJsonService>().EchoStatusAsync(Status.Archived));
        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
    }

    [Fact]
    public async Task Decimals_and_dictionaries_keep_their_exact_values()
    {
        await using var app = await StartAsync();
        var values = new Dictionary<string, decimal> { ["max"] = decimal.MaxValue, ["tiny"] = 0.0000000000000000000000000001m, ["neg"] = -12.345m };

        Assert.Equal(values, await app.ClientServices().GetRequiredService<IJsonService>().EchoNumbersAsync(values));
    }

    [Fact]
    public async Task Newtonsoft_only_DTO_works_in_process_but_not_over_the_wire_which_is_what_IACG010_warns_about()
    {
        await using var app = await StartAsync();
        var dto = new NewtonsoftOnlyDto(5);

        using (var scope = app.Services.CreateScope())
            Assert.Equal(5, await scope.ServiceProvider.GetRequiredService<IJsonService>().ReadNewtonsoftOnlyAsync(dto));

        Assert.Equal(500, await StatusOf(() => app.ClientServices().GetRequiredService<IJsonService>().ReadNewtonsoftOnlyAsync(dto)));
    }
}
