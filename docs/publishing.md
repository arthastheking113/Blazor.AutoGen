# Publishing to NuGet

The package is `src/Blazor.AutoGen` (package ID `Blazor.AutoGen`). It contains
the attributes dll in `lib/net8.0` and `lib/netstandard2.0` and the generator in `analyzers/dotnet/cs`, plus
`Blazor.AutoGen.props` in both `build/` and `buildTransitive/` (it makes `BlazorAutoGenEnabled`
readable by the generator, including in projects that only reference a library using the package).

## One-time setup

The release workflow uses nuget.org
[trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing):
GitHub Actions proves its identity to nuget.org through OpenID Connect and gets an API key that
lasts one hour. No long-lived key is stored in the repository, so nothing expires or leaks.

1. Sign in at [nuget.org](https://www.nuget.org) with a Microsoft account.
2. Open your account menu → **Trusted Publishing** and add a new trusted publishing policy.
   - Repository Owner: `arthastheking113`
   - Repository: `Blazor.AutoGen`
   - Workflow File: `release.yml` (the file name only, without `.github/workflows/`)
   - Environment: leave empty (the workflow doesn't use a GitHub environment).
   - Scopes: **Push** → **Push new packages and package versions** (the first release creates
     the package, so "only new package versions" would be refused).
   - Glob Patterns and Packages: `Blazor.AutoGen`, the exact package ID, so the policy
     can't publish anything else.
   - Owner: your own account. The policy covers every package that owner has, and the first
     push creates `Blazor.AutoGen` under it.
3. Add your nuget.org username (the profile name, not your email address) to the GitHub
   repository: **Settings → Secrets and variables → Actions → New repository secret**, named
   `NUGET_USER`. Or from a terminal (it prompts for the value):

   ```powershell
   gh secret set NUGET_USER --repo arthastheking113/Blazor.AutoGen
   ```

The policy is tied to the repository and the workflow file name. If either is renamed, update
the policy or publishing fails at the `NuGet/login` step.

## Releasing a version

1. Move the `[Unreleased]` notes in `CHANGELOG.md` under the new version and date, and set
   `<Version>` in `src/Blazor.AutoGen/Blazor.AutoGen.csproj` to match. For a stable version, also move
   the rules in `src/Blazor.AutoGen.Generator/AnalyzerReleases.Unshipped.md` under a `## Release x.y.z`
   heading in `AnalyzerReleases.Shipped.md`, and update the version in the README's and the site's
   install snippets.
2. Check the package locally:

   ```powershell
   dotnet pack src/Blazor.AutoGen/Blazor.AutoGen.csproj -c Release -o artifacts
   ```

   Optionally test it in a fresh Blazor Auto app with a local feed:
   `dotnet nuget add source ./artifacts -n local`, then
   `dotnet add package Blazor.AutoGen --version 1.0.0` in **both** the server and the
   `.Client` project. To check Blazor Hybrid too, use `dotnet new maui-blazor-web` and add the
   package to the Shared, Web, Web.Client and MAUI projects.
3. Commit and merge the release PR into `main` (the workflow refuses a tag that isn't on `main`), then
   tag `main` and push the tag:

   ```powershell
   git fetch origin
   ```

   ```powershell
   git tag v1.0.0 origin/main
   ```

   ```powershell
   git push origin v1.0.0
   ```

4. `.github/workflows/release.yml` first checks that the tag's commit is on `main` and that the tag
   matches `<Version>` (`v1.0.0` needs `<Version>1.0.0</Version>`), and that CI passed for that commit
   on `main` (every supported .NET and the AOT smoke test), and stops otherwise: if CI was still
   running when the tag was pushed, re-run the workflow once it has passed. Then it
   builds, runs the tests, packs with the version taken from the tag (`v1.0.0` → `1.0.0`) and
   pushes the package and its symbols (`.snupkg`) to nuget.org. Watch it under the repository's **Actions** tab.
5. nuget.org validates and indexes the package, usually within 15 minutes. The first version
   also reserves the package ID for your account.
6. Create the GitHub release for the tag. The workflow doesn't, so this step is easy to miss
   (`v1.0.0-rc.2`'s page was added after the fact). Start the notes with the NuGet link and the
   `dotnet add package` line, then the version's changelog entry; add `--prerelease` for an `-rc`
   or `-preview` version:

   ```powershell
   gh release create v1.0.0 --title "1.0.0" --verify-tag --notes-file notes.md
   ```

7. In a follow-up PR, add the tag to [Tags already used](#tags-already-used) below, and fix the
   date of the version's `CHANGELOG.md` entry if it was published on another day.

Versions on nuget.org can't be deleted or replaced, only unlisted. If a release is wrong, publish
the next patch version. Use a pre-release tag such as `v1.0.0-rc.1` to try the pipeline
first.

## Tags already used

`v0.1.0-preview.1` (published as `InteractiveAutoCodeGen`), then `v0.1.0-preview.2` to `v0.1.0-preview.14`, `v1.0.0-rc.1`,
`v1.0.0-rc.2` and `v1.0.0-rc.3` (`Blazor.AutoGen`). The stable releases are `v1.0.0`, `v1.1.0`, `v1.2.0`,
`v1.3.0`, `v1.3.1` and `v1.3.2`; fixes after them go out as `v1.3.3` and so on. A tag can only be published once.

## The old package ID

Before the rename the package was `InteractiveAutoCodeGen`. Its only version, 0.1.0-preview.1,
stays on nuget.org (versions can't be deleted) and is marked deprecated:

1. nuget.org → account menu → **Manage Packages** → the pencil next to `InteractiveAutoCodeGen`.
2. **Deprecation**: select every version, reason **This package is legacy and is no longer
   maintained**, alternate package `Blazor.AutoGen` (version left blank), and a message such as
   "Renamed to Blazor.AutoGen."
3. Optionally **Listing** → untick **List in search results**, so only `Blazor.AutoGen` shows up
   in search. Existing builds still restore it.

The alternate package must already be on nuget.org, so do this after `Blazor.AutoGen` is
validated and listed.

## Publishing by hand instead

Trusted publishing only works from the workflow. From your own machine you need an API key:
your nuget.org account menu → **API Keys** → **Create**, scope **Push new packages and package
versions**, glob pattern `Blazor.AutoGen`.

```powershell
dotnet pack src/Blazor.AutoGen/Blazor.AutoGen.csproj -c Release -o artifacts
```

```powershell
dotnet nuget push artifacts/Blazor.AutoGen.1.0.0.nupkg --api-key <your key> --source https://api.nuget.org/v3/index.json
```
