$ErrorActionPreference = 'Stop'

# 国有企业 —— 打包：C# dll + UI mjs + mod.json → publish/
# 产物目录结构即游戏 Mods 目录结构，可直接拷贝。

$root = (Resolve-Path -LiteralPath $PSScriptRoot).ProviderPath
$dist = Join-Path $root 'dist'
$publish = Join-Path $root 'publish'
$uiOut = Join-Path $dist '_ui_stage\Mods\StateOwnedEnterprise'

$assembly = Join-Path $dist 'StateOwnedEnterprise.dll'
$uiModule = Join-Path $uiOut 'StateOwnedEnterprise.mjs'
if (-not (Test-Path -LiteralPath $assembly -PathType Leaf)) {
    throw 'C# assembly missing. Run build.ps1 first.'
}
if (-not (Test-Path -LiteralPath $uiModule -PathType Leaf)) {
    throw "UI module missing ($uiModule). Run 'npm run build' in ui/ first."
}

$manifest = Get-Content -Raw -LiteralPath (Join-Path $root 'mod.json') | ConvertFrom-Json
$uiManifest = Get-Content -Raw -LiteralPath (Join-Path $root 'ui\mod.json') | ConvertFrom-Json
if ($manifest.id -ne $uiManifest.id -or $manifest.version -ne $uiManifest.version) {
    throw 'The mod and UI manifests must use the same ID and version.'
}
$uiHeader = (Get-Content -LiteralPath $uiModule -TotalCount 12) -join "`n"
$expectedId = [regex]::Escape($manifest.id)
$expectedVersion = [regex]::Escape($manifest.version)
if ($uiHeader -notmatch "(?m)^\s*\* Id: $expectedId\s*$" -or
    $uiHeader -notmatch "(?m)^\s*\* Version: $expectedVersion\s*$") {
    throw 'The staged UI is out of date. Rebuild it before publishing.'
}

if (Test-Path -LiteralPath $publish) {
    $outputDirectory = Get-Item -LiteralPath $publish
    if (!$outputDirectory.PSIsContainer -or $outputDirectory.Parent.FullName -ne $root -or
        ($outputDirectory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected publish directory: $publish"
    }
    Remove-Item -LiteralPath $outputDirectory.FullName -Recurse -Force
}
New-Item -ItemType Directory -Force $publish | Out-Null

# 1. C# 产物
Copy-Item -LiteralPath $assembly -Destination $publish
$pdb = Join-Path $dist 'StateOwnedEnterprise.pdb'
if (Test-Path $pdb) { Copy-Item $pdb $publish }

# 2. UI 产物
Get-ChildItem -LiteralPath $uiOut -File | ForEach-Object { Copy-Item $_.FullName $publish }

# 3. mod.json
Copy-Item (Join-Path $root 'mod.json') $publish

# 4. 缩略图（若存在）
$thumb = Join-Path $root 'Properties\Thumbnail.png'
if (Test-Path $thumb) { Copy-Item $thumb $publish }

Write-Host ''
Write-Host 'Published files:' -ForegroundColor Cyan
Get-ChildItem -LiteralPath $publish | Select-Object Name, Length | Format-Table -AutoSize

Write-Host "Output: $publish" -ForegroundColor Green
