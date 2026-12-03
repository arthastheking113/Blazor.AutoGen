using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Blazor.AutoGen;

namespace TestClient;

// DataAnnotations on parameters and DTOs, checked by the endpoints with RemoteServerOptions.ValidateRequests.
[Remote("api/validated")]
public interface IValidatedService
{
    Task<string> PlaceAsync(NewOrder order, [Range(1, 10)] int priority);
    [Remote(RemoteHttpMethod.Get, "find/{code}")] Task<string> FindAsync([StringLength(4)] string code, [Range(1, 100)] int page, [Required] string? text);
    Task<int> CountAsync(Dictionary<string, Line> lines);
    Task<string> PingAsync(CancellationToken cancellationToken = default);
    Task<decimal> TotalAsync(Money price);
    Task<string> AttachAsync([Required] Stream file, [Range(1, 5)] int count);
    Task<int> BatchAsync(Batch batch);
    Task<string> StampAsync(Stamped stamped);
    Task<string> ShipAsync(Parcel parcel);
    Task<int> CountLinesAsync(IAsyncEnumerable<Line> lines);
    Task<int> PickyAsync(Picky picky);
}

// Members JSON fills without a setter: a constructor parameter, a [JsonInclude] field. Both are validated.
public sealed class Batch
{
    public Batch(List<Line> lines, Line? first = null) { Lines = lines; First = first; }
    public List<Line> Lines { get; }
    public Line? First { get; }
    [JsonInclude] public Line? Extra;
}

// Members JSON doesn't fill aren't validated: the client can't set them.
public sealed class Stamped
{
    [Display(Name = "Stock code"), StringLength(3)] public string? Code { get; set; }
    [JsonIgnore, Required] public string? ServerStamp { get; set; }
    [Required] public string? Computed => null;
    [JsonIgnore] public Line Hidden { get; set; } = new(0, null);
}

// A value object with computed properties that return new instances: they must not be walked.
public readonly record struct Money(decimal Amount)
{
    public Money Negated => new(-Amount);
    public Money Doubled => new(Amount * 2);
    public Money Halved => new(Amount / 2);
}

public sealed class NewOrder : IValidatableObject
{
    [Required] public string? Customer { get; set; }
    [JsonPropertyName("ref"), StringLength(3)] public string? Reference { get; set; }
    public List<Line> Lines { get; set; } = [];
    public Box? Box { get; set; } // a nullable struct is looked into

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Lines.Count == 0) yield return new ValidationResult("An order needs a line.", [nameof(Lines)]);
    }
}

public record struct Box([property: Range(1, 9)] int Size);

public sealed record Line([property: Range(1, 99)] int Quantity, [property: Required] string? Sku);

// A DTO whose constructor refuses a value: that's the caller's 400, not the server's 500.
public sealed class Picky
{
    public Picky(int n) => N = n >= 0 ? n : throw new ArgumentOutOfRangeException(nameof(n), "n can't be negative.");
    public int N { get; }
}

// A positional record's rules written on its parameters (no 'property:' target): read from the constructor.
public sealed record Parcel([Range(1, 9)] int Weight, [Required, Display(Name = "Parcel label")] string? Label);
