param(
    [string]$GameInstallDir = 'D:\steam\steamapps\common\Cities Skylines II'
)

# 国有企业 State-Owned Enterprise —— 自定义组件序列化校验
#
# 为什么需要这个脚本：Colossal 的序列化库会把 mod 程序集里实现 ISerializable 的组件
# 自动纳入存档（ComponentSerializerLibrary.Initialize 里按「程序集 != Game.dll」分流，
# 再由 SerializerSystem.CreateQuery 并入序列化 query）。但有两个硬约束不满足就会
# 在**读档时**抛 ComponentSerializerException，而不是编译期报错：
#   1. 组件不能是泛型，也不能嵌在泛型里；
#   2. 字段不能出现托管类型（List / Dictionary / string / 类引用）。
# 这个脚本在校验阶段把这两类错误挡掉。

$ErrorActionPreference = 'Stop'

if ($PSVersionTable.PSEdition -ne 'Core') {
    $pwsh = Get-Command pwsh -ErrorAction SilentlyContinue
    if ($null -eq $pwsh) { throw 'pwsh (.NET 8+) is required to load Colossal.Mono.Cecil.dll cleanly.' }
    & $pwsh.Source -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -GameInstallDir $GameInstallDir
    exit $LASTEXITCODE
}

$managed = $GameInstallDir
if (Test-Path (Join-Path $GameInstallDir 'Game.dll')) { }
elseif (Test-Path (Join-Path $GameInstallDir 'Cities2_Data\Managed\Game.dll')) {
    $managed = Join-Path $GameInstallDir 'Cities2_Data\Managed'
} else {
    throw "Game.dll not found under '$GameInstallDir'"
}

$dll = Join-Path $PSScriptRoot '..\dist\StateOwnedEnterprise.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw "Assembly not built: $dll" }

[void][System.Reflection.Assembly]::LoadFrom((Join-Path $managed 'Colossal.Mono.Cecil.dll'))

$rp = New-Object Colossal.Mono.Cecil.ReaderParameters
$rp.ReadingMode = [Colossal.Mono.Cecil.ReadingMode]::Immediate
$resolver = New-Object Colossal.Mono.Cecil.DefaultAssemblyResolver
$resolver.AddSearchDirectory($managed)
$rp.AssemblyResolver = $resolver

$asm = [Colossal.Mono.Cecil.AssemblyDefinition]::ReadAssembly($dll, $rp)

$allowedValueTypes = @(
    'Boolean','Byte','SByte','Int16','UInt16','Int32','UInt32','Int64','UInt64',
    'Single','Double','Char','Entity','Hash128','int2','int3','int4','float2',
    'float3','float4','uint2','uint3','uint4','quaternion','Color','Color32',
    'FixedString32Bytes','FixedString64Bytes','FixedString128Bytes'
)

function Get-AllTypes($types) {
    $acc = New-Object System.Collections.ArrayList
    function Walk($t) {
        [void]$acc.Add($t)
        foreach ($n in $t.NestedTypes) { Walk $n }
    }
    foreach ($t in $types) { Walk $t }
    return $acc
}

$all = Get-AllTypes $asm.MainModule.Types

$errors = New-Object System.Collections.ArrayList
$checked = 0
$serializable = 0

foreach ($t in $all) {
    $isComponent = $false
    $isSerializable = $false
    foreach ($iface in $t.Interfaces) {
        $n = $iface.InterfaceType.Name
        if ($n -eq 'IComponentData' -or $n -eq 'IBufferElementData') { $isComponent = $true }
        if ($n -eq 'ISerializable') { $isSerializable = $true }
    }
    if (-not $isComponent) { continue }
    $checked++

    if ($t.HasGenericParameters) {
        [void]$errors.Add("$($t.FullName): component is generic (not allowed)")
    }

    if ($isSerializable) { $serializable++ }
    else {
        [void]$errors.Add("$($t.FullName): component does not implement ISerializable (will not persist)")
    }

    foreach ($f in $t.Fields) {
        if ($f.IsStatic) { continue }
        $ft = $f.FieldType
        $name = $ft.Name

        if ($ft.IsArray) {
            [void]$errors.Add("$($t.FullName).$($f.Name): array field is a managed type")
            continue
        }
        if ($ft.IsGenericInstance) {
            [void]$errors.Add("$($t.FullName).$($f.Name): generic field ($name) is a managed type")
            continue
        }
        if (-not $ft.IsValueType) {
            [void]$errors.Add("$($t.FullName).$($f.Name): reference type ($name) is not allowed in an unmanaged component")
            continue
        }
        if ($name -eq 'String') {
            [void]$errors.Add("$($t.FullName).$($f.Name): string is a managed type")
            continue
        }
        if ($ft.Namespace -eq 'System' -and $name -notin $allowedValueTypes) {
            [void]$errors.Add("$($t.FullName).$($f.Name): suspicious system value type '$name'")
        }
    }
}

Write-Host ''
Write-Host "Components checked : $checked"
Write-Host "With ISerializable : $serializable"

if ($errors.Count -gt 0) {
    Write-Host ''
    Write-Host "FAILED ($($errors.Count) issue(s)):" -ForegroundColor Red
    foreach ($e in $errors) { Write-Host "  - $e" -ForegroundColor Red }
    exit 1
}

Write-Host ''
Write-Host 'OK: all components are unmanaged, non-generic and serializable.' -ForegroundColor Green
exit 0
