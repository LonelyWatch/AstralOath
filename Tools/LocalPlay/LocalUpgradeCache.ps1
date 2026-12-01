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
function Save-R53ClientState([ValidateSet(53,54,55,56,57,58)][int]$Version = 53) {
    foreach ($file in @('active-release','code-boot.state')) {
        $path=Join-Path $nativeStore $file
        $prior=Join-Path $upgradePrivate "$file.r$Version"
        if (!$path -or !(Test-Path -LiteralPath (Resolve-NamePath -Path $path))) {throw 'Expected desktop cache.'}
        if (Test-Path -LiteralPath (Resolve-NamePath -Path $prior)) {
            if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $prior)).Hash -cne (Get-FileHash -LiteralPath (Resolve-NamePath -Path $path)).Hash) {throw 'Saved desktop cache state no longer matches the source release.'}
        } else {[IO.File]::Copy((Resolve-NamePath -Path $path),(Resolve-NamePath -Path $prior -Write))}
    }
    if ((Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $nativeStore 'active-release')) -TotalCount 1) -cne [string]$Version) {throw 'Unexpected release active in native store.'}
}

function Test-SignedNativeCache([string]$Release,$Pin) {
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $Release 'manifest.json'))).Hash -cne $Pin.manifestSha256 -or
        (Get-FileHash -LiteralPath (Resolve-NamePath -Path (Join-Path $Release 'manifest.sig'))).Hash -cne $Pin.signatureSha256) {throw 'Native signed files no longer match the archive.'}
    $manifest=Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $Release 'manifest.json')) | ConvertFrom-Json
    if ($manifest.version -ne $Pin.version) {throw 'Native manifest version differs from the archive.'}
    foreach ($item in $manifest.files) {
        if ($item.path -cnotmatch '^yooasset/Foundation/[a-zA-Z0-9_.-]+$') {throw 'Unexpected signed filename.'}
        $file=Get-Item -LiteralPath (Resolve-NamePath -Path (Join-Path $Release "files/$($item.path)"))
        if ($file.Length -ne $item.size -or (Get-FileHash -LiteralPath (Resolve-NamePath -Path $file.FullName)).Hash -ine $item.sha256) {throw 'Native cache no longer matches its signed manifest.'}
    }
    $manifest.files.Count
}

function Restore-R53ClientState($Pin) {
    $version=[int]$Pin.version
    if ($version -notin @(53,54,55,56,57,58)) {throw "Unsupported rollback version."}
    $leases=[Collections.Generic.List[IO.FileStream]]::new()
    try {
        foreach ($file in @('code-boot.state.startup.lock','install.lock','code-boot.state.lock')) {
            $leases.Add([IO.File]::Open((Join-Path $nativeStore $file),'Open','ReadWrite','None'))
        }
        $pointer=@(Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $nativeStore 'active-release')))
        if ($pointer[0] -ceq [string]$version) { return }
        if ($pointer.Count -ne 2 -or $pointer[0] -cne [string]($version+1) -or $pointer[1] -cne [string]$version) {throw 'Unexpected native cache lineage; refusing rollback.'}
        $release=Join-Path $nativeStore "releases/$version"
        $null=Test-SignedNativeCache $release $Pin
        foreach ($file in @('code-boot.state','active-release')) {
            Set-UpgradeEntry (Join-Path $upgradePrivate "$file.r$Version") (Join-Path $nativeStore $file)
        }
    } finally { foreach ($lease in $leases) {$lease.Dispose()} }
}
