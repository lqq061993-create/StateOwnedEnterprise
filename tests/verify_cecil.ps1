param(
    [string]$GameInstallDir = $env:CSII_GAMEPATH
)

# 国有企业 —— 符号解析校验
#
# 逐个核对 StateOwnedEnterprise.dll 里引用的游戏类型/成员是否真实存在。
# 目的：把「凭记忆写错 API」这类错误挡在上机之前。
# 与 verify_soe_components.ps1 互补：那个查组件可序列化性，这个查外部引用有效性。

$ErrorActionPreference = 'Stop'

if ($PSVersionTable.PSEdition -ne 'Core') {
    $pwsh = Get-Command pwsh -ErrorAction SilentlyContinue
    if ($null -eq $pwsh) { throw 'pwsh (.NET 8+) is required.' }
    & $pwsh.Source -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -GameInstallDir $GameInstallDir
    exit $LASTEXITCODE
}

. (Join-Path $PSScriptRoot '..\scripts\BuildEnvironment.ps1')
$managed = Resolve-SoeManagedDir $GameInstallDir

$dll = Join-Path $PSScriptRoot '..\dist\StateOwnedEnterprise.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw "Assembly not built: $dll" }

[void][System.Reflection.Assembly]::LoadFrom((Join-Path $managed 'Colossal.Mono.Cecil.dll'))

$rp = New-Object Colossal.Mono.Cecil.ReaderParameters
$rp.ReadingMode = [Colossal.Mono.Cecil.ReadingMode]::Immediate
$resolver = New-Object Colossal.Mono.Cecil.DefaultAssemblyResolver
$resolver.AddSearchDirectory($managed)
$rp.AssemblyResolver = $resolver

$asm = [Colossal.Mono.Cecil.AssemblyDefinition]::ReadAssembly($dll, $rp)

# 本模组依赖的关键游戏 API —— 缺一不可
$required = @(
    @{ Type = 'Game.City.PlayerMoney';        Member = 'get_money' },
    @{ Type = 'Game.City.PlayerMoney';        Member = 'Add' },
    @{ Type = 'Game.City.PlayerMoney';        Member = 'Subtract' },
    @{ Type = 'Game.City.PlayerMoney';        Member = 'm_Unlimited' },
    @{ Type = 'Game.Simulation.CitySystem';   Member = 'City' },
    @{ Type = 'Game.Companies.CompanyData';   Member = $null },
    @{ Type = 'Game.Companies.CompanyStatisticData'; Member = 'm_Income' },
    @{ Type = 'Game.Companies.CompanyStatisticData'; Member = 'm_Profit' },
    @{ Type = 'Game.Companies.CompanyStatisticData'; Member = 'm_WagePaid' },
    @{ Type = 'Game.Companies.CompanyStatisticData'; Member = 'm_ElectricityPaid' },
    @{ Type = 'Game.Companies.CompanyStatisticData'; Member = 'm_WaterPaid' },
    @{ Type = 'Game.Companies.CompanyStatisticData'; Member = 'm_SewagePaid' },
    @{ Type = 'Game.Companies.CompanyStatisticData'; Member = 'm_GarbagePaid' },
    @{ Type = 'Game.Buildings.PropertyRenter'; Member = 'm_Property' },
    @{ Type = 'Game.Buildings.Renter';         Member = 'm_Renter' },
    @{ Type = 'Game.Buildings.Building';       Member = $null },
    @{ Type = 'Game.Common.Deleted';           Member = $null },
    @{ Type = 'Game.Prefabs.PrefabRef';        Member = 'm_Prefab' },
    @{ Type = 'Game.Prefabs.CompanyObject';    Member = $null },
    @{ Type = 'Game.Economy.Resources';        Member = 'm_Amount' },
    @{ Type = 'Game.Economy.Resource';         Member = 'Money' },
    @{ Type = 'Game.Economy.EconomyUtils';     Member = 'GetResources' },
    @{ Type = 'Game.Economy.EconomyUtils';     Member = 'AddResources' },
    @{ Type = 'Game.Companies.WorkProvider';   Member = 'm_MaxWorkers' },
    @{ Type = 'Game.Companies.Employee';       Member = 'm_Worker' },
    @{ Type = 'Game.Citizens.Worker';          Member = 'm_Workplace' },
    @{ Type = 'Game.Citizens.Citizen';         Member = 'GetEducationLevel' },
    @{ Type = 'Game.Citizens.CitizenUtils';    Member = 'IsDead' },
    @{ Type = 'Game.Agents.MovingAway';        Member = $null },
    @{ Type = 'Game.Buildings.Efficiency';     Member = 'm_Factor' },
    @{ Type = 'Game.Prefabs.EconomyParameterData'; Member = 'GetWage' },
    @{ Type = 'Game.Serialization.SaveGameSystem'; Member = $null },
    @{ Type = 'Game.UpdateSystem'; Member = 'UpdateBefore' },
    @{ Type = 'Unity.Entities.ICleanupComponentData'; Member = $null }
)

