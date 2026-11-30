#requires -Version 7.4
[CmdletBinding()]param([string]$TrialRoot)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$previous = Join-Path $repo '.artifacts/windows-r57'
if (!$TrialRoot) { $TrialRoot = Join-Path $repo '.artifacts/windows-r58' }
$destination = Join-Path $TrialRoot 'backend'
$pin = Get-Content -Raw -LiteralPath (Join-Path $previous 'local/trial-identity.json') | ConvertFrom-Json
if ($pin.version -ne 57 -or $pin.appVersion -cne '0.1.28') { throw 'Unexpected R57 backend source.' }
$zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $previous 'AstralOath-R57-Windows.zip'))
try {
    $entries = @($zip.Entries | Where-Object { $_.FullName.StartsWith('backend/',[StringComparison]::Ordinal) })
    if (!$entries.Count) { throw 'The R57 archive has no backend.' }
    $path = $destination
    $stage = $null
    if (!(Test-Path -LiteralPath $destination)) {
        $stage = $path = Join-Path $TrialRoot ('backend-preparing-' + [guid]::NewGuid().ToString('N'))
    }
    foreach ($entry in $entries) {
        $relative = $entry.FullName.Substring('backend/'.Length)
        if ($relative -cnotmatch '^[a-zA-Z0-9_-][a-zA-Z0-9_.-]*(/[a-zA-Z0-9_-][a-zA-Z0-9_.-]*)*$') { throw 'Unexpected backend archive path.' }
        $file = Join-Path $path $relative
        if ($stage) {
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file)) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$file)
        }
        $stream = $entry.Open()
        try { $expected = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ((Get-FileHash -LiteralPath $file).Hash -cne $expected) { throw "R58 backend file differs from the R57 archive: $relative." }
    }
    if (@(Get-ChildItem -LiteralPath $path -File -Recurse).Count -ne $entries.Count) { throw 'Additional files found in the R58 backend.' }
    foreach ($item in @{'AstralOath.Server.dll'=$pin.backendSha256;'AstralOath.Battle.dll'=$pin.battleSha256}.GetEnumerator()) {
        if ((Get-FileHash -LiteralPath (Join-Path $path $item.Key)).Hash -cne $item.Value) { throw "R57 backend pin differs: $($item.Key)." }
    }
    if ($stage) { [IO.Directory]::Move($stage,$destination) }
    Write-Output "R58 backend matches all $($entries.Count) files of the R57 archive."
} finally { $zip.Dispose() }
