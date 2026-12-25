#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName = 'Legacy')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Legacy')][string]$PackageDirectory,
    [Parameter(Mandatory, ParameterSetName = 'BuildOutput')][string]$BuildOutput,
    # 同批双端共享战斗表现归档编号。单端省略时按原规则使用构建目录的编号。
    [Parameter(ParameterSetName = 'BuildOutput')][ValidatePattern('\A(?-i:[a-f0-9]{32})\z')][string]$PresentationArchiveId,
    [string]$Key = $env:ASTRAL_SIGNING_KEY,
    [string]$SourceRoot,
    [ValidateSet('Foundation','ReplayArchive')][string]$PackageName = 'Foundation',
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory, ParameterSetName = 'Legacy')][long]$Version,
    [int]$ProtocolVersion = 1,
    [int]$SchemaVersion = 2
)
# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../Naming/NonCsRewrite.ps1'))
    if ([IO.File]::Exists($__nameDirect)) { return $__nameDirect }
    $__nameAnchor = [IO.Path]::GetFullPath($PSScriptRoot)
    while ($__nameAnchor) {
        $__nameCandidate = Join-Path $__nameAnchor 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
        $__nameParent = [IO.Directory]::GetParent($__nameAnchor)
        $__nameAnchor = if ($__nameParent) { $__nameParent.FullName } else { '' }
    }
    $__nameRepository = Get-Variable -Name Repository -ValueOnly -ErrorAction SilentlyContinue
    if ($__nameRepository -is [string] -and $__nameRepository) {
        $__nameCandidate = Join-Path $__nameRepository 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
    }
    throw 'The owning project naming helper is unavailable.'
})


$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'SourcePath.ps1') -Executable)
$repo = (Resolve-Path (Resolve-NamePath -Path (Join-Path $PSScriptRoot '../..'))).Path
$projectSource = if ($SourceRoot) { (Resolve-Path -LiteralPath (Resolve-NamePath -Path $SourceRoot)).Path } else { $repo }
if (-not (Get-Item -LiteralPath (Resolve-NamePath -Path $projectSource)).PSIsContainer) { throw 'SourceRoot must be an editor project directory.' }
$snapshot = $null
$replayIdentity = $null
if (-not $Key) { throw 'Provide a signing key via -Key or ASTRAL_SIGNING_KEY.' }
if ($PSCmdlet.ParameterSetName -eq 'BuildOutput') {
    $output = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $BuildOutput)).Path
    $receiptFile = Resolve-ContentSourceFile $output 'package.complete.json'
    if ((Get-Item -LiteralPath (Resolve-NamePath -Path $receiptFile)).Length -gt 4096) { throw 'Oversized build receipt.' }
    $receipt = Get-Content -LiteralPath (Resolve-NamePath -Path $receiptFile) -Raw | ConvertFrom-Json -AsHashtable
    if ($receipt.contentVersion -isnot [long] -or $receipt.contentVersion -lt 1 -or
        $receipt.packageDirectory -cnotmatch '\Abundles/(StandaloneWindows64|Android)/Foundation/foundation-[1-9][0-9]*\z') {
        throw 'Invalid build receipt.'
    }
    if ($PSBoundParameters.ContainsKey('SchemaVersion') -and $SchemaVersion -ne 3) {
        throw 'Completed HybridCLR builds require schema 3.'
    }
    $SchemaVersion = 3
    $Version = $receipt.contentVersion
    $PackageDirectory = Join-Path $output $receipt.packageDirectory
    if ($PackageName -ceq 'ReplayArchive') {
        if ($receipt.replayPackageDirectory -isnot [string] -or $receipt.replayPackageDirectory -cnotmatch '\Abundles/(StandaloneWindows64|Android)/ReplayArchive/foundation-[1-9][0-9]*\z') { throw 'Completed build has no independent replay package.' }
        $PackageDirectory = Join-Path $output $receipt.replayPackageDirectory
    }
    $snapshot = Join-Path $output 'sources'
    $buildName = [IO.Path]::GetFileName($output)
    $buildMatch = [regex]::Match($buildName,'(?:\A|-)([a-f0-9]{32})\z')
    if (-not $buildMatch.Success -or
        $receipt.baselineId -isnot [string] -or $receipt.baselineId -cnotmatch '\A[a-f0-9]{32}\z') {
        throw 'Completed build requires its immutable build ID and mother baseline for replay identity.'
    }
    if ($PresentationArchiveId -and $PackageName -cne 'Foundation') {
        throw 'Only the signed Foundation release owns ReplayIdentity.json.'
    }
    $archiveId = if ($PresentationArchiveId) { $PresentationArchiveId } else { $buildMatch.Groups[1].Value }
    $platform = if ($receipt.packageDirectory.StartsWith('bundles/StandaloneWindows64/',[StringComparison]::Ordinal)) { 'StandaloneWindows64' } else { 'Android' }
    $replayIdentity = if ($PackageName -ceq 'Foundation') { @{ archiveId = $archiveId; baselineId = $receipt.baselineId; platform = $platform
        architecture = $(if ($platform -ceq 'Android') { 'ARM64' } else { 'x64' }); presentationContract = 1
        packageVersion = "foundation-$Version"; presentationPackage = 'ReplayArchive' } } else { $null }
} elseif ($SchemaVersion -ge 3) {
    throw 'Schema 3 releases require -BuildOutput and a completed HybridCLR build receipt.'
}
$package = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $PackageDirectory)).Path
$prefix = "yooasset/$PackageName/"
$buildSource = 'Assets/Game/Editor/FoundationBuilder.cs'

