using System.Globalization;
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
    [InlineData("can't be sent", "public class A1 { public System.Text.StringBuilder? X { get; set; } } public static Task M(A1? a) => Http.PostJson(\"u\", a!);")]
    [InlineData("an arm awaits", "private static async Task<int> F() { await Task.Delay(1); return 1; } public static async Task<int> M(int n) => (n % 2) switch { 0 => await F(), _ => 2 };")]
    [InlineData("pass a comparison", "public class K { } public static void M(List<K> l) => l.Sort();")]
    [InlineData("a lambda keeps an out variable", "public static void M(string s, List<Func<int>> l) { while (int.TryParse(s, out var n)) l.Add(() => n); }")]
    [InlineData("ask for its own type", "public static int M(object o) => o is System.Collections.IList l ? l.Count : 0;")]
    [InlineData("by code of a type's own here", "public readonly struct Mw { public int V { get; init; } public static implicit operator Mw(int v) => new() { V = v }; } private static int Q() { var t = (1, 2); (Mw a, int b) = t; return a.V + b; } public static int M() => Q();")]
    [InlineData("which a script can't change", "public static void M() => System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;")]
    [InlineData("goes in a local first", "private static System.Globalization.CultureInfo Of(bool b) => b ? System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.CurrentCulture; public static string M(bool b, double d) => d.ToString(Of(b));")]
    [InlineData("take it by ref to return", "private static ref readonly int Mx(in int a, in int b) { if (a > b) return ref a; return ref b; } public static int M(int x, int y) => Mx(x, y);")]
    [InlineData("isn't known in a browser", "public static int M(List<int> l) => l.EnsureCapacity(5);")]
    [InlineData("'Ek' implements 'X' explicitly", "public interface IEk { int X { get; set; } } public struct Ek : IEk { int _x; int IEk.X { get => _x; set => _x = value; } } public static int M() { T Mk<T>() where T : IEk, new() => new T { X = 3 }; return ((IEk)Mk<Ek>()).X; }")]
    [InlineData("is an IFormatProvider of its own", "public class Fp : IFormatProvider { public object? GetFormat(Type? t) => null; } public static string M(double d) { IFormatProvider p = new Fp(); return d.ToString(p); }")]
    [InlineData("one the compiler makes up", "public static string M() => new { A = 1 }.GetType().Name;")]
    [InlineData("add a '_ =>' arm", "public static string M(Action k) => k switch { null => \"n\" };")]
    [InlineData("runs the type's operators true, false and &", "public class Tri { public static bool operator true(Tri t) => true; public static bool operator false(Tri t) => false; public static Tri operator &(Tri a, Tri b) => b; } private static int One() => 1; public static string M(Tri a, Tri b) { if (a && b) return \"x\"; return \"y\"; }")]
    [InlineData("which has its own Select", "public class Op<T>(T v) { public T V = v; public Op<U> Select<U>(Func<T, U> f) => new(f(V)); } private static int One() => 1; public static int M() => (from x in new Op<int>(1) select x + 1).V;")]
    [InlineData("Js is for markup", "public static void Del(int id) { } public static string M(List<int> l) => string.Concat(l.Select(i => $\"<button onclick='{Js.Del(i)}'>x</button>\"));")]
    [InlineData("write a lambda: (strA, strB) => string.Compare(strA, strB)", "public static void M(List<string> l) => l.Sort(string.Compare);")]
    [InlineData("with these parameters (another form of it does)", "public static int M() => System.Text.Encoding.UTF8.GetBytes(\"abc\", 0, 1).Length;")]
    [InlineData("holds more than", "public class Rc<T> { public T? V { get; set; } public Rc<Rc<T>>? X { get; set; } } public static async Task M() { await Http.GetJson<Rc<int>>(\"u\"); }")]
    [InlineData("[JsonRequired] and no setter", "public class Rq { [JsonConstructor] public Rq(string a) { A = a; } [JsonRequired] public string A { get; } } public static async Task M() { await Http.GetJson<Rq>(\"u\"); }")]
    [InlineData("test what an object is with 'is'", "public static bool M(Type a, Type b) => a == b;")]
    [InlineData("different dimensions", "public static void M(int[,] a, int[] b) { Array.Copy(a, b, 1); }")]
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
        foreach (var (source, count) in new[] { ("[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"App\")]\n" + types, 3), (types, 0) }) // (its two values, and how records are written)
        {
            var compilation = Compile("", ProjectKind.PlainClient, name: "Types").AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, GeneratorTests.ParseOptions, path: "T.cs"));
            Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
            Assert.Equal(count, output.Assembly.GetTypeByMetadataName("Blazor.AutoGen.Generated.ClientDefaults")?.GetAttributes().Count(a => a.AttributeClass?.Name == "ClientDefaultAttribute") ?? 0);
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

    // x is Color.Red and x is Max are constant patterns, though they're written like type tests.
    [Fact]
    public void Constants_after_is_are_patterns()
    {
        var (js, output) = Run("""
            namespace K
            {
                public enum Co { Red, Green }
                public class Od { public long? N { get; set; } public decimal? D { get; set; } public long L { get; set; } public int I { get; set; } = 4; public Co S { get; set; } = Co.Green; public Od? Next { get; set; } }
                [ClientOnly]
                public static partial class Ops
                {
                    private const int Max = 3; private const string Key = "k"; private const string? Nul = null; private const double Nan = double.NaN;
                    private static int Id(int x) => x;
                    private static double Db(double x) => x;
                    private static string F(Co c, int i, string s, Co? n) =>
                        $"{c is Co.Green}{i is Max}{s is Key}{n is Co.Red}{s is Nul}{Db(double.NaN) is Nan}{Db(3) is Max}{!(c is Co.Red)}{(Id(3) is Max ? 1 : 2)}";
                    public static string Run()
                    {
                        Od o = new Od(), q = new Od();
                        o.N ??= 5; o.D ??= o.I; q.D ??= default; q.N ??= Id(3); q.L = Id(4); q.L = (long)Id(4);
                        return F(Co.Green, 3, "k", null) + F(Co.Red, 2, "j", Co.Red)
                            + $"|{o.N == null}{o.D == null}{q.D == null}{q.N.HasValue}{new Od().N.HasValue}{o.S is Co.Green}{o.Next?.S is Co.Green}";
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "K.Ops");
    }

    // Properties that aren't public: the type's own code reads them, a derived type has another of the same name, the
    // template-method pattern. In one project, and with the types compiled in another.
    [Theory]
    [InlineData("one project")]
    [InlineData("two projects")]
    [InlineData("two projects, live")]
    public void Properties_that_arent_public_work_as_in_dotnet(string layout)
    {
        const string types = """
            namespace T
            {
                public abstract class A { public int Id { get; set; } = 1; protected abstract string Prefix { get; } public virtual string Label => Prefix + Id; }
                public class B : A { protected override string Prefix => "q"; }
                public class Priv { private int Seed { get; set; } = 7; private int Zero { get; set; } public int X { get; set; } = 1; public virtual int Vg => Seed + Zero + X; }
                public class Prot { protected int Seed { get; set; } = 7; protected virtual string P { get; } = "p"; public virtual string S => P + Seed; }
                public class Inner { internal virtual int Q => 3; internal int R { get; set; } = 4; public virtual int Sum => Q + R; }
                public class Ba { private int V { get; set; } = 1; public int R { get; set; } public Ba() { R = V; } }
                public class Gb<K> { private int V { get; set; } = 4; public int G { get; set; } public Gb() { G = V; } }
                public sealed record Gs<K>(K A) { public K C { get; init; } = A; }
                public struct Pair<K, L> { public K X { get; set; } public L Y { get; set; } }
            }
            """;
        const string code = """
            public class D : T.Ba { public int V { get; set; } = 9; }
            public class Gd : T.Gb<int> { public int V { get; set; } = 9; }
            public class Mine : T.Prot { public int Twice { get; set; } public Mine() { Twice = Seed * 2; } }
            [ClientOnly] public static partial class Ui
            {
                public static string M()
                {
                    var p = new T.Pair<int, T.Pair<int, int>> { X = 1, Y = new T.Pair<int, int> { Y = 5 } };
                    return $"{new T.B().Label}|{new T.Priv().Vg}|{new T.Prot().S}|{new T.Inner().Sum}|{new D().V}{new D().R}|{new Gd().V}{new Gd().G}|{new T.Gs<int>(5).C}|{p.Y.Y}|{new Mine().Twice}";
                }
                public static async Task<string> J() => $"{(await Http.GetJson<T.B>("e")).Label}|{(await Http.GetJson<T.Priv>("e")).Vg}|{(await Http.GetJson<T.Gs<int>>("a")).C}";
            }
            """;
        var js = layout == "one project" ? Run(types + code).Engine : Elsewhere(types, code, live: layout.EndsWith("live"));
        js.Execute("responses.e = {}; responses.a = { a: 6 };");
        Assert.Equal("q1|8|p7|7|91|94|5|5|14", Call(js, "BlazorAutoGen['Ui'].M()").AsString());
        Assert.Equal("q1|8|6", Call(js, "BlazorAutoGen['Ui'].J()").AsString());
    }

    // Found by comparing random data types, in one project and compiled in another: objects made inside a recorded one, a
    // base constructor that sets a get-only property an override has its own value of, a base constructor other projects
    // don't see, two types of one name in a chain, ++ on a virtual property by its bare name, an explicit interface
    // property with code, a private property whose initializer can't be translated and nobody here reads.
    [Theory]
    [InlineData("one project")]
    [InlineData("two projects")]
    [InlineData("two projects, live")]
    public void Random_data_types_agree_with_dotnet(string layout)
    {
        const string types = """
            namespace A1 { public class Entity { private string Tag { get; set; } = "base"; public virtual string BaseTag => Tag; } }
            namespace B1 { public class Entity : A1.Entity { private string Tag { get; set; } = "derived"; public virtual string OwnTag => Tag; } }
            namespace T
            {
                public class Node { public virtual string W { get; set; } = "w"; public int Id { get; set; } public Node() { Id = 1; } }
                public class Folder : Node { public override string W { get; set; } = "folder"; public Node Root { get; set; } = new Node(); }
                public class Tree { public virtual Node Root => new Node { Id = 3 }; }
                public class Nk { public virtual string Kind { get; } public Nk() { Kind = "node"; } }
                public class Fk : Nk { public override string Kind { get; } = "folder"; }
                public abstract class Shape { public string Kind { get; set; } = "none"; private protected Shape() { Kind = "shape"; } }
                public class Circle : Shape { public double R { get; set; } }
                public class Doc { [System.Text.Json.Serialization.JsonInclude] internal string Kind { get; set; } = "ab"; public virtual string Label => Kind + "!"; }
                public class Vx { public virtual int Extra { get; set; } public int Q { get; set; } private int Z { get; set; } = 3; public Vx() { Extra++; Extra += 2; Z += 4; Q = Z++; Q += Z; } }
                public interface INamed { string Name { get; set; } }
                public class Ex : INamed { public string Title { get; set; } = "t"; string INamed.Name { get => Title; set => Title = value; } }
                public class Lz { public int A { get; set; } = 2; private Lazy<string> L { get; set; } = new(() => "x"); }
                public class Bse { public int Id { get; set; } }
                public class Dr : Bse { internal bool Dirty { get; set; } }
            }
            """;
        const string code = """
            public class Ak : T.Nk { public override string Kind { get; } = "app"; }
            public class Ac : T.Circle { public int V { get; set; } = 6; }
            [ClientOnly] public static partial class Ui
            {
                public static string M()
                {
                    var f = new T.Folder(); var e = new B1.Entity(); var v = new T.Vx();
                    return $"{f.W}{f.Root.W}{f.Root.Id}{new T.Tree().Root.W}{new T.Tree().Root.Id}|{new T.Fk().Kind}|{new T.Nk().Kind}|{new Ak().Kind}|{new T.Circle().Kind}|{new Ac().Kind}|"
                        + $"{e.BaseTag},{e.OwnTag}|{new T.Doc().Label}|{v.Extra},{v.Q}|{new T.Ex().Title}|{new T.Lz().A}";
                }
                public static async Task<string> J()
                {
                    await Http.PostJson("e", new T.Bse { Id = 3 });
                    return $"{(await Http.GetJson<T.Fk>("e")).Kind}|{(await Http.GetJson<T.Circle>("e")).Kind}|{(await Http.GetJson<Ak>("e")).Kind}|{(await Http.GetJson<T.Folder>("e")).Root.W}|{(await Http.GetJson<T.Lz>("e")).A}";
                }
                // What a library sees of an object: not its private properties.
                public static string Text() => JsObject.Global("JSON").Call<string>("stringify", new B1.Entity());
            }
            """;
        var js = layout == "one project" ? Run(types + code).Engine : Elsewhere(types, code, live: layout.EndsWith("live"));
        js.Execute("responses.e = {};");
        Assert.Equal("folderw1w3|folder|node|app|shape|shape|base,derived|ab!|3,15|t|2", Call(js, "BlazorAutoGen['Ui'].M()").AsString());
        Assert.Equal("folder|shape|app|w|2", Call(js, "BlazorAutoGen['Ui'].J()").AsString());
        Assert.Equal("{\"baseTag\":\"base\",\"ownTag\":\"derived\"}", Call(js, "BlazorAutoGen['Ui'].Text()").AsString());
    }

    // A data type whose initializer makes one that has methods: the object is only data. An initializer that can't be
    // translated says why, in another project too.
    [Theory]
    [InlineData("one project")]
    [InlineData("two projects")]
    [InlineData("two projects, live")]
    public void An_initializer_can_make_a_type_with_methods(string layout)
    {
        const string types = """
            namespace T
            {
                public class Contact { public string Email { get; set; } = "none"; public bool IsValid() => Email.Length > 4; }
                public class Cust { public string Name { get; set; } = ""; public Contact Contact { get; set; } = new(); }
                public class Odd { public int A { get; set; } = System.Environment.ProcessId; }
            }
            """;
        const string code = "[ClientOnly] public static partial class Ui { public static async Task<string> M() { var c = await Http.GetJson<T.Cust>(\"c\"); return c.Name + c.Contact.Email; } }";
        var js = layout == "one project" ? Run(types + code).Engine : Elsewhere(types, code, live: layout.EndsWith("live"));
        js.Execute("responses.c = { name: 'x' };");
        Assert.Equal("xnone", Call(js, "BlazorAutoGen['Ui'].M()").AsString());

        Driver().RunGeneratorsAndUpdateCompilation(Compile(types, ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
        using var image = new MemoryStream();
        Assert.True(compiled.Emit(image).Success);
        var odd = Usings + "[ClientOnly] public static partial class Ui { public static async Task<int> M() => (await Http.GetJson<T.Odd>(\"c\")).A; }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(odd, ProjectKind.BlazorWasm, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains("ProcessId"));
    }

    // The limit on constructors run is for one object, not for the class.
    [Fact]
    public void Many_objects_in_one_class_are_fine()
    {
        var makes = string.Concat(Enumerable.Repeat("n += new N().Id; ", 600));
        var (js, _) = Run("public class N { public int Id { get; set; } public N() { Id = 1; } } [ClientOnly] public static partial class Ui { public static int M() { var n = 0; " + makes + "return n; } }");
        Assert.Equal(600, Call(js, "BlazorAutoGen['Ui'].M()").AsNumber());
    }

    // An internal property the code sees keeps what it's given and its initializer; JSON doesn't have it.
    [Fact]
    public void Internal_properties_are_kept_and_not_sent()
    {
        var (js, _) = Run("""
            public class I1 { internal int X { get; set; } internal bool B { get; set; } = true; public int Y { get; set; } }
            [ClientOnly] public static partial class Ui
            {
                public static async Task<string> M() { var a = new I1 { X = 5, Y = 2 }; await Http.PostJson("e", a); var b = await Http.GetJson<I1>("e"); return $"{a.X}{a.B}{b.X}{b.B}{b.Y}"; }
            }
            """);
        js.Execute("responses.e = { x: 3, y: 4 };");
        Assert.Equal("5True0True4", Call(js, "BlazorAutoGen['Ui'].M()").AsString());
        Assert.Equal("{\"y\":2}", js.Evaluate("requests[0].init.body").AsString());
    }

    // Another project's members that are in its JSON and not public don't show in its metadata: a build error, not lost.
    [Theory]
    [InlineData("[System.Text.Json.Serialization.JsonInclude] public int Z { get; private set; } = 5;")]
    [InlineData("[System.Text.Json.Serialization.JsonInclude] internal int Z { get; set; }")]
    [InlineData("[System.Text.Json.Serialization.JsonInclude] internal int Z;")]
    public void Json_members_another_project_hides_fail_the_build(string member)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile("public class Q { " + member + " public int A { get; set; } }", ProjectKind.PlainClient, name: "Types"), out var compiled, out _);
        using var image = new MemoryStream();
        Assert.True(compiled.Emit(image).Success);
        var app = Usings + "[ClientOnly] public static partial class Ui { public static async Task<int> M() => (await Http.GetJson<Q>(\"u\")).A; }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(app, ProjectKind.BlazorWasm, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032");
    }

    // What overflowed the compiler's stack in projects with data types, [ClientOnly] or not: a virtual getter that makes
    // an object with the same getter, types that make each other in theirs, and a very long expression.
    [Theory]
    [InlineData("public record Money(int A) { public virtual Money Neg => new Money(-A); }")]
    [InlineData("public class S { public virtual S? Flip => null; } public class L : S { public override S Flip => new R(); } public class R : S { public override S Flip => new L(); }")]
    [InlineData("public class N { public int X { get; set; } public virtual Func<N> Copy => () => new N { X = X }; }")]
    [InlineData("LONG")]
    public void Data_types_never_overflow_the_compiler(string types)
    {
        if (types == "LONG") types = "public class T { static string F() => \"\"; public string S { get; set; } = \"a\"" + string.Concat(Enumerable.Repeat(" + F() + \"b\"", 1500)) + "; }";
        IReadOnlyList<Diagnostic>? found = null;
        var recorded = false;
        var thread = new Thread(() =>
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile(types, ProjectKind.PlainClient), out var output, out var diagnostics);
            found = diagnostics.ToList();
            recorded = output.SyntaxTrees.Any(t => t.FilePath.EndsWith("ClientDefaults.g.cs"));
        }, 1024 * 1024); // the size of a compiler's worker thread
        thread.Start();
        thread.Join();
        Assert.Empty(found!);
        Assert.True(recorded);
    }

    // Found by comparing random programs: a constructor's argument runs though the initializer replaces its value, a null
    // record in 'with' throws, a null char? cast to a narrow nullable stays null.
    [Fact]
    public void Random_programs_agree_with_dotnet()
    {
        var (js, output) = Run("""
            namespace F
            {
                public record Rec(int Id, string Name);
                public record Rx(int Id, int B = 3);
                public class K { }
                [ClientOnly]
                public static partial class Ops
                {
                    private static Rec? None() => null;
                    private static char? Ch(char? c) => c;
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return e.Message; } }
                    private static string Kind(K? k) => k switch { null => "none", not null => "some" };
                    public static string Run()
                    {
                        var i = 0;
                        string N() { i++; return "n"; }
                        var r = new Rec(1, N()) { Name = "q" };
                        var x = new Rx(i++, i++) { B = i };
                        int? no = null;
                        return string.Join("\n", new List<string>
                        {
                            r.Name + i, $"{x.Id} {x.B} {i}",
                            M(() => (new Rec(1, "" + no!.Value) { Name = "z" }).Name),
                            M(() => "made " + (None()! with { Id = 3 }).Id),
                            $"{(byte?)Ch(null) == null}{(short?)Ch(null) == null}{(sbyte?)Ch('\u00ff')}{(byte?)Ch('\u0141')}",
                            Kind(null) + Kind(new K()),
                        });
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "F.Ops");
    }

    // Italian and Spanish write 1234,5 and 1.234.567,5: the separator shows only in a longer number.
    [Fact]
    public void Numbers_parse_in_languages_that_dont_group_four_digits()
    {
        var (js, _) = Run("[ClientOnly] public static partial class Ui { public static string P(string s) { try { return double.Parse(s).ToString(System.Globalization.CultureInfo.InvariantCulture); } catch (Exception e) { return \"bad\"; } } }");
        js.Execute("""
            globalThis.sep = '.';
            globalThis.Intl = { NumberFormat: function () { return {
                formatToParts: x => [{ type: 'minusSign', value: '-' }, { type: 'integer', value: '1' }, ...(Math.abs(x) >= 10000 ? [{ type: 'group', value: sep }, { type: 'integer', value: '234' }] : []),
                                     { type: 'decimal', value: ',' }, { type: 'fraction', value: '5' }],
                format: x => Number.isNaN(x) ? 'NaN' : x === Infinity ? '∞' : String(x) }; } };
            """);
        Assert.Equal("1234.56|1500|bad", js.Evaluate("['1.234,56', '1.500', '1,5,5'].map(BlazorAutoGen['Ui'].P).join('|')").AsString());
    }

    // .NET takes a typed space for a no-break group separator among the digits, not after the sign.
    [Fact]
    public void A_space_after_the_sign_isnt_a_group_separator()
    {
        var (js, _) = Run("[ClientOnly] public static partial class Ui { public static string P(string s) { try { return double.Parse(s).ToString(System.Globalization.CultureInfo.InvariantCulture); } catch (Exception e) { return \"bad\"; } } }");
        js.Execute("""
            globalThis.Intl = { NumberFormat: function () { return {
                formatToParts: x => [{ type: 'integer', value: '1' }, { type: 'group', value: '\u202f' }, { type: 'decimal', value: ',' }],
                format: x => Number.isNaN(x) ? 'NaN' : x === Infinity ? '∞' : String(x) }; } };
            """);
        Assert.Equal("bad|bad|1234.5|-1234", js.Evaluate("['- 1', '+ 5', '1 234,5', '-1 234'].map(BlazorAutoGen['Ui'].P).join('|')").AsString());
    }

    // An onError that is async and fails: its error and the method's are both logged, and no promise is left rejected.
    [Fact]
    public void An_async_onError_that_fails_is_reported()
    {
        var (js, _) = Run("[ClientOnly] public static partial class Ui { public static void Bad() => throw new Exception(\"first\"); }");
        js.Execute("BlazorAutoGen.onError = async () => { throw new Error('second'); }; BlazorAutoGen.$run('Ui', 'Bad');");
        Assert.Equal("Error: second|[ClientOnly] Ui.Bad failed: Error: first", js.Evaluate("logged.join('|')").AsString());
        js.Execute("logged.length = 0; BlazorAutoGen.onError = async () => { }; BlazorAutoGen.$run('Ui', 'Bad');");
        Assert.Equal(0, js.Evaluate("logged.length").AsNumber());
    }

    // An app's own template that writes a placeholder twice runs what it stands for once.
    [Fact]
    public void A_placeholder_written_twice_is_evaluated_once()
    {
        var (js, _) = Run("""
            [BrowserType] public class Sz { [JsTemplate("{this}.w * {this}.h")] public int Area() => 0; [JsTemplate("({this}.w + {this}.h)")] public int Half => 0; }
            public static class My { [JsTemplate("({0} + '|' + {0} + {1})")] public static string Twice(string s, int n) => ""; }
            [ClientOnly] public static partial class Ui
            {
                private static string Nx(List<string> l) { l.Add("n"); return "n" + l.Count; }
                private static Sz G(List<string> l) { l.Add("g"); return JsObject.Global("size").As<Sz>(); }
                public static string M() { var l = new List<string>(); Sz? none = null; return My.Twice(Nx(l), 4) + G(l).Area() + G(l).Half + l.Count + (none?.Area() == null); }
            }
            """);
        js.Execute("globalThis.size = { w: 2, h: 3 };");
        Assert.Equal("n1|n14653True", Call(js, "BlazorAutoGen['Ui'].M()").AsString());
    }

    // Math.Round, List.Remove and Sort (.NET's own steps: it isn't stable, and ties end up in its order), CompareTo and
    // ordinal comparisons, against .NET.
    [Fact]
    public void Rounding_sorting_and_comparing_are_dotnets()
    {
        var (js, output) = Run("""
            namespace N1 {
            public class It { public int K { get; set; } public int Id { get; set; } public string? N { get; set; } public double D { get; set; } }
            public enum Co { A = 3, B = 1 }
            [ClientOnly] public static partial class Ops {
             static List<It> Make(int n, int keys, uint seed) { var l = new List<It>(); var x = seed; for (var i = 0; i < n; i++) { x = x * 1664525u + 1013904223u; l.Add(new It { K = (int)(x >> 8) % keys, Id = i, N = "n" + (int)(x >> 10) % 7 }); } return l; }
             static string Ids(List<It> l) { var s = ""; foreach (var i in l) s += i.Id + ","; return s; }
             static string M(Func<string> f) { try { return f(); } catch (Exception e) { return e.Message; } }
             public static string SortTies() { var r = ""; foreach (var n in new[] { 0, 1, 2, 3, 4, 15, 16, 17, 18, 33, 64, 100, 257, 1000 }) foreach (var k in new[] { 1, 2, 5, 50 }) { var l = Make(n, k, (uint)(n * 31 + k)); l.Sort((a, b) => a.K.CompareTo(b.K)); r += Ids(l) + ";"; l.Sort((a, b) => b.K - a.K); r += Ids(l) + ";"; } return r; }
             public static string SortHeap() { var l = new List<It>(); for (var i = 0; i < 600; i++) l.Add(new It { K = i % 2 == 0 ? i : 600 - i, Id = i }); l.Sort((a, b) => a.K.CompareTo(b.K)); var r = Ids(l); l.Sort((a, b) => 0); r += Ids(l); return r; }
             public static string SortBad() { var r = ""; for (var n = 2; n < 60; n += 3) { var l = Make(n, 9, 5); var m = n; r += M(() => { l.Sort((a, b) => m % 2 == 0 ? 1 : -1); return Ids(l); }) + "|"; } return r; }
             public static string SortThrow() { var l = Make(5, 3, 1); var r = M(() => { l.Sort((a, b) => throw new Exception("x")); return ""; }); r += M(() => { l.Sort((Comparison<It>)null!); return ""; }); var one = new List<It> { new It() }; one.Sort((a, b) => throw new Exception("y")); return r + one.Count; }
             public static string SortPlain() { var a = new List<double> { 3, double.NaN, -1, 1e9, double.NegativeInfinity, 0.5, double.NaN }; a.Sort(); var b = new List<int?> { 3, null, -1, null, 7 }; b.Sort(); var c = new List<char> { 'b', 'A', 'z', 'é' }; c.Sort(); var d = new List<bool> { true, false, true }; d.Sort(); var e = new List<Co> { Co.A, Co.B }; e.Sort(); var f = new List<float> { 2.5f, 0.1f }; f.Sort(); var g = new List<byte> { 9, 1 }; g.Sort(); return string.Join(",", a) + string.Join(",", b) + string.Join(",", c) + string.Join(",", d) + (int)e[0] + string.Join(",", f) + string.Join(",", g); }
             public static string SortText() { var l = new List<string?> { "b", "a", null, "B", "ab", "", "é", "Z", "10", "9" }; l.Sort(string.CompareOrdinal); var r = string.Join(",", l); l.Sort((x, y) => string.Compare(x, y, StringComparison.OrdinalIgnoreCase)); return r + "|" + string.Join(",", l); }
             public static string SortForeach() { var l = new List<int> { 3, 1 }; return M(() => { foreach (var x in l) l.Sort(); return "no"; }); }
             public static string Cmp() { var r = ""; string?[] s = { null, "", "a", "b", "ab", "A", "abc", "é", "aB" }; foreach (var a in s) foreach (var b in s) r += string.CompareOrdinal(a, b) + "/" + string.Compare(a, b, StringComparison.Ordinal) + "/" + string.Compare(a, b, StringComparison.OrdinalIgnoreCase) + ","; double[] d = { double.NaN, 0, -0.0, 1, double.PositiveInfinity }; foreach (var a in d) foreach (var b in d) r += a.CompareTo(b); byte p = 200, q = 3; sbyte t = -5; short u = -300; ushort v = 65000; r += p.CompareTo(q) + "," + t.CompareTo((sbyte)100) + "," + u.CompareTo((short)5) + "," + v.CompareTo((ushort)1) + "," + 'c'.CompareTo('a') + true.CompareTo(false) + false.CompareTo(false) + 5u.CompareTo(4000000000u) + 1.5f.CompareTo(0.1f) + int.MinValue.CompareTo(5); return r; }
             public static string Rem() { var l = new List<string?> { "a", "b", null, "a" }; var r = $"{l.Remove("a")}{l.Remove("x")}{l.Remove(null)}{l.Count}{string.Join(",", l)}"; var d = new List<double> { 1, double.NaN }; r += d.Remove(double.NaN) + "" + d.Count; var o = new It(); var li = new List<It> { new It(), o }; r += li.Remove(o) + "" + li.Remove(o); List<int>? none = null; r += none?.Remove(1); var z = new List<int> { 1, 2 }; r += M(() => { foreach (var x in z) z.Remove(9); return "ok"; }) + M(() => { foreach (var x in z) z.Remove(1); return "ok"; }); return r; }
             static double F(double x) => x;
             public static string Rnd() { var r = ""; double[] v = { 0, -0.0, 0.5, 1.5, 2.5, -0.5, -1.5, -2.5, 0.49999999999999994, -0.49999999999999994, 2.675, 1.005, 1.115, 123456.785, 1e15 + 0.5, 4503599627370497.5, 9007199254740993.0, 1e16, 1e300, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0.1, 0.05, 0.15, 0.25, 0.35, -7.45, 1e-20, -1e-20 }; foreach (var x in v) { r += Math.Round(x) + " "; for (var d = 0; d <= 15; d += 1) r += Math.Round(x, d) + " " + Math.Round(x, d, MidpointRounding.AwayFromZero) + " "; r += Math.Round(x, MidpointRounding.AwayFromZero) + " " + Math.Round(x, MidpointRounding.ToZero) + " " + Math.Round(x, MidpointRounding.ToNegativeInfinity) + " " + Math.Round(x, 1, MidpointRounding.ToPositiveInfinity) + " " + Math.Round(x, MidpointRounding.ToPositiveInfinity) + ";"; } return r; }
             public static string Rnd2() { var r = ""; var x = 77u; for (var i = 0; i < 3000; i++) { x = x * 1664525u + 1013904223u; var v = (x / 1000.0 - 1e6) / F(i % 5 + 1); r += Math.Round(v, i % 6) + " " + Math.Round(v, i % 4, MidpointRounding.AwayFromZero) + " " + Math.Round((int)(x % 1000) / 8.0, 2) + " "; } return r; }
             public static string RndErr() => M(() => Math.Round(F(1.5), 16) + "") + M(() => Math.Round(F(1.5), -1) + "") + Math.Round(F(2.5f)) + Math.Round(1.25, mode: MidpointRounding.AwayFromZero, digits: 1);
             public static string Run() => SortTies() + "\n" + SortHeap() + "\n" + SortBad() + "\n" + SortThrow() + "\n" + SortPlain() + "\n" + SortText() + "\n" + SortForeach() + "\n" + Cmp() + "\n" + Rem() + "\n" + Rnd() + "\n" + Rnd2() + "\n" + RndErr();
            }
            }
            """);
        SameInvariantly(js, output, "N1.Ops");
    }

    // (Jint has no Intl, so its numbers are the invariant culture's.)
    private static void SameInvariantly(Engine js, Compilation output, string type)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try { SameAsDotnet(js, output, type); }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }

    // int.TryParse and double.TryParse, whose out variable lives where C#'s does.
    [Fact]
    public void TryParse_sets_its_variable_where_csharp_declares_it()
    {
        var (js, output) = Run("""
            namespace N2 {
            [ClientOnly] public static partial class Ops {
             static string S(string? s) { if (int.TryParse(s, out var n)) return "i" + n; if (double.TryParse(s, System.Globalization.NumberFormatInfo.InvariantInfo, out var d)) return "d" + d + n; return "no" + n + d; }
             static int Bl(string s) => int.TryParse(s, out var n) ? n : -1;
             public static string A() { var r = ""; foreach (var s in new[] { "5", " -7 ", "1.5", "x", "", null, "99999999999", "+3", "1,000", "1e3", "NaN", "2147483647", "-2147483648", "2147483648", "1e999" }) r += S(s) + "|"; return r + Bl("4") + Bl("q"); }
             public static string B() { int k = 7; var ok = int.TryParse("bad", out k); var r = $"{ok}{k}"; if (!int.TryParse("12", out int m)) return "f"; r += m; r += int.TryParse("3", out _); r += int.TryParse("z", out var _); return r; }
             public static string C() { var r = ""; for (var i = 0; i < 2; i++) { if (i == 5) r += "x"; else if (int.TryParse("4" + i, out var q)) r += q; if (i == 6) r += "y"; else if (int.TryParse("5" + i, out var q)) r += q; } var t = new List<string> { "1", "2", "a", "3" }; var j = 0; while (int.TryParse(t[j], out var w)) { r += w; j++; } while (j < 1 && int.TryParse(t[j], out var w)) j++; do j--; while (j > 0 && int.TryParse(t[j], out var w)); for (var z = 0; int.TryParse(t[z], out var y); z++) r += y; return r + j; }
             public static string D() { Func<string, int> f = s => int.TryParse(s, out var n) ? n : -2; Func<string, string> g = s => { return int.TryParse(s, out var n) ? "n" + n : "none"; }; int Lf(string s) => int.TryParse(s, out var v) ? v * 2 : 0; var fs = new List<Func<int>>(); foreach (var s in new[] { "1", "2" }) { if (int.TryParse(s, out var c)) fs.Add(() => c); } var r = ""; foreach (var h in fs) r += h(); return $"{f("5")}{f("q")}{g("8")}{g("q")}{Lf("21")}" + r; }
             public static string E() { var r = ""; for (var i = 0; i < 3; i++) switch (i) { case 0: if (int.TryParse("9", out var a)) r += a; break; case 1: int.TryParse("8", out a); r += a; break; default: switch (int.TryParse("6", out var b) ? b : 0) { case 6: r += "six" + b; break; } break; } return r; }
             static int Par(string s, int d) { int.TryParse(s, out d); return d; }
             public static string F() { var x = Par("5", 1) + "" + Par("e", 1); string? text = "31"; var total = 0; var add = int.TryParse(text, out var v) && v > 30; if (add) total += v; int.TryParse(total + "1", out total); return x + add + total + (int.TryParse("7", out var u) && int.TryParse(u + "7", out var u2) ? u2 : 0); }
             public static async Task<string> G() { async Task<string> T(string s) { await Task.Delay(1); return s; } if (int.TryParse(await T("44"), out var n)) return "a" + n; return "b"; }
             public static string Run() => A() + "\n" + B() + "\n" + C() + "\n" + D() + "\n" + E() + "\n" + F();
            }
            }
            """);
        SameInvariantly(js, output, "N2.Ops");
        Assert.Equal("a44", Call(js, "BlazorAutoGen['N2.Ops'].G()").AsString());
    }

    // Each arm of a switch expression has an n of its own; a constructor written twice declares its out variables twice; a
    // struct's comparison gets copies. (The script is strict: an undeclared name throws.)
    [Fact]
    public void Out_variables_are_declared_wherever_their_code_is_written()
    {
        var (js, output) = Run("""
            namespace N4
            {
                public class K { public int V { get; set; } public string L { get; set; } = ""; public K(string s) { if (int.TryParse(s, out var n)) V = n; else V = -1; foreach (var c in new[] { "1", "x" }) if (int.TryParse(c, out var q)) L += q; switch (V) { case 6: if (int.TryParse("8", out var z)) L += z; break; default: int.TryParse("9", out z); L += z; break; } } }
                public class K1 : K { public K1(string s) : base(s) { } }
                public class K2 : K { public K2(string s) : base(s) { int.TryParse(s + "0", out var n); L += n; } }
                public class E1 { public int V { get; set; } public E1(string s) => V = int.TryParse(s, out var n) ? n : 7; }
                public abstract class Gb { public abstract int G { get; } }
                public class Gd : Gb { public string S { get; set; } = "4"; public override int G { get { return int.TryParse(S, out var n) ? n : 0; } } }
                public struct Pt { public int X { get; set; } }
                [ClientOnly]
                public static partial class Ops
                {
                    private static bool Valid(string kind, string v) => kind switch { "qty" => int.TryParse(v, out var n) && n > 0, "price" => double.TryParse(v, out var n) && n >= 0, _ => true };
                    public static string Run()
                    {
                        var r = $"{Valid("qty", "3")}{Valid("qty", "0")}{Valid("price", "0.5")}{Valid("price", "x")}{Valid("z", "x")}";
                        var k = "a";
                        var u = k switch { "a" => int.TryParse("5", out var n) ? n : 0, _ => int.TryParse("6", out var n) ? n : 1 };
                        var w = k switch { "b" => int.TryParse("5", out var n) ? n : 0, _ => int.TryParse("6", out var n) ? n : 1 };
                        r += u + "" + w + new K("5").V + new K("6").V + new K("6").L + new K1("q").V + new K2("7").L + new K1("8").L + new E1("3").V + new E1("z").V + new Gd().G + new Gd { S = "12" }.G;
                        var l = new List<Pt> { new() { X = -3 }, new() { X = 1 }, new() { X = -2 } };
                        l.Sort((a, b) => { if (a.X < 0) a.X = -a.X; if (b.X < 0) b.X = -b.X; return a.X.CompareTo(b.X); });
                        foreach (var p in l) r += p.X;
                        var fs = new List<Func<int>>();
                        for (var ok = int.TryParse("4", out var first); ok; ok = false) fs.Add(() => first);
                        var m = 5;
                        int H(string t) { if (m > 1) return m; else if (int.TryParse(t, out var m)) return m; return 0; }
                        return r + fs[0]() + H("3") + string.Compare("\uFF21", "\U0001F600", StringComparison.OrdinalIgnoreCase) + string.CompareOrdinal("abc", "abcd") + string.CompareOrdinal("", "\0");
                    }
                }
            }
            """);
        SameInvariantly(js, output, "N4.Ops");
    }

    // Anyone can read the script: a private property's value that nothing there reads isn't in it.
    [Fact]
    public void An_unread_private_value_isnt_in_the_script()
    {
        var (js, output) = Run("""
            public class Acc { public string Name { get; set; } = "n"; private string Key { get; set; } = "SECRET"; private int Seed { get; set; } = 7; public virtual int Next => Seed + 1; public bool Is(string s) => s == Key; }
            public class Plain { public string Name { get; set; } = "p"; private string Key { get; set; } = "SECRET"; }
            [ClientOnly] public static partial class Ui { public static async Task<string> M() => (await Http.GetJson<Acc>("a")).Next + new Plain().Name; }
            """);
        Assert.DoesNotContain("SECRET", Bundle(output));
        js.Execute("responses.a = {};");
        Assert.Equal("8p", Call(js, "BlazorAutoGen['Ui'].M()").AsString());
    }

    // Hot Reload restarts the app for a changed attribute of the assembly or a changed constant, not for a type's
    // attributes and a property's body: what the generator writes for data types and scripts is only the latter.
    [Fact]
    public void What_changes_with_the_code_can_be_hot_reloaded()
    {
        var (_, output) = Run("public class D { public int N { get; set; } = 5; } [ClientOnly] public static partial class Ui { public static int M() => new D().N; }");
        var generated = output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".g.cs")).ToList();
        Assert.All(generated.Where(t => !t.FilePath.EndsWith("Server.g.cs")), t => Assert.DoesNotContain("[assembly:", t.ToString()));
        var scripts = output.GetTypeByMetadataName("BlazorAutoGenScripts")!;
        Assert.Empty(scripts.GetMembers().OfType<IFieldSymbol>());
        Assert.Single(output.Assembly.GetTypeByMetadataName("Blazor.AutoGen.Generated.ClientScripts")!.GetAttributes(), a => a.AttributeClass?.Name == "ClientScriptAttribute");
        Assert.Contains(output.Assembly.GetTypeByMetadataName("Blazor.AutoGen.Generated.ClientDefaults")!.GetAttributes(), a => a.AttributeClass?.Name == "ClientDefaultAttribute");
    }

    // A data type of a project that doesn't use the package, or uses an older one: what making it does isn't known, which is
    // said. One that uses it says so even when it has nothing to record.
    [Theory]
    [InlineData(false, "public class D { public int N { get; set; } = 5; }", 1)]
    [InlineData(true, "public class D { public int N { get; set; } = 5; }", 0)]
    [InlineData(true, "public class D { public int N { get; set; } }", 0)]
    public void Types_of_a_project_without_the_package_are_a_warning(bool usesPackage, string types, int warnings)
    {
        Compilation library = Compile(types, ProjectKind.PlainClient, name: "Shared");
        if (usesPackage) Driver().RunGeneratorsAndUpdateCompilation(library, out library, out _);
        using var image = new MemoryStream();
        Assert.True(library.Emit(image).Success);
        var app = Usings + "[ClientOnly] public static partial class Ui { public static int M() => new D().N + new D().N; public static async Task<int> R() => (await Http.GetJson<D>(\"u\")).N; }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(app, ProjectKind.BlazorWasm, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out var output, out var diagnostics);
        Assert.Equal(warnings, diagnostics.Count(d => d.Id == "BAG035" && d.GetMessage().Contains("'Shared'")));
        Assert.Equal(warnings, diagnostics.Length);
        Assert.Contains(output.GetTypeByMetadataName("Blazor.AutoGen.Generated.ClientScripts")!.GetAttributes(), a => a.AttributeClass?.Name == "ClientScriptAttribute"); // still translated
    }

    // A listener is removed by the handler it was added with: a method's name from any method, a lambda through its variable.
    [Fact]
    public void Event_listeners_are_removed_by_the_same_handler()
    {
        var (js, _) = Run("""
            [ClientOnly] public static partial class Ui
            {
                public static void OnKey(Event e) => Console.WriteLine("key");
                public static void Add(Element el) => el.AddEventListener("keydown", OnKey);
                public static void Remove(Element el) => el.RemoveEventListener("keydown", Ui.OnKey);
                private static async Task<int> Refresh() { await Task.Delay(1); Console.WriteLine("refreshed"); return 1; }
                public static void Later(Element el) { el.AddEventListener("x", e => _ = Refresh()); Window.SetTimeout(() => _ = Refresh(), 5); }
                public static void Once(Element el)
                {
                    Action<Event> h = e => Console.WriteLine("lambda");
                    void Local(Event e) => Console.WriteLine("local");
                    el.AddEventListener("click", h);
                    el.AddEventListener("click", Local);
                    el.Fire();
                    el.RemoveEventListener("click", h);
                    el.RemoveEventListener("click", Local);
                    el.RemoveEventListener("click", e => Console.WriteLine("lambda")); // another handler: removes nothing
                    Dom.GetById("none")?.RemoveEventListener("click", h);
                }
            }
            public static class Fake { [JsTemplate("{this}.fire()")] public static void Fire(this Element el) { } }
            """);
        js.Execute("""
            globalThis.el = { on: [], addEventListener(t, f) { if (!this.on.some(x => x[0] === t && x[1] === f)) this.on.push([t, f]); },
                removeEventListener(t, f) { this.on = this.on.filter(x => !(x[0] === t && x[1] === f)); }, fire() { for (const x of [...this.on]) x[1]({}); } };
            const U = BlazorAutoGen['Ui'];
            U.Add(el); U.Add(el); el.fire(); U.Remove(el); el.fire(); U.Once(el); el.fire();
            """);
        Assert.Equal("key|lambda|local", js.Evaluate("logged.join('|')").AsString());
        Call(js, "(BlazorAutoGen['Ui'].Later(el), el.fire(), el.on.length = 0, new Promise(r => setTimeout(() => setTimeout(r, 0), 0)))");
        Assert.Equal("key|lambda|local|refreshed|refreshed", js.Evaluate("logged.join('|')").AsString());
        Assert.Equal(0, js.Evaluate("el.on.length").AsNumber());
    }

    // A server app's data types are used from their source: no records, nor their cost on each edit. A server library's are.
    [Theory]
    [InlineData("Exe", false)]
    [InlineData("Library", true)]
    public void A_server_app_doesnt_record_its_data_types(string outputType, bool records)
    {
        var driver = CSharpGeneratorDriver.Create([new Generator.RemoteGenerator().AsSourceGenerator()], parseOptions: GeneratorTests.ParseOptions, optionsProvider: new BuildProperties(new() { ["build_property.OutputType"] = outputType }));
        driver.RunGeneratorsAndUpdateCompilation(Compile(Usings + "public class D { public int N { get; set; } = 5; } [ClientOnly] public static partial class Ui { public static int M() => new D().N; }", ProjectKind.Server), out var output, out var diagnostics);
        Assert.Equal(records, output.SyntaxTrees.Any(t => t.FilePath.EndsWith("ClientDefaults.g.cs")));
        Assert.DoesNotContain(diagnostics, d => d.Id == "BAG035" || d.Severity == DiagnosticSeverity.Error);
        var js = new Engine();
        js.Execute(FakeBrowser);
        js.Execute(Bundle(output));
        Assert.Equal(5, Call(js, "BlazorAutoGen['Ui'].M()").AsNumber());
    }

    // A script served by another project can't be hot reloaded: a constant that changes with it makes the app restart.
    [Theory]
    [InlineData(ProjectKind.BlazorWasm, true)]
    [InlineData(ProjectKind.Server, false)]
    public void An_edit_to_another_projects_script_restarts_the_app(ProjectKind kind, bool restarts)
    {
        string? Version(int n)
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "[ClientOnly] public static partial class Ui { public static int M() => " + n + "; }", kind), out var output, out _);
            return output.GetTypeByMetadataName("Blazor.AutoGen.Generated.ClientScripts")!.GetMembers("Version").OfType<IFieldSymbol>().SingleOrDefault()?.ConstantValue as string;
        }
        Assert.Equal(restarts, Version(1) is not null);
        if (restarts) Assert.NotEqual(Version(1), Version(2));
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

    // An edit in a method's body doesn't translate the project's data types again (which took 0.2 s with 200 of them); any
    // other edit does, and either way the records are those of a generator that starts afresh.
    [Theory]
    [InlineData("var q = 1;", "var q = 2; Other();", true)]
    [InlineData("=> 5;", "=> 6 + 1;", true)]
    [InlineData("var q = 1;", "\n#nullable disable\nvar q = 1;", false)]
    [InlineData("N { get; set; } = 1;", "N { get; set; } = 2;", false)]
    [InlineData("S = \"a\";", "S = \"b\";", false)]
    [InlineData("Max = 3", "Max = 4", false)]
    [InlineData("return \"k\";", "return \"kk\";", false)]
    [InlineData("public int Expr() =>", "public long Expr() =>", false)]
    [InlineData("class Data", "class Data2", false)]
    [InlineData("class Later", "internal class Hidden { } public class Later", false)]
    public void Only_edits_outside_method_bodies_translate_the_data_types_again(string text, string edit, bool kept)
    {
        const string code = """
            public static class Defaults { public const int Max = 3; }
            public class Data
            {
                public void Other() { var q = 1; }
                public int N { get; set; } = 1;
                public int M { get; set; } = Defaults.Max;
                public string S { get; set; }
                public virtual string K { get { return "k"; } }
                public int Expr() => 5;
                public Data() { S = "a"; }
            }
            public class Later { public string T { get; set; } = "t"; }
            """;
        var options = GeneratorTests.ParseOptions;
        var compilation = Compile("public class Unedited { public int U { get; set; } = 7; }", ProjectKind.PlainClient).AddSyntaxTrees(CSharpSyntaxTree.ParseText(code, options, path: "Data.cs"));
        var driver = Driver().RunGenerators(compilation);
        Assert.Contains(text, code);
        var edited = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees.Last(), CSharpSyntaxTree.ParseText(code.Replace(text, edit), options, path: "Data.cs"));
        // (Twice: the second edit is compared with the input that was kept.)
        foreach (var next in new[] { edited, edited.ReplaceSyntaxTree(edited.SyntaxTrees.Last(), CSharpSyntaxTree.ParseText(code.Replace(text, edit).Replace("= 7", "= 8"), options, path: "Data.cs")) })
        {
            driver = driver.RunGenerators(next);
            var run = driver.GetRunResult().Results[0];
            if (next == edited)
                Assert.Equal(kept, run.TrackedSteps["ClientDefaults"].SelectMany(s => s.Outputs).All(o => o.Reason == IncrementalStepRunReason.Cached));
            string Records(GeneratorDriver d) => d.GetRunResult().Results[0].GeneratedSources.Single(g => g.HintName.EndsWith("ClientDefaults.g.cs")).SourceText.ToString();
            Assert.Equal(Records(Driver().RunGenerators(next)), Records(driver));
        }
    }

    // Text cut in the middle of a surrogate pair, compared ignoring case as .NET compares it (by code point); and ∞ and NaN
    // parsed with a no-break space around them.
    [Fact]
    public void Half_a_pair_compares_and_infinity_parses_as_in_dotnet()
    {
        string[] texts = ["\ud83d", "\ud83d\ude00", "\ud83dA", "\ud83d\uffff", "Z\ud83d", "z\ud83d\ude00b", "a", ""];
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Ops
            {
                public static int Compare(string a, string b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                public static string Parse(string s) => double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var d) + "," + d.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            """);
        foreach (var a in texts)
            foreach (var b in texts)
                Assert.Equal(string.Compare(a, b, StringComparison.OrdinalIgnoreCase), Call(js, $"BlazorAutoGen['Ops'].Compare({Escaped(a)}, {Escaped(b)})").AsNumber());
        foreach (var s in new[] { "\u00a0Infinity ", " -Infinity\u00a0", "NaN\u2003", "- Infinity", "Infinity x", "\u00a05" })
            Assert.Equal(double.TryParse(s, CultureInfo.InvariantCulture, out var d) + "," + d.ToString(CultureInfo.InvariantCulture), Call(js, $"BlazorAutoGen['Ops'].Parse({Escaped(s)})").AsString());

        static string Escaped(string s) => "'" + string.Concat(s.Select(c => "\\u" + ((int)c).ToString("x4"))) + "'";
    }

    // What a user tries first gives the errors it should, and no others: a static field (whose constructor the compiler
    // writes), and forms of a supported member that aren't.
    [Theory]
    [InlineData("public static string X(double d) => d.ToString(\"D\");", "is for integers")]
    [InlineData("public static string X(int d) => d.ToString(\"C\");", "doesn't say its currency")]
    [InlineData("public static bool X(string s) => double.TryParse(s, System.Globalization.NumberStyles.AllowExponent, System.Globalization.CultureInfo.InvariantCulture, out var d);", "reads the style its own TryParse")]
    [InlineData("private class Cart : List<int> { } public static int X() => new Cart().Count;", "'Cart' derives from .NET's 'System.Collections.Generic.List<int>', which isn't supported; keep one in a field instead")]
    [InlineData("private class H { public int[] C { get; } = new int[3]; } public static int X() => new H { C = { [1] = 5 } }.C[1];", "set it after making the object")]
    [InlineData("public static bool X() { Type t = typeof(int); return true; }", "compare it (x.GetType() == typeof(T)) or use its name: typeof(T).Name")]
    [InlineData("private class En { int _i = -1; readonly int[] _d = { 1 }; public En GetEnumerator() => this; public bool MoveNext() => ++_i < 1; public ref int Current => ref _d[_i]; } public static void X() { foreach (ref var v in new En()) v++; }", "goes through a span here")]
    public void An_unsupported_member_is_one_clear_error(string code, string message)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "[ClientOnly] public static partial class Ui { " + code + " }", ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(message, Assert.Single(diagnostics).GetMessage());
    }

    // While its only [ClientOnly] class has errors, App.razor's BlazorAutoGenScripts.Src still compiles: the errors shown are the class's.
    [Fact]
    public void A_class_with_errors_doesnt_break_the_script_tag()
    {
        const string app = "public static class App { public static string Tag => BlazorAutoGenScripts.Src; } ";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + app + "[ClientOnly] public static partial class Ui { public static string M() => System.Environment.MachineName; }", ProjectKind.Server), out var output, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032");
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        // (An app without such classes gets no such type.)
        Driver().RunGeneratorsAndUpdateCompilation(Compile("public class Other { }", ProjectKind.Server), out var none, out _);
        Assert.Null(none.GetTypeByMetadataName("BlazorAutoGenScripts"));
    }

    // An app and a library it references as a DLL, each a file (or more) of C# with its own compiler options.
    private static (Compilation Output, List<string> Refused) TwoProjects(string[] library, string app, bool checks = false)
    {
        var one = (CSharpCompilation)Compile(library[0], ProjectKind.PlainClient, name: "Library");
        one = one.AddSyntaxTrees(library.Skip(1).Select((s, i) => CSharpSyntaxTree.ParseText(s, (CSharpParseOptions)one.SyntaxTrees[0].Options, path: "More" + i + ".cs")));
        if (checks) one = one.WithOptions(one.Options.WithOverflowChecks(true));
        Driver().RunGeneratorsAndUpdateCompilation(one, out var compiled, out _);
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + app, ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())]), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Id == "CS8785"); // (the generator threw)
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        return (output, diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.GetMessage()).ToList());
    }

    private static string App(string body) => "[ClientOnly] public static partial class Ui { public static string Run() { " + body + " } }";

    [Theory]
    [InlineData("checked arithmetic", "public static class A { public static int F(int a) => a + 1; public static int G(int a) => unchecked(a + 1); public static byte B(int a) => (byte)a; public static double D(double a) => a + 1; }",
        "var s = \"\" + A.G(int.MaxValue) + A.D(1.5); try { s += A.F(int.MaxValue); } catch (OverflowException) { s += \"ovf\"; } try { s += A.B(300); } catch (OverflowException) { s += \"ovf\"; } return s;", "-21474836482.5ovfovf", true)]
    [InlineData("usings in a namespace", "namespace N { using T = System.Text.StringBuilder; public static class A { public static string F() => new T(\"a\").Append(1).ToString(); } }", "return N.A.F();", "a1", false)]
    [InlineData("only constants", "internal static class K { internal const int Max = 7; internal static readonly string Name = \"n\"; } public static class A { public static string F() => K.Max + K.Name; }", "return A.F();", "7n", false)]
    [InlineData("a static of another's", "public static class A { public static string V { get; set; } = \"v\"; public static string F() => V; }", "A.V = \"w\"; return A.F();", "w", false)]
    public void Another_projects_code_runs_as_it_was_compiled(string what, string library, string body, string expected, bool checks)
    {
        var (output, refused) = TwoProjects([library], App(body), checks);
        Assert.True(refused.Count == 0, what + ": " + string.Join("\n", refused));
        if (InNode(Bundle(output), "Ui") is { } text) Assert.Equal(expected, text);
    }

    // C# never mixes these up: each project sees its own. A script made of both would.
    [Theory]
    [InlineData("'Guard', and another project here has a type of that name", "internal static class Guard { internal static int Pos(this int x) => x < 0 ? 0 : x; } public static class A { public static int F(int x) => x.Pos(); }",
        "internal static class Guard { internal static int Pos(this int x) => x < 0 ? -100 : x; } ", "return \"\" + A.F(-1) + (-1).Pos();")]
    [InlineData("has an overload internal to 'Library'", "public static class A { public static string F(object x) => \"o\"; internal static string F(string x) => \"s\"; }", "", "return A.F(\"x\");")]
    [InlineData("nothing in the browser sets 'A.V'", "public static class A { public static string V { get; set; } = \"v\"; public static string F() => V; }", "", "return A.F();")]
    [InlineData("'System.IO.File.Delete' has no JavaScript equivalent", "public static class A { public static string F(string x) { System.IO.File.Delete(x); return x; } }", "", "return A.F(\"x\");")]
    public void Another_projects_code_that_would_be_another_here_is_refused(string reason, string library, string types, string body)
    {
        var (_, refused) = TwoProjects([library], types + App(body));
        Assert.Contains(refused, r => r.Contains(reason));
    }

    // A library's script tells apart the types its project knows. The app that serves it makes it again with its own; what can't be
    // translated with those is an error, at the type that's the reason. A class only the server uses is no reason.
    [Theory]
    [InlineData("D.Same(new Own())", "public class Own : Solo { public override bool Equals(object? o) => o is Own; public override int GetHashCode() => 1; }", "'Library' doesn't know 'Own', which its script would take for another type, and with it the class can't be translated: 'l.Distinct()': a type deriving from 'Solo' defines Equals")]
    [InlineData("D.Same(new Solo())", "public class Own : Solo { public override bool Equals(object? o) => o is Own; public override int GetHashCode() => 1; }", null)]
    [InlineData("D.Tx(new Own())", "public class Own : Solo { public override string Tx() => \"own\"; } public class Files : Solo { public override string Tx() => System.IO.File.ReadAllText(\"a\"); }", null)]
    public void A_librarys_script_is_made_again_for_the_apps_types(string call, string types, string? reason)
    {
        var (_, refused) = TwoProjects(["using System.Linq; " + Usings + "public class Solo { public virtual string Tx() => \"solo\"; } [ClientOnly] public static partial class D { static int _n; public static string Tx(Solo b) => b.Tx() + ++_n; public static string Same(Solo b) { var l = new List<Solo> { b, b }; return \"\" + l.Distinct().Count(); } }"],
            types + App("return " + call + ";"));
        if (reason is null) Assert.Empty(refused);
        else Assert.Contains(refused, r => r.Contains(reason));
    }

    // Its declaration has no code: the attribute is all there is. (Here with one, which these compilers need.)
    [Fact]
    public void Generated_regular_expressions_can_be_properties()
    {
        const string types = "public static class Rx { [System.Text.RegularExpressions.GeneratedRegex(\"^b+$\", System.Text.RegularExpressions.RegexOptions.IgnoreCase)] public static System.Text.RegularExpressions.Regex Bs => null!; } ";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types + App("return \"\" + Rx.Bs.IsMatch(\"bB\") + Rx.Bs.IsMatch(\"a\");"), ProjectKind.Server), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        if (InNode(Bundle(output), "Ui") is { } text) Assert.Equal("TrueFalse", text);
    }

    // Followed for 200 types, each name nested one deeper: enough to overflow the stack of a compiler's thread that had
    // little left, which ends the process. (Here a small one, so that it always would.)
    [Theory]
    [InlineData("await Http.GetJson<Rc<int>>(\"u\");")]
    [InlineData("await Http.PostJson<int>(\"u\", new Rc<int>());")]
    [InlineData("System.Text.Json.JsonSerializer.Serialize(new Rc<int>());")]
    [InlineData("System.Text.Json.JsonSerializer.Deserialize<Rc<int>>(\"{}\");")]
    public void A_generic_type_that_never_ends_is_an_error_on_a_small_stack(string code)
    {
        var compilation = Compile(Usings + "public class Rc<T> { public T? V { get; set; } public Rc<Rc<T>>? X { get; set; } } [ClientOnly] public static partial class Ui { public static async Task M() { await Task.CompletedTask; " + code + " } }", ProjectKind.Server);
        IReadOnlyList<Diagnostic> diagnostics = [];
        var thread = new Thread(() => { Driver().RunGeneratorsAndUpdateCompilation(compilation, out _, out var found); diagnostics = found; }, 384 * 1024);
        thread.Start();
        thread.Join();
        Assert.Contains(diagnostics, d => d.Severity == DiagnosticSeverity.Error && (d.GetMessage().Contains("never ends") || d.GetMessage().Contains("nested too deeply")));
    }

    // What a project without a [ClientOnly] class records of its types, in characters.
    private static int Recorded(string code, bool compiles = true)
    {
        var compilation = Compile(Usings + "using System.Linq; " + code, ProjectKind.PlainClient, name: "Xa");
        var run = Driver().RunGenerators(compilation).GetRunResult();
        Assert.All(run.Results, r => Assert.Null(r.Exception));
        Assert.Equal(compiles, !compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error));
        return run.GeneratedTrees.Sum(t => t.Length);
    }

    // Properties computed from each other were written out in each other: twice as much for each one more.
    [Theory]
    [InlineData("public decimal P{0} => P{1} > 0 ? P{1} * 1.1m : 0;")]
    [InlineData("public decimal P{0} => P{1} + P{1} + (P{1} > 3 ? P{1} : 1);")]
    [InlineData("public virtual decimal P{0} => P{1} - P{1};")]
    public void Properties_computed_from_each_other_dont_grow_a_library(string each) =>
        Assert.InRange(Recorded("public class X { public decimal P0 { get; set; } " + string.Join(" ", Enumerable.Range(1, 24).Select(i => each.Replace("{0}", "" + i).Replace("{1}", "" + (i - 1)))) + " }"), 1, 60_000);

    // Took the compiler down, instead of its error; or, of types that make larger ones of themselves, with none.
    [Theory]
    [InlineData("public struct A { public A Next; } public class B { public A V; public A W { get; set; } = new A(); }")]
    [InlineData("public struct A { public B Next; } public struct B { public A Next; public int N => 1; } public class C { public A V; public (int, B) W; }")]
    [InlineData("public record struct A(int Q, (int, A) R) { public A W => this; }")]
    [InlineData("public struct A<T> { public A<A<T>> Next; } public class C { public A<int> V; }")]
    [InlineData("public class A<T>(int n) { public A<A<T>> P { get; set; } = new A<A<T>>(); public int N => n; } public class C { public A<int> V = new A<int>(); }")]
    [InlineData("public class A<T> { public A<B> P { get; set; } = new A<B>(); public class B { } } public class R { public A<int> X { get; set; } = new(); }", true)]
    [InlineData("public class C<T> { private C<C<T>> p = new C<C<T>>(); public T V => p.V.V; } public class I { public C<int> X { get; set; } = new(); }", true)]
    [InlineData("public class C { public int N { get { return F(1, 3); int F<T>(T x, int n) => n == 0 ? 0 : F(new List<T>(), n - 1) + F(new T[1], n - 1) + F((x, 1), n - 1); } } }", true)]
    public void Types_without_end_dont_crash_the_compiler(string types, bool compiles = false) => Assert.InRange(Recorded(types, compiles), 0, 60_000);

    private static MetadataReference Dll(string name, string code)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + code, ProjectKind.PlainClient, name: name), out var compiled, out _);
        using var image = new MemoryStream();
        var emitted = compiled.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static (string? Text, List<string> Refused) With(string types, string body, params MetadataReference[] libraries)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + types + App(body), ProjectKind.Server, extra: libraries), out var output, out var diagnostics);
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var refused = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.GetMessage()).ToList();
        return (refused.Count == 0 ? InNode(Bundle(output), "Ui") : null, refused);
    }

    private static void Gives(string expected, (string? Text, List<string> Refused) got)
    {
        Assert.True(got.Refused.Count == 0, string.Join("\n", got.Refused));
        if (got.Text is not null) Assert.Equal(expected, got.Text);
    }

    // A file linked into two projects is one code, whichever project's copy is translated.
    [Fact]
    public void A_file_two_projects_compile_is_both_projects()
    {
        const string shared = "namespace Shared { internal static class Guard { public static int Ok(int x) => x + 1; public static int Up(this int x) => x + 2; } } ";
        Gives("7", With("", "return \"\" + (new Bm().Go(1) + new Am().Go(1));", Dll("Xa", "using Shared; " + shared + "public class Am { public int Go(int x) => Shared.Guard.Ok(x); }"), Dll("Xb", "using Shared; " + shared + "public class Bm { public int Go(int x) => Guard.Ok(x) + x.Up(); }")));
    }

    // The error goes when the app's own type gets another name, though the library is the same reference.
    [Fact]
    public void A_clash_is_the_compilations_not_the_librarys()
    {
        var library = Dll("Xb", "internal static class Guard { public static int Ok(int x) => x + 1; } public class Bm { public int Go(int x) => Guard.Ok(x); }");
        const string body = "return \"\" + new Bm().Go(1);";
        Assert.Contains(With("internal static class Guard { public static int Ok(int x) => x - 1; } ", body, library).Refused, r => r.Contains("rename one"));
        Gives("2", With("internal static class Guard2 { public static int Ok(int x) => x - 1; } ", body, library));
    }

    // Another thing of a clashing type's name, or of its extension method's, is none of it.
    [Fact]
    public void Only_what_names_a_clashing_type_clashes()
    {
        var one = Dll("Xa", "internal enum Status { A } internal static class Ext { public static string Join(this IEnumerable<string> x) => \"a\"; }");
        var two = Dll("Xb", """
            internal enum Status { B, C } internal static class Ext { public static string Join(this IEnumerable<string> x) => "b"; public static string Add(this string x) => x; }
            public class Bm { public int Status { get; set; } = 3; public string Go(List<string> l) { l.Add("z"); return string.Join(",", l) + Status; } }
            """);
        Gives("a,z3", With("", "return new Bm().Go([\"a\"]);", one, two));
    }

    // Two projects' extension methods, each internal: C# sees one in each project.
    [Fact]
    public void Extension_methods_the_script_cant_tell_apart_are_refused_as_such()
    {
        var one = Dll("Xa", "internal static class ExtA { public static string Up(this string x) => x + \"1\"; } public class Am { public string Go(string x) => x.Up(); }");
        var two = Dll("Xb", "internal static class ExtB { public static string Up(this string x) => x + \"2\"; } public class Bm { public string Go(string x) => x.Up(); }");
        var refused = string.Join("\n", With("", "return new Bm().Go(\"b\");", one, two).Refused);
        Assert.True(refused.Contains("two projects here have a 'Up' this could be ('ExtA' and 'ExtB')"), refused);
    }

    // An error in another project's code is at the call that asks for it, not at an argument of it.
    [Fact]
    public void A_class_here_is_equal_as_its_base_in_another_project_says() =>
        Gives("True1", With("public class Aa : Ent { } ", "return new Aa { Id = 1 }.Equals(new Aa { Id = 1 }) + \"\" + new HashSet<Aa> { new Aa { Id = 1 }, new Aa { Id = 1 } }.Count;",
            Dll("Xa", "public abstract class Ent { public int Id { get; set; } public override bool Equals(object? x) => x is Ent e && e.Id == Id; public override int GetHashCode() => Id; }")));

    // What can't run in the browser of another project's class is no reason to refuse the rest: only its use throws.
    [Fact]
    public void A_dispose_that_cant_run_here_is_no_reason_to_refuse_the_object() =>
        Gives("1'Un.Dispose' can't", With("", "var u = new Un(); object o = u; var log = \"\" + u.N; try { (o as IDisposable)?.Dispose(); } catch (NotSupportedException e) { log += e.Message.Substring(0, 18); } return log;",
            Dll("Xa", "public class Un : IDisposable { public int N { get; set; } = 1; public void Dispose() { System.IO.File.Delete(\"x\"); } }")));

    // Nothing of what was tried stays: a static it counts in, another object it ends.
    [Theory]
    [InlineData("static int _closed; public int A = 1; public void Dispose() { _closed++; System.IO.File.Delete(\"x\"); }")]
    [InlineData("public int A = 1; public void Dispose() { using (IDisposable x = new In1()) { } System.IO.File.Delete(\"x\"); }")]
    public void A_dispose_that_cant_run_here_leaves_the_rest_as_it_is(string members) =>
        Gives("23", With("", "var c = new Conn(); return c.M1() + \"\" + c.M2();",
            Dll("Xa", "public class In1 : IDisposable { public void Dispose() { } } public class Conn : IDisposable { " + members + " public int M1() => A + 1; public int M2() => A + 2; }")));

    // A field nothing reads is made all the same, with .NET's types its class needs; and what it asked for is there for others.
    [Theory]
    [InlineData("p1", "var p = new Page(); using (var t = new Timer1()) { } return p.Name + Timer1.Ended;")]
    [InlineData("p1", "var p = new Page(); IDisposable t = new Timer1(); t.Dispose(); return p.Name + Timer1.Ended;")]
    [InlineData("p1", "var p = new Page(); return p.Name + Timer1.Made;")]
    [InlineData("2", "new Twice(); new Twice(); return \"\" + Hits.N;")]
    [InlineData("12n", "var a = new Panel(); var b = new Leaf(); IDisposable d = b; d.Dispose(); return b.V + Node.S;")] // (Panel makes a Node, whose Dispose asks for Leaf's, which makes a Panel)
    public void An_unread_field_is_made_with_what_its_class_needs(string expected, string body) => Gives(expected, With("", body, Dll("Xa", """
        public class Timer1 : IDisposable { public static int Made, Ended; int _d; public Timer1() { Made++; } public void Dispose() { if (System.Threading.Interlocked.Exchange(ref _d, 1) == 0) Ended++; } }
        public class Page { readonly Timer1 _t = new(); public string Name = "p"; }
        public class Hits { public static int N; public Hits() { System.Threading.Interlocked.Increment(ref N); } }
        public class Twice { readonly Hits _h = new(); }
        public class Node : IDisposable { public static string S = ""; protected virtual void End() { S += "n"; } public void Dispose() => End(); }
        public class Panel { public readonly Node N = new Node(); public int W = 2; }
        public class Leaf : Node { public int V = 1; readonly Panel _p = new Panel(); protected override void End() { S += _p.W; base.End(); } }
        """)));

    // (It was null in the browser, without a word.)
    [Fact]
    public void Another_projects_field_that_cant_be_made_is_refused_where_its_read()
    {
        var lib = Dll("Xa", "public class Lib { public string A = \"a\"; public readonly string Bad = System.IO.File.ReadAllText(\"x\"); }");
        Gives("a", With("", "return new Lib().A;", lib));
        Assert.Contains(With("", "return new Lib().Bad;", lib).Refused, r => r.Contains("'Lib.Bad' has an initializer that can't run in the browser") && r.Contains("ReadAllText"));
    }

    // The field that can't be made is named, not one that depends on T.
    [Fact]
    public void Another_projects_generic_type_says_which_field_cant_be_made() =>
        Assert.Contains(With("", "return new Ord<int> { N = 2 }.H;", Dll("Xa", "public class Ord<T> { public T N = default!; public T[] A = new T[1]; public string H = System.IO.File.ReadAllText(\"x\"); }")).Refused,
            r => r.Contains("'Ord.H' has an initializer that can't run in the browser") && r.Contains("ReadAllText"));

    // Types with a property that makes one of more, or of its own the other way round: recorded for other projects, T stood for what has a T in
    // it, which took the compiler down, or all the memory there is, in projects without a [ClientOnly] class too.
    [Theory]
    [InlineData("class X<T> { public T V; public X(T v) { V = v; } public X<(int, T)> N => new((1, V)); }")]
    [InlineData("class X<T> { public T V = default!; public X<(int, T)> N => new() { V = (1, V) }; }")]
    [InlineData("class X<T>(IEnumerable<T> s) { public readonly List<T> B = s.ToList(); public X<(int I, T V)> N => new(B.Select((x, i) => (i, x))); }")]
    [InlineData("class X<T> { public T[] B = new T[1]; public X<(T, T)> N => new(); public X<(T, T, T, T)> F => new(); }")]
    [InlineData("class X<T> { public T V = default!; public virtual X<(T, T, T, T)> N => new() { V = (V, V, V, V) }; }")]
    [InlineData("class X<A, B>(A a, B b) { public A V = a; public B W = b; public X<B, A> N => new(W, V); public X<A, (A, B)> F => new(V, (V, W)); }")]
    [InlineData("class X<T> { public class In<U> { public U W = default!; public T Z = default!; public X<(T, U)>.In<(U, T)> N => new() { W = (W, Z) }; } }")]
    public void Types_that_make_larger_ones_of_themselves_build(string type) => Assert.NotNull(Dll("Xa", "using System.Linq; public " + type));

    [Fact]
    public void Another_projects_code_is_refused_at_its_call() =>
        Assert.Contains(With("", "var name = \"n\"; return U.Get(17, name);", Dll("Xa", "public static class U { public static string Get(int a, string b) => System.IO.File.ReadAllText(b + a); }")).Refused, r => r.StartsWith("'U.Get(17, name)' can't run in the browser"));

    // Why another project's type can't be used, not that it wasn't recorded or depends on what it's used with.
    [Theory]
    [InlineData("return new H<int>().V + \"\";", "public class H<T> { public T V { get; set; } = System.Activator.CreateInstance<T>(); }", "'System.Activator.CreateInstance' has no JavaScript equivalent")]
    [InlineData("return new H().Show;", "file static class Txt { public static string Clean(string s) => s.Trim(); } public class H { public string Show => Txt.Clean(\" a \"); }", "make that class internal")]
    [InlineData("return new H().Show();", "file static class Txt { public static string Clean(string s) => s.Trim(); } public class H { public string Show() => Txt.Clean(\" a \"); }", "make that class internal")]
    [InlineData("return new H<int>().Name;", "file static class Txt { public static string Clean(string s) => s.Trim(); } public class H<T> { public T? V { get; set; } public string Name { get; set; } = Txt.Clean(\" a \"); }", "make that class internal")]
    public void Refusals_of_another_projects_type_say_why(string body, string library, string expected)
    {
        var refused = With("", body, Dll("Xw", library)).Refused;
        Assert.Contains(refused, r => r.Contains(expected));
        Assert.DoesNotContain(refused, r => r.Contains("it depends on the types") || r.Contains("didn't record its code"));
    }

    // .NET runs a static constructor when the type is first used in any way, the script when a static field is read: one that changes
    // something else can't be told to have run.
    [Theory]
    [InlineData("var p = new Plug(); return Reg.All.Count + \"\";", "public class Plug { static Plug() { Reg.All.Add(1); } }")]
    [InlineData("return Plug.Twice(3) + Reg.All.Count + \"\";", "public static class Plug { static Plug() => Reg.Mode = \"p\"; public static int Twice(int x) => x * 2; }")]
    [InlineData("return Plug.N + Reg.All.Count + \"\";", "public class Plug { static Plug() { Fill(); } static void Fill() { Reg.All[0]++; } public static int N => 4; }")]
    [InlineData("return new Derived().V + Reg.Mode;", "public class Plug { static Plug() { Reg.Add(3); } } public class Derived : Plug { public int V { get; set; } = 1; }")]
    [InlineData("return System.Text.Json.JsonSerializer.Deserialize<Plug>(\"{}\")!.V + Reg.Mode;", "public class Plug { static Plug() { Reg.Mode += \"p\"; } public int V { get; set; } }")]
    public void A_static_constructor_that_changes_something_else_is_refused(string body, string plug)
    {
        var types = "public static class Reg { public static readonly List<int> All = [1]; public static string Mode { get; set; } = \"a\"; public static void Add(int x) => All.Add(x); } " + plug;
        foreach (var refused in new[] { With(types, body).Refused, With("", body, Dll("Xc", types)).Refused })
            Assert.Contains(refused, r => r.Contains("has a static constructor that changes 'Reg."));
    }

    // What a generic factory in another [ClientOnly] class makes.
    [Theory]
    [InlineData("var s = \"\"; foreach (var b in new List<IBox> { new Box<string>(\"a\"), D.Five(), D.Six(), D.Five().Wrap() }) s += b.Show(); return s;", "BaB5B6B1")]
    [InlineData("return D.Five().Show() + D.Six().Show();", "B5B6")]
    public void Objects_generic_code_elsewhere_makes_are_known_here(string body, string expected) => Gives(expected, With("""
        public interface IBox { string Show(); IBox Wrap(); }
        public class Box<T>(T v) : IBox { public string Show() => "B" + v; public IBox Wrap() => new Box<int>(1); }
        public static class Fac { public static IBox Of<T>(T x) => new Box<T>(x); }
        [ClientOnly] public static partial class D { public static IBox Make<T>(T x) where T : notnull => new Box<T>(x); public static IBox Five() => Make(5); public static IBox Six() => Fac.Of(6m); }

        """, body));

    // An object nothing makes with new X<T>: JSON does, new T(), default(T).
    [Theory]
    [InlineData("return D.Show(Fac.Mk<Msg<int>>());", "msg of 0")]
    [InlineData("return D.Name(default(Sx<int>)) + D.Name((new Sx<bool>[1])[0]);", "sx0sxFalse")]
    [InlineData("return D.Name(new Pg<string>().First());", "sx")]
    [InlineData("return \"\" + Al.Tst.Is(new Msg<int>()) + Al.Tst.Is(5);", "TrueFalse")]
    public void Objects_no_new_makes_are_known_in_other_classes(string body, string expected) => Gives(expected, With("""
        public abstract class Msg { public string Id { get; set; } = ""; public virtual string Tx() => "msg " + Id; }
        public class Msg<T> : Msg { public T Body { get; set; } = default!; public override string Tx() => "msg of " + Body; }
        public interface IB { string N(); } public class Plain : IB { public string N() => "p"; }
        public struct Sx<T> : IB { public T V { get; set; } public string N() => "sx" + V; }
        public class Pg<T> { public List<Sx<T>> Items { get; set; } = new(); public Sx<T> First() => System.Linq.Enumerable.FirstOrDefault(Items); }
        public static class Fac { public static T Mk<T>() where T : new() => new T(); }
        namespace Al { using Mg = Msg<int>; public static class Tst { public static bool Is(object o) => o is Mg; } }
        [ClientOnly] public static partial class D { public static string Show(Msg b) => b.Tx(); public static string Name(IB b) => b.N(); }

        """, body));

    // Translating takes seconds with much code: an edit inside a method that no script can depend on doesn't start it, and any other
    // gives what a build from scratch does.
    [Fact]
    public void An_edit_out_of_the_browsers_reach_keeps_the_scripts()
    {
        var files = new Dictionary<string, string>
        {
            ["Ui.cs"] = "namespace App; [ClientOnly] public static partial class Ui { public static string Run(int x) => new Dto { X = x }.Text() + x.Twice() + new Shop().First().Show() + System.Text.Json.JsonSerializer.Serialize(new Dto(), Json.O) + Page.Limit + More() + All(new()); public static int All(List<Lib.Animal> l) { var n = 0; foreach (var a in l) n += a.Legs(); return n; } public static async Task<string> Ask(IApi a) { try { return await a.Get(); } catch (Gone e) { return e.Message; } } }",
            ["Ui2.cs"] = "namespace App; public static partial class Ui { private static int More() { return 50; } }",
            ["Dog.cs"] = "namespace App; public class Dog : Lib.Animal { public override int Legs() { return 40; } }",
            ["Dto.cs"] = "namespace App; public class Dto { public int X { get; set; } public string Text() { return \"d\" + X; } }",
            ["Ext.cs"] = "namespace App; public static class Ext { public static int Twice(this int x) { return x * 2; } }",
            ["Shape.cs"] = "namespace App; public interface IShape { string Show(); } public class Shop { public IShape First() { return Make.One(); } }",
            ["Make.cs"] = "namespace App; public static class Make { public static IShape One() { return new Box(); } }",
            ["Box.cs"] = "namespace App; public class Box : IShape { public string Show() { return \"box\"; } }",
            ["Json.cs"] = "namespace App; public static class Json { public static readonly System.Text.Json.JsonSerializerOptions O = new() { WriteIndented = true }; }",
            ["Api.cs"] = "namespace App; [Remote] public interface IApi { Task<string> Get(); } [RemoteException] public class Gone(string m) : Exception(m);",
            ["Page.cs"] = "namespace App; public static class Page { public const int Limit = 3; }",
            ["Service.cs"] = "namespace App; public class Service : IApi { public Task<string> Get() { return Task.FromResult(\"s\"); } }",
            ["Other.cs"] = "namespace App; public class Other { public int N() { var a = 1; return a; } public string Js() => Ui.Js.Run(1); private int _n = 1; }",
        };
        var compilation = Compile("", ProjectKind.Server, extra: [Compile("namespace Lib; public abstract class Animal { public abstract int Legs(); }", ProjectKind.Server).ToMetadataReference()]);
        SyntaxTree Tree(string name, string text) => CSharpSyntaxTree.ParseText("using System; using System.IO; using System.Collections.Generic; using System.Threading.Tasks; using Blazor.AutoGen; " + text, (CSharpParseOptions)compilation.SyntaxTrees[0].Options, name);
        compilation = compilation.AddSyntaxTrees(files.Select(f => Tree(f.Key, f.Value)).ToList());
        var driver = Driver().RunGenerators(compilation);
        Assert.DoesNotContain(driver.GetRunResult().Diagnostics.Concat(compilation.AddSyntaxTrees(driver.GetRunResult().GeneratedTrees).GetDiagnostics()), d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains(driver.GetRunResult().GeneratedTrees, t => t.ToString().Contains("box"));
        foreach (var (file, from, to, kept) in new[]
        {
            ("Other.cs", "var a = 1;", "var a = 2; /* more */", true),
            ("Other.cs", "Ui.Js.Run(1)", "Ui.Js.Run(2)", true),
            ("Other.cs", "_n = 1", "_n = 2", true),
            ("Other.cs", "/* first */", "", true),
            ("Service.cs", "\"s\"", "\"t\"", true),
            ("Other.cs", "private int _n", "private long _n", false),
            ("Other.cs", "var a = 2;", "var a = 2; Json.O.WriteIndented = false;", false),
            ("Ui.cs", "+ x.Twice()", "+ 1 + x.Twice()", false),
            ("Dto.cs", "\"d\"", "\"e\"", false),
            ("Ext.cs", "x * 2", "x * 3", false),
            ("Box.cs", "\"box\"", "\"bag\"", false),
            ("Make.cs", "new Box()", "(new Box())", false),
            ("Page.cs", "Limit = 3", "Limit = 4", false),
            ("Ui2.cs", "50", "51", false),
            ("Dog.cs", "40", "File.ReadAllText(\"legs\").Length", false),
            ("Dog.cs", "File.ReadAllText(\"legs\").Length", "41", false),
            ("Other.cs", "var a = 2;", "var a = (object)this is Dto ? 1 : 2;", false),
            ("Service.cs", "\"t\"", "\"u\"", true),
        })
        {
            files[file] = files[file].Contains(from) ? files[file].Replace(from, to) : from + files[file];
            compilation = compilation.ReplaceSyntaxTree(compilation.SyntaxTrees.Single(t => t.FilePath == file), Tree(file, files[file]));
            driver = driver.RunGenerators(compilation);
            var again = Driver().RunGenerators(compilation).GetRunResult();
            var run = driver.GetRunResult();
            Assert.Equal(again.GeneratedTrees.Select(t => t.ToString()), run.GeneratedTrees.Select(t => t.ToString()));
            Assert.Equal(again.Diagnostics.Select(d => d.ToString()), run.Diagnostics.Select(d => d.ToString()));
            Assert.True(kept == run.Results[0].TrackedSteps["ClientOnlyRead"].SelectMany(s => s.Outputs).All(o => o.Reason == IncrementalStepRunReason.Cached), $"{file}: {from} -> {to}");
        }
    }

    // using Json = JsonSerializerOptions: what sets one can't be told by names, so every edit counts.
    [Fact]
    public void An_edit_counts_where_the_options_type_has_another_name()
    {
        const string Head = "using System.Text.Json; using JO = System.Text.Json.JsonSerializerOptions; using Blazor.AutoGen; ";
        var compilation = Compile(Head + "public static class Opt { public static readonly JO Web = new(JsonSerializerDefaults.Web); } [ClientOnly] public static partial class Ui { public static string M(int x) => JsonSerializer.Serialize(x, Opt.Web); }", ProjectKind.Server);
        SyntaxTree Other(string body) => CSharpSyntaxTree.ParseText("public class Other { public void N() { " + body + " } }", (CSharpParseOptions)compilation.SyntaxTrees[0].Options, "Other.cs");
        var driver = Driver().RunGenerators(compilation.AddSyntaxTrees(Other("")));
        Assert.DoesNotContain(driver.GetRunResult().Diagnostics, d => d.Id == "BAG032");
        Assert.Contains(driver.RunGenerators(compilation.AddSyntaxTrees(Other("Opt.Web.WriteIndented = true;"))).GetRunResult().Diagnostics, d => d.Id == "BAG032");
    }

    // A type whose methods make more types of it (Grow<A, B> a Grow<B, List<A>>...) is written for those the calls make.
    [Fact]
    public void Generic_types_without_an_end_stay_small()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "public interface INode { string Show(); } public class Grow<A, B>(A a, B b) : INode { public string Show() => a + \"/\" + b; public INode Next() => new Grow<B, List<A>>(b, new List<A> { a }); public INode Swap() => new Grow<List<B>, A>(new List<B> { b }, a); public INode Two() => new Grow<A[], B>(new[] { a }, b); } [ClientOnly] public static partial class Ui { public static string M() { INode g = new Grow<int, string>(1, \"a\"); return g.Show(); } }", ProjectKind.BlazorWasm), out var output, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.InRange(output.SyntaxTrees.Last().ToString().Length, 1, 40_000); // (written for all there could be, 800 KB)
    }

    // A library whose types have nothing that runs when they're made has recorded that.
    [Fact]
    public void A_library_with_nothing_to_record_gives_no_warning()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "namespace L; public abstract class Msg { public virtual string Tx() => \"msg\"; }", ProjectKind.BlazorWasm), out var library, out _);
        using var dll = new MemoryStream();
        Assert.True(library.Emit(dll).Success);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "public class Mine : L.Msg { public override string Tx() => \"mine\"; } [ClientOnly] public static partial class Ui { public static string M() { L.Msg m = new Mine(); return m.Tx(); } }", ProjectKind.BlazorWasm, extra: [MetadataReference.CreateFromImage(dll.ToArray())]), out _, out var diagnostics);
        Assert.Empty(diagnostics);
    }

    // Twenty records, each holding three of the next ones: each one's text and key are written once, not once per way to it.
    [Theory]
    [InlineData("return new R0().ToString();")]
    [InlineData("return new R0() == new R0() ? \"\" : \"x\";")]
    [InlineData("return \"\" + new Dictionary<R0, int>().Count;")]
    public void Linked_records_are_written_once(string body)
    {
        int Written(int count)
        {
            var records = string.Concat(Enumerable.Range(0, count).Select(i =>
                $"public record R{i} {{ public int V {{ get; set; }} {string.Concat(Enumerable.Range(i + 1, 3).Where(k => k < count).Select(k => $"public R{k}? L{k} {{ get; set; }} "))}}} "));
            Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + records + App(body), ProjectKind.BlazorWasm), out var made, out var diagnostics);
            Assert.Empty(diagnostics);
            return made.SyntaxTrees.Skip(1).Sum(t => t.Length);
        }

        var (small, large) = (Written(10), Written(20));
        Assert.True(large < small + 20_000, $"{small} characters for 10 records, {large} for 20");
    }

    // An edit translates only the class it's in, and gives what a build from scratch does.
    [Fact]
    public void An_edit_keeps_the_scripts_of_other_classes()
    {
        static string Code(string name, int n) => $"[ClientOnly] public static partial class {name} {{ public static int M(int x) => x + {n}; public static string D(int y) => new DateTime(y, 1, 1).ToString(\"d\"); }}";
        var compilation = Compile(Code("One", 1), ProjectKind.BlazorWasm);
        SyntaxTree Tree(string name, int n) => CSharpSyntaxTree.ParseText(Usings + "using System; using Blazor.AutoGen; " + Code(name, n), (CSharpParseOptions)compilation.SyntaxTrees[0].Options, name + ".cs");
        var second = Tree("Two", 2);
        compilation = compilation.AddSyntaxTrees(second);
        var driver = Driver().RunGenerators(compilation);
        Assert.Empty(driver.GetRunResult().Diagnostics);

        compilation = compilation.ReplaceSyntaxTree(second, Tree("Two", 3));
        driver = driver.RunGenerators(compilation);
        var reasons = driver.GetRunResult().Results[0].TrackedSteps["ClientOnlyRead"].SelectMany(s => s.Outputs).Select(o => o.Reason).ToList();
        Assert.Single(reasons, r => r == IncrementalStepRunReason.Modified);
        Assert.Single(reasons, r => r is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged);
        Assert.Equal(Driver().RunGenerators(compilation).GetRunResult().GeneratedTrees.Select(t => t.ToString()), driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()));
    }

    // A library's script tells apart the types the app's scripts name: an edit that names one more writes it again.
    [Theory]
    [InlineData("Cat", "return L.LibUi.Count(new Cat());")]
    [InlineData("Dog", "return L.LibUi.Count(new L.Dog());")] // (and with no type of its own that derives from another)
    public void An_edit_that_names_a_type_writes_a_librarys_script_again(string type, string call)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Usings + "namespace L; public abstract class Animal { public abstract int Legs(); } public class Dog : Animal { public override int Legs() => 4; } [ClientOnly] public static partial class LibUi { public static int Count(Animal a) => a.Legs(); }", ProjectKind.BlazorWasm), out var library, out _);
        using var dll = new MemoryStream();
        Assert.True(library.Emit(dll).Success);
        static string Ui(string body) => Usings + "using System; using Blazor.AutoGen; [ClientOnly] public static partial class Ui { public static int M() { " + body + " } }";
        var compilation = Compile(type == "Cat" ? "public class Cat : L.Animal { public override int Legs() => 3; }" : "", ProjectKind.Server, extra: [MetadataReference.CreateFromImage(dll.ToArray())]);
        SyntaxTree Tree(string body) => CSharpSyntaxTree.ParseText(Ui(body), (CSharpParseOptions)compilation.SyntaxTrees[0].Options, "Ui.cs");
        var before = Tree("return 0;");
        compilation = compilation.AddSyntaxTrees(before);
        var driver = Driver().RunGenerators(compilation);
        compilation = compilation.ReplaceSyntaxTree(before, Tree(call));
        driver = driver.RunGenerators(compilation);
        var made = driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()).ToList();
        Assert.Contains(made, t => t.Contains(type) && t.Contains("LibUi"));
        Assert.Equal(Driver().RunGenerators(compilation).GetRunResult().GeneratedTrees.Select(t => t.ToString()), made);
    }

    // The reason is the code that can't be translated, not that a library's extension method is there twice (compiled, and as code).
    [Fact]
    public void A_librarys_extension_methods_arent_called_ambiguous()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile("using System; using System.Collections.Generic; using System.Linq; namespace L; public static class Tx { public static IEnumerable<T> WhereIf<T>(this IEnumerable<T> s, bool b, Func<T, bool> f) => b ? s.Where(f) : s; public static double Sines<T>(this IEnumerable<T> s) => Math.ReciprocalEstimate(s.Count()); }", ProjectKind.Contracts, name: "Lib"), out var library, out _);
        using var dll = new MemoryStream();
        Assert.True(library.Emit(dll).Success);
        var app = Compile(Usings + "using System.Collections.Generic; using Blazor.AutoGen; using L; [ClientOnly] public static partial class Ui { public static double M(List<int> l) => l.WhereIf(true, x => x > 1).Sines(); }", ProjectKind.BlazorWasm, extra: [MetadataReference.CreateFromImage(dll.ToArray())]);
        var said = Driver().RunGenerators(app).GetRunResult().Diagnostics.Where(d => d.Id == "BAG032").Select(d => d.GetMessage()).ToList();
        Assert.Contains(said, m => m.Contains("'System.Math.ReciprocalEstimate' has no JavaScript equivalent"));
        Assert.DoesNotContain(said, m => m.Contains("ambiguous"));
    }

    // The editor keeps one driver for as long as it's open: it lets go of the files that were edited since.
    [Fact]
    public void Edited_files_are_let_go()
    {
        var compilation = Compile(Usings + "[ClientOnly] public static partial class Ui { public static int M() => new Dto().A(); }", ProjectKind.BlazorWasm);
        SyntaxTree Tree(int n) => CSharpSyntaxTree.ParseText("public class Dto { public int A() { return " + n + "; } }", (CSharpParseOptions)compilation.SyntaxTrees[0].Options, "Dto.cs");
        var driver = Driver();
        var old = new List<WeakReference>();
        for (var i = 0; i < 12; i++) Edit(i);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.True(old.Count(w => w.IsAlive) <= 4, old.Count(w => w.IsAlive) + " of 12 versions of a file are kept");
        GC.KeepAlive(driver);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        void Edit(int i)
        {
            var tree = Tree(i);
            var last = compilation.SyntaxTrees.FirstOrDefault(t => t.FilePath == "Dto.cs");
            compilation = last is null ? compilation.AddSyntaxTrees(tree) : compilation.ReplaceSyntaxTree(last, tree);
            driver = driver.RunGenerators(compilation);
            old.Add(new WeakReference(tree));
        }
    }

    // Which of a primary constructor's parameters an object keeps is said by its methods' bodies: typing one in changes what's
    // recorded for other projects.
    [Fact]
    public void An_edit_that_uses_a_primary_constructors_parameter_records_it()
    {
        var compilation = Compile("public class Other;", ProjectKind.BlazorWasm);
        SyntaxTree Tree(string body) => CSharpSyntaxTree.ParseText("public class Pager(int size) { public int Page { get; set; } = 1; public int Skip() { return " + body + "; } }", (CSharpParseOptions)compilation.SyntaxTrees[0].Options, "Pager.cs");
        var before = Tree("0");
        compilation = compilation.AddSyntaxTrees(before);
        var driver = Driver().RunGenerators(compilation);
        compilation = compilation.ReplaceSyntaxTree(before, Tree("size * Page"));
        driver = driver.RunGenerators(compilation);
        string Made(GeneratorDriver d) => string.Join("\n", d.GetRunResult().GeneratedTrees.Select(t => t.ToString()));
        Assert.Contains("Pager.(size", Made(driver));
        Assert.Equal(Made(Driver().RunGenerators(compilation)), Made(driver));
    }

    // In another part of the type, or where the name was another object's member before.
    [Theory]
    [InlineData("public partial class Pager(int size) { public int Page { get; set; } = 1; } public partial class Pager { public int Skip() { return @; } }", "0", "size * Page")]
    [InlineData("public class Z { public int size { get; set; } } public class Pager(int size) { public int Page { get; set; } = 1; public int Skip(Z z) => @; }", "z.size", "z.size + size")]
    [InlineData("public class Pager(int size) { public int Page { get; set; } = 1; public int Skip(int[] a) => a.Sum(@); }", "size => size", "x => size")]
    public void An_edit_that_uses_a_primary_constructors_parameter_elsewhere_records_it(string code, string from, string to)
    {
        SyntaxTree Tree(string body) => CSharpSyntaxTree.ParseText("using System.Linq; " + code.Replace("@", body), new CSharpParseOptions(LanguageVersion.CSharp12), "Pager.cs");
        var before = Tree(from);
        var compilation = Compile("public class Other;", ProjectKind.BlazorWasm).AddSyntaxTrees(before);
        var driver = Driver().RunGenerators(compilation);
        compilation = compilation.ReplaceSyntaxTree(before, Tree(to));
        driver = driver.RunGenerators(compilation);
        string Made(GeneratorDriver d) => string.Join("\n", d.GetRunResult().GeneratedTrees.Select(t => t.ToString()));
        Assert.Contains("Pager.(size", Made(driver));
        Assert.Equal(Made(Driver().RunGenerators(compilation)), Made(driver));
    }

    // Refused with a reason that's true, and advice that works.
    [Theory]
    [InlineData("await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);", "SuppressThrowing isn't supported; write try")]
    [InlineData("await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);", "ForceYielding isn't supported; write await Task.Yield()")]
    [InlineData("await Task.CompletedTask; var s = System.Net.WebUtility.HtmlDecode(\"&lt;\");", "decode it on the server")]
    [InlineData("await Task.CompletedTask; Action a = () => { }; var c = (Action)Delegate.Combine(a, a)!;", "write a += b")]
    [InlineData("await Task.CompletedTask; var s = Convert.ToHexString(new byte[] { 1, 255 }, 1, 1);", "give it the bytes themselves: bytes[start..end]")]
    [InlineData("await Task.CompletedTask; var n = new InvalidOperationException().GetType().FullName;", "x.GetType().Name works")]
    [InlineData("await Task.CompletedTask; var d = new System.Collections.Generic.Dictionary<string, int>(); var r = System.Collections.Generic.CollectionExtensions.AsReadOnly(d);", "write new ReadOnlyDictionary<TKey, TValue>(dictionary)")]
    [InlineData("await Task.CompletedTask; var v = new[] { \"a\", \"b\" }; var s = string.Format(\"{0}{1}\", v);", "with an array of values isn't supported")]
    public void Refusals_say_what_to_write(string body, string expected)
    {
        var errors = Driver().RunGenerators(Compile("using System; using System.Threading.Tasks; using Blazor.AutoGen; [ClientOnly] public static partial class C { public static async Task M() { " + body + " } }", ProjectKind.BlazorWasm)).GetRunResult().Diagnostics;
        Assert.Contains(errors, d => d.GetMessage().Contains(expected));
    }
}
