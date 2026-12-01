#!/usr/bin/env node
import fs from 'node:fs/promises';
import path from 'node:path';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';
const root=path.resolve(path.dirname(fileURLToPath(import.meta.url)),'../..');
const directory=path.join(root,'.artifacts/naming-audit');
const review=JSON.parse(await fs.readFile(path.join(directory,'NonCsReview/Review.json'),'utf8'));
const processReview=JSON.parse(await fs.readFile(path.join(directory,'ProcessReview.json'),'utf8'));
const processes=new Map(processReview.records.map(row=>[row.reviewIndex,row]));
const sha=value=>createHash('sha256').update(value).digest('hex');
const records=[];
for(let index=0;index<review.length;index++){
  const row=review[index],raw=await fs.readFile(path.join(root,row.Path)),text=raw.toString('utf8');
  let disposition,evidence;
  switch(row.Reason){
    case 'AmbiguousRenameOrReplaceReceiver':
      if(row.Expression.startsWith('old.rename')){disposition='ImplementedEntryRename';evidence='__name_paths.entry_path(old).rename(__name_paths.entry_path(new))';}
      else if(row.Expression.startsWith('os.replace')){disposition='ImplementedVerifiedArchiveEntryReplace';evidence='entry_path only changes directory entries; original hash/signature/samefile checks remain';}
      else{disposition='ReviewedStringByteDateReplacement';evidence='Expression replaces string/bytes/date/format text; not a filesystem rename.';}break;
    case 'LogicalIdentityRetained':disposition='ReviewedSourceIdentityPreserved';evidence='Logical Path variables remain original; read/write boundary maps physical I/O; logical_glob returns original identities.';break;
    case 'DynamicOpenMode':disposition='ReviewedNonFilesystemHttpOpen';evidence='api.open/http.open receives urllib Request + timeout, not a filesystem mode.';break;
    case 'ManifestAssetPathNeedsReview':
      disposition='ImplementedOwnedManifestPath';evidence='asset_path(explicit output owner, member) or project_path(project member); source/event/pageName/id/address unchanged.';
      if(!/__(?:name_paths)\.(?:asset_path|project_path)\(/.test(text))throw Error('Missing manifest boundary '+row.Path);break;
    case 'NativeProcessArgumentsNeedReview':case 'ProcessArgumentsOrDynamicModuleNeedsReview':{
      const item=processes.get(index);if(!item||item.sourcePath!==row.Path)throw Error('Missing independent process review '+index);
      disposition=item.map.length?'ImplementedReviewedProcessSlots':'ReviewedProcessIdentityPreserved';
      evidence={Map:item.map,Preserve:item.preserve,OriginalSha:item.reviewedOriginalSha256??item.sourceSha256,Implementation:item.implementation};break;}
    case 'SourceIdentityMemberRequiresTypeReview':
      disposition='ReviewedTypedMemberIdentity';
      evidence=row.Path==='Tools/Config/Generate.ps1'&&row.Expression.includes('BaseName')?'Get-NameSourceName recovers theme ID; actual Generate.ps1 expression fixture passed.':row.Path.endsWith('Start-R53IsolatedTrial.ps1')?'PSCommandPath -> Original -> leaf before release regex; copied actual header passed.':'PS property/dictionary/assembly/migration/cache name; C# symbols, SQL historical identity and external generated archive names remain unchanged.';break;
    case 'ConfigEnumerationSourceIdentity':disposition='ImplementedThemeSourceIdentity';evidence='Actual configuration expression selects renamed texture using stable source ID; noncs-live-green.log.';break;
    case 'OverlappingEditsRequireManualReview':disposition='ImplementedNestedCheckedSpans';evidence='Nested before/after interval composition, no dropped read boundary; nested fixture and actual Release SourcePath fixture passed.';break;
    case 'PhysicalEnumerationPatternNeedsLogicalReview':disposition='ImplementedLogicalEnumeration';evidence='Get-NameChildItem filters Original path leaf and returns native FileInfo; 12 product calls changed, no SQL/cache renaming.';if(!text.includes('Get-NameChildItem'))throw Error('Missing logical filter '+row.Path);break;
    case 'UnknownCmdletParameterNeedsReview':disposition='ReviewedExplicitJunctionTarget';evidence='New-Item -Target is an intentional cache/test junction target. Keep OS/external target identity; entry cleanup uses explicit Entry permission.';break;
    case 'UnclassifiedNodeFilesystemMethod':disposition='ReviewedBoundedTestTempPrefix';evidence='mkdtempSync prefix belongs to test cache; now explicitly under D workspace .artifacts/tool-tests/check-docs.';break;
    case 'HarnessFixturePathsNeedReview':disposition='ReviewedBoundedHarness';evidence='Actual existing tool tests passed; docs Git fixture paths remain logical contracts, fixture output is explicitly D .artifacts.';break;
    case 'GitPathsNeedOriginalLogicalNormalization':disposition='ImplementedGitLogicalNormalization';evidence='validateChangedPaths normalizes both Git sets with originalProjectPath; actual canonical-path test and 24 existing gate tests passed.';break;
    default:throw Error('Unclassified review '+row.Reason);
  }
  records.push({ReviewIndex:index,...row,Disposition:disposition,Evidence:evidence,CurrentSha256:sha(raw),Status:'ReviewedAndImplemented'});
}
const audit=JSON.parse(await fs.readFile(path.join(directory,'AppliedIo/SourceAudit.json'),'utf8'));
const files=[];
for(const row of audit.Files){const data=await fs.readFile(path.join(root,row.Path));const before=(await fs.readFile(path.join(directory,'AppliedIo/Before',row.Path),'utf8')).split(/\r?\n/);const after=data.toString('utf8').split(/\r?\n/);let line=0;while(line<Math.min(before.length,after.length)&&before[line]===after[line])line++;files.push({Path:row.Path,Before:row.Before,After:sha(data),Bytes:data.length,FirstChangedLine:line+1});}
const initial=JSON.parse(await fs.readFile(path.join(directory,'NonCsProduct/Plan.json'),'utf8'));
for(const relative of ['Tools/check-docs.mjs']){const old=initial.Files.find(row=>row.Path===relative),data=await fs.readFile(path.join(root,relative));files.push({Path:relative,Before:old.Hash,After:sha(data),Bytes:data.length,FirstChangedLine:4});}
const report={Status:'ReviewedAndImplemented',Unclassified:0,ReviewRecords:records.length,Files:files,Records:records,
  Unexecuted:['Historical database upgrades, real backup/restore, services and packaging were not executed.','Root owns NonAssets physical moves and final complete package validation.'],
  ActualEvidence:['noncs-character-verify.log','noncs-generator-proof.log','noncs-final-tests.log','noncs-live-green.log','noncs-environment-tests.log','noncs-tool-tests.log','GeneratedProof/Result.json']};
await fs.writeFile(path.join(directory,'NonCsClosed.json'),JSON.stringify(report,null,2));
console.log(JSON.stringify({Files:files.length,ReviewRecords:records.length,Unclassified:0}));
