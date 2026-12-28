using Jint;
using Microsoft.CodeAnalysis;
using Xunit;
using static Blazor.AutoGen.Tests.GeneratorTests;
using static Blazor.AutoGen.Tests.ClientOnlyTests;

namespace Blazor.AutoGen.Tests;

/// <summary>
/// C# snippets run by .NET and as the script made of them, whose texts must be the same: what audits found to differ, each case
/// with what's next to it. L writes a line, M one of a function's result or its exception's message.
/// </summary>
public sealed partial class ClientOnlySameTests
{
    private const string Head = "using System.IO; using System.Linq; using System.Text; using System.Text.Json; using System.Text.Json.Serialization; using System.Globalization; using System.Threading; using System.Collections.Immutable;\n";

    private static string Class(string body) => body.Contains("static string Run()") || body.Contains("static async Task<string> Run()") ? "[ClientOnly] public static partial class C {\n" + body + "\n}" : """
        [ClientOnly]
        public static partial class C
        {
            public static RUNS Run()
            {
                var o = new StringBuilder();
                void L(string s) => o.Append(s).Append((char)10);
                void M(Func<string> f) { try { L(f()); } catch (Exception e) { L("!" + e.Message); } }

        """.Replace("RUNS", body.Contains("await ") ? "async Task<string>" : "string") + body + "\nreturn o.ToString(); } }";

