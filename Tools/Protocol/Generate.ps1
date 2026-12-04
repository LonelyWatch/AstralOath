param([string]$Dotnet = 'dotnet')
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
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
$project = Join-Path $PSScriptRoot 'Protocol.Tools.csproj'
& (Resolve-NamePath -Path $Dotnet -Executable) restore (Resolve-NamePath -Path $project) --locked-mode
if ($LASTEXITCODE -ne 0) { throw 'Protocol tool restore failed.' }
$assets = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'obj/project.assets.json')) -Raw | ConvertFrom-Json
$package = $assets.libraries.'Grpc.Tools/2.76.0'.path
$protoc = $assets.packageFolders.PSObject.Properties.Name |
    ForEach-Object { Join-Path $_ "$package/tools/windows_x64/protoc.exe" } |
    Where-Object { Test-Path -LiteralPath (Resolve-NamePath -Path $_) -PathType Leaf } |
    Select-Object -First 1
if (!$protoc) { throw 'Grpc.Tools Windows x64 protoc is missing.' }
$output = Join-Path $PSScriptRoot '../../Shared/com.astraloath.shared/Runtime/Protocol'
[void](New-Item -ItemType Directory -Path (Resolve-NamePath -Path $output -Write) -Force)
# Physical naming is independent of the stable FileDescriptorProto.name identity.
$protocolInput = Join-Path $repo '.artifacts/protocol/Input'
[void](New-Item -ItemType Directory -Path (Resolve-NamePath -Path $protocolInput -Write) -Force)
$logicalSource = Join-Path $protocolInput 'foundation.proto'
[IO.File]::WriteAllBytes((Resolve-NamePath -Path $logicalSource -Write), [IO.File]::ReadAllBytes((Resolve-NamePath -Path (Join-Path $PSScriptRoot 'foundation.proto'))))
& (Resolve-NamePath -Path $protoc -Executable) "--proto_path=$(Resolve-NamePath -Path $protocolInput)" "--csharp_out=$(Resolve-NamePath -Path $output -Write)" (Resolve-NamePath -Path $logicalSource)
if ($LASTEXITCODE -ne 0) { throw 'Protocol generation failed.' }
