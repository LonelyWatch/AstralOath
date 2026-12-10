#requires -Version 5.1
[CmdletBinding()]
param([string]$ArchivePath, [uri]$Proxy)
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
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$localTools = [IO.Path]::GetFullPath((Join-Path $repo '.tools'))
$destination = [IO.Path]::GetFullPath((Join-Path $localTools 'powershell'))
$executable = Join-Path $destination 'pwsh.exe'
$lock = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'dependencies.lock.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
$entries = @($lock.dependencies | Where-Object name -eq 'powershell')
if ($entries.Count -ne 1) { throw 'PowerShell dependency lock entry missing or duplicated.' }
$pinned = $entries[0]
if ($pinned.sha256 -notmatch '\A[0-9a-fA-F]{64}\z' -or
    $pinned.version -notmatch '\A7\.\d+\.\d+\z' -or
    [IO.Path]::GetFileName($pinned.file) -ne $pinned.file) {
    throw 'Invalid PowerShell dependency lock entry.'
}

function Assert-PowerShellVersion([string]$Path) {
    $actual = & (Resolve-NamePath -Path $Path -Executable) -NoLogo -NoProfile -NonInteractive -Command '$PSVersionTable.PSVersion.ToString()'
    if ($LASTEXITCODE -ne 0 -or $actual -ne $pinned.version) {
        throw "Expected PowerShell $($pinned.version), found '$actual' at '$Path'. Existing files were retained; inspect them before reinstalling."
    }
}

[void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path $localTools -Write))
if ((Get-Item -LiteralPath (Resolve-NamePath -Path $localTools) -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Expected a regular .tools directory.'
}
if (Test-Path -LiteralPath (Resolve-NamePath -Path $destination)) {
    $existing = Get-Item -LiteralPath (Resolve-NamePath -Path $destination) -Force
    if (-not $existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        -not (Test-Path -LiteralPath (Resolve-NamePath -Path $executable) -PathType Leaf)) {
        throw "Incomplete or invalid PowerShell installation at '$destination'. Existing files were retained; inspect them before reinstalling."
    }
    Assert-PowerShellVersion $executable
    Write-Output $executable
    return
}

if ($ArchivePath) {
    $archive = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $ArchivePath)).Path
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $archive) -PathType Leaf)) { throw 'PowerShell archive must be a file.' }
} else {
    $downloads = Join-Path $localTools 'downloads'
    [void][IO.Directory]::CreateDirectory((Resolve-NamePath -Path $downloads -Write))
    if ((Get-Item -LiteralPath (Resolve-NamePath -Path $downloads) -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Expected a regular .tools/downloads directory.'
    }
    $archive = Join-Path $downloads $pinned.file
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $archive))) {
        $partial = "$archive.$([Guid]::NewGuid().ToString('N')).part"
        $request = @{ Uri = $pinned.url; OutFile = $partial; UseBasicParsing = $true; TimeoutSec = 300 }
        if ($Proxy) { $request.Proxy = $Proxy }
        $previousProtocol = [Net.ServicePointManager]::SecurityProtocol
        try {
            [Net.ServicePointManager]::SecurityProtocol = $previousProtocol -bor [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest @request
        } finally {
            [Net.ServicePointManager]::SecurityProtocol = $previousProtocol
        }
        if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $partial) -Algorithm SHA256).Hash -ne $pinned.sha256) {
            throw "PowerShell download checksum mismatch. Download retained at '$partial'."
        }
        Move-Item -LiteralPath (Resolve-NamePath -Path $partial -Write -Entry) -Destination (Resolve-NamePath -Path $archive -Write -Entry)
    }
}
if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $archive) -Algorithm SHA256).Hash -ne $pinned.sha256) {
    throw "PowerShell archive checksum mismatch: '$archive'."
}

$staging = [IO.Path]::GetFullPath((Join-Path $localTools ('powershell-install-' + [Guid]::NewGuid().ToString('N'))))
$attempt = 0
try {
    Expand-Archive -LiteralPath $archive -DestinationPath $staging
    $candidate = Join-Path $staging 'pwsh.exe'
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $candidate) -PathType Leaf)) { throw 'PowerShell archive does not contain pwsh.exe.' }
    Assert-PowerShellVersion $candidate
    # A Windows handle can briefly deny a rename even after the version probe returns.
    $maxAttempts = 6
    for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
        if ([IO.Path]::GetDirectoryName($staging) -ne $localTools -or
            [IO.Path]::GetDirectoryName($destination) -ne $localTools -or
            (Get-Item -LiteralPath (Resolve-NamePath -Path $staging) -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Unexpected PowerShell installation path.'
        }
        if (Test-Path -LiteralPath (Resolve-NamePath -Path $destination)) { throw "PowerShell installation target already exists: '$destination'." }
        $sourcePath = Resolve-NamePath -Path $staging -Write -Entry
        $targetPath = Resolve-NamePath -Path $destination -Write -Entry
        try {
            [IO.Directory]::Move($sourcePath, $targetPath)
            break
        } catch [IO.IOException], [UnauthorizedAccessException] {
            $cause = $_.Exception.GetBaseException()
            # ERROR_ACCESS_DENIED, ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
            if ($attempt -eq $maxAttempts -or $cause.HResult -notin 0x80070005,0x80070020,0x80070021) { throw }
            Start-Sleep -Milliseconds (100 * $attempt)
        }
    }
} catch {
    $cause = $_.Exception.GetBaseException()
    $message = "PowerShell installation failed; staging files were retained at '{0}'. Publication attempt {1}. {2} (HRESULT 0x{3:X8}): {4}" -f $staging, $attempt, $cause.GetType().Name, $cause.HResult, $cause.Message
    throw [InvalidOperationException]::new($message, $_.Exception)
}
Write-Output $executable