    private static string Same(string name, string types, string body, bool checks = false)
    {
        // (Some messages and rules are .NET 9's and 10's: the script gives .NET 10's.)
        if (Environment.Version.Major < 10) return name;
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture; // (node's Intl has no numbers here: see InNode)
        try
        {
            var (js, output) = Run(Head + types + "\n" + Class(body), checks: checks);
            return SameAsDotnet(js, output, "C", jint: false);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }

    // A project with <CheckForOverflowUnderflow>: integers that overflow throw, in the methods and in data types' own code.
    [Theory]
    [InlineData("int", "int a = int.MaxValue; M(() => \"\" + (a + 1)); M(() => \"\" + a * 2); M(() => \"\" + -(a - a - a - 1)); M(() => { a++; return \"no\"; }); L(\"\" + a + unchecked(a + 1));")]
    [InlineData("long", "long a = long.MaxValue; M(() => \"\" + (a + 1)); M(() => { a *= 2; return \"no\"; }); ulong u = 0; M(() => { u--; return \"no\"; }); L(\"\" + a + u);")]
    [InlineData("casts", "double d = 1e10; M(() => \"\" + (int)d); int i = 300; M(() => \"\" + (byte)i); M(() => \"\" + (uint)-i); d = double.NaN; M(() => \"\" + (int)d); L(\"\" + (byte)200 + unchecked((byte)i));")]
    [InlineData("small", "byte b = 255; M(() => { b++; return \"no\"; }); short s = short.MinValue; M(() => { s -= 1; return \"no\"; }); L(\"\" + b + s);")]
    [InlineData("types", "var t = new Tot { N = int.MaxValue }; M(() => \"\" + t.Next()); L(\"\" + t.N);")]
    public void A_project_that_checks_overflow_runs_as_in_dotnet(string name, string body) =>
        Same(name, "public class Tot { public int N { get; set; } public int Next() => N + 1; }", body, checks: true);

    // Data types' own code, conversions, structs, equality and collections.
    private const string Data_and_collectionsTypes = """
        public struct P { public int X { get; set; } public int Next() => ++X; }
        public class Counter { private int Count { get; set; } = 3; public int Next() => ++Count; public int Peek() => Count; }
        public class Acc { private decimal Balance { get; set; } = 100m; public void Deposit(decimal d) => Balance += d; public decimal Get() => Balance; }
        public record Rr(string N) { private int Hid { get; set; } = 3; public Rr Bump() { var c = this with { }; c.Hid++; return c; } }
        public class A { public virtual string D() => "A"; public virtual int P => 1; }
        public class B : A { public override string D() => "B/" + base.D(); public override int P => base.P + 1; }
        public class B2 : B { public override string D() => "B2/" + base.D(); }
        public class Row { public (long, double) T { get; set; } }
        public record Eur(decimal A) { public static implicit operator Eur(decimal d) => new(d); public static implicit operator decimal(Eur e) => e.A; }
        public class Wi { public int V { get; set; } public static implicit operator int(Wi i) => i.V; public static implicit operator string(Wi i) => "str:" + i.V; public override string ToString() => "W!"; }
        public class Mny { public decimal V { get; set; } public static implicit operator decimal(Mny i) => i.V; public override string ToString() => V + " EUR"; }
        public struct S { public int X { get; set; } public void Inc() => X++; public int Get() => X; }
        public class Holder { public S S { get; set; } public S? N { get; set; } }
        public record Pv { public Pv(int a, int b) { A = a; B = b; } public int A { get; } private int B { get; } public int S => A + B; }
        public struct Mo { public int A { get; set; } public string? B { get; set; } }
        public record struct Rs(int A, string B);
        public record Pt(int X, int Y); public enum Co { Red, Blue }
        public class Loc { public Pt? P { get; set; } public Co? C { get; set; } }
        public interface IHas { int Id { get; } string Hi() => "hi " + Id; }
        public class H1 : IHas { public int Id { get; set; } = 4; } public class H2 : IHas { public int Id => 9; public string Hi() => "own"; }
        public record G<T>(T V, G<List<T>>? N);
        public record Zm(decimal V) { public static Zm Zero => new(0); public static Zm Of(int i) => new(i); }
        """;

    [Theory]
    [InlineData("1-private", """
        var c = new Counter(); var a = new Acc();
        L("" + (c.Next() + "," + c.Next() + "," + c.Peek()));
        a.Deposit(5); L("" + (a.Get()));
        var r = new Rr("a"); L("" + (r == r.Bump())); L("" + (r == new Rr("a")));
        """)]
    [InlineData("2-base", """
        L("" + (new B().D() + new B2().D() + new B2().P));
        """)]
    [InlineData("3-tuple", """
        (string N, decimal P) best = ("", 0); foreach (var x in new[] { ("a", 3), ("b", 5) }) if (x.Item2 > best.P) best = x; L("" + (best.P + 1));
        var ii = (1, 2); (long, double) u = ii; L("" + (u.Item1 + 1L)); var l = new List<(long, double)>(); l.Add(ii); L("" + (l[0].Item1 + 5L)); var row = new Row { T = ii }; L("" + (row.T.Item1 + 3L)); (int?, long?) n = ii; L("" + (n.Item2 + 1L)); L("" + (((long, double))ii)); ((int, long), string) nest = ((1, 2), "x"); var plain = ((1, 2), "x"); nest = plain; L("" + (nest.Item1.Item2 + 1L));
        (Eur, int) eu = (1.5m, 2); var de = (2.5m, 3); eu = de; L("" + (eu.Item1.A)); (long, int)? nn = ii; L("" + (nn!.Value.Item1 + 1L)); Func<(long, long)> f = () => ii; L("" + (f().Item1 + 1L)); var cond = c() ? ii : (3, 4); (long, long) cc = c() ? ii : (3, 4); L("" + (cc.Item1 + 1L)); static bool c() => true;
        """)]
    [InlineData("4-compound", """
        Eur e = 2.5m; e += 1m; L("" + (e.A)); L("" + (e)); var d = new Dictionary<string, Eur> { ["a"] = 1m }; d["a"] += 1m; L("" + (d["a"])); var arr = new Eur[] { 3m }; arr[0] *= 2; L("" + (arr[0]));
        """)]
    [InlineData("5-conv-num", """
        long x = new Wi { V = 5 }; L("" + (x + 1)); decimal m = new Wi { V = 6 }; L("" + (m + 1)); long lg = 1; lg += new Wi { V = 2 }; L("" + (lg)); double dd = new Mny { V = 1.5m } is { } q ? (double)(decimal)q : 0; L("" + (dd)); L("" + ((long)new Wi { V = 7 } + 1L));
        """)]
    [InlineData("6-struct", """
        var li = new List<S> { new S { X = 1 } }; li[0].Inc(); L("" + (li[0].X)); var di = new Dictionary<int, S> { [1] = new S { X = 1 } }; di[1].Inc(); L("" + (di[1].X)); var h = new Holder { S = new S { X = 1 }, N = new S { X = 1 } }; h.S.Inc(); L("" + (h.S.X)); h.N.Value.Inc(); L("" + (h.N.Value.X)); foreach (var kv in di) kv.Value.Inc(); L("" + (di[1].X));
        var ar = new[] { new S { X = 1 } }; ar[0].Inc(); L("" + (ar[0].X)); var s = new S { X = 1 }; s.Inc(); L("" + (s.X)); var t = (s, 1); t.s.Inc(); L("" + (t.s.X + "," + s.X)); var an = new { s }; an.s.Inc(); L("" + (an.s.X));
        """)]
    [InlineData("7-peek", """
        var s = new Stack<S>(); s.Push(new S { X = 1 }); var z = s.Peek(); z.X = 9; L("" + (s.Peek().X)); s.TryPeek(out var y); y.X = 7; L("" + (s.Peek().X)); var a = s.ToArray(); a[0].X = 5; L("" + (s.Peek().X)); var src = new[] { new S { X = 1 } }; var qq = new Queue<S>(src); src[0].X = 8; L("" + (qq.Peek().X));
        """)]
    [InlineData("8-private-eq", """
        L("" + (new Pv(1, 2) == new Pv(1, 3))); L("" + (new[] { new Pv(1, 2), new Pv(1, 3) }.Distinct().Count())); L("" + (new Pv(1, 2).Equals(new Pv(1, 2))));
        """)]
    [InlineData("9-contains", """
        var ws = new[] { "cat" }; IEnumerable<string> en = new HashSet<string>(ws, StringComparer.OrdinalIgnoreCase); L("" + (en.Contains("CAT"))); IEnumerable<string> k = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1 }.Keys; L("" + (k.Contains("A"))); L("" + (en.Contains("CAT", StringComparer.Ordinal))); L("" + (new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 1 }.Keys.Contains("A")));
        """)]
    [InlineData("10-kana", """
        foreach (var c in new[] { StringComparison.CurrentCultureIgnoreCase }) { L("" + ("アイウ".Contains("あ", StringComparison.CurrentCultureIgnoreCase))); L("" + ("Ａ".Equals("A", StringComparison.CurrentCultureIgnoreCase))); L("" + ("Ａ".Equals("ａ", StringComparison.CurrentCultureIgnoreCase))); L("" + ("アイウ".IndexOf("イ", StringComparison.InvariantCultureIgnoreCase))); L("" + ("アイウ".StartsWith("あ", StringComparison.CurrentCultureIgnoreCase))); L("" + (string.Join(",", new[] { "ア", "あ", "ｱ", "Ａ", "A", "a", "ａ", "ﬁ", "fi", "²", "2" }.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)))); L("" + ("ﬁ".Equals("fi", StringComparison.CurrentCultureIgnoreCase))); L("" + ("²".Equals("2", StringComparison.CurrentCultureIgnoreCase))); }
        """)]
    [InlineData("11-append", """
        var sb = new StringBuilder(); sb.Append(new Mny { V = 5.5m }); sb.Insert(0, new Mny { V = 1.5m }); L("" + (sb.ToString())); L("" + (new Wi { V = 1 } + "z"));
        """)]
    [InlineData("13-queue", """
        var q = new Queue<int>(new[] { 1, 2 }); M(() => { foreach (var x in q) q.Enqueue(x); return "no"; }); var s = new Stack<int>(new[] { 1, 2 }); M(() => { foreach (var x in s) s.Push(x); return "no"; }); var l = new List<int> { 1, 2, 3 }; M(() => { l.AddRange(l.Where(x => x > 1)); return "no"; }); L("" + (l.Count)); l.AddRange(l); L("" + (l.Count));
        """)]
    [InlineData("15-struct-lib", """
        L("" + (new Mo { A = 1 }.Equals(new Mo { A = 1 }))); L("" + (new[] { new Mo { A = 1 }, new Mo { A = 1 }, new Mo { A = 2 } }.Distinct().Count())); L("" + (new Rs(1, "a") == new Rs(1, "a"))); L("" + (new Rs(1, "a"))); L("" + (new Dictionary<Rs, int> { [new Rs(1, "a")] = 5 }[new Rs(1, "a")])); L("" + (new List<Mo> { new Mo { A = 3 } }.Contains(new Mo { A = 3 })));
        """)]
    [InlineData("16-cond", """
        var x = new Loc { P = new Pt(1, 2), C = Co.Blue }; var n = new Loc(); L("" + (x.P?.ToString() + "|" + n.P?.ToString() + "|" + x.P?.Equals(new Pt(1, 2)) + "|" + n.P?.Equals(new Pt(1, 2)) + "|" + x.C?.ToString() + "|" + n.C?.ToString()));
        """)]
    [InlineData("17-iface", """
        foreach (IHas ih in new IHas[] { new H1(), new H2() }) { L("" + (ih.Id)); }
        """)]
    [InlineData("17b-default", """
        foreach (IHas ih in new IHas[] { new H1(), new H2() }) { L("" + (ih.Hi())); }
        """)]
    [InlineData("17c-static", """
        L("" + (Zm.Zero.V + 1)); L("" + (Zm.Of(3).V));
        """)]
    [InlineData("loopvar", """
        var l = new List<P> { new P { X = 1 } }; foreach (var q in l) L("" + q.Next() + q.Next() + q.X); L("" + l[0].X);
        foreach (var q in new[] { new P() }) { var c = q; L("" + q.Next() + c.X); Func<int> f = () => q.Next(); L("" + f() + f() + q.X); }
        foreach (var (k, v) in new Dictionary<int, P> { [1] = new P() }) L("" + v.Next() + v.Next() + k);
        foreach (var kv in new Dictionary<int, P> { [1] = new P() }) L("" + kv.Value.Next() + kv.Value.Next());
        foreach (var (a, b) in new List<(P, int)> { (new P(), 2) }) L("" + a.Next() + a.Next() + b);
        foreach (var q in l.Where(x => x.X > 0)) L("" + q.Next() + q.Next()); L("" + l[0].X);
        foreach (var g in l.GroupBy(x => x.X)) foreach (var q in g) L("" + q.Next() + q.Next()); L("" + l[0].X);
        """)]
    public void Data_and_collections_run_as_in_dotnet(string name, string body) => Same(name, Data_and_collectionsTypes, body);

    // out and ref, patterns, deconstruction, exceptions, numbers, dates and their formats.
    private const string Language_numbers_and_datesTypes = """
        public interface IShape { double Area(); string Name { get; } }
        public struct Sq : IShape { public double S { get; set; } public double Area() => S * S; public string Name => "sq"; }
        public class Ci : IShape { public double R { get; set; } public double Area() => R; public string Name => "ci"; }
        public class Nd { public int V { get; set; } public Nd? Next { get; set; } }
        public class Hb { public string W() => "base"; } public class Hd : Hb { public new string W() => "new"; }
        public record Rq(int A);
        public record Tk(string Name, DateTime Due = default, TimeSpan T = default) { public bool HasDue => Due != default; }
        public class Li { public int N { get; set; } public decimal P { get; set; } } public class Li2 : Li { public int Z { get; set; } }
        public record Rb(int X) { public Rb? N { get; init; } } public record Rd(int X, string Y) : Rb(X); public record Re(int X, string Y, int Z) : Rd(X, Y);
        public class A { public virtual string D() => "A"; } public class B : A { public override string ToString() => "I am B"; }
        public class Bag : IEnumerable<int> { public int N { get; set; } public IEnumerator<int> GetEnumerator() { for (var i = 0; i < N; i++) yield return i; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator(); }
        public class Sd { public SortedDictionary<string, int> D { get; set; } = new(); }
        """;

    [Theory]
    [InlineData("2-out", """
        bool P(string s, out int n) => int.TryParse(s, out n); P("5", out var z); L("" + z); void E(ref int n) { int.TryParse("8", out n); } var y = 1; E(ref y); L("" + y);
        bool G(Dictionary<string, int> d, string k, out int v) { if (d.TryGetValue(k, out v)) return true; v = -1; return false; } G(new() { ["a"] = 4 }, "a", out var q); L("" + q); G(new(), "a", out q); L("" + q);
        """)]
    [InlineData("4-box", """
        IShape s = new Sq { S = 3 }; L("" + s.Area()); var l = new List<IShape> { new Sq { S = 2 }, new Ci { R = 7 } }; L("" + l.Sum(x => x.Area())); foreach (var x in l) L(x.Name + "|" + x.Area()); var c = (IShape)new Sq { S = 5 }; L("" + c.Area()); double F(IShape i) => i.Area(); L("" + F(new Sq { S = 4 }));
        """)]
    [InlineData("7-default", """
        string F(DateTime w = default, TimeSpan t = default, DateOnly d = default) => w.Year + "|" + t.TotalHours + "|" + d.Year; L(F()); L("" + new Tk("a").HasDue); L("" + new Tk("a", new DateTime(2024, 1, 1)).HasDue); L(new Tk("a").Due.ToString("d", CultureInfo.InvariantCulture));
        """)]
    [InlineData("13-decon", """
        var a = new[] { 0, 0, 0 }; var i = 0; (i, a[i]) = (2, 9); L(string.Join(",", a) + "|" + i);
        Nd? cur = new Nd { V = 1, Next = new Nd { V = 2, Next = new Nd { V = 3 } } }; Nd? prev = null; while (cur != null) (prev, cur, cur.Next) = (cur, cur.Next, prev); for (var n = prev; n != null; n = n.Next) L("" + n.V);
        var f = new List<int> { 1, 2, 3 }; (f[0], f[2]) = (f[2], f[0]); L(string.Join(",", f)); var m = new Dictionary<string, int>(); var k = "a"; (k, m[k]) = ("b", 5); L(k + string.Join(",", m.Select(p => p.Key + p.Value)));
        """)]
    [InlineData("15-filter", """
        string R(string? s) { try { throw new InvalidOperationException("x"); } catch (InvalidOperationException) when (s!.Length > 1) { return "f"; } catch (Exception e) { return "o" + e.Message; } } L(R(null)); L(R("ab"));
        """)]
    [InlineData("11-exc", """
        try { throw new System.IO.DirectoryNotFoundException("d"); } catch (System.IO.IOException e) { L("io " + e.Message); } try { throw new System.IO.EndOfStreamException("d"); } catch (System.IO.IOException e) { L("io " + e.Message); } try { throw new CultureNotFoundException("d"); } catch (ArgumentException e) { L("arg " + e.Message); }
        """)]
    [InlineData("16-switch", """
        var x = 1; bool Set() { x = 5; return false; } L(x switch { 1 when Set() => "a", 5 => "b", 1 => "c", _ => "d" });
        """)]
    [InlineData("17-iter", """
        IEnumerable<double> It(Sq q) { for (var i = 0; i < 2; i++) { q.S = q.S + 1; yield return q.S; } } var e = It(new Sq { S = 1 }); L(string.Join(",", e)); L(string.Join(",", e));
        """)]
    [InlineData("A3-offset", """
        var d = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc); L("" + ((DateTimeOffset)d).ToUnixTimeSeconds()); L("" + ((DateTimeOffset)d).Offset); DateTime? n = d; L("" + ((DateTimeOffset?)n)!.Value.UtcTicks); L("" + ((DateTimeOffset)d == (DateTimeOffset)d.AddDays(1))); L("" + ((DateTimeOffset)d.AddDays(1) > (DateTimeOffset)d));
        """)]
    [InlineData("A6-zero", """
        var ds = new[] { 0m, 0.00m, 5m, -5m, 100m, 3m, 67449174.76m, 4294967295m, 4294967296m, 0.0000000000000001m, 1m / 3, -100m / 3, 0.0000000000000000000000000001m, 19.99m }; foreach (var a in ds) foreach (var b in ds) { M(() => "" + a * b); M(() => "" + a / b); M(() => "" + (double)(a * b)); } L("" + Math.Round(ds[0] * (ds[4] / ds[5]), 2));
        """)]
    [InlineData("A8-ends", """
        var inv = CultureInfo.InvariantCulture;
        foreach (var x in new[] { DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new DateTimeOffset(1, 1, 1, 0, 0, 0, TimeSpan.FromHours(-5)), new DateTimeOffset(9999, 12, 31, 23, 0, 0, TimeSpan.FromHours(9)), new DateTimeOffset(2026, 7, 1, 1, 2, 3, TimeSpan.FromMinutes(-210)) })
        {
            foreach (var h in new[] { -14.0, -5, -0.5, 0, 0.5, 5.75, 14 }) { var of = TimeSpan.FromHours(h); M(() => x.ToOffset(of).ToString("O", inv)); M(() => new DateTimeOffset(x.DateTime, of).ToString("O", inv)); M(() => x.AddHours(h).ToString("O", inv)); M(() => x.Add(of).UtcTicks + ""); M(() => x.AddDays(h).ToString("O", inv)); M(() => x.AddMonths((int)h).ToString("O", inv)); M(() => x.AddYears((int)h).ToString("O", inv)); }
            M(() => x.ToUniversalTime().ToString("O", inv)); M(() => x.UtcDateTime.ToString("O", inv)); M(() => x.Date.ToString("O", inv)); M(() => x.TimeOfDay.ToString()); M(() => JsonSerializer.Serialize(x)); M(() => JsonSerializer.Deserialize<DateTimeOffset>(JsonSerializer.Serialize(x)) == x ? "same" : "other"); M(() => x.ToUnixTimeMilliseconds() + ""); M(() => x.GetHashCode() == x.ToUniversalTime().GetHashCode() ? "h" : "n");
        }
        """)]
    [InlineData("A7-range", """
        M(() => TimeOnly.FromTimeSpan(TimeSpan.FromHours(26)).ToString("HH:mm")); M(() => TimeOnly.FromTimeSpan(TimeSpan.FromHours(-1)).ToString("HH:mm")); M(() => new TimeOnly(-1L).ToString("HH:mm")); M(() => { var x = DateTimeOffset.FromUnixTimeSeconds(1700000000000); return "no"; }); M(() => { var x = DateTimeOffset.FromUnixTimeMilliseconds(long.MaxValue); return "no"; }); var of = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero); M(() => { of.ToOffset(TimeSpan.FromHours(20)); return "no"; }); M(() => { of.ToOffset(TimeSpan.FromSeconds(20)); return "no"; }); M(() => { new DateTimeOffset(9999, 12, 31, 20, 0, 0, TimeSpan.FromHours(-2)).AddHours(3); return "no"; });
        """)]
    [InlineData("A8-exact", """
        M(() => DateTime.ParseExact("0:30 AM", "h:mm tt", CultureInfo.InvariantCulture).ToString("HH:mm")); L("" + TimeOnly.TryParseExact("2024-03-05T13:04:09Z", "yyyy-MM-ddTHH:mm:ssK", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)); L("" + DateOnly.TryParseExact("2024-03-05T13:04:09Z", "yyyy-MM-ddTHH:mm:ssK", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)); L("" + DateOnly.TryParseExact("13:04", "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)); L("" + DateTime.TryParseExact("2024-3-5", "yyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
        """)]
    [InlineData("A9-conv", """
        foreach (var x in new[] { 3.2857142857142855E-09, 1.1e-9, 7.7e-10, 1e23, 1e22 }) L("" + (decimal)x); foreach (var x in new[] { 0.00000000000000934171756m, 0.0000000000000000000000012m, 1.234567890123456789012345m }) L(((double)x).ToString("R")); var m2 = -2m; var z = 0m; L("" + (1 / (double)(m2 * z))); L("" + (1 / (double)(z / m2)));
        """)]
    [InlineData("A11-g", """
        L(1e20.ToString("g", CultureInfo.InvariantCulture)); L(1.5e-7f.ToString("g", CultureInfo.InvariantCulture)); L(1e20.ToString("G", CultureInfo.InvariantCulture));
        """)]
    [InlineData("A15-types", """
        M(() => { try { new TimeSpan(int.MaxValue, 0, 0, 0); } catch (ArgumentOutOfRangeException) { return "aoor"; } catch (OverflowException) { return "ov"; } return "no"; }); M(() => { try { new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.FromHours(15)); } catch (ArgumentOutOfRangeException) { return "aoor"; } catch (ArgumentException) { return "arg"; } return "no"; }); M(() => Math.Round(1.5m, 30) + ""); M(() => DateTime.MaxValue.AddYears(20000).Year + ""); M(() => (DateTime.MaxValue + TimeSpan.FromDays(1)).Year + "");
        """)]
    [InlineData("D-text", """
        var l = new Li { N = 1 }; L("" + l); L(l.ToString()!); L($"{new Li2()}"); Li b = new Li2(); L("" + b);
        """)]
    [InlineData("D-slice", """
        var a = new[] { 1, 2, 3 }; L(a is [1, .. var rest] ? "" + rest.Length : "no");
        """)]
    [InlineData("D-B", """
        L(5.ToString("B8")); L(17.ToString("b")); L(1234.5.ToString("G3", CultureInfo.InvariantCulture)); L(0.1.ToString("G17", CultureInfo.InvariantCulture)); L(1234567.ToString("G5", CultureInfo.InvariantCulture)); L(12.345m.ToString("G3", CultureInfo.InvariantCulture)); L((-5).ToString("B")); L(5L.ToString("B8")); L((-5L).ToString("b")); foreach (var x in new[] { 0, -0.0, 1, 9.995, 0.0001234, 0.00001234, 123456.789, 1e20, -5.5e-7, double.NaN, double.NegativeInfinity, 100, 99.99 }) L(x.ToString("G3", CultureInfo.InvariantCulture) + x.ToString("g1") + x.ToString("G17") + x.ToString("G20")); foreach (var x in new[] { 0m, 0.00m, 1.20m, 12345.6m, 0.00001m, -99.95m }) L(x.ToString("G3") + x.ToString("g2") + x.ToString("G29"));
        """)]
    [InlineData("D-slice2", """
        var l = new[] { 1, 2, 3, 4 }; L(l is [_, .. var m, 4] all ? m.Length + "" + all.Length + m[0] : "no"); L("hello" is ['h', .. var r, 'o'] ? r : "no"); L(l is [.. var e0, 9] ? "y" : "n"); L(l switch { [] => "none", [var one] => "" + one, [var f, .. var rest] => f + "+" + rest.Length, _ => "?" });
        """)]
    [InlineData("D-text2", """
        var ls = new List<Li> { new Li(), new Li2() }; foreach (var x in ls) L("" + x); L(string.Join(",", ls)); A a = new B(); L("" + a);
        """)]
    [InlineData("A5-parse12", """
        foreach (var (s, f) in new[] { ("12:30", "h:mm"), ("12:30 AM", "h:mm tt"), ("12:30 PM", "h:mm tt"), ("0:30", "h:mm"), ("0:30 PM", "h:mm tt"), ("13:30", "h:mm"), ("02024", "yyyyy"), ("2024", "yyy") }) L(s + (DateTime.TryParseExact(s, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("HH:mm yyyy") : "no").Replace(DateTime.Now.Year.ToString(), "Y"));
        foreach (var f in new[] { "r", "R", "o", "O", "t", "T", "HH:mm", "yyyy", "HH:mm yyyy", "dddd HH:mm" }) foreach (var s in new[] { "13:04", "13:04:09", "13:04:09.0000000", "Tue, 05 Mar 2024 13:04:09 GMT", "2024", "13:04 2024", "Monday 13:04" }) M(() => f + TimeOnly.ParseExact(s, f, CultureInfo.InvariantCulture).ToString("HH:mm:ss"));
        foreach (var f in new[] { "r", "R", "o", "O", "d", "D", "m", "M", "y", "Y", "yyyy-MM-dd HH:mm", "yyyy-MM-ddK" }) foreach (var s in new[] { "2024-03-05", "2024-03-05 13:04", "Tue, 05 Mar 2024", "03/05/2024", "Tuesday, 05 March 2024", "March 05", "2024 March", "2024-03-05Z", "2024-03-05+01:00" }) M(() => f + DateOnly.ParseExact(s, f, CultureInfo.InvariantCulture).ToString("MM-dd"));
        """)]
    [InlineData("D-text3", """
        Rb r = new Rd(1, "y") { N = new Re(2, "z", 3) { N = new Rb(4) } }; L("" + r); Rd d = new Re(5, "q", 6); L("" + d); L("" + new Rb(1)); L(r.ToString()); L(r?.ToString() ?? "n"); L("" + (r with { N = null })); L("" + new { A = r, B = (r, 1) });
        """)]
    [InlineData("datemsg", """
        string T(Func<string> f) { try { return f(); } catch (FormatException e) { return "F:" + e.Message; } catch (ArgumentOutOfRangeException e) { return "R:" + e.Message; } catch (OverflowException e) { return "O:" + e.Message; } }
        var i = CultureInfo.InvariantCulture; var n = -1; var z = 0.0;
        L(T(() => TimeOnly.ParseExact("MAR 5", "MMM d", i).ToString("o"))); L(T(() => TimeOnly.ParseExact("05/03/2024 13:04", "dd/MM/yyyy HH:mm", i).ToString("o"))); L(T(() => DateOnly.ParseExact("MAR 5", "MMM d", i).ToString("MM-dd", i)));
        L("" + TimeOnly.TryParseExact("MAR 5", "MMM d", i, DateTimeStyles.None, out var t) + t.Ticks);
        L(T(() => DateTimeOffset.ParseExact("x", "U", i).ToString("o"))); L(T(() => DateTimeOffset.ParseExact("9999-12-31T23:59:59-05:00", "yyyy-MM-ddTHH:mm:sszzz", i).ToString("o")));
        L(T(() => DateOnly.FromDayNumber(n).ToString("o"))); L(T(() => DateOnly.FromDayNumber(3652059).ToString("o"))); L(T(() => DateOnly.FromDayNumber(5).ToString("o")));
        L(T(() => (TimeSpan.Zero / z).ToString())); L(T(() => (TimeSpan.Zero * double.PositiveInfinity).ToString())); L(T(() => (TimeSpan.FromHours(3) / 2.0).ToString())); L(T(() => (TimeSpan.FromHours(3) * z).ToString()));
        L(T(() => new DateTime(2024, 1, 2).ToString("'open", i))); L(T(() => new DateTime(2024, 1, 2).ToString("\"open", i))); L(T(() => TimeSpan.FromHours(3).ToString("hh'open", i))); L(T(() => DateTime.ParseExact("open", "'open", i).ToString("o")));
        """)]
    public void Language_numbers_and_dates_run_as_in_dotnet(string name, string body) => Same(name, Language_numbers_and_datesTypes, body);

    // The class's own methods: overloads, partial and generic ones, defaults.
    private const string MethodsTypes = """
        public class Pq { public IReadOnlyList<int>? A { get; set; } public decimal P { get; set; } public DateTime At { get; set; } public ICollection<int>? C { get; set; } public IReadOnlyDictionary<string, decimal>? D { get; set; } }
        public class Cb : System.Text.Json.Serialization.IJsonOnDeserialized { public int V { get; set; } public void OnDeserialized() => V = 7; }
        public class Bs { public string W() => "base"; } public class Hd : Bs { public new string W() => "new"; }
        public record Rq(int A); public struct Sp { public int X { get; set; } }
        """;

    [Theory]
    [InlineData("overload", """
        static int F(int x) => 1; static int F(ref int x) { x++; return 2; } static int G(string s, out int n) { n = 4; return 1; } static int G(string s, int n) => 2;
        public static string Run() { var i = 5; return F(i) + "|" + F(ref i) + "|" + i + "|" + G("", out var q) + q + "|" + G("", 3); }
        """)]
    [InlineData("partial", """
        static partial void P(ref int x); static partial void P(ref int x) { x *= 2; } public static partial int Q(int x); public static partial int Q(int x) => x + 1; public static string Run() { var i = 4; P(ref i); return "" + i + Q(1); }
        """)]
    [InlineData("generic", """
        static bool Same<T>(T a, T b) where T : class => a == b; static bool Diff<T>(T a, T? b) where T : class => a != b && b != null;
        public static string Run() { var r = new Rq(1); return Same(r, new Rq(1)) + "|" + Same(r, r) + "|" + Diff(r, new Rq(1)) + "|" + Same<Rq>(r, null!) + Same<Rq>(null!, null!); }
        """)]
    [InlineData("generic-default", """
        static T G<T>(T x = default!) => x; public static string Run() => G<int>() + "|" + G<double>() + "|" + G<string>() + "|" + G<DateTime>().Year + "|" + G<int?>() + G<Sp>().X;
        """)]
    [InlineData("inparam", """
        static int I(in Sp s) => s.X; static int H(Sp s) { s.X = 9; return s.X; } public static string Run() { var s = new Sp { X = 2 }; return "" + I(in s) + I(s) + H(s) + s.X; }
        """)]
    public void Methods_run_as_in_dotnet(string name, string body) => Same(name, MethodsTypes, body);

    // A record's private property, a struct's and a record struct's members, a property's initial value: seen from the project that has
    // the types, and known to the one that uses them.
    [Theory]
    [InlineData("L(\"\" + (new Pv(1, 2) == new Pv(1, 3)) + (new Pv(1, 2) == new Pv(1, 2)) + new[] { new Pv(1, 2), new Pv(1, 3) }.Distinct().Count());")]
    [InlineData("L(\"\" + new Mo { A = 1 }.Equals(new Mo { A = 1 }) + (new Rs(1, \"a\") == new Rs(1, \"a\")) + new Rs(1, \"a\") + new Dictionary<Rs, int> { [new Rs(1, \"a\")] = 5 }[new Rs(1, \"a\")]);")]
    [InlineData("Loc? l = new Loc { P = new Pt(1, 2), C = Co.Blue }; L(l.P?.ToString() + l?.C?.ToString() + l!.P?.Equals(new Pt(1, 2)));")]
    public void Types_of_another_project_compare_as_in_dotnet(string body)
    {
        var (js, output) = Run(Head + Data_and_collectionsTypes + "\n" + Class(body));
        var expected = SameAsDotnet(js, output, "C", jint: false);
        Assert.Equal(expected, Call(Elsewhere(Head + Data_and_collectionsTypes, Head + Class(body)), "BlazorAutoGen['C'].Run()").AsString());
    }

    // Fields and captured parameters of another project's types, which this one can't see: its project recorded them.
    [Fact]
    public void Fields_of_another_project_are_set_and_compared()
    {
        const string types = """
            public class Kept(int n) { private readonly int _twice = n * 2; public int Open = 3; public int Sum => _twice + n + Open; }
            public record Rk(int A) { private int _h = 7; public int H => _h + A; }
            """;
        const string body = "var k = new Kept(5) { Open = 4 }; L(\"\" + k.Sum + new Kept(1).Open + new Rk(2).H + (new Rk(2) == new Rk(2)) + (new Rk(2) == new Rk(3)));";
        var (js, output) = Run(Head + types + "\n" + Class(body));
        var expected = SameAsDotnet(js, output, "C", jint: false);
        Assert.Equal(expected, Call(Elsewhere(Head + types, Head + Class(body)), "BlazorAutoGen['C'].Run()").AsString());
    }

    // What another project's default struct holds, and a class with nothing but public fields, whose initializers it records.
    [Fact]
    public void Default_structs_and_field_classes_of_another_project_are_made_as_dotnet_makes_them()
    {
        const string types = """
            public struct Z1(int k, DateTime at) { public int K => k; public int Y => at.Year; }
            public class Kq { public int F = 3; public string S() => "s"; }
            """;
        const string body = "L(\"\" + default(Z1).K + (new Z1[1])[0].Y + new Z1(4, new DateTime(2024, 1, 1)).K + new Kq().F);";
        var (js, output) = Run(Head + types + "\n" + Class(body));
        var expected = SameAsDotnet(js, output, "C", jint: false);
        Assert.Equal(expected, Call(Elsewhere(Head + types, Head + Class(body)), "BlazorAutoGen['C'].Run()").AsString());
    }

    // A listener that is a data type's method is removed by naming the method again, as in .NET.
    [Fact]
    public void A_data_types_method_is_removed_as_a_listener()
    {
        var (js, _) = Run(Head + "public class Kb { public int N; public void On(int x) { N += x; } public static void S(int x) { } }\n[ClientOnly] public static partial class C { public static int Run() { "
            + "var t = JsObject.Global(\"T\"); var k = new Kb(); var o = new Kb(); Action<int> a = k.On, b = k.On, c = o.On, d = Kb.S, e = Kb.S; return (int)t.Call<double>(\"same\", a, b, c, d, e); } }");
        js.Execute("globalThis.T = { same: (a, b, c, d, e) => (a === b ? 1 : 0) + (a !== c ? 2 : 0) + (d === e ? 4 : 0) };");
        Assert.Equal(7, Call(js, "BlazorAutoGen['C'].Run()").AsNumber());
    }

    // JSON binds a constructor's parameter to a public property of its name, one that computes its value too.
    [Fact]
    public void Json_binds_a_constructors_parameter_to_a_computed_property()
    {
        var (js, _) = Run(Head + "public class J1(int age) { public int Age => age; } public class J2 { private readonly string _n; public J2(string name) { _n = name; } public string Name => _n; }\n"
            + "[ClientOnly] public static partial class C { public static async Task<string> Run() { var a = await Http.GetJson<J1>(\"a\"); var b = await Http.GetJson<J2>(\"a\"); return a!.Age + b!.Name; } }");
        js.Execute("fetch = () => Promise.resolve({ ok: true, status: 200, text: () => Promise.resolve('{\"age\":4,\"name\":\"x\"}'), json: () => Promise.resolve({ age: 4, name: 'x' }) });");
        Assert.Equal("4x", Call(js, "BlazorAutoGen['C'].Run()").UnwrapIfPromise().AsString());
    }

    // JsonSerializer's options are read where a static readonly field makes them.
    [Fact]
    public void Json_options_are_read_from_a_static_readonly_field()
    {
        var (js, _) = Run(Head + "public record Jf(int A); public static class Jo { public static readonly System.Text.Json.JsonSerializerOptions Web = new(System.Text.Json.JsonSerializerDefaults.Web); }\n"
            + "[ClientOnly] public static partial class C { private static readonly System.Text.Json.JsonSerializerOptions Own = new() { WriteIndented = true }; public static string Run() => System.Text.Json.JsonSerializer.Serialize(new Jf(1), Jo.Web) + System.Text.Json.JsonSerializer.Serialize(new Jf(2), Own); }");
        Assert.Equal("{\"a\":1}{\n  \"A\": 2\n}", Call(js, "BlazorAutoGen['C'].Run()").AsString());
    }

    // Half a surrogate pair in a dictionary's key throws, as in a value.
    [Fact]
    public void Json_with_half_a_surrogate_pair_in_a_key_throws()
    {
        var (js, _) = Run(Head + "[ClientOnly] public static partial class C { public static string Run(string json) { try { return \"\" + System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(json)!.Count; } catch (System.Text.Json.JsonException e) { return e.Message; } } }");
        Assert.Equal("1", Call(js, "BlazorAutoGen['C'].Run('{\"\\\\ud83d\\\\ude00\":1}')").AsString());
        Assert.Equal("The JSON value could not be converted to System.String. Path: $.", Call(js, "BlazorAutoGen['C'].Run('{\"a\\\\ud83d\":1}')").AsString());
    }

    // An override that reads base.P: JSON runs its setter, which keeps the value in the base's.
    [Fact]
    public void Json_sets_an_overridden_property_through_its_own_setter()
    {
        var (js, _) = Run(Head + "public class A0 { public virtual int V { get; set; } = 1; } public class D1 : A0 { public override int V { get => base.V * 10; set => base.V = value; } }\n"
            + "[ClientOnly] public static partial class C { public static async Task<string> Run() { var d = await Http.GetJson<D1>(\"a\"); await Http.PostJson(\"b\", d); return \"\" + d!.V + new D1().V; } }");
        js.Execute("globalThis.sent = ''; fetch = (u, i) => { if (i?.body) sent = i.body; return Promise.resolve({ ok: true, status: 200, text: () => Promise.resolve('{\"v\":3}'), json: () => Promise.resolve({ v: 3 }) }); };");
        Assert.Equal("3010", Call(js, "BlazorAutoGen['C'].Run()").UnwrapIfPromise().AsString());
        Assert.Equal("{\"v\":30}", js.Evaluate("sent").AsString());
    }

    // A library built with 1.2.0 wrote a decimal as a number and a date as a call this runtime doesn't have: what still means the same
    // is used, and the rest says to build it again.
    [Theory]
    [InlineData("N", "0", true)]
    [InlineData("Price", "1.5", false)]
    [InlineData("At", "$now()", false)]
    public void Records_of_an_older_version_are_used_only_where_they_mean_the_same(string property, string script, bool fine)
    {
        var library = Compile("using System; public class Line { public int N { get; set; } = 7; public decimal Price { get; set; } = 1.5m; public DateTime At { get; set; } = DateTime.UtcNow; }\n"
            + "namespace Blazor.AutoGen.Generated { [global::Blazor.AutoGen.ClientDefault(\"Line\", \"" + property + "\", \"" + script + "\")] public static class ClientDefaults { } }", ProjectKind.PlainClient, name: "Old");
        using var image = new MemoryStream();
        Assert.True(library.Emit(image).Success);
        Driver().RunGeneratorsAndUpdateCompilation(Compile(Head + "[ClientOnly] public static partial class C { public static int Run() => new Line().N; }", ProjectKind.Server,
            extra: [Microsoft.CodeAnalysis.MetadataReference.CreateFromImage(image.ToArray())]), out _, out var diagnostics);
        if (fine) Assert.DoesNotContain(diagnostics, d => d.Id == "BAG032");
        else Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains("built with another version of Blazor.AutoGen"));
    }

