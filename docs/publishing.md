# Publishing to NuGet

The package is `src/InteractiveAutoCodeGen` (package ID `InteractiveAutoCodeGen`). It contains
the attributes dll in `lib/netstandard2.0` and the generator in `analyzers/dotnet/cs`.

## One-time setup

1. Sign in at [nuget.org](https://www.nuget.org) with a Microsoft account.
2. Create an API key: your account menu → **API Keys** → **Create**.
   - Key name: `InteractiveAutoCodeGen GitHub Actions`.
   - Scopes: **Push new packages and package versions**.
   - Glob pattern: `InteractiveAutoCodeGen`.
   - Expiry: up to 365 days. Note the date: when it expires, publishing fails until you
     create a new key.
3. Copy the key (it is shown once) and add it to the GitHub repository:
   **Settings → Secrets and variables → Actions → New repository secret**, named
   `NUGET_API_KEY`. Or from a terminal (it prompts for the value, so the key doesn't land in your
   shell history):

   ```powershell
   gh secret set NUGET_API_KEY --repo arthastheking113/BlazorInteractiveAutoCodeGen
   ```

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

```powershell
dotnet pack src/InteractiveAutoCodeGen/InteractiveAutoCodeGen.csproj -c Release -o artifacts
```

```powershell
dotnet nuget push artifacts/InteractiveAutoCodeGen.0.1.0.nupkg --api-key <your key> --source https://api.nuget.org/v3/index.json
```

## Optional: trusted publishing (no stored key)

nuget.org can trust GitHub Actions directly through OpenID Connect, so no API key is stored in
the repository. Set up a trusted publishing policy for this repository and `release.yml` on
nuget.org, then follow nuget.org's docs to replace the `--api-key` secret with the `NuGet/login`
action.
