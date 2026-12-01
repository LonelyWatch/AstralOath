#requires -Version 7.4
# REVIEW DRAFT. Dot sourcing only declares functions; no service/DB action occurs here.
Set-StrictMode -Version Latest

function Get-R60Hash([string]$Path) {
    Assert-R60NoReparse $Path
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
}
function Read-R60Json([string]$Path) {
    Assert-R60NoReparse $Path
    Get-Content -LiteralPath $Path -Raw -ErrorAction Stop | ConvertFrom-Json -Depth 100
}
function Write-R60Json([string]$Path,$Value) {
    Assert-R60NoReparse $Path
    $temporary=$Path+'.'+[guid]::NewGuid().ToString('N')+'.new'
    Assert-R60NoReparse $temporary
    [IO.File]::WriteAllText($temporary,($Value | ConvertTo-Json -Depth 100),[Text.UTF8Encoding]::new($false))
    [IO.File]::Move($temporary,$Path,$true)
}
function Assert-R60NoReparse([string]$Path) {
    $cursor=[IO.Path]::GetFullPath($Path)
    while($cursor) {
        $lookupErrors=@()
        $item=Get-Item -LiteralPath $cursor -Force -ErrorAction SilentlyContinue -ErrorVariable lookupErrors
        foreach($failure in $lookupErrors){if($failure.CategoryInfo.Category -ne [Management.Automation.ErrorCategory]::ObjectNotFound){throw $failure}}
        if($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Reparse point/junction ancestor refused: $cursor"}
        $parent=[IO.Path]::GetDirectoryName($cursor)
        if($parent -ceq $cursor){break};$cursor=$parent
    }
}
function Join-R60Path([string]$Root,[string]$Relative) {
    if ($Relative -cnotmatch '^[A-Za-z0-9_.\u4e00-\u9fff][A-Za-z0-9_\u4e00-\u9fff./-]*$' -or
        $Relative.Split('/') -contains '..' -or $Relative.Split('/') -contains '.') {
        throw "Invalid package-relative path: $Relative"
    }
    $base=[IO.Path]::GetFullPath($Root).TrimEnd('\','/')+[IO.Path]::DirectorySeparatorChar
    $path=[IO.Path]::GetFullPath((Join-Path $Root $Relative))
    if (!$path.StartsWith($base,[StringComparison]::OrdinalIgnoreCase)) { throw 'Path escapes package.' }
    $path
}
function Assert-R60Artifacts([string]$Repository,[string]$Path) {
    $allowed=[IO.Path]::GetFullPath((Join-Path $Repository '.artifacts')).TrimEnd('\')+'\'
    $full=[IO.Path]::GetFullPath($Path)
    if (!$full.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase)) { throw 'Target must be inside the explicit repository .artifacts directory.' }
    Assert-R60NoReparse $full
    $full
}
function Get-R60Tree([string]$Root,[string[]]$Exclude=@()) {
    Assert-R60NoReparse $Root
    $base=Get-Item -LiteralPath $Root -ErrorAction Stop
    if (!$base.PSIsContainer -or ($base.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Expected an ordinary directory.' }
    $rows=[Collections.Generic.List[object]]::new()
    foreach ($item in Get-ChildItem -LiteralPath $Root -Recurse -Force -ErrorAction Stop) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link refused: $($item.FullName)" }
        if ($item.PSIsContainer) { continue }
        $relative=[IO.Path]::GetRelativePath($Root,$item.FullName).Replace('\','/')
        $skip=$false
        foreach ($prefix in $Exclude) { if ($relative -ceq $prefix -or ($prefix.EndsWith('/') -and $relative.StartsWith($prefix,[StringComparison]::Ordinal))) {$skip=$true;break} }
        if (!$skip) {$rows.Add([pscustomobject]@{path=$relative;size=$item.Length;sha256=Get-R60Hash $item.FullName})}
    }
    @($rows | Sort-Object path -CaseSensitive)
}
function Copy-R60Files([string]$Source,[string]$Destination,$Rows) {
    foreach ($row in $Rows) {
        $from=Join-R60Path $Source $row.path
        $to=Join-R60Path $Destination $row.path
        Assert-R60NoReparse $from;Assert-R60NoReparse $to
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        [IO.File]::Copy($from,$to,$false)
        if ((Get-Item -LiteralPath $to).Length -ne $row.size -or (Get-R60Hash $to) -cne $row.sha256) { throw "Copy changed bytes: $($row.path)" }
    }
}
function Get-R60NameHelper([string]$Repository) {
    $nameHelper=Join-Path $Repository 'Tools/Naming/NonCsRewrite.ps1'
    if (!(Test-Path -LiteralPath $nameHelper -PathType Leaf)) { throw 'Project naming helper is missing.' }
    # The caller must dot-source this file at its own script scope. Exporting only
    # Resolve-NamePath would lose its private helper functions and map state.
    $nameHelper
}
function Get-R60Trust([string]$Client) {
    $path=Join-Path $Client 'AstralOath_Data/resources.assets'
    Assert-R60NoReparse $path
    $bytes=[IO.File]::ReadAllBytes($path)
    $text=[Text.Encoding]::Latin1.GetString($bytes)
    $matches=[regex]::Matches($text,'\{[^{}\x00]{0,2048}"manifestUrl"[^{}\x00]{1,2048}\}')
    if ($matches.Count -ne 1) { throw 'Expected exactly one embedded signed-source configuration.' }
    $trust=$matches[0].Value | ConvertFrom-Json
    if ($trust.manifestUrl -cne 'http://127.0.0.1:5392/manifest.json' -or
        $trust.signatureUrl -cne 'http://127.0.0.1:5392/manifest.sig') { throw 'New player must embed the actual 5392 feed URLs.' }
    $trust
}
function Assert-R60Release([string]$Release,[string]$Client) {
    Assert-R60NoReparse $Release;Assert-R60NoReparse $Client
    $manifestPath=Join-Path $Release 'manifest.json'
    $signaturePath=Join-Path $Release 'manifest.sig'
    if ((Get-Item -LiteralPath $manifestPath).Length -gt 1048576) { throw 'Signed manifest is too large.' }
    $manifest=Read-R60Json $manifestPath
    if ($manifest.version -ne 60 -or $manifest.schemaVersion -ne 3 -or $manifest.protocolVersion -ne 1) { throw 'Expected content 60, schema 3, protocol 1.' }
    if (@($manifest.files).Count -lt 3 -or @($manifest.files).Count -gt 4096) { throw 'Invalid signed payload count.' }
    $trust=Get-R60Trust $Client
    $rsa=[Security.Cryptography.RSA]::Create()
    try {
        $key=[Security.Cryptography.RSAParameters]::new()
        $key.Modulus=[Convert]::FromBase64String($trust.modulus)
        $key.Exponent=[Convert]::FromBase64String($trust.exponent)
        $rsa.ImportParameters($key)
        if (!$rsa.VerifyData([IO.File]::ReadAllBytes($manifestPath),[IO.File]::ReadAllBytes($signaturePath),
            [Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)) { throw 'Release is not signed by the new player embedded key.' }
    } finally {$rsa.Dispose()}
    $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $manifest.files) {
        if ($row.path -cnotmatch '^yooasset/Foundation/[A-Za-z0-9_.-]+$' -or !$names.Add($row.path) -or
            $row.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $row.size -le 0) { throw 'Invalid, duplicate or empty signed entry.' }
        $file=Join-R60Path $Release $row.path
        if ((Get-Item -LiteralPath $file).Length -ne $row.size -or (Get-R60Hash $file) -cne $row.sha256) { throw "Signed payload mismatch: $($row.path)" }
    }
    foreach ($required in @('Foundation_foundation-60.bytes','Foundation_foundation-60.hash','Foundation.version')) {
        if (!$names.Contains('yooasset/Foundation/'+$required)) { throw "Signed YooAsset member missing: $required" }
    }
    if ([IO.File]::ReadAllText((Join-Path $Release 'yooasset/Foundation/Foundation.version')).Trim() -cne 'foundation-60') { throw 'YooAsset version differs.' }
    $manifest
}
function Assert-R60Package([string]$Trial,[string]$Repository) {
    Assert-R60NoReparse $Trial
    $pin=Read-R60Json (Join-Path $Trial 'local/trial-identity.json')
    if ($pin.formatVersion -ne 2 -or $pin.version -ne 60 -or $pin.appVersion -cne '0.1.29' -or
        $pin.baselineId -cnotmatch '^[0-9a-f]{32}$' -or $pin.buildId -cnotmatch '^[0-9a-f]{32}$' -or
        $pin.realmId -cne 'undying-memory' -or $pin.gameUrl -cne 'http://127.0.0.1:7852' -or
        $pin.feedUrl -cne 'http://127.0.0.1:5392') { throw 'Unexpected R60 identity.' }
    $actual=@(Get-R60Tree $Trial @('local/runtime/','local/trial-identity.json'))
    if ($actual.Count -ne @($pin.files).Count) { throw 'Unexpected package files.' }
    $expected=@{}; foreach($row in $pin.files) {if($expected.ContainsKey($row.path)){throw 'Duplicate inventory entry.'};$expected[$row.path]=$row}
    foreach($row in $actual) {if(!$expected.ContainsKey($row.path) -or $row.size -ne $expected[$row.path].size -or $row.sha256 -cne $expected[$row.path].sha256){throw "Package changed: $($row.path)"}}
    foreach($dependency in $pin.dependencies) {
        $file=if($dependency.path.StartsWith('Tools/')) {Resolve-NamePath -Path (Join-Path $Repository $dependency.path)} else {Join-R60Path $Repository $dependency.path}
        if((Get-R60Hash $file) -cne $dependency.sha256){throw "Workspace prerequisite changed: $($dependency.path)"}
    }
    $baseline=Read-R60Json (Join-Path $Trial 'client/player-baseline.json')
    if($baseline.baselineId -cne $pin.baselineId -or $baseline.appVersion -cne $pin.appVersion -or
       $baseline.platform -cne 'StandaloneWindows64' -or $baseline.architecture -cne 'x64' -or
       !$baseline.requiresDownloadedContent -or $baseline.contentVersion -ne 0){throw 'Player baseline mismatch.'}
    foreach($pair in @(@('AstralOath.Server.dll','backendSha256'),@('AstralOath.Shared.dll','sharedSha256'),@('AstralOath.Battle.dll','battleSha256'))) {
        $file=Join-Path $Trial ('backend/'+$pair[0])
        if((Get-R60Hash $file) -cne $pin.($pair[1]) -or [Reflection.AssemblyName]::GetAssemblyName($file).Name -cne [IO.Path]::GetFileNameWithoutExtension($pair[0])) {throw 'Backend DLL identity mismatch.'}
    }
    $null=Assert-R60Release (Join-Path $Trial 'release') (Join-Path $Trial 'client')
    $pin
}
function Test-R60Online([string]$Trial,$Pin,[string]$Repository) {
    $api=Get-UpgradeProcess 7852 $Trial; $feed=Get-UpgradeProcess 5392 $Trial
    if(!$api -or !$feed){throw 'Both pinned R60 services must be running.'}
    $health=Invoke-RestMethod "$($Pin.gameUrl)/health/ready" -NoProxy -MaximumRedirection 0 -TimeoutSec 4
    $version=Invoke-RestMethod "$($Pin.gameUrl)/api/entry/version" -NoProxy -MaximumRedirection 0 -TimeoutSec 4
    if($health.Trim() -cne 'Healthy' -or $version.realmId -cne $Pin.realmId -or $version.minimumAppVersion -cne $Pin.appVersion){throw 'R60 host readiness/realm/minimum app mismatch.'}
    foreach($pair in @(@('manifest.json',$Pin.manifestSha256),@('manifest.sig',$Pin.signatureSha256))) {
        $response=Invoke-WebRequest "$($Pin.feedUrl)/$($pair[0])" -NoProxy -MaximumRedirection 0 -TimeoutSec 4
        $actual=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($response.RawContentStream.ToArray())).ToLowerInvariant()
        if($actual -cne $pair[1]){throw '5392 is serving different signed bytes.'}
    }
    [pscustomobject]@{hostPid=$api.Id;feedPid=$feed.Id}
}
function Wait-R60Ready([Diagnostics.Process]$Process,[int]$Port,[scriptblock]$Check) {
    $end=[DateTime]::UtcNow.AddSeconds(30); $last=$null
    while([DateTime]::UtcNow -lt $end) {
        $Process.Refresh(); if($Process.HasExited){throw "Service $Port exited; inspect its local/runtime log."}
        if((Get-UpgradeListener $Port) -eq $Process.Id) {
            try {& $Check;return} catch {$last=$_}
        }
        Start-Sleep -Milliseconds 250
    }
    if($last){throw $last};throw "Timed out waiting for pinned service $Port."
}
function New-R60ProcessRecord($Process,[int]$Port,[string]$Executable,[string]$CommandPattern,[string]$LaunchHash='') {
    [pscustomobject]@{pid=$Process.Id;port=$Port;startUtcTicks=[string]$Process.StartTime.ToUniversalTime().Ticks;
        executable=[IO.Path]::GetFullPath($Executable);commandPattern=$CommandPattern;launchHash=$LaunchHash}
}
function Get-R60OwnedProcess($Record) {
    $lookupErrors=@()
    $found=@(Get-Process -Id ([int]$Record.pid) -ErrorAction SilentlyContinue -ErrorVariable lookupErrors)
    if(!$found.Count) {
        foreach($failure in $lookupErrors){if($failure.CategoryInfo.Category -ne [Management.Automation.ErrorCategory]::ObjectNotFound){throw $failure}}
        return $null
    }
    if($found.Count -ne 1){throw 'R60 process ownership lookup is ambiguous.'}
    $process=$found[0];$process.Refresh()
    if($process.HasExited){return $null}
    if($process.Id -ne $Record.pid -or [string]$process.StartTime.ToUniversalTime().Ticks -cne $Record.startUtcTicks -or
       !([IO.Path]::GetFullPath($process.Path).Equals($Record.executable,[StringComparison]::OrdinalIgnoreCase))){throw 'R60 process identity changed or PID was reused; refusing termination.'}
    $details=Get-CimInstance Win32_Process -Filter "ProcessId=$($Record.pid)" -ErrorAction Stop
    if(!$details -or $details.CommandLine -notmatch $Record.commandPattern){throw 'R60 process command identity changed; refusing termination.'}
    $process
}
function Stop-R60OwnedProcess($Record) {
    $process=Get-R60OwnedProcess $Record
    if($null -eq $process){return}
    $process.Kill()
    if(!$process.WaitForExit(12000)){throw 'Owned R60 child did not exit within 12 seconds.'}
}
function Get-R60ServiceSpecs([string]$Trial,$Pin,[string]$Repository) {
    [pscustomobject]@{port=7852;executable=(Join-Path $Repository '.tools/dotnet/dotnet.exe');
        commandPattern=('"?'+[regex]::Escape((Join-Path $Trial 'backend/AstralOath.Server.dll'))+'"?\s*$');launchHash=$Pin.backendSha256}
    [pscustomobject]@{port=5392;executable=(Join-Path $Repository '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe');
        commandPattern=('-I\s+-m\s+http\.server\s+5392\s+--bind\s+127\.0\.0\.1\s+--directory\s+"?'+[regex]::Escape((Join-Path $Trial 'release'))+'"?\s*$');launchHash=$Pin.manifestSha256}
}
function Get-R60ServiceRecords([string]$Trial,$Pin,[string]$Repository) {
    foreach($spec in Get-R60ServiceSpecs $Trial $Pin $Repository) {
        $process=Get-UpgradeProcess $spec.port $Trial
        if(!$process){throw 'Cannot capture a live activation service identity.'}
        $record=New-R60ProcessRecord $process $spec.port $spec.executable $spec.commandPattern $spec.launchHash
        $null=Get-R60OwnedProcess $record
        $record
    }
}
function Assert-R60RecordedServices([string]$Trial,$Pin,$Records,[string]$Repository) {
    if(@($Records).Count -ne 2){throw 'Private cutover state must record exactly two target processes.'}
    foreach($spec in Get-R60ServiceSpecs $Trial $Pin $Repository) {
        $roleRecords=@($Records|Where-Object port -EQ $spec.port)
        if($roleRecords.Count -ne 1){throw 'Private cutover state has duplicate or missing service roles.'}
        $record=$roleRecords[0]
        if([int]$record.pid -le 0 -or $record.startUtcTicks -cnotmatch '^[0-9]{15,19}$' -or
           !([IO.Path]::GetFullPath($record.executable).Equals([IO.Path]::GetFullPath($spec.executable),[StringComparison]::OrdinalIgnoreCase)) -or
           $record.commandPattern -cne $spec.commandPattern -or $record.launchHash -cne $spec.launchHash){throw 'Private target process identity does not match its launch contract.'}
        $listener=Get-UpgradeListener $spec.port
        if($listener -and $listener -ne $record.pid){throw 'An unknown process owns a target port; rollback refused before mutation.'}
        # No disk hash is re-read: the target package may be damaged. Identity is
        # the protected activation-time PID/ticks/exe/command and launch hash.
        $null=Get-R60OwnedProcess $record
    }
}
function Get-R60RollbackRecords([string]$Trial,$Pin,$ActivationRecords,[string]$Repository) {
    $path=Join-Path $Trial 'local/runtime/ServiceState.json'
    $records=@($ActivationRecords)
    if(Test-Path -LiteralPath $path -PathType Leaf) {
        $current=Read-R60Json $path
        if($current.formatVersion -ne 1 -or $current.version -ne 60 -or $current.appVersion -cne $Pin.appVersion -or
           $current.baselineId -cne $Pin.baselineId -or $current.buildId -cne $Pin.buildId -or
           $current.backendSha256 -cne $Pin.backendSha256 -or $current.manifestSha256 -cne $Pin.manifestSha256){throw 'Current runtime service receipt does not match the protected target identity.'}
        $records=@($current.processes)
    }
    Assert-R60RecordedServices $Trial $Pin $records $Repository
    $records
}
function Start-R60Services([string]$Trial,$Pin,[string]$Repository) {
    $runtime=Join-Path $Trial 'local/runtime';[void][IO.Directory]::CreateDirectory($runtime)
    $started=[Collections.Generic.List[object]]::new()
    try {
        $connection=[Data.Common.DbConnectionStringBuilder]::new()
        $connection.set_ConnectionString([IO.File]::ReadAllText((Join-Path $Repository '.artifacts/identity-social-followup/server/test-connection.txt')).Trim())
        if($connection['Server'] -cne '127.0.0.1' -or [int]$connection['Port'] -ne 3307 -or $connection['Database'] -cne 'astraloath_uid_20261128'){throw 'Existing player database target differs.'}
        # Only reopen the established engine/data directory. Never initialize/restore/stop MySQL here.
        . (Join-Path $Repository '.artifacts/windows-r38/server/Cutover.Common.ps1')
        . (Join-Path $Repository '.artifacts/windows-r38/server/Runtime.Common.ps1')
        $context=Get-R38RuntimeContext;$context.Output=$runtime
        $null=Ensure-R38RuntimeMySql $context -BootId ('r60-'+[guid]::NewGuid().ToString('N'))
        $api=Get-UpgradeListener 7852;$feed=Get-UpgradeListener 5392
        if($api){$null=Get-UpgradeProcess 7852 $Trial}
        if($feed){$null=Get-UpgradeProcess 5392 $Trial}
        if(!$api) {
            $dotnet=Join-Path $Repository '.tools/dotnet/dotnet.exe';$dll=Join-Path $Trial 'backend/AstralOath.Server.dll'
            $log=Join-Path $runtime ('host-'+[guid]::NewGuid().ToString('N'))
            $settings=@{ConnectionStrings__MySql=$connection.get_ConnectionString();Server__Port='7852';Server__BindAddress='127.0.0.1';Entry__MinimumAppVersion=$Pin.appVersion;
                ASPNETCORE_ENVIRONMENT='Development';DOTNET_ENVIRONMENT='Development';Logging__LogLevel__Default='Warning';DOTNET_ROOT=(Split-Path $dotnet)}
            # R60 is an unchanged-schema cutover. Main DB migrate is not invoked from this new launcher.
            $process=Start-Process -FilePath $dotnet -ArgumentList ('"'+$dll+'"') -WorkingDirectory (Split-Path $dll) -Environment $settings -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
            $record=New-R60ProcessRecord $process 7852 $dotnet ('"?'+[regex]::Escape($dll)+'"?\s*$') $Pin.backendSha256
            $started.Add($record)
            Write-R60Json (Join-Path $runtime 'isolated-host.json') @{pid=$process.Id;startUtcTicks=[string]$process.StartTime.ToUniversalTime().Ticks;sha256=$Pin.backendSha256.ToUpperInvariant()}
            Wait-R60Ready $process 7852 {
                $value=Invoke-RestMethod "$($Pin.gameUrl)/api/entry/version" -NoProxy -TimeoutSec 4
                if($value.realmId -cne $Pin.realmId -or $value.minimumAppVersion -cne $Pin.appVersion){throw 'Host mismatch.'}
            }
        }
        if(!$feed) {
            $python=Join-Path $Repository '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe'
            $log=Join-Path $runtime ('feed-'+[guid]::NewGuid().ToString('N'))
            $process=Start-Process -FilePath $python -ArgumentList @('-I','-m','http.server','5392','--bind','127.0.0.1','--directory',('"'+(Join-Path $Trial 'release')+'"')) -WindowStyle Hidden -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
            $pattern='-I\s+-m\s+http\.server\s+5392\s+--bind\s+127\.0\.0\.1\s+--directory\s+"?'+[regex]::Escape((Join-Path $Trial 'release'))+'"?\s*$'
            $record=New-R60ProcessRecord $process 5392 $python $pattern $Pin.manifestSha256
            $started.Add($record)
            Wait-R60Ready $process 5392 {$null=Test-R60Online $Trial $Pin $Repository}
        }
        $online=Test-R60Online $Trial $Pin $Repository
        $records=@(Get-R60ServiceRecords $Trial $Pin $Repository)
        Write-R60Json (Join-Path $runtime 'ServiceState.json') @{formatVersion=1;version=60;appVersion=$Pin.appVersion;
            baselineId=$Pin.baselineId;buildId=$Pin.buildId;backendSha256=$Pin.backendSha256;manifestSha256=$Pin.manifestSha256;processes=$records}
        $online
    } catch {
        $errors=[Collections.Generic.List[Exception]]::new();$errors.Add($_.Exception)
        for($i=$started.Count-1;$i -ge 0;$i--){try{Stop-R60OwnedProcess $started[$i]}catch{$errors.Add($_.Exception)}}
        throw [AggregateException]::new('R60 startup failed; owned service cleanup errors are retained.',$errors)
    }
}
