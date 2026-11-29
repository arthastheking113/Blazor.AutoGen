using Microsoft.AspNetCore.Components.Authorization;
using SampleApp.Client.Services;

namespace SampleApp.Services;

// The only implementation you write. Runs in-process for server rendering and behind the
// generated /_remote endpoint for WebAssembly.
public class WeatherService(AuthenticationStateProvider authenticationState) : IWeatherService
{
    private static readonly string[] Summaries = ["Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"];

    public Task<WeatherForecast[]> GetForecastAsync(int days, CancellationToken cancellationToken = default)
    {
        var start = DateOnly.FromDateTime(DateTime.Now);
        return Task.FromResult(Enumerable.Range(1, days)
            .Select(i => new WeatherForecast(start.AddDays(i), Random.Shared.Next(-20, 55), Summaries[Random.Shared.Next(Summaries.Length)]))
            .ToArray());
    }

    public async Task<string> GetSignedInUserAsync()
    {
        var user = (await authenticationState.GetAuthenticationStateAsync()).User;
        return user.Identity?.IsAuthenticated == true ? user.Identity.Name! : "(not signed in)";
    }
}
