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
