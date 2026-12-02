// Increment only filter-key identities, using the existing naming generator for both tables.
import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createHash } from 'node:crypto';
import { buildNodeLabels } from '../Naming/MoveNames.mjs';

const root=path.resolve(path.dirname(fileURLToPath(import.meta.url)),'../..');
const tableFile=path.join(root,'Config/NameMap.json'),output=path.join(root,'Assets/Game/Core/Resources/NodeLabels.json');
const check=process.argv.slice(2).includes('--check');
const bytes=await fs.readFile(tableFile),old=JSON.parse(bytes),prior=JSON.parse(await fs.readFile(output,'utf8'));
const meta=await fs.readFile(output+'.meta');
const data=JSON.parse(await fs.readFile(path.join(root,'Assets/Game/Modules/Arena/Configs/FilterChoices.json'),'utf8'));
const existing=new Map(old.Nodes.map(row=>[row.Source,row.Name]));
const missing=[...new Set(data.choices.map(row=>row.key))].filter(key=>!existing.has(key));
const generated=buildNodeLabels(missing.map(Name=>({Name})),{preserved:old.NodePreserved,nodeOverrides:Object.fromEntries(existing)});
for(const entry of old.Nodes)if(!generated.Entries.some(row=>row.Name===entry.Name&&row.Source===entry.Source))throw new Error('Existing source mapping changed: '+entry.Source);
for(const entry of prior.Entries)if(!generated.Entries.some(row=>row.Name===entry.Name&&row.Source===entry.Source))throw new Error('Existing derived source mapping changed: '+entry.Source);
if(JSON.stringify([...generated.Preserved].sort())!==JSON.stringify([...prior.Preserved].sort()))throw new Error('Preserved class identities changed');
if(new Set(generated.Entries.map(row=>row.Name.toLowerCase())).size!==generated.Entries.length)throw new Error('Canonical name collision');
const result={Entries:generated.Entries,Preserved:generated.Preserved};
if(check){
  if(missing.length||JSON.stringify(prior)!==JSON.stringify(result))throw new Error('Filter node naming closure is stale');
}else{
  await fs.writeFile(tableFile,JSON.stringify({...old,Nodes:generated.Entries},null,2)+'\n');
  await fs.writeFile(output,JSON.stringify(result,null,2)+'\n');
  if(!(await fs.readFile(output+'.meta')).equals(meta))throw new Error('NodeLabels meta identity changed');
  const sha=value=>createHash('sha256').update(value).digest('hex');
  const receipt={generator:'Tools/Naming/MoveNames.mjs buildNodeLabels',oldEntries:old.Nodes.length,newEntries:generated.Entries.length,
    appended:generated.Entries.filter(row=>!existing.has(row.Source)),removed:0,collisions:0,metaSha256:sha(meta),
    sourceBeforeSha256:sha(bytes),sourceAfterSha256:sha(await fs.readFile(tableFile)),derivedSha256:sha(await fs.readFile(output))};
  await fs.writeFile(path.join(root,'.artifacts/entry-filter-review/FilterNodeProof.json'),JSON.stringify(receipt,null,2)+'\n');
}
console.log(JSON.stringify({status:'verified',entries:generated.Entries.length,missing:check?0:missing.length,oldEntriesUnchanged:true,metaUnchanged:true}));
