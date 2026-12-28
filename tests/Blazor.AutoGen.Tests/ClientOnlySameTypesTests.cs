using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using static Blazor.AutoGen.Tests.ClientOnlyTests;
using static Blazor.AutoGen.Tests.GeneratorTests;

namespace Blazor.AutoGen.Tests;

// Data types with state and code of their own, run in .NET and as the script: the same text (see Same).
public sealed partial class ClientOnlySameTests
{
    // What an object keeps: its fields, public and private, and the parameters of its primary constructor its members use.
    private const string Fields_and_captured_parametersTypes = """
        public class Gr(string name, string status) { public string Hi() => $"Hi {name} ({status})"; public string Up => name.ToUpper(); public void Set(string s) { status = s; name += "!"; } }
        public class Cn(int start) { public int First { get; } = start * 2; public int Next() { start++; return start; } public IEnumerable<int> Take(int n) { for (var i = 0; i < n; i++) yield return start + i; } public bool Has(List<int> l) => l.Any(x => x == start); }
        public struct Sp(int x) { public int Get() => x; public void Inc() => x++; }
        public abstract class Bas(string label) { public string Label() => label; public abstract double Area(); public override string ToString() => $"{label}:{Area():0.0}"; }
        public class Ci(double r, string l) : Bas("c-" + l) { public override double Area() => r * r * 3; }
        public class Sq(double r, string l) : Bas("s-" + l) { public override double Area() => r * r; public double Side => r; }
        public interface ILog { void Log(string s); }
        public class Ml : ILog { private readonly List<string> _lines = new(); public void Log(string s) => _lines.Add(s); public string All => string.Join(",", _lines); public int Count => _lines.Count; }
        public class Svc(ILog log, Func<int> id) { public int Make(string n) { var i = id(); log.Log(n + i); return i; } }
        public class Fd { private int _n = 3; private readonly string _s; public int A = 1, B; protected decimal _d = 1.50m; private int? _q; internal DateTime At = new DateTime(2024, 1, 2);
          public Fd(string s) { _s = s; B = _n * 2; this._n++; }
          public int Inc() => ++_n; public int Post() => _n++; public void Add(int k) { _n += k; _q ??= k; _d *= 2; } public override string ToString() => $"{_n} {_s} {A} {B} {_d} {_q} {At:yyyy-MM-dd}";
          public bool Try(string s) => int.TryParse(s, out _n); public void Sw(Fd o) { (_n, o._n) = (o._n, _n); } public static void Up(ref int x) => x += 10; public void R() { Up(ref _n); Up(ref this.A); } }
        public class Fe : Fd { private int _n = 100; public Fe() : base("e") { _n++; } public int Own() => _n--; public decimal D => _d + _n; }
        public struct V2 { public double X, Y; public V2(double x, double y) { X = x; Y = y; } public double Len() => Math.Sqrt(X * X + Y * Y); public void Scale(double k) { X *= k; Y *= k; } public static V2 operator +(V2 a, V2 b) => new(a.X + b.X, a.Y + b.Y); }
        public struct Bx { public V2 Lo, Hi; public int N; }
        public class Ho { public V2 P; private readonly V2 _r = new(1, 2); public V2[] Ps = new V2[2]; public void M() { P.Scale(2); P.X += 1; Ps[1].Y = 5; Ps[1].Scale(3); _r.Scale(9); } public string S => $"{P.X},{P.Y} {_r.X},{_r.Y} {Ps[0].Y},{Ps[1].Y}"; }
        public record Rf(int A) { public int B = 2; private int _c = A * 3; public int C() => _c; public void SetC(int v) => _c = v; }
        public record struct Rs(int A) { public string? T; private int _h; public void H(int v) => _h = v; }
        public class Js1 { public string Name { get; set; } = "x"; private int _hits = 5; public int Secret = 9; public int Hit() => ++_hits; }
        public class Stk<T> { public List<T> Items { get; set; } = new(); }
        public class Tb { public static readonly string[] Units = ["B", "KB", "MB"]; public static readonly Dictionary<string, int> Map = new() { ["a"] = 1, ["b"] = 2 }; public static readonly decimal Vat = 0.10m; public static readonly V2 Org = new(1, 1); public static readonly List<int> Shared = new(); private static readonly int _k = Units.Length * 2; public static int K => _k; }
        public class Deg(int k) { public int K = k; public Deg() : this(7) { K++; } public int Twice() => k * 2; }
        public class Fc { public string S { get; set; } = "12"; public int? N { get; set; } public int Rank { get; set; } = 11; public string Face => Rank switch { 11 => "J", var r => r.ToString() }; public string Q => N is { } n ? "n" + n : "-"; public int P => int.TryParse(S, out var v) ? v : 0; }
        """;

    [Theory]
    [InlineData("captured", """
        var g = new Gr("Ann", "new"); L(g.Hi()); g.Set("old"); L(g.Hi() + g.Up); var h = new Gr("Bob", "x"); L(h.Hi() + g.Hi());
        var c = new Cn(5); L("" + c.First + c.Next() + c.Next() + string.Join(",", c.Take(3)) + c.Has(new List<int> { 7 }) + c.Has(new List<int> { 6 }));
        var s = new Sp(4); var t = s; s.Inc(); s.Inc(); L("" + s.Get() + t.Get() + default(Sp).Get() + s.Equals(t) + new Sp(6).Equals(s)); var arr = new Sp[2]; arr[1].Inc(); L("" + arr[0].Get() + arr[1].Get());
        foreach (var b in new Bas[] { new Ci(2, "a"), new Sq(3, "b") }) L(b.Label() + b + (b is Sq q ? q.Side : -1));
        var l = new Ml(); var k = 0; var v = new Svc(l, () => ++k); v.Make("a"); v.Make("b"); L(l.All + l.Count);
        var d = new Deg(); L("" + d.K + d.Twice() + new Deg(3).K + new Deg(3).Twice());
        """)]
    [InlineData("fields", """
        var f = new Fd("s"); L(f.ToString()); L("" + f.Inc() + f.Post() + f.A + f.B); f.Add(5); f.Add(6); f.A = 8; f.A++; f.B -= 3; L(f.ToString()); L("" + f.Try("77") + f + f.Try("zz") + f);
        var g = new Fd("g"); g.Try("5"); f.Try("6"); f.Sw(g); L(f + "|" + g); f.R(); L(f.ToString()); var e = new Fe(); L(e + " " + e.Own() + e.Own() + e.D);
        int.TryParse("41", out f.A); L("" + f.A); Fd.Up(ref f.B); L("" + f.B); var i = 0; Fd N() { i++; return f; } N().A += 2; Fd.Up(ref N().B); L("" + f.A + f.B + i); Fd? z = null; L("" + z?.A + f?.A); M(() => "" + z!.A);
        var j = new Fd("j") { A = 5, B = 6 }; L(j.ToString()); L(j is { A: 5, B: > 5 } ? "m" : "n"); var (p1, p2) = (j.A, j.B); (j.A, j.B) = (j.B, j.A); L("" + j.A + j.B + p1 + p2);
        """)]
    [InlineData("structs", """
        var a = new V2(3, 4); var b = a; b.X = 9; b.Scale(2); L($"{a.X} {b.X} {b.Y} {a.Len()} {(a + b).X}"); var z = new V2(); L("" + z.X + z.Y); var y = new V2 { X = 1.5 }; L("" + y.X + y.Y + y.Equals(new V2(1.5, 0)) + a.Equals(b));
        var bx = new Bx { Lo = a, N = 3 }; var by = bx; by.Lo.X = 100; by.Hi.Scale(2); by.Hi.Y = 7; L("" + bx.Lo.X + by.Lo.X + bx.Hi.Y + by.Hi.Y + by.N); var h = new Ho(); h.P = a; h.P.X = 50; h.M(); L(h.S + a.X); var ls = new List<V2> { a, b }; var fst = ls[0]; fst.X = -1; L("" + ls[0].X + ls.Sum(q => q.X)); foreach (var q in ls) L("" + q.Len());
        var set = new HashSet<V2> { new(1, 2), new(1, 2), new(2, 1) }; L("" + set.Count + set.Contains(new V2(2, 1)) + ls.IndexOf(b)); V2? n = null; L("" + n?.X + (n ?? a).X); n = b; L("" + n.Value.X + n?.Len());
        """)]
    [InlineData("records", """
        var a = new Rf(1); var b = new Rf(1); L("" + a + (a == b) + a.C()); a.SetC(9); L("" + (a == b) + a.Equals(b)); var c = a with { A = 5, B = 7 }; L("" + c + c.C() + (c == a)); b.B = 3; L("" + b + (b == new Rf(1) { B = 3 }));
        var r = new Rs(1) { T = "t" }; var q = r; q.H(2); L("" + r + q + (r == q) + (r == new Rs(1) { T = "t" })); q = q with { T = null }; L("" + q); L("" + new[] { r, q, r }.Distinct().Count());
        """)]
    [InlineData("statics", """
        L(Tb.Units[1] + Tb.Units.Length + Tb.Map["b"] + Tb.Vat + Tb.K + Tb.Org.X); var o1 = Tb.Org; o1.X = 5; L("" + Tb.Org.X + o1.X); Tb.Shared.Add(3); Tb.Shared.Add(4); L(string.Join(",", Tb.Shared)); L("" + ReferenceEquals(Tb.Units, Tb.Units) + Tb.Map.TryGetValue("a", out var v) + v); L("" + Tb.Units.Select((u, i) => u + i).Last());
        """)]
    [InlineData("getters", """
        foreach (var f in new[] { new Fc(), new Fc { Rank = 3, N = 4, S = "q" } }) L(f.Face + f.Q + f.P);
        """)]
    [InlineData("cls", """
        private static readonly string[] Units = ["B", "KB"]; private static readonly Dictionary<int, string> _m = new() { [1] = "one" }; static string[] Comp => ["x", "y"]; internal static readonly int Zed = 5; enum Co { Red, Green } record Pt(int X, Co C); private class In { private int _v; public int Up() => ++_v; }
        static string U(int i) => Units[i] + _m[1] + Comp[i] + Zed;
        public static string Run() { var i = new In(); i.Up(); return U(0) + U(1) + C.Units.Length + new Pt(1, Co.Green) + i.Up(); }
        """)]
    public void Fields_and_captured_parameters_run_as_in_dotnet(string name, string body) => Same(name, Fields_and_captured_parametersTypes, body);

    // Fields of a base and of what derives from it, structs in fields, and fields of every kind of type.
    private const string Fields_in_hierarchies_and_structsTypes = """
        public class Lz { public string A { get; set; } = "a"; private readonly System.Threading.CancellationTokenSource _c = new(); private readonly string _secret = "TOPSECRET"; private readonly Lazy<string> _z = new(() => "z"); private int _n = 2; public int N() => _n; public string Z() => _z.Value; }
        public class A1 { private int _x = 1; protected int Px = 10; public int X() => _x; public virtual int V() => _x + Px; }
        public class A2 : A1 { private int _x = 2; public A2() { Px += 5; } public int X2() => _x; public override int V() => base.V() + _x * 100; }
        public class A3(int z) : A2 { private readonly List<int> _l = [z, z + 1]; public new int X() => _l.Count + z; public override int V() => base.V() + _l[1] * 1000; public Func<int> F => () => _l[0] + z++; }
        public class Nd(int v) { public Nd? L, R; public int V = v; public void Ins(int x) { if (x < V) { if (L == null) L = new Nd(x); else L.Ins(x); } else { if (R is null) R = new(x); else R.Ins(x); } } public IEnumerable<int> All() { if (L != null) foreach (var a in L.All()) yield return a; yield return V; if (R != null) foreach (var a in R.All()) yield return a; } public int Depth() => 1 + Math.Max(L?.Depth() ?? 0, R?.Depth() ?? 0); }
        public class Pr<T>(T first) { public T First { get; } = first; public List<T> Rest = new(); }
        public struct Ct { private int _n; public int N => _n; public int Up() => ++_n; public static Ct operator ++(Ct c) { c._n += 2; return c; } }
        public class Hc { private Ct _c; public Ct Pub; public int Go() { _c.Up(); _c.Up(); var d = _c; d.Up(); return _c.N * 10 + d.N; } public Ct Get() => _c; }
        public class Js2 { public string Name { get; set; } = "x"; private int _hits = 5; public int Secret = 9; private readonly List<string> _log = new(); public int Hit() { _log.Add("h"); return ++_hits + _log.Count; } }
        public class Js3(string name, int qty) { public string Name { get; } = name; public int Qty { get; } = qty; public string D() => name + qty; private int _k = qty * 2; public int K() => _k; }
        public class Tm { private readonly TimeSpan _t = TimeSpan.FromMinutes(90); private DateOnly _d; private char _c = 'x'; private long _l = 1L << 40; private bool _b; private Dictionary<string, int> _m = new(StringComparer.OrdinalIgnoreCase); private (int A, string B) _tp = (1, "q"); private int[] _a = new int[3]; private float _f = 0.1f; private Co _e = Co.Green;
         public string S() { _l += 1; _c++; _b |= true; _m["K"] = 1; _m["k"]++; _tp.A++; var t2 = _tp; t2.A = 50; _a[1] += 4; _f *= 3; return $"{_t} {_d:yyyy-MM-dd} {_c} {_l} {_b} {_m["k"]} {_tp} {_a[1]} {_f} {_e}"; } }
        public enum Co { Red, Green }
        """;

    [Theory]
    [InlineData("lazy", """
        var l = new Lz(); L(l.A + l.N());
        """)]
    [InlineData("inherit", """
        var a = new A3(3); L("" + a.X() + ((A2)a).X() + ((A1)a).X() + a.X2() + a.V() + new A2().V() + new A1().V()); var f = a.F; L("" + f() + f() + a.X()); A1 b = a; L("" + b.V());
        """)]
    [InlineData("tree", """
        var n = new Nd(5); foreach (var x in new[] { 3, 8, 1, 4, 9, 7 }) n.Ins(x); L(string.Join(",", n.All()) + n.Depth()); n.L!.V = 2; n.R!.L = null; L(string.Join(",", n.All())); var p = new Pr<string>("q"); p.Rest.Add("z"); L(p.First + p.Rest.Count);
        """)]
    [InlineData("nest", """
        var h = new Hc(); L("" + h.Go() + h.Go()); var g = h.Get(); g.Up(); L("" + g.N + h.Get().N); h.Pub.Up(); h.Pub.Up(); L("" + h.Pub.N); h.Pub++; L("" + h.Pub.N); var c = h.Pub; c++; L("" + c.N + h.Pub.N); var arr = new Hc[] { h }; arr[0].Pub.Up(); L("" + h.Pub.N); var w = new Ct(); w.Up(); L("" + w.Equals(new Ct()) + w.N); var t = new Tm(); L(t.S()); L(t.S());
        """)]
    public void Fields_in_hierarchies_and_structs_run_as_in_dotnet(string name, string body) => Same(name, Fields_in_hierarchies_and_structsTypes, body);

    // Small members of .NET that everyday code calls, with .NET's messages.
    private const string Everyday_membersTypes = """
        public enum Co { Red, Green, Blue = 5 }
        [Flags] public enum Fl { None = 0, A = 1, B = 2, C = 4 }
        public enum Ng : sbyte { M = -1, Z = 0, P = 1 }
        public abstract class An { public string N { get; set; } = "a"; } public class Dg : An { public int Legs = 4; } public class Ct : An { public bool Purr { get; set; } = true; }
        public class Rt { public int A; public string B = "b"; public Rt(int a) { if (a < 0) return; A = a; foreach (var x in new[] { 1, 2, 3 }) { if (x == a) return; B += x; } Func<int> f = () => { return 5; }; A += f(); } public Rt(int a, int b) : this(a) { if (b > 0) return; B = "no"; } }
        """;

    [Theory]
    [InlineData("strs", """
        L("abc".Insert(1, "XY") + "abc".Insert(3, "!") + "abcdef".Remove(2) + "abcdef".Remove(1, 3) + new string('-', 5) + new string(new[] { 'a', 'b' }) + string.Concat("a", null, "b") + string.Concat("a", "b", "c", "d") + string.Concat(new[] { "x", "y", "z", "w", "v" }) + string.Concat(new List<string> { "q", "r" }));
        var cs = "hello".ToCharArray(); Array.Reverse(cs); L(new string(cs) + cs.Length); string? n = null; L(string.Concat(n, "z")); L(new string('a', 0) + "|");
        M(() => "abc".Insert(4, "x")); M(() => "abc".Insert(-1, "x")); M(() => "abc".Insert(1, null!)); M(() => "abc".Remove(4)); M(() => "abc".Remove(-1)); M(() => "abc".Remove(1, 5)); M(() => "abc".Remove(1, -5)); M(() => "abc".Remove(-1, 1)); L("abc".Remove(3)); M(() => new string('a', -1)); M(() => new string(n!.ToCharArray())); M(() => string.Concat((string[])null!));
        """)]
    [InlineData("nullable", """
        int? a = 5, b = null; decimal? d = 1.5m; DateTime? t = null; L("" + a.GetValueOrDefault() + b.GetValueOrDefault() + b.GetValueOrDefault(7) + a.GetValueOrDefault(7) + d.GetValueOrDefault() + ((decimal?)null).GetValueOrDefault() + t.GetValueOrDefault().Year);
        L("" + a.Equals(5) + a.Equals(6) + b.Equals(null) + b.Equals(5) + a.Equals(b) + a.Equals(null) + d.Equals(1.50m)); L("" + d?.ToString("N2") + b?.ToString("N2") + a?.ToString("D4") + (d?.ToString("0.000") ?? "-") + (b?.ToString("N0") ?? "none") + a?.ToString("N1", System.Globalization.CultureInfo.InvariantCulture)); double? x = null; L("[" + x?.ToString("F1") + "]" + (x ?? 2.25).ToString("F1"));
        """)]
    [InlineData("caller", """
        int A(int x, [System.Runtime.CompilerServices.CallerArgumentExpression("x")] string? e = null, [System.Runtime.CompilerServices.CallerMemberName] string m = "") { L(e + m); return x; } A(1 + 2); A(  5 ); A(1, "k", "j");
        """)]
    [InlineData("throwif", """
        string? s = null; object? ob = null; M(() => { ArgumentNullException.ThrowIfNull(s); return ""; }); M(() => { ArgumentNullException.ThrowIfNull(ob, "zz"); return ""; }); M(() => { ArgumentException.ThrowIfNullOrEmpty(s); return ""; }); M(() => { ArgumentException.ThrowIfNullOrEmpty(""); return "ok"; }); M(() => { ArgumentException.ThrowIfNullOrWhiteSpace("  "); return ""; }); M(() => { ArgumentException.ThrowIfNullOrWhiteSpace(s); return ""; }); M(() => { ArgumentException.ThrowIfNullOrWhiteSpace("a"); return "fine"; });
        var n = -3; var z = 0; M(() => { ArgumentOutOfRangeException.ThrowIfNegative(n); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(z); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfZero(z); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfGreaterThan(5, n); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfLessThan(n, 5); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(5, 5); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(5, 5, "me"); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfEqual(5, 5); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfNotEqual(5, 6); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfNegative(4); return "good"; });
        """)]
    [InlineData("enums", """
        var f = Fl.A | Fl.C; L("" + f.HasFlag(Fl.A) + f.HasFlag(Fl.B) + f.HasFlag(Fl.None) + f.HasFlag(Fl.A | Fl.B)); L(string.Join(",", Enum.GetValues<Co>()) + string.Join(",", Enum.GetNames<Co>()) + Enum.GetValues<Co>().Length + string.Join(",", Enum.GetValues<Ng>())); L("" + Enum.IsDefined(Co.Blue) + Enum.IsDefined((Co)3));
        foreach (var s in new[] { "Red", "red", " Blue ", "5", "9", "-2", "", " ", "x", "Red,Green", "Red, x", "99999999999", "+1", null }) { var ok = Enum.TryParse<Co>(s, out var v); var ok2 = Enum.TryParse(s, true, out Co w); L($"{s}:{ok}{(int)v}{ok2}{(int)w}"); M(() => "" + Enum.Parse<Co>(s!)); }
        L("" + Enum.Parse<Fl>("A, C") + Enum.Parse<Co>("gREEN", true)); L("" + Enum.TryParse<Ng>("200", out var q) + q + Enum.TryParse<Ng>("-1", out q) + q); M(() => "" + Enum.Parse<Ng>("300"));
        """)]
    [InlineData("parse", """
        foreach (var s in new[] { "True", " false ", "yes", "", "TRUE\0", null }) { L("" + bool.TryParse(s, out var b) + b); M(() => "" + bool.Parse(s!)); }
        var inv = System.Globalization.CultureInfo.InvariantCulture; L("" + int.TryParse("12", System.Globalization.NumberStyles.Integer, inv, out var i) + i + double.TryParse("1,234.5", System.Globalization.NumberStyles.Float | System.Globalization.NumberStyles.AllowThousands, inv, out var d) + d + decimal.TryParse("1,234.50", System.Globalization.NumberStyles.Number, inv, out var m) + m + int.Parse(" 7", System.Globalization.NumberStyles.Integer) + decimal.TryParse("x", System.Globalization.NumberStyles.Number, inv, out m) + m);
        L("" + Convert.ToInt32("5") + Convert.ToInt32((string?)null) + Convert.ToInt32(true) + Convert.ToDouble("2") + Convert.ToBoolean(3)); M(() => "" + Convert.ToInt32("q"));
        """)]
    [InlineData("float", """
        var inv = System.Globalization.CultureInfo.InvariantCulture; foreach (var s in new[] { "1.5", "1,234", " -2e3 ", "1 2", "", "NaN" }) L("" + double.TryParse(s, System.Globalization.NumberStyles.Float, inv, out var d) + d);
        """)]
    [InlineData("groups", """
        var l = new List<string> { "1", "22", "", "x" }; L("" + l.Where(string.IsNullOrEmpty).Count() + l.All(string.IsNullOrWhiteSpace)); L(string.Join(",", "1 22 3".Split(' ').Select(int.Parse).Select(x => x + 1))); L(string.Join(",", "a1b2".Where(char.IsDigit)) + "Ab".Count(char.IsUpper) + "ab1".All(char.IsLetter)); var ol = new List<string>(); l.ForEach(ol.Add); L("" + ol.Count); Func<string, bool> h = new HashSet<string> { "x" }.Contains; L("" + h("x") + h("y")); L(string.Join(",", new[] { 1.5, -2.5 }.Select<double, double>(Math.Abs))); L(string.Join(",", "1.5 2".Split(' ').Select<string, decimal>(decimal.Parse))); L(string.Concat("abc".Select(char.ToUpper))); L("" + new[] { 3, 9, 4 }.Aggregate(Math.Max));
        """)]
    [InlineData("hier", """
        An[] a = { new Dg(), new Ct { N = "c" }, new Dg { N = "d", Legs = 3 } }; L("" + a.OfType<Dg>().Count() + a.OfType<Dg>().Sum(x => x.Legs) + a.OfType<Ct>().First().Purr + a.OfType<An>().Count());
        """)]
    [InlineData("ctor", """
        foreach (var a in new[] { -1, 1, 2, 3, 9 }) { var r = new Rt(a); L("" + r.A + r.B); var q = new Rt(a, a - 2); L("" + q.A + q.B); }
        """)]
    [InlineData("sb", """
        var sb = new System.Text.StringBuilder(); int z = 0; try { sb.Append($"a{1}b{1 / z}c"); } catch (DivideByZeroException) { L(sb.ToString()); } sb.Clear(); sb.Append($"xy{sb.Length}z{sb.Length}"); sb.AppendLine($"[{sb.Length + 1}]"); L(sb.ToString()); sb.AppendJoin(", ", new[] { 1, 2, 3 }).AppendJoin('-', new List<string> { "a", "b" }).AppendJoin("", new[] { "p", null }); L(sb.ToString()); sb.Length = 2; L(sb.ToString()); 
        var li = new List<int> { 1, 2, 3, 4, 5 }; li.Reverse(1, 3); L(string.Join(",", li)); M(() => { li.Reverse(3, 9); return ""; }); var m = new Dictionary<string, int> { ["a"] = 3 }; L("" + m.Remove("a", out var v) + v + m.Remove("a", out v) + v + m.Count);
        """)]
    public void Everyday_members_run_as_in_dotnet(string name, string body) => Same(name, Everyday_membersTypes, body);

    // Methods of generic data types, and generic methods of data types.
    private const string Generic_types_methodsTypes = """
        public record R(int X); public interface IHas { int Id { get; } } public class It : IHas { public int Id { get; set; } public string N { get; set; } = "n"; }
        public class Stk<T> { private readonly List<T> _l = new(); private int _pushes; public int Count => _l.Count; public void Push(T x) { _l.Add(x); _pushes++; } public T Pop() { if (_l.Count == 0) throw new InvalidOperationException("empty"); var x = _l[^1]; _l.RemoveAt(_l.Count - 1); return x; } public bool TryPop(out T x) { if (_l.Count == 0) { x = default!; return false; } x = Pop(); return true; } public bool Has(T x) => _l.Contains(x); public int At(T x) => _l.IndexOf(x); public string S => string.Join("|", _l) + _pushes; public T? Peek() => _l.Count > 0 ? _l[_l.Count - 1] : default; public override string ToString() => $"Stk[{Peek()}]"; public IEnumerable<T> Down() { for (var i = _l.Count - 1; i >= 0; i--) yield return _l[i]; } public Stk<T> Copy() { var c = new Stk<T>(); foreach (var x in _l) c.Push(x); return c; } public string First() => _l[0]!.ToString()!; }
        public class Res<T> { public T? Value { get; private set; } public string? Err { get; private set; } public bool Ok => Err is null; public static Res<T> Good(T v) => new() { Value = v }; public static Res<T> Bad(string e) => new() { Err = e }; public Res<U> Map<U>(Func<T, U> f) => Ok ? Res<U>.Good(f(Value!)) : Res<U>.Bad(Err!); public T Or(T d) => Ok ? Value! : d; public U Match<U>(Func<T, U> ok, Func<string, U> bad) => Ok ? ok(Value!) : bad(Err!); }
        public struct Opt<T> { private readonly T _v; public bool Has { get; } public Opt(T v) { _v = v; Has = true; } public T Get(T d) => Has ? _v : d; public static Opt<T> None => default; public Opt<U> Then<U>(Func<T, U> f) => Has ? new Opt<U>(f(_v)) : default; }
        public class Repo<T> where T : class, IHas { private readonly Dictionary<int, T> _d = new(); public void Put(T x) => _d[x.Id] = x; public T? Get(int id) => _d.TryGetValue(id, out var x) ? x : null; public List<T> All(Func<T, bool>? f = null) => _d.Values.Where(x => f == null || f(x)).ToList(); }
        public class Pg<T>(List<T> items, int size) { public int Pages => (items.Count + size - 1) / size; public List<T> Page(int n) => items.Skip(n * size).Take(size).ToList(); }
        public class Tl { public U Id<U>(U x) => x; public string Nm<U>(U x) { return $"{x}!"; } public bool Sm<U>(U a, U b) => EqualityComparer<U>.Default.Equals(a, b); private Stk<int> _s = new(); public int Do() { _s.Push(3); _s.Push(4); return _s.Pop() + _s.Count; } }
        public class Bs<T> { protected T V; public Bs(T v) { V = v; } public virtual string D() => "b" + V; public T G() => V; } public class Dv : Bs<int> { public Dv() : base(7) { } public override string D() => "d" + (V + 1) + base.D(); }
        """;

    [Theory]
    [InlineData("stk", """
        var a = new Stk<int>(); a.Push(1); a.Push(2); a.Push(3); L("" + a.Pop() + a.Count + a.S + a.Has(2) + a.Has(9) + a.At(2) + a.Peek() + a + string.Join(",", a.Down())); L("" + a.TryPop(out var x) + x + a.TryPop(out x) + x + a.TryPop(out x) + x + a.Peek()); M(() => "" + a.Pop());
        var s = new Stk<string>(); s.Push("p"); s.Push(null!); L(s.S + s.Has("p") + s.Peek() + s.First() + s); var c = s.Copy(); c.Push("z"); L("" + c.Count + s.Count); M(() => { var q = new Stk<string>(); q.Push(null!); return q.First(); }); L("" + new Stk<string>().TryPop(out var y) + (y == null));
        """)]
    [InlineData("stk2", """
        var d = new Stk<decimal>(); d.Push(1.50m); d.Push(2m); L(d.S + d.Has(1.5m) + d.Has(3m) + d.At(1.5m) + d + d.First() + new Stk<decimal>().Peek()); var r = new Stk<R>(); r.Push(new R(1)); r.Push(new R(2)); L(r.S + r.Has(new R(2)) + r.At(new R(1)) + r.First()); var b = new Stk<bool>(); b.Push(true); L(b.S + b + b.First() + new Stk<bool>().Peek()); var t = new Stk<DateTime>(); t.Push(new DateTime(2024, 1, 2)); L("" + t.Has(new DateTime(2024, 1, 2)) + new Stk<DateTime>().Peek().Year); var f = new Stk<double>(); f.Push(1.5); f.Push(double.NaN); L(f.S + f.Has(double.NaN) + f); var n = new Stk<int?>(); n.Push(null); n.Push(4); L(n.S + n.Has(null) + n.Has(4)); var l = new Stk<long>(); l.Push(5); L(l.S + l.Has(5) + new Stk<long>().Peek()); var h = new Stk<char>(); h.Push('c'); L(h.S + h.Has('c') + (int)new Stk<char>().Peek());
        """)]
    [InlineData("res", """
        var a = Res<int>.Good(5); var b = Res<int>.Bad("no"); L("" + a.Ok + a.Map(v => v * 2).Value + a.Map(v => "s" + v).Value + b.Map(v => v * 1.5).Err + b.Map(v => v * 1.5m).Value + b.Or(9) + a.Or(9)); L(a.Match(v => "ok" + v, e => e) + b.Match(v => 1, e => e.Length)); L("" + a.Map(v => new R(v)).Value + a.Map(v => new { A = v }).Value + b.Value);
        """)]
    [InlineData("opt", """
        var a = new Opt<int>(4); L("" + a.Get(1) + Opt<int>.None.Get(1) + default(Opt<string>).Get("d") + a.Then(x => "v" + x).Get("?") + Opt<int>.None.Then(x => x * 2m).Get(0.5m) + a.Equals(new Opt<int>(4)) + a.Has);
        """)]
    [InlineData("repo", """
        var r = new Repo<It>(); r.Put(new It { Id = 3, N = "c" }); r.Put(new It { Id = 1 }); L(r.Get(3)!.N + (r.Get(9) == null) + r.All().Count + r.All(x => x.Id > 1).Count);
        """)]
    [InlineData("pg", """
        var p = new Pg<string>(new List<string> { "a", "b", "c" }, 2); L("" + p.Pages + string.Join(",", p.Page(1)) + p.Page(0).Count);
        """)]
    [InlineData("tl", """
        var t = new Tl(); L("" + t.Id(4) + t.Id("q") + t.Nm(1.5m) + t.Nm(true) + t.Nm<string?>(null) + t.Sm(1.0m, 1.00m) + t.Sm("a", "b") + t.Sm(new R(1), new R(1)) + t.Sm<string?>(null, null) + t.Sm<string?>(null, "a") + t.Do());
        """)]
    [InlineData("dv", """
        var d = new Dv(); L(d.D() + d.G()); Bs<int> b = d; L(b.D()); L(new Bs<string>("q").D() + new Bs<bool>(true).D());
        """)]
    public void Generic_types_methods_run_as_in_dotnet(string name, string body) => Same(name, Generic_types_methodsTypes, body);

    // Generic interfaces, bases and recursive types.
    private const string Generic_hierarchiesTypes = """
        public interface IRep<T> { void Put(T x); T? Get(int i); int N { get; } int Twice() => N * 2; } public class Mem<T> : IRep<T> { protected List<T> L = new(); public virtual void Put(T x) => L.Add(x); public T? Get(int i) => i < L.Count ? L[i] : default; public int N => L.Count; } public class Cap<T>(int max) : Mem<T> { public override void Put(T x) { if (N < max) base.Put(x); } } public class Ints : IRep<int> { public void Put(int x) { S += x; } public int Get(int i) => S; public int N => 1; public int S; }
        public class Svc<T>(IRep<T> r) { public int Fill(params T[] xs) { foreach (var x in xs) r.Put(x); return r.N; } public T? First() => r.Get(0); }
        public abstract class Nod<T> { public abstract int Len(); public static Nod<T> Of(params T[] x) { Nod<T> n = new Nil<T>(); for (var i = x.Length - 1; i >= 0; i--) n = new Cons<T>(x[i], n); return n; } public abstract R Fold<R>(R s, Func<R, T, R> f); } public class Nil<T> : Nod<T> { public override int Len() => 0; public override R Fold<R>(R s, Func<R, T, R> f) => s; } public class Cons<T>(T h, Nod<T> t) : Nod<T> { public override int Len() => 1 + t.Len(); public override R Fold<R>(R s, Func<R, T, R> f) => t.Fold(f(s, h), f); }
        public class Tre<K, V> where K : IComparable<K> { private class Nd { public K Key = default!; public V Val = default!; public Nd? L, R; } private Nd? _r; public int Count { get; private set; } public void Add(K k, V v, Comparison<K> c) { _r = Ins(_r, k, v, c); } private Nd Ins(Nd? n, K k, V v, Comparison<K> c) { if (n is null) { Count++; return new Nd { Key = k, Val = v }; } var o = c(k, n.Key); if (o < 0) n.L = Ins(n.L, k, v, c); else if (o > 0) n.R = Ins(n.R, k, v, c); else n.Val = v; return n; } public IEnumerable<(K, V)> All() => Walk(_r); private static IEnumerable<(K, V)> Walk(Nd? n) { if (n == null) yield break; foreach (var x in Walk(n.L)) yield return x; yield return (n.Key, n.Val); foreach (var x in Walk(n.R)) yield return x; } }
        public class Ev<T> { private readonly List<Action<T>> _h = new(); private T? _last; public void On(Action<T> a) { _h.Add(a); } public void Fire(T x) { _last = x; foreach (var a in _h) a(x); } public T? Last => _last; }
        public class Cac<K, V>(Func<K, V> make, int cap) where K : notnull { private readonly Dictionary<K, V> _d = new(); private readonly Queue<K> _q = new(); public int Miss; public V Get(K k) { if (_d.TryGetValue(k, out var v)) return v; Miss++; if (_q.Count >= cap) _d.Remove(_q.Dequeue()); v = make(k); _d[k] = v; _q.Enqueue(k); return v; } }
        public record Pr<A, B>(A X, B Y) { public Pr<B, A> Swap() => new(Y, X); } public record R1(int X);
        public struct Sv { public int A; } public class Hd<T> { public T V = default!; public T Get() => V; }
        """;

    [Theory]
    [InlineData("iface", """
        IRep<string> r = new Mem<string>(); r.Put("a"); r.Put("b"); L(r.Get(1) + r.N + r.Twice() + (r.Get(9) == null)); IRep<string> c = new Cap<string>(1); c.Put("a"); c.Put("b"); L("" + c.N + c.Get(0)); IRep<int> i = new Ints(); i.Put(4); i.Put(5); L("" + i.Get(0) + i.N + i.Twice()); L("" + new Svc<int>(new Cap<int>(2)).Fill(1, 2, 3) + new Svc<decimal>(new Mem<decimal>()).First() + new Svc<int>(i).First());
        """)]
    [InlineData("nod", """
        var n = Nod<int>.Of(1, 2, 3); L("" + n.Len() + n.Fold(0m, (s, x) => s + x) + n.Fold("", (s, x) => s + x) + Nod<string>.Of("a", "b").Fold("", (s, x) => x + s));
        """)]
    [InlineData("tre", """
        var t = new Tre<string, int>(); foreach (var w in "the cat the dog a cat".Split(' ')) t.Add(w, w.Length, string.CompareOrdinal); L("" + t.Count + string.Join(";", t.All().Select(x => x.Item1 + x.Item2)));
        """)]
    [InlineData("ev", """
        var e = new Ev<int>(); var s = 0; e.On(x => s += x); e.On(x => s *= 2); e.Fire(3); e.Fire(4); L("" + s + e.Last + new Ev<bool>().Last);
        """)]
    [InlineData("cac", """
        var c = new Cac<int, string>(k => "v" + k, 2); L(c.Get(1) + c.Get(1) + c.Get(2) + c.Get(3) + c.Get(1) + c.Miss); var d = new Cac<R1, int>(k => k.X * 2, 5); L("" + d.Get(new R1(3)) + d.Get(new R1(3)) + d.Miss); var m = new Cac<decimal, int>(k => 1, 5); m.Get(1.0m); m.Get(1.00m); L("" + m.Miss);
        """)]
    [InlineData("pr", """
        var p = new Pr<int, string>(1, "a"); L("" + p.Swap() + (p.Swap().Swap() == p) + p);
        """)]
    public void Generic_hierarchies_run_as_in_dotnet(string name, string body) => Same(name, Generic_hierarchiesTypes, body);

    // A type's own Deconstruct, ++, CompareTo, and a type's name.
    private const string Own_deconstruct_order_and_namesTypes = """
        public class Pt { public int X = 1, Y = 2; public void Deconstruct(out int x, out int y) { x = X; y = Y; } } public record Rd(int A, string B) { public void Deconstruct(out int a, out string b, out int c) { a = A; b = B; c = A * 2; } } public struct Sz { public int W; public Sz(int w) { W = w; } public void Deconstruct(out int w, out bool big) => (w, big) = (W, W > 5); public static Sz operator ++(Sz s) => new(s.W + 1); public static Sz operator --(Sz s) { s.W--; return s; } }
        public class Ver : IComparable<Ver> { public int Ma, Mi; public Ver(int a, int b) { Ma = a; Mi = b; } public int CompareTo(Ver? o) { if (o is null) return 1; var c = Ma.CompareTo(o.Ma); return c != 0 ? c : Mi.CompareTo(o.Mi); } public override string ToString() => $"{Ma}.{Mi}"; }
        public record struct Mo(decimal V) : IComparable<Mo> { public int CompareTo(Mo o) => V.CompareTo(o.V); }
        public class Cn { public int N; public static Cn operator ++(Cn c) => new() { N = c.N + 1 }; }
        public abstract class Sh { public string Me() => GetType().Name; } public class Ci : Sh { } public class Sq : Sh { } public class Lo { public int A; } public class MyEx : Exception { public MyEx() : base("m") { } } public class Bo<T> { public string N => typeof(T).Name; }
        public class Se<T> where T : IComparable<T> { public List<T> L = new(); public T Big() { var m = L[0]; foreach (var x in L) if (x.CompareTo(m) > 0) m = x; return m; } }
        """;

    [Theory]
    [InlineData("dec", """
        var (a, b) = new Pt(); L("" + a + b); int c; (c, a) = new Pt { X = 7 }; L("" + a + c); var (p, q, r) = new Rd(3, "z"); L(p + q + r); var (p2, q2) = new Rd(4, "y"); L(p2 + q2); foreach (var (x, y) in new[] { new Pt(), new Pt { X = 5 } }) L("" + x + y); var (w, _) = new Sz(6); var (_, big) = new Sz(9); L("" + w + big); M(() => { Pt? n = null; var (x, y) = n!; return "" + x; });
        """)]
    [InlineData("inc", """
        var s = new Sz(1); var t = s++; L("" + s.W + t.W); var u = ++s; u.W = 50; L("" + s.W + u.W); s--; L("" + s.W); var c = new Cn(); var d = c; c++; L("" + c.N + d.N + (++c).N + (c++).N + c.N); var a = new[] { new Sz(3) }; a[0]++; a[0]--; a[0]++; L("" + a[0].W);
        """)]
    [InlineData("cmp", """
        var v = new List<Ver> { new(2, 1), new(1, 5), new(1, 2), null!, new(2, 0) }; v.Sort(); L(string.Join(",", v)); L(string.Join(",", v.Where(x => x != null).OrderByDescending(x => x)) + v.Max() + v.Min()); L("" + new Ver(1, 2).CompareTo(new Ver(1, 3)) + v[1].CompareTo(null)); var m = new[] { new Mo(2.5m), new Mo(1m) }; Array.Sort(m); L("" + m[0].V + m.Max().V + m.OrderBy(x => x).First().V + string.Join(",", from x in m orderby x descending select x.V)); L("" + new Se<int> { L = { 1, 5, 3 } }.Big());
        """)]
    [InlineData("cmp2", """
        L("" + new Se<Ver> { L = { new(1, 1), new(3, 1), new(2, 9) } }.Big()); L(new Se<string> { L = { "b", "a", "c" } }.Big());
        """)]
    [InlineData("sets", """
        HashSet<int> h = [1, 2, 2, 3]; HashSet<string> e = []; e.Add("a"); int[] z = [3, 4]; HashSet<int> g = [.. z, 5, 5]; L("" + h.Count + e.Count + g.Count + g.Contains(4)); var j = new int[3][]; j[0] = new int[2]; j[1] = [1, 2, 3]; L("" + (j[2] == null) + j[0].Length + j[1][2]); var grid = new char[2][]; for (var i = 0; i < 2; i++) { grid[i] = new char[2]; Array.Fill(grid[i], '.'); } grid[1][0] = '#'; L(string.Join("/", grid.Select(r => new string(r)))); M(() => "" + j[2].Length);
        """)]
    [InlineData("names", """
        Sh[] a = { new Ci(), new Sq() }; L(string.Join(",", a.Select(x => x.GetType().Name)) + a[0].Me() + new Lo().GetType().Name + new Bo<int>().N + new Bo<string>().N + typeof(DateTime).Name + 5.GetType().Name); try { throw new MyEx(); } catch (Exception ex) { L(ex.GetType().Name); } try { int.Parse("x"); } catch (Exception ex) { L(ex.GetType().Name); } M(() => { Lo? n = null; return n!.GetType().Name; });
        """)]
    public void Own_deconstruct_order_and_names_run_as_in_dotnet(string name, string body) => Same(name, Own_deconstruct_order_and_namesTypes, body);

    // Classes as people write them.
    private const string Classes_people_writeTypes = """
        public class Bank { private decimal _bal; private readonly List<string> _log = []; public decimal Balance => _bal; public void Dep(decimal a) { ArgumentOutOfRangeException.ThrowIfNegativeOrZero((int)a); _bal += a; _log.Add($"+{a:N2}"); } public bool With(decimal a) { if (a > _bal) return false; _bal -= a; _log.Add($"-{a:N2}"); return true; } public IReadOnlyList<string> Log => _log; }
        public class Cart { private readonly Dictionary<string, (int Qty, decimal Price)> _l = new(StringComparer.OrdinalIgnoreCase); public void Add(string s, decimal p, int q = 1) { if (_l.TryGetValue(s, out var c)) _l[s] = (c.Qty + q, p); else _l[s] = (q, p); } public decimal Total => _l.Values.Sum(x => x.Qty * x.Price); public int Items => _l.Sum(x => x.Value.Qty); }
        public class Gm { private readonly char[,]? _no = null; private readonly char[][] _b = [['.', '.', '.'], ['.', '.', '.'], ['.', '.', '.']]; private char _t = 'X'; public bool Play(int r, int c) { if (_b[r][c] != '.') return false; _b[r][c] = _t; _t = _t == 'X' ? 'O' : 'X'; return true; } public char? Win() { for (var i = 0; i < 3; i++) if (_b[i][0] != '.' && _b[i].All(x => x == _b[i][0])) return _b[i][0]; return null; } public override string ToString() => string.Join("\n", _b.Select(r => new string(r))); }
        public class Undo<T>(T init) { private readonly Stack<T> _u = new(), _r = new(); public T Cur { get; private set; } = init; public void Set(T x) { _u.Push(Cur); Cur = x; _r.Clear(); } public bool Back() { if (!_u.TryPop(out var p)) return false; _r.Push(Cur); Cur = p; return true; } public bool Fwd() { if (_r.Count == 0) return false; _u.Push(Cur); Cur = _r.Pop(); return true; } }
        public class Lx(string src) { private int _i; public double Expr() { var v = Term(); while (_i < src.Length && src[_i] is '+' or '-') { var op = src[_i++]; var r = Term(); v = op == '+' ? v + r : v - r; } return v; } private double Term() { var v = Num(); while (_i < src.Length && src[_i] is '*' or '/') { var op = src[_i++]; var r = Num(); v = op == '*' ? v * r : v / r; } return v; } private double Num() { if (src[_i] == '(') { _i++; var v = Expr(); _i++; return v; } var s = _i; while (_i < src.Length && (char.IsDigit(src[_i]) || src[_i] == '.')) _i++; return double.Parse(src[s.._i], System.Globalization.CultureInfo.InvariantCulture); } }
        public enum St { Draft, Sent, Paid } public class Inv { private static readonly Dictionary<St, St[]> Next = new() { [St.Draft] = [St.Sent], [St.Sent] = [St.Paid, St.Draft], [St.Paid] = [] }; public St S { get; private set; } public void To(St s) { if (!Next[S].Contains(s)) throw new InvalidOperationException($"{S} -> {s}"); S = s; } }
        public class Lru(int cap) { private readonly LinkedList<int>? _x = null; private readonly List<int> _o = new(); public string T(int k) { _o.Remove(k); _o.Insert(0, k); if (_o.Count > cap) _o.RemoveAt(_o.Count - 1); return string.Join("", _o); } }
        """;

    [Theory]
    [InlineData("bank", """
        var b = new Bank(); b.Dep(10.5m); L("" + b.With(3) + b.With(100) + b.Balance + string.Join(";", b.Log)); M(() => { b.Dep(-1); return ""; });
        """)]
    [InlineData("cart", """
        var c = new Cart(); c.Add("a", 1.5m); c.Add("A", 2m, 2); c.Add("b", 1m); L("" + c.Total + c.Items);
        """)]
    [InlineData("undo", """
        var u = new Undo<string>("a"); u.Set("b"); u.Set("c"); u.Back(); u.Back(); L(u.Cur + u.Back() + u.Fwd() + u.Cur); u.Set("z"); L("" + u.Fwd() + u.Cur);
        """)]
    [InlineData("lex", """
        L("" + new Lx("2+3*(4-1)/2").Expr()); M(() => "" + new Lx("2+").Expr());
        """)]
    [InlineData("inv", """
        var i = new Inv(); i.To(St.Sent); i.To(St.Draft); L("" + i.S); M(() => { i.To(St.Paid); return ""; });
        """)]
    [InlineData("gm", """
        var g = new Gm(); g.Play(0, 0); g.Play(1, 0); g.Play(0, 1); g.Play(1, 1); L("" + g.Play(0, 0) + (g.Win() == null)); g.Play(0, 2); L("" + g.Win() + g);
        """)]
    [InlineData("lru", """
        var l = new Lru(2); L(l.T(1) + l.T(2) + l.T(1) + l.T(3));
        """)]
    public void Classes_people_write_run_as_in_dotnet(string name, string body) => Same(name, Classes_people_writeTypes, body);

    // Conversions and operators of the app's own types, wherever C# applies them; base.ToString(); generic [ClientOnly] methods called by data types; records of one family compared.
    private const string Conversions_and_operators_of_your_ownTypes = """
        public record Eur(decimal A) { public static implicit operator Eur(decimal d) => new(d); public static implicit operator decimal(Eur e) => e.A; }
        public readonly record struct Id(int V) { public static implicit operator Id(int d) => new(d); public static implicit operator int(Id e) => e.V; }
        public record struct Em(string V) { public static implicit operator string(Em e) => e.V; public static implicit operator Em(string e) => new(e); }
        public struct Mt { public double V { get; set; } public static implicit operator Mt(double d) => new() { V = d }; public static Mt operator +(Mt a, Mt b) => new() { V = a.V + b.V }; public static Mt operator ++(Mt a) => new() { V = a.V + 1 }; public static Mt operator -(Mt a) => new() { V = -a.V }; public static bool operator <(Mt a, Mt b) => a.V < b.V; public static bool operator >(Mt a, Mt b) => a.V > b.V; public override string ToString() => V + "m"; }
        public class A { public int V { get; set; } = 1; public override string ToString() => "A" + V; } public class B : A { public override string ToString() => "B/" + base.ToString(); } public class B3 : B { public override string ToString() => "3" + base.ToString(); }
        public record Ra(int X) { public override string ToString() => "ra" + X; } public record Rb(int X, string Z) : Ra(X) { public override string ToString() => "rb" + base.ToString() + Z; }
        public class U1 { public int V { get; set; } = 2; public int A() => Hz.Id(V); public int W => Hz.Id(V) + 1; } public static class Dummy { }
        [ClientOnly] public static partial class Hz { public static T Id<T>(T x) => x; public static int Q() => 1; public static string Tx<T>(T x) => "<" + x + ">"; public static string Pair<A2, B2>(A2 a, B2 b) => Tx(a) + Tx(b); }
        public class Hh { public Mt? Q { get; set; } public Eur? E { get; set; } }

        public abstract record Sh0; public record Sq(int S) : Sh0; public record Ci(int R) : Sh0; public record Gp(Sh0 A, Sh0? B) : Sh0; public record Sh1(int A); public record Sh2(int A, int B) : Sh1(A); public enum Co1 { A, B }
        public class Bx<T>(T v) { public T V { get; } = v; public string Sh() => Hz.Tx(V) + "/" + Hz.Id(3); public string Tw() => Hz.Pair(V, "p"); } public class Ob { public override string ToString() => "ob:" + base.ToString(); } public struct St2 { public override string ToString() => "st:" + base.ToString(); }
        """;

    [Theory]
    [InlineData("1", """
        Id i = 3; int q = i; L(q + ""); L("" + Math.Max(i, 1) + "abcdef".Substring(i)); var a = new int[5]; a[i] = i; L(string.Join(",", a)); var l = new List<int> { i, 4 }; L("" + l[0] + l.Contains(i)); var d = new Dictionary<int, string> { [i] = "x" }; L(d[i] + d.ContainsKey(3)); int? n = i; long w = i; decimal m = i; L("" + n + w + m); for (int k = i; k > 0; k--) L("" + k); int[] c = [i, i]; L("" + c.Sum()); (int, long) t = (i, i); L("" + t); Func<int> f = () => i; L("" + f()); int G(Id z) { return z; } L("" + (G(i) + 1)); Em e = "me@x"; string s = e; L(s.Length + "" + string.Equals(e, "me@x")); int? u = null; u ??= i; L("" + u);
        """)]
    [InlineData("2", """
        Eur e; decimal d = 1.5m, f = 3; Mt t = 2; int i = 5; var b = true; e = (d); L(e + ""); e = (b ? d : f); L(e + ""); var l = new List<Eur> { (d), ((f)) }; L("" + l[1]); var h = new Hh(); h.E = (f); L("" + h.E); L("" + (t + (i))); decimal q = (e); L("" + (q + 1)); e = d!; L("" + e); e = unchecked(d); L("" + e); Id id = (i); L("" + id); e = d = f; L("" + e + d); e = (d = 7); L("" + e);
        """)]
    [InlineData("2b", """
        public static async Task<string> Run() { Eur e = (await Z()); Eur g = await Z(); return "" + e + g; } static async Task<decimal> Z() { await Task.Delay(1); return 2.5m; }
        """)]
    [InlineData("3", """
        L(new B() + "" + new B3() + new Rb(1, "z") + new B().ToString()); A x = new B3(); L($"{x}");
        """)]
    [InlineData("4", """
        L("" + new U1().A() + new U1().W);
        """)]
    [InlineData("5", """
        private static partial T Pd<T>(T t); private static partial T Pd<T>(T t) => t; public static string Run() => Pd("z") + Pd(3);
        """)]
    [InlineData("6", """
        Mt? n = null; Mt q = 2; n += q; L("" + (n == null)); var h = new Hh(); h.Q += 1; L("" + (h.Q == null)); h.Q = 3; h.Q += 1; L("" + h.Q); n = 1; n += null; L("" + (n == null));
        """)]
    [InlineData("7", """
        Id? i = 4; int? j = i; L("" + j + (j + 1)); i = null; j = i; L("" + (j == null)); int? z = 5; Id? y = z; L("" + y);
        """)]
    [InlineData("8", """
        int i = 6; L("" + (Eur)5 + (Eur)i + (Eur)5L + (Id)'c' + (Eur)2.5m + (int)(Id)7 + (long)new Id(8) + (decimal)new Eur(2m) + (int)new Eur(2.7m)); double d = 2.9; L("" + (Id)(int)d);
        """)]
    [InlineData("9", """
        Eur? ne = null; Eur e = 4m; decimal q = ne ?? e; L("" + q); ne = 6m; q = ne ?? e; L("" + q);
        """)]
    [InlineData("11", """
        (decimal, int) x = (1m, 1); var z = (new Eur(5m), new Id(6)); x = z; L("" + x);
        """)]
    [InlineData("13", """
        static int R(ref int x) { L2.Add("in"); return 1; } static readonly List<string> L2 = new(); public static string Run() { var a = new int[0]; try { R(ref a[0]); } catch (Exception e) { return L2.Count + e.Message; } return "no"; }
        """)]
    [InlineData("14", """
        var inv = CultureInfo.InvariantCulture; M(() => DateTime.ParseExact("10:05 p", "h:mm t", inv).ToString("HH:mm", inv)); M(() => DateTime.ParseExact("10:05 P", "h:mm t", inv).ToString("HH:mm", inv)); M(() => DateTime.ParseExact("10:05 pm", "h:mm tt", inv).ToString("HH:mm", inv));
        """)]
    [InlineData("15", """
        var inv = CultureInfo.InvariantCulture; M(() => DateOnly.ParseExact("2024-06-01 10:00:00Z", "u", inv).ToString("yyyyMMdd", inv));
        """)]
    [InlineData("ref1", """
        Mt? a = 2; Mt q = 5; L("" + (a + 1) + (-a) + (a < q)); a = null; L("" + (a + 1 == null) + (a < q));
        """)]
    [InlineData("ref2", """
        Mt t = 4; t++; ++t; L("" + t + t++ + t);
        """)]
    [InlineData("ref3", """
        Id? i = 3; int j = i ?? 0; Id k = i ?? 9; L("" + j + k); i = null; j = i ?? 0; L("" + j); decimal? nn = null; Eur e = nn ?? 2m; L("" + e);
        """)]
    [InlineData("ref4", """
        var q = "5"; switch (q) { case string s when int.TryParse(s, out var v) && v > 3: L("v" + v); break; default: L("d"); break; }
        """)]
    [InlineData("ref5", """
        static IEnumerable<int> Y(string s) { yield return int.TryParse(s, out var v) ? v : -1; yield return v + 1; } public static string Run() => string.Join(",", Y("4"));
        """)]
    [InlineData("hier", """
        var s = new Sq(2) as Sh0; L("" + (s == new Sq(2)) + (s == new Sq(3)) + (s == new Ci(2)) + (new Ci(2) == s) + (new Sq(1) != s) + s.Equals(new Sq(2))); var l = new List<Sh0> { new Sq(1), new Ci(1), new Sq(1), new Ci(1), new Gp(new Sq(1), null), new Gp(new Sq(1), null), new Gp(new Ci(1), null) }; L("" + l.Distinct().Count() + l.Contains(new Ci(1)) + l.IndexOf(new Gp(new Ci(1), null))); var d = new Dictionary<Sh0, int> { [new Sq(1)] = 5 }; L("" + d.ContainsKey(new Ci(1)) + d[new Sq(1)]); Sh0? n = null; L("" + (n == s) + (n == null)); L("" + (new Sh1(1) == new Sh2(1, 2)) + (new Sh2(1, 2) == new Sh2(1, 2)) + (((Sh1)new Sh2(1, 2)) == new Sh2(1, 2)) + new HashSet<Sh1> { new(1), new Sh2(1, 2), new Sh2(1, 2) }.Count);
        """)]
    [InlineData("concat", """
        int? n = null; L(string.Concat("a", 1, 'c') + string.Concat("x", (object?)null) + string.Concat(1, 2) + string.Concat("d", 2.5m, true, Co1.B) + string.Concat("q", n));
        """)]
    [InlineData("casts", """
        long w = 5; double z = 2.9; decimal m = 3.7m; L("" + (Id)w + (Id)z + (Id)m + (Eur)w + (Mt)3 + (Mt)2.5f); int? nn = 4; L("" + (Id?)nn + (int?)(Id?)new Id(3)); Id? q = null; L("" + ((int?)q == null)); M(() => "" + (int)q);
        """)]
    [InlineData("convinc", """
        Id i = 3; i++; ++i; L("" + i); i += 2; L("" + i); int k = i++; L("" + k + i);
        """)]
    [InlineData("lifted2", """
        Mt? a = 2; a++; L("" + a); a = null; a++; L("" + (a == null)); Id? i = 3; i += 4; L("" + i); i = null; i += 4; L("" + (i == null)); Eur? e = 4m; e += 1m; L("" + e); double? dd = 2; Mt? x = dd; L("" + x);
        """)]
    [InlineData("coal", """
        Id? i = null; double r = i ?? 3.5; L("" + r); i = 4; r = i ?? 3.5; L("" + r); Id p = 5; int j = 0; j = p; p = j = 9; L("" + p + j); long g = p; L("" + g); Id? oo = null; oo ??= 8; L("" + oo); int f = b1() ? p : 3; L("" + f); int sw = j switch { 9 => p, _ => 2 }; L("" + sw); bool b1() => true;
        """)]
    [InlineData("generics", """
        L("" + new Bx<string>("q").Sh() + new Bx<int>(4).Sh() + new Bx<int>(4).Tw());
        """)]
    [InlineData("generics2", """
        static string W<T>(T x) where T : notnull => new Bx<T>(x).Sh() + new U1().A(); public static string Run() => W(3) + W("s");
        """)]
    [InlineData("switchwhen", """
        static string F(object o, string t) => ""; public static string Run() { var r = ""; foreach (var t in new[] { "5", "x", "30" }) switch (t) { case var s when int.TryParse(s, out var v) && v > 9: r += "big" + v; break; case { Length: 1 } u when int.TryParse(u, out var v): r += "small" + v; break; default: r += "no"; break; } return r; }
        """)]
    [InlineData("objstr", """
        L(new Ob().ToString() + new St2());
        """)]
    public void Conversions_and_operators_of_your_own_run_as_in_dotnet(string name, string body) => Same(name, Conversions_and_operators_of_your_ownTypes, body);

    // Equals across a family of records, and every standard format read back.
    private const string Families_and_standard_formatsTypes = """
        public abstract record Sh0; public record Sq(int S) : Sh0; public record Ci(int R) : Sh0;
        """;

    [Theory]
    [InlineData("eq", """
        Sh0 s = new Sq(2); var q = new Sq(2); L("" + s.Equals(q) + q.Equals(s) + s.Equals(new Ci(2)) + q.Equals(new Sq(1)));
        """)]
    [InlineData("letters", """
        var inv = CultureInfo.InvariantCulture; var d = new DateTime(2024, 6, 1, 10, 0, 0);
        var ot = d.ToString("o", inv); M(() => DateOnly.ParseExact(ot, "o", inv) + ""); 
        M(() => DateOnly.ParseExact(d.ToString("s", inv), "s", inv).ToString("yyyyMMdd", inv));
        M(() => DateOnly.ParseExact(d.ToString("u", inv), "u", inv).ToString("yyyyMMdd", inv));
        M(() => TimeOnly.ParseExact(d.ToString("s", inv), "s", inv).ToString("HHmmss", inv));
        M(() => TimeOnly.ParseExact(d.ToString("u", inv), "u", inv).ToString("HHmmss", inv));
        M(() => DateOnly.ParseExact(d.ToString("g", inv), "g", inv).ToString("yyyyMMdd", inv));
        M(() => TimeOnly.ParseExact(d.ToString("g", inv), "g", inv).ToString("HHmmss", inv));
        M(() => DateOnly.ParseExact("2024-06-01 10:00:00Z", "yyyy-MM-dd HH:mm:ss'Z'", inv).ToString("yyyyMMdd", inv));
        """)]
    [InlineData("letters2", """
        var inv = CultureInfo.InvariantCulture; var d = new DateTime(2024, 6, 1, 10, 0, 0);
        foreach (var f in new[] { "o", "O", "r", "R", "s", "u", "d", "D", "f", "F", "g", "G", "m", "M", "y", "Y", "t", "T" }) { var x = d.ToString(f, inv); M(() => f + DateOnly.ParseExact(x, f, inv).ToString("yyyyMMdd", inv).Substring(4)); M(() => f + TimeOnly.ParseExact(x, f, inv).ToString("HHmmss", inv)); }
        """)]
    public void Families_and_standard_formats_run_as_in_dotnet(string name, string body) => Same(name, Families_and_standard_formatsTypes, body);

    // Shadowed fields, captured parameters, order of initializers, structs with fields, closures over fields, iterators and generics with state.
    private const string State_in_classesTypes = """
        public class Sh1 { protected int V = 1; public int Bv() => V; } public class Sh2 : Sh1 { protected new int V = 2; public int Dv() => V * 10 + base.V; public void Up() { V++; base.V--; } }
        public class Pp(int n) { public int N { get; set; } = n; public int M() => N + n; public int n2 = n * 2; } public class Pq(int n) : Pp(n + 1) { public int Q() => n * 100 + M(); }
        public class Th { private int _a = 1; private readonly int _b; public Th(int x) { _a = 5; _b = 10 / x; } public int S => _a + _b; }
        public class Or { public static readonly List<string> Log = new(); private int _x = T("x"); public int Y { get; set; } = T("y"); private int _z = T("z"); public Or() { T("ctor"); _x += _z; } private static int T(string s) { Log.Add(s); return 1; } public int X => _x; }
        public class Self { public Self? Next; public int Id; private Self? _p; public void Link(Self o) { Next = o; o._p = this; } public int Up() => _p is { Id: var i } ? i : -1; public override string ToString() => $"{Id}>{Next?.Id}"; }
        public struct Ms { private int[] _a; private int _n; public Ms(int k) { _a = new int[k]; } public void Add(int x) { _a[_n++] = x; } public int N => _n; public int At(int i) => _a[i]; public readonly int Rn() => _n; }
        public class Im(IEnumerable<int> xs) { private readonly int[] _a = xs.ToArray(); private readonly Lazy2 _z = new(); public int Sum() { var s = 0; foreach (var x in _a) s += x; return s; } public int Zz() => _z.Get(); } public class Lazy2 { private int? _v; public int Get() => _v ??= 42; }
        public class Ip { public required string Name; public int Age { get; init; } private readonly DateTime _at = DateTime.UnixEpoch; public string W() => Name + Age + _at.Year; }
        public class Ac { private Action? _a; private Func<int, int> _f = x => x + 1; public void Set(Action a) => _a = a; public void Go() { _a?.Invoke(); _a!(); } public int F(int x) => _f(x); public event2 E = null!; } public class event2 { }
        public class Cl { private int _c; public List<Func<int>> Fs() { var l = new List<Func<int>>(); for (var i = 0; i < 3; i++) { var j = i; l.Add(() => _c += j); } return l; } public int C => _c; public async Task<int> A() { _c = 1; await Task.Delay(1); _c++; return _c; } }
        public record Rc(int A) { private List<int> _l = new(); public int N => _l.Count; public Rc Add() { var r = this with { A = A + 1 }; r._l.Add(1); return r; } } public record Rd2(int A, int B = 5) : Rc(A) { public string? T; }
        public class Gs<T> { private static readonly List<int> no = new(); public static int Ct => 1; private T[] _a = new T[2]; private int _n; public void Add(T x) { if (_n == _a.Length) { var b = new T[_n * 2]; for (var i = 0; i < _n; i++) b[i] = _a[i]; _a = b; } _a[_n++] = x; } public T this2(int i) => _a[i]; public int Len => _a.Length; public T[] All() => _a.Take(_n).ToArray(); public void Swap(int i, int j) => (_a[i], _a[j]) = (_a[j], _a[i]); }
        public class Ls<T> { private Nn? _h; private class Nn { public T V; public Nn? X; public Nn(T v, Nn? x) { V = v; X = x; } } public void Push(T v) => _h = new Nn(v, _h); public IEnumerable<T> Each() { for (var n = _h; n != null; n = n.X) yield return n.V; } public void Rev() { Nn? p = null; while (_h != null) { var n = _h.X; _h.X = p; p = _h; _h = n; } _h = p; } }
        public static class Ext { }
        public class Bg<T> { public T? A; public bool Set; public Bg<T> With(T x) { var c = (A, Set); (A, Set) = (x, true); return new Bg<T> { A = c.A, Set = c.Set }; } public static bool operator ==(Bg<T> a, Bg<T> b) => a.Set == b.Set; public static bool operator !=(Bg<T> a, Bg<T> b) => !(a == b); public override bool Equals(object? o) => false; public override int GetHashCode() => 0; }
        """;

    [Theory]
    [InlineData("shadow", """
        var a = new Sh2(); L("" + a.Bv() + a.Dv()); a.Up(); L("" + a.Bv() + a.Dv());
        """)]
    [InlineData("primary", """
        var p = new Pp(3); p.N = 10; L("" + p.M() + p.n2); var q = new Pq(3); L("" + q.Q() + q.N + q.n2);
        """)]
    [InlineData("throws", """
        M(() => "" + new Th(0).S); L("" + new Th(2).S);
        """)]
    [InlineData("order", """
        L("" + new Or().X + string.Join(",", Or.Log)); new Or(); L("" + Or.Log.Count);
        """)]
    [InlineData("self", """
        var a = new Self { Id = 1 }; var b = new Self { Id = 2 }; a.Link(b); b.Link(a); L(a + " " + b + b.Up() + new Self().Up()); a.Next!.Next!.Id = 7; L("" + a.Id);
        """)]
    [InlineData("mutstruct", """
        var s = new Ms(3); s.Add(5); var t = s; t.Add(6); L("" + s.N + t.N + s.At(1) + t.Rn()); s.Add(9); L("" + t.At(1)); M(() => { var d = default(Ms); d.Add(1); return ""; });
        """)]
    [InlineData("im", """
        var i = new Im(new List<int> { 1, 2, 3 }.Where(x => x > 1)); L("" + i.Sum() + i.Zz() + i.Zz());
        """)]
    [InlineData("req", """
        var x = new Ip { Name = "n", Age = 3 }; L(x.W());
        """)]
    [InlineData("act", """
        var n = 0; var a = new Ac(); M(() => { a.Go(); return ""; }); a.Set(() => n++); a.Go(); L("" + n + a.F(4));
        """)]
    [InlineData("clos", """
        var c = new Cl(); foreach (var f in c.Fs()) f(); L("" + c.C + c.Fs()[2]() + c.C);
        """)]
    [InlineData("clasync", """
        public static async Task<string> Run() { var c = new Cl(); var t = c.A(); var a = c.C; var r = await t; return "" + a + r + c.C; }
        """)]
    [InlineData("rec", """
        var r = new Rc(1); var s = r.Add(); L("" + r.N + s.N + s + (r == new Rc(1)) + (r with { } == r)); var d = new Rd2(1) { T = "q" }; L("" + d + (d == d with { }) + (d == new Rd2(1) { T = "z" }));
        """)]
    [InlineData("gs", """
        var g = new Gs<string>(); foreach (var w in "a b c d e".Split(' ')) g.Add(w); g.Swap(0, 4); L(string.Join("", g.All()) + g.Len + Gs<int>.Ct); var h = new Gs<decimal>(); h.Add(1.5m); L("" + h.this2(0) + h.this2(1)); M(() => "" + h.this2(5));
        """)]
    [InlineData("ls", """
        var l = new Ls<int>(); l.Push(1); l.Push(2); l.Push(3); L(string.Join(",", l.Each())); l.Rev(); L(string.Join(",", l.Each()));
        """)]
    [InlineData("bg", """
        var b = new Bg<int>(); var o1 = b.With(4); L("" + b.A + b.Set + o1.A + o1.Set + (b == o1) + (b != o1));
        """)]
    public void State_in_classes_run_as_in_dotnet(string name, string body) => Same(name, State_in_classesTypes, body);

    // Enums, text, argument checks, order and method groups at their edges.
    private const string Everyday_edgesTypes = """
        public enum Lv { Lo = -1, Mid, Hi } [Flags] public enum Pm : byte { None, R = 1, W = 2, X = 4, All = 7 }
        public class Item2 : IComparable<Item2> { public string N = ""; public int P; public int CompareTo(Item2? o) => P - (o?.P ?? 0); }
        """;

    [Theory]
    [InlineData("enums", """
        L(string.Join(",", Enum.GetValues<Lv>()) + string.Join(",", Enum.GetNames<Pm>()) + (Pm.All.HasFlag(Pm.W)) + Enum.TryParse<Pm>("r, w", true, out var p) + p + Enum.TryParse<Pm>("256", out p) + p + Enum.TryParse<Lv>("-1", out var l) + l + Enum.TryParse<Lv>("Lo,Mid", out l) + (int)l); foreach (var v in Enum.GetValues<Lv>()) L($"{v}={(int)v}"); var all = Enum.GetValues<Lv>(); all[0] = Lv.Hi; L("" + Enum.GetValues<Lv>()[0]);
        """)]
    [InlineData("strs", """
        var s = "héllo"; L(s.Insert(0, "").Remove(0, 0) + string.Concat("a", 1, 'c') + string.Concat("x", (object?)null, 2.5) + string.Concat(1, 2));
        """)]
    [InlineData("strs2", """
        L(new string("abc".Reverse().ToArray()) + new string('x', 3).ToUpper()); char[] c = "hey".ToCharArray(); c[0] = 'H'; L(new string(c)); L(string.Concat(Enumerable.Repeat("ab", 3)));
        """)]
    [InlineData("thr", """
        var n = 5; M(() => { ArgumentOutOfRangeException.ThrowIfGreaterThan(n, 3, nameof(n)); return ""; }); try { ArgumentNullException.ThrowIfNull((object?)null, "z"); } catch (ArgumentNullException e) { L("t" + e.Message); } try { ArgumentException.ThrowIfNullOrEmpty("", "z"); } catch (ArgumentNullException) { L("no"); } catch (ArgumentException e) { L("a" + e.Message); } try { Enum.Parse<Lv>("zz"); } catch (ArgumentException e) { L(e.Message); } try { bool.Parse("zz"); } catch (FormatException e) { L(e.Message); } try { "abc".Remove(9); } catch (ArgumentOutOfRangeException e) { L(e.Message); } try { Enum.Parse<Pm>("999"); } catch (OverflowException e) { L(e.Message); }
        """)]
    [InlineData("order", """
        var l = new List<Item2> { new() { N = "b", P = 2 }, new() { N = "a", P = 1 }, new() { N = "c", P = 2 } }; L(string.Concat(l.Order().Select(x => x.N)) + l.Max()!.N + l.Min()!.N + string.Concat(l.OrderByDescending(x => x).ThenBy(x => x.N).Select(x => x.N))); l.Sort(); L(string.Concat(l.Select(x => x.N)));
        """)]
    [InlineData("group", """
        var w = new List<string> { "b", "", "A" }; L("" + w.Count(string.IsNullOrEmpty) + string.Join(",", w.Select(x => x.ToUpper())) + string.Join(",", new[] { 1.4, 2.6 }.Select(Math.Floor)) + string.Join(",", new[] { "1", "2" }.Select(long.Parse))); var set = new HashSet<string>(w); L("" + w.All(set.Contains) + w.Where(set.Add).Count()); List<int>? z = null; M(() => { Action<int> a = z!.Add; return ""; }); Func<string, string, bool> eq = string.Equals; L("" + eq("a", "a")); Comparison<string> c = string.CompareOrdinal; L("" + (c("a", "b") < 0)); Action<string> sink = w.Add; w = new List<string>(); sink("q"); L("" + w.Count);
        """)]
    [InlineData("sbl", """
        var sb = new StringBuilder(); var i = 0; sb.Append($"{i++}{i++}{sb.Length}").Append($"{(i > 1 ? "y" : "n"),3}|{i:D3}"); L(sb.ToString()); sb.Append($"").Append($"x"); L("" + sb.Length); StringBuilder? nb = null; M(() => { nb!.Append($"a{i++}"); return ""; }); L("" + i);
        """)]
    [InlineData("nul", """
        int? a = null; double? d = 2.345; L("" + a?.ToString("D3") + d?.ToString("F1", CultureInfo.InvariantCulture) + (a?.ToString() == null) + a.GetValueOrDefault(3).ToString("D2")); DateTime? t = new DateTime(2024, 5, 6); L(t?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) + t.GetValueOrDefault().Day);
        """)]
    public void Everyday_edges_run_as_in_dotnet(string name, string body) => Same(name, Everyday_edgesTypes, body);

    // State only a constructor, an override or an operator uses, through a method nothing names; a struct's iterator, async method and getter on a copy; static fields that throw.
    private const string State_reached_indirectlyTypes = """
        public class I1 { private int n; public int Out; public I1() { Reset(); } void Reset() { n++; Out = n; } }
        public class Cntr { private int k = 10; public int Up() { k++; return k; } } public abstract class Anim { public abstract string Say(); public override string ToString() => "an:" + Say(); } public class Dog : Anim { Cntr c = new(); public override string Say() => "w" + c.Up(); }
        public class Opn { private int _q = 2; private int Bump() => ++_q; public static int operator +(Opn a, int b) => a.Bump() + b; public static implicit operator int(Opn a) => a.Bump() * 100; } public class Pap { private int V { get; set; } = 6; int Z() => V; public int W { get; } public Pap() { W = Z(); } }
        public class Lexer(string s) { private int _i; public string? Next() { while (_i < s.Length && s[_i] == ' ') _i++; if (_i >= s.Length) return null; var from = _i; while (_i < s.Length && s[_i] != ' ') _i++; return s[from.._i]; } } public class Parser { private readonly List<string> _t = new(); public Parser(string s) { var l = new Lexer(s); while (l.Next() is { } t) _t.Add(t); } public string All => string.Join("|", _t); }
        public struct SI { public int N; public IEnumerable<int> E() { N++; yield return N; } public async Task B() { N = 50; await Task.CompletedTask; } public int Nx => ++N; }
        public class Bad { public static readonly int V = int.Parse("x"); public static readonly int W = 3; } public class Ord { public static readonly int A = B + 1; public static readonly int B = 2; }
        public struct Pq { public int X; } public class Hb { public Pq F; public int Rst() { F = new Pq { X = 100 }; return 1; } } public class Hg { public readonly SI R; public SI P { get; set; } }
        public class Repo<T, K> where K : notnull { private readonly Dictionary<K, T> all = new(); public void Put(K k, T v) => all[k] = v; public virtual int Cnt => all.Count; public virtual string Txt => $"{all.Count}{typeof(T).Name}"; public static int Sz => 4; }
        """;

    [Theory]
    [InlineData("init", """
        L("" + new I1().Out + new Dog() + new Pap().W); L("" + (new Opn() + 1)); int z = new Opn(); L("" + z);
        """)]
    [InlineData("lexer", """
        L(new Parser("a bb  c").All);
        """)]
    [InlineData("siter", """
        var s = new SI { N = 1 }; var e = s.E(); L(string.Join(",", e) + string.Join(",", e) + s.N);
        """)]
    [InlineData("sasync", """
        public static async Task<string> Run() { var s = new SI { N = 1 }; await s.B(); return "" + s.N; }
        """)]
    [InlineData("sget", """
        var h = new Hg { P = new SI { N = 3 } }; L("" + h.P.Nx + h.P.N + h.R.Nx + h.R.N); var l = new List<SI> { new SI { N = 5 } }; L("" + l[0].Nx + l[0].N); var a = new[] { new SI() }; L("" + a[0].Nx + a[0].N);
        """)]
    [InlineData("stat2", """
        try { L("" + Bad.V); } catch (FormatException) { L("fmt"); } catch (TypeInitializationException e) { L("tie" + e.Message); }
        """)]
    [InlineData("repl", """
        var b = new Hb(); b.F.X = b.Rst(); L("" + b.F.X); b.F.X += b.Rst(); L("" + b.F.X);
        """)]
    [InlineData("gvirt", """
        var r = new Repo<string, int>(); r.Put(1, "a"); L("" + r.Cnt + r.Txt + Repo<int, int>.Sz);
        """)]
    public void State_reached_indirectly_run_as_in_dotnet(string name, string body) => Same(name, State_reached_indirectlyTypes, body);

    // A data type's methods passed as delegates, its indexers, exceptions with properties, static { get; } = values, and arrays copied and resized.
    private const string Method_groups_indexers_and_arraysTypes = """
        public class Sh { public int K = 2; public int Dbl(int x) => x * K; public static string Neg(int x) => "-" + x; public void Log(int x) { K += x; } public IEnumerable<int> All(int[] a) => a.Select(Dbl); public virtual string V(int x) => "v" + x; }
        public class Sh2 : Sh { public override string V(int x) => "w" + x + K; }
        public struct Ct { public int N; public int Next(int x) => N += x; public static Ct Up(Ct c) { c.N++; return c; } }
        public class AppEx : Exception { public int Code { get; } public string? Hint { get; init; } public AppEx(string m, int code) : base(m + "!") { Code = code; } }
        public class Sub(string m, List<string> all) : AppEx(m, all.Count) { public List<string> All { get; } = all; public DateTime At { get; set; } = new(2024, 1, 2); }
        public class Col { public string Name { get; } public Col(string n) { Name = n; } public static Col Blue { get; } = new("blue"); public static readonly List<Col> All = new() { Blue, new("red") }; }
        public class Grid { private readonly int[] _c = new int[6]; public int this[int x, int y] { get => _c[y * 3 + x]; set => _c[y * 3 + x] = value; } public string this[string k] => k + _c.Sum(); }
        public class Bag<T> { private readonly List<T> _l = new(); public void Add(T x) => _l.Add(x); public T this[int i] { get { return _l[i]; } set { _l[i] = value; } } }
        public class Hold { public Ct F; public int Rst() { F = new Ct { N = 100 }; return 1; } } public class Shelf { public Bag<int> B { get; } = new(); }
        """;

    [Theory]
    [InlineData("groups", """
        var s = new Sh(); var a = new[] { 1, 2 }; L(string.Join(",", a.Select(s.Dbl)) + string.Join(",", a.Select(Sh.Neg)) + string.Join(",", s.All(a))); a.ToList().ForEach(s.Log); L("" + s.K);
        Sh v = new Sh2(); Func<int, string> f = v.V; v = new Sh(); L(f(1) + v.V(2)); Sh? no = null; M(() => { Func<int, int> g = no!.Dbl; return "x"; });
        var c = new Ct { N = 1 }; Func<int, int> n = c.Next; n(1); L("" + n(1) + c.N); var cs = new List<Ct> { c }; L("" + cs.Select(Ct.Up).First().N + cs[0].N);
        """)]
    [InlineData("ex", """
        try { throw new AppEx("m", 5) { Hint = "h" }; } catch (AppEx e) when (e.Code == 5) { L(e.Message + e.Code + e.Hint); }
        try { throw new Sub("s", new() { "a", "b" }); } catch (AppEx e) { L(e.Message + e.Code + (e.Hint ?? "null") + (e is Sub { All: var q } b ? string.Join(",", q) + b.At.Year : "")); }
        """)]
    [InlineData("stat", """
        L(Col.Blue.Name + Col.All.Count + ReferenceEquals(Col.Blue, Col.All[0]));
        """)]
    [InlineData("index", """
        var g = new Grid(); g[1, 1] = 4; g[1, 1] += 3; g[0, 0]++; L("" + g[1, 1] + g[0, 0] + g["s"]); M(() => "" + g[9, 9]); var b = new Bag<string>(); b.Add("x"); b[0] += "y"; L(b[0]); M(() => b[3]); var bi = new Bag<int?>(); bi.Add(null); bi[0] ??= 4; L("" + bi[0]);
        var sh = new Shelf(); sh.B.Add(3); sh.B[0] *= 5; L("" + sh.B[0] + (sh.B[0] = 8) + sh.B[0]--  + sh.B[0]);
        """)]
    [InlineData("arrays", """
        int[] a = { 1, 2, 3 }, b = new int[2]; Array.Copy(a, b, 2); L(string.Join(",", b)); Array.Copy(a, 0, a, 1, 2); L(string.Join(",", a)); a.CopyTo(new int[5], 1); Array.Resize(ref a, 5); L(string.Join(",", a)); Array.Resize(ref a, 1); L("" + a.Length); var d = (int[])a.Clone(); d[0] = 9; L("" + a[0] + d[0]);
        var l = new List<int> { 1, 2, 3 }; l.CopyTo(0, b, 1, 1); L(string.Join(",", b)); int[]? no = null;
        void T(Action x) { try { x(); L("ok"); } catch (ArgumentOutOfRangeException e) { L("range" + e.Message); } catch (ArgumentNullException e) { L("null" + e.Message); } catch (ArgumentException e) { L("arg" + e.Message); } }
        T(() => Array.Copy(a, b, -1)); T(() => Array.Copy(a, new int[9], 5)); T(() => Array.Copy(l.ToArray(), b, 3)); T(() => Array.Copy(no!, b, 1)); T(() => Array.Copy(a, no!, 1)); T(() => Array.Copy(a, -1, b, 0, 1)); T(() => Array.Copy(a, 0, b, -1, 1)); T(() => a.CopyTo(b, -1)); T(() => l.CopyTo(b)); T(() => l.CopyTo(no!)); T(() => l.CopyTo(2, b, 0, 2)); T(() => l.CopyTo(-1, b, 0, 1)); T(() => l.CopyTo(0, b, 1, 2)); T(() => Array.Resize(ref a, -1)); Array.Resize(ref no, 2); L("" + no!.Length);
        """)]
    [InlineData("arrstruct", """
        var a = new[] { new Ct { N = 1 } }; var b = new Ct[2]; Array.Copy(a, b, 1); b[0].N = 5; var c = (Ct[])a.Clone(); c[0].N = 7; Array.Resize(ref b, 3); b[2].N++; L("" + a[0].N + b[0].N + b[2].N);
        """)]
    [InlineData("repl", """
        void Z(ref int x, Hold h) { h.Rst(); x += 5; } var b = new Hold(); b.F.Next(b.Rst()); L("" + b.F.N); b.F.N = 1; Z(ref b.F.N, b); L("" + b.F.N);
        """)]
    public void Method_groups_indexers_and_arrays_run_as_in_dotnet(string name, string body) => Same(name, Method_groups_indexers_and_arraysTypes, body);

    // Random numbers in their range; exceptions whose constructors call each other; a generic base's computed properties.
    private const string Random_and_own_exceptionsTypes = """
        public record Rk(int A); public class J1(int age) { public int Age => age; } public class Tn { public int B { get; set; } public (int, int) K => (B, 1); }
        public abstract class Bx<T> { protected readonly List<T> L = new(); public abstract string S { get; } } public class Bi : Bx<int> { public Bi() { L.Add(3); } public override string S => string.Join(",", L) + L.Contains(3); }
        public class NotFound(string what) : Exception { public string What { get; } = what; } public class Limit : Exception { public decimal Max { get; private set; } public Limit(decimal max) => Max = max; public Limit() : this(1.5m) { } }
        """;

    [Theory]
    [InlineData("rnd", """
        var r = new Random(); var ok = true; for (var i = 0; i < 200; i++) { var x = r.Next(5); var y = Random.Shared.Next(-3, 3); var z = r.NextDouble(); ok &= x is >= 0 and < 5 && y is >= -3 and < 3 && z is >= 0 and < 1 && r.Next() >= 0; } L("" + ok + r.Next(4, 5)); M(() => "" + r.Next(-1)); M(() => "" + r.Next(3, 1)); try { r.Next(3, 1); } catch (ArgumentOutOfRangeException) { L("range"); }
        """)]
    [InlineData("gen", """
        Bx<int> b = new Bi(); L(b.S);
        """)]
    [InlineData("exs", """
        try { throw new NotFound("k"); } catch (NotFound e) { L(e.What + e.Message); } try { throw new Limit(); } catch (Limit e) { L($"{e.Max}"); } try { throw new Limit(2m); } catch (Exception e) when (e is Limit { Max: > 1 } l) { L($"{l.Max}"); }
        """)]
    public void Random_and_own_exceptions_run_as_in_dotnet(string name, string body) => Same(name, Random_and_own_exceptionsTypes, body);

    // A type's static fields made together and in order; readonly structs in dictionaries; iterator getters; exceptions made by exceptions, and generic ones; Deconstruct's fields.
    private const string Static_state_exceptions_and_gettersTypes = """
        public readonly record struct Money(decimal Amt) { public Money Add(Money o) => new(Amt + o.Amt); public static Money Of(decimal d) => new(d); }
        public readonly struct Rs(int n) { public int N => n; public int With(int o) => n + o; }
        public class Color { static readonly Dictionary<string, Color> _all = new(); public string N; public static readonly Color Red = new("red"); public static Color Blue { get; } = new("blue"); Color(string n) { N = n; _all[n] = this; } public static int Count => _all.Count; public static Color Get(string n) => _all[n]; }
        public class Calc { public static readonly int A = Go(); public static readonly int B = 5; static int Go() => B + 1; public static readonly int C = B + A; }
        public class Solo { public static readonly Solo Inst = new(); private static readonly int Off = 3; public int V; Solo() { V = Off; } public static int Now => Off; }
        public class Ca { public static readonly int X = Cb.Y + 1; } public class Cb { public static readonly int Y = Ca.X + 1; }
        public class Bd { public static readonly int V = Mk(); public static readonly int W = 3; static int Mk() => int.Parse("x"); }
        public class Itg { public int A = 4; public IEnumerable<int> It { get { yield return A; yield return A * 2; } } public static IEnumerable<string> Ss { get { yield return "s"; } } }
        public struct Sig { public int N; public IEnumerable<int> It { get { N++; yield return N; } } public int Up { get { N++; return N; } } }
        public class Mine : Exception { public string Field { get; } public int N { get; } public Mine(string? f, int n) : base("bad " + (f ?? throw new ArgumentNullException(nameof(f)))) { Field = f ?? throw new ArgumentException("no"); N = n; } }
        public class Wrap : Exception { public Mine In { get; } public int Z { get; } public Wrap() { In = new Mine("i", 2); Z = 9; } }
        public class P1 { private int _x = 7; public void Deconstruct(out int a, out int b) { a = _x; b = 1; } }
        public class GEx<T>(T v) : Exception("g") { public T V { get; } = v; } public class Nf : GEx<string> { public Nf() : base("nf") { } }
        public class Kb { public int H; public void On(int x) { H += x; } public static void S(int x) { } public Action<int> Self() => On; }
        """;

    [Theory]
    [InlineData("ro", """
        var t = new Dictionary<string, Money> { ["a"] = new(1) }; t["a"] = t["a"].Add(Money.Of(2.5m)); L("" + t["a"].Amt); var l = new List<Rs> { new(1) }; int Rep() { l[0] = new Rs(50); return 1; } L("" + l[0].With(Rep())); M(() => "" + l[4].With(Rep())); var a = new[] { new Rs(1) }; int Rp() { a[0] = new Rs(50); return 1; } L("" + a[0].With(Rp()));
        """)]
    [InlineData("statics", """
        L("" + Color.Count + Color.Get("blue").N + Color.Red.N); L("" + Calc.A + Calc.B + Calc.C); L("" + Solo.Inst.V + Solo.Now); L("" + Ca.X + Cb.Y);
        """)]
    [InlineData("statics2", """
        L("" + Cb.Y + Ca.X); M(() => "" + Bd.W); M(() => "" + Bd.V);
        """)]
    [InlineData("itget", """
        L(string.Join(",", new Itg().It) + string.Join(",", Itg.Ss)); var s = new Sig { N = 1 }; L(string.Join(",", s.It) + s.N); Sig? n = new Sig { N = 5 }; L("" + n?.Up + n?.N);
        """)]
    [InlineData("exs", """
        var m = new Mine("q", 3); L(m.Field + m.N + m.Message); M(() => { throw new Mine(null, 1); }); var w = new Wrap(); L(w.In.Field + w.In.N + w.Z);
        """)]
    [InlineData("dec", """
        var (a, b) = new P1(); L("" + a + b + (a + 1));
        """)]
    [InlineData("gex", """
        try { try { throw new GEx<int>(3); } catch (GEx<string>) { L("wrong"); } } catch (GEx<int> e) { L("int" + e.V + e.GetType().Name); } try { throw new Nf(); } catch (GEx<int>) { L("wrong"); } catch (GEx<string> e) { L("str" + e.V + e.GetType().Name + (e is Nf)); }
        """)]
    [InlineData("groups", """
        var k = new Kb(); Action<int> f = k.On, g = k.On; f(1); g(2); k.Self()(3); L("" + k.H);
        """)]
    public void Static_state_exceptions_and_getters_run_as_in_dotnet(string name, string body) => Same(name, Static_state_exceptions_and_gettersTypes, body);

    // Static state two [ClientOnly] classes read, each knowing some of it; and what a nested type's constructor fills.
    private const string Static_state_of_two_scriptsTypes = """
        public class Smart { private static readonly List<string> Rs = new(); private static readonly Rt R1 = new("a"); public static readonly Rt Two = new("b"); public class Rt { public string N; public Rt(string n) { N = n; Rs.Add(n); } } public static int Count => Rs.Count; }
        public static class Lg { public static readonly int Base = 2; } public class Tb { public static readonly List<int> L = new() { 1 }; public static readonly int N = 7; public static readonly Tb One = new(); public static readonly Tb Two = Mk(); static Tb Mk() { L.Add(9); return new Tb(); } }
        [ClientOnly] public static partial class Other { static int Hits { get; } = 4; private static readonly List<int> Mine = new() { Hits, N2() }; static int N2() => Mine == null ? 1 : 2; public static int Add(int x) { Tb.L.Add(x); Mine.Add(x); return Tb.L.Count + Tb.N; } public static string All() => string.Join(",", Mine) + ReferenceEquals(Tb.One, Tb.Two); }
        """;

    [Theory]
    [InlineData("cross", """
        L("" + Other.Add(5)); L(string.Join(",", Tb.L)); Tb.L.Add(6); L("" + Other.Add(1) + Other.All() + Tb.N);
        """)]
    [InlineData("nest", """
        L(Smart.Count + Smart.Two.N);
        """)]
    public void Static_state_of_two_scripts_run_as_in_dotnet(string name, string body) => Same(name, Static_state_of_two_scriptsTypes, body);

    // char[] in a StringBuilder, pairs to a dictionary, a cast of (b ? 5 : null), computed properties of null, keys .NET doesn't ask for, ?[ ].
    private const string Char_arrays_pairs_and_null_receiversTypes = """
        public record Rc(int X) { public string Kind => "circle"; public static string Z => "z"; } public class Ch { public int N; } public class Od { public Ch? C { get; set; } public string Tag => "t"; }
        """;

    [Theory]
    [InlineData("sbchars", """
        var sb = new StringBuilder(); sb.Append("ab".ToCharArray()); sb.Insert(1, new[] { 'x', 'y' }); L(sb.ToString());
        """)]
    [InlineData("todict", """
        var d = new[] { ("a", 1), ("b", 2) }.ToDictionary(); L("" + d["b"] + d.Count); var e = new[] { 1, 2 }.Zip(new[] { "x", "y" }).ToDictionary(); L(e[2]); var f = d.Where(p => p.Value > 1).ToDictionary(); L("" + f.Count + f["b"]);
        """)]
    [InlineData("nullcast", """
        int d2 = int.Parse("3"); bool b = d2 > 1; L("" + (long?)(b ? 5L : null)); decimal? m = (decimal?)(b ? 1.5m : null); L("" + m); var q = (int?)(d2 switch { 1 => 4, _ => null }); L("[" + q + "]"); L("" + (long?)(b ? 5 : null) + (double?)(b ? 1 : null) + ((decimal?)(d2 switch { 3 => 2, _ => null }) + 0.5m));
        """)]
    [InlineData("nullprop", """
        Rc? r = null; M(() => r!.Kind); M(() => new List<Od>().FirstOrDefault()!.Tag); M(() => r?.Kind ?? "none"); L(new Rc(1).Kind + Rc.Z);
        """)]
    [InlineData("order1", """
        var one = new[] { new Od() }; L("" + one.OrderBy(o => o.C!.N).ToList().Count); L("" + one.OrderByDescending(o => o.C!.N).ThenBy(o => o.C!.N).ToArray()[0].Tag); M(() => { foreach (var x in one.OrderBy(o => o.C!.N)) { } return "no"; }); var two = new[] { new Od(), new Od() }; L("" + two.OrderBy(o => o.C!.N).Count() + two.OrderBy(o => o.C!.N).Any()); M(() => "" + two.OrderBy(o => o.C!.N).ToList().Count);
        """)]
    [InlineData("joinempty", """
        var one = new[] { new Od() }; L("" + one.Join(new List<Od>(), a => a.C!.N, b => b.C!.N, (a, b) => 1).Count());
        """)]
    [InlineData("small", """
        var l = new List<int>(); l.AddRange(l.DefaultIfEmpty(1)); L("" + l.Count); foreach (var c in l.Chunk(5)) l.Add(c.Length); L("" + l.Count); L("" + char.IsBetween('m', 'z', 'a') + char.IsBetween('b', 'a', 'c'));
        """)]
    [InlineData("idx", """
        Dictionary<string, int>? d = new() { ["k"] = 3 }; L("" + d?["k"]); string? s = "hello"; L(s?[..2] + s?[^1]); List<int>? li = new() { 1, 2 }; L("" + li?[^1]); d = null; L("[" + d?["k"] + "]");
        """)]
    public void Char_arrays_pairs_and_null_receivers_run_as_in_dotnet(string name, string body) => Same(name, Char_arrays_pairs_and_null_receiversTypes, body);

    // Dictionary<K, V> d = [], a field's too; AsEnumerable().
    private const string Empty_dictionaries_and_AsEnumerableTypes = """
        public class B1 { readonly Dictionary<string, int> _h = []; public Dictionary<int, string> P { get; } = []; public int Hit(string k) { _h[k] = _h.GetValueOrDefault(k) + 1; return _h[k]; } }
        """;

    [Theory]
    [InlineData("dict", """
        Dictionary<string, int> d = []; d["b"] = 2; d.Add("a", 1); L("" + d.Count + string.Join(",", d.Keys)); M(() => { d.Add("a", 3); return ""; }); M(() => "" + d["zz"]); var b = new B1(); b.Hit("x"); L("" + b.Hit("x") + b.P.Count); Dictionary<string, int> F() => []; L("" + F().Count);
        """)]
    [InlineData("asenum", """
        var l = new List<int> { 3, 1, 2 }; bool desc = l.Count > 2; var q = l.AsEnumerable(); q = desc ? q.OrderByDescending(x => x) : q.OrderBy(x => x); l.Add(9); L(string.Join(",", q)); L("" + new[] { 1, 2 }.AsEnumerable().Sum());
        """)]
    public void Empty_dictionaries_and_AsEnumerable_run_as_in_dotnet(string name, string body) => Same(name, Empty_dictionaries_and_AsEnumerableTypes, body);

    // The types in another project, compiled and (as an IDE has it) with its source: the same as here.
    private static void SameElsewhere(string name, string types, string body)
    {
        if (Environment.Version.Major < 10) return;
        var expected = Same(name, types, body);
        foreach (var live in new[] { false, true })
            if (ClientOnlyTests.InNode(ClientOnlyTests.ElsewhereBundle(Head + types, Head + Class(body), live), "C") is { } text) Assert.Equal(expected, text);
    }

    // JSON of a server's: '//json k = text' in the body is what Http.GetJson<T>("k") gets, and Http.PostJson<string>("sent", x) gives the
    // JSON x is sent as. .NET's side is the same code with its own serializer, set as Blazor.AutoGen's client sets it.
    private const string Server = """
        public static class Served
        {
            public static Dictionary<string, string> Texts = new();
            private static readonly System.Text.Json.JsonSerializerOptions Web = new(System.Text.Json.JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            public static async Task<T> GetJson<T>(string key) { await Task.CompletedTask; return System.Text.Json.JsonSerializer.Deserialize<T>(Texts[key], Web)!; }
            public static async Task<T> PostJson<T>(string key, object? body) { await Task.CompletedTask; return (T)(object)System.Text.Json.JsonSerializer.Serialize(body, Web); }
        }

        """;

    private static void SameJson(string name, string types, string body)
    {
        if (Environment.Version.Major < 10) return;
        var texts = body.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("//json ", StringComparison.Ordinal)).Select(l => l[7..].Split(" = ", 2)).ToDictionary(x => x[0], x => x[1]);
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture; // (see Same)
        try
        {
            using var image = new MemoryStream();
            var emitted = Compile(Head + types + "\n" + Server + Class(body).Replace("Http.", "Served.").Replace("[ClientOnly]", ""), ProjectKind.Server).Emit(image);
            Assert.True(emitted.Success, name + ": " + string.Join("\n", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
            var assembly = System.Reflection.Assembly.Load(image.ToArray());
            assembly.GetType("Served")!.GetField("Texts")!.SetValue(null, texts);
            var ran = assembly.GetType("C")!.GetMethod("Run")!.Invoke(null, null)!;
            var expected = (ran as string ?? ((Task<string>)ran).GetAwaiter().GetResult()).Replace("\r\n", "\n");
            var server = "{ const R = " + System.Text.Json.JsonSerializer.Serialize(texts) + "; globalThis.fetch = async (u, i) => { const t = u in R ? R[u] : JSON.stringify(i.body); return { ok: true, status: 200, text: async () => t, json: async () => JSON.parse(t) }; }; }\n";
            var scripts = new[] { Bundle(Run(Head + types + "\n" + Class(body)).Output), ClientOnlyTests.ElsewhereBundle(Head + types, Head + Class(body), false) };
            foreach (var script in scripts)
                if (InNode(server + script, "C") is { } real) Assert.Equal(expected, real);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }

    // Methods, operators, indexers, static fields, generic types and exceptions of another project's data types.
    private const string Types_of_another_projectTypes = """
        public class Money { public decimal A { get; set; } public Money(decimal a) { A = a; } public Money Add(Money o) => new(A + o.A); /* note */ public static Money operator *(Money m, int n) => new(m.A * n); public static readonly Money Zero = new(0); public override string ToString() => $"{A:0.00} EUR"; public static Money Of(int i) => new(i); }
        public abstract class Shape { public abstract double Area(); public virtual string Name() => "shape"; } public class Sq(double s) : Shape { public override double Area() => s * s; public override string Name() => "sq " + base.Name(); } public class Ci : Shape { public double R; public override double Area() => R * 3; }
        public class Grid { private readonly Dictionary<int, string> _c = new(); public string this[int i] { get => _c.TryGetValue(i, out var v) ? v : "-"; set => _c[i] = value; } }
        public class Res<T> { public T? V { get; init; } public Res<U> Map<U>(Func<T, U> f) => new() { V = f(V!) }; public string Show => "[" + V + "]"; }
        public record struct Vec(int X, int Y) { public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y); public int Len() => X * X + Y * Y; }
        public class Color { static readonly Dictionary<string, Color> _all = new(); public string N; public static readonly Color Red = new("red"); public static Color Blue { get; } = new("blue"); Color(string n) { N = n; _all[n] = this; } public static int Count => _all.Count; public static Color Get(string n) => _all[n]; }
        public class OrdEx : Exception { public int Code { get; } public OrdEx(int c) : base("code " + c) { Code = c; } }
        public interface IHas { int Id { get; } string Hi() => "hi " + Id; } public class H1 : IHas { public int Id { get; set; } = 4; }
        internal static class Lim { public const int Max = 7; } public class Cart { private readonly List<int> _i = new(); public bool Try(int x) { if (_i.Count >= Lim.Max) return false; _i.Add(x); return true; } public int Total() => _i.Sum(); }
        """;

    [Theory]
    [InlineData("money", """
        var m = new Money(2.5m).Add(Money.Of(3)) * 2; L("" + m + Money.Zero.A + m.ToString());
        """)]
    [InlineData("shapes", """
        foreach (var s in new Shape[] { new Sq(2), new Ci { R = 1 } }) L(s.Name() + s.Area() + (s is Sq));
        """)]
    [InlineData("grid", """
        var g = new Grid(); g[1] = "a"; g[1] += "b"; L(g[1] + g[2]);
        """)]
    [InlineData("gen", """
        L(new Res<int> { V = 3 }.Map(x => "v" + x).Show);
        """)]
    [InlineData("vec", """
        var v = new Vec(1, 2) + new Vec(3, 4); L("" + v + v.Len() + (v == new Vec(4, 6)));
        """)]
    [InlineData("color", """
        L("" + Color.Count + Color.Get("blue").N + Color.Red.N);
        """)]
    [InlineData("ex", """
        try { throw new OrdEx(5); } catch (OrdEx e) when (e.Code == 5) { L(e.Message + e.Code); }
        """)]
    [InlineData("iface", """
        IHas h = new H1(); L(h.Hi() + h.Id);
        """)]
    [InlineData("cart", """
        var c = new Cart(); for (var i = 0; i < 9; i++) c.Try(i); L("" + c.Total());
        """)]
    [InlineData("group", """
        var m = new Money(1); L(string.Join(",", new[] { new Money(2), new Money(3) }.Select(m.Add)));
        """)]
    public void Types_of_another_project_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Types_of_another_projectTypes, body);

    // A struct or a tuple as the T of a generic data type: copied wherever .NET copies it.
    private const string Structs_in_generic_typesTypes = """
        public struct P { public int X; public int Y { get; set; } public P(int x) { X = x; } public void Up() => X++; public int Next => ++X; }
        public class Lru<K, V> where K : notnull { private readonly Dictionary<K, V> _d = new(); private readonly List<K> _o = new(); public int Cap = 2; public V? Last { get; set; } public void Put(K k, V v) { if (!_d.ContainsKey(k)) _o.Add(k); _d[k] = v; Last = v; if (_o.Count > Cap) { _d.Remove(_o[0]); _o.RemoveAt(0); } } public V? Get(K k) => _d.TryGetValue(k, out var v) ? v : default; public List<V> All() => _o.Select(k => _d[k]).ToList(); }
        public class Box<T> { public T V = default!; public T[] A = new T[2]; public List<T> L = new(); private T _p = default!; public Box() { } public Box(T v) { V = v; _p = v; } public T Id(T t) { var u = t; A[0] = u; L.Add(u); return u; } public T Prev => _p; public void Swap(ref T a, ref T b) { var t = a; a = b; b = t; } public (T, T) Two() => (V, V); public U Map<U>(Func<T, U> f) => f(V); public IEnumerable<T> Rep(int n) { for (var i = 0; i < n; i++) yield return V; } }
        public class Stk<T> { private readonly Stack<T> _s = new(); private T? _top; public void Push(T t) { _s.Push(t); _top = t; } public T Peek() => _s.Peek(); public T? Top => _top; public bool Same(T a, T b) => EqualityComparer<T>.Default.Equals(a, b); public int Find(T t) => _s.ToList().IndexOf(t); }
        """;

    [Theory]
    [InlineData("lru", """
        var m = new Lru<(int, int), string>(); m.Put((1, 2), "x"); m.Put((3, 4), "y"); m.Put((5, 6), "z"); L("" + m.Get((1, 2)) + m.Get((3, 4)) + string.Join("", m.All())); var n = new Lru<string, P>(); n.Put("a", new P(1)); var g = n.Get("a"); g.X = 9; L("" + n.Get("a").X + n.Last.X + n.Get("q").X); var al = n.All(); L("" + al.Count + al[0].X);
        """)]
    [InlineData("box", """
        var p = new P(1); var b = new Box<P>(p); p.X = 5; L("" + b.V.X + b.Prev.X); b.V.X = 7; L("" + b.V.X + b.Prev.X); var r = b.Id(p); r.X = 8; p.X = 6; L("" + b.A[0].X + b.L[0].X + b.A[1].X + r.X); b.A[0].X = 3; L("" + b.L[0].X); var q = new P(2); b.Swap(ref p, ref q); L("" + p.X + q.X); var t = b.Two(); t.Item1.X = 44; L("" + t.Item2.X + b.V.X); L("" + b.Map(z => { z.X = 90; return z.X; }) + b.V.X); foreach (var z in b.Rep(2)) { var y = z; y.X++; L("" + y.X); } L("" + b.V.X);
        """)]
    [InlineData("box2", """
        var b = new Box<(int A, string B)>((1, "q")); var c = b.V; c.A = 5; L("" + b.V.A + b.Prev + b.Map(x => x.B)); var n = new Box<P?>(new P(3)); L("" + n.V!.Value.X + (n.A[0] is null)); var nb = new Box<Box<P>>(new Box<P>(new P(4))); nb.V.V.X = 6; L("" + nb.Prev.V.X); var d = new Box<P>(); d.V.Up(); L("" + d.V.X + d.Prev.X);
        """)]
    [InlineData("stk", """
        var s = new Stk<P>(); var p = new P(1); s.Push(p); p.X = 2; L("" + s.Peek().X + s.Top.X + s.Same(p, new P(2)) + s.Find(new P(1)) + s.Find(p)); var w = s.Peek(); w.Up(); L("" + w.X + s.Peek().X);
        """)]
    public void Structs_in_generic_types_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Structs_in_generic_typesTypes, body);

    // A [ClientOnly] class of another project: its generic and extension methods, beside its data types' code.
    private const string Another_projects_ClientOnly_classTypes = """
        [ClientOnly] public static partial class Lib { public static readonly int[] Ns = { 3, 4 }; public static T Pick<T>(List<T> l, Func<T, bool> f) { foreach (var x in l) if (f(x)) return x; return l[0]; } public static int Twice(this int n) => n * 2; public static string Title => "t"; private static int Hid(int n) => n + 1; public static int Via(int n) => Hid(n); }
        public static class Mix { public const int Max = 9; public enum E { A, B } public static int No() => Environment.TickCount; }
        public class Uses { public int N; public int Go() => Lib.Twice(N) + Lib.Via(1); }
        """;

    [Theory]
    [InlineData("generic", """
        L("" + Lib.Pick(new List<int> { 1, 2, 3 }, x => x > 1) + Lib.Pick(new List<string> { "a", "b" }, x => x == "b"));
        """)]
    [InlineData("plain", """
        L("" + 4.Twice() + Lib.Title + Lib.Via(2) + new Uses { N = 3 }.Go());
        """)]
    [InlineData("const", """
        L("" + Mix.Max + (int)Mix.E.B + 4.Twice() + new Uses { N = 3 }.Go());
        """)]
    [InlineData("field", """
        L("" + Lib.Ns[1]);
        """)]
    public void Another_projects_ClientOnly_class_runs_as_in_dotnet(string name, string body) => SameElsewhere(name, Another_projects_ClientOnly_classTypes, body);

    // Exceptions with fields, methods, computed properties, an overridden Message, an inner exception, bases and interfaces.
    private const string Exceptions_of_your_ownTypes = """
        public class AppEx : Exception { public int Code { get; set; } = 7; public string? Note { get; set; } public bool Bad => Code > 100; public string Full() => Message + "/" + Code + "/" + Note; public AppEx(string m) : base(m) { } public AppEx(string m, Exception inner) : base(m, inner) { } }
        public class SubEx : AppEx { public List<string> Errors { get; } = new(); public SubEx(string m, params string[] e) : base(m + "!") { foreach (var x in e) if (x != "") Errors.Add(x); Code = Errors.Count; } public string All => string.Join(";", Errors); }
        public class FieldEx : Exception { private readonly int _n; public readonly string Tag; public FieldEx(int n) : base("n=" + n) { _n = n; Tag = n > 1 ? "big" : "small"; } public int Twice() => _n * 2; }
        public class MsgEx : Exception { public string What { get; } public MsgEx(string w) { What = w; } public override string Message => "what: " + What; }
        public class PrimEx(int id, string why) : InvalidOperationException(why + id) { public int Id => id; public string Why { get; } = why; }
        public abstract class BaseEx : Exception { protected BaseEx(string m) : base(m) { } public abstract int Status { get; } public virtual string Kind() => "base"; } public class NotFoundEx : BaseEx { public NotFoundEx() : base("nf") { } public override int Status => 404; public override string Kind() => "nf/" + base.Kind(); }
        public interface IHasCode { int Code { get; } int Twice() => Code * 2; } public class CodeEx(int c) : Exception("c" + c), IHasCode { public int Code => c; }
        public class B1 : Exception { public string Log = "0"; public int X; public B1(string m) : base(m) { Log += "1"; X = 1; } } public class B2 : B1 { public int Y { get; private set; } = 5; public B2(int n) : this(n, "d" + n) { Log += "2a"; } public B2(int n, string s) : base(s + "!") { Log += "2b"; Y += n; } } public class B3 : B2 { public B3(int n) : base(n + 1) { Log += "3"; X++; } public override string Message => "[" + base.Message + "]"; }
        public class GEx<T>(T v) : Exception("g" + v) { public T V { get; } = v; public string? Extra { get; init; } public GEx<T> Self() => this; }
        public class OrdEx2 : Exception { static string Say(StringBuilder s, string x) { s.Append(x); return x; } public OrdEx2(StringBuilder s, int n) : base(Say(s, "base")) { Say(s, "body" + n); } }
        public class HideEx : Exception { public new string Message => "mine"; public new int Data { get; } = 5; public HideEx() : base("theirs") { } }
        public class DefEx : Exception { public DefEx() { } public DefEx(string m) : base(m) { } } public class DefArg : ArgumentException { public DefArg() { } public DefArg(string p) : base("m", p) { } }
        """;

    [Theory]
    [InlineData("inner", """
        try { try { throw new InvalidOperationException("a"); } catch (Exception e) { throw new AppEx("b", e); } } catch (AppEx e) { L(e.Message + e.InnerException!.Message + (e.InnerException is InvalidOperationException) + (e.InnerException.InnerException is null)); }
        """)]
    [InlineData("inner2", """
        var e = new Exception("o", new ArgumentException("i", "p")); L(e.InnerException?.Message ?? "none"); L("" + (new Exception("x").InnerException == null)); L(e.GetBaseException().Message); var i = e.InnerException; L("" + ReferenceEquals(i, e.InnerException));
        """)]
    [InlineData("param", """
        try { ArgumentNullException.ThrowIfNull((object?)null, "abc"); } catch (ArgumentException e) { L(e.ParamName + "|" + e.Message); } var a = new ArgumentException("m"); L("" + (a.ParamName is null)); var q = new ArgumentOutOfRangeException("q", 5, "msg"); L(q.ParamName!); L("" + (new ArgumentException(q.Message).ParamName is null)); try { "ab".Substring(5); } catch (ArgumentOutOfRangeException e) { L(e.ParamName!); }
        """)]
    [InlineData("prop", """
        var e = new AppEx("m") { Note = "n" }; e.Code = 200; e.Code++; e.Note += "x"; L(e.Full() + e.Bad); try { throw e; } catch (AppEx x) when (x.Bad) { x.Code = 1; L("" + e.Code + x.Bad); }
        """)]
    [InlineData("sub", """
        var s = new SubEx("m", "a", "", "b"); L(s.Message + s.Code + s.All + s.Full()); AppEx b = s; L("" + b.Code + (b is SubEx { Errors.Count: 2 }));
        """)]
    [InlineData("field", """
        var f = new FieldEx(3); L(f.Message + f.Tag + f.Twice());
        """)]
    [InlineData("msg", """
        try { throw new MsgEx("w"); } catch (Exception e) { L(e.Message); } Exception g = new MsgEx("z"); L(g.Message);
        """)]
    [InlineData("prim", """
        try { throw new PrimEx(4, "y"); } catch (InvalidOperationException e) when (e is PrimEx p && p.Id == 4) { L(e.Message + ((PrimEx)e).Why); }
        """)]
    [InlineData("abs", """
        try { throw new NotFoundEx(); } catch (BaseEx e) { L("" + e.Status + e.Kind() + e.Message); }
        """)]
    [InlineData("rethrow", """
        try { try { throw new AppEx("r") { Code = 3 }; } catch (AppEx e) { e.Note = "seen"; throw; } } catch (Exception e) { L(((AppEx)e).Full()); }
        """)]
    [InlineData("agg", """
        var a = new AggregateException("many", new Exception("1"), new AppEx("2")); L("" + a.InnerExceptions.Count + a.InnerException!.Message + a.Message);
        """)]
    [InlineData("iface", """
        Exception e = new CodeEx(3); L("" + ((IHasCode)e).Code); if (e is IHasCode h) L("" + h.Code + h.Twice()); IHasCode c = new CodeEx(4); L("" + c.Code + (c is CodeEx) + ((Exception)c).Message);
        """)]
    [InlineData("chain", """
        var b = new B3(1); L(b.Message + "|" + b.X + b.Y + b.Log); try { throw b; } catch (B2 e) { L(e.Message + e.Log + e.GetType().Name); }
        """)]
    [InlineData("genex", """
        try { throw new GEx<int>(5) { Extra = "x" }; } catch (GEx<string>) { L("no"); } catch (GEx<int> e) { L("" + e.V + e.Extra + e.Message + e.Self().V); }
        """)]
    [InlineData("nullinner", """
        AppEx? n = null; try { L(n!.Note!); } catch (NullReferenceException) { L("nre"); } L("" + (n?.Code is null) + (n?.InnerException is null) + new AppEx("a", null!).Full());
        """)]
    [InlineData("init", """
        var a = new AppEx("a", new AppEx("b") { Note = "in" }) { Code = 1, Note = "q" }; L(a.Full() + ((AppEx)a.InnerException!).Full()); var l = new List<Exception> { a, a.InnerException! }; L(string.Join(",", l.OfType<AppEx>().Select(x => x.Note)) + l.Contains(a) + (a == l[0]));
        """)]
    [InlineData("order", """
        var s = new StringBuilder(); new OrdEx2(s, 1); L(s.ToString());
        """)]
    [InlineData("hide", """
        var h = new HideEx(); Exception x = h; L(h.Message + x.Message + h.Data);
        """)]
    [InlineData("dflt", """
        L(new DefEx().Message + new DefEx("z").Message + new DefArg().Message + (new DefArg().ParamName ?? "null") + new DefArg("p").ParamName);
        """)]
    [InlineData("asyn", """
        public static async Task<string> Run() { try { await Fail(2); } catch (AppEx e) when (e.Code == 2) { return e.Full(); } return ""; } static async Task Fail(int c) { await Task.Delay(1); throw new AppEx("async") { Code = c }; }
        """)]
    [InlineData("reads", """
        var e = new AppEx("t"); e.Code += 5; e.Note ??= "d"; var (c, m) = (e.Code, e.Message); L(c + m + e.Note); L($"{e.Code:000} {e.Message}"); Func<string> f = e.Full; L(f());
        """)]
    public void Exceptions_of_your_own_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Exceptions_of_your_ownTypes, body);

    // Properties whose setters run code: validation, order, virtual and base accessors, structs, records and with.
    private const string Setters_of_codeTypes = """
        public class Temp { private double _c; public double C { get => _c; set { if (value < -273) throw new ArgumentOutOfRangeException(nameof(value), "cold"); _c = value; } } public double F { get => _c * 9 / 5 + 32; set => _c = (value - 32) * 5 / 9; } public string? Name { get; set; } }
        public class Log { public StringBuilder S = new(); private int _a, _b; public int A { get { S.Append("ga"); return _a; } set { S.Append("sa" + value); _a = value; } } public int B { get => _b; set { S.Append("sb"); _b = value; A = value + 1; } } public int Say(int n) { S.Append("v" + n); return n; } }
        public struct Pt { private int _x; public int X { get => _x; set => _x = value < 0 ? 0 : value; } public int Y; public Pt(int x) { X = x; } }
        public abstract class Ctl { protected string T = ""; public virtual string Text { get => T; set => T = value.Trim(); } public abstract int W { get; set; } } public class Btn : Ctl { private int _w; public override string Text { get => "<" + base.Text + ">"; set => base.Text = value + "!"; } public override int W { get => _w; set => _w = value * 2; } } public class Half : Ctl { public override string Text { get => "h" + T; } public override int W { get; set; } } public class Setr : Ctl { public override string Text { set => T = value + "?"; } public override int W { get; set; } = 3; }
        public record Rc { private int _n; public int N { get => _n; init => _n = Math.Max(0, value); } public string S { get; init; } = "s"; public virtual int V => _n * 2; } public record Rt { private int _n = 1; public int N { get => _n; set => _n = value + 1; } public string Z { get; set; } = "z"; } public record Rd : Rc { public override int V => base.V + 1; }
        public class Priv { private string _s = ""; private string P { get => _s; set => _s = value + "."; } public void Go() { P = "a"; P += "b"; } public string R => P; public int Only { get; private set; } public int Q { get => Only; private set => Only = value; } public Priv() { Q = 4; } }
        public class Nod { public Nod? Next; public virtual int Depth => Next == null ? 1 : Next.Depth + 1; public int V { get => Next?.V ?? 7; set { if (Next != null) Next.V = value; } } }
        """;

    [Theory]
    [InlineData("temp", """
        var t = new Temp { C = 20, Name = "n" }; L("" + t.F); t.F = 212; L("" + t.C); t.C += 5; t.C++; L("" + t.C + t.C-- + --t.C); try { t.C = -300; } catch (ArgumentOutOfRangeException e) { L(e.Message + t.C); } try { new Temp { C = -999 }; } catch (ArgumentException) { L("init"); }
        """)]
    [InlineData("order", """
        var z = new Log(); z.A = z.Say(1); z.A += z.Say(2); z.B = 5; L(z.S.ToString()); var p = new Log(); var q = new Log { A = p.Say(1), B = p.Say(2) }; L(q.S.ToString() + p.S + q.A + q.B); L("" + (z.A = 9) + z.A);
        """)]
    [InlineData("strct", """
        var s = new Pt(-4); L("" + s.X); s.X = 5; var c = s; c.X = -1; c.Y = 3; L("" + s.X + c.X + c.Y); s.X++; s.X += 2; L("" + s.X); var i = new Pt { X = -3, Y = 2 }; L("" + i.X + i.Y); var a = new Pt[2]; a[1].X = 8; L("" + a[0].X + a[1].X + default(Pt).X);
        """)]
    [InlineData("virt", """
        Ctl b = new Btn(); b.Text = " a "; b.W = 3; L(b.Text + b.W); b.Text += "x"; L(b.Text); Ctl h = new Half { W = 4 }; h.Text = " q "; L(h.Text + h.W); Ctl s = new Setr(); s.Text = "k"; L(s.Text + s.W);
        """)]
    [InlineData("rec", """
        var r = new Rc { N = -5 }; var d = new Rd { N = 3, S = "z" }; var e = d with { N = 4 }; L("" + r.N + d.S + e.S + e.V + d.V + (d == e) + (d == new Rd { N = 3, S = "z" })); Rc u = d; var w = u with { S = "y" }; L("" + w.S + w.V + (w is Rd));
        """)]
    [InlineData("rtext", """
        var r = new Rt { N = 4 }; var q = r with { Z = "k" }; q.N = 8; L("" + r + q + (r == q) + (r == new Rt { N = 4 }));
        """)]
    [InlineData("priv", """
        var p = new Priv(); p.Go(); L(p.R + p.Q);
        """)]
    [InlineData("node", """
        var n = new Nod { Next = new Nod { Next = new Nod() } }; L("" + n.Depth + n.V); n.V = 3; L("" + n.V);
        """)]
    [InlineData("nul", """
        Temp? t = null; try { t!.C = 1; } catch (NullReferenceException) { L("nre"); } L("" + (t?.C is null)); var l = new List<Temp> { new() { C = 1 }, new() { C = 2 } }; foreach (var x in l) x.C *= 3; L(string.Join(",", l.Select(x => x.C)));
        """)]
    public void Setters_of_code_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Setters_of_codeTypes, body);

    // Events, combined delegates, static fields and properties that change, static constructors, generic types' own statics.
    private const string Events_and_static_stateTypes = """
        public class Btn { public event Action? Clicked; public event EventHandler<Args>? Changed; public Action<int>? Plain; public Func<int, int>? F { get; set; } private readonly List<string> _l = new(); private event Action? _x; public event Action Custom { add { _l.Add("add"); _x += value; } remove { _l.Add("rem"); _x -= value; } } public void Click() => Clicked?.Invoke(); public void Fire(int n) { Changed?.Invoke(this, new Args(n)); Plain?.Invoke(n); } public string Run() { _x?.Invoke(); return string.Join(",", _l); } public bool Has => Clicked != null; public string Name = "b"; public void Bare() { Clicked!(); } }
        public class Args(int n) : EventArgs { public int N => n; } public class Sub { public int C; public StringBuilder S = new(); public void On() { C++; } public void OnCh(object? s, Args a) => S.Append((s is null ? "n" : "o") + a.N); }
        public interface INote { event Action<string>? Noted; void Go(string s); } public class Note : INote { public event Action<string>? Noted; public void Go(string s) => Noted?.Invoke(s); } public class Note2 : INote { public event Action<string>? Noted; public void Go(string s) => Noted?.Invoke(s + "2"); }
        public class Cnt { private static int _n; public static int Made { get; private set; } = 10; public int Id { get; } public Cnt() { Id = ++_n; Made++; } public static void Reset() => _n = 0; public static event Action? Ev; public static void Raise() => Ev?.Invoke(); private static int _p; public static int P { get => _p; set => _p = value * 2; } }
        public class Lazy1 { private static Lazy1? _i; public static Lazy1 I => _i ??= new Lazy1(); public int V = 1; } public class Reg { public static readonly Dictionary<string, int> M; public static readonly int Z; static Reg() { M = new() { ["a"] = 1 }; M["b"] = 2; Z = M.Count; } } public class Gs<T> { public static int N; public static readonly List<T> L = new(); public static T? Last { get; set; } public void Add(T t) { N++; L.Add(t); Last = t; } }
        """;

    [Theory]
    [InlineData("ev", """
        var b = new Btn(); var s = new Sub(); L("" + b.Has); b.Clicked += s.On; b.Clicked += s.On; b.Clicked += () => L("x"); b.Click(); L("" + s.C + b.Has); b.Clicked -= s.On; b.Click(); L("" + s.C); b.Clicked -= s.On; b.Clicked -= s.On; b.Click(); L("" + s.C);
        """)]
    [InlineData("args", """
        var b = new Btn { Name = "q" }; var s = new Sub(); b.Changed += s.OnCh; b.Changed += (o, a) => L("" + a.N + (o == null)); b.Plain += n => L("p" + n); b.Plain += n => L("r" + n); b.Fire(4); L(s.S.ToString()); try { new Btn().Bare(); } catch (NullReferenceException) { L("nre"); }
        """)]
    [InlineData("fn", """
        Func<int, int> f = x => x + 1; Func<int, int> g = x => x * 10; var h = f + g; L("" + h(3)); h -= g; L("" + h(3)); h -= f; L("" + (h == null)); h += g; L("" + h!(2)); Action? a = null; a += () => L("a"); a += a; a(); var b = new Btn(); b.F += f; b.F += g; L("" + b.F!(5)); var c = f + g + f + g; c -= f + g; L("" + c!.GetInvocationList().Length); Action t = () => L("1"); t += () => throw new Exception("e"); t += () => L("3"); try { t(); } catch (Exception e) { L(e.Message); }
        """)]
    [InlineData("custom", """
        var b = new Btn(); Action h = () => L("h"); b.Custom += h; b.Custom += h; b.Custom -= h; L(b.Run());
        """)]
    [InlineData("iface", """
        foreach (var n in new INote[] { new Note(), new Note2() }) { Action<string> h = x => L(x); n.Noted += h; n.Go("a"); n.Noted -= h; n.Go("b"); }
        """)]
    [InlineData("stat", """
        Cnt.Reset(); var a = new Cnt(); var b = new Cnt(); var m = Cnt.Made; new Cnt(); L("" + a.Id + b.Id + (Cnt.Made - m)); Action h = () => L("ev"); Cnt.Ev += h; Cnt.Raise(); Cnt.Ev -= h; Cnt.Raise(); Cnt.P = 4; Cnt.P += 1; L("" + Cnt.P + Cnt.P++ + Cnt.P);
        """)]
    [InlineData("lazy", """
        Lazy1.I.V++; L("" + Lazy1.I.V + ReferenceEquals(Lazy1.I, Lazy1.I)); L("" + Reg.M["b"] + Reg.Z);
        """)]
    [InlineData("gen", """
        new Gs<int>().Add(4); new Gs<string>().Add("s"); new Gs<string>().Add("t"); L("" + Gs<int>.N + Gs<string>.N + Gs<string>.Last + Gs<int>.L[0] + Gs<string>.L.Count); Gs<int>.N = 9; L("" + Gs<int>.N + Gs<string>.N);
        """)]
    [InlineData("script", """
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); _n = 0; Total = 7; S2.Kept = "s"; Name = null; H = null; Cache.Clear();
        L("" + Next() + Next() + Total + S2.Twice(4) + S2.Kept); Total += 5; Total++; L("" + Total); S2.Kept = "k"; L(S2.Kept + S2.In.Deep(1)); H += () => L("h"); H?.Invoke(); Cache["a"] = 1; Cache["a"]++; L("" + Cache["a"]); Pt.X = 5; Pt.X++; var c = Pt; c.X = 0; L("" + Pt.X); Name ??= "nm"; Name += "!"; L(Name); (Total, Name) = (1, "z"); L(Total + Name); static void Ref(ref int n) => n += 3; Ref(ref _n); L("" + Next()); L(Table.Length + Table[1]);
        return o.ToString(); }
        private static int _n; public static int Total { get; set; } = 7; static event Action? H; static readonly Dictionary<string, int> Cache = new(); static V2 Pt; static string? Name; static readonly string[] Table; static C() { Table = new[] { "p", "q" }; } static int Next() => ++_n; static class S2 { public static string Kept = "s"; public static int Twice(int x) => x * 2; public static class In { public static int Deep(int n) => n + 100; } } struct V2 { public int X; }
        """)]
    public void Events_and_static_state_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Events_and_static_stateTypes, body);

    // Classes, structs and records with Equals and GetHashCode of their own, in every collection and LINQ method that compares; classes that enumerate themselves.
    private const string Equality_and_collections_of_your_ownTypes = """
        public class Pid : IEquatable<Pid> { public string C; public int N; public Pid(string c, int n) { C = c; N = n; } public bool Equals(Pid? o) => o is not null && string.Equals(C, o.C, StringComparison.OrdinalIgnoreCase) && N == o.N; public override bool Equals(object? o) => Equals(o as Pid); public override int GetHashCode() => HashCode.Combine(C.ToUpperInvariant(), N); public static bool operator ==(Pid? a, Pid? b) => a is null ? b is null : a.Equals(b); public static bool operator !=(Pid? a, Pid? b) => !(a == b); }
        public class Mod : IEquatable<Mod> { public int V; public Mod(int v) { V = v; } public bool Equals(Mod? o) => o != null && V % 10 == o.V % 10; public override bool Equals(object? o) => o is Mod m && Equals(m); public override int GetHashCode() => V % 10; }
        public class OnlyObj { public int V; public OnlyObj(int v) { V = v; } public override bool Equals(object? o) => o is OnlyObj x && x.V == V; public override int GetHashCode() => V; }
        public readonly struct Ang : IEquatable<Ang> { public readonly int D; public Ang(int d) { D = d; } public bool Equals(Ang o) => (D - o.D) % 360 == 0; public override bool Equals(object? o) => o is Ang a && Equals(a); public override int GetHashCode() => ((D % 360) + 360) % 360; }
        public record Nm(string S) { public virtual bool Equals(Nm? o) => o is not null && S.ToLowerInvariant() == o.S.ToLowerInvariant(); public override int GetHashCode() => S.ToLowerInvariant().GetHashCode(); }
        public class Bag : IEnumerable<int> { private readonly List<int> _l = new(); public void Add(int n) => _l.Add(n); public IEnumerator<int> GetEnumerator() => _l.GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); public int Count => _l.Count; }
        public class Tree<T> : IEnumerable<T> { public T V; public Tree<T>? L, R; public Tree(T v) { V = v; } public IEnumerator<T> GetEnumerator() { if (L != null) foreach (var x in L) yield return x; yield return V; if (R != null) foreach (var x in R) yield return x; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        """;

    [Theory]
    [InlineData("eq", """
        var a = new Pid("x", 1); var b = new Pid("X", 1); L("" + a.Equals(b) + (a == b) + (a != b) + a.Equals(null) + ReferenceEquals(a, b) + a.Equals((object)b)); L("" + new List<Pid> { a }.Contains(b) + new List<Pid> { a }.IndexOf(b) + new[] { a, b }.Distinct().Count());
        """)]
    [InlineData("dict", """
        var d = new Dictionary<Pid, int> { [new Pid("a", 1)] = 5 }; d[new Pid("A", 1)] += 2; d[new Pid("A", 2)] = 1; L("" + d.Count + d[new Pid("a", 1)] + d.ContainsKey(new Pid("b", 1))); var h = new HashSet<Mod> { new(1), new(11), new(2) }; L("" + h.Count + h.Contains(new Mod(21)) + h.Remove(new Mod(32)) + h.Count);
        """)]
    [InlineData("linq", """
        var l = new[] { new Mod(1), new Mod(12), new Mod(21), new Mod(2) }; foreach (var g in l.GroupBy(x => x)) L("" + g.Key.V + ":" + string.Join(",", g.Select(x => x.V))); L("" + l.Distinct().Count() + l.Union(new[] { new Mod(5) }).Count() + l.Except(new[] { new Mod(31) }).Count() + l.Intersect(new[] { new Mod(42) }).Count() + l.SequenceEqual(new[] { new Mod(11), new Mod(2), new Mod(1), new Mod(22) }) + l.Contains(new Mod(9)));
        """)]
    [InlineData("obj", """
        L("" + new OnlyObj(1).Equals(new OnlyObj(1)) + new List<OnlyObj> { new(2) }.Contains(new OnlyObj(2)) + new HashSet<OnlyObj> { new(1), new(1) }.Count + (new OnlyObj(1) == new OnlyObj(1)));
        """)]
    [InlineData("strct", """
        var s = new Ang(370); L("" + s.Equals(new Ang(10)) + new HashSet<Ang> { s, new(10), new(-350) }.Count + new[] { s }.Contains(new Ang(730)) + new Dictionary<Ang, string> { [s] = "k" }[new Ang(10)]);
        """)]
    [InlineData("rec", """
        L("" + (new Nm("A") == new Nm("a")) + new HashSet<Nm> { new("q"), new("Q") }.Count + new Nm("A").Equals(new Nm("b")));
        """)]
    [InlineData("bag", """
        var b = new Bag { 1, 2, 3 }; b.Add(4); foreach (var x in b) L("" + x); L("" + b.Sum() + b.Count + b.Where(x => x > 2).Count() + string.Join("-", b) + b.ToList().Count + b.First() + b.Max()); IEnumerable<int> e = b; L("" + e.Skip(1).First()); int[] arr = [.. b, 9]; L("" + arr.Length);
        """)]
    [InlineData("tree", """
        var t = new Tree<string>("m") { L = new("a") { R = new("c") }, R = new("z") }; L(string.Concat(t) + string.Join(",", t.OrderByDescending(x => x)) + t.Count()); foreach (var x in t) { if (x == "m") break; L(x); } using var en = t.GetEnumerator(); en.MoveNext(); L(en.Current);
        """)]
    [InlineData("tuple", """
        var d = new Dictionary<(Mod, int), int> { [(new Mod(1), 2)] = 3 }; L("" + d[(new Mod(11), 2)] + (new Mod(1), 1).Equals((new Mod(11), 1)));
        """)]
    public void Equality_and_collections_of_your_own_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Equality_and_collections_of_your_ownTypes, body);

    // using in every form, Dispose through interfaces and overrides, await using, and enumerators written by hand.
    private const string Using_and_enumeratorsTypes = """
        public class Res : IDisposable { public static readonly List<string> Log = new(); public string N; public Res(string n) { N = n; Log.Add("+" + n); } public virtual void Dispose() { Log.Add("-" + N); } }
        public class Sub : Res { public Sub(string n) : base(n) { } public override void Dispose() { Log.Add("sub"); base.Dispose(); } }
        public struct Sc : IDisposable { public int K; public Sc(int k) { K = k; } public void Dispose() { Res.Log.Add("s" + K); } }
        public class Exp : IDisposable { void IDisposable.Dispose() { Res.Log.Add("exp"); } }
        public class Asy : IAsyncDisposable { public async ValueTask DisposeAsync() { await Task.Delay(1); Res.Log.Add("asy"); } }
        public class Cnt { public int N; public Cnt(int n) { N = n; } public En GetEnumerator() => new En(N); public struct En { private readonly int _n; private int _i; public En(int n) { _n = n; _i = 0; } public int Current => _i; public bool MoveNext() => ++_i <= _n; } }
        public class Walk : IEnumerator<int> { private int _i; public int Current => _i * 10; object System.Collections.IEnumerator.Current => Current; public bool MoveNext() => ++_i < 4; public void Reset() { _i = 0; } public void Dispose() { Res.Log.Add("wd"); } }
        public class Walks : IEnumerable<int> { public IEnumerator<int> GetEnumerator() => new Walk(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        """;

    [Theory]
    [InlineData("decl", """
        Res.Log.Clear(); int F(int n) { using var a = new Res("a"); using Res b = new Sub("b"); if (n > 1) return a.N.Length + Res.Log.Count; Res.Log.Add("end"); return 0; } L("" + F(1) + F(2)); L(string.Join(",", Res.Log)); Res.Log.Clear(); try { using var c = new Res("c"); throw new InvalidOperationException("x"); } catch (InvalidOperationException e) { Res.Log.Add(e.Message); } L(string.Join(",", Res.Log));
        """)]
    [InlineData("stmt", """
        Res.Log.Clear(); using (var a = new Res("a")) L(a.N); using (Res b = new Res("b"), c = new Sub("c")) { L(b.N + c.N); } using (new Res("d")) { } Res? none = null; using (none) { L("none"); } foreach (var i in new[] { 1, 2, 3 }) { using var r = new Res("" + i); if (i == 1) continue; if (i == 2) break; } L(string.Join(",", Res.Log));
        """)]
    [InlineData("iface", """
        Res.Log.Clear(); IDisposable d = new Sub("q"); d.Dispose(); using (d) { } using (IDisposable e = new Exp()) { } using var z = new Exp(); using (var s = new Sc(4)) { L("" + s.K); } var all = new List<IDisposable> { new Res("1"), new Exp() }; foreach (var x in all) x.Dispose(); d?.Dispose(); L(string.Join(",", Res.Log));
        """)]
    [InlineData("enums", """
        Res.Log.Clear(); foreach (var x in new Cnt(3)) L("" + x); foreach (var x in new Walks()) { L("" + x); if (x == 20) break; } L("" + new Walks().Sum()); using (var w = new Walk()) { while (w.MoveNext()) L("" + w.Current); } L(string.Join(",", Res.Log)); IEnumerator<int> e = new List<int> { 4, 5 }.GetEnumerator(); while (e.MoveNext()) L("" + e.Current); e.Dispose();
        """)]
    [InlineData("asyncs", """
        public static async Task<string> Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10);
        Res.Log.Clear(); await using (var a = new Asy()) { Res.Log.Add("in"); } await using var b = new Asy(); async Task G() { await using var c = new Asy(); Res.Log.Add("g"); } await G(); L(string.Join(",", Res.Log));
        return o.ToString(); }
        """)]
    [InlineData("excep", """
        Res.Log.Clear(); var o2 = new List<string>(); int H() { try { using var a = new Res("a"); return o2.Count; } finally { o2.Add("f"); } } L("" + H() + o2.Count); Func<int> f = () => { using var r = new Res("l"); return 3; }; L("" + f() + string.Join(",", Res.Log));
        """)]
    public void Using_and_enumerators_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Using_and_enumeratorsTypes, body);

    // An actual value handed on by constructors as an object, and a singleton made at first use.
    private const string Values_boxed_for_exceptionsTypes = """
        public enum Kd { A, B } public class Oo(object? v) : ArgumentOutOfRangeException("p", v, "m"); public class Op(Kd c) : Oo(c);
        public class Si { static Si? _i; public static int Made { get; private set; } public Si() { Made++; } public static Si Instance => _i ??= new(); }
        """;

    [Theory]
    [InlineData("actual", """
        M(() => throw new Op(Kd.B)); M(() => throw new Oo(1.1f)); M(() => throw new Oo(null)); M(() => throw new Oo("s"));
        """)]
    [InlineData("single", """
        L("" + ReferenceEquals(Si.Instance, Si.Instance) + (Si.Made > 0));
        """)]
    public void Values_boxed_for_exceptions_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Values_boxed_for_exceptionsTypes, body);

    // Regular expressions, INotifyPropertyChanged, Tuple, Version, Interlocked, ObservableCollection, ConcurrentDictionary.
    private const string Regex_notifications_and_tuplesTypes = """
        public class Vm : System.ComponentModel.INotifyPropertyChanged { public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged; private string _n = ""; public string Name { get => _n; set { if (_n == value) return; _n = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Name))); } } }
        """;

    [Theory]
    [InlineData("inpc", """
        var v = new Vm(); var o2 = ""; v.PropertyChanged += (s, e) => o2 += e.PropertyName + ReferenceEquals(s, v); v.Name = "a"; v.Name = "a"; v.Name = "b"; L(o2);
        """)]
    [InlineData("regex", """
        L("" + System.Text.RegularExpressions.Regex.IsMatch("abc123", @"\d+$") + System.Text.RegularExpressions.Regex.Replace("a  b   c", @"\s+", " ") + System.Text.RegularExpressions.Regex.Match("k=v", @"(\w)=(\w)").Groups[2].Value + string.Join("|", System.Text.RegularExpressions.Regex.Split("a,b;c", "[,;]"))); foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches("a1b22", @"[a-z](?<n>\d+)")) L(m.Value + m.Index + m.Length + m.Groups["n"].Value); var rx = new System.Text.RegularExpressions.Regex("^h(.)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); L("" + rx.IsMatch("Hello") + rx.Match("zz").Success + rx.Replace("hello", "$1-") + rx.Replace("hello", x => x.Value.ToUpper()));
        """)]
    [InlineData("misc", """
        var t = Tuple.Create(1, "a"); L("" + t.Item1 + t.Item2 + t); var t3 = new Tuple<int, int>(1, 2); L("" + t3.Equals(Tuple.Create(1, 2))); int x = 5; System.Threading.Interlocked.Increment(ref x); L("" + x + System.Threading.Interlocked.Add(ref x, 4) + System.Threading.Interlocked.Exchange(ref x, 1) + System.Threading.Interlocked.CompareExchange(ref x, 7, 1) + x); var ver = new Version(1, 2, 3); L("" + ver + ver.Major + ver.CompareTo(new Version(1, 3)) + (Version.Parse("1.2.3") == ver)); object lk = new(); lock (lk) { x++; } L("" + x);
        """)]
    [InlineData("obs", """
        var c = new System.Collections.ObjectModel.ObservableCollection<int> { 1 }; var o2 = ""; c.CollectionChanged += (s, e) => o2 += e.Action; c.Add(2); c.Remove(1); c[0] = 5; c.Clear(); c.Insert(0, 3); L(o2 + c.Count + string.Join(",", c)); var d = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(); L("" + d.TryAdd("a", 1) + d.TryAdd("a", 2) + d.GetOrAdd("b", k => 5) + d.AddOrUpdate("a", 1, (k, v) => v + 1) + d["a"] + d.TryRemove("a", out var g) + g + d.Count);
        """)]
    public void Regex_notifications_and_tuples_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Regex_notifications_and_tuplesTypes, body);

    // Those types' edges: messages, order of notifications, parsing.
    private const string Framework_types_written_againTypes = """
        public class Vm5 { public int N; }
        """;

    [Theory]
    [InlineData("obs2", """
        var c = new System.Collections.ObjectModel.ObservableCollection<string>(new[] { "a", "b", "c" }); var o2 = ""; System.Collections.Specialized.NotifyCollectionChangedEventHandler h = (s, e) => o2 += e.Action + ":" + e.NewStartingIndex + ":" + e.OldStartingIndex + ";"; c.CollectionChanged += h; c.Move(0, 2); c.RemoveAt(1); c.Insert(0, "z"); c[1] = "q"; L(o2 + string.Join("", c)); M(() => { c.RemoveAt(9); return ""; }); M(() => { c.Insert(9, ""); return ""; }); M(() => { c[9] = ""; return ""; }); M(() => c[9]); c.CollectionChanged -= h; c.Clear(); L(o2 + c.Count);
        """)]
    [InlineData("obs3", """
        var c = new System.Collections.ObjectModel.ObservableCollection<int>(); var n = 0; c.CollectionChanged += (s, e) => { if (c.Count < 3) c.Add(9); n++; }; c.Add(1); L("" + n + c.Count); c.CollectionChanged += (s, e) => n++; M(() => { c.Clear(); c.Add(1); return ""; }); L("" + n + c.Count); foreach (var x in c) L("" + x); L("" + c.Contains(1) + c.IndexOf(5) + c.Where(x => x > 0).Sum());
        """)]
    [InlineData("ver", """
        foreach (var s in new[] { "1.2", "1.2.3.4", "1", "1.2.3.4.5", "1.x", "1.-2", " 1. 2", "", "1.2.", "99999999999.1" }) { M(() => Version.Parse(s).ToString()); L("" + Version.TryParse(s, out var v) + v); } M(() => new Version(-1, 2).ToString()); M(() => new Version(1, 2, -3).ToString()); var a = new Version("1.2.3"); var b = new Version(1, 10); L("" + (a < b) + (a > b) + (a <= a) + (a == new Version(1, 2, 3)) + (a != b) + a.Equals(b) + a.CompareTo(null) + new Version() + a.Build + a.Revision); L(string.Join(",", new[] { b, a }.OrderBy(x => x)));
        """)]
    [InlineData("tup", """
        var (x, y) = Tuple.Create(1, "b"); L("" + x + y); var t = Tuple.Create(1, (string?)null, 2.5); L("" + t + t.Equals(Tuple.Create(1, (string?)null, 2.5)) + t.Equals(null) + (t == Tuple.Create(1, (string?)null, 2.5))); var d = new Dictionary<Tuple<int, int>, string> { [Tuple.Create(1, 2)] = "k" }; L(d[Tuple.Create(1, 2)] + d.ContainsKey(Tuple.Create(2, 1))); L("" + new[] { Tuple.Create(1), Tuple.Create(1) }.Distinct().Count());
        """)]
    [InlineData("inter", """
        long l = long.MaxValue; L("" + System.Threading.Interlocked.Increment(ref l) + l); int i = 3; L("" + System.Threading.Interlocked.Decrement(ref i) + System.Threading.Interlocked.CompareExchange(ref i, 9, 5) + i + System.Threading.Interlocked.Exchange(ref i, 8) + i); var v = new Vm5(); System.Threading.Interlocked.Add(ref v.N, 5); L("" + v.N);
        """)]
    [InlineData("conc", """
        var d = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(); d["a"] = 1; L("" + d.Count + d.IsEmpty + d.TryUpdate("a", 5, 2) + d.TryUpdate("a", 5, 1) + d["a"] + d.TryGetValue("z", out var z) + z); M(() => "" + d["q"]); M(() => "" + d.GetOrAdd(null!, 1)); M(() => "" + d.TryAdd(null!, 1)); d.Clear(); L("" + d.Count);
        """)]
    [InlineData("refq", """
        var a = new Vm5(); object o1 = a, o3 = 5; L("" + ReferenceEquals(o1, a) + ReferenceEquals(o3, a) + ReferenceEquals(a, null) + ReferenceEquals(new Vm5(), a));
        """)]
    public void Framework_types_written_again_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Framework_types_written_againTypes, body);

    // Task.WhenAny, string.Format with an array written in place, Array.Fill of a part.
    private const string Any_task_formats_and_fillsTypes = """
        public class Nw { public int N; }
        """;

    [Theory]
    [InlineData("any", """
        public static async Task<string> Run() { var o = ""; var a = Task.Delay(1); var b = new TaskCompletionSource<int>(); var w = await Task.WhenAny(a, b.Task); o += w == a; var c = new TaskCompletionSource<int>(); c.SetResult(7); var f = await Task.WhenAny(b.Task, c.Task); o += f == c.Task; o += await f; var bad = Task.FromException<int>(new Exception("q")); var r = await Task.WhenAny(new List<Task<int>> { bad, c.Task }); o += r == bad; try { await r; } catch (Exception e) { o += e.Message; } try { await Task.WhenAny(new Task[0]); } catch (Exception e) { o += e.Message; } o += await Task.WhenAny(b.Task, Task.Delay(1)) == b.Task ? "in time" : "late"; return o; }
        """)]
    [InlineData("fmta", """
        L(string.Format("{0}|{1:0.0}", new object[] { 5, 2.0 })); L(string.Format("{0}{1}{2}{3}", new object[] { 'a', 1.5m, true, "z" })); int i = 0; L(string.Format("{0}{1}", new object?[] { ++i, null }));
        """)]
    [InlineData("fill", """
        var a = new[] { 1, 2, 3, 4 }; Array.Fill(a, 9, 1, 2); L(string.Join(",", a)); M(() => { Array.Fill(a, 0, 5, 1); return ""; }); M(() => { Array.Fill(a, 0, 2, 3); return ""; }); M(() => { Array.Fill(a, 0, -1, 1); return ""; }); M(() => { Array.Fill(a, 0, 0, -1); return ""; }); Array.Fill(a, 1, 4, 0); L(string.Join(",", a));
        """)]
    public void Any_task_formats_and_fills_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Any_task_formats_and_fillsTypes, body);

    // c[^1], c[1..3] and c?[i] on types of your own.
    private const string Ends_ranges_and_conditional_indexersTypes = """
        public class Coll { private readonly List<int> _l = new() { 1, 2, 3, 4 }; public int Count => _l.Count; public int this[int i] { get => _l[i]; set => _l[i] = value; } public Coll Slice(int s, int n) { var c = new Coll(); c._l.Clear(); c._l.AddRange(_l.Skip(s).Take(n)); return c; } public override string ToString() => string.Join("", _l); }
        public class Lens { public int Length { get; set; } = 3; public virtual string this[int i] => "i" + i; public string Slice(int s, int n) => s + ":" + n; }
        public class Lens2 : Lens { public override string this[int i] => "j" + i; }
        public class Hold { public Coll? C; public string? this[string k] => k == "a" ? "A" : null; }
        """;

    [Theory]
    [InlineData("coll", """
        var c = new Coll(); L("" + c[^1] + c[1..3]); c[^2] = 9; L("" + c); Coll? z = null; L("" + (z?[0] == null) + c?[1]); c![^1] += 5; c[^1]++; L("" + c + c[..] + c[..^1] + c[^2..]); M(() => "" + c[^9]);
        """)]
    [InlineData("lens", """
        Lens l = new Lens2(); L(l[^1] + l[1..] + l[^2..^1] + l[2..1] + new Lens()[^3]); l.Length = 10; int n = 2; L(l[^n] + l[n..^n]);
        """)]
    [InlineData("hold", """
        Hold? h = new Hold(); L("" + h?["a"] + h?["b"]?.Length + h?["a"]?.Length + (h?.C?[0] == null)); h!.C = new Coll(); L("" + h?.C?[^1] + h?.C?[2]); h = null; L("" + (h?["a"] == null));
        """)]
    public void Ends_ranges_and_conditional_indexers_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Ends_ranges_and_conditional_indexersTypes, body);

    // base.P of an overridden auto-property, virtual and abstract events.
    private const string Overridden_properties_and_eventsTypes = """
        public class Bp { public virtual int V { get; set; } = 3; public virtual string W => "w"; public int Read() => V; }
        public class Bq : Bp { public override int V { get => base.V + 1; set => base.V = value * 2; } public override string W => base.W + "!"; }
        public class Br : Bq { public override int V { get => base.V + 100; } }
        public class Bs : Bp { public override int V { get; set; } = 8; public int Old() => base.V; public void SetOld(int x) => base.V = x; }
        public class Ve { public virtual event Action? E; public void Go() => E?.Invoke(); }
        public class Vf : Ve { public override event Action? E { add { Cnt++; base.E += value; } remove { Cnt--; base.E -= value; } } public int Cnt; }
        public abstract class Va { public abstract event Action<int>? A; public abstract void Fire(int n); } public class Vb : Va { public override event Action<int>? A; public override void Fire(int n) => A?.Invoke(n); }
        """;

    [Theory]
    [InlineData("basev", """
        Bp b = new Bq(); L("" + b.V + b.W + b.Read()); b.V = 5; L("" + b.V); b.V++; L("" + b.V); var r = new Br(); L("" + r.V); r.V = 2; L("" + r.V + ((Bp)r).V + new Bp().V); var s = new Bs(); L("" + s.V + s.Old()); s.SetOld(7); s.V = 1; L("" + s.V + s.Old());
        """)]
    [InlineData("vevt", """
        var v = new Vf(); var n = 0; Action h = () => n++; v.E += h; ((Ve)v).E += h; v.Go(); L("" + n + v.Cnt); v.E -= h; v.Go(); L("" + n + v.Cnt); var p = new Ve(); p.E += h; p.Go(); L("" + n); Va a = new Vb(); a.A += x => n += x; a.Fire(10); L("" + n);
        """)]
    public void Overridden_properties_and_events_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Overridden_properties_and_eventsTypes, body);

    // An override that reads and writes base.P, and what random regular expressions found.
    private const string Base_values_and_regex_edgesTypes = """
        public class A0 { public virtual int V { get; set; } = 1; } public class D1 : A0 { public override int V { get => base.V * 10; set => base.V = value; } }
        public class D2 : A0 { public override int V => base.V * 10; }
        public class D3 : A0 { public int W { get; set; } = 2; public override int V { get => base.V + W; set => base.V = value * 2; } }
        """;

    [Theory]
    [InlineData("make", """
        L("" + new D1().V + new D2().V + new D3().V + new D1 { V = 4 }.V + new D3 { V = 4, W = 1 }.V); A0 a = new D2(); a.V = 7; L("" + a.V);
        """)]
    [InlineData("optional group", """
        var r = new System.Text.RegularExpressions.Regex(@"((\s*)x??)?"); foreach (var s in new[] { "x", " x", "", "ax" }) foreach (System.Text.RegularExpressions.Match m in r.Matches(s)) L(m.Index + "+" + m.Length + m.Groups[1].Success + m.Groups[2].Success);
        """)]
    [InlineData("kelvin", """
        L("" + System.Text.RegularExpressions.Regex.IsMatch("\u212A", "k", System.Text.RegularExpressions.RegexOptions.IgnoreCase) + System.Text.RegularExpressions.Regex.Matches("a\n", "a$").Count + System.Text.RegularExpressions.Regex.Replace("a1\u0661", @"\d", "#") + System.Text.RegularExpressions.Regex.Replace("ab", "(?<n>a)(b)", "$1${n}$2"));
        """)]
    public void Base_values_and_regex_edges_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Base_values_and_regex_edgesTypes, body);

    // The framework types written again, used as sequences, in fields and with every mode of Lazy.
    private const string Framework_types_in_useTypes = """
        public class Yh { public SortedSet<int> S = new() { 3, 1, 2 }; }
        """;

    [Theory]
    [InlineData("ienum", """
        IEnumerable<int> s = new SortedSet<int> { 5, 1, 3 }; L(string.Join(",", s) + s.First() + s.Count()); L("" + new SortedDictionary<int, string> { [2] = "b", [1] = "a" }.Where(p => p.Key > 1).Count() + new SortedDictionary<int, string> { [2] = "b", [1] = "a" }.First().Value);
        """)]
    [InlineData("lazymode", """
        var z = new Lazy<int>(() => 5, System.Threading.LazyThreadSafetyMode.None); L("" + z.Value);
        """)]
    [InlineData("field", """
        var h = new Yh(); L(string.Join(",", h.S) + h.S.Min + h.S.Max); L("" + h.S.Contains(2) + h.S.Reverse().First());
        """)]
    [InlineData("rand", """
        var r = new Random(5); L("" + r.Next(10) + r.NextInt64(100) + r.NextSingle()); var a = new[] { 1, 2, 3 }; r.Shuffle(a); L(string.Join(",", a));
        """)]
    [InlineData("lazymodes", """
        var n = 0; var z = new Lazy<int>(() => { n++; if (n < 3) throw new Exception("e" + n); return n; }, System.Threading.LazyThreadSafetyMode.PublicationOnly); M(() => "" + z.Value); M(() => "" + z.Value); M(() => "" + z.Value); var k = 0; var y = new Lazy<int>(() => { k++; throw new Exception("k" + k); }, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication); M(() => "" + y.Value); M(() => "" + y.Value);
        """)]
    public void Framework_types_in_use_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Framework_types_in_useTypes, body);

    // JsonSerializer's own text, not the web's: names, numbers, escapes and options.
    private const string Json_textTypes = """
        public class Jp { public int Id { get; set; } public string? Name { get; set; } [System.Text.Json.Serialization.JsonPropertyName("the-price")] public decimal Price { get; set; } public double D { get; set; } public float F { get; set; } public long L { get; set; } public List<Jq> Kids { get; set; } = new(); public DateTimeOffset At { get; set; } [System.Text.Json.Serialization.JsonIgnore] public int No { get; set; } = 4; public string Sum => Id + Name; [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? Opt { get; set; } public bool? B { get; set; } public Je E { get; set; } }
        public record Jq(string Key, int Value); public enum Je { A, B = 5 } public struct Jst { public int A { get; set; } public char C { get; set; } }
        public class Jr { public required string Name { get; set; } public int N { get; set; } }
        """;

    [Theory]
    [InlineData("write", """
        L(System.Text.Json.JsonSerializer.Serialize(new Jp { Id = 1, Name = "a\"b'<é&+`\\/\n\u0001\u007f😀", Price = 1.50m, D = 1e21, F = 0.1f, L = long.MaxValue, At = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)), E = Je.B, Kids = { new("k", 2) } }));
        """)]
    [InlineData("doubles", """
        foreach (var d in new[] { 0, -0.0, 1, 1e15, 1e16, 1.5e-7, 123456789.125, 1e21, double.MaxValue, double.Epsilon }) L(System.Text.Json.JsonSerializer.Serialize(d)); L(System.Text.Json.JsonSerializer.Serialize(new[] { 1f, 0.1f, 1e10f, 3.4e38f })); M(() => System.Text.Json.JsonSerializer.Serialize(double.NaN));
        """)]
    [InlineData("simple", """
        L(System.Text.Json.JsonSerializer.Serialize("x<y") + System.Text.Json.JsonSerializer.Serialize(5) + System.Text.Json.JsonSerializer.Serialize(true) + System.Text.Json.JsonSerializer.Serialize<string?>(null) + System.Text.Json.JsonSerializer.Serialize(new List<int> { 1, 2 }) + System.Text.Json.JsonSerializer.Serialize(new Jst { A = 1, C = 'é' }) + System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, int> { ["2"] = 1, ["1"] = 2, ["é"] = 3 }) + System.Text.Json.JsonSerializer.Serialize(new DateTime(2024, 1, 2)) + System.Text.Json.JsonSerializer.Serialize(TimeSpan.FromHours(1)) + System.Text.Json.JsonSerializer.Serialize<decimal>(1) + System.Text.Json.JsonSerializer.Serialize<long>(1) + System.Text.Json.JsonSerializer.Serialize("\ud800x"));
        """)]
    [InlineData("options", """
        var q = new Jq("k", 1); L(System.Text.Json.JsonSerializer.Serialize(q, System.Text.Json.JsonSerializerOptions.Web)); L(System.Text.Json.JsonSerializer.Serialize(new List<Jq> { q, q }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true }).Replace("\r", "")); L(System.Text.Json.JsonSerializer.Serialize(new List<int>(), new System.Text.Json.JsonSerializerOptions { WriteIndented = true })); L(System.Text.Json.JsonSerializer.Serialize(q, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }));
        """)]
    [InlineData("read", """
        var p = System.Text.Json.JsonSerializer.Deserialize<Jp>("{\"Id\":3,\"name\":\"no\",\"Name\":\"yes\",\"the-price\":1.50,\"Price\":9,\"L\":9223372036854775807,\"D\":1e3,\"Kids\":[{\"Key\":\"a\",\"Value\":2,\"value\":7}],\"No\":8,\"E\":5,\"At\":\"2024-01-02T03:04:05+02:00\"}")!; L("" + p.Id + p.Name + p.Price + p.L + p.D + p.Kids[0] + p.No + p.E + p.At.ToString("o")); L(System.Text.Json.JsonSerializer.Serialize(p));
        var w = System.Text.Json.JsonSerializer.Deserialize<Jq>("{\"KEY\":\"a\",\"value\":\"7\"}", System.Text.Json.JsonSerializerOptions.Web)!; L("" + w); var c = System.Text.Json.JsonSerializer.Deserialize<Jq>("{\"KEY\":\"a\",\"value\":7}", new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!; L("" + c);
        """)]
    [InlineData("errors", """
        string T(Func<string?> f) { try { return "" + f(); } catch (System.Text.Json.JsonException e) { return "json " + e.Message.Split(" Path:")[0].Length / 1000; } catch (ArgumentNullException e) { return "null " + e.ParamName; } }
        L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<int>("\"5\""))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<int>("01"))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<long>("01"))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<int>(""))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<int>("null"))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<string>("null"))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<List<int>>("[1,2,]"))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<List<int>>("[1,2]")!.Count)); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<string>((string)null!))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<Jr>("{\"name\":\"a\"}"))); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<Jr>("{\"Name\":\"a\",\"N\":2}")!.N)); L(T(() => "" + System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>("{\"b\":1,\"a\":2}")!.Count));
        """)]
    public void Json_text_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Json_textTypes, body);

    // Number types' own functions, names of days, comparers by a culture, UTF-8 and base64.
    private const string Statics_names_and_bytesTypes = """

        """;

    [Theory]
    [InlineData("signs", """
        L("" + Math.CopySign(3, -0.0) + Math.CopySign(-3.5, 2) + Math.CopySign(2, double.NaN) + "|" + Math.CopySign(0, -1.0));
        """)]
    [InlineData("exponents", """
        foreach (var d in new[] { 8.5, 0, 0.3, -9, double.NaN, double.PositiveInfinity, 5e-324, 1e-310, double.MaxValue, 1 }) L("" + Math.ILogB(d) + "|" + Math.BitIncrement(d) + "|" + Math.BitDecrement(d) + "|" + Math.ScaleB(d, 4) + "|" + Math.ScaleB(d, -1070) + "|" + Math.ScaleB(d, 2100) + "|" + Math.ScaleB(d, -2100) + "|" + Math.ScaleB(d, 1000));
        """)]
    [InlineData("kinds of double", """
        foreach (var d in new[] { 8, 0, -0.0, 3, -3, 1.5, 1e-310, double.NaN, double.NegativeInfinity }) L("" + double.IsNegative(d) + double.IsInteger(d) + double.IsFinite(d) + double.IsSubnormal(d) + double.IsNormal(d) + double.IsEvenInteger(d) + double.IsOddInteger(d) + double.DegreesToRadians(d) + double.RadiansToDegrees(d));
        """)]
    [InlineData("bits", """
        foreach (var i in new[] { 0, 1, 7, 8, -1, -8, int.MinValue, int.MaxValue }) L("" + int.PopCount(i) + "|" + int.LeadingZeroCount(i) + "|" + int.TrailingZeroCount(i) + "|" + int.IsPow2(i) + "|" + int.RotateLeft(i, 33) + "|" + int.RotateRight(i, 4) + "|" + int.RotateLeft(i, 0) + int.IsEvenInteger(i) + int.IsOddInteger(i) + int.IsNegative(i) + int.IsPositive(i));
        """)]
    [InlineData("unsigned bits", """
        foreach (var i in new[] { 0u, 1u, 9u, uint.MaxValue }) L("" + System.Numerics.BitOperations.PopCount(i) + "|" + System.Numerics.BitOperations.Log2(i) + "|" + System.Numerics.BitOperations.LeadingZeroCount(i) + "|" + System.Numerics.BitOperations.RotateLeft(i, 31) + "|" + System.Numerics.BitOperations.RotateRight(i, 1) + "|" + System.Numerics.BitOperations.TrailingZeroCount(i));
        """)]
    [InlineData("statics", """
        L("" + int.Clamp(5, 1, 3) + double.Max(1, 2) + int.Abs(-3) + int.Sign(-4) + double.Sqrt(9) + double.Floor(2.7) + int.Max(3, 4) + double.Min(1, double.NaN) + double.Sign(-2.0) + double.Abs(-1.5) + double.Clamp(9, 1, 3)); M(() => "" + int.Clamp(1, 3, 2)); M(() => "" + int.Abs(int.MinValue)); M(() => "" + double.Sign(double.NaN));
        """)]
    [InlineData("keys and items", """
        var k = new[] { 3, 1, 2 }; var v = new[] { "c", "a", "b" }; Array.Sort(k, v); L(string.Join(",", k) + string.Join(",", v)); M(() => { Array.Sort(new[] { 1, 2 }, new[] { 1 }); return ""; }); M(() => { Array.Sort((int[])null!, new[] { 1 }); return ""; });
        """)]
    [InlineData("many keys", """
        var k = Enumerable.Range(0, 100).Select(x => x * 37 % 11).ToArray(); var v = Enumerable.Range(0, 100).ToArray(); Array.Sort(k, v); L(string.Join(",", v)); var s = "the quick brown fox jumps over the lazy dog the end".Split(' '); var n = Enumerable.Range(0, s.Length).ToArray(); Array.Sort(s, n); L(string.Join(",", s) + string.Join(",", n));
        """)]
    [InlineData("day names", """
        var f = CultureInfo.InvariantCulture.DateTimeFormat; L(f.GetDayName(DayOfWeek.Monday) + f.GetMonthName(3) + f.GetAbbreviatedMonthName(13) + f.GetAbbreviatedDayName((DayOfWeek)6) + string.Join(",", f.DayNames) + f.MonthNames.Length + string.Join(",", f.AbbreviatedMonthNames)); M(() => CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(14)); M(() => CultureInfo.InvariantCulture.DateTimeFormat.GetDayName((DayOfWeek)7));
        """)]
    [InlineData("names here", """
        var g = DateTimeFormatInfo.CurrentInfo; L(g.GetDayName(DayOfWeek.Monday) + g.GetMonthName(3) + string.Join(",", CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames));
        """)]
    [InlineData("culture comparers", """
        var l = new List<string> { "b", "A", "a", "B", null!, "é", "e", "f" }; l.Sort(StringComparer.CurrentCulture); L(string.Join(",", l)); l.Sort(StringComparer.InvariantCultureIgnoreCase); L(string.Join(",", l)); L(string.Join(",", l.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)) + "|" + string.Join(",", l.Distinct(StringComparer.CurrentCultureIgnoreCase)) + l.GroupBy(x => x ?? "", StringComparer.InvariantCultureIgnoreCase).Count() + StringComparer.CurrentCulture.Compare("a", "B"));
        """)]
    [InlineData("sets", """
        IReadOnlySet<int> r = new HashSet<int> { 1, 2 }; L("" + r.Contains(1) + r.Count + r.IsSubsetOf(new[] { 1, 2, 3 }) + r.Overlaps(new[] { 2 }) + r.SetEquals(new[] { 2, 1 })); ISet<int> w = new HashSet<int>(); L("" + w.Add(1) + w.Add(1) + w.Count); w.UnionWith(new[] { 4, 5 }); L(string.Join(",", w));
        """)]
    [InlineData("lines", """
        L("a\r\nb\rc\nd\u2028e\ff\vg".ReplaceLineEndings("$&|") + "a\r\nb".Length); M(() => "a".ReplaceLineEndings(null!));
        """)]
    [InlineData("utf8", """
        var b = Encoding.UTF8.GetBytes("é😀a\ud800%"); L(string.Join(",", b) + Encoding.UTF8.GetString(b) + Encoding.UTF8.GetByteCount("éa") + Convert.ToBase64String(Encoding.UTF8.GetBytes("héllo")) + Encoding.UTF8.GetString(Convert.FromBase64String("aMOpbGxv")) + Encoding.UTF8.GetBytes("").Length);
        """)]
    [InlineData("iso weeks", """
        for (var y = 1995; y < 2030; y++) L("" + ISOWeek.GetWeeksInYear(y) + "|" + ISOWeek.GetWeekOfYear(new DateTime(y, 1, 1)) + "|" + ISOWeek.GetYear(new DateTime(y, 12, 31)) + "|" + ISOWeek.GetWeekOfYear(new DateTime(y, 12, 30)) + ISOWeek.ToDateTime(y, 5, DayOfWeek.Sunday).ToString("o") + ISOWeek.GetYearStart(y).Day);
        """)]
    public void Statics_names_and_bytes_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Statics_names_and_bytesTypes, body);

    // Ordinary programs that use several of these together.
    private const string Mixed_programsTypes = """
        public record Cart(string Id, List<CartLine> Lines) { [System.Text.Json.Serialization.JsonIgnore] public decimal Total => Lines.Sum(l => l.Price * l.Qty); }
        public record CartLine(string Sku, int Qty, decimal Price);
        public static class Opt { public static readonly System.Text.Json.JsonSerializerOptions Web = new(System.Text.Json.JsonSerializerDefaults.Web); }
        public class Store { static readonly SortedDictionary<string, string> Kept = new(StringComparer.Ordinal); public static event Action<string>? Changed; public static void Save(string k, Cart c) { Kept[k] = System.Text.Json.JsonSerializer.Serialize(c, System.Text.Json.JsonSerializerOptions.Web); Changed?.Invoke(k); } public static Cart? Load(string k) => Kept.TryGetValue(k, out var t) ? System.Text.Json.JsonSerializer.Deserialize<Cart>(t, System.Text.Json.JsonSerializerOptions.Web) : null; public static IEnumerable<string> Keys => Kept.Keys; }
        """;

    [Theory]
    [InlineData("cart", """
        Store.Changed += k => L("saved " + k); Store.Save("b", new Cart("b", new() { new("x", 2, 1.50m), new("é<", 1, 0.1m) })); Store.Save("a", new Cart("a", new())); var c = Store.Load("b")!; L("" + c.Total + c.Lines[1] + (c.Lines[0] == new CartLine("x", 2, 1.5m)) + string.Join(",", Store.Keys) + (Store.Load("z") is null));
        """)]
    [InlineData("csv", """
        var text = "name,qty\r\nAda, 3\r\nBob,x\r\n\"Li, X\",7"; var rx = new System.Text.RegularExpressions.Regex("\"([^\"]*)\"|([^,]+)"); foreach (var line in text.ReplaceLineEndings("\n").Split('\n').Skip(1)) { var f = rx.Matches(line).Select(m => (m.Groups[1].Success ? m.Groups[1] : m.Groups[2]).Value.Trim()).ToArray(); L(f[0] + "=" + (int.TryParse(f[1], out var q) ? q : -1)); }
        """)]
    [InlineData("token", """
        var body = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["sub"] = "ü" }); var tok = Convert.ToBase64String(Encoding.UTF8.GetBytes(body)).TrimEnd('=').Replace('+', '-').Replace('/', '_'); L(tok); var pad = tok.Replace('-', '+').Replace('_', '/'); pad = pad.PadRight(pad.Length + (4 - pad.Length % 4) % 4, '='); L(System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(Convert.FromBase64String(pad)))!["sub"]);
        """)]
    [InlineData("weeks", """
        var f = CultureInfo.CurrentCulture.DateTimeFormat; foreach (var g in Enumerable.Range(0, 20).Select(i => new DateTime(2024, 12, 23).AddDays(i)).GroupBy(d => (ISOWeek.GetYear(d), ISOWeek.GetWeekOfYear(d)))) L("" + g.Key + ":" + string.Join(" ", g.Select(d => f.GetAbbreviatedDayName(d.DayOfWeek) + d.Day)));
        """)]
    [InlineData("clone", """
        var a = new Cart("q", new() { new("s", 1, 2m) }); var b = System.Text.Json.JsonSerializer.Deserialize<Cart>(System.Text.Json.JsonSerializer.Serialize(a))!; b.Lines.Add(new("t", 1, 3m)); L("" + a.Lines.Count + b.Lines.Count + a.Total + b.Total); L(System.Text.Json.JsonSerializer.Serialize(a with { Id = "w" }));
        """)]
    [InlineData("arrays", """
        L(System.Text.Json.JsonSerializer.Serialize(new[] { (int?)1, null })); L(System.Text.Json.JsonSerializer.Serialize(new[] { 1, 2 }.Where(x => x > 1))); L(System.Text.Json.JsonSerializer.Serialize(new[] { new[] { 1.5 }, new[] { 2.0 } })); L(System.Text.Json.JsonSerializer.Serialize(DateTime.UnixEpoch)); L(System.Text.Json.JsonSerializer.Serialize(DayOfWeek.Friday) + System.Text.Json.JsonSerializer.Serialize('é') + System.Text.Json.JsonSerializer.Serialize(Guid.Empty) + System.Text.Json.JsonSerializer.Serialize(ulong.MaxValue));
        """)]
    public void Mixed_programs_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Mixed_programsTypes, body);

    // What an audit found: JSON of a type parameter, new T(), keys JavaScript treats as its own, a failed match's Result, ISet<T>'s members.
    private const string JSON_in_generic_types_regular_expressions_and_sets_an_audit_foundTypes = """
        public enum Co { Red, Blue } public class Bs { public Co C { get; set; } = Co.Blue; public string? N { get; set; } }
        public static class O1 { public static readonly System.Text.Json.JsonSerializerOptions X = new(System.Text.Json.JsonSerializerDefaults.Web); static O1() { X.WriteIndented = true; } }
        public static class O2 { public static readonly System.Text.Json.JsonSerializerOptions Y = new(System.Text.Json.JsonSerializerDefaults.Web); public static string Use(Bs b) => System.Text.Json.JsonSerializer.Serialize(b, Y); }
        public class Sto<T> { public List<T> Load(string s) => System.Text.Json.JsonSerializer.Deserialize<List<T>>(s) ?? new(); public string Save(T x) => System.Text.Json.JsonSerializer.Serialize(x); public static async Task<T> Get(string u) => await Http.GetJson<T>(u); }
        public class St5 { public static T Load<T>(string s) => System.Text.Json.JsonSerializer.Deserialize<T>(s)!; }
        public class Gn<T> where T : new() { public T V { get; set; } = new(); public T Make() => new T(); }
        """;

    [Theory]
    [InlineData("generic", """
        var st = new Sto<Bs>(); L("" + st.Load("[{\"N\":\"q\"}]")[0].N + st.Save(new Bs { N = "z" })); L("" + St5.Load<Bs>("{\"N\":\"w\"}").N); L("" + new Sto<int>().Load("[4]")[0]);
        """)]
    [InlineData("new T", """
        L("" + new Gn<Bs>().V.C + new Gn<Bs>().Make().C + new Gn<int>().Make());
        """)]
    [InlineData("proto", """
        L(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, int> { ["__proto__"] = 4, ["a"] = 2 })); L(System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, int> { ["\ud800"] = 1 }));
        """)]
    [InlineData("rx small", """
        M(() => System.Text.RegularExpressions.Regex.Match("abc", "z").Result("$1")); L(System.Text.RegularExpressions.Regex.Replace("abc", "(?<é>b)", "<${é}>")); M(() => new System.Text.RegularExpressions.Regex("a").Replace("a", (System.Text.RegularExpressions.MatchEvaluator)null!));
        """)]
    [InlineData("plus key", """
        L(System.Text.Json.JsonSerializer.Deserialize<Dictionary<int, string>>("{\"+1\":\"a\"}")![1]);
        """)]
    [InlineData("sets", """
        ISet<int> s = new HashSet<int> { 1 }; L("" + s.Contains(1) + s.Remove(1) + s.Count); IReadOnlySet<int> q = new HashSet<int> { 1 }; L("" + q.IsProperSubsetOf(new[] { 1, 2 }) + q.IsProperSupersetOf(new[] { 1 }));
        """)]
    [InlineData("matches", """
        var ms = System.Text.RegularExpressions.Regex.Matches("a1b2", @"\d"); L(string.Join(",", ms.Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value))); L($"{ms[0]}" + ms[1]);
        """)]
    public void JSON_in_generic_types_regular_expressions_and_sets_an_audit_found_run_as_in_dotnet(string name, string body) => SameElsewhere(name, JSON_in_generic_types_regular_expressions_and_sets_an_audit_foundTypes, body);

    // A static class that isn't [ClientOnly]: its methods, extension methods, state and constants, translated where they're used.
    private const string Static_classes_of_dotnet_codeTypes = """
        public static class Hx { public static int Uses; public const int K = 3; static readonly List<string> Log = new(); public static string Short(this string s, int n) { Uses++; Log.Add(s); return s.Length <= n ? s : s[..n] + ".."; } public static T Pick<T>(this IEnumerable<T> l, Func<T, bool> f, T other) { foreach (var x in l) if (f(x)) return x; return other; } public static string Seen => string.Join("|", Log); public static async Task<int> Twice(int n) { await Task.Yield(); return Dbl(n); } static int Dbl(int n) => n * 2; }
        public class Tool { public string N { get; set; } = "t"; public string Up() => Hx.Short(N.ToUpper(), 2); }
        """;

    [Theory]
    [InlineData("static helpers", """
        L("abcdef".Short(3) + Hx.Short("ab", 3) + Hx.Uses + Hx.Seen + Hx.K); L("" + new[] { 1, 5, 7 }.Pick(x => x > 3, 0) + "" + Hx.Seen.Length + new Tool { N = "tools" }.Up()); L(string.Join(",", new[] { "aaaa", "b" }.Select(x => x.Short(1)))); string? z = null; L("" + z?.Short(1) + "."); Func<string, int, string> f = Hx.Short; L(f("qwerty", 2));
        """)]
    public void Static_classes_of_dotnet_code_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Static_classes_of_dotnet_codeTypes, body);

    // What an audit found: an empty dictionary in an initializer finds its keys by value; foreach by an extension GetEnumerator.
    private const string Initial_dictionaries_and_extension_enumeratorsTypes = """
        public static class A { public static readonly Dictionary<(int,int),string> m = new(); public static Dictionary<DateTime,int> D { get; } = new(); public static readonly Dictionary<decimal,int> E = new Dictionary<decimal,int>() { }; }
        public record Pk(int A, string B); public class Cart { public Dictionary<Pk,int> A {get;set;} = new(); public Dictionary<(int,int),int> B {get;} = new(); public IDictionary<Pk,int> C = new Dictionary<Pk,int>(); }
        public class G<T> where T : notnull { public static readonly Dictionary<T,int> M = new(); }
        public static class R { public static IEnumerator<int> GetEnumerator(this Range r) { for (var i=r.Start.Value;i<r.End.Value;i++) yield return i; } public static IEnumerator<char> GetEnumerator(this (string A, string B) t) { foreach (var c in t.A + t.B) yield return c; } }
        public interface IHas { static abstract string Kind {get;} static abstract int Of(int x); static virtual string Def => "d"; } public class Hc : IHas { public static string Kind => "K"; public static int Of(int x) => x * 2; } public class Hd : IHas { public static string Kind { get; } = "D"; public static int Of(int x) => x + 1; public static string Def => "own"; }
        public static class St { public static string D<T>() where T:IHas => T.Kind + T.Of(4) + T.Def; } public record Rw(int A); public class Ts { public override string ToString() => "ts"; }
        """;

    [Theory]
    [InlineData("dict", """
        A.m[(1,2)]="a"; L(A.m[(1,2)]); A.D[new DateTime(2025,1,2)] = 4; L("" + A.D[new DateTime(2025,1,2)] + A.D.ContainsKey(default)); A.E[1.0m] = 3; L("" + A.E[1m]);
        var c = new Cart(); c.A[new(1,"x")] = 5; c.B[(3,4)] = 6; c.C[new(2,"y")] = 7; L("" + c.A[new(1,"x")] + c.B[(3,4)] + c.C[new(2,"y")]); G<Pk>.M[new(1,"q")] = 8; L("" + G<Pk>.M[new(1,"q")]);
        """)]
    [InlineData("foreach ext", """
        foreach (var i in 1..4) L("" + i); foreach (var c in ("ab", "c")) L("" + c);
        """)]
    [InlineData("builder", """
        L(new StringBuilder("abcdef") { Length = 2 }.Append("x").ToString());
        """)]
    public void Initial_dictionaries_and_extension_enumerators_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Initial_dictionaries_and_extension_enumeratorsTypes, body);

    // A generic class seen as an interface or a base that doesn't say what it's of; and generic local functions, each written out for its types.
    private const string Generic_types_seen_as_what_isnt_genericTypes = """
        public record Rv(int A); public struct Sv { public int X; }
        public interface INm { string Nm(); string? P { get; } } public class Kd<K,T>(K k, T v) : IRp<T> { public T Get() => v; public string Key => "" + k; } public interface IRp<T> { T Get(); string Key { get; } }
        public class Hs<T>(T v) : INm { public string Nm() => typeof(T).Name + v; public string? P => "" + v; } public abstract class Rs { public abstract string D(); public virtual int N => 0; } public class Ok<T>(T v) : Rs { public T V => v; public override string D() => "ok" + v; public override int N => 1; } public class Er : Rs { public override string D() => "er"; }
        public static class Mk { public static Rs Of<T>(T v) => v is null ? new Er() : new Ok<T>(v); public static INm Nested<T>(T v) => new Hs<List<T>>([v]); }
        public record Bx<T>(T V) : INm { public string Nm() => "bx"; public string? P => null; } public abstract record Sh; public record Ci<T>(T R) : Sh; public record Sq(int A) : Sh;
        """;

    [Theory]
    [InlineData("lf multi", """
        T Id<T>(T x) => x; string S<T>(T x) => "" + x + typeof(T).Name; L("" + Id(1) + Id("a") + Id(1.5m) + S(2) + S("b") + S(1.0m) + S(2f));
        """)]
    [InlineData("lf struct", """
        T[] Fill<T>(T[] a, T v) { for (int i = 0; i < a.Length; i++) a[i] = v; return a; } var s = Fill(new Sv[2], new Sv { X = 1 }); s[0].X = 7; L("" + s[1].X); L("" + Fill(new int[2], 3)[1]);
        """)]
    [InlineData("lf rec", """
        string Dp<T>(T x, int n) => n == 0 ? "" + x : Dp(x, n - 1) + "!"; L(Dp(1.10m, 2) + Dp('c', 1)); bool Eq<T>(T a, T b) => EqualityComparer<T>.Default.Equals(a, b); L("" + Eq(new Rv(1), new Rv(1)) + Eq(1, 2) + Eq(1.0m, 1.00m));
        """)]
    [InlineData("lf group", """
        string W<T>(T x) => "<" + x + ">"; L(string.Join("", new[] { 1, 2 }.Select(W)) + string.Join("", new[] { 1.10m }.Select(W<decimal>))); T? Df<T>() => default; L("" + Df<int>() + (Df<string>() is null) + Df<DateTime>().Year);
        """)]
    [InlineData("lf has", """
        bool Has<T>(T[] a, T v) => a.Contains(v); L("" + Has(new[] { 1 }, 1) + Has(new[] { new Rv(1) }, new Rv(1)));
        """)]
    [InlineData("lf in lambda", """
        Func<int, string> f = x => { string Q<T>(T y) => "" + y + x; return Q("a") + Q(2.0m); }; L(f(5));
        """)]
    [InlineData("lf unused", """
        T Un<T>(T x) => x; L("k");
        """)]
    [InlineData("iface keyed", """
        IRp<int> r = new Kd<string, int>("a", 5); L(r.Get() + r.Key); IRp<int> r2 = new Kd<decimal, int>(1.10m, 6); L(r2.Get() + r2.Key); foreach (var x in new[] { r, r2 }) L(x.Key);
        """)]
    [InlineData("iface nongeneric", """
        INm[] a = [new Hs<int>(1), new Hs<decimal>(1.10m), new Hs<string>("s")]; foreach (var x in a) L(x.Nm() + x.P); L("" + (a[0] is Hs<int>) + (a[1] is Hs<int>) + (a[1] is INm)); L(a[1].GetType().Name);
        """)]
    [InlineData("res", """
        Rs[] a = [new Ok<int>(1), new Er(), new Ok<decimal>(1.0m), Mk.Of("x"), Mk.Of<string>(null!), Mk.Of(2.50m)]; foreach (var x in a) L(x.D() + x.N); L(string.Join(",", a.Select(x => x switch { Ok<int> o => "i" + o.V, Ok<decimal> d => "d" + d.V, Ok<string> => "s", _ => "?" }))); L(Mk.Nested(3).Nm());
        """)]
    [InlineData("cast msg", """
        try { INm b = new Hs<int>(1); var z = (Hs<string>)b; } catch (InvalidCastException e) { L(e.Message.Split('.')[0]); }
        """)]
    public void Generic_types_seen_as_what_isnt_generic_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Generic_types_seen_as_what_isnt_genericTypes, body);

    // Members everyday code calls, and a struct in a static that its own methods change.
    private const string Everyday_members_a_second_audit_missedTypes = """
        public static class Mut { public static StM F; public static StM G; public static int H; } public struct StM { public int X; public void Up() => X++; } public record Ro(int A); public partial class Hk { partial void Hook(int x); public int Go() { var n = 0; Hook(n++); return n; } }
        """;

    [Theory]
    [InlineData("static struct", """
        Mut.F.Up(); Mut.F.X += 2; Mut.G.X = 4; L("" + Mut.F.X + Mut.G.X);
        """)]
    [InlineData("hook", """
        L("" + new Hk().Go());
        """)]
    [InlineData("replace ci", """
        L("Hello hELlo".Replace("HELLO", "x", StringComparison.OrdinalIgnoreCase) + "|" + "aAa".Replace("a", null, StringComparison.Ordinal) + "|" + "abab".Replace("AB", "ba", StringComparison.OrdinalIgnoreCase)); try { "a".Replace("", "b", StringComparison.OrdinalIgnoreCase); } catch (ArgumentException e) { L(e.Message); }
        """)]
    [InlineData("case", """
        L("iİıI ß".ToUpper(System.Globalization.CultureInfo.InvariantCulture) + "İI".ToLower(System.Globalization.CultureInfo.InvariantCulture) + "ii".ToUpper(System.Globalization.CultureInfo.CurrentCulture));
        """)]
    [InlineData("conv", """
        L("" + Convert.ToDecimal("1.50", System.Globalization.CultureInfo.InvariantCulture) + Convert.ToDecimal((string?)null) + Convert.ToDouble("2.5", System.Globalization.CultureInfo.InvariantCulture) + Convert.ToDouble((string?)null)); try { Convert.ToDecimal("x"); } catch (FormatException e) { L(e.Message); }
        """)]
    [InlineData("unesc", """
        foreach (var s in new[] { "a%20b", "%C3%A9%zz%", "%C3x", "%f0%9f%98%80%41", "%E9%20", "+%2B", "%ff%C3%A9", "%00", "" }) L(Uri.UnescapeDataString(s));
        """)]
    [InlineData("html", """
        foreach (var s in new[] { "<a href=\"x\">'&é ÿĀ\u00a0", "😀", "a\ud83dz", "\ude00", "\u007f\u0080", "" }) { L(System.Net.WebUtility.HtmlEncode(s)); L(System.Net.WebUtility.UrlEncode(s)); } L(System.Net.WebUtility.UrlEncode("a b-_.!*()~'/+é%")); L("" + (System.Net.WebUtility.HtmlEncode(null) is null));
        """)]
    [InlineData("obj equals", """
        L("" + object.Equals(1, 1) + object.Equals("a", "a") + Equals(new Ro(1), new Ro(1)) + object.Equals(1.0m, 1m) + object.Equals((int?)null, (int?)null) + object.Equals(new DateTime(2020,1,1), new DateTime(2020,1,1)));
        """)]
    [InlineData("group", """
        string W<T>(T x) => "<" + x + ">"; L(string.Join("", new[] { 1.10m }.Select(W<decimal>)) + string.Join("", new[] { 1, 2 }.Select(W)));
        """)]
    public void Everyday_members_a_second_audit_missed_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Everyday_members_a_second_audit_missedTypes, body);

    // Generic code that orders, compares or names its T: by what T stands for.
    private const string Code_for_any_T_that_orders_and_comparesTypes = """
        public enum Ec { Aa, Bb = 5, Cc } public record Rq(int A); public class Os<T>(List<T> l) where T : notnull { public T? Mx() => l.Max(); public string Srt() { var c = l.ToList(); c.Sort(); return string.Join(",", c) + "|" + string.Join(",", l.OrderByDescending(x => x)) + "|" + string.Join(",", l.Order()) + l.Min(); } public string Arr() { var a = l.ToArray(); Array.Sort(a); return string.Join(",", a); } public int Fi(T x) => l.FindIndex(y => y.Equals(x)); }
        public static class En { public static string All<T>() where T : struct, Enum => string.Join(",", Enum.GetValues<T>()) + string.Join(",", Enum.GetNames<T>()); public static T P<T>(string s) where T : struct, Enum => Enum.Parse<T>(s, true); public static T? Tp<T>(string s) where T : struct, Enum => Enum.TryParse<T>(s, true, out var v) && Enum.IsDefined(v) ? v : null; public static bool Same<T>(T a, T b) where T : IEquatable<T> => a.Equals(b); public static bool Same2<T>(T a, T b) => a!.Equals(b); public static string Kind<T>(T x) => typeof(T) == typeof(int) ? "int" : typeof(T) == typeof(string) ? "str" : typeof(T) != typeof(decimal) ? "?" : "dec"; public static T Clamp<T>(T v, T lo, T hi) where T : IComparable<T> => v.CompareTo(lo) < 0 ? lo : v.CompareTo(hi) > 0 ? hi : v; }
        """;

    [Theory]
    [InlineData("order", """
        L(new Os<int>([3, 10, 2]).Srt() + new Os<int>([3, 10]).Mx()); L(new Os<string>(["b", "A", "c"]).Srt() + new Os<string>(["b", "A"]).Mx()); L(new Os<decimal>([1.10m, 0.5m, 20m]).Srt()); L(new Os<long>([10, 9, long.MaxValue]).Srt()); L(new Os<Ec>([Ec.Cc, Ec.Aa]).Srt()); L(new Os<DateTime>([new(2025, 1, 1), new(2024, 1, 1)]).Mx().Year + ""); L(new Os<double>([10.5, 9, double.NaN]).Srt()); L(new Os<char>(['b', 'a']).Arr() + new Os<decimal>([2m, 10m, 1.0m]).Arr());
        """)]
    [InlineData("order local", """
        string Srt<T>(IEnumerable<T> l) => string.Join(",", l.OrderByDescending(y => y)); L(Srt([1, 20, 3]) + Srt(["a", "b"]) + Srt([1.5m, 10m])); int S<T>(List<T> l, Func<T, int> f) => l.Sum(f); L("" + S([1, 2], x => x) + S(["a", "bb"], x => x.Length));
        """)]
    [InlineData("enum t", """
        L(En.All<Ec>() + En.P<Ec>("bb") + En.Tp<Ec>("cc") + (En.Tp<Ec>("zz") is null) + (En.Tp<Ec>("77") is null));
        """)]
    [InlineData("eq t", """
        L("" + En.Same(1, 1) + En.Same("a", "b") + En.Same(1.0m, 1m) + En.Same(new Rq(1), new Rq(1)) + En.Same(double.NaN, double.NaN) + En.Same2(new Rq(1), new Rq(2)) + En.Same2("x", "x") + new Os<Rq>([new(1), new(2)]).Fi(new(2))); try { En.Same<string>(null!, "a"); } catch (NullReferenceException) { L("nre"); } L("" + En.Same<string>("a", null!));
        """)]
    [InlineData("typeof", """
        L(En.Kind(1) + En.Kind("a") + En.Kind(1.5m) + En.Kind(2L)); L("" + En.Clamp(5, 1, 3) + En.Clamp(1.5m, 2m, 3m) + En.Clamp("b", "c", "d"));
        """)]
    public void Code_for_any_T_that_orders_and_compares_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Code_for_any_T_that_orders_and_comparesTypes, body);

    // A timer's token, spans of time, and a source that's gone: a search box that cancels the search before.
    [Fact]
    public void Cancellation_runs_as_in_dotnet() => Same("cancellation",
        "public class Srch { private CancellationTokenSource? _c; public async Task<string> Go(string q) { _c?.Cancel(); _c?.Dispose(); _c = new CancellationTokenSource(); var t = _c.Token; try { await Task.Delay(5, t); return q; } catch (OperationCanceledException) { return \"-\"; } } }", """
        public static async Task<string> Run()
        {
            var o = "";
            await Task.Delay(TimeSpan.FromMilliseconds(5));
            using var c = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
            try { await Task.Delay(TimeSpan.FromSeconds(50), c.Token); } catch (OperationCanceledException) { o += "c"; }
            using var d = new CancellationTokenSource();
            d.CancelAfter(TimeSpan.FromMilliseconds(10));
            try { await Task.Delay(50000, d.Token); } catch (OperationCanceledException) { o += d.IsCancellationRequested; }
            try { await Task.Delay(TimeSpan.FromSeconds(-5)); } catch (ArgumentOutOfRangeException e) { o += e.ParamName; }
            var b = new CancellationTokenSource(); var t = b.Token;
            b.Dispose(); b.Dispose();
            try { b.Cancel(); } catch (ObjectDisposedException e) { o += e.Message; }
            try { _ = b.Token; } catch (ObjectDisposedException) { o += "token"; }
            try { b.CancelAfter(5); } catch (ObjectDisposedException) { o += "after"; }
            var s = new Srch(); var first = s.Go("a"); var next = s.Go("b");
            return o + b.IsCancellationRequested + t.IsCancellationRequested + await first + await next + await s.Go("c");
        }
        """);

    // Variance, tuples' names, tests of a T, switch over an interface: which class an object is.
    private const string What_an_objects_type_saysTypes = """
        public class A { public virtual string N => "A"; } public class B : A { public override string N => "B"; }
        public interface IOut<out T> { T Get(); } public class BSrc : IOut<B> { public B Get() => new(); } public class ASrc : IOut<A> { public A Get() => new(); }
        public record Ev(int X); public record Click(int Y) : Ev(Y); public interface IHandle<in T> { string On(T e); } public class OnClick : IHandle<Click> { public string On(Click e) => "c" + e.Y; } public class LogAll : IHandle<Ev> { public string On(Ev e) => "l" + e.X; }
        public interface ICol<T> { string Head { get; } } public class Col<T, V>(string h, Func<T, V> f) : ICol<T> { public string Head => h; public V F(T x) => f(x); }
        public class TextCol<T>(Func<T, string> f) : ICol<T> { public string Head => "text"; public string F(T x) => f(x); } public class Tb<T>(params ICol<T>[] cs) { public string R() => string.Join(",", cs.Select(c => c.Head)); }
        public interface IShape; public class Sq(int x) : IShape { public int X = x; } public class Ci(int x) : IShape { public int X = x; } public record struct Tri(int A) : IShape;
        public interface IEvt; public record Added(int Id) : IEvt; public record Gone(string W) : IEvt;
        [Flags] public enum Fl { None, A = 1, B = 2 }
        public static class Bus { public static string Get<T>(IEvt e) where T : class, IEvt => (e is T ? "yes" : "no") + (e is T t ? t.ToString() : "-") + ((e as T) is null); public static string Sw<T>(IEvt e) where T : class, IEvt { switch (e) { case T t: return "T" + t; default: return "d"; } } public static int Cnt<T>(IEnumerable<IEvt> l) where T : IEvt => l.OfType<T>().Count(); public static T Cst<T>(IEvt e) where T : class, IEvt => (T)e; public static bool Hf<T>(T v, T f) where T : struct, Enum => v.HasFlag(f); }
        public interface IObs { string P(); } public class Oa : IObs { public string P() => "a"; } public class Ob : IObs { public string P() => "b"; } public class Subj { private readonly List<IObs> _o = new(); public void Add(IObs o) => _o.Add(o); public bool Rem(IObs o) => _o.Remove(o); public string All() => string.Concat(_o.Select(x => x.P())); public int Ix(IObs o) => _o.IndexOf(o); public bool Has(IObs o) => _o.Contains(o); }
        """;

    [Theory]
    [InlineData("covariant", """
        foreach (var x in new IOut<A>[] { new ASrc(), new BSrc() }) L(x.Get().N);
        """)]
    [InlineData("contravariant", """
        L(string.Join(",", new List<IHandle<Click>> { new OnClick(), new LogAll() }.Select(h => h.On(new Click(3)))));
        """)]
    [InlineData("named tuple", """
        L(new Tb<(string N, int P)>(new TextCol<(string N, int P)>(x => x.N), new Col<(string N, int P), int>("p", x => x.P)).R());
        """)]
    [InlineData("named tuple only", """
        L(new Tb<(string N, int P)>(new Col<(string N, int P), int>("p", x => x.P)).R());
        """)]
    [InlineData("switch stmt", """
        foreach (IShape s in new IShape[] { new Sq(1), new Ci(2), new Tri(3) }) switch (s) { case Sq q: L("s" + q.X); break; case Ci { X: > 1 } c: L("c" + c.X); break; case Tri t: L("t" + t.A); break; case null: L("n"); break; default: L("?"); break; }
        """)]
    [InlineData("T tests", """
        IEvt e = new Added(1); L(Bus.Get<Added>(e) + Bus.Get<Gone>(e) + Bus.Sw<Added>(e) + Bus.Sw<Gone>(e) + Bus.Cnt<Added>([e, new Gone("x"), e]) + Bus.Cst<Added>(e).Id); L("" + Bus.Hf(Fl.A | Fl.B, Fl.B) + Bus.Hf(Fl.A, Fl.B)); try { Bus.Cst<Gone>(e); } catch (InvalidCastException) { L("ice"); }
        """)]
    [InlineData("iface eq", """
        IObs a = new Oa(), b = new Ob(), a2 = new Oa(); L("" + (a == b) + (a == a) + (a != a2) + (a.Equals(a2))); var s = new Subj(); s.Add(a); s.Add(b); L("" + s.Rem(a2) + s.Rem(a) + s.All() + s.Ix(b) + s.Has(a) + s.Has(b));
        """)]
    [InlineData("struct test", """
        IShape s = new Tri(4); L((s is Tri) + "" + (s is Tri { A: 4 }) + (s switch { Tri t => t.A, Sq q => q.X, _ => 0 }));
        """)]
    [InlineData("timers", """
        try { new CancellationTokenSource(-2); } catch (ArgumentOutOfRangeException x) { L(x.Message); } var c = new CancellationTokenSource(); try { c.CancelAfter(-2); } catch (ArgumentOutOfRangeException x) { L(x.Message); } M(() => { Task.Delay(TimeSpan.FromMilliseconds(-5)); return "x"; }); M(() => { Task.Delay(-5); return "x"; }); M(() => { c.CancelAfter(TimeSpan.FromMilliseconds(-5)); return "x"; }); M(() => { new CancellationTokenSource(TimeSpan.FromMilliseconds(-5)); return "x"; });
        """)]
    public void What_an_objects_type_says_run_as_in_dotnet(string name, string body) => SameElsewhere(name, What_an_objects_type_saysTypes, body);

    // An IComparer of a type without an order; using var of an IDisposable; x?.GetType().
    private const string Your_own_comparers_and_what_a_using_holdsTypes = """
        public class D : IDisposable { public static int N; public void Dispose() => N++; public static IDisposable Make() => new D(); } public class An { } public class Dg : An { } public class Rect(int w, int h) { public int W => w; public void Deconstruct(out int a, out int b) { a = w; b = h; } }
        public record P1(int Id, string Name, int Stock); public class ByStock : IComparer<P1> { public int Compare(P1? a, P1? b) => a!.Stock.CompareTo(b!.Stock); }
        """;

    [Theory]
    [InlineData("using var", """
        { using var d = D.Make(); L("in"); } using (var d = D.Make()) { L("in2"); } L("" + D.N);
        """)]
    [InlineData("gettype", """
        An? a = new Dg(); L(a?.GetType().Name ?? "-"); a = null; L(a?.GetType().Name ?? "-"); var ex = new Exception("x", new ArgumentException("y")); L(ex.InnerException?.GetType().Name ?? "-"); L(ex.InnerException?.InnerException?.GetType().Name ?? "none");
        """)]
    [InlineData("comparer own", """
        P1[] p = [new(1, "a", 3), new(2, "b", 1), new(3, "c", 2)]; var data = p.ToList(); L(string.Join(",", data.OrderBy(x => x, new ByStock()).Select(x => x.Id)) + string.Join(",", data.Order(new ByStock()).Select(x => x.Id)) + data.Max(new ByStock())!.Id + data.MaxBy(x => x, new ByStock())!.Id + string.Join(",", data.Order(Comparer<P1>.Create((a, b) => b.Id - a.Id)).Select(x => x.Id))); Array.Sort(p, new ByStock()); L(string.Join(",", p.Select(x => x.Id))); L(string.Join(",", data.OrderDescending(new ByStock()).Select(x => x.Id)));
        """)]
    [InlineData("comparer set", """
        var s = new SortedSet<P1>(new ByStock()) { new(1, "a", 3), new(2, "b", 1) }; L(string.Join(",", s.Select(x => x.Id)) + s.Min!.Id);
        """)]
    public void Your_own_comparers_and_what_a_using_holds_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Your_own_comparers_and_what_a_using_holdsTypes, body);

    // What a lambda in a field or a generic local function declares; structs through interfaces; static constructors; null dates as JSON.
    private const string Code_written_out_more_than_onceTypes = """
        public class Opt { public Func<string, int> Parse = s => int.TryParse(s, out var n) ? n : 0; public Func<string, int> P2 { get; set; } = s => { var ok = int.TryParse(s, out var n); return ok ? n : 0; }; public Func<int?, string> F3 = v => v is { } k ? "k" + k : "n"; public Func<int, string> F4 { get; init; } = v => { switch (v) { case var t when t > 2: return "b" + t; default: return "s"; } }; } public class Opt2 : Opt { public Func<string, bool> Q = s => s.Split(',') is [var a, ..] && a == "x"; }
        public interface IInc { int Go(); int Pr => Go() + 1; } public readonly record struct W(int N) : IInc { public int Go() => N; } public struct Wm : IInc { public int N; public int Go() => ++N; } public class Wc : IInc { public int Go() => 9; }
        public interface IM<T> { T Merge(T o); } public record struct Mo(int A) : IM<Mo> { public Mo Merge(Mo o) => new(A + o.A); } public class St<T>(T x) where T : IInc { public T X = x; public int R() => X.Go() + X.Go(); }
        public static class Gx { public static int G<T>(this T t) where T : IInc => t.Go(); public static T Fold<T>(IEnumerable<T> l, T z) where T : IM<T> { foreach (var x in l) z = z.Merge(x); return z; } public static int Rf<T>(ref T t) where T : IInc => t.Go() + t.Go(); }
        public class Tk { public static readonly Tk Red = new("r"), Blue = new("b"); static int _n; public int Id; public string N; Tk(string n) { N = n; Id = ++_n; } public static int Count => _n; public static Tk Mk(string s) => new(s); }
        public static class Sa { public static int A = Next(); static int _c; static int Next() => ++_c; public static int C => _c; } public static class Sb { public static string T = Mk(); static string? _s; static List<int>? _l; static string Mk() { _s = "m"; (_l ??= new()).Add(1); return "t"; } public static string All => T + _s + _l?.Count; }
        public static class Rates { static readonly Dictionary<string, int> _m = new(); public static readonly int Base = Load(); static int Load() { _m["b"] = 5; return 7; } static Rates() { _m["x"] = _m.Count + Base; } public static int Get(string k) => _m[k]; }
        public class A1 { public DateTimeOffset? Of { get; set; } public Dictionary<string, DateTimeOffset?> D { get; set; } = new() { ["a"] = null }; public DateTimeOffset?[] R { get; set; } = [null]; } public record R1(int Id, string Name); public record R2(int Id, string Name, long Q) : R1(Id, Name); public class P3 { public int X; } public class Cmp : IComparer<P3> { public int Compare(P3? a, P3? b) => a!.X - b!.X; }
        """;

    [Theory]
    [InlineData("opt", """
        L(new Opt().Parse("1") + new Opt().Parse("x") + "" + new Opt().P2("5") + new Opt().P2("z") + new Opt().F3(3) + new Opt().F3(null) + new Opt().F4(5) + new Opt().F4(1)); L("" + new Opt2().Q("x,y") + new Opt2().Parse("7")); int Lf() { var o = new Opt(); return o.P2("8"); } L("" + Lf());
        """)]
    [InlineData("local gen", """
        static string F<T>(T x) { if (int.TryParse(x + "", out var n)) return "n" + n; var (a, b) = (1, x); if (x is var r && r is not null) return "no" + r + a + b; return "-"; } L(F(1) + F("a") + F(2.5));
        """)]
    [InlineData("struct gen", """
        static int G<T>(T t) where T : IInc => t.Go() + t.Pr; L("" + G(new W(4)) + new W(5).G() + new[] { new W(4), new W(6) }.Cast<IInc>().Sum(x => x.Go()) + new St<W>(new W(3)).R() + G(new Wc()) + new Wc().G());
        """)]
    [InlineData("struct gen mut", """
        var w = new Wm { N = 1 }; L("" + Gx.Rf(ref w) + w.N + w.G() + w.N + new St<Wm>(w).R() + w.N); L("" + Gx.Fold([new Mo(1), new Mo(2)], new Mo(5)).A); IInc b = w; L("" + b.Go() + b.Go() + w.N);
        """)]
    [InlineData("static ctor", """
        L(Rates.Get("x") + "" + Rates.Get("b"));
        """)]
    [InlineData("json dto null", """
        L(System.Text.Json.JsonSerializer.Serialize(new A1())); L(System.Text.Json.JsonSerializer.Serialize(new A1 { Of = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)) }));
        """)]
    [InlineData("parse sep", """
        L("" + DateTime.TryParseExact("31/12/2024", "dd/MM/yyyy", null, DateTimeStyles.None, out var d) + d.Day + DateTime.TryParseExact("10:30", "HH:mm", null, DateTimeStyles.None, out var e) + e.Minute + TimeOnly.TryParseExact("10:30", "HH:mm", null, DateTimeStyles.None, out var t) + t.Hour + DateTime.TryParseExact("31.12.2024", "dd/MM/yyyy", null, DateTimeStyles.None, out _) + DateTime.TryParseExact("31-12-2024", "dd/MM/yyyy", null, DateTimeStyles.None, out _));
        """)]
    [InlineData("list enumerator", """
        var l = new List<int> { 1, 2, 3 }; using var e = l.GetEnumerator(); L("" + e.MoveNext() + e.Current); l.Clear(); try { e.MoveNext(); } catch (InvalidOperationException x) { L(x.Message); }
        """)]
    [InlineData("base deconstruct", """
        var r2 = new R2(1, "q", 3); L("" + (r2 is (1, "q")) + (r2 is (1, _, 3)));
        """)]
    [InlineData("comparer", """
        P3[] a = [new() { X = 3 }, new() { X = 1 }]; L(string.Join(",", a.Order(new Cmp()).Select(p => p.X)) + a.Max(new Cmp())!.X + string.Join(",", a.OrderBy(x => x, new Cmp()).Select(p => p.X)));
        """)]
    public void Code_written_out_more_than_once_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Code_written_out_more_than_onceTypes, body);

    // A counter below the fields whose constructors count.
    private const string Statics_without_an_initializer_keep_what_they_haveTypes = """
        public class Tk { public static readonly Tk Red = new("r"), Blue = new("b"); static int _n; public int Id; public string N; Tk(string n) { N = n; Id = ++_n; } public static int Count => _n; public static Tk Mk(string s) => new(s); }
        public static class Sa { public static readonly int A = Next(); static int _c; static int Next() => ++_c; public static int C => _c; } public static class Sb { public static readonly string T = Mk(); static string? _s; static List<int>? _l; static string Mk() { _s = "m"; (_l ??= new()).Add(1); return "t"; } public static string All => T + _s + _l?.Count; }
        """;

    [Theory]
    [InlineData("static order", """
        L($"{Tk.Blue.Id} {Tk.Count} {Tk.Mk("z").Id}"); L("" + Sa.A + Sa.C); L(Sb.All);
        """)]
    public void Statics_without_an_initializer_keep_what_they_have_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Statics_without_an_initializer_keep_what_they_haveTypes, body);

    // Types whose methods make more types of them, a type's own operator true, casts in a foreach.
    private const string FluentTypes = """
        public abstract class Parser<T> { public abstract bool Try(string s, ref int i, out T v); public Parser<List<T>> Many() => new ManyP<T>(this); public Parser<(T A, U B)> Then<U>(Parser<U> n) => new SeqP<T, U>(this, n); public Parser<U> Select<U>(Func<T, U> f) => new MapP<T, U>(this, f); public Parser<T> Or(Parser<T> o) => new OrP<T>(this, o); }
        public class CharP(Func<char, bool> f) : Parser<char> { public override bool Try(string s, ref int i, out char v) { if (i < s.Length && f(s[i])) { v = s[i++]; return true; } v = default; return false; } }
        public class ManyP<T>(Parser<T> p) : Parser<List<T>> { public override bool Try(string s, ref int i, out List<T> v) { v = new(); while (p.Try(s, ref i, out var x)) v.Add(x); return true; } }
        public class SeqP<A, B>(Parser<A> a, Parser<B> b) : Parser<(A A, B B)> { public override bool Try(string s, ref int i, out (A A, B B) v) { var at = i; if (a.Try(s, ref i, out var x) && b.Try(s, ref i, out var y)) { v = (x, y); return true; } i = at; v = default; return false; } }
        public class MapP<A, B>(Parser<A> a, Func<A, B> f) : Parser<B> { public override bool Try(string s, ref int i, out B v) { if (a.Try(s, ref i, out var x)) { v = f(x); return true; } v = default!; return false; } }
        public class OrP<T>(Parser<T> a, Parser<T> b) : Parser<T> { public override bool Try(string s, ref int i, out T v) => a.Try(s, ref i, out v) || b.Try(s, ref i, out v); }
        public interface INode { string Show(); INode Next(); }
        public class Grow<A, B>(A a, B b) : INode { public string Show() => a + "/" + b; public INode Next() => new Grow<B, List<A>>(b, new List<A> { a }); public INode Swap() => new Grow<List<B>, A>(new List<B> { b }, a); public INode Two() => new Grow<A[], B>(new[] { a }, b); }
        public abstract class P<T> { public abstract T Get(); } public class Pt : P<(int Q, int W)> { public override (int Q, int W) Get() => (1, 2); }
        public class Ok { public int N; public static bool operator true(Ok c) => c.N > 0; public static bool operator false(Ok c) => c.N <= 0; } public struct Yes(int n) { public int N = n; public static bool operator true(Yes c) => c.N > 0; public static bool operator false(Yes c) => c.N <= 0; }
        public class Ani { public string N = "a"; } public class Dog : Ani { public int Age = 3; } public class Cat : Ani { }
        public class Holder<T>(T v) { public T V = v; public Holder<U> To<U>(Func<T, U> f) => new(f(V)); public Holder<Holder<T>> Up() { return Wrap(this); } static Holder<X> Wrap<X>(X x) => new(x); public object Any() => new Tag<T>(V); } public interface ITag { string Say(); } public class Tag<T>(T v) : ITag { public string Say() => "t" + v; }
        """;

    [Theory]
    [InlineData("parsers", """
        var digit = new CharP(char.IsDigit); var num = digit.Then(digit.Many()).Select(t => int.Parse(t.A + string.Concat(t.B))); var i = 0; L(num.Try("123+45", ref i, out var v) + "" + v + i); var sum = num.Then(new CharP(c => c == '+').Then(num).Select(x => x.B).Many()).Select(x => x.A + x.B.Sum()); i = 0; L(sum.Try("1+2+39", ref i, out v) + "" + v);
        """)]
    [InlineData("growing", """
        INode g = new Grow<int, string>(1, "a"); L(g.Show()); g = g.Next(); L(g.Show().StartsWith("a/") + "");
        """)]
    [InlineData("made by methods", """
        var h = new Holder<int>(2).To(x => "s" + x).To(s => s.Length * 1.5); ITag a = (ITag)h.Any(), b = (ITag)new Holder<int>(2).Up().V.Any(); L(a.Say() + b.Say());
        """)]
    [InlineData("tuple names of a base class", """
        P<(int, int)> p = new Pt(); L(p.Get() + ""); P<(int A, int B)> q = new Pt(); L(q.Get().B + "");
        """)]
    [InlineData("operator true", """
        var c = new Ok(); if (c) L("yes"); else L("no"); c.N = 2; while (c) { L("w" + c.N); c.N--; } for (c.N = 1; c; c.N--) L("f"); do { c.N++; } while (new Yes(3 - c.N)); L(c.N + (c ? "t" : "f") + (new Yes(0) ? "t" : "f")); Yes? none = null; L(c switch { { } when new Yes(1) => "arm", _ => "other" });
        """)]
    [InlineData("foreach casts", """
        var pets = new List<Ani> { new Dog(), new Dog { Age = 5 } }; foreach (Dog d in pets) L("" + d.Age); L("" + pets.Cast<Dog>().Sum(d => d.Age)); pets.Add(new Cat()); try { foreach (Dog d in pets) L(d.N + d.Age); } catch (InvalidCastException e) { L(e.Message.Contains("Cat") + ""); } try { L("" + pets.Cast<Dog>().Last().Age); } catch (InvalidCastException) { L("cast"); }
        """)]
    public void Fluent_run_as_in_dotnet(string name, string body) => SameElsewhere(name, FluentTypes, body);

    // A match's groups, one by one.
    private const string MatchGroupsTypes = """
        public class Zq { }
        """;

    [Theory]
    [InlineData("groups", """
        var m = System.Text.RegularExpressions.Regex.Match("a-1", @"(\w)-(\d)"); foreach (System.Text.RegularExpressions.Group g in m.Groups) L(g.Value); L(string.Join("|", m.Groups.Cast<System.Text.RegularExpressions.Group>().Skip(1).Select(g => g.Value))); L("" + Convert.ToInt32('a'));
        """)]
    public void MatchGroups_run_as_in_dotnet(string name, string body) => SameElsewhere(name, MatchGroupsTypes, body);

    // default(X) for a member of another type; partial methods of generic types.
    private const string DefaultsTypes = """
        public interface IB { string N(); } public struct Sy : IB { public int V { get; set; } public string N() => "sy" + V; }
        public class H { public int? A = default(int); public int? B { get; set; } = default(int); public Sy? S = default(Sy); public DateTime? D = default(DateTime); public int? Z = default; public bool? Bo = default(bool); public static readonly int? St = default(int); public IB I = default(Sy); }
        public class Hold<T> { public T V = default(T)!; public T W { get; set; } = default(T)!; }
        public partial class Vm<T> { public T V = default!; public int Seen; partial void OnSet(T v); public void Set(T v) { V = v; OnSet(v); } public partial U Mk<U>(U a, T b); }
        public partial class Vm<T> { partial void OnSet(T v) { Seen++; } public partial U Mk<U>(U x, T y) => new List<U> { x }[0]; }
        public static partial class Lg { static partial void Note<T>(T v); public static string All = ""; public static string Go(int v) { Note(v); Note("s"); return All; } }
        public static partial class Lg { static partial void Note<T>(T v) { All += typeof(T).Name + v; } }
        """;

    [Theory]
    [InlineData("default of another type", """
        var h = new H(); L($"[{h.A}][{h.B}][{h.S?.N()}][{h.D == null}][{h.Z}][{h.Bo}][{H.St}][{h.I.N()}]"); L(new Hold<int>().V + "" + new Hold<int>().W + (new Hold<string>().V == null) + (new Hold<int?>().W == null));
        """)]
    [InlineData("partial methods", """
        var v = new Vm<int>(); v.Set(3); L(v.Seen + "" + v.V + v.Mk("a", 1)); L(Lg.Go(3));
        """)]
    public void Defaults_run_as_in_dotnet(string name, string body) => SameElsewhere(name, DefaultsTypes, body);

    // Text through generic families, copies of grids, switches the compiler knows are complete, default pairs.
    private const string UsualTypes = """
        public class Msg<T> { public T? Body { get; set; } public override string ToString() => $"Msg:{Body}"; }
        public class Ping : Msg<int> { public override string ToString() => $"Ping:{Body}"; }
        public class Ok<T> : Msg<T> { public override string ToString() => $"Ok:{Body}"; }
        public abstract record Rs<T>; public record Good<T>(T V) : Rs<T>; public record Bad<T>(string E) : Rs<T>;
        public abstract class Fld<T> { public T? V { get; set; } public abstract override string ToString(); } public class TxF : Fld<string> { public override string ToString() => $"[{V}]"; }
        public abstract class NG { public abstract string Name { get; } public override string ToString() => $"NG {Name}"; } public class G1<T> : NG { public T? X { get; set; } public override string Name => "g1"; public override string ToString() => $"G1 {X}"; } public class G2 : NG { public override string Name => "g2"; }
        public record Nd(int V, Nd? L, Nd? R); public record Aa(int I, Bb? B, Cc? C); public record Bb(int I, Cc? C, Cc? D); public record Cc(string S, Nd? N);
        public record struct Pt(int X, int Y); public struct Cell { public int V { get; set; } } public class Mine { public string? A { get; set; } }
        public class Rq { public List<int> L { get; } = new(); public Mine M { get; } = new(); public List<int> Z { get; set; } = null!; public Func<int> F { get; set; } = null!; public DateTime D { get; set; } public string N { get; set; } = ""; }
        public class Lru<K, V>(int cap) where K : notnull { readonly Dictionary<K, LinkedListNode<KeyValuePair<K, V>>> _m = new(); readonly LinkedList<KeyValuePair<K, V>> _l = new(); public V? Get(K k) { if (!_m.TryGetValue(k, out var n)) return default; _l.Remove(n); _l.AddFirst(n); return n.Value.Value; } public void Put(K k, V v) { if (_m.TryGetValue(k, out var o)) { _l.Remove(o); _m.Remove(k); } else if (_m.Count >= cap) { _m.Remove(_l.Last!.Value.Key); _l.RemoveLast(); } _m[k] = _l.AddFirst(new KeyValuePair<K, V>(k, v)); } public string All() => string.Join(" ", _l.Select(p => $"{p.Key}={p.Value}")); }
        """;

    [Theory]
    [InlineData("generic text", """
        Msg<int> m = new Ping { Body = 1 }; L(m.ToString()); L($"{m}"); L(string.Join(",", new List<Msg<int>> { m, new Ok<int> { Body = 2 }, new Msg<int> { Body = 3 } })); Msg<string> s = new Ok<string> { Body = "x" }; L(s + "" + (m, 1)); Fld<string> f = new TxF { V = "q" }; L(f.ToString()); L(string.Join(";", new List<Msg<int>> { new Ok<int> { Body = 2 }, m }.OrderBy(x => x.ToString()).Select(x => x.Body)));
        """)]
    [InlineData("generic records", """
        void P<TV>(TV v) => L($"{v}"); Rs<int> a = new Good<int>(5), b = new Bad<int>("no"); P(a.ToString()); P($"{b}"); P(a == new Good<int>(5)); P(a == b); P(new Dictionary<Rs<int>, int> { [a] = 7 }[new Good<int>(5)]); var h = new HashSet<Rs<int>> { a, b, new Bad<int>("no") }; P(h.Count);
        """)]
    [InlineData("generic below a plain one", """
        NG a = new G1<int> { X = 4 }, b = new G2(), c = new G1<string> { X = "s" }; L($"{a} {b} {c}");
        """)]
    [InlineData("shared parts", """
        void P<TV>(TV v) => L($"{v}"); var n = new Nd(1, new Nd(2, null, null), new Nd(3, new Nd(4, null, null), null)); P(n.ToString()); var a = new Aa(1, new Bb(2, new Cc("x", n), null), new Cc("y", null)); P(a.ToString()); P(a == a with { }); P(a == a with { C = new Cc("y", n) }); P(new Dictionary<Aa, int> { [a] = 3 }[a with { C = new Cc("y", null) }]); P((a, n).ToString()); P((n, n).Equals((n with { }, n))); P(new KeyValuePair<Cc, Nd>(new Cc("k", n), n).ToString()); P(new { A = a, N = n }.ToString()!);
        """)]
    [InlineData("copies of grids", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.Message); } } var a = new int[,] { { 1, 2 }, { 3, 4 } }; var b = (int[,])a.Clone(); b[0, 0] = 9; P(a[0, 0] + " " + b[0, 0] + b[1, 1]); var c = new int[2, 3]; Array.Copy(a, c, 4); P(string.Join(",", c.Cast<int>())); Array.Copy(a, 1, c, 3, 2); P(string.Join(",", c.Cast<int>())); Try(() => Array.Copy(a, c, 5)); Try(() => Array.Copy(c, a, 6)); int[,]? z = null; Try(() => Array.Copy(z!, a, 1)); Try(() => Array.Copy(a, z!, 1)); Try(() => z!.Clone()); var s = new Cell[1, 2]; s[0, 1].V = 3; var t = (Cell[,])s.Clone(); t[0, 1].V = 4; P(s[0, 1].V + "" + t[0, 1].V + t.GetLength(0) + t.GetLength(1)); Array.Copy(t, s, 2); t[0, 1].V = 5; P(s[0, 1].V); var q = new string[2, 1, 2]; P(((string[,,])q.Clone()).Length + "" + q.Rank);
        """)]
    [InlineData("complete switches", """
        foreach (var (x, y) in new[] { (true, true), (true, false), (false, true), (false, false) }) { L((x, y) switch { (true, true) => "both", (true, false) => "x", (false, _) => "none" }); L((x, y) switch { (true, true) => "both", (_, _) => "other" }); L((x, y) switch { (true, _) => "t", (_, var s) => "s" + s }); }
        Pt p = new(1, 2); L(p switch { { X: 0 } => "0", { X: var q } => "x" + q }); L(p switch { { X: 0 } => "0", { } s => "s" + s.Y }); foreach (var a in new int[][] { [], [1], [1, 2, 3] }) L(a switch { [] => "e", [var one] => "1", [var f, .., var l] => f + "" + l });
        """)]
    [InlineData("switches that miss", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.Message); } } Pt p = new(1, 2); Try(() => P(p switch { { X: 0 } => "0" })); var t = (1, "a"); Try(() => P(t switch { (2, _) => "2" })); Try(() => P((p.X, p.Y) switch { (2, _) => "2" })); Mine m = new() { A = "z" }; Try(() => P(m switch { { A: "b" } => "b" })); Try(() => P(new List<int> { 1 } switch { [] => "e" })); Try(() => P(new[] { 1 } switch { [] => "e" })); (string? S, int I) u = (null, 1); Try(() => P(u switch { ({ Length: > 1 }, _) => "l", ({ Length: <= 1 }, _) => "s" })); Mine? nul = null; Try(() => P(nul! switch { { A: null } => "n", { A: not null } => "o" })); Try(() => P(new DateTime(2025, 1, 2) switch { { Year: 1 } => "e" })); Try(() => P((p.X > 0, (string?)null) switch { (true, { }) => "l", (false, { }) => "s" }));
        """)]
    [InlineData("pairs", """
        void P<TV>(TV v) => L($"{v}"); var d = new Dictionary<string, int> { ["a"] = 1 }; var f = d.FirstOrDefault(p => p.Value == 2); P(f.Key == null); P(f.Value); P(f.ToString()); P(d.FirstOrDefault(p => p.Value == 1).Key); P(d.LastOrDefault().Key + d.SingleOrDefault().Value + d.ElementAtOrDefault(4).Value); P(default(KeyValuePair<int, bool>)); var ar = new KeyValuePair<int, string>[2]; P(ar[1].Key + "" + (ar[0].Value is null)); var c = new Lru<string, int>(2); c.Put("a", 1); c.Put("b", 2); c.Get("a"); c.Put("c", 3); P(c.All() + c.Get("b") + c.Get("a"));
        """)]
    [InlineData("nested then more", """
        var n = 4; var r = new Rq { L = { 1, 2 }, M = { A = "a" }, Z = [], F = () => 3, D = new DateTime(2025, 1, 1), N = $"n{n}" }; L(r.L.Count + r.M.A + r.Z.Count + r.F() + r.D.Year + r.N); var q = new Rq { L = { n }, Z = [n, 2], F = delegate { return n; }, N = "z" }; L(q.Z.Count + "" + q.F());
        """)]
    [InlineData("bytes of a base", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.Message); } } P(Convert.ToByte("ff", 16)); P(Convert.ToByte("0x1F", 16)); P(Convert.ToByte("101", 2)); P(Convert.ToByte("255", 10)); P(Convert.ToByte(null, 16)); Try(() => Convert.ToByte("1ff", 16)); Try(() => Convert.ToByte("ffffffff", 16)); Try(() => Convert.ToByte("256", 10)); Try(() => Convert.ToByte("g", 16)); Try(() => Convert.ToByte("", 16)); Try(() => Convert.ToByte("-1", 16)); Try(() => Convert.ToByte("-1", 10)); Try(() => Convert.ToByte("400", 8)); Try(() => Convert.ToByte("1", 3));
        """)]
    public void Usual_run_as_in_dotnet(string name, string body) => SameElsewhere(name, UsualTypes, body);

    // Immutable collections (System.Collections.Immutable), ReadOnlyDictionary and StringReader.
    private const string Immutable_collectionsTypes = """
        public class Zz;
        """;

    [Theory]
    [InlineData("ilist", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } var l = System.Collections.Immutable.ImmutableList.Create(3, 1, 2); void S(System.Collections.Immutable.ImmutableList<int> x) => L(x.Count + ":" + string.Join(",", x)); S(l.Add(3)); S(l); S(l.Sort()); S(l.Insert(1, 9)); S(l.Remove(1)); S(l.RemoveAll(x => x > 1)); S(l.SetItem(0, 7)); S(l.Replace(1, 8)); S(l.AddRange(new[] { 5, 6 }).Reverse()); S(l.RemoveRange(new[] { 3, 2 })); S(l.GetRange(1, 2)); S(l.Clear()); Try(() => P(System.Collections.Immutable.ImmutableList<int>.Empty[0])); Try(() => P(new[] { 1 }.Length)); Try(() => P(System.Collections.Immutable.ImmutableList.Create(1).RemoveAt(4).Count)); Try(() => P(System.Collections.Immutable.ImmutableList.Create(1).Replace(5, 6).Count)); Try(() => P(System.Collections.Immutable.ImmutableList.Create(1).Insert(5, 6).Count)); Try(() => P(System.Collections.Immutable.ImmutableList.Create(1).SetItem(-1, 6).Count)); Try(() => P(System.Collections.Immutable.ImmutableList.Create(1).RemoveRange(0, 6).Count));
        """)]
    [InlineData("ilist2", """
        var l = System.Collections.Immutable.ImmutableList.Create("b", "a"); L("" + l.IndexOf("a") + l.Contains("x") + l.Exists(x => x == "a") + l.Find(x => x == "zz") + l.FindIndex(x => x == "a") + l.TrueForAll(x => x.Length == 1) + string.Join("", l.ConvertAll(x => x.ToUpper())) + l.Where(x => x == "a").Count() + l[1] + l.IsEmpty); l.ForEach(L); var b = l.ToBuilder(); b.Add("c"); b[0] = "z"; L(string.Join("", b.ToImmutable()) + string.Join("", l) + b.Count); foreach (var x in l) L(x); L("" + ReferenceEquals(l, l.Remove("q")));
        """)]
    [InlineData("iarr", """
        var l = System.Collections.Immutable.ImmutableArray.Create(3, 1, 2); void S(System.Collections.Immutable.ImmutableArray<int> x) => L(x.Length + ":" + string.Join(",", x)); S(l.Add(3)); S(l); S(l.Sort()); S(l.Insert(1, 9)); S(l.Remove(1)); S(l.RemoveAt(0)); S(l.SetItem(0, 7)); S(l.AddRange(new[] { 5, 6 })); System.Collections.Immutable.ImmutableArray<int> d = default; L("" + d.IsDefault + d.IsDefaultOrEmpty + l.IsEmpty + (l == l) + (l == l.Add(1))); foreach (var x in l) L("" + x); L("" + l.Sum() + l[2] + l.IndexOf(2) + l.Contains(9)); var bb = System.Collections.Immutable.ImmutableArray.CreateBuilder<int>(); bb.Add(4); S(bb.ToImmutable()); try { L("" + d.Length); } catch (Exception e) { L(e.Message); } try { L("" + l[9]); } catch (Exception e) { L(e.Message); } try { L("" + l.RemoveAt(9)); } catch (Exception e) { L(e.Message); };
        """)]
    [InlineData("idict", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty.Add(5, "a").Add(-1, "b").Add(3, "c"); L(string.Join(" ", d.Select(p => p.Key + p.Value))); var e2 = d.SetItem(5, "z").Remove(3); L(string.Join(" ", e2.Select(p => p.Key + p.Value)) + d.Count + d.ContainsKey(3) + e2.ContainsKey(3) + d[5] + (d.TryGetValue(9, out var v) ? v : "none") + d.GetValueOrDefault(3)); L(string.Join(",", d.Keys) + string.Join(",", d.Values)); L("" + ReferenceEquals(d, d.Add(5, "a"))); var b = d.ToBuilder(); b[7] = "q"; L("" + b.ToImmutable().Count + d.Count); var m = new Dictionary<string, int> { ["x"] = 1 }.ToImmutableDictionary(); L("" + m["x"]); Try(() => P(System.Collections.Immutable.ImmutableDictionary<int, string>.Empty[4])); Try(() => P(System.Collections.Immutable.ImmutableDictionary<int, string>.Empty.Add(4, "a").Add(4, "b").Count));
        """)]
    [InlineData("idict hash", """
        void S<K>(params K[] k) where K : notnull => L(string.Join(" ", System.Collections.Immutable.ImmutableHashSet.CreateRange(k))); S('b', 'a', '\uffff', 'z'); S(5L, -1L, 1L << 33, 3L); S(1.5, -2.0, 0.0, 100.25, 1e300); S(true, false); S((byte)4, (byte)2); S(DayOfWeek.Friday, DayOfWeek.Monday); S(3u, uint.MaxValue, 7u); S((short)-4, (short)3); S(2.5f, -1f, 0f);
        """)]
    [InlineData("iset", """
        var s = System.Collections.Immutable.ImmutableHashSet.Create(3, 1, 3); L(s.Count + string.Join(",", s) + s.Contains(3) + string.Join(",", s.Add(2)) + string.Join(",", s.Union(new[] { 9, 1 })) + string.Join(",", s.Except(new[] { 1 })) + string.Join(",", s.Intersect(new[] { 1, 5 })) + s.SetEquals(new[] { 1, 3 }));
        """)]
    [InlineData("isorted", """
        var s = System.Collections.Immutable.ImmutableSortedSet.Create(3, 1, 3); L(s.Count + string.Join(",", s) + s.Min + s.Max + s[1] + string.Join(",", s.Add(2)) + string.Join(",", s.Reverse())); var d = System.Collections.Immutable.ImmutableSortedDictionary<string, int>.Empty.Add("b", 1).Add("a", 2); L(string.Join(",", d) + d["a"] + string.Join(",", d.Remove("b").Keys));
        """)]
    [InlineData("iqueue", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } var q = System.Collections.Immutable.ImmutableQueue<int>.Empty.Enqueue(1).Enqueue(2); L("" + q.Peek() + string.Join(",", q) + string.Join(",", q.Dequeue()) + q.IsEmpty); var s = System.Collections.Immutable.ImmutableStack.Create(1, 2); L("" + s.Peek() + string.Join(",", s) + string.Join(",", s.Pop(out var top)) + top); Try(() => P(System.Collections.Immutable.ImmutableStack<int>.Empty.Peek()));
        """)]
    [InlineData("rodict", """
        var d = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(new Dictionary<string, int> { ["a"] = 1 }); L("" + d["a"] + d.Count + d.ContainsKey("b") + string.Join(",", d.Keys));
        """)]
    [InlineData("reader", """
        using var r = new System.IO.StringReader("a\nb\r\n\rc"); string? l; while ((l = r.ReadLine()) != null) L("[" + l + "]"); var r2 = new System.IO.StringReader("xy"); L("" + (char)r2.Read() + (char)r2.Peek() + r2.ReadToEnd() + r2.Read());
        """)]
    [InlineData("immutable d7", """
        var m = new Dictionary<string, int> { ["x"] = 1 }.ToImmutableDictionary(); L("" + m["x"]);
        """)]
    [InlineData("immutable d8", """
        var m = new[] { "a", "bb" }.ToImmutableDictionary(x => x.Length); L("" + m[2]);
        """)]
    [InlineData("immutable d9", """
        var m = new[] { "a", "bb" }.ToImmutableDictionary(x => x.Length, x => x + "!"); L("" + m[2]);
        """)]
    [InlineData("immutable da", """
        var d = ImmutableDictionary<int, string>.Empty.Add(5, "a"); L("" + d.GetValueOrDefault(3) + d.GetValueOrDefault(5));
        """)]
    [InlineData("immutable db", """
        var l = new[] { 3, 1 }.ToImmutableList(); var s = l.ToImmutableHashSet(); var a = l.ToImmutableArray(); var oo = l.ToImmutableSortedSet(); L("" + l.Count + s.Count + a.Length + oo.Min + string.Join(",", a.Select(x => x * 2)));
        """)]
    [InlineData("immutable dc", """
        ImmutableArray<int> x = [1, 2, 3]; ImmutableList<string> y = ["a", "b"]; L("" + x.Length + y.Count);
        """)]
    public void Immutable_collections_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Immutable_collectionsTypes, body);

    // Convert, char, culture, MathF and Debug members, calls left out by [Conditional], structs as sequences, formats of the app's own.
    private const string Smaller_membersTypes = """
        public class Zz;
        """;

    [Theory]
    [InlineData("title", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P(System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase("hello big WORLD o'neil it's a-b x_y 12ab \u00e9t\u00e9 \u01c6"))); Try(() => P(System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase("war AND peace\tMIXed caSE")));
        """)]
    [InlineData("week", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P(string.Join(",", Enumerable.Range(0, 60).Select(i => new DateTime(2019, 12, 20).AddDays(i * 37)).SelectMany(d => new[] { System.Globalization.CalendarWeekRule.FirstDay, System.Globalization.CalendarWeekRule.FirstFullWeek, System.Globalization.CalendarWeekRule.FirstFourDayWeek }.Select(r => System.Globalization.CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(d, r, DayOfWeek.Monday))))));
        """)]
    [InlineData("cats", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P(string.Join(",", Enumerable.Range(0, 0x250).Select(i => (int)char.GetUnicodeCategory((char)i)).Chunk(16).Select(c => c.Aggregate(0, (a, b) => unchecked(a * 31 + b))))));
        """)]
    [InlineData("d1", """
        var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty.Add(5, "a"); L("" + d.Count);
        """)]
    [InlineData("d2", """
        var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty; try { L(d[5]); } catch (KeyNotFoundException e) { L(e.Message); }
        """)]
    [InlineData("d3", """
        var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty; L("" + (d.TryGetValue(9, out var v) ? v : "none"));
        """)]
    [InlineData("d4", """
        var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty; L("" + d.GetValueOrDefault(3));
        """)]
    [InlineData("d5", """
        var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty; L(string.Join(",", d.Keys) + string.Join(",", d.Values)); L("" + ReferenceEquals(d, d.Add(5, "a")));
        """)]
    [InlineData("d6", """
        var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty; var b = d.ToBuilder(); b[7] = "q"; L("" + b.ToImmutable().Count + d.Count);
        """)]
    [InlineData("d8", """
        var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty; L(string.Join(" ", d.Select(p => p.Key + p.Value)));
        """)]
    [InlineData("d9", """
        var d = System.Collections.Immutable.ImmutableDictionary<int, string>.Empty; foreach (var (k, v) in d) L(k + v); foreach (var p in d) L(p.Value);
        """)]
    [InlineData("a1", """
        var l = System.Collections.Immutable.ImmutableArray.Create(3, 1, 2); L("" + l.Length);
        """)]
    [InlineData("debug", """
        int n = 0; System.Diagnostics.Debug.WriteLine("" + n++); System.Diagnostics.Debug.Assert(n == 0); L("" + n);
        """)]
    [InlineData("mathf", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P(MathF.Sqrt(2f))); Try(() => P(MathF.Sin(1f))); Try(() => P(MathF.Pow(2f, 0.5f))); Try(() => P(MathF.Round(2.5f))); Try(() => P(MathF.Max(1f, float.NaN))); Try(() => P(MathF.Exp(1f))); Try(() => P(MathF.Log(3f))); Try(() => P(MathF.Atan2(1f, 2f))); Try(() => P(MathF.Tanh(0.3f))); Try(() => P(MathF.Cbrt(9f)));
        """)]
    [InlineData("log2", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P(int.Log2(9))); Try(() => P(uint.Log2(1u << 31))); Try(() => P(int.Log2(0))); Try(() => P(Math.IEEERemainder(5, 3))); Try(() => P(Math.IEEERemainder(-7.5, 2))); Try(() => P(Math.IEEERemainder(1, 0))); Try(() => P(Math.IEEERemainder(3, 2))); Try(() => P(Math.IEEERemainder(5, 2)));
        """)]
    public void Smaller_members_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Smaller_membersTypes, body);

    // SemaphoreSlim, PeriodicTimer, linked and registered cancellation, Task.Run, WaitAsync and Parallel.ForEachAsync.
    private const string Waiting_togetherTypes = """
        public class Zz;
        """;

    [Theory]
    [InlineData("sem", """
        var s = new System.Threading.SemaphoreSlim(1, 1); await s.WaitAsync(); L("" + s.CurrentCount); s.Release(); L("" + s.CurrentCount); L("" + await s.WaitAsync(10)); L("" + await s.WaitAsync(10)); try { s.Release(5); } catch (Exception e) { L(e.Message); } try { new System.Threading.SemaphoreSlim(-1); } catch (Exception e) { L(e.Message); };
        """)]
    [InlineData("sem order", """
        var s = new System.Threading.SemaphoreSlim(2); TaskCompletionSource[] open = [new(), new(), new()], entered = [new(), new(), new()]; async Task W(int i) { await s.WaitAsync(); try { L("in" + i); entered[i].SetResult(); await open[i].Task; L("out" + i); } finally { s.Release(); } } var all = Task.WhenAll(W(0), W(1), W(2)); L("" + s.CurrentCount); open[1].SetResult(); await entered[2].Task; open[0].SetResult(); open[2].SetResult(); await all; L("" + s.CurrentCount);
        """)]
    [InlineData("sem cancel", """
        var s = new System.Threading.SemaphoreSlim(0); using var c = new System.Threading.CancellationTokenSource(5); try { await s.WaitAsync(c.Token); } catch (Exception e) { L(e.GetType().Name + e.Message); } L("" + s.CurrentCount); s.Release(); L("" + s.CurrentCount);
        """)]
    [InlineData("timer", """
        var t = new System.Threading.PeriodicTimer(TimeSpan.FromMilliseconds(3)); L("" + await t.WaitForNextTickAsync()); L("" + await t.WaitForNextTickAsync()); t.Dispose(); L("" + await t.WaitForNextTickAsync());
        """)]
    [InlineData("reg too", """
        var c = new System.Threading.CancellationTokenSource(); c.Token.Register(() => L("a")); var r = c.Token.Register(() => L("b")); using (c.Token.Register(() => L("c"))) L("in"); r.Dispose(); c.Token.Register(() => L("d")); c.Cancel(); c.Token.Register(() => L("now")); L("" + r.Unregister()); var e2 = new System.Threading.CancellationTokenSource(); e2.Token.Register(() => throw new Exception("x")); e2.Token.Register(() => throw new Exception("y")); try { e2.Cancel(); } catch (AggregateException e) { L(e.Message + e.InnerExceptions.Count + e.InnerException!.Message); };
        """)]
    [InlineData("linked too", """
        var a = new System.Threading.CancellationTokenSource(); var b = new System.Threading.CancellationTokenSource(); using var c = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(a.Token, b.Token); c.Token.Register(() => L("hit")); b.Cancel(); L("" + c.IsCancellationRequested + a.IsCancellationRequested); var d = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(a.Token); d.Dispose(); a.Cancel(); L("" + d.IsCancellationRequested); var z = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(a.Token, b.Token, default); L("" + z.IsCancellationRequested);
        """)]
    [InlineData("run", """
        L("a"); var ran = ""; var t = Task.Run(() => { ran = "in"; return 5; }); L("b"); L("" + await t + ran); await Task.Run(async () => { await Task.Delay(1); L("x"); }); L("" + await Task.Run(async () => { await Task.Yield(); return "s"; })); try { await Task.Run(() => { throw new InvalidOperationException("no"); }); } catch (Exception e) { L(e.Message); } var c = new System.Threading.CancellationToken(true); try { await Task.Run(() => L("never"), c); } catch (Exception e) { L(e.GetType().Name + e.Message); };
        """)]
    [InlineData("wait", """
        try { await Task.Delay(300).WaitAsync(TimeSpan.FromMilliseconds(5)); } catch (TimeoutException e) { L(e.Message); } await Task.Delay(1).WaitAsync(TimeSpan.FromSeconds(5)); async Task<int> F() { await Task.Delay(1); return 4; } L("" + await F().WaitAsync(TimeSpan.FromSeconds(5))); using var c = new System.Threading.CancellationTokenSource(5); try { await Task.Delay(300).WaitAsync(c.Token); } catch (Exception e) { L(e.GetType().Name + e.Message); };
        """)]
    [InlineData("par", """
        var n = 0; await Parallel.ForEachAsync(new[] { 1, 2, 3 }, async (x, c) => { await Task.Yield(); System.Threading.Interlocked.Add(ref n, x); }); L("" + n);
        """)]
    public void Waiting_together_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Waiting_togetherTypes, body);

    // BigInteger, Int128, UInt128 and Half; the last ones with random values.
    private const string Big_numbersTypes = """
        public class Zz;
        """;

    [Theory]
    [InlineData("big", """
        var a = System.Numerics.BigInteger.Parse("123456789012345678901234567890"); var b = a * a + 1; L("" + b); L($"{a % 97} {a / -7} {-a} {a > b} {a == a} {a.Sign} {a.IsEven}"); b += 5; b++; L(b.ToString()); System.Numerics.BigInteger z = 5; z -= 7L; L(z.ToString() + (z < 0) + (int)z); L(string.Join(",", new[] { b, a, z }.OrderBy(x => x)));
        """)]
    [InlineData("bigf", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P(System.Numerics.BigInteger.Pow(2, 100))); Try(() => P(System.Numerics.BigInteger.ModPow(3, 1000, 1000007))); Try(() => P(System.Numerics.BigInteger.GreatestCommonDivisor(48, 36))); Try(() => P((double)System.Numerics.BigInteger.Pow(3, 80))); Try(() => P((long)System.Numerics.BigInteger.Pow(2, 63))); Try(() => P((int)new System.Numerics.BigInteger(1e10))); Try(() => P((System.Numerics.BigInteger)2.9m)); Try(() => P(System.Numerics.BigInteger.Log10(System.Numerics.BigInteger.Pow(10, 30)))); Try(() => P(System.Numerics.BigInteger.Parse("x"))); Try(() => P(System.Numerics.BigInteger.One / 0)); Try(() => P((byte)new System.Numerics.BigInteger(-1))); Try(() => P((ulong)System.Numerics.BigInteger.Pow(2, 64))); Try(() => P((decimal)System.Numerics.BigInteger.Pow(2, 97))); Try(() => P(System.Numerics.BigInteger.Max(3, 4))); Try(() => P(new System.Numerics.BigInteger(double.NaN)));
        """)]
    [InlineData("bigt", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P(System.Numerics.BigInteger.Pow(-3, 41).ToString("N0"))); Try(() => P(System.Numerics.BigInteger.Pow(3, 41).ToString("X"))); Try(() => P(new System.Numerics.BigInteger(-255).ToString("X"))); Try(() => P(new System.Numerics.BigInteger(255).ToString("x"))); Try(() => P(new System.Numerics.BigInteger(128).ToString("X4"))); Try(() => P(new System.Numerics.BigInteger(7).ToString("D5"))); Try(() => P(new System.Numerics.BigInteger(-7).ToString("F2"))); Try(() => P(string.Join(" ", new System.Numerics.BigInteger(-300).ToByteArray()))); Try(() => P(new System.Numerics.BigInteger(new byte[] { 1, 2, 200 }))); Try(() => P((new System.Numerics.BigInteger(-9) >> 1))); Try(() => P((System.Numerics.BigInteger.One << 70))); Try(() => P((new System.Numerics.BigInteger(-9) & 255))); Try(() => P($"{new System.Numerics.BigInteger(12345):N0}|{new System.Numerics.BigInteger(5),6}"));
        """)]
    [InlineData("i128", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P(Int128.MaxValue)); Try(() => P(Int128.MinValue)); Try(() => P(UInt128.MaxValue)); Try(() => P(Int128.MaxValue + 1)); Try(() => P(checked(Int128.MaxValue + 1))); Try(() => P((Int128)5 / 0)); Try(() => P((long)(Int128.One << 65))); Try(() => P(checked((long)(Int128.One << 65)))); Try(() => P(Int128.Parse("-170141183460469231731687303715884105728"))); Try(() => P(Int128.Parse("170141183460469231731687303715884105728"))); Try(() => P(UInt128.Parse("-1"))); Try(() => P(Int128.Parse("zz"))); Try(() => P((UInt128)(Int128)(-1))); Try(() => P(checked((UInt128)(Int128)(-1)))); Try(() => P((Int128)1e30)); Try(() => P((Int128)1e60)); Try(() => P((double)Int128.MaxValue)); Try(() => P(((Int128)(-5)).ToString("X"))); Try(() => P(((Int128)1234567).ToString("N0"))); Try(() => P((Int128)7 % -4)); Try(() => P(~(Int128)7)); Try(() => P(-(Int128)7)); Try(() => P((byte)(Int128)300)); Try(() => P((int)(Int128)(-5))); Try(() => P((Int128)(-9) >> 1)); Try(() => P((Int128)(-9) >>> 120)); Try(() => P(new Int128(1, 5))); Try(() => P(Int128.Abs(Int128.MinValue)));
        """)]
    [InlineData("i128b", """
        Int128 a = 5; a *= long.MaxValue; a *= 4; a++; L("" + a); UInt128 u = 3; u -= 4; L("" + u); L("" + (a > 7) + a.CompareTo(3) + (a == 9) + a.Equals(a)); var d = new Dictionary<Int128, int> { [a] = 4 }; L("" + d[a]); ulong big = 5000000000; L("" + (u + big) + (UInt128)big * big); a = -7; L("" + (ulong)a + " " + (uint)a + " " + (char)(Int128)65);
        """)]
    [InlineData("half", """
        void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Try(() => P((Half)1.1)); Try(() => P((Half)65520.0)); Try(() => P((Half)65519.0)); Try(() => P((Half)1e-8)); Try(() => P(Half.Epsilon)); Try(() => P(Half.MaxValue)); Try(() => P((Half)3 / (Half)7)); Try(() => P((float)(Half)0.1f)); Try(() => P((Half)5 + (Half)0.3f)); Try(() => P(Half.NaN)); Try(() => P(-Half.PositiveInfinity)); Try(() => P(((Half)1.1).ToString("F6"))); Try(() => P((int)(Half)5.7)); Try(() => P(Half.Parse("2.7"))); Try(() => P(Half.Sqrt((Half)2))); Try(() => P((Half)5 > (Half)4)); Try(() => P(Half.NaN.Equals(Half.NaN))); Try(() => P((Half)1000 * (Half)100)); Try(() => P(((Half)0.00012).ToString())); Try(() => P((double)(Half)0.1));
        """)]
    [InlineData("halfall", """
        for (var i = -14; i < 16; i++) for (var j = 0; j < 1024; j += 37) { var h = (Half)Math.ScaleB(1 + j / 1024.0, i); L(h.ToString()); };
        """)]
    [InlineData("fzbig", """
        var r = new Random(5); System.Numerics.BigInteger N() { var b = new byte[r.Next(1, 24)]; for (var i = 0; i < b.Length; i++) b[i] = (byte)r.Next(256); return new System.Numerics.BigInteger(b); } for (var k = 0; k < 150; k++) { var a = N(); var b = N(); L($"{a + b} {a - b} {a * b} {(b.IsZero ? 0 : a / b)} {(b.IsZero ? 0 : a % b)} {a & b} {a | b} {a ^ b} {a << 7} {a >> 9} {a < b} {(double)a} {(float)a} {a:N1} {a:X} {a:E4} {a:G5} {a:D30} {a:#,##0.00} {a:P1} {a.GetBitLength()} {System.Numerics.BigInteger.GreatestCommonDivisor(a, b)} {System.Numerics.BigInteger.Log(System.Numerics.BigInteger.Abs(a)):F9} {string.Join(".", a.ToByteArray())}"); };
        """)]
    [InlineData("fzi", """
        var r = new Random(6); Int128 N() => new Int128((ulong)r.NextInt64(), (ulong)r.NextInt64()) >> r.Next(127) << r.Next(0, 3); for (var k = 0; k < 150; k++) { var a = N() * (r.Next(2) * 2 - 1); var b = N() + 1; L($"{a + b} {a - b} {a * b} {(b == 0 ? 0 : a / b)} {(b == 0 ? 0 : a % b)} {a & b} {a | ~b} {a << 7} {a >> 9} {a >>> 5} {a < b} {(double)a} {(float)a} {a:N1} {a:X} {a:E4} {a:D30} {(long)a} {(int)a} {(byte)a} {(ulong)a} {(UInt128)a} {Int128.LeadingZeroCount(a)} {Int128.PopCount(a)}"); try { L("" + checked(a * b)); } catch (OverflowException e) { L(e.Message); } try { L("" + checked((int)a)); } catch (OverflowException e) { L(e.Message); } try { L("" + (decimal)a); } catch (OverflowException e) { L(e.Message); } };
        """)]
    [InlineData("fzu", """
        var r = new Random(7); UInt128 N() => new UInt128((ulong)r.NextInt64() * 2, (ulong)r.NextInt64()) >> r.Next(127); for (var k = 0; k < 150; k++) { var a = N(); var b = N() + 1; L($"{a + b} {a - b} {a * b} {a / b} {a % b} {a & b} {a | ~b} {a << 7} {a >> 9} {a < b} {(double)a} {(float)a} {a:N1} {a:X} {a:E4} {(long)a} {(int)a} {(Int128)a}"); try { L("" + checked(a - b)); } catch (OverflowException e) { L(e.Message); } } foreach (var d in new[] { 1e10, -5.5, 1e38, 2e38, 4e38, double.NaN, -1e39, 0.9 }) { L("" + (Int128)d + (UInt128)d); try { L("" + checked((Int128)d)); } catch (OverflowException e) { L(e.Message); } try { L("" + checked((UInt128)d)); } catch (OverflowException e) { L(e.Message); } };
        """)]
    [InlineData("fzh", """
        var r = new Random(8); Half N() => (Half)(Math.ScaleB(r.NextDouble(), r.Next(-20, 17)) * (r.Next(2) * 2 - 1)); for (var k = 0; k < 300; k++) { var a = N(); var b = N(); L($"{a} {a + b} {a - b} {a * b} {a / b} {a % b} {a < b} {(double)a} {(float)a} {a:N1} {a:E4} {a:G3} {a:0.###} {(int)a} {Half.Sqrt(Half.Abs(a))} {Half.Round(a)} {a.CompareTo(b)} {(Half)(int)a}"); };
        """)]
    [InlineData("fzb2", """
        L(System.Numerics.BigInteger.Parse(" +12 ").ToString() + System.Numerics.BigInteger.TryParse("1x", out var q) + q + System.Numerics.BigInteger.TryParse(null, out _)); System.Numerics.BigInteger n = default; L("" + n + n.IsZero + (n == 0) + n.Equals(System.Numerics.BigInteger.Zero)); var d = new Dictionary<System.Numerics.BigInteger, string> { [5] = "a" }; L(d[System.Numerics.BigInteger.Parse("5")] + d.ContainsKey(6)); L("" + new[] { (System.Numerics.BigInteger)3, 1 }.Max() + (System.Numerics.BigInteger?)null + new HashSet<Int128> { 1, 1, 2 }.Count); checked { try { Int128 m = Int128.MaxValue; m++; } catch (OverflowException e) { L(e.Message); } } L(new System.Numerics.BigInteger(5) is var z && z > 4 ? "y" : "n"); var shown = new System.Numerics.BigInteger(4321); L(string.Format("{0:N0}|{0}", shown));
        """)]
    public void Big_numbers_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Big_numbersTypes, body);

    // The text of a path has its harmless escapes undone, as on Windows; .NET on Linux leaves those of one that starts with a slash.
    [Fact]
    public void A_paths_text_is_as_on_windows()
    {
        var (js, _) = Run(Head + Class("L(new Uri(\"/x?q=J%20D%2DE\", UriKind.Relative) + \"|\" + new Uri(\"/a%2Fb%3Fc%23d%25e%C3%A9\", UriKind.Relative) + \"|\" + new Uri(\"/x?q=J%20D\", UriKind.Relative).OriginalString);"));
        Assert.Contains("/x?q=J D-E|/a%2Fb%3Fc%23d%25e\u00e9|/x?q=J%20D", Call(js, "BlazorAutoGen['C'].Run()").ToString());
    }

    // A path alone is no absolute address, whatever .NET runs the build: on Linux it takes one for a file's (so there's nothing to compare with).
    [Fact]
    public void A_path_alone_isnt_an_absolute_address()
    {
        var (js, _) = Run(Head + Class("L(\"\" + Uri.TryCreate(\"/a/b\", UriKind.Absolute, out var u) + (u == null) + Uri.TryCreate(\"/a/b\", UriKind.Relative, out _) + new Uri(\"/a/b\", UriKind.RelativeOrAbsolute).IsAbsoluteUri);"));
        Assert.Contains("FalseTrueTrueFalse", Call(js, "BlazorAutoGen['C'].Run()").ToString());
    }

    // Uri and UriBuilder.
    private const string AddressesTypes = """
        public class Zz;
        """;

    [Theory]
    [InlineData("uris", """
        var all = new[] { "https://Example.com:8080/a/b%20c/d.html?q=1&x=%41#frag", "http://example.com", "http://example.com/", "https://example.com:443/x", "http://user:pw@host/p", "HTTP://EXAMPLE.COM/A/../B/./C", "https://example.com/a b?c d#e f", "https://example.com/\u00e9?\u00fc=\u00df", "https://example.com//a//b", "https://example.com/a?b=/../c", "https://example.com/%7Euser/%zz", "https://example.com?x=1", "https://example.com#top", "https://127.0.0.1:5001/x", "http://[::1]:80/a", "ftp://files.example.com/x;type=a", "https://example.com/a\\b", "https://example.com/{id}/|/^/`/\"<>", "https://localhost:7001/", "https://a.b.c.example.com/x/y/", "ws://example.com/s", "https://example.com:0/", "https://example.com/a%2Fb%2fc", "https://example.com/..", "https://example.com/a/..", "https://example.com/a/../../b", "  https://example.com/x  ", "https://example.com/'()*!~$&+,;=:@", "https://example.com/[x]?[y]", "https://example.com:65535/a" }; foreach (var s in all) { var u = new Uri(s); L(s); L($" {u.Scheme} {u.Host} {u.Port} {u.IsDefaultPort} {u.AbsolutePath} {u.Query} {u.Fragment} {u.PathAndQuery} {u.Authority} {u.UserInfo} {u.IsLoopback} {u.IsFile} {u.HostNameType}"); L(" " + u.AbsoluteUri); L(" " + u.ToString()); L(" " + string.Join("|", u.Segments)); L(" " + u.OriginalString + " " + u.GetLeftPart(UriPartial.Authority) + " " + u.GetLeftPart(UriPartial.Path) + " " + u.GetLeftPart(UriPartial.Query) + " " + u.GetLeftPart(UriPartial.Scheme)); };
        """)]
    [InlineData("bad", """
        foreach (var s in new[] { "", " ", "x", "a/b?c#d", "http:", "http://", "http://?", "https://example.com:x/", "https://exa mple.com/", "http://:80/", "https://example.com:99999/", "1http://a", "http://a_b.com/", "https://-a.com/", "https://a..b/", "?q=1", "#f", "../x" }) { L(s + " " + Uri.TryCreate(s, UriKind.Absolute, out var u) + " " + Uri.TryCreate(s, UriKind.Relative, out var v) + " " + Uri.TryCreate(s, UriKind.RelativeOrAbsolute, out var w) + " " + (w == null ? "-" : w.IsAbsoluteUri + " " + w)); try { L(new Uri(s).ToString()); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } try { new Uri(null!); } catch (Exception e) { L(e.Message); } try { L(new Uri("a/b", UriKind.Relative).Host); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); };
        """)]
    [InlineData("rel", """
        var b = new Uri("https://example.com/a/b/c?d=1#e"); foreach (var r in new[] { "x", "./x", "../x", "/x", "//other.com/x", "?q", "#f", "", "../../../x", "x/../y", "http://z.com/", "x?y=1#z", ".", "..", "mailto:a@b.c", "a b", "x/." }) { L(r + " -> " + new Uri(b, r)); L(Uri.TryCreate(b, r, out var t) + " " + t!.AbsoluteUri); L(b.MakeRelativeUri(new Uri(b, r)).ToString()); } L("" + b.IsBaseOf(new Uri("https://example.com/a/b/z")) + b.IsBaseOf(new Uri("https://example.com/a/z")) + new Uri("https://example.com/a/").IsBaseOf(new Uri("https://example.com/a/z/q")));
        """)]
    [InlineData("eq", """
        var a = new Uri("https://Example.com/a#x"); var b = new Uri("https://example.com:443/a#y"); L("" + (a == b) + a.Equals(b) + (a != new Uri("https://example.com/A")) + (a == null) + new HashSet<Uri> { a, b }.Count + (new Uri("x", UriKind.Relative) == new Uri("x", UriKind.Relative))); L(string.Join(",", Uri.CheckSchemeName("a+b"), Uri.CheckSchemeName("1a"), Uri.SchemeDelimiter, Uri.UriSchemeHttps, Uri.HexEscape('A'), Uri.IsHexDigit('g')));
        """)]
    [InlineData("other", """
        foreach (var s in new[] { "mailto:me@example.com?subject=Hi%20there", "tel:+123", "data:text/plain,hello", "urn:isbn:123", "javascript:alert(1)", "blob:https://example.com/abc", "custom://host/path?q#f", "about:blank" }) { var u = new Uri(s); L($"{s} {u.Scheme} {u.Host} {u.Port} {u.AbsolutePath} {u.Query} {u.Fragment} {u.AbsoluteUri} {u} {u.Authority}"); };
        """)]
    [InlineData("builder", """
        var b = new UriBuilder("https://example.com/x?y=1") { Port = 8080, Path = "a b", Query = "z=2", Fragment = "f" }; L(b.Uri.ToString() + " " + b.ToString()); var c = new UriBuilder { Scheme = "http", Host = "h" }; L(c.ToString());
        """)]
    [InlineData("enc", """
        foreach (var s in new[] { "https://h/%00%01%1f%7f%80%0a?%0d", "https://h/a\r\n", "https://h/a\t ", "\t https://h/a", "a/b:c", "x y:z", ":a", "https://h/%5c%5C", "https://h/x%20y?a%20b#c%20d" }) { try { var u = new Uri(s); L(string.Join(",", u.ToString().Select(c => (int)c)) + u.AbsoluteUri); } catch (Exception e) { L(e.Message); } } L(new Uri("x%20y%41?Ã©", UriKind.Relative).ToString()); L(Uri.EscapeDataString("a b!'()*Ã©/") + Uri.UnescapeDataString("a%20b"));
        """)]
    public void Addresses_run_as_in_dotnet(string name, string body) => SameElsewhere(name, AddressesTypes, body);

    // Whether a task has finished, its Status, Result and Exception; an await of one that has goes on at once; ValueTask, ContinueWith, cancelled tasks.
    private const string Tasks_that_have_finishedTypes = """
        public class Zz;
        """;

    [Theory]
    [InlineData("sync", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } async Task<int> F(int x) { L("f" + x); if (x > 2) await Task.Delay(5); return x * 2; } async Task G() { L("g1"); L("" + await F(1)); L("g2"); L("" + await F(3)); L("g3"); } var g = G(); L("after"); await g; var t = F(2); L("mid"); L("" + await t + t.IsCompleted + t.Result + t.Status + t.IsCompletedSuccessfully); var u = F(5); L("" + u.IsCompleted + u.Status + u.IsFaulted); await u; L("" + u.IsCompleted + u.Result);
        """)]
    [InlineData("fail", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } async Task<int> F(int x) { if (x > 2) await Task.Delay(5); throw new InvalidOperationException("no" + x); } foreach (var x in new[] { 1, 3 }) { var t = F(x); L("made" + t.IsFaulted); try { await t; } catch (InvalidOperationException e) { L(e.Message); } L("" + t.Status + t.IsFaulted + t.IsCanceled + t.IsCompleted + t.IsCompletedSuccessfully); L(t.Exception!.Message + t.Exception.InnerException!.Message + t.Exception.InnerExceptions.Count); try { L("" + t.Result); } catch (AggregateException e) { L(e.Message); } try { t.Wait(); } catch (AggregateException e) { L(e.Message); } try { L("" + t.GetAwaiter().GetResult()); } catch (Exception e) { L(e.GetType().Name + e.Message); } };
        """)]
    [InlineData("cancel", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } async Task F(CancellationToken c) { await Task.Delay(1); c.ThrowIfCancellationRequested(); } var s = new CancellationTokenSource(); s.Cancel(); var t = F(s.Token); try { await t; } catch (OperationCanceledException e) { L(e.Message); } L("" + t.Status + t.IsCanceled + t.IsFaulted + (t.Exception == null)); try { t.Wait(); } catch (AggregateException e) { L(e.Message + e.InnerException!.GetType().Name); } var d = Task.Delay(1000, s.Token); L("" + d.Status); try { await d; } catch (TaskCanceledException e) { L(e.Message); };
        """)]
    [InlineData("tcs", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } var c = new TaskCompletionSource<int>(); L("" + c.Task.Status + c.Task.IsCompleted); c.SetResult(4); L("" + c.Task.Status + c.Task.Result); var e = new TaskCompletionSource<int>(); e.SetException(new OperationCanceledException("x")); L("" + e.Task.Status + e.Task.Exception!.Message); async Task W() { L("w1"); await c.Task; L("w2"); } var w = W(); L("w3" + w.IsCompleted); await w;
        """)]
    [InlineData("all", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } async Task<int> F(int x) { await Task.Delay(x); if (x > 5) throw new Exception("e" + x); return x; } var ts = new[] { F(1), F(2), F(3) }; var a = Task.WhenAll(ts); L("" + a.IsCompleted); var r = await a; L(string.Join(",", r) + a.Status + string.Join(",", ts.Select(t => t.Result))); var bad = Task.WhenAll(F(20), F(1), F(9)); try { await bad; } catch (Exception e) { L(e.Message); } L("" + bad.Status + bad.Exception!.InnerExceptions.Count + bad.Exception.Message); var done = Task.WhenAll(Task.FromResult(1), Task.FromResult(2)); L("" + done.IsCompleted + done.Result.Length); var none = Task.WhenAll(); L("" + none.IsCompleted); var any = await Task.WhenAny(Task.Delay(500), Task.CompletedTask); L("" + any.IsCompleted);
        """)]
    [InlineData("lam", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } Func<int, Task<string>> f = async x => { L("in" + x); if (x == 0) return "z"; await Task.Delay(1); return "d" + x; }; Func<Task<int>> g = async () => 5; Func<Task> h = async () => L("h"); async Task A() { L(await f(0)); L("" + await g()); await h(); L("end"); } var a = A(); L("out" + a.IsCompleted); L(await f(1)); await a;
        """)]
    [InlineData("order", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } async Task<int> Lp(int n) { var s = 0; for (var i = 0; i < n; i++) s += await Step(i); return s; } async Task<int> Step(int i) => i % 100 == 0 ? await Later(i) : i; async Task<int> Later(int i) { await Task.Yield(); return i; } L("" + await Lp(1000)); try { L("t"); await Thr(); } catch (Exception e) { L("c" + e.Message); } finally { L("f"); } async Task Thr() { try { throw new Exception("q"); } finally { L("fin"); } };
        """)]
    [InlineData("fin", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } async Task<int> F() { try { return 1; } finally { L("a"); await Task.Delay(3); L("b"); } } var t = F(); L("" + t.IsCompleted); L("" + await t + t.IsCompleted); async Task<int> G() { try { return 1; } finally { throw new Exception("over"); } } var g = G(); L("" + g.IsFaulted); try { await g; } catch (Exception e) { L(e.Message); };
        """)]
    [InlineData("vt", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } async ValueTask<int> F(int x) { if (x > 1) await Task.Delay(1); return x; } var a = F(1); L("" + a.IsCompleted + a.Result); L("" + await F(2) + await F(1)); ValueTask d = default; await d; L("" + d.IsCompleted + await new ValueTask<int>(4)); L("" + await ValueTask.FromResult(3) + await F(0).AsTask());
        """)]
    [InlineData("cache", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } var cache = new Dictionary<int, Task<string>>(); Task<string> Get(int k) { if (!cache.TryGetValue(k, out var t)) cache[k] = t = Load(k); return t; } async Task<string> Load(int k) { L("load" + k); await Task.Delay(2); return "v" + k; } var x = Get(1); var y = Get(1); L("" + ReferenceEquals(x, y) + (x == y)); L(await x + await y + await Get(2)); L("" + cache.Values.All(t => t.IsCompleted));
        """)]
    [InlineData("wait", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } var t = Task.Delay(3); while (!t.IsCompleted) await Task.Delay(1); L("" + t.Status); Task? n = null; try { L("" + n!.IsCompleted); } catch (NullReferenceException) { L("nre"); } try { await n!; } catch (NullReferenceException) { L("nre2"); } L("" + (n?.IsCompleted ?? true) + (n?.IsCompleted == true));
        """)]
    [InlineData("cont", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } var t = Task.FromResult(3).ContinueWith(x => { L("c" + x.Result); return x.Result + 1; }); L("" + await t); async Task Bad() { await Task.Delay(1); throw new Exception("b"); } await Bad().ContinueWith(x => L("" + x.IsFaulted + x.Exception!.InnerException!.Message)); var ow = Bad().ContinueWith(x => L("never"), TaskContinuationOptions.OnlyOnRanToCompletion); try { await ow; } catch (OperationCanceledException e) { L(e.Message + ow.Status); } await Task.CompletedTask.ContinueWith(_ => L("k"), TaskContinuationOptions.OnlyOnRanToCompletion); await Task.CompletedTask.ContinueWith(async _ => { await Task.Delay(1); L("un"); }).Unwrap(); L("z");
        """)]
    [InlineData("canc", """
        void PP() { } void P<TV>(TV v) => L($"{v}"); void Try(Action a) { try { a(); L("ran"); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } var c = new TaskCompletionSource(); c.SetCanceled(); L("" + c.Task.Status); try { await c.Task; } catch (TaskCanceledException e) { L(e.Message); } L("" + new TaskCompletionSource().TrySetCanceled()); var f = Task.FromCanceled(new CancellationToken(true)); L("" + f.IsCanceled); var g = Task.FromException<int>(new Exception("w")); L("" + g.IsFaulted + g.Exception!.InnerException!.Message);
        """)]
    public void Tasks_that_have_finished_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Tasks_that_have_finishedTypes, body);

    // [JsonDerivedType] and [JsonPolymorphic]; a value held as its base; what PostJson is given as an object.
    private const string Json_of_derived_typesTypes = """
        using System.Text.Json.Serialization;
        [JsonDerivedType(typeof(Circ), "circle")] [JsonDerivedType(typeof(Sq), "sq")] public abstract class Shp { public string Name { get; set; } = ""; }
        public class Circ : Shp { public double R { get; set; } } public class Sq : Shp { public int Side { get; set; } public Shp? In { get; set; } } public class Tri : Shp { public int H { get; set; } }
        [JsonPolymorphic(TypeDiscriminatorPropertyName = "kind", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FallBackToBaseType, IgnoreUnrecognizedTypeDiscriminators = true)] [JsonDerivedType(typeof(An), 0)] [JsonDerivedType(typeof(Dg), 1)] [JsonDerivedType(typeof(Ct))] public class An { public string N { get; set; } = "n"; }
        public class Dg : An { public bool Barks { get; set; } } public class Ct : An { public int Lives { get; set; } = 9; } public class Pup : Dg { public int Age { get; set; } }
        [JsonPolymorphic(UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FallBackToNearestAncestor)] [JsonDerivedType(typeof(E1), "e1")] public record Ev(int Id); public record E1(int Id, string A) : Ev(Id); public record E2(int Id, string A, int B) : E1(Id, A); public record E3(int Id, int Z) : Ev(Id);
        public class Hold { public Shp? One { get; set; } public List<Shp> Many { get; set; } = new(); public Dictionary<string, An> By { get; set; } = new(); }
        public class Ba { public int X { get; set; } } public class De : Ba { public int Y { get; set; } } public class HoldBa { public Ba B { get; set; } = new De { X = 1, Y = 2 }; public List<Ba> L { get; set; } = new() { new De { Y = 3 } }; }
        [JsonDerivedType(typeof(Pay), "pay")] public interface ICmd { int Id { get; } } public class Pay : ICmd { public int Id { get; set; } public decimal Amt { get; set; } }
        """;

    [Theory]
    [InlineData("write", """
        L(await Http.PostJson<string>("sent", new Hold { One = new Circ { Name = "c", R = 1.5 }, Many = { new Sq { Side = 2, In = new Circ { R = 1 } } }, By = { ["d"] = new Dg { Barks = true }, ["a"] = new An() } }));
        """)]
    [InlineData("roots", """
        Shp s = new Sq { Side = 3 }; L(await Http.PostJson<string>("sent", s)); L(await Http.PostJson<string>("sent", new Sq { Side = 3 })); L(await Http.PostJson<string>("sent", new List<Shp> { new Circ() }));
        """)]
    [InlineData("fallbacks", """
        An p = new Pup { Age = 1 }; L(await Http.PostJson<string>("sent", p)); An c = new Ct(); L(await Http.PostJson<string>("sent", c)); Ev e = new E2(1, "a", 2); L(await Http.PostJson<string>("sent", e)); e = new E3(4, 5); L(await Http.PostJson<string>("sent", e)); e = new E1(4, "q"); L(await Http.PostJson<string>("sent", e));
        """)]
    [InlineData("not known", """
        Shp t = new Tri(); try { L(await Http.PostJson<string>("sent", t)); } catch (NotSupportedException x) { L("" + x.Message.Split(" Path:")[0].StartsWith("Runtime type 'Tri' is not supported by polymorphic type 'Shp'.")); }
        """)]
    [InlineData("read", """
        //json h = {"one":{"$type":"circle","r":2.5,"name":"z"},"many":[{"$type":"sq","side":4,"in":{"$type":"circle","r":1}},null],"by":{"a":{"kind":1,"barks":true,"n":"rex"},"b":{"n":"only"},"c":{"kind":77,"n":"what"}}}
        var h = await Http.GetJson<Hold>("h"); L(h.One!.GetType().Name + ((Circ)h.One).R + h.One.Name + h.Many.Count + (h.Many[0] is Sq { Side: 4, In: Circ { R: 1 } }) + (h.Many[1] == null)); foreach (var (k, a) in h.By) L(k + (a is Dg { Barks: true }) + a.N + (a is Dg));
        """)]
    [InlineData("read bad", """
        //json a = {"name":"x"}
        //json b = {"$type":"nope"}
        //json c = {"name":"x","$type":"circle"}
        //json d = {"$type":true}
        //json e = [{"$type":"circle"},{"$type":3}]
        //json f = 5
        //json g = null
        foreach (var k in new[] { "a", "b", "c", "d", "f", "g" }) try { L("" + (await Http.GetJson<Shp>(k) == null)); } catch (Exception x) { L(x.GetType().Name + x.Message.Split(" | ")[0].TrimEnd('.')); } try { await Http.GetJson<List<Shp>>("e"); } catch (Exception x) { L(x.Message.Split(" | ")[0].TrimEnd('.')); }
        """)]
    [InlineData("base props", """
        L(await Http.PostJson<string>("sent", new HoldBa())); Ba b = new De { X = 5, Y = 6 }; L(await Http.PostJson<string>("sent", b)); L(System.Text.Json.JsonSerializer.Serialize(b)); L(System.Text.Json.JsonSerializer.Serialize(new De()));
        """)]
    [InlineData("interface", """
        //json p = {"$type":"pay","id":4,"amt":1.50}
        ICmd c = new Pay { Id = 1, Amt = 2.50m }; L(await Http.PostJson<string>("sent", c)); var r = await Http.GetJson<ICmd>("p"); L("" + r.Id + ((Pay)r).Amt);
        """)]
    [InlineData("text", """
        Shp s = new Sq { Side = 3 }; var t = System.Text.Json.JsonSerializer.Serialize(s); L(t); var u = System.Text.Json.JsonSerializer.Deserialize<Shp>(t)!; L(u.GetType().Name + ((Sq)u).Side);
        """)]
    [InlineData("read bad names", """
        //json a = {"n":"x","kind":1}
        //json b = {"kind":"1"}
        //json c = {"kind":null}
        //json d = {"kind":{}}
        //json e = {"kind":1.5}
        //json f = {"kind":2}
        //json g = {"$type":1,"id":3}
        //json h = {"id":1,"$type":"e1"}
        foreach (var k in new[] { "a", "b", "c", "d", "e", "f" }) try { L((await Http.GetJson<An>(k)).GetType().Name); } catch (Exception x) { L(x.GetType().Name + x.Message.Split(" | ")[0].TrimEnd('.')); } foreach (var k in new[] { "g", "h" }) try { L((await Http.GetJson<Ev>(k)).GetType().Name); } catch (Exception x) { L(x.GetType().Name + x.Message.Split(" | ")[0].TrimEnd('.')); }
        """)]
    [InlineData("as objects", """
        An p = new Pup(); L(await Http.PostJson<string>("sent", p)); L(await Http.PostJson<string>("sent", new Ct())); L(await Http.PostJson<string>("sent", new E2(1, "a", 2))); L(await Http.PostJson<string>("sent", new Pay())); L(await Http.PostJson<string>("sent", new { A = new Sq(), B = (Shp)new Sq() })); L(System.Text.Json.JsonSerializer.Serialize(new Sq())); L(await Http.PostJson<string>("sent", new Sq[] { new() }));
        """)]
    public void Json_of_derived_types_run_as_in_dotnet(string name, string body) => SameJson(name, Json_of_derived_typesTypes, body);

    // byte[], sets, sorted and immutable collections, Uri and Version in JSON.
    private const string Json_of_collectionsTypes = """
        using System.Collections.Immutable;
        public class Bag { public byte[]? B { get; set; } public HashSet<string>? S { get; set; } public ISet<int>? I { get; set; } public SortedSet<int>? O { get; set; } public Queue<int>? Q { get; set; } public Stack<int>? K { get; set; } public LinkedList<int>? N { get; set; } }
        public class Im { public ImmutableList<int> L { get; set; } = ImmutableList<int>.Empty; public ImmutableArray<string> A { get; set; } = ImmutableArray<string>.Empty; public ImmutableHashSet<int>? H { get; set; } public ImmutableDictionary<string, int>? D { get; set; } public ImmutableSortedDictionary<string, Pt>? P { get; set; } public ImmutableQueue<int>? Q { get; set; } public ImmutableStack<int>? S { get; set; } }
        public record Pt(int X, string? Y); public class Sd { public SortedDictionary<string, int> D { get; set; } = new(); public SortedList<int, string> L { get; set; } = new(); public System.Collections.ObjectModel.ObservableCollection<Pt> O { get; set; } = new(); }
        public class Lk { public Uri? Link { get; set; } public List<Uri> More { get; set; } = new(); public Version? V { get; set; } }
        """;

    [Theory]
    [InlineData("bytes", """
        //json b = {"b":"AQID/w=="}
        //json c = {"b":"!!"}
        //json d = {"b":[1]}
        //json e = {"b":null}
        var b = await Http.GetJson<Bag>("b"); L(string.Join(",", b.B!) + b.B!.Length); L(await Http.PostJson<string>("sent", new Bag { B = new byte[] { 0, 255, 7 } })); foreach (var k in new[] { "c", "d", "e" }) try { L("" + (await Http.GetJson<Bag>(k)).B?.Length); } catch (Exception x) { L(x.Message.Split(" | ")[0].TrimEnd('.')); }
        """)]
    [InlineData("sets", """
        //json b = {"s":["b","a","b"],"i":[3,1,3],"o":[3,1,3],"q":[1,2],"k":[1,2],"n":[5,6]}
        var b = await Http.GetJson<Bag>("b"); L(string.Join(",", b.S!) + b.S!.Contains("a") + b.I!.Count + string.Join(",", b.O!) + b.O!.Max + b.Q!.Dequeue() + b.K!.Pop() + b.N!.First!.Value); L(await Http.PostJson<string>("sent", b)); L(await Http.PostJson<string>("sent", new HashSet<int> { 4, 4, 5 }));
        """)]
    [InlineData("sets bad", """
        //json b = {"s":"x"}
        //json c = {"i":[1,"q"]}
        foreach (var k in new[] { "b", "c" }) try { await Http.GetJson<Bag>(k); } catch (Exception x) { L(x.Message.Split(" | ")[0].TrimEnd('.')); }
        """)]
    [InlineData("immutable", """
        //json i = {"l":[1,2],"a":["p"],"h":[4,4],"d":{"x":1},"p":{"b":{"x":1},"a":{"x":2,"y":"z"}},"q":[1,2],"s":[1,2]}
        var i = await Http.GetJson<Im>("i"); L("" + i.L.Count + i.A[0] + i.H!.Count + i.D!["x"] + string.Join(",", i.P!.Keys) + i.P["a"].Y + i.Q!.Peek() + i.S!.Peek()); L(await Http.PostJson<string>("sent", i));
        """)]
    [InlineData("sorted", """
        //json s = {"d":{"b":1,"a":2},"l":{"2":"y","1":"x"},"o":[{"x":1},{"x":2}]}
        var s = await Http.GetJson<Sd>("s"); L(string.Join(",", s.D.Keys) + string.Join(",", s.L.Values) + s.O.Count + s.O[1].X); L(await Http.PostJson<string>("sent", s));
        """)]
    [InlineData("uri", """
        //json u = {"link":"https://Ex.com/a?b=1","more":["/rel","https://z.com"],"v":"1.2.3"}
        var u = await Http.GetJson<Lk>("u"); L(u.Link!.Host + u.Link.Query + u.More.Count + u.More[0].IsAbsoluteUri + u.V!.Minor); L(await Http.PostJson<string>("sent", u)); L(await Http.PostJson<string>("sent", new Lk { Link = new Uri("https://a.b/c d") }));
        """)]
    [InlineData("uri kept", """
        //json u = {"link":"https://Ex.com/a?b=1","more":[],"v":null}
        var u = await Http.GetJson<Lk>("u"); L(await Http.PostJson<string>("sent", u));
        """)]
    [InlineData("text", """
        var t = System.Text.Json.JsonSerializer.Serialize(new Bag { B = new byte[] { 1 }, S = new() { "q" } }); L(t); var b = System.Text.Json.JsonSerializer.Deserialize<Bag>(t)!; L("" + b.S!.Count + b.B![0]); L(string.Join(",", System.Text.Json.JsonSerializer.Deserialize<byte[]>("\"AQI=\"")!));
        """)]
    public void Json_of_collections_run_as_in_dotnet(string name, string body) => SameJson(name, Json_of_collectionsTypes, body);

    // Span<T>, ReadOnlySpan<T>, Memory<T>: AsSpan, slices, stackalloc, parsing, text.
    private const string SpansTypes = """
        public static class Sm { public static int Sum(ReadOnlySpan<int> xs) { var n = 0; foreach (var x in xs) n += x; return n; } public static void Dbl(Span<int> xs) { for (var i = 0; i < xs.Length; i++) xs[i] *= 2; } public static int Many(params int[] xs) => Sum(xs); public static bool Pal(ReadOnlySpan<char> s) { while (s.Length > 1) { if (s[0] != s[^1]) return false; s = s[1..^1]; } return true; } public static ReadOnlySpan<char> First(ReadOnlySpan<char> s) { var i = s.IndexOf(' '); return i < 0 ? s : s[..i]; } }
        """;

    [Theory]
    [InlineData("own", """
        var a = new[] { 1, 2, 3, 4 }; L("" + Sm.Sum(a) + Sm.Sum(a.AsSpan(1)) + Sm.Sum(a.AsSpan(1, 2)) + Sm.Sum([5, 6]) + Sm.Many(1, 2, 3) + Sm.Many()); Sm.Dbl(a.AsSpan(1, 2)); L(string.Join(",", a)); Sm.Dbl(a); L(string.Join(",", a)); L("" + Sm.Pal("racecar") + Sm.Pal("ab") + Sm.First("hello world").ToString() + Sm.First("one").Length);
        """)]
    [InlineData("local", """
        Span<int> s = stackalloc int[4]; s[0] = 5; s[3]++; s[^1] += 2; L("" + s.Length + s[0] + s[3] + s.IsEmpty + s.ToArray().Length); var t = s.Slice(1, 2); t.Fill(9); L(string.Join(",", s.ToArray())); s.Clear(); L("" + s[1]); Span<string> u = new[] { "a", "b" }; u[1] = "c"; foreach (var x in u) L(x); ReadOnlySpan<int> r = s; L("" + r.Length); Span<int> z = default; L("" + z.IsEmpty + z.Length + Span<int>.Empty.Length); Span<byte> b = stackalloc byte[] { 1, 2 }; L("" + b[1]); var c = new Span<int>(new[] { 1, 2, 3 }, 1, 2); L("" + c[0]); s = [7, 8]; L("" + s[1]);
        """)]
    [InlineData("errors", """
        var a = new[] { 1, 2, 3 }; void T(Action f) { try { f(); } catch (Exception e) { L(e.GetType().Name + e.Message); } } T(() => { var s = a.AsSpan(); L("" + s[3]); }); T(() => a.AsSpan(4)); T(() => a.AsSpan(1, 3)); T(() => a.AsSpan().Slice(2, 2)); T(() => "abc".AsSpan(4)); T(() => { var s = a.AsSpan()[1..5]; }); T(() => a.AsSpan().CopyTo(new int[2])); int[]? n = null; L("" + n.AsSpan().Length); T(() => { ReadOnlySpan<char> q = "ab"; L("" + q[-1]); });
        """)]
    [InlineData("chars", """
        var s = "key = value; other".AsSpan(); var i = s.IndexOf('='); var k = s[..i].Trim(); var v = s[(i + 1)..]; v = v[..v.IndexOf(';')].Trim(); L(k.ToString() + ":" + v.ToString()); L($"{k}|{v}"); L("" + k.SequenceEqual("key") + k.Equals("KEY", StringComparison.OrdinalIgnoreCase) + s.StartsWith("key") + s.EndsWith("x") + s.Contains('=') + s.LastIndexOf('e') + s.IndexOf("other") + s.IndexOfAny(';', '=')); L(new string(s[..3]) + string.Concat(k, "-", v)); L(k.ToString().ToUpper()); foreach (var c in k) L("" + c); L("" + char.IsLetter(s[0]) + (s[0] == 'k'));
        """)]
    [InlineData("parse", """
        var s = "10,20,-3".AsSpan(); var n = 0; while (true) { var i = s.IndexOf(','); n += int.Parse(i < 0 ? s : s[..i]); if (i < 0) break; s = s[(i + 1)..]; } L("" + n); L("" + int.TryParse("12x".AsSpan(0, 2), out var q) + q + int.TryParse("x".AsSpan(), out q) + q + double.Parse("1.5".AsSpan(), CultureInfo.InvariantCulture) + long.Parse("99".AsSpan())); var d = "2025-01-02".AsSpan(); L("" + (int.Parse(d[..4]) + int.Parse(d[5..7]))); L("" + bool.Parse("true".AsSpan()));
        """)]
    [InlineData("ops", """
        var a = new[] { 3, 1, 2, 5 }; a.AsSpan(1).Sort(); L(string.Join(",", a)); a.AsSpan().Reverse(); L(string.Join(",", a)); a.AsSpan(0, 2).CopyTo(a.AsSpan(1)); L(string.Join(",", a)); L("" + a.AsSpan().IndexOf(2) + a.AsSpan().Contains(9) + a.AsSpan(1).SequenceEqual(new[] { 5, 3, 2 }) + a.AsSpan().TryCopyTo(new int[1])); a.AsSpan().Sort((x, y) => y - x); L(string.Join(",", a));
        """)]
    [InlineData("memory", """
        ReadOnlyMemory<char> m = "hello".AsMemory(1, 3); L(m.ToString() + m.Length + m.Span[0]); Memory<int> w = new[] { 1, 2, 3 }; w.Span[0] = 4; var x = w.Slice(0, 2); L("" + x.Span[0] + x.Length + x.ToArray().Length + w.IsEmpty); async Task<int> Sum(ReadOnlyMemory<int> y) { await Task.Delay(1); return Sm.Sum(y.Span); } L("" + await Sum(w));
        """)]
    [InlineData("structs", """
        var ps = new (int A, string B)[] { (1, "x"), (2, "y") }; var s = ps.AsSpan(); s[0].A = 7; L("" + ps[0].A + s[1].B); var list = new List<int> { 1, 2 }; L("" + Sm.Sum(list.ToArray())); Span<int> g = stackalloc int[3]; for (var i = 0; i < g.Length; i++) g[i] = i * i; var tot = 0; foreach (ref readonly var y in g) tot += y; L("" + tot); Span<char> cs = stackalloc char[3]; cs.Fill('x'); cs[1] = 'y'; L(new string(cs) + cs.ToString());
        """)]
    [InlineData("builder", """
        var sb = new StringBuilder(); sb.Append("abcdef".AsSpan(1, 2)).Append("xyz".AsSpan()); L(sb.ToString()); L(string.Create(3, 5, (sp, st) => { for (var i = 0; i < sp.Length; i++) sp[i] = (char)('a' + i + st); }));
        """)]
    public void Spans_run_as_in_dotnet(string name, string body) => SameElsewhere(name, SpansTypes, body);

    // A tokenizer, a sort in place, structs, patterns, ref locals.
    private const string Spans_in_useTypes = """
        public struct Vc { public int X; public string N; } public static class Tk { public static int Next(ref ReadOnlySpan<char> s) { s = s.TrimStart(); var i = 0; while (i < s.Length && char.IsDigit(s[i])) i++; var n = int.Parse(s[..i]); s = s[i..]; return n; } public static Span<int> Tail(int[] a) => a.AsSpan()[^2..]; public static void Swap<T>(Span<T> s, int i, int j) => (s[i], s[j]) = (s[j], s[i]); public static void Qs(Span<int> s) { if (s.Length < 2) return; var p = s[^1]; var k = 0; for (var i = 0; i < s.Length - 1; i++) if (s[i] < p) Swap(s, i, k++); Swap(s, k, s.Length - 1); Qs(s[..k]); Qs(s[(k + 1)..]); } }
        public class Bf { private readonly Memory<byte> _m = new byte[4]; private int _n; public void Put(ReadOnlySpan<byte> b) { b.CopyTo(_m.Span[_n..]); _n += b.Length; } public ReadOnlyMemory<byte> Done => _m[.._n]; }
        """;

    [Theory]
    [InlineData("tokens", """
        ReadOnlySpan<char> s = " 12 34  5"; var t = 0; while (!s.IsWhiteSpace()) t += Tk.Next(ref s); L("" + t);
        """)]
    [InlineData("sort", """
        var a = new[] { 5, 3, 9, 1, 7, 3 }; Tk.Qs(a); L(string.Join(",", a)); var u = Tk.Tail(a); u[0] = 100; L("" + a[4] + u.Length); u[1..].Fill(8); L(string.Join(",", a)); var v = u; v[0]++; L("" + a[4]); (v[0], v[1]) = (v[1], v[0]); L(string.Join(",", a));
        """)]
    [InlineData("any", """
        var a = new[] { 1, 2, 3, 2, 1 }; ReadOnlySpan<int> r = a; Span<int> w = a; L("" + r.IndexOfAny(3, 2) + w.LastIndexOfAny(3, 2) + r.IndexOfAnyExcept(1) + w.LastIndexOfAnyExcept(1) + r.ContainsAny(9, 8) + r.Count(2) + w.Count(7) + r.CommonPrefixLength([1, 2, 9]) + r.IndexOfAny([7, 3]) + r.LastIndexOf(1) + r.IndexOf([3, 2])); w.Replace(2, 0); L(string.Join(",", a)); w[1..3].Reverse(); L(string.Join(",", a)); ReadOnlySpan<string> q = new[] { "a", "b" }; L("" + q.IndexOf("b") + q.Contains("z")); L("" + "a,b;c".AsSpan().IndexOfAny(";,") + "aXbX".AsSpan().Count('X') + "aXbX".AsSpan().Count("bX"));
        """)]
    [InlineData("trim", """
        L("[" + "xxaxx".AsSpan().Trim('x').ToString() + "|" + " b ".AsSpan().TrimEnd().ToString() + "|" + "abca".AsSpan().Trim("ac").ToString() + "|" + "  c ".AsSpan().TrimStart().ToString() + "|" + "  ".AsSpan().Trim().Length + "|" + "  m ".AsMemory().Trim().ToString() + "]"); var b = new[] { 0, 1, 0 }; L("" + b.AsSpan().Trim(0).Length + b.AsSpan().TrimStart(0)[0]);
        """)]
    [InlineData("structs", """
        var a = new Vc[3]; var s = a.AsSpan(1); s[0].X = 5; var c = s[0]; c.X = 9; L("" + a[1].X + c.X); s[1] = c; c.X = 1; L("" + a[2].X); var t = s.ToArray(); t[0].X = 77; L("" + a[1].X); s.CopyTo(a); L("" + a[0].X + a[1].X); a[0].X = 3; L("" + a[1].X + a[2].X); s.Fill(c); s[0].X = 6; L("" + a[1].X + a[2].X); foreach (var z in s) L("" + z.X + (z.N == null)); foreach (ref readonly var z in s) L("" + z.X); s.Clear(); L("" + a[1].X + (a[1].N == null));
        """)]
    [InlineData("patterns", """
        ReadOnlySpan<char> s = "GET /x"; L(s switch { "GET /x" => "yes", _ => "no" }); L("" + (s is ['G', .., 'x']) + (s is [var f, .. var r] ? f + r.ToString() : "") + (s is "z")); Span<int> n = [1, 2, 3]; L("" + (n is [1, .. var m] ? m.Length : -1) + (n is [_, _]) + (n is [])); if (n is [.. var q, _]) q[0] = 8; L("" + n[0]);
        """)]
    [InlineData("memory class", """
        var b = new Bf(); b.Put([1, 2]); b.Put(new byte[] { 3 }); var d = b.Done; L("" + d.Length + d.Span[2] + string.Join(",", d.ToArray())); var ms = new List<ReadOnlyMemory<char>> { "ab".AsMemory(), "xcdx".AsMemory(1, 2) }; L(string.Concat(ms.Select(m => m.ToString()))); L($"{ms[1]}|{ms[1].Span[0]}"); Memory<int> e = default; L("" + e.Length + e.IsEmpty); Memory<int> g = new int[3]; g.Span[1] = 4; g.Slice(1).Span[1] = 5; L(string.Join(",", g.ToArray()));
        """)]
    [InlineData("ranges", """
        var a = new[] { 1, 2, 3, 4 }; var r = 1..3; var i = ^1; Span<int> s = a; L("" + s[r].Length + s[i] + s[^2]); s[i] = 0; s[^2] += 5; L(string.Join(",", a)); L("" + s[..].Length + s[4..].Length + s[1..^1][0]); L("" + s[1..][1..][1..][0]);
        """)]
    [InlineData("texts", """
        var cs = new[] { 'a', 'b', 'c' }; ReadOnlySpan<char> s = cs; L(s.ToString() + $"{s[1..]}" + new string(s[..1]) + s.SequenceEqual("abc") + "abc".AsSpan().SequenceEqual(cs) + s.StartsWith("ab") + s.IndexOf("c") + s.Equals("ABC", StringComparison.OrdinalIgnoreCase) + s.CompareTo("abd", StringComparison.Ordinal)); L(string.Concat(s, "x") + int.Parse("7".ToCharArray()) + $"{s,5}|"); var sb = new StringBuilder("z"); sb.Insert(0, "yy".AsSpan()); sb.Append(s[1..]); L(sb.ToString()); "xy".AsSpan().CopyTo(cs); L(new string(cs)); "12".CopyTo(cs.AsSpan(1)); L(new string(cs)); L(Guid.Parse("00000000-0000-0000-0000-000000000001".AsSpan()).ToString()[^1..]); L("" + DateTime.ParseExact("2024-01-02".AsSpan(), "yyyy-MM-dd".AsSpan(), CultureInfo.InvariantCulture).Day);
        """)]
    [InlineData("linq like", """
        var a = new[] { 3, 1, 2 }; Span<int> s = a; s.Sort(); L(string.Join(",", a)); s.Sort((x, y) => y.CompareTo(x)); L(string.Join(",", a)); a.AsSpan(1).Sort(); L(string.Join(",", a)); L(string.Join(",", (int[])[.. s, 5, .. s[..1]])); var l = new List<int>(); l.AddRange(s); l.AddRange(s[1..]); L("" + l.Count); foreach (var (x, k) in new[] { (1, 2) }.AsSpan()) L("" + x + k); L("" + string.Join("-", "a b".AsSpan().ToArray())); int[] z = [.. s]; z[0] = 50; L("" + a[0]); Array.Reverse(a); L("" + s[0]);
        """)]
    [InlineData("ref each", """
        var a = new[] { 1 }; foreach (ref var x in a.AsSpan()) x++; L("" + a[0]);
        """)]
    [InlineData("ref locals", """
        var a = new[] { 1, 2, 3 }; ref var x = ref a[1]; x += 5; x++; L("" + a[1] + x); ref int y = ref x; y = 0; L("" + a[1]); x = ref a[0]; x = 40; L(string.Join(",", a)); var n = 3; ref var m = ref n; m *= 2; L("" + n); static void Inc(ref int q) => q++; Inc(ref m); Inc(ref x); L("" + n + a[0]); var vs = new Vc[2]; ref var v = ref vs[1]; v.X = 6; v.N = "k"; L("" + vs[1].X + vs[1].N); var cp = v; cp.X = 7; L("" + vs[1].X); v = cp; L("" + vs[1].X + n); ref readonly var ro = ref a[2]; a[2] = 11; L("" + ro); try { ref var bad = ref a[3]; } catch (Exception e) { L(e.GetType().Name); }
        foreach (ref var z in vs.AsSpan()) { if (z.X == 0) { z.X = 100; continue; } z = new Vc { X = z.X + 1 }; } L("" + vs[0].X + vs[1].X + (vs[1].N == null));
        """)]
    public void Spans_in_use_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Spans_in_useTypes, body);

    // MemoryStream, StreamReader, StreamWriter, StringWriter, and streams and writers of the app's own.
    private const string StreamsTypes = """
        public class Up : TextWriter { public string T = ""; public override Encoding Encoding => Encoding.UTF8; public override void Write(char c) => T += char.ToUpperInvariant(c); }
        public class Counts : Stream { public long N; public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true; public override long Length => N; public override long Position { get => N; set => throw new NotSupportedException(); } public override int Read(byte[] b, int o, int c) => throw new NotSupportedException(); public override void Write(byte[] b, int o, int c) => N += c; public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) { } public override void Flush() { } }
        """;

    [Theory]
    [InlineData("memory", """
        var m = new MemoryStream(); m.Write(new byte[] { 1, 2, 3 }, 0, 3); m.WriteByte(9); L("" + m.Length + m.Position + string.Join(",", m.ToArray())); m.Position = 1; var b = new byte[2]; L("" + m.Read(b, 0, 2) + b[0] + b[1] + m.ReadByte() + m.ReadByte()); m.Seek(-2, SeekOrigin.End); m.Write([7, 8, 9]); L(string.Join(",", m.ToArray())); m.SetLength(2); L("" + m.Length + m.Position); m.Position = 4; m.WriteByte(1); L(string.Join(",", m.ToArray())); var c = new MemoryStream(); m.Position = 0; m.CopyTo(c); await c.WriteAsync(new byte[] { 5 }); L("" + c.Length); c.WriteTo(m); L("" + m.Length); await using (var d = new MemoryStream([1, 2])) { L("" + await d.ReadAsync(b) + d.CanWrite); }
        """)]
    [InlineData("errors", """
        void T(Action f) { try { f(); L("ok"); } catch (Exception e) { L(e.GetType().Name + e.Message); } } var m = new MemoryStream(new byte[] { 1, 2, 3 }); var b = new byte[2];
        T(() => m.Read(b, -1, 1)); T(() => m.Read(b, 0, -1)); T(() => m.Read(b, 1, 5)); T(() => m.Read(null!, 0, 0)); T(() => new MemoryStream(new byte[1]).Write(new byte[2], 0, 2)); T(() => new MemoryStream(new byte[1], false).WriteByte(1)); T(() => m.Position = -1); T(() => m.Seek(-9, SeekOrigin.Begin)); T(() => m.SetLength(9)); T(() => m.SetLength(-1)); T(() => new MemoryStream(-1)); T(() => new MemoryStream((byte[])null!)); T(() => new MemoryStream(new byte[2], 1, 4)); T(() => new MemoryStream(new byte[2], -1, 4)); T(() => new MemoryStream(new byte[1]).ReadExactly(b)); T(() => m.CopyTo(null!)); m.Dispose(); T(() => m.ReadByte()); T(() => { var x = m.Length; }); T(() => m.WriteByte(1)); T(() => L("" + m.ToArray().Length)); T(() => m.CopyTo(new MemoryStream())); T(() => new MemoryStream().CopyTo(m)); T(() => new MemoryStream().CopyTo(new MemoryStream(new byte[1], false)));
        T(() => { var r = new StreamReader(new MemoryStream()); r.Dispose(); r.ReadToEnd(); }); T(() => { var r = new StreamWriter(new MemoryStream()); r.Dispose(); r.Write("x"); }); T(() => { var r = new StringWriter(); r.Dispose(); L("[" + r + "]"); r.Write("x"); }); T(() => new StreamReader(m)); T(() => new StreamWriter(new MemoryStream(new byte[1], false))); T(() => new StreamReader((Stream)null!));
        """)]
    [InlineData("text", """
        var m = new MemoryStream(); using (var w = new StreamWriter(m, leaveOpen: true)) { w.Write("héllo "); w.WriteLine(5); w.Write('x'); w.Write(1.5); w.WriteLine(); w.Write("€😀"); await w.WriteLineAsync("z"); await w.FlushAsync(); w.Write(true); } m.Position = 0; using var r = new StreamReader(m); L("" + r.ReadLine() + "|" + r.Peek() + (char)r.Read() + "|" + await r.ReadLineAsync() + "|" + r.EndOfStream + await r.ReadToEndAsync() + r.EndOfStream + (r.ReadLine() == null)); L("" + new StreamReader(new MemoryStream([0xef, 0xbb, 0xbf, 65])).ReadToEnd().Length); var k = new MemoryStream(); using (var w = new StreamWriter(k, Encoding.UTF8)) w.Write("a"); L(string.Join(",", k.ToArray()));
        """)]
    [InlineData("writers", """
        var w = new StringWriter(); w.Write("a"); w.WriteLine(3m); w.Write('c'); w.Write(new[] { 'd', 'e' }); w.WriteLine(); w.Write("x".AsSpan()); L(w.ToString()); TextWriter t = w; t.WriteLine("end"); L("" + w.GetStringBuilder().ToString().ReplaceLineEndings("\n").Length); TextReader r = new StringReader("a\r\nb\nc"); for (string? l; (l = r.ReadLine()) != null;) L(l); var cs = new char[2]; r = new StringReader("xyz"); L("" + r.Read(cs, 0, 2) + new string(cs) + r.ReadToEnd());
        """)]
    [InlineData("csv", """
        var csv = Encoding.UTF8.GetBytes("n,v\nA,1\nB,2\n"); using Stream s = new MemoryStream(csv); using var r = new StreamReader(s); r.ReadLine(); var sum = 0; while (!r.EndOfStream) sum += int.Parse(r.ReadLine()!.Split(',')[1]); L("" + sum); L("" + (s is MemoryStream) + s.CanSeek);
        """)]
    [InlineData("subclass", """
        var w = new Up(); w.WriteLine("abc"); w.Write(5.5); L(w.T);
        """)]
    [InlineData("mystream", """
        var c = new Counts(); new MemoryStream(new byte[70]).CopyTo(c); using (var w = new StreamWriter(c)) w.Write("héy"); L("" + c.N);
        """)]
    [InlineData("limits", """
        void T(Action f) { try { f(); L("ok"); } catch (Exception e) { L(e.GetType().Name + e.Message); } } var m = new MemoryStream(); T(() => m.Position = 3000000000); T(() => m.Seek(3000000000, SeekOrigin.Begin)); T(() => m.Seek(1, (SeekOrigin)9)); T(() => m.SetLength(3000000000)); T(() => m.Capacity = -1); m.Write([1, 2, 3]); T(() => m.Capacity = 2); m.Capacity = 3; L("" + m.Capacity); m.WriteByte(1); L("" + m.Capacity); T(() => new MemoryStream([1]).Capacity = 5); T(() => new StreamReader(m, bufferSize: 0)); var r = new StringReader("a"); r.Dispose(); T(() => r.Read()); T(() => r.ReadLine()); T(() => new StringReader(null!)); T(() => new StringReader("abc").Read(new char[2], 1, 4)); T(() => new StringReader("abc").Read(null!, 1, 4)); T(() => new StringReader("abc").Read(new char[2], -1, 4)); L("" + Stream.Null.Read(new byte[1]) + Stream.Null.CanWrite);
        """)]
    [InlineData("cancel", """
        var c = new CancellationToken(true); var m = new MemoryStream([1]); try { await m.ReadAsync(new byte[1], c); } catch (Exception e) { L(e.GetType().Name + e.Message); } try { await new StreamReader(m).ReadToEndAsync(c); } catch (Exception e) { L(e.GetType().Name + e.Message); }
        """)]
    public void Streams_run_as_in_dotnet(string name, string body) => SameElsewhere(name, StreamsTypes, body);

    // What's held as object: type tests, unboxing, switches, Equals and text, by the type the value had.
    private const string ObjectsTypes = """
        public class Nd { public object? Tag { get; set; } public object Id = 0; public string Show() => $"{Tag}/{Id}"; }
        public enum Co { Red, Green = 5 } public record Rc(int A, string B); public class Pt { public int X { get; set; } public override bool Equals(object? o) => o is Pt p && p.X == X; public override int GetHashCode() => X; public override string ToString() => "pt" + X; } public struct Vc { public int X; public string N; } public class Pl { public int Z = 1; } public interface IShp { string Nm(); } public record Sq(double S) : IShp { public string Nm() => "sq"; } public record Ci(double R) : IShp { public string Nm() => "ci"; }
        public class Bag { private readonly Dictionary<string, object?> _d = new(); public T Get<T>(string k, T other) => _d.TryGetValue(k, out var v) && v is T t ? t : other; public void Set(string k, object? v) => _d[k] = v; public object? this[string k] => _d.TryGetValue(k, out var v) ? v : null; public T Must<T>(string k) => (T)_d[k]!; }
        public static class Ut { public static string All(params object?[] xs) => string.Join("|", xs.Select(Txt)); public static string Txt(object? o) => o switch { null => "null", int i => "int " + i, long l => "long " + l, double d => "double " + d, string s => "str " + s, bool b => b ? "yes" : "no", char c => "char " + c, Co c => "Co " + c, DateTime t => "at " + t.Year, decimal m => "dec " + m, Rc r => "rc " + r.A, Pt p => p.ToString(), Vc v => "vc " + v.X, float f => "float " + f, byte b => "byte " + b, IShp s => s.Nm(), _ => "other" }; }
        """;

    [Theory]
    [InlineData("switch", """
        L(Ut.All(1, 2L, 2.0, "x", true, 'c', Co.Green, new DateTime(2026, 1, 1), 1.50m, new Rc(3, "q"), new Pt { X = 4 }, new Vc { X = 9 }, null, 0.1f, (byte)7, (short)3, new Sq(2), new Ci(1)));
        """)]
    [InlineData("bag", """
        var b = new Bag(); b.Set("a", 5); b.Set("b", "text"); b.Set("c", Co.Green); b.Set("d", 2.5); b.Set("n", null); L("" + b.Get("a", 0) + b.Get("a", "none") + b.Get("b", "") + b.Get("c", Co.Red) + b.Get("d", 0.0) + b.Get("d", 0) + b.Get("n", 3) + b.Get("zz", 'z')); L("" + b.Must<int>("a") + b.Must<string>("b") + b["a"] + b["c"] + b["n"]); foreach (var k in new[] { "a", "b" }) try { L("" + b.Must<double>(k)); } catch (Exception e) { L(e.GetType().Name + e.Message); } try { b.Must<string>("a"); } catch (Exception e) { L(e.Message); } try { b.Must<int>("n"); } catch (Exception e) { L(e.Message); } try { b.Must<Rc>("b"); } catch (InvalidCastException) { L("ice"); }
        """)]
    [InlineData("stmt", """
        foreach (var ob in new object?[] { 5, 15, "five", 'x', null, 2.5, Co.Red, 5L }) switch (ob) { case int n when n > 10: L("big " + n); break; case 5: L("five!"); break; case "five": L("text five"); break; case int: L("int"); break; case null: L("nil"); break; case double and > 2: L("dbl"); break; case Co c: L("co" + (int)c); break; case long and not 6: L("long"); break; default: L("?" + ob); break; }
        """)]
    [InlineData("patterns", """
        object ob = 7; L("" + (ob is int) + (ob is long) + (ob is int i && i > 5) + (ob is > 5) + (ob is > 5 and < 7) + (ob is 7) + (ob is 7L) + (ob is int or string) + (ob is not string) + (ob is not null) + (ob is { }) + (ob is int { } j ? j : 0)); object s = "abc"; L("" + (s is string { Length: 3 } t ? t : "") + (s is "abc") + (s is 'a') + (s is string and not "x")); object d = 1.5m; L("" + (d is 1.50m) + (d is > 1m) + (d is decimal m ? m * 2 : 0)); object n = double.NaN; L("" + (n is double.NaN) + (n is > 0.0)); object z = Co.Green; L("" + (z is Co.Green) + (z is Co.Red) + (z is int) + (int)(Co)z + (int)z);
        """)]
    [InlineData("equals", """
        object a = 5, b = 5, c = 5L, d = "x", e = "x"; L("" + a.Equals(b) + a.Equals(c) + d.Equals(e) + Equals(a, b) + Equals(a, null) + Equals(null, null) + Equals(d, "x") + a.Equals(5) + a.Equals(5.0)); object r = new Rc(1, "a"), q = new Rc(1, "a"); L("" + r.Equals(q) + Equals(r, new Rc(2, "a"))); object p = new Pt { X = 1 }, p2 = new Pt { X = 1 }; L("" + p.Equals(p2) + Equals(p, a)); object x = new Pl(), y = new Pl(); L("" + x.Equals(y) + x.Equals(x)); object m = 1.0m, m2 = 1.00m; L("" + m.Equals(m2)); object t = (1, "a"), t2 = (1, "a"); L("" + t.Equals(t2)); object nn = double.NaN; L("" + nn.Equals(double.NaN) + Equals(DateTime.MinValue, (object)DateTime.MinValue)); object zz = 0.0, nz = -0.0; L("" + zz.Equals(nz));
        """)]
    [InlineData("text", """
        foreach (object x in new object[] { 1, 2.5, 'c', "s", Co.Green, (Co)9, 0.1f, 5.50m, true, new DateTime(2026, 1, 2, 3, 4, 5), new TimeSpan(1, 2, 3), new Rc(1, "z"), new Pt { X = 3 }, (1, "b"), new Sq(1.5), Guid.Empty, new DateOnly(2026, 1, 2), new Uri("http://x.y/a"), new { A = 1 } }) L(x + "|" + x.ToString() + "|" + $"{x}|{x,8}" + string.Concat("<", x, ">") + string.Format("{0}", x)); var sb = new StringBuilder(); object u = 5; sb.Append(u).Append((object)"k"); L(sb.ToString()); L(string.Join(",", new List<object> { 1, "a", null! })); L(string.Join(",", 1, "a", 2.5, Co.Red)); object?[] arr = { 1, null }; L(string.Join(";", arr)); L(string.Concat(arr));
        """)]
    [InlineData("types", """
        foreach (var x in new object[] { 1, "s", 2.5, Co.Red, new Rc(1, ""), new Pl(), new Vc(), new Dictionary<string, int>().Count, new Sq(1) }) L(x.GetType().Name); object ob = new Pl(); L("" + (ob is Pl) + (ob is Rc) + (ob as Pl)!.Z + (ob as string ?? "null")); object i = 3; L("" + (i as int?) + (i as long?) + ((int?)i).Value);
        """)]
    [InlineData("linq", """
        var xs = new List<object> { 1, "a", 2.5, 'c', 3, "b", null! }; L("" + xs.OfType<int>().Sum() + string.Concat(xs.OfType<string>()) + xs.Count(x => x is null) + xs.Where(x => x is not string).Count()); L("" + new List<object> { 1, 2 }.Cast<int>().Sum()); try { L("" + xs.Cast<int>().Sum()); } catch (Exception e) { L(e.Message); } L(string.Join(",", new[] { 1, 2 }.Cast<object>())); L(string.Join(",", xs.GroupBy(x => x?.GetType().Name ?? "null").Select(g => g.Key + g.Count())));
        """)]
    [InlineData("struct", """
        var v = new Vc { X = 1, N = "n" }; object ob = v; v.X = 2; var w = (Vc)ob; w.X = 3; L("" + v.X + w.X + ((Vc)ob).X + (ob is Vc { X: 1 } z ? z.N : "-")); object t = (1, "b"); var (a, b) = ((int, string))t; L("" + a + b);
        """)]
    [InlineData("events", """
        EventHandler<int>? h = null; h += (s, e) => L((s is string t ? t : "?") + e); h?.Invoke("me", 3); h?.Invoke(5, 4); Action<object?> f = x => L("" + (x is int n ? n + 1 : -1)); f(4); f("a"); Func<object> g = () => 5; L("" + ((int)g() + 1)); object? c = null; c ??= 6; L("" + c); object q = true ? 1 : "a"; L("" + (q is int)); object k = DateTime.UnixEpoch.Year > 5 ? 1 : 2.5; L("" + (k is double) + k);
        """)]
    [InlineData("state", """
        var done = new TaskCompletionSource<string>(); await Task.Delay(1); L("x");
        """)]
    [InlineData("foreach", """
        foreach (object x in new[] { 1, 2 }) L("" + (x is int)); foreach (int x in new object[] { 1, 2 }) L("" + (x + 1)); var d = new Dictionary<string, object> { ["n"] = 1, ["s"] = "q", ["l"] = 5L }; foreach (var (k, v) in d) L(k + v + (v is int or long)); foreach (var kv in d) L(kv.Key + kv.Value + kv);
        """)]
    [InlineData("err", """
        void T(Func<object?> f) { try { L("" + f()); } catch (Exception e) { L(e.GetType().Name + ": " + e.Message); } } object a = 5, s = "t", c = Co.Red, p = new Pl(); T(() => (long)a); T(() => (string)a); T(() => (int)s); T(() => (Co)a); T(() => (int)c); T(() => (Pl)s); T(() => (Rc)p); T(() => (double)a); object? n = null; T(() => (int)n!); T(() => (int?)n); T(() => n!.ToString()); T(() => (string?)n); T(() => (Vc)a); T(() => n!.Equals(1)); T(() => (long?)a);
        """)]
    [InlineData("valuetype", """
        ValueType v = 5; L("" + (v is int) + v); Enum e = Co.Green; L("" + e + (e is Co) + (Co)e); IComparable c = 5; L("" + (c is int) + (int)c); IFormattable f = 5.5; L("" + f);
        """)]
    [InlineData("lambda", """
        object Make(int i) => i switch { 0 => 1, 1 => "a", 2 => 2.5f, _ => Co.Red }; for (var i = 0; i < 4; i++) L(Make(i).GetType().Name + Make(i)); var q = from ob in new object[] { 1, "b" } let n = ob is int ? 1 : 0 select n; L("" + q.Sum()); object[] os = [1, "z", .. new object[] { 'q' }]; L("" + os.Length + os[2] + (os[2] is char)); (object, object) tt = (1, "e"); L("" + (tt.Item1 is int) + tt); KeyValuePair<string, object> kv = new("k", 3); L("" + kv + (kv.Value is 3));
        """)]
    [InlineData("tostring", """
        var n = new Nd { Tag = 5, Id = "x" }; L(n.Show()); n.Tag = null; n.Id = 'c'; L(n.Show() + (n.Tag == null) + (n.Id != null)); n.Tag = n; L("" + (n.Tag is Nd)); var list = new List<object> { 1 }; list.Add(2.5); list.Insert(0, "s"); list[1] = 'k'; L(string.Join(",", list)); var d = new Dictionary<string, object?> { ["x"] = 1 }; d["y"] = null; d.TryGetValue("x", out var v); L("" + v + d.Count + d["y"]); object[] a2 = new object[2]; a2[0] = 1; L("" + a2[0] + (a2[1] is null)); var st = new Stack<object>(); st.Push(4); L("" + (st.Pop() is 4)); L(n.Tag?.ToString() is null ? "" : "has");
        """)]
    public void Objects_run_as_in_dotnet(string name, string body) => SameElsewhere(name, ObjectsTypes, body);

    // Values held as object, sent as JSON.
    private const string Json_of_objectsTypes = """
        public enum Co { Red, Green = 5 } public class Ev { public string Name { get; set; } = ""; public Dictionary<string, object?> Props { get; set; } = new(); public object? Extra { get; set; } }
        """;

    [Theory]
    [InlineData("dict", """
        L(await Http.PostJson<string>("sent", new Dictionary<string, object?> { ["a"] = 1, ["b"] = "x\"y", ["c"] = 2.5, ["d"] = 1.50m, ["e"] = true, ["f"] = Co.Green, ["g"] = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), ["h"] = null, ["i"] = 5L, ["j"] = 'c', ["k"] = 0.1f, ["l"] = Guid.Empty, ["m"] = new TimeSpan(1, 2, 3), ["n"] = new DateOnly(2026, 1, 2), ["o"] = (byte)3, ["p"] = ulong.MaxValue, ["q"] = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)), ["r"] = new TimeOnly(1, 2, 3) }));
        """)]
    [InlineData("prop", """
        L(await Http.PostJson<string>("sent", new Ev { Name = "n", Extra = 5, Props = { ["x"] = 1.5 } })); L(await Http.PostJson<string>("sent", new Ev { Extra = "t" })); L(await Http.PostJson<string>("sent", new object[] { 1, "a", 2m })); L(await Http.PostJson<string>("sent", new List<object> { 1, 2.0 }));
        """)]
    [InlineData("nan", """
        try { L(await Http.PostJson<string>("sent", new Ev { Extra = double.NaN })); } catch (Exception e) { L(e.GetType().Name); }
        """)]
    public void Json_of_objects_run_as_in_dotnet(string name, string body) => SameJson(name, Json_of_objectsTypes, body);

    // Enums that JSON has as their names, read and written.
    private const string Json_enum_namesTypes = """
        [JsonConverter(typeof(JsonStringEnumConverter))] public enum Se { Zero, Red, Blue = 5 } [Flags, JsonConverter(typeof(JsonStringEnumConverter<Fl>))] public enum Fl { None, A = 1, B = 2, C = 4 } public enum Pn { X, Y } [JsonConverter(typeof(JsonStringEnumConverter))] public enum Sb : byte { P, Q } public class Dt { public Se S { get; set; } public Se? N { get; set; } public Fl F { get; set; } [JsonConverter(typeof(JsonStringEnumConverter))] public Pn P { get; set; } public Pn I { get; set; } public List<Se> L { get; set; } = new(); public Dictionary<string, Sb> D { get; set; } = new(); } public record Rc(Se S, [property: JsonConverter(typeof(JsonStringEnumConverter))] Pn? P = null);
        """;

    [Theory]
    [InlineData("read", """
        //json a = {"s":"Red","n":"blue","f":"A, C","p":"Y","i":1,"l":["Zero","Blue",1],"d":{"Red":"Q"}}
        //json b = {"s":5,"n":null,"f":"3","p":1}
        //json c = {"s":"BLUE","p":"y"}
        //json r = {"s":"Red","p":"Y"}
        //json u = "Blue"
        var x = await Http.GetJson<Dt>("a"); L("" + x.S + x.N + x.F + x.P + x.I + string.Join(",", x.L) + x.D["Red"]); x = await Http.GetJson<Dt>("b"); L("" + x.S + x.N + x.F + x.P); x = await Http.GetJson<Dt>("c"); L("" + x.S + x.P); L("" + await Http.GetJson<Rc>("r") + await Http.GetJson<Se>("u"));
        """)]
    [InlineData("write", """
        L(await Http.PostJson<string>("sent", new Dt { S = Se.Blue, F = Fl.A | Fl.B, P = Pn.Y, I = Pn.Y, L = { Se.Red, (Se)9 }, D = { ["k"] = Sb.Q } })); L(await Http.PostJson<string>("sent", new Dt { S = (Se)7, N = Se.Red, F = (Fl)16, P = (Pn)(-3) })); L(await Http.PostJson<string>("sent", new Rc(Se.Red))); L(await Http.PostJson<string>("sent", Se.Blue)); L(await Http.PostJson<string>("sent", new[] { Fl.None, Fl.A | Fl.C }));
        """)]
    [InlineData("errors", """
        //json a = {"s":"Green"}
        //json b = {"s":""}
        //json c = {"s":" Red "}
        //json d = {"s":"1"}
        //json e = {"s":null}
        //json f = {"s":true}
        //json g = {"s":"Red,Blue"}
        //json h = {"l":["No"]}
        //json i = {"s":1.5}
        //json j = {"p":"Z"}
        //json k = {"s":"-1"}
        //json l = {"s":"99999999999"}
        //json m = {"f":"A,,B"}
        //json n = {"d":{"No":"P"}}
        //json o = {"s":"Re\u0064"}
        //json p = {"s":99999999999}
        //json q = {"f":"A,1"}
        //json r = {"s":"+1"}
        foreach (var k in "a b c d e f g h i j k l m n o p q r".Split(' ')) try { var x = await Http.GetJson<Dt>(k); L(k + x.S + x.F + x.P); } catch (Exception e) { L(k + e.Message.Split(" |")[0].TrimEnd('.')); }
        """)]
    public void Json_enum_names_run_as_in_dotnet(string name, string body) => SameJson(name, Json_enum_namesTypes, body);

    // The app's own JsonConverter<T>s, on types and properties.
    private const string Json_convertersTypes = """
        public class DayConv : JsonConverter<DateOnly> { public override DateOnly Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => DateOnly.ParseExact(r.GetString()!, "dd/MM/yyyy", CultureInfo.InvariantCulture); public override void Write(Utf8JsonWriter w, DateOnly v, JsonSerializerOptions o) => w.WriteStringValue(v.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)); } public class TrimConv : JsonConverter<string> { public override string? Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.GetString()?.Trim(); public override void Write(Utf8JsonWriter w, string v, JsonSerializerOptions o) => w.WriteStringValue(v.Trim()); } public class NullConv : JsonConverter<string> { public override bool HandleNull => true; public override string Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType == JsonTokenType.Null ? "(none)" : r.GetString()!; public override void Write(Utf8JsonWriter w, string v, JsonSerializerOptions o) => w.WriteStringValue(v ?? "(null)"); } public class YnConv : JsonConverter<bool> { public override bool Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType switch { JsonTokenType.True => true, JsonTokenType.False => false, JsonTokenType.String => r.GetString() == "Y", JsonTokenType.Number => r.GetInt32() != 0, _ => throw new JsonException() }; public override void Write(Utf8JsonWriter w, bool v, JsonSerializerOptions o) => w.WriteStringValue(v ? "Y" : "N"); } public class UnixConv : JsonConverter<DateTimeOffset> { public override DateTimeOffset Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => DateTimeOffset.FromUnixTimeSeconds(r.GetInt64()); public override void Write(Utf8JsonWriter w, DateTimeOffset v, JsonSerializerOptions o) => w.WriteNumberValue(v.ToUnixTimeSeconds()); }
        [JsonConverter(typeof(MoneyConv))] public readonly record struct Money(decimal Amount, string Currency); public class MoneyConv : JsonConverter<Money> { public override Money Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { if (r.TokenType != JsonTokenType.StartObject) throw new JsonException("money must be an object"); decimal a = 0; var c = ""; while (r.Read()) { if (r.TokenType == JsonTokenType.EndObject) return new Money(a, c); var name = r.GetString(); r.Read(); switch (name) { case "amount": a = r.GetDecimal(); break; case "currency": c = r.GetString()!; break; default: r.Skip(); break; } } throw new JsonException(); } public override void Write(Utf8JsonWriter w, Money v, JsonSerializerOptions o) { w.WriteStartObject(); w.WriteNumber("amount", v.Amount); w.WriteString("currency", v.Currency); w.WriteStartArray("tags"); w.WriteNumberValue(1); w.WriteBooleanValue(true); w.WriteNullValue(); w.WriteStartObject(); w.WriteEndObject(); w.WriteEndArray(); w.WriteEndObject(); } }
        [JsonConverter(typeof(LevelConv))] public enum Level { Low, High } public class LevelConv : JsonConverter<Level> { public override Level Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.GetString() == "h" ? Level.High : Level.Low; public override void Write(Utf8JsonWriter w, Level v, JsonSerializerOptions o) => w.WriteStringValue(v == Level.High ? "h" : "l"); }
        public class BadConv : JsonConverter<int> { public override int Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { r.Read(); return 1; } public override void Write(Utf8JsonWriter w, int v, JsonSerializerOptions o) => w.WriteStartArray(); } public class Bad { [JsonConverter(typeof(BadConv))] public int X { get; set; } public int Y { get; set; } }
        public class Data { [JsonConverter(typeof(DayConv))] public DateOnly Day { get; set; } [JsonConverter(typeof(DayConv))] public DateOnly? Maybe { get; set; } [JsonConverter(typeof(TrimConv))] public string? T { get; set; } [JsonConverter(typeof(NullConv))] public string? N { get; set; } [JsonConverter(typeof(YnConv))] public bool B { get; set; } [JsonConverter(typeof(UnixConv))] public DateTimeOffset U { get; set; } public Money M { get; set; } public Money? M2 { get; set; } public List<Money> L { get; set; } = new(); public Dictionary<string, Level> D { get; set; } = new(); public Level Lv { get; set; } }
        public class NumConv : JsonConverter<double> { public override double Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType == JsonTokenType.String ? double.Parse(r.GetString()!, CultureInfo.InvariantCulture) : r.GetDouble(); public override void Write(Utf8JsonWriter w, double v, JsonSerializerOptions o) => w.WriteNumberValue(v); } public class Nums { [JsonConverter(typeof(NumConv))] public double X { get; set; } }
        """;

    [Theory]
    [InlineData("read", """
        //json a = {"day":"03/02/2024","maybe":null,"t":"  x ","n":null,"b":"Y","u":1700000000,"m":{"amount":1.50,"x":{"a":[1,{"b":2}]},"currency":"EUR"},"l":[{"amount":12345678901234567890.12,"currency":"\u00e9\n"}],"d":{"k":"h","1":"l"},"lv":"h"}
        //json b = {"maybe":"04/05/2024","t":null,"b":1,"m2":{"amount":-0.0},"m2x":1}
        //json c = [{"amount":3,"currency":"A"}]
        var x = await Http.GetJson<Data>("a"); L($"{x.Day:yyyy-MM-dd}|{x.Maybe}|{x.T}|{x.N}|{x.B}|{x.U:O}|{x.M}|{x.M2}|{x.L[0]}|{string.Join(",", x.D.Select(p => p.Key + p.Value))}|{x.Lv}"); x = await Http.GetJson<Data>("b"); L($"{x.Maybe:yyyy-MM-dd}|{x.T}|{x.N}|{x.B}|{x.M2}"); L("" + (await Http.GetJson<Money[]>("c"))[0]);
        """)]
    [InlineData("write", """
        L(await Http.PostJson<string>("sent", new Data { Day = new DateOnly(2024, 2, 3), T = " a\"b ", B = true, U = DateTimeOffset.FromUnixTimeSeconds(5), M = new Money(1.50m, "€"), M2 = new Money(2, "x"), L = { new Money(0.10m, "y") }, D = { ["2"] = Level.High, ["a"] = Level.Low } })); L(await Http.PostJson<string>("sent", new Data())); L(await Http.PostJson<string>("sent", new Money(1.0m, "z")));
        """)]
    [InlineData("text", """
        L(JsonSerializer.Serialize(new Data { T = "<é>+", M = new Money(1.50m, "+") })); L(JsonSerializer.Serialize(new Nums { X = 1e21 })); L(JsonSerializer.Serialize(new Nums { X = -0.0 }) + JsonSerializer.Serialize(new Nums { X = 1e-7 }) + JsonSerializer.Serialize(new Nums { X = 0.1 })); L(JsonSerializer.Serialize(new Money(5, "q"), new JsonSerializerOptions { WriteIndented = true })); L("" + JsonSerializer.Deserialize<Money>("{\"amount\":7.0,\"currency\":\"r\"}") + JsonSerializer.Deserialize<Nums>("{\"X\":\"2.5\"}")!.X + JsonSerializer.Deserialize<Nums>("{\"X\":1E3}")!.X);
        """)]
    [InlineData("errors", """
        //json a = {"b":[]}
        //json b = {"m":5}
        //json c = {"m":{"amount":"x"}}
        //json d = {"u":1.0}
        //json e = {"u":"5"}
        //json f = {"day":"2024"}
        //json g = {"day":5}
        //json h = {"l":[{"amount":1},{"amount":true}]}
        //json i = {"day":null}
        //json j = {"d":{"q":3}}
        //json k = {"lv":null}
        //json l = {"b":99999999999}
        foreach (var k in "a b c d e f g h i j k l".Split(' ')) try { var x = await Http.GetJson<Data>(k); L(k + x.B + x.M + x.Lv); } catch (Exception e) { L(k + e.GetType().Name + e.Message.Split(" |")[0].TrimEnd('.') + "/" + e.InnerException?.Message); }
        """)]
    [InlineData("badread", """
        //json a = {"x":5,"y":6}
        //json b = {"x":[1],"y":6}
        foreach (var k in "a b".Split(' ')) try { var x = await Http.GetJson<Bad>(k); L(k + x.X); } catch (Exception e) { L(k + e.GetType().Name + e.Message.Split(" |")[0].TrimEnd('.')); } try { L(await Http.PostJson<string>("sent", new Bad())); } catch (Exception e) { L(e.GetType().Name + e.Message.Split(" Path")[0]); }
        """)]
    public void Json_converters_run_as_in_dotnet(string name, string body) => SameJson(name, Json_convertersTypes, body);

    // Values added to text (+=), and string.Format of an array written there.
    private const string Text_added_toTypes = """
        public enum Co { R, G }
        """;

    [Theory]
    [InlineData("addassign", """
        var r = ""; r += false; r += true; r += 5; r += 1.5m; r += Co.G; r += 'c'; r += (int?)null; r += int.TryParse("z", out _); r += new DateTime(2024, 1, 2).Year; L(r); object ox = "a"; ox += "b"; L("" + ox); string? n = null; n += 5L; L(n); L("x" + (r += 2));
        """)]
    [InlineData("fmt", """
        L(string.Format("{0}|{1:0.0}", new object[] { 5, 2.0 })); L(string.Format("{0}{1}{2}{3}", new object[] { 'a', 1.5m, true, "z" })); var sb = new StringBuilder(); sb.AppendFormat("{0}-{1}", new object[] { Co.G, 2 }); sb.AppendFormat("{0}", false); L(sb.ToString()); int i = 0; L(string.Format("{0}{1}", new object?[] { ++i, null }));
        """)]
    public void Text_added_to_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Text_added_toTypes, body);

    // What an audit found: values seen as another type, ??, catch when, a timer, a semaphore.
    private const string Values_of_other_typesTypes = """
        public record Rc(int A, string B); public record R2(int A) : Rc(A, "d"); public class Pa { public int X { get; set; } public override string ToString() => "pa" + X; public override bool Equals(object? o) => o is Pa p && p.X == X; public override int GetHashCode() => X; } public class Pb : Pa { public override string ToString() => "pb" + X; } public class Ho { public object? V { get; set; } } public static class Sx { public static string Kind<T>(T x) => x is int i ? "i" + i : x is string s ? "s" + s : "?"; }
        """;

    [Theory]
    [InlineData("coalesce", """
        object? a = null; L("" + (a ?? 0)); object d = (object?)null ?? 'x'; L(d.GetType().Name); var m = new Dictionary<string, object?> { ["n"] = null }; L("" + (m["n"] ?? 0) + (a ?? false) + (a ?? new Rc(1, "x"))); L("" + ((a ?? 5) is int)); object q = a ?? 2.5; L(q.GetType().Name);
        """)]
    [InlineData("catch", """
        object o1 = 5; try { var s = (long)o1; } catch (InvalidCastException) { L("b"); } try { var s = (long)o1; } catch (Exception e) when (e is InvalidCastException) { L("c" + e.GetType().Name); } try { L("" + new object[] { "a" }.Cast<int>().Sum()); } catch (InvalidCastException e) { L("d" + e.Message); }
        """)]
    [InlineData("tuple", """
        var t = (1, 2); object u = t; t.Item1 = 5; L("" + u); var p = (N: 0, S: "a"); var list = new List<object>(); for (var i = 0; i < 3; i++) { p.N++; list.Add(p); } L(string.Join(",", list)); object[] a = { t, t }; t.Item2 = 9; L("" + a[0]);
        """)]
    [InlineData("virtual", """
        foreach (object z in new List<Pa> { new Pb { X = 1 }, new Pa() }) L("" + z + z.Equals(new Pa { X = 1 })); foreach (object z in new Rc[] { new R2(4) }) L("" + z);
        """)]
    [InlineData("variance", """
        IReadOnlyList<object> r = new List<Rc> { new(1, "a") }; L("" + r[0]); L("" + r[0].Equals(new Rc(1, "a")) + r[0].GetType().Name);
        """)]
    [InlineData("variancef", """
        Func<Rc> g = () => new Rc(2, "b"); Func<object> f = g; L("" + f());
        """)]
    [InlineData("variancea", """
        Action<object> lg = x => L("" + x); Action<Rc> a = lg; a(new Rc(3, "c"));
        """)]
    [InlineData("group", """
        void Lg(object x) => L("" + x); string Ds(object x) => "<" + x + ">"; var list = new List<Rc> { new(1, "a") }; list.ForEach(Lg); L(string.Concat(list.Select(Ds))); new List<string> { "q" }.ForEach(Lg);
        """)]
    [InlineData("variancep", """
        string All(IEnumerable<object> xs) => string.Join(",", xs); L(All(new List<Rc> { new(1, "a") }) + All(new[] { "x" }));
        """)]
    [InlineData("nullspan", """
        ReadOnlySpan<char> n = null; L("" + n.Length); Span<int> s = null; L("" + s.Length); Memory<int> m = null; L("" + m.Length); s = default; L("" + s.IsEmpty);
        """)]
    [InlineData("timer", """
        using var t = new PeriodicTimer(TimeSpan.FromMilliseconds(50)); using var c = new CancellationTokenSource(1); try { await t.WaitForNextTickAsync(c.Token); } catch (Exception e) { L(e.GetType().Name + e.Message); }
        """)]
    [InlineData("sem", """
        var s = new SemaphoreSlim(1); s.Dispose(); try { s.Release(); } catch (Exception e) { L(e.GetType().Name + e.Message); }
        """)]
    [InlineData("oftype", """
        var d = new Dictionary<string, object> { ["a"] = 1, ["b"] = "x" }; L("" + d.Values.OfType<int>().Count() + d.Values.OfType<string>().First() + d.Select(p => p.Value).OfType<int>().Sum());
        """)]
    [InlineData("kind", """
        L(Sx.Kind(5) + Sx.Kind("a") + Sx.Kind(2.5) + Sx.Kind((string?)null));
        """)]
    [InlineData("eqobj", """
        L("" + 5.Equals((object)5) + 5.Equals((object)5L) + "a".Equals((object)"a") + 'c'.Equals((object)"c"));
        """)]
    [InlineData("wait0", """
        var s = new SemaphoreSlim(1); L("" + s.Wait(0)); L("" + s.Wait(0)); L("" + await s.WaitAsync(0));
        """)]
    public void Values_of_other_types_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Values_of_other_typesTypes, body);

    // Uri: a disk's files, another machine's, and hosts in other alphabets.
    private const string Files_as_urisTypes = """

        """;

    [Theory]
    [InlineData("files", """
        foreach (var s in new[] { @"C:\a\b.txt", "C:/a/b c.txt", @"C:\a b\é#1?.txt", @"c:\", "C:", "C:a", @"C:\a\..\..\x", @"\\server\share\x y.txt", @"\\server", "//cdn.x.com/a.js", "file:///C:/x/y%20z.txt", "file:///c:/a?q=1#f", "file://host/x/y", "file:///etc/hosts", "file:/etc/x", "file:", "file://", @"C:\a%20b", "file:C:/x", @"C:\a\.\b\", "//", @"\\", "file:///", "x:\\y", @"C:\\a", "https://münchen.de/x", "http://BÜCHER.example/ä?ö#ü", "https://пример.рф", "https://例え.jp:8080/a", "http://a.é.com", "https://straße.de" }) {
          var ok = Uri.TryCreate(s, UriKind.Absolute, out var u); L(s + " " + ok); if (!ok) { try { new Uri(s); } catch (UriFormatException e) { L(e.Message); } L("" + Uri.TryCreate(s, UriKind.RelativeOrAbsolute, out var r) + r?.IsAbsoluteUri); continue; }
          L(u!.AbsoluteUri + "|" + u + "|" + u.Host + "|" + u.LocalPath + "|" + u.AbsolutePath + "|" + u.Scheme + "|" + u.IsFile + u.IsUnc + u.IsLoopback + "|" + u.Port + "|" + u.HostNameType + "|" + u.IdnHost + "|" + u.PathAndQuery + u.Fragment + "|" + string.Join(" ", u.Segments) + "|" + u.IsDefaultPort + u.Authority + "|" + u.GetLeftPart(UriPartial.Authority) + "|" + new Uri(u, "z.txt")); }
        """)]
    public void Files_as_uris_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Files_as_urisTypes, body);

    // "text"u8, and the bytes back.
    private const string Utf8_literalsTypes = """
        using System.Text;
        """;

    [Theory]
    [InlineData("u8", """
        ReadOnlySpan<byte> a = "aé€😀\n"u8; L(a.Length + " " + a[1]); L(Encoding.UTF8.GetString(a)); var b = "xyz"u8.ToArray(); b[0] = 65; L(Encoding.UTF8.GetString(b) + a.SequenceEqual("aé€😀\n"u8)); L("" + "abc"u8[1..].Length); foreach (var x in "hi"u8) L("" + x); L("" + ""u8.IsEmpty);
        """)]
    public void Utf8_literals_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Utf8_literalsTypes, body);

    // The To... methods, on their own in a method.
    private const string Collections_made_immutableTypes = """
        using System.Collections.Immutable; using System.Numerics;
        """;

    [Theory]
    [InlineData("chararr5", """
        var x = "hello".ToImmutableArray(); L("" + x.Length);
        """)]
    [InlineData("p13", """
        var q = new[] { 1, 2 }.ToImmutableArray(); L("" + q.Any(x => x > 1)); L("" + q.Aggregate(0, (a, b) => a + b));
        """)]
    [InlineData("opts", """
        var h = new[] { 3, 1, 2 }.ToImmutableSortedSet(); L("" + h.Min);
        """)]
    [InlineData("p3", """
        var e = new[] { "x", "X" }.ToImmutableHashSet(); L("" + e.Count); var b = e.ToBuilder(); b.Add("q"); L("" + b.Count);
        """)]
    [InlineData("end", """
        var d = ImmutableList.Create(1, 2, 3); L("" + d[^1]);
        """)]
    [InlineData("coal", """
        ImmutableDictionary<string,int>? d = ImmutableDictionary<string,int>.Empty.Add("a", 1); L("" + d?["a"]);
        """)]
    public void Collections_made_immutable_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Collections_made_immutableTypes, body);

    // Keys that are equal but not the same: 0 and -0, 1.0 and 1.00.
    private const string Keys_that_are_equalTypes = """
        using System.Collections.Immutable; using System.Numerics;
        public record Pr(int A, string B); public enum Co { Red, Green, Blue } public struct Sv { public int X; public Sv(int x) { X = x; } } public class LenCmp : IComparer<string> { public int Compare(string? a, string? b) => (a ?? "").Length.CompareTo((b ?? "").Length); }
        """;

    [Theory]
    [InlineData("dict double", """
        void T(string n, Func<string> f) { try { L(n + "=" + f()); } catch (Exception e) { L(n + " " + e.GetType().Name + ": " + e.Message.Replace("\n","~")); } } string J<X>(IEnumerable<X> x) => string.Join(",", x); var x = ImmutableDictionary<double, Co>.Empty; string D(IEnumerable<KeyValuePair<double,Co>> z) => J(z); 
        T("0", () => { x = x.RemoveRange(new double[] { 0.0, -7.25 }); return D(x); }); T("q0", () => ""+x.First());
        T("1", () => { x = x.SetItems(new Dictionary<double,Co> { [2.0] = Co.Green, [-0.0] = Co.Blue, [-0.0] = Co.Green, [-0.0] = Co.Green, [0.0] = Co.Blue, [0.0] = Co.Green }); return D(x); }); T("q1", () => ""+x.ContainsValue(Co.Red));
        T("2", () => { x = x.SetItem(2.0,Co.Red); return D(x); }); T("q2", () => ""+x.First());
        T("3", () => { x = x.RemoveRange(new double[] { -0.0, double.NaN, 1.5, 2.0 }); return D(x); }); T("q3", () => ""+x.GetValueOrDefault(double.NaN));
        T("4", () => { x = x.SetItems(new Dictionary<double,Co> { [1.5] = Co.Blue, [0.0] = Co.Red, [0.0] = Co.Blue, [2.0] = Co.Blue, [-0.0] = Co.Blue }); return D(x); }); T("q4", () => ""+x.TryGetValue(1.5, out var o)+o);
        T("5", () => { x = x.SetItem(-7.25,Co.Blue); return D(x); }); T("q5", () => ""+x.Count);
        T("6", () => { x = x.Remove(0.0); return D(x); }); T("q6", () => ""+x.TryGetValue(1.5, out var o)+o);
        T("7", () => { x = x.SetItem(-0.0,Co.Red); return D(x); }); T("q7", () => ""+x.ContainsValue(Co.Red));
        T("8", () => { x = x.SetItem(0.0,Co.Green); return D(x); }); T("q8", () => ""+x.First());
        T("b8", () => { var b = x.ToBuilder(); b.Add(-7.25,Co.Red); b.AddRange(new Dictionary<double,Co> { [-7.25] = Co.Green, [2.0] = Co.Red }); b[2.0] = Co.Red; b[2.0] = Co.Red; var z = b.ToImmutable(); b[-0.0] = Co.Blue; return D(z)+"|"+D(b)+b.Count; });
        T("9", () => { x = x.Add(-0.0,Co.Red); return D(x); }); T("q9", () => ""+x.ContainsKey(-0.0));
        T("10", () => { x = x.SetItems(new Dictionary<double,Co> { [-0.0] = Co.Blue, [-7.25] = Co.Green }); return D(x); }); T("q10", () => ""+x.First());
        T("b10", () => { var b = x.ToBuilder(); b.Remove(0.0); b.Add(2.0,Co.Green); b.AddRange(new Dictionary<double,Co> { [double.NaN] = Co.Green, [1.5] = Co.Red }); b[1.5] = Co.Blue; var z = b.ToImmutable(); b[-7.25] = Co.Blue; return D(z)+"|"+D(b)+b.Count; });
        T("11", () => { x = x.SetItem(double.NaN,Co.Green); return D(x); }); T("q11", () => ""+x.GetValueOrDefault(-0.0));
        T("12", () => { x = x.Add(double.NaN,Co.Green); return D(x); }); T("q12", () => ""+x.GetValueOrDefault(double.NaN));
        T("13", () => { x = x.AddRange(new Dictionary<double,Co> { [2.0] = Co.Red, [1.5] = Co.Blue, [1.5] = Co.Red }); return D(x); }); T("q13", () => ""+x.ContainsKey(-0.0));
        T("14", () => { x = x.Add(2.0,Co.Blue); return D(x); }); T("q14", () => ""+x.First());
        T("b14", () => { var b = x.ToBuilder(); b[1.5] = Co.Blue; b.AddRange(new Dictionary<double,Co> { [double.NaN] = Co.Red, [-7.25] = Co.Red, [0.0] = Co.Blue, [2.0] = Co.Green, [2.0] = Co.Red, [-7.25] = Co.Red, [2.0] = Co.Red }); b.Remove(-7.25); b.AddRange(new Dictionary<double,Co> { [double.NaN] = Co.Red, [-7.25] = Co.Red, [0.0] = Co.Blue, [2.0] = Co.Green, [2.0] = Co.Red, [-7.25] = Co.Red, [2.0] = Co.Red }); var z = b.ToImmutable(); b[double.NaN] = Co.Red; return D(z)+"|"+D(b)+b.Count; });
        T("15", () => { x = x.SetItem(-7.25,Co.Red); return D(x); }); T("q15", () => ""+x.ContainsValue(Co.Green));
        T("16", () => { x = x.AddRange(new Dictionary<double,Co> { [2.0] = Co.Blue, [double.NaN] = Co.Red, [1.5] = Co.Blue, [double.NaN] = Co.Green, [2.0] = Co.Red, [-0.0] = Co.Red }); return D(x); }); T("q16", () => ""+J(x.OrderBy(p => p.Value.ToString()).Select(p => p.Key)));
        T("17", () => { x = x.Add(0.0,Co.Red); return D(x); }); T("q17", () => ""+x[-7.25]);
        T("18", () => { x = x.SetItems(new Dictionary<double,Co> { [-7.25] = Co.Green, [double.NaN] = Co.Blue, [2.0] = Co.Green, [2.0] = Co.Blue, [2.0] = Co.Green }); return D(x); }); T("q18", () => ""+x[0.0]);
        T("19", () => { x = x.SetItem(0.0,Co.Green); return D(x); }); T("q19", () => ""+x[1.5]);
        T("b19", () => { var b = x.ToBuilder(); b.Remove(2.0); b[0.0] = Co.Green; b.Add(0.0,Co.Green); b.Add(0.0,Co.Green); var z = b.ToImmutable(); b[0.0] = Co.Blue; return D(z)+"|"+D(b)+b.Count; });
        T("20", () => { x = x.Add(0.0,Co.Red); return D(x); }); T("q20", () => ""+x.First());
        T("21", () => { x = x.SetItem(0.0,Co.Blue); return D(x); }); T("q21", () => ""+x.First());
        """)]
    [InlineData("sdict double", """
        void T(string n, Func<string> f) { try { L(n + "=" + f()); } catch (Exception e) { L(n + " " + e.GetType().Name + ": " + e.Message.Replace("\n","~")); } } string J<X>(IEnumerable<X> x) => string.Join(",", x); var x = ImmutableSortedDictionary<double, char>.Empty; 
        T("0", () => { x = x.SetItem(-7.25,'y'); return J(x); }); T("q0", () => ""+x.GetValueOrDefault(double.NaN));
        T("1", () => { x = x.Remove(-7.25); return J(x); }); T("q1", () => ""+x[0.0]);
        T("2", () => { x = x.SetItem(0.0,'B'); return J(x); }); T("q2", () => ""+x[0.0]);
        T("3", () => { x = x.SetItem(double.NaN,'z'); return J(x); }); T("q3", () => ""+x.ContainsKey(-7.25));
        T("4", () => { x = x.Remove(1.5); return J(x); }); T("q4", () => ""+x.Count);
        T("5", () => { x = x.SetItem(1.5,'x'); return J(x); }); T("q5", () => ""+x.ContainsKey(-0.0));
        T("6", () => { x = x.Remove(-7.25); return J(x); }); T("q6", () => ""+x.ContainsKey(-0.0));
        T("7", () => { x = x.Add(1.5,'b'); return J(x); }); T("q7", () => ""+x.GetValueOrDefault(-7.25));
        T("8", () => { x = x.Remove(double.NaN); return J(x); }); T("q8", () => ""+x[double.NaN]);
        T("9", () => { x = x.SetItem(-0.0,'c'); return J(x); }); T("q9", () => ""+x.GetValueOrDefault(1.5));
        T("10", () => { x = x.SetItem(double.NaN,'z'); return J(x); }); T("q10", () => ""+J(x.Keys)+J(x.Values));
        T("11", () => { x = x.SetItem(-0.0,'B'); return J(x); }); T("q11", () => ""+x.GetValueOrDefault(2.0));
        T("12", () => { x = x.Add(double.NaN,'C'); return J(x); }); T("q12", () => ""+x.TryGetValue(0.0, out var o)+o);
        T("13", () => { x = x.Remove(double.NaN); return J(x); }); T("q13", () => ""+x.Count);
        T("14", () => { x = x.SetItem(0.0,'C'); return J(x); }); T("q14", () => ""+x[-0.0]);
        T("15", () => { x = x.Add(-0.0,'c'); return J(x); }); T("q15", () => ""+x.ContainsKey(double.NaN));
        T("16", () => { x = x.Add(2.0,'B'); return J(x); }); T("q16", () => ""+x.TryGetValue(2.0, out var o)+o);
        T("17", () => { x = x.SetItem(double.NaN,'z'); return J(x); }); T("q17", () => ""+J(x.Keys)+J(x.Values));
        """)]
    [InlineData("dict decimal", """
        void T(string n, Func<string> f) { try { L(n + "=" + f()); } catch (Exception e) { L(n + " " + e.GetType().Name + ": " + e.Message.Replace("\n","~")); } } string J<X>(IEnumerable<X> x) => string.Join(",", x); var x = ImmutableDictionary<decimal, Guid>.Empty; string D(IEnumerable<KeyValuePair<decimal,Guid>> z) => J(z); 
        T("0", () => { x = x.Remove(-3.5m); return D(x); }); T("q0", () => ""+x.GetValueOrDefault(-3.5m));
        T("1", () => { x = x.Remove(-3.5m); return D(x); }); T("q1", () => ""+x.ContainsValue(new Guid("00000001-0000-0000-0000-000000000000")));
        T("2", () => { x = x.Remove(-3.5m); return D(x); }); T("q2", () => ""+x.ContainsValue(new Guid("00000000-0000-0000-0000-000000000000")));
        T("3", () => { x = x.SetItem(-3.5m,new Guid("00000008-0000-0000-0000-000000000000")); return D(x); }); T("q3", () => ""+J(x.OrderBy(p => p.Value.ToString()).Select(p => p.Key)));
        T("b3", () => { var b = x.ToBuilder(); b.Remove(-3.5m); b.Add(2m,new Guid("00000004-0000-0000-0000-000000000000")); b[-3.5m] = new Guid("00000001-0000-0000-0000-000000000000"); b.Add(2m,new Guid("00000004-0000-0000-0000-000000000000")); var z = b.ToImmutable(); b[1.00m] = new Guid("00000004-0000-0000-0000-000000000000"); return D(z)+"|"+D(b)+b.Count; });
        T("4", () => { x = x.SetItem(1.00m,new Guid("00000006-0000-0000-0000-000000000000")); return D(x); }); T("q4", () => ""+x.ContainsKey(1.0m));
        T("5", () => { x = x.SetItem(1.0m,new Guid("00000008-0000-0000-0000-000000000000")); return D(x); }); T("q5", () => ""+J(x.Keys)+J(x.Values));
        T("6", () => { x = x.SetItem(1.0m,new Guid("00000004-0000-0000-0000-000000000000")); return D(x); }); T("q6", () => ""+x.ContainsKey(-3.5m));
        T("7", () => { x = x.SetItem(1.00m,new Guid("00000001-0000-0000-0000-000000000000")); return D(x); }); T("q7", () => ""+x.GetValueOrDefault(2m,new Guid("00000002-0000-0000-0000-000000000000")));
        T("8", () => { x = x.SetItem(1.0m,new Guid("00000009-0000-0000-0000-000000000000")); return D(x); }); T("q8", () => ""+x.Count);
        T("9", () => { x = x.SetItem(1.0m,new Guid("00000008-0000-0000-0000-000000000000")); return D(x); }); T("q9", () => ""+x.GetValueOrDefault(2m));
        T("10", () => { x = x.SetItems(new Dictionary<decimal,Guid> { [2m] = new Guid("00000001-0000-0000-0000-000000000000"), [2m] = new Guid("00000004-0000-0000-0000-000000000000"), [2m] = new Guid("00000001-0000-0000-0000-000000000000"), [2m] = new Guid("00000008-0000-0000-0000-000000000000"), [2m] = new Guid("00000004-0000-0000-0000-000000000000"), [1.0m] = new Guid("00000008-0000-0000-0000-000000000000"), [1.00m] = new Guid("00000005-0000-0000-0000-000000000000"), [1.00m] = new Guid("00000006-0000-0000-0000-000000000000") }); return D(x); }); T("q10", () => ""+x.TryGetValue(1.0m, out var o)+o);
        T("11", () => { x = x.Add(1.0m,new Guid("00000007-0000-0000-0000-000000000000")); return D(x); }); T("q11", () => ""+x.Count);
        T("12", () => { x = x.SetItem(-3.5m,new Guid("00000004-0000-0000-0000-000000000000")); return D(x); }); T("q12", () => ""+J(x.Keys)+J(x.Values));
        T("13", () => { x = x.SetItems(new Dictionary<decimal,Guid> { [2m] = new Guid("00000001-0000-0000-0000-000000000000"), [1.00m] = new Guid("00000004-0000-0000-0000-000000000000"), [-3.5m] = new Guid("00000001-0000-0000-0000-000000000000"), [1.0m] = new Guid("00000004-0000-0000-0000-000000000000"), [1.00m] = new Guid("00000000-0000-0000-0000-000000000000"), [2m] = new Guid("00000006-0000-0000-0000-000000000000"), [2m] = new Guid("00000008-0000-0000-0000-000000000000") }); return D(x); }); T("q13", () => ""+x.TryGetValue(1.00m, out var o)+o);
        T("14", () => { x = x.Add(-3.5m,new Guid("00000007-0000-0000-0000-000000000000")); return D(x); }); T("q14", () => ""+x.ContainsKey(1.0m));
        T("15", () => { x = x.AddRange(new Dictionary<decimal,Guid> {  }); return D(x); }); T("q15", () => ""+x.ContainsKey(-3.5m));
        T("16", () => { x = x.SetItem(-3.5m,new Guid("00000004-0000-0000-0000-000000000000")); return D(x); }); T("q16", () => ""+J(x.OrderBy(p => p.Value.ToString()).Select(p => p.Key)));
        T("17", () => { x = x.SetItems(new Dictionary<decimal,Guid> { [1.0m] = new Guid("00000005-0000-0000-0000-000000000000"), [1.0m] = new Guid("00000002-0000-0000-0000-000000000000"), [1.0m] = new Guid("00000005-0000-0000-0000-000000000000"), [-3.5m] = new Guid("00000004-0000-0000-0000-000000000000") }); return D(x); }); T("q17", () => ""+x.First());
        T("18", () => { x = x.AddRange(new Dictionary<decimal,Guid> { [1.0m] = new Guid("00000008-0000-0000-0000-000000000000"), [-3.5m] = new Guid("00000000-0000-0000-0000-000000000000"), [2m] = new Guid("00000008-0000-0000-0000-000000000000"), [1.00m] = new Guid("00000000-0000-0000-0000-000000000000"), [-3.5m] = new Guid("00000006-0000-0000-0000-000000000000"), [1.0m] = new Guid("00000000-0000-0000-0000-000000000000") }); return D(x); }); T("q18", () => ""+x.GetValueOrDefault(1.0m));
        T("19", () => { x = x.SetItems(new Dictionary<decimal,Guid> { [1.0m] = new Guid("00000009-0000-0000-0000-000000000000"), [1.00m] = new Guid("00000003-0000-0000-0000-000000000000"), [1.0m] = new Guid("00000004-0000-0000-0000-000000000000"), [2m] = new Guid("00000008-0000-0000-0000-000000000000"), [1.0m] = new Guid("00000001-0000-0000-0000-000000000000"), [1.0m] = new Guid("00000004-0000-0000-0000-000000000000"), [2m] = new Guid("00000007-0000-0000-0000-000000000000") }); return D(x); }); T("q19", () => ""+J(x.OrderBy(p => p.Value.ToString()).Select(p => p.Key)));
        T("20", () => { x = x.Add(-3.5m,new Guid("00000008-0000-0000-0000-000000000000")); return D(x); }); T("q20", () => ""+J(x.OrderBy(p => p.Value.ToString()).Select(p => p.Key)));
        T("b20", () => { var b = x.ToBuilder(); b.Remove(-3.5m); b.AddRange(new Dictionary<decimal,Guid> {  }); b.Remove(-3.5m); b[1.0m] = new Guid("00000006-0000-0000-0000-000000000000"); var z = b.ToImmutable(); b[1.00m] = new Guid("00000004-0000-0000-0000-000000000000"); return D(z)+"|"+D(b)+b.Count; });
        T("21", () => { x = x.SetItem(-3.5m,new Guid("00000003-0000-0000-0000-000000000000")); return D(x); }); T("q21", () => ""+x.ContainsKey(1.0m));
        T("b21", () => { var b = x.ToBuilder(); b.Remove(2m); b.AddRange(new Dictionary<decimal,Guid> { [2m] = new Guid("00000003-0000-0000-0000-000000000000"), [2m] = new Guid("00000001-0000-0000-0000-000000000000") }); b.AddRange(new Dictionary<decimal,Guid> { [2m] = new Guid("00000003-0000-0000-0000-000000000000"), [2m] = new Guid("00000001-0000-0000-0000-000000000000") }); b[-3.5m] = new Guid("00000006-0000-0000-0000-000000000000"); var z = b.ToImmutable(); b[2m] = new Guid("00000008-0000-0000-0000-000000000000"); return D(z)+"|"+D(b)+b.Count; });
        """)]
    public void Keys_that_are_equal_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Keys_that_are_equalTypes, body);

    // Immutable collections of chars, and a key said another way.
    private const string Keys_ignoring_caseTypes = """
        using System.Collections.Immutable; using System.Numerics;
        public enum Co { Red, Green }
        """;

    [Theory]
    [InlineData("ignorecase2", """
        var d = ImmutableSortedDictionary.Create<string, int>(StringComparer.OrdinalIgnoreCase); d = d.Add("a", 1); d = d.SetItem("A", 2); L(string.Join(",", d)); d = d.SetItem("a", 2); L(string.Join(",", d));
        """)]
    [InlineData("chararr5", """
        var x = "hello".ToImmutableArray(); L(string.Join(",", x)); L("" + x.IndexOf('l') + x.LastIndexOf('l') + x[1]);
        """)]
    [InlineData("charlist", """
        var x = ImmutableList.Create('b','x', 'b'); x = x.AddRange("abc"); x = x.InsertRange(0, "zz"); L(string.Join(",", x)); var s = "hello".ToImmutableList(); L("" + s.Count); var h = "hello".ToImmutableHashSet(); L(string.Join(",", h)); var q = ImmutableQueue.CreateRange("abc"); L("" + q.Peek()); var ss = "hello".ToImmutableSortedSet(); L(string.Join(",", ss) + ss.IndexOf('l'));
        """)]
    public void Keys_ignoring_case_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Keys_ignoring_caseTypes, body);

    // checked conversions of Half, Int128 and UInt128, and Half as a key.
    private const string Checked_big_numbersTypes = """
        using System.Collections.Immutable; using System.Numerics;
        public enum Co { Red }
        """;

    [Theory]
    [InlineData("chk", """
        void T(Func<string> f) { try { L(f()); } catch (Exception e) { L(e.GetType().Name); } } Half h = (Half)300, n = (Half)(-1); T(() => "" + checked((byte)h)); T(() => "" + checked((byte)n)); T(() => "" + checked((int)Half.NaN)); T(() => "" + checked((sbyte)h)); T(() => "" + (UInt128)(-1.5m)); T(() => "" + checked((UInt128)(-1.5f))); T(() => "" + checked((Int128)float.NaN)); T(() => "" + checked((Int128)double.NaN)); T(() => "" + Int128.MinValue % -1); T(() => "" + checked((int)(System.Numerics.BigInteger)1e10)); T(() => "" + checked((UInt128)(-0.5)));
        """)]
    [InlineData("order Half", """
        var x = ImmutableHashSet.Create<Half>((Half)1.5, (Half)2, (Half)(-3), (Half)0.1); L(string.Join(";", x)); var d = ImmutableDictionary<Half, int>.Empty; foreach (var k in new Half[] { (Half)1.5, (Half)2, (Half)(-3), (Half)0.1 }) d = d.Add(k, 1); L(string.Join(";", d.Keys));
        """)]
    public void Checked_big_numbers_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Checked_big_numbersTypes, body);

    // JSON: what an audit found.
    private const string Json_converters_of_one_typeTypes = """
        public class SafeEnum<T> : JsonConverter<T> where T : struct, Enum { public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) { if (reader.TokenType == JsonTokenType.String && Enum.TryParse<T>(reader.GetString(), true, out var v)) return v; if (reader.TokenType == JsonTokenType.Number) return (T)(object)reader.GetInt32(); return default; } public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString().ToLowerInvariant()); }
        public class SafeEnum2<T> : JsonConverter<T> where T : struct, Enum { public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Enum.TryParse<T>(reader.GetString(), true, out var v) ? v : default; public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString()); }
        public enum Status { Unknown, Active, Closed }
        public class T1 { [JsonConverter(typeof(SafeEnum<Status>))] public Status S { get; set; } } public class T2 { [JsonConverter(typeof(SafeEnum2<Status>))] public Status S { get; set; } [JsonConverter(typeof(SafeEnum2<Status>))] public Status? N { get; set; } }
        public class DateOnlyJsonConverter : JsonConverter<DateOnly> { private const string Format = "yyyy-MM-dd"; public override DateOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) { return DateOnly.ParseExact(reader.GetString()!, Format, CultureInfo.InvariantCulture); } public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) { writer.WriteStringValue(value.ToString(Format, CultureInfo.InvariantCulture)); } }
        public record Trip([property: JsonConverter(typeof(DateOnlyJsonConverter))] DateOnly From, [property: JsonConverter(typeof(DateOnlyJsonConverter))] DateOnly? To, [property: JsonPropertyName("t"), JsonConverter(typeof(SafeEnum2<Status>))] Status St = Status.Closed);
        public class CsvConverter : JsonConverter<List<string>> { public override List<string> Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) => reader.GetString()!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(); public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions o) => writer.WriteStringValue(string.Join(",", value)); }
        public class SingleOrArray : JsonConverter<List<string>> { public override List<string> Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) { var list = new List<string>(); if (reader.TokenType == JsonTokenType.StartArray) { while (reader.Read() && reader.TokenType != JsonTokenType.EndArray) list.Add(reader.GetString()!); } else list.Add(reader.GetString()!); return list; } public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions o) { if (value.Count == 1) { writer.WriteStringValue(value[0]); return; } writer.WriteStartArray(); foreach (var v in value) writer.WriteStringValue(v); writer.WriteEndArray(); } }
        public class Tags { [JsonConverter(typeof(CsvConverter))] public List<string> A { get; set; } = new(); [JsonConverter(typeof(SingleOrArray))] public List<string>? B { get; set; } }
        public abstract class ShapeB { public string Id { get; set; } = ""; } 
        [JsonConverter(typeof(NodeConv))] public abstract class Node { public string Id { get; set; } = ""; } public class TextNode : Node { public string Text { get; set; } = ""; } public class NumNode : Node { public decimal Value { get; set; } }
        public class NodeConv : JsonConverter<Node> { public override Node? Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) { string id = "", type = ""; string? text = null; decimal val = 0; while (reader.Read() && reader.TokenType != JsonTokenType.EndObject) { if (reader.TokenType != JsonTokenType.PropertyName) throw new JsonException("bad"); var p = reader.GetString(); reader.Read(); switch (p?.ToLower()) { case "id": id = reader.GetString() ?? ""; break; case "type": type = reader.GetString()!; break; case "text": text = reader.GetString(); break; case "value": val = reader.GetDecimal(); break; default: reader.Skip(); break; } } return type switch { "text" => new TextNode { Id = id, Text = text ?? "" }, "num" => new NumNode { Id = id, Value = val }, _ => throw new JsonException($"Unknown type {type}") }; } public override void Write(Utf8JsonWriter w, Node v, JsonSerializerOptions o) { w.WriteStartObject(); w.WriteString("id", v.Id); if (v is TextNode tn) { w.WriteString("type", "text"); w.WriteString("text", tn.Text); } else if (v is NumNode n) { w.WriteString("type", "num"); w.WriteNumber("value", n.Value); } w.WriteEndObject(); } }
        public class Tree { public List<Node> Nodes { get; set; } = new(); public Node? Root { get; set; } public Dictionary<string, Node> By { get; set; } = new(); } public class Holder { public TextNode? T { get; set; } }
        public class IntMapConv : JsonConverter<Dictionary<int, string>> { public override Dictionary<int, string> Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { var d = new Dictionary<int, string>(); while (r.Read() && r.TokenType == JsonTokenType.PropertyName) { var k = int.Parse(r.GetString()!); r.Read(); d[k] = r.GetString()!; } return d; } public override void Write(Utf8JsonWriter w, Dictionary<int, string> v, JsonSerializerOptions o) { w.WriteStartObject(); foreach (var (k, x) in v) w.WriteString(k.ToString(), x); w.WriteEndObject(); } } public class Mp { [JsonConverter(typeof(IntMapConv))] public Dictionary<int, string> D { get; set; } = new(); }
        public abstract class BaseConv<T> : JsonConverter<T> { protected abstract T Parse(string s); protected abstract string Format(T v); public override T Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => Parse(r.GetString() ?? throw new JsonException("empty")); public override void Write(Utf8JsonWriter w, T v, JsonSerializerOptions o) => w.WriteStringValue(Format(v)); } public class TsConv : BaseConv<TimeSpan> { protected override TimeSpan Parse(string s) => TimeSpan.FromMinutes(int.Parse(s, CultureInfo.InvariantCulture)); protected override string Format(TimeSpan v) => ((int)v.TotalMinutes).ToString(CultureInfo.InvariantCulture); } [JsonConverter(typeof(UserIdConv))] public readonly record struct UserId(Guid Value); public class UserIdConv : JsonConverter<UserId> { public override UserId Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(r.GetGuid()); public override void Write(Utf8JsonWriter w, UserId v, JsonSerializerOptions o) => w.WriteStringValue(v.Value); }
        public class Usr { public UserId Id { get; init; } public required UserId? Boss { get; init; } public UserId[] Friends { get; init; } = []; [JsonConverter(typeof(TsConv))] public TimeSpan Dur { get; init; } }
        """;

    [Theory]
    [InlineData("strong id", """
        //json a = {"id":"0f8fad5b-d9cb-469f-a165-70867728950e","boss":null,"friends":["0f8fad5b-d9cb-469f-a165-70867728950e"],"dur":"90"}
        //json b = {"id":"x","boss":null}
        //json c = {"id":"0f8fad5b-d9cb-469f-a165-70867728950e"}
        //json d = {"boss":null,"friends":[null]}
        //json e = {"boss":null,"dur":null}
        //json f = {"boss":null,"dur":"x"}
        foreach (var k in "abcdef") try { var x = await Http.GetJson<Usr>("" + k); L("" + x.Id + x.Boss + x.Friends.Length + x.Dur); L(await Http.PostJson<string>("sent", x)); } catch (Exception e) { L(k + e.GetType().Name + e.Message.Split(" | ")[0].TrimEnd('.')); }
        """)]
    [InlineData("csv", """
        //json a = {"a":"x, y,,z","b":"one"}
        //json b = {"a":null,"b":["1","2"]}
        //json c = {"a":"","b":[]}
        //json d = {"a":"","b":[1]}
        //json e = {"a":"","b":[["x"]]}
        //json f = {"a":[],"b":null}
        //json g = {"b":["q",null]}
        foreach (var k in "abcdefg") try { var x = await Http.GetJson<Tags>("" + k); L("" + x.A?.Count + x.B?.Count); L(await Http.PostJson<string>("sent", x)); L(JsonSerializer.Serialize(x)); } catch (Exception e) { L(k + e.GetType().Name + e.Message.Split(" | ")[0].TrimEnd('.')); }
        """)]
    public void Json_converters_of_one_type_run_as_in_dotnet(string name, string body) => SameJson(name, Json_converters_of_one_typeTypes, body);

    // Converters that name properties and compare texts as "text"u8.
    private const string Json_converters_with_utf8Types = """
        public record Px(int X, int Y);
        public class PxConv : JsonConverter<Px>
        {
            public override Px Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { int x = 0, y = 0; while (r.Read() && r.TokenType != JsonTokenType.EndObject) { var isX = r.ValueTextEquals("x"u8); r.Read(); if (isX) x = r.GetInt32(); else y = r.GetInt32(); } return new(x, y); }
            public override void Write(Utf8JsonWriter w, Px v, JsonSerializerOptions o) { w.WriteStartObject(); w.WriteNumber("x"u8, v.X); w.WritePropertyName("y"u8); w.WriteNumberValue(v.Y); w.WriteString("né"u8, "é€"u8.ToArray().Length.ToString()); w.WriteEndObject(); }
        }
        public class HasPx { [JsonConverter(typeof(PxConv))] public Px? P { get; set; } }
        """;

    [Theory]
    [InlineData("both ways", """
        //json a = {"p":{"x":3,"y":4}}
        //json b = {"p":null}
        foreach (var k in new[] { "a", "b" }) { var h = await Http.GetJson<HasPx>(k); L("" + h.P); L(await Http.PostJson<string>("s", h)); }
        """)]
    public void Json_converters_with_utf8_run_as_in_dotnet(string name, string body) => SameJson(name, Json_converters_with_utf8Types, body);

    // JSON: what an audit found.
    private const string Json_errors_of_parametersTypes = """
        public class Pt { public int X { get; set; } } [JsonConverter(typeof(CelsiusConv))] public class Celsius { public Celsius(double v) { V = v; } public double V { get; } } public class CelsiusConv : JsonConverter<Celsius> { public override Celsius? Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { if (r.TryGetDouble(out var d)) return new Celsius(d); return null; } public override void Write(Utf8JsonWriter w, Celsius v, JsonSerializerOptions o) => w.WriteNumberValue(Math.Round(v.V, 1)); }
        [JsonConverter(typeof(MetaConv))] public class Meta { public int A { get; set; } public string B { get; set; } = ""; } public class MetaConv : JsonConverter<Meta> { public override Meta Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) { var m = new Meta(); if (reader.TokenType != JsonTokenType.StartObject) { throw new JsonException(); } while (reader.Read()) { if (reader.TokenType == JsonTokenType.EndObject) { return m; } if (reader.TokenType != JsonTokenType.PropertyName) { throw new JsonException(); } string? propertyName = reader.GetString(); reader.Read(); switch (propertyName) { case "a": m.A = reader.GetInt32(); break; case "b": m.B = reader.GetString() ?? ""; break; } } throw new JsonException(); } public override void Write(Utf8JsonWriter writer, Meta value, JsonSerializerOptions options) { writer.WriteStartObject(); writer.WriteNumber("a", value.A); writer.WriteString("b", value.B); writer.WriteEndObject(); } }
        public class Everything { public Celsius T { get; set; } = new(20); public Meta? M { get; set; } public Meta[] Ms { get; set; } = []; public Dictionary<string, Celsius> D { get; set; } = new(); public Dictionary<int, Meta> DI { get; set; } = new(); public HashSet<Celsius>? H { get; set; } public object? O { get; set; } }
        public record Rv(Version V, Uri U, [property: JsonConverter(typeof(JsonStringEnumConverter))] DayOfWeek D); [JsonDerivedType(typeof(LineA), "a")] public abstract record Line(Meta M) { public Celsius? C { get; init; } } public record LineA(Meta M, Version? V, DayOfWeek Day, [property: JsonConverter(typeof(JsonStringEnumConverter))] DayOfWeek? D2 = DayOfWeek.Friday) : Line(M); public struct Sx { public Meta M { get; set; } [JsonConverter(typeof(JsonStringEnumConverter))] public DayOfWeek D { get; init; } }
        [JsonConverter(typeof(OptConv))] public struct Opt { public bool Has; public int Val; } public class OptConv : JsonConverter<Opt> { public override Opt Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType == JsonTokenType.Null ? default : new Opt { Has = true, Val = r.GetInt32() }; public override void Write(Utf8JsonWriter w, Opt v, JsonSerializerOptions o) { if (v.Has) w.WriteNumberValue(v.Val); else w.WriteNullValue(); } } public class Ho { public Opt A { get; set; } public Opt? B { get; set; } [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Opt C { get; set; } }
        """;

    [Theory]
    [InlineData("rv", """
        //json a = {"v":"1.2","u":"/x","d":"monday"}
        //json b = {"v":"q"}
        //json c = {"v":5}
        //json d = {"u":5}
        //json e = {"d":"zz"}
        //json f = {"d":null}
        //json g = {}
        foreach (var k in "abcdefg") try { var x = await Http.GetJson<Rv>("" + k); L("" + x); L(await Http.PostJson<string>("sent", x)); } catch (Exception e) { L(k + e.GetType().Name + e.Message.Split(" | ")[0].TrimEnd('.')); }
        """)]
    [InlineData("line", """
        //json a = {"$type":"a","m":{"a":1},"v":"1.0.3","day":2,"c":3,"d2":"Sunday"}
        //json b = {"$type":"a"}
        //json c = {"$type":"a","m":{"a":"q"}}
        //json d = {"$type":"a","m":5,"day":"Monday"}
        //json e = {"$type":"a","day":"Monday"}
        foreach (var k in "abcde") try { var x = await Http.GetJson<Line>("" + k); var y = (LineA)x; L($"{y.M?.A} {y.V} {y.Day} {y.D2} {y.C?.V}"); L(await Http.PostJson<string>("sent", x)); L(JsonSerializer.Serialize(x with { C = null })); } catch (Exception e) { L(k + e.GetType().Name + e.Message.Split(" | ")[0].TrimEnd('.')); }
        """)]
    public void Json_errors_of_parameters_run_as_in_dotnet(string name, string body) => SameJson(name, Json_errors_of_parametersTypes, body);

    // JSON: what an audit found.
    private const string Json_of_unnamed_derived_typesTypes = """
        [JsonConverter(typeof(JsonStringEnumConverter))] public enum Size { S, M, L } [JsonConverter(typeof(JsonStringEnumConverter))] public enum Sb : byte { Off, On, Enabled = 1 } [JsonConverter(typeof(JsonNumberEnumConverter<Nn>))] public enum Nn { A, B } [Flags, JsonConverter(typeof(JsonStringEnumConverter))] public enum Fl { None, A1 = 1, B2 = 2, AB = 3, C = 8 }
        [JsonConverter(typeof(MoneyConv))] public readonly record struct Money(decimal Amount, string Cur); public class MoneyConv : JsonConverter<Money> { public override Money Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) { var p = r.GetString()!.Split(' '); return new(decimal.Parse(p[0], CultureInfo.InvariantCulture), p[1]); } public override void Write(Utf8JsonWriter w, Money v, JsonSerializerOptions o) => w.WriteStringValue(v.Amount.ToString(CultureInfo.InvariantCulture) + " " + v.Cur); }
        public class Sets { public List<Size?> L { get; set; } = []; public Dictionary<string, Size> D { get; set; } = new(); public Size[]? A { get; set; } public Sb B { get; set; } } public class Nh { public Nn N { get; set; } } public class Ff { public Fl F { get; set; } }
        [JsonDerivedType(typeof(Mid), "mid")] [JsonDerivedType(typeof(Leaf), "leaf")] public abstract class Top { public int T { get; set; } } [JsonDerivedType(typeof(Leaf), "lf")] public class Mid : Top { public int M { get; set; } } public class Leaf : Mid { public Money? P { get; set; } } public class Hold { public Top? A { get; set; } public Mid? B { get; set; } public Leaf? C { get; set; } }
        [JsonDerivedType(typeof(NoD1))] public class NoD { public int A { get; set; } } public class NoD1 : NoD { public int B { get; set; } }
        [JsonPolymorphic(TypeDiscriminatorPropertyName = "t")] [JsonDerivedType(typeof(Ga<int>), "int")] [JsonDerivedType(typeof(Ga<string>), "str")] public abstract record Gen; public record Ga<T>(T Value) : Gen;
        [JsonDerivedType(typeof(Evt1), nameof(Evt1))] [JsonDerivedType(typeof(Evt2), nameof(Evt2))] public abstract record Evt(Guid Id, DateTimeOffset At); public record Evt1(Guid Id, DateTimeOffset At, string Who) : Evt(Id, At); public record Evt2(Guid Id, DateTimeOffset At, IReadOnlyList<Evt> Inner) : Evt(Id, At) { public int Count => Inner.Count; }
        """;

    [Theory]
    [InlineData("nodisc", """
        //json a = {"a":1,"b":2}
        //json b = {"$type":"x","a":1}
        L(await Http.PostJson<string>("sent", new List<NoD> { new NoD1 { A = 1, B = 2 }, new NoD() })); foreach (var k in "ab") try { L((await Http.GetJson<NoD>("" + k)).GetType().Name); } catch (Exception e) { L(e.GetType().Name + e.Message.Split(" | ")[0]); }
        """)]
    public void Json_of_unnamed_derived_types_run_as_in_dotnet(string name, string body) => SameJson(name, Json_of_unnamed_derived_typesTypes, body);

    // Uri: slashes that aren't there or are too many, dots in a relative one, and UriBuilder.
    private const string Uris_joined_and_builtTypes = """
        using System.Text;
        """;

    [Theory]
    [InlineData("slashes", """
        foreach (var s in new[] { "http:///rel/x", "http:////rel/x", "https:///a.com", "http:/rel", "http:\\\\a.com\\b", "http://///", "ftp:///x/y", "ws:///x/y", "foo:///x/y", "http:///" }) { try { L(s + "=" + new Uri(s).AbsoluteUri); } catch (UriFormatException e) { L(s + " " + e.Message); } try { L("b " + new UriBuilder(s)); } catch (UriFormatException e) { L(s + " " + e.Message); } }
        foreach (var s in new[] { "/a", "//a/b", "a.com", "a.com:80/x", "a.com/x?y#z", "x y", "" }) { try { L(s + "=" + new UriBuilder(s)); } catch (UriFormatException e) { L(s + " " + e.Message); } }
        """)]
    [InlineData("join", """
        foreach (var b in new[] { "http://e.com", "http://e.com/a/b?q", "foo://h/a/b" }) foreach (var r in new[] { "../x", "./x?../y#../z", "/../x", "/a/./b", "a/../b", "..", "x/..", "/" }) { var u = new Uri(new Uri(b), r); L(b + r + " " + u.OriginalString + " " + u + " " + u.AbsoluteUri); }
        """)]
    [InlineData("build", """
        foreach (var s in new[] { "tel:+45", "urn:x:y", "foo:bar", "foo://h/x", "http://h/x" }) { var b = new UriBuilder(s); L(b.ToString()); b.Query = "a=1"; L(b.ToString()); b.Path = "p?q"; L(b.ToString()); try { L(b.Uri.AbsoluteUri); } catch (UriFormatException e) { L(e.Message); } }
        var n = new UriBuilder(); L(n + ""); n.Scheme = "foo"; L(n + ""); n.Host = ""; L(n + ""); n.Scheme = "mailto"; n.Host = "h"; n.UserName = "u"; L(n + ""); n.Scheme = "file"; L(n + ""); n.Host = ""; L(n + "");
        """)]
    [InlineData("more", """
        foreach (var s in new[] { "http:/\\a.com", "http:\\/a.com", "http://\\a.com", "http://a.com\\b\\c", "http://", "http:////", "https:\\\\a", "http:///?q", "foo:////a" }) { try { L(s + "=" + new Uri(s).AbsoluteUri); } catch (UriFormatException e) { L(s + " " + e.Message); } }
        var b = new UriBuilder("http://h/x"); b.Path = "a#b?c\\d e%20é"; L(b.Path); L(b + ""); L(b.Uri + "");
        """)]
    public void Uris_joined_and_built_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Uris_joined_and_builtTypes, body);

    // A library's [ClientOnly] class doesn't know the types of the projects that call it, nor do its objects know that others derive from theirs.
    private const string Libraries_given_types_of_the_appTypes = """
        public class Msg0 { public string Id { get; set; } = "i"; public virtual string Tx() => "msg " + Id; public string Plain() => "p" + Id; }
        public class Known : Msg0 { public override string Tx() => "known " + Id; }
        public class Msg<T> : Msg0 { public T Body { get; set; } = default!; public override string Tx() => "of " + Body; }
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; public virtual int V => N; }
        public record Rec(int A);
        public interface IB { string N(); }
        public class Oth : IB { public string N() => "oth"; }
        public class Holder { public Solo S { get; set; } = new(); public List<Solo> L { get; set; } = new(); }
        [ClientOnly] public static partial class Lib
        {
            static readonly string[] Names = { "a", "b" };
            static string Help(Solo b) => b.Tx() + Names[1];
            public static string Show(Msg0 b) => b.Tx();
            public static string Show(Solo b, int n = 2) => Help(b) + b.V + n;
            public static string Show(IB b) => b.N();
            public static string Show(Rec b) => b.ToString() + (b == new Rec(1));
            public static string All(List<Solo> b) => string.Join(",", b.Select(x => x.Tx()));
            public static string Held(Holder b) => b.S.Tx() + b.L.Count;
            public static string Is(object b) => b is Solo ? "s" : "o";
            public static string Ext(this Solo b) => b.Tx();
            public static string Made(Func<Solo> b, Action<Solo> done) { var s = b(); done(s); return s.Tx(); }
            public static async Task<string> Each(IEnumerable<IB> b) { await Task.Yield(); var s = ""; foreach (var x in b) s += x.N(); return s; }
            public static Solo Make() => new Solo { N = 4 };
            public static Rec Record() => new Rec(1);
        }
        [ClientOnly] public static partial class Other { public static string Show(Solo b) => Lib.Show(b); }
        """;

    [Theory]
    [InlineData("overridden", """
        public static string Run() { return Lib.Show(new OwnMsg()) + Lib.Show(new Known()) + Lib.Show(new Msg<int> { Body = 3 }) + Lib.Show(new OwnSolo()) + Lib.Show(new OwnSolo(), 3) + new OwnSolo().Ext() + Other.Show(new OwnSolo()); }
        public class OwnMsg : Msg0 { public override string Tx() => "own " + Id; } public class OwnSolo : Solo { public override string Tx() => "own"; public override int V => 9; }
        """)]
    [InlineData("interfaces", """
        public static async Task<string> Run() { return Lib.Show(new Own()) + await Lib.Each([new Own(), new Oth()]); }
        public class Own : IB { public string N() => "own"; }
        """)]
    [InlineData("records", """
        public static string Run() { return Lib.Show(new Own(1, 2)) + Lib.Show(new Rec(1)); }
        public record Own(int A, int B) : Rec(A);
        """)]
    [InlineData("held in others", """
        public static string Run() { var t = ""; return Lib.All(new() { new Own(), new Solo() }) + Lib.Held(new Holder { S = new Own() }) + Lib.Is(new Own()) + Lib.Made(() => new Own(), x => t += x.N) + t + string.Join(",", new List<Solo> { new Own() }.Select(Lib.Ext)); }
        public class Own : Solo { public override string Tx() => "own"; }
        """)]
    [InlineData("made there", """
        public static string Run() { Solo s = Lib.Make(); Rec r = Lib.Record(); return s.Tx() + s.V + (s is Own) + s.GetType().Name + r + (r == new Rec(1)) + (r == new OwnRec(1, 2)) + (r with { A = 5 }) + r.GetHashCode().Equals(new Rec(1).GetHashCode()) + new HashSet<Rec> { r, new Rec(1), new OwnRec(1, 2) }.Count + new Own().Tx() + JsonSerializer.Serialize(s) + JsonSerializer.Serialize(r); }
        public class Own : Solo { public override string Tx() => "own " + N; } public record OwnRec(int A, int B) : Rec(A);
        """)]
    public void Libraries_given_types_of_the_app_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Libraries_given_types_of_the_appTypes, body);

    // What a library's script can't know of the app that calls it: overrides, exceptions, what its state holds, who implements its interfaces.
    [Theory]
    [InlineData("isex", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        """, """
        public static string Run() { string F(object? o) => o switch { Exception e => "E" + e.Message, null => "null", int i => "i" + i, _ => "?" }; object z = new Solo(); return F(5) + F(null) + F("s") + F(new Exception("m")) + (z is Exception) + ((object)DayOfWeek.Friday is Exception) + ((object)new InvalidOperationException("q") is ArgumentException); }
        """)]
    [InlineData("ex catch", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        public class LibEx(string m) : Exception(m) { public virtual int Code => 1; } public class NotFound(string m) : LibEx(m) { }
        [ClientOnly] public static partial class Lib { public static bool Is(Exception e) => e is LibEx; public static bool Tm(Exception e) => e is TimeoutException; public static string TryInv(Action a) { try { a(); return "ok"; } catch (InvalidOperationException e) { return "inv " + e.Message; } }
         public static string Try2(Action a) { try { a(); return "ok"; } catch (NotFound e) { return "nf " + e.Message; } catch (LibEx e) { return "lib " + e.Code; } catch (Exception e) when (e is not OperationCanceledException) { return "other " + e.Message; } }
         public static async Task<string> TryA(Func<Task> a) { try { await a(); return "ok"; } catch (LibEx e) { throw new LibEx("wrapped " + e.Message); } } }
        """, """
        public static async Task<string> Run() { var s = Lib.TryInv(() => throw new Own()) + Lib.Is(new Own2()) + Lib.Tm(new Own4()) + Lib.Try2(() => throw new Own2()) + Lib.Try2(() => throw new Own5()); try { s += Lib.Try2(() => throw new Own3()); } catch (Exception e) { s += "!" + e.GetType().Name; } try { await Lib.TryA(async () => { await Task.Yield(); throw new Own2(); }); } catch (Exception e) { s += e.Message + e.GetType().Name; } return s; }
        public class Own() : InvalidOperationException("o"); public class Own2() : LibEx("o2") { public override int Code => 7; } public class Own3() : OperationCanceledException("c"); public class Own4() : TimeoutException("t"); public class Own5() : NotFound("n");
        """)]
    [InlineData("ser object", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        [ClientOnly] public static partial class Lib { public static string Ser(object s) => JsonSerializer.Serialize(s); }
        """, """
        public static string Run() { return Lib.Ser(new Mine(1)) + Lib.Ser(new Solo()) + Lib.Ser(3) + Lib.Ser("x"); }
        public record Mine(int A);
        """)]
    [InlineData("state", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        [ClientOnly] public static partial class Reg { static readonly List<Solo> Items = new(); static int _n; public static Solo? Current { get; set; } public static readonly List<Solo> Open = new(); public static void Add(Solo s) { Items.Add(s); Current = s; _n++; } public static string All() => string.Join(",", Items.Concat(Open).Select(x => x.Tx())) + _n + Current?.Tx(); }
        public class Store { public static readonly Store Shared = new(); public List<Solo> L { get; } = new(); }
        public static class Cache { static readonly Dictionary<string, Solo> D = new(); public static void Put(string k, Solo s) => D[k] = s; public static Solo Get(string k) => D[k]; }
        [ClientOnly] public static partial class Lib2 { public static string S() => Store.Shared.L[0].Tx() + Cache.Get("a").Tx(); }
        """, """
        public static string Run() { Reg.Add(new Own()); Reg.Current = new Own(); Reg.Open.Add(new Own()); Store.Shared.L.Add(new Own()); Cache.Put("a", new Own()); return Reg.All() + Lib2.S(); }
        public class Own : Solo { public override string Tx() => "own"; }
        """)]
    [InlineData("only iface", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        public interface IRule { bool Ok(string s); string Name { get; } } public abstract class Ab { public abstract string G(); public string H() => "h" + G(); }
        [ClientOnly] public static partial class Lib { public static bool All(IEnumerable<IRule> r, string s) => r.All(x => x.Ok(s) && x.Name != ""); public static string A(Ab a) => a.H() + a.G(); }
        """, """
        public static string Run() { return "" + Lib.All([new Min()], "abc") + Lib.A(new Aa()); }
        public class Min : IRule { public bool Ok(string s) => s.Length > 2; public string Name => "min"; } public class Aa : Ab { public override string G() => "g"; }
        """)]
    [InlineData("lambda", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        public class Order { public int Id { get; set; } public Solo? Buyer { get; set; } }
        [ClientOnly] public static partial class Loc { static int _n; public static void Each(int n, Action<Solo> f) { _n++; for (var i = 0; i < n; i++) f(new Solo { N = i }); } public static string Title(Order o) => "order " + o.Id + _n; public static string Desc(Solo s) => s.Tx(); }
        """, """
        public static string Run() { var t = ""; Loc.Each(2, s => t += s.Tx()); try { Loc.Desc(null!); } catch (NullReferenceException) { t += "nre"; } return t + new Own().Tx() + Loc.Title(new Order { Id = 2 }); }
        public class Own : Solo { public override string Tx() => "own"; }
        """)]
    [InlineData("options", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        [ClientOnly] public static partial class Json { static readonly JsonSerializerOptions O = new() { WriteIndented = true }; public static string To<T>(T x) => JsonSerializer.Serialize(x, O); }
        public static class Js2 { static readonly JsonSerializerOptions O = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }; public static string To(Solo x) => JsonSerializer.Serialize(x, O); }
        """, """
        public static string Run() { return (Json.To(new Mine(1)) + Js2.To(new Solo())).Replace("\r", ""); }
        public record Mine(int A);
        """)]
    [InlineData("equals virt", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        public class Pt { public int X { get; set; } public override bool Equals(object? o) => o is Pt p && p.X == X; public override int GetHashCode() => X; }
        [ClientOnly] public static partial class Lib { public static int Uniq(List<Pt> l) => l.Distinct().Count() * 10 + l.IndexOf(l[1]); public static bool Q(Pt a, Pt b) => object.Equals(a, b) && new HashSet<Pt> { a }.Contains(b) && (a, 1).Equals((b, 1)); }
        """, """
        public static string Run() { var l = new List<Pt> { new P2 { X = 1 }, new P2 { X = 1 }, new Pt { X = 1 } }; return "" + Lib.Uniq(l) + Lib.Q(l[0], l[1]); }
        public class P2 : Pt { public int Y = 2; static int n; public override bool Equals(object? o) => o is P2 p && p.Y == Y; public override int GetHashCode() => Y; }
        """)]
    [InlineData("tree", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        public class Tree { public List<Tree> Kids { get; init; } = new(); public virtual string Tx() => "t"; }
        [ClientOnly] public static partial class Lib { public static string All(Tree t) => t.Tx() + string.Join(",", t.Kids.Select(k => k.Tx())); }
        """, """
        public static string Run() { return Lib.All(new Tree { Kids = { new Loud() } }); }
        public class Loud : Tree { public override string Tx() => "LOUD"; }
        """)]
    [InlineData("nested ex name", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        """, """
        public static string Run() { try { throw new Own(); } catch (Exception e) { return e.GetType().Name; } }
        public class Own() : Exception("x");
        """)]
    [InlineData("default text", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        public class Pt { public int X { get; set; } }
        [ClientOnly] public static partial class Lib { public static string Str(Pt p) => $"{p}"; public static string Gn(Pt p) => p.GetType().Name; }
        """, """
        public static string Run() { return Lib.Str(new P3()) + Lib.Gn(new P3()); }
        public class P3 : Pt { }
        """)]
    [InlineData("fallback", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        [JsonPolymorphic(UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FallBackToBaseType)] [JsonDerivedType(typeof(Ka), "ka")] public class Po { public int Id { get; set; } = 1; } public class Ka : Po { }
        [ClientOnly] public static partial class Lib { public static string Ser(Po s) => JsonSerializer.Serialize(s); }
        """, """
        public static string Run() { return Lib.Ser(new Own()); }
        public class Own : Po { public int Z { get; set; } = 3; }
        """)]
    [InlineData("server only", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        public interface IClock { string Now(); } public class Fixed : IClock { public string Now() => "12"; }
        [ClientOnly] public static partial class Lib { public static string T(IClock c) => c.Now(); }
        """, """
        public static string Run() { return Lib.T(new Fixed()) + Lib.T(new Mine()); }
        public class Mine : IClock { public string Now() => "m"; } } public class ServerClock : IClock { public string Now() => System.IO.File.ReadAllText("x");
        """)]
    [InlineData("eq method", """
        public class Solo { public int N { get; set; } = 1; public virtual string Tx() => "solo " + N; }
        """, """
        public static string Run() { var a = new Solo(); var b = new Solo(); Solo? n = null; string s = "" + a.Equals(b) + a.Equals(a) + a.Equals(null); try { s += n!.Equals(a); } catch (NullReferenceException) { s += "nre"; } return s; }
        """)]
    public void Libraries_run_with_the_apps_types_as_in_dotnet(string name, string types, string body) => SameElsewhere(name, types, body);

    // What random values found: spans of time, addresses, dates, kana, numbers of another base.
    private const string What_random_values_foundTypes = """
        public class Zz { } public class Ctr { readonly System.Threading.Lock _l = new(); int _n; public int Inc() { lock (_l) { return ++_n; } } } public class Sh { public double R { get; set; } = 1.5; } [JsonDerivedType(typeof(Bc), "b")] public class Ba { public int A { get; set; } = 1; } public class Bc : Ba { public int K { get; set; } = 2; } [Flags] public enum Uf : uint { A = 1, Top = 0x80000000 }
        """;

    [Theory]
    [InlineData("ts", """
        foreach (var s in new[] { "24:00:00", "36:15:00", "100:10:10", "36:30:15", "-24:10:10", "24:10", "24:10:10.5", "99999999:1:1", "10675199:2:48", "10675199:3:48", "1.2:3:4.5", "1.2:3:4,5", "1:2:3:4.5", "1:2:3:4,5", "2:3:4,5", "2:3:4.5", "1.2:3", "5" }) M(() => s + " " + TimeSpan.Parse(s) + TimeSpan.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var r) + r);
        """)]
    [InlineData("ub", """
        var u = new UriBuilder("https://a.b/x") { UserName = "me@x.com", Password = "p@ss" }; M(() => u.ToString()); M(() => u.Uri.UserInfo + u.UserName + u.Uri.Host); M(() => u.ToString()); u = new UriBuilder("https://a.b/x") { UserName = "a%40b !$&'()*+,;=:/?#[]~-._é\\", Password = "%zz" }; M(() => u.ToString()); u = new UriBuilder("https://q%40w:e@a.b/"); M(() => u.UserName + u.ToString());
        """)]
    [InlineData("era", """
        M(() => new DateTime(2026,3,5).ToString("yyyy gg") + new DateOnly(2026,3,5).ToString("d g") + new DateTime(2026,3,5).ToString("gg", CultureInfo.InvariantCulture)); M(() => new DateOnly(2026,3,5).ToString("dd:MM")); M(() => new TimeOnly(1,2).ToString("HH/mm"));
        """)]
    [InlineData("kana", """
        string C(string a, string b) => a + b + Math.Sign(string.Compare(a, b, true)) + string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase) + a.IndexOf(b, StringComparison.CurrentCultureIgnoreCase) + a.StartsWith(b, StringComparison.CurrentCultureIgnoreCase) + string.Compare(a, b, StringComparison.InvariantCultureIgnoreCase);
        L(C("ア", "あ")); L(C("ひら", "ヒラ")); L(C("ｱ", "ア")); L(C("ＡＢ", "AB")); L(C("ぁ", "あ")); L(C("カード", "カイト")); L(C("かード", "カイト")); L(C("がく", "ガク")); L(C("ガ", "カ")); L(C("東京", "京都")); L(C("AbあC", "aBあc")); L(C("ａ", "Ａ")); L(C("データベース", "デー"));
        foreach (var c in new[] { StringComparer.CurrentCultureIgnoreCase, StringComparer.InvariantCultureIgnoreCase, StringComparer.CurrentCulture }) L(string.Join(",", new[] { "アb", "あ", "ア", "アB", "ab", "イ", "い", "ｱ", "カ", "が", "ガ", "カード", "カイト", "サーバー", "さくら", "サクラ", "Ａb", "aC" }.OrderBy(x => x, c)));
        L("" + new[] { "アb", "アB", "あb" }.Distinct(StringComparer.CurrentCultureIgnoreCase).Count());
        """)]
    [InlineData("rel", """
        foreach (var s in new[] { "café?d=50%&x=1", "x?q=J%20D%2DE", "search?q=100%&x=%41", "a%2Fb%3Fc%23d%25e%C3%A9", "a%", "%", "%4", "%zz", "%C3", "%00%7f", "a%5Cb%26%2B" }) M(() => "" + new Uri(s, UriKind.Relative)); var f = new Uri("ftp://h/a?b=1#c"); L(f.Query + f.AbsolutePath + f + f.Fragment + f.PathAndQuery);
        """)]
    [InlineData("r", """
        M(() => 5.ToString("R") + (-5).ToString("r") + 5.10m.ToString("R") + 7L.ToString("R") + ((byte)3).ToString("R") + 9UL.ToString("r") + ((Int128)5).ToString("R") + ((UInt128)5).ToString("r")); M(() => "" + (Half)2.5 + (Half)(-0.1) + ((Half)6e-8).ToString("r") + ((Half)6e-8).ToString("g") + ((Half)6e-8).ToString("R") + ((Half)6e-8) + (Half)60000 + ((Half)2.5).ToString(CultureInfo.InvariantCulture));
        """)]
    [InlineData("pe", """
        M(() => { var x = DateTimeOffset.ParseExact("23:30 +14:00", "HH:mm zzz", null); return (x.Date == DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(14)).Date) + x.ToString("HH:mm zzz"); }); M(() => { var x = DateTimeOffset.ParseExact("01:30 -11:00", "HH:mm zzz", null); return "" + (x.Date == DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-11)).Date); }); foreach (var (t, f) in new[] { ("2026-01-05 PM", "yyyy-MM-dd tt"), ("2026-01-05 AM", "yyyy-MM-dd tt"), ("13:05 (1:05 PM)", "HH:mm (h:mm tt)"), ("01:05 (1:05 PM)", "HH:mm (h:mm tt)"), ("12:05 (12:05 AM)", "HH:mm (h:mm tt)"), ("5 PM", "h tt"), ("12 AM", "hh tt"), ("17 PM", "HH tt"), ("5 PM", "H tt"), ("0 h", "h 'h'"), ("01 02", "dd dd"), ("Mon 6 1", "ddd d M"), ("26 2025", "yy yyyy"), ("AM P", "tt t") }) M(() => t + DateTime.ParseExact(t, f, CultureInfo.InvariantCulture).ToString("HH:mm")); M(() => "" + TimeOnly.ParseExact("PM", "tt", CultureInfo.InvariantCulture));

        M(() => "" + DateOnly.ParseExact("01 02 2020 1", "dd dd yyyy M", CultureInfo.InvariantCulture)); M(() => "" + TimeOnly.ParseExact("1 2", "h H", CultureInfo.InvariantCulture));
        """)]
    [InlineData("conv", """
        foreach (var (s, b) in new[] { ("+17", 16), ("+0x1F", 16), ("0x", 16), (" 11", 10), ("11 ", 10), ("5.", 10), ("777777777777x", 16), ("", 10), ("", 16), ("-5", 10), ("-5", 16), ("+", 10), ("--5", 10) , ("-2147483648", 10), ("FFFFFFFF", 16), ("12", 2), ("2", 2), ("+-5", 10), ("-0", 10), ("1", 3), ("18446744073709551616", 10) }) { M(() => s + b + " " + Convert.ToInt32(s, b)); M(() => "L" + Convert.ToInt64(s, b)); M(() => "U" + Convert.ToUInt64(s, b)); M(() => "u" + Convert.ToUInt32(s, b)); M(() => "s" + Convert.ToInt16(s, b)); if (!s.Contains('-') && s.Length < 15) M(() => "b" + Convert.ToByte(s, b)); }
        """)]
    [InlineData("lock", """
        var g = new System.Threading.Lock(); var n = 0; lock (g) { n++; } using (g.EnterScope()) { n++; L("" + g.IsHeldByCurrentThread); } g.Enter(); g.Exit(); L("" + n + g.IsHeldByCurrentThread + g.TryEnter()); M(() => { new System.Threading.Lock().Exit(); return ""; }); L("" + new Ctr().Inc());
        """)]
    [InlineData("held poly", """
        object ob = new Bc(); L(JsonSerializer.Serialize(ob) + JsonSerializer.Serialize<object>(new Ba()) + JsonSerializer.Serialize(new Dictionary<string, object> { ["x"] = new Bc(), ["l"] = new List<Ba> { new Bc() } })); L("" + Enum.Parse<Uf>("A, Top") + Enum.Parse<Uf>("Top") + Enum.Parse<Uf>("5")); M(() => "" + ((Sh)(object)new Zz()).R); M(() => "" + (int)(object)new Zz());
        """)]
    public void What_random_values_found_run_as_in_dotnet(string name, string body) => SameElsewhere(name, What_random_values_foundTypes, body);

    // What programs written as people write them did otherwise: payloads held as object, flags of a long, lists seen as an ICollection, tasks of which one is cancelled.
    private const string What_ordinary_code_doesTypes = """
        public interface IShape { double Area(); } public record Sq(double S) : IShape { public double Area() => S * S; } public class Ci : IShape { public double Area() => 3; public override string ToString() => "circle"; } public class Pl : IShape { public double Area() => 0; }
        [Flags] public enum Perm : long { None = 0, Read = 1, Write = 2, Far = 1L << 40 } [Flags] public enum Up : uint { A = 1, B = 2, Top = 0x80000000 } [Flags] public enum Ul : ulong { A = 1, Top = 1UL << 63 } [Flags] public enum Sm : byte { X = 1, Y = 2 } public enum Pe : long { A = 1, B = 1L << 40 }
        public class Dto { public int Id { get; set; } public ICollection<string> Tags { get; set; } = new List<string>(); public IList<int> Ns { get; set; } = new List<int>(); } public class G<T> { public class N { } } public record Bag<T>(List<G<T>.N> L); public record Pt(int X);
        """;

    [Theory]
    [InlineData("sort range", """
        var l = new List<int> { 5, 4, 3, 2, 1 }; l.Sort(1, 3, Comparer<int>.Default); L(string.Join(" ", l)); M(() => { l.Sort(0, 9, null); return "no exception"; }); M(() => { l.Sort(-1, 2, null); return ""; }); l.Sort(0, 5, null); L(string.Join(" ", l)); var d = new List<double> { 3, double.NaN, 1, 2, double.NaN }; d.Sort(1, 4, null); L(string.Join(" ", d)); var s = new List<string> { "b", "a", "C", "B" }; s.Sort(0, 3, StringComparer.OrdinalIgnoreCase); L(string.Join(" ", s)); M(() => { foreach (var x in l) l.Sort(0, 1, null); return ""; });
        """)]
    [InlineData("flags", """
        var p = Perm.Read | Perm.Write; L($"{p} {Perm.Read} {p & ~Perm.Read & ~Perm.Write} {p | Perm.Far} {(Perm)8} {(Perm)9} {p:D} {p:G}"); L(p.ToString() + (Up.A | Up.Top) + Up.Top + (Up.A | Up.B) + (Up)12 + (Ul.A | Ul.Top) + (Sm.X | Sm.Y) + (Sm)4 + (Sm)0 + (Up)0); L($"{Pe.B} {Pe.B:D} {(Pe)7} {Up.Top:D} {(long)Perm.Far}"); object ho = p; L($"{ho}" + ho.Equals(Perm.Read | Perm.Write));
        """)]
    [InlineData("payload", """
        var body = new Dictionary<string, object?> { ["name"] = "x", ["ids"] = new[] { 1, 2 }, ["l"] = new List<string> { "a" }, ["an"] = new { X = 1, Y = new { Z = 2m } }, ["d"] = new Dictionary<string, object> { ["q"] = new List<object> { 1, "b", new List<object>() } }, ["n"] = null, ["dt"] = new List<Dto> { new Dto { Id = 3 } }, ["h"] = new HashSet<int> { 4 }, ["b"] = new byte[] { 1, 2 }, ["x"] = new object[] { 1, new[] { 2.5 } }, ["q"] = new[] { 1, 2, 3 }.Where(x => x > 1), ["r"] = (IReadOnlyList<Pt>)new List<Pt> { new(1) }, ["e"] = Array.Empty<long>() }; L(JsonSerializer.Serialize(body)); L(JsonSerializer.Serialize<object>(new[] { 1 }) + JsonSerializer.Serialize(new { A = (object)new List<int> { 1 } }));
        """)]
    [InlineData("held text", """
        object v = new[] { 1 }; L($"{v}" + v.GetType().Name); v = new List<int>(); L($"{v}" + v + v.GetType().Name + v.Equals(v) + v.Equals(new List<int>())); v = new Dictionary<string, int[]>(); L($"{v} {v.GetType().Name}"); v = new HashSet<Pt>(); L($"{v}"); v = new int[2][]; L($"{v} {v.GetType().Name}"); v = new { A = 1 }; L($"{v}" + v.Equals(new { A = 1 })); v = new List<int[]>(); L(v.GetType().Name + v);
        """)]
    [InlineData("tests of held", """
        string F(object? o) => o switch { null => "null", string s => "s" + s, int i => "i" + i, List<object> l => "[" + string.Join(",", l.Select(F)) + "]", Dictionary<string, object> d => "{" + string.Join(",", d.Select(k => k.Key + ":" + F(k.Value))) + "}", string[] a => "a" + a.Length, IEnumerable<int> e => "e" + e.Sum(), IDictionary<string, int> m => "m" + m.Count, Pt p => "p" + p.X, _ => "?" }; L(F(new List<object> { 1, "x", null!, new Dictionary<string, object> { ["k"] = new[] { "q" } } }) + F(new[] { 1, 2 }) + F(new List<int> { 4 }) + F(new HashSet<int> { 5 }) + F(new Dictionary<string, int> { ["a"] = 1 }) + F(new Pt(2)) + F(new { A = 1 }) + F(2.5) + F(new List<string>())); object o1 = new List<int> { 1 }; L("" + (o1 is List<int>) + (o1 is int[]) + (o1 is IList<int> { Count: 1 }) + (o1 is IReadOnlyCollection<string>) + (o1 as List<int>)!.Count + ((List<int>)o1)[0]); M(() => ((int[])o1).Length + "");
        """)]
    [InlineData("whenall", """
        async Task Cancelled() { await Task.Delay(1); throw new OperationCanceledException(); } async Task Fails() { await Task.Delay(50); throw new InvalidOperationException("save failed"); } var all = Task.WhenAll(Cancelled(), Fails()); try { await all; } catch (OperationCanceledException) { L("cancelled"); } catch (Exception e) { L(e.Message); } L(all.IsFaulted + "" + all.IsCanceled + all.Exception!.InnerExceptions.Count); var again = Task.WhenAll(all, Task.FromException(new OperationCanceledException("fe"))); try { await again; } catch (Exception e) { L(e.Message); } L("" + again.IsCanceled + again.Exception?.InnerExceptions.Count); async Task<int> Ci() { await Task.Delay(1); throw new OperationCanceledException(); } async Task<int> Fi(string s, int ms) { await Task.Delay(ms); throw new Exception(s); } var t = Task.WhenAll(Ci(), Fi("a", 80), Fi("b", 5)); try { await t; } catch (Exception e) { L(e.Message); } L("" + t.IsFaulted + string.Join(",", t.Exception!.InnerExceptions.Select(e => e.Message))); var c = Task.WhenAll(Ci(), Ci()); try { await c; } catch (Exception e) { L(e.GetType().Name); } L("" + c.IsCanceled + (c.Exception == null)); async Task<int> Now(bool f) { if (f) throw new Exception("now"); throw new OperationCanceledException(); } var n = Task.WhenAll(Now(false), Now(true)); try { await n; } catch (Exception e) { L(e.Message); } L("" + n.IsFaulted); var fe = Task.WhenAll(Task.FromException(new OperationCanceledException("fx"))); try { await fe; } catch (Exception e) { L(e.Message); } L("" + fe.IsFaulted + fe.IsCanceled);
        """)]
    [InlineData("order", """
        async Task F(string s, int ms) { await Task.Delay(ms); throw new Exception(s); } var all = Task.WhenAll(F("a", 1500), F("b", 500), F("c", 1)); try { await all; } catch (Exception e) { L(e.Message); } L(string.Join(",", all.Exception!.InnerExceptions.Select(e => e.Message)));
        """)]
    [InlineData("base", """
        Exception e = new AggregateException("multi", new Exception("a"), new Exception("b")); L(e.GetBaseException().Message); e = new Exception("o", new AggregateException("one", new Exception("a", new Exception("in")))); L(e.GetBaseException().Message);
        """)]
    [InlineData("nested", """
        L(new G<int>.N() + "" + new Bag<string>(new()) + new Bag<int>(null!)); object ho = new G<Pt>.N(); L($"{ho}" + (ho is G<Pt>.N) + (ho is G<int>.N));
        """)]
    [InlineData("colls", """
        IList<int> l = new List<int>(); l.Add(1); l.Add(2); l.Insert(0, 7); l.RemoveAt(1); L(l.Count + string.Join(",", l) + l.Contains(7) + l.IndexOf(2) + l.Remove(9) + l.Remove(7) + l[^1] + l[0]); ICollection<string> c = new HashSet<string>(); c.Add("a"); c.Add("a"); L("" + c.Count + c.Contains("a") + c.Remove("b") + c.Remove("a") + c.Count); c.Clear(); IList<int> a = new[] { 1, 2 }; L("" + a.Contains(2) + a.IndexOf(3)); M(() => { a.Add(1); return ""; }); M(() => { a.Clear(); return ""; }); M(() => { a.RemoveAt(0); return ""; }); M(() => "" + a.Remove(1)); M(() => { a.Insert(0, 1); return ""; }); IList<int>? z = null; M(() => { z!.Add(1); return ""; }); z?.Add(1); M(() => { l.Insert(9, 1); return ""; }); M(() => { l.RemoveAt(9); return ""; }); M(() => { foreach (var x in l) l.Add(1); return ""; });
        """)]
    [InlineData("colls made", """
        var d = JsonSerializer.Deserialize<Dto>("{\"Id\":1,\"Tags\":[\"x\"],\"Ns\":[1,2]}")!; object cl = new[] { 1 }.Clone(); L(cl.GetType().Name + (cl is int[]) + ((int[])new[] { 4 }.Clone())[0] + (new[] { 5 }.Clone() as int[])![0]); d.Tags.Add("y"); d.Ns.Add(3); L(string.Join(",", d.Tags) + string.Join(",", d.Ns)); var e = new Dto(); e.Tags.Add("q"); e.Ns?.Add(4); L(e.Tags.Count + "" + e.Ns!.Count); var src = new[] { 3, 1, 2 }; IList<int>[] all = [src.ToList(), src.Where(x => x > 1).ToList(), new List<int>(src), [1, 2], new List<int> { 5 }, new List<int>(4), src.ToList().GetRange(0, 1), src.ToList().FindAll(x => x > 1), src.ToList().ConvertAll(x => x * 2), JsonSerializer.Deserialize<List<int>>("[1]")!, JsonSerializer.Deserialize<IList<int>>("[1]")!, src.Chunk(2).Select(x => x.ToList()).First(), src.GroupBy(x => x % 2).ToDictionary(g => g.Key, g => g.ToList())[1], src.Order().ToList(), new List<int>(src).Slice(1, 1), Enumerable.Range(1, 2).ToList(), Enumerable.Repeat(1, 2).ToList()]; foreach (var x in all) { x.Add(9); x.Remove(1); L(string.Join(",", x)); } IList<string> sp = "a b".Split(' ').ToList(); sp.Add("c"); L("" + sp.Count); ICollection<Pt> ps = [new(1), new(2)]; L("" + ps.Contains(new Pt(2)) + ps.Remove(new Pt(1)) + ps.Count);
        """)]
    [InlineData("iface text", """
        IShape s = new Sq(2); L($"{s}" + s.ToString() + s); s = new Ci(); L($"{s}" + s.ToString()); s = new Pl(); L($"{s}"); L(string.Join(",", new List<IShape> { new Sq(1), new Ci() })); IShape? nn = null; L($"{nn}|" + nn); M(() => nn!.ToString()!);
        """)]
    [InlineData("regex", """
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches("aaabccd", @"(.)\1*")) L(m.Value + m.Groups[1].Value); L(System.Text.RegularExpressions.Regex.Replace("aabbcd", @"(.)\1+", "<$1>"));
        """)]
    [InlineData("messages", """
        M(() => throw new System.Diagnostics.UnreachableException()); M(() => throw new IOException()); M(() => throw new InvalidDataException()); M(() => throw new EndOfStreamException()); try { throw new System.Diagnostics.UnreachableException(); } catch (Exception e) { L(e.GetType().Name); }
        """)]
    [InlineData("last", """
        IReadOnlyList<int> l = new List<int> { 1, 2, 3 }; L("" + l[^1] + l[^3]); M(() => "" + l[^4]); l = new[] { 1 }; M(() => "" + l[^2]);
        """)]
    public void What_ordinary_code_does_run_as_in_dotnet(string name, string body) => SameElsewhere(name, What_ordinary_code_doesTypes, body);

    // What a library makes of a generic class that implements an interface, given back to an app that only has the interface.
    private const string Generics_made_by_a_libraryTypes = """
        public interface IBox { string Show(); } public class Box<T>(T v) : IBox { public string Show() => "B" + v; public IBox Wrap() => new Box<List<T>>([v]); } public static class Fac { public static IBox Of<T>(T x) => new Box<T>(x); }
        [ClientOnly] public static partial class D { public static IBox Make<T>(T x) where T : notnull => new Box<T>(x); public static IBox Five() => Make(5); public static IBox Six() => Fac.Of(6m); }
        """;

    [Theory]
    [InlineData("other class makes", """
        var s = ""; foreach (var b in new List<IBox> { new Box<string>("a"), D.Five(), D.Six() }) s += b.Show(); L(s);
        """)]
    [InlineData("only other", """
        L(D.Five().Show() + D.Six().Show());
        """)]
    public void Generics_made_by_a_library_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Generics_made_by_a_libraryTypes, body);

    // What an audit found wrong: hidden state of a library's class, enums of a long, read-only lists, pairs, addresses, ranges sorted.
    private const string What_was_held_or_changedTypes = """
        public class Counter { int _n = 10; public int Next() => ++_n; } public class Bag { List<string> _l = new(); public void Add(string s) => _l.Add(s); public string All() => string.Join(",", _l); } public class Cc { int _n; public Cc() { _n = 5; } public int Get() => _n; } public class Node { public string Name { get; set; } = "n"; int _seen = 3; internal int Seen() => ++_seen; }
        public abstract class Rule { protected virtual string Message => "invalid"; internal virtual int Weight => 1; public abstract bool Ok(string s); public string? Check(string s) => Ok(s) ? null : Message + Weight; } public class Required : Rule { public override bool Ok(string s) => s.Length > 0; } public class Max(int n) : Rule { public override bool Ok(string s) => s.Length <= n; protected override string Message => "max " + n; }
        [ClientOnly] public static partial class A { public static int N(Counter c) => c.Next(); public static string B(Bag b) { b.Add("x"); b.Add("y"); return b.All(); } public static int C(Cc c) => c.Get(); public static string Nd(Node n) => n.Name + n.Seen(); }
        [ClientOnly] public static partial class Forms { public static string Test(Rule r, string s) => r.Check(s) ?? "fine"; }
        [Flags] public enum P : long { None, Read = 1, Big = 1L << 40 } [Flags] public enum U : ulong { None, A = 1, Z = 1UL << 63 } public class Hp { public P X { get; set; } = 0; public P Y { get; set; } }
        public class Mine : Rule { public override bool Ok(string s) => false; } public class Mine2 : Rule { protected override string Message => "m2"; public override bool Ok(string s) => false; }
        public record Rr(int A);
        """;

    [Theory]
    [InlineData("private", """
        L("" + A.N(new Counter()) + A.B(new Bag()) + A.C(new Cc()));
        """)]
    [InlineData("private json", """
        var n = JsonSerializer.Deserialize<Node>("{\"Name\":\"q\"}")!; L(A.Nd(n)); L(A.Nd(new Node { Name = "z" }));
        """)]
    [InlineData("rules", """
        L(Forms.Test(new Required(), "") + Forms.Test(new Max(1), "ab") + Forms.Test(new Max(5), "ab"));
        """)]
    [InlineData("rules mine", """
        L(Forms.Test(new Mine(), "") + Forms.Test(new Mine2(), ""));
        """)]
    [InlineData("lenum", """
        P p = P.Read; L("" + ((p & P.Big) != 0) + ((p & P.Read) != 0) + (p == 0) + (p is 0) + (p == P.None)); P q = 0; L("" + q + (q == 0) + new Hp().X + new Hp().Y); var b = P.Big | P.Read; L("" + (int)b + "," + (byte)b + "," + (uint)b + "," + (long)b); p = 0; L("" + p + (U)0 + (P)5 + (P)0L); U u = U.Z | U.A; L("" + ((u & U.Z) != 0) + (int)u + "," + (ulong)u + (u is 0 or U.A)); P Fn(P x = 0) => x; L("" + Fn() + (Fn() == 0)); var arr = new P[2]; L("" + (arr[0] == 0) + arr[1]); L("" + (p switch { 0 => "zero", _ => "other" })); const P cp = 0; L("" + cp + (0 == p) + (true ? 0 : p));
        """)]
    [InlineData("lenum held", """
        var d = new Dictionary<string, object> { ["a"] = P.Big, ["b"] = U.Z }; L(JsonSerializer.Serialize(d)); object o1 = P.Read; L(o1 + "" + o1.Equals(P.Read) + (o1 is P.Read) + (o1 is P x ? x : P.None));
        """)]
    [InlineData("asro", """
        var l = new List<int> { 1 }; IList<int> r = l.AsReadOnly(); ICollection<int> c = l.AsReadOnly(); M(() => { r.Add(2); return ""; }); M(() => { r.Clear(); return ""; }); M(() => { r.Insert(0, 5); return ""; }); M(() => "" + r.Remove(1)); M(() => { r.RemoveAt(0); return ""; }); M(() => { r[0] = 5; return ""; }); M(() => { c.Add(5); return ""; }); L("" + l.Count + r[0] + r.Count + r.IndexOf(1) + r.Contains(1) + c.Contains(3)); l.Add(9); L(string.Join(",", r) + c.Count);
        """)]
    [InlineData("uri", """
        foreach (var s in new[] { "a%20b", "x?q=a%26b%20c", "é%20b", "a%2Db", "a%41", "a%20%41", "a%zz", "a%C3%A9", "a%", "a%25b", "a%20b%2F", "a%7Eb", "%5B%5D", "a%22b", "a%3Cb", "a#%20" }) L(new Uri(s, UriKind.Relative) + "");
        """)]
    [InlineData("kvp", """
        var dict = new Dictionary<string,int> { ["a"] = 3 }; L(JsonSerializer.Serialize(new Dictionary<string, object> { ["top"] = dict.MaxBy(x => x.Value) })); L(JsonSerializer.Serialize(dict.First())); object hk = dict.First(); L(JsonSerializer.Serialize(hk, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        """)]
    [InlineData("payload", """
        var rows = new[] { new Node { Name = "b" }, new Node { Name = "a" } }; var d = new Dictionary<string,int> { ["k"] = 1 }; string S(object o) => JsonSerializer.Serialize(new Dictionary<string, object> { ["v"] = o }); M(() => S(rows.OrderBy(r => r.Name))); M(() => S(d.Keys)); M(() => S(d.Values)); M(() => S(new List<int> { 1 }.AsReadOnly())); M(() => S(new Queue<int>([1, 2]))); M(() => S(d.ToList())); M(() => S(rows.GroupBy(r => r.Name).First())); M(() => S(rows.OrderBy(r => r.Name).ThenBy(r => r.Name).Take(1)));
        """)]
    [InlineData("idict", """
        IDictionary<string,int> d = new Dictionary<string,int> { ["a"] = 1 }; L("" + d.Keys.Contains("a") + d.Values.Contains(1) + d.Keys.Contains("z")); d.Add(new KeyValuePair<string,int>("b", 2)); L(string.Join(",", d)); M(() => { d.Keys.Add("q"); return ""; }); M(() => { d.Values.Clear(); return ""; }); d.Clear(); L("" + d.Count);
        """)]
    [InlineData("addrange", """
        var lo = new List<object>(); lo.AddRange(new List<Node> { new() }); L("" + lo[0]); IEnumerable<object> b = new List<Rr> { new(1) }; L("" + b.First());
        """)]
    [InlineData("arrsort", """
        int[] a = [5, 4, 3, 2, 1]; Array.Sort(a, 1, 3); L(string.Join(",", a)); Array.Reverse(a, 0, 2); L(string.Join(",", a)); M(() => { Array.Sort(a, 3, 9); return ""; });
        """)]
    public void What_was_held_or_changed_run_as_in_dotnet(string name, string body) => SameElsewhere(name, What_was_held_or_changedTypes, body);

    // What an audit found refused that .NET's code often has: collections as interfaces in records, formats known at run time, Convert of an object, paths.
    private const string Everyday_forms_addedTypes = """
        public record State(int Count, IReadOnlyList<string> Log); public record Dd(IReadOnlyDictionary<string,int> M, IEnumerable<int> E, ICollection<int> C, IList<string>? L); public class Own : IReadOnlyList<int> { public int Id; public int Count => 1; public int this[int i] => Id; public IEnumerator<int> GetEnumerator() { yield return Id; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); public override bool Equals(object? o) => o is Own x && x.Id == Id; public override int GetHashCode() => Id; }
        public abstract record Shape { public abstract double Area { get; } public virtual string Name => "s"; } public record Sq(double W) : Shape { public override double Area => W * W; } public record Ci(double R) : Shape { public override double Area => R; public override string Name => "c"; }
        public static class St { public static async IAsyncEnumerable<int> Nums([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default) { for (var i = 0; i < 4; i++) { ct.ThrowIfCancellationRequested(); await Task.Delay(1, ct); yield return i; } } }
        """;

    [Theory]
    [InlineData("eq", """
        var a = new State(1, ["x"]); var b = a with { Count = 2 }; var c = b with { Count = 1 }; L("" + (a != b) + (a == c) + a.Equals(c) + new HashSet<State> { a, c, b }.Count + (a == new State(1, ["x"])) + (a.GetHashCode() == c.GetHashCode())); L("" + object.Equals(a.Log, c.Log) + a.Log.Equals(c.Log) + a.Log.Equals(b.Log));
        """)]
    [InlineData("eq2", """
        var e = "ab"; IReadOnlyDictionary<string,int> m = new Dictionary<string,int>(); IEnumerable<int> q = new[] { 1 }.Where(x => x > 0); var a = new Dd(m, q, [1], null); L("" + (a == new Dd(m, q, a.C, null)) + (a == new Dd(m, q, [1], null)) + (a == a with { L = [] }) + (a with { E = [] } == a with { E = [] }));
        """)]
    [InlineData("fmt", """
        var out_ = ""; foreach (var f in new[] { "N0", "N2", "F1", "P1", "0.00", "#,##0.0", "E2", "G", "", "G3", "D4", "X", "x4", "e", "n4", "0;(0);-", "R" }) { var g = f; M(() => 1234.567.ToString(g)); M(() => (-1234.5m).ToString(g)); M(() => 42.ToString(g)); M(() => 42L.ToString(g, CultureInfo.InvariantCulture)); M(() => (-0.5).ToString(g)); M(() => string.Create(CultureInfo.InvariantCulture, $"{1.5m:0.0}")); }
        """)]
    [InlineData("fmt2", """
        int digits = 3; double d = 2.5; decimal p = 9.999m; L(d.ToString("N" + digits) + " " + d.ToString($"F{digits}")); int? n = 5; string? nul = null; L(n?.ToString("D" + digits) + d.ToString(nul) + p.ToString(nul, CultureInfo.InvariantCulture)); M(() => d.ToString("Q" + digits)); M(() => d.ToString("D" + digits));
        """)]
    [InlineData("rec text", """
        L("" + new Sq(2) + new Ci(1)); Shape s = new Sq(3); L(s.ToString()!);
        """)]
    [InlineData("async", """
        var s = ""; await foreach (var x in St.Nums().ConfigureAwait(false)) s += x; L(s); await foreach (var x in St.Nums().WithCancellation(CancellationToken.None)) s += x; L(s); var cts = new CancellationTokenSource(); try { await foreach (var x in St.Nums().WithCancellation(cts.Token)) { s += x; if (x == 1) cts.Cancel(); } } catch (OperationCanceledException) { s += "!"; } L(s); await foreach (var x in St.Nums().WithCancellation(default).ConfigureAwait(false)) s += x; L(s);
        """)]
    [InlineData("convo", """
        object a = 5, b = 2.5, c = "7", d = true, e = 3m; L(Convert.ToString(a, CultureInfo.InvariantCulture) + Convert.ToString(b, CultureInfo.InvariantCulture) + Convert.ToInt32(a) + Convert.ToInt32(b) + Convert.ToInt32(c) + Convert.ToInt32(d) + Convert.ToDecimal(b) + Convert.ToDecimal(e) + Convert.ToDouble(a) + Convert.ToBoolean(a)); object n = null!; L(Convert.ToString(n) + Convert.ToInt32(n) + Convert.ToString(e) + Convert.ToString(new DateTime(2020, 1, 2), CultureInfo.InvariantCulture) + Convert.ToInt64((object)3.5m) + Convert.ToByte((object)"12")); M(() => "" + Convert.ToInt32((object)"x")); M(() => "" + Convert.ToInt32((object)1e20)); M(() => "" + Convert.ToInt32((object)new State(1, []))); M(() => "" + Convert.ToInt32((object)DayOfWeek.Friday) + Convert.ToString((object)DayOfWeek.Friday) + Convert.ToDouble((object)DayOfWeek.Monday) + Convert.ToInt32((object)'a')); M(() => "" + Convert.ToDouble((object)'a')); M(() => "" + Convert.ToInt32((object)DateTime.MinValue)); M(() => "" + Convert.ToInt32((object)Guid.Empty));
        """)]
    [InlineData("listpat", """
        IReadOnlyList<int> l = [1, 2]; L(l is [] ? "none" : l is [var one] ? "one" + one : l is [1, .. ] ? "first" : "x"); IList<int> k = [3]; L(l switch { [_, var y] => "y" + y, _ => "" } + (k is [3])); IReadOnlyList<int>? nu = null; L("" + (nu is []) + (nu is not [_, ..]));
        """)]
    [InlineData("small", """
        L(Path.GetExtension("a/b.tar.gz") + Path.GetFileName("a/b.txt") + Path.GetFileNameWithoutExtension("a/b.txt") + "|" + Path.GetExtension("a") + Path.ChangeExtension("a/b.x", "png") + Path.ChangeExtension("a.b/c", null) + Path.HasExtension("a.") + Path.GetFileName("a/") + Path.GetFileNameWithoutExtension(".x") + Nullable.Compare<int>(1, null) + Nullable.Equals<int>(1, 1)); L(DateTime.ParseExact("2024-01-02", new[] { "dd/MM/yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None).ToString("s")); L("" + DateOnly.TryParseExact("3/4/24", ["d/M/yyyy", "d/M/yy"], out var dd) + dd.ToString("O") + TimeOnly.TryParseExact("x", ["HH:mm"], out _)); M(() => "" + DateTime.ParseExact("q", ["yyyy", "MM"], null, DateTimeStyles.None));
        """)]
    public void Everyday_forms_added_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Everyday_forms_addedTypes, body);

    // Lists seen as interfaces and through AsReadOnly, list patterns on them, a stream's token.
    private const string Collections_as_interfacesTypes = """
        public record St(int N, IReadOnlyList<string> Log); public record Ar(int[] A); public record Li(List<int> A);
        public abstract record Shape { public abstract double Area { get; } public virtual string Name => "s"; public int Z { get; init; } } public record Sq(double W) : Shape { public override double Area => W * W; public int Q => 1; } public record Sq2(double W) : Sq(W) { public override double Area => 7; public override string Name => "n2"; }
        public class No1 { public string Name { get; set; } = "n"; }
        public record Rr1(int A);
        """;

    [Theory]
    [InlineData("arr empty", """
        int[] a = [], b = []; L("" + (a == b) + a.Equals(b) + (new Ar([]) == new Ar([])) + (new Ar([1]) == new Ar([1])) + (new Ar(Array.Empty<int>()) == new Ar([])) + (new Ar(new[] { 1 }.Where(x => x > 1).ToArray()) == new Ar([])) + (new Li([]) == new Li([])));
        """)]
    [InlineData("arr empty hash", """
        L("" + (new Ar([]).GetHashCode() == new Ar([]).GetHashCode()) + new HashSet<Ar> { new([]), new([]) }.Count);
        """)]
    [InlineData("add1", """
        var lo = new List<object>(); lo.AddRange(new List<No1> { new() }); L("" + lo[0]);
        """)]
    [InlineData("ro grow", """
        var l = new List<int> { 1, 2 }; var r = l.AsReadOnly(); IList<int> i = r; ICollection<int> c = r; l.Add(3);
        L(r.Count + " " + r[2] + " " + string.Join(",", r) + r.Contains(3) + r.IndexOf(2) + r.Any() + r.Sum() + i.Count + c.Contains(9) + string.Join("|", r.Select(x => x * 2)) + string.Join("|", r.OrderByDescending(x => x)) + r.Last() + r[^1]);
        M(() => { i.Add(1); return ""; }); M(() => { i[0] = 1; return ""; }); M(() => { c.Remove(77); return ""; }); M(() => { i.RemoveAt(0); return ""; }); M(() => { i.Insert(0, 1); return ""; }); M(() => { c.Clear(); return ""; }); M(() => "" + r[9]);
        foreach (var x in r) L("" + x); L("" + (r is IReadOnlyList<int>) + l.Count); int[] a = [.. r]; L("" + a.Length); var copy = r.ToList(); copy.Add(4); L(copy.Count + " " + l.Count); L(JsonSerializer.Serialize(r));
        M(() => { foreach (var x in r) l.Add(x); return ""; });
        """)]
    [InlineData("pat", """
        IReadOnlyList<int> a = [1, 2, 3]; IList<string> b = new List<string> { "x", "y" }; IReadOnlyList<int> e = [];
        L(a is [1, .., var z] ? "" + z : "-"); L(b is [_, "y"] ? "ok" : "-"); L(e switch { [] => "none", [var w] => "one" + w, _ => "many" }); L(a switch { [] => "none", [var w] => "one" + w, _ => "many" });
        """)]
    [InlineData("rec iface", """
        var x = new List<string> { "a" }; var p = new St(1, x); var q = p with { }; var s = new St(1, ["a"]);
        L("" + (p == q) + (p == s) + (new St(1, []) == new St(1, [])) + p.Equals(q) + (p.GetHashCode() == q.GetHashCode()) + new HashSet<St> { p, q, s }.Count + new[] { p, q, s }.Distinct().Count()); IReadOnlyList<string> i1 = x, i2 = x; L("" + (i1 == i2) + (i1 == p.Log) + (i1 != s.Log));
        """)]
    [InlineData("iter tok", """
        var cts = new CancellationTokenSource(); var s = ""; try { await foreach (var x in Tk(3).WithCancellation(cts.Token).ConfigureAwait(false)) { s += x; if (x == 1) cts.Cancel(); } } catch (OperationCanceledException) { s += "!"; } L(s);
        await foreach (var x in Tk(2).ConfigureAwait(false)) L("" + x);
        static async IAsyncEnumerable<int> Tk(int n, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default) { for (var i = 0; i < n; i++) { ct.ThrowIfCancellationRequested(); await Task.Delay(1, ct); yield return i; } }
        """)]
    public void Collections_as_interfaces_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Collections_as_interfacesTypes, body);

    // Enums of a long or ulong everywhere, numbers in formats known at run time, queues and keys as JSON.
    private const string Enums_of_a_longTypes = """
        public enum Big : ulong { A = 1, B = 2, Top = 0x8000000000000000 } public enum Neg : long { Z = 0, M = -5 } public record Hb(Big B, Neg? N);
        """;

    [Theory]
    [InlineData("big", """
        Big a = 0, b = Big.Top; Neg? n = null; Big[] arr = new Big[2]; L("" + (a == 0) + (arr[1] == 0) + (b == Big.Top) + (long)Neg.M + (int)Neg.M + (byte)Big.B + (ulong)b + (Big)2 + (Neg)(-5L) + (n ?? 0) + (a | Big.B) + (b & Big.Top) + b.HasFlag(Big.A) + default(Big));
        L(a switch { 0 => "zero", Big.A => "a", _ => "else" }); L("" + (Neg.M < 0) + (Neg.M is Neg.M) + (int)Big.B * 2 + ((long)Neg.M + 1)); L(JsonSerializer.Serialize(new Hb(b, Neg.M)) + JsonSerializer.Serialize(new { a, b }) + JsonSerializer.Serialize((object)b));
        var d = new Dictionary<Big, int> { [Big.A] = 1, [0] = 2 }; L("" + d[0] + d[Big.A] + d.ContainsKey(Big.B)); double w = (double)Neg.M; decimal m = (decimal)Big.B; L("" + w + m + (Neg)w + (Big)3.0); object ob = Neg.M; L("" + ob + (Neg)ob + (ob is Neg)); L("" + F() + F(Big.B)); static Big F(Big q = 0) => q; char ch = (char)Big.B; L("" + (int)ch + (Big)'a'); DayOfWeek dw = (DayOfWeek)Big.B; L("" + dw + (Big)dw);
        """)]
    [InlineData("bigread", """
        L("" + JsonSerializer.Deserialize<Hb>("{\"B\":9223372036854775808,\"N\":-5}") + JsonSerializer.Deserialize<Big[]>("[1,2]")!.Length + JsonSerializer.Deserialize<Neg>("9007199254740993")); try { L("" + JsonSerializer.Deserialize<Big>("-1")); } catch (JsonException) { L("json"); } try { L("" + JsonSerializer.Deserialize<Hb>("{\"B\":\"1\"}")); } catch (JsonException) { L("json"); } try { L("" + JsonSerializer.Deserialize<Neg>("1.5")); } catch (JsonException) { L("json"); } L(JsonSerializer.Serialize(new Dictionary<string, Big> { ["a"] = Big.Top }));
        """)]
    [InlineData("pairs", """
        var kv = new KeyValuePair<string, int>("a", 1); L(JsonSerializer.Serialize(kv) + JsonSerializer.Serialize(new Dictionary<string, int> { ["x"] = 1 }.ToList()) + JsonSerializer.Serialize(kv, new JsonSerializerOptions(JsonSerializerDefaults.Web)) + JsonSerializer.Serialize(new { kv, d = new KeyValuePair<Big, DateOnly?>(Big.A, null) }) + JsonSerializer.Serialize<object>(kv));
        """)]
    [InlineData("fmtn", """
        double[] ds = [0, -0.0, 1.5, -2.5, 1234567.891, 1e21, 1e-7, double.NaN, double.PositiveInfinity, 0.1 + 0.2]; string[] fs = ["N0", "n2", "F1", "F0", "E3", "e", "G", "G4", "g3", "P0", "P1", "R", "0.00", "#,##0.#", "0%", "X", "D2", "", "z1", "00;(00);-"];
        foreach (var f in fs) foreach (var v in ds) M(() => f + v.ToString(f) + "/" + v.ToString(f, CultureInfo.InvariantCulture) + "/" + ((float)v).ToString(f) + "/" + (v < 1e9 && v > -1e9 ? ((decimal)v).ToString(f) : ""));
        int[] iv = [0, 7, -42, int.MaxValue, int.MinValue]; string[] fi = ["N0", "D5", "d", "X", "x4", "B", "B8", "F2", "E2", "G", "G2", "P0", "C0x", "000", "R"]; foreach (var f in fi) foreach (var v in iv) { M(() => f + v.ToString(f)); M(() => f + ((long)v).ToString(f)); M(() => f + ((byte)v).ToString(f)); M(() => f + ((short)v).ToString(f)); M(() => f + ((uint)v).ToString(f)); M(() => f + ((ulong)(uint)v).ToString(f)); }
        string? nul = null; L(5.ToString(nul) + 2.5.ToString(nul, CultureInfo.InvariantCulture)); int? ni = null; L(ni?.ToString(fi[0]) + "."); ni = 4; L(ni?.ToString(fi[1]) + ".");
        """)]
    [InlineData("seqs", """
        var q = new Queue<int>(); q.Enqueue(1); q.Enqueue(2); var st = new Stack<int>(); st.Push(1); st.Push(2); var d = new Dictionary<string, int> { ["b"] = 1, ["a"] = 2 };
        L(JsonSerializer.Serialize(q) + JsonSerializer.Serialize(st) + JsonSerializer.Serialize(d.Keys) + JsonSerializer.Serialize(d.Values) + JsonSerializer.Serialize(d.OrderBy(x => x.Key)) + JsonSerializer.Serialize(new[] { "x", "yy", "z" }.GroupBy(x => x.Length)));
        L(JsonSerializer.Serialize(new { q, st, k = d.Keys, r = new List<int> { 1 }.AsReadOnly() })); object o1 = q, o2 = st, o3 = d.Keys; L(JsonSerializer.Serialize(new[] { o1, o2, o3 })); Queue<int> nq = null!; L(JsonSerializer.Serialize(nq));
        """)]
    public void Enums_of_a_long_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Enums_of_a_longTypes, body);

    // C# 14 reads 'field' in a property as its own, and a library of an older C# may have a field of that name: its code is recorded
    // with @field, which every C# reads as the name.
    [Fact]
    public void A_field_named_field_is_recorded_as_a_name()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile("""
            public class Cell { private readonly string field; public Cell(string f) { field = f; } public string Field => field; }
            """, ProjectKind.Contracts), out var output, out _);
        var recorded = output.SyntaxTrees.Where(t => t.FilePath.Contains("ClientSources")).SelectMany(t => t.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax>()).Select(l => l.Token.ValueText).Where(v => v.Length > 60).ToList();
        var code = string.Concat(recorded.Select(v =>
        {
            using var unpacked = new System.IO.StreamReader(new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(Convert.FromBase64String(v)), System.IO.Compression.CompressionMode.Decompress));
            return unpacked.ReadToEnd();
        }));
        Assert.Contains("public string Field => @field;", code);
        Assert.Contains("@field = f;", code);
    }

    // A library of a newer C# than the app's, whose code the app's may read otherwise ('field'): where a name isn't found, that's said.
    [Fact]
    public void A_library_of_a_newer_csharp_says_so()
    {
        CSharpCompilation Of(string source, string name, LanguageVersion version, params MetadataReference[] more) =>
            CSharpCompilation.Create(name, new[] { CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(version), path: name + ".cs") }, References(ProjectKind.Server).Concat(more), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        CSharpCompilation Run(CSharpCompilation c, LanguageVersion version, out System.Collections.Immutable.ImmutableArray<Diagnostic> found)
        {
            CSharpGeneratorDriver.Create(new[] { new Generator.RemoteGenerator().AsSourceGenerator() }, parseOptions: new CSharpParseOptions(version)).RunGeneratorsAndUpdateCompilation(c, out var made, out found);
            return (CSharpCompilation)made;
        }
        var library = Run(Of("using Blazor.AutoGen;\nusing Blazor.AutoGen.Browser;\npublic class Box { public int[] Get() => Nope(1); }", "Lib", LanguageVersion.CSharp12), LanguageVersion.CSharp12, out _);
        Run(Of("using Blazor.AutoGen;\nusing Blazor.AutoGen.Browser;\n[ClientOnly] public static partial class Ui { public static int R() { return new Box().Get().Length; } }", "App", LanguageVersion.CSharp11, library.ToMetadataReference()), LanguageVersion.CSharp11, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains("'Lib' is C# 12") && d.GetMessage().Contains("<LangVersion>12</LangVersion>"));
    }

    // Small katakana, ignoring case, as .NET orders them.
    private const string Small_kanaTypes = """
        public class Zz { }
        """;

    [Theory]
    [InlineData("kana", """
        foreach (var (a, b) in new[] { ("ァ", "ア"), ("ッ", "ツ"), ("ぁ", "あ"), ("ア", "あ"), ("ァ", "あ"), ("ャ", "ヤ"), ("ヶ", "ケ"), ("ㇰ", "ク"), ("ｧ", "ｱ"), ("カッ", "カツ"), ("ー", "-") }) L(a + b + string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase) + string.Compare(a, b, StringComparison.CurrentCulture) + a.Equals(b, StringComparison.CurrentCultureIgnoreCase) + string.Compare(a, b, StringComparison.InvariantCultureIgnoreCase));
        """)]
    [InlineData("kana2", """
        var l = "アァイィあぁいぃｱｧカヵガかㇰクくヮワｬﾔヤ".Select(c => c + "").Concat(["ッa", "ツB", "ッb", "ツA", "カット", "カツト", "キャ", "キヤ"]).ToList(); l.Sort(StringComparer.CurrentCultureIgnoreCase); L(string.Join("", l)); foreach (var x in l) L(x + ": " + string.Join(" ", l.Select(y => string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase)))); L("" + "キャット".Contains("ヤ", StringComparison.CurrentCultureIgnoreCase) + "キャット".IndexOf("ット", StringComparison.CurrentCultureIgnoreCase));
        """)]
    public void Small_kana_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Small_kanaTypes, body);

    // A field named field, in a library too; whether a Lock is held.
    private const string Names_and_locksTypes = """
        public class Cell { private readonly string field; public Cell(string f) { field = f; } public string Field => field; public override string ToString() => field; }
        public class Sensor { private int field = 5; string value2 = "v"; public int X { get { return field; } set { field = value * 2; } } public int Peek() => field; public string Y => value2 + field; }
        """;

    [Theory]
    [InlineData("cell", """
        L(new Cell("x").Field + "|" + new Cell("y")); var s = new Sensor(); L("" + s.X + s.Peek() + s.Y); s.X = 4; L("" + s.X + s.Peek() + s.Y);
        """)]
    public void Names_and_locks_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Names_and_locksTypes, body);

    // lock on a Lock enters it, as C# has it from 13 on. (The compiler these tests run with is C# 12's, which takes any object's monitor:
    // so .NET's answer is written here.)
    [Fact]
    public void A_lock_says_it_is_held()
    {
        if (Environment.Version.Major < 10) return;
        if (ClientOnlyTests.InNode(ClientOnlyTests.ElsewhereBundle(Head + "public class Zz { }", Head + Class("""
            var k = new Lock(); lock (k) { L("" + k.IsHeldByCurrentThread); lock (k) L("" + k.IsHeldByCurrentThread); L("" + k.IsHeldByCurrentThread); } L("" + k.IsHeldByCurrentThread); try { lock (k) throw new Exception("q"); } catch (Exception) { L("" + k.IsHeldByCurrentThread); } L("" + F(k) + k.IsHeldByCurrentThread); static bool F(Lock l) { lock (l) return l.IsHeldByCurrentThread; }
            """), false), "C") is { } text) Assert.Equal("True\nTrue\nTrue\nFalse\nFalse\nTrueFalse\n", text);
    }

    // What attacks on the last audit's fixes found: pairs read from JSON, checked casts and counting of enums of a long, held pairs and groups, identity of views.
    private const string Fixes_attackedTypes = """
        public enum Big : long { A = 1, B = 5000000000, C = -1 } public enum Perm : ulong { N = 0, X = 1 } public record Rc(IReadOnlyCollection<int> L); public class Pr { public KeyValuePair<string, int> P { get; set; } public Dictionary<string, KeyValuePair<string, DateTime>> D { get; set; } = new(); } public enum It { A, B }
        [JsonConverter(typeof(JsonStringEnumConverter))] public enum Nm : long { Y = 1 } [Flags, JsonConverter(typeof(JsonStringEnumConverter))] public enum Fl : ulong { A = 1, B = 2 } public record Rs(IReadOnlySet<int> S);
        """;

    [Theory]
    [InlineData("pair json", """
        var s = JsonSerializer.Serialize(new List<KeyValuePair<string,int>> { new("a", 1) }); var b = JsonSerializer.Deserialize<List<KeyValuePair<string,int>>>(s)!; L(b[0].Key + b[0].Value + b[0]); var p = JsonSerializer.Deserialize<KeyValuePair<string,int>>("{\"Key\":\"z\"}"); L("" + p + p.Key.Length); L("" + JsonSerializer.Deserialize<KeyValuePair<string,int>>("{}"));
        var q = new Pr { P = new("k", 2) }; q.D["x"] = new("m", new DateTime(2024, 1, 2)); var r = JsonSerializer.Deserialize<Pr>(JsonSerializer.Serialize(q))!; L("" + r.P + r.D["x"].Value.Year); L("" + JsonSerializer.Deserialize<KeyValuePair<string,int>>("{\"KEY\":\"a\",\"value\":3}", JsonSerializerOptions.Web)); L("" + JsonSerializer.Deserialize<KeyValuePair<string,int>>("{\"key\":\"a\",\"value\":3}"));
        try { L("" + JsonSerializer.Deserialize<List<KeyValuePair<string,int>>>("[{\"Key\":\"a\",\"Value\":null}]")![0]); } catch (JsonException e) { L("json " + e.GetType().Name); }
        """)]
    [InlineData("checked", """
        var b = Big.B; var c = Big.C; M(() => "" + checked((int)b)); M(() => "" + checked((ulong)c)); M(() => "" + checked((uint)c)); M(() => "" + checked((byte)c)); M(() => "" + checked((Perm)c)); M(() => "" + checked((It)c)); M(() => "" + checked((It)b)); M(() => "" + checked((int)c)); var um = ulong.MaxValue; M(() => "" + checked((Big)um)); var d = 1e30; M(() => "" + checked((Big)d)); M(() => "" + checked((long)Perm.X));
        """)]
    [InlineData("inc", """
        Big? n = Big.A; n++; L("" + n); ++n; L("" + n); n--; L("" + n); n = null; n++; L("" + (n == null)); Perm p = 0; p--; L("" + (ulong)p); p++; L("" + (ulong)p); Big m = (Big)long.MaxValue; m++; L("" + (long)m); Perm q = (Perm)ulong.MaxValue; q += 2; L("" + (ulong)q); q -= 5; L("" + (ulong)q); L("" + (ulong)(q + 7));
        """)]
    [InlineData("noname", """
        L(JsonSerializer.Serialize(new { a = Nm.Y, b = (Nm)3, c = (Fl)0, d = Fl.A | Fl.B, e = (Fl)8 }));
        """)]
    [InlineData("conv", """
        object o0 = 2; object s = "1.5"; object d = 2.5; L("" + Convert.ToSingle(o0) + Convert.ToSingle(d) + Convert.ToInt32(o0, CultureInfo.InvariantCulture) + Convert.ToDouble(s, CultureInfo.InvariantCulture) + Convert.ToDecimal(s, CultureInfo.InvariantCulture)); M(() => "" + Convert.ToSingle((object?)null));
        """)]
    [InlineData("ident", """
        var d = new Dictionary<int, int> { [1] = 2 }; L("" + (new Rc(d.Values) == new Rc(d.Values)) + (new Rc(d.Keys) == new Rc(d.Keys)) + ReferenceEquals(d.Keys, d.Keys)); IReadOnlyList<int> f = [], g = Array.Empty<int>(); L("" + ReferenceEquals(f, g) + (f == g));
        """)]
    [InlineData("rfmt", """
        var f = "R2"; L(1234.ToString(f) + "|" + 2.50m.ToString(f) + "|" + 12L.ToString(f) + "|" + (-98765L).ToString(f)); L(1234.ToString("R2") + 2.50m.ToString("R2") + 7L.ToString("R1"));
        """)]
    [InlineData("held pair", """
        var dict = new Dictionary<string, int> { ["a"] = 1 }; object x = dict.First(); L(x + ""); L($"{x}"); L("" + x.Equals(dict.First()) + (x is KeyValuePair<string, int>) + (x is KeyValuePair<string, int> { Key: "a" } kv ? kv.Value : 0) + ((KeyValuePair<string, int>)x).Key);
        """)]
    [InlineData("held groups", """
        var xs = new[] { "a", "bb", "c" }; object x = xs.GroupBy(s => s.Length); L(JsonSerializer.Serialize(new { x })); object y = xs.GroupBy(s => s.Length).ToList(); L(JsonSerializer.Serialize(new { y }));
        """)]
    [InlineData("text X", """
        L($"{Big.B:X}|{Big.B:D}|{Big.C:X}|{Perm.X:X}|{Big.A:G}" + Big.B.ToString("X") + Big.B.ToString("D"));
        """)]
    [InlineData("set eq", """
        var s = new HashSet<int> { 1 }; L("" + (new Rs(s) == new Rs(s)) + (new Rs(s) == new Rs(new HashSet<int> { 1 })));
        """)]
    [InlineData("streams", """
        var cts = new CancellationTokenSource(); await foreach (var x in Tk("a)", 2).WithCancellation(cts.Token)) L("" + x); await foreach (var x in T1("a)").WithCancellation(cts.Token)) L("" + x); await foreach (var x in Tk("a", 2).ConfigureAwait(false).WithCancellation(cts.Token)) L("" + x);
        static async IAsyncEnumerable<string> T1(string s, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default) { await Task.Delay(1, ct); yield return s; }
        static async IAsyncEnumerable<string> Tk(string s, int n, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default) { for (var i = 0; i < n; i++) { ct.ThrowIfCancellationRequested(); await Task.Delay(1, ct); yield return s + i; } }
        """)]
    [InlineData("dictpairs", """
        var d = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }; IDictionary<string, int> i = d; L("" + i.Contains(new("a", 1)) + i.Contains(new("a", 2)) + i.Remove(new KeyValuePair<string, int>("a", 9)) + i.Remove(new KeyValuePair<string, int>("a", 1)) + i.Count);
        """)]
    [InlineData("exh", """
        IReadOnlyList<int> a = [1]; var r = new List<int> { 1, 2 }.AsReadOnly(); L("" + (r is [1, var z] ? z : 0)); var to = new int[3]; var l1 = r; L("" + ((1, a) == (1, a)));
        """)]
    [InlineData("lockn", """
        object o1 = null!; M(() => { lock (o1) { } return ""; });
        """)]
    [InlineData("rangeex", """
        var a = new[] { 1, 2 }; M(() => { Array.Reverse(a, 0, -1); return ""; }); M(() => { Array.Sort(a, 0, -1); return ""; }); M(() => { Array.Sort(a, -1, 1); return ""; });  M(() => { Array.Sort(a, 1, 5); return ""; });
        """)]
    [InlineData("exact", """
        M(() => "" + DateTime.ParseExact("2020", ["", "yyyy"], null, DateTimeStyles.None).Year); L("" + DateTime.TryParseExact("2020", ["", "yyyy"], null, DateTimeStyles.None, out var x1)); M(() => "" + DateTime.ParseExact("2020", (string[])null!, null, DateTimeStyles.None).Year); M(() => "" + DateOnly.ParseExact("2020", new string[0], null, DateTimeStyles.None).Year); M(() => "" + DateTime.ParseExact("2020", [null!, "yyyy"], null, DateTimeStyles.None).Year); M(() => "" + DateTime.ParseExact("2020", new string[0], null, DateTimeStyles.None).Year);  L("" + DateTime.TryParseExact("2020", (string[]?)null, null, DateTimeStyles.None, out var x2) + DateTime.TryParseExact("2020", new string[0], null, DateTimeStyles.None, out var x3));
        """)]
    [InlineData("flags of a long", """
        Perm p = Perm.X; p |= (Perm)0x8000000000000000; L("" + (ulong)p); p &= ~Perm.X; L("" + (ulong)p); p ^= Perm.X; L("" + (ulong)p + (ulong)~p); Perm? n = p; n |= Perm.X; n &= ~Perm.X; L("" + (ulong)n!); n = null; n |= Perm.X; L("" + (n is null)); var h = new Dictionary<string, Perm> { ["a"] = 0 }; h["a"] -= 1; h["a"]++; h["a"]--; L("" + (ulong)h["a"]); Big b = Big.A; b -= 3; L("" + (long)b + (long)~b + (Big.B - Big.A)); It i = It.B; var i3 = (It)300; M(() => "" + checked((byte)i3)); M(() => "" + unchecked((byte)i3)); checked { M(() => "" + (sbyte)i3); }
        """)]
    public void Fixes_attacked_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Fixes_attackedTypes, body);

    // What an ordinary reader's code found: Cast and OfType of values, ThrowIf's exceptions, nested initializers, items found through an interface.
    private const string Items_cast_and_foundTypes = """
        public class Line { public int Quantity { get; set; } public decimal Price { get; set; } }
        public interface IShape { }
        public record Sq(int A) : IShape;
        public struct Sv { public int I { get; set; } public int F; }
        public enum Gr { Red, Green, Blue }
        public record Pb(Sv Pos) { public virtual string Both => "b"; }
        public record Pr(Sv Pos, string N) : Pb(Pos) { public int K { get; set; } public override string Both => base.Both + N + K + Pos.I; }
        public class Bag2 { public System.Collections.ObjectModel.ObservableCollection<string> O { get; } = new(); public SortedSet<int> S { get; } = new(); public List<int> L { get; } = new(); public Dictionary<string, int> H { get; } = new(); public IList<int> N { get; set; } = null!; }
        public struct Ts : IShape { public int V { get; set; } }
        public class Ow : IShape { public int Id { get; set; } public override bool Equals(object? o) => o is Ow w && w.Id == Id; public override int GetHashCode() => Id; }
        public abstract record Ba(int B) : IShape;
        public record Bb(int B, IShape? In) : Ba(B);
        public interface INode { }
        public class No : INode { }
        public record Ho(INode N, int K);
        public class Ci : IShape { }
        public class Bag { public IList<int> A { get; } = new List<int>(); public ICollection<string> B { get; } = new List<string>(); public ISet<int> C { get; } = new HashSet<int>(); public IDictionary<string, int> H { get; } = new Dictionary<string, int>(); public List<int> L1 { get; } = new(); public int N { get; set; } }
        """;

    [Theory]
    [InlineData("cast", """
        L("" + new List<int> { 1, 2 }.Cast<int>().Sum()); L("" + (from int x in new List<int> { 1, 2 } select x).Sum()); L("" + (new[] { 5 }.Cast<int?>().First() + 1)); L("" + new List<int> { 5, 6 }.OfType<int>().ToList().Contains(5)); L("" + new[] { 1, 12, 3 }.Cast<int?>().Max()); L("" + (new[] { true, false }.Cast<bool?>().ToList()[1] ?? true)); L(string.Join(",", Enum.GetValues<DayOfWeek>().Cast<DayOfWeek>().Where(d => d != DayOfWeek.Sunday).Select(d => d + ":" + (int)d)));
        """)]
    [InlineData("cast others", """
        L("" + new List<decimal> { 2.5m }.Cast<decimal>().First()); var ds = new List<DateOnly> { new(2025, 1, 1) }; L(ds.Cast<DateOnly?>().FirstOrDefault()?.ToString("yyyy-MM-dd") ?? "none"); L("" + "abc".Cast<char>().Last()); L("" + new[] { new DateTime(2025, 1, 2) }.Cast<DateTime?>().First()!.Value.Day); L("" + new[] { 1, 2 }.Cast<object>().OfType<int>().Sum()); L("" + new List<object> { 1, "a", 2 }.OfType<int>().Sum()); L("" + new[] { TimeSpan.FromHours(1) }.OfType<TimeSpan>().First().TotalMinutes); IEnumerable<int> e = new[] { 3, 4 }; L("" + e.Cast<int>().Aggregate((a, b) => a + b));
        """)]
    [InlineData("oftype nullable", """
        L(string.Join(",", new List<int?> { 1, null, 2 }.OfType<int>())); L("" + new List<decimal?> { 1.5m, null }.OfType<decimal>().Sum());
        """)]
    [InlineData("throwif", """
        var l = new Line { Quantity = -1 }; var a = new[] { 0 }; int i = 0;
        M(() => { ArgumentOutOfRangeException.ThrowIfNegative(l.Quantity); return ""; }); try { ArgumentOutOfRangeException.ThrowIfNegative(l.Quantity); } catch (ArgumentOutOfRangeException e) { L(e.GetType().Name + e.ParamName); } try { ArgumentOutOfRangeException.ThrowIfZero(a[0]); } catch (ArgumentException e) { L(e.GetType().Name + e.ParamName); } try { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(i + -1); } catch (Exception e) { L(e.GetType().Name); } try { ArgumentOutOfRangeException.ThrowIfGreaterThan(a.Length, 0); } catch (Exception e) { L(e.GetType().Name); } try { ArgumentOutOfRangeException.ThrowIfEqual(a[0], 0); } catch (Exception e) { L(e.GetType().Name); }
        """)]
    [InlineData("bag", """
        var b = new Bag { A = { 1, 2 }, B = { "x" }, C = { 1, 1, 3 } }; L(b.A.Count + "," + b.B.Count + "," + b.C.Count);
        """)]
    [InlineData("bagd", """
        var b = new Bag { H = { ["a"] = 1 } }; L("" + b.H["a"]);
        """)]
    [InlineData("iface advice", """
        var a = new Ci(); var xs = new List<IShape> { a, new Sq(1) }; IShape q = new Sq(1); L("" + xs.Any(x => x.Equals(q)) + xs.RemoveAll(x => x.Equals(new Sq(1))) + xs.Count + xs.Any(x => x.Equals(a)));
        """)]
    [InlineData("bag observable", """
        var b = new Bag2 { O = { "a", "b" }, S = { 3, 1, 3 }, L = { 1 }, H = { { "k", 2 }, { "j", 3 } } }; L(string.Join(",", b.O) + b.S.Min + b.S.Count + b.L.Count + b.H["j"]); M(() => { var n = new Bag2 { N = { 1 } }; return "" + n.N.Count; }); M(() => { var n = new Bag2 { H = { { "k", 2 }, { "k", 3 } } }; return ""; });
        """)]
    [InlineData("group fixed", """
        var start = new DateOnly(2025, 1, 1); L("" + string.Join(",", new[] { 1, 2 }.Select(value => start.AddDays(value).Day)));
        """)]
    [InlineData("edges", """
        var a = new Sv[2]; M(() => { a[^0].F = Math.Abs(1); return ""; }); M(() => { a[-1].F = Math.Abs(1); return ""; }); M(() => { a[^3].F += Math.Abs(1); return ""; }); foreach (var v in a.Cast<Sv>()) { var w = v; w.F = 9; } var c = a.Cast<Sv>().ToList(); var d0 = a.OfType<Sv>().ToArray(); d0[0].F = 5; L("" + a[0].F + c[0].F); var e = a.Cast<Sv?>().First(); L("" + e!.Value.F);
        """)]
    [InlineData("parens args", """
        object o1 = (5); L(string.Format("{0} {1}", (1), (DayOfWeek.Friday)) + string.Concat((1), ("a")) + string.Join(",", (1), (DayOfWeek.Monday)) + new List<object> { (1) }.Count); var sb = new StringBuilder(); sb.Append((DayOfWeek.Monday)).AppendFormat("{0}", (1.5m)); L(sb.ToString() + o1.Equals((5)) + HashCode.Combine((1)).Equals(3)); L("" + string.Format("{0}", (object)(2)) + DayOfWeek.Friday.Equals(DayOfWeek.Friday!) + Object.Equals((o1), (5)));
        """)]
    [InlineData("lazy effects", """
        var log = new List<string>(); IEnumerable<int> S() { try { for (var i = 0; i < 6; i++) { log.Add("" + i); yield return i; } } finally { log.Add("end"); } } foreach (var x in S().SkipLast(2)) { log.Add("x" + x); if (x == 1) break; } foreach (var x in S().Take(1..3)) log.Add("t" + x); foreach (var x in S().Take(1..^2)) log.Add("m" + x); L(string.Join(",", log)); log.Clear(); L("" + S().Take(9..12).Count() + S().Take(2..).Count() + S().Take(..0).Count() + S().Take(^2..).Sum()); L(string.Join(",", log)); M(() => { IEnumerable<int> n = null!; return "" + n.Take(3..1).Count(); }); var ls = new List<int> { 1, 2, 3 }; M(() => { foreach (var x in ls.SkipLast(1)) ls.Add(x); return ""; });
        """)]
    [InlineData("g0 run", """
        foreach (var f in new[] { "G0", "g0", "R0", "G00", "G" }) { L(1.10m.ToString(f) + " " + 0.000000012m.ToString(f) + " " + 12.ToString(f) + " " + 1.5.ToString(f) + " " + 7L.ToString(f) + (-0.50m).ToString(f)); }
        """)]
    [InlineData("getvalues", """
        foreach (Gr g in Enum.GetValues(typeof(Gr))) L("" + g + (int)g); foreach (var g in Enum.GetValues(typeof(Gr))) L("" + g); L("" + Enum.GetValues(typeof(Gr)).Length + Enum.GetValues(typeof(Gr)).Cast<Gr>().Max() + Enum.GetValues(typeof(Gr)).Cast<int>().Sum());
        """)]
    [InlineData("with more", """
        var p = new Pr(new Sv { I = 1 }, "a") { K = 2 }; var q = p with { N = "b" }; q.K = 7; L(q.Both + p.Both + (p with { K = 2 } == p)); Pr n = null!; M(() => (n with { N = "" }).N); var r = p with { Pos = new Sv { I = 5 } }; L("" + r.Both + p.Pos.I);
        """)]
    [InlineData("iface all", """
        var c = new Ci(); IShape q = new Sq(1); var xs = new List<IShape> { c, q, new Ts { V = 1 }, new Ow { Id = 1 }, new Bb(1, new Sq(2)), new Bb(1, null) }; L("" + xs.Contains(c) + xs.Contains(new Ci()) + xs.Contains(new Sq(1)) + xs.Contains(new Sq(2)) + xs.Contains(new Ts { V = 1 }) + xs.Contains(new Ts { V = 2 }) + xs.Contains(new Ow { Id = 1 }) + xs.Contains(new Bb(1, new Sq(2))) + xs.Contains(new Bb(1, new Sq(3))) + xs.IndexOf(new Bb(1, null)) + xs.Contains(null!)); xs.AddRange(xs.ToList()); L("" + xs.Distinct().Count() + xs.GroupBy(x => x).Count() + new HashSet<IShape>(xs).Count + xs.Remove(new Ow { Id = 1 }) + xs.Count + xs.ToHashSet().Contains(new Sq(1))); var d = new Dictionary<IShape, int> { [q] = 3 }; L("" + d[new Sq(1)] + d.ContainsKey(new Ci())); L("" + q.Equals(new Sq(1)) + q.Equals(c) + c.Equals(q) + EqualityComparer<IShape>.Default.Equals(q, new Sq(1)));
        """)]
    [InlineData("iface objects", """
        var n = new No(); INode m = n; var a = new Ho(n, 1); L("" + (a == new Ho(n, 1)) + (a == new Ho(new No(), 1)) + m.Equals(n) + m.Equals(new No()) + new List<Ho> { a }.Contains(new Ho(m, 1))); var j = JsonSerializer.Deserialize<Sq>("{\"A\":1}")!; var l = new List<IShape> { j }; L("" + l.Contains(new Sq(1)) + l.IndexOf(j) + l.Remove(new Sq(1)));
        """)]
    public void Items_cast_and_found_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Items_cast_and_foundTypes, body);

    // What random programs found: with and computed properties, a[^1].F = f(), arguments in parentheses, queries that stream, G0.
    private const string Random_programs_foundTypes = """
        public struct Sv { public int I { get; set; } public int F; }
        public readonly record struct Pt(int X, int Y);
        public abstract record Shape(Sv Pos) { public abstract int Area { get; } }
        public record Sq2(Sv Pos, int R) : Shape(Pos) { public override int Area => R * R; }
        public abstract record Ev((int A, int B) T) { public virtual string Name => "ev" + T.A; }
        public record Ev2((int A, int B) T, Pt? P, string N) : Ev(T) { public override string Name => base.Name + N; }
        public enum Gr { Red, Green, Blue }
        """;

    [Theory]
    [InlineData("with frozen", """
        var b = new Sq2(new Sv { I = 1 }, 2) with { R = 5 }; L("" + b.Area); L(b.ToString()); L(JsonSerializer.Serialize(b)); var e = new Ev2((1, 2), new Pt(1, 2), "a"); var f = e with { N = "z", T = (7, 8) }; L(f.Name + e.Name); Ev g = f with { }; L(g.Name + (g == f)); var h = f with { N = "q" }; L(h.Name);
        """)]
    [InlineData("struct from end", """
        static int C(int x) => x; var a = new Sv[3]; a[^1].F = C(1); int i = 2; a[^i].F = C(2); a[^1].I = C(3); a[^1].F += C(4); var ix = ^3; a[ix].F = Math.Max(5, 6); a[^1].F = a[^2].F = C(9); L(string.Join(",", a.Select(x => x.F + "/" + x.I)));
        """)]
    [InlineData("parens", """
        var d = DayOfWeek.Friday; L("" + d.Equals((DayOfWeek.Friday)) + d.CompareTo((DayOfWeek.Monday))); bool t = true; var e = Gr.Green; L("" + e.Equals((t ? Gr.Green : Gr.Red)) + e.Equals((e)) + e.Equals(((Gr)1))); int? ni = 3; L("" + ni.Equals((3))); L("" + object.Equals(e, (Gr.Green)) + Equals(1.5m, (1.5m))); int n = 3; L("" + Equals((n), 3));
        """)]
    [InlineData("lazy", """
        IEnumerable<int> Inf() { for (var i = 0; ; i++) { if (i > 1000) throw new Exception("ran on"); yield return i; } } M(() => string.Join(",", Inf().SkipLast(1).Take(3))); M(() => string.Join(",", Inf().Take(2..4))); M(() => string.Join(",", Inf().Take(1..^1).Take(3))); M(() => string.Join(",", Enumerable.Range(0, 9).Take(^3..^1)) + "|" + string.Join(",", Enumerable.Range(0, 9).Take(^3..8)) + "|" + string.Join(",", Enumerable.Range(0, 9).SkipLast(7)) + "|" + string.Join(",", Enumerable.Range(0, 9).SkipLast(-1).Take(2))+ "|" + string.Join(",", Enumerable.Range(0, 5).Take(3..^1)) + "|" + string.Join(",", Enumerable.Range(0, 5).Take(4..2)) + "|" + Enumerable.Range(0, 5).Take(1..^9).Count());
        """)]
    [InlineData("g0", """
        L(1.10m.ToString("G0") + " " + 0.00000001m.ToString("G0") + " " + 1.10m.ToString("G00") + " " + 1.10m.ToString("G") + $" {2.500m:G0}" + " " + 100m.ToString("g0") + " " + 0.00000001m.ToString("g0"));
        """)]
    [InlineData("asspan", """
        var a = new[] { 1, 2, 3, 4 }; L("abcd".AsSpan(1..3).ToString() + a.AsSpan(1..)[0] + a.AsSpan(..^1).Length);
        """)]
    [InlineData("bang", """
        int n = 5; int? m = 5; string s = "a"; L("" + n.Equals(n!) + m.Equals(m!) + s.Equals(s!));
        """)]
    [InlineData("enums cast", """
        L(string.Join(",", new[] { Gr.Blue, Gr.Red }.Cast<int>()) + string.Join(",", Enum.GetValues<Gr>().Cast<int>()) + string.Join(",", Enum.GetValues(typeof(Gr)).Cast<Gr>()) + string.Join(",", Enum.GetNames(typeof(Gr))));
        """)]
    [InlineData("span sort", """
        var a = new[] { 1, 2 }; M(() => { Array.Sort(a, 0, -1); return ""; });
        """)]
    [InlineData("cast more", """
        L("" + "hello".Cast<char>().Count(x => x == 'l')); L("" + new Dictionary<string, int> { ["a"] = 2 }.Cast<KeyValuePair<string, int>>().Sum(p => p.Value)); L("" + new List<int> { 1, 2 }.Cast<object>().Cast<int>().Sum()); static IEnumerable<T> G<T>(IEnumerable<T> s) => s.OfType<T>(); L("" + G(new[] { 1, 2 }).Sum() + G(new[] { "a", null }).Count()); L("" + new[] { (1, 2) }.Cast<(int, int)>().First().Item2 + new List<int>().Cast<int>().Count() + new Queue<int>(new[] { 4 }).Cast<int>().First()); M(() => "" + new int?[] { 1, null }.Cast<int>().Sum()); L("" + new[] { 1, 2, 2 }.OfType<int>().Distinct().Count() + new[] { 1 }.OfType<object>().First() + new int?[] { 1, null }.OfType<object>().Count() + (from object x in new[] { 1, 2 } select x.ToString()).First() + (from int? x in new[] { 1, 2 } select x).Last() + (from a in new[] { 1, 2 } join int b in new List<int> { 2 } on a equals b select b).Single()); List<int>? nl = null; L("" + (nl?.Cast<int>().Count() is null)); nl = new() { 3 }; L("" + nl?.Cast<int>().Sum()); System.Collections.IEnumerable pl = nl; L("" + pl.Cast<int>().Sum() + pl.OfType<int>().Sum());
        """)]
    public void Random_programs_found_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Random_programs_foundTypes, body);

    // Idioms the last fresh reader wrote: string.Join of mixed values by a char, Enum.GetValues(typeof(T)) as an array, [] for a stack.
    private const string Ordinary_idiomsTypes = """
        public enum Col { Red, Green, Blue }
        public delegate int MyD(int x);
        public class Nm { public string Name { get; set; } = ""; public override bool Equals(object? o) => o is Nm n && string.Equals(n.Name, Name, StringComparison.OrdinalIgnoreCase); public override int GetHashCode() => Name.GetHashCode(StringComparison.OrdinalIgnoreCase); }
        """;

    [Theory]
    [InlineData("join", """
        int? n = null; string? s = null; L(string.Join(';', "a", 4, n, 1.5m) + string.Join(',', new object?[] { 1, "x", null, true }) + string.Join('|', 1, Col.Green, s, 'c') + string.Join(';', s, 4)); L(string.Join(';', "a", "b") + string.Join(';', new[] { 1, 2 }));
        """)]
    [InlineData("enum array", """
        var v = (Col[])Enum.GetValues(typeof(Col)); L(v.Length + "" + v[1] + (int)v[2] + v.Contains(Col.Blue)); var w = Enum.GetValues(typeof(Col)) as Col[]; L("" + w!.Length + w[0]);
        """)]
    [InlineData("enum getvalue", """
        var v = Enum.GetValues(typeof(Col)); L("" + v.GetValue(1) + (Col)v.GetValue(2)!); var r = new Random(5); L("" + (Col)v.GetValue(r.Next(v.Length))!); M(() => "" + v.GetValue(3)); L("" + v.GetLength(0));
        """)]
    [InlineData("hash", """
        var a = new HashSet<Nm> { new() { Name = "Ab" } }; L("" + a.Contains(new Nm { Name = "aB" }) + a.Contains(new Nm { Name = "b" })); L("" + ("Ab".GetHashCode(StringComparison.OrdinalIgnoreCase) == "aB".GetHashCode(StringComparison.OrdinalIgnoreCase)) + ("a".GetHashCode(StringComparison.Ordinal) == "a".GetHashCode()));
        """)]
    [InlineData("empties", """
        Stack<int> s = []; s.Push(1); Queue<string> q = []; q.Enqueue("a"); L("" + s.Peek() + q.Peek());
        """)]
    [InlineData("newdel", """
        var d = new MyD(x => x + 1); L("" + d(2)); var f = new Func<int, int>(x => x * 2); L("" + f(4)); static int G(int x) => x; MyD g = G; L("" + g(7));
        """)]
    [InlineData("escape", """
        L(System.Text.RegularExpressions.Regex.Escape("a.b*c [x] #1\t(y)|{z}^$+?\\\n\r\f"));
        """)]
    [InlineData("arrays", """
        Array v = Enum.GetValues(typeof(Col)); foreach (Col c in v) L("" + c); L("" + v.Cast<Col>().Count() + v.OfType<Col>().Last()); int[] a = { 1, 2 }; L("" + a.GetValue(1)); M(() => "" + a.GetValue(5)); Array.Copy(a, 0, a, 1, 1); Array.Clear(a, 0, 1); L(string.Join(",", a)); var z = (Col[]?)null; L("" + (z is null));
        """)]
    [InlineData("hex", """
        L(Convert.ToHexString(new byte[] { 1, 255 }) + Convert.ToHexStringLower(new byte[] { 1, 255 }));
        """)]
    public void Ordinary_idioms_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Ordinary_idiomsTypes, body);

    // What attacks on the last fixes found: written casts to IEnumerable, classes that inherit Equals seen through an interface, == of interfaces, ThrowIf of other numbers.
    private const string Last_fixes_attackedTypes = """
        public enum Gr { Red, Green, Blue }
        public interface IEnt { }
        public abstract class Ent : IEnt { public int Id { get; set; } public override bool Equals(object? o) => o is Ent e && e.Id == Id; public override int GetHashCode() => Id; }
        public class Cat : Ent { }
        public class Dog : Ent { }
        public class Fox : Ent { public override bool Equals(object? o) => o is Fox f && f.Id == Id; public override int GetHashCode() => Id; }
        public class Plain : IEnt { }
        public record Rec(int A) : IEnt;
        public struct Stc : IEnt { public int V { get; set; } }
        public interface IShape { }
        public record Sq(int A) : IShape;
        public class Ow : IShape { public int A { get; set; } public override bool Equals(object? o) => o is Ow w && w.A == A; public override int GetHashCode() => A; }
        public interface IOt { }
        public record Ot(int A) : IOt;
        [ClientOnly] public static partial class LibUi { public static bool Has(List<IOt> l, IOt s) => l.Contains(s); public static int Many(List<IOt> l) => l.Distinct().Count(); }
        """;

    [Theory]
    [InlineData("written cast", """
        var xs = new List<int> { 1, 2 }; L("" + ((System.Collections.IEnumerable)xs).OfType<int>().Sum() + ((System.Collections.IEnumerable)xs).Cast<int>().Sum() + (xs as System.Collections.IEnumerable).Cast<int>().Sum() + Enumerable.Cast<int>((System.Collections.IEnumerable)xs).Sum()); L("" + ((System.Collections.IEnumerable)"abc").OfType<char>().Count() + ((System.Collections.IEnumerable)new[] { DayOfWeek.Friday }).OfType<DayOfWeek>().Count() + ((System.Collections.IEnumerable)xs).Cast<object>().First()); foreach (int x in (System.Collections.IEnumerable)xs) L("" + x); foreach (var x in (System.Collections.IEnumerable)xs) L("" + x); System.Collections.IEnumerable r = (System.Collections.IEnumerable)xs; L("" + r.Cast<int>().Sum());
        """)]
    [InlineData("inherited equals", """
        IEnt c = new Cat { Id = 1 }, d = new Dog { Id = 1 }, f = new Fox { Id = 1 }, p = new Plain(); L("" + c.Equals(d) + d.Equals(c) + new List<IEnt> { c }.Contains(d) + new HashSet<IEnt> { c, d }.Count + new[] { c, d, p }.Distinct().Count() + new Dictionary<IEnt, int> { [c] = 4 }[d] + f.Equals(c) + c.Equals(f) + p.Equals(c) + p.Equals(p) + c.Equals(new Cat { Id = 2 }) + new List<IEnt> { new Rec(1), c }.IndexOf(d));
        """)]
    [InlineData("hash", """
        IShape a = new Sq(1), b = new Sq(1); L("" + (a.GetHashCode() == b.GetHashCode()));
        """)]
    [InlineData("hash2", """
        IShape a = new Ow { A = 1 }, b = new Ow { A = 1 }; L("" + (HashCode.Combine(a) == HashCode.Combine(b)));
        """)]
    [InlineData("lib", """
        L("" + LibUi.Has(new List<IOt> { new Ot(1) }, new Ot(1)) + LibUi.Many(new List<IOt> { new Ot(1), new Ot(1) }));
        """)]
    [InlineData("pair contains", """
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1 }; L("" + d.Contains(new KeyValuePair<string, int>("A", 1)) + d.Contains(new KeyValuePair<string, int>("A", 2)) + d.Contains(new KeyValuePair<string, int>("b", 2)));
        """)]
    [InlineData("span null", """
        string? s = null; int[]? a = null; M(() => "" + s.AsSpan(..).Length); M(() => "" + s.AsSpan(1..).Length); M(() => "" + a.AsSpan(..).Length); M(() => "" + s.AsSpan(0..0).Length); M(() => "" + "abc".AsSpan(1..9).Length); M(() => "" + new[] { 1 }.AsSpan(3..1).Length); M(() => "" + new[] { 1 }.AsSpan(^9..).Length); M(() => "abc".AsSpan(1..).ToString());
        """)]
    [InlineData("empty takes", """
        var log = 0; IEnumerable<int> S() { for (var i = 0; i < 5; i++) { log++; yield return i; } } L("" + S().TakeLast(0).Count() + S().TakeLast(-1).Count() + S().Take(^0..).Count() + S().Take(^2..^2).Count() + S().Take(^2..^4).Count() + "|" + log); L("" + S().TakeLast(2).Sum() + S().Take(^3..^1).Sum() + "|" + log);
        """)]
    [InlineData("iface refs", """
        IEnt a = new Rec(1), b = new Rec(1), c = a, n = null!; Rec r = new Rec(1); IEnt q = r; L("" + (a == b) + (a == c) + (a != b) + (n == null) + (n == a) + (q == r) + (r == q)); IEnt s = new Stc { V = 1 }, t = s, u = new Stc { V = 1 }; L("" + (s == t) + (s == u)); var items = new List<IEnt> { a, b, s }; L("" + items.Any(x => x == b) + items.Count(x => x != a)); L("" + s.Equals(new Stc { V = 1 }) + s.Equals(new Stc { V = 2 }) + s.Equals(a));
        """)]
    [InlineData("throwif kinds", """
        decimal m = -1.5m; double g = 2.5; long k = 0; float h = -0f; double nan = double.NaN; M(() => { ArgumentOutOfRangeException.ThrowIfNegative(m); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfGreaterThan(g, 1.5); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfZero(k); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfNegative(h); return ""; }); M(() => { ArgumentOutOfRangeException.ThrowIfNegative(nan); return "ok"; }); M(() => { ArgumentOutOfRangeException.ThrowIfLessThan(nan, 1.0); return "ok"; }); M(() => { ArgumentOutOfRangeException.ThrowIfEqual(nan, double.NaN); return "ok"; }); M(() => { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(0m); return "ok"; }); M(() => { ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(1.10m, 1.1m); return "ok"; }); M(() => { ArgumentOutOfRangeException.ThrowIfEqual(1.10m, 1.1m); return "ok"; }); M(() => { ArgumentOutOfRangeException.ThrowIfNotEqual(5L, 5L); return "ok"; }); M(() => { ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(5UL, 5UL); return "ok"; }); try { ArgumentOutOfRangeException.ThrowIfNegative(m); } catch (ArgumentOutOfRangeException e) { L(e.ParamName!); }
        """)]
    public void Last_fixes_attacked_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Last_fixes_attackedTypes, body);

    // What was refused and now isn't: [] for a type with an Add, enums by typeof, Progress, channels, frozen collections, SHA-256, secure random numbers, INumber<T>, static members of interfaces.
    private const string AddedTypes = """
        public class Own : IEnumerable<int> { public List<int> L = new(); public void Add(int x) => L.Add(x); public IEnumerator<int> GetEnumerator() => L.GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        [System.Runtime.CompilerServices.CollectionBuilder(typeof(Bld), "Make")] public class Blt : IEnumerable<int> { public int[] A = []; public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)A).GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        public static class Bld { public static Blt Make(ReadOnlySpan<int> s) => new Blt { A = s.ToArray() }; }
        public enum Co { Red = 1, Green = 2, Blue = 4 }
        public interface IShape<T> where T : IShape<T> { static abstract string Name { get; } static abstract T Make(int n); static virtual int Sides => 0; int Size { get; } }
        public class Sq : IShape<Sq> { public static string Name => "sq"; public static Sq Make(int n) => new Sq { Size = n }; public static int Sides => 4; public int Size { get; set; } }
        public class Ci : IShape<Ci> { public static string Name => "ci"; public static Ci Make(int n) => new Ci { Size = n * 2 }; public int Size { get; set; } }
        public static class Gn { public static string De<T>(int n) where T : IShape<T> { var t = T.Make(n); return T.Name + T.Sides + t.Size; } }
        public class Lst { public int[] V = []; public int Count => V.Length; public int this[int i] => V[i]; }
        public class LstS { public int[] V = []; public int Length => V.Length; public int this[int i] => V[i]; public LstS Slice(int a, int n) => new LstS { V = V[a..(a + n)] }; }
        public static class Nm { public static T Sum<T>(IEnumerable<T> s) where T : System.Numerics.INumber<T> { var t = T.Zero; foreach (var x in s) t += x; return t; } public static T Max<T>(T a, T b) where T : System.Numerics.INumber<T> => a > b ? a : b; public static T Avg<T>(T[] s) where T : System.Numerics.INumber<T> => Sum(s) / T.CreateChecked(s.Length); public static T Clamp<T>(T v, T a, T b) where T : System.Numerics.INumber<T> => T.Max(a, T.Min(v, b)); public static T Sq<T>(T x) where T : System.Numerics.INumber<T> => x * x + T.One; }
        """;

    [Theory]
    [InlineData("obs", """
        System.Collections.ObjectModel.ObservableCollection<int> oo = [3, 1, 2]; oo.Add(5); L("" + (string.Join(",", oo)));
        """)]
    [InlineData("sset", """
        SortedSet<int> oo = [3, 1, 2, 1]; L("" + (string.Join(",", oo))); SortedSet<string> e = []; L("" + (e.Count));
        """)]
    [InlineData("llist", """
        LinkedList<int> q = new([1,2]); L("" + (q.Count)); System.Collections.ObjectModel.Collection<int> c = [1, .. new[] { 2, 3 }]; L("" + (c.Count));
        """)]
    [InlineData("own", """
        Own oo = [3, 1, .. new[] { 7, 8 }]; L("" + (string.Join(",", oo)));
        """)]
    [InlineData("blt", """
        Blt oo = [3, 1, .. new[] { 7, 8 }]; L("" + (string.Join(",", oo)));
        """)]
    [InlineData("eparse", """
        L("" + ((Co)Enum.Parse(typeof(Co), "Green"))); L("" + ((Co)Enum.Parse(typeof(Co), "blue", true))); M(() => "" + Enum.Parse(typeof(Co), "zz")); object oo = Enum.Parse(typeof(Co), "2"); L("" + (oo)); L("" + (oo is Co));
        """)]
    [InlineData("ename", """
        L("" + (Enum.GetName(typeof(Co), 2))); L("" + (Enum.GetName(typeof(Co), Co.Blue))); L("" + (Enum.GetName(typeof(Co), 3) is null)); L("" + (Enum.IsDefined(typeof(Co), 2))); L("" + (Enum.IsDefined(typeof(Co), "Red"))); L("" + (Enum.IsDefined(typeof(Co), Co.Red))); L("" + (Enum.IsDefined(typeof(Co), 9)));
        """)]
    [InlineData("enames", """
        L("" + (string.Join(",", Enum.GetNames(typeof(Co))))); foreach (Co c in Enum.GetValues(typeof(Co))) L("" + (c)); L("" + (Enum.GetValues(typeof(Co)).Length)); L("" + (string.Join(",", Enum.GetValues(typeof(Co)).Cast<Co>()))); L("" + (Enum.ToObject(typeof(Co), 2))); L("" + (Enum.TryParse(typeof(Co), "Red", out var r) + "" + r));
        """)]
    [InlineData("chan", """
        var c = System.Threading.Channels.Channel.CreateUnbounded<int>(); async Task P() { for (var i = 0; i < 3; i++) { await c.Writer.WriteAsync(i); await Task.Delay(1); } c.Writer.Complete(); } var t = P(); await foreach (var x in c.Reader.ReadAllAsync()) L("" + (x)); await t; L("" + (c.Reader.TryRead(out var z))); L("" + (c.Writer.TryWrite(4)));
        """)]
    [InlineData("chanb", """
        var c = System.Threading.Channels.Channel.CreateBounded<string>(2); L("" + (c.Writer.TryWrite("a"))); L("" + (c.Writer.TryWrite("b"))); L("" + (c.Writer.TryWrite("c"))); L("" + (c.Reader.Count)); L("" + (await c.Reader.ReadAsync())); while (await c.Reader.WaitToReadAsync()) { if (c.Reader.TryRead(out var s)) { L("" + (s)); c.Writer.TryComplete(); } } try { await c.Reader.ReadAsync(); } catch (Exception e) { L("" + (e.GetType().Name + e.Message)); }
        """)]
    [InlineData("froz", """
        var f = System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }); L("" + (f["a"])); L("" + (f.TryGetValue("z", out var v))); L("" + (f.Count)); L("" + (f.ContainsKey("b"))); M(() => "" + f["q"]);
        """)]
    [InlineData("frozs", """
        var f = System.Collections.Frozen.FrozenSet.ToFrozenSet(new[] { 1, 2, 2 }); L("" + (f.Contains(1))); L("" + (f.Count)); L("" + (f.Contains(3)));
        """)]
    [InlineData("sha", """
        L("" + (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("hello"))))); L("" + (Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(new byte[0]))));
        """)]
    [InlineData("rng", """
        var a = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16); L("" + (a.Length)); var n = System.Security.Cryptography.RandomNumberGenerator.GetInt32(5, 9); L("" + (n >= 5 && n < 9)); L("" + (System.Security.Cryptography.RandomNumberGenerator.GetHexString(8).Length)); L("" + (System.Security.Cryptography.RandomNumberGenerator.GetString("ab", 9).Length)); M(() => "" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(0));
        """)]
    [InlineData("inum", """
        L("" + (Nm.Sum(new[] { 1, 2, 3 }))); L("" + (Nm.Sum(new[] { 1.5, 2 }))); L("" + (Nm.Sum(new[] { 1.5m, 2 }))); L("" + (Nm.Max(2L, 3L))); L("" + (Nm.Avg(new[] { 1, 2, 4 }))); L("" + (Nm.Avg(new[] { 1.0, 2, 4 }))); L("" + (Nm.Clamp(5, 1, 3))); L("" + (Nm.Sq((byte)20))); L("" + (Nm.Sq(int.MaxValue)));
        """)]
    [InlineData("ista", """
        L("" + (Gn.De<Sq>(3))); L("" + (Gn.De<Ci>(3)));
        """)]
    [InlineData("lpat", """
        var l = new Lst { V = [1, 2, 3] }; L("" + (l is [1, _, 3])); L("" + (l is [1, ..])); L("" + (l is [.., var q] && q == 3)); L("" + (new Lst() is [])); L("" + (l switch { [] => "none", [var a] => "one", [var a, ..] => "many" + a }));
        """)]
    [InlineData("lpats", """
        var l = new LstS { V = [1, 2, 3] }; if (l is [1, .. var r]) L("" + (r.Length + "" + r[0]));
        """)]
    [InlineData("hc", """
        var h = new HashCode(); h.Add(1); h.Add("a"); var x = h.ToHashCode(); var h2 = new HashCode(); h2.Add(1); h2.Add("a"); L("" + (x == h2.ToHashCode())); h2.Add(3); L("" + (x == h2.ToHashCode()));
        """)]
    [InlineData("rgi", """
        var a = Random.Shared.GetItems(new[] { 1, 2, 3 }, 5); L("" + (a.Length)); L("" + (a.All(x => x is > 0 and < 4))); var b = new Random(5).GetItems(new[] { "a", "b", "c" }, 6); L("" + (string.Join("", b)));
        """)]
    [InlineData("bs", """
        var l = new List<int> { 1, 3, 5, 7 }; L("" + (l.BinarySearch(5))); L("" + (l.BinarySearch(4))); L("" + (l.BinarySearch(9))); L("" + (Array.BinarySearch(new[] { 1, 3, 5 }, 3))); L("" + (new List<string> { "a", "c" }.BinarySearch("b"))); L("" + (l.BinarySearch(5, Comparer<int>.Create((a, b) => a - b)))); L("" + (l.BinarySearch(0, 2, 3, null)));
        """)]
    [InlineData("afe", """
        var n = 0; Array.ForEach(new[] { 1, 2, 3 }, x => n += x); L("" + (n)); L("" + (Array.ConvertAll(new[] { 1, 2 }, x => x + "!").Length)); L("" + (Array.TrueForAll(new[] { 1 }, x => x > 0)));
        """)]
    [InlineData("mlog", """
        L("" + (Math.Log(8, 2))); L("" + (Math.Log(100, 10))); L("" + (Math.Log(5, 1))); L("" + (Math.Log(0, 3))); L("" + (Math.Log(1, 0))); L("" + (Math.Log(double.NaN, 2))); L("" + (Math.Log(3, double.PositiveInfinity))); L("" + (MathF.Log(8f, 2f))); L("" + (Math.Log(1, double.PositiveInfinity))); L("" + (Math.ILogB(8))); L("" + (Math.ScaleB(1.5, 3)));
        """)]
    [InlineData("progress", """
        var log = new List<string>(); var p = new Progress<string>(); p.ProgressChanged += (s, e) => { lock (log) log.Add(e); }; IProgress<string> q = p; q.Report("a"); await Task.Delay(100); q.Report("b"); await Task.Delay(100); L(string.Join(",", log)); IProgress<int> n = new Progress<int>(x => { lock (log) log.Add("n" + x); }); n.Report(1); await Task.Delay(100); L(string.Join(",", log));
        """)]
    public void Added_run_as_in_dotnet(string name, string body) => SameElsewhere(name, AddedTypes, body);

    // The same, where they end: nulls, spreads, patterns on own types, operators of an interface, what is thrown.
    private const string AddedMoreTypes = """
        public enum Co : byte { Red = 1, Green = 2, Blue = 4 }
        public enum Du { A = 1, B = 1, C = 2 }
        [Flags] public enum Fl { None = 0, X = 1, Y = 2 }
        public interface IMoney<T> where T : IMoney<T> { static abstract T operator +(T a, T b); static abstract bool operator <(T a, T b); static abstract bool operator >(T a, T b); static abstract T Nil { get; } static virtual string Tag() => "tag" + T.Nil; static virtual T operator -(T a) => T.Nil; }
        public record struct Eur(int V) : IMoney<Eur> { public static Eur operator +(Eur a, Eur b) => new(a.V + b.V); public static bool operator <(Eur a, Eur b) => a.V < b.V; public static bool operator >(Eur a, Eur b) => a.V > b.V; public static Eur Nil => new(0); }
        public static class Mo { public static T Sum<T>(params T[] x) where T : IMoney<T> { var s = T.Nil; foreach (var i in x) s += i; return s; } public static bool Less<T>(T a, T b) where T : IMoney<T> => a < b; public static string Tag<T>() where T : IMoney<T> => T.Tag(); public static T Neg<T>(T a) where T : IMoney<T> => -a; }
        public interface IUtil { static int Next = 3; static string Hi(string n) => "hi " + n + Two; static int Two => 2; const string K = "k"; int V { get; } string D() => "d" + Two + V; }
        public class Ut : IUtil { public int V => 9; }
        public struct Vec : System.Numerics.IAdditionOperators<Vec, Vec, Vec>, System.Numerics.IAdditiveIdentity<Vec, Vec> { public int X; public static Vec AdditiveIdentity => default; public static Vec operator +(Vec a, Vec b) => new Vec { X = a.X + b.X }; }
        public static class Ad { public static T Sum<T>(IEnumerable<T> x) where T : System.Numerics.IAdditionOperators<T, T, T>, System.Numerics.IAdditiveIdentity<T, T> { var s = T.AdditiveIdentity; foreach (var i in x) s += i; return s; } public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture); public static T Pw<T>(T x, int n) where T : struct, System.Numerics.INumber<T> { var r = T.One; for (var i = 0; i < n; i++) r *= x; return r; } public static T? Nu<T>(T? a, T? b) where T : struct, System.Numerics.INumber<T> => a + b; public static double Mean<T>(T[] a) where T : System.Numerics.INumber<T> { var s = 0.0; foreach (var x in a) s += double.CreateChecked(x); return s / a.Length; } public static T Tw<T>(T x) where T : System.Numerics.INumber<T> => x + x; public static string Sg<T>(T x) where T : System.Numerics.INumber<T> => x < T.Zero ? "neg" : x == T.Zero ? "zero" : "pos"; public static T Dot<T>(T[] a, T[] b) where T : System.Numerics.INumber<T> => a.Zip(b, (x, y) => x * y).Aggregate(T.Zero, (x, y) => x + y); }
        public class Bag<T> : IEnumerable<T> { readonly List<T> _l = new(); public string Log = ""; public void Add(T x) { _l.Add(x); Log += "+" + x; } public int Count => _l.Count; public T this[Index i] => _l[i]; public T[] this[Range r] => _l.ToArray()[r]; public IEnumerator<T> GetEnumerator() => _l.GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        public struct SBag : IEnumerable<int> { int _n; public void Add(int x) => _n += x; public int N => _n; public IEnumerator<int> GetEnumerator() { yield return _n; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        public class Cnt { public int Reads; public int Length { get { Reads++; return 3; } } public int this[int i] => i * 10; }
        """;

    [Theory]
    [InlineData("coll", """
        Bag<double> b = [1, 2.5, .. new[] { 3.5 }, 'a']; L(b.Log); L("" + b.Count); Bag<string> e = []; L("" + e.Count); SBag s = [1, 2, 3]; L("" + s.N); SortedSet<string> ss = ["b", "a", .. e]; L(string.Join(",", ss)); System.Collections.ObjectModel.ObservableCollection<int?> oc = [1, null]; L("" + oc.Count); void F(Bag<int> x) => L(x.Log); F([1, 2]); Bag<int>? nn = [4]; L("" + nn.Count);
        """)]
    [InlineData("coll2", """
        System.Collections.Immutable.ImmutableArray<int> a = [1, 2]; L("" + a.Length); System.Collections.Immutable.ImmutableList<int> l = [1, 2, 3]; L("" + l.Count); System.Collections.Immutable.ImmutableHashSet<int> h = [1, 1]; L("" + h.Count); L("" + System.Collections.Frozen.FrozenSet.Create<int>(new[] { 1, 2, 3 }).Count);
        """)]
    [InlineData("coll3", """
        int[] nul = null!; M(() => { Bag<int> b = [1, .. nul]; return b.Log; }); M(() => { SortedSet<int> b = [.. nul]; return "" + b.Count; }); IEnumerable<int> q = null!; M(() => { Bag<int> b = [.. q]; return b.Log; });
        """)]
    [InlineData("pat", """
        Bag<int> b = [1, 2, 3, 4]; L("" + (b is [1, .., 4])); L("" + (b is [_, var x, .. var r] ? x + ":" + r.Length : "no")); L("" + (b is [.., 5])); L("" + (b is [1, .. [2, 3], 4])); L("" + (b is { Count: 4 } and [1, ..] w ? w.Log : "")); Bag<int>? n = null; L("" + (n is [])); L("" + (n is not [..]));
        """)]
    [InlineData("pat2", """
        var c = new Cnt(); L("" + (c is [0, 10, 20])); L("" + c.Reads); L("" + (c is [.., 20])); L("" + (c switch { [1, ..] => "a", [_, 10, ..] and [.., var z] => "b" + z, _ => "c" }));
        """)]
    [InlineData("pat3", """
        char oq = (char)0;
        System.Collections.ObjectModel.ObservableCollection<int> oo = new() { 1, 2 }; L("" + (oo is [1, var y] ? y : 0)); System.Collections.Immutable.ImmutableArray<int> a = System.Collections.Immutable.ImmutableArray.Create(1, 2, 3); L("" + (a is [1, .., 3])); System.Collections.Immutable.ImmutableList<int> l = System.Collections.Immutable.ImmutableList.Create(1, 2, 3); L("" + (l is [_, 2, _])); var cc = new System.Collections.ObjectModel.Collection<string> { "a" }; L("" + (cc is ["a"]));
        """)]
    [InlineData("iface", """
        L("" + Mo.Sum(new Eur(1), new Eur(4))); L("" + Mo.Less(new Eur(1), new Eur(4))); L(Mo.Tag<Eur>()); L("" + Mo.Neg(new Eur(3)));
        """)]
    [InlineData("iface2", """
        L(IUtil.Hi("bo")); L("" + IUtil.Two); L(IUtil.K); IUtil u = new Ut(); L(u.D());
        """)]
    [InlineData("iface3", """
        L("" + IUtil.Next); IUtil.Next++; L("" + IUtil.Next);
        """)]
    [InlineData("vec", """
        L("" + Ad.Sum(new[] { new Vec { X = 1 }, new Vec { X = 2 } }).X); L("" + Ad.Sum(new[] { 1, 2 })); L("" + Ad.Sum(new[] { 1.5m, 2 })); L("" + Ad.P<int>("42") + Ad.P<double>("4.5") + Ad.P<long>("7") + Ad.P<decimal>("1.50")); M(() => "" + Ad.P<int>("x"));
        """)]
    [InlineData("gen", """
        L("" + Ad.Pw(2, 10)); L("" + Ad.Pw(2L, 40)); L("" + Ad.Pw(1.5, 3)); L("" + Ad.Pw((byte)3, 6)); L("" + Ad.Nu<int>(1, 2)); L("" + (Ad.Nu<int>(null, 2) is null)); L("" + Ad.Mean(new[] { 1, 2 })); L("" + Ad.Mean(new[] { 1m, 2.5m })); L("" + Ad.Tw(3f)); L(Ad.Sg(-1) + Ad.Sg(0L) + Ad.Sg(2.5m)); L("" + Ad.Dot(new[] { 1, 2 }, new[] { 3, 4 }));
        """)]
    [InlineData("direct", """
        L("" + int.CreateSaturating(5e10)); L("" + byte.CreateTruncating(300)); M(() => "" + byte.CreateChecked(300)); L("" + int.CreateChecked(5L)); L("" + double.IsInteger(2.0) + int.IsEvenInteger(4) + int.IsNegative(-1)); L("" + long.Max(3, 4) + decimal.Max(1m, 2m)); L("" + float.IsNaN(float.NaN) + float.Round(2.345f, 2) + float.Sqrt(2f)); L("" + double.Clamp(5, 1, 3)); M(() => "" + double.Clamp(5, 3, 1)); L("" + int.Clamp(7, 0, 5) + int.Abs(-3) + int.Sign(-3)); L("" + MathF.Round(1.005f, 2) + MathF.Round(2.5f, MidpointRounding.AwayFromZero));
        """)]
    [InlineData("enum1", """
        object v = Co.Green; L("" + Enum.IsDefined(typeof(Co), (byte)2)); L("" + Enum.Parse(typeof(Fl), "X, Y")); L("" + Enum.TryParse(typeof(Co), "zz", out var r) + (r is null)); L("" + Enum.TryParse(typeof(Co), "blue", true, out r) + r); L("" + Enum.ToObject(typeof(Co), (byte)9)); L("" + Enum.GetName(typeof(Co), (byte)1)); M(() => "" + Enum.Parse(typeof(Co), "")); M(() => "" + Enum.Parse(typeof(Co), null!)); M(() => "" + Enum.IsDefined(typeof(Co), (string)null!)); L("" + Enum.IsDefined(typeof(Du), "B")); L("" + (Enum.TryParse(typeof(Co), "Red", out _)));
        """)]
    [InlineData("frozen", """
        var f = System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new[] { ("a", 1), ("B", 2) }, x => x.Item1, x => x.Item2, StringComparer.OrdinalIgnoreCase); L("" + f["A"] + f["b"] + f.ContainsKey("c")); M(() => "" + f["zz"]); M(() => "" + System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new[] { 1, 1 }, x => x)); L("" + System.Collections.Frozen.FrozenSet.ToFrozenSet(new[] { 1, 2 }).IsSubsetOf(new[] { 1, 2, 3 })); L("" + f.Count); L("" + System.Collections.Frozen.FrozenDictionary<int, int>.Empty.Count);
        """)]
    [InlineData("sha", """
        foreach (var n in new[] { 0, 1, 55, 56, 63, 64, 65, 119, 120, 1000 }) L(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Enumerable.Range(0, n).Select(i => (byte)(i * 7)).ToArray()))); using var s = System.Security.Cryptography.SHA256.Create(); L(Convert.ToHexString(s.ComputeHash(Encoding.UTF8.GetBytes("é")))); L(Convert.ToHexString(System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes("key"), Encoding.UTF8.GetBytes("msg")))); L(Convert.ToHexString(System.Security.Cryptography.HMACSHA256.HashData(new byte[100], new byte[3]))); M(() => "" + System.Security.Cryptography.SHA256.HashData((byte[])null!).Length); using var hm = new System.Security.Cryptography.HMACSHA256(new byte[] { 1, 2 }); L(Convert.ToBase64String(hm.ComputeHash(new byte[] { 3 })));
        """)]
    [InlineData("rng", """
        M(() => "" + System.Security.Cryptography.RandomNumberGenerator.GetBytes(-1).Length); L("" + System.Security.Cryptography.RandomNumberGenerator.GetBytes(70000).Length); M(() => "" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(5, 5)); var b = new byte[8]; System.Security.Cryptography.RandomNumberGenerator.Fill(b); L("" + b.Any(x => x != 0)); using var g = System.Security.Cryptography.RandomNumberGenerator.Create(); g.GetBytes(b); L("" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MinValue, int.MaxValue).GetType().Name); L("" + System.Security.Cryptography.RandomNumberGenerator.GetHexString(5, true).All(c => "0123456789abcdef".Contains(c))); L("" + System.Security.Cryptography.RandomNumberGenerator.GetItems<int>(new[] { 1, 2 }, 4).Length); M(() => System.Security.Cryptography.RandomNumberGenerator.GetString("", 3)); var counts = new int[6]; for (var i = 0; i < 600; i++) counts[System.Security.Cryptography.RandomNumberGenerator.GetInt32(6)]++; L("" + counts.All(x => x > 40));
        """)]
    [InlineData("rnd", """
        var r = new Random(7); foreach (var n in new[] { 1, 2, 3, 4, 5, 8, 16, 100, 256, 257, 300 }) L(string.Join(",", r.GetItems(Enumerable.Range(0, n).ToArray(), 9))); M(() => "" + r.GetItems(new int[0], 1)); M(() => "" + r.GetItems(new[] { 1 }, -1)); L("" + r.Next()); L(new string(new Random(3).GetItems<char>("abcdef", 10))); var big = new Random(9).GetItems(new[] { 1, 2, 3, 4 }, 700); L("" + big.Sum() + big[^1]);
        """)]
    [InlineData("search", """
        var l = new List<string> { "a", "B", "c" }; L("" + l.BinarySearch("b", StringComparer.OrdinalIgnoreCase)); M(() => "" + l.BinarySearch(-1, 1, "a", null)); M(() => "" + l.BinarySearch(0, -1, "a", null)); M(() => "" + l.BinarySearch(1, 5, "a", null)); L("" + Array.BinarySearch(new[] { 1, 2, 9 }, 1, 2, 9)); L("" + Array.BinarySearch(new[] { 9, 5, 1 }, 5, Comparer<int>.Create((a, b) => b - a))); M(() => "" + Array.BinarySearch(new[] { 1, 2 }, 1, Comparer<int>.Create((a, b) => throw new Exception("z")))); M(() => { Array.ForEach((int[])null!, x => { }); return ""; }); M(() => { Array.ForEach(new[] { 1 }, null!); return ""; }); M(() => "" + Array.BinarySearch(new[] { 1, 2 }, -1, 1, 1));
        """)]
    [InlineData("hash", """
        var h = new HashCode(); h.Add("x", StringComparer.OrdinalIgnoreCase); var g = new HashCode(); g.Add("X", StringComparer.OrdinalIgnoreCase); L("" + (h.ToHashCode() == g.ToHashCode())); var k = h; k.Add(1); L("" + (k.ToHashCode() == h.ToHashCode())); HashCode z = default; z.Add<string?>(null); L("" + (z.ToHashCode() == new HashCode().ToHashCode())); L("" + (HashCode.Combine(1, 2) == HashCode.Combine(1, 2)));
        """)]
    [InlineData("chan", """
        var c = System.Threading.Channels.Channel.CreateBounded<int>(new System.Threading.Channels.BoundedChannelOptions(2) { FullMode = System.Threading.Channels.BoundedChannelFullMode.DropOldest }); for (var i = 0; i < 5; i++) L("" + c.Writer.TryWrite(i)); c.Writer.Complete(); await foreach (var x in c.Reader.ReadAllAsync()) L("" + x); M(() => { c.Writer.Complete(); return ""; }); await c.Reader.Completion; L("" + c.Reader.Completion.IsCompleted); try { await c.Writer.WriteAsync(1); } catch (System.Threading.Channels.ChannelClosedException e) { L(e.Message); }
        """)]
    [InlineData("chan2", """
        var c = System.Threading.Channels.Channel.CreateBounded<int>(1); var log = new List<string>(); async Task Prod() { for (var i = 0; i < 4; i++) { await c.Writer.WriteAsync(i); lock (log) log.Add("w" + i); } c.Writer.Complete(new InvalidOperationException("done")); } var p = Prod(); var sum = 0; try { while (true) { await Task.Delay(5); sum += await c.Reader.ReadAsync(); } } catch (Exception e) { L(e.GetType().Name + e.Message + e.InnerException?.Message); } await p; L("" + sum + log.Count); try { await c.Reader.Completion; } catch (Exception e) { L(e.GetType().Name + e.Message); }
        """)]
    [InlineData("chan3", """
        var c = System.Threading.Channels.Channel.CreateUnbounded<string>(); using var cts = new CancellationTokenSource(20); try { await c.Reader.ReadAsync(cts.Token); } catch (OperationCanceledException e) { L("cancel"); } try { await c.Reader.WaitToReadAsync(cts.Token); } catch (OperationCanceledException e) { L("cancel2" + e.GetType().Name); } var t = c.Reader.ReadAsync().AsTask(); c.Writer.TryWrite("z"); L(await t); System.Threading.Channels.ChannelReader<string> r = c; L("" + r.Count + r.TryPeek(out var pk) + r.CanCount); var w = c.Reader.WaitToReadAsync(); c.Writer.Complete(); L("" + await w); L("" + await c.Writer.WaitToWriteAsync());
        """)]
    public void AddedMore_run_as_in_dotnet(string name, string body) => SameElsewhere(name, AddedMoreTypes, body);

    // Every number type's members for generic code, with values at its ends.
    private const string NumbersTypes = """
        public static class Gm {
         public static string S<T>(Func<T> f) where T : System.Numerics.INumber<T> { try { return "" + f(); } catch (Exception e) { return e.GetType().Name; } }
         public static string B(params bool[] b) => string.Concat(b.Select(x => x ? "1" : "0"));
         public static string Ops<T>(T a, T b) where T : System.Numerics.INumber<T> { var c = a; c += b; c -= T.One; c *= b; var d = a; d++; ++d; d--; var e = -a; return S(() => a + b) + "|" + S(() => a - b) + "|" + S(() => a * b) + "|" + S(() => a / b) + "|" + S(() => a % b) + "|" + S(() => checked(a + b)) + "|" + S(() => checked(a - b)) + "|" + S(() => checked(a * b)) + "|" + S(() => checked(-a)) + "|" + S(() => +a) + "|" + c + "|" + d + "|" + e + "|" + B(a == b, a != b, a < b, a <= b, a > b, a >= b); }
         public static string Fns<T>(T a, T b) where T : System.Numerics.INumber<T> => S(() => T.Abs(a)) + "|" + T.Max(a, b) + "|" + T.Min(a, b) + "|" + T.MaxNumber(a, b) + "|" + T.MinNumber(a, b) + "|" + T.Clamp(a, T.Zero, T.One) + "|" + S(() => T.CreateChecked(T.IsNaN(a) ? 0 : T.Sign(a))) + "|" + T.Zero + T.One + T.AdditiveIdentity + T.MultiplicativeIdentity + T.Radix + "|" + B(T.IsZero(a), T.IsNegative(a), T.IsPositive(a), T.IsNaN(a), T.IsInfinity(a), T.IsFinite(a), T.IsPositiveInfinity(a), T.IsNegativeInfinity(a), T.IsInteger(a), T.IsEvenInteger(a), T.IsOddInteger(a), T.IsRealNumber(a));
         public static string Bits<T>(T a, T b) where T : System.Numerics.IBinaryInteger<T>, System.Numerics.IMinMaxValue<T> { var c = a; c <<= 3; c |= b; c ^= T.One; c >>= 1; c &= ~b; return (a & b) + "|" + (a | b) + "|" + (a ^ b) + "|" + (~a) + "|" + (a << 5) + "|" + (a << 35) + "|" + (a >> 2) + "|" + (a >>> 2) + "|" + (a >>> 33) + "|" + c + "|" + T.MinValue + "|" + T.MaxValue; }
         public static string From<T, U>(U u) where T : System.Numerics.INumber<T> where U : System.Numerics.INumber<U> => S(() => T.CreateChecked(u)) + "|" + T.CreateSaturating(u) + "|" + T.CreateTruncating(u);
         public static string Fl<T>(T a) where T : System.Numerics.IFloatingPointIeee754<T> => T.Floor(a) + "|" + T.Ceiling(a) + "|" + T.Round(a) + "|" + T.Truncate(a) + "|" + T.Sqrt(a) + "|" + T.Pi + T.E + T.Tau + "|" + ""+T.Epsilon + T.NaN + T.PositiveInfinity + T.NegativeInfinity + "|" + T.Round(a, 1) + T.Round(a, MidpointRounding.AwayFromZero);
         public static string All<U>(U u) where U : System.Numerics.INumber<U> => From<sbyte, U>(u) + " " + From<byte, U>(u) + " " + From<short, U>(u) + " " + From<ushort, U>(u) + " " + From<int, U>(u) + " " + From<uint, U>(u) + " " + From<long, U>(u) + " " + From<ulong, U>(u) + " " + From<float, U>(u) + " " + From<double, U>(u) + " " + S(() => decimal.CreateChecked(u)) + decimal.CreateSaturating(u) + decimal.CreateTruncating(u);
        }
        """;

    [Theory]
    [InlineData("Ops_sbyte", """
        L(Gm.Ops((sbyte)-128, (sbyte)-128)); L(Gm.Ops((sbyte)-128, (sbyte)127)); L(Gm.Ops((sbyte)-128, (sbyte)0)); L(Gm.Ops((sbyte)-128, (sbyte)-7)); L(Gm.Ops((sbyte)-128, (sbyte)3)); L(Gm.Ops((sbyte)127, (sbyte)-128)); L(Gm.Ops((sbyte)127, (sbyte)127)); L(Gm.Ops((sbyte)127, (sbyte)0)); L(Gm.Ops((sbyte)127, (sbyte)-7)); L(Gm.Ops((sbyte)127, (sbyte)3)); L(Gm.Ops((sbyte)0, (sbyte)-128)); L(Gm.Ops((sbyte)0, (sbyte)127)); L(Gm.Ops((sbyte)0, (sbyte)0)); L(Gm.Ops((sbyte)0, (sbyte)-7)); L(Gm.Ops((sbyte)0, (sbyte)3)); L(Gm.Ops((sbyte)-7, (sbyte)-128)); L(Gm.Ops((sbyte)-7, (sbyte)127)); L(Gm.Ops((sbyte)-7, (sbyte)0)); L(Gm.Ops((sbyte)-7, (sbyte)-7)); L(Gm.Ops((sbyte)-7, (sbyte)3)); L(Gm.Ops((sbyte)3, (sbyte)-128)); L(Gm.Ops((sbyte)3, (sbyte)127)); L(Gm.Ops((sbyte)3, (sbyte)0)); L(Gm.Ops((sbyte)3, (sbyte)-7)); L(Gm.Ops((sbyte)3, (sbyte)3));
        """)]
    [InlineData("Fns_sbyte", """
        L(Gm.Fns((sbyte)-128, (sbyte)-128)); L(Gm.Fns((sbyte)-128, (sbyte)127)); L(Gm.Fns((sbyte)-128, (sbyte)0)); L(Gm.Fns((sbyte)-128, (sbyte)-7)); L(Gm.Fns((sbyte)-128, (sbyte)3)); L(Gm.Fns((sbyte)127, (sbyte)-128)); L(Gm.Fns((sbyte)127, (sbyte)127)); L(Gm.Fns((sbyte)127, (sbyte)0)); L(Gm.Fns((sbyte)127, (sbyte)-7)); L(Gm.Fns((sbyte)127, (sbyte)3)); L(Gm.Fns((sbyte)0, (sbyte)-128)); L(Gm.Fns((sbyte)0, (sbyte)127)); L(Gm.Fns((sbyte)0, (sbyte)0)); L(Gm.Fns((sbyte)0, (sbyte)-7)); L(Gm.Fns((sbyte)0, (sbyte)3)); L(Gm.Fns((sbyte)-7, (sbyte)-128)); L(Gm.Fns((sbyte)-7, (sbyte)127)); L(Gm.Fns((sbyte)-7, (sbyte)0)); L(Gm.Fns((sbyte)-7, (sbyte)-7)); L(Gm.Fns((sbyte)-7, (sbyte)3)); L(Gm.Fns((sbyte)3, (sbyte)-128)); L(Gm.Fns((sbyte)3, (sbyte)127)); L(Gm.Fns((sbyte)3, (sbyte)0)); L(Gm.Fns((sbyte)3, (sbyte)-7)); L(Gm.Fns((sbyte)3, (sbyte)3));
        """)]
    [InlineData("Bits_sbyte", """
        L(Gm.Bits((sbyte)-128, (sbyte)-128)); L(Gm.Bits((sbyte)-128, (sbyte)127)); L(Gm.Bits((sbyte)-128, (sbyte)0)); L(Gm.Bits((sbyte)-128, (sbyte)-7)); L(Gm.Bits((sbyte)-128, (sbyte)3)); L(Gm.Bits((sbyte)127, (sbyte)-128)); L(Gm.Bits((sbyte)127, (sbyte)127)); L(Gm.Bits((sbyte)127, (sbyte)0)); L(Gm.Bits((sbyte)127, (sbyte)-7)); L(Gm.Bits((sbyte)127, (sbyte)3)); L(Gm.Bits((sbyte)0, (sbyte)-128)); L(Gm.Bits((sbyte)0, (sbyte)127)); L(Gm.Bits((sbyte)0, (sbyte)0)); L(Gm.Bits((sbyte)0, (sbyte)-7)); L(Gm.Bits((sbyte)0, (sbyte)3)); L(Gm.Bits((sbyte)-7, (sbyte)-128)); L(Gm.Bits((sbyte)-7, (sbyte)127)); L(Gm.Bits((sbyte)-7, (sbyte)0)); L(Gm.Bits((sbyte)-7, (sbyte)-7)); L(Gm.Bits((sbyte)-7, (sbyte)3)); L(Gm.Bits((sbyte)3, (sbyte)-128)); L(Gm.Bits((sbyte)3, (sbyte)127)); L(Gm.Bits((sbyte)3, (sbyte)0)); L(Gm.Bits((sbyte)3, (sbyte)-7)); L(Gm.Bits((sbyte)3, (sbyte)3));
        """)]
    [InlineData("All_sbyte", """
        L(Gm.All((sbyte)-128)); L(Gm.All((sbyte)127)); L(Gm.All((sbyte)0)); L(Gm.All((sbyte)-7)); L(Gm.All((sbyte)3));
        """)]
    [InlineData("Ops_byte", """
        L(Gm.Ops((byte)255, (byte)255)); L(Gm.Ops((byte)255, (byte)0)); L(Gm.Ops((byte)255, (byte)7)); L(Gm.Ops((byte)255, (byte)200)); L(Gm.Ops((byte)0, (byte)255)); L(Gm.Ops((byte)0, (byte)0)); L(Gm.Ops((byte)0, (byte)7)); L(Gm.Ops((byte)0, (byte)200)); L(Gm.Ops((byte)7, (byte)255)); L(Gm.Ops((byte)7, (byte)0)); L(Gm.Ops((byte)7, (byte)7)); L(Gm.Ops((byte)7, (byte)200)); L(Gm.Ops((byte)200, (byte)255)); L(Gm.Ops((byte)200, (byte)0)); L(Gm.Ops((byte)200, (byte)7)); L(Gm.Ops((byte)200, (byte)200));
        """)]
    [InlineData("Fns_byte", """
        L(Gm.Fns((byte)255, (byte)255)); L(Gm.Fns((byte)255, (byte)0)); L(Gm.Fns((byte)255, (byte)7)); L(Gm.Fns((byte)255, (byte)200)); L(Gm.Fns((byte)0, (byte)255)); L(Gm.Fns((byte)0, (byte)0)); L(Gm.Fns((byte)0, (byte)7)); L(Gm.Fns((byte)0, (byte)200)); L(Gm.Fns((byte)7, (byte)255)); L(Gm.Fns((byte)7, (byte)0)); L(Gm.Fns((byte)7, (byte)7)); L(Gm.Fns((byte)7, (byte)200)); L(Gm.Fns((byte)200, (byte)255)); L(Gm.Fns((byte)200, (byte)0)); L(Gm.Fns((byte)200, (byte)7)); L(Gm.Fns((byte)200, (byte)200));
        """)]
    [InlineData("Bits_byte", """
        L(Gm.Bits((byte)255, (byte)255)); L(Gm.Bits((byte)255, (byte)0)); L(Gm.Bits((byte)255, (byte)7)); L(Gm.Bits((byte)255, (byte)200)); L(Gm.Bits((byte)0, (byte)255)); L(Gm.Bits((byte)0, (byte)0)); L(Gm.Bits((byte)0, (byte)7)); L(Gm.Bits((byte)0, (byte)200)); L(Gm.Bits((byte)7, (byte)255)); L(Gm.Bits((byte)7, (byte)0)); L(Gm.Bits((byte)7, (byte)7)); L(Gm.Bits((byte)7, (byte)200)); L(Gm.Bits((byte)200, (byte)255)); L(Gm.Bits((byte)200, (byte)0)); L(Gm.Bits((byte)200, (byte)7)); L(Gm.Bits((byte)200, (byte)200));
        """)]
    [InlineData("All_byte", """
        L(Gm.All((byte)255)); L(Gm.All((byte)0)); L(Gm.All((byte)7)); L(Gm.All((byte)200));
        """)]
    [InlineData("Ops_short", """
        L(Gm.Ops(short.MinValue, short.MinValue)); L(Gm.Ops(short.MinValue, short.MaxValue)); L(Gm.Ops(short.MinValue, (short)-300)); L(Gm.Ops(short.MinValue, (short)5)); L(Gm.Ops(short.MaxValue, short.MinValue)); L(Gm.Ops(short.MaxValue, short.MaxValue)); L(Gm.Ops(short.MaxValue, (short)-300)); L(Gm.Ops(short.MaxValue, (short)5)); L(Gm.Ops((short)-300, short.MinValue)); L(Gm.Ops((short)-300, short.MaxValue)); L(Gm.Ops((short)-300, (short)-300)); L(Gm.Ops((short)-300, (short)5)); L(Gm.Ops((short)5, short.MinValue)); L(Gm.Ops((short)5, short.MaxValue)); L(Gm.Ops((short)5, (short)-300)); L(Gm.Ops((short)5, (short)5));
        """)]
    [InlineData("Fns_short", """
        L(Gm.Fns(short.MinValue, short.MinValue)); L(Gm.Fns(short.MinValue, short.MaxValue)); L(Gm.Fns(short.MinValue, (short)-300)); L(Gm.Fns(short.MinValue, (short)5)); L(Gm.Fns(short.MaxValue, short.MinValue)); L(Gm.Fns(short.MaxValue, short.MaxValue)); L(Gm.Fns(short.MaxValue, (short)-300)); L(Gm.Fns(short.MaxValue, (short)5)); L(Gm.Fns((short)-300, short.MinValue)); L(Gm.Fns((short)-300, short.MaxValue)); L(Gm.Fns((short)-300, (short)-300)); L(Gm.Fns((short)-300, (short)5)); L(Gm.Fns((short)5, short.MinValue)); L(Gm.Fns((short)5, short.MaxValue)); L(Gm.Fns((short)5, (short)-300)); L(Gm.Fns((short)5, (short)5));
        """)]
    [InlineData("Bits_short", """
        L(Gm.Bits(short.MinValue, short.MinValue)); L(Gm.Bits(short.MinValue, short.MaxValue)); L(Gm.Bits(short.MinValue, (short)-300)); L(Gm.Bits(short.MinValue, (short)5)); L(Gm.Bits(short.MaxValue, short.MinValue)); L(Gm.Bits(short.MaxValue, short.MaxValue)); L(Gm.Bits(short.MaxValue, (short)-300)); L(Gm.Bits(short.MaxValue, (short)5)); L(Gm.Bits((short)-300, short.MinValue)); L(Gm.Bits((short)-300, short.MaxValue)); L(Gm.Bits((short)-300, (short)-300)); L(Gm.Bits((short)-300, (short)5)); L(Gm.Bits((short)5, short.MinValue)); L(Gm.Bits((short)5, short.MaxValue)); L(Gm.Bits((short)5, (short)-300)); L(Gm.Bits((short)5, (short)5));
        """)]
    [InlineData("All_short", """
        L(Gm.All(short.MinValue)); L(Gm.All(short.MaxValue)); L(Gm.All((short)-300)); L(Gm.All((short)5));
        """)]
    [InlineData("Ops_ushort", """
        L(Gm.Ops(ushort.MaxValue, ushort.MaxValue)); L(Gm.Ops(ushort.MaxValue, (ushort)0)); L(Gm.Ops(ushort.MaxValue, (ushort)40000)); L(Gm.Ops(ushort.MaxValue, (ushort)3)); L(Gm.Ops((ushort)0, ushort.MaxValue)); L(Gm.Ops((ushort)0, (ushort)0)); L(Gm.Ops((ushort)0, (ushort)40000)); L(Gm.Ops((ushort)0, (ushort)3)); L(Gm.Ops((ushort)40000, ushort.MaxValue)); L(Gm.Ops((ushort)40000, (ushort)0)); L(Gm.Ops((ushort)40000, (ushort)40000)); L(Gm.Ops((ushort)40000, (ushort)3)); L(Gm.Ops((ushort)3, ushort.MaxValue)); L(Gm.Ops((ushort)3, (ushort)0)); L(Gm.Ops((ushort)3, (ushort)40000)); L(Gm.Ops((ushort)3, (ushort)3));
        """)]
    [InlineData("Fns_ushort", """
        L(Gm.Fns(ushort.MaxValue, ushort.MaxValue)); L(Gm.Fns(ushort.MaxValue, (ushort)0)); L(Gm.Fns(ushort.MaxValue, (ushort)40000)); L(Gm.Fns(ushort.MaxValue, (ushort)3)); L(Gm.Fns((ushort)0, ushort.MaxValue)); L(Gm.Fns((ushort)0, (ushort)0)); L(Gm.Fns((ushort)0, (ushort)40000)); L(Gm.Fns((ushort)0, (ushort)3)); L(Gm.Fns((ushort)40000, ushort.MaxValue)); L(Gm.Fns((ushort)40000, (ushort)0)); L(Gm.Fns((ushort)40000, (ushort)40000)); L(Gm.Fns((ushort)40000, (ushort)3)); L(Gm.Fns((ushort)3, ushort.MaxValue)); L(Gm.Fns((ushort)3, (ushort)0)); L(Gm.Fns((ushort)3, (ushort)40000)); L(Gm.Fns((ushort)3, (ushort)3));
        """)]
    [InlineData("Bits_ushort", """
        L(Gm.Bits(ushort.MaxValue, ushort.MaxValue)); L(Gm.Bits(ushort.MaxValue, (ushort)0)); L(Gm.Bits(ushort.MaxValue, (ushort)40000)); L(Gm.Bits(ushort.MaxValue, (ushort)3)); L(Gm.Bits((ushort)0, ushort.MaxValue)); L(Gm.Bits((ushort)0, (ushort)0)); L(Gm.Bits((ushort)0, (ushort)40000)); L(Gm.Bits((ushort)0, (ushort)3)); L(Gm.Bits((ushort)40000, ushort.MaxValue)); L(Gm.Bits((ushort)40000, (ushort)0)); L(Gm.Bits((ushort)40000, (ushort)40000)); L(Gm.Bits((ushort)40000, (ushort)3)); L(Gm.Bits((ushort)3, ushort.MaxValue)); L(Gm.Bits((ushort)3, (ushort)0)); L(Gm.Bits((ushort)3, (ushort)40000)); L(Gm.Bits((ushort)3, (ushort)3));
        """)]
    [InlineData("All_ushort", """
        L(Gm.All(ushort.MaxValue)); L(Gm.All((ushort)0)); L(Gm.All((ushort)40000)); L(Gm.All((ushort)3));
        """)]
    [InlineData("Ops_int", """
        L(Gm.Ops(int.MinValue, int.MinValue)); L(Gm.Ops(int.MinValue, int.MaxValue)); L(Gm.Ops(int.MinValue, 0)); L(Gm.Ops(int.MinValue, -1)); L(Gm.Ops(int.MinValue, 7)); L(Gm.Ops(int.MinValue, 40000)); L(Gm.Ops(int.MaxValue, int.MinValue)); L(Gm.Ops(int.MaxValue, int.MaxValue)); L(Gm.Ops(int.MaxValue, 0)); L(Gm.Ops(int.MaxValue, -1)); L(Gm.Ops(int.MaxValue, 7)); L(Gm.Ops(int.MaxValue, 40000)); L(Gm.Ops(0, int.MinValue)); L(Gm.Ops(0, int.MaxValue)); L(Gm.Ops(0, 0)); L(Gm.Ops(0, -1)); L(Gm.Ops(0, 7)); L(Gm.Ops(0, 40000)); L(Gm.Ops(-1, int.MinValue)); L(Gm.Ops(-1, int.MaxValue)); L(Gm.Ops(-1, 0)); L(Gm.Ops(-1, -1)); L(Gm.Ops(-1, 7)); L(Gm.Ops(-1, 40000)); L(Gm.Ops(7, int.MinValue)); L(Gm.Ops(7, int.MaxValue)); L(Gm.Ops(7, 0)); L(Gm.Ops(7, -1)); L(Gm.Ops(7, 7)); L(Gm.Ops(7, 40000)); L(Gm.Ops(40000, int.MinValue)); L(Gm.Ops(40000, int.MaxValue)); L(Gm.Ops(40000, 0)); L(Gm.Ops(40000, -1)); L(Gm.Ops(40000, 7)); L(Gm.Ops(40000, 40000));
        """)]
    [InlineData("Fns_int", """
        L(Gm.Fns(int.MinValue, int.MinValue)); L(Gm.Fns(int.MinValue, int.MaxValue)); L(Gm.Fns(int.MinValue, 0)); L(Gm.Fns(int.MinValue, -1)); L(Gm.Fns(int.MinValue, 7)); L(Gm.Fns(int.MinValue, 40000)); L(Gm.Fns(int.MaxValue, int.MinValue)); L(Gm.Fns(int.MaxValue, int.MaxValue)); L(Gm.Fns(int.MaxValue, 0)); L(Gm.Fns(int.MaxValue, -1)); L(Gm.Fns(int.MaxValue, 7)); L(Gm.Fns(int.MaxValue, 40000)); L(Gm.Fns(0, int.MinValue)); L(Gm.Fns(0, int.MaxValue)); L(Gm.Fns(0, 0)); L(Gm.Fns(0, -1)); L(Gm.Fns(0, 7)); L(Gm.Fns(0, 40000)); L(Gm.Fns(-1, int.MinValue)); L(Gm.Fns(-1, int.MaxValue)); L(Gm.Fns(-1, 0)); L(Gm.Fns(-1, -1)); L(Gm.Fns(-1, 7)); L(Gm.Fns(-1, 40000)); L(Gm.Fns(7, int.MinValue)); L(Gm.Fns(7, int.MaxValue)); L(Gm.Fns(7, 0)); L(Gm.Fns(7, -1)); L(Gm.Fns(7, 7)); L(Gm.Fns(7, 40000)); L(Gm.Fns(40000, int.MinValue)); L(Gm.Fns(40000, int.MaxValue)); L(Gm.Fns(40000, 0)); L(Gm.Fns(40000, -1)); L(Gm.Fns(40000, 7)); L(Gm.Fns(40000, 40000));
        """)]
    [InlineData("Bits_int", """
        L(Gm.Bits(int.MinValue, int.MinValue)); L(Gm.Bits(int.MinValue, int.MaxValue)); L(Gm.Bits(int.MinValue, 0)); L(Gm.Bits(int.MinValue, -1)); L(Gm.Bits(int.MinValue, 7)); L(Gm.Bits(int.MinValue, 40000)); L(Gm.Bits(int.MaxValue, int.MinValue)); L(Gm.Bits(int.MaxValue, int.MaxValue)); L(Gm.Bits(int.MaxValue, 0)); L(Gm.Bits(int.MaxValue, -1)); L(Gm.Bits(int.MaxValue, 7)); L(Gm.Bits(int.MaxValue, 40000)); L(Gm.Bits(0, int.MinValue)); L(Gm.Bits(0, int.MaxValue)); L(Gm.Bits(0, 0)); L(Gm.Bits(0, -1)); L(Gm.Bits(0, 7)); L(Gm.Bits(0, 40000)); L(Gm.Bits(-1, int.MinValue)); L(Gm.Bits(-1, int.MaxValue)); L(Gm.Bits(-1, 0)); L(Gm.Bits(-1, -1)); L(Gm.Bits(-1, 7)); L(Gm.Bits(-1, 40000)); L(Gm.Bits(7, int.MinValue)); L(Gm.Bits(7, int.MaxValue)); L(Gm.Bits(7, 0)); L(Gm.Bits(7, -1)); L(Gm.Bits(7, 7)); L(Gm.Bits(7, 40000)); L(Gm.Bits(40000, int.MinValue)); L(Gm.Bits(40000, int.MaxValue)); L(Gm.Bits(40000, 0)); L(Gm.Bits(40000, -1)); L(Gm.Bits(40000, 7)); L(Gm.Bits(40000, 40000));
        """)]
    [InlineData("All_int", """
        L(Gm.All(int.MinValue)); L(Gm.All(int.MaxValue)); L(Gm.All(0)); L(Gm.All(-1)); L(Gm.All(7)); L(Gm.All(40000));
        """)]
    [InlineData("Ops_uint", """
        L(Gm.Ops(uint.MaxValue, uint.MaxValue)); L(Gm.Ops(uint.MaxValue, 0u)); L(Gm.Ops(uint.MaxValue, 3000000000u)); L(Gm.Ops(uint.MaxValue, 5u)); L(Gm.Ops(0u, uint.MaxValue)); L(Gm.Ops(0u, 0u)); L(Gm.Ops(0u, 3000000000u)); L(Gm.Ops(0u, 5u)); L(Gm.Ops(3000000000u, uint.MaxValue)); L(Gm.Ops(3000000000u, 0u)); L(Gm.Ops(3000000000u, 3000000000u)); L(Gm.Ops(3000000000u, 5u)); L(Gm.Ops(5u, uint.MaxValue)); L(Gm.Ops(5u, 0u)); L(Gm.Ops(5u, 3000000000u)); L(Gm.Ops(5u, 5u));
        """)]
    [InlineData("Fns_uint", """
        L(Gm.Fns(uint.MaxValue, uint.MaxValue)); L(Gm.Fns(uint.MaxValue, 0u)); L(Gm.Fns(uint.MaxValue, 3000000000u)); L(Gm.Fns(uint.MaxValue, 5u)); L(Gm.Fns(0u, uint.MaxValue)); L(Gm.Fns(0u, 0u)); L(Gm.Fns(0u, 3000000000u)); L(Gm.Fns(0u, 5u)); L(Gm.Fns(3000000000u, uint.MaxValue)); L(Gm.Fns(3000000000u, 0u)); L(Gm.Fns(3000000000u, 3000000000u)); L(Gm.Fns(3000000000u, 5u)); L(Gm.Fns(5u, uint.MaxValue)); L(Gm.Fns(5u, 0u)); L(Gm.Fns(5u, 3000000000u)); L(Gm.Fns(5u, 5u));
        """)]
    [InlineData("Bits_uint", """
        L(Gm.Bits(uint.MaxValue, uint.MaxValue)); L(Gm.Bits(uint.MaxValue, 0u)); L(Gm.Bits(uint.MaxValue, 3000000000u)); L(Gm.Bits(uint.MaxValue, 5u)); L(Gm.Bits(0u, uint.MaxValue)); L(Gm.Bits(0u, 0u)); L(Gm.Bits(0u, 3000000000u)); L(Gm.Bits(0u, 5u)); L(Gm.Bits(3000000000u, uint.MaxValue)); L(Gm.Bits(3000000000u, 0u)); L(Gm.Bits(3000000000u, 3000000000u)); L(Gm.Bits(3000000000u, 5u)); L(Gm.Bits(5u, uint.MaxValue)); L(Gm.Bits(5u, 0u)); L(Gm.Bits(5u, 3000000000u)); L(Gm.Bits(5u, 5u));
        """)]
    [InlineData("All_uint", """
        L(Gm.All(uint.MaxValue)); L(Gm.All(0u)); L(Gm.All(3000000000u)); L(Gm.All(5u));
        """)]
    [InlineData("Ops_long", """
        L(Gm.Ops(long.MinValue, long.MinValue)); L(Gm.Ops(long.MinValue, long.MaxValue)); L(Gm.Ops(long.MinValue, 0L)); L(Gm.Ops(long.MinValue, -1L)); L(Gm.Ops(long.MinValue, 5000000000L)); L(Gm.Ops(long.MaxValue, long.MinValue)); L(Gm.Ops(long.MaxValue, long.MaxValue)); L(Gm.Ops(long.MaxValue, 0L)); L(Gm.Ops(long.MaxValue, -1L)); L(Gm.Ops(long.MaxValue, 5000000000L)); L(Gm.Ops(0L, long.MinValue)); L(Gm.Ops(0L, long.MaxValue)); L(Gm.Ops(0L, 0L)); L(Gm.Ops(0L, -1L)); L(Gm.Ops(0L, 5000000000L)); L(Gm.Ops(-1L, long.MinValue)); L(Gm.Ops(-1L, long.MaxValue)); L(Gm.Ops(-1L, 0L)); L(Gm.Ops(-1L, -1L)); L(Gm.Ops(-1L, 5000000000L)); L(Gm.Ops(5000000000L, long.MinValue)); L(Gm.Ops(5000000000L, long.MaxValue)); L(Gm.Ops(5000000000L, 0L)); L(Gm.Ops(5000000000L, -1L)); L(Gm.Ops(5000000000L, 5000000000L));
        """)]
    [InlineData("Fns_long", """
        L(Gm.Fns(long.MinValue, long.MinValue)); L(Gm.Fns(long.MinValue, long.MaxValue)); L(Gm.Fns(long.MinValue, 0L)); L(Gm.Fns(long.MinValue, -1L)); L(Gm.Fns(long.MinValue, 5000000000L)); L(Gm.Fns(long.MaxValue, long.MinValue)); L(Gm.Fns(long.MaxValue, long.MaxValue)); L(Gm.Fns(long.MaxValue, 0L)); L(Gm.Fns(long.MaxValue, -1L)); L(Gm.Fns(long.MaxValue, 5000000000L)); L(Gm.Fns(0L, long.MinValue)); L(Gm.Fns(0L, long.MaxValue)); L(Gm.Fns(0L, 0L)); L(Gm.Fns(0L, -1L)); L(Gm.Fns(0L, 5000000000L)); L(Gm.Fns(-1L, long.MinValue)); L(Gm.Fns(-1L, long.MaxValue)); L(Gm.Fns(-1L, 0L)); L(Gm.Fns(-1L, -1L)); L(Gm.Fns(-1L, 5000000000L)); L(Gm.Fns(5000000000L, long.MinValue)); L(Gm.Fns(5000000000L, long.MaxValue)); L(Gm.Fns(5000000000L, 0L)); L(Gm.Fns(5000000000L, -1L)); L(Gm.Fns(5000000000L, 5000000000L));
        """)]
    [InlineData("Bits_long", """
        L(Gm.Bits(long.MinValue, long.MinValue)); L(Gm.Bits(long.MinValue, long.MaxValue)); L(Gm.Bits(long.MinValue, 0L)); L(Gm.Bits(long.MinValue, -1L)); L(Gm.Bits(long.MinValue, 5000000000L)); L(Gm.Bits(long.MaxValue, long.MinValue)); L(Gm.Bits(long.MaxValue, long.MaxValue)); L(Gm.Bits(long.MaxValue, 0L)); L(Gm.Bits(long.MaxValue, -1L)); L(Gm.Bits(long.MaxValue, 5000000000L)); L(Gm.Bits(0L, long.MinValue)); L(Gm.Bits(0L, long.MaxValue)); L(Gm.Bits(0L, 0L)); L(Gm.Bits(0L, -1L)); L(Gm.Bits(0L, 5000000000L)); L(Gm.Bits(-1L, long.MinValue)); L(Gm.Bits(-1L, long.MaxValue)); L(Gm.Bits(-1L, 0L)); L(Gm.Bits(-1L, -1L)); L(Gm.Bits(-1L, 5000000000L)); L(Gm.Bits(5000000000L, long.MinValue)); L(Gm.Bits(5000000000L, long.MaxValue)); L(Gm.Bits(5000000000L, 0L)); L(Gm.Bits(5000000000L, -1L)); L(Gm.Bits(5000000000L, 5000000000L));
        """)]
    [InlineData("All_long", """
        L(Gm.All(long.MinValue)); L(Gm.All(long.MaxValue)); L(Gm.All(0L)); L(Gm.All(-1L)); L(Gm.All(5000000000L));
        """)]
    [InlineData("Ops_ulong", """
        L(Gm.Ops(ulong.MaxValue, ulong.MaxValue)); L(Gm.Ops(ulong.MaxValue, 0UL)); L(Gm.Ops(ulong.MaxValue, 9UL)); L(Gm.Ops(ulong.MaxValue, 10000000000000000000UL)); L(Gm.Ops(0UL, ulong.MaxValue)); L(Gm.Ops(0UL, 0UL)); L(Gm.Ops(0UL, 9UL)); L(Gm.Ops(0UL, 10000000000000000000UL)); L(Gm.Ops(9UL, ulong.MaxValue)); L(Gm.Ops(9UL, 0UL)); L(Gm.Ops(9UL, 9UL)); L(Gm.Ops(9UL, 10000000000000000000UL)); L(Gm.Ops(10000000000000000000UL, ulong.MaxValue)); L(Gm.Ops(10000000000000000000UL, 0UL)); L(Gm.Ops(10000000000000000000UL, 9UL)); L(Gm.Ops(10000000000000000000UL, 10000000000000000000UL));
        """)]
    [InlineData("Fns_ulong", """
        L(Gm.Fns(ulong.MaxValue, ulong.MaxValue)); L(Gm.Fns(ulong.MaxValue, 0UL)); L(Gm.Fns(ulong.MaxValue, 9UL)); L(Gm.Fns(ulong.MaxValue, 10000000000000000000UL)); L(Gm.Fns(0UL, ulong.MaxValue)); L(Gm.Fns(0UL, 0UL)); L(Gm.Fns(0UL, 9UL)); L(Gm.Fns(0UL, 10000000000000000000UL)); L(Gm.Fns(9UL, ulong.MaxValue)); L(Gm.Fns(9UL, 0UL)); L(Gm.Fns(9UL, 9UL)); L(Gm.Fns(9UL, 10000000000000000000UL)); L(Gm.Fns(10000000000000000000UL, ulong.MaxValue)); L(Gm.Fns(10000000000000000000UL, 0UL)); L(Gm.Fns(10000000000000000000UL, 9UL)); L(Gm.Fns(10000000000000000000UL, 10000000000000000000UL));
        """)]
    [InlineData("Bits_ulong", """
        L(Gm.Bits(ulong.MaxValue, ulong.MaxValue)); L(Gm.Bits(ulong.MaxValue, 0UL)); L(Gm.Bits(ulong.MaxValue, 9UL)); L(Gm.Bits(ulong.MaxValue, 10000000000000000000UL)); L(Gm.Bits(0UL, ulong.MaxValue)); L(Gm.Bits(0UL, 0UL)); L(Gm.Bits(0UL, 9UL)); L(Gm.Bits(0UL, 10000000000000000000UL)); L(Gm.Bits(9UL, ulong.MaxValue)); L(Gm.Bits(9UL, 0UL)); L(Gm.Bits(9UL, 9UL)); L(Gm.Bits(9UL, 10000000000000000000UL)); L(Gm.Bits(10000000000000000000UL, ulong.MaxValue)); L(Gm.Bits(10000000000000000000UL, 0UL)); L(Gm.Bits(10000000000000000000UL, 9UL)); L(Gm.Bits(10000000000000000000UL, 10000000000000000000UL));
        """)]
    [InlineData("All_ulong", """
        L(Gm.All(ulong.MaxValue)); L(Gm.All(0UL)); L(Gm.All(9UL)); L(Gm.All(10000000000000000000UL));
        """)]
    [InlineData("Ops_float", """
        L(Gm.Ops(1.5f, 1.5f)); L(Gm.Ops(1.5f, -2.5f)); L(Gm.Ops(1.5f, float.NaN)); L(Gm.Ops(1.5f, float.PositiveInfinity)); L(Gm.Ops(1.5f, float.MaxValue)); L(Gm.Ops(1.5f, 0f)); L(Gm.Ops(1.5f, 300f)); L(Gm.Ops(1.5f, -0f)); L(Gm.Ops(-2.5f, 1.5f)); L(Gm.Ops(-2.5f, -2.5f)); L(Gm.Ops(-2.5f, float.NaN)); L(Gm.Ops(-2.5f, float.PositiveInfinity)); L(Gm.Ops(-2.5f, float.MaxValue)); L(Gm.Ops(-2.5f, 0f)); L(Gm.Ops(-2.5f, 300f)); L(Gm.Ops(-2.5f, -0f)); L(Gm.Ops(float.NaN, 1.5f)); L(Gm.Ops(float.NaN, -2.5f)); L(Gm.Ops(float.NaN, float.NaN)); L(Gm.Ops(float.NaN, float.PositiveInfinity)); L(Gm.Ops(float.NaN, float.MaxValue)); L(Gm.Ops(float.NaN, 0f)); L(Gm.Ops(float.NaN, 300f)); L(Gm.Ops(float.NaN, -0f)); L(Gm.Ops(float.PositiveInfinity, 1.5f)); L(Gm.Ops(float.PositiveInfinity, -2.5f)); L(Gm.Ops(float.PositiveInfinity, float.NaN)); L(Gm.Ops(float.PositiveInfinity, float.PositiveInfinity)); L(Gm.Ops(float.PositiveInfinity, float.MaxValue)); L(Gm.Ops(float.PositiveInfinity, 0f)); L(Gm.Ops(float.PositiveInfinity, 300f)); L(Gm.Ops(float.PositiveInfinity, -0f)); L(Gm.Ops(float.MaxValue, 1.5f)); L(Gm.Ops(float.MaxValue, -2.5f)); L(Gm.Ops(float.MaxValue, float.NaN)); L(Gm.Ops(float.MaxValue, float.PositiveInfinity)); L(Gm.Ops(float.MaxValue, float.MaxValue)); L(Gm.Ops(float.MaxValue, 0f)); L(Gm.Ops(float.MaxValue, 300f)); L(Gm.Ops(float.MaxValue, -0f)); L(Gm.Ops(0f, 1.5f)); L(Gm.Ops(0f, -2.5f)); L(Gm.Ops(0f, float.NaN)); L(Gm.Ops(0f, float.PositiveInfinity)); L(Gm.Ops(0f, float.MaxValue)); L(Gm.Ops(0f, 0f)); L(Gm.Ops(0f, 300f)); L(Gm.Ops(0f, -0f)); L(Gm.Ops(300f, 1.5f)); L(Gm.Ops(300f, -2.5f)); L(Gm.Ops(300f, float.NaN)); L(Gm.Ops(300f, float.PositiveInfinity)); L(Gm.Ops(300f, float.MaxValue)); L(Gm.Ops(300f, 0f)); L(Gm.Ops(300f, 300f)); L(Gm.Ops(300f, -0f)); L(Gm.Ops(-0f, 1.5f)); L(Gm.Ops(-0f, -2.5f)); L(Gm.Ops(-0f, float.NaN)); L(Gm.Ops(-0f, float.PositiveInfinity)); L(Gm.Ops(-0f, float.MaxValue)); L(Gm.Ops(-0f, 0f)); L(Gm.Ops(-0f, 300f)); L(Gm.Ops(-0f, -0f));
        """)]
    [InlineData("Fns_float", """
        L(Gm.Fns(1.5f, 1.5f)); L(Gm.Fns(1.5f, -2.5f)); L(Gm.Fns(1.5f, float.NaN)); L(Gm.Fns(1.5f, float.PositiveInfinity)); L(Gm.Fns(1.5f, float.MaxValue)); L(Gm.Fns(1.5f, 0f)); L(Gm.Fns(1.5f, 300f)); L(Gm.Fns(1.5f, -0f)); L(Gm.Fns(-2.5f, 1.5f)); L(Gm.Fns(-2.5f, -2.5f)); L(Gm.Fns(-2.5f, float.NaN)); L(Gm.Fns(-2.5f, float.PositiveInfinity)); L(Gm.Fns(-2.5f, float.MaxValue)); L(Gm.Fns(-2.5f, 0f)); L(Gm.Fns(-2.5f, 300f)); L(Gm.Fns(-2.5f, -0f)); L(Gm.Fns(float.NaN, 1.5f)); L(Gm.Fns(float.NaN, -2.5f)); L(Gm.Fns(float.NaN, float.NaN)); L(Gm.Fns(float.NaN, float.PositiveInfinity)); L(Gm.Fns(float.NaN, float.MaxValue)); L(Gm.Fns(float.NaN, 0f)); L(Gm.Fns(float.NaN, 300f)); L(Gm.Fns(float.NaN, -0f)); L(Gm.Fns(float.PositiveInfinity, 1.5f)); L(Gm.Fns(float.PositiveInfinity, -2.5f)); L(Gm.Fns(float.PositiveInfinity, float.NaN)); L(Gm.Fns(float.PositiveInfinity, float.PositiveInfinity)); L(Gm.Fns(float.PositiveInfinity, float.MaxValue)); L(Gm.Fns(float.PositiveInfinity, 0f)); L(Gm.Fns(float.PositiveInfinity, 300f)); L(Gm.Fns(float.PositiveInfinity, -0f)); L(Gm.Fns(float.MaxValue, 1.5f)); L(Gm.Fns(float.MaxValue, -2.5f)); L(Gm.Fns(float.MaxValue, float.NaN)); L(Gm.Fns(float.MaxValue, float.PositiveInfinity)); L(Gm.Fns(float.MaxValue, float.MaxValue)); L(Gm.Fns(float.MaxValue, 0f)); L(Gm.Fns(float.MaxValue, 300f)); L(Gm.Fns(float.MaxValue, -0f)); L(Gm.Fns(0f, 1.5f)); L(Gm.Fns(0f, -2.5f)); L(Gm.Fns(0f, float.NaN)); L(Gm.Fns(0f, float.PositiveInfinity)); L(Gm.Fns(0f, float.MaxValue)); L(Gm.Fns(0f, 0f)); L(Gm.Fns(0f, 300f)); L(Gm.Fns(0f, -0f)); L(Gm.Fns(300f, 1.5f)); L(Gm.Fns(300f, -2.5f)); L(Gm.Fns(300f, float.NaN)); L(Gm.Fns(300f, float.PositiveInfinity)); L(Gm.Fns(300f, float.MaxValue)); L(Gm.Fns(300f, 0f)); L(Gm.Fns(300f, 300f)); L(Gm.Fns(300f, -0f)); L(Gm.Fns(-0f, 1.5f)); L(Gm.Fns(-0f, -2.5f)); L(Gm.Fns(-0f, float.NaN)); L(Gm.Fns(-0f, float.PositiveInfinity)); L(Gm.Fns(-0f, float.MaxValue)); L(Gm.Fns(-0f, 0f)); L(Gm.Fns(-0f, 300f)); L(Gm.Fns(-0f, -0f));
        """)]
    [InlineData("Fl_float", """
        L(Gm.Fl(1.5f)); L(Gm.Fl(-2.5f)); L(Gm.Fl(float.NaN)); L(Gm.Fl(float.PositiveInfinity)); L(Gm.Fl(float.MaxValue)); L(Gm.Fl(0f)); L(Gm.Fl(300f)); L(Gm.Fl(-0f));
        """)]
    [InlineData("All_float", """
        L(Gm.All(1.5f)); L(Gm.All(-2.5f)); L(Gm.All(float.NaN)); L(Gm.All(float.PositiveInfinity)); L(Gm.All(float.MaxValue)); L(Gm.All(0f)); L(Gm.All(300f)); L(Gm.All(-0f));
        """)]
    [InlineData("Ops_double", """
        L(Gm.Ops(2.5, 2.5)); L(Gm.Ops(2.5, -3.7)); L(Gm.Ops(2.5, double.NaN)); L(Gm.Ops(2.5, double.NegativeInfinity)); L(Gm.Ops(2.5, 1e300)); L(Gm.Ops(2.5, 0.0)); L(Gm.Ops(2.5, 5e9)); L(Gm.Ops(2.5, -0.0)); L(Gm.Ops(2.5, 7.0)); L(Gm.Ops(-3.7, 2.5)); L(Gm.Ops(-3.7, -3.7)); L(Gm.Ops(-3.7, double.NaN)); L(Gm.Ops(-3.7, double.NegativeInfinity)); L(Gm.Ops(-3.7, 1e300)); L(Gm.Ops(-3.7, 0.0)); L(Gm.Ops(-3.7, 5e9)); L(Gm.Ops(-3.7, -0.0)); L(Gm.Ops(-3.7, 7.0)); L(Gm.Ops(double.NaN, 2.5)); L(Gm.Ops(double.NaN, -3.7)); L(Gm.Ops(double.NaN, double.NaN)); L(Gm.Ops(double.NaN, double.NegativeInfinity)); L(Gm.Ops(double.NaN, 1e300)); L(Gm.Ops(double.NaN, 0.0)); L(Gm.Ops(double.NaN, 5e9)); L(Gm.Ops(double.NaN, -0.0)); L(Gm.Ops(double.NaN, 7.0)); L(Gm.Ops(double.NegativeInfinity, 2.5)); L(Gm.Ops(double.NegativeInfinity, -3.7)); L(Gm.Ops(double.NegativeInfinity, double.NaN)); L(Gm.Ops(double.NegativeInfinity, double.NegativeInfinity)); L(Gm.Ops(double.NegativeInfinity, 1e300)); L(Gm.Ops(double.NegativeInfinity, 0.0)); L(Gm.Ops(double.NegativeInfinity, 5e9)); L(Gm.Ops(double.NegativeInfinity, -0.0)); L(Gm.Ops(double.NegativeInfinity, 7.0)); L(Gm.Ops(1e300, 2.5)); L(Gm.Ops(1e300, -3.7)); L(Gm.Ops(1e300, double.NaN)); L(Gm.Ops(1e300, double.NegativeInfinity)); L(Gm.Ops(1e300, 1e300)); L(Gm.Ops(1e300, 0.0)); L(Gm.Ops(1e300, 5e9)); L(Gm.Ops(1e300, -0.0)); L(Gm.Ops(1e300, 7.0)); L(Gm.Ops(0.0, 2.5)); L(Gm.Ops(0.0, -3.7)); L(Gm.Ops(0.0, double.NaN)); L(Gm.Ops(0.0, double.NegativeInfinity)); L(Gm.Ops(0.0, 1e300)); L(Gm.Ops(0.0, 0.0)); L(Gm.Ops(0.0, 5e9)); L(Gm.Ops(0.0, -0.0)); L(Gm.Ops(0.0, 7.0)); L(Gm.Ops(5e9, 2.5)); L(Gm.Ops(5e9, -3.7)); L(Gm.Ops(5e9, double.NaN)); L(Gm.Ops(5e9, double.NegativeInfinity)); L(Gm.Ops(5e9, 1e300)); L(Gm.Ops(5e9, 0.0)); L(Gm.Ops(5e9, 5e9)); L(Gm.Ops(5e9, -0.0)); L(Gm.Ops(5e9, 7.0)); L(Gm.Ops(-0.0, 2.5)); L(Gm.Ops(-0.0, -3.7)); L(Gm.Ops(-0.0, double.NaN)); L(Gm.Ops(-0.0, double.NegativeInfinity)); L(Gm.Ops(-0.0, 1e300)); L(Gm.Ops(-0.0, 0.0)); L(Gm.Ops(-0.0, 5e9)); L(Gm.Ops(-0.0, -0.0)); L(Gm.Ops(-0.0, 7.0)); L(Gm.Ops(7.0, 2.5)); L(Gm.Ops(7.0, -3.7)); L(Gm.Ops(7.0, double.NaN)); L(Gm.Ops(7.0, double.NegativeInfinity)); L(Gm.Ops(7.0, 1e300)); L(Gm.Ops(7.0, 0.0)); L(Gm.Ops(7.0, 5e9)); L(Gm.Ops(7.0, -0.0)); L(Gm.Ops(7.0, 7.0));
        """)]
    [InlineData("Fns_double", """
        L(Gm.Fns(2.5, 2.5)); L(Gm.Fns(2.5, -3.7)); L(Gm.Fns(2.5, double.NaN)); L(Gm.Fns(2.5, double.NegativeInfinity)); L(Gm.Fns(2.5, 1e300)); L(Gm.Fns(2.5, 0.0)); L(Gm.Fns(2.5, 5e9)); L(Gm.Fns(2.5, -0.0)); L(Gm.Fns(2.5, 7.0)); L(Gm.Fns(-3.7, 2.5)); L(Gm.Fns(-3.7, -3.7)); L(Gm.Fns(-3.7, double.NaN)); L(Gm.Fns(-3.7, double.NegativeInfinity)); L(Gm.Fns(-3.7, 1e300)); L(Gm.Fns(-3.7, 0.0)); L(Gm.Fns(-3.7, 5e9)); L(Gm.Fns(-3.7, -0.0)); L(Gm.Fns(-3.7, 7.0)); L(Gm.Fns(double.NaN, 2.5)); L(Gm.Fns(double.NaN, -3.7)); L(Gm.Fns(double.NaN, double.NaN)); L(Gm.Fns(double.NaN, double.NegativeInfinity)); L(Gm.Fns(double.NaN, 1e300)); L(Gm.Fns(double.NaN, 0.0)); L(Gm.Fns(double.NaN, 5e9)); L(Gm.Fns(double.NaN, -0.0)); L(Gm.Fns(double.NaN, 7.0)); L(Gm.Fns(double.NegativeInfinity, 2.5)); L(Gm.Fns(double.NegativeInfinity, -3.7)); L(Gm.Fns(double.NegativeInfinity, double.NaN)); L(Gm.Fns(double.NegativeInfinity, double.NegativeInfinity)); L(Gm.Fns(double.NegativeInfinity, 1e300)); L(Gm.Fns(double.NegativeInfinity, 0.0)); L(Gm.Fns(double.NegativeInfinity, 5e9)); L(Gm.Fns(double.NegativeInfinity, -0.0)); L(Gm.Fns(double.NegativeInfinity, 7.0)); L(Gm.Fns(1e300, 2.5)); L(Gm.Fns(1e300, -3.7)); L(Gm.Fns(1e300, double.NaN)); L(Gm.Fns(1e300, double.NegativeInfinity)); L(Gm.Fns(1e300, 1e300)); L(Gm.Fns(1e300, 0.0)); L(Gm.Fns(1e300, 5e9)); L(Gm.Fns(1e300, -0.0)); L(Gm.Fns(1e300, 7.0)); L(Gm.Fns(0.0, 2.5)); L(Gm.Fns(0.0, -3.7)); L(Gm.Fns(0.0, double.NaN)); L(Gm.Fns(0.0, double.NegativeInfinity)); L(Gm.Fns(0.0, 1e300)); L(Gm.Fns(0.0, 0.0)); L(Gm.Fns(0.0, 5e9)); L(Gm.Fns(0.0, -0.0)); L(Gm.Fns(0.0, 7.0)); L(Gm.Fns(5e9, 2.5)); L(Gm.Fns(5e9, -3.7)); L(Gm.Fns(5e9, double.NaN)); L(Gm.Fns(5e9, double.NegativeInfinity)); L(Gm.Fns(5e9, 1e300)); L(Gm.Fns(5e9, 0.0)); L(Gm.Fns(5e9, 5e9)); L(Gm.Fns(5e9, -0.0)); L(Gm.Fns(5e9, 7.0)); L(Gm.Fns(-0.0, 2.5)); L(Gm.Fns(-0.0, -3.7)); L(Gm.Fns(-0.0, double.NaN)); L(Gm.Fns(-0.0, double.NegativeInfinity)); L(Gm.Fns(-0.0, 1e300)); L(Gm.Fns(-0.0, 0.0)); L(Gm.Fns(-0.0, 5e9)); L(Gm.Fns(-0.0, -0.0)); L(Gm.Fns(-0.0, 7.0)); L(Gm.Fns(7.0, 2.5)); L(Gm.Fns(7.0, -3.7)); L(Gm.Fns(7.0, double.NaN)); L(Gm.Fns(7.0, double.NegativeInfinity)); L(Gm.Fns(7.0, 1e300)); L(Gm.Fns(7.0, 0.0)); L(Gm.Fns(7.0, 5e9)); L(Gm.Fns(7.0, -0.0)); L(Gm.Fns(7.0, 7.0));
        """)]
    [InlineData("Fl_double", """
        L(Gm.Fl(2.5)); L(Gm.Fl(-3.7)); L(Gm.Fl(double.NaN)); L(Gm.Fl(double.NegativeInfinity)); L(Gm.Fl(1e300)); L(Gm.Fl(0.0)); L(Gm.Fl(5e9)); L(Gm.Fl(-0.0)); L(Gm.Fl(7.0));
        """)]
    [InlineData("All_double", """
        L(Gm.All(2.5)); L(Gm.All(-3.7)); L(Gm.All(double.NaN)); L(Gm.All(double.NegativeInfinity)); L(Gm.All(1e300)); L(Gm.All(0.0)); L(Gm.All(5e9)); L(Gm.All(-0.0)); L(Gm.All(7.0));
        """)]
    [InlineData("Ops_decimal", """
        M(() => Gm.Ops(1.5m, 1.5m)); M(() => Gm.Ops(1.5m, -2.5m)); M(() => Gm.Ops(1.5m, decimal.MaxValue)); M(() => Gm.Ops(1.5m, 0m)); M(() => Gm.Ops(1.5m, 300m)); M(() => Gm.Ops(1.5m, decimal.MinValue)); M(() => Gm.Ops(1.5m, 7.0m)); M(() => Gm.Ops(-2.5m, 1.5m)); M(() => Gm.Ops(-2.5m, -2.5m)); M(() => Gm.Ops(-2.5m, decimal.MaxValue)); M(() => Gm.Ops(-2.5m, 0m)); M(() => Gm.Ops(-2.5m, 300m)); M(() => Gm.Ops(-2.5m, decimal.MinValue)); M(() => Gm.Ops(-2.5m, 7.0m)); M(() => Gm.Ops(decimal.MaxValue, 1.5m)); M(() => Gm.Ops(decimal.MaxValue, -2.5m)); M(() => Gm.Ops(decimal.MaxValue, decimal.MaxValue)); M(() => Gm.Ops(decimal.MaxValue, 0m)); M(() => Gm.Ops(decimal.MaxValue, 300m)); M(() => Gm.Ops(decimal.MaxValue, decimal.MinValue)); M(() => Gm.Ops(decimal.MaxValue, 7.0m)); M(() => Gm.Ops(0m, 1.5m)); M(() => Gm.Ops(0m, -2.5m)); M(() => Gm.Ops(0m, decimal.MaxValue)); M(() => Gm.Ops(0m, 0m)); M(() => Gm.Ops(0m, 300m)); M(() => Gm.Ops(0m, decimal.MinValue)); M(() => Gm.Ops(0m, 7.0m)); M(() => Gm.Ops(300m, 1.5m)); M(() => Gm.Ops(300m, -2.5m)); M(() => Gm.Ops(300m, decimal.MaxValue)); M(() => Gm.Ops(300m, 0m)); M(() => Gm.Ops(300m, 300m)); M(() => Gm.Ops(300m, decimal.MinValue)); M(() => Gm.Ops(300m, 7.0m)); M(() => Gm.Ops(decimal.MinValue, 1.5m)); M(() => Gm.Ops(decimal.MinValue, -2.5m)); M(() => Gm.Ops(decimal.MinValue, decimal.MaxValue)); M(() => Gm.Ops(decimal.MinValue, 0m)); M(() => Gm.Ops(decimal.MinValue, 300m)); M(() => Gm.Ops(decimal.MinValue, decimal.MinValue)); M(() => Gm.Ops(decimal.MinValue, 7.0m)); M(() => Gm.Ops(7.0m, 1.5m)); M(() => Gm.Ops(7.0m, -2.5m)); M(() => Gm.Ops(7.0m, decimal.MaxValue)); M(() => Gm.Ops(7.0m, 0m)); M(() => Gm.Ops(7.0m, 300m)); M(() => Gm.Ops(7.0m, decimal.MinValue)); M(() => Gm.Ops(7.0m, 7.0m));
        """)]
    [InlineData("Fns_decimal", """
        L(Gm.Fns(1.5m, 1.5m)); L(Gm.Fns(1.5m, -2.5m)); L(Gm.Fns(1.5m, decimal.MaxValue)); L(Gm.Fns(1.5m, 0m)); L(Gm.Fns(1.5m, 300m)); L(Gm.Fns(1.5m, decimal.MinValue)); L(Gm.Fns(1.5m, 7.0m)); L(Gm.Fns(-2.5m, 1.5m)); L(Gm.Fns(-2.5m, -2.5m)); L(Gm.Fns(-2.5m, decimal.MaxValue)); L(Gm.Fns(-2.5m, 0m)); L(Gm.Fns(-2.5m, 300m)); L(Gm.Fns(-2.5m, decimal.MinValue)); L(Gm.Fns(-2.5m, 7.0m)); L(Gm.Fns(decimal.MaxValue, 1.5m)); L(Gm.Fns(decimal.MaxValue, -2.5m)); L(Gm.Fns(decimal.MaxValue, decimal.MaxValue)); L(Gm.Fns(decimal.MaxValue, 0m)); L(Gm.Fns(decimal.MaxValue, 300m)); L(Gm.Fns(decimal.MaxValue, decimal.MinValue)); L(Gm.Fns(decimal.MaxValue, 7.0m)); L(Gm.Fns(0m, 1.5m)); L(Gm.Fns(0m, -2.5m)); L(Gm.Fns(0m, decimal.MaxValue)); L(Gm.Fns(0m, 0m)); L(Gm.Fns(0m, 300m)); L(Gm.Fns(0m, decimal.MinValue)); L(Gm.Fns(0m, 7.0m)); L(Gm.Fns(300m, 1.5m)); L(Gm.Fns(300m, -2.5m)); L(Gm.Fns(300m, decimal.MaxValue)); L(Gm.Fns(300m, 0m)); L(Gm.Fns(300m, 300m)); L(Gm.Fns(300m, decimal.MinValue)); L(Gm.Fns(300m, 7.0m)); L(Gm.Fns(decimal.MinValue, 1.5m)); L(Gm.Fns(decimal.MinValue, -2.5m)); L(Gm.Fns(decimal.MinValue, decimal.MaxValue)); L(Gm.Fns(decimal.MinValue, 0m)); L(Gm.Fns(decimal.MinValue, 300m)); L(Gm.Fns(decimal.MinValue, decimal.MinValue)); L(Gm.Fns(decimal.MinValue, 7.0m)); L(Gm.Fns(7.0m, 1.5m)); L(Gm.Fns(7.0m, -2.5m)); L(Gm.Fns(7.0m, decimal.MaxValue)); L(Gm.Fns(7.0m, 0m)); L(Gm.Fns(7.0m, 300m)); L(Gm.Fns(7.0m, decimal.MinValue)); L(Gm.Fns(7.0m, 7.0m));
        """)]
    [InlineData("All_decimal", """
        L(Gm.All(1.5m)); L(Gm.All(-2.5m)); L(Gm.All(decimal.MaxValue)); L(Gm.All(0m)); L(Gm.All(300m)); L(Gm.All(decimal.MinValue)); L(Gm.All(7.0m));
        """)]
    public void Numbers_run_as_in_dotnet(string name, string body) => SameElsewhere(name, NumbersTypes, body);

    // Generic math as it's written: statistics, a sum of another type, a greatest common divisor, formats, a T?.
    private const string GenericMathTypes = """
        public interface IScore<T> where T : System.Numerics.INumber<T> { T Value { get; } static virtual T Bonus => T.One; static T Twice(T x) => x + x; }
        public class Pts : IScore<int> { public int Value { get; set; } }
        public class Lng : IScore<long> { public long Value { get; set; } public static long Bonus => 9; }
        public record Stat<T>(T Min, T Max, double Mean) where T : System.Numerics.INumber<T>;
        public static class Calc
        {
            public static Stat<T> Of<T>(this IEnumerable<T> xs) where T : System.Numerics.INumber<T>, System.Numerics.IMinMaxValue<T> { T lo = T.MaxValue, hi = T.MinValue, sum = T.Zero; var n = 0; foreach (var x in xs) { if (x < lo) lo = x; if (x > hi) hi = x; sum += x; n++; } return new(lo, hi, double.CreateChecked(sum) / n); }
            public static TR Tot<T, TR>(IEnumerable<T> xs) where T : System.Numerics.INumber<T> where TR : System.Numerics.INumber<TR> { var r = TR.Zero; foreach (var x in xs) checked { r += TR.CreateChecked(x); } return r; }
            public static T Lerp<T>(T a, T b, T t) where T : System.Numerics.IFloatingPointIeee754<T> => a + (b - a) * t;
            public static T Gcd<T>(T a, T b) where T : System.Numerics.IBinaryInteger<T> { while (b != T.Zero) (a, b) = (b, a % b); return a; }
            public static string Hex<T>(T x) where T : System.Numerics.IBinaryInteger<T> { var s = ""; do { var d = int.CreateTruncating(x & T.CreateChecked(15)); s = "0123456789abcdef"[d] + s; x >>>= 4; } while (x != T.Zero); return s; }
            public static T Bon<T, S>() where T : System.Numerics.INumber<T> where S : IScore<T> => S.Bonus;
            public static T[] Runs<T>(T[] a) where T : System.Numerics.INumber<T> { var r = new T[a.Length]; var s = T.Zero; for (var i = 0; i < a.Length; i++) r[i] = s += a[i]; return r; }
            public static T Cnt<T>(T[] a) where T : System.Numerics.INumber<T> { a[0]++; ++a[1]; a[0] -= T.One; a[1] *= a[0]; var o = a[0]--; return o + a[0]; }
            public static bool Near<T>(T a, T b, T e) where T : System.Numerics.INumber<T> => T.Abs(a - b) <= e;
            public static string Tx<T>(T a) where T : System.Numerics.INumber<T> => $"{a:N1}" + a.ToString("F2", null) + a.CompareTo(T.Zero) + a.Equals(T.One) + a;
            public static T? Mx<T>(IEnumerable<T> a) where T : struct, System.Numerics.INumber<T> { T? m = null; foreach (var x in a) if (m is null || x > m) m = x; return m; }
            public static T Fact<T>(T n) where T : System.Numerics.INumber<T> => n <= T.One ? T.One : n * Fact(n - T.One);
            public static T Sw<T>(T n) where T : System.Numerics.INumber<T> => n switch { _ when T.IsNegative(n) => -n, _ => n };
        }
        """;

    [Theory]
    [InlineData("stat", """
        L("" + new[] { 3, 1, 2 }.Of()); L("" + new[] { 3m, 1.5m }.Of()); L("" + new List<double> { 2, 4 }.Of()); L("" + Calc.Tot<int, long>(new[] { int.MaxValue, 1 })); M(() => "" + Calc.Tot<int, int>(new[] { int.MaxValue, 1 })); L("" + Calc.Tot<byte, double>(new byte[] { 1, 2 }));
        """)]
    [InlineData("fn", """
        L("" + Calc.Lerp(1.0, 3.0, 0.25) + Calc.Lerp(1f, 3f, 0.1f)); L("" + Calc.Gcd(12, 18) + Calc.Gcd(12L, 18L) + Calc.Gcd((ushort)9, (ushort)6)); L(Calc.Hex(255) + Calc.Hex(-1) + Calc.Hex(ulong.MaxValue) + Calc.Hex((sbyte)-1));
        """)]
    [InlineData("iface", """
        L("" + Calc.Bon<int, Pts>() + Calc.Bon<long, Lng>()); L("" + IScore<int>.Twice(4) + IScore<decimal>.Twice(1.5m));
        """)]
    [InlineData("arr", """
        L(string.Join(",", Calc.Runs(new[] { 1, 2, 3 })) + string.Join(",", Calc.Runs(new[] { 1L, 2 })) + string.Join(",", Calc.Runs(new[] { 1.5m, 2 }))); L("" + Calc.Cnt(new[] { 5, 6 }) + Calc.Cnt(new[] { 5.5, 6 }) + Calc.Cnt(new byte[] { 0, 6 }));
        """)]
    [InlineData("misc", """
        L("" + Calc.Near(1.0, 1.1, 0.2) + Calc.Near(1m, 2m, 0.5m)); L(Calc.Tx(1234.5) + Calc.Tx(12) + Calc.Tx(1.25m) + Calc.Tx(7L)); L("" + Calc.Mx(new[] { 1, 5, 2 }) + (Calc.Mx(new int[0]) is null)); L("" + Calc.Fact(10) + Calc.Fact(20L) + Calc.Fact(5m)); L("" + Calc.Sw(-3) + Calc.Sw(3.5f));
        """)]
    [InlineData("lam", """
        Func<int, int, int> f = Add; L("" + f(1, 2)); static T Add<T>(T a, T b) where T : System.Numerics.INumber<T> => a + b; L("" + new[] { 1, 2, 3 }.Select(x => Add(x, 1)).Aggregate(Add)); L("" + Add(1.5, 2) + Add(1L, 2));
        """)]
    public void GenericMath_run_as_in_dotnet(string name, string body) => SameElsewhere(name, GenericMathTypes, body);

    // The same in ordinary code: collections derived from Collection<T>, collections as initial values, patterns through interfaces, workers on a channel.
    private const string AddedInUseTypes = """
        public enum Lv : long { A = 1, B = 5000000000 }
        public class Item { public string N { get; set; } = ""; public int Q { get; set; } }
        public class Cart : System.Collections.ObjectModel.Collection<Item> { public int Total => this.Sum(x => x.Q); }
        public class Path2 : IEnumerable<(int X, int Y)> { List<(int, int)> l = new(); public void Add((int X, int Y) p) => l.Add(p); public int Count => l.Count; public (int X, int Y) this[int i] => l[i]; public IEnumerator<(int X, int Y)> GetEnumerator() => l.GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        public abstract class Bs { public abstract int Length { get; } public abstract int this[int i] { get; } }
        public class Dv : Bs { public override int Length => 2; public override int this[int i] => i + 1; }
        public interface ISeq { int Count { get; } int this[int i] { get; } }
        public class Sq1 : ISeq { public int Count => 2; public int this[int i] => 7; }
        public class Vm { public System.Collections.ObjectModel.ObservableCollection<string> Tags { get; set; } = []; public SortedSet<int> S { get; init; } = [3, 1]; public List<Cart> Carts { get; } = [[new() { Q = 2 }], []]; }
        public static class St2 { public static readonly SortedSet<string> Names = ["b", "a"]; public static System.Collections.ObjectModel.ObservableCollection<int> Mk(bool x) => x ? [1, 2] : []; public static int Len(System.Collections.ObjectModel.ObservableCollection<int> o) => o.Count; public static string G<T>(T a) where T : struct, Enum => Enum.GetName(typeof(T), a) + Enum.IsDefined(typeof(T), a); }
        """;

    [Theory]
    [InlineData("a", """
        var c = new Cart { new Item { Q = 1 } }; L("" + c.Total); Cart d = [new Item { Q = 4 }, .. c]; L("" + d.Total); Path2 p = [(1, 2), (3, 4)]; L("" + p.Count); L("" + (p is [(1, _), var (x, y)] ? x + y : 0)); L("" + (p is [.., { X: 3 }]));
        """)]
    [InlineData("b", """
        Bs b = new Dv(); L("" + (b is [1, 2])); ISeq s = new Sq1(); L("" + (s is [7, var q] ? q : 0)); L("" + (s is [_, _, ..]));
        """)]
    [InlineData("c", """
        var v = new Vm(); v.Tags.Add("x"); L("" + v.Tags.Count + string.Join(",", v.S) + v.Carts[0].Total + v.Carts.Count); L(string.Join(",", St2.Names)); L("" + St2.Mk(true).Count + St2.Mk(false).Count + St2.Len([1, 2, 3])); var w = new Vm { Tags = ["q", "r"], S = [] }; L("" + w.Tags.Count + w.S.Count);
        """)]
    [InlineData("d", """
        L(St2.G(DayOfWeek.Monday)); L(St2.G((DayOfWeek)9)); L("" + Enum.Parse(typeof(DayOfWeek), "Friday")); L("" + (int)(DayOfWeek)Enum.Parse(typeof(DayOfWeek), "friday", ignoreCase: true));
        """)]
    [InlineData("e", """
        System.Collections.ObjectModel.ObservableCollection<int> oo = [1, 2]; var log = ""; oo.CollectionChanged += (s, e) => log += e.Action; oo.Add(1); oo.RemoveAt(0); L(log + (oo is [2, 1])); L("" + oo switch { [] => 0, [var a] => a, [var a, var b] => a * 10 + b, _ => -1 });
        """)]
    [InlineData("f", """
        var jobs = System.Threading.Channels.Channel.CreateUnbounded<int>(); var res = new List<int>(); var workers = Enumerable.Range(0, 3).Select(async w => { await foreach (var j in jobs.Reader.ReadAllAsync()) { await Task.Delay(1); lock (res) res.Add(j * j); } }).ToArray(); for (var i = 0; i < 10; i++) await jobs.Writer.WriteAsync(i); jobs.Writer.Complete(); await Task.WhenAll(workers); L("" + res.Count + " " + res.Sum());
        """)]
    [InlineData("g", """
        var r = new Random(42); L(string.Join(",", r.GetItems(new[] { 'a', 'b' }, 5))); Span<int> sp = stackalloc int[3]; r.GetItems<int>(new[] { 1, 2, 3 }, sp); L("" + sp[0] + sp[1] + sp[2]); L("" + r.NextDouble());
        """)]
    [InlineData("h", """
        var words = new[] { "x", "yy" }; Array.ForEach(words, w => L(w)); Array.ForEach(words, L); L("" + Math.Log(1024, 2)); var l = new List<Item> { new() { Q = 1 }, new() { Q = 5 } }; L("" + l.BinarySearch(new Item { Q = 5 }, Comparer<Item>.Create((a, b) => a.Q.CompareTo(b.Q))));
        """)]
    public void AddedInUse_run_as_in_dotnet(string name, string body) => SameElsewhere(name, AddedInUseTypes, body);

    // One operator of a T : INumber<T> and nothing else of a number's: it overflows, divides and shifts as T's does. Ranges of an ImmutableArray and of a readonly struct.
    private const string GenericAloneTypes = """
        public record Vec(int X, int Y) : System.Numerics.IAdditionOperators<Vec, Vec, Vec> { public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y); }
        public static class G1
        {
            public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        }
        public readonly struct Rs { public readonly int N; public Rs(int n) { N = n; } public int Length => N; public int this[int i] => i * 10; public Rs Slice(int a, int b) => new(b); }
        """;

    [Theory]
    [InlineData("ovf", """
        M(() => "" + G1.AddChecked(int.MaxValue, 1)); M(() => "" + G1.AddChecked((byte)255, (byte)1)); L("" + G1.Add(int.MaxValue, 1) + " " + G1.Add((byte)255, (byte)1) + " " + G1.Add((sbyte)127, (sbyte)1) + " " + G1.Add(long.MaxValue, 1L) + " " + G1.Add(uint.MaxValue, 1u) + " ");
        """)]
    [InlineData("div", """
        M(() => "" + G1.Div(1, 0)); M(() => "" + G1.Div(1m, 0m)); L("" + G1.Div(1.0, 0.0) + G1.Div(-7, 2) + G1.Div(-7L, 2L) + G1.Div(7m, 2m)); L("" + G1.Mod(-7, 3) + G1.Mod(-7.5, 2) + G1.Mod(-7m, 3m) + G1.Mod((short)-7, (short)3)); M(() => "" + G1.Div(int.MinValue, -1));
        """)]
    [InlineData("shift", """
        L("" + G1.Shift(5, 33) + " " + G1.Shift((byte)200, 3) + " " + G1.Shift(-5L, 65) + " " + G1.Shift((ushort)60000, 2) + " " + G1.Shift(0x80000000u, 1) + " " + G1.Shift((sbyte)-100, 1));
        """)]
    [InlineData("avg", """
        L("" + G1.Avg(1, 2, 4) + " " + G1.Avg(1.0, 2, 4) + " " + G1.Avg(1m, 2, 4) + " " + G1.Avg<byte>(200, 100)); L("" + G1.Cmp(double.NaN, 1) + G1.Cmp(1, 2) + G1.Cmp(2m, 2m));
        """)]
    [InlineData("parse", """
        L("" + G1.P<int>("12") + G1.P<double>("1.5") + G1.P<decimal>("1.50") + G1.P<long>("-9007199254740993")); M(() => "" + G1.P<int>("x")); M(() => "" + G1.P<byte>("300"));
        """)]
    [InlineData("nul", """
        L("" + G1.Nul<int>(null, 1) + "|" + G1.Nul<double>(1.5, 1) + "|" + G1.Dbl(3) + G1.Dbl(1.5m) + G1.Dbl(1.5f));
        """)]
    [InlineData("vec", """
        L("" + G1.Add(new Vec(1, 2), new Vec(3, 4)));
        """)]
    [InlineData("lp", """
        System.Collections.Immutable.ImmutableArray<int> a = [1, 2, 3]; L("" + (a is [1, .. var r] ? r.Length + "" + r[0] : "-")); var q = a[1..]; L("" + q.Length + a.Slice(1, 1)[0] + a[^1]); M(() => "" + a.Slice(2, 2).Length); M(() => "" + a[4..].Length); System.Collections.Immutable.ImmutableList<int> l = [3, 4]; L("" + (l is [_, 4])); string s = "abc"; L("" + (s is ['a', .. var t] ? t : "-")); Span<int> sp = [1, 2]; L("" + (sp is [1, ..]));
        """)]
    [InlineData("spn", """
        ReadOnlySpan<char> s = "hello"; L("" + (s is ['h', .. var m, 'o'] ? m.Length : -1)); int[] n = [1, 2, 3, 4]; L(n is [var f, .., var e] ? f + e + "" : "no"); List<int> li = [1, 2]; L("" + (li is [.., 2]) + (li is []) + (li is [> 0, < 5]));
        """)]
    [InlineData("own", """
        L(new Rs(5)[^1] + "" + new Rs(5)[1..^1].N); M(() => "" + default(System.Collections.Immutable.ImmutableArray<int>)[^1]);
        """)]
    public void GenericAlone_run_as_in_dotnet(string name, string body) => SameElsewhere(name, GenericAloneTypes, body);

    // From the eleventh audit: ++ of a T?, operators implemented explicitly, checked ones a type hasn't, == of a record as T.
    private const string Audited11Types = """
        public enum Co { Red = 1, Green = 2, Blue = 4, Azure = 4 }
        public struct Mo : System.Numerics.IAdditionOperators<Mo, Mo, Mo>, System.Numerics.IIncrementOperators<Mo> { public int V; static Mo System.Numerics.IAdditionOperators<Mo, Mo, Mo>.operator +(Mo a, Mo b) => new Mo { V = a.V + b.V }; public static Mo operator ++(Mo a) => new Mo { V = a.V + 1 }; }
        public struct Mp : System.Numerics.IAdditionOperators<Mp, Mp, Mp> { public int V; public static Mp operator +(Mp a, Mp b) => new Mp { V = a.V + b.V }; }
        public interface IC<T> where T : IC<T> { static abstract int Id { get; } static abstract int Cn { get; set; } static abstract bool operator !(T a); static abstract bool operator <(T a, T b); static abstract bool operator >(T a, T b); static abstract implicit operator int(T a); }
        public class B : IC<B> { static int IC<B>.Id { get; } = 5; static int IC<B>.Cn { get; set; } = 7; static bool IC<B>.operator !(B a) => true; static bool IC<B>.operator <(B a, B b) => true; static bool IC<B>.operator >(B a, B b) => false; public static implicit operator int(B a) => 9; }
        public readonly record struct Money(decimal A) : System.Numerics.IEqualityOperators<Money, Money, bool>;
        public record Rc(int A) : System.Numerics.IEqualityOperators<Rc, Rc, bool>;
        public class Bag : IEnumerable<int> { public List<int> L = new(); public void Add(int x) => L.Insert(0, x); public IEnumerator<int> GetEnumerator() => L.GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        public static class P1
        {
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        }
        """;

    [Theory]
    [InlineData("ninc", """
        L("" + P1.Inc<int>(int.MaxValue)); L("" + P1.Inc<byte>(255)); L("" + P1.Inc<long>(5)); L("" + P1.Inc<decimal>(1.5m)); L("" + (P1.Inc<int>(null) is null)); L("" + P1.Inc<double>(1.5)); M(() => "" + P1.IncC<int>(int.MaxValue)); L("" + P1.IncP(new int?[] { 1, 5 }) + P1.IncP(new long?[] { 1, 5 }) + P1.IncP(new decimal?[] { 1, null }));
        """)]
    [InlineData("expl", """
        L("" + P1.Ad(new Mo { V = 1 }, new Mo { V = 2 }).V);
        """)]
    [InlineData("explc", """
        L("" + P1.Ac(new Mp { V = 1 }, new Mp { V = 2 }).V + P1.Ac(new Mo { V = 1 }, new Mo { V = 2 }).V);
        """)]
    [InlineData("oinc", """
        L("" + P1.In(new Mo { V = 1 }).V);
        """)]
    [InlineData("ninco", """
        Mo? m = new Mo { V = 1 }; m++; ++m; L("" + m!.Value.V); m = null; m++; L("" + (m is null));
        """)]
    [InlineData("ic", """
        L(P1.Cc(new B(), new B()));
        """)]
    [InlineData("cv", """
        L("" + P1.Cv(new B()));
        """)]
    [InlineData("eq", """
        L("" + P1.Eq(new Money(1), new Money(1.0m)) + P1.Eq(new Money(1), new Money(2)) + P1.Eq(new Rc(1), new Rc(1)) + P1.Eq(1, 1) + P1.Eq(double.NaN, double.NaN));
        """)]
    [InlineData("rng", """
        M(() => System.Security.Cryptography.RandomNumberGenerator.GetHexString(-1));
        """)]
    [InlineData("ianull", """
        System.Collections.Immutable.ImmutableArray<int>? x = [1]; L("" + x!.Value.Length);
        """)]
    [InlineData("sb", """
        var sb = new StringBuilder("abc"); L("" + sb[^1] + sb[^3]); if (sb[^1] == 'c') sb.Length--; L(sb.ToString()); M(() => "" + sb[^5]); M(() => "" + sb[^0]);
        """)]
    public void Audited11_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Audited11Types, body);

    // Generic methods of the [ClientOnly] class itself, whose T is an interface's with static members.
    private const string GenericInClassTypes = """
        public enum Co { Red = 1, Green = 2, Blue = 4, Azure = 4 }
        public struct Mo : System.Numerics.IAdditionOperators<Mo, Mo, Mo>, System.Numerics.IIncrementOperators<Mo> { public int V; static Mo System.Numerics.IAdditionOperators<Mo, Mo, Mo>.operator +(Mo a, Mo b) => new Mo { V = a.V + b.V }; public static Mo operator ++(Mo a) => new Mo { V = a.V + 1 }; }
        public struct Mp : System.Numerics.IAdditionOperators<Mp, Mp, Mp> { public int V; public static Mp operator +(Mp a, Mp b) => new Mp { V = a.V + b.V }; }
        public interface IC<T> where T : IC<T> { static abstract int Id { get; } static abstract int Cn { get; set; } static abstract bool operator !(T a); static abstract bool operator <(T a, T b); static abstract bool operator >(T a, T b); static abstract implicit operator int(T a); }
        public class B : IC<B> { static int IC<B>.Id { get; } = 5; static int IC<B>.Cn { get; set; } = 7; static bool IC<B>.operator !(B a) => true; static bool IC<B>.operator <(B a, B b) => true; static bool IC<B>.operator >(B a, B b) => false; public static implicit operator int(B a) => 9; }
        public readonly record struct Money(decimal A) : System.Numerics.IEqualityOperators<Money, Money, bool>;
        public record Rc(int A) : System.Numerics.IEqualityOperators<Rc, Rc, bool>;
        public class Bag : IEnumerable<int> { public List<int> L = new(); public void Add(int x) => L.Insert(0, x); public IEnumerator<int> GetEnumerator() => L.GetEnumerator(); System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        """;

    [Theory]
    [InlineData("ninc", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Inc<int>(int.MaxValue)); L("" + C.Inc<byte>(255)); L("" + C.Inc<long>(5)); L("" + C.Inc<decimal>(1.5m)); L("" + (C.Inc<int>(null) is null)); L("" + C.Inc<double>(1.5)); M(() => "" + C.IncC<int>(int.MaxValue)); L("" + C.IncP(new int?[] { 1, 5 }) + C.IncP(new long?[] { 1, 5 }) + C.IncP(new decimal?[] { 1, null }));
        return o.ToString(); }
        """)]
    [InlineData("expl", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Ad(new Mo { V = 1 }, new Mo { V = 2 }).V);
        return o.ToString(); }
        """)]
    [InlineData("explc", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Ac(new Mp { V = 1 }, new Mp { V = 2 }).V + C.Ac(new Mo { V = 1 }, new Mo { V = 2 }).V);
        return o.ToString(); }
        """)]
    [InlineData("oinc", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.In(new Mo { V = 1 }).V);
        return o.ToString(); }
        """)]
    [InlineData("ninco", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        Mo? m = new Mo { V = 1 }; m++; ++m; L("" + m!.Value.V); m = null; m++; L("" + (m is null));
        return o.ToString(); }
        """)]
    [InlineData("ic", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L(C.Cc(new B(), new B()));
        return o.ToString(); }
        """)]
    [InlineData("cv", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Cv(new B()));
        return o.ToString(); }
        """)]
    [InlineData("eq", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Eq(new Money(1), new Money(1.0m)) + C.Eq(new Money(1), new Money(2)) + C.Eq(new Rc(1), new Rc(1)) + C.Eq(1, 1) + C.Eq(double.NaN, double.NaN));
        return o.ToString(); }
        """)]
    [InlineData("rng", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        M(() => System.Security.Cryptography.RandomNumberGenerator.GetHexString(-1));
        return o.ToString(); }
        """)]
    [InlineData("ianull", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        System.Collections.Immutable.ImmutableArray<int>? x = [1]; L("" + x!.Value.Length);
        return o.ToString(); }
        """)]
    [InlineData("sb", """
            public static T? Inc<T>(T? a) where T : struct, System.Numerics.INumber<T> { a++; return a; }
            public static T? IncC<T>(T? a) where T : struct, System.Numerics.INumber<T> { checked { a++; } return a; }
            public static T? IncP<T>(T?[] a) where T : struct, System.Numerics.INumber<T> { var o = a[0]++; --a[1]; return o + a[1]; }
            public static T Ad<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T Ac<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => checked(a + b);
            public static T In<T>(T a) where T : System.Numerics.IIncrementOperators<T> { a++; ++a; return a; }
            public static string Cc<T>(T a, T b) where T : IC<T> { T.Cn = T.Cn + 1; return "" + T.Id + T.Cn + !a + (a < b) + (a > b); }
            public static int Cv<T>(T a) where T : IC<T> => a;
            public static bool Eq<T>(T a, T b) where T : System.Numerics.IEqualityOperators<T, T, bool> => a == b && !(a != b);
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        var sb = new StringBuilder("abc"); L("" + sb[^1] + sb[^3]); if (sb[^1] == 'c') sb.Length--; L(sb.ToString()); M(() => "" + sb[^5]); M(() => "" + sb[^0]);
        return o.ToString(); }
        """)]
    public void GenericInClass_run_as_in_dotnet(string name, string body) => SameElsewhere(name, GenericInClassTypes, body);

    // One operator of such a T, there.
    private const string GenericAloneInClassTypes = """
        public record Vec(int X, int Y) : System.Numerics.IAdditionOperators<Vec, Vec, Vec> { public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y); }

        public readonly struct Rs { public readonly int N; public Rs(int n) { N = n; } public int Length => N; public int this[int i] => i * 10; public Rs Slice(int a, int b) => new(b); }
        """;

    [Theory]
    [InlineData("ovf", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        M(() => "" + C.AddChecked(int.MaxValue, 1)); M(() => "" + C.AddChecked((byte)255, (byte)1)); L("" + C.Add(int.MaxValue, 1) + " " + C.Add((byte)255, (byte)1) + " " + C.Add((sbyte)127, (sbyte)1) + " " + C.Add(long.MaxValue, 1L) + " " + C.Add(uint.MaxValue, 1u) + " ");
        return o.ToString(); }
        """)]
    [InlineData("div", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        M(() => "" + C.Div(1, 0)); M(() => "" + C.Div(1m, 0m)); L("" + C.Div(1.0, 0.0) + C.Div(-7, 2) + C.Div(-7L, 2L) + C.Div(7m, 2m)); L("" + C.Mod(-7, 3) + C.Mod(-7.5, 2) + C.Mod(-7m, 3m) + C.Mod((short)-7, (short)3)); M(() => "" + C.Div(int.MinValue, -1));
        return o.ToString(); }
        """)]
    [InlineData("shift", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Shift(5, 33) + " " + C.Shift((byte)200, 3) + " " + C.Shift(-5L, 65) + " " + C.Shift((ushort)60000, 2) + " " + C.Shift(0x80000000u, 1) + " " + C.Shift((sbyte)-100, 1));
        return o.ToString(); }
        """)]
    [InlineData("avg", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Avg(1, 2, 4) + " " + C.Avg(1.0, 2, 4) + " " + C.Avg(1m, 2, 4) + " " + C.Avg<byte>(200, 100)); L("" + C.Cmp(double.NaN, 1) + C.Cmp(1, 2) + C.Cmp(2m, 2m));
        return o.ToString(); }
        """)]
    [InlineData("parse", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.P<int>("12") + C.P<double>("1.5") + C.P<decimal>("1.50") + C.P<long>("-9007199254740993")); M(() => "" + C.P<int>("x")); M(() => "" + C.P<byte>("300"));
        return o.ToString(); }
        """)]
    [InlineData("nul", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Nul<int>(null, 1) + "|" + C.Nul<double>(1.5, 1) + "|" + C.Dbl(3) + C.Dbl(1.5m) + C.Dbl(1.5f));
        return o.ToString(); }
        """)]
    [InlineData("vec", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L("" + C.Add(new Vec(1, 2), new Vec(3, 4)));
        return o.ToString(); }
        """)]
    [InlineData("lp", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        System.Collections.Immutable.ImmutableArray<int> a = [1, 2, 3]; L("" + (a is [1, .. var r] ? r.Length + "" + r[0] : "-")); var q = a[1..]; L("" + q.Length + a.Slice(1, 1)[0] + a[^1]); M(() => "" + a.Slice(2, 2).Length); M(() => "" + a[4..].Length); System.Collections.Immutable.ImmutableList<int> l = [3, 4]; L("" + (l is [_, 4])); string s = "abc"; L("" + (s is ['a', .. var t] ? t : "-")); Span<int> sp = [1, 2]; L("" + (sp is [1, ..]));
        return o.ToString(); }
        """)]
    [InlineData("spn", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        ReadOnlySpan<char> s = "hello"; L("" + (s is ['h', .. var m, 'o'] ? m.Length : -1)); int[] n = [1, 2, 3, 4]; L(n is [var f, .., var e] ? f + e + "" : "no"); List<int> li = [1, 2]; L("" + (li is [.., 2]) + (li is []) + (li is [> 0, < 5]));
        return o.ToString(); }
        """)]
    [InlineData("own", """
        public static T Add<T>(T a, T b) where T : System.Numerics.IAdditionOperators<T, T, T> => a + b;
            public static T AddChecked<T>(T a, T b) where T : System.Numerics.INumber<T> => checked(a + b);
            public static T Div<T>(T a, T b) where T : System.Numerics.INumber<T> => a / b;
            public static T Mod<T>(T a, T b) where T : System.Numerics.INumber<T> => a % b;
            public static T Shift<T>(T a, int n) where T : System.Numerics.IBinaryInteger<T> => (a << n) ^ (a >> 1) | ~a;
            public static T Avg<T>(params T[] a) where T : System.Numerics.INumber<T> => a.Aggregate(T.Zero, (x, y) => x + y) / T.CreateChecked(a.Length);
            public static bool Cmp<T>(T a, T b) where T : System.Numerics.INumber<T> => a < b || a >= b && a != b;
            public static T P<T>(string s) where T : System.Numerics.INumber<T> => T.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            public static T? Nul<T>(T? a, T b) where T : struct, System.Numerics.INumber<T> => a + b;
            public static T Dbl<T>(T a) where T : System.Numerics.INumber<T> { T x = a; Func<T, T> f = y => y * (T.One + T.One); x = f(x); return x; }
        public static string Run() { var o = new StringBuilder(); void L(string s) => o.Append(s).Append((char)10); void M(Func<string> f) { try { L(f()); } catch (Exception e) { L((char)33 + e.Message); } }
        L(new Rs(5)[^1] + "" + new Rs(5)[1..^1].N); M(() => "" + default(System.Collections.Immutable.ImmutableArray<int>)[^1]);
        return o.ToString(); }
        """)]
    public void GenericAloneInClass_run_as_in_dotnet(string name, string body) => SameElsewhere(name, GenericAloneInClassTypes, body);

    // Cells of a T[,] read and written: +=, ++, of strings, bools and structs.
    private const string GridsTypes = """
        public struct Cell { public int N; public string S; public void Up() { N++; } }
        public class Bd { public int[,] G { get; } = new int[3, 3]; public char[,] C = new char[2, 2]; public static readonly int[,] St = { { 1, 2 }, { 3, 4 } }; public void Put(int x, int y) { G[x, y] = 5; } }
        public enum Sq { Empty, X, O }
        """;

    [Theory]
    [InlineData("tuple", """
        int[,] g = { { 1, 2 }, { 3, 4 } }; (g[0, 0], g[1, 1]) = (g[1, 1], g[0, 0]); L(string.Join(",", g.Cast<int>())); string?[,] s = new string?[2, 2]; s[0, 0] ??= "q"; s[0, 0] ??= "z"; L(s[0, 0]! + (s[1, 1] is null));
        """)]
    [InlineData("cells", """
        var g = new Cell[2, 2]; g[0, 1].N = 4; g[0, 1].S = "a"; g[0, 1].Up(); var c = g[0, 1]; c.N = 100; L(g[0, 1].N + g[0, 1].S + c.N); var h = (Cell[,])g.Clone(); h[0, 1].N = 9; L("" + g[0, 1].N);
        """)]
    [InlineData("enums", """
        var g = new Sq[3, 3]; g[1, 1] = Sq.X; g[0, 2] = Sq.O; var sb = new StringBuilder(); for (int i = 0; i < g.GetLength(0); i++) { for (int j = 0; j < g.GetLength(1); j++) sb.Append(g[i, j] switch { Sq.X => 'X', Sq.O => 'O', _ => '.' }); sb.Append('\n'); } L(sb.ToString());
        """)]
    [InlineData("bounds", """
        var g = new int[2, 3]; int n = 0; int F() { n++; return 1; } M(() => { g[2, 0] = F(); return ""; }); L("" + n); M(() => { g[0, -1] = 1; return ""; }); M(() => "" + g[0, 3]); int[,]? z = null; M(() => { z![0, 0] = F(); return ""; }); L("" + n + g.Rank + g.Length + g.GetUpperBound(1));
        """)]
    [InlineData("bools", """
        var g = new bool[2, 2]; g[0, 1] = !g[0, 1]; g[1, 1] |= true; g[0, 1] ^= true; L(string.Join(",", g.Cast<bool>()));
        """)]
    [InlineData("doubles", """
        var g = new double[2, 2]; int i = 0; g[i++, i++] += 2.5; g[0, 1] *= 3; g[0, 1]++; L("" + g[0, 1] + i); decimal[,] d = new decimal[1, 1]; d[0, 0] += 1.10m; d[0, 0] *= 2; L("" + d[0, 0]);
        """)]
    [InlineData("obj", """
        var b = new Bd(); b.Put(1, 1); b.G[1, 2] = b.G[1, 1] + 1; b.C[0, 0] = 'x'; L(b.G[1, 2] + "" + b.C[0, 0] + (int)b.C[1, 1] + Bd.St[1, 0]);
        """)]
    [InlineData("strs", """
        var g = new string[2, 2]; g[0, 0] += "a"; g[0, 0] += 1; g[1, 1] = g[0, 0] + "b"; foreach (var s in g) L(s ?? "null"); byte[,] y = new byte[1, 1]; y[0, 0] = 250; y[0, 0] = (byte)(y[0, 0] + 10); L("" + y[0, 0]);
        """)]
    [InlineData("inc1", """
        var g = new int[2, 2]; g[0, 1]++; L("" + g[0, 1]);
        """)]
    [InlineData("inc2", """
        var g = new int[2, 2]; g[0, 1] = g[0, 1] + 1; L("" + g[0, 1]);
        """)]
    [InlineData("inc3", """
        var b = new Bd(); b.G[1, 1] -= 3; L("" + b.G[1, 1]);
        """)]
    [InlineData("inc4", """
        var g = new long[2, 2]; g[1, 1] += 3; ++g[1, 1]; L("" + g[1, 1]);
        """)]
    [InlineData("more", """
        var i = new int[2, 2]; i[0, 0] += 4; i[0, 0] <<= 2; i[1, 1]--; L(i[0, 0] + " " + i[1, 1]++ + i[1, 1]); var s = new string[1, 1]; s[0, 0] += null; L("[" + s[0, 0] + "]"); s[0, 0] += 'c'; L(s[0, 0]); var h = new short[1, 1]; h[0, 0] = short.MaxValue; h[0, 0]++; L("" + h[0, 0]); var f = new float[1, 1]; f[0, 0] += 0.1f; L("" + f[0, 0]); var ch = new char[1, 1]; ch[0, 0] = 'a'; ch[0, 0]++; L("" + ch[0, 0]);
        """)]
    public void Grids_run_as_in_dotnet(string name, string body) => SameElsewhere(name, GridsTypes, body);

    // From the twelfth audit: tuples in arrays, computed properties of a generic type read in generic code, initializers with T.One read from JSON.
    private const string Audited12Types = """
        public struct P { public int X; public string S; }
        public static class U { public static void Add(ref int a) { a += 3; } }
        public class Pt<T> where T : struct, System.Numerics.INumber<T> { public T X { get; set; } = T.One; }
        public enum Dup { A = 1, B = 1, C = 2 }
        public static class H { public static string F<T>(T x) where T : struct { var s = new System.Collections.Generic.SortedSet<T> { x }; return "" + s.Min; } public static T G<T>(T x) { var s = new System.Collections.Generic.SortedSet<T> { x }; return s.Max!; } public static string La<T>(T x) where T : struct { var s = new Lazy<T>(() => x); return "" + s.Value; } }
        public class Bx<T> where T : struct { public System.Collections.Generic.SortedSet<T> S = new(); public T M() => S.Min; }
        public static class H4 { public static string A<T>(T x) where T : struct { var s = new System.Collections.Generic.SortedSet<T> { x }; return "" + s.Count; } public static T B<T>(T x) where T : struct { var s = new System.Collections.Generic.SortedSet<T> { x }; var m = s.Min; return m; } public static T Cc<T>(T x) { var s = new Bag12<T>(); s.Add(x); return s.Min!; } public static T Dd<T>(System.Collections.Generic.SortedSet<T> s) => s.Min!; public static T Ee<T>(System.Collections.Generic.SortedSet<T> s) { return s.First(); } }
        public class Bag12<T> { List<T> _i = new(); public void Add(T x) => _i.Add(x); public T? Min => _i.Count == 0 ? default : _i[0]; }
        """;

    [Theory]
    [InlineData("tup", """
        var a = new (int, string)[2]; a[0].Item2 += "y"; L(a[0].Item2); var g = new (int A, string B)[2, 2]; g[1, 1].B += "z"; g[1, 1].A += 4; L(g[1, 1].B + g[1, 1].A);
        """)]
    [InlineData("refg", """
        int i = 0; var a = new P[3, 3]; U.Add(ref a[i++, 2].X); L(i + " " + a[0, 2].X + a[1, 2].X); a[0, i++].S += "k"; L(a[0, 1].S + i);
        """)]
    [InlineData("json", """
        L("" + JsonSerializer.Deserialize<Pt<int>>("{}")!.X); var p = JsonSerializer.Deserialize<Pt<decimal>>("{\"X\":2.5}")!; L("" + p.X + new Pt<long>().X + JsonSerializer.Serialize(new Pt<long>()));
        """)]
    [InlineData("enum", """
        L("" + (int)Enum.Parse<Dup>("A") + Enum.TryParse<Dup>("B", out var d) + (int)d + (int)((Dup)(Enum.Parse(typeof(Dup), "C"))) + Enum.TryParse<Dup>("x", out _));
        """)]
    [InlineData("ss1", """
        L(H.F(3));
        """)]
    [InlineData("ss2", """
        L("" + H.G(3));
        """)]
    [InlineData("ss3", """
        var b = new Bx<int>(); b.S.Add(4); L("" + b.M());
        """)]
    [InlineData("lz", """
        L(H.La(3));
        """)]
    [InlineData("min a", """
        L(H4.A(3));
        """)]
    [InlineData("min b", """
        L("" + H4.B(3));
        """)]
    [InlineData("min c", """
        L("" + H4.Cc(3));
        """)]
    [InlineData("min d", """
        L("" + H4.Dd(new System.Collections.Generic.SortedSet<int> { 4 }));
        """)]
    [InlineData("min e", """
        L("" + H4.Ee(new System.Collections.Generic.SortedSet<int> { 4 }));
        """)]
    public void Audited12_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Audited12Types, body);

    // What takes a T as the number it is, in the class's own generic methods.
    private const string GenericInClass12Types = """
        public interface IFrom<TSelf> where TSelf : IFrom<TSelf> { static abstract explicit operator TSelf(int a); static abstract explicit operator int(TSelf a); }
        public record Fr(int V) : IFrom<Fr> { public static explicit operator Fr(int a) => new Fr(a); public static explicit operator int(Fr a) => a.V; }
        """;

    [Theory]
    [InlineData("thr", """
        static void F<T>(T x, T y) where T : struct, System.Numerics.INumber<T> { ArgumentOutOfRangeException.ThrowIfNegative(x); ArgumentOutOfRangeException.ThrowIfGreaterThan(x, y); ArgumentOutOfRangeException.ThrowIfZero(y); }
        public static string Run() { var o = ""; foreach (var (a, b) in new[] { (1, 2), (-1, 2), (3, 2), (0, 0) }) try { F(a, b); o += "ok|"; } catch (Exception e) { o += e.Message + "|"; } try { F(-1.5m, 2m); } catch (Exception e) { o += e.Message; } return o; }
        """)]
    [InlineData("anon", """
        static string F<T>(T x, T y) where T : struct, System.Numerics.INumber<T> => string.Join(";", new[] { x, y }.Select((v, i) => new { v, i }).Select(q => "" + q)) + new { x }.Equals(new { x });
        public static string Run() => F(1, 2) + F(1.5m, 2m);
        """)]
    [InlineData("ser", """
        static string F<T>(T x) where T : struct, System.Numerics.INumber<T> => JsonSerializer.Serialize(new { V = x });
        public static string Run() => F(1) + F(1.5m) + F(7L);
        """)]
    [InlineData("tup", """
        static string F<T>(T x, T y) where T : struct, System.Numerics.INumber<T> => "" + ((x, y) == (y, x)) + ((x, 1) == (y, 1)) + ((x, y) != (x, y));
        public static string Run() => F(1, 1) + F(1.5m, 2m);
        """)]
    [InlineData("ss", """
        static string F<T>(T x, T y) where T : struct, System.Numerics.INumber<T> { var s = new SortedSet<T> { x, y }; var z = new Lazy<T>(() => x); return s.Min + "," + s.Max + "," + z.Value + new SortedSet<T>().Max; }
        public static string Run() => F(3, 1) + F(1.5m, 2m);
        """)]
    [InlineData("conv", """
        static string D<T>(int n) where T : IFrom<T> { var b = (T)n; return b + "" + (int)b; }
        public static string Run() => D<Fr>(4);
        """)]
    public void GenericInClass12_run_as_in_dotnet(string name, string body) => SameElsewhere(name, GenericInClass12Types, body);

    // The thirteenth audit's: static properties of generic types, named tuples' arrays, a struct's 'with', a span's structs, spreads.
    private const string Audited13Types = """
        public readonly record struct Maybe<T>(bool Has, T? V) { public static Maybe<T> None => default; public static Maybe<T> Of(T? v) => v is null ? None : new(true, v); public static string Nm => typeof(T).Name; }
        public static class G { public static Maybe<T> First<T>(List<T> l) => l.Count > 0 ? new(true, l[0]) : Maybe<T>.None; public static string N<T>() => Maybe<T>.Nm; public static int Cnt<T>() where T : struct, Enum => Vals<T>.All.Length; public static bool Eq<T>(T a, T b) => Cp<T>.C.Equals(a, b); public static T Two<T>() where T : System.Numerics.INumber<T> => Num<T>.Two; }
        public class Vals<T> where T : struct, Enum { public static T[] All => Enum.GetValues<T>(); public static string Names { get { return string.Join("|", Enum.GetNames<T>()); } } }
        public class Cp<T> { public static EqualityComparer<T> C => EqualityComparer<T>.Default; }
        public class Num<T> where T : System.Numerics.INumber<T> { public static T Two => T.One + T.One; }
        public class Opt<T> { public T? V { get; init; } public static Opt<T> Empty => new() { V = default }; public Opt<T> Or(bool b) => b ? this : Empty; public static int Ct { get; set; } }
        public enum Co { Red, Blue }
        public class Pt { public (string Name, int Q)[] R { get; set; } = new (string, int)[1]; public (string Name, int Q)[] Get() { return new[] { ("g", 3) }; } }
        public class W<T> { public required T R { get; set; } }
        public struct Mx { int _c; public int C { get => _c; set => _c = Math.Max(0, value); } public int D { get; set; } }
        public struct Pn { public int X; public Pn(int x) { X = x; } public void Inc() { X++; } }
        public struct En : IEnumerable<int> { public IEnumerator<int> GetEnumerator() { yield return 1; yield return 2; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        """;

    [Theory]
    [InlineData("opt", """
        L("" + (new Opt<int> { V = 3 }.Or(false).V) + new Opt<string> { V = "q" }.Or(false).V + new Opt<int> { V = 3 }.Or(true).V); Opt<int>.Ct++; L("" + Opt<int>.Ct + Opt<string>.Ct);
        """)]
    [InlineData("none", """
        L(G.First([1]) + ""); L(G.First(new List<string>()).Has + ""); L("" + Maybe<string>.Of(null).Has + Maybe<int>.Of(3).V); L(G.N<int>() + G.N<string>());
        """)]
    [InlineData("vals", """
        L("" + G.Cnt<Co>() + Vals<Co>.Names); L("" + G.Two<int>() + G.Two<double>());
        """)]
    [InlineData("tup", """
        (string N, int Q)[] a = new[] { ("a", 1) }; (string N, int Q)[] b = new List<int> { 1 }.Select(x => ("k", x)).ToArray(); L(a[0].N + b[0].Q); var p = new Pt { R = new[] { ("z", 2) } }; L(p.R[0].Name + p.Get()[0].Name); p.R = new[] { ("y", 2) }; L(p.R[0].Name); a = a.Select(x => (x.N, x.Q + 1)).ToArray(); L("" + a[0].Q); L("" + new Pt().R[0].Q);
        """)]
    [InlineData("reft", """
        void Up(ref int x) => x++; var t = (A: 1, B: 2); Up(ref t.A); L("" + t.A); (int A, int B)[] arr = [(1, 2)]; Up(ref arr[0].A); L("" + arr[0].A); Interlocked.Increment(ref t.B); L("" + t.B); int.TryParse("4", out t.A); L("" + t);
        """)]
    [InlineData("req", """
        try { System.Text.Json.JsonSerializer.Deserialize<W<int>>("{}"); } catch (System.Text.Json.JsonException e) { L(e.Message); }
        """)]
    [InlineData("with", """
        var a = new Mx { C = 1, D = 1 }; var b = a with { C = 5, D = 7 }; L("" + b.C + b.D + a.C); L("" + (a with { C = -4 }).C); var log = ""; int F(int i) { log += i; return i; } var c = new Mx() with { D = F(1), C = F(-2) }; L(log + c.C + c.D);
        """)]
    [InlineData("span", """
        Pn[] a = [new(1), new(5)]; Span<Pn> s = a; s[0].Inc(); L("" + a[0].X); a.AsSpan()[1].Inc(); L("" + a[1].X); Memory<Pn> m = a; m.Span[0].Inc(); L("" + a[0].X); Span<Pn> k = stackalloc Pn[2]; k[1].Inc(); L("" + k[1].X); ReadOnlySpan<Pn> ro = a; ro[0].Inc(); L("" + a[0].X); s[^1].Inc(); L("" + a[1].X);
        """)]
    [InlineData("spread", """
        System.Collections.Immutable.ImmutableArray<int> ia = [1, 2]; int[] x = [0, .. ia]; L(string.Join(",", x)); List<int> y = [.. ia, 3]; L(string.Join(",", y)); ia = [.. ia, 3]; L(string.Join(",", ia)); HashSet<int> z = [.. ia]; L("" + z.Count); int[] w = [.. new En(), 5]; L(string.Join(",", w));
        """)]
    [InlineData("awaits", """
        async Task T() { await Task.Delay(1); throw new Exception("boo"); } try { await T().ConfigureAwait(ConfigureAwaitOptions.None); } catch (Exception e) { L(e.Message); } try { await T().ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext); } catch (Exception e) { L(e.Message); }
        """)]
    [InlineData("base64 lines", """
        { foreach (var n in new[] { 0, 1, 56, 57, 58, 114, 115 }) foreach (var how in new[] { Base64FormattingOptions.None, Base64FormattingOptions.InsertLineBreaks }) { var b = Enumerable.Range(0, n).Select(i => (byte)(i * 3)).ToArray(); var s = Convert.ToBase64String(b, how); L(s.Length + "," + s.IndexOf("\r\n") + "," + s.EndsWith("\n") + "," + (s == Convert.ToBase64String(b.AsSpan(), how)) + "," + Convert.FromBase64String(s).Length); } }
        { var b = Enumerable.Range(0, 200).Select(i => (byte)i).ToArray(); L(Convert.ToBase64String(b.AsSpan(), Base64FormattingOptions.InsertLineBreaks).Replace("\r", "<r>").Replace("\n", "<n>")); }
        { ReadOnlySpan<byte> s = new byte[] { 1, 2, 255 }; L(Convert.ToBase64String(s)); L(Convert.ToHexString(s)); L(Convert.ToHexString([1, 255])); L(Convert.ToHexStringLower([1, 255])); L(Convert.ToBase64String(s, Base64FormattingOptions.None)); }
        { byte[] n = null!; try { L(Convert.ToHexString((ReadOnlySpan<byte>)n) + "|"); L(Convert.ToBase64String((ReadOnlySpan<byte>)n) + "|"); } catch (Exception e) { L(e.Message); } }
        """)]
    public void Audited13_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Audited13Types, body);

    // The fourteenth audit's: places given as out, read-only dictionaries' keys, char? steps, base values.
    private const string Audited14Types = """
        public struct Hs { public (int A, int B) T; }
        public class Hc { public Hs H; public (int A, int B) T; }
        public interface IHx { int X { get; set; } }
        public struct Hx : IHx { public int X { get; set; } }
        public static class Gx { public static T W<T>(T t) where T : struct, IHx => t with { X = 9 }; }
        public class Vb { protected int _p; public virtual int P { get => _p; set => _p = value + 1; } public virtual string A { get; set; } = "a"; public string Both() => A + P; }
        public class Vd : Vb { public override int P { get => base.P * 10; set { base.P = value * 2; } } public override string A { get; set; } = "d"; public string Base() => base.A + "/" + A; public void SetBase(string s) { base.A = s; } }
        public class Ve : Vd { public override string A { get => "e" + base.A; set => base.A = value + "!"; } }
        public static class An { public static T Id<T>(T t) => t; public static List<T> Ls<T>(T t) => new() { t }; }
        """;

    [Theory]
    [InlineData("char nullable", """
        char? c = 'a'; var w = c++; L("" + w + c); var p = --c; L("" + p + c); char?[] a = { null, 'z' }; a[0]++; a[1]--; L("" + a[0] + a[1] + (a[0] is null)); c = null; var q = c--; L("" + q + (++c is null));
        """)]
    [InlineData("bytes text", """
        L(BitConverter.ToString(new byte[] { 1, 171 })); L("[" + BitConverter.ToString(new byte[0]) + "]"); byte[] n = null!; try { L(BitConverter.ToString(n)); } catch (Exception e) { L(e.Message); }
        """)]
    [InlineData("out to a place", """
        var v = new int[2]; int i = 0; int.TryParse("5", out v[i++]); L("" + i + v[0]); int.TryParse("x", out v[0]); L("" + v[0]); try { int.TryParse("5", out v[7]); } catch (Exception e) { L(e.GetType().Name); } var d = new Dictionary<string, Hx> { ["a"] = new Hx { X = 4 } }; var hs = new Hx[1]; L("" + d.TryGetValue("a", out hs[0]) + hs[0].X); hs[0].X = 9; L("" + d["a"].X); var ls = new long[1]; L("" + long.TryParse("77", out ls[0]) + ls[0]); var ds = new DateTime[1]; L("" + DateTime.TryParseExact("2024-01-02", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out ds[0]) + ds[0].Day); var es = new DayOfWeek[2]; Enum.TryParse("Monday", out es[1]); L("" + es[1]); var g = new double[1, 2]; double.TryParse("1.5", System.Globalization.CultureInfo.InvariantCulture, out g[0, 1]); L("" + (g[0, 1] * 2)); bool.TryParse("true", out (new bool[1])[0]); d.Remove("a", out hs[0]); L("" + hs[0].X + d.Count);
        """)]
    [InlineData("out within a place", """
        var h = new Hc(); int.TryParse("8", out h.T.A); int.TryParse("9", out h.H.T.B); var a = new (int Q, int R)[2]; int.TryParse("7", out a[1].Q); L($"{h.T.A}{h.H.T.B}{a[1].Q}");
        """)]
    [InlineData("read-only dictionary keys", """
        var d = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(new Dictionary<string, int> { ["b"] = 2, ["a"] = 1 }); var k = d.Keys; L(string.Join("|", k.OrderBy(x => x)) + k.Contains("b") + k.Contains("z") + string.Join("", d.Values.Select(v => v * 2))); L(System.Text.Json.JsonSerializer.Serialize(d.Values.ToList()) + d.Keys.ToArray().Length + d.Values.Max()); List<string> l = [.. d.Keys]; L("" + l.Count); foreach (var (x, y) in d) L(x + y); IEnumerable<string> e = d.Keys; L("" + e.Count()); System.Collections.ObjectModel.ReadOnlyDictionary<string, int>.KeyCollection kc = d.Keys; L("" + kc.Count);
        """)]
    [InlineData("with on a type parameter", """
        L("" + Gx.W(new Hx { X = 1 }).X);
        """)]
    [InlineData("virtual setters", """
        var b = new Vb { P = 1 }; Vb d = new Vd { P = 3 }; d.P += 1; L(b.Both() + d.Both());
        """)]
    [InlineData("the base value", """
        var d = new Vd(); L(d.Base()); d.A = "x"; L(d.Base()); d.SetBase("q"); L(d.Base() + d.Both()); var e = new Ve(); e.A = "z"; L(e.A + e.Base()); e.SetBase("w"); L(e.A + e.Base());
        """)]
    [InlineData("anonymous generics", """
        var a = An.Id(new { X = 1, Y = "q" }); L(a.X + a.Y + a); var l = An.Ls(new { X = 2 }); l.Add(new { X = 3 }); L("" + l.Sum(q => q.X) + (l[0] == l[1]) + l[0].Equals(new { X = 2 }));
        """)]
    public void Audited14_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Audited14Types, body);

    // Cultures and comparisons only known when it runs, setters of structs through an interface or a T, sorted lookups.
    private const string Audited14bTypes = """
        public class Q { public List<string> Options { get; set; } = new(); public int Answer { get; set; } public string S { get; set; } = ""; public DateTime D { get; set; } public Q? In { get; set; } }
        public static class Cu { public static readonly CultureInfo Inv = CultureInfo.InvariantCulture; public static readonly IFormatProvider Ip = CultureInfo.InvariantCulture; public static string Css(double d, CultureInfo c) => string.Create(c, $"{d}px"); public static string Css2(double d, IFormatProvider c) => string.Create(c, $"{d:N2}px"); public static bool Has(this string? s, string q, StringComparison c = StringComparison.OrdinalIgnoreCase) => s?.IndexOf(q, c) >= 0; }
        public interface IHx { int X { get; set; } void Go(); int this[int i] { get; set; } }
        public struct Hx : IHx { int _x; public int X { get => _x; set => _x = value + 1; } public void Go() => _x += 10; public int this[int i] { get => _x + i; set => _x = value; } }
        public struct Hy : IHx { public int X { get; set; } public void Go() => X += 10; public int this[int i] { get => X + i; set => X = value; } }
        public class Hz : IHx { int _x; public int X { get => _x; set => _x = value + 1; } public void Go() => _x += 10; public int this[int i] { get => _x + i; set => _x = value; } }
        public static class Gz { public static int A<T>(T t) where T : struct, IHx { var c = t; c.X = 5; return c.X; } public static int B<T>(T t) where T : struct, IHx { t.X = 5; t.X += 2; t.X++; return t.X; } public static int C<T>(T t) where T : IHx { t.Go(); t[1] = 7; return t.X; } public static int D<T>(ref T t) where T : IHx { t.X = 5; return t.X; } public static int E<T>(T[] t) where T : struct, IHx { t[0].X = 5; t[0].Go(); return t[0].X; } public static int F<T>(T t) where T : struct, IHx { IHx i = t; i.X = 5; return i.X * 100 + t.X; } }
        """;

    [Theory]
    [InlineData("culture kept in a local", """
        var inv = CultureInfo.InvariantCulture; L(string.Create(inv, $"{1234.5}")); L(string.Create(inv, $"{1234.5:N2} {new DateTime(2024, 3, 1):MMMM} {.5:P0} {1.5m} {12345L:N0} {1.5f} {TimeSpan.FromSeconds(1.5):g} {(double?)2.5}")); var cur = CultureInfo.CurrentCulture; L(string.Create(cur, $"{1234.5:N2}"));
        """)]
    [InlineData("culture as a parameter", """
        L(Cu.Css(1.5, CultureInfo.InvariantCulture) + Cu.Css(1.5, CultureInfo.CurrentCulture) + Cu.Css2(1234.5, CultureInfo.InvariantCulture) + Cu.Css2(1234.5, null!)); foreach (var c in new[] { CultureInfo.InvariantCulture, CultureInfo.CurrentCulture }) L(string.Create(c, $"{1.5}"));
        """)]
    [InlineData("semaphore time span", """
        var g = new SemaphoreSlim(1); L("" + await g.WaitAsync(TimeSpan.FromSeconds(5)) + await g.WaitAsync(TimeSpan.Zero) + await g.WaitAsync(TimeSpan.FromMilliseconds(5), CancellationToken.None));
        """)]
    [InlineData("semaphore wait", """
        var g = new SemaphoreSlim(1); L("" + g.Wait(TimeSpan.Zero) + g.Wait(0));
        """)]
    [InlineData("culture kept in a field", """
        L(1234.5.ToString(Cu.Inv) + 1234.5.ToString("N1", Cu.Inv) + 1.5.ToString(Cu.Ip) + string.Create(Cu.Inv, $"{1.5}") + double.Parse("1.5", Cu.Inv));
        """)]
    [InlineData("culture chosen", """
        IFormatProvider? p = null; L(1.5.ToString(p ?? CultureInfo.InvariantCulture)); var f = true; L(1.5.ToString(f ? CultureInfo.InvariantCulture : CultureInfo.CurrentCulture));
        """)]
    [InlineData("culture of Format", """
        var inv = CultureInfo.InvariantCulture; L(string.Format(inv, "{0:P0} {1:N2}", .5, 1234.5)); var sb = new StringBuilder(); sb.AppendFormat(inv, "{0:N1}", 1234.5); sb.Append(inv, $"{1.5}"); L(sb.ToString());
        """)]
    [InlineData("culture of AppendLine", """
        var sb = new StringBuilder(); sb.AppendLine(CultureInfo.InvariantCulture, $"{1.5}"); sb.AppendLine(Cu.Inv, $"{2.5}"); L(sb.ToString().Replace("\r", ""));
        """)]
    [InlineData("culture nested", """
        var inv = CultureInfo.InvariantCulture; L(string.Create(inv, $"{1.5} {$"{2.5}"} {string.Create(CultureInfo.CurrentCulture, $"{3.5}")} {4.5}{(true ? 1.5 : 2)}{1.5,8:N1}|")); L(FormattableString.Invariant($"{1.5}{$"{1.5}"}"));
        """)]
    [InlineData("after nested braces", """
        var i = 2; var l = new List<int> { 1 }; string? x = null; var q = new Q { Options = { "a", "b" }, Answer = i + 1 }; L("" + q.Answer + q.Options.Count); q = new Q { Options = { "a" }, Answer = 1, S = x ?? "z", D = new DateTime(2024, 1, 1).AddDays(1) }; L("" + q.Answer + q.S + q.D.Day); q = new Q { Options = { "a" }, S = i > 1 ? "k" : "m" }; L(q.S);
        """)]
    [InlineData("after nested braces 2", """
        var i = 2; string? x = null; var q = new Q { Options = { "a" }, Answer = i * 2, S = (x ?? "z") + i.ToString("D3") + "ab".Length, D = DateTime.Now.Date.AddDays(1) }; L(q.Answer + q.S + (q.D > DateTime.Now)); q = new Q { Options = { "b" }, S = i > 1 ? "k" : "m", Answer = -i }; L(q.S + q.Answer);
        """)]
    [InlineData("comparison kept", """
        L("" + "Abc".Has("B") + "Abc".Has("B", StringComparison.Ordinal) + ((string?)null).Has("a")); var c = StringComparison.OrdinalIgnoreCase; L("" + "Abc".Contains("B", c) + "Abc".StartsWith("a", c) + "Abc".EndsWith("C", c) + "Abc".Equals("aBC", c) + string.Equals("a", "A", c) + "abA".LastIndexOf("a", c) + "abc".IndexOf('B', c) + "abc".Contains('B', c) + string.Compare("a", "B", c));
        """)]
    [InlineData("comparisons all", """
        var bad = (StringComparison)9; try { L("" + "a".Contains("b", bad)); } catch (Exception e) { L(e.Message); } foreach (var k in new[] { StringComparison.CurrentCulture, StringComparison.CurrentCultureIgnoreCase, StringComparison.InvariantCulture, StringComparison.InvariantCultureIgnoreCase, StringComparison.Ordinal, StringComparison.OrdinalIgnoreCase }) { L(k + ":" + "Straße abc".Contains("ABC", k) + "Straße".StartsWith("STR", k) + "a".Equals("A", k) + Math.Sign(string.Compare("a", "B", k)) + "xaA".IndexOf("A", k) + "xaA".LastIndexOf("a", k) + "xax".EndsWith("X", k) + "abab".IndexOf("AB", 1, k)); } int n = 0; string S1() { n++; return "abc"; } var kk = StringComparison.OrdinalIgnoreCase; L("" + S1().Contains(S1().ToUpper(), kk) + n);
        """)]
    [InlineData("tuple made with new", """
        (int A, int B) t = new(1, 2); L("" + t.A + t); List<(string N, int Qq)> u = [new("b", 2)]; L(u[0].N + u[0].Qq); var w = new ValueTuple<int, string>(3, "c"); L("" + w.Item1 + w.Item2);
        """)]
    [InlineData("tuple made with new 2", """
        (int, string) t = new(); L(t.Item1 + "|" + (t.Item2 is null)); (int A, (string B, double C) D) u = new(1, new("x", 2)); L(u.D.B + u.D.C + u); Dictionary<(int, int), string> d = new() { [new(1, 2)] = "v" }; L(d[(1, 2)]); (int?, long)? nn = new(1, 2); L("" + nn);
        """)]
    [InlineData("sorted lookups", """
        var d = new SortedDictionary<string, int> { ["a"] = 1 }; L("" + d.GetValueOrDefault("a") + d.GetValueOrDefault("b", 7) + d.TryAdd("c", 1) + d.TryAdd("a", 1) + d.Count);
        """)]
    [InlineData("sorted lookups 2", """
        var d = new SortedList<int, string> { [2] = "b" }; L(d.GetValueOrDefault(2) + (d.GetValueOrDefault(3) is null) + d.GetValueOrDefault(3, "z") + d.TryAdd(2, "q") + d.TryAdd(1, "a") + d.Values[0]); var e = new SortedDictionary<string, int>(); try { e.TryAdd(null!, 1); } catch (Exception x) { L(x.Message); } var c = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(); c["a"] = 1; L("" + c.GetValueOrDefault("a") + c.GetValueOrDefault("z", 4) + c.Count);
        """)]
    [InlineData("concurrent comparer", """
        var d = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase); d["A"] = 1; L("" + d["a"] + d.GetValueOrDefault("a") + d.GetOrAdd("A", 5));
        """)]
    [InlineData("enum ignore case", """
        var ic = true; L("" + Enum.TryParse<DayOfWeek>("monday", ic, out var c) + c + Enum.Parse<DayOfWeek>("friday", ic)); ic = false; L("" + Enum.TryParse<DayOfWeek>("monday", ic, out c) + c);
        """)]
    [InlineData("struct setters in a generic", """
        { L(Gz.A(new Hx()) + " " + Gz.A(new Hy())); }
        { L(Gz.B(new Hx()) + " " + Gz.B(new Hy())); }
        { L(Gz.C(new Hx()) + " " + Gz.C(new Hy()) + " " + Gz.C(new Hz())); }
        { var x = new Hx(); var y = new Hy(); var z = new Hz(); L(Gz.D(ref x) + " " + Gz.D(ref y) + " " + Gz.D(ref z) + x.X + y.X + z.X); }
        { L(Gz.E(new Hx[1]) + " " + Gz.E(new Hy[1])); }
        """)]
    [InlineData("struct made in a generic", """
        T Mk<T>() where T : IHx, new() => new T { X = 5 }; L(Mk<Hx>().X + " " + Mk<Hy>().X + " " + Mk<Hz>().X);
        """)]
    [InlineData("struct setters through an interface", """
        L(Gz.F(new Hx()) + " " + Gz.F(new Hy()));
        IHx? i = new Hx(); i!.X = 3; IHx j = i; j.X++; L(i.X + ""); (i.X, var q) = (7, 1); L(i.X + "" + q); i.X = i.X = 2; L("" + (i.X = 9) + i.X); IHx? n = null; try { n!.X = 1; } catch (NullReferenceException) { L("nre"); } n?.Go(); foreach (var k in new IHx[] { new Hx(), new Hy(), new Hz() }) { k.X -= 3; k.X = k.X * 2; L(k.X + ""); } int.TryParse("5", out var u); i.X = u; L(i.X + "");
        """)]
    public void Audited14b_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Audited14bTypes, body);

    // Properties set and changed through an interface, cultures for values held as object, initial values an override replaces.
    private const string Audited15Types = """
        public interface IY { int X { get; set; } string? S { get; set; } }
        public class Cp : IY { public int X { get; set; } public string? S { get; set; } }
        public class Cv : IY { public virtual int X { get; set; } = 1; public string? S { get; set; } }
        public class Cw : Cv { int _z; public override int X { get => _z; set => _z = value * 2; } }
        public class Cx : Cv { public override int X { get => base.X + 100; } }
        public abstract class Ca : IY { public abstract int X { get; set; } public string? S { get; set; } }
        public class Cb : Ca { public override int X { get; set; } = 7; }
        public record Pd(double V, DateTime D, object O);
        public class Uin { public int V { get; set; } }
        public class Uh { public Uin In { get; set; } = new(); public List<int> L2 { get; } = new(); public int A { get; set; } public string? B { get; set; } }
        public class Cc { public CultureInfo? C { get; set; } }
        public class Pv { public virtual int X { get; set; } = 1; public int R() => X; }
        public class Pw : Pv { int _z; public override int X { get => _z; set => _z = value * 2; } }
        public class Cu : Pv { public override int X { get; set; } = 5; }
        public class Cy : Pv { int _z = 3; public override int X { get => _z + base.X; set { _z = value; base.X = value * 2; } } }
        public abstract class Cq { protected Cq() { X = 4; } public virtual int X { get; set; } = 1; }
        public class Cr : Cq { int _z; public override int X { get => _z; set => _z = value * 2; } }
        public class Bi { public virtual string Name { get; set; } = "base"; }
        public class Ci : Bi { public event Action<string>? Changed; public int N; string _n = "mine"; public override string Name { get => _n; set { _n = value; N++; Changed?.Invoke(value); } } }
        public class Cg : Pv { public override int X { get => 42; } }
        public class Cj : Pv { int _z; public Cj(int z) { X += z; } public override int X { get => _z; set => _z = value * 2; } }
        """;

    [Theory]
    [InlineData("set through an interface", """
        foreach (var y in new IY[] { new Cp(), new Cv(), new Cw(), new Cx(), new Cb() }) { y.X = 5; L(y.X + ""); y.X++; L(y.X + ""); y.X += 3; L(y.X-- + " " + y.X); y.S += "a"; y.S ??= "b"; y.S += y.X; L(y.S!); }
        """)]
    [InlineData("changed through an interface", """
        void Inc<T>(T t) where T : IY { t.X++; t.X *= 3; t.S += "q"; } var a = new Cp(); Inc(a); var b = new Cw(); Inc(b); IY c = new Cb(); Inc(c); L(a.X + a.S + b.X + b.S + c.X + c.S); IY? n = null; try { n!.X++; } catch (NullReferenceException) { L("nre"); } var q = 0; IY G() { q++; return a; } G().X++; G().X += q; L(a.X + " " + q); var old = a.X; L("" + (c.X++ + ++c.X) + old);
        """)]
    [InlineData("a culture for values held as object", """
        var inv = CultureInfo.InvariantCulture; string T<T0>(T0 t) => string.Create(inv, $"{t}|{t,8}"); L(T<object>(1.5)); L(T(1.5)); L(T<object?>(null)); L(T<object>(new DateTime(2024, 3, 4))); L(T<object>(new DateOnly(2024, 3, 4))); L(T<object>(new TimeOnly(5, 6))); L(T<object>(TimeSpan.FromHours(1.5))); L(T<object>("s") + T<object>('c') + T<object>(true) + T<object>(DayOfWeek.Friday) + T<object>(-5) + T<object>(1.5f) + T<object>(2.50m) + T<object>(5L));
        """)]
    [InlineData("a culture for objects that write themselves", """
        { var inv = CultureInfo.InvariantCulture; object p = new Pd(1.5, new DateTime(2024, 3, 4), 2.5); L(string.Create(inv, $"{p}")); object t = (1.5, 2); L(string.Create(inv, $"{t}")); object a = new { V = 1.5 }; L(string.Create(inv, $"{a}")); object g = Guid.Empty; L(string.Create(inv, $"{g}")); double? d = 1.5; object od = d; L(string.Create(inv, $"{od}{d}")); }
        { var ds = new[] { new DateTime(2024, 3, 4), new DateTime(2024, 3, 5) }; L(string.Join(";", ds)); L(string.Join(";", ds.Select(x => (object)x))); L(string.Join(";", new object[] { 1.5, 2.5, ds[0] })); L(string.Concat(new object[] { 1.5, 2.5 })); L((ds[0], 1.5).ToString()); L(new List<object> { 1.5, ds[1] }.Select(x => x.ToString()).Aggregate("", (x, y) => x + y)); L(new List<object> { 1.5, ds[1] }.Select(x => $"{x}").Aggregate("", (x, y) => x + y)); }
        """)]
    [InlineData("a culture is read once", """
        var c = new Cc { C = CultureInfo.InvariantCulture }; var l = c.C; string Sw() { l = CultureInfo.CurrentCulture; c.C = null; return "s"; } L(string.Create(l, $"{1.5}{Sw()}{2.5}")); c.C = CultureInfo.InvariantCulture; L(string.Create(c.C, $"{1.5}{Sw()}{2.5}")); c.C = CultureInfo.InvariantCulture; L(string.Format(c.C, "{0} {1}", 1.5, 2.5)); var sb = new StringBuilder(); sb.Append(c.C, $"{1.5}{Sw()}{2.5}").Append('x').AppendLine(c.C, $"{1.5}").AppendFormat(l, "{0}", 1.5); L(sb.ToString());
        """)]
    [InlineData("a concurrent dictionary of another", """
        var src = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }; var d = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(src, StringComparer.OrdinalIgnoreCase); L(d["A"] + "" + d.Count); try { new System.Collections.Concurrent.ConcurrentDictionary<string, int>(new[] { KeyValuePair.Create("a", 1), KeyValuePair.Create("a", 2) }); } catch (ArgumentException e) { L(e.Message); } var e2 = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(StringComparer.Ordinal); e2["x"] = 1; L(e2.Count + ""); var e3 = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(src.Where(p => p.Value > 1)); L(e3["b"] + "");
        """)]
    [InlineData("waiting in a semaphore", """
        var g = new SemaphoreSlim(2); g.Wait(); g.Wait(CancellationToken.None); L(g.CurrentCount + "" + g.Wait(0, default) + g.Wait(TimeSpan.Zero, default)); var cts = new CancellationTokenSource(); cts.Cancel(); try { g.Wait(cts.Token); } catch (OperationCanceledException) { L("c"); } try { g.Wait(5, cts.Token); } catch (OperationCanceledException) { L("c"); } var c3 = new CancellationTokenSource(Timeout.InfiniteTimeSpan); L(c3.IsCancellationRequested + ""); L(Timeout.InfiniteTimeSpan.ToString());
        """)]
    [InlineData("after nested braces that change nothing", """
        var i = 2; var q = new List<int>(); var u = new Uh { In = { V = Math.Max(1, 2) }, A = i * 10 + 1, L2 = { 1, 2 }, B = $"{i}" }; L(u.A + u.B + u.In.V);
        """)]
    [InlineData("initial values an override never sees", """
        { L(new Pw().X + " " + new Pw().R()); }
        { L(new Cu().X + " " + new Cu().R()); }
        { var y = new Cy(); L(y.X + ""); y.X = 10; L(y.X + ""); }
        { L(new Cr().X + ""); }
        { L(new Pw { X = 4 }.X + ""); }
        { var n = new List<string>(); var i = new Ci { Name = "x" }; i.Changed += s => n.Add(s); i.Name = "y"; L(i.Name + string.Join(",", n) + i.N); L(new Cg().X + ""); L(new Cj(3).X + ""); }
        """)]
    public void Audited15_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Audited15Types, body);

    // Arrays of structs that are a query's items, disposables of another project.
    private const string Audited15bTypes = """
        public record struct Pt(int X, int Y);
        public class Set1 { public List<string> Recent { get; } = new(); public object? W { get; set; } }
        public class Dz : IDisposable { public void Dispose() { GC.SuppressFinalize(this); } }
        public class Dn : IDisposable { public bool Gone { get; set; } public void Dispose() { Gone = true; } }
        public class Am : IAsyncDisposable { public bool Gone { get; set; } public ValueTask DisposeAsync() { Gone = true; return ValueTask.CompletedTask; } }
        """;

    [Theory]
    [InlineData("arrays of structs that are items themselves", """
        { var win = new[] { (0, 0), (0, 1) }; var all = new[] { win }; L("" + all.Contains(win)); IEnumerable<(int, int)[]> e = all; L("" + e.Contains(win) + e.ToList().IndexOf(win)); }
        { var x = new[] { new[] { (1, 2) } }.Append(new[] { (3, 4) }).ToArray(); L("" + x[1].Length + x[1][0].Item1); foreach (var l in x.Prepend(new[] { (5, 5), (6, 6) })) L($"{l.Length} {l[0]}"); L("" + Enumerable.Repeat(new[] { new Pt(1, 2) }, 2).Sum(p => p[0].Y) + new Pt[0][].DefaultIfEmpty(new[] { new Pt(3, 4) }).First()![0].X); L("" + new Pt[0][].FirstOrDefault([new Pt(7, 8)])![0].X); }
        { L(string.Concat("aabbb".Aggregate(new (char C, int N)[0], (a, c) => a.Length > 0 && a[^1].C == c ? [.. a[..^1], (c, a[^1].N + 1)] : [.. a, (c, 1)]).Select(p => $"{p.N}{p.C}"))); }
        { var rows = new[] { new { C = new[] { ("a", 1) } } }; L(rows.Select(r => r.C).Where(c => c.Length > 1).FirstOrDefault([("none", 0)])![0].Item1); L(rows.Select(r => r.C).SelectMany(c => c).Count() + ""); }
        """)]
    [InlineData("arrays of structs in queries", """
        { var a = new[] { new Pt(1, 1) }; var q = a.Concat(a).ToList(); var r = q[0]; r.X = 5; q[1] = q[1] with { X = 9 }; L(q[0] + "" + q[1] + a[0]); var z = a.Zip(a, (u, v) => u.X + v.Y); L(z.First() + ""); var un = a.Union(new[] { new Pt(1, 1), new Pt(2, 2) }).ToArray(); un[0].X = 77; L(a[0].X + "" + un.Length); }
        { var board = new int[9]; var lines = new[] { new[] { (0, 0), (1, 1) }, new[] { (2, 2) } }; var best = lines.MaxBy(l => l.Length)!; L(best.Length + ""); L(lines.OrderBy(l => l.Length).First()[0].Item1 + ""); L(lines.Distinct().Count() + "" + lines.Except(new[] { best }).Count() + lines.Zip(lines, (a, b) => ReferenceEquals(a, b)).All(x => x) + lines.ToDictionary(l => l.Length)[2].Length + lines.SequenceEqual(lines.ToList()) + lines.GroupBy(l => l).Count() + lines.Last().Append((9, 9)).Count() + lines.ElementAtOrDefault(5)?.Length + lines.Chunk(1).First()[0].Length); var agg = lines.Aggregate(new List<(int, int)>(), (a, l) => { a.AddRange(l); return a; }); L(agg.Count + ""); L(lines.Aggregate((a, b) => a.Length > b.Length ? a : b).Length + ""); L("" + ((IEnumerable<(int, int)[]>)lines).Contains(lines[1]) + lines.Append(null!).Last()); }
        """)]
    [InlineData("disposed through the interface", """
        { IDisposable x = new Dz(); x.Dispose(); }
        { IDisposable x = new Dn(); x.Dispose(); L(((Dn)x).Gone + ""); }
        { var d = new Dn(); var l = new List<IDisposable> { d }; foreach (var y in l) y.Dispose(); L(d.Gone + ""); }
        { var d = new Dn(); void Done(IDisposable? z) => z?.Dispose(); Done(d); L(d.Gone + ""); }
        { var d = new Dn(); using (d) L("in"); L(d.Gone + ""); }
        { var a = new Am(); await using (a) { } L(a.Gone + ""); var b = new Am(); IAsyncDisposable i = b; await i.DisposeAsync(); L(b.Gone + ""); }
        { var d = new Dn(); void All<T>(T t) where T : IDisposable => t.Dispose(); All(d); L(d.Gone + ""); }
        { var d = new Dn(); void All<T>(T? t) where T : class, IDisposable => t?.Dispose(); All(d); L(d.Gone + ""); }
        """)]
    public void Audited15b_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Audited15bTypes, body);

    // Deconstruction that converts, comparers as values, values after nested braces, Deconstruct in patterns, frozen and concurrent collections gone through, ref returns
    private const string Conversions17Types = """
        public class Rt { public int W { get; set; } public int H { get; set; } public void Deconstruct(out int w, out int h) { w = W; h = H; } }
        public struct Sp { public int A; public string B; public void Deconstruct(out int a, out string b) { a = A; b = B; } }
        public class Wn { public int A; public int B; public Wn(int a, int b) { A = a; B = b; } }
        public class St { public List<string> Recent { get; } = new(); public Wn? W { get; set; } public Rt R { get; set; } = new(); public int N { get; set; } public object? O { get; set; } }
        public static class Rf { public static ref int At(int[] a, int i) => ref a[i]; public static ref T First<T>(List<T> l, T[] a) { if (a.Length == 0) throw new InvalidOperationException("none"); return ref a[0]; } }
        public class Gd { int[] _c = new int[9]; public ref int this[int x, int y] => ref _c[y * 3 + x]; public ref int Cell(int i) { return ref _c[i]; } int _n; public ref int N => ref _n; public int Sum => _c.Sum() + _n; }
        public static class Wv { }
        """;

    [Theory]
    [InlineData("d1", """
        (long a, long b) = (0, 1); (a, b) = (b, a + b); L(a + " " + b); decimal m; double y; (m, y) = (1, 2.5); L(m + " " + y); long p, q; (p, q) = (3, 4); L(p + q + ""); (long z, _) = (int.MaxValue, 1); L(z + 1 + ""); object o1; (o1, int i) = (5, 6); L(o1.Equals(5) + "" + i); int? nn; (nn, i) = (5, 6); L(nn + ""); (long u, (decimal v, string w)) = (1, (2, "x")); L(u + " " + v + w); int c; (c, i) = ('a', 1); L(c + ""); foreach ((long k, decimal t) in new[] { (1, 2), (3, 4) }) L(k + "" + t); var arr = new long[2]; (arr[0], arr[1]) = (1, 2); L(arr[0] + arr[1] + "");
        """)]
    [InlineData("d2", """
        long a = 5; int x = 1; (a, x) = (x, 7); L(a + "" + x); float f; (f, x) = (16777217, 1); L(f + ""); (double g, double h) = (1, 2); L(g / h + "");
        """)]
    [InlineData("e1", """
        IEqualityComparer<string> c = EqualityComparer<string>.Default; L(c.Equals("a", "a") + "" + c.Equals("a", null)); var d = new Dictionary<string, int>(c) { ["a"] = 1 }; L(d["a"] + ""); var ce = EqualityComparer<int>.Default; L(ce.Equals(1, 1) + "" + ce.Equals(1, 2)); IEqualityComparer<string>? n = null; var k = n ?? EqualityComparer<string>.Default; L(k.Equals("x", "x") + ""); bool Same<T>(T p, T q, IEqualityComparer<T>? by = null) { by ??= EqualityComparer<T>.Default; return by.Equals(p, q); } L(Same(1.5, 1.5) + "" + Same((1, "a"), (1, "a")) + Same("A", "a", StringComparer.OrdinalIgnoreCase) + Same<string?>(null, null)); L(new[] { "a", "a" }.Distinct(EqualityComparer<string>.Default).Count() + "");
        """)]
    [InlineData("n1", """
        var s = new St { Recent = { "a" }, W = new(10, -5), N = 3 }; L(s.W!.A + "" + s.N + s.Recent[0]); var next = 0; int Next() => ++next; var q = new St { R = { W = Next() }, N = next * 10, O = new Wn(Next(), 1) }; L(q.N + "" + next); var i = 1; var r = new St { Recent = { "" + i++ }, N = i + 1, W = new(i, i++) , R = { H = i } }; L(r.N + "" + r.W!.A + r.W.B + r.R.H);
        """)]
    [InlineData("p1", """
        string F(object v) => v switch { Rt (2, var h) => "two" + h, Rt (_, > 5) { W: 1 } => "tall", Rt (var w, var h) r when w == h => "sq" + r.W, Rt => "rt", _ => "?" }; foreach (var x in new object[] { new Rt { W = 2, H = 3 }, new Rt { W = 1, H = 9 }, new Rt { W = 4, H = 4 }, new Rt { W = 7, H = 1 }, "s" }) L(F(x)); var rt = new Rt { W = 1, H = 2 }; L((rt is (1, 2)) + "" + (rt is (1, 3))); Rt? nl = null; L((nl is (1, 2)) + "" + (nl is (_, _))); var sp = new Sp { A = 1, B = "b" }; L(sp switch { (1, "b") => "y", _ => "n" }); if (rt is var (a, b)) L(a + "" + b); L(((rt, 5) is ((1, _), 5)) + "");
        """)]
    [InlineData("c1", """
        var d = new System.Collections.Concurrent.ConcurrentDictionary<int, string>(); d[1] = "a"; d[2] = "b"; d.TryAdd(3, "c"); foreach (var (k, v) in d) L(k + v); foreach (var kv in d) if (kv.Key == 1) d.TryRemove(kv.Key, out _); L(string.Join(",", d.Keys) + string.Join(",", d.Values) + d.Keys.Count + d.Count(p => p.Key > 1) + d.ToArray().Length); L(d.OrderByDescending(p => p.Key).First().Value + d.Select(p => p.Value).Aggregate((a, b) => a + b) + d.Any() + d.Values.Contains("b")); d.TryRemove(KeyValuePair.Create(2, "zz")); L(d.Count + ""); L(d.ToDictionary(p => p.Key, p => p.Value).Count + "" + d.Sum(p => p.Key));
        """)]
    [InlineData("c2", """
        var f = System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }); L(f.Sum(p => p.Value) + "" + f.Keys.Length + f.Values.Length + f.OrderBy(p => p.Key).First().Key); foreach (var (k, v) in f.OrderBy(p => p.Key)) L(k + v); var s = System.Collections.Frozen.FrozenSet.ToFrozenSet(new[] { 3, 1, 2 }); L(string.Join(",", s.OrderBy(x => x)) + s.Items.Length + s.Max()); var t = 0; foreach (var x in s) t += x; L(t + "" + s.ToList().Count + s.Any(x => x == 3)); L(f.GetValueOrDefault("zz") + "" + f.GetValueOrDefault("a", 9));
        """)]
    [InlineData("r1", """
        var a = new[] { 1, 2, 3 }; Rf.At(a, 1) = 20; L(string.Join(",", a)); ref var x = ref Rf.At(a, 0); x += 5; L(a[0] + "" + Rf.At(a, 2)); Rf.At(a, 2)++; L(a[2] + ""); int y = Rf.At(a, 2); y = 0; L(a[2] + ""); void Inc(ref int n) => n++; Inc(ref Rf.At(a, 2)); L(a[2] + ""); try { Rf.At(a, 9) = 1; } catch (IndexOutOfRangeException) { L("oor"); } L(Rf.First(new List<string>(), new[] { "q" }));
        """)]
    [InlineData("r2", """
        var g = new Gd(); g[1, 1] = 5; g[1, 1]++; g.Cell(0) += 2; g.N = 7; ref var n = ref g.N; n++; ref int c = ref g[2, 2]; c = 1; L(g.Sum + " " + g[1, 1] + g.Cell(8) + g.N); ref int Loc(int[] z) => ref z[0]; var ar = new[] { 1 }; Loc(ar) = 4; L(ar[0] + "" + Loc(ar)); var ps = new[] { new Sp { A = 1 } }; ref Sp Pt() => ref ps[0]; Pt().A = 9; L(ps[0].A + ""); var cp = Pt(); cp.A = 1; L(ps[0].A + "");
        """)]
    [InlineData("d3", """
        (int X, int Y) t = (3, 4); (long a, double b) = t; L(a + " " + b / 8); var n = ((1, 2), 3); ((long c, decimal d), long e) = n; L(c + d + e + ""); (object s, long z) = ("q", 1); L(s + "" + z); (string? w, long y) = (null, 2); L((w ?? "null") + y); IEnumerable<(int, byte)> q = new[] { (1, (byte)2) }; foreach (var (g, h) in q) L(g + h + ""); (double k, float l) = (t.X, t.Y); L(k + l + ""); (long, long) both = (a, 1); (a, var r) = both; L(a + r + "");
        """)]
    [InlineData("e2", """
        var ec = EqualityComparer<(int, string)>.Default; L(ec.Equals((1, "a"), (1, "a")) + "" + (ec.GetHashCode((1, "a")) == ec.GetHashCode((1, "a")))); IEqualityComparer<string> sc = EqualityComparer<string>.Default; L((sc.GetHashCode("a") == sc.GetHashCode("a")) + ""); var h = new HashSet<string>(sc) { "a", "A" }; L(h.Count + ""); var g = new[] { "a", "b", "a" }.GroupBy(x => x, EqualityComparer<string>.Default); L(g.Count() + "");
        """)]
    public void Conversions17_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Conversions17Types, body);

    // Values held as object by what they can do (IFormattable, IComparable), and rarer methods
    private const string Interfaces17Types = """
        public enum Cl { Red, Blue } public class Dz : IDisposable { public int N; public void Dispose() { N++; } } public static class Fx { public static string Show(object? o) => o switch { null => "null", IFormattable f => "F" + f, IComparable c => "C" + c, _ => "other" }; public static string Gen<T>(T t) => t is IFormattable f ? "F" + f.ToString() : "no"; public static string Cell(object? o) => o is IFormattable f ? f.ToString("N2", null) : o?.ToString() ?? ""; }
        public class Mo : IFormattable, IComparable { public decimal V; public string ToString(string? f, IFormatProvider? p) => V.ToString(f ?? "F1", p) + "!"; public override string ToString() => ToString(null, null); public int CompareTo(object? o) => o is Mo m ? V.CompareTo(m.V) : throw new ArgumentException("no"); }
        public enum By8 : byte { A = 200 }
        """;

    [Theory]
    [InlineData("i1", """
        foreach (var q in new object?[] { 1, 2.5, 3m, "s", true, 'c', Cl.Blue, new DateOnly(2024, 1, 2), TimeSpan.FromSeconds(5), new Dz(), new[] { 1 }, null, (1, 2), 5L, (byte)3 }) L(Fx.Show(q));
        """)]
    [InlineData("i2", """
        object q = new Dz(); if (q is IDisposable d) { d.Dispose(); L(((Dz)q).N + ""); } foreach (var x in new object[] { 1, "s", 2.0, new Dz(), Cl.Red, true, Guid.Empty }) L((x is IComparable) + "" + (x is IConvertible) + (x is IFormattable) + (x is IDisposable) + (x is IEquatable<int>) + (x is System.Collections.IEnumerable));
        """)]
    [InlineData("i3", """
        L(Fx.Gen(1) + Fx.Gen("s") + Fx.Gen(2.5m) + Fx.Gen(Cl.Red) + Fx.Gen(true));
        """)]
    [InlineData("i4", """
        L(Fx.Cell(1234.5) + Fx.Cell(1234) + Fx.Cell(9.876m) + Fx.Cell("s") + Fx.Cell(null));
        """)]
    [InlineData("i5", """
        var f = "N2"; L(1234.5.ToString(f)); L(1234.5m.ToString(f, System.Globalization.CultureInfo.InvariantCulture)); L(12.ToString(f)); L(new DateTime(2024, 1, 2).ToString("yy" + f.Length)); f = "yyyy-MM"; L(new DateTime(2024, 1, 2).ToString(f));
        """)]
    [InlineData("i6", """
        object a = 1, b = 2; if (a is IComparable c) { L(c.CompareTo(b) + "" + c.CompareTo(1) + c.CompareTo(null)); try { c.CompareTo("s"); } catch (ArgumentException e) { L(e.Message); } } IComparable s = "b"; L((s.CompareTo("a") > 0) + "");
        """)]
    [InlineData("i7", """
        object q = new List<int> { 1, 2 }; if (q is System.Collections.IEnumerable e) foreach (var x in e) L(x + "");
        """)]
    [InlineData("m1", """
        var (s, c) = Math.SinCos(1.0); L(Math.Round(s + c, 6) + "");
        """)]
    [InlineData("m2", """
        L(string.Join(",", BitConverter.GetBytes(258)) + "|" + string.Join(",", BitConverter.GetBytes(1.5)) + "|" + string.Join(",", BitConverter.GetBytes(-2L)) + "|" + string.Join(",", BitConverter.GetBytes((short)5)) + "|" + string.Join(",", BitConverter.GetBytes(true)) + "|" + string.Join(",", BitConverter.GetBytes(1.5f)) + string.Join(",", BitConverter.GetBytes('a')) + string.Join(",", BitConverter.GetBytes(7u)) + string.Join(",", BitConverter.GetBytes(7ul)));
        """)]
    [InlineData("m3", """
        var b = BitConverter.GetBytes(123456789); L(BitConverter.ToInt32(b, 0) + "" + BitConverter.ToString(b) + BitConverter.ToInt32(b) + BitConverter.IsLittleEndian + BitConverter.ToDouble(BitConverter.GetBytes(2.5), 0) + BitConverter.ToInt64(new byte[] { 1, 0, 0, 0, 0, 0, 0, 1 }, 0) + BitConverter.ToUInt16(b, 1) + BitConverter.ToBoolean(b, 0) + BitConverter.ToSingle(b, 0));
        """)]
    [InlineData("m4", """
        var l = new List<int> { 1, 2, 3, 2, 1 }; L(l.IndexOf(2, 2) + "" + l.IndexOf(1, 1, 2) + l.LastIndexOf(2, 2) + l.FindIndex(1, x => x == 2) + l.FindLastIndex(2, x => x == 2) + l.FindIndex(2, 2, x => x > 5));
        """)]
    [InlineData("m5", """
        var a = new[] { 1, 2, 3, 2, 1 }; L(Array.FindIndex(a, 2, x => x == 2) + "" + Array.IndexOf(a, 2, 2) + Array.IndexOf(a, 2, 2, 1) + Array.LastIndexOf(a, 1, 3) + Array.FindLastIndex(a, 3, x => x == 1) + Array.FindIndex(a, 1, 2, x => x == 1));
        """)]
    [InlineData("m6", """
        var q = new PriorityQueue<string, int>(); q.Enqueue("a", 2); q.Enqueue("b", 1); L(q.UnorderedItems.Count + "" + string.Join(",", q.UnorderedItems.Select(x => x.Element).OrderBy(x => x)));
        """)]
    [InlineData("m7", """
        var pq = new PriorityQueue<string, int>(); pq.Enqueue("a", 2); pq.Enqueue("b", 1); L(pq.Remove("a", out var el, out var pr) + el + pr + pq.Count + pq.Remove("z", out _, out _));
        """)]
    [InlineData("m8", """
        var t = new TimeOnly(23, 0).Add(TimeSpan.FromHours(3), out var days); L(t + "" + days); L(new TimeOnly(1, 0).AddHours(-2, out var dd) + "" + dd + new TimeOnly(1, 0).AddMinutes(-90, out dd) + dd);
        """)]
    [InlineData("m9", """
        L(new DateTime(2024, 3, 1, 6, 0, 0).ToOADate() + "" + DateTime.FromOADate(45352.25).ToString("s") + new DateTime(1890, 1, 1, 6, 0, 0).ToOADate() + DateTime.FromOADate(-5.25).ToString("s"));
        """)]
    [InlineData("m10", """
        var d = new SortedDictionary<string, int> { ["a"] = 1 }; L(d.TryAdd("b", 2) + ""); var dd = new Dictionary<string, int> { ["a"] = 1 }; L(dd.Remove("a", out var v) + "" + v);
        """)]
    [InlineData("m12", """
        var t0 = Environment.TickCount64; L((Environment.TickCount64 - t0 < 1000) + "" + (Environment.TickCount64 > 0)); int x = 5; Interlocked.Or(ref x, 2); L(x + ""); Interlocked.And(ref x, 3); L(x + ""); long y = 1; Interlocked.Add(ref y, 5); L(y + "" + Interlocked.Read(ref y));
        """)]
    [InlineData("m13", """
        L("aXbX".Replace("x", "-", StringComparison.OrdinalIgnoreCase));
        """)]
    [InlineData("m14", """
        L(Convert.ToString(1.5, System.Globalization.CultureInfo.InvariantCulture) + Convert.ToString(5) + Convert.ToString(255, 16) + Convert.ToString(new DateTime(2024, 1, 2), System.Globalization.CultureInfo.InvariantCulture)); L(FormattableString.Invariant($"{1.5}"));
        """)]
    [InlineData("m15", """
        var w = new StringWriter(); w.WriteLine("x"); w.Write(1.5); w.Write(true); L(w.ToString().Replace("\r", ""));
        """)]
    [InlineData("m16", """
        L(Random.Shared.GetString("ab", 5).Length + "" + Random.Shared.GetHexString(6).Length); L(Math.BigMul(3, 4) + "" + Math.DivRem(7, 2, out var rem) + rem + Math.ScaleB(1.5, 3) + Math.ILogB(8) + Math.BitIncrement(1) + Math.CopySign(3, -1) + Math.MaxMagnitude(-3, 2));
        """)]
    [InlineData("m17", """
        var ll = new LinkedList<int>(new[] { 1, 2 }); L(ll.Count + ""); var st = new Stack<int>(new[] { 1, 2 }); L(st.TryPeek(out var tp) + "" + tp); var ss = new SortedSet<int> { 3, 1, 2 }; L(""+ss.Min + ss.Max + string.Join(",", ss.Reverse())); var sl = new SortedList<int, string> { [2] = "b", [1] = "a" }; L(sl.Keys[0] + sl.Values[1] + sl.IndexOfKey(2) + sl.GetKeyAtIndex(0) + sl.GetValueAtIndex(1));
        """)]
    [InlineData("m18", """
        var l = new List<int> { 1, 2, 3, 4, 5 }; l.CopyTo(1, new int[3], 0, 2); l.Reverse(1, 3); L(string.Join(",", l)); l.Sort(0, 3, null); L(string.Join(",", l)); L(l.ConvertAll(x => x * 2).Count + "" + l.TrueForAll(x => x > 0) + l.GetRange(1, 2)[0] + l.Slice(1, 2)[1]); l.EnsureCapacity(10); l.TrimExcess(); var a2 = new int[5]; Array.Fill(a2, 7, 1, 2); Array.Resize(ref a2, 6); L(string.Join(",", a2)); Array.Sort(a2, 1, 3); Array.Reverse(a2, 0, 3); L(string.Join(",", a2)); Array.Copy(l.ToArray(), 1, a2, 0, 2); L(a2[0] + "");
        """)]
    [InlineData("i8", """
        object x = new Mo { V = 2.5m }; if (x is IFormattable f) { L(f.ToString("N2", null)); L(f.ToString() + $"{f}"); } object[] all = { 1.5, 2, 3.25m, Cl.Blue, new DateTime(2024, 5, 6), TimeSpan.FromMinutes(5), 'x', 7L, By8.A }; foreach (var a in all) if (a is IFormattable g) L(g.ToString(null, System.Globalization.CultureInfo.InvariantCulture) + "|" + g.ToString("", null)); var fmt = "X"; foreach (var a in new object[] { Cl.Blue, By8.A, 255 }) L(((IFormattable)a).ToString(fmt, null)); fmt = "D"; L(((IFormattable)Cl.Blue).ToString(fmt, null)); try { L(((IFormattable)Cl.Blue).ToString("Q", null)); } catch (FormatException e) { L(e.Message); }
        """)]
    [InlineData("i9", """
        object a = new Mo { V = 1 }, b = new Mo { V = 2 }; if (a is IComparable c && b is IComparable d) L(c.CompareTo(d) + "" + d.CompareTo(c)); IComparable e1 = Cl.Red; L(e1.CompareTo(Cl.Blue) + ""); try { e1.CompareTo(1); } catch (ArgumentException e) { L(e.Message); } IComparable Mx(IComparable p, IComparable q) => p.CompareTo(q) >= 0 ? p : q; L(Mx(1, 2) + "" + Mx("a", "b") + Mx(new DateOnly(2024, 1, 1), new DateOnly(2023, 1, 1)));
        """)]
    [InlineData("i10", """
        object[] all = { 1, "s", new List<int> { 1 }, new Dictionary<string, int>(), new[] { "a" }, Cl.Red, new Mo(), (1, 2) }; foreach (var a in all) L((a is Enum) + "" + (a is ValueType) + (a is System.Collections.IList) + (a is System.Collections.IDictionary) + (a is System.Collections.ICollection) + (a is IFormattable) + (a is IComparable<int>) + (a is not IDisposable)); L(all.OfType<IFormattable>().Count() + "" + all.Count(x => x is IComparable));
        """)]
    [InlineData("i11", """
        int? n = 5; L((n is IFormattable) + ""); n = null; L((n is IFormattable) + ""); string s = "x"; L((s is IComparable) + "" + (s is IFormattable)); List<IFormattable> l = new() { 1, 2.5m, DateTime.UnixEpoch }; L(string.Join("|", l.Select(v => v.ToString("0000", System.Globalization.CultureInfo.InvariantCulture)).Take(2))); var y = 5 as IFormattable; L(y.ToString("N1", null)); object o9 = 3; var z = o9 as IFormattable; L(z?.ToString("N1", null) + "" + (o9 as IDisposable == null));
        """)]
    [InlineData("m19", """
        foreach (var act in new Action[] { () => new List<int> { 1 }.IndexOf(1, 5), () => new List<int> { 1 }.IndexOf(1, -1), () => new List<int> { 1 }.IndexOf(1, 0, 3), () => new List<int> { 1 }.LastIndexOf(1, 3), () => new List<int> { 1 }.LastIndexOf(1, 0, 3), () => new List<int> { 1 }.LastIndexOf(1, -1), () => new List<int> { 1 }.FindIndex(4, x => true), () => new List<int> { 1 }.FindIndex(0, 4, x => true), () => new List<int> { 1 }.FindLastIndex(4, x => true), () => new List<int> { 1 }.FindLastIndex(0, 4, x => true), () => Array.IndexOf(new[] { 1 }, 1, 5), () => Array.IndexOf(new[] { 1 }, 1, 0, 5), () => Array.LastIndexOf(new[] { 1 }, 1, 5), () => Array.LastIndexOf(new[] { 1 }, 1, 0, 5), () => Array.FindIndex(new[] { 1 }, 3, x => true), () => Array.FindIndex(new[] { 1 }, 0, 3, x => true), () => Array.FindLastIndex(new[] { 1 }, 3, x => true), () => BitConverter.ToInt32(new byte[3], 0), () => BitConverter.ToInt32(new byte[3], 3), () => BitConverter.ToInt32(new byte[3]), () => DateTime.FromOADate(1e9), () => { new List<int>().EnsureCapacity(-1); } }) try { act(); L("ok"); } catch (Exception e) { L(e.GetType().Name + e.Message); } L(new List<int>().LastIndexOf(1, -1) + "" + new List<int>().FindLastIndex(-1, x => true) + Array.LastIndexOf(new int[0], 1, -1, 0) + new List<int>().IndexOf(1, 0));
        """)]
    [InlineData("m21", """
        var pq = new PriorityQueue<int, int>(); foreach (var i in new[] { 5, 3, 8, 1, 9, 2, 7 }) pq.Enqueue(i * 10, i); L(string.Join(",", pq.UnorderedItems.Select(x => x.Element + ":" + x.Priority))); pq.Remove(30, out var e1, out var p1); L(string.Join(",", pq.UnorderedItems.Select(x => x.Element))); while (pq.TryDequeue(out var a, out _)) L(a + "");
        """)]
    [InlineData("m22", """
        foreach (var act in new Action[] { () => BitConverter.ToInt16(new byte[3], 2), () => BitConverter.ToInt64(new byte[9], 2), () => BitConverter.ToDouble(new byte[9], 2), () => BitConverter.ToSingle(new byte[9], 7), () => BitConverter.ToChar(new byte[3], 2), () => BitConverter.ToBoolean(new byte[3], 3), () => BitConverter.ToInt32((byte[])null!, 0), () => BitConverter.ToUInt32(new byte[5], -1) }) try { act(); L("ok"); } catch (Exception e) { L(e.GetType().Name + e.Message); } var v = 5 as IComparable; L(v.CompareTo(6) + ""); L(double.IsNaN(BitConverter.ToDouble(BitConverter.GetBytes(double.NaN))) + "" + BitConverter.ToUInt64(BitConverter.GetBytes(ulong.MaxValue)) + BitConverter.ToInt16(BitConverter.GetBytes((short)-5)));
        """)]
    public void Interfaces17_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Interfaces17Types, body);

    // What is held as object, gone through as an IEnumerable
    private const string PlainItems17Types = """
        public enum Cl { Red, Blue }
        """;

    [Theory]
    [InlineData("a1", """
        System.Collections.IEnumerable e = new List<int> { 1, 2 }; foreach (var x in e) L(x + "");
        """)]
    [InlineData("a2", """
        System.Collections.IEnumerable e = new List<string> { "a" }; foreach (string x in e) L(x + ""); L(e.Cast<string>().First());
        """)]
    [InlineData("a3", """
        object q = new[] { 1, 2 }; if (q is System.Collections.IEnumerable e) L(e.Cast<object>().Count() + "");
        """)]
    [InlineData("a4", """
        object q = new[] { 1, 2 }; if (q is System.Collections.IEnumerable e) foreach (int x in e) L(x + 1 + "");
        """)]
    [InlineData("a5", """
        foreach (var q in new object[] { new[] { 1, 2 }, new List<string> { "a" }, "hi", new Dictionary<string, int> { ["k"] = 1 }, new HashSet<Cl> { Cl.Blue }, 5, new List<(int, string)> { (1, "z") }, new[] { 1.5m }, new List<int?> { 1, null }, new List<object> { 1, "b" }, new[] { new[] { 1 } } }) { if (q is System.Collections.IEnumerable e) { var n = 0; foreach (var x in e) { n++; L(x is null ? "null" : x is int i ? "int" + i : x is System.Collections.IEnumerable and not string ? "seq" : x.ToString()); } L(n + ""); } else L("no"); var c = q as System.Collections.IEnumerable; L((c == null) + ""); }
        """)]
    [InlineData("a6", """
        object q = new[] { 1, 2 }; foreach (var x in (System.Collections.IEnumerable)q) L(x + ""); try { foreach (var x in (System.Collections.IEnumerable)(object)5) L("a"); } catch (InvalidCastException) { L("bad"); } string Show(object? v) => v switch { null => "-", string s => s, System.Collections.IEnumerable many => "[" + string.Join(",", many.Cast<object?>().Select(Show)) + "]", IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture), _ => v.ToString()! }; L(Show(new object[] { 1, "a", new[] { 1.5, 2 }, new List<bool> { true }, null! }));
        """)]
    public void PlainItems17_run_as_in_dotnet(string name, string body) => SameElsewhere(name, PlainItems17Types, body);

    // Virtual Deconstructs, refs to structs and through interfaces, comparers that are held
    private const string Refs17Types = """
        public class Pt { public int X; public long Y { get; set; } public string? S; public virtual void Deconstruct(out int x, out long y) { x = X; y = Y; } }
        public class P3 : Pt { public int Z; public override void Deconstruct(out int x, out long y) { x = X * 10; y = Y; } public void Deconstruct(out int x, out long y, out int z) { x = X; y = Y; z = Z; } }
        public readonly struct Mny { public decimal V { get; init; } public static implicit operator Mny(decimal d) => new() { V = d }; }
        public record Rc(int A) { public List<int> L { get; } = new(); public int B { get; init; } public string? N { get; init; } }
        public struct Sv { public int A; public int B; public Sv() { } public readonly int Sum => A + B; public void Up() => A++; }
        public interface IGrid { ref int Cell(int i); }
        public class Gr : IGrid { protected int[] _c = { 1, 2, 3 }; public virtual ref int Cell(int i) => ref _c[i]; public ref readonly int Peek(int i) => ref _c[i]; public Sv S; public ref Sv Sr => ref S; public string? T; public ref string? Tr() => ref T; public override string ToString() => string.Join(",", _c); int _k; public ref int Next() { _k++; return ref _c[_k % 3]; } }
        public class G2 : Gr { public override ref int Cell(int i) => ref _c[2 - i]; }
        public static class Xt { public static void Deconstruct(this DateTime d, out int y, out int m) { y = d.Year; m = d.Month; } public static ref T Max<T>(ref T a, ref T b) where T : IComparable<T> { if (a.CompareTo(b) >= 0) return ref a; return ref b; } static int s_n; public static ref int Count => ref s_n; public static int Log(List<string> l, string s, int v) { l.Add(s); return v; } }
        """;

    [Theory]
    [InlineData("a1", """
        var p = new P3 { X = 1, Y = 2, Z = 3 }; L((p is (10, 2)) + "" + (p is (1, 2, 3)) + ((Pt)p is (10, _))); (double a, decimal b) = p; L(a + "" + b); (long c, long d, _) = p; L(c + d + ""); object q = p; L(q switch { P3 (var x, var y, 3) => x + y, _ => -1 } + "");
        """)]
    [InlineData("a3", """
        var l = new List<string>(); long[] a = new long[3]; int i = 0; (a[i++], a[i++]) = (Xt.Log(l, "x", 7), Xt.Log(l, "y", 8)); L(string.Join(",", a) + i + string.Join(",", l)); var t = ((long, double))(1, 2); L(t.Item2 / 4 + ""); long u; double w; var r = (u, w) = (3, 4); L(r.Item1 + r.Item2 / 8 + ""); int[] fs = { 1, 2, 3 }; long s1 = 0, s2 = 1; foreach (var f in fs) (s1, s2) = (s2, s1 + f); L(s1 + "," + s2); (byte bb, short ss) = (5, 6); L(bb + ss + "");
        """)]
    [InlineData("a4", """
        try { (Mny m, int k) = (1.5m, 2); L(m.V + "" + k); } catch (Exception) { }
        """)]
    [InlineData("a5", """
        var n = 0; var r = new Rc(++n) { L = { ++n, ++n }, B = ++n, N = "x" + n }; L(r.A + "" + r.B + r.N + string.Join(",", r.L) + n); var r2 = new Rc(1) { B = 2, L = { 5 }, N = null }; L(r2.B + "" + r2.L.Count);
        """)]
    [InlineData("a6", """
        var g = new Gr(); IGrid ig = g; ig.Cell(0) = 9; ig.Cell(1) += 5; L(g + ""); ig = new G2(); ig.Cell(0)++; L(ig + ""); Gr gg = new G2(); gg.Cell(2) *= 4; L(gg + ""); L(g.Peek(1) + ""); ref readonly int pk = ref g.Peek(2); g.Cell(2) = 77; L(pk + "");
        """)]
    [InlineData("a7", """
        var g = new Gr(); g.Sr.A = 5; g.Sr.Up(); L(g.S.A + "" + g.Sr.Sum); var cp = g.Sr; cp.A = 1; L(g.S.A + ""); g.Sr = new Sv { A = 8, B = 1 }; L(g.S.Sum + ""); ref var sr = ref g.Sr; sr.B = 10; L(g.S.B + ""); g.Tr() ??= "a"; g.Tr() += "b"; L(g.T + "" + g.Tr()!.Length); g.Next() += 10; L(g + "");
        """)]
    [InlineData("a8", """
        int x = 3, y = 5; Xt.Max(ref x, ref y) = 0; L(x + "" + y); ref int mx = ref Xt.Max(ref x, ref y); mx = 9; L(x + "" + y); string s = "a", t = "b"; Xt.Max(ref s, ref t) = "z"; L(s + t); Xt.Count++; Xt.Count += 2; L(Xt.Count + ""); ref int e = ref (x > 100 ? ref x : ref y); e = 42; L(x + "," + y); (x > 100 ? ref x : ref y) = 43; L(y + ""); var v = x > 100 ? ref x : ref y; L(v + "");
        """)]
    [InlineData("a9", """
        var arr = new[] { 1, 2, 3 }; ref int Find(int v) { for (var i = 0; i < arr.Length; i++) if (arr[i] == v) return ref arr[i]; throw new InvalidOperationException("none"); } Find(2) = 20; L(string.Join(",", arr)); try { Find(99) = 1; } catch (InvalidOperationException ex) { L(ex.Message); } int.TryParse("55", out Find(1)); L(arr[0] + ""); (Find(3), Find(20)) = (30, 200); L(string.Join(",", arr)); var sp = arr.AsSpan(); ref int s0 = ref sp[1]; s0 = 7; L(arr[1] + ""); foreach (ref var q in arr.AsSpan()) q *= 2; L(string.Join(",", arr)); L(Find(14).ToString("N1") + $"{Find(14)}");
        """)]
    [InlineData("b1", """
        IEqualityComparer<string>? c = null; var cmp = c ?? EqualityComparer<string>.Default; var d = new Dictionary<string, int>(cmp); d["a"] = 1; L(d.ContainsKey("A") + ""); var dc = new Dictionary<Rc, int>(EqualityComparer<Rc>.Default) { }; L(dc.Count + ""); Func<int, int, bool> eq = EqualityComparer<int>.Default.Equals; L(eq(1, 1) + "" + eq(1, 2)); L(new[] { 1, 2 }.SequenceEqual(new[] { 1, 2 }, EqualityComparer<int>.Default) + "" + new[] { 1.0, double.NaN }.Contains(double.NaN, EqualityComparer<double>.Default));
        """)]
    [InlineData("b2", """
        var c = EqualityComparer<string?>.Default; L(c.GetHashCode(null!) + "" + c.Equals(null, null) + c.Equals("a", null)); var n = EqualityComparer<int?>.Default; L(n.Equals(null, null) + "" + n.Equals(null, 0) + n.Equals(3, 3));  var p = EqualityComparer<Pt>.Default; var x = new Pt(); L(p.Equals(x, x) + "" + p.Equals(x, new Pt())); var dd = EqualityComparer<double>.Default; L(dd.Equals(double.NaN, double.NaN) + "" + dd.Equals(0.0, -0.0));
        """)]
    [InlineData("b3", """
        var d = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase); d["A"] = 1; d["b"] = 2; foreach (var (k, v) in d) d[k] = v + 1; L(d["a"] + d["B"] + ""); foreach (var kv in d) { d.TryRemove("b", out _); } IReadOnlyDictionary<string, int>? z = null; L(d.GetOrAdd("q", (k, arg) => k.Length + arg, 5) + ""); L(d.Where(p => p.Value > 1).Select(p => p.Key).Count() + "" + d.Keys.OrderBy(x => x).First() + d.IsEmpty + d.Max(p => p.Value) + d.ToList().Count);
        """)]
    [InlineData("b4", """
        Pt[] ps = { new Pt { X = 1, Y = 2 }, new P3 { X = 1, Y = 2 } }; foreach (var (x, y) in ps) L(x + "" + y); L(ps.Count(z => z is (> 5, _)) + ""); Pt? nl = null; try { var (a, b) = nl!; L(a + ""); } catch (NullReferenceException) { L("nre"); }
        """)]
    [InlineData("b5", """
        var g = new Gr(); g.Cell(0) = g.Cell(1) = 50; L(g + ""); int k = g.Cell(0)++ + ++g.Cell(0); L(k + "" + g); g.Cell(1) <<= 1; checked { try { g.Cell(2) = int.MaxValue; g.Cell(2)++; } catch (OverflowException) { L("ov"); } } L(g + ""); var h = g.Cell(0) switch { > 10 => "big", _ => "small" }; L(h); L(string.Join(",", Enumerable.Range(0, 3).Select(i => g.Cell(i) > 5))); Gr? nn = null; try { nn!.Cell(0) = 1; } catch (NullReferenceException) { L("nre"); } try { g.Cell(7) = 1; } catch (IndexOutOfRangeException) { L("oor"); } void Sw(ref int a, ref int b) { (a, b) = (b, a); } Sw(ref g.Cell(0), ref g.Cell(1)); L(g + "");
        """)]
    [InlineData("b6", """
        var ar = new Sv[2]; ref Sv At(int i) => ref ar[i]; ref int Fa() => ref ar[0].B; ref var r = ref ar[0]; r.A = 5; ref var q = ref r.B; q = 9; L(ar[0].A + "" + ar[0].B); At(0).A++; At(0).Up(); L(ar[0].A + ""); Fa() += 1; L(ar[0].B + ""); At(0) = new Sv { B = 3 }; Fa() += 1; L(ar[0].B + "" + r.B); q = 77; L(ar[0].B + "" + r.B); var s = r; At(1) = s; s.B = 0; L(ar[1].B + ""); At(1).B = 4; L(ar[1].B + ""); void Set(ref Sv v) { v.A = 66; v = new Sv { A = v.A + 1 }; } Set(ref At(1)); L(ar[1].A + "" + ar[1].B); L(At(1).Sum + "" + At(1).Equals(At(1)));
        """)]
    public void Refs17_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Refs17Types, body);

    // The same as an app uses them: table cells, a board by ref, a cache with a comparer, forms
    private const string InApps17Types = """
        public record Money(decimal Amount, string Cur) : IFormattable, IComparable<Money>, IComparable { public string ToString(string? f, IFormatProvider? p) => Amount.ToString(f ?? "N2", p) + " " + Cur; public override string ToString() => ToString(null, null); public int CompareTo(Money? o) => o is null ? 1 : Amount.CompareTo(o.Amount); public int CompareTo(object? o) => CompareTo(o as Money); }
        public class Row { public string Name { get; set; } = ""; public decimal Price { get; set; } public int Qty { get; set; } public DateOnly Day { get; set; } public Money? M { get; set; } public object?[] Cells => new object?[] { Name, Price, Qty, Day, M }; }
        public class Board { readonly char[,] _c = new char[3, 3]; public ref char this[int r, int c] { get { if (r is < 0 or > 2 || c is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(r)); return ref _c[r, c]; } } public string Text() { var s = ""; for (var i = 0; i < 3; i++) for (var j = 0; j < 3; j++) s += this[i, j] == '\0' ? '.' : this[i, j]; return s; } }
        public class Cache<K, V> where K : notnull { readonly IEqualityComparer<K> _by; readonly List<(K, V)> _l = new(); public Cache(IEqualityComparer<K>? by = null) => _by = by ?? EqualityComparer<K>.Default; public void Put(K k, V v) { for (var i = 0; i < _l.Count; i++) if (_by.Equals(_l[i].Item1, k)) { _l[i] = (k, v); return; } _l.Add((k, v)); } public V? Get(K k) { foreach (var (a, b) in _l) if (_by.Equals(a, k) && _by.GetHashCode(a) == _by.GetHashCode(k)) return b; return default; } }
        public class Form { public Dictionary<string, string> Errors { get; } = new(); public List<Row> Rows { get; } = new(); public Row Head { get; set; } = new(); public int Id { get; init; } public Action? Done { get; set; } }
        public class Range2 { public int A, B; public Range2(int a, int b) { A = a; B = b; } public void Deconstruct(out int from, out int to) => (from, to) = (A, B); }
        public class Buf<T> { T[] _a = new T[2]; int _n; public ref T Add() { if (_n == _a.Length) Array.Resize(ref _a, _n * 2); return ref _a[_n++]; } public int Count => _n; public T At(int i) => _a[i]; public ref T Ref(int i) => ref _a[i]; }
        """;

    [Theory]
    [InlineData("a1", """
        var rows = new List<Row> { new() { Name = "b", Price = 1234.5m, Qty = 3, Day = new(2024, 5, 6), M = new(5m, "EUR") }, new() { Name = "a", Price = 2m, Qty = 10, Day = new(2023, 1, 2), M = new(4m, "USD") } }; string Cell(object? v, string? f = null) => v switch { null => "", IFormattable x => x.ToString(f, System.Globalization.CultureInfo.CurrentCulture), _ => v.ToString() ?? "" }; foreach (var r in rows) L(string.Join("|", r.Cells.Select(c => Cell(c)))); for (var col = 0; col < 5; col++) { var c = col; rows.Sort((x, y) => x.Cells[c] is IComparable p && y.Cells[c] is { } q ? p.CompareTo(q) : 0); L(rows[0].Name); }
        """)]
    [InlineData("a2", """
        var b = new Board(); b[1, 1] = 'X'; b[0, 0] = 'O'; ref var z = ref b[2, 2]; z = 'X'; L(b.Text()); try { b[3, 0] = 'q'; } catch (ArgumentOutOfRangeException e) { L(e.ParamName!); } L((b[1, 1] == 'X') + "" + char.IsLetter(b[0, 0]));
        """)]
    [InlineData("a3", """
        var c = new Cache<string, int>(); c.Put("a", 1); c.Put("A", 2); c.Put("a", 3); L(c.Get("a") + "" + c.Get("A") + c.Get("z")); var d = new Cache<(int, string), string>(); d.Put((1, "x"), "one"); L(d.Get((1, "x")) + (d.Get((2, "x")) == null)); var e = new Cache<string, int>(StringComparer.OrdinalIgnoreCase); e.Put("a", 1); L(e.Get("A") + ""); var f = new Cache<Money, int>(); f.Put(new(1.0m, "E"), 5); L(f.Get(new(1.00m, "E")) + "");
        """)]
    [InlineData("a4", """
        var done = 0; var f = new Form { Errors = { ["a"] = "x", ["b"] = "y" }, Rows = { new() { Name = "r" }, new Row { Name = "s", M = new(1, "X") } }, Head = { Name = "h", Qty = 4 }, Id = 7, Done = () => done++ }; f.Done(); L(f.Errors.Count + f.Rows[1].M!.Cur + f.Head.Name + f.Id + done); var g = new Form { Head = { Qty = 1 }, Rows = { new Row { Qty = 2 } }, Id = f.Id + 1, Done = f.Done }; g.Done!(); L(g.Id + "" + done + g.Rows[0].Qty);
        """)]
    [InlineData("a5", """
        foreach (var r in new[] { new Range2(1, 5), new Range2(3, 3), new Range2(9, 2) }) L(r switch { (var a, var b) when a == b => "one", var (a, b) when a > b => "bad" + (a - b), (> 0, _) and { B: 5 } => "five", _ => "?" }); (double x, double y) = new Range2(1, 2); L(x / y + ""); foreach ((long a, _) in new List<Range2> { new(1, 2) }) L(a + ""); if (new Range2(4, 5) is not (4, var to)) return ""; L(to + "");
        """)]
    [InlineData("a6", """
        var b = new Buf<Row>(); b.Add() = new Row { Name = "1" }; b.Add() = new Row { Name = "2" }; b.Add() = new Row { Name = "3" }; L(b.Count + b.At(2).Name); b.Ref(1).Name += "!"; L(b.At(1).Name); var n = new Buf<int>(); for (var i = 0; i < 5; i++) n.Add() = i * i; n.Ref(4)--; n.Ref(3) %= 5; L(n.At(4) + "" + n.At(3)); var s = new Buf<(int A, string B)>(); s.Add() = (1, "a"); s.Ref(0).A = 9; s.Ref(0).B += "z"; L(s.At(0) + "");
        """)]
    [InlineData("a7", """
        var d = new System.Collections.Concurrent.ConcurrentDictionary<string, List<int>>(); foreach (var w in "one two three two".Split(' ')) d.GetOrAdd(w, _ => new()).Add(w.Length); foreach (var kv in d.OrderBy(p => p.Key)) L(kv.Key + kv.Value.Count); var counts = new System.Collections.Concurrent.ConcurrentDictionary<char, int>(); foreach (var ch in "hello") counts.AddOrUpdate(ch, 1, (_, o) => o + 1); L(string.Join(",", counts.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Select(p => $"{p.Key}{p.Value}"))); L(counts.Values.Sum() + "" + counts.Keys.Contains('h')); var snap = counts.ToArray(); counts.Clear(); L(snap.Length + "" + counts.IsEmpty);
        """)]
    [InlineData("a8", """
        object[] xs = { 3, 1.5, "a", 2m, null!, new Money(5, "E"), DateTime.UnixEpoch }; L(string.Join(";", xs.OfType<IFormattable>().Select(x => x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Take(3))); L(xs.Count(x => x is IComparable) + ""); var byType = xs.Where(x => x is IConvertible).Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture)); L(string.Join(";", byType.Take(4))); IComparable? best = null; foreach (var x in new object[] { 3, 7, 5 }) if (x is IComparable c && (best is null || c.CompareTo(best) > 0)) best = c; L(best + "");
        """)]
    public void InApps17_run_as_in_dotnet(string name, string body) => SameElsewhere(name, InApps17Types, body);

    // And mixed with each other
    private const string Mixed17Types = """
        public class Nd { public int V; public Nd? Next; public string? T { get; set; } public List<int> Xs { get; set; } = new(); public Nd2 In { get; set; } = new(); public int W { get; set; } }
        public class Nd2 { public int A { get; set; } public Dictionary<string, int> D { get; } = new(); public Nd3 Deep { get; } = new(); }
        public class Nd3 { public string S { get; set; } = "d"; public int Z { get; set; } }
        public class Bs { public virtual int P { get; set; } public object? Tag { get; set; } }
        public class Dv : Bs { int _p; public static readonly List<string> Log = new(); public override int P { get => _p; set { Log.Add("P" + value); _p = value; } } public Nd2 In { get; } = new(); }
        public class Tmp : IDisposable { public static int N; public void Dispose() => N++; }
        public struct Vc { public float X, Y; public ref float this[int i] => throw new NotSupportedException(); public void Deconstruct(out float x, out float y) { x = X; y = Y; } }
        public static class Sx { static readonly int[] s_a = { 1, 2, 3 }; public static ref int R(int i) => ref s_a[i]; public static async Task<int> Later(int x) { await Task.Yield(); return x; } public static bool Is<T>(object? v) => v is T; }
        """;

    [Theory]
    [InlineData("a1", """
        var n = 1; var x = new Nd { V = n++, In = { A = n++, D = { ["k"] = n++ }, Deep = { S = "s" + n, Z = n++ } }, W = n++, Xs = { n, n + 1 }, T = "t" + n, Next = new Nd { V = n, In = { A = 5 }, W = ++n } }; L($"{x.V} {x.In.A} {x.In.D["k"]} {x.In.Deep.S} {x.In.Deep.Z} {x.W} {string.Join(",", x.Xs)} {x.T} {x.Next.V} {x.Next.W} {x.Next.In.A} {n}");
        """)]
    [InlineData("a2", """
        Dv.Log.Clear(); var k = 0; var d = new Dv { P = ++k, In = { A = ++k }, Tag = ++k }; L(d.P + "" + d.In.A + d.Tag + string.Join(",", Dv.Log)); int[] xs = { 1, 2 }; var l = xs.Select(i => new Nd { In = { A = i }, W = i * k, T = i.ToString() }).ToList(); L(l[1].W + l[1].T + l[1].In.A);
        """)]
    [InlineData("a3", """
        (long a, var b, (decimal c, string? d)) = (1, 2, (3, null)); L(a + b + c + (d ?? "n") + ""); long q = 0; int w = 0; (q, w) = (w = 5, 6); L(q + "" + w); (object x, object y) = (1, "s"); L(x + "" + y + (x is int)); (double z, _) = (1 / 2, 0); L(z + ""); (float f, double g) = (0.1f, 0.1f); L(g + "" + f); (int? h, long? i) = (null, 5); L((h == null) + "" + i); (IEnumerable<int> e, int r) = (new[] { 1, 2 }, 1); L(e.Count() + ""); (char ch, int ci) = ('a', 'b'); L(ch + "" + ci); (long t1, long t2) = true ? (1, 2) : (3, 4); L(t1 + t2 + "");
        """)]
    [InlineData("a4", """
        var v = new Vc { X = 1.5f, Y = 2 }; (double a, double b) = v; L(a + b + ""); L((v is (1.5f, > 1)) + ""); Vc? nv = v; L((nv is (_, 2)) + "" + (nv is var (p, q0) ? "y" : "n")); nv = null; L((nv is (_, _)) + "");
        """)]
    [InlineData("a5", """
        Tmp.N = 0; void End(object? o1) { if (o1 is IDisposable d) d.Dispose(); (o1 as IDisposable)?.Dispose(); } End(new Tmp()); End(5); End(null); End("s"); L(Tmp.N + ""); foreach (var z in new object?[] { new Tmp(), 1, null }) switch (z) { case IDisposable: L("disp"); break; case IFormattable f when f.ToString() == "1": L("one"); break; case null: L("null"); break; }
        """)]
    [InlineData("a6", """
        L(Sx.Is<IFormattable>(1) + "" + Sx.Is<IComparable>("s") + Sx.Is<int>(1) + Sx.Is<string>(1) + Sx.Is<IEquatable<string>>("s") + Sx.Is<System.Collections.IEnumerable>("s") + Sx.Is<IFormattable>(null));
        """)]
    [InlineData("a7", """
        Sx.R(0) = 10; Sx.R(1) += Sx.R(0); int m = 5; ref int rr = ref m; rr = ref Sx.R(2); rr = 99; L(Sx.R(0) + "" + Sx.R(1) + Sx.R(2) + m);  Sx.R(0) = Sx.R(0) > 2 ? Sx.R(1) : 0; L(Sx.R(0) + ""); L(Math.Max(Sx.R(0), 1) + "" + new[] { Sx.R(1) }[0] + (Sx.R(0), 2)); Func<int> fn = () => Sx.R(1); Sx.R(1) = -1; L(fn() + "");
        """)]
    [InlineData("a8", """
        object b1 = 5L; if (b1 is IFormattable and not int) L("a"); if (b1 is IFormattable { } g) L(g + "!"); if (b1 is not IFormattable) L("no"); L(b1 is IComparable or string ? "yes" : "no"); object de = 2.50m; L(((IFormattable)de).ToString(null, System.Globalization.CultureInfo.InvariantCulture) + ((IFormattable)de).ToString("0.0", null)); try { var bad = (IFormattable)(object)"x"; L("?"); } catch (InvalidCastException) { L("cast"); } IFormattable? nf = null; L((nf?.ToString("N1", null) ?? "null")); try { nf!.ToString("N1", null); } catch (NullReferenceException) { L("nre"); }
        """)]
    public void Mixed17_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Mixed17Types, body);

    // One of .NET's interfaces asked of a value seen as its base class or as another interface; refs from an enumerator, a base and an indexer.
    private const string Held18Types = """
        public interface ISvc { string N { get; } } public class SvA : ISvc, IDisposable { public static int D; public string N => "a"; public void Dispose() => D++; } public class SvB : ISvc { public string N => "b"; }
        public abstract class Shp { public int S; } public class Sq : Shp, IFormattable, IComparable { public string ToString(string? f, IFormatProvider? p) => "sq" + f; public int CompareTo(object? o) => S.CompareTo((o as Shp)?.S ?? 0); } public class Ci : Shp { }
        public class Bad : Exception, IDisposable { public void Dispose() { } } public struct Sd : IDisposable { public int V; public static int D; public void Dispose() { D += V; } }
        public class En { readonly int[] _d = { 1, 2 }; public E2 GetEnumerator() => new E2(_d); } public class E2 { int[] _d; int _i = -1; public E2(int[] d) => _d = d; public bool MoveNext() => ++_i < _d.Length; public ref int Current => ref _d[_i]; }
        public class Fb { int _b = 1; public virtual ref int R => ref _b; public int G => _b; public virtual ref int this[int i] => ref _b; } public class Fd : Fb { int _k = 2; public override ref int R => ref _k; public int B => base.R; public void Set() { base.R = 9; base.R++; } public int K => _k; }
        public class Bn : IEnumerable<int> { public IEnumerator<int> GetEnumerator() { yield return 1; yield return 2; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        public struct Pr { public int X; public void Move(int d) => X += d; } public class Zp { public int Zip { get; set; } } public class Od { public Zp A { get; } = new(); public int Code { get; set; } }
        public static class Gm { public static T Max<T>(T a, T b) where T : IComparable => a.CompareTo(b) > 0 ? a : b; public static List<T> Sorted<T>(IEnumerable<T> s) where T : IComparable { var l = s.ToList(); l.Sort((a, b) => a.CompareTo(b)); return l; } public static string Fm<T>(T t) where T : IFormattable => t.ToString("N1", System.Globalization.CultureInfo.InvariantCulture); public static ISvc Make(int i) => i == 0 ? new SvA() : new SvB(); public static object Mk() => Make(0); public static void Kill(object? x) { if (x is IDisposable d) d.Dispose(); } }
        public class Mny : IComparable { public int V; public int CompareTo(object? o) => o is Mny m ? V - m.V : 1; public override string ToString() => "m" + V; } public enum Lv { Lo, Hi }
        """;

    [Theory]
    [InlineData("a1", """
        ISvc s = new SvA(); (s as IDisposable)?.Dispose(); ISvc t = new SvB(); (t as IDisposable)?.Dispose(); foreach (var x in new List<ISvc> { new SvA(), new SvB() }) if (x is IDisposable d) d.Dispose(); L(SvA.D + ""); L(new List<ISvc> { new SvA(), new SvB(), Gm.Make(0) }.OfType<IDisposable>().Count() + "" + (Gm.Mk() is IDisposable));
        """)]
    [InlineData("a2", """
        Shp s = new Sq { S = 2 }; Shp c = new Ci(); L((s is IFormattable) + "" + (c is IFormattable) + (s is IDisposable)); L(s switch { IComparable x => "cmp" + x.CompareTo(new Sq { S = 1 }), _ => "no" }); if (s is IFormattable f) L(f.ToString("q", null)); IFormattable g = (IFormattable)s; L(g.ToString("z", null));
        """)]
    [InlineData("a3", """
        try { throw new Bad(); } catch (Exception e) { L((e is IDisposable) + ""); } try { throw new InvalidOperationException(); } catch (Exception e) { L((e is IDisposable) + ""); } object v = new Version(1, 2); L((v is IComparable) + "" + (v is IFormattable) + (v is IDisposable)); object u = new Uri("https://a.b/"); L((u is IFormattable) + "" + (u is IComparable)); object tp = Tuple.Create(1); L((tp is IComparable) + "");
        """)]
    [InlineData("a4", """
        Stream s = new MemoryStream(); object x = s; (x as IDisposable)?.Dispose(); L(s.CanRead + ""); TextWriter w = new StringWriter(); object y = w; L((y is IDisposable) + ""); var c = new CancellationTokenSource(); Gm.Kill(c); try { c.Cancel(); L("no"); } catch (ObjectDisposedException) { L("gone"); } object n = new object(); L((n is IDisposable) + "" + (n is IComparable) + (n is IFormattable)); object sb = new StringBuilder(); L((sb is IDisposable) + "" + (sb is IComparable)); object fn = (Action)(() => { }); L((fn is IComparable) + "" + (fn is IDisposable));
        """)]
    [InlineData("a5", """
        var s = 0; foreach (var v in new En()) s += v; L(s + ""); var e = new En(); foreach (var v in e) L(v + ""); Fb? g = new Fb(); int? n = g?[2]; L((n == 1) + "" + (n + 1) + g?[0]); g = null; L((g?[1] == null) + ""); var d = new Fd(); L(d.B + "" + d.R); d.Set(); L(d.G + "" + d.K + d.B);
        """)]
    [InlineData("a6", """
        object x = new Sd { V = 2 }; if (x is IDisposable d) d.Dispose(); (x as IDisposable)?.Dispose(); ((IDisposable)x).Dispose(); L(Sd.D + ""); foreach (var q in (System.Collections.IEnumerable)(object)new Bn()) L(q + ""); object im = System.Collections.Immutable.ImmutableArray.Create(1, 2); foreach (var q in (System.Collections.IEnumerable)im) L(q + "");
        """)]
    [InlineData("a7", """
        L(Gm.Max(3, 9) + "" + Gm.Max("a", "b") + Gm.Max(1.5, 0.5) + Gm.Max(2m, 3m) + Gm.Max(5L, 4L) + Gm.Max(true, false) + Gm.Max(Lv.Lo, Lv.Hi) + Gm.Max(new Mny { V = 1 }, new Mny { V = 4 })); L(string.Join(",", Gm.Sorted(new[] { 3, 1, 2 })) + string.Join(",", Gm.Sorted(new[] { new Mny { V = 3 }, new Mny { V = 1 } }))); L(Gm.Max(new DateOnly(2024, 1, 1), new DateOnly(2025, 1, 1)).ToString("yyyy") + Gm.Fm(2.25) + Gm.Fm(3));
        """)]
    [InlineData("a8", """
        var ps = new Pr[2]; ref readonly Pr r = ref ps[0]; r.Move(3); L(ps[0].X + ""); ref Pr w = ref ps[1]; w.Move(3); L(ps[1].X + ""); var od = new Od { A = { Zip = int.TryParse("6", out var z) ? z : 0 }, Code = z }; L(od.Code + "" + od.A.Zip); var l = new List<int>(); Action grow = () => l.EnsureCapacity(10); grow(); try { new Dictionary<int, int>().EnsureCapacity(-1); } catch (ArgumentOutOfRangeException e) { L(e.Message); }
        """)]
    [InlineData("a9", """
        L(BitConverter.DoubleToInt64Bits(1.5) + "" + BitConverter.Int64BitsToDouble(4609434218613702656) + BitConverter.SingleToInt32Bits(1.5f) + BitConverter.Int32BitsToSingle(1069547520) + string.Join(",", BitConverter.GetBytes(double.NaN)) + BitConverter.SingleToInt32Bits(float.NaN));
        """)]
    public void Held18_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Held18Types, body);

    // What's inherited, asked through IFormattable and IComparable.
    private const string Through18Types = """
        public abstract class Ab : IFormattable, IComparable { public abstract string ToString(string? f, IFormatProvider? p); public virtual int CompareTo(object? o) => 1; } public class Ac : Ab { public override string ToString(string? f, IFormatProvider? p) => "Ac" + f; public override int CompareTo(object? o) => 7; } public class Ad : Ac { }
        public enum Col { A, B } public struct Mu : IFormattable { public string ToString(string? f, IFormatProvider? p) => "mu" + f; } public static class U { public static string Ty<T>(T v) => v switch { int i => "i" + i, IFormattable f and not IComparable => "f", IComparable c => "c", IDisposable => "d", _ => "?" }; }
        """;

    [Theory]
    [InlineData("b1", """
        IFormattable f = new Ad(); L(f.ToString("Q", null)); IComparable c = new Ad(); L(c.CompareTo(1) + ""); Ab ab = new Ac(); L(((IFormattable)ab).ToString("a", null) + ((IComparable)ab).CompareTo(2)); object ob = new Ad(); L((ob is IFormattable) + "" + (ob as IFormattable)?.ToString("w", null)); L(new List<Ab> { new Ad() }.OfType<IFormattable>().FirstOrDefault()?.ToString("0", null)); IComparable? n = null; L((n?.CompareTo(1) == null) + "");
        """)]
    [InlineData("b2", """
        L(U.Ty((int?)3) + U.Ty(new Mu()) + U.Ty(Col.A) + U.Ty(true) + U.Ty(2.5) + U.Ty(new Ad()) + U.Ty(new Version(1, 0)));
        """)]
    [InlineData("b3", """
        var q = new PriorityQueue<string, int>(); q.Enqueue("a", 1); q.Enqueue("b", 2); foreach (var (e, p) in q.UnorderedItems) L(e + p); try { foreach (var x in q.UnorderedItems) q.Enqueue("c", 0); } catch (InvalidOperationException e) { L(e.Message); }
        """)]
    public void Through18_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Through18Types, body);

    // A base constructor whose parameters can all be left out; two objects' types compared; and rarer methods.
    private const string Implied18Types = """
        public abstract class Sh { protected Sh() { Name = GetType().Name; } public string Name { get; } }
        public class Ca : Sh { public int R { get; set; } }
        public class Cb() : Sh() { public int R { get; set; } }
        public class Cc : Sh { public Cc() : base() { } }
        public abstract class Tn { protected Tn(int k) { Name = GetType().Name + k; V = Kind(); Is = this is Td; } public string Name { get; } public string V { get; } public bool Is { get; } protected virtual string Kind() => "base"; }
        public class Td() : Tn(3) { protected override string Kind() => "td"; }
        public class Te : Tn { public Te() : base(4) { } protected override string Kind() => "te"; }
        public abstract record Rb { protected Rb() { Name = GetType().Name; } public string Name { get; } }
        public record Rc(int A) : Rb;
        public class BaseEx(string? m = null, int code = 7) : Exception(m ?? "dflt") { public int Code { get; } = code; }
        public class DerEx : BaseEx { }
        public class DerEx2() : BaseEx { }
        public record Ro { public Ro(int a = 5) { A = a; } public int A { get; } }
        public record Rp(int B) : Ro;
        public class Go<T> { public Go(T? d = default, int n = 3) { N = n; } public int N { get; } }
        public class Gp : Go<string> { }
        public abstract class Od { public string Log = ""; protected Od(string tag = "od") { Log += tag; } }
        public class Oe : Od { int _x = 4; public Oe(int y) { Log += _x + y; } }
        public abstract class Page(int size = 20) { public int Size => size; } public class Grid2 : Page { } public class W(string id = "w") { public string Id { get; } = id; } public class Sw : W { } public class S3 { public int N; public S3(params int[] a) { N = a.Length + 1; } } public class S4 : S3 { }
        public record Rx(int A = 5); public record Ry : Rx; public class Pv { private Pv() { V = 1; } public Pv(int v = 7) { V = v; } public int V; } public class Pw : Pv { }
        public class Pt { public int X; public Pt(int x) => X = x; public override bool Equals(object? obj) { if (obj is null || GetType() != obj.GetType()) return false; return X == ((Pt)obj).X; } public override int GetHashCode() => X; } public class Pu : Pt { public Pu(int x) : base(x) { } }
        """;

    [Theory]
    [InlineData("k1", """
        L(new Grid2().Size + new Sw().Id + new S4().N + new Ry().A + new Pw().V + JsonSerializer.Deserialize<Sw>("{}")!.Id); L(new Ry() + "");
        """)]
    [InlineData("k2", """
        L(new Pt(1).Equals(new Pt(1)) + "" + new Pt(1).Equals(new Pu(1)) + new Pu(1).Equals(new Pu(1)) + new Pt(1).Equals("a") + new Pt(1).Equals(null)); Pt p = new Pu(2); L((p.GetType() == typeof(Pu)) + "" + (p.GetType() == typeof(Pt)) + (p?.GetType() != typeof(Pu))); object x = 1; L((x.GetType() == typeof(int)) + "" + (x.GetType() == typeof(long)) + ("a".GetType() == typeof(string))); p = null; L((p?.GetType() == typeof(Pt)) + ""); Exception e = new InvalidOperationException(); L((e.GetType() == typeof(InvalidOperationException)) + "" + (e.GetType() == typeof(Exception))); object l = new List<int>(); L((l.GetType() == typeof(List<int>)) + "" + (l.GetType() == typeof(List<string>)));
        """)]
    [InlineData("k4", """
        var h = new HashSet<int> { 1, 2, 3 }; h.SymmetricExceptWith(new[] { 3, 4, 4, 1, 5 }); h.Add(9); L(string.Join(",", h)); h.SymmetricExceptWith(new HashSet<int> { 9, 7, 2 }); L(string.Join(",", h)); h.SymmetricExceptWith(h); L(h.Count + ""); h.SymmetricExceptWith(new[] { 2, 2 }); L(string.Join(",", h)); var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a", "b" }; s.SymmetricExceptWith(new HashSet<string> { "A", "c" }); L(string.Join(",", s));
        """)]
    [InlineData("k5", """
        L(Math.DivRem(10000000000L, 3L) + "" + Math.DivRem(7u, 2u) + Math.DivRem(ulong.MaxValue, 10ul)); L(Math.DivRem(-7L, 2L, out var r) + "" + r); L(Guid.TryParse("nope", null, out var g) + "" + g + Guid.Parse("11111111-1111-1111-1111-111111111111", null));
        """)]
    [InlineData("a", """
        L(new Ca().Name);
        """)]
    [InlineData("b", """
        L(new Cb().Name);
        """)]
    [InlineData("c", """
        L(new Cc().Name);
        """)]
    [InlineData("d", """
        L(new Td().Name); L(new Td().V); L(new Td().Is + "");
        """)]
    [InlineData("e", """
        L(new Te().Name); L(new Te().V);
        """)]
    [InlineData("f", """
        L(new Rc(1).ToString());
        """)]
    [InlineData("g", """
        L(new DerEx().Message + new DerEx().Code);
        """)]
    [InlineData("g2", """
        L(new DerEx2().Message + new DerEx2().Code);
        """)]
    [InlineData("h", """
        L(new Rp(1).ToString());
        """)]
    [InlineData("i", """
        L(new Gp().N + "");
        """)]
    [InlineData("j", """
        L(new Oe(2).Log);
        """)]
    public void Implied18_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Implied18Types, body);

    // A base's Equals, a record's copy that ends and is gone through, structs as interfaces, private base constructors, GetType of a T.
    private const string Whose18Types = """
        public abstract class Ent { public int Id { get; set; } public override bool Equals(object? x) => x is Ent e && e.GetType() == GetType() && e.Id == Id; public override int GetHashCode() => Id; } public class Aa : Ent { } public class Ab : Ent { }
        public abstract class Vo { protected abstract IEnumerable<object?> Parts(); public bool Same(Vo o) => o.GetType() == GetType() && Parts().SequenceEqual(o.Parts()); } public class Mny : Vo { public decimal A { get; set; } public string C { get; set; } = "x"; protected override IEnumerable<object?> Parts() { yield return A; yield return C; yield return null; } }
        public record Rd(int A) : IDisposable { public static int D; public void Dispose() { D += A; } } public record Bag(string N) : IEnumerable<int> { public IEnumerator<int> GetEnumerator() { yield return 1; yield return 2; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        public interface IH { } public struct S1 : IH, IDisposable { public int V; public static int D; public void Dispose() { D += V; } }
        public abstract class P1 { public string W = "f"; private P1(int a = 1) { W += a; } public sealed class In : P1 { } } public abstract class P0 { public string W = "f"; private P0() { W += "c"; } public class In2 : P0 { public In2(int a) { W += a; } } }
        public static class Un { public static bool Is<T>(T a) => a!.GetType() == typeof(int); public static string Nm<T>(T a) => a!.GetType().Name; public static void Us<T>(T d) where T : IDisposable { using (d) { } using var x = d; } }
        """;

    [Theory]
    [InlineData("a1", """
        var a = new Aa { Id = 1 }; L(a.Equals(new Aa { Id = 1 }) + "" + a.Equals(new Ab { Id = 1 }) + new List<Aa> { a }.Contains(new Aa { Id = 1 }) + new HashSet<Aa> { a, new Aa { Id = 1 }, new Aa { Id = 2 } }.Count + new[] { a, new Aa { Id = 1 } }.Distinct().Count()); object ob = a; L(ob.Equals(new Aa { Id = 1 }) + "");
        """)]
    [InlineData("a2", """
        L(new Mny { A = 1.0m }.Same(new Mny { A = 1.00m }) + "" + new Mny { A = 1 }.Same(new Mny { A = 2 }) + new Mny().Same(new Mny { C = "y" })); L(new object?[] { 1, "a", null }.SequenceEqual(new object?[] { 1, "a", null }) + "" + new object?[] { 1 }.SequenceEqual(new object?[] { 1L }) + new object?[] { 1 }.SequenceEqual(new object?[] { 1, 2 }));
        """)]
    [InlineData("a3", """
        IDisposable r = new Rd(1) with { A = 5 }; r.Dispose(); object ob = new Rd(1) with { A = 7 }; if (ob is IDisposable d) d.Dispose(); L(Rd.D + ""); var b = new Bag("n") with { N = "z" }; L(b.Sum() + b.N); foreach (var x in b) L(x + "");
        """)]
    [InlineData("a4", """
        IH h = new S1 { V = 1 }; if (h is IDisposable d) d.Dispose(); (h as IDisposable)?.Dispose(); foreach (var q in new List<IH> { new S1 { V = 4 } }.OfType<IDisposable>()) q.Dispose(); IDisposable x = new S1 { V = 10 }; x.Dispose(); using (IDisposable y = new S1 { V = 100 }) { } L(S1.D + "");
        """)]
    [InlineData("a5", """
        L(new P1.In().W + new P0.In2(3).W);
        """)]
    [InlineData("a6", """
        L(Un.Is((int?)1) + "" + Un.Is(1L) + Un.Nm((int?)1) + Un.Nm("a") + "a".GetType().Name); int? n = 4; L((n.GetType() == typeof(int)) + ""); var c = new Rd(1000); Un.Us(c); Un.Us(new S1 { V = 1000 }); L(Rd.D + " " + S1.D);
        """)]
    public void Whose18_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Whose18Types, body);

    // What ends a struct: through an interface of yours, a T and an IDisposable; and ObjectDisposedException.ThrowIf.
    private const string Ends18Types = """
        public interface IScope : IDisposable { } public static class Lg { public static string S = ""; } public struct U : IScope { public string N; public void Dispose() => Lg.S += "u" + N; } public class Cu : IScope { public void Dispose() => Lg.S += "c"; }
        public class Track { readonly List<IDisposable> _l = new(); public T Add<T>(T d) where T : IDisposable { _l.Add(d); return d; } public void End() { foreach (var d in _l) d.Dispose(); } }
        public static class Gz { public static void End<T>(T x) where T : IDisposable => x.Dispose(); public static void End2<T>(T? x) where T : IDisposable => x?.Dispose(); public static IDisposable Up<T>(T x) where T : IDisposable => x; public static R Use<T, R>(T x, Func<T, R> f) where T : IDisposable { using (x) return f(x); } public static IScope Open(string n) => new U { N = n }; }
        public class Conn : IDisposable { bool _d; public string Q() { ObjectDisposedException.ThrowIf(_d, this); return "q"; } public void Dispose() => _d = true; } public class Conn2 : Conn { }
        """;

    [Theory]
    [InlineData("s1", """
        IScope u = new U { N = "1" }; u.Dispose(); Gz.End(new U { N = "2" }); Gz.End2(new U { N = "3" }); Gz.Up(new U { N = "4" }).Dispose(); using (var s = Gz.Open("5")) { } foreach (var x in new IScope[] { new U { N = "6" }, new Cu() }) using (x) { } L(Lg.S);
        """)]
    [InlineData("s2", """
        var t = new Track(); t.Add(new U { N = "a" }); t.Add(new Cu()); L(t.Add(new U { N = "b" }).N); t.End(); L(Gz.Use(new U { N = "z" }, q => q.N) + Gz.Use(new MemoryStream(), m => m.Length) + Gz.Use(new Cu(), c => 1)); L(Lg.S);
        """)]
    [InlineData("s3", """
        Conn c = new Conn2(); L(c.Q()); c.Dispose(); try { c.Q(); } catch (ObjectDisposedException e) { L(e.Message); } try { ObjectDisposedException.ThrowIf(true, typeof(Conn)); } catch (InvalidOperationException e) { L(e.Message); } var g = new AggregateException(new Exception("in")); L(g.GetBaseException().Message);
        """)]
    [InlineData("s4", """
        var u = new U { N = "v" }; IScope a = u; IDisposable b = u; u.N = "w"; a.Dispose(); b.Dispose(); u.Dispose(); object ob = u; (ob as IDisposable)!.Dispose(); IScope k = a; k.Dispose(); L(Lg.S);
        """)]
    public void Ends18_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Ends18Types, body);

    // StringBuilder.AppendJoin of values of any types.
    private const string Joined18Types = """
        public record Rj(int A); public enum Ej { X, Y } public struct Sj { public int N; public override string ToString() => "s" + N; }
        """;

    [Theory]
    [InlineData("a1", """
        var sb = new StringBuilder(); sb.AppendJoin(',', 1, "x", 2.5m, true, 'c', null, new Rj(1), Ej.Y, new Sj { N = 3 }, 1.10m, 2.0).Append('|').AppendJoin((string?)null, 1, "k"); L(sb.ToString());
        """)]
    [InlineData("a2", """
        L(string.Join(',', 1, "x", true, new Rj(2), Ej.X)); L(Uri.UnescapeDataString("a+b%20c%C3%A9".Replace('+', ' ')));
        """)]
    public void Joined18_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Joined18Types, body);

    // A struct in a using is changed in place; ReferenceEquals(null, x); base.V += 1; a base record's Deconstruct.
    private const string Using18Types = """
        public struct Tm : IDisposable { public int N; public static string Log = ""; public void Add(int x) { N += x; } public void Dispose() { Log += "end" + N; } } public class Hold { public readonly Tm F = new Tm { N = 1 }; }
        public class Pq { public int A; public override bool Equals(object? obj) { if (ReferenceEquals(null, obj)) return false; if (ReferenceEquals(this, obj)) return true; if (obj.GetType() != this.GetType()) return false; return A == ((Pq)obj).A; } public override int GetHashCode() => A; }
        public class Av { public virtual int V { get; set; } = 1; public virtual string S { get; set; } = "a"; } public class Bv : Av { public override int V { get => base.V; set => base.V = value * 2; } public override string S { get => base.S + "!"; set => base.S = value; } public string Up() { base.V += 5; base.V++; base.S += "x"; base.S ??= "q"; return V + S; } }
        public record Pnt(int X, int Y); public record Pt3(int X, int Y, int Z) : Pnt(X, Y);
        """;

    [Theory]
    [InlineData("u1", """
        using var t = new Tm(); t.Add(2); t.Add(3); L(t.N + ""); using (var u = new Tm()) { u.Add(2); u.Add(3); L(u.N + ""); } L(Tm.Log); using (Tm a = new Tm(), b = new Tm { N = 5 }) { a.Add(1); b.Add(1); L(a.N + "" + b.N); } L(Tm.Log); foreach (var f in new[] { new Tm { N = 1 } }) { f.Add(5); L(f.N + ""); } var h = new Hold(); h.F.Add(5); L(h.F.N + "");
        """)]
    [InlineData("u2", """
        L(new Pq { A = 1 }.Equals(new Pq { A = 1 }) + "" + new Pq().Equals(null) + new Pq().Equals("x")); object? n = null; string s = "a"; L(ReferenceEquals(n, null) + "" + ReferenceEquals(null, s)); L(new Bv().Up());
        """)]
    [InlineData("u3", """
        var (x, y) = new Pt3(1, 2, 3); L(x + "" + y); var (p, q, r) = new Pt3(1, 2, 3); L(p + "" + q + r); int k; (k, _) = new Pt3(7, 8, 9); L(k + "");
        """)]
    public void Using18_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Using18Types, body);

    // A Dispose with a type of .NET's whose code is added.
    private const string Closed18Types = """
        public interface IRepo : IDisposable { int Get(); } public class Repo : IRepo { int _d; public int Get() => 5; public void Dispose() { if (Interlocked.Exchange(ref _d, 1) == 1) return; } }
        public class Sub : IDisposable { int _d; readonly Action _a; public Sub(Action a) => _a = a; public void Dispose() { if (Interlocked.Exchange(ref _d, 1) == 0) _a(); } } public class Bus { public int N { get; private set; } public IDisposable On() { N++; return new Sub(() => N--); } }
        public class Conn : IDisposable { static int _closed; int _d; public int A = 1; public void Dispose() { _closed++; Interlocked.Exchange(ref _d, 1); } public int M1() => A + 1; public int M2() => A + 2; public static int Closed => _closed; }
        """;

    [Theory]
    [InlineData("d1", """
        using (IRepo r = new Repo()) L(r.Get() + ""); var b = new Bus(); var s = b.On(); s.Dispose(); s.Dispose(); L(b.N + ""); using (b.On()) L(b.N + ""); L(b.N + "");
        """)]
    [InlineData("d2", """
        var c = new Conn(); L(c.M1() + "" + c.M2() + Conn.Closed); var l = new List<IDisposable> { c, new Repo() }; foreach (var x in l) x.Dispose(); L(Conn.Closed + "");
        """)]
    public void Closed18_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Closed18Types, body);

    // What the nineteenth audit found: formats with a Z or a zone without a colon, sizes that are longs, ends below 0 of a range, a decimal zero's sign
    private const string Read19Types = """

        """;

    [Theory]
    [InlineData("z", """
        var c = CultureInfo.InvariantCulture; foreach (var (s, f) in new[] { ("2024-03-05T10:00:00Z", "yyyy-MM-ddTHH:mm:ssZ"), ("2024-03-05T10:00:00z", "yyyy-MM-ddTHH:mm:ssZ"), ("2024-03-05 10:00 GMT", "yyyy-MM-dd HH:mm Z"), ("2024-03-05 10:00 gmt", "yyyy-MM-dd HH:mm Z"), ("20240305T100000Z", "yyyyMMddTHHmmssZ"), ("2024-03-05 10:00 ZZ", "yyyy-MM-dd HH:mm ZZ"), ("2024-03-05 10:00 Z", "yyyy-MM-dd HH:mm ZZ"), ("2024-03-05 10:00 Zx", "yyyy-MM-dd HH:mm Zx"), ("2024-03-05 10:00Z+01:00", "yyyy-MM-dd HH:mmZzzz"), ("2024-03-05 10:00+01:00Z", "yyyy-MM-dd HH:mmzzzZ"), ("2024-03-05 10:00ZZ", "yyyy-MM-dd HH:mmKZ"), ("2024-03-05 10:00ZZ", "yyyy-MM-dd HH:mmZK"), ("2024-03-05 10:00Z", "yyyy-MM-dd HH:mmZK"), ("2024-03-05 10:00", "yyyy-MM-dd HH:mmZ"), ("2024-03-05 10:00 UTC", "yyyy-MM-dd HH:mm Z"), ("2024-03-05 10:00z", "yyyy-MM-dd HH:mmK"), ("10:00Z", "HH:mmZ") }) { var ok = DateTime.TryParseExact(s, f, c, DateTimeStyles.None, out var d); L($"{s}|{f} {ok} {(f == "HH:mmZ" ? d.ToString("HH:mm") : d.ToString("s", c))} {d.Kind}"); ok = DateTimeOffset.TryParseExact(s, f, c, DateTimeStyles.None, out var q); L($"{ok} {(f == "HH:mmZ" ? q.ToString("HH:mm") : q.ToString("s", c))} {q.Offset}"); try { L(DateOnly.ParseExact(s, f, c).ToString("O")); } catch (Exception e) { L(e.Message); } try { L(TimeOnly.ParseExact(s, f, c).ToString("O")); } catch (Exception e) { L(e.Message); } }
        """)]
    [InlineData("off", """
        var c = CultureInfo.InvariantCulture; foreach (var f in new[] { "HH:mm:sszzz", "HH:mm:ssK", "HH:mm:sszz", "HH:mm:ssz", "HH:mm:sszzzz" }) foreach (var s in new[] { "+0000", "+0200", "+1:00", "+100", "+10", "+1", "+01:0", "-05:30", "-0530", "-530", "+14:00", "+1500", "+01:60", "0100", "+:30", "+", "", "Z", "+01:00:00", "+01 00", "+12345" }) { var ok = DateTimeOffset.TryParseExact("2024-01-05 10:00:00" + s, "yyyy-MM-dd " + f, c, DateTimeStyles.None, out var q); L($"{f} {s} {ok} {q.ToString("s", c)} {q.Offset}"); }
        """)]
    [InlineData("frac", """
        var c = CultureInfo.InvariantCulture; foreach (var f in new[] { "ss.F", "ss.FF", "ss.FFF", "ss.FK", "ss.F 'x'", "ss.FF 'x'", "ss.f", "ss.FFFFFFF", "ssF", "ssFF", "ss.FFFF" }) foreach (var s in new[] { "00", "00.", "00.1", "00.12", "001", "0012", "00 x", "00.1 x", "00.1234567", "00Z", "00.5Z" }) { var ok = DateTime.TryParseExact("2024-01-05 10:00:" + s, "yyyy-MM-dd HH:mm:" + f, c, DateTimeStyles.None, out var q); L($"{f} {s} {ok} {q.ToString("s", c)} {q.Ticks % 10000000}"); }
        """)]
    [InlineData("many", """
        var c = CultureInfo.InvariantCulture; foreach (var (s, f) in new[] { ("24:00", new[] { "yyyy", "HH:mm" }), ("Mon 2024-01-05", new[] { "ddd yyyy-MM-dd" }), ("2024-02-30", new[] { "yyyy-MM-dd", "yyyy/MM/dd" }), ("x", new[] { "yyyy" }), ("2024", new string[0]), ("10:00:60", new[] { "HH:mm:ss" }) }) { try { L(DateTime.ParseExact(s, f, c, DateTimeStyles.None).ToString("s", c)); } catch (Exception e) { L(e.GetType().Name + e.Message); } try { L(DateTimeOffset.ParseExact(s, f, c, DateTimeStyles.None).ToString("s", c)); } catch (Exception e) { L(e.GetType().Name + e.Message); } try { L(DateOnly.ParseExact(s, f, c).ToString("O")); } catch (Exception e) { L(e.GetType().Name + e.Message); } }
        """)]
    [InlineData("size", """
        long n = 3; ulong u = 2; var a = new int[n]; var b = new int[n][]; var g = new int[n, u]; var h = new string[3L, 2]; for (long p = 0; p < 2; p++) { g[p, p]++; g[p + 1, 0] += 5; h[p, p] = "x" + p; a[p] = 7; } L(a.Length + "," + b.Length + "," + g.Length + "," + string.Join(",", g.Cast<int>()) + h[1L, 1] + h.GetLength(0) + string.Join(",", a)); n = -1; try { L(new int[n].Length + ""); } catch (Exception e) { L(e.GetType().Name); } try { L(new int[n, 2].Length + ""); } catch (Exception e) { L(e.GetType().Name); } try { L(g[n, 0] + ""); } catch (Exception e) { L(e.GetType().Name); } ref int r = ref g[2L, 1]; r = 9; L(g[2, 1] + ""); Span<int> st = stackalloc int[2]; L(st.Length + "");
        """)]
    [InlineData("stream", """
        using var ms = new MemoryStream(); ms.Write([1, 2, 3]); var buf = new byte[ms.Length]; ms.Position = 0; int r = ms.Read(buf, 0, buf.Length); L(r + ":" + string.Join(",", buf)); long N = 30; var sieve = new bool[N + 1]; for (long i = 2; i * i <= N; i++) if (!sieve[i]) for (long k = i * i; k <= N; k += i) sieve[k] = true; L(string.Join(",", Enumerable.Range(2, 29).Where(i => !sieve[i])));
        """)]
    [InlineData("cut", """
        var s = "no colon"; var l = new List<int> { 1, 2, 3 }; var a = new[] { 1, 2, 3 }; foreach (var i in new[] { -1, 0, 2, 20 }) { Try(() => s[..i]); Try(() => s[i..]); Try(() => s[i..1]); Try(() => s[1..i]); Try(() => s[^i..]); Try(() => s[..^i]); Try(() => string.Join(",", a[..i])); Try(() => string.Join(",", a[i..])); Try(() => string.Join(",", a[..^i])); Try(() => string.Join(",", a[^i..])); Try(() => s.AsSpan()[i..].ToString()); Try(() => s.AsSpan()[..i].ToString()); Try(() => string.Join(",", a.AsSpan()[..i].ToArray())); Try(() => { Range r = i..3; return s[r]; }); Try(() => { Index r = i; return s[r] + ""; }); }
        void Try(Func<string> f) { try { L(f()); } catch (Exception e) { L(e.GetType().Name + "|" + e.Message.Replace("\r\n", "\n")); } }
        """)]
    [InlineData("zero", """
        var v = new decimal[] { 0m, -0m, 0.00m, -0.00m, 25.50m, 25.5m, -25.5m, -25.50m, 1m, -1m, 1.0m, 0.000m, 12345678901234567890.10m, 12345678901234567890.1m, 3m }; foreach (var a in v) foreach (var b in v) { double x = (double)(a - b), y = (double)(a + b == 0 ? a + b : 1m); L($"{a} {b} {x == 0 && double.IsNegative(x)} {double.IsNegative(y)}"); } double left = (double)(25.50m - 25.5m); L($"{left} {left:F2} {25.50m - 25.5m} {(25.50m - 25.5m):F2} {v.Take(4).Sum()}");
        """)]
    [InlineData("trail", """
        foreach (var s in new[] { "9,-", "9.-", "9,00-", "9-", "9 -", ",-", "-", ".-", "9,+", "9,,-", "9, -", "1,234.-", "9--", "-9-", "9,-,", "0,-" }) L(s + decimal.TryParse(s, out var m) + m + decimal.TryParse(s, CultureInfo.InvariantCulture, out m) + m + double.TryParse(s, out var d) + d);
        """)]
    [InlineData("cmp", """
        L(Comparer<char>.Default.Compare('a', 'x') + "," + Comparer<byte>.Default.Compare(1, 9) + "," + Comparer<short>.Default.Compare(10, -9) + "," + Comparer<int>.Default.Compare(1, 9) + "," + Comparer<sbyte>.Default.Compare(1, 9) + "," + Comparer<ushort>.Default.Compare(9, 1)); var x = Comparer<char>.Default; L(x.Compare('b', 'a') + ""); var l = new List<char> { 'c', 'a' }; l.Sort(Comparer<char>.Default); L(string.Join("", l));
        """)]
    [InlineData("guid", """
        foreach (var s in new[] { "{0x0a0b0c0d,0x0102,0x0304,{0x01,0x02,0x03,0x04,0x05,0x06,0x07,0x08}}", "{0x0000a0b0c0d,0x00102,0x000304,{0x001,0x02,0x0003,0x4,0x05,0x06,0x07,0x010}}", "{0x1,0x2,0x3,{0x0,0x00,0x000,0x4,0x05,0x06,0x07,0x100}}", "{0x100000000,0x2,0x3,{0x0,0x00,0x000,0x4,0x05,0x06,0x07,0x10}}" }) L(Guid.TryParse(s, out var g) + " " + g);
        """)]
    [InlineData("ver", """
        var v = new Version(1, 2, 3, 4); for (int i = -1; i < 6; i++) foreach (var x in new[] { v, new Version(1, 2), new Version(1, 2, 3), new Version() }) try { L(x.ToString(i)); } catch (Exception e) { L(e.GetType().Name + e.Message); }
        """)]
    public void Read19_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Read19Types, body);

    // What an unread field makes, Interlocked of any type, a struct in a using variable, one boxed as a type parameter, a record with a lock
    private const string Kept19Types = """
        public class Hits { public static int N; public Hits() { Interlocked.Increment(ref N); } } public class Page { readonly Hits _h = new(); public string Name = "p"; }
        public class Once : IDisposable { Action? _a; public Once(Action a) => _a = a; public void Dispose() => Interlocked.Exchange(ref _a, null)?.Invoke(); } public enum St { A, B } public class Nd { public int V; public override bool Equals(object? o) => true; public override int GetHashCode() => 1; }
        public class Reg { static Dictionary<string, int>? _m; public static int Made; public static Dictionary<string, int> M { get { if (_m != null) return _m; Made++; Interlocked.CompareExchange(ref _m, new Dictionary<string, int> { ["a"] = 1 }, null); return _m; } } Func<int>? _h; public event Func<int> H { add { Func<int>? a, b = _h; do { a = b; b = Interlocked.CompareExchange(ref _h, (Func<int>?)Delegate.Combine(a, value), a); } while (b != a); } remove { } } public int Run() => _h?.Invoke() ?? -1; }
        public struct In { public int K; public void Up() => K++; public int Next() => ++K; } public struct Tm : IDisposable { public int N; public In I; public In[] A; public In P { get; set; } public void Add() => N++; public void Dispose() { } } public class Hd : IDisposable { public In I; public void Dispose() { } }
        public struct K9 : IDisposable { public static int N; public void Dispose() { N++; } } public class Bag<T> { readonly List<T> _s = new(); public void Own<U>(U x) where U : T => _s.Add(x); public T First => _s[0]; }
        public record R(int A) { readonly object _lock = new(); public int Up() { lock (_lock) return A + 1; } }
        """;

    [Theory]
    [InlineData("ctor", """
        new Page(); new Page(); L("" + Hits.N);
        """)]
    [InlineData("ex", """
        var n = 0; var o1 = new Once(() => n++); o1.Dispose(); o1.Dispose(); IDisposable d = new Once(() => n += 5); d.Dispose(); d.Dispose(); L("" + n); string s = "a"; L(Interlocked.Exchange(ref s, "b") + s + Interlocked.CompareExchange(ref s, "c", "b") + s + Interlocked.CompareExchange(ref s, "d", "zz") + s); bool b = false; L("" + Interlocked.Exchange(ref b, true) + b + Interlocked.CompareExchange(ref b, false, true) + b); var e = St.A; L("" + Interlocked.Exchange(ref e, St.B) + e + Interlocked.CompareExchange(ref e, St.A, St.B) + e); Nd? x = null, y = new Nd { V = 1 }, z = new Nd { V = 2 }; L((Interlocked.CompareExchange(ref x, y, null) == null) + "" + x!.V + (Interlocked.CompareExchange(ref x, z, z) == y) + x.V + (Interlocked.CompareExchange(ref x, z, y) == y) + x.V); uint u = 0; L("" + Interlocked.Decrement(ref u) + Interlocked.Increment(ref u) + Interlocked.Add(ref u, 7)); ulong ul = 5; L("" + Interlocked.Decrement(ref ul) + Interlocked.Read(ref ul) + Interlocked.Or(ref ul, 3) + ul); CancellationTokenSource? c = new(); var old = Interlocked.Exchange(ref c, new CancellationTokenSource()); old!.Cancel(); L("" + c!.IsCancellationRequested + old.IsCancellationRequested); double q = double.NaN; Interlocked.CompareExchange(ref q, 1, double.NaN); L("" + q); char ch = 'a'; L("" + Interlocked.Exchange(ref ch, 'b') + ch); float f = 1; L("" + Interlocked.Exchange(ref f, 2.5f) + f);
        """)]
    [InlineData("lazy", """
        L("" + Reg.M["a"] + Reg.M["a"] + Reg.Made);
        """)]
    [InlineData("us", """
        using (var t = new Tm { A = new In[1] }) { t.I.Up(); (t.I).Up(); L("" + t.I.K + t.I.Next() + t.I.Next()); t.A[0].Up(); L("" + t.A[0].K); t.Add(); L("" + t.N); t.P.Up(); L("" + t.P.K); } foreach (var t in new[] { new Tm() }) { t.I.Up(); L("" + t.I.K); t.Add(); L("" + t.N); } using (var h = new Hd()) { h.I.Up(); L("" + h.I.K); } foreach (var h in new[] { new Hd() }) { h.I.Up(); L("" + h.I.K); } var tt = new Tm(); tt.I.Up(); L("" + tt.I.K); for (var w = new Tm(); w.I.K < 2; w.I.Up()) L("w" + w.I.K);
        """)]
    [InlineData("own", """
        var b = new Bag<IDisposable>(); b.Own(new K9()); b.First.Dispose(); L("" + K9.N);
        """)]
    [InlineData("rec", """
        var a = new R(1); var b = a; L("" + (a == b) + (a == new R(1)) + a.Up());
        """)]
    public void Kept19_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Kept19Types, body);

    // What the last audit found missing: a status code's name, a DateOnly's and a TimeOnly's short and long text; and what its messages advise
    private const string Read20Types = """

        """;

    [Theory]
    [InlineData("status", """
        foreach (var n in new[] { 200, 201, 300, 301, 302, 303, 307, 404, 422, 429, 500, 503, 299, 0 }) { var s = (System.Net.HttpStatusCode)n; L($"{s} {s:D} {s,20}|" + s); } System.Net.HttpStatusCode? none = null; L($"[{none}]");
        """)]
    [InlineData("day", """
        var d = new DateOnly(2024, 3, 5); L(d.ToShortDateString() + "|" + d.ToLongDateString()); var t = new TimeOnly(15, 4, 5); L(t.ToShortTimeString() + "|" + t.ToLongTimeString());
        """)]
    [InlineData("offset", """
        foreach (var s in new[] { "2024-07-01T12:30:00Z", "2024-07-01T12:30:00+02:00", "2024-07-01T12:30:00.123Z", "2024-07-01T12:30:00" }) L(DateTimeOffset.TryParseExact(s, "yyyy-MM-ddTHH:mm:ss.FFFFFFFK", CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) + "" + x);
        """)]
    [InlineData("boxed", """
        object? p = ("ann", 2); if (p is ValueTuple<string, int> pair) L(pair.Item1 + pair.Item2);
        """)]
    public void Read20_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Read20Types, body);

    // What the last audit found wrong: generic types made in other generic types' code, structs changed through a foreach's ref, GMT in a date's format, and more
    private const string Fixed20Types = """
        public struct V2 { public double X; public void Add(V2 o) { X += o.X; } public void Up() => X++; }
        public struct P { public V2 Pos, Vel; public (V2 I, int N) T; }
        public class Ring<T> { readonly T[] _b = new T[3]; public int Len => _b.Length; }
        public class Hist<T> { readonly Ring<T> _r = new(); public int Len => _r.Len; }
        public class Repo<T> { string _n = typeof(T).Name; Func<T, bool>? _ok = x => x is not null; HashSet<T> _h = new(); Dictionary<T, int> _d = new(); Func<T> _m = () => default!; Comparison<T> _c = (a, b) => 0; public T[]? B = new T[3];
          public string Say(T t) { _h.Add(t); _d[t] = 4; return $"[{_n}] {(_ok == null ? "none" : "set")} {_h.Count} {_d[t]} {_m()} {_c(t, t)} {B?.Length ?? -1}"; } }
        public class Vm<T> { readonly Repo<T> _r = new(); public string Say(T t) => _r.Say(t); }
        public class Vm2<T> { readonly Repo<T> _r; public Vm2() { _r = new Repo<T>(); } Repo<T> Make() => new(); public string Say(T t) => _r.Say(t) + Make().Say(t); }
        public class Pool<T> { readonly Func<T> _make; public Pool(Func<T>? f = null) { _make = f ?? (() => default!); } public T Get() => _make(); }
        public class S<T> { readonly Pool<T> _c = new(); public T G() => _c.Get(); }
        public class Cache<T> { readonly System.Collections.Concurrent.ConcurrentDictionary<string, T> _m = new(); public int N = 1; public T Put(T t) { _m["a"] = t; return _m["a"]; } }
        public class SC<T> { readonly Cache<T> _c = new(); public int V = 3; }
        public class SD<T> { readonly Cache<T> _c = new(); public T V(T t) => _c.Put(t); }
        public record Rk(int A) { readonly object _lock = new(); }
        public record Rd(int A) : Rk(A);
        public static class G { public static int F<T>() { var r = new Ring<T>(); return r.Len; } public static string R<T>(T t) { var r = new Repo<T>(); return r.Say(t); } }
        public class Node<T> { public T? V; public Node<T>? Next; public List<T> L = new(); public Node<T> Push(T v) => new() { V = v, Next = this }; }
        public class Undo<T> { readonly Stack<Node<T>> _s = new(); readonly Ring<List<T>> _r = new(); public int Do(T t) { _s.Push(new Node<T>().Push(t)); _s.Peek().L.Add(t); return _s.Count + _r.Len + _s.Peek().L.Count; } }
        public abstract class Base<T> { protected readonly Ring<T> R = new(); protected Base(int n) { N = n + R.Len; } public int N; }
        public class Der<T> : Base<List<T>> { readonly Repo<T> _x = new(); public Der() : this(4) { } public Der(int n) : base(n) { } public string S(T t) => N + _x.Say(t); }
        public class Two<A, B> { readonly Repo<B> _b = new(); readonly Repo<A> _a = new(); readonly Two2<B, A> _c = new(); public string S(A a, B b) => _a.Say(a) + _b.Say(b) + _c.S(b, a); }
        public class Two2<A, B> { readonly Repo<B> _b = new(); readonly Func<A, string> _n = a => typeof(A).Name + a; public string S(A a, B b) => _n(a) + _b.Say(b); }
        public class Out<T> { public class In { public T[] Z = new T[2]; readonly Ring<T> _r = new(); public int L => _r.Len + Z.Length; } readonly In _i = new(); public int L => _i.L; }
        public record Box<T>(T V) { readonly Ring<T> _r = new(); public int L => _r.Len; }
        public class Boxes<T> { public Box<T> Of(T t) => new(t); }
        public struct Sv<T> { readonly Ring<T> _r = new(); public Sv() { } public int L => _r.Len; }
        public class Svs<T> { readonly Sv<T> _s = new(); public int L => _s.L; }
        """;

    [Theory]
    [InlineData("ref1", """
        var ps = new P[2]; ps[0].Vel.X = 2; foreach (ref var p in ps.AsSpan()) { p.Pos.Add(p.Vel); p.T.I.Up(); } L(ps[0].Pos.X + "," + ps[0].T.I.X); foreach (ref readonly var p in (ReadOnlySpan<P>)ps) p.Pos.Up(); foreach (var p in ps) p.Pos.Up(); L(ps[0].Pos.X + "");
        """)]
    [InlineData("hist", """
        L(new Hist<string>().Len + "" + new Hist<int>().Len);
        """)]
    [InlineData("repo", """
        L(new Vm<int>().Say(3)); L(new Vm<string>().Say("x")); L(new Vm2<long>().Say(5));
        """)]
    [InlineData("meth", """
        L(G.F<int>() + G.R(3) + G.R("q"));
        """)]
    [InlineData("pool", """
        L(new S<int>().G() + "" + new S<string>().G());
        """)]
    [InlineData("cache", """
        L(new SC<int>().V + "");
        """)]
    [InlineData("cache2", """
        L(new SD<int>().V(4) + new SD<string>().V("z"));
        """)]
    [InlineData("gmt", """
        L(DateTime.ParseExact("Fri, 05 Jan 2024 13:00:59 GMT", "ddd, dd MMM yyyy HH:mm:ss GMT", CultureInfo.InvariantCulture).ToString("o"));
        """)]
    [InlineData("dup", """
        try { DateTime.ParseExact("10 11", "HH HH", CultureInfo.InvariantCulture); } catch (FormatException e) { L(e.Message); }
        """)]
    [InlineData("ex", """
        uint a = 5; var oo = Interlocked.Exchange(ref a, 0); L(oo + "" + a); ulong b = 5; L(Interlocked.CompareExchange(ref b, 7, 5) + "" + b); byte c = 3; L(Interlocked.Exchange(ref c, 9) + "" + c);
        """)]
    [InlineData("rec", """
        L((new Rd(1) == new Rd(1)) + "");
        """)]
    [InlineData("nest", """
        L(new Undo<string>().Do("a") + "" + new Undo<int>().Do(1)); L(new Der<int>().S(5)); L(new Two<int, string>().S(1, "b")); L(new Out<int>().L + ""); L(new Boxes<long>().Of(5).L + "" + new Boxes<string>().Of("x")); L(new Svs<int>().L + "");
        """)]
    public void Fixed20_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Fixed20Types, body);

    // What another project's generic types give their public members, by the types they're used with
    private const string Library20Types = """
        public class Repo<T> { public string N { get; set; } = typeof(T).Name; public T[] B = new T[3]; protected T[] P { get; } = new T[3]; internal readonly List<T[]> C = [new T[2]]; public int Sum => P.Length + C[0].Length; }
        public class Vm<T> { public readonly Repo<T> R = new(); public Repo<T> R2 { get; set; } = new(); public List<Repo<T>> L { get; } = [new()]; }
        public class Made<T> { public Repo<T> R; public Made() { R = new(); } }
        public class Own<T> { public T[] R = new T[3]; public readonly List<T> Q = new(); public readonly string N = typeof(T).Name; }
        public class Pg { public Vm<int> V { get; } = new(); public Vm<string>? W = new(); }
        public class Pager<T> { public T[] Items = Array.Empty<T>(); public List<T> All { get; } = []; public int Size = 10; }
        public class Dto { public Pager<string> P = new(); public Dictionary<string, Pager<int>> D = new() { ["a"] = new() }; }
        """;

    [Theory]
    [InlineData("field", """
        L(new Vm<int>().R.N + new Vm<string>().R.B.Length + new Made<int>().R.B.Length);
        """)]
    [InlineData("property", """
        var v = new Vm<int>(); L(v.R.B.Length + "" + v.R2.B.Length + v.L[0].B.Length + v.R2.Sum);
        """)]
    [InlineData("own", """
        var v = new Own<int>(); L(v.R.Length + "" + v.Q.Count + v.N);
        """)]
    [InlineData("through", """
        L(new Pg().V.R.Sum + "" + new Pg().W!.R.Sum); var d = new Dto(); L(d.P.Items.Length + "" + d.P.All.Count + d.P.Size + d.D["a"].Size);
        """)]
    public void Library20_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Library20Types, body);

    // What the twenty-first round of the audit found.
    private const string Fixed21Types = """
        public class Box<T> { public T V; public Box(T v) { V = v; } public Box<(int, T)> Numbered => new((1, V)); }
        public class Seq<T>(IEnumerable<T> s) { public readonly List<T> B = s.ToList(); public Seq<(int I, T V)> Indexed => new(B.Select((x, i) => (i, x))); }
        public class Dup<T> { public T[] B = new T[1]; public Dup<(T, T)> Pairs => new(); public Dup<(T, T, T, T)> Four => new(); }
        public class Obs<T>(T v) { public T V = v; public Obs<(T Old, T New)> Changes => new((V, V)); }
        public record Rec<T>(T V) { public Rec<(T, T)> P => new((V, V)); }
        public class Pair<A, B>(A a, B b) { public A X = a; public B Y = b; public Pair<B, A> Swapped => new(Y, X); public Pair<A, (A, B)> Wide => new(X, (X, Y)); }
        public class Outer<T> { public T V = default!; public class In<U> { public U W = default!; public T Z = default!; public Outer<(T, U)>.In<(U, T)> N => new() { W = (W, Z) }; } }
        public static class Env { public static string Host() => Environment.MachineName; public static string Ok() => "ok"; }
        public class B1 { public string P = Env.Host(); public int K { get; set; } = 1; }
        public class B2 { public string P = Env.Ok(); public int K { get; set; } = 1; }
        public class EntB<T> { public T Id = default!; public string Path = $"{Env.Host()}/x"; public T[] A = new T[2]; }
        public class Ent : EntB<int> { public string Name = "n"; }
        """;

    [Theory]
    [InlineData("box", """
        var b = new Box<string>("a"); L($"{b.Numbered.V} {b.Numbered.Numbered.V} {b.V}");
        """)]
    [InlineData("seq", """
        var b = new Seq<string>(["a", "b"]); foreach (var (i, v) in b.Indexed.B) L(i + v); L(b.Indexed.Indexed.B[1].V.V);
        """)]
    [InlineData("dup", """
        var d = new Dup<int>(); L($"{d.Pairs.B[0]} {d.Four.B[0]} {d.Pairs.Four.B.Length}");
        """)]
    [InlineData("obs", """
        L(new Obs<int>(3).Changes.V.ToString());
        """)]
    [InlineData("rec", """
        L(new Rec<int>(3).P.P.V.ToString()); L((new Rec<int>(3).P == new Rec<int>(3).P).ToString());
        """)]
    [InlineData("pair", """
        var p = new Pair<int, string>(1, "x"); L($"{p.Swapped.X} {p.Swapped.Y} {p.Wide.Y} {p.Swapped.Swapped.X + 1}");
        """)]
    [InlineData("outer", """
        L(new Outer<int>.In<string> { W = "w", Z = 5 }.N.W.ToString());
        """)]
    [InlineData("b1", """
        L(new B1().K.ToString());
        """)]
    [InlineData("b2", """
        L(new B2().K + new B2().P);
        """)]
    [InlineData("ent", """
        var e = new Ent { Id = 4 }; L(e.Id + e.Name + e.A.Length);
        """)]
    [InlineData("setlater", """
        var b = new B1 { K = 3 }; b.P = "z"; L(b.K.ToString());
        """)]
    [InlineData("depth", """
        var s = ""; for (var b = new Obs<int>(1); s.Length < 3; b = new Obs<int>(b.Changes.V.New + 1)) s += b.V; L(s);
        """)]
    public void Fixed21_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Fixed21Types, body);

    private const string Fixed22Types = """
        public class Pay { public decimal Salary { get; set; } public decimal Bonus { get; set; }
            public decimal Gross => Salary + Bonus; public decimal Pension => Gross > 1000 ? Gross * 0.05m : 0; public decimal Taxable => Gross - Pension > 0 ? Gross - Pension : 0;
            public decimal IncomeTax => Taxable > 5000 ? 900 + (Taxable - 5000) * 0.4m : Taxable * 0.2m; public decimal Insurance => Taxable > 2000 ? (Taxable - 2000) * 0.1m : 0;
            public decimal Net => Taxable - IncomeTax - Insurance; public decimal Rounded => Net > 0 ? Math.Round(Net, 2) : 0; public decimal Weekly => Rounded > 0 ? Rounded / 4 : Rounded;
            public string Text => Weekly > 100 ? $"{Weekly:0.00}/{Rounded:0.00}" : $"{Weekly:0.0}"; public bool Ok => Net <= Gross && Text.Length > 0; }
        public class Fib { public int N { get; set; } = 1; public int A => N + 1; public int B => A + N; public int C => B + A; public int D => C + B; public int E => D + C; public int F => E + D; public int G => F + E; public int H => G + F; public int I => H + G; public int J => I + H; }
        public class Fns { public Func<int, int> Twice { get; set; } = x => x * 2; public List<int> Odd { get; set; } = new[] { 1, 2, 3 }.Where(x => x % 2 == 1).ToList(); public int K { get; set; } = 2; }
        public class Prim(int n) { public int N { get; set; } = n; public List<int> L { get; set; } = new() { n, n + 1 }; public Func<int, int> Add { get; set; } = x => x + n; }
        public class It { public string A { get; set; } = ""; public int B { get; set; } = 3; }
        public class Seed { public List<It> L { get; set; } = new() { new It { A = "a", B = 1 }, new It { A = "b" }, new() { B = 5 } }; }
        public class Nest<T> { public T V { get; set; } = default!; public Nest<In>? P { get; set; } public class In { public T? W { get; set; } } }
        """;

    [Theory]
    [InlineData("pay", """
        foreach (var s in new[] { 500m, 3000m, 9000m }) { var p = new Pay { Salary = s, Bonus = 100 }; L($"{p.Net} {p.Text} {p.Ok} {p.IncomeTax} {p.Insurance}"); }
        """)]
    [InlineData("payread", """
        var p = System.Text.Json.JsonSerializer.Deserialize<Pay>("{\"Salary\":9000}")!; L(p.Net + "|" + p.Text);
        """)]
    [InlineData("fib", """
        var f = new Fib { N = 2 }; L($"{f.J} {f.I} {f.A}");
        """)]
    [InlineData("fns", """
        var f = new Fns(); L($"{f.Twice(4)} {string.Join(",", f.Odd)} {f.K}");
        """)]
    [InlineData("prim", """
        var p = new Prim(4); L($"{p.N} {string.Join(",", p.L)} {p.Add(3)}");
        """)]
    [InlineData("seed", """
        L(string.Join(",", new Seed().L.Select(x => x.A + x.B)));
        """)]
    [InlineData("nested", """
        var n = new Nest<int> { V = 2, P = new() { V = new() { W = 7 } } }; L($"{n.V} {n.P.V.W}");
        """)]
    public void Fixed22_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Fixed22Types, body);

    // What the twenty-third round of the audit found: a generic type of another project was recorded as if every T were the same.
    private const string Fixed23Types = """
        public enum Co { Red = 1, Green }
        public struct Pt { public int X; public Pt(int x) { X = x; } public override string ToString() => "P" + X; }
        public class Paged<T> { public Paged(IEnumerable<T> items, int total, int page, int size) { Items = items.ToList(); Total = total; Page = page; Size = size; } public IReadOnlyList<T> Items { get; } public int Total { get; } public int Page { get; } public int Size { get; } public int Pages => (Total + Size - 1) / Size; public bool HasNext => Page < Pages; public bool Empty => Items.Count == 0; public T? First => Items.FirstOrDefault(); public int Shown => Items.Count(x => x != null); public string Text => $"{Items.Count} of {Total}"; }
        public class Res<T> { private Res(T? v, string? e) { Value = v; Error = e; } public T? Value { get; } public string? Error { get; } public bool Ok => Error is null; public bool Has => Value is not null; public static Res<T> Good(T v) => new(v, null); public static Res<T> Bad(string e) => new(default, e); public T Or(T d) => Ok ? Value! : d; public T Get => Value ?? throw new InvalidOperationException(Error); public string Kind => typeof(T).Name; }
        public record Rec<T>(T Value, string? Note = null) { public T Twice { get; init; } = Value; public bool Same => EqualityComparer<T>.Default.Equals(Value, Twice); public T[] Both => [Value, Twice]; }
        public class Two<T> { public Two(T v) { A = v; B = v; } public T A { get; set; } public T B { get; set; } }
        public class Cache<T> where T : notnull { private readonly Dictionary<T, int> _n = new(); private readonly HashSet<T> _seen = []; public int Count => _seen.Count; public int Of(T k) => _n.GetValueOrDefault(k); public void Hit(T k) { _seen.Add(k); _n[k] = Of(k) + 1; } public List<T> Keys => _n.Keys.ToList(); }
        public class Sum<T> where T : System.Numerics.INumber<T> { private T _t = T.Zero; public T Total => _t; public void Add(T x) => _t += x; public T Max { get; private set; } = default!; public bool Pos => _t > T.Zero; }
        public class Field<T>(T start) { private T _was = start; public T Value { get; set; } = start; public bool Dirty => !Equals(_was, Value); public void Save() => _was = Value; }
        public class Base<T> { protected T? Last; public T? Seen => Last; public virtual string Name => "b" + Last; } 
        public class Dec : Base<decimal> { public void Set(decimal d) => Last = d; } 
        public class DecN : Base<Pt> { public override string Name => "n" + base.Name; }
        public class Tup<T> { public (T Min, T Max) Range { get; set; } = default; private bool _x; public bool X => _x; public T? Opt { get; set; } public KeyValuePair<string, T> Kv { get; set; } }
        public class Env<T> { public T? Value { get; set; } public object? Data => Value; public object?[] All => [Value, 1]; public bool Formats => Value is IFormattable; }
        public static class Say
        {
            public static string S<T>(T a) => (a as IFormattable)?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "-";
            public static int Cmp<T>(T a, T b) => (a as IComparable)?.CompareTo(b) ?? -9;
            public static string Items<T>(T a) => a is System.Collections.IEnumerable e ? string.Join("+", e.Cast<object>()) : "-";
            public static string Each<T>(T a) { var e = a as System.Collections.IEnumerable; if (e == null) return "-"; var s = ""; foreach (var x in e) s += x + ";"; return s; }
            public static string? Name<T>(T v) where T : struct, Enum => Enum.GetName(v);
        }
        public static class Logs { public static readonly System.Diagnostics.TraceSource Src = new("app"); public static System.Diagnostics.TraceSource Get() => Src; }
        public class Svc { private readonly System.Diagnostics.TraceSource _a = Logs.Src; private readonly System.Diagnostics.TraceSource _b = Logs.Get(); public int N { get; set; } = 3; }
        """;

    [Theory]
    [InlineData("paged", """
        var p = new Paged<int>([1, 2, 3], 10, 1, 3); L(p.Pages + "" + p.HasNext + p.Empty + p.First + p.Shown + p.Text); L(JsonSerializer.Serialize(p)); L(new Paged<decimal>([], 0, 1, 5).First + "" + new Paged<Pt>([], 0, 1, 5).First);
        """)]
    [InlineData("res", """
        L(Res<int>.Bad("x").Value + "" + Res<int>.Bad("x").Ok + Res<int>.Good(5).Get + Res<int>.Bad("x").Has + Res<string>.Bad("q").Has + Res<Pt>.Bad("x").Value + Res<int>.Good(1).Kind + Res<decimal>.Bad("e").Or(2.50m)); try { L(Res<string>.Bad("bad").Get); } catch (InvalidOperationException e) { L(e.Message); }
        """)]
    [InlineData("resjson", """
        L(JsonSerializer.Serialize(Res<int>.Bad("x")) + JsonSerializer.Serialize(Res<string>.Good("x")) + JsonSerializer.Serialize(Res<Co>.Bad("x")));
        """)]
    [InlineData("rec", """
        var r = new Rec<decimal>(1.50m); L(r + "" + r.Same + r.Both.Length + (r with { Twice = 2 }).Same + (r == new Rec<decimal>(1.5m))); L(new Rec<Pt>(new Pt(3)) + "");
        """)]
    [InlineData("two", """
        var t = new Two<Pt>(new Pt(1)); var a = t.A; a.X = 9; L(t.A + "" + t.B + a);
        """)]
    [InlineData("cache", """
        var c = new Cache<(int, string)>(); c.Hit((1, "a")); c.Hit((1, "a")); c.Hit((2, "a")); L(c.Count + "" + c.Of((1, "a")) + c.Keys[1]); var d = new Cache<Co>(); d.Hit(Co.Red); L(d.Count + "" + d.Keys[0]);
        """)]
    [InlineData("sum", """
        var s = new Sum<decimal>(); L(s.Total + "" + s.Pos + s.Max); s.Add(1.50m); L(s.Total + "" + s.Pos); L(new Sum<int>().Total + 1 + "");
        """)]
    [InlineData("field", """
        var f = new Field<int>(0); L(f.Dirty + ""); f.Value = 3; L(f.Dirty + ""); f.Save(); L(f.Dirty + ""); var g = new Field<(int, string)>((1, "a")); L(g.Dirty + ""); g.Value = (1, "a"); L(g.Dirty + "");
        """)]
    [InlineData("base", """
        var x = new Dec(); L(x.Seen + "" + (x.Seen == 0) + x.Name); x.Set(2.5m); L(x.Name); L(new DecN().Name + new DecN().Seen);
        """)]
    [InlineData("tup", """
        var u = new Tup<int>(); L(u.Range + "" + u.X + u.Opt + u.Kv); L(new Tup<bool>().Range.Min + "" + new Tup<Pt>().Opt);
        """)]
    [InlineData("boxed", """
        var e = new Env<int> { Value = 5 }; L(e.Data + "" + e.All[0] + (int)e.Data! + e.Formats); L(new Env<string> { Value = "s" }.Formats + "" + new Env<decimal> { Value = 1.50m }.Data); L(JsonSerializer.Serialize(new Env<decimal> { Value = 1.50m }));
        """)]
    [InlineData("says", """
        L(Say.S(5) + Say.S("a") + Say.S(2.5m) + Say.Cmp(1, 2) + Say.Cmp("b", "a") + Say.Name(Co.Green));
        """)]
    [InlineData("items", """
        L(Say.Items(new List<int> { 1, 2 }) + Say.Items(5) + Say.Items("ab") + Say.Each(new[] { 1.50m }) + Say.Each((List<int>?)null) + Say.Each(5));
        """)]
    [InlineData("logs", """
        L(new Svc().N + "");
        """)]
    public void Fixed23_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Fixed23Types, body);

    // Each alone in its library: another type in it could make the app read the library's source, which hides a wrong record.
    [Theory]
    [InlineData("latest", "public class Latest<T> { private T? _value; public T? Value => _value; public void Push(T v) => _value = v; }", """
        L((new Latest<int>().Value == 0) + "" + (new Latest<int>().Value + 1) + new Latest<bool>().Value + new Latest<decimal>().Value); var l = new Latest<int>(); l.Push(4); L(l.Value + "");
        """)]
    [InlineData("range", "public class Range<T> { private T _lo = default!; private T _hi = default!; public T Lo => _lo; public T Hi => _hi; }", """
        L($"[{new Range<int>().Lo}]" + new Range<bool>().Hi);
        """)]
    [InlineData("hist", "public class Hist<T> { private T? _prev; public T? Current { get; set; } public T? Previous => _prev; }", """
        L(JsonSerializer.Serialize(new Hist<int> { Current = 5 }) + JsonSerializer.Serialize(new Hist<string>()));
        """)]
    public void A_librarys_generic_class_alone_runs_as_in_dotnet(string name, string types, string body) => SameElsewhere(name, types, body);

    private const string Fixed24Types = """
        public class Row { public string Name { get; set; } = ""; public int? Price { get; set; } }
        public class Ranked(int n) : IComparable<Ranked> { public int N => n; public int CompareTo(Ranked? o) => 10 / n > 10 / o!.N ? 1 : -1; }
        public static class Loads
        {
            public static int Load(string s) { try { return int.Parse(s); } catch (Exception e) { throw new Exception(e.Message); } }
            public static int Loads2(string s) { try { return int.Parse(s); } catch (Exception e) { throw new Exception(e.Message, e); } }
            public static string Kind(Action a) { try { a(); } catch (ArgumentException e) { return "arg " + e.Message; } catch (FormatException) { return "format"; } catch (InvalidOperationException e) { return "invalid " + e.Message + "/" + e.InnerException?.GetType().Name + "/" + e.InnerException?.Message; } catch (System.Net.Http.HttpRequestException) { return "http"; } catch (Exception e) { return e.GetType().Name + (e is DivideByZeroException) + e.Message + e.InnerException?.GetType().Name; } return "-"; }
        }
        """;

    [Theory]
    [InlineData("rethrown", """
        L(Loads.Kind(() => Loads.Load("x"))); L(Loads.Kind(() => Loads.Loads2("x")));
        """)]
    [InlineData("said", """
        foreach (var m in new[] { "Failed to fetch orders", "Value cannot be null or empty", "Collection was modified by someone", "Attempted to divide by zero.", "HTTP 500", "x (Parameter 'n')" }) L(Loads.Kind(() => throw new Exception(m)));
        """)]
    [InlineData("sort", """
        var rows = new List<Row> { new() { Price = 2 }, new(), new() { Price = 1 } }; L(Loads.Kind(() => rows.Sort((a, b) => a.Price!.Value.CompareTo(b.Price!.Value))));
        L(Loads.Kind(() => new List<Ranked> { new(1), new(0), new(2) }.Sort())); var all = rows.ToArray(); L(Loads.Kind(() => Array.Sort(all, (a, b) => throw new FormatException("mine"))));
        L(Loads.Kind(() => Enumerable.Range(0, 40).ToList().Sort((a, b) => -1)));
        """)]
    [InlineData("search", """
        var l = new List<int> { 1, 2, 3 }; L(Loads.Kind(() => l.BinarySearch(2, Comparer<int>.Create((a, b) => throw new FormatException("x"))))); L(l.BinarySearch(2) + "" + l.BinarySearch(9));
        """)]
    [InlineData("format", """
        L(Loads.Kind(() => Convert.FromHexString("abc"))); L(Loads.Kind(() => Convert.FromHexString("zz"))); L(Loads.Kind(() => Guid.Empty.ToString("Q")));
        """)]
    [InlineData("currency", """
        var inv = CultureInfo.InvariantCulture; decimal? n = null; L(5m.ToString("C", inv) + 5.ToString("C0", inv) + (-2.5).ToString("C1", inv) + n?.ToString("C", inv) + 7L.ToString("C", inv));
        """)]
    public void Fixed24_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Fixed24Types, body);

    private const string Fixed25Types = """
        public class ApiEx : System.Net.Http.HttpRequestException { public ApiEx(string m, System.Net.HttpStatusCode c) : base(m, null, c) { } }
        public static class H { public static string T(Func<object?> a) { try { return "ok" + a(); } catch (Exception e) { return e.GetType().Name + "|" + e.Message + "|" + e.InnerException?.GetType().Name; } } }
        public static class Conf { public static int Max { get; set; } = 5; public static readonly List<int> Nums = [1, 2]; public static int Next() => 3; }
        public class Ok1 { static readonly int _m; static Ok1() { _m = Math.Max(Conf.Nums.Count, 1); } public int V = 1; }
        public class Ok2 { static readonly Dictionary<string, int> D = new(); static Ok2() { D["a"] = 1; Fill(); } static void Fill() { D.Add("b", 2); } public static int N => D.Count; public int V => D["b"]; }
        public class Ok3 { static Ok3() { } public static readonly List<Ok3> All = new(); public string N; public Ok3(string n) { N = n; All.Add(this); } }
        """;

    [Theory]
    [InlineData("http", """
        foreach (var e in new[] { new System.Net.Http.HttpRequestException("h", null, System.Net.HttpStatusCode.NotFound), new System.Net.Http.HttpRequestException("h"), new System.Net.Http.HttpRequestException("HTTP 500"), new System.Net.Http.HttpRequestException(), new System.Net.Http.HttpRequestException("w", new FormatException("in")), new ApiEx("api", System.Net.HttpStatusCode.Conflict) }) L(e.Message + (int?)e.StatusCode + e.StatusCode + e.InnerException?.Message);
        try { throw new System.Net.Http.HttpRequestException("x", null, System.Net.HttpStatusCode.NotFound); } catch (System.Net.Http.HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound) { L("404"); }
        """)]
    [InlineData("order", """
        var c = Comparer<string>.Create((a, b) => throw new FormatException("x")); var l = new List<string> { "b", "a", "c" };
        L(H.T(() => l.OrderBy(x => x, c).ToList())); L(H.T(() => l.OrderBy(x => x, c).ElementAt(1))); L(H.T(() => l.OrderBy(x => x, c).Skip(1).ToList())); L(H.T(() => l.OrderBy(x => x, c).First())); L(H.T(() => l.OrderBy(x => x, c).Take(2).ToList())); L(H.T(() => l.OrderBy(x => 1).ThenBy(x => x, c).ToArray())); L(H.T(() => string.Join(",", l.Order(c))));
        L(l.OrderBy(x => x).ElementAt(1) + l.OrderByDescending(x => x).First() + string.Join(",", l.OrderBy(x => x).Skip(1)) + string.Join(",", l.OrderBy(x => x).Take(2)) + l.Order().First(x => x != "a"));
        """)]
    [InlineData("ok1", """
        L(new Ok1().V + "");
        """)]
    [InlineData("ok2", """
        L(Ok2.N + "" + new Ok2().V);
        """)]
    [InlineData("ok3", """
        new Ok3("a"); new Ok3("b"); L(Ok3.All.Count + "");
        """)]
    public void Fixed25_run_as_in_dotnet(string name, string body) => SameElsewhere(name, Fixed25Types, body);
}