function Get-PackageFile([string]$Name) {
    if ($Name -cnotmatch '\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}\z' -or $Name.EndsWith('.')) {
        throw "Unsafe YooAsset file name '$Name'."
    }
    $file = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $package $Name))
    if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a regular YooAsset file: $Name"
    }
    return $file
}

function New-Provenance([string]$Name, [string]$Source, [string[]]$Dependencies) {
    if ($Source -cnotmatch '\A(?:Assets|Config)/') {
        throw "Expected a project asset source: $Source"
    }
    # Generated code assets are archived with this build. Use the versioned assembly list as the project input.
    $sourceFile = Resolve-ContentSourceFile $projectSource $Source
    return @{
        path = $prefix + $Name
        origin = 'project'
        sourcePath = $Source
        sourceSha256 = (Get-FileHash -LiteralPath (Resolve-NamePath -Path $sourceFile)).Hash.ToLowerInvariant()
        dependencies = @($Dependencies | ForEach-Object { $prefix + $_ })
    }
}

$versionFile = Get-PackageFile "$PackageName.version"
if ($versionFile.Length -gt 128) { throw 'YooAsset version marker exceeded its size limit.' }
$packageVersion = (Get-Content -LiteralPath (Resolve-NamePath -Path $versionFile.FullName) -Raw).Trim()
if ($packageVersion -cnotmatch '\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,63}\z') { throw 'Invalid YooAsset package version.' }
if ($snapshot -and $packageVersion -cne "foundation-$Version") { throw 'Build receipt and YooAsset versions disagree.' }
$manifestName = "${PackageName}_$packageVersion.bytes"
$hashName = "${PackageName}_$packageVersion.hash"
$null = Get-PackageFile $manifestName
$null = Get-PackageFile $hashName
$reportFile = Get-PackageFile "${PackageName}_$packageVersion.report"
if ($reportFile.Length -gt 16MB) { throw 'Foundation build report exceeded its size limit.' }
$report = Get-Content -LiteralPath (Resolve-NamePath -Path $reportFile.FullName) -Raw | ConvertFrom-Json
if ($report.Summary.BuildPackageName -cne $PackageName -or $report.Summary.BuildPackageVersion -cne $packageVersion -or
    @($report.BundleInfos).Count -lt 1 -or @($report.BundleInfos).Count -gt 4093) {
    throw 'The build report does not describe this Foundation package.'
}
if ($PackageName -ceq 'ReplayArchive' -and
    ($report.Summary.UniqueBundleName -ne $true -or @($report.BundleInfos | Where-Object { -not $_.BundleName.StartsWith('replayarchive_',[StringComparison]::Ordinal) }).Count -gt 0)) {
    throw 'Replay archive bundles must use an independent internal namespace.'
}

