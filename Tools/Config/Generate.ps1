#requires -Version 5.1
[CmdletBinding()]
param([string]$Dotnet, [switch]$VerifyAccessors, [switch]$SyncClient, [switch]$CheckClient)
# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../Naming/NonCsRewrite.ps1'))
    if ([IO.File]::Exists($__nameDirect)) { return $__nameDirect }
    $__nameAnchor = [IO.Path]::GetFullPath($PSScriptRoot)
    while ($__nameAnchor) {
        $__nameCandidate = Join-Path $__nameAnchor 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
        $__nameParent = [IO.Directory]::GetParent($__nameAnchor)
        $__nameAnchor = if ($__nameParent) { $__nameParent.FullName } else { '' }
    }
    $__nameRepository = Get-Variable -Name Repository -ValueOnly -ErrorAction SilentlyContinue
    if ($__nameRepository -is [string] -and $__nameRepository) {
        $__nameCandidate = Join-Path $__nameRepository 'Tools/Naming/NonCsRewrite.ps1'
        if ([IO.File]::Exists($__nameCandidate)) { return $__nameCandidate }
    }
    throw 'The owning project naming helper is unavailable.'
})


$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Resolve-NamePath -Path (Join-Path $PSScriptRoot '../..'))).Path
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
$toolRoot = Join-Path $repo '.tools/luban-v5.1.0'
$output = Join-Path $repo '.artifacts/config'
$work = Join-Path $repo ('.artifacts/config-pending-' + [Guid]::NewGuid().ToString('N'))
$staging = Join-Path $work 'output'
$backup = Join-Path $work 'previous'
$published = $false
$version = 'v5.1.0'
if ($SyncClient -and $CheckClient) { throw 'Choose either -SyncClient or -CheckClient.' }
$client = Join-Path $repo 'Assets/Game/Modules'
$clientFiles = @{
    'entry-theme.json' = 'Home/Configs/entry-theme.json'
    'demo_ui.json' = 'FoundationDemo/Configs/demo-config.json'
    'demo_localizationkeys.json' = 'FoundationDemo/Configs/demo-localization.json'
    'characterlab-catalog-runtime.json' = 'CharacterLab/Configs/catalog.json'
    'characterlab-localization-runtime.json' = 'CharacterLab/Configs/localization.json'
    'battle-catalog.json' = 'BattleScene/Configs/battle-catalog.json'
    'artifact-catalog.json' = 'Home/Configs/artifact-catalog.json'
}
if (-not $Dotnet) {
    $local = Join-Path $repo '.tools/dotnet/dotnet.exe'
    $Dotnet = if (Test-Path -LiteralPath (Resolve-NamePath -Path $local)) { $local } else { 'dotnet' }
} elseif (Test-Path -LiteralPath (Resolve-NamePath -Path $Dotnet) -PathType Leaf) {
    $Dotnet = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $Dotnet)).Path
}

function Get-PinnedFile([string]$Url, [string]$Path, [string]$Hash) {
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $Path))) {
        $temporary = $Path + '.download'
        Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $temporary
        if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $temporary)).Hash -cne $Hash) { throw "Checksum mismatch for $Url" }
        Move-Item -LiteralPath (Resolve-NamePath -Path $temporary -Write -Entry) -Destination (Resolve-NamePath -Path $Path -Write -Entry)
    }
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $Path)).Hash -cne $Hash) { throw "Checksum mismatch for $Path" }
}

