#requires -Version 7.4
# 在本机临时目录使用临时内存密钥与小样本，无参数。测试失败抛出异常，成功输出检查结果。
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath("$PSScriptRoot/../..")
$tool=Join-Path $repo 'Tools/Content/ResourceZip.ps1'
$work=Join-Path $repo ('.artifacts/ResourceZipTests/Run'+[guid]::NewGuid().ToString('N'))
$source=Join-Path $work 'Release'
$null=[IO.Directory]::CreateDirectory("$source/yooasset/Foundation")
$utf8=[Text.UTF8Encoding]::new($false,$true)
$baseline='b'*32
$archive='a'*32
$key=[Security.Cryptography.RSA]::Create(2048)
$arguments=@{Release=$source;PublicKey="$work/Trust.pem";Platform='Windows';Version=83;BaselineId=$baseline;ArchiveId=$archive}

# 用内存测试密钥重签小样本。Rows（object[]）为清单，Root（string）为输出目录，Version（long）为资源版本。无返回值。
function Set-TestManifest([object[]]$Rows,[string]$Root=$source,[long]$Version=83){
    $json=@{version=$Version;protocolVersion=1;schemaVersion=3;files=$Rows}|ConvertTo-Json -Depth 6 -Compress
    $raw=$utf8.GetBytes($json)
    [IO.File]::WriteAllBytes("$Root/manifest.json",$raw)
    [IO.File]::WriteAllBytes("$Root/manifest.sig",$key.SignData($raw,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1))
}
# 生成小型签名目录。Root（string）为临时目录，Version（long）为资源号，Bundles（IDictionary）为相对文件和样本文本。
# 输出 object[]，包含各项大小与实际摘要，供篡改和边界用例单独重签。
function New-ZipFixture([string]$Root,[long]$Version,[Collections.IDictionary]$Bundles){
    $null=[IO.Directory]::CreateDirectory("$Root/yooasset/Foundation")
    $id=if($Version -eq 87){'c'*32}else{$baseline}
    $data=[ordered]@{
        'ReplayIdentity.json'=(@{archiveId=$archive;baselineId=$id;presentationContract=2;presentationPackage='Foundation';
             platform='StandaloneWindows64';architecture='x64';packageVersion="foundation-$Version"}|ConvertTo-Json -Compress)
        'yooasset/Foundation/Foundation.version'="foundation-$Version"
        "yooasset/Foundation/Foundation_foundation-$Version.bytes"="manifest $Version"
        "yooasset/Foundation/Foundation_foundation-$Version.hash"="hash $Version"
    }
    foreach($part in $Bundles.GetEnumerator()){$data.Add($part.Key,$part.Value)}
    $list=@(foreach($part in $data.GetEnumerator()){
        $path=Join-Path $Root $part.Key
        if($part.Value -is [byte[]]){[IO.File]::WriteAllBytes($path,$part.Value)}
        else{[IO.File]::WriteAllText($path,$part.Value,$utf8)}
        @{path=$part.Key;size=[IO.FileInfo]::new($path).Length;sha256=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()}
    })
    Set-TestManifest $list $Root $Version
    return $list
}
# 逐项检查压缩包。Path（string）是 ZIP，Names（string[]）是预期的签名顺序，Manifest（string）指向原始签名清单。无返回值。
function Assert-ZipMembers([string]$Path,[string[]]$Names,[string]$Manifest){
    $z=[IO.Compression.ZipFile]::OpenRead($Path)
    try{
        if(($z.Entries.FullName -join '|') -cne ((@('manifest.json','manifest.sig')+$Names) -join '|')){throw "Wrong ZIP payload selection $Path"}
        $stream=$z.GetEntry('manifest.json').Open()
        try{
            if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -cne (Get-FileHash -LiteralPath $Manifest).Hash){
                throw 'The original signed manifest must remain intact.'
            }
        }finally{$stream.Dispose()}
    }finally{$z.Dispose()}
}
# Name（string）为场景名，Action（scriptblock）为必须失败的请求。成功拒绝后输出场景名。
function Assert-Rejection([string]$Name,[scriptblock]$Action){
    try{$null=& $Action}catch{Write-Host "PASS rejection $Name";return}
    throw "Unexpected acceptance: $Name"
}
try{
    [IO.File]::WriteAllText($arguments.PublicKey,$key.ExportSubjectPublicKeyInfoPem())
    $payload=[ordered]@{
        'ReplayIdentity.json'=(@{archiveId=$archive;baselineId=$baseline;presentationContract=2;presentationPackage='Foundation';platform='StandaloneWindows64';architecture='x64';packageVersion='foundation-83'}|ConvertTo-Json -Compress)
        'yooasset/Foundation/Foundation.version'='foundation-83'
        'yooasset/Foundation/Foundation_foundation-83.bytes'='sample manifest'
        'yooasset/Foundation/Foundation_foundation-83.hash'='1234abcd'
        'yooasset/Foundation/demo.bundle'=('payload'*200)
    }
    $rows=@(foreach($part in $payload.GetEnumerator()){
        $path=Join-Path $source $part.Key
        [IO.File]::WriteAllText($path,$part.Value,$utf8)
        @{path=$part.Key;size=[IO.FileInfo]::new($path).Length;sha256=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()}
    })
    [IO.File]::WriteAllText("$source/ignored.txt",'not a payload')
    Set-TestManifest $rows
    $zip="$work/Fixture.zip"
    $report=& $tool @arguments -Destination $zip
    $checked=& $tool @arguments -Destination $zip -VerifyOnly
    if($report.sha256 -cne $checked.sha256 -or $report.sha256 -ne (Get-FileHash -LiteralPath $zip).Hash -or $report.entries -ne 7){throw 'wrong ZIP checksum or entry count'}
    $file=[IO.Compression.ZipFile]::OpenRead($zip)
    try{
        if($file.Entries.Count -ne 7 -or $file.GetEntry('ignored.txt')){throw 'Unexpected ZIP layout'}
        foreach($name in @('manifest.json','manifest.sig')+$rows.path){
            $member=$file.GetEntry($name)
            if(!$member -or $member.Length -ne $member.CompressedLength){throw "Not stored: $name"}
        }
    }finally{$file.Dispose()}
    $data=[IO.File]::ReadAllBytes($zip)
    if(([BitConverter]::ToUInt16($data,6) -band 2048) -eq 0 -or [BitConverter]::ToUInt16($data,8) -ne 0){throw 'Expected UTF-8 and stored method'}
    Write-Host 'PASS signed manifest, exact entries, UTF-8 and stored payload'
    Assert-Rejection 'overwrite' { & $tool @arguments -Destination $zip }
    $other=$arguments.Clone();$other.Platform='AndroidEtc2'
    Assert-Rejection 'wrong platform' { & $tool @other -Destination "$work/Other.zip" }
    $other=$arguments.Clone();$other.BaselineId='d'*32
    Assert-Rejection 'wrong mother' { & $tool @other -Destination "$work/Other.zip" }
    $marker="$source/ReplayIdentity.json"
    [IO.File]::WriteAllText($marker,$payload['ReplayIdentity.json'].Replace($baseline,$other.BaselineId),$utf8)
    Assert-Rejection 'unsigned mother substitution on verification' { & $tool @other -Destination $zip -VerifyOnly }
    [IO.File]::WriteAllText($marker,$payload['ReplayIdentity.json'],$utf8)
    $data[48]=$data[48] -bxor 1
    [IO.File]::WriteAllBytes("$work/Corrupt.zip",$data)
    Assert-Rejection 'changed ZIP' { & $tool @arguments -Destination "$work/Corrupt.zip" -VerifyOnly }
    foreach($path in '../bad','yooasset/ReplayArchive/X.bundle','yooasset/Foundation/CON.bundle','yooasset/Foundation/DEMO.bundle'){
        Set-TestManifest ($rows+@(@{path=$path;size=1;sha256=('1'*64)}))
        Assert-Rejection $path { & $tool @arguments -Destination "$work/Other.zip" }
    }
    Set-TestManifest $rows
    [IO.File]::AppendAllText("$source/manifest.json",' ')
    Assert-Rejection 'invalid signature' { & $tool @arguments -Destination "$work/Other.zip" }
    Set-TestManifest $rows
    [IO.File]::WriteAllText("$source/yooasset/Foundation/demo.bundle",('invalid'*200))
    Assert-Rejection 'same-length corruption' { & $tool @arguments -Destination "$work/Other.zip" }
    if([IO.File]::Exists("$work/Other.zip") -or @(Get-ChildItem $work -Filter '*.pending').Count){throw 'Invalid archive was left behind'}
    $baseDir="$work/Source87"
    $newDir="$work/Source88"
    $prefix='yooasset/Foundation'
    $old='a'*32; $current='b'*32; $same='c'*32; $new='d'*32
    $part="$prefix/Delta_${old}_$current.bytes"
    $currentPath="$prefix/$current.bundle"
    $common="$prefix/$same.bundle"
    $ordinary="$prefix/$new.bundle"
    $prior=@(New-ZipFixture $baseDir 87 ([ordered]@{"$prefix/$old.bundle"='old'*150;$common='stable'}))
    # 补丁在目标之前。完整包排除补丁，差异包跳过复用项和补丁能还原的目标，顺序均跟随原清单。
    # ABD1 样本复制旧文件前 300 字节，再写入 300 字节新内容，目标共 600 字节。
    $patchData=[IO.MemoryStream]::new()
    try{
        foreach($field in @(0x31444241,450,600,2,300,0,-300)){$patchData.Write([BitConverter]::GetBytes([int]$field))}
        $patchData.Write($utf8.GetBytes('new'*100))
        $patchBytes=$patchData.ToArray()
    }finally{$patchData.Dispose()}
    $next=@(New-ZipFixture $newDir 88 ([ordered]@{$part=$patchBytes;$common='stable';$currentPath='old'*100+'new'*100;$ordinary='other'}))
    $arg=$arguments.Clone();$arg.Release=$newDir;$arg.Version=88
    $full="$work/Full.zip"
    $delta="$work/Delta.zip"
    $result=& $tool @arg -Destination $full
    Assert-ZipMembers $full ($next.path -cne $part) "$newDir/manifest.json"
    if($result.entries -ne 9 -or (& $tool @arg -Destination $full -VerifyOnly).sha256 -cne $result.sha256){throw 'Wrong filtered full ZIP receipt.'}
    $result=& $tool @arg -Destination $delta -BaseRelease $baseDir
    Assert-ZipMembers $delta (@($next[0..3].path)+$part+$ordinary) "$newDir/manifest.json"
    if($result.entries -ne 8 -or (& $tool @arg -Destination $delta -BaseRelease $baseDir -VerifyOnly).sha256 -cne $result.sha256){
        throw 'Wrong filtered delta ZIP receipt.'
    }
    Write-Host 'PASS signed optional patch, full/delta filtering, raw manifest and existing ZIP verification'
    $other="$work/Fallback"
    $null=New-ZipFixture $other 87 ([ordered]@{$common='stable'})
    $fallback="$work/Fallback.zip"
    $null=& $tool @arg -Destination $fallback -BaseRelease $other
    Assert-ZipMembers $fallback (@($next[0..3].path)+$currentPath+$ordinary) "$newDir/manifest.json"
    Write-Host 'PASS missing source falls back to full target'
    Assert-Rejection 'output inside source baseline' {& $tool @arg -Destination "$baseDir/Injected.zip" -BaseRelease $baseDir}
    Assert-Rejection 'delta masquerading as full' {& $tool @arg -Destination $delta -VerifyOnly}
    Assert-Rejection 'full masquerading as delta' {& $tool @arg -Destination $full -VerifyOnly -BaseRelease $baseDir}
    [IO.File]::AppendAllText("$baseDir/manifest.json",' ')
    Assert-Rejection 'invalid prior signature' {& $tool @arg -Destination "$work/Other.zip" -BaseRelease $baseDir}
    Set-TestManifest $prior $baseDir 87
    $sourceMarker="$baseDir/ReplayIdentity.json"
    $previousId=[IO.File]::ReadAllText($sourceMarker)
    [IO.File]::WriteAllText($sourceMarker,$previousId.Replace('StandaloneWindows64','Android'),$utf8)
    $foreign=$prior[0].Clone()
    $foreign.size=[IO.FileInfo]::new($sourceMarker).Length
    $foreign.sha256=(Get-FileHash -LiteralPath $sourceMarker).Hash.ToLowerInvariant()
    Set-TestManifest (@($foreign)+$prior[1..5]) $baseDir 87
    Assert-Rejection 'signed different-platform baseline' {& $tool @arg -Destination "$work/Other.zip" -BaseRelease $baseDir}
    [IO.File]::WriteAllText($sourceMarker,$previousId,$utf8)
    Set-TestManifest $prior $baseDir 87
    # 基线只提供签名文件索引。用索引的长度字段覆盖大源边界，无需为此测试真实创建数百 MiB 资源。
    $badSource=$prior[4].Clone()
    $badSource.size=320MB
    Set-TestManifest ($prior[0..3]+$badSource+$prior[5]) $baseDir 87
    $largeResult=& $tool @arg -Destination $delta -VerifyOnly -BaseRelease $baseDir
    if($largeResult.sha256 -cne $result.sha256){throw '320 MiB source should keep patch selection.'}
    Write-Host 'PASS 320 MiB source may support a small patch'
    $badSource.size=320MB+1
    Set-TestManifest ($prior[0..3]+$badSource+$prior[5]) $baseDir 87
    Assert-Rejection 'oversize source' {& $tool @arg -Destination "$work/Other.zip" -BaseRelease $baseDir}
    Set-TestManifest $prior $baseDir 87
    foreach($bad in $part.Replace('Delta_','delta_'),$part.Replace($old,$old.ToUpperInvariant()),$part.Replace($old,$current),
        $part.Replace($current,$old),$part.Replace($old,'a'*31),$part.Replace('.bytes','.bytes.old')){
        $changed=$next[4].Clone();$changed.path=$bad
        Set-TestManifest ($next[0..3]+$changed+$next[5..7]) $newDir 88
        Assert-Rejection $bad {& $tool @arg -Destination "$work/Other.zip"}
    }
    $reserved=$part.Replace('.bytes','.bundle')
    [IO.File]::WriteAllBytes("$newDir/$reserved",$patchBytes)
    $changed=$next[4].Clone();$changed.path=$reserved
    Set-TestManifest ($next[0..3]+$changed+$next[5..7]) $newDir 88
    Assert-Rejection 'reserved delta prefix as an ordinary bundle' {& $tool @arg -Destination "$work/Other.zip"}
    $duplicate=$next[4].Clone();$duplicate.path=$part.Replace($old,$new)
    Set-TestManifest ($next+$duplicate) $newDir 88
    Assert-Rejection 'multiple patches for a target' {& $tool @arg -Destination "$work/Other.zip"}
    $oversize=$next[4].Clone();$oversize.size=$next[6].size
    Set-TestManifest ($next[0..3]+$oversize+$next[5..7]) $newDir 88
    Assert-Rejection 'non-saving patch' {& $tool @arg -Destination "$work/Other.zip"}
    $oversize=$next[6].Clone();$oversize.size=128MB+1
    Set-TestManifest ($next[0..5]+$oversize+$next[7]) $newDir 88
    Assert-Rejection 'oversize destination' {& $tool @arg -Destination "$work/Other.zip"}
    Set-TestManifest $next $newDir 88
    $corrupt=$patchBytes.Clone();$corrupt[50]=$corrupt[50] -bxor 1
    [IO.File]::WriteAllBytes("$newDir/$part",$corrupt)
    Assert-Rejection 'changed patch contents' {& $tool @arg -Destination "$work/Other.zip" -BaseRelease $baseDir}
    [IO.File]::WriteAllBytes("$newDir/$part",$patchBytes)
    if([IO.File]::Exists("$work/Other.zip") -or @(Get-ChildItem $work -Filter '*.pending').Count){throw 'Invalid differential ZIP was left behind'}
    Write-Host "PASS resource ZIP checks in $work"
}finally{$key.Dispose()}
