using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TestClient;
using TestContracts;
using Xunit;

namespace Blazor.AutoGen.Tests;

/// <summary>
/// [ClientOnly] methods that call [Remote] interfaces: TestClient.RemoteFromBrowser runs with the .NET clients and, in node, as
/// JavaScript, against one real server, which must get the same requests and give both the same results.
/// </summary>
public class ClientOnlyRemoteTests : IAsyncLifetime
{
    private readonly ConcurrentQueue<string> _requests = new();
    private WebApplication _app = null!;
    private ServiceProvider _client = null!;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync(b => b.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0"), pipeline: a => a.Use(async (context, next) =>
        {
            context.Request.EnableBuffering();
            var body = await new StreamReader(context.Request.Body, leaveOpen: true).ReadToEndAsync();
            context.Request.Body.Position = 0;
            var type = context.Request.ContentType;
            if (type?.StartsWith("multipart/", StringComparison.Ordinal) == true)
            {
                // (Each client makes a boundary of its own: what the parts say.)
                var form = await context.Request.ReadFormAsync();
                type = type[..type.IndexOf(';')] + " " + string.Join(";", form.Select(f => f.Key + "=" + (f.Key == "json" ? System.Text.Json.Nodes.JsonNode.Parse(f.Value.ToString())!.ToJsonString() : f.Value))) + " " + string.Join(";", form.Files.Select(f => f.Name + "=" + new StreamReader(f.OpenReadStream()).ReadToEnd()));
                (body, context.Request.Body.Position) = ("", 0);
            }
            _requests.Enqueue($"{context.Request.Method} {context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestFeature>()!.RawTarget} {context.Request.Headers["X-Blazor-AutoGen"]} {type} {(body.Length == 0 ? "" : System.Text.Json.Nodes.JsonNode.Parse(body)!.ToJsonString())}"); // (whatever its escapes)
            await next();
        }));
        var address = new Uri(_app.Urls.First() + "/");
        _client = _app.ClientServices(httpClient: _ => new HttpClient { BaseAddress = address });
    }

    public async Task DisposeAsync()
    {
        await _client.DisposeAsync();
        await _app.DisposeAsync();
    }

    private T Client<T>() where T : notnull => _client.GetRequiredService<T>();

    [Fact]
    public Task Query_strings_bodies_and_results_are_the_dotnet_clients() =>
        Same("Queries", () => RemoteFromBrowser.Queries(Client<IItemsService>(), Client<IAdvancedService>()));

    [Fact]
    public Task Routes_overloads_inherited_methods_and_other_projects_names_are_the_dotnet_clients() =>
        Same("Routed", () => RemoteFromBrowser.Routed(Client<ITenantOrders>(), Client<ICatalogService>(), Client<IInventoryService>(), Client<IPersonRepository>(), Client<Outer.INestedService>(), Client<IReportService>()));

    [Fact]
    public Task Errors_and_cancellation_are_the_dotnet_clients() =>
        Same("Failures", () => RemoteFromBrowser.Failures(Client<IFaultService>(), Client<IItemsService>(), Client<ICalculator>(), Client<IPersonRepository>(), Client<IAdvancedService>()));

    [Fact]
    public Task Streamed_items_are_the_dotnet_clients() =>
        Same("Streams", () => RemoteFromBrowser.Streams(Client<IStreamingService>(), Client<IFaultService>()));

    [Fact]
    public Task Files_are_the_dotnet_clients() =>
        Same("Files", () => RemoteFromBrowser.Files(Client<IStreamingService>()));

#if NET10_0_OR_GREATER
    // C# 14, which the compiler these tests drive can't read: built by the SDK's, with TestClient.
    [Fact]
    public async Task Extension_blocks_run_as_in_dotnet()
    {
        var expected = await ExtensionBlocks.Run();
        var script = BlazorAutoGenScripts.Script + "\nBlazorAutoGen.Test = BlazorAutoGen['TestClient.ExtensionBlocks'];";
        if (await Task.Run(() => ClientOnlyTests.InNode(script, "Test")) is { } result) Assert.Equal(expected, result);
    }

    // (C# 13)
    [Fact]
    public async Task Params_collections_run_as_in_dotnet()
    {
        var script = BlazorAutoGenScripts.Script + "\nBlazorAutoGen.Test = BlazorAutoGen['TestClient.ParamsCollections'];";
        if (await Task.Run(() => ClientOnlyTests.InNode(script, "Test")) is { } result) Assert.Equal(ParamsCollections.Run(), result);
    }

    // C# 14's partial constructors and events, operators that change their object, and 'field'.
    [Fact]
    public async Task New_members_run_as_in_dotnet()
    {
        var script = BlazorAutoGenScripts.Script + "\nBlazorAutoGen.Test = BlazorAutoGen['TestClient.NewMembers'];";
        if (await Task.Run(() => ClientOnlyTests.InNode(script, "Test")) is { } result) Assert.Equal(NewMembers.Run(), result);
    }
