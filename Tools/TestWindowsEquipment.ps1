[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][int]$ExpectedRelease,
    [Parameter(Mandatory)][uri]$Endpoint,
    [switch]$Enhancement,
    [ValidateRange(640,7680)][int]$Width = 1280,
    [ValidateRange(360,4320)][int]$Height = 720
)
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
$root = (Resolve-Path (Resolve-NamePath -Path (Join-Path $PSScriptRoot '..'))).Path
. (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $root | Out-Null
if (!$Endpoint.IsLoopback) { throw 'Use an isolated Development training server.' }
$playerPath = (Resolve-Path -LiteralPath (Resolve-NamePath -Path $Player)).Path
$run = [guid]::NewGuid().ToString('N')
$out = Join-Path $root ".artifacts/equipment-player/$run"
New-Item -ItemType Directory -Path (Resolve-NamePath -Path $out -Write) | Out-Null
$log = Join-Path $out 'player.log'
$start = [Diagnostics.ProcessStartInfo]::new()
$start.UseShellExecute = $false
$start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
$start.FileName = $playerPath
$start.WorkingDirectory = Split-Path $playerPath
$start.EnvironmentVariables['ASTRAL_FOUNDATION_URL'] = $Endpoint.AbsoluteUri
$start.EnvironmentVariables['ASTRAL_ARENA_PLAYER_NAME'] = 'Equip' + $run.Substring(0, 12)
$start.Arguments = "-screen-fullscreen 0 -screen-width $Width -screen-height $Height -force-d3d11 -astral-arena-battle-smoke -astral-equipment-smoke -logFile `"$log`""
if ($Enhancement) {
    $start.Arguments += ' -astral-equipment-enhancement-smoke'
    $start.EnvironmentVariables['ASTRAL_EQUIPMENT_CAPTURE_DIR'] = Join-Path $out 'captures'
}
$playerProcess = [Diagnostics.Process]::Start($start)
try {
    if (!$playerProcess.WaitForExit(210000)) { throw "Timed out waiting for equipment smoke. See $log" }
    $body = Get-Content -LiteralPath (Resolve-NamePath -Path $log) -Raw
    if ($playerProcess.ExitCode -ne 0 -or !$body.Contains("ASTRAL_CONTENT_ACTIVE version=$ExpectedRelease recovered=False") -or
        !$body.Contains('Direct3D 11') -or $body -notmatch 'ASTRAL_EQUIPMENT_PLAYER_OK items=7 health=(\d+),(\d+),(\d+)' -or
        $body -match '(?m)^(?:MissingMethodException|ExecutionEngineException|Unhandled Exception|NullReferenceException):') {
        throw "Equipment UI smoke failed. See $log"
    }
    $values = [regex]::Match($body, 'ASTRAL_EQUIPMENT_PLAYER_OK items=7 health=(\d+),(\d+),(\d+)').Groups
    $health = @([int]$values[1].Value, [int]$values[2].Value, [int]$values[3].Value)
    if ($Enhancement -and $body -notmatch 'ASTRAL_EQUIPMENT_ENHANCEMENT_PLAYER_OK partialXp=(\d+) intermediate=(\d+) maximum=15 main=6000 screen=(\d+)x(\d+)') {
        throw "Native equipment enhancement verification failed. See $log"
    }
    if ($health[1] -ne $health[0] + 80 -or $health[2] -ne $health[0]) { throw "Unexpected HP change. See $log" }
    [ordered]@{release=$ExpectedRelease; endpoint=$Endpoint.AbsoluteUri; player=$playerPath; cards=7; health=$health; enhancement=[bool]$Enhancement;
        screenRequested="$($Width)x$($Height)"; exitCode=$playerProcess.ExitCode} |
        ConvertTo-Json | Set-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $out 'verified.json') -Write)
    Write-Output "Native equipment inventory, equip and unequip passed. $out"
} finally {
    if (!$playerProcess.HasExited) { $playerProcess.Kill(); $playerProcess.WaitForExit() }
    $playerProcess.Dispose()
}
