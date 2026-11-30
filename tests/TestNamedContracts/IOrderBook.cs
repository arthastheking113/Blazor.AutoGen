using Blazor.AutoGen;

// No route template: default routes, HTTP methods from the method names.
[assembly: RemoteConvention(HttpMethods = RemoteHttpMethods.FromName)]

namespace TestNamedContracts;

public record Entry(int Id, string Name, int Quantity);
public record EntryFilter(string? Text, int MinimumQuantity);

[Remote]
public interface IOrderBook
{
    Task<Entry?> GetAsync(int id);                          // GET
    Task<Entry[]> FindByName(string name);                  // GET
    Task<Entry[]> ListAsync(int[] ids);                     // GET, a collection in the query string
    Task<Entry[]> SearchAsync(string? text, int page);      // GET
    Task<int> CountAsync();                                 // GET, no parameters
    Task<Entry[]> GetByFilterAsync(EntryFilter filter);     // stays POST: a DTO can't go in a query string (BAG017)
    Task<bool> DeleteAsync(int id);                         // DELETE
    Task RemoveAllAsync();                                  // DELETE, no result
    Task<Entry> UpdateAsync(Entry entry);                   // PUT
    Task<Entry> ReplaceAsync(int id, Entry entry);          // PUT
    Task<Entry> PatchNameAsync(int id, string name);        // PATCH
    Task<Entry> CreateAsync(string name, int quantity);     // POST: no matching word
    Task<string> Getaway();                                 // POST: the word is "Getaway"
    [Remote(Method = RemoteHttpMethod.Post)]
    Task<Entry> GetOrCreateAsync(string name);              // POST: explicit wins over the name
}
