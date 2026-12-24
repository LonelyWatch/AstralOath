[CmdletBinding()]
param(
    [string]$Player,
    [ValidatePattern('^[a-z0-9-]+$')][string]$Name = 'windows-smoke',
    [string]$BaseUrl = 'http://localhost:7728',
    [int]$Width = 1600,
    [int]$Height = 900,
    [switch]$Screenshot,
    [switch]$Visible,
    [long]$ContentVersion = 0,
    [switch]$Recovered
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
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $Player) {
    $build = Join-Path $repo '.artifacts/UnityWindows/.artifacts/builds/Windows'
    $Player = Join-Path $build '星轮誓约.exe'
    if (-not (Test-Path -LiteralPath $Player -PathType Leaf)) { $Player = Join-Path $build 'AstralOath.exe' }
}
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $Player) -PathType Leaf)) { throw 'Build the Windows IL2CPP player first.' }
$log = Join-Path $repo ".artifacts/$Name.log"
$png = Join-Path $repo ".artifacts/$Name.png"
if (Test-Path -LiteralPath (Resolve-NamePath -Path $log)) { Remove-Item -LiteralPath (Resolve-NamePath -Path $log -Write -Entry) -Force }
if ($Screenshot -and (Test-Path -LiteralPath (Resolve-NamePath -Path $png))) { Remove-Item -LiteralPath (Resolve-NamePath -Path $png -Write -Entry) -Force }
$arguments = @('-screen-fullscreen','0','-screen-width',"$Width",'-screen-height',"$Height",'-astral-demo-echo','-logFile',"`"$log`"")
if ($Screenshot) { $arguments += @('-astral-demo-screenshot',"`"$png`"") }
$previous = $env:ASTRAL_FOUNDATION_URL
try {
    $env:ASTRAL_FOUNDATION_URL = $BaseUrl
    $style = if ($Visible) { 'Normal' } else { 'Hidden' }
    $process = Start-Process -FilePath $Player -ArgumentList $arguments -WindowStyle $style -PassThru
    if (-not $process.WaitForExit(90000)) {
        # This handle belongs to the player started above, never an unrelated Unity process.
        $process.Kill()
        throw "Player smoke timed out; inspect $log"
    }
    $output = Get-Content -LiteralPath (Resolve-NamePath -Path $log) -Raw
    if ($process.ExitCode -ne 0 -or $output -notmatch 'ASTRAL_ECHO_OK sequence=[1-9][0-9]*') {
        throw "Player echo failed (exit=$($process.ExitCode)); inspect $log"
    }
    if ($ContentVersion -gt 0) {
        $expected = "ASTRAL_CONTENT_ACTIVE version=$ContentVersion recovered=$([bool]$Recovered)"
        if (-not $output.Contains($expected)) { throw "Missing '$expected'; inspect $log" }
    }
    if ($Screenshot -and (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $png)) -or $output -notmatch 'ASTRAL_SCREENSHOT_OK')) {
        throw 'Player did not produce the requested screenshot.'
    }
    Write-Output "Windows player smoke passed: $log"
    if ($Screenshot) { Write-Output "Inspect actual rendered image: $png" }
} finally { $env:ASTRAL_FOUNDATION_URL = $previous }
