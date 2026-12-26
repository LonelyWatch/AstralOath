#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SubjectPath = (Join-Path $PSScriptRoot '../BuildPackage.ps1'),
    [switch]$IncludeBuildHarness,
    [string]$CaseFilter = '*'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$subject = [IO.Path]::GetFullPath($SubjectPath)
if (-not [IO.File]::Exists($subject)) {
    throw 'BuildPackage.ps1 is unavailable. This is a test setup error, not a product regression.'
}
$runRoot = Join-Path $repository ('.artifacts/QuickPackage/WrapperTests/Run' + [Guid]::NewGuid().ToString('N').Substring(0,12))
$fixture = $runRoot
$toolsRoot = Join-Path $fixture 'Tools'
[IO.Directory]::CreateDirectory($toolsRoot) | Out-Null
[IO.Directory]::CreateDirectory((Join-Path $toolsRoot 'Content')) | Out-Null
[IO.Directory]::CreateDirectory((Join-Path $fixture 'UserSettings')) | Out-Null
Copy-Item -LiteralPath $subject -Destination (Join-Path $toolsRoot 'BuildPackage.ps1')
Copy-Item -LiteralPath (Join-Path $repository 'Tools/CheckAndroidFmod.ps1') -Destination $toolsRoot
$example = Join-Path $repository 'Tools/Content/PackageExample.json'
if ([IO.File]::Exists($example)) { Copy-Item -LiteralPath $example -Destination (Join-Path $toolsRoot 'Content/PackageExample.json') }
$results = [Collections.Generic.List[object]]::new()
$pwsh = (Get-Process -Id $PID).Path
$profilePath = Join-Path $fixture 'UserSettings/PackageLocal.json'
$tracePath = Join-Path $runRoot 'Calls.jsonl'
$androidKeys = @('ASTRAL_ANDROID_KEYSTORE','ASTRAL_ANDROID_ALIAS','ASTRAL_ANDROID_STORE_PASS','ASTRAL_ANDROID_ALIAS_PASS')
$script:invocationNumber = 0

function Write-Json([string]$Path, $Value) {
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path)) | Out-Null
    [IO.File]::WriteAllText($Path, ($Value | ConvertTo-Json -Depth 30), [Text.UTF8Encoding]::new($false))
}

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Assert-Equal($Actual, $Expected, [string]$Message) {
    if ($Actual -cne $Expected) { throw ($Message + "; expected '$Expected', got '$Actual'.") }
}

function New-Profile {
    return @{
        Unity = 'Tools/FixtureUnity.exe'
        AppVersion = '1.2.3'
        ContentVersion = 99
        AndroidVersionCode = 123
        Development = $true
        DevelopmentHttp = $true
        SigningKey = 'UserSettings/MissingPrivate.pem'
        ContentPublicKey = 'UserSettings/Public.pem'
        OutputRoot = '.artifacts/b'
        ReleaseRoot = '.artifacts/Releases'
        Windows = @{ ProjectName='UnityWrapperWin'; BaselinePath='.artifacts/Baselines/Win64'; ManifestUrl='http://127.0.0.1:57001/Windows/manifest.json'; SignatureUrl='http://127.0.0.1:57001/Windows/manifest.sig' }
        AndroidAstc = @{ ProjectName='UnityWrapperAstc'; BaselinePath='.artifacts/Baselines/Astc'; ManifestUrl='http://127.0.0.1:57001/Astc/manifest.json'; SignatureUrl='http://127.0.0.1:57001/Astc/manifest.sig' }
        AndroidEtc2 = @{ ProjectName='UnityWrapperEtc2'; BaselinePath='.artifacts/Baselines/Etc2'; ManifestUrl='http://127.0.0.1:57001/Etc2/manifest.json'; SignatureUrl='http://127.0.0.1:57001/Etc2/manifest.sig' }
    }
}

function Write-Baseline([string]$Name, [string]$Platform, [string]$Variant, [string]$Architecture, [string]$Id) {
    $path = Join-Path $fixture ('.artifacts/Baselines/' + $Name)
    $player = @{
        baselineId=$Id; platform=$Platform; architecture=$Architecture; variant=$Variant
        appVersion='1.2.3'; contentVersion=0; requiresDownloadedContent=$true
    }
    Write-Json (Join-Path $path 'player-baseline.json') $player
    Write-Json (Join-Path $path 'baseline.complete.json') @{
        player=$player; contentVersion=98; variant=$Variant; profileId='foundation'; packageName='Foundation'
        entryAssembly='AstralOath.Client.FoundationDemo';entryType='AstralOath.Client.FoundationDemo.FoundationEntry'
    }
    Write-Json (Join-Path $path 'package.complete.json') @{
        baselineId=$Id; contentVersion=98; packageDirectory=('bundles/' + $Platform + '/Foundation/foundation-98')
        profileId='foundation';packageName='Foundation';entryAssembly='AstralOath.Client.FoundationDemo';entryType='AstralOath.Client.FoundationDemo.FoundationEntry'
    }
    [IO.Directory]::CreateDirectory((Join-Path $path 'stripped-aot')) | Out-Null
    [IO.File]::WriteAllText((Join-Path $path 'stripped-aot/Fixture.dll'), 'fixture; not a real AOT assembly')
}

function Invoke-Subject([string[]]$Arguments, [hashtable]$Environment = @{}) {
    $start = [Diagnostics.ProcessStartInfo]::new($pwsh)
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.RedirectStandardInput = $true
    $start.CreateNoWindow = $true
    # A different cwd detects accidental profile-relative/current-directory resolution.
    $start.WorkingDirectory = [IO.Path]::GetDirectoryName($runRoot)
    foreach ($argument in @('-NoLogo','-NoProfile','-NonInteractive','-File',(Join-Path $toolsRoot 'BuildPackage.ps1')) + $Arguments) {
        $start.ArgumentList.Add($argument)
    }
    foreach ($name in $androidKeys + @('ASTRAL_SIGNING_KEY','WRAPPER_TEST_FAIL_MODE','WRAPPER_TEST_FAIL_STAGE','WRAPPER_TEST_LOG_KIND','WRAPPER_TEST_EDIT_PROFILE','WRAPPER_TEST_INSTALL_MUTATION')) { $start.Environment.Remove($name) | Out-Null }
    $start.Environment['WRAPPER_TEST_TRACE'] = $tracePath
    foreach ($name in $Environment.Keys) { $start.Environment[$name] = [string]$Environment[$name] }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $process.Start() | Out-Null
    $process.StandardInput.Close()
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(45000)) {
        $process.Kill($true)
        throw 'Wrapper timed out. No interactive input or external build is permitted in this suite.'
    }
    $result = @{ ExitCode=$process.ExitCode; Stdout=$stdout.GetAwaiter().GetResult(); Stderr=$stderr.GetAwaiter().GetResult() }
    $process.Dispose()
    $script:invocationNumber++
    Write-Json (Join-Path $runRoot ('Call' + $script:invocationNumber.ToString('D3') + '/Result.json')) $result
    return $result
}

function Get-Plan([string]$Platform, [string]$Kind, [string]$Texture = 'Etc2', [string[]]$Extra = @()) {
    $result = Invoke-Subject (@('-Action','Plan','-Platform',$Platform,'-Kind',$Kind,'-Texture',$Texture,'-Profile',$profilePath) + $Extra)
    Assert-Equal $result.ExitCode 0 'Plan must succeed without Unity or a private key'
    try { return ($result.Stdout | ConvertFrom-Json -AsHashtable) }
    catch { throw ('Plan stdout must contain only machine-readable JSON: ' + $result.Stdout) }
}

function Assert-Rejected([string[]]$Arguments, [string]$Reason, [hashtable]$Environment = @{}) {
    $before = if ([IO.File]::Exists($tracePath)) { [IO.File]::ReadAllText($tracePath) } else { '' }
    $result = Invoke-Subject (@('-Profile',$profilePath) + $Arguments) $Environment
    Assert-True ($result.ExitCode -ne 0) $Reason
    $after = if ([IO.File]::Exists($tracePath)) { [IO.File]::ReadAllText($tracePath) } else { '' }
    Assert-Equal $after $before 'Rejected inputs must not invoke Unity, signing or verification'
    return $result
}

function Test-Case([string]$Name, [scriptblock]$Body) {
    if ($Name -notlike $CaseFilter) { return }
    Write-Json $profilePath (New-Profile)
    [IO.File]::WriteAllText($tracePath, '')
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        & $Body
        $results.Add(@{ Name=$Name; Result='Passed'; Milliseconds=$watch.ElapsedMilliseconds })
        Write-Host ('PASS ' + $Name)
    } catch {
        $results.Add(@{ Name=$Name; Result='Failed'; Milliseconds=$watch.ElapsedMilliseconds; Error=$_.Exception.Message })
        Write-Host ('FAIL ' + $Name + ': ' + $_.Exception.Message)
    }
    $caseRoot = Join-Path $runRoot ('Case' + $results.Count.ToString('D3'))
    [IO.Directory]::CreateDirectory($caseRoot) | Out-Null
    Copy-Item -LiteralPath $tracePath -Destination (Join-Path $caseRoot 'Calls.jsonl')
}

