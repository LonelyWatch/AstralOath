#requires -Version 7.0
# 由 PackageUnity.ps1 在选用基线时加载。复用其 SourcePath 与 Release 规则，旧文件始终只读。

# Report（object）为构建报告，Platform（string）为 Unity 目标平台，Version（long）为签名版本。
# 校验可用于补丁配对的文件名、资产路径和统计信息。无返回值。
function Assert-BundlePatchReport($Report, [string]$Platform, [long]$Version) {
    $target = switch -CaseSensitive ($Platform) {
        'StandaloneWindows64' { 19 }
        'Android' { 13 }
        default { throw 'Unsupported patch platform.' }
    }
    $summary = $Report.Summary
    if ($summary.BuildPackageName -cne 'Foundation' -or $summary.BuildPackageVersion -cne "foundation-$Version" -or
        $summary.BuildTarget -ne $target -or $Report.BundleInfos -isnot [array] -or
        $Report.BundleInfos.Count -lt 1 -or $Report.BundleInfos.Count -gt 4092 -or
        $Report.BundleInfos.Count -ne $summary.AllBundleTotalCount) {
        throw 'Patch report does not match the platform, version or bundle count.'
    }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $files = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $total = 0L
    foreach ($bundle in $Report.BundleInfos) {
        if ($bundle.BundleName -isnot [string] -or $bundle.BundleName -cnotmatch '\A[A-Za-z0-9_][A-Za-z0-9_.-]*\.bundle\z' -or
            $bundle.FileName -isnot [string] -or $bundle.FileName -cnotmatch '\A[a-f0-9]{32}\.bundle\z' -or
            $bundle.FileHash -isnot [string] -or $bundle.FileName -cne ($bundle.FileHash + '.bundle') -or
            $bundle.FileSize -isnot [long] -or $bundle.FileSize -lt 1 -or $bundle.FileSize -gt 8GB -or
            -not $names.Add($bundle.BundleName) -or -not $files.Add($bundle.FileName) -or
            $bundle.BundleContents -isnot [array] -or $bundle.BundleContents.Count -lt 1) {
            throw 'Invalid or duplicate bundle in the patch report.'
        }
        $total += $bundle.FileSize
        $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($content in $bundle.BundleContents) {
            $asset = $content.AssetPath
            if ($asset -isnot [string] -or $asset -cnotmatch '\A(Assets|Packages)/[^\\:\p{Cc}]+\z' -or
                $asset -cmatch '/(?:\.{0,2})(?:/|\z)' -or -not $paths.Add($asset)) {
                throw 'Unsafe or duplicate asset path in the patch report.'
            }
        }
    }
    if ($total -ne $summary.AllBundleTotalSize) { throw 'Patch report size does not match its bundles.' }
}

