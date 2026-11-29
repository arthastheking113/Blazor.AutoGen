# Publishing to NuGet

The package is `src/InteractiveAutoCodeGen` (package ID `InteractiveAutoCodeGen`). It contains
the attributes dll in `lib/netstandard2.0` and the generator in `analyzers/dotnet/cs`.

## One-time setup

The release workflow uses nuget.org
[trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing):
GitHub Actions proves its identity to nuget.org through OpenID Connect and gets an API key that
lasts one hour. No long-lived key is stored in the repository, so nothing expires or leaks.

1. Sign in at [nuget.org](https://www.nuget.org) with a Microsoft account.
2. Open your account menu → **Trusted Publishing** and add a new trusted publishing policy.
   - Repository Owner: `arthastheking113`
   - Repository: `BlazorInteractiveAutoCodeGen`
   - Workflow File: `release.yml` (the file name only, without `.github/workflows/`)
   - Environment: leave empty (the workflow doesn't use a GitHub environment).
   - Scopes: **Push** → **Push new packages and package versions** (the first release creates
     the package, so "only new package versions" would be refused).
   - Glob Patterns and Packages: `InteractiveAutoCodeGen`, the exact package ID, so the policy
     can't publish anything else.
   - Owner: your own account. The policy covers every package that owner has, and the first
     push creates `InteractiveAutoCodeGen` under it.
3. Add your nuget.org username (the profile name, not your email address) to the GitHub
   repository: **Settings → Secrets and variables → Actions → New repository secret**, named
   `NUGET_USER`. Or from a terminal (it prompts for the value):

   ```powershell
   gh secret set NUGET_USER --repo arthastheking113/BlazorInteractiveAutoCodeGen
   ```

The policy is tied to the repository and the workflow file name. If either is renamed, update
the policy or publishing fails at the `NuGet/login` step.

## Releasing a version

1. Move the `[Unreleased]` notes in `CHANGELOG.md` under the new version and date, and set
   `<Version>` in `src/InteractiveAutoCodeGen/InteractiveAutoCodeGen.csproj` to match.
2. Check the package locally:

   ```powershell
   dotnet pack src/InteractiveAutoCodeGen/InteractiveAutoCodeGen.csproj -c Release -o artifacts
   ```

   Optionally test it in a fresh Blazor Auto app with a local feed:
   `dotnet nuget add source ./artifacts -n local`, then
   `dotnet add package InteractiveAutoCodeGen --version 0.1.0` in **both** the server and the
   `.Client` project. To check Blazor Hybrid too, use `dotnet new maui-blazor-web` and add the
   package to the Shared, Web, Web.Client and MAUI projects.
3. Commit, then tag and push:

   ```powershell
   git tag v0.1.0
   ```

   ```powershell
   git push origin v0.1.0
   ```

4. `.github/workflows/release.yml` builds, runs the tests, packs with the version taken from the
   tag (`v0.1.0` → `0.1.0`) and pushes to nuget.org. Watch it under the repository's **Actions**
   tab.
5. nuget.org validates and indexes the package, usually within 15 minutes. The first version
   also reserves the package ID for your account.

Versions on nuget.org can't be deleted or replaced, only unlisted. If a release is wrong, publish
the next patch version. Use a pre-release tag such as `v0.1.0-preview.1` to try the pipeline
first.

## Publishing by hand instead

Trusted publishing only works from the workflow. From your own machine you need an API key:
your nuget.org account menu → **API Keys** → **Create**, scope **Push new packages and package
versions**, glob pattern `InteractiveAutoCodeGen`.

```powershell
dotnet pack src/InteractiveAutoCodeGen/InteractiveAutoCodeGen.csproj -c Release -o artifacts
```

```powershell
dotnet nuget push artifacts/InteractiveAutoCodeGen.0.1.0.nupkg --api-key <your key> --source https://api.nuget.org/v3/index.json
```
