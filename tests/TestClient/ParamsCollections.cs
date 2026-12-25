#if NET10_0_OR_GREATER // C# 13
using System.Collections;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Blazor.AutoGen;

namespace TestClient;

/// <summary>A collection that isn't .NET's: the last one added comes first.</summary>
public class Newest : IEnumerable<int>
{
    private readonly List<int> _items = [];
    public void Add(int item) => _items.Insert(0, item);
    public IEnumerator<int> GetEnumerator() => _items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public class Distinct(params HashSet<int> items)
{
    public int Count => items.Count;
}

public static class TakesParams
{
    public static string Set(params HashSet<int> a) { a.Add(77); return a.Count + (a.Contains(1) ? "+" : "-"); }
    public static string Sorted(params SortedSet<int> a) => string.Join(",", a) + a.Contains(3);
    public static string Own(string s, params Newest a) => s + string.Join(",", a);
    public static int Array(params ImmutableArray<int> a) => a.Length;
    public static int Immutable(params ImmutableList<int> a) => a.Add(5).Count;
    public static int List(params IList<int> a) { a.Add(1); return a.Count; }
    public static int Collection(params ICollection<int> a) { a.Add(1); return a.Count; }
    public static int Observable(params ObservableCollection<string> a) { a.Add("z"); return a.Count; }
}

[ClientOnly]
public static partial class ParamsCollections
{
    private static string Here(params HashSet<int> a) { a.Add(77); return a.Count + (a.Contains(1) ? "+" : "-"); }

    public static string Run()
    {
        int Local(params HashSet<int> a) => a.Count;
        return string.Join("|", TakesParams.Set(1, 1, 2), TakesParams.Set(), Here(1, 1, 2), Here(), Local(4, 4), TakesParams.Sorted(3, 1, 1, 2), TakesParams.Own("x", 1, 2), new Distinct(1, 1).Count,
            TakesParams.Array(1, 2), TakesParams.Immutable(1, 2), TakesParams.List(1, 2), TakesParams.Collection(1, 2), TakesParams.Observable("a"));
    }
}
#endif
