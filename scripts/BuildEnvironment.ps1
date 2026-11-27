function Resolve-SoeManagedDir([string]$GameInstallDir) {
    if ([string]::IsNullOrWhiteSpace($GameInstallDir)) {
        throw 'Pass -GameInstallDir or set CSII_GAMEPATH to your Cities: Skylines II install directory.'
    }

    $managed = $GameInstallDir
    if (-not (Test-Path -LiteralPath (Join-Path $managed 'Game.dll') -PathType Leaf)) {
        $managed = Join-Path $GameInstallDir 'Cities2_Data\Managed'
        if (-not (Test-Path -LiteralPath (Join-Path $managed 'Game.dll') -PathType Leaf)) {
            throw "Game.dll not found under '$GameInstallDir'."
        }
    }

    return (Resolve-Path -LiteralPath $managed).ProviderPath
}
