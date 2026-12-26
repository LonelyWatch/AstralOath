[CmdletBinding()]
param(
    [ValidateSet('Prepare','Compile','ImportTmp','Generate','EditMode','PlayMode','Windows','AndroidAstc','AndroidEtc2','HotWindows','HotAndroidAstc','HotAndroidEtc2','InstallHybridCLR','CheckHybridCLR','CheckCompatibility','CharacterLabWindows','GenerateCharacterLab','ValidateCharacterLab','RefreshGearCards')]
    [string]$Mode = 'Compile',
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe',
    [ValidatePattern('^Unity[A-Za-z0-9_-]*$')]
    [string]$ProjectName = 'UnityProject',
    [switch]$NoSync,
    [switch]$Graphics,
    [ValidatePattern('^[A-Za-z0-9_.|]+$')][string]$TestFilter,
    [switch]$DevelopmentHttp,
    [switch]$Development,
    [switch]$Minimal,
    [string]$ContentManifestUrl,
    [string]$ContentSignatureUrl,
    [string]$ContentPublicKey,
    [string]$BaselineId,
    [string]$BaselinePath,
    [string]$AppVersion,
    [ValidateRange(1, 2147483647)][int]$AndroidVersionCode,
    [ValidateRange(1L, [long]::MaxValue)][long]$ContentVersion,
    [string]$OutputRoot,
    [string]$ReportRoot,
    [string]$SigningKey,
    [switch]$SkipSigning,
    [string]$OfflinePath,
    [ValidateSet('Win64','Android','AndroidEtc2','AndroidAstc')][string]$BuildTarget,
    [ValidateRange(1, 14400)][int]$TimeoutSeconds = 3600
)
# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'Naming/NonCsRewrite.ps1'))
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
if ($Minimal -and $Mode -notin 'Windows','AndroidAstc','AndroidEtc2') {
    throw '-Minimal is available only for Windows, AndroidAstc or AndroidEtc2 Foundation players.'
}
if (!$Minimal -and ($ContentManifestUrl -or $ContentSignatureUrl -or $ContentPublicKey)) {
    throw 'Download endpoints and the public key are build arguments for Foundation players with -Minimal.'
}
if ($TestFilter -and $Mode -notin 'EditMode','PlayMode') {
    throw 'TestFilter requires EditMode or PlayMode.'
}
$isCharacterLab = $Mode -in 'CharacterLabWindows','GenerateCharacterLab','ValidateCharacterLab'
if ($isCharacterLab -and $SigningKey) { throw 'CharacterLab test packages do not use the Foundation release signer.' }
if ($isCharacterLab -and -not $PSBoundParameters.ContainsKey('ProjectName')) { $ProjectName = 'UnityCharacterLab' }
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
$project = Join-Path $repo ".artifacts/$ProjectName"
$reports = if ($ReportRoot) { [IO.Path]::GetFullPath($ReportRoot, (Get-Location).ProviderPath) } else { Join-Path $repo '.artifacts/unity' }
New-Item -ItemType Directory -Force (Resolve-NamePath -Path $project,$reports -Write) | Out-Null

