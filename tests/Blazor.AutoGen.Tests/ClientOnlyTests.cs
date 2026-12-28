using System.Globalization;
using System.Net;
using Blazor.AutoGen.Browser;
using Jint;
using Jint.Native;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using static Blazor.AutoGen.Tests.GeneratorTests;

namespace Blazor.AutoGen.Tests;

/// <summary>
/// [ClientOnly] classes: the C# the generator translates to JavaScript, run here with Jint against a fake DOM; the Js
/// helpers; the diagnostics; and the script endpoint MapRemoteServices() adds.
/// </summary>
public sealed class ClientOnlyTests
{
    private const string Usings = "using Blazor.AutoGen.Browser;\n";

    // ---- Translation, run ----

    // Runs the generator on the source, then the bundle in a fresh engine with a fake document, clipboard, storage and fetch.
    internal static (Engine Engine, Compilation Output) Run(string source, ProjectKind kind = ProjectKind.Server, bool checks = false)
    {
        var compilation = (CSharpCompilation)Compile(Usings + source, kind);
        if (checks) compilation = compilation.WithOptions(compilation.Options.WithOverflowChecks(true)); // <CheckForOverflowUnderflow>
        Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.True(diagnostics.All(d => d.Severity != DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        var engine = new Engine(o => o.ExperimentalFeatures = Jint.ExperimentalFeature.Generators); // (an iterator's: every browser has them)
        engine.Execute(FakeBrowser);
        // Jint has no Intl. Text is compared by .NET's own culture rules, as a browser's are ICU's too: the order itself is checked in a browser's engine.
        engine.SetValue("hostCompare", new Func<string, string, bool, bool, int>((a, b, ignoreCase, invariant) =>
            (invariant ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture).CompareInfo.Compare(a, b, ignoreCase ? CompareOptions.IgnoreCase : CompareOptions.None)));
        engine.Execute("globalThis.Intl = { Collator: class { constructor(l, o) { this.o = o; this.l = l; } compare(a, b) { return hostCompare(a, b, this.o?.sensitivity === 'accent', this.l !== undefined); } } };");
        engine.Execute(Bundle(output));
        return (engine, output);
    }

    // The bundle the server serves: BlazorAutoGenScripts.Script.
    internal static string Bundle(Compilation output) =>
        output.SyntaxTrees.Where(t => t.FilePath.EndsWith("Server.g.cs")).SelectMany(t => t.GetRoot().DescendantNodes().OfType<PropertyDeclarationSyntax>())
            .Single(p => p.Identifier.ValueText == "Script" && p.Parent is ClassDeclarationSyntax { Identifier.ValueText: "BlazorAutoGenScripts" })
            .ExpressionBody!.Expression is LiteralExpressionSyntax literal ? literal.Token.ValueText : throw new InvalidOperationException("no script");

    private static string Script(Compilation output, string name) =>
        output.SyntaxTrees.Where(t => t.FilePath.EndsWith("ClientOnly.g.cs")).SelectMany(t => t.GetRoot().DescendantNodes().OfType<AttributeSyntax>())
            .Where(a => a.Name.ToString().EndsWith("ClientScriptAttribute"))
            .Select(a => a.ArgumentList!.Arguments.Select(x => ((LiteralExpressionSyntax)x.Expression).Token.ValueText).ToArray())
            .Single(a => a[0] == name)[1];

    private static string Generated(Compilation output) =>
        output.SyntaxTrees.Single(t => t.FilePath.EndsWith("ClientOnly.g.cs")).ToString();

    internal static JsValue Call(Engine engine, string js) => engine.Evaluate(js).UnwrapIfPromise();

    internal const string FakeBrowser = """
        globalThis.window = globalThis;
        globalThis.logged = [];
        globalThis.console = { log: x => logged.push(x), warn: x => logged.push(x), error: (...a) => logged.push(a.map(String).join(' ')) };
        const timers = new Set(); let timer = 0;
        globalThis.setTimeout = (f, ms) => { const id = ++timer; timers.add(id); Promise.resolve().then(() => timers.delete(id) && f()); return id; };
        globalThis.clearTimeout = id => { timers.delete(id); };
        globalThis.performance ??= { now: () => Date.now() };
        class FakeElement {
          constructor(id) {
            this.id = id; this.textContent = ""; this.value = ""; this.hidden = false; this.attrs = {}; this.dataset = {};
            this.classes = new Set(); this.style = { setProperty(n, v) { this[n] = v; } }; this.children = [];
            const self = this;
            this.classList = {
              add: (...n) => n.forEach(x => self.classes.add(x)),
              remove: (...n) => n.forEach(x => self.classes.delete(x)),
              toggle: (n, f) => { const on = f === undefined ? !self.classes.has(n) : f; if (on) self.classes.add(n); else self.classes.delete(n); return on; },
              contains: n => self.classes.has(n),
            };
          }
          setAttribute(n, v) { this.attrs[n] = String(v); }
          getAttribute(n) { return n in this.attrs ? this.attrs[n] : null; }
          removeAttribute(n) { delete this.attrs[n]; }
          appendChild(c) { this.children.push(c); }
          closest(s) { return null; }
          focus() { globalThis.focused = this.id; }
        }
        globalThis.elements = {};
        globalThis.document = {
          getElementById: id => elements[id] ?? null,
          querySelector: s => null,
          querySelectorAll: s => Object.values(elements).filter(e => e.classes.has(s.replace(".", ""))),
          createElement: t => new FakeElement(t),
          body: new FakeElement("body"),
          title: "",
        };
        globalThis.add = id => (elements[id] = new FakeElement(id));
        globalThis.navigator = { clipboard: { text: "", writeText(t) { this.text = t; return Promise.resolve(); }, readText() { return Promise.resolve(this.text); } } };
        globalThis.localStorage = { m: {}, getItem(k) { return k in this.m ? this.m[k] : null; }, setItem(k, v) { this.m[k] = String(v); }, removeItem(k) { delete this.m[k]; }, clear() { this.m = {}; } };
        globalThis.crypto = { getRandomValues: a => a.map(() => Math.floor(Math.random() * 256)) };
        globalThis.requests = [];
        globalThis.responses = {};
        globalThis.texts = {}; // a response's text, when it isn't what JSON.stringify gives
        globalThis.fetch = (url, init) => {
          requests.push({ url, init });
          const body = responses[url];
          return Promise.resolve({ ok: body !== undefined, status: body === undefined ? 404 : 200, headers: { get: () => null }, json: () => Promise.resolve(body), text: () => Promise.resolve(texts[url] ?? JSON.stringify(body)) });
        };
        """;

    [Fact]
    public void Toggles_a_class_without_the_server()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ui
            {
                public static void ToggleMenu(string id) => Dom.GetById(id)!.ClassList.Toggle("open");
            }
            """);
        js.Execute("add('menu')");
        Call(js, "BlazorAutoGen['Ui'].ToggleMenu('menu')");
        Assert.True(js.Evaluate("elements.menu.classes.has('open')").AsBoolean());
        Call(js, "BlazorAutoGen['Ui'].ToggleMenu('menu')");
        Assert.False(js.Evaluate("elements.menu.classes.has('open')").AsBoolean());
    }

    [Fact]
    public void Awaits_the_clipboard_and_writes_to_the_element_it_runs_on()
    {
        var (js, _) = Run("""
            namespace App.Ui
            {
                [ClientOnly]
                public static partial class Copy
                {
                    public static async Task Text(Element self, string sourceId)
                    {
                        await Clipboard.WriteText(Dom.GetById(sourceId)?.TextContent ?? "");
                        self.TextContent = "Copied!";
                        await Window.Delay(10);
                        self.TextContent = "Copy";
                        Dom.GetById("missing")?.Focus();
                    }
                }
            }
            """);
        js.Execute("add('code').textContent = 'dotnet run'; add('button');");
        Call(js, "BlazorAutoGen['App.Ui.Copy'].Text(elements.button, 'code')");
        Assert.Equal("dotnet run", js.Evaluate("navigator.clipboard.text").AsString());
        Assert.Equal("Copy", js.Evaluate("elements.button.textContent").AsString());
        Assert.True(js.Evaluate("globalThis.focused === undefined").AsBoolean()); // ?. stopped at the missing element
    }

    [Fact]
    public void Translates_statements_operators_and_strings_with_dotnet_semantics()
    {
        var (js, _) = Run("""
            public enum Level { Low = 1, High = 5 }
            [ClientOnly]
            public static partial class Calc
            {
                private const int Base = 10;
                public static string Run(int a, int b, string? name, bool flag)
                {
                    var parts = new List<string>();
                    for (var i = 0; i < 3; i++) parts.Add((i * Base / 4).ToString());   // integer division truncates
                    var total = 0;
                    foreach (var n in new[] { 1, 2, 3 }) total += n;
                    int k = 0;
                    while (true) { k++; if (k > 4) break; }
                    var level = a > b ? Level.High : Level.Low;
                    var kind = level switch { Level.High => "high", _ => "low" };
                    string label;
                    switch (b) { case 1: case 2: label = "small"; break; default: label = "big"; break; }
                    var x = a / b;          // 7 / 2 == 3
                    var y = (double)a / b;  // 3.5
                    return $"{string.Join(",", parts)}|{total}|{k}|{(int)level}|{kind}|{label}|{x}|{y}|{name}|{flag}|" + (name is null) + "|" + name?.Length + "|" + (b is > 0 and < 3);
                }
            }
            """);
        Assert.Equal("0,2,5|6|5|5|high|small|3|3.5||True|True||True", Call(js, "BlazorAutoGen['Calc'].Run(7, 2, null, true)").AsString());
        Assert.Equal("0,2,5|6|5|1|low|big|0|0.2|Ada|False|False|3|False", Call(js, "BlazorAutoGen['Calc'].Run(1, 5, 'Ada', false)").AsString());
    }

    [Fact]
    public void Strings_lists_math_lambdas_and_exceptions()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Text
            {
                public static string Shout(string s) => s.Trim().ToUpper() + (s.Contains("x") ? "!" : "") + s.Substring(1, 2) + s.Replace("a", "o").Split(',').Length;
                public static double Hyp(double a, double b) => Math.Sqrt(Math.Pow(a, 2) + Math.Pow(b, 2)) + Math.Max(1, 2) + Math.Floor(1.7);
                public static int Sum(int[] items)
                {
                    var list = new List<int> { 1 };
                    list.AddRange(items);
                    list.Insert(0, 10);
                    list.RemoveAt(1);
                    var total = 0;
                    Func<int, int> twice = x => x * 2;
                    foreach (var i in list) total += twice(i);
                    return total + list.Count + (list.Contains(10) ? 100 : 0) + list.IndexOf(10);
                }
                public static string Safe(string? input)
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(input)) throw new InvalidOperationException("empty");
                        return Check(input!);
                    }
                    catch (Exception e) { return "caught " + e.Message; }
                    finally { JsConsole.Log("done"); }
                }
                private static string Check(string s) => s.Length > 3 ? s : throw new ArgumentException("short");
            }
            """);
        Assert.Equal("A,XB!a,2", Call(js, "BlazorAutoGen['Text'].Shout(' a,xb ')").AsString());
        Assert.Equal(5 + 2 + 1, Call(js, "BlazorAutoGen['Text'].Hyp(3, 4)").AsNumber());
        Assert.Equal((10 + 2 + 3) * 2 + 3 + 100 + 0, Call(js, "BlazorAutoGen['Text'].Sum([2, 3])").AsNumber());
        Assert.Equal("caught empty", Call(js, "BlazorAutoGen['Text'].Safe('  ')").AsString());
        Assert.Equal("caught short", Call(js, "BlazorAutoGen['Text'].Safe('ab')").AsString());
        Assert.Equal("long", Call(js, "BlazorAutoGen['Text'].Safe('long')").AsString());
        Assert.Equal(3, js.Evaluate("logged.length").AsNumber());
    }

