#requires -Version 7.4
[CmdletBinding()]param([string]$TrialRoot,[switch]$VerifyOnly)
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
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$source = Join-Path $repo '.artifacts/r59-verification/server-publish'
if (!$TrialRoot) { $TrialRoot = Join-Path $repo '.artifacts/windows-r59' }
$TrialRoot = [IO.Path]::GetFullPath($TrialRoot)
$dest = Join-Path $TrialRoot 'backend'
$previous = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $repo '.artifacts/windows-r58/local/trial-identity.json')) | ConvertFrom-Json
if ($previous.version -ne 58 -or $previous.appVersion -cne '0.1.28') { throw 'Unexpected R58 package identity.' }

# This is the framework-dependent Windows Release publish of Server/Host.
# PDBs may exist in a local publish. Neither staging nor the ZIP includes symbols.
$deliverable = @(
    'AstralOath.Server.exe','AstralOath.Server.dll','AstralOath.Server.deps.json',
    'AstralOath.Server.runtimeconfig.json','AstralOath.Server.staticwebassets.endpoints.json',
    'AstralOath.Battle.dll','AstralOath.Shared.dll','Google.Protobuf.dll',
    'Microsoft.Extensions.Hosting.WindowsServices.dll','MySqlConnector.dll',
    'System.ServiceProcess.ServiceController.dll','web.config','Inventory/training-equipment.json',
    'Summon/summon-banners.json','runtimes/win/lib/net10.0/System.ServiceProcess.ServiceController.dll'
)
$symbols = @('AstralOath.Server.pdb','AstralOath.Shared.pdb','AstralOath.Battle.pdb')
function Get-PublishHashes([string]$Root) {
    $dir = Get-Item -LiteralPath (Resolve-NamePath -Path $Root)
    if (!$dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected an ordinary publish directory: $Root" }
    $hashes = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($entry in Get-ChildItem -Force -Recurse -LiteralPath (Resolve-NamePath -Path $Root)) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link in publish directory: $($entry.Name)" }
        if ($entry.PSIsContainer) { continue }
        $path = [IO.Path]::GetRelativePath($Root,$entry.FullName).Replace('\','/')
        if ($path -cnotin $deliverable -and $path -cnotin $symbols) { throw "Unexpected file in R59 publish: $path" }
        $hashes.Add($path,(Get-FileHash -LiteralPath (Resolve-NamePath -Path $entry.FullName) -Algorithm SHA256).Hash)
    }
    foreach ($path in $deliverable) {
        if (!$hashes.ContainsKey($path)) { throw "Required R59 publish file missing: $path" }
    }
    return $hashes
}
$sourceHashes = Get-PublishHashes $source
if ($sourceHashes['AstralOath.Server.dll'] -ceq $previous.backendSha256) { throw 'R59 must use its new Release host, not the R58 binary.' }
function Confirm-Backend([string]$Directory) {
    $actual = Get-PublishHashes $Directory
    foreach ($path in $actual.Keys) {
        if (!$sourceHashes.ContainsKey($path) -or $actual[$path] -cne $sourceHashes[$path]) { throw "R59 file differs from the clean Release publish: $path" }
    }
}
if (Test-Path -LiteralPath (Resolve-NamePath -Path $dest)) {
    Confirm-Backend $dest
} else {
    if ($VerifyOnly) { throw "R59 backend directory does not exist: $dest" }
    $stage = [IO.Directory]::CreateDirectory((Resolve-NamePath -Path (Join-Path $TrialRoot ('backend-preparing-'+[guid]::NewGuid().ToString('N'))) -Write)).FullName
    try {
        foreach ($path in $deliverable) {
            $file = Join-Path $stage $path
            [IO.Directory]::CreateDirectory((Resolve-NamePath -Path ([IO.Path]::GetDirectoryName($file)) -Write)) | Out-Null
            [IO.File]::Copy((Resolve-NamePath -Path (Join-Path $source $path)),(Resolve-NamePath -Path $file -Write))
        }
        Confirm-Backend $stage
        [IO.Directory]::Move((Resolve-NamePath -Path $stage -Write -Entry),(Resolve-NamePath -Path $dest -Write -Entry))
    } finally {
        if ([IO.Directory]::Exists((Resolve-NamePath -Path $stage)) -and [IO.Path]::GetDirectoryName($stage) -ieq $TrialRoot -and
            [IO.Path]::GetFileName($stage) -cmatch '^backend-preparing-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath (Resolve-NamePath -Path $stage -Write -Entry) -Recurse -Force
        }
    }
}
Write-Output "R59 verified all $($deliverable.Count) distribution files against the clean Release publish."
