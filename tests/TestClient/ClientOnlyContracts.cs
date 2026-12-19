using System.Globalization;
using System.Text.Json.Serialization;
using Blazor.AutoGen;
using Blazor.AutoGen.Browser;

namespace TestClient;

/// <summary>Runs in the browser only: the server project of the tests serves its script.</summary>
[ClientOnly]
public static partial class Ui
{
    public const string OpenClass = "open";

    public static void ToggleMenu(string id) => Dom.GetById(id)!.ClassList.Toggle(OpenClass);

    public static async Task CopyText(Element self, string sourceId)
    {
        await Clipboard.WriteText(Dom.GetById(sourceId)?.TextContent ?? "");
        self.TextContent = "Copied!";
    }

    public static void Remember(string key, int count, bool flag = true) => LocalStorage.Set(key, $"{count}:{flag}");
}

/// <summary>
/// Pure code the tests run twice, in .NET and as the generated JavaScript, and compare: strings, Math, nulls and lists
/// where JavaScript's own behaviour differs from .NET's.
/// </summary>
[ClientOnly]
public static partial class Parity
{
    private static string Try(Func<string> f)
    {
        try { return f(); }
        catch (Exception e) { return e.Message; }
    }

    public static string Strings(string s) => string.Join("\n", new List<string>
    {
        Try(() => s.ToUpper()), Try(() => s.ToLower()), Try(() => s.ToUpperInvariant()), Try(() => s.ToLowerInvariant()),
        Try(() => "[" + s.Trim() + "][" + s.TrimStart() + "][" + s.TrimEnd() + "]"),
        Try(() => string.IsNullOrWhiteSpace(s) ? "blank" : "text"),
        Try(() => s.PadLeft(6, '*') + "|" + s.PadRight(6) + "|"),
        Try(() => s.PadLeft(-1)),
        Try(() => string.Equals(s, s.ToUpperInvariant(), StringComparison.OrdinalIgnoreCase) + "|" + s.ToUpperInvariant().Equals(s, StringComparison.OrdinalIgnoreCase)),
        Try(() => string.Join(",", 1.1f, true, (byte)7, -2.5, s, null, 'c')),
        Try(() => s.StartsWith("AB", StringComparison.OrdinalIgnoreCase) + "|" + s.StartsWith("ab", StringComparison.Ordinal) + "|"
                  + s.IndexOf("B", StringComparison.OrdinalIgnoreCase) + "|" + s.LastIndexOf("b", StringComparison.Ordinal) + "|"
                  + s.EndsWith("C", StringComparison.Ordinal) + "|" + s.Contains("BC", StringComparison.OrdinalIgnoreCase) + "|"
                  + s.Equals("ABC", StringComparison.OrdinalIgnoreCase) + "|" + string.Equals(null, null, StringComparison.Ordinal)),
    });

    public static string Numbers(int i, double d) => string.Join("\n", new List<string>
    {
        Try(() => Math.Abs(i).ToString()), Try(() => Math.Sign(d).ToString()), Try(() => Math.Clamp(i, 5, 3).ToString()),
        Try(() => Math.Clamp(d, 1.0, 3.0).ToString()), Try(() => Math.Abs((short)i).ToString()),
    });

    public static string Exceptions(string? message, string? param) => string.Join("\n", new List<string>
    {
        Try(() => throw new Exception()), Try(() => throw new Exception(message)), Try(() => throw new InvalidOperationException()),
        Try(() => throw new ArgumentException(message, param)), Try(() => throw new ArgumentNullException(param)),
        Try(() => throw new ArgumentNullException(param, message)), Try(() => throw new ArgumentOutOfRangeException(param)),
        Try(() => throw new ArgumentOutOfRangeException(param, 5, message)), Try(() => throw new NotSupportedException(message)),
        Try(() => throw new ObjectDisposedException(param)), Try(() => throw new AppException()), Try(() => throw new AppException(message)),
        Try(() => throw new AppArgumentException(param)),
    });
    public static string Statements(int k)
    {
        string label;
        switch (k)
        {
            case 1:
                var shared = "one";
                label = shared;
                break;
            case 2:
                shared = "two"; // declared in the other section
                label = shared;
                break;
            default:
                label = "other";
                break;
        }
        new Crate(); // a statement that is an object
        return label + "|" + SpotX() + "|" + SpotX(new Spot { X = k });
    }

