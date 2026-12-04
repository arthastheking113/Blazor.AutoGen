using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests;

public class ItemsService : IItemsService
{
    public static volatile bool Cleared;

    public Task<Scalars> ScalarsAsync(string text, bool flag, char letter, sbyte s8, byte u8, short s16, ushort u16, int s32, uint u32,
        long s64, ulong u64, float f32, double f64, decimal money) =>
        Task.FromResult(new Scalars(text, flag, letter, s8, u8, s16, u16, s32, u32, s64, u64, f32, f64, money));

    public Task<Times> TimesAsync(Guid id, DateTime local, DateTime utc, DateTime unspecified, DateTimeOffset offset, DateOnly day,
        TimeOnly time, TimeSpan span, Shade shade, Access access) =>
        Task.FromResult(new Times(id, local, utc, unspecified, offset, day, time, span, shade, access, $"{local.Kind},{utc.Kind},{unspecified.Kind}"));

    public Task<Optionals> OptionalsAsync(int? number, string? text, Shade? shade, DateOnly? day) =>
        Task.FromResult(new Optionals(number, text, shade, day));

    public Task<Collections> CollectionsAsync(int[] ids, List<string> names, IEnumerable<Shade> shades, IReadOnlyList<Guid> keys) =>
        Task.FromResult(new Collections(ids, names, shades.ToArray(), keys.ToArray()));

    public Task<string> NullableCollectionsAsync(int[]? ids, List<Shade>? shades, string[]? names) =>
        Task.FromResult($"{ids?.Length.ToString() ?? "null"},{shades?.Count.ToString() ?? "null"},{names?.Length.ToString() ?? "null"}");

    public Task<int> CountAsync() => Task.FromResult(3);

    public Task<string> WaitAsync(string text, CancellationToken cancellationToken) =>
        Task.FromResult(text + (cancellationToken.CanBeCanceled ? " (cancellable)" : ""));

    public Task<string> GetAsync(int id) => Task.FromResult($"get {id}");
    public Task<bool> DeleteAsync(int id) => Task.FromResult(id > 0);
    public Task<string> PutAsync(int id, Item item) => Task.FromResult($"put {id} {item.Name} {item.Quantity}");
    public Task<string> PatchAsync(int id, ItemPatch patch) => Task.FromResult($"patch {id} {patch.Name ?? "-"} {patch.Quantity?.ToString() ?? "-"}");
    public Task<string> CreateAsync(Item item) => Task.FromResult($"create {item.Name}");

    public Task ClearAsync()
    {
        Cleared = true;
        return Task.CompletedTask;
    }

    public Task<string> FindAsync(string name) => Task.FromResult($"by name {name}");
    public Task<string> FindAsync(int id, int page) => Task.FromResult($"by id {id} page {page}");
    public Task<string> KeywordsAsync(string @class, int @event, bool @default) => Task.FromResult($"{@class}|{@event}|{@default}");

    public async Task<int> HangAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return 0;
    }
}

public class SecureItems(Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider auth) : ISecureItems
{
    private async Task<string> Name() => (await auth.GetAuthenticationStateAsync()).User.Identity?.Name ?? "anonymous";
    public async Task<string> MineAsync(int id) => $"{await Name()} {id}";
    public Task<bool> DropAsync(int id) => Task.FromResult(true);
    public Task<string> PublicAsync() => Name();
}

