#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('Init','Plan','Build')][string]$Action = 'Build',
    [ValidateSet('Windows','Android','Both')][string]$Platform,
    [ValidateSet('Hot','Full')][string]$Kind,
    [ValidateSet('Astc','Etc2')][string]$Texture = 'Etc2',
    [Alias('Profile')][string]$Config = 'UserSettings/PackageLocal.json',
    # 仅供本机双端日常热更入口使用。保留默认打包与强更路径的行为。
    [switch]$DailyHotfix,
    # 已发布的同平台 QuickPackage 批次。完整构建显式指定，日常热更按本机已发布版本自动选取。
    [string]$BaseBuildRun,
    [ValidateRange(1L, [long]::MaxValue)][long]$ContentVersion,
    [string]$AppVersion,
    [ValidateRange(1, 2147483647)][int]$AndroidVersionCode,
    [ValidateRange(60, 14400)][int]$TimeoutSeconds = 14400
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$utf8 = [Text.UTF8Encoding]::new($false)
function Resolve-Local([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) { throw 'A required local path is empty.' }
    $path = [IO.Path]::GetFullPath($Value, $repository)
    if ($path -match '[^\x20-\x7e]') { throw 'Build paths must contain ASCII characters only.' }
    return $path
}
function Assert-Child([string]$Path, [string]$Parent) {
    if (-not $Path.StartsWith($Parent.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase)) { throw 'The output must stay inside its owned artifact root.' }
    for ($entry = $Path; $entry; $entry = [IO.Path]::GetDirectoryName($entry)) {
        if ([IO.Directory]::Exists($entry) -and (([IO.File]::GetAttributes($entry) -band [IO.FileAttributes]::ReparsePoint) -ne 0)) { throw 'Build outputs cannot traverse a directory link.' }
        if ($entry -eq $Parent) { break }
    }
}
function Read-Json([string]$Path) {
    if (-not [IO.File]::Exists($Path)) { throw "Required file is missing: $Path" }
    return [IO.File]::ReadAllText($Path) | ConvertFrom-Json -AsHashtable
}
function Write-Json([string]$Path, $Value) {
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path)) | Out-Null
    $temporary = $Path + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
    [IO.File]::WriteAllText($temporary, ($Value | ConvertTo-Json -Depth 40), $utf8)
    [IO.File]::Move($temporary, $Path, $true)
}
# Value 为待检查的网址，AllowHttp 仅供本机开发，Production 标记正式包，GameApi 表示游戏根地址。返回规范化的 string，非法时中止。
function Check-Endpoint([string]$Value, [bool]$AllowHttp, [bool]$Production, [switch]$GameApi) {
    $uri = $null
    if (-not [Uri]::TryCreate($Value, [UriKind]::Absolute, [ref]$uri) -or $uri.UserInfo -or $uri.Query -or $uri.Fragment -or
        ($uri.Scheme -ne 'https' -and -not ($AllowHttp -and $uri.Scheme -eq 'http' -and $uri.IsLoopback))) {
        throw 'Endpoints require HTTPS (explicit development may use loopback HTTP), without credentials/query/fragment.'
    }
    $name = $uri.IdnHost.TrimEnd('.')
    if ($Production -and ($uri.IsLoopback -or $name -in @('localhost','0.0.0.0','::','invalid') -or $name.EndsWith('.invalid'))) {
        throw 'Production endpoints cannot use local, unspecified or placeholder hosts.'
    }
    if ($GameApi) {
        if ($uri.AbsolutePath -ne '/') { throw 'GameApiUrl must be an origin without a path prefix.' }
        return $uri.GetLeftPart([UriPartial]::Authority)
    }
    return $uri.AbsoluteUri
}
$configPath = Resolve-Local $Config
if ($Action -eq 'Init') {
    if ([IO.File]::Exists($configPath)) { Write-Output "Local settings retained: $configPath"; exit 0 }
    Write-Json $configPath (Read-Json (Join-Path $PSScriptRoot 'Content/PackageExample.json'))
    Write-Output "Edit local settings before building: $configPath"; exit 0
}
if (-not $Platform -or -not $Kind) {
    if ($Action -eq 'Plan') { throw 'Plan requires explicit -Platform and -Kind.' }
    if (-not $Platform) {
        $Platform = switch (Read-Host 'Platform: 1 Windows, 2 Android, 3 Both') { '1' {'Windows'} '2' {'Android'} '3' {'Both'} default {throw 'Invalid platform selection.'} }
    }
    if (-not $Kind) {
        $Kind = switch (Read-Host 'Package: 1 Hot update, 2 Full minimal player + signed content') { '1' {'Hot'} '2' {'Full'} default {throw 'Invalid package selection.'} }
    }
}
$originalConfig = [IO.File]::ReadAllText($configPath)
$settings = Read-Json $configPath
if ($DailyHotfix) {
    if ($Kind -ne 'Hot' -or $Platform -ne 'Both' -or $Texture -ne 'Etc2' -or $settings.Development) {
        throw '日常入口仅允许正式双端热更。'
    }
    $daily = Read-Json (Join-Path $repository 'UserSettings/HotfixLocal.json')
    . (Join-Path $PSScriptRoot 'Hotfix/Inputs.ps1')
}
foreach ($boolean in 'Development','DevelopmentHttp') { if ($settings[$boolean] -isnot [bool]) { throw "$boolean must be a JSON boolean." } }
if ($settings.DevelopmentHttp -and -not $settings.Development) { throw 'DevelopmentHttp also requires Development=true.' }
$version = if ($PSBoundParameters.ContainsKey('ContentVersion')) { $ContentVersion } else { [long]$settings.ContentVersion }
$applicationVersion = if ($AppVersion) { $AppVersion } else { [string]$settings.AppVersion }
$code = if ($PSBoundParameters.ContainsKey('AndroidVersionCode')) { $AndroidVersionCode } else { [int]$settings.AndroidVersionCode }
$parsedVersion = $null
if ($version -lt 1 -or $version -eq [long]::MaxValue -or $code -lt 1 -or -not [Version]::TryParse($applicationVersion, [ref]$parsedVersion)) { throw 'Positive resource/versionCode and a valid application version are required.' }
$artifactRoot = Join-Path $repository '.artifacts'
$outputRoot = Resolve-Local $settings.OutputRoot
$releaseRoot = Resolve-Local $settings.ReleaseRoot
Assert-Child $outputRoot $artifactRoot
Assert-Child $releaseRoot $artifactRoot
if ($outputRoot -eq $releaseRoot -or $outputRoot.StartsWith($releaseRoot + [IO.Path]::DirectorySeparatorChar) -or $releaseRoot.StartsWith($outputRoot + [IO.Path]::DirectorySeparatorChar)) { throw 'Build and signed release roots must be separate.' }
$gameApiUrl = ''
if (-not $settings.Development) {
    if (-not $settings['GameApiUrl']) { throw 'Production requires GameApiUrl.' }
    $gameApiUrl = Check-Endpoint $settings.GameApiUrl $false $true -GameApi
}
$targets = @()
$names = if ($Platform -eq 'Both') { @('Windows', ('Android' + $Texture)) } elseif ($Platform -eq 'Android') { @( 'Android' + $Texture ) } else { @('Windows') }
$mirrors = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($name in $names) {
    $local = $settings[$name]
    if ($local -isnot [Collections.IDictionary]) { throw "Missing target settings: $name" }
    $projectName = [string]$local.ProjectName
    if ($projectName -notmatch '^Unity[A-Za-z0-9]{1,15}$' -or -not $mirrors.Add($projectName)) { throw 'Use a different ASCII Unity mirror name (at most 20 letters/digits) for each selected target.' }
    $variant = switch ($name) { 'Windows' {'Win64'} 'AndroidAstc' {'Android-ASTC'} 'AndroidEtc2' {'Android-ETC2'} }
    $nativePlatform = if ($name -eq 'Windows') { 'StandaloneWindows64' } else { 'Android' }
    $baseline = if ($local.BaselinePath) { Resolve-Local $local.BaselinePath } else { '' }
    $expected = ''
    if ($Kind -eq 'Hot') {
        if (-not $baseline) { throw "No mother package for $name; build Full first." }
        $archive = Read-Json (Join-Path $baseline 'baseline.complete.json')
        $player = Read-Json (Join-Path $baseline 'player-baseline.json')
        $receipt = Read-Json (Join-Path $baseline 'package.complete.json')
        $expected = [string]$player.baselineId
        if ($expected -notmatch '^[a-fA-F0-9]{32}$' -or $archive.player.baselineId -ne $expected -or $receipt.baselineId -ne $expected -or
            $archive.variant -ne $variant -or $player.platform -ne $nativePlatform -or $player.architecture -ne $(if ($name -eq 'Windows') {'x64'} else {'ARM64'}) -or
            $archive.profileId -ne 'Foundation' -or $archive.packageName -ne 'Foundation' -or
            [long]$archive.contentVersion -ne [long]$receipt.contentVersion -or
            $receipt.packageDirectory -cne ('bundles/' + $nativePlatform + '/Foundation/foundation-' + $archive.contentVersion) -or
            -not [IO.Directory]::Exists((Join-Path $baseline 'stripped-aot'))) { throw "Incompatible or incomplete mother package for $name." }
        if ($version -le [long]$archive.contentVersion -or $version -le [long]$receipt.contentVersion) { throw 'Hot resource version must be greater than the archived version.' }
        if ($player.appVersion -ne $applicationVersion) { throw 'A hot update must retain the mother application version.' }
        $endpointPath = Join-Path $baseline 'PlayerEndpoint.json'
        if (-not $settings.Development -or [IO.File]::Exists($endpointPath)) {
            $endpoint = Read-Json $endpointPath
            if ($endpoint.development -isnot [bool] -or $endpoint.development -ne $settings.Development -or
                $endpoint.gameApiUrl -cne $gameApiUrl) { throw 'Changing the player environment or GameApiUrl requires Full.' }
        }
    } else {
        $null = Check-Endpoint $local.ManifestUrl $settings.DevelopmentHttp (-not $settings.Development)
        $null = Check-Endpoint $local.SignatureUrl $settings.DevelopmentHttp (-not $settings.Development)
    }
    $targets += [ordered]@{platform=$nativePlatform;variant=$variant;projectName=$projectName;mode=$(if ($Kind -eq 'Hot') {'Hot' + $name} else {$name});sourceRoot=(Join-Path $artifactRoot $projectName);expectedBaselineId=$expected;baselinePath=$baseline;outputRoot=$outputRoot;releaseRoot=$releaseRoot;manifestUrl=[string]$local.ManifestUrl;signatureUrl=[string]$local.SignatureUrl;minimal=($Kind -eq 'Full');settingsKey=$name}
}
$plan = [ordered]@{action=$Action;gameApiUrl=$gameApiUrl;kind=$Kind;contentVersion=$version;appVersion=$applicationVersion;androidVersionCode=$code;texture=$Texture;compatibilityChecked=$false;targets=$targets}
if ($Action -eq 'Plan') { $plan | ConvertTo-Json -Depth 20; exit 0 }
$unity = Resolve-Local $settings.Unity
if (-not [IO.File]::Exists($unity)) { throw "Unity executable not found: $unity" }
$privatePath = Resolve-Local $settings.SigningKey
$publicPath = Resolve-Local $settings.ContentPublicKey
$private = [Security.Cryptography.RSA]::Create()
try {
    $private.ImportFromPem([IO.File]::ReadAllText($privatePath))
    $public = Read-Json $publicPath
    $parameters = $private.ExportParameters($false)
    if ([Convert]::ToBase64String($parameters.Modulus) -cne $public.modulus -or [Convert]::ToBase64String($parameters.Exponent) -cne $public.exponent -or $private.KeySize -lt 2048) { throw 'The content private key does not match the player public key (RSA >=2048 required).' }
    $trustPem = $private.ExportSubjectPublicKeyInfoPem()
} finally { $private.Dispose() }
if ($Kind -eq 'Full' -and $Platform -ne 'Windows') {
    $credentials = @('ASTRAL_ANDROID_KEYSTORE','ASTRAL_ANDROID_ALIAS','ASTRAL_ANDROID_STORE_PASS','ASTRAL_ANDROID_ALIAS_PASS') | ForEach-Object { [Environment]::GetEnvironmentVariable($_) }
    $provided = @($credentials | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }).Count
    if (($provided -gt 0 -and $provided -ne 4) -or (-not $settings.Development -and $provided -ne 4)) { throw 'Android signing requires all four ASTRAL_ANDROID_* values; development without any values may use debug signing.' }
    if ($provided -eq 4 -and (-not [IO.Path]::IsPathFullyQualified($credentials[0]) -or -not [IO.File]::Exists($credentials[0]))) { throw 'Android keystore must be an existing absolute path.' }
}
. (Join-Path $PSScriptRoot 'Content/PlayerInputs.ps1')
$runId = [Guid]::NewGuid().ToString('N')
$runRoot = Join-Path $artifactRoot ('QuickPackage/Run' + $runId)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($runRoot)) | Out-Null
$lock = $null
$results = @()
$profileAdvanced = $false
function Protect-Log([string]$Value) {
    foreach ($key in 'ASTRAL_ANDROID_STORE_PASS','ASTRAL_ANDROID_ALIAS_PASS') {
        $secret = [Environment]::GetEnvironmentVariable($key)
        if ($secret) { $Value = $Value.Replace($secret, '[REDACTED]') }
    }
    return $Value
}
function Run-Tool([string]$Script, [string[]]$Arguments, [string]$Label) {
    $info = [Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'pwsh.exe'))
    $info.UseShellExecute=$false; $info.CreateNoWindow=$true; $info.WorkingDirectory=$repository
    $info.Environment['ASTRAL_GAME_API_URL'] = $gameApiUrl
    [void]$info.Environment.Remove('ASTRAL_BUNDLE_REFERENCE')
    [void]$info.Environment.Remove('ASTRAL_BUNDLE_REPORT')
    if ($bundleRefs.ContainsKey($Label)) {
        $info.Environment['ASTRAL_BUNDLE_REFERENCE'] = $bundleRefs[$Label].release
        $info.Environment['ASTRAL_BUNDLE_REPORT'] = $bundleRefs[$Label].report
    }
    $info.RedirectStandardOutput=$true; $info.RedirectStandardError=$true
    foreach ($argument in @('-NoProfile','-NonInteractive','-File',$Script) + $Arguments) { $info.ArgumentList.Add($argument) }
    Write-Host "[$Label] Running..."
    $process = [Diagnostics.Process]::Start($info)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $out = Protect-Log $stdout.GetAwaiter().GetResult(); $err = Protect-Log $stderr.GetAwaiter().GetResult()
        [IO.File]::WriteAllText((Join-Path $runRoot ($Label + '.log')), ($out + "`n" + $err), $utf8)
        if ($timedOut) { throw "Timed out: $Label; see this run's log." }
        if ($process.ExitCode -ne 0) { throw "$Label failed (exit $($process.ExitCode)); see this run's log." }
    } finally { $process.Dispose() }
}
# 根据目标平台将构建目录中的客户端复制到交付目录。无返回值，Android 导出前检查音频运行库。
function Export-Client($Target, [string]$BuildOutput, [string]$Destination) {
    [IO.Directory]::CreateDirectory($Destination) | Out-Null
    if ($Target.variant -ne 'Win64') {
        $apks = @(Get-ChildItem -LiteralPath $BuildOutput -File -Filter '*.apk')
        if ($apks.Count -ne 1) { throw 'Expected exactly one completed Android APK.' }
        & (Join-Path $PSScriptRoot 'CheckAndroidFmod.ps1') -Apk $apks[0].FullName
        Copy-Item -LiteralPath $apks[0].FullName -Destination $Destination
    } else {
        $players = @(Get-ChildItem -LiteralPath $BuildOutput -File -Filter '*.exe' | Where-Object { [IO.Directory]::Exists((Join-Path $BuildOutput ($_.BaseName + '_Data'))) })
        if ($players.Count -ne 1) { throw 'Expected exactly one completed Windows player.' }
        $player = $players[0]
        Copy-Item -LiteralPath $player.FullName -Destination $Destination
        $crashHandler = Join-Path $BuildOutput 'UnityCrashHandler64.exe'
        if ([IO.File]::Exists($crashHandler)) { Copy-Item -LiteralPath $crashHandler -Destination $Destination }
        Get-ChildItem -LiteralPath $BuildOutput -File -Filter '*.dll' | Copy-Item -Destination $Destination
        Copy-Item -LiteralPath (Join-Path $BuildOutput ($player.BaseName + '_Data')) -Destination $Destination -Recurse
        if ([IO.Directory]::Exists((Join-Path $Destination ($player.BaseName + '_Data/StreamingAssets/yoo/Foundation')))) { throw 'Unexpected embedded business content in the minimal player.' }
    }
    Copy-Item -LiteralPath (Join-Path $BuildOutput 'player-baseline.json') -Destination $Destination
    $files = @(Get-ChildItem -LiteralPath $Destination -File -Recurse | ForEach-Object { @{path=[IO.Path]::GetRelativePath($Destination,$_.FullName).Replace('\','/');sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant();bytes=$_.Length} })
    Write-Json (Join-Path $Destination 'ClientFiles.json') $files
    if ($Target.variant -eq 'Win64') { [IO.Compression.ZipFile]::CreateFromDirectory($Destination, $Destination + '.zip') }
}
try {
    $lock = [IO.File]::Open((Join-Path $artifactRoot 'QuickPackage/Build.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    [IO.Directory]::CreateDirectory($runRoot) | Out-Null
    Write-Json (Join-Path $runRoot 'Plan.json') $plan
    $trust = Join-Path $runRoot 'Trust.pem'
    [IO.File]::WriteAllText($trust, $trustPem, $utf8)
    if (-not ('AstralOath.Editor.ReplayInputs' -as [type])) {
        Add-Type -Path (Join-Path $repository 'Assets/Game/Editor/ReplayInputs.cs')
    }
    $expectedFingerprint = [AstralOath.Editor.ReplayInputs]::Fingerprint($repository)
    $expectedArchiveId = [AstralOath.Editor.ReplayInputs]::ArchiveId($expectedFingerprint)
    $bundleRefs = @{}
    foreach ($target in $targets) {
        $canRestore = $Kind -eq 'Full' -or [IO.File]::Exists((Join-Path $target.baselinePath 'BundleBasis.json'))
        if ($BaseBuildRun -and (!$canRestore -or $DailyHotfix)) {
            throw 'Explicit bundle references require a supported player and a non-daily build.'
        }
        if ($BaseBuildRun -or ($DailyHotfix -and $canRestore)) {
            . (Join-Path $PSScriptRoot 'Content/BundleBase.ps1')
            $batchPath = if ($BaseBuildRun) { Resolve-Local $BaseBuildRun } else { '' }
            $priorRelease = if ($DailyHotfix) { Resolve-Local $daily.Reference[$target.settingsKey] } else { '' }
            $bundleRefs[($target.variant + 'Build')] = Resolve-BundleReference $artifactRoot $batchPath $priorRelease $target.variant $version $trust
        }
        $mirror = $target.sourceRoot
        Assert-Child $mirror $artifactRoot
        $marker = Join-Path $mirror 'PackageOwner.json'
        if ([IO.Directory]::Exists($mirror)) {
            if (-not [IO.File]::Exists($marker) -and @(Get-ChildItem -LiteralPath $mirror -Force).Count -gt 0) { throw 'An existing Unity project is not owned by this wrapper; choose a new ProjectName.' }
            if ([IO.File]::Exists($marker)) {
                $owner = Read-Json $marker
                if ($owner.repository -ne $repository -or $owner.variant -ne $target.variant) { throw 'Unity mirror ownership does not match this build.' }
            }
        }
        if ($IsWindows) {
            $active = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object {
                if (-not $_.CommandLine) { return $false }
                $projectArgument = [regex]::Match($_.CommandLine, '(?:^|\s)-projectPath\s+(?:"([^"]+)"|([^\s"]+))', 'IgnoreCase')
                if (-not $projectArgument.Success) { return $false }
                $projectValue = if ($projectArgument.Groups[1].Success) { $projectArgument.Groups[1].Value } else { $projectArgument.Groups[2].Value }
                [IO.Path]::GetFullPath($projectValue).TrimEnd([char]92,[char]47).Equals($mirror.TrimEnd([char]92,[char]47), [StringComparison]::OrdinalIgnoreCase)
            })
            if ($active.Count) { throw 'The owned mirror is open in Unity; close that mirror before building.' }
        }
        [IO.Directory]::CreateDirectory($mirror) | Out-Null
        Write-Json $marker @{tool='BuildPackage';repository=$repository;variant=$target.variant}
        $targetReport = Join-Path $runRoot $target.variant
        [IO.Directory]::CreateDirectory($targetReport) | Out-Null
        $common = @('-Unity',$unity,'-ProjectName',$target.projectName,'-ReportRoot',$targetReport,'-TimeoutSeconds',"$TimeoutSeconds")
        if ($settings.Development) { $common += '-Development' }
        if ($settings.DevelopmentHttp) { $common += '-DevelopmentHttp' }
        $buildTarget = if ($target.variant -eq 'Win64') {'Win64'} else {"Android$Texture"}
        Run-Tool (Join-Path $PSScriptRoot 'InvokeUnity.ps1') (@('-Mode','Prepare') + $common) ($target.variant + 'Prepare')
        # 已分发的修订安装包与初版共用热更母包。仅在隔离镜像中按精确字节还原已审差异，此后仍须完整核验。
        if ($DailyHotfix -and $daily.RestoreInputs) {
            $approved = Join-Path $repository ('UserSettings/HotfixInputs/' + $target.variant)
            Restore-HotfixInputs -Workspace $mirror -Profile $approved -Baseline $target.baselinePath | Out-Host
        }
        if ([AstralOath.Editor.ReplayInputs]::Fingerprint($mirror) -cne $expectedFingerprint) {
            throw 'The Unity mirror has different battle rules from this publication.'
        }
        Write-Json (Join-Path $mirror 'UserSettings/AstralOathBuild.json') @{appVersion=$applicationVersion;androidVersionCode=$code;contentVersion=$version;outputRoot=$outputRoot;signingKey='';development=$settings.Development;developmentHttp=$settings.DevelopmentHttp}
        # Capture author inputs before Install/Build derives HybridCLR settings.
        # Prepare restores those same author bytes on the next run.
        if ($Kind -eq 'Hot') {
            Assert-AstralPlayerInputs -RepositoryRoot $mirror -IndexPath (Join-Path $target.baselinePath 'PlayerInputs.json')
            $oldTrust = Read-Json (Join-Path $target.baselinePath 'PlayerTrust.json')
            if ($oldTrust.modulus -cne $public.modulus -or $oldTrust.exponent -cne $public.exponent) { throw 'Changing the player trust key requires Full.' }
        }
        $inputs = if ($Kind -eq 'Full') { New-AstralPlayerInputIndex -RepositoryRoot $mirror } else { $null }
        $runtime = Join-Path $mirror 'HybridCLRData/LocalIl2CppData-WindowsEditor/il2cpp/libil2cpp/hybridclr'
        $setupMode = if ([IO.Directory]::Exists($runtime)) {'CheckHybridCLR'} else {'InstallHybridCLR'}
        Run-Tool (Join-Path $PSScriptRoot 'InvokeUnity.ps1') (@('-Mode',$setupMode,'-BuildTarget',$buildTarget,'-NoSync','-Graphics') + $common) ($target.variant + $setupMode)
        if ($Kind -eq 'Hot') {
            Run-Tool (Join-Path $PSScriptRoot 'InvokeUnity.ps1') (@('-Mode','CheckCompatibility','-BuildTarget',$buildTarget,'-NoSync','-Graphics','-BaselinePath',$target.baselinePath,'-BaselineId',$target.expectedBaselineId) + $common) ($target.variant + 'Compatibility')
        }
        $arguments = @('-Mode',$target.mode,'-NoSync','-Graphics','-SkipSigning','-OutputRoot',$outputRoot,'-ContentVersion',"$version",'-AppVersion',$applicationVersion,'-AndroidVersionCode',"$code") + $common
        if ($Kind -eq 'Hot') { $arguments += @('-BaselinePath',$target.baselinePath,'-BaselineId',$target.expectedBaselineId) }
        else { $arguments += @('-Minimal','-ContentManifestUrl',$target.manifestUrl,'-ContentSignatureUrl',$target.signatureUrl,'-ContentPublicKey',$publicPath) }
        Run-Tool (Join-Path $PSScriptRoot 'InvokeUnity.ps1') $arguments ($target.variant + 'Build')
        $nativeLog = Join-Path $targetReport ($target.mode + '.log')
        if (-not [IO.File]::Exists($nativeLog)) { throw 'The current Unity run did not produce its build log.' }
        $success = [regex]::Matches([IO.File]::ReadAllText($nativeLog), '(?m)^ASTRAL_BUILD_OK (.+)\r?$')
        if ($success.Count -ne 1) { throw 'Expected exactly one ASTRAL_BUILD_OK in the current Unity run.' }
        $buildOutput = Resolve-Local $success[0].Groups[1].Value.Trim()
        Assert-Child $buildOutput $outputRoot
        $receipt = Read-Json (Join-Path $buildOutput 'package.complete.json')
        if ([long]$receipt.contentVersion -ne $version -or $receipt.baselineId -notmatch '^[0-9a-fA-F]{32}$' -or ($Kind -eq 'Hot' -and $receipt.baselineId -ne $target.expectedBaselineId)) { throw 'The completed build does not match this request.' }
        if ($Kind -eq 'Full') {
            $player = Read-Json (Join-Path $buildOutput 'player-baseline.json')
            $archive = Read-Json (Join-Path $buildOutput 'baseline.complete.json')
            if ($player.baselineId -ne $receipt.baselineId -or $player.platform -ne $target.platform -or $archive.variant -ne $target.variant -or $player.appVersion -ne $applicationVersion -or -not $player.requiresDownloadedContent) { throw 'The full build is not the requested minimal mother package.' }
            Write-Json (Join-Path $buildOutput 'PlayerInputs.json') $inputs
            Write-Json (Join-Path $buildOutput 'PlayerEndpoint.json') @{development=$settings.Development;gameApiUrl=$gameApiUrl}
            Copy-Item -LiteralPath $publicPath -Destination (Join-Path $buildOutput 'PlayerTrust.json')
        }
        $release = Join-Path $releaseRoot ($target.variant + '-v' + $version + '-' + [Guid]::NewGuid().ToString('N'))
        if ($receipt.replayFingerprint -isnot [string] -or $receipt.replayFingerprint -cne $expectedFingerprint) {
            throw 'Completed battle rules do not match the original publication inputs.'
        }
        $signArgs = @('-BuildOutput',$buildOutput,'-Key',$privatePath,'-SourceRoot',$mirror,'-Release',$release,
            '-PresentationArchiveId',$expectedArchiveId)
        $previousBuild = $bundleRefs[($target.variant + 'Build')]
        if ($previousBuild) {
            $signArgs += @('-BaseRelease',$previousBuild.release,'-BaseReport',$previousBuild.report)
        }
        Run-Tool (Join-Path $PSScriptRoot 'Content/PackageUnity.ps1') $signArgs ($target.variant + 'Sign')
        Run-Tool (Join-Path $PSScriptRoot 'Content/Release.ps1') @('-Action','Verify','-Key',$trust,'-SourceRoot',$mirror,'-Release',$release,'-SchemaVersion','3') ($target.variant + 'Verify')
        $manifest = Read-Json (Join-Path $release 'manifest.json')
        $signedIdentity = @($manifest.files | Where-Object { $_.path -ceq 'ReplayIdentity.json' })
        $marker = 'yooasset/Foundation/Foundation.version'
        if ($signedIdentity.Count -ne 1 -or $marker -cnotin $manifest.files.path -or
            @($manifest.files | Where-Object { $_.path -like 'yooasset/ReplayArchive/*' }).Count) {
            throw 'ReplayIdentity.json must reference only Foundation in the verified release.'
        }
        $identity = Read-Json (Join-Path $release 'ReplayIdentity.json')
        if ($identity.archiveId -cne $expectedArchiveId -or $identity.baselineId -cne $receipt.baselineId -or
            $identity.presentationContract -ne 2 -or $identity.presentationPackage -cne 'Foundation' -or
            $identity.architecture -cne $(if ($target.platform -eq 'Android') {'ARM64'} else {'x64'}) -or
            $identity.platform -cne $target.platform -or $identity.packageVersion -cne "foundation-$version") {
            throw 'ReplayIdentity.json does not match the requested publication, platform, baseline or version.'
        }
        if ($DailyHotfix) {
            # 只处理本批已验签的等值副本，避免每次资源小改都永久增加三套完整资源。
            $reference = Resolve-Local $daily.Reference[$target.settingsKey]
            & (Join-Path $PSScriptRoot 'Hotfix/Compact.ps1') -Release $release -SignLog (Join-Path $runRoot ($target.variant + 'Sign.log')) -BaselineContent $reference -BuildOutput $buildOutput | Out-Host
        }
        $client = ''
        if ($Kind -eq 'Full') {
            $client = Join-Path $runRoot ($target.variant + 'Client')
            Export-Client $target $buildOutput $client
            $settings[$target.settingsKey].BaselinePath = $buildOutput
        }
        $results += @{variant=$target.variant;buildOutput=$buildOutput;release=$release;client=$client;baselineId=$receipt.baselineId;archiveId=$identity.archiveId;contentVersion=$version}
        Write-Json (Join-Path $runRoot 'Progress.json') $results
    }
    $settings.ContentVersion = $version + 1
    $settings.AppVersion = $applicationVersion
    $settings.AndroidVersionCode = $code
    if ([IO.File]::ReadAllText($configPath) -cne $originalConfig) { throw 'Local settings changed during the build; refusing to overwrite them.' }
    Write-Json $configPath $settings
    $profileAdvanced = $true
    Write-Json (Join-Path $runRoot 'Complete.json') @{status='Verified';kind=$Kind;targets=$results;deployed=$false}
    Write-Host "Verified build artifacts: $runRoot"
    if ($DailyHotfix) { return $runRoot }
    $results | ConvertTo-Json -Depth 12
} catch {
    if ($profileAdvanced) {
        try {
            $restore = $configPath + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
            [IO.File]::WriteAllText($restore, $originalConfig, $utf8)
            [IO.File]::Move($restore, $configPath, $true)
            $profileAdvanced = $false
        } catch { Write-Warning 'Local settings rollback failed; inspect the local version before retrying.' }
    }
    if ($lock -and [IO.Directory]::Exists($runRoot)) {
        Write-Json (Join-Path $runRoot 'Failed.json') @{status='Failed';error=(Protect-Log $_.Exception.Message);completedTargets=$results;profileAdvanced=$profileAdvanced;deployed=$false}
    }
    throw
} finally { if ($lock) { $lock.Dispose() } }
