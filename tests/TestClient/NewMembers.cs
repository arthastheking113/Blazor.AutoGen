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

public class Meter
{
    public int V;
    public virtual void operator +=(int n) => V += n;
    public virtual void operator ++() => V++;
}

public class DoubleMeter : Meter
{
    public override void operator +=(int n) => V += n * 2;
    public override void operator ++() => V += 10;
}

public interface ICounts
{
    int V { get; }
    void operator +=(int n);
}

public struct Counts : ICounts
{
    public int V { get; private set; }
    public void operator +=(int n) => V += n;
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

/// <summary>Setters that hand 'field' on by reference.</summary>
public class Aged
{
    public string Log = "";
    public int Age { get; set => Set(ref field, value, "Age"); }
    public int Read { get => field; set { int.TryParse("4", out field); Interlocked.Increment(ref field); ref var place = ref field; place += value; } }
    private void Set<T>(ref T field, T value, string name)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        Log += name + value;
    }
}

[ClientOnly]
public static partial class NewMembers
{
    private static T Add3<T>(T counts) where T : struct, ICounts { counts += 3; return counts; }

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

        var person = new Aged { Age = 5 };
        person.Age = 5;
        person.Age = 6;
        person.Read = 10;
        log.Add(person.Log + person.Age + person.Read);

        foreach (var item in new Hamper()) log.Add("" + item);

        // The operator of the object's own type runs, whatever it's held as.
        Meter meter = new DoubleMeter();
        meter += 2;
        meter++;
        ICounts counts = new Counts();
        counts += 4;
        log.Add(meter.V + " " + (meter += 1).V + " " + counts.V + " " + Add3(new Counts()).V);
        return string.Join("|", log);
    }
}
#endif
