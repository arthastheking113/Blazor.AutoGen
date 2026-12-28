using System.IO.Compression;
using System.Text;
using Jint;
using Microsoft.CodeAnalysis;
using Xunit;
using Xunit.Abstractions;
using static Blazor.AutoGen.Tests.GeneratorTests;

namespace Blazor.AutoGen.Tests;

/// <summary>
/// The size of the served [ClientOnly] script, for apps that use little and apps that use a lot: the bundle carries only
/// the runtime helpers its methods call, so a small app gets a small script. The budgets catch a helper that stops being
/// trimmed; the numbers go to the test output (dotnet test --logger "console;verbosity=detailed").
/// </summary>
public sealed class ClientScriptSizeTests
{
    private readonly ITestOutputHelper _output;

    public ClientScriptSizeTests(ITestOutputHelper output) => _output = output;

    // One method that toggles a class: no helper of the runtime is needed.
    private const string Toggle = """
        using Blazor.AutoGen.Browser;

        [ClientOnly]
        public static partial class Ui
        {
            public static void ToggleMenu(string id) => Dom.GetById(id)?.ClassList.Toggle("open");
        }
        """;

    // The sample app's BrowserUi: numbers in text, int.Parse, Window.Delay, an exception's message.
    private const string Sample = """
        using Blazor.AutoGen.Browser;

        [ClientOnly]
        public static partial class BrowserUi
        {
            public static void TogglePanel(Element self, string panelId)
            {
                var panel = Dom.GetById(panelId);
                if (panel is null) return;
                panel.Hidden = !panel.Hidden;
                self.TextContent = panel.Hidden ? "Show details" : "Hide details";
                self.SetAttribute("aria-expanded", panel.Hidden ? "false" : "true");
            }

            public static async Task Copy(Element self, string sourceId)
            {
                await Clipboard.WriteText(Dom.GetById(sourceId)?.TextContent ?? "");
                self.TextContent = "Copied!";
                await Window.Delay(1500);
                self.TextContent = "Copy";
            }

            public static void Print() => Window.Print();

            public static void ToggleTheme(string statusId)
            {
                var theme = LocalStorage.Get("theme") == "dark" ? "light" : "dark";
                LocalStorage.Set("theme", theme);
                Dom.Root.SetAttribute("data-bs-theme", theme);
                Show(statusId, $"Theme: {theme} (kept in localStorage)");
            }

            public static void Tally(Element self)
            {
                var count = int.Parse(self.GetData("count") ?? "0") + 1;
                self.SetData("count", count.ToString());
                self.TextContent = $"Clicked {count} time{(count == 1 ? "" : "s")}";
            }

            public static async Task CountProducts(Element self, string statusId)
            {
                self.Disabled = true;
                try
                {
                    var count = await Http.GetJson<int>("api/products/CountAsync");
                    Show(statusId, $"{count} products, fetched by the browser itself");
                }
                catch (Exception e)
                {
                    Show(statusId, "Failed: " + e.Message);
                }
                finally
                {
                    self.Disabled = false;
                }
            }

            private static void Show(string id, string text)
            {
                var status = Dom.GetById(id);
                if (status is not null) status.TextContent = text;
            }
        }
        """;

    private static string BundleOf(string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        return ClientOnlyTests.Bundle(output);
    }

    private static (int Plain, int Gzip, int Brotli) Sizes(string script)
    {
        var bytes = Encoding.UTF8.GetBytes(script);
        static int Compressed(byte[] bytes, Func<Stream, Stream> wrap)
        {
            using var target = new MemoryStream();
            using (var stream = wrap(target)) stream.Write(bytes);
            return (int)target.Length;
        }
        return (bytes.Length,
            Compressed(bytes, s => new GZipStream(s, CompressionLevel.SmallestSize, leaveOpen: true)),
            Compressed(bytes, s => new BrotliStream(s, CompressionLevel.SmallestSize, leaveOpen: true)));
    }

