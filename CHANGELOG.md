# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

- **Added to `[ClientOnly]` methods:** `Math.Round`, `List.Remove`, `List.Sort` (ties end up in .NET's order), `int.TryParse` and
  `double.TryParse` with an `out` variable, `CompareTo` on numbers, chars and bools, `string.CompareOrdinal` and `string.Compare`
  with an ordinal `StringComparison`.
- **Fixed: a compiler crash with structs from packages.** A data type holding a package's struct that has a property of
  its own type (`Money.Negated`) overflowed the compiler's stack, in projects without any `[ClientOnly]` class too.
  So did a virtual property that makes an object of its own family (`virtual Money Negated => new Money(-V)`) and a very
  long expression in an initializer: `[ClientOnly]` code that needs such a type is now a build error, other code builds.
- **Fixed: data types' properties that aren't public** in `[ClientOnly]` methods: a `protected` or `internal` virtual one read
  as nothing, a `private` or `internal` one lost its initializer, and a base's shared its value with a derived type's of the
  same name. A base constructor that sets a get-only property a derived type overrides, or that is `private protected`,
  does what it does in .NET, and an object made inside another project's type has its own values. `[JsonInclude]` with a private setter on another project's type is the build error it is on the project's own.
- **Fixed: libraries on C# 7.3 build again.** The recorded initializers' file had `#nullable enable`.
- **Fixed: `Http.PostJson(url, item!)` and `(item)`** sent the object as it was, `[JsonIgnore]`d properties included.
  `double.Parse(s!, CultureInfo.InvariantCulture)` threw, and named arguments with `!` escaped the order check.
- **Fixed: `element?.SetData(...)` and `obj?.Set(...)`** wrote JavaScript that doesn't parse, which stopped the whole script.
- **Fixed: data types of another project that have methods** lost what their constructors and overrides do when read from
  JSON; so did a private `[JsonConstructor]` without parameters, and `internal` types shown with `[InternalsVisibleTo]`.
- **Fixed in `[ClientOnly]` methods:** `string.Empty`; `(n % 2) switch { ... }` and `s[0] is 'a' or 'b'` without a local;
  `o?.Handler(x)` on a delegate property; `{(ok ? n : null)}` in text and copies of structs written that way; `default`,
  `??=` and `o?.Total == null` on `long`, `decimal` and `Guid` properties; a `JsonElement` property; the text of a
  `float` halfway between two; `null` strings' `ToString()`; `order.Status is Status.Live`; C# 14's `element?.TextContent = text`;
  a `long` or `decimal` property given what a call returns as an `int`; `with` on a null record throws; a record argument
  whose property the initializer sets again still runs; a null `char?` cast to `byte?` or `short?` stays null.
- **Fixed: `double.Parse` in Italian, Spanish, Polish and Portuguese browsers** read no group separators (`"1.234,56"`), and
  took a space after the sign in French ones. An `async` `BlazorAutoGen.onError` that fails is logged with the error it
  was given, and an app's `[JsTemplate]` that writes a placeholder twice evaluates it once.
- **Changed: a DTO whose initializer makes a type with methods** (`Contact Contact { get; set; } = new();`) can be read, and
  an initializer that can't be translated says why in another project too.
- **Changed: BAG034** isn't reported in libraries and test projects. Turning the records of data types off
  (`BlazorAutoGenRecordClientData`) now also skips their cost on each edit.
- **Changed: a smaller `[ClientOnly]` script.** Casing takes the browser's mapping of each code point and carries only
  where .NET's differs (0.3 KB instead of 3.5 KB of tables), a class's methods call each other through `$C`, and the
  minifier drops a number's needless parentheses and minifies template literals' expressions: the script of methods
  using nearly every helper went from 32,400 bytes (9,484 with Brotli) to 27,957 (8,377).
- **Changed: JSON of properties `[ClientOnly]` methods can't use.** `long`, `decimal`, `Guid`, `Uri`, date and dictionary
  properties are checked when read and get .NET's defaults; sending them is a build error, but for `Guid` and `Uri`, as
  are `byte[]`, sets, stacks, enums over `long` and overrides under another JSON name. `JsonIgnoreCondition.WhenWriting`
  and `WhenReading`, `[SetsRequiredMembers]` and `IEnumerable<T>` read as System.Text.Json reads them. The usual
  initializers of such properties (`new()`, `0m`, `Guid.NewGuid()`, `DateTime.UtcNow`...) and `long` or `decimal`
  constructor parameters with a default are translated, as is a DTO's constructor that sets them from its parameters,
  and a method that sets them (`order.Id = Guid.NewGuid();`, `a.Total = b.Total;`). A `char` given to a `long` or `decimal`
  property is its code, not its text.
- **Fixed: `[ClientOnly]` exceptions, `??` and element writes.** An exception's actual value is written by its type (an
  enum's name, a float's digits), an app's exception classes evaluate each argument once and may have a primary
  constructor, `char? ?? int` is a number, and `a[i] = v` checks the index after `v`, which may throw first.
- **Fixed: a `char` in parentheses used as a number in a `[ClientOnly]` method** (`(ok ? c : d) - 'a'`, `(c ?? 'z') == 'x'`)
  threw in the browser. `sbyte` and `short` `/= -1` wrap, numbers have the signs and separators of Hebrew, Arabic, Persian
  and French as .NET has them, a `Js` helper keeps `params`, and the script loads in Safari before 16.4 when it sends text as JSON.
  `[new() { ... }]` builds with the .NET 8 SDK too, a null text or list throws before its arguments are checked, and
  `[.. l, F(), .. l]` copies `l` after `F` has run where .NET does. `q.X = F()` writes to the struct `q` holds once `F` has
  run, and a missing required property's message lists the names in .NET's order.

