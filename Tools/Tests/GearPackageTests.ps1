#requires -Version 7.4
# 无参数。还原发行报告中图册缺失、错绑、引用正常三种场景，失败抛出异常。
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../GearPackage.ps1"
$dir=Join-Path ([IO.Path]::GetTempPath()) ("GearPackage"+[guid]::NewGuid().ToString('N'))
$report=Join-Path $dir 'Foundation.report'
[void][IO.Directory]::CreateDirectory($dir)
try {
    $gear=@{ AssetPath='Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/GearCards.gearart' }
    $hero=@{ Address='home/hero-art';DependAssets=@() }
    $other=@{ Address='other';DependAssets=@($gear) }
    foreach($state in 'missing','unrelated','valid'){
        if($state -eq 'valid'){$hero.DependAssets=@($gear)}
        $assets=if($state -eq 'missing'){@($hero)}else{@($hero,$other)}
        [IO.File]::WriteAllText($report,(@{AssetInfos=@($assets)} |ConvertTo-Json -Depth 8))
        $rejected=$false
        try { Assert-GearPackage $dir }
        catch [IO.InvalidDataException] { $rejected=$true }
        if($rejected -ne ($state -ne 'valid')){throw "Unexpected catalog acceptance: $state"}
    }
    'Gear package dependency checks passed.'
}finally{
    [IO.File]::Delete($report)
    [IO.Directory]::Delete($dir)
}
