#requires -Version 7.4
[CmdletBinding()]
param([string]$Repository = 'D:\UnityProjects\AstralOath', [string]$BackendDirectory, [ValidateSet(7853,7855,7866,7867,7868)][int]$Port=7853, [switch]$VerifyOnly)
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
$repo = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $Repository)).Path
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
if (!$BackendDirectory) {
    $defaultVersion = @{7853=53;7855=55;7866=56;7867=57;7868=59}[$Port]
    $BackendDirectory = Join-Path $repo ".artifacts/windows-r$defaultVersion/backend"
}
$dll = (Resolve-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $BackendDirectory 'AstralOath.Server.dll'))).Path
$dotnet = (Resolve-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $repo '.tools/dotnet/dotnet.exe'))).Path
$runtime = Join-Path $repo '.artifacts/arena-entry-fix/runtime'
if ($Port -ge 7855) { $runtime = Join-Path $repo (".artifacts/arena-r" + @{7855=55;7866=56;7867=57;7868=59}[$Port] + "/runtime") }
$private = Join-Path $repo '.artifacts/arena-entry-fix/private'
$state = Join-Path $runtime 'host.json'
$stamp = (Get-FileHash -LiteralPath (Resolve-NamePath -Path $dll) -Algorithm SHA256).Hash
$serverUrl = "http://127.0.0.1:$Port"
$dbName = 'astraloath_r53_manual_20261129'
$mysql = Join-Path $repo '.tools/mysql/mysql-8.4.13-winx64/bin/mysql.exe'
$admin = Join-Path $repo '.artifacts/mysql/admin.cnf'
$credential = Join-Path $private 'r53-database.clixml'

function Get-LocalListener([int]$Port) {
    foreach ($line in (netstat.exe -ano -p TCP)) {
        if ($line -match ('^\s*TCP\s+(\S+):' + $Port + '\s+\S+\s+LISTENING\s+(\d+)\s*$')) {
            if ($Matches[1] -ne '127.0.0.1') { throw "端口 $Port 已用于非环回服务。" }
            return [int]$Matches[2]
        }
    }
    return 0
}

function Test-Ready {
    $health = Invoke-RestMethod "$serverUrl/health/ready" -NoProxy -TimeoutSec 3
    $entry = Invoke-RestMethod "$serverUrl/api/entry/version" -NoProxy -TimeoutSec 3
    return ($health.Trim() -eq 'Healthy' -and $entry.realmId -ceq 'undying-memory' -and $entry.minimumAppVersion -ceq '0.1.28')
}

function Get-TrialDatabase {
    if (!(Test-Path -LiteralPath (Resolve-NamePath -Path $credential))) {
        $existing = & (Resolve-NamePath -Path $mysql -Executable) "--defaults-extra-file=$admin" --protocol=tcp --host=127.0.0.1 --port=3307 --batch -N -e "SELECT COUNT(*) FROM mysql.user WHERE User IN ('r53_trial','r53_migrate')"
        if ($LASTEXITCODE -ne 0 -or $existing -ne '0') { throw 'R53 数据库账号已被使用或无法检查。请恢复本机原始 R53 连接配置。' }
        $keys = @{}
        foreach ($role in @('play','migrate')) {
            $secret = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
            $keys[$role] = [pscredential]::new("r53_$role",(ConvertTo-SecureString $secret -AsPlainText -Force))
        }
        Export-Clixml -LiteralPath $credential -InputObject $keys
    }
    $keys = Import-Clixml -LiteralPath $credential
    $play = $keys.play.GetNetworkCredential().Password
    $migrate = $keys.migrate.GetNetworkCredential().Password
    if ($play -notmatch '^[A-F0-9]{64}$' -or $migrate -notmatch '^[A-F0-9]{64}$') { throw 'R53 本机凭据格式无效。' }
    # MySQL treats underscores in database grants as wildcards unless escaped.
    $scope = $dbName.Replace('_','\_')
    if (!(Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $private 'database-provisioned')))) {
        $sql = @"
CREATE DATABASE IF NOT EXISTS $dbName CHARACTER SET utf8mb4;
CREATE USER IF NOT EXISTS 'r53_trial'@'127.0.0.1' IDENTIFIED BY '$play';
CREATE USER IF NOT EXISTS 'r53_migrate'@'127.0.0.1' IDENTIFIED BY '$migrate';
GRANT SELECT, INSERT, UPDATE, DELETE ON ``$scope``.* TO 'r53_trial'@'127.0.0.1';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, DROP, INDEX, REFERENCES ON ``$scope``.* TO 'r53_migrate'@'127.0.0.1';
"@
        # Keep generated passwords out of process command lines, host logs and the distribution.
        $sql | & (Resolve-NamePath -Path $mysql -Executable) "--defaults-extra-file=$admin" --protocol=tcp --host=127.0.0.1 --port=3307 --batch --silent 2>$null
        if ($LASTEXITCODE) { throw 'R53 本机数据库账号配置失败。' }
        [IO.File]::WriteAllText((Resolve-NamePath -Path (Join-Path $private 'database-provisioned') -Write),'7853')
    }
    return @{play=$play;migrate=$migrate}
}

