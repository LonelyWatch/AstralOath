#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location $repo
$staging = '.artifacts/content-smoke-' + [Guid]::NewGuid().ToString('N')
New-Item -ItemType Directory -Path "$staging/input/yooasset" -Force | Out-Null
Set-Content -Path "$staging/input/yooasset/demo.bytes" -Value 'foundation' -NoNewline
$tmpShader = 'Assets/TextMesh Pro/Shaders/TMP_SDF-Mobile.shader'
if (-not (Test-Path -LiteralPath $tmpShader -PathType Leaf)) { throw 'The Foundation TMP shader source fixture is missing.' }
$provenance = @{
    files = @(@{
        path = 'yooasset/demo.bytes'
        origin = 'project'
        sourcePath = $tmpShader
        sourceSha256 = (Get-FileHash -LiteralPath $tmpShader).Hash.ToLowerInvariant()
        dependencies = @()
    })
}
$provenance | ConvertTo-Json -Depth 8 | Set-Content "$staging/provenance.json"
& ./Tools/Content/Release.ps1 -Action NewDevKey -Key "$staging/dev"
& ./Tools/Content/Release.ps1 -Action Build -Key "$staging/dev/private.key" -PayloadRoot "$staging/input" -Provenance "$staging/provenance.json" -Release "$staging/release" -Version 1
& ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release "$staging/release"

# Exercise the metadata limits independently of how many files the small test payload contains.
$auditFile = Join-Path $staging 'large-provenance.json'
$auditJson = $provenance | ConvertTo-Json -Depth 8 -Compress
[IO.File]::WriteAllText($auditFile, $auditJson.PadRight(1MB + 1))
$auditRelease = Join-Path $staging 'large-audit-release'
& ./Tools/Content/Release.ps1 -Action Build -Key "$staging/dev/private.key" -PayloadRoot "$staging/input" -Provenance $auditFile -Release $auditRelease -Version 2
& ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release $auditRelease

foreach ($case in @(
    @{ path = $auditFile; size = 8MB + 1; action = 'Build' },
    @{ path = (Join-Path $auditRelease 'manifest.json'); size = 1MB + 1; action = 'Verify' }
)) {
    $file = [IO.File]::OpenWrite($case.path)
    try { $file.SetLength($case.size) } finally { $file.Dispose() }
    $rejected = $false
    try {
        if ($case.action -eq 'Build') {
            & ./Tools/Content/Release.ps1 -Action Build -Key "$staging/dev/private.key" -PayloadRoot "$staging/input" -Provenance $case.path -Release "$staging/oversize-audit-release" -Version 3
        } else {
            & ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release $auditRelease
        }
    } catch { $rejected = $_.Exception.Message -like '*Metadata exceeded its size limit*' }
    if (-not $rejected) { throw "Unexpected metadata limit for $($case.action)." }
}

Add-Content "$staging/release/yooasset/demo.bytes" 'tampered'
$rejected = $false
try { & ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release "$staging/release" } catch { $rejected = $true }
if (-not $rejected) { throw 'Tampered payload was accepted.' }

$provenance.files[0].dependencies = @('missing.bytes')
$provenance | ConvertTo-Json -Depth 8 | Set-Content "$staging/provenance.json"
$rejected = $false
try { & ./Tools/Content/Release.ps1 -Action Build -Key "$staging/dev/private.key" -PayloadRoot "$staging/input" -Provenance "$staging/provenance.json" -Release "$staging/bad-release" -Version 2 } catch { $rejected = $_.Exception.Message -like '*missing dependency*' }
if (-not $rejected) { throw 'Unresolved dependency was accepted.' }
Write-Host 'Content CLI round-trip, tamper and dependency checks passed.'

