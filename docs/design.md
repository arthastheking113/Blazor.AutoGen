# Design

How InteractiveAutoCodeGen works, why it's built this way, and what was learned while building it.
The README covers how to use it; this document is for contributors and curious users.

**Contents:**
1. [The problem](#1-the-problem)
2. [Repository layout](#2-repository-layout)
3. [How a call flows](#3-how-a-call-flows)
4. [The generator pipeline](#4-the-generator-pipeline): [which code a project gets](#which-code-a-project-gets)
5. [Generated code](#5-generated-code): [client](#client-interactiveautocodegenclientgcs) ·
   [server](#server-interactiveautocodegenservergcs)
6. [Decisions and why](#6-decisions-and-why)
7. [Investigations and findings](#7-investigations-and-findings):
   [generator performance](#performance-work-on-the-generator) ·
   [generated-code performance](#performance-of-the-generated-code)
8. [Verification that was done](#8-verification-that-was-done)
9. [Not done yet](#9-not-done-yet)

## 1. The problem

In Blazor's Interactive Auto render mode, a component runs first on the server (prerendering, then
an Interactive Server circuit) and later in the browser on WebAssembly. In the browser it can't
reach the database, so every data service needs five hand-written pieces:

1. an interface,
2. a server implementation,
3. a client implementation that calls an API with `HttpClient`,
4. a minimal API endpoint (or controller) that forwards to the server implementation,
5. two DI registrations, one per `Program.cs`.

Pieces 3 to 5 are boilerplate that must be kept in sync by hand. The Blazor team tracks this as
[dotnet/aspnetcore#60312](https://github.com/dotnet/aspnetcore/issues/60312) (open, backlog). The
only official idea so far is multi-targeting with `#if`, and nothing shipped in .NET 10 or 11.
Lee Conlin's [Blazor going into 2027](https://leeconlin.co.uk/post/blazor-going-into-2027/)
describes the cost in practice. Its wishlist includes "generated endpoints and client services,
so a service is written once" and permissions that reach the client without custom code.

**Goal:** the developer writes the interface and the server implementation only. Adoption is
opt-in, per interface or per method, and takes minutes in an existing app.

## 2. Repository layout

```
src/InteractiveAutoCodeGen/              runtime library (netstandard2.0): [Remote], [RemoteConvention],
                                         IRemoteCallFilter, RemoteCallContext. This project is the NuGet
                                         package and packs the generator into analyzers/dotnet/cs.
src/InteractiveAutoCodeGen.Generator/    incremental source generator (netstandard2.0, Roslyn 4.8.0)
  RemoteGenerator.cs                     pipeline, model building, project-wide diagnostics
  Routes.cs                              route naming, conventions, validation, suggestions
  Controllers.cs                         reads MVC controller attribute routes
  ClientEmitter.cs / ServerEmitter.cs    generated code
  Model.cs                               equatable pipeline model
  Diagnostics.cs                         IACG001-IACG015
samples/SampleApp, SampleApp.Client      stock Interactive Auto + Individual auth template using the generator
tests/TestContracts                      plain contracts library (must generate nothing; has a RemoteConvention)
tests/TestClient                         plays the .Client project: interfaces + generated proxies
tests/InteractiveAutoCodeGen.Tests       plays the server: implementations + endpoints + all tests
benchmarks/InteractiveAutoCodeGen.Benchmarks   generator and per-call benchmarks
```

**Packaging:** one package, `InteractiveAutoCodeGen`. It contains
`lib/netstandard2.0/InteractiveAutoCodeGen.dll` (the attributes and filter types) and
`analyzers/dotnet/cs/InteractiveAutoCodeGen.Generator.dll`. There's no other runtime dependency:
everything else is generated code. Inside the repo, projects reference the generator with
`OutputItemType="Analyzer" ReferenceOutputAssembly="false"`.

## 3. How a call flows

```
 Component  ──inject IWeatherService──┐
                                      │
   on the server (prerender / circuit)│              in WebAssembly
   ───────────────────────────────────┤──────────────────────────────────────────────
   DI → WeatherService (the real one) │  DI → generated WeatherService proxy
   no HTTP                            │    → IRemoteCallFilter pipeline
                                      │    → HttpClient POST {route}  (JSON body)
                                      │         ↓
                                      │  generated endpoint (minimal API, RequestDelegate)
                                      │    → auth middleware (endpoint metadata)
                                      │    → read JSON, set AuthenticationStateProvider user
                                      │    → DI → WeatherService → JSON result
```

The component code is identical on both paths; only DI differs.

## 4. The generator pipeline

One `IIncrementalGenerator` (`RemoteGenerator`). Each step and its tracking name:

| Step | Source | What it produces | Cost on a keystroke |
| --- | --- | --- | --- |
| `capabilities` | `CompilationProvider` | `IsServer`, `IsClient`, `HasServerBaseUri` (a NavigationManager that isn't Blazor Hybrid's WebView), `HasAuthenticationState` and `HasDisableCookieRedirect`, found by type lookup | tiny, equatable |
| `LocalInterfaces`, `LocalMethodInterfaces` | `ForAttributeWithMetadataName` on interfaces and on interface methods | raw `InterfaceModel` per interface (with diagnostics) | **re-runs for every interface on every edit** (Roslyn behaviour, measured), so `Build()` must be cheap |
| `ReferencedInterfaces` | `CompilationProvider` | models for `[Remote]` interfaces in referenced assemblies that reference `InteractiveAutoCodeGen` | walks only those assemblies |
| `Interfaces` | merge + `Routes.Finish` | final models: keys, routes, route diagnostics | skipped when the raw models are unchanged |
| `Classes` | `CreateSyntaxProvider` over classes with a base list, attributes or a `*Controller` name | `ClassInfo` holding implementations of remote interfaces and MVC controller routes | per changed tree |
| diagnostics output | interfaces + classes + capabilities, joined with `CompilationProvider` | duplicate routes, controller conflicts, IACG009, IACG014; maps locations to real syntax trees | re-runs, but only reports |
| `EmitInput` → emit | interfaces + classes + capabilities, **with locations stripped** | `Server.g.cs` or `Client.g.cs` | cached: moving code around never regenerates |

The model holds only strings, value types and `EquatableArray<T>` (a hand-written wrapper with
sequence equality), never symbols or syntax nodes, so Roslyn can cache every step. Tests assert
that `EmitInput` stays cached after an unrelated edit and after a method-body edit.

### Which code a project gets

| The compilation resolves | Generated (all `internal`) |
| --- | --- |
| `IEndpointRouteBuilder` + `HttpRequestJsonExtensions` (ASP.NET Core) | `AddRemoteServices`, `MapRemoteServices`, one handler per remote method |
| otherwise `IServiceCollection` + `ServiceCollectionDescriptorExtensions` + `HttpClientJsonExtensions` | proxies, `RemoteHttp`, `AddRemoteClients` |
| neither | nothing |

Everything generated is `internal`. Earlier designs emitted public extension methods per
project. Two projects that both generate `AddRemoteClients` would then give callers CS0121
(ambiguous call), and a contracts library without DI couldn't compile the proxies at all.

## 5. Generated code

### Client (`InteractiveAutoCodeGen.Client.g.cs`)

- **`RemoteHttp`** (one per DI scope; in WebAssembly the app is one scope), holding the
  `HttpClient`, JSON options, filters and services.
  - `CallAsync<TRequest, TResult>` is the fast path, used when no filter is registered. It does
    exactly what hand-written code does: one message, `JsonContent` of the typed request, a typed
    `ReadFromJsonAsync<TResult>`.
  - `InvokeAsync` (with filters) builds a per-call `RemoteCallContext` and a template `HttpRequestMessage`, wraps
    the filters around the send in registration order, and runs the pipeline.
  - `SendAsync` copies the template into a **new** message on every send (headers and options are
    copied only if there are any), adds `JsonContent` built from the current arguments, sends,
    throws `HttpRequestException(StatusCode)` on failure, and reads the result with
    `ReadFromJsonAsync(Type)`.
- **One proxy class per interface**, with each method an explicit interface implementation.
  - A remote method is a non-async expression: `HasFilters ? M_Filtered(...) : CallAsync(...)`, with the route
    `Uri` parsed once into a static field.
  - On the filter path, arguments are boxed into `object?[]`. A static lambda turns that array into the
    method's private request class (property names are the parameter names), so filters can
    rewrite arguments before serialization.
  - Non-remote methods throw `NotSupportedException`.
- **`AddRemoteClients(httpClient, configureJson)`** creates one `JsonSerializerOptions` for the
  app, applies `configureJson`, and registers `RemoteHttp` and the proxies with `TryAddScoped`.
  - **WebAssembly:** `httpClient` is optional and defaults to
    `new HttpClient { BaseAddress = NavigationManager.BaseUri }`.
  - **Blazor Hybrid (MAUI, WPF, WinForms) and plain DI clients:** `httpClient` is a required
    parameter, so leaving it out is a compile error (CS7036). A hybrid app has a
    `NavigationManager`, but inside the WebView its `BaseUri` is `https://0.0.0.0/`, so a default
    would send every call nowhere. Hybrid is detected by
    `Microsoft.AspNetCore.Components.WebView.WebViewManager`, which all three hosts reference.

### Server (`InteractiveAutoCodeGen.Server.g.cs`)

- **`AddRemoteServices(configureJson)`** registers the wire JSON options as a singleton, and
  `TryAddScoped<IFoo, Foo>` for each implementation found in the project. An interface with
  several implementations is skipped and gets IACG009.
- **`MapRemoteServices()`** creates `MapGroup("")`, calls `ExcludeFromDescription()` and, on .NET 10+,
  `DisableCookieRedirect()`. It then maps `MapPost(route, (RequestDelegate)handler)` for each
  remote method with `.WithMetadata(...)`, and returns the group.
- **Each handler:**
  1. Answers 415 unless the request is JSON, and 400 for malformed or `null` JSON.
  2. Sets the request's user on `IHostEnvironmentAuthenticationStateProvider`, if the app's
     `AuthenticationStateProvider` is one.
  3. Resolves the **interface** from DI, so your own registrations and decorators win.
  4. Calls the method and writes the result as JSON, or answers 204 for methods without one.
- **Metadata** comes from reflection at startup, so attribute subclasses and properties
  (`Roles`, `Policy`, `AuthenticationSchemes`) are preserved exactly. The sources:
  - the interface,
  - the interface method (found by name **and parameter types**, so overloads get their own),
  - the implementation class,
  - the implementation method, found through `GetInterfaceMap`.

## 6. Decisions and why

1. **Interface-first authoring.** You chose this over a class-first design, where the generator
   would derive the interface. The interface lives where both sides can see it, it's fully
   type-checked, and existing Auto apps usually have one already.
2. **`RequestDelegate` endpoints, not `[FromBody]` lambdas.** ASP.NET Core's Request Delegate
   Generator can't see other generators' output, so delegate-based endpoints would fall back to
   runtime reflection anyway. A `RequestDelegate` also lets the handler set the user *before*
   resolving the service.
3. **The user reaches services through `AuthenticationStateProvider`.** This is the API Blazor code
   already uses, so a service is the same code in-process and over HTTP; no `ICurrentUser`
   wrapper is needed. Verified with the template's `IdentityRevalidatingAuthenticationStateProvider`,
   with no errors logged.
4. **Authorization from implementation attributes too.** C# doesn't allow `[Authorize]` on an
   interface (`AttributeTargets` is class and method only); a test caught this. The implementation
   class is where controllers put it, so the generator reads it there.
5. **Signed-out calls get 401, not a redirect.** Without `DisableCookieRedirect`, cookie auth sends
   API callers a 302 to the login page, and the client then fails parsing HTML. With it, ASP.NET
   answers **401 plus a `Location` header**, which is its standard response to API and AJAX
   callers. A test initially treated that header as a bug.
6. **The wire JSON is separate from the app's JSON.** Endpoints first used the app's
   `ConfigureHttpJsonOptions`. A server-only setting (for example enums as strings) then silently
   broke WebAssembly clients. Now both sides use web defaults plus the same `configureJson` method.
   A mismatch fails with 400.
7. **The convention lives with the interfaces, and the server suggests it.** "Match the controller
   routes automatically" can't be fully automatic. The client computes the URL and never sees the
   server's controllers, so the convention must be declared in the project both compile against.
   The server reads the controllers and suggests the exact line (IACG014).
8. **Overloads get suffixed routes instead of a build error.** Appending parameter names is
   deterministic and readable. Overloads that still collide, such as same names with different
   types, are caught by the duplicate check (IACG011), which tells you to name one.
9. **Diagnostics have their own output.** Diagnostics reported from the emit step can only use
   file-path locations (`Location.Create(path, …)`), which `#pragma` can't suppress. Joining a
   separate output with the compilation gives real tree locations, without making code emission
   depend on the compilation.
10. **One package, no runtime helper library.** The filter types need a home both sides can
    reference, so they live in the attributes assembly. Everything else is generated, so there's no
    version skew between a runtime library and the generator.

## 7. Investigations and findings

What came up while building, in order, and what was done about it:

| Finding | What it meant | Outcome |
| --- | --- | --- |
| The starting project was the Interactive **Server** template (no `.Client`) | Nothing to build Auto support on | Deleted; recreated with `dotnet new blazor -int Auto -au Individual` under `samples/` |
| Analyzers don't flow through `ProjectReference` (every nuspec dependency excludes Analyzers) | The server project needs its own package reference | Documented in Quick start |
| The Auto template's `.Client` registers no `HttpClient` | Proxies would fail once WebAssembly took over | `AddRemoteClients` creates one from `NavigationManager.BaseUri` |
| In a MAUI Blazor Hybrid app, `NavigationManager.BaseUri` is the WebView's `https://0.0.0.0/` | The default `HttpClient` would have called no server, and the failure would only show at runtime | Hybrid projects (and plain DI clients) must pass `httpClient`, enforced at compile time; checked with a real `maui-blazor-web` app |
| `[Authorize]` can't be applied to interfaces | The planned interface-level authorization was impossible | Read implementation attributes (decision 4) |
| Cookie auth returned 401 **with** a `Location` header | Correct ASP.NET behaviour for API callers | The test asserts the status only |
| The template's revalidating auth provider is used with `SetAuthenticationState` per request | A possible timer leak was a concern | No errors in real-app runs. Disposal with the request scope is expected, but wasn't verified from ASP.NET Core source |
| Tuples serialize as `{}` with System.Text.Json defaults | Silent data loss | IACG008 covers tuples |
| App-wide JSON settings changed the wire format on one side only | Silent breakage | Wire JSON isolated (decision 6) |
| DTOs readable only by Newtonsoft work in-process but fail over HTTP | They break after the switch to WebAssembly | IACG010, plus a runtime test that shows the failure |
| `HttpMethodAttribute` is in `Microsoft.AspNetCore.Mvc.Routing`, not `...Mvc` | Verb attributes weren't recognized | Fixed; covered by IACG012 tests |
| MVC has its own `[Remote]` (remote validation) | `[Remote]` is ambiguous (CS0104) in files that import both namespaces | Documented alias; tested; test helper now fails on test-source compile errors |
| *Ported aspnetcore tests:* an unknown charset passes `HasJsonContentType`, then `ReadFromJsonAsync` throws `InvalidOperationException` | The caller got a **500** | The endpoint checks the charset first and answers 415 |
| *Ported aspnetcore tests:* ASP.NET Core writes non-ASCII text unescaped (`UnsafeRelaxedJsonEscaping`) | Our endpoints escaped it as `\uXXXX`: valid JSON, but different from the framework | The wire options now use the same encoder |
| *Ported STJ tests:* `[JsonExtensionData] JsonObject` writes `{"Id":1,{"nested":true}}` on .NET 10.0.15, even as a root value | Invalid JSON: the server rejects the request. Reproduced in a standalone program; correct on .NET 11.0.0 | IACG015 warning, suggesting `Dictionary<string, JsonElement>`; the test pins the .NET 10 behaviour and flips on 11 |
| *Ported STJ tests:* a stack is written top-first and read back by pushing in that order | The server receives every stack reversed; an echo looks fine because it reverses twice | IACG008 covers `Stack<T>`, `ImmutableStack<T>` and `ConcurrentStack<T>`, at top level and as DTO properties |
| *Ported STJ tests:* web defaults read `"NaN"` from a quoted number, but writing NaN needs `AllowNamedFloatingPointLiterals` | A request is accepted and the response fails (500) | Documented; pass the same `AllowNamedFloatingPointLiterals` setting to both sides |
| *Ported STJ tests:* `default(ImmutableArray<T>)` can't be serialized | A DTO with an unset `ImmutableArray` fails when it's written | Documented in the test |
| The sample app (stock template) calls `UseStatusCodePagesWithReExecute("/not-found")` | Every empty error response from a remote endpoint (415, 400, 500) was re-run through the not-found Razor page and became 400 + HTML. In-memory tests without that middleware couldn't see it | The route group gets `SkipStatusCodePagesAttribute` (`ISkipStatusCodePagesMetadata`); a regression test adds the middleware |
| A test stub ignored its cancellation token, and `HttpClient.Timeout` waits for the handler | The test hung (a test bug, not a library bug) | Stub fixed. Real handlers honour the token |

### Performance work on the generator

The model-building step runs for every remote interface on every keystroke, so its cost was
measured with BenchmarkDotNet after each change. These are per-keystroke times for 100 interfaces
with 10 methods each:

| Change | Before | After | Fix |
| --- | ---: | ---: | --- |
| First version | 24 ms | — | Measured: Roslyn re-runs the `ForAttributeWithMetadataName` transform for all interfaces even on unrelated edits |
| Name comparisons instead of `ToDisplayString()`; per-interface caches | 24 ms | 2.7 ms | Symbol-name checks (`Is(type, "Task", "System", "Threading", "Tasks")`) |
| IACG010 scanned each DTO's members once per method | 4.6 ms | 2.9 ms | Per-interface cache of wire checks |
| Route computation added to model building | 4.3 ms | 3.0 ms | Moved to the cached `Interfaces` step (`Routes.Finish`); route locations skip `GetLineSpan()` |
| Optimization pass, profiled with `dotnet-trace` | 3.24 ms | 1.7 ms | See below |

The optimization pass, each step measured before it was kept (100 interfaces, ms per keystroke):

| Step | Result | Kept? |
| --- | --- | --- |
| `EquatableArray<T>`: equality and hashing over `ReadOnlySpan<T>` instead of LINQ `SequenceEqual` and boxed enumerators (Roslyn compares every model on every keystroke); no-copy constructor for fresh arrays | 3.24 → ~2.67, together with the next row | yes |
| `Build()`: plain loops over `ImmutableArray`, pre-sized arrays, enum switch instead of `RefKind.ToString()` | (with the row above) | yes |
| Bypass the per-interface type caches entirely, as an experiment | 2.67 → 6.0 | no: caches matter |
| Per-symbol `ConditionalWeakTable` caches shared by all interfaces of a compilation, replacing per-interface dictionaries keyed by `SymbolEqualityComparer` | 2.67 → 2.14 | yes |
| The class scan uses the shared caches and skips `GetLineSpan()` | 2.14 → 2.08 | yes |
| Capability detection from referenced assembly names instead of `GetTypeByMetadataName` | 2.08 → 2.02 (noise) | **reverted**: the cost moves into Roslyn's lazy binding, and name checks are less exact |
| Hand-built `global::Ns.Name` instead of `ToDisplayString` in the class scan | no measurable gain | **reverted** |

The steps above were timed with quick in-process runs, which is why they start at 3.24 ms. The full
out-of-process BenchmarkDotNet run measured 3.1 ms and 1,707 KB allocated before the pass, and
1.7 ms and 797 KB after it.

`CollectionsMarshal` isn't available to a netstandard2.0 analyzer. `stackalloc` and `unsafe` had
no hot spot to work on: what's left is Roslyn's own symbol and binding APIs.

An empty attribute-driven generator costs 0.15 ms on the same keystroke. In the sample app's
real build, the generator takes 12 ms (client) and 47 ms (server), less than the Razor generator in
the same projects.

### Performance of the generated code

- **The first runtime numbers were misleading.** In-process BenchmarkDotNet over the in-memory
  `TestServer` showed some generated calls at twice the cost of hand-written ones.
- **Ruling out the generated code:**
  - Out-of-process runs reproduced the gap.
  - A bisection showed the generated send path itself matched hand-written code (~32 µs).
  - `dotnet-trace` CPU profiles of a "slow" and a "fast" case were identical.
  - Timing the same calls in a plain loop showed equal cost.
- **Real Kestrel on loopback** settled it: generated calls are within 1–4% of hand-written ones.
- **Optimization pass on the client:**
  - When no `IRemoteCallFilter` is registered (the common case), proxies take a fast path: a typed request object,
    one `HttpRequestMessage` and a typed `ReadFromJsonAsync<T>`. That's the same work as hand-written code, with no
    argument boxing, filter context or template message.
  - Route `Uri`s are parsed once into static fields.
  - Proxy methods aren't `async`: they return the fast path's task, so there's one state machine less per call.
  - `RemoteCallContext.Items` is created on first use.
- **On the server:** the charset check skips re-parsing the two content types the client actually sends.
- **Result over Kestrel:** allocations per call went from 7,450 to 6,506 B (int) and from 7,746 to 6,954 B (record),
  against 6,353 and 6,684 B hand-written. Time is within noise of hand-written.
- **Conclusion:** the gap comes from thread scheduling inside `TestServer`. That's an inference;
  it wasn't proven directly. The README compares Kestrel numbers only.
- The bisection did find one real saving: skipping the header and option copy when the template
  has none.
- **Benchmark setup:** the project moved to BenchmarkDotNet 0.15.2 (0.14 doesn't fully support
  .NET 10), and runs out-of-process by default.

## 8. Verification that was done

- **Tests:** 303 automated tests (140 ported from the dotnet repos), all passing; the suite was run repeatedly to check for flakiness.
  See [testing-and-benchmarks.md](testing-and-benchmarks.md).
- **Build:** Release build of all 8 projects with warnings as errors: 0 warnings, 0 errors. A clean
  build takes about 30 s, mostly the WebAssembly sample.
- **Package:** `dotnet pack` output checked to contain `lib/netstandard2.0` and
  `analyzers/dotnet/cs`, with no package dependencies.
- **Sample app in a browser,** using the built-in browser pane:
  - The first visit renders on the Server with no `/_remote` request, thanks to `[PersistentState]`.
  - After WebAssembly takes over, Reload sends `POST /_remote/.../GetForecastAsync` (200).
  - Signed out, the `[Authorize]` method returns 401. Signed in with a throwaway Identity account,
    it returns the user's email.
  - This was re-checked after the filter pipeline and route changes. The sample database was
    restored afterwards so no test account is committed.
- **MAUI Blazor Hybrid,** with a throwaway `dotnet new maui-blazor-web` app on .NET 11 that uses
  the locally packed package (not committed):
  - The `[Remote]` interface is in the Shared library and the implementation in the web server;
    the WebAssembly client and the MAUI app get proxies.
  - The web server and the MAUI app build for Windows and Android.
  - Running the MAUI Windows app, its page sent `POST /_remote/.../HelloAsync` to the web server
    and got 200.
  - Leaving out `httpClient` in `MauiProgram.cs` fails the build with CS7036.

## 9. Not done yet

- Every endpoint is a POST; routes can't contain `{parameters}`.
- Streaming, file upload and download, and class-first authoring aren't supported.
- Blazor Hybrid: iOS and Mac Catalyst builds weren't run (they need a Mac), and trimmed Release
  builds aren't tested. NativeAOT isn't supported (reflection-based System.Text.Json).
- Server-side filters for remote endpoints: use ASP.NET Core middleware, or decorate services in
  DI.
- Controller conflicts aren't checked for conventionally routed controllers, minimal APIs you map
  yourself, or other assemblies.
- .NET 8 and 9 aren't in CI.
- Apps that turn off reflection-based System.Text.Json aren't supported.
- Publishing: analyzer release tracking, the NuGet publish workflow and the package repository
  URL aren't set up.
- The repository has no commits and no GitHub remote yet.
