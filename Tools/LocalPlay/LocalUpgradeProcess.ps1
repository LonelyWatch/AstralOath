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
function Get-UpgradeListener([int]$Port) {
    $listeners = @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue)
    if ($listeners.Count -eq 0) { return 0 }
    if ($listeners.Count -ne 1 -or $listeners[0].LocalAddress -cne '127.0.0.1') { throw "Unexpected listener at $Port." }
    return $listeners[0].OwningProcess
}

function Get-UpgradeProcess([int]$Port,[string]$Root) {
    $listener = Get-UpgradeListener $Port
    if (!$listener) { return $null }
    $proc = Get-Process -Id $listener
    $cmd = (Get-CimInstance Win32_Process -Filter "ProcessId=$listener").CommandLine
    if ($Port -eq 7852) {
        $exe = Join-Path $repo '.tools/dotnet/dotnet.exe'
        $dll = Join-Path $Root 'backend/AstralOath.Server.dll'
        $record = Get-Content -Raw -LiteralPath (Resolve-NamePath -Path (Join-Path $Root 'local/runtime/isolated-host.json')) | ConvertFrom-Json
        if ($record.pid -ne $proc.Id -or $record.startUtcTicks -ne [string]$proc.StartTime.ToUniversalTime().Ticks -or
            (Get-FileHash -LiteralPath (Resolve-NamePath -Path $dll)).Hash -cne $record.sha256 -or $cmd -notmatch ([regex]::Escape($dll) + '"?\s*$')) { throw "Unrecognized game service process at $Port." }
    } else {
        $exe = Join-Path $repo '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe'
        $directory = Join-Path $Root 'release'
        if ($cmd -notmatch ('-I\s+-m\s+http\.server\s+5392\s+--bind\s+127\.0\.0\.1\s+--directory\s+"?' + [regex]::Escape($directory) + '"?\s*$')) { throw "Unrecognized feed service process at $Port." }
    }
    if ($proc.Path -ine $exe) { throw "Unexpected service executable at $Port." }
    return $proc
}

function Stop-UpgradeProcess([int]$Port,[string]$Root) {
    $proc = Get-UpgradeProcess $Port $Root
    if ($null -ne $proc) {
        $proc.Kill()
        if (!$proc.WaitForExit(12000)) { throw "Service at $Port did not stop." }
    }
}

function Set-UpgradeEntry([string]$Source,[string]$Destination=$entry) {
    $temp = "$Destination.$([guid]::NewGuid().ToString('N')).new"
    [IO.File]::Copy((Resolve-NamePath -Path $Source),(Resolve-NamePath -Path $temp -Write))
    [IO.File]::Move((Resolve-NamePath -Path $temp -Write -Entry),(Resolve-NamePath -Path $Destination -Write -Entry),$true)
}