    private static int SpotX(Spot spot = default) => spot.X;
    public static string Chars(string s, int big)
    {
        var counts = new int[128];
        return string.Join("\n", new List<string>
        {
            Try(() =>
            {
                int code = s[0];
                return (code + 1).ToString();
            }),
            Try(() => (s[1] >= 48 && s[1] <= 57) + "|" + (s[2] == 90)),
            Try(() =>
            {
                int x = 'a';
                double half = s[1];
                return x + "|" + half / 2;
            }),
            Try(() =>
            {
                counts[s[0]] = 1;
                return counts[97].ToString();
            }),
            Try(() => (s[0] - 'a' + 1) + "|" + (char)(s[0] + 1) + "|" + (int)'Z' + "|" + (byte)s[2]),
            Try(() => (char)65.7 + "" + (char)big + (char)(big * -1.0) + "|" + (char)(big + 0.5)),
        });
    }

    public static string Enums(int k)
    {
        var e = Small.Max;
        e++;
        var max = Small.Max;
        var f = max + 1;
        var w = Wide.Hi;
        var g = (Small)(k + 255);
        return (int)e + "|" + (int)f + "|" + (uint)(w | Wide.A) + "|" + ((w | Wide.A) == (Wide.Hi | Wide.A)) + "|" + (int)g;
    }

    public static async Task<string> Structs(int k)
    {
        var array = new[] { new Spot { X = 1 }, new Spot { X = 50 } };
        var sum = 0;
        foreach (var p in array)
        {
            array[0].X = 100;
            array[1] = new Spot { X = k };
            sum += p.X;
        }
        var t = Task.FromResult(new Spot { X = 1 });
        var a = await t;
        var b = await t;
        a.X = 5;
        var list = new List<int> { 1, 2 };
        var r = new List<string> { sum + "|" + b.X };
        r.Add(Try(() =>
        {
            foreach (var x in list) list[0] = 5;
            return "no throw";
        }));
        r.Add(Try(() =>
        {
            foreach (var x in list) list.Reverse();
            return "no throw";
        }));
        return string.Join("\n", r);
    }

#pragma warning disable CS8629 // .Value of null is what's tested
    public static string Nullables(int? n, double? d, bool hasCrate)
    {
        Crate? crate = hasCrate ? new Crate { Name = "n" } : null;
        return string.Join("\n", new List<string>
        {
            Try(() => (n.Value + 1).ToString()),
            Try(() => ((int)n!).ToString()),
            Try(() => ((int)d!).ToString()),
            Try(() =>
            {
                float? f = n;
                return f + "|" + (float?)d;
            }),
            Try(() => Def(crate?.Name) + "|" + Def()),
        });
    }

#pragma warning restore CS8629

    private static string Def(string? s = "d") => s ?? "null";

    // A Crate made by JSON that lacks properties: in .NET, deserialized; here, the object JSON.parse makes.
#pragma warning disable BAG033 // called by the tests, not by an HTML attribute
    public static async Task<string> MissingRead(string url) => Missing(await Http.GetJson<Crate>(url));
    public static string Missing(Crate crate)
    {
        var read = (crate.MyProp + 1) + "|" + (crate.Größe == 0) + "|" + crate.Items.Count + "|" + crate.Count;
        crate.MyProp += 5;
        crate.Count++;
        var floats = "";
        foreach (var f in crate.Fs) floats += f == 0.1f ? "same" : "other";
        return read + "|" + crate.MyProp + "|" + crate.Count + "|" + (crate.MyProp switch { 5 => "five", _ => "other" }) + "|" + (crate.Count is > 10 and < 20)
            + "|" + (crate.Fs[0] == 0.1f) + floats + "|" + (crate.Opt == null) + crate.Opt.HasValue + crate.Opt + "|" + (crate.Opts[0] == null) + (crate.Opts[1] == 0.1f)
            + "|" + (new Crate { Opt = null }.Opt == null);
    }
#pragma warning restore BAG033
    public static string NullStrings(int k)
    {
        var parts = new string[2];
        parts[0] += "a";
        var list = new List<string> { null! };
        var crate = new Crate { Name = null! };
        return parts[0] + "|" + parts[1] + "!" + $"[{parts[1]}]" + list[0] + "x" + crate.Name + "y" + (parts[1] == list[0]) + k;
    }

#pragma warning disable CS8509 // the switch expressions below are meant to miss
    public static async Task<string> Errors(string? s, int n)
    {
        var r = new List<string>
        {
            Try(() => "abc".Replace("", "x")), Try(() => "abc".Replace(s!, "x")), Try(() => int.Parse(s!).ToString()),
            Try(() => double.Parse(s!).ToString()), Try(() => "abc".Substring(5, 0)), Try(() => "abc".Substring(4, -1)),
            Try(() => n switch { 1 => "one" }), Try(() => s switch { "a" => "A" }),
            Try(() => new List<int>(-n).Count.ToString()), Try(() => "abc".Contains(s!).ToString()),
            Try(() => "abc".StartsWith(s!, StringComparison.Ordinal).ToString()), Try(() => s!.Equals("x").ToString()),
        };
        try { await Task.WhenAll(Fail("fast", 0), Fail("slow", 30)); } // "fast" fails before WhenAll starts: a 1 ms timer could fire in the same tick as the 30 ms one on a busy machine
        catch (Exception e) { r.Add(e.Message); }
        try { await Task.Delay(-2); }
        catch (Exception e) { r.Add(e.Message); }
        await Task.Delay(await Task.FromResult(1));
        return string.Join("\n", r);
    }
#pragma warning restore CS8509

