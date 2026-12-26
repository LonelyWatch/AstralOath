#requires -Version 7.4
# 复原补发母包对应的已核准输入。Workspace（string）为打包工具拥有的镜像，Profile（string）为平台私有差异目录，
# Baseline（string）为原始母包归档。无返回值，任一未核准内容均停止，调用方随后仍须执行 Assert-AstralPlayerInputs。
function Restore-HotfixInputs {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)][string]$Workspace,
        [Parameter(Mandatory)][string]$Profile,
        [Parameter(Mandatory)][string]$Baseline
    )
    $ErrorActionPreference = 'Stop'
    Set-StrictMode -Version Latest
    $repo = [IO.Path]::GetFullPath("$PSScriptRoot\..\..")
    foreach ($dir in $Workspace,$Profile,$Baseline) {
        if ($dir -notmatch '^[A-Za-z]:[\\/][^:]+$') { throw "热更输入目录必须为本地绝对路径：$dir" }
    }
    $mirror = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Workspace))
    $rulesDir = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Profile))
    $archive = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Baseline))
    $variant = switch ($mirror) {
        "$repo\.artifacts\UnityPackWindows" { 'Win64' }
        "$repo\.artifacts\UnityPackEtc2" { 'Android-ETC2' }
        default { throw '只能在当前工程的隔离构建镜像内复原热更输入。' }
    }
    if ($rulesDir -ine "$repo\UserSettings\HotfixInputs\$variant" -or
        ($archive+'\').StartsWith($mirror+'\', [StringComparison]::OrdinalIgnoreCase)) { throw '热更配置目录或母包路径与镜像不匹配。' }

    # Path（string）为待访问文件的绝对路径。检查逐级目录及文件链接，返回 bool 表示文件是否存在。
    function Test-HotfixPlainFile([string]$Path) {
        for ($parent = [IO.Path]::GetDirectoryName($Path); $parent; $parent = [IO.Path]::GetDirectoryName($parent)) {
            if ([IO.Directory]::Exists($parent) -and ([IO.File]::GetAttributes($parent) -band [IO.FileAttributes]::ReparsePoint)) {
                throw "热更输入不能经过目录链接：$parent"
            }
        }
        if ([IO.Directory]::Exists($Path)) { throw "预期文件，实际为目录：$Path" }
        if (![IO.File]::Exists($Path)) { return $false }
        $item = Get-Item -LiteralPath $Path -Force
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.LinkType) { throw "热更输入不能是链接：$Path" }
        return $true
    }

    # Path（string）为不允许链接的文件，返回 string 小写 SHA-256，缺失时返回 null。
    function Get-HotfixInputDigest([string]$Path) {
        if (Test-HotfixPlainFile $Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
        return $null
    }

    # Path（string）为构建归属、私有规则或归档记录文件。返回 IDictionary，缺失时停止。
    function Read-HotfixInputJson([string]$Path) {
        if (!(Test-HotfixPlainFile $Path)) { throw "缺少热更输入记录：$Path" }
        return [IO.File]::ReadAllText($Path) | ConvertFrom-Json -AsHashtable
    }

    $owner = Read-HotfixInputJson "$mirror\PackageOwner.json"
    if ($owner['tool'] -cne 'BuildPackage' -or $owner['variant'] -cne $variant -or $owner['repository'] -ine $repo) {
        throw '隔离构建镜像的归属信息不匹配。'
    }
    $rules = Read-HotfixInputJson "$rulesDir\Profile.json"
    $player = Read-HotfixInputJson "$archive\player-baseline.json"
    $indexPath = "$archive\PlayerInputs.json"
    if ($rules['formatVersion'] -ne 1 -or $rules['variant'] -cne $variant -or
        $rules['baselineId'] -cnotmatch '^[0-9a-f]{32}$' -or $rules['baselineId'] -cne $player['baselineId'] -or
        $rules['playerInputsSha256'] -cnotmatch '^[0-9a-f]{64}$' -or $rules['playerInputsSha256'] -cne (Get-HotfixInputDigest $indexPath) -or
        $rules['entries'] -isnot [array] -or !$rules['entries'].Count) { throw '热更输入规则与原始母包不一致。' }
    $index = Read-HotfixInputJson $indexPath
    $originals = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $index.files) { $originals.Add($entry.path, $entry) }

    # 先核验全部例外再改镜像。重复调用时已还原的路径可跳过，但源码变化仍须阻止。
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $changes = foreach ($rule in $rules.entries) {
        $path = $rule['path']
        if ($path -isnot [string] -or ($path -cne 'Config/NameMap.json' -and
            $path -cnotmatch '\A(Assets|Shared)/([A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+(\.[A-Za-z0-9_-]+)+\z') -or
            !$seen.Add($path) -or $rule['sourceSha256'] -cnotmatch '^[a-f0-9]{64}$' -or !$rule.Contains('originalSha256')) {
            throw "无效或重复的热更输入路径：$path"
        }
        $target = [IO.Path]::GetFullPath($path, $mirror)
        $hash = $rule.originalSha256
        $source = $rule.sourceSha256
        if ($null -eq $hash) {
            # 神器图册已由编辑器生成，旧母包的原始生成器仍在 ArenaUiBuilder 中。
            $author = $path -cin 'Assets/Game/Editor/ArtifactArtAuthor.cs','Assets/Game/Editor/ArtifactArtAuthor.cs.meta'
            if ($originals.ContainsKey($path) -or (!$author -and $path -cnotmatch '^Assets/(ThirdParty/FMOD/)?Plugins/')) {
                throw "仅允许移除母包索引外的已核准补发插件或神器编辑器生成器：$path"
            }
        } elseif ($hash -cnotmatch '^[a-f0-9]{64}$' -or !$originals.ContainsKey($path) -or
            $originals[$path].path -cne $path -or $originals[$path].sha256 -cne $hash -or
            (Get-HotfixInputDigest "$rulesDir\$hash.bin") -cne $hash) { throw "母包原件未通过核验：$path" }
        if ((Get-HotfixInputDigest "$repo\$path") -cne $source) { throw "补发来源已有未核准的改动：$path" }
        $current = Get-HotfixInputDigest $target
        if ($current -ceq $hash) { continue }
        if ($current -cne $source) { throw "隔离镜像的输入未经核准：$path" }
        [pscustomobject]@{target=$target; source=$source; original=$hash}
    }
    foreach ($change in $changes) {
        $target = $change.target
        if ((Get-HotfixInputDigest $target) -cne $change.source) { throw "复原期间镜像发生变化：$target" }
        if ($null -eq $change.original) { [IO.File]::Delete($target); continue }
        $temp = "$target.$([guid]::NewGuid().ToString('N')).tmp"
        [IO.File]::Copy("$rulesDir\$($change.original).bin", $temp)
        try {
            if ((Get-HotfixInputDigest $temp) -cne $change.original) { throw "母包原件在复原过程中发生变化：$target" }
            [IO.File]::Move($temp, $target, $true)
        } finally { if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) } }
    }
}