    [Fact]
    public void Parsing_replacing_casts_and_nullable_text_keep_dotnet_semantics()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Sem
            {
                public static string Replace(string s, string? with) => s.Replace("a", with);
                public static int ParseInt(string s) => int.Parse(s);
                public static double ParseDouble(string s) => double.Parse(s);
                public static string Try(string s)
                {
                    try { return int.Parse(s).ToString(); }
                    catch (Exception) { return "bad"; }
                }
                public static string Nullables(int? n, bool? b) => n.ToString() + "|" + b.ToString();
                public static string Casts(int i) => (byte)i + "|" + (sbyte)i + "|" + (short)(i * 1000) + "|" + (ushort)(-i) + "|" + (uint)(-i);
                public static int Units(string s)
                {
                    var count = 0;
                    foreach (var c in s) count++;
                    return count;
                }
                public static string Lines(string a) => $"{a}\r\n";
            }
            """);
        Assert.Equal("x$&$&y", Call(js, "BlazorAutoGen['Sem'].Replace('xay', '$&$&')").AsString());
        Assert.Equal("xy", Call(js, "BlazorAutoGen['Sem'].Replace('xay', null)").AsString());
        Assert.Equal(-12, Call(js, "BlazorAutoGen['Sem'].ParseInt(' -12 ')").AsNumber());
        Assert.Equal("bad|bad|bad|bad|bad", string.Join("|", new[] { "''", "'1.5'", "'0x10'", "'abc'", "'2147483648'" }
            .Select(x => Call(js, $"BlazorAutoGen['Sem'].Try({x})").AsString())));
        Assert.Equal(1234.5, Call(js, "BlazorAutoGen['Sem'].ParseDouble('1,234.5')").AsNumber());
        Assert.Throws<Jint.Runtime.JavaScriptException>(() => Call(js, "BlazorAutoGen['Sem'].ParseDouble('')"));
        Assert.Equal("|", Call(js, "BlazorAutoGen['Sem'].Nullables(null, null)").AsString());
        Assert.Equal("3|True", Call(js, "BlazorAutoGen['Sem'].Nullables(3, true)").AsString());
        Assert.Equal(unchecked($"{(byte)300}|{(sbyte)300}|{(short)300000}|{(ushort)-300}|{(uint)-300}"), Call(js, "BlazorAutoGen['Sem'].Casts(300)").AsString());
        Assert.Equal(2, Call(js, "BlazorAutoGen['Sem'].Units('\\u{1F600}')").AsNumber());
        Assert.Equal("a\r\n", Call(js, "BlazorAutoGen['Sem'].Lines('a')").AsString());
    }

    [Fact]
    public void Integers_wrap_divide_and_lift_like_dotnet()
    {
        var (js, _) = Run("""
            public class Box { public int Count { get; set; } }
            [ClientOnly]
            public static partial class Ints
            {
                public static string Overflow(int max, uint u)
                {
                    var a = max + 1;
                    var b = max * 2;
                    var c = -(max + 1);
                    var i = max; i++;
                    var j = max; var old = j++;
                    var k = max; k += 1;
                    byte small = 255; small++;
                    var arr = new[] { max };
                    arr[0] += 1;
                    var box = new Box { Count = max };
                    box.Count++;
                    return unchecked($"{a}|{b}|{c}|{i}|{old}|{j}|{k}|{small}|{arr[0]}|{box.Count}|{u * 2u}|{u >> 1}|{~u}|{u << 1}|{u & 0xFFFFFFFFu}");
                }
                public static string Divide(int a, int b)
                {
                    try { return (a / b).ToString() + "," + (a % b).ToString(); }
                    catch (Exception e) { return e.Message; }
                }
                public static string Lifted(int? a, int? b, double? d) =>
                    (a + b).ToString() + "|" + (-a).ToString() + "|" + (a > 0) + "|" + (a >= 0) + "|" + (a < b) + "|" + (d * 2).ToString();
                public static int? Bump(int? a) { a += 1; a++; return a; }
                public static string Replace(string s, string old) { try { return s.Replace(old, "x"); } catch (Exception e) { return e.Message; } }
            }
            """);
        int max = int.MaxValue; uint u = 3_000_000_000;
        var expected = unchecked($"{max + 1}|{max * 2}|{-(max + 1)}|{max + 1}|{max}|{max + 1}|{max + 1}|0|{max + 1}|{max + 1}|{u * 2u}|{u >> 1}|{~u}|{u << 1}|{u & 0xFFFFFFFFu}");
        Assert.Equal(expected, Call(js, "BlazorAutoGen['Ints'].Overflow(2147483647, 3000000000)").AsString());
        Assert.Equal("-3,-1", Call(js, "BlazorAutoGen['Ints'].Divide(-7, 2)").AsString());
        Assert.Equal("-2,0", Call(js, "BlazorAutoGen['Ints'].Divide(-4, 2)").AsString());
        Assert.Equal("Attempted to divide by zero.", Call(js, "BlazorAutoGen['Ints'].Divide(1, 0)").AsString());
        Assert.Equal("Arithmetic operation resulted in an overflow.", Call(js, "BlazorAutoGen['Ints'].Divide(-2147483648, -1)").AsString());
        Assert.Equal("||False|False|False|", Call(js, "BlazorAutoGen['Ints'].Lifted(null, 1, null)").AsString());
        Assert.Equal("3|-1|True|True|True|3", Call(js, "BlazorAutoGen['Ints'].Lifted(1, 2, 1.5)").AsString());
        Assert.True(Call(js, "BlazorAutoGen['Ints'].Bump(null)").IsNull());
        Assert.Equal(3, Call(js, "BlazorAutoGen['Ints'].Bump(1)").AsNumber());
        Assert.Equal("The value cannot be an empty string. (Parameter 'oldValue')", Call(js, "BlazorAutoGen['Ints'].Replace('abc', '')").AsString());
        Assert.Equal("Value cannot be null. (Parameter 'oldValue')", Call(js, "BlazorAutoGen['Ints'].Replace('abc', null)").AsString());
    }

    [Fact]
    public void Minifying_keeps_quotes_and_braces_of_a_regex_inside_an_interpolation()
    {
        var (js, _) = Run("""
            public static class Clean
            {
                [JsTemplate("{0}.replace(/[\"{}`]/g, \"\")")]
                public static string Strip(string s) => throw null!;
            }
            [ClientOnly]
            public static partial class Ui
            {
                public static string Show(string s) => $"<{Clean.Strip(s)}> {s.Length}";
            }
            """);
        Assert.Equal("<a b> 7", Call(js, "BlazorAutoGen['Ui'].Show('a\"{} b`')").AsString());
    }

    private const string CultureSource = """
        using System.Globalization;
        [ClientOnly]
        public static partial class Num
        {
            public static string Show(double d, int i) => $"{d}|{i}|" + d + "|" + d.ToString() + "|" + i.ToString();
            public static string Invariant(double d) =>
                FormattableString.Invariant($"{d}px") + "|" + d.ToString(CultureInfo.InvariantCulture) + "|" + string.Create(CultureInfo.InvariantCulture, $"{d}");
            public static string Nested(double d) => FormattableString.Invariant($"{d} {$"{d}"}");
            public static double Parse(string s) => double.Parse(s);
            public static double ParseInvariant(string s) => double.Parse(s, CultureInfo.InvariantCulture);
            public static int ParseInt(string s) => int.Parse(s, CultureInfo.CurrentCulture);
            public static string Text(double d) => d.ToString();
            public static string Float() => $"{0.1f}";
        }
        """;

    [Fact]
    public void Numbers_use_the_browsers_language_unless_the_code_asks_for_the_invariant_culture()
    {
        var (js, _) = Run(CultureSource);
        // A German browser: "," for decimals, "." between thousands.
        js.Execute("""
            globalThis.Intl = { NumberFormat: function () { return {
                formatToParts: () => [{ type: 'minusSign', value: '-' }, { type: 'integer', value: '1' }, { type: 'group', value: '.' },
                                      { type: 'integer', value: '234' }, { type: 'decimal', value: ',' }, { type: 'fraction', value: '5' }],
                format: x => Number.isNaN(x) ? 'NaN' : x === Infinity ? '∞' : String(x) }; } };
            """);
        Assert.Equal("1,5|-3|1,5|1,5|-3", Call(js, "BlazorAutoGen['Num'].Show(1.5, -3)").AsString());
        Assert.Equal("1.5px|1.5|1.5", Call(js, "BlazorAutoGen['Num'].Invariant(1.5)").AsString());
        Assert.Equal("1.5 1,5", Call(js, "BlazorAutoGen['Num'].Nested(1.5)").AsString()); // a nested $"..." is formatted on its own, in the current culture
        Assert.Equal(1234.5, Call(js, "BlazorAutoGen['Num'].Parse(' 1.234,5 ')").AsNumber());
        Assert.Equal(15, Call(js, "BlazorAutoGen['Num'].Parse('1.5')").AsNumber()); // as double.Parse("1.5") in de-DE
        Assert.Equal(1234.5, Call(js, "BlazorAutoGen['Num'].ParseInvariant('1,234.5')").AsNumber());
        Assert.Equal(-12, Call(js, "BlazorAutoGen['Num'].ParseInt('-12')").AsNumber());
        Assert.Equal("∞|-∞", Call(js, "BlazorAutoGen['Num'].Text(Infinity) + '|' + BlazorAutoGen['Num'].Text(-Infinity)").AsString());
        Assert.Equal(double.PositiveInfinity, Call(js, "BlazorAutoGen['Num'].Parse('∞')").AsNumber());
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(-0.0)]
    [InlineData(1e15)]
    [InlineData(123456789012345)]
    [InlineData(1e16)]
    [InlineData(1e17)]
    [InlineData(1.2345678901234568e17)]
    [InlineData(1e21)]
    [InlineData(0.00009)]
    [InlineData(1.5e-5)]
    [InlineData(1e-5)]
    [InlineData(0.0001)]
    [InlineData(-2.5e-300)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Numbers_read_as_dotnet_writes_them_without_intl(double value)
    {
        var (js, _) = Run(CultureSource);
        js.Execute("globalThis.Intl = undefined;"); // no Intl: the invariant culture
        var literal = double.IsNaN(value) ? "NaN" : double.IsPositiveInfinity(value) ? "Infinity" : value == 0 && double.IsNegative(value) ? "-0" : value.ToString("R", CultureInfo.InvariantCulture);
        Assert.Equal(value.ToString(CultureInfo.InvariantCulture), Call(js, $"BlazorAutoGen['Num'].Text({literal})").AsString());
        Assert.Equal(0.1f.ToString(CultureInfo.InvariantCulture), Call(js, "BlazorAutoGen['Num'].Float()").AsString());
        if (!double.IsNaN(value)) Assert.Equal(value, Call(js, $"BlazorAutoGen['Num'].Parse(BlazorAutoGen['Num'].Text({literal}))").AsNumber());
    }

    [Fact]
    public void Dtos_are_plain_objects_with_json_names_and_fetch_reads_them()
    {
        var (js, _) = Run("""
            public class Product
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
                public double Price { get; set; }
                [System.Text.Json.Serialization.JsonPropertyName("sku_code")] public string? Sku { get; set; }
                public List<string> Tags { get; set; } = new();
            }
            public record Point(int X, int Y);
            [ClientOnly]
            public static partial class Shop
            {
                public static async Task<string> Load(string url, string targetId)
                {
                    var items = await Http.GetJson<Product[]>(url);
                    var total = 0.0;
                    foreach (var p in items) total += p.Price;
                    Dom.GetById(targetId)!.TextContent = $"{items.Length} products, {total}, first {items[0].Name} {items[0].Sku}";
                    var made = new Product { Id = 3, Name = "new" };
                    var moved = new Point(1, 2) with { Y = 5 };
                    await Http.PostJson("api/save", made);
                    return made.Tags.Count + ":" + moved.X + moved.Y;
                }
            }
            """);
        js.Execute("""add('out'); responses['api/products'] = [{ id: 1, name: 'Pen', price: 1.5, sku_code: 'P1' }, { id: 2, name: 'Ink', price: 2 }]; responses['api/save'] = null;""");
        Assert.Equal("0:15", Call(js, "BlazorAutoGen['Shop'].Load('api/products', 'out')").AsString());
        Assert.Equal("2 products, 3.5, first Pen P1", js.Evaluate("elements.out.textContent").AsString());
        Assert.Equal("""{"id":3,"name":"new","price":0,"sku_code":null,"tags":[]}""", js.Evaluate("requests[1].init.body").AsString());
        Assert.Equal("1", js.Evaluate("requests[0].init.headers['X-Blazor-AutoGen']").AsString());
    }

    [Fact]
    public void Storage_calls_between_classes_and_javascript_reserved_names()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Theme
            {
                public static void Toggle()
                {
                    var current = LocalStorage.Get("theme") ?? "light";
                    var @new = current == "light" ? "dark" : "light";
                    Store.Save("theme", @new);
                    Dom.Body.SetAttribute("data-theme", @new);
                }
            }
            [ClientOnly]
            public static partial class Store
            {
                public static void Save(string key, string document) => LocalStorage.Set(key, document);
            }
            """);
        Call(js, "BlazorAutoGen['Theme'].Toggle()");
        Assert.Equal("dark", js.Evaluate("localStorage.m.theme").AsString());
        Call(js, "BlazorAutoGen['Theme'].Toggle()");
        Assert.Equal("light", js.Evaluate("document.body.attrs['data-theme']").AsString());
    }

    [Fact]
    public void Event_handlers_and_any_global_through_JsObject()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Keys
            {
                public static void OnKey(Event e, Element self)
                {
                    if (e.Key == "Enter") { e.PreventDefault(); self.Value = ""; }
                    var lib = JsObject.Global("lib");
                    lib.Set("count", lib.Get<int>("count") + 1);
                    lib.Call("note", e.Key, 2);
                }
            }
            """);
        js.Execute("add('box').value = 'typed'; globalThis.lib = { count: 0, notes: [], note(...a) { this.notes.push(a.join('/')); } };");
        js.Execute("globalThis.ev = { key: 'Enter', prevented: false, preventDefault() { this.prevented = true; } };");
        Call(js, "BlazorAutoGen['Keys'].OnKey(ev, elements.box)");
        Assert.True(js.Evaluate("ev.prevented").AsBoolean());
        Assert.Equal("", js.Evaluate("elements.box.value").AsString());
        Assert.Equal(1, js.Evaluate("lib.count").AsNumber());
        Assert.Equal("Enter/2", js.Evaluate("lib.notes[0]").AsString());
    }

    // ---- Helpers ----

    [Fact]
    public void Js_helpers_write_the_call_for_an_event_attribute()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + """
            namespace App;
            public enum Size { Small, Large = 3 }
            [ClientOnly]
            public static partial class Ui
            {
                public static void Show(Element self, Event e, string id, int count, double ratio, bool on, char c, Size size, string[] tags, int? maybe = null, string label = "a\"b") { }
                internal static void Nothing() { }
                private static void Hidden() { }
            }
            public static class Use
            {
                public static string A() => Ui.Js.Show("x</script>", -2, 0.5, true, 'q', Size.Large, new[] { "t1", "t2" });
                public static string B() => Ui.Js.Nothing();
            }
            """, ProjectKind.BlazorWasm), out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error
                                                        || d.Severity == DiagnosticSeverity.Warning && d.Location.SourceTree?.FilePath.EndsWith(".g.cs") == true));
        var generated = Generated(output);
        Assert.Contains("public static string Show(string id, int count, double ratio, bool on, char c, global::App.Size size, string[] tags, int? maybe = default!, string label = \"a\\\"b\")", generated);
        Assert.DoesNotContain("string Hidden(", generated); // private: translated, but no helper

        // The call goes through BlazorAutoGen.$run, which reports errors; this and event are passed as they are.
        Assert.Equal("\"x\\u003c/script\\u003e\"", JsLiteral.String("x</script>"));
        Assert.Contains(".$run(\\\"App.Ui\\\",\\\"Show\\\"\" + \",\" + \"this\" + \",\" + \"event\"", generated);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public void Literals_ignore_the_current_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            Assert.Equal("(1.5)", JsLiteral.Number(1.5));
            Assert.Equal("(-1000000)", JsLiteral.Number(-1000000));
            Assert.Equal("NaN", JsLiteral.Number(double.NaN));
            Assert.Equal("\"a\\u2028b\\nc\\u0027\\u0026\"", JsLiteral.String("a\u2028b\nc'&"));
            Assert.Equal("[(1),(2)]", JsLiteral.Array(new[] { 1, 2 }, v => JsLiteral.Number(v)));
            Assert.Equal("null", JsLiteral.String(null));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void A_helper_call_runs_the_method()
    {
        var (js, output) = Run("""
            [ClientOnly]
            public static partial class Ui
            {
                public static void Set(Element self, string text, int n) => self.TextContent = text + n;
            }
            """);
        // The helper's text is what an onclick attribute holds; `this` is the element it's on.
        var helper = Generated(output);
        Assert.Contains("public static string Set(string text, int n)", helper);
        js.Execute("add('b')");
        js.Execute("(function () { " + "BlazorAutoGen[\"Ui\"].Set(this, " + JsLiteral.String("it's <ok>") + ", " + JsLiteral.Number(-4) + ")" + " }).call(elements.b)");
        Assert.Equal("it's <ok>-4", js.Evaluate("elements.b.textContent").AsString());
    }

    // A target that can't be read twice is held once, as C# evaluates it once: points[0].X += 4, Get().N++, a[i + 1] -= 2.
    [Fact]
    public void Compound_assignments_hold_a_target_that_cant_be_read_twice()
    {
        var (js, _) = Run("""
            public struct Pt { public int X { get; set; } }
            public class Holder { public int N { get; set; } public string? S { get; set; } }
            [ClientOnly]
            public static partial class Ops
            {
                private static Holder Get(List<int> calls, Holder h) { calls.Add(1); return h; }
                public static string Run()
                {
                    var pts = new Pt[2];
                    pts[0].X += 4;
                    pts[0].X++;
                    var before = pts[1].X--;
                    var calls = new List<int>();
                    var h = new Holder();
                    Get(calls, h).N += 5;
                    var old = Get(calls, h).N++;
                    Get(calls, h).S += "x";
                    var a = new[] { 1, 2, 3 };
                    var i = 0;
                    a[i + 1] -= 2;
                    a[i + 2]++;
                    var l = new List<int> { 10 };
                    l[i * 2] *= 3;
                    return $"{pts[0].X},{pts[1].X},{before}|{h.N},{old},{h.S},{calls.Count}|{a[1]},{a[2]}|{l[0]}";
                }
                public static string OutOfRange()
                {
                    var a = new[] { 1 };
                    var i = 0;
                    try { a[i + 1] += 1; return "no"; } catch (Exception e) { return e.Message; }
                }
            }
            """);
        Assert.Equal("5,-1,0|6,5,x,3|0,4|30", Call(js, "BlazorAutoGen['Ops'].Run()").AsString());
        Assert.Equal("Index was outside the bounds of the array.", Call(js, "BlazorAutoGen['Ops'].OutOfRange()").AsString());
    }

    [Fact]
    public void Recording_data_types_can_be_turned_off()
    {
        const string types = "public class D { public int N { get; set; } = 5; }";
        CSharpGeneratorDriver.Create([new Blazor.AutoGen.Generator.RemoteGenerator().AsSourceGenerator()], parseOptions: GeneratorTests.ParseOptions,
                optionsProvider: new BuildProperties(new() { ["build_property.BlazorAutoGenRecordClientData"] = "false" }))
            .RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient), out var off, out _);
        // One record says the rest is off.
        var marker = Assert.Single(off.SyntaxTrees, t => t.FilePath.EndsWith("ClientDefaults.g.cs")).ToString();
        Assert.Contains("ClientDefaultAttribute(\"\", \"\", ", marker);
        Assert.DoesNotContain("\"D\"", marker);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient), out var on, out _);
        Assert.Contains("\"D\", \"N\"", Assert.Single(on.SyntaxTrees, t => t.FilePath.EndsWith("ClientDefaults.g.cs")).ToString());
    }

    // Code elsewhere that makes, reads or sends a type whose project doesn't record it fails the build: its
    // initializers, constructors and getters aren't known.
    [Theory]
    [InlineData("new T.D().N", "build_property.BlazorAutoGenRecordClientData")]
    [InlineData("(await Http.GetJson<T.D>(\"d\")).N", "build_property.BlazorAutoGenRecordClientData")]
    [InlineData("((T.S)new T.Q()).Area", "build_property.BlazorAutoGenRecordClientData")]
    [InlineData("new T.D().N", "build_property.BlazorAutoGenEnabled")]
    public void Types_of_a_project_that_doesnt_record_them_fail_the_build_where_theyre_used(string use, string property)
    {
        const string types = """
            namespace T
            {
                public class D { public int N { get; set; } = 5; }
                public abstract class S { public abstract int Area { get; } public virtual string Kind => "s" + Area; }
                public class Q : S { public int Side { get; set; } = 2; public override int Area => Side * Side; }
            }
            """;
        CSharpGeneratorDriver.Create([new Blazor.AutoGen.Generator.RemoteGenerator().AsSourceGenerator()], parseOptions: GeneratorTests.ParseOptions,
                optionsProvider: new BuildProperties(new() { [property] = "false" }))
            .RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
        using var image = new MemoryStream();
        Assert.True(compiled.Emit(image).Success);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "[ClientOnly] public static partial class Ui { public static async Task<int> R() { await Task.Yield(); return " + use + "; } }",
            ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains("whose project doesn't record its data types"));
    }

    // What .NET 10 gives (see each line): ?. on null is null, not undefined; string.Join's null separator and items;
    // await of a finished task goes on at once; a null dereference's message.
    [Fact]
    public void Nulls_joins_finished_awaits_and_null_dereferences_behave_as_in_dotnet()
    {
        var (js, _) = Run("""
            public class Dto { public string? Name { get; set; } = "init"; public int? N { get; set; } = 5; }
            [ClientOnly]
            public static partial class Ops
            {
                private static Dto? Make(bool b) => b ? new Dto() : null;
                private static string Try(Func<string> f) { try { return f(); } catch (Exception e) { return e.Message; } }
                public static async Task<string> Run(int zero)
                {
                    var r = new List<string>();
                    var d = Make(false);
                    var l = new List<string?> { d?.Name, "a" };
                    var ni = new List<int?> { d?.N };
                    var g = new List<JsObject?> { JsObject.Global("notThere") };
                    r.Add(l.Contains(null) + "," + l.IndexOf(null) + "," + ni.Contains(null) + "," + ni.IndexOf(null) + "," + g.Contains(null));
                    string? sep = null;
                    r.Add(string.Join(sep, new[] { "a", "b" }) + "|" + string.Join(sep, new List<string> { "c", "d" }) + "|" + string.Join(sep, new[] { 1, 2 }));
                    r.Add(Try(() => { string[]? none = null; return string.Join(",", none!); }));
                    r.Add(Try(() => { List<string>? none = null; return string.Join(",", none!); }));
                    r.Add(Try(() => { int[]? none = null; return string.Join(",", none!); }));
                    var log = new List<string>();
                    async Task F(int z) { log.Add("in"); await Task.CompletedTask; log.Add("a"); var x = await Task.FromResult(2); log.Add("b" + x); await Task.Delay(0); await Task.Delay(z); log.Add("c"); }
                    var t = F(zero); log.Add("caller"); await t;
                    r.Add(string.Join(",", log));
                    r.Add(Try(() => Make(false)!.Name!));
                    r.Add(Try(() => { string? s = null; return s!.Length.ToString(); }));
                    r.Add(Try(() => { Dto? x = null; x!.Name = "q"; return "no"; }));
                    r.Add(Try(() => { List<int>? x = null; x!.Add(1); return "no"; }));
                    r.Add(Try(() => { List<int>? x = null; foreach (var i in x!) { } return "no"; }));
                    r.Add(Try(() => { Func<int>? f = null; return f!().ToString(); }));
                    r.Add(Try(() => throw null!));
                    r.Add(Try(() => throw new InvalidOperationException("kept")));
                    return string.Join("\n", r);
                }
            }
            """);
        const string nre = "Object reference not set to an instance of an object.";
        Assert.Equal(string.Join("\n",
                "True,0,True,0,True", "ab|cd|12",
                "Value cannot be null. (Parameter 'value')", "Value cannot be null. (Parameter 'values')", "Value cannot be null. (Parameter 'values')",
                "in,a,b2,c,caller", nre, nre, nre, nre, nre, nre, nre, "kept"),
            Call(js, "BlazorAutoGen['Ops'].Run(0)").AsString());
    }

    // What .NET 10 gives: a finished task (Task.Delay(0), Task.CompletedTask, Task.WhenAll of them, through a variable or
    // ConfigureAwait) is awaited at once; JavaScript's own errors keep their messages in a catch; JsObject's calls give
    // null for undefined.
    [Fact]
    public void Finished_tasks_and_javascripts_own_errors_behave_as_in_dotnet()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ops
            {
                public static async Task<string> Run(int zero)
                {
                    Task t = Task.Delay(zero); Task? u = null;
                    var r = (t == null) + "|" + (u == null) + "|" + (t == u) + "|" + (t == Task.CompletedTask) + "|" + (Task.WhenAll(t, Task.CompletedTask) == Task.CompletedTask);
                    var log = new List<string>();
                    async Task F(int z) { log.Add("in"); var v = Task.Delay(z); await v; log.Add("1"); await Task.WhenAll(Task.Delay(0), Task.CompletedTask); log.Add("2"); await Task.Delay(z).ConfigureAwait(false); log.Add("3"); await Task.CompletedTask.ConfigureAwait(false); log.Add("4"); await Task.WhenAll(new List<Task>()); log.Add("5"); }
                    var x = F(zero); log.Add("caller"); await x;
                    var o = JsObject.Global("lib");
                    string e1, e2, e3;
                    try { o.Call("boom"); e1 = "no"; } catch (Exception e) { e1 = e.Message; }
                    try { o.Call("nofn"); e2 = "no"; } catch (Exception e) { e2 = e.Message; }
                    try { await o.CallAsync<int>("later"); e3 = "no"; } catch (Exception e) { e3 = e.Message; }
                    var a = await o.CallAsync<string?>("undef");
                    var b = o.Call<string?>("nothing");
                    var l = new List<string?> { a, b, null };
                    return r + "\n" + string.Join(",", log) + "\n" + e1 + "\n" + e2 + "\n" + e3 + "\n" + l.IndexOf(null) + new List<string?> { b, null }.IndexOf(null);
                }
            }
            """);
        js.Execute("""
            globalThis.lib = {
              boom() { throw new TypeError("Cannot convert undefined or null to object"); },
              later: async () => { throw new TypeError("x is null"); },
              undef: async () => undefined,
              nothing() { }
            };
            """);
        Assert.Equal(string.Join("\n", "False|True|False|True|False", "in,1,2,3,4,5,caller", "Cannot convert undefined or null to object", "nofn is not a function", "x is null", "00"),
            Call(js, "BlazorAutoGen['Ops'].Run(0)").AsString());
    }

    // await of a null task throws; Task.WhenAll checks its tasks; a Task.Delay (or a WhenAll) that has finished goes on at
    // once, as .NET does.
    [Fact]
    public void Null_tasks_throw_and_finished_delays_go_on_at_once()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ops
            {
                private static Task? NoTask() => null;
                private static Task<int>? NoResult() => null;
                public static async Task<string> Run(int one)
                {
                    var r = new List<string>();
                    Task? t = null;
                    try { await t!; r.Add("no"); } catch (Exception e) { r.Add(e.Message); }
                    try { await NoTask()!; r.Add("no"); } catch (Exception e) { r.Add(e.Message); }
                    try { await NoResult()!; r.Add("no"); } catch (Exception e) { r.Add(e.Message); }
                    try { await Task.WhenAll(Task.CompletedTask, null!); r.Add("no"); } catch (Exception e) { r.Add(e.Message); }
                    try { await Task.WhenAll((Task[])null!); r.Add("no"); } catch (Exception e) { r.Add(e.Message); }
                    try { await Task.WhenAll(Task.FromResult(1), (Task<int>)null!); r.Add("no"); } catch (Exception e) { r.Add(e.Message); }
                    var log = new List<string>();
                    var d = Task.Delay(one); var all = Task.WhenAll(Task.Delay(one));
                    await Task.Delay(50);
                    async Task F() { log.Add("in"); await d; log.Add("a"); await all; log.Add("b"); }
                    var x = F(); log.Add("caller"); await x;
                    r.Add(string.Join(",", log));
                    // A WhenAll that failed throws again at once.
                    log.Clear();
                    async Task Fail(string m) { await Task.Delay(one); throw new InvalidOperationException(m); }
                    var w = Task.WhenAll(Fail("a"));
                    try { await w; } catch (Exception e) { log.Add(e.Message); }
                    async Task G() { log.Add("in"); try { await w; } catch (Exception e) { log.Add("again " + e.Message); } log.Add("after"); }
                    var g = G(); log.Add("caller"); await g;
                    // So does a WhenAll of finished tasks one of which failed; _ = value evaluates it.
                    async Task H() { log.Add("in"); try { await Task.WhenAll(Task.CompletedTask, w); } catch (Exception e) { log.Add("x " + e.Message); } log.Add("after"); }
                    var h = H(); log.Add("caller"); await h;
                    string? s = null;
                    try { _ = s!.Length; log.Add("no"); } catch (Exception e) { log.Add(e.Message); }
                    s = "ab"; _ = s.Length;
                    r.Add(string.Join(",", log));
                    return string.Join("\n", r);
                }
            }
            """);
        var nre = "Object reference not set to an instance of an object.";
        Assert.Equal(string.Join("\n", nre, nre, nre, "The tasks argument included a null value. (Parameter 'tasks')", "Value cannot be null. (Parameter 'tasks')",
            "The tasks argument included a null value. (Parameter 'tasks')", "in,a,b,caller", "a,in,again a,after,caller,in,x a,after,caller," + nre), Call(js, "BlazorAutoGen['Ops'].Run(1)").AsString());
    }

    // A computed property of a type compiled in another project: its getter, recorded there, computes it here, on an object made
    // here or read from JSON, and is sent as .NET sends it. One that reads what isn't in the object fails the build, with the reason.
    [Fact]
    public void A_computed_property_of_a_type_compiled_elsewhere_is_computed_here()
    {
        const string types = "namespace T { public class C { private readonly int _f = 3; public int A { get; set; } = 2; public int X => A * 10; public int Y { get { return X + 1; } } public int Kept => _f; public int Bad => System.Environment.ProcessId; } }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
        using var image = new MemoryStream();
        Assert.True(compiled.Emit(image).Success);
        MetadataReference[] library = [MetadataReference.CreateFromImage(image.ToArray())];
        const string app = "[ClientOnly] public static partial class Ui { public static async Task<string> R() { var c = await Http.GetJson<T.C>(\"c\"); return new T.C().X + \",\" + c.X + \",\" + c.Y; } }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + app, ProjectKind.Server, extra: library), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        var js = new Engine();
        js.Execute(FakeBrowser);
        js.Execute(Bundle(output));
        js.Execute("responses.c = { a: 7 };");
        Assert.Equal("20,70,71", Call(js, "BlazorAutoGen['Ui'].R()").AsString());
        // (A private field, which the app doesn't see: what the type's project recorded sets and reads it.)
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + app.Replace("c.Y", "c.Kept"), ProjectKind.Server, extra: library), out output, out diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        js = new Engine();
        js.Execute(FakeBrowser);
        js.Execute(Bundle(output));
        js.Execute("responses.c = { a: 7 };");
        Assert.Equal("20,70,3", Call(js, "BlazorAutoGen['Ui'].R()").AsString());
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + app.Replace("c.Y", "c.Bad"), ProjectKind.Server, extra: library), out _, out diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains("'C.Bad' is computed by code that can't be translated"));
    }

    // A property whose accessors run code: .NET runs it on every read and write, and so does the object here, JSON's values included.
    [Theory]
    [InlineData(false, "new T.C1 { X = 5 }.X", 10)]
    [InlineData(false, "Set(new T.C2())", 0)]
    [InlineData(false, "(await Http.GetJson<T.C2>(\"c\")).X", 0)]
    [InlineData(true, "new T.C1 { X = 5 }.X", 10)]
    [InlineData(true, "(await Http.GetJson<T.C2>(\"c\")).X", 0)]
    public void Properties_whose_accessors_run_code_run_it(bool compiledElsewhere, string use, int expected)
    {
        const string types = """
            namespace T
            {
                public class C1 { private int _x; public int X { get => _x; set => _x = value * 2; } }
                public class C2 { private int _x; public int X { get { return _x; } set { _x = value < 0 ? 0 : value; } } }
            }
            """;
        var app = "[ClientOnly] public static partial class Ui { " + (use.StartsWith("Set") ? "private static int Set(T.C2 c) { c.X = -1; return 0; } " : "") + "public static async Task<int> R() { await Task.CompletedTask; return " + use + "; } }";
        System.Collections.Immutable.ImmutableArray<Diagnostic> diagnostics;
        Compilation output;
        if (compiledElsewhere)
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
            using var image = new MemoryStream();
            Assert.True(compiled.Emit(image).Success);
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + app, ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out output, out diagnostics);
        }
        else Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types + "\n" + app, ProjectKind.Server), out output, out diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        var js = new Engine();
        js.Execute(FakeBrowser);
        js.Execute(Bundle(output));
        js.Execute("responses.c = { x: -4 };");
        Assert.Equal(expected, Call(js, "BlazorAutoGen['Ui'].R()").AsNumber());
    }

    [Fact]
    public void Console_writes_values_as_dotnet_does()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ops
            {
                public static void Run(int? none, double big, bool yes) { Console.WriteLine(yes); Console.WriteLine(big); Console.WriteLine(none); Console.WriteLine("s"); }
            }
            """);
        js.Execute("globalThis.logged = []; globalThis.console = { log: v => logged.push(v), error: v => logged.push(v) };");
        Call(js, "BlazorAutoGen['Ops'].Run(null, 1e21, true)");
        Assert.Equal("True|1E+21||s", js.Evaluate("logged.join('|')").AsString());
    }

    [Fact]
    public void An_internal_method_with_an_internal_parameter_type_gets_an_internal_helper()
    {
        var (_, output) = Run("""
            internal enum Mode { A, B }
            [ClientOnly] public static partial class T { internal static void Set(Mode m) { } public static void Go() { } }
            """);
        Assert.Contains("internal static string Set(global::Mode m)", Generated(output));
        Assert.Contains("public static string Go()", Generated(output));
    }

    // A class named Js clashes with its helpers.
    [Theory]
    [InlineData("can't be named Js", "namespace App { [ClientOnly] public static partial class Js { public static void Go() { } } }")]
    public void Projects_and_names_the_translation_cant_follow_fail_the_build(string message, string source)
    {
        var compilation = (CSharpCompilation)Compile(Usings + source, ProjectKind.Server);
        Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id is "BAG031" or "BAG032" && d.GetMessage().Contains(message));
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error && d.Id.StartsWith("CS"));
    }

    [Fact]
    public void Unchecked_code_and_doubles_are_fine_in_a_project_that_checks_overflow()
    {
        // (Division and conversions that can't overflow neither: int.MinValue / -1 throws either way, as the translation does.)
        var compilation = (CSharpCompilation)Compile(Usings + "[ClientOnly] public static partial class Ui { public static double M(int a, double d, byte b, char c) { var q = a / 2; q %= 3; q /= 2; var m = a % 3; return unchecked(a + 1) + d * 2 + (double)a + (int)b + (int)c + (float)q + m; } }", ProjectKind.Server);
        Driver().RunGeneratorsAndUpdateCompilation(compilation.WithOptions(compilation.Options.WithOverflowChecks(true)), out _, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Id == "BAG032");
    }

    // A [ClientOnly] class compiled in a project where the generator didn't run has no script for the browser.
    [Fact]
    public void Calling_a_referenced_class_without_its_script_fails_the_build()
    {
        var library = Compile(Usings + "namespace Lib { [ClientOnly] public static partial class X { public static int M(int a = 5) => a * 2; } }", ProjectKind.PlainClient, name: "Lib");
        using var image = new MemoryStream();
        Assert.True(library.Emit(image).Success);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "[ClientOnly] public static partial class Ui { public static int R() => Lib.X.M(); }",
            ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains("without its script"));
    }

    // Two referenced projects with a [ClientOnly] class of one name: the browser would keep one script.
    [Fact]
    public void Two_client_only_classes_of_one_name_fail_the_build()
    {
        var images = new List<MetadataReference>();
        foreach (var (name, method) in new[] { ("LibA", "A"), ("LibB", "B") })
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "namespace Ns { [ClientOnly] public static partial class Ui { public static int " + method + "() => 1; } }",
                ProjectKind.PlainClient, name: name), out var compiled, out _);
            using var image = new MemoryStream();
            Assert.True(compiled.Emit(image).Success);
            images.Add(MetadataReference.CreateFromImage(image.ToArray()));
        }
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "public static class Host { }", ProjectKind.Server, extra: [.. images]), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG031" && d.GetMessage().Contains("named 'Ns.Ui'"));
    }

    // Values held as object say their .NET type (see Objects_run_as_in_dotnet), but not which box they are in: == of two, and
    // finding such items, are build errors. Null tests, patterns, casts and boxing are fine.
    [Theory]
    [InlineData("object a = 5, b = 5; return a == b ? 1 : 0;", true)]
    [InlineData("IComparable<int> a = 5, b = 5; return a != b ? 1 : 0;", true)]
    [InlineData("ValueType a = 5, b = 5; return a == b ? 1 : 0;", true)]
    [InlineData("var l = new List<object> { 1.0 }; return l.Contains(1) ? 1 : 0;", true)]
    [InlineData("var l = new List<object> { 1.0 }; return l.IndexOf(1);", true)]
    [InlineData("object o = 1.0; return o is 1 ? 1 : 0;", false)]
    [InlineData("object o = 1.0; return o is > 0 ? 1 : 0;", false)]
    [InlineData("object o = 1.0; return o switch { 1 => 1, _ => 0 };", false)]
    [InlineData("object o = 1.0; switch (o) { case 1: return 1; } return 0;", false)]
    [InlineData("object o = 1.5; return (int)o;", false)]
    [InlineData("object o = 7; return ((string)o).Length;", false)]
    [InlineData("Base b = new Other(); return ((Der)b).Y;", false)]
    [InlineData("var l = new List<Base> { new Other() }; var n = 0; foreach (Der d in l) n += d.Y; return n;", false)] // (it throws, as .NET does)
    [InlineData("object[] a = new string[1]; return a.Length;", true)]
    [InlineData("IList<Base> a = new Der[1]; return a.Count;", true)]
    [InlineData("ICollection<object> a = new string[1]; return a.Count;", true)]
    [InlineData("IReadOnlyList<Base> a = new Der[1]; IEnumerable<object> e = new string[1]; return a.Count;", false)]
    [InlineData("var names = new[] { \"a\" }; JsObject.Global(\"lib\").Call(\"f\", names); return 0;", false)]
    [InlineData("var f = Fl.A; return f switch { Fl.A => 1, Fl.C => 2 };", true)]
    [InlineData("var d = Dup.B; return d switch { Dup.A => 1 };", true)]
    [InlineData("object? o = null; return o == null && o is null && !(o is not null) ? 1 : 0;", false)]
    [InlineData("object o = 5; Base b = new Der(); return o != null && b is not null ? 1 : 0;", false)]
    [InlineData("var f = Fl.A; return f switch { Fl.A => 1, _ => 0 };", false)]
    [InlineData("Der d = new Der(); Base b = d; return b == d ? 1 : 0;", false)]
    public void Values_that_dont_carry_their_type_fail_the_build_where_dotnet_uses_it(string body, bool fails)
    {
        var source = Usings + """
            [Flags] public enum Fl { None = 0, A = 1, C = 4 }
            public enum Dup { A = 1, B = 1 }
            public class Base { }
            public class Der : Base { public int Y { get; set; } = 2; }
            public class Other : Base { }
            [ClientOnly] public static partial class Ui { public static int R() { BODY } }
            """.Replace("BODY", body);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out var output, out var diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error && !d.Id.StartsWith("BAG", StringComparison.Ordinal)));
        Assert.True(fails == diagnostics.Any(d => d.Id == "BAG032" && (d.GetMessage().Contains("carry") || d.GetMessage().Contains("whether it's the very same object") || d.GetMessage().Contains("[Flags]") || d.GetMessage().Contains("covariance"))), string.Join("; ", diagnostics.Select(d => d.GetMessage())));
    }

    // throw; rethrows the exception caught, even after the catch assigns its variable.
    [Fact]
    public void Rethrow_throws_the_exception_caught_after_its_variable_is_assigned()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ops
            {
                public static string Run()
                {
                    try { try { throw new Exception("inner"); } catch (Exception e) { e = new Exception("replaced"); if (e.Message == "") return ""; throw; } }
                    catch (Exception e2) { return e2.Message; }
                }
            }
            """);
        Assert.Equal("inner", Call(js, "BlazorAutoGen['Ops'].Run()").AsString());
    }

    // The same method, run by .NET and as its script: exceptions made with every kind of actual value and by an app's own
    // classes, ?? between types, and element writes whose value throws first.
    [Fact]
    public void Exceptions_coalescing_and_element_writes_are_dotnets()
    {
        if (Environment.Version.Major < 10) return; // .NET 10's text for a null message
        var (js, output) = Run("""
            namespace R
            {
                public enum Kd { A, B, C = 5 }
                public class Ex2 : Exception { public Ex2(string m, int c) : base(m) { } }
                public class Ex3 : ArgumentException { public Ex3(string m) : base(m, m) { } }
                public class Pex(string m) : InvalidOperationException(m);
                public class Aex(object? v) : ArgumentOutOfRangeException("p", v, "bad");
                public class Outer { public class Ex4 : Exception { } public class Ex5<T> : Exception { } }
                [ClientOnly]
                public static partial class Ops
                {
                    private static int N(List<string> l, string s) { l.Add(s); return 1; }
                    private static string S(List<string> l, string s) { l.Add(s); return s; }
                    private static string M(Action f) { try { f(); return "none"; } catch (Exception e) { return e.Message; } }
                    private static int Pick(Kd k) => k switch { Kd.A => 1, _ => throw new ArgumentOutOfRangeException(nameof(k), k, null) };
                    public static string Run()
                    {
                        var r = new List<string>();
                        var l = new List<string>();
                        r.Add(M(() => Pick(Kd.B)));
                        r.Add(M(() => Pick((Kd)3)));
                        Kd? none = null; float? nf = null; object boxed = 5;
                        r.Add(M(() => throw new ArgumentOutOfRangeException("x", none, "m")));
                        r.Add(M(() => throw new ArgumentOutOfRangeException("x", nf, "m")));
                        r.Add(M(() => throw new ArgumentOutOfRangeException("x", 1.1f, "m")));
                        r.Add(M(() => throw new ArgumentOutOfRangeException("x", 1.5, "m")));
                        r.Add(M(() => throw new ArgumentOutOfRangeException("x", (object)true, "m")));
                        r.Add(M(() => throw new ArgumentOutOfRangeException("x", 'c', "m")));
                        r.Add(M(() => throw new Aex(Kd.C)));
                        r.Add(M(() => throw new ArgumentOutOfRangeException(S(l, "p1"), N(l, "p2"), S(l, "p3"))));
                        r.Add(M(() => throw new Ex2("m", N(l, "n"))));
                        r.Add(M(() => throw new Ex3(S(l, "s"))));
                        r.Add(M(() => throw new Pex("prim")));
                        r.Add(M(() => throw new Outer.Ex4()));
                        r.Add(M(() => throw new Outer.Ex5<int>()));
                        char? c = 'a'; char? cn = null; var s = "a"; string? sn = null; int? n = 16777217; var arr = new int[98];
                        int i = c ?? 0; int j = s?[0] ?? 7; double h = c ?? 1.5; float f = n ?? 1.5f; int k = cn ?? 9; int q = sn?[0] ?? 7; char cc = c ?? 'z'; int cz = c ?? 'z';
                        arr[c ?? 0] = 4;
                        r.Add(i + "," + j + "," + h + "," + (f - 16777216f) + "," + k + "," + q + "," + cc + "," + cz + "," + arr[97]);
                        var a = new int[2]; var z = 0; var li = new List<int> { 1 }; int[]? na = null;
                        r.Add(M(() => a[5] = 1 / z));
                        r.Add(M(() => li[5] = a[3]));
                        r.Add(M(() => a[N(l, "i") + 4] = a[N(l, "v")]));
                        r.Add(M(() => na![0] = a[1] + 1));
                        r.Add(M(() => { foreach (var x in li) li[0] = x + 1; }));
                        var last = a[0] = a[1] + 3; li[0] = last + 1; a[1] = a[0];
                        r.Add(last + "," + a[0] + "," + a[1] + "," + li[0]);
                        return string.Join("\n", r) + "\n" + string.Join(",", l);
                    }
                }
            }
            """);
        Assert.Contains("Actual value was B.", SameAsDotnet(js, output, "R.Ops"));
    }

    // The class's Run() by .NET and as its script; its text, which is the same.
    // jint: false for what Jint can't run (its generators lose items).
    internal static string SameAsDotnet(Engine js, Compilation output, string type, bool jint = true)
    {
        using var image = new MemoryStream();
        Assert.True(output.Emit(image).Success);
        var run = System.Reflection.Assembly.Load(image.ToArray()).GetType(type, throwOnError: true)!.GetMethod("Run")!;
        var expected = OneThread.Run(() => run.Invoke(null, null)!);
        expected = expected.Replace("\r\n", "\n"); // Environment.NewLine, "\n" in the browser
        if (jint) Assert.Equal(expected, Call(js, "BlazorAutoGen['" + type + "'].Run()").AsString());
        // Jint is .NET itself where it formats a number, matches a category or orders text, so it can agree by accident: the
        // script runs in node too (V8, a browser's engine), where there is one.
        if (InNode(Bundle(output), type) is { } real) Assert.Equal(expected, real);
        return expected;
    }

    // Runs code on one thread, what follows an await included, as Blazor WebAssembly and a browser do. On the thread pool a
    // Task.Delay(1) could end, and the rest of its method run, between two statements of its caller.
    private sealed class OneThread : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback Do, object? State)> _next = new();

        public override void Post(SendOrPostCallback d, object? state) => _next.Add((d, state));

        public static string Run(Func<object> run)
        {
            var (saved, here) = (Current, new OneThread());
            SetSynchronizationContext(here);
            try
            {
                var result = run();
                if (result is not Task<string> running) return (string)result;
                running.ContinueWith(_ => here.Post(_ => { }, null), TaskScheduler.Default); // (wakes the loop)
                while (!running.IsCompleted) { var (what, state) = here._next.Take(); what(state); }
                return running.GetAwaiter().GetResult();
            }
            finally { SetSynchronizationContext(saved); }
        }
    }

    // However long the caller takes, what follows the await waits for it.
    [Fact]
    public async Task Comparisons_run_dotnets_side_on_one_thread()
    {
        static async Task<string> Go(int wait)
        {
            var n = 1;
            using var did = new ManualResetEventSlim();
            async Task Later() { await Task.Delay(1); n = 2; did.Set(); }
            var later = Later();
            did.Wait(wait); // (the thread is held: only another could go on)
            var before = n;
            await later;
            return before + "," + n;
        }
        Assert.Equal("1,2", OneThread.Run(() => Go(100)));
        Assert.Equal("2,2", await Task.Run(() => Go(60_000))); // (the thread pool, as before)
    }

    // What the script's Run() gives in node; null without node. Its Intl has the current culture's collation only: the text of numbers
    // and dates is the invariant culture's in these tests, as it is without Intl.
    internal static string? InNode(string bundle, string type, string? timeZone = null)
    {
        var file = Path.Combine(Path.GetTempPath(), "bag-same-" + Guid.NewGuid().ToString("N") + ".js");
        var culture = CultureInfo.CurrentCulture.Name is { Length: > 0 } name ? JsLiteral.String(name) : "'en'";
        File.WriteAllText(file, "globalThis.window = globalThis; { const C = Intl.Collator; Object.defineProperty(globalThis, 'Intl', { value: { Collator: function (l, o) { return new C(l ?? " + culture + ", o); } } }); }\n"
            + "(0, eval)(" + JsLiteral.String(bundle) + ");\n(async () => { const r = await BlazorAutoGen[" + JsLiteral.String(type) + "].Run(); let t = ''; for (let i = 0; i < r.length; i++) t += r.charCodeAt(i).toString(16).padStart(4, '0'); console.log(t); })();"); // (as UTF-16: half a surrogate pair has no other form)
        try
        {
            System.Diagnostics.Process? node;
            var start = new System.Diagnostics.ProcessStartInfo("node", "\"" + file + "\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            if (timeZone is not null) start.Environment["TZ"] = timeZone;
            try { node = System.Diagnostics.Process.Start(start); }
            catch (System.ComponentModel.Win32Exception) { return null; }
            var errors = node!.StandardError.ReadToEndAsync();
            var written = node.StandardOutput.ReadToEnd();
            node.WaitForExit();
            Assert.True(node.ExitCode == 0, "node: " + string.Join("\n", errors.Result.Split('\n').Where(l => l.Length < 500).Take(12)));
            return string.Concat(written.Trim().Chunk(4).Select(h => (char)Convert.ToInt32(new string(h), 16)));
        }
        finally { File.Delete(file); }
    }

    // A char in parentheses, before ! or unchecked, used as a number is converted once; sbyte and short /= -1 wrap; an
    // exception's actual value has the type of the constructor parameters it came through; x.Y is read before a[i]'s check.
    [Fact]
    public void Parenthesized_chars_and_values_passed_on_are_dotnets()
    {
        if (Environment.Version.Major < 10) return; // .NET 10's text for a null message
        var (js, output) = Run("""
            namespace Q
            {
                public enum Co { Red, Green }
                public class Od(double v) : ArgumentOutOfRangeException("p", v, "m");
                public class Of(float f) : Od(f);
                public class Oi(int v) : ArgumentOutOfRangeException("p", v, "m");
                public class Oc(char c) : Oi(c);
                public class Oe(Co c = Co.Green) : ArgumentOutOfRangeException("p", c, "m");
                public class Oo(object? v) : ArgumentOutOfRangeException("p", v, "m");
                public class Op(Co c) : Oo(c);
                public class Nd { public int V { get; set; } }
                [ClientOnly]
                public static partial class Ops
                {
                    private static string M(Action f) { try { f(); return "none"; } catch (Exception e) { return e.Message.Replace("\r\n", "\n"); } }
                    private static int Id(int x) => x;
                    public static string Run()
                    {
                        var r = new List<string>();
                        char c = 'c', d = 'd'; char? n = 'c'; char? z = null; var s = "abc"; var b = true; string? sn = null; var a = new int[120];
                        r.Add(((c) + 1) + "," + ((s[0]) - 'a') + "," + ((b ? c : d) + 1) + "," + ((n ?? 'z') + 1) + "," + ((s?[1] ?? 'z') - 'a') + "," + ((sn?[1] ?? 'z') - 'a'));
                        int k = (c); int k2 = ((b ? c : d)); a[(c)] = 3; int k3 = (c = 'e'); int k4 = c switch { 'e' => 5, _ => 6 };
                        r.Add(k + "," + k2 + "," + a[99] + "," + k3 + "," + c + "," + k4 + "," + ((c switch { 'e' => 'g', _ => 'h' }) - 'a'));
                        r.Add(((c) == 'e') + "," + ((d) >= '0' && (d) <= '9') + "," + ((n ?? 'z') == 'c') + "," + ((z ?? d) == 'd') + "," + ((n) == 'c') + "," + ((z) == null));
                        r.Add((n! + 1) + "," + (n!.Value + 1) + "," + (unchecked(c) + 1) + "," + ((n) ?? 5) + "," + ((z) ?? 5) + "," + (((n)) ?? 5) + "," + Id((c)) + "," + (double)(c) + "," + -(c) + "," + ~(c) + "," + ((int)(c)) + "," + (char)((c) + 1));
                        float f = (16777217); float f2 = (b ? 16777217 : 0); int i = 16777217; float f3 = (i); r.Add((f - 16777216f) + "," + (f2 - 16777216f) + "," + (f3 - 16777216f));
                        k += (c); k -= (d); r.Add(k + "," + new List<int> { (c), c }[0] + "," + new int[] { (c) }[0] + "," + (b ? (c) : 1) + "," + $"{(c)}{(c) + 1}" + "," + (s + (c)) + "," + ((c) + s));
                        sbyte sb = -128; sb /= -1; short h = short.MinValue; h /= -1; sbyte? sq = -128; sq /= -1; short[] ha = { short.MinValue }; ha[0] /= -1; byte by = 200; by /= 3;
                        r.Add(sb + "," + h + "," + sq + "," + ha[0] + "," + by);
                        r.Add(M(() => throw new Od(1.1f)) + M(() => throw new Of(1.1f)) + M(() => throw new Oc('a')) + M(() => throw new Oe()) + M(() => throw new Oe(Co.Red)) + M(() => throw new Op(Co.Green)) + M(() => throw new Oo(1.1f)) + M(() => throw new Oo(null)));
                        Nd? nd = null; string? ns = null; var li = new List<int>();
                        r.Add(M(() => a[500] = nd!.V) + M(() => a[500] = ns!.Length) + M(() => li[5] = nd!.V));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        Assert.StartsWith("100,0,100,100,1,25", SameAsDotnet(js, output, "Q.Ops"));
    }

    // Languages whose signs have a direction mark (Hebrew, Persian: .NET takes no bare sign there), Swedish's U+2212 and
    // French's no-break space: Intl's parts as browsers give them, .NET 10's text and parsing.
    [Theory]
    [InlineData("\u200e", "-", ",", ".", "\u200e-1.5E\u200e+20", "\u200e-1.5=-1.5;-1.5=x;+2=x;\u200e+2=2;1e\u200e-2=0.01;1e-2=x;\u200e-∞=-Infinity;-∞=x")]
    [InlineData("\u200e", "\u2212", "\u066c", "\u066b", "\u200e\u22121\u066b5E\u200e+20", "\u200e\u22121\u066b5=-1.5;-1=x;\u22121=x;∞=Infinity")]
    [InlineData("", "\u2212", "\u00a0", ",", "\u22121,5E+20", "\u22121,5=-1.5;-1,5=-1.5;+2=2;1e\u22122=0.01;1e-2=0.01;\u2212∞=-Infinity;-∞=x;+∞=Infinity")]
    [InlineData("", "-", "\u202f", ",", "-1,5E+20", "1\u00a0234,5=1234.5;1 234,5=1234.5;-∞=-Infinity")]
    public void Signs_and_separators_of_other_languages(string mark, string minus, string group, string point, string text, string parses)
    {
        var (js, _) = Run(CultureSource);
        js.Execute($$"""
            globalThis.Intl = { NumberFormat: function () { return {
                formatToParts: () => [{ type: 'literal', value: '{{mark}}' }, { type: 'minusSign', value: '{{minus}}' }, { type: 'integer', value: '1' }, { type: 'group', value: '{{group}}' },
                                      { type: 'integer', value: '234' }, { type: 'decimal', value: '{{point}}' }, { type: 'fraction', value: '5' }],
                format: x => Number.isNaN(x) ? 'NaN' : x === Infinity ? '∞' : (x < 0 ? '{{mark}}{{minus}}' : '') + Math.abs(x) }; } };
            """);
        Assert.Equal(text, Call(js, "BlazorAutoGen['Num'].Text(-1.5e20)").AsString());
        foreach (var parse in parses.Split(';'))
        {
            var (written, value) = (parse[..parse.LastIndexOf('=')], parse[(parse.LastIndexOf('=') + 1)..]);
            Assert.Equal(parse, written + "=" + js.Evaluate("(() => { try { return String(BlazorAutoGen['Num'].Parse(" + JsLiteral.String(written) + ")); } catch (e) { return 'x'; } })()").AsString());
        }
    }

    // new() as a collection expression's item (which Roslyn 4.8 gives no type), a null receiver before a bad argument,
    // and spreads copied once everything up to the last one is evaluated.
    [Fact]
    public void Items_made_with_new_null_receivers_and_later_spreads_are_dotnets()
    {
        if (Environment.Version.Major < 10) return;
        var (js, output) = Run("""
            namespace W
            {
                public class Line { public int Q { get; set; } = 1; public string N { get; set; } = "n"; public List<Line> Sub { get; set; } = []; }
                public record Pt(int X, int Y = 2);
                public struct Sp { public int A { get; set; } public Sp(int a) { A = a; } }
                public class Leaf { public int Q { get; set; } = 1; }
                public class Order { public List<Leaf> Items { get; set; } = [new() { Q = 9 }, new()]; }
                [ClientOnly]
                public static partial class Ops
                {
                    private static string M(Action f) { try { f(); return "none"; } catch (Exception e) { return e.Message.Replace("\r\n", "\n"); } }
                    private static int Add(List<int> l, int v) { l.Add(v); return 7; }
                    private static List<int> More(List<int> l) { l.Add(5); return l; }
                    private static int Cnt(Leaf[] a) => a.Length + a[0].Q;
                    public static string Run()
                    {
                        var r = new List<string>();
                        List<Leaf> l = [new() { Q = 3 }, new(), (new() { Q = 4 })];
                        Pt[] p = [new(1), new(2, 3), new(Y: 5, X: 4)];
                        Sp[] s = [new(6), new(), new() { A = 8 }];
                        var o = new Order(); var o2 = new Order { Items = [new() { Q = 5 }] };
                        char h = 'h'; Sp[] ch = [new(h), new((h)), new() { A = h }]; List<Line> deep = [new() { Sub = [new() { Q = h, Sub = [] }] }];
                        r.Add(l[0].Q + "," + l[1].Q + "," + l[2].Q + "," + p[0].X + p[0].Y + p[1].Y + p[2].X + p[2].Y + "," + s[0].A + s[1].A + s[2].A + "," + o.Items[0].Q + o.Items[1].Q + o2.Items[0].Q + "," + Cnt([new()]) + "," + ch[0].A + ch[1].A + ch[2].A + "," + deep[0].Sub[0].Q);
                        string? n = null; List<int>? nl = null; List<Sp>? ns = null;
                        r.Add(M(() => n!.Substring(-1)) + M(() => n!.Substring(-1, 2)) + M(() => n!.PadLeft(-1)) + M(() => n!.PadRight(-1, 'x')) + M(() => nl!.Insert(-1, 1)) + M(() => nl!.AddRange((int[])null!)) + M(() => ns!.AddRange((Sp[])null!)));
                        r.Add(M(() => "ab".Substring(-1)) + M(() => "ab".Substring(3)) + M(() => "ab".Substring(1, 5)) + M(() => new List<int>().Insert(-1, 1)) + M(() => new List<int>().Insert(1, 1)) + M(() => new List<Sp>().AddRange((Sp[])null!)));
                        var a = new List<int> { 1 }; List<int> b = [.. a, Add(a, 2), .. a, Add(a, 3)];
                        int[] c = [9, 8]; IReadOnlyList<int> d = [.. c, (c[0] += 5), .. c, c[1] = 1]; int[] e = [.. a, .. More(a)]; double[] f = [.. c, Add(a, 4), .. "a"];
                        var sl = new List<Sp> { new(1) }; Sp[] g = [.. sl, new(2), .. sl]; g[0].A = 50; sl.AddRange(g); g[1].A = 60;
                        r.Add(string.Join(",", b) + "|" + string.Join(",", d) + "|" + string.Join(",", e) + "|" + string.Join(",", f) + "|" + sl[0].A + "," + sl[1].A + "," + sl[2].A + "," + g[2].A);
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        Assert.StartsWith("3,1,4,12345,608,915,2,104104104,104", SameAsDotnet(js, output, "W.Ops"));
    }

    // Spreads copied late (short, counted) or one after the other, with .NET's message for a null one; and a struct's
    // property set to a value that replaces the struct meanwhile: written to the new one.
    [Fact]
    public void Spreads_in_order_and_structs_replaced_meanwhile_are_dotnets()
    {
        if (Environment.Version.Major < 10) return;
        var (js, output) = Run("""
            namespace Z
            {
                public struct P { public int X { get; set; } public int Y { get; set; } public string? S { get; set; } public double D { get; set; } public int? N { get; set; } }
                [ClientOnly]
                public static partial class Ops
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return e.Message; } }
                    private static int Add(List<int> l) { l.Add(2); return 9; }
                    private static string J(IEnumerable<int> l) => string.Join(",", l);
                    private static string T(P p) => p.X + "," + p.Y + "," + p.S + "," + p.D + "," + p.N;
                    private static int Rep(P[] a, int i) { a[i] = new P { X = 9, Y = 9, S = "r", D = 9 }; return 1; }
                    public static string Nulls()
                    {
                        var r = new List<string>(); List<int> l = [1]; IEnumerable<int> e = l;
                        List<int>? nl = null; IEnumerable<int>? ne = null; int[]? na = null; string? ns = null;
                        r.Add(M(() => { List<int> x = [.. ne!, 0]; return J(x); }));
                        r.Add(M(() => { List<int> x = [0, 0, 0, .. nl!]; return J(x); }));
                        r.Add(M(() => { int[] x = [.. l, .. na!]; return J(x); }));
                        r.Add(M(() => { int[] x = [.. e, .. na!]; return J(x); }));
                        r.Add(M(() => { char[] x = ['a', 'b', 'c', .. ns!]; return "" + x.Length; }));
                        r.Add(M(() => { double[] x = [0, 0, 0, .. na!]; return "" + x.Length; }));
                        return string.Join("|", r);
                    }
                    public static string Run()
                    {
                        var r = new List<string>();
                        List<int> l = [1]; List<int> a1 = [.. l, Add(l), .. l]; r.Add(J(a1));
                        l = [1]; List<int> a2 = [0, .. l, Add(l), .. l]; r.Add(J(a2));
                        l = [1]; List<int> a3 = [Add(l), .. l, Add(l), .. l]; r.Add(J(a3));
                        l = [1]; IEnumerable<int> e = l; List<int> a4 = [.. e, Add(l), .. e]; r.Add(J(a4));
                        l = [1]; int[] a5 = [.. l, Add(l), .. e, .. l]; r.Add(J(a5));
                        var q = new P { X = 2, Y = 3, S = "a", D = 1.5 };
                        int F() { q = new P { X = 9, Y = 9, S = "z", D = 9 }; return 1; }
                        q.X = F(); r.Add(T(q)); q.X = 2; q.X += F(); r.Add(T(q)); q.D *= F() + 1; r.Add(T(q)); q.S += F(); r.Add(T(q)); q.N = F(); r.Add(T(q)); q.N = 5; q.N -= F(); r.Add(T(q));
                        q.Y = (q = new P { X = 5, Y = 50 }).X; r.Add(T(q));
                        var a = new P[2]; a[0].X = Rep(a, 0); r.Add(T(a[0])); a[0].X = 3; a[0].X += Rep(a, 0); r.Add(T(a[0])); a[1].S += Rep(a, 1); r.Add(T(a[1]));
                        var i = 0; a[i++].Y += Rep(a, 0) + i; r.Add(i + ":" + T(a[0]));
                        r.Add(M(() => { a[5].X = Rep(a, 1); return "none"; }));
                        var other = new P { X = int.Parse("4") }; other.Y = int.Parse("6"); other.Y += int.Parse("1"); r.Add(T(other));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        // (As the .NET 10 SDK compiles them: Roslyn 4.8, which this test's .NET side has, throws otherwise for some.)
        const string collection = "Value cannot be null. (Parameter 'collection')", reference = "Object reference not set to an instance of an object.";
        Assert.Equal(string.Join("|", collection, collection, reference, collection, collection, reference), Call(js, "BlazorAutoGen['Z.Ops'].Nulls()").AsString());
        Assert.StartsWith("1,2,9,1,2\n0,1,9,1,2\n9,1,2,9,1,2,2\n1,9,1,2\n", SameAsDotnet(js, output, "Z.Ops"));
    }

    // A method sets a DTO's long, decimal, Guid, date and dictionary properties: what it can see and send of them is .NET's.
    [Fact]
    public void Properties_the_methods_cant_use_can_be_set()
    {
        var (js, output) = Run("""
            namespace U
            {
                public class Or { public Guid Id { get; set; } public Guid? Ref { get; set; } public int N { get; set; } }
                public class Wd { public long Big { get; set; } public long? Opt { get; set; } public decimal P { get; set; } public DateTime? At { get; set; } public Dictionary<string, int>? D { get; set; } public int N { get; set; } }
                public struct Sw { public long Big { get; set; } public int N { get; set; } }
                [ClientOnly]
                public static partial class Ops
                {
                    private static string M(Action f) { try { f(); return "none"; } catch (Exception e) { return e.Message; } }
                    public static string Run()
                    {
                        var r = new List<string>(); short sh = 3; int count = 4; int? ni = null; Wd? none = null;
                        var a = new Wd(); a.Big = 5; a.Opt = count; a.P = 1.5m; a.P = sh; a.At = DateTime.UtcNow; a.D = new(); a.N = 1;
                        r.Add((a.At != null) + "," + (a.D != null) + "," + (a.Opt == null));
                        var b = new Wd { Big = a.Big, Opt = a.Opt, P = a.P, N = a.N + 1 }; b.Big = a.Big; b.Opt = a.Big; b.P = a.P; b.At = a.At; b.D = a.D; b.P = a.Big;
                        r.Add((b.Opt == null) + "," + (b.D == a.D) + "," + b.N); b.Opt = null; r.Add((b.Opt == null) + ""); b.Opt = ni; r.Add((b.Opt == null) + "," + (b.Opt is null) + (a.Opt is not null) + a.Opt.HasValue + (b.Opt != null) + (null == b.Opt));
                        b.At = null; b.D = null; r.Add((b.At == null) + "," + (b.D == null));
                        Action set = () => a.Opt = null; set(); r.Add((a.Opt == null) + "");
                        r.Add(M(() => none!.Big = 5)); r.Add(M(() => a.Big = none!.Big)); r.Add(M(() => none!.D = new()));
                        var s = new Sw { Big = count, N = 2 }; var t = s; t.Big = 7; t.N = 3; r.Add(s.N + "," + t.N);
                        var l = new List<Wd>(); foreach (var x in new[] { a, b }) l.Add(new Wd { Big = x.Big, P = x.P, N = x.N }); r.Add(l[0].N + "," + l[1].N);
                        return string.Join("|", r);
                    }
                    public static async Task Send()
                    {
                        var o = new Or(); o.Id = Guid.NewGuid(); o.Ref = o.Id; o.N = 1; await Http.PostJson("out", o);
                        o.Id = Guid.Empty; o.Ref = null; await Http.PostJson("out", o);
                    }
                }
            }
            """);
        Assert.StartsWith("True,True,False|False,True,2|True|True,TrueTrueTrueFalseTrue|True,True|True|Object reference", SameAsDotnet(js, output, "U.Ops"));
        js.Execute("globalThis.crypto = { getRandomValues(a) { a[0] = Math.floor(Math.random() * 256); return a; } }; responses.out = null;");
        Call(js, "BlazorAutoGen['U.Ops'].Send()");
        Assert.Matches("""^\{"id":"([0-9a-f-]{36})","ref":"\1","n":1\}\{"id":"00000000-0000-0000-0000-000000000000","ref":null,"n":1\}$""", js.Evaluate("requests.map(r => r.init.body).join('')").AsString());
    }

    [Fact]
    public void A_js_helper_takes_params()
    {
        var (_, output) = Run("""
            [ClientOnly] public static partial class Ops { public static int Sum(string a, params int[] b) => b.Length; }
            public static class Uses { public static string A() => Ops.Js.Sum("x", 1, 2) + Ops.Js.Sum("x") + Ops.Js.Sum("x", new[] { 3 }); }
            """);
        Assert.Contains("params int[] b", Generated(output));
    }

    // The usual initial values of properties the methods can't use, in the app's project and in another.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Usual_initial_values_of_unused_properties_are_read(bool compiledElsewhere)
    {
        const string types = """
            namespace T
            {
                public class In
                {
                    public int A { get; set; }
                    public Dictionary<string, string> Tags { get; set; } = new();
                    public IDictionary<string, int> More { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    public Dictionary<int, int> Lit { get; set; } = [];
                    public decimal Price { get; set; } = 1.50m;
                    public long Big { get; set; } = 5;
                    public Guid None { get; set; } = Guid.Empty;
                    public DateTime Min { get; set; } = DateTime.MinValue;
                    public DateTime? Now { get; set; } = DateTime.UtcNow;
                    public TimeSpan Zero { get; set; } = TimeSpan.Zero;
                }
                public class New { public Guid Id { get; set; } = Guid.NewGuid(); public Guid Other { get; set; } = Guid.NewGuid(); }
                public record Rg(Guid Id = default, string N = "a");
                public record Rl(int N, long Id = 7, decimal P = 2.5m);
            }
            """;
        const string app = """
            [ClientOnly]
            public static partial class Ui
            {
                public static async Task<string> R()
                {
                    var x = await Http.GetJson<T.In>("a");
                    var made = new T.In { A = 4 };
                    await Http.PostJson("out", new T.New());
                    await Http.PostJson("out", new T.Rg());
                    var given = new T.New { Id = Guid.NewGuid(), Other = Guid.Empty }; var wide = new T.Rl(1, 9, 1m); var more = new T.In { Big = 6, Min = DateTime.Now, Tags = new() };
                    if (given == null || wide.N != 1 || more.Tags == null) return "wrong";
                    await Http.PostJson("out", await Http.GetJson<T.Rg>("a"));
                    var l = await Http.GetJson<T.Rl>("a");
                    return x.A + "," + (x.Tags != null) + "," + (x.Now != null) + "," + made.A + "," + (made.Tags == null) + "," + l.N;
                }
            }
            """;
        var extra = new List<MetadataReference>();
        if (compiledElsewhere)
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
            using var image = new MemoryStream();
            Assert.True(compiled.Emit(image).Success);
            extra.Add(MetadataReference.CreateFromImage(image.ToArray()));
        }
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + (compiledElsewhere ? "" : types) + app, ProjectKind.Server, extra: [.. extra]), out var output, out var diagnostics);
        Assert.True(diagnostics.All(d => d.Severity != DiagnosticSeverity.Error), string.Join("\n", diagnostics));
        var js = new Engine();
        js.Execute(FakeBrowser);
        js.Execute("globalThis.crypto = { getRandomValues(a) { for (let i = 0; i < a.length; i++) a[i] = Math.floor(Math.random() * 256); return a; } };");
        js.Execute(Bundle(output));
        js.Execute("responses.a = { a: 3 }; responses.out = null;");
        Assert.Equal("3,True,True,4,False,0", Call(js, "BlazorAutoGen['Ui'].R()").AsString());
        Assert.Matches("""^\{"id":"([0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12})","other":"(?!\1)[0-9a-f-]{36}"\}$""", js.Evaluate("requests[1].init.body").AsString());
        const string empty = """{"id":"00000000-0000-0000-0000-000000000000","n":"a"}""";
        Assert.Equal(empty + empty, js.Evaluate("requests[2].init.body + requests[4].init.body").AsString());
    }

    // What the script would get wrong without a word fails the build.
    [Theory]
    [InlineData("object o = 1; throw new ArgumentOutOfRangeException(\"p\", o, \"m\");", "whose text")]
    [InlineData("throw new ArgumentOutOfRangeException(\"p\", Fl.A, \"m\");", "[Flags]")]
    [InlineData("_ = Http.GetJson<Act>(\"u\"); return 0;", "can't be read")]
    [InlineData("_ = Http.GetJson<Ty>(\"u\"); return 0;", "can't be read")]
    [InlineData("_ = Http.GetJson<Wn>(\"u\"); return 0;", "never null")]
    [InlineData("_ = Http.GetJson<Rq>(\"u\"); return 0;", "is required and")]
    [InlineData("_ = Http.GetJson<Rr>(\"u\"); return 0;", "is required and")]
    [InlineData("_ = Http.GetJson<Rs>(\"u\"); return 0;", "is required and")]
    [InlineData("var d = new Da(); return d.L.IndexOf(d.L[0]) + Environment.ProcessId;", "ProcessId")]
    [InlineData("var t = Out(); return 0;", "a task of a task")]
    [InlineData("Array a = new[] { 1, 2 }; return System.Linq.Enumerable.Count(System.Linq.Enumerable.OfType<int>(a));", "keep it as its own type")]
    [InlineData("var c = new System.Net.Http.HttpClient(); return 0;", "Http.GetJson<T>(url)")]
    [InlineData("var t = new System.Threading.Timer(_ => { }, null, 1, 1); return 0;", "PeriodicTimer")]
    [InlineData("return System.Linq.Enumerable.Count(System.Linq.Enumerable.Select(new[] { 1 }, new DateOnly(2025, 1, 1).AddDays));", "value => new DateOnly(2025, 1, 1).AddDays(value)")]
    [InlineData("var k = 1; switch (k) { case 1: goto x; case 2: x: return 1; } return 0;", "write goto case")]
    [InlineData("return System.Globalization.CultureInfo.GetCultureInfo(\"fr-FR\").LCID;", "and no others")]
    public void What_would_differ_silently_fails_the_build(string body, string reason)
    {
        var source = Usings + $$"""
            using System.Text.Json.Serialization;
            public class B1(int x) { public virtual int V => x; }
            public class G1(int x) : B1(x + 1) { }
            public class G2(int y) : B1(y + 1) { }
            public class Over : Exception { public override string Message => "over"; }
            public class Under : Over { }
            [Flags] public enum Fl { A = 1, B = 2 }
            public class Act { public Action? A { get; set; } }
            public class Ty { public Type? A { get; set; } }
            public class Wn { [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int X { get; set; } }
            public class Rq { [JsonIgnore] public required string A { get; set; } }
            public class Rr { [JsonIgnore(Condition = (JsonIgnoreCondition)5)] public required int A { get; set; } }
            public class Rs { [JsonIgnore, JsonRequired] public int A { get; set; } }
            public class Da { public List<DateTime> L { get; set; } = new(); }
            [ClientOnly] public static partial class Ui
            {
                private static async Task<Task<int>> Out() { await Task.Delay(1); return Task.FromResult(1); }
                public static int R() { {{body}} }
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out var output, out var diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error && !d.Id.StartsWith("BAG", StringComparison.Ordinal)));
        Assert.True(diagnostics.Any(d => d.Id == "BAG032" && d.GetMessage().Contains(reason)), string.Join("; ", diagnostics.Select(d => d.GetMessage())));
    }

    private const string JsonTypes = """
        namespace J
        {
            using System.Text.Json.Serialization;
            public class G { public Guid Id { get; set; } public Guid? N { get; set; } public Uri? U { get; set; } [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Guid D { get; set; } }
            public class L { public long l { get; set; } public ulong U { get; set; } public decimal M { get; set; } }
            public class T { public DateTime t { get; set; } public DateTimeOffset O { get; set; } public DateOnly D { get; set; } public TimeOnly H { get; set; } public TimeSpan S { get; set; } public DateTime? N { get; set; } }
            public class X { public Dictionary<string, int>? D { get; set; } public IDictionary<string, int>? I { get; set; } public IReadOnlyDictionary<string, int>? R { get; set; } }
            public class E { public IEnumerable<string>? e { get; set; } }
            public record P(int A, DateTime At, Guid Id, long Big);
            public class Lc { public long Id { get; } public string N { get; set; } public decimal? P { get; } public Lc(long id, string n, decimal? p) { this.Id = id; N = n; P = p; } }
            public class Pc(long id, int n, ulong u) { public long Id { get; } = id; public ulong U { get; set; } = u; public int N { get; } = n + 1; }
            public class Rb(long id) { public long Id { get; } = id; }
            public class Rc(long id, int n) : Rb(id) { public int N { get; } = n; }
            public class Dc { public decimal Pr { get; set; } public long W { get; set; } public DateTime At { get; set; } public Dictionary<string, int> D { get; set; } public Guid G { get; set; } public Dc() { Pr = 1; W = 5; At = DateTime.UtcNow; D = new(); G = Guid.Empty; } }
            public class Gc { public Guid Id { get; } public int N { get; } public Gc(Guid id, int n) { Id = id; N = n; } }
            public class Sr { [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public Sr() { A = 3; } public required int A { get; set; } }
            public class Sq { [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public Sq() { A = 3; } [JsonRequired] public required int A { get; set; } }
            [JsonConverter(typeof(JsonStringEnumConverter))] public enum Se { A }
            public class Ba { public required int A { get; set; } [JsonPropertyOrder(3)] public required int B { get; set; } }
            public class De : Ba { public required int C { get; set; } [JsonPropertyOrder(-1)] public required int D { get; set; } }
            public enum By : byte { X } public enum In { X } public enum Us : uint { X }
            public class Eb { public By E { get; set; } public In I { get; set; } public Us U { get; set; } }
            public class Skipped { public int A { get; set; } [JsonIgnore] public Se S { get; set; } [JsonIgnore] public byte[]? B { get; set; } [JsonIgnore] public DateTime At { get; set; } internal Se I { get; set; } }
        }
        """;

    // What the script reads and sends is what System.Text.Json reads and writes, message for message, for types the
    // methods can't use but a DTO has. (Dates, long, decimal and dictionaries are read, not sent.)
    [Theory]
    [InlineData("G", true, "{}", "{\"id\":\"ABCDEF00-0000-0000-0000-00000000000A\",\"u\":\"http://A.com\",\"d\":\"ABCDEF00-0000-0000-0000-00000000000A\"}", "{\"id\":\"{ABCDEF00-0000-0000-0000-00000000000A}\"}", "{\"id\":\"ABCDEF000000000000000000000000AA\"}", "{\"id\":5}", "{\"id\":null}", "{\"n\":null,\"u\":null}", "{\"n\":\"x\"}", "{\"u\":5}")]
    [InlineData("L", false, "{}", "{\"l\":\"12\",\"u\":1,\"m\":\"1e3\"}", "{\"l\":\"+12\"}", "{\"l\":5000000000}", "{\"l\":1.5}", "{\"l\":true}", "{\"l\":\"1e2\"}", "{\"l\":1e30}", "{\"u\":-1}", "{\"u\":18446744073709551615}", "{\"m\":\"NaN\"}", "{\"m\":1e30}", "{\"m\":-1.5}", "{\"m\":\" 5\"}", "{\"m\":null}")]
    [InlineData("T", false, "{}", "{\"t\":\"2024-01-02\"}", "{\"t\":5}", "{\"o\":5}", "{\"d\":5}", "{\"h\":true}", "{\"s\":{}}", "{\"n\":5}", "{\"n\":null}", "{\"t\":null}")]
    [InlineData("X", false, "{}", "{\"d\":{\"a\":1},\"i\":{\"a\":1},\"r\":{\"a\":1}}", "{\"d\":[1]}", "{\"i\":5}", "{\"r\":\"a\"}")]
    [InlineData("E", true, "{}", "{\"e\":[\"a\",\"b\"]}", "{\"e\":\"abc\"}", "{\"e\":5}", "{\"e\":{}}", "{\"e\":[1]}")]
    [InlineData("P", false, "{\"a\":1}", "{\"a\":1,\"at\":\"2024-01-02\",\"big\":3}", "{\"id\":\"x\"}")]
    [InlineData("Sr", true, "{}", "{\"a\":5}")]
    [InlineData("Sq", true, "{}", "{\"a\":5}")]
    [InlineData("Lc", false, "{}", "{\"id\":5,\"n\":\"a\",\"p\":1.5}", "{\"id\":\"x\"}", "{\"p\":null,\"n\":null}")]
    [InlineData("Pc", false, "{\"id\":5,\"n\":2,\"u\":7}", "{\"u\":-1}")]
    [InlineData("Rc", false, "{\"id\":5,\"n\":2}", "{\"id\":1.5}")]
    [InlineData("Dc", false, "{}", "{\"pr\":2}", "{\"d\":[]}")]
    [InlineData("Gc", true, "{}", "{\"id\":\"ABCDEF00-0000-0000-0000-00000000000A\",\"n\":2}", "{\"id\":5}")]
    [InlineData("De", false, "{}", "{\"a\":1}", "{\"d\":1,\"c\":2}", "{\"a\":1,\"b\":1,\"c\":1,\"d\":1}")]
    [InlineData("Eb", true, "{\"e\":0,\"i\":-0,\"u\":3}", "{\"e\":-0}", "{\"u\":-0}", "{\"e\":256}", "{\"i\":-1}")]
    [InlineData("Skipped", true, "{\"a\":1,\"s\":\"zz\",\"b\":5,\"at\":5,\"i\":7}")]
    public void Json_of_types_the_methods_dont_use_is_system_text_jsons(string type, bool sends, params string[] texts)
    {
        if (type is "Sq" or "De" && Environment.Version.Major < 10) return; // .NET 10's wording of a missing required property
        var (js, output) = Run(JsonTypes + $$"""

            [ClientOnly]
            public static partial class Ops
            {
                public static async Task<string> Run(string url)
                {
                    try { var x = await Http.GetJson<J.{{type}}>(url); {{(sends ? "await Http.PostJson(\"out\", x);" : "")}} return "read"; }
                    catch (Exception e) { return e.Message; }
                }
            }
            """);
        using var image = new MemoryStream();
        Assert.True(output.Emit(image).Success);
        var clr = System.Reflection.Assembly.Load(image.ToArray()).GetType("J." + type, throwOnError: true)!;
        var web = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        js.Execute("responses.out = null;");
        foreach (var text in texts)
        {
            string expected;
            try
            {
                var value = System.Text.Json.JsonSerializer.Deserialize(text, clr, web);
                expected = sends ? "read " + System.Text.Json.JsonSerializer.Serialize(value, clr, web) : "read";
            }
            catch (System.Text.Json.JsonException e) { expected = e.Message.Split(" | ")[0].TrimEnd('.'); }
            js.Execute("requests.length = 0; responses.a = " + text + "; texts.a = " + System.Text.Json.JsonSerializer.Serialize(text));
            var read = Call(js, "BlazorAutoGen['Ops'].Run('a')").AsString();
            if (read == "read" && sends) read += " " + js.Evaluate("requests[1].init.body").AsString();
            Assert.Equal(text + " " + expected, text + " " + read.TrimEnd('.'));
        }
    }

    // JsonIgnoreCondition.WhenWriting (4) and WhenReading (5), .NET 10's: expected as .NET 10 reads and writes them.
    [Fact]
    public void Ignored_when_writing_or_reading()
    {
        var (js, _) = Run("""
            public class Ig
            {
                [System.Text.Json.Serialization.JsonIgnore(Condition = (System.Text.Json.Serialization.JsonIgnoreCondition)4)] public int W { get; set; } = 1;
                [System.Text.Json.Serialization.JsonIgnore(Condition = (System.Text.Json.Serialization.JsonIgnoreCondition)5)] public int R { get; set; } = 2;
                public int Z { get; set; } = 3;
            }
            public record Wr([property: System.Text.Json.Serialization.JsonIgnore(Condition = (System.Text.Json.Serialization.JsonIgnoreCondition)5)] int R = 5, int Z = 6);
            [ClientOnly]
            public static partial class Ops
            {
                public static async Task<string> Run()
                {
                    await Http.PostJson("out", new Ig());
                    var x = await Http.GetJson<Ig>("a");
                    var w = await Http.GetJson<Wr>("a"); // a constructor's parameter is read all the same
                    return x.W + "," + x.R + "," + x.Z + "," + w.R + "," + w.Z;
                }
            }
            """);
        js.Execute("responses.out = null; responses.a = { w: 10, r: 20, z: 30 };");
        Assert.Equal("10,2,30,20,30", Call(js, "BlazorAutoGen['Ops'].Run()").AsString());
        Assert.Equal("""{"r":2,"z":3}""", js.Evaluate("requests[0].init.body").AsString());
    }

    // What JSON can't carry here as .NET carries it fails the build: sending dates, long, decimal and dictionaries, a
    // byte[] and sets both ways, and an override under another JSON name than its base's.
    [Theory]
    [InlineData("DateTime V", false, false)]
    [InlineData("DateOnly? V", false, false)]
    [InlineData("TimeSpan V", false, false)]
    [InlineData("long V", false, false)]
    [InlineData("List<decimal> V", false, false)]
    [InlineData("Dictionary<string, string> V", false, false)]
    [InlineData("IReadOnlyDictionary<string, string> V", false, false)]
    [InlineData("System.Text.Json.JsonElement V", false, true)]
    [InlineData("byte[] V", false, false)]
    [InlineData("List<byte[]> V", false, false)]
    [InlineData("HashSet<int> V", false, false)]
    [InlineData("ISet<int> V", false, false)]
    [InlineData("Stack<int> V", false, false)]
    [InlineData("Items V", true, true)]
    [InlineData("Big V", false, false)]
    [InlineData("Named V", true, true)]
    [InlineData("List<byte> V", false, false)]
    [InlineData("Guid V", false, false)]
    [InlineData("Uri V", false, false)]
    [InlineData("List<int[]> V", false, false)]
    public void Json_the_browser_cant_carry_fails_the_build(string property, bool readFails, bool sendFails)
    {
        foreach (var (use, fails) in new[] { ("Http.GetJson<Dto>(\"u\")", readFails), ("Http.PostJson(\"u\", new Dto())", sendFails) })
        {
            var source = Usings + $$"""
                public class Items : List<int> { }
                public enum Big : long { A }
                public class NamedBase { public virtual int N { get; set; } }
                public class Named : NamedBase { [System.Text.Json.Serialization.JsonPropertyName("other")] public override int N { get; set; } }
                public class Dto { public {{property}} { get; set; } = default!; }
                [ClientOnly] public static partial class Ui { public static async Task R() { await {{use}}; } }
                """;
            Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out var output, out var diagnostics);
            Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error && !d.Id.StartsWith("BAG", StringComparison.Ordinal)));
            Assert.True(fails == diagnostics.Any(d => d.Id == "BAG032"), use + ": " + string.Join("; ", diagnostics.Select(d => d.GetMessage())));
        }
    }

    // Delegates and items .NET compares by value (anonymous types, classes defining Equals) are build errors where .NET
    // compares them; so are two properties of one JSON name and one named "__proto__", which a JavaScript object can't hold.
    [Theory]
    [InlineData("Func<int> a = () => 1, b = a; return a == b ? 1 : 0;", true)]
    [InlineData("Action a = () => { }; return a != Ui.Nothing ? 1 : 0;", true)]
    [InlineData("var l = new List<Action>(); Action a = () => { }; return l.Contains(a) ? 1 : 0;", true)]
    [InlineData("var l = new List<Eq> { new Eq() }; return l.Contains(new Eq()) ? 1 : 0;", false)]
    [InlineData("var l = new List<EqT>(); return l.IndexOf(new EqT());", true)]
    [InlineData("var l = new List<DerEq>(); return l.IndexOf(new DerEq());", false)]
    [InlineData("var a = new[] { new { X = 1 } }; return Array.IndexOf(a, new { X = 1 });", false)]
    [InlineData("var d = new Two { URL = 1, Url = 2 }; return d.URL;", true)]
    [InlineData("var d = new Named { A = 1 }; return d.A;", true)]
    [InlineData("var d = new Proto { P = 1 }; return d.P;", true)]
    [InlineData("var d = new DerTwo(); return d.Url;", true)]
    [InlineData("var d = new CaseClash(); return d.A1;", true)]
    [InlineData("var l = new List<Plain2> { new DerPlain2() }; return l.Contains(new Plain2()) ? 1 : 0;", true)]
    [InlineData("var s = 0; foreach (byte b in new[] { 300 }) s += b; return s;", true)]
    [InlineData("int?[] a = { 1 }; var s = 0; foreach (int x in a) s += x; return s;", true)]
    [InlineData("_ = Http.GetJson<Poly>(\"/u\"); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", new Conv()); return 0;", false)]
    [InlineData("_ = Http.GetJson<Inc>(\"/u\"); return 0;", true)]
    [InlineData("_ = Http.PostJson(\"/u\", new NumName()); return 0;", true)]
    [InlineData("_ = Http.GetJson<List<Strict>>(\"/u\"); return 0;", true)]
    [InlineData("_ = Http.GetJson<Cs>(\"/u\"); return 0;", false)]
    [InlineData("var a = new { X = 1, x = 2 }; return a.X;", true)]
    [InlineData("var a = new { URL = 1, Url = 2 }; return a.URL;", true)]
    [InlineData("var a = new { X = 1, Y = 2 }; return a.X;", false)]
    [InlineData("Shape s = new Tri(); return s.Sides switch { 1 => 1, _ => 0 };", false)]
    [InlineData("Shape s = new Tri(); var n = s.Sides; return n switch { 1 => 1, _ => 0 };", false)]
    [InlineData("Animal a = new Dog { X = 2 }; var b = a with { X = 1 }; return b.X;", false)]
    [InlineData("var h = (Half)1.1; return 0;", false)]
    [InlineData("Int128 x = 3; return (int)x;", false)]
    [InlineData("var c = new System.Numerics.Complex(1, 2); return 0;", true)]
    [InlineData("_ = Http.GetJson<List<Cs>>(\"/u\"); return 0;", false)]
    [InlineData("_ = Http.GetJson<G1>(\"/u\"); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", new F2()); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", new F3()); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", new List<Cs> { Cs.Blue }); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", Cs.Blue); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", new F1 { X = 1 }); return 0;", true)]
    [InlineData("_ = Http.PostJson(\"/u\", new List<Co> { Co.Blue }); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", new Plain()); return 0;", false)]
    [InlineData("object o = 1.5; _ = Http.PostJson(\"/u\", o); return 0;", false)]
    [InlineData("Ba b = new De(); _ = Http.PostJson(\"/u\", b); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", new H1()); return 0;", true)]
    [InlineData("_ = Http.GetJson<H1>(\"/u\"); return 0;", true)]
    [InlineData("_ = Http.GetJson<object>(\"/u\"); return 0;", true)]
    [InlineData("_ = Http.PostJson(\"/u\", new De()); _ = Http.GetJson<Ba>(\"/u\"); return 0;", false)]
    [InlineData("_ = Http.PostJson(\"/u\", new Ro()); _ = Http.GetJson<Ro>(\"/u\"); return 0;", false)]
    [InlineData("var s = 0; foreach (double d in new[] { 1 }) s += (int)d; foreach (object o in new[] { 1 }) s++; return s;", false)]
    [InlineData("Func<int>? a = null; return a == null ? 1 : 0;", false)]
    [InlineData("var l = new List<string> { \"a\" }; return l.Contains(\"a\") ? 1 : 0;", false)]
    [InlineData("var l = new List<int> { 1 }; return l.IndexOf(1);", false)]
    [InlineData("var l = new List<Plain> { new Plain() }; return l.Contains(new Plain()) ? 1 : 0;", false)]
    [InlineData("var d = new Over { V = 2 }; return d.V;", false)]
    public void Values_compared_by_value_and_clashing_json_names_fail_the_build(string body, bool fails)
    {
        var source = Usings + """
            public class Eq { public override bool Equals(object? o) => o is Eq; public override int GetHashCode() => 0; }
            public class DerEq : Eq { }
            public class EqT : IEquatable<EqT> { public bool Equals(EqT? o) => o is not null; }
            public class Plain { public int X { get; set; } }
            public class Two { public int URL { get; set; } public int Url { get; set; } }
            public class Named { [System.Text.Json.Serialization.JsonPropertyName("b")] public int A { get; set; } public int B { get; set; } }
            public class Proto { [System.Text.Json.Serialization.JsonPropertyName("__proto__")] public int P { get; set; } }
            public class BaseTwo { public int URL { get; set; } }
            public class DerTwo : BaseTwo { public int Url { get; set; } }
            public class BaseOver { public virtual int V { get; set; } }
            public class Over : BaseOver { public override int V { get; set; } }
            public class CaseClash { [System.Text.Json.Serialization.JsonPropertyName("a")] public int A1 { get; set; } [System.Text.Json.Serialization.JsonPropertyName("A")] public int A2 { get; set; } }
            public class Plain2 { public int X { get; set; } }
            public abstract class Shape { public abstract int Sides { get; } }
            public class Tri : Shape { public override int Sides { get { return 3; } } }
            public abstract record Animal { public abstract string Kind { get; } public int X { get; init; } }
            public record Dog : Animal { public override string Kind => "dog" + X; }
            public class Ba { public int X { get; set; } }
            public class De : Ba { public int Y { get; set; } }
            public interface IShape { int A { get; set; } }
            public class H1 { public IShape? S { get; set; } }
            public class Ro { public IReadOnlyList<int> L { get; set; } = new List<int>(); public IEnumerable<string>? E { get; set; } }
            [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))] public enum Cs { Red, Blue }
            public enum Co { Red, Blue }
            public class F1 { [System.Text.Json.Serialization.JsonInclude] public int F; public int X { get; set; } }
            public class F2 { [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))] public Co C { get; set; } }
            public class F3 { public Cs C { get; set; } }
            public class G1 { public List<Cs> L { get; set; } = new(); }
            public class DerPlain2 : Plain2 { public override bool Equals(object? o) => o is Plain2; public override int GetHashCode() => 0; }
            [System.Text.Json.Serialization.JsonDerivedType(typeof(DerPoly), "d")] public class Poly { public int X { get; set; } }
            public class DerPoly : Poly { }
            public class IntConv : System.Text.Json.Serialization.JsonConverter<int> { public override int Read(ref System.Text.Json.Utf8JsonReader r, Type t, System.Text.Json.JsonSerializerOptions o) => 0; public override void Write(System.Text.Json.Utf8JsonWriter w, int v, System.Text.Json.JsonSerializerOptions o) { } }
            public class Conv { [System.Text.Json.Serialization.JsonConverter(typeof(IntConv))] public int X { get; set; } }
            public class Inc { [System.Text.Json.Serialization.JsonInclude] public int X { get; private set; } }
            public class NumName { [System.Text.Json.Serialization.JsonPropertyName("1")] public int One { get; set; } }
            [System.Text.Json.Serialization.JsonNumberHandling(System.Text.Json.Serialization.JsonNumberHandling.Strict)] public class Strict { public int X { get; set; } }
            [ClientOnly] public static partial class Ui { public static void Nothing() { } public static int R() { BODY } }
            """.Replace("BODY", body);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out var output, out var diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error && !d.Id.StartsWith("BAG", StringComparison.Ordinal)));
        Assert.True(fails == diagnostics.Any(d => d.Id == "BAG032" && (d.GetMessage().Contains("by value") || d.GetMessage().Contains("delegates compare") || d.GetMessage().Contains("in JSON") || d.GetMessage().Contains("foreach variable") || d.GetMessage().Contains("browser's JSON") || d.GetMessage().Contains("carry its type") || d.GetMessage().Contains("as an interface") || d.GetMessage().Contains("adds properties") || d.GetMessage().Contains("another member's name") || d.GetMessage().Contains("reads it once per arm") || d.GetMessage().Contains("'with' on") || d.GetMessage().Contains("don't hold as .NET does"))), string.Join("; ", diagnostics.Select(d => d.GetMessage())));
    }

    // A string's items are its UTF-16 chars wherever it's a sequence of char, as .NET's are; AddRange takes any number
    // of items; a local named Set doesn't hide JavaScript's Set.
    [Fact]
    public void A_string_is_its_chars_and_add_range_takes_many_items()
    {
        var (js, output) = Run("""
            [ClientOnly]
            public static partial class Ops
            {
                public static string Run()
                {
                    var s = "a😀";
                    var l = new List<char>(s);
                    l.AddRange(s);
                    char[] a = [.. s];
                    IEnumerable<char> e = s;
                    var n = 0;
                    foreach (var c in e) n++;
                    var joined = string.Join(",", e);
                    var big = new List<int>();
                    big.AddRange(new int[300000]);
                    big.AddRange(big);
                    var Set = 2;
                    return l.Count + "," + a.Length + "," + n + "," + joined.Length + "," + big.Count + "," + Set;
                }
            }
            """);
        Assert.Equal("6,3,3,5,600000,2", Call(js, "BlazorAutoGen['Ops'].Run()").AsString());
        Assert.Contains("Set$=2", Script(output, "Ops"));
    }

    // An initializer of a type compiled elsewhere that its project couldn't translate fails the build where the type is
    // made or read; one of default is the type's default.
    [Theory]
    [InlineData("new T.LD().A", true)]
    [InlineData("(await Http.GetJson<T.LD>(\"c\")).A", true)]
    [InlineData("new T.LG<int>().A", false)]
    public void An_initializer_its_project_couldnt_translate_fails_the_build(string use, bool fails)
    {
        const string types = "namespace T { public class LD { public int A { get; set; } = System.Environment.ProcessorCount; } public class LG<TT> { public TT A { get; set; } = default!; } }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
        using var image = new MemoryStream();
        Assert.True(compiled.Emit(image).Success);
        var app = "[ClientOnly] public static partial class Ui { public static async Task<int> R() { await Task.Delay(1); return " + use + "; } }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + app, ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out _, out var diagnostics);
        Assert.True(fails == diagnostics.Any(d => d.Id == "BAG032" && d.GetMessage().Contains("LD.A'") && d.GetMessage().Contains("'System.Environment.ProcessorCount' has no JavaScript equivalent")), string.Join("; ", diagnostics.Select(d => d.GetMessage())));
        Assert.DoesNotContain(diagnostics, d => d.Id == "BAG032" && !d.GetMessage().Contains("ProcessorCount"));
    }

    // C#'s order: a call's receiver and arguments, then the call (which throws for a null receiver); an element write's
    // value, then the index check. Parsing ignores trailing NULs and takes group separators only among the integer
    // digits; a lone spread of null throws what C#'s lowering throws; initializers run first, the derived type's before
    // its base's; a virtual getter is read once; 'with' through a base keeps a derived record's getter.
    [Fact]
    public void Evaluation_order_parsing_spreads_and_initializers_are_as_in_dotnet()
    {
        var (js, _) = Run("""
            public class D1 { public int B { get; set; } public int A { get; set; } = Ops.Say("init A"); }
            public record D3(int B) { public int A { get; set; } = Ops.Say("init A"); }
            public class B0 { public int X { get; set; } = Ops.Say("base init"); }
            public class D0 : B0 { public int Y { get; set; } = Ops.Say("derived init"); }
            public abstract class Shape { public abstract int Sides { get; } }
            public class Tri : Shape { public override int Sides { get { Ops.Say("get"); return 3; } } }
            public abstract class Sh { public abstract int[] Arr { get; } public abstract Box Inner { get; } }
            public class Box { public int N { get; set; } }
            public class Tr : Sh { public override int[] Arr => Ops.MakeArr(); public override Box Inner => Ops.MakeBox(); }
            [ClientOnly]
            public static partial class Ops
            {
                public static int Say(string s) { Console.WriteLine(s); return 1; }
                public static int[] MakeArr() { Say("arr"); return new int[2]; }
                public static Box MakeBox() { Say("inner"); return new Box(); }
                private static string? N() => null;
                private static int[]? NA() => null;
                private static List<int>? NL() => null;
                private static void T(Action a) { try { a(); } catch (Exception e) { Console.WriteLine(e.Message); } }
                public static void Run()
                {
                    T(() => N()!.Contains(Say("x") == 1 ? "a" : "b"));
                    var arr = new int[2];
                    T(() => arr[5] = Say("i1"));
                    T(() => NA()![0] = Say("i2"));
                    T(() => new List<int>()[3] = Say("i3"));
                    T(() => NL()!.Add(Say("i4")));
                    T(() => Console.WriteLine(int.Parse("5\0") + "," + int.Parse("5 \0") + "," + double.Parse("5\0\0")));
                    T(() => double.Parse("1e1,0"));
                    T(() => { List<int> b = [.. NA()!]; });
                    T(() => { int[] b = [.. NL()!]; });
                    T(() => { IList<int> b = [.. NA()!]; });
                    T(() => { IEnumerable<int> b = [.. (IEnumerable<int>)NA()!]; });
                    T(() => new D1 { B = Say("value B") });
                    T(() => new D3(Say("arg B")) { A = Say("value A") });
                    T(() => new D0());
                    Shape s = new Tri();
                    var r = s.Sides > 2;
                    Console.WriteLine(r);
                    Sh h = new Tr();
                    h.Arr[0] = 5; h.Arr[1] += 2; h.Inner.N++; h.Inner.N += 2;
                    T(() => double.Parse("NaN\0"));
                    T(() => { List<double> b = [.. NA()!]; });
                }
            }
            """);
        Assert.Equal("x|Object reference not set to an instance of an object.|i1|Index was outside the bounds of the array.|i2|Object reference not set to an instance of an object.|i3|Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')|i4|Object reference not set to an instance of an object.|5,5,5|The input string '1e1,0' was not in a correct format.|Value cannot be null. (Parameter 'source')|Object reference not set to an instance of an object.|Object reference not set to an instance of an object.|Value cannot be null. (Parameter 'collection')|init A|value B|arg B|init A|value A|derived init|base init|get|True|arr|arr|inner|inner|The input string 'NaN\0' was not in a correct format.|Object reference not set to an instance of an object.",
            Call(js, "(BlazorAutoGen['Ops'].Run(), logged.join('|'))").AsString());
    }

    // Initializers another project recorded run as .NET runs them: before the values given, the derived type's first.
    [Fact]
    public void Initializers_recorded_elsewhere_run_first_derived_first()
    {
        const string types = """
            namespace T
            {
                [ClientOnly] public static partial class Lx { public static int Say(string s) { Console.WriteLine(s); return 1; } }
                public class LB { public int B { get; set; } public int A { get; set; } = Lx.Say("lib init A"); }
                public class LB0 { public int X { get; set; } = Lx.Say("lib base init"); }
                public class LD0 : LB0 { public int Y { get; set; } = Lx.Say("lib derived init"); }
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient, name: "Types"), out var compiled, out var libDiagnostics);
        Assert.DoesNotContain(libDiagnostics, d => d.Severity == DiagnosticSeverity.Error);
        using var image = new MemoryStream();
        Assert.True(compiled.Emit(image).Success);
        var app = Usings + """
            [ClientOnly] public static partial class Ui
            {
                private static int Say(string s) { Console.WriteLine(s); return 2; }
                public static void R() { _ = new T.LB { B = Say("value B") }; _ = new T.LD0(); }
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(app, ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        var engine = new Engine();
        engine.Execute(FakeBrowser);
        engine.Execute(Bundle(output));
        Assert.Equal("lib init A|value B|lib derived init|lib base init", Call(engine, "(BlazorAutoGen['Ui'].R(), logged.join('|'))").AsString());
    }

    // Items are converted to the type they're used as: a foreach variable's, a collection expression's element type.
    // AddRange moves a list's version only when it adds, and checks for null first.
    [Fact]
    public void Items_are_converted_as_dotnet_converts_them()
    {
        var (js, _) = Run("""
            public struct Pp { public int X { get; set; } }
            [ClientOnly]
            public static partial class Ops
            {
                public static string Run()
                {
                    var s = "";
                    foreach (int c in "ab") s += c + ",";
                    var i = 16777217;
                    foreach (float f in new[] { i }) s += (f - 16777216f) + ",";
                    char c2 = 'a';
                    int[] a = [c2];
                    List<int> l = [c2, .. new[] { c2 }, .. "b"];
                    float[] fa = [i];
                    List<float> fl = [.. new[] { i }];
                    s += (a[0] + 1) + "," + string.Join(",", l) + "," + Array.IndexOf(fa, 16777216f) + "," + fl.Contains(16777216f) + ",";
                    var n = new List<int> { 1, 2 };
                    var sum = 0;
                    foreach (var x in n) { n.AddRange(new int[0]); n.AddRange(new List<int>()); sum += x; }
                    try { foreach (var x in n) { n.AddRange(null!); } } catch (Exception e) { s += e.Message + ","; }
                    foreach (var x in n) sum += x;
                    var p = new List<Pp>();
                    Pp[]? none = null;
                    try { p.AddRange(none!); } catch (Exception e) { s += e.Message; }
                    return s + "," + sum;
                }
            }
            """);
        Assert.Equal("97,98,0,98,97,97,98,0,True,Value cannot be null. (Parameter 'collection'),Value cannot be null. (Parameter 'collection'),6",
            Call(js, "BlazorAutoGen['Ops'].Run()").AsString());
    }

    // l[i] ??= v changes a list only when it writes, so a foreach over it goes on when nothing is written.
    [Fact]
    public void A_coalescing_assignment_that_writes_nothing_leaves_a_list_unchanged()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ops
            {
                private static int Zero(List<int> calls) { calls.Add(1); return 0; }
                public static string Run()
                {
                    var l = new List<string?> { "a", null };
                    var calls = new List<int>();
                    var n = 0;
                    foreach (var x in l) { l[0] ??= "z"; l[Zero(calls)] ??= "y"; n++; }
                    var r = "";
                    try { foreach (var x in l) { l[n - 1] ??= "w"; n++; } } catch (Exception e) { r = e.Message; }
                    try { l[5] ??= "q"; } catch (Exception e) { r += "|" + e.Message; }
                    return n + "," + calls.Count + "," + string.Join(",", l) + "|" + r;
                }
            }
            """);
        Assert.Equal("3,2,a,w|Collection was modified; enumeration operation may not execute.|Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')",
            Call(js, "BlazorAutoGen['Ops'].Run()").AsString());
    }

    // A list's element is set after the value runs, as .NET's indexer does: one that shrank the list throws, and a
    // foreach over it sees the change; an array's writes and a value that awaits are as before.
    [Fact]
    public void A_list_write_whose_value_shrinks_the_list_throws_as_dotnet_does()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ops
            {
                private static string Shrink(List<string> l) { l.Clear(); return "x"; }
                private static int Grow(List<int> l) { l.Add(9); return 2; }
                private static int Two() => 2;
                private static async Task<int> Later() { await Task.Delay(1); return 3; }
                public static async Task<string> Run()
                {
                    var r = "";
                    var s = new List<string> { "a", "b" };
                    try { s[1] = Shrink(s); } catch (Exception e) { r += e.Message + "|"; }
                    s = new List<string> { "a", "b" };
                    try { s[1] += Shrink(s); } catch (Exception e) { r += e.Message + "|"; }
                    var n = new List<int> { 1, 2 };
                    try { foreach (var x in n) n[0] = Grow(n); } catch (Exception e) { r += e.Message + "|"; }
                    var a = new[] { 1 };
                    a[0] = Two();
                    n[1] = await Later();
                    n[0] += await Later();
                    return r + string.Join(",", n) + "," + a[0];
                }
            }
            """);
        Assert.Equal("Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')|"
                     + "Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')|"
                     + "Collection was modified; enumeration operation may not execute.|5,3,9,2", Call(js, "BlazorAutoGen['Ops'].Run()").AsString());
    }

    // A char given to a data type's long or decimal property is its UTF-16 code, as C# converts it, however it's given.
    [Fact]
    public void A_char_given_to_a_long_or_decimal_property_is_its_code()
    {
        var (js, _) = Run("""
            public class Wide { public long L { get; set; } public long? N { get; set; } public decimal M { get; set; } }
            public class Made(long id, decimal m) { public long Id { get; } = id; public decimal M { get; } = m; }
            [ClientOnly]
            public static partial class Ops
            {
                private static char Next() => 'd';
                public static Wide Initializer(char c) => new Wide { L = c, N = Next(), M = (c) };
                public static Wide Assigned(char c, char? none) { var w = new Wide { N = 1 }; w.L = c; w.N = none; w.M = none ?? c; return w; }
                public static Made Constructor(char c) => new Made(c, c);
                public static string Show(Wide w) => $"{{\"l\":{w.L},\"n\":{(w.N is null ? "null" : w.N.ToString())},\"m\":{w.M}}}";
                public static string Show2(Made m) => $"{{\"id\":{m.Id},\"m\":{m.M}}}";
            }
            """);
        string Json(string call) => Call(js, $"BlazorAutoGen['Ops'].{(call[0] == 'C' ? "Show2" : "Show")}(BlazorAutoGen['Ops'].{call})").AsString();
        Assert.Equal("""{"l":97,"n":100,"m":97}""", Json("Initializer('a')"));
        Assert.Equal("""{"l":97,"n":null,"m":97}""", Json("Assigned('a', null)"));
        Assert.Equal("""{"id":97,"m":97}""", Json("Constructor('a')"));
    }

    [Fact]
    public void Patterns_on_null_split_and_lambdas_keep_dotnet_semantics()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Sem
            {
                // A relational pattern is false for null, as C#'s lifted comparisons are (JavaScript has null < 5).
                public static string Patterns(int? x)
                {
                    var below = x is < 5;
                    var notAbove = x is not > 5;
                    var range = x is >= 0 and < 10;
                    var arm = x switch { < 0 => "neg", null => "null", _ => "other" };
                    return below + "," + notAbove + "," + range + "," + arm;
                }

                // An empty separator doesn't split a string into chars, as it does in JavaScript.
                public static string Split(string s, string separator) => string.Join("|", s.Split(separator));

                // x => x++ returns x, not x + 1: the lambda's value is the expression's.
                public static int Lambda(int n)
                {
                    System.Func<int, int> f = x => x++;
                    return f(n);
                }

                // 'of' is a name in C#; the minifier must not take "of / 2" for the start of a regular expression.
                public static string Of(double of) => of / 2 + "  /  ";
            }
            """);
        Assert.Equal("False,True,False,null", Call(js, "BlazorAutoGen['Sem'].Patterns(null)").AsString());
        Assert.Equal("True,True,True,other", Call(js, "BlazorAutoGen['Sem'].Patterns(3)").AsString());
        Assert.Equal("True,True,False,neg", Call(js, "BlazorAutoGen['Sem'].Patterns(-1)").AsString());
        Assert.Equal("abc", Call(js, "BlazorAutoGen['Sem'].Split('abc', '')").AsString());
        Assert.Equal("abc", Call(js, "BlazorAutoGen['Sem'].Split('abc', null)").AsString());
        Assert.Equal("a|c", Call(js, "BlazorAutoGen['Sem'].Split('abc', 'b')").AsString());
        Assert.Equal(3, Call(js, "BlazorAutoGen['Sem'].Lambda(3)").AsNumber());
        Assert.Equal("4  /  ", Call(js, "BlazorAutoGen['Sem'].Of(8)").AsString());
    }

    [Fact]
    public void A_nullable_element_or_event_parameter_still_gets_a_helper()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + """
            [ClientOnly]
            public static partial class Ui
            {
                public static void Mark(Element? self, Event? e, string text) { if (self is not null) self.TextContent = text; }
            }
            """, ProjectKind.BlazorWasm), out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        var generated = Generated(output);
        Assert.Contains("public static string Mark(string text)", generated);
        Assert.Contains("\"this\" + \",\" + \"event\"", generated);
    }

    [Fact]
    public void A_broken_template_doesnt_crash_the_generator()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + """
            public static class Broken
            {
                [JsTemplate("alert('unterminated)")] public static void Quote() => throw null!;
                [JsTemplate("({0} / 2 /")] public static void Slash(int x) => throw null!;
            }
            [ClientOnly]
            public static partial class Ui
            {
                public static void A() => Broken.Quote();
                public static void B() => Broken.Slash(1);
            }
            """, ProjectKind.BlazorWasm), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Id is "CS8784" or "CS8785");
        Assert.Contains("ClientScriptAttribute", Generated(output));
    }

    // ---- Diagnostics ----

    [Theory]
    [InlineData("BAG031", "[ClientOnly] public static class Ui { public static void M() { } }")]                 // not partial
    [InlineData("BAG031", "[ClientOnly] public partial class Ui { public static void M() { } }")]                // not static
    [InlineData("BAG031", "[ClientOnly] public static partial class Ui { public static void M() { } public static void M(Element e) { } }")] // both Js.M()
    [InlineData("BAG031", "public static class Outer { [ClientOnly] public static partial class Ui { public static void M() { } } }")]
    [InlineData("BAG032", "[ClientOnly] public static partial class Ui { private static void M(nint id) { } }")]
    [InlineData("BAG032", "[ClientOnly] public static partial class Ui { public static int M(int[] a) => System.Linq.Enumerable.Count(System.Linq.Enumerable.OfType<long>(a)); }")]
    [InlineData("BAG032", "[ClientOnly] public static partial class Ui { public static string M() => System.Environment.MachineName; }")]
    [InlineData("BAG032", "public enum E { A, B = 0 } [ClientOnly] public static partial class Ui { public static string M(E e) => $\"{e}\"; }")]
    [InlineData("BAG032", "[ClientOnly] public static partial class Ui { public static string M(double d) => $\"{d:C}\"; }")]
    [InlineData("BAG033", "public class Dto { } [ClientOnly] public static partial class Ui { public static void M(Dto d) { } }")]
    public void Reports_what_cant_run_in_the_browser(string id, string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        var matching = diagnostics.Where(d => d.Id == id).ToList();
        Assert.True(matching.Count > 0, string.Join("\n", diagnostics));
        Assert.All(matching, d => Assert.Equal("Source.cs", d.Location.GetLineSpan().Path));
        Assert.All(diagnostics, d => Assert.Equal(id, d.Id));
    }

    // Client-only code that reaches for the server or for ordinary .NET code fails the build, at the call, never at runtime.
    // The methods are private so the only diagnostics are about the call (a public one could also get BAG033).
    [Theory]
    [InlineData("isn't [Remote]: only the server", "public interface IProducts { [Remote] Task<int> CountAsync(); Task<int> OtherAsync(); } [ClientOnly] public static partial class Ui { private static Task<int> M(IProducts p) => p.OtherAsync(); }")]
    [InlineData("takes an IBrowserFile", "[Remote] public interface IProducts { Task CountAsync(Microsoft.AspNetCore.Components.Forms.IBrowserFile s); } [ClientOnly] public static partial class Ui { private static Task M(IProducts p) => p.CountAsync(null!); }")]
    [InlineData("no class of this app that the browser can make implements 'IClock.Now'", "public interface IClock { int Now(); } [ClientOnly] public static partial class Ui { private static int M(IClock c) => c.Now(); }")]
    [InlineData("runs on the server", "[Remote] public interface IProducts { Task<int> CountAsync(); } public class Products : IProducts { public Task<int> CountAsync() => Task.FromResult(1); } [ClientOnly] public static partial class Ui { private static Task<int> M(Products p) => p.CountAsync(); }")]
    [InlineData("isn't plain data", "[Remote] public interface IProducts { Task<int> CountAsync(); } public class Products : IProducts { public Task<int> CountAsync() => Task.FromResult(1); } [ClientOnly] public static partial class Ui { private static void M() { var p = new Products(); } }")]
    [InlineData("has no JavaScript equivalent", "public static class Helpers { public static string Format(int x) => System.IO.File.ReadAllText(\"a\"); } [ClientOnly] public static partial class Ui { private static string M() => Helpers.Format(1); }")]
    [InlineData("nothing in the browser sets", "[ClientOnly] public static partial class Ui { private static int M(P p) => p.Twice; } public class P { public static int N; public int Twice => N * 2; }")]
    [InlineData("nothing in the browser sets", "public static class Config { public static string Url { get; set; } = \"\"; } [ClientOnly] public static partial class Ui { private static string M() => Config.Url; }")]
    [InlineData("nothing in the browser sets", "public static class Config { public static string Url = \"\"; } [ClientOnly] public static partial class Ui { private static string M() => Config.Url; }")]
    [InlineData("nothing in the browser sets", "public class Db { public static Db Instance { get; set; } = new(); public List<string> Items { get; } = new(); } [ClientOnly] public static partial class Ui { private static int M() => Db.Instance.Items.Count; }")]
    [InlineData("has no JavaScript equivalent", "[ClientOnly] public static partial class Ui { private static Task<string> M(System.Net.Http.HttpClient h) => h.GetStringAsync(\"x\"); }")]
    [InlineData("has no JavaScript equivalent", "[ClientOnly] public static partial class Ui { private static ValueTask<object> M(Microsoft.JSInterop.IJSRuntime js) => js.InvokeAsync<object>(\"alert\", new object[0]); }")]
    [InlineData("has no JavaScript equivalent", "[ClientOnly] public static partial class Ui { private static void M() => System.IO.File.WriteAllText(\"a\", \"b\"); }")]
    public void Server_and_dotnet_code_fail_the_build_not_the_browser(string reason, string source)
    {
        // (An app, as a WebAssembly client is: a library's interface may be for others to implement.)
        var app = Compile(Usings + source, ProjectKind.BlazorWasm);
        Driver().RunGeneratorsAndUpdateCompilation(app.WithOptions(app.Options.WithOutputKind(OutputKind.ConsoleApplication)), out var output, out var diagnostics);
        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count > 0, "no build error");
        Assert.All(errors, d => Assert.Equal("BAG032", d.Id));
        Assert.Contains(errors, d => d.GetMessage().Contains(reason));
        Assert.All(errors, d => Assert.Equal("Source.cs", d.Location.GetLineSpan().Path));
        Assert.DoesNotContain("ClientScriptAttribute", Generated(output)); // nothing is served while it stands
    }

    // The Js helper has no parameter for a [Remote] interface (nothing to write in the attribute), and the call is the endpoint's.
    [Fact]
    public void A_remote_interface_is_a_parameter_the_helper_leaves_out()
    {
        var (js, output) = Run("""
            [Remote("api/products")] public interface IProducts { [Remote(Method = RemoteHttpMethod.Get)] Task<int> CountAsync(string? like, int[] ids); [Remote("save")] Task SaveAsync(Item item); }
            public record Item(string Name, decimal Price);
            public static class Server { public static int Saved; public static void Note() => Saved++; }
            [ClientOnly]
            public static partial class Ui
            {
                public static async Task Show(IProducts products, Element self, string like)
                {
                    self.TextContent = $"{await products.CountAsync(like, new[] { 1, 2 })}";
                    await products.SaveAsync(new Item("n", 1.50m));
                    Window.SetTimeout(Server.Note, 0);
                    Window.SetTimeout(() => Server.Note(), 0);
                }
                public static int Saved() => Server.Saved;
            }
            """);
        Assert.Contains("static string Show(string like)", Generated(output));
        js.Execute("add('b'); responses['api/products/CountAsync?like=a%20b&ids=1&ids=2'] = 7; responses['api/products/save'] = null;");
        Call(js, "BlazorAutoGen['Ui'].Show(1, elements.b, 'a b')");
        Assert.Equal("7", js.Evaluate("elements.b.textContent").AsString());
        Assert.Equal("GET 1 undefined|POST 1 {\"item\":{\"name\":\"n\",\"price\":1.50}}", js.Evaluate("requests.map(r => [r.init.method, r.init.headers['X-Blazor-AutoGen'], r.init.body].map(String).join(' ')).join('|')").AsString());
        Assert.Equal(2, Call(js, "BlazorAutoGen['Ui'].Saved()").AsNumber());
    }

    // Options that change after they're made, or that another project keeps, can't be known: a build error, not another JSON (nor a
    // crash of the generator, where an IDE references the other project's code).
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Json_options_that_may_change_fail_the_build(bool elsewhere, bool live)
    {
        const string O = "public static class O { public static readonly System.Text.Json.JsonSerializerOptions X = new(System.Text.Json.JsonSerializerDefaults.Web); static O() { X.WriteIndented = true; } } public class D { }\n";
        const string Code = "[ClientOnly] public static partial class Ui { public static string M(int a) => System.Text.Json.JsonSerializer.Serialize(a, O.X); }";
        var extra = new List<MetadataReference>();
        if (elsewhere)
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + O, ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
            using var image = new MemoryStream();
            Assert.True(compiled.Emit(image).Success);
            extra.Add(live ? compiled.ToMetadataReference() : MetadataReference.CreateFromImage(image.ToArray()));
        }
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + (elsewhere ? "" : O) + Code, ProjectKind.BlazorWasm, extra: [.. extra]), out _, out var diagnostics);
        Assert.Contains("nothing changes", Assert.Single(diagnostics, d => d.Severity == DiagnosticSeverity.Error).GetMessage());
    }

    [Fact]
    public void Plain_data_is_still_created_and_read()
    {
        var (js, _) = Run("""
            public class Item
            {
                public int Id { get; set; }
                public string Name { get; init; } = "";
                public List<string> Tags { get; } = new();          // get-only auto-property: data
                public override string ToString() => Name;        // an override isn't behaviour
            }
            public record Line(string Text, int Count) { public string Label() => Text; } // read, never created here
            [ClientOnly]
            public static partial class Data
            {
                public static string Make() { var i = new Item { Id = 2, Name = "a" }; i.Tags.Add("t"); return i.Name + i.Id + i.Tags.Count; }
                public static string Read(Line l) => l.Text + l.Count;
            }
            """);
        Assert.Equal("a21", Call(js, "BlazorAutoGen['Data'].Make()").AsString());
        Assert.Equal("x3", Call(js, "BlazorAutoGen['Data'].Read({ text: 'x', count: 3 })").AsString());
    }

    [Fact]
    public void Every_problem_in_a_method_is_reported_at_its_own_place()
    {
        var source = Usings + "[ClientOnly] public static partial class Ui { public static void M(string t) { var a = System.Environment.MachineName; object o = t; var b = o.GetHashCode(); } }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.BlazorWasm), out var output, out var diagnostics);
        Assert.Equal(2, diagnostics.Count(d => d.Id == "BAG032"));
        Assert.Contains(diagnostics, d => d.GetMessage().Contains("System.Environment.MachineName"));
        // No script while it has errors, but the helpers are there, so the markup using them still compiles.
        Assert.DoesNotContain("ClientScriptAttribute", Generated(output));
        Assert.Contains("public static string M(string t)", Generated(output));
    }

    [Fact]
    public void A_server_that_never_maps_the_script_is_told()
    {
        var source = Usings + "[ClientOnly] public static partial class Ui { public static void M() { } }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out _, out var diagnostics);
        Assert.Equal("BAG034", Assert.Single(diagnostics).Id);

        var mapped = source + " static class P { static void Map(Microsoft.AspNetCore.Routing.IEndpointRouteBuilder e) => Microsoft.AspNetCore.Builder.BlazorAutoGenServerExtensions.MapRemoteServices(e); }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(mapped, ProjectKind.Server), out _, out diagnostics);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void A_referenced_projects_scripts_are_served_by_the_server()
    {
        var client = Compile(Usings + "namespace Lib; [ClientOnly] public static partial class Menu { public static void Open(string id) => Dom.GetById(id)!.Hidden = false; }",
            ProjectKind.BlazorWasm, name: "Lib");
        Driver().RunGeneratorsAndUpdateCompilation(client, out var clientOutput, out _);
        var server = Compile("public static class Nothing { }", ProjectKind.Server, extra: [clientOutput.ToMetadataReference()]);
        Driver().RunGeneratorsAndUpdateCompilation(server, out var serverOutput, out _);
        var bundle = Bundle(serverOutput);
        Assert.Contains(Script(clientOutput, "Lib.Menu"), bundle);
        Assert.Contains("_blazor-autogen/client.js?v=", serverOutput.SyntaxTrees.Single(t => t.FilePath.EndsWith("Server.g.cs")).ToString());
    }

    [Fact]
    public void An_unrelated_edit_doesnt_regenerate_the_helpers()
    {
        var compilation = Compile(Usings + "[ClientOnly] public static partial class Ui { public static void M(string id) => Dom.GetById(id)!.Focus(); }", ProjectKind.BlazorWasm);
        var driver = Driver().RunGenerators(compilation);
        var edited = compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public class Other { }", (CSharpParseOptions)compilation.SyntaxTrees[0].Options, path: "Other.cs"));
        driver = driver.RunGenerators(edited);
        var steps = driver.GetRunResult().Results[0].TrackedSteps["ClientOnlyClasses"];
        Assert.All(steps.SelectMany(s => s.Outputs), o => Assert.True(o.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, o.Reason.ToString()));
    }

    // ---- The endpoint ----

    [Fact]
    public async Task MapRemoteServices_serves_the_script_with_a_cacheable_version()
    {
        await using var app = await TestApp.StartAsync();
        var http = app.GetTestClient();

        var response = await http.GetAsync("/" + BlazorAutoGenScripts.Src);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("immutable", response.Headers.CacheControl?.ToString());
        var script = await response.Content.ReadAsStringAsync();
        Assert.Contains("$B[\"TestClient.Ui\"]", script);
        Assert.Equal(BlazorAutoGenScripts.Script, script);

        // Without the version (or with an old one) it's revalidated, and the ETag answers 304.
        var unversioned = await http.GetAsync("/_blazor-autogen/client.js");
        Assert.Equal("no-cache", unversioned.Headers.CacheControl?.ToString());
        var request = new HttpRequestMessage(HttpMethod.Get, "/_blazor-autogen/client.js");
        request.Headers.TryAddWithoutValidation("If-None-Match", unversioned.Headers.ETag!.ToString());
        Assert.Equal(HttpStatusCode.NotModified, (await http.SendAsync(request)).StatusCode);
        // A weak ETag (from a compressing proxy) in a list matches too.
        var weak = new HttpRequestMessage(HttpMethod.Get, "/_blazor-autogen/client.js");
        weak.Headers.TryAddWithoutValidation("If-None-Match", "\"other\", W/" + unversioned.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.NotModified, (await http.SendAsync(weak)).StatusCode);

        // The script the server serves runs, and the generated helper calls it.
        var engine = new Engine();
        engine.Execute(FakeBrowser);
        engine.Execute(script);
        engine.Execute("add('menu')");
        engine.Execute(TestClient.Ui.Js.ToggleMenu("menu"));
        Assert.True(engine.Evaluate("elements.menu.classes.has('open')").AsBoolean());

        // Compressed once, Brotli first, gzip when Brotli is refused, and the same script either way.
        foreach (var (accept, expected) in new[] { ("gzip, br", "br"), ("gzip, br;q=0", "gzip"), ("identity", (string?)null) })
        {
            var compressed = new HttpRequestMessage(HttpMethod.Get, "/" + BlazorAutoGenScripts.Src);
            compressed.Headers.TryAddWithoutValidation("Accept-Encoding", accept);
            var answer = await http.SendAsync(compressed);
            Assert.Contains("Accept-Encoding", answer.Headers.Vary);
            Assert.Equal(expected, answer.Content.Headers.ContentEncoding.SingleOrDefault());
            // Each representation has its own strong ETag, and revalidating it answers 304.
            var tag = answer.Headers.ETag!.Tag;
            Assert.Equal("\"" + BlazorAutoGenScripts.Version + (expected is null ? "" : "-" + expected) + "\"", tag);
            var again = new HttpRequestMessage(HttpMethod.Get, "/" + BlazorAutoGenScripts.Src);
            again.Headers.TryAddWithoutValidation("Accept-Encoding", accept);
            again.Headers.TryAddWithoutValidation("If-None-Match", tag);
            Assert.Equal(HttpStatusCode.NotModified, (await http.SendAsync(again)).StatusCode);
            var raw = await answer.Content.ReadAsByteArrayAsync();
            Stream body = expected switch
            {
                "br" => new System.IO.Compression.BrotliStream(new MemoryStream(raw), System.IO.Compression.CompressionMode.Decompress),
                "gzip" => new System.IO.Compression.GZipStream(new MemoryStream(raw), System.IO.Compression.CompressionMode.Decompress),
                _ => new MemoryStream(raw),
            };
            Assert.Equal(BlazorAutoGenScripts.Script, new StreamReader(body).ReadToEnd());
            if (expected is not null) Assert.True(raw.Length < System.Text.Encoding.UTF8.GetByteCount(BlazorAutoGenScripts.Script), $"{expected}: {raw.Length} bytes");
        }
    }

    // ---- Errors at runtime ----

    private static Engine Served()
    {
        var engine = new Engine();
        engine.Execute(FakeBrowser);
        engine.Execute(BlazorAutoGenScripts.Script);
        return engine;
    }

    [Fact]
    public void An_error_in_a_method_an_attribute_runs_is_reported_not_thrown()
    {
        var js = Served();
        // Throws: there's no element "missing" (Dom.GetById(id)!).
        Call(js, TestClient.Ui.Js.ToggleMenu("missing"));
        Assert.StartsWith("[ClientOnly] TestClient.Ui.ToggleMenu failed", js.Evaluate("logged[0]").AsString());

        // A failed promise: reported, not an unhandled rejection.
        js.Execute("add('code'); navigator.clipboard.writeText = () => Promise.reject(new Error('denied'));");
        Call(js, TestClient.Ui.Js.CopyText("code"));
        Assert.StartsWith("[ClientOnly] TestClient.Ui.CopyText failed", js.Evaluate("logged[1]").AsString());

        // A method the loaded script doesn't have (an old cached script, say).
        Call(js, "BlazorAutoGen.$run('TestClient.Ui', 'Gone')");
        Assert.Contains("TestClient.Ui.Gone isn't in the loaded script", js.Evaluate("logged[2]").AsString());
    }

    // ---- An app updated while a tab is open ----

    // The two versions of a class, and the call their Js helper writes for Show (its arguments' order changed).
    private static (string Bundle, string Call) Version(string parameters, string text, string arguments)
    {
        var compilation = Compile(Usings + "[ClientOnly] public static partial class Ui { static int n; public static void Show(" + parameters + ") => Dom.GetById(id)!.TextContent = \"" + text + " \" + text + ++n; }", ProjectKind.Server);
        Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        var tag = System.Text.RegularExpressions.Regex.Match(Generated(output), @"\$v[0-9a-f]{8}").Value;
        Assert.NotEmpty(tag);
        return (Bundle(output), $"BlazorAutoGen.$run('Ui', 'Show', {arguments}, '{tag}')");
    }

    // A page whose script tag says page.src, and a server that answers with served[src]; Blazor raises enhancedload.
    private static Engine Page(string first, params (string Src, string Script)[] served)
    {
        var js = new Engine();
        js.Execute(FakeBrowser);
        js.SetValue("run", new Action<string>(script => js.Execute(script)));
        js.SetValue("answers", served.ToDictionary(x => x.Src, x => x.Script));
        js.Execute("""
            globalThis.requests = []; globalThis.nonces = []; globalThis.page = { src: 'js?v=1' }; globalThis.events = {};
            globalThis.Blazor = { addEventListener: (name, f) => { (events[name] ??= []).push(f); } };
            document.querySelector = () => page;
            document.createElement = () => ({ remove() { } });
            document.head = { append(n) { requests.push(n.src); nonces.push(n.nonce); Promise.resolve().then(() => {
              const script = answers[n.src];
              if (!script) return n.onerror();
              document.currentScript = n; run(script); document.currentScript = null; n.onload();
            }); } };
            document.currentScript = { src: 'js?v=1', nonce: 'abc' };
            add('out');
            """);
        js.Execute(first);
        js.Execute("document.currentScript = null;");
        return js;
    }

    private static string Out(Engine js, string call)
    {
        Call(js, call);
        return js.Evaluate("elements.out.textContent").AsString();
    }

    [Fact]
    public void After_an_update_an_open_tab_runs_the_version_each_call_was_made_for()
    {
        var old = Version("string text, string id", "old", "'a', 'out'");
        var now = Version("string id, string text", "new", "'out', 'a'");
        var js = Page(old.Bundle, ("js?v=2", now.Bundle));
        Assert.Equal("old a1", Out(js, old.Call));

        // An enhanced navigation within the version loads nothing.
        js.Execute("events.enhancedload.forEach(f => f());");
        Assert.Equal(0, js.Evaluate("requests.length").AsNumber());

        // One that brings the new version's page loads its script, once, with the page's nonce.
        js.Execute("BlazorAutoGen.onError = () => { }; page.src = 'js?v=2'; events.enhancedload.forEach(f => f()); events.enhancedload.forEach(f => f());");
        Assert.Equal("new a1", Out(js, now.Call));
        Assert.Equal("js?v=2", js.Evaluate("requests.join()").AsString());
        Assert.Equal(1, js.Evaluate("events.enhancedload.length").AsNumber()); // (the new script doesn't listen again)
        Assert.Equal("abc", js.Evaluate("nonces.join()").AsString());
        Assert.Equal("function", js.Evaluate("typeof BlazorAutoGen.onError").AsString());

        // WebAssembly components in the tab run the old app until the page is reloaded: their calls run the old class.
        Assert.Equal("old a2", Out(js, old.Call));
        Assert.Equal("new a2", Out(js, now.Call));
        // A call without a version (by hand, or from a library built with 1.3.1) runs the newest.
        Assert.Equal("new a3", Out(js, "BlazorAutoGen.$run('Ui', 'Show', 'out', 'a')"));
        Assert.Equal(1, js.Evaluate("requests.length").AsNumber());
        Assert.Equal(0, js.Evaluate("logged.length").AsNumber());
    }

    [Fact]
    public void A_call_the_loaded_script_is_too_old_for_asks_the_server_once()
    {
        var old = Version("string text, string id", "old", "'a', 'out'");
        var now = Version("string id, string text", "new", "'out', 'a'");
        // Two servers during a deploy: the new one made the page, the old one answered for its script.
        var js = Page(old.Bundle, ("js?v=1", now.Bundle));
        Assert.Equal("new a1", Out(js, now.Call));
        Assert.Equal("new a2", Out(js, now.Call));
        Assert.Equal(1, js.Evaluate("requests.length").AsNumber());

        // A server that can't be reached, or has no such version: the method runs from what is loaded, and it isn't asked at each click.
        var offline = Page(now.Bundle);
        Assert.Equal("new a1", Out(offline, "BlazorAutoGen.$run('Ui', 'Show', 'out', 'a', '$v00000000')"));
        Assert.Equal("new a2", Out(offline, "BlazorAutoGen.$run('Ui', 'Show', 'out', 'a', '$v00000000')"));
        Assert.Equal(1, offline.Evaluate("requests.length").AsNumber());
    }

    [Fact]
    public void The_app_can_handle_errors_itself_with_onError()
    {
        var js = Served();
        js.Execute("BlazorAutoGen.onError = (e, method) => { globalThis.caught = method + ': ' + e.constructor.name; };");
        Call(js, TestClient.Ui.Js.ToggleMenu("missing"));
        Assert.Equal("TestClient.Ui.ToggleMenu: TypeError", js.Evaluate("caught").AsString());
        Assert.Equal(0, js.Evaluate("logged.length").AsNumber());

        // A handler that throws doesn't hide the error: both go to the console.
        js.Execute("BlazorAutoGen.onError = () => { throw new Error('handler'); };");
        Call(js, TestClient.Ui.Js.ToggleMenu("missing"));
        Assert.Equal(2, js.Evaluate("logged.length").AsNumber());
    }

    [Fact]
    public void Without_the_script_on_the_page_a_click_says_what_to_add()
    {
        var js = new Engine();
        js.Execute(FakeBrowser);
        js.Execute(TestClient.Ui.Js.ToggleMenu("menu")); // no ReferenceError
        Assert.Contains("BlazorAutoGenScripts.Src", js.Evaluate("logged[0]").AsString());
    }

    [Fact]
    public void Local_functions_discards_enum_constants_and_null_strings()
    {
        var (js, _) = Run("""
            public enum Level { Low = 1, High = 5 }
            public struct Point { public int X { get; set; } }
            [ClientOnly]
            public static partial class Audit
            {
                public static int Local(int a)
                {
                    int Twice(int x) => x * 2;
                    static int Thrice(int x) => x * 3;
                    Func<int, int> f = Twice;
                    return Twice(a) + Thrice(a) + f(1);
                }
                public static int Discards()
                {
                    Func<int, int, int> f = (_, _) => 7;
                    return f(1, 2);
                }
                public static string EnumText() => $"{Level.High}|" + Level.Low;
                public static string Append(string? s)
                {
                    s += "x";
                    return s;
                }
                public static string Concat(string s) => s + null;
                public static async Task<string> ThrowAwaited(string? s)
                {
                    try { return s ?? throw new Exception(await Task.FromResult("none")); }
                    catch (Exception e) { return e.Message; }
                }
                public static int Points()
                {
                    var points = new Point[2];
                    points[0].X = 5;
                    return points[1].X;
                }
            }
            """);
        Assert.Equal(10 + 15 + 2, Call(js, "BlazorAutoGen['Audit'].Local(5)").AsNumber());
        Assert.Equal(7, Call(js, "BlazorAutoGen['Audit'].Discards()").AsNumber());
        Assert.Equal("High|Low", Call(js, "BlazorAutoGen['Audit'].EnumText()").AsString());
        Assert.Equal("x", Call(js, "BlazorAutoGen['Audit'].Append(null)").AsString());
        Assert.Equal("a", Call(js, "BlazorAutoGen['Audit'].Concat('a')").AsString());
        Assert.Equal(0, Call(js, "BlazorAutoGen['Audit'].Points()").AsNumber());
        Assert.Equal("none", Call(js, "BlazorAutoGen['Audit'].ThrowAwaited(null)").AsString());
        Assert.Equal("a", Call(js, "BlazorAutoGen['Audit'].ThrowAwaited('a')").AsString());
    }

    [Fact]
    public void Structs_are_copied_where_dotnet_copies_them()
    {
        var (js, _) = Run("""
            public struct Point { public int X { get; set; } public int Y { get; set; } }
            public struct Box { public Point Corner { get; set; } public List<int> Tags { get; set; } }
            public record struct Size(int W, int H);
            public class Shape { public Point At { get; set; } }
            [ClientOnly]
            public static partial class Structs
            {
                public static string Run()
                {
                    var a = new Point { X = 1 };
                    var b = a;                      // local
                    b.X = 2;
                    var points = new Point[] { a }; // array initializer
                    a.X = 3;
                    var c = points[0];              // element
                    c.X = 4;
                    points[0].X = 5;                // in place
                    var list = new List<Point> { a };
                    list.Add(a);                    // argument
                    a.X = 6;
                    var copy = new List<Point>(list);
                    copy.AddRange(list);
                    var array = list.ToArray();
                    Point[] spread = [.. copy];
                    list[0] = a;
                    a.X = 7;
                    Change(a);                      // parameter
                    var shape = new Shape { At = a };
                    a.X = 8;
                    var at = shape.At;              // property
                    at.X = 9;
                    var box = new Box { Corner = a, Tags = new List<int>() };
                    var box2 = box;                 // nested struct, shared list
                    var corner = box2.Corner;
                    corner.X = 10;
                    box2.Tags.Add(1);
                    var s1 = new Size(1, 2);
                    var s2 = s1 with { H = 3 };
                    Func<Point> get = () => a;
                    var got = get();
                    got.X = 11;
                    array[1].X = 12; spread[1].X = 12;
                    return $"{a.X}|{b.X}|{points[0].X}|{c.X}|{list[0].X}|{list[1].X}|{shape.At.X}|{at.X}|{box.Corner.X}|{box2.Corner.X}|{box.Tags.Count}|{s1.H}|{s2.H}";
                }
                private static void Change(Point p) => p.X = 100;
            }
            """);
        Assert.Equal("8|2|5|4|6|3|7|9|8|8|1|2|3", Call(js, "BlazorAutoGen['Structs'].Run()").AsString());
    }

    [Fact]
    public void Nullable_casts_floats_and_joins_write_values_as_dotnet_does()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Conv
            {
                public static string NullableCast(double? d) => ((int?)d).ToString() + "|";
                public static string Floats(int big, double d)
                {
                    float a = 1.1f;
                    float b = a * 3;
                    float c = big;
                    float e = (float)d;
                    var sum = 0f;
                    for (var i = 0; i < 10; i++) sum += 0.1f;
                    float g = 1e9f, h = 123456789f, third = 1f / 3, tiny = 1e-5f;
                    var n = 0f;
                    n++;
                    return $"{b}|{c}|{e}|{sum}|{g}|{h}|{third}|{tiny}|{-0f}|{n}|{(int)(a * 100)}|" + string.Join(",", new[] { a, b }) + "|" + b.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                public static string Joins(bool b, double d, int? n) =>
                    string.Join(",", new[] { b, !b }) + "|" + string.Join(",", new List<double> { d, 1.5 }) + "|" + string.Join(",", n, "x", 2.5, true);
            }
            """);
        Assert.Equal("|", Call(js, "BlazorAutoGen['Conv'].NullableCast(null)").AsString());
        Assert.Equal("3|", Call(js, "BlazorAutoGen['Conv'].NullableCast(3.9)").AsString());
        Assert.Equal("True,False|1E+20,1.5|,x,2.5,True", Call(js, "BlazorAutoGen['Conv'].Joins(true, 1e20, null)").AsString());
        Assert.Equal(Floats(16777217, 0.1), Call(js, "BlazorAutoGen['Conv'].Floats(16777217, 0.1)").AsString());
        Assert.Equal(Floats(3, 1e40), Call(js, "BlazorAutoGen['Conv'].Floats(3, 1e40)").AsString());
    }

    // The same code as Conv.Floats, run by .NET.
    private static string Floats(int big, double d)
    {
        float a = 1.1f;
        float b = a * 3;
        float c = big;
        float e = (float)d;
        var sum = 0f;
        for (var i = 0; i < 10; i++) sum += 0.1f;
        float g = 1e9f, h = 123456789f, third = 1f / 3, tiny = 1e-5f;
        var n = 0f;
        n++;
        return FormattableString.Invariant($"{b}|{c}|{e}|{sum}|{g}|{h}|{third}|{tiny}|{-0f}|{n}|{(int)(a * 100)}|")
               + string.Join(",", new[] { a, b }.Select(x => x.ToString(CultureInfo.InvariantCulture))) + "|" + b.ToString(CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("MachineName", "public record R(int X) { public override string ToString() => Environment.MachineName; } [ClientOnly] public static partial class Ui { private static string M(R a) => $\"{a}\"; }")]
    [InlineData("members of one value", "public enum E { A, B = 0 } [ClientOnly] public static partial class Ui { private static string M(E[] e) => string.Join(\",\", e); }")]
    public void Values_javascript_cant_show_as_dotnet_does_fail_the_build(string reason, string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains(reason));
    }

    // TestClient.Parity runs in .NET here and as JavaScript in the served bundle: the two must give the same text.
    [Theory]
    [InlineData("abc")]
    [InlineData("straße ﬁ ŉ")]
    [InlineData("ΟΔΟΣ İ ᾳ ᾀ ᾈ 𐐨")]
    [InlineData("﻿a\u0085")]
    [InlineData(" \t")]
    [InlineData("")]
    [InlineData("i ı I İ")]
    [InlineData("ǅ ǆ Ǆ ŉ ǰ ΐ")]
    [InlineData("ſ µ ÿ ẞ ꭰ Ꭰ ﬀ ǈ ᾼ ῼ ͅ")]
    [InlineData("Ⅻ ⓐ Ｚ ǲ ϐ ϑ ϕ ϰ ϱ ϵ ẛ ι")]
    public void Strings_behave_as_in_dotnet(string s) =>
        Same(() => TestClient.Parity.Strings(s), $"Strings({JsLiteral.String(s)})");

    [Theory]
    [InlineData(int.MinValue, double.NaN)]
    [InlineData(-5, -0.0)]
    [InlineData(2, 2.5)]
    [InlineData(-32768, 1)]
    public void Math_behaves_as_in_dotnet(int i, double d) =>
        Same(() => TestClient.Parity.Numbers(i, d), $"Numbers({i}, {JsLiteral.Number(d)})");

    [Theory]
    [InlineData(null, null, false, "undefined, undefined, false")] // undefined: what a missing data-* value or a stopped ?. gives
    [InlineData(null, null, false, "null, null, false")]
    [InlineData("xyz", 3, true, "'xyz', 3, true")]
    public void Nulls_and_lists_behave_as_in_dotnet(string? a, int? n, bool crate, string js) =>
        Same(() => TestClient.Parity.Nulls(a, n, crate), $"Nulls({js})");

    [Theory]
    [InlineData(null, null)]
    [InlineData("Broken.", "id")]
    [InlineData("", "")]
    public void Exception_messages_are_dotnets(string? message, string? param) =>
        Same(() => TestClient.Parity.Exceptions(message, param), $"Exceptions({JsLiteral.String(message)}, {JsLiteral.String(param)})", sinceNet10: true);

    [Theory]
    [InlineData("the options must be written in the call", "public class P { public int A { get; set; } } [ClientOnly] public static partial class Ui { private static string M(P p, System.Text.Json.JsonSerializerOptions o) => System.Text.Json.JsonSerializer.Serialize(p, o); }")]
    [InlineData("Serialize(value) and Deserialize<T>(text), with or without options, have", "[ClientOnly] public static partial class Ui { private static string M(int p) => System.Text.Json.JsonSerializer.Serialize(p, typeof(int)); }")]
    [InlineData("case NaN never matches", "[ClientOnly] public static partial class Ui { private static int M(double d) { switch (d) { case double.NaN: return 1; default: return 0; } } }")]
    [InlineData("uses its parameter 'o', which a converter doesn't get in the browser", "public class Cn : System.Text.Json.Serialization.JsonConverter<int> { public override int Read(ref System.Text.Json.Utf8JsonReader r, System.Type t, System.Text.Json.JsonSerializerOptions o) => o.MaxDepth; public override void Write(System.Text.Json.Utf8JsonWriter w, int v, System.Text.Json.JsonSerializerOptions o) => w.WriteNumberValue(v); } public class P { [System.Text.Json.Serialization.JsonConverter(typeof(Cn))] public int C { get; set; } } [ClientOnly] public static partial class Ui { private static P M(string s) => System.Text.Json.JsonSerializer.Deserialize<P>(s)!; }")]
    [InlineData("default message this translator doesn't know", "[ClientOnly] public static partial class Ui { private static void M() => throw new System.UriFormatException(); }")]
    public void Exceptions_dotnet_code_makes_fail_the_build(string reason, string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains(reason));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Statements_behave_as_in_dotnet(int k) => Same(() => TestClient.Parity.Statements(k), $"Statements({k})");

    [Theory]
    [InlineData(true, "[ClientOnly] public static partial class Ui { private static int Next(int[] n) => ++n[0]; private static int F(int a, int b) => a * 10 + b; private static int M(int[] n) => F(b: Next(n), a: Next(n)); }")]
    [InlineData(false, "[ClientOnly] public static partial class Ui { private static int F(int a, int b) => a * 10 + b; private static int M(int x) => F(b: x, a: 2); }")]
    [InlineData(false, "[ClientOnly] public static partial class Ui { private static int Next(int[] n) => ++n[0]; private static int F(int a, int b) => a * 10 + b; private static int M(int[] n) => F(a: Next(n), b: Next(n)); }")]
    public void Named_arguments_out_of_order_fail_the_build_when_order_shows(bool fails, string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Equal(fails, diagnostics.Any(d => d.Id == "BAG032" && d.GetMessage().Contains("named arguments aren't in parameter order")));
        if (!fails) Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void A_string_a_library_throws_has_a_message()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Lib
            {
                public static string Call()
                {
                    try { JsObject.Global("thrower").Invoke<int>(); return "no"; }
                    catch (Exception e) { return e.Message; }
                }
            }
            """);
        js.Execute("globalThis.thrower = () => { throw 'plain text'; };");
        Assert.Equal("plain text", Call(js, "BlazorAutoGen['Lib'].Call()").AsString());
    }
    [Theory]
    [InlineData("a5Z", 66)]
    [InlineData("z0A", 70000)]
    public void Chars_are_numbers_where_csharp_converts_them(string s, int big) =>
        Same(() => TestClient.Parity.Chars(s, big), $"Chars({JsLiteral.String(s)}, {big})");

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void Enums_wrap_as_their_underlying_type(int k) => Same(() => TestClient.Parity.Enums(k), $"Enums({k})");

    // As .NET 10 does (the tests' runtime): saturating to int and uint, through int (then wrapping) to smaller types.
    [Theory]
    [InlineData(1e10)]
    [InlineData(-1e10)]
    [InlineData(double.NaN)]
    [InlineData(300.7)]
    [InlineData(-5.5)]
    [InlineData(-66.0)]
    [InlineData(70000.5)]
    [InlineData(4294967296.0 + 65)]
    public void Casts_from_double_behave_as_in_dotnet(double d) =>
        Same(() => TestClient.Parity.Casts(d), $"Casts({JsLiteral.Number(d)})", sinceNet10: true);
    [Fact]
    public void Structs_are_copied_by_foreach_and_await() =>
        Same(() => TestClient.Parity.Structs(7).GetAwaiter().GetResult(), "Structs(7)");

    [Theory]
    [InlineData(null, null, false, "null, null, false")]
    [InlineData(null, null, false, "undefined, undefined, false")]
    [InlineData(3, 2.5, true, "3, 2.5, true")]
    public void Nullables_throw_and_pass_null_as_in_dotnet(int? n, double? d, bool crate, string js) =>
        Same(() => TestClient.Parity.Nullables(n, d, crate), $"Nullables({js})");

    [Fact]
    public void Value_properties_missing_from_json_read_as_their_default() =>
        Same(() => TestClient.Parity.Missing(System.Text.Json.JsonSerializer.Deserialize<TestClient.Crate>("""{"items":[1],"fs":[0.1],"opt":null,"opts":[null,0.1]}""", new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!),
            """MissingRead((responses.crate = { items: [1], fs: [0.1], opt: null, opts: [null, 0.1] }, "crate"))""");
    [Theory]
    [InlineData(1)]
    public void Initializers_run_in_the_order_written(int k) => Same(() => TestClient.Parity.InitOrder(k), $"InitOrder({k})");

    [Fact]
    public void Only_a_list_change_during_foreach_throws() => Same(TestClient.Parity.Lists, "Lists()");

    [Theory]
    [InlineData(0.1f)]
    public void Unmatched_switch_values_read_as_in_dotnet(float f) =>
        Same(() => TestClient.Parity.NoMatch(f), $"NoMatch({JsLiteral.Number(f)})");
    [Fact]
    public void Null_strings_read_as_empty() => Same(() => TestClient.Parity.NullStrings(1), "NullStrings(1)");

    [Fact]
    public void Errors_carry_dotnets_messages() =>
        Same(() => TestClient.Parity.Errors(null, 5).GetAwaiter().GetResult(), "Errors(null, 5)");

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(2)]
    public void NaN_and_math_edges_behave_as_in_dotnet(double d) =>
        Same(() => TestClient.Parity.NaNs(d), $"NaNs({JsLiteral.Number(d)})");

    [Theory]
    [InlineData("\uD800x")]
    [InlineData("a`b")]
    public void Text_edges_behave_as_in_dotnet(string s) =>
        Same(() => TestClient.Parity.TextEdges(s), $"TextEdges({JsLiteral.String(s)})");
    // The case tables the script carries are .NET's mappings. .NET cases through the system's ICU, whose Unicode version
    // differs between machines (Windows' icu.dll and a Linux libicu can be versions apart), so the tables can't equal every
    // machine's: no letter may map to a different letter here, and only a few letters cased by a newer Unicode (ƛ, U+019B,
    // to U+A7DC in Unicode 16; Windows' icu.dll and Ubuntu's libicu are about 100 letters apart) may be in one and not the other. CaseRuns(upper) prints this machine's runs, to paste into
    // ClientOnly.UpperRuns / LowerRuns.
    [Theory]
    [InlineData(true, "UpperRuns")]
    [InlineData(false, "LowerRuns")]
    public void The_case_tables_are_dotnets(bool upper, string field)
    {
        if (Environment.Version.Major < 10) return; // .NET 10's tables
        var runtime = typeof(Blazor.AutoGen.Generator.RemoteGenerator).Assembly.GetType("Blazor.AutoGen.Generator.ClientOnly", throwOnError: true)!;
        var embedded = Mappings((string)runtime.GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!);
        var here = Mappings(CaseRuns(upper));
        var conflicting = embedded.Keys.Where(here.ContainsKey).Where(c => embedded[c] != here[c]).Select(c => c.ToString("X4")).ToList();
        Assert.True(conflicting.Count == 0, "mapped differently: " + string.Join(" ", conflicting));
        var unshared = embedded.Keys.Except(here.Keys).Concat(here.Keys.Except(embedded.Keys)).Select(c => c.ToString("X4")).ToList();
        Assert.True(unshared.Count <= 200, $"{unshared.Count} letters cased on one side only, more than Unicode versions explain: {string.Join(" ", unshared)}");
    }

    // The script cases a code point as the browser does, one for one, corrected by UpperDiff / LowerDiff: in a browser's
    // engine (node's V8 and ICU, when node is on the PATH), that gives .NET's tables, every code point.
    [Theory]
    [InlineData(true, "UpperRuns", "UpperDiff")]
    [InlineData(false, "LowerRuns", "LowerDiff")]
    public void The_browsers_case_mapping_with_the_differences_is_dotnets(bool upper, string field, string diffField)
    {
        var runtime = typeof(Blazor.AutoGen.Generator.RemoteGenerator).Assembly.GetType("Blazor.AutoGen.Generator.ClientOnly", throwOnError: true)!;
        string Field(string name) => (string)runtime.GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var script = $$"""
            const parse = runs => { const m = new Map(); for (const run of runs.split(";")) { if (!run) continue; const [a, n, st, d] = run.split(" ");
              let c = parseInt(a, 36); const delta = parseInt(d, 36); for (let k = n ? parseInt(n, 36) : 1; k > 0; k--, c += st ? 2 : 1) m.set(c, c + delta); } return m; };
            const net = parse({{JsLiteral.String(Field(field))}}), diff = parse({{JsLiteral.String(Field(diffField))}});
            const one = c => { const t = String.fromCodePoint(c), r = {{(upper ? "t.toUpperCase()" : "t.toLowerCase()")}}, d = r.codePointAt(0); return r.length === (d > 0xffff ? 2 : 1) ? d : c; };
            const wrong = [];
            for (let c = 0; c <= 0x10ffff; c++) { if (c >= 0xd800 && c <= 0xdfff) continue; if ((diff.get(c) ?? one(c)) !== (net.get(c) ?? c)) wrong.push(c.toString(16)); }
            console.log(wrong.length + " " + wrong.slice(0, 40).join(" "));
            """;
        var file = Path.Combine(Path.GetTempPath(), "bag-case-" + Guid.NewGuid().ToString("N") + ".js");
        File.WriteAllText(file, script);
        try
        {
            System.Diagnostics.Process? node;
            try { node = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("node", "\"" + file + "\"") { RedirectStandardOutput = true, UseShellExecute = false }); }
            catch (System.ComponentModel.Win32Exception) { return; } // no node here
            var output = node!.StandardOutput.ReadToEnd().Trim();
            node.WaitForExit();
            Assert.True(output.StartsWith("0 ", StringComparison.Ordinal) || output == "0", "code points cased otherwise than .NET does: " + output);
        }
        finally { File.Delete(file); }
    }

    // Code point to delta, from runs written as CaseRuns writes them: "start count step delta;" in base 36.
    private static Dictionary<int, int> Mappings(string runs)
    {
        static int B36(string s) => s.StartsWith('-') ? -B36(s[1..]) : s.Aggregate(0, (v, c) => v * 36 + (char.IsDigit(c) ? c - '0' : c - 'a' + 10));
        var map = new Dictionary<int, int>();
        foreach (var run in runs.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = run.Split(' ');
            int start = B36(p[0]), count = p[1].Length == 0 ? 1 : B36(p[1]), step = p[2].Length == 0 ? 1 : B36(p[2]), delta = B36(p[3]);
            for (var k = 0; k < count; k++) map[start + k * step] = delta;
        }
        return map;
    }

    // The three case pairs Unicode 13 added, which .NET 10 in the browser maps (its ICU 68) though this machine's .NET may
    // not (Windows' ICU 64): the script maps them as the browser's .NET does.
    [Fact]
    public void Cases_as_dotnet_in_the_browser_does()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Cases
            {
                public static string Run(string s) => s.ToUpperInvariant() + "|" + s.ToLowerInvariant() + "|" + s.ToUpper();
            }
            """);
        Assert.Equal("\uA7C7\uA7C7\uA7C9\uA7F5|\uA7C8\uA7C8\uA7CA\uA7F6|\uA7C7\uA7C7\uA7C9\uA7F5",
            Call(js, $"BlazorAutoGen['Cases'].Run({JsLiteral.String("\uA7C7\uA7C8\uA7CA\uA7F6")})").AsString());
    }
    private static string CaseRuns(bool upper)
    {
        static string B36(long v)
        {
            const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
            if (v == 0) return "0";
            var s = "";
            for (; v > 0; v /= 36) s = digits[(int)(v % 36)] + s;
            return s;
        }
        var runs = new List<(int Start, int Count, int Step, int Delta)>();
        for (var cp = 0; cp <= 0x10FFFF; cp++)
        {
            if (cp is >= 0xD800 and <= 0xDFFF) continue;
            var s = char.ConvertFromUtf32(cp);
            var t = upper ? s.ToUpperInvariant() : s.ToLowerInvariant();
            if (t == s || t.Length != s.Length) continue;
            var delta = char.ConvertToUtf32(t, 0) - cp;
            if (runs.Count > 0)
            {
                var r = runs[^1];
                if (r.Delta == delta && cp == r.Start + r.Count * r.Step) { runs[^1] = (r.Start, r.Count + 1, r.Step, r.Delta); continue; }
                if (r.Count == 1 && r.Delta == delta && cp - r.Start == 2) { runs[^1] = (r.Start, 2, 2, r.Delta); continue; }
            }
            runs.Add((cp, 1, 1, delta));
        }
        return string.Concat(runs.Select(r => B36(r.Start) + " " + (r.Count == 1 ? "" : B36(r.Count)) + " " + (r.Step == 2 ? "2" : "") + " "
                                              + (r.Delta < 0 ? "-" : "") + B36(Math.Abs(r.Delta)) + ";"));
    }

    // sinceNet10: the translation does what .NET 10 does where .NET versions differ (casts from double, some default
    // exception messages); on an older runtime the test has nothing to compare with.
    private static void Same(Func<string> dotnet, string call, bool sinceNet10 = false)
    {
        if (sinceNet10 && Environment.Version.Major < 10) return;
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("en-US"); // the fake browser's language
        try
        {
            // Exception messages break lines with Environment.NewLine, which is "\n" in the browser's .NET.
            Assert.Equal(dotnet().Replace("\r\n", "\n"), Call(Served(), "BlazorAutoGen['TestClient.Parity']." + call).AsString());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData("from a start by the current culture", "[ClientOnly] public static partial class Ui { private static int M(string s) => s.LastIndexOf(\"a\", 2); }")]
    [InlineData("must be a constant", "[ClientOnly] public static partial class Ui { private static string M(string s, StringComparison c) => s.Replace(\"a\", \"b\", c); }")]
    public void Culture_sensitive_comparisons_fail_the_build(string reason, string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains(reason));
    }

    [Fact]
    public void Indexes_and_substrings_out_of_range_throw_as_in_dotnet()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ranges
            {
                private static string Try(Func<string> f)
                {
                    try { return f(); }
                    catch (Exception e) { return e.Message; }
                }
                private static int[] Make() => new[] { 1, 2 };
                private static string? Echo(string? s) => s;
                public static string Run(int i, string? none)
                {
                    var s = "abc";
                    var a = new[] { 1, 2 };
                    var l = new List<int> { 1, 2 };
                    var r = new List<string>
                    {
                        Try(() => s[i].ToString()), Try(() => a[i].ToString()), Try(() => l[i].ToString()),
                        Try(() => { a[i] = 0; return "set"; }), Try(() => { l[i] = 0; return "set"; }), Try(() => { Make()[i] = 0; return "set"; }),
                        Try(() => { l[1] += 5; a[1]++; Make()[0] = 9; return l[1] + "," + a[1] + "," + s[2] + "," + l.Count; }),
                        Try(() => s.Substring(4)), Try(() => s.Substring(-1)), Try(() => s.Substring(1, 3)), Try(() => s.Substring(1, -1)), Try(() => s.Substring(3) + "|" + s.Substring(1, 2)),
                        Try(() => { l.RemoveAt(i); return "removed"; }), Try(() => { l.Insert(i + 1, 0); return "inserted"; }), Try(() => { l.Insert(l.Count, 7); return "end"; }),
                        Try(() => new int[i - 10].Length.ToString()),
                        Try(() => none?.Substring(1) ?? "null"), Try(() => (none?.Substring(1).Length).ToString() + "|"), Try(() => Echo("xyz")?.Substring(1) ?? "null"),
                        Try(() => Echo(none)?.Substring(5) ?? "null"), Try(() => Echo("xyz")?.Substring(5) ?? "null"),
                        Try(() => (none?[0]).ToString() + "|" + s?[1]), Try(() => (Echo("q")?[3]).ToString()),
                    };
                    Action<string>? log = null;
                    log?.Invoke("never");
                    Func<int, int>? twice = x => x * 2;
                    r.Add(twice?.Invoke(4).ToString() ?? "");
                    return string.Join("\n", r);
                }
            }
            """);
        string[] expected =
        [
            "Index was outside the bounds of the array.", "Index was outside the bounds of the array.",
            "Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')",
            "Index was outside the bounds of the array.",
            "Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')",
            "Index was outside the bounds of the array.",
            "7,3,c,2",
            "startIndex cannot be larger than length of string. (Parameter 'startIndex')",
            "startIndex ('-1') must be a non-negative value. (Parameter 'startIndex')\nActual value was -1.",
            "Index and length must refer to a location within the string. (Parameter 'length')",
            "length ('-1') must be a non-negative value. (Parameter 'length')\nActual value was -1.",
            "|bc",
            "Index was out of range. Must be non-negative and less than the size of the collection. (Parameter 'index')",
            "Index must be within the bounds of the List. (Parameter 'index')",
            "end",
            "Arithmetic operation resulted in an overflow.",
            "null", "|", "yz", "null",
            "startIndex cannot be larger than length of string. (Parameter 'startIndex')",
            "|b", "Index was outside the bounds of the array.",
            "8",
        ];
        Assert.Equal(string.Join("\n", expected), Call(js, "BlazorAutoGen['Ranges'].Run(3, null)").AsString());
    }

    [Fact]
    public void Lists_read_from_json_have_a_version_and_arrays_dont()
    {
        var (js, _) = Run("""
            public class Order
            {
                public List<int> Lines { get; set; } = new();
                public int[] Codes { get; set; } = [];
                public List<Order> Parts { get; set; } = new();
            }
            [ClientOnly]
            public static partial class Orders
            {
                private static string Try(Func<string> f)
                {
                    try { return f(); }
                    catch (Exception e) { return e.Message; }
                }
                public static async Task<string> Run()
                {
                    var order = await Http.GetJson<Order>("order");
                    IList<int> lines = order.Lines, codes = order.Codes, nested = order.Parts[0].Lines;
                    return Try(() => { foreach (var x in order.Lines) lines[0] = 5; return "no throw"; }) + "|"
                         + Try(() => { var n = 0; foreach (var x in codes) { codes[0] = 9; n++; } return n.ToString(); }) + "|"
                         + Try(() => { foreach (var x in order.Parts[0].Lines) nested[0] = 5; return "no throw"; });
                }
            }
            """);
        js.Execute("responses['order'] = { lines: [1, 2], codes: [1, 2], parts: [{ lines: [3, 4], codes: [], parts: [] }] };");
        const string modified = "Collection was modified; enumeration operation may not execute.";
        Assert.Equal($"{modified}|2|{modified}", Call(js, "BlazorAutoGen['Orders'].Run()").AsString());
    }

    // JSON that lacks properties: each gets what System.Text.Json leaves it (its initializer, a record parameter's default)
    // and a required one throws. With the types in the same project, and compiled in another (an assembly, whose
    // initializers its own generator recorded as ClientDefault attributes): the results are .NET 10's.
    private const string Shop = """
        namespace Shop
        {
            public class Addr { public string Street { get; set; } = "main"; }
            public class C
            {
                public int Count { get; set; } = 10;
                public string Name { get; set; } = "n";
                public string? Nick { get; set; } = "x";
                public List<int> Items { get; set; } = new() { 1 };
                public Addr Home { get; set; } = new();
                public bool Flag { get; init; } = true;
                public int Explicit { get; set; }
                [System.Text.Json.Serialization.JsonIgnore] public int Hidden { get; set; } = 7;
            }
            public record R(int A, string B = "b", int C = 3) { public int D { get; init; } = 4; }
            public class Req { public required string Name { get; set; } public int Other { get; set; } }
            public enum Color { Red, Green }
            public class Sub { public int X { get; set; } }
            public class K
            {
                public int N { get; set; }
                public bool B { get; set; }
                public byte By { get; set; }
                public double D { get; set; }
                public string? S { get; set; }
                public char C { get; set; }
                public Color E { get; set; }
                public Sub? Sub { get; set; }
                public List<int>? L { get; set; }
            }
            public class Ctor { public Ctor(int count = 5) { Count = count; } public int Count { get; } = 1; public int Other { get; set; } = 2; }
            public class Two { public Two() { } public Two(int count) { Count = count; } public int Count { get; set; } = 3; }
            public class IgnBase { [System.Text.Json.Serialization.JsonIgnore] public List<int> Cache { get; set; } = new(); }
            public class Igns : IgnBase
            {
                [System.Text.Json.Serialization.JsonIgnore] public int Ign { get; set; } = 11;
                [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public int? Cond { get; set; }
            }
        }
        """;

    private const string ShopReader = """
        [ClientOnly]
        public static partial class Reader
        {
            public static async Task<string> Kinds()
            {
                var outs = new List<string>();
                for (var i = 0; i < 22; i++)
                {
                    try
                    {
                        var k = await Http.GetJson<Shop.K>("k" + i);
                        outs.Add(k.N + "," + k.B + "," + k.By + "," + k.D + "," + k.S + "," + (int)k.C + "," + (int)k.E + "," + (k.Sub == null ? "null" : k.Sub.X.ToString()) + "," + (k.L == null ? "null" : k.L.Count.ToString()));
                    }
                    catch (Exception e) { outs.Add(e.Message); }
                }
                var made = await Http.GetJson<Shop.Ctor>("ctor");
                var two = await Http.GetJson<Shop.Two>("two");
                var ignored = await Http.GetJson<Shop.Igns>("ign");
                return string.Join("\n", outs) + "\n" + made.Count + "|" + made.Other + "|" + two.Count + "|" + ignored.Ign + "|" + ignored.Cache.Count + "|" + ignored.Cond;
            }

            public static async Task<string> Read()
            {
                var c = await Http.GetJson<Shop.C>("c");
                var r = await Http.GetJson<Shop.R>("r");
                string req;
                try { req = (await Http.GetJson<Shop.Req>("req")).Name; }
                catch (Exception e) { req = e.Message; }
                string nulls = "";
                foreach (var url in new[] { "count-null", "item-null" })
                {
                    try { await Http.GetJson<Shop.C>(url); nulls += "no throw|"; }
                    catch (Exception e) { nulls += e.Message + "|"; }
                }
                return nulls + c.Count + "|" + c.Name + "|" + (c.Nick == null) + "|" + c.Items.Count + "|" + c.Home.Street + "|" + c.Flag + "|" + c.Explicit + "|" + c.Hidden
                    + "|" + r.A + "|" + r.B + "|" + r.C + "|" + r.D + "|" + req;
            }
        }
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Properties_missing_from_json_get_what_dotnet_gives_them(bool compiledElsewhere)
    {
        Engine js;
        if (!compiledElsewhere) js = Run(Shop + "\n" + ShopReader).Engine;
        else
        {
            // The types' project, with Blazor.AutoGen: compiled, so the reader sees only metadata (and the attributes).
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + Shop, ProjectKind.PlainClient, name: "Shop"), out var shop, out _);
            Assert.Contains(shop.SyntaxTrees, t => t.FilePath.EndsWith("ClientDefaults.g.cs"));
            using var image = new MemoryStream();
            var emitted = shop.Emit(image);
            Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
            var reference = MetadataReference.CreateFromImage(image.ToArray());
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + ShopReader, ProjectKind.Server, extra: [reference]), out var output, out var diagnostics);
            Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
            Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
            js = new Engine();
            js.Execute(FakeBrowser);
            js.Execute(Bundle(output));
        }
        js.Execute("responses['c'] = { nick: null }; responses['r'] = { a: 5 }; responses['req'] = { other: 1 }; responses['count-null'] = { count: null }; responses['item-null'] = { items: [1, null] };");
        Assert.Equal("The JSON value could not be converted to System.Int32. Path: $.count.|The JSON value could not be converted to System.Int32. Path: $.items[1].|10|n|True|1|main|True|0|7|5|b|3|4|JSON deserialization for type 'Shop.Req' was missing required properties including: 'name'.",
            Call(js, "BlazorAutoGen['Reader'].Read()").AsString());

        // Kinds of values, names in another case, constructors, [JsonIgnore]: what .NET 10 gives (its messages end at the path).
        string[] kinds =
        [
            """{ "n": "5" }""", """{ "n": " 5" }""", """{ "n": "+5" }""", """{ "n": 1.5 }""", """{ "n": 2147483648 }""", """{ "n": true }""",
            """{ "by": 256 }""", """{ "by": "255" }""", """{ "d": "1.5" }""", """{ "d": "NaN" }""", """{ "d": " 1" }""", """{ "b": "true" }""",
            """{ "s": 5 }""", """{ "c": "ab" }""", """{ "c": 65 }""", """{ "e": "Red" }""", """{ "e": 7 }""", """{ "e": "1" }""",
            """{ "sub": [] }""", """{ "l": {} }""", """{ "l": ["x"] }""", """{ "N": 3, "SUB": { "x": 4 } }""",
        ];
        for (var i = 0; i < kinds.Length; i++) js.Execute($"responses['k{i}'] = {kinds[i]};");
        js.Execute("""responses['ctor'] = {}; responses['two'] = {}; responses['ign'] = { ign: 99, cache: [1, 2], cond: 5 };""");
        static string Bad(string type, string path) => $"The JSON value could not be converted to {type}. Path: {path}.";
        string[] expected =
        [
            "5,False,0,0,,0,0,null,null", Bad("System.Int32", "$.n"), "5,False,0,0,,0,0,null,null", Bad("System.Int32", "$.n"), Bad("System.Int32", "$.n"),
            Bad("System.Int32", "$.n"), Bad("System.Byte", "$.by"), "0,False,255,0,,0,0,null,null", "0,False,0,1.5,,0,0,null,null",
            "0,False,0,NaN,,0,0,null,null", Bad("System.Double", "$.d"), Bad("System.Boolean", "$.b"), Bad("System.String", "$.s"),
            Bad("System.Char", "$.c"), Bad("System.Char", "$.c"), Bad("Shop.Color", "$.e"), "0,False,0,0,,0,7,null,null", Bad("Shop.Color", "$.e"),
            Bad("Shop.Sub", "$.sub"), Bad("System.Collections.Generic.List`1[System.Int32]", "$.l"), Bad("System.Int32", "$.l[0]"),
            "3,False,0,0,,0,0,4,null", "5|2|3|11|0|5",
        ];
        Assert.Equal(string.Join("\n", expected), Call(js, "BlazorAutoGen['Reader'].Kinds()").AsString());
    }

    // Data types whose constructors run code, and structs, which .NET zero-fills unless a constructor of their own runs.
    private const string Made = """
        namespace Made
        {
            public class O1 { public O1() { Items = new List<int>(); Name = "def"; } public List<int> Items { get; set; } public string Name { get; set; } }
            public class Xf { public Xf(int a = 4) { X = a * 2; } public int X { get; } public int A { get; set; } = 9; }
            public class Chain { public Chain(int a) : this(a, 50) { } private Chain(int a, int b) { A = a; B = b; } public int A { get; } public int B { get; } }
            public class Base0 { public Base0(int v) { V = v + 1; } public int V { get; set; } = 100; }
            public class Der : Base0 { public Der() : base(5) { W = V * 2; } public int W { get; set; } = 7; }
            public class Items0 { public Items0(List<int>? items = null) { Items = items ?? new List<int>(); } public List<int> Items { get; } }
            public struct Pt { public Pt() { } public int X { get; set; } = 2; }
            public struct PtNo { public PtNo(int y) { X = y; } public int X { get; set; } = 2; }
            public class Holder { public Pt A { get; set; } public PtNo B { get; set; } }
            public class Order0 { public Order0() { Log += "ctor;"; } public string Log { get; set; } = "init;"; }
            public record Rec(int X) { public int Y { get; init; } = X * 10; }
            public record BaseRec(int A);
            public record Sub(int B) : BaseRec(B + 1);
            public class T1 { public T1() : this(3) { Log += "T"; } public T1(int x) { Log += "x" + x; } public string Log { get; set; } = "i"; }
            public struct S2 { public S2(int x) : this() { X = x; } public int X { get; set; } public int Y { get; set; } = 4; }
            public struct S1 { public S1() { Y = 9; } public S1(int x) : this() { X = x; } public int X { get; set; } public int Y { get; set; } }
            public record Rn(int A) { public Rn(string s) : this(s.Length) { Note = "s"; } public string Note { get; set; } = "n"; }
            public class B0 { public B0() { Seen = V; } public virtual int V { get; set; } = 1; public int Seen { get; set; } }
            public class D0 : B0 { public override int V { get; set; } = 2; }
            public class Page<TT> { public List<TT> Items { get; set; } = new(); public int Size { get; set; } = 10; }
            public class G1<TT> { public G1(TT v) { Val = v; Count = 1; } public TT Val { get; set; } public int Count { get; set; } }
            public class VA { public VA() { SeenA = V; } public virtual int V { get; set; } = 1; public int SeenA { get; set; } }
            public class VB2 : VA { public VB2() { SeenB = V; } public override int V { get; set; } = 2; public int SeenB { get; set; } }
            public class VC : VB2 { public int Z { get; set; } = 5; }
            public abstract class LP { protected LP() { Mk = "lp"; } public string Mk { get; set; } = ""; }
            public class LPub : LP { }
            public record struct Rs(int A) { public Rs() : this(5) { B = 1; } public int B { get; set; } = 2; }
            public class Gd<TT> { public TT? First { get; set; } = default; public TT K { get; set; } = default!; }
            public abstract class Ab2 { public abstract string Kind { get; } public int N { get; set; } }
            public class Dog : Ab2 { public override string Kind => "dog"; }
            public class LPriv { private int Secret { get; set; } = 3; public int N { get; set; } = 1; }
            public class APriv : LPriv { public int Secret { get; set; } = 7; }
            public class LBk { public virtual string Kind => "base"; public int N { get; set; } = 1; }
            public abstract class Shape { public abstract double Area { get; } public string Name { get; set; } = "s"; }
            public class Sq : Shape { public double Side { get; set; } = 2; public override double Area => Side * Side; }
            public abstract class Ab { protected Ab() { Seen = V + W; } public abstract int V { get; } public int W { get; set; } = 6; public int Seen { get; set; } }
            public class SAb : Ab { public override int V => 5; }
            public class Base2 { public virtual string Kind => "base"; public int N { get; set; } }
            public class KS { public virtual string Kind => "ks"; }
            public class KS2 : KS { public override string Kind => base.Kind + "2"; }
            public class Auto { public Auto() { Seen = V; } public virtual int V { get; set; } = 3; public int Seen { get; set; } }
        }
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Constructors_run_as_in_dotnet(bool compiledElsewhere)
    {
        const string maker = """
            public class SP : Made.LP { public SP() { Mk += "+sp"; } }
            public class AK : Made.LBk { public override string Kind => "ak"; }
            public class Der2 : Made.Base2 { public override string Kind => "der"; }
            public class AAuto : Made.Auto { public override int V => 9; }
            [ClientOnly]
            public static partial class Maker
            {
                public static string Run()
                {
                    var o = new Made.O1(); var x = new Made.Xf(); var x2 = new Made.Xf(3) { A = 1 }; var c = new Made.Chain(1); var d = new Made.Der(); var it = new Made.Items0();
                    var pt = new Made.Pt(); var dpt = default(Made.Pt); var arr = new Made.Pt[1]; var pn = new Made.PtNo(); var pn2 = new Made.PtNo(7); var h = new Made.Holder(); var ord = new Made.Order0();
                    var rec = new Made.Rec(3); var sub = new Made.Sub(4);
                    return o.Items.Count + o.Name + "|" + x.X + "," + x.A + "|" + x2.X + "," + x2.A + "|" + c.A + "," + c.B + "|" + d.V + "," + d.W + "|" + it.Items.Count + "|"
                        + pt.X + dpt.X + arr[0].X + pn.X + pn2.X + h.A.X + h.B.X + "|" + ord.Log + "|" + rec.X + "," + rec.Y + "|" + sub.A + "," + sub.B;
                }

                public static string Chained()
                {
                    var t1 = new Made.T1(); var s2 = new Made.S2(5); var s1 = new Made.S1(5); var rn = new Made.Rn("abc"); var rw = rn with { A = 1 };
                    var d0 = new Made.D0(); var page = new Made.Page<int>(); var g1 = new Made.G1<string>("s");
                    return t1.Log + "|" + s2.X + "," + s2.Y + "|" + s1.X + "," + s1.Y + "|" + rn.A + rn.Note + rw.A + rw.Note + "|" + d0.Seen + "," + d0.V + "|" + page.Items.Count + "," + page.Size + "|" + g1.Val + g1.Count;
                }

                public static string Overrides()
                {
                    var b = new Made.VB2(); var c = new Made.VC(); var lp = new Made.LPub(); var sp = new SP(); var rs = new Made.Rs(); var rs1 = new Made.Rs(1); var rd = default(Made.Rs); var g = new Made.Gd<int>();
                    return b.SeenA + "," + b.SeenB + "," + b.V + "|" + c.SeenA + "," + c.V + "," + c.Z + "|" + lp.Mk + "|" + sp.Mk + "|" + rs.A + "," + rs.B + "|" + rs1.A + "," + rs1.B + "|" + rd.A + "," + rd.B + "|" + g.First + "," + g.K;
                }

                // Not hiding nor overriding an auto-property: code over an abstract or computed property (another
                // project's too), and a base's private property of the same name its code doesn't use.
                public static async Task<string> Valid()
                {
                    var d = await Http.GetJson<Made.Dog>("n1"); var a = await Http.GetJson<Made.APriv>("s9"); var a2 = new Made.APriv(); var k = await Http.GetJson<AK>("obj");
                    return d.N + "|" + a.N + "," + a.Secret + "|" + a2.Secret + "|" + k.N;
                }

                // A virtual or abstract property read through the base type calls the override, the base's constructor too.
                public static async Task<string> Virtuals()
                {
                    Made.Shape s = new Made.Sq(); var l = await Http.GetJson<List<Made.Sq>>("sq"); var t = 0.0; foreach (Made.Shape x in l) t += x.Area;
                    Made.Base2 b = new Made.Base2(); Made.Base2 d = new Der2();
                    return s.Name + ":" + s.Area + "|" + t + "|" + new Made.SAb().Seen + "|" + b.Kind + "," + d.Kind;
                }

                // base.Kind: the base's getter. Code over an auto-property: what's set goes to the base's field, which
                // no read sees.
                public static async Task<string> Bases()
                {
                    Made.KS k = new Made.KS2(); Made.Auto a = new AAuto(); var j = await Http.GetJson<AAuto>("v4");
                    return k.Kind + "|" + a.V + "," + a.Seen + "|" + j.V + "," + j.Seen;
                }

                public static async Task<string> ReadOverrides()
                {
                    var j1 = await Http.GetJson<Made.VB2>("obj"); var j2 = await Http.GetJson<Made.VB2>("v9"); var j3 = await Http.GetJson<Made.LPub>("obj"); var j4 = await Http.GetJson<Made.Gd<int>>("obj");
                    return j1.SeenA + "," + j1.SeenB + "," + j1.V + "|" + j2.SeenA + "," + j2.SeenB + "," + j2.V + "|" + j3.Mk + "|" + j4.First + "," + j4.K;
                }

                public static async Task<string> Read()
                {
                    var t1 = await Http.GetJson<Made.T1>("obj");
                    var d0 = await Http.GetJson<Made.D0>("obj");
                    var page = await Http.GetJson<Made.Page<int>>("obj");
                    var full = await Http.GetJson<Made.Page<int>>("page");
                    return t1.Log + "|" + d0.Seen + "," + d0.V + "|" + page.Items.Count + "," + page.Size + "|" + full.Items.Count + "," + full.Size;
                }
            }
            """;
        var js = compiledElsewhere ? Elsewhere(Made, maker) : Run(Made + "\n" + maker).Engine;
        // What .NET 10 prints.
        Assert.Equal("0def|8,9|6,1|1,50|6,12|0|2000700|init;ctor;|3,30|5,4", Call(js, "BlazorAutoGen['Maker'].Run()").AsString());
        // ': this(...)' then the body; a struct's ': this()' with and without its own; an override's initializer, not
        // its base's; a generic type (from another project, by its open name).
        Assert.Equal("ix3T|5,4|5,9|3s1s|2,2|0,10|s1", Call(js, "BlazorAutoGen['Maker'].Chained()").AsString());
        js.Execute("responses.obj = {}; responses.page = { items: [1] };");
        Assert.Equal("ix3T|2,2|0,10|1,10", Call(js, "BlazorAutoGen['Maker'].Read()").AsString());
        // Overrides at several levels (another project's too, whose scripts skip only what is overridden below them),
        // a protected constructor of an abstract base, a record struct, '= default' for a T.
        Assert.Equal("2,2,2|2,2,5|lp|lp+sp|5,1|1,2|0,0|0,0", Call(js, "BlazorAutoGen['Maker'].Overrides()").AsString());
        js.Execute("responses.v9 = { v: 9 };");
        Assert.Equal("2,2,2|2,2,9|lp|0,0", Call(js, "BlazorAutoGen['Maker'].ReadOverrides()").AsString());
        js.Execute("responses.n1 = { n: 1 }; responses.s9 = { secret: 9 };");
        Assert.Equal("1|1,9|7|1", Call(js, "BlazorAutoGen['Maker'].Valid()").AsString());
        js.Execute("responses.sq = [{ side: 3 }];");
        Assert.Equal("s:4|9|11|base,der", Call(js, "BlazorAutoGen['Maker'].Virtuals()").AsString());
        js.Execute("responses.v4 = { v: 4 };");
        Assert.Equal("ks2|9,9|9,9", Call(js, "BlazorAutoGen['Maker'].Bases()").AsString());
    }

    // The types compiled in a project of their own, with Blazor.AutoGen (which records what the reader can't see in
    // metadata), and the [ClientOnly] code in another that references it.
    // live: the other project as an IDE and dotnet watch pass it, a compilation with its source, not a DLL. Every use
    // runs that way too, at least up to a script that loads.
    internal static Engine Elsewhere(string types, string code, bool live = false)
    {
        if (!live) Elsewhere(types, code, live: true);
        var js = new Engine();
        js.Execute(FakeBrowser);
        js.Execute(ElsewhereBundle(types, code, live));
        return js;
    }

    // The script of code whose types another project has: compiled, or (live) as an IDE references it.
    internal static string ElsewhereBundle(string types, string code, bool live)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types, ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + code, ProjectKind.Server, extra: [live ? compiled.ToMetadataReference() : MetadataReference.CreateFromImage(image.ToArray())]), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error || d.Id == "CS8785"); // CS8785: the generator threw
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        return Bundle(output);
    }

    [Theory]
    [InlineData("public class D { public D() { X = System.Environment.ProcessorCount; } public int X { get; set; } }", "has no JavaScript equivalent")]
    [InlineData("public class D { public D() { Next = new D(); } public D? Next { get; set; } }", "endlessly")]
    [InlineData("public class D { public D(int d = 2) { if (d > 0) Next = new D(d - 1); } public D? Next { get; set; } }", "make them in a method instead")]
    [InlineData("public class A0 { public int V { get; set; } = 1; } public class D : A0 { public new int V { get; set; } = 7; }", "hides 'A0.V'")]
    public void Constructors_that_cant_run_in_the_browser_fail_the_build(string type, string reason)
    {
        var source = type + "\n[ClientOnly] public static partial class Ui { public static int M() => new D() == null ? 0 : 1; public static async Task<int> R() => (await Http.GetJson<D>(\"d\")) == null ? 0 : 1; }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains(reason));
    }

    [Fact]
    public void A_compiled_constructor_that_cant_be_translated_fails_the_build_where_its_used()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "namespace T { public class D { public D() { X = System.Environment.ProcessorCount; } public int X { get; set; } } }", ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
        using var image = new MemoryStream();
        Assert.True(compiled.Emit(image).Success);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "[ClientOnly] public static partial class Ui { public static async Task<int> R() => (await Http.GetJson<T.D>(\"d\")).X; }",
            ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains("'D.D()': 'System.Environment.ProcessorCount' has no JavaScript equivalent"));
    }

    // What System.Text.Json 10 makes of these, its messages ending at the path.
    private const string Read = """
        namespace J
        {
            public class K { public int NI { get; set; } [System.Text.Json.Serialization.JsonPropertyName("a b")] public int AB { get; set; } [System.Text.Json.Serialization.JsonPropertyName("q'x")] public int Q { get; set; } }
            public class Proto { public string? Constructor { get; set; } public int ValueOf { get; set; } public bool HasOwnProperty { get; set; } [System.Text.Json.Serialization.JsonPropertyName("toString")] public string? ToString_ { get; set; } }
            public class U { [System.Text.Json.Serialization.JsonPropertyName("u")] public uint U_ { get; set; } public byte B { get; set; } public int I { get; set; } public double D { get; set; } public float F { get; set; } public char C { get; set; } public string? S { get; set; } }
            public class NoProp { public NoProp(int x) { Y = x; } public int Y { get; set; } }
            public class CtorVal { public CtorVal(int count) { Count = count; } public int Count { get; } }
            public struct Pt { public int X { get; set; } }
            public class HasPt { public Pt? P { get; set; } public Pt Q { get; set; } }
            public class GetOnly { public int X { get; } = 1; public int Y { get; set; } }
            public struct PtI { public PtI() { } public int X { get; set; } = 2; }
            public struct PtNo { public PtNo(int y) { X = y; } public int X { get; set; } = 2; }
            public class Holder { public PtI A { get; set; } public PtNo B { get; set; } }
            public class Body { public Body() { Items = new List<int>(); Name = "def"; } public List<int> Items { get; set; } public string Name { get; set; } }
            public class Xf { public Xf(int a = 4) { X = a * 2; } public int X { get; } public int A { get; set; } = 9; }
            public class Chain { public Chain(int a) : this(a, 50) { } private Chain(int a, int b) { A = a; B = b; } public int A { get; } public int B { get; } }
            public class Mixed { public Mixed(int a) { A = a * 10; } public int A { get; } public int B { get; set; } }
            public class Priv { public int X { get; private set; } = 3; }
            public class Two { public Two() { X = 1; } public Two(int x) { X = x; } public int X { get; set; } }
            public struct Ps { public Ps(int x) { X = x + 1; } public int X { get; } }
            public class Node { public int V { get; set; } public Node? Next { get; set; } public List<Node> Kids { get; set; } = new(); }
            public class D6 { public D6(int a) { if (a < 0) throw new ArgumentException("neg"); A = a; } public int A { get; } public required string N { get; set; } }
            public class PrivCtor { [System.Text.Json.Serialization.JsonConstructor] private PrivCtor(int a) { A = a + 1; } public PrivCtor() { A = -1; } public int A { get; set; } }
        }
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Json_is_read_as_system_text_json_reads_it(bool compiledElsewhere)
    {
        const string reader = """
            [ClientOnly]
            public static partial class Reader
            {
                public static async Task<string> Run()
                {
                    var outs = new List<string>();
                    async Task Try(Func<Task<string>> read) { try { outs.Add(await read()); } catch (Exception e) { outs.Add(e.Message); } }
                    for (var i = 0; i < 6; i++) await Try(async () => { var k = await Http.GetJson<J.K>("k" + i); return k.NI + "," + k.AB + "," + k.Q; });
                    for (var i = 0; i < 2; i++) await Try(async () => { var p = await Http.GetJson<J.Proto>("p" + i); return p.Constructor + "|" + p.ValueOf + "|" + p.HasOwnProperty + "|" + p.ToString_; });
                    for (var i = 0; i < 14; i++) await Try(async () => { var u = await Http.GetJson<J.U>("u" + i); return u.U_ + "," + u.B + "," + u.I + "," + (u.D > 1e300 ? "inf" : u.D.ToString()) + "," + u.F + "," + (int)u.C + "," + (u.S == null ? 0 : u.S.Length); });
                    for (var i = 0; i < 2; i++) await Try(async () => { var n = await Http.GetJson<J.NoProp>("n" + i); return n == null ? "null" : n.Y.ToString(); });
                    for (var i = 0; i < 2; i++) await Try(async () => (await Http.GetJson<J.CtorVal>("cv" + i)).Count.ToString());
                    await Try(async () => (await Http.GetJson<J.HasPt>("pt")).Q.X.ToString());
                    await Try(async () => { var g = await Http.GetJson<J.GetOnly>("get"); return g.X + "|" + g.Y; });
                    await Try(async () => (await Http.GetJson<J.PtI>("obj")).X.ToString());
                    await Try(async () => (await Http.GetJson<J.PtNo>("obj")).X.ToString());
                    await Try(async () => { var h = await Http.GetJson<J.Holder>("obj"); return h.A.X + "|" + h.B.X; });
                    await Try(async () => { var b = await Http.GetJson<J.Body>("obj"); return b.Items.Count + "|" + b.Name; });
                    await Try(async () => { var x = await Http.GetJson<J.Xf>("xf"); return x.X + "|" + x.A; });
                    await Try(async () => { var x = await Http.GetJson<J.Xf>("obj"); return x.X + "|" + x.A; });
                    await Try(async () => { var c = await Http.GetJson<J.Chain>("obj"); return c.A + "|" + c.B; });
                    await Try(async () => { var c = await Http.GetJson<J.Chain>("chain"); return c.A + "|" + c.B; });
                    for (var i = 0; i < 2; i++) await Try(async () => { var m = await Http.GetJson<J.Mixed>("m" + i); return m.A + "|" + m.B; });
                    await Try(async () => (await Http.GetJson<J.Priv>("priv")).X.ToString());
                    await Try(async () => (await Http.GetJson<J.Two>("obj")).X.ToString());
                    await Try(async () => (await Http.GetJson<J.Ps>("priv")).X.ToString());
                    await Try(async () => { var n = await Http.GetJson<J.Node>("node"); return n.V + "|" + n.Next!.V + "|" + n.Next.Kids[0].V + "|" + n.Kids.Count; });
                    await Try(async () => { var d = await Http.GetJson<J.D6>("d6"); return "ok"; });
                    await Try(async () => { var d = await Http.GetJson<J.D6>("d6b"); return d.A + d.N; });
                    await Try(async () => (await Http.GetJson<J.PrivCtor>("obj")).A.ToString());
                    await Try(async () => (await Http.GetJson<J.PrivCtor>("chain")).A.ToString());
                    return string.Join("\n", outs);
                }
            }
            """;
        var js = compiledElsewhere ? Elsewhere(Read, reader) : Run(Read + "\n" + reader).Engine;
        js.Execute("""
            Object.assign(responses, {
              k0: { nI: 1, NI: 2 }, k1: JSON.parse('{"nI":"x","NI":2}'), k2: { NI: "x" }, k3: { "a b": "x" }, k4: { "q'x": "x" }, k5: JSON.parse('{"ni":1,"nI":true}'),
              p0: {}, p1: { constructor: "c", valueOf: 3 },
              u0: { u: "-0" }, u1: { u: "+0" }, u2: { u: -0 }, u3: { b: -0 }, u4: { i: "-0" }, u5: { d: "1e400" }, u6: JSON.parse('{"d":1e400}'), u7: { f: "1e39" },
              u8: { f: "3.4028235e38" }, u9: JSON.parse('{"c":"\\ud800"}'), u10: JSON.parse('{"s":"\\ud800"}'), u11: JSON.parse('{"s":"a\\udc00"}'), u12: JSON.parse('{"c":"\\ud83d\\ude00"}'), u13: { s: "😀" },
              n0: { x: 1 }, n1: null, cv0: { count: null }, cv1: { count: "x" }, pt: { q: 5 }, get: { x: 5, y: 6 }, obj: {}, xf: { a: 3 }, chain: { a: 1 },
              m0: { a: 1, b: 2 }, m1: { b: "x", a: "y" }, priv: { x: 5 }, node: { v: 1, next: { v: 2, kids: [{ v: 3 }] } },
              d6: { a: -1 }, d6b: { a: 1, n: "x" },
            });
            """);
        static string Bad(string type, string path) => $"The JSON value could not be converted to {type}. Path: {path}.";
        string[] expected =
        [
            "2,0,0", Bad("System.Int32", "$.nI"), Bad("System.Int32", "$.NI"), Bad("System.Int32", "$['a b']"), Bad("System.Int32", "$['q'x']"), Bad("System.Int32", "$.nI"),
            "|0|False|", "c|3|False|",
            Bad("System.UInt32", "$.u"), Bad("System.UInt32", "$.u"), Bad("System.UInt32", "$.u"), Bad("System.Byte", "$.b"), "0,0,0,0,0,0,0", Bad("System.Double", "$.d"),
            "0,0,0,inf,0,0,0", Bad("System.Single", "$.f"), "0,0,0,0,3.4028235E+38,0,0", Bad("System.Char", "$.c"), Bad("System.String", "$.s"), Bad("System.String", "$.s"),
            Bad("System.Char", "$.c"), "0,0,0,0,0,0,2",
            "Each parameter in the deserialization constructor on type 'J.NoProp' must bind to an object property or field on deserialization. Each parameter name and type must match with a property or field on the object. Fields are only considered when 'JsonSerializerOptions.IncludeFields' is enabled. The name match can be case-insensitive.",
            "null", Bad("J.CtorVal", "$.count"), Bad("J.CtorVal", "$.count"), Bad("J.Pt", "$.q"), "1|6", "2", "0", "0|0", "0|def", "6|9", "8|9", "0|50", "1|50",
            "10|2", Bad("J.Mixed", "$.a"), "3", "1", "0", "1|2|3|0",
            // A missing required property throws before a constructor with parameters runs; a private [JsonConstructor].
            "JSON deserialization for type 'J.D6' was missing required properties including: 'n'.", "1x", "1", "2",
        ];
        Assert.Equal(string.Join("\n", expected), Call(js, "BlazorAutoGen['Reader'].Run()").AsString());
    }

    // What System.Text.Json 10 writes: its order (the type's own properties, then its base's; [JsonPropertyOrder]), the
    // conditionally ignored ones left out at their default, a float's fewest digits; a NaN can't be written.
    [Fact]
    public void Json_bodies_are_written_as_system_text_json_writes_them()
    {
        var (js, _) = Run("""
            namespace W
            {
                public struct Pt2 { public double X { get; set; } }
                public class Wr
                {
                    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? S { get; set; }
                    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public int N { get; set; }
                    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public double D { get; set; }
                    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public Pt2 P { get; set; }
                    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public int? Ni { get; set; }
                    public int Plain { get; set; }
                    [System.Text.Json.Serialization.JsonIgnore] public int Gone { get; set; } = 3;
                }
                public class Dbl { public double D { get; set; } }
                public class BaseO { public int B1 { get; set; } [System.Text.Json.Serialization.JsonPropertyOrder(-5)] public int B2 { get; set; } }
                public class Ord : BaseO { public int D1 { get; set; } [System.Text.Json.Serialization.JsonPropertyOrder(2)] public int D2 { get; set; } public int D3 { get; set; } }
                public class FW { public float F { get; set; } public List<float> Fs { get; set; } = new(); }
                public class VB { public virtual int Virt { get; set; } = 3; }
                public class VD : VB { public override int Virt { get; set; } = 4; }
                public class Str { public string? S { get; set; } public char C { get; set; } }
                public abstract class Sh { public abstract double Area { get; } public string Name { get; set; } = "s"; }
                public class Sq2 : Sh { public double Side { get; set; } = 2; public override double Area => Side * Side; }
            }
            [ClientOnly]
            public static partial class Writer
            {
                public static async Task<string> Run()
                {
                    await Http.PostJson("a", new W.Wr());
                    await Http.PostJson("a", new W.Wr { N = 1, S = "s", D = 2, P = new W.Pt2 { X = -0.0 } });
                    await Http.PostJson("a", new W.Ord());
                    await Http.PostJson("a", new W.FW { F = 0.1f, Fs = new List<float> { 0.1f, 1.1f } });
                    await Http.PostJson("a", new W.VD());
                    await Http.PostJson("a", new W.Str { S = "a\ud800", C = '\udc00' });
                    await Http.PostJson("a", new W.Sq2());
                    try { await Http.PostJson("a", new W.Dbl { D = double.NaN }); return "no throw"; }
                    catch (Exception e) { return e.Message; }
                }
            }
            """);
        js.Execute("responses.a = null;");
        Assert.StartsWith(".NET number values such as positive and negative infinity cannot be written as valid JSON.", Call(js, "BlazorAutoGen['Writer'].Run()").AsString());
        // (Half a surrogate pair is U+FFFD, which .NET writes escaped: "a\uFFFD".)
        Assert.Equal("""{"plain":0}|{"s":"s","n":1,"d":2,"plain":0}|{"b2":0,"d1":0,"d3":0,"b1":0,"d2":0}|{"f":0.1,"fs":[0.1,1.1]}|{"virt":4}|{"s":"a""" + "\uFFFD" + "\",\"c\":\"\uFFFD\"}" + """|{"side":2,"area":4,"name":"s"}""",
            js.Evaluate("requests.map(r => r.init.body).join('|')").AsString());
    }

    [Theory]
    [InlineData("public class D { public D(int a) { } public D(string b) { } public int A { get; set; } }", "System.Text.Json can't make", "Http.GetJson<D>(\"d\")")]
    public void Json_dotnet_cant_write_or_read_fails_the_build(string type, string reason, string call)
    {
        var source = type + "\n[ClientOnly] public static partial class Ui { public static async Task M() { await " + call + "; } }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains(reason));
    }

    [Fact]
    public void Reading_many_objects_that_leave_out_properties_stays_fast()
    {
        var (js, _) = Run("""
            public class Many { public int A { get; set; } public int B { get; set; } = 2; public string? C { get; set; } public int D { get; set; } public int E { get; set; } }
            [ClientOnly]
            public static partial class Reader
            {
                public static async Task<int> Run() { var all = await Http.GetJson<List<Many>>("many"); var sum = 0; foreach (var m in all) sum += m.B; return sum; }
            }
            """);
        js.Execute("responses.many = Array.from({ length: 20000 }, (_, i) => ({ a: i, zz: 1, yy: 2, xx: 3 }));");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(40000, Call(js, "BlazorAutoGen['Reader'].Run()").AsNumber());
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed}");
    }

    [Fact]
    public void Escaped_braces_in_interpolated_strings_are_one_brace()
    {
        var (js, _) = Run(""""
            [ClientOnly]
            public static partial class Braces
            {
                public static string Run(int x3) => $"{{x}}" + "|" + $"{x3}{{}}" + "|" + $"a{{" + "|" + $@"{{{x3}}}\" + "|" + $$"""{x}{{x3}}""";
            }
            """");
        Assert.Equal("{x}|3{}|a{|{3}\\|{x}3", Call(js, "BlazorAutoGen['Braces'].Run(3)").AsString()); // what .NET 10 gives
    }

    [Fact]
    public void A_null_nullable_bool_is_empty_text()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Texts
            {
                public static string Run(bool? b) => "[" + $"{b}" + "|" + ("x" + b) + "|" + b.ToString() + "]";
            }
            """);
        Assert.Equal("[|x|]", Call(js, "BlazorAutoGen['Texts'].Run(null)").AsString());
        Assert.Equal("[True|xTrue|True]", Call(js, "BlazorAutoGen['Texts'].Run(true)").AsString());
    }

    [Fact]
    public void Lambdas_in_loops_capture_the_variables_csharp_gives_them()
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Loops
            {
                public static string Run()
                {
                    var fs = new List<Func<int>>();
                    for (var i = 0; i < 3; i++) fs.Add(() => i);            // one i for the loop: 3, 3, 3
                    foreach (var n in new[] { 1, 2 }) fs.Add(() => n);      // one n per iteration: 1, 2
                    var k = 0;
                    while (k < 2) { var copy = k; fs.Add(() => copy); k++; } // one copy per iteration: 0, 1
                    for (var j = 0; j < 2; j++) { int Get() => j * 10; fs.Add(Get); } // a local function: 20, 20
                    var parts = new List<string>();
                    foreach (var f in fs) parts.Add(f().ToString());
                    for (var m = 0; m < 2; m++) parts.Add(m.ToString());      // not captured: as it was
                    return string.Join(",", parts);
                }
            }
            """);
        Assert.Equal("3,3,3,1,2,0,1,20,20,0,1", Call(js, "BlazorAutoGen['Loops'].Run()").AsString());
    }

    [Theory]
    [InlineData("public class Money { public int Cents { get; set; } private int x; public static Money operator +(Money a, Money b) => new Money { Cents = a.x + Environment.ProcessId }; } [ClientOnly] public static partial class Ui { private static Money M(Money a, Money b) => a + b; }")]
    public void Dotnet_operators_fail_the_build(string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032");
    }

    // ---- Size ----

    [Fact]
    public void The_minified_script_keeps_strings_templates_regexes_and_operators()
    {
        var (js, output) = Run("""
            [ClientOnly]
            public static partial class Min
            {
                public static string M(int a, int b)
                {
                    var s = "two  spaces // not a comment /* nor this */";
                    var t = $"a  {a}  b\n{b}";
                    var d = a - -b;
                    var p = a + +b;
                    var q = (double)a / b / 2;
                    return s + "|" + t + "|" + d + "|" + p + "|" + q + "|" + int.Parse(" 7 ") + "|" + double.Parse("1.5");
                }
            }
            """);
        Assert.Equal("two  spaces // not a comment /* nor this */|a  3  b\n4|7|7|0.375|7|1.5", Call(js, "BlazorAutoGen['Min'].M(3, 4)").AsString());
        var bundle = Bundle(output);
        Assert.DoesNotContain("\n ", bundle);   // no indentation
        Assert.DoesNotContain(" = ", bundle);    // no spaces around operators
        Assert.DoesNotContain("$run = (", bundle);
    }

    [Fact]
    public async Task The_script_stays_public_when_the_remote_endpoints_need_a_user()
    {
        await using var app = await TestApp.StartAsync(
            b =>
            {
                b.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
                b.Services.AddAuthorization(o => o.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
            },
            map: a => a.MapRemoteServices().RequireAuthorization());
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetTestClient().GetAsync("/api/items/CountAsync")).StatusCode);
        var response = await app.GetTestClient().GetAsync("/" + BlazorAutoGenScripts.Src);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
