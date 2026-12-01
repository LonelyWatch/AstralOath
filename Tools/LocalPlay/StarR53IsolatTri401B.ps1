#requires -Version 7.4
[CmdletBinding()]
param(
    [switch]$ServicesOnly,
    [switch]$VerifyOnly,
    [string]$Repository = 'D:\UnityProjects\AstralOath',
    [string]$TrialRoot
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
$repo = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $Repository)).Path
$sourceLauncherName = Split-Path -Leaf (Resolve-NamePath -Path $PSCommandPath -Original)
if ($sourceLauncherName -cnotmatch '^Start-R(53|54|55|56|57|58|59)IsolatedTrial\.ps1$') { throw '启动器文件名没有可识别的内容版本。' }
$releaseNumber = [int]$Matches[1]
$label = "R$releaseNumber"
if (!$TrialRoot) { $TrialRoot = Join-Path $repo ".artifacts/windows-r$releaseNumber" }
$trial = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $TrialRoot)).Path
$local = Join-Path $trial 'local'
$runtime = Join-Path $repo ".artifacts/windows-r$releaseNumber/local/runtime"
$feed = Join-Path $trial 'release'
$client = Join-Path $trial 'client'
$dll = Join-Path $trial 'backend/AstralOath.Server.dll'
$dotnet = Join-Path $repo '.tools/dotnet/dotnet.exe'
$python = Join-Path $repo '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe'
$gameUrl = 'http://127.0.0.1:7852'
$feedUrl = 'http://127.0.0.1:5392'
$hostState = Join-Path $runtime 'isolated-host.json'

function Assert-TrialFile([string]$Path, [string]$Hash) {
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $Path)).Hash -ne $Hash) { throw "${label} 文件校验失败：$Path" }
}

function Get-TrialListener([int]$Port) {
    $owner = 0
    foreach ($line in (netstat.exe -ano -p TCP)) {
        if ($line -match ('^\s*TCP\s+(\S+):' + $Port + '\s+\S+\s+LISTENING\s+(\d+)\s*$')) {
            if ($Matches[1] -ne '127.0.0.1' -or $owner) { throw "端口 $Port 存在非预期监听。请检查占用。" }
            $owner = [int]$Matches[2]
        }
    }
    return $owner
}

function Test-TrialHost {
    $health = Invoke-RestMethod "$gameUrl/health/ready" -TimeoutSec 4 -NoProxy
    $version = Invoke-RestMethod "$gameUrl/api/entry/version" -TimeoutSec 4 -NoProxy
    if ($health.Trim() -ne 'Healthy' -or $version.realmId -cne 'undying-memory' -or $version.minimumAppVersion -cne '0.1.28') {
        throw '7852 游戏服务未就绪或版本不匹配。'
    }
}

function Test-TrialFeed {
    foreach ($pair in @(@('manifest.json',$pin.manifestSha256),@('manifest.sig',$pin.signatureSha256))) {
        $response = Invoke-WebRequest "$feedUrl/$($pair[0])" -NoProxy -MaximumRedirection 0 -TimeoutSec 4
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($response.RawContentStream.ToArray()))
        if ($hash -ne $pair[1]) { throw '5392 正在提供另一份签名资源。请检查占用。' }
    }
}

function Wait-TrialService([Diagnostics.Process]$Process, [int]$Port, [scriptblock]$Check) {
    $until = [datetime]::UtcNow.AddSeconds(30)
    do {
        if ($Process.HasExited) { throw "端口 $Port 的服务启动后退出。日志位于 $runtime。" }
        if ((Get-TrialListener $Port) -eq $Process.Id) {
            try { & (Resolve-NamePath -Path $Check -Executable); return } catch { if ([datetime]::UtcNow -ge $until) { throw } }
        }
        Start-Sleep -Milliseconds 250
    } while ([datetime]::UtcNow -lt $until)
    throw "等待端口 $Port 的服务就绪超时。日志位于 $runtime。"
}

