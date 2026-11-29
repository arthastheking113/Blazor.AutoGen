using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.Emit;

// dotnet run -c Release --project benchmarks/InteractiveAutoCodeGen.Benchmarks -- --filter *
// Runs each benchmark in its own process (reliable). Add --inprocess for a quick, noisier look.
var inProcess = args.Contains("--inprocess");
var config = ManualConfig.Create(DefaultConfig.Instance)
    .AddJob(inProcess ? Job.ShortRun.WithToolchain(InProcessEmitToolchain.Instance) : Job.Default);

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args.Where(a => a != "--inprocess").ToArray(), config);
