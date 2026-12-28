# Blazor.AutoGen

[![CI](https://github.com/arthastheking113/Blazor.AutoGen/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/arthastheking113/Blazor.AutoGen/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/Blazor.AutoGen?label=nuget)](https://www.nuget.org/packages/Blazor.AutoGen)
[![Downloads](https://img.shields.io/nuget/dt/Blazor.AutoGen?label=downloads)](https://www.nuget.org/packages/Blazor.AutoGen)
[![GitHub stars](https://img.shields.io/github/stars/arthastheking113/Blazor.AutoGen?style=flat)](https://github.com/arthastheking113/Blazor.AutoGen/stargazers)
[![License: MIT](https://img.shields.io/github/license/arthastheking113/Blazor.AutoGen)](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/LICENSE)

**Write Blazor Interactive Auto service logic once.** You write an interface and a server
implementation. A source generator writes the WebAssembly `HttpClient` proxy, the API endpoints
and the DI registrations.

**Docs:**
* [How it works and why](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/docs/design.md): architecture, generated code, design decisions,
  findings.
* [Testing and benchmarks](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/docs/testing-and-benchmarks.md): what the 3,148 tests cover, and the
  performance numbers.
* [Publishing to NuGet](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/docs/publishing.md): for maintainers.
* [Changelog](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/CHANGELOG.md).

**Contents:**
* **Overview:** [Features](#features)
* **Getting started:** [The problem](#the-problem) · [Quick start](#quick-start) ·
  [Adding it to an existing app](#adding-it-to-an-existing-app) ·
  [Opt in per method](#opt-in-per-method) · [Inherited interfaces](#inherited-interfaces) · [Routes](#routes) · [HTTP methods](#http-methods)
* **Auth and HTTP:** [Authorization and the current user](#authorization-and-the-current-user) ·
  [Your own HttpClient](#your-own-httpclient) ·
  [.NET MAUI Blazor Hybrid](#net-maui-blazor-hybrid-and-wpf--winforms) ·
  [Calling from other clients](#calling-the-endpoints-from-other-clients) ·
  [Intercepting calls](#intercepting-calls-iremotecallfilter) ·
  [Returning errors](#returning-errors-to-the-client) ·
  [Validating requests](#validating-requests) · [OpenAPI](#openapi-descriptions-opt-in) ·
  [Cookies and token refresh](#cookies-and-token-refresh) · [Thread safety](#thread-safety)
* **JSON and DI:** [JSON on the wire](#json-systemtextjson-on-the-wire-newtonsoft-next-to-it) ·
  [Smaller responses](#smaller-responses-compression-opt-in) ·
  [Registering services yourself](#registering-services-yourself)
* **In the browser:** [Client-only methods](#client-only-methods-clientonly-opt-in), C# that runs as JavaScript, without the server
* **Reference:** [How it works](#how-it-works) ·
  [Where the generated code lives](#where-the-generated-code-lives-and-why-it-isnt-in-git) ·
  [Rules the generator checks](#rules-the-generator-checks) ·
  [Limitations](#limitations) · [Performance](#performance) · [Sample](#sample) ·
  [Requirements](#requirements) · [Contributing](#contributing) · [License](#license)

## Features

Everything below is generated at build time from your `[Remote]` interfaces. Features marked
**opt-in** are off until you turn them on.

**Write the service once**

* **One contract, both sides.** You write an interface and a server class. The generator writes
  the WebAssembly `HttpClient` proxy, the API endpoints and the DI registrations for both
  projects. [Quick start](#quick-start)
* **Nothing generated to commit.** The generated code is produced by the compiler on every build
  and never lands in your repository; your IDE shows it read-only.
  [Where the generated code lives](#where-the-generated-code-lives-and-why-it-isnt-in-git)
* **Same code in every render mode.** On the server, components get your real service
  in-process; in WebAssembly they get the proxy. The component doesn't change.
  [How it works](#how-it-works)
* **Server-only methods stay server-only.** Put `[Remote]` on single methods instead of the
  interface; the others get no endpoint and throw if called from WebAssembly. Default interface
  methods (with a body) are never remote: they get no endpoint, and in WebAssembly the interface's
  body runs.
  [Opt in per method](#opt-in-per-method)
* **Hand-write one method**. `[Remote(Exclude = true)]` leaves a method out; write its client
  in a `[RemoteClient]` class next to the generated ones, and the build fails until you do.
  [Leaving one method out](#leaving-one-method-out-and-writing-its-client-yourself)
* **Contracts anywhere.** Interfaces can live in the `.Client` project or a shared library, and
  the projects that reference them generate the code. [How it works](#how-it-works)
* **Every Blazor host.** WebAssembly, .NET MAUI, WPF and WinForms Blazor Hybrid, and any .NET app
  with DI. [Blazor Hybrid](#net-maui-blazor-hybrid-and-wpf--winforms)

**HTTP the way you want it**

* **Routes your way.** Default `_remote/...` routes, a route per interface or method, or one
  `RemoteConvention` line that matches your controllers' naming. Overloads get their own routes.
  [Routes](#routes)
* **Every HTTP method**. `[Remote(Method = RemoteHttpMethod.Get)]` and Put, Patch, Delete.
  POST, PUT and PATCH send a JSON body; GET and DELETE send the parameters in the query string,
  formatted so they arrive exactly as sent (dates, enums, decimals, arrays and lists).
  [HTTP methods](#http-methods)
* **HTTP methods from method names** (on by default). `GetAsync` is a GET, `DeleteAsync` a
  DELETE, `UpdateAsync` a PUT and `PatchAsync` a PATCH with nothing to set up; a method stays POST
  when its parameters can't go in a query string or include a collection, and one line turns it off.
  [Methods from names](#choosing-the-http-method-from-the-method-name-the-default)
* **Route parameters**. `[Remote(RemoteHttpMethod.Get, "{id}")]` puts a parameter in the path,
  `api/orders/42`, with constraints such as `{id:int}`; on the interface's route too.
  [Route parameters](#route-parameters)
* **Streaming, uploads and downloads**. Return `IAsyncEnumerable<T>` and items reach the
  client as the server produces them; take a `Stream` or Blazor's `IBrowserFile` to upload a file;
  return `Task<Stream>` to download one, or `Task<RemoteFile>` to send its file name and content
  type too. [Streaming and files](#streaming-uploads-and-downloads)
* **Correct HTTP errors.** 400 for bad input, 415 for a body that isn't JSON, and 405 with an
  `Allow` header for the wrong HTTP method, even in apps that turn errors into HTML pages.
  400 and 415 come as problem details saying what was wrong, and the client puts the `detail` of any
  problem details response into its exception message. [Returning errors](#returning-errors-to-the-client)
* **NativeAOT and trimming**. The generated code needs no reflection-based JSON: add your
  source-generated `JsonSerializerContext` and the client runs with reflection off, as NativeAOT
  requires. [NativeAOT](#nativeaot-trimming-and-source-generated-json)
* **Validation** (on by default). The endpoints check
  `[Required]`, `[Range]` and the rest of DataAnnotations, on parameters and nested DTOs, and answers
  400 with the errors by JSON path. [Validating requests](#validating-requests)
* **OpenAPI** (opt-in). `AddRemoteServices(o => o.DescribeEndpoints = true)` lists the endpoints
  in your OpenAPI document as they travel. [OpenAPI](#openapi-descriptions-opt-in)
* **Smaller responses** (opt-in). `AddRemoteServices(o => o.CompressResponses = true)` sends large
  responses Brotli- or gzip-compressed, about 80% smaller for typical lists.
  [Smaller responses](#smaller-responses-compression-opt-in)

**Security and the request pipeline**

* **Your auth, unchanged.** `[Authorize]`, roles and policies on the interface or the
  implementation, with Identity cookies, JWT bearer or any scheme. Signed-out calls get 401, not
  a redirect, and your service sees the user through `AuthenticationStateProvider`. The same
  rules are checked for in-process calls (prerendering, Interactive Server).
  [Authorization](#authorization-and-the-current-user)
* **CSRF protection for GET and DELETE** (on by default). A link, form, `<img>` or `<script>`
  on another site gets 403 instead of calling the endpoint with the user's cookies, and so does a
  cross-site `fetch` without the `X-Blazor-AutoGen` header the generated client sends. `AddRemoteServices(o => o.RefuseCrossSiteRequests = false)` turns it off.
  [HTTP methods](#http-methods)
* **Call filters.** `IRemoteCallFilter` wraps every proxy call like middleware: change arguments,
  add headers, retry, short-circuit, log. [Intercepting calls](#intercepting-calls-iremotecallfilter),
  [Logging errors](#logging-errors)
* **Your own `HttpClient`.** Named `IHttpClientFactory` clients, `DelegatingHandler`s, Polly,
  timeouts and token refresh work as they are. [Your own HttpClient](#your-own-httpclient),
  [Cookies and token refresh](#cookies-and-token-refresh)
* **Cancellation.** A `CancellationToken` parameter cancels the HTTP call on the client and
  becomes `RequestAborted` on the server. [How it works](#how-it-works)

**Browser-only code**

* **Client-only methods** (opt-in, since 1.2.0). Mark a static class `[ClientOnly]` and its C# methods are
  translated to JavaScript at build time. `onclick="@(Ui.Js.ToggleMenu("menu"))"` then runs in the
  browser: no SignalR message, no circuit, no WebAssembly, on static pages too. Menus, copy
  buttons, printing, `localStorage` and `fetch` stop costing the server anything.
  [Client-only methods](#client-only-methods-clientonly-opt-in)

**JSON**

* **JSON you control.** System.Text.Json on the wire, separate from your app's JSON settings, and
  configured once for both sides. Newtonsoft-based MVC controllers can live next to it.
  [JSON on the wire](#json-systemtextjson-on-the-wire-newtonsoft-next-to-it)

**Safety and speed**

* **Mistakes fail the build.** 32 diagnostics point at the exact line: duplicate routes,
  clashes with controller actions, types that won't survive JSON, GET parameters that can't go in
  a query string, and more. [Rules the generator checks](#rules-the-generator-checks)
* **Per-project switch.** `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>` keeps a project to
  diagnostics only. [Adding it to an existing app](#adding-it-to-an-existing-app)
* **As fast and as small as hand-written code.** Calls are within a few percent of a hand-written
  client. In the WebAssembly download the generated code costs about 9 KB plus 80 bytes per method:
  a little more than the leanest hand-written client, and less than one-`async`-method-per-call
  clients once an app has about 105 methods. (The code of a `.Client` project's data types and static classes is
  recorded in its DLL for [client-only methods](#client-only-methods-clientonly-opt-in), about half a byte for each byte of it once compressed;
  `<BlazorAutoGenRecordClientData>false</BlazorAutoGenRecordClientData>` there leaves it out if you have none.)
  The generator stays cached while you type; only an edit to code that a `[ClientOnly]` class uses translates its script again.
  [Performance](#performance)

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
dotnet add package Blazor.AutoGen
```

or in the `.csproj`:

```xml
<PackageReference Include="Blazor.AutoGen" Version="1.3.1" />
```

The package was called `InteractiveAutoCodeGen` up to 0.1.0-preview.1. If you used that one,
replace the package reference and change `using InteractiveAutoCodeGen;` to
`using Blazor.AutoGen;`. See the [changelog](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/CHANGELOG.md) for the other renamed names.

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
app.MapRemoteServices();                // maps the /_remote/... endpoints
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
* **Interfaces in a shared library that references DI** (a Razor class library, say) get no
  proxies there unless the library itself calls `AddRemoteClients()` (since 1.0.0-rc.2): the apps
  that reference it generate their own. Before that, unused proxies were compiled into the library
  and shipped to the browser. To turn generation off in any project and keep only the diagnostics
  (neither `ExcludeAssets="analyzers"` nor `PrivateAssets="analyzers"` keeps a package's generator
  out of a project), use this:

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
* **Test projects that reference the server or the `.Client` project** (with `WebApplicationFactory`
  or bUnit, say) get the generator the same way. Since 1.0.0-rc.1 they need nothing: with
  `InternalsVisibleTo` they use the referenced project's generated `AddRemoteServices()`,
  `MapRemoteServices()` or `AddRemoteClients()` instead of generating a second, ambiguous copy (CS0121),
  and fakes of an interface aren't BAG009 in a project that never calls `AddRemoteServices()`.
  A test project that declares `[Remote]` interfaces of its own still generates for them, which makes
  those calls ambiguous; **BAG022** says so at each such interface. Move the interface into the
  referenced project, or set the property above to use only that project's code.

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

* **Renaming a parameter is a breaking change for installed clients.** Parameters travel by name.
  A client built before the rename (a cached WebAssembly bundle, a MAUI app) sends the old name and
  gets a 400 whose message names it, instead of the server silently getting `null` or `0` (since
  0.1.0-preview.12). Keep parameter names stable once a client has shipped.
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

### Leaving one method out, and writing its client yourself

The other way round: keep `[Remote]` on the interface and put `[Remote(Exclude = true)]` on the
method to leave out. It gets no endpoint and no generated client code. You write its client side
in an `internal partial class` marked `[RemoteClient]` in the project that generates the client
(the `.Client` project); the generator makes that class the interface's client and adds the
remote methods to it, so it holds both:

```csharp
[Remote("api/orders")]
public interface IOrderService
{
    Task<OrderDto[]> GetMyOrdersAsync();                        // generated
    [Remote(Exclude = true)] Task<byte[]> ExportAsync(int year); // yours
}

// .Client project
[RemoteClient(typeof(IOrderService))]
internal partial class OrderServiceClient
{
    public Task<byte[]> ExportAsync(int year) => HttpClient.GetByteArrayAsync($"api/orders/export/{year}");
}

// Server Program.cs: the excluded method's endpoint is yours too.
// Results.File sends the bytes themselves; returning byte[] would send them as a base64 JSON string.
app.MapGet("api/orders/export/{year:int}", async (int year, IOrderService orders) => Results.File(await orders.ExportAsync(year), "text/csv"));
```

* **A missing method fails the build (BAG025)**, not the call: if an excluded method has no
  implementation in the `[RemoteClient]` class (or there is no such class), the error names the
  method and the exact signature to add. Write it as a public method, or as an explicit interface
  implementation (`Task<byte[]> IOrderService.ExportAsync(int year)`), in the class or a base class
  it inherits from.
* Don't write the methods the generator writes: one with the same signature as a remote method is
  BAG026, and so is a non-public method with that signature. Mark that method
  `[Remote(Exclude = true)]` if you want to write it. A method with an interface method's name and
  parameters but another return type is BAG026 too. While BAG026 says the class itself can't be used (or gets an interface method's signature wrong), the generator uses its own
  proxy class, and gives yours only stand-ins for `HttpClient` and `Services`, so your own code keeps
  compiling and BAG026 is the one error to fix.
* The generator gives the class two private properties for your methods: `HttpClient` (the one the
  generated methods use, with the app's base address and handlers) and `Services` (the scope's
  service provider). It also adds the constructor, so the class can't have one of its own, nor
  members named `HttpClient` or `Services`.
* `IRemoteCallFilter`s don't run around the methods you write; they're plain C#.
* The class must be `internal`, `partial`, not nested, generic, static or abstract, and there can
  be one per interface (BAG026 says what's wrong). It may derive from a class with a parameterless
  constructor, and other classes may derive from it. It can also implement the methods of a
  per-method interface that have no `[Remote]`, which then stop throwing `NotSupportedException`.
* On the server, an excluded method is an ordinary method of your service: prerendering and
  Interactive Server call it in-process, with `[Authorize]` checked as for the others.

## Inherited interfaces

A remote interface may inherit other interfaces, closed generic ones too. Their methods become
remote methods of the derived interface, at its routes, and `[Authorize]` on them applies:

```csharp
public interface IRepository<T>
{
    Task<T?> GetAsync(int id);
    [Authorize] Task SaveAsync(T item);
}

[Remote]
public interface IProductRepository : IRepository<Product>   // _remote/App.IProductRepository/GetAsync, ...
{
    Task<Product[]> SearchAsync(string text);
}
```

Inject `IProductRepository`, not `IRepository<Product>`: only the `[Remote]` interface is registered
and has a proxy. A method the interface re-declares with `new` replaces the inherited one.

## Routes

By default each method is `_remote/{Namespace.IInterface}/{Method}`, with the HTTP method its name
picks (see [HTTP methods](#http-methods)). You can name routes
per interface, per method, or for a whole project, and choose the HTTP method (see
[HTTP methods](#http-methods)):

```csharp
[Remote("api/orders")]                        // the whole interface under api/orders
public interface IOrderService
{
    Task<Order[]> ListAsync();                // GET  api/orders/ListAsync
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
* `HttpMethodInference = RemoteHttpMethodInference.AlwaysPost` makes every method POST unless it says otherwise, instead of
  letting method names pick; see [HTTP methods](#choosing-the-http-method-from-the-method-name-the-default).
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

### Route parameters

A `{name}` in a route takes the method's parameter of that name; the other parameters travel as
before (query string for GET and DELETE, JSON body otherwise):

```csharp
[Remote("api/tenants/{tenant}/orders")]                           // in the interface's route too:
public interface IOrderService                                    // every method needs a tenant
{
    [Remote(RemoteHttpMethod.Get, "{id:int}")]
    Task<Order> GetAsync(string tenant, int id, bool details);    // GET api/tenants/acme/orders/42?details=true
    [Remote(RemoteHttpMethod.Put, "{id:int}")]
    Task SaveAsync(string tenant, int id, Order order);           // PUT .../orders/42, order in the body
}
```

* The parameter must be a single simple value: a string, number, bool, char, enum, `Guid`,
  `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` or `TimeSpan`. Values are formatted as in
  the query string (invariant culture, ISO 8601 dates) and escaped as one path segment.
* Route constraints work as in ASP.NET Core: `{id:int}`, `{key:guid}`, `{slug:minlength(3)}`. A
  value the constraint rejects gets 404 from routing; a value that doesn't parse gets 400 with
  problem details naming it.
* Optional (`{id?}`), default (`{id=1}`) and catch-all (`{*path}`) parameters aren't supported
  (BAG013). A `{name}` binds the parameter of that exact name, else the one
  that matches ignoring case; one that matches none, or several only ignoring case, or isn't a simple
  parameter is **BAG021**.
* A `null` or empty value, `.`, `..`, or a value containing `/` fails the call with
  `ArgumentException` on the client, before anything is sent: a path segment can't carry them
  (ASP.NET Core leaves `%2F` undecoded in route values). Send such values in the query string or the
  body. The exception comes in the returned task (for `IAsyncEnumerable<T>`, when enumeration
  starts), and with filters only after they ran, so a filter can still fix the value.
* A filter that changes a route parameter in `context.Arguments` changes the path, unless it also
  replaced `context.Request.RequestUri`.

**Duplicates are build errors.** These all fail the build, pointing at the method to fix:

* **BAG011:** two remote endpoints with the same route and HTTP method, routes compared
  case-insensitively and ignoring a trailing `/`, as ASP.NET Core does. Parameter names don't
  matter: `{id}` and `{key}` in the same place are the same route, and so are number constraints
  that accept the same values (`{id:int}` and `{key:long}`). A constrained and a plain parameter
  (`{id:int}` and `{name}`) aren't, since ASP.NET Core tries the constrained one first. This includes interfaces from other projects and overloads
  whose parameter names match.
* **BAG012:** a remote endpoint with the same route as an action on one of your controllers that
  accepts the same HTTP method. The check understands `[Route]` (including an inherited one),
  `[HttpGet]`, `[HttpPost]`, `[HttpPut]`, `[HttpPatch]`, `[HttpDelete]`, `[AcceptVerbs]`, actions
  with no verb attribute (they take any method), `[controller]`/`[action]` tokens, absolute `~/`
  and `/` templates and `[NonAction]`/`[NonController]`.
* **BAG013:** a route that isn't a valid path (an optional or catch-all parameter, a `?`...).
* **BAG021:** a `{parameter}` that isn't a simple parameter of the method.

> **Name clash:** MVC has its own `[Remote]` attribute, for remote validation. In a file that
> imports both `Microsoft.AspNetCore.Mvc` and `Blazor.AutoGen`, `[Remote]` is ambiguous
> (CS0104). Interfaces usually live in `.Client`, which doesn't use MVC. If yours don't, add
> `using RemoteAttribute = Blazor.AutoGen.RemoteAttribute;` to that file.

## HTTP methods

By default each method's name picks its HTTP method: `GetAsync` is a GET, `DeleteAsync` a DELETE,
`UpdateAsync` a PUT, anything without a matching word a POST
([details below](#choosing-the-http-method-from-the-method-name-the-default)). To choose yourself, set `Method` on `[Remote]`, on the
interface (the default for its methods) or on a method (which wins):

```csharp
[Remote("api/products", Method = RemoteHttpMethod.Get)]  // every method is a GET unless it says otherwise
public interface IProductService
{
    Task<Product[]> SearchAsync(string? text, int page, Category[] categories);
    // GET api/products/SearchAsync?text=pen&page=2&categories=Office&categories=Art

    [Remote(RemoteHttpMethod.Get, "item")]    Task<Product?> GetAsync(int id);              // GET    api/products/item?id=5
    [Remote(RemoteHttpMethod.Delete, "item")] Task DeleteAsync(int id);                     // DELETE api/products/item?id=5
    [Remote(RemoteHttpMethod.Put, "item")]    Task SaveAsync(int id, Product product);      // PUT    api/products/item, JSON body
    [Remote(RemoteHttpMethod.Patch, "item")]  Task RenameAsync(int id, string name);        // PATCH  api/products/item, JSON body
    [Remote(Method = RemoteHttpMethod.Post)]  Task<int> ImportAsync(Product[] products);    // POST, JSON body
}
```

**Where the parameters go:**

| Method | Parameters | Parameter types |
| --- | --- | --- |
| POST (default), PUT, PATCH | one JSON object in the body, as before | anything System.Text.Json can send |
| GET, DELETE | the query string, one `name=value` per parameter | simple values only, see below |

**GET and DELETE parameters** must be a `string`, `bool`, `char`, any integer type, `float`,
`double`, `decimal`, an enum, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` or
`TimeSpan`. Nullable versions are allowed, and so are arrays and lists of the non-nullable ones
(`T[]`, `List<T>`, `IEnumerable<T>`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>`, `IList<T>`,
`ICollection<T>`). Anything else is a build error (**BAG016**) that tells you to use POST, PUT or
PATCH.

How values travel, so that other clients (a browser, curl, another service) can call the endpoints
too:

* Values use the invariant culture and come back exactly: numbers as `1234.5`, dates and times in
  ISO 8601 (`2026-11-29`, `13:45:30.1234567`, `DateTime` keeps its `Kind`), `TimeSpan` as
  `-3.00:00:00`, enums by name (`Blue`, flags as `Read, Write`; a number is accepted too). A value
  the enum doesn't define gets 400, unless the enum is `[Flags]` (since 1.0.0-rc.3).
* Names are the parameter names, compared case-insensitively. Values are URL-encoded.
* A `null` value is left out and arrives as `null`. An empty string stays an empty string.
* A collection repeats its name once per item: `ids=1&ids=2`. For a nullable collection
  (`int[]? ids`), `null` arrives as `null` and an empty one as empty (sent as one empty value,
  `ids=`); an empty nullable collection of strings arrives as `null`, since `names=` is a
  one-item collection holding `""`. A non-nullable collection that is `null` or empty arrives
  empty. A `null` string inside a collection fails the call (the returned task) with
  `ArgumentException` on the client before anything is sent.
* A missing required value, a value that doesn't parse, or a single-value parameter given twice
  gets **400**. Calling an endpoint with another HTTP method gets **405** with an `Allow` header
  listing the methods the route takes, also in apps that turn errors into pages with
  `UseStatusCodePagesWithReExecute`, as the Blazor template does. Your own endpoints on the same path
  (a controller's GET, say) still win for their methods.

`IRemoteCallFilter`s work the same for every method: `context.Request.Method` tells them which one,
and changes to `context.Arguments` end up in the query string. A query the filter adds to
`context.Request.RequestUri` is kept, and the arguments are appended after it.

Keep query strings short. Servers and proxies limit URL length (Kestrel allows a request line of
8 KB by default), so send long lists or large text with POST.

Different methods can share a route, like `item` above. **BAG011** only fails the build for two
endpoints with the same route *and* method, and **BAG012** checks controllers per method.

### Choosing the HTTP method from the method name (the default)

> **Check your read-named methods:** with cookie authentication, a browser sends cookies along with
> a GET that another site starts (a link or a redirect). A method named like a read but that changes
> data, such as `GetOrCreateCartAsync`, becomes something another site can trigger. Give such
> methods `[Remote(Method = RemoteHttpMethod.Post)]`, or another name.
>
> GET and DELETE endpoints also refuse those requests themselves (since 0.1.0-preview.13): a request
> a browser marks as cross-site (`Sec-Fetch-Site: cross-site` or `same-site`) without the
> `X-Blazor-AutoGen` header gets **403**. The generated client sends it with every call, so it works
> from your other origins too (the custom header makes the browser ask your CORS policy first). A
> URL typed into the address bar and non-browser clients still get through. A plain cross-site
> `fetch()` without the header is refused as well (since 1.0.0-rc.3): the browser would hide the answer
> from the other site, but the GET would still run with the user's cookies. Other clients: see
> [Calling from other clients](#calling-the-endpoints-from-other-clients).
> Browsers without Fetch Metadata headers (older than 2023) aren't covered, so the advice above still
> stands. If other sites must reach these endpoints with plain links or embeds, and no GET or DELETE
> method changes data, turn the check off with
> `builder.Services.AddRemoteServices(o => o.RefuseCrossSiteRequests = false)`.

> **Keep secrets out of read-named methods:** a GET or DELETE sends its parameters in the URL, and
> URLs end up in logs: ASP.NET Core's own request log (`Request starting ... GET .../FindUserAsync?email=...`,
> at Information level), reverse proxies, load balancers and monitoring tools. A method such as
> `FindUserAsync(string email)` or `GetByResetTokenAsync(string token)` writes that value into all of
> them. Give methods that take passwords, tokens or personal data
> `[Remote(Method = RemoteHttpMethod.Post)]`, or a name that doesn't pick GET or DELETE, so the
> values travel in the request body.

With nothing to set up, the first word of each method's name picks its HTTP method:

| Name starts with | HTTP method |
| --- | --- |
| `Get`, `Find`, `List`, `Search`, `Count`, `Fetch`, `Load` | GET, if every parameter is a single simple value |
| `Delete`, `Remove` | DELETE, with the same condition |
| `Update`, `Replace` | PUT |
| `Patch` | PATCH |
| anything else (`Create`, `Add`, `Save`, `Send`...) | POST |

* A word only counts when the name continues with an uppercase letter, a digit or `_`, or ends
  there: `GetAsync` and `ListAll` match, `Getaway` and `Listen` don't.
* `GetOrdersAsync(OrderFilter filter)` stays POST, because the filter can't go in a query string.
  The build reports **BAG017** (info) on that parameter, so it's never a mystery why.
* `GetByIdsAsync(List<Guid> ids)` stays POST too (since 0.1.0-preview.12), also with BAG017. A
  collection fits in a query string, but a few hundred ids make the URL longer than servers accept
  (Kestrel's limit is 8 KB), and that would only fail with real data. Set
  `[Remote(Method = RemoteHttpMethod.Get)]` on the method if its lists are always short.
* A `Method` on the method or on its interface always wins over the name.
* **Turning it off:** one line in the project that declares the interfaces (usually `.Client`)
  makes every method POST unless it says otherwise, as before 0.1.0-preview.9:

  ```csharp
  [assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)]
  ```

* **Upgrading from 0.1.0-preview.8 or earlier:** endpoints of matching methods change from POST to
  GET, PUT, PATCH or DELETE. Deploy the server and the WebAssembly app together, as for any route
  change (a WebAssembly app still cached in a browser gets 405 until it reloads), or add the line
  above to keep POST.
* **PUT, PATCH or DELETE get 405 or 403 in production but work locally?** Something in front of the
  app refuses those methods. On IIS that's usually the WebDAV module; remove it in `web.config`:

  ```xml
  <system.webServer>
    <modules><remove name="WebDAVModule" /></modules>
    <handlers><remove name="WebDAV" /></handlers>
  </system.webServer>
  ```

  Some firewalls and corporate proxies also allow only GET and POST. If you can't change them, use
  the line above to keep every method POST.

## Streaming, uploads and downloads

```csharp
[Remote("api/reports")]
public interface IReportService
{
    IAsyncEnumerable<Row> RowsAsync(int year, CancellationToken cancellationToken = default); // streamed
    Task<Stream> ExportAsync(int year);                                                       // download
    Task<RemoteFile> ExportCsvAsync(int year);                                                // download with a name and type
    Task<int> ImportAsync(Stream csv, string name);                                           // upload
    Task<string> AttachAsync(IBrowserFile file, int orderId);                                 // InputFile's file
}
```

**`IAsyncEnumerable<T>`** results are sent as a JSON array, and each item reaches the client as the
server produces it, so a component can show rows while the query is still running. On the client
the request goes out when enumeration starts (`await foreach`); a `CancellationToken` parameter or
`WithCancellation` stops it on both sides. It works with every HTTP method and with filters (the
filters run when enumeration starts, and their result is the items). In Blazor WebAssembly the
generated client turns on response streaming for these calls itself. Items are never compressed:
compression would hold them back.

* The server flushes whenever the producer waits for its next item, and every 16 KB, so a producer
  that never waits doesn't buffer the whole response.
* Nothing is written before the first item, so a producer that throws before it gets an ordinary
  500. One that hasn't produced it after a second starts the response anyway (so proxies don't give
  up waiting); a failure after that ends the 200 early, as one after the first item does.
* A filter that returns `null` gives an empty sequence, as the server's answer to a `null` sequence
  does. Responses the filters got and dropped (a retry) are disposed when enumeration ends.

**`Task<Stream>` (or `ValueTask<Stream>`) results** are the response body itself,
`application/octet-stream`, with a `Content-Length` when the stream can seek. The server disposes
the stream after sending it; the client reads the body as it arrives and disposes it when you
dispose the stream, so dispose it. A `null` stream is a 204 and arrives as `null`. Through filters,
responses a retry dropped are disposed; if a filter wraps the stream (progress, decompression), you
get its wrapper, and after a retry, when it can't be told which response the wrapper reads, the
wrapper comes inside an `OwningStream` that disposes them all with it.

**`Task<RemoteFile>` (or `ValueTask<RemoteFile>`) results** are the same, with a file name and a
content type. On the server, return `new RemoteFile(stream, "report-2026.csv", "text/csv")`. The name
travels in `Content-Disposition` (as `filename` and the UTF-8 `filename*`, so any name works) and the
type in `Content-Type` (`application/octet-stream` when you give none). The client gets a `RemoteFile`
with `Content` (the body, read as it arrives), `FileName`, `ContentType` and `Length`; dispose it. A
`null` file is a 204 and arrives as `null`. Any content type works, `text/html` included. The server always sends `Content-Disposition` with a file,
so an HTML answer without it (a login or fallback page) is still refused, as for JSON results. `FileName` is only ever a name: path parts the response
carries (`../`, `C:\`) are dropped.

```csharp
await using var file = await Reports.ExportCsvAsync(2026);
await using var target = File.Create(file.FileName ?? "export.csv");
await file.Content.CopyToAsync(target);
```

**Uploads:** a `Stream` or `IBrowserFile` (from `Microsoft.AspNetCore.Components.Forms`)
parameter makes the call `multipart/form-data`: one part per file, named after the parameter, and
the other parameters as JSON in a part named `json`. Route parameters still go in the path.

* `IBrowserFile` arrives on the server as an `IBrowserFile` too, with its name, content type, size
  and last-modified time, so the service is the same in every render mode. `OpenReadStream`
  keeps InputFile's contract: pass a `maxAllowedSize` (default 512 KB) or it throws. The client
  reads the whole file (`file.Size`), so put your own limit on the size before calling.
* A `Stream` is read from its current position and left open: it's yours to dispose, as when the
  service runs in-process. If a handler sends the body again (a redirect, an auth challenge, a
  retry), or a filter calls `next` again, a seekable stream is sent again from that position; one that can't seek throws
  `InvalidOperationException` instead of sending an empty body.
* An `IBrowserFile` with an empty name is sent under the parameter's name.
* A nullable file parameter (`Stream?`, `IBrowserFile?`) may be `null` and is left out; a missing
  non-nullable one gets 400.
* Uploads use POST, PUT or PATCH: a file parameter keeps a `Get...` method POST (BAG017), and an
  explicit GET or DELETE is a build error (BAG016).
* **Size limits are ASP.NET Core's:** Kestrel's `MaxRequestBodySize` (30 MB by default) and
  `FormOptions` (`MultipartBodyLengthLimit`, 128 MB). Raise them in the server's `Program.cs` for
  larger files; a body over the limit gets 413.
* **CSRF:** a form on another site can post `multipart/form-data` with the user's cookies, so
  upload endpoints require an `X-Blazor-AutoGen` header, which the generated client sends and a
  cross-site form can't (a custom header needs a CORS preflight). Without it they answer 403. Other
  clients (curl, tests, mobile apps) must send it too; see
  [Calling from other clients](#calling-the-endpoints-from-other-clients).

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
implementation class instead. Attributes on the implementation are read from the class that is
actually registered for the interface when `MapRemoteServices()` runs, so a class in another project
or one you register yourself works too (since 0.1.0-preview.12). Two cases fall back to the class
the generator found in the server project: a registration made with a factory, and an app that
doesn't call `AddRemoteServices()`. The app logs a warning at startup for both: one for each
interface registered with a factory, and a single one for the app when `AddRemoteServices()` wasn't
called (since 0.1.0-preview.13). In those, put the attributes on the interface methods or the route
group instead. A factory registration made before `AddRemoteServices()` (and not a singleton) is still
protected: each call to its endpoints goes through the in-process check of its class's `[Authorize]`
(see below), which answers 401 or 403 before the request is read or validated, and authenticates the
policy's `AuthenticationSchemes`, as the authorization middleware does. Endpoint-level authorization (route group
conventions, OpenAPI) still doesn't see those attributes, so the warning stays. To stop the app at startup
instead of logging the warning for a factory registration,
set `AddRemoteServices(o => o.StrictAuthorization = true)` (since 1.0.0-rc.3; see below).

**What's tested** (`tests/Blazor.AutoGen.Tests/AuthTests.cs`):

* **No auth at all:** apps without `AddAuthentication` or `AddAuthorization` work. An `[Authorize]`
  method then fails with a 500 instead of running unprotected; that check is ASP.NET Core's own.
* **Cookie auth** (including ASP.NET Core Identity): signed out gives 401 and wrong role gives 403,
  never a 302 to the login or access-denied page. .NET 10 has `DisableCookieRedirect()` for this; on
  .NET 8 and 9, `AddRemoteServices()` makes the cookie handler answer remote endpoints with 401 and
  403 itself (your own `OnRedirectToLogin` still runs for every other endpoint, and so do your other
  cookie events, an `EventsType` or ones set in a later `PostConfigure`).
* **JWT bearer:** valid, invalid and missing tokens, plus role claims.
* **Multiple schemes:** cookie by default with `[Authorize(AuthenticationSchemes = "Bearer")]`
  where asked, or a default policy that accepts either scheme.
* **Roles, policies, fallback policy, group conventions**, and `[AllowAnonymous]` overrides.

**The current user inside a service:** inject `AuthenticationStateProvider`. The generated
endpoint hands it the request's user, so the same code works in-process and over HTTP. This is
tested with the template's `IdentityRevalidatingAuthenticationStateProvider`.

When signed out, the proxy throws `HttpRequestException` with `StatusCode` set to 401 or 403.

**In-process calls are checked too** (since 1.0.0-rc.2). Prerendering and Interactive Server call
the service directly, without the endpoint. `AddRemoteServices()` wraps each registered
implementation in a guard that applies the same `[Authorize]`, `[AllowAnonymous]` and requirement (`IAuthorizationRequirementData`) attributes
(interface method, implementation class and method) to the AuthenticationStateProvider's user, and
throws `UnauthorizedAccessException` when the policy refuses it. Catch it where a component calls a
protected method, as you'd catch the proxy's 401 in WebAssembly. Methods without `[Authorize]` go
straight through.

* Outside a render or circuit (a controller, a background job) the user is the request's, when
  `IHttpContextAccessor` is registered, else nobody, so a job that calls an `[Authorize]` method is
  refused. Register the implementation class itself for such code and inject that, or turn the check off.
* The guard wraps registrations made before or by `AddRemoteServices()`, not later ones, and not
  singletons (a singleton outlives every user). It resolves as the interface, so code that casts the
  service to its class gets the guard instead.
* Route group conventions (`MapRemoteServices().RequireAuthorization()`) and the fallback policy
  still protect only the endpoints: put `[Authorize]` on the pages, or on the methods.
* To turn it off: `AddRemoteServices(o => o.AuthorizeInProcessCalls = false)`.
* **Strict mode** (since 1.0.0-rc.3): `AddRemoteServices(o => o.StrictAuthorization = true)` throws
  `InvalidOperationException` at startup, instead of logging a warning, for every registration whose
  `[Authorize]` rules can't all be verified: one made with a factory (the endpoint can't read the
  class's attributes, so even one with no `[Authorize]` in sight fails, as in
  `AddScoped<IFoo>(sp => sp.GetRequiredService<Foo>())`; register `AddScoped<IFoo, Foo>()` instead),
  or a singleton or one made after `AddRemoteServices()` whose methods have `[Authorize]`
  (in-process calls aren't checked; without any `[Authorize]` there is nothing to skip, so those
  start, and don't warn).
  `AddRemoteServices()` checks for singletons, so an app that never calls `MapRemoteServices()`
  (Interactive Server only) is covered for those; registrations made after it and factories are only
  found by `MapRemoteServices()`, so such an app isn't checked for them. Register remote services as
  scoped or transient, with a type, before `AddRemoteServices()`.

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
path (`https://host/api/v2/`, which services mapped under a prefix need: `app.MapGroup("/api/v2").MapRemoteServices()`) all apply. Tests in `HttpClientTests.cs` cover each of these.

The default client is a plain `new HttpClient()` per DI scope, which never gets disposed. That's
right in WebAssembly, where the browser does the networking and there is one scope. In a long-running
process with many scopes, pass an `IHttpClientFactory` client as above, so connections are pooled
and DNS changes are picked up.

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
* **CSRF header:** nothing to do. The proxy calls through .NET's `HttpClient`, not the WebView, so
  the WebView's `https://0.0.0.0` address never reaches the server, and the proxy sends
  `X-Blazor-AutoGen` anyway. See [Calling from other clients](#calling-the-endpoints-from-other-clients).
* **Offline or on-device logic:** register your own implementation before
  `AddRemoteClients()`. Existing registrations win, so the app calls it in-process.
* **Trimming and NativeAOT:** add a source-generated `JsonSerializerContext` with your DTOs; see
  [NativeAOT](#nativeaot-trimming-and-source-generated-json).

This was checked with a real `maui-blazor-web` app on .NET 11: the MAUI Windows app's page called
the web server's generated endpoint (200), and the app builds for Android and Windows. iOS and Mac
Catalyst use the same generated code but weren't built here (they need a Mac).

## Calling the endpoints from other clients

The endpoints are plain HTTP, so anything can call them: a native mobile app, a JavaScript page,
another server, curl. Parameters travel as the [HTTP methods](#http-methods) section describes (a
JSON body for POST, PUT and PATCH; the query string for GET and DELETE). One header matters:
`X-Blazor-AutoGen`.

**Why the header exists.** It protects signed-in users from cross-site request forgery (CSRF): another
website making the user's browser call your API with the user's cookies. A page on another site can
send a link, a form or a simple `fetch()`, but it can't add a custom header without the browser first
asking your CORS policy (a preflight). So a cross-site request *without* the header is one another site
started, and the endpoint answers **403**. The generated client sends `X-Blazor-AutoGen: 1` with every
call; the value isn't checked, only that the header is there.

**When it's required:**

* **Uploads** (endpoints with a `Stream` or `IBrowserFile` parameter, sent as
  `multipart/form-data`): always, from every client, since a cross-site HTML form can post multipart
  with the user's cookies.
* **GET and DELETE**: only when the request comes from a browser that marks it as cross-site or
  same-site (`Sec-Fetch-Site: cross-site` or `same-site`). Browsers add `Sec-Fetch-Site` themselves;
  native HTTP stacks don't, so their requests pass without the header.
* **POST, PUT and PATCH with a JSON body**: never. A JSON content type already needs a CORS preflight
  cross-site.

| Client | Sends `Sec-Fetch-Site`? | Needs the header for GET and DELETE? |
| --- | --- | --- |
| The generated proxy (WebAssembly, Blazor Hybrid, any .NET app) | in WebAssembly only | sends it anyway |
| .NET MAUI or Blazor Hybrid using `HttpClient` | no | no |
| Native iOS and Android, Flutter, React Native `fetch` | no | no |
| curl, Postman, server-to-server | no | no |
| JavaScript in a browser page on another origin | yes (`cross-site` or `same-site`) | yes, plus a CORS policy that allows it |
| JavaScript inside a hybrid WebView (Capacitor, Cordova, Ionic, JS interop in Blazor Hybrid) | yes, usually `cross-site` | yes, plus a CORS policy that allows it |
| JavaScript on a page your own server serves | `same-origin` | no |

**Blazor Hybrid and `https://0.0.0.0`.** A hybrid app's WebView shows its pages at `https://0.0.0.0/`,
but your components run as .NET code in the app's process, and the generated proxy sends its requests
through `HttpClient` and the platform's own networking (`AndroidMessageHandler`, `NSUrlSessionHandler`,
`SocketsHttpHandler`), not through the WebView's `fetch()`. So the server sees no `Sec-Fetch-Site` and no
`Origin: https://0.0.0.0`, and the header is sent anyway. Only JavaScript running inside the WebView that
calls your API itself is cross-site, like any other website.

**From JavaScript on another origin:**

```js
const response = await fetch("https://api.example.com/api/products/SearchAsync?text=pen&page=1&pageSize=20", {
  headers: { "X-Blazor-AutoGen": "1" },
  credentials: "include", // only if the call needs the user's cookies
});
```

```csharp
// The server: let that origin through the preflight the header triggers.
builder.Services.AddCors(o => o.AddPolicy("app", p => p
    .WithOrigins("https://app.example.com", "capacitor://localhost", "https://localhost")
    .WithHeaders("Content-Type", "X-Blazor-AutoGen")
    .AllowAnyMethod()
    .AllowCredentials()));
// RemoteFile responses expose Content-Disposition (the file name) themselves. A policy that lists its
// own exposed headers (WithExposedHeaders) replaces that: add "Content-Disposition" to it.
// ...
app.UseCors();
// After UseCors, in this order. The Blazor template doesn't call them, so ASP.NET Core adds them
// itself, ahead of UseCors: the preflight (which carries no cookies) then gets 401 from any
// [Authorize] endpoint, and the browser never sends the call.
app.UseAuthentication();
app.UseAuthorization();
app.MapRemoteServices().RequireCors("app");
```

**An upload from another client:**

```powershell
curl.exe -H "X-Blazor-AutoGen: 1" -F 'json={"name":"report"}' -F "file=@report.csv" https://localhost:5001/api/files/ImportAsync
```

The `json` part holds the method's other parameters; each file part is named after its parameter.

**Turning the GET and DELETE check off:** `AddRemoteServices(o => o.RefuseCrossSiteRequests = false)`.
Do it only if no GET or DELETE method changes data. The upload check stays on.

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

* **Lifetime:** filters are resolved once per DI scope (in WebAssembly, once for the app), transient
  ones too, and shared by concurrent calls. Keep per-call state in `context.Items`.
* **What a filter can change:** the arguments, headers, options, version, and the URI. The body and
  the HTTP method belong to the proxy: a `Content` or `Method` set on `context.Request` isn't sent.
* **Timeouts on streamed results:** for `IAsyncEnumerable<T>`, `Task<Stream>` and `Task<RemoteFile>`,
  `next` returns when the response headers arrive, so a token a filter puts on `context.CancellationToken`
  covers the call up to there, not the reading of the items or the body. Pass a token to the method
  itself, or use `HttpClient.Timeout`, to bound the whole download.
* A filter's result must fit the method: returning `null` for a `Task<int>`, or another type, fails
  the call with an `InvalidOperationException` that names the method.

## Returning errors to the client

When a call fails, the proxy throws `HttpRequestException` with `StatusCode` set. If the response is
problem details (`application/problem+json`, RFC 9457), the message ends with its `detail` (or its
`title`), at most 1,000 characters:

```text
Remote call MyApp.Client.IOrderService.SaveAsync failed: 409 Conflict. Order 42 was changed by someone else.
```

The endpoints send problem details for the errors they detect themselves: a body that isn't valid
JSON, an unknown parameter, a missing or malformed query value. For your own errors, use ASP.NET
Core's exception handling, which applies to the remote endpoints like any other:

```csharp
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BusinessErrorHandler>();
// ...
app.UseExceptionHandler();

sealed class BusinessErrorHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not ConcurrencyException) return false;   // your own exception type
        context.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problems.TryWriteAsync(new() { HttpContext = context, ProblemDetails = { Detail = exception.Message } });
    }
}
```

Only map exceptions whose message is meant for users. An unhandled exception stays a 500, and in
production `AddProblemDetails()` doesn't put its message in the response.

### The same exception in every render mode (`[RemoteException]`, opt-in)

In-process (prerendering, Interactive Server) a component gets the service's own exception; in
WebAssembly it gets `HttpRequestException`. Mark the exception types that are safe to show the
caller, and WebAssembly gets them too, so one `catch` works everywhere:

```csharp
// In the .Client project, next to the interfaces
[RemoteException(StatusCode = 409)]   // default: 400
public sealed class OrderConflictException(string message) : Exception(message);
```

```csharp
try { await Orders.SaveAsync(order); }
catch (OrderConflictException e) { error = e.Message; }   // every render mode
```

* **Server:** when the service throws a marked type (or a type derived from one that isn't marked
  itself), the endpoint answers its `StatusCode` with problem details: `title`, `status`, `detail`
  (the message) and `exception` (the type's full name). Nothing else: no stack trace, inner
  exception or other properties. A file or stream answer whose stream throws before its first
  byte, or a stream (`IAsyncEnumerable<T>`) before its first item, is caught too; an exception
  after the answer began (a stream past its first item, a result that fails while it is written)
  is left alone, so the client never gets problem details glued to a partial body. A content type
  a middleware set before the endpoint changes neither.
* **Client:** the proxy throws a new instance of that type, created with the message. Only the
  marked types the client was compiled with are created; the name the server sends is never
  resolved to a type. Filters (`IRemoteCallFilter`) see that exception.
* **Off until you mark a type.** Without one, the generated code doesn't change. Unmarked exceptions
  reach your `IExceptionHandler` as before; marked ones are answered by the endpoint first.

The type must be public (and so must any type it is nested in), not abstract or generic, derive
from `Exception` and have a public constructor that takes only the message (and sets any
`required` members); the status must be 400 to 599. The build reports BAG030 otherwise.

## Validating requests

Blazor's `EditForm` validates in the browser, but anyone can call the endpoints with anything, so the
endpoints check the same DataAnnotations on the server. Nothing to set up:

```csharp
[Remote]
public interface IOrderService
{
    Task<int> PlaceAsync(NewOrder order, [Range(1, 10)] int priority);
    Task<Order[]> FindAsync([StringLength(40)] string? text, [Range(1, 100)] int page);
}

public sealed class NewOrder
{
    [Required] public string? Customer { get; set; }
    public List<Line> Lines { get; set; } = [];   // each line's attributes are checked too
}
```

* **What's checked:** DataAnnotations attributes on the interface method's parameters (body, query
  and route values alike), and the attributes, class-level attributes and `IValidatableObject` of the
  objects they carry, nested objects, collection items and dictionary values included, as MVC does.
  Only members JSON fills are checked and looked into: settable properties, constructor parameters,
  `[JsonInclude]` properties and fields (all public fields with `IncludeFields`), and read-only objects
  JSON populates; not `[JsonIgnore]`. Computed properties never run, and their rules (or those of an
  ignored property) aren't checked: the client can't set them. `[Display(Name = ...)]` names a member
  in the messages. Framework types (`string`, `Guid`, `List<int>`...) aren't looked
  into, nor are file and `CancellationToken` parameters. Nullable structs (`Box?`) are, and so are the
  items of an `IAsyncEnumerable<T>` parameter (JSON reads it as one array, so the service still gets them all).
* **Limits:** a request with more than `MaxValidatedObjects` objects to check (default 100,000, for
  the whole request; raise it for bulk endpoints), or nested deeper than the wire JSON's `MaxDepth`, gets 400 with an error under `$` instead of going through partly unchecked.
* On a positional record, the attribute can go on the parameter (`record Line([Range(1, 99)] int
  Quantity)`) or on the property (`[property: Range(1, 99)]`); both are checked. On a `record struct`, put it on the property. A parameter attribute that compares with other values (`[Compare]`) doesn't work
  on interface method parameters; use `IValidatableObject` on a DTO for that.
* **What fails:** a request that breaks a rule gets **400** with validation problem details, the same
  shape as ASP.NET Core's `ValidationProblemDetails`: `errors` keyed by the JSON path
  (`order.customer`, `order.lines[1].quantity`, `priority`), with the wire's property names. The
  `detail` lists them, so the generated client's `HttpRequestException` message does too:

  ```text
  Remote call App.IOrderService.PlaceAsync failed: 400 BadRequest. order.customer: The Customer field is required. priority: The field priority must be between 1 and 10.
  ```

* `IValidatableObject.Validate` runs once an object's attributes pass, as with
  `Validator.TryValidateObject`. Its `ValidationContext` can resolve services from the request.
* Only HTTP calls are validated. In-process calls (prerendering, Interactive Server) come from your
  own code, which `EditForm` or the service itself validates.
* **Turning it off:** `AddRemoteServices(o => o.ValidateRequests = false)`, for example when some
  method sends a DTO with `[Required]` properties half-filled on purpose.

## OpenAPI descriptions (opt-in)

By default the remote endpoints stay out of your OpenAPI document. To list them for other clients (a
mobile app, a partner, a code generator):

```csharp
builder.Services.AddOpenApi();                                     // or Swashbuckle, NSwag
builder.Services.AddRemoteServices(o => o.DescribeEndpoints = true);
```

Each endpoint is described as it travels: route and query parameters by name, the JSON body as one
object with a property per parameter, uploads as `multipart/form-data` (the `json` part and a part
per file), the result (`application/octet-stream` for `Stream` and `RemoteFile`, 204 for methods with
no result), and a tag named after the interface. The body's schema is named after the generated
request class (`App_IOrderService_PlaceAsync_Request`, say).

The schema uses your app's HTTP JSON options, as for any minimal API. If you changed the wire format
(see [JSON on the wire](#json-systemtextjson-on-the-wire-newtonsoft-next-to-it)), make the same change
in `ConfigureHttpJsonOptions` so the document matches.

## Logging errors

There is no logging setting of its own: hook in whatever logger you already use (`ILogger`,
Serilog, Application Insights, Sentry) at the point you care about.

**Client.** A filter sees every failed call, with the method name and arguments:

```csharp
public sealed class LogErrorsFilter(ILogger<LogErrorsFilter> log) : IRemoteCallFilter
{
    public async Task<object?> InvokeAsync(RemoteCallContext context, RemoteCallDelegate next)
    {
        try { return await next(context); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // HttpRequestException.StatusCode and the problem details' detail (in the message) are on e
            log.LogError(e, "Remote call {Interface}.{Method} failed", context.InterfaceName, context.MethodName);
            throw;
        }
    }
}

builder.Services.AddScoped<IRemoteCallFilter, LogErrorsFilter>();
```

Register it first so it also sees errors thrown by later filters.

**Server.** The remote endpoints are ordinary minimal-API endpoints, so ASP.NET Core already logs
unhandled exceptions, and an `IExceptionHandler` (above) can log before it answers. To log only
the remote endpoints, add an endpoint filter to the group `MapRemoteServices()` returns:

```csharp
app.MapRemoteServices().AddEndpointFilter(async (context, next) =>
{
    try { return await next(context); }
    catch (Exception e)
    {
        context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>()
            .LogError(e, "Remote endpoint {Path} failed", context.HttpContext.Request.Path);
        throw;
    }
});
```

The library's own setup warnings (an interface missing from DI, a factory registration) are
logged under the category `Blazor.AutoGen`, so `Logging:LogLevel:Blazor.AutoGen` in
`appsettings.json` controls them.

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
builder.Services.AddRemoteServices(o => WireJson.Configure(o.Json));    // server Program.cs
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

### NativeAOT, trimming and source-generated JSON

The generated code describes its own request types to System.Text.Json (no reflection), and
reads and writes everything else through the options' `JsonTypeInfo`s. With the default options
that is the same reflection-based serializer as before. For NativeAOT (iOS, `PublishAot`), or any
app with `JsonSerializerIsReflectionEnabledByDefault` set to `false`, add a source-generated
context with your parameter and result types, on both sides:

```csharp
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Order))]
[JsonSerializable(typeof(Order[]))]
[JsonSerializable(typeof(int))]
public partial class AppJson : JsonSerializerContext;

builder.Services.AddRemoteClients(configureJson: o => o.TypeInfoResolverChain.Add(AppJson.Default));
builder.Services.AddRemoteServices(o => o.Json.TypeInfoResolverChain.Add(AppJson.Default));
```

A type missing from the context fails with System.Text.Json's `NotSupportedException` naming it.
The generated client builds with no trim or AOT warnings (`IsAotCompatible` in
`tests/TestClient`), and CI publishes and runs a NativeAOT client with reflection off
(`tests/AotSmoke`). Trimmed WebAssembly builds keep working with reflection on, as before: the
default `TrimMode` only trims assemblies marked trimmable, which DTO assemblies usually aren't. If
you mark yours trimmable, use a source-generated context rather than `TrimmerRootAssembly`.
The server can't be NativeAOT anyway (Blazor Server and Razor components don't support it), but its
endpoints serialize the same way.

## Caching GET responses (opt-in)

GET endpoints send `Cache-Control: no-store`, so browsers and proxies don't keep one user's data.
To cache on the server, as you would a hand-written endpoint, use ASP.NET Core output caching: like
`[Authorize]`, `[OutputCache]` on the interface method or the implementation becomes endpoint
metadata.

```csharp
builder.Services.AddOutputCache();
app.UseOutputCache();

public class CountryService : ICountryService
{
    [OutputCache(Duration = 300)] // the service runs once per 5 minutes per URL (query string included)
    public Task<Country[]> GetAllAsync() => ...;
}
```

The default policy caches only GET answers to anonymous requests (no `Authorization` header, no
signed-in user) and skips responses that set a cookie. The browser still gets `no-store`: the copy
lives on the server only.

**Output caching only covers HTTP calls (WebAssembly).** Prerendering and Interactive Server (the
SignalR circuit) call the service in-process, without the HTTP pipeline, so `[OutputCache]` doesn't
apply and the service runs on every call. To cache for every render mode, or to cache per-user data,
cache inside the service: endpoint and in-process calls both go through it.

```csharp
builder.Services.AddHybridCache(); // Microsoft.Extensions.Caching.Hybrid

public class CountryService(HybridCache cache) : ICountryService
{
    public async Task<Country[]> GetAllAsync() =>
        await cache.GetOrCreateAsync("countries", async ct => await LoadAsync(ct),
            new HybridCacheEntryOptions { Expiration = TimeSpan.FromMinutes(5) });
}
```

Put the user's id in the key for per-user data. The generator doesn't apply `[OutputCache]` to
in-process calls itself: it would have to make cache keys from the arguments and decide which users
may share an entry, which the service knows and the generator doesn't.

## Smaller responses: compression (opt-in)

Repeated property names make up much of a JSON list, and compression removes them almost
entirely. Measured on a list of orders with 3 line items each:

| | 1 order | 100 orders |
| --- | ---: | ---: |
| JSON as sent | 383 B | 37,761 B |
| gzip | 236 B | 6,654 B (82% smaller) |
| single-letter property names, no compression | 245 B | 23,961 B (37% smaller) |
| single-letter names + gzip | 177 B | 6,359 B (only 4% less than gzip alone) |

**Turn it on** in the server's `Program.cs`:

```csharp
builder.Services.AddRemoteServices(o => o.CompressResponses = true);
```

* Only the remote endpoints' responses are compressed, not the rest of your app.
* Responses of 1 KB or more are compressed with Brotli, or gzip when that's all the client
  accepts (`Accept-Encoding`, honoring `q=0`). Smaller ones are sent as they are, because
  compression has a fixed cost and can make a few bytes larger. Every response gets
  `Vary: Accept-Encoding`, so caches keep the two versions apart.
* A client that doesn't send `Accept-Encoding` gets plain JSON, so nothing breaks.
* If your app also uses `UseResponseCompression()` or a compressing proxy, responses aren't
  compressed twice: those skip a response that already has a `Content-Encoding`.

**Clients:**

* **Blazor WebAssembly:** nothing to do. The browser asks for compression and decompresses.
* **MAUI, WPF, WinForms and other .NET clients:** .NET's `HttpClient` doesn't decompress by
  default, so it never asks for a compressed response. Turn it on in the `HttpClient` you pass:

  ```csharp
  builder.Services.AddRemoteClients(sp => new HttpClient(
      new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
      { BaseAddress = new Uri("https://api.example.com/") });
  ```

**Risks:**

* **BREACH (HTTPS):** an attacker who can put text into a response that also contains a secret,
  and can watch the compressed size of many requests, can guess the secret byte by byte. That's
  why ASP.NET Core's own response compression is off for HTTPS by default. A risky response
  combines a secret (a token, an API key, a session or CSRF value) with something an attacker
  controls, such as echoed search text or another user's comment. Order lists and catalogs are
  not risky.
* **CPU:** compression costs server CPU on every large response. Brotli runs at its fastest level
  here, which keeps that small, but measure on a busy server.

**Recommendation:**

1. If a reverse proxy, CDN or load balancer in front of the app already compresses responses, use
   that and leave this off.
2. Otherwise turn it on when remote calls return lists or other large results, especially for
   WebAssembly users on mobile connections.
3. Leave it off, or give those methods their own non-compressed endpoint, if responses carry
   secrets next to user-controlled text (see BREACH above).

**Other ways to make responses smaller:**

* **Leave out nulls:** pass
  `o => o.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull` to `AddRemoteClients(configureJson: ...)`,
  and make the same change to `o.Json` in `AddRemoteServices(o => ...)`.
* **Short names where it matters:** `[JsonPropertyName("n")]` on a large DTO works on both sides
  today, and you choose the names, so they never change on their own.
* **Why there's no automatic single-letter naming:** the names would have to come from property
  order. During a deploy, a browser can still run last week's WebAssembly app against the new
  server. If a DTO gained a property in the middle, the letters shift and a value silently lands
  in the wrong property, with no error. With real names, a mismatch just leaves a property empty.
  As the table shows, it would also save only about 4% once compression is on.

## Registering services yourself

`AddRemoteServices()` uses `TryAddScoped`, so an interface you've already registered keeps your
registration. You can also skip `AddRemoteServices()` and register services yourself; the
endpoints resolve the interface from DI. `MapRemoteServices()` logs a warning at startup for each
`[Remote]` interface that nothing registered, since every call to it would fail with 500. Without
`AddRemoteServices()` it also logs one warning (since 0.1.0-preview.13): it can't tell which class you
registered, so `[Authorize]` on that class may not be read. Put such attributes on the interface
methods or the route group instead (see [Authorization and the current user](#authorization-and-the-current-user)).
GET and DELETE endpoints always refuse cross-site requests without the `X-Blazor-AutoGen` header in that case:
turning the check off takes `AddRemoteServices(o => o.RefuseCrossSiteRequests = false)`.

## Client-only methods (`[ClientOnly]`, opt-in)

*Since version 1.2.0; most of ordinary C# since 1.3.0.*

Plenty of UI work never needs the server: opening a menu, expanding a panel, copying text,
printing, remembering a setting in `localStorage`, calling an API with the browser's own `fetch`.
In Blazor that usually means a `.js` file, a `<script>` tag and `IJSRuntime`, and in Interactive
Server every click still travels over SignalR to the circuit before anything happens.

Write it in C# instead. Getting started takes four steps; none needs a `[Remote]` interface or
`AddRemoteServices()`.

**1. Add the package** to the project the class goes in (`.Client`, or the server project) and to the server
project, as in the [Quick start](#quick-start): `dotnet add package Blazor.AutoGen`.

**2. Write a `static partial class` marked `[ClientOnly]`:**

```csharp
using Blazor.AutoGen;
using Blazor.AutoGen.Browser;

[ClientOnly]
public static partial class Ui
{
    public static void ToggleMenu(string id) => Dom.GetById(id)!.ClassList.Toggle("open");

    // An Element parameter is the element the attribute is on ("this"); an Event one is the event.
    public static async Task Copy(Element self, string sourceId)
    {
        await Clipboard.WriteText(Dom.GetById(sourceId)?.TextContent ?? "");
        self.TextContent = "Copied!";
        await Window.Delay(1500);
        self.TextContent = "Copy";
    }

    // A [Remote] interface: the call becomes a fetch to its endpoint. The markup doesn't pass it: Ui.Js.ShowCount("count").
    public static async Task ShowCount(IProductService products, string targetId)
    {
        var count = await products.CountAsync();
        Dom.GetById(targetId)!.TextContent = $"{count} products";
    }
}
```

**Calling your services.** The interface your InteractiveAuto components use works here too: take it as a parameter, anywhere in the
method's list, and call it. (`IProductService` is a `[Remote]` interface of yours, with a class behind it on the server, as in
[Quick start](#quick-start).) See [Calling a `[Remote]` interface](#calling-a-remote-interface-from-the-browser) below. For any other
URL there is `Http` (`await Http.GetJson<Weather>("https://...")`).

The generator translates each method to JavaScript when you build. What it can't translate as .NET would run it
is a build error at that line (BAG032), with the reason (see **What you can write** below).

**3. Serve the script.** `MapRemoteServices()` serves the script of every `[ClientOnly]` class the server project
can see (its own and its referenced projects'). If the app uses `[Remote]` interfaces it's already there;
otherwise add it to the server's `Program.cs`:

```csharp
app.MapStaticAssets();
app.MapRemoteServices();
```

Methods that call a `[Remote]` interface need its endpoints too, so `builder.Services.AddRemoteServices();` as for your components.

Then load the script in `App.razor`, once, after `blazor.web.js`:

```razor
<script src="@Assets["_framework/blazor.web.js"]"></script>
<script src="@BlazorAutoGenScripts.Src"></script>
```

**4. Call the methods from markup.** The generator adds a nested `Ui.Js` class whose methods return the
JavaScript that calls them, for an HTML event attribute:

```razor
<button onclick="@(Ui.Js.ToggleMenu("menu"))">Menu</button>
<button onclick="@(Ui.Js.Copy("install"))">Copy</button>
```

Note `onclick`, not `@onclick`: it's a plain HTML attribute, so the browser runs it by itself, in
every render mode, static server rendering included. Forgetting step 3 is warning BAG034; a missing
script tag is an error in the browser's console naming the tag to add.

`Src` carries a hash of the script, so browsers cache each version for good and fetch the new one
when it changes. The endpoint allows anonymous access even when the remote endpoints require a
user (`MapRemoteServices().RequireAuthorization()`), since public pages need it too.

So the script is public: keep secrets out of what it's made from. That's the `[ClientOnly]` methods; the methods of static classes they call; the data types' methods,
operators and computed properties they use; and, for each data type they make or read, its constructors and its properties'
initial values, `[JsonIgnore]`d and `internal` ones too (a constant for a `private` property is left out when only the type's
own methods could read it).

**Hot Reload.** An edit to a `[ClientOnly]` method applies while the app runs when the class is in the server project. In
another project, such as `.Client`, the app has to restart, since the script is in the server's code: `dotnet watch`
reports `ENC0011` in a generated file and asks; answer `a` (always), or set `DOTNET_WATCH_RESTART_ON_RUDE_EDIT=1`. A changed initial value of another project's data type reaches the script at the next restart.

Under a prefix, `app.MapGroup("/api").MapRemoteServices()`, the script is there too: write
`<script src="@("api/" + BlazorAutoGenScripts.Src)"></script>`. Calls of `[Remote]` interfaces from the script go to the same prefix. The .NET clients need it too, or a component's calls
fail with a 404 once it runs on WebAssembly: give theirs a base address with it, in `.Client`'s `Program.cs`:

```csharp
builder.Services.AddRemoteClients(httpClient: _ => new HttpClient { BaseAddress = new Uri(new Uri(builder.HostEnvironment.BaseAddress), "api/") });
```

#### Calling a `[Remote]` interface from the browser

```csharp
public static async Task Save(IOrderService orders, Element self, int id)
{
    try
    {
        var order = await orders.GetAsync(id);
        order.Note = Dom.GetById("note")!.Value;
        await orders.SaveAsync(order.Cleaned());      // Cleaned(): an extension method in an ordinary static class
        self.TextContent = $"Saved {order.Total:N2}";
    }
    catch (OrderLockedException e) { self.TextContent = e.Message; }               // a [RemoteException]
    catch (HttpRequestException e) { self.TextContent = $"{(int?)e.StatusCode}"; }
}
```

```razor
<button onclick="@(Ui.Js.Save(5))">Save</button>
```

The call becomes a `fetch` that sends what the generated .NET client sends: the same URL, route values, query string, JSON body and
`X-Blazor-AutoGen` header, with the page's cookies. What comes back is the same too: the result's type, `[RemoteException]`s to catch by
type, `HttpRequestException` with its `StatusCode` and message, a `CancellationToken` that aborts the request, and `IAsyncEnumerable<T>`
item by item. So the endpoint's `[Authorize]`, validation and filters on the server apply as ever.

Only the parameter needs the interface. You can pass it on to other methods, to a class of yours that takes it in its constructor
(`new OrderStore(orders)`), or as an interface it derives from (`ICrud<T, K>`). Code of yours that the method calls is translated with it, wherever it is: static classes don't need
`[ClientOnly]`, extension methods, the methods and readable properties of C# 14 extension blocks (not setters or operators in one, nor
one that extends a `ref`) and other projects' included (with Blazor.AutoGen in them).

What the browser doesn't have is your .NET client's setup: an `IRemoteCallFilter`, an `HttpClient` of your own (another base address, a
bearer token) and JSON options given to `AddRemoteClients` don't apply. The call goes to where the script came from, on the page's own site,
with web-default JSON (an enum is a number, unless its type or property has `[JsonConverter(typeof(JsonStringEnumConverter))]`). Methods
marked `[Remote(Exclude = true)]` and interfaces without `[Remote]` are build errors: a service the browser can't
reach can't be made to run there.

**Files** work in both directions. A method that gives a `Stream` or a `RemoteFile` gives the whole answer, held in memory. A method that takes
a `Stream` or a `RemoteFile` takes a `MemoryStream`, and what the user picked in an `<input type="file">` is in `Element.Files`:

```csharp
[ClientOnly]
public static partial class Upload
{
    public static async Task Send(Element input, IDocuments documents)
    {
        foreach (var file in input.Files)
            await documents.SaveAsync(file.Name, new MemoryStream(await file.ReadAsync()));
    }
}
```

A method that takes an `IBrowserFile` is a build error: only Blazor makes one.

Anyone can read the script. It has your `[RemoteException]` types' names and how they make their messages, and what else they start with
when your browser code names them: keep secrets out of exceptions, as out of everything a browser gets.

#### What a client-only method can do

**What you can write.** Ordinary C#: locals, `if`, `switch`, loops, `foreach` (with `var (key, value)` too), `try` with several
`catch`es by type, `when` filters and `finally`, `throw`, `lock`, `async`/`await`, iterators (`yield return`), lambdas, local
functions, `using`, `checked`, `goto`, `await foreach`, overloads, generic and extension methods, `out` and `ref` parameters, `ref` locals and returns, tuples and deconstruction (converting too:
`(long a, decimal b) = (1, 2)`), every pattern (type, property, positional of records, tuples and types with a `Deconstruct`, relational, list with `.. var rest`, `and`/`or`/`not`, `var`, `when`), switch expressions, query syntax
(`from x in xs where ... select ...`), string interpolation with formats and alignment, ranges and `^`, object and collection
initializers (nested ones too), records and `with`, constants, enums, and calls between `[ClientOnly]` methods, also across
classes. It behaves as .NET 10 does, and where JavaScript would differ the generated code does what .NET does:

* **`long`, `ulong` and `decimal`** are exact: 64-bit integers that wrap as C#'s do, and decimals with .NET's 28 digits, scale
  (`1.10m` is `1.10`), rounding and overflow, in arithmetic, casts, `Math`, text, LINQ and JSON.
* **Dates and times.** `DateTime`, `DateTimeOffset`, `TimeSpan`, `DateOnly` and `TimeOnly` count .NET's ticks: arithmetic,
  comparisons, `AddMonths`, `Kind`, `ToLocalTime` and `ToUniversalTime` in the browser's time zone, every standard and custom
  format, `ParseExact` and `TryParseExact` (a `TimeSpan` has only `Parse` and `TryParse`), and JSON. `DateTime.Now` is precise to the millisecond. The calendar is always the
  Gregorian one: where a language has another (Thai, Arabic of Saudi Arabia, Persian), .NET writes the year `2568` and the script `2025`.
* **Values compared by value.** Records, structs, tuples and anonymous types are equal, and are keys and found in lists, by their
  members (two records only when they are of one type, `Circle` and `Square` told apart), and write themselves as .NET writes them (`Point { X = 1, Y = 2 }`, `(1, a)`), enums by their names.
* **Text** is ordered, compared and searched by the culture's rules where .NET does it (`OrderBy(x => x.Name)`, `Sort`,
  `CompareTo`, `StartsWith(string)`), in the browser's language: both use ICU. `StringComparison` and `StringComparer` choose
  others.
* **Generic methods** are written out for each set of types they're called with, so a `T` is what it is there. They are for other
  `[ClientOnly]` methods of the project to call: `Ui.Js` has no helper for one.
* **Format strings.** Every standard one (`F`, `N`, `D`, `X`, `B`, `E`, `P`, `G`, `R`, and `C` in the invariant culture) and custom
  ones (`#,##0.00;(0.00)`), as .NET writes them: the number's exact value rounded, a tie to the even digit (`0.125` is `0.12`)
  but for `decimal` and custom formats, which round it up. `F`, `N` and `P` without digits write three decimals in a language's
  culture and two in the invariant one, as .NET's ICU cultures do.
* **Numbers.** Integers and enums wrap as in unchecked C# (by their own size), or throw in `checked` code and in a project with
  `<CheckForOverflowUnderflow>`; division truncates,
  `/` or `%` by zero throws; casts from `double` saturate to `int` (a `double` of 1e10 cast to `int` is `int.MaxValue`,
  NaN is 0) and wrap below it, as .NET 10 does; `float` math rounds to single precision; a null
  `int?` makes arithmetic null and comparisons false; a `char` used as a number is its code
  (`c - '0'`, `counts[c]`, `(char)(c + 1)`).
* **Text.** Text reads as .NET writes it (`null` is `""`, `true` is `"True"`, `1E+17`, `-0`,
  `1.1f` is `"1.1"`); `ToUpper`/`ToLower` case as .NET 10 in the browser does (its Unicode 13 tables),
  one char for one (`ß` stays): the script takes the browser's mapping of each code point and carries only where .NET's
  differs (0.3 KB: `µ`, the full mappings, letters a newer Unicode cases), so an engine older than Unicode 12 (before 2019)
  may leave a newer letter as it is, and one newer than Unicode 17 may case a letter added since (as .NET's own casing
  differs with the ICU it runs on), with the browser's language deciding Turkish `i`; `Trim` uses .NET's white space; `string.Join` writes each item as .NET does.
* **Exceptions.** They throw where .NET throws, with .NET's messages: `int.Parse`/`double.Parse` on
  bad input, `Replace` on an empty search string, an index outside a string, array or list (and
  `Substring`, `RemoveAt`, `Insert` out of range), a list changed during its `foreach`, `.Value`
  of a null `int?`, a switch expression no arm matches; `new ArgumentNullException("id")` says
  `"Value cannot be null. (Parameter 'id')"`.
* **Values.** Structs are copied where C# copies them (assigned, passed, returned, put in a list,
  a `foreach` variable), so changing a copy leaves the original alone. A struct is zeros unless a
  constructor of its own runs: `default(Point)`, `new Point[3]` and a struct property nobody set
  don't get its initializers.
* **Constructors.** `new Order(5)` runs the constructor: its initializers, the base constructor
  (`: base(...)`) or the one it calls (`: this(...)`), then its body, as .NET orders them.
  A body that does anything JavaScript can't is a build error at that line. An overridden
  auto-property has the override's initializer, and `base.V` is the base's own value, as in .NET.
  A property that hides another (`new`) is a build error: a JavaScript object has one property of a name.
  So is using a type whose static constructor changes something outside it (`static Plugin() { Registry.Add(...); }`): .NET
  runs it when the type is first used in any way, the script when one of its static fields is read. One that throws does so only then.
* **JSON.** What `Http.GetJson<T>`, `Http.PostJson<T>` and `Response.Json<T>` read is `T` as
  System.Text.Json (web defaults) makes it:
  * The object is made with the constructor .NET uses (`[JsonConstructor]`, else a public
    parameterless one, else a class's only public one), whose parameters take the JSON values
    of the properties of the same names, or their defaults, and whose body runs. Then the JSON
    sets the properties with a public setter. Others (get-only, private setters,
    `[JsonIgnore]`) keep what the constructor made. A type with methods beside its data is read the same way,
    and another data type's initializer can make it (`Contact Contact { get; set; } = new();`). One that implements
    `IJsonOnDeserialized` or its like is a build error: the browser's JSON doesn't call it.
  * Names match ignoring case. When a name appears twice, the last one wins, and both are
    checked. A property may be named like a JavaScript built-in (`Constructor`, `ValueOf`).
  * A number may come as a string (`"5"`), but not with a sign for an unsigned type, and not
    one too large for its type (`"1e400"`).
  * A value of the wrong kind throws System.Text.Json's message with its path:
    `The JSON value could not be converted to System.Int32. Path: $.items[1].` This covers
    `1.5` for an `int`, `5` for a `string`, `"Red"` for an enum without a string converter, an
    object for a list, a `null` for a non-nullable value, and half a surrogate pair in a string.
  * A missing `required` or `[JsonRequired]` property throws.
  * A constructor parameter no property matches throws .NET's error.
  * An explicit `null` stays `null`.
  * Lists are lists (a change during their `foreach` throws) and arrays are arrays.
  * A `long`'s, `ulong`'s and `decimal`'s digits are read as they are, a dictionary (of string or integer keys) in the order of
    the JSON, and dates and times in System.Text.Json's forms.

  What `Http.PostJson` sends is what System.Text.Json writes:
  * Properties come in its order: the type's own first, then its base's, then by
    `[JsonPropertyOrder]`.
  * `[JsonIgnore]`d properties are left out. So are `WhenWritingNull` and `WhenWritingDefault`
    properties that hold their default, and .NET 10's `WhenWriting` ones (`WhenReading` ones aren't read).
  * Numbers keep their digits (`1.10m` is `1.10`), dates and times are written as System.Text.Json writes them, and a dictionary in
    its order.
  * A `float` has its fewest digits (`0.1`), and half a surrogate pair in a string becomes U+FFFD.
  * A NaN or infinite `double` throws, since .NET can't write it.
  * A computed property is sent too, computed here.

  This holds for types compiled in another project too. The generator records the
  initializers and constructors of each project's public data types (as
  `[ClientDefault]` attributes of a type it adds, since compiled code doesn't keep them), and the project that reads
  them uses those. A project whose types no `[ClientOnly]` code elsewhere makes or reads can turn
  this off with `<BlazorAutoGenRecordClientData>false</BlazorAutoGenRecordClientData>`: it then
  records only that it is off, and `[ClientOnly]` code elsewhere that makes, reads or sends its types
  is a build error. So is a project with `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>`.

  Their methods, operators, indexers and static fields work too: the project's DLL carries the C# of its data types and of its `[ClientOnly]`
  and other static classes, without comments, compressed (`Blazor.AutoGen.Generated.ClientSources`); not the static classes that set up the host. Keep that in mind
  for a DLL you hand out, or a WebAssembly client the browser downloads: a decompiler shows much the same, but not the names of local variables. Only what your methods
  use gets into the script. The same setting turns it off. Code that names a type of which two projects have different ones under one full
  name (an `internal static class Guard` in each) is a build error: a script can't keep them apart.

  A library's `[ClientOnly]` methods work with your classes too: overrides of its classes, implementations of its interfaces, exceptions deriving from
  its own. The app that serves the script translates such a library class again, with your types.

Where that can't reach:
* **Projects and packages without Blazor.AutoGen.** Reference the package in every project that holds data types these
  methods use, a shared class library too. A type compiled without it gives a missing property its type's default (`0`,
  `null`), not its initializer, its parameterless constructor's body doesn't run, and a property computed by code reads
  as a stored value: nothing recorded them. The build warns (BAG035). (A constructor with parameters from there is a
  build error.)
* **The JSON text itself.** `JSON.parse` keeps one value for a name written twice: the last, but in
  the first one's place. So the first isn't checked, and `{"A":1,"a":2,"A":3}` reads 2 where .NET
  reads 3. A `-0` double or float is sent as `0`.
* **An invalid `Uri`** (`"http://"`) is read, where System.Text.Json throws.
* **JSON nested deeper than 64.** System.Text.Json refuses it, reading and writing, and an object that holds
  itself; the browser reads and sends the deep one, and for the other throws its own stack overflow message.
* **Numbers JSON writes another way.** `5.0` and `1e2` for an `int` read as 5 and 100, where
  System.Text.Json throws: the browser's `JSON.parse` makes the same number of `5` and `5.0`. (Not where a `long`, a `decimal` or
  a dictionary is read too: then the numbers are read from the text.)
* **An `await` of a task that has already finished.** .NET goes on at once; the browser's `await`
  always lets the caller run first. A `Task` known to have finished (`Task.CompletedTask`, `Task.Delay(0)`,
  a `Task.Delay` or a `Task.WhenAll` that has finished, kept in a variable or through `ConfigureAwait` too) and `await Task.FromResult(x)`
  written where it's made keep .NET's order. An `async` method's task, and a `Task<T>` that isn't
  awaited where it's made, don't: `var t = F(); Log(); await t;` logs after `F`'s first `await` here,
  even when `F` finished without waiting. (A `Task.WhenAll` of such tasks waits its turn too.) And
  when such a task fails before it's awaited, the browser's console logs an unhandled rejection
  (`Uncaught (in promise)`) that .NET doesn't; the `await` still throws the failure as .NET does.
  Likewise `tcs.SetResult()`: .NET runs the code that awaits it there and then, the browser once the code that called it waits or ends.
* **Null dereferences outside a `catch`.** In a `catch (Exception e)`, reading a member of null gives
  .NET's `Object reference not set to an instance of an object.` (what a library called through `JsObject`
  throws keeps its own message); one that reaches
  `BlazorAutoGen.onError` or the console is the browser's own `TypeError`.
* **The arguments of a call on null, or of a write outside an array.** `order!.Add(Next())` on a null `order` throws before `Next()` runs,
  and .NET after it. `(a[9], b) = (F(), G())` runs `F` and `G` before it throws, and .NET throws first; `(a[0], a[9]) = (1, 2)` sets `a[0]` before it throws. The exception is the same.
* **An exception filter (`when`) around an inner `finally`.** .NET runs the filter first; here the `finally` has run by then.
* **A number or date changed by its own call's argument, through a lambda or a method.** `n.CompareTo(next())`, where `next` changes `n`, compares
  the old `n`; .NET the new one. (`n.CompareTo(n++)` is a build error.)
* **An `in` parameter whose variable changes during the call.** Here it keeps the value it was given, where .NET's `in` sees the change.
* **A hash code's value.** Equal values have equal ones, but `GetHashCode()` returns another number than .NET, whose own differ from
  one run to the next for strings and records.
* **The last digit of `Math` functions.** `Math.Sin`, `Cos`, `Tan`, `Asin`, `Acos`, `Atan`, `Atan2`,
  `Exp`, `Log`, `Log10`, `Log2`, `Pow` and `Cbrt` are the browser's, which may round the last bit of a
  result another way than .NET (as .NET itself does from one OS to another): `Math.Cbrt(-0.002513314158429072)`
  is `-0.13596138895319632` in .NET on Windows and `-0.1359613889531963` in V8. `+ - * /`, `Sqrt`,
  `Abs`, `Floor`, `Ceiling` and `Truncate` are exact in both.
* **The browser's language data.** Names of months and days, their abbreviations and the order of a date's parts come from the
  browser's version of CLDR, which may be newer or older than .NET's (`Mar.` or `Mar`), as .NET's own is from one machine to
  another. In 36 cultures compared, 9 lines in 10 are the same. A search by the culture's rules can differ around characters it
  ignores (a soft hyphen, a joiner) or on an accent by itself.
* **Time zones of the past.** The browser knows each zone's whole history; .NET on Windows has less of it, so a local time of
  before the zone's current rules (Chicago in February 1974, or any place in 1880) can have another offset there. .NET on Linux
  has the same history as the browser.
* **The end of the messages.** They stop at the path, without the line and byte position
  System.Text.Json adds, which a parsed object no longer has.

Numbers follow the current culture, as in .NET: here that is the browser's language, as it is in
Blazor WebAssembly. A German browser writes `1.5` as `"1,5"` and reads `"1.234,5"` as `1234.5`.
For text a machine reads, such as CSS values, data attributes or URLs, ask for the invariant
culture: `FormattableString.Invariant($"{width}px")`, `string.Create(CultureInfo.InvariantCulture, $"...")`,
`x.ToString(CultureInfo.InvariantCulture)`, `double.Parse(s, CultureInfo.InvariantCulture)`.
`CultureInfo.CurrentCulture` works too; other cultures don't, nor does an `IFormatProvider` of your own. Either of the two may be kept in a
variable, a parameter or a field.

The browser comes through the types in `Blazor.AutoGen.Browser`:

| Type | For |
| --- | --- |
| `Dom`, `Element`, `ClassList`, `Style`, `Event` | Finding, changing and creating elements, classes, attributes, `data-*` values, focus, scrolling |
| `Window` | `Print`, `Alert`, `Confirm`, `Prompt`, `Open`, `ScrollTo`, `Delay`, timers, media queries, `Location` |
| `Clipboard`, `LocalStorage`, `SessionStorage`, `JsConsole` | The clipboard, browser storage, the developer console |
| `Http`, `Response` | `fetch`: `GetJson<T>`, `PostJson`, or the raw response |
| `JsObject` | Anything else, such as a library: `JsObject.Global("html2canvas").InvokeAsync<JsObject>(Dom.Body)` |

Your own DTOs work as the plain objects JSON makes of them: properties by their camelCase JSON
names (or `[JsonPropertyName]`), `new Product { Name = "x" }`, records and `with`. Enums are their
numbers, as JSON carries them by default, or names (`"Blue"`) where the enum or the property has
`[JsonConverter(typeof(JsonStringEnumConverter))]`. A converter added to the app's JSON *options* isn't seen here: put the attribute on
the type. `[JsonDerivedType]` types, sets, sorted and immutable collections, `byte[]`, `Uri` and `Version` are read and written as .NET does. So
is a type or property with a `JsonConverter<T>` of yours, whose `Read` and `Write` are translated: they can use the reader and the writer, but not
their `typeToConvert` and `options` parameters.

Of .NET's own members, these work:

* **`string`:** `new string('-', 20)` and `new string(chars)`, its indexer, `Length`, `Contains`, `StartsWith`, `EndsWith`, `IndexOf`, `LastIndexOf`, `IndexOfAny`, `LastIndexOfAny`,
  `Substring`, `Insert`, `Remove`, `Concat`, `ToCharArray`, `Replace`, `Split` (every separator, count and option), `Trim`, `PadLeft`, `PadRight`, `ToUpper`, `ToLower`,
  `Equals`, `CompareTo`, `string.Compare`, `CompareOrdinal`, `Join`, `Format` (with a constant format), `IsNullOrEmpty`,
  `IsNullOrWhiteSpace`, `Empty`, `Normalize`, `ReplaceLineEndings`; `StringBuilder`; and `Encoding.UTF8`'s `GetBytes`, `GetByteCount` and `GetString`.
* **`char`:** the categories (`IsDigit`, `IsLetter`, `IsWhiteSpace`...), the `IsAscii` ones, `IsBetween`, `ToUpper`, `ToLower`, `c++`.
  (The categories are the browser's Unicode tables, whose version may be newer than .NET's.)
* **Numbers:** `Parse` and `TryParse` of every integer type, `double` and `decimal`, `CompareTo`, `Equals`, `ToString`, `Math`, and
  `decimal`'s own functions; `bool.Parse` and `TryParse`; `Random`, which with a seed gives .NET's own numbers; `Convert`'s everyday
  conversions, bases, hex and base64 text too; the types' own static functions (`int.Clamp`, `double.IsInteger`, `int.PopCount`,
  `BitOperations`...). A `ToString(format)`'s format can be one known only when it runs. With a `NumberStyles`, the one the type's own `Parse` uses (`Integer`, `Number`,
  `Float | AllowThousands`), `Float` for `double` and `float`, and the hex ones.
* **Generic math:** `+`, `T.Zero`, `T.CreateChecked(x)`, `T.Max(a, b)` and the like on a `T : INumber<T>` (`IBinaryInteger<T>`, `IFloatingPoint<T>`...), for `byte`,
  `sbyte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `float`, `double`, `decimal`, and number types of yours (not `Half`, `nint`, `char`
  or `BigInteger`). The rarer functions (`T.Log2`, `T.CopySign`, a `long`'s `T.PopCount`...) are a build error.
* **Nullables, enums and argument checks:** `GetValueOrDefault`; `HasFlag`, `Enum.GetValues<T>()`, `GetNames<T>()`, `GetName`, `IsDefined`,
  `Parse<T>` and `TryParse<T>`, with `typeof(T)` too; `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrEmpty`,
  `ArgumentOutOfRangeException.ThrowIfNegative` and the like, with .NET's exceptions and messages; `numbers.OfType<int>()` of an `int?[]`, which leaves the nulls out.
* **Lists and arrays:** all of `List<T>`'s everyday methods (`AsReadOnly()` is a view that can't be changed), and `Array`'s `Sort`, `Reverse`, `Fill`, `IndexOf`, `Find`,
  `Copy`, `CopyTo`, `Resize`, `Clone`, `BinarySearch`, `ForEach` and the like (keys and items sorted together too, but not by `double` keys); arrays of more dimensions (`int[,]`); `Index` and `Range` values. In
  C# 14, an array's span methods too (`IndexOf`, `StartsWith`, `Sort`...).
* **`Dictionary<TKey, TValue>`, `HashSet<T>`, `Queue<T>` and `Stack<T>`**, in .NET's order: a removed key's place is taken by the
  next one added. A change during a `foreach` throws where .NET throws.
* **More collections:** `SortedDictionary`, `SortedList`, `SortedSet`, `LinkedList`, `PriorityQueue`, `ObservableCollection` (its event says
  what happened and where, not the items), and `ConcurrentDictionary` (gone through in the order its items were added: .NET promises none).
  Each is its own type or an `IEnumerable<T>`: as an `IReadOnlyList<T>`, an `ICollection<T>` or an `IReadOnlyDictionary<TKey, TValue>` it is a build error.
* **Regular expressions:** `Regex`, with a pattern and options that are constants: `IsMatch`, `Match`, `Matches`, `Replace`, `Split`, groups by number and
  name, `[GeneratedRegex]`. The pattern is made into the browser's when the app is built, with .NET's `\d`, `\w`, `$` and `\b`; what the browser's
  engine does another way is a build error: atomic groups, conditionals, options within the pattern, `RightToLeft`, and a repeated group in which another group
  doesn't take part each time.
* **JSON text:** `JsonSerializer.Serialize(value)` and `Deserialize<T>(text)`, whose text is .NET's to the letter: names as you wrote them,
  numbers and escapes as .NET has them. The options are read when the app is built, so write them in the call or in a `static readonly` field of the same
  project: `JsonSerializerOptions.Web`, or `new() { ... }` with `WriteIndented`, `PropertyNameCaseInsensitive`, `PropertyNamingPolicy`
  (`CamelCase`) and `NumberHandling` (`AllowReadingFromString`). The types it takes are those `Http` does, and a `JsonException` for
  text that isn't JSON doesn't say where.
* **Spans:** `Span<T>`, `ReadOnlySpan<T>`, `Memory<T>`, `stackalloc`, `"text"u8`, and `MemoryExtensions`' methods but `BinarySearch`,
  `EnumerateLines`, `Split` and `SequenceCompareTo`, over arrays and strings.
* **Immutable collections:** `ImmutableArray`, `ImmutableList`, `ImmutableDictionary`, `ImmutableHashSet`, the sorted ones, `ImmutableQueue` and
  `ImmutableStack`, with their builders; and `ReadOnlyDictionary`. The hash ones take no comparer, and one of these is its own type or an
  `IEnumerable<T>`, not an `IReadOnlyList<T>` or an `IReadOnlyDictionary<TKey, TValue>`. `FrozenDictionary` and `FrozenSet`, gone
  through in the order their items were given, where .NET's order is its own.
* **Big and small numbers:** `BigInteger`, `Int128`, `UInt128` and `Half`.
* **`Uri` and `UriBuilder`**, for the web's addresses and files' (`C:\a.txt`, as on Windows); not `GetComponents`, `Compare` or `IsWellFormedUriString`.
* **Streams in memory:** `MemoryStream`, `StreamReader` and `StreamWriter` (UTF-8), `StringReader` and `StringWriter`.
* **Values held as `object`:** `o is int n`, `o is IFormattable f` (`IComparable`, `IDisposable`, `IEnumerable` and .NET's other interfaces, `f.ToString("N2", culture)`,
  `c.CompareTo(other)`), `switch` on types, unboxing, `o.Equals(5)`, `ToString`, `GetType().Name`, `o.GetType() == typeof(int)`, `OfType<int>()`. A boxed `5`, `5L`
  and `5.0` are different values, as in .NET. A `List`, an array, a `HashSet`, a `Dictionary` or an anonymous object held as `object` says what it is too
  (a payload of `Dictionary<string, object>`, `o is List<object>`); one that became `object` as an interface (`IEnumerable<int>`) can be sent, but its text,
  its type's name or a type test of it throws.
* **Hashes and secure random numbers:** `SHA256` and `HMACSHA256` (`HashData`, `ComputeHash`) of bytes, and `RandomNumberGenerator`, whose numbers are the
  browser's `crypto.getRandomValues`.
* **Others:** `BitConverter`, `EqualityComparer<T>.Default`, `HashCode`, `Lazy<T>`, `Tuple`, `Version`, `Stopwatch`, `Interlocked`, `PropertyChangedEventArgs`, `Guid`'s parsing and formats, `ISOWeek`, and the names of days and months
  (`DateTimeFormatInfo.GetDayName`...).
* **LINQ:** nearly all of it: filtering, projecting, ordering, grouping, joining (`Join`, `GroupJoin`, `LeftJoin`, `RightJoin`), sets,
  `ToLookup`, `Zip`, `Chunk`, `Aggregate`, `CountBy`, `AggregateBy`... As in .NET, a query is lazy: it runs when it's enumerated,
  again each time, on the list as it is then, and a list changed while a query reads it throws. A query given to `JsObject` is
  an array. Two of .NET's internal shortcuts, which change between its versions, aren't copied: a selector with side effects
  can run for items .NET skips (`list.Select(f).Skip(3)` calls `f` for the three skipped), and `ElementAt` out of range on some
  queries throws `ArgumentOutOfRangeException` with Enumerable's message where .NET uses the list's.
* **Tasks:** `Task.Delay`, `WhenAll`, `WhenAny` (awaited where it's called), `FromResult`, `FromException`, `CompletedTask`, `Yield`, `ConfigureAwait`, `ValueTask`,
  `TaskCompletionSource`, `CancellationTokenSource` with its token, a task's state (`IsCompleted`, `Status`, `Exception`, `Result` once it has finished),
  `ContinueWith`, `Task.Run` (on the browser's one thread), `SemaphoreSlim`, `Lock`, `PeriodicTimer`, `Progress<T>`, and `System.Threading.Channels`.
* **`Uri.EscapeDataString`**, `Guid.NewGuid`, `Environment.NewLine` (`\n`, as in the browser's .NET).

**Your data types** bring what they do along: fields and a primary constructor's parameters (kept in the object, private ones too,
and never in its JSON), computed properties (`Total => Qty * Price`), methods, indexers, operators and conversions, virtual and interface calls
(properties and default methods too), `ToString`, `Deconstruct`, and the order of an `IComparable<T>`. Generic ones (`Cache<T>`,
`Result<T>.Map<U>(...)`) are written out for each set of types they're used with, structs and tuples too. An object of a class that derives from another, or that another derives from, knows its
type here, so `shape is Circle c`, `(Circle)shape`, `case Circle:`, `shapes.OfType<Circle>()`, `shape.GetType().Name`, `a.GetType() == b.GetType()` and overrides work, and a `List<IShape>` or `HashSet<IShape>` finds each by its own `Equals`. Types of another
project work the same, its internal and private members included: that project's DLL carries its data types' code for this (see below), unless
integers there throw when they overflow (`<CheckForOverflowUnderflow>`). Build that project with the same version of Blazor.AutoGen:
what an older one recorded is used where it still means the same, and is a build error where it doesn't. Its code is read with your
project's C#: where the library's `<LangVersion>` is newer and that matters, the build says so.
A `[ClientOnly]` class of a library is translated when the library is built, so it knows that project's types only: give it an object of a class
your app derives from the library's, and the overrides your app adds aren't found there. Put such code in an ordinary static class: that's
translated where it's used, and knows them all.

Your own exceptions carry what they add: properties, methods, and what their constructors do. Events (with `add` and `remove` of your own too),
combined delegates, setters that run code, your own `Equals` and `GetHashCode` in every collection and LINQ method that compares, comparers you write,
classes that enumerate themselves, `[a, .. b]` for one with an `Add`, list patterns on one with a `Count` and an indexer, and static members of interfaces work as in .NET (one that is an `IReadOnlyList<T>`, an `ICollection<T>` or the like of its own is passed as an `IEnumerable<T>`).

**Static state** works, in the `[ClientOnly]` class and in your data types: fields, properties, static constructors, made in the order .NET makes them.
It is the page's own: it starts anew when the page is loaded (an enhanced navigation doesn't load it: statics, timers and listeners go on, until the app is updated), and the server's (or WebAssembly's) static fields of the same name are others, with their own
values. So code that only .NET runs can't hand something to a client-only method through one, and a field that nothing in the
browser sets is a build error. Only what your methods read is made: a field that nothing reads is left out when its initializer can't run in the browser, and doesn't throw where .NET's would.
Classes, records, structs and enums nested in the class work too. A method of .NET's can be passed as it is where
it's simple enough (`words.Where(string.IsNullOrEmpty)`, `texts.Select(int.Parse)`, `items.ForEach(list.Add)`); else write the lambda. A method of your data types can too (`orders.Where(filter.Matches)`).

Your own browser APIs can be added with `[BrowserType]` and `[JsTemplate("...")]`, the way the types above are written.

**Event listeners.** `element.AddEventListener("keydown", Ui.OnKey)` adds one from code, and `RemoveEventListener` with the same
method name removes it, from any method. A lambda can be removed through the variable that holds it
(`Action<Event> h = e => ...;`), in the method that made it. The browser calls listeners and timer callbacks itself, so an
error in one goes to the console, not to `BlazorAutoGen.onError`: give them their own `try`/`catch`.

**Libraries** get plain JavaScript from `JsObject`: a `long` or a `decimal` as a number (rounded, as JavaScript holds it), a
dictionary as an object, a set as an array, a date as its JSON text; what they give is made into the .NET type you ask for.

**What you can't.** What JavaScript has nothing for is a build error at the exact spot (BAG031, BAG032), with the reason, so what
compiles runs:

* **The server.** A client-only method can't use the class that implements a `[Remote]` interface (take the interface: its call goes to the
  server), or a service without a `[Remote]` interface. A script that anyone can read is no place for a database's connection.
* **What needs .NET itself:** `HttpClient` (use `Http` or a `[Remote]` interface), `IJSRuntime`, the server's files, reflection, and framework types not listed above.
* **A constructor that makes another of its own type** (`Left = new Node(depth - 1)` in `Node`'s): build the tree in a method.
* **`==` between two values held as `object`**, which in .NET asks whether they are the same box: use `Equals`. Nor are `GetHashCode` of one,
  collections that look one up (`List<object>.Contains`), a format of one (`string.Format` with an array), JSON *read* as `object`, or an order by one (`OrderBy` with a `Func<Order, object>`: keep a
  function for each column that orders the rows, `rows => rows.OrderBy(o => o.Date)`).
* **`==` between delegates**, and what uses it (`handlers.Remove(f)`; `RemoveAll(x => ReferenceEquals(x, f))` works), whose answer in .NET depends on what the compiler made of a lambda.
* **Waiting for a task without `await`:** `Wait()`, or `Result` of one that hasn't finished, throws a `PlatformNotSupportedException`, as in .NET in the browser:
  its one thread would never get to finish the task.
* **`DateTime.Parse` without a format** takes texts in many forms; `ParseExact` says which (with `DateTimeStyles.None`).
* **A path as an absolute `Uri`:** `Uri.TryCreate("/a/b", UriKind.Absolute, ...)` is false, as on Windows; .NET on Linux takes it for a file's.
  The text of a relative one is as on Windows too (`/a b` for `/a%20b`, which Linux leaves); its `OriginalString` is what you gave everywhere.
* **A currency:** a browser's language doesn't say its currency, so `C` is for the invariant culture; write `$"${price:N2}"`.
  In a format only known when it runs (`price.ToString(format)`), where the build can't tell, `C` throws a `NotSupportedException`.
* **`Path`** has what works on a text (`GetFileName`, `GetExtension`, `GetFileNameWithoutExtension`, `ChangeExtension`, `HasExtension`), with `/` alone between
  folders, as .NET has it in the browser and on Linux: `C:\a\b.txt` is one name.
* **Which empty array it is:** `==` on arrays, or on records that hold one, takes every empty array for the same, as .NET does for `[]`,
  `Array.Empty<T>()` and an empty query's `ToArray()`; in .NET a `new T[0]` or an empty `List<T>`'s `ToArray()` is another.
* **Statements and types:** a class that derives from .NET's `List<T>`, `Dictionary<TKey, TValue>` or another collection (keep one in a field), a `goto` to a label within a `switch` section, the name of an anonymous type, an array used as an array of its base
  type or as an `Array`.
* **Data types** whose property hides another (`new`), or that have two properties of one JSON
  name ignoring case (`URL` and `Url`); and in JSON: a `JsonConverterFactory`, `[JsonExtensionData]`, `[JsonNumberHandling]` and the like, and
  an interface without `[JsonDerivedType]`.

A `[ClientOnly]` method called from .NET runs its C# (so a method that uses no browser type works on both sides); a browser type's
members throw `NotSupportedException` there. Two things the build can't look into: the URL you give `Http`, and the names you pass
to `JsObject`.

A `Js` helper takes strings, chars, bools, numbers (but `decimal`), enums and arrays of them, written as
JavaScript literals (escaped, culture-independent). A public method with another parameter type
gets no helper (BAG033) but other client-only methods can still call it. `Element`, `Event` and `[Remote]` interface parameters aren't
in the helper: the script fills them in.

**How it works.** Nothing a click runs is .NET; the generator turns it into JavaScript at build
time, in four steps:

```
 BUILD                                                      BROWSER
 ──────────────────────────────────────────────────────     ──────────────────────────────────────
 .Client project: [ClientOnly] class Ui                     <script src="_blazor-autogen/client.js?v=…">
   ├─ each method translated to JavaScript, minified        <button onclick='BlazorAutoGen.$run("Ns.Ui","ToggleMenu","menu")'>
   ├─ Ui.Js.ToggleMenu("menu") → that onclick text                │ click
   └─ [ClientScript("Ns.Ui", "<the JavaScript>")] on a type        ▼
 server project:                                            the browser runs it: no SignalR, no circuit,
   ├─ reads the ClientScript attributes of its references   no WebAssembly
   ├─ BlazorAutoGenScripts.Src / .Script (one bundle)
   └─ MapRemoteServices() maps GET _blazor-autogen/client.js
```

1. **Translate.** For each method, the generator reads your code with the compiler's semantic model,
   so every call is resolved exactly. A browser type's member becomes its `[JsTemplate]`
   (`Dom.GetById(id)` is `document.getElementById(id)`); a .NET member with a JavaScript equivalent
   becomes it (`s.Contains(x)` is `s.includes(x)`, `list.Add(x)` is `list.push(x)`); another
   `[ClientOnly]` method is called through the shared `BlazorAutoGen` object; a DTO is an object with
   its JSON names; constants and enum members are written as their values. Anything else is BAG032.
2. **Helpers.** The generated `Ui.Js` class has one method per public method, which returns the
   call as text with the arguments written as JavaScript literals:
   `BlazorAutoGen.$run("Ns.Ui","ToggleMenu","menu","$v1f0c9a3e")`, plus a guard that says what to add when the
   script isn't on the page. The last argument is the class's version (see "When you update the app"). `Element` and `Event` parameters aren't on the helper: the attribute
   passes `this` (the element) and `event`.
3. **Carry the script to the server.** A generator can only add C#, and the class usually lives in
   the `.Client` project while the server serves the page, so each script is stored in the compiled
   assembly as `[ClientScript("Ns.Ui", "...")]` on a type it adds. The server project's generator reads
   those attributes from its references (and its own `[ClientOnly]` classes), joins them into one
   script and emits `BlazorAutoGenScripts`.
4. **Serve and run.** The script is minified when it's generated. `MapRemoteServices()` compresses
   it once at startup (Brotli, or gzip for clients without it) and serves it with an ETag; `Src`
   carries a hash of it, so the versioned URL is cached for good and a new build gets a new URL. Blazor renders
   `onclick="..."` (without `@`) as a plain HTML attribute, so the click never reaches Blazor at all.
   The circuit doesn't re-render what the script changes unless that part of the component
   re-renders for its own reasons: keep client-only changes to elements and attributes the
   component doesn't bind.

**When something fails in the browser.** A method an attribute runs can still fail at runtime: an
element that isn't on the page, a `fetch` that fails, a clipboard the browser refuses. The click
goes through `BlazorAutoGen.$run`, which catches the error, or the failed promise of an `async`
method, and logs `[ClientOnly] Ns.Ui.Copy failed: ...` to the console: never an uncaught error or
an unhandled rejection. To handle errors yourself (show a message, send them to your logging), set
a handler after the script tag; it gets the error and the method's name:

```razor
<script src="@BlazorAutoGenScripts.Src"></script>
<script>BlazorAutoGen.onError = (error, method) => console.warn(`${method}: ${error.message}`);</script>
```

Calls between `[ClientOnly]` methods don't go through it, so a `try`/`catch` in your C# catches
what the methods it calls throw, as in .NET. If the script tag is missing, a click logs what to
add instead of throwing `BlazorAutoGen is not defined`; if the loaded script doesn't have the
method, `$run` says so.

**When you update the app**, browsers get the new script by themselves; there is nothing to clear or to configure.

- The script's address has a hash of its content. A changed script has a new address, so a cached copy of the old one is never
  used for a new page. Any other address (an old page's, or none) is checked with the server each time.
- **A tab that is open during the update** goes on with its page and script, which belong together. When an enhanced
  navigation then brings a page of the new version, its script is loaded too, next to the old one. Each call says which version of its class it
  was made for, so the new page runs the new code, and WebAssembly components in that tab, which are the old app until the page is
  reloaded, still run the old. Static state in the new script starts anew, as when a page is loaded; timers and listeners the old
  one started go on with the old code, and only its code can remove them.
- **Several servers updated one after the other** can answer with a page of one version and a script of the other. A click whose version isn't
  loaded then asks once more for the script. If no server that answers has it, the method runs from the script that is loaded, so while
  both versions are up, a method whose parameters changed can get the old order: keep a visitor on one server (sticky sessions), or give the changed method a new name.
- A CDN in front of the app must take the query string (`?v=...`) as part of the address, as they do unless told otherwise.

This needs the tag in the page's `App.razor` to be `@BlazorAutoGenScripts.Src`, after `blazor.web.js`, not an address written by hand. A tab
opened before the update to the first version with this still has to be reloaded once.

**Size.** The served script is minified: whitespace and comments go (inside a template literal's
`${...}` too), a number loses parentheses it doesn't need, strings, templates' text and regular expressions stay as
they are. The runtime helpers' own names are shortened; those of your classes, methods, properties and variables aren't, so an error in the
console says where it is.
The .NET behaviour above comes from small runtime helpers (culture-aware numbers, checked indexes,
list versions, casing, exception messages), and the script carries only the ones your methods
use, plus the ones those need, and of a helper's class only the members used: an app that only toggles classes gets none of them.

| Script | Minified | gzip | Brotli |
|---|---|---|---|
| One method that toggles a class | 1,713 bytes | 989 | 846 |
| The sample's seven methods (numbers in text, `int.Parse`, `Window.Delay`, `Http.GetJson<int>`) | 5,730 bytes | 2,809 | 2,474 |
| Methods using nearly every helper of numbers and text (the tests' `Parity` class), casing included | 28,430 bytes | 9,909 | 8,990 |

What's left is mostly the methods'
own code and .NET's exception messages, which the script needs to throw as .NET does. The script is downloaded once
and then cached. To read it, use the browser's
pretty-print (`{}` in the Sources panel).

**Content Security Policy.** The attributes are inline event handlers, which a strict CSP blocks
unless it allows them (`'unsafe-hashes'` with their hashes, or `'unsafe-inline'`). The script
itself is a normal same-origin file.

## How it works

The generator runs in both projects and decides what to emit from what the project references:

| Project references | Generated (`internal`, but for the last rows' `Js` helpers and records, which other projects read) |
| --- | --- |
| ASP.NET Core (Blazor Web App server, Web API) | `MapRemoteServices()`, `AddRemoteServices()`, one handler per remote method at `/_remote/{Namespace.IInterface}/{Method}`, with the HTTP method its name or `[Remote]` gives |
| Blazor WebAssembly / `.Client` project | a proxy class per interface and `AddRemoteClients()`, defaulting to the app's base address |
| Blazor Hybrid (MAUI, WPF, WinForms) and other .NET clients with DI | the same proxies; `AddRemoteClients(httpClient)` requires the `HttpClient` factory, since there's no server address to default to |
| Plain class library (shared contracts) | nothing; the projects that reference it generate the code |
| A library project (`OutputType` `Library`, such as a Razor class library) that references DI but never calls `AddRemoteClients()` | nothing; the apps that reference it generate their own proxies |
| Any project with `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>` | nothing, but the BAG diagnostics still run; a `[ClientOnly]` class keeps its `Js` helpers and script (your markup calls them); with public data types that need records (below), one `[ClientDefault]` record saying they aren't recorded |
| Any project with `[ClientOnly]` classes | their `Js` helpers and their translated scripts, as `[ClientScript]` attributes of a type it adds; a server project also serves every script it can see from `MapRemoteServices()` ([Client-only methods](#client-only-methods-clientonly-opt-in)) |
| Any project with data types, but for a server app | `Blazor.AutoGen.Generated.ClientDefaults`, a type that says so, with their property initializers and the constructors that run code, translated, as `[ClientDefault]` attributes, so `[ClientOnly]` methods elsewhere make them and read JSON as .NET does (off with `<BlazorAutoGenRecordClientData>false</BlazorAutoGenRecordClientData>`: then one record saying so, and `[ClientOnly]` code elsewhere that uses the types is BAG032) |
| The same projects | `Blazor.AutoGen.Generated.ClientSources`, a type that carries the C# of their data types and static classes, without comments, compressed, as attributes, for the methods, operators and static fields `[ClientOnly]` methods elsewhere use (off with the same setting) |
| A project that can see a referenced project's generated code (`InternalsVisibleTo`, as test projects often get) and declares no `[Remote]` interfaces of its own | nothing; it uses that project's `AddRemoteServices()`, `MapRemoteServices()` or `AddRemoteClients()` |
| The same, with `[Remote]` interfaces of its own | its own copy, so those get code too, and BAG022 at each of them, since calls to the extensions are then ambiguous |

Interfaces can live in the `.Client` project or in a shared class library that both projects
reference. Parameters are sent as one JSON object in the request body (for GET and DELETE, in the
query string), and the result comes back as JSON. `CancellationToken` parameters are passed through
and not sent.

### Where the generated code lives (and why it isn't in git)

Only what you write is in your repository: the `[Remote]` interface and the server class. The
proxy, the endpoints and the registrations (`Blazor.AutoGen.Client.g.cs` and
`Blazor.AutoGen.Server.g.cs`) are never written to your project. A source generator runs inside
the C# compiler on every build and hands its output to the compiler in memory, so it's compiled
straight into your app's DLL.

That means there's nothing to keep in sync and nothing to commit: change the interface, and the
next build (or the IDE, as you type) regenerates everything.

**Seeing the generated code:**

* **In the IDE:** in Visual Studio, Solution Explorer → your project → **Dependencies** →
  **Analyzers** → **Blazor.AutoGen.Generator** → **RemoteGenerator**. In Rider, **Dependencies** →
  **Source Generators**. You can also press F12 on `AddRemoteClients()` or `MapRemoteServices()`.
  The files are read-only.
* **On disk**, to read or diff it between versions:

  ```powershell
  dotnet build -p:EmitCompilerGeneratedFiles=true
  ```

  The files land under `obj/<Configuration>/<TargetFramework>/generated/Blazor.AutoGen.Generator/`.
  `obj/` is build output, and the standard .NET `.gitignore` already leaves it out.

**Should you commit it?** We recommend not to: the compiler regenerates it on every build, so a
committed copy is only a stale duplicate. If your team wants it in git anyway, for example to see
generated changes in code review, write it to a folder of its own and keep that folder out of the
compilation, or the code is compiled twice and the build fails with duplicate definitions:

```xml
<PropertyGroup>
  <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
  <CompilerGeneratedFilesOutputPath>Generated</CompilerGeneratedFilesOutputPath>
</PropertyGroup>
<ItemGroup>
  <Compile Remove="Generated/**" />
</ItemGroup>
```

## Rules the generator checks

| Id | Severity | Rule |
| --- | --- | --- |
| BAG001 | Error | A remote method returns `Task`, `Task<T>`, `ValueTask`, `ValueTask<T>` or `IAsyncEnumerable<T>` |
| BAG002 | Error | A remote method has no type parameters |
| BAG004 | Error | No `ref`, `out` or `in` parameters |
| BAG005 | Error | A remote interface is not generic |
| BAG006 | Error | A remote interface declares only methods |
| BAG008 | Warning | Parameter and return types can be sent as JSON (not `object`, `dynamic`, tuples, stacks, a `Stream` inside JSON, `IQueryable`, `JObject`/`JArray`), and neither can the public properties of the DTOs they contain, at any depth. Stacks reverse order on every hop. A `Stream` or `IBrowserFile` parameter and a `Task<Stream>` or `Task<RemoteFile>` result are fine: they're sent as files |
| BAG009 | Warning | One implementation per interface in a project that calls `AddRemoteServices()`, otherwise register it yourself |
| BAG010 | Warning | DTOs don't rely on Newtonsoft.Json attributes that have no System.Text.Json counterpart |
| BAG011 | Error | No two remote endpoints share a route and HTTP method (routes compared case-insensitively, as ASP.NET Core does), across projects too |
| BAG012 | Error | No remote endpoint has the same route as a controller action (its own or one it inherits from a base controller) that accepts the same HTTP method, in the server project |
| BAG013 | Error | Routes are paths of literal segments and `{name}` or `{name:constraint}` parameters: no optional, default or catch-all parameters, leftover `[tokens]`, `?`, `#`, `"`, `\`, spaces, or empty, `.` or `..` segments |
| BAG014 | Info | Your controllers follow a route pattern and remote endpoints don't: suggests the exact `RemoteConvention` line |
| BAG015 | Warning | A DTO uses `[JsonExtensionData] JsonObject`, which System.Text.Json 8, 9 and 10 write as invalid JSON (fixed in .NET 11); use `Dictionary<string, JsonElement>` |
| BAG016 | Error | GET and DELETE parameters are simple values (strings, numbers, bool, char, enums, `Guid`, dates and times, nullable or in an array or list), since they travel in the query string |
| BAG017 | Info | A Get/Find/Delete... method stays POST because a parameter can't go in a query string, or is a collection that could make the URL too long (the name would have made it a GET or DELETE) |
| BAG018 | Error | The project's target framework has the .NET 8 APIs the generated code needs; otherwise no code is generated (set `BlazorAutoGenEnabled` to false to keep only the diagnostics) |
| BAG019 | Error (build) | The build uses the .NET 8 SDK / Visual Studio 17.8 or later, which can load the generator. Reported by the package's MSBuild targets, before compiling |
| BAG020 | Warning | No interface or abstract class without `[JsonDerivedType]` (or a `[JsonConverter]`) is sent, at any depth: System.Text.Json can write one but not read it back |
| BAG021 | Error | Each `{parameter}` of a route names one of the method's parameters, once, and that parameter is a single simple value |
| BAG022 | Warning | A project doesn't declare `[Remote]` interfaces while it can also see a referenced project's generated code (`InternalsVisibleTo`): it would generate a second copy, and calls to `AddRemoteServices()`, `MapRemoteServices()` or `AddRemoteClients()` there would be ambiguous (CS0121) |
| BAG023 | Error | A remote interface isn't private, protected or file-local (nor nested in such a type): the generated code must be able to implement and call it |
| BAG024 | Error | No two parameters of a remote method sent in the body or query string differ only in case: JSON names and query keys are matched case-insensitively |
| BAG025 | Error | Every `[Remote(Exclude = true)]` method has a client implementation in the interface's `[RemoteClient]` class, in the project that generates the client; the message gives the signature to add |
| BAG026 | Error | A `[RemoteClient]` class is in the project that generates the client, names a `[Remote]` interface and is `internal`, `partial`, not `file`-local, not nested, generic, static or abstract, and the only one for that interface, doesn't write a method the generator writes (publicly or not), matches the interface's return types, and doesn't declare a constructor, a `HttpClient` or `Services` member, or derive from a class without a parameterless constructor; `Exclude` is on methods, not on an interface |
| BAG027 | Error | A remote interface doesn't inherit one method (same name and parameters) from two unrelated interfaces: a call to it would be ambiguous. Re-declare it on the remote interface with `new` |
| BAG028 | Error | A remote interface member the generated code can't implement or send: a ref struct (`Span<T>`) or pointer parameter, an inherited `IDisposable`/`IAsyncDisposable` (disposing a DI scope would call the server; implement it on the class), a `new` method that hides one with another return type or drops its `[Authorize]`, a non-public or by-reference (`ref Task`) member. |
| BAG029 | Warning | `[Remote]` on a method of a class or struct, where it has no effect: it belongs on an interface or an interface method |
| BAG030 | Error | A `[RemoteException]` type the client can't create again: it must derive from `Exception`, be public (and so must any type it is nested in), not be abstract or generic, have a public constructor that takes only the message (`string`) and sets any `required` members, and have a `StatusCode` from 400 to 599 |
| BAG031 | Error | A `[ClientOnly]` class is a non-nested, non-generic `static partial class` without a member named `Js` |
| BAG032 | Error | Code in a `[ClientOnly]` method has a JavaScript translation: the message names the expression and why it can't run in the browser |
| BAG033 | Warning | A public or internal `[ClientOnly]` method whose parameters can't all be written in an HTML attribute gets no `Js` helper |
| BAG034 | Warning | A server project that has `[ClientOnly]` scripts calls `MapRemoteServices()`, which serves them (a library or a test project doesn't have to) |
| BAG035 | Warning | A data type `[ClientOnly]` code makes, reads or sends comes from a project or package that uses Blazor.AutoGen, so its initializers are known |

BAG003 ("no overloads") was retired: overloads now get their own routes. BAG007 ("no inherited
interfaces") was retired in 1.0.0-rc.2: inherited methods are remote too (see
[Inherited interfaces](#inherited-interfaces)).

Diagnostics point at your source, so `#pragma warning disable BAG010` and `.editorconfig`
severity settings both work.

## Limitations

* Data crosses the wire as JSON. Return DTOs, not EF entities with cycles. With reflection-based
  System.Text.Json turned off (NativeAOT), every parameter and result type must be in your
  source-generated context.
* Interactive Auto fetches again after prerendering. Use .NET 10 `[PersistentState]` in the
  component, as in the sample.
* On the server, a circuit keeps scoped services alive for its whole lifetime. Prefer
  `IDbContextFactory<T>` over injecting a `DbContext` directly.
* Route parameters are single required values: no optional, default or catch-all parameters, and
  no `/` inside a value. Other GET and DELETE parameters travel in the query string and must be
  simple values (BAG016); keep it under Kestrel's 8 KB request line.
* Controller conflicts (BAG012) are checked for attribute-routed controllers in the server
  project. Conventionally routed controllers, minimal APIs you map yourself, and endpoints from
  other assemblies aren't checked; ASP.NET Core reports those collisions at request time.
* Streaming is one way, server to client: an `IAsyncEnumerable<T>` parameter isn't streamed (it is
  sent as one JSON array).
* Class-first authoring (`[Remote]` on a class instead of an interface) isn't supported.
* `[ClientOnly]` methods run as JavaScript, so only the subset of C# listed under
  [Client-only methods](#client-only-methods-clientonly-opt-in) is allowed, and they can't be called from
  .NET code through `IJSRuntime` yet. A standalone WebAssembly app or a Blazor Hybrid app has no
  server to serve their script.
* A remote interface or method can't be generic itself (BAG005, BAG002): an endpoint has one
  route and one set of types, and the client can't send a type argument. Inherit a closed generic
  interface instead (`IProductRepository : IRepository<Product>`).

## Performance

Measured with [`benchmarks/`](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/benchmarks/Blazor.AutoGen.Benchmarks) (BenchmarkDotNet,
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
| Hand-written minimal API endpoint + `HttpClient`, int | 76.1 µs | 6.2 KB |
| Generated endpoint + proxy, int | 77.2 µs | 6.3 KB |
| Hand-written, record | 77.5 µs | 6.5 KB |
| Generated, record | 80.1 µs | 6.7 KB |
| Generated, int, with 2 filters | 79.5 µs | 7.7 KB |
| In-process call (server rendering) | 0.0006 µs | 0 |

Measured on 0.1.0-preview.13, hand-written and generated in the same run. Generated calls are within
1–3% of hand-written code in time (about the run's spread of ±4 µs) and 2–4% in allocations. Without
filters they take a fast path that does the same work as hand-written code. The benchmarks also
run over the in-memory `TestServer`. Don't use those numbers to compare: some cases there take twice as long
because of thread scheduling inside `TestServer`, even though CPU profiles show the same work
(see the comments in `RuntimeBenchmarks.cs`).

**Why the generated types are sealed classes, not structs.** The proxy, the request classes,
`RemoteHttp` and the per-method descriptors are all `sealed` classes. Structs wouldn't make calls
faster:

* `JsonContent.Create<T>` stores the request as `object`, so a struct request would be boxed onto
  the heap anyway, which is the allocation a struct is meant to avoid.
* Generic code such as `CallAsync<TRequest, TResult>` is compiled once for all reference types but
  once per struct type, so struct requests would grow the WebAssembly download with every method.
* The request object is about 30 bytes of the 6.3 KB a call allocates, and a call takes about
  80 µs, mostly network and JSON. Removing it would change the result by well under 1%.
* The descriptors are created once and kept in `static readonly` fields; as structs they could be
  copied on every call.

`sealed` itself changes little here: components call the proxy through its interface, which is
dispatched the same way either way. What's left between generated and hand-written calls (1–3%) is
the work for filters and error handling, not how the types are declared.

```powershell
dotnet run -c Release --project benchmarks/Blazor.AutoGen.Benchmarks -- --filter *
```

Add `--inprocess` for a quicker but noisier run.

**Download size** (what the browser downloads for the WebAssembly app). The sample's `.Client`
project (11 remote methods in 2 services, 4 pages) was published in Release three times: with the
generated proxies, and with `Blazor.AutoGen` removed and hand-written `HttpClient` clients making
the same calls, in two styles:

* **Minimal:** one-line methods that route every call through a few shared helpers. About the
  smallest client you'd write by hand.
* **Typical:** one `async` method per call, each with its own `HttpRequestMessage`, status check and
  error message, and a request DTO per body method. The style many teams write.

Every file in `_framework` was compared, then the same with 100 more methods added to all three
apps (a mix of get by id, search, create, update and delete). Generated minus hand-written:

| Remote methods | vs minimal (Brotli) | vs typical (Brotli) | vs minimal (uncompressed) | vs typical (uncompressed) |
| ---: | ---: | ---: | ---: | ---: |
| 11 | +9.5 KB (+0.31%) | +10.7 KB (+0.35%) | +16.9 KB (+0.17%) | +17.9 KB (+0.18%) |
| 111 | +15.7 KB (+0.52%) | **−0.5 KB (−0.02%)** | +58.4 KB (+0.58%) | **−84.0 KB (−0.83%)** |

Brotli is what servers send; uncompressed is what the browser holds after unpacking. Per method
after Brotli, the generated code costs about **80 bytes**, the minimal style about 20 and the typical
style about **185**: every `async` method compiles to its own state machine class. The generated code
has a fixed cost of about 9 KB (`Blazor.AutoGen.wasm` is 2.7 KB of it: the attributes and filter
types), so it's a little bigger than either style in a small app and **smaller than the typical style
from about 105 methods on**. The minimal style stays smaller, by about 60 bytes per method, but has
none of the filter pipeline, typed request classes, exact query formatting or reflection-free JSON
metadata the generated proxy carries.

How it changed:

* **After 0.1.0-preview.13** (111 methods: +11.4 KB → +15.7 KB vs minimal): each request type now
  carries its own System.Text.Json metadata, so the client needs no reflection (NativeAOT); that is
  about 21 bytes per method. The helpers for streaming, downloads, uploads and route parameters are
  generated only when a method uses them, so apps without those features don't download them.

* **0.1.0-preview.8** (11 methods: 11.7 KB → 7.1 KB): the package targets `net8.0` as well as
  `netstandard2.0`, so .NET 8+ apps no longer download the `netstandard.wasm` facade; the library is
  marked trimmable; and the proxies share one helper for the filter path instead of an `async`
  method each, since every `async` method compiles to a separate state machine class.
* **0.1.0-preview.10** (311 methods: 28.1 KB → 17.9 KB, 250 KB → 110 KB uncompressed): each method
  gets one descriptor holding its route, HTTP method, names and filter builder, instead of three
  fields, a cached lambda and ten arguments at every call; proxy methods are plain public methods,
  so their stored names aren't `Namespace.IInterface.Method`; error messages are put together only
  when a call fails, instead of storing a label per method; and request classes use fields instead
  of auto-properties.

Measure it yourself, for example after changing the emitters:

```powershell
pwsh benchmarks/Size/measure.ps1                     # the sample's 11 methods, all three variants
pwsh benchmarks/Size/measure.ps1 -ExtraMethods 300   # plus 300 more
```

## Sample

[`samples/SampleApp`](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/samples/SampleApp) is the stock `dotnet new blazor -int Auto -au Individual`
template, with the Weather page moved to the `.Client` project and backed by `IWeatherService`, and a
Products page backed by `IProductService` that shows the common ones (the tests cover the rest:
streaming, files, OpenAPI, hand-written client methods):

| Scenario | Where |
| --- | --- |
| HTTP methods from method names (the default) | Weather's `Get...` methods are GETs; `SampleApp.Client/Services/RemoteSetup.cs` shows how to turn it off |
| GET with query parameters, including an enum array and an optional string | Products: **Search**, **Details** |
| POST with a DTO body (explicit, since a DTO can't go in a query string) | Products: **Up to 10.00** |
| POST, PUT, PATCH (explicit `Method`, custom route) and DELETE | Products: **Add**, **+1 stock**, **Set**, **Delete** |
| `[Authorize]` on a DELETE endpoint | Products: **Delete** while signed out answers 401 |
| Request validation (on by default) | `NewProduct`'s rules; Products: **Add** with an empty name answers 400 with the error |
| Response compression (`o.CompressResponses = true`) | `SampleApp/Program.cs`; Products: **Load all** comes back Brotli-compressed |
| An `IRemoteCallFilter` | `SampleApp.Client/Services/CallLog.cs` logs each call's HTTP method on the Products page |
| `[ClientOnly]` methods: a panel, a click counter, a theme in `localStorage`, print, copy and `fetch` with no server round trip | `SampleApp.Client/BrowserUi.cs`; the static **Client-only** page, and **Count in the browser only** on Counter |

```powershell
dotnet run --project samples/SampleApp --launch-profile http
```

The sign-in database (`Data/app.db`) is created on first run and isn't in git, so accounts you
register stay on your machine. Open `/weather` or `/products`. Each page shows whether it's rendered by Server or WebAssembly
(the first visit uses Server while WebAssembly downloads, so reload once). Use the buttons and watch
the browser's network tab, or the call log at the bottom of the Products page.

## Requirements

* Tested on .NET 8, 9 and 10: CI runs the whole test suite on each, and publishes and runs a
  NativeAOT client on .NET 10.
* Projects that generate code (the server and the `.Client` project) must target .NET 8 or later;
  anything older gets BAG018 instead of code.
* The package has a `net8.0` build, which .NET 8, 9 and 10 apps use, and a `netstandard2.0` build,
  so a contracts library for older targets can declare `[Remote]` interfaces. If such a library also
  references DI and `System.Net.Http.Json`, set `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>`
  in it.
* The generator needs Roslyn 4.8: the .NET 8 SDK or Visual Studio 17.8 and later. Older tooling
  gets BAG019 instead of a missing `AddRemoteServices()`.

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/CONTRIBUTING.md).

## License

[MIT](https://github.com/arthastheking113/Blazor.AutoGen/blob/main/LICENSE)
