# User-facing issues in Blazor.AutoGen 0.1.0-preview.11, and the plan to fix them

Found by reading `src/` (generator, emitters, runtime library) and the README against what a user
actually hits. Already-documented limitations (streaming, route parameters, prerender double fetch,
BREACH, overload route pinning) are not repeated here unless the fix is cheap.

## Status

All items are handled on the `fix/user-facing-issues` branch. Where the fix differs from the plan
below, the table says why.

| # | Outcome |
| --- | --- |
| 1 | Fixed: BAG018 (generator) and BAG019 (MSBuild targets). Checked against the real package: a netstandard2.0 library went from 12 compile errors in generated code to one BAG018. |
| 2 | Fixed as planned (runtime). The compile-time info diagnostic was dropped: the runtime fix makes it unnecessary, and the startup warning from #3 covers the "not registered" case. |
| 3 | Changed: a **startup warning in the log**, not an exception. An existing test (and the README) support registering only some interfaces, so throwing would have broken working apps. |
| 4 | Fixed as planned. |
| 5 | Fixed as planned, plus a README section. |
| 6 | Fixed as planned (breaking, in the CHANGELOG). |
| 7 | Docs, as planned. |
| 8 | Narrowed to `text/html`: a ported conformance test pins that any other media type with a JSON body is read, as System.Net.Http.Json does. |
| 9 | Fixed with a new warning, BAG020, so it can be suppressed apart from BAG008. |
| 10 | Fixed as planned. |
| 11 | Fixed: BAG008, BAG010 and BAG015 look into public DTO members at any depth (cycle-safe, depth cap 8). |
| 12 | Fixed: `_` is escaped as `_1` before dots become `_`. Interfaces nested in generic types were already rejected by BAG005. |
| 13 | Fixed as planned. |
| 14 | No change: the template message has no content, so disposing it does nothing, and doing it would add an async state machine to every filtered call. |
| 15 | Docs, as planned. |

Severity: **High** = wrong behaviour, a security hole, or a cryptic build/runtime failure a normal
user will hit. **Medium** = a common footgun with a confusing symptom. **Low** = an edge case.

---

## High

### 1. The `netstandard2.0` build promises "older targets", but the generated code needs .NET 7/8
- **Where:** `src/Blazor.AutoGen/Blazor.AutoGen.csproj` (`net8.0;netstandard2.0`), README "Requirements".
- **What breaks:** the client code uses `HttpRequestMessage.Options`, `VersionPolicy`,
  `Headers.NonValidated` and `HttpRequestException(msg, inner, statusCode)` (.NET 5/6+). The server
  code uses `RouteGroupBuilder`, `MapGroup` and `Headers.Allow` (.NET 7+). A .NET 6/7 app, or a
  netstandard2.0 library that references DI + System.Net.Http.Json, gets the netstandard2.0 asset and
  then dozens of compile errors inside `Blazor.AutoGen.*.g.cs`.
- **Also:** the generator needs Roslyn 4.8 (.NET 8 SDK / VS 17.8). On older tooling it fails to load
  with CS8032 and emits nothing, so the user only sees "`AddRemoteServices` does not exist".
- **Fix:**
  1. Add a capability check (`HttpRequestOptions`, `RouteGroupBuilder`) in `RemoteGenerator.Initialize`.
     When missing, emit nothing and report a new error **BAG018** "Blazor.AutoGen needs .NET 8 or later
     in this project".
  2. Add `build/Blazor.AutoGen.targets` (and `buildTransitive`) with an `<Error>` when
     `$(MSBuildVersion)` < 17.8, so old tooling gets a clear message instead of CS8032.
  3. README "Requirements": say the netstandard2.0 build is only for contract libraries that don't
     generate code (or with `BlazorAutoGenEnabled=false`).
- **Test:** generator test compiling against a reference set without `HttpRequestOptions` expects BAG018
  and no source.

### 2. `[Authorize]` on the implementation is silently dropped when the implementation isn't discovered
- **Where:** `ServerEmitter.Emit` → `Metadata(..., implementation)`; `implementation` is only set for a
  class found in the **server project's own syntax** with exactly one implementation.
- **What breaks:** the implementation lives in a referenced `MyApp.Services` library, or there are two
  implementations (BAG009) and the user registers one by hand. Their class-level `[Authorize]` is not
  read and **the endpoint is anonymous**. The README mentions it in one sentence; users won't see it.
  It's a security hole that fails open.
