#requires -Version 7.4
param(
    [Parameter(Mandatory)][ValidateSet('Launcher','Prepare','Archive')][string]$Action,
    [string]$BuildRoot,
    [string]$TrialRoot,
    [string]$SourceRoot,
    [ValidateSet(53,54,55,56,57,58,59)][int]$ContentVersion = 53
)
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
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (!$BuildRoot) { $BuildRoot = Join-Path $repo '.artifacts/arena-entry-fix/build' }
$trial = if ($TrialRoot) { [IO.Path]::GetFullPath($TrialRoot) } else { Join-Path $repo ".artifacts/windows-r$ContentVersion" }
$local = Join-Path $trial 'local'
$client = Join-Path $trial 'client'
$backend = Join-Path $trial 'backend'
$release = Join-Path $trial 'release'
$identity = Join-Path $local 'trial-identity.json'
$cmd = Join-Path $trial 'StartTrial.cmd'
$launcher = Join-Path $local "Start-R${ContentVersion}IsolatedTrial.ps1"
if (Test-Path -LiteralPath (Resolve-NamePath -Path $launcher)) {
    $hash = (Get-FileHash -LiteralPath (Resolve-NamePath -Path $launcher)).Hash
    foreach ($redirect in Get-NameChildItem -LiteralPath (Resolve-NamePath -Path $PSScriptRoot) -Filter 'R*-UpgradeExistingEntry.ps1') {
        if ($hash -ceq (Get-FileHash -LiteralPath (Resolve-NamePath -Path $redirect.FullName)).Hash) { throw '此试玩入口已就地升级。重建旧包请使用独立的 -TrialRoot。' }
    }
}
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path $local -Write)) | Out-Null
Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $repo "Tools/LocalPlay/R${ContentVersion}-IsolatedTrial.cmd")) -Destination (Resolve-NamePath -Path $cmd -Write) -Force
Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $repo 'Tools/LocalPlay/Start-R53IsolatedTrial.ps1')) -Destination (Resolve-NamePath -Path $launcher -Write) -Force
$guide = [IO.File]::ReadAllText((Resolve-NamePath -Path (Join-Path $repo "Tools/LocalPlay/R${ContentVersion}-IsolatedTrial.md")))
[IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $local 'TrialGuide.md') -Write),
    $guide.Replace('独立试玩.cmd', 'StartTrial.cmd'), [Text.UTF8Encoding]::new($false))
if ($Action -eq 'Launcher') { return }
if ($ContentVersion -eq 58) { & (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'Copy-R58TrialBackend.ps1') -Executable) -TrialRoot $trial }
if ($ContentVersion -eq 59) { & (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'Copy-R59TrialBackend.ps1') -Executable) -TrialRoot $trial }

$build = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $BuildRoot)).Path
$mother = Join-Path $repo '.artifacts/windows-r52/client'
$old = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $repo '.artifacts/windows-r52/local/trial-identity.json')) | ConvertFrom-Json
$baseline = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $mother 'player-baseline.json')) | ConvertFrom-Json
$receipt = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $build 'package.complete.json')) | ConvertFrom-Json
if ($old.version -ne 52 -or $old.baselineId -cne '4bc3fc1a8d35492697d357f385c98e6d' -or
    (Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $mother 'player-baseline.json'))).Hash -cne $old.baselineSha256 -or
    (Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $mother 'AstralOath.exe'))).Hash -cne $old.clientSha256 -or
    $baseline.appVersion -cne '0.1.28' -or $baseline.architecture -cne 'x64' -or
    $baseline.platform -cne 'StandaloneWindows64' -or $receipt.contentVersion -ne $ContentVersion -or
    $receipt.packageDirectory -cne "bundles/StandaloneWindows64/Foundation/foundation-$ContentVersion" -or
    $baseline.baselineId -cne $old.baselineId -or $baseline.baselineId -cne $receipt.baselineId -or !$baseline.requiresDownloadedContent) {
    throw '母包、平台、内容版本或基线标识不匹配。'
}
$runtimeNames = @('AstralOath.exe','GameAssembly.dll','UnityCrashHandler64.exe','UnityPlayer.dll',
    'baselib.dll','player-baseline.json','AstralOath_Data')