$registeredSources = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$packageAssets = @($report.BundleInfos.BundleContents | Where-Object { $_.AssetPath -clike 'Packages/*' })
if ($packageAssets.Count -gt 0 -and $snapshot) {
    $indexName = if ($PackageName -ceq 'ReplayArchive') { 'ReplaySources.json' } else { 'package-sources.json' }
    $index = Resolve-ContentSourceFile $snapshot $indexName
    if ((Get-Item -LiteralPath (Resolve-NamePath -Path $index)).Length -gt 8MB) { throw 'YooAsset package source index exceeded its size limit.' }
    $sources = Get-Content -LiteralPath (Resolve-NamePath -Path $index) -Raw | ConvertFrom-Json -AsHashtable
    if ($sources.reportSha256 -cne (Get-FileHash -LiteralPath (Resolve-NamePath -Path $reportFile.FullName)).Hash.ToLowerInvariant() -or
        $sources.files -isnot [array]) { throw 'Package source index does not describe this YooAsset report.' }
    $expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($asset in $packageAssets) {
        if ($asset.AssetPath -cnotmatch '\APackages/[a-z0-9][a-z0-9.-]+/.+\z' -or
            $asset.AssetGUID -cnotmatch '\A[a-f0-9]{32}\z') { throw 'Invalid YooAsset package source identity.' }
        if ($expected.ContainsKey($asset.AssetPath) -and $expected[$asset.AssetPath] -cne $asset.AssetGUID) {
            throw "Conflicting GUIDs in YooAsset report for '$($asset.AssetPath)'."
        }
        $expected[$asset.AssetPath] = $asset.AssetGUID
    }
    foreach ($item in $sources.files) {
        if ($item.path -isnot [string] -or -not $expected.ContainsKey($item.path) -or $expected[$item.path] -cne $item.guid) {
            throw 'Package source index contains a path or GUID missing from the YooAsset report.'
        }
        $assetFile = Resolve-ContentSourceFile $snapshot $item.path
        $metaFile = Resolve-ContentSourceFile $snapshot ($item.path + '.meta')
        $digest = (Get-FileHash -LiteralPath (Resolve-NamePath -Path $assetFile)).Hash.ToLowerInvariant()
        if ($digest -cne $item.sha256 -or (Get-FileHash -LiteralPath (Resolve-NamePath -Path $metaFile)).Hash.ToLowerInvariant() -cne $item.metaSha256) {
            throw "Package source hash mismatch for '$($item.path)'."
        }
        $metaGuids = [regex]::Matches((Get-Content -LiteralPath (Resolve-NamePath -Path $metaFile) -Raw), '(?m)^guid: ([a-f0-9]{32})\r?$')
        if ($metaGuids.Count -ne 1 -or $metaGuids[0].Groups[1].Value -cne $item.guid) {
            throw "Package source GUID mismatch for '$($item.path)'."
        }
        $registeredSources.Add($item.path, @{ path = $item.path; sha256 = $digest })
    }
    if ($registeredSources.Count -ne $expected.Count) { throw 'Package source index is incomplete.' }
}

$bundles = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($bundle in $report.BundleInfos) {
    $bundles.Add($bundle.BundleName, $bundle.FileName)
}
$entries = @(
    New-Provenance "$PackageName.version" $buildSource @($hashName, $manifestName)
    New-Provenance $hashName $buildSource @()
    New-Provenance $manifestName $buildSource @($bundles.Values)
    foreach ($bundle in $report.BundleInfos) {
        $file = Get-PackageFile $bundle.FileName
        if ($file.Length -ne $bundle.FileSize -or (Get-FileHash -LiteralPath (Resolve-NamePath -Path $file.FullName) -Algorithm MD5).Hash -ne $bundle.FileHash) {
            throw "Bundle disagrees with the YooAsset build report: $($bundle.FileName)"
        }
        $dependencies = foreach ($dependency in $bundle.DependBundles) {
            if (-not $bundles.ContainsKey($dependency)) { throw "Unknown YooAsset dependency '$dependency'." }
            $bundles[$dependency]
        }
        $sources = @($bundle.BundleContents | ForEach-Object { $_.AssetPath })
        if ($sources.Count -eq 0) { throw "YooAsset bundle has no recorded source: $($bundle.FileName)" }
        $primary = $sources[0]
        if ($snapshot -and $primary.StartsWith('Assets/Game/HotUpdate/Generated/', [StringComparison]::Ordinal)) {
            $primary = 'Config/HotUpdate/assemblies.json'
        } elseif ($primary.StartsWith('Packages/', [StringComparison]::Ordinal)) {
            $primary = $buildSource
        }
        $entry = New-Provenance $bundle.FileName $primary @($dependencies)
        $entry.sourceAssets = @($sources | ForEach-Object {
            if ($registeredSources.ContainsKey($_)) {
                $registeredSources[$_]
            } else {
                $sourceRoot = if ($snapshot -and $_.StartsWith('Assets/Game/HotUpdate/Generated/', [StringComparison]::Ordinal)) { $snapshot } else { $projectSource }
                $sourceFile = Resolve-ContentSourceFile $sourceRoot $_
                @{ path = $_; sha256 = (Get-FileHash -LiteralPath (Resolve-NamePath -Path $sourceFile)).Hash.ToLowerInvariant() }
            }
        })
        $entry
    }
)