# Artifacts（string）为本机归档根目录，BaseRelease、BaseReport（string）为基线发布目录和报告绝对路径，
# Key（string）沿用签名工具的密钥路径，Version（long）、Platform（string）、ProtocolVersion（int）来自新发布。
# 返回 hashtable，包含已验签的旧平台目录、版本、旧报告和按包名索引的签名条目。
function Read-BundlePatchBase([string]$Artifacts, [string]$BaseRelease, [string]$BaseReport, [string]$Key,
    [long]$Version, [string]$Platform, [int]$ProtocolVersion) {
    foreach ($path in $BaseRelease,$BaseReport) {
        if (-not [IO.Path]::IsPathFullyQualified($path) -or $path -match '(?:^|[\\/])\.{1,2}(?:[\\/]|\z)|[\\/]{2}') {
            throw 'Invalid absolute patch baseline path.'
        }
    }
    $releasePart = [IO.Path]::GetRelativePath($Artifacts,$BaseRelease).Replace('\','/')
    $reportPart = [IO.Path]::GetRelativePath($Artifacts,$BaseReport).Replace('\','/')
    if ($releasePart -cnotmatch '\A(?i:Releases)/(Win64|Android-ETC2|Android-ASTC)-v([1-9][0-9]*)-[a-f0-9]{32}\z') {
        throw 'Invalid patch release path.'
    }
    $variant = $Matches[1]
    $previous = [long]$Matches[2]
    $expectedPlatform = if ($variant -ceq 'Win64') { 'StandaloneWindows64' } else { 'Android' }
    if ($Platform -cne $expectedPlatform) { throw 'Incompatible patch platform.' }
    if ($previous -ge $Version) { throw 'Patch baseline must be older than this release.' }
    $expectedPath = "\Ab/$variant/(?:player|hot)-v$previous-[a-f0-9]{32}/bundles/$Platform/Foundation/foundation-$previous/Foundation_foundation-$previous\.report\z"
    if ($reportPart -cnotmatch $expectedPath) { throw 'Patch report path does not match its release.' }
    $manifestFile = Resolve-ContentSourceFile $Artifacts "$releasePart/manifest.json"
    $reportFile = Resolve-ContentSourceFile $Artifacts $reportPart
    if ([IO.FileInfo]::new($reportFile).Length -gt 24MB) { throw 'Oversized patch baseline report.' }
    # 旧版本可能尚无包来源索引。存在时必须比对全报告摘要，避免同名文件仍对应了另一组 AssetPath。
    $buildPart = ($reportPart -split '/bundles/',2)[0]
    $indexPath = "$buildPart/sources/package-sources.json"
    if (Test-Path -LiteralPath (Join-Path $Artifacts $indexPath)) {
        $indexFile = Resolve-ContentSourceFile $Artifacts $indexPath
        if ([IO.FileInfo]::new($indexFile).Length -gt 8MB) { throw 'Oversized patch source index.' }
        $record = [IO.File]::ReadAllText($indexFile) | ConvertFrom-Json
        if ($record.reportSha256 -isnot [string] -or
            $record.reportSha256 -cne (Get-FileHash -LiteralPath $reportFile).Hash.ToLowerInvariant()) {
            throw 'Patch report does not match the archived source index.'
        }
    }
    $report = [IO.File]::ReadAllText($reportFile) | ConvertFrom-Json
    Assert-BundlePatchReport $report $Platform $previous
    $root = [IO.Path]::GetDirectoryName($manifestFile)
    # 验签只使用当前密钥的公钥部分，元数据和存量文件均由同一验证器核查。
    & (Join-Path $PSScriptRoot 'Release.ps1') -Action Verify -Release $root -Key $Key -ProtocolVersion $ProtocolVersion -SchemaVersion 3
    $manifest = [IO.File]::ReadAllText($manifestFile) | ConvertFrom-Json
    $prefix = 'yooasset/Foundation/'
    $index = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $identity = $null
    $marker = $null
    foreach ($entry in $manifest.files) {
        if ($entry.path -ceq 'ReplayIdentity.json') { $identity = $entry }
        elseif ($entry.path -ceq ($prefix+'Foundation.version')) { $marker = $entry }
        elseif ($entry.path -match '\.bundle\z') {
            if ($entry.path -cnotmatch '\Ayooasset/Foundation/([a-f0-9]{32}\.bundle)\z') { throw 'Invalid signed bundle path.' }
            $index.Add($Matches[1],$entry)
        }
    }
    if ($manifest.version -ne $previous -or $index.Count -ne $report.BundleInfos.Count -or
        -not $identity -or $identity.size -gt 4096 -or -not $marker -or $marker.size -gt 128) {
        throw 'Signed release does not match the patch report.'
    }
    $replay = [IO.File]::ReadAllText((Join-Path $root $identity.path)) | ConvertFrom-Json
    if ($replay.platform -cne $Platform -or $replay.presentationPackage -cne 'Foundation' -or
        $replay.packageVersion -cne "foundation-$previous" -or
        [IO.File]::ReadAllText((Join-Path $root $marker.path)).Trim() -cne "foundation-$previous") {
        throw 'Signed platform or version does not match the patch report.'
    }
    foreach ($bundle in $report.BundleInfos) {
        if (-not $index.ContainsKey($bundle.FileName) -or $index[$bundle.FileName].size -ne $bundle.FileSize) {
            throw 'Patch report contains a bundle that does not match the signed release.'
        }
    }
    return @{ directory=(Join-Path $root $prefix); version=$previous; bundles=$report.BundleInfos; files=$index }
}

# Prior、Updated（object[]）依次为已校验的旧、新报告中的包记录，OldDir、NewDir（string）为包目录。
# 输出 source、target 绝对路径组成的配对对象。精确同名优先，再按共享资源数量、包大小差和文件名排序。
function Get-BundlePatchPairs([object[]]$Prior, [object[]]$Updated, [string]$OldDir, [string]$NewDir) {
    $byAsset = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $byName = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $reusable = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($old in $Prior) {
        [void]$reusable.Add($old.FileName)
        if ($old.FileSize -gt 320MB) { continue }
        $byName.Add($old.BundleName,$old)
        foreach ($asset in $old.BundleContents) {
            if (-not $byAsset.ContainsKey($asset.AssetPath)) {
                $byAsset.Add($asset.AssetPath,[Collections.Generic.List[object]]::new())
            }
            $byAsset[$asset.AssetPath].Add($old)
        }
    }
    foreach ($next in $Updated) {
        if ($reusable.Contains($next.FileName) -or $next.FileSize -gt 128MB -or $next.FileSize -le 1024) { continue }
        $scores = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
        foreach ($asset in $next.BundleContents) {
            if (-not $byAsset.ContainsKey($asset.AssetPath)) { continue }
            foreach ($old in $byAsset[$asset.AssetPath]) {
                $scores[$old.BundleName] = 1 + $scores[$old.BundleName]
            }
        }
        if ($byName.ContainsKey($next.BundleName)) { $scores[$next.BundleName] = [int]::MaxValue }
        if (-not $scores.Count) { continue }
        # 字体可能在十余个界面包中重复。相同命中数优先选与目标大小接近的包，且每个新包最多三条候选。
        $ranked = foreach ($name in $scores.Keys) {
            $old = $byName[$name]
            [pscustomobject]@{file=$old.FileName; score=$scores[$name]; gap=[Math]::Abs($old.FileSize-$next.FileSize)}
        }
        foreach ($choice in ($ranked | Sort-Object @{Expression='score';Descending=$true},gap,file -Top 3)) {
            @{source=(Join-Path $OldDir $choice.file);target=(Join-Path $NewDir $next.FileName)}
        }
    }
}

# Options（object[]）是自验成功的候选，EntryCount（int）为必要文件数。按节省字节从高到低输出可容纳项。
function Select-BundlePatchSavings([object[]]$Options, [int]$EntryCount) {
    if ($EntryCount -ge 4096) { return }
    $Options | Sort-Object @{Expression='saving';Descending=$true},file -Top (4096-$EntryCount)
}

# Base（hashtable）为验签后的基线，Report（object）为新报告，Work（string）为当前构建独占目录，
# Entries（object[]）为必须入表的来源记录。仅输出通过客户端同源解码自验的增量条目，供原有 Release 工具统一签名。
function New-BundlePatchEntries([hashtable]$Base, $Report, [string]$Work, [object[]]$Entries) {
    if ($Entries.Count -ge 4096) { return }
    $prefix = 'yooasset/Foundation/'
    $current = Join-Path $Work "payload/$prefix"
    $pairs = @(Get-BundlePatchPairs $Base.bundles $Report.BundleInfos $Base.directory $current)
    if (-not $pairs.Count) { return }
    $pairsPath = Join-Path $Work 'pairs.json'
    [IO.File]::WriteAllText($pairsPath,(ConvertTo-Json -InputObject $pairs -Compress))
    $repoRoot = [IO.Path]::GetFullPath("$PSScriptRoot/../..")
    $dotnet = Join-Path $repoRoot '.tools/dotnet/dotnet.exe'
    $project = 'Tools/BundleDelta/BundleDelta.csproj'
    $build = Join-Path $Work 'generator'
    $output = Join-Path $Work 'optional'
    & $dotnet build (Join-Path $repoRoot $project) -c Release --artifacts-path $build --nologo -v quiet -p:NuGetAudit=false |
        Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the local BundleDelta generator.' }
    $binary = @(Get-ChildItem -Path "$build/bin/BundleDelta/*/BundleDelta.dll" -File)
    if ($binary.Count -ne 1) { throw 'Missing or ambiguous BundleDelta generator.' }
    $result = & $dotnet $binary[0].FullName $pairsPath $output
    if ($LASTEXITCODE -ne 0) { throw 'Bundle patch generation or verification failed.' }
    $stats = $result | ConvertFrom-Json
    $files = @(Get-ChildItem -LiteralPath $output -Force)
    if ($stats.pairs -ne $pairs.Count -or $stats.kept -ne $files.Count -or $stats.verified -ne $files.Count) {
        throw 'Incomplete bundle patch verification.'
    }
    $allowed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($pair in $pairs) {
        $source = [IO.Path]::GetFileNameWithoutExtension($pair.source)
        $target = [IO.Path]::GetFileNameWithoutExtension($pair.target)
        [void]$allowed.Add("Delta_$($source)_$target.bytes")
    }
    $required = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($entry in $Entries) { $required.Add($entry.path,$entry) }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $options = @(foreach ($file in $files) {
        if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            -not $allowed.Contains($file.Name) -or $file.Name -cnotmatch '\ADelta_([a-f0-9]{32})_([a-f0-9]{32})\.bytes\z') {
            throw 'Unexpected bundle patch output.'
        }
        $old = $Base.files[$Matches[1]+'.bundle']
        $target = $prefix + $Matches[2] + '.bundle'
        $size = [IO.FileInfo]::new((Join-Path "$Work/payload" $target)).Length
        if (-not $seen.Add($target) -or -not $required.ContainsKey($target) -or
            $file.Length -lt 1 -or $file.Length -ge $size -or $size -gt 128MB) {
            throw 'Invalid bundle patch size or duplicate target.'
        }
        [pscustomobject]@{ file=$file.Name; saving=$size-$file.Length; old=$old; target=$target }
    })
    $retained = 0
    $saved = 0L
    # Release 的本地审计文件限 8 MiB。先为所有正式文件留足空间，再按实际 UTF-8 字节数装入可选记录。
    $used = [Text.Encoding]::UTF8.GetByteCount((@{files=$Entries} | ConvertTo-Json -Depth 8 -Compress))
    $generatorHash = (Get-FileHash -LiteralPath $binary[0].FullName).Hash.ToLowerInvariant()
    foreach ($choice in (Select-BundlePatchSavings $options $Entries.Count)) {
        $target = $required[$choice.target]
        # 旧文件只作为审计来源，不属于新版本的依赖图。正式文件不依赖补丁，完整包不必携带补丁。
        $row = [ordered]@{
            path=$prefix+$choice.file; origin=$target.origin; sourcePath=$target.sourcePath; sourceSha256=$target.sourceSha256
            dependencies=@($choice.target); targetPath=$choice.target; generatedBy=$project; generatorBinarySha256=$generatorHash
            baseVersion=$Base.version; basePath=$choice.old.path; baseSha256=$choice.old.sha256
        }
        $bytes = 1 + [Text.Encoding]::UTF8.GetByteCount(($row | ConvertTo-Json -Depth 8 -Compress))
        if ($used + $bytes -gt 8MB) { continue }
        [IO.File]::Move((Join-Path $output $choice.file),(Join-Path $current $choice.file))
        $used += $bytes
        $retained++
        $saved += $choice.saving
        $row
    }
    Write-Host "Bundle patches: $retained retained, $($stats.verified) verified, $saved bytes saved from version $($Base.version)."
}
