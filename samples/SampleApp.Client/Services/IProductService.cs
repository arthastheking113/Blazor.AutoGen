using System.ComponentModel.DataAnnotations;
using Blazor.AutoGen;
using Microsoft.AspNetCore.Authorization;

namespace SampleApp.Client.Services;

public enum Category { Office, Art, Kitchen, Garden }

public record Product(int Id, string Name, Category Category, decimal Price, int Stock);
// The endpoints check these rules (RemoteServerOptions.ValidateRequests, on by default): an empty name answers 400 with
// the error, which the Products page shows.
public record NewProduct(
    [Required, StringLength(100)] string Name,
    Category Category,
    [Range(typeof(decimal), "0", "10000")] decimal Price,
    [Range(0, 100000)] int Stock);
public record ProductFilter(string? Text, decimal MaxPrice);

// Every HTTP method in one contract. The comments show what the WebAssembly proxy sends; on the server
// the same calls run in-process. Routes are under api/products instead of the default /_remote/...
[Remote("api/products")]
public interface IProductService
{
    // GET api/products/SearchAsync?text=pen&categories=Office&categories=Art&page=1&pageSize=20
    Task<Product[]> SearchAsync(string? text, Category[] categories, int page, int pageSize);

    // GET api/products/ListAllAsync: a large response, Brotli-compressed because the server opts in
    Task<Product[]> ListAllAsync();

    // GET api/products/CountAsync
    Task<int> CountAsync();

    // GET api/products/GetAsync?id=5
    Task<Product?> GetAsync(int id);

    // POST with a JSON body. "Find" would make it a GET, but a DTO can't go in a query string, so it would stay
    // POST anyway (the build says so with BAG017, info); saying it explicitly keeps the build quiet.
    [Remote(Method = RemoteHttpMethod.Post)]
    Task<Product[]> FindByFilterAsync(ProductFilter filter);

    // POST api/products/CreateAsync, the product in the JSON body (no matching word)
    Task<Product> CreateAsync(NewProduct product);

    // PUT api/products/UpdateAsync, the whole product in the JSON body
    Task<Product> UpdateAsync(Product product);

    // PATCH api/products/price: "Set" isn't one of the words, so the method says it explicitly
    [Remote(RemoteHttpMethod.Patch, "price")]
    Task<Product?> SetPriceAsync(int id, decimal price);

    // DELETE api/products/DeleteAsync?id=5, for signed-in users only
    [Authorize]
    Task<bool> DeleteAsync(int id);
}
