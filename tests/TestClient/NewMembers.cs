// C# 14 (the .NET 10 SDK's compiler): partial constructors and events, operators that change their object, 'field'.
#if NET10_0_OR_GREATER
using Blazor.AutoGen;

namespace TestClient;

public partial class Made
{
    public string Text = "s";
    private static Action? _hit;
    public Made() : this(1, "z") { Text += "!"; }
    public partial Made(int a, string b);
    public static partial event Action Hit;
    public partial string Name { get; set; }
    public static void Fire() => _hit?.Invoke();
}

public partial class Made
{
    private string _name = "q";
    public partial Made(int a, string b) { Text = b + a; }
    public static partial event Action Hit { add => _hit += value; remove => _hit -= value; }
    public partial string Name { get => _name; set => _name = value.Trim(); }
}

public class MadeToo : Made
{
    public MadeToo() : base(7, "too") { }
}

public class Counter
{
    public int V;
    public event Action? Changed;
    public void operator +=(int n) { V += n; Changed?.Invoke(); }
    public void operator ++() => V++;
}

public struct Tally
{
    public int V;
    public int Raised { get; set => field = value + 1; }
    public void operator +=(int n) => V += n;
    public void operator ++() => V++;
}

public record struct Clean(int A)
{
    public string Name { get => field ?? "-"; set; }
    public int Twice { get; init => field = value * 2; }
}

public class Hamper
{
    public int[] Items = [3, 4];
}

public static class HamperExtensions
{
    extension(Hamper hamper)
    {
        public IEnumerator<int> GetEnumerator() { foreach (var item in hamper.Items) yield return item; }
    }
}

[ClientOnly]
public static partial class NewMembers
{
    public static string Run()
    {
        var log = new List<string> { new Made(3, "x").Text, new Made().Text, new MadeToo().Text };
        Action hit = () => log.Add("hit");
        Made.Hit += hit;
        Made.Fire();
        Made.Hit -= hit;
        Made.Fire();
        var made = new Made();
        log.Add(made.Name);
        made.Name = " n ";
        log.Add(made.Name);

        var counter = new Counter();
        var same = counter;
        Counter? some = counter, none = null;
        some?.Changed += () => log.Add("changed");
        none?.Changed += () => log.Add("never");
        counter += 5;
        counter++;
        var got = ++counter;
        log.Add(same.V + " " + got.V);
        Counter gone = null!;
        try { gone += 1; log.Add("no"); } catch (NullReferenceException) { log.Add("null"); }

        var tally = new Tally { Raised = 3 };
        var copy = tally;
        tally += 2;
        ++tally;
        var other = tally += 5;
        other += 1;
        Tally[] all = [new()];
        all[0] += 3;
        log.Add(tally.V + " " + copy.V + " " + other.V + " " + all[0].V + " " + tally.Raised);

        var clean = new Clean(1) { Name = "x", Twice = 3 };
        var changed = clean with { Name = null!, Twice = 5, A = 9 };
        log.Add(changed.Name + changed.Twice + changed.A + clean.Twice);

        foreach (var item in new Hamper()) log.Add("" + item);
        return string.Join("|", log);
    }
}
#endif
