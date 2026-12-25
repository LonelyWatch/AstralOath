#requires -Version 7.0
# 验证游戏服与管理页联合发布。Output (string) 为全新验收目录，Dotnet (string) 为锁定的 SDK 入口，
# AcmeTools (string) 为可选的已审核工具目录。输出 string 验收摘要，失败时抛出异常。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [string]$Dotnet='dotnet',
    [ValidateNotNullOrEmpty()][string]$AcmeTools
)
$ErrorActionPreference = 'Stop'
$publish = Join-Path $PSScriptRoot '../Ops/Publish.ps1'
$gameTools = Join-Path $Output 'Game/Acme'
if ($PSBoundParameters.ContainsKey('AcmeTools')) {
    # 在独立目录替换样本，不写入传入的工具目录。错误输入应在调用 SDK 前拒绝。
    $sample = Join-Path ([IO.Path]::GetTempPath()) ('Acme' + [Guid]::NewGuid().ToString('N').Substring(0, 16))
    New-Item -ItemType Directory -Path $sample | Out-Null
    try {
        Set-Content -LiteralPath (Join-Path $sample 'Other.txt') -Value 'do not publish'
        foreach ($name in 'lego.exe','LICENSE') {
            $sampleFile = Join-Path $sample $name
            Set-Content -LiteralPath $sampleFile -Value 'invalid'
            try {
                & $publish -Dotnet $Dotnet -Output $Output -IncludeAdmin -AcmeTools $sample
                throw "Publish accepted invalid $name"
            } catch {
                if ($_.Exception.Message -ne "Missing or invalid ACME file: $name") { throw }
            }
            Copy-Item -LiteralPath (Join-Path $AcmeTools $name) -Destination $sampleFile -Force
        }
        & $publish -Dotnet $Dotnet -Output $Output -IncludeAdmin -AcmeTools $sample
        if (@(Get-ChildItem -LiteralPath $gameTools -Force).Count -ne 2) { throw 'Unexpected ACME package contents.' }
        foreach ($name in 'lego.exe','LICENSE') {
            $original = Get-FileHash -LiteralPath (Join-Path $AcmeTools $name)
            $actual = Get-FileHash -LiteralPath (Join-Path $gameTools $name)
            if ($original.Hash -ne $actual.Hash) { throw "Incorrect ACME file: $name" }
        }
    } finally {
        foreach ($name in 'lego.exe','LICENSE','Other.txt') {
            [IO.File]::Delete((Join-Path $sample $name))
        }
        [IO.Directory]::Delete($sample)
    }
} else {
    & $publish -Dotnet $Dotnet -Output $Output -IncludeAdmin
    if (Test-Path -LiteralPath $gameTools) { throw 'Default publish included ACME.' }
}
if (Test-Path -LiteralPath (Join-Path $Output 'Admin/Acme')) { throw 'Admin publish included ACME.' }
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
