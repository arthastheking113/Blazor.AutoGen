using InteractiveAutoCodeGen;
using Microsoft.AspNetCore.Authorization;

namespace SampleApp.Client.Services;

public record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}

// The only contract you write. The generator turns it into an HttpClient proxy here
// and POST endpoints in the server project.
[Remote]
public interface IWeatherService
{
    Task<WeatherForecast[]> GetForecastAsync(int days, CancellationToken cancellationToken = default);

    [Authorize]
    Task<string> GetSignedInUserAsync();
}
