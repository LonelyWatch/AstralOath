#requires -Version 7.4
# Receipt 是前版双端回执。返回预计临时字节数，按顺序构建时单端有构建、签名中间目录及签名发行三份，再预留 Unity 临时空间。
function Get-HotfixReserve($Receipt){
    return 3L * [long](($Receipt.platforms | Measure-Object -Property totalBytes -Maximum).Maximum) + 2GB
}

# Uri（Uri）为已确认的生产 HTTPS 文件地址。返回 byte[] 原文。仅在连接中断时最多补试两次。
function Read-PublicBytes([Uri]$Uri){
    for($attempt=1; $attempt -le 3; $attempt++){
        try {
            $reply=Invoke-WebRequest -Uri $Uri -ConnectionTimeoutSeconds 15 -OperationTimeoutSeconds 45 -MaximumRedirection 0 -Headers @{'Cache-Control'='no-cache'}
            break
        } catch [Net.Http.HttpRequestException] {
            $errorInfo=$_.Exception
            if($attempt -ge 3 -or $null -ne $errorInfo.StatusCode -or
               ($errorInfo.InnerException -isnot [IO.IOException] -and $errorInfo.InnerException -isnot [Net.Sockets.SocketException])){throw}
            Write-Warning "连接中断，将在 $attempt 秒后重试 $($Uri.AbsolutePath)（第 $($attempt+1)/3 次）。"
            Start-Sleep -Seconds $attempt
        }
    }
    if($reply.StatusCode -ne 200 -or $reply.RawContentLength -gt 4MB){throw "公网响应异常 $($Uri.AbsolutePath)"}
    return ,$reply.RawContentStream.ToArray()
}

# Settings 为本地打包设置。返回双端实际下发的三个文件及一致版本号，分版时中止。
function Get-PublicRelease($Settings){
    if($Settings.Development -or $Settings.DevelopmentHttp){throw '不能使用开发配置'}
    $sample=@{}
    foreach($name in 'Windows','AndroidEtc2'){
        $uri=[Uri]$Settings[$name].ManifestUrl
        if(!$uri.IsAbsoluteUri -or $uri.Scheme -cne 'https' -or $uri.UserInfo -or $uri.Query -or $uri.Fragment -or
           $uri.AbsolutePath -cne "/$name/manifest.json" -or $Settings[$name].SignatureUrl -cne [Uri]::new($uri,'manifest.sig').AbsoluteUri){
            throw "正式服地址不符合平台目录约定 $name"
        }
        foreach($file in 'manifest.json','manifest.sig','ReplayIdentity.json'){
            $sample["$name/$file"]=Read-PublicBytes ([Uri]::new($uri,$file))
        }
        $version=([Text.Encoding]::UTF8.GetString($sample["$name/manifest.json"])|ConvertFrom-Json).version
        if($version -cnotmatch '^[1-9][0-9]{0,9}$' -or ($sample.ContainsKey('version') -and $sample.version -ne $version)){throw '线上版本异常或双端未同步'}
        $sample.version=[int]$version
    }
    return $sample
}

# Sample 为双端公网结果，Receipt 为本机已验签的完整回执。返回 void，逐字节比对可信摘要。
function Assert-PublicRelease($Sample,$Receipt){
    if($Sample.version -ne $Receipt.contentVersion){throw "公网 R$($Sample.version) 与预期 R$($Receipt.contentVersion) 不同"}
    $index=@{}
    foreach($row in $Receipt.files){$index.Add($row.path,$row)}
    foreach($name in 'Windows','AndroidEtc2'){
        foreach($file in 'manifest.json','manifest.sig','ReplayIdentity.json'){
            $path="$name/$file"
            $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([byte[]]$Sample[$path]))
            if($hash -ine $index[$path].sha256 -or $Sample[$path].Length -ne $index[$path].size){throw "公网文件与已验签回执不符 $path"}
        }
    }
}