[void](New-Item -ItemType Directory -Path (Resolve-NamePath -Path $toolRoot -Write) -Force)
$archive = Join-Path $toolRoot 'Luban.7z'
Get-PinnedFile "https://github.com/focus-creative-games/luban/releases/download/$version/Luban.7z" $archive 'BAC9A1B8D69CFEAA7EF1D8C67B34A007324D1CD158E0B14294521B3879BA5213'
# Windows Server 2022 tar lacks LZMA support. Use the same verified extractor on CI and developer PCs.
$dependencies = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $repo 'Tools/dependencies.lock.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
$extractor = @($dependencies.dependencies | Where-Object name -eq '7zip-reduced')
if ($extractor.Count -ne 1) { throw 'Expected exactly one pinned 7zip-reduced dependency.' }
$extractor = $extractor[0]
$extractorRoot = Join-Path $repo ".tools/7zip-$($extractor.version)"
[void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path $extractorRoot -Write))
$sevenZip = Join-Path $extractorRoot $extractor.file
Get-PinnedFile $extractor.url $sevenZip $extractor.sha256.ToUpperInvariant()
$artifactRoot = [IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $repo '.artifacts') -Write))
if ($artifactRoot.Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Expected a regular .artifacts directory.'
}
Push-Location $repo
try {
    [void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path $work -Write))
    & (Resolve-NamePath -Path $sevenZip -Executable) x $archive "-o$work" -y -bso0 -bsp0
    $dll = Join-Path $work 'Luban/Luban.dll'
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Resolve-NamePath -Path $dll) -PathType Leaf)) { throw 'Luban extraction failed.' }
    & (Resolve-NamePath -Path $Dotnet -Executable) --roll-forward Major $dll --conf (Resolve-NamePath -Path 'Config/luban.conf') -t client -d json --strict -x "outputDataDir=$staging/json"
    if ($LASTEXITCODE -ne 0) { throw 'Luban JSON generation or validation failed.' }
    $themeRows = @(Get-Content -Raw -Encoding UTF8 (Resolve-NamePath -Path (Join-Path $staging 'json/entry_titlethemes.json')) | ConvertFrom-Json)
    if ($themeRows.Count -ne 1 -or $themeRows[0].id -cne 'current' -or
        $themeRows[0].backgroundAddress -cnotmatch '\Aentry/backgrounds/(?<name>[a-z0-9_]+)\z') {
        throw 'Entry requires one current theme and a valid background address.'
    }
    $themeBase = $Matches.name
    $themeDir = Join-Path $client 'Home/Res/Textures/Entry'
    $themeAsset = @(Get-ChildItem -LiteralPath (Resolve-NamePath -Path $themeDir) -File | Where-Object {
        (Get-NameSourceName $_.BaseName) -ceq $themeBase -and $_.Extension -cin '.jpg','.png' })
    if ($themeAsset.Count -ne 1) { throw "Entry theme references a missing or ambiguous texture: $themeBase" }
    [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $staging 'json/entry-theme.json') -Write),
        (ConvertTo-Json -Compress $themeRows[0]) + "`n", [Text.UTF8Encoding]::new($false))
    foreach ($asset in @(Get-Content -Raw -Encoding UTF8 (Resolve-NamePath -Path (Join-Path $staging 'json/demo_assets.json')) | ConvertFrom-Json)) {
        if ($asset.sourcePath -cnotmatch '\A(?:Assets|Config)/(?:[A-Za-z0-9_][A-Za-z0-9_.-]*/)*[A-Za-z0-9_][A-Za-z0-9_.-]*\z' -or
            -not (Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $repo $asset.sourcePath)) -PathType Leaf)) {
            throw "Asset address '$($asset.address)' references an invalid project source."
        }
    }
    foreach ($entry in @(Get-Content -Raw -Encoding UTF8 (Resolve-NamePath -Path (Join-Path $staging 'json/demo_localizationkeys.json')) | ConvertFrom-Json)) {
        if ($entry.key -cnotmatch '\A[a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*)+\z' -or [string]::IsNullOrWhiteSpace($entry.zhCn)) {
            throw "Invalid localization entry '$($entry.key)'."
        }
    }
    $labMessages = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $staging 'json/characterlab_messages.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $labRows = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $staging 'json/characterlab_characters.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $catalog = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $repo 'Config/CharacterAssets/catalog.generated.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
    $labels = @{}
    foreach ($message in $labMessages) {
        if ($message.key -cnotmatch '\A[a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*)+\z' -or [string]::IsNullOrWhiteSpace($message.zhCn)) { throw "Invalid CharacterLab localization key: $($message.key)" }
        $labels[$message.key] = $message.zhCn
    }
    if ($labRows.Count -ne @($catalog.characters).Count) { throw 'CharacterLab source table and imported catalog disagree. Run character import after changing the roster.' }
    $catalog.characters = @($labRows | Sort-Object sortOrder | ForEach-Object {
        $row = $_
        $match = @($catalog.characters | Where-Object id -CEQ $row.id)
        if ($match.Count -ne 1 -or -not $labels.ContainsKey($row.nameKey)) { throw "Missing imported character or label: $($row.id)" }
        if ([string]::IsNullOrWhiteSpace($row.battleSkin) -or [string]::IsNullOrWhiteSpace($row.portraitSkin)) { throw "CharacterLab requires explicit battleSkin and portraitSkin: $($row.id)" }
        $match[0] | Add-Member -NotePropertyName battleSkin -NotePropertyValue $row.battleSkin -Force
        $match[0] | Add-Member -NotePropertyName portraitSkin -NotePropertyValue $row.portraitSkin -Force
        $match[0].displayNameKey = $row.nameKey
        $match[0].name = $labels[$row.nameKey]
        $match[0]
    })
    [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $staging 'json/characterlab-catalog-runtime.json') -Write), ($catalog | ConvertTo-Json -Depth 80) + "`n", [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $staging 'json/characterlab-localization-runtime.json') -Write), (@{rows=$labMessages} | ConvertTo-Json -Depth 10) + "`n", [Text.UTF8Encoding]::new($false))
    $templates = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $staging 'json/artifact_templates.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    $levels = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $staging 'json/artifact_enhancementlevels.json')) -Raw -Encoding UTF8 | ConvertFrom-Json | Sort-Object level)
    $economy = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $staging 'json/artifact_economies.json')) -Raw -Encoding UTF8 | ConvertFrom-Json)
    if ($levels.Count -ne 31 -or $levels[0].experience -ne 0 -or $economy.Count -ne 1 -or !$templates.Count) {
        throw 'Artifact tables must include 31 levels, one economy and at least one template.'
    }
    for ($index = 1; $index -lt $levels.Count; $index++) {
        if ($levels[$index].level -ne $index -or $levels[$index].experience -le $levels[$index - 1].experience) {
            throw "Invalid artifact experience threshold at +$index."
        }
    }
    foreach ($artifact in $templates) {
        if ($artifact.id -cnotmatch '\Aef[a-z0-9]{3}\z' -or $artifact.stars -notin 1,2,3,4,5 -or
            ($artifact.stars -lt 3 -and $artifact.canSummon) -or
            $artifact.icon -cnotmatch '\Aart[a-z0-9_]+\z' -or !$artifact.description -or
            $artifact.heroClass -cnotin '', 'knight', 'warrior', 'ranger', 'thief', 'mage', 'soul_weaver') {
            throw "Invalid artifact template $($artifact.id)."
        }
    }
    $artifactCatalog = [ordered]@{
        templates = $templates
        experienceByLevel = @($levels.experience)
        goldPerExperience = $economy[0].goldPerExperience
        materialExperience = @($economy[0].threeStarMaterialExperience, $economy[0].fourStarMaterialExperience, $economy[0].fiveStarMaterialExperience)
        charmExperience = @($economy[0].lesserCharmExperience, $economy[0].greaterCharmExperience, $economy[0].epicCharmExperience)
    }
    [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $staging 'json/artifact-catalog.json') -Write), ($artifactCatalog | ConvertTo-Json -Depth 10) + [char]10,
        [Text.UTF8Encoding]::new($false))
    . (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'ValidateBattleCatalog.ps1') -Executable)
    Export-BattleCatalog -Repo $repo -JsonDir (Join-Path $staging 'json') -CharacterCatalog $catalog -CharacterMessages $labMessages
    & (Resolve-NamePath -Path $Dotnet -Executable) --roll-forward Major $dll --conf (Resolve-NamePath -Path 'Config/luban.conf') -t client -c cs-bin -d bin --strict -x "outputCodeDir=$staging/csharp" -x "outputDataDir=$staging/bin"
    if ($LASTEXITCODE -ne 0) { throw 'Luban binary and C# generation failed.' }

    if ($VerifyAccessors -or $SyncClient -or $CheckClient) {
        $runtimeDir = Join-Path $toolRoot 'runtime'
        [void](New-Item -ItemType Directory -Path (Resolve-NamePath -Path $runtimeDir -Write) -Force)
        $upstream = 'https://raw.githubusercontent.com/focus-creative-games/luban_examples/c52e273f1f50a263e9257dddb35c8e222d9777b8'
        $runtime = 'Projects/Csharp_DotNet_bin/LubanLib'
        $files = @{
            'BeanBase.cs' = '2B3FB576F2D2CB3B6C74C2FFD8C75C4F035AB42D857547B1A9C0D892D5C45201'
            'ByteBuf.cs' = 'C784561036714B73A23834969A3C3426CE32F0AA15690E47AD3AC4C56FE0F017'
            'ITypeId.cs' = 'EFFD56BE2EC82D7650B23172AD396341CF7248F7CA34DFEDA362F88A6C1BB477'
            'StringUtil.cs' = '513ED1B536CAC41CD1BBB0CFF42466F4F289255422B2E6149BE67097951A791D'
        }
        foreach ($file in $files.Keys) {
            Get-PinnedFile "$upstream/$runtime/$file" (Join-Path $runtimeDir $file) $files[$file]
        }
        Get-PinnedFile "$upstream/LICENSE" (Join-Path $runtimeDir 'LICENSE') '97C4A8162A1D5B28E06F9B4FF9EB5B054231D2BFF1E0A6A272F5E8D74FE39FC1'
        & (Resolve-NamePath -Path $Dotnet -Executable) run --project (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'VerifyAccessor')) "-p:GeneratedSourceDirectory=$staging/csharp" -- (Join-Path $staging 'bin') (Join-Path $staging 'json')
        if ($LASTEXITCODE -ne 0) { throw 'Luban accessor verification failed.' }
    }
    $lockPath = Join-Path $repo '.artifacts/config.lock'
    $lock = [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        if ($CheckClient) {
            foreach ($name in $clientFiles.Keys) {
                $snapshot = Join-Path $client $clientFiles[$name]
                $generated = Join-Path $staging "json/$name"
                if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $snapshot) -PathType Leaf) -or
                    ([IO.File]::ReadAllText((Resolve-NamePath -Path $snapshot)) -replace '\r\n', "`n") -cne
                    ([IO.File]::ReadAllText((Resolve-NamePath -Path $generated)) -replace '\r\n', "`n")) {
                    throw "Client snapshot '$snapshot' is stale. Regenerate with -VerifyAccessors -SyncClient."
                }
            }
        }
        if (Test-Path -LiteralPath (Resolve-NamePath -Path $output)) {
            $old = Get-Item -LiteralPath (Resolve-NamePath -Path $output) -Force
            if (-not $old.PSIsContainer -or ($old.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Expected a regular config output directory.'
            }
            [IO.Directory]::Move((Resolve-NamePath -Path $output -Write -Entry), (Resolve-NamePath -Path $backup -Write -Entry))
        }
        try {
            [IO.Directory]::Move((Resolve-NamePath -Path $staging -Write -Entry), (Resolve-NamePath -Path $output -Write -Entry))
            $published = $true
        } catch {
            if (Test-Path -LiteralPath (Resolve-NamePath -Path $backup)) { [IO.Directory]::Move((Resolve-NamePath -Path $backup -Write -Entry), (Resolve-NamePath -Path $output -Write -Entry)) }
            throw
        }
        if ($SyncClient) {
            [void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path $client -Write))
            foreach ($name in $clientFiles.Keys) {
                $target = Join-Path $client $clientFiles[$name]
                [void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path ([IO.Path]::GetDirectoryName($target)) -Write))
                # Unity and the server compiler can still have the previous snapshot memory-mapped.
                $incoming = Join-Path $work $name
                [IO.File]::Copy((Resolve-NamePath -Path (Join-Path $output "json/$name")), (Resolve-NamePath -Path $incoming -Write))
                if ([IO.File]::Exists((Resolve-NamePath -Path $target))) {
                    [IO.File]::Replace((Resolve-NamePath -Path $incoming -Write -Entry), (Resolve-NamePath -Path $target -Write -Entry), (Resolve-NamePath -Path (Join-Path $work "$name.previous") -Write -Entry))
                } else {
                    [IO.File]::Move((Resolve-NamePath -Path $incoming -Write -Entry), (Resolve-NamePath -Path $target -Write -Entry))
                }
            }
        }
    } finally {
        $lock.Dispose()
    }
} finally {
    try {
        if ((Test-Path -LiteralPath (Resolve-NamePath -Path $work)) -and ($published -or -not (Test-Path -LiteralPath (Resolve-NamePath -Path $backup)))) {
            $resolved = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $work)).Path
            $parent = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $repo '.artifacts')) -Force
            $item = Get-Item -LiteralPath (Resolve-NamePath -Path $resolved) -Force
            if ([IO.Path]::GetDirectoryName($resolved) -ne $parent.FullName -or
                $item.Name -notmatch '\Aconfig-pending-[a-f0-9]{32}\z' -or
                ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unexpected Luban staging path.'
            }
            Remove-Item -LiteralPath (Resolve-NamePath -Path $resolved -Write -Entry) -Recurse -Force
        }
    } finally {
        Pop-Location
    }
}
