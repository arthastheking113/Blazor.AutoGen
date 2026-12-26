using Blazor.AutoGen.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Blazor.AutoGen.Tests;

/// <summary>The kinds of project the generator can find itself in, from what they reference.</summary>
public enum ProjectKind
{
    /// <summary>Plain class library: only the base class library. Shared contracts live here.</summary>
    Contracts,
    /// <summary>A non-Blazor client (console, MAUI, WinForms): base library + Microsoft.Extensions.*.</summary>
    PlainClient,
    /// <summary>A Blazor WebAssembly / .Client project: + Components, Authorization, JSInterop.</summary>
    BlazorWasm,
    /// <summary>An ASP.NET Core server project (Blazor Web App, Web API): the full shared framework.</summary>
    Server,
}

public class GeneratorTests
{
    internal static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.CSharp12);

    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using Blazor.AutoGen;

        """;

    internal static IEnumerable<MetadataReference> References(ProjectKind kind)
    {
        var all = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        bool Core(string p) => p.Contains($"{Path.DirectorySeparatorChar}Microsoft.NETCore.App{Path.DirectorySeparatorChar}");
        string Name(string p) => Path.GetFileName(p);
        // The shared framework, or a newer NuGet copy of one of its assemblies that the test app carries itself.
        bool AspNet(string p) => p.Contains($"{Path.DirectorySeparatorChar}Microsoft.AspNetCore.App{Path.DirectorySeparatorChar}")
                                 || (!Core(p) && (Name(p).StartsWith("Microsoft.Extensions.") || Name(p).StartsWith("Microsoft.AspNetCore.") || Name(p).StartsWith("Microsoft.JSInterop")));

        var picked = all.Where(p => kind switch
        {
            ProjectKind.Contracts => Core(p),
            ProjectKind.PlainClient => Core(p) || (AspNet(p) && Name(p).StartsWith("Microsoft.Extensions.")),
            ProjectKind.BlazorWasm => Core(p) || (AspNet(p) && (Name(p).StartsWith("Microsoft.Extensions.")
                || Name(p).StartsWith("Microsoft.AspNetCore.Components") || Name(p).StartsWith("Microsoft.JSInterop")
                || Name(p) is "Microsoft.AspNetCore.Authorization.dll" or "Microsoft.AspNetCore.Metadata.dll")),
            _ => Core(p) || AspNet(p),
        });
        return picked.Append(typeof(RemoteAttribute).Assembly.Location).Distinct().Select(p => MetadataReference.CreateFromFile(p));
    }

    internal static CSharpCompilation Compile(string source, ProjectKind kind, bool nullable = true, IEnumerable<MetadataReference>? extra = null, string name = "Test") =>
        CSharpCompilation.Create(name,
            [CSharpSyntaxTree.ParseText(Usings + source, ParseOptions, path: "Source.cs")],
            References(kind).Concat(extra ?? []),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: nullable ? NullableContextOptions.Enable : NullableContextOptions.Disable));

    internal static GeneratorDriver Driver() => CSharpGeneratorDriver.Create(
        [new RemoteGenerator().AsSourceGenerator()],
        parseOptions: ParseOptions,
        driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    private static Compilation RunClean(CSharpCompilation compilation)
    {
        Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
        Assert.Empty(generatorDiagnostics);
        var problems = output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error
                        || (d.Severity == DiagnosticSeverity.Warning && d.Location.SourceTree?.FilePath.EndsWith(".g.cs") == true))
            .ToList();
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        return output;
    }

    private static string? Generated(Compilation output, string suffix) =>
        output.SyntaxTrees.FirstOrDefault(t => t.FilePath.EndsWith(suffix))?.ToString();

    // ---- Diagnostics ----

    [Theory]
    [InlineData("BAG001", "[Remote] public interface I { int M(); }")]
    [InlineData("BAG002", "[Remote] public interface I { Task M<T>(); }")]
    [InlineData("BAG004", "[Remote] public interface I { Task M(ref int a); }")]
    [InlineData("BAG004", "[Remote] public interface I { Task M(out int a); }")]
    [InlineData("BAG005", "[Remote] public interface I<T> { Task M(); }")]
    [InlineData("BAG006", "[Remote] public interface I { int P { get; } Task M(); }")]
    [InlineData("BAG006", "public interface I { event EventHandler E; [Remote] Task M(); }")]
    [InlineData("BAG008", "[Remote] public interface I { Task<object> M(); }")]
    [InlineData("BAG008", "[Remote] public interface I { Task<(int, string)> M(); }")]
    [InlineData("BAG008", "[Remote] public interface I { Task<System.IO.MemoryStream> M(); }")] // only Task<Stream> itself is sent as the body
    [InlineData("BAG008", "[Remote] public interface I { Task<System.Linq.IQueryable<int>> M(); }")]
    [InlineData("BAG008", "[Remote] public interface I { Task M((int, int) point); }")]
    [InlineData("BAG008", "[Remote] public interface I { Task M(System.Collections.Generic.Stack<int> s); }")]
    [InlineData("BAG008", "[Remote] public interface I { Task<System.Collections.Immutable.ImmutableStack<int>> M(); }")]
    [InlineData("BAG008", "public class Dto { public System.Collections.Concurrent.ConcurrentStack<int>? S { get; set; } } [Remote] public interface I { Task<List<Dto>> M(); }")]
    [InlineData("BAG008", "public class Inner { public object? X { get; set; } } public class Outer { public Inner? I { get; set; } } [Remote] public interface I { Task M(Outer o); }")] // two levels down
    [InlineData("BAG008", "public class Dto { public (int, int) Point { get; set; } } [Remote] public interface I { Task<Dto[]> M(); }")]
    [InlineData("BAG008", "public class Dto { [System.Text.Json.Serialization.JsonInclude] public object? F; } [Remote] public interface I { Task M(Dto d); }")] // a field is sent with [JsonInclude]
    [InlineData("BAG020", "public interface IItem { } [Remote] public interface I { Task<List<IItem>> M(); }")]
    [InlineData("BAG020", "public abstract class Shape { } [Remote] public interface I { Task M(Shape s); }")]
    [InlineData("BAG020", "public abstract class Shape { } public class Drawing { public List<Shape> Shapes { get; set; } = new(); } [Remote] public interface I { Task<Drawing> M(); }")]
    [InlineData("BAG015", "public class Dto { [System.Text.Json.Serialization.JsonExtensionData] public System.Text.Json.Nodes.JsonObject? X { get; set; } } [Remote] public interface I { Task M(Dto d); }")]
    [InlineData("BAG009", "[Remote] public interface I { Task M(); } public class A : I { public Task M() => Task.CompletedTask; } public class B : I { public Task M() => Task.CompletedTask; } static class Setup { static void Register(Microsoft.Extensions.DependencyInjection.IServiceCollection s) => Microsoft.AspNetCore.Builder.BlazorAutoGenServerExtensions.AddRemoteServices(s); }")]
    [InlineData("BAG016", "[Remote(Method = RemoteHttpMethod.Get)] public interface I { Task M(int a, Dictionary<string, int> d); }")]
    [InlineData("BAG016", "public record P(int X); public interface I { [Remote(RemoteHttpMethod.Delete)] Task M(P p); }")]
    [InlineData("BAG016", "[Remote(RemoteHttpMethod.Get)] public interface I { Task M(int?[] a); }")]            // a null item has no query form
    [InlineData("BAG016", "[Remote(RemoteHttpMethod.Get)] public interface I { Task M(int[][] a); }")]
    [InlineData("BAG016", "[Remote(RemoteHttpMethod.Get)] public interface I { Task M(object o); }")]           // not also BAG008
    [InlineData("BAG016", "[Remote(RemoteHttpMethod.Get)] public interface I { Task M(HashSet<int> s); }")]
    [InlineData("BAG028", "[Remote] public interface I : System.IAsyncDisposable { Task M(); }")]
    [InlineData("BAG028", "[Remote] public interface I : System.IDisposable { Task M(); }")]          // not also BAG001 for Dispose
    [InlineData("BAG028", "[Remote] public interface I { Task M(System.ReadOnlySpan<char> text); }")]
    [InlineData("BAG028", "public interface IRepo { Task<int> Count(); } [Remote] public interface I : IRepo { new Task<long> Count(); }")]
    [InlineData("BAG028", "[Remote] public interface I { Task A(); static abstract int Make(); }")]
    [InlineData("BAG028", "public interface IB { string D() => \"x\"; } [Remote] public interface I : IB { abstract string IB.D(); Task C(); }")]
    [InlineData("BAG028", "[Remote] public interface I { Task C(); [Remote] Task A() => Task.CompletedTask; }")]   // a default method is never remote
    [InlineData("BAG028", "public interface IX { Task M(); } public interface IY { Task M() => Task.CompletedTask; } [Remote] public interface I : IX, IY { }")]
    [InlineData("BAG028", "public interface IB { Task<int> A(); } [Remote] public interface I : IB { new Task<int> A() => Task.FromResult(2); Task C(); }")]
    [InlineData("BAG028", "[Remote] public interface I { Task A(); protected Task B(); }")]         // not public: can't be called or implemented
    [InlineData("BAG028", "[Remote] public interface I { Task A(); internal Task B(); }")]
    [InlineData("BAG028", "[Remote] public interface I { ref Task A(); }")]                         // by reference
    // A hidden method's [Authorize] would be lost: the generated code reads the hiding method's attributes.
    [InlineData("BAG028", "public interface IB { [Microsoft.AspNetCore.Authorization.Authorize(Roles = \"A\")] Task D(int id); } [Remote] public interface I : IB { new Task D(int id); }")]
    public void Reports_unsupported_shapes(string id, string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out _, out var diagnostics);
        var matching = diagnostics.Where(d => d.Id == id).ToList();
        Assert.NotEmpty(matching);
        Assert.All(matching, d => Assert.Equal("Source.cs", d.Location.GetLineSpan().Path));
        Assert.All(diagnostics, d => Assert.Equal(id, d.Id)); // nothing unrelated is reported
    }

    // An older target (netstandard2.0, .NET 6/7) lacks APIs the generated code uses. Simulated by leaving out the
    // assembly that has them: one BAG018 and no generated code, instead of dozens of errors in generated files.
    [Theory]
    [InlineData(ProjectKind.PlainClient, "System.Net.Http.dll", "client", "System.Net.Http.HttpRequestOptions")]
    [InlineData(ProjectKind.Server, "System.Text.Json.dll", "server", "System.Text.Json.Serialization.JsonUnmappedMemberHandlingAttribute")]
    public void Targets_without_the_net8_APIs_get_BAG018_and_no_code(ProjectKind kind, string without, string side, string missing)
    {
        var references = References(kind).Where(r => Path.GetFileName(r.Display) != without);
        var compilation = CSharpCompilation.Create("Old", [CSharpSyntaxTree.ParseText(Usings + "[Remote] public interface I { Task M(); }", ParseOptions, path: "Source.cs")],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Driver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

        var error = Assert.Single(diagnostics);
        Assert.Equal("BAG018", error.Id);
        Assert.Contains($"generated {side} code", error.GetMessage());
        Assert.Contains(missing, error.GetMessage());
        Assert.DoesNotContain(output.SyntaxTrees, t => t.FilePath.EndsWith(".g.cs"));
    }

    // A project that keeps an older <LangVersion>, and uses nothing of the package.
    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.PlainClient)]
    [InlineData(ProjectKind.Contracts)]
    public void The_generated_code_compiles_as_csharp_10(ProjectKind kind)
    {
        var parse = new CSharpParseOptions(LanguageVersion.CSharp10);
        var compilation = CSharpCompilation.Create("Old", [CSharpSyntaxTree.ParseText(Usings + "[Remote] public interface I { Task<int> M(); IAsyncEnumerable<int> S(); } public class Impl : I { public Task<int> M() => Task.FromResult(1); public async IAsyncEnumerable<int> S() { await Task.Yield(); yield return 1; } }", parse, path: "Source.cs")],
            References(kind), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: parse).RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        Assert.Contains(output.SyntaxTrees, t => t.FilePath.EndsWith(".g.cs"));
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
    }

    // A contracts library's netstandard2.0 build: it never calls AddRemoteClients(), so nothing would be generated anyway.
    [Fact]
    public void A_library_that_generates_nothing_gets_no_BAG018()
    {
        var references = References(ProjectKind.PlainClient).Where(r => Path.GetFileName(r.Display) != "System.Net.Http.dll");
        var compilation = CSharpCompilation.Create("Old", [CSharpSyntaxTree.ParseText(Usings + "[Remote] public interface I { Task M(); }", ParseOptions, path: "Source.cs")],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: ParseOptions,
                optionsProvider: new BuildProperties(new() { ["build_property.OutputType"] = "Library" }))
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void Disabled_projects_get_no_BAG018()
    {
        var references = References(ProjectKind.PlainClient).Where(r => Path.GetFileName(r.Display) != "System.Net.Http.dll");
        var compilation = CSharpCompilation.Create("Old", [CSharpSyntaxTree.ParseText(Usings + "[Remote] public interface I { Task M(); }", ParseOptions, path: "Source.cs")],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: ParseOptions,
                optionsProvider: new BuildProperties(new() { ["build_property.BlazorAutoGenEnabled"] = "false" }))
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);
        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    [InlineData(ProjectKind.PlainClient)]
    public void Every_supported_query_parameter_shape_and_HTTP_method_compiles_cleanly(ProjectKind kind) => RunClean(Compile("""
        public enum E { A }
        [Remote(RemoteHttpMethod.Get)]
        public interface I
        {
            Task<int> M(string s, string? ns, bool b, char c, sbyte sb, byte by, short sh, ushort us, int i, uint ui, long l, ulong ul,
                float f, double d, decimal m, Guid g, DateTime dt, DateTimeOffset dto, DateOnly @do, TimeOnly t, TimeSpan ts, E e,
                int? ni, E? ne, DateOnly? nd, CancellationToken ct);
            Task N(int[] a, List<string> b, IEnumerable<E> c, IReadOnlyList<Guid> d, IReadOnlyCollection<long> e, IList<DateOnly> f,
                ICollection<bool> g, string[] @class, List<string>? h);
            Task O();
            [Remote(RemoteHttpMethod.Delete)] ValueTask<string?> D(int id, CancellationToken ct);
            [Remote(RemoteHttpMethod.Delete)] ValueTask Clear();
            [Remote(RemoteHttpMethod.Put)] Task<Dictionary<string, int>> P(Dictionary<string, int> body);
            [Remote(RemoteHttpMethod.Patch)] Task Q(int id, List<List<int>> nested);
            [Remote(RemoteHttpMethod.Post)] Task R(int id);
        }
        """, kind));

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void Interfaces_whose_names_differ_only_in_dots_and_underscores_both_generate(ProjectKind kind) => RunClean(Compile("""
        namespace My_App { [Remote] public interface IFoo { Task<int> M(); } }
        namespace My { [Remote] public interface App_IFoo { Task<int> M(); } }
        """, kind));

    [Fact]
    public void Polymorphic_types_cycles_and_private_members_are_not_reported()
    {
        const string source = """
            [System.Text.Json.Serialization.JsonDerivedType(typeof(Circle), "circle")]
            public abstract class Shape { }
            public class Circle : Shape { public double Radius { get; set; } }
            public class Node { public Node? Parent { get; set; } public List<Node> Children { get; set; } = new(); public Shape? Shape { get; set; } }
            public class Cached { private object? _cache; private Stack<int> _history = new(); public object? Field; public int Value { get; set; } [System.Text.Json.Serialization.JsonIgnore] public object? Tag { get; set; } public object this[int i] => i; }
            [Remote] public interface I { Task<Node> M(Node n, Cached c, IReadOnlyList<Shape> shapes); }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out _, out var diagnostics);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public void BlazorAutoGenEnabled_false_drops_the_registration_warning()
    {
        // A test project gets the generator through its reference to the server; two fakes of one interface are normal there.
        const string source = "[Remote] public interface I { Task M(); } public class A : I { public Task M() => Task.CompletedTask; } public class B : I { public Task M() => Task.CompletedTask; }";
        var driver = CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: ParseOptions,
            optionsProvider: new BuildProperties(new() { ["build_property.BlazorAutoGenEnabled"] = "false" }));
        driver.RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out _, out var diagnostics);
        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void BlazorAutoGenEnabled_false_keeps_diagnostics_and_generates_nothing(ProjectKind kind)
    {
        var driver = CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: ParseOptions,
            optionsProvider: new BuildProperties(new() { ["build_property.BlazorAutoGenEnabled"] = "False" }));
        driver.RunGeneratorsAndUpdateCompilation(
            Compile("[Remote] public interface I { Task M(); } [Remote] public interface J { int Sync(); }", kind),
            out var output, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG001");
        Assert.DoesNotContain(output.SyntaxTrees, t => t.FilePath.EndsWith(".g.cs"));
    }

    // A Razor class library with the interfaces and shared pages: proxies there would only ship unused to the browser.
    [Theory]
    [InlineData("", false)]
    [InlineData("static class Setup { static void Register(Microsoft.Extensions.DependencyInjection.IServiceCollection s) => s.AddRemoteClients(_ => new System.Net.Http.HttpClient()); }", true)]
    public void A_library_gets_proxies_only_when_it_calls_AddRemoteClients(string setup, bool generates)
    {
        var driver = CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: ParseOptions,
            optionsProvider: new BuildProperties(new() { ["build_property.OutputType"] = "Library" }));
        driver.RunGeneratorsAndUpdateCompilation(
            Compile("using Microsoft.Extensions.DependencyInjection; [Remote] public interface I { Task M(); } " + setup, ProjectKind.PlainClient),
            out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.Equal(generates, output.SyntaxTrees.Any(t => t.FilePath.EndsWith("Client.g.cs")));
        if (generates) Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    // Repository-style contracts: the remote interface inherits methods, from a closed generic interface too.
    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    [InlineData(ProjectKind.PlainClient)]
    public void Inherited_interfaces_generate_and_compile(ProjectKind kind)
    {
        var output = RunClean(Compile("""
            namespace App
            {
                public record Product(int Id, string Name);
                public interface IRepository<T> { Task<T?> GetAsync(int id); Task<List<T>> ListAsync(); Task SaveAsync(T item); Task<int> CountAsync(); }
                public interface IAudited { Task<string> LastChangeAsync(int id); }
                [Remote] public interface IProducts : IRepository<Product>, IAudited
                {
                    new Task<int> CountAsync(); // hides the inherited one
                    IAsyncEnumerable<Product> StreamAsync(CancellationToken ct);
                }
                public class Products : IProducts
                {
                    public Task<Product?> GetAsync(int id) => Task.FromResult<Product?>(null);
                    public Task<List<Product>> ListAsync() => Task.FromResult(new List<Product>());
                    public Task SaveAsync(Product item) => Task.CompletedTask;
                    public Task<int> CountAsync() => Task.FromResult(0);
                    public Task<string> LastChangeAsync(int id) => Task.FromResult("");
                    public async IAsyncEnumerable<Product> StreamAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct) { await Task.Yield(); yield break; }
                }
                static class Setup { static void Register(Microsoft.Extensions.DependencyInjection.IServiceCollection s) => REGISTER; }
            }
            """.Replace("REGISTER", kind == ProjectKind.Server
                ? "Microsoft.AspNetCore.Builder.BlazorAutoGenServerExtensions.AddRemoteServices(s)"
                : "Microsoft.Extensions.DependencyInjection.BlazorAutoGenClientExtensions.AddRemoteClients(s, _ => new System.Net.Http.HttpClient())"), kind));
        var code = Generated(output, kind == ProjectKind.Server ? "Server.g.cs" : "Client.g.cs")!;
        foreach (var method in new[] { "GetAsync", "ListAsync", "SaveAsync", "CountAsync", "LastChangeAsync", "StreamAsync" })
            Assert.Contains($"_remote/App.IProducts/{method}", code);
    }

    // Valid user code that used to make the generated code fail to compile.
    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void Edge_shapes_compile(ProjectKind kind) => RunClean(Compile("""
        namespace Repro.@event
        {
            public interface IMixed
            {
                [Remote] Task<int> GetAsync(int id);
                [Remote, Obsolete("old clients only")] Task<int> OldAsync(int id);
                [Remote(RemoteHttpMethod.Get)] Task<int> QueryAsync(int __q, int? __v0, int[] __e0);
                T? Find<T>(string key) where T : class;
                void Put<T>(T? value);
                U? Pick<U>(U value) where U : struct;
            }
        }
        """, kind));

    // ---- [Remote(Exclude = true)] and [RemoteClient] ----

    [Theory]
    [InlineData(ProjectKind.BlazorWasm)]
    [InlineData(ProjectKind.PlainClient)]
    public void Excluded_methods_are_written_in_the_RemoteClient_class(ProjectKind kind)
    {
        var output = RunClean(Compile("""
            namespace App
            {
                [Remote] public interface IOrders
                {
                    Task<int> CountAsync();
                    [Remote(Exclude = true)] Task<string> ExportAsync(int year, CancellationToken ct = default);
                    [Remote(Exclude = true)] Task<T?> PickAsync<T>(string key) where T : class;
                    [Remote(Exclude = true)] Task<int> CountAsync(string @class);
                }

                [RemoteClient(typeof(IOrders))]
                internal partial class OrdersClient
                {
                    public Task<string> ExportAsync(int year, CancellationToken ct = default) => HttpClient.GetStringAsync($"x/{year}", ct);
                    Task<T?> IOrders.PickAsync<T>(string key) where T : class => Task.FromResult<T?>(Services.GetService(typeof(T)) as T);
                    public Task<int> CountAsync(string @class) => Task.FromResult(@class.Length);
                }
            }

            // Its own namespace-less client, next to a generated one.
            [Remote] public interface IPlain { Task<int> OneAsync(); [Remote(Exclude = true)] Task TwoAsync(); }
            [RemoteClient(typeof(IPlain))] partial class PlainClient { public Task TwoAsync() => Task.CompletedTask; }
            [Remote] public interface IOther { Task<int> OneAsync(); }
            """, kind));
        var client = Generated(output, "Client.g.cs")!;
        Assert.Contains("partial class OrdersClient : global::App.IOrders", client);
        Assert.Contains("TryAddScoped<global::App.IOrders, global::App.OrdersClient>", client);
        Assert.Contains("TryAddScoped<global::IPlain, global::PlainClient>", client);
        Assert.Contains("TryAddScoped<global::IOther, global::Blazor.AutoGen.Generated.IOther_RemoteClient>", client);
        Assert.DoesNotContain("ExportAsync", client); // no endpoint call, no stub
    }

    [Fact]
    public void Excluded_methods_get_no_endpoint_and_go_through_the_in_process_guard()
    {
        var output = RunClean(Compile("""
            [Remote] public interface IOrders
            {
                Task<int> CountAsync();
                [Remote(Exclude = true)] Task<string> ExportAsync(int year);
            }
            public class Orders : IOrders
            {
                public Task<int> CountAsync() => Task.FromResult(1);
                public Task<string> ExportAsync(int year) => Task.FromResult("x");
            }
            """, ProjectKind.Server));
        var server = Generated(output, "Server.g.cs")!;
        Assert.Contains("\"_remote/IOrders/CountAsync\"", server);
        Assert.DoesNotContain("_remote/IOrders/ExportAsync", server);
    }

    [Theory]
    // No [RemoteClient] class at all, at the method.
    [InlineData("BAG025", "[Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<int> B(int x); }")]
    // A class without the method; a non-public method doesn't count; nor does one with other parameter types.
    [InlineData("BAG025", "[Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<int> B(int x); } [RemoteClient(typeof(I))] partial class C { Task<int> B(int x) => Task.FromResult(x); }")]
    [InlineData("BAG025", "[Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<int> B(int x); } [RemoteClient(typeof(I))] partial class C { public Task<int> B(long x) => Task.FromResult(1); }")]
    // An explicit implementation of another interface's method with the same signature doesn't count.
    [InlineData("BAG025", "public interface IOther { Task<int> B(int x); } [Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<int> B(int x); } [RemoteClient(typeof(I))] partial class C : IOther { Task<int> IOther.B(int x) => Task.FromResult(x); }")]
    [InlineData("BAG026", "[Remote(Exclude = true)] public interface I { Task A(); }")]
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] class C { }")]
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] public partial class C { }")]
    [InlineData("BAG026", "public interface I { Task A(); } [RemoteClient(typeof(I))] partial class C { }")]
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] partial class C { } [RemoteClient(typeof(I))] partial class D { }")]
    // A remote method the generator writes, written again by hand.
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] partial class C { public Task A() => Task.CompletedTask; }")]
    // What the generated part would clash with: a constructor, a base class it can't call, a member it adds.
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] partial class C { public C() { } }")]
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] internal partial record C;")]
    // Members the generated public method would clash with: a static method, a property.
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] internal partial class C { public static Task A() => Task.CompletedTask; }")]
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] internal partial class C { public int A => 1; }")]
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } internal class B { public B(int x) { } } [RemoteClient(typeof(I))] partial class C : B { }")]
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] partial class C { private object Services => null!; }")]
    // The right parameters with another return type; a non-public method where the generator writes a public one.
    [InlineData("BAG026", "[Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<int> B(int x); } [RemoteClient(typeof(I))] partial class C { public int B(int x) => x; }")]
    [InlineData("BAG026", "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] partial class C { private Task A() => Task.CompletedTask; }")]
    public void Reports_client_classes_and_exclusions_that_dont_work(string id, string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.BlazorWasm), out var output, out var diagnostics);
        var found = diagnostics.Where(d => d.Id == id).ToList();
        Assert.NotEmpty(found); // two [RemoteClient] classes for one interface: one at each
        Assert.All(found, d => Assert.NotEqual(Location.None, d.Location));
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error && d.Location.SourceTree?.FilePath.EndsWith(".g.cs") == true);
    }

    [Theory]
    [InlineData("[RemoteException] public class E { public E(string m) { } }")]                                       // not an exception
    [InlineData("[RemoteException] public abstract class E(string m) : Exception(m);")]
    [InlineData("[RemoteException] public class E<T>(string m) : Exception(m);")]
    [InlineData("[RemoteException] internal class E(string m) : Exception(m);")]
    [InlineData("internal static class O { [RemoteException] public class E(string m) : Exception(m); }")]
    [InlineData("[RemoteException] public class E : Exception { public E() { } }")]                                 // no (string) constructor
    [InlineData("[RemoteException] public class E : Exception { internal E(string m) : base(m) { } }")]
    [InlineData("[RemoteException(StatusCode = 302)] public class E(string m) : Exception(m);")]
    [InlineData("[RemoteException(StatusCode = 600)] public class E(string m) : Exception(m);")]
    [InlineData("[RemoteException] public class E(string m) : Exception(m) { public required int Code { get; init; } }")] // new E(m) can't set it
    public void Reports_remote_exceptions_that_cant_be_sent(string source)
    {
        foreach (var kind in new[] { ProjectKind.BlazorWasm, ProjectKind.Server })
        {
            Driver().RunGeneratorsAndUpdateCompilation(Compile("[Remote] public interface I { Task A(); }\n" + source, kind), out var output, out var diagnostics);
            Assert.Single(diagnostics, d => d.Id == "BAG030" && d.Location != Location.None);
            // Left out of the generated code, which still compiles.
            Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error && d.Location.SourceTree?.FilePath.EndsWith(".g.cs") == true);
        }
    }

    [Fact]
    public void A_remote_exception_whose_constructor_sets_its_required_members_compiles()
    {
        const string source = """
            [Remote] public interface I { Task A(); }
            public class E : Exception
            {
                [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public E(string m) : base(m) => Code = 1;
                public required int Code { get; init; }
            }
            [RemoteException] public sealed class F : E { [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public F(string m) : base(m) { } }
            """;
        RunClean(Compile(source, ProjectKind.BlazorWasm));
        RunClean(Compile(source, ProjectKind.Server));
    }

    [Fact]
    public void Without_remote_exceptions_the_generated_code_has_no_trace_of_them()
    {
        var client = Generated(RunClean(Compile("[Remote] public interface I { Task A(); }", ProjectKind.BlazorWasm)), "Client.g.cs")!;
        Assert.DoesNotContain("RemoteExceptions", client);
        Assert.DoesNotContain("\"exception\"", client);
        Assert.DoesNotContain("RemoteProblem", Generated(RunClean(Compile("[Remote] public interface I { Task A(); }", ProjectKind.Server)), "Server.g.cs")!);
    }

    // The generator writes no client member for a default interface method: a class member of that name is no clash.
    [Theory]
    [InlineData("private string Describe() => \"y\";")]
    [InlineData("public int Describe() => 1;")]
    [InlineData("private int Describe => 1;")]
    public void Default_methods_dont_trip_the_client_class_checks(string member) =>
        RunClean(Compile($$"""
            [Remote] public interface I { Task A(); string Describe() => "x"; }
            [RemoteClient(typeof(I))] internal partial class C { {{member}} }
            """, ProjectKind.BlazorWasm));

    [Fact]
    public void An_excluded_method_can_come_from_a_base_class() =>
        RunClean(Compile("""
            [Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<int> B(int x); }
            internal class Base { public Task<int> B(int x) => Task.FromResult(x); }
            [RemoteClient(typeof(I))] internal partial class C : Base { }
            """, ProjectKind.BlazorWasm));

    // Names the generated code used to trip over: keyword method names; method names that matched generated members.
    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void Keyword_and_look_alike_method_names_compile(ProjectKind kind) => RunClean(Compile("""
        public class Entity { }
        [Remote] public interface I
        {
            Task @lock(); Task<int> @class(int @event);
            Task Guard(); Task Get(); Task Get_Request(); Task Get_Shape(); Task Find(int a); Task Find(string b); Task Find_2();
            Task<bool> AuthorizeAsync(decimal amount); Task Rule(); Task Inner2();
            string Label() => "default"; T Echo<T>(T value) where T : class => value; // default methods: forwarded by the guard
        }
        public interface IWithStub { [Remote] Task A(); Task<T?> Pick<T>() where T : Entity; }
        public class Impl : I
        {
            public Task @lock() => Task.CompletedTask; public Task<int> @class(int @event) => Task.FromResult(@event);
            public Task Guard() => Task.CompletedTask; public Task Get() => Task.CompletedTask; public Task Get_Request() => Task.CompletedTask;
            public Task Get_Shape() => Task.CompletedTask; public Task Find(int a) => Task.CompletedTask; public Task Find(string b) => Task.CompletedTask;
            public Task Find_2() => Task.CompletedTask;
            public Task<bool> AuthorizeAsync(decimal amount) => Task.FromResult(amount > 0); public Task Rule() => Task.CompletedTask;
            public Task Inner2() => Task.CompletedTask; public string Label() => "custom";
        }
        public class Stubbed : IWithStub { public Task A() => Task.CompletedTask; public Task<T?> Pick<T>() where T : Entity => Task.FromResult<T?>(null); }
        """, kind));

    [Fact]
    public void A_method_inherited_from_two_unrelated_interfaces_is_BAG027()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(
            "public interface IA { Task Ping(); } public interface IB { Task Ping(); } [Remote] public interface IC : IA, IB { }",
            ProjectKind.Server), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG027");
    }

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void A_method_hidden_by_a_derived_interface_or_redeclared_with_new_is_one_method(ProjectKind kind) => RunClean(Compile("""
        public interface IA { Task Ping(); } public interface IB : IA { new Task Ping(); } [Remote] public interface IC : IB, IA { }
        public interface IX { Task Pong(); } public interface IY { Task Pong(); } [Remote] public interface IZ : IX, IY { new Task Pong(); }
        public class C : IC { public Task Ping() => Task.CompletedTask; }
        public class Z : IZ { public Task Pong() => Task.CompletedTask; }
        """, kind));

    // Generic methods re-declared with other constraints, and hiding that differs only in nullability, compile without
    // warnings; an [Authorize] written another way is the same one; a default method an abstract one hides goes through it.
    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void Hiding_with_generics_nullability_and_equivalent_attributes_compiles(ProjectKind kind) => RunClean(Compile("""
        public interface IB { T M<T>(); int N<T>(); }
        public interface I : IB { new T M<T>(); new int N<T>() where T : class; [Remote] Task A(); }
        public class Impl : I { public T M<T>() => default!; T IB.M<T>() => default!; public int N<T>() where T : class => 1; int IB.N<T>() => 0; public Task A() => Task.CompletedTask; }
        public interface IB2 { Task<string?> Log(string? s); }
        [Remote] public interface I2 : IB2 { new Task<string> Log(string s); }
        public class Impl2 : I2 { public Task<string> Log(string s) => Task.FromResult(s); Task<string?> IB2.Log(string? s) => Task.FromResult(s); }
        public interface IB3 { [Microsoft.AspNetCore.Authorization.Authorize(Policy = "P")] Task D(int id); }
        [Remote] public interface I3 : IB3 { [Microsoft.AspNetCore.Authorization.Authorize("P")] new Task D(int id); }
        public class Impl3 : I3 { public Task D(int id) => Task.CompletedTask; }
        public interface IB4 { Task E() => Task.CompletedTask; }
        [Remote] public interface I4 : IB4 { new Task E(); }
        public class Impl4 : I4 { public Task E() => Task.CompletedTask; }
        """, kind));

    // A [RemoteClient] class that writes the hiding method explicitly: the hidden one is still implemented.
    [Fact]
    public void A_client_class_that_implements_a_hiding_method_explicitly_compiles() => RunClean(Compile("""
        public interface IB { Task Log(string s); }
        [Remote] public interface I : IB { [Remote(Exclude = true)] new Task Log(string s); Task A(); }
        [RemoteClient(typeof(I))] internal partial class C { Task I.Log(string s) => Task.CompletedTask; }
        """, ProjectKind.BlazorWasm));

    // The guard checks the hiding method's [Authorize] for a call through the base interface's default method too.
    [Fact]
    public void A_default_method_hidden_by_a_remote_one_goes_through_its_check()
    {
        var server = Generated(RunClean(Compile("""
            public interface IB { Task E() => Task.CompletedTask; }
            [Remote] public interface I : IB { [Microsoft.AspNetCore.Authorization.Authorize] new Task E(); }
            public class Impl : I { public Task E() => Task.CompletedTask; }
            """, ProjectKind.Server)), "Server.g.cs")!;
        Assert.Contains("global::IB.E() => ((global::I)this).E();", server);
        Assert.DoesNotContain("((global::IB)this.Inner).E()", server);
    }

    [Theory]
    // ({key:int} next to a plain {id} isn't a clash: ASP.NET Core tries the constrained one first.)
    [InlineData("orders/{id}", "orders/{key}")]
    [InlineData("orders/{id:int}", "orders/{key:int}")]
    [InlineData("orders/{id?}", "orders/{key}")]
    public void A_remote_route_with_a_parameter_that_a_controller_also_has_is_BAG012(string controllerRoute, string remoteRoute)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile($$"""
            [Microsoft.AspNetCore.Mvc.ApiController, Microsoft.AspNetCore.Mvc.Route("api")]
            public class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase
            {
                [Microsoft.AspNetCore.Mvc.HttpGet("{{controllerRoute}}")] public int Get(int id) => id;
            }
            [Remote("api")] public interface I { [Remote(RemoteHttpMethod.Get, "{{remoteRoute}}")] Task<int> FindAsync(int key); }
            """, ProjectKind.Server), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG012");
    }

    // Not the same requests: a template-less [HttpGet] next to [Route] adds no route of its own, and a catch-all ranks
    // below a {parameter}.
    [Theory]
    [InlineData("[Microsoft.AspNetCore.Mvc.HttpGet, Microsoft.AspNetCore.Mvc.Route(\"list\")] public int List() => 1;", "/api/orders")]
    [InlineData("[Microsoft.AspNetCore.Mvc.HttpGet(\"{**path}\")] public int Files(string path) => 1;", "/api/orders/{name}")]
    public void Routes_a_controller_doesnt_share_are_not_BAG012(string action, string remoteRoute)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile($$"""
            [Microsoft.AspNetCore.Mvc.ApiController, Microsoft.AspNetCore.Mvc.Route("api/orders")]
            public class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase { {{action}} }
            public interface I { [Remote(RemoteHttpMethod.Get, "{{remoteRoute}}")] Task<int> FindAsync(string name); }
            """, ProjectKind.Server), out _, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Id == "BAG012");
    }

    // A verb attribute with a template is a route of its own: it doesn't limit the action's [Route] (as MVC does it).
    [Theory]
    [InlineData("[Microsoft.AspNetCore.Mvc.Route(\"one\"), Microsoft.AspNetCore.Mvc.HttpPost(\"y1\")] public int One() => 1;", "Get", "one", true)]
    [InlineData("[Microsoft.AspNetCore.Mvc.Route(\"two\"), Microsoft.AspNetCore.Mvc.HttpGet, Microsoft.AspNetCore.Mvc.HttpPost(\"y2\")] public int Two() => 1;", "Post", "two", false)]
    public void Verb_templates_next_to_an_action_Route_are_their_own_routes(string action, string method, string route, bool clash)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile($$"""
            [Microsoft.AspNetCore.Mvc.ApiController, Microsoft.AspNetCore.Mvc.Route("api/orders")]
            public class OrdersController : Microsoft.AspNetCore.Mvc.ControllerBase { {{action}} }
            public interface I { [Remote(RemoteHttpMethod.{{method}}, "/api/orders/{{route}}")] Task<int> FindAsync(); }
            """, ProjectKind.Server), out _, out var diagnostics);
        Assert.Equal(clash, diagnostics.Any(d => d.Id == "BAG012"));
    }

    // A record class implements a service as a class does: AddRemoteServices() registers it.
    [Fact]
    public void A_record_implementation_is_registered()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(
            "[Remote] public interface I { Task M(); } public sealed record Svc(int X) : I { public Task M() => Task.CompletedTask; }",
            ProjectKind.Server), out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.Contains("TryAddScoped<global::I, global::Svc>", Generated(output, "Server.g.cs"));
    }

    [Theory]
    // Unusable for the generator, but its own code (which uses HttpClient and Services) still compiles: BAG026 is the only error.
    [InlineData("[RemoteClient(typeof(I))] public partial class C { public Task B() => HttpClient.GetStringAsync(Services.ToString()); }")]
    [InlineData("[RemoteClient(typeof(I))] internal partial class C { public C() { } public Task B() => HttpClient.GetStringAsync(Services.ToString()); }")]
    [InlineData("[RemoteClient(typeof(I))] internal partial class C { public Task B() => HttpClient.GetStringAsync(\"x\"); public int A() => 1; }")]
    [InlineData("[RemoteClient(typeof(I))] internal partial class C { public Task B() => HttpClient.GetStringAsync(\"x\"); } [RemoteClient(typeof(I))] internal partial class D { public Task B() => HttpClient.GetStringAsync(\"x\"); }")]
    // It declares Services itself (BAG026), and still gets a stand-in HttpClient.
    [InlineData("[RemoteClient(typeof(I))] internal partial class C { private object Services => 1; public Task B() => HttpClient.GetStringAsync(\"x\"); }")]
    public void An_unusable_client_class_reports_only_BAG026(string client)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(
            "[Remote] public interface I { Task A(); [Remote(Exclude = true)] Task B(); } " + client, ProjectKind.BlazorWasm), out var output, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG026");
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void Route_and_file_code_is_emitted_only_for_apps_that_use_them()
    {
        var plain = Generated(RunClean(Compile("[Remote] public interface I { Task<int> A(int x); Task<System.IO.Stream> B(); }", ProjectKind.BlazorWasm)), "Client.g.cs")!;
        Assert.DoesNotContain("method.Path(", plain);              // no route parameters
        Assert.DoesNotContain("global::Blazor.AutoGen.RemoteFile", plain);                // a Stream download, no RemoteFile
        Assert.DoesNotContain("HttpClient Client =>", plain);      // no [RemoteClient] class
        Assert.DoesNotContain("//@", plain);                       // no leftover markers
        var all = Generated(RunClean(Compile("""
            [Remote] public interface I { [Remote(RemoteHttpMethod.Get, "{x}")] Task<int> A(int x); Task<RemoteFile> B(); [Remote(Exclude = true)] Task C(); }
            [RemoteClient(typeof(I))] internal partial class K { public Task C() => HttpClient.GetAsync("c"); }
            """, ProjectKind.BlazorWasm)), "Client.g.cs")!;
        Assert.Contains("method.Path(", all);
        Assert.Contains("global::Blazor.AutoGen.RemoteFile file", all);
        Assert.Contains("HttpClient Client =>", all);
        Assert.DoesNotContain("//@", all);
    }

    [Fact]
    public void An_explicit_implementation_next_to_an_unrelated_public_method_is_fine() =>
        RunClean(Compile("""
            [Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<int> B(int x); }
            [RemoteClient(typeof(I))] internal partial class C { Task<int> I.B(int x) => Task.FromResult(x); public int B(int x) => x; }
            """, ProjectKind.BlazorWasm));

    [Theory]
    [InlineData(ProjectKind.Server, false)]
    [InlineData(ProjectKind.Contracts, false)]
    [InlineData(ProjectKind.BlazorWasm, true)] // BlazorAutoGenEnabled false
    public void A_client_class_where_no_client_is_generated_is_BAG026(ProjectKind kind, bool off)
    {
        (off ? CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: ParseOptions,
                optionsProvider: new BuildProperties(new() { ["build_property.BlazorAutoGenEnabled"] = "false" }))
            : Driver()).RunGeneratorsAndUpdateCompilation(Compile(
            "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] internal partial class C { public Task B() => HttpClient.GetAsync(Services.ToString()); }", kind), out var output, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG026" && d.GetMessage().Contains("doesn't generate the client"));
        // Its own code still compiles there (stand-in HttpClient and Services): BAG026 is the error to fix.
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void A_client_class_in_a_keyword_namespace_compiles() =>
        RunClean(Compile("""
            namespace App.@event
            {
                [Remote] public interface I { Task A(); [Remote(Exclude = true)] Task B(); }
                [RemoteClient(typeof(I))] internal partial class @class { public Task B() => Task.CompletedTask; }
            }
            """, ProjectKind.BlazorWasm));

    [Fact]
    public void A_private_helper_named_like_a_server_only_method_is_fine() =>
        RunClean(Compile("""
            public interface I { [Remote] Task A(); Task B(int x); }
            [RemoteClient(typeof(I))] internal partial class C { private Task B(int x) => Task.CompletedTask; }
            """, ProjectKind.BlazorWasm));

    [Fact]
    public void A_client_class_can_be_derived_from_and_name_type_parameters_its_own_way() =>
        RunClean(Compile("""
            [Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<T> B<T>(T x, List<T> y); }
            [RemoteClient(typeof(I))] internal partial class C { public Task<U> B<U>(U x, List<U> y) => Task.FromResult(x); }
            internal class D : C { public D() : base(null!) { } }
            """, ProjectKind.BlazorWasm));

    [Fact]
    public void A_missing_client_method_names_the_signature_to_write()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(
            "[Remote] public interface I { Task A(); [Remote(Exclude = true)] Task<int> B(int x, CancellationToken ct); } [RemoteClient(typeof(I))] partial class C { }",
            ProjectKind.BlazorWasm), out _, out var diagnostics);
        var message = Assert.Single(diagnostics, d => d.Id == "BAG025").GetMessage();
        Assert.Contains("public global::System.Threading.Tasks.Task<int> B(int x, global::System.Threading.CancellationToken ct)", message);
        Assert.Contains("'C'", message);
    }

    [Theory]
    [InlineData(ProjectKind.Server)]       // generates no client
    [InlineData(ProjectKind.Contracts)]    // generates nothing
    public void Missing_client_methods_are_only_reported_where_the_client_is_generated(ProjectKind kind)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile("[Remote] public interface I { Task A(); [Remote(Exclude = true)] Task B(); }", kind), out _, out var diagnostics);
        Assert.DoesNotContain(diagnostics, d => d.Id == "BAG025");
    }

    [Theory]
    [InlineData("BAG023", "public class Outer { [Remote] private interface I { Task M(); } }")]
    [InlineData("BAG023", "public class Outer { [Remote] protected interface I { Task M(); } }")]
    [InlineData("BAG024", "[Remote] public interface I { Task M(int id, int Id); }")]
    // An absolute method route drops the interface's {id}: the two names are then both body values.
    [InlineData("BAG024", "[Remote(\"api/{id}\")] public interface I { [Remote(\"/x\")] Task M(int id, int Id); }")]
    public void Reports_shapes_the_generated_code_cannot_use(string id, string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out var output, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == id);
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error && d.Location.SourceTree?.FilePath.EndsWith(".g.cs") == true);
    }

    [Fact]
    public void Dynamic_gets_its_warning_but_the_generated_code_compiles()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile("[Remote] public interface I { Task<dynamic> M(dynamic x, List<dynamic> y); }", ProjectKind.Server), out var output, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG008");
        Assert.DoesNotContain(output.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
    }

    internal sealed class BuildProperties(Dictionary<string, string> values) : Microsoft.CodeAnalysis.Diagnostics.AnalyzerConfigOptionsProvider
    {
        private sealed class Options(Dictionary<string, string> values) : Microsoft.CodeAnalysis.Diagnostics.AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
        }

        public override Microsoft.CodeAnalysis.Diagnostics.AnalyzerConfigOptions GlobalOptions { get; } = new Options(values);
        public override Microsoft.CodeAnalysis.Diagnostics.AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Options([]);
        public override Microsoft.CodeAnalysis.Diagnostics.AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Options([]);
    }

    [Theory]
    [InlineData("[Remote] public interface I { Task M(); Task<int> N(int a, CancellationToken ct); }")]
    [InlineData("public interface I { [Remote] Task M(); int ServerOnly(ref int a); event EventHandler? E2 { add { } remove { } } }")]
    [InlineData("public interface I { Task M(); }")] // no [Remote] at all
    public void Valid_shapes_report_nothing(string source)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server), out _, out var diagnostics);
        Assert.Empty(diagnostics);
    }

    // ---- Every project kind: generated code compiles with no errors and no warnings ----

    private const string Sample = """
        namespace App
        {
            public record Item(string Name);
            public enum Kind { A, B }

            [Remote]
            public interface IItems
            {
                Task<List<Item>> ListAsync(int page, string? filter, CancellationToken ct = default);
                ValueTask<Item?> FindAsync(string @event);
                Task DeleteAsync(int id);
                ValueTask PingAsync();
                Task<Dictionary<string, Item[]>> GroupAsync(Kind? kind, IReadOnlyList<Guid> ids, int? limit = null);
                Task<string> CollideAsync(string context, string request, string service, string result, string _http, string http);
            }

            // Route parameters, streaming, uploads and downloads.
            [Remote("api/files/{owner}")]
            public interface IFiles
            {
                [Remote(RemoteHttpMethod.Get, "{id:int}/{day}")] Task<Item?> GetAsync(string owner, int id, DateOnly? day, string? q);
                [Remote(RemoteHttpMethod.Put, "{id}")] Task PutAsync(string owner, Guid id, Item item);
                Task<string> UploadAsync(string owner, System.IO.Stream content, System.IO.Stream? extra, Item meta, CancellationToken ct);
                Task<System.IO.Stream> DownloadAsync(string owner, string @event);
                ValueTask<System.IO.Stream?> MaybeAsync(string owner);
                IAsyncEnumerable<Item> ItemsAsync(string owner, int count, CancellationToken ct = default);
                [Remote(RemoteHttpMethod.Get)] IAsyncEnumerable<Item?>? MaybeItemsAsync(string owner);
            }

            public interface IMixed
            {
                [Remote] Task<int> RemoteAsync();
                void ServerOnly(out int value, ref string text);
                T Generic<T>(T value);
                ref int ByRef();
            }

            public static class Outer
            {
                [Remote] public interface INested { Task<int> GetAsync(); }
            }

            public class Items : IItems
            {
                public Task<List<Item>> ListAsync(int page, string? filter, CancellationToken ct = default) => Task.FromResult(new List<Item>());
                public ValueTask<Item?> FindAsync(string @event) => default;
                public Task DeleteAsync(int id) => Task.CompletedTask;
                public ValueTask PingAsync() => default;
                public Task<Dictionary<string, Item[]>> GroupAsync(Kind? kind, IReadOnlyList<Guid> ids, int? limit = null) => Task.FromResult(new Dictionary<string, Item[]>());
                public Task<string> CollideAsync(string context, string request, string service, string result, string _http, string http) => Task.FromResult(context);
            }
        }

        namespace Other { [Remote] public interface IItems { Task<int> CountAsync(); } }

        [Remote] public interface IGlobalNamespace { Task<int> GetAsync(); }
        """;

    [Theory]
    [InlineData(ProjectKind.Contracts, null)]
    [InlineData(ProjectKind.PlainClient, "Client.g.cs")]
    [InlineData(ProjectKind.BlazorWasm, "Client.g.cs")]
    [InlineData(ProjectKind.Server, "Server.g.cs")]
    public void Each_project_kind_gets_the_right_code_and_it_compiles(ProjectKind kind, string? expected)
    {
        var output = RunClean(Compile(Sample, kind));
        var generated = output.SyntaxTrees.Where(t => t.FilePath.EndsWith(".g.cs")).Select(t => Path.GetFileName(t.FilePath)).ToList();

        // ClientDefaults: the sample has a data type. It says the project's data types were looked at, though nothing in
        // them needs recording (BAG035 is for the projects without it).
        // ClientSources: its code, for [ClientOnly] methods elsewhere.
        string[] files = expected is null ? ["Blazor.AutoGen.ClientDefaults.g.cs", "Blazor.AutoGen.ClientSources.g.cs", "Blazor.AutoGen.ClientSources.0.g.cs"] : ["Blazor.AutoGen.ClientDefaults.g.cs", "Blazor.AutoGen.ClientSources.g.cs", "Blazor.AutoGen.ClientSources.0.g.cs", $"Blazor.AutoGen.{expected}"];
        Assert.Equal(files, generated);
        Assert.DoesNotContain("ClientDefaultAttribute(", Generated(output, "ClientDefaults.g.cs"));

        const string navigation = "global::Microsoft.AspNetCore.Components.NavigationManager";
        if (kind == ProjectKind.BlazorWasm) Assert.Contains(navigation, Generated(output, "Client.g.cs"));
        if (kind == ProjectKind.PlainClient) Assert.DoesNotContain(navigation, Generated(output, "Client.g.cs"));
    }

    // Blazor Hybrid (MAUI, WPF, WinForms) references Microsoft.AspNetCore.Components.WebView, whose
    // NavigationManager.BaseUri is the WebView's own address, so there's no server to default to.
    private const string HybridMarker = "namespace Microsoft.AspNetCore.Components.WebView { public abstract class WebViewManager { } }\n";

    [Theory]
    [InlineData(ProjectKind.BlazorWasm, false, "services.AddRemoteClients();", true)]
    [InlineData(ProjectKind.BlazorWasm, true, "services.AddRemoteClients();", false)]
    [InlineData(ProjectKind.BlazorWasm, true, "services.AddRemoteClients(_ => new System.Net.Http.HttpClient { BaseAddress = new Uri(\"https://api.example.com/\") });", true)]
    [InlineData(ProjectKind.PlainClient, false, "services.AddRemoteClients();", false)]
    [InlineData(ProjectKind.PlainClient, false, "services.AddRemoteClients(_ => new System.Net.Http.HttpClient());", true)]
    public void HttpClient_is_required_where_there_is_no_server_base_address(ProjectKind kind, bool hybrid, string call, bool compiles)
    {
        var source = (hybrid ? HybridMarker : "") + Sample + $$"""

            namespace Microsoft.Extensions.DependencyInjection
            {
                public static class Setup
                {
                    public static void Configure(IServiceCollection services) => {{call}}
                }
            }
            """;
        Driver().RunGeneratorsAndUpdateCompilation(Compile(source, kind), out var output, out _);
        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

        if (compiles) Assert.True(errors.Count == 0, string.Join("\n", errors));
        else Assert.Contains(errors, e => e.Id == "CS7036"); // missing required argument 'httpClient'

        var client = Generated(output, "Client.g.cs")!;
        Assert.Equal(kind == ProjectKind.BlazorWasm && !hybrid, client.Contains("NavigationManager"));
    }

    [Theory]
    [InlineData(ProjectKind.BlazorWasm)]
    [InlineData(ProjectKind.Server)]
    public void Browser_files_upload_from_Blazor_clients_and_arrive_as_browser_files(ProjectKind kind)
    {
        var source = "namespace App { using Microsoft.AspNetCore.Components.Forms; [Remote] public interface IUploads { Task<int> SendAsync(IBrowserFile file, IBrowserFile? other, string note); } }";
        var generated = Generated(RunClean(Compile(source, kind)), kind == ProjectKind.Server ? "Server.g.cs" : "Client.g.cs")!;
        Assert.Contains(kind == ProjectKind.Server ? "new FormBrowserFile(" : "OpenReadStream(", generated);
    }

    [Theory]
    [InlineData(ProjectKind.BlazorWasm)]
    [InlineData(ProjectKind.Server)]
    public void Compiles_in_projects_with_nullable_disabled(ProjectKind kind)
    {
        RunClean(Compile(System.Text.RegularExpressions.Regex.Replace(Sample, @"\b(string|Item)\?", "$1"), kind, nullable: false));
    }

    [Fact]
    public void Server_registers_only_unambiguous_implementations_and_maps_every_remote_method()
    {
        var server = Generated(RunClean(Compile(Sample, ProjectKind.Server)), "Server.g.cs")!;

        Assert.Contains("TryAddScoped<global::App.IItems, global::App.Items>", server);
        Assert.Contains("\"_remote/App.IItems/ListAsync\"", server);
        Assert.Contains("\"_remote/App.IMixed/RemoteAsync\"", server);
        Assert.DoesNotContain("IMixed/ServerOnly", server);
        Assert.Contains("\"_remote/App.Outer.INested/GetAsync\"", server);
        Assert.Contains("\"_remote/Other.IItems/CountAsync\"", server);
        Assert.Contains("\"_remote/IGlobalNamespace/GetAsync\"", server);
    }

    // ---- Interfaces compiled into another assembly (the real .Client -> server layout) ----

    [Fact]
    public void Errors_in_methods_inherited_from_another_assembly_are_reported_at_the_interface()
    {
        var contracts = Compile("namespace Shared { public interface IRepo { Task<int> GetAsync(int id); } }", ProjectKind.Contracts, name: "Shared");
        using var image = new MemoryStream();
        Assert.True(contracts.Emit(image).Success);
        // {tenant} matches no parameter of the inherited method: BAG021, not a silently dropped interface.
        Driver().RunGeneratorsAndUpdateCompilation(Compile("[Remote(\"api/{tenant}\")] public interface I : Shared.IRepo { }", ProjectKind.Server,
            extra: [MetadataReference.CreateFromImage(image.ToArray())]), out _, out var diagnostics);
        var error = Assert.Single(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal("Source.cs", error.Location.GetLineSpan().Path);
    }

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void Shapes_that_used_to_generate_code_that_didnt_compile(ProjectKind kind)
    {
        var output = RunClean(Compile("""
            // A non-remote method hidden by one with the same signature: both declarations are implemented.
            public interface IB { Task Log(string s); }
            public interface IHides : IB { new Task Log(string s); [Remote] Task A(); }
            // The same [Authorize] on both: nothing is lost.
            public interface IAuthB { [Microsoft.AspNetCore.Authorization.Authorize] Task D(int id); }
            [Remote] public interface IAuth : IAuthB { [Microsoft.AspNetCore.Authorization.Authorize] new Task D(int id); }
            // A ':' in the first segment of a route.
            [Remote] public interface IBooks { [Remote("/books:search")] Task<int> SearchAsync(string q); [Remote("/{id}:cancel")] Task CancelAsync(string id); }
            // Methods named like a [RemoteClient] class's generated properties.
            [Remote] public interface IOwn { Task Services(); Task HttpClient(); [Remote(Exclude = true)] Task X(); }
            """ + (kind == ProjectKind.BlazorWasm ? "[RemoteClient(typeof(IOwn))] internal partial class OwnClient { public Task X() => Task.CompletedTask; }" : ""), kind));
        if (kind == ProjectKind.BlazorWasm)
            Assert.Contains("\"./books:search\"", Generated(output, "Client.g.cs")!);
    }

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    public void Remote_on_a_class_method_is_a_warning(ProjectKind kind)
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(
            "[Remote] public interface I { Task A(); } public class C : I { [Remote] public Task A() => Task.CompletedTask; }", kind), out _, out var diagnostics);
        var warning = Assert.Single(diagnostics, d => d.Id == "BAG029");
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal("Source.cs", warning.Location.GetLineSpan().Path);
        Assert.Contains("C.A", warning.GetMessage());
    }

    [Fact]
    public void File_local_classes_are_not_registered_or_used_as_clients()
    {
        RunClean(Compile("[Remote] public interface I { Task A(); } file sealed class Impl : I { public Task A() => Task.CompletedTask; }", ProjectKind.Server));
        Driver().RunGeneratorsAndUpdateCompilation(Compile(
            "[Remote] public interface I { Task A(); } [RemoteClient(typeof(I))] file partial class C { }", ProjectKind.BlazorWasm), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG026");
    }

    [Theory]
    [InlineData(ProjectKind.Server)]
    [InlineData(ProjectKind.BlazorWasm)]
    [InlineData(ProjectKind.PlainClient)]
    public void Interfaces_from_a_referenced_assembly_are_picked_up(ProjectKind kind)
    {
        var contracts = Compile("namespace Shared { [Remote] public interface IRemoteThing { Task<int> GetAsync(string id); } }", ProjectKind.Contracts, name: "Shared");
        using var image = new MemoryStream();
        Assert.True(contracts.Emit(image).Success);

        var consumer = Compile(
            "namespace Host { public class Thing : Shared.IRemoteThing { public Task<int> GetAsync(string id) => Task.FromResult(1); } }",
            kind, extra: [MetadataReference.CreateFromImage(image.ToArray())]);
        var output = RunClean(consumer);

        if (kind == ProjectKind.Server)
        {
            var server = Generated(output, "Server.g.cs")!;
            Assert.Contains("\"_remote/Shared.IRemoteThing/GetAsync\"", server);
            Assert.Contains("TryAddScoped<global::Shared.IRemoteThing, global::Host.Thing>", server);
        }
        else
        {
            Assert.Contains("Shared_IRemoteThing_RemoteClient : global::Shared.IRemoteThing", Generated(output, "Client.g.cs"));
        }
    }

    [Fact]
    public void Invalid_interfaces_in_a_referenced_assembly_are_skipped_not_broken()
    {
        var contracts = Compile("namespace Shared { [Remote] public interface IBad { int Sync(); } }", ProjectKind.Contracts, name: "Shared");
        using var image = new MemoryStream();
        Assert.True(contracts.Emit(image).Success); // the contracts project reports BAG001 when it runs the generator

        var output = RunClean(Compile("", ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())]));
        Assert.DoesNotContain("IBad", Generated(output, "Server.g.cs"));
    }

    // A test project that references the server project (WebApplicationFactory) is an ASP.NET Core project too, so the
    // generator runs there. Fakes of an interface are no reason to warn when nothing calls AddRemoteServices().
    [Fact]
    public void Several_implementations_without_an_AddRemoteServices_call_are_not_BAG009()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(
            "[Remote] public interface I { Task M(); } public class FakeA : I { public Task M() => Task.CompletedTask; } public class FakeB : I { public Task M() => Task.CompletedTask; }",
            ProjectKind.Server), out _, out var diagnostics);
        Assert.Empty(diagnostics);
    }

    // With InternalsVisibleTo (as test projects usually get), the referenced project's generated extensions are visible.
    // A second copy here would make every call ambiguous (CS0121), so the referencing project uses those instead.
    [Theory]
    [InlineData(ProjectKind.Server, "Microsoft.AspNetCore.Builder.BlazorAutoGenServerExtensions.MapRemoteServices(null!); Microsoft.AspNetCore.Builder.BlazorAutoGenServerExtensions.AddRemoteServices(null!);", "Server.g.cs")]
    [InlineData(ProjectKind.BlazorWasm, "Microsoft.Extensions.DependencyInjection.BlazorAutoGenClientExtensions.AddRemoteClients(null!);", "Client.g.cs")]
    public void A_project_that_sees_a_referenced_projects_generated_code_uses_it_instead_of_generating_a_copy(ProjectKind kind, string calls, string file)
    {
        var app = Compile("""
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AppTests")]
            namespace App { [Remote] public interface IThing { Task M(); } public class Thing : IThing { public Task M() => Task.CompletedTask; } }
            """, kind, name: "App");
        Driver().RunGeneratorsAndUpdateCompilation(app, out var appOutput, out _);
        using var image = new MemoryStream();
        Assert.True(appOutput.Emit(image).Success);

        var tests = Compile($$"""
            public class FakeA : App.IThing { public Task M() => Task.CompletedTask; }
            public class FakeB : App.IThing { public Task M() => Task.CompletedTask; }
            static class Setup { static void Use() { {{calls}} } }
            """, kind, extra: [MetadataReference.CreateFromImage(image.ToArray())], name: "AppTests");
        var output = RunClean(tests);
        Assert.Null(Generated(output, file));
    }

    // The referenced copy doesn't cover this project's own [Remote] interfaces: generate rather than leave them without
    // endpoints or proxies. Calls here are then ambiguous (CS0121), so BAG022 says why, at the interface.
    [Theory]
    [InlineData(ProjectKind.Server, "Server.g.cs", "AddRemoteServices() and MapRemoteServices()")]
    [InlineData(ProjectKind.BlazorWasm, "Client.g.cs", "AddRemoteClients()")]
    public void A_project_with_its_own_remote_interfaces_generates_and_gets_BAG022_when_a_referenced_copy_is_visible(ProjectKind kind, string file, string calls)
    {
        var tests = Compile("[Remote] public interface IOwn { Task M(); }", kind, extra: [VisibleApp(kind)], name: "AppTests");
        Driver().RunGeneratorsAndUpdateCompilation(tests, out var output, out var diagnostics);

        Assert.Contains("IOwn", Generated(output, file));
        var warning = Assert.Single(diagnostics);
        Assert.Equal("BAG022", warning.Id);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal("Source.cs", warning.Location.GetLineSpan().Path);
        Assert.Contains("'IOwn' is declared in this project, which can also see the code Blazor.AutoGen generated in 'App'", warning.GetMessage());
        Assert.Contains($"calls to {calls} here are ambiguous (CS0121)", warning.GetMessage());
    }

    // Turning generation off is one of BAG022's fixes: the project then uses only the referenced project's code.
    [Fact]
    public void BlazorAutoGenEnabled_false_drops_BAG022()
    {
        var tests = Compile("[Remote] public interface IOwn { Task M(); }", ProjectKind.Server, extra: [VisibleApp(ProjectKind.Server)], name: "AppTests");
        CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: ParseOptions,
                optionsProvider: new BuildProperties(new() { ["build_property.BlazorAutoGenEnabled"] = "false" }))
            .RunGeneratorsAndUpdateCompilation(tests, out var output, out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.Null(Generated(output, "Server.g.cs"));
    }

    // An "App" project of the given kind with InternalsVisibleTo("AppTests"), its generated code included.
    private static MetadataReference VisibleApp(ProjectKind kind)
    {
        var app = Compile("""
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AppTests")]
            namespace App { [Remote] public interface IThing { Task M(); } }
            """, kind, name: "App");
        Driver().RunGeneratorsAndUpdateCompilation(app, out var appOutput, out _);
        using var image = new MemoryStream();
        Assert.True(appOutput.Emit(image).Success);
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    [Fact]
    public void A_conditional_AddRemoteServices_call_counts_for_BAG009()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile(
            "[Remote] public interface I { Task M(); } public class A : I { public Task M() => Task.CompletedTask; } public class B : I { public Task M() => Task.CompletedTask; } static class Setup { static void R(Microsoft.Extensions.DependencyInjection.IServiceCollection? s) => s?.AddRemoteServices(); }",
            ProjectKind.Server), out _, out var diagnostics);
        Assert.Contains(diagnostics, d => d.Id == "BAG009");
    }

    // Without InternalsVisibleTo the referenced project's code is out of reach, so the project generates its own.
    [Fact]
    public void A_project_that_cannot_see_a_referenced_projects_generated_code_generates_its_own()
    {
        var app = Compile("namespace App { [Remote] public interface IThing { Task M(); } }", ProjectKind.Server, name: "App");
        Driver().RunGeneratorsAndUpdateCompilation(app, out var appOutput, out _);
        using var image = new MemoryStream();
        Assert.True(appOutput.Emit(image).Success);

        var output = RunClean(Compile("", ProjectKind.Server, extra: [MetadataReference.CreateFromImage(image.ToArray())], name: "AppTests"));
        Assert.NotNull(Generated(output, "Server.g.cs"));
    }

    // ---- Incrementality: IDE typing must not regenerate ----

    [Fact]
    public void Unrelated_edits_and_method_body_edits_do_not_regenerate()
    {
        var compilation = Compile(Sample, ProjectKind.Server);
        var driver = Driver().RunGenerators(compilation);

        driver = driver.RunGenerators(compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class Unrelated : System.IDisposable { public void Dispose() { } }", ParseOptions)));
        AssertCached(driver);

        var tree = compilation.SyntaxTrees.Single();
        var edited = tree.WithChangedText(Microsoft.CodeAnalysis.Text.SourceText.From(tree.ToString().Replace("Task.FromResult(context)", "Task.FromResult(request)")));
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, edited));
        AssertCached(driver);
    }

    [Fact]
    public void Query_methods_and_methods_named_by_convention_are_cached_too()
    {
        var compilation = Compile("""
            [assembly: RemoteConvention(HttpMethodInference = RemoteHttpMethodInference.FromName)]
            public enum E { A }
            [Remote] public interface I { Task<int> GetAsync(int id, E? e, string[] tags); Task DeleteAsync(Guid id); Task UpdateAsync(I2 x); }
            public record I2(int X);
            public class Impl : I
            {
                public Task<int> GetAsync(int id, E? e, string[] tags) => Task.FromResult(id);
                public Task DeleteAsync(Guid id) => Task.CompletedTask;
                public Task UpdateAsync(I2 x) => Task.CompletedTask;
            }
            """, ProjectKind.Server);
        var driver = Driver().RunGenerators(compilation);

        var tree = compilation.SyntaxTrees.Single();
        var edited = tree.WithChangedText(Microsoft.CodeAnalysis.Text.SourceText.From(tree.ToString().Replace("Task.FromResult(id)", "Task.FromResult(id + 1)")));
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, edited));
        AssertCached(driver);
    }

    // The input of the code-emitting output must be unchanged, so no code is regenerated.
    // (The diagnostics output re-runs on purpose to map locations; it only reports.)
    private static void AssertCached(GeneratorDriver driver)
    {
        var outputs = driver.GetRunResult().Results[0].TrackedSteps["EmitInput"].SelectMany(s => s.Outputs).ToList();
        Assert.NotEmpty(outputs);
        Assert.All(outputs, o => Assert.True(o.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged, o.Reason.ToString()));
    }

    // ---- Newtonsoft.Json next to System.Text.Json ----

    private static readonly MetadataReference Newtonsoft = MetadataReference.CreateFromFile(typeof(Newtonsoft.Json.JsonPropertyAttribute).Assembly.Location);

    [Theory]
    [InlineData("public class Dto { [Newtonsoft.Json.JsonProperty(\"n\")] public int Number { get; private set; } }", true)]
    [InlineData("[Newtonsoft.Json.JsonObject] public class Dto { public int Number { get; set; } }", true)]
    [InlineData("public class Dto { [Newtonsoft.Json.JsonConstructor] public Dto(int value) { } public int Number { get; set; } }", true)]
    [InlineData("public class Dto { [Newtonsoft.Json.JsonProperty(\"n\"), System.Text.Json.Serialization.JsonPropertyName(\"n\")] public int Number { get; set; } }", false)]
    [InlineData("public class Dto { public int Number { get; set; } }", false)]
    public void Warns_about_DTOs_that_rely_on_Newtonsoft_attributes(string dto, bool warns)
    {
        foreach (var usage in new[] { "Task<Dto> M();", "Task M(Dto d);", "Task<List<Dto>> M();", "Task M(Dto[] d);" })
        {
            var source = dto + " [Remote] public interface I { " + usage + " }";
            Driver().RunGeneratorsAndUpdateCompilation(Compile(source, ProjectKind.Server, extra: [Newtonsoft]), out _, out var diagnostics);
            Assert.Equal(warns, diagnostics.Any(d => d.Id == "BAG010"));
        }
    }

    [Fact]
    public void Newtonsoft_JToken_types_are_flagged()
    {
        Driver().RunGeneratorsAndUpdateCompilation(
            Compile("[Remote] public interface I { Task<Newtonsoft.Json.Linq.JObject> M(Newtonsoft.Json.Linq.JArray a); }", ProjectKind.Server, extra: [Newtonsoft]),
            out _, out var diagnostics);
        Assert.Equal(2, diagnostics.Count(d => d.Id == "BAG008"));
    }

    [Fact]
    public void Diagnostics_point_at_real_source_so_pragma_and_squiggles_work()
    {
        Driver().RunGeneratorsAndUpdateCompilation(Compile("[Remote] public interface I { int M(); }", ProjectKind.Server), out _, out var diagnostics);
        var diagnostic = Assert.Single(diagnostics);
        Assert.True(diagnostic.Location.IsInSource);
        Assert.Equal("M", diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan));
    }
}