- **Fix (runtime, small):** `AddRemoteServices` already registers a `WireJson` singleton. Store the
  `IServiceCollection` in it. In `MapRemoteServices`, for each interface, take the last
  `ServiceDescriptor` with `ImplementationType` and read its attributes instead of the compile-time
  guess. This covers hand registrations and other assemblies. If the descriptor only has a factory or
  instance, fall back to the compile-time type, and log a warning once.
- **Fix (compile time):** add info **BAG019** in the server project: "'IFoo' has no implementation in
  this project; register one yourself. Attributes on it are read only if it's registered before
  MapRemoteServices()". Covered by the runtime fix, but tells the user why nothing gets registered.
- **Test:** `AuthTests`: implementation in another assembly with `[Authorize]` and registered by hand →
  401 signed out.

### 3. A missing service registration only fails per request, with a bare 500
- **Where:** handlers call `GetRequiredService<IFoo>` on every request.
- **What breaks:** the implementation is in another project (not auto-registered, see #2) → the app
  starts fine and every call returns `HttpRequestException: 500`.
- **Fix:** in `MapRemoteServices`, check each interface with `IServiceProviderIsService`
  (`endpoints.ServiceProvider`) and throw `InvalidOperationException` at startup listing the
  unregistered interfaces and how to register them.
- **Test:** an app that maps without registering → startup throws with the interface name.

### 4. Renaming a parameter silently sends default values to the server (body methods)
- **Where:** server request classes (`ServerEmitter.EmitHandler` → `Shared.Properties`).
- **What breaks:** JSON property names are the parameter names. A WebAssembly bundle still cached in
  the browser (or an installed MAUI app) sends `{"customerId":5}` after the server renamed it to `id`.
  The server ignores the unknown property and calls the service with `id = 0`. No error anywhere. The
  README only covers this for overload *routes*.
- **Fix:** add `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` to the generated server
  request classes (STJ 8+). Old clients then get a 400 instead of silently wrong data. Mention it next
  to the README's "pin the routes of overloads" note.
- **Test:** `RoundTripTests`: posting an extra or renamed property → 400.

### 5. Server errors reach the client as a bare "500 InternalServerError"
- **Where:** `RemoteHttp.EnsureSuccess` (client) ignores the response body; the server handlers have no
  error mapping.
- **What breaks:** business errors (validation, "not found", conflict) can't reach the UI. Every user
  ends up writing a filter or wrapping results. A 400 from the generated code's own checks (bad JSON,
  missing query value) also comes back with no reason.
- **Fix (minimal, no new public API):**
  1. Server: write the 400/415 responses from `ReadAsync` and the query parsing as ProblemDetails
     (`Results.Problem`-shaped JSON with a `detail` naming the parameter).
  2. Client: in `EnsureSuccess`, when the content type is `application/problem+json`, read `title`/`detail`
     (capped at about 1 KB) into the `HttpRequestException` message. Keep the status code.
  3. README: a section "Returning errors to the client" showing `UseExceptionHandler` +
     `AddProblemDetails` (which ASP.NET Core already turns into ProblemDetails), plus the
     development-vs-production caveat about leaking exception messages.
- **Later:** add a `RemoteException` type only if users ask for typed errors.

---

## Medium

### 6. Method-name inference picks GET for collection parameters, then the URL hits Kestrel's limit
- **Where:** `RemoteGenerator.Build` → `InferMethod`; `Query()` accepts arrays and lists.
- **What breaks:** `GetByIdsAsync(List<Guid> ids)` becomes a GET by default (no opt-in needed). 300 GUIDs
  is about 12 KB of query string, past Kestrel's 8 KB `MaxRequestLineSize` and IIS limits → 414 or 404
  at runtime, only with real data.
- **Fix:** in `InferMethod` only (an explicit `[Remote(Method = Get)]` keeps its meaning), keep the method
  POST when any parameter is a collection. Report BAG017 with the reason "collections can make the URL
  too long". It changes the default verb for those methods, so it's breaking: put it in the CHANGELOG.

### 7. PUT, PATCH and DELETE are on by default, and some hosts block them
- **What breaks:** IIS with the WebDAV module, and some corporate WAFs and proxies, answer 405 to
  PUT/DELETE. Since preview.9, `UpdateAsync`/`DeleteAsync` use those verbs with no opt-in. Upgrading
  users on IIS see working POST calls turn into 405s.
- **Fix:** docs only. Add a troubleshooting entry to the README with the `web.config` WebDAV removal and
  the one-line `[assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)]` opt-out.

