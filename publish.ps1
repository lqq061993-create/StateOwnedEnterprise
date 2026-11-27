$ErrorActionPreference = 'Stop'

# 国有企业 —— 打包：C# dll + UI mjs + mod.json → publish/
# 产物目录结构即游戏 Mods 目录结构，可直接拷贝。

$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$publish = Join-Path $root 'publish'
$uiOut = Join-Path $dist '_ui_stage\Mods\StateOwnedEnterprise'

if (-not (Test-Path (Join-Path $dist 'StateOwnedEnterprise.dll'))) {
    throw 'C# assembly missing. Run build.ps1 first.'
}
if (-not (Test-Path $uiOut)) {
    throw "UI output missing ($uiOut). Run 'npm run build' in ui/ first."
}

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
New-Item -ItemType Directory -Force $publish | Out-Null

# 1. C# 产物
Copy-Item (Join-Path $dist 'StateOwnedEnterprise.dll') $publish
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
