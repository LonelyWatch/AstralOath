#requires -Version 7
[CmdletBinding()]
param()
# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../Tools/Naming/NonCsRewrite.ps1'))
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
$work = Join-Path $repo ('.artifacts/config-test-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path $work -Write))
$work = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $work)).Path
$pwsh = Join-Path $PSHOME 'pwsh.exe'
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $pwsh))) { $pwsh = Join-Path $PSHOME 'pwsh' }
$localDotnet = Join-Path $repo '.tools/dotnet/dotnet.exe'
$dotnet = if (Test-Path -LiteralPath (Resolve-NamePath -Path $localDotnet)) { $localDotnet } else { 'dotnet' }

# PowerShell skips a CSV header beginning with '#'; preserve Luban's marker when writing.
function Read-LubanRows([string]$Path) {
    $csv = [IO.File]::ReadAllText((Resolve-NamePath -Path $Path)) -replace '\A##,', 'note,'
    $csv | ConvertFrom-Csv
}

function Write-LubanRows([string]$Path, [object[]]$Rows) {
    $lines = @($Rows | ConvertTo-Csv -NoTypeInformation)
    $lines[0] = $lines[0] -replace '\A"note",', '##,'
    [IO.File]::WriteAllLines((Resolve-NamePath -Path $Path -Write), $lines, [Text.UTF8Encoding]::new($false))
}

