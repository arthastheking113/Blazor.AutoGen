using Blazor.AutoGen;

// Every [Remote] interface in this assembly follows the same naming as a typical API controller, and stays POST
// (these tests check POST routes; method names picking the HTTP method is tested by TestNamedContracts).
[assembly: RemoteConvention("api/[service]/[method]", Casing = RemoteRouteCasing.KebabCase, HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)]

namespace TestContracts;

public record StockItem(string Sku, int Quantity);

[Remote]
public interface IInventoryService
{
    Task<StockItem[]> GetStockAsync(string[] skus);        // POST api/inventory/get-stock-skus (overloaded, so both get a suffix)
    Task<StockItem[]> GetStockAsync(string warehouse, int minimum); // overload: api/inventory/get-stock-warehouse-minimum
}
