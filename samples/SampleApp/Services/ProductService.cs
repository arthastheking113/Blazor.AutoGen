using System.Collections.Concurrent;
using SampleApp.Client.Services;

namespace SampleApp.Services;

// The only implementation you write: an in-memory catalog shared by every user, so the sample needs no database
// table. Runs in-process for server rendering and behind the generated api/products endpoints for WebAssembly.
public class ProductService : IProductService
{
    private static readonly ConcurrentDictionary<int, Product> Catalog = new(Seed());
    private static int _lastId = Catalog.Keys.Max();

    private static IEnumerable<KeyValuePair<int, Product>> Seed()
    {
        string[] adjectives = ["Blue", "Recycled", "Compact", "Large", "Classic", "Bamboo", "Steel", "Soft", "Folding", "Glass"];
        var nouns = new Dictionary<Category, string[]>
        {
            [Category.Office] = ["Pen", "Notebook", "Stapler", "Desk lamp", "Folder", "Ruler"],
            [Category.Art] = ["Brush", "Canvas", "Easel", "Sketchbook", "Palette", "Pastels"],
            [Category.Kitchen] = ["Mug", "Teapot", "Bowl", "Whisk", "Cutting board", "Jar"],
            [Category.Garden] = ["Planter", "Trowel", "Watering can", "Hose", "Gloves", "Seed tray"],
        };
        var id = 0;
        foreach (var (category, names) in nouns)
            foreach (var noun in names)
                foreach (var adjective in adjectives)
                {
                    id++;
                    yield return new(id, new Product(id, $"{adjective} {noun}", category, 2.5m + id % 37 * 1.25m, id % 11));
                }
    }

    private static IEnumerable<Product> Matching(string? text, IReadOnlyCollection<Category> categories) =>
        Catalog.Values
            .Where(p => string.IsNullOrWhiteSpace(text) || p.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Where(p => categories.Count == 0 || categories.Contains(p.Category))
            .OrderBy(p => p.Id);

    public Task<Product[]> SearchAsync(string? text, Category[] categories, int page, int pageSize) =>
        Task.FromResult(Matching(text, categories)
            .Skip((Math.Max(page, 1) - 1) * Math.Clamp(pageSize, 1, 100))
            .Take(Math.Clamp(pageSize, 1, 100))
            .ToArray());

    public Task<Product[]> ListAllAsync() => Task.FromResult(Matching(null, []).ToArray());

    public Task<int> CountAsync() => Task.FromResult(Catalog.Count);

    public Task<Product?> GetAsync(int id) => Task.FromResult(Catalog.GetValueOrDefault(id));

    public Task<Product[]> FindByFilterAsync(ProductFilter filter) =>
        Task.FromResult(Matching(filter.Text, []).Where(p => p.Price <= filter.MaxPrice).Take(20).ToArray());

    // Anyone may add and edit products so the demo works without signing in. Writes are still bounded: the catalog is
    // shared and in memory, so an open endpoint must not let one client grow it without limit. A real app would put
    // [Authorize] on these methods, as DeleteAsync has.
    private const int MaxProducts = 1_000;
    private const int MaxNameLength = 100;
    private static readonly Lock CreateLock = new();

    public Task<Product> CreateAsync(NewProduct product)
    {
        var name = CleanName(product.Name);
        lock (CreateLock) // the count check and the add together, so concurrent calls can't pass MaxProducts
        {
            if (Catalog.Count >= MaxProducts) throw new InvalidOperationException($"The demo catalog is full ({MaxProducts} products).");
            var created = new Product(++_lastId, name, product.Category, product.Price, product.Stock);
            Catalog[created.Id] = created;
            return Task.FromResult(created);
        }
    }

    // Only an existing product: a PUT with a new id would otherwise add products past MaxProducts.
    public Task<Product> UpdateAsync(Product product)
    {
        if (!Catalog.ContainsKey(product.Id)) throw new KeyNotFoundException($"Product #{product.Id} doesn't exist.");
        return Task.FromResult(Catalog[product.Id] = product with { Name = CleanName(product.Name) });
    }

    private static string CleanName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed)) throw new ArgumentException("A product needs a name.", nameof(name));
        return trimmed.Length > MaxNameLength ? trimmed[..MaxNameLength] : trimmed;
    }

    public Task<Product?> SetPriceAsync(int id, decimal price) =>
        Task.FromResult(Catalog.TryGetValue(id, out var product) ? Catalog[id] = product with { Price = price } : null);

    public Task<bool> DeleteAsync(int id) => Task.FromResult(Catalog.TryRemove(id, out _));
}
