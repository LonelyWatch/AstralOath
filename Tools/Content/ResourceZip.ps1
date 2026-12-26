#requires -Version 7.4
# 按签名清单导出当前 Foundation 资源，或验证现有 ZIP。只需公开密钥，绝不解包或扫描玩家目录。
# Release、PublicKey、Destination (string) 是签名目录、公钥 PEM、目标 ZIP。Platform (string) 与 Version (long)
# 指定渠道及资源版本。BaselineId、ArchiveId (string) 来自构建收据。VerifyOnly、RequireZip64 (switch) 控制只读验收及大包约束。
# 返回 PSCustomObject，含 ZIP 的 SHA-256、字节数、平台、元数据指纹及条目数量。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory)][string]$PublicKey,
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidateSet('Windows','AndroidEtc2')][string]$Platform,
    [Parameter(Mandatory)][ValidateRange(1L,[long]::MaxValue)][long]$Version,
    [Parameter(Mandatory)][ValidatePattern('\A(?-i:[a-f0-9]{32})\z')][string]$BaselineId,
    [Parameter(Mandatory)][ValidatePattern('\A(?-i:[a-f0-9]{32})\z')][string]$ArchiveId,
    [switch]$VerifyOnly,
    [switch]$RequireZip64
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'

# Path (string) 为绝对路径，拒绝经过重解析点的文件或目录。无返回值。
function Assert-ResourcePath([string]$Path){
    for($item=$Path;$item;$item=[IO.Path]::GetDirectoryName($item)){
        if([IO.Path]::Exists($item) -and ([IO.File]::GetAttributes($item) -band [IO.FileAttributes]::ReparsePoint)){
            throw 'Linked resource paths are not allowed.'
        }
    }
}

# Path (string) 为绝对路径，Limit (long) 为最大字节数。返回 byte[] 原始文件，用于验签和解码。
function Read-ResourceBytes([string]$Path,[long]$Limit){
    Assert-ResourcePath $Path
    $inputFile=[IO.File]::OpenRead($Path)
    try{
        if($inputFile.Length -le 0 -or $inputFile.Length -gt $Limit){throw 'Invalid metadata length.'}
        $data=[byte[]]::new($inputFile.Length)
        $inputFile.ReadExactly($data,0,$data.Length)
        return ,$data
    }finally{$inputFile.Dispose()}
}

$root=[IO.Path]::GetFullPath($Release,$PWD.ProviderPath)
$target=[IO.Path]::GetFullPath($Destination,$PWD.ProviderPath)
$pemPath=[IO.Path]::GetFullPath($PublicKey,$PWD.ProviderPath)
$parent=[IO.Path]::GetDirectoryName($target)
$relative=[IO.Path]::GetRelativePath($root,$target)
if([IO.Path]::GetExtension($target) -ine '.zip' -or
    (!$VerifyOnly -and ([IO.Path]::Exists($target) -or (![IO.Path]::IsPathRooted($relative) -and !$relative.StartsWith('..'+[IO.Path]::DirectorySeparatorChar))))){
    throw 'Expected a fresh ZIP path outside the signed release.'
}
Assert-ResourcePath $target
$utf8=[Text.UTF8Encoding]::new($false,$true)
$raw=Read-ResourceBytes (Join-Path $root 'manifest.json') 1MB
$signature=Read-ResourceBytes (Join-Path $root 'manifest.sig') 8192
$pem=$utf8.GetString((Read-ResourceBytes $pemPath 16KB))
if($pem -cnotmatch '\A-----BEGIN PUBLIC KEY-----[a-zA-Z0-9+/=\r\n]+-----END PUBLIC KEY-----\s*\z'){throw 'A public PEM key is required.'}
$rsa=[Security.Cryptography.RSA]::Create()
try{
    $rsa.ImportFromPem($pem)
    if($rsa.KeySize -lt 2048 -or $signature.Length -ne $rsa.KeySize/8 -or
        !$rsa.VerifyData($raw,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){
        throw 'Invalid resource manifest signature.'
    }
}finally{$rsa.Dispose()}
$manifest=$utf8.GetString($raw)|ConvertFrom-Json -AsHashtable -Depth 16
if($manifest.version -isnot [long] -or $manifest.version -ne $Version -or
    $manifest.protocolVersion -isnot [long] -or $manifest.protocolVersion -ne 1 -or
    $manifest.schemaVersion -isnot [long] -or $manifest.schemaVersion -ne 3 -or
    $manifest.files -isnot [array] -or $manifest.files.Count -lt 5 -or $manifest.files.Count -gt 4096){
    throw 'Incompatible content schema or version.'
}
$items=[Collections.Generic.List[object]]::new()
$names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach($entry in @(@{path='manifest.json';data=$raw},@{path='manifest.sig';data=$signature})){
    $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($entry.data)).ToLowerInvariant()
    $items.Add(@{path=$entry.path;size=$entry.data.Length;sha256=$hash})
}
$manifestHash=$items[0].sha256
$wanted=@('ReplayIdentity.json','yooasset/Foundation/Foundation.version',
    "yooasset/Foundation/Foundation_foundation-$Version.bytes","yooasset/Foundation/Foundation_foundation-$Version.hash")
