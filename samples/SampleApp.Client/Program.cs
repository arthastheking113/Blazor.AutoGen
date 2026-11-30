using Blazor.AutoGen;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SampleApp.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthenticationStateDeserialization();

// Generated: an HttpClient proxy for every [Remote] interface.
builder.Services.AddRemoteClients();

// A filter sees every call the proxies make; this one logs the HTTP method for the Products page.
builder.Services.AddScoped<CallLog>();
builder.Services.AddScoped<IRemoteCallFilter, CallLogFilter>();

await builder.Build().RunAsync();
