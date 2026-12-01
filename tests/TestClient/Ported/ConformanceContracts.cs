// Scenario types ported from the System.Text.Json tests in dotnet/runtime
// (src/libraries/System.Text.Json/tests/Common: RequiredKeywordTests, PropertyVisibilityTests.InitOnly, PolymorphicTests,
// ExtensionDataTests, NumberHandlingTests, ConstructorTests, CollectionTests, NullableAnnotationsTests, UnsupportedTypesTests).
// Original tests: Licensed to the .NET Foundation under one or more agreements. The .NET Foundation licenses them under
// the MIT license. See THIRD-PARTY-NOTICES.md.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Blazor.AutoGen;

namespace TestClient.Ported;

// RequiredKeywordTests
public class RequiredPerson
{
    public required string FirstName { get; set; }
    public string MiddleName { get; set; } = "";
    public required string? LastName { get; set; }
}

// PropertyVisibilityTests.InitOnly
public class InitOnly
{
    public int MyInt { get; init; }
    [JsonPropertyName("CustomName")] public int Renamed { get; init; }
    [JsonInclude] public int IncludedPrivateInit { get; private init; }
    public int NotIncludedPrivateInit { get; private init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Always)] public int Ignored { get; init; }
    public string Name { get; init; } = "DefaultName";
    public int Number { get; init; } = 42;

    public static InitOnly Sample() => new()
    {
        MyInt = 1, Renamed = 2, IncludedPrivateInit = 3, NotIncludedPrivateInit = 4, Ignored = 5, Name = "set", Number = 99,
    };
}

// PolymorphicTests: with attributes the derived type survives; without, only the declared type does.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]
[JsonDerivedType(typeof(Dog), "dog")]
[JsonDerivedType(typeof(Cat), "cat")]
public abstract class Animal
{
    public string Name { get; set; } = "";
}

public class Dog : Animal { public bool GoodBoy { get; set; } }
public class Cat : Animal { public int Lives { get; set; } }

public class Shape { public string Label { get; set; } = ""; }
public class Circle : Shape { public double Radius { get; set; } }

public class Bag { public object? Anything { get; set; } }

// ExtensionDataTests
public class WithOverflow
{
    public int Known { get; set; }
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public class WithJsonObjectOverflow
{
    public int Id { get; set; }
    [JsonExtensionData] public JsonObject? Extra { get; set; }
}

// ConstructorTests
public class WithCtor
{
    [JsonConstructor]
    public WithCtor(decimal myDecimal, string name)
    {
        MyDecimal = myDecimal;
        Name = name;
    }