# 准备一键打包测试环境。无参数，无返回值。使用真实规则指纹，伪造外部 Unity 和签名边界。
function Enable-BuildHarness {
    $helper = 'Assets/Game/Editor/ReplayInputs.cs'
    if (-not ('AstralOath.Editor.ReplayInputs' -as [type])) { Add-Type -Path (Join-Path $repository $helper) }
    foreach ($relative in [AstralOath.Editor.ReplayInputs]::Paths($repository) + @($helper)) {
        $path = Join-Path $fixture $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        [IO.File]::Copy((Join-Path $repository $relative), $path, $true)
    }
    $script:rules = [AstralOath.Editor.ReplayInputs]::Fingerprint($fixture)
    $script:expectedReplay = [AstralOath.Editor.ReplayInputs]::ArchiveId($script:rules)
    [IO.File]::WriteAllText((Join-Path $fixture 'FixtureRules.txt'),$script:rules)
    $inputHelper = Join-Path $repository 'Tools/Content/PlayerInputs.ps1'
    if (-not [IO.File]::Exists($inputHelper)) { throw 'PlayerInputs.ps1 is unavailable. This is a harness setup error, not a product regression.' }
    $copiedHelper = Join-Path $toolsRoot 'Content/PlayerInputs.ps1'
    Copy-Item -LiteralPath $inputHelper -Destination $copiedHelper
    . $copiedHelper
    $initialInputs = New-AstralPlayerInputIndex -RepositoryRoot $fixture
    if (@($initialInputs.files).Count -eq 0) { throw 'The real PlayerInputs helper indexed no fixture inputs. This is incomplete harness setup, not a product PASS/RED.' }
    foreach ($name in @('Win64','Astc','Etc2')) {
        Write-Json (Join-Path $fixture ('.artifacts/Baselines/' + $name + '/PlayerInputs.json')) $initialInputs
    }
    # Only expensive/external boundaries are faked. The actual wrapper still selects,
    # validates, locks, routes, discovers outputs, stops on failure and invokes Verify.
    [IO.File]::WriteAllText((Join-Path $toolsRoot 'ProjectEnvironment.ps1'), @'
function Initialize-AstralProjectEnvironment { param([string]$RepositoryRoot) return @{} }
'@)
    [IO.File]::WriteAllText((Join-Path $toolsRoot 'InvokeUnity.ps1'), @'
[CmdletBinding()]
param([string]$Mode,[string]$Unity,[string]$ProjectName,[switch]$NoSync,[switch]$Graphics,
    [switch]$DevelopmentHttp,[switch]$Development,[switch]$Minimal,[string]$ContentManifestUrl,
    [string]$ContentSignatureUrl,[string]$ContentPublicKey,[string]$BaselineId,[string]$BaselinePath,
    [string]$AppVersion,[int]$AndroidVersionCode,[long]$ContentVersion,[string]$OutputRoot,
    [string]$SigningKey,[switch]$SkipSigning,[string]$OfflinePath,[string]$BuildTarget,[int]$TimeoutSeconds,[string]$ReportRoot)
$ErrorActionPreference='Stop'
$call=@{stage='Unity';gameApiUrl=$env:ASTRAL_GAME_API_URL;mode=$Mode;projectName=$ProjectName;minimal=[bool]$Minimal;noSync=[bool]$NoSync;
    skipSigning=[bool]$SkipSigning;baselineId=$BaselineId;baselinePath=$BaselinePath;outputRoot=$OutputRoot;
    appVersion=$AppVersion;contentVersion=$ContentVersion;androidVersionCode=$AndroidVersionCode;reportRoot=$ReportRoot;
    androidSigningComplete=([bool]$env:ASTRAL_ANDROID_KEYSTORE -and [bool]$env:ASTRAL_ANDROID_ALIAS -and [bool]$env:ASTRAL_ANDROID_STORE_PASS -and [bool]$env:ASTRAL_ANDROID_ALIAS_PASS)}
[IO.File]::AppendAllText($env:WRAPPER_TEST_TRACE,($call|ConvertTo-Json -Compress)+[Environment]::NewLine)
if ($env:WRAPPER_TEST_FAIL_MODE -eq $Mode) { [Console]::Error.WriteLine('Controlled external build failure'); exit 17 }
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$project=Join-Path $repo ('.artifacts/'+$ProjectName)
[IO.Directory]::CreateDirectory($project)|Out-Null
if ($Mode -eq 'Prepare') {
    foreach($tree in @('Assets','Packages','ProjectSettings','Config','Shared')){
        $source=Join-Path $repo $tree
        if([IO.Directory]::Exists($source)){
            [IO.Directory]::CreateDirectory((Join-Path $project $tree))|Out-Null
            Get-ChildItem -LiteralPath $source -Force | Copy-Item -Destination (Join-Path $project $tree) -Recurse -Force
        }
    }
    [IO.Directory]::CreateDirectory((Join-Path $project 'UserSettings'))|Out-Null
    [IO.File]::WriteAllText((Join-Path $project 'UserSettings/AstralOathBuild.json'),'{"signingKey":"OldFixturePrivateKey","development":false}')
    Write-Output $project; exit 0
}
if($Mode -eq 'InstallHybridCLR' -and $env:WRAPPER_TEST_INSTALL_MUTATION -eq '1'){
    [IO.File]::WriteAllText((Join-Path $project 'ProjectSettings/HybridCLRSettings.asset'),'HybridCLRSettings: derived-hot-11')
    [IO.Directory]::CreateDirectory((Join-Path $project 'HybridCLRData/LocalIl2CppData-WindowsEditor/il2cpp/libil2cpp/hybridclr'))|Out-Null
    exit 0
}
if ($Mode -notin @('Windows','AndroidAstc','AndroidEtc2','HotWindows','HotAndroidAstc','HotAndroidEtc2')) { exit 0 }
if($env:WRAPPER_TEST_EDIT_PROFILE -eq '1'){
    $profilePath=Join-Path $repo 'UserSettings/PackageLocal.json'
    $edited=[IO.File]::ReadAllText($profilePath)|ConvertFrom-Json -AsHashtable
    $edited.ContentVersion=777
    [IO.File]::WriteAllText($profilePath,($edited|ConvertTo-Json -Depth 20))
}
$variant=switch -Regex ($Mode) { 'Astc$' {'Android-ASTC'} 'Etc2$' {'Android-ETC2'} default {'Win64'} }
$platform=if($variant -eq 'Win64'){'StandaloneWindows64'}else{'Android'}
$architecture=if($variant -eq 'Win64'){'x64'}else{'ARM64'}
$hot=$Mode.StartsWith('Hot')
if(-not $BaselineId){$BaselineId=[Guid]::NewGuid().ToString('N')}
$output=Join-Path $OutputRoot ($variant+'/'+$(if($hot){'hot'}else{'player'})+'-v'+$ContentVersion+'-'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($output)|Out-Null
$package=@{baselineId=$BaselineId;contentVersion=$ContentVersion;packageDirectory=('bundles/'+$platform+'/Foundation/foundation-'+$ContentVersion);profileId='foundation';packageName='Foundation';entryAssembly='AstralOath.Client.FoundationDemo';entryType='AstralOath.Client.FoundationDemo.FoundationEntry'}
$package.replayFingerprint=[IO.File]::ReadAllText((Join-Path $repo 'FixtureRules.txt'))
if($env:WRAPPER_TEST_FAIL_STAGE -eq 'Rules'){$package.replayFingerprint='f'*64}
[IO.File]::WriteAllText((Join-Path $output 'package.complete.json'),($package|ConvertTo-Json -Depth 10))
if(-not $hot){
    $player=@{baselineId=$BaselineId;platform=$platform;architecture=$architecture;appVersion=$AppVersion;contentVersion=0;requiresDownloadedContent=$true}
    [IO.File]::WriteAllText((Join-Path $output 'player-baseline.json'),($player|ConvertTo-Json -Depth 10))
    [IO.File]::WriteAllText((Join-Path $output 'baseline.complete.json'),(@{player=$player;variant=$variant;contentVersion=$ContentVersion;profileId='foundation';packageName='Foundation';entryAssembly='AstralOath.Client.FoundationDemo';entryType='AstralOath.Client.FoundationDemo.FoundationEntry'}|ConvertTo-Json -Depth 10))
    [IO.Directory]::CreateDirectory((Join-Path $output 'stripped-aot'))|Out-Null
    [IO.File]::WriteAllText((Join-Path $output 'stripped-aot/Fixture.dll'),'fixture; not real AOT')
    if($platform -eq 'StandaloneWindows64'){
        [IO.File]::WriteAllText((Join-Path $output '星轮誓约.exe'),'fixture player; never executed')
        [IO.File]::WriteAllText((Join-Path $output 'UnityPlayer.dll'),'fixture native DLL; never loaded')
        [IO.Directory]::CreateDirectory((Join-Path $output '星轮誓约_Data'))|Out-Null
        [IO.File]::WriteAllText((Join-Path $output '星轮誓约_Data/Fixture.dat'),'fixture player data')
    }else{
        # 仅模拟导出器检查的 ZIP 项、ELF 头和类描述符，不安装或运行。
        $zip = [IO.Compression.ZipFile]::Open((Join-Path $output '星轮誓约.apk'), [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($name in 'libfmod.so','libfmodstudio.so') {
                if ($env:WRAPPER_TEST_FAIL_STAGE -eq 'MissingFmod' -and $name -eq 'libfmod.so') { continue }
                $stream = $zip.CreateEntry('lib/arm64-v8a/' + $name).Open()
                try { $stream.Write([byte[]](127,69,76,70,2,1,1,0,0,0,0,0,0,0,0,0,3,0,183,0)) }
                finally { $stream.Dispose() }
            }
            $stream = $zip.CreateEntry('classes.dex').Open()
            try { $stream.Write([Text.Encoding]::ASCII.GetBytes('Lorg/fmod/FMOD;Lcom/unity3d/player/AstralFmod;')) }
            finally { $stream.Dispose() }
        } finally { $zip.Dispose() }
    }
}
[IO.Directory]::CreateDirectory($ReportRoot)|Out-Null
$marker='ASTRAL_BUILD_OK '+$output+[Environment]::NewLine
if($env:WRAPPER_TEST_LOG_KIND -eq 'Missing'){$marker='Controlled log without a completion marker'}
if($env:WRAPPER_TEST_LOG_KIND -eq 'Ambiguous'){$marker=$marker+$marker}
[IO.File]::WriteAllText((Join-Path $ReportRoot ($Mode+'.log')),$marker)
Write-Output ('Unity '+$Mode+' exit=0')
exit 0
'@)
    [IO.File]::WriteAllText((Join-Path $toolsRoot 'Content/PackageUnity.ps1'), @'
[CmdletBinding()]
param([string]$BuildOutput,[string]$SourceRoot,[string]$Key,[string]$Release,[int]$SchemaVersion=3,[string]$PresentationArchiveId)
$ErrorActionPreference='Stop'
[IO.File]::AppendAllText($env:WRAPPER_TEST_TRACE,(@{stage='Package';presentationArchiveId=$PresentationArchiveId;buildOutput=$BuildOutput;sourceRoot=$SourceRoot;release=$Release;schemaVersion=$SchemaVersion}|ConvertTo-Json -Compress)+[Environment]::NewLine)
if($env:WRAPPER_TEST_FAIL_STAGE -eq 'Package'){exit 19}
if([IO.Directory]::Exists($Release)){throw 'Fixture signer refuses an existing release'}
[IO.Directory]::CreateDirectory($Release)|Out-Null
$receipt=Get-Content -LiteralPath (Join-Path $BuildOutput 'package.complete.json') -Raw | ConvertFrom-Json
$archiveId=if($PresentationArchiveId){$PresentationArchiveId}else{([IO.Path]::GetFileName($BuildOutput) -split '-')[-1]}
$platform=$receipt.packageDirectory.Split('/')[1]
if($env:WRAPPER_TEST_FAIL_STAGE -eq 'Archive' -and $platform -eq 'Android'){$archiveId=[guid]::NewGuid().ToString('N')}
$identity=@{archiveId=$archiveId;baselineId=$receipt.baselineId;platform=$platform;packageVersion='foundation-'+$receipt.contentVersion;
    presentationContract=2;presentationPackage='Foundation';architecture=$(if($platform -eq 'Android'){'ARM64'}else{'x64'})}
[IO.File]::WriteAllText((Join-Path $Release 'ReplayIdentity.json'),($identity | ConvertTo-Json -Compress))
[IO.File]::WriteAllText((Join-Path $Release 'manifest.json'),'{"files":[{"path":"ReplayIdentity.json"},{"path":"yooasset/Foundation/Foundation.version"}]}')
[IO.File]::WriteAllText((Join-Path $Release 'FixtureSigned.txt'),'fixture marker; not a real signature')
exit 0
'@)
    [IO.File]::WriteAllText((Join-Path $toolsRoot 'Content/Release.ps1'), @'
[CmdletBinding()]
param([string]$Action,[string]$Key,[string]$SourceRoot,[string]$Release,[int]$SchemaVersion)
[IO.File]::AppendAllText($env:WRAPPER_TEST_TRACE,(@{stage='Verify';action=$Action;sourceRoot=$SourceRoot;release=$Release;schemaVersion=$SchemaVersion}|ConvertTo-Json -Compress)+[Environment]::NewLine)
if($env:WRAPPER_TEST_FAIL_STAGE -eq 'Verify'){exit 23}
if($Action -ne 'Verify' -or -not [IO.File]::Exists((Join-Path $Release 'FixtureSigned.txt'))){exit 24}
exit 0
'@)
    [IO.File]::WriteAllText((Join-Path $toolsRoot 'FixtureUnity.exe'), 'fixture; never executed')
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    try {
        $keyRoot = Join-Path $fixture 'UserSettings/TestKeys'
        [IO.Directory]::CreateDirectory($keyRoot) | Out-Null
        [IO.File]::WriteAllText((Join-Path $keyRoot 'Private.key'), $rsa.ExportPkcs8PrivateKeyPem())
        [IO.File]::WriteAllText((Join-Path $keyRoot 'Public.pem'), $rsa.ExportSubjectPublicKeyInfoPem())
        $public = $rsa.ExportParameters($false)
        Write-Json (Join-Path $keyRoot 'Public.json') @{modulus=[Convert]::ToBase64String($public.Modulus);exponent=[Convert]::ToBase64String($public.Exponent)}
        foreach ($name in @('Win64','Astc','Etc2')) {
            Copy-Item -LiteralPath (Join-Path $keyRoot 'Public.json') -Destination (Join-Path $fixture ('.artifacts/Baselines/' + $name + '/PlayerTrust.json'))
        }
    } finally { $rsa.Dispose() }
}

function Set-BuildProfile([bool]$Production = $false) {
    $profile = New-Profile
    $profile.SigningKey = 'UserSettings/TestKeys/Private.key'
    $profile.ContentPublicKey = 'UserSettings/TestKeys/Public.json'
    $profile.Development = -not $Production
    $profile.OutputRoot = '.artifacts/b' + $results.Count
    $profile.ReleaseRoot = '.artifacts/Releases/Case' + $results.Count
    if ($Production) {
        $profile.GameApiUrl='https://game.example.org'
        foreach ($name in @('Windows','AndroidAstc','AndroidEtc2')) {
            $profile[$name].ManifestUrl = 'https://assets.example.org/' + $name + '/manifest.json'
            $profile[$name].SignatureUrl = 'https://assets.example.org/' + $name + '/manifest.sig'
        }
        $profile.DevelopmentHttp = $false
    }
    Write-Json $profilePath $profile
    return $profile
}

function Get-Calls {
    if (-not [IO.File]::Exists($tracePath)) { return @() }
    return @([IO.File]::ReadAllLines($tracePath) | Where-Object { $_ } | ForEach-Object { $_ | ConvertFrom-Json -AsHashtable })
}

foreach ($directory in @('Assets/Game/Bootstrap','Assets/Game/Modules/Fixture','ProjectSettings','Packages','Config/HotUpdate')) {
    [IO.Directory]::CreateDirectory((Join-Path $fixture $directory)) | Out-Null
}
[IO.File]::WriteAllText((Join-Path $fixture 'Assets/Game/Bootstrap/Fixture.cs'), 'namespace WrapperFixture { public static class Stable { public const int Value = 1; } }')
Write-Json (Join-Path $fixture 'Assets/Game/Bootstrap/Fixture.asmdef') @{name='WrapperFixture.Stable';references=@();autoReferenced=$true}
[IO.File]::WriteAllText((Join-Path $fixture 'Assets/Game/Modules/Fixture/Business.cs'), 'namespace AstralOath.Client.FoundationDemo { public static class FoundationEntry { public static void Start() {} } }')
Write-Json (Join-Path $fixture 'Assets/Game/Modules/Fixture/Business.asmdef') @{name='AstralOath.Client.FoundationDemo';references=@();autoReferenced=$false}
[IO.File]::WriteAllText((Join-Path $fixture 'ProjectSettings/ProjectVersion.txt'), 'm_EditorVersion: 2022.3.62f3')
[IO.File]::WriteAllText((Join-Path $fixture 'ProjectSettings/ProjectSettings.asset'), 'PlayerSettings: fixture')
[IO.File]::WriteAllText((Join-Path $fixture 'ProjectSettings/HybridCLRSettings.asset'), 'HybridCLRSettings: source-hot-2')
Write-Json (Join-Path $fixture 'Packages/manifest.json') @{dependencies=@{}}
Write-Json (Join-Path $fixture 'Config/HotUpdate/Assemblies.json') @{assemblies=@('AstralOath.Client.FoundationDemo');entryAssembly='AstralOath.Client.FoundationDemo';entryType='AstralOath.Client.FoundationDemo.FoundationEntry'}

Write-Baseline 'Win64' 'StandaloneWindows64' 'Win64' 'x64' '11111111111111111111111111111111'
Write-Baseline 'Astc' 'Android' 'Android-ASTC' 'ARM64' '22222222222222222222222222222222'
Write-Baseline 'Etc2' 'Android' 'Android-ETC2' 'ARM64' '33333333333333333333333333333333'
[IO.File]::WriteAllText((Join-Path $fixture 'UserSettings/Public.pem'), 'fixture public key; not a real signing key')

# These literal expectations catch wrong mode/variant routing, not a change in implementation text.
foreach ($route in @(
    @{Platform='Windows'; Kind='Hot'; Texture='Etc2'; Mode='HotWindows'; Variant='Win64'; Project='UnityWrapperWin'},
    @{Platform='Windows'; Kind='Full'; Texture='Etc2'; Mode='Windows'; Variant='Win64'; Project='UnityWrapperWin'},
    @{Platform='Android'; Kind='Hot'; Texture='Astc'; Mode='HotAndroidAstc'; Variant='Android-ASTC'; Project='UnityWrapperAstc'},
    @{Platform='Android'; Kind='Full'; Texture='Astc'; Mode='AndroidAstc'; Variant='Android-ASTC'; Project='UnityWrapperAstc'},
    @{Platform='Android'; Kind='Hot'; Texture='Etc2'; Mode='HotAndroidEtc2'; Variant='Android-ETC2'; Project='UnityWrapperEtc2'},
    @{Platform='Android'; Kind='Full'; Texture='Etc2'; Mode='AndroidEtc2'; Variant='Android-ETC2'; Project='UnityWrapperEtc2'}
)) {
    Test-Case ($route.Mode + 'Plan') {
        $plan = Get-Plan $route.Platform $route.Kind $route.Texture
        Assert-Equal @($plan.targets).Count 1 'A single-platform request has one target'
        $target = $plan.targets[0]
        Assert-Equal $target.mode $route.Mode 'Unity mode must match the selected platform/kind/texture'
        Assert-Equal $target.variant $route.Variant 'Texture target must retain its independent identity'
        Assert-Equal $target.projectName $route.Project 'Each platform/variant owns its mirror'
        Assert-Equal $target.minimal ($route.Kind -eq 'Full') 'Full builds use the minimal player path'
        Assert-Equal $plan.compatibilityChecked $false 'A Plan cannot claim an actual compatibility check'
        Assert-True (-not [IO.Directory]::Exists((Join-Path $fixture '.artifacts/Releases'))) 'Plan must not create a release'
        Assert-True (-not [IO.File]::Exists((Join-Path $fixture 'UserSettings/MissingPrivate.pem'))) 'Plan must not create/read a private key'
    }
}

Test-Case 'BothOrdersWindowsFirst' {
    $plan = Get-Plan 'Both' 'Hot' 'Astc'
    Assert-Equal @($plan.targets).Count 2 'Both must include two targets'
    Assert-Equal (($plan.targets | ForEach-Object { $_.mode }) -join ',') 'HotWindows,HotAndroidAstc' 'Both builds are ordered Windows then Android'
    Assert-True ($plan.targets[0].projectName -cne $plan.targets[1].projectName) 'Both must not share a Unity mirror'
}

Test-Case 'FullNeedsNoOldMother' {
    $profile = New-Profile
    $profile.Windows.BaselinePath = ''
    Write-Json $profilePath $profile
    $plan = Get-Plan 'Windows' 'Full'
    Assert-Equal $plan.targets[0].mode 'Windows' 'A first full build must work without a previous mother package'
}

Test-Case 'BothFullRoutesEtc2' {
    $plan = Get-Plan 'Both' 'Full'
    Assert-Equal (($plan.targets | ForEach-Object { $_.mode }) -join ',') 'Windows,AndroidEtc2' 'Both Full uses Windows then the selected Android texture'
    Assert-True ($plan.targets[0].minimal -and $plan.targets[1].minimal) 'Both Full players are minimal'
}

Test-Case 'RelativePathsUseRepo' {
    $plan = Get-Plan 'Windows' 'Hot'
    Assert-Equal ([IO.Path]::GetFullPath($plan.targets[0].baselinePath)) (Join-Path $fixture '.artifacts/Baselines/Win64') 'Profile paths resolve from the owning repository'
}

Test-Case 'HotPinsMotherIdentity' {
    $plan = Get-Plan 'Windows' 'Hot'
    Assert-Equal $plan.targets[0].expectedBaselineId '11111111111111111111111111111111' 'Hot must pin the completed mother identity'
}

Test-Case 'Etc2IsAndroidDefault' {
    $result = Invoke-Subject @('-Action','Plan','-Platform','Android','-Kind','Hot','-Profile',$profilePath)
    Assert-Equal $result.ExitCode 0 'Android Plan with omitted texture succeeds'
    $plan = $result.Stdout | ConvertFrom-Json -AsHashtable
    Assert-Equal $plan.targets[0].mode 'HotAndroidEtc2' 'Omitting texture must select ETC2'
}

Test-Case 'PlanDoesNotExposeSecrets' {
    $sentinels = @{ASTRAL_ANDROID_KEYSTORE='FixturePrivateStore'; ASTRAL_ANDROID_ALIAS='FixturePrivateAlias'; ASTRAL_ANDROID_STORE_PASS='FixtureStorePassword'; ASTRAL_ANDROID_ALIAS_PASS='FixtureAliasPassword'}
    $result = Invoke-Subject @('-Action','Plan','-Platform','Windows','-Kind','Full','-Profile',$profilePath) $sentinels
    Assert-Equal $result.ExitCode 0 'Plan remains available with inherited Android credentials'
    foreach ($value in $sentinels.Values) {
        Assert-True (-not ($result.Stdout + $result.Stderr).Contains($value)) 'Plan must not log inherited Android credential values'
    }
}

Test-Case 'ExplicitVersionsOverride' {
    $plan = Get-Plan 'Windows' 'Full' 'Etc2' @('-ContentVersion','101','-AppVersion','1.2.4','-AndroidVersionCode','124')
    Assert-Equal $plan.contentVersion 101 'Explicit content version overrides local settings'
    Assert-Equal $plan.appVersion '1.2.4' 'Explicit app version overrides local settings'
    Assert-Equal $plan.androidVersionCode 124 'Explicit Android version code overrides local settings'
}

Test-Case 'ProductionNeedsRealApi' {
    $profile = Set-BuildProfile $true
    foreach ($url in @('', 'http://game.example.org', 'https://127.0.0.1', 'https://localhost:7728',
                       'https://[::]', 'https://0.0.0.0', 'https://game.example.invalid', 'https://game.example.org/prefix',
                       'https://game.example.org/?q=test','https://name@game.example.org')) {
        $profile.GameApiUrl = $url
        Write-Json $profilePath $profile
        $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Full') 'A production client needs a real HTTPS game origin'
    }
}

Test-Case 'ProductionRejectsLocalContent' {
    $profile = Set-BuildProfile $true
    foreach ($url in @('https://content.example.invalid/manifest.json','https://localhost/manifest.json')) {
        $profile.Windows.ManifestUrl = $url
        Write-Json $profilePath $profile
        $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Full') 'A production manifest must be downloadable outside the build host'
    }
}

Test-Case 'ProductionHotPinsMotherApi' {
    $profile = Set-BuildProfile $true
    $path = Join-Path $fixture '.artifacts/Baselines/Production'
    Copy-Item -LiteralPath (Join-Path $fixture $profile.Windows.BaselinePath) -Destination $path -Recurse
    $profile.Windows.BaselinePath=$path
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Hot') 'Unclassified old players cannot be promoted to production'
    Write-Json (Join-Path $path 'PlayerEndpoint.json') @{development=$false;gameApiUrl='https://different.example.org'}
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Hot') 'Changing the game origin requires a new player'
    Write-Json (Join-Path $path 'PlayerEndpoint.json') @{development=$true;gameApiUrl=$profile.GameApiUrl}
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Hot') 'A development baseline cannot be used in production'
    Write-Json (Join-Path $path 'PlayerEndpoint.json') @{development=$false;gameApiUrl=$profile.GameApiUrl}
    $plan = Get-Plan 'Windows' 'Hot'
    Assert-Equal $plan.gameApiUrl $profile.GameApiUrl 'Production plan records the actual API'
}

Test-Case 'InitCreatesLocalProfile' {
    $local = Join-Path $fixture 'UserSettings/NewPackage.json'
    $result = Invoke-Subject @('-Action','Init','-Profile','UserSettings/NewPackage.json')
    Assert-Equal $result.ExitCode 0 ('Init must work without platform/kind or a key: ' + $result.Stderr)
    Assert-True ([IO.File]::Exists($local)) 'Init writes the local profile relative to the repository'
    $created = [IO.File]::ReadAllText($local) | ConvertFrom-Json -AsHashtable
    foreach ($name in @('Windows','AndroidAstc','AndroidEtc2','GameApiUrl','SigningKey','ContentPublicKey')) {
        Assert-True ($created.ContainsKey($name)) ('The generated local profile must include ' + $name)
    }
    Assert-Equal @((Get-Calls)).Count 0 'Init must not run a build or create a real key'
}

Test-Case 'InitPreservesExisting' {
    $before = [IO.File]::ReadAllText($profilePath)
    $null = Invoke-Subject @('-Action','Init','-Profile',$profilePath)
    Assert-Equal ([IO.File]::ReadAllText($profilePath)) $before 'Init must preserve existing local settings'
}

foreach ($invalid in @(
    @{Name='RejectZeroVersion'; Args=@('-Action','Plan','-Platform','Windows','-Kind','Full','-ContentVersion','0')},
    @{Name='RejectNegativeVersion'; Args=@('-Action','Plan','-Platform','Windows','-Kind','Full','-ContentVersion','-1')},
    @{Name='RejectZeroAndroidCode'; Args=@('-Action','Plan','-Platform','Android','-Kind','Full','-AndroidVersionCode','0')},
    @{Name='RejectInvalidPlatform'; Args=@('-Action','Plan','-Platform','Ios','-Kind','Full')},
    @{Name='RejectInvalidTexture'; Args=@('-Action','Plan','-Platform','Android','-Kind','Full','-Texture','Dxt5')},
    @{Name='RejectUnchangedHotVersion'; Args=@('-Action','Plan','-Platform','Windows','-Kind','Hot','-ContentVersion','98')}
)) {
    Test-Case $invalid.Name { $null = Assert-Rejected $invalid.Args 'Invalid parameters must be rejected before any build' }
}

Test-Case 'RejectCrossPlatformBaseline' {
    $profile = New-Profile
    $profile.Windows.BaselinePath = '.artifacts/Baselines/Etc2'
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Hot') 'A Windows hot build must reject an Android mother baseline'
}

Test-Case 'RejectCrossTextureBaseline' {
    $profile = New-Profile
    $profile.AndroidAstc.BaselinePath = '.artifacts/Baselines/Etc2'
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Android','-Texture','Astc','-Kind','Hot') 'ASTC must reject an ETC2 mother baseline'
}

Test-Case 'RejectHotAppMismatch' {
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Hot','-AppVersion','1.2.4') 'Hot must use the mother application version'
}

Test-Case 'RejectMotherReceiptMismatch' {
    $receipt = Join-Path $fixture '.artifacts/Baselines/Win64/package.complete.json'
    $before = [IO.File]::ReadAllBytes($receipt)
    try {
        $mismatch = [Text.Encoding]::UTF8.GetString($before) | ConvertFrom-Json -AsHashtable
        $mismatch.contentVersion = 97
        $mismatch.packageDirectory = 'bundles/StandaloneWindows64/Foundation/foundation-97'
        Write-Json $receipt $mismatch
        $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Hot') 'Mother completion and package receipts must belong to the same archived content version'
    } finally { [IO.File]::WriteAllBytes($receipt, $before) }
}

Test-Case 'RejectStringBoolean' {
    $profile = New-Profile
    $profile.Development = 'false'
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Full') 'A string false cannot silently enable a development build'
}

Test-Case 'RejectSameMirrorForBoth' {
    $profile = New-Profile
    $profile.AndroidEtc2.ProjectName = $profile.Windows.ProjectName
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Both','-Kind','Full') 'Two platforms must never write one Unity mirror'
}

Test-Case 'RejectMissingCompletion' {
    $profile = New-Profile
    $profile.Windows.BaselinePath = '.artifacts/Baselines/Incomplete'
    Write-Json (Join-Path $fixture '.artifacts/Baselines/Incomplete/player-baseline.json') @{baselineId='44444444444444444444444444444444';platform='StandaloneWindows64';architecture='x64';appVersion='1.2.3';contentVersion=0;requiresDownloadedContent=$true}
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Hot') 'An incomplete mother baseline cannot be used'
}

Test-Case 'RejectMirrorTraversal' {
    $profile = New-Profile
    $profile.Windows.ProjectName = '../Outside'
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Full') 'Mirror names cannot escape their owned root'
}

Test-Case 'RejectNonAsciiOutput' {
    $profile = New-Profile
    $profile.OutputRoot = '.artifacts/' + [char]0x4E2D
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Full') 'Project-owned output paths must be ASCII'
}

Test-Case 'RejectReleaseTraversal' {
    $profile = New-Profile
    $profile.ReleaseRoot = '../Outside'
    Write-Json $profilePath $profile
    $null = Assert-Rejected @('-Action','Plan','-Platform','Windows','-Kind','Full') 'Release output cannot escape the repository artifact root'
}

if ($IncludeBuildHarness) {
    Enable-BuildHarness
    Test-Case 'DailyHotfixRunsBothHooksAndReturnsVerifiedRun' {
        $profile = Set-BuildProfile $true
        $dailyRoot=Join-Path $toolsRoot 'Hotfix'
        [void][IO.Directory]::CreateDirectory($dailyRoot)
        Write-Json (Join-Path $fixture 'UserSettings/HotfixLocal.json') @{RestoreInputs=$true;Reference=@{Windows='RefWin';AndroidEtc2='RefEtc'}}
        [IO.File]::WriteAllText("$dailyRoot/Inputs.ps1",@'
# 测试替身，记录每个 Prepare 结束时的镜像、输入档与母包名，返回 void。
function Restore-HotfixInputs($Workspace,$Profile,$Baseline){
    if(!(Test-Path "$Workspace/PackageOwner.json") -or !(Test-Path "$Baseline/PlayerInputs.json")){throw 'wrong inputs'}
    Add-Content -LiteralPath $env:WRAPPER_TEST_TRACE -Value (@{stage='Restore';variant=(Split-Path -Leaf $Profile)}|ConvertTo-Json -Compress)
}
'@)
        [IO.File]::WriteAllText("$dailyRoot/Compact.ps1",@'
param($Release,$SignLog,$BaselineContent,$BuildOutput)
if(!(Test-Path "$Release/manifest.json") -or !(Test-Path $SignLog) -or !(Test-Path "$BuildOutput/package.complete.json")){throw 'missing verified output'}
Add-Content -LiteralPath $env:WRAPPER_TEST_TRACE -Value (@{stage='Compact';ref=(Split-Path -Leaf $BaselineContent)}|ConvertTo-Json -Compress)
'@)
        $markers=@('Win64','Etc2') | ForEach-Object {Join-Path $fixture ".artifacts/Baselines/$_/PlayerEndpoint.json"}
        try {
            foreach($marker in $markers){Write-Json $marker @{development=$false;gameApiUrl=$profile.GameApiUrl}}
            $result=Invoke-Subject @('-Action','Build','-Platform','Both','-Kind','Hot','-Texture','Etc2','-Profile',$profilePath,'-DailyHotfix')
            Assert-Equal $result.ExitCode 0 ('Daily build failed: '+$result.Stderr)
            $calls=Get-Calls
            Assert-Equal (($calls|Where-Object stage -eq 'Restore').variant -join ',') 'Win64,Android-ETC2' 'Restore both approved input sets'
            Assert-Equal (($calls|Where-Object stage -eq 'Compact').ref -join ',') 'RefWin,RefEtc' 'Use separate platform references'
            Assert-Equal (($calls|Where-Object stage -ne 'Unity').stage -join ',') 'Restore,Package,Verify,Compact,Restore,Package,Verify,Compact' 'Compact after verification'
            $outDir=($result.Stdout.Trim() -split '\r?\n')[-1]
            Assert-True (Test-Path "$outDir/Complete.json") 'Return the exact verified run for export'
        } finally {foreach($marker in $markers){if(Test-Path -LiteralPath $marker){Remove-Item -LiteralPath $marker}}}
    }

    Test-Case 'BothBuildsRunInOrder' {
        $null = Set-BuildProfile
        $result = Invoke-Subject @('-Action','Build','-Platform','Both','-Kind','Hot','-Texture','Astc','-Profile',$profilePath)
        Assert-Equal $result.ExitCode 0 ('External-boundary harness must complete: ' + $result.Stderr)
        $calls = Get-Calls
        $builds = @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -in @('HotWindows','HotAndroidAstc') })
        Assert-Equal (($builds | ForEach-Object { $_.mode }) -join ',') 'HotWindows,HotAndroidAstc' 'Both builds run in requested order'
        Assert-True ($builds[0].projectName -cne $builds[1].projectName) 'Both builds must use independent mirrors'
        Assert-True ($builds[0].skipSigning -and $builds[1].skipSigning) 'Unity must leave external signing to the wrapper'
        $external = @($calls | Where-Object { $_.stage -in @('Package','Verify') })
        Assert-Equal (($external | ForEach-Object { $_.stage }) -join ',') 'Package,Verify,Package,Verify' 'Each platform must be signed then independently verified'
        foreach ($call in $external) {
            Assert-Equal $call.schemaVersion 3 'Completed HybridCLR releases use schema 3'
            Assert-True ($call.sourceRoot.StartsWith((Join-Path $fixture '.artifacts/UnityWrapper'),[StringComparison]::OrdinalIgnoreCase)) 'Signing and verification must use the actual isolated Unity source'
        }
        $updated = Get-Content -LiteralPath $profilePath -Raw | ConvertFrom-Json -AsHashtable
        Assert-Equal $updated.ContentVersion 100 'A successful Both action increments the content version once'
        $run = Split-Path -Parent $builds[0].reportRoot
        $batch = [IO.Path]::GetFileName($run).Substring(3)
        Assert-True ($batch -cmatch '\A[0-9a-f]{32}\z') 'The publication batch must have one immutable lower-case run ID'
        $packages = @($external | Where-Object stage -eq 'Package')
        $completed = Get-Content -LiteralPath (Join-Path $run 'Complete.json') -Raw | ConvertFrom-Json
        foreach ($i in 0,1) {
            $signed = Get-Content -LiteralPath (Join-Path $packages[$i].release 'ReplayIdentity.json') -Raw | ConvertFrom-Json
            Assert-Equal $packages[$i].presentationArchiveId $script:expectedReplay 'Send the same rule identity to both signers'
            Assert-Equal $signed.archiveId $script:expectedReplay 'Both signed packages use the same rule ID'
            Assert-True ($signed.archiveId -cne $batch) 'Run identity cannot override the replay rules'
            Assert-Equal $signed.baselineId $builds[$i].baselineId 'Independent platform baselines must remain pinned'
            Assert-Equal $completed.targets[$i].archiveId $script:expectedReplay 'Publish both verified archive IDs in the receipt'
        }
        Assert-True ($builds[0].baselineId -cne $builds[1].baselineId) 'Each platform retains its own mother'
    }

    Test-Case 'BothRejectsMismatchedSignedArchive' {
        $null = Set-BuildProfile
        $before = (Get-FileHash -LiteralPath $profilePath).Hash
        $result = Invoke-Subject @('-Action','Build','-Platform','Both','-Kind','Hot','-Profile',$profilePath) @{WRAPPER_TEST_FAIL_STAGE='Archive'}
        Assert-True ($result.ExitCode -ne 0) 'A mismatched second archive must invalidate the pair'
        Assert-True ($result.Stderr.Contains('ReplayIdentity')) 'Identify the mismatched publication identity'
        Assert-Equal (Get-FileHash -LiteralPath $profilePath).Hash $before 'Do not advance a partially verified dual release'
    }

    Test-Case 'FullRejectsChangedRulesBeforeSigning' {
        $null = Set-BuildProfile
        $result = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Full','-Profile',$profilePath) @{WRAPPER_TEST_FAIL_STAGE='Rules'}
        Assert-True ($result.ExitCode -ne 0 -and $result.Stderr.Contains('battle rules')) 'Reject a rule change between Prepare and Build'
        Assert-True (@(Get-Calls | Where-Object stage -eq 'Package').Count -eq 0) 'Refuse to sign the wrong rules'
    }

    Test-Case 'FullUsesNewMinimalMother' {
        $null = Set-BuildProfile
        $result = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Full','-Profile',$profilePath)
        Assert-Equal $result.ExitCode 0 ('Full harness must complete: ' + $result.Stderr)
        $calls = Get-Calls
        $builds = @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -eq 'Windows' })
        Assert-Equal $builds.Count 1 'Full invokes the Windows player build once'
        Assert-True $builds[0].minimal 'Full Windows must build a minimal player'
        $package = @($calls | Where-Object stage -eq 'Package')[0]
        Assert-Equal $package.presentationArchiveId $script:expectedReplay 'Single-platform signing uses the same rules'
        $run = Split-Path -Parent $builds[0].reportRoot
        $completed = Get-Content -LiteralPath (Join-Path $run 'Complete.json') -Raw | ConvertFrom-Json
        Assert-Equal $completed.targets[0].archiveId $script:expectedReplay 'Single-platform receipt identifies the same rules'
        Assert-True ([string]::IsNullOrEmpty($builds[0].baselineId)) 'Full must let the real builder allocate a new mother identity'
        $updated = Get-Content -LiteralPath $profilePath -Raw | ConvertFrom-Json -AsHashtable
        $baselinePath = [IO.Path]::GetFullPath($updated.Windows.BaselinePath, $fixture)
        $mother = Get-Content -LiteralPath (Join-Path $baselinePath 'player-baseline.json') -Raw | ConvertFrom-Json -AsHashtable
        Assert-True ($mother.baselineId -match '^[a-f0-9]{32}$' -and $mother.baselineId -cne '11111111111111111111111111111111') 'Full must remember the newly generated mother identity'
        Assert-True ([IO.File]::Exists((Join-Path $baselinePath 'PlayerInputs.json'))) 'Full must freeze the actual stable input index for subsequent hot updates'
        $copies = @(Get-ChildItem -LiteralPath $run -Recurse -File -Filter '星轮誓约.exe')
        Assert-Equal $copies.Count 1 'Full must export one separate usable Windows client directory'
        $clientRoot = $copies[0].DirectoryName
        Assert-Equal $clientRoot $completed.targets[0].client 'The receipt must name the exported client in this run'
        Assert-Equal (Get-FileHash -LiteralPath $copies[0].FullName).Hash (Get-FileHash -LiteralPath (Join-Path $baselinePath '星轮誓约.exe')).Hash 'The exported Windows executable must retain its built bytes'
        Assert-True ([IO.File]::Exists((Join-Path $clientRoot 'UnityPlayer.dll'))) 'The Windows client must include its native DLL'
        Assert-Equal ([IO.File]::ReadAllText((Join-Path $clientRoot '星轮誓约_Data/Fixture.dat'))) 'fixture player data' 'The Windows client must include the matching Data directory'
        $clientBaseline = Get-Content -LiteralPath (Join-Path $clientRoot 'player-baseline.json') -Raw | ConvertFrom-Json -AsHashtable
        Assert-Equal $clientBaseline.baselineId $mother.baselineId 'The client copy must carry the actual new mother identity'
        $zips = @(Get-ChildItem -LiteralPath $run -Recurse -File -Filter '*.zip')
        Assert-Equal $zips.Count 1 'The Windows client must also be exported as a ZIP'
        $zip = [IO.Compression.ZipFile]::OpenRead($zips[0].FullName)
        try {
            foreach ($required in @('星轮誓约.exe','UnityPlayer.dll','星轮誓约_Data/Fixture.dat','player-baseline.json')) {
                Assert-Equal @($zip.Entries | Where-Object { $_.FullName -eq $required -or $_.FullName.EndsWith('/'+$required,[StringComparison]::Ordinal) }).Count 1 ('The client ZIP must contain ' + $required)
            }
            Assert-Equal @($zip.Entries | Where-Object { $_.FullName -match '(^|/)(stripped-aot|sources|TestKeys|bundles)/|\.(key|pem)$|(^|/)(baseline|package)\.complete\.json$' }).Count 0 'The client ZIP must not contain build sources, signing keys or non-client package outputs'
        } finally { $zip.Dispose() }
    }

    Test-Case 'BuildFailureStopsSigning' {
        $null = Set-BuildProfile
        $before = (Get-FileHash -LiteralPath $profilePath).Hash
        $result = Invoke-Subject @('-Action','Build','-Platform','Both','-Kind','Hot','-Profile',$profilePath) @{WRAPPER_TEST_FAIL_MODE='HotWindows'}
        Assert-True ($result.ExitCode -ne 0) 'A Unity failure must fail the wrapper'
        $calls = Get-Calls
        Assert-Equal @($calls | Where-Object { $_.stage -in @('Package','Verify') }).Count 0 'A failed build must never be signed or verified'
        Assert-Equal @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -like '*Android*' }).Count 0 'Both must stop before Android after Windows fails'
        Assert-Equal (Get-FileHash -LiteralPath $profilePath).Hash $before 'A failed build must not advance the local version/baseline'
    }

    Test-Case 'ChangedStableInputNeedsFull' {
        $null = Set-BuildProfile
        $source = Join-Path $fixture 'Assets/Game/Bootstrap/Fixture.cs'
        $before = [IO.File]::ReadAllBytes($source)
        try {
            [IO.File]::WriteAllText($source, 'namespace WrapperFixture { public static class Stable { public const int Value = 2; } }')
            $result = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Hot','-Profile',$profilePath)
            Assert-True ($result.ExitCode -ne 0) 'Changing stable bootstrap input must require a Full build'
            $calls = Get-Calls
            Assert-Equal @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -eq 'Prepare' }).Count 1 'The guard must compare the actual prepared mirror'
            Assert-Equal @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -eq 'HotWindows' }).Count 0 'Changed stable input must stop before building hot content'
            Assert-Equal @($calls | Where-Object { $_.stage -eq 'Package' }).Count 0 'Changed stable input must stop before signing'
        } finally { [IO.File]::WriteAllBytes($source, $before) }
    }

    foreach ($logKind in @('Missing','Ambiguous')) {
        Test-Case ('Reject' + $logKind + 'Marker') {
            $null = Set-BuildProfile
            $result = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Hot','-Profile',$profilePath) @{WRAPPER_TEST_LOG_KIND=$logKind}
            Assert-True ($result.ExitCode -ne 0) 'A build must have exactly one explicit completion marker; directory scanning is insufficient'
            Assert-Equal @((Get-Calls) | Where-Object { $_.stage -in @('Package','Verify') }).Count 0 'Missing/ambiguous build identity must stop before signing'
        }
    }

    Test-Case 'AndroidFullRejectsMissingFmod' {
        $null = Set-BuildProfile $true
        $keystore = Join-Path $fixture 'UserSettings/TestKeys/Fixture.jks'
        [IO.File]::WriteAllText($keystore, 'fixture; never used for real Android signing')
        $before = (Get-FileHash -LiteralPath $profilePath).Hash
        $result = Invoke-Subject @('-Action','Build','-Platform','Android','-Kind','Full','-Texture','Etc2','-Profile',$profilePath) @{
            ASTRAL_ANDROID_KEYSTORE=$keystore; ASTRAL_ANDROID_ALIAS='FixtureAlias'; ASTRAL_ANDROID_STORE_PASS='fixture'
            ASTRAL_ANDROID_ALIAS_PASS='fixture'; WRAPPER_TEST_FAIL_STAGE='MissingFmod'
        }
        Assert-True ($result.ExitCode -ne 0 -and $result.Stderr.Contains('Missing Android FMOD runtime')) 'Android exports must reject a missing Core library'
        Assert-Equal (Get-FileHash -LiteralPath $profilePath).Hash $before 'An incomplete APK must not replace the Android baseline'
    }

    Test-Case 'AndroidFullKeepsSigningEnv' {
        $null = Set-BuildProfile $true
        $keystore = Join-Path $fixture 'UserSettings/TestKeys/Fixture.jks'
        [IO.File]::WriteAllText($keystore, 'fixture; never used for real Android signing')
        $environment = @{ASTRAL_ANDROID_KEYSTORE=$keystore;ASTRAL_ANDROID_ALIAS='FixturePrivateAlias';ASTRAL_ANDROID_STORE_PASS='FixtureStorePassword';ASTRAL_ANDROID_ALIAS_PASS='FixtureAliasPassword'}
        $result = Invoke-Subject @('-Action','Build','-Platform','Android','-Kind','Full','-Texture','Etc2','-Profile',$profilePath) $environment
        Assert-Equal $result.ExitCode 0 ('Android Full orchestration must succeed: ' + $result.Stderr)
        $builds = @((Get-Calls) | Where-Object { $_.stage -eq 'Unity' -and $_.mode -eq 'AndroidEtc2' })
        Assert-Equal $builds.Count 1 'Android Full must invoke its selected texture build once'
        Assert-True $builds[0].minimal 'Android Full must use a minimal player'
        Assert-Equal $builds[0].androidVersionCode 123 'The Android player build receives its positive version code'
        Assert-Equal $builds[0].gameApiUrl 'https://game.example.org' 'Unity receives the production API'
        Assert-True $builds[0].androidSigningComplete 'The inherited signing environment must survive orchestration'
        $updated = Get-Content -LiteralPath $profilePath -Raw | ConvertFrom-Json -AsHashtable
        $baselinePath = [IO.Path]::GetFullPath($updated.AndroidEtc2.BaselinePath, $fixture)
        $copies = @(Get-ChildItem -LiteralPath (Join-Path $fixture '.artifacts') -Recurse -File -Filter '星轮誓约.apk' | Where-Object { $_.Directory.Name -eq 'Android-ETC2Client' })
        Assert-Equal $copies.Count 1 'Full Android must export a separate APK'
        Assert-Equal (Get-FileHash -LiteralPath $copies[0].FullName).Hash (Get-FileHash -LiteralPath (Join-Path $baselinePath '星轮誓约.apk')).Hash 'The exported Android APK must retain its built bytes'
        $text = $result.Stdout + $result.Stderr + [IO.File]::ReadAllText($tracePath)
        foreach ($sentinel in @('FixtureStorePassword','FixtureAliasPassword')) {
            Assert-True (-not $text.Contains($sentinel)) 'Successful builds must not log Android passwords'
        }
    }

    Test-Case 'SigningFailureStopsVerify' {
        $null = Set-BuildProfile
        $result = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Hot','-Profile',$profilePath) @{WRAPPER_TEST_FAIL_STAGE='Package'}
        Assert-True ($result.ExitCode -ne 0) 'A signing failure must fail the wrapper'
        $calls = Get-Calls
        Assert-Equal @($calls | Where-Object { $_.stage -eq 'Package' }).Count 1 'The test must reach signing'
        Assert-Equal @($calls | Where-Object { $_.stage -eq 'Verify' }).Count 0 'A failed signature must not be reported as verified'
    }

    Test-Case 'VerifyFailureFailsBuild' {
        $null = Set-BuildProfile
        $before = (Get-FileHash -LiteralPath $profilePath).Hash
        $result = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Hot','-Profile',$profilePath) @{WRAPPER_TEST_FAIL_STAGE='Verify'}
        Assert-True ($result.ExitCode -ne 0) 'Independent Verify failure must fail the wrapper'
        Assert-Equal @((Get-Calls) | Where-Object { $_.stage -eq 'Verify' }).Count 1 'The test must reach independent verification'
        Assert-Equal (Get-FileHash -LiteralPath $profilePath).Hash $before 'A failed verification must not advance the local version/baseline'
    }

    Test-Case 'ConcurrentProfileEditKept' {
        $null = Set-BuildProfile
        $result = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Hot','-Profile',$profilePath) @{WRAPPER_TEST_EDIT_PROFILE='1'}
        $current = Get-Content -LiteralPath $profilePath -Raw | ConvertFrom-Json -AsHashtable
        Assert-Equal $current.ContentVersion 777 'A concurrent user edit must survive build completion or rollback'
        Assert-True ($result.ExitCode -ne 0) 'The wrapper must reject its stale profile update after a concurrent edit'
        Assert-Equal @((Get-Calls) | Where-Object { $_.stage -eq 'Verify' }).Count 1 'The controlled edit must be detected at the final profile boundary'
    }

    Test-Case 'RejectMissingAndroidKeys' {
        $null = Set-BuildProfile $true
        $result = Assert-Rejected @('-Action','Build','-Platform','Android','-Kind','Full') 'Production Android must require all signing variables'
        Assert-True (($result.Stdout+$result.Stderr) -match 'ASTRAL_ANDROID|keystore|signing|签名') 'Missing credentials must fail for the Android signing guard'
    }

    Test-Case 'RejectPartialAndroidKeys' {
        $null = Set-BuildProfile $true
        $result = Assert-Rejected @('-Action','Build','-Platform','Android','-Kind','Full') 'Partial Android signing variables must fail early' @{ASTRAL_ANDROID_KEYSTORE='FixturePrivateStore';ASTRAL_ANDROID_ALIAS='FixturePrivateAlias';ASTRAL_ANDROID_STORE_PASS='FixtureStorePassword'}
        foreach ($sentinel in @('FixturePrivateStore','FixturePrivateAlias','FixtureStorePassword')) {
            Assert-True (-not ($result.Stdout+$result.Stderr).Contains($sentinel)) 'Signing guards must not disclose credential values'
        }
    }

    Test-Case 'RejectRelativeKeystore' {
        $null = Set-BuildProfile $true
        $store = Join-Path $fixture 'UserSettings/TestKeys/Relative.jks'
        [IO.File]::WriteAllText($store, 'fixture; never used for real signing')
        # This relative path resolves to an existing file from the child cwd, so
        # rejection must enforce the absolute-identity contract, not missing input.
        $relative = [IO.Path]::GetRelativePath([IO.Path]::GetDirectoryName($runRoot), $store)
        $environment = @{ASTRAL_ANDROID_KEYSTORE=$relative;ASTRAL_ANDROID_ALIAS='FixtureAlias';ASTRAL_ANDROID_STORE_PASS='FixtureStorePassword';ASTRAL_ANDROID_ALIAS_PASS='FixtureAliasPassword'}
        $result = Assert-Rejected @('-Action','Build','-Platform','Android','-Kind','Full') 'Android signing must reject a relative keystore identity before Unity' $environment
        Assert-True (($result.Stdout+$result.Stderr) -match 'absolute|绝对') 'The keystore must be rejected for its relative identity'
    }

    Test-Case 'RejectMismatchedTrustKey' {
        $profile = Set-BuildProfile
        $other = [Security.Cryptography.RSA]::Create(3072)
        try {
            $parameters = $other.ExportParameters($false)
            Write-Json (Join-Path $fixture 'UserSettings/TestKeys/Other.json') @{modulus=[Convert]::ToBase64String($parameters.Modulus);exponent=[Convert]::ToBase64String($parameters.Exponent)}
        } finally { $other.Dispose() }
        $profile.ContentPublicKey = 'UserSettings/TestKeys/Other.json'
        Write-Json $profilePath $profile
        $result = Assert-Rejected @('-Action','Build','-Platform','Windows','-Kind','Full') 'A private key/public JSON mismatch must fail before Unity'
        Assert-True (($result.Stdout+$result.Stderr) -match 'key|RSA|trust|公钥|密钥') 'The mismatch must fail for the trust-key guard'
    }

    Test-Case 'HotNewTrustNeedsFull' {
        $profile = Set-BuildProfile
        $next = [Security.Cryptography.RSA]::Create(3072)
        try {
            $keyRoot = Join-Path $fixture 'UserSettings/TestKeys'
            [IO.File]::WriteAllText((Join-Path $keyRoot 'NextPrivate.key'), $next.ExportPkcs8PrivateKeyPem())
            $parameters = $next.ExportParameters($false)
            Write-Json (Join-Path $keyRoot 'NextPublic.json') @{modulus=[Convert]::ToBase64String($parameters.Modulus);exponent=[Convert]::ToBase64String($parameters.Exponent)}
        } finally { $next.Dispose() }
        $profile.SigningKey = 'UserSettings/TestKeys/NextPrivate.key'
        $profile.ContentPublicKey = 'UserSettings/TestKeys/NextPublic.json'
        Write-Json $profilePath $profile
        $result = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Hot','-Profile',$profilePath)
        Assert-True ($result.ExitCode -ne 0) 'A new valid signing pair cannot replace an existing mother trust key through Hot'
        Assert-Equal @((Get-Calls) | Where-Object { $_.stage -eq 'Unity' -and $_.mode -eq 'HotWindows' }).Count 0 'Changed player trust must stop before building hot content'
        Assert-Equal @((Get-Calls) | Where-Object { $_.stage -eq 'Package' }).Count 0 'Changed player trust must stop before signing'
        Assert-True (($result.Stdout+$result.Stderr) -match 'trust|Full|公钥|母包') 'The failure must identify the mother trust boundary'
    }

    Test-Case 'RejectMissingPrivateKey' {
        $profile = Set-BuildProfile
        $profile.SigningKey = 'UserSettings/NoPrivate.key'
        Write-Json $profilePath $profile
        $null = Assert-Rejected @('-Action','Build','-Platform','Windows','-Kind','Full') 'Build must require a real configured signing key before Unity'
    }

    Test-Case 'ExistingReleaseIsPreserved' {
        $null = Set-BuildProfile
        $arguments = @('-Action','Build','-Platform','Windows','-Kind','Hot','-Profile',$profilePath)
        $first = Invoke-Subject $arguments
        Assert-Equal $first.ExitCode 0 'The initial harness release must succeed'
        $packages = @((Get-Calls) | Where-Object { $_.stage -eq 'Package' })
        Assert-Equal $packages.Count 1 'The initial release must reach signing'
        $oldRelease = $packages[0].release
        $marker = Join-Path $oldRelease 'FixtureSigned.txt'
        $hash = (Get-FileHash -LiteralPath $marker).Hash
        $second = Invoke-Subject $arguments
        Assert-Equal (Get-FileHash -LiteralPath $marker).Hash $hash 'Repeating a build cannot modify an existing release'
        if ($second.ExitCode -eq 0) {
            $packages = @((Get-Calls) | Where-Object { $_.stage -eq 'Package' })
            Assert-True ($packages[-1].release -cne $oldRelease) 'A successful repeat must create a distinct release'
        }
    }

    Test-Case 'FullThenHotKeepsSourceIndex' {
        $null = Set-BuildProfile
        $environment = @{WRAPPER_TEST_INSTALL_MUTATION='1'}
        $full = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Full','-Profile',$profilePath) $environment
        Assert-Equal $full.ExitCode 0 ('Full must complete before the same-source Hot check: ' + $full.Stderr)
        $hot = Invoke-Subject @('-Action','Build','-Platform','Windows','-Kind','Hot','-Profile',$profilePath) $environment
        Assert-Equal $hot.ExitCode 0 ('Same author inputs must allow Hot after InstallHybridCLR derived Settings were restored by Prepare: ' + $hot.Stderr)
        $calls = Get-Calls
        Assert-Equal @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -eq 'InstallHybridCLR' }).Count 1 'The first build must actually exercise fresh runtime installation'
        Assert-Equal @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -eq 'CheckHybridCLR' }).Count 1 'The subsequent Hot must reuse its installed runtime'
        Assert-Equal @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -eq 'HotWindows' }).Count 1 'The same-source Hot must reach its target build'
    }
    Test-Case 'BothFullSharesOnlyTheLogicalArchive' {
        $null = Set-BuildProfile
        $result = Invoke-Subject @('-Action','Build','-Platform','Both','-Kind','Full','-Texture','Etc2','-Profile',$profilePath)
        Assert-Equal $result.ExitCode 0 ('Both full players must complete: ' + $result.Stderr)
        $calls = Get-Calls
        $builds = @($calls | Where-Object { $_.stage -eq 'Unity' -and $_.mode -in @('Windows','AndroidEtc2') })
        $run = Split-Path -Parent $builds[0].reportRoot
        $completed = Get-Content -LiteralPath (Join-Path $run 'Complete.json') -Raw | ConvertFrom-Json
        $batch = [IO.Path]::GetFileName($run).Substring(3)
        Assert-Equal $completed.targets.Count 2 'Both full target receipts are available'
        Assert-True ($completed.targets[0].baselineId -cne $completed.targets[1].baselineId) 'Both full players require independent mother IDs'
        foreach ($target in $completed.targets) {
            $signed = Get-Content -LiteralPath (Join-Path $target.release 'ReplayIdentity.json') -Raw | ConvertFrom-Json
            $mother = Get-Content -LiteralPath (Join-Path $target.client 'player-baseline.json') -Raw | ConvertFrom-Json
            Assert-Equal $signed.archiveId $script:expectedReplay 'Share the same rule identity across mother packages'
            Assert-Equal $signed.baselineId $mother.baselineId 'Keep each native baseline ID'
            Assert-Equal $signed.platform $mother.platform 'Keep each native platform'
        }
    }
}

$failed = @($results | Where-Object { $_.Result -eq 'Failed' })
Write-Json (Join-Path $runRoot 'Results.json') @{
    SubjectPath=$subject; ExecutedPath=(Join-Path $toolsRoot 'BuildPackage.ps1')
    SubjectSha256=(Get-FileHash -LiteralPath (Join-Path $toolsRoot 'BuildPackage.ps1') -Algorithm SHA256).Hash.ToLowerInvariant()
    FixtureRoot=$fixture; Total=$results.Count; Passed=($results.Count-$failed.Count); Failed=$failed.Count
    Scope='Real wrapper black-box Plan/guards; optional external-boundary orchestration fakes only. No real Unity, SDK build, signature, compatibility or installation acceptance.'
    Cases=$results
}
Write-Host ("BuildPackage wrapper tests: $($results.Count-$failed.Count)/$($results.Count); evidence=$runRoot")
if ($results.Count -eq 0 -or $failed.Count -gt 0) { exit 1 }
exit 0