/// <summary>[Remote(Method = ...)]: GET and DELETE in the query string, PUT and PATCH in the body, over real HTTP.</summary>
public sealed class HttpMethodTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private readonly CountingHandler _seen = new();
    private IItemsService _items = null!;

    public async Task InitializeAsync()
    {
        _app = await StartAsync();
        _items = _app.ClientServices(httpClient: _ => Clients.Over(_app, _seen)).GetRequiredService<IItemsService>();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private async Task<(HttpStatusCode Status, string Body)> Send(HttpMethod method, string uri, string? json = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await _app.GetTestClient().SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    // ---- Through the proxy ----

    [Fact]
    public async Task Every_scalar_type_round_trips_exactly_through_the_query_string()
    {
        var expected = new Scalars("a b&c=d/é?#+%~ 日本", true, 'é', sbyte.MinValue, byte.MaxValue, short.MinValue, ushort.MaxValue,
            int.MinValue, uint.MaxValue, long.MinValue, ulong.MaxValue, 3.14159274f, 0.1 + 0.2, 1.50m);

        var actual = await _items.ScalarsAsync(expected.Text, expected.Flag, expected.Letter, expected.S8, expected.U8, expected.S16,
            expected.U16, expected.S32, expected.U32, expected.S64, expected.U64, expected.F32, expected.F64, expected.Money);

        Assert.Equal(expected, actual);
        Assert.Equal("1.50", actual.Money.ToString(CultureInfo.InvariantCulture)); // the decimal's scale survives
        var sent = Assert.Single(_seen.Seen);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Null(sent.Content);
        Assert.StartsWith("/api/items/ScalarsAsync?text=a%20b%26c%3Dd%2F%C3%A9%3F%23%2B%25~%20", sent.RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task Values_are_formatted_with_the_invariant_culture_whatever_the_current_one_is()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE"); // decimal comma, other date order
        try
        {
            var result = await _items.ScalarsAsync("x", false, 'x', 0, 0, 0, 0, 1234567, 0, 0, 0, 1.5f, 2.25, 1234.5m);
            Assert.Equal((1234567, 1.5f, 2.25, 1234.5m), (result.S32, result.F32, result.F64, result.Money));
            Assert.Contains("f64=2.25&money=1234.5", Assert.Single(_seen.Seen).RequestUri!.Query);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public async Task Dates_times_guids_and_enums_round_trip_exactly_and_keep_their_DateTime_kind()
    {
        var local = new DateTime(2026, 11, 29, 13, 45, 30, DateTimeKind.Local).AddTicks(1234567);
        var expected = new Times(Guid.NewGuid(), local, local.ToUniversalTime(), new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified),
            new DateTimeOffset(2026, 11, 29, 8, 0, 0, TimeSpan.FromMinutes(330)).AddTicks(7),
            new DateOnly(2026, 2, 28), new TimeOnly(23, 59, 59).Add(TimeSpan.FromTicks(9999999)),
            -TimeSpan.FromDays(3).Add(TimeSpan.FromTicks(1)), Shade.Blue, Access.Read | Access.Write, "Local,Utc,Unspecified");

        var actual = await _items.TimesAsync(expected.Id, expected.Local, expected.Utc, expected.Unspecified, expected.Offset,
            expected.Day, expected.Time, expected.Span, expected.Shade, expected.Access);

        Assert.Equal(expected, actual);
        Assert.Equal(expected.Offset.Offset, actual.Offset.Offset);
        Assert.Contains("shade=Blue&access=Read%2C%20Write", Assert.Single(_seen.Seen).RequestUri!.Query);
    }

    // In a query string an enum must be one it defines; only a [Flags] enum takes other values (combinations), as numbers.
    [Fact]
    public async Task Undefined_enum_values_are_refused_unless_the_enum_is_Flags()
    {
        var actual = await _items.TimesAsync(Guid.Empty, DateTime.MinValue, DateTime.MinValue, DateTime.MinValue, DateTimeOffset.MinValue,
            DateOnly.MinValue, TimeOnly.MinValue, TimeSpan.Zero, Shade.Blue, (Access)8);
        Assert.Equal((Shade.Blue, (Access)8), (actual.Shade, actual.Access));

        var refused = await Assert.ThrowsAsync<HttpRequestException>(() => _items.TimesAsync(Guid.Empty, DateTime.MinValue, DateTime.MinValue,
            DateTime.MinValue, DateTimeOffset.MinValue, DateOnly.MinValue, TimeOnly.MinValue, TimeSpan.Zero, (Shade)42, Access.Read));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("Query parameter 'shade'", refused.Message);
    }

    [Fact]
    public async Task Null_optional_values_are_left_out_and_arrive_as_null_and_an_empty_string_stays_empty()
    {
        Assert.Equal(new Optionals(null, null, null, null), await _items.OptionalsAsync(null, null, null, null));
        Assert.Equal("/api/items/OptionalsAsync", _seen.Seen[^1].RequestUri!.PathAndQuery);

        Assert.Equal(new Optionals(0, "", Shade.Red, new DateOnly(2026, 1, 1)), await _items.OptionalsAsync(0, "", Shade.Red, new DateOnly(2026, 1, 1)));
        Assert.Equal("?number=0&text=&shade=Red&day=2026-01-01", _seen.Seen[^1].RequestUri!.Query);
    }

    [Fact]
    public async Task Collections_repeat_the_parameter_name_once_per_item()
    {
        var key = Guid.NewGuid();
        var actual = await _items.CollectionsAsync([3, 1, 2], ["a", "b c", ""], [Shade.Blue, Shade.Red], [key]);

        Assert.Equal([3, 1, 2], actual.Ids);
        Assert.Equal(["a", "b c", ""], actual.Names);
        Assert.Equal([Shade.Blue, Shade.Red], actual.Shades);
        Assert.Equal([key], actual.Keys);
        Assert.StartsWith("?ids=3&ids=1&ids=2&names=a&names=b%20c&names=&shades=Blue&shades=Red&keys=", _seen.Seen[^1].RequestUri!.Query);
    }

    [Fact]
    public async Task Empty_and_null_non_nullable_collections_both_arrive_empty()
    {
        var empty = await _items.CollectionsAsync([], [], [], []);
        var nulls = await _items.CollectionsAsync(null!, null!, null!, null!);
        foreach (var result in new[] { empty, nulls })
        {
            Assert.Empty(result.Ids);
            Assert.Empty(result.Names);
            Assert.Empty(result.Shades);
            Assert.Empty(result.Keys);
        }
    }

    [Fact]
    public async Task Nullable_collections_keep_null_and_empty_apart()
    {
        Assert.Equal("null,null,null", await _items.NullableCollectionsAsync(null, null, null));
        Assert.Equal("0,0,null", await _items.NullableCollectionsAsync([], [], [])); // an empty string collection can't be told from null
        Assert.Equal("2,1,1", await _items.NullableCollectionsAsync([1, 2], [Shade.Red], [""]));
    }

    [Fact]
    public async Task A_null_string_inside_a_collection_is_refused_before_sending()
    {
        var call = _items.CollectionsAsync([], ["a", null!], [], []); // the returned task fails; the call itself doesn't throw
        var error = await Assert.ThrowsAsync<ArgumentException>(() => call);
        Assert.Equal("names", error.ParamName);
        Assert.Empty(_seen.Seen);
    }

    [Fact]
    public async Task Get_without_parameters_and_cancellation_tokens_are_not_sent()
    {
        Assert.Equal(3, await _items.CountAsync());
        Assert.Equal("/api/items/CountAsync", _seen.Seen[^1].RequestUri!.PathAndQuery);

        Assert.Equal("hi (cancellable)", await _items.WaitAsync("hi", new CancellationTokenSource().Token));
        Assert.Equal("?text=hi", _seen.Seen[^1].RequestUri!.Query);
    }

    [Fact]
    public async Task One_route_can_serve_GET_DELETE_PUT_and_PATCH_and_each_reaches_its_own_method()
    {
        Assert.Equal("get 5", await _items.GetAsync(5));
        Assert.True(await _items.DeleteAsync(5));
        Assert.Equal("put 5 pen 2", await _items.PutAsync(5, new Item("pen", 2)));
        Assert.Equal("patch 5 - 7", await _items.PatchAsync(5, new ItemPatch(null, 7)));
        Assert.Equal("create pen", await _items.CreateAsync(new Item("pen", 1)));

        Assert.Equal(
            ["GET /api/items/item?id=5", "DELETE /api/items/item?id=5", "PUT /api/items/item", "PATCH /api/items/item", "POST /api/items/CreateAsync"],
            _seen.Seen.Select(r => $"{r.Method} {r.RequestUri!.PathAndQuery}"));
        Assert.Equal([false, false, true, true, true], _seen.Seen.Select(r => r.Content is not null));
    }

    [Fact]
    public async Task Delete_without_a_result_answers_204()
    {
        ItemsService.Cleared = false;
        await _items.ClearAsync();
        Assert.True(ItemsService.Cleared);
        Assert.Equal((HttpStatusCode.NoContent, ""), await Send(HttpMethod.Delete, "/api/items/all"));
    }

    [Fact]
    public async Task Filters_can_change_query_arguments_and_add_to_the_uri()
    {
        var seen = new CountingHandler();
        await using var services = _app.ClientServices(
            s => s.AddSingleton<IRemoteCallFilter>(new LambdaFilter((context, next) =>
            {
                Assert.Equal(HttpMethod.Get, context.Request.Method);
                context["id"] = (int)context["id"]! + 1;
                context.Request.RequestUri = new Uri(context.Request.RequestUri!.OriginalString + "?trace=1", UriKind.Relative);
                return next(context);
            })),
            httpClient: _ => Clients.Over(_app, seen));

        Assert.Equal("get 42", await services.GetRequiredService<IItemsService>().GetAsync(41));
        Assert.Equal("/api/items/item?trace=1&id=42", Assert.Single(seen.Seen).RequestUri!.PathAndQuery);
        Assert.Null(seen.Seen[0].Content);
    }

    [Fact]
    public async Task GET_overloads_keep_their_own_routes()
    {
        Assert.Equal("by name ada", await _items.FindAsync("ada"));
        Assert.Equal("by id 7 page 2", await _items.FindAsync(7, 2));
        Assert.Equal(["/api/items/FindAsync-name?name=ada", "/api/items/FindAsync-id-page?id=7&page=2"],
            _seen.Seen.Select(r => r.RequestUri!.PathAndQuery));
    }

    [Fact]
    public async Task Keyword_parameter_names_travel_without_the_at_sign()
    {
        Assert.Equal("c|5|True", await _items.KeywordsAsync("c", 5, true));
        Assert.Equal("?class=c&event=5&default=true", _seen.Seen[^1].RequestUri!.Query);
        Assert.Equal((HttpStatusCode.OK, "\"d|6|False\""), await Send(HttpMethod.Get, "/api/items/KeywordsAsync?class=d&event=6&default=false"));
    }

    [Fact]
    public async Task Cancelling_a_GET_on_the_client_cancels_the_call()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _items.HangAsync(cts.Token));
    }

    [Fact]
    public async Task Many_GETs_at_once_through_one_proxy_each_get_their_own_answer()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 300).Select(i => _items.GetAsync(i)));
        Assert.Equal(Enumerable.Range(0, 300).Select(i => $"get {i}"), results);
    }

    [Fact]
    public async Task Authorize_protects_GET_and_DELETE_endpoints()
    {
        await using var app = await StartWithHeaderAuthAsync();
        ISecureItems As(string? user, string roles = "") => app.Client<ISecureItems>(h =>
        {
            if (user is not null) h.DefaultRequestHeaders.Add("X-User", user);
            if (roles.Length > 0) h.DefaultRequestHeaders.Add("X-Roles", roles);
        });

        Assert.Equal("anonymous", await As(null).PublicAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Assert.ThrowsAsync<HttpRequestException>(() => As(null).MineAsync(1))).StatusCode);
        Assert.Equal("ada 1", await As("ada").MineAsync(1)); // the service sees the signed-in user on a GET too
        Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<HttpRequestException>(() => As("ada").DropAsync(1))).StatusCode);
        Assert.True(await As("root", "admin").DropAsync(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().GetAsync("/api/secure-items/MineAsync?id=1")).StatusCode);
    }

    // ---- Raw HTTP: what other clients (curl, a browser) see ----

    // Fetch Metadata (CSRF): a SameSite=Lax cookie still goes with a link from another site, so a GET or DELETE endpoint
    // refuses cross-site requests without the X-Blazor-AutoGen header. A CORS fetch without it is refused too: the browser
    // would hide the answer, but the GET would still run. With the header, a cross-origin fetch had to pass a preflight.
    [Theory]
    [InlineData("GET", "cross-site", "navigate", false, HttpStatusCode.Forbidden)]   // a link or redirect on another site
    [InlineData("GET", "cross-site", "no-cors", false, HttpStatusCode.Forbidden)]    // <img src> / <script src>
    [InlineData("GET", "same-site", "navigate", false, HttpStatusCode.Forbidden)]    // a sibling subdomain
    [InlineData("DELETE", "cross-site", "no-cors", false, HttpStatusCode.Forbidden)]
    [InlineData("GET", "cross-site", "cors", false, HttpStatusCode.Forbidden)]       // a simple CORS fetch: no preflight
    [InlineData("GET", "cross-site", "cors", true, HttpStatusCode.OK)]               // the generated client on another origin
    [InlineData("GET", "same-origin", "cors", true, HttpStatusCode.OK)]              // the generated client in the browser
    [InlineData("GET", "same-origin", "cors", false, HttpStatusCode.OK)]
    [InlineData("GET", "same-origin", "navigate", false, HttpStatusCode.OK)]
    [InlineData("GET", "none", "navigate", false, HttpStatusCode.OK)]                // the user typed the URL
    [InlineData("GET", null, null, false, HttpStatusCode.OK)]                        // curl, HttpClient, old browsers
    public async Task Cross_site_requests_without_the_header_are_refused(string method, string? site, string? mode, bool header, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), method == "GET" ? "/api/items/item?id=5" : "/api/items/item?id=0");
        if (site is not null) request.Headers.Add("Sec-Fetch-Site", site);
        if (mode is not null) request.Headers.Add("Sec-Fetch-Mode", mode);
        if (header) request.Headers.Add("X-Blazor-AutoGen", "1");

        var response = await _app.GetTestClient().SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Forbidden)
        {
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("Cross-site requests must be CORS fetches with the X-Blazor-AutoGen header", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task The_generated_client_sends_the_header_with_every_call()
    {
        await _items.CountAsync();
        Assert.Equal("1", Assert.Single(_seen.Seen[^1].Headers.GetValues("X-Blazor-AutoGen")));
    }

    [Fact]
    public async Task AddRemoteServices_RefuseCrossSiteRequests_false_turns_the_check_off()
    {
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(o => o.RefuseCrossSiteRequests = false));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/items/item?id=5");
        request.Headers.Add("Sec-Fetch-Site", "cross-site");
        request.Headers.Add("Sec-Fetch-Mode", "navigate");

        var response = await app.GetTestClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"get 5\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_refused_cross_site_request_never_reaches_the_service()
    {
        ItemsService.Cleared = false;
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/items/all");
        request.Headers.Add("Sec-Fetch-Site", "cross-site");
        request.Headers.Add("Sec-Fetch-Mode", "navigate");
        Assert.Equal(HttpStatusCode.Forbidden, (await _app.GetTestClient().SendAsync(request)).StatusCode);
        Assert.False(ItemsService.Cleared);
    }

    [Theory]
    [InlineData("GET", "/api/items/CountAsync", HttpStatusCode.OK, "3")]
    [InlineData("GET", "/api/items/item?ID=5", HttpStatusCode.OK, "\"get 5\"")]            // names are case-insensitive
    [InlineData("DELETE", "/api/items/item?id=0", HttpStatusCode.OK, "false")]
    [InlineData("GET", "/api/items/item", HttpStatusCode.BadRequest, "Query parameter 'id' is required")] // required value missing
    [InlineData("GET", "/api/items/item?id=abc", HttpStatusCode.BadRequest, "be a valid number")]        // doesn't parse
    [InlineData("GET", "/api/items/item?id=1&id=2", HttpStatusCode.BadRequest, "must appear once")]     // one value expected
    [InlineData("GET", "/api/items/item?id=1.5", HttpStatusCode.BadRequest, "be a valid number")]        // not an integer
    [InlineData("GET", "/api/items/OptionalsAsync?text=a&text=b", HttpStatusCode.BadRequest, "Query parameter 'text' must appear at most once.")]
    [InlineData("GET", "/api/items/CollectionsAsync?ids=1&ids=x", HttpStatusCode.BadRequest, "Query parameter 'ids' has an item that isn't a valid number.")]
    [InlineData("GET", "/api/items/OptionalsAsync?shade=green", HttpStatusCode.OK, """{"number":null,"text":null,"shade":1,"day":null}""")]
    [InlineData("GET", "/api/items/OptionalsAsync?shade=2", HttpStatusCode.OK, """{"number":null,"text":null,"shade":2,"day":null}""")]
    [InlineData("GET", "/api/items/OptionalsAsync?shade=7", HttpStatusCode.BadRequest, "Query parameter 'shade'")]           // not defined
    [InlineData("GET", "/api/items/OptionalsAsync?shade=Red,Green", HttpStatusCode.BadRequest, "Query parameter 'shade'")]   // adds up to Green, but isn't [Flags]
    [InlineData("POST", "/api/items/CountAsync", HttpStatusCode.MethodNotAllowed, "")]     // only the declared method
    [InlineData("HEAD", "/api/items/CountAsync", HttpStatusCode.MethodNotAllowed, "")]
    public async Task Query_endpoints_answer_raw_requests(string method, string uri, HttpStatusCode status, string body)
    {
        var (actualStatus, actualBody) = await Send(new HttpMethod(method), uri);
        Assert.Equal(status, actualStatus);
        if (status == HttpStatusCode.BadRequest) Assert.Contains(body, actualBody); // a problem details body; body is its detail
        else Assert.Equal(body, actualBody);
    }

    [Fact]
    public async Task GET_answers_are_not_stored_by_caches()
    {
        var response = await _app.GetTestClient().GetAsync("/api/items/CountAsync");
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Put_and_patch_read_a_JSON_body_like_POST()
    {
        Assert.Equal((HttpStatusCode.OK, "\"put 5 pen 2\""), await Send(HttpMethod.Put, "/api/items/item", """{"id":5,"item":{"name":"pen","quantity":2}}"""));
        Assert.Equal((HttpStatusCode.OK, "\"patch 5 ink -\""), await Send(HttpMethod.Patch, "/api/items/item", """{"id":5,"patch":{"name":"ink"}}"""));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await Send(HttpMethod.Put, "/api/items/item")).Status);
    }
}
