#requires -Version 7.0
param([string]$Dotnet = 'dotnet')
# AstralOath naming bootstrap
. (Join-Path $PSScriptRoot '../Naming/NonCsRewrite.ps1')
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
. (Resolve-NamePath -Path (Join-Path $repo 'Tools/ProjectEnvironment.ps1') -Executable)
Initialize-AstralProjectEnvironment -RepositoryRoot $repo | Out-Null
$pwsh = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
$source = Resolve-NamePath -Path (Join-Path $PSScriptRoot 'foundation.proto')
if ([IO.Path]::GetFileName($source) -cne 'Foundation.proto') { throw 'The protocol identity fixture must exercise the PascalCase physical source.' }
$original = [IO.File]::ReadAllBytes($source)
$fixture = Resolve-NamePath -Path (Join-Path $repo ('.artifacts/protocol-smoke-' + [Guid]::NewGuid().ToString('N'))) -Write
$protocolInput = Resolve-NamePath -Path (Join-Path $fixture 'Input') -Write
$expected = Resolve-NamePath -Path (Join-Path $fixture 'Expected') -Write
[void](New-Item -ItemType Directory -Path $protocolInput, $expected -Force)
# This independent protoc input deliberately uses the stable wire descriptor name.
[IO.File]::WriteAllBytes((Resolve-NamePath -Path (Join-Path $protocolInput 'foundation.proto') -Write), $original)
& (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'Generate.ps1')) -Dotnet $Dotnet
if ($LASTEXITCODE -ne 0) { throw 'Production protocol generation failed.' }
$assets = Get-Content -LiteralPath (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'obj/project.assets.json')) -Raw | ConvertFrom-Json
$package = $assets.libraries.'Grpc.Tools/2.76.0'.path
$protoc = $assets.packageFolders.PSObject.Properties.Name |
    ForEach-Object { Join-Path $_ "$package/tools/windows_x64/protoc.exe" } |
    Where-Object { Test-Path -LiteralPath (Resolve-NamePath -Path $_) -PathType Leaf } |
    Select-Object -First 1
if (!$protoc) { throw 'The pinned Grpc.Tools Windows x64 protoc is missing.' }
& (Resolve-NamePath -Path $protoc -Executable) "--proto_path=$protocolInput" "--csharp_out=$expected" (Join-Path $protocolInput 'foundation.proto')
if ($LASTEXITCODE -ne 0) { throw 'Canonical reference generation failed.' }
$actual = Resolve-NamePath -Path (Join-Path $repo 'Shared/com.astraloath.shared/Runtime/Protocol/Foundation.cs')
$generated = [IO.File]::ReadAllText($actual)
$block = [regex]::Match($generated, 'FromBase64String\(\s*string.Concat\((.*?)\)\);', [Text.RegularExpressions.RegexOptions]::Singleline)
if (!$block.Success) { throw 'Generated reflection descriptor data is missing.' }
$encoded = ([regex]::Matches($block.Groups[1].Value, '"([A-Za-z0-9+/=]+)"') | ForEach-Object { $_.Groups[1].Value }) -join ''
$descriptor = [Convert]::FromBase64String($encoded)
# FileDescriptorProto.name is the first length-delimited field, not a source comment.
if ($descriptor[0] -ne 10 -or $descriptor[1] -ne 16) { throw 'Unexpected generated FileDescriptorProto.name encoding.' }
$name = [Text.Encoding]::UTF8.GetString($descriptor, 2, 16)
if ($name -cne 'foundation.proto') { throw "Descriptor identity changed: expected foundation.proto, actual $name." }
Write-Output 'PascalCase physical source preserves the logical descriptor name foundation.proto.'
$reference = Join-Path $expected 'Foundation.cs'
$expectedHash = (Get-FileHash -LiteralPath $reference -Algorithm SHA256).Hash
$actualHash = (Get-FileHash -LiteralPath $actual -Algorithm SHA256).Hash
if ($actualHash -cne $expectedHash) { throw 'Generated Foundation.cs differs byte-for-byte from canonical logical-name protoc output.' }
& (Resolve-NamePath -Path $pwsh -Executable) -NoProfile -File (Resolve-NamePath -Path (Join-Path $PSScriptRoot 'Generate.ps1')) -Dotnet $Dotnet
if ($LASTEXITCODE -ne 0) { throw 'Repeated production protocol generation failed.' }
if ((Get-FileHash -LiteralPath $actual -Algorithm SHA256).Hash -cne $expectedHash) { throw 'Repeated protocol generation changed Foundation.cs bytes.' }
if ([Convert]::ToBase64String([IO.File]::ReadAllBytes($source)) -cne [Convert]::ToBase64String($original)) { throw 'Protocol generation modified the physical source bytes.' }
Write-Output 'Full Foundation.cs canonical bytes, repeat generation and unchanged physical source passed.'
