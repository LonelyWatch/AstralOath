#requires -Version 7.0
# Apk 是待交付的 Android 安装包路径。缺少 ARM64 播放库或 Java 桥时阻止导出。
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Apk)
$ErrorActionPreference = 'Stop'
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Apk).Path)
try {
    foreach ($name in 'libfmod.so', 'libfmodstudio.so') {
        $entry = $zip.GetEntry("lib/arm64-v8a/$name")
        if (!$entry) { throw "Missing Android FMOD runtime: $name" }
        $reader = [IO.BinaryReader]::new($entry.Open())
        try {
            $header = $reader.ReadBytes(20)
            if ($header.Length -ne 20 -or [BitConverter]::ToUInt32($header,0) -ne 0x464c457f -or
                $header[4] -ne 2 -or $header[5] -ne 1 -or [BitConverter]::ToUInt16($header,16) -ne 3 -or
                [BitConverter]::ToUInt16($header,18) -ne 183) { throw "Expected an Android ARM64 ELF library: $name" }
        } finally { $reader.Dispose() }
    }
    $sdk = $false
    $bridge = $false
    foreach ($entry in $zip.Entries) {
        if ($entry.FullName -cnotmatch '^classes[0-9]*\.dex$') { continue }
        $reader = [IO.StreamReader]::new($entry.Open(), [Text.Encoding]::ASCII, $false)
        try {
            $dex = $reader.ReadToEnd()
            $sdk = $sdk -or $dex.Contains('Lorg/fmod/FMOD;')
            $bridge = $bridge -or $dex.Contains('Lcom/unity3d/player/AstralFmod;')
            if ($sdk -and $bridge) { return }
        } finally { $reader.Dispose() }
    }
    throw 'Missing Android FMOD Java bridge in DEX.'
} finally { $zip.Dispose() }
