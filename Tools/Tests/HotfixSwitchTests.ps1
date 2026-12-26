#requires -Version 7.4
# 无参数。运行隔离 Windows PowerShell 5.1 样本，返回文本结果。仅使用内存临时签名及测试替身，不启动真实程序。
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath("$PSScriptRoot\..\..")
$work=Join-Path $repo ('.artifacts\HotfixTests\Trial'+[guid]::NewGuid().ToString('N'))
$export=Join-Path $repo 'Tools\Hotfix\Export.ps1'
if(!(Test-Path $export)){throw '热更增量导出入口缺失'}
$launchCheck=@'
$ErrorActionPreference='Stop'
$state=Join-Path $PSScriptRoot '..\..\State'
foreach($name in 'Run.lock','Hotfix.lock'){
    [IO.File]::Open("$state\$name",'Open','ReadWrite','None').Dispose()
}
$v=([IO.File]::ReadAllText("$state\Delivery.json")|ConvertFrom-Json).contentVersion
[IO.File]::AppendAllText("$state\Started.txt","$v,")
'@
$verify=@'
$ErrorActionPreference='Stop'
if($args[0] -eq '--check-live'){exit 0}
if($args[0] -ne '--check-delivery' -or $args.Count -ne 3){exit 1}
$root=$args[1]
$rsa=New-Object Security.Cryptography.RSACryptoServiceProvider
try{
    $rsa.FromXmlString([IO.File]::ReadAllText($args[2]))
    foreach($platform in 'Windows','AndroidEtc2'){
        $folder="$root\Content\$platform"
        $raw=[IO.File]::ReadAllBytes("$folder\manifest.json")
        if(!$rsa.VerifyData($raw,'SHA256',[IO.File]::ReadAllBytes("$folder\manifest.sig"))){throw 'bad signature'}
        $mf=[IO.File]::ReadAllText("$folder\manifest.json")|ConvertFrom-Json
        foreach($row in $mf.files){
            if((Get-FileHash -LiteralPath "$folder\$($row.path)").Hash -ine $row.sha256){throw 'bad asset'}
        }
    }
}finally{$rsa.Dispose()}
exit 0
'@
$desktop="$work\Desktop"
$state="$work\State"
$server="$desktop\SampleLive"
$target="$work\Transfer"
$archive=[guid]::NewGuid().ToString('N')
$utf=[Text.UTF8Encoding]::new($false)
# path（string）为样本路径，value（object）为样本。返回 void。
function Write-Sample([string]$path,$value){
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    if($value -isnot [string]){$value=ConvertTo-Json -InputObject $value -Depth 12 -Compress}
    [IO.File]::WriteAllText($path,$value,$utf)
}
# path（string）为样本路径。返回 string，小写 SHA-256。
function Sample-Digest([string]$path){(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
$rsa=[Security.Cryptography.RSA]::Create(2048)
try{
    Write-Sample "$server\DeliveryKey.json" ($rsa.ToXmlString($false))
    Write-Sample "$server\TestHost.ps1" $verify
    Write-Sample "$server\Started.ps1" $launchCheck
    Write-Sample "$server\Start.cmd" '@"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0Started.ps1"'
    $hostLines=foreach($entry in 'DeliveryKey.json','TestHost.ps1','Started.ps1','Start.cmd'){"$(Sample-Digest "$server\$entry")  $entry"}
    Write-Sample "$server\Files.sha256" ($hostLines -join [Environment]::NewLine)
    foreach($file in 'Data\auto.cnf','Instance.txt','Run.lock','Settings.fixture','Admin.fixture'){Write-Sample "$state\$file" 'unchanged'}
    $baselines=@{Windows=[guid]::NewGuid().ToString('N');AndroidEtc2=[guid]::NewGuid().ToString('N')}
    foreach($version in 101,107,108){
        $rows=@()
        $platforms=@()
        $dir=if($version -eq 101){$state}elseif($version -eq 107){"$work\Release"}else{"$work\Release108"}
        foreach($channel in 'Windows','AndroidEtc2'){
            $baseline=$baselines[$channel]
            $native=if($channel -eq 'Windows'){'StandaloneWindows64'}else{'Android'}
            $folder="$dir\Content\$channel"
            Write-Sample "$folder\ReplayIdentity.json" @{baselineId=$baseline;archiveId=$archive;packageVersion="foundation-$version";platform=$native}
            Write-Sample "$folder\yooasset\Foundation\Shared.bundle" "sample-$channel"
            Write-Sample "$folder\yooasset\Foundation\Delta.bundle" "new-$channel-$([Math]::Min($version,107))"
            $files=foreach($path in 'ReplayIdentity.json','yooasset/Foundation/Shared.bundle','yooasset/Foundation/Delta.bundle'){
                @{path=$path;size=(Get-Item "$folder\$path").Length;sha256=(Sample-Digest "$folder\$path")}
            }
            Write-Sample "$folder\manifest.json" @{version=$version;protocolVersion=1;schemaVersion=3;files=$files}
            [IO.File]::WriteAllBytes("$folder\manifest.sig",$rsa.SignData([IO.File]::ReadAllBytes("$folder\manifest.json"),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1))
            foreach($file in Get-ChildItem $folder -File -Recurse){
                $rows+=@{path="$channel/$([IO.Path]::GetRelativePath($folder,$file.FullName).Replace('\','/'))";size=$file.Length;sha256=(Sample-Digest $file.FullName)}
            }
            $platforms+=@{name=$channel;baselineId=$baseline}
        }
        Write-Sample "$dir\Delivery.json" @{formatVersion=1;appVersion='0.4.1';contentVersion=$version;archiveId=$archive;fileCount=$rows.Count;files=$rows;platforms=$platforms}
    }
}finally{$rsa.Dispose()}
$oldHash=Sample-Digest "$state\Delivery.json"
$options=@{PreviousDelivery="$state\Delivery.json";ReleaseRoot="$work\Release";Output=$target;HostFolder='SampleLive';HostDigest=(Sample-Digest "$server\Files.sha256")}
$original=[IO.File]::ReadAllText("$work\Release\Delivery.json")
foreach($field in 'baseline','rules','app','older','unsafe'){
    $receipt=$original|ConvertFrom-Json
    switch($field){
        'baseline' {$receipt.platforms[0].baselineId=[guid]::NewGuid().ToString('N')}
        'rules' {$receipt.archiveId=[guid]::NewGuid().ToString('N')}
        'app' {$receipt.appVersion='9.9.9'}
        'older' {$receipt.contentVersion=101}
        'unsafe' {$receipt.files[0].path='Windows/../bad'}
    }
    Write-Sample "$work\Release\Delivery.json" $receipt
    $rejected=$false
    try{ & $export @options }catch{$rejected=$true}
    if(!$rejected -or (Test-Path $target)){throw "Invalid $field accepted"}
    "PASS rejected $field"
}
Write-Sample "$work\Release\Delivery.json" $original
& $export @options
if(@(Get-ChildItem "$target\Payload" -File).Count -ne 8){throw 'Unexpected delta size'}
foreach($entry in 'Preflight.cmd','Apply.cmd','Rollback.cmd'){if(!(Test-Path "$target\$entry")){throw 'Entry missing'}}
$switch=[IO.File]::ReadAllText("$target\Switch.ps1").Replace('[Environment]::GetFolderPath("DesktopDirectory")',"'$desktop'").Replace('[IO.Path]::Combine([Environment]::GetFolderPath("CommonApplicationData"),"AstralOathLive")',"'$state'")
$switch=$switch.Replace('@(7728,7729,13384)','@()').Replace('$lines.Length -ne 467','$lines.Length -ne 4').Replace('StageHost.exe','TestHost.ps1')
if($switch.Contains('StageHost.exe') -or !$switch.Contains("'$desktop'") -or !$switch.Contains("'$state'") -or $switch.Contains('GetFolderPath')){throw 'Isolation failed'}
# mode（string）为动作，expect（bool）为预期成功与否，sourceText（string）为脚本正文，label（string）为测试名。返回文本。
function Test-Action([string]$mode,[bool]$expect,[string]$sourceText,[string]$label) {
    [IO.File]::WriteAllText("$target\Trial.ps1",$sourceText,[Text.UTF8Encoding]::new($true))
    $out=& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "$target\Trial.ps1" -Mode $mode 2>&1
    if(($LASTEXITCODE -eq 0) -ne $expect){throw "Unexpected $label result $out"}
    "PASS $label"
}
$lock=[IO.File]::Open("$state\Run.lock",'Open','ReadWrite','None')
try{
    Test-Action Apply $false $switch 'running host blocks apply'
    $sample=[IO.File]::Open("$state\Content\Windows\yooasset\Foundation\Shared.bundle",'Open','ReadWrite','None')
    try{Test-Action Preflight $true $switch 'preflight with active game and mounted file locked'}finally{$sample.Dispose()}
    if(Test-Path "$state\R107Pending\Content\Windows\yooasset\Foundation\Shared.bundle"){throw 'Used live assets during preflight'}
}finally{$lock.Dispose()}
Test-Action Apply $false ($switch.Replace('in @()','in @(0)') -replace 'foreach\(\$p in \[Net.NetworkInformation.*\)\{','foreach($p in @([pscustomobject]@{Port=0})){') 'port conflict'
$payload=(Get-ChildItem "$target\Payload" -File|Select-Object -First 1).FullName
[IO.File]::Move($payload,"$work\Hidden")
try{Test-Action Apply $false $switch 'reject incomplete transfer'}finally{[IO.File]::Move("$work\Hidden",$payload)}
$file="$server\Files.sha256"
$keep=[IO.File]::ReadAllBytes($file)
try{
    Write-Sample $file 'wrong host'
    Test-Action Apply $false $switch 'reject program digest mismatch'
}finally{[IO.File]::WriteAllBytes($file,$keep)}
$file="$target\Delivery.json"
$keep=[IO.File]::ReadAllBytes($file)
try{
    Write-Sample $file 'bad receipt'
    Test-Action Preflight $false $switch 'reject delivery digest mismatch'
}finally{[IO.File]::WriteAllBytes($file,$keep)}
$fault=$switch.Replace('# after-content', "throw 'injected'")
Test-Action Apply $false $fault 'fault during switch'
if((Sample-Digest "$state\Delivery.json") -ne $oldHash -or !(Test-Path "$state\Content\Windows\manifest.json") -or !(Test-Path "$state\R101BeforeR107") -or (Test-Path "$state\HotfixChange.txt")){throw 'Automatic restore failed'}
$candidate="$state\R107Pending\Content\Windows\manifest.sig"
$valid=[IO.File]::ReadAllBytes($candidate)
try{
    [IO.File]::WriteAllBytes($candidate,[byte[]]::new($valid.Length))
    Test-Action Apply $false $switch 'tampered delta'
}finally{[IO.File]::WriteAllBytes($candidate,$valid)}
$candidate="$state\Content\Windows\manifest.sig"
$valid=[IO.File]::ReadAllBytes($candidate)
try{
    [IO.File]::WriteAllBytes($candidate,[byte[]]::new($valid.Length))
    Test-Action Apply $false $switch 'invalid signature'
}finally{[IO.File]::WriteAllBytes($candidate,$valid)}
Test-Action Apply $false ($switch.Replace('# after-content', 'exit 67')) 'interruption'
if(!(Test-Path "$state\HotfixChange.txt") -or (Test-Path "$state\Delivery.json")){throw 'Lost simulated interruption'}
Test-Action Apply $false $switch 'recover on retry'
if((Sample-Digest "$state\Delivery.json") -ne $oldHash -or (Test-Path "$state\HotfixChange.txt")){throw 'Interrupted transaction recovery failed'}
if(Test-Path "$state\Started.txt"){throw 'Started before success'}
Test-Action Apply $true $switch 'activate R107'
if([IO.File]::ReadAllText("$state\Started.txt") -cne '107,'){throw 'Did not start R107 after releasing locks'}
if(@((Get-Item "$state\Content\Windows\yooasset\Foundation\Shared.bundle").LinkType) -notcontains 'HardLink'){throw 'Shared resource was not linked'}
if((Sample-Digest "$state\Delivery.json") -ne (Sample-Digest "$target\Delivery.json")){throw 'Delivery not activated'}
Test-Action Apply $false $switch 'reject repeated apply'
Test-Action Rollback $false $fault 'recover interrupted rollback'
if((Sample-Digest "$state\Delivery.json") -ne (Sample-Digest "$target\Delivery.json")){throw 'Rollback fault failed to restore R107'}
Test-Action Rollback $true $switch 'restore R101'
if((Sample-Digest "$state\Delivery.json") -ne $oldHash){throw 'Manual rollback failed'}
foreach($file in 'Data\auto.cnf','Instance.txt','Settings.fixture','Admin.fixture'){if([IO.File]::ReadAllText("$state\$file") -cne 'unchanged'){throw 'State changed'}}
if([IO.File]::ReadAllText("$state\Started.txt") -cne '107,101,'){throw 'Wrong launch count after rollback'}
Write-Output 'PASS isolated R101 to R107 and rollback with temporary signature verifier, state unchanged.'

# 运行中的服务保持独占锁，读旧文件的客户端不可被中断。测试替身只在看到原子指针后确认。
Write-Sample "$state\Applied.txt" '101'
Test-Action Apply $false $switch 'stale acknowledgment without running server'
$options108=$options.Clone()
$options108.PreviousDelivery="$work\Release\Delivery.json"
$options108.ReleaseRoot="$work\Release108"
$options108.Output="$work\Transfer108"
& $export @options108 -OnlineOnly
if(Test-Path "$work\Transfer108\Rollback.cmd"){throw 'Online packages cannot offer rollback'}
$switch108=[IO.File]::ReadAllText("$work\Transfer108\Switch.ps1").Replace('[Environment]::GetFolderPath("DesktopDirectory")',"'$desktop'").Replace('[IO.Path]::Combine([Environment]::GetFolderPath("CommonApplicationData"),"AstralOathLive")',"'$state'")
$switch108=$switch108.Replace('$lines.Length -ne 467','$lines.Length -ne 4').Replace('StageHost.exe','TestHost.ps1')
if($switch108.Contains('GetFolderPath') -or !$switch108.Contains("'True' -ceq 'True'")){throw 'Online-only export missing'}
$running=[IO.File]::Open("$state\Run.lock",'Open','ReadWrite','None')
$reader=[IO.File]::OpenRead("$state\Content\Windows\yooasset\Foundation\Delta.bundle")
try {
    Test-Action Preflight $true $switch 'online preflight'
    Test-Action Rollback $false $switch 'online downgrade refused'
    $active="$state\Active.txt"
    $withoutFileHash=$switch.Replace('function Assert-Sum(', "function Get-FileHash { throw 'missing optional module' }`nfunction Assert-Sum(")
    Test-Action Preflight $true $withoutFileHash 'online launcher without Get-FileHash'
    if(Test-Path $active){throw 'Preflight activated a release'}
    $watch=Start-ThreadJob -ArgumentList $state -ScriptBlock {
        param($root)
        for($i=0;$i -lt 100;$i++){
            if([IO.File]::Exists("$root\Active.txt") -and [IO.File]::ReadAllText("$root\Active.txt") -ceq '107'){
                if(![IO.File]::Exists("$root\Releases\R107\Delivery.json")){throw 'Partial release visible'}
                [IO.File]::WriteAllText("$root\Applied.txt",'107')
                return
            }
            Start-Sleep -Milliseconds 100
        }
        throw 'No release switch'
    }
    try { Test-Action Apply $true $switch 'hot publish with active downloads and service lock' }
    finally { $watch | Stop-Job; $watch | Remove-Job }
    if([IO.File]::ReadAllText($active) -cne '107' -or (Sample-Digest "$state\Delivery.json") -cne $oldHash -or
       (Sample-Digest "$state\Releases\R107\Delivery.json") -cne (Sample-Digest "$target\Delivery.json") -or
       [IO.File]::ReadAllText("$state\Started.txt") -cne '107,101,' -or $reader.ReadByte() -lt 0){throw 'Live publish disturbed original server'}
    Test-Action Apply $true $switch 'repeat after successful online activation'
    $target=$options108.Output
    Test-Action Apply $false ($switch108.Replace('TotalSeconds -lt 90','TotalSeconds -lt 1')) 'unconfirmed switch cannot report success'
    if([IO.File]::ReadAllText($active) -cne '108' -or [IO.File]::ReadAllText("$state\Applied.txt") -cne '107' -or
       [IO.File]::ReadAllText("$state\Releases\R108\Content\Windows\yooasset\Foundation\Delta.bundle") -cne 'new-Windows-107'){throw 'Publication did not link the most recent release'}
    Test-Action Apply $false $switch 'cannot overwrite unconfirmed newer release'
    Write-Sample "$state\Applied.txt" '108'
    Test-Action Apply $true $switch108 'late acknowledgment on subsequent release'
    if([IO.File]::ReadAllText("$state\Started.txt") -cne '107,101,'){throw 'Online release restarted service'}
} finally { $reader.Dispose();$running.Dispose() }