$guard = [Threading.Mutex]::new($false,"Local\AstralOath-R53-GameServer-$Port")
$held = $false
try {
    try { $held = $guard.WaitOne(60000) } catch [Threading.AbandonedMutexException] { $held = $true }
    if (!$held) { throw '另一个 R53 游戏服务启动器仍在运行。' }
    [IO.Directory]::CreateDirectory((Resolve-NamePath -Path $runtime -Write)) | Out-Null
    $owner = Get-LocalListener $Port
    if ($owner) {
        $record = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path $state) | ConvertFrom-Json
        $proc = Get-Process -Id $owner
        if ($proc.Path -ne $dotnet -or $record.pid -ne $owner -or $record.sha256 -ne $stamp -or
            $record.startUtcTicks -cne [string]$proc.StartTime.ToUniversalTime().Ticks -or !(Test-Ready)) {
            throw "$Port 已有另一份服务或服务未就绪。"
        }
        Write-Output $serverUrl
        return
    }
    if ($VerifyOnly) { Write-Output "$Port 尚未监听。"; return }
    $run = [Guid]::NewGuid().ToString('N')
    if (!(Get-LocalListener 3307)) {
        $shared = Join-Path $repo '.artifacts/windows-r38/server'
        . (Resolve-NamePath -Path (Join-Path $shared 'Cutover.Common.ps1') -Executable)
        . (Resolve-NamePath -Path (Join-Path $shared 'Runtime.Common.ps1') -Executable)
        $context = Get-R38RuntimeContext
        $context.Output = $runtime
        $null = Ensure-R38RuntimeMySql $context -BootId "r53-$run"
    }
    [IO.Directory]::CreateDirectory((Resolve-NamePath -Path $private -Write)) | Out-Null
    $keys = Get-TrialDatabase
    $settings = @{
        Server__Port=[string]$Port; Server__BindAddress='127.0.0.1'; Entry__MinimumAppVersion='0.1.28'
        ASPNETCORE_ENVIRONMENT='Development'; DOTNET_ENVIRONMENT='Development'; Logging__LogLevel__Default='Warning'
        DOTNET_ROOT=(Split-Path $dotnet)
    }
    $command = @{FilePath=$dotnet;WorkingDirectory=(Split-Path $dll);Environment=$settings;WindowStyle='Hidden';PassThru=$true}
    $settings.ConnectionStrings__MySql="Server=127.0.0.1;Port=3307;Database=$dbName;User ID=r53_migrate;Password=$($keys.migrate)"
    $migration = Start-Process @command -ArgumentList @(('"' + $dll + '"'),'migrate') -Wait -RedirectStandardOutput (Join-Path $runtime "$run-migrate.out") -RedirectStandardError (Join-Path $runtime "$run-migrate.err")
    if ($migration.ExitCode) { throw "R53 隔离库迁移失败，详见 $runtime。" }
    $settings.ConnectionStrings__MySql="Server=127.0.0.1;Port=3307;Database=$dbName;User ID=r53_trial;Password=$($keys.play)"
    $proc = Start-Process @command -ArgumentList ('"' + $dll + '"') -RedirectStandardOutput (Join-Path $runtime "$run-host.out") -RedirectStandardError (Join-Path $runtime "$run-host.err")
    [IO.File]::WriteAllText((Resolve-NamePath -Path $state -Write),(@{pid=$proc.Id;sha256=$stamp;startUtcTicks=[string]$proc.StartTime.ToUniversalTime().Ticks} | ConvertTo-Json))
    $until = [DateTime]::UtcNow.AddSeconds(30)
    do {
        if ($proc.HasExited) { throw "R53 服务已退出，详见 $runtime。" }
        if ((Get-LocalListener $Port) -eq $proc.Id) {
            try { if (Test-Ready) { Write-Output $serverUrl; return } } catch { if ([DateTime]::UtcNow -ge $until) { throw } }
        }
        Start-Sleep -Milliseconds 250
    } while ([DateTime]::UtcNow -lt $until)
    throw "R53 启动超时，详见 $runtime。"
} finally {
    if ($held) { $guard.ReleaseMutex() }
    $guard.Dispose()
}
