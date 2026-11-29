using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthenticationStateDeserialization();

// Generated: an HttpClient proxy for every [Remote] interface.
builder.Services.AddRemoteClients();

await builder.Build().RunAsync();
