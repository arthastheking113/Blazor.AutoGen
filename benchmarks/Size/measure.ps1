<#
.SYNOPSIS
    Compares the WebAssembly download of the sample client with generated proxies against the same client with
    hand-written HttpClient clients, in two common styles.

.DESCRIPTION
    Copies samples/SampleApp.Client three times into a work folder:
      generated               the sample as it is: [Remote] interfaces, proxies from the generator.
      hand-written-minimal    no Blazor.AutoGen at all: the same interfaces without [Remote], and HandWrittenClients.cs:
                              one-line methods that route every call through a few shared helpers. About the
                              smallest client you'd write by hand.
      hand-written-typical    no Blazor.AutoGen either, and HandWrittenTypicalClients.cs: one async method per call,
                              each building its own HttpRequestMessage, checking the status with its own error message,
                              and a request DTO per body method. The style many teams write.
    All three keep the same models and pages. The demo-only call-log filter is removed from all, since a hand-written
    app has no IRemoteCallFilter. Each is published in Release (trimmed, as WebAssembly apps are), and every file the
    browser downloads from _framework is compared: raw, Brotli (.br) and gzip (.gz).

    -ExtraMethods N adds an IBulkService with N more methods to all three, cycling through five common shapes: get by
    id (GET), search (GET with a query), create (POST), update (PUT) and delete (DELETE), with a hand-written client in
    each style. Comparing runs with different N gives the cost per method.

.EXAMPLE
    pwsh benchmarks/Size/measure.ps1

.EXAMPLE
    pwsh benchmarks/Size/measure.ps1 -ExtraMethods 300

.EXAMPLE
    pwsh benchmarks/Size/measure.ps1 -SkipPublish   # compare the last run's output again
#>
param(
    [string]$WorkDir = (Join-Path ([System.IO.Path]::GetTempPath()) 'blazor-autogen-size'),
    [int]$ExtraMethods = 0,
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$client = Join-Path $repo 'samples\SampleApp.Client'
$variants = [ordered]@{
    'generated'            = Join-Path $WorkDir 'generated'
    'hand-written-minimal' = Join-Path $WorkDir 'hand-written-minimal'
    'hand-written-typical' = Join-Path $WorkDir 'hand-written-typical'
}

function Copy-Client([string]$target) {
    New-Item -ItemType Directory -Force $target | Out-Null
    Get-ChildItem $client -Force | Where-Object { $_.Name -notin 'bin', 'obj' } | Copy-Item -Destination $target -Recurse -Force
    # The call-log filter is demo code and needs IRemoteCallFilter; keep the CallLog class the page uses.
    $callLog = Join-Path $target 'Services\CallLog.cs'
    $text = Get-Content $callLog -Raw
    $text = $text -replace 'using Blazor\.AutoGen;\r?\n', ''
    $text = $text -replace '(?s)\r?\n/// <summary>An IRemoteCallFilter.*$', "`n"
    Set-Content $callLog $text -NoNewline
}

# IBulkService: $count methods in five shapes. Method names pick GET, POST, PUT and DELETE (the default).
function Get-BulkInterface([int]$count, [bool]$remote) {
    $methods = for ($i = 1; $i -le $count; $i++) {
        switch ($i % 5) {
            1 { "    Task<BulkItem?> GetItem${i}Async(int id);" }
            2 { "    Task<BulkItem[]> SearchItems${i}Async(string? text, int page);" }
            3 { "    Task<BulkItem> CreateItem${i}Async(BulkItem item);" }
            4 { "    Task<BulkItem> UpdateItem${i}Async(BulkItem item);" }
            0 { "    Task<bool> DeleteItem${i}Async(int id);" }
        }
    }
    $using = if ($remote) { "using Blazor.AutoGen;`n`n" } else { '' }
    $attribute = if ($remote) { "[Remote(`"api/bulk`")]`n" } else { '' }
    return "${using}namespace SampleApp.Client.Services;`n`npublic record BulkItem(int Id, string Name, decimal Price);`n`n${attribute}public interface IBulkService`n{`n$($methods -join "`n")`n}`n"
}

# Minimal style: one line per method, through shared helpers.
function Get-BulkMinimalClient([int]$count) {
    $methods = for ($i = 1; $i -le $count; $i++) {
        switch ($i % 5) {
            1 { "    public Task<BulkItem?> GetItem${i}Async(int id) => http.GetFromJsonAsync<BulkItem?>(Base + `"GetItem${i}Async?id=`" + id.ToString(CultureInfo.InvariantCulture));" }
            2 { "    public Task<BulkItem[]> SearchItems${i}Async(string? text, int page) => SearchAsync(`"SearchItems${i}Async`", text, page);" }
            3 { "    public Task<BulkItem> CreateItem${i}Async(BulkItem item) => SendAsync<BulkItem>(HttpMethod.Post, `"CreateItem${i}Async`", item);" }
            4 { "    public Task<BulkItem> UpdateItem${i}Async(BulkItem item) => SendAsync<BulkItem>(HttpMethod.Put, `"UpdateItem${i}Async`", item);" }
            0 { "    public Task<bool> DeleteItem${i}Async(int id) => DeleteAsync(`"DeleteItem${i}Async`", id);" }
        }
    }
    return @"