    // The hour that comes twice when daylight saving ends: a local time made from a UTC one keeps which of the two it is.
    [Fact]
    public void A_repeated_hour_keeps_its_offset()
    {
        var (_, output) = Run(Head + Class("""
            var utc = new DateTime(2024, 11, 3, 6, 30, 0, DateTimeKind.Utc); var local = utc.ToLocalTime();
            L(local.ToString("HH:mm zzz", CultureInfo.InvariantCulture) + "|" + local.ToUniversalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + "|" + new DateTimeOffset(local).Offset.TotalHours);
            L(local.AddMinutes(5).ToUniversalTime().ToString("HH:mm", CultureInfo.InvariantCulture) + "|" + local.AddHours(5).ToUniversalTime().ToString("HH:mm", CultureInfo.InvariantCulture));
            L(utc.AddHours(1).ToLocalTime().ToString("HH:mm zzz", CultureInfo.InvariantCulture) + "|" + new DateTime(2024, 11, 3, 1, 30, 0, DateTimeKind.Local).ToUniversalTime().ToString("HH:mm", CultureInfo.InvariantCulture));
            L(JsObject.Global("JSON").Call<string>("stringify", local) + JsObject.Global("JSON").Call<string>("stringify", utc.AddHours(1).ToLocalTime()));
            """));
        // (What .NET gives in this time zone, whichever one the tests run in.)
        if (InNode(Bundle(output), "C", "America/Chicago") is { } text)
            Assert.Equal("01:30 -05:00|06:30|-5\n06:35|12:30\n01:30 -06:00|07:30\n\"2024-11-03T01:30:00-05:00\"\"2024-11-03T01:30:00-06:00\"\n", text);
    }

