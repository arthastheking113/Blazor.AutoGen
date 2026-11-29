using InteractiveAutoCodeGen;
using StjIgnore = System.Text.Json.Serialization.JsonIgnoreAttribute;
using StjName = System.Text.Json.Serialization.JsonPropertyNameAttribute;

namespace TestClient;

// One DTO used by both parsers: a Newtonsoft MVC API and the System.Text.Json remote calls.
// Each Newtonsoft attribute has its System.Text.Json twin, so the generator does not warn.
public class SharedDto
{
    [Newtonsoft.Json.JsonProperty("full_name"), StjName("full_name")]
    public string FullName { get; set; } = "";

    public int ItemCount { get; set; }

    [Newtonsoft.Json.JsonIgnore, StjIgnore]
    public string Secret { get; set; } = "";
}

// Only Newtonsoft can set this private setter. The generator warns (IACG010); suppressed here on purpose
// so a test can show what the warning protects against.
public class NewtonsoftOnlyDto
{
    [Newtonsoft.Json.JsonConstructor]
    private NewtonsoftOnlyDto() { }

    public NewtonsoftOnlyDto(int value) => Number = value; // System.Text.Json cannot bind 'value' to Number

    [Newtonsoft.Json.JsonProperty]
    public int Number { get; private set; }
}

[Remote]
public interface IJsonService
{
    Task<SharedDto> EchoSharedAsync(SharedDto dto);
    Task<Status> EchoStatusAsync(Status status);
    Task<Dictionary<string, decimal>> EchoNumbersAsync(Dictionary<string, decimal> values);
#pragma warning disable IACG010
    Task<int> ReadNewtonsoftOnlyAsync(NewtonsoftOnlyDto dto);
#pragma warning restore IACG010
}