using System.Globalization;
using System.Net.Http.Json;

namespace SampleApp.Client.Services;

public sealed class BulkClient(HttpClient http) : IBulkService
{
    private const string Base = "api/bulk/";

$($methods -join "`n")

    private async Task<BulkItem[]> SearchAsync(string path, string? text, int page)
    {
        var query = (text is null ? "" : "text=" + Uri.EscapeDataString(text) + "&") + "page=" + page.ToString(CultureInfo.InvariantCulture);
        return (await http.GetFromJsonAsync<BulkItem[]>(Base + path + "?" + query))!;
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, BulkItem item)
    {
        using var request = new HttpRequestMessage(method, Base + path) { Content = JsonContent.Create(new ItemBody(item)) };
        using var response = await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<bool> DeleteAsync(string path, int id)
    {
        using var response = await http.DeleteAsync(Base + path + "?id=" + id.ToString(CultureInfo.InvariantCulture));
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<bool>();
    }

    private sealed record ItemBody(BulkItem Item);
}
"@
}

# Typical style: a full async method per call, its own request, status check and request DTO.
function Get-BulkTypicalClient([int]$count) {
    $check = { param($name) "        if (!response.IsSuccessStatusCode)`n            throw new HttpRequestException(`$`"$name failed: {(int)response.StatusCode} {response.StatusCode}.`", null, response.StatusCode);" }
    $members = for ($i = 1; $i -le $count; $i++) {
        switch ($i % 5) {
            1 { @"
    public async Task<BulkItem?> GetItem${i}Async(int id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/bulk/GetItem${i}Async?id=" + id.ToString(CultureInfo.InvariantCulture));
        using var response = await http.SendAsync(request);
$(& $check "GetItem${i}Async")
        return await response.Content.ReadFromJsonAsync<BulkItem?>();
    }
"@ }
            2 { @"
    public async Task<BulkItem[]> SearchItems${i}Async(string? text, int page)
    {
        var url = "api/bulk/SearchItems${i}Async?page=" + page.ToString(CultureInfo.InvariantCulture);
        if (text is not null) url += "&text=" + Uri.EscapeDataString(text);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await http.SendAsync(request);
$(& $check "SearchItems${i}Async")
        return (await response.Content.ReadFromJsonAsync<BulkItem[]>())!;
    }
"@ }
            3 { @"
    public sealed record CreateItem${i}Request(BulkItem Item);

    public async Task<BulkItem> CreateItem${i}Async(BulkItem item)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/bulk/CreateItem${i}Async") { Content = JsonContent.Create(new CreateItem${i}Request(item)) };
        using var response = await http.SendAsync(request);
$(& $check "CreateItem${i}Async")
        return (await response.Content.ReadFromJsonAsync<BulkItem>())!;
    }
"@ }
            4 { @"
    public sealed record UpdateItem${i}Request(BulkItem Item);

    public async Task<BulkItem> UpdateItem${i}Async(BulkItem item)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "api/bulk/UpdateItem${i}Async") { Content = JsonContent.Create(new UpdateItem${i}Request(item)) };
        using var response = await http.SendAsync(request);
$(& $check "UpdateItem${i}Async")
        return (await response.Content.ReadFromJsonAsync<BulkItem>())!;
    }
"@ }
            0 { @"
    public async Task<bool> DeleteItem${i}Async(int id)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "api/bulk/DeleteItem${i}Async?id=" + id.ToString(CultureInfo.InvariantCulture));
        using var response = await http.SendAsync(request);
$(& $check "DeleteItem${i}Async")
        return await response.Content.ReadFromJsonAsync<bool>();
    }
"@ }
        }
    }
    return @"
using System.Globalization;
using System.Net.Http.Json;

namespace SampleApp.Client.Services;

public sealed class BulkClient(HttpClient http) : IBulkService
{
$($members -join "`n`n")
}
"@
}

function Set-HandWritten([string]$dir, [string]$clientsFile, [scriptblock]$bulkClient) {
    Copy-Client $dir
    $csproj = Join-Path $dir 'SampleApp.Client.csproj'
    (Get-Content $csproj -Raw) -replace '(?s)\s*<!-- From NuGet.*?</ItemGroup>', '' | Set-Content $csproj -NoNewline
    Remove-Item (Join-Path $dir 'Services\RemoteSetup.cs')
    foreach ($file in 'IWeatherService.cs', 'IProductService.cs') {
        $path = Join-Path $dir "Services\$file"
        $text = (Get-Content $path -Raw) -replace 'using Blazor\.AutoGen;\r?\n', ''
        $text = $text -replace '(?m)^\s*\[Remote[^\]]*\]\s*\r?\n', ''
        Set-Content $path $text -NoNewline
    }
    Copy-Item (Join-Path $PSScriptRoot $clientsFile) (Join-Path $dir 'Services')
    $bulkRegistration = ''
    if ($ExtraMethods -gt 0) {
        Get-BulkInterface $ExtraMethods $false | Set-Content (Join-Path $dir 'Services\IBulkService.cs') -NoNewline
        & $bulkClient $ExtraMethods | Set-Content (Join-Path $dir 'Services\BulkClient.cs') -NoNewline
        $bulkRegistration = 'builder.Services.AddScoped<IBulkService, BulkClient>();'
    }
    @"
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
$bulkRegistration
builder.Services.AddScoped<CallLog>();
await builder.Build().RunAsync();
"@ | Set-Content (Join-Path $dir 'Program.cs')
}

if (-not $SkipPublish) {
    if (Test-Path $WorkDir) { Remove-Item -Recurse -Force $WorkDir }

    # Generated: the sample, with absolute project references so it builds from the work folder.
    $generated = $variants['generated']
    Copy-Client $generated
    $csproj = Join-Path $generated 'SampleApp.Client.csproj'
    (Get-Content $csproj -Raw).Replace('..\..\src\', (Join-Path $repo 'src') + '\') | Set-Content $csproj -NoNewline
    if ($ExtraMethods -gt 0) { Get-BulkInterface $ExtraMethods $true | Set-Content (Join-Path $generated 'Services\IBulkService.cs') -NoNewline }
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

    Set-HandWritten $variants['hand-written-minimal'] 'HandWrittenClients.cs' ${function:Get-BulkMinimalClient}
    Set-HandWritten $variants['hand-written-typical'] 'HandWrittenTypicalClients.cs' ${function:Get-BulkTypicalClient}

    foreach ($dir in $variants.Values) {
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

$frameworks = [ordered]@{}
foreach ($name in $variants.Keys) { $frameworks[$name] = Get-Framework $variants[$name] }

# Files that differ between any of the variants (Brotli bytes).
$allFiles = $frameworks.Values | ForEach-Object { $_.Keys } | Sort-Object -Unique
$rows = foreach ($file in $allFiles) {
    $sizes = foreach ($name in $variants.Keys) { $frameworks[$name][$file] }
    if (($sizes | ForEach-Object { if ($_) { "$($_.Raw)/$($_.Brotli)" } else { '-' } } | Sort-Object -Unique).Count -eq 1) { continue }
    $row = [ordered]@{ File = $file }
    foreach ($name in $variants.Keys) { $row[$name] = if ($frameworks[$name][$file]) { $frameworks[$name][$file].Brotli } else { '-' } }
    [pscustomobject]$row
}
Write-Host "`nFiles that differ (Brotli bytes):"
$rows | Format-Table -AutoSize | Out-String | Write-Host

Write-Host 'Totals (difference: generated minus that variant):'
foreach ($kind in 'Raw', 'Brotli', 'Gzip') {
    $tg = ($frameworks['generated'].Values | Measure-Object $kind -Sum).Sum
    foreach ($name in 'hand-written-minimal', 'hand-written-typical') {
        $th = ($frameworks[$name].Values | Measure-Object $kind -Sum).Sum
        '{0,-7} generated {1,12:N0} B   {2,-21} {3,12:N0} B   difference {4,9:+#,0;-#,0;0} B ({5:+0.00;-0.00;0.00}%)' -f $kind, $tg, $name, $th, ($tg - $th), (($tg - $th) / $th * 100) | Write-Host
    }
}