#endif

    // The requests in the order they came, but for those made at once (Task.WhenAll), which come in any order: neighbors to one
    // endpoint, put in the order of their bodies.
    private string[] Sent()
    {
        var all = _requests.ToArray();
        static string Endpoint(string request) => string.Join(' ', request.Split(' ').Take(2));
        for (var i = 0; i < all.Length;)
        {
            var end = i + 1;
            while (end < all.Length && Endpoint(all[end]) == Endpoint(all[i])) end++;
            Array.Sort(all, i, end - i, StringComparer.Ordinal);
            i = end;
        }
        return all;
    }

    private async Task Same(string method, Func<Task<string>> dotnet)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; // (node's Intl has no numbers here: see InNode)
        try
        {
            var expected = await dotnet();
            var sent = Sent();
            _requests.Clear();
            var names = string.Join(", ", typeof(RemoteFromBrowser).GetMethod(method)!.GetParameters().Select(p => "'" + p.ParameterType.FullName + "'")); // (as the Js helper passes them)
            var script = "{ const f = fetch; globalThis.fetch = (u, i) => f(new URL(u, '" + _app.Urls.First() + "/'), i); }\n" + BlazorAutoGenScripts.Script
                         + "\nBlazorAutoGen.Test = { Run: () => BlazorAutoGen['TestClient.RemoteFromBrowser']." + method + "(" + names + ") };";
            if (await Task.Run(() => ClientOnlyTests.InNode(script, "Test")) is not { } result) return; // no node here
            Assert.Equal(expected.Replace("\r\n", "\n"), result);
            Assert.Equal(sent, Sent());
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    // A file picked in an <input type="file">: its name, size, type and bytes, sent as a Stream.
    [Fact]
    public async Task A_picked_file_is_sent()
    {
        var (_, output) = ClientOnlyTests.Run("""
            using System.IO;
            using Blazor.AutoGen.Browser;
            [Remote] public interface IUploads { Task<string> SendAsync(Stream content, string name); }
            [ClientOnly]
            public static partial class Ui
            {
                public static async Task<string> Run(IUploads uploads)
                {
                    var input = Dom.GetById("pick")!;
                    var file = input.Files[0];
                    var none = Dom.GetById("other")!.Files.Length;
                    return none + "," + input.Files.Length + "," + file.Size + "," + file.ContentType + "," + await file.ReadTextAsync() + "," + await uploads.SendAsync(new MemoryStream(await file.ReadAsync()), file.Name);
                }
            }
            """);
        var script = """
            globalThis.document = { getElementById: id => id === "pick" ? { files: [new File(["h\u00e9"], "a.txt", { type: "text/plain" })] } : {} };
            globalThis.fetch = async (u, i) => { const f = i.body.get("content"); return new Response(JSON.stringify(i.body.get("json") + " " + [...new Uint8Array(await f.arrayBuffer())]), { headers: { "content-type": "application/json" } }); };

            """ + ClientOnlyTests.Bundle(output) + "\nBlazorAutoGen.Test = { Run: () => BlazorAutoGen.Ui.Run('IUploads') };";
        if (await Task.Run(() => ClientOnlyTests.InNode(script, "Test")) is { } text) Assert.Equal("0,1,3,text/plain,hé,{\"name\":\"a.txt\"} 104,195,169", text);
    }

    // ---- What the shared contracts don't have: the script of these, with a server that is a few lines of JavaScript.

    private const string Shapes = """
        using System.Net.Http;
        using Blazor.AutoGen.Browser;
        public interface ICrud<T, K> { Task<string> GetAsync(K id); Task<string> SaveAsync(T item); }
        public record Aa(int X);
        [Remote] public interface IAs : ICrud<Aa, int> { }
        [Remote("bees")] public interface IBs : ICrud<string, string> { }
        [Remote] public interface IReads { Task<string> GetOneAsync(int id); }
        [Remote] public interface IWrites : IReads { Task<string> AddAsync(string x); }
        [Remote] public interface ISlow { IAsyncEnumerable<int> ItemsAsync(CancellationToken c); Task<int> GetAsync(CancellationToken c); }
        [Remote] public interface ITicks { IAsyncEnumerable<int> GetIntsAsync(int[] of); IAsyncEnumerable<Aa> AsAsync(); IAsyncEnumerable<string> TextsAsync(); Task FailAsync(string how); }
        [RemoteException] public class NamedException(string m) : Exception(m + "!") { public string Hint { get; } = "HINT-1"; }
        [RemoteException] public class OtherException : Exception { public string Where { get; } = "SECRET-1"; public OtherException(string m) : base(m + "?") { Where = Environment.MachineName; } }
        [RemoteException] public class HelpedException(string m) : Exception(Mk(m)) { private static string Mk(string x) => x + Environment.MachineName; }
        public static class More { public static async Task<string> Both<T, K>(ICrud<T, K> c, K id, T item) => await c.GetAsync(id) + await c.SaveAsync(item); }

        """;

    private static string? Shaped(string method, string fetch, string arguments)
    {
        GeneratorTests.Driver().RunGeneratorsAndUpdateCompilation(GeneratorTests.Compile(Shapes + "[ClientOnly] public static partial class Ui { " + method + " }", ProjectKind.Server), out var output, out var diagnostics);
        Assert.True(diagnostics.All(d => d.Severity != Microsoft.CodeAnalysis.DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
        var script = ClientOnlyTests.Bundle(output);
        Assert.DoesNotContain("SECRET-1", script);
        return ClientOnlyTests.InNode("globalThis.fetch = " + fetch + ";\n" + script + "\nBlazorAutoGen.Test = { Run: () => BlazorAutoGen.Ui.Run(" + arguments + ") };", "Test");
    }

    // The server says what it was asked.
    private const string Echo = "async (u, i) => new Response(JSON.stringify(i.method + ' ' + u + ' ' + (i.body ?? '') + ';'), { headers: { 'content-type': 'application/json' } })";

    // A client passed as an interface that isn't [Remote], or as a [Remote] one it derives from: its own endpoint, as in .NET.
    [Fact]
    public void A_client_seen_as_a_base_interface_calls_its_own_endpoints()
    {
        const string code = """
            public static async Task<string> Run(IAs a, IBs b, IReads r, IWrites w)
            {
                ICrud<Aa, int> crud = a;
                IReads read = w;
                var all = await More.Both(a, 1, new Aa(2)) + await More.Both(b, "k", "v") + await crud.GetAsync(3);
                foreach (var x in new List<IReads> { r, read }) all += await x.GetOneAsync(4) + (x is IWrites) + (x is IWrites q ? await q.AddAsync("z") : "");
                return all;
            }
            """;
        if (Shaped(code, Echo, "'IAs', 'IBs', 'IReads', 'IWrites'") is { } text)
            Assert.Equal("GET _remote/IAs/GetAsync?id=1 ;POST _remote/IAs/SaveAsync {\"item\":{\"x\":2}};GET bees/GetAsync?id=k ;POST bees/SaveAsync {\"item\":\"v\"};GET _remote/IAs/GetAsync?id=3 ;"
                + "GET _remote/IReads/GetOneAsync?id=4 ;FalseGET _remote/IWrites/GetOneAsync?id=4 ;TruePOST _remote/IWrites/AddAsync {\"x\":\"z\"};", text);
    }

    // The server flushes an item (with a space after it) and makes the next: the item is there at once, not with the next comma;
    // and those before an error aren't lost.
    [Fact]
    public void A_streamed_item_arrives_before_the_next_is_made()
    {
        const string code = """
            public static async Task<string> Run(ITicks t)
            {
                var log = "";
                var of = new[] { 1 };
                var ints = t.GetIntsAsync(of);
                of[0] = 2; // (the body is written when enumeration starts, as in .NET)
                try { await foreach (var i in ints) log += i + ";"; } catch (System.IO.IOException e) { log += e.GetType().Name + ";"; }
                await foreach (var a in t.AsAsync()) log += a.X + ";";
                await foreach (var s in t.TextsAsync()) log += s + ";";
                return log + await JsObject.Global("window").CallAsync<string>("seen");
            }
            """;
        const string server = """
            async (u, i) => {
              const parts = u.includes("Ints") ? ["[1 ", ",22 ", ", 3 ", null] : u.includes("AsAsync") ? ["[{\"x\":1}", ",{\"x\":2} ", "]"] : ["[\"a,\\", "\"]\" ", ",\"b\"", "]"];
              const e = new TextEncoder(), log = globalThis.log ??= [];
              log.push(i.method + " " + u + (i.body ?? "")); globalThis.seen = async () => log.join("|");
              return new Response(new ReadableStream({ async pull(c) { const p = parts.shift(); if (p === void 0) return c.close(); if (p === null) return c.error(new TypeError("lost")); c.enqueue(e.encode(p)); await new Promise(r => setTimeout(r, 30)); } }, { highWaterMark: 0 }), { headers: { "content-type": "application/json" } });
            }
            """;
        if (Shaped(code, server, "'ITicks'") is { } text)
            Assert.Equal("1;22;3;HttpIOException;1;2;a,\"];b;POST _remote/ITicks/GetIntsAsync{\"of\":[2]}|POST _remote/ITicks/AsAsync{}|POST _remote/ITicks/TextsAsync{}", text);
    }

    // An exception no code here names is still itself, though its constructor can't run here; and the script (which anyone can read)
    // has what an exception starts with only when code here names it.
    [Fact]
    public void Remote_exceptions_that_cant_be_made_here_dont_stop_the_calls()
    {
        const string code = """
            public static async Task<string> Run(ITicks t)
            {
                var log = "";
                try { await t.FailAsync("a"); } catch (NamedException e) { log += e.Message + e.Hint + ";"; }
                try { await t.FailAsync("b"); } catch (HttpRequestException) { log += "http"; } catch (Exception e) { log += e.GetType().Name + ":" + e.Message; }
                return log;
            }
            """;
        const string server = "async (u, i) => new Response(JSON.stringify({ detail: 'd', exception: i.body.includes('a') && !i.body.includes('b') ? 'NamedException' : 'OtherException' }), { status: 400, headers: { 'content-type': 'application/problem+json' } })";
        if (Shaped(code, server, "'ITicks'") is { } text) Assert.Equal("d!HINT-1;OtherException:d?", text);
    }

    // Whatever words the browser has for it.
    [Theory]
    [InlineData("async () => { throw new TypeError('some words'); }")]
    [InlineData("async () => new Response(new ReadableStream({ pull(c) { c.error(new TypeError('other words')); } }), { headers: { 'content-type': 'application/json' } })")]
    public void A_connection_lost_is_an_HttpRequestException(string server)
    {
        const string code = """
            public static async Task<string> Run(IReads r)
            {
                try { return await r.GetOneAsync(1); } catch (HttpRequestException e) { return "lost" + (e.StatusCode is null); }
            }
            """;
        if (Shaped(code, server, "'IReads'") is { } text) Assert.Equal("lostTrue", text);
    }

    // Cut off after a null, the list isn't whole.
    [Theory]
    [InlineData("[null", "null;JsonException")]
    [InlineData("[{\\\"x\\\":1},null]", "1;null;end")]
    [InlineData("[{\\\"x\\\":1}", "1;JsonException")]
    [InlineData("null", "end")]
    public void A_streamed_list_cut_off_is_an_error(string json, string expected)
    {
        const string code = """
            public static async Task<string> Run(ITicks t)
            {
                var log = "";
                try { await foreach (var a in t.AsAsync()) log += (a is null ? "null" : "" + a.X) + ";"; return log + "end"; } catch (System.Text.Json.JsonException) { return log + "JsonException"; }
            }
            """;
        if (Shaped(code, "async () => new Response(\"" + json + "\", { headers: { 'content-type': 'application/json' } })", "'ITicks'") is { } text) Assert.Equal(expected, text);
    }

    // As HttpClient says it: canceled before it began, or on its way.
    [Fact]
    public void A_canceled_call_says_when()
    {
        const string code = """
            public static async Task<string> Run(ISlow s)
            {
                var c = new CancellationTokenSource();
                var asked = s.GetAsync(c.Token);
                c.Cancel();
                var log = "";
                try { await asked; } catch (TaskCanceledException e) { log += e.Message; }
                try { await s.GetAsync(c.Token); } catch (TaskCanceledException e) { log += e.Message; }
                var late = new CancellationTokenSource(20);
                try { await foreach (var x in s.ItemsAsync(late.Token)) log += x; } catch (TaskCanceledException e) { log += e.Message; }
                return log;
            }
            """;
        if (Shaped(code, "(u, i) => new Promise((y, n) => { const no = () => n(new DOMException('x', 'AbortError')); if (i.signal.aborted) no(); else i.signal.addEventListener('abort', no); })", "'ISlow'") is { } text)
            Assert.Equal("The operation was canceled.A task was canceled.The operation was canceled.", text);
    }

    // app.MapGroup("/api").MapRemoteServices(): the services are beside the script, wherever the page is.
    [Theory]
    [InlineData("https://shop.test/api/_blazor-autogen/client.js?v=1", "https://shop.test/api/")]
    [InlineData("https://shop.test/_blazor-autogen/client.js?v=1", "https://shop.test/")]
    [InlineData("https://cdn.test/_blazor-autogen/client.js?v=1", "")]
    [InlineData("https://shop.test/js/bundle.js", "")]
    public void Calls_go_where_the_script_is_from(string script, string prefix)
    {
        const string code = "public static async Task<string> Run(ITicks t) { try { await foreach (var a in t.AsAsync()) { } return \"\"; } catch (Exception e) { return e.Message; } }";
        if (Shaped(code, "async u => { throw new Error(u); };\nglobalThis.document = { currentScript: { src: '" + script + "' }, location: { origin: 'https://shop.test' }, addEventListener() { } }", "'ITicks'") is { } text)
            Assert.StartsWith(prefix + "_remote/", text);
    }
}