if (Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $mother 'WinPixEventRuntime.dll'))) { $runtimeNames += 'WinPixEventRuntime.dll' }
if (!(Test-Path -LiteralPath (Resolve-NamePath -Path $client))) {
    $stage = Join-Path $trial ('client-preparing-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory((Resolve-NamePath -Path $stage -Write)) | Out-Null
    foreach ($name in $runtimeNames) { Copy-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $mother $name)) -Destination (Resolve-NamePath -Path $stage -Write) -Recurse }
    [IO.Directory]::Move((Resolve-NamePath -Path $stage -Write -Entry),(Resolve-NamePath -Path $client -Write -Entry))
} elseif ((Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $client 'player-baseline.json'))).Hash -ne
    (Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $mother 'player-baseline.json'))).Hash) {
    throw '现有交付目录属于另一个母包。'
}
$manifestPath = Join-Path $release 'manifest.json'
$signed = Join-Path (Join-Path $repo '.artifacts/releases') (Split-Path -Leaf $build)
if ($ContentVersion -ge 54 -and !(Test-Path -LiteralPath (Resolve-NamePath -Path $release)) -and (Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $signed 'manifest.json')))) {
    $signedManifest = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $signed 'manifest.json')) | ConvertFrom-Json
    if ($signedManifest.version -ne $ContentVersion -or $signedManifest.schemaVersion -ne 3) { throw 'Unity 构建对应的签名内容版本不匹配。' }
    $staging = Join-Path $trial ('release-preparing-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $staging 'yooasset/Foundation') -Write)) | Out-Null
    foreach ($name in (@('manifest.json','manifest.sig') + @($signedManifest.files.path))) {
        if ($name -cnotmatch '^(manifest\.(json|sig)|yooasset/Foundation/[a-zA-Z0-9_.-]+)$') { throw '签名清单路径无效。' }
        $sourceFile = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $signed $name))
        if ($sourceFile.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw '签名归档含重解析点。' }
        New-Item -ItemType HardLink -Path (Resolve-NamePath -Path (Join-Path $staging $name) -Write) -Target $sourceFile.FullName | Out-Null
    }
    [IO.Directory]::Move((Resolve-NamePath -Path $staging -Write -Entry),(Resolve-NamePath -Path $release -Write -Entry))
}
if (!(Test-Path -LiteralPath (Resolve-NamePath -Path $manifestPath))) {
    $signingKey = if ($env:ASTRAL_SIGNING_KEY) { $env:ASTRAL_SIGNING_KEY } else { Join-Path $repo '.artifacts/keys/foundation-dev/private.key' }
    $sourceArguments = @{}
    if ($SourceRoot) { $sourceArguments.SourceRoot = $SourceRoot }
    & (Resolve-NamePath -Path (Join-Path $repo 'Tools/Content/Package-Unity.ps1') -Executable) -BuildOutput (Resolve-NamePath -Path $build) -Key (Resolve-NamePath -Path $signingKey) -Release $release -SchemaVersion 3 @sourceArguments
    if ($LASTEXITCODE) { throw "R${ContentVersion} 签名内容构建失败。" }
}
$manifest = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path $manifestPath) | ConvertFrom-Json
if ($manifest.version -ne $ContentVersion -or $manifest.schemaVersion -ne 3) { throw "需要 R${ContentVersion} Schema 3 签名清单。" }
# Unity serializes the minimal player's signed-source TextAsset in resources.assets.
# Verify against that player's trust root, including its two embedded URLs.
$assets = [Text.Encoding]::Latin1.GetString([IO.File]::ReadAllBytes((Resolve-NamePath -Path (Join-Path $client 'AstralOath_Data/resources.assets'))))
$source = [regex]::Match($assets,'\{[^{}\x00]{0,2048}"manifestUrl"[^{}\x00]{1,2048}\}').Value
if (!$source) { throw '母包内未找到签名源配置。' }
$trust = $source | ConvertFrom-Json
if ($trust.manifestUrl -cne 'http://127.0.0.1:5392/manifest.json' -or $trust.signatureUrl -cne 'http://127.0.0.1:5392/manifest.sig') {
    throw '母包签名源与 5392 试玩服务不一致。'
}
$rsa = [Security.Cryptography.RSA]::Create()
try {
    $key = [Security.Cryptography.RSAParameters]::new()
    $key.Modulus = [Convert]::FromBase64String($trust.modulus)
    $key.Exponent = [Convert]::FromBase64String($trust.exponent)
    $rsa.ImportParameters($key)
    if (!$rsa.VerifyData([IO.File]::ReadAllBytes((Resolve-NamePath -Path $manifestPath)),[IO.File]::ReadAllBytes((Resolve-NamePath -Path (Join-Path $release 'manifest.sig'))),
        [Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)) {
        throw "R${ContentVersion} 签名不能由母包内置公钥验证。"
    }
} finally { $rsa.Dispose() }
$sourcePackage = Join-Path $build $receipt.packageDirectory
$payload = [Collections.Generic.List[IO.FileInfo]]::new()
foreach ($entry in $manifest.files) {
    if ($entry.path -cnotmatch '^yooasset/Foundation/([a-zA-Z0-9_.-]+)$') { throw '清单中存在非预期资源路径。' }
    $original = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $sourcePackage $Matches[1]))
    $file = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $release $entry.path))
    if ($original.Length -ne $entry.size -or $file.Length -ne $entry.size -or
        (Get-FileHash -LiteralPath (Resolve-NamePath -Path $file.FullName)).Hash -ine $entry.sha256 -or
        (Get-FileHash -LiteralPath (Resolve-NamePath -Path $original.FullName)).Hash -ine $entry.sha256) {
        throw "原构建、签名清单和交付资源不匹配：$($entry.path)"
    }
    $payload.Add($file)
}
$pin = [ordered]@{
    version=$ContentVersion; appVersion=$baseline.appVersion; baselineId=$baseline.baselineId
    backendSha256=(Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $backend 'AstralOath.Server.dll'))).Hash
    manifestSha256=(Get-FileHash -LiteralPath (Resolve-NamePath -Path $manifestPath)).Hash
    signatureSha256=(Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $release 'manifest.sig'))).Hash
    clientSha256=(Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $client 'AstralOath.exe'))).Hash
    baselineSha256=(Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $client 'player-baseline.json'))).Hash
}
if ($ContentVersion -eq 59) { $pin.sharedSha256=(Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $backend 'AstralOath.Shared.dll'))).Hash }
if ($ContentVersion -ge 55) { $pin.battleSha256=(Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $backend 'AstralOath.Battle.dll'))).Hash }
if (Test-Path -LiteralPath (Resolve-NamePath -Path $identity)) {
    $prior = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path $identity) | ConvertFrom-Json -AsHashtable
    foreach ($key in $pin.Keys) { if ($prior[$key] -cne $pin[$key]) { throw "已锁定的 R${ContentVersion} 文件发生变化：$key" } }
} else {
    $pin | ConvertTo-Json | Set-Content -LiteralPath (Resolve-NamePath -Path $identity -Write) -Encoding utf8
}
if ($Action -eq 'Prepare') { Write-Output "R${ContentVersion} 已准备：$cmd"; return }
$zip = Join-Path $trial "AstralOath-R${ContentVersion}-Windows.zip"
if (Test-Path -LiteralPath (Resolve-NamePath -Path $zip)) { throw '已有归档，拒绝覆盖。' }
$files = [Collections.Generic.List[IO.FileInfo]]::new()
foreach ($name in @('StartTrial.cmd',"local/Start-R${ContentVersion}IsolatedTrial.ps1",'local/TrialGuide.md','local/trial-identity.json','release/manifest.json','release/manifest.sig')) {
    $files.Add((Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $trial $name))))
}
$files.AddRange($payload)
foreach ($name in $runtimeNames) {
    $sourceItem = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $mother $name))
    $sourceFiles = if ($sourceItem.PSIsContainer) { Get-ChildItem -LiteralPath (Resolve-NamePath -Path $sourceItem.FullName) -Recurse -File } else { $sourceItem }
    foreach ($sourceFile in $sourceFiles) {
        $rel = [IO.Path]::GetRelativePath($mother,$sourceFile.FullName)
        $file = Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $client $rel))
        if ($file.Length -ne $sourceFile.Length -or (Get-FileHash -LiteralPath (Resolve-NamePath -Path $file.FullName)).Hash -ne (Get-FileHash -LiteralPath (Resolve-NamePath -Path $sourceFile.FullName)).Hash) {
            throw "交付客户端与最终母包不一致：$rel"
        }
        $files.Add($file)
    }
}
foreach ($file in (Get-ChildItem -LiteralPath (Resolve-NamePath -Path $backend) -Recurse -File)) {
    $rel = [IO.Path]::GetRelativePath($backend,$file.FullName).Replace('\','/')
    if ($rel -match '^[^/]+\.pdb$') { continue }
    if ($rel -cnotmatch '^([^/]+\.dll|AstralOath\.Server\.(exe|deps\.json|runtimeconfig\.json|staticwebassets\.endpoints\.json)|web\.config|Inventory/training-equipment\.json|Summon/summon-banners\.json|runtimes/[^/]+/lib/net[0-9.]+/[^/]+\.dll)$') {
        throw "后端发布包含未分类文件：$rel"
    }
    $files.Add($file)
}
$temporary = Join-Path $trial ("R${ContentVersion}-" + [guid]::NewGuid().ToString('N') + '.partial')
$writer = [IO.Compression.ZipFile]::Open($temporary,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in $files) {
        $rel = [IO.Path]::GetRelativePath($trial,$file.FullName).Replace('\','/')
        if ($rel -imatch '(?:^|/)(?:\.git|private|runtime/logs|qa-credentials)(?:/|$)|\.(?:key|pem|pfx|cnf|clixml|log)$') {
            throw "归档包含敏感或本机运行文件：$rel"
        }
        $level = if ($file.Extension -eq '.bundle') { [IO.Compression.CompressionLevel]::NoCompression } else { [IO.Compression.CompressionLevel]::Fastest }
        $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($writer,$file.FullName,$rel,$level)
    }
} finally { $writer.Dispose() }
$reader = [IO.Compression.ZipFile]::OpenRead($temporary)
try {
    if ($reader.Entries.Count -ne $files.Count) { throw '归档文件数不一致。' }
    foreach ($file in $files) {
        $rel = [IO.Path]::GetRelativePath($trial,$file.FullName).Replace('\','/')
        $entry = $reader.GetEntry($rel)
        if (!$entry -or $entry.Length -ne $file.Length) { throw "归档条目无效：$rel" }
        $stream = $entry.Open()
        try { $zippedHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($zippedHash -cne (Get-FileHash -LiteralPath (Resolve-NamePath -Path $file.FullName)).Hash) { throw "归档解压数据与源文件不一致：$rel" }
    }
} finally { $reader.Dispose() }
$sha = (Get-FileHash -LiteralPath (Resolve-NamePath -Path $temporary)).Hash.ToLowerInvariant()
[IO.File]::Move((Resolve-NamePath -Path $temporary -Write -Entry),(Resolve-NamePath -Path $zip -Write -Entry))
"$sha  AstralOath-R${ContentVersion}-Windows.zip" | Set-Content -LiteralPath (Resolve-NamePath -Path "$zip.sha256" -Write) -Encoding ascii
@{version=$ContentVersion;appVersion=$baseline.appVersion;baselineId=$baseline.baselineId;entries=$files.Count;
    resourceFiles=$manifest.files.Count;bytes=(Get-Item -LiteralPath (Resolve-NamePath -Path $zip)).Length;sha256=$sha} |
    ConvertTo-Json | Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $trial 'archive.json') -Write) -Encoding utf8
Write-Output "R${ContentVersion} ZIP 归档完成：$zip"