$errors = New-Object System.Collections.ArrayList
$resolvedNames = New-Object System.Collections.ArrayList

foreach ($req in $required) {
    $type = $null
    foreach ($mod in $asm.Modules) {
        foreach ($ref in $mod.GetTypeReferences()) {
            if ($ref.FullName -eq $req.Type) { $type = $ref; break }
        }
        if ($null -ne $type) { break }
    }

    if ($null -eq $type) {
        # 未被直接引用也可能存在，从 Game.dll 直接查
        $game = $resolver.Resolve([Colossal.Mono.Cecil.AssemblyNameReference]::new('Game', [Version]::new(0, 0, 0, 0)))
        $type = $game.MainModule.GetType($req.Type)
        if ($null -eq $type) {
            [void]$errors.Add("missing type: $($req.Type)")
            continue
        }
    }

    $resolved = $type.Resolve()
    if ($null -eq $resolved) {
        [void]$errors.Add("cannot resolve: $($req.Type)")
        continue
    }

    if ($null -ne $req.Member) {
        $found = $false
        foreach ($f in $resolved.Fields) { if ($f.Name -eq $req.Member) { $found = $true; break } }
        if (-not $found) {
            foreach ($p in $resolved.Properties) { if ($p.Name -eq $req.Member) { $found = $true; break } }
        }
        if (-not $found) {
            foreach ($m in $resolved.Methods) { if ($m.Name -eq $req.Member) { $found = $true; break } }
        }
        if (-not $found) {
            [void]$errors.Add("missing member: $($req.Type).$($req.Member)")
            continue
        }
        [void]$resolvedNames.Add("$($req.Type).$($req.Member)")
    } else {
        [void]$resolvedNames.Add($req.Type)
    }
}

# 额外：确认我们自己的组件都能找到对应类型引用
$ownTypes = @('StateOwnedEnterprise.SoeTreasury','StateOwnedEnterprise.SoeBuildingOwned',
              'StateOwnedEnterprise.SoeCompanyTag','StateOwnedEnterprise.SoeLedgerEntry',
              'StateOwnedEnterprise.SoeRecoveryEntry','StateOwnedEnterprise.SoeCityPolicies',
              'StateOwnedEnterprise.SoeEnterpriseEmployment','StateOwnedEnterprise.SoeProtectedEmployee')
foreach ($t in $ownTypes) {
    $found = $asm.MainModule.GetType($t)
    if ($null -eq $found) { [void]$errors.Add("missing own type: $t") }
}

# The game's built-in ValueWriters does not register Int64. Default long bindings
# throw during OnCreate even though the mod compiles.
$uiSystem = $asm.MainModule.GetType('StateOwnedEnterprise.SoeUISystem')
if ($null -ne $asm.MainModule.GetType('StateOwnedEnterprise.Systems.SoeSelectedInfoSection')) {
    [void]$errors.Add('SoeSelectedInfoSection (InfoSectionBase) must NOT exist in assembly (Cohtml TypeEnd crash guard).')
}
$uiCreate = $uiSystem.Methods | Where-Object Name -eq 'OnCreate'
foreach ($instruction in $uiCreate.Body.Instructions) {
    if ($instruction.OpCode.Name -ne 'newobj') { continue }
    $binding = $instruction.Operand.DeclaringType
    if ($binding -is [Colossal.Mono.Cecil.GenericInstanceType] -and
        $binding.ElementType.FullName -eq 'Colossal.UI.Binding.ValueBinding`1' -and
        $binding.GenericArguments[0].FullName -eq 'System.Int64') {
        [void]$errors.Add('UI amount binding uses Int64 instead of a decimal string.')
    }
}

Write-Host ''
Write-Host "Required game symbols : $($required.Count)"
Write-Host "Resolved              : $($resolvedNames.Count)"
Write-Host "Own component types   : $($ownTypes.Count)"

if ($errors.Count -gt 0) {
    Write-Host ''
    Write-Host "FAILED ($($errors.Count)):" -ForegroundColor Red
    foreach ($e in $errors) { Write-Host "  - $e" -ForegroundColor Red }
    exit 1
}

Write-Host ''
Write-Host 'OK: required game symbols and UI amount bindings passed.' -ForegroundColor Green
exit 0
