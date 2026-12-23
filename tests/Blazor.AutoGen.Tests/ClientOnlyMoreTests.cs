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
    private static (Engine Engine, Compilation Output) Run(string source) => ClientOnlyTests.Run("using System.Linq;\n" + source);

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
        SameAsDotnet(js, output, "M.Text");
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
        SameAsDotnet(js, output, "M.Fmt");
    }
}