    // A JSON body is written by its type, whatever collections it can hold.
    [Fact]
    public void Bodies_with_queries_decimals_and_dates_are_sent_as_dotnet_writes_them()
    {
        var (js, _) = Run(Head + MethodsTypes + """
            [ClientOnly] public static partial class Send
            {
                public static async Task Go()
                {
                    var rows = new List<Pq> { new Pq { A = new[] { 1 }, P = 1.10m, C = new HashSet<int> { 3, 1 }, D = new Dictionary<string, decimal> { ["a"] = 2.50m } }, new Pq() };
                    foreach (var r in rows) r.At = new DateTime(2024, 1, 2);
                    await Http.PostJson("a", rows[0]); await Http.PostJson("a", rows.Where(r => r.P == 0)); await Http.PostJson("a", rows.Select(r => new { r.P, r.At }));
                }
            }
            """);
        js.Execute("responses.a = null;");
        Call(js, "BlazorAutoGen['Send'].Go()");
        Assert.Equal("""
            {"a":[1],"p":1.10,"at":"2024-01-02T00:00:00","c":[3,1],"d":{"a":2.50}}
            [{"a":null,"p":0,"at":"2024-01-02T00:00:00","c":null,"d":null}]
            [{"p":1.10,"at":"2024-01-02T00:00:00"},{"p":0,"at":"2024-01-02T00:00:00"}]
            """.Replace("\r\n", "\n"), js.Evaluate("requests.map(r => r.init.body).join('\\n')").AsString());
    }

