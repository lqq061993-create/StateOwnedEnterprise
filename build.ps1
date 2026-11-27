param(
    [string]$GameInstallDir = $env:CSII_GAMEPATH
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'scripts\BuildEnvironment.ps1')

# 国有企业 State-Owned Enterprise —— 编译脚本
# 依赖：本机 Cities: Skylines II 和 .NET SDK

$managed = Resolve-SoeManagedDir $GameInstallDir
$dotnet = (Get-Command dotnet -CommandType Application).Source
$sdkVersion = & $dotnet --version
if ($LASTEXITCODE -ne 0) { throw 'Could not determine the active .NET SDK version.' }
$sdkPrefix = "$sdkVersion ["
$sdk = & $dotnet --list-sdks |
    Where-Object { $_.StartsWith($sdkPrefix, [StringComparison]::Ordinal) } |
    Select-Object -First 1
if (-not $sdk) { throw "Could not locate .NET SDK $sdkVersion." }
$sdkRoot = $sdk.Substring($sdkPrefix.Length, $sdk.Length - $sdkPrefix.Length - 1)
$csc = Join-Path (Join-Path $sdkRoot $sdkVersion) 'Roslyn\bincore\csc.dll'
if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) { throw "Roslyn compiler not found: $csc" }

$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $out | Out-Null

$refNames = @(
    'mscorlib','netstandard','System','System.Core','System.Runtime',
    'Game','Unity.Entities','Unity.Collections','Unity.Mathematics','Unity.Burst',
    'UnityEngine.CoreModule','UnityEngine.AudioModule','UnityEngine.InputLegacyModule',
    'Unity.InputSystem','Colossal.Core','Colossal.Localization','Colossal.Logging',
    'Colossal.Mathematics','Colossal.Collections','Colossal.IO.AssetDatabase',
    'Colossal.UI','Colossal.UI.Binding'
)

$refs = @()
foreach ($n in $refNames) {
    $p = Join-Path $managed ($n + '.dll')
    if (Test-Path -LiteralPath $p) { $refs += ('/reference:' + $p) }
    else { Write-Host "  skip missing reference: $n" -ForegroundColor DarkGray }
}

$sources = @()
foreach ($dir in @('Components','Logic','Systems')) {
    $d = Join-Path $PSScriptRoot $dir
    if (Test-Path -LiteralPath $d) {
        $sources += (Get-ChildItem -LiteralPath $d -Filter '*.cs' -File | ForEach-Object { $_.FullName })
    }
}
$sources += (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | ForEach-Object { $_.FullName })

if ($sources.Count -eq 0) { throw 'No source files found.' }

$dll = Join-Path $out 'StateOwnedEnterprise.dll'
if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }

Write-Host "Compiling $($sources.Count) source file(s)..." -ForegroundColor Cyan
& $dotnet $csc /nologo /noconfig /target:library /optimize+ /debug:portable /deterministic+ /nostdlib+ /langversion:latest `
    "/pathmap:$PSScriptRoot=/_/StateOwnedEnterprise" "/out:$dll" $refs $sources

if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }

Write-Host "Build OK -> $dll" -ForegroundColor Green
Get-FileHash $dll -Algorithm SHA256 | Format-List
