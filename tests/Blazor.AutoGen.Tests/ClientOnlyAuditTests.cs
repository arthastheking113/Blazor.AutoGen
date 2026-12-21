using Jint;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using static Blazor.AutoGen.Tests.ClientOnlyTests;
using static Blazor.AutoGen.Tests.GeneratorTests;

namespace Blazor.AutoGen.Tests;

/// <summary>[ClientOnly], what audits of the whole feature found: each case is one that went wrong.</summary>
public sealed class ClientOnlyAuditTests
{
    private const string Usings = "using Blazor.AutoGen.Browser;\nusing System.Text.Json.Serialization;\n";

    // An argument written x! or (x) is the same argument: JSON is still written by its type, a parsed text is still read,
    // and named arguments out of order are still refused.
    [Fact]
    public void Arguments_with_a_bang_or_parentheses_are_the_same_arguments()
    {
        var (js, _) = Run("""
            public class It { public string? Name { get; set; } [System.Text.Json.Serialization.JsonIgnore] public string Secret { get; set; } = "s"; }
            [ClientOnly] public static partial class Ui
            {
                private static It? Mk() => new It { Name = "n" };
                public static async Task Post() { var i = Mk(); await Http.PostJson("a", i!); }
                public static async Task Post2() { var i = Mk()!; await Http.PostJson("a", (i)); }
                public static string Parse(string? s) => (double.Parse(s!, System.Globalization.CultureInfo.InvariantCulture) + int.Parse((s!.Substring(0, 1)), System.Globalization.CultureInfo.InvariantCulture)).ToString();
            }
            """);
        js.Execute("responses.a = {}; globalThis.bodies = []; const f0 = fetch; globalThis.fetch = (u, o) => { bodies.push(o.body); return f0(u, o); };");
        Call(js, "BlazorAutoGen['Ui'].Post().then(() => BlazorAutoGen['Ui'].Post2())");
        Assert.Equal("{\"name\":\"n\"}|{\"name\":\"n\"}", js.Evaluate("bodies.join('|')").AsString());
        Assert.Equal("4.5", Call(js, "BlazorAutoGen['Ui'].Parse('2.5')").AsString());
    }

    [Theory]
    [InlineData("parameter order", "private static string Lg(List<string> l, string s) { l.Add(s); return s; } private static string Two(string a, string b) => a + b; public static string M(List<string> l) => Two(b: Lg(l, \"b\")!, a: Lg(l, \"a\")!);")]
    [InlineData("its branches have none in common", "public class A1 { public int X { get; set; } } public class B1 { public int Y { get; set; } } public static Task M(bool b) => Http.PostJson(\"u\", b ? new A1() : new B1());")]
    [InlineData("can't be sent", "public class A1 { public decimal X { get; set; } } public static Task M(A1? a) => Http.PostJson(\"u\", a!);")]
    [InlineData("an arm awaits", "private static async Task<int> F() { await Task.Delay(1); return 1; } public static async Task<int> M(int n) => (n % 2) switch { 0 => await F(), _ => 2 };")]
    [InlineData("holds more than", "public class Rc<T> { public T? V { get; set; } public Rc<Rc<T>>? X { get; set; } } public static async Task M() { await Http.GetJson<Rc<int>>(\"u\"); }")]
    [InlineData("[JsonRequired] and no setter", "public class Rq { [JsonConstructor] public Rq(string a) { A = a; } [JsonRequired] public string A { get; } } public static async Task M() { await Http.GetJson<Rq>(\"u\"); }")]
    public void Refused(string reason, string members)
    {
        // The types before the class, the methods in it.
        var at = members.IndexOf(members.Contains("private static") ? "private static" : "public static", StringComparison.Ordinal);
        var source = Usings + members[..at] + "[ClientOnly] public static partial class Ui { " + members[at..] + " }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains(reason));
    }