    [Theory]
    [InlineData("toggle", 1_760, 900)] // (1 KB of it, 0.45 KB after Brotli, keeps an open tab right when the app is updated: the calls' versions, and the loader of the new script)
    [InlineData("sample", 5_900, 2_600)] // with tasks that say whether they have finished, which an await of one that has goes on at once for (0.35 KB); with the check that Http.GetJson<int> reads an int as .NET does
    [InlineData("everything", 29_000, 9_250)] // with exceptions of the app's own, whose members are theirs (0.5 KB); with the types exceptions and objects of a hierarchy say (0.6 KB), which catches by type and type tests ask; with the case tables' differences from the browser's mapping (0.3 KB), carried only by apps that change case
    public void The_script_carries_only_the_helpers_its_methods_use(string app, int plainBudget, int brotliBudget)
    {
        var script = app switch
        {
            "toggle" => BundleOf(Toggle),
            "sample" => BundleOf(Sample),
            // The test client's Ui and Parity classes, which use nearly every helper; not what it serves, whose RemoteFromBrowser class
            // is there for its results, not its size.
            _ => BundleOf(Contracts()),
        };
        var (plain, gzip, brotli) = Sizes(script);
        _output.WriteLine($"{app}: {plain:N0} bytes, {gzip:N0} gzip, {brotli:N0} Brotli");
        Assert.True(plain <= plainBudget, $"{app}: {plain} bytes, over {plainBudget}");
        Assert.True(brotli <= brotliBudget, $"{app}: {brotli} bytes after Brotli, over {brotliBudget}");
    }

    // Embedded: on CI the compiler maps source paths to /_/, so none leads to the file.
    private static string Contracts()
    {
        using var reader = new StreamReader(typeof(ClientScriptSizeTests).Assembly.GetManifestResourceStream("ClientOnlyContracts.cs")!);
        return reader.ReadToEnd();
    }

    // The minifier drops a number's parentheses only between delimiters, and minifies a template literal's expressions,
    // not its text.
    [Theory]
    [InlineData("f((5), (-1), (2.5))", "f(5,-1,2.5)")]
    [InlineData("a === (1) ? (-1) : (0)", "a===1?-1:0")]
    [InlineData("x -= (-1);", "x-=-1;")]
    [InlineData("(5).toString()", "(5).toString()")]
    [InlineData("f((-1) ** 2)", "f((-1)**2)")]
    [InlineData("a - (-1)", "a-(-1)")]
    [InlineData("return (5);", "return(5);")]
    [InlineData("`a  b ${ f( x ,  1 ) } c`", "`a  b ${f(x,1)} c`")]
    [InlineData("`${ `in ${ a + b }` }`", "`${`in ${a+b}`}`")]
    [InlineData("s = \"(5)\" + `(5)`", "s=\"(5)\"+`(5)`")]
    [InlineData("((-1.5)?.toFixed(2) ?? null)", "((-1.5)?.toFixed(2)??null)")]
    [InlineData("(-1.5) ?? 2", "(-1.5)??2")]
    [InlineData("f((-1.5) ?? 2)", "f(-1.5??2)")]
    [InlineData("`${ x /* } */ }  end`", "`${x}  end`")]
    [InlineData("`[${ x /* the text's */ }]` + `a   b`", "`[${x}]`+`a   b`")]
    [InlineData("`[${ x // } it's\n }]` + `a   b`", "`[${x}]`+`a   b`")]
    [InlineData("`${ a / b }  ${ /[}`/*]/.test( s ) }`", "`${a/b}  ${/[}`/*]/.test(s)}`")]
    [InlineData("`${ x  +  y", "`${ x  +  y")]
    public void The_minifier_keeps_what_the_code_does(string js, string minified)
    {
        var minifier = typeof(Blazor.AutoGen.Generator.RemoteGenerator).Assembly.GetType("Blazor.AutoGen.Generator.JsMinifier", throwOnError: true)!;
        Assert.Equal(minified, (string)minifier.GetMethod("Minify")!.Invoke(null, [js])!);
    }