    // A library gets a DateOnly, a TimeOnly and a TimeSpan as their JSON's text, wherever they are.
    [Fact]
    public void Dates_and_times_reach_a_library_as_text()
    {
        var (js, _) = Run(Head + """
            public class Ev { public DateOnly D { get; set; } public TimeSpan? T { get; set; } public string N { get; set; } = "n"; }
            [ClientOnly] public static partial class Send
            {
                public static void Go() => JsObject.Global("lib").Call("g", new DateOnly(2020, 1, 2), new TimeOnly(5, 6), TimeSpan.FromHours(1), new Ev { D = new DateOnly(2021, 3, 4) },
                    new List<Ev> { new Ev { T = TimeSpan.FromMinutes(1) } }, new { A = new TimeOnly(1, 2), B = 3L }, new Dictionary<string, DateOnly> { ["k"] = new DateOnly(2022, 5, 6) });
            }
            """);
        js.Execute("globalThis.lib = { g(...a) { lib.all = JSON.stringify(a); } };");
        Call(js, "BlazorAutoGen['Send'].Go()");
        Assert.Equal("""["2020-01-02","05:06:00","01:00:00",{"d":"2021-03-04","t":null,"n":"n"},[{"d":"0001-01-01","t":"00:01:00","n":"n"}],{"a":"01:02:00","b":3},{"k":"2022-05-06"}]""", js.Evaluate("lib.all").AsString());
    }