    // c ? x : null has no type of its own where it's converted: text, struct copies. A delegate property through ?., a
    // subject read once, string.Empty, a float halfway between two texts, messages with floats, null.ToString().
    [Fact]
    public void Expressions_are_dotnets()
    {
        var (js, output) = Run("""
            namespace R
            {
                public struct Pt { public int X { get; set; } }
                public class Cb { public Func<int, int> F { get; set; } = x => x * 3; public Cb? Next { get; set; } public Action<string> Log { get; set; } = s => { }; }
                [ClientOnly]
                public static partial class Ops
                {
                    private static bool T(bool b = true) => b;
                    private static float Fl(float x) => x;
                    private static double Db(double x) => x;
                    private static string? S(string? s) => s;
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return e.Message; } }
                    private static string Lg(List<string> l, string s) { l.Add(s); return s; }
                    public static string Run()
                    {
                        var r = new List<string>
                        {
                            $"{(T() ? true : null)}|{(T(false) ? 1 : null)}|{(T() ? Fl(0.1f) : null)}|{(T() ? 1e20 : null)}" + (T() ? true : null),
                            string.Join(",", "a", T() ? true : null),
                            $"{(float)Db(3333333.25)}|{(float)Db(1234567.25)}|{(float)Db(262144.125)}|{Fl(1e7f) / 3}|{Fl(16777216f)}|{Fl(-0.1f)}",
                            M(() => $"{Math.Clamp(Fl(1f), Fl(0.3f), Fl(0.1f))}"),
                            M(() => S(null)!.ToString()),
                            string.Empty + "x" + String.Empty.Length,
                        };
                        var a = new Pt { X = 1 };
                        Pt? q = T() ? a : null;
                        a.X = 5;
                        r.Add($"{q!.Value.X}");
                        var o = T() ? new Cb { F = x => x + 1, Next = new Cb() } : null;
                        o?.Log("hi");
                        r.Add($"{o?.F(2)}|{o?.Next?.F(2)}|{o?.F?.Invoke(2)}|{o?.Next!.F(2)}");
                        Cb? none = null;
                        r.Add($"{none?.F(2)}");
                        var l = new List<string>();
                        for (var n = -3; n < 4; n++) r.Add(((n % 2) switch { 0 => "e", 1 => "o", _ => "m" }) + (Lg(l, "a")[0] is 'a' or 'b') + ((n * 2) is > 1 and < 5));
                        r.Add(l.Count.ToString());
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "R.Ops");
    }

    // Every browser member that can be called through ?. gives JavaScript that parses: a?.x = 1 doesn't, and one bad
    // statement stops the whole script. (Run parses the bundle.)
    [Fact]
    public void Browser_members_through_a_question_mark_are_valid_javascript()
    {
        var calls = new List<string>();
        foreach (var (type, receiver) in new[] { (typeof(Browser.Element), "Dom.GetById(id)"), (typeof(Browser.JsObject), "JsObject.Global(id)"), (typeof(Browser.ClassList), "Dom.GetById(id)?.ClassList"), (typeof(Browser.Style), "Dom.GetById(id)?.Style") })
            foreach (var m in type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly).Where(m => !m.IsSpecialName))
            {
                var args = m.GetParameters().Select(p => p.ParameterType == typeof(string) || p.ParameterType == typeof(object) ? "\"a\"" : p.ParameterType == typeof(string[]) || p.ParameterType == typeof(object[]) ? "\"b\""
                    : p.ParameterType == typeof(bool) ? "true" : p.ParameterType == typeof(Browser.Element) ? "Dom.Body" : p.ParameterType == typeof(int) || p.ParameterType == typeof(double) ? "1" : p.ParameterType.Name.StartsWith("Action") ? "e => { }" : null).ToList();
                if (args.Contains(null)) continue;
                calls.Add($"public static void M{calls.Count}(string id) {{ {receiver}?.{m.Name}{(m.IsGenericMethod ? "<int>" : "")}({string.Join(", ", args)}); }}");
            }
        Assert.True(calls.Count > 20, calls.Count.ToString());
        Assert.Contains(calls, c => c.Contains("?.SetData("));
        Assert.Contains(calls, c => c.Contains("?.Set("));
        var (js, _) = Run("[ClientOnly] public static partial class Ui { " + string.Join("\n", calls) + " }");
        js.Execute("BlazorAutoGen['Ui'].M" + calls.FindIndex(c => c.Contains("?.SetData(")) + "('x')");
    }

    // A struct can't hold itself: Money.Negated in a package's metadata is a getter that computes one. This overflowed the
    // compiler's stack, in projects without any [ClientOnly] class too.
    [Fact]
    public void A_packages_struct_with_a_property_of_its_own_type_is_read()
    {
        const string package = """
            namespace Pk
            {
                public readonly struct Money { public Money(double v) { V = v; } public double V { get; } public Money Negated => new(-V); public Tax Tax => new(this); }
                public readonly struct Tax { public Tax(Money m) { Rate = m.V; } public double Rate { get; } public Money Back => new(Rate); }
                public class Invoice { public int Id { get; set; } public Money Total { get; set; } }
            }
            """;
        using var image = new MemoryStream();
        Assert.True(Compile(package, ProjectKind.Contracts, name: "Package").Emit(image).Success);
        MetadataReference[] reference = [MetadataReference.CreateFromImage(image.ToArray())];
        var app = Usings + """
            public class InvoiceVm { public Pk.Invoice Inv { get; set; } = new(); public Pk.Money M { get; set; } = new(); }
            [ClientOnly] public static partial class Ui { public static async Task<string> M() { var i = await Http.GetJson<Pk.Invoice>("i"); var t = i.Total; return $"{i.Id}|{t.V}"; } }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(app, ProjectKind.Server, extra: reference), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        var js = new Engine();
        js.Execute(FakeBrowser);
        js.Execute(Bundle(output));
        js.Execute("responses.i = { id: 3 };");
        Assert.Equal("3|0", Call(js, "BlazorAutoGen['Ui'].M()").AsString());
    }

    // Types of another project that have methods beside their data are read as .NET reads them: constructors, initializers
    // and overrides run. So does a private [JsonConstructor] without parameters, and string.Empty initializes.
    [Fact]
    public void Types_with_methods_from_another_project_keep_what_their_constructors_do()
    {
        var js = Elsewhere("""
            namespace T
            {
                public class M1 { public string Name { get; set; } = string.Empty; public string Tag { get; set; } public M1() { Tag = "ctor"; } public string Full() => Name; }
                public record M2(int X) { public int Y { get; init; } = X * 10; public int Twice() => X * 2; }
                public class MB { public string By { get; set; } public MB() { By = "sys"; } public void Touch() { } }
                public class M3 : MB { public int Z { get; set; } = 4; }
                public class M4 { public int A { get; set; } = 5; public string W { get; set; } = "w"; [System.Text.Json.Serialization.JsonConstructor] private M4() { A = 6; } public M4(int a) { A = a + 100; } }
                public class M5 { public virtual string Kind => "base"; public int Q { get; set; } public int F() => 1; }
                public class M6 : M5 { public override string Kind => "six"; }
                public class M7 { public string N { get; } public M7(string n) { N = n + "!"; } public bool Is(string s) => s == N; }
            }
            """, """
            [ClientOnly] public static partial class Ui
            {
                public static async Task<string> M()
                {
                    var a = await Http.GetJson<T.M1>("e"); var b = await Http.GetJson<T.M2>("x"); var c = await Http.GetJson<T.M3>("e");
                    var d = await Http.GetJson<T.M4>("e"); var e = await Http.GetJson<T.M6>("e"); var f = await Http.GetJson<T.M7>("x");
                    return $"[{a.Name}]{a.Tag}|{b.X},{b.Y}|{c.By},{c.Z}|{d.A},{d.W}|{e.Kind}|{f.N}";
                }
            }
            """);
        js.Execute("responses.e = {}; responses.x = { x: 3, n: 'n' };");
        Assert.Equal("[]ctor|3,30|sys,4|6,w|six|n!", Call(js, "BlazorAutoGen['Ui'].M()").AsString());
    }

    // An assembly that shows its internal types to others records them too.
    [Fact]
    public void Internal_types_shown_to_the_app_are_recorded()
    {
        const string types = "internal class X1 { public string N { get; set; } = \"init\"; public X1() { K = 3; } public int K { get; set; } }";
        foreach (var (source, count) in new[] { ("[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"App\")]\n" + types, 2), (types, 0) })
        {
            var compilation = Compile("", ProjectKind.PlainClient, name: "Types").AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, GeneratorTests.ParseOptions, path: "T.cs"));
            Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
            Assert.Equal(count, output.Assembly.GetAttributes().Count(a => a.AttributeClass?.Name == "ClientDefaultAttribute"));
        }
    }

    // long, decimal and Guid properties: default, ??=, a cast of an int, and a comparison with null through ?.
    [Fact]
    public void Properties_the_methods_cant_use_take_the_usual_values()
    {
        var (js, output) = Run("""
            namespace W
            {
                public class O { public decimal T { get; set; } public decimal? N { get; set; } public long L { get; set; } public int I { get; set; } = 4; public Guid? Gid { get; set; } public O? Next { get; set; } }
                [ClientOnly]
                public static partial class Ops
                {
                    public static string Run()
                    {
                        O? o = new O { N = 5, Next = new O { N = 1 } }, none = null;
                        var before = $"{o?.N == null}{o?.Next?.N == null}{none?.N == null}{o?.Next?.Next?.N is null}";
                        o!.N = default; o.Next!.N = default(decimal); o.Gid ??= Guid.NewGuid(); o.L = (long)o.I; o.T = default;
                        return before + $"|{o.N == null}{o.Next.N == null}{o.Gid == null}";
                    }
                }
            }
            """);
        js.Execute("globalThis.crypto = { getRandomValues: a => a };");
        SameAsDotnet(js, output, "W.Ops");
    }

    // The records are written in every project with data types: in any C# version, and only when they're turned on.
    [Fact]
    public void Records_compile_in_an_old_csharp_project()
    {
        var parse = new CSharpParseOptions(LanguageVersion.CSharp7_3);
        var compilation = CSharpCompilation.Create("Old", [CSharpSyntaxTree.ParseText("namespace N { public class Order { public string Name { get; set; } = \"x\"; } }", parse, path: "O.cs")],
            References(ProjectKind.Contracts), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        CSharpGeneratorDriver.Create([new Generator.RemoteGenerator().AsSourceGenerator()], parseOptions: parse).RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        Assert.Contains(output.SyntaxTrees, t => t.FilePath.EndsWith("ClientDefaults.g.cs"));
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity >= DiagnosticSeverity.Warning);
    }

    // The app that serves pages maps the script: a library and a test project have nothing to fix.
    [Theory]
    [InlineData("build_property.OutputType", "Library")]
    [InlineData("build_property.IsTestProject", "true")]
    public void A_library_or_test_project_isnt_told_to_map_the_script(string property, string value)
    {
        var driver = CSharpGeneratorDriver.Create([new Generator.RemoteGenerator().AsSourceGenerator()], parseOptions: GeneratorTests.ParseOptions, optionsProvider: new BuildProperties(new() { [property] = value }));
        driver.RunGeneratorsAndUpdateCompilation(Compile(Usings + "[ClientOnly] public static partial class Ui { public static void M() { } }", ProjectKind.Server), out _, out var diagnostics);
        Assert.Empty(diagnostics);
    }

    // The helpers compile without a warning where nullable annotations are off, and in a class named by a keyword.
    [Fact]
    public void Helpers_compile_without_nullable_annotations_and_with_a_keyword_name()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "[ClientOnly] public static partial class @class { public static void M(string s = null) { } }", ProjectKind.BlazorWasm, nullable: false), out var output, out _);
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity >= DiagnosticSeverity.Warning && d.Location.SourceTree?.FilePath.EndsWith(".g.cs") == true);
    }

    [Theory]
    [InlineData("(() => { const f = x => { return x }\n return f(3) })()", "3")]
    [InlineData("(() => { let f = function() { return 1 }\nlet h = 2\nreturn f() + h })()", "3")]
    [InlineData("5 .toString()", "5")]
    [InlineData("(() => { if (true) { } \n else { } return [1, { a: 2 }\n].length })()", "2")]
    public void The_minifier_keeps_statements_apart(string js, string result)
    {
        var minifier = typeof(Generator.RemoteGenerator).Assembly.GetType("Blazor.AutoGen.Generator.JsMinifier", throwOnError: true)!;
        Assert.Equal(result, new Engine().Evaluate((string)minifier.GetMethod("Minify")!.Invoke(null, [js])!).ToString());
    }
}