function Start-TrialHost {
    $connection = [System.Data.Common.DbConnectionStringBuilder]::new()
    $config = Join-Path $repo '.artifacts/identity-social-followup/server/test-connection.txt'
    $connection.set_ConnectionString([IO.File]::ReadAllText((Resolve-NamePath -Path $config)).Trim())
    if ($connection['Server'] -ne '127.0.0.1' -or [int]$connection['Port'] -ne 3307 -or $connection['Database'] -cne 'astraloath_uid_20261128') {
        throw '当前玩家数据库配置不匹配。'
    }
    $run = [Guid]::NewGuid().ToString('N')
    if (!(Get-TrialListener 3307)) {
        $shared = Join-Path $repo '.artifacts/windows-r38/server'
        . (Resolve-NamePath -Path (Join-Path $shared 'Cutover.Common.ps1') -Executable)
        . (Resolve-NamePath -Path (Join-Path $shared 'Runtime.Common.ps1') -Executable)
        $context = Get-R38RuntimeContext
        $context.Output = $runtime
        $null = Ensure-R38RuntimeMySql $context -BootId "r$releaseNumber-$run"
    }
    $settings = @{
        ConnectionStrings__MySql=$connection.get_ConnectionString()
        Server__Port='7852'; Server__BindAddress='127.0.0.1'; Entry__MinimumAppVersion='0.1.28'
        ASPNETCORE_ENVIRONMENT='Development'; DOTNET_ENVIRONMENT='Development'
        Logging__LogLevel__Default='Warning'; DOTNET_ROOT=(Split-Path $dotnet)
    }
    $hostArguments = @{
        FilePath=$dotnet; WorkingDirectory=(Split-Path $dll); Environment=$settings
        WindowStyle='Hidden'; PassThru=$true
    }
    $migration = Start-Process @hostArguments -ArgumentList @(('"' + $dll + '"'),'migrate') -Wait -RedirectStandardOutput (Join-Path $runtime "$run-migrate.out") -RedirectStandardError (Join-Path $runtime "$run-migrate.err")
    if ($migration.ExitCode -ne 0) { throw "${label} 玩家数据库迁移失败。请查看 $runtime 下本次 migrate 日志。" }
    $proc = Start-Process @hostArguments -ArgumentList ('"' + $dll + '"') -RedirectStandardOutput (Join-Path $runtime "$run-host.out") -RedirectStandardError (Join-Path $runtime "$run-host.err")
    $record = @{pid=$proc.Id; startUtcTicks=[string]$proc.StartTime.ToUniversalTime().Ticks; sha256=$pin.backendSha256}
    $temp = "$hostState.new"
    $record | ConvertTo-Json | Set-Content -LiteralPath (Resolve-NamePath -Path $temp -Write) -Encoding utf8
    [IO.File]::Move((Resolve-NamePath -Path $temp -Write -Entry),(Resolve-NamePath -Path $hostState -Write -Entry),$true)
    Wait-TrialService $proc 7852 { Test-TrialHost }
}

. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
$pin = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $local 'trial-identity.json')) -Raw | ConvertFrom-Json
if ($pin.version -ne $releaseNumber -or $pin.appVersion -cne '0.1.28') { throw "${label} 试玩标识不匹配。" }
Assert-TrialFile $dll $pin.backendSha256
if ($releaseNumber -eq 59) { Assert-TrialFile (Join-Path $trial 'backend/AstralOath.Shared.dll') $pin.sharedSha256 }
if ($releaseNumber -ge 55) { Assert-TrialFile (Join-Path $trial 'backend/AstralOath.Battle.dll') $pin.battleSha256 }
Assert-TrialFile (Join-Path $feed 'manifest.json') $pin.manifestSha256
Assert-TrialFile (Join-Path $feed 'manifest.sig') $pin.signatureSha256
Assert-TrialFile (Join-Path $client 'AstralOath.exe') $pin.clientSha256
Assert-TrialFile (Join-Path $client 'player-baseline.json') $pin.baselineSha256
$guard = [Threading.Mutex]::new($false,'Local\AstralOath-IsolatedTrial-7852-5392')
$held = $false
try {
    try { $held = $guard.WaitOne(60000) } catch [Threading.AbandonedMutexException] { $held = $true }
    if (!$held) { throw "另一个 ${label} 启动器仍在工作。" }
    $apiOwner = Get-TrialListener 7852
    $feedOwner = Get-TrialListener 5392
    if ($apiOwner) {
        if (!(Test-Path -LiteralPath (Resolve-NamePath -Path $hostState))) { throw "7852 已有监听，缺少 ${label} 启动回执。" }
        $record = Get-Content -LiteralPath (Resolve-NamePath -Path $hostState) -Raw | ConvertFrom-Json
        $proc = Get-Process -Id $apiOwner
        if ($proc.Path -ne $dotnet -or $apiOwner -ne $record.pid -or [string]$proc.StartTime.ToUniversalTime().Ticks -cne $record.startUtcTicks -or $record.sha256 -ne $pin.backendSha256) {
            throw '7852 已由其他进程占用。请检查后重试。'
        }
        Test-TrialHost
    }
    if ($feedOwner) { Test-TrialFeed }
    if ($VerifyOnly) {
        Write-Output "${label} 文件校验通过。当前游戏监听 PID=$apiOwner，资源监听 PID=$feedOwner。"
        return
    }
    [IO.Directory]::CreateDirectory((Resolve-NamePath -Path $runtime -Write)) | Out-Null
    if (!$apiOwner) { Start-TrialHost }
    if (!$feedOwner) {
        $log = Join-Path $runtime ('feed-' + [Guid]::NewGuid().ToString('N'))
        $proc = Start-Process $python -ArgumentList @('-I','-m','http.server','5392','--bind','127.0.0.1','--directory',('"' + $feed + '"')) -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
        Wait-TrialService $proc 5392 { Test-TrialFeed }
    }
    Write-Output "${label} 游戏服务 $gameUrl 与签名资源 $feedUrl 已就绪。"
    if ($ServicesOnly) { return }
    $proc = Start-Process (Join-Path $client 'AstralOath.exe') -WorkingDirectory $client -Environment @{ASTRAL_FOUNDATION_URL=$gameUrl; NO_PROXY='127.0.0.1,localhost'} -PassThru
    @{pid=$proc.Id; startUtcTicks=[string]$proc.StartTime.ToUniversalTime().Ticks; path=$proc.Path} |
        ConvertTo-Json | Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $runtime 'last-client.json') -Write) -Encoding utf8
} finally {
    if ($held) { $guard.ReleaseMutex() }
    $guard.Dispose()
}
