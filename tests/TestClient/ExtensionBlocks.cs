#if NET10_0_OR_GREATER // C# 14
using Blazor.AutoGen;

namespace TestClient;

public static class TextExtensions
{
    extension(string text)
    {
        public int Words => text.Split(' ').Length;
        public string Cut(int length = 3) { var whole = text; return whole.Length > length ? whole[..length] + "~" : whole; }
        public static string Hello(string to) => "hi " + to;
        public static string Nothing => "-";
    }

    extension<T>(IEnumerable<T> items)
    {
        public T Second() => items.Skip(1).First();
        public bool Many => items.Count() > 2;
        public IEnumerable<T> Every(int n) { var i = 0; foreach (var item in items) if (i++ % n == 0) yield return item; }
    }

    extension(int number)
    {
        public bool Odd => number % 2 != 0;
        public async Task<int> LaterAsync() { await Task.Delay(1); return number + 1; }
    }
}

[ClientOnly]
public static partial class ExtensionBlocks
{
    extension(string text)
    {
        public string Twice() => text + text;
    }

    public static async Task<string> Run()
    {
        string? none = null;
        var numbers = new List<int> { 4, 5, 6 };
        return string.Join("|", "a b c".Words, "hello".Cut(), "hello".Cut(length: 1), string.Hello("you"), string.Nothing, TextExtensions.Cut("static", 2), TextExtensions.Second(numbers), "ab".Twice().Cut(),
            numbers.Second(), new[] { "p", "q" }.Second(), numbers.Many, string.Join(",", numbers.Every(2)), 5.Odd, 4.Odd, await 4.LaterAsync(),
            none?.Words ?? -1, none?.Twice() ?? "null", string.Join(",", new[] { "a b", "c" }.Select(x => x.Words)));
    }
}
#endif
