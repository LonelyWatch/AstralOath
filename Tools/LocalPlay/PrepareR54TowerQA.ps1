#requires -Version 7.4
param([Parameter(Mandatory)][ValidateSet('win','loss','opening-loss')][string]$Outcome,[switch]$CheckOpening,[ValidateSet(54,55,56,57,58,59)][int]$ContentVersion=54)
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
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$name=@{win='TowerQAWin';loss='TowerQALoss';'opening-loss'='TowerQAOpeningLoss'}[$Outcome]+$ContentVersion
$port=@{54=7853;55=7855;56=7866;57=7867;58=7867;59=7868}[$ContentVersion]
$private=Join-Path $repo ".artifacts/arena-r$ContentVersion/private"
[IO.Directory]::CreateDirectory((Resolve-NamePath -Path $private -Write))|Out-Null
$file=Join-Path $private "$name.clixml"
if(!(Test-Path (Resolve-NamePath -Path $file))){
    $identity=Invoke-RestMethod "http://127.0.0.1:$port/api/arena/sessions" -Method Post -ContentType 'application/json' -Body (@{displayName=$name;avatarId='c1001'}|ConvertTo-Json) -NoProxy
    if($identity.player.displayName -cne $name){throw 'Guest identity mismatch.'}
    [pscredential]::new($identity.player.id,(ConvertTo-SecureString $identity.token -AsPlainText -Force))|Export-Clixml -LiteralPath $file
}
$credential=Import-Clixml -LiteralPath $file
$env:ASTRAL_TOWER_QA_PLAYER_ID=$credential.UserName
$env:ASTRAL_TOWER_QA_TOKEN=$credential.GetNetworkCredential().Password
try{
    $argsList=@((Resolve-NamePath -Path (Join-Path $PSScriptRoot 'R54TowerQA.py')),$Outcome,$ContentVersion)
    if($CheckOpening){$argsList+='--opening'}
    & (Resolve-NamePath -Path (Join-Path $repo '.tools/python/cpython-3.12.12-windows-x86_64-none/python.exe') -Executable) @argsList
    if($LASTEXITCODE){throw "Isolated $Outcome fixture validation failed."}
}finally{Remove-Item (Resolve-NamePath -Path Env:ASTRAL_TOWER_QA_PLAYER_ID,Env:ASTRAL_TOWER_QA_TOKEN -Write -Entry)}
