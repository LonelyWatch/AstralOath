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

# Rows（object[]）为测试清单。用内存测试密钥重签小样本，无返回值。
function Set-TestManifest([object[]]$Rows){
    $json=@{version=83;protocolVersion=1;schemaVersion=3;files=$Rows}|ConvertTo-Json -Depth 6 -Compress
    $raw=$utf8.GetBytes($json)
    [IO.File]::WriteAllBytes("$source/manifest.json",$raw)
    [IO.File]::WriteAllBytes("$source/manifest.sig",$key.SignData($raw,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1))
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
    Write-Host "PASS resource ZIP checks in $work"
}finally{$key.Dispose()}
