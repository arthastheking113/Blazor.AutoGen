# Testing and benchmarks

**Contents:**
* [Running](#running)
* [How the tests are set up](#how-the-tests-are-set-up)
* [What's covered](#whats-covered-3137-tests): [ported from the dotnet repos](#ported-from-the-dotnet-repos-144-tests)
* [Benchmarks](#benchmarks): [generator](#generator-generatorbenchmarks) ·
  [generator on a real project](#generator-on-a-real-project) · [generated code](#generated-code-runtimebenchmarks) ·
  [download size](#download-size-benchmarkssizemeasureps1)

## Running

```powershell
dotnet test Blazor.AutoGen.slnx
```

The test projects target .NET 10 by default. To run the suite on .NET 8 or 9 (CI runs all three):

```powershell
dotnet test Blazor.AutoGen.slnx -p:TestTargetFramework=net8.0
```

The NativeAOT check is a console client with reflection-based JSON turned off. `dotnet run` runs it
on the JIT; publishing it needs the platform's native toolchain (on Windows, the C++ build tools):

```powershell
dotnet run -c Release --project tests/AotSmoke
dotnet publish -c Release tests/AotSmoke -o artifacts/aot
```

```powershell
dotnet run -c Release --project benchmarks/Blazor.AutoGen.Benchmarks -- --filter *
```

Add `--inprocess` to the benchmark command for a quick, noisier run.

To see the generated code:

```powershell
dotnet build tests/Blazor.AutoGen.Tests --no-incremental -p:EmitCompilerGeneratedFiles=true
```

The output is under `obj/Debug/net10.0/generated/` in `tests/TestClient` (client code) and
`tests/Blazor.AutoGen.Tests` (server code).

## How the tests are set up

The test projects mirror a real Blazor Auto solution, so generated code is exercised exactly as an
app would compile it:

| Project | Plays the role of | Generator emits |
| --- | --- | --- |
| `tests/TestContracts` | a shared contracts library (with `[assembly: RemoteConvention(... KebabCase)]`) | nothing |
| `tests/TestClient` | the `.Client` project | proxies + `AddRemoteClients`; the `Js` helpers and script of its `[ClientOnly]` class `Ui` |
| `tests/Blazor.AutoGen.Tests` | the server project | endpoints + `AddRemoteServices`; serves `TestClient`'s script at `_blazor-autogen/client.js` |

Round-trip tests start a real ASP.NET Core app on `TestServer` (`TestApp.StartAsync`). They call it
through the generated proxy from a separate client-side `ServiceProvider` (`TestApp.Client<T>`,
`ClientServices`), which is how the WebAssembly app does it.

Generator tests use `CSharpGeneratorDriver` on in-memory compilations. A `ProjectKind` chooses
which references each compilation gets, to simulate different kinds of project:

| `ProjectKind` | References |
| --- | --- |
| `Contracts` | base library only |
| `PlainClient` | base library plus `Microsoft.Extensions.*` (console apps, workers) |
| `BlazorWasm` | the above plus Components, Authorization and JSInterop |
| `Server` | the full ASP.NET Core shared framework |

Blazor Hybrid is simulated as `BlazorWasm` plus a stub
`Microsoft.AspNetCore.Components.WebView.WebViewManager` type, the type the generator looks for.
The real MAUI check is described in [design.md](design.md#8-verification-that-was-done). It isn't
part of the suite, because MAUI builds need workloads that CI doesn't install.

Route tests compile every source as both server and client and assert that the routes in the two
generated files are identical. Test sources must compile cleanly, so a broken test source can't
silently pass.

CI (`.github/workflows/ci.yml`) runs the whole suite on .NET 8, 9 and 10 (`build (net8.0)`,
`build (net9.0)`, `build (net10.0)`), with the matching ASP.NET Core and System.Text.Json packages,
and packs only on .NET 10. A separate `aot` job publishes `tests/AotSmoke` with `PublishAot` and runs
the native binary against a canned `HttpListener` server: a GET with a route value and a query, a
POST body, an `IAsyncEnumerable<T>` and a `Task<Stream>`, all with reflection off. `tests/TestClient`
is built with `IsAotCompatible`, so any trim or AOT warning in the generated client fails the build.

`[ClientOnly]` tests run the JavaScript the generator wrote, with [Jint](https://github.com/sebastienros/jint)
(a JavaScript engine in .NET, a test-only package), against a small fake of `document`,
`navigator.clipboard`, `localStorage`, `setTimeout` and `fetch` (`ClientOnlyTests.FakeBrowser`).
They read the script from the generated source (`BlazorAutoGenScripts.Script`, or a class's
`[ClientScript]`), so what they run is exactly what the server serves.

## What's covered: 3137 tests

| Class | Tests | Covers |
| --- | ---: | --- |
| `RoundTripTests` | 10 | Return shapes (`Task`, `Task<T>`, `ValueTask<T>`, records, null); keyword parameter names; real implementations in-process; per-method opt-in (server-only methods throw, have no endpoint); contracts library, nested and deep-namespace interfaces; complex payloads (generics, enums, `DateOnly`, `DateTimeOffset`, `decimal`, dictionaries, `byte[]`, 10 parameters); server exception → 500; problem details from the app's exception handler reach the caller's exception message; endpoint-detected errors are problem details naming the problem; cancellation; 415/400/405 for bad input |
| `HostingVariationTests` | 6 | Your registration beats `AddRemoteServices`; path base (`/app`); `MapRemoteServices` without `AddRemoteServices`; a startup warning for interfaces nobody registered |
| `NoAuthenticationTests` | 2 | App with no auth at all; `[Authorize]` without middleware fails loudly (500) instead of running unprotected |
| `HeaderSchemeAuthorizationTests` | 10 | Authenticated user required; roles (single and any-of); policies; implementation-method `[Authorize]`; implementation-class `[Authorize]` with interface-method `[AllowAnonymous]`; fallback policy; `RequireAuthorization()` on the group; group policy combined with method roles; `[Authorize]` read from a hand-registered implementation the generator can't see, and not from the discovered class it replaced |
| `CookieAuthenticationTests` | 6 | Signed out → 401 (not 302); signed-in cookie reaches the service; wrong role → 403 (not a redirect); on .NET 8 and 9, where the generated fallback replaces `DisableCookieRedirect`, the app's `EventsType` and events set in a later `PostConfigure` still run (also one that calls the handler it replaced) |
| `InProcessAuthorizationTests` | 17 | A factory class's scheme-specific user decides 401 or 403 and is the user the service sees; A factory class's `[Authorize(AuthenticationSchemes = ...)]` is checked with its own schemes, not the request's default user; A service that reads the user in its constructor sees the request's user over HTTP; `IAuthorizationRequirementData` attributes apply in-process, and a default interface method reaches the class's own version through the guard; A factory registration's class-level `[Authorize]` is enforced over HTTP (401 signed out, before the body is read, 200 signed in), with the request's user even when the app's `AuthenticationStateProvider` doesn't know it; In-process calls (as prerendering and Interactive Server make them) through the generated guard: `[Authorize]` refuses a signed-out user and an unset one (a background job), and lets the signed-in one through; roles, policies, `[Authorize]` on the implementation class and method, `[AllowAnonymous]` on the interface; `[Authorize]` on a method inherited from a closed generic interface, in-process and over HTTP; `AuthorizeInProcessCalls = false`; a registration made before `AddRemoteServices()` is guarded and still disposed; `StrictAuthorization` stops startup for a factory registration, a singleton and a registration made after `AddRemoteServices()`, which otherwise only warn (a singleton already in `AddRemoteServices()`, for apps that never map the endpoints), and lets a singleton without `[Authorize]` start |
| `JwtBearerTests` | 3 | Valid, invalid and missing tokens and roles; cookie default plus `[Authorize(AuthenticationSchemes = "Bearer")]`; default policy accepting either scheme |
| `HttpClientConfigurationTests` | 3 | Named `IHttpClientFactory` client with handlers and a `/api/v2/` base; default headers and `Timeout`; reuse an already-registered `HttpClient` |
| `RemoteCallFilterTests` | 10 | A filter that throws before awaiting fails the returned task; a filter result that doesn't fit the method names it, and `null` passes where the result can be null; Change arguments by name or position; mutate an object argument; headers and request options; registration order; replace the result or skip the server; catch and retry; replace the cancellation token; scoped filters using scoped services |
| `CookieAndTokenTests` | 4 | Server-set cookies sent on later calls; refresh handler renews an expired token and resends; 50 concurrent calls with an expired token → exactly one refresh; refresh and retry from a filter |
| `ConcurrencyTests` | 4 | 500 parallel calls through one proxy; shared filter rewriting arguments under interleaving; 200 scopes starting at once (cold JSON options); 500 requests from 20 users, each sees only their own identity |
| `JsonTests` | 6 | App-wide `ConfigureHttpJsonOptions` doesn't change the wire; MVC with Newtonsoft (snake_case) and remote endpoints in one app sharing DTOs; one shared configure method for both sides; one-sided config → 400; exact `decimal` and dictionary values; Newtonsoft-only DTO works in-process but fails over HTTP |
| `GeneratorTests` | 184 | BAG030 for `[RemoteException]` types the client can't create (not an exception, not public, abstract or generic, no `(string)` constructor, unset `required` members, a status outside 400–599), and no trace of them in the generated code when nothing is marked; Hiding with generic methods (other constraints), nullability differences and an `[Authorize]` written another way compiles; a `[RemoteClient]` class that writes a hiding method explicitly compiles; a default method hidden by a remote one goes through its check; BAG029 for `[Remote]` on a class method (server and WebAssembly); BAG028 for non-public and by-reference members and for a `new` method that drops a hidden one's `[Authorize]`; errors in methods inherited from another assembly are reported at the interface instead of dropping it; `file`-local classes aren't registered, and are BAG026 as `[RemoteClient]` classes; a same-signature `new` method, a `:` in a route's first segment and methods named `HttpClient`/`Services` next to a `[RemoteClient]` class compile; BAG024 with an absolute method route; BAG028 for a span parameter, an inherited `IDisposable`/`IAsyncDisposable`, a `new` method with another return type, a static abstract member, a re-abstracted base method, `[Remote]` on a default method and a default method that clashes with a remote one; default methods cause no BAG026 on a `[RemoteClient]` class; no BAG012 for a template-less `[HttpGet]` next to `[Route]` or a catch-all, and a verb template next to an action's `[Route]` is a route of its own; no BAG018 in a library that generates nothing; record implementations are registered; Keyword method names and names like generated members (`Guard`, `Get_Request`, `Find_2` next to `Find` overloads, `AuthorizeAsync`, `Rule`), default interface methods, and a class-type constraint with `T?`, compile; BAG027 for a method inherited from two unrelated interfaces, and one method for a hidden or `new` one; BAG012 for controller routes with `{id}`, `{id:int}` and `{id?}`; Only what an app uses is emitted (route, `RemoteFile` and `[RemoteClient]` code); an unusable `[RemoteClient]` class (or two for one interface) gets stand-in `HttpClient`/`Services` so BAG026 is the only error; BAG026 for a record, a static method or a property named like a remote method, and a `[RemoteClient]` class in a project that generates no client (generation off too); a keyword namespace and an explicit implementation next to an unrelated public method compile; `[Remote(Exclude = true)]` methods written in a `[RemoteClient]` class (public or explicit, generic, keyword parameter names, a namespace-less class next to generated proxies) compile for WebAssembly and plain clients and get no endpoint on the server; BAG025 for a missing or non-matching client method, including an explicit implementation of another interface's method with the same signature (with the signature to add, only where the client is generated) and BAG026 for unusable `[RemoteClient]` classes, a remote method written again by hand, and `Exclude` on an interface; an excluded method inherited from a base class counts; Inherited interfaces (a closed generic base, a method hidden with `new`, `IAsyncEnumerable<T>`) compile for server, WebAssembly and plain clients with routes under the derived interface; a library project gets proxies only when it calls `AddRemoteClients()`; valid code that used to break the generated code compiles: a server-only generic method using `T?` (with `class`, `struct` and no constraint), a keyword namespace segment, `[Obsolete]` remote methods, GET parameters named like the generated locals, `dynamic` (with its BAG008); BAG023 for private and protected interfaces and BAG024 for parameters that differ only in case; `Stream` and `IBrowserFile` parameters compile for server and WebAssembly clients; query methods and convention-named methods stay cached across body edits; every diagnostic BAG001–BAG010 (BAG007 retired), BAG016 and BAG020 at a real source location, including problems in nested DTO members; polymorphic types, cycles and private members report nothing; BAG018 and no code for targets without the .NET 8 APIs (none when disabled); disabled projects get no BAG009, and neither do projects that never call `AddRemoteServices()` (test projects with fakes); a project that sees a referenced project's generated code through `InternalsVisibleTo` generates no second copy (server and client) unless it declares `[Remote]` interfaces of its own, and one that can't see it generates its own; one that also declares `[Remote]` interfaces of its own generates anyway, with BAG022 at each of them (server and client), and neither with `BlazorAutoGenEnabled` false; `services?.AddRemoteServices()` counts for BAG009; interfaces whose names differ only in dots and underscores; every supported GET/DELETE parameter shape and every HTTP method compiles cleanly for server, WebAssembly and plain clients; `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>` keeps diagnostics and generates nothing; valid shapes report nothing; each `ProjectKind` gets the right file and it compiles with no warnings; Blazor Hybrid and plain DI clients must pass an `HttpClient` (compile error CS7036 otherwise), WebAssembly defaults to the base address; nullable-disabled projects; interfaces from a referenced assembly (server, Blazor client, plain client); invalid referenced interfaces skipped; BAG010 rules (Newtonsoft-only vs both attributes, in arrays and generic arguments); `JObject`/`JArray`; real locations; **caching**: unrelated and method-body edits don't regenerate |
| `RouteTests` | 103 | BAG012 reads actions as MVC does: an override's own route attributes replace the base method's (and without any, the first declaration's), a `new` method leaves the base action in place, `[ActionName]` fills `[action]`, and object's methods, `Dispose` and generic methods aren't actions; BAG012 for an action inherited from a base controller, and for an override that keeps the base method's `[HttpPost]`; Route parameters: `{name}` and `{name:constraint}` bind the method's parameter on both sides (exact case first, BAG021 when none, several or a non-scalar match, or the same name twice), and optional, default and catch-all parameters are BAG013; routes that differ only in parameter names, or in overlapping number constraints, are duplicates while `{id:int}` and `{name}` aren't. Method names pick the HTTP method by default, also with a route template, and `HttpMethodInference = RemoteHttpMethodInference.AlwaysPost` turns it off (server and client agree); HTTP methods from the method, then the interface, then the name; `RemoteHttpMethodInference.FromName` for every word (and names that only look like one: `Getaway`, `Listen`), with default routes and with a template, read from the assembly that declares the interface, staying POST with BAG017 when a parameter can't go in a query string or is a collection, and losing to an explicit method; the same route with different methods is fine and with the same method is BAG011; controller conflicts per HTTP method (`[HttpGet]`, `[HttpPut]`, `[AcceptVerbs]`, `[Route]` with and without verbs, `[HttpHead]`); default routes; interface prefix with relative, absolute and `~/` method routes; method-only routes; every convention casing, `StripAsyncSuffix`, aliases, a template without `[method]`; convention combined with interface and method routes; overload routes and casing; a server-only overload doesn't change the remote route; correct overload metadata; duplicate routes (overloads, across interfaces, case-insensitive, across projects); invalid routes (`.` and `..` segments too); controller conflicts for every routing form (including a controller marked only by a base class's `[Controller]`, and partial controllers with the attributes on the other part) and the non-conflicts; checks only run on the server; BAG014 suggestions (token, versioned prefix, kebab and lower-case literals) and when they're not shown; the MVC `[Remote]` alias fix |
| `RouteRuntimeTests` | 14 | Over HTTP: overloads reach their own implementation; every declared route answers (including case-insensitive); relative and absolute method routes; the contracts library's kebab convention; default routes are gone once a route is declared; controllers and remote endpoints share `api/` |
| `RouteHostingTests` | 2 | `RequireAuthorization()` covers custom routes; custom routes under a parent group |
| `HttpMethodTests` | 49 | Nullable query collections keep `null` and empty apart (an empty string collection arrives as `null`); Over HTTP: GET overloads keep their routes; keyword parameter names travel without `@`; cancelling a GET; 300 GETs at once through one proxy; `[Authorize]` and roles on GET and DELETE (401, 403, the signed-in user reaches the service); every scalar query type round-trips exactly (all integer types at their limits, `float`, `double`, `decimal` scale, `char`, URL-unsafe and non-ASCII text), under a `de-DE` current culture too; dates and times keep ticks, offsets and `DateTime.Kind`; flags enums, and undefined enum values and combinations refused (400) unless the enum is `[Flags]`; null optional values left out and empty strings kept; collections as repeated names, null and empty collections, a null string item refused before sending; GET, DELETE, PUT, PATCH and POST on one route each reach their own method, with a body only for PUT, PATCH and POST; DELETE without a result is 204; filters change query arguments and add to the URI; raw requests: case-insensitive names, enums by name or number, 400 problem details naming the parameter for missing, unparsable or repeated values, `Cache-Control: no-store` on GET, cross-site GET and DELETE refused (403) without the `X-Blazor-AutoGen` header the generated client sends with every call, CORS fetches included, 405 for another method (HEAD included), 415 for PUT without JSON |
| `CompressionTests` | 18 | Through the filter pipeline; with the same `WhenWritingNull` options on both sides (nulls really left out); `AddRemoteServices(o => o.CompressResponses = true)`: Brotli preferred, gzip otherwise, `q=0` honored, nothing for `deflate`-only or no `Accept-Encoding`; always `Vary: Accept-Encoding` and a `Content-Length`; a large response at least 4 times smaller and identical after decoding; raw compressed bytes decode to the same JSON and content type; under 1 KB sent as is; GET endpoints too; off by default; no double compression next to `UseResponseCompression()` |
| `NamedMethodTests` | 11 | The default, from a separate contracts library with no `RemoteConvention` (`tests/TestNamedContracts`), over HTTP: Get/Find/List/Search/Count become GETs with query strings, Delete/Remove DELETE, Update/Replace PUT, Patch PATCH; a DTO or collection parameter, an unmatched word (`Getaway`) and an explicit method stay POST; the server maps each endpoint with the method the client uses (405 for the others) |
| `StreamingTests` | 34 | A `:` route is rebuilt after a filter makes the URI absolute; A filter retry resends a seekable upload stream (and refuses one that can't seek); an upload with an `IAsyncEnumerable<T>` parameter; a file name with control characters; a filter that changes a route value and the URI sends both; A download content type that doesn't parse goes out as `application/octet-stream`, and a negative `RemoteFile` length is refused; Over HTTP: route values fill the path (with constraints, escaping, case-insensitive names) and the rest travels as before; values that can't be a segment fail the returned task (or the enumeration) before sending, and only after the filters ran, which may fix them (also when a filter extended the URI it got); route values parsed or refused on the server; a filter changing a route argument changes the path. `IAsyncEnumerable<T>`: items arrive before the server has produced them all, a producer that never waits is flushed every 16 KB, one that fails before its first item is a 500, one slow to start gets its headers after a second, a producer is disposed (its `finally` runs) when the client leaves mid-stream, nothing is sent until enumeration starts, a filter's null is no items, and responses a filter drops are disposed. `Task<Stream>`: the response body, 204 for null, dropped responses disposed, a stream a filter wraps keeps its responses. `Task<RemoteFile>`: file name (UTF-8 too), content type (`text/html` too) and length on both paths, an HTML page without `Content-Disposition` (a login or fallback page) refused, `application/octet-stream` and no name by default, a name with path parts reduced to the name, 204 for null, a file a filter wraps after a retry keeps its responses. Uploads: `Stream` and `IBrowserFile` as multipart, the caller's stream left open, a resend rewinds a seekable stream and refuses one that can't seek, no client header → 403. Calls with only source-generated JSON metadata (reflection off) |
| `ValidationAndDescriptionTests` | 16 | A value a DTO's constructor refuses is a 400; the items of an `IAsyncEnumerable<T>` parameter are validated and still reach the service; `ValidateRequests`: on by default, and can be turned off; valid requests pass; computed properties that return new objects aren't walked; nullable structs are; members filled through the constructor or `[JsonInclude]` fields are validated, while `[JsonIgnore]` and computed members aren't, and `[Display]` names a member; a request past the 100,000-object budget fails (400 under `$`) instead of passing unchecked, and `MaxValidatedObjects` raises it; `[Required]` on a file parameter doesn't count the file as missing; DataAnnotations on parameters and nested DTOs (collection items, `[JsonPropertyName]` names) answer 400 with `errors` by JSON path and the list in the client's exception message; `IValidatableObject` once the attributes pass; query, route and dictionary values. `DescribeEndpoints`: endpoints left out of ApiExplorer by default; when on, route, query, body and multipart parameters as they travel, request and response formats, 204 for methods without a result and for nullable downloads, lenient query values not required, a tag per interface, and no entries for the 405 fallbacks |
| `HandWrittenTests` | 1 | Over HTTP: a `[RemoteClient]` class with a generated and a hand-written method, the hand-written one calling an endpoint the app maps itself; the excluded method has no generated endpoint |
| `MethodNotAllowedTests` | 10 | With an error-page middleware (like the template's `UseStatusCodePagesWithReExecute`) and an endpoint of the app's own on a remote route: the wrong method gets 405, the right `Allow` list (four methods on one route, case-insensitive routes) and no error page, for POST, HEAD, PUT, DELETE and OPTIONS; the right method still reaches the endpoint; the app's own GET wins on its path; 400 and 415 still skip the error page; other paths still get it |
| `ClientOnlyTests` | 337 | A `char` given to a DTO's `long` or `decimal` property is its code; BAG032 where .NET uses the .NET type of a value held as `object`, an interface or a type parameter (`==`, constant patterns, `switch`, `Contains`/`IndexOf`, unboxing, casts to a derived type, `foreach (Derived d in bases)`), for array covariance (through `IList<T>` and `ICollection<T>` too, not to a `JsObject` call) and for a `switch` expression with no `_` arm over a `[Flags]` or duplicate-valued enum, while null tests and boxing still work; BAG031 for two `[ClientOnly]` classes of one name in referenced projects; `throw;` rethrows the exception caught after its variable is assigned; A list's element set after a value that shrank the list throws .NET's message; `/`, `%` and conversions that can't overflow are fine in a project that checks overflow; A finished task (`Task.Delay(0)`, `Task.CompletedTask`, `Task.WhenAll` of them, in a variable or through `ConfigureAwait`, a `Task.Delay` that has finished, and a `Task.WhenAll` that failed, or of finished tasks one of which failed, which throws at once; `_ = value` evaluates it) is awaited at once, `await` of a null task and `Task.WhenAll` of null throw as in .NET, a `JsObject` call's own errors keep their message and its `undefined` is null; BAG032 for a property whose accessors run code (in the project and compiled in another, a C# 13 partial property too), and for a computed property of a type compiled in another project; `?.` on null is null (a list's `Contains(null)`, a JSON body), `string.Join` with a null separator or items, `await` of a finished `Task.CompletedTask`/`FromResult`/`Delay(0)` goes on at once, null dereferences give .NET's message in a `catch`, `Console.WriteLine` writes .NET's text, an internal method's helper is internal; BAG031/BAG032 for a class named `Js`, a project that checks overflow, and a referenced `[ClientOnly]` class without its script; Compound assignments and `++` hold a target read through a call or an index once (`points[0].X += 4`, `Get().N++`, `a[i + 1] -= 2`), and `list[i] ??= v` that writes nothing leaves a `foreach` going; recording data types can be turned off (`BlazorAutoGenRecordClientData`), and then (or with `BlazorAutoGenEnabled` false) making, reading or sending them elsewhere is BAG032; Parity: `TestClient.Parity` runs twice, in .NET and as the generated JavaScript, and the text must match: strings (casing with the culture, one char for one; .NET's white space; padding; ordinal comparisons; `string.Join`), `Math` edges, nulls and `undefined`, a list changed during `foreach`, chars as numbers, enums wrapping by their size, casts from `double` (as .NET 10), struct copies, optional parameters, exception messages (framework defaults, `(Parameter 'x')`, app exceptions), `switch` locals, NaN patterns, JSON names that aren't identifiers, lone surrogates; constructors (bodies, `: this(...)` then the body, `: base(...)`, overridden auto-properties at several levels (another project's too), protected constructors of abstract bases, record structs, `= default` for a generic `T`, generic types, `new`-hiding and code overrides as BAG032, virtual and abstract properties read through the base type (another project's getters too, `base.Kind`, code over an auto-property), escaped braces in interpolated strings, record parameters read by initializers, structs zero-filled unless their own constructor runs), in the project and compiled in another; JSON read as System.Text.Json 10 reads it (the constructor it picks and its parameters, a private `[JsonConstructor]` from another project, required members checked before a constructor with parameters, get-only and private-setter properties left alone, names in any case and the last of two, properties named like JavaScript built-ins, unsigned numbers without a sign, too-large numbers in strings, lone surrogates, its paths) and written as it writes (its property order, `WhenWritingNull`/`WhenWritingDefault`, a float's digits, NaN refused); 20,000 objects that leave out properties read quickly; constructs JavaScript can't do as .NET does (culture-sensitive `StartsWith`, `JsonSerializer`, `case double.NaN`, named arguments whose order shows, operators the app defines) are each BAG032. Runtime errors in a method an attribute runs (a throw, a failed promise, a method the loaded script lacks) go to `BlazorAutoGen.onError` or the console, a throwing handler doesn't hide them, and a click without the script tag says what to add; the minified script keeps strings, templates, regular expressions and `- -`/`+ +` intact; the endpoint serves the same script Brotli- or gzip-compressed by `Accept-Encoding`, with `Vary`. Server and .NET code fail the build, never the browser: calls to a `[Remote]` method (on the interface or its implementation), the app's own methods, extension methods and static members, method groups and lambdas that reach them, `HttpClient`, `IJSRuntime` and file APIs, reading a computed DTO property, and `new` of a class with methods or a `[Remote]` interface are each BAG032 with the reason, and no script is served while one stands; plain data (settable, init-only and get-only auto-properties, `ToString` overrides, a record read but not created) still works. `[ClientOnly]`, run with Jint: toggling a class; `async`/`await` on the clipboard and `Window.Delay`, writing to the element (`this`) the attribute is on, `?.` stopping at a missing element; statements (`for`, `foreach`, `while`/`break`, `switch` on constants, switch expressions, relational and `and` patterns), integer division truncating, casts, constants and enums, text as .NET writes it (`null` is `""`, `True`/`False`); strings, lists, `Math`, lambdas, `try`/`catch (Exception)`/`finally`, `throw` expressions, private methods; DTOs with JSON names (`[JsonPropertyName]`, defaults and initializers for unset properties), records and `with`, `Http.GetJson`/`PostJson` with the `X-Blazor-AutoGen` header; `localStorage`, calls between classes, parameters named like JavaScript keywords and globals (`new`, `document`); `Event`, and `JsObject` for any global. Helpers: signatures without `Element`/`Event`, optional parameters and their defaults, private methods left out, literals escaped (`</script>`, quotes, U+2028) and culture-independent (`de-DE`, `fr-FR`); a helper's text runs the method. Diagnostics BAG031-BAG034 at real locations, every problem in a method reported at once with no script but the helpers kept; a referenced project's script served by the server; the pipeline step stays cached on an unrelated edit. Over HTTP: the script with its content type, `immutable` for the versioned URL, `no-cache` otherwise, 304 for the ETag, and still served when the remote endpoints and the fallback policy require a user |
| `ClientOnlyLinqTests` | 16 | LINQ against .NET running the same code: every operator and overload translated, their exceptions and messages (null arguments, empty sequences, `Single` with two, `ElementAt` out of range, `int` `Sum` overflow), NaN and nulls in `Min`, `Max`, `Sum`, `Average` and ordering, `StringComparer.Ordinal` and `OrdinalIgnoreCase`; queries lazy and run again (a list changed after the query was made, while it's enumerated, and through `Skip` and `Take`, which read it as it is; `Take` that stops reading, keys computed once per enumeration); `Last` from a list's end (`Range`, `Repeat`, `Skip` and `Take` of one) and in a sorted query's source order; C# 14's span `Contains` and `SequenceEqual` (an optional comparer left out, a collection expression for the span), and an array's span `IndexOf`, `LastIndexOf`, `StartsWith`, `EndsWith` and `Sort` (NaN, runs of items, comparers, a null array as empty, sorting during a `foreach`); `double` and `float` sorted with their NaNs moved first, as .NET does (`0` and `-0` in its order), `double?` without; `long` sorts refused; `Split` and `Trim` by chars (none is white space); struct items copied, a list of them still a list; a query given to `JsObject` is an array, also sorted, held as `object` or inside an object or array; `Select` then `Take` or `Skip` of a list read by index; a query sent as JSON is its items; what's refused (text ordered by the culture, structs and records found by value, other comparers, `OfType` that tests types, `Zip` to tuples, `ToLookup`, `long` sums, dictionaries other than `Dictionary` (a list of pairs is read by its `key` and `value`), dates ordered, a selected text's `Max` without a comparer, query syntax) |
| `ClientOnlyAuditTests` | 185 | An unsupported member or a static field is one clear error, and a class with errors doesn't break the script tag; An edit in a method's body doesn't translate the project's data types again, any other does, with the records a fresh run gives; What audits of `[ClientOnly]` found, each with the code that went wrong: arguments written `x!` or `(x)`, `c ? x : null` in text and copies, every browser member through `?.` as valid JavaScript, package structs and virtual getters that overflowed the compiler, C# 7.3 projects, types with methods and properties that aren't public in one project and compiled in another, `is` with a constant, numbers in languages that don't group four digits, an `async` `onError` that fails, a template's repeated placeholder, `Math.Round`, `List.Sort` (ties in .NET's order) and `TryParse` against .NET, what the generator writes being Hot Reload's to update, other projects passed as DLLs and as live projects (as an IDE does), the warning for data types of a project without the package, a private value nothing reads staying out of the script, and what random programs and random data types compared with .NET showed |
| `ClientOnlyMoreTests` | 27 | Members and syntax beyond the first set, each against .NET running the same code: `char`'s categories (letters, digits, white space, surrogates, the ASCII tests) and casing; `Uri.EscapeDataString` (half a surrogate pair); `IndexOf`/`LastIndexOf` from a start and for a count, `IndexOfAny`, their exceptions; `Split` with every count and option on strings of separators, empty entries and white space; `List`'s and `Array`'s `Find` family, `RemoveAll` (by .NET's steps), `ForEach` that changes the list, `GetRange`, `RemoveRange`, `InsertRange` of a query over the list itself, struct items copied, `Array.Sort` (NaN, comparers, a null array); ranges and `^` on strings, arrays and lists, out of range; `&`, `\|`, `^` on `bool` and `bool?` with both sides run; property, list, `var` and declaration patterns, `when`, and pattern cases in switch statements; `F`, `N`, `D`, `X`, `G`, `R` formats and alignment (ties to even, checked with a `toFixed` that rounds as browsers do, `-0`, 1e21 and up, `float`, hex of negative `short` and `sbyte`); `Dictionary` and `HashSet` (a removed key's slot reused, adding during a `foreach` throws and removing doesn't, `OrdinalIgnoreCase`, `TryGetValue`, `d[k]++`, set operations); `GroupBy`, `ToDictionary`, `ToHashSet`, `DistinctBy`, `MinBy`/`MaxBy` with null keys and NaN, `Union`/`Intersect`/`Except` and `By`, `Chunk`, `Cast`/`OfType`; what an audit found (struct copies in `Array.Fill`, `Array.Sort`, `TryGetValue`, `GetValueOrDefault`; `{ A.B.C: p }` with a null between; a set copied from a set keeping its gaps as .NET's does, by .NET's slot sizes; keys in messages, a `[Flags]` key by its flags' names; a `var` arm last) |
| `ClientOnlyRemoteTests` | 23 | A `[ClientOnly]` method's calls through `[Remote]` interfaces, run with the .NET clients and as JavaScript (in Node) against one server on a real port: the same requests (URL, query, body, headers) and results for every scalar, collection and date, routes, overloads, inherited and nested interfaces, `[RemoteException]`s, status codes, cancellation, streamed items; ordinary static classes on the way |
| `ClientOnlySameTests` | 1235 | Snippets run by .NET and as the script, whose texts must be the same: fields, captured primary-constructor parameters and statics; generic data types and methods; conversions and operators of the app's own, lifted ones too; records of one family; everyday members, dates and formats at their edges; types of another project; and what can't be the same, refused with its reason |
| `ClientScriptSizeTests` | 640 | The served script carries only the runtime helpers its methods use: one method that toggles a class gets none (1,713 bytes), the sample's methods 5,730, methods using nearly every helper 28,430 (with casing), each under a budget for its size and its size after Brotli; every helper, picked alone, comes with the helpers it names (run in strict mode); integers are written as text without the formatter of doubles, `-2147483648` included; the minifier drops only parentheses a number doesn't need and minifies template literals' expressions |
| `OutputCacheTests` | 1 | `[OutputCache]` on the implementation serves repeated GETs from the cache |
| `RemoteExceptionTests` | 12 | `[RemoteException]` types thrown again by the client with their message (a GET and a stream before its first item too); one after the answer began (a later stream item, a result that fails while written) is left alone, not problem details after a partial body; the most derived marked type wins and an unmarked subclass arrives as its marked base; filters see the rebuilt exception; the wire answer is problem details with status, message and type name; a file whose stream throws before writing is problem details, not a download; a content type set by middleware changes neither; unmarked exceptions stay a 500 without details |

Sample-app checks were done by hand in a browser; see [design.md §8](design.md#8-verification-that-was-done).

### Ported from the dotnet repos: 144 tests

`tests/Blazor.AutoGen.Tests/Ported/` (with types in `tests/TestClient/Ported/`). These are
scenarios from Microsoft's own test suites for the framework pieces the generated code relies on
or replaces, re-run against the generated proxy and endpoints. The original test code depends on
private test infrastructure, so it couldn't be copied as is; each file names its source tests.
They're MIT-licensed; see [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md).

| Class | Tests | Ported from | Covers |
| --- | ---: | --- | --- |
| `AspNetCoreJsonBodyTests` | 46 | aspnetcore `HttpRequestJsonExtensionsTests`, `HttpResponseJsonExtensionsTests`, `RequestDelegateCreationTests.JsonBody` | Every `HasJsonContentType` row (25) through a generated endpoint; unknown charsets → 415; UTF-16 transcoding; empty, `null`, malformed, wrong-shape and trailing-comma bodies → 400; wire options applied to reading; missing required members → 400; `application/json; charset=utf-8` responses; `null` results; camelCase and unescaped non-ASCII; 204 for no result; chunked request bodies; status-code pages (`UseStatusCodePagesWithReExecute`) don't rewrite remote errors |
| `HttpJsonClientTests` | 31 | runtime `HttpContentJsonExtensionsTests`, `JsonContentTests`, `HttpClientJsonExtensionsTests` | Requests are POST `application/json; charset=utf-8` with strict-readable numbers; any response media type is read, including `asdf/ghjk`; quoted and UTF-16 charsets; invalid charset → `InvalidOperationException`; `null` body → `null`; empty body → `JsonException`; web defaults on read; status codes (500/400/404 throw, 202/200 don't); `MaxResponseContentBufferSize`; `HttpClient.Timeout` → `TaskCanceledException` with `TimeoutException`; a body resent by a retrying handler; plus one test not ported: an HTML page with 200 says the call missed its endpoint |
| `SystemTextJsonConformanceTests` | 46 | runtime `System.Text.Json/tests/Common` (Required, InitOnly, Polymorphic, ExtensionData, NumberHandling, Ieee754, Constructor, Collection, NullableAnnotations, UnsupportedTypes) | Every value comes back exactly as two direct System.Text.Json round trips give it; required members; init-only visibility; polymorphic discriminators (and losing derived data without them); `object` → `JsonElement`; extension data; constructors and records; numbers at their limits and exact doubles; quoted numbers; NaN/Infinity default vs opt-in; dates, times, GUIDs, URIs, versions, chars, bytes, strings and enums; immutable, concurrent and generic collections; stack reversal; non-string dictionary keys; nullable annotations default vs opt-in; unmapped members; `JsonElement`/`JsonNode`; unsupported types, cycles and depth limits; the .NET 10 `JsonObject` extension-data bug |
| `AspNetCoreAuthorizationTests` | 21 | aspnetcore `AuthorizationMiddlewareTests`, `PolicyEvaluatorTests` | Default policy vs fallback policy; challenge vs forbid; claim and role requirements; scheme-limited `[Authorize]`; a failing scheme; custom `IAuthorizationPolicyProvider`; `IAuthorizationRequirementData` attributes on interface methods; `HttpContext` resource with the generated endpoint; an `AuthorizationPolicy` object on the group; the three policy-evaluator outcomes |

Not ported, because they test framework internals our code doesn't touch:
- authorization policy caching and `IAuthenticateResultFeature`;
- `IAsyncEnumerable` serialization internals (`StreamingTests` covers the generated streaming end to end);
- source-generated `JsonSerializerContext` internals (`StreamingTests` and `tests/AotSmoke` run calls with reflection off);
- `JsonContent` argument validation (the generated code never passes `null` types).

## Benchmarks

`benchmarks/Blazor.AutoGen.Benchmarks` (BenchmarkDotNet 0.15.2, .NET 10, Release). All
numbers come from one developer machine, so compare them with each other, not as absolutes.

### Generator: `GeneratorBenchmarks`

A project with N remote interfaces of 10 methods each, one type per file, measured both as a
server and as a client project.

- `FullRun`: a fresh build.
- `EditUnrelatedFile`: one IDE keystroke in another file.
- `EditImplementationBody`: a keystroke inside an implementation method.
- `EditUnrelatedFile_EmptyGenerator`: an attribute-driven generator that does nothing, on the
  same keystroke. It shows the floor Roslyn itself sets.

| Interfaces | Full build pass | Keystroke (unrelated) | Keystroke (method body) | Empty-generator floor |
| ---: | ---: | ---: | ---: | ---: |
| 1 | 0.3 ms | 0.09 ms | 0.11 ms | 0.01 ms |
| 10 | 1.6 ms | 0.21 ms | 0.23 ms | 0.02 ms |
| 100 | 16 ms | 1.7 ms | 1.8 ms | 0.14 ms |

Run this before and after any change to the generator. If `EditUnrelatedFile` regresses, typing in
the IDE gets slower for every user. [design.md §7](design.md#7-investigations-and-findings) lists
the regressions found this way and how each was fixed.

### Generator on a real project

The benchmarks use small synthetic projects. To see the cost in a real app, time the app's own
compile with the generator swapped:

1. Build the project with `-p:UseSharedCompilation=false -p:ReportAnalyzer=true -v:d` and copy the
   `csc.exe` command line for it out of the log.
2. Keep only the `Blazor.AutoGen.Generator` `/analyzer:` argument, point it at the generator dll
   you want to test, and add `/reportanalyzer`.
3. Run it from the project folder with `dotnet exec <sdk>/Roslyn/bincore/csc.dll @args.rsp`,
   alternating the old and new dll for a few rounds. Wrap it in `dotnet-trace collect` for a CPU
   profile.

Use a quiet machine. Another build running at the same time made one reading three times too high
(see [design.md §7](design.md#7-investigations-and-findings), "A large real project").

### Generated code: `RuntimeBenchmarks`

Hand-written minimal API endpoint plus `HttpClient` (the baseline), against the generated endpoint
and proxy. Measured over real Kestrel on loopback with a socket `HttpClient`, each benchmark in
its own process:

| | Mean | Allocated |
| --- | ---: | ---: |
| Hand-written, int | 103.0 µs | 6.2 KB |
| Generated, int | 104.8 µs | 6.4 KB |
| Hand-written, record | 105.3 µs | 6.5 KB |
| Generated, record | 106.7 µs | 6.8 KB |
| Generated, int, 2 filters | 105.9 µs | 7.9 KB |
| In-process call (server rendering) | 0.0005 µs | 0 |

Re-run after the filter path moved to one shared helper (0.1.0-preview.8, to make the download
smaller): generated int 104.2 µs / 6.4 KB, record 106.3 µs / 6.8 KB, int with 2 filters
106.2 µs / 7.9 KB. The same as above within the margin of error.

Re-run after the per-method descriptors (0.1.0-preview.10): hand-written int 100.9 µs / 6.2 KB,
generated int 102.8 µs / 6.3 KB, hand-written record 105.9 µs / 6.5 KB, generated record
106.5 µs / 6.8 KB, int with 2 filters 104.2 µs / 7.8 KB. Generated calls stay within 2% of
hand-written ones.

Re-run on 0.1.0-preview.13: hand-written int 76.1 µs / 6.2 KB, generated int 77.2 µs / 6.3 KB,
hand-written record 77.5 µs / 6.5 KB, generated record 80.1 µs / 6.7 KB, int with 2 filters
79.5 µs / 7.7 KB, in-process 0.0006 µs. Every case is faster than in earlier runs, so compare
cases within one run, not across runs. Generated calls are 1.5% (int) and 3.3% (record) slower
than hand-written ones, within the run's spread of about ±4 µs; they allocate 153 B and 275 B
more. BenchmarkDotNet reported the record and filter cases as bimodal.

The same benchmarks also run over the in-memory `TestServer` (`Kestrel = false`). Don't compare
those numbers: some cases there land in a slower mode from thread scheduling inside `TestServer`.
[design.md §7](design.md#performance-of-the-generated-code) describes how that was investigated.

### Download size: `benchmarks/Size/measure.ps1`

What the generated code adds to a Blazor WebAssembly download, compared with hand-written clients
in two styles. The script copies `samples/SampleApp.Client` three times:

* **generated:** the sample as it is: `[Remote]` interfaces and the generated proxies.
* **hand-written-minimal:** no `Blazor.AutoGen` at all. The same interfaces without `[Remote]`, and
  [`HandWrittenClients.cs`](../benchmarks/Size/HandWrittenClients.cs) instead: one-line methods
  that route every call through a few shared helpers. About the smallest client you'd write by hand.
* **hand-written-typical:** no `Blazor.AutoGen` either, and
  [`HandWrittenTypicalClients.cs`](../benchmarks/Size/HandWrittenTypicalClients.cs): one `async`
  method per call, each building its own `HttpRequestMessage`, checking the status with its own
  error message, and a request DTO per body method. The style many teams write.

All three make the same HTTP calls (same routes, methods, query strings and JSON bodies) and keep
the same models and four pages. The sample's call-log filter is removed from all, since a
hand-written app has no `IRemoteCallFilter`. Each is published in Release, trimmed as WebAssembly
apps are, and every file in `_framework` is compared raw, Brotli (`.br`) and gzip (`.gz`).

```powershell
pwsh benchmarks/Size/measure.ps1                     # publishes all three, then compares (a few minutes)
pwsh benchmarks/Size/measure.ps1 -ExtraMethods 300   # adds 300 methods to all three apps
pwsh benchmarks/Size/measure.ps1 -SkipPublish        # compares the last run's output again
```

Results on .NET 10 (after 0.1.0-preview.13: reflection-free JSON metadata, route parameters, streaming and files):

| Remote methods | Generated (Brotli) | Minimal (Brotli) | Typical (Brotli) | Generated vs minimal | Generated vs typical |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 11 | 3,029,450 B | 3,019,974 B | 3,018,799 B | +9,476 B (+0.31%) | +10,651 B (+0.35%) |
| 111 | 3,039,129 B | 3,023,383 B | 3,039,600 B | +15,746 B (+0.52%) | −471 B (−0.02%) |
| 311 | 3,053,518 B | 3,026,190 B | 3,074,319 B | +27,328 B (+0.90%) | −20,801 B (−0.68%) |

Uncompressed, generated against minimal: +16,882 B, +58,354 B, +150,002 B; against typical:
+17,906 B, −83,982 B, −301,582 B (−2.88%). gzip: against minimal +7,947 B, +19,099 B, +41,527 B;
against typical +10,248 B, −13,829 B, −59,035 B.

Only one file grows with the number of methods: the app's own `SampleApp.Client.wasm`. Brotli, at
11 and 311 methods: generated 26,380 B and 50,423 B, minimal 19,649 B and 25,754 B, typical
20,639 B and 76,188 B. Per extra method, after Brotli: **80 bytes generated, 20 minimal, 185
typical** (every `async` method compiles to its own state machine class, and each request DTO is a
record with its own members; the generated request types carry their own JSON metadata). The
generated code's fixed cost is about 9 KB (`Blazor.AutoGen.wasm` is 2.7 KB of it;
`System.Net.Http.Json.wasm` is 3.9 KB smaller with the generated code, other framework files 3.9 KB
bigger), so it breaks even with the typical style at about 105 methods. The helpers for streaming,
downloads, uploads and route parameters are generated only when a method uses them; the sample uses
none of them.

How the generated code got there (Brotli difference against the minimal style, same apps):

| Version | 11 methods | 311 methods | What changed |
| --- | ---: | ---: | --- |
| 0.1.0-preview.7 | +11,652 B | | First measurement. `netstandard.wasm` (+1,979 B) was downloaded only because the library targeted `netstandard2.0` alone; `Blazor.AutoGen.wasm` was 3,809 B |
| 0.1.0-preview.8 | +7,118 B | +28,055 B (+249,842 B uncompressed) | The library also targets `net8.0` and is marked `IsTrimmable`; the proxies share one generic helper for the filter path instead of an `async` method each |
| 0.1.0-preview.10 | +6,387 B | +17,941 B (+110,066 B uncompressed) | One descriptor per method (route, HTTP method, names, filter builder) instead of three fields, a cached lambda and ten arguments per call; public methods instead of explicit interface implementations, whose stored names repeat `Namespace.IInterface.`; no per-method label string; request classes with `[JsonInclude]` fields instead of auto-properties; short private member names |
| 0.1.0-preview.12 | +7,524 B | +19,004 B (+113,138 B uncompressed) | Grows: failed calls read the `detail` of a problem details body (through the serializer already in use; `JsonDocument` cost another 0.6 KB), and an HTML answer gets its own message. Fixed cost only; the cost per method is unchanged |
| 0.1.0-preview.13 | +7,520 B | +19,326 B (+113,650 B uncompressed) | Unchanged: the same as preview.12 within a few hundred bytes (59 bytes per method instead of 58) |
| After 0.1.0-preview.13 | +9,476 B | +27,328 B (+150,002 B uncompressed) | Grows: each request type carries its own System.Text.Json metadata so the client runs with reflection off (NativeAOT), about 21 bytes per method, and the JSON metadata helpers and resolver add about 1.7 KB fixed. Streaming, upload, download and route helpers are only generated when used |

Before preview.10, a breakdown of the 311-method assembly showed where the extra 247 KB
(uncompressed) went: 44 KB of method names (explicit interface implementations store
`Namespace.IInterface.Method`, and the filter lambdas repeated it), 36 KB of per-method label
strings, 20 KB of names of per-method fields, 53 KB of proxy method code (about 10 arguments for
the filter path at each call) and 11 KB of static setup code; plus 1,065 extra fields and 1,110
extra attributes, mostly from auto-properties and lambda caches.

**Per method:** `-ExtraMethods N` adds an `IBulkService` with N methods to both apps, cycling
through get by id (GET), search (GET with a query), create (POST), update (PUT) and delete (DELETE).
The hand-written copy gets a client that makes the same calls through shared helpers, the compact
way you'd write it by hand.

Run it after changing the client emitter: the proxies are the part that grows with the number of
methods.
