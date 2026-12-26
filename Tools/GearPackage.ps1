# BundleRoot 是本次 Foundation 构建的 bundles 目录。装备图册必须成为英雄图集的直接依赖，漏收时在签名前中止。
function Assert-GearPackage([string]$BundleRoot) {
    $reports = @(Get-ChildItem -LiteralPath $BundleRoot -File -Recurse -Filter 'Foundation*.report')
    if ($reports.Count -ne 1) { throw [IO.InvalidDataException]::new('无法唯一确定本次构建的 Foundation 资源报告。') }
    $report = [IO.File]::ReadAllText($reports[0].FullName) | ConvertFrom-Json -AsHashtable
    $heroes = @($report.AssetInfos | Where-Object Address -CEQ 'home/hero-art')
    $catalog = 'Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/GearCards.gearart'
    if ($heroes.Count -ne 1 -or $catalog -cnotin $heroes[0].DependAssets.AssetPath) {
        throw [IO.InvalidDataException]::new('发行资源缺少英雄图集的装备图册依赖。检查 ASTRAL_SOURCE_ROOT 并对该镜像执行 RefreshGearCards 后重试。')
    }
}
