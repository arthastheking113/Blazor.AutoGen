# Blazor.AutoGen

[![NuGet](https://img.shields.io/nuget/vpre/Blazor.AutoGen?label=NuGet)](https://www.nuget.org/packages/Blazor.AutoGen)

**Write Blazor Interactive Auto service logic once.** You write an interface and a server
implementation. A source generator writes the WebAssembly `HttpClient` proxy, the API endpoints
and the DI registrations.

**Docs:**
* [How it works and why](docs/design.md): architecture, generated code, design decisions,
  findings.
* [Testing and benchmarks](docs/testing-and-benchmarks.md): what the 308 tests cover, and the
  performance numbers.
* [Publishing to NuGet](docs/publishing.md): for maintainers.
* [Changelog](CHANGELOG.md).

**Contents:**
* **Getting started:** [The problem](#the-problem) · [Quick start](#quick-start) ·
  [Adding it to an existing app](#adding-it-to-an-existing-app) ·
  [Opt in per method](#opt-in-per-method) · [Routes](#routes)
* **Auth and HTTP:** [Authorization and the current user](#authorization-and-the-current-user) ·
  [Your own HttpClient](#your-own-httpclient) ·
  [.NET MAUI Blazor Hybrid](#net-maui-blazor-hybrid-and-wpf--winforms) ·
  [Intercepting calls](#intercepting-calls-iremotecallfilter) ·
  [Cookies and token refresh](#cookies-and-token-refresh) · [Thread safety](#thread-safety)
* **JSON and DI:** [JSON on the wire](#json-systemtextjson-on-the-wire-newtonsoft-next-to-it) ·
  [Registering services yourself](#registering-services-yourself)
* **Reference:** [How it works](#how-it-works) · [Rules the generator checks](#rules-the-generator-checks) ·
  [Limitations](#limitations-v01) · [Performance](#performance) · [Sample](#sample) ·
  [Requirements](#requirements) · [Contributing](#contributing) · [License](#license)

## The problem

With `@rendermode InteractiveAuto`, a component runs on the server first, then in the browser
on WebAssembly. In the browser it can't reach your database, so today every service needs:

1. an interface,
2. a server implementation,
3. a client implementation that calls the API with `HttpClient`,
4. an API endpoint that forwards to the server implementation,
5. a DI registration in the server `Program.cs`, and another in the client `Program.cs`.

Items 3 to 5 are boilerplate that must be kept in sync by hand. The Blazor team tracks this as
[dotnet/aspnetcore#60312](https://github.com/dotnet/aspnetcore/issues/60312), and
[Blazor going into 2027](https://leeconlin.co.uk/post/blazor-going-into-2027/) describes how
much it costs in practice. Blazor.AutoGen generates items 3 to 5.

## Quick start

**1. Add the package to both projects** (the server project and the `.Client` project).
The generator also runs in projects that only get the package through a project reference, so
the server would pick it up from `.Client`; a reference in each project keeps the version
explicit.

```powershell
dotnet add package Blazor.AutoGen --prerelease
```

or in the `.csproj`:

```xml
<PackageReference Include="Blazor.AutoGen" Version="0.1.0-preview.5" />
```

The package was called `InteractiveAutoCodeGen` up to 0.1.0-preview.1. If you used that one,
replace the package reference and change `using InteractiveAutoCodeGen;` to
`using Blazor.AutoGen;`. See the [changelog](CHANGELOG.md) for the other renamed names.

**2. Mark an interface in the `.Client` project with `[Remote]`.**

```csharp
using Blazor.AutoGen;
using Microsoft.AspNetCore.Authorization;

[Remote]
public interface IWeatherService
{
    Task<WeatherForecast[]> GetForecastAsync(int days, CancellationToken cancellationToken = default);

    [Authorize]
    Task<string> GetSignedInUserAsync();
}
```

**3. Implement it once, in the server project.**

```csharp
public class WeatherService(AppDbContext db, AuthenticationStateProvider auth) : IWeatherService
{
    // real logic: database, files, secrets...
}
```

**4. Add three lines.**

```csharp
// .Client/Program.cs
builder.Services.AddRemoteClients();

// Server Program.cs
builder.Services.AddRemoteServices();   // registers WeatherService as IWeatherService
app.MapRemoteServices();                // maps POST /_remote/... endpoints
```

**5. Inject the interface anywhere.**

```razor
@rendermode InteractiveAuto
@inject IWeatherService WeatherService
```

On the server (prerendering, Interactive Server) the call goes straight to `WeatherService`, with
no HTTP. In WebAssembly it goes through the generated proxy. The component doesn't know the
difference.

## Adding it to an existing app

Add `[Remote]` to the interface, then delete the hand-written client service, endpoint and
registrations. These points came out of trying it on a large production app:

* **Remove the old client registration.** `AddRemoteClients()` uses `TryAddScoped`, so an interface
  that is already registered keeps its hand-written client and the proxy is never used.
* **Interfaces in a shared library that references DI** (a Razor class library, say) make the
  generator emit unused proxies into that library, which then ship to the browser. Turn generation
  off there and keep only the diagnostics. Neither `ExcludeAssets="analyzers"` nor
  `PrivateAssets="analyzers"` keeps a package's generator out of a project, so use this:

  ```xml
  <PropertyGroup>
    <BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>
  </PropertyGroup>
  ```

* **Other apps that reference that library** get the generator too, through the project
  reference, for example a MAUI or WPF app that keeps its own hand-written clients. They get
  proxies that nothing registers unless the app calls `AddRemoteClients`. Set the same property in
  those projects to leave them out. It works there from 0.1.0-preview.5; earlier versions only
  read it in projects that reference the package directly.

* **Middleware matched on `/api/*`** doesn't see the endpoints, which live under `/_remote/`.
  That includes IP rate limiting rules such as AspNetCoreRateLimit's `*:/api/*`. Either add the
  same rules for `/_remote/*`, or move the endpoints under your API prefix with
  `[assembly: RemoteConvention("api/remote/[service]/[method]")]` (see [Routes](#routes)).
* **Clients that returned `null` on failure.** A proxy throws `HttpRequestException` with the
  status code, for example on a 401 when a session expires. If your components expect `null`,
  return `default` from an [`IRemoteCallFilter`](#intercepting-calls-iremotecallfilter) that
  catches `HttpRequestException`.
* **Check what each old client method caught, one by one.** A filter applies to every call, but
  hand-written clients often differ per method: reads let a timeout through while a save swallows
  everything. A caller with no `try`/`catch` then crashes on the first network error. Give such a
  method its own clause, keyed on `context.InterfaceName` and `context.MethodName`:

  ```csharp
  catch (Exception) when (context.InterfaceName == typeof(ICartService).FullName
                          && context.MethodName == nameof(ICartService.SaveAsync))
  {
      return null;   // the old client returned null on any failure
  }
  ```

* **Pin the routes of overloads once a client has shipped.** An overload's default route ends in
  its parameter names, so renaming a parameter moves the endpoint, and installed apps (MAUI, a
  cached WebAssembly bundle) get 404. Give each overload a fixed route with `[Remote("...")]` (see
  [Routes](#routes)).
* **`[Authorize]` goes on the interface methods,** or on the implementation class. C# doesn't
  allow it on an interface.

## Opt in per method

Put `[Remote]` on individual methods instead of the interface. Unmarked methods get no
endpoint and throw `NotSupportedException` if they're called from WebAssembly, so server-only
operations are never exposed.

```csharp
public interface IOrderService
{
    [Remote] Task<OrderDto[]> GetMyOrdersAsync();
    Task PurgeOldOrdersAsync();   // server only
}
```

## Routes

By default each method is `POST _remote/{Namespace.IInterface}/{Method}`. You can name routes
per interface, per method, or for a whole project:

```csharp
[Remote("api/orders")]                        // the whole interface under api/orders
public interface IOrderService
{
    Task<Order[]> ListAsync();                // POST api/orders/ListAsync
    [Remote("recent")]                        // POST api/orders/recent   (relative)
    Task<Order[]> RecentAsync();
    [Remote("/api/v2/orders/export")]         // POST api/v2/orders/export (leading '/': absolute)
    Task<byte[]> ExportAsync();
}
```

**Match your controllers' naming.** Put one line in the project that declares the interfaces
(usually `.Client`):

```csharp
[assembly: RemoteConvention("api/[service]/[method]", Casing = RemoteRouteCasing.KebabCase)]
// IWeatherService.GetForecastAsync  ->  POST api/weather/get-forecast
```

* `[service]` is the interface name without the leading `I` and a trailing `Service`. `[method]`
  is the method name without `Async`, as MVC does for actions. `[controller]` and `[action]`
  work as aliases.
* `Casing` is `AsIs`, `LowerCase` or `KebabCase`, and `StripAsyncSuffix = false` keeps `Async`.
* Interface and method routes still override the convention.

The server generator reads your MVC controllers. When they follow a pattern and the remote
endpoints don't, it reports **BAG014** (info) with the exact line to add. For example, for
controllers routed `api/[controller]` it suggests
`[assembly: RemoteConvention("api/[service]/[method]")]`.

It can't apply the pattern silently. The client and the server must compute the same URL, and
the client project never sees the server's controllers. So the convention lives in the project
both of them compile against.

**Overloads** get a route each, by appending their parameter names: `FindAsync(string name)` maps
to `.../FindAsync-name`, and `FindAsync(int id, int page)` to `.../FindAsync-id-page` (or
`find-name` and `find-id-page` under a kebab-case convention). Give an overload its own name with
`[Remote("...")]` if you prefer. Do that for any overload an installed app calls: with the default
route, renaming a parameter changes the URL.

**Duplicates are build errors.** These all fail the build, pointing at the method to fix:

* **BAG011:** two remote endpoints with the same route, compared case-insensitively and ignoring
  a trailing `/`, as ASP.NET Core does. This includes interfaces from other projects and overloads
  whose parameter names match.
* **BAG012:** a remote endpoint with the same route as a POST-capable action on one of your
  controllers. The check understands `[Route]` (including an inherited one), `[HttpPost]`,
  `[AcceptVerbs]`, `[controller]`/`[action]` tokens, absolute `~/` and `/` templates and
  `[NonAction]`/`[NonController]`.
* **BAG013:** a route that isn't a literal path.

> **Name clash:** MVC has its own `[Remote]` attribute, for remote validation. In a file that
> imports both `Microsoft.AspNetCore.Mvc` and `Blazor.AutoGen`, `[Remote]` is ambiguous
> (CS0104). Interfaces usually live in `.Client`, which doesn't use MVC. If yours don't, add
> `using RemoteAttribute = Blazor.AutoGen.RemoteAttribute;` to that file.

## Authorization and the current user

The generated endpoints are ordinary ASP.NET Core endpoints, so they use whatever
authentication and authorization your app already has. You don't need to configure anything
extra for the generator.

**Where you can put authorization:**

| Where | Example | Applies to |
| --- | --- | --- |
| Interface method | `[Authorize(Roles = "admin")] Task<X> M();` | that method |
| Implementation class | `[Authorize] public class OrderService : IOrderService` | every method, like a controller |
| Implementation method | `[Authorize(Policy = "Adult")] public Task<X> M()` | that method |
| Route group | `app.MapRemoteServices().RequireAuthorization("Staff");` | every remote endpoint |
| Fallback policy | `options.FallbackPolicy = ...RequireAuthenticatedUser()...` | every endpoint without its own rule |

`[AllowAnonymous]` works in any of these places and wins over the others, just as it does for
controllers. C# doesn't allow `[Authorize]` on an interface itself, so put it on the
implementation class instead. Attributes on the implementation are read from the class that
`AddRemoteServices()` finds. If you register a different implementation yourself, put the
attributes on the interface methods or the route group instead.

**What's tested** (`tests/Blazor.AutoGen.Tests/AuthTests.cs`):

* **No auth at all:** apps without `AddAuthentication` or `AddAuthorization` work. An `[Authorize]`
  method then fails with a 500 instead of running unprotected; that check is ASP.NET Core's own.
* **Cookie auth** (including ASP.NET Core Identity): signed out gives 401 and wrong role gives 403,
  never a 302 to the login or access-denied page.
* **JWT bearer:** valid, invalid and missing tokens, plus role claims.
* **Multiple schemes:** cookie by default with `[Authorize(AuthenticationSchemes = "Bearer")]`
  where asked, or a default policy that accepts either scheme.
* **Roles, policies, fallback policy, group conventions**, and `[AllowAnonymous]` overrides.

**The current user inside a service:** inject `AuthenticationStateProvider`. The generated
endpoint hands it the request's user, so the same code works in-process and over HTTP. This is
tested with the template's `IdentityRevalidatingAuthenticationStateProvider`.

When signed out, the proxy throws `HttpRequestException` with `StatusCode` set to 401 or 403.

> **Important:** authorization protects the **HTTP endpoint**. In-process calls (prerendering,
> Interactive Server) don't go through it. Keep `[Authorize]` on your pages, or check the user
> inside the service when it matters.

## Your own HttpClient

In a WebAssembly project the proxies default to an `HttpClient` pointed at the app's base address.
Elsewhere (Blazor Hybrid, console, tests) the factory is required. To use your own,
pass a factory. It's called once per DI scope, so the whole WebAssembly app shares one client:

```csharp
// A named IHttpClientFactory client with its own handlers, timeout or base address
builder.Services.AddHttpClient("remote", c => c.BaseAddress = new Uri(builder.HostEnvironment.BaseAddress))
    .AddHttpMessageHandler<TokenHandler>();
builder.Services.AddRemoteClients(httpClient: sp => sp.GetRequiredService<IHttpClientFactory>().CreateClient("remote"));

// Or reuse an HttpClient you already registered
builder.Services.AddRemoteClients(httpClient: sp => sp.GetRequiredService<HttpClient>());
```

Default headers, `Timeout`, `DelegatingHandler`s (Polly, logging, auth) and a base address with a
path (`https://host/api/v2/`) all apply. Tests in `HttpClientTests.cs` cover each of these.

## .NET MAUI Blazor Hybrid (and WPF / WinForms)

A hybrid app runs your Razor components in a native WebView, so its UI is shared with the web app
while the service logic still lives on the server. Use the `dotnet new maui-blazor-web` layout:

| Project | Package | What you write |
| --- | --- | --- |
| `App.Shared` (Razor class library) | yes | the `[Remote]` interfaces and the pages that inject them |
| `App.Web` (server) | yes | the implementations, `AddRemoteServices()`, `MapRemoteServices()` |
| `App.Web.Client` (WebAssembly) | yes | `AddRemoteClients()` |
| `App` (MAUI) | yes | `AddRemoteClients(httpClient: ...)` with the server's address |

```csharp
// MauiProgram.cs
builder.Services.AddMauiBlazorWebView();
builder.Services.AddRemoteClients(_ => new HttpClient { BaseAddress = new Uri("https://api.example.com/") });
```

Inside a WebView, `NavigationManager.BaseUri` is the WebView's own address (`https://0.0.0.0/`),
not your server. So in a hybrid project the `httpClient` argument is required, and leaving it out
is a compile error (CS7036) rather than calls that go nowhere.

* **Signing in:** the app has no browser cookie for your site. Send a bearer token from a
  `DelegatingHandler` (or an `IRemoteCallFilter`), and accept it on the server with
  `AddAuthentication().AddJwtBearer()` next to the cookie scheme. Make sure the policy
  authenticates that scheme too (for example
  `[Authorize(AuthenticationSchemes = "Identity.Application,Bearer")]` or a policy that lists both);
  then `[Authorize]` and `AuthenticationStateProvider` work as for the web app. `JwtBearerTests`
  covers the server side.
* **Local development:** the Android emulator reaches your machine at `10.0.2.2`, not
  `localhost`, and Android and iOS block plain `http://` unless you allow it. Use the HTTPS
  address with a trusted dev certificate, or allow cleartext for debug builds only.
* **Offline or on-device logic:** register your own implementation before
  `AddRemoteClients()`. Existing registrations win, so the app calls it in-process.
* **Trimming:** the wire format uses reflection-based System.Text.Json, so NativeAOT isn't
  supported, and trimmed Release builds haven't been tested yet. If a trimmed build loses DTO
  members, keep your DTO assembly with `<TrimmerRootAssembly Include="App.Shared" />`.

This was checked with a real `maui-blazor-web` app on .NET 11: the MAUI Windows app's page called
the web server's generated endpoint (200), and the app builds for Android and Windows. iOS and Mac
Catalyst use the same generated code but weren't built here (they need a Mac).

## Intercepting calls (`IRemoteCallFilter`)

Filters run around every proxy call, like middleware, in the order you register them, with any
DI lifetime. A filter can:

* change the arguments before they're serialized,
* set headers or request options,
* skip the server and return a value of its own,
* change the result, catch exceptions, retry, or replace the cancellation token.

```csharp
public sealed class StampFilter(TimeProvider clock) : IRemoteCallFilter
{
    public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
    {
        // context.InterfaceName, MethodName, ParameterNames, Arguments, ResultType, Request, Services, Items
        if (context.MethodName == "SaveAsync" && context["order"] is OrderDto order)
            context["order"] = order with { ClientTime = clock.GetUtcNow() };   // change what is sent

        context.Request.Headers.Add("X-Client-Version", "1.4.0");             // headers and options
        context.Request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include); // cross-origin cookies in WebAssembly

        try { return await next(context); }                                  // call the server
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            return await next(context);                                       // retrying is safe: each send builds a fresh request
        }
    }
}

builder.Services.AddScoped<IRemoteCallFilter, StampFilter>();
builder.Services.AddRemoteClients();
```

Use a `DelegatingHandler` for plain HTTP concerns. Use a filter when you need to know which
method is being called or want to work with the typed arguments and result.

## Cookies and token refresh

* **Cookies:** in the browser, same-origin calls send the auth cookie automatically. For a
  cross-origin API, set `SetBrowserRequestCredentials(Include)` in a filter, as above. Outside
  the browser, give your `HttpClient` a `CookieContainer`.
* **Token refresh:** use the usual `DelegatingHandler`: attach the token, and on a 401 refresh it
  once and resend. The generated request body can be sent again. Doing the same in a filter
  also works.

Both patterns are tested in `CookieAndTokenTests`, including 50 concurrent calls with an expired
token that trigger exactly one refresh.

## Thread safety

One proxy is shared by everything in a scope, and in WebAssembly the whole app is one scope.
Everything per call is created per call: the context, the argument array, the pipeline and the
request message. JSON options are created once and are thread-safe once in use. Filters
registered as singleton or scoped are shared by concurrent calls, so keep per-call state in
`context.Items` rather than in fields.

`ConcurrencyTests` runs 500 parallel calls through one proxy, a shared filter that rewrites
arguments, 200 scopes starting at once, and concurrent requests from 20 different users. It
checks that no call sees another call's data.

## JSON: System.Text.Json on the wire, Newtonsoft next to it

The wire format belongs to the generated code, not to your app: System.Text.Json with web
defaults on both sides. App-wide settings, such as `ConfigureHttpJsonOptions` or MVC controllers
using `AddNewtonsoftJson()`, don't affect the generated endpoints, so the two sides can't
silently disagree. To customize the wire format, pass the **same** method to both sides:

```csharp
// In the .Client project (the server references it)
public static class WireJson
{
    public static void Configure(JsonSerializerOptions o) => o.Converters.Add(new JsonStringEnumConverter());
}

builder.Services.AddRemoteClients(configureJson: WireJson.Configure);   // .Client Program.cs
builder.Services.AddRemoteServices(WireJson.Configure);                 // server Program.cs
```

If only one side is configured, the call fails with a 400 rather than returning wrong data.

**Using Newtonsoft and System.Text.Json together is fine** (tested in `JsonTests`): an MVC API
using Newtonsoft and the generated endpoints can live in the same app, and share DTOs. The one
trap is a DTO that only Newtonsoft can read, such as one that relies on Newtonsoft's
`[JsonProperty]` on a private setter, renamed properties, or Newtonsoft's `[JsonConstructor]`.
In-process calls never serialize, so it works during server rendering and breaks once
WebAssembly takes over. The generator warns about it (**BAG010**); the fix is to put the
System.Text.Json attribute next to the Newtonsoft one:

```csharp
public class OrderDto
{
    [Newtonsoft.Json.JsonProperty("full_name"), System.Text.Json.Serialization.JsonPropertyName("full_name")]
    public string FullName { get; set; } = "";
}
```

`JObject` and `JArray` parameters or results are flagged too (BAG008).

## Registering services yourself

`AddRemoteServices()` uses `TryAddScoped`, so an interface you've already registered keeps your
registration. You can also skip `AddRemoteServices()` and register services yourself; the
endpoints resolve the interface from DI.

## How it works

The generator runs in both projects and decides what to emit from what the project references:

| Project references | Generated (all `internal`) |
| --- | --- |
| ASP.NET Core (Blazor Web App server, Web API) | `MapRemoteServices()`, `AddRemoteServices()`, one `POST /_remote/{Namespace.IInterface}/{Method}` handler per remote method |
| Blazor WebAssembly / `.Client` project | a proxy class per interface and `AddRemoteClients()`, defaulting to the app's base address |
| Blazor Hybrid (MAUI, WPF, WinForms) and other .NET clients with DI | the same proxies; `AddRemoteClients(httpClient)` requires the `HttpClient` factory, since there's no server address to default to |
| Plain class library (shared contracts) | nothing; the projects that reference it generate the code |
| Any project with `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>` | nothing, but the BAG diagnostics still run |

Interfaces can live in the `.Client` project or in a shared class library that both projects
reference. Parameters are sent as one JSON object in the request body, and the result comes back
as JSON. `CancellationToken` parameters are passed through and not sent.

## Rules the generator checks

| Id | Severity | Rule |
| --- | --- | --- |
| BAG001 | Error | A remote method returns `Task`, `Task<T>`, `ValueTask` or `ValueTask<T>` |
| BAG002 | Error | A remote method has no type parameters |
| BAG004 | Error | No `ref`, `out` or `in` parameters |
| BAG005 | Error | A remote interface is not generic |
| BAG006 | Error | A remote interface declares only methods |
| BAG007 | Error | A remote interface doesn't inherit other interfaces |
| BAG008 | Warning | Parameter and return types can be sent as JSON (not `object`, `dynamic`, tuples, stacks, `Stream`, `IQueryable`, `JObject`/`JArray`). Stacks reverse order on every hop, including stacks inside a DTO |
| BAG009 | Warning | One implementation per interface in the project, otherwise register it yourself |
| BAG010 | Warning | DTOs don't rely on Newtonsoft.Json attributes that have no System.Text.Json counterpart |
| BAG011 | Error | No two remote endpoints share a route (compared case-insensitively, as ASP.NET Core does), across projects too |
| BAG012 | Error | No remote endpoint has the same route as a POST-capable controller action in the server project |
| BAG013 | Error | Routes are literal paths: no `{parameters}`, leftover `[tokens]`, `?`, `#`, spaces or empty segments |
| BAG014 | Info | Your controllers follow a route pattern and remote endpoints don't: suggests the exact `RemoteConvention` line |
| BAG015 | Warning | A DTO uses `[JsonExtensionData] JsonObject`, which System.Text.Json 10 writes as invalid JSON (fixed in .NET 11); use `Dictionary<string, JsonElement>` |

BAG003 ("no overloads") was retired: overloads now get their own routes.

Diagnostics point at your source, so `#pragma warning disable BAG010` and `.editorconfig`
severity settings both work.

## Limitations (v0.1)

* Data crosses the wire as JSON. Return DTOs, not EF entities with cycles. Apps that turn off
  reflection-based `System.Text.Json` aren't supported yet.
* Interactive Auto fetches again after prerendering. Use .NET 10 `[PersistentState]` in the
  component, as in the sample.
* On the server, a circuit keeps scoped services alive for its whole lifetime. Prefer
  `IDbContextFactory<T>` over injecting a `DbContext` directly.
* Routes are literal paths and every endpoint is a POST; route parameters and other HTTP verbs
  aren't supported yet.
* Controller conflicts (BAG012) are checked for attribute-routed controllers in the server
  project. Conventionally routed controllers, minimal APIs you map yourself, and endpoints from
  other assemblies aren't checked; ASP.NET Core reports those collisions at request time.
* Not supported yet: streaming (`IAsyncEnumerable`), file upload and download, and deriving the
  interface from a class.

## Performance

Measured with [`benchmarks/`](benchmarks/Blazor.AutoGen.Benchmarks) (BenchmarkDotNet,
.NET 10, Release, one developer machine). Use the numbers to compare against each other, not as
absolutes.

**Generator** (each interface has 10 methods, one type per file):

| Remote interfaces | Full build pass | Each IDE keystroke | Empty generator, same keystroke |
| ---: | ---: | ---: | ---: |
| 1 | 0.3 ms | 0.09 ms | 0.01 ms |
| 10 | 1.6 ms | 0.21 ms | 0.02 ms |
| 100 | 16 ms | 1.7 ms | 0.14 ms |

The generated code is fully cached between edits; only the model is rebuilt, and tests check
that. In the sample app's real build, the generator takes 12 ms (client) and 47 ms (server),
less than the Razor generator in the same projects.

In a large production app (a Blazor Web App server project of about 3,000 files with MVC
controllers), the generator spends about 1.5 s of CPU in a full server compile of about 300 s.
Most of that is Roslyn binding class declarations for the first time, which looking for
implementations and controllers needs. Client projects and shared libraries skip that scan.

**Per call** (real Kestrel on loopback with a socket `HttpClient`, each benchmark in its own process):

| | Mean | Allocated |
| --- | ---: | ---: |
| Hand-written minimal API endpoint + `HttpClient`, int | 103.0 µs | 6.2 KB |
| Generated endpoint + proxy, int | 104.8 µs | 6.4 KB |
| Hand-written, record | 105.3 µs | 6.5 KB |
| Generated, record | 106.7 µs | 6.8 KB |
| Generated, int, with 2 filters | 105.9 µs | 7.9 KB |
| In-process call (server rendering) | 0.0005 µs | 0 |

Generated calls are within 1–3% of hand-written code in time and 2–4% in allocations. Without
filters they take a fast path that does the same work as hand-written code. The benchmarks also
run over the in-memory `TestServer`. Don't use those numbers to compare: some cases there take twice as long
because of thread scheduling inside `TestServer`, even though CPU profiles show the same work
(see the comments in `RuntimeBenchmarks.cs`).

```powershell
dotnet run -c Release --project benchmarks/Blazor.AutoGen.Benchmarks -- --filter *
```

Add `--inprocess` for a quicker but noisier run.

## Sample

[`samples/SampleApp`](samples/SampleApp) is the stock `dotnet new blazor -int Auto -au Individual`
template, with the Weather page moved to the `.Client` project and backed by `IWeatherService`.

```powershell
dotnet run --project samples/SampleApp --launch-profile http
```

Open `/weather`. The page shows whether it's rendered by Server or WebAssembly (the first visit
uses Server while WebAssembly downloads). Use **Reload** and **Who am I?**, and watch
`/_remote` in the browser's network tab.

## Requirements

* Tested on .NET 10. The generated code only uses APIs from .NET 8 onwards, but .NET 8 and 9
  are not covered by CI yet.
* The generator targets Roslyn 4.8 (Visual Studio 17.8) and later.

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE)