$previousSharedCompilation = $env:UseSharedCompilation
try {
    # The fixture owns its temporary analyzer directory and removes it before returning.
    $env:UseSharedCompilation = 'false'
    Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $repo 'Config')) -Destination (Resolve-NamePath -Path $work -Write) -Recurse
    foreach ($file in @('Tools/Config/Generate.ps1', 'Tools/Config/ValidateBattleCatalog.ps1',
        'Tools/Config/SpecialtyCatalog.ps1',
        'Tools/ProjectEnvironment.ps1', 'Tools/dependencies.lock.json',
        'Tools/Naming/NonCsRewrite.ps1',
        'Tools/Config/VerifyAccessor/Program.cs',
        'Tools/Config/VerifyAccessor/VerifyAccessor.csproj',
        'Shared/com.astraloath.shared/Runtime/Battle/BattleStats.cs',
        'Shared/com.astraloath.shared/Runtime/Battle/HeroGrowthPreset.cs',
        'Shared/com.astraloath.shared/Runtime/Battle/HeroStatCalculator.cs',
        'Shared/com.astraloath.shared/Runtime/Battle/HeroSpecialtyStats.cs',
        'Assets/Game/Modules/FoundationDemo/Res/Text/demo-resource.txt')) {
        $source = Resolve-NamePath -Path (Join-Path $repo $file)
        $destination = Join-Path $work ([IO.Path]::GetRelativePath($repo, $source))
        [void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path ([IO.Path]::GetDirectoryName($destination)) -Write))
        Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $repo $file)) -Destination (Resolve-NamePath -Path $destination -Write)
    }
    # The isolated fixture needs the same provisioned title art as the current source table.
    $titleRows = @(Read-LubanRows (Join-Path $work 'Config/Tables/entry_title_themes.csv'))
    if ($titleRows.Count -ne 1 -or $titleRows[0].id -cne 'current' -or
        $titleRows[0].backgroundAddress -cnotmatch '\Aentry/backgrounds/(?<name>[a-z0-9_]+)\z') {
        throw 'The entry fixture needs the current title theme.'
    }
    $titleName = $Matches.name
    $titleSourceDirectory = 'Assets/Game/Modules/Home/Res/Textures/Entry'
    $titleSource = @(Get-ChildItem -LiteralPath (Resolve-NamePath -Path (Join-Path $repo $titleSourceDirectory)) -File | Where-Object {
        (Get-NameSourceName $_.BaseName) -ceq $titleName -and $_.Extension -cin '.jpg','.png'
    })
    if ($titleSource.Count -ne 1) { throw "Expected one source texture for the fixture title: $titleName" }
    $titleTargetDirectory = [IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $work $titleSourceDirectory) -Write)).FullName
    $titleTarget = Join-Path $titleTargetDirectory $titleSource[0].Name
    Copy-Item -LiteralPath (Resolve-NamePath -Path $titleSource[0].FullName) -Destination (Resolve-NamePath -Path $titleTarget -Write)

    $skillIconDirectory = 'Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills'
    $skillTable = Join-Path $work 'Config/Tables/battle_skills.csv'
    $battleSkills = @(Read-LubanRows $skillTable)
    # Exercise compact source cells even when running this regression against the old full-path source table.
    foreach ($skill in $battleSkills) {
        foreach ($field in @('iconAsset', 'speedUpIconAsset', 'alternateIconAsset')) {
            if (([string]$skill.($field)).StartsWith($skillIconDirectory + '/', [StringComparison]::Ordinal)) {
                $skill.($field) = $skill.($field).Substring($skillIconDirectory.Length + 1)
            }
        }
    }
    Write-LubanRows $skillTable $battleSkills
    # Both the base skill and optional variant icons are required by the production validator.
    $skillIcons = @($battleSkills.iconAsset) + @($battleSkills.speedUpIconAsset) + @($battleSkills.alternateIconAsset)
    foreach ($icon in ($skillIcons | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Sort-Object -Unique)) {
        $source = Resolve-NamePath -Path (Join-Path $repo "$skillIconDirectory/$icon")
        $destination = Join-Path $work ([IO.Path]::GetRelativePath($repo, $source))
        [void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path ([IO.Path]::GetDirectoryName($destination)) -Write))
        Copy-Item -LiteralPath $source -Destination (Resolve-NamePath -Path $destination -Write)
    }
    $cachedTools = Join-Path $repo '.tools/luban-v5.1.0'
    if (Test-Path -LiteralPath (Resolve-NamePath -Path $cachedTools)) {
        $fixtureTools = [IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $work '.tools') -Write)).FullName
        Copy-Item -LiteralPath (Resolve-NamePath -Path $cachedTools) -Destination (Resolve-NamePath -Path $fixtureTools -Write) -Recurse
    }
    $dependencies = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $repo 'Tools/dependencies.lock.json')) -Raw -Encoding utf8 | ConvertFrom-Json
    $extractor = @($dependencies.dependencies | Where-Object name -eq '7zip-reduced')[0]
    $cachedExtractor = Join-Path $repo ".tools/7zip-$($extractor.version)"
    if (Test-Path -LiteralPath (Resolve-NamePath -Path $cachedExtractor)) {
        $fixtureTools = [IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $work '.tools') -Write)).FullName
        Copy-Item -LiteralPath (Resolve-NamePath -Path $cachedExtractor) -Destination (Resolve-NamePath -Path $fixtureTools -Write) -Recurse
    }
    # The isolated copy owns its canonical paths and registry; never resolve fixture writes back into the source repository.
    . (Resolve-NamePath -Path (Join-Path $work 'Tools/Naming/NonCsRewrite.ps1') -Executable) -NameRepositoryRoot $work
    $ui = Join-Path $work 'Config/Tables/demo_ui.csv'
    $locale = Join-Path $work 'Config/Tables/demo_localization.csv'
    $original = Get-Content -LiteralPath (Resolve-NamePath -Path $ui) -Raw -Encoding utf8
    $changed = $original -replace '(?m)^,1,[^\r\n]+', ',1,foundation.fixture_title,foundation.message,10,foundation/demo-config'
    if ($changed -ceq $original) { throw 'The configuration fixture has no row 1.' }
    Set-Content -LiteralPath (Resolve-NamePath -Path $ui -Write) -Value $changed -NoNewline -Encoding utf8
    $messages = (Get-Content -LiteralPath (Resolve-NamePath -Path $locale) -Raw -Encoding utf8) -replace
        '(?m)^,foundation\.message,[^\r\n]+', ',foundation.message,变更后的描述'
    Set-Content -LiteralPath (Resolve-NamePath -Path $locale -Write) -Value ($messages.TrimEnd() + "`n,foundation.fixture_title,测试文案`n") -NoNewline -Encoding utf8
    $heroTable = Join-Path $work 'Config/Tables/battle_heroes.csv'
    $heroRows = @(Read-LubanRows $heroTable)
    $changedHeroId = $heroRows[0].id
    $changedGrowthPresetId = $heroRows[0].growthPresetId
    $changedHeroes = @($heroRows | Where-Object growthPresetId -CEQ $changedGrowthPresetId)
    $originalHeroSpeeds = @{}
    foreach ($fixtureHero in $changedHeroes) {
        $originalHeroSpeeds[$fixtureHero.id] = [int]$fixtureHero.speed
        $fixtureHero.speed = [string]($originalHeroSpeeds[$fixtureHero.id] + 1)
    }
    $changedSpeed = $originalHeroSpeeds[$changedHeroId] + 1
    Write-LubanRows $heroTable $heroRows
    $validHeroes = Get-Content -LiteralPath (Resolve-NamePath -Path $heroTable) -Raw -Encoding utf8
    $presetTable = Join-Path $work 'Config/Tables/battle_growth_presets.csv'
    $presetRows = @(Read-LubanRows $presetTable)
    $changedPreset = @($presetRows | Where-Object id -CEQ $changedGrowthPresetId)
    if ($changedPreset.Count -ne 1) { throw 'The battle fixture needs one matching growth preset.' }
    $changedPreset[0].speedMilli = [string]([int]$changedPreset[0].speedMilli + 1000)
    Write-LubanRows $presetTable $presetRows
    $awakeningTable = Join-Path $work 'Config/Tables/battle_awakening_steps.csv'
    $validAwakenings = Get-Content -LiteralPath (Resolve-NamePath -Path $awakeningTable) -Raw -Encoding utf8
    $skillTable = Join-Path $work 'Config/Tables/battle_skills.csv'
    $originalSkills = Get-Content -LiteralPath (Resolve-NamePath -Path $skillTable) -Raw -Encoding utf8
    $generate = Join-Path $work 'Tools/Config/Generate.ps1'
    # Windows Server 2022 tar cannot decode the pinned Luban LZMA archive.
    # Mask tar so this case also catches that dependency on newer developer PCs.
    $withoutTar = Join-Path $work 'GenerateWithoutTar.ps1'
    Set-Content -LiteralPath (Resolve-NamePath -Path $withoutTar -Write) -Encoding utf8 -Value @'