    private static async Task Fail(string message, int ms)
    {
        await Task.Delay(ms);
        throw new InvalidOperationException(message);
    }

    public static string NaNs(double d) =>
        (d is double.NaN) + "|" + (d switch { double.NaN => "nan", _ => "num" }) + "|" + Math.Pow(1, d) + "|" + Math.Pow(-1, double.PositiveInfinity)
        + "|" + Math.Clamp(5, d, 10) + "|" + (1 / Math.Clamp(-0.0, 0.0, 1.0)).ToString(CultureInfo.InvariantCulture) + "|" + new List<double> { 1, d }.IndexOf(d) + "|" + Array.IndexOf(new[] { 1, d }, d);

    public static string TextEdges(string s) => string.Join("\n", new List<string>
    {
        Try(() => (s[0] >= '\uD800' && s[0] <= '\uDBFF') + "|" + s.StartsWith("\uD800", StringComparison.Ordinal) + "|" + "\uD800".Length),
        Try(() => double.Parse(",5", CultureInfo.InvariantCulture).ToString()), Try(() => double.Parse("∞", CultureInfo.InvariantCulture).ToString()),
        Try(() => double.Parse("infinity", CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)), Try(() => double.Parse("1,,2", CultureInfo.InvariantCulture).ToString()),
        Try(() => string.IsNullOrEmpty($"{s.Replace("`", "")}" + "b").ToString()),
        Try(() =>
        {
            var crate = new Crate { MyProp = 2, Größe = 3 };
            crate.MyProp += 1;
            return (crate.MyProp + crate.Größe).ToString();
        }),
    });
    public static string Casts(double d)
    {
        double? none = null;
        int? noInt = null;
        return $"{(int)d} {(byte)d} {(uint)d} {(short)d} {(sbyte)d} {(ushort)d} {(int)(char)d} {(int)(float)d}|{(int?)none}|{(byte?)none}|{(byte?)noInt}";
    }

    // Run in V8 only (the tests' Jint resolves timers in call order): the failure that comes first is thrown.
    public static async Task<string> WhenAllSlowFirst()
    {
        try { await Task.WhenAll(Fail("slow", 50), Fail("fast", 1)); }
        catch (Exception e) { return e.Message; }
        return "no throw";
    }
    public static string InitOrder(int k)
    {
        var log = new List<string>();
        string Log(string s)
        {
            log.Add(s);
            return s;
        }
        var crate = new Crate { MyProp = Log("prop").Length + k, Name = Log("name") };
        return string.Join(",", log) + "|" + crate.MyProp + crate.Name;
    }

    public static string Lists()
    {
        var list = new List<int> { 1, 2 };
        IList<int> array = new int[] { 1, 2 };
        return string.Join("\n", new List<string>
        {
            Try(() =>
            {
                var n = 0;
                foreach (var x in list)
                {
                    try { list[5] = 1; }
                    catch (Exception) { }
                    try { list.RemoveAt(5); }
                    catch (Exception) { }
                    n++;
                }
                return n.ToString();
            }),
            Try(() =>
            {
                var n = 0;
                foreach (var x in array)
                {
                    array[0] = 9;
                    n++;
                }
                return n + "|" + array[0];
            }),
            Try(() =>
            {
                var owner = new List<int> { 1, 2 };
                IList<int> alias = owner; // the same list: a write through it changes the list
                foreach (var x in owner) alias[0] = 5;
                return "no throw";
            }),
            Try(() =>
            {
                IList<int> list2 = new List<int> { 1 };
                return list2[3].ToString();
            }),
            Try(() => array[3].ToString()),
            Try(() =>
            {
                IList<int> made = [1, 2];
                foreach (var x in made) made[1] = 3;
                return "no throw";
            }),
        });
    }

    // Run in V8 only, like WhenAllSlowFirst: the Task<T> overloads throw the first task's failure in their order.
    public static async Task<string> WhenAllGeneric()
    {
        try { await Task.WhenAll(FailWith(50, "first-in-array"), FailWith(1, "second-in-array")); }
        catch (Exception e) { return e.Message; }
        return "no throw";
    }

    private static async Task<int> FailWith(int ms, string message)
    {
        await Task.Delay(ms);
        throw new InvalidOperationException(message);
    }

    // Its helper's optional parameters are nullable with defaults: the generated C# must compile (constants).
    public static void Nudge(int? by = 5, Small? size = Small.Max, double? scale = -1.5) => JsConsole.Log(by + "|" + (int?)size + "|" + scale);

#pragma warning disable CS8509 // meant to miss
    public static string NoMatch(float f)
    {
        var small = Small.Zero;
        var odd = (Small)7;
        return string.Join("\n", new List<string>
        {
            Try(() => small switch { Small.Max => "max" }), Try(() => odd switch { Small.Max => "max" }), Try(() => f switch { 1f => "one" }),
        });
    }
#pragma warning restore CS8509
    // In the current culture (the browser's language), as text the invariant culture writes.
    public static string ParseHere(string s) => Try(() => double.Parse(s).ToString(CultureInfo.InvariantCulture) + "|" + 1.5);

    public static string Nulls(string? a, int? n, bool hasCrate)
    {
        Crate? box = hasCrate ? new Crate { Items = new List<int> { 7 }, Name = "xy" } : null;
        string? b = null;
        int? m = null;
        var items = new List<int> { 1, 2, 3 };
        return string.Join("\n", new List<string>
        {
            Try(() => (a == b) + "|" + (a != b) + "|" + (n == m) + "|" + string.Equals(a, b)),
            Try(() =>
            {
                switch (a)
                {
                    case null: return "null";
                    default: return "value";
                }
            }),
            Try(() => (a?.Substring(1).Length).ToString() + "|" + (a?.ToUpper().Length ?? -1)),
            Try(() => (box?.Items[0]).ToString() + "|" + box?.Name.Substring(1) + "|" + (box?.Name.Equals("xy") == true)),
            Try(() =>
            {
                foreach (var x in items) if (x == 2) items.Add(4);
                return "no throw";
            }),
            Try(() =>
            {
                foreach (var x in items) if (x == 4) items.RemoveAt(0);
                return "no throw";
            }),
            Try(() =>
            {
                var array = new[] { 1, 2 };
                foreach (var x in array) array[0] = 5;
                return array[0] + "|" + items.Count;
            }),
        });
    }
}

/// <summary>Data for <see cref="Parity"/>.</summary>
public class Crate
{
    public List<int> Items { get; set; } = new();
    public string Name { get; set; } = "";
    [JsonPropertyName("my-prop")] public int MyProp { get; set; }
    public int Größe { get; set; }
    public int Count { get; set; } = 10;
    public List<float> Fs { get; set; } = new();
    public float? Opt { get; set; }
    public List<float?> Opts { get; set; } = new();
}

/// <summary>An app's exceptions, whose constructors only pass their parameters on.</summary>
public class AppException : Exception
{
    public AppException() { }
    public AppException(string? message) : base(message) { }
}

/// <summary>Passes a parameter and a constant on.</summary>
public class AppArgumentException : ArgumentException
{
    public AppArgumentException(string? param) : base("Bad value.", param) { }
}
/// <summary>A struct for <see cref="Parity"/>.</summary>
public struct Spot
{
    public int X { get; set; }
}
/// <summary>A byte enum for <see cref="Parity"/>.</summary>
public enum Small : byte { Zero = 0, Max = 255 }

/// <summary>A uint flags enum for <see cref="Parity"/>.</summary>
[Flags]
public enum Wide : uint { A = 1, Hi = 0x80000000 }