# Contributing

Thanks for helping. Bug reports, ideas and pull requests are all welcome.

Read [docs/design.md](docs/design.md) first. It explains the generator pipeline, the generated
code and why things are the way they are. [docs/testing-and-benchmarks.md](docs/testing-and-benchmarks.md)
maps every test class to what it covers. Add a line to [CHANGELOG.md](CHANGELOG.md) under
"Unreleased" for any user-visible change.

Tests in `tests/Blazor.AutoGen.Tests/Ported/` port scenarios from dotnet/runtime and dotnet/aspnetcore. Keep the
source and license header at the top of each file, and list any new upstream source in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Build and test

```powershell
dotnet build Blazor.AutoGen.slnx
dotnet test Blazor.AutoGen.slnx
```

You need the .NET 10 SDK.

## Layout

| Path | What it is |
| --- | --- |
| `src/Blazor.AutoGen` | The `[Remote]`, `[RemoteClient]`, `[RemoteConvention]` and `[ClientOnly]` attributes, `RemoteFile`, `RemoteServerOptions`, the filter types, and `Browser/`: the browser API `[ClientOnly]` methods are written against (net8.0 and netstandard2.0). This project builds the NuGet package and packs the generator into `analyzers/dotnet/cs`. |
| `src/Blazor.AutoGen.Generator` | The incremental source generator (netstandard2.0, Roslyn 4.8). `JsTranslator.cs` turns `[ClientOnly]` methods into JavaScript; `ClientOnly.cs` checks those classes and writes their helpers and the served script. |
| `tests/TestContracts` | A plain shared contracts library. The generator must emit nothing here. |
| `tests/TestNamedContracts` | A contracts library with no `RemoteConvention`, so method names pick the HTTP method (the default) across projects. |
| `tests/TestClient` | Plays the `.Client` project: interfaces plus generated proxies. |
| `tests/Blazor.AutoGen.Tests` | Plays the server: implementations plus generated endpoints. It holds these test classes:<br>• `RoundTripTests`: payloads and hosting<br>• `AuthTests`: every auth setup<br>• `HttpClientTests`: custom `HttpClient`s, `IRemoteCallFilter`, cookies and token refresh<br>• `ConcurrencyTests`: thread safety<br>• `JsonTests`: wire JSON isolation, and Newtonsoft alongside System.Text.Json<br>• `GeneratorTests`: diagnostics, each project kind, and caching<br>• `RouteTests`: route naming, overloads, duplicates, controller conflicts and suggestions. Every route is checked to be identical on the client and the server.<br>• `RouteRuntimeTests`: the same routes over HTTP<br>• `HttpMethodTests`: GET, PUT, PATCH and DELETE over HTTP, query strings for every supported type<br>• `NamedMethodTests`: HTTP methods from method names, from another project<br>• `MethodNotAllowedTests`: 405 and `Allow` for the wrong method, behind status-code pages<br>• `CompressionTests`: `CompressResponses`<br>• `StreamingTests`: route parameters, `IAsyncEnumerable<T>`, `Stream` and `RemoteFile` downloads, uploads<br>• `ValidationAndDescriptionTests`: `ValidateRequests` and `DescribeEndpoints` (ApiExplorer)<br>• `HandWrittenTests`: `[Remote(Exclude = true)]` methods written in a `[RemoteClient]` class<br>• `ClientOnlyTests`: `[ClientOnly]` translation, run with Jint against a fake DOM; helpers, diagnostics and the script endpoint<br>• `ClientOnlyAuditTests`: what audits of `[ClientOnly]` found<br>• `ClientScriptSizeTests`: the script's size, and that it carries only the runtime helpers it uses<br>• `Ported/`: scenarios from dotnet/runtime and dotnet/aspnetcore test suites |
| `benchmarks/Blazor.AutoGen.Benchmarks` | Generator cost (full build and per keystroke) and per-call runtime cost against hand-written code. |
| `benchmarks/Size` | `measure.ps1`: the WebAssembly download with generated clients against two styles of hand-written ones. |
| `samples/SampleApp*` | The Interactive Auto template using the generator. |

## Benchmarks

```powershell
dotnet run -c Release --project benchmarks/Blazor.AutoGen.Benchmarks -- --filter *
```

Run them before and after any change to `RemoteGenerator.cs` or the emitters. If
`EditUnrelatedFile` regresses, IDE typing gets slower for everyone using the package.

## Seeing the generated code

```powershell
dotnet build tests/Blazor.AutoGen.Tests --no-incremental -p:EmitCompilerGeneratedFiles=true
```

The output goes to `obj/Debug/net10.0/generated/` in each test project. It's build output, never
committed; the README's "Where the generated code lives" section explains this for users.

## Guidelines

* Keep the pipeline model equatable: strings, value types and `EquatableArray<T>`, never
  symbols or syntax nodes. The test `Unrelated_edits_and_method_body_edits_do_not_regenerate`
  checks this.
* The model is rebuilt on every keystroke, so keep `Build()` cheap: compare symbol names rather
  than calling `ToDisplayString()` for checks.
* The build treats warnings as errors (`Directory.Build.props`), samples included.
* Generated code must compile as C# 12 and use `global::`-qualified names.
* A new unsupported shape gets a diagnostic (`BAG0xx`) in `Diagnostics.cs` and `Diagnostics.ById`, a
  line in `src/Blazor.AutoGen.Generator/AnalyzerReleases.Unshipped.md` (the build fails without it,
  RS2000), a row in the README table, and an `InlineData` case in `GeneratorTests`.
* Client proxies end up in the browser's download. After changing `ClientEmitter`, run
  `pwsh benchmarks/Size/measure.ps1` and compare with the numbers in
  [docs/testing-and-benchmarks.md](docs/testing-and-benchmarks.md#download-size-benchmarkssizemeasureps1).
  Prefer shared helpers in `RemoteHttp` over per-method code; put per-method constants in the
  method's `RemoteMethod` descriptor rather than in new fields or call arguments; avoid `async`
  methods and lambdas per proxy method (each compiles to its own class or cached field); and keep
  generated private names short, since every name is stored in the downloaded assembly.
* `[ClientOnly]` translation: a construct is either translated with the same result as in .NET or
  reported (BAG032) with the reason; never an approximation that compiles. A new .NET member goes in
  `JsTranslator.Builtins` (keyed by its signature), a new browser member in `src/Blazor.AutoGen/Browser`
  with a `[JsTemplate]`. Add a `ClientOnlyTests` case that runs it, not only one that reads the output.
  A runtime helper (`ClientOnly.Runtime`) starts its line with `const $name` and is referred to by its
  `$name`, so the bundle keeps it only where it's used; `ClientScriptSizeTests` checks the sizes.
* Keep pull requests small and focused, with a test that fails without the change.

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
