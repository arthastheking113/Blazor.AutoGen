// Scenarios ported from dotnet/runtime, src/libraries/System.Text.Json/tests/Common:
//   RequiredKeywordTests, PropertyVisibilityTests.InitOnly, PolymorphicTests, ExtensionDataTests, NumberHandlingTests,
//   Ieee754NumericConverterTests, ConstructorTests.Exceptions, CollectionTests.Immutable.Read,
//   CollectionTests.Dictionary.NonStringKey, NullableAnnotationsTests, UnsupportedTypesTests.
// Each value goes through the generated proxy and endpoint and must come back exactly as a direct System.Text.Json round
// trip (web defaults) gives it: the wire adds no differences of its own. Original tests: Licensed to the .NET Foundation
// under one or more agreements. The .NET Foundation licenses them under the MIT license. See THIRD-PARTY-NOTICES.md.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using TestClient.Ported;
using Xunit;
using static Blazor.AutoGen.Tests.TestApp;

namespace Blazor.AutoGen.Tests.Ported;

public sealed class SystemTextJsonConformanceTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private const string Route = "/_remote/TestClient.Ported.IConformanceService/";

    private WebApplication _app = null!;
    private IConformanceService _service = null!;

    public async Task InitializeAsync()
    {
        _app = await StartAsync();
        _service = _app.Client<IConformanceService>();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private static T RoundTrip<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Web), Web)!;

    /// <summary>
    /// Through the wire == direct System.Text.Json, compared as JSON since many types lack equality. An echo crosses
    /// the wire twice (request, then response), so it is compared with two direct round trips.
    /// </summary>
    private static async Task<T> AssertSameAsSystemTextJson<T>(T value, Func<T, Task<T>> call)
    {
        var viaWire = await call(value);
        var direct = RoundTrip(RoundTrip(value));
        Assert.Equal(JsonSerializer.Serialize(direct, Web), JsonSerializer.Serialize(viaWire, Web));
        return viaWire;
    }

    private async Task<(HttpStatusCode Status, string Body)> Post(string method, string json)
    {
        var response = await _app.GetTestClient().PostAsync(Route + method, new StringContent(json, Encoding.UTF8, "application/json"));
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static void AssertInnerException<T>(Exception error) where T : Exception
    {
        for (Exception? e = error; e is not null; e = e.InnerException) if (e is T) return;
        Assert.Fail($"Expected {typeof(T).Name} in the exception chain, got: {error}");
    }

    // ---- RequiredKeywordTests ----

    [Fact]
    public async Task Required_members_round_trip()
    {
        var result = await AssertSameAsSystemTextJson(new RequiredPerson { FirstName = "foo", LastName = "bar" }, _service.RequiredAsync);
        Assert.Equal(("foo", "", "bar"), (result.FirstName, result.MiddleName, result.LastName));
        Assert.Null((await _service.RequiredAsync(new RequiredPerson { FirstName = "foo", LastName = null })).LastName); // required, but nullable
    }

    [Theory]
    [InlineData("""{"value":{"lastName":"bar"}}""")] // FirstName missing
    [InlineData("""{"value":{}}""")]                 // both missing
    public async Task Missing_required_members_are_rejected(string json) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("RequiredAsync", json)).Status);

    [Fact]
    public async Task Duplicate_properties_last_one_wins_by_default() =>
        Assert.Contains("\"firstName\":\"newfoo\"", (await Post("RequiredAsync", """{"value":{"firstName":"foo","firstName":"newfoo","lastName":"b"}}""")).Body);

    // ---- PropertyVisibilityTests.InitOnly ----

    [Fact]
    public async Task Init_only_properties_follow_System_Text_Json_visibility_rules()
    {
        var result = await AssertSameAsSystemTextJson(InitOnly.Sample(), _service.InitOnlyAsync);
        Assert.Equal(1, result.MyInt);
        Assert.Equal(2, result.Renamed);             // [JsonPropertyName("CustomName")]
        Assert.Equal(3, result.IncludedPrivateInit); // [JsonInclude] private init
        Assert.Equal(0, result.NotIncludedPrivateInit); // private init without [JsonInclude]: silently not serialized
        Assert.Equal(0, result.Ignored);             // [JsonIgnore(Always)]
        Assert.Equal(("set", 99), (result.Name, result.Number));
    }

    [Fact]
    public async Task Init_only_defaults_are_kept_when_absent() =>
        Assert.Contains("\"name\":\"DefaultName\"", (await Post("InitOnlyAsync", """{"value":{"number":7}}""")).Body);

    // ---- PolymorphicTests ----

    [Fact]
    public async Task Polymorphic_types_keep_their_derived_type_and_discriminator()
    {
        var dog = Assert.IsType<Dog>(await AssertSameAsSystemTextJson<Animal>(new Dog { Name = "Rex", GoodBoy = true }, _service.AnimalAsync));
        Assert.True(dog.GoodBoy);

        var list = await AssertSameAsSystemTextJson(new List<Animal> { new Cat { Name = "Tom", Lives = 9 }, new Dog { Name = "Rex" } }, _service.AnimalsAsync);
        Assert.IsType<Cat>(list[0]);
        Assert.Equal(9, ((Cat)list[0]).Lives);
        Assert.IsType<Dog>(list[1]);

        Assert.Contains("\"$kind\":\"dog\"", (await Post("AnimalAsync", """{"value":{"$kind":"dog","name":"Rex","goodBoy":true}}""")).Body);
    }

    [Fact]
    public async Task Without_polymorphism_attributes_only_the_declared_type_is_sent()
    {
        var result = await AssertSameAsSystemTextJson<Shape>(new Circle { Label = "c", Radius = 2 }, _service.ShapeAsync);
        Assert.IsNotType<Circle>(result); // same as System.Text.Json: Radius is lost
        Assert.Equal("c", result.Label);
    }

    [Fact]
    public async Task Object_typed_members_come_back_as_JsonElement()
    {
        var result = await AssertSameAsSystemTextJson(new Bag { Anything = new Dictionary<string, int> { ["a"] = 1 } }, _service.BagAsync);
        var element = Assert.IsType<JsonElement>(result.Anything);
        Assert.Equal(1, element.GetProperty("a").GetInt32());
    }

    [Theory]
    [InlineData("""{"value":{"$kind":"horse","name":"x"}}""")] // unknown discriminator
    [InlineData("""{"value":{"name":"x"}}""")]                 // abstract base, no discriminator
    public async Task Unknown_or_missing_discriminators_are_rejected(string json) =>
        Assert.NotEqual(HttpStatusCode.OK, (await Post("AnimalAsync", json)).Status);

    // ---- ExtensionDataTests ----

    [Fact]
    public async Task Extension_data_round_trips_and_is_flattened()
    {
        var (status, body) = await Post("OverflowAsync", """{"value":{"known":1,"MyIntMissing":2,"nested":{"x":[1,2]}}}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("""{"known":1,"MyIntMissing":2,"nested":{"x":[1,2]}}""", body); // overflow keys keep their casing

        var result = await AssertSameAsSystemTextJson(
            new WithOverflow { Known = 1, Extra = new() { ["extra"] = JsonSerializer.SerializeToElement(new[] { 1, 2 }) } }, _service.OverflowAsync);
        Assert.Equal(2, result.Extra!["extra"].GetArrayLength());

    }

    [Fact]
    public async Task JsonObject_extension_data_is_broken_before_System_Text_Json_11_which_BAG015_warns_about()
    {
        var value = new WithJsonObjectOverflow { Id = 1, Extra = new JsonObject { ["nested"] = true } };
        if (Environment.Version.Major < 11)
        {
            // System.Text.Json 8, 9 and 10 write {"id":1,{"nested":true}}: invalid JSON, so the server rejects the request.
            Assert.Equal("{\"id\":1,{\"nested\":true}}", JsonSerializer.Serialize(value, Web));
            var error = await Assert.ThrowsAsync<HttpRequestException>(() => _service.JsonObjectOverflowAsync(value));
            Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        }
        else
        {
            Assert.True((bool)(await AssertSameAsSystemTextJson(value, _service.JsonObjectOverflowAsync)).Extra!["nested"]!);
        }
    }

    // ---- ConstructorTests ----

    [Fact]
    public async Task Constructors_bind_case_insensitively_and_records_honour_ignored_parameters()
    {
        Assert.Equal(1.5m, (await AssertSameAsSystemTextJson(new WithCtor(1.5m, "x"), _service.CtorAsync)).MyDecimal);
        Assert.Contains("\"myDecimal\":1", (await Post("CtorAsync", """{"VALUE":{"MYDECIMAL":1,"NAME":"x"}}""")).Body);

        var record = await AssertSameAsSystemTextJson(new PositionalRecord(7, "seven", Secret: "hidden"), _service.RecordAsync);
        Assert.Equal((7, "seven", (string?)null), (record.Id, record.Name, record.Secret)); // [property: JsonIgnore]
    }

    [Fact]
    public async Task Wrong_types_in_constructor_parameters_are_rejected() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("CtorAsync", """{"value":{"myDecimal":"bad","name":"x"}}""")).Status);

    // ---- NumberHandlingTests / Ieee754NumericConverterTests ----

    [Fact]
    public async Task Numbers_at_their_limits_round_trip()
    {
        await AssertSameAsSystemTextJson(new Numbers
        {
            Half = Half.MaxValue, Int128 = Int128.MinValue, UInt128 = UInt128.MaxValue, Decimal = decimal.MaxValue,
            Long = long.MinValue, ULong = ulong.MaxValue, Double = double.Epsilon, Float = float.MaxValue,
            Byte = byte.MaxValue, SByte = sbyte.MinValue, Short = short.MinValue, UShort = ushort.MaxValue,
        }, _service.NumbersAsync);
        await AssertSameAsSystemTextJson(new Numbers { Double = double.MaxValue, Decimal = 0.0000000000000000000000000001m }, _service.NumbersAsync);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(-0.0)]
    [InlineData(1e308)]
    [InlineData(5e-324)]
    [InlineData(123456789.123456789)]
    public async Task Doubles_round_trip_exactly(double value) =>
        Assert.Equal(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(await _service.DoubleAsync(value)));

    [Theory]
    [InlineData("""{"value":"2.5"}""", "2.5")] // web defaults: numbers may be quoted on input
    [InlineData("""{"value":2.5}""", "2.5")]
    public async Task Quoted_numbers_are_accepted_under_web_defaults(string json, string expected) =>
        Assert.Equal(expected, (await Post("DoubleAsync", json)).Body);

    [Fact]
    public async Task Quoted_NaN_is_read_under_web_defaults_but_cannot_be_written_back()
    {
        // AllowReadingFromString accepts "NaN"; writing NaN needs AllowNamedFloatingPointLiterals, so the echo fails.
        Assert.True(double.IsNaN(JsonSerializer.Deserialize<double>("\"NaN\"", Web)));
        Assert.Equal(HttpStatusCode.InternalServerError, (await Post("DoubleAsync", """{"value":"NaN"}""")).Status);
    }

    [Theory]
    [InlineData("""{"value":"abc"}""")]
    [InlineData("""{"value":"1.5abc"}""")]
    [InlineData("""{"value":"1e999999"}""")]
    public async Task Invalid_quoted_numbers_and_named_literals_are_rejected_by_default(string json) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("DoubleAsync", json)).Status);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public async Task NaN_and_infinity_fail_by_default_and_work_when_both_sides_allow_them(double value)
    {
        AssertInnerException<ArgumentException>(await Assert.ThrowsAnyAsync<Exception>(() => _service.DoubleAsync(value)));

        static void Allow(JsonSerializerOptions o) => o.NumberHandling |= System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals;
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(o => Allow(o.Json)));
        var result = await app.Client<IConformanceService>(json: Allow).DoubleAsync(value);
        Assert.Equal(value, result);
    }

    // ---- Special values ----

    [Fact]
    public async Task Dates_times_guids_uris_versions_chars_bytes_and_enums_round_trip()
    {
        var result = await AssertSameAsSystemTextJson(new Values
        {
            Utc = new DateTime(2026, 11, 29, 10, 20, 30, 123, DateTimeKind.Utc).AddTicks(4567),
            Local = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Local),
            Unspecified = new DateTime(2026, 6, 7, 8, 9, 10, DateTimeKind.Unspecified),
            Offset = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.FromHours(7)),
            Date = DateOnly.MaxValue, Time = TimeOnly.MaxValue, Span = TimeSpan.MinValue,
            Guid = Guid.NewGuid(), Absolute = new Uri("https://example.com/a?b=c#d"), Relative = new Uri("x/y", UriKind.Relative),
            Version = new Version(8, 0, 1, 2), Char = 'í', Bytes = [0, 1, 254, 255],
            Text = "quote \" backslash \\ tab \t newline \n null \0 emoji 😀 我",
            Flags = Permissions.Read | Permissions.Admin, Undefined = (Color)42,
        }, _service.ValuesAsync);

        Assert.Equal(DateTimeKind.Utc, result.Utc.Kind);
        Assert.Equal(TimeSpan.FromHours(7), result.Offset.Offset);
        Assert.Equal((Color)42, result.Undefined);
        Assert.Equal(Permissions.Read | Permissions.Admin, result.Flags);
    }

    [Theory]
    [InlineData("")]
    [InlineData("😀😀")]
    [InlineData("<script>alert('x')</script>&")]
    [InlineData("\u0000\u001f\u007f")]
    public async Task Strings_round_trip_exactly(string text) =>
        Assert.Equal(text, await _service.TextAsync(text));

    [Fact]
    public async Task Large_strings_and_byte_arrays_round_trip()
    {
        var text = new string('x', 1_000_000);
        Assert.Equal(text, await _service.TextAsync(text));
        var bytes = Enumerable.Range(0, 200_000).Select(i => (byte)i).ToArray();
        Assert.Equal(bytes, (await _service.ValuesAsync(new Values { Bytes = bytes })).Bytes);
    }

    // ---- CollectionTests ----

    [Fact]
    public async Task Collections_round_trip_like_System_Text_Json()
    {
        var result = await AssertSameAsSystemTextJson(new Collections
        {
            ImmutableArray = [1, 2], ImmutableList = ["a", "b"], ImmutableDictionary = ImmutableDictionary<string, int>.Empty.Add("k", 1),
            ImmutableHashSet = [3, 4], ImmutableSortedSet = [9, 1, 5], ImmutableStack = ImmutableStack.Create(1, 2, 3),
            ImmutableQueue = ImmutableQueue.Create(1, 2, 3), Stack = new Stack<int>([1, 2, 3]), Queue = new Queue<int>([1, 2, 3]),
            HashSet = ["x", "y"], SortedSet = [3, 1, 2], LinkedList = new LinkedList<int>([1, 2]),
            ConcurrentDictionary = new ConcurrentDictionary<string, int>(new Dictionary<string, int> { ["c"] = 3 }),
            ConcurrentQueue = new ConcurrentQueue<int>([5, 6]), Pair = new("p", 1), Jagged = [[1, 2], [], [3]],
            NullableItems = [1, null, 3], ReadOnlyDictionary = new Dictionary<string, string> { ["r"] = "o" },
            Memory = new byte[] { 1, 2, 3 },
        }, _service.CollectionsAsync);

        Assert.Equal(new[] { 1, 5, 9 }, result.ImmutableSortedSet!);
        Assert.Equal(new[] { 1, 2, 3 }, result.Queue!);
        // Two hops reverse a stack twice, so the caller gets its own order back...
        Assert.Equal(new[] { 3, 2, 1 }, result.Stack!);
        Assert.Equal(new[] { 3, 2, 1 }, result.ImmutableStack!);
    }

    [Fact]
    public async Task The_server_receives_a_stack_in_reverse_order_which_BAG008_warns_about()
    {
        // ...but the server sees it flipped: System.Text.Json writes a stack top-first and pushes items back in that
        // order. The client sends [3,2,1] for a stack whose top is 3; the server's stack has 1 on top.
        var (status, body) = await Post("CollectionsAsync", """{"value":{"immutableArray":[],"stack":[3,2,1]}}""");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("\"stack\":[1,2,3]", body);
    }

    [Fact]
    public async Task Non_string_dictionary_keys_round_trip()
    {
        var result = await AssertSameAsSystemTextJson(new Keys
        {
            Bool = new() { [true] = 1 }, Enum = new() { [Color.Blue] = 1, [(Color)(-1)] = 2 },
            Flags = new() { [Permissions.Read | Permissions.Write] = 1 },
            DateTime = new() { [DateTime.MaxValue] = 1 }, DateTimeOffset = new() { [DateTimeOffset.MaxValue] = 1 },
            TimeSpan = new() { [TimeSpan.MaxValue] = 1 }, Guid = new() { [Guid.Empty] = 1 },
            Version = new() { [new Version(8, 0, 0)] = 1 }, Uri = new() { [new Uri("https://example.com")] = 1 },
            Char = new() { [char.MaxValue] = 1 }, Int128 = new() { [Int128.MinValue] = 1 }, Half = new() { [Half.MinValue] = 1 },
            Long = new() { [long.MinValue] = "min" },
        }, _service.KeysAsync);
        Assert.Equal(2, result.Enum![(Color)(-1)]);
    }

    [Fact]
    public async Task Dictionary_keys_that_do_not_parse_are_rejected() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("KeysAsync", """{"value":{"long":{"1.1":"x"}}}""")).Status);

    // ---- NullableAnnotationsTests ----

    [Fact]
    public async Task Nullable_annotations_are_not_enforced_by_default_and_are_when_both_sides_opt_in()
    {
        Assert.Contains("\"nonNullable\":null", (await Post("NullableAsync", """{"value":{"nonNullable":null}}""")).Body);

#if NET9_0_OR_GREATER // RespectNullableAnnotations is new in System.Text.Json 9
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(o => o.Json.RespectNullableAnnotations = true));
        var strict = await app.GetTestClient().PostAsync(Route + "NullableAsync", new StringContent("""{"value":{"nonNullable":null}}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, strict.StatusCode);
#endif
    }

    // Unknown members of your own DTOs are ignored, as System.Text.Json does by default. An unknown parameter is a
    // 400: it is almost always a parameter renamed since the client was built, which would otherwise arrive as null.
    [Fact]
    public async Task Unmapped_members_of_DTOs_are_ignored_but_unknown_parameters_are_rejected()
    {
        Assert.Equal(HttpStatusCode.OK, (await Post("NullableAsync", """{"value":{"nonNullable":"a","unknown":{"deep":[1]}}}""")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("NullableAsync", """{"value":{"nonNullable":"a"},"extra":1}""")).Status);
    }

    // ---- JsonElement / JsonNode ----

    [Fact]
    public async Task JsonElement_and_JsonNode_round_trip()
    {
        var element = JsonDocument.Parse("""{"a":[1,"two",{"b":null}],"c":1.5e3}""").RootElement;
        Assert.Equal(element.GetRawText(), (await _service.ElementAsync(element)).GetRawText());

        var node = JsonNode.Parse("""{"a":[1,"two",{"b":null}]}""");
        Assert.Equal(node!.ToJsonString(), (await _service.JsonNodeAsync(node))!.ToJsonString());
        Assert.Null(await _service.JsonNodeAsync(null));
    }

    // ---- UnsupportedTypesTests and depth ----

    [Fact]
    public async Task Unsupported_types_fail_loudly_before_anything_is_sent() =>
        AssertInnerException<NotSupportedException>(await Assert.ThrowsAnyAsync<Exception>(() => _service.UnsupportedAsync(new HasType { Type = typeof(string) })));

    [Fact]
    public async Task Cycles_fail_loudly_instead_of_hanging()
    {
        var node = new Node { Value = 1 };
        node.Next = node;
        AssertInnerException<JsonException>(await Assert.ThrowsAnyAsync<Exception>(() => _service.NodeAsync(node)));
    }

    [Fact]
    public async Task Nesting_deeper_than_64_fails_by_default_and_works_when_both_sides_raise_MaxDepth()
    {
        Node Chain(int depth) { var head = new Node(); var n = head; for (var i = 0; i < depth; i++) n = n.Next = new Node { Value = i }; return head; }

        AssertInnerException<JsonException>(await Assert.ThrowsAnyAsync<Exception>(() => _service.NodeAsync(Chain(100))));

        static void Deep(JsonSerializerOptions o) => o.MaxDepth = 256;
        await using var app = await StartAsync(b => b.Services.AddRemoteServices(o => Deep(o.Json)));
        var result = await app.Client<IConformanceService>(json: Deep).NodeAsync(Chain(100));
        var depth = 0;
        for (var n = result.Next; n is not null; n = n.Next) depth++;
        Assert.Equal(100, depth);
    }
}
