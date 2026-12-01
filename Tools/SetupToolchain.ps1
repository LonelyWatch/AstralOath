#requires -Version 5.1
[CmdletBinding()]
param([switch]$WithMySql, [switch]$WithMcp)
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
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
$powerShell = & (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'Setup-PowerShell.ps1') -Executable)
if ($PSVersionTable.PSVersion.Major -lt 7) {
    $setupArguments = @()
    if ($WithMySql) { $setupArguments += '-WithMySql' }
    if ($WithMcp) { $setupArguments += '-WithMcp' }
    & (Resolve-NamePath -Path $powerShell -Executable) -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Resolve-NamePath -Path $PSCommandPath) @setupArguments
    if ($LASTEXITCODE -ne 0) { throw "Toolchain setup failed with exit code $LASTEXITCODE." }
    return
}
$localTools = Join-Path $repo '.tools'
$downloads = Join-Path $localTools 'downloads'
New-Item -ItemType Directory -Force (Resolve-NamePath -Path $downloads -Write) | Out-Null
$lock = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'dependencies.lock.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
function Expand-PinnedTool([string]$name, [string]$directory) {
    $item = @($lock.dependencies | Where-Object name -eq $name)
    if ($item.Count -ne 1) { throw "Dependency lock entry missing or duplicated: $name" }
    $item = $item[0]
    $archive = Join-Path $downloads $item.file
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $archive))) {
        $partial = "$archive.part"
        Invoke-WebRequest -Uri $item.url -OutFile $partial
        if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $partial) -Algorithm SHA256).Hash -ne $item.sha256) { throw "Download checksum mismatch: $name" }
        Move-Item -LiteralPath (Resolve-NamePath -Path $partial -Write -Entry) -Destination (Resolve-NamePath -Path $archive -Write -Entry)
    }
    if ((Get-FileHash -LiteralPath (Resolve-NamePath -Path $archive) -Algorithm SHA256).Hash -ne $item.sha256) { throw "Cached archive checksum mismatch: $name" }
    New-Item -ItemType Directory -Force (Resolve-NamePath -Path $directory -Write) | Out-Null
    Expand-Archive -LiteralPath $archive -DestinationPath $directory -Force
}
$dotnet = Join-Path $localTools 'dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $dotnet))) { Expand-PinnedTool 'dotnet-sdk' (Join-Path $localTools 'dotnet') }
$version = & (Resolve-NamePath -Path $dotnet -Executable) --version
if ($version -ne '10.0.403') { throw "Expected .NET SDK 10.0.403, found $version" }
Write-Output ".NET SDK $version ready"
if ($WithMySql) {
    $mysql = Join-Path $localTools 'mysql/mysql-8.4.13-winx64/bin/mysqld.exe'
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $mysql))) { Expand-PinnedTool 'mysql' (Join-Path $localTools 'mysql') }
    & (Resolve-NamePath -Path $mysql -Executable) --version
    if ($LASTEXITCODE -ne 0) { throw 'MySQL executable check failed' }
}
if ($WithMcp) {
    $uv = Join-Path $localTools 'uv/uv.exe'
    if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $uv))) { Expand-PinnedTool 'uv' (Join-Path $localTools 'uv') }
    $env:UV_PYTHON_INSTALL_DIR = Join-Path $localTools 'python'
    $env:UV_CACHE_DIR = Join-Path $localTools 'uv-cache'
    $env:UV_PROJECT_ENVIRONMENT = Join-Path $localTools 'mcp-venv'
    & (Resolve-NamePath -Path $uv -Executable) sync --frozen --project (Join-Path $PSScriptRoot 'Mcp/Server') --python 3.12.12 --no-dev
    if ($LASTEXITCODE -ne 0) { throw 'MCP environment installation failed' }
    & (Resolve-NamePath -Path (Join-Path $localTools 'mcp-venv/Scripts/python.exe') -Executable) -c 'import importlib.metadata; print("Unity MCP " + importlib.metadata.version("mcpforunityserver"))'
    if ($LASTEXITCODE -ne 0) { throw 'MCP environment verification failed' }
}
