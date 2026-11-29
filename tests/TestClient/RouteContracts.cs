using InteractiveAutoCodeGen;

namespace TestClient;

// The whole interface under one prefix, with per-method routes and overloads.
[Remote("api/catalog")]
public interface ICatalogService
{
    Task<string> FindAsync(string name);              // POST api/catalog/FindAsync-name
    Task<string> FindAsync(int id, int page);         // POST api/catalog/FindAsync-id-page
    Task<string> FindAsync();                         // POST api/catalog/FindAsync

    [Remote("by-key")]                                // POST api/catalog/by-key (relative to the interface)
    Task<string> LookupAsync(string key);

    [Remote("/api/search/everything")]                // POST api/search/everything (absolute)
    Task<string> SearchAsync(string query);
}

// Only some methods remote; one of them routed on its own.
public interface IReportService
{
    [Remote("/api/reports/daily")] Task<int> DailyAsync(DateOnly day);
    Task<int> RebuildAsync();                         // server only
}