    // The runtime's names are written short, as variables only: not as properties, in texts, or where the app has the short name.
    [Theory]
    [InlineData("const $num = 1; f($num, $num);", "const t=1;f(t,t);")] // (e is taken: see below)
    [InlineData("const $num = 1; o.$num = o?.$num + $num;", "const t=1;o.$num=o?.$num+t;")]
    [InlineData("const $num = { $num: 1, a: $num };", "const t={$num:1,a:t};")]
    [InlineData("f(...$num, x ? $num : 0, \"$num\", `$num ${ $num }`, /$num/);", "f(...t,x?t:0,\"$num\",`$num ${t}`,/$num/);")]
    [InlineData("(($num) => $num + $nums)(1);", "((t)=>t+$nums)(1);")]
    [InlineData("const $num = t => t + n; $num($text);", "const o=t=>t+n;o(i);")]
    public void The_runtimes_names_are_shortened(string js, string expected)
    {
        var minifier = typeof(Blazor.AutoGen.Generator.RemoteGenerator).Assembly.GetType("Blazor.AutoGen.Generator.JsMinifier", throwOnError: true)!;
        Assert.Equal(expected + "e;", (string)minifier.GetMethod("Shorten")!.Invoke(null, [js + "e;", new[] { "$num", "$text" }])!);
    }

    // A field's key is made once when it's asked for more than once.
    [Fact]
    public void Keys_of_fields_are_made_once()
    {
        var minifier = typeof(Blazor.AutoGen.Generator.RemoteGenerator).Assembly.GetType("Blazor.AutoGen.Generator.JsMinifier", throwOnError: true)!;
        Assert.Equal("(() => { x[Symbol.for(\"A.B\")] = 1; y[Symbol.for(\"A.B\")] = \"Symbol.for(\"; z[Symbol.for(\"A.C\")] = Symbol.iterator; })()"
                .Replace("(() => { ", "(()=>{const e=Symbol.for(\"A.B\");").Replace("x[Symbol.for(\"A.B\")]", "x[e]").Replace("y[Symbol.for(\"A.B\")]", "y[e]").Replace(" = ", "=").Replace("; ", ";"),
            (string)minifier.GetMethod("Shorten")!.Invoke(null, ["(() => { x[Symbol.for(\"A.B\")] = 1; y[Symbol.for(\"A.B\")] = \"Symbol.for(\"; z[Symbol.for(\"A.C\")] = Symbol.iterator; })()", Array.Empty<string>()])!);
    }

    // Of the runtime's classes a script has the members that something in it names.
    [Fact]
    public void A_class_of_the_runtime_comes_with_the_members_that_are_used()
    {
        var some = string.Concat(HelpersFor("const d = new $Hash(); d.put(1, 2, 0);"));
        Assert.Contains("  put(k, x, how) {", some);
        Assert.Contains("  at(k) {", some); // (put's)
        Assert.DoesNotContain("  tryGet(", some);
        Assert.DoesNotContain("$prime", some);
        Assert.Contains("  tryGet(", string.Concat(HelpersFor("const d = new $Hash(); d.tryGet(1);")));
        Assert.Contains("  tryGet(", string.Concat(HelpersFor("const d = new $Hash(); d[\"tryGet\"](1);")));
        Assert.Contains("  tryGet(", string.Concat(HelpersFor("const { tryGet } = new $Hash();")));
    }

