using System.Text;
using BenchmarkDotNet.Attributes;
using InteractiveAutoCodeGen.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace InteractiveAutoCodeGen.Benchmarks;

/// <summary>
/// How much the generator adds to a build (FullRun) and to every IDE keystroke (EditUnrelatedFile,
/// EditImplementationBody), for a project with N remote interfaces of 10 methods each.
/// </summary>
[MemoryDiagnoser]
public class GeneratorBenchmarks
{
    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.CSharp12);

    [Params(1, 10, 100)]
    public int Interfaces { get; set; }

    [Params(true, false)]
    public bool Server { get; set; }

    private CSharpCompilation _compilation = null!;
    private CSharpCompilation _unrelatedEdit = null!;
    private CSharpCompilation _bodyEdit = null!;
    private GeneratorDriver _warmDriver = null!;

    [GlobalSetup]
    public void Setup()
    {
        // One type per file, like a real project.
        var files = Files(Interfaces).Select(f => CSharpSyntaxTree.ParseText(f.Text, ParseOptions, path: f.Path)).ToList();
        files.Add(CSharpSyntaxTree.ParseText("namespace Bench; class Other { }", ParseOptions, path: "Other.cs"));
        _compilation = CSharpCompilation.Create("Bench", files,
            References(Server), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var other = files.Last();
        _unrelatedEdit = _compilation.ReplaceSyntaxTree(other, other.WithChangedText(Microsoft.CodeAnalysis.Text.SourceText.From("namespace Bench; class Other { int x; }")));
        var implementation = files.Single(t => t.FilePath == "Service0.cs");
        var editedBody = implementation.ToString().Replace("Task.FromResult(c)", "Task.FromResult(c with { Id = a })");
        if (editedBody == implementation.ToString()) throw new InvalidOperationException("body edit did not apply");
        _bodyEdit = _compilation.ReplaceSyntaxTree(implementation, implementation.WithChangedText(Microsoft.CodeAnalysis.Text.SourceText.From(editedBody)));

        _warmDriver = NewDriver().RunGenerators(_compilation);
        _warmEmptyDriver = CSharpGeneratorDriver.Create([new EmptyGenerator().AsSourceGenerator()], parseOptions: ParseOptions).RunGenerators(_compilation);
        var problems = _warmDriver.GetRunResult().Diagnostics;
        if (problems.Length > 0) throw new InvalidOperationException(string.Join("\n", problems));
    }

    [Benchmark]
    public GeneratorDriver FullRun() => NewDriver().RunGenerators(_compilation);

    [Benchmark]
    public GeneratorDriver EditUnrelatedFile() => _warmDriver.RunGenerators(_unrelatedEdit);

    [Benchmark]
    public GeneratorDriver EditImplementationBody() => _warmDriver.RunGenerators(_bodyEdit);

    /// <summary>The floor: an attribute-driven generator that does no work of its own, on the same edit.</summary>
    [Benchmark]
    public GeneratorDriver EditUnrelatedFile_EmptyGenerator() => _warmEmptyDriver.RunGenerators(_unrelatedEdit);

    private GeneratorDriver _warmEmptyDriver = null!;

    private sealed class EmptyGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.SyntaxProvider.ForAttributeWithMetadataName(
                "InteractiveAutoCodeGen.RemoteAttribute", (_, _) => true, (c, _) => c.TargetSymbol.Name).Collect(), (_, _) => { });
    }

    private static GeneratorDriver NewDriver() =>
        CSharpGeneratorDriver.Create([new RemoteGenerator().AsSourceGenerator()], parseOptions: ParseOptions);

    private static IEnumerable<(string Path, string Text)> Files(int interfaces)
    {
        const string usings = "using System.Threading; using System.Threading.Tasks; using System.Collections.Generic; using InteractiveAutoCodeGen;\nnamespace Bench;\n";
        yield return ("Dto.cs", usings + "public record Dto(int Id, string Name, List<string> Tags);");
        for (var i = 0; i < interfaces; i++)
        {
            var contract = new StringBuilder(usings).AppendLine($"[Remote] public interface IService{i} {{");
            var implementation = new StringBuilder(usings).AppendLine($"public class Service{i} : IService{i} {{");
            for (var m = 0; m < 10; m++)
            {
                contract.AppendLine($"  Task<Dto> M{m}Async(int a, string b, Dto c, CancellationToken ct = default);");
                implementation.AppendLine($"  public Task<Dto> M{m}Async(int a, string b, Dto c, CancellationToken ct = default) => Task.FromResult(c);");
            }
            yield return ($"IService{i}.cs", contract.Append('}').ToString());
            yield return ($"Service{i}.cs", implementation.Append('}').ToString());
        }
    }

    private static IEnumerable<MetadataReference> References(bool server)
    {
        var sep = Path.DirectorySeparatorChar;
        return ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => p.Contains($"{sep}Microsoft.NETCore.App{sep}")
                        || (p.Contains($"{sep}Microsoft.AspNetCore.App{sep}") && (server || Path.GetFileName(p).StartsWith("Microsoft.Extensions."))))
            .Append(typeof(RemoteAttribute).Assembly.Location)
            .Distinct()
            .Select(p => MetadataReference.CreateFromFile(p))
            .ToList();
    }
}
