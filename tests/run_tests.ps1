$ErrorActionPreference = 'Stop'

# 纯逻辑单测，不需要安装或运行游戏。
$project = Join-Path $PSScriptRoot 'Soe.Tests.csproj'
& dotnet run --project $project --configuration Release
exit $LASTEXITCODE