    // What can't be the same is a build error that says so.
    [Theory]
    [InlineData("ReadOnlyDictionary<string, int>' can't be read in the browser", "public class Sd { public System.Collections.ObjectModel.ReadOnlyDictionary<string, int> D { get; set; } = null!; }", "public static async Task<int> M() { var n = 0; foreach (var (k, v) in (await Http.GetJson<Sd>(\"u\")).D) n += v; return n; }")]
    [InlineData("implements IJsonOnDeserialized", "public class Cb : System.Text.Json.Serialization.IJsonOnDeserialized { public int V { get; set; } public void OnDeserialized() => V = 7; }", "public static async Task<int> M() => (await Http.GetJson<Cb>(\"u\")).V;")]
    [InlineData("implements IJsonOnSerializing", "public class Cb : System.Text.Json.Serialization.IJsonOnSerializing { public int V { get; set; } public void OnSerializing() => V = 7; }", "public static Task M() => Http.PostJson(\"u\", new Cb());")]
    [InlineData("holds types of itself without end", "public record G<T>(T V, G<List<T>>? N);", "public static bool M() => new G<int>(1, null) == new G<int>(1, null);")]
    [InlineData("holds types of itself without end", "public record G<T>(T V, G<List<T>>? N);", "public static string M() => \"\" + new G<int>(1, null);")]
    [InlineData("write x = x + 1", "public record Eur(decimal A) { public static implicit operator Eur(decimal d) => new(d); public static implicit operator decimal(Eur e) => e.A; public static implicit operator int(Eur e) => 1; }", "public static void M() { Eur e = 2.5m; e++; }")]
    [InlineData("only DateTimeStyles.None", "", "public static DateTimeOffset M(string s) => DateTimeOffset.ParseExact(s, \"yyyy-MM-dd\", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);")]
    [InlineData("nothing in the browser sets", "public class Db { public static int N; public int Get() => N; }", "public static int M() => new Db().Get();")]
    [InlineData("the types deriving from it too", "public record Ra(int X); public record Rb(int X, int Y) : Ra(X) { public override string ToString() => \"b\" + base.ToString(); }", "public static string M() => \"\" + new Rb(1, 2);")]
    [InlineData("the name of the object's own type", "public class Ka { public override string ToString() => \"a\" + base.ToString(); } public class Kb : Ka;", "public static string M() => \"\" + new Kb();")]
    [InlineData("hides it with its own", "public class Bs { public string W() => \"base\"; } public class Hd : Bs { public new string W() => \"new\"; }", "private static string W<T>(T t) where T : Bs => t.W(); public static string M() => W(new Hd());")]
    [InlineData("references to 'string' values can't be compared", "", "private static bool Same<T>(T a, T b) where T : class => a == b; public static bool M(string a) => Same(a, \"b\");")]
    [InlineData("writes two exponents", "", "public static string M(double d) => d.ToString(\"0e0 e00\");")]
    [InlineData("a slice's pattern can only be a variable", "", "public static bool M(int[] a) => a is [1, .. [2, 3]];")]
    [InlineData("nothing in the browser sets", "public class Db { public static Db One { get; set; } = new(); public int N { get; set; } }", "public static int M() => Db.One.N;")]
    [InlineData("can't run in the browser: 'System.Net.Http.HttpClient' can't be created", "public class Fr { readonly System.Net.Http.HttpClient _r = new System.Net.Http.HttpClient(); public bool Is() => _r == null; }", "public static bool M(Fr f) => f.Is();")]
    [InlineData("must be a constant here", "", "public static bool M(string p) => System.Text.RegularExpressions.Regex.IsMatch(\"a\", p);")]
    [InlineData("a quantifier after nothing", "", "public static bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, \" {1,2}\", System.Text.RegularExpressions.RegexOptions.IgnorePatternWhitespace);")]
    [InlineData("a quantifier after nothing", "", "public static bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, \"{2}\");")]
    [InlineData("a quantifier after nothing", "", "public static bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, \"a|{2,}\");")]
    [InlineData("a quantifier after nothing", "", "public static bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, \"a(?#x){2}\");")]
    [InlineData("a quantifier after a quantifier", "", "public static bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, \"a+{2}\");")]
    [InlineData("a repeated group that may match nothing", "", "public static bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, \"(a*)+\");")]
    [InlineData("'SortedSet<int>' has no 'GetViewBetween'", "", "public static int M() => new SortedSet<int> { 1 }.GetViewBetween(1, 3).Count;")]
    [InlineData("isn't supported in the browser: there, 'Create' has no form with this many arguments", "", "public static string M() => Tuple.Create(1, 2, 3, 4, 5, 6, 7, 8).ToString();")]
    [InlineData("'DefaultIgnoreCondition' isn't supported here with this value", "", "public static string M() => JsonSerializer.Serialize(1, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });")]
    [InlineData("write the options in the call to JsonSerializer", "", "public static string M() { var o = new JsonSerializerOptions(); return JsonSerializer.Serialize(1, o); }")]
    [InlineData("a tuple is asked for by its type", "", "public static string M() { object p = (\"a\", 2); return p is (string a, int b) ? a + b : \"\"; }")]
    [InlineData("isn't supported in the browser: there, 'Version' has no 'MinorRevision'", "", "public static string M() => \"\" + new Version(1, 2, 3, 4).MinorRevision;")]
    [InlineData("in the browser would call 'Pk.F(object)'", "public class Pk { public static string F(object d) => \"o\"; public static string F(ICollection<int> d) => \"c\"; }", "public static string M() => Pk.F(new SortedSet<int>());")]
    [InlineData("an atomic group", "", "public static bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, \"(?>a+)b\");")]
    [InlineData("can't be sent", "public class Sv { public System.Text.StringBuilder D { get; set; } = new(); }", "public static Task M(Sv v) => Http.PostJson(\"u\", v);")]
    [InlineData("can't be read", "public class Rv { public Tuple<int, int>? T { get; set; } }", "public static Task<Rv> M() => Http.GetJson<Rv>(\"u\");")]
    [InlineData("an argument changes 'i'", "", "public static int M(int i) => i.CompareTo(i++);")]
    [InlineData("an argument changes 'd'", "", "public static int M(DateTime d) => d.AddDays((d = new DateTime(2025, 1, 10)).Day).Year;")]
    [InlineData("the value awaits", "", "public static async Task<int> M(int[] a) { var i = 0; (i, a[i]) = (await Task.FromResult(1), 2); return i; }")]
    public void What_cant_be_the_same_is_refused(string reason, string types, string members)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile("using System; using System.Collections.Generic; using System.Threading.Tasks; using Blazor.AutoGen; using Blazor.AutoGen.Browser;\n" + Head + types + "\n[ClientOnly] public static partial class Ui { " + members + " }", ProjectKind.Server), out _, out var diagnostics);
        Assert.True(diagnostics.Any(d => d.Id == "BAG032" && d.GetMessage().Contains(reason)), string.Join("\n", diagnostics));
    }
}
