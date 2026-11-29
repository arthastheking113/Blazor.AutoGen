using InteractiveAutoCodeGen;

// File-scoped, deeply nested namespace.
namespace TestClient.Deep.Nested.Space;

[Remote]
public interface IDeepService
{
    Task<int[]> RangeAsync(int start, int count);
}