### 8. A non-JSON success response becomes an unexplained `JsonException`
- **Where:** `RemoteHttp.CallAsync`/`QueryAsync`/`SendAsync` read JSON without checking the content type.
- **What breaks:** a reverse proxy, a static host's SPA fallback or a login page answers 200 with HTML →
  "'<' is an invalid start of a value", with no hint which call or why.
- **Fix:** in the shared read path, catch `JsonException` and rethrow
  `HttpRequestException("Remote call I.M returned a body that isn't JSON (Content-Type: text/html) …", inner)`.
  Only the failure path pays for the check.

### 9. Interface and abstract DTOs pass the build and fail at runtime
- **Where:** `SurvivesJson` / BAG008.
- **What breaks:** `Task<IReadOnlyList<IProduct>>` or an abstract `Shape` parameter. The server
  serializes it fine, but the client throws "Deserialization of interface types is not supported"
  (or loses derived members). Only shows up once WebAssembly takes over.
- **Fix:** extend `Wire()` with a `FindDto` check: a user interface or abstract class type with no
  `[JsonPolymorphic]`/`[JsonDerivedType]` → BAG008 warning (new message text, or a new ID if you want
  it suppressible on its own). Framework collection interfaces stay allowed.

### 10. Test projects that reference the server inherit the generator and its warnings
- **What breaks:** a `WebApplicationFactory` test project gets the package transitively, is detected
  as a server, and reports **BAG009** for its own fakes (two fakes of `IWeatherService` is normal in
  tests). With `TreatWarningsAsErrors` the test build fails. `BlazorAutoGenEnabled=false` stops code
  generation but **not** this diagnostic, which is only about registration.
- **Fix:** skip BAG009 and BAG014 (both only about generated registrations and routes) when
  `BlazorAutoGenEnabled` is false. Feed `enabled` into the diagnostics step. README: add test projects
  to the "set it to false" list.

### 11. Nested DTO members aren't checked for JSON problems
- **Where:** `FindDto` looks at the type itself, array elements and generic arguments, not at the DTO's
  properties. A `Stack<T>`, a Newtonsoft-only attribute or `object` one level down (`Order.Lines[i].Meta`)
  gets no BAG008/BAG010.
- **Fix:** recurse into the data members of user DTOs, with a visited set (cycles) and a depth cap.
  Cache per type in the existing `WireCache`, so IDE cost stays flat.

---

## Low

### 12. Generated type names can collide
`SafeName = fullName.Replace('.', '_')`, so `My_App.IFoo` and `My.App_IFoo` both become `My_App_IFoo` →
duplicate-type errors in generated code. A nested interface in a generic class gives a name with `<`.
**Fix:** escape `_` as `__` before replacing dots (or append a short stable hash), and report BAG005 for
interfaces nested in generic types.

### 13. Unset GET/DELETE responses can be cached
GET endpoints send no `Cache-Control`. Browsers and proxies rarely cache them without validators, but
authenticated data shouldn't depend on that. **Fix:** set `Cache-Control: no-store` on GET responses
unless a later `IRemoteCallFilter`/endpoint filter changes it. One line in the query handler.

### 14. `RemoteCallContext.Request` is never disposed
The template `HttpRequestMessage` on the filter path is created per call and never disposed. It has no
content, so nothing is leaked today. **Fix:** dispose it after the pipeline completes. Skip if it
complicates filters that keep the context around.

### 15. Default `HttpClient` lifetime outside WebAssembly
`AddRemoteClients()` without `httpClient` creates `new HttpClient` per DI scope and never disposes it.
That's fine in WebAssembly (one scope), but a server-side host that calls another server with the proxies
gets a client per scope. **Fix:** docs: outside WebAssembly, pass an `IHttpClientFactory` client.

---

## Suggested order

| Step | Items | Why first |
| --- | --- | --- |
| 1 | #2, #3 | Security fail-open and a silent misconfiguration. Same code area (`MapRemoteServices`), small runtime change. |
| 2 | #4, #5 | Silent data corruption, and the most common support question. Server request class + `EnsureSuccess`. |
| 3 | #1 | Turns a page of compile errors into one diagnostic. Generator capability check + targets file. |
| 4 | #6, #7, #8 | Default-behaviour footguns. #6 is breaking, so ship it in one preview with a CHANGELOG entry. |
| 5 | #9, #10, #11 | Diagnostics coverage. |
| 6 | #12–#15 | Edge cases and docs. |

Each step: add the failing test first in `tests/Blazor.AutoGen.Tests`, then the fix, a CHANGELOG
"Since 0.1.0-preview.11" entry, and a README update where behaviour changes. A new diagnostic needs a
row in "Rules the generator checks" and an entry in `Diagnostics.ById`.
