[CmdletBinding()]
param([uri]$Proxy, [string]$ArchiveDirectory)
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
$lock = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'dependencies.lock.json')) -Raw | ConvertFrom-Json
$downloads = Join-Path $repo '.tools/downloads'
New-Item -ItemType Directory -Force (Resolve-NamePath -Path $downloads -Write) | Out-Null
$stage = Join-Path $repo ('.tools/hybridclr/source-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force (Resolve-NamePath -Path $stage -Write) | Out-Null
foreach ($name in @('HybridCLR-runtime','HybridCLR-il2cpp')) {
    $entries = @($lock.dependencies | Where-Object name -eq $name)
    if ($entries.Count -ne 1) { throw "Dependency lock entry missing or duplicated: $name" }
    $entry = $entries[0]
    $archive = Join-Path $downloads $entry.file
    if ($ArchiveDirectory -and (Test-Path -LiteralPath (Resolve-NamePath -Path (Join-Path $ArchiveDirectory $entry.file)))) {
        $archive = Join-Path $ArchiveDirectory $entry.file
    }
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $archive))) {
        $partial = "$archive.part-$([Guid]::NewGuid().ToString('N'))"
        $request = @{ Uri = $entry.url; OutFile = $partial }
        if ($Proxy) { $request.Proxy = $Proxy }
        Invoke-WebRequest @request
        if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $partial) -Algorithm SHA256).Hash -ine $entry.sha256) {
            throw "Download checksum mismatch: $name"
        }
        Move-Item -LiteralPath (Resolve-NamePath -Path $partial -Write -Entry) -Destination (Resolve-NamePath -Path $archive -Write -Entry)
    }
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $archive) -Algorithm SHA256).Hash -ine $entry.sha256) {
        throw "Cached archive checksum mismatch: $name"
    }
    Expand-Archive -LiteralPath $archive -DestinationPath $stage
}
$runtime = @($lock.dependencies | Where-Object name -eq 'HybridCLR-runtime')[0]
$il2cpp = @($lock.dependencies | Where-Object name -eq 'HybridCLR-il2cpp')[0]
$source = Join-Path $stage ("hybridclr-$($runtime.commit)/hybridclr")
$destination = Join-Path $stage ("il2cpp_plus-$($il2cpp.commit)/libil2cpp")
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $source) -PathType Container) -or
    -not (Test-Path -LiteralPath (Resolve-NamePath -Path $destination) -PathType Container)) { throw 'Unexpected official source archive layout.' }
Copy-Item -LiteralPath (Resolve-NamePath -Path $source) -Destination (Resolve-NamePath -Path (Join-Path $destination 'hybridclr') -Write) -Recurse
# The only output is the source directory consumed by InstallerController.InstallFromLocal.
# Installation is project-local and is performed by Tools or Invoke-Unity.
Write-Output ([IO.Path]::GetFullPath($destination))
