# Design

How Blazor.AutoGen works, why it's built this way, and what was learned while building it.
The README covers how to use it; this document is for contributors and curious users.

**Contents:**
1. [The problem](#1-the-problem)
2. [Repository layout](#2-repository-layout)
3. [How a call flows](#3-how-a-call-flows)
4. [The generator pipeline](#4-the-generator-pipeline): [which code a project gets](#which-code-a-project-gets)
5. [Generated code](#5-generated-code): [client](#client-blazorautogenclientgcs) ·
   [server](#server-blazorautogenservergcs)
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
src/Blazor.AutoGen/              runtime library (net8.0, netstandard2.0): [Remote], [RemoteConvention],
                                         IRemoteCallFilter, RemoteCallContext, [ClientOnly]. This project is the NuGet
                                         package and packs the generator into analyzers/dotnet/cs.
  Browser/                               the browser API [ClientOnly] methods use (Dom, Element, Http...):
                                         members annotated with [JsTemplate], bodies that throw
src/Blazor.AutoGen.Generator/    incremental source generator (netstandard2.0, Roslyn 4.8.0)
  RemoteGenerator.cs                     pipeline, model building, project-wide diagnostics
  Routes.cs                              route naming, conventions, validation, suggestions
  Controllers.cs                         reads MVC controller attribute routes
  ClientEmitter.cs / ServerEmitter.cs    generated code
  JsTranslator.cs                        [ClientOnly] method bodies (a C# subset) to JavaScript
  ClientOnly.cs                          [ClientOnly] class checks, Js helpers, the served bundle
  ClientSources.cs, ClientFramework.cs   other projects' C#, and framework types written again in C#, to translate
  JsRegex.cs                             a .NET regular expression as the browser's
  JsonText.cs                            JsonSerializer's text and options
  Model.cs                               equatable pipeline model
  Diagnostics.cs                         BAG001-BAG035
samples/SampleApp, SampleApp.Client      stock Interactive Auto + Individual auth template using the generator
tests/TestContracts                      plain contracts library (must generate nothing; has a RemoteConvention)
tests/TestClient                         plays the .Client project: interfaces + generated proxies
tests/Blazor.AutoGen.Tests       plays the server: implementations + endpoints + all tests
benchmarks/Blazor.AutoGen.Benchmarks   generator and per-call benchmarks
```

**Packaging:** one package, `Blazor.AutoGen`. It contains
`lib/net8.0/Blazor.AutoGen.dll` and `lib/netstandard2.0/Blazor.AutoGen.dll` (the attributes and
filter types; .NET 8+ apps get the `net8.0` one) and
`analyzers/dotnet/cs/Blazor.AutoGen.Generator.dll`. There's no other runtime dependency:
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
                                      │    → HttpClient {method} {route}  (GET/DELETE: query string; else JSON body)
                                      │         ↓
                                      │  generated endpoint (minimal API, RequestDelegate)
                                      │    → auth middleware (endpoint metadata)
                                      │    → read JSON, set AuthenticationStateProvider user
                                      │    → DI → WeatherService → JSON result
```

The component code is identical on both paths; only DI differs.

A `[ClientOnly]` method never takes either path: its `onclick="..."` attribute is plain HTML, so the
browser runs the translated JavaScript itself, served once by `MapRemoteServices()`
(see [Client-only](#client-only-blazorautogenclientonlygcs)).

## 4. The generator pipeline

One `IIncrementalGenerator` (`RemoteGenerator`). Each step and its tracking name:

| Step | Source | What it produces | Cost on a keystroke |
| --- | --- | --- | --- |
| `capabilities` | `CompilationProvider` | `IsServer`, `IsClient`, `HasServerBaseUri` (a NavigationManager that isn't Blazor Hybrid's WebView), `HasAuthenticationState` and `HasDisableCookieRedirect`, found by type lookup; `FromReference` when a referenced assembly's generated extension class is visible here (`InternalsVisibleTo`) | tiny, equatable |
| `LocalInterfaces`, `LocalMethodInterfaces` | `ForAttributeWithMetadataName` on interfaces and on interface methods | raw `InterfaceModel` per interface (with diagnostics) | **re-runs for every interface on every edit** (Roslyn behaviour, measured), so `Build()` must be cheap |
| `ReferencedInterfaces` | `CompilationProvider` | models for `[Remote]` interfaces in referenced assemblies that reference `Blazor.AutoGen` | walks only those assemblies |
| `Interfaces` | merge + `Routes.Finish` | final models: keys, routes, route diagnostics | skipped when the raw models are unchanged |
| `Classes` | `CreateSyntaxProvider` over classes with a base list, attributes or a `*Controller` name | `ClassInfo` holding implementations of remote interfaces and MVC controller routes. **Server projects only**: elsewhere nothing uses it, so the transform returns at once. Controllers are read only when MVC is referenced | per changed tree |
| `ClientClasses` | `ForAttributeWithMetadataName` on classes marked `[RemoteClient]` | `ClientClassModel`: the interface, the class's name and namespace, the signature keys of the methods it implements itself (public or explicit), and what's wrong with it, if anything (BAG026) | per attributed class |
| `CallsAddRemoteServices` | `CreateSyntaxProvider` over invocations named `AddRemoteServices` | whether the project makes the call (BAG009 is reported only then) | per changed tree, equatable `bool` |
| `UnusedLibrary` | `build_property.OutputType` (made visible by the package's props) + invocations named `AddRemoteClients` | `true` for a library project that never calls `AddRemoteClients()`: the client code isn't emitted there | per changed tree, equatable `bool` |
| diagnostics output | interfaces + classes + capabilities + `CallsAddRemoteServices` + `ClientClasses` + `UnusedLibrary`, joined with `CompilationProvider` | duplicate routes, controller conflicts, BAG009, BAG014, BAG022, BAG025 (only where the client is generated), BAG026; maps locations to real syntax trees | re-runs, but only reports |
| `ClientOnlyRead`, `ClientOnlyClasses` | `ForAttributeWithMetadataName` on classes marked `[ClientOnly]` + `CompilationProvider`, compared by `ClientInput.Comparer` | `ClientOnlyModel`: the translated script (null while it has errors), the `Js` helpers' signatures, BAG031-BAG033. Translation runs here, with the semantic model, so the model holds only text. It takes seconds for hundreds of methods, so an edit inside a method keeps the scripts when they can't depend on its file: one that declares nothing the scripts' code names, directly or through what that names. Each class is an input of its own, so an edit translates the classes it can matter to, on all processors, and keeps the others' | compares the edited file; the classes it matters to are translated again. They share one semantic model per file |
| `ClientScripts` | `ClientOnlyClasses` + `[ClientScript]` attributes (on `Blazor.AutoGen.Generated.ClientScripts`) of referenced assemblies (read in the same walk as `ReferencedInterfaces`) | the scripts the server serves, by class name | equatable; walks references once |
| `ClientDefaults` | `CreateSyntaxProvider` over data types' members + the switches + `CompilationProvider`, compared by `DeclarationsComparer` | the `[ClientDefault]` records of the project's data types (none in a server app). Translating them needs the whole compilation, which every edit replaces, so the step compares the code instead: while it differs only in method bodies, which no record depends on, the last records (and the compilation they came from) are kept | compares the edited file; an edit outside a method body translates every data type again |
| `EmitInput` → emit | interfaces + classes + capabilities + the usable `ClientClasses`, **with locations stripped** | `Server.g.cs` or `Client.g.cs` | cached: moving code around never regenerates |
| enabled | `AnalyzerConfigOptionsProvider`: `build_property.BlazorAutoGenEnabled`, made visible by the package's `Blazor.AutoGen.props` (in `build/` and `buildTransitive/`) | `false` turns the emit step off; diagnostics still run | tiny |

The model holds only strings, value types and `EquatableArray<T>` (a hand-written wrapper with
sequence equality), never symbols or syntax nodes, so Roslyn can cache every step (but for
`ClientOnlyRead`'s and `ClientDefaults`' input, see their rows). Tests assert
that `EmitInput` stays cached after an unrelated edit and after a method-body edit.

### Which code a project gets

| The compilation resolves | Generated (all `internal`) |
| --- | --- |
| `IEndpointRouteBuilder` + `HttpRequestJsonExtensions` (ASP.NET Core) | `AddRemoteServices`, `MapRemoteServices`, one handler per remote method |
| otherwise `IServiceCollection` + `ServiceCollectionDescriptorExtensions` + `HttpClientJsonExtensions` | proxies, `RemoteHttp`, `AddRemoteClients` |
| neither | nothing |
| a `[ClientOnly]` class, in any project | its `Js` helpers and a `[ClientScript]` attribute on a generated type holding its script (`ClientOnly.g.cs`); a server project also serves every script it sees |
| a public data type with property initializers or constructors that run code, in any project | a `[ClientDefault("Ns.Type", "Property", "<JavaScript>")]` attribute per translatable initializer, and one per such constructor (`".ctor(System.Int32)"`, a function `($this, ...parameters)`, or `"!"` and why it can't be translated) (`ClientDefaults.g.cs`): compiled code doesn't keep them, so a `[ClientOnly]` method in another project makes the type, and reads it from JSON, as .NET does. `<BlazorAutoGenRecordClientData>false</BlazorAutoGenRecordClientData>` (or `BlazorAutoGenEnabled` false) leaves one `ClientDefault("", "", "!not recorded")` instead, and a `[ClientOnly]` method elsewhere that makes, reads or sends the types is BAG032 |
| a data type or a static class (but those that set up the host), in any project but a server app | `[ClientDefault("*", "", "<deflated C#>")]` attributes on `ClientSources`: one for up to 100 types, else 16, by the types' names, each in a file of its own (`ClientSources.0.g.cs`...) so that an edit writes one again; `ClientSources.g.cs` has the global usings and compiler options. Read from the syntax alone. Off with the same settings |
| the client case, in a library project (`OutputType` `Library`) that never calls `AddRemoteClients()` | nothing: the proxies are internal, so only that call could use them; the apps that reference the library generate their own |
| any of the above, with `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>` | nothing (diagnostics only), but a `[ClientOnly]` class's helpers and script, which the project's markup calls, and one `ClientDefault` record saying the data types aren't recorded |
| any of the above that can see a referenced assembly's generated extension class of its own kind (`InternalsVisibleTo`) | nothing: a second copy would make every call ambiguous (CS0121). Unless it declares `[Remote]` interfaces of its own: then it generates, so they get code, and reports BAG022 at each of them |

The switch exists for a shared library that declares the interfaces but also references DI, such
as a Razor class library used by several hosts. Without it, that library got proxies nobody
calls, and they shipped to the browser. Since 1.0.0-rc.2 the generator leaves them out by itself in
a library that never calls `AddRemoteClients()`; the switch is still there for any other project. `ExcludeAssets="analyzers"` and `PrivateAssets="analyzers"` on
the package reference don't help: both were tried, and the SDK still passes the generator to the
compiler, in the library and in every project that references it.

That second part matters for apps with several hosts. A MAUI or WPF app that references the shared
library gets the generator without referencing the package, so it needs the switch too. The props
that make the property visible to the generator (`CompilerVisibleProperty`) are packed in both
`build/` and `buildTransitive/`. With only `build/`, as up to 0.1.0-preview.4, they don't reach a
project that only references the library, and the switch was silently ignored there.

Everything generated is `internal`. Earlier designs emitted public extension methods per
project. Two projects that both generate `AddRemoteClients` would then give callers CS0121
(ambiguous call), and a contracts library without DI couldn't compile the proxies at all.

## 5. Generated code

### Client (`Blazor.AutoGen.Client.g.cs`)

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
- **One proxy class per interface.** Each remote method is a public method (it implements the
  interface implicitly, and so also covers an inherited method it hides), or an explicit
  implementation where its name could clash with a member of the proxy or `object`. Methods of
  inherited interfaces are implemented like the interface's own; an explicit implementation names
  the interface that declares the method, and a generic one repeats the `class` or `default`
  constraint that decides what `T?` means.
  - A remote method is a non-async expression: `HasFilters ? M_Filtered(...) : CallAsync(...)`, with the route
    `Uri` parsed once into a static field.
  - On the filter path, arguments are boxed into `object?[]`. A static lambda turns that array into the
    method's private request class (property names are the parameter names), so filters can
    rewrite arguments before serialization.
  - A route value or query-string item that can't be sent is checked first, so it faults the
    returned task (or the enumeration) instead of throwing from the call; on the filter path it's
    checked after the filters ran.
  - Non-remote methods throw `NotSupportedException`, unless the `[RemoteClient]` class implements
    them (below).
- **`[RemoteClient(typeof(IFoo))]` classes.** When the app marks an `internal partial class` with it,
  that class is the proxy: the generator emits the same members into a `partial` part of it,
  in its namespace, adds the interface to its bases, and registers it in `AddRemoteClients()`. It
  leaves out the methods the class implements itself, which it knows by a signature key (name,
  arity, parameter types without nullable annotations and ref kinds, the method's own type parameters by position) matched against the class's
  public and explicit methods. Two private properties, `HttpClient` and `Services`, give those
  methods the generated ones' client and scope.
  - A `[Remote(Exclude = true)]` method is a non-remote method that must be implemented there:
    BAG025 fails the build when it isn't, and the generated part still gets a throwing stub so the
    compiler reports only BAG025, not also CS0535. A runtime `NotSupportedException` was the other
    option, and the reason for the attribute was not finding out at runtime.
  - While BAG026 stands (an unusable class, or one that gets an interface method wrong), the class isn't the
    client: the generated proxy is, and the class gets a part with throwing `HttpClient` and `Services`, so the
    code written against them still compiles and BAG026 is the only error (only the members the class doesn't declare
    itself; in a project that generates no client, a separate `ClientStubs.g.cs` holds them).
  - The class must be `internal` because the generated constructor takes the internal `RemoteHttp`,
    and DI needs it public; `partial`, not nested, generic, static or abstract, and alone for its
    interface (BAG026).
- **Only what an app uses is emitted.** Code for route parameters on the filter path, for `RemoteFile` results
  of filters, and for `[RemoteClient]` classes sits behind `//@` markers in the shared helpers and is spliced
  in only when a method needs it; the app assembly isn't trimmed, so anything emitted is downloaded.
- **`AddRemoteClients(httpClient, configureJson)`** creates one `JsonSerializerOptions` for the
  app, applies `configureJson`, and registers `RemoteHttp` and the proxies with `TryAddScoped`.
  - **WebAssembly:** `httpClient` is optional and defaults to
    `new HttpClient { BaseAddress = NavigationManager.BaseUri }`.
  - **Blazor Hybrid (MAUI, WPF, WinForms) and plain DI clients:** `httpClient` is a required
    parameter, so leaving it out is a compile error (CS7036). A hybrid app has a
    `NavigationManager`, but inside the WebView its `BaseUri` is `https://0.0.0.0/`, so a default
    would send every call nowhere. Hybrid is detected by
    `Microsoft.AspNetCore.Components.WebView.WebViewManager`, which all three hosts reference.

### Server (`Blazor.AutoGen.Server.g.cs`)

- **`AddRemoteServices(configure)`** (a `RemoteServerOptions`: `Json`, `CompressResponses`, `RefuseCrossSiteRequests`, `AuthorizeInProcessCalls`, `StrictAuthorization`, `ValidateRequests`, `MaxValidatedObjects`, `DescribeEndpoints`) registers the
  wire settings as a singleton (JSON options, compression off by default, the cross-site check on
  by default), and `TryAddScoped<IFoo, Foo>` for each implementation found in the project. An
  interface with several implementations is skipped and gets BAG009 (in a project that calls it). An app that doesn't call it
  gets the defaults, and `MapRemoteServices()` logs one warning since it can't read the
  registrations.
- **Guards** (with `AuthorizeInProcessCalls`, on by default, in projects that reference
  `Microsoft.AspNetCore.Components.Authorization`). `AddRemoteServices()` replaces the last
  non-singleton registration of each remote interface with a guard, a generated class per
  interface:
  - The app's registration moves to a keyed one (a private key object), which the guard resolves,
    so the container still picks the constructor, injects, and disposes the implementation.
  - On its first use per implementation class, the guard reads each remote method's `[Authorize]`,
    `[AllowAnonymous]` and requirement (`IAuthorizationRequirementData`) attributes with the same `Metadata()` the endpoints use, and caches the result.
  - A method with `[Authorize]` data combines it into a policy (`AuthorizationPolicy.CombineAsync`),
    gets the user from `AuthenticationStateProvider` (or `IHttpContextAccessor`, or nobody), calls
    `IAuthorizationService`, and throws `UnauthorizedAccessException` when refused. Other methods
    return the implementation's task directly: no `async` state machine. Default interface methods
    call the class's own version (`((IFoo)Inner).M(...)`).
  - The endpoint handlers unwrap the guard when the service is the class whose attributes the endpoint read
    (the endpoint has already authorized the request). Another class (a factory registration, one the endpoint
    couldn't see) has its attributes checked against the request's user before the request is read or
    validated (401 or 403); the endpoint then calls the class itself. A refusal by a guarded service it
    calls also answers 401 or 403.
  - `MapRemoteServices()` reads the class a guard wraps as the implementation, for endpoint metadata.
- **`MapRemoteServices()`** creates `MapGroup("")`, calls `ExcludeFromDescription()` (unless
  `DescribeEndpoints` is on) and, on .NET 10+, `DisableCookieRedirect()`. It then maps each remote
  method with `MapPost(route, (RequestDelegate)handler)`, or `MapMethods(route, ["GET"], ...)` for other
  HTTP methods, with `.WithMetadata(...)`. Each route also gets a lowest-priority endpoint that answers
  other methods with 405 and `Allow`. It returns the group.
- **`DescribeEndpoints`:** a `RequestDelegate` endpoint has no parameters ApiExplorer can see, so each
  handler gets a generated, never-called `{Handler}_Shape` method whose parameters are the wire's:
  route and query values, one body parameter of the generated request class, or the multipart parts,
  marked with attributes implementing `IFromRouteMetadata`, `IFromQueryMetadata`, `IFromBodyMetadata`
  and `IFromFormMetadata`. Its `MethodInfo` goes in the endpoint's metadata (what .NET 8 reads), with
  an `IParameterBindingMetadata` per parameter on .NET 9+ (what those read), plus `AcceptsMetadata`,
  `ProducesResponseTypeMetadata` and a `TagsAttribute`. Shaping the description from the wire, not
  from the interface method, is what makes it right: the interface's `PlaceAsync(Order order, int
  priority)` sends one JSON object `{ "order": ..., "priority": ... }`, which minimal API inference
  would describe as a body and a query value.
- **Each handler:**
  1. Reads the parameters: for POST, PUT and PATCH from the JSON body (415 unless it's JSON, 400
     for malformed or `null` JSON); for GET and DELETE from the query string, parsed with the
     invariant culture (400 for a missing, unparsable or repeated value). GET and DELETE first
     answer 403 to a request the browser marks as cross-site (`Sec-Fetch-Site: cross-site` or
     `same-site`) without the `X-Blazor-AutoGen` header the generated client always sends: the CSRF
     protection the JSON body gives the other methods, since neither a JSON content type nor a
     custom header can be sent cross-site without a CORS preflight. A simple CORS fetch without the
     header is refused too: the browser hides its answer, but the GET would still run. `AddRemoteServices(o => o.RefuseCrossSiteRequests = false)` turns it off.
  2. Sets the request's user on `IHostEnvironmentAuthenticationStateProvider`, if the app's
     `AuthenticationStateProvider` is one. First, so that a validator reading the user (through the `ValidationContext`'s services) sees the request's.
  3. With `ValidateRequests`, validates the values it read: each parameter's DataAnnotations
     (read once per method from the interface method), then the objects they carry, recursively
     (per object, like `Validator.TryValidateObject` but over the members JSON fills: their rules, then the type's, then `IValidatableObject`; then its members, collection items and dictionary
     values, with a visited set; past `MaxValidatedObjects` (default 100,000) objects for the whole request or the wire JSON's `MaxDepth` the request gets 400, so nothing goes through unchecked). Which types are looked into is decided once per
     type: numbers, strings and framework types aren't, nor are collections of them. A failure
     answers 400 with `errors` by JSON path. A method whose parameters can't carry rules (only numbers, strings,
     `Guid`s, lists of them...) is known once and skips validation without allocating; elsewhere the visited set
     is made only when an object is walked.
  4. Resolves the **interface** from DI, so your own registrations and decorators win.
  5. Calls the method and writes the result as JSON (Brotli- or gzip-compressed when
     `CompressResponses` is on and the client accepts it), or answers 204 for methods without one.
     A `Stream` result is the body; a `RemoteFile` is too, with its `Content-Type` and a
     `Content-Disposition` carrying the name.
- **Metadata** comes from reflection at startup, so attribute subclasses and properties
  (`Roles`, `Policy`, `AuthenticationSchemes`) are preserved exactly. The sources:
  - the interface,
  - the interface method (found by name **and parameter types**, so overloads get their own, on
    the interface that declares it, which may be one the remote interface inherits),
  - the implementation class,
  - the implementation method, found through `GetInterfaceMap`.

### Client-only (`Blazor.AutoGen.ClientOnly.g.cs`)

- **The script.** Each `[ClientOnly]` class becomes `$B["Ns.Class"] = { Method(a, b) { ... }, ... };`.
  The translator walks each method's syntax with the semantic model: constants become their value,
  calls resolve by symbol to a `[JsTemplate]` (the browser types), a table of BCL members
  (`string`, `List<T>`, `Math`, `Task`...), `System.Linq.Enumerable` (the runtime's `$q` helpers: lazy, with .NET's
  exceptions and argument names; see `JsTranslator.Linq`), another `[ClientOnly]` method (`$B["Ns.Other"].M(...)`)
  or a camelCase member of a `[BrowserType]`; DTOs become object literals with their JSON names.
  Anything else is BAG032 at its node, and translation continues, so one build shows every problem.
  Names the translator adds start with `$`, which C# identifiers can't; a local or parameter named
  like a JavaScript keyword or a global the templates use (`document`, `fetch`) gets a `$` suffix.
  Operands are parenthesized unless they are a name, a call, a member or a literal. Integer
  arithmetic is cut to its type's size (`| 0`, `>>> 0`, `Math.imul`...), as unchecked C# does;
  nullable operands are lifted through a small arrow function; and the bundle starts with a few
  helpers the operators can't replace (`$div`, `$mod`: throw on zero; `$nonEmpty`), and the number
  helpers `$num`, `$parseInt` and `$parseDouble`. These follow .NET's current culture, which in the
  browser is its language: separators read once from `Intl.NumberFormat` (invariant without `Intl`),
  text in .NET's shortest round-trip form (`1E+17`, `1E-05`, `-0`). `FormattableString.Invariant`,
  `string.Create(CultureInfo.InvariantCulture, ...)` and the `IFormatProvider` overloads of `Parse`
  and `ToString` select the invariant culture.
- **Carrying it to the server.** A generator can only add C#, and the class usually lives in the
  `.Client` project while the server serves the page. So the script travels as an attribute, `[ClientScript("Ns.Class", "...")]` on a generated public type, which the server project's generator
  reads from its references (the walk that finds referenced `[Remote]` interfaces). The server
  emits the bundle as a property of `BlazorAutoGenScripts`, with an FNV-1a hash as its
  version, and `MapRemoteServices()` maps `GET _blazor-autogen/client.js` on the app's endpoints
  (not the group, so `RequireAuthorization()` on the group doesn't hide it), with `AllowAnonymous`,
  an ETag, and `immutable` caching for the versioned URL. Attributes of a type and properties, not of the
  assembly and constants: Hot Reload applies changes to the first two and restarts the app for the others,
  which would hit every edit of a data type's initializer, `[ClientOnly]` in use or not. (Checked with
  `dotnet watch` in one project: an initializer, a constructor, a new property and a `[ClientOnly]` method all
  apply, and the endpoint then serves the new script.) The script of a class in another project is in the server's
  generated code, which Hot Reload doesn't send for an edit elsewhere: `ClientScripts` has a constant there that
  changes with the script, so that such an edit restarts the app instead of leaving it on the old script.
- **What the records cost.** The step that writes them reads every data type again on each edit outside a method's body (see
  `DeclarationsComparer`; one inside costs a few ms, whatever their number): about 40 ms for 100 plain
  DTOs, 0.3 s for 1,000, and up to four times that for classes with constructors, bases and computed properties. A server app skips it (nothing
  references its types), and `BlazorAutoGenRecordClientData` turns it off elsewhere.
- **A call on a `[Remote]` interface is the generated client's, in JavaScript** (`JsRemote.cs`). The interface is a parameter the
  `Js` helper leaves out, and at runtime is only its interface's name, by which a call through a base interface finds the client's own
  method: the route, HTTP method, parameters and `[RemoteException]`s are those the
  client's own model has, so both come from one place. `ClientOnlyRemoteTests` runs the same C# with the .NET clients and as
  JavaScript against one server, and compares every request and result. What a client is given at runtime (call filters, an
  `HttpClient`, JSON options) isn't in the build, so it doesn't apply; the README says so.
- **Static classes don't need `[ClientOnly]`.** A method one calls is translated where it's called, as a data type's is. The attribute
  is for the entry points: the `Js` helpers, and the names in the served script.
- **Other projects' methods are translated from their C#** (`ClientSources`). A class is translated as before; only when something can't
  be, it is again in a compilation that has the recorded types as its own (then once more with the projects' compiled types out of sight, since
  an extension method found twice is ambiguous), and the result with the fewest errors is kept. An error in recorded code is
  reported at the code of this project that uses it. An edit reads its own file again.
- **A library's script knows the library's types** (`JsBoundary`, `ClientOnly.Retell`). What tells objects apart (an overridden method, `is`, `catch`, a record's equality,
  JSON of a base class) is written for the types the class's own project has, and the script says which (`ClientScript.Kinds`). The project that serves the scripts sees every type: where
  code in the browser names one that a script doesn't know, that class is translated again there, from its recorded C#, and that script is served instead. Static state is the
  page's (`$B.$s`), whichever script reads it. Types that only server code uses don't count. What can't be translated with the app's types is an error at the type that's the reason.
  An object made where nothing derives from its type doesn't say which it is; it's the type it's seen as (`$virtual` takes the first).
- **A collection held as `object`** is the collection itself, which says its .NET type (`$seen`), as an object of the app's does: its text, its JSON (`$wheld`,
  by the types held anywhere in the browser's code: `JsBoundary.AllHeld`) and type tests (`$isc`) go by that. One given as an interface says only that much ("\u0001"
  before the name): what it's sent as is known, where its items can't be of a derived type, and nothing else.
- **Framework types written again in C#** (`ClientFramework`): sorted collections, `LinkedList`, `PriorityQueue`, a seeded `Random`, `Lazy`, `Tuple`,
  `Version`, `ObservableCollection`... are classes in their .NET namespaces that the translator treats as the app's own. They join that second
  compilation only when an error names one, so a build that uses none pays nothing, and a member that isn't written is an error as any
  other. JSON doesn't take them: .NET has rules of its own for each.
- **Generic math** (`ClientGeneric`) is C# too: what each number type does for `INumber<T>`, a static class each (`Number_Int32.op_Addition`), written from
  one description of the eleven types. Generic methods are written out for each `T`, so `a + b` or `T.Zero` is that type's method there (`JsTranslator.OfNumber`).
- **Regular expressions are read at build time** (`JsRegex`). The pattern is written again for the browser's engine, matching UTF-16 units as .NET does, with
  classes made from Unicode categories when first used (`$rxSet`), `$` before a last line feed, and .NET's numbers for groups (the named
  ones last). Where the engines differ in what they capture or how they back out, the pattern is refused, never approximated.
- **Records say how they're written** (`ClientDefault("", "format", "2")`): a library may be built with another version than the app. Raise
  `ClientOnly.Format` when a type's JavaScript value changes or a helper the records call goes. A record of another format is used only
  where it plainly means the same (`ReadsAlike`), and is a build error otherwise.
- **Other projects are compiled code, whatever form they come in.** A build passes the generator their DLLs, an IDE
  and `dotnet watch` the projects with their source. The translator uses their metadata and records in both cases
  (`Source`), never the source, which belongs to another compilation. The tests run every two-project case both ways.
- **The helpers.** A nested `public static class Js` in the user's class returns, per public or
  internal method, `(globalThis.BlazorAutoGen??{$run:...}).$run("Ns.Class","M",...,"$v1f0c9a3e")` with the arguments as JavaScript literals
  (`JsLiteral` in the runtime library: escaped so the text is safe in an attribute or a script,
  invariant culture), `this` for an `Element` parameter and `event` for an `Event` one.
- **An update under an open tab.** An enhanced navigation brings the new version's HTML, but a browser runs no script again, so new markup met
  the old script: a new method was missing, and one whose parameters had changed ran with the wrong ones. Now `$load` compares the page's
  script tag with what is loaded at each `enhancedload` and loads the new script next to the old. Replacing the old one would only move the
  problem: WebAssembly components in the tab are still the old app and write old calls. So each bundle has a `$B` of its own, whose classes call
  only each other, and a call ends with its class's version (a hash of its name and script, `ClientOnly.Tag`), by which `$run` finds the class in
  `$G.$at`. The version is the last argument, not part of the class's name, so that a 1.3.1 script or library still works with it: the
  one ignores an argument too many, the other's calls have none and run the newest. A full reload was the other way, but would lose
  the result of an enhanced form post and the state of interactive components. It costs 1 KB in the script (0.45 KB after Brotli).
- **Errors.** Attributes enter through `$run`, never a method directly: it reports an error, or a
  failed promise, to `BlazorAutoGen.onError` when the app sets one and to `console.error`
  otherwise, so nothing is left uncaught. Calls between `[ClientOnly]` methods use `$B[...]`
  directly, so `try`/`catch` across them behaves as in .NET. When the script isn't on the page, the
  `??` guard in the attribute logs what to add.
- **Size.** `JsMinifier` drops whitespace and comments as the script is generated (the attribute
  carried by the `.Client` assembly is already small, which also matters since WebAssembly
  downloads that assembly). It copies strings, template literals and regular expressions as they
  are, keeps a space only between two words or `+ +`/`- -`, and keeps a line break only where one
  could end a statement. `Shorten` then gives the runtime's own `$helpers` names of a letter or two, by how often each is
  used, once the whole bundle is known. It changes only those (never a property, an object's key, a string, or a name of the app's), and
  skips every word the script has, so it needs no parser. A key of a private field (`Symbol.for("Ns.Type.Name")`) used more than once is made once, at the start.
  The endpoint compresses the script once at startup,
  Brotli and gzip at their smallest size, and picks one by `Accept-Encoding`, with `Vary`.
- **Only the helpers used.** `ClientOnly.Bundle` splits the runtime into its top-level statements
  (each line that starts `const $` or `let $` begins one), notes the `$names` each declares and
  names, and keeps those the classes' scripts and `$run` name, then the helpers those name, in the
  runtime's order. It works on the scripts' text, so it covers classes from referenced assemblies
  too. A `$name` in a string can only keep a helper nobody calls, never drop one that's needed;
  `ClientScriptSizeTests` checks that every helper brings what it needs, and keeps the sizes under
  budgets. A helper that's a class (`$Hash`, `$Sb`, `$Dfi`) brings only the members something names. Integers have their own text helper (`$numI`, the culture's minus sign only), so code
  that shows an `int` doesn't bring `$num`'s NaN, infinity and `E+` forms.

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
   broke WebAssembly clients. Now both sides use web defaults plus the same configuration method (`configureJson` on the client, `o.Json` on the server).
   A mismatch fails with 400.
7. **The convention lives with the interfaces, and the server suggests it.** "Match the controller
   routes automatically" can't be fully automatic. The client computes the URL and never sees the
   server's controllers, so the convention must be declared in the project both compile against.
   The server reads the controllers and suggests the exact line (BAG014).
8. **Overloads get suffixed routes instead of a build error.** Appending parameter names is
   deterministic and readable. Overloads that still collide, such as same names with different
   types, are caught by the duplicate check (BAG011), which tells you to name one.
9. **Diagnostics have their own output.** Diagnostics reported from the emit step can only use
   file-path locations (`Location.Create(path, …)`), which `#pragma` can't suppress. Joining a
   separate output with the compilation gives real tree locations, without making code emission
   depend on the compilation.
10. **One package, no runtime helper library.** The filter types need a home both sides can
    reference, so they live in the attributes assembly. Everything else is generated, so there's no
    version skew between a runtime library and the generator.
11. **GET and DELETE use the query string; everything else a JSON body.** A GET body is
    undefined in HTTP and dropped by some proxies and clients, and a DELETE body is often ignored, so
    those methods carry their parameters in the query string. That limits them to values with an
    exact, culture-independent text form (BAG016 enforces it at build time), formatted by the client
    and parsed by the server with the invariant culture. Route parameters (`{id}`, `{id:int}`) came
    later, for APIs that need their values in the path: they take the method's parameter of that
    name, formatted the same way and escaped as one path segment; the other parameters still use
    the query string or the body. Optional, default and catch-all
    parameters stay out (BAG013), since each needs the client to know which part of the template a
    missing value drops.
12. **HTTP methods from names, on by default, decided by parameter types.** It shipped opt-in in
    0.1.0-preview.6 and became the default in 0.1.0-preview.9, while the package was still a preview
    and a changed default costs least. The cost: on upgrade every `Get...`/`Delete...` endpoint
    changes method, so a WebAssembly app cached in a browser gets 405 until it reloads, and with
    cookie authentication another site can make a browser send a GET, so a method named like a read
    that changes data needs `[Remote(Method = RemoteHttpMethod.Post)]`. A GET or DELETE also puts its
    parameters in the URL, which request logs, proxies and monitoring record, so a read-named method
    that takes a password, token or personal data needs POST too. The README puts both warnings
    first, the GET and DELETE handlers refuse cross-site requests without the generated client's header (Fetch
    Metadata, since 0.1.0-preview.13; antiforgery tokens would need the client to fetch one first), and `RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)` brings back POST everywhere.
    GET and DELETE are chosen only when every parameter fits in a query string, rather than by a
    parameter count, because that is what actually makes a GET possible; otherwise the method stays
    POST and BAG017 says why. `Update` maps to PUT, not PATCH: such methods send the whole object,
    which is what PUT means. The setting lives on `RemoteConvention`, in the assembly that declares
    the interfaces, so the client and the server always agree.
13. **Compression, not short property names, and opt-in.** Measured on a list of 100 orders, gzip
    alone makes the JSON 82% smaller, and single-letter names on top save another 4%. Automatic
    short names would also have to be derived from property order, so a WebAssembly app cached
    from before a DTO change would put values into the wrong properties without any error. The
    generated endpoints compress their own responses rather than requiring `UseResponseCompression()`,
    so the rest of the app is unaffected, and the option is off by default because compressing
    secrets next to attacker-controlled text over HTTPS is the BREACH attack. Responses under 1 KB
    are sent as they are.

14. **A small WebAssembly download is a goal, and it's measured.** Everything the client
    generator emits ends up in the browser's download, so it's compared with hand-written clients
    by `benchmarks/Size/measure.ps1`. The library targets `net8.0` next to `netstandard2.0`, because
    a `netstandard2.0`-only library makes the app download the `netstandard.wasm` facade; it is
    marked trimmable; and the proxies keep per-method code to expressions. The filter path goes
    through one shared generic helper rather than an `async` method per proxy method, because each
    `async` method compiles to its own state machine class. Together that took the extra download
    from 11.7 KB to 7.1 KB (Brotli) for the sample's 11 methods. In 0.1.0-preview.10 each method's
    constants (route, HTTP method, names, filter builder) moved into one descriptor object, proxy
    methods became plain public methods (an explicit implementation stores the name as
    `Namespace.IInterface.Method`), error labels are built only on failure, and request classes use
    fields. With 311 methods that took the extra download from 28.1 KB to 17.9 KB (Brotli) and from
    250 KB to 110 KB uncompressed: about 38 bytes per method over a minimal hand-written client.
    Against hand-written clients in the common one-`async`-method-per-call style (182 bytes per
    method), the generated code is smaller from about 70 methods on: 29.8 KB smaller with 311.
15. **Sealed classes, not structs, for the generated types.** A request struct would be boxed by
    `JsonContent.Create<T>`, which stores the value as `object`, so it saves no allocation. Every
    struct type would also get its own compiled copy of the generic `CallAsync<TRequest, TResult>`
    and `InvokeAsync` code, where reference types share one, growing the download per method. The
    request object is about 30 bytes of the 6.3 KB a call allocates, in a call of about 100 µs. The
    descriptors are created once and read from `static readonly` fields, where a struct could be
    copied on every read. `sealed` costs nothing and is used throughout, though calls go through the
    interface and gain little from it.

16. **In-process calls are authorized by a guard in DI, not left to the app.** Up to 1.0.0-rc.1,
    `[Authorize]` protected only the endpoint, and the README told users to protect pages too. An
    audit counted that as a security hole that fails open: a page without `[Authorize]`, rendered
    on the server, could call a protected method for a signed-out user. The guard fails closed
    instead. The alternatives were weaker:
    - A Roslyn analyzer that warns when a page injects a protected service can't see whether the
      page is protected by a layout, a route group or a fallback policy.
    - `DispatchProxy` needs runtime code generation, and hides the call stack.
    - Decorating with `ActivatorUtilities` would choose constructors and dispose instances
      differently from the container.

    Moving the registration to a keyed one keeps the container's behaviour. Singletons stay
    unguarded, since a singleton can't read a scope's user. The check is on by default with
    `AuthorizeInProcessCalls = false` to turn it off, because code that relied on the gap (a
    background job calling an `[Authorize]` method) is the rarer case and should be a decision.
    The gaps that remain (a singleton or a registration made after `AddRemoteServices()` whose
    methods have `[Authorize]`, a factory registration whose class the endpoint can't read) log a
    warning; `StrictAuthorization = true` (since 1.0.0-rc.3) turns them into a startup error.
    Singletons are caught in `AddRemoteServices()`, so an Interactive Server app that never maps the
    endpoints is covered for them; later registrations and factories can only be seen by
    `MapRemoteServices()`. Strict mode fails a factory registration even with no `[Authorize]` in
    sight, since the class's attributes can't be read. It's opt-in because a singleton without any
    `[Authorize]`, or a factory whose class has none, is fine, and failing those apps by default
    would break them for nothing.
17. **Inherited interfaces flatten into the remote interface.** `IProductRepository :
    IRepository<Product>` is the common repository shape, and a closed generic base has concrete
    types, so its methods can have routes and request classes like any other. The routes are the
    derived interface's (`_remote/App.IProductRepository/GetAsync`), so two derived interfaces of
    one base don't collide. An open generic remote interface or method stays an error: an endpoint
    has one set of types, and the client can't send a type argument.
18. **Cross-site GET and DELETE need the generated client's header** (since 1.0.0-rc.3). Fetch
    Metadata alone (refusing `Sec-Fetch-Mode` other than `cors`) let a simple cross-site `fetch()`
    run a GET with the user's cookies; the browser only hides the answer. Requiring a custom header
    makes any cross-origin caller pass a CORS preflight first, the same rule the JSON body gives
    the other methods. The check keys on `Sec-Fetch-Site`, which only browsers send, so native
    apps, Blazor Hybrid's `HttpClient`, curl and servers are unaffected. An antiforgery token would
    have needed an extra round trip and server state for the same result.
    The preflight carries no cookies, so it has to reach the app's CORS middleware before
    authorization does: an app that calls `UseCors()` but not `UseAuthorization()` (the Blazor
    template doesn't) gets the automatic authorization middleware ahead of CORS, and every
    `[Authorize]` endpoint answers the preflight with 401. The README's CORS example calls
    `UseAuthentication()` and `UseAuthorization()` after `UseCors()` for that reason.

19. **`[ClientOnly]` translates a C# subset instead of taking JavaScript in a string.** A raw
    JavaScript string would have needed no translator, but nothing in it would be checked: a typo
    shows up as a console error in production. What it can't translate faithfully (a value's type
    behind `object`, .NET's own types that aren't listed) is a build error, not
    an approximation. `long`, `decimal`, dates, type tests between the app's classes and exception types were on that
    list until they were translated exactly (`BigInt`, decimals as .NET calculates them, objects that say their type), and LINQ until its deferred execution was translated as such: each
    operator that returns a sequence is an iterable whose iterator pulls from its source when read
    (written by hand, not as generator functions, which Jint runs only as an experimental feature),
    so a query runs again each time it is enumerated and sees the list as it is then, as in .NET.
    Translating it to a loop or to `Array.prototype.filter` would have run it once, when it was made. The browser API is ordinary annotated C#
    (`[JsTemplate]`), so it grows without touching the translator, and apps can add their own.
    Calling is an HTML attribute (`onclick="..."`), not `IJSRuntime`, because the point is that the
    click never reaches the circuit: an `@onclick` handler in Interactive Server is a SignalR
    message whatever it then does.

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
| Tuples serialize as `{}` with System.Text.Json defaults | Silent data loss | BAG008 covers tuples |
| App-wide JSON settings changed the wire format on one side only | Silent breakage | Wire JSON isolated (decision 6) |
| DTOs readable only by Newtonsoft work in-process but fail over HTTP | They break after the switch to WebAssembly | BAG010, plus a runtime test that shows the failure |
| `HttpMethodAttribute` is in `Microsoft.AspNetCore.Mvc.Routing`, not `...Mvc` | Verb attributes weren't recognized | Fixed; covered by BAG012 tests |
| MVC has its own `[Remote]` (remote validation) | `[Remote]` is ambiguous (CS0104) in files that import both namespaces | Documented alias; tested; test helper now fails on test-source compile errors |
| *Ported aspnetcore tests:* an unknown charset passes `HasJsonContentType`, then `ReadFromJsonAsync` throws `InvalidOperationException` | The caller got a **500** | The endpoint checks the charset first and answers 415 |
| *Ported aspnetcore tests:* ASP.NET Core writes non-ASCII text unescaped (`UnsafeRelaxedJsonEscaping`) | Our endpoints escaped it as `\uXXXX`: valid JSON, but different from the framework | The wire options now use the same encoder |
| *Ported STJ tests:* `[JsonExtensionData] JsonObject` writes `{"Id":1,{"nested":true}}` on .NET 10.0.15, even as a root value | Invalid JSON: the server rejects the request. Reproduced in a standalone program; correct on .NET 11.0.0 | BAG015 warning, suggesting `Dictionary<string, JsonElement>`; the test pins the .NET 10 behaviour and flips on 11 |
| *Ported STJ tests:* a stack is written top-first and read back by pushing in that order | The server receives every stack reversed; an echo looks fine because it reverses twice | BAG008 covers `Stack<T>`, `ImmutableStack<T>` and `ConcurrentStack<T>`, at top level and as DTO properties |
| *Ported STJ tests:* web defaults read `"NaN"` from a quoted number, but writing NaN needs `AllowNamedFloatingPointLiterals` | A request is accepted and the response fails (500) | Documented; pass the same `AllowNamedFloatingPointLiterals` setting to both sides |
| *Ported STJ tests:* `default(ImmutableArray<T>)` can't be serialized | A DTO with an unset `ImmutableArray` fails when it's written | Documented in the test |
| The sample app (stock template) calls `UseStatusCodePagesWithReExecute("/not-found")` | Every empty error response from a remote endpoint (415, 400, 500) was re-run through the not-found Razor page and became 400 + HTML. In-memory tests without that middleware couldn't see it | The route group gets `SkipStatusCodePagesAttribute` (`ISkipStatusCodePagesMetadata`); a regression test adds the middleware |
| A test stub ignored its cancellation token, and `HttpClient.Timeout` waits for the handler | The test hung (a test bug, not a library bug) | Stub fixed. Real handlers honour the token |
| *Production-app trial:* the interfaces live in a Razor class library that also references DI | The library got proxies nobody calls, shipped to the browser. `ExcludeAssets="analyzers"` doesn't remove the generator | `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>`; tested |
| *Download size, preview.9:* with 311 methods the generated client added 28.1 KB (Brotli) and 250 KB uncompressed | A breakdown of the assembly: 44 KB of method names (explicit implementations store `Namespace.IInterface.Method`), 36 KB of per-method label strings, 20 KB of per-method field names, 53 KB of call-site code passing ~10 arguments for the filter path, and 1,000+ extra fields and attributes from lambda caches and auto-properties | One descriptor per method, public methods, labels built on failure, request classes with fields, short private names. Now 17.9 KB and 110 KB; speed unchanged |
| *Download size, preview.7:* the generated client added 11.7 KB (0.39%) to the sample's Brotli download compared with hand-written clients | 2 KB was `netstandard.wasm`, downloaded only because the library targeted `netstandard2.0` alone; most of the proxies' 5.3 KB were the per-method `async` filter helpers, each a state machine class | Added a `net8.0` target and `IsTrimmable`; one shared generic helper for the filter path. Now 7.1 KB (0.24%); `benchmarks/Size/measure.ps1` measures it |
| *Sample, preview.6:* a request with the wrong HTTP method got the Blazor template's status-code page (404 HTML for GET, 400 antiforgery for POST) | Routing's own 405 isn't an endpoint of the generated group, so `SkipStatusCodePages` didn't apply and `UseStatusCodePagesWithReExecute` re-ran the request as the error page | `MapRemoteServices` maps a lowest-priority, any-method endpoint per remote route in the group that answers 405 with `Allow`; the app's own endpoints on the same path still win |
| *Production-app trial:* the MAUI app references that library, not the package | The generator ran there too and emitted unused proxies; `BlazorAutoGenEnabled` set in the MAUI project was ignored, because the props that expose it were only in `build/`. `PrivateAssets="analyzers"` on the library didn't stop the generator either | 0.1.0-preview.5 packs the props in `buildTransitive/` too. Checked with a library + app pair: the switch now works in the app, and without it the app still generates as before |
| *Production-app trial:* `AddRemoteClients()` uses `TryAddScoped` | The hand-written client registered earlier in `Program.cs` kept winning, so the proxy would never run | Documented in the README ("Adding it to an existing app") |
| *Production-app trial:* the app's IP rate limits match `*:/api/*` | `/_remote/*` endpoints weren't rate limited | Documented: add the rules for `/_remote/*`, or move the endpoints under `/api/` with `RemoteConvention` |
| *Production-app trial:* the first timing of the generator, 10.5 s in the server compile | Wrong: another build was running on the same machine. Measured again on a quiet machine with alternating runs and CPU profiles: about 1.5 s of CPU | See "A large real project" below |

### Performance work on the generator

The model-building step runs for every remote interface on every keystroke, so its cost was
measured with BenchmarkDotNet after each change. These are per-keystroke times for 100 interfaces
with 10 methods each:

| Change | Before | After | Fix |
| --- | ---: | ---: | --- |
| First version | 24 ms | — | Measured: Roslyn re-runs the `ForAttributeWithMetadataName` transform for all interfaces even on unrelated edits |
| Name comparisons instead of `ToDisplayString()`; per-interface caches | 24 ms | 2.7 ms | Symbol-name checks (`Is(type, "Task", "System", "Threading", "Tasks")`) |
| BAG010 scanned each DTO's members once per method | 4.6 ms | 2.9 ms | Per-interface cache of wire checks |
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

#### A large real project

Measured on a production Blazor Web App: a server project of about 3,000 files with MVC
controllers, a WebAssembly client, and a Razor class library holding the interfaces. The same
`csc` command lines were run directly, alternating the published 0.1.0-preview.2 generator with
the changed one, three rounds each, with `/reportanalyzer` and with `dotnet-trace` CPU profiles:

| Project | 0.1.0-preview.2 | 0.1.0-preview.4 |
| --- | ---: | ---: |
| Server (`/reportanalyzer`, three rounds) | 3.59, 3.66, 3.58 s | 2.97, 3.14, 3.64 s |
| Server (CPU time inside the generator, profiled) | 1.54 s | 1.57 s |
| WebAssembly client (`/reportanalyzer`, three rounds) | 0.45, 0.46, 0.46 s | 0.44, 0.44, 0.42 s |
| Shared library with generation turned off | 0.46–0.54 s | 0.42–0.51 s |

The full server compile takes about 300 s, most of it in ASP.NET Core's own route-pattern
analyzer (100 s), so the generator's share is about 0.5%. Nearly all of the generator's time is in
the class scan, and nearly all of that is Roslyn binding base lists and attributes for the first
time: the compilation the generator sees isn't the one that gets emitted, so that binding isn't
shared with the compiler.

What changed for 0.1.0-preview.4:

| Step | Result | Kept? |
| --- | --- | --- |
| Skip the class scan outside server projects (only the server uses implementations and controller routes) | client projects ~5% faster; the server unchanged | yes |
| Skip the controller scan when MVC isn't referenced | this app's server uses MVC, so it doesn't apply here; helps minimal-API servers | yes |
| Don't read attributes of interfaces from assemblies that can't reference `Blazor.AutoGen` (`IDisposable`, `IEquatable<T>`...); cache the answer per interface | within noise | yes: less work, three lines |
| Read a class's own attributes only when its syntax has some | within noise: the cost moved to binding the base list | **reverted** |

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

- **HTTP methods and compression in the sample (0.1.0-preview.6):** the sample ran locally and its
  Products and Weather pages were used in a browser after WebAssembly took over. Every call went
  out with the method its name or attribute gives: `GET .../SearchAsync?text=blue&categories=Office&categories=Art&page=1&pageSize=20`,
  `GET .../GetAsync?id=1`, `POST .../FindByFilterAsync`, `POST .../CreateAsync`, `PUT .../UpdateAsync`,
  `PATCH api/products/price`, `DELETE .../DeleteAsync?id=1` (401 while signed out) and the Weather
  page's `GET .../GetForecastAsync?days=5`. The 240-product list came back with
  `Content-Encoding: br`, 2,360 bytes for 16,985 bytes of JSON; the small count response was sent
  as is, both with `Vary: Accept-Encoding`. Signing in to try an authorized DELETE wasn't done there
  (it would need a new account in the committed sample database); the tests cover it.
  Found on the way: a request with the wrong HTTP method got the template's status-code page
  (404 HTML for GET, 400 antiforgery for POST) instead of 405, because routing's 405 isn't an
  endpoint the generated group can mark with `SkipStatusCodePages`. Fixed after preview.6 (see
  section 7) and checked again in the sample: POST to a GET endpoint, GET to a POST endpoint and
  DELETE to the PATCH route all answer 405 with the right `Allow` header and no body.

- **`[ClientOnly]` end to end in the sample (before 1.2.0),** in the built-in browser pane, with an
  error collector on `error`, `unhandledrejection` and `console.error`:
  - The static Client-only page, reached by enhanced navigation: the panel (with `aria-expanded`),
    the click counter, the theme in `localStorage` and back, print, copy ("Copied!", then "Copy")
    and the `fetch` of `api/products/CountAsync`, the only request the buttons made. A failing
    fetch showed "Failed: HTTP 500" and `finally` enabled the button again. Print and the clipboard
    were stubbed for the check, since the pane allows neither.
  - Counter in Interactive Server (forced by clearing `blazor-resource-hash`) and in WebAssembly:
    three browser-only clicks sent no WebSocket message, against two for one `@onclick`, and the
    circuit's re-renders left the browser's change in place.
  - The endpoint: `immutable` for the versioned URL, `no-cache` otherwise, 304 for the ETag, HEAD
    without a body, `nosniff`, and the served script parses. A POST gets the template's antiforgery
    400, as other unmapped methods did before the 405 fallbacks (above).
  - Products (compressed GET, POST with a DTO) and Weather still worked; no errors on any page or in
    the server log, apart from the SDK's own `hot-reload-settings.json` 404.
  - After the parity audits, again on the static page: the panel, counter, theme and `fetch` work
    with no errors. The served script was 10,106 bytes (8,513 of runtime helpers, 1,593 for the
    sample's seven methods): 3,706 bytes with Brotli, 4,189 with gzip.
  - With only the helpers used: 3,452 bytes, 1,433 with Brotli, 1,677 with gzip; the page's
    buttons (panel, counter, theme, copy, fetch) work with no errors.
  - Four audit rounds of the whole feature: random programs, random data types with random JSON, and hand-written ones,
    each run in .NET and in Node and compared (over 100,000 method runs; the last ones without a difference), nine
    cultures, and projects that don't use the feature.
  - A data type's properties that aren't public are on the JavaScript object under symbols (`Symbol.for("Ns.Type.Name")`):
    copies keep them, a base's private `V` isn't a derived type's, and `JSON.stringify` and libraries don't see them.
- **Tests:** 3,154 automated tests (144 ported from the dotnet repos), all passing on .NET 8, 9 and 10; the suite was run repeatedly to check for flakiness. NativeAOT: `tests/AotSmoke` is published and run in CI with reflection off.
  See [testing-and-benchmarks.md](testing-and-benchmarks.md).
- **Build:** Release build of all 8 projects with warnings as errors: 0 warnings, 0 errors. A clean
  build takes about 30 s, mostly the WebAssembly sample.
- **Package:** `dotnet pack` output checked to contain `lib/net8.0`, `lib/netstandard2.0` and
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
- **A large production Blazor Web App** (server, WebAssembly client, MAUI and WPF hosts, one Razor
  class library holding the interfaces), on a throwaway branch with a copy of its dev database:
  - Three existing services got `[Remote]`: anonymous reads, overloads with a default parameter,
    and `[Authorize]` methods that read and write the signed-in user's data. The hand-written client
    registrations were removed and one `AddRemoteClients(httpClient: ...)` line added, using the
    app's existing named `HttpClient`.
  - It builds with 0 errors against the published 0.1.0-preview.2 package and against a local
    preview.4 package. The proxies land only in the client and the endpoints only in the server.
  - In the browser, signed in with a throwaway account: over SignalR the page called the service
    in-process (no `/_remote` request) and saved changes; in WebAssembly it sent
    `POST /_remote/.../GetAsync` and `.../SaveAsync` (200) through the app's cookie auth.
  - Called directly: EF-style entity graphs came back intact (40 decks), each overload had its own
    route, signed-out calls got 401 (not a redirect, with Identity cookies, JWT bearer and
    IdentityServer all configured), and a non-JSON body got 415. None of the app's own middleware
    (canonical-path and casing redirects, an anonymous page cache, response compression) interfered.
  - Findings are in the table in section 7. MAUI and WPF hosts weren't converted in this trial.

## 9. Not done yet

- Route parameters must be single required values (no optional, default or catch-all ones). A
  nullable query parameter does the same job.
- Generic interfaces and methods (BAG005, BAG002) can't be remote: an endpoint has one route and one
  set of types, and the client can't send a type argument. Inheriting a closed generic interface
  covers the need.
- `Task<Stream>` and `RemoteFile` downloads don't support range requests (resuming a download).
- In-process authorization covers `[Authorize]` on the interface and implementation only: route
  group conventions and the fallback policy still apply only to the endpoints.
- Streaming is server to client only: a browser can't rely on streamed request bodies (they need
  HTTP/2 and `duplex: 'half'`), so an `IAsyncEnumerable<T>` parameter is sent as one array.
  Class-first authoring isn't supported.
- Validation (`ValidateRequests`) covers the HTTP endpoints only, and uses DataAnnotations through
  reflection, not .NET 10's source-generated minimal API validation.
- Blazor Hybrid: iOS and Mac Catalyst builds weren't run (they need a Mac). NativeAOT is covered by
  a console client in CI (`tests/AotSmoke`), not by a MAUI app.
- Server-side filters for remote endpoints: use ASP.NET Core middleware, or decorate services in
  DI.
- Controller conflicts aren't checked for conventionally routed controllers, minimal APIs you map
  yourself, or other assemblies.
- `[ClientOnly]` methods can't be called from .NET through `IJSRuntime`, have no CSP-friendly
  wiring (delegated `data-` attributes instead of inline handlers), and need a server to serve their
  script: a standalone WebAssembly or Blazor Hybrid app would need it written as a static web asset
  by MSBuild.
- The diagnostics shipped in 1.0.0 are listed in `AnalyzerReleases.Shipped.md`; new or changed ones go in
  `AnalyzerReleases.Unshipped.md` until the release that ships them.