param([string]$Generate, [string]$Dotnet)
$ErrorActionPreference = 'Stop'
function global:tar { throw 'System tar is unavailable: LZMA codec is unsupported.' }
& $Generate -Dotnet $Dotnet -VerifyAccessors -SyncClient
'@
    & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File $withoutTar -Generate $generate -Dotnet $dotnet
    if ($LASTEXITCODE -ne 0) { throw 'Valid configuration failed generation without system tar.' }

    $client = Join-Path $work 'Assets/Game/Modules/FoundationDemo/Configs'
    $uiSnapshot = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $client 'demo-config.json')) -Raw | ConvertFrom-Json
    $localeSnapshot = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $client 'demo-localization.json')) -Raw | ConvertFrom-Json
    if ($uiSnapshot[0].displaySeconds -ne 10 -or $uiSnapshot[0].titleKey -cne 'foundation.fixture_title' -or
        ($localeSnapshot | Where-Object key -CEQ 'foundation.fixture_title').zhCn -cne '测试文案' -or
        ($localeSnapshot | Where-Object key -CEQ 'foundation.message').zhCn -cne '变更后的描述') {
        throw 'The client snapshots did not pick up the generated data.'
    }
    $battlePath = Join-Path $work 'Assets/Game/Modules/BattleScene/Configs/battle-catalog.json'
    $battleText = Get-Content -LiteralPath (Resolve-NamePath -Path $battlePath) -Raw -Encoding utf8
    $battle = $battleText | ConvertFrom-Json
    if ($battle.schemaVersion -ne 2 -or
        @($battle.heroes | Where-Object id -CEQ $changedHeroId)[0].speed -ne $changedSpeed) {
        throw 'The BattleScene snapshot did not pick up the edited hero source row.'
    }
    foreach ($fixtureHero in $changedHeroes) {
        $snapshotHero = @($battle.heroes | Where-Object id -CEQ $fixtureHero.id)
        if ($snapshotHero.Count -ne 1 -or
            [int]$snapshotHero[0].speed -ne ($originalHeroSpeeds[$fixtureHero.id] + 1)) {
            throw "The BattleScene snapshot did not pick up the shared growth preset edit for $($fixtureHero.id)."
        }
    }
    foreach ($table in @(
        @{ Group = 'heroes'; File = 'battle_battleheroes.json' },
        @{ Group = 'growthPresets'; File = 'battle_battlegrowthpresets.json' },
        @{ Group = 'awakeningSteps'; File = 'battle_battleawakeningsteps.json' },
        @{ Group = 'specialties'; File = 'battle_battlespecialties.json' },
        @{ Group = 'skills'; File = 'battle_battleskills.json' },
        @{ Group = 'effects'; File = 'battle_battleskilleffects.json' },
        @{ Group = 'enhancements'; File = 'battle_battleskillenhancements.json' },
        @{ Group = 'messages'; File = 'battle_battlemessages.json' }
    )) {
        $rows = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $work ('.artifacts/config/json/' + $table.File))) -Raw -Encoding utf8 | ConvertFrom-Json)
        if ($table.Group -eq 'messages') {
            $characterMessages = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $work '.artifacts/config/json/characterlab_messages.json')) -Raw -Encoding utf8 | ConvertFrom-Json)
            foreach ($hero in $battle.heroes) {
                $rows += @($characterMessages | Where-Object key -CEQ $hero.nameKey)
            }
        }
        if ($table.Group -eq 'skills') {
            foreach ($skill in $rows) {
                foreach ($field in @('iconAsset', 'speedUpIconAsset', 'alternateIconAsset')) {
                    if ($skill.($field)) {
                        if ($skill.($field) -cnotmatch '\A[a-z0-9_]+\.png\z') {
                            throw "The source icon cell must contain an ASCII file name: $($skill.id).$field."
                        }
                        $skill.($field) = "$skillIconDirectory/$($skill.($field))"
                    }
                }
            }
        }
        $generated = ConvertTo-Json -InputObject $rows -Depth 20 -Compress
        $snapshot = ConvertTo-Json -InputObject @($battle.($table.Group)) -Depth 20 -Compress
        if ($generated -cne $snapshot) { throw "BattleScene '$($table.Group)' differs from the generated source table." }
    }
    & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File $generate -Dotnet $dotnet -VerifyAccessors -CheckClient
    if ($LASTEXITCODE -ne 0) { throw 'Generated client snapshots failed the freshness check.' }

    # Exercise explicit zero attack on both legitimate non-attack damage scales.
    # Export into an owned JSON clone so these positive probes cannot publish new client snapshots.
    $coefficientRoot = Join-Path $work '.artifacts/Coefficients'
    Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $work '.artifacts/config/json')) -Destination (Resolve-NamePath -Path $coefficientRoot -Write) -Recurse
    . (Resolve-NamePath -Path (Join-Path $work 'Tools/Config/ValidateBattleCatalog.ps1') -Executable)
    $characterCatalog = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $work '.artifacts/config/json/characterlab-catalog-runtime.json')) -Raw | ConvertFrom-Json
    $characterMessages = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $work '.artifacts/config/json/characterlab_messages.json')) -Raw | ConvertFrom-Json)
    $iconSource = [IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $coefficientRoot 'battle_battleskills.json')))
    $iconPublished = Join-Path $coefficientRoot 'battle-catalog.json'
    $iconPublishedBytes = [IO.File]::ReadAllBytes((Resolve-NamePath -Path $iconPublished))
    foreach ($field in @('iconAsset', 'speedUpIconAsset', 'alternateIconAsset')) {
        foreach ($badIcon in @('../escape.png', '/outside.png', 'C:/outside.png', 'sub/icon.png', '图标.png', "sk_icon.png`n", 'sk_missing.png')) {
            $iconRows = @($iconSource | ConvertFrom-Json)
            $iconSkill = @($iconRows | Where-Object { $_.($field) })[0]
            if (-not $iconSkill) { throw "The source fixture needs an optional $field icon." }
            $iconSkill.($field) = $badIcon
            [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $coefficientRoot 'battle_battleskills.json') -Write),
                (ConvertTo-Json -InputObject $iconRows -Depth 80), [Text.UTF8Encoding]::new($false))
            $rejected = $false
            try {
                Export-BattleCatalog -Repo $work -JsonDir $coefficientRoot -CharacterCatalog $characterCatalog -CharacterMessages $characterMessages
            } catch {
                if ($_.Exception.Message -notmatch 'Battle skill icon must be a file name|Battle skill icon does not match|Invalid alternate skill HUD|Battle speed-up variant') { throw }
                $rejected = $true
            }
            if (-not $rejected) { throw "Invalid icon in $field was accepted: $badIcon" }
            if ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-NamePath -Path $iconPublished))) -cne [Convert]::ToBase64String($iconPublishedBytes)) {
                throw "A rejected $field changed the published battle catalog."
            }
        }
    }
    foreach ($scaling in @('casterHealthDamageBp', 'casterDefenseDamageBp')) {
        $coefficientRows = @(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $work '.artifacts/config/json/battle_battleskills.json')) -Raw | ConvertFrom-Json)
        $coefficientRows[0].attackRateBp = 0
        foreach ($property in @('casterHealthDamageBp', 'casterDefenseDamageBp')) {
            $coefficientRows[0] | Add-Member -NotePropertyName $property -NotePropertyValue $null -Force
        }
        $coefficientRows[0].($scaling) = 800
        [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $coefficientRoot 'battle_battleskills.json') -Write),
            (ConvertTo-Json -InputObject $coefficientRows -Depth 80), [Text.UTF8Encoding]::new($false))
        Export-BattleCatalog -Repo $work -JsonDir $coefficientRoot -CharacterCatalog $characterCatalog -CharacterMessages $characterMessages
        $zeroCatalog = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $coefficientRoot 'battle-catalog.json')) -Raw | ConvertFrom-Json
        $zeroSkill = @($zeroCatalog.skills | Where-Object id -CEQ $coefficientRows[0].id)[0]
        if ($zeroSkill.attackRateBp -ne 0 -or $zeroSkill.powerBp -le 0 -or $zeroSkill.($scaling) -ne 800) {
            throw "Explicit zero attack and $scaling were not preserved by battle validation."
        }
    }
    $titleSnapshot = Join-Path $work 'Assets/Game/Modules/Home/Configs/entry-theme.json'
    $titleJson = [IO.File]::ReadAllText((Resolve-NamePath -Path $titleSnapshot))
    if (($titleJson | ConvertFrom-Json).backgroundAddress -cne $titleRows[0].backgroundAddress) {
        throw 'The entry theme snapshot did not pick up the source table.'
    }
    $unavailableTitle = Join-Path $work '.artifacts/UnavailableTitle.jpg'
    Move-Item -LiteralPath (Resolve-NamePath -Path $titleTarget -Write -Entry) -Destination (Resolve-NamePath -Path $unavailableTitle -Write -Entry)
    $missingTitle = & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File $generate -Dotnet $dotnet -SyncClient 2>&1
    if ($LASTEXITCODE -eq 0 -or ($missingTitle -join "`n") -notmatch 'Entry theme references a missing or ambiguous texture') {
        throw "The missing entry theme was not rejected by the expected validator: $($missingTitle -join "`n")"
    }
    if ([IO.File]::ReadAllText((Resolve-NamePath -Path $titleSnapshot)) -cne $titleJson) {
        throw 'A missing title texture changed the published entry theme snapshot.'
    }
    Move-Item -LiteralPath (Resolve-NamePath -Path $unavailableTitle -Write -Entry) -Destination (Resolve-NamePath -Path $titleTarget -Write -Entry)

    foreach ($invalid in @('presentation', 'slot', 'coefficient', 'power-coefficient')) {
        $skillRows = @(Read-LubanRows $skillTable)
        if ($invalid -eq 'presentation') {
            $skillRows[0].presentationId = 'missing_battle_presentation'
            $expectedError = 'Battle skill presentation'
        } elseif ($invalid -eq 'coefficient') {
            $skillRows[0].attackRateBp = ''
            $expectedError = 'Battle skill coefficient'
        } elseif ($invalid -eq 'power-coefficient') {
            $skillRows[0].powerBp = ''
            $expectedError = 'Battle skill coefficient'
        } else {
            $sameHero = @($skillRows | Where-Object heroId -CEQ $skillRows[0].heroId)
            if ($sameHero.Count -lt 2) { throw 'The battle fixture needs two skills for the same hero.' }
            $sameHero[1].slot = $sameHero[0].slot
            $expectedError = 'Battle skill slot'
        }
        Write-LubanRows $skillTable $skillRows
        $invalidLog = & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File $generate -Dotnet $dotnet -VerifyAccessors -SyncClient 2>&1
        if ($LASTEXITCODE -eq 0 -or ($invalidLog -join "`n") -notmatch [regex]::Escape($expectedError)) {
            throw "Invalid battle $invalid was not rejected by the expected validator: $($invalidLog -join "`n")"
        }
        if ((Get-Content -LiteralPath (Resolve-NamePath -Path $battlePath) -Raw -Encoding utf8) -cne $battleText) {
            throw "Rejected battle $invalid changed the published client snapshot."
        }
        Set-Content -LiteralPath (Resolve-NamePath -Path $skillTable -Write) -Value $originalSkills -NoNewline -Encoding utf8
    }
    $effectTable = Join-Path $work 'Config/Tables/battle_skill_effects.csv'
    $originalEffects = Get-Content -LiteralPath (Resolve-NamePath -Path $effectTable) -Raw -Encoding utf8
    foreach ($case in @(
        @{ Property = 'status'; Value = 'Stun'; Error = 'Battle triggered effect arguments' },
        @{ Property = 'chanceBp'; Value = '9000'; Error = 'Battle triggered effect arguments' },
        @{ Property = 'phase'; Value = 'BATTLE_START'; Error = 'Battle skill effect sequence' },
        @{ Operation = 'repeat_on_kill'; Property = 'turns'; Value = '2'; Error = 'Invalid follow-up attack stage' }
    )) {
        $effectRows = @(Read-LubanRows $effectTable)
        $effect = if ($case.Operation) {
            @($effectRows | Where-Object operation -CEQ $case.Operation)[0]
        } else {
            @($effectRows | Where-Object phase -CEQ 'battle_start')[0]
        }
        $effect.($case.Property) = $case.Value
        Write-LubanRows $effectTable $effectRows
        $invalidLog = & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File $generate -Dotnet $dotnet -SyncClient 2>&1
        if ($LASTEXITCODE -eq 0 -or ($invalidLog -join "`n") -notmatch [regex]::Escape($case.Error)) {
            throw "Invalid battle lifecycle $($case.Property) was not rejected: $($invalidLog -join "`n")"
        }
        if ((Get-Content -LiteralPath (Resolve-NamePath -Path $battlePath) -Raw -Encoding utf8) -cne $battleText) {
            throw "Rejected battle lifecycle $($case.Property) changed the published client snapshot."
        }
        Set-Content -LiteralPath (Resolve-NamePath -Path $effectTable -Write) -Value $originalEffects -NoNewline -Encoding utf8
    }
    foreach ($invalid in @('growth-profile', 'growth-panel', 'awakening-rank')) {
        if ($invalid -eq 'awakening-rank') {
            $awakeningRows = @(Read-LubanRows $awakeningTable)
            $sameHero = @($awakeningRows | Where-Object heroId -CEQ $awakeningRows[0].heroId)
            $sameHero[1].rank = $sameHero[0].rank
            Write-LubanRows $awakeningTable $awakeningRows
            $expectedError = 'Battle awakening rank'
        } else {
            $heroRows = @(Read-LubanRows $heroTable)
            if ($invalid -eq 'growth-profile') {
                $otherPreset = @($presetRows | Where-Object id -CNE $heroRows[0].growthPresetId)[0]
                $heroRows[0].growthPresetId = $otherPreset.id
                $expectedError = 'Battle hero growth preset'
            } else {
                $heroRows[0].attack = [string]([int]$heroRows[0].attack + 1)
                $expectedError = 'Battle hero growth stats'
            }
            Write-LubanRows $heroTable $heroRows
        }
        $invalidLog = & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File $generate -Dotnet $dotnet -SyncClient 2>&1
        if ($LASTEXITCODE -eq 0 -or ($invalidLog -join "`n") -notmatch [regex]::Escape($expectedError)) {
            throw "Invalid battle $invalid was not rejected by the expected validator: $($invalidLog -join "`n")"
        }
        if ((Get-Content -LiteralPath (Resolve-NamePath -Path $battlePath) -Raw -Encoding utf8) -cne $battleText) {
            throw "Rejected battle $invalid changed the published client snapshot."
        }
        Set-Content -LiteralPath (Resolve-NamePath -Path $heroTable -Write) -Value $validHeroes -NoNewline -Encoding utf8
        Set-Content -LiteralPath (Resolve-NamePath -Path $awakeningTable -Write) -Value $validAwakenings -NoNewline -Encoding utf8
    }
    foreach ($invalid in @('0', '31')) {
        Set-Content -LiteralPath (Resolve-NamePath -Path $ui -Write) -Value ($changed.Replace(',10,', ",$invalid,")) -NoNewline -Encoding utf8
        & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File $generate -Dotnet $dotnet -VerifyAccessors -SyncClient
        if ($LASTEXITCODE -eq 0) { throw "Invalid displaySeconds=$invalid passed generation." }
    }
    $fixtureExtractor = Join-Path $work ".tools/7zip-$($extractor.version)/$($extractor.file)"
    [IO.File]::AppendAllText((Resolve-NamePath -Path $fixtureExtractor -Write), 'tampered')
    $corruptLog = & (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File $generate -Dotnet $dotnet -VerifyAccessors -SyncClient 2>&1
    if ($LASTEXITCODE -eq 0 -or ($corruptLog -join "`n") -notmatch 'Checksum mismatch') {
        throw 'A corrupted extractor was not rejected before execution.'
    }
    Write-Host 'Config fixture passed generation without tar, edited demo and battle snapshots, binary accessors, explicit zero HP/defense damage, invalid presentation/slot/empty attack or power coefficient/passive lifecycle/growth preset/growth panel/awakening rank/bounds rejection and extractor checksum rejection.'
} finally {
    $env:UseSharedCompilation = $previousSharedCompilation
    $item = Get-Item -LiteralPath (Resolve-NamePath -Path $work)
    if ($item.Parent.FullName -ne (Join-Path $repo '.artifacts') -or
        $item.Name -notmatch '\Aconfig-test-[a-f0-9]{32}\z' -or
        ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected config fixture directory.'
    }
    Remove-Item -LiteralPath (Resolve-NamePath -Path $work -Write -Entry) -Recurse -Force
}
