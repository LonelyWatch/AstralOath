#requires -Version 7.4
# 无参数。仅使用临时测试密钥和本地合成数据，验证基线验签、跨包选择、补丁还原和签名入表。失败即抛出异常。
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repository=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
$package=Join-Path $repository 'Tools/Content/PackageUnity.ps1'
$testRoot=[IO.Path]::GetTempPath().TrimEnd('\','/')
$artifacts=Join-Path $repository '.artifacts'
$relative=[IO.Path]::GetRelativePath($artifacts,$testRoot)
if ([IO.Path]::IsPathRooted($relative) -or $relative -match '^\.\.(?:[\\/]|$)') { $testRoot=$artifacts }
$work=Join-Path $testRoot ('BundlePatch'+[guid]::NewGuid().ToString('N'))
$prefix='yooasset/Foundation/'

# Name（string）说明场景，Pattern（string）匹配预期错误，Request（scriptblock）为被测调用。无返回值。
function Assert-PatchRejection([string]$Name,[string]$Pattern,[scriptblock]$Request) {
    try { $null=& $Request } catch {
        if ($_.Exception.Message -notmatch $Pattern) { throw }
        Write-Host "PASS rejection $Name"
        return
    }
    throw "Accepted unsafe $Name"
}

# Name（string）是逻辑名，Hash（string）是包名，Length（long）为包大小，Paths（string[]）为资源路径。返回 hashtable 报告记录。
function New-TestBundle([string]$Name,[string]$Hash,[long]$Length,[string[]]$Paths) {
    return @{BundleName="$Name.bundle";FileName="$Hash.bundle";FileHash=$Hash;FileSize=$Length
        BundleContents=@(foreach($p in $Paths){@{AssetPath="Assets/$p"}})}
}

# Directory（string）为测试路径，Name（string）为逻辑名，Data（byte[]）为合成内容，Paths（string[]）为资源路径。返回 hashtable 报告记录。
function Write-TestBundle([string]$Directory,[string]$Name,[byte[]]$Data,[string[]]$Paths) {
    $hash=[Convert]::ToHexString([Security.Cryptography.MD5]::HashData($Data)).ToLowerInvariant()
    $row=New-TestBundle $Name $hash $Data.Length $Paths
    [IO.File]::WriteAllBytes((Join-Path $Directory $row.FileName),$Data)
    return $row
}

# Version（long）为资源版本，Rows（object[]）为包列表。返回 hashtable 模拟 YooAsset 报告。
function New-TestReport([long]$Version,[object[]]$Rows) {
    return @{Summary=@{BuildPackageName='Foundation';BuildPackageVersion="foundation-$Version";BuildTarget=19
        AllBundleTotalCount=$Rows.Count;AllBundleTotalSize=($Rows.FileSize | Measure-Object -Sum).Sum -as [long]};BundleInfos=$Rows}
}

Assert-PatchRejection 'missing report' 'BaseRelease and BaseReport' { & $package -BuildOutput $work -Release $work -Key 'test' -BaseRelease $work }
Assert-PatchRejection 'missing release' 'BaseRelease and BaseReport' { & $package -BuildOutput $work -Release $work -Key 'test' -BaseReport $work }
. "$PSScriptRoot/../Content/SourcePath.ps1"
. "$PSScriptRoot/../Content/BundlePatches.ps1"
$release=Join-Path $work ('releases/Win64-v87-'+('a'*32))
$reportPath=Join-Path $work ('b/Win64/hot-v87-'+('b'*32)+'/bundles/StandaloneWindows64/Foundation/foundation-87/Foundation_foundation-87.report')
$oldDir=Join-Path $release $prefix
$newDir=Join-Path $work "payload/$prefix"
$key=[Security.Cryptography.RSA]::Create(2048)
try {
    foreach ($dir in $oldDir,$newDir,([IO.Path]::GetDirectoryName($reportPath))) { [void][IO.Directory]::CreateDirectory($dir) }
    $samples=[byte[]]::new(96000)
    [Random]::new(30).NextBytes($samples)
    $old=Write-TestBundle $oldDir 'sounds' $samples @('Voice/a.ogg','Voice/b.ogg')
    $keep=Write-TestBundle $oldDir 'unchanged' $samples[0..1999] @('UI/keep.mat')
    [IO.File]::Copy((Join-Path $oldDir $keep.FileName),(Join-Path $newDir $keep.FileName))
    $part=Write-TestBundle $newDir 'part' $samples[0..45999] @('Voice/a.ogg')
    $tail=Write-TestBundle $newDir 'sounds' $samples[46000..95999] @('Voice/b.ogg')
    $baseReport=New-TestReport 87 @($old,$keep)
    $report=New-TestReport 88 @($part,$tail,$keep)
    [IO.File]::WriteAllText($reportPath,($baseReport|ConvertTo-Json -Depth 8))
    [IO.File]::WriteAllText("$release/ReplayIdentity.json",'{"presentationPackage":"Foundation","platform":"StandaloneWindows64","packageVersion":"foundation-87","architecture":"x64"}')
    [IO.File]::WriteAllText("$oldDir/Foundation.version",'foundation-87')
    $rows=@(foreach($path in 'ReplayIdentity.json',($prefix+'Foundation.version'),($prefix+$old.FileName),($prefix+$keep.FileName)) {
        $file=Join-Path $release $path
        @{path=$path;size=[IO.FileInfo]::new($file).Length;sha256=(Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant()}
    })
    $json=@{version=87;protocolVersion=1;schemaVersion=3;files=$rows}|ConvertTo-Json -Depth 6 -Compress
    $bytes=[Text.Encoding]::UTF8.GetBytes($json)
    [IO.File]::WriteAllBytes("$release/manifest.json",$bytes)
    [IO.File]::WriteAllBytes("$release/manifest.sig",$key.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1))
    [IO.File]::WriteAllText("$work/Test.pem",$key.ExportSubjectPublicKeyInfoPem())
    $arguments=@{Artifacts=$work;BaseRelease=$release;BaseReport=$reportPath;Key="$work/Test.pem";Version=88;Platform='StandaloneWindows64';ProtocolVersion=1}
    $buildRoot=Join-Path $work ('b/Win64/hot-v87-'+('b'*32))
    [void][IO.Directory]::CreateDirectory("$buildRoot/sources")
    $index=@{ reportSha256=(Get-FileHash -LiteralPath $reportPath).Hash.ToLowerInvariant() }
    [IO.File]::WriteAllText("$buildRoot/sources/package-sources.json",($index | ConvertTo-Json))
    $base=Read-BundlePatchBase @arguments
    [IO.File]::Delete("$buildRoot/sources/package-sources.json")
    $withoutIndex=Read-BundlePatchBase @arguments
    if ($withoutIndex.files.Count -ne $base.files.Count) { throw 'Legacy reports without hash index must still work.' }
    [IO.File]::WriteAllText("$buildRoot/sources/package-sources.json",($index | ConvertTo-Json))
    $argsBad=$arguments.Clone()
    $argsBad.BaseReport="$work/../bad.report"
    Assert-PatchRejection 'traversal' 'path' { Read-BundlePatchBase @argsBad }
    $argsBad=$arguments.Clone()
    $argsBad.Version=87
    Assert-PatchRejection 'rollback' 'older' { Read-BundlePatchBase @argsBad }
    $argsBad=$arguments.Clone()
    $argsBad.Platform='Android'
    Assert-PatchRejection 'cross-platform' 'platform|path' { Read-BundlePatchBase @argsBad }
    $altered=[IO.File]::ReadAllText($reportPath)
    [IO.File]::WriteAllText($reportPath,$altered.Replace('Voice/a.ogg','Voice/x.ogg'))
    Assert-PatchRejection 'tampered old asset mapping' 'match.*report|report.*match' { Read-BundlePatchBase @arguments }
    [IO.File]::Delete("$buildRoot/sources/package-sources.json")
    [IO.File]::WriteAllText($reportPath,$altered.Replace($old.FileHash,'e'*32))
    Assert-PatchRejection 'swapped base report' 'match|differ' { Read-BundlePatchBase @arguments }
    [IO.File]::WriteAllText($reportPath,$altered)
    if ((Get-FileHash -LiteralPath $reportPath).Hash -ine $index.reportSha256) { throw 'Fixture report not restored.' }
    $other=[Security.Cryptography.RSA]::Create(2048)
    try { [IO.File]::WriteAllText("$work/Other.pem",$other.ExportSubjectPublicKeyInfoPem()) } finally { $other.Dispose() }
    $argsBad=$arguments.Clone()
    $argsBad.Key="$work/Other.pem"
    Assert-PatchRejection 'wrong trust' 'signature' { Read-BundlePatchBase @argsBad }
    $report.Summary.BuildTarget=13
    Assert-PatchRejection 'wrong current report' 'report' { Assert-BundlePatchReport $report 'StandaloneWindows64' 88 }
    $report.Summary.BuildTarget=19
    Assert-BundlePatchReport $report 'StandaloneWindows64' 88
    $prior=@(
        New-TestBundle 'oversize' ('0'*32) (320MB+1) @('voice')
        New-TestBundle 'large' ('1'*32) 320MB @('voice')
        New-TestBundle 'anOldPanel' ('2'*32) 24000 @('common.ttf','panel')
        New-TestBundle 'shared' ('3'*32) 14000 @('common.ttf','font.asset','other')
        New-TestBundle 'target' ('4'*32) 20000 @('old')
        New-TestBundle 'unrelated' ('5'*32) 45000 @('unrelated')
        New-TestBundle 'ui' ('6'*32) 32000 @('common.ttf')
        New-TestBundle 'largeUI' ('7'*32) 67000 @('common.ttf')
    )
    $updated=@(
        New-TestBundle 'voice' ('a'*32) 128MB @('voice')
        New-TestBundle 'target' ('b'*32) 26000 @('common.ttf','font.asset','panel')
        New-TestBundle 'big' ('c'*32) (128MB+1) @('voice')
        New-TestBundle 'fontOnly' ('d'*32) 15000 @('common.ttf')
        $prior[5]
    )
    $pairs=@(Get-BundlePatchPairs $prior $updated $oldDir $newDir)
    $short=@($pairs | ForEach-Object { [IO.Path]::GetFileName($_.source)[0].ToString()+[IO.Path]::GetFileName($_.target)[0] })
    if (($short -join ',') -cne '1a,4b,2b,3b,3d,2d,6d') { throw "Invalid sources: $short" }
    $sourcePath='Assets/Game/Editor/FoundationBuilder.cs'
    $sourceHash=(Get-FileHash -LiteralPath (Join-Path $repository $sourcePath)).Hash.ToLowerInvariant()
    $audit=@(foreach ($b in $report.BundleInfos) {
        @{path=$prefix+$b.FileName;sourcePath=$sourcePath;origin='project';sourceSha256=$sourceHash;dependencies=@()}
    })
    $patches=@(New-BundlePatchEntries $base $report $work $audit)
    if ($patches.Count -ne 2) { throw "Expected two verified patches, got $($patches.Count)" }
    foreach ($p in $patches) {
        $output=Join-Path "$work/payload" $p.path
        if ($p.generatedBy -cne 'Tools/BundleDelta/BundleDelta.csproj' -or $p.baseVersion -ne 87 -or
            $p.basePath -cne ($prefix+$old.FileName) -or $p.dependencies.Count -ne 1 -or $p.targetPath -cne $p.dependencies[0] -or
            $p.targetPath -cnotin $audit.path -or [IO.FileInfo]::new($output).Length -ge 46000) { throw "Wrong patch provenance: $($p.path)" }
    }
    $options=@(@{saving=9;file='c'},@{saving=5;file='a'},@{saving=15;file='b'})
    if (((Select-BundlePatchSavings $options 4095).file -join ',') -cne 'b' -or @(Select-BundlePatchSavings $options 4096).Count) { throw 'Invalid release limit.' }
    # 只签本轮合成的三个小样本及两个补丁，验证生产签名器能接受单向依赖和来源字段，随后立即移除临时密钥。
    $signTool=Join-Path $repository 'Tools/Content/Release.ps1'
    $fixtureKey=Join-Path $work 'Ephemeral.pem'
    $signed=Join-Path $work 'SignedFixture'
    $auditPath=Join-Path $work 'provenance.json'
    [IO.File]::WriteAllText($auditPath,(@{files=($audit+$patches)}|ConvertTo-Json -Depth 8 -Compress))
    try {
        [IO.File]::WriteAllText($fixtureKey,$key.ExportPkcs8PrivateKeyPem())
        & $signTool -Action Build -Key $fixtureKey -PayloadRoot "$work/payload" -Provenance $auditPath -Release $signed -Version 88 -SchemaVersion 3
    } finally { [IO.File]::Delete($fixtureKey) }
    & $signTool -Action Verify -Key "$work/Test.pem" -Release $signed -SchemaVersion 3
    $manifest=[IO.File]::ReadAllText("$signed/manifest.json")|ConvertFrom-Json
    if ($manifest.files.Count -ne 5 -or @($manifest.files | Where-Object path -cin $patches.path).Count -ne 2) {
        throw 'Verified release is missing delta entries.'
    }
    Write-Host 'PASS verified baseline, boundaries, split reuse, font ranking, verified binary patches, audit and capacity'
} finally {
    $key.Dispose()
    if ([IO.Directory]::Exists($work) -and [IO.Path]::GetDirectoryName($work) -ieq $testRoot -and
        [IO.Path]::GetFileName($work) -cmatch '\ABundlePatch[a-f0-9]{32}\z') { [IO.Directory]::Delete($work,$true) }
}