- **Added: `[ClientOnly]` methods, C# that runs in the browser as JavaScript** (opt-in). Mark a
  `static partial class` with `[ClientOnly]` and the generator translates its methods (a checked
  subset of C#, using the new `Blazor.AutoGen.Browser` types: `Dom`, `Element`, `Window`,
  `Clipboard`, `LocalStorage`, `Http`, `JsObject`...) to JavaScript, and adds a `Js` class whose
  methods write the `onclick="..."` call. The click runs in the browser alone: no SignalR message,
  no circuit, no WebAssembly, static pages included. `MapRemoteServices()` serves the script of
  every `[ClientOnly]` class the server can see at `_blazor-autogen/client.js`; add
  `<script src="@BlazorAutoGenScripts.Src"></script>` to `App.razor`. New rules BAG031-BAG034 report
  classes and code that can't run in the browser, including calls to `[Remote]` methods and other
  .NET code, which fail the build rather than the page. At runtime, an error in a method an attribute
  runs is reported (to `BlazorAutoGen.onError`, or the console) instead of left uncaught, and a
  missing script tag says what to add. The script is minified, carries only the runtime helpers
  its methods use (a class that only toggles a menu gets a 682-byte script), and is served Brotli-
  or gzip-compressed. The JavaScript does what .NET 10 does where the two languages differ (integer and
  float arithmetic, casts, text and culture, nulls, struct copies, constructors, exceptions and their
  messages), and what it can't do faithfully is a build error. JSON read in the browser is what
  System.Text.Json makes (the constructor it uses, names in any case, required members, lists), and a
  `PostJson` body is what it writes (its order, `[JsonIgnore]` conditions, no NaN), for types compiled in
  other projects too, whose initializers and constructors the generator records as
  `[assembly: ClientDefault]`. That record is the one change an app that doesn't use `[ClientOnly]`
  sees: a project that references Blazor.AutoGen gets one attribute per public data type initializer
  or constructor that runs code; `<BlazorAutoGenRecordClientData>false</BlazorAutoGenRecordClientData>`
  turns it off (leaving one record that says so: `[ClientOnly]` code in another project that makes,
  reads or sends those types is then a build error, as it is for a project with
  `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>`). Within `[ClientOnly]` code the translation is strict where JavaScript would differ:
  `Http.GetJson` throws where System.Text.Json would (a JSON value of the wrong kind, a null for a
  value that can't be null, a missing required property), and culture-sensitive
  `StartsWith`/`EndsWith`/`IndexOf`/`LastIndexOf(string)`, `JsonSerializer` and joining `object`
  items are build errors. A compound assignment or `++` on a target read through a call or an
  index (`points[0].X += 4`, `Get().Count++`, `a[i + 1] -= 2`) evaluates it once, as C# does, and `list[i] ??= v` changes the list (for a `foreach` over it) only when
  it writes. `?.` on null gives null (not JavaScript's `undefined`, which a list's `Contains(null)` and a
  JSON body tell apart), `string.Join` takes a null separator as none, an `await` of a
  finished task (`Task.CompletedTask`, `Task.Delay(0)`, a `Task.Delay` or `Task.WhenAll` that has finished, one that failed throwing at once, `await Task.FromResult(x)`; `_ = value` evaluates the value) goes on at once,
  `await` of a null task and `Task.WhenAll` with null throw as .NET does, a `catch` sees a null dereference with
  .NET's message, and `Console.WriteLine` writes .NET's text. A list's element is set after its value runs, as
  .NET's indexer does (`l[1] = Shrink(l)` throws when the list shrank). Integer arithmetic and conversions that can
  overflow in a project with `<CheckForOverflowUnderflow>true</CheckForOverflowUnderflow>` (not `/`, `%` or `(double)i`), a `[ClientOnly]` class named `Js` and a call into a
  `[ClientOnly]` class compiled without its script are build errors, as is a data type's property whose accessors run code
  (a partial property's implementing part too) and a computed property of a type compiled in another project (which records
  it), what needs a value's .NET type when it's held as `object`, an interface or a type parameter (`==`, constant
  patterns and `switch`, `Contains`/`IndexOf`, unboxing and casts to a derived type), array covariance (through `IList<T>`, `ICollection<T>` too), a `switch`
  expression with no `_` arm over a `[Flags]` enum or one with members of one value, and two `[ClientOnly]` classes of
  one name in a server's projects, `Contains`/`IndexOf` on anonymous types and classes that define `Equals`, `==` between
  delegates and finding them in a list, and two properties of one JSON name or one named `"__proto__"`; a string used as
  a sequence of `char` (`new List<char>(s)`, `AddRange`, `[.. s]`, `foreach` over `IEnumerable<char>`, `string.Join`)
  is its UTF-16 chars, `List.AddRange` takes any number of items (moving the list's version only when it adds), and a
  local named `Set` is renamed; a `foreach` variable and a collection expression's elements convert items as C# does
  (`foreach (int c in s)`, `int[] a = [c]`, `float[] f = [i]`), and an explicit conversion in a `foreach` is a build
  error, as are System.Text.Json attributes the browser's JSON doesn't follow (`[JsonDerivedType]`, a custom
  `[JsonConverter]`, `[JsonNumberHandling]`, `[JsonInclude]` on a field or a non-public accessor, a string enum converter on an enum
  read or written, JSON of a value held as `object`, an interface or a base class...). A call's arguments and an
  element write's value run before a null receiver or a bad index throws, as in .NET; `int.Parse`/`double.Parse` ignore
  trailing NULs and take group separators only among the integer digits; a collection expression of one spread of null
  throws what C# throws; initializers that run code run first, the derived type's before its base's; anonymous members
  of one JavaScript name, a `switch` or repeated pattern on a virtual property, `with` through a base whose derived
  record has a computed property, `Half`/`Int128`/`BigInteger` and the like, and another project's initializer it
  couldn't translate are build errors; initializers another project recorded run first too, and a write through a
  virtual getter reads it once, JSON names that are numbers
  or match ignoring case, and `Contains`/`IndexOf` on a class a derived class defines `Equals` in; `throw;` rethrows the exception caught after its variable is assigned; an internal
  method's `Js` helper is internal. The README notes that `Math.Sin`, `Cbrt` and the like may differ from .NET in the
  last bit.

## [1.1.0] - 2026-12-17

- **Added: `[RemoteException]`, the same exception in every render mode** (opt-in). Mark an
  exception type that is safe to show the caller; when a service throws it, the endpoint answers
  its status code with problem details carrying the message and the type's name, and the
  WebAssembly proxy throws the same type again, so `catch (MyException)` works in-process and in
  WebAssembly alike. Only the message travels, and the client only creates the marked types it was
  compiled with. A file, a stream or an `IAsyncEnumerable<T>` that fails before its first byte or
  item is caught too; an exception after the answer began is left alone rather than appended to a
  partial body. New rule BAG030 checks the marked types, including `required` members the
  `(string message)` constructor doesn't set. Apps that mark nothing see no change.

- **Documented: caching GET responses.** `[OutputCache]` on an interface method or the implementation
  already becomes endpoint metadata, like `[Authorize]`, so ASP.NET Core output caching works for
  the generated endpoints (HTTP calls only; in-process calls from prerendering and Interactive
  Server always run the service). The README shows it, and `HybridCache` in the service for
  caching that covers every render mode. A test checks that a cached endpoint runs the service once.

## [1.0.0] - 2026-12-03

The first stable version. It, and the release candidates and previews before it, are on NuGet:

- `Blazor.AutoGen` 1.0.0 (2026-12-03): the changes under "Since 1.0.0-rc.3" below: request validation
  (**behaviour change**: on by default), OpenAPI descriptions, `RemoteFile` downloads, hand-written
  client methods (`[Remote(Exclude = true)]` and `[RemoteClient]`), a security fix for factory
  registrations, and fixes for generated code that didn't compile.

- `Blazor.AutoGen` 1.0.0-rc.3 (2026-12-02): the changes under "Since 1.0.0-rc.2" below: security hardening
  (**behaviour change**: cross-site and same-site GET and DELETE requests, including from another
  subdomain, need the `X-Blazor-AutoGen` header the generated client sends, and undefined enum
  values in a query string or route are a 400; a CORS policy that lists its headers must allow
  `X-Blazor-AutoGen`, or every call from that origin fails), the `StrictAuthorization` option, and
  performance fixes.
- `Blazor.AutoGen` 1.0.0-rc.2 (2026-12-02): the changes under "Since 1.0.0-rc.1" below: a security
  fix (`[Authorize]` is checked for in-process calls too; **behaviour change** for code that relied
  on the gap, with `AuthorizeInProcessCalls = false` to turn it off), inherited interfaces, no unused
  proxies in libraries, and fixes for generated code that didn't compile.
- `Blazor.AutoGen` 1.0.0-rc.1 (2026-12-02), the first release candidate: the changes under
  "Since 0.1.0-preview.14" below, which settle the public API before 1.0.0 (**breaking**:
  `AddRemoteServices(o => ...)` takes a `RemoteServerOptions`, and `RemoteHttpMethods` is renamed
  `RemoteHttpMethodInference`). No public API was removed or renamed after it; 1.0.0 adds APIs and one behaviour change (validation on by default).
- `Blazor.AutoGen` 0.1.0-preview.14 (2026-12-01): the changes under
  "Since 0.1.0-preview.13" below: route parameters, streaming, file uploads and downloads,
  NativeAOT, and .NET 8 and 9 tested in CI (**breaking** for clients other than the generated one
  that post files: upload endpoints require the `X-Blazor-AutoGen` header).
- `Blazor.AutoGen` 0.1.0-preview.13 (2026-11-30): the changes under
  "Since 0.1.0-preview.12" below (**breaking** for apps that link to or embed a GET endpoint from
  another site: such requests now get 403 unless `refuseCrossSiteRequests: false` is passed).
- `Blazor.AutoGen` 0.1.0-preview.12 (2026-11-30): the changes under
  "Since 0.1.0-preview.11" below (**breaking**: unknown body parameters are a 400, and name-inferred
  GET/DELETE methods with a collection parameter stay POST; see the entries marked Breaking).
- `Blazor.AutoGen` 0.1.0-preview.11 (2026-11-30): the same code as
  preview.10, with the documentation under "Since 0.1.0-preview.10" below in the package's README.
- `Blazor.AutoGen` 0.1.0-preview.10 (2026-11-30): the changes under
  "Since 0.1.0-preview.9" below (a smaller generated client).
- `Blazor.AutoGen` 0.1.0-preview.9 (2026-11-30): the changes under
  "Since 0.1.0-preview.8" below (**breaking**: method names pick the HTTP method by default).
- `Blazor.AutoGen` 0.1.0-preview.8 (2026-11-30): the changes under
  "Since 0.1.0-preview.7" below.
- `Blazor.AutoGen` 0.1.0-preview.7 (2026-11-29): the fix under
  "Since 0.1.0-preview.6" below.
- `Blazor.AutoGen` 0.1.0-preview.6 (2026-11-29): the changes under
  "Since 0.1.0-preview.5" below.
- `Blazor.AutoGen` 0.1.0-preview.5 (2026-11-29): the fix under
  "Since 0.1.0-preview.4" below.
- `Blazor.AutoGen` 0.1.0-preview.4 (2026-11-29): the changes listed under
  "Since 0.1.0-preview.3" below.
- `Blazor.AutoGen` 0.1.0-preview.3 (2026-11-29): links point at the renamed GitHub repository.
- `Blazor.AutoGen` 0.1.0-preview.2 (2026-11-29), the first build under the new name.
- `InteractiveAutoCodeGen` 0.1.0-preview.1 (2026-11-29), the same code under the old name. It is
  superseded by `Blazor.AutoGen`.

**Since 1.0.0-rc.3** (1.0.0):

- **Added: request validation, on by default (behaviour change).** The endpoints check
  DataAnnotations before the service is called: attributes on the interface method's parameters
  (`[Range(1, 100)] int page`), and the attributes and `IValidatableObject` of the DTOs they carry,
  nested objects, collection items, dictionary values and the items of `IAsyncEnumerable<T>` parameters included. Only members JSON fills are checked
  (settable properties, constructor parameters, `[JsonInclude]` fields...), so a `[JsonIgnore]` or
  computed property with `[Required]` never fails a request. Rules on a positional record's parameters
  (`record Line([Range(1, 99)] int Quantity)`) count, as in MVC. A request that fails gets 400 with
  validation problem details (`errors` keyed by JSON path, such as `order.lines[1].quantity`), and
  the client's exception message lists them. In-process calls aren't validated. A request that breaks
  a DataAnnotations rule your DTOs already declare now gets 400 instead of reaching the service; turn it
  off with `AddRemoteServices(o => o.ValidateRequests = false)`.
  A request with more than `MaxValidatedObjects` (default 100,000) objects to check gets 400 rather
  than going through partly unchecked; raise it for bulk endpoints (it must be at least 1).
- **Added: OpenAPI descriptions (opt-in).** `AddRemoteServices(o => o.DescribeEndpoints = true)` puts
  the endpoints in ApiExplorer, so `AddOpenApi()`, Swashbuckle and NSwag describe them as they travel:
  route and query parameters, the JSON body object, multipart uploads, the result (204 for methods
  without one), and a tag per interface. By default they stay out of the document, as before.
- **Added: `RemoteFile` downloads.** Return `Task<RemoteFile>` (or `Task<RemoteFile?>`) to send a file
  name and content type with the bytes: they travel as `Content-Disposition` (with the UTF-8
  `filename*` form) and `Content-Type`, and the client's `RemoteFile` has them, with the length.
  The server always sends it as an attachment with `X-Content-Type-Options: nosniff`, so a file's
  content type (`text/html`, say) never makes a browser render it as one of the app's pages.
  `Task<Stream>` is unchanged.
- **Changed: a route value that can't be a path segment, or a null string inside a query-string
  collection, fails the returned task** (or, for `IAsyncEnumerable<T>`, the enumeration) with
  `ArgumentException`, instead of throwing from the proxy method. With filters it's checked after they ran, so a filter can fix the value; before, the
  call failed before any filter saw it. Code that awaits the call sees the same exception.
- **Added: `[Remote(Exclude = true)]` and `[RemoteClient]`.** Exclude leaves one method of a `[Remote]`
  interface out of the generated code (no endpoint, no client code). Its client side goes in an
  internal partial class marked `[RemoteClient(typeof(IMyService))]`, which becomes the interface's
  client and gets the generated methods, plus private `HttpClient` and `Services` properties for the
  ones you write. **BAG025** fails the build when an excluded method has no implementation there, with
  the signature to add; **BAG026** reports a `[RemoteClient]` class or an `Exclude` that can't work,
  including a method with the right parameters but another return type, or a non-public one where the
  generator writes a public one.
- **Added: analyzer release tracking.** The generator's diagnostics are listed in
  `AnalyzerReleases.Shipped.md` under Release 1.0.0, and the build fails if one is added or changed
  without an entry.
- **Fixed (security): a factory registration's class-level `[Authorize]` is enforced over HTTP.**
  With `AddScoped<IFoo>(sp => ...)` the endpoint can't read the class's attributes and used the class the
  generator found in the server project instead, so it was anonymous when the factory made another class
  (from another project, say) unless the attributes were on the interface (a startup warning said so). The endpoint now keeps the
  in-process check, which reads the real class, and answers 401 or 403 before it reads or validates the request. Registrations made after
  `AddRemoteServices()` or as singletons still only get the warning (or fail with `StrictAuthorization`).
- **Added: BAG028.** A remote interface member the generated code can't implement or send is an
  error instead of generated code that doesn't compile (or worse): a `Span<T>` or pointer parameter,
  an inherited `IDisposable`/`IAsyncDisposable` (the proxy would call the server when a DI scope ends,
  and any caller could dispose the service), a `new` method that hides one with another return type, a static abstract member, a re-abstracted
  base method, `[Remote]` on a default interface method (never remote: its body runs in WebAssembly),
  and a default method with the signature of a remote one that it doesn't hide (the call was
  ambiguous, or silently reached the default method).
- **Fixed: requirement attributes are enforced in-process.** The in-process check (prerendering,
  Interactive Server, factory registrations over HTTP) now applies ASP.NET Core 8's
  `IAuthorizationRequirementData` attributes too, as endpoints do, not only `[Authorize]`.
- **Fixed: default interface methods reach the class.** With the in-process check on, a remote
  interface's default method ran the interface's body even when the class had its own version. A
  `[RemoteClient]` class no longer gets a false BAG026 for a member named like a default method.
- **Fixed: a remote method named `AuthorizeAsync` or `Rule`** made the generated server code fail to compile.
- **Fixed (security): a factory class's `[Authorize(AuthenticationSchemes = ...)]` is checked with
  those schemes over HTTP.** The endpoint's in-process check used the request's default-scheme user, so
  a user signed in with another scheme passed. It now authenticates the policy's schemes, as the
  authorization middleware does: that user decides 401 or 403 and is the user the service sees, and
  authorization handlers get the request as their resource.
- **Fixed (security): BAG028 when a `new` method hides one with `[Authorize]`** (or `[AllowAnonymous]`,
  or a requirement attribute) that it doesn't repeat. The generated code reads the hiding method's
  attributes, so the hidden method's rule was silently lost. The same rule written another way
  (`[Authorize("P")]` and `[Authorize(Policy = "P")]`) counts as repeated.
- **Fixed (security): a default method hidden by a remote one** (`IB { Task E() => ...; }`,
  `I : IB { new Task E(); }`) skipped the remote method's `[Authorize]` for an in-process call through
  `IB`. It now goes through the remote method's check.
- **Fixed: uploads retried by a filter.** A filter that calls `next` again sent an empty body for a
  `Stream` argument. A seekable stream is now sent again from where the call found it; one that can't
  seek fails, as with a handler that resends.
- **Fixed: a filter that changes a route value and the URI** (adding a query, say) sent the path built
  from the original value. The path is now built from the arguments as the filters left them.
- **Fixed: a `:` in a route's first segment** (`[Remote("/books:search")]`, `"{id}:cancel"`) made every
  call of that proxy fail: the path parsed as an absolute URI. A filter that makes such a URI absolute
  gets the path rebuilt too.
- **Fixed: an upload with an `IAsyncEnumerable<T>` parameter** got 500 on every call; a body that
  can't be read into its type (an abstract or polymorphic value without `$type`) is 400, not 500; a
  `RemoteFile` name with control characters is sent without them instead of failing the response.
- **Fixed: generated code that didn't compile:** a `new` method hiding one with the same signature
  (only one declaration was implemented), and a remote method named `HttpClient` or `Services` with a
  `[RemoteClient]` class. Hiding a generic method (with other constraints), hiding that differs only in
  nullability, and a `[RemoteClient]` class that implements a hiding method explicitly compile too.
- **Added: BAG029 (warning)** for `[Remote]` on a class's method, which was silently ignored: it only
  works on an interface or an interface method.
- **Changed: a nullable query-string collection keeps `null` and empty apart (behaviour change).**
  `int[]? ids` sent as `null` arrives as `null` (it arrived empty), and an empty one arrives empty
  (sent as `ids=`). An empty nullable collection of strings arrives as `null`. Non-nullable collections
  are unchanged: missing is empty.
- **Fixed: BAG012 reads controller actions as MVC does.** Actions inherited from a base controller
  count; an override's own route attributes replace the base method's (and with none, it takes the
  first declaration's, not those in between); a `new` method leaves the base action in place;
  `[ActionName]` fills `[action]`; object's methods, `IDisposable.Dispose` and generic methods aren't
  actions.
- **Fixed: diagnostics.** Errors in methods inherited from another assembly (a route parameter that
  matches none, say) are reported at the interface; before, the interface was silently left out. BAG028
  also covers non-public (`protected`, `internal`) and by-reference (`ref Task`) members; BAG026 a
  `file`-local `[RemoteClient]` class; and a `file`-local implementation is no longer registered
  (the generated code can't name it). BAG024 reads the route the endpoint gets (an absolute method
  route, a convention's template).
- **Fixed: a `RemoteFile` from another origin keeps its name.** File responses send
  `Access-Control-Expose-Headers: Content-Disposition`, which a browser needs to show the header to
  a cross-origin client (without it, the name was null and an HTML file was refused).
- **Fixed: false BAG012 and BAG018 errors.** A controller action's template-less `[HttpGet]` next to
  `[Route("...")]` no longer counts as a route of its own, a controller catch-all (`{**path}`) no longer
  clashes with a remote `{parameter}`, a verb attribute with its own template (`[HttpPost("x")]`) no
  longer limits the action's `[Route]` to its method (false BAG012 for one method, none for the
  others, as MVC routes it), and a client library that never calls `AddRemoteClients()` gets
  no BAG018 for its older targets (a `netstandard2.0` contracts build).
- **Fixed: a service that reads the user in its constructor** (through `AuthenticationStateProvider`)
  failed with a 500 when called over HTTP with the in-process check on: the endpoint created it before
  handing over the request's user.
- **Fixed: record implementations are registered.** `AddRemoteServices()` registers a record class
  that implements a remote interface, as it does a class.
- **Release:** the release workflow publishes only a commit whose CI (every .NET, the AOT smoke test)
  passed.
- **Added: BAG027.** A remote interface that inherits one method from two unrelated interfaces is an
  error; it used to generate code that didn't compile. Re-declaring it with `new` makes it one method.
- **Fixed: generated code that didn't compile** for a method named like a keyword (`Task @lock()`),
  methods whose names matched generated members (`Guard`, `Get` next to `Get_Request`, `Find_2` next to
  `Find` overloads), and a server-only generic method with a class-type constraint returning `T?`.
- **Fixed: BAG012 also checks controller routes with parameters** (`orders/{id}`, `{id?}`), now that
  remote routes can have them too.
- **Fixed: client errors that answered 500.** A body past `MaxRequestBodySize` or too slow is 413 or
  408, a value a DTO's constructor or setter refuses is 400, and a refusal by the in-process
  `[Authorize]` check inside an endpoint call is 401 or 403. A download with a content type that
  doesn't parse goes out as `application/octet-stream`.
- **Fixed: the client's filter pipeline.** A filter that throws before awaiting fails the returned task
  (it threw from the call for methods without a result), and a filter result that doesn't fit the method
  fails with an `InvalidOperationException` naming it instead of a bare `NullReferenceException`.
- **Changed:** `RemoteCallContext`'s constructor is hidden from IntelliSense (only generated code calls
  it), and `RemoteFile` rejects a negative length. The package ships symbols (`.snupkg`).

**Since 1.0.0-rc.2** (1.0.0-rc.3):

- **Fixed (security): cross-site CORS fetches no longer reach GET and DELETE endpoints without the
  generated client's header.** A plain `fetch()` from another site ran a GET with the user's cookies
  (the browser only hid the answer). Cross-site and same-site GET and DELETE requests now need the
  `X-Blazor-AutoGen` header, which the generated client sends with every call; from another origin
  it makes the browser ask the app's CORS policy first. **Behaviour change** for other clients that
  call GET or DELETE endpoints cross-origin from a browser: send the header, or turn the check off
  with `RefuseCrossSiteRequests = false`. A generated client on another origin (a WebAssembly app
  hosted elsewhere) now also needs a preflight for GET and DELETE. **A CORS policy that lists its
  allowed headers (`WithHeaders(...)`) must add `X-Blazor-AutoGen`, or every call from that origin
  fails, POST, PUT and PATCH included**, since the client sends the header with every call
  (`AllowAnyHeader()` already allows it). Native apps (iOS, Android, .NET MAUI and Blazor Hybrid
  through `HttpClient`), curl and servers don't send `Sec-Fetch-Site`, so they aren't affected. The
  README's new "Calling the endpoints from other clients" section covers every kind of client.
- **Changed: an enum value the enum doesn't define is a 400** in a query string or route, unless the
  enum is `[Flags]`; so is a combination such as `Red,Green` for an enum that isn't `[Flags]`.
  **Behaviour change** for callers that sent undefined values on purpose.
- **Added: `RemoteServerOptions.StrictAuthorization`.** Throws at startup instead of logging a
  warning when `[Authorize]` can't be fully verified: a factory registration (the endpoint can't
  read the class's attributes, so it fails even with no `[Authorize]` in sight), or a singleton or a
  registration made after `AddRemoteServices()` whose methods have `[Authorize]` (in-process calls
  aren't checked). Off by default. Those registrations without any `[Authorize]` no longer warn
  either. Singletons are checked in `AddRemoteServices()`, so an app that never calls
  `MapRemoteServices()` (Interactive Server only) fails for them too; registrations made after
  `AddRemoteServices()` and factories are only checked by `MapRemoteServices()`.
- **Fixed: routes with `.` or `..` segments are BAG013.** The client resolved them away, the server
  kept them, so every call got 404.
- **Performance:** compressed responses are serialized into a pooled buffer instead of a new array
  per response; the generator walks each referenced assembly once instead of on every edit, and reads
  controllers without computing line positions.
- **Fixed:** the default `HttpClient` the proxies create (no `httpClient` factory) is disposed with
  its scope.
- **Sample and release:** the sample's sign-in database is created on first run instead of being in
  git, and its catalog limit holds under concurrent creates; the release workflow only publishes a tag
  that is on `main` and matches the project's `<Version>`.

**Since 1.0.0-rc.1** (1.0.0-rc.2):

- **Fixed (security): `[Authorize]` is now checked for in-process calls.** Prerendering and
  Interactive Server call the service directly, so the attributes protected only the HTTP
  endpoint, and a signed-out user of a Server-rendered page could call an `[Authorize]` method.
  `AddRemoteServices()` now wraps each implementation in a guard that applies the same rules to the
  AuthenticationStateProvider's user and throws `UnauthorizedAccessException`. Behaviour change for
  code that relied on the old gap (a background job calling an `[Authorize]` method, say):
  turn it off with `AddRemoteServices(o => o.AuthorizeInProcessCalls = false)`.
- **Added: inherited interfaces.** A remote interface may inherit interfaces, closed generic ones
  too (`IProductRepository : IRepository<Product>`); their methods are remote methods of it. BAG007
  is retired.
- **Changed: no unused proxies in libraries.** A library project that never calls
  `AddRemoteClients()` (a Razor class library with the interfaces and shared pages) no longer gets
  proxies, so `BlazorAutoGenEnabled=false` isn't needed there.
- **Fixed: generated code that failed to compile** for valid code: a server-only generic method
  using `T?`, a keyword namespace segment (`Repro.@event`), `dynamic` parameters (BAG008 still
  warns), `[Obsolete]` remote methods with warnings as errors, and GET parameters named `__q`.
- **Added: BAG023** (a private, protected or file-local remote interface, which the generated code
  can't use) and **BAG024** (two parameters that differ only in case, which failed on every call).

**Since 0.1.0-preview.14** (1.0.0-rc.1, settling the public API before a stable release):

- **Breaking: `AddRemoteServices()` takes an options object.** `AddRemoteServices(configureJson,
  compressResponses, refuseCrossSiteRequests)` is now `AddRemoteServices(o => ...)` with a
  `RemoteServerOptions`: `o.Json` (the wire JSON options, starting from the same defaults as before),
  `o.CompressResponses` and `o.RefuseCrossSiteRequests`. New settings can now be added without
  more parameters. Upgrade: `AddRemoteServices(WireJson.Configure)` becomes
  `AddRemoteServices(o => WireJson.Configure(o.Json))`, and `AddRemoteServices(compressResponses: true)`
  becomes `AddRemoteServices(o => o.CompressResponses = true)`. `AddRemoteClients()` is unchanged.
- **Breaking: `RemoteHttpMethods` is renamed `RemoteHttpMethodInference`**, so it no longer reads like
  `RemoteHttpMethod`. `RemoteConvention.HttpMethods` is now `HttpMethodInference`, and
  `RemoteHttpMethods.Post` is now `RemoteHttpMethodInference.AlwaysPost`. `FromName` is unchanged and
  is still the default (now also the enum's zero value). Upgrade:
  `[assembly: RemoteConvention(HttpMethods = RemoteHttpMethods.Post)]` becomes
  `[assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.AlwaysPost)]`.
- **Test projects build without setup.** A project that sees a referenced project's generated code
  through `InternalsVisibleTo` (a test project of the server or of the `.Client` project), and declares
  no `[Remote]` interfaces of its own, uses it
  instead of generating a second copy, which made every `AddRemoteServices()`, `MapRemoteServices()`
  or `AddRemoteClients()` call there ambiguous (CS0121). And BAG009 (several implementations of an
  interface) is only reported in a project that calls `AddRemoteServices()`, so fakes in a test
  project no longer break a build with `TreatWarningsAsErrors`.
- **New warning BAG022.** A project that declares `[Remote]` interfaces of its own still generates
  code for them, also when it can see a referenced project's generated code, so they don't go
  without endpoints or proxies. Its calls to the generated extensions are then ambiguous (CS0121), so
  BAG022, at each such interface, says why and how to fix it: declare the interface in the referenced
  project (or a library it references), or set `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>`.
- A test that used a 300 ms `HttpClient.Timeout` for a cold first call was flaky; it now warms up
  the endpoint first.

**Since 0.1.0-preview.13:**

- **Route parameters:** `{id}` and `{id:int}` in method and interface routes fill the path from
  the method's parameter of that name (an exact-case match first, else the one that matches ignoring
  case, as ASP.NET Core route values do). A name that isn't a simple parameter is the new **BAG021**;
  BAG013 now only rejects optional, default and catch-all parameters. Routes that differ only in
  parameter names are duplicates (BAG011); `{id:int}` and `{name}` aren't, since ASP.NET Core ranks the
  constrained one first. Number constraints (`int`, `long`, `float`, `double`, `decimal`) count as one,
  since `5` passes them all.
- **Streaming:** methods can return `IAsyncEnumerable<T>`. Items reach the client as the server
  produces them (the server flushes before waiting for the next item; Blazor WebAssembly response
  streaming is turned on per call), through filters too. A failure before the first item is a 500;
  a producer that takes over a second to start gets its 200 and headers then, so proxies don't give
  up waiting.
- **Downloads and uploads:** `Task<Stream>` results are the response body; `Stream` and
  `IBrowserFile` parameters upload as `multipart/form-data` (the service gets an `IBrowserFile` on
  the server too). A `Stream` argument stays open, as in-process; a seekable one is sent from where
  it was at the call, a non-seekable one only once. Upload endpoints require the client's `X-Blazor-AutoGen` header (CSRF).
- **NativeAOT and reflection-free JSON:** the generated request types carry their own
  System.Text.Json metadata and everything else goes through `JsonTypeInfo`, so a client with a
  source-generated context runs with reflection off. The generated client is checked by the trim and
  AOT analyzers, and CI publishes and runs a NativeAOT client (`tests/AotSmoke`). The endpoints'
  own problem details are written without reflection too. Cost: about 21 more bytes per method in
  the WebAssembly download (Brotli; about 80 instead of 59), and 1.7 KB fixed. Helpers for streaming,
  files and route parameters are generated only when used.
- **.NET 8 and 9 in CI:** the whole suite runs on .NET 8, 9 and 10
  (`dotnet test -p:TestTargetFramework=net8.0`). That found two problems, now fixed:
  - **Fixed: cookie authentication redirected remote calls on .NET 8 and 9.** A signed-out call got
    a 302 to the login page instead of 401 (`DisableCookieRedirect()` is .NET 10 only).
    `AddRemoteServices()` now answers remote endpoints with 401 and 403 there.
  - **BAG015 now warns on System.Text.Json 8 and 9 too:** they write `[JsonExtensionData] JsonObject`
    as invalid JSON, like 10.

**Since 0.1.0-preview.12:**

- **Security: GET and DELETE endpoints refuse cross-site requests that aren't CORS fetches** (403
  with problem details), using the browser's Fetch Metadata headers. A link, form, `<img>` or
  `<script>` on another site can no longer make a signed-in user's browser call a GET endpoint
  that changes data (CSRF: `SameSite=Lax` cookies still go with a cross-site link). The generated
  client, CORS fetches, typed URLs and non-browser clients are unaffected.
  `AddRemoteServices(refuseCrossSiteRequests: false)` turns the check off.
- **Security: `MapRemoteServices()` warns when `AddRemoteServices()` wasn't called** (once at
  startup, not per interface). Without it the class registered for an interface is unknown, so
  `[Authorize]` on a class registered by hand could be missed with nothing in the log.
- **Fixed: a route containing `"` broke the build** with errors in generated code. BAG013 now
  reports it, as it does for `\`.
- **Faster compression:** with `compressResponses: true`, large responses are compressed into a
  pooled buffer instead of a new, growing `MemoryStream` per request.
- The sample's open product writes are bounded (1,000 products, 100-character names, PUT only for
  existing products), and the CI workflows pin their actions to commit SHAs with a read-only token.

**Since 0.1.0-preview.11:**

- **Fixed: `[Authorize]` on an implementation the generator can't see was ignored.** When the
  implementation lived in another project, or the app registered a different class by hand, its
  class- and method-level attributes were not read, so the endpoints ran without them.
  `MapRemoteServices()` now reads them from the class DI actually resolves. A registration made with a
  factory still falls back to the class found in the server project, with a warning in the log.
- **`MapRemoteServices()` logs a warning for each `[Remote]` interface nothing registered**, since
  every call to it would fail with 500.
- **Breaking: an unknown body parameter is a 400.** A client built before a parameter was renamed
  (a cached WebAssembly bundle, an installed MAUI app) used to reach the service with `null` or `0`
  for it. Unknown properties inside your own DTOs are still ignored.
- **Errors say what went wrong.** The endpoints answer their own 400 and 415 errors with problem
  details naming the problem (which parameter, what JSON path), and the client adds the `detail` (or
  `title`) of any problem details response to its `HttpRequestException` message. With
  `AddProblemDetails()` and an `IExceptionHandler`, your own errors reach the caller the same way;
  see "Returning errors to the client" in the README.
- **Breaking: name-inferred GET and DELETE methods with a collection parameter stay POST** (BAG017,
  info), since a long list makes the URL longer than servers accept. `[Remote(Method =
  RemoteHttpMethod.Get)]` keeps one in the query string.
- **An HTML page in answer to a call** (a login or fallback page, a proxy) is reported as a call that
  missed its endpoint, instead of a `JsonException` about `'<'` or, for a method without a result,
  a call that silently did nothing.
- **BAG018 (error): targets without the .NET 8 APIs** the generated code uses get one diagnostic and
  no code, instead of a dozen compile errors in generated files (for example a netstandard2.0 library
  that references DI and `System.Net.Http.Json`).
- **BAG019 (build error): tooling older than the .NET 8 SDK / Visual Studio 17.8**, which can't load
  the generator, is reported by the package's new MSBuild targets instead of a missing
  `AddRemoteServices()`.
- **BAG020 (warning): interfaces and abstract classes** without `[JsonDerivedType]` or a
  `[JsonConverter]`, which System.Text.Json can write but not read back.
- **BAG008, BAG010 and BAG015 look inside DTOs**, at any depth: an `object`, tuple or stack property
  of a DTO is now reported too. Only members System.Text.Json sends count: public properties and
  `[JsonInclude]` members, not `[JsonIgnore]` ones, indexers or plain fields. Projects that
  build with warnings as errors may see new warnings.
- **`BlazorAutoGenEnabled=false` drops BAG009 and BAG014**, which are about code the project no
  longer generates (for example two fakes of one interface in a test project).
- **GET responses carry `Cache-Control: no-store`.**
- **Size:** the new failure messages and the HTML check add about 1.1 KB (Brotli) to the generated
  client's fixed cost, now about 8 KB; the cost per method is unchanged (about 58 bytes). The sample
  with 11 methods is +7.5 KB (+0.25%) against the leanest hand-written clients, and the generated
  client is smaller than one-`async`-method-per-call clients from about 80 methods on.
- **Fixed: interfaces whose full names differ only in `.` versus `_`** (`My_App.IFoo`,
  `My.App_IFoo`) generated two classes with the same name.
- **The size comparison now has two hand-written styles.** `benchmarks/Size/measure.ps1` also
  builds the sample with clients in the common style: one `async` method per call, each with its own
  `HttpRequestMessage`, status check and request DTO (`HandWrittenTypicalClients.cs`). Per method
  after Brotli it costs 182 bytes, against 58 for the generated code and 20 for the minimal style, so
  the generated client is smaller than it from about 70 methods on: 6.1 KB smaller with 111 methods,
  29.8 KB (342 KB uncompressed) with 311.

**Since 0.1.0-preview.10:**

- Documentation only; the code is unchanged. The README and the design doc explain why the generated
  types are sealed classes rather than structs, and the README and landing page show the preview.10
  benchmark run, hand-written and generated in the same run (int 100.9 vs 102.8 µs, record 105.9 vs
  106.5 µs).

**Since 0.1.0-preview.9:**

- **Smaller generated client, about 45% less per method.** With 311 remote methods the generated
  client added 28.1 KB to the Brotli download over hand-written clients (250 KB uncompressed); now
  17.9 KB (110 KB). For the sample's 11 methods: 7.1 KB → 6.4 KB (+0.21%). Each method costs about 38
  bytes after Brotli instead of 70. How:
  - Each method's route, HTTP method, parameter names and filter builder live in one descriptor
    object, created once, instead of three static fields, a cached lambda and ten arguments at
    every call.
  - Proxy methods are plain public methods. As explicit interface implementations their stored
    names were `Namespace.IInterface.Method` (explicit implementation is kept only where a name
    could clash, such as `ToString`).
  - Error messages are put together when a call fails, instead of storing a label per method.
  - Request classes use `[JsonInclude]` fields instead of auto-properties.
  - Generated private members have short names (`__m0`, `__R0`), with a comment naming the method.
  Behaviour, wire format and speed are unchanged: all tests pass, and calls take 102.8 µs (int) and
  106.5 µs (record) against 100.9 µs and 105.9 µs hand-written.
- `benchmarks/Size/measure.ps1 -ExtraMethods 300`: results for 11, 111 and 311 methods are in
  [docs/testing-and-benchmarks.md](docs/testing-and-benchmarks.md#download-size-benchmarkssizemeasureps1).

**Since 0.1.0-preview.8:**

- **Breaking: method names pick the HTTP method by default.** `RemoteHttpMethods.FromName` is now
  the default: `Get...`/`Find...`/`List...`/`Search...`/`Count...`/`Fetch...`/`Load...` methods are
  GETs (when every parameter fits in a query string), `Delete...`/`Remove...` DELETEs,
  `Update...`/`Replace...` PUTs and `Patch...` PATCHes. Their endpoints change from POST on upgrade:
  deploy the server and the WebAssembly app together, or keep the old behaviour with
  `[assembly: RemoteConvention(HttpMethods = RemoteHttpMethods.Post)]`. A `Method` on `[Remote]`
  still wins. Check that no read-named method changes data: with cookie authentication, another site
  can make a browser send a GET.
- **Size with 100 more methods:** `benchmarks/Size/measure.ps1 -ExtraMethods 100` adds 100 methods
  to both apps. With 111 methods the generated client adds 14.4 KB (0.48%) to the Brotli download
  over hand-written clients, about 73 bytes per method.
- 5 new tests (409 in total) for the default and the opt-out; the `TestNamedContracts` library now
  has no `RemoteConvention`, so its runtime tests cover the default across projects.

**Since 0.1.0-preview.7:**

- **Smaller WebAssembly download.** Measured against the same app with hand-written clients, the
  generated client added 11.7 KB (0.39%) to the sample's Brotli download; now 7.1 KB (0.24%):
  - The package targets `net8.0` as well as `netstandard2.0`, so .NET 8+ apps no longer download
    the `netstandard.wasm` facade (about 2 KB).
  - The library is marked trimmable (`Blazor.AutoGen.wasm` 3.8 KB → 2.8 KB).
  - Proxy methods share one generic helper for the filter path instead of an `async` method each
    (the proxies 5.3 KB → 3.8 KB). Calls through filters behave and perform the same: 106.2 µs and
    7.9 KB per call with 2 filters, against 105.9 µs and 7.9 KB before (real Kestrel, within noise).
- **New: `benchmarks/Size/measure.ps1`** publishes the sample client with generated and with
  hand-written clients and compares every downloaded file. Results and how to read them are in
  [docs/testing-and-benchmarks.md](docs/testing-and-benchmarks.md#download-size-benchmarkssizemeasureps1).

**Since 0.1.0-preview.6:**

- **Fixed: the wrong HTTP method now gets 405 with an `Allow` header.** In an app with
  `UseStatusCodePagesWithReExecute` (the Blazor template), routing's 405 was replaced by the error
  page: a 404 HTML page for a GET, or a 400 antiforgery error for a POST, because routing's 405 isn't
  an endpoint of the generated group and so didn't get its `SkipStatusCodePages`. `MapRemoteServices`
  now maps, for each remote route, a lowest-priority endpoint in the group that answers 405 for any
  other method. Endpoints of your own on the same path still win for their methods. The generated
  clients never sent the wrong method, so only other callers (curl, other services) saw it.
- 10 new tests (404 in total), with an error-page middleware and an endpoint of the app's own on a
  remote route. Checked in the sample app in a browser.

**Since 0.1.0-preview.5:**

- **New: GET, PUT, PATCH and DELETE endpoints.** `[Remote(Method = RemoteHttpMethod.Get)]`, or
  `[Remote(RemoteHttpMethod.Delete, "route")]`, on an interface (the default for its methods) or a
  method. POST stays the default. PUT and PATCH send the parameters as a JSON body like POST; GET
  and DELETE send them in the query string, formatted with the invariant culture so they round-trip
  exactly (dates in ISO 8601, `DateTime` keeps its `Kind`, enums by name, collections as repeated
  names). A missing or unparsable value gets 400, another HTTP method 405. Filters see the method
  and their argument changes reach the query string.
- **New error:** BAG016 for a GET or DELETE parameter that can't travel in a query string (a DTO, a
  dictionary, `int?[]`...).
- **New, opt-in (on by default since 0.1.0-preview.9): HTTP methods from method names.**
  `[assembly: RemoteConvention(HttpMethods = RemoteHttpMethods.FromName)]` makes Get, Find, List,
  Search, Count, Fetch and Load methods GET, Delete and Remove DELETE, Update and Replace PUT, and
  Patch PATCH. GET and DELETE need every parameter to fit in a query string; otherwise the method
  stays POST and the new info diagnostic BAG017 says why. An explicit `Method` always wins.
  `RemoteConvention` has a new parameterless constructor for using this without a route template.
- BAG011 now allows the same route for different HTTP methods, and BAG012 checks controller actions
  per HTTP method (`[HttpGet]`, `[HttpPut]`, `[HttpPatch]`, `[HttpDelete]`, `[AcceptVerbs]`, and
  actions with no verb, which take any) instead of only POST.
- **New, opt-in: response compression.** `AddRemoteServices(compressResponses: true)` compresses
  remote endpoint responses of 1 KB or more with Brotli, or gzip, for clients that send
  `Accept-Encoding`; only those endpoints, over HTTPS too, with `Vary: Accept-Encoding`. Off by
  default because of BREACH; the README's "Smaller responses" section covers the risk, when to use
  it, and why there's no automatic single-letter property naming.
- **Sample:** a Products page backed by `IProductService` covers every scenario: GET with query
  parameters, POST with a DTO, PUT, PATCH, DELETE behind `[Authorize]`, methods from names (the
  Weather page's calls are now GETs too), compressed responses, and an `IRemoteCallFilter` that logs
  each call's HTTP method. Checked in a browser running the WebAssembly app.
- 86 new tests (394 in total), including every supported query type over real HTTP, raw requests
  as other clients would send them, filters on GET, `[Authorize]` on GET and DELETE, a contracts
  library using `RemoteHttpMethods.FromName` across projects, and compression with filters and
  custom JSON options.

**Since 0.1.0-preview.4:**

- **Fixed: `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>` was ignored in projects that get
  the package only through a project reference.** The generator reaches those projects (a MAUI or
  WPF app referencing a shared library, say), but the props that make the switch readable were
  only in `build/`, which doesn't flow. They are now in `buildTransitive/` too. Found in the
  production-app trial, where the MAUI app got unused proxies it couldn't turn off.
- README: the generator does run in projects that only reference a library using the package; the
  old text said it doesn't.

**Since 0.1.0-preview.3:**

- Tried on a large production Blazor Web App (WebAssembly, MAUI and WPF hosts). The README's new
  "Adding it to an existing app" section covers what came up: remove the old client registration,
  set `<BlazorAutoGenEnabled>false</BlazorAutoGenEnabled>` in a shared library that references DI,
  and extend `/api/*` rate limiting to `/_remote/*`.
- The generator scans classes for implementations and controllers only in server projects, skips
  the controller scan without MVC, and no longer reads the attributes of framework interfaces
  (`IDisposable`, `IEquatable<T>`...) when looking for `[Remote]`.
- Tests for controllers marked only through a base class's `[Controller]`, and partial
  controllers whose attributes are on the other part.

**Renamed from InteractiveAutoCodeGen to Blazor.AutoGen.** The package ID, assemblies and
namespaces are now `Blazor.AutoGen`. The MSBuild switch is `<BlazorAutoGenEnabled>`, and
diagnostic IDs use the `BAG` prefix (`IACG011` is now `BAG011`).

### What it does

You write a `[Remote]` interface and one server implementation. The generator writes the
WebAssembly `HttpClient` proxy, the minimal API endpoints and the DI registrations for both sides.
[docs/design.md](docs/design.md) explains how.

### Added: authoring and wiring

- `[Remote]` on an interface makes every method remote. On a method, it makes only that method
  remote; the others stay server-only and throw `NotSupportedException` if called from WebAssembly.
- `AddRemoteClients()` (client), and `AddRemoteServices()` with `MapRemoteServices()` (server),
  generated as `internal` extension methods in each project.
- Each project gets the right code for what it references:
  - **ASP.NET Core server:** endpoints and registrations.
  - **WebAssembly or other DI client:** proxies.
  - **Plain contracts library:** nothing.
- **.NET MAUI Blazor Hybrid** (and WPF / WinForms Blazor Hybrid) apps get proxies too. There
  `AddRemoteClients(httpClient)` requires the `HttpClient`, because `NavigationManager.BaseUri`
  inside a WebView is `https://0.0.0.0/`, not the server. The same applies to plain DI clients:
  a missing `HttpClient` is now a compile error instead of an `InvalidOperationException` at the
  first call.
- Interfaces can live in the `.Client` project, in a shared contracts library, or in the server
  itself. Interfaces from referenced assemblies are picked up.
- Supported return types: `Task`, `Task<T>`, `ValueTask`, `ValueTask<T>`.
- `CancellationToken` parameters flow from client to server (`HttpContext.RequestAborted`).
  They aren't serialized.

### Added: routes

- `[Remote("api/orders")]` on an interface sets a prefix for all its methods.
- `[Remote("recent")]` on a method sets a route relative to that prefix; a leading `/` or `~/`
  makes it absolute.
- `[assembly: RemoteConvention("api/[service]/[method]", Casing = ..., StripAsyncSuffix = ...)]`
  names every interface in an assembly, for example to match MVC controllers.
  - Casings: `AsIs`, `LowerCase`, `KebabCase`.
  - `[controller]` and `[action]` work as aliases.
- Overloaded methods each get a route, with their parameter names appended
  (`FindAsync-name`, `FindAsync-id-page`).
- Routes are matched case-insensitively, as ASP.NET Core does.

### Added: authorization

- Generated endpoints are ordinary ASP.NET Core endpoints and use the app's own authentication
  and authorization.
- Endpoint metadata comes from attributes on:
  - the interface method,
  - the implementation class,
  - the implementation method.
- The route group returned by `MapRemoteServices()` takes conventions such as
  `.RequireAuthorization()`, and fallback policies apply.
- Signed-out calls get 401 and forbidden calls 403, never a 302 to the login page
  (`DisableCookieRedirect`).
- Services can inject `AuthenticationStateProvider` and see the current user in-process and over
  HTTP.

### Added: client pipeline

- `IRemoteCallFilter`, `RemoteCallDelegate` and `RemoteCallContext`: middleware for proxy calls.
  Filters run in registration order and can:
  - change arguments,
  - set headers and request options,
  - short-circuit the call or replace the result,
  - catch exceptions and retry,
  - replace the cancellation token.
- `AddRemoteClients(httpClient: ...)` takes any `HttpClient`: a named `IHttpClientFactory`
  client, custom handlers, a timeout, or a base address with a path. The default points at
  `NavigationManager.BaseUri`.
- Each send builds a new request message, so retrying from a filter or a refresh handler is safe.
- Failed calls throw `HttpRequestException` with `StatusCode` set.

### Added: JSON

- The wire format is System.Text.Json with web defaults on both sides, kept separate from the
  app's global JSON settings (`ConfigureHttpJsonOptions`, MVC with Newtonsoft).
- `AddRemoteClients(configureJson: ...)` and `AddRemoteServices(o => ... o.Json ...)` customize it.
  Configure both the same way.
- Configuring only one side gives a clear 400, never silently wrong data.

### Added: diagnostics

All diagnostics point at real source locations, so `#pragma warning disable` and
`.editorconfig` severities work.

Diagnostics BAG001 to BAG029; the README's [rules table](README.md#rules-the-generator-checks) lists
each one with its severity. BAG003 (overloads) and BAG007 (inherited interfaces) existed during
development and were retired.

### Added: project

- MIT license, README, CONTRIBUTING, this changelog, [docs/design.md](docs/design.md) and
  [docs/testing-and-benchmarks.md](docs/testing-and-benchmarks.md).
- `samples/SampleApp`: the stock `dotnet new blazor -int Auto -au Individual` template, with
  Weather backed by `IWeatherService`. It shows both render paths and the `[Authorize]` method.
- 652 tests (xUnit), 144 of them ported from dotnet/runtime and dotnet/aspnetcore, and a BenchmarkDotNet project.
- GitHub Actions CI: build, test and pack on every push to main and every pull request. Pushing a `v*` tag
  publishes to nuget.org ([docs/publishing.md](docs/publishing.md)).
- `Directory.Build.props` treats warnings as errors in every project, the samples included.

### Verified against dotnet's own tests

140 test scenarios ported from dotnet/runtime and dotnet/aspnetcore (MIT; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)) now run against the generated code:

- **ASP.NET Core JSON request and response tests (46):** every `HasJsonContentType` row, charsets
  and UTF-16 transcoding, empty or malformed bodies, response content type and escaping.
- **System.Net.Http.Json client tests (27):** response media types and charsets, `null` and empty
  bodies, status codes, `MaxResponseContentBufferSize`, `HttpClient.Timeout`, resending bodies.
- **System.Text.Json tests (46):** required members, init-only properties, polymorphism, extension
  data, numbers at their limits, special values, collections, non-string dictionary keys,
  nullable annotations, unsupported types, cycles and depth. Each value is checked to come back
  exactly as a direct System.Text.Json round trip gives it.
- **ASP.NET Core authorization middleware tests (21):** default vs fallback policy, claims and
  roles, schemes, custom policy providers, `IAuthorizationRequirementData` attributes, resources,
  policy objects, and policy-evaluator outcomes.

Fixed as a result:

- **Unknown request charsets now get 415.** A body with `Content-Type: application/json;
  charset=invalid` passed the JSON check, then made ASP.NET Core throw
  `InvalidOperationException`, so the caller got a **500**. It now gets 415.
- **Responses no longer escape non-ASCII text.** Generated endpoints now use the same encoder
  defaults as ASP.NET Core minimal APIs, so text like `"我在北京"` is written as-is instead of as
  `\u` escapes.
- **New warning:** BAG015 for `[JsonExtensionData] JsonObject`. On .NET 10.0.15 it serializes as
  `{"Id":1,{"nested":true}}`, which is invalid JSON. This was reproduced in a standalone program and
  is fixed in .NET 11.0.0.
- **BAG008 now flags stacks.** System.Text.Json writes a stack top-first and pushes items back in
  that order, so the receiving side gets the order reversed.
- **Error responses are no longer replaced by HTML pages.** This one was found by re-checking the
  sample app after the ports. The Blazor template's `UseStatusCodePagesWithReExecute("/not-found")`
  re-ran every empty error response through the not-found page, so API callers got
  400 + HTML instead of 415, 400 or 500. Generated endpoints now carry ASP.NET Core's
  `SkipStatusCodePagesAttribute`.

### Performance

An optimization pass, profiled with `dotnet-trace` and measured with BenchmarkDotNet:

- **Generator, per IDE keystroke:** 1.7 ms instead of 3.1 ms with 100 interfaces (−45%), and 797 KB
  allocated instead of 1,707 KB (−53%). This came from:
  - span-based model equality;
  - LINQ-free model building;
  - per-symbol caches shared across a compilation.
- **Generated client:** a fast path when no filters are registered (typed request and read, no
  boxing or context), cached route `Uri`s, and non-async proxy methods. Allocations per call are
  now within 2–4% of hand-written code, down from 13–16% more.

### Removed

- The original root project: the stock Interactive **Server** template, with no WebAssembly
  project. It had no custom code and was replaced by the Interactive Auto sample.

### Known gaps

- Route parameters must be single required values (no optional, default or catch-all ones).
- Streaming is server to client only; class-first authoring isn't supported.