$sourceDirectory = 'Config/.release-smoke-' + [Guid]::NewGuid().ToString('N')
$unicodeSource = "$sourceDirectory/中文 资源.txt"
$sourceLink = "$sourceDirectory/linked"
$sourceLinkTarget = (Resolve-Path -LiteralPath "$staging/input/yooasset").Path
$null = New-Item -ItemType Directory -Path $sourceDirectory
try {
    Set-Content -LiteralPath $unicodeSource -Value 'local source fixture' -NoNewline
    $sourceEntry = $provenance.files[0]
    $sourceEntry.dependencies = @()
    $sourceEntry.sourcePath = $unicodeSource
    $sourceEntry.sourceSha256 = (Get-FileHash -LiteralPath $unicodeSource).Hash.ToLowerInvariant()
    $provenance | ConvertTo-Json -Depth 8 | Set-Content "$staging/provenance.json"
    & ./Tools/Content/Release.ps1 -Action Build -Key "$staging/dev/private.key" -PayloadRoot "$staging/input" -Provenance "$staging/provenance.json" -Release "$staging/unicode-release" -Version 3
    & ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release "$staging/unicode-release"

    $linkType = if ($IsWindows) { 'Junction' } else { 'SymbolicLink' }
    $null = New-Item -ItemType $linkType -Path $sourceLink -Target $sourceLinkTarget
    $cases = @(
        @{ name = 'traversal'; origin = 'project'; path = "$sourceDirectory/../Tables/demo_ui.csv"; file = 'Config/Tables/demo_ui.csv'; error = '*Invalid source path*' }
        @{ name = 'absolute'; origin = 'sevenepic'; path = (Resolve-Path -LiteralPath $tmpShader).Path; file = $tmpShader; error = '*Invalid source path*' }
        @{ name = 'drive-relative'; origin = 'sevenepic'; path = 'C:demo.bytes'; file = $tmpShader; error = '*Invalid source path*' }
        @{ name = 'unc'; origin = 'sevenepic'; path = '//server/share/demo.bytes'; file = $tmpShader; error = '*Invalid source path*' }
        @{ name = 'outside-project-source'; origin = 'project'; path = 'README.md'; file = 'README.md'; error = '*Project sources must be under Assets or Config*' }
        @{ name = 'linked-source'; origin = 'project'; path = "$sourceLink/demo.bytes"; file = "$sourceLinkTarget/demo.bytes"; error = '*reparse point*' }
    )
    foreach ($case in $cases) {
        $sourceEntry.origin = $case.origin
        $sourceEntry.sourcePath = $case.path
        $sourceEntry.sourceSha256 = (Get-FileHash -LiteralPath $case.file).Hash.ToLowerInvariant()
        $releasePath = "$staging/rejected-$($case.name)"
        $provenance | ConvertTo-Json -Depth 8 | Set-Content "$staging/provenance.json"
        $rejected = $false
        try {
            & ./Tools/Content/Release.ps1 -Action Build -Key "$staging/dev/private.key" -PayloadRoot "$staging/input" -Provenance "$staging/provenance.json" -Release $releasePath -Version 4
        } catch { $rejected = $_.Exception.Message -like $case.error }
        if (-not $rejected -or (Test-Path -LiteralPath $releasePath)) { throw "Unsafe source was not rejected as expected: $($case.name)." }
    }

    $sourceEntry.origin = 'project'
    $sourceEntry.sourcePath = $unicodeSource
    $sourceEntry.sourceSha256 = (Get-FileHash -LiteralPath $unicodeSource).Hash.ToLowerInvariant()
    $sourceEntry.path = 'yooasset/invalid payload.bytes'
    Copy-Item -LiteralPath "$staging/input/yooasset/demo.bytes" -Destination "$staging/input/$($sourceEntry.path)"
    $provenance | ConvertTo-Json -Depth 8 | Set-Content "$staging/provenance.json"
    $rejected = $false
    try {
        & ./Tools/Content/Release.ps1 -Action Build -Key "$staging/dev/private.key" -PayloadRoot "$staging/input" -Provenance "$staging/provenance.json" -Release "$staging/unsafe-payload" -Version 4
    } catch { $rejected = $_.Exception.Message -like '*Invalid relative path*' }
    if (-not $rejected -or (Test-Path -LiteralPath "$staging/unsafe-payload")) { throw 'A payload path with spaces was accepted.' }
} finally {
    if (Test-Path -LiteralPath $sourceLink) { Remove-Item -LiteralPath $sourceLink }
    if (Test-Path -LiteralPath $unicodeSource) { Remove-Item -LiteralPath $unicodeSource }
    Remove-Item -LiteralPath $sourceDirectory
}
Write-Host 'Local source paths allow spaces and CJK while unsafe sources and payload paths are rejected.'

