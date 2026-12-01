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
$ErrorActionPreference='Stop'
$tokens=$null;$errors=$null
$source=Join-Path $PSScriptRoot 'Start-R41Trial.ps1.in'
$ast=[Management.Automation.Language.Parser]::ParseFile($source,[ref]$tokens,[ref]$errors)
if($errors){throw $errors}
$assignment=$ast.Find({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$friendly'},$true)
if(!$assignment){throw 'Startup diagnostic classification is missing'}
$classify=[scriptblock]::Create($assignment.Right.Extent.Text)
$cases=@(
 @('ASTRAL_MYSQL_PROCESS_EXECUTABLE_MISMATCH','数据库'),
 @('R38_RUNTIME_MYSQL_DATA_DIRECTORY_MISMATCH','数据库'),
 @('R38_MIGRATION_CHECKSUM_MISMATCH','数据库'),
 @('R41_SERVICE_UNOWNED_LISTENER','游戏端口'),
 @('R41_R36_DLL_HASH_MISMATCH','游戏端口'),
 @('R41_PACKAGE_FILES_MISSING','试玩未能启动')
)
foreach($case in $cases){$code=$case[0];$actual=& (Resolve-NamePath -Path $classify -Executable);if(!$actual.Contains($case[1])){throw "Diagnostic category failed: $code"}}
[ordered]@{status='passed';cases=$cases.Count;servicesTouched=$false}|ConvertTo-Json -Compress
