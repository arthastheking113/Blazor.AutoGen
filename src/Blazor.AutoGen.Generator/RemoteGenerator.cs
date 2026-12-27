using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Blazor.AutoGen.Generator
{
    /// <summary>
    /// Turns [Remote] interfaces into an HttpClient proxy (client projects) or minimal API endpoints
    /// (ASP.NET Core projects). Which one is decided by what the compilation references.
    /// </summary>
    [Generator(LanguageNames.CSharp)]
    public sealed class RemoteGenerator : IIncrementalGenerator
    {
        internal const string AttributeName = "Blazor.AutoGen.RemoteAttribute";
        internal const string AttributeAssembly = "Blazor.AutoGen";
        internal const string ExceptionAttributeName = "Blazor.AutoGen.RemoteExceptionAttribute";

        private static readonly SymbolDisplayFormat TypeFormat =
            SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(
                SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var capabilities = context.CompilationProvider.Select(static (c, _) => new Capabilities(
                IsServer: IsServer(c),
                Supported: Missing(c, IsServer(c)) is null,
                IsClient: c.GetTypeByMetadataName("Microsoft.Extensions.DependencyInjection.IServiceCollection") is not null
                          && c.GetTypeByMetadataName("Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions") is not null
                          && c.GetTypeByMetadataName("System.Net.Http.Json.HttpClientJsonExtensions") is not null,
                // Blazor Hybrid (MAUI, WPF, WinForms) has a NavigationManager, but its base address is the
                // WebView's own (https://0.0.0.0/), not a server, so the app must pass an HttpClient.
                HasServerBaseUri: c.GetTypeByMetadataName("Microsoft.AspNetCore.Components.NavigationManager") is not null
                                  && c.GetTypeByMetadataName("Microsoft.AspNetCore.Components.WebView.WebViewManager") is null,
                HasAuthenticationState: c.GetTypeByMetadataName("Microsoft.AspNetCore.Components.Authorization.IHostEnvironmentAuthenticationStateProvider") is not null,
                HasDisableCookieRedirect: c.GetTypeByMetadataName("Microsoft.AspNetCore.Builder.CookieRedirectEndpointConventionBuilderExtensions") is not null,
                HasCookieAuthentication: c.GetTypeByMetadataName("Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions") is not null,
                HasSkipStatusCodePages: c.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.SkipStatusCodePagesAttribute") is { } skip
                                        && skip.AllInterfaces.Any(i => i.Name == "ISkipStatusCodePagesMetadata"),
                VisibleCopy: VisibleGeneratedCopy(c, IsServer(c)),
                HasParameterBindingMetadata: c.GetTypeByMetadataName("Microsoft.AspNetCore.Http.Metadata.IParameterBindingMetadata") is not null));
            var byInterface = context.SyntaxProvider
                .ForAttributeWithMetadataName(AttributeName,
                    static (node, _) => node is InterfaceDeclarationSyntax,
                    static (ctx, ct) => Build((INamedTypeSymbol)ctx.TargetSymbol, withDiagnostics: true, ct))
                .WithTrackingName("LocalInterfaces")
                .Collect();

            var byMethod = context.SyntaxProvider
                .ForAttributeWithMetadataName(AttributeName,
                    static (node, _) => node is MethodDeclarationSyntax { Parent: InterfaceDeclarationSyntax },
                    static (ctx, ct) => Build(ctx.TargetSymbol.ContainingType, withDiagnostics: true, ct))
                .WithTrackingName("LocalMethodInterfaces")
                .Collect();

            // With a referenced project's generated code visible, use it. It only covers that project's interfaces, though: a
            // project that declares [Remote] interfaces of its own still generates, so those don't silently go without
            // endpoints or proxies. Calls here are then ambiguous (CS0121), and BAG022 says why and what to do.
            capabilities = capabilities.Combine(byInterface.Combine(byMethod))
                .Select(static (x, _) => x.Left.VisibleCopy is null
                    ? x.Left
                    : x.Left with { FromReference = !(x.Right.Left.Any(i => i is not null) || x.Right.Right.Any(i => i is not null)) });

            // Referenced assemblies that reference Blazor.AutoGen, each walked once (see FromReferences).
            var referenced = context.CompilationProvider
                .Select(static (c, ct) => FromReferences(c, ct))
                .WithTrackingName("ReferencedInterfaces");

            var interfaces = byInterface.Combine(byMethod).Combine(referenced)
                .Select(static (x, _) => new EquatableArray<InterfaceModel>(
                    x.Left.Left.Concat(x.Left.Right).Concat(x.Right)
                        .Where(i => i is not null)
                        .GroupBy(i => i!.Fqn)
                        .Select(g => g.First()!)
                        .OrderBy(i => i.Fqn, System.StringComparer.Ordinal)))
                // Routes, keys and route checks: skipped by Roslyn whenever the raw models are unchanged.
                .Select(static (models, _) => new EquatableArray<InterfaceModel>(models.Select(Routes.Finish)))
                .WithTrackingName("Interfaces");

            // One scan of class declarations finds both [Remote] implementations and MVC controllers.
            var classes = context.SyntaxProvider
                .CreateSyntaxProvider(
                    static (node, _) => node is TypeDeclarationSyntax c
                                        && (c is ClassDeclarationSyntax || c is RecordDeclarationSyntax r && !r.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword)) // record classes implement services too
                                        && (c.BaseList is not null || c.AttributeLists.Count > 0 || c.Identifier.ValueText.EndsWith("Controller")),
                    static (ctx, ct) => ReadClass(ctx, ct))
                .Where(static x => x is not null)
                .WithTrackingName("Classes")
                .Collect();

            // Classes marked [RemoteClient(typeof(IFoo))]: the generated client of IFoo goes into them.
            var clientClasses = context.SyntaxProvider
                .ForAttributeWithMetadataName("Blazor.AutoGen.RemoteClientAttribute",
                    static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax, // a record gets BAG026, not silence
                    static (ctx, _) => ReadClientClass(ctx))
                .Collect()
                .Select(static (x, _) => new EquatableArray<ClientClassModel>(x.OrderBy(c => c.Fqn, System.StringComparer.Ordinal)))
                .WithTrackingName("ClientClasses");

            // A library project (a Razor class library with the interfaces and shared pages, say) that never calls
            // AddRemoteClients() has no use for proxies: they are internal, and would only ship unused to the browser. The
            // apps that reference it generate their own. OutputType is visible through the package's build props.
            var callsAddRemoteClients = context.SyntaxProvider
                .CreateSyntaxProvider(
                    static (node, _) => node is InvocationExpressionSyntax
                    {
                        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddRemoteClients" }
                                    or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "AddRemoteClients" }
                                    or IdentifierNameSyntax { Identifier.ValueText: "AddRemoteClients" }
                    },
                    static (_, _) => true)
                .Collect()
                .Select(static (calls, _) => calls.Length > 0);
            var unusedLibrary = context.AnalyzerConfigOptionsProvider
                .Select(static (o, _) => o.GlobalOptions.TryGetValue("build_property.OutputType", out var v)
                                         && string.Equals(v.Trim(), "Library", System.StringComparison.OrdinalIgnoreCase))
                .Combine(callsAddRemoteClients)
                .Select(static (x, _) => x.Left && !x.Right)
                .WithTrackingName("UnusedLibrary");

            // Whether this project calls AddRemoteServices() anywhere. BAG009 is about what that call registers, so a
            // project that never makes it (a test project with fakes of an interface, say) has nothing to fix.
            var callsAddRemoteServices = context.SyntaxProvider
                .CreateSyntaxProvider(
                    static (node, _) => node is InvocationExpressionSyntax
                    {
                        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddRemoteServices" }
                                    or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "AddRemoteServices" } // services?.AddRemoteServices()
                                    or IdentifierNameSyntax { Identifier.ValueText: "AddRemoteServices" }
                    },
                    static (_, _) => true)
                .Collect()
                .Select(static (calls, _) => calls.Length > 0)
                .WithTrackingName("CallsAddRemoteServices");

            // <BlazorAutoGenEnabled>false</BlazorAutoGenEnabled> (made visible by the package's
            // build props) keeps a project to diagnostics only, e.g. a shared library that declares the interfaces
            // but also references DI. ExcludeAssets="analyzers" doesn't reliably remove a package's generator.
            var enabled = context.AnalyzerConfigOptionsProvider.Select(static (o, _) =>
                !(o.GlobalOptions.TryGetValue("build_property.BlazorAutoGenEnabled", out var v)
                  && string.Equals(v.Trim(), "false", System.StringComparison.OrdinalIgnoreCase)));

            // [Remote] on a class's (or struct's) method: never read, so say so instead of leaving it without an endpoint.
            var misplaced = context.SyntaxProvider
                .ForAttributeWithMetadataName(AttributeName,
                    static (node, _) => node is MethodDeclarationSyntax { Parent: TypeDeclarationSyntax and not InterfaceDeclarationSyntax },
                    static (ctx, _) => Diag(Diagnostics.MisplacedRemote, LocationInfo.From(ctx.TargetSymbol, lineSpan: false),
                        $"{ctx.TargetSymbol.ContainingType.Name}.{ctx.TargetSymbol.Name}"))
                .Collect()
                .WithTrackingName("MisplacedRemote");

            // [RemoteException] types: this project's (with BAG030 for the ones that can't work) and referenced assemblies'.
            var localExceptions = context.SyntaxProvider
                .ForAttributeWithMetadataName(ExceptionAttributeName,
                    static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
                    static (ctx, _) => ReadException((INamedTypeSymbol)ctx.TargetSymbol, ctx.Attributes[0], withLocation: true))
                .Collect()
                .WithTrackingName("LocalExceptions");
            var exceptionDiagnostics = localExceptions.Select(static (x, _) => new EquatableArray<DiagnosticInfo>(
                x.Where(e => e.Problem is not null).Select(e => Diag(Diagnostics.InvalidRemoteException, e.Location, e.Problem!))));
            // Most derived first: the server's catches and the client's switch must test a type before its base types.
            var exceptions = localExceptions.Combine(context.CompilationProvider.Select(static (c, ct) => ExceptionsFromReferences(c, ct)))
                .Select(static (x, _) => new EquatableArray<ExceptionModel>(x.Left.Where(e => e.Problem is null).Select(e => e with { Location = null })
                    .Concat(x.Right).GroupBy(e => e.Fqn).Select(g => g.First())
                    .OrderByDescending(e => e.Depth).ThenBy(e => e.Fqn, System.StringComparer.Ordinal)))
                .WithTrackingName("Exceptions");

            // [ClientOnly] classes: translated to JavaScript in the project that declares them. Their helpers are emitted
            // there, whatever kind of project it is; the server serves every script it can see (its own and referenced ones).
            var clientOnly = context.SyntaxProvider
                .ForAttributeWithMetadataName(JsTranslator.ClientOnlyAttributeName,
                    static (node, _) => node is TypeDeclarationSyntax and not InterfaceDeclarationSyntax,
                    static (ctx, _) => ctx.TargetNode)
                .Collect()
                .Combine(context.CompilationProvider)
                .SelectMany(static (x, _) => ClientInput.Each(x.Left, x.Right))
                .WithComparer(ClientInput.Comparer.Instance)
                .Select(static (x, ct) => x.Read(ct))
                .WithTrackingName("ClientOnlyRead")
                .Collect()
                .Combine(context.CompilationProvider)
                .Select(static (x, _) => { ClientSources.Forget(x.Right); return x.Left.OfType<ClientOnlyModel>().ToList(); })
                .Select(static (x, _) => new EquatableArray<ClientOnlyModel>(x.GroupBy(m => m.ScriptName).Select(g => g.First())
                    .OrderBy(m => m.ScriptName, System.StringComparer.Ordinal)))
                .WithTrackingName("ClientOnlyClasses");
            // A referenced project's class whose script tells types apart that this one, or another here, has more of: again, with all of them.
            var retold = context.SyntaxProvider.CreateSyntaxProvider(static (node, _) => node is TypeDeclarationSyntax { BaseList: not null }, static (ctx, _) => ctx.Node)
                .Collect()
                .Combine(context.CompilationProvider)
                .Select(static (x, _) => new ClientInput(x.Left, x.Right, whole: true))
                .WithComparer(ClientInput.Comparer.Instance)
                .Select(static (x, ct) =>
                {
                    if (!IsServer(x.Compilation)) { x.Carries = false; return new RetoldModel(default, default); }
                    try { return ClientOnly.Retell(x, ct); }
                    finally { ClientSources.Forget(x.Compilation); }
                })
                .WithTrackingName("ClientOnlyRetold");
            var scriptSources = clientOnly.Combine(context.CompilationProvider.Select(static (c, ct) => ScriptsFromReferences(c, ct)));
            var scripts = scriptSources.Combine(retold)
                .Select(static (x, _) => new EquatableArray<ClientScriptModel>(x.Left.Left.Where(m => m.Script is not null)
                    .Select(m => new ClientScriptModel(m.ScriptName, m.Script!)).Concat(x.Right.Scripts).Concat(x.Left.Right)
                    .GroupBy(s => s.Name).Select(g => g.First()).OrderBy(s => s.Name, System.StringComparer.Ordinal)))
                .WithTrackingName("ClientScripts");
            // Two [ClientOnly] classes of one name (this project's and a reference's, or two references'): the browser
            // keeps one script under that name, so the other's methods would be missing.
            var scriptClashes = scriptSources
                .Select(static (x, _) => new EquatableArray<string>(x.Left.Select(m => new ClientScriptModel(m.ScriptName, m.Script ?? "")).Concat(x.Right)
                    .Distinct().GroupBy(s => s.Name).Where(g => g.Count() > 1).Select(g => g.Key).OrderBy(n => n, System.StringComparer.Ordinal)));
            var callsMapRemoteServices = context.SyntaxProvider
                .CreateSyntaxProvider(
                    static (node, _) => node is InvocationExpressionSyntax
                    {
                        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "MapRemoteServices" }
                                    or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "MapRemoteServices" }
                                    or IdentifierNameSyntax { Identifier.ValueText: "MapRemoteServices" }
                    },
                    static (_, _) => true)
                .Collect()
                .Select(static (calls, _) => calls.Length > 0);
            // A library or a test project serves no pages: the app that references it maps the script.
            var servesNoPages = context.AnalyzerConfigOptionsProvider.Select(static (o, _) =>
                o.GlobalOptions.TryGetValue("build_property.OutputType", out var type) && string.Equals(type.Trim(), "Library", System.StringComparison.OrdinalIgnoreCase)
                || o.GlobalOptions.TryGetValue("build_property.IsTestProject", out var test) && string.Equals(test.Trim(), "true", System.StringComparison.OrdinalIgnoreCase));
            var clientOnlyDiagnostics = clientOnly.Combine(scripts).Combine(capabilities).Combine(callsMapRemoteServices).Combine(enabled).Combine(scriptClashes).Combine(servesNoPages).Combine(retold)
                .Select(static (x, _) =>
                {
                    var (((((((models, served), caps), maps), on), clashes), noPages), again) = x;
                    var found = models.SelectMany(m => m.Diagnostics).ToList();
                    if (on && caps.IsServer && caps.Supported && !caps.FromReference && served.Count > 0 && !maps && !noPages)
                        found.Add(Diag(Diagnostics.ClientScriptNotServed, null, string.Join(", ", served.Select(s => s.Name))));
                    if (on && caps.IsServer && caps.Supported && !caps.FromReference && !noPages) found.AddRange(again.Diagnostics);
                    if (on && caps.IsServer && caps.Supported && !caps.FromReference)
                        foreach (var name in clashes)
                            found.Add(Diag(Diagnostics.InvalidClientOnly, null,
                                $"Two [ClientOnly] classes are named '{name}' (in this project and the projects it references): the browser loads one script under that name, so the other's methods would be missing; rename one of them"));
                    return new EquatableArray<DiagnosticInfo>(found);
                });

            // Diagnostics: their own output, joined with the compilation so they get real source locations
            // (squiggles, #pragma suppression). Re-runs on every edit but only reports; emitting code stays cached.
            var diagnostics = interfaces.Combine(classes).Combine(capabilities).Combine(enabled).Combine(callsAddRemoteServices)
                .Combine(clientClasses).Combine(unusedLibrary).Combine(misplaced).Combine(exceptionDiagnostics).Combine(clientOnlyDiagnostics)
                .Select(static (x, _) =>
                {
                    var (((((((((models, classInfos), caps), on), calls), clients), unused), wrongPlace), badExceptions), clientOnlyFound) = x;
                    var found = ProjectDiagnostics(models.ToList(), classInfos.Select(c => c!).ToList(), caps, on, calls, unused);
                    found.AddRange(ClientDiagnostics(models, clients, generatesClient: on && caps.Supported && !caps.FromReference && caps.IsClient && !caps.IsServer && !unused));
                    found.AddRange(wrongPlace);
                    found.AddRange(badExceptions);
                    found.AddRange(clientOnlyFound);
                    return new EquatableArray<DiagnosticInfo>(found);
                })
                .Combine(context.CompilationProvider);

            context.RegisterSourceOutput(diagnostics, static (spc, x) =>
            {
                foreach (var d in x.Left)
                {
                    if (d.Id == Diagnostics.NeedsNet8.Id)
                    {
                        var isServer = IsServer(x.Right);
                        spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.NeedsNet8, null, isServer ? "server" : "client", Missing(x.Right, isServer)));
                        continue;
                    }
                    var tree = d.Location is null ? null : x.Right.SyntaxTrees.FirstOrDefault(t => t.FilePath == d.Location.Path);
                    // (Two files of one path: the span may be the other's.)
                    if (tree is not null && d.Location!.Span.End > tree.Length) tree = null;
                    var location = tree is not null ? Location.Create(tree, d.Location!.Span) : d.Location?.ToLocation();
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.ById[d.Id], location, d.Arguments.Cast<object>().ToArray()));
                }
            });

            // Code: inputs without locations, so edits that only move code around never regenerate it.
            var emitInput = interfaces.Combine(classes).Combine(capabilities).Combine(clientClasses)
                .Select(static (x, _) =>
                {
                    var (((models, classInfos), caps), clientInfos) = x;
                    // The usable [RemoteClient] classes, one per interface (BAG026 reports the rest), without locations.
                    var clients = new EquatableArray<ClientClassModel>(clientInfos
                        .Where(c => c.Problem is null).GroupBy(c => c.InterfaceFqn).Where(g => g.Count() == 1)
                        .Select(g => g.First()).Where(c => !c.Notes.Any()) // a class that gets the contract wrong (BAG026): the generated proxy stands alone
                        .Select(c => c with { Location = null }));
                    // The other [RemoteClient] classes that can take a stub part (their own code keeps compiling while BAG026 stands).
                    var stubs = new EquatableArray<ClientClassModel>(clientInfos
                        .Where(c => c.CanStub && !clients.Any(u => u.Fqn == c.Fqn)).GroupBy(c => c.Fqn).Select(g => g.First() with { Location = null }));
                    var implementations = classInfos.SelectMany(c => c!.Implementations).ToList();
                    var valid = models.Where(m => !m.HasErrors)
                        .Select(m => m with
                        {
                            Diagnostics = default,
                            Routes = default,
                            Location = null,
                            Methods = new EquatableArray<MethodModel>(m.Methods.Select(x => x with { Location = null })),
                        })
                        .ToList();
                    var known = new HashSet<string>(valid.Select(v => v.Fqn));
                    var ambiguous = new HashSet<string>(Ambiguous(implementations).Select(g => g.Key));
                    var registrations = implementations
                        .Where(i => known.Contains(i.InterfaceFqn) && !ambiguous.Contains(i.InterfaceFqn))
                        .Select(i => i with { Location = null })
                        .Distinct()
                        .OrderBy(i => i.InterfaceFqn, System.StringComparer.Ordinal);
                    return (Interfaces: new EquatableArray<InterfaceModel>(valid), Registrations: new EquatableArray<ImplementationModel>(registrations), Caps: caps, Clients: clients, Stubs: stubs);
                })
                .WithTrackingName("EmitInput");

            // Property initializers and constructors (those that run code) of this project's data types, as JavaScript:
            // compiled code doesn't keep them, so a project that references this one reads them here to make the types,
            // and read them from JSON, as .NET does.
            var clientDefaultNodes = context.SyntaxProvider
                .CreateSyntaxProvider(
                    static (node, _) => node is PropertyDeclarationSyntax { Parent: TypeDeclarationSyntax } p
                        ? p.Initializer is not null || p.ExpressionBody is not null || p.Modifiers.Any(m => m.Text is "virtual" or "override")
                          || p.AccessorList?.Accessors.Any(a => a.Body is not null || a.ExpressionBody is not null) == true
                          || HasJsonAttribute(p.AttributeLists)
                          || !p.Modifiers.Any(m => m.Text == "public") && !p.Modifiers.Any(m => m.Text == "static")
                        : node is ConstructorDeclarationSyntax { Parent: TypeDeclarationSyntax } or TypeDeclarationSyntax { ParameterList: not null }
                                 or ClassDeclarationSyntax { BaseList: not null } or RecordDeclarationSyntax { BaseList: not null }
                          // (Data types with nothing to record: the file then says they were looked at.)
                          || node is TypeDeclarationSyntax and not InterfaceDeclarationSyntax && ((TypeDeclarationSyntax)node).Members.Any(m => m is PropertyDeclarationSyntax || m is FieldDeclarationSyntax field && !field.Modifiers.Any(x => x.Text is "static" or "const"))
                          || node is FieldDeclarationSyntax { Parent: TypeDeclarationSyntax } f && HasJsonAttribute(f.AttributeLists),
                    static (ctx, _) => (Path: ctx.Node.SyntaxTree.FilePath, ctx.Node.Span))
                .Collect();
            // <BlazorAutoGenRecordClientData>false</BlazorAutoGenRecordClientData> turns the records off.
            var recordClientData = context.AnalyzerConfigOptionsProvider.Select(static (o, _) =>
                !(o.GlobalOptions.TryGetValue("build_property.BlazorAutoGenRecordClientData", out var v)
                  && string.Equals(v.Trim(), "false", System.StringComparison.OrdinalIgnoreCase)));
            // The translation, with the semantic model, runs here and not in the step above, which can't see the switches:
            // turned off, a project pays nothing for it on each edit.
            // A server app's data types are used in the app itself, from their source: no project references it (but for its
            // tests), so it writes none, and doesn't pay for its entities on each edit.
            var isExecutable = context.AnalyzerConfigOptionsProvider.Select(static (o, _) =>
                o.GlobalOptions.TryGetValue("build_property.OutputType", out var v) && string.Equals(v.Trim(), "Exe", System.StringComparison.OrdinalIgnoreCase));
            var isServerApp = capabilities.Select(static (c, _) => c.IsServer).Combine(isExecutable).Select(static (x, _) => x.Left && x.Right);
            // Nor for an edit in a method's body, which none of it depends on: most edits, and with hundreds of data types
            // translating them all again takes longer than everything else here (see DeclarationsComparer).
            var clientDefaults = clientDefaultNodes.Combine(enabled.Combine(recordClientData)).Combine(isServerApp).Combine(context.CompilationProvider)
                .Select(static (x, _) => new ClientDefaultsInput(x.Left.Left.Left, x.Left.Left.Right.Left, x.Left.Left.Right.Right, x.Left.Right, x.Right))
                .WithComparer(DeclarationsComparer.Instance)
                .Select(static (x, ct) =>
                {
                    var (nodes, enabledHere, record, serverApp, compilation) = x;
                    if (serverApp || nodes.IsEmpty || compilation.GetTypeByMetadataName(JsTranslator.ClientDefaultAttributeName) is null) return (Write: false, Records: default(EquatableArray<ClientDefaultModel>));
                    // Off (or the generator off here), one record says so (type "", property ""): [ClientOnly] code elsewhere
                    // that makes, reads or sends these types then fails the build instead of missing what they do.
                    if (!enabledHere || !record) return (Write: true, Records: new EquatableArray<ClientDefaultModel>(new[] { ClientOnly.NotRecorded }));
                    var spans = nodes.ToLookup(n => n.Path, n => n.Span);
                    var trees = compilation.SyntaxTrees.Where(t => spans.Contains(t.FilePath)).ToList();
                    var found = new List<ClientDefaultModel>[trees.Count];
                    ClientInput.Each(trees.Count, i =>
                    {
                        var root = trees[i].GetRoot(ct);
                        var model = compilation.GetSemanticModel(trees[i]);
                        found[i] = spans[trees[i].FilePath].Where(span => root.FullSpan.Contains(span)).SelectMany(span => ClientOnly.ReadDefault(root.FindNode(span, getInnermostNodeForTie: true), model, ct)).ToList();
                    }, ct);
                    return (Write: true, Records: new EquatableArray<ClientDefaultModel>(found.SelectMany(f => f).Distinct() // (a partial property's two parts record the same)
                        .OrderBy(d => d.Type, System.StringComparer.Ordinal).ThenBy(d => d.Property, System.StringComparer.Ordinal)));
                })
                .WithTrackingName("ClientDefaults");
            context.RegisterSourceOutput(clientDefaults, static (spc, defaults) =>
            {
                if (defaults.Write) spc.AddSource("Blazor.AutoGen.ClientDefaults.g.cs", ClientOnly.EmitDefaults(defaults.Records.ToList()));
            });

            // The code of its data types, for the methods, operators and static fields [ClientOnly] methods elsewhere use. From the
            // syntax alone: an edit reads its own file again, and writes the group its types are in.
            var clientSourceNodes = context.SyntaxProvider.CreateSyntaxProvider(static (node, _) => ClientSources.IsRecorded(node), static (ctx, _) => ctx.Node).Collect();
            var globalUsings = context.SyntaxProvider.CreateSyntaxProvider(static (node, _) => node is UsingDirectiveSyntax u && u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword), static (ctx, _) => ClientSources.GlobalUsing((UsingDirectiveSyntax)ctx.Node)).Collect()
                .Select(static (x, _) => string.Concat(x.Distinct().OrderBy(u => u, System.StringComparer.Ordinal)));
            var compiles = context.CompilationProvider.Select(static (c, _) => (Known: c.GetTypeByMetadataName(JsTranslator.ClientDefaultAttributeName) is not null, Language: c is Microsoft.CodeAnalysis.CSharp.CSharpCompilation { LanguageVersion: var version } ? (int)version : 0, Nullable: c.Options.NullableContextOptions != NullableContextOptions.Disable, c.Options.CheckOverflow));
            var recordsSources = compiles.Select(static (x, _) => x.Known).Combine(enabled.Combine(recordClientData)).Combine(isServerApp).Select(static (x, _) => x.Left.Left && x.Left.Right.Left && x.Left.Right.Right && !x.Right);
            var clientSources = clientSourceNodes.Combine(recordsSources).Select(static (x, ct) => new EquatableArray<ClientSourceModel>(x.Right ? x.Left.Select(n => ClientSources.Read(n, ct)) : Enumerable.Empty<ClientSourceModel>()));
            context.RegisterSourceOutput(clientSources.Select(static (x, _) => x.Any(s => s.HasCode)).Combine(globalUsings).Combine(compiles).Combine(recordsSources), static (spc, x) =>
            {
                var (((any, usings), options), records) = x;
                if (any && records) spc.AddSource("Blazor.AutoGen.ClientSources.g.cs", ClientSources.EmitGlobals(usings, options.Nullable, options.CheckOverflow, options.Language));
            });
            context.RegisterSourceOutput(clientSources.Combine(recordsSources).SelectMany(static (x, _) => x.Right && x.Left.Any(s => s.HasCode) ? ClientSources.Groups(x.Left.ToList()) : Enumerable.Empty<ClientSourceGroup>()), static (spc, group) =>
                spc.AddSource("Blazor.AutoGen.ClientSources." + group.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".g.cs", ClientSources.EmitGroup(group)));

            context.RegisterSourceOutput(clientOnly.Select(static (x, _) => new EquatableArray<ClientOnlyModel>(x.Select(m => m with { Diagnostics = default })))
                    .Combine(capabilities.Select(static (c, _) => c.IsServer)).Combine(servesNoPages),
                static (spc, x) =>
                {
                    var ((models, server), noPages) = x;
                    if (models.Count > 0) spc.AddSource("Blazor.AutoGen.ClientOnly.g.cs", ClientOnly.Emit(models.ToList(), served: server && !noPages));
                });

            context.RegisterSourceOutput(emitInput.Combine(enabled).Combine(unusedLibrary).Combine(exceptions).Combine(scripts).Combine(clientOnly.Select(static (x, _) => x.Any(m => m.Script is null))), static (spc, input) =>
            {
                var (((((x, on), unused), marked), served), scriptErrors) = input;
                // A referenced assembly's generated code is visible here (InternalsVisibleTo, as test projects often get):
                // a second copy would make every AddRemoteServices()/MapRemoteServices()/AddRemoteClients() call ambiguous.
                var generates = on && x.Caps.Supported && !x.Caps.FromReference;
                if (generates && x.Caps.IsServer)
                    spc.AddSource("Blazor.AutoGen.Server.g.cs", ServerEmitter.Emit(x.Interfaces.ToList(), x.Registrations.ToList(), x.Caps, marked.ToList(), served.ToList(), scriptErrors));
                if (generates && x.Caps.IsClient && !x.Caps.IsServer && !unused)
                    spc.AddSource("Blazor.AutoGen.Client.g.cs", ClientEmitter.Emit(x.Interfaces.ToList(), x.Caps, x.Clients.ToList(), x.Stubs.ToList(), marked.ToList()));
                // No client here (a server project, a library that never calls AddRemoteClients(), generation off, or a
                // referenced project's generated code in use): a [RemoteClient] class can't be one (BAG026 says so), but its
                // own code still compiles. Not below .NET 8, which has its own error.
                else if (x.Caps.Supported && ClientEmitter.Stubs(x.Clients.Concat(x.Stubs)) is { Length: > 0 } stubs)
                    spc.AddSource("Blazor.AutoGen.ClientStubs.g.cs", "// <auto-generated/> by Blazor.AutoGen\n#nullable enable\n" + stubs);
            });
        }

        private static DiagnosticInfo Diag(DiagnosticDescriptor descriptor, LocationInfo? location, params string[] args) =>
            new(descriptor.Id, location, new EquatableArray<string>(args));

        private static List<DiagnosticInfo> ProjectDiagnostics(IReadOnlyList<InterfaceModel> models, IReadOnlyList<ClassInfo> classInfos, Capabilities caps, bool enabled, bool callsAddRemoteServices, bool unusedLibrary)
        {
            var found = models.SelectMany(m => m.Diagnostics).ToList();

            // Code would be generated here, but the target can't compile it: one error instead of dozens in generated files.
            // The arguments are filled in where the diagnostic is reported, from the compilation.
            // A client library that never calls AddRemoteClients() generates nothing anyway (a netstandard2.0 contracts build).
            if (enabled && !caps.Supported && !caps.FromReference && models.Count > 0 && (caps.IsServer || caps.IsClient && !unusedLibrary))
                found.Add(new DiagnosticInfo(Diagnostics.NeedsNet8.Id, null, default));
            // This project's own interfaces next to a referenced project's visible generated code: two copies of the
            // extension class, so calls to it are ambiguous. Said once per interface, at its declaration.
            if (enabled && caps.Supported && !caps.FromReference && caps.VisibleCopy is { } copy && (caps.IsServer || caps.IsClient))
                foreach (var m in models.Where(m => m.Location is not null))
                    found.Add(Diag(Diagnostics.VisibleGeneratedCopy, m.Location, m.RouteName, copy,
                        caps.IsServer ? "AddRemoteServices() and MapRemoteServices()" : "AddRemoteClients()"));

            var routes = models.SelectMany(m => m.Routes).ToList();

            // Two remote endpoints with the same route and HTTP method (ASP.NET Core compares routes case-insensitively).
            // The same route with different methods is fine: GET and DELETE of one resource, say.
            foreach (var group in routes.GroupBy(r => (Routes.Comparable(r.Route), r.Method)).Where(g => g.Count() > 1))
            {
                var all = group.ToList();
                var located = all.Where(r => r.Location is not null).ToList();
                foreach (var r in located.Count > 0 ? located : all.Take(1))
                    found.Add(Diag(Diagnostics.DuplicateRoute, r.Location, r.Route, r.Display,
                        string.Join(", ", all.Where(o => !ReferenceEquals(o, r)).Select(o => $"'{o.Display}'")), r.Method));
            }

            // BAG009 and BAG014 are about the code AddRemoteServices() and MapRemoteServices() would contain; a project that
            // generates nothing (a test project with two fakes of one interface, say) has nothing to fix.
            // Nor does one that uses a referenced assembly's generated code.
            if (!caps.IsServer || !enabled || caps.FromReference) return found;

            if (callsAddRemoteServices)
                foreach (var group in Ambiguous(classInfos.SelectMany(c => c.Implementations)))
                    found.AddRange(group.Select(i => Diag(Diagnostics.MultipleImplementations, i.Location, group.Key)));

            // A remote endpoint that a controller action would also match: same route, and the action takes that
            // HTTP method (or any, when it has no verb attribute).
            var controllers = classInfos.Select(c => c.Controller).Where(c => c is not null).Distinct().ToList();
            var controllerRoutes = controllers.SelectMany(c => c!.Routes).ToLookup(r => Routes.Comparable(r.Route));
            foreach (var r in routes)
            {
                var hits = controllerRoutes[Routes.Comparable(r.Route)].Where(h => h.Method == "*" || h.Method == r.Method).ToList();
                if (hits.Count > 0)
                    found.Add(Diag(Diagnostics.ControllerConflict, r.Location ?? hits[0].Location, r.Route, r.Display,
                        string.Join(", ", hits.Select(h => h.Display).Distinct()), r.Method));
            }

            // Controllers have a naming pattern, remote endpoints don't follow one yet: say exactly what to add.
            var defaultNamed = models.Where(m => m.DefaultNaming).Select(m => m.AssemblyName).Distinct().ToList();
            if (defaultNamed.Count > 0 && Routes.Suggest(controllers!) is { } suggestion)
                found.Add(Diag(Diagnostics.ConventionSuggestion,
                    controllers.First(c => c!.ClassTemplates.Count > 0)!.Location,
                    suggestion.Example, suggestion.Template,
                    suggestion.Casing is null ? "" : ", Casing = Blazor.AutoGen.RemoteRouteCasing." + suggestion.Casing,
                    string.Join(", ", defaultNamed)));

            return found;
        }

        // BAG026 for [RemoteClient] classes that can't be used; BAG025 for excluded methods a project that generates the
        // client has no implementation of.
        private static IEnumerable<DiagnosticInfo> ClientDiagnostics(EquatableArray<InterfaceModel> models, EquatableArray<ClientClassModel> clients, bool generatesClient)
        {
            foreach (var c in clients.Where(c => c.Problem is not null))
                yield return Diag(Diagnostics.InvalidClientSetup, c.Location, c.Problem!);
            var usable = clients.Where(c => c.Problem is null).GroupBy(c => c.InterfaceFqn).ToList();
            foreach (var group in usable.Where(g => g.Count() > 1))
                foreach (var c in group)
                    yield return Diag(Diagnostics.InvalidClientSetup, c.Location,
                        $"Several [RemoteClient] classes name '{c.InterfaceFqn.Replace("global::", "")}' ({string.Join(", ", group.Select(o => o.Name))}); keep one.");
            if (!generatesClient)
            {
                // The class only works where the generator writes the client into it.
                foreach (var c in clients.Where(c => c.Problem is null))
                    yield return Diag(Diagnostics.InvalidClientSetup, c.Location,
                        $"[RemoteClient] class '{c.Name}' is in a project that doesn't generate the client (a server project, a library that never calls AddRemoteClients(), one with BlazorAutoGenEnabled false, or one that uses a referenced project's generated code), so nothing is added to it: move it to the project that calls AddRemoteClients().");
                yield break;
            }
            foreach (var m in models.Where(m => !m.HasErrors))
            {
                var client = usable.FirstOrDefault(g => g.Key == m.Fqn && g.Count() == 1)?.First();
                if (client is not null)
                    foreach (var note in client.Notes)
                        yield return Diag(Diagnostics.InvalidClientSetup, client.Location, note);
                if (client is not null)
                    foreach (var method in m.Methods.Where(x => x.IsRemote && client.Members.Contains(x.ClientKey)))
                        yield return Diag(Diagnostics.InvalidClientSetup, client.Location,
                            $"'{client.Name}' has '{method.Name}' (its own or a base class's), which the generator writes for it: remove it, or mark '{m.TypeName}.{method.Name}' [Remote(Exclude = true)] to write it yourself.");
                foreach (var method in m.Methods.Where(x => x.Excluded))
                {
                    if (client is not null && client.Members.Contains(method.ClientKey)) continue;
                    var signature = $"public {method.RefReturn}{method.ReturnType} {method.Name}{method.TypeParameters}({Shared.Parameters(method)})";
                    var where = client is not null
                        ? $"'{client.Name}'"
                        : $"an internal partial class marked [RemoteClient(typeof({m.TypeName}))] in this project";
                    yield return Diag(Diagnostics.MissingClientMethod, client?.Location ?? method.Location ?? m.Location,
                        $"{m.TypeName}.{method.Name}", m.TypeName, signature, where);
                }
            }
        }

        private static IEnumerable<IGrouping<string, ImplementationModel>> Ambiguous(IEnumerable<ImplementationModel> implementations) =>
            implementations
                .GroupBy(i => (i.InterfaceFqn, i.ClassFqn)).Select(g => g.First()) // partial classes appear once per declaration
                .GroupBy(i => i.InterfaceFqn)
                .Where(g => g.Count() > 1);
        // Hot path: these run for every remote interface on every compilation change, so they compare
        // symbol names instead of allocating display strings.
        private static bool HasRemote(ISymbol symbol)
        {
            foreach (var attribute in symbol.GetAttributes())
                if (Is(attribute.AttributeClass, "RemoteAttribute", "Blazor", "AutoGen")) return true;
            return false;
        }

        private static bool IsExcluded(ISymbol symbol)
        {
            foreach (var attribute in symbol.GetAttributes())
                if (Is(attribute.AttributeClass, "RemoteAttribute", "Blazor", "AutoGen"))
                    foreach (var named in attribute.NamedArguments)
                        if (named.Key == "Exclude" && named.Value.Value is true) return true;
            return false;
        }

        /// <summary>
        /// The key a [RemoteClient] class's method and an interface method share when one implements the other: name,
        /// type parameter count, and parameter types (without nullable annotations) with their ref kinds.
        /// </summary>
        /// <remarks>The method's own type parameters are written by position (``0), so Foo&lt;T&gt;(T) and Foo&lt;U&gt;(U) match.</remarks>
        internal static string ClientKey(IMethodSymbol method, string name)
        {
            var parameters = method.Parameters.Select(p => Modifier(p.RefKind) + Positional(method, p.Type));
            return $"{name}`{method.Arity}({string.Join(",", parameters)})";
        }

        // The type as TypeOf writes it, with the method's own type parameters by position (``0).
        private static string Positional(IMethodSymbol method, ITypeSymbol t)
        {
            var type = TypeOf(t);
            for (var i = 0; i < method.TypeParameters.Length; i++)
                type = System.Text.RegularExpressions.Regex.Replace(type,
                    $@"(?<![\w.:@]){System.Text.RegularExpressions.Regex.Escape(method.TypeParameters[i].Name)}\b", "``" + i);
            return type;
        }

        // A class marked [RemoteClient(typeof(IFoo))]: what it implements itself, and why it can't be used, if it can't.
        private static ClientClassModel ReadClientClass(GeneratorAttributeSyntaxContext ctx)
        {
            var type = (INamedTypeSymbol)ctx.TargetSymbol;
            var contract = ctx.Attributes[0].ConstructorArguments.FirstOrDefault().Value as INamedTypeSymbol;
            var label = $"[RemoteClient] class '{type.Name}'";
            string? problem =
                contract is null || !IsRemoteInterface(contract) ? $"{label} must name a [Remote] interface: [RemoteClient(typeof(IMyService))]."
                : ctx.TargetNode is RecordDeclarationSyntax ? $"{label} must be a class, not a record: the generator writes a partial class."
                : !((TypeDeclarationSyntax)ctx.TargetNode).Modifiers.Any(SyntaxKind.PartialKeyword) ? $"{label} must be partial: the generator writes the rest of it."
                : type.IsFileLocal ? $"{label} must not be file-local: the generator writes its other part in another file."
                : type.ContainingType is not null ? $"{label} must not be nested in another type."
                : type.IsGenericType || type.IsStatic || type.IsAbstract ? $"{label} must not be generic, static or abstract."
                : type.DeclaredAccessibility == Accessibility.Public ? $"{label} must be internal: its generated constructor takes an internal type."
                : type.InstanceConstructors.Any(c => !c.IsImplicitlyDeclared) ? $"{label} must not declare a constructor: the generator writes it (get services from the 'Services' property)."
                : type.BaseType is { SpecialType: not SpecialType.System_Object } b
                  && !b.InstanceConstructors.Any(c => c.Parameters.All(p => p.IsOptional || p.IsParams) && ctx.SemanticModel.Compilation.IsSymbolAccessibleWithin(c, type))
                    ? $"{label} needs a base class with a parameterless constructor: the generated constructor calls it."
                : type.GetMembers().FirstOrDefault(x => !x.IsImplicitlyDeclared && x.Name is "HttpClient" or "Services" or "__http" or "__i") is { } clash
                    ? $"{label} must not declare '{clash.Name}': the generator adds a member with that name."
                : null;
            var members = new List<string>();
            var returns = new Dictionary<string, (string Type, string Display)>(); // implicit implementations' return types, by key
            var hidden = new HashSet<string>(); // non-public or static methods declared here: they clash with a generated public one
            var explicitKeys = new HashSet<string>(); // implemented explicitly: another method with the name is no concern
            var named = new HashSet<string>(type.GetMembers().Where(x => x is not IMethodSymbol && !x.IsImplicitlyDeclared).Select(x => x.Name)); // properties, fields...
            foreach (var member in type.GetMembers())
                if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary } own && (own.IsStatic || own.DeclaredAccessibility != Accessibility.Public))
                    hidden.Add(ClientKey(own, own.Name));
            // Its own methods and those it inherits: a base class can implement the interface's methods too.
            for (var t = type; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType)
            {
                foreach (var member in t.GetMembers())
                {
                    if (member is not IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation, IsStatic: false } method) continue;
                    // An explicit implementation counts only for the contract (or an interface it inherits): IOther.Foo(int)
                    // doesn't implement IFoo.Foo(int).
                    var name = method.MethodKind == MethodKind.ExplicitInterfaceImplementation
                        ? method.ExplicitInterfaceImplementations.FirstOrDefault(x => contract is not null
                            && (SymbolEqualityComparer.Default.Equals(x.ContainingType, contract)
                                || contract.AllInterfaces.Contains(x.ContainingType, SymbolEqualityComparer.Default)))?.Name
                        : method.DeclaredAccessibility == Accessibility.Public ? method.Name : null; // implicit: must be public
                    if (name is null) continue;
                    var key = ClientKey(method, name);
                    members.Add(key);
                    if (method.MethodKind == MethodKind.ExplicitInterfaceImplementation) explicitKeys.Add(key);
                    // Which interface each explicit one is for ("global::IB|key"): the generated forwarders skip those.
                    foreach (var x in method.ExplicitInterfaceImplementations) members.Add(Display(x.ContainingType) + "|" + ClientKey(method, x.Name));
                    // The most derived one wins, as it does for the compiler.
                    if (method.MethodKind == MethodKind.Ordinary && !returns.ContainsKey(key))
                        returns[key] = (method.RefKind + Positional(method, method.ReturnType), method.ReturnType.ToDisplayString());
                }
            }
            // What the class gets wrong about the contract's methods (BAG026): the right name and parameters with another
            // return type (else CS0738), or a non-public method where the generator writes a public one (else CS0111).
            var notes = new List<string>();
            if (contract is not null && problem is null)
            {
                var contractName = contract.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
                foreach (var m in new[] { contract }.Concat(contract.AllInterfaces).SelectMany(i => i.GetMembers().OfType<IMethodSymbol>())
                             .Where(m => m.MethodKind == MethodKind.Ordinary && !m.IsStatic && m.IsAbstract)) // default methods: the generator writes none
                {
                    var key = ClientKey(m, m.Name);
                    var generated = !IsExcluded(m) && (HasRemote(contract) || HasRemote(m)); // the generator writes it, as a public method
                    if (returns.TryGetValue(key, out var r) && r.Type != m.RefKind + Positional(m, m.ReturnType) && !explicitKeys.Contains(key))
                        notes.Add($"{label} declares '{m.Name}' returning '{r.Display}', but '{contractName}.{m.Name}' returns '{m.ReturnType.ToDisplayString()}': change its return type.");
                    // Only where the generator writes a public method (remote ones) or the class must (excluded ones): a
                    // server-only method of a per-method interface gets an explicit stub, which a private helper doesn't clash with.
                    else if (!members.Contains(key) && hidden.Contains(key) && (IsExcluded(m) || HasRemote(contract) || HasRemote(m)))
                        notes.Add($"{label} declares a non-public or static '{m.Name}' with the parameters of '{contractName}.{m.Name}', which the generator writes as a public method: rename it, or make it public{(IsExcluded(m) ? "" : $" and mark '{contractName}.{m.Name}' [Remote(Exclude = true)]")}.");
                    else if (generated && !members.Contains(key) && named.Contains(m.Name))
                        notes.Add($"{label} declares a member named '{m.Name}' (not a method), which clashes with the public method '{contractName}.{m.Name}' the generator writes: rename it.");
                }
            }
            // Keywords stay escaped (App.@event), as the emitted namespace declaration needs.
            var ns = type.ContainingNamespace is { IsGlobalNamespace: false } n ? n.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "") : "";
            return new ClientClassModel(contract is null ? "" : Display(contract), ns,
                type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), Display(type),
                new EquatableArray<string>(members.Distinct()), problem, LocationInfo.From(type, lineSpan: false),
                new EquatableArray<string>(notes.Distinct()),
                CanStub: ctx.TargetNode is ClassDeclarationSyntax cls && cls.Modifiers.Any(SyntaxKind.PartialKeyword)
                         && type.ContainingType is null && !type.IsGenericType && !type.IsStatic && !type.IsFileLocal,
                StubHttpClient: type.GetMembers("HttpClient").All(x => x.IsImplicitlyDeclared),
                StubServices: type.GetMembers("Services").All(x => x.IsImplicitlyDeclared));
        }

        /// <summary>True when <paramref name="type"/> is <c>{ns}.{name}</c>, e.g. Is(t, "Task", "System", "Threading", "Tasks").</summary>
        private static bool Is(ISymbol? type, string name, params string[] ns)
        {
            if (type is null || type.Name != name) return false;
            var current = type.ContainingNamespace;
            for (var i = ns.Length - 1; i >= 0; i--)
            {
                if (current is null || current.Name != ns[i]) return false;
                current = current.ContainingNamespace;
            }
            return current is { IsGlobalNamespace: true };
        }

        private static bool IsCancellationToken(ITypeSymbol type) => Is(type, "CancellationToken", "System", "Threading");

        // Every class's AllInterfaces passes through here (IDisposable, IEquatable<T>, IComponent...), so the answer
        // is cached per interface, and interfaces from assemblies that can't see [Remote] are rejected unread.
        private static bool IsRemoteInterface(INamedTypeSymbol type) =>
            type.TypeKind == TypeKind.Interface
            && CanDeclareRemote(type.ContainingAssembly)
            && RemoteInterfaceCache.GetValue(type.OriginalDefinition,
                static t => new Box<bool>(HasRemote(t) || t.GetMembers().OfType<IMethodSymbol>().Any(HasRemote))).Value;

        private static bool CanDeclareRemote(IAssemblySymbol? assembly) =>
            assembly is not null && AssemblyCache.GetValue(assembly, static a => new Box<bool>(
                a is ISourceAssemblySymbol || a.Name == AttributeAssembly
                || a.Modules.Any(m => m.ReferencedAssemblies.Any(r => r.Name == AttributeAssembly)))).Value;

        // A referenced assembly's symbol is shared by every compilation with the same references (Roslyn reuses them), so
        // each assembly is walked once, not on every edit. Only the accessibility check depends on the compilation.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IAssemblySymbol, ReferenceScan> ReferenceCache = new();

        private sealed class ReferenceScan
        {
            public readonly List<(INamedTypeSymbol Type, InterfaceModel Model)> Interfaces = new();
            public readonly List<(INamedTypeSymbol Type, ExceptionModel Model)> Exceptions = new();
            public readonly List<ClientScriptModel> Scripts = new();
        }

        private static IEnumerable<ReferenceScan> Scans(Compilation compilation, CancellationToken ct) =>
            compilation.SourceModule.ReferencedAssemblySymbols
                .Where(a => a.Modules.Any(m => m.ReferencedAssemblies.Any(r => r.Name == AttributeAssembly)))
                .Select(a => ReferenceCache.GetValue(a, x => Remote(x, ct)));

        private static EquatableArray<InterfaceModel> FromReferences(Compilation compilation, CancellationToken ct) =>
            new(Scans(compilation, ct).SelectMany(s => s.Interfaces)
                .Where(x => compilation.IsSymbolAccessibleWithin(x.Type, compilation.Assembly)).Select(x => x.Model));

        private static EquatableArray<ExceptionModel> ExceptionsFromReferences(Compilation compilation, CancellationToken ct) =>
            new(Scans(compilation, ct).SelectMany(s => s.Exceptions)
                .Where(x => x.Model.Problem is null && compilation.IsSymbolAccessibleWithin(x.Type, compilation.Assembly)).Select(x => x.Model));

        private static EquatableArray<ClientScriptModel> ScriptsFromReferences(Compilation compilation, CancellationToken ct) =>
            new(Scans(compilation, ct).SelectMany(s => s.Scripts));

        // A cancelled walk throws out of the cache's factory, so nothing partial is stored.
        private static ReferenceScan Remote(IAssemblySymbol assembly, CancellationToken ct)
        {
            var found = new ReferenceScan();
            found.Scripts.AddRange(ClientOnly.FromAssembly(assembly));
            Walk(assembly.GlobalNamespace);
            return found;

            void Walk(INamespaceOrTypeSymbol container)
            {
                ct.ThrowIfCancellationRequested();
                foreach (var member in container.GetMembers())
                {
                    if (member is INamespaceSymbol ns) { Walk(ns); continue; }
                    if (member is not INamedTypeSymbol type) continue;
                    if (IsRemoteInterface(type) && Build(type, withDiagnostics: false, ct) is { } model) found.Interfaces.Add((type, model));
                    else if (type.TypeKind == TypeKind.Class && type.DeclaredAccessibility == Accessibility.Public
                             && type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == ExceptionAttributeName) is { } marked)
                        found.Exceptions.Add((type, ReadException(type, marked, withLocation: false)));
                    Walk(type);
                }
            }
        }

        // A [RemoteException] type and what's wrong with it, if anything (BAG030).
        internal static ExceptionModel ReadException(INamedTypeSymbol type, AttributeData attribute, bool withLocation)
        {
            var status = 400;
            foreach (var named in attribute.NamedArguments)
                if (named.Key == "StatusCode" && named.Value.Value is int s) status = s;
            var depth = 0;
            var isException = false;
            for (var b = type.BaseType; b is not null; b = b.BaseType, depth++)
                if (b.ToDisplayString() == "System.Exception") isException = true;
            var publicEverywhere = true;
            for (var t = type; t is not null; t = t.ContainingType)
                if (t.DeclaredAccessibility != Accessibility.Public || t.IsFileLocal) publicEverywhere = false;
            var name = type.ToDisplayString();
            var constructor = type.InstanceConstructors.FirstOrDefault(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 1 && c.Parameters[0].Type.SpecialType == SpecialType.System_String);
            // new T(message) doesn't compile (CS9035) if required members are left unset.
            var required = false;
            for (var t = type; t is not null; t = t.BaseType)
                required |= t.GetMembers().Any(m => m is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true });
            required &= constructor?.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute") == false;
            var problem =
                !isException ? $"[RemoteException] type '{name}' must derive from System.Exception."
                : type.IsAbstract || type.IsGenericType ? $"[RemoteException] type '{name}' can't be abstract or generic: the client creates it."
                : !publicEverywhere ? $"[RemoteException] type '{name}' must be public, and so must any type it is nested in: the server and the client both name it."
                : constructor is null
                    ? $"[RemoteException] type '{name}' needs a public constructor that takes only the message (string): the client creates it with the message the server sent."
                : required
                    ? $"[RemoteException] type '{name}' has required members its (string message) constructor doesn't set: the client creates it with only the message. Make them optional or mark the constructor [SetsRequiredMembers]."
                : status is < 400 or > 599 ? $"[RemoteException] on '{name}' has StatusCode {status}; use an error status from 400 to 599."
                : null;
            return new ExceptionModel(Display(type), name, status, depth, problem, withLocation ? LocationInfo.From(type, lineSpan: false) : null);
        }

        private static EquatableArray<ImplementationModel> Implementations(INamedTypeSymbol type)
        {
            List<ImplementationModel>? found = null;
            foreach (var i in type.AllInterfaces)
                if (IsRemoteInterface(i))
                    (found ??= []).Add(new ImplementationModel(Display(i), Display(type), LocationInfo.From(type, lineSpan: false)));
            return found is null ? default : new EquatableArray<ImplementationModel>(found);
        }

        // [Authorize], [AllowAnonymous] and authorization requirement attributes, by what they say: the class and its
        // arguments, [Authorize("P")] written as Policy = "P", named ones in order.
        private static IEnumerable<string> AuthorizationAttributes(IMethodSymbol method) =>
            method.GetAttributes()
                .Where(a => a.AttributeClass is { } c && c.AllInterfaces.Any(i => i.Name is "IAuthorizeData" or "IAllowAnonymous" or "IAuthorizationRequirementData"))
                .Select(a =>
                {
                    var named = a.NamedArguments.Select(n => n.Key + " = " + n.Value.ToCSharpString()).ToList();
                    var positional = a.ConstructorArguments.Select(c => c.ToCSharpString()).ToList();
                    if (a.AttributeClass!.Name == "AuthorizeAttribute" && positional.Count == 1) { named.Add("Policy = " + positional[0]); positional.Clear(); }
                    named.Sort(System.StringComparer.Ordinal);
                    return a.AttributeClass.Name + "(" + string.Join(", ", positional.Concat(named)) + ")";
                });

        private static bool IsFileLocal(INamedTypeSymbol? type)
        {
            for (; type is not null; type = type.ContainingType)
                if (type.IsFileLocal) return true;
            return false;
        }

        private static ClassInfo? ReadClass(GeneratorSyntaxContext ctx, CancellationToken ct)
        {
            // Implementations and controllers are only used by the server project (registrations, BAG009, BAG012).
            var compilation = ctx.SemanticModel.Compilation;
            if (!IsServer(compilation)) return null;
            if (ctx.SemanticModel.GetDeclaredSymbol(ctx.Node, ct) is not INamedTypeSymbol type) return null;

            // A file-local class can't be named from the generated file.
            var implementations = type.IsAbstract || type.IsStatic || type.IsGenericType || IsFileLocal(type)
                ? default
                : Implementations(type);
            if (implementations.Count > 0
                && (!compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)
                    || type.ContainingType?.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected))
                implementations = default;

            var controller = HasMvc(compilation) ? Controllers.Read(type) : null;
            return implementations.Count == 0 && controller is null ? null : new ClassInfo(implementations, controller);
        }
        // Per-symbol caches shared by every interface in a compilation. Symbols are immutable and unique per
        // compilation; the weak table drops entries along with the compilation, and is safe for concurrent use.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ITypeSymbol, Box<string>> DisplayCache = new();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ITypeSymbol, Box<string>> TypeOfCache = new();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ITypeSymbol, WireInfo> WireCache = new();

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<INamedTypeSymbol, Box<bool>> RemoteInterfaceCache = new();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IAssemblySymbol, Box<bool>> AssemblyCache = new();
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, Box<bool>> MvcCache = new();

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Compilation, Box<bool>> ServerCache = new();

        // Same test as Capabilities.IsServer, cached per compilation for the per-class transform.
        internal static bool IsServer(Compilation c) =>
            ServerCache.GetValue(c, static c => new Box<bool>(
                c.GetTypeByMetadataName("Microsoft.AspNetCore.Routing.IEndpointRouteBuilder") is not null
                && c.GetTypeByMetadataName("Microsoft.AspNetCore.Http.HttpRequestJsonExtensions") is not null)).Value;

        /// <summary>
        /// The first .NET 8 API the generated code needs that <paramref name="c"/> lacks, or null when it has them all.
        /// The client code needs .NET 6 HttpClient APIs; the server code ASP.NET Core 7 route groups, .NET 8 keyed
        /// service descriptors and System.Text.Json 8.
        /// </summary>
        private static string? Missing(Compilation c, bool server)
        {
            string[] needed = server
                ? ["Microsoft.AspNetCore.Routing.RouteGroupBuilder", "Microsoft.Extensions.DependencyInjection.FromKeyedServicesAttribute", "System.Text.Json.Serialization.JsonUnmappedMemberHandlingAttribute", "Blazor.AutoGen.RemoteServerOptions"]
                : ["System.Net.Http.HttpRequestOptions", "System.Net.Http.Headers.HttpHeadersNonValidated"];
            foreach (var name in needed)
                if (c.GetTypeByMetadataName(name) is null) return name;
            return null;
        }

        /// <summary>What the records of a project's data types are made from. (Kept while only method bodies change, with the
        /// compilation it came with: the spans are of that one's trees.)</summary>
        private sealed record ClientDefaultsInput(System.Collections.Immutable.ImmutableArray<(string Path, Microsoft.CodeAnalysis.Text.TextSpan Span)> Nodes, bool Enabled, bool Record, bool ServerApp, Compilation Compilation);

        /// <summary>
        /// Two inputs give the same records when their code differs only inside methods: initializers, constructors and
        /// getters can call a method, but what they mean doesn't depend on its body.
        /// </summary>
        private sealed class DeclarationsComparer : IEqualityComparer<ClientDefaultsInput>
        {
            public static readonly DeclarationsComparer Instance = new();

            public bool Equals(ClientDefaultsInput? x, ClientDefaultsInput? y)
            {
                if (ReferenceEquals(x, y)) return true;
                if (x is null || y is null || (x.Enabled, x.Record, x.ServerApp) != (y.Enabled, y.Record, y.ServerApp) || x.Nodes.Length != y.Nodes.Length) return false;
                var (a, b) = (x.Compilation, y.Compilation);
                return ReferenceEquals(a, b)
                       || a.AssemblyName == b.AssemblyName && a.Options.Equals(b.Options) && a.References.SequenceEqual(b.References, ReferenceEqualityComparer)
                       && a.SyntaxTrees.Count() == b.SyntaxTrees.Count() && a.SyntaxTrees.Zip(b.SyntaxTrees, SameTree).All(same => same);
            }

            // (The same reference objects: another project's edit gives a new one.)
            private static readonly IEqualityComparer<MetadataReference> ReferenceEqualityComparer = new SameObject();

            private sealed class SameObject : IEqualityComparer<MetadataReference>
            {
                public bool Equals(MetadataReference? x, MetadataReference? y) => ReferenceEquals(x, y);
                public int GetHashCode(MetadataReference obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            }

            public int GetHashCode(ClientDefaultsInput obj) => obj.Nodes.Length;

            private static bool SameTree(SyntaxTree a, SyntaxTree b) =>
                ReferenceEquals(a, b) || a.FilePath == b.FilePath && a.Options.Equals(b.Options) && Same(a.GetRoot(), b.GetRoot());

            private static bool Same(SyntaxNode a, SyntaxNode b)
            {
                if (a.IsEquivalentTo(b)) return true;
                // (Which of a primary constructor's parameters are kept is said by what the bodies name.)
                if (a is MethodDeclarationSyntax { Parent: TypeDeclarationSyntax within } && (within.ParameterList is not null || within.Modifiers.Any(SyntaxKind.PartialKeyword)) && !Names(a).SetEquals(Names(b))) return false;
                if (a.RawKind != b.RawKind || a is not (CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax or MethodDeclarationSyntax)) return false;
                var (left, right) = (Parts(a), Parts(b));
                return left.Count == right.Count && left.Zip(right, static (l, r) =>
                    l.AsNode() is { } m && r.AsNode() is { } n ? Same(m, n) : l.IsToken && r.IsToken && l.AsToken().IsEquivalentTo(r.AsToken())).All(same => same);
            }

            // What the code names by itself, and (apart, after a space) what it declares, or names of something else: x.Name, { Name = 1 }, Name: 1.
            private static HashSet<string> Names(SyntaxNode node) => new(node.DescendantTokens().Where(static t => t.IsKind(SyntaxKind.IdentifierToken)).Select(static t => t.Parent switch
            {
                IdentifierNameSyntax { Parent: MemberAccessExpressionSyntax of } name when of.Name == name => " ",
                IdentifierNameSyntax { Parent: MemberBindingExpressionSyntax or NameColonSyntax or NameEqualsSyntax or AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } } name
                    when name.Parent is not AssignmentExpressionSyntax set || set.Left == name => " ",
                IdentifierNameSyntax => "",
                _ => " ",
            } + t.ValueText));

            // A method's all but its body. (With a directive in it, #nullable or #if, the body reaches the code after it.)
            private static List<SyntaxNodeOrToken> Parts(SyntaxNode node) =>
                node.ChildNodesAndTokens().Where(c => node is not MethodDeclarationSyntax { ContainsDirectives: false } method || c.AsNode() is not { } part || part != method.Body && part != method.ExpressionBody).ToList();
        }

        // [JsonInclude] or [JsonExtensionData], by name.
        private static bool HasJsonAttribute(SyntaxList<AttributeListSyntax> lists) =>
            lists.Any(l => l.Attributes.Any(a => a.Name.ToString() is var name && (name.Contains("JsonInclude") || name.Contains("JsonExtensionData"))));

        /// <summary>
        /// The name of a referenced assembly whose generated extension class for this kind of project (server or client)
        /// is accessible here, which only InternalsVisibleTo allows (a test project of the server or of the .Client
        /// project); null when there is none.
        /// </summary>
        private static string? VisibleGeneratedCopy(Compilation c, bool server)
        {
            var name = server
                ? "Microsoft.AspNetCore.Builder.BlazorAutoGenServerExtensions"
                : "Microsoft.Extensions.DependencyInjection.BlazorAutoGenClientExtensions";
            foreach (var type in c.GetTypesByMetadataName(name))
                if (!SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, c.Assembly) && c.IsSymbolAccessibleWithin(type, c.Assembly))
                    return type.ContainingAssembly.Name;
            return null;
        }

        // Controllers can only clash with remote routes where MVC is referenced.
        private static bool HasMvc(Compilation c) =>
            MvcCache.GetValue(c, static c => new Box<bool>(c.GetTypeByMetadataName("Microsoft.AspNetCore.Mvc.ControllerAttribute") is not null)).Value;

        private sealed class Box<T>(T value) { public T Value { get; } = value; }

        private sealed record WireInfo(bool Survives, string? Newtonsoft, string? BrokenOverflow, string? Abstract);

        private static string Display(ITypeSymbol t) => DisplayCache.GetValue(t, static s => new Box<string>(s.ToDisplayString(TypeFormat))).Value;

        // typeof(dynamic) doesn't compile; at run time dynamic is object (BAG008 warns about sending it at all).
        private static string TypeOf(ITypeSymbol t) => TypeOfCache.GetValue(t, static s => new Box<string>(
            System.Text.RegularExpressions.Regex.Replace(s.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), @"(?<![\w.:@])dynamic\b", "object"))).Value;

        // An explicit implementation repeats only what decides what T? means: 'class' makes it a nullable reference,
        // 'default' (no class or struct constraint) keeps it T's own nullable form instead of Nullable<T>.
        private static string Constraint(ITypeParameterSymbol t) =>
            // A class-type constraint (where T : Entity) makes T a reference type too: 'class' says so, else T? means Nullable<T>.
            t.HasReferenceTypeConstraint || t.IsReferenceType ? $" where {Escape(t.Name)} : class"
            : t.HasValueTypeConstraint || t.HasUnmanagedTypeConstraint || t.IsValueType ? ""
            : $" where {Escape(t.Name)} : default";

        private static WireInfo Wire(ITypeSymbol t) => WireCache.GetValue(t, static s => new WireInfo(
            SurvivesJson(s) && FindDto(s, HasMemberThatDoesNotSurvive) is null,
            FindDto(s, HasNewtonsoftMember)?.Name,
            FindDto(s, HasBrokenJsonObjectOverflow)?.Name,
            FindDto(s, IsAbstractWithoutTypeInfo)?.Name));

        internal static InterfaceModel? Build(INamedTypeSymbol type, bool withDiagnostics, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var typeIsRemote = HasRemote(type);

            var diagnostics = new List<DiagnosticInfo>();
            var hasErrors = false;

            void Report(DiagnosticDescriptor descriptor, ISymbol at, params string[] args)
            {
                if (descriptor.DefaultSeverity == DiagnosticSeverity.Error) hasErrors = true;
                // A member inherited from a referenced assembly has no source location: report it at the interface.
                if (withDiagnostics) diagnostics.Add(Diag(descriptor, LocationInfo.From(at) ?? LocationInfo.From(type), args));
            }

            var name = type.ToDisplayString();
            if (IsExcluded(type))
                Report(Diagnostics.InvalidClientSetup, type,
                    $"[Remote(Exclude = true)] on interface '{name}' has no effect: Exclude leaves out a single method. Remove [Remote] from the interface instead, or put Exclude on the methods to leave out.");
            // '@' escapes a keyword in a namespace (Repro.@event); it is not part of the name, nor valid in an identifier.
            var fullName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", "").Replace("@", "");
            if (type.IsGenericType) Report(Diagnostics.NoGenericInterfaces, type, name);
            for (var t = type; t is not null; t = t.ContainingType)
                if (t.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal || t.IsFileLocal)
                {
                    Report(Diagnostics.Inaccessible, type, name);
                    break;
                }

            // Hot path: plain loops over Roslyn's ImmutableArrays, no LINQ iterators or intermediate lists.
            // Inherited interfaces (closed generic ones too: IProductRepo : IRepository<Product>) contribute their methods,
            // with their type arguments filled in. A method the interface re-declares (new) hides the inherited one.
            var allMembers = type.GetMembers();
            var methods = new List<IMethodSymbol>(allMembers.Length);
            var hides = new Dictionary<IMethodSymbol, List<INamedTypeSymbol>>(SymbolEqualityComparer.Default);
            var defaults = new List<IMethodSymbol>(); // default interface methods: the in-process guard forwards them
            var hasPropertyOrEvent = false;
            AddMembers(allMembers);
            foreach (var inherited in type.AllInterfaces)
            {
                // Disposal isn't a remote call: the proxy would call the server whenever a DI scope ends, and the endpoint
                // would let any caller dispose the service. The class can implement IDisposable itself.
                if (inherited.SpecialType == SpecialType.System_IDisposable || Is(inherited, "IAsyncDisposable", "System"))
                {
                    Report(Diagnostics.UnsupportedMember, type,
                        $"Remote interface '{name}' inherits '{inherited.ToDisplayString()}', so disposing a DI scope would call the server and any caller could dispose the service. Implement it on the class instead, not on the interface.");
                    continue;
                }
                AddMembers(inherited.GetMembers());
            }
            if (hasPropertyOrEvent) Report(Diagnostics.MethodsOnly, type, name);

            void AddMembers(System.Collections.Immutable.ImmutableArray<ISymbol> members)
            {
                foreach (var m in members)
                {
                    var site = SymbolEqualityComparer.Default.Equals(m.ContainingType, type) ? m : (ISymbol)type;
                    if (m is IMethodSymbol { MethodKind: MethodKind.Ordinary, IsAbstract: false, IsStatic: false, IsSealed: false, DeclaredAccessibility: Accessibility.Public } dim)
                    {
                        if (HasRemote(dim) || IsExcluded(dim))
                            Report(Diagnostics.UnsupportedMember, site,
                                $"'{dim.ContainingType.ToDisplayString()}.{dim.Name}' has a body (a default interface method), so it is never remote: it gets no endpoint, and in WebAssembly the interface's body runs. Remove its body, or its [Remote].");
                        defaults.Add(dim);
                        continue;
                    }
                    if (!m.IsAbstract) continue;
                    // A static abstract member makes the interface unusable as a DI service type, and nothing can implement it.
                    if (m.IsStatic)
                    {
                        Report(Diagnostics.UnsupportedMember, site,
                            $"Remote interface '{name}' has the static abstract member '{m.ContainingType.ToDisplayString()}.{m.Name}', so it can't be a service type or be implemented by the generated code. Move it to another interface.");
                        continue;
                    }
                    // abstract string IBase.M(); re-abstracts a base default method: the generated code doesn't implement it.
                    if (m is IMethodSymbol { MethodKind: MethodKind.ExplicitInterfaceImplementation } reabstracted)
                    {
                        Report(Diagnostics.UnsupportedMember, site,
                            $"Remote interface '{name}' re-abstracts '{reabstracted.Name}', which the generated code doesn't implement. Remove the re-abstraction, or declare the method on '{name}' instead.");
                        continue;
                    }
                    // protected or internal: the server's call through the interface, and the proxy's implementation, can't reach it.
                    if (m is IMethodSymbol { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: not Accessibility.Public } hiddenMethod)
                    {
                        Report(Diagnostics.UnsupportedMember, site,
                            $"'{hiddenMethod.ContainingType.ToDisplayString()}.{hiddenMethod.Name}' isn't public, so the generated code can't call or implement it. Make it public, or move it to another interface.");
                        continue;
                    }
                    if (m is IMethodSymbol { MethodKind: MethodKind.Ordinary } ordinary)
                    {
                        var at = methods.FindIndex(e => SameSignature(e, ordinary));
                        if (at < 0)
                        {
                            methods.Add(ordinary);
                            continue;
                        }
                        // Inherited twice: the more derived declaration hides the other, as in C#. From two unrelated
                        // interfaces, a call to it is ambiguous and the generated code can't pick one (BAG027).
                        var have = methods[at];
                        var haveHides = SymbolEqualityComparer.Default.Equals(have.ContainingType, type)
                                        || have.ContainingType.AllInterfaces.Contains(ordinary.ContainingType, SymbolEqualityComparer.Default);
                        var ordinaryHides = !haveHides && ordinary.ContainingType.AllInterfaces.Contains(have.ContainingType, SymbolEqualityComparer.Default);
                        if (ordinaryHides) methods[at] = ordinary;
                        if (!haveHides && !ordinaryHides)
                            Report(Diagnostics.AmbiguousInheritedMethod, type, name, ordinary.Name, SymbolEqualityComparer.Default.Equals(have.ContainingType, ordinary.ContainingType)
                                ? $"both from '{have.ContainingType.ToDisplayString()}'" : $"from '{have.ContainingType.ToDisplayString()}' and '{ordinary.ContainingType.ToDisplayString()}'");
                        // 'new' with another return type: both methods stay in the interface, but the generated code writes one.
                        else if (!SymbolEqualityComparer.Default.Equals(have.ReturnType, ordinary.ReturnType) || have.RefKind != ordinary.RefKind)
                        {
                            var (hider, hidden) = ordinaryHides ? (ordinary, have) : (have, ordinary);
                            Report(Diagnostics.UnsupportedMember, type,
                                $"'{hider.ContainingType.ToDisplayString()}.{hider.Name}' returns '{hider.ReturnType.ToDisplayString()}' and hides '{hidden.ContainingType.ToDisplayString()}.{hidden.Name}', which returns '{hidden.ReturnType.ToDisplayString()}'; the generated code implements one method for both. Give them the same return type, or different names.");
                        }
                        // The endpoint and the in-process guard read the hiding method's attributes only: a hidden one's
                        // [Authorize] would be lost without a word.
                        else
                        {
                            var (hider, hidden) = ordinaryHides ? (ordinary, have) : (have, ordinary);
                            // A proxy that implements the hiding method explicitly must implement the hidden one too.
                            if (!hides.TryGetValue(hider, out var list)) hides[hider] = list = new List<INamedTypeSymbol>();
                            list.Add(hidden.ContainingType);
                            if (hides.TryGetValue(hidden, out var further)) list.AddRange(further);
                            // Only a remote method's are checked (its endpoint, and the guard in process).
                            var kept = new HashSet<string>(AuthorizationAttributes(hider));
                            if ((typeIsRemote || HasRemote(hider)) && !IsExcluded(hider)
                                && AuthorizationAttributes(hidden).FirstOrDefault(a => !kept.Contains(a)) is { } lost)
                                Report(Diagnostics.UnsupportedMember, type,
                                    $"'{hider.ContainingType.ToDisplayString()}.{hider.Name}' hides '{hidden.ContainingType.ToDisplayString()}.{hidden.Name}', whose [{lost}] the generated code would not see: it reads the hiding method's attributes. Put the same attributes on '{hider.ContainingType.ToDisplayString()}.{hider.Name}'.");
                        }
                    }
                    else if (m is IPropertySymbol or IEventSymbol) hasPropertyOrEvent = true;
                }
            }
            // A default method with an abstract one's signature, which doesn't hide it: the generated call to the abstract
            // one is ambiguous (CS0121) or binds to the default method.
            foreach (var d in defaults.ToList())
            {
                var clash = methods.Find(e => SameSignature(e, d));
                if (clash is null) continue;
                var hidesIt = SymbolEqualityComparer.Default.Equals(clash.ContainingType, type)
                              || clash.ContainingType.AllInterfaces.Contains(d.ContainingType, SymbolEqualityComparer.Default);
                // Hidden by the abstract one ('new', same return): a call through the base interface goes through it, and
                // its check, as for a hidden abstract method; forwarding it to the class would skip [Authorize].
                if (hidesIt && SymbolEqualityComparer.Default.Equals(clash.ReturnType, d.ReturnType) && clash.RefKind == d.RefKind)
                {
                    if (!hides.TryGetValue(clash, out var list)) hides[clash] = list = new List<INamedTypeSymbol>();
                    list.Add(d.ContainingType);
                    defaults.Remove(d);
                }
                else if (!hidesIt)
                    Report(Diagnostics.UnsupportedMember, SymbolEqualityComparer.Default.Equals(d.ContainingType, type) ? d : type,
                        $"'{d.ContainingType.ToDisplayString()}.{d.Name}' has a body and the parameters of the remote method '{clash.ContainingType.ToDisplayString()}.{clash.Name}', so a call to it doesn't reach the remote one. Rename one of them, or declare the method on '{name}' with 'new' and no body.");
            }
            var abstractCount = methods.Count;
            methods.AddRange(defaults);

            // Raw route inputs only; Routes.Finish turns them into routes in a cached pipeline step.
            var interfaceRoute = Routes.Declared(type);
            var interfaceMethod = typeIsRemote ? Routes.DeclaredMethod(type) : null;
            var convention = Convention.Of(type.ContainingAssembly);
            var methodsFromName = interfaceMethod is null && Convention.MethodsFromName(type.ContainingAssembly);

            var models = new MethodModel[methods.Count];
            var anyRemote = false;
            for (var index = 0; index < methods.Count; index++)
            {
                var method = methods[index];
                var parameters = method.Parameters;
                // [Remote(Exclude = true)]: left out of the generated code; the [RemoteClient] class writes the client side.
                var isDefault = index >= abstractCount; // a default interface method: never remote, only forwarded by the guard
                var excluded = !isDefault && IsExcluded(method);
                var methodHasRemote = !isDefault && HasRemote(method) && !excluded;
                var isRemote = !isDefault && !excluded && (typeIsRemote || methodHasRemote);
                anyRemote |= isRemote;
                var (kind, result) = Classify(method.ReturnType);
                var fileResult = result is not null && kind != ReturnKind.AsyncEnumerable && Is(result, "RemoteFile", "Blazor", "AutoGen");
                var streamResult = fileResult || result is not null && kind != ReturnKind.AsyncEnumerable && IsStream(result);
                var httpMethod = isRemote ? (methodHasRemote ? Routes.DeclaredMethod(method) : null) ?? interfaceMethod ?? InferMethod(method) : "POST";
                var inQuery = isRemote && Routes.InQuery(httpMethod);

                // RemoteHttpMethodInference.FromName: the name decides, but GET and DELETE only when every parameter fits in
                // a query string. Otherwise the method stays POST, and an info diagnostic says why.
                string InferMethod(IMethodSymbol m)
                {
                    if (!methodsFromName) return "POST";
                    var (inferred, word) = Convention.FromName(m.Name);
                    if (!Routes.InQuery(inferred)) return inferred;
                    foreach (var p in m.Parameters)
                    {
                        if (IsCancellationToken(p.Type)) continue;
                        // A collection fits in a query string, but a long one makes the URL longer than servers accept
                        // (Kestrel: 8 KB). Only an explicit [Remote(Method = Get)] sends one there.
                        var reason = Query(p.Type) switch
                        {
                            null => "can't travel in a query string",
                            { Collection.Length: > 0 } => "is a collection, and a long one would make the URL longer than servers accept",
                            _ => null,
                        };
                        if (reason is null) continue;
                        Report(Diagnostics.StaysPost, p, $"{type.Name}.{m.Name}", word!, inferred, p.Name, reason);
                        return "POST";
                    }
                    return inferred;
                }

                if (isRemote)
                {
                    var display = $"{type.Name}.{method.Name}";
                    if (kind == ReturnKind.Unsupported) Report(Diagnostics.MustBeAsync, method, display);
                    if (method.IsGenericMethod) Report(Diagnostics.NoGenericMethods, method, display);
                    if (method.ReturnsByRef || method.ReturnsByRefReadonly)
                        Report(Diagnostics.UnsupportedMember, method, $"Remote method '{display}' returns by reference, which can't be sent. Return the Task itself.");
                    if (result is not null && !streamResult) CheckWire(Wire(result), method, display, isParameter: false);
                    // Two body or query values with one name; a route value is matched apart from them ({Id} in the path, id in the query).
                    // The route as the endpoint gets it (an absolute method route drops the interface's; a convention's template counts).
                    var routeText = Routes.Method(fullName, type.Name, interfaceRoute, convention, method.Name, methodHasRemote ? Routes.Declared(method) : null, null);
                    bool InRoute(IParameterSymbol p) => routeText.Contains("{" + p.Name + "}") || routeText.Contains("{" + p.Name + ":");
                    for (var a = 0; a < parameters.Length; a++)
                        for (var b = a + 1; b < parameters.Length; b++)
                            if (!IsCancellationToken(parameters[a].Type) && !IsCancellationToken(parameters[b].Type)
                                && !InRoute(parameters[a]) && !InRoute(parameters[b])
                                && string.Equals(parameters[a].Name, parameters[b].Name, System.StringComparison.OrdinalIgnoreCase))
                                Report(Diagnostics.ParameterNameCase, parameters[b], parameters[a].Name, parameters[b].Name, display);
                    foreach (var p in parameters)
                    {
                        // A Span or pointer can't be boxed for filters or held in the request object.
                        if (p.Type.IsRefLikeType || p.Type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer)
                        {
                            Report(Diagnostics.UnsupportedMember, p,
                                $"Parameter '{p.Name}' of remote method '{display}' is '{p.Type.ToDisplayString()}', a ref struct or pointer, which can't be sent. Use an array or a string.");
                            continue;
                        }
                        if (p.RefKind != RefKind.None) Report(Diagnostics.NoRefParameters, p, p.Name);
                        if (inQuery && !IsCancellationToken(p.Type) && Query(p.Type) is null)
                        {
                            Report(Diagnostics.NotQueryable, p, p.Name, httpMethod, display);
                            continue; // the JSON checks below don't apply to a parameter that can't be sent at all
                        }
                        if (FileKind(p.Type) is not null) continue; // a multipart file part, not JSON
                        var wire = Wire(p.Type);
                        if (!wire.Survives) Report(Diagnostics.NotSerializable, p, $"{display}({p.Name})");
                        CheckWire(wire, method, display, isParameter: true);
                    }

                    void CheckWire(WireInfo wire, IMethodSymbol at, string label, bool isParameter)
                    {
                        if (!isParameter && !wire.Survives) Report(Diagnostics.NotSerializable, at, label);
                        if (wire.Newtonsoft is { } newtonsoft) Report(Diagnostics.NewtonsoftAttributes, at, label, newtonsoft);
                        if (wire.BrokenOverflow is { } overflow) Report(Diagnostics.JsonObjectExtensionData, at, label, overflow);
                        if (wire.Abstract is { } @abstract) Report(Diagnostics.AbstractType, at, label, @abstract);
                    }
                }

                var parameterModels = new ParameterModel[parameters.Length];
                for (var i = 0; i < parameters.Length; i++)
                {
                    var p = parameters[i];
                    parameterModels[i] = new ParameterModel(
                        Name: Escape(p.Name),
                        Type: Display(p.Type),
                        TypeOf: TypeOf(p.Type), // non-remote methods too: matched against the [RemoteClient] class's methods
                        Modifier: Modifier(p.RefKind),
                        IsCancellationToken: IsCancellationToken(p.Type),
                        Query: inQuery && !IsCancellationToken(p.Type) ? Query(p.Type) : null,
                        Scalar: isRemote ? QueryScalar(p.Type) : null,
                        File: isRemote ? FileKind(p.Type) : null);
                }

                models[index] = new MethodModel(
                    Name: method.Name,
                    Key: method.Name,
                    Route: "",
                    DeclaredRoute: methodHasRemote ? Routes.Declared(method) : null,
                    Hides: hides.TryGetValue(method, out var hidden) ? new EquatableArray<string>(hidden.Select(Display).Distinct()) : default,
                    Location: (isRemote || excluded) && withDiagnostics ? LocationInfo.From(method, lineSpan: false) ?? LocationInfo.From(type, lineSpan: false) : null,
                    IsRemote: isRemote,
                    Kind: kind,
                    ReturnType: Display(method.ReturnType),
                    ResultType: result is null ? null : Display(result),
                    ResultTypeOf: result is null ? null : TypeOf(result),
                    RefReturn: method.ReturnsByRefReadonly ? "ref readonly " : method.ReturnsByRef ? "ref " : "",
                    TypeParameters: method.IsGenericMethod ? "<" + string.Join(", ", method.TypeParameters.Select(t => Escape(t.Name))) + ">" : "",
                    Constraints: method.IsGenericMethod ? string.Concat(method.TypeParameters.Select(Constraint)) : "",
                    Parameters: new EquatableArray<ParameterModel>(parameterModels),
                    HttpMethod: httpMethod,
                    StreamResult: isRemote && streamResult,
                    FileResult: isRemote && fileResult,
                    Excluded: excluded,
                    ClientKey: ClientKey(method, method.Name),
                    Identifier: Escape(method.Name),
                    Declaring: Display(method.ContainingType),
                    DeclaringTypeOf: TypeOf(method.ContainingType));
            }

            if (!anyRemote) return null;

            return new InterfaceModel(
                Fqn: type.ToDisplayString(TypeFormat),
                RouteName: fullName,
                // '_' becomes "_1" before '.' becomes '_', so My_App.IFoo and My.App_IFoo stay apart (an identifier
                // never starts with a digit, so "_1" can't come from a dot).
                SafeName: fullName.Replace("_", "_1").Replace('.', '_'),
                HasErrors: hasErrors,
                Methods: new EquatableArray<MethodModel>(models.Take(abstractCount)),
                Diagnostics: diagnostics.Count == 0 ? default : new EquatableArray<DiagnosticInfo>(diagnostics),
                Routes: default,
                AssemblyName: type.ContainingAssembly?.Name ?? "",
                DefaultNaming: interfaceRoute is null && convention is null,
                TypeName: type.Name,
                InterfaceRoute: interfaceRoute,
                Convention: convention,
                Location: withDiagnostics ? LocationInfo.From(type, lineSpan: false) : null,
                Defaults: new EquatableArray<MethodModel>(models.Skip(abstractCount)));
        }
        // Same name, type parameter count and parameter types and modifiers: one hides the other.
        // Generic methods never count: their type parameters are each method's own, and each gets an explicit
        // implementation (they can't be remote).
        private static bool SameSignature(IMethodSymbol a, IMethodSymbol b)
        {
            if (a.Name != b.Name || a.Arity != 0 || b.Arity != 0 || a.Parameters.Length != b.Parameters.Length) return false;
            for (var i = 0; i < a.Parameters.Length; i++)
                if (a.Parameters[i].RefKind != b.Parameters[i].RefKind
                    || !SymbolEqualityComparer.Default.Equals(a.Parameters[i].Type, b.Parameters[i].Type)) return false;
            return true;
        }

        private static bool IsStream(ITypeSymbol type) => Is(type, "Stream", "System", "IO");

        /// <summary>"stream" for Stream, "browser" for Blazor's IBrowserFile (both sent as a multipart file), else null.</summary>
        private static string? FileKind(ITypeSymbol type) =>
            IsStream(type) ? "stream" : Is(type, "IBrowserFile", "Microsoft", "AspNetCore", "Components", "Forms") ? "browser" : null;

        private static (ReturnKind, ITypeSymbol?) Classify(ITypeSymbol type)
        {
            if (type is INamedTypeSymbol { Arity: 1 } items && Is(items, "IAsyncEnumerable", "System", "Collections", "Generic"))
                return (ReturnKind.AsyncEnumerable, items.TypeArguments[0]);
            if (type is not INamedTypeSymbol named
                || !(Is(named, "Task", "System", "Threading", "Tasks") || Is(named, "ValueTask", "System", "Threading", "Tasks")))
                return (ReturnKind.Unsupported, null);
            return (named.Name, named.Arity) switch
            {
                ("Task", 0) => (ReturnKind.Task, null),
                ("Task", 1) => (ReturnKind.TaskOfT, named.TypeArguments[0]),
                ("ValueTask", 0) => (ReturnKind.ValueTask, null),
                ("ValueTask", 1) => (ReturnKind.ValueTaskOfT, named.TypeArguments[0]),
                _ => (ReturnKind.Unsupported, null),
            };
        }

        /// <summary>
        /// How <paramref name="type"/> travels in a query string, or null when it can't: one simple value (nullable
        /// allowed), or an array or list of non-nullable simple values. Strings in a collection must not be null.
        /// </summary>
        private static QueryInfo? Query(ITypeSymbol type)
        {
            if (QueryScalar(type) is { } scalar) return scalar;

            ITypeSymbol? element = null;
            var collection = "array";
            if (type is IArrayTypeSymbol { Rank: 1 } array) element = array.ElementType;
            else if (type is INamedTypeSymbol { Arity: 1 } named)
            {
                if (Is(named, "List", "System", "Collections", "Generic")) { element = named.TypeArguments[0]; collection = "list"; }
                else if (named.Name is "IEnumerable" or "IReadOnlyList" or "IReadOnlyCollection" or "IList" or "ICollection"
                         && Is(named, named.Name, "System", "Collections", "Generic"))
                    element = named.TypeArguments[0]; // a T[] is all of these
            }
            if (element is null || QueryScalar(element) is not { } item) return null;
            if (item.Optional && item.Kind != "string") return null; // a null item of int?[] has no query form
            return item with { Optional = false, Collection = collection };
        }

        private static QueryInfo? QueryScalar(ITypeSymbol type)
        {
            var nullable = false;
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } wrapped)
            {
                type = wrapped.TypeArguments[0];
                nullable = true;
            }
            var kind = type.SpecialType switch
            {
                SpecialType.System_Boolean => "bool",
                SpecialType.System_Char => "char",
                SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
                    or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64 => "integer",
                SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal => "float",
                SpecialType.System_String => "string",
                SpecialType.System_DateTime => "datetime",
                _ when type.TypeKind == TypeKind.Enum => "enum",
                _ when Is(type, "Guid", "System") => "guid",
                _ when Is(type, "DateTimeOffset", "System") => "datetimeoffset",
                _ when Is(type, "DateOnly", "System") => "dateonly",
                _ when Is(type, "TimeOnly", "System") => "timeonly",
                _ when Is(type, "TimeSpan", "System") => "timespan",
                _ => null,
            };
            return kind is null ? null : new QueryInfo(kind, TypeOf(type), nullable || kind == "string", "",
                Flags: kind == "enum" && type.GetAttributes().Any(a => Is(a.AttributeClass, "FlagsAttribute", "System")));
        }

        private static bool SurvivesJson(ITypeSymbol type)
        {
            if (type.SpecialType == SpecialType.System_Object || type.TypeKind == TypeKind.Dynamic) return false;
            if (type.IsTupleType) return false; // System.Text.Json skips tuple fields: the value arrives empty
            if (type.SpecialType != SpecialType.None || type.TypeKind is TypeKind.Enum or TypeKind.Array || IsCancellationToken(type)) return true;
            for (var t = type; t is not null; t = t.BaseType)
                if (Is(t, "Stream", "System", "IO") || Is(t, "JToken", "Newtonsoft", "Json", "Linq")) return false; // JObject/JArray are Newtonsoft-only
            if (IsStack(type)) return false; // read back in reverse: the other side gets the order flipped
            if (Is(type, "IQueryable", "System", "Linq")) return false;
            foreach (var i in type.AllInterfaces)
                if (Is(i, "IQueryable", "System", "Linq")) return false; // IQueryable<T> (and DbSet<T>) imply IQueryable
            return true;
        }

        private static bool IsStack(ITypeSymbol type) =>
            Is(type, "Stack", "System", "Collections", "Generic") || Is(type, "ImmutableStack", "System", "Collections", "Immutable")
            || Is(type, "IImmutableStack", "System", "Collections", "Immutable") || Is(type, "ConcurrentStack", "System", "Collections", "Concurrent");

        /// <summary>
        /// The first user DTO reachable from <paramref name="type"/> (the type itself, an array element or a generic
        /// argument; framework types are only looked through) for which <paramref name="problem"/> holds.
        /// </summary>
        private static INamedTypeSymbol? FindDto(ITypeSymbol type, System.Func<INamedTypeSymbol, bool> problem) =>
            FindDto(type, problem, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default), 0);

        // Also walks the public data members of user DTOs (Order.Lines[i].Meta), since a problem there is just as lost
        // on the wire. The visited set stops cycles (Order.Parent is an Order); the depth cap bounds huge object graphs.
        private static INamedTypeSymbol? FindDto(ITypeSymbol type, System.Func<INamedTypeSymbol, bool> problem, HashSet<ITypeSymbol> seen, int depth)
        {
            if (depth > 8 || !seen.Add(type)) return null;
            if (type is IArrayTypeSymbol array) return FindDto(array.ElementType, problem, seen, depth + 1);
            if (type is not INamedTypeSymbol named) return null;
            var user = named.SpecialType == SpecialType.None && !InFramework(named);
            if (user && problem(named)) return named;
            foreach (var argument in named.TypeArguments)
                if (FindDto(argument, problem, seen, depth + 1) is { } found) return found;
            if (user && named.TypeKind is TypeKind.Class or TypeKind.Struct)
                foreach (var member in DataMembers(named))
                    if (OnTheWire(member) && FindDto(MemberType(member), problem, seen, depth + 1) is { } found)
                        return found;
            return null;
        }

        private static INamespaceSymbol? Root(INamespaceSymbol? n)
        {
            while (n is { IsGlobalNamespace: false } && !n.ContainingNamespace.IsGlobalNamespace) n = n.ContainingNamespace;
            return n is { IsGlobalNamespace: false } ? n : null;
        }

        private static bool InFramework(INamedTypeSymbol t) => Root(t.ContainingNamespace)?.Name is "System" or "Microsoft" or "Newtonsoft";

        private static IEnumerable<ISymbol> DataMembers(INamedTypeSymbol type) =>
            type.GetMembers().Where(m => m is IPropertySymbol or IFieldSymbol && !m.IsStatic);

        private static ITypeSymbol MemberType(ISymbol member) => member is IPropertySymbol p ? p.Type : ((IFieldSymbol)member).Type;

        // A DTO member that is sent but whose value doesn't survive JSON: object, a tuple, a Stream... or a stack, whose
        // order reverses on every hop.
        private static bool HasMemberThatDoesNotSurvive(INamedTypeSymbol dto) =>
            DataMembers(dto).Any(m => OnTheWire(m) && (IsStack(MemberType(m)) || !SurvivesJson(MemberType(m))));

        // A member System.Text.Json sends by default: a public property that isn't an indexer, or any property or field with
        // [JsonInclude]; never one with [JsonIgnore] (Condition = Always or unset). Fields need [JsonInclude] (or
        // IncludeFields, which the generator can't see), so a public field alone isn't sent.
        private static bool OnTheWire(ISymbol member)
        {
            var included = false;
            foreach (var a in member.GetAttributes())
            {
                if (Is(a.AttributeClass, "JsonIgnoreAttribute", "System", "Text", "Json", "Serialization")
                    && a.NamedArguments.FirstOrDefault(n => n.Key == "Condition").Value.Value is null or 1) // JsonIgnoreCondition.Always
                    return false;
                if (Is(a.AttributeClass, "JsonIncludeAttribute", "System", "Text", "Json", "Serialization")) included = true;
            }
            return included || member is IPropertySymbol { IsIndexer: false, DeclaredAccessibility: Accessibility.Public };
        }

        // An interface or abstract class System.Text.Json can write but not read back, since it can't pick the class to
        // create. [JsonPolymorphic]/[JsonDerivedType] or a [JsonConverter] on it tells it how.
        private static bool IsAbstractWithoutTypeInfo(INamedTypeSymbol dto) =>
            (dto.TypeKind == TypeKind.Interface || (dto.TypeKind == TypeKind.Class && dto.IsAbstract))
            && !dto.GetAttributes().Any(a => Is(a.AttributeClass, "JsonDerivedTypeAttribute", "System", "Text", "Json", "Serialization")
                                            || Is(a.AttributeClass, "JsonPolymorphicAttribute", "System", "Text", "Json", "Serialization")
                                            || Is(a.AttributeClass, "JsonConverterAttribute", "System", "Text", "Json", "Serialization"));

        // A Newtonsoft attribute with no System.Text.Json attribute next to it, on the type or one of its members.
        private static bool HasNewtonsoftMember(INamedTypeSymbol dto) => HasNewtonsoft(dto) || dto.GetMembers().Any(HasNewtonsoft);

        private static bool HasNewtonsoft(ISymbol symbol)
        {
            bool newtonsoft = false, systemTextJson = false;
            foreach (var a in symbol.GetAttributes())
            {
                var root = Root(a.AttributeClass?.ContainingNamespace);
                if (root?.Name == "Newtonsoft") newtonsoft = true;
                else if (root?.Name == "System" && a.AttributeClass!.ContainingNamespace.ToDisplayString().StartsWith("System.Text.Json")) systemTextJson = true;
            }
            return newtonsoft && !systemTextJson;
        }

        // System.Text.Json 8 to 10 write [JsonExtensionData] JsonObject as invalid JSON ({"Id":1,{"x":true}}); fixed in 11.
        // (Older ones can't run the generated code: BAG018.)
        private static bool HasBrokenJsonObjectOverflow(INamedTypeSymbol dto) =>
            DataMembers(dto).Any(m =>
                MemberType(m) is var t && Is(t, "JsonObject", "System", "Text", "Json", "Nodes")
                && t.ContainingAssembly?.Identity.Version.Major < 11
                && m.GetAttributes().Any(a => Is(a.AttributeClass, "JsonExtensionDataAttribute", "System", "Text", "Json", "Serialization")));
        // RefKind.RefReadOnlyParameter (4) is newer than the Roslyn 4.8 API surface, so it's matched by value.
        private static string Modifier(RefKind kind) => (int)kind switch
        {
            (int)RefKind.Ref => "ref ",
            (int)RefKind.Out => "out ",
            (int)RefKind.In => "in ",
            4 => "ref readonly ",
            _ => "",
        };

        private static string Escape(string identifier) =>
            SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None ? "@" + identifier : identifier;
    }
}