    // A regular expression's lookbehind is a syntax error in Safari before 16.4, which then loads none of the script.
    [Fact]
    public void The_runtime_has_no_lookbehind()
    {
        var helpers = (System.Collections.IEnumerable)Runtime.GetField("Helpers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        foreach (var helper in helpers) Assert.DoesNotMatch(@"\(\?<[=!]", (string)helper.GetType().GetProperty("Code")!.GetValue(helper)!);
    }

    // The generator's ClientOnly.Helpers and HelpersFor, which are internal.
    private static readonly Type Runtime = typeof(Blazor.AutoGen.Generator.RemoteGenerator).Assembly.GetType("Blazor.AutoGen.Generator.ClientOnly", throwOnError: true)!;

    private static IEnumerable<string> HelpersFor(string code) =>
        (IEnumerable<string>)Runtime.GetMethod("HelpersFor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [code])!;

    public static TheoryData<string> HelperNames()
    {
        var helpers = (System.Collections.IEnumerable)Runtime.GetField("Helpers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var names = new TheoryData<string>();
        foreach (var helper in helpers)
            foreach (var name in (IEnumerable<string>)helper.GetType().GetProperty("Declares")!.GetValue(helper)!)
                names.Add(name);
        return names;
    }

    [Theory]
    [MemberData(nameof(HelperNames))]
    public void Each_helper_comes_with_the_helpers_it_needs(string name)
    {
        var code = string.Concat(HelpersFor(name + "(x)"));
        Assert.Contains(name, code);
        // Every helper named in what was picked is declared in it: reading each name after running it would throw a
        // ReferenceError otherwise (let $current is declared, though still undefined).
        var all = ((IEnumerable<object[]>)HelperNames()).Select(d => (string)d[0]).ToHashSet();
        var named = System.Text.RegularExpressions.Regex.Matches(code, @"(?<![\w$])\$[A-Za-z_]\w*(?![\w$])").Select(m => m.Value).Where(all.Contains).Distinct().ToList();
        var engine = new Jint.Engine();
        engine.Execute("\"use strict\";\nglobalThis.check = (() => {\n" + code + "return [" + string.Join(", ", named) + "].length;\n})();");
        Assert.Equal(named.Count, (int)engine.Evaluate("check").AsNumber());
    }

    // .NET's types and members that the generator writes again in C#: a build adds each only when an app uses it, so an error in one
    // would show there first.
    [Fact]
    public void The_types_written_again_compile()
    {
        var assembly = Runtime.Assembly;
        var code = assembly.GetType("Blazor.AutoGen.Generator.ClientFramework", true)!.GetMethod("Code", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!;
        var all = new List<string>();
        foreach (var name in new[] { "ClientFramework", "ClientTypes", "ClientNumbers", "ClientMembers" })
        {
            var types = (System.Collections.IDictionary)assembly.GetType("Blazor.AutoGen.Generator." + name, true)!.GetField("Types", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            Assert.NotEmpty(types);
            all.AddRange(types.Keys.Cast<string>().Select(type => (string)code.Invoke(null, [type])!));
        }
        var options = new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Latest);
        var whole = Compile("", ProjectKind.Server).AddSyntaxTrees(all.Select((c, i) => Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(c, options, "F" + i + ".cs")));
        var wrong = whole.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d + " in: " + d.Location.SourceTree?.GetText().Lines[d.Location.GetLineSpan().StartLinePosition.Line]).ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void An_app_that_uses_no_helper_gets_none()
    {
        var script = BundleOf(Toggle);
        Assert.Contains("$G.$run=", script);
        Assert.DoesNotContain("class", script.Replace("classList", ""));
        Assert.Empty(HelpersFor("$B.x = 1; const $it0 = $_0;"));
    }

    [Fact]
    public void Integers_are_written_without_the_number_formatter_of_doubles()
    {
        const string source = """
            using Blazor.AutoGen.Browser;

            [ClientOnly]
            public static partial class Ui
            {
                public static void Show(string id, int n, byte b) => Dom.GetById(id)!.TextContent = $"{n}|{b}|" + n.ToString() + "|" + (-n).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            """;
        var script = BundleOf(source);
        Assert.DoesNotContain("toExponential", script); // ($fmt's: names are short in what's served)
        var engine = new Jint.Engine();
        engine.Execute("globalThis.el = { textContent: '' }; globalThis.document = { getElementById: () => el };");
        engine.Execute(script);
        engine.Execute("BlazorAutoGen['Ui'].Show('x', -5, 7)");
        Assert.Equal("-5|7|-5|5", engine.Evaluate("el.textContent").AsString());
        engine.Execute("BlazorAutoGen['Ui'].Show('x', 0, 0)");
        Assert.Equal("0|0|0|0", engine.Evaluate("el.textContent").AsString());
    }
}
