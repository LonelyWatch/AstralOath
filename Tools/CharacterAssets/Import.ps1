#requires -Version 5.1
[CmdletBinding()]
param([string]$Source, [switch]$Verify)
$sourceProvided = $PSBoundParameters.ContainsKey('Source')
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

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Resolve-NamePath -Path (Join-Path $PSScriptRoot '../..'))).Path
$python = Join-Path $repo '.tools/character-assets/Scripts/python.exe'
if (-not (Test-Path -LiteralPath (Resolve-NamePath -Path $python))) {
    throw '缺少转换工具环境。执行：py -3.12 -m venv .tools/character-assets；然后 .tools/character-assets/Scripts/python.exe -m pip install -r Tools/CharacterAssets/requirements-lock.txt'
}
$arguments = @('-X', 'utf8', '-B', (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'import_characters.py')), '--project', $repo)
if ($sourceProvided) {
    if ([string]::IsNullOrWhiteSpace($Source)) { throw 'Source must be a non-empty explicit raw directory.' }
    $arguments += @('--source', $Source)
}
if ($Verify) { $arguments += '--verify' }
& (Resolve-NamePath -Path $python -Executable) @arguments
if ($LASTEXITCODE -ne 0) { throw "角色资源转换/校验失败：$LASTEXITCODE" }
