#Requires -Version 7.4
[CmdletBinding()]
param(
    [ValidateSet('Start','Stop','Restart','Status')][string]$Action='Start',
    [ValidateRange(1024,65535)][int]$Port=7729,
    [string]$CredentialFile,
    [switch]$RotatePassword
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. "$PSScriptRoot/ProjectEnvironment.ps1"
$null=Initialize-AstralProjectEnvironment -RepositoryRoot $repo
. "$PSScriptRoot/LocalPlay/MySqlProcessIdentity.ps1"
$dotnet=(Resolve-Path "$repo/.tools/dotnet/dotnet.exe").Path
$env:DOTNET_ROOT=Split-Path $dotnet
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$root=Join-Path $repo '.artifacts/Admin'
$private=Join-Path $root 'Private'
$passwordFile=Join-Path $private 'Access.txt'
$identity=Join-Path $root "Owner$Port.json"
$url="http://127.0.0.1:$Port"
function Assert-AdminPath([string]$Path) {
    for($item=[IO.Path]::GetFullPath($Path);$item;$item=[IO.Path]::GetDirectoryName($item)) {
        if((Test-Path -LiteralPath $item) -and ((Get-Item -Force -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint)){
            throw 'Unexpected linked local path.'
        }
    }
}
function Get-LocalListener([int]$Number) {
    $sockets=@(Get-NetTCPConnection -LocalPort $Number -State Listen -ErrorAction SilentlyContinue)
    if(!$sockets.Count){return 0}
    if($sockets.Count -ne 1 -or $sockets[0].LocalAddress -ne '127.0.0.1'){throw "Unexpected listener on $Number"}
    return $sockets[0].OwningProcess
}
function Test-AdminPage {
    $test=Invoke-RestMethod -Uri "$url/api/session" -NoProxy -MaximumRedirection 0 -TimeoutSec 5
    if($test.authenticated -ne $false){throw 'Admin authentication check failed.'}
    $response=Invoke-WebRequest -Uri $url -NoProxy -MaximumRedirection 0 -TimeoutSec 5
    if($response.StatusCode -ne 200 -or $response.Content -notmatch 'AstralOath'){throw 'Admin page not ready.'}
}
Assert-AdminPath $identity
Assert-AdminPath $passwordFile
if($RotatePassword -and $Action -ne 'Restart'){throw 'Use -Action Restart -RotatePassword.'}
$existing=Get-LocalListener $Port
if($existing){
    if(!(Test-Path -LiteralPath $identity)){throw "Port $Port is already occupied."}
    $saved=Get-Content -Raw -LiteralPath $identity | ConvertFrom-Json
    $info=Get-AstralMySqlProcessSnapshot $existing
    if($existing -ne $saved.process -or [string]$info.startTicks -cne $saved.ticks -or
       !$saved.dll.StartsWith("$root\",[StringComparison]::OrdinalIgnoreCase) -or
       (Get-FileHash -LiteralPath $saved.dll).Hash -cne $saved.hash){throw 'Unknown process. No changes made.'}
    Assert-AstralMySqlSnapshot $info $dotnet @($dotnet,$saved.dll)
    if($Action -in 'Stop','Restart'){
        $old=Get-Process -Id $existing
        if([string]$old.StartTime.ToUniversalTime().Ticks -cne $saved.ticks){throw 'Process changed.'}
        Stop-Process -InputObject $old
        if(!$old.WaitForExit(12000)){throw 'Admin service did not stop.'}
    }else{
        Test-AdminPage
        "Admin $url is running. Local credential file: $passwordFile"
        return
    }
}
if($Action -eq 'Stop'){return}
if($Action -eq 'Status'){throw 'Admin service is offline.'}

# Use only the existing verified local game host and its non-root application account.
& "$PSHOME/pwsh.exe" -NoLogo -NoProfile -NonInteractive -File "$PSScriptRoot/LocalPlay/EnsureServices.ps1"
if($LASTEXITCODE){throw 'The local game service is unavailable.'}
$starter=Get-Content "$repo/.artifacts/BattleCompat/ServiceStarter.json" -Raw|ConvertFrom-Json
$hostDir=Join-Path (Split-Path $starter.starterPath) 'Host'
$server=[IO.Path]::GetFullPath("$hostDir/Api/AstralOath.Server.dll")
Assert-AdminPath $server
if(!$server.StartsWith("$repo\.artifacts\",[StringComparison]::OrdinalIgnoreCase)){throw 'Expected local host.'}
$live=Get-Content "$hostDir/Runtime.json" -Raw|ConvertFrom-Json
$db=Get-Content "$hostDir/Database.json" -Raw|ConvertFrom-Json
if((Get-FileHash $server).Hash -ine $live.hostSha256 -or (Get-LocalListener 7880) -ne $live.apiPid -or
    $live.dbPort -ne $db.dbPort -or $live.dbPid -ne $db.dbPid -or (Get-LocalListener $db.dbPort) -ne $db.dbPid -or
    $db.schema -cnotmatch '^[a-zA-Z0-9_]+$'){throw 'The local host or database does not match its descriptor.'}
if(!$CredentialFile){
    # 独立开发实例的应用账号与启动描述同目录，旧实例保留原入口。
    $localAccount=Join-Path (Split-Path $starter.starterPath) 'Private/localapp.xml'
    $CredentialFile=if(Test-Path -LiteralPath $localAccount){$localAccount}else{Join-Path $repo '.artifacts/Dec15Fix/Local/Private/localapp.xml'}
}
Assert-AdminPath $CredentialFile
$account=Import-Clixml -LiteralPath $CredentialFile
if($account.UserName -cne 'localapp'){throw 'Expected local application account.'}
$null=New-Item -Path $private -ItemType Directory -Force
$user=[Security.Principal.WindowsIdentity]::GetCurrent().User
$acl=[Security.AccessControl.DirectorySecurity]::new()
$acl.SetOwner($user)
$acl.SetAccessRuleProtection($true,$false)
$acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($user,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
Set-Acl -LiteralPath $private -AclObject $acl
if($RotatePassword -or !(Test-Path -LiteralPath $passwordFile)){
    [IO.File]::WriteAllText($passwordFile,[Security.Cryptography.RandomNumberGenerator]::GetHexString(32))
}
$build=Join-Path $root ('Run'+[Guid]::NewGuid().ToString('N').Substring(0,10))
$project=Join-Path $repo 'Server/Admin/AstralOath.Admin.csproj'
& $dotnet restore $project --locked-mode
if($LASTEXITCODE){throw 'Admin restore failed.'}
& $dotnet publish $project -c Release --no-restore -o $build
if($LASTEXITCODE){throw 'Admin publish failed.'}
$dll=Join-Path $build 'AstralOath.Admin.dll'
$connection=[Data.Common.DbConnectionStringBuilder]::new()
$connection.set_Item('Server','127.0.0.1')
$connection.set_Item('Port',$db.dbPort)
$connection.set_Item('Database',$db.schema)
$connection.set_Item('User ID',$account.UserName)
$connection.set_Item('Password',$account.GetNetworkCredential().Password)
$settings=@{ASTRAL_ADMIN_DB=$connection.ConnectionString;ASTRAL_ADMIN_PORT=[string]$Port;
    ASTRAL_ADMIN_SERVER_DLL=$server;ASTRAL_ADMIN_PRIVATE=$private;ASTRAL_ADMIN_DOTNET=$dotnet}
try{
    $process=Start-Process -WindowStyle Hidden -FilePath $dotnet -WorkingDirectory $build -ArgumentList @("`"$dll`"") `
        -Environment $settings -PassThru -RedirectStandardOutput "$build/Host.log" -RedirectStandardError "$build/Error.log"
}finally{
    $settings.Clear()
    $connection.Clear()
    $account=$null
}
for($attempt=0;$attempt -lt 50;$attempt++){
    if($process.HasExited){throw "Admin exited. See $build/Error.log"}
    if((Get-LocalListener $Port) -eq $process.Id){break}
    Start-Sleep -Milliseconds 200
}
if((Get-LocalListener $Port) -ne $process.Id){throw 'Admin startup timed out.'}
@{process=$process.Id;ticks=[string]$process.StartTime.ToUniversalTime().Ticks;dll=$dll;hash=(Get-FileHash $dll).Hash} |
    ConvertTo-Json | Set-Content -LiteralPath $identity -Encoding utf8NoBOM
Test-AdminPage
"Admin $url ready. Local credential file: $passwordFile"
