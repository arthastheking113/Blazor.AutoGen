<#
.SYNOPSIS
    Compares the WebAssembly download of the sample client with generated proxies against the same client with
    hand-written HttpClient clients.

.DESCRIPTION
    Copies samples/SampleApp.Client twice into a work folder:
      generated     the sample as it is: [Remote] interfaces, proxies from the generator.
      hand-written  no Blazor.AutoGen at all: the same interfaces without [Remote], HandWrittenClients.cs and
                    plain registrations in their place.
    Both keep the same models and pages. The demo-only call-log filter is removed from both, since a hand-written
    app has no IRemoteCallFilter. Both are published in Release (trimmed, as WebAssembly apps are), and every file
    the browser downloads from _framework is compared: raw, Brotli (.br) and gzip (.gz).

.EXAMPLE
    pwsh benchmarks/Size/measure.ps1

.EXAMPLE
    pwsh benchmarks/Size/measure.ps1 -SkipPublish   # compare the last run's output again
#>
param(
    [string]$WorkDir = (Join-Path ([System.IO.Path]::GetTempPath()) 'blazor-autogen-size'),
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$client = Join-Path $repo 'samples\SampleApp.Client'

function Copy-Client([string]$name) {
    $target = Join-Path $WorkDir $name
    New-Item -ItemType Directory -Force $target | Out-Null
    Get-ChildItem $client -Force | Where-Object { $_.Name -notin 'bin', 'obj' } | Copy-Item -Destination $target -Recurse -Force
    # The call-log filter is demo code and needs IRemoteCallFilter; keep the CallLog class the page uses.
    $callLog = Join-Path $target 'Services\CallLog.cs'
    $text = Get-Content $callLog -Raw
    $text = $text -replace 'using Blazor\.AutoGen;\r?\n', ''
    $text = $text -replace '(?s)\r?\n/// <summary>An IRemoteCallFilter.*$', "`n"
    Set-Content $callLog $text -NoNewline
    return $target
}

$generated = Join-Path $WorkDir 'generated'
$hand = Join-Path $WorkDir 'hand-written'
if (-not $SkipPublish) {
if (Test-Path $WorkDir) { Remove-Item -Recurse -Force $WorkDir }

# Generated: the sample, with absolute project references so it builds from the work folder.
$generated = Copy-Client 'generated'
$csproj = Join-Path $generated 'SampleApp.Client.csproj'
(Get-Content $csproj -Raw).Replace('..\..\src\', (Join-Path $repo 'src') + '\') | Set-Content $csproj -NoNewline
@'
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SampleApp.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthenticationStateDeserialization();
builder.Services.AddRemoteClients();
builder.Services.AddScoped<CallLog>();
await builder.Build().RunAsync();
'@ | Set-Content (Join-Path $generated 'Program.cs')

# Hand-written: no Blazor.AutoGen reference, no [Remote], hand-written clients instead.
$hand = Copy-Client 'hand-written'
$csproj = Join-Path $hand 'SampleApp.Client.csproj'
(Get-Content $csproj -Raw) -replace '(?s)\s*<!-- From NuGet.*?</ItemGroup>', '' | Set-Content $csproj -NoNewline
Remove-Item (Join-Path $hand 'Services\RemoteSetup.cs')
foreach ($file in 'IWeatherService.cs', 'IProductService.cs') {
    $path = Join-Path $hand "Services\$file"
    $text = (Get-Content $path -Raw) -replace 'using Blazor\.AutoGen;\r?\n', ''
    $text = $text -replace '(?m)^\s*\[Remote[^\]]*\]\s*\r?\n', ''
    Set-Content $path $text -NoNewline
}
Copy-Item (Join-Path $PSScriptRoot 'HandWrittenClients.cs') (Join-Path $hand 'Services')
@'
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SampleApp.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthenticationStateDeserialization();
builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(sp.GetRequiredService<NavigationManager>().BaseUri) });
builder.Services.AddScoped<IWeatherService, WeatherClient>();
builder.Services.AddScoped<IProductService, ProductClient>();
builder.Services.AddScoped<CallLog>();
await builder.Build().RunAsync();
'@ | Set-Content (Join-Path $hand 'Program.cs')

foreach ($dir in $generated, $hand) {
    Write-Host "Publishing $(Split-Path $dir -Leaf)..."
    dotnet publish (Join-Path $dir 'SampleApp.Client.csproj') -c Release -o (Join-Path $dir 'out') --nologo -v quiet --disable-build-servers
    if ($LASTEXITCODE -ne 0) { throw "Publishing $dir failed." }
}
}

function Get-Framework([string]$dir) {
    $files = @{}
    foreach ($f in Get-ChildItem (Join-Path $dir 'out\wwwroot\_framework') -File) {
        if ($f.Extension -in '.br', '.gz') { continue }
        $name = $f.Name -replace '\.[a-z0-9]{10}(\.[a-z]+)$', '$1' # drop the content fingerprint
        $size = { param($ext) $p = $f.FullName + $ext; if (Test-Path $p) { (Get-Item $p).Length } else { 0 } }
        $files[$name] = [pscustomobject]@{ Raw = $f.Length; Brotli = & $size '.br'; Gzip = & $size '.gz' }
    }
    return $files
}

$g = Get-Framework $generated
$h = Get-Framework $hand

$rows = foreach ($name in ($g.Keys + $h.Keys | Sort-Object -Unique)) {
    $a = $g[$name]; $b = $h[$name]
    if ($a -and $b -and $a.Raw -eq $b.Raw -and $a.Brotli -eq $b.Brotli) { continue }
    [pscustomobject]@{
        File                = $name
        'Generated (br)'    = if ($a) { $a.Brotli } else { '-' }
        'Hand-written (br)' = if ($b) { $b.Brotli } else { '-' }
        'Difference (br)'   = ($(if ($a) { $a.Brotli } else { 0 }) - $(if ($b) { $b.Brotli } else { 0 }))
    }
}
Write-Host "`nFiles that differ (Brotli bytes):"
$rows | Format-Table -AutoSize | Out-String | Write-Host

foreach ($kind in 'Raw', 'Brotli', 'Gzip') {
    $tg = ($g.Values | Measure-Object $kind -Sum).Sum
    $th = ($h.Values | Measure-Object $kind -Sum).Sum
    '{0,-7} generated {1,12:N0} B   hand-written {2,12:N0} B   difference {3,9:+#,0;-#,0;0} B ({4:+0.00;-0.00;0.00}%)' -f $kind, $tg, $th, ($tg - $th), (($tg - $th) / $th * 100) | Write-Host
}
