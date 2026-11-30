using Blazor.AutoGen;
using Microsoft.AspNetCore.Authorization;

namespace SampleApp.Client.Services;

public record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}

// The only contract you write. The generator turns it into an HttpClient proxy here
// and endpoints in the server project. Both methods start with "Get", and RemoteSetup.cs turns on
// RemoteHttpMethods.FromName, so both are GETs: GET /_remote/SampleApp.Client.Services.IWeatherService/GetForecastAsync?days=5
[Remote]
public interface IWeatherService
{
    Task<WeatherForecast[]> GetForecastAsync(int days, CancellationToken cancellationToken = default);

    [Authorize]
    Task<string> GetSignedInUserAsync();
}
