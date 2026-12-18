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