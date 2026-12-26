#requires -Version 7.0

# Foundation player inputs, computed from the prepared source mirror BEFORE
# Unity changes temporary build settings. Persist this same object only after
# Full succeeds. Hot must validate it before invoking Unity. This is intentionally
# conservative for native code/build inputs, but does not hash Yoo business
# resource trees merely because they are under Assets.
#
# Resource boundary: Bootstrap, Core/Common non-code assets, all Assets Resources
# (Unity embeds these even when used by hot code), and the Foundation startup
# scene, followed through text GUID
# references (including importer metadata and folder references). Registry package
# contents are represented by manifest/lock; embedded/local packages are indexed.
# This is not Unity's dependency API: arbitrary native string loads outside these
# explicit roots, shader include strings and opaque binary serialized assets need
# an explicit root/policy update. Opaque Unity serialized assets in the closure
# fail closed. Unity/tool installations and Library/PackageCache are not repo inputs.

function Test-AstralPlayerRelativePath([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path) -or $Path -cnotmatch '^[\x20-\x7e]+$' -or
        [IO.Path]::IsPathRooted($Path) -or $Path.Contains('\') -or $Path.Contains(':')) { return $false }
    foreach ($segment in $Path.Split('/')) {
        if (-not $segment -or $segment -in '.', '..' -or $segment -match '[*?"<>|]' -or
            $segment.EndsWith('.') -or $segment.EndsWith(' ')) { return $false }
    }
    return $true
}

function Test-AstralPlayerGeneratedPath([string]$Path) {
    return $Path -match '^(Assets/Game/HotUpdate/Generated|Assets/HybridCLR/Generate)(/|\.meta$|$)' -or
        $Path -eq 'Assets/Game/HotUpdate.meta' -or
        $Path -match '^Assets/Game/Bootstrap/Resources/AstralOath(PlayerBaseline|MinimalContent)\.json(\.meta)?$'
}

function Read-AstralPlayerJson([string]$Path) {
    try { return [IO.File]::ReadAllText($Path) | ConvertFrom-Json -AsHashtable -ErrorAction Stop }
    catch { throw "Invalid player input JSON '$Path': $($_.Exception.Message)" }
}

function Resolve-AstralPlayerMappedPath([string]$Path, $Moves) {
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    while ($true) {
        if (-not $seen.Add($Path)) { throw "Cyclic player input name mapping at '$Path'." }
        $prefix = $Path
        $replacement = $null
        while (-not $Moves.TryGetValue($prefix, [ref]$replacement)) {
            $slash = $prefix.LastIndexOf('/')
            if ($slash -lt 0) { $prefix = ''; break }
            $prefix = $prefix.Substring(0, $slash)
        }
        if (-not $prefix) { break }
        $Path = $replacement + $Path.Substring($prefix.Length)
    }
    if (-not (Test-AstralPlayerRelativePath $Path)) { throw "Unsafe player input path '$Path'." }
    return $Path
}

function Test-AstralPlayerHotSource([string]$Path, $Owners, $HotNames) {
    if ($Path -notmatch '\.cs(\.meta)?$') { return $false }
    $directory = $Path.Substring(0, $Path.LastIndexOf('/'))
    while ($directory) {
        $owner = $null
        if ($Owners.TryGetValue($directory, [ref]$owner)) { return $HotNames.Contains($owner) }
        $slash = $directory.LastIndexOf('/')
        if ($slash -lt 0) { break }
        $directory = $directory.Substring(0, $slash)
    }
    return $false
}

function New-AstralPlayerInputIndex {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$RepositoryRoot, [ref]$EmbeddedPaths)
    if ($EmbeddedPaths) { $EmbeddedPaths.Value = $null }
    $root = [IO.Path]::GetFullPath($RepositoryRoot)
    if (-not [IO.Directory]::Exists($root)) { throw "Player input repository is missing: '$root'." }
    if ([IO.File]::GetAttributes($root) -band [IO.FileAttributes]::ReparsePoint) { throw 'Player input repository cannot be a reparse point.' }
    $files = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
    $directories = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $roots = [Collections.Generic.Queue[string]]::new()
    foreach ($part in @('Assets','Packages','ProjectSettings','Config/HotUpdate')) { $roots.Enqueue((Join-Path $root $part)) }
    $manifestPath = Join-Path $root 'Packages/manifest.json'
    if (-not [IO.File]::Exists($manifestPath)) { throw 'Packages/manifest.json is required for player input indexing.' }
    $manifest = Read-AstralPlayerJson $manifestPath
    if ($manifest['dependencies'] -isnot [Collections.IDictionary]) { throw 'Package dependencies must be an object.' }
    foreach ($value in $manifest['dependencies'].Values) {
        if ([string]$value -notlike 'file:*') { continue }
        $local = ([string]$value).Substring(5)
        if (-not $local -or [IO.Path]::IsPathRooted($local) -or $local.Contains(':')) { throw 'Local packages must use repository-relative file: paths.' }
        $packageRoot = [IO.Path]::GetFullPath($local, (Join-Path $root 'Packages'))
        $relative = [IO.Path]::GetRelativePath($root, $packageRoot).Replace('\','/')
        if (-not (Test-AstralPlayerRelativePath $relative) -or -not [IO.Directory]::Exists($packageRoot)) {
            throw "Local package is missing or outside the repository: '$value'."
        }
        $roots.Enqueue($packageRoot)
    }
    while ($roots.Count) {
        $directory = $roots.Dequeue()
        if (-not [IO.Directory]::Exists($directory)) { continue }
        # Validate each ancestor before enumerating, including local package roots.
        $cursor = $directory
        while ($cursor -and -not $cursor.Equals($root, [StringComparison]::OrdinalIgnoreCase)) {
            if ([IO.File]::GetAttributes($cursor) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point in player inputs: '$cursor'." }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        if (-not $directories.Add($directory)) { continue }
        foreach ($item in [IO.Directory]::EnumerateFileSystemEntries($directory)) {
            if ([IO.Path]::GetFileName($item) -eq '.git') { continue }
            $relative = [IO.Path]::GetRelativePath($root, $item).Replace('\','/')
            if (-not (Test-AstralPlayerRelativePath $relative)) { throw "Non-ASCII or unsafe player input path '$relative'." }
            if (Test-AstralPlayerGeneratedPath $relative) { continue }
            $attributes = [IO.File]::GetAttributes($item)
            if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point in player inputs: '$relative'." }
            if ($attributes -band [IO.FileAttributes]::Directory) { $roots.Enqueue($item); continue }
            $existing = $null
            if ($files.TryGetValue($relative, [ref]$existing)) {
                if ($existing.path -cne $relative) { throw "Case-aliased player input path '$relative'." }
                continue
            }
            $files.Add($relative, [pscustomobject]@{path=$relative;fullPath=$item})
        }
    }
    foreach ($part in @('Config/NameMap.json','Config/SourceOrigins.json','Tools/dependencies.lock.json')) {
        $full = Join-Path $root $part
        if (-not [IO.File]::Exists($full)) { continue }
        if ([IO.File]::GetAttributes($full) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point in player inputs: '$part'." }
        $files[$part] = [pscustomobject]@{path=$part;fullPath=$full}
    }
    $moves = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $nameMap = $null
    if ($files.TryGetValue('Config/NameMap.json', [ref]$nameMap)) {
        $mapping = Read-AstralPlayerJson $nameMap.fullPath
        foreach ($move in $mapping['PathMoves']) {
            $from = [string]$move['From']
            $to = [string]$move['To']
            if (-not (Test-AstralPlayerRelativePath $from) -or -not (Test-AstralPlayerRelativePath $to)) { throw 'Unsafe name mapping in player inputs.' }
            if ($moves.ContainsKey($from) -and $moves[$from] -cne $to) { throw "Conflicting player input mapping '$from'." }
            $moves[$from] = $to
        }
    }
    $hotPath = Resolve-AstralPlayerMappedPath 'Config/HotUpdate/assemblies.json' $moves
    $hotFile = $null
    if (-not $files.TryGetValue($hotPath, [ref]$hotFile)) { throw 'The Foundation hot assembly configuration is required.' }
    $config = Read-AstralPlayerJson $hotFile.fullPath
    $hotNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    if ($config['assemblies'] -isnot [array] -or $config['assemblies'].Count -eq 0) { throw 'Hot assembly list must be a nonempty array.' }
    foreach ($name in $config['assemblies']) {
        if ($name -isnot [string] -or -not $name -or -not $hotNames.Add($name)) { throw 'Hot assembly names must be unique, nonempty strings.' }
    }

    # Use nearest asmdef/asmref ownership, never a Modules or namespace heuristic.
    $owners = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $assemblyGuids = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    $guidPaths = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    $pluginAssets = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in $files.Values) {
        if ($file.path -notlike '*.meta') { continue }
        $metadata = [IO.File]::ReadAllText($file.fullPath)
        if ($metadata -match '(?m)^PluginImporter:') { [void]$pluginAssets.Add($file.path.Substring(0, $file.path.Length - 5)) }
        $match = [regex]::Match($metadata, '(?m)^guid:\s*([a-fA-F0-9]{32})\s*$')
        if (-not $match.Success) { continue }
        $guid = $match.Groups[1].Value
        $asset = $file.path.Substring(0, $file.path.Length - 5)
        $other = $null
        if ($guidPaths.TryGetValue($guid, [ref]$other) -and $other -cne $asset) { throw "Duplicate asset GUID '$guid' at '$asset' and '$other'." }
        $guidPaths[$guid] = $asset
    }
    foreach ($file in $files.Values) {
        if ($file.path -notlike '*.asmdef') { continue }
        $definition = Read-AstralPlayerJson $file.fullPath
        $name = [string]$definition['name']
        if (-not $name -or -not $names.Add($name)) { throw "Missing or duplicate assembly name at '$($file.path)'." }
        $directory = $file.path.Substring(0, $file.path.LastIndexOf('/'))
        if ($owners.ContainsKey($directory)) { throw "Multiple assembly owners in '$directory'." }
        $owners.Add($directory, $name)
        $meta = $null
        if ($files.TryGetValue($file.path + '.meta', [ref]$meta)) {
            $match = [regex]::Match([IO.File]::ReadAllText($meta.fullPath), '(?m)^guid:\s*([a-fA-F0-9]{32})\s*$')
            if ($match.Success) { $assemblyGuids[$match.Groups[1].Value] = $name }
        }
    }
    foreach ($file in $files.Values) {
        if ($file.path -notlike '*.asmref') { continue }
        $reference = [string](Read-AstralPlayerJson $file.fullPath)['reference']
        $name = '' # Unresolved ownership is native, so it can never create a hot exclusion.
        if ($reference -match '^GUID:([a-fA-F0-9]{32})$') {
            $resolved = $null
            if ($assemblyGuids.TryGetValue($Matches[1], [ref]$resolved)) { $name = $resolved }
        } elseif ($names.Contains($reference)) { $name = $reference }
        $directory = $file.path.Substring(0, $file.path.LastIndexOf('/'))
        if ($owners.ContainsKey($directory)) { throw "Multiple assembly owners in '$directory'." }
        $owners.Add($directory, $name)
    }
    $selected = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $queue = [Collections.Generic.Queue[string]]::new()
    $addFile = {
        param([string]$Path)
        $file = $null
        if ($files.TryGetValue($Path, [ref]$file) -and
            -not (Test-AstralPlayerHotSource $file.path $owners $hotNames) -and $selected.Add($file.path)) { $queue.Enqueue($file.path) }
    }
    $addAsset = {
        param([string]$Path)
        $Path = Resolve-AstralPlayerMappedPath $Path $moves
        if (Test-AstralPlayerGeneratedPath $Path) { return }
        if ($files.ContainsKey($Path)) { & $addFile $Path }
        elseif ([IO.Directory]::Exists((Join-Path $root $Path))) {
            foreach ($file in $files.Values) {
                if ($file.path.StartsWith($Path + '/', [StringComparison]::OrdinalIgnoreCase)) { & $addFile $file.path }
            }
        } else { throw "Referenced native asset is missing: '$Path'." }
        & $addFile ($Path + '.meta')
    }
    foreach ($file in $files.Values) {
        $path = $file.path
        $nativeRoot = $path -match '^Assets/Game/(Bootstrap|Core|Common)(/|\.meta$)'
        $package = $path -match '^(Packages|ProjectSettings|Config/HotUpdate)/' -or $path -match '^Config/(NameMap|SourceOrigins)\.json$' -or $path -eq 'Tools/dependencies.lock.json'
        $nativeBinary = $path -match '^Assets/(.*/)?Plugins(/|\.meta$)' -or
            $path -match '\.(bundle|framework)(/|\.meta$|$)' -or
            $path -match '\.(dll|so|dylib|a|lib|aar|jar|winmd|exe|bc|cpp|cxx|cc|c|h|hpp|m|mm|s|metal)(\.meta)?$'
        $code = $path -match '\.(cs|asmdef|asmref|rsp)(\.meta)?$' -or $path -match '(^|/)link\.xml(\.meta)?$'
        $resource = $path -match '^Assets/(.*/)?Resources(/|\.meta$)'
        if ($nativeRoot -or $package -or $nativeBinary -or $code -or $resource) { & $addFile $path }
    }
    foreach ($asset in $pluginAssets) { & $addAsset $asset }
    # Include all local package content outside the normal Unity project roots.
    foreach ($value in $manifest['dependencies'].Values) {
        if ([string]$value -notlike 'file:*') { continue }
        $localRoot = [IO.Path]::GetFullPath(([string]$value).Substring(5), (Join-Path $root 'Packages'))
        $localPath = [IO.Path]::GetRelativePath($root, $localRoot).Replace('\','/')
        foreach ($file in $files.Values) {
            if ($file.path.StartsWith($localPath + '/', [StringComparison]::OrdinalIgnoreCase)) { & $addFile $file.path }
        }
    }
    # HotUpdateBuilder replaces EditorBuildSettings.scenes with profile.ScenePath.
    # Its ordinary BattleScene entry is Yoo content, not an embedded player scene.
    # This helper is for Foundation; the native profile author is itself indexed,
    # so changes to its startup contract reject Hot and require a policy review.
    foreach ($scene in @('Assets/Game/Modules/Home/Scenes/GameHome.unity')) {
        $path = Resolve-AstralPlayerMappedPath $scene $moves
        if ($files.ContainsKey($path)) { & $addAsset $path }
    }
    $textExtensions = @('.meta','.unity','.prefab','.asset','.mat','.controller','.overridecontroller','.anim','.playable','.rendertexture','.spriteatlas','.spriteatlasv2','.terrainlayer','.json','.xml','.txt','.shader','.shadergraph','.shadersubgraph','.compute','.cginc','.hlsl','.glslinc','.lighting')
    $serializedExtensions = @('.unity','.prefab','.asset','.mat','.controller','.overridecontroller','.anim','.playable','.rendertexture','.spriteatlas','.spriteatlasv2','.terrainlayer','.lighting')
    # 先遍历实际会打入播放器的依赖，再补齐编辑器场景，以保持历史 Full 索引逐项不变。
    # 仅推迟编辑器场景列表中的这一条边。若启动场景、Resources 等也引用它，第一轮仍会完整遍历。
    $editorScene = $null
    while ($queue.Count -or $editorScene) {
        if (!$queue.Count) {
            if ($EmbeddedPaths) {
                $EmbeddedPaths.Value = [Collections.Generic.HashSet[string]]::new($selected, [StringComparer]::OrdinalIgnoreCase)
            }
            & $addAsset $editorScene
            $editorScene = $null
            continue
        }
        $path = $queue.Dequeue()
        $extension = [IO.Path]::GetExtension($path).ToLowerInvariant()
        if ($extension -notin $textExtensions) { continue }
        $text = [IO.File]::ReadAllText($files[$path].fullPath)
        if ($text.IndexOf([char]0) -ge 0) {
            if ($extension -in $serializedExtensions) { throw "Opaque native serialized asset requires explicit dependency review: '$path'." }
            continue
        }
        foreach ($match in [regex]::Matches($text, '\bguid["'']?\s*:\s*["'']?([a-fA-F0-9]{32})\b')) {
            $asset = $null
            # Builtin/registry GUIDs have no repository asset; manifest/lock pins
            # registry content. Known repository GUIDs must resolve to a real asset.
            if (!$guidPaths.TryGetValue($match.Groups[1].Value, [ref]$asset)) { continue }
            if ($path -ceq 'ProjectSettings/EditorBuildSettings.asset' -and
                $asset -ceq 'Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity' -and
                $text.Substring(0,$match.Index) -cmatch '\n +path: Assets/Game/Modules/BattleScene/Scenes/BattleScene\.unity\r?\n +\z') {
                $editorScene = $asset
                continue
            }
            & $addAsset $asset
        }
    }
    $paths = [string[]]@($selected)
    [Array]::Sort($paths, [StringComparer]::Ordinal)
    $entries = [Collections.Generic.List[object]]::new()
    foreach ($path in $paths) {
        $digest = (Get-FileHash -LiteralPath $files[$path].fullPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $entries.Add([pscustomobject]@{path=$path;sha256=$digest})
    }
    Write-Verbose ("Indexed {0} native input files, {1} repository GUIDs; unreferenced business resources are excluded." -f $entries.Count,$guidPaths.Count)
    return [pscustomobject]@{formatVersion=1;files=@($entries.ToArray())}
}

function Assert-AstralPlayerInputs {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$RepositoryRoot, [Parameter(Mandatory)][string]$IndexPath)
    $root = [IO.Path]::GetFullPath($RepositoryRoot)
    $indexFile = [IO.Path]::GetFullPath($IndexPath, $root)
    if (-not [IO.File]::Exists($indexFile)) { throw 'This baseline has no PlayerInputs.json. Run Full to establish verified native inputs.' }
    $index = Read-AstralPlayerJson $indexFile
    if ($index -isnot [Collections.IDictionary] -or $index['formatVersion'] -isnot [long] -and $index['formatVersion'] -isnot [int] -or
        $index['formatVersion'] -ne 1 -or $index['files'] -isnot [array] -or $index['files'].Count -eq 0) {
        throw 'Invalid PlayerInputs.json format. Run Full to establish verified native inputs.'
    }
    $old = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    $oldPaths = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $index['files']) {
        if ($entry -isnot [Collections.IDictionary] -or $entry['path'] -isnot [string] -or
            -not (Test-AstralPlayerRelativePath $entry['path']) -or $entry['sha256'] -isnot [string] -or
            $entry['sha256'] -cnotmatch '^[a-f0-9]{64}$' -or $old.ContainsKey($entry['path'])) { throw 'Unsafe or malformed native input entry. Run Full.' }
        $old.Add($entry['path'], $entry['sha256'])
        $oldPaths.Add($entry['path'], $entry['path'])
    }
    $embedded = $null
    $current = New-AstralPlayerInputIndex -RepositoryRoot $root -EmbeddedPaths ([ref]$embedded)
    $added = [Collections.Generic.List[string]]::new()
    $changed = [Collections.Generic.List[string]]::new()
    $remaining = [Collections.Generic.HashSet[string]]::new($old.Keys, [StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $current.files) {
        $hash = $null
        if (-not $old.TryGetValue($entry.path, [ref]$hash)) { $added.Add($entry.path); continue }
        [void]$remaining.Remove($entry.path)
        # Exact path spelling is part of the portable input identity.
        $oldPath = $oldPaths[$entry.path]
        if ($hash -cne $entry.sha256 -or $oldPath -cne $entry.path) { $changed.Add($entry.path) }
    }
    # 旧索引间接记录了 Yoo 战斗场景使用的神器表。只有该表独自变更、原始路径完全一致、
    # 且上方已证明原生依赖闭包不含它时，才可由热更资源交付。
    $catalog = 'Assets/Game/Modules/Home/Configs/ArtifactCatalog.json'
    if (!$added.Count -and !$remaining.Count -and $changed.Count -eq 1 -and $changed[0] -ceq $catalog -and
        $oldPaths[$catalog] -ceq $catalog -and $null -ne $embedded -and !$embedded.Contains($catalog)) {
        Write-Verbose 'Artifact catalog is referenced only through the editor battle scene.'
        return
    }
    if ($added.Count -or $changed.Count -or $remaining.Count) {
        $examples = @(@($added) + @($changed) + @($remaining) | Select-Object -First 8) -join ', '
        throw ("Native player inputs changed (added {0}, changed {1}, removed {2}): {3}. Run Full; Hot cannot reuse this mother package." -f $added.Count,$changed.Count,$remaining.Count,$examples)
    }
}
