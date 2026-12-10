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
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$initializer = Join-Path $repository 'Tools/ProjectEnvironment.ps1'
if (-not [IO.File]::Exists((Resolve-NamePath -Path $initializer))) {
    throw 'ProjectEnvironment.ps1 is missing. Build tools have no common cache initializer.'
}
. (Resolve-NamePath -Path $initializer -Executable)

$managed = @(
    'TEMP', 'TMP', 'TMPDIR', 'UPM_CACHE_ROOT', 'NUGET_HTTP_CACHE_PATH', 'NUGET_PACKAGES', 'DOTNET_CLI_HOME',
    'GRADLE_USER_HOME', 'PIP_CACHE_DIR', 'PYTHONPYCACHEPREFIX', 'UNITY_MCP_LOG_DIR',
    'UV_CACHE_DIR', 'npm_config_cache'
)
$before = @{}
foreach ($name in $managed) {
    $before[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}

function Assert-Equal($Actual, $Expected, [string]$Context) {
    if ($Actual -cne $Expected) {
        throw "$Context. Expected '$Expected', got '$Actual'."
    }
}

$fixture = Join-Path $repository '.artifacts/project-environment-test'
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path $fixture -Write)) | Out-Null
try {
    foreach ($name in $managed) {
        [Environment]::SetEnvironmentVariable($name, $null, 'Process')
    }
    $custom = Join-Path $fixture ('cache with spaces-' + [Guid]::NewGuid().ToString('N'))
    $env:GRADLE_USER_HOME = $custom
    $env:PIP_CACHE_DIR = 'relative-pip-cache'
    $env:DOTNET_CLI_HOME = Join-Path $fixture 'caller-dotnet'
    $env:NUGET_PACKAGES = Join-Path $fixture 'caller-nuget'
    $dotnet = $env:DOTNET_CLI_HOME
    $packages = $env:NUGET_PACKAGES

    $result = Initialize-AstralProjectEnvironment -RepositoryRoot $fixture
    $tempPath = Join-Path $fixture '.artifacts/temp'
    Assert-Equal $result.TEMP $tempPath 'Temporary output follows the repository'
    Assert-Equal $env:TMP $tempPath 'TMP is initialized in process scope'
    Assert-Equal $env:TMPDIR $tempPath 'TMPDIR is initialized in process scope'
    Assert-Equal $env:GRADLE_USER_HOME $custom 'An absolute custom cache path is preserved'
    if (-not [IO.Directory]::Exists((Resolve-NamePath -Path $custom))) {
        throw 'The new custom cache directory was not created.'
    }
    Assert-Equal $env:DOTNET_CLI_HOME $dotnet 'The caller owns DOTNET_CLI_HOME'
    Assert-Equal $env:NUGET_PACKAGES $packages 'The caller owns NUGET_PACKAGES'
    Assert-Equal ($result.PSObject.Properties.Name -join ',') ($managed -join ',') 'Output contains only managed cache locations'
    foreach ($name in $managed | Where-Object { $_ -notin 'GRADLE_USER_HOME', 'DOTNET_CLI_HOME', 'NUGET_PACKAGES' }) {
        $path = $result.$name
        Assert-Equal $path ([Environment]::GetEnvironmentVariable($name, 'Process')) "Process variable $name matches the result"
        if (-not [IO.Directory]::Exists((Resolve-NamePath -Path $path))) {
            throw "Default $name was not created in the repository."
        }
        if (-not $path.StartsWith($fixture + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Default $name escaped the repository."
        }
    }

    $again = Initialize-AstralProjectEnvironment -RepositoryRoot $fixture
    Assert-Equal ($again | ConvertTo-Json -Compress) ($result | ConvertTo-Json -Compress) 'Repeated initialization is stable'

    if ([IO.Path]::DirectorySeparatorChar -eq '\') {
        $systemRoot = [IO.Path]::GetPathRoot([Environment]::SystemDirectory)
        if ($systemRoot -ine [IO.Path]::GetPathRoot($fixture)) {
            $env:TEMP = $systemRoot.ToLowerInvariant() + 'Windows\Temp'
            $env:NUGET_PACKAGES = $systemRoot + 'SharedPackages'
            $env:DOTNET_CLI_HOME = $systemRoot + 'SharedDotnet'
            $warnings = @()
            $redirected = Initialize-AstralProjectEnvironment -RepositoryRoot $fixture -WarningVariable warnings -WarningAction SilentlyContinue
            $warningText = $warnings -join [Environment]::NewLine
            Assert-Equal $redirected.TEMP $tempPath 'Windows system-drive overrides are redirected'
            Assert-Equal $redirected.NUGET_PACKAGES (Join-Path $fixture '.tools/nuget') 'Direct restores cannot use system-drive packages'
            Assert-Equal $redirected.DOTNET_CLI_HOME (Join-Path $fixture '.artifacts/dotnet') 'The .NET CLI home is redirected from the system drive'
            if ($warningText -notmatch 'TEMP' -or $warningText -match 'Windows[\\/]Temp') {
                throw 'The redirect reports the variable and new location only.'
            }

            $linkPath = Join-Path $fixture ('system-drive-link-' + [Guid]::NewGuid().ToString('N'))
            New-Item -ItemType Junction -Path (Resolve-NamePath -Path $linkPath -Write) -Target $systemRoot | Out-Null
            try {
                $env:TMP = Join-Path $linkPath 'Windows\Temp'
                $redirected = Initialize-AstralProjectEnvironment -RepositoryRoot $fixture -WarningAction SilentlyContinue
                Assert-Equal $redirected.TMP $tempPath 'Windows junctions cannot route cache output to the system drive'
            }
            finally {
                [IO.Directory]::Delete((Resolve-NamePath -Path $linkPath -Write -Entry))
            }
        }
    }
}
finally {
    foreach ($name in $managed) {
        [Environment]::SetEnvironmentVariable($name, $before[$name], 'Process')
    }
}
Write-Output 'Project cache environment tests passed.'

# Exercise the installer entry point with a tiny checksummed archive. The fixture
# resolver directs the version probe to the running host and controls a real NTFS
# handle on the candidate file at the instant a staging rename is attempted.
if ([IO.Path]::DirectorySeparatorChar -eq '\') {
    $installFixture = Join-Path $fixture ('Install-' + [Guid]::NewGuid().ToString('N'))
    $fixtureTools = Join-Path $installFixture 'Tools'
    $fixtureNaming = Join-Path $fixtureTools 'Naming'
    [void][IO.Directory]::CreateDirectory($fixtureNaming)
    try {
        $installer = Join-Path $fixtureTools 'SetupPowerShell.ps1'
        Copy-Item -LiteralPath (Join-Path $repository 'Tools/SetupPowerShell.ps1') -Destination $installer
        $resolver = @'
function Resolve-NamePath($Path, [switch]$Write, [switch]$Entry, [switch]$Executable) {
    if ($Executable -and [IO.Path]::GetFileName($Path) -eq 'pwsh.exe') { return (Join-Path $PSHOME 'pwsh.exe') }
    if ($Write -and $Entry -and [IO.Path]::GetFileName($Path) -like 'powershell-install-*') {
        $installCase.attempts++
        $installCase.staging = $Path
        if ($installCase.mode -eq 'occupied') {
            [void][IO.Directory]::CreateDirectory($installCase.target)
            [IO.File]::WriteAllText((Join-Path $installCase.target 'Other.txt'), 'another installation')
        } elseif ($installCase.mode -ne 'unlocked' -and $installCase.attempts -eq 1) {
            $installCase.handle = [IO.File]::OpenRead((Join-Path $Path 'pwsh.exe'))
        } elseif ($installCase.mode -eq 'released') {
            $installCase.handle.Dispose()
        }
    }
    return $Path
}
'@
        [IO.File]::WriteAllText((Join-Path $fixtureNaming 'NonCsRewrite.ps1'), $resolver)
        $payload = Join-Path $installFixture 'pwsh.exe'
        $archive = Join-Path $installFixture 'Fixture.zip'
        [IO.File]::WriteAllText($payload, 'fixture payload')
        Compress-Archive -LiteralPath $payload -DestinationPath $archive
        $lockEntry = @{name='powershell'; version=$PSVersionTable.PSVersion.ToString(); file='Fixture.zip'; sha256=(Get-FileHash -LiteralPath $archive).Hash}
        [IO.File]::WriteAllText((Join-Path $fixtureTools 'dependencies.lock.json'), (@{dependencies=@($lockEntry)} | ConvertTo-Json))
        $destination = Join-Path $installFixture '.tools/powershell'
        foreach ($mode in 'released','held','unlocked','occupied') {
            $installCase = @{mode=$mode; attempts=0; handle=$null; staging=$null; target=$destination}
            $failure = $null
            try { $null = & $installer -ArchivePath $archive } catch { $failure = $_ }
            finally { if ($installCase.handle) { $installCase.handle.Dispose() } }
            if ($mode -in 'released','unlocked') {
                if ($failure) { throw $failure }
                $expectedAttempts = if ($mode -eq 'released') { 2 } else { 1 }
                Assert-Equal $installCase.attempts $expectedAttempts 'Only a blocked publication retries'
                Assert-Equal ([IO.File]::ReadAllText((Join-Path $destination 'pwsh.exe'))) 'fixture payload' 'Published payload is intact'
                Assert-Equal ([IO.Directory]::Exists($installCase.staging)) $false 'Publication moved the original staging directory'
                [IO.File]::Delete((Join-Path $destination 'pwsh.exe'))
                [IO.Directory]::Delete($destination)
            } elseif ($mode -eq 'held') {
                if (!$failure -or $installCase.attempts -lt 2 -or $installCase.attempts -gt 10) { throw 'A persistent Windows lease must stop after bounded retries.' }
                if ($failure.Exception.GetBaseException().HResult -notin 0x80070005,0x80070020,0x80070021) { throw 'Permanent failure lost the original Windows error.' }
                $diagnostic = $failure.Exception.Message
                $expectedCode = '0x{0:X8}' -f $failure.Exception.GetBaseException().HResult
                if (!$diagnostic.Contains($installCase.staging) -or !$diagnostic.Contains("Publication attempt $($installCase.attempts).") -or !$diagnostic.Contains($expectedCode)) { throw 'Permanent failure lost its publication diagnostics.' }
                Assert-Equal ([IO.Directory]::Exists($destination)) $false 'A permanent failure does not publish partial output'
                Assert-Equal ([IO.File]::ReadAllText((Join-Path $installCase.staging 'pwsh.exe'))) 'fixture payload' 'The failed candidate remains intact'
            } else {
                if (!$failure) { throw 'Publication must reject a target created by another installer.' }
                Assert-Equal $installCase.attempts 1 'An existing target is not a transient lease'
                Assert-Equal ([IO.File]::ReadAllText((Join-Path $destination 'Other.txt'))) 'another installation' 'Existing target survives'
                Assert-Equal ([IO.File]::Exists((Join-Path $destination 'pwsh.exe'))) $false 'The installer never merges into an existing target'
            }
            Write-Output "PowerShell installer $mode handle case passed ($($installCase.attempts) publication attempts)."
        }
    } finally {
        $entry = Get-Item -LiteralPath $installFixture
        if ($entry.Parent.FullName -ne $fixture -or $entry.Name -notmatch '^Install-[0-9a-f]{32}$' -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected installer fixture path.' }
        Remove-Item -LiteralPath $entry.FullName -Recurse -Force
    }
}