# Only the explicitly listed source trees are mirrored. Library and user projects are never removed.
if (-not $NoSync) {
    foreach ($tree in @('Assets','Packages','ProjectSettings','Shared','Config')) {
        $source = Join-Path $repo $tree
        if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $source))) { continue }
        $destination = [IO.Path]::GetFullPath((Join-Path $project $tree))
        if (-not $destination.StartsWith($project + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe mirror destination' }
        New-Item -ItemType Directory -Force (Resolve-NamePath -Path $destination -Write) | Out-Null
        $expected = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($file in Get-ChildItem -LiteralPath (Resolve-NamePath -Path $source) -File -Recurse -Force) {
            $relative = [IO.Path]::GetRelativePath($source, $file.FullName)
            if ($relative -match '(^|[\\/])(bin|obj|\.git)([\\/]|$)') { continue }
            if ($tree -eq 'Assets' -and $relative.Replace('\','/') -match
                '^(Game/HotUpdate/Generated(?:[/.]|$)|HybridCLR/Generate(?:[/.]|$)|Game/Bootstrap/Resources/AstralOath(?:PlayerBaseline|MinimalContent)\.json(?:\.meta)?$)') { continue }
            $expected.Add($relative) | Out-Null
            $target = Join-Path $destination $relative
            New-Item -ItemType Directory -Force (Resolve-NamePath -Path (Split-Path $target) -Write) | Out-Null
            if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $target)) -or (Get-Item -LiteralPath (Resolve-NamePath -Path $target)).LastWriteTimeUtc -ne $file.LastWriteTimeUtc -or (Get-Item -LiteralPath (Resolve-NamePath -Path $target)).Length -ne $file.Length) {
                Copy-Item -LiteralPath (Resolve-NamePath -Path $file.FullName) -Destination (Resolve-NamePath -Path $target -Write) -Force
            }
        }
        foreach ($file in Get-ChildItem -LiteralPath (Resolve-NamePath -Path $destination) -File -Recurse -Force) {
            $relative = [IO.Path]::GetRelativePath($destination, $file.FullName)
            if (-not $expected.Contains($relative)) { Remove-Item -LiteralPath (Resolve-NamePath -Path $file.FullName -Write -Entry) -Force }
            elseif ($file.Extension -eq '.meta') {
                # Git 只保存空目录的元数据。必须在 Unity 导入和母包输入索引前恢复目录，普通资源缺件仍由索引拒绝。
                $asset = $file.FullName.Substring(0, $file.FullName.Length - 5)
                if (![IO.File]::Exists($asset) -and ![IO.Directory]::Exists($asset) -and
                    [IO.File]::ReadAllText($file.FullName) -match '(?m)^folderAsset:[ \t]+yes[ \t]*\r?$') {
                    [IO.Directory]::CreateDirectory((Resolve-NamePath -Path $asset -Write)) | Out-Null
                }
            }
        }
    }
}
if ($Mode -eq 'Prepare') { Write-Output $project; exit 0 }
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $Unity))) { throw "Unity 2022.3.62f3 not found: $Unity" }
$log = Join-Path $reports "$Mode.log"
if ($Mode -in 'EditMode','PlayMode') {
    $oldResult = Join-Path $reports "$Mode.xml"
    if (Test-Path -LiteralPath (Resolve-NamePath -Path $oldResult)) { Remove-Item -LiteralPath (Resolve-NamePath -Path $oldResult -Write -Entry) -Force }
}
$arguments = @('-batchmode','-projectPath',"`"$project`"",'-logFile',"`"$log`"")
if (-not $Graphics) { $arguments += '-nographics' }
if ($Mode -in 'Windows','HotWindows','CharacterLabWindows') { $BuildTarget = 'Win64' }
$androidVariant = $BuildTarget
if ($Mode -in 'AndroidAstc','AndroidEtc2','HotAndroidAstc','HotAndroidEtc2') { $androidVariant = $Mode }
if ($androidVariant -in 'AndroidAstc','AndroidEtc2','HotAndroidAstc','HotAndroidEtc2') { $BuildTarget = 'Android' }
if ($BuildTarget) { $arguments += @('-buildTarget', $BuildTarget) }
if ($androidVariant -in 'AndroidEtc2','HotAndroidEtc2') { $arguments += @('-setDefaultPlatformTextureFormat', 'etc2') }
if ($androidVariant -in 'AndroidAstc','HotAndroidAstc') { $arguments += @('-setDefaultPlatformTextureFormat', 'astc') }
if ($DevelopmentHttp) { $arguments += '-astral-dev-http' }
if ($Development) { $arguments += '-astral-development' }
if ($Minimal) { $arguments += '-astral-minimal' }
if ($SkipSigning) { $arguments += '-astral-skip-signing' }
if (-not $OutputRoot) { $OutputRoot = Join-Path $repo $(if ($isCharacterLab) { '.artifacts/characterlab-builds' } else { '.artifacts/builds' }) }
$bindings = @{
    '-astral-baseline-id' = $BaselineId
    '-astral-baseline-path' = $BaselinePath
    '-astral-app-version' = $AppVersion
    '-astral-content-version' = $ContentVersion
    '-astral-android-version-code' = $AndroidVersionCode
    '-astral-output-root' = $OutputRoot
    '-astral-offline-path' = $OfflinePath
    '-astral-content-manifest' = $ContentManifestUrl
    '-astral-content-signature' = $ContentSignatureUrl
    '-astral-content-public-key' = $ContentPublicKey
}
foreach ($name in $bindings.Keys) {
    $value = $bindings[$name]
    if (-not $value) { continue }
    if ($name -in '-astral-baseline-path','-astral-output-root','-astral-offline-path','-astral-content-public-key') {
        $value = [IO.Path]::GetFullPath($value, (Get-Location).ProviderPath)
    }
    if ("$value" -match '["\r\n]') { throw "Invalid value for $name." }
    $trailingBackslashes = "$value".Length - "$value".TrimEnd('\').Length
    $arguments += @($name, ('"' + $value + ('\' * $trailingBackslashes) + '"'))
}
switch ($Mode) {
    'Compile' { $arguments += '-quit' }
    'RefreshGearCards' { $arguments += @('-quit','-executeMethod','AstralOath.Editor.GearCardImporter.Refresh') }
    { $_ -in 'EditMode','PlayMode' } {
        $arguments += @('-runTests','-testPlatform',$Mode,'-testResults',"`"$(Join-Path $reports "$Mode.xml")`"")
        if ($TestFilter) { $arguments += @('-testFilter', $TestFilter) }
    }
    default {
        $legacyMethod = @{ImportTmp='ImportTmpEssentials';Generate='CreateDemo';Windows='BuildWindows';AndroidAstc='BuildAndroidAstc';AndroidEtc2='BuildAndroidEtc2'}[$Mode]
        $builderMethod = @{
            HotWindows='BuildHotWindows'
            HotAndroidAstc='BuildHotAndroidAstc'
            HotAndroidEtc2='BuildHotAndroidEtc2'
            InstallHybridCLR='Install'
            CheckHybridCLR='CheckEnvironment'
            CheckCompatibility='CheckCompatibility'
        }[$Mode]
        $characterMethod = @{
            CharacterLabWindows='AstralOath.Editor.CharacterLabBuild.BuildWindows'
            GenerateCharacterLab='AstralOath.Editor.CharacterLabSceneBuilder.CreateScene'
            ValidateCharacterLab='AstralOath.Editor.CharacterLabBuild.Validate'
        }[$Mode]
        $execute = if ($characterMethod) { $characterMethod } elseif ($legacyMethod) { "AstralOath.Editor.FoundationBuilder.$legacyMethod" }
            else { "AstralOath.Editor.HotUpdateBuilder.$builderMethod" }
        $arguments += @('-quit','-executeMethod', $execute)
    }
}
$oldToolRoot = $env:ASTRAL_BUILD_TOOL_ROOT
$oldSigningKey = $env:ASTRAL_SIGNING_KEY
$oldSourceRoot = $env:ASTRAL_SOURCE_ROOT
try {
    $env:ASTRAL_BUILD_TOOL_ROOT = $repo
    # 隔离工程不会复制本机 .artifacts，首次导入装备图册前传入同一只读来源。
    $hint = Join-Path $repo '.artifacts/GearCards/SourceRoot.txt'
    if ([string]::IsNullOrWhiteSpace($oldSourceRoot) -and [IO.File]::Exists($hint)) {
        $env:ASTRAL_SOURCE_ROOT = [IO.File]::ReadAllText($hint).Trim()
    }
    if ($isCharacterLab) { $env:ASTRAL_SIGNING_KEY = $null } elseif ($SigningKey) { $env:ASTRAL_SIGNING_KEY = [IO.Path]::GetFullPath($SigningKey, (Get-Location).ProviderPath) }
    $process = Start-Process -FilePath $Unity -ArgumentList $arguments -WindowStyle Hidden -PassThru
} finally {
    $env:ASTRAL_BUILD_TOOL_ROOT = $oldToolRoot
    $env:ASTRAL_SIGNING_KEY = $oldSigningKey
    $env:ASTRAL_SOURCE_ROOT = $oldSourceRoot
}
if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
    $process.Kill($true)
    throw "Unity $Mode exceeded the timeout. See $log"
}
Write-Output "Unity $Mode exit=$($process.ExitCode); log=$log"
if ($process.ExitCode -ne 0) { Get-Content -LiteralPath (Resolve-NamePath -Path $log) -Tail 70; exit $process.ExitCode }
if ($Mode -in 'Windows','AndroidAstc','AndroidEtc2','HotWindows','HotAndroidAstc','HotAndroidEtc2') {
    . "$PSScriptRoot/GearPackage.ps1"
    $built = @(Select-String -LiteralPath $log -Pattern '^ASTRAL_BUILD_OK (.+)$')
    if ($built.Count -ne 1) { throw '无法确定本次构建的资源输出目录。' }
    Assert-GearPackage (Join-Path $built[0].Matches[0].Groups[1].Value.Trim() 'bundles')
}
if ($Mode -in 'EditMode','PlayMode') {
    $result = Join-Path $reports "$Mode.xml"
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $result))) { throw 'Unity did not produce a test report' }
    [xml]$xml = Get-Content -LiteralPath (Resolve-NamePath -Path $result) -Raw
    if ($xml.'test-run'.result -ne 'Passed' -or [int]$xml.'test-run'.total -eq 0) { throw "Unity tests did not pass: $($xml.'test-run'.result)" }
    Write-Output "Tests: $($xml.'test-run'.total), passed=$($xml.'test-run'.passed), failed=$($xml.'test-run'.failed)"
}
