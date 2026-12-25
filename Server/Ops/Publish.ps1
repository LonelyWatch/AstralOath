[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [string]$Dotnet = 'dotnet',
    [switch]$IncludeAdmin
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Publish the Windows service from a Windows x64 SDK host.' }
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ((Test-Path -LiteralPath $outputPath) -and (Get-ChildItem -LiteralPath $outputPath -Force)) {
    throw 'Publish to a new or empty directory.'
}
# 两个 Web 项目有独立的入口和静态资源，分目录发布，保留原来只发布游戏服的目录结构。
$projects = [ordered]@{Game='Host/AstralOath.Server.csproj'}
if ($IncludeAdmin) { $projects['Admin'] = 'Admin/AstralOath.Admin.csproj' }
foreach ($part in $projects.Keys) {
    $project = Join-Path $PSScriptRoot ('../' + $projects[$part])
    $destination = if ($IncludeAdmin) { Join-Path $outputPath $part } else { $outputPath }
    # SDK 默认收集项目目录下的 JSON。正式配置只能在目标机单独提供。
    $projectRoot = Split-Path -Parent $project
    if (Get-ChildItem -LiteralPath $projectRoot -Filter 'appsettings*.json' -File -Force) {
        throw "Keep deployment settings outside $part source before publishing."
    }
    & $Dotnet restore $project --locked-mode
    if ($LASTEXITCODE -ne 0) { throw "Restore failed for $part." }
    & $Dotnet publish $project --configuration Release --no-restore --self-contained false --output $destination `
        -p:DebugType=None -p:DebugSymbols=false -p:IsTransformWebConfigDisabled=true
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $part." }
}