$work = Join-Path $repo ('.artifacts/unity-content-' + [Guid]::NewGuid().ToString('N'))
$payload = Join-Path $work 'payload'
$destination = Join-Path $payload $prefix
[void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path $destination -Write))
foreach ($entry in $entries) {
    $file = Get-PackageFile ($entry.path.Substring($prefix.Length))
    [IO.File]::Copy((Resolve-NamePath -Path $file.FullName), (Resolve-NamePath -Path (Join-Path $payload $entry.path) -Write))
}
$stagedManifest = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $destination $manifestName))
if ($stagedManifest.Length -eq 0) { throw 'YooAsset binary manifest is empty.' }
$stagedHash = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $destination $hashName))
if ($stagedHash.Length -gt 64) { throw 'YooAsset manifest hash marker is oversized.' }
$expectedHash = Get-Content -LiteralPath (Resolve-NamePath -Path $stagedHash.FullName) -Raw
if ($expectedHash -cmatch '\A[a-f0-9]{8}\z') {
    if (-not ('AstralOathYooCrc32' -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.IO;

public static class AstralOathYooCrc32
{
    public static string Compute(string path)
    {
        uint crc = uint.MaxValue;
        using (var stream = File.OpenRead(path))
        {
            int value;
            while ((value = stream.ReadByte()) != -1)
            {
                crc ^= (byte)value;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320u : crc >> 1;
            }
        }
        return BitConverter.ToString(BitConverter.GetBytes(~crc)).Replace("-", "").ToLowerInvariant();
    }
}
"@
    }
    $actualHash = [AstralOathYooCrc32]::Compute($stagedManifest.FullName)
} elseif ($expectedHash -cmatch '\A[a-f0-9]{32}\z') {
    $actualHash = (Get-FileHash -LiteralPath (Resolve-NamePath -Path $stagedManifest.FullName) -Algorithm MD5).Hash.ToLowerInvariant()
} else {
    throw 'YooAsset manifest hash marker is invalid.'
}
if ($actualHash -cne $expectedHash) { throw 'YooAsset manifest hash does not match the staged binary.' }

if ($null -ne $replayIdentity) {
    $childRelease = Join-Path $work 'ReplayPayload'
    $childLog = @(& $PSCommandPath -BuildOutput $output -PackageName ReplayArchive -Key $Key -SourceRoot $projectSource -Release $childRelease -ProtocolVersion $ProtocolVersion -SchemaVersion 3 6>&1)
    $childAuditLine = @($childLog | ForEach-Object { "$_" } | Where-Object { $_.StartsWith('Unity build provenance: ',[StringComparison]::Ordinal) })
    if ($childAuditLine.Count -ne 1) { throw 'Missing independent replay package provenance.' }
    $childAudit = Get-Content -LiteralPath $childAuditLine[0].Substring('Unity build provenance: '.Length) -Raw | ConvertFrom-Json -AsHashtable
    foreach ($entry in $childAudit.files) {
        if (-not $entry.path.StartsWith('yooasset/ReplayArchive/',[StringComparison]::Ordinal)) { throw 'Replay package provenance escaped its namespace.' }
        $target = Join-Path $payload $entry.path
        [void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Split-Path $target) -Write))
        [IO.File]::Copy((Resolve-NamePath -Path (Join-Path $childRelease $entry.path)),(Resolve-NamePath -Path $target -Write))
        $entries += $entry
    }
    $identityPath = Join-Path $payload 'ReplayIdentity.json'
    $replayIdentity | ConvertTo-Json -Depth 4 -Compress | Set-Content -LiteralPath (Resolve-NamePath -Path $identityPath -Write) -Encoding utf8NoBOM -NoNewline
    $identityEntry = New-Provenance 'ReplayIdentity.json' $buildSource @('Foundation.version')
    $identityEntry.path = 'ReplayIdentity.json'
    $identityEntry.dependencies += 'yooasset/ReplayArchive/ReplayArchive.version'
    $identityEntry.generatedBy = 'Tools/Content/PackageUnity.ps1'
    $identityEntry.generatorSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash.ToLowerInvariant()
    $entries += $identityEntry
}

$provenance = Join-Path $work 'provenance.json'
@{ files = $entries } | ConvertTo-Json -Depth 8 -Compress | Set-Content -LiteralPath (Resolve-NamePath -Path $provenance -Write) -Encoding utf8NoBOM -NoNewline
& (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'Release.ps1') -Executable) -Action Build -Key (Resolve-NamePath -Path $Key) -SourceRoot $projectSource -PayloadRoot $payload -Provenance $provenance -Release (Resolve-NamePath -Path $Release -Write) -Version $Version -ProtocolVersion $ProtocolVersion -SchemaVersion $SchemaVersion
Write-Host "Unity build provenance: $provenance"
