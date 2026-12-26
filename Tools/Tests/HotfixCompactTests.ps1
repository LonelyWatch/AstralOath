#requires -Version 7.4
# 无参数。返回 string 测试记录。仅将脚本复制到独立临时工程，不读取现有发行包。
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath("$PSScriptRoot\..\..")
$work=Join-Path $repo ('.artifacts\HotfixCompactTests\Trial'+[guid]::NewGuid().ToString('N'))
$art="$work\.artifacts"
$script="$work\Tools\Hotfix\Compact.ps1"
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($script))
[IO.File]::Copy("$repo\Tools\Hotfix\Compact.ps1",$script)
$baselineId=[guid]::NewGuid().ToString('N')
$base="$art\Releases\Win64-v15-$([guid]::NewGuid().ToString('N'))"
$oldName='1'*32+'.bundle'
$shared='2'*32+'.bundle'
$delta='3'*32+'.bundle'
# path（string）为独立样本路径，value（object）为正文或对象。返回 void，写入无 BOM UTF8。
function Write-Sample([string]$path,$value){
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    if($value -isnot [string]){$value=ConvertTo-Json -InputObject $value -Depth 8 -Compress}
    [IO.File]::WriteAllText($path,$value)
}
# path（string）为样本文件路径。返回 string，文件的 SHA-256 摘要。
function Sample-Hash([string]$path){ (Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() }
# source（string）和 target（string）为样本路径。返回 bool，检查两个名称是否打开同一文件。
function Test-SharedSample([string]$source,[string]$target){
    [IO.File]::OpenRead($target).Dispose()
    $lock=[IO.File]::Open($source,'Open','Read','None')
    try{[IO.File]::OpenRead($target).Dispose();return $false}
    catch [IO.IOException]{return ($_.Exception.HResult -band 0xffff) -eq 32}
    finally{$lock.Dispose()}
}
# root（string）为样本目录，version（int）为版本号，name（string）为复用文件名。返回 void，写入清单和三个样本。
function Write-Release([string]$root,[int]$version,[string]$name){
    Write-Sample "$root\ReplayIdentity.json" @{platform='StandaloneWindows64';baselineId=$baselineId;packageVersion="foundation-$version"}
    Write-Sample "$root\yooasset\Foundation\$name" 'same'
    Write-Sample "$root\yooasset\Foundation\$delta" "from-$version"
    Write-Sample "$root\yooasset\Foundation\Foundation.version" "foundation-$version"
    $entries=foreach($p in 'ReplayIdentity.json',"yooasset/Foundation/$name","yooasset/Foundation/$delta",'yooasset/Foundation/Foundation.version'){
        @{path=$p;size=[IO.FileInfo]::new("$root\$p").Length;sha256=(Sample-Hash "$root\$p")}
    }
    Write-Sample "$root\manifest.json" @{version=$version;schemaVersion=3;files=$entries}
}
Write-Release $base 15 $oldName
foreach($case in 'release','baseline','staging','build','receipt','provenance','version','partial','unverified','fresh','empty','no-build'){
    $release="$art\Releases\Win64-v16-$([guid]::NewGuid().ToString('N'))"
    $run="$art\QuickPackage\Run$([guid]::NewGuid().ToString('N'))"
    $build="$art\b\Win64\hot-v16-$([guid]::NewGuid().ToString('N'))"
    $scratch="$art\unity-content-$([guid]::NewGuid().ToString('N'))"
    $src="$release\yooasset\Foundation"
    $temp="$scratch\payload\yooasset\Foundation"
    $package='bundles/StandaloneWindows64/Foundation/foundation-16'
    $copy="$build\$package"
    Write-Release $release 16 $shared
    $digest=Sample-Hash "$release\manifest.json"
    Write-Sample "$scratch\provenance.json" '{}'
    Write-Sample "$run\Win64Sign.log" ("Signed release 16 at $($release.ToLowerInvariant())"+[Environment]::NewLine+"Unity build provenance: $scratch\provenance.json")
    Write-Sample "$run\Win64Verify.log" 'Verified release 16'
    Write-Sample "$build\package.complete.json" @{contentVersion=16;baselineId=$baselineId;packageDirectory=$package}
    foreach($dir in $temp,$copy){
        Write-Sample "$dir\Foundation.version" 'marker'
        if($dir -eq $temp -and $case -eq 'empty'){continue}
        [IO.File]::Copy("$src\$shared","$dir\$shared")
        if($dir -ne $temp -or $case -ne 'partial'){[IO.File]::Copy("$src\$delta","$dir\$delta")}
    }
    $argsList=@{Release=$release;BaselineContent=$base;SignLog="$run\Win64Sign.log"}
    switch($case){
        'release'{Write-Sample "$src\$delta" 'from-99'}
        'baseline'{Write-Sample "$base\yooasset\Foundation\$oldName" 'fake'}
        'staging'{Write-Sample "$temp\$delta" 'from-99'}
        'build'{Write-Sample "$copy\$delta" 'from-99'}
        'receipt'{Write-Sample "$build\package.complete.json" @{contentVersion=16;baselineId=$baselineId;packageDirectory='../outside'}}
        'provenance'{Write-Sample "$run\Win64Sign.log" ("Signed release 16 at $release"+[Environment]::NewLine+"Unity build provenance: $art\outside\provenance.json")}
        'version'{Write-Sample "$run\Win64Sign.log" ("Signed release 18 at $release"+[Environment]::NewLine+"Unity build provenance: $scratch\provenance.json")}
        'unverified'{Write-Sample "$run\Win64Verify.log" 'failed'}
    }
    if($case -in 'fresh','build','receipt'){$argsList.BuildOutput=$build}
    $success=$case -in 'fresh','empty','no-build'
    try{ & $script @argsList; if(!$success){throw "not rejected $case"} }
    catch{if($success -or $_.Exception.Message -eq "not rejected $case"){throw}}
    if($case -eq 'baseline'){Write-Sample "$base\yooasset\Foundation\$oldName" 'same'}
    if((Sample-Hash "$release\manifest.json") -cne $digest){throw 'manifest changed'}
    if(((Get-Item -LiteralPath "$src\$shared").LinkType -eq 'HardLink') -ne $success){throw "unexpected release replacement $case"}
    if(!$success){"PASS rejected $case";continue}
    if(!(Test-SharedSample "$src\$shared" "$base\yooasset\Foundation\$oldName")){throw 'wrong baseline link'}
    if($case -ne 'empty' -and !(Test-SharedSample "$src\$shared" "$temp\$shared")){throw 'staging not linked'}
    if($case -ne 'empty' -and !(Test-SharedSample "$temp\$delta" "$src\$delta")){throw 'new bundle not linked'}
    if((Test-SharedSample "$src\$shared" "$copy\$shared") -ne ($case -eq 'fresh')){throw 'unexpected build change'}
    if([IO.File]::ReadAllText("$copy\Foundation.version") -cne 'marker' -or [IO.File]::ReadAllText("$src\$delta") -cne 'from-16'){throw 'non-identical content changed'}
    & $script @argsList
    "PASS $case and retry"
}