$total=$raw.LongLength+$signature.LongLength
foreach($row in $manifest.files){
    if($row.path -isnot [string] -or ($row.path -cnotin $wanted -and
        $row.path -cnotmatch '\Ayooasset/Foundation/[A-Za-z0-9_][A-Za-z0-9_-]{0,119}\.bundle\z') -or
        $row.path -match '/(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\.' -or !$names.Add($row.path) -or
        $row.size -isnot [long] -or $row.size -le 0 -or $row.size -gt 8GB -or
        $row.sha256 -isnot [string] -or $row.sha256 -cnotmatch '\A[a-f0-9]{64}\z'){
        throw 'Invalid Foundation file, size, checksum or duplicate path.'
    }
    $total+=$row.size
    $items.Add($row)
}
if($total -gt 32GB -or @($wanted|Where-Object {!$names.Contains($_)}).Count){throw 'Missing Foundation metadata or excessive payload.'}
# 只读复验也要先把来源元数据绑定到签名，否则替换本地母包标识就能让另一个平台的原始 ZIP 通过身份检查。
$metadata=@{}
foreach($name in $wanted[0],$wanted[1]){
    $row=$items|Where-Object path -CEQ $name
    $limit=if($name -ceq 'ReplayIdentity.json'){4096}else{128}
    $bytes=Read-ResourceBytes (Join-Path $root $name) $limit
    if($bytes.LongLength -ne $row.size -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ine $row.sha256){
        throw "Metadata does not match the signed checksum for $name."
    }
    $metadata[$name]=$utf8.GetString($bytes)
}
$identity=$metadata[$wanted[0]]|ConvertFrom-Json -AsHashtable
$native,$arch=if($Platform -eq 'Windows'){'StandaloneWindows64','x64'}else{'Android','ARM64'}
if($identity.baselineId -cne $BaselineId -or $identity.archiveId -cne $ArchiveId -or
    $identity.platform -cne $native -or $identity.architecture -cne $arch -or
    $identity.presentationContract -isnot [long] -or $identity.presentationContract -ne 2 -or
    $identity.presentationPackage -cne 'Foundation' -or $identity.packageVersion -cne "foundation-$Version" -or
    $metadata[$wanted[1]].Trim() -cne "foundation-$Version"){
    throw 'Wrong platform, version, rules or mother package.'
}

$pending=if($VerifyOnly){$target}else{$target+'.'+[guid]::NewGuid().ToString('N')+'.pending'}
$owned=$false
try{
    if(!$VerifyOnly){
        [void][IO.Directory]::CreateDirectory($parent)
        Assert-ResourcePath $parent
        $drive=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($parent))
        if($drive.IsReady -and $drive.AvailableFreeSpace -lt $total+8MB){throw 'Insufficient storage for resource ZIP.'}
        $stream=[IO.File]::Open($pending,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        $owned=$true
        try{
            $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$true,$utf8)
            try{
                foreach($row in $items){
                    $source=Join-Path $root $row.path
                    Assert-ResourcePath $source
                    $file=[IO.File]::OpenRead($source)
                    try{
                        if($file.Length -ne $row.size){throw "Size mismatch for $($row.path)"}
                        $member=$zip.CreateEntry($row.path,[IO.Compression.CompressionLevel]::NoCompression)
                        $member.LastWriteTime=[DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
                        $dest=$member.Open()
                        try{$file.CopyTo($dest,1MB)}finally{$dest.Dispose()}
                    }finally{$file.Dispose()}
                }
            }finally{$zip.Dispose()}
        }finally{$stream.Dispose()}
    }

    # 逐项回读成品，签名元数据和所有载荷均按原始字节计算摘要，验证后才公布文件名。
    $stream=[IO.File]::OpenRead($pending)
    try{
        $bytes=$stream.Length
        if($bytes -lt 42 -or $bytes -gt 32GB){throw 'Incompatible archive length.'}
        $stream.Position=$bytes-42
        $end=[byte[]]::new(42)
        $stream.ReadExactly($end,0,$end.Length)
        $zip64=[BitConverter]::ToUInt32($end,0) -eq 0x07064b50
        if([BitConverter]::ToUInt32($end,20) -ne 0x06054b50 -or (($RequireZip64 -or $total -ge 4GB) -and !$zip64)){
            throw 'Invalid ZIP end marker or missing ZIP64 locator.'
        }
        $stream.Position=0
        $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read,$true,$utf8)
        try{
            if($zip.Entries.Count -ne $items.Count){throw 'Unexpected ZIP file count.'}
            for($i=0;$i -lt $items.Count;$i++){
                $row=$items[$i]
                $member=$zip.Entries[$i]
                if($member.FullName -cne $row.path -or $member.Length -ne $row.size -or $member.CompressedLength -ne $row.size){
                    throw "Unexpected ZIP entry at $i."
                }
                $reader=$member.Open()
                try{$hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($reader))}finally{$reader.Dispose()}
                if($hash -ine $row.sha256){throw "ZIP hash mismatch for $($row.path)"}
            }
        }finally{$zip.Dispose()}
        $stream.Position=0
        $sha=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant()
    }finally{$stream.Dispose()}
    if(!$VerifyOnly){
        [IO.File]::Move($pending,$target)
        $owned=$false
    }
    [pscustomobject]@{file=[IO.Path]::GetFileName($target);platform=$Platform;version=$Version;baselineId=$BaselineId;
        archiveId=$ArchiveId;entries=$items.Count;bytes=$bytes;sha256=$sha;manifestSha256=$manifestHash;zip64=$zip64}
}finally{
    if($owned -and [IO.File]::Exists($pending)){
        Assert-ResourcePath $pending
        [IO.File]::Delete($pending)
    }
}
