using Jint;
using Microsoft.CodeAnalysis;
using Xunit;
using static Blazor.AutoGen.Tests.ClientOnlyTests;

namespace Blazor.AutoGen.Tests;

/// <summary>
/// [ClientOnly] .NET members beyond the first set: chars' categories, searches from a start, Split with a count and
/// options, List and Array's Find family, ranges and ^ indexes, & | ^ on bools. Each runs in .NET and as its script, and
/// the two must agree, exceptions included.
/// </summary>
public sealed class ClientOnlyMoreTests
{
    // Firefox gives an offset of before standard time with its seconds, as a fraction of a minute (Chicago's -05:50:36 is 350.6);
    // Chromium, WebKit and .NET drop them.
    [Theory]
    [InlineData("350.6", "1850-01-02T12:00:00-05:50|1850-01-02T17:50:00Z|1850-01-02T06:10:00-05:50|-350|1850-01-02T12:00:00-05:50|0001-01-01T00:00:00-05:50")]
    [InlineData("-19.533333333333335", "1850-01-02T12:00:00+00:19|1850-01-02T11:41:00Z|1850-01-02T12:19:00+00:19|19|1850-01-02T12:00:00+00:19|0001-01-01T00:19:00+00:19")]
    [InlineData("0.25", "1850-01-02T12:00:00+00:00|1850-01-02T12:00:00Z|1850-01-02T12:00:00+00:00|0|1850-01-02T12:00:00+00:00|0001-01-01T00:00:00+00:00")]
    public void A_time_zones_offset_is_in_whole_minutes(string offset, string expected)
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Old
            {
                private static string T(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ssK", System.Globalization.CultureInfo.InvariantCulture);
                public static string Dates()
                {
                    var local = new DateTime(1850, 1, 2, 12, 0, 0, DateTimeKind.Local);
                    var utc = new DateTime(1850, 1, 2, 12, 0, 0, DateTimeKind.Utc);
                    var parsed = DateTime.ParseExact(T(local), "yyyy-MM-ddTHH:mm:ssK", System.Globalization.CultureInfo.InvariantCulture);
                    var empty = DateTime.SpecifyKind(default, DateTimeKind.Utc).ToLocalTime();
                    return string.Join("|", T(local), T(local.ToUniversalTime()), T(utc.ToLocalTime()), new DateTimeOffset(local).Offset.TotalMinutes, T(parsed), T(empty));
                }
            }
            """);
        js.Execute($"Date.prototype.getTimezoneOffset = () => {offset};");
        Assert.Equal(expected, Call(js, "BlazorAutoGen['Old'].Dates()").AsString());
    }

    // As .NET does where the zone has this offset: DateTimeOffset.MinValue.ToLocalTime() is midnight there, not an hour of the year 0.
    [Theory]
    [InlineData("360", "0001-01-01T00:00:00-06:00 False|0001-01-01T00:00:00-06:00|2026-07-01T06:00:00-06:00 True|9999-12-31T17:59:59-06:00 True")]
    [InlineData("-120", "0001-01-01T02:00:00+02:00 True|0001-01-01T05:00:00+02:00|2026-07-01T14:00:00+02:00 True|9999-12-31T23:59:59+02:00 False")]
    public void An_empty_DateTimeOffsets_local_time_stays_in_range(string offset, string expected)
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Old
            {
                private static string T(DateTimeOffset d) => d.ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);
                private static string L(DateTimeOffset d) => T(d.ToLocalTime()) + " " + (d.ToLocalTime() == d);
                public static string Ends() => string.Join("|", L(default), T(DateTimeOffset.MinValue.AddHours(3).ToLocalTime()),
                    L(new DateTimeOffset(2026, 7, 1, 12, 0, 0, TimeSpan.Zero)), L(DateTimeOffset.MaxValue));
            }
            """);
        js.Execute($"Date.prototype.getTimezoneOffset = () => {offset};");
        Assert.Equal(expected, Call(js, "BlazorAutoGen['Old'].Ends()").AsString());
    }

    // What .NET 10 gives in Berlin and in Chicago. (Tests that compare with .NET run in the machine's zone, which can't be set on Windows.)
    [Theory]
    [InlineData("-60", "\"2026-07-01T12:00:00+01:00\"|{\"A\":\"2026-07-01T12:00:00+01:00\",\"B\":[\"2026-07-01T12:00:00+01:00\"],\"C\":\"2026-07-01T12:00:00Z\",\"D\":\"a\\u002Bb\"}")]
    [InlineData("360", "\"2026-07-01T12:00:00-06:00\"|{\"A\":\"2026-07-01T12:00:00-06:00\",\"B\":[\"2026-07-01T12:00:00-06:00\"],\"C\":\"2026-07-01T12:00:00Z\",\"D\":\"a\\u002Bb\"}")]
    public void A_local_DateTimes_offset_is_not_escaped_in_JSON(string offset, string expected)
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Old
            {
                public static string Json()
                {
                    var d = new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Local);
                    return System.Text.Json.JsonSerializer.Serialize(d) + "|" + System.Text.Json.JsonSerializer.Serialize(new { A = (DateTime?)d, B = new[] { d }, C = DateTime.SpecifyKind(d, DateTimeKind.Utc), D = "a+b" });
                }
            }
            """);
        js.Execute($"Date.prototype.getTimezoneOffset = () => {offset};");
        Assert.Equal(expected, Call(js, "BlazorAutoGen['Old'].Json()").AsString());
    }

    // .NET's parser at the calendar's ends: a time before the first day's start goes round to its end, one past the last day fails.
    [Theory]
    [InlineData("-60", "0001-01-01T01:00:00 0001-01-01T22:00:00 0001-01-02T01:00:00 9999-12-31T23:59:59 !The DateTime represented by the string '9999-12-31T23:59:59Z' is out of range. False")]
    [InlineData("360", "0001-01-01T18:00:00 0001-01-01T15:00:00 0001-01-01T18:00:00 9999-12-31T16:59:59 9999-12-31T17:59:59 True")]
    public void Texts_with_an_offset_are_read_at_the_calendars_ends(string offset, string expected)
    {
        var (js, _) = Run("""
            [ClientOnly]
            public static partial class Old
            {
                private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
                private static string P(string s) { try { return DateTime.ParseExact(s, "yyyy-MM-ddTHH:mm:ssK", Inv).ToString("yyyy-MM-ddTHH:mm:ss", Inv); } catch (FormatException e) { return "!" + e.Message; } }
                public static string Parse() => string.Join(" ", P("0001-01-01T00:00:00Z"), P("0001-01-01T00:00:00+03:00"), P("0001-01-02T00:00:00Z"), P("9999-12-31T23:59:59+01:00"), P("9999-12-31T23:59:59Z"),
                    DateTime.TryParseExact("9999-12-31T23:59:59Z", "yyyy-MM-ddTHH:mm:ssK", Inv, System.Globalization.DateTimeStyles.None, out _));
            }
            """);
        js.Execute($"Date.prototype.getTimezoneOffset = () => {offset};");
        Assert.Equal(expected, Call(js, "BlazorAutoGen['Old'].Parse()").AsString());
    }

    private static (Engine Engine, Compilation Output) Run(string source) => ClientOnlyTests.Run("using System.Linq;\n" + source);

    private static void InCulture(string name, Action test)
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(name);
        try { test(); }
        finally { System.Globalization.CultureInfo.CurrentCulture = saved; }
    }

    // Number.prototype.toFixed as the spec (and V8) has it: the exact value, halfway rounded up ("let n be the larger").
    private const string SpecToFixed = """
        Number.prototype.toFixed = function (f) {
          let x = Number(this);
          if (!Number.isFinite(x) || Math.abs(x) >= 1e21) return String(x);
          const sign = x < 0 ? "-" : ""; if (x < 0) x = -x;
          const v = new DataView(new ArrayBuffer(8)); v.setFloat64(0, x);
          const hi = v.getUint32(0), ex = hi >>> 20 & 0x7ff;
          const m = BigInt(hi & 0xfffff | (ex ? 0x100000 : 0)) << BigInt(32) | BigInt(v.getUint32(4)), e = (ex || 1) - 1075;
          let k;
          if (e >= 0) k = (m << BigInt(e)) * BigInt(10) ** BigInt(f);
          else { const num = m * BigInt(10) ** BigInt(f), den = BigInt(2) ** BigInt(-e); k = num / den; if (BigInt(2) * (num % den) >= den) k += BigInt(1); }
          const t = k.toString().padStart(f + 1, "0");
          return sign + (f ? t.slice(0, -f) + "." + t.slice(-f) : t);
        };
        """;

    [Fact]
    public void Chars_and_strings_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace M
            {
                [ClientOnly]
                public static partial class Text
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string B(bool b) => b ? "1" : "0";
                    public static string Run()
                    {
                        var r = new List<string>();
                        var chars = "aZ5 \t\u00a0\u0085\u2028_-.,!$+<\u00e9\u00df\u01c5\u02b0\u0660\u2160\u00bd\u0300\u00ad\ud800\udc00\u3000\u4e00\u00b5\u0131";
                        foreach (var c in chars)
                            r.Add(B(char.IsDigit(c)) + B(char.IsLetter(c)) + B(char.IsLetterOrDigit(c)) + B(char.IsUpper(c)) + B(char.IsLower(c)) + B(char.IsNumber(c))
                                + B(char.IsPunctuation(c)) + B(char.IsSymbol(c)) + B(char.IsSeparator(c)) + B(char.IsControl(c)) + B(char.IsWhiteSpace(c))
                                + B(char.IsSurrogate(c)) + B(char.IsHighSurrogate(c)) + B(char.IsLowSurrogate(c)) + B(char.IsAscii(c)) + B(char.IsAsciiDigit(c))
                                + B(char.IsAsciiLetter(c)) + B(char.IsAsciiLetterLower(c)) + B(char.IsAsciiLetterUpper(c)) + B(char.IsAsciiLetterOrDigit(c))
                                + B(char.IsAsciiHexDigit(c)) + B(char.IsAsciiHexDigitLower(c)) + B(char.IsAsciiHexDigitUpper(c)) + B(char.IsBetween(c, 'a', 'z'))
                                + char.ToUpper(c) + char.ToLowerInvariant(c));
                        r.Add(B(char.IsDigit("a1", 1)) + B(char.IsLetter("a1", 0)) + B(char.IsWhiteSpace("a ", 1)) + B(char.IsUpper("aB", 1)));
                        r.Add(M(() => B(char.IsDigit("a1", 2))) + "|" + M(() => B(char.IsDigit("a1", -1))) + "|" + M(() => B(char.IsLetter(null!, 0))));
                        r.Add(Uri.EscapeDataString("a b&c=d/e?f#g~h-i_j.k!l'm(n)o*p\u00e9\u4e00\ud83d\ude00+%") + "|" + Uri.EscapeDataString("") + "|" + Uri.EscapeDataString("x\ud800y\udc00"));
                        r.Add(M(() => Uri.EscapeDataString(null!)));
                        var s = "abcabcABC";
                        r.Add(s.IndexOf('b', 2) + "," + s.IndexOf('b', 9) + "," + s.IndexOf('c', 3, 2) + "," + s.IndexOf('c', 3, 3) + "," + s.LastIndexOf('a', 2) + "," + s.LastIndexOf('a', 8) + "," + s.LastIndexOf('b', 5, 2) + "," + s.LastIndexOf('b', 5, 3));
                        r.Add(s.IndexOf("bc", 2, StringComparison.Ordinal) + "," + s.IndexOf("BC", 0, StringComparison.OrdinalIgnoreCase) + "," + s.IndexOf("bc", 5, StringComparison.OrdinalIgnoreCase) + "," + s.IndexOf("", 4, StringComparison.Ordinal) + "," + s.IndexOf("ca", 1, 3, StringComparison.Ordinal) + "," + s.IndexOf("ca", 1, 2, StringComparison.Ordinal));
                        r.Add(s.IndexOfAny(new[] { 'c', 'B' }) + "," + s.LastIndexOfAny(new[] { 'a', 'b' }) + "," + s.IndexOfAny(new char[0]) + "," + "".LastIndexOfAny(new[] { 'a' }) + "," + "".LastIndexOf('a', 0));
                        r.Add(M(() => s.IndexOf('a', 10).ToString()) + "|" + M(() => s.IndexOf('a', -1).ToString()) + "|" + M(() => s.IndexOf('a', 2, 8).ToString()) + "|" + M(() => s.IndexOf('a', 2, -1).ToString()));
                        r.Add(M(() => s.LastIndexOf('a', 9).ToString()) + "|" + M(() => s.LastIndexOf('a', -1).ToString()) + "|" + M(() => s.LastIndexOf('a', 2, 4).ToString()) + "|" + M(() => s.IndexOf(null!, 0, StringComparison.Ordinal).ToString()) + "|" + M(() => s.IndexOf("a", 10, StringComparison.Ordinal).ToString()) + "|" + M(() => s.IndexOf("a", 1, 9, StringComparison.Ordinal).ToString()));
                        r.Add(M(() => s.IndexOfAny(null!).ToString()));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        // In a language, as a browser always is: without one (a build server's invariant culture), .NET leaves the dotless i as it is.
        InCulture("en-US", () => SameAsDotnet(js, output, "M.Text"));
    }

    [Fact]
    public void Split_with_a_count_and_options_gives_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace M
            {
                [ClientOnly]
                public static partial class Splits
                {
                    private static string M(Func<string[]> f) { try { return "[" + string.Join("|", f()) + "]"; } catch (Exception e) { return "!" + e.Message; } }
                    public static string Run()
                    {
                        var r = new List<string>();
                        string[] texts = ["", " ", "a", ",", ",,", "a,b", ",a,,b,", " a , ,b ,  ", "a, b,,c ,", "  ,  ", "a--b----c-", "x-y--z"];
                        int[] counts = [0, 1, 2, 3, 5, int.MaxValue];
                        var options = new[] { StringSplitOptions.None, StringSplitOptions.RemoveEmptyEntries, StringSplitOptions.TrimEntries, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries };
                        foreach (var t in texts)
                            foreach (var o in options)
                            {
                                var line = M(() => t.Split(',', o)) + M(() => t.Split(new[] { ',', ' ' }, o)) + M(() => t.Split("--", o)) + M(() => t.Split(new[] { "--", "-", "," }, o)) + M(() => t.Split((char[]?)null, o));
                                foreach (var n in counts)
                                    line += M(() => t.Split(',', n, o)) + M(() => t.Split(new[] { ',', '-' }, n, o)) + M(() => t.Split("--", n, o)) + M(() => t.Split(new[] { "-", "--" }, n, o)) + M(() => t.Split(new[] { ',' }, n));
                                r.Add(line);
                            }
                        r.Add(M(() => "a,b".Split(',', -1)) + M(() => "a,b".Split(',', 2, (StringSplitOptions)4)) + M(() => "a b".Split((string?)null, StringSplitOptions.None)) + M(() => "a b".Split((string[]?)null, StringSplitOptions.RemoveEmptyEntries)) + M(() => "a b".Split(new string[] { "", null! }, StringSplitOptions.None)));
                        var opts = StringSplitOptions.RemoveEmptyEntries;
                        r.Add(M(() => ",a,,b".Split(',', opts)) + M(() => ",a,,b".Split(',', StringSplitOptions.None)) + M(() => ",a,,b".Split(new[] { ',' }, StringSplitOptions.None)));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Splits");
    }

    [Fact]
    public void Lists_and_arrays_find_sort_and_slice_as_dotnet_does()
    {
        var (js, output) = Run("""
            namespace M
            {
                public struct P { public int X { get; set; } }
                [ClientOnly]
                public static partial class Lists
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string J(IEnumerable<int> s) => string.Join(",", s);
                    private static string Jd(IEnumerable<double> s) => string.Join(",", s);
                    private static string Jt(IEnumerable<string> s) => string.Join(",", s);
                    public static string Run()
                    {
                        var r = new List<string>();
                        var l = new List<int> { 5, 3, 8, 1, 9, 2, 8 };
                        r.Add(l.Find(x => x > 5) + "," + l.Find(x => x > 50) + "," + l.FindLast(x => x > 5) + "," + l.FindIndex(x => x == 8) + "," + l.FindIndex(3, x => x == 8) + "," + l.FindLastIndex(x => x == 8) + "," + l.FindIndex(x => x > 50));
                        r.Add(l.Exists(x => x == 9) + "," + l.Exists(x => x == 4) + "," + l.TrueForAll(x => x > 0) + "," + l.TrueForAll(x => x > 1) + "," + l.LastIndexOf(8) + "," + l.LastIndexOf(4));
                        r.Add(J(l.FindAll(x => x % 2 == 0)) + "|" + J(l.ConvertAll(x => x * 10)) + "|" + J(l.GetRange(2, 3)) + "|" + J(l.GetRange(7, 0)));
                        var m = new List<int>(l);
                        r.Add(m.RemoveAll(x => x == 8) + ":" + J(m) + "," + m.RemoveAll(x => x > 100) + ":" + J(m) + "," + m.RemoveAll(x => true) + ":" + J(m));
                        m = new List<int>(l);
                        m.RemoveRange(1, 2); r.Add(J(m));
                        m.InsertRange(1, new[] { 7, 7 }); m.InsertRange(m.Count, m.Where(x => x < 3).ToList()); r.Add(J(m));
                        var seen = new List<int>();
                        l.ForEach(x => seen.Add(x * 2)); r.Add(J(seen));
                        r.Add(M(() => { l.ForEach(x => { if (x == 8) l.Add(0); }); return "no"; }) + "," + l.Count);
                        r.Add(M(() => { m.InsertRange(0, m.Where(x => x > 2)); return J(m); }));
                        r.Add(M(() => { foreach (var x in m) m.InsertRange(0, new int[0]); return "ok"; }) + "|" + M(() => { foreach (var x in m) m.RemoveRange(0, 0); return "ok"; }) + "|" + M(() => { foreach (var x in m) m.RemoveAll(y => false); return "ok"; }));
                        r.Add(M(() => J(l.GetRange(-1, 2))) + "|" + M(() => J(l.GetRange(1, -2))) + "|" + M(() => J(l.GetRange(5, 9))) + "|" + M(() => { l.RemoveRange(9, 1); return ""; }) + "|" + M(() => { l.InsertRange(99, new[] { 1 }); return ""; }) + "|" + M(() => { l.InsertRange(0, null!); return ""; }));
                        r.Add(M(() => l.Find(null!).ToString()) + "|" + M(() => l.FindIndex(99, x => true).ToString()) + "|" + M(() => l.FindIndex(-1, x => true).ToString()) + "|" + M(() => { l.ForEach(null!); return ""; }) + "|" + M(() => l.RemoveAll(null!).ToString()));
                        // Struct items are copies, given and returned.
                        var ps = new List<P> { new P { X = 1 }, new P { X = 2 } };
                        var found = ps.Find(p => p.X == 2); found.X = 20;
                        var all = ps.FindAll(p => true); var a0 = all[0]; a0.X = 10; all[0] = a0;
                        ps.ForEach(p => { p.X = 99; });
                        ps.Exists(p => { p.X = 77; return false; });
                        var got = ps.GetRange(0, 1); var g0 = got[0]; g0.X = 5; got[0] = g0;
                        r.Add(J(ps.Select(p => p.X)) + "|" + found.X + "|" + J(all.Select(p => p.X)));
                        // Array's.
                        int[] a = [5, 3, 8, 1, 9, 2, 8];
                        r.Add(Array.Find(a, x => x > 5) + "," + Array.FindLast(a, x => x > 5) + "," + Array.FindIndex(a, x => x == 8) + "," + Array.FindLastIndex(a, x => x == 8) + "," + Array.Exists(a, x => x == 1) + "," + Array.TrueForAll(a, x => x < 9) + "," + Array.LastIndexOf(a, 8) + "," + J(Array.FindAll(a, x => x < 4)) + "," + Jd(Array.ConvertAll(a, x => x + 0.5)));
                        var b = a.ToArray();
                        Array.Sort(b); r.Add(J(b));
                        Array.Sort(b, (x, y) => y.CompareTo(x)); r.Add(J(b));
                        Array.Reverse(b); r.Add(J(b));
                        Array.Fill(b, 4); r.Add(J(b));
                        double[] d = [3, double.NaN, -0.0, 0, 1, double.NaN, -1];
                        Array.Sort(d); r.Add(Jd(d));
                        string[] words = ["b", "C", "a"];
                        Array.Sort(words, StringComparer.Ordinal); r.Add(Jt(words));
                        Array.Sort(words, StringComparer.OrdinalIgnoreCase); r.Add(Jt(words));
                        int[]? none = null;
                        r.Add(M(() => { Array.Sort(none!); return ""; }) + "|" + M(() => { Array.Sort(b, (Comparison<int>)null!); return ""; }) + "|" + M(() => Array.Find(none!, x => true).ToString()) + "|" + M(() => { Array.Reverse(none!); return ""; }));
                        // Ranges and ^.
                        var s = "abcdef";
                        r.Add(s[1..] + "," + s[..2] + "," + s[1..^1] + "," + s[^2..] + "," + s[^1] + s[^6] + "," + s[..] + "," + s[3..3] + "," + s[^0..]);
                        r.Add(J(a[2..]) + "|" + J(a[..^5]) + "|" + J(a[^3..^1]) + "|" + a[^1] + "|" + J(l[1..3]) + "|" + l[^2]);
                        var from = 2; var to = 1;
                        r.Add(M(() => s[from..to]) + "|" + M(() => s[5..9]) + "|" + M(() => s[9..]) + "|" + M(() => J(a[from..to])) + "|" + M(() => J(a[..9])) + "|" + M(() => J(l[from..to])) + "|" + M(() => J(l[..99])));
                        r.Add(M(() => s[^7].ToString()) + "|" + M(() => s[^0].ToString()) + "|" + M(() => a[^0].ToString()) + "|" + M(() => l[^99].ToString()));
                        a[^1] = 42; l[^1] = 43; r.Add(a[6] + "," + l[l.Count - 1]);
                        var pa = new[] { new P { X = 1 }, new P { X = 2 } };
                        var sub = pa[..1]; sub[0].X = 9; r.Add(pa[0].X + "," + sub[0].X);
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Lists");
    }

    [Fact]
    public void Bool_operators_run_both_sides_as_dotnet_does()
    {
        var (js, output) = Run("""
            namespace M
            {
                [ClientOnly]
                public static partial class Bools
                {
                    private static string B(bool? b) => b is null ? "n" : b.Value ? "t" : "f";
                    public static string Run()
                    {
                        var r = new List<string>();
                        var calls = new List<int>();
                        bool T(int i) { calls.Add(i); return true; }
                        bool F(int i) { calls.Add(i); return false; }
                        r.Add(B(F(1) & T(2)) + B(T(3) | F(4)) + B(T(5) ^ T(6)) + B(F(7) ^ T(8)) + string.Join(",", calls));
                        bool?[] vs = [true, false, null];
                        foreach (var x in vs)
                            foreach (var y in vs)
                                r.Add(B(x) + B(y) + ":" + B(x & y) + B(x | y) + B(x ^ y));
                        var a = true; a &= F(9); var b = false; b |= T(10); var c = true; c ^= true; bool? d = null; d &= false; bool? e = true; e |= null;
                        var flags = new bool[] { true, false }; flags[1] |= true; flags[0] ^= true;
                        r.Add(B(a) + B(b) + B(c) + B(d) + B(e) + B(flags[0]) + B(flags[1]) + (a & b ? "y" : "x"));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Bools");
    }
    [Fact]
    public void Patterns_match_as_in_dotnet()
    {
        var (js, output) = Run("""
            namespace M
            {
                public class Box { public int X { get; set; } public string? Name { get; set; } public Box? Inner { get; set; } public int? N { get; set; } public List<int> Items { get; set; } = new(); }
                public struct Pt { public int X { get; set; } public int Y { get; set; } }
                public enum Kind { A, B, C }
                [ClientOnly]
                public static partial class Pats
                {
                    private static string Of(Box? b) => b switch
                    {
                        null => "null",
                        { X: > 10, Name: "big" } => "big10",
                        { Inner.X: 3 } => "inner3",
                        { Inner: { Name: { Length: > 2 } n } } => "inner-name:" + n,
                        { N: null } when b.X < 0 => "negative-no-n",
                        { N: > 5 and < 9 } => "n6to8",
                        { Items: [1, .., 9] } => "1to9",
                        { Items: [_, 2] } => "x2",
                        { Items: [] } x when x.X == 7 => "empty7",
                        _ when b.Name is null => "no-name",
                        _ => "other",
                    };
                    private static string Num(int? v)
                    {
                        if (v is int n && n > 2) return "big " + n;
                        if (v is not { } m) return "none";
                        return "small " + m;
                    }
                    private static string Sw(object? o, int k)
                    {
                        switch (k)
                        {
                            case 0:
                                return "zero";
                            case > 100 and < 200:
                                return "hundreds";
                            case var n when n % 2 == 0:
                                return "even " + n;
                            case 3 or 5:
                                return "3or5";
                            default:
                                return "odd";
                        }
                    }
                    private static string St(string? s)
                    {
                        switch (s)
                        {
                            case null: return "null";
                            case { Length: 0 }: return "empty";
                            case ['a', ..]: return "starts a";
                            case [.., 'z']: return "ends z";
                            case var t when t.Length > 3: return "long";
                            case "xy": return "xy";
                            default: return "short";
                        }
                    }
                    public static string Run()
                    {
                        var r = new List<string>();
                        var boxes = new List<Box?>
                        {
                            null, new Box { X = 11, Name = "big" }, new Box { X = 11, Name = "small" }, new Box { Inner = new Box { X = 3 } }, new Box { Inner = new Box { Name = "abc" } },
                            new Box { Inner = new Box { Name = "ab" }, X = -1 }, new Box { N = 6 }, new Box { N = 9, Name = "q" }, new Box { N = 1, Items = [1, 4, 9] },
                            new Box { N = 1, Items = [7, 2] }, new Box { N = 1, X = 7, Name = "e" }, new Box { N = 1, X = 8 }, new Box { N = 1, X = 8, Name = "z", Items = [1, 9] },
                        };
                        foreach (var b in boxes) r.Add(Of(b));
                        r.Add(Num(5) + "," + Num(1) + "," + Num(null));
                        foreach (var k in new[] { 0, 150, 4, 3, 5, 7 }) r.Add(Sw(null, k));
                        foreach (var s in new[] { null, "", "abc", "xyz", "longer", "xy", "q" }) r.Add(St(s));
                        var p = new Pt { X = 1, Y = 2 };
                        if (p is { X: 1 } q) { q.X = 50; }
                        r.Add(p.X + "," + (p is { Y: 2, X: < 5 }) + "," + (p is var w && w.Y == 2));
                        int[] arr = [1, 2, 3];
                        r.Add((arr is [1, _, 3]) + "," + (arr is [.., 3]) + "," + (arr is [2, ..]) + "," + (arr is [_, _]) + "," + ("hi" is ['h', 'i']));
                        Kind kd = Kind.B;
                        r.Add(kd switch { Kind.A => "a", var other when other == Kind.B => "b!", _ => "c" });
                        string? text = "x";
                        r.Add((text is string t2 ? t2 + "!" : "none") + "," + (text is { } t3 && t3.Length == 1));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Pats");
    }
    [Fact]
    public void Format_strings_write_numbers_as_dotnet_does()
    {
        var (js, output) = Run("""
            using System.Globalization;
            namespace M
            {
                [ClientOnly]
                public static partial class Fmt
                {
                    public static string Run()
                    {
                        var r = new List<string>();
                        double[] ds = [0, -0.0, 1.005, 0.125, -0.125, 2.5, -2.5, 1234567.891, -0.001, 1e21, 1.7976931348623157e308, 5e-324, 123.456, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0.1 + 0.2, 999.995, 1e15 + 0.3];
                        foreach (var d in ds)
                            r.Add(d.ToString("F2", CultureInfo.InvariantCulture) + "|" + d.ToString("N0", CultureInfo.InvariantCulture) + "|" + FormattableString.Invariant($"{d:F}|{d:N3}|{d:f0}|{d:n}|{d:G}|{d:R}|{d,12:F1}|{d,-9:F0}|{d:F20}"));
                        float[] fs = [0.1f, 1.005f, -2.5f, 16777217f, 3.4028235e38f, -0.0f];
                        foreach (var f in fs) r.Add(FormattableString.Invariant($"{f:F2}|{f:N1}|{f:F10}|{f}"));
                        int[] ns = [0, 5, -5, 255, -1, int.MinValue, int.MaxValue, 1234567];
                        foreach (var n in ns) r.Add(FormattableString.Invariant($"{n:D}|{n:D5}|{n:X}|{n:x8}|{n:F1}|{n:N}|{n,6}|{n,-6}|")+ n.ToString("X4") + n.ToString("D3", CultureInfo.InvariantCulture));
                        short sh = -2; byte by = 200; sbyte sb = -128; uint ui = 4000000000; ushort us = 65535;
                        r.Add(FormattableString.Invariant($"{sh:X}|{by:X}|{sb:x}|{ui:X}|{us:D7}|{ui:N0}"));
                        int? none = null; double? some = 2.5;
                        r.Add(FormattableString.Invariant($"[{none:F2}][{some:F2}][{none,4}]"));
                        r.Add($"{"ab",5}|{"ab",-5}|{true,6}|{'c',3}");
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        // Jint's toFixed is .NET's formatting, which rounds a tie to even: a browser's takes the larger (the spec's), as here.
        js.Execute(SpecToFixed);
        SameAsDotnet(js, output, "M.Fmt");
    }
    [Fact]
    public void Dictionaries_and_sets_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace M
            {
                public class Holder { public int Id { get; set; } }
                [ClientOnly]
                public static partial class Maps
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string D(Dictionary<string, int> d) => string.Join(",", d.Select(p => p.Key + "=" + p.Value));
                    private static string S(HashSet<int> s) => string.Join(",", s);
                    public static string Run()
                    {
                        var r = new List<string>();
                        var d = new Dictionary<string, int> { ["b"] = 2, ["a"] = 1 };
                        d.Add("c", 3); d["d"] = 4; d["a"] = 10;
                        r.Add(D(d) + "|" + d.Count + "|" + d["c"] + "|" + d.ContainsKey("z") + "|" + d.ContainsValue(10) + "|" + d.TryAdd("a", 5) + d.TryAdd("e", 5));
                        d.Remove("b"); d.Remove("d"); d.Add("x", 7); d.Add("y", 8); d.Add("z", 9);
                        r.Add(D(d) + "|" + string.Join(",", d.Keys) + "|" + string.Join(",", d.Values) + "|" + d.Keys.Count + "|" + d.Values.Sum());
                        r.Add((d.TryGetValue("x", out var x) ? "got " + x : "none") + "|" + (d.TryGetValue("nope", out var y) ? "got" : "none " + y) + "|" + d.GetValueOrDefault("q") + "|" + d.GetValueOrDefault("q", -1) + "|" + d.GetValueOrDefault("x"));
                        r.Add(M(() => d["nope"].ToString()) + "|" + M(() => { d.Add("x", 1); return ""; }) + "|" + M(() => { d[null!] = 1; return ""; }) + "|" + M(() => d.ContainsKey(null!).ToString()));
                        r.Add(M(() => { foreach (var p in d) d["new"] = 1; return "no"; }) + "|" + M(() => { foreach (var p in d) d.Remove(p.Key); return "removed " + d.Count; }));
                        var counts = new Dictionary<char, int>();
                        foreach (var c in "hello world") { counts[c] = counts.GetValueOrDefault(c) + 1; }
                        counts['l'] += 10; counts['o']++;
                        r.Add(string.Join(",", counts.Select(p => p.Key + ":" + p.Value)));
                        var ci = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "Ab", 1 } };
                        ci["aB"] = 2; r.Add(ci.Count + "," + ci["AB"] + "," + string.Join(",", ci.Keys) + "," + ci.ContainsKey("ab"));
                        var copy = new Dictionary<string, int>(d); copy.Add("w", 0); r.Add(D(copy) + "|" + M(() => { var e = new Dictionary<string, int>((IDictionary<string, int>)null!); return ""; }));
                        var cleared = new Dictionary<int, int> { [1] = 1, [2] = 2 };
                        r.Add(M(() => { foreach (var p in cleared) cleared.Clear(); return "cleared " + cleared.Count; }));
                        cleared[5] = 5; cleared[3] = 3; r.Add(string.Join(",", cleared.Keys));
                        // Sets.
                        var s = new HashSet<int> { 3, 1, 2, 3 };
                        r.Add(S(s) + "|" + s.Add(1) + s.Add(9) + "|" + s.Count + "|" + s.Contains(2) + "|" + s.Remove(1) + s.Remove(1));
                        s.Add(7); s.UnionWith(new[] { 2, 8, 9, 10 }); r.Add(S(s));
                        s.ExceptWith(new[] { 3, 8 }); s.Add(4); s.Add(5); r.Add(S(s));
                        s.IntersectWith(new List<int> { 10, 9, 2, 4, 99 }); s.Add(6); r.Add(S(s));
                        r.Add(s.Overlaps(new[] { 6 }) + "," + s.SetEquals(new[] { 6, 2, 9, 10, 4, 4 }) + "," + s.IsSubsetOf(new[] { 1, 2, 4, 6, 9, 10 }) + "," + s.IsSupersetOf(new[] { 2, 4 }) + "," + s.RemoveWhere(v => v > 8) + ":" + S(s));
                        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a", "A", "b" };
                        var withNull = new HashSet<string?> { null, "x" };
                        r.Add(names.Count + "," + names.Contains("B") + "," + withNull.Contains(null) + "," + withNull.Count);
                        var holders = new HashSet<Holder>(); var h1 = new Holder { Id = 1 }; holders.Add(h1); holders.Add(new Holder { Id = 1 }); r.Add(holders.Count + "," + holders.Contains(h1));
                        r.Add(M(() => { foreach (var v in s) s.Add(v + 100); return "no"; }) + "|" + M(() => { foreach (var v in s) s.Remove(v); return "ok " + s.Count; }));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Maps");
    }

    [Fact]
    public void Grouping_and_set_operators_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace M
            {
                public class P { public string Name { get; set; } = ""; public int Age { get; set; } public string? Team { get; set; } }
                [ClientOnly]
                public static partial class Groups
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string J(IEnumerable<int> s) => string.Join(",", s);
                    public static string Run()
                    {
                        var r = new List<string>();
                        var ps = new List<P> { new P { Name = "ann", Age = 30, Team = "x" }, new P { Name = "bob", Age = 25, Team = "Y" }, new P { Name = "cy", Age = 30 }, new P { Name = "di", Age = 41, Team = "y" }, new P { Name = "ed", Age = 25, Team = "x" } };
                        foreach (var g in ps.GroupBy(p => p.Age)) r.Add(g.Key + ":" + string.Join(",", g.Select(p => p.Name)) + ":" + g.Count());
                        r.Add(string.Join(";", ps.GroupBy(p => p.Team).Select(g => (g.Key ?? "none") + "=" + g.Count())));
                        r.Add(string.Join(";", ps.GroupBy(p => p.Team ?? "", StringComparer.OrdinalIgnoreCase).Select(g => g.Key + "=" + string.Join("+", g.Select(p => p.Name)))));
                        r.Add(string.Join(";", ps.GroupBy(p => p.Age, p => p.Name).Select(g => g.Key + "=" + string.Join("+", g))));
                        r.Add(string.Join(";", ps.GroupBy(p => p.Age, (k, items) => k + "#" + items.Count())));
                        r.Add(string.Join(";", ps.GroupBy(p => p.Age > 28, p => p.Age, (k, ages) => k + "=" + ages.Sum())));
                        var byName = ps.ToDictionary(p => p.Name);
                        var ages = ps.ToDictionary(p => p.Name, p => p.Age);
                        r.Add(byName["cy"].Age + "," + string.Join(",", ages.Keys) + "," + ages["di"]);
                        r.Add(M(() => ps.ToDictionary(p => p.Age).Count.ToString()) + "|" + M(() => ps.ToDictionary(p => p.Team!).Count.ToString()));
                        r.Add(string.Join(",", new[] { "b", "B", "a" }.ToHashSet(StringComparer.OrdinalIgnoreCase)) + "|" + string.Join(",", new[] { 3, 1, 3, 2 }.ToHashSet()));
                        r.Add(string.Join(",", ps.DistinctBy(p => p.Age).Select(p => p.Name)) + "|" + ps.MinBy(p => p.Age)!.Name + "|" + ps.MaxBy(p => p.Age)!.Name + "|" + ps.MaxBy(p => p.Team, StringComparer.Ordinal)!.Name + "|" + ps.MinBy(p => p.Team, StringComparer.OrdinalIgnoreCase)!.Name);
                        r.Add(M(() => new int[0].MinBy(x => x).ToString()) + "|" + (new P[0].MaxBy(p => p.Age) is null) + "|" + new[] { double.NaN, 1, -1 }.MinBy(x => x) + "|" + new[] { 2.0, double.NaN }.MaxBy(x => x));
                        int[] a = [5, 1, 5, 3, 2], b = [3, 4, 5, 4];
                        r.Add(J(a.Union(b)) + "|" + J(a.Intersect(b)) + "|" + J(a.Except(b)) + "|" + J(b.Except(a)) + "|" + J(a.UnionBy(b, x => x % 3)) + "|" + J(a.IntersectBy(new[] { 0, 2 }, x => x % 3)) + "|" + J(a.ExceptBy(new[] { 2 }, x => x % 3)));
                        r.Add(string.Join(",", new[] { "a", "B" }.Union(new[] { "b", "A", "c" }, StringComparer.OrdinalIgnoreCase)) + "|" + string.Join("/", a.Chunk(2).Select(c => J(c))) + "|" + M(() => a.Chunk(0).Count().ToString()));
                        var list = new List<int> { 1, 2 };
                        var lazy = list.GroupBy(x => x % 2); list.Add(3);
                        r.Add(lazy.Count() + "," + lazy.First().Count());
                        string?[] maybe = ["a", null, "b"];
                        r.Add(string.Join(",", maybe.OfType<string>()) + "|" + string.Join(",", maybe.Cast<object?>().Select(o => o == null ? "null" : "x")));
                        r.Add(M(() => J(a.Union(null!))) + "|" + M(() => ps.GroupBy<P, int>(null!).Count().ToString()));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Groups");
    }
    // What an audit found: struct copies in Array.Fill, Array.Sort, TryGetValue and GetValueOrDefault; a null in the middle
    // of { A.B.C: p }; a set copied from a set keeps its gaps as .NET's does (when its capacity is enough), and one
    // intersected with nothing is cleared; keys in messages as .NET writes them; a 'var' arm is the switch's last.
    [Fact]
    public void Audit_round_two_cases_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace M
            {
                public struct Pt { public int X { get; set; } }
                public class K { }
                public enum Color { Red, Green }
                [Flags] public enum Fl { None = 0, A = 1, B = 2, C = 4 }
                public class Node { public string? Name { get; set; } public Node? Next { get; set; } }
                [ClientOnly]
                public static partial class Round2
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string Deep(Node n) => n switch { { Next.Next.Name: "deep" } => "deep", { Next.Name: "one" } => "one", _ => "none" };
                    private static string Kind(object? o) => o switch { null => "null", var other => "other" };
                    private static string Kind2(object? o) => o switch { null => "null", { } x => "some" };
                    public static string Run()
                    {
                        var r = new List<string>();
                        var ps = new Pt[2]; Array.Fill(ps, new Pt { X = 4 }); ps[0].X = 5; r.Add(ps[0].X + "," + ps[1].X);
                        var a = new[] { new Pt { X = 2 }, new Pt { X = 1 } }; Array.Sort(a, (x, y) => x.X.CompareTo(y.X)); r.Add(a[0].X + "," + a[1].X);
                        var d = new Dictionary<string, Pt> { ["a"] = new Pt { X = 1 } };
                        d.TryGetValue("a", out var v); v.X = 9; var g = d.GetValueOrDefault("a"); g.X = 8; r.Add(d["a"].X.ToString());
                        r.Add(Deep(new Node()) + Deep(new Node { Next = new Node { Name = "one" } }) + Deep(new Node { Next = new Node { Next = new Node { Name = "deep" } } }));
                        foreach (var n in new[] { 1, 2, 3, 5, 8, 20, 40 })
                        {
                            var h = new HashSet<int>(); for (var i = 0; i < n; i++) h.Add(i);
                            h.Remove(1); h.Remove(0);
                            var c = new HashSet<int>(h); c.Add(90); c.Add(91); c.Add(92);
                            var t = h.ToHashSet(); t.Add(93);
                            var from = new HashSet<int>(new List<int> { 5, 5, 5, 6 }); from.Remove(5); from.Add(7);
                            var big = new HashSet<int>(100); big.Add(1); big.Add(2); big.Remove(1); var bc = new HashSet<int>(big); bc.Add(3); bc.Add(4);
                            r.Add(string.Join(",", c) + "|" + string.Join(",", t) + "|" + string.Join(",", from) + "|" + string.Join(",", bc));
                        }
                        var s = new HashSet<int> { 1, 2, 3 }; s.IntersectWith(new int[0]); s.Add(7); s.Add(8); r.Add(string.Join(",", s));
                        var byClass = new Dictionary<K, int>(); var k = new K(); byClass[k] = 1;
                        var byFloat = new Dictionary<float, int> { [0.1f] = 1 };
                        var byColor = new Dictionary<Color, int> { [Color.Green] = 1 };
                        r.Add(M(() => byClass[new K()].ToString()) + "|" + M(() => { byClass.Add(k, 2); return ""; }) + "|" + M(() => byFloat[0.2f].ToString()) + "|" + M(() => { byFloat.Add(0.1f, 2); return ""; }) + "|" + M(() => byColor[Color.Red].ToString()) + "|" + M(() => { byColor.Add(Color.Green, 2); return ""; }) + "|" + M(() => { byColor.Add((Color)7, 2); return byColor[(Color)9].ToString(); }));
                        var fl = new Dictionary<Fl, int> { [Fl.A | Fl.B] = 1 };
                        r.Add(M(() => fl[Fl.A | Fl.C].ToString()) + "|" + M(() => { fl.Add(Fl.A | Fl.B, 2); return ""; }) + "|" + M(() => fl[Fl.None].ToString()) + "|" + M(() => fl[(Fl)8].ToString()) + "|" + M(() => fl[(Fl)9].ToString()) + "|" + M(() => fl[Fl.B].ToString()));
                        var counted = new Dictionary<string, int>(); r.Add(Kind(null) + Kind("x") + Kind(3) + Kind2(null) + Kind2(1));
                        var ss = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "a", "b", "c" }; ss.Remove("b"); var sc = new HashSet<string>(ss, StringComparer.OrdinalIgnoreCase); sc.Add("z"); r.Add(string.Join(",", sc));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Round2");
    }
    // Overloads (each a name of its own in the script), extension methods, and generic methods, written out for each set of
    // types they're called with: a float, an enum or a struct is what it is there, as in .NET.
    [Fact]
    public void Overloads_extensions_and_generic_methods_run_as_in_dotnet()
    {
        var (js, output) = Run("""
            namespace M
            {
                public struct Pt { public int X { get; set; } }
                public class Item { public string Name { get; set; } = ""; public int Id { get; set; } }
                [ClientOnly]
                public static partial class Other
                {
                    public static T Pick<T>(bool first, T a, T b) => first ? a : b;
                    public static string Tag(this int n) => "int" + n;
                    public static string Tag(this string? s) => "str" + (s ?? "null");
                }
                [ClientOnly]
                public static partial class Gen
                {
                    private static string Show(int x) => "i" + x;
                    private static string Show(double x) => "d" + x;
                    private static string Show(string? x, int n = 2) => "s" + x + n;
                    private static string Show(int[] x) => "a" + x.Length;
                    private static string Show() => "none";
                    private static string J<T>(IEnumerable<T> s) => string.Join(",", s);
                    private static T? First<T>(List<T> l, Func<T, bool> f) { foreach (var x in l) if (f(x)) return x; return default; }
                    private static T? FirstOrNull<T>(List<T> l) where T : struct => l.Count == 0 ? null : l[0];
                    private static Dictionary<K, List<V>> Index<K, V>(IEnumerable<V> items, Func<V, K> key) where K : notnull
                    {
                        var d = new Dictionary<K, List<V>>();
                        foreach (var i in items) { var k = key(i); if (!d.TryGetValue(k, out var l)) d[k] = l = new List<V>(); l.Add(i); }
                        return d;
                    }
                    private static List<T> Twice<T>(List<T> l) { var r = Map(l, x => x); r.AddRange(Map(l, x => x)); return r; }
                    private static List<R> Map<T, R>(List<T> l, Func<T, R> f) { var r = new List<R>(); foreach (var x in l) r.Add(f(x)); return r; }
                    private static int Depth<T>(T x, int n) => n == 0 ? 0 : 1 + Depth(x, n - 1);
                    private static bool Has<T>(this List<T> l, T x) => l.Contains(x);
                    private static T Swap<T>(T[] a, int i, int j) { var t = a[i]; a[i] = a[j]; a[j] = t; return a[i]; }
                    private static async System.Threading.Tasks.Task<T> Later<T>(T x) { await System.Threading.Tasks.Task.CompletedTask; return x; }
                    public static string Run()
                    {
                        var r = new List<string>();
                        r.Add(Show(1) + Show(1.5) + Show("x") + Show("y", 3) + Show(null, 4) + Show(new[] { 1, 2 }) + Show());
                        Func<int, string> f = Show; r.Add(f(7));
                        r.Add(J(new[] { 1, 2 }) + J(new[] { 0.1f, 1.1f }) + J(new[] { "a", null }) + J(new[] { true }) + J("xyz") + J(new double?[] { 1.5, null }));
                        r.Add(First(new List<int> { 1, 5 }, x => x > 9) + "," + (First(new List<string> { "a" }, x => x == "b") ?? "null") + "," + First(new List<Pt> { new Pt { X = 3 } }, p => p.X == 3).X + "," + (FirstOrNull(new List<int>()) is null) + "," + FirstOrNull(new List<double> { 2.5 }));
                        var by = Index(new[] { "one", "two", "three" }, s => s.Length); r.Add(string.Join(";", by.Select(p => p.Key + "=" + J(p.Value))));
                        r.Add(J(Twice(new List<int> { 1, 2 })) + "|" + J(Map(new List<int> { 1, 2 }, x => x + 0.5)) + "|" + Depth("a", 5) + "|" + new List<int> { 1 }.Has(1) + new List<double> { double.NaN }.Has(double.NaN));
                        var pts = new[] { new Pt { X = 1 }, new Pt { X = 2 } }; var got = Swap(pts, 0, 1); got.X = 9; r.Add(pts[0].X + "," + pts[1].X + "," + got.X);
                        r.Add(Other.Pick(true, 1, 2) + Other.Pick<string>(false, "a", "b") + 5.Tag() + "z".Tag() + Other.Tag((string?)null));
                        string? none = null; int? some = 4; r.Add((none?.Tag() ?? "skipped") + (some?.Tag() ?? "skipped"));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Gen");
    }

    [Theory]
    [InlineData("anonymous type", "private static T Id<T>(T x) => x; public static void M() { var a = Id(new { X = 1 }); }")]
    [InlineData("ever more types", "private static int F<T>(List<T> x, int n) => n == 0 ? 0 : F(new List<List<T>>(), n - 1); public static int M() => F(new List<int>(), 3);")]
    [InlineData("(with T = int)", "private static string F<T>(T x) => typeof(T).FullName!; public static string M() => F(1);")]
    [InlineData("the overload chosen for a type parameter", "private static string S(object? o) => \"o\"; private static string S(int o) => \"i\"; private static string F<T>(T x) => S(x); public static string M() => F(1);")]
    public void Generic_calls_that_cant_be_written_out_are_refused(string reason, string members) => new ClientOnlyAuditTests().Refused(reason, members);

    [Fact]
    public void Joins_lookups_and_query_syntax_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace M
            {
                public class C { public int Id { get; set; } public string Name { get; set; } = ""; public int? Boss { get; set; } }
                public class O { public int CId { get; set; } public double Total { get; set; } public List<string> Tags { get; set; } = new(); }
                public struct S { public int X { get; set; } }
                public class Deep { public List<int> L { get; set; } = new() { 0 }; public C In { get; set; } = new() { Id = 5 }; public Dictionary<string, int> D { get; set; } = new(); public Deep? Next { get; set; } }
                [ClientOnly]
                public static partial class Joins
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string J(IEnumerable<string> s) => string.Join(";", s);
                    public static string Run()
                    {
                        var r = new List<string>();
                        var cs = new List<C> { new C { Id = 1, Name = "ann" }, new C { Id = 2, Name = "bob", Boss = 1 }, new C { Id = 3, Name = "cy", Boss = 1 }, new C { Id = 3, Name = "dup" } };
                        var os = new List<O> { new O { CId = 3, Total = 5, Tags = ["a", "b"] }, new O { CId = 1, Total = 7.5 }, new O { CId = 1, Total = 2, Tags = ["c"] }, new O { CId = 9 } };
                        r.Add(J(cs.Join(os, c => c.Id, o => o.CId, (c, o) => c.Name + o.Total)));
                        r.Add(J(cs.GroupJoin(os, c => c.Id, o => o.CId, (c, g) => c.Name + g.Count() + g.Sum(o => o.Total))));
                        r.Add(J(cs.Join(cs, c => c.Boss, c => (int?)c.Id, (c, b) => c.Name + "<" + b.Name)));
                        r.Add(J(new[] { "a", "B" }.Join(new[] { "b", "A", "a" }, x => x, x => x, (x, y) => x + y, StringComparer.OrdinalIgnoreCase)));
                        var look = os.ToLookup(o => o.CId); r.Add(look.Count + "," + look[1].Count() + "," + look[77].Count() + "," + look.Contains(3) + "," + J(look.Select(g => g.Key + ":" + g.Count())));
                        var tags = os.ToLookup(o => o.CId, o => o.Total); r.Add(string.Join(",", tags[1])); foreach (var g in tags) r.Add(g.Key + "=" + g.Sum());
                        r.Add(M(() => J(cs.Join((List<O>)null!, c => c.Id, o => o.CId, (c, o) => "")))); 
                        r.Add(J(from c in cs where c.Id > 1 orderby c.Id descending, c.Name.Length select c.Name));
                        r.Add(J(from c in cs join o in os on c.Id equals o.CId let t = o.Total * 2 where t > 4 select c.Name + t));
                        r.Add(J(from c in cs join o in os on c.Id equals o.CId into g select c.Name + g.Count()));
                        r.Add(J(from o in os from t in o.Tags let u = t + o.CId from z in new[] { 1, 2 } where z < 2 || o.CId == 1 select u + z));
                        r.Add(J(from c in cs group c.Name by c.Id into g orderby g.Key select g.Key + ":" + string.Join("+", g)));
                        r.Add(J(from c in cs join o in os on c.Id equals o.CId into g from o in g.DefaultIfEmpty() select c.Name + (o == null ? "-" : o.Total.ToString())));
                        r.Add((from ch in "hello" where ch != 'l' select ch).Count() + "," + (from c in cs select c).First().Name + "," + J(from g in from c in cs group c by c.Name.Length where g.Count() > 1 select g.Key.ToString()));
                        var list = new List<int> { 1, 2 }; var q = from x in list where x > 1 select x * 10; list.Add(3); r.Add(string.Join(",", q));
                        var ss = new List<S> { new S { X = 1 } }; var copy = (from s in ss select s).First(); copy.X = 9; r.Add(ss[0].X + "," + copy.X);
                        var d = new Deep { L = { 1, 2 }, In = { Name = "n", Boss = 4 }, D = { ["a"] = 1, ["b"] = 2 } };
                        r.Add(string.Join(",", d.L) + "|" + d.In.Id + d.In.Name + d.In.Boss + "|" + string.Join(",", d.D.Select(p => p.Key + p.Value)));
                        r.Add(M(() => new Deep { Next = { L = { 1 } } }.L.Count.ToString()));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Joins");
    }

#if NET10_0
    // .NET 9's and 10's.
    [Fact]
    public void Newer_linq_operators_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace M
            {
                [ClientOnly]
                public static partial class Newer
                {
                    private static string J(IEnumerable<string> s) => string.Join(";", s);
                    public static string Run()
                    {
                        int[] a = [1, 2, 3, 4, 4], b = [4, 2, 7, 2];
                        return J(a.LeftJoin(b, x => x, y => y, (x, y) => x + "-" + y)) + "\n" + J(a.RightJoin(b, x => x, y => y, (x, y) => x + "-" + y)) + "\n"
                            + J(new[] { "a", "b" }.LeftJoin(new[] { "b" }, x => x, y => y, (x, y) => x + (y ?? "null"))) + "\n"
                            + J(new[] { "x", "yy", "z", "X" }.CountBy(s => s.Length).Select(p => p.Key + "=" + p.Value)) + "\n" + J(new[] { "x", "X" }.CountBy(s => s, StringComparer.OrdinalIgnoreCase).Select(p => p.Key + p.Value)) + "\n"
                            + J(a.AggregateBy(x => x % 2, 10, (s, x) => s + x).Select(p => p.Key + "=" + p.Value)) + "\n" + J(a.AggregateBy(x => x % 2, k => k * 100, (s, x) => s + x).Select(p => p.Key + "=" + p.Value));
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Newer");
    }
#endif

    [Fact]
    public void Records_structs_and_tuples_compare_and_write_as_in_dotnet()
    {
        var (js, output) = Run("""
            namespace M
            {
                public record R(int A, string? B) { public double? C { get; init; } }
                public sealed record Tree(string Name, Tree? Left, R? Inner);
                public record struct Rs(int X, double Y);
                public struct Pt { public int X { get; set; } public double Y { get; set; } }
                public class K { public int Id { get; set; } }
                public record Holds(K Key, List<int> L);
                public record Empty();
                public record Base1(int Z); public sealed record Der(int Z, bool W) : Base1(Z);
                public enum Color { Red, Green = 5 }
                [Flags] public enum Fl { None = 0, A = 1, B = 2, AB = 3, C = 8 }
                [ClientOnly]
                public static partial class Vals
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static (int Sum, string Text) Two(int a, int b) => (a + b, a + "+" + b);
                    private static (double, (int, char)) Nest() => (1.5, (2, 'c'));
                    private static string Quad(int x, int y) => (x, y) switch { (0, 0) => "origin", (> 0, > 0) => "I", (_, 0) or (0, _) => "axis", var (a, b) when a == -b => "anti" + a, _ => "other" };
                    private static string Of(R? r) => r switch { (1, "x") => "1x", (var a, null) => "null" + a, R { C: > 2 } => "c", null => "none", _ => "rest" };
                    public static string Run()
                    {
                        var r = new List<string>();
                        R a = new(1, "x"), b = new(1, "x"), c = a with { C = 2 }; R? none = null;
                        r.Add((a == b) + "," + (a != b) + "," + (a == c) + "," + (none == null) + "," + (a == none) + "," + (none == none) + "," + a.Equals(b) + "," + a.Equals(null) + "," + (new R(1, null) == new R(1, "")));
                        r.Add(a + "|" + c + "|" + none + "|" + new Empty() + "|" + new Der(1, true) + "|" + $"{new Tree("t", new Tree("l", null, a), null)}");
                        r.Add((new Tree("t", new Tree("l", null, a), null) == new Tree("t", new Tree("l", null, b), null)) + "," + (new Tree("t", null, a) == new Tree("t", null, c)));
                        var k = new K(); var l = new List<int>(); r.Add((new Holds(k, l) == new Holds(k, l)) + "," + (new Holds(k, l) == new Holds(new K(), l)) + "," + new Holds(k, l));
                        r.Add((new Rs(1, 2) == new Rs(1, 2)) + "," + new Rs(1, 2.5) + "," + new Rs(1, double.NaN).Equals(new Rs(1, double.NaN)) + "," + (new Rs(0, 0.0) == new Rs(0, -0.0)) + "," + new Pt { X = 1 }.Equals(new Pt { X = 1 }) + "," + new Pt());
                        var list = new List<R> { a, c, b }; r.Add(list.IndexOf(b) + "," + list.LastIndexOf(b) + "," + list.Contains(new R(1, "x") { C = 2 }) + "," + list.Remove(b) + "," + list.Count + "," + list.Distinct().Count() + "," + Array.IndexOf(new[] { new Pt { X = 3 } }, new Pt { X = 3 }));
                        var d = new Dictionary<(int, string), int> { [(1, "a")] = 1 }; d[(1, "a")]++; d.TryAdd((2, "a"), 9);
                        r.Add(d.Count + "," + d[(1, "a")] + "," + M(() => d[(7, "q")].ToString()) + "," + string.Join(";", d.Keys) + "," + M(() => new Dictionary<R, int>()[a].ToString()));
                        r.Add(string.Join(";", new[] { (1, "x"), (1, "y"), (1, "x") }.GroupBy(t => t).Select(g => g.Key + "=" + g.Count())) + "|" + new HashSet<Pt> { new Pt { X = 1 }, new Pt { X = 1 } }.Count);
                        r.Add(string.Join(";", new[] { 1, 2, 3 }.GroupBy(x => new { Odd = x % 2 == 1, Big = x > 2 }).Select(g => g.Key + ":" + g.Count())));
                        r.Add(string.Join(";", from x in new[] { 1, 2 } join y in new[] { 2, 3 } on new { N = x } equals new { N = y } select x + y) + "|" + new[] { a, b }.SequenceEqual(new[] { b, a }) + "|" + new[] { a }.Union(new[] { b, c }).Count() + "|" + new[] { a, c }.ToLookup(x => x)[b].Count());
                        // Text.
                        var col = Color.Green; Color? cn = null; var fl = Fl.A | Fl.C; r.Add(col + "," + $"{col}" + "," + cn + "," + (Color)3 + "," + col.ToString() + "," + fl + "," + (Fl.A | Fl.B) + "," + (Fl)16 + "," + string.Join(",", new[] { Color.Red, Color.Green }) + "," + $"{col,8}|");
                        r.Add((1, "a", (string?)null, 1.5, 'c', true, 0.1f, Color.Red) + "|" + new { A = 1, B = (string?)null, C = new { D = 2.5 } } + "|" + new Pt() + "|" + k + "|" + l + "|" + new int[0]);
                        // Tuples.
                        var t = Two(1, 2); var u = t; u.Sum = 9; var (s, text) = Two(3, 4); (int p, var q) = (5, "q"); r.Add(t.Sum + t.Text + u.Item1 + t.Item2 + s + text + p + q);
                        int i = 1, j = 2; (i, j) = (j, i); var arr = new[] { 1, 2, 3 }; (arr[0], arr[2]) = (arr[2], arr[0]); var ls = new List<int> { 7, 8 }; (ls[0], _) = (ls[1], 0); r.Add(i + "," + j + "," + string.Join(",", arr) + "," + ls[0]);
                        var (x1, (y1, z1)) = Nest(); r.Add(x1 + "," + y1 + z1 + "," + Nest() + "," + ((1, 2) == (1, 2)) + "," + ((1, "a") != (1, "b")) + "," + ((double.NaN, 1) == (double.NaN, 1)) + "," + (double.NaN, 1).Equals((double.NaN, 1)));
                        foreach (var (key, value) in new Dictionary<string, int> { ["k"] = 1, ["m"] = 2 }) r.Add(key + value);
                        foreach (var (n, m) in new List<(int, string)> { (1, "one") }) r.Add(n + m);
                        var (ra, rb) = a; r.Add(ra + rb); var fs = new List<Func<int>>(); foreach (var (v, _) in new[] { (1, 0), (2, 0) }) fs.Add(() => v); r.Add(string.Join(",", fs.Select(f => f())));
                        r.Add(Quad(0, 0) + Quad(1, 1) + Quad(0, 5) + Quad(3, -3) + Quad(-1, -2) + "|" + Of(new R(1, "x")) + Of(new R(2, null)) + Of(new R(2, "z") { C = 3 }) + Of(null) + Of(new R(3, "")));
                        (int A, Pt P) st = (1, new Pt { X = 1 }); var st2 = st; st2.P = new Pt { X = 5 }; var pc = st.P; pc.X = 7; r.Add(st.P.X + "," + st2.P.X + "," + default((int, string)) + "," + st.Equals((1, new Pt { X = 1 })));
                        r.Add(string.Join(";", new[] { 1, 2 }.Zip(new[] { "a", "b", "c" })) + "|" + (("a", 1) is ("a", > 0)) + "," + ((object?)null == null));
                        if (Two(1, 1) is (var ps, { Length: 3 } pt)) r.Add(ps + pt);
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Vals");
    }

    [Fact]
    public void Longs_and_decimals_calculate_as_in_dotnet()
    {
        if (Environment.Version.Major < 9) return; // the script does what .NET 10 does: .NET 8 doesn't saturate (long)1e30
        var (js, output) = Run("""
            using System.Globalization;
            namespace M
            {
                public class Line { public long Id { get; set; } = 7; public decimal Price { get; set; } = 1.10m; public decimal? Off { get; set; } public ulong U { get; set; } public int Qty { get; set; } }
                public record Money(decimal Amount, long Ref);
                [ClientOnly]
                public static partial class Wide
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static long L(long x) => x; private static double F(double x) => x;
                    private static decimal D(decimal x) => x;
                    private static string Tier(decimal d) => d switch { < 0 => "neg", 0 => "zero", 1.5m => "1.5", > 100 and <= 1000m => "big", _ => "mid" };
                    private static string Case(long n) { switch (n) { case 5: return "five"; case long.MaxValue: return "max"; default: return "other"; } }
                    private static string CaseD(decimal n) { switch (n) { case 5: return "five"; case 1.10m: return "1.1"; default: return "other"; } }
                    public static string Run()
                    {
                        var r = new List<string>();
                        long a = 5, b = long.MaxValue, c = -7; int i = 3; ulong u = ulong.MaxValue; long? n = null; var mixed = a + i;
                        r.Add(a + b + "," + (a * c) + "," + (c / 2) + "," + (c % 3) + "," + (a - b * 2) + "," + mixed + "," + (u + 2) + "," + (i * a) + "," + -c + "," + ~a + "," + (a & 4 | 8 ^ c) + "," + (a << 62) + "," + (c >> 1) + "," + (c >>> 60) + "," + (u >> 63) + "," + (a << 65));
                        r.Add(M(() => (a / L(0)).ToString()) + M(() => (long.MinValue / L(-1)).ToString()) + M(() => Math.Abs(long.MinValue).ToString()));
                        a++; ++a; a += 10; a *= 2; a -= i; a /= 3; a <<= 2; a %= 7; n ??= 4; n += 1; n++; var post = n++; r.Add(a + "," + n + "," + post + "," + (n > 3) + "," + (a == 5) + "," + (a < i) + "," + (b > 1.5) + "," + (L(5) == 5));
                        r.Add((int)b + "," + (byte)L(300) + "," + (double)b + "," + (float)b + "," + (short)L(70000) + "," + (long)F(1e30) + "," + (long)F(double.NaN) + "," + (ulong)F(-5) + "," + (long)F(-1e30) + "," + (long)-2.9 + "," + (ulong)3.7 + "," + (ulong)L(-1) + "," + (uint)L(-1) + "," + (char)L(65) + "," + (long)'a' + "," + (float)L(9007199791611905) + "," + (a + 0.5));
                        r.Add(b.ToString("N0", CultureInfo.InvariantCulture) + "," + b.ToString("X", CultureInfo.InvariantCulture) + "," + L(-1).ToString("x") + "," + c.ToString("D5") + "," + FormattableString.Invariant($"{b:F2}|{c,5}|{u:N0}"));
                        r.Add(long.Parse("-9223372036854775808") + "," + M(() => long.Parse("9223372036854775808").ToString()) + "," + M(() => long.Parse("1.5").ToString()) + "," + (long.TryParse("12", out var p) ? p : -1) + "," + (long.TryParse("x", out var q) ? "y" : "n" + q) + "," + ulong.Parse("18446744073709551615") + "," + M(() => ulong.Parse("-1").ToString()));
                        r.Add(Math.Max(a, b) + "," + Math.Min(a, 2) + "," + Math.Sign(c) + "," + Math.Clamp(b, 1, 9) + "," + a.CompareTo(b) + "," + a.Equals(a) + "," + Case(5) + Case(long.MaxValue) + Case(1));
                        decimal x = 1.10m, y = 3, z = 0.1m + 0.2m; decimal? dn = null; decimal t = 0;
                        r.Add(x + "," + z + "," + (z == 0.3m) + "," + (x * y) + "," + (x / y) + "," + (10m / 4) + "," + (1.00m / 2) + "," + (x % 0.3m) + "," + (x - 1.10m) + "," + -x + "," + (x + i) + "," + (y / 7) + "," + (2m / 3) + "," + 1.0m + "," + 100m / 3m * 3m + "," + (1.10m == 1.1m) + "," + 79228162514264337593543950335m);
                        r.Add(M(() => (D(decimal.MaxValue) + 1).ToString()) + M(() => (D(1) / D(0)).ToString()) + M(() => ((int)D(3e9m)).ToString()) + M(() => ((decimal)double.Parse("1E+30", CultureInfo.InvariantCulture)).ToString()) + M(() => ((byte)D(300)).ToString()));
                        t += x; t *= 2; t -= 1; t /= 4; t++; dn = t; dn += 1; dn = dn * null; r.Add(t + "," + (dn is null) + "," + (dn == null) + "," + (dn > 1) + "," + (dn ?? 9.50m) + "," + (dn == 1m));
                        r.Add((int)D(-3.9m) + "," + (long)D(3.9m) + "," + (double)x + "," + (float)D(0.1m) + "," + (decimal)0.1 + "," + (decimal)1.1f + "," + (decimal)123456789012345678.0 + "," + (decimal)(1.0 / 3) + "," + (decimal)L(5) + "," + (decimal)'a' + "," + (char)D(66) + "," + (decimal)1e-20 + "," + (decimal)100.0);
                        r.Add(Math.Round(2.345m, 2) + "," + Math.Round(2.5m) + "," + Math.Round(-2.5m, MidpointRounding.AwayFromZero) + "," + Math.Round(1.005m, 2, MidpointRounding.AwayFromZero) + "," + Math.Floor(-1.5m) + "," + Math.Ceiling(1.2m) + "," + Math.Truncate(-1.9m) + "," + Math.Abs(-1.50m) + "," + Math.Max(1.0m, 1.00m) + "," + Math.Min(1.0m, 1.00m) + "," + Math.Sign(-2m) + "," + decimal.Round(1.55m, 1) + "," + decimal.Floor(1.9m) + "," + Math.Round(1.1m, 5) + "," + Math.Clamp(5m, 1, 2.50m));
                        r.Add(x.ToString("F1", CultureInfo.InvariantCulture) + "," + 1234567.895m.ToString("N2", CultureInfo.InvariantCulture) + "," + FormattableString.Invariant($"{-0.005m:F2}|{0.125m:F2}|{x,8:F3}|{1e20m:N0}|{12345678901234567890.123456789m:N5}") + "," + D(-0.0m) + "," + (0m * -1));
                        r.Add(decimal.Parse("1,234.50", CultureInfo.InvariantCulture) + "," + decimal.Parse(" -0.10 ", CultureInfo.InvariantCulture) + "," + M(() => decimal.Parse("x").ToString()) + "," + (decimal.TryParse("1.23", CultureInfo.InvariantCulture, out var dp) ? dp : 0) + "," + (decimal.TryParse("", out var dq) ? "y" : "n" + dq) + "," + decimal.Parse("0.12345678901234567890123456785", CultureInfo.InvariantCulture) + "," + M(() => decimal.Parse("99999999999999999999999999999").ToString()));
                        r.Add(Tier(-1) + Tier(0.0m) + Tier(1.50m) + Tier(1000) + Tier(2) + "," + CaseD(5.0m) + CaseD(1.1m) + CaseD(2));
                        var ls = new List<Line> { new Line { Id = 3, Price = 2.50m, Qty = 2 }, new Line { Id = 9007199254740993, Price = 0.1m, Qty = 3, Off = 0.05m }, new Line() };
                        r.Add(ls.Sum(l => l.Price * l.Qty) + "," + ls.Sum(l => l.Id) + "," + ls.Average(l => l.Price) + "," + ls.Max(l => l.Price) + "," + ls.Min(l => l.Id) + "," + ls.Sum(l => l.Off) + "," + string.Join(";", ls.OrderBy(l => l.Price).Select(l => l.Id)) + "," + ls.MaxBy(l => l.Id)!.Id + "," + new[] { 1L, 2 }.Average() + "," + M(() => new[] { long.MaxValue, 1 }.Sum().ToString()));
                        var ds = new List<decimal> { 1.10m, 0.5m, 1.1m, -2 }; ds.Sort(); r.Add(string.Join(",", ds) + "|" + ds.Contains(1.10m) + "," + ds.IndexOf(0.50m) + "," + ds.Distinct().Count() + "|" + new HashSet<decimal> { 1.0m, 1.00m }.Count + "|" + string.Join(",", new[] { 5L, 1, 3 }.OrderDescending()));
                        var byId = new Dictionary<long, string> { [5] = "a" }; byId[5L] += "b"; var byD = new Dictionary<decimal, int> { [1.0m] = 1 }; r.Add(byId[5] + "," + M(() => byId[6]) + "," + byD[1.00m] + "," + M(() => byD[2.50m].ToString()) + "," + (new Money(1.0m, 2) == new Money(1.00m, 2)) + "," + new Money(1.50m, 2) + "," + ((1.0m, 2L) == (1.00m, 2L)));
                        int[] arr = { 1, 2 }; long total = 0; foreach (var v in arr) total += v; foreach (long w in arr) total += w; r.Add(total + "," + default(long) + "," + default(decimal) + "," + (L(3) is 3) + "," + (D(3) is 3.0m or 4) + "," + $"{total}|{x}" + "," + string.Join(",", new[] { 1.50m, 2 }) + "," + new Line().Price + new Line().Id);
                        // The same pseudo-random numbers on both sides.
                        long seed = 12345; long Next() { seed = seed * 6364136223846793005 + 1442695040888963407; return seed; }
                        decimal Rnd() { var m = (decimal)(Next() >> (int)((Next() & 31) + 8)); var k = (int)(Next() >>> 60); for (var j = 0; j < k; j++) m /= 10; if ((Next() & 7) == 0) m *= 1234567890123456789m; return m; }
                        for (var k = 0; k < 250; k++)
                        {
                            var d1 = Rnd(); var d2 = Rnd(); long l1 = Next() >> (int)(Next() & 63), l2 = Next() >> (int)(Next() & 63);
                            r.Add(M(() => (d1 + d2).ToString()) + " " + M(() => (d1 - d2).ToString()) + " " + M(() => (d1 * d2).ToString()) + " " + M(() => (d1 / d2).ToString()) + " " + M(() => (d1 % d2).ToString()) + " " + Math.Round(d1, k % 6) + " " + ((double)d1).ToString("E16", CultureInfo.InvariantCulture) + " " + (float)d2 + " " + M(() => ((decimal)((double)d1 / 3)).ToString()) + " " + M(() => ((decimal)((float)l1 / 7)).ToString()) + " " + (d1 < d2)
                                + " " + (l1 + l2) + " " + l1 * l2 + " " + (l2 == 0 ? 0 : l1 / l2) + " " + (l2 == 0 ? 0 : l1 % l2) + " " + (l1 ^ l2) + " " + ((double)l1).ToString("E16", CultureInfo.InvariantCulture) + " " + (float)l1 + " " + (long)((double)l1 * 3) + " " + (int)l1);
                        }
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Wide");
    }

    [Fact]
    public void Custom_and_other_standard_formats_write_as_dotnet_does()
    {
        var (js, output) = Run("""
            using System.Globalization;
            namespace M
            {
                public enum Hue { Red, Blue = 4 }
                [ClientOnly]
                public static partial class Custom
                {
                    public static string Run()
                    {
                        var r = new List<string>(); var c = CultureInfo.InvariantCulture;
                        double[] ds = [0, -0.0, 1, 0.125, -0.125, 2.5, 1.005, -0.004, 1234567.891, 0.00012345, 1e21, -1e-9, 999.995, 123456789012345678, double.NaN, double.NegativeInfinity, 0.5, 9.99];
                        foreach (var d in ds)
                            r.Add(d.ToString("0.00", c) + "|" + d.ToString("#,##0.##", c) + "|" + d.ToString("0", c) + "|" + d.ToString("#", c) + "|" + d.ToString("000.0", c) + "|" + d.ToString("#.##%", c) + "|" + d.ToString("0.0#;(0.0#);zero", c) + "|" + d.ToString("0.###E+0", c) + "|" + d.ToString("00.0e-000", c) + "|" + d.ToString("#,##0,.0K", c) + "|" + d.ToString("$#,##0.00;-$#,##0.00", c)
                                + "|" + d.ToString("E", c) + "|" + d.ToString("e2", c) + "|" + d.ToString("E0", c) + "|" + d.ToString("P", c) + "|" + d.ToString("P0", c) + "|" + d.ToString("C", CultureInfo.InvariantCulture) + "|" + d.ToString("C0", CultureInfo.InvariantCulture) + "|" + d.ToString("N", c) + "|" + d.ToString("F", c) + "|" + d.ToString("'x'0\"y\"\\z", c) + "|" + d.ToString("0.0\u2030", c) + "|" + d.ToString("0;;", c) + "|" + d.ToString("(###) ###-####", c));
                        decimal[] ms = [0, 1.10m, -0.005m, 0.125m, 1234567.895m, -99.999m, 0.00m, 79228162514264337593543950335m, 1e-28m, -2.5m];
                        foreach (var d in ms)
                            r.Add(d.ToString("0.00", c) + "|" + d.ToString("#,##0.##", c) + "|" + d.ToString("0", c) + "|" + d.ToString("#.#", c) + "|" + d.ToString("0.0;(0.0);zero", c) + "|" + d.ToString("0.00E+00", c) + "|" + d.ToString("E3", c) + "|" + d.ToString("P1", c) + "|" + d.ToString("C", CultureInfo.InvariantCulture) + "|" + d.ToString("N", c) + "|" + d.ToString("G", c) + "|" + d.ToString("0.0000", c) + "|" + d.ToString("F0", c));
                        int[] ns = [0, 7, -7, 1234567, int.MinValue]; long[] ls = [0, -5, long.MaxValue, long.MinValue]; float[] fs = [0.1f, 1.005f, -2.5f, 16777217f, 1e-10f];
                        foreach (var n in ns) r.Add(n.ToString("0000", c) + "|" + n.ToString("#,#", c) + "|" + n.ToString("0.0", c) + "|" + n.ToString("P0", c) + "|" + n.ToString("E2", c) + "|" + n.ToString("C2", CultureInfo.InvariantCulture) + "|" + n.ToString("+0;-0;0", c));
                        foreach (var n in ls) r.Add(n.ToString("N0", c) + "|" + n.ToString("#,##0", c) + "|" + n.ToString("D3", c) + "|" + n.ToString("X", c) + "|" + n.ToString("x20", c) + "|" + n.ToString("E4", c) + "|" + n.ToString("0,,.00M", c));
                        foreach (var f in fs) r.Add(f.ToString("0.00", c) + "|" + f.ToString("0.0000000000", c) + "|" + f.ToString("E3", c) + "|" + f.ToString("P2", c) + "|" + f.ToString("F3", c));
                        double? none = null; r.Add(FormattableString.Invariant($"[{none:0.0}]{1.5:0.00}{2m:C}{Hue.Blue:D}{Hue.Red:G}{(Hue)9:D}{1234.5,10:#,##0.0}|"));
                        // A language's own digits: three for F, N and P when none are given.
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Custom");
    }

    // A long's and a decimal's digits come and go through JSON as they are: compared with System.Text.Json reading and
    // writing the same text.
    [Fact]
    public void Longs_and_decimals_are_read_from_and_written_to_json_as_dotnet_does()
    {
        var (js, output) = Run("""
            using System.Text.Json;
            namespace M
            {
                public class Sub { public decimal Amount { get; set; } = 9.90m; public List<long> Ids { get; set; } = new(); }
                public class Row
                {
                    public long Id { get; set; } = -1; public decimal Price { get; set; } public ulong Big { get; set; } public long? Opt { get; set; } public decimal? Off { get; set; } = 2.50m;
                    public double D { get; set; } public int N { get; set; } public float F { get; set; } public string? S { get; set; } public Sub? Sub { get; set; } public Dictionary<string, decimal>? Map { get; set; } public Dictionary<int, long>? Ks { get; set; } public List<decimal>? Ds { get; set; }
                }
                [ClientOnly]
                public static partial class Js1
                {
                    public static string Show(Row? r) => r is null ? "null" : string.Join("|", new[] { r.Id + "", r.Price + "", r.Big + "", r.Opt + "", r.Off + "", r.D + "", r.N + "", r.F + "", r.S ?? "-", r.Sub is null ? "-" : r.Sub.Amount + ":" + string.Join(",", r.Sub.Ids), r.Map is null ? "-" : string.Join(",", r.Map.Select(p => p.Key + p.Value)), r.Ds is null ? "-" : string.Join(",", r.Ds), r.Ks is null ? "-" : string.Join(",", r.Ks.Select(p => p.Key + "=" + p.Value)), (r.Price * 2 + r.Id) + "" });
                    public static async Task<string> Read(string url) { try { return Show(await Http.GetJson<Row>(url)); } catch (Exception e) { return "!" + e.Message; } }
                    public static async Task<string> ReadLong(string url) { try { return await Http.GetJson<long>(url) + ""; } catch (Exception e) { return "!" + e.Message; } }
                    public static async Task Send(string url) { var r = await Http.GetJson<Row>(url); await Http.PostJson("post", r!); await Http.PostJson("post", new[] { 1L, long.MaxValue }); await Http.PostJson("post", new { A = 1.10m, B = "1.10" }); }
                }
                public static class Net
                {
                    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { var i = e.Message.IndexOf(" | LineNumber"); return "!" + (i < 0 ? e.Message : e.Message[..i] + "."); } }
                    public static string Read(string json) => M(() => Js1.Show(JsonSerializer.Deserialize<Row>(json, Web)));
                    public static string ReadLong(string json) => M(() => JsonSerializer.Deserialize<long>(json, Web) + "");
                    public static string Send(string json) => JsonSerializer.Serialize(JsonSerializer.Deserialize<Row>(json, Web), Web) + "\n" + JsonSerializer.Serialize(new[] { 1L, long.MaxValue }, Web) + "\n" + JsonSerializer.Serialize(new { A = 1.10m, B = "1.10" }, Web);
                }
            }
            """);
        js.Execute("""globalThis.bodies = []; globalThis.fetch = (url, init) => { if (url === "post") bodies.push(init.body); return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve(JSON.parse(url)), text: () => Promise.resolve(url) }); };""");
        using var stream = new System.IO.MemoryStream();
        Assert.True(output.Emit(stream).Success);
        var net = System.Reflection.Assembly.Load(stream.ToArray()).GetType("M.Net")!;
        InCulture("", () =>
        {
            foreach (var json in new[]
            {
                """{"id":9007199254740993,"price":1.10,"big":18446744073709551615,"opt":null,"off":null,"d":1.10,"n":5,"f":0.1,"s":"1.10 \"9007199254740993\" x","sub":{"amount":0.10,"ids":[1,9223372036854775807]},"map":{"a":1.0,"b":2},"ds":[1.50,2e2,1E-3]}""",
                """{}""", """{"id":"12","price":"1.50","big":"7","opt":5}""", """{"price":79228162514264337593543950335}""", """{"price":79228162514264337593543950336}""", """{"id":1.5}""", """{"id":9223372036854775808}""", """{"big":-1}""",
                """{"price":true}""", """{"price":0.12345678901234567890123456789012345}""", """{"price":-0.0,"id":-5}""", """{"id":1e2}""", """{"price":1e400}""", """{"map":{"a":"x"}}""", """{"map":{"10":1,"b":2,"2":3,"b":4.0},"ks":{"7":1,"-1":2,"3":9007199254740993}}""", """{"ks":{"x":1}}""", """{"ks":{"1.0":1}}""", """{"ks":{"99999999999":1}}""", """{"ks":{"05":1," 1":2}}""", """{"map":{"a b":true}}""", """{"ds":[1,null]}""", """{"n":1.0}""", """{"d":123456789012345678901,"f":1e-3}""", """{"price":1e2,"off":-1.5e-3}""", """{"price":100000000000000000000.10}""", "null",
            })
                Assert.Equal(json + "\n" + net.GetMethod("Read")!.Invoke(null, new object[] { json }), json + "\n" + Call(js, "BlazorAutoGen['M.Js1'].Read(" + System.Text.Json.JsonSerializer.Serialize(json) + ")").AsString());
            foreach (var json in new[] { "9007199254740993", "-1", "null", "\"5\"", "1.0", "true" })
                Assert.Equal(json + net.GetMethod("ReadLong")!.Invoke(null, new object[] { json }), json + Call(js, "BlazorAutoGen['M.Js1'].ReadLong('" + json + "')").AsString());
            var sent = """{"id":9007199254740993,"price":1.10,"big":18446744073709551615,"off":-0.50,"s":"\u0001 5","sub":{"ids":[3]},"map":{"10":1.0,"b":2,"2":3},"ks":{"5":1,"1":2},"ds":[1.50]}""";
            Call(js, "BlazorAutoGen['M.Js1'].Send(" + System.Text.Json.JsonSerializer.Serialize(sent) + ")");
            Assert.Equal((string)net.GetMethod("Send")!.Invoke(null, new object[] { sent })!, js.Evaluate("bodies.join('\\n')").AsString());
        });
    }

    // A library gets plain numbers, objects and arrays, not the script's own BigInt, decimals and dictionaries; what it gives is
    // made into them again.
    [Fact]
    public void A_library_gets_and_gives_plain_values_for_longs_decimals_and_dictionaries()
    {
        var (js, _) = Run("""
            public class Row { public long Id { get; set; } public decimal Price { get; set; } public Dictionary<string, long> Map { get; set; } = new(); }
            [ClientOnly]
            public static partial class Lib
            {
                public static async Task<string> Go()
                {
                    var lib = JsObject.Global("lib");
                    long id = 5; var row = new Row { Id = 7, Price = 1.50m, Map = { ["a"] = 1 } };
                    var seen = lib.Call<string>("show", id, 1.25m, row, new Dictionary<string, decimal> { ["k"] = 2.50m }, new HashSet<int> { 1, 2 }, new[] { 1L, 2 });
                    long back = lib.Call<long>("echo", id); decimal d = lib.Get<decimal>("price"); var r = await lib.CallAsync<Row>("later", row); long? none = lib.Get<long?>("nothing");
                    return seen + "|" + (back + 1) + "|" + (d * 2) + "|" + (r.Id + r.Map["a"]) + "|" + (none is null);
                }
            }
            """);
        js.Execute("globalThis.lib = { show: (...a) => JSON.stringify(a), echo: x => x, price: 0.5, later: r => Promise.resolve(r) };");
        Assert.Equal("""[5,1.25,{"id":7,"price":1.5,"map":{"a":1}},{"k":2.5},[1,2],[1,2]]|6|1.0|8|True""", Call(js, "BlazorAutoGen['Lib'].Go()").AsString());
    }

    [Fact]
    public void Dates_and_times_give_what_dotnet_gives()
    {
        if (Environment.Version.Major < 9) return; // the script does what .NET 10 does: .NET 8 leaves the text out of ParseExact's message
        var (js, output) = Run("""
            using System.Globalization;
            namespace M
            {
                public class Ev { public DateTime At { get; set; } public TimeSpan For { get; set; } = TimeSpan.FromMinutes(5); public DateOnly Day { get; set; } public TimeOnly From { get; set; } public DateTimeOffset? Off { get; set; } public Guid Id { get; set; } }
                public record When(DateTime At, TimeSpan For);
                [ClientOnly]
                public static partial class Dates
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string I(DateTime d) => d.ToString("O", CultureInfo.InvariantCulture);
                    private static string Season(DateTime d) => d switch { { Month: 12 or 1 or 2 } => "winter", { DayOfWeek: DayOfWeek.Sunday } => "sunday", { Year: > 2024 } => "later", _ => "other" };
                    public static string Run()
                    {
                        var r = new List<string>(); var c = CultureInfo.InvariantCulture;
                        var d = new DateTime(2024, 2, 29, 13, 5, 9, 87); var u = new DateTime(2024, 12, 31, 23, 59, 59, DateTimeKind.Utc); var z = default(DateTime);
                        r.Add(I(d) + "|" + I(u) + "|" + I(z) + "|" + I(DateTime.MaxValue) + "|" + I(new DateTime(638000000000000000)) + "|" + I(new DateTime(1900, 3, 1)) + "|" + I(DateTime.UnixEpoch));
                        r.Add(d.Year + "," + d.Month + "," + d.Day + "," + d.Hour + "," + d.Minute + "," + d.Second + "," + d.Millisecond + "," + d.Ticks + "," + d.DayOfYear + "," + d.DayOfWeek + "," + (int)u.DayOfWeek + "," + u.Kind + "," + d.TimeOfDay + "," + I(d.Date) + "," + u.DayOfYear);
                        foreach (var n in new[] { 0, 1, -1, 12, -13, 25, 1000 }) r.Add(I(d.AddMonths(n)) + I(d.AddDays(n)) + I(d.AddYears(n)) + I(d.AddHours(n * 1.5)) + I(d.AddMinutes(-n)) + I(d.AddSeconds(n / 3.0)) + I(d.AddMilliseconds(n + 0.12345)) + I(d.AddDays(n * 0.1)) + I(d.AddTicks(n)));
                        r.Add(M(() => I(DateTime.MaxValue.AddDays(1))) + M(() => I(z.AddTicks(-1))) + M(() => I(d.AddDays(1e9))) + M(() => I(d.AddMonths(200000))) + M(() => I(d.AddYears(9000))) + M(() => I(new DateTime(2023, 2, 29))) + M(() => I(new DateTime(2023, 1, 1, 24, 0, 0))) + M(() => DateTime.DaysInMonth(2023, 13).ToString()) + M(() => I(new DateTime(-1))) + M(() => DateTime.IsLeapYear(0).ToString()));
                        var span = u - d; r.Add(span + "," + span.TotalDays.ToString("F6", c) + "," + span.Days + "," + span.Hours + "," + span.Milliseconds + "," + (d < u) + (d > u) + (d == new DateTime(2024, 2, 29, 13, 5, 9, 87)) + (d != u) + (d <= d) + "," + I(d + span) + "," + I(u - TimeSpan.FromHours(1)) + "," + d.CompareTo(u) + d.Equals(d) + "," + DateTime.DaysInMonth(2024, 2) + DateTime.IsLeapYear(1900));
                        DateTime? none = null; DateTime? some = d; r.Add((none < d) + "," + (none == null) + "," + (some == d) + "," + ((some - d) == TimeSpan.Zero) + "," + (none - d is null) + "," + none + "|" + (some?.Year ?? 0) + "," + (none?.Year ?? -1) + "," + (some > z));
                        d += TimeSpan.FromDays(1); d -= new TimeSpan(1, 2, 3); r.Add(I(d));
                        foreach (var f in new[] { "d", "D", "t", "T", "f", "F", "g", "G", "M", "Y", "O", "s", "u", "R", "yyyy-MM-dd", "dd/MM/yyyy HH:mm", "ddd, d MMM yy h:mm:ss tt", "dddd dd MMMM", "H:m:s.fff", "HH:mm:ss.FFFF", "yyyyMMdd'T'HHmmss\\Z", "%d", "%M", "%h", "%t", "h 'o''clock'", "MMMM yyyy", "yyy y", "gg K", "\"at\" HH" })
                            r.Add(f + "=" + M(() => d.ToString(f, c)) + "|" + M(() => u.ToString(f, c)) + "|" + M(() => z.ToString(f, c)));
                        r.Add(M(() => d.ToString("Q", c)) + "|" + d.ToString(c) + "|" + FormattableString.Invariant($"{d:yyyy}|{d}|{d,25:s}|{span:hh\\:mm}|{span}") + "|" + none?.ToString("d", c) + "|");
                        // TimeSpan.
                        TimeSpan[] ts = [TimeSpan.Zero, new(1, 2, 3), new(1, 2, 3, 4, 5), new(-1, -30, 0), TimeSpan.FromTicks(1), TimeSpan.MaxValue, TimeSpan.MinValue, TimeSpan.FromSeconds(90), TimeSpan.FromMinutes(1.5), TimeSpan.FromHours(-25.25), TimeSpan.FromMilliseconds(1.5), TimeSpan.FromDays(2)];
                        foreach (var t in ts) r.Add(t + "|" + t.ToString("c") + "|" + t.ToString("g", c) + "|" + t.ToString("G", c) + "|" + t.ToString(@"d\.hh\:mm\:ss\.fff") + "|" + t.ToString("%h") + "|" + t.ToString("mm'm'") + "|" + t.TotalHours.ToString("R", c) + "|" + t.TotalSeconds.ToString("R", c) + "|" + t.Days + "," + t.Hours + "," + t.Minutes + "," + t.Seconds + "," + t.Milliseconds + "|" + M(() => t.Negate().ToString()) + M(() => t.Duration().ToString()) + "|" + M(() => (t * 1.5).ToString()) + M(() => (t / 3).ToString()) + "|" + t.CompareTo(TimeSpan.FromMinutes(1)));
                        r.Add(M(() => (TimeSpan.MaxValue + TimeSpan.FromTicks(1)).ToString()) + M(() => TimeSpan.FromDays(1e20).ToString()) + M(() => TimeSpan.FromSeconds(double.NaN).ToString()) + (ts[1] + ts[2]) + (ts[1] - ts[2]) + -ts[1] + (ts[2] / ts[1]).ToString("R", c) + (2 * ts[1]) + (ts[1] > ts[0]) + (ts[1] == new TimeSpan(1, 2, 3)));
                        // DateOnly, TimeOnly.
                        var day = new DateOnly(2024, 2, 29); var at = new TimeOnly(23, 30); r.Add(day.ToString("O", c) + "|" + day.ToString("d", c) + "|" + day.ToString("dddd d MMMM", c) + "|" + day.AddDays(1).ToString("yyyy-MM-dd", c) + "|" + day.AddMonths(12).ToString("O") + "|" + day.AddYears(1).DayNumber + "|" + day.DayOfWeek + "|" + (day < DateOnly.FromDateTime(u)) + (day == new DateOnly(2024, 2, 29)) + "|" + I(day.ToDateTime(at)) + "|" + day.Year + day.Month + day.Day + "|" + M(() => day.ToString("HH", c)) + M(() => new DateOnly(2023, 2, 30).ToString()));
                        r.Add(at.ToString("O", c) + "|" + at.ToString("t", c) + "|" + at.AddHours(1).ToString("HH:mm:ss", c) + "|" + (at - new TimeOnly(1, 0)) + "|" + (new TimeOnly(1, 0) - at) + "|" + at.IsBetween(new TimeOnly(22, 0), new TimeOnly(2, 0)) + (at > new TimeOnly(1, 2, 3)) + "|" + at.Hour + at.Minute + at.Second + "|" + TimeOnly.FromDateTime(d).ToString("HH:mm:ss.fff", c) + "|" + at.Add(TimeSpan.FromMinutes(45)).ToString("h:mm tt", c) + M(() => new TimeOnly(24, 0).ToString()));
                        // DateTimeOffset.
                        var o = new DateTimeOffset(2024, 3, 5, 14, 7, 9, TimeSpan.FromHours(-5)); var o2 = o.ToOffset(TimeSpan.FromHours(5.5)); r.Add(o.ToString("O", c) + "|" + o2.ToString("O", c) + "|" + o.ToString(c) + "|" + (o == o2) + o.EqualsExact(o2) + "|" + o.ToString("R", c) + "|" + o.ToString("u", c) + "|" + o.ToUnixTimeSeconds() + "|" + o.ToUnixTimeMilliseconds() + "|" + DateTimeOffset.FromUnixTimeSeconds(-1).ToString("s", c) + "|" + o.Hour + o2.Hour + o.Offset + "|" + (o2 - o.AddDays(-1)) + "|" + I(o.UtcDateTime) + "|" + I(o.DateTime) + "|" + o.AddMonths(11).ToString("yyyy-MM-dd zzz z", c) + "|" + M(() => new DateTimeOffset(d, TimeSpan.FromHours(15)).ToString()) + "|" + new DateTimeOffset(u).ToString("o", c));
                        // The time zone of the machine, both ways.
                        foreach (var m in new[] { 1, 4, 7, 10 }) { var l = new DateTime(2024, m, 15, 12, 0, 0, DateTimeKind.Local); var w = new DateTime(2024, m, 15, 12, 0, 0); r.Add(I(l) + I(l.ToUniversalTime()) + I(w.ToLocalTime()) + I(w.ToUniversalTime()) + I(u.AddMonths(m).ToLocalTime()) + l.ToString("zzz", c) + new DateTimeOffset(w).ToString("O", c)); }
                        // ParseExact.
                        r.Add(I(DateTime.ParseExact("2024-02-29", "yyyy-MM-dd", c)) + I(DateTime.ParseExact("05/03/24 2:07 PM", "dd/MM/yy h:mm tt", c)) + I(DateTime.ParseExact("5 mar 2024", "d MMM yyyy", c)) + I(DateTime.ParseExact("2024-03-05T14:07:09.1234567", "O", c)) + I(DateTime.ParseExact("12:00 AM 2024", "hh:mm tt yyyy", c)) + "|" + DateOnly.ParseExact("20240229", "yyyyMMdd", c).DayNumber + "|" + TimeOnly.ParseExact("07:05", "HH:mm", c).Ticks + "|" + DateTimeOffset.ParseExact("2024-03-05 +02:00", "yyyy-MM-dd zzz", c).ToString("O", c));
                        foreach (var s in new[] { "2024-13-01", "2024-1-01", "2024-02-30", "", "2024-01-01 ", "x", "2024-01-01" }) r.Add(s + M(() => I(DateTime.ParseExact(s, "yyyy-MM-dd", c))) + (DateTime.TryParseExact(s, "yyyy-MM-dd", c, DateTimeStyles.None, out var p) ? I(p) : "no" + I(p)) + (DateOnly.TryParseExact(s, "yyyy-MM-dd", c, DateTimeStyles.None, out var q) ? q.DayNumber : -1) + M(() => DateOnly.ParseExact(s, "yyyy-MM-dd", c).ToString("O")) + M(() => TimeOnly.ParseExact(s, "HH:mm", c).ToString("O")));
                        r.Add(M(() => I(DateTime.ParseExact("Mon, 05 Mar 2024 00:00:00 GMT", "R", c))) + M(() => I(DateTime.ParseExact("25:00", "HH:mm", c))) + M(() => TimeOnly.ParseExact("25:00", "HH:mm", c).ToString("O")) + M(() => (-TimeSpan.MinValue).ToString()));
                        // In lists, dictionaries, records, patterns.
                        var es = new List<Ev> { new Ev { At = u, Day = day }, new Ev { At = d, For = TimeSpan.FromHours(1), Off = o }, new Ev() };
                        r.Add(string.Join(";", es.OrderBy(e => e.At).Select(e => e.At.Year)) + "|" + I(es.Max(e => e.At)) + "|" + es.Max(e => e.For) + "|" + es.GroupBy(e => e.At.Date).Count() + "|" + new List<DateTime> { u, d, u }.Distinct().Count() + "|" + new Dictionary<DateTime, int> { [u] = 1 }[new DateTime(2024, 12, 31, 23, 59, 59)] + "|" + new List<DateTime> { u, d }.IndexOf(d) + "|" + string.Join(";", new[] { u, d, z }.Order().Select(I)) + "|" + new Dictionary<DateOnly, int> { [day] = 3 }[new DateOnly(2024, 2, 29)] + "|" + (new When(d, ts[1]) == new When(d, ts[1])) + "|" + es.MinBy(e => e.At)!.At.Year + "|" + es.Count(e => e.At > z && e.Off == null));
                        r.Add(Season(u) + Season(d) + Season(new DateTime(2024, 3, 3)) + Season(new DateTime(2025, 3, 3)) + "|" + ((d, 1) == (d, 1)) + "|" + default(TimeSpan) + default(DateOnly).ToString("O") + "|" + Guid.Empty + new Ev().Id + (Guid.NewGuid() == Guid.NewGuid()) + Guid.NewGuid().ToString().Length + "|" + new Ev().For);
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Dates");
    }

    [Fact]
    public void Dates_and_times_are_read_from_and_written_to_json_as_dotnet_does()
    {
        if (Environment.Version.Major < 9) return; // the script does what .NET 10 does: .NET 8's System.Text.Json refuses "10:20" for a TimeSpan
        var (js, output) = Run("""
            using System.Text.Json;
            namespace M
            {
                public class Ev { public DateTime At { get; set; } = new DateTime(2020, 1, 2); public DateTimeOffset Off { get; set; } public TimeSpan For { get; set; } = TimeSpan.FromMinutes(5); public DateOnly Day { get; set; } public TimeOnly From { get; set; } public DateTime? Until { get; set; } public Guid Id { get; set; } }
                [ClientOnly]
                public static partial class Js2
                {
                    public static string Show(Ev? e) => e is null ? "null" : FormattableString.Invariant($"{e.At:O}|{(int)e.At.Kind}|{e.Off:O}|{e.For}|{e.Day:O}|{e.From:O}|{e.Until:O}|{e.Id}");
                    public static async Task<string> Read(string url) { try { return Show(await Http.GetJson<Ev>(url)); } catch (Exception e) { return "!" + e.Message; } }
                    public static async Task Send(string url) { var e = await Http.GetJson<Ev>(url); await Http.PostJson("post", e!); }
                }
                public static class Net
                {
                    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
                    public static string Read(string json) { try { return Js2.Show(JsonSerializer.Deserialize<Ev>(json, Web)); } catch (Exception e) { var i = e.Message.IndexOf(" | LineNumber"); return "!" + (i < 0 ? e.Message : e.Message[..i] + "."); } }
                    public static string Send(string json) => JsonSerializer.Serialize(JsonSerializer.Deserialize<Ev>(json, Web), Web);
                }
            }
            """);
        js.Execute("""globalThis.bodies = []; globalThis.fetch = (url, init) => { if (url === "post") bodies.push(init.body); return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve(JSON.parse(url)), text: () => Promise.resolve(url) }); };""");
        using var stream = new System.IO.MemoryStream();
        Assert.True(output.Emit(stream).Success);
        var net = System.Reflection.Assembly.Load(stream.ToArray()).GetType("M.Net")!;
        foreach (var json in new[]
        {
            "{}", """{"at":"2024-03-05T14:07:09","off":"2024-03-05T14:07:09+02:00","for":"1.02:03:04.5","day":"2024-02-29","from":"14:07:09.123","until":"2024-03-05"}""",
            """{"at":"2024-03-05T14:07:09Z","off":"2024-03-05T14:07:09Z","for":"-00:00:01","until":null}""", """{"at":"2024-07-05T14:07:09.1234567890-05:00","off":"2024-07-05T14:07","from":"23:59:59.9999999"}""", """{"at":"2024-03-05T14:07"}""", """{"at":"2024-03-05T14"}""",
            """{"at":"2024-3-5"}""", """{"at":"2024-02-30"}""", """{"at":5}""", """{"at":"2024-03-05 14:07:09"}""", """{"at":"2024-03-05T14:07:09+15:00"}""", """{"at":"2024-03-05T24:00:00"}""", """{"at":null}""", """{"at":"0001-01-01T00:00:00"}""", """{"at":"2024-03-05T14:07:09.1"}""",
            """{"for":"25:00:00"}""", """{"for":"10:20"}""", """{"for":"1:00:00"}""", """{"for":"x"}""", """{"for":"5"}""", """{"for":"-1"}""", """{"for":"1.5"}""", """{"for":"5.1:2:3"}""", """{"for":"1:60"}""", """{"for":"1:2:3."}""", """{"from":"1:5:3"}""", """{"from":"5"}""", """{"for":"10675199.02:48:05.4775807"}""", """{"day":"2024-02-30"}""", """{"day":"2024-02-29T00:00:00"}""", """{"from":"10:20"}""", """{"from":"24:00:00"}""", """{"from":"-01:00:00"}""", """{"id":"3F2504E0-4F89-11D3-9A0C-0305E82C3301"}""", """{"id":"x"}""",
        })
        {
            var expected = (string)net.GetMethod("Read")!.Invoke(null, new object[] { json })!;
            Assert.Equal(json + "\n" + expected, json + "\n" + Call(js, "BlazorAutoGen['M.Js2'].Read(" + System.Text.Json.JsonSerializer.Serialize(json) + ")").AsString());
            if (expected[0] == '!') continue;
            js.Execute("bodies.length = 0");
            Call(js, "BlazorAutoGen['M.Js2'].Send(" + System.Text.Json.JsonSerializer.Serialize(json) + ")");
            Assert.Equal((string)net.GetMethod("Send")!.Invoke(null, new object[] { json })!, js.Evaluate("bodies.join()").AsString());
        }
    }

    [Fact]
    public void Text_is_ordered_compared_and_found_by_the_culture_as_in_dotnet()
    {
        var (js, output) = Run("""
            namespace M
            {
                public class P { public string? Name { get; set; } public int N { get; set; } }
                [ClientOnly]
                public static partial class Coll
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string J(IEnumerable<string?> s) => string.Join(" ", s.Select(x => x ?? "null"));
                    public static string Run()
                    {
                        var r = new List<string>();
                        string?[] w = ["b", "a", "B", "A", "\u00e9", "e", "f", "co-op", "coop", "co op", null, "", "10", "9", "\u00e4", "z", "ss", "\u00df", "r\u00e9sum\u00e9", "resume", "Resume", "_x", "x"];
                        r.Add(J(w.OrderBy(x => x)) + "|" + J(w.OrderByDescending(x => x)) + "|" + J(w.Order(StringComparer.CurrentCultureIgnoreCase)) + "|" + J(w.OrderBy(x => x, StringComparer.InvariantCulture)) + "|" + J(w.Order(StringComparer.Ordinal)));
                        var l = new List<string> { "b", "A", "a", "\u00c4" }; l.Sort(); r.Add(J(l)); var a = new[] { "b", "A", "a" }; Array.Sort(a); r.Add(J(a) + a.Max() + a.Min() + w.Max() + w.Min());
                        var ps = new List<P> { new P { Name = "bob", N = 1 }, new P { Name = "Ann", N = 2 }, new P { Name = "ann", N = 3 }, new P { N = 4 } };
                        r.Add(string.Join(",", ps.OrderBy(p => p.Name).ThenBy(p => p.N).Select(p => p.N)) + "|" + string.Join(",", (from p in ps orderby p.Name descending select p.N)) + "|" + ps.MinBy(p => p.Name)!.N + ps.MaxBy(p => p.Name)!.N + "|" + ps.Max(p => p.Name) + ps.Min(p => p.Name));
                        ps.Sort((x, y) => string.Compare(x.Name, y.Name)); r.Add(string.Join(",", ps.Select(p => p.N)));
                        r.Add("a".CompareTo("B") + "," + "b".CompareTo(null) + "," + string.Compare("a", "A") + "," + string.Compare("a", "A", true) + "," + string.Compare(null, "a") + "," + string.Compare("a", "B", StringComparison.CurrentCulture) + "," + string.Compare("\u00e9", "e\u0301", StringComparison.InvariantCulture) + "," + "A".Equals("a", StringComparison.CurrentCultureIgnoreCase) + string.Equals("a", null, StringComparison.InvariantCulture));
                        r.Add("r\u00e9sum\u00e9".StartsWith("re\u0301") + "," + "resume".StartsWith("re") + "," + "abc".EndsWith("BC", StringComparison.CurrentCultureIgnoreCase) + "," + "abcabc".IndexOf("ca") + "," + "abcabc".LastIndexOf("ab") + "," + "abcabc".IndexOf("ab", 1) + "," + "abc".IndexOf("") + "abc".LastIndexOf("") + "," + "abc".IndexOf("x") + "," + "ABC".Contains("bc", StringComparison.InvariantCultureIgnoreCase) + "," + "e\u0301x".IndexOf("e") + "," + "so\u00adft".IndexOf("of") + "," + M(() => "a".StartsWith(null!).ToString()) + M(() => "a".IndexOf("a", 5).ToString()));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        InCulture("en-US", () => SameAsDotnet(js, output, "M.Coll"));
        InCulture("da-DK", () => SameAsDotnet(js, output, "M.Coll"));
    }

    [Fact]
    public void Members_type_tests_and_typed_catches_run_as_in_dotnet()
    {
        var (js, output) = Run("""
            namespace M
            {
                public interface IArea { double Area(); string Label { get; } }
                public abstract class Shape : IArea { public string Name { get; set; } = "s"; public abstract double Area(); public virtual string Kind() => "shape " + Name; public string Label => Kind() + ":" + Area(); public string Twice() => Label + Label; }
                public class Circle : Shape { public double R { get; set; } public override double Area() => R * R * 3; public override string Kind() => "circle " + base.Name; }
                public sealed class Ring : Circle { public double Hole { get; set; } public override double Area() { var full = R * R * 3; return full - Hole * Hole * 3; } }
                public class Box : Shape { public Box(double w, double h) { W = w; H = h; } public double W { get; } public double H { get; } public override double Area() => W * H; }
                public class Item { public int Qty { get; set; } public decimal Price { get; set; } public decimal Total => Qty * Price; public bool Big { get { if (Qty > 10) return true; return Total > 100; } } public Item Add(int n) { Qty += n; return this; } public decimal With(decimal rate, int digits = 2) => Math.Round(Total * (1 + rate), digits); public static Item Of(int q, decimal p) => new Item { Qty = q, Price = p }; public override string ToString() => $"{Qty}x{Price}"; }
                public struct Money { public Money(decimal a) { A = a; } public decimal A { get; } public static Money operator +(Money x, Money y) => new Money(x.A + y.A); public static Money operator -(Money x) => new Money(-x.A); public static bool operator >(Money x, Money y) => x.A > y.A; public static bool operator <(Money x, Money y) => x.A < y.A; public static implicit operator Money(decimal d) => new Money(d); public static explicit operator decimal(Money m) => m.A; public Money Half() => new Money(A / 2); }
                public class Node { public int V { get; set; } public Node? L { get; set; } public Node? R { get; set; } public int Sum => V + (L?.Sum ?? 0) + (R?.Sum ?? 0); public int Depth() => 1 + Math.Max(L?.Depth() ?? 0, R?.Depth() ?? 0); }
                public record Pt(int X, int Y) { public int Len => X * X + Y * Y; public Pt Move(int d) => this with { X = X + d }; }
                public class NotFound : Exception { public NotFound(int id) : base("no " + id) { } }
                [ClientOnly]
                public static partial class Mem
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string What(object? o) => o switch { Ring r => "ring" + r.Hole, Circle { R: > 5 } => "big circle", Circle c => "circle" + c.R, Shape s => "shape" + s.Name, _ => "none" };
                    private static string Sw(Shape s) { switch (s) { case Ring: return "R"; case Circle c when c.R > 1: return "C" + c.R; case Box b: return "B" + b.W; default: return "?"; } }
                    private static string Try(int n)
                    {
                        try
                        {
                            switch (n)
                            {
                                case 0: throw new ArgumentNullException("p"); case 1: throw new InvalidOperationException("inv"); case 2: throw new NotFound(7); case 3: var one = new int[1]; return one[5 + n] + "";
                                case 4: string? s = null; return s!.Length + ""; case 5: return int.Parse("x") + ""; case 6: return new Dictionary<string, int>()["k"] + ""; case 7: return (n / (n - 7)) + "";
                                case 8: return new List<int>().First() + ""; case 9: return "abc".Substring(9); case 10: return ((Circle)Make(3)).R + ""; case 11: throw new ArgumentException("arg"); case 12: throw new Exception("plain"); case 13: return checkedMax() + ""; default: return "fine";
                            }
                        }
                        catch (NotFound e) { return "nf " + e.Message; }
                        catch (ArgumentNullException) { return "null arg"; }
                        catch (ArgumentException e) when (e.Message.Length < 5) { return "short " + e.Message; }
                        catch (ArgumentException) { return "arg"; }
                        catch (InvalidOperationException e) { return "op " + e.Message; }
                        catch (Exception e) when (e is FormatException or OverflowException) { return "fmt"; }
                        catch (ArithmeticException e) { return "math " + e.Message; }
                        catch (NullReferenceException) { return "nre"; }
                        catch (Exception e) when (e is KeyNotFoundException k) { return "key " + k.Message; }
                        catch (IndexOutOfRangeException) { return "idx"; }
                        finally { n = 0; }
                        static int checkedMax() => (int)decimal.Parse("99999999999");
                    }
                    private static Shape Make(int k) => k switch { 0 => new Circle { R = 2 }, 1 => new Circle { R = 9, Name = "nine" }, 2 => new Ring { R = 3, Hole = 1 }, _ => new Box(2, 3) { Name = "b" } };
                    public static string Run()
                    {
                        var r = new List<string>();
                        for (var i = 0; i < 4; i++) { var s = Make(i); IArea a = s; r.Add(s.Area() + "|" + s.Kind() + "|" + s.Label + "|" + s.Twice() + "|" + a.Area() + "|" + What(s) + "|" + Sw(s) + "|" + (s is Circle) + (s is Ring { Hole: 1 }) + ((s as Box)?.H ?? -1) + (s is IArea) + "|" + M(() => ((Circle)s).R.ToString())); }
                        r.Add(What(null) + What(new Pt(1, 2)));
                        var it = new Item { Qty = 3, Price = 1.50m }; r.Add(it.Total + "," + it.Big + "," + it.Add(20).Total + "," + it.Qty + "," + it.With(0.1m) + "," + it.With(0.155m, 1) + "," + Item.Of(2, 60).Big + "," + it + "," + $"{Item.Of(1, 2)}");
                        r.Add(new[] { it, Item.Of(1, 5) }.Sum(x => x.Total) + "," + string.Join(",", new[] { it, Item.Of(1, 5) }.OrderBy(x => x.Total).Select(x => x.Qty)) + "," + (it is { Total: > 10 }));
                        Money m = 1.5m; m += 2m; var n = -m; r.Add(m.A + "," + n.A + "," + (m > n) + "," + (decimal)m + "," + (m + n).A + "," + m.Half().A + "," + (m < n));
                        var t = new Node { V = 1, L = new Node { V = 2, R = new Node { V = 3 } } }; r.Add(t.Sum + "," + t.Depth());
                        var p = new Pt(3, 4); r.Add(p.Len + "," + p.Move(1) + "," + p + "," + (p == new Pt(3, 4)));
                        for (var i = 0; i < 15; i++) r.Add(i + ": " + M(() => Try(i)));
                        r.Add(M(() => { try { throw new InvalidOperationException("a"); } catch (ArgumentException) { return "no"; } finally { r.Add("fin"); } }));
                        r.Add(M(() => { try { try { throw new NotFound(1); } catch (NotFound) { throw; } } catch (Exception e) { return e is NotFound ? "same" : "other"; } }));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Mem");
    }

    [Fact]
    public void Everyday_dotnet_runs_as_in_dotnet()
    {
        var (js, output) = Run("""
            using System.Text;
            namespace M
            {
                [ClientOnly]
                public static partial class Day
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static bool TryHalf(int n, out int half) { half = n / 2; return n % 2 == 0; }
                    private static void Swap(ref int a, ref int b) { (a, b) = (b, a); }
                    private static void Bump(ref int x, int by = 1) { x += by; x++; Again(ref x); }
                    private static void Again(ref int x) => x *= 2;
                    private static IEnumerable<int> Count(int from, int to) { while (from <= to) { if (from == 13) yield break; yield return from++; } }
                    private static IEnumerable<string> Words(string s) { foreach (var w in s.Split(' ')) if (w.Length > 0) yield return w.ToUpperInvariant(); yield return "."; }
                    public static string Run()
                    {
                        var r = new List<string>();
                        if (TryHalf(10, out var h)) r.Add("half " + h); r.Add(TryHalf(3, out _) + "," + TryHalf(7, out h) + h);
                        int a = 1, b = 2; Swap(ref a, ref b); Bump(ref a, 3); var arr = new[] { 5, 6 }; Swap(ref arr[0], ref arr[1]); Bump(ref arr[1]); r.Add(a + "," + b + "," + string.Join(",", arr));
                        char c = 'a'; c++; var old = c++; c += (char)2; --c; c -= (char)1; char z = '\uffff'; z++; r.Add(c + "" + old + (int)z); var cs = new[] { 'x' }; cs[0]++; for (var k = 'a'; k <= 'e'; k++) r.Add(k + ""); r.Add(cs[0] + "");
                        r.Add(string.Format("{0} of {1}: {2:N2} {{x}} {3,5}|{0,-4}|", 1, "two", 3.456m, 'c') + string.Format("{0}", (object?)null) + string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}", 1.25) + string.Format("{1}{0}", a, b) + string.Format("{0} {1} {2} {3}", 1, 2, 3, true));
                        var sb = new StringBuilder("ab"); sb.Append('c').Append(1).Append(2.5).Append(true).Append((string?)null).Append(1.10m).Append('x', 3).Append($"{a:D3}").Append(5L).Append("hello", 1, 2);
                        r.Add(sb.ToString() + "|" + sb.Length + "|" + sb); sb.Insert(0, "<").Replace("x", "").Remove(1, 2).Replace('h', 'H'); sb.Length -= 1; r.Add(sb + "|" + sb.ToString(1, 3)); sb.Clear(); r.Add(sb.Length + "[" + sb + "]"); sb.AppendLine("q"); r.Add(sb.ToString().TrimEnd());
                        r.Add(M(() => new StringBuilder("ab").Insert(5, "x").ToString()) + M(() => new StringBuilder("ab").Remove(1, 5).ToString()) + M(() => new StringBuilder().Append('x', -1).ToString()));
                        var q = new Queue<int>(new[] { 1, 2, 3 }); q.Enqueue(4); r.Add(q.Dequeue() + "," + q.Peek() + "," + q.Count + "," + string.Join(";", q) + "," + q.Sum() + "," + q.Contains(3) + "," + (q.TryDequeue(out var d) ? d : -1) + "," + string.Join("", q.ToArray())); for (var i = 0; i < 100; i++) { q.Enqueue(i); q.Dequeue(); } r.Add(string.Join(",", q)); q.Clear(); r.Add(M(() => q.Dequeue().ToString()) + q.TryPeek(out var pk) + pk);
                        var st = new Stack<string>(); st.Push("a"); st.Push("b"); st.Push("c"); r.Add(st.Pop() + st.Peek() + st.Count + string.Join("", st) + string.Join("", new Stack<int>(new[] { 1, 2, 3 })) + (st.TryPop(out var top) ? top : "") + st.First()); r.Add(M(() => { foreach (var x in st) st.Push("z"); return ""; }) + M(() => new Stack<int>().Pop().ToString()));
                        var it = Count(10, 20); r.Add(string.Join(",", it) + "|" + it.Count() + "|" + it.Take(2).Sum() + "|" + string.Join(" ", Words("the  quick fox")) + "|" + it.First()); var n = 0; foreach (var x in Count(1, 1000)) { n += x; if (x > 5) break; } r.Add(n + "");
                        IEnumerable<int> Evens(int m) { for (var i = 0; ; i += 2) { if (i > m) yield break; yield return i; } } r.Add(string.Join(",", Evens(7).Select(x => x * 10)));
                        r.Add(string.Join(",", arr.TakeLast(1)) + string.Join(",", new[] { 1, 2, 3 }.SkipLast(2)) + string.Join(",", new[] { 1, 2 }.TakeLast(-1)) + string.Join(",", new[] { 1, 2 }.SkipLast(9)));
                        var gate = new object(); lock (gate) { r.Add("locked"); }
                        var s = "a" + a + "b" + b + "c" + a + "d" + b + "e" + a + "f" + b + "g" + a + "h" + b + "i" + a + "j" + b + "k" + a + "l" + b + "m" + a + "n" + b + "o" + a + "p" + b + "q" + a + "r" + b + "s" + a + "t" + b + "u" + a + "v" + b; r.Add(s);
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "M.Day", jint: false);
    }

    // The time a translation takes grows with the code, not with how deeply it nests.
    [Fact]
    public void A_long_expression_is_translated_once()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Run("[ClientOnly] public static partial class Ui { private static double M(double a, long b, decimal c) => " + string.Join(" + ", Enumerable.Repeat("a", 60)) + " + (double)(" + string.Join(" * ", Enumerable.Repeat("b", 60)) + ") + (double)(" + string.Join(" - ", Enumerable.Repeat("(-c)", 60)) + "); }");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), watch.Elapsed.ToString());
    }
}
