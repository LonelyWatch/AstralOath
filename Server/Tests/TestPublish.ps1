#requires -Version 7.0
# Output 是全新验收目录，Dotnet 是锁定的 SDK 入口。成功返回目录路径，拒绝覆盖或混入开发文件。
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Output, [string]$Dotnet='dotnet')
$ErrorActionPreference = 'Stop'
$publish = Join-Path $PSScriptRoot '../Ops/Publish.ps1'
& $publish -Dotnet $Dotnet -Output $Output -IncludeAdmin
foreach ($entry in 'Game/AstralOath.Server','Admin/AstralOath.Admin') {
    foreach ($extension in 'dll','exe','deps.json','runtimeconfig.json') {
        if (-not (Test-Path -LiteralPath (Join-Path $Output "$entry.$extension") -PathType Leaf)) {
            throw "Missing $entry.$extension"
        }
    }
}
foreach ($asset in 'Index.html','Panel.css','Panel.js','Banner.css','Banner.js') {
    $original = Get-FileHash -LiteralPath (Join-Path $PSScriptRoot "../Admin/wwwroot/$asset")
    $actual = Get-FileHash -LiteralPath (Join-Path $Output "Admin/wwwroot/$asset")
    if ($original.Hash -ne $actual.Hash) { throw "Incorrect admin asset: $asset" }
}
$unexpected = Get-ChildItem -LiteralPath $Output -Recurse -File -Force | Where-Object {
    $_.Name -match '(?i)^(appsettings.*\.json|TrainingEquipment\.json|SummonBanners\.json|Access\.txt|web\.config|.*\.(pfx|pem|key|pdb|jks|rdp)|.*Tests\.dll)$'
}
if ($unexpected) { throw "Unexpected content in published files: $($unexpected.Name -join ', ')" }
$rejected = $false
try { & $publish -Dotnet $Dotnet -Output $Output -IncludeAdmin }
catch { if ($_.Exception.Message -notlike '*new or empty*') { throw }; $rejected = $true }
if (-not $rejected) { throw 'Release directory was reused.' }
Write-Output "Production game and admin publish verified: $Output"
