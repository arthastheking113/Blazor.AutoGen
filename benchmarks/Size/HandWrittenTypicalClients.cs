using System.Globalization;
using System.Net.Http.Json;
using System.Text;

namespace SampleApp.Client.Services;

// Hand-written clients in the style many teams write them: one async method per call, each building its own
// HttpRequestMessage, checking the status with an error message naming the call, and a request DTO per body
// method. The same HTTP calls as the generated proxies for IWeatherService and IProductService. measure.ps1
// compares it with the generated code and with the minimal style in HandWrittenClients.cs. Not compiled as part of
// the repository.
public sealed class WeatherClient(HttpClient http) : IWeatherService
{
    public async Task<WeatherForecast[]> GetForecastAsync(int days, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "_remote/SampleApp.Client.Services.IWeatherService/GetForecastAsync?days=" + days.ToString(CultureInfo.InvariantCulture));
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"GetForecastAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<WeatherForecast[]>(cancellationToken))!;
    }

    public async Task<string> GetSignedInUserAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "_remote/SampleApp.Client.Services.IWeatherService/GetSignedInUserAsync");
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"GetSignedInUserAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<string>())!;
    }
}

public sealed record FindByFilterRequest(ProductFilter Filter);
public sealed record CreateProductRequest(NewProduct Product);
public sealed record UpdateProductRequest(Product Product);
public sealed record SetPriceRequest(int Id, decimal Price);

public sealed class ProductClient(HttpClient http) : IProductService
{
    public async Task<Product[]> SearchAsync(string? text, Category[] categories, int page, int pageSize)
    {
        var query = new StringBuilder("api/products/SearchAsync?page=").Append(page.ToString(CultureInfo.InvariantCulture));
        query.Append("&pageSize=").Append(pageSize.ToString(CultureInfo.InvariantCulture));
        if (text is not null) query.Append("&text=").Append(Uri.EscapeDataString(text));
        foreach (var category in categories) query.Append("&categories=").Append(category);
        using var request = new HttpRequestMessage(HttpMethod.Get, query.ToString());
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"SearchAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Product[]>())!;
    }

    public async Task<Product[]> ListAllAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/products/ListAllAsync");
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"ListAllAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Product[]>())!;
    }

    public async Task<int> CountAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/products/CountAsync");
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"CountAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<int>();
    }

    public async Task<Product?> GetAsync(int id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/products/GetAsync?id=" + id.ToString(CultureInfo.InvariantCulture));
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"GetAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<Product?>();
    }

    public async Task<Product[]> FindByFilterAsync(ProductFilter filter)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/products/FindByFilterAsync")
        {
            Content = JsonContent.Create(new FindByFilterRequest(filter)),
        };
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"FindByFilterAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Product[]>())!;
    }

    public async Task<Product> CreateAsync(NewProduct product)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/products/CreateAsync")
        {
            Content = JsonContent.Create(new CreateProductRequest(product)),
        };
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"CreateAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Product>())!;
    }

    public async Task<Product> UpdateAsync(Product product)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "api/products/UpdateAsync")
        {
            Content = JsonContent.Create(new UpdateProductRequest(product)),
        };
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"UpdateAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Product>())!;
    }

    public async Task<Product?> SetPriceAsync(int id, decimal price)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, "api/products/price")
        {
            Content = JsonContent.Create(new SetPriceRequest(id, price)),
        };
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"SetPriceAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<Product?>();
    }

    public async Task<bool> DeleteAsync(int id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "api/products/DeleteAsync?id=" + id.ToString(CultureInfo.InvariantCulture));
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"DeleteAsync failed: {(int)response.StatusCode} {response.StatusCode}.", null, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<bool>();
    }
}
