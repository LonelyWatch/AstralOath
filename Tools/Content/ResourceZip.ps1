#requires -Version 7.4
# 按签名清单导出 Foundation 完整或增量资源，或验证现有 ZIP。只需公钥，不解包或扫描玩家目录。
# BaseRelease (string) 可选，传入同平台旧版签名目录时生成增量包，未指定时生成不含可选补丁的完整包。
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
    [switch]$RequireZip64,
    [ValidateNotNullOrEmpty()][string]$BaseRelease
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

# 读取并验签新或旧的资源清单。Source（string）为发布目录，Key（RSA）为受信公钥，Current（bool）指是否为目标版本。
# 输出 PSCustomObject，含签名条目原序、按路径查找的文件表、补丁和对应源/目标表、元数据及原始清单摘要。
function Read-ResourceList([string]$Source,[Security.Cryptography.RSA]$Key,[bool]$Current){
    $raw=Read-ResourceBytes (Join-Path $Source 'manifest.json') 1MB
    $signature=Read-ResourceBytes (Join-Path $Source 'manifest.sig') 8192
    if($signature.Length -ne $Key.KeySize/8 -or
        !$Key.VerifyData($raw,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)){
        throw 'Invalid resource manifest signature.'
    }
    $manifest=$utf8.GetString($raw)|ConvertFrom-Json -AsHashtable -Depth 16
    $number=$manifest.version
    if($number -isnot [long] -or $number -lt 1 -or ($Current -and $number -ne $Version) -or (!$Current -and $number -ge $Version) -or
        $manifest.protocolVersion -isnot [long] -or $manifest.protocolVersion -ne 1 -or
        $manifest.schemaVersion -isnot [long] -or $manifest.schemaVersion -ne 3 -or
        $manifest.files -isnot [array] -or $manifest.files.Count -lt 5 -or $manifest.files.Count -gt 4096){
        throw 'Incompatible content schema or version.'
    }
    $items=[Collections.Generic.List[object]]::new()
    $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $byPath=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $byTarget=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $patches=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach($entry in @(@{path='manifest.json';data=$raw},@{path='manifest.sig';data=$signature})){
        $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($entry.data)).ToLowerInvariant()
        $items.Add(@{path=$entry.path;size=$entry.data.Length;sha256=$hash})
    }
    $wanted=@('ReplayIdentity.json','yooasset/Foundation/Foundation.version',
        "yooasset/Foundation/Foundation_foundation-$number.bytes","yooasset/Foundation/Foundation_foundation-$number.hash")
    $bytesTotal=0L
    foreach($row in $manifest.files){
        if($row.path -isnot [string] -or $row.path -match '/(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\.' -or !$names.Add($row.path) -or
            $row.size -isnot [long] -or $row.size -le 0 -or $row.size -gt 8GB -or
            $row.sha256 -isnot [string] -or $row.sha256 -cnotmatch '\A[a-f0-9]{64}\z'){
            throw 'Invalid Foundation file, size, checksum or duplicate path.'
        }
        if($row.path -cmatch '\Ayooasset/Foundation/Delta_([a-f0-9]{32})_([a-f0-9]{32})\.bytes\z'){
            $from="yooasset/Foundation/$($Matches[1]).bundle"
            $to="yooasset/Foundation/$($Matches[2]).bundle"
            if($from -ceq $to -or $byTarget.ContainsKey($to)){throw 'Invalid or ambiguous patch route.'}
            $byTarget.Add($to,@{source=$from;file=$row})
            [void]$patches.Add($row.path)
        }elseif($row.path.StartsWith('yooasset/Foundation/Delta_',[StringComparison]::OrdinalIgnoreCase) -or
            ($row.path -cnotin $wanted -and $row.path -cnotmatch '\Ayooasset/Foundation/[A-Za-z0-9_][A-Za-z0-9_-]{0,119}\.bundle\z')){
            throw 'Unexpected Foundation payload path.'
        }
        $bytesTotal+=$row.size
        $items.Add($row)
        $byPath.Add($row.path,$row)
    }
    if($bytesTotal -gt 64GB -or @($wanted|Where-Object {!$byPath.ContainsKey($_)}).Count){
        throw 'Missing Foundation metadata or excessive signed payload.'
    }
    # 先读完整张表再核验目标，补丁可在其对应的完整文件之前出现。
    foreach($route in $byTarget.GetEnumerator()){
        if(!$byPath.ContainsKey($route.Key) -or $byPath[$route.Key].size -gt 128MB -or
           $route.Value.file.size -ge $byPath[$route.Key].size){throw 'Invalid patch target or non-saving patch.'}
    }

    # 来源元数据必须与签名完全一致，禁止替换本地母包标识。基线只要求同平台，可跨母包复用。
    $metadata=@{}
    foreach($name in $wanted[0],$wanted[1]){
        $row=$byPath[$name]
        $limit=if($name -ceq 'ReplayIdentity.json'){4096}else{128}
        $bytes=Read-ResourceBytes (Join-Path $Source $name) $limit
        if($bytes.LongLength -ne $row.size -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ine $row.sha256){
            throw "Metadata does not match the signed checksum for $name."
        }
        $metadata[$name]=$utf8.GetString($bytes)
    }
    $identity=$metadata[$wanted[0]]|ConvertFrom-Json -AsHashtable
    $native,$arch=if($Platform -eq 'Windows'){'StandaloneWindows64','x64'}else{'Android','ARM64'}
    if($identity.baselineId -cnotmatch '\A[a-f0-9]{32}\z' -or $identity.archiveId -cnotmatch '\A[a-f0-9]{32}\z' -or
        ($Current -and ($identity.baselineId -cne $BaselineId -or $identity.archiveId -cne $ArchiveId)) -or
        $identity.platform -cne $native -or $identity.architecture -cne $arch -or
        $identity.presentationContract -isnot [long] -or $identity.presentationContract -ne 2 -or
        $identity.presentationPackage -cne 'Foundation' -or $identity.packageVersion -cne "foundation-$number" -or
        $metadata[$wanted[1]].Trim() -cne "foundation-$number"){
        throw 'Wrong platform, version, rules or mother package.'
    }
    [pscustomobject]@{items=$items;files=$byPath;patches=$patches;targets=$byTarget;required=$wanted;hash=$items[0].sha256}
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
$pem=$utf8.GetString((Read-ResourceBytes $pemPath 16KB))
if($pem -cnotmatch '\A-----BEGIN PUBLIC KEY-----[a-zA-Z0-9+/=\r\n]+-----END PUBLIC KEY-----\s*\z'){throw 'A public PEM key is required.'}
$rsa=[Security.Cryptography.RSA]::Create()
try{
    $rsa.ImportFromPem($pem)
    if($rsa.KeySize -lt 2048){throw 'A 2048-bit or stronger RSA public key is required.'}
    $currentList=Read-ResourceList $root $rsa $true
    $prior=$null
    if($PSBoundParameters.ContainsKey('BaseRelease')){
        $basePath=[IO.Path]::GetFullPath($BaseRelease,$PWD.ProviderPath)
        $baseRelative=[IO.Path]::GetRelativePath($basePath,$target)
        if(!$VerifyOnly -and ![IO.Path]::IsPathRooted($baseRelative) -and !$baseRelative.StartsWith('..'+[IO.Path]::DirectorySeparatorChar)){
            throw 'Expected a fresh ZIP path outside the signed baseline.'
        }
        $prior=Read-ResourceList $basePath $rsa $false
    }
}finally{$rsa.Dispose()}

