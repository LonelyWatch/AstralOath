# 发布 Windows 游戏服务。Output (string) 为全新或空的输出目录，Dotnet (string) 为 SDK 入口，
# IncludeAdmin (switch) 指定是否单独发布管理页，AcmeTools (string) 为可选的 lego 工具目录。
# 输出 SDK 的构建日志，失败时抛出异常，不执行工具或生成证书。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [string]$Dotnet = 'dotnet',
    [switch]$IncludeAdmin,
    [ValidateNotNullOrEmpty()][string]$AcmeTools
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Publish the Windows service from a Windows x64 SDK host.' }
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ((Test-Path -LiteralPath $outputPath) -and (Get-ChildItem -LiteralPath $outputPath -Force)) {
    throw 'Publish to a new or empty directory.'
}

# go-acme/lego v5.10.3 官方 Windows x64 压缩包内的文件摘要。只允许这两个主数据流。
# https://github.com/go-acme/lego/releases/tag/v5.10.3
$acmeFiles = [ordered]@{}
if ($PSBoundParameters.ContainsKey('AcmeTools')) {
    $acmeRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($AcmeTools)
    $hashes = [ordered]@{
        'lego.exe' = '73029398D87A666F6A3F1632D033A6BA720FF6A540E40E5950294ED24A9C9EB9'
        'LICENSE' = 'BF12923E71046C564F4163C00C3AA6B3581B51858F099A035F5BAF2216ADDF6E'
    }
    foreach ($name in $hashes.Keys) {
        $file = Join-Path $acmeRoot $name
        if (-not [IO.File]::Exists($file) -or ([IO.File]::GetAttributes($file) -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hashes[$name]) {
            throw "Missing or invalid ACME file: $name"
        }
        $acmeFiles[$name] = $file
    }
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

if ($acmeFiles.Count) {
    $gameRoot = if ($IncludeAdmin) { Join-Path $outputPath 'Game' } else { $outputPath }
    $acmeOutput = Join-Path $gameRoot 'Acme'
    New-Item -ItemType Directory -Path $acmeOutput | Out-Null
    foreach ($name in $acmeFiles.Keys) {
        # SDK 构建期间来源可能变化，复核并复制同一个只读流，避免带入 NTFS 附加数据流。
        $source = [IO.File]::OpenRead($acmeFiles[$name])
        try {
            if ((Get-FileHash -InputStream $source -Algorithm SHA256).Hash -ne $hashes[$name]) {
                throw "Missing or invalid ACME file: $name"
            }
            $source.Position = 0
            $target = [IO.File]::Open((Join-Path $acmeOutput $name), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            try { $source.CopyTo($target) } finally { $target.Dispose() }
        } finally { $source.Dispose() }
    }
}
