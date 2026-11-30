using System.Globalization;
using System.Net.Http.Json;
using System.Text;

namespace SampleApp.Client.Services;

// What you'd write by hand without Blazor.AutoGen: the same HTTP calls the generated proxies make for
// IWeatherService and IProductService. measure.ps1 builds the sample client with these instead of the generator
// to compare download sizes. Not compiled as part of the repository.
public sealed class WeatherClient(HttpClient http) : IWeatherService
{
    private const string Base = "_remote/SampleApp.Client.Services.IWeatherService/";

    public async Task<WeatherForecast[]> GetForecastAsync(int days, CancellationToken cancellationToken = default) =>
        (await http.GetFromJsonAsync<WeatherForecast[]>(Base + "GetForecastAsync?days=" + days.ToString(CultureInfo.InvariantCulture), cancellationToken))!;

    public async Task<string> GetSignedInUserAsync() =>
        (await http.GetFromJsonAsync<string>(Base + "GetSignedInUserAsync"))!;
}

public sealed class ProductClient(HttpClient http) : IProductService
{
    private const string Base = "api/products/";

    public async Task<Product[]> SearchAsync(string? text, Category[] categories, int page, int pageSize)
    {
        var query = new StringBuilder();
        if (text is not null) query.Append("text=").Append(Uri.EscapeDataString(text)).Append('&');
        foreach (var category in categories) query.Append("categories=").Append(category).Append('&');
        query.Append("page=").Append(page.ToString(CultureInfo.InvariantCulture));
        query.Append("&pageSize=").Append(pageSize.ToString(CultureInfo.InvariantCulture));
        return (await http.GetFromJsonAsync<Product[]>(Base + "SearchAsync?" + query))!;
    }

    public async Task<Product[]> ListAllAsync() => (await http.GetFromJsonAsync<Product[]>(Base + "ListAllAsync"))!;

    public Task<int> CountAsync() => http.GetFromJsonAsync<int>(Base + "CountAsync");

    public Task<Product?> GetAsync(int id) => http.GetFromJsonAsync<Product?>(Base + "GetAsync?id=" + id.ToString(CultureInfo.InvariantCulture));

    public Task<Product[]> FindByFilterAsync(ProductFilter filter) => SendAsync<Product[]>(HttpMethod.Post, "FindByFilterAsync", new FilterBody(filter));

    public Task<Product> CreateAsync(NewProduct product) => SendAsync<Product>(HttpMethod.Post, "CreateAsync", new NewProductBody(product));

    public Task<Product> UpdateAsync(Product product) => SendAsync<Product>(HttpMethod.Put, "UpdateAsync", new ProductBody(product));

    public Task<Product?> SetPriceAsync(int id, decimal price) => SendAsync<Product?>(HttpMethod.Patch, "price", new PriceBody(id, price));

    public async Task<bool> DeleteAsync(int id)
    {
        using var response = await http.DeleteAsync(Base + "DeleteAsync?id=" + id.ToString(CultureInfo.InvariantCulture));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<bool>();
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, Base + path) { Content = JsonContent.Create(body, body.GetType()) };
        using var response = await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private sealed record FilterBody(ProductFilter Filter);
    private sealed record NewProductBody(NewProduct Product);
    private sealed record ProductBody(Product Product);
    private sealed record PriceBody(int Id, decimal Price);
}
