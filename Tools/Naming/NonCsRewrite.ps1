param([string]$NameScanFile, [string]$NameMapFile, [string]$NameRepositoryRoot)

# Dot-source for native PowerShell I/O boundaries; invoke with NameScanFile to
# produce read-only AST edits. No business IDs or source names are transformed.
$script:NamePathRoot = if ($NameRepositoryRoot) { [IO.Path]::GetFullPath($NameRepositoryRoot) } else { [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..')) }
$script:NamePathStamp = $null
$script:NamePathData = $null
$script:NamePathForward = $null
$script:NamePathReverse = $null
$script:NameSourceLookup = $null

function Get-NamePathData {
    $file = Join-Path $script:NamePathRoot 'Config/NameMap.json'
    if (-not [IO.File]::Exists($file)) { $script:NamePathData = $null; $script:NamePathStamp = $null; return $null }
    $info = [IO.FileInfo]::new($file)
    $stamp = "$($info.LastWriteTimeUtc.Ticks):$($info.Length)"
    if ($stamp -cne $script:NamePathStamp) {
        $data = [IO.File]::ReadAllText($file) | ConvertFrom-Json
        $forward = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
        $reverse = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
        $sourceLookup = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
        $from = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        $to = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        if ($null -eq $data.PathMoves) { throw 'Invalid NameMap PathMoves array.' }
        foreach ($row in @($data.PathMoves)) {
            foreach ($value in @($row.From,$row.To)) {
                if ([string]::IsNullOrEmpty($value) -or $value -match '[\\:]|^/|(^|/)\.\.?(/|$)|//' -or $value.EndsWith('/')) { throw 'Invalid project-relative NameMap path; cannot escape project.' }
            }
            if (-not $from.Add($row.From) -or -not $to.Add($row.To)) { throw 'Ambiguous NameMap path.' }
            $forward.Add($row.From,$row.To); $reverse.Add($row.To,$row.From)
        }
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $sourceNames = $data.PSObject.Properties['SourceNames']
        if ($null -ne $sourceNames -and $null -ne $sourceNames.Value) { foreach ($row in @($sourceNames.Value)) { if ([string]::IsNullOrEmpty($row.Name) -or [string]::IsNullOrEmpty($row.Source) -or -not $names.Add($row.Name)) { throw 'Invalid or ambiguous source name.' }; $sourceLookup.Add($row.Name,$row.Source) } }
        $script:NamePathData = $data
        $script:NamePathForward=$forward; $script:NamePathReverse=$reverse; $script:NameSourceLookup=$sourceLookup
        $script:NamePathStamp = $stamp
    }
    return $script:NamePathData
}

function Find-NameMappedPath([string]$Value,[bool]$Reverse) {
    $lookup=if($Reverse){$script:NamePathReverse}else{$script:NamePathForward}
    $prefix=$Value; $mapped=''
    while($prefix){
        if($lookup.TryGetValue($prefix,[ref]$mapped)){return $mapped+$Value.Substring($prefix.Length)}
        $cut=$prefix.LastIndexOf('/');if($cut -lt 0){break};$prefix=$prefix.Substring(0,$cut)
    }
    return $Value
}

function Find-NamePath([string]$Value, [object[]]$Rows, [bool]$Reverse) {
    $best = ''; $target = $Value
    foreach ($row in $Rows) {
        $from = if ($Reverse) { [string]$row.To } else { [string]$row.From }
        $to = if ($Reverse) { [string]$row.From } else { [string]$row.To }
        if ($Value -ceq $from) { return $to }
        if ($Value.StartsWith($from + '/', [StringComparison]::Ordinal) -and $from.Length -gt $best.Length) {
            $best = $from; $target = $to + $Value.Substring($from.Length)
        }
    }
    return $target
}

function Assert-NameWritePath([string]$Result,[bool]$Entry=$false) {
    $current = [IO.Path]::GetPathRoot($Result)
    foreach ($part in $Result.Substring($current.Length).Split([IO.Path]::DirectorySeparatorChar)) {
        $current = Join-Path $current $part
        if (-not [IO.File]::Exists($current) -and -not [IO.Directory]::Exists($current)) { break }
        if (([IO.File]::GetAttributes($current) -band [IO.FileAttributes]::ReparsePoint) -and -not ($Entry -and $current -ceq $Result)) { throw "Write refuses symlink or junction: $current" }
    }
    if (-not $Entry -and [IO.File]::Exists($Result) -and (Get-Item -LiteralPath $Result -Force).LinkType -eq 'HardLink') { throw "Write refuses hardlink: $Result" }
}

function Resolve-NamePath {
    param([object]$Path, [switch]$Write, [switch]$Original, [switch]$Executable, [switch]$Entry)
    if ($Path -is [Array]) { return @($Path | ForEach-Object { Resolve-NamePath -Path $_ -Write:$Write -Original:$Original -Executable:$Executable -Entry:$Entry }) }
    if ($null -eq $Path -or $Path -isnot [string]) { return $Path }
    $flat = $Path.Replace('\', '/')
    if ($flat -match '^(?i:Env|Variable|Function|Alias|Registry|HKLM|HKCU):') { return $Path }
    if ($flat -match '^(?i:D:/sevenepic)(?:/|$)') {
        if ($Write) { throw 'D:/sevenepic is a read-only source.' }
        return $Path
    }
    if ($Executable -and -not $Write -and $flat -notmatch '[/\\:]') { return $Path }
    $absolute = [IO.Path]::GetFullPath($Path)
    if ($Write) { Assert-NameWritePath $absolute $Entry }
    $prefix = $script:NamePathRoot.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if (-not $absolute.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { return $Path }
    $relative = $absolute.Substring($prefix.Length).Replace('\', '/')
    $meta = $relative.EndsWith('.meta', [StringComparison]::Ordinal)
    $owner = if ($meta) { $relative.Substring(0, $relative.Length - 5) } else { $relative }
    $data = Get-NamePathData
    if ($null -eq $data) { return $Path }
    $logical = Find-NameMappedPath $owner $true
    $mapped = if ($Original) { $logical } else { Find-NameMappedPath $logical $false }
    if ($Write) {
        $leaf = ($mapped -split '/')[-1]
        $base = [IO.Path]::GetFileNameWithoutExtension($leaf)
        $fixed = @('AGENTS.md','README.md','LICENSE','Dockerfile','NuGet.config','__init__.py','global.json','launchSettings.json','manifest.json','package.json','package-lock.json','packages-lock.json','packages.lock.json','link.xml','csc.rsp','mcs.rsp','boot.config','Directory.Build.props','Directory.Build.targets','Directory.Packages.props')
        $special = @('Assets','Editor','Resources','StreamingAssets','Gizmos','Plugins','Editor Default Resources','EditorDefaultResources','Android','iOS','WSA','WebGLTemplates','.github','workflows')
        # Optional registry arrays must also be safe in strict signing callers.
        $preservedPaths = $data.PSObject.Properties['PreservedPaths']
        $nodePreserved = $data.PSObject.Properties['NodePreserved']
        $contract = $leaf -cin $fixed -or ($null -ne $preservedPaths -and $mapped -cin @($preservedPaths.Value)) -or $leaf -match '(?i)\.(cs|csproj|sln|asmdef|asmref|dll|pdb)(\.bytes)?$' -or $mapped -match '/Migrations/.*\.sql$|^Config/Schema/|^Config/luban.conf$' -or ($mapped.EndsWith('.prefab') -and $null -ne $nodePreserved -and $base -cin @($nodePreserved.Value))
        $cache = $mapped -match '(^|/)(\.artifacts|\.tools|Library|Temp|Logs|obj|bin|__pycache__)(/|$)'
        $badDirectory = @($mapped -split '/' | Select-Object -SkipLast 1 | Where-Object { $_ -cnotmatch '^[A-Z][A-Za-z0-9]{0,19}$' -and $_ -cnotin $special }).Count -gt 0
        if (-not $contract -and -not $cache -and ($base -cnotmatch '^[A-Z][A-Za-z0-9]{0,19}$' -or $badDirectory)) { throw "Unmapped noncanonical project output; extend persistent NameMap first: $mapped" }
    }
    if ($meta) { $mapped += '.meta' }
    $result = Join-Path $script:NamePathRoot $mapped
    if ($Write) { Assert-NameWritePath $result $Entry }
    return $result
}

function Get-NameSourceName([string]$Name) {
    $data = Get-NamePathData
    $source=''
    if ($data -and $script:NameSourceLookup.TryGetValue($Name,[ref]$source)) { return $source }
    return $Name
}

function Get-NameChildItem {
    [CmdletBinding()]
    param([Parameter(Position=0)][string[]]$Path, [string[]]$LiteralPath,
          [string]$Filter, [string[]]$Include, [string[]]$Exclude,
          [switch]$File, [switch]$Directory, [switch]$Recurse, [switch]$Force)
    $options = @{ Recurse=$Recurse; Force=$Force; File=$File; Directory=$Directory }
    if ($LiteralPath) { $options.LiteralPath=@($LiteralPath | ForEach-Object { Resolve-NamePath $_ }) }
    elseif ($Path) { $options.Path=@($Path | ForEach-Object { Resolve-NamePath $_ }) }
    foreach ($item in (Microsoft.PowerShell.Management\Get-ChildItem @options)) {
        $logicalName = Split-Path -Leaf (Resolve-NamePath -Path $item.FullName -Original)
        if ($Filter -and $logicalName -notlike $Filter) { continue }
        if ($Include -and -not @($Include | Where-Object { $logicalName -like $_ }).Count) { continue }
        if ($Exclude -and @($Exclude | Where-Object { $logicalName -like $_ }).Count) { continue }
        $item
    }
}

function Get-NameBootstrapText([string]$Relative) {
    $template=@'
# AstralOath naming bootstrap
. (& {
    $__nameDirect = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '@RELATIVE@'))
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
'@
    return $template.Replace('@RELATIVE@',$Relative.Replace("'","''"))
}

if ($NameScanFile) {
    if ([IO.File]::ReadAllText($NameScanFile).Contains('# AstralOath naming bootstrap')) {
        [ordered]@{Edits=@();Review=@([ordered]@{Reason='AlreadyInstrumentedReviewOnly'})}|ConvertTo-Json -Depth 5 -Compress
        return
    }
    $tokens = $null; $errors = $null
    $tree = [Management.Automation.Language.Parser]::ParseFile($NameScanFile, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw ($errors | Out-String) }
    $edits = [Collections.Generic.List[object]]::new(); $review = [Collections.Generic.List[object]]::new()
    function Add-NameBoundary($Expression, [bool]$Write, [bool]$Executable = $false, [bool]$Entry = $false) {
        if ($null -eq $Expression) { return }
        $text = $Expression.Extent.Text
        $after = '(Resolve-NamePath -Path ' + $text + $(if ($Write) { ' -Write' } else { '' }) + $(if ($Executable) { ' -Executable' } else { '' }) + $(if ($Entry) { ' -Entry' } else { '' }) + ')'
        $edits.Add([ordered]@{ Start = $Expression.Extent.StartOffset; End = $Expression.Extent.EndOffset; Before = $text; After = $after; Reason = 'NativePowerShellIO'; Line = $Expression.Extent.StartLineNumber })
    }
    $read = @('Get-Content', 'Get-Item', 'Get-ChildItem', 'Test-Path', 'Get-FileHash', 'Resolve-Path', 'Import-Csv')
    $write = @('Set-Content', 'Add-Content', 'Out-File', 'New-Item', 'Remove-Item', 'Export-Csv')
    foreach ($command in $tree.FindAll({ param($node) $node -is [Management.Automation.Language.CommandAst] }, $true)) {
        $name = $command.GetCommandName()
        if ($name -in @('Copy-Item', 'Move-Item') -or $name -in $read -or $name -in $write) {
            $elements = $command.CommandElements
            $parameters = (Get-Command -Name $name -CommandType Cmdlet -ErrorAction Stop).Parameters
            $positional = [Collections.Generic.List[object]]::new()
            $namedPath = $false; $namedDestination = $false
            for ($i = 1; $i -lt $elements.Count; $i++) {
                if ($elements[$i] -is [Management.Automation.Language.CommandParameterAst]) {
                    $parameter = $elements[$i].ParameterName
                    $parameterInfo = $parameters[$parameter]
                    $expression = $elements[$i].Argument
                    if (-not $expression -and $parameterInfo -and $parameterInfo.ParameterType -ne [Management.Automation.SwitchParameter] -and $i + 1 -lt $elements.Count -and $elements[$i + 1] -isnot [Management.Automation.Language.CommandParameterAst]) { $i++; $expression = $elements[$i] }
                    if ($parameter -in @('Path', 'LiteralPath', 'Destination', 'OutFile', 'FilePath')) {
                        Add-NameBoundary $expression ($name -in $write -or $parameter -in @('Destination', 'OutFile', 'FilePath') -or $name -eq 'Move-Item') $false ($name -in @('Remove-Item','Move-Item'))
                        if ($parameter -in @('Path','LiteralPath')) { $namedPath = $true } else { $namedDestination = $true }
                    } elseif ($parameter -in @('Filter','Include','Exclude') -and $name -eq 'Get-ChildItem') { $review.Add([ordered]@{ Line = $command.Extent.StartLineNumber; Reason = 'PhysicalEnumerationPatternNeedsLogicalReview'; Expression = $command.Extent.Text }) }
                    elseif (-not $parameterInfo) { $review.Add([ordered]@{ Line = $command.Extent.StartLineNumber; Reason = 'UnknownCmdletParameterNeedsReview'; Expression = $parameter }) }
                } else { $positional.Add($elements[$i]) }
            }
            if (-not $namedPath -and $positional.Count) { Add-NameBoundary $positional[0] ($name -in $write -or $name -eq 'Move-Item') $false ($name -in @('Remove-Item','Move-Item')) }
            if ($name -in @('Copy-Item','Move-Item') -and -not $namedDestination -and $positional.Count -gt 1) { Add-NameBoundary $positional[1] $true $false ($name -eq 'Move-Item') }
        }
        if ($command.InvocationOperator.ToString() -in @('Ampersand', 'Dot') -and $command.CommandElements.Count) {
            Add-NameBoundary $command.CommandElements[0] $false $true
            if ($command.CommandElements.Count -gt 1) { $review.Add([ordered]@{ Line = $command.Extent.StartLineNumber; Reason = 'NativeProcessArgumentsNeedReview'; Expression = $command.Extent.Text }) }
        }
    }
    foreach ($call in $tree.FindAll({ param($node) $node -is [Management.Automation.Language.InvokeMemberExpressionAst] }, $true)) {
        $member = $call.Member.Extent.Text.Trim("'", '"')
        if ($call.Static -and $call.Expression.Extent.Text -match '(?i)(?:IO\.)?(?:File|Directory)\]$' -and $call.Arguments.Count) {
            if ($member -match '^(?:Read|Exists|Get|Enumerate)' -or $member -eq 'OpenRead') { Add-NameBoundary $call.Arguments[0] $false }
            elseif ($member -match '^(?:Write|Append|Create|Delete)' -or $member -eq 'OpenWrite') { Add-NameBoundary $call.Arguments[0] $true $false ($member -eq 'Delete') }
            elseif ($member -in @('Copy', 'Move') -and $call.Arguments.Count -ge 2) { Add-NameBoundary $call.Arguments[0] ($member -eq 'Move') $false ($member -eq 'Move'); Add-NameBoundary $call.Arguments[1] $true $false ($member -eq 'Move') }
            elseif ($member -eq 'Replace') { foreach($arg in $call.Arguments | Select-Object -First 3) { Add-NameBoundary $arg $true $false $true } }
            elseif ($member -eq 'Open' -and $call.Arguments.Count -ge 3) { Add-NameBoundary $call.Arguments[0] ($call.Arguments[2].Extent.Text -notmatch "(?:'Read'|::Read)$") }
        }
    }
    foreach ($member in $tree.FindAll({ param($node) $node -is [Management.Automation.Language.MemberExpressionAst] }, $true)) {
        if ($member.Member.Extent.Text -in @('BaseName', 'Name')) { $review.Add([ordered]@{ Line = $member.Extent.StartLineNumber; Reason = 'SourceIdentityMemberRequiresTypeReview'; Expression = $member.Extent.Text }) }
    }
    $planData = [IO.File]::ReadAllText($NameMapFile) | ConvertFrom-Json
    $scriptRelative = $NameScanFile.Substring($script:NamePathRoot.TrimEnd('\','/').Length + 1).Replace('\','/')
    $targetRelative = Find-NamePath $scriptRelative @($planData.PathMoves) $false
    $targetParent = Split-Path (Join-Path $script:NamePathRoot $targetRelative) -Parent
    $baseUri = [Uri]::new($targetParent.TrimEnd('\','/') + '/')
    $helperUri = [Uri]::new((Join-Path $script:NamePathRoot 'Tools/Naming/NonCsRewrite.ps1'))
    $helperRelative = [Uri]::UnescapeDataString($baseUri.MakeRelativeUri($helperUri).ToString())
    $bootstrap = (Get-NameBootstrapText $helperRelative) + "`r`n"
    $insert = if ($tree.ParamBlock) { $tree.ParamBlock.Extent.EndOffset } else { 0 }
    if ($insert) { $bootstrap = "`r`n" + $bootstrap }
    if ($edits.Count) { $edits.Add([ordered]@{ Start = $insert; End = $insert; Before = ''; After = $bootstrap; Reason = 'NativePathHelper'; Line = 1 }) }
    [ordered]@{ Edits = @($edits); Review = @($review) } | ConvertTo-Json -Depth 12 -Compress
}
