#requires -Version 7.4
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-CheckedStarter([string]$Repository, [string]$Descriptor) {
    function Assert-Ordinary([string]$Path) {
        for ($part = [IO.Path]::GetFullPath($Path); $part; $part = [IO.Path]::GetDirectoryName($part)) {
            if ((Test-Path -LiteralPath $part) -and
                ((Get-Item -LiteralPath $part -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Linked local-service paths are not allowed.'
            }
        }
    }
    $root = [IO.Path]::GetFullPath($Repository)
    $descriptorPath = [IO.Path]::GetFullPath($Descriptor)
    $expected = Join-Path $root '.artifacts/BattleCompat/ServiceStarter.json'
    if ($descriptorPath -ine $expected) { throw 'Use the workspace local-service descriptor.' }
    Assert-Ordinary $descriptorPath
    if (!(Test-Path -LiteralPath $descriptorPath)) { return $null }
    if (!(Test-Path -LiteralPath $descriptorPath -PathType Leaf) -or (Get-Item -LiteralPath $descriptorPath).Length -gt 16KB) {
        throw 'Invalid local-service descriptor file.'
    }
    try { $metadata = Get-Content -LiteralPath $descriptorPath -Raw | ConvertFrom-Json -Depth 8 }
    catch { throw 'Invalid local-service descriptor JSON.' }
    $keys = @($metadata.PSObject.Properties.Name)
    if ($keys.Count -ne 5 -or @($keys | Where-Object { $_ -cnotin @('formatVersion','starterPath','starterSha256','appVersion','contentVersion') }).Count -or
        ($metadata.formatVersion -isnot [int] -and $metadata.formatVersion -isnot [long]) -or $metadata.formatVersion -ne 1 -or
        $metadata.starterPath -isnot [string] -or ![IO.Path]::IsPathFullyQualified($metadata.starterPath) -or
        $metadata.starterSha256 -isnot [string] -or $metadata.starterSha256 -cnotmatch '\A[a-fA-F0-9]{64}\z' -or
        $metadata.appVersion -isnot [string] -or $metadata.appVersion -cnotmatch '\A(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\z' -or
        ($metadata.contentVersion -isnot [int] -and $metadata.contentVersion -isnot [long]) -or $metadata.contentVersion -lt 1) {
        throw 'Invalid local-service descriptor identity.'
    }
    $starter = [IO.Path]::GetFullPath($metadata.starterPath)
    $boundary = [IO.Path]::GetFullPath((Join-Path $root '.artifacts')) + [IO.Path]::DirectorySeparatorChar
    if (!$starter.StartsWith($boundary, [StringComparison]::OrdinalIgnoreCase) -or [IO.Path]::GetExtension($starter) -ine '.ps1') {
        throw 'The local-service starter must be a workspace artifact PowerShell script.'
    }
    Assert-Ordinary $starter
    if (!(Test-Path -LiteralPath $starter -PathType Leaf) -or (Get-Item -LiteralPath $starter).Length -gt 1MB -or
        (Get-FileHash -LiteralPath $starter -Algorithm SHA256).Hash -ine $metadata.starterSha256) {
        throw 'The local-service starter differs from its activated identity.'
    }
    return $starter
}

try {
    $repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
    $starter = Get-CheckedStarter $repository (Join-Path $repository '.artifacts/BattleCompat/ServiceStarter.json')
    if ($starter) {
        $global:LASTEXITCODE = 0
        & $starter *> $null
        if (!$? -or $LASTEXITCODE -ne 0) { throw 'The activated local-service starter failed.' }
    }
} catch {
    [Console]::Error.WriteLine('Local-service recovery failed. Check the activated local-service descriptor and private service logs.')
    exit 1
}
