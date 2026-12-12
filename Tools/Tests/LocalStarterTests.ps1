#requires -Version 7.4
[CmdletBinding()]
param([Parameter(Mandatory)][string]$StarterPath,[string]$ReportRoot)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$StarterPath=[IO.Path]::GetFullPath($StarterPath,$projectRoot)
if(!$ReportRoot){$ReportRoot=Join-Path $projectRoot '.artifacts/StartupFixDec12/Tests'}
$ReportRoot=[IO.Path]::GetFullPath($ReportRoot,$projectRoot)
if(!$ReportRoot.StartsWith($projectRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Use an explicit workspace test output.'}
$run=Join-Path $ReportRoot ('Run'+[guid]::NewGuid().ToString('N').Substring(0,12))
$null=New-Item -ItemType Directory -Path $run -Force
$sourceBytes=[IO.File]::ReadAllBytes($StarterPath)
$sourceSha=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($sourceBytes)).ToLowerInvariant()
[IO.File]::WriteAllBytes((Join-Path $run 'SourceUnderTest.ps1'),$sourceBytes)
$sourceText=[Text.Encoding]::UTF8.GetString($sourceBytes)
$tokens=$null;$parseErrors=$null
$ast=[Management.Automation.Language.Parser]::ParseInput($sourceText,[ref]$tokens,[ref]$parseErrors)
if($parseErrors.Count){throw 'The actual starter source does not parse.'}
$definitions=@($ast.FindAll({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst]},$true))
if(@($definitions|Where-Object Name -EQ 'Verify-ReleaseClosure').Count -ne 1){throw 'Expected one real release preflight function.'}
# Import definitions only. The starter's process, credential and database main block is never invoked.
. ([scriptblock]::Create(($definitions.Extent.Text -join "`n")))
$results=[Collections.Generic.List[object]]::new()
$rsa=[Security.Cryptography.RSA]::Create(2048)
$public=$rsa.ExportParameters($false)
$fixtureNumber=0
$timer=[Diagnostics.Stopwatch]::StartNew();$budget=180.0
$VerifyOnly=$false
function FixtureDigest([string]$path){(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
function FixtureJson([string]$path,$value){[IO.File]::WriteAllText($path,(($value|ConvertTo-Json -Depth 14 -Compress)+"`n"),[Text.UTF8Encoding]::new($false))}
function SignFixture {
    FixtureJson $script:manifestPath @{version=$script:manifestVersion;protocolVersion=$script:manifestProtocol;schemaVersion=$script:manifestSchema;files=@($script:rows)}
    [IO.File]::WriteAllBytes($script:signaturePath,$rsa.SignData([IO.File]::ReadAllBytes($script:manifestPath),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1))
    $script:signed.manifestSha256=FixtureDigest $script:manifestPath
    $script:signed.signatureSha256=FixtureDigest $script:signaturePath
}
function NewFixture {
    $script:fixtureNumber++
    $script:repo=Join-Path $run ('Case'+$script:fixtureNumber)
    $script:release=Join-Path $script:repo '.artifacts/releases/ReleaseA'
    $keyRoot=Join-Path $script:repo '.artifacts/keys/foundation-dev'
    $baselineRoot=Join-Path $script:repo '.artifacts/Baseline'
    $null=New-Item -ItemType Directory -Path $script:release,$keyRoot,$baselineRoot -Force
    FixtureJson (Join-Path $keyRoot 'public.json') @{modulus=[Convert]::ToBase64String($public.Modulus);exponent=[Convert]::ToBase64String($public.Exponent)}
    $script:identityPath=Join-Path $script:release 'ReplayIdentity.json'
    $script:identity=@{archiveId=('a'*32);baselineId=('b'*32);packageVersion='foundation-72';presentationContract=1;platform='StandaloneWindows64';architecture='x64'}
    FixtureJson $script:identityPath $script:identity
    $script:baselinePath=Join-Path $baselineRoot 'player-baseline.json'
    $script:baseline=@{baselineId=('b'*32);appVersion='0.3.0';platform='StandaloneWindows64';architecture='x64';requiresDownloadedContent=$true;contentVersion=0}
    FixtureJson $script:baselinePath $script:baseline
    $script:payloadPath=Join-Path $script:release 'Payload.bytes'
    [IO.File]::WriteAllBytes($script:payloadPath,[byte[]](1,2,3,4))
    $script:rows=@($script:identityPath,$script:payloadPath)|ForEach-Object{[ordered]@{path=(Split-Path $_ -Leaf);size=[long](Get-Item -LiteralPath $_).Length;sha256=(FixtureDigest $_)}}
    $script:manifestPath=Join-Path $script:release 'manifest.json'
    $script:signaturePath=Join-Path $script:release 'manifest.sig'
    $script:manifestVersion=72;$script:manifestProtocol=1;$script:manifestSchema=3
    $script:signed=[pscustomobject]@{release=$script:release;baselinePath=$script:baselinePath;manifestSha256=('0'*64);signatureSha256=('0'*64);
        baselineSha256=(FixtureDigest $script:baselinePath);archiveId=('a'*32);baselineId=('b'*32);appVersion='0.3.0';contentVersion=72}
    $script:timer=[Diagnostics.Stopwatch]::StartNew();$script:budget=180.0;$script:VerifyOnly=$false
    SignFixture
}
function Require([bool]$condition,[string]$message){if(!$condition){throw $message}}
function Rejects([scriptblock]$body){
    $rejected=$false
    try{$null=& $body}catch{$rejected=$true}
    Require $rejected 'Invalid signed input unexpectedly passed.'
}
function RunCase([string]$name,[scriptblock]$body){
    $watch=[Diagnostics.Stopwatch]::StartNew()
    try{NewFixture;$null=& $body;$results.Add([ordered]@{name=$name;status='Passed';seconds=$watch.Elapsed.TotalSeconds})}
    catch{$results.Add([ordered]@{name=$name;status='Failed';seconds=$watch.Elapsed.TotalSeconds;error=$_.Exception.Message})}
}
try{
    RunCase 'NormalAllowsUnrequestedSameLengthMutation' {
        [IO.File]::WriteAllBytes($payloadPath,[byte[]](4,3,2,1))
        $reply=Verify-ReleaseClosure $signed
        Require ($reply.validationMode -ceq 'SignedMetadataOnDemand' -and $reply.payloadHashesVerified -eq $false) 'Normal startup must explicitly report metadata/on-demand verification.'
    }
    RunCase 'NormalCleanReportsMetadataOnly' {
        $reply=Verify-ReleaseClosure $signed
        Require ($reply.validationMode -ceq 'SignedMetadataOnDemand' -and $reply.payloadHashesVerified -eq $false) 'Normal startup incorrectly claims a full payload audit.'
        Require ($reply.files -eq 2 -and $reply.bytes -gt 4) 'Manifest accounting differs.'
    }
    RunCase 'FullCleanReportsAllPayloadHashes' {
        $script:VerifyOnly=$true;$reply=Verify-ReleaseClosure $signed
        Require ($reply.validationMode -ceq 'FullPayload' -and $reply.payloadHashesVerified -eq $true) 'Explicit full audit did not report its actual scope.'
    }
    RunCase 'FullRejectsUnrequestedSameLengthMutation' {
        $script:VerifyOnly=$true;[IO.File]::WriteAllBytes($payloadPath,[byte[]](4,3,2,1))
        Rejects {Verify-ReleaseClosure $signed}
    }
    RunCase 'NormalRejectsIdentityWhitespaceMutation' {
        $bytes=[IO.File]::ReadAllBytes($identityPath);$bytes[-1]=32;[IO.File]::WriteAllBytes($identityPath,$bytes)
        Require ((Get-Content -LiteralPath $identityPath -Raw|ConvertFrom-Json).archiveId -ceq $signed.archiveId) 'Mutation changed semantic fields.'
        Rejects {Verify-ReleaseClosure $signed}
    }
    RunCase 'NormalRejectsMissingIdentity' {[IO.File]::Delete($identityPath);Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsUnsignedIdentity' {$script:rows=@($rows|Where-Object {$_.path -cne 'ReplayIdentity.json'});SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsWrongIdentityEntryHash' {$rows[0].sha256='0'*64;SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsManifestReceiptDigest' {$signed.manifestSha256='0'*64;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsSignatureReceiptDigest' {$signed.signatureSha256='0'*64;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsBadRsaWithUpdatedDigest' {
        $bytes=[IO.File]::ReadAllBytes($signaturePath);$bytes[0]=$bytes[0] -bxor 1;[IO.File]::WriteAllBytes($signaturePath,$bytes)
        $signed.signatureSha256=FixtureDigest $signaturePath;Rejects {Verify-ReleaseClosure $signed}
    }
    RunCase 'NormalRejectsForeignRsaWithUpdatedDigest' {
        $foreign=[Security.Cryptography.RSA]::Create(2048)
        try{[IO.File]::WriteAllBytes($signaturePath,$foreign.SignData([IO.File]::ReadAllBytes($manifestPath),[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1))}finally{$foreign.Dispose()}
        $signed.signatureSha256=FixtureDigest $signaturePath;Rejects {Verify-ReleaseClosure $signed}
    }
    RunCase 'NormalRejectsDuplicatePath' {$script:rows=@($rows)+@($rows[1]);SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsCaseCollision' {$script:rows=@($rows)+@(@{path='PAYLOAD.bytes';sha256=$rows[1].sha256;size=$rows[1].size});SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    foreach($badPath in @('../Escape.bytes','C:/Escape.bytes','Bad\Payload.bytes','Bad//Payload.bytes','Bad%20Payload.bytes',('Bad/'+[char]0x4e2d+'.bytes'))){
        $casePath=$badPath
        RunCase ('NormalRejectsUnsafePath'+$fixtureNumber) {$rows[1].path=$casePath;SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    }
    RunCase 'NormalRejectsNegativeLength' {$rows[1].size=[long]-1;SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsOversizedLength' {$rows[1].size=[long](8GB+1);SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsInvalidShaSyntax' {$rows[1].sha256='z'*64;SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsWrongManifestVersion' {$script:manifestVersion=71;SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsWrongProtocol' {$script:manifestProtocol=2;SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsWrongSchema' {$script:manifestSchema=2;SignFixture;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsWrongBaselineDigest' {$signed.baselineSha256='0'*64;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsWrongBaselineWithUpdatedDigest' {$baseline.appVersion='0.2.2';FixtureJson $baselinePath $baseline;$signed.baselineSha256=FixtureDigest $baselinePath;Rejects {Verify-ReleaseClosure $signed}}
    RunCase 'NormalRejectsBaselineOutsideArtifacts' {
        $outside=Join-Path $repo 'player-baseline.json';[IO.File]::WriteAllBytes($outside,[IO.File]::ReadAllBytes($baselinePath))
        $signed.baselinePath=$outside;Rejects {Verify-ReleaseClosure $signed}
    }
    RunCase 'NormalRejectsReleaseOutsideNamespace' {$signed.release=Join-Path $repo '.artifacts/Other/ReleaseA';Rejects {Verify-ReleaseClosure $signed}}
    if($IsWindows){
        RunCase 'NormalRejectsReleaseJunction' {
            $linked=Join-Path $repo '.artifacts/releases/Linked'
            $null=New-Item -ItemType Junction -Path $linked -Target $release
            $signed.release=$linked;Rejects {Verify-ReleaseClosure $signed}
        }
    }
}finally{$rsa.Dispose()}
$failed=@($results|Where-Object status -EQ 'Failed').Count
$receipt=[ordered]@{status=if($failed){'Failed'}else{'Passed'};starter=$StarterPath;starterSha256=$sourceSha;tests=$results.Count;
    passed=($results.Count-$failed);failed=$failed;cases=$results;realRsa=$true;privateKeyPersisted=$false;functionsImportedOnly=$true;
    servicesStarted=$false;databaseAccessed=$false;networkAccessed=$false;reportRoot=$run;completedUtc=[DateTime]::UtcNow.ToString('o')}
$receiptPath=Join-Path $run 'Completion.json'
FixtureJson $receiptPath $receipt
@{status=$receipt.status;tests=$results.Count;passed=$receipt.passed;failed=$failed;report=$receiptPath;starterSha256=$sourceSha}|ConvertTo-Json
if($failed){exit 1}
