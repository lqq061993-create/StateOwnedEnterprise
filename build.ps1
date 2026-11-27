$ErrorActionPreference='Stop'

# 国有企业 State-Owned Enterprise —— 编译脚本
# 用法：pwsh -File build.ps1
# 依赖：本机 Cities: Skylines II 安装 + Roslyn csc.exe

$gameDir = 'D:\steam\steamapps\common\Cities Skylines II'
$managed = Join-Path $gameDir 'Cities2_Data\Managed'

if (-not (Test-Path (Join-Path $managed 'Game.dll'))) {
    throw "Game.dll not found under '$managed'. Set `$gameDir at the top of this script."
}

$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $out | Out-Null

$refNames = @(
    'mscorlib','netstandard','System','System.Core','System.Runtime',
    'Game','Unity.Entities','Unity.Collections','Unity.Mathematics','Unity.Burst',
    'UnityEngine.CoreModule','UnityEngine.AudioModule','UnityEngine.InputLegacyModule',
    'Unity.InputSystem','Colossal.Core','Colossal.Localization','Colossal.Logging',
    'Colossal.Mathematics','Colossal.Collections','Colossal.IO.AssetDatabase',
    'Colossal.UI','Colossal.UI.Binding','Colossal.Serialization'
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

# Roslyn csc（本机已核实路径）
$csc = 'C:\Users\aaa20\Documents\Codex\2026-10-31\ne\work\roslyn\tasks\net472\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe not found: $csc"
}

Write-Host "Compiling $($sources.Count) source file(s)..." -ForegroundColor Cyan
& $csc /nologo /noconfig /target:library /optimize+ /debug:portable /nostdlib+ /langversion:latest `
    "/out:$dll" $refs $sources

if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }

Write-Host "Build OK -> $dll" -ForegroundColor Green
Get-FileHash $dll -Algorithm SHA256 | Format-List