# 分两步选择载荷，以原清单顺序写入，始终保持 manifest.json 和 manifest.sig 原始字节不变。
$omit=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$selected=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
if($prior){
    foreach($row in $currentList.files.Values){
        if($row.path -cin $currentList.required -or $currentList.patches.Contains($row.path)){continue}
        if($prior.files.ContainsKey($row.path)){
            $previous=$prior.files[$row.path]
            if($previous.size -eq $row.size -and $previous.sha256 -ceq $row.sha256){
                [void]$omit.Add($row.path)
                continue
            }
        }
        if(!$currentList.targets.ContainsKey($row.path)){continue}
        $route=$currentList.targets[$row.path]
        if(!$prior.files.ContainsKey($route.source)){continue}
        # 可从旧共用包流式拆出多份小目标，单份目标及补丁仍按 128 MiB 上限检查。
        if($prior.files[$route.source].size -gt 320MB){throw 'Patch source exceeds the supported size.'}
        [void]$selected.Add($route.file.path)
        [void]$omit.Add($row.path)
    }
}
$manifestHash=$currentList.hash
$items=[Collections.Generic.List[object]]::new()
$total=0L
foreach($row in $currentList.items){
    if($omit.Contains($row.path) -or ($currentList.patches.Contains($row.path) -and !$selected.Contains($row.path))){continue}
    $total+=$row.size
    $items.Add($row)
}
if($total -gt 32GB){throw 'Excessive ZIP payload.'}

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
