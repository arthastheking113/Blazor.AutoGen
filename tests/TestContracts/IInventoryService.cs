using InteractiveAutoCodeGen;

// Every [Remote] interface in this assembly follows the same naming as a typical API controller.
[assembly: RemoteConvention("api/[service]/[method]", Casing = RemoteRouteCasing.KebabCase)]

namespace TestContracts;

public record StockItem(string Sku, int Quantity);

[Remote]
public interface IInventoryService
{
    Task<StockItem[]> GetStockAsync(string[] skus);        // POST api/inventory/get-stock-skus (overloaded, so both get a suffix)
    Task<StockItem[]> GetStockAsync(string warehouse, int minimum); // overload: api/inventory/get-stock-warehouse-minimum
}
