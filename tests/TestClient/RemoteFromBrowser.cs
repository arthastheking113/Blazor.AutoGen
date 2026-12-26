using System.Net;
using Blazor.AutoGen;
using TestContracts;

namespace TestClient;

/// <summary>.NET code that isn't marked [ClientOnly]: translated where a [ClientOnly] method calls it, with the calls it makes itself.</summary>
public static class Rows
{
    public static string Text(this Scalars s) =>
        string.Join("|", s.Text, s.Flag, s.Letter, s.S8, s.U8, s.S16, s.U16, s.S32, s.U32, s.S64, s.U64, s.F32.ToString("R"), s.F64, s.Money);

    public static async Task<string> TotalAsync(IItemsService items, ICalculator calculator) =>
        "total " + await calculator.AddAsync(await items.CountAsync(), 4);
}

/// <summary>Holds a [Remote] interface, as a view model or a store does.</summary>
public class Store(ICatalogService catalog)
{
    public List<string> Found { get; } = new();

    public async Task FindAsync(string name) => Found.Add(await catalog.FindAsync(name));
}

/// <summary>
/// Calls through [Remote] interfaces, which the tests run twice against one server: with the .NET clients, and as the
/// JavaScript made of them. What's sent and what comes back must be the same.
/// </summary>
[ClientOnly]
public static partial class RemoteFromBrowser
{
    private static async Task<string> Try(Func<Task<string>> f)
    {
        try { return await f(); }
        catch (OrderLockedException e) { return "locked: " + e.Message; }
        catch (OrderConflictException e) { return "conflict: " + e.Message; }
        catch (HttpRequestException e) { return "http " + (e.StatusCode == HttpStatusCode.NotFound ? "none" : "" + (int?)e.StatusCode) + ": " + e.Message; }
        catch (ArgumentException e) { return "argument: " + e.Message; }
        catch (OperationCanceledException) { return "canceled"; }
    }

