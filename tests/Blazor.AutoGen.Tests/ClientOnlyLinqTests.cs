using Jint;
using Microsoft.CodeAnalysis;
using Xunit;
using static Blazor.AutoGen.Tests.ClientOnlyTests;
using static Blazor.AutoGen.Tests.GeneratorTests;

namespace Blazor.AutoGen.Tests;

/// <summary>
/// [ClientOnly] LINQ (System.Linq.Enumerable): each case runs in .NET and as its script, and the two must agree, values,
/// exceptions and when the code runs (queries are lazy, and run again each time they are enumerated).
/// </summary>
public sealed class ClientOnlyLinqTests
{
    private const string Usings = "using Blazor.AutoGen.Browser;\nusing System.Linq;\n";

    private static (Engine Engine, Compilation Output) Run(string source) => ClientOnlyTests.Run("using System.Linq;\n" + source);

    // The operators, their overloads and their exceptions, against .NET's.
    [Fact]
    public void Operators_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace L
            {
                [ClientOnly]
                public static partial class Ops
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    private static string J(IEnumerable<int> s) => string.Join(",", s);
                    private static string D(IEnumerable<double> s) => string.Join(",", s);
                    public static string Run()
                    {
                        var r = new List<string>();
                        int[] a = [5, 3, 8, 1, 9, 2];
                        var l = new List<int> { 4, 4, 1, 7 };
                        int[] none = [];
                        r.Add(J(a.Where(x => x > 2)) + "|" + J(a.Where((x, i) => i % 2 == 0)));
                        r.Add(J(a.Select(x => x * 2)) + "|" + J(a.Select((x, i) => x + i)));
                        r.Add(J(a.SelectMany(x => new[] { x, -x }).Take(4)) + "|" + J(l.SelectMany(x => a.Take(1), (x, y) => x + y)));
                        r.Add(J(a.Take(2)) + "|" + J(a.Skip(4)) + "|" + J(a.Take(-1)) + "|" + J(a.Skip(10)) + "|" + J(a.Skip(-3)));
                        r.Add(J(a.TakeWhile(x => x > 2)) + "|" + J(a.SkipWhile(x => x > 2)) + "|" + J(a.TakeWhile((x, i) => i < 3)));
                        r.Add(J(a.Concat(l)) + "|" + J(l.Distinct()) + "|" + J(l.Append(0).Prepend(-1)) + "|" + J(Enumerable.Reverse(l)));
                        r.Add(J(none.DefaultIfEmpty()) + "|" + J(none.DefaultIfEmpty(7)) + "|" + J(l.DefaultIfEmpty(7)));
                        r.Add(J(a.OrderBy(x => x)) + "|" + J(a.OrderByDescending(x => x)) + "|" + J(a.Order()) + "|" + J(a.OrderDescending()));
                        r.Add(J(a.OrderBy(x => x % 3).ThenByDescending(x => x)) + "|" + J(a.OrderBy(x => x % 2).ThenBy(x => -x)) + "|" + J(a.OrderBy(x => x % 2)));
                        r.Add(J(a.Zip(l, (x, y) => x * y)) + "|" + J(Enumerable.Range(3, 4)) + "|" + J(Enumerable.Repeat(2, 3)) + "|" + J(Enumerable.Empty<int>()));
                        r.Add(a.Count() + "," + a.Count(x => x > 4) + "," + a.Any() + "," + none.Any() + "," + a.Any(x => x > 8) + "," + a.All(x => x > 0) + "," + a.All(x => x > 1));
                        r.Add(a.Contains(8) + "," + a.Contains(4) + "," + new[] { double.NaN }.Contains(double.NaN) + "," + a.SequenceEqual(a.ToList()) + "," + a.SequenceEqual(l) + "," + l.SequenceEqual(new[] { 4, 4, 1 }));
                        r.Add(a.First() + "," + a.First(x => x > 5) + "," + a.Last() + "," + a.Last(x => x < 5) + "," + new[] { 3 }.Single() + "," + a.Single(x => x > 8));
                        r.Add(none.FirstOrDefault() + "," + a.FirstOrDefault(x => x > 50) + "," + a.FirstOrDefault(x => x > 50, -1) + "," + none.LastOrDefault(-2) + "," + none.SingleOrDefault() + "," + a.SingleOrDefault(x => x > 50, -3));
                        r.Add(a.ElementAt(2) + "," + a.Where(x => true).ElementAt(3) + "," + a.ElementAtOrDefault(10) + "," + a.Where(x => true).ElementAtOrDefault(-1));
                        r.Add(a.Sum() + "," + a.Sum(x => x * 2) + "," + a.Average() + "," + a.Min() + "," + a.Max() + "," + a.Min(x => -x) + "," + a.Max(x => x % 5));
                        r.Add(new[] { 0.1f, 0.2f }.Sum() + "," + new[] { 0.1f, 0.2f }.Average() + "," + new[] { 0.1, 0.2 }.Sum() + "," + new[] { 1.5, double.NaN }.Max() + "," + new[] { 1.5, double.NaN }.Min());
                        r.Add(new int?[] { 1, null, 3 }.Sum() + "," + new int?[] { 1, null, 3 }.Average() + "," + (new int?[0].Average() is null) + "," + (new int?[] { null }.Min() is null) + "," + new int?[] { 2, null, 1 }.Max());
                        r.Add(a.Aggregate((x, y) => x * 10 + y) + "," + a.Aggregate(100, (x, y) => x - y) + "," + a.Aggregate(0, (x, y) => x + y, x => x * 2));
                        r.Add(string.Join('-', a.Where(x => x > 4)) + "|" + string.Join(';', "ab".Select(c => c)));
                        r.Add(string.Join("", "hello".Where(c => c != 'l')) + "," + "hello".Count() + "," + "hello".Max() + "," + "hello".First() + "," + "abc".Reverse().First());
                        r.Add(string.Join(",", new[] { "b", "C", "a", "B" }.OrderBy(x => x, StringComparer.Ordinal)) + "|" + string.Join(",", new[] { "b", "C", "a", "B" }.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)));
                        r.Add(string.Join(",", new[] { "b", "B", "a" }.Distinct(StringComparer.OrdinalIgnoreCase)) + "|" + new[] { "Ab" }.Contains("aB", StringComparer.OrdinalIgnoreCase) + "|" + new[] { "Ab" }.Contains("aB") + "|" + new[] { "b", "a" }.Max(StringComparer.Ordinal));
                        r.Add(D(new double?[] { 2.0, double.NaN, null, 1.0 }.OrderByDescending(x => x).Select(x => x ?? -1)) + "|" + D(new double?[] { 2.0, double.NaN, null, 1.0 }.OrderBy(x => x).Select(x => x ?? -1)));
                        r.Add(a.ToList().Count + "," + a.Where(x => x > 2).ToArray().Length + "," + l.ToList().Remove(4) + "," + l.Count);

                        int[]? nothing = null;
                        List<int>? maybe = null;
                        r.Add((maybe?.Count() ?? -1) + "," + (l?.Count(x => x == 4) ?? -1));
                        r.Add(M(() => J(nothing!.Where(x => true))));
                        Func<int, bool>? test = null;
                        r.Add(M(() => J(a.Where(test!))));
                        r.Add(M(() => J(a.Concat(nothing!))));
                        r.Add(M(() => none.First().ToString()));
                        r.Add(M(() => a.First(x => x > 50).ToString()));
                        r.Add(M(() => a.Single().ToString()));
                        r.Add(M(() => a.Single(x => x > 1).ToString()));
                        r.Add(M(() => none.Min().ToString()) + "|" + M(() => none.Where(x => true).Max().ToString()) + "|" + M(() => none.Max(x => x).ToString()) + "|" + M(() => none.Average().ToString()));
                        r.Add(M(() => a.ElementAt(9).ToString()) + "|" + M(() => a.Where(x => true).ElementAt(9).ToString()) + "|" + M(() => "ab".ElementAt(5).ToString()));
                        r.Add(M(() => new[] { int.MaxValue, 1, -5 }.Sum().ToString()) + "|" + M(() => none.Aggregate((x, y) => x + y).ToString()));
                        r.Add(M(() => J(Enumerable.Range(0, -1))) + "|" + M(() => J(Enumerable.Repeat(1, -1))));
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "L.Ops");
    }

    // Queries are lazy: nothing runs until they're enumerated, they run again each time, they read a list as it is then,
    // and a list changed while one enumerates it throws. Struct items are copies, as .NET's are.
    [Fact]
    public void Queries_are_lazy_and_run_again_as_in_dotnet()
    {
        var (js, output) = Run("""
            namespace L
            {
                public struct P { public int X { get; set; } }
                [ClientOnly]
                public static partial class Lazy
                {
                    private static string M(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    public static string Run()
                    {
                        var r = new List<string>();
                        var l = new List<int> { 1, 2, 3 };
                        var calls = 0;
                        var q = l.Where(x => { calls++; return x > 1; });
                        r.Add(calls.ToString());
                        l.Add(10);
                        r.Add(string.Join(",", q) + "|" + calls);
                        r.Add(q.Count() + "|" + calls);
                        r.Add(q.First() + "|" + calls); // stops at the first match
                        var taken = l.Select(x => { calls++; return x; }).Take(2).ToList();
                        r.Add(taken.Count + "|" + calls); // Take doesn't read a third
                        var keys = 0;
                        var sorted = l.OrderBy(x => { keys++; return -x; });
                        r.Add(keys + "|" + string.Join(",", sorted) + "|" + keys + "|" + string.Join(",", sorted) + "|" + keys);
                        r.Add(M(() => { foreach (var x in l.Where(x => true)) l.Add(x); return "none"; }));
                        r.Add(M(() => { var s = l.Select(x => x * 2); foreach (var x in s) l.Remove(x); return "none"; }));
                        var e = l.Where(x => x > 2);
                        l.Clear();
                        r.Add(e.Any() + "," + e.Count());

                        var ps = new List<P> { new P { X = 1 }, new P { X = 2 } };
                        var first = ps.First();
                        first.X = 9;
                        var changed = ps.Where(p => { p.X = 5; return true; }).ToList();
                        r.Add(ps[0].X + "," + changed[0].X + "," + ps.Select(p => p).Last().X);
                        var copies = new List<P>(ps.Where(p => p.X > 1));
                        copies[0] = new P { X = 7 };
                        r.Add(ps[1].X + "," + copies[0].X + "," + ps.OrderByDescending(p => p.X).First().X);
                        // A list of structs is still a list: ElementAt's message, Last's order; a string is read from its start.
                        var order = new List<string>();
                        r.Add(M(() => ps.ElementAt(5).X.ToString()) + "|" + ps.Last(p => { order.Add(p.X.ToString()); return true; }).X + "|" + string.Join(",", order));
                        order.Clear();
                        r.Add("abc".Last(c => { order.Add(c.ToString()); return c < 'c'; }) + "|" + string.Join(",", order));
                        var last = ps.Last();
                        last.X = 42;
                        r.Add(ps[1].X + "," + ps.Single(p => p.X == 1).X + "," + ps.ElementAt(0).X);
                        // What .NET reads as a list: Skip and Take of one read it as it is, by index, without the check for
                        // changes; Last looks for its match from the end of it (Range, Repeat, Skip and Take of a list), and in
                        // a sorted query's source order.
                        r.Add(M(() => { var sl = new List<int> { 1, 2, 3 }; foreach (var x in sl.Skip(1)) if (sl.Count < 6) sl.Add(x * 10); return string.Join(",", sl); }));
                        r.Add(M(() => { var tl = new List<int> { 1, 2, 3 }; foreach (var x in tl.Take(10)) if (tl.Count < 6) tl.Add(x * 10); return string.Join(",", tl); }));
                        r.Add(M(() => { var rl = new List<int> { 1, 2, 3, 4, 5 }; var sum = 0; foreach (var x in rl.Skip(1).Select(x => x * 2)) { sum += x; rl.Remove(x); } return sum + "|" + string.Join(",", rl); }));
                        r.Add(M(() => { var pl = new List<int> { 1, 2, 3 }; foreach (var x in pl.Select(v => v * 10).Take(5)) if (pl.Count < 5) pl.Add(x); return string.Join(",", pl); }));
                        r.Add(M(() => { var pl = new List<int> { 1, 2, 3 }; foreach (var x in pl.Select(v => v * 10).Select(v => v + 1).Skip(1)) if (pl.Count < 5) pl.Add(x); return string.Join(",", pl); }));
                        r.Add(M(() => { var pl = new List<int> { 1, 2, 3 }; foreach (var x in pl.Select((v, i) => v + i).Take(5)) if (pl.Count < 5) pl.Add(x); return string.Join(",", pl); }));
                        r.Add(M(() => Enumerable.Range(0, 3).Last(x => 10 / x > 1).ToString()));
                        r.Add(M(() => new List<string?> { null, "a", "bbb" }.Take(10).Last(s => s!.Length > 2) ?? ""));
                        var seen = new List<int>();
                        r.Add(Enumerable.Range(1, 4).Last(x => { seen.Add(x); return x < 4; }) + ":" + string.Join(",", seen)); seen.Clear();
                        r.Add(Enumerable.Repeat(7, 3).Last(x => { seen.Add(x); return true; }) + ":" + string.Join(",", seen)); seen.Clear();
                        var sk = new List<int> { 1, 2, 3 };
                        r.Add(sk.Skip(1).Last(x => { seen.Add(x); return x < 3; }) + ":" + string.Join(",", seen)); seen.Clear();
                        r.Add(sk.Take(2).Last(x => { seen.Add(x); return true; }) + ":" + string.Join(",", seen)); seen.Clear();
                        r.Add(new[] { 2, 3, 1, 3 }.OrderBy(x => x).Last(x => { seen.Add(x); return x < 3; }) + ":" + string.Join(",", seen)); seen.Clear();
                        r.Add(new[] { 2, 3, 1 }.OrderBy(x => x).First(x => { seen.Add(x); return x > 1; }) + ":" + string.Join(",", seen)); seen.Clear();
                        r.Add(sk.Skip(1).Take(5).Skip(-2).Last() + "," + Enumerable.Range(5, 3).Skip(1).Last() + "," + string.Join(",", Enumerable.Range(0, 5).Skip(1).Take(2)));
                        // Contains and SequenceEqual on arrays: C# 14 calls MemoryExtensions' span overloads.
                        int[] arr = [3, 1, 2];
                        string[] names = ["x", "Y"];
                        r.Add(MemoryExtensions.Contains<int>(arr, 1) + "," + MemoryExtensions.Contains<string>(names, "y") + "," + MemoryExtensions.SequenceEqual<int>(arr, new[] { 3, 1, 2 }) + "," + MemoryExtensions.SequenceEqual<int>(arr, new[] { 3, 1 }) + "," + MemoryExtensions.SequenceEqual<int>(arr, [3, 1, 2]));
                        // A delegate item's default is the default, not a predicate.
                        var funcs = new List<Func<int>>();
                        Func<int> fallback = () => 3;
                        r.Add(funcs.FirstOrDefault(fallback)() + "," + funcs.Append(() => 4).LastOrDefault(fallback)());
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        SameAsDotnet(js, output, "L.Lazy");
    }

    // .NET 10's span Contains for items that aren't IEquatable<T> (classes) takes an optional comparer, which C# 14 calls
    // for array.Contains(x): left out, it's the default equality, not a comparer passed.
    [Fact]
    public void Span_contains_without_a_comparer_is_the_default_equality()
    {
        if (Environment.Version.Major < 10) return; // (the overload is .NET 10's)
        var (js, output) = Run("""
            namespace L
            {
                public class Item { public string Name { get; set; } = ""; }
                [ClientOnly]
                public static partial class Span
                {
                    public static string Run()
                    {
                        var it = new Item { Name = "p" };
                        Item[] items = [it, new Item()];
                        string[] names = ["x", "Y"];
                        return MemoryExtensions.Contains<Item>(items, it) + "," + MemoryExtensions.Contains<Item>(items, new Item())
                            + "," + MemoryExtensions.Contains<string>(names, "y", StringComparer.OrdinalIgnoreCase);
                    }
                }
            }
            """);
        Assert.Equal("True,False,True", SameAsDotnet(js, output, "L.Span"));
    }

    // C# 14 lets an array call MemoryExtensions' IndexOf, LastIndexOf, StartsWith, EndsWith and Sort (a.IndexOf(x),
    // a.Sort()): found as Contains finds (NaN finds NaN), sorted in place by .NET's steps, a null array as an empty span.
    // (Called by name: the tests compile as C# 12.)
    [Fact]
    public void Span_searches_and_sort_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace L
            {
                public struct P { public int X { get; set; } }
                [ClientOnly]
                public static partial class Spans
                {
                    private static string T(Func<string> f) { try { return f(); } catch (Exception e) { return "!" + e.Message; } }
                    public static string Run()
                    {
                        double[] d = [1, double.NaN, 3, double.NaN, 1];
                        int[] none = null!;
                        string[] s = ["b", "a", "B", "a"];
                        var r = new List<string>
                        {
                            MemoryExtensions.IndexOf<double>(d, double.NaN) + "," + MemoryExtensions.LastIndexOf<double>(d, double.NaN) + "," + MemoryExtensions.IndexOf<double>(d, 7),
                            MemoryExtensions.IndexOf<double>(d, [3, double.NaN]) + "," + MemoryExtensions.LastIndexOf<double>(d, [1]) + "," + MemoryExtensions.IndexOf<double>(d, []) + "," + MemoryExtensions.LastIndexOf<double>(d, []) + "," + MemoryExtensions.IndexOf<double>(d, [1, 2, 3, 4, 5, 6]),
                            MemoryExtensions.StartsWith<double>(d, [1, double.NaN]) + "," + MemoryExtensions.EndsWith<double>(d, [double.NaN, 1]) + "," + MemoryExtensions.StartsWith<double>(d, [3]) + "," + MemoryExtensions.EndsWith<double>(d, []) + "," + MemoryExtensions.EndsWith<double>([1], [0, 1]),
                            MemoryExtensions.IndexOf<string>(s, "a") + "," + MemoryExtensions.LastIndexOf<string>(s, "a") + "," + MemoryExtensions.IndexOf<string>(s, ["a", "B"]),
                            MemoryExtensions.IndexOf<int>(none, 1) + "," + MemoryExtensions.Contains<int>(none, 1) + "," + MemoryExtensions.SequenceEqual<int>(none, []) + "," + MemoryExtensions.StartsWith<int>(none, []),
                            T(() => { int[] a = [5, 3, 9, 1, 3]; MemoryExtensions.Sort<int>(a); return string.Join(",", a); }),
                            T(() => { double[] a = [2, double.NaN, -1, 0]; MemoryExtensions.Sort<double>(a); return string.Join(",", a); }),
                            T(() => { int[] a = [5, 3, 9, 1]; MemoryExtensions.Sort<int>(a, (x, y) => y - x); return string.Join(",", a); }),
                            T(() => { MemoryExtensions.Sort<int>(none); MemoryExtensions.Sort<int>(none, (x, y) => 0); return "sorted none"; }),
                            T(() => { int[] a = [2, 1]; MemoryExtensions.Sort<int>(a, (Comparison<int>)null!); return "no"; }),
                            T(() => { string[] a = ["b", "a", "B"]; MemoryExtensions.Sort<string, StringComparer>(a, StringComparer.Ordinal); return string.Join(",", a); }),
                            T(() => { P[] a = [new P { X = 2 }, new P { X = 1 }]; MemoryExtensions.Sort<P>(a, (x, y) => { x.X = 9; return x.X - y.X; }); return a[0].X + "," + a[1].X; }),
                            T(() => { var a = new int[20].Select((_, i) => (i * 7) % 20).ToArray(); var n = 0; foreach (var x in a) { if (n++ == 0) MemoryExtensions.Sort<int>(a); } return n + ":" + string.Join(",", a); }),
                        };
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        Assert.Equal("""
            1,3,-1
            2,4,0,5,-1
            True,True,False,True,False
            1,3,1
            -1,False,True,True
            1,3,3,5,9
            NaN,-1,0,2
            9,5,3,1
            sorted none
            !Value cannot be null. (Parameter 'comparison')
            B,a,b
            1,2
            20:0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19
            """.Replace("\r\n", "\n"), SameAsDotnet(js, output, "L.Spans"));
    }

    // .NET's Sort() of double and float first moves the NaNs to the front, swapping, then sorts the rest: 0 and -0, which
    // compare equal, end up in its order. double? is sorted by its comparer, without that pass.
    [Fact]
    public void Doubles_sort_as_in_dotnet_with_their_NaNs_moved_first()
    {
        var (js, output) = Run("""
            namespace L
            {
                [ClientOnly]
                public static partial class Nans
                {
                    private static string Z(double x) => double.IsNaN(x) ? "N" : x == 0 ? (1 / x < 0 ? "-0" : "0") : x.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    public static string Run()
                    {
                        var r = new List<string>();
                        foreach (var n in new[] { 3, 7, 16, 17, 40 })
                        {
                            var l = new List<double>(); var f = new List<float>(); var o = new List<double?>();
                            for (var i = 0; i < n; i++)
                            {
                                var v = (i * 7) % 5 == 0 ? double.NaN : (i * 3) % 4 == 0 ? -0.0 : (i * 5) % 3 == 0 ? 0.0 : (i * 11) % 6;
                                l.Add(v); f.Add((float)v); o.Add(i % 9 == 4 ? null : v);
                            }
                            var a = l.ToArray();
                            l.Sort(); f.Sort(); o.Sort(); MemoryExtensions.Sort<double>(a);
                            r.Add(string.Join(",", l.Select(Z)) + "|" + string.Join(",", f.Select(x => Z(x))) + "|" + string.Join(",", o.Select(x => x == null ? "null" : Z(x.Value))) + "|" + string.Join(",", a.Select(Z)));
                        }
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        Assert.Contains("N,N,-0,", SameAsDotnet(js, output, "L.Nans"));
    }

    // Split and Trim by chars: each char a separator, or trimmed; none (null or empty) is .NET's white space.
    [Fact]
    public void Split_and_trim_by_chars_give_what_dotnet_gives()
    {
        var (js, output) = Run("""
            namespace L
            {
                [ClientOnly]
                public static partial class Chars
                {
                    public static string Run()
                    {
                        char[] seps = [',', ';'];
                        var r = new List<string>
                        {
                            string.Join("|", "a,b;;c,".Split(',', ';')) + "/" + string.Join("|", "a,b".Split(seps)) + "/" + string.Join("|", "a,,b".Split(seps, StringSplitOptions.None)),
                            string.Join("|", "a b\tc\u00a0d\u200be".Split((char[])null!)) + "/" + string.Join("|", "a b".Split(new char[0])) + "/" + "".Split(',').Length,
                            "xxaxx".Trim('x') + "/" + "xyaxyb".Trim('x', 'y') + "/" + "xya".TrimStart('x', 'y') + "/" + "axy".TrimEnd('y') + "/" + "axy".TrimStart('y'),
                            "[" + " \u00a0a\u0085 ".Trim((char[])null!) + "][" + " a ".TrimEnd(new char[0]) + "][" + "xxx".Trim('x') + "][" + "\ud83d\ude00a".Trim('\ud83d') + "]",
                        };
                        return string.Join("\n", r);
                    }
                }
            }
            """);
        Assert.Equal("a|b||c|/a|b/a||b\na|b|c|d\u200be/a|b/1\na/axyb/a/ax/axy\n[a][ a][][\ude00a]", SameAsDotnet(js, output, "L.Chars"));
    }

    // .NET 10's span searches with a comparer, and .NET 9's StartsWith/EndsWith of one item.
    [Fact]
    public void Span_searches_with_a_comparer()
    {
        if (Environment.Version.Major < 10) return; // (the overloads are .NET 10's)
        var (js, output) = Run("""
            namespace L
            {
                [ClientOnly]
                public static partial class Cmp
                {
                    public static string Run()
                    {
                        string[] s = ["b", "a", "B", "a"];
                        return MemoryExtensions.IndexOf<string>(s, "B", StringComparer.OrdinalIgnoreCase) + "," + MemoryExtensions.LastIndexOf<string>(s, "A", StringComparer.OrdinalIgnoreCase)
                            + "," + MemoryExtensions.StartsWith<string>(s, "B", StringComparer.OrdinalIgnoreCase) + "," + MemoryExtensions.EndsWith<string>(s, "a")
                            + "," + MemoryExtensions.IndexOf<string>(s, ["A", "b"], StringComparer.OrdinalIgnoreCase) + "," + MemoryExtensions.StartsWith<string>(s, "B");
                    }
                }
            }
            """);
        Assert.Equal("0,3,True,True,1,False", SameAsDotnet(js, output, "L.Cmp"));
    }

    // A query sent as JSON is sent as its items, an array, as .NET writes it.
    [Fact]
    public void A_query_is_sent_as_its_items()
    {
        var (js, _) = Run("""
            public class Order { public IEnumerable<int> Ids { get; set; } = []; public IEnumerable<char> Code { get; set; } = []; }
            [ClientOnly]
            public static partial class Send
            {
                public static void Lib(List<int> ids) { JsObject.Global("lib").Call("f", ids.Where(x => x > 1)); JsObject.Global("lib").Set("v", ids.Select(x => x * 2)); }
                public static void Nested(List<int> ids)
                {
                    var lib = JsObject.Global("lib");
                    lib.Call("g", ids.OrderByDescending(x => x), (object)ids.Select(x => -x), new { items = ids.Where(x => x > 1), name = "n" }, new Order { Ids = ids.Skip(1) }, new object[] { ids.Take(1) });
                }
                public static async Task Go(List<int> ids)
                {
                    await Http.PostJson("a", ids.Where(x => x > 1));
                    await Http.PostJson("a", new Order { Ids = ids.Select(x => x * 10), Code = "ab".Reverse() });
                }
            }
            """);
        js.Execute("responses.a = null;");
        Call(js, "BlazorAutoGen['Send'].Go([1, 2, 3])");
        Assert.Equal("""[2,3]|{"ids":[10,20,30],"code":["b","a"]}""", js.Evaluate("requests.map(r => r.init.body).join('|')").AsString());
        // Given to JavaScript (a library), a query is an array too.
        js.Execute("globalThis.lib = { f(a) { this.got = Array.isArray(a) + JSON.stringify(a); } };");
        Call(js, "BlazorAutoGen['Send'].Lib([1, 2, 3])");
        Assert.Equal("true[2,3]|true[2,4,6]", js.Evaluate("lib.got + '|' + Array.isArray(lib.v) + JSON.stringify(lib.v)").AsString());
        // Sorted, held as object, in an object's property or an array's item: arrays too.
        js.Execute("lib.g = (...a) => { lib.all = JSON.stringify(a); };");
        Call(js, "BlazorAutoGen['Send'].Nested([1, 2, 3])");
        Assert.Equal("""[[3,2,1],[-1,-2,-3],{"items":[2,3],"name":"n"},{"ids":[2,3],"code":[]},[[1]]]""", js.Evaluate("lib.all").AsString());
    }

    // What JavaScript can't do as .NET does is a build error at the call.
    [Theory]
    [InlineData("current culture's rules", "public static string M(string[] a) => string.Join(\",\", a.OrderBy(x => x));")]
    [InlineData("current culture's rules", "public static string? M(string[] a) => a.Max();")]
    [InlineData("its own .NET code", "public class K { } private static IEnumerable<K> M(K[] a) => a.OrderBy(x => x);")]
    [InlineData("finds it by value", "public class R { public override bool Equals(object? o) => true; public override int GetHashCode() => 0; } private static int M(R[] a) => a.Distinct().Count();")]
    [InlineData("is a field", "public struct S { public int X; } private static bool M(S[] a, S s) => a.Contains(s);")]
    [InlineData("only StringComparer.Ordinal", "public static int M(string[] a) => a.Distinct(StringComparer.CurrentCulture).Count();")]
    [InlineData("tests each item's .NET type", "public static int M(object[] a) => a.OfType<string>().Count();")]
    [InlineData("Zip of three", "public static int M(int[] a, int[] b) => a.Zip(b, a).Count();")]
    [InlineData("isn't supported. The LINQ methods", "public static int M(int[] a) => a.UnionBy(a, x => x).TakeLast(2).Count();")]
    [InlineData("long or decimal", "public static long M(long[] a) => a.Sum();")]
    [InlineData("only Dictionary<TKey, TValue>", "public static int M(SortedDictionary<string, int> d) => d.Count();")]
    [InlineData("members of one value", "public enum Dup { A = 1, B = 1 } public static int M() => new Dictionary<Dup, int>().Count;")]
    [InlineData("order by a number the server sends", "public class Ev { public DateTime When { get; set; } } private static IEnumerable<Ev> M(List<Ev> es) => es.OrderBy(e => e.When);")]
    [InlineData("select it, then pass StringComparer.Ordinal", "public class It { public string Name { get; set; } = \"\"; } private static string? M(List<It> i) => i.Max(x => x.Name);")]
    [InlineData("current culture's rules", "public static void M(string[] a) => MemoryExtensions.Sort<string>(a);")]
    [InlineData("can't hold long or decimal exactly", "public static void M(long[] a) => MemoryExtensions.Sort<long>(a);")]
    [InlineData("can't hold long or decimal exactly", "public static void M(List<long> a) => a.Sort();")]
    [InlineData("sorting keys and items together", "public static void M(int[] k, string[] v) => MemoryExtensions.Sort<int, string>(k, v);")]
    [InlineData("finds it by value", "public class R : IEquatable<R> { public bool Equals(R? o) => true; } private static int M(R[] a, R r) => MemoryExtensions.IndexOf<R>(a, r);")]
    [InlineData("another type than the items", "public static int M(object[] a) => (from string x in a select x).Count();")]
    [InlineData("write the method, which takes a comparer", "public static int M(string[] a) => (from x in a orderby x select x).Count();")]
    public void Refused(string reason, string members)
    {
        var at = members.IndexOf(members.Contains("private static") ? "private static" : "public static", StringComparison.Ordinal);
        var source = Usings + members[..at] + "[ClientOnly] public static partial class Ui { " + members[at..] + " }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains(reason));
    }

    // long and decimal are refused for what they are, not as types that order themselves by .NET code.
    [Fact]
    public void A_long_is_refused_as_a_long()
    {
        var source = Usings + "[ClientOnly] public static partial class Ui { private static double M(long[] a) => a.Max(); }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG032" && d.GetMessage().Contains("can't hold exactly"));
        Assert.DoesNotContain(diagnostics, d => d.GetMessage().Contains("its own .NET code"));
    }

    // A list of pairs is a list: its own errors (p.Value), not one about dictionaries.
    [Fact]
    public void A_list_of_pairs_isnt_called_a_dictionary()
    {
        var source = Usings + "public class Ps { public List<KeyValuePair<string, int>> Pairs { get; set; } = []; } [ClientOnly] public static partial class Ui { private static int M(Ps d) => d.Pairs.Count(p => p.Value > 0); }";
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Id == "BAG032");
    }
}