# Plan、Batch 分别为构建计划和完成回执，Previous 为线上版本回执。返回 void，只接受同规则同母包的双端完整热更。
function Assert-HotfixBatch($Plan,$Batch,$Previous){
    if($Plan.kind -cne 'Hot' -or $Batch.kind -cne 'Hot' -or $Batch.status -cne 'Verified' -or $Batch.targets.Count -ne 2 -or
       $Plan.texture -cne 'Etc2' -or $Plan.appVersion -cne $Previous.appVersion -or [long]$Plan.contentVersion -le [long]$Previous.contentVersion){
        throw '需要双端已验签、应用版本相同且资源号高于线上的热更批次'
    }
    foreach($name in 'Windows','AndroidEtc2'){
        $variant=if($name -eq 'Windows'){'Win64'}else{'Android-ETC2'}
        $target=@($Batch.targets | Where-Object variant -CEQ $variant)
        $former=@($Previous.platforms | Where-Object name -CEQ $name)
        if($target.Count -ne 1 -or $former.Count -ne 1 -or $target[0].contentVersion -ne $Plan.contentVersion -or
           $target[0].baselineId -cne $former[0].baselineId -or $target[0].archiveId -cne $Previous.archiveId){
            throw "平台、母包、资源号或战斗规则不兼容 $name"
        }
    }
}

# Directory 是本次独占的本地验包目录。Plan、Batch 和 Previous 为已比对的回执。返回 void，保留原始签名文件。
function New-HotfixDelivery([string]$Directory,$Plan,$Batch,$Previous){
    Assert-HotfixBatch $Plan $Batch $Previous
    $rows=[Collections.Generic.List[object]]::new()
    $platforms=[Collections.Generic.List[object]]::new()
    $sum=0L
    foreach($name in 'Windows','AndroidEtc2'){
        $base=($Previous.platforms|Where-Object name -CEQ $name).baselineId
        $target=$Batch.targets|Where-Object baselineId -CEQ $base
        $source=[IO.Path]::GetFullPath($target.release)
        $expected="$($target.variant)-v$($Plan.contentVersion)-"
        if([IO.Path]::GetDirectoryName($source) -ine [IO.Path]::GetFullPath("$PSScriptRoot/../../.artifacts/Releases") -or
           [IO.Path]::GetFileName($source) -cnotmatch "^$expected[a-f0-9]{32}$"){throw "非法发行目录 $name"}
        $manifest=[IO.File]::ReadAllText("$source/manifest.json")|ConvertFrom-Json
        $items=@($manifest.files)
        foreach($file in 'manifest.json','manifest.sig'){
            $items+=@{path=$file;size=[IO.FileInfo]::new("$source/$file").Length;sha256=(Get-FileHash -LiteralPath "$source/$file").Hash.ToLowerInvariant()}
        }
        $total=0L
        [void][IO.Directory]::CreateDirectory("$Directory/Content/$name/yooasset/Foundation")
        foreach($item in $items){
            if($item.path -cnotmatch '\A(?:manifest\.(?:json|sig)|ReplayIdentity\.json|yooasset/Foundation/[a-zA-Z0-9_-]{1,120}\.(?:bundle|bytes|version|hash))\z'){
                throw "不允许交付此路径 $($item.path)"
            }
            $path="$name/$($item.path)"
            New-Item -ItemType HardLink -Path "$Directory/Content/$path" -Target "$source/$($item.path)" -ErrorAction Stop |Out-Null
            $rows.Add([ordered]@{path=$path;size=$item.size;sha256=$item.sha256})
            $total+=$item.size
        }
        $sum+=$total
        $platforms.Add([ordered]@{name=$name;baselineId=$base;fileCount=$items.Count;totalBytes=$total})
    }
    $receipt=[ordered]@{formatVersion=1;appVersion=$Plan.appVersion;contentVersion=$Plan.contentVersion;archiveId=$Previous.archiveId
        fileCount=$rows.Count;totalBytes=$sum;platforms=$platforms;files=$rows}
    [IO.File]::WriteAllText("$Directory/Delivery.json",($receipt|ConvertTo-Json -Depth 10 -Compress),[Text.UTF8Encoding]::new($false))
}