    public static async Task<string> Queries(IItemsService items, IAdvancedService advanced)
    {
        var log = new List<string>();
        foreach (var text in new[] { "", "a b&c=d+e%/?#", "ünï 漢字 😀 !'()*~-_." })
        {
            log.Add((await items.ScalarsAsync(text, true, '&', -5, 200, -300, 60000, int.MinValue, uint.MaxValue, long.MinValue, ulong.MaxValue, 0.1f, 1e-7, 12.340m)).Text());
            log.Add((await items.ScalarsAsync(text, false, 'é', sbyte.MaxValue, 0, 0, 0, 0, 0, 0, 0, float.MaxValue, -1.7976931348623157E+308, -0.5m)).Text());
        }
        var t = await items.TimesAsync(new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"), new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Local).AddTicks(1234567),
            new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc), new DateTime(2026, 3, 4), new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromMinutes(-210)),
            new DateOnly(1, 2, 3), new TimeOnly(4, 5, 6, 7), new TimeSpan(-1, 2, 3, 4, 5), Shade.Blue, Access.Read | Access.Write);
        log.Add($"{t.Id} {t.Local:O} {t.Utc:O} {t.Unspecified:O} {t.Offset:O} {t.Day:O} {t.Time:O} {t.Span} {t.Shade} {t.Access} {t.Kinds}");
        var o = await items.OptionalsAsync(null, null, null, null);
        log.Add($"{o.Number}|{o.Text}|{o.Shade}|{o.Day}|{o.Text is null}");
        log.Add(await Try(async () => "" + (await items.OptionalsAsync(1, null, (Shade)7, null)).Shade));
        o = await items.OptionalsAsync(0, "", Shade.Green, new DateOnly(2026, 12, 31));
        log.Add($"{o.Number}|{o.Text}|{o.Shade}|{o.Day:O}|{o.Text is null}");
        var c = await items.CollectionsAsync(new[] { 3, -1 }, new List<string> { "x,y", "", "z&" }, new[] { Shade.Red, Shade.Green }.Where(s => s != Shade.Red), new[] { Guid.Empty });
        log.Add(string.Join(",", c.Ids) + "|" + string.Join(";", c.Names) + "|" + string.Join(",", c.Shades) + "|" + c.Keys[0]);
        log.Add(await items.NullableCollectionsAsync(null, null, null) + " " + await items.NullableCollectionsAsync(new int[0], new List<Shade>(), new string[0]) + " " + await items.NullableCollectionsAsync(new[] { 1 }, new() { Shade.Blue }, new[] { "q" }));
        log.Add(await Try(async () => (await items.CollectionsAsync(new int[0], new List<string> { "a", null! }, new Shade[0], new Guid[0])).Names[0]));
        log.Add(await items.GetAsync(5) + await items.DeleteAsync(5) + await items.PutAsync(1, new Item("n\"é<", 2)) + await items.PatchAsync(page: new ItemPatch(null, 4)));
        log.Add(await items.CreateAsync(new("c", 1)) + await items.FindAsync("name") + await items.FindAsync(1, 2) + await items.KeywordsAsync("k", 1, true));
        await items.ClearAsync();
        log.Add("" + await advanced.EchoNullAsync(null) + "|" + await advanced.EchoNullAsync("v") + "|" + await advanced.EchoStatusAsync(Status.Archived));
        var page = await advanced.SearchAsync(null, Status.Active, new[] { 1, 2 }, new() { ["k"] = "v", ["__proto__"] = "w" });
        log.Add(page.Total + ":" + string.Join(";", page.Items.Select(x => $"{x.Id} {x.Created:O} {x.Due:O} {x.Total} {x.Status} {string.Join(",", x.Lines.Select(l => l.Key + "=" + l.Value))} {x.Parent?.Total}")));
        var people = await advanced.ManyParametersAsync("a", 1, 9007199254740993, 0.1, true, Guid.Empty, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), TimeSpan.FromSeconds(1.5), 'x', new Person("P", 3));
        log.Add(string.Join(";", people.Select(p => p.Name + p.Age)));
        return string.Join("\n", log);
    }

    private static async Task<string> PatchAsync(this IItemsService items, ItemPatch page) => await items.PatchAsync(9, page);

    public static async Task<string> Routed(ITenantOrders orders, ICatalogService catalog, IInventoryService inventory, IPersonRepository people, Outer.INestedService nested, IReportService reports)
    {
        var log = new List<string>();
        foreach (var tenant in new[] { "acme", "a b:c%é+", "", ".", "..", "x/y" })
            log.Add(await Try(async () => await orders.GetAsync(tenant, 5, true) + await orders.PutAsync(tenant, 6, new Item("i", 1)) + await orders.DeleteAsync(tenant, 7) + await orders.SummaryAsync(tenant)));
        log.Add(await orders.OnAsync("t", new DateOnly(2026, 2, 3), Shade.Green, "n/ote") + await orders.CaseAsync("t", 3) + await orders.KeyAsync("t", new Guid("0f8fad5b-d9cb-469f-a165-70867728950e")));
        log.Add(await Try(() => orders.KeyAsync("t", null)));
        log.Add(await catalog.FindAsync("n") + await catalog.FindAsync(1, 2) + await catalog.FindAsync() + await catalog.LookupAsync("k") + await catalog.SearchAsync("q"));
        log.Add(string.Join(",", (await inventory.GetStockAsync(new[] { "a", "b" })).Select(s => s.Sku + s.Quantity)) + string.Join(",", (await inventory.GetStockAsync("w", 2)).Select(s => s.Sku + s.Quantity)));
        log.Add((await people.GetAsync(1))!.Name + (await people.GetAsync(2) is null) + await people.CountAsync() + await nested.HelloAsync() + await nested.HelloAsync("n") + await reports.DailyAsync(new DateOnly(2026, 1, 9)));
        var store = new Store(catalog);
        await store.FindAsync("one");
        await store.FindAsync("two");
        log.Add(string.Join(",", store.Found));
        return string.Join("\n", log);
    }

    public static async Task<string> Failures(IFaultService faults, IItemsService items, ICalculator calculator, IPersonRepository people, IAdvancedService advanced)
    {
        var log = new List<string>();
        log.Add(await Try(async () => { await faults.ConflictAsync("taken: \"A-1\" ü"); return "no"; }));
        log.Add(await Try(async () => { await faults.ConflictAsync(""); return "no"; }));
        log.Add(await Try(async () => "" + await faults.LockedAsync()));
        log.Add(await Try(async () => { await faults.RaceAsync(); return "no"; }));
        log.Add(await Try(async () => "" + await faults.PlainAsync()));
        log.Add(await Try(async () => "" + await faults.GetConflictAsync(3)));
        try { await faults.NestedAsync(); }
        catch (Faults.NestedException e) { log.Add("nested " + e.Message); }
        log.Add(await Try(async () => { await advanced.FailAsync("secret"); return "no"; }));
        using var cts = new CancellationTokenSource();
        log.Add(await calculator.AddAsync(1, 2, cts.Token) + await items.WaitAsync("w", cts.Token));
        cts.CancelAfter(2000); // (long enough for the request to reach a busy machine's server)
        log.Add(await Try(async () => "" + await items.HangAsync(cts.Token)));
        log.Add(await Try(async () => "" + await calculator.AddAsync(1, 2, cts.Token)));
        IPersonRepository? none = null;
        log.Add("" + ((await (none?.GetAsync(1) ?? Task.FromResult<Person?>(null))) is null));
        try { await none!.CountAsync(); }
        catch (NullReferenceException) { log.Add("null"); }
        log.Add(await Rows.TotalAsync(items, calculator) + (await calculator.FindAsync("ada"))?.Age + await calculator.CountAsync());
        await calculator.ResetAsync();
        var both = await Task.WhenAll(calculator.EchoAsync("a"), calculator.EchoAsync("b"));
        log.Add(both[0] + both[1]);
        return string.Join("\n", log);
    }

    public static async Task<string> Streams(IStreamingService streams, IFaultService faults)
    {
        var log = new List<string>();
        await foreach (var item in streams.ItemsAsync(3)) log.Add(item.Name + item.Quantity);
        var sum = 0;
        await foreach (var n in streams.NumbersAsync(2000)) sum += n;
        log.Add("" + sum);
        await foreach (var s in streams.TagAsync("a,b]\"{é 漢")) log.Add(s);
        await foreach (var n in streams.RangeAsync(0)) log.Add("never " + n);
        await foreach (var n in streams.TicksAsync()) { log.Add("tick " + n); if (log.Count > 9) break; }
        log.Add(await Try(async () => { await foreach (var n in faults.ItemsFirstAsync()) return "" + n; return "end"; }));
        using var cts = new CancellationTokenSource();
        log.Add(await Try(async () => { await foreach (var item in streams.ItemsAsync(100000, cts.Token)) if (item.Quantity > 5) cts.Cancel(); return "end"; }));
        var from = streams.NumbersAsync(3);
        for (var i = 0; i < 2; i++) await foreach (var n in from) log.Add("again " + n);
        return string.Join("\n", log);
    }

    // Streams and files, both ways.
    public static async Task<string> Files(IStreamingService files)
    {
        var log = new List<string>();
        await using (var stream = await files.DownloadAsync("héllo 😀"))
        {
            log.Add($"{stream.CanRead}{stream.CanSeek}{stream.CanWrite}");
            using var reader = new StreamReader(stream);
            log.Add(await reader.ReadToEndAsync());
        }
        log.Add("" + (await files.NothingAsync() is null) + (await files.FileAsync("none") is null));
        foreach (var (name, type) in new[] { ("a b.csv", "text/csv"), ("rés\"umé;%41 漢.txt", null), ("../../etc/evil.txt", "text/html"), ("", "text/plain; charset=utf-8"), ("..", "image/png") })
        {
            await using var file = await files.ExportAsync("x,y", name, type);
            var held = new MemoryStream();
            await file.Content.CopyToAsync(held);
            log.Add($"{file.FileName ?? "-"}|{file.ContentType ?? "-"}|{file.Length}|{string.Join(",", held.ToArray())}");
        }
        using (var notes = await files.FileAsync("notes")) log.Add($"{notes!.FileName}|{notes.ContentType}|{notes.Length}|{new StreamReader(notes.Content).ReadLine()}");
        var data = new MemoryStream(new byte[] { 33, 100, 97, 116, 97 }) { Position = 1 };
        log.Add(await files.UploadAsync(data, "a \"label\" é"));
        log.Add("" + data.CanRead);
        log.Add(await files.UploadOptionalAsync("one", null));
        log.Add(await files.UploadOptionalAsync("two", new MemoryStream()));
        log.Add(await Try(async () => (await files.DownloadAsync(null!)).CanRead + ""));
        return string.Join("\n", log);
    }
}