    public decimal MyDecimal { get; }
    public string Name { get; }
}

public record PositionalRecord(int Id, string Name, [property: JsonIgnore] string? Secret = null);

// NumberHandlingTests, Ieee754 tests
public class Numbers
{
    public Half Half { get; set; }
    public Int128 Int128 { get; set; }
    public UInt128 UInt128 { get; set; }
    public decimal Decimal { get; set; }
    public long Long { get; set; }
    public ulong ULong { get; set; }
    public double Double { get; set; }
    public float Float { get; set; }
    public byte Byte { get; set; }
    public sbyte SByte { get; set; }
    public short Short { get; set; }
    public ushort UShort { get; set; }
}

[Flags] public enum Permissions { None = 0, Read = 1, Write = 2, Admin = 4 }
public enum Color { Red, Green, Blue }

// Special values used across the System.Text.Json tests.
public class Values
{
    public DateTime Utc { get; set; }
    public DateTime Local { get; set; }
    public DateTime Unspecified { get; set; }
    public DateTimeOffset Offset { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly Time { get; set; }
    public TimeSpan Span { get; set; }
    public Guid Guid { get; set; }
    public Uri? Absolute { get; set; }
    public Uri? Relative { get; set; }
    public Version? Version { get; set; }
    public char Char { get; set; }
    public byte[]? Bytes { get; set; }
    public string? Text { get; set; }
    public Permissions Flags { get; set; }
    public Color Undefined { get; set; }
}

// CollectionTests
public class Collections
{
    public ImmutableArray<int> ImmutableArray { get; set; }
    public ImmutableList<string>? ImmutableList { get; set; }
    public ImmutableDictionary<string, int>? ImmutableDictionary { get; set; }
    public ImmutableHashSet<int>? ImmutableHashSet { get; set; }
    public ImmutableSortedSet<int>? ImmutableSortedSet { get; set; }
    public ImmutableStack<int>? ImmutableStack { get; set; }
    public ImmutableQueue<int>? ImmutableQueue { get; set; }
    public Stack<int>? Stack { get; set; }
    public Queue<int>? Queue { get; set; }
    public HashSet<string>? HashSet { get; set; }
    public SortedSet<int>? SortedSet { get; set; }
    public LinkedList<int>? LinkedList { get; set; }
    public ConcurrentDictionary<string, int>? ConcurrentDictionary { get; set; }
    public ConcurrentQueue<int>? ConcurrentQueue { get; set; }
    public KeyValuePair<string, int> Pair { get; set; }
    public int[][]? Jagged { get; set; }
    public List<int?>? NullableItems { get; set; }
    public IReadOnlyDictionary<string, string>? ReadOnlyDictionary { get; set; }
    public ReadOnlyMemory<byte> Memory { get; set; }
}

// CollectionTests.Dictionary.NonStringKey
public class Keys
{
    public Dictionary<bool, int>? Bool { get; set; }
    public Dictionary<Color, int>? Enum { get; set; }
    public Dictionary<Permissions, int>? Flags { get; set; }
    public Dictionary<DateTime, int>? DateTime { get; set; }
    public Dictionary<DateTimeOffset, int>? DateTimeOffset { get; set; }
    public Dictionary<TimeSpan, int>? TimeSpan { get; set; }
    public Dictionary<Guid, int>? Guid { get; set; }
    public Dictionary<Version, int>? Version { get; set; }
    public Dictionary<Uri, int>? Uri { get; set; }
    public Dictionary<char, int>? Char { get; set; }
    public Dictionary<Int128, int>? Int128 { get; set; }
    public Dictionary<Half, int>? Half { get; set; }
    public Dictionary<long, string>? Long { get; set; }
}

// NullableAnnotationsTests
public class NullableDto
{
    public string NonNullable { get; set; } = "";
    public int? MaybeInt { get; set; }
}

// UnsupportedTypesTests
public class HasType { public Type? Type { get; set; } }

public class Node
{
    public int Value { get; set; }
    public Node? Next { get; set; }
}

[Remote]
public interface IConformanceService
{
    Task<RequiredPerson> RequiredAsync(RequiredPerson value);
    Task<InitOnly> InitOnlyAsync(InitOnly value);
    Task<Animal> AnimalAsync(Animal value);
    Task<List<Animal>> AnimalsAsync(List<Animal> value);
    Task<Shape> ShapeAsync(Shape value);
#pragma warning disable BAG008 // kept on purpose: the test documents object members coming back as JsonElement
    Task<Bag> BagAsync(Bag value);
#pragma warning restore BAG008
    Task<WithOverflow> OverflowAsync(WithOverflow value);
#pragma warning disable BAG015 // kept on purpose: the test documents the System.Text.Json 8-10 bug
    Task<WithJsonObjectOverflow> JsonObjectOverflowAsync(WithJsonObjectOverflow value);
#pragma warning restore BAG015
    Task<WithCtor> CtorAsync(WithCtor value);
    Task<PositionalRecord> RecordAsync(PositionalRecord value);
    Task<Numbers> NumbersAsync(Numbers value);
    Task<double> DoubleAsync(double value);
    Task<Values> ValuesAsync(Values value);
#pragma warning disable BAG008 // kept on purpose: the test documents stack reversal
    Task<Collections> CollectionsAsync(Collections value);
#pragma warning restore BAG008
    Task<Keys> KeysAsync(Keys value);
    Task<NullableDto> NullableAsync(NullableDto value);
    Task<HasType> UnsupportedAsync(HasType value);
    Task<Node> NodeAsync(Node value);
    Task<string> TextAsync(string value);
    Task<JsonElement> ElementAsync(JsonElement value);
    Task<JsonNode?> JsonNodeAsync(JsonNode? value);
}
