function Save-R53ClientState([ValidateSet(53,54)][int]$Version = 53) {
    foreach ($file in @('active-release','code-boot.state')) {
        $path=Join-Path $nativeStore $file
        $prior=Join-Path $upgradePrivate "$file.r$Version"
        if (!$path -or !(Test-Path -LiteralPath $path)) {throw 'Expected desktop cache.'}
        if (Test-Path -LiteralPath $prior) {
            if ((Get-FileHash -LiteralPath $prior).Hash -cne (Get-FileHash -LiteralPath $path).Hash) {throw 'Saved desktop cache state no longer matches the source release.'}
        } else {[IO.File]::Copy($path,$prior)}
    }
    if ((Get-Content -LiteralPath (Join-Path $nativeStore 'active-release') -TotalCount 1) -cne [string]$Version) {throw 'Unexpected release active in native store.'}
}

function Restore-R53ClientState($Pin) {
    $version=[int]$Pin.version
    if ($version -notin @(53,54)) {throw "Unsupported rollback version."}
    $leases=[Collections.Generic.List[IO.FileStream]]::new()
    try {
        foreach ($file in @('code-boot.state.startup.lock','install.lock','code-boot.state.lock')) {
            $leases.Add([IO.File]::Open((Join-Path $nativeStore $file),'Open','ReadWrite','None'))
        }
        $pointer=@(Get-Content -LiteralPath (Join-Path $nativeStore 'active-release'))
        if ($pointer[0] -ceq [string]$version) { return }
        if ($pointer.Count -ne 2 -or $pointer[0] -cne [string]($version+1) -or $pointer[1] -cne [string]$version) {throw 'Unexpected native cache lineage; refusing rollback.'}
        $release=Join-Path $nativeStore "releases/$version"
        if ((Get-FileHash -LiteralPath (Join-Path $release 'manifest.json')).Hash -cne $Pin.manifestSha256 -or
            (Get-FileHash -LiteralPath (Join-Path $release 'manifest.sig')).Hash -cne $Pin.signatureSha256) {throw 'Source native signed files no longer match the archive.'}
        $manifest=Get-Content -Raw -LiteralPath (Join-Path $release 'manifest.json') | ConvertFrom-Json
        foreach ($item in $manifest.files) {
            if ($item.path -cnotmatch '^yooasset/Foundation/[a-zA-Z0-9_.-]+$') {throw 'Unexpected signed filename.'}
            $file=Get-Item -LiteralPath (Join-Path $release "files/$($item.path)")
            if ($file.Length -ne $item.size -or (Get-FileHash -LiteralPath $file.FullName).Hash -ine $item.sha256) {throw 'Source native cache no longer matches its signed manifest.'}
        }
        foreach ($file in @('code-boot.state','active-release')) {
            Set-UpgradeEntry (Join-Path $upgradePrivate "$file.r$Version") (Join-Path $nativeStore $file)
        }
    } finally { foreach ($lease in $leases) {$lease.Dispose()} }
}
