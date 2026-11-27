$ErrorActionPreference='Stop'

# 国有企业 —— 纯逻辑单测（不需要游戏运行时）
# 只编译 Logic/ 下不依赖 Unity 的纯计算文件 + 测试主程序。

$out = Join-Path $PSScriptRoot '..\dist'
New-Item -ItemType Directory -Force $out | Out-Null

$dll = Join-Path $out 'Soe.Tests.exe'
if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }

$csc = 'C:\Users\aaa20\Documents\Codex\2026-10-31\ne\work\roslyn\tasks\net472\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

# 纯逻辑源：TransferMath / DividendMath 不引用 Unity，可直接编进测试
$src = @(
    (Join-Path $PSScriptRoot '..\Logic\TransferMath.cs'),
    (Join-Path $PSScriptRoot '..\Logic\DividendMath.cs'),
    (Join-Path $PSScriptRoot 'Soe.Tests.cs')
)

foreach ($f in $src) {
    if (-not (Test-Path -LiteralPath $f)) { throw "Missing source: $f" }
}

Write-Host "Compiling test harness..." -ForegroundColor Cyan
& $csc /nologo /noconfig /target:exe /optimize+ /langversion:latest "/out:$dll" $src
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }

Write-Host "Running tests..." -ForegroundColor Cyan
& $dll
$code = $LASTEXITCODE

if ($code -ne 0) {
    Write-Host "TESTS FAILED (exit $code)" -ForegroundColor Red
    exit $code
}
Write-Host "ALL TESTS PASSED" -ForegroundColor Green
exit 0