$packageDir = "$staging/unity-package"
New-Item -ItemType Directory -Path $packageDir | Out-Null
Set-Content -Path "$packageDir/Foundation.version" -Value 'foundation-1' -NoNewline
Set-Content -Path "$packageDir/Foundation_foundation-1.bytes" -Value '123456789' -NoNewline
Set-Content -Path "$packageDir/Foundation_foundation-1.hash" -Value '2639f4cb' -NoNewline
Set-Content -Path "$packageDir/demo.bundle" -Value 'fixture bundle' -NoNewline
Set-Content -Path "$packageDir/OutputCache.manifest" -Value 'build-only fixture' -NoNewline
@{
    Summary = @{ BuildPackageName = 'Foundation'; BuildPackageVersion = 'foundation-1' }
    BundleInfos = @(@{
        BundleName = 'demo.bundle'
        FileName = 'demo.bundle'
        FileSize = (Get-Item "$packageDir/demo.bundle").Length
        FileHash = (Get-FileHash "$packageDir/demo.bundle" -Algorithm MD5).Hash
        DependBundles = @()
        BundleContents = @(@{ AssetPath = $tmpShader })
    })
} | ConvertTo-Json -Depth 8 | Set-Content "$packageDir/Foundation_foundation-1.report"
& ./Tools/Content/PackageUnity.ps1 -PackageDirectory $packageDir -Key "$staging/dev/private.key" -Release "$staging/unity-release" -Version 42
& ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release "$staging/unity-release" -SchemaVersion 2
$unityManifest = Get-Content -Raw "$staging/unity-release/manifest.json" | ConvertFrom-Json
if ($unityManifest.schemaVersion -ne 2) { throw 'Foundation UIBaseView content must use schema 2.' }
if (-not (Test-Path "$staging/unity-release/yooasset/Foundation/demo.bundle") -or
    (Test-Path "$staging/unity-release/yooasset/Foundation/OutputCache.manifest")) {
    throw 'YooAsset bundle layout or allowlist differs from the build report.'
}
$key = Get-Content -Raw "$staging/dev/public.json" | ConvertFrom-Json
$rsa = [Security.Cryptography.RSA]::Create()
try {
    $parameters = [Security.Cryptography.RSAParameters]::new()
    $parameters.Modulus = [Convert]::FromBase64String($key.modulus)
    $parameters.Exponent = [Convert]::FromBase64String($key.exponent)
    $rsa.ImportParameters($parameters)
    $directory = (Resolve-Path "$staging/unity-release").Path
    if (-not $rsa.VerifyData([IO.File]::ReadAllBytes((Join-Path $directory 'manifest.json')),
        [IO.File]::ReadAllBytes((Join-Path $directory 'manifest.sig')),
        [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)) {
        throw 'Client-compatible public JSON did not verify release.'
    }
} finally { $rsa.Dispose() }
Write-Host 'YooAsset package wrapper layout and client public key passed with a report fixture.'

# YooAsset's local diagnostic report may grow beyond the signed provenance limit.
# Reuse the valid package above; JSON whitespace changes only the report size.
$reportFixture = Join-Path $packageDir 'Foundation_foundation-1.report'
$originalReport = [IO.File]::ReadAllBytes($reportFixture)
$reportJson = (Get-Content -LiteralPath $reportFixture -Raw | ConvertFrom-Json -AsHashtable) | ConvertTo-Json -Depth 8 -Compress
$wrongName = $reportJson | ConvertFrom-Json -AsHashtable
$wrongName.Summary.BuildPackageName = 'OtherPackage'
$wrongVersion = $reportJson | ConvertFrom-Json -AsHashtable
$wrongVersion.Summary.BuildPackageVersion = 'foundation-2'
$wrongBundle = $reportJson | ConvertFrom-Json -AsHashtable
$wrongBundle.BundleInfos[0].FileHash = '00000000000000000000000000000000'
$tooManyBundles = $reportJson | ConvertFrom-Json -AsHashtable
$tooManyBundles.BundleInfos = @(1..4094 | ForEach-Object { $tooManyBundles.BundleInfos[0] })
$reportCases = @(
    @{ name='above-old-report-limit'; json=$reportJson; size=8MB+1; error=$null },
    @{ name='at-report-limit'; json=$reportJson; size=16MB; error=$null },
    @{ name='over-report-limit'; json=$reportJson; size=16MB+1; error='*build report exceeded its size limit*' },
    @{ name='wrong-report-name'; json=($wrongName|ConvertTo-Json -Depth 8 -Compress); size=8MB+1; error='*build report does not describe*' },
    @{ name='wrong-report-version'; json=($wrongVersion|ConvertTo-Json -Depth 8 -Compress); size=8MB+1; error='*build report does not describe*' },
    @{ name='wrong-report-bundle-hash'; json=($wrongBundle|ConvertTo-Json -Depth 8 -Compress); size=8MB+1; error='*Bundle disagrees with the YooAsset build report*' },
    @{ name='over-report-bundle-count'; json=($tooManyBundles|ConvertTo-Json -Depth 8 -Compress); size=8MB+1; error='*build report does not describe*' }
)
try {
    foreach ($case in $reportCases) {
        [IO.File]::WriteAllText($reportFixture,$case.json.PadRight($case.size),[Text.UTF8Encoding]::new($false))
        if ((Get-Item -LiteralPath $reportFixture).Length -ne $case.size) { throw 'Report fixture byte size differs from its boundary.' }
        $releasePath = Join-Path $staging $case.name
        if ($null -eq $case.error) {
            & ./Tools/Content/PackageUnity.ps1 -PackageDirectory $packageDir -Key "$staging/dev/private.key" -Release $releasePath -Version 42
            & ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release $releasePath -SchemaVersion 2
        } else {
            $rejected = $false
            try {
                & ./Tools/Content/PackageUnity.ps1 -PackageDirectory $packageDir -Key "$staging/dev/private.key" -Release $releasePath -Version 42
            } catch { $rejected = $_.Exception.Message -like $case.error }
            if (-not $rejected -or (Test-Path -LiteralPath $releasePath)) { throw "Invalid YooAsset report was accepted: $($case.name)." }
        }
        Write-Host "YooAsset local report limit passed: $($case.name) bytes=$($case.size)"
    }
} finally {
    [IO.File]::WriteAllBytes($reportFixture,$originalReport)
}

$build = Join-Path $staging 'completed-package-aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'
$bundleOutput = Join-Path $build 'bundles/StandaloneWindows64/Foundation/foundation-1'
$packageAsset = 'Packages/com.astral.fixture/Shaders/Foo.shader'
$guid = '0123456789abcdef0123456789abcdef'
$snapshotPath = Join-Path $build "sources/$packageAsset"
New-Item -ItemType Directory -Path $bundleOutput,(Split-Path $snapshotPath) -Force | Out-Null
Copy-Item -Path "$packageDir/*" -Destination $bundleOutput
if (-not ('AstralOath.Editor.ReplayInputs' -as [type])) { Add-Type -Path (Join-Path $repo 'Assets/Game/Editor/ReplayInputs.cs') }
$rules = [AstralOath.Editor.ReplayInputs]::Fingerprint($repo)
$pairId = [AstralOath.Editor.ReplayInputs]::ArchiveId($rules)
@{ contentVersion = 1; packageDirectory = 'bundles/StandaloneWindows64/Foundation/foundation-1'; replayFingerprint = $rules; baselineId = 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb' } |
    ConvertTo-Json | Set-Content -LiteralPath "$build/package.complete.json"
$reportPath = Join-Path $bundleOutput 'Foundation_foundation-1.report'
$buildReport = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json -AsHashtable
$buildReport.BundleInfos[0].BundleContents = @(@{ AssetPath = $packageAsset; AssetGUID = $guid }, @{ AssetPath = $tmpShader })
$buildReport | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $reportPath
Set-Content -LiteralPath $snapshotPath -Value 'registry shader fixture' -NoNewline
Set-Content -LiteralPath "$snapshotPath.meta" -Value @('fileFormatVersion: 2',"guid: $guid")
@{
    reportSha256 = (Get-FileHash -LiteralPath $reportPath).Hash.ToLowerInvariant()
    files = @(@{
        path = $packageAsset
        guid = $guid
        sha256 = (Get-FileHash -LiteralPath $snapshotPath).Hash.ToLowerInvariant()
        metaSha256 = (Get-FileHash -LiteralPath "$snapshotPath.meta").Hash.ToLowerInvariant()
    })
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$build/sources/package-sources.json"
& ./Tools/Content/PackageUnity.ps1 -BuildOutput $build -Key "$staging/dev/private.key" -Release "$staging/registry-unity-release"
& ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release "$staging/registry-unity-release" -SchemaVersion 3
$identityPath = Join-Path $staging 'registry-unity-release/ReplayIdentity.json'
if (-not (Test-Path -LiteralPath $identityPath)) { throw 'Signed release is missing its replay identity.' }
$identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
if ($identity.archiveId -cne $pairId -or $identity.baselineId -cne 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb' -or
    $identity.platform -cne 'StandaloneWindows64' -or $identity.architecture -cne 'x64' -or $identity.presentationContract -ne 2 -or $identity.packageVersion -cne 'foundation-1' -or $identity.presentationPackage -cne 'Foundation') {
    throw 'Replay identity differs from the completed build and mother package.'
}
$signedEntries = (Get-Content -LiteralPath "$staging/registry-unity-release/manifest.json" -Raw | ConvertFrom-Json).files
if (@($signedEntries | Where-Object { $_.path -ceq 'ReplayIdentity.json' }).Count -ne 1) { throw 'Replay identity is not in the signed payload.' }
if (@($signedEntries | Where-Object { $_.path -like 'yooasset/ReplayArchive/*' }).Count -or
    'yooasset/Foundation/Foundation.version' -cnotin $signedEntries.path) { throw 'Replay must reuse the current Foundation package.' }
$rejected = $false
try {
    & ./Tools/Content/PackageUnity.ps1 -BuildOutput $build -PresentationArchiveId ([Guid]::NewGuid().ToString('N')) -Key "$staging/dev/private.key" -Release "$staging/wrong-id"
} catch { $rejected = $_.Exception.Message -like '*requested replay identity*' }
if (-not $rejected) { throw 'The signer allowed a replay identity override.' }

# A separate editor project can contain different bytes at the checkout's identical asset paths.
$builder = 'Assets/Game/Editor/FoundationBuilder.cs'
$mirror = Join-Path $staging 'editor-project'
$other = Join-Path $staging 'other-project'
foreach ($project in $mirror,$other) {
    foreach ($asset in $builder,$tmpShader) {
        $file = Join-Path $project $asset
        $null = New-Item -ItemType Directory -Force -Path (Split-Path $file)
        Set-Content -LiteralPath $file -Value "fixture $project/$asset" -NoNewline
    }
}
# 双端发布只共享规则标识，实际签名仍保留本平台的母包和架构。
foreach ($relative in [AstralOath.Editor.ReplayInputs]::Paths($repo)) {
    $file = Join-Path $mirror $relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
    [IO.File]::Copy((Join-Path $repo $relative), $file)
}
$log = & ./Tools/Content/PackageUnity.ps1 -BuildOutput $build -SourceRoot $mirror -PresentationArchiveId $pairId -Key "$staging/dev/private.key" -Release "$staging/mirror-release" 6>&1
& ./Tools/Content/Release.ps1 -Action Verify -Key "$staging/dev/public.pem" -Release "$staging/mirror-release" -SchemaVersion 3
$paired = Get-Content -LiteralPath "$staging/mirror-release/ReplayIdentity.json" -Raw | ConvertFrom-Json
if ($paired.archiveId -cne $pairId -or $paired.baselineId -cne $identity.baselineId -or
    $paired.platform -cne $identity.platform -or $paired.architecture -cne $identity.architecture) {
    throw 'Signed pair identity does not preserve this player baseline and platform.'
}
Write-Host 'Paired archive ID and platform verified after signing.'
$auditLine = @($log | ForEach-Object { "$_" } | Where-Object { $_.StartsWith('Unity build provenance: ') })
if ($auditLine.Count -ne 1) { throw 'Expected one Unity build provenance record.' }
$auditPath = $auditLine[0].Substring('Unity build provenance: '.Length)
$auditJson = [IO.File]::ReadAllText($auditPath)
$audit = $auditJson | ConvertFrom-Json -AsHashtable
$identityAudit = $audit.files | Where-Object path -CEQ 'ReplayIdentity.json'
if ($identityAudit.dependencies.Count -ne 1 -or $identityAudit.dependencies[0] -cne 'yooasset/Foundation/Foundation.version') {
    throw 'Replay identity provenance must depend on exactly Foundation.version.'
}
if ($auditJson -cne ($audit | ConvertTo-Json -Depth 8 -Compress)) {
    throw 'Unity provenance must be compact JSON so formatting does not exhaust the 8 MiB audit budget.'
}
$bundleAudit = $audit.files | Where-Object { $_.path -ceq 'yooasset/Foundation/demo.bundle' }
$expectedBuilder = (Get-FileHash -LiteralPath (Join-Path $mirror $builder)).Hash.ToLowerInvariant()
$expectedShader = (Get-FileHash -LiteralPath (Join-Path $mirror $tmpShader)).Hash.ToLowerInvariant()
$expectedPackage = (Get-FileHash -LiteralPath $snapshotPath).Hash.ToLowerInvariant()
if ($bundleAudit.sourceSha256 -cne $expectedBuilder -or
    ($bundleAudit.sourceAssets | Where-Object path -CEQ $tmpShader).sha256 -cne $expectedShader -or
    ($bundleAudit.sourceAssets | Where-Object path -CEQ $packageAsset).sha256 -cne $expectedPackage) {
    throw 'Unity source audit did not identify the actual editor project and registry snapshot.'
}
$rejected = $false
try {
    & ./Tools/Content/Release.ps1 -Action Build -SourceRoot $other -Key "$staging/dev/private.key" -PayloadRoot "$staging/mirror-release" -Provenance $auditPath -Release "$staging/wrong-project-release" -Version 1 -SchemaVersion 3
} catch { $rejected = $_.Exception.Message -like '*Source hash mismatch*' }
if (-not $rejected -or (Test-Path -LiteralPath "$staging/wrong-project-release")) { throw 'An audit made in a different editor project was signed.' }
Write-Host 'Isolated editor assets, frozen registry inputs, signature and wrong-project rejection passed.'
Add-Content -LiteralPath (Join-Path $mirror 'Config/Tables/battle_skills.csv') -Value 'new rule'
$rejected = $false
try {
    & ./Tools/Content/PackageUnity.ps1 -BuildOutput $build -SourceRoot $mirror -Key "$staging/dev/private.key" -Release "$staging/wrong-rules"
} catch { $rejected = $_.Exception.Message -like '*Replay fingerprint*' }
if (-not $rejected) { throw 'The signer accepted rules changed since the Unity build.' }

Add-Content -LiteralPath $snapshotPath -Value 'tampered'
$rejected = $false
try {
    & ./Tools/Content/PackageUnity.ps1 -BuildOutput $build -Key "$staging/dev/private.key" -Release "$staging/bad-registry-release"
} catch { $rejected = $_.Exception.Message -like '*Package source hash mismatch*' }
if (-not $rejected -or (Test-Path "$staging/bad-registry-release")) { throw 'Tampered Unity registry source was accepted.' }


Add-Content "$packageDir/Foundation_foundation-1.bytes" 'tampered'
$rejected = $false
try {
    & ./Tools/Content/PackageUnity.ps1 -PackageDirectory $packageDir -Key "$staging/dev/private.key" -Release "$staging/bad-unity-release" -Version 43
} catch { $rejected = $_.Exception.Message -like '*manifest hash*' }
if (-not $rejected -or (Test-Path "$staging/bad-unity-release")) { throw 'Tampered YooAsset manifest was published.' }

[IO.File]::WriteAllBytes((Join-Path $packageDir 'Foundation_foundation-1.bytes'), [byte[]]::new(0))
Set-Content "$packageDir/Foundation_foundation-1.hash" '00000000' -NoNewline
$rejected = $false
try {
    & ./Tools/Content/PackageUnity.ps1 -PackageDirectory $packageDir -Key "$staging/dev/private.key" -Release "$staging/empty-unity-release" -Version 44
} catch { $rejected = $_.Exception.Message -like '*manifest is empty*' }
if (-not $rejected -or (Test-Path "$staging/empty-unity-release")) { throw 'Empty YooAsset manifest was published.' }
