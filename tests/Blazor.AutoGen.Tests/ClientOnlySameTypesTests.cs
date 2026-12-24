using Xunit;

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
}
