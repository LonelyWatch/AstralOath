#!/usr/bin/env node
import fs from 'node:fs/promises';
import { createReadStream } from 'node:fs';
import path from 'node:path';
import { createHash, randomUUID } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { isCompliantName, normalizeName, formatNodeLabel } from './Names.mjs';

const FORMAT = 'AstralOathMoveNames';
const VERSION = 1;
const slash = value => value.replaceAll('\\', '/');
const compare = (a, b) => a < b ? -1 : a > b ? 1 : 0;
const digest = value => createHash('sha256').update(value).digest('hex');
const ext = value => path.posix.extname(value);
const stem = value => path.posix.basename(value).slice(0, -ext(value).length || undefined);
const CACHE = new Set(['.git', '.artifacts', '.tools', '.vs', '.venv', '.pytest_cache', '.mypy_cache', '.ruff_cache', '__pycache__', 'Library', 'Temp', 'Logs', 'UserSettings', 'Packages', 'ProjectSettings', 'node_modules', 'bin', 'obj', 'NodeRewriteBin', 'NodeRewriteObj', 'Bundles', 'Builds']);
const PINNED = ['Assets/ThirdParty', 'Assets/TextMesh Pro', 'Tools/Mcp/Server'];
const TOOL_BOUNDARY = new Set(['.codex', '.agents']);
const ENTRY = new Set(['Tools/check-docs.mjs', 'Tools/Open-Unity.ps1']);
const SPECIAL = new Set(['Assets', 'Editor', 'Resources', 'StreamingAssets', 'Plugins', 'Gizmos', 'Editor Default Resources', 'EditorDefaultResources', 'Standard Assets', 'Pro Standard Assets', 'Android', 'iOS', 'WSA', 'WebGLTemplates', 'x86', 'x86_64', 'arm64-v8a', 'armeabi-v7a', '.github', 'workflows', 'Tests~', 'Documentation~', 'Samples~']);
const FIXED = new Set(['AGENTS.md', 'README.md', 'LICENSE', 'Dockerfile', 'NuGet.config', '__init__.py', 'global.json', 'launchSettings.json', 'manifest.json', 'package-lock.json', 'package.json', 'packages-lock.json', 'packages.lock.json', 'dependencies.lock.json', 'requirements-lock.txt', 'pyproject.toml', 'pyrightconfig.json', 'link.xml', 'csc.rsp', 'mcs.rsp', 'boot.config', 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props']);
const SYMBOL = /\.(?:cs|csproj|sln|asmdef|asmref|dll|pdb)$/i;
const LUBAN = new Set(['demo_ui', 'demo_localization', 'demo_assets', 'characterlab_characters', 'characterlab_messages', 'battle_heroes', 'battle_growth_presets', 'battle_awakening_steps', 'battle_skills', 'battle_skill_effects', 'battle_skill_enhancements', 'battle_messages', 'entry_title_themes', 'artifact_templates', 'artifact_enhancement_levels', 'artifact_economies']);

function excluded(relative, pinned = PINNED) {
  const owner = relative.endsWith('.meta') ? relative.slice(0, -5) : relative;
  return TOOL_BOUNDARY.has(owner.split('/')[0]) || owner.endsWith('.pyc') || owner.split('/').some(part => CACHE.has(part) || part.toLowerCase() === 'thirdparty') || pinned.some(prefix => owner === prefix || owner.startsWith(prefix + '/'));
}
function safeRelative(value) {
  if (typeof value !== 'string' || !value || value.startsWith('/') || value.includes('\\') || value.includes(':') || value.split('/').some(part => !part || part === '.' || part === '..' || /[<>"|?*\x00-\x1f]/.test(part) || /[. ]$/.test(part) || /^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)/i.test(part))) throw new Error(`Invalid workspace path: ${value}`);
  return value;
}
async function safePath(root, relative, missing = false) {
  safeRelative(relative);
  const absolute = path.resolve(root, relative);
  if (!absolute.startsWith(root + path.sep)) throw new Error(`Path leaves workspace: ${relative}`);
  const parts = relative.split('/');
  for (let index = 1; index <= parts.length; index++) {
    try { if ((await fs.lstat(path.join(root, ...parts.slice(0, index)))).isSymbolicLink()) throw new Error(`Protected symlink/junction path: ${relative}`); }
    catch (error) { if (missing && error.code === 'ENOENT') break; throw error; }
  }
  return absolute;
}
async function fileHash(file) {
  const hash = createHash('sha256');
  for await (const chunk of createReadStream(file)) hash.update(chunk);
  return hash.digest('hex');
}
function inScope(relative, scopes) { return !scopes.length || scopes.some(scope => relative === scope || relative.startsWith(scope + '/') || relative === scope + '.meta'); }
function suffix(raw) { const match = raw.match(/(?:[ \t]*\((?:Clone|Instance)\))+$/); return match ? [raw.slice(0, -match[0].length), match[0]] : [raw, '']; }
function allocate(candidate, used, identity) {
  let name = candidate, salt = 0;
  while (used.has(name.toLowerCase()) && used.get(name.toLowerCase()) !== identity) name = candidate.slice(0, 16) + digest(`${identity}:${salt++}`).slice(0, 4).toUpperCase();
  used.set(name.toLowerCase(), identity);
  return name;
}
function readable(raw, identity, review, location) {
  try { return normalizeName(raw, { key: identity }); }
  catch (error) {
    const result = 'Asset' + raw.replace(/[^A-Za-z0-9]/g, '').slice(0, 7) + digest(raw).slice(0, 8).toUpperCase();
    review.push({ Path: location, Code: 'SemanticNameReview', Reason: error.message, Proposed: result });
    return result;
  }
}
function fileContract(relative, csNames, luban) {
  const name = path.posix.basename(relative);
  if (ENTRY.has(relative)) return 'ConventionalEntry';
  if (SYMBOL.test(name) || /\.(?:dll|pdb)\.bytes$/i.test(name)) return 'CSharpAssemblyOrBuildIdentity';
  if (FIXED.has(name) || name.startsWith('.')) return 'ToolConventionalFilename';
  if (/\/Migrations\/[^/]+\.sql$/i.test(relative)) return 'HistoricalSqlMigrationIdentity';
  if (relative === 'Config/luban.conf' || /^Config\/Schema\/[^/]+\.xml$/i.test(relative) || (relative.startsWith('Config/Tables/') && luban.has(stem(name)))) return 'LubanSchemaOrTableIdentity';
  if (relative.endsWith('.prefab') && csNames.has(stem(name))) return 'CSharpViewPrefabFilename';
  return null;
}

function documents(text) { return [...text.matchAll(/^--- !u!(\d+) &(-?\d+)[^\r\n]*\r?\n([\s\S]*?)(?=^--- !u!|(?![\s\S]))/gm)].map(row => ({ Type: row[1], Id: row[2], Body: row[3], Offset: row.index, BodyOffset: row.index + row[0].length - row[3].length })); }
function scalar(raw) { if (/^[|>][+-]?\d*$/.test(raw)) throw new Error('Unsupported multiline Unity name scalar'); if (raw.startsWith('"')) return JSON.parse(raw); if (raw.startsWith("'")) return raw.slice(1, -1).replaceAll("''", "'"); return raw; }
function parseNodes(text, relative, identities, instances) {
  const docs = documents(text), parents = new Map(), transforms = new Map();
  for (const doc of docs) if (doc.Type === '4' || doc.Type === '224') transforms.set(doc.Id, { Owner: doc.Body.match(/^  m_GameObject: \{fileID: (-?\d+)/m)?.[1], Parent: doc.Body.match(/^  m_Father: \{fileID: (-?\d+)/m)?.[1] });
  for (const value of transforms.values()) parents.set(value.Owner, transforms.get(value.Parent)?.Owner ?? '0');
  const records = [];
  for (const doc of docs) {
    if (doc.Type === '1' && doc.Body.startsWith('GameObject:')) {
      const match = doc.Body.match(/^  m_Name: ([^\r\n]*)/m);
      const source = doc.Body.match(/^  m_CorrespondingSourceObject: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: \d+\}/m);
      const identity = { Path: relative, FileId: doc.Id, ...(match ? { Name: scalar(match[1]) } : {}), Root: (parents.get(doc.Id) ?? '0') === '0', ...(source ? { SourceFileId: source[1], SourceGuid: source[2] } : {}) };
      identities.push(identity);
      if (match) records.push({ ...identity, Kind: 'GameObjectName' });
    }
    if (doc.Type === '1001') {
      const source = doc.Body.match(/^  m_SourcePrefab: \{fileID: -?\d+, guid: ([a-f0-9]{32}), type: \d+\}/m);
      if (source) instances.push({ Path: relative, InstanceId: doc.Id, SourceGuid: source[1] });
    }
    if (doc.Type === '1001') for (const match of doc.Body.matchAll(/- target: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: \d+\}\r?\n\s+propertyPath: m_Name\r?\n\s+value: ([^\r\n]*)/g)) if (match[3]) records.push({ Path: relative, InstanceId: doc.Id, TargetId: match[1], TargetGuid: match[2], Name: scalar(match[3]), Kind: 'PrefabInstanceNameOverride' });
  }
  return records;
}

export function buildNodeLabels(records, { preserved = [], nodeOverrides = {} } = {}) {
  const keep = new Set(preserved), used = new Map(), sources = [...new Set([...records.map(row => suffix(row.Name)[0]), ...Object.keys(nodeOverrides)])].sort(compare);
  // A previous migration can make an alias target equal to a C# root name.
  // That compliant target is already canonical namespace, not a new original
  // identity which would invalidate its persistent source -> canonical alias.
  // Noncompliant exact C# roots remain preserved under the existing policy.
  for (const [source, name] of Object.entries(nodeOverrides)) if (source !== name && isCompliantName(name)) keep.delete(name);
  for (const value of [...keep].sort(compare)) used.set(value.toLowerCase(), value);
  const aliases = new Map();
  for (const [source, name] of Object.entries(nodeOverrides).sort(([a], [b]) => compare(a, b))) {
    if (!source || !isCompliantName(name)) throw new Error('Invalid canonical node override: ' + source);
    if ((keep.has(source) && source !== name) || (keep.has(name) && source !== name)) throw new Error(`Node override conflicts with preserved C# root: Source=${JSON.stringify(source)}, Name=${JSON.stringify(name)}, Preserved=${JSON.stringify(keep.has(source) ? source : name)}`);
    if (aliases.has(name.toLowerCase()) && aliases.get(name.toLowerCase()) !== source) throw new Error('Duplicate canonical node override: ' + name);
    aliases.set(name.toLowerCase(), source); used.set(name.toLowerCase(), source);
  }
  for (const value of sources) if (isCompliantName(value) && !used.has(value.toLowerCase())) used.set(value.toLowerCase(), value);
  const map = new Map(), Entries = [], Exceptions = [];
  for (const source of sources) {
    if (keep.has(source)) { map.set(source, source); continue; }
    if (!source) { map.set(source, formatNodeLabel(source)); continue; }
    // A label already equal to an override target is canonical namespace, not a
    // competing identity entry that would make the reverse table ambiguous.
    if (!Object.hasOwn(nodeOverrides, source) && Object.values(nodeOverrides).includes(source)) { map.set(source, source); continue; }
    const name = Object.hasOwn(nodeOverrides, source) ? nodeOverrides[source] : allocate(formatNodeLabel(source), used, source);
    map.set(source, name); Entries.push({ Name: name, Source: source });
  }
  const Changes = records.map(record => {
    const [source, engine] = suffix(record.Name);
    if (engine) Exceptions.push({ Path: record.Path, Name: record.Name, Reason: 'UnityEngineSuffix' });
    if (keep.has(source)) Exceptions.push({ Path: record.Path, Name: record.Name, Reason: 'CSharpViewRootName' });
    return { ...record, Source: record.Name, Name: map.get(source) + engine };
  });
  return { Entries: Entries.sort((a, b) => compare(a.Name, b.Name)), Preserved: [...keep].sort(compare), Changes, Exceptions };
}

export async function createMovePlan(workspace, { inventory = null, scopes = [], overrides = {}, nodeOverrides = {} } = {}) {
  const root = await fs.realpath(path.resolve(workspace));
  scopes = [...new Set(scopes.map(value => safeRelative(slash(value).replace(/\/$/, ''))))].sort(compare);
  const pinned = [...new Set([...PINNED, ...(inventory?.excludedRules?.pinnedThirdPartySourceRoots ?? []).map(value => value.replace(/\/$/, ''))])];
  for (const [key, value] of Object.entries(overrides)) if (!isCompliantName(value)) throw new Error('Invalid canonical physical override: ' + key);
  const files = [], directories = [], ignored = [], review = [], nodeRecords = [], identities = [], instances = [];
  async function walk(relative) {
    for (const item of (await fs.readdir(path.join(root, relative), { withFileTypes: true })).sort((a, b) => compare(a.name, b.name))) {
      const current = path.posix.join(relative, item.name);
      if (excluded(current, pinned)) { ignored.push({ Path: current, Reason: TOOL_BOUNDARY.has(current.split('/')[0]) ? 'ToolConfigurationBoundary' : 'ThirdPartyUnityOrGeneratedScope' }); continue; }
      if (item.isSymbolicLink()) { ignored.push({ Path: current, Reason: 'SymbolicLinkOrJunction' }); continue; }
      if (item.isDirectory()) { directories.push(current); await walk(current); }
      else if (item.isFile()) files.push(current);
    }
  }
  await walk('');
  const selectedFiles = files.filter(relative => inScope(relative, scopes));
  const selectedDirs = directories.filter(relative => inScope(relative, scopes));
  const csNames = new Set(files.filter(relative => relative.endsWith('.cs')).map(relative => stem(relative).split('.')[0]));
  const luban = new Set(LUBAN);
  const snapshot = [];
  for (let offset = 0; offset < selectedFiles.length; offset += 6) await Promise.all(selectedFiles.slice(offset, offset + 6).map(async relative => {
    const file = await safePath(root, relative), stat = await fs.stat(file);
    const row = { Path: relative, Hash: await fileHash(file), Size: stat.size };
    if (stat.nlink > 1) review.push({ Path: relative, Code: 'HardLink', Reason: 'Source has more than one filesystem link' });
    if (relative.endsWith('.meta')) row.Guid = (await fs.readFile(file, 'utf8')).match(/^guid: ([a-f0-9]{32})\r?$/mi)?.[1] ?? null;
    if (/\.(?:prefab|unity)$/.test(relative)) nodeRecords.push(...parseNodes(await fs.readFile(file, 'utf8'), relative, identities, instances));
    if (/^Config\/Schema\/[^/]+\.xml$/.test(relative)) for (const match of (await fs.readFile(file, 'utf8')).matchAll(/(?:input|file)\s*=\s*"([^"\r\n]+\.csv)"/g)) luban.add(stem(match[1]));
    snapshot.push(row);
  }));
  snapshot.sort((a, b) => compare(a.Path, b.Path)); nodeRecords.sort((a, b) => compare(`${a.Path}#${a.FileId ?? a.InstanceId}`, `${b.Path}#${b.FileId ?? b.InstanceId}`));
  const byPath = new Map(snapshot.map(row => [row.Path, row]));
  const exceptions = [...ignored], contracts = new Map();
  for (const relative of selectedFiles.filter(value => !value.endsWith('.meta'))) {
    const reason = fileContract(relative, csNames, luban);
    if (reason) { contracts.set(relative, reason); exceptions.push({ Path: relative, Kind: 'File', Name: path.posix.basename(relative), Reason: reason }); }
  }
  const siblingNames = new Map();
  function siblings(parent) { if (!siblingNames.has(parent)) siblingNames.set(parent, new Map()); return siblingNames.get(parent); }
  const selected = new Set(selectedDirs);
  for (const relative of directories) {
    const name = path.posix.basename(relative);
    if (!selected.has(relative) || SPECIAL.has(name) || isCompliantName(name)) siblings(path.posix.dirname(relative)).set(name.toLowerCase(), relative);
  }
  for (const relative of files.filter(value => !value.endsWith('.meta'))) if (!inScope(relative, scopes) || contracts.has(relative)) siblings(path.posix.dirname(relative)).set(path.posix.basename(relative).toLowerCase(), relative);
  const dirTargets = new Map();
  for (const relative of selectedDirs.sort((a, b) => a.split('/').length - b.split('/').length || compare(a, b))) {
    const base = path.posix.basename(relative), parent = path.posix.dirname(relative), parentTarget = dirTargets.get(parent) ?? parent;
    const reason = SPECIAL.has(base) || base.startsWith('.') ? 'UnityOrToolSpecialDirectory' : ignored.some(row => row.Path.startsWith(relative + '/')) ? 'ContainsProtectedSubtree' : null;
    const name = reason ? base : allocate(overrides[relative] ?? readable(base, relative, review, relative), siblings(parent), relative);
    if (reason) exceptions.push({ Path: relative, Kind: 'Directory', Name: base, Reason: reason });
    dirTargets.set(relative, path.posix.join(parentTarget, name));
  }
  const assetFiles = selectedFiles.filter(relative => relative.startsWith('Assets/') && !relative.endsWith('.meta') && !contracts.has(relative));
  const sources = [...new Set(assetFiles.map(stem))].sort(compare), used = new Map(), assetNames = new Map();
  for (const relative of selectedFiles.filter(relative => relative.startsWith('Assets/') && contracts.has(relative))) if (isCompliantName(stem(relative))) used.set(stem(relative).toLowerCase(), stem(relative));
  for (const source of sources) if (isCompliantName(source) && !used.has(source.toLowerCase())) used.set(source.toLowerCase(), source);
  for (const source of sources) assetNames.set(source, allocate(overrides[`asset:${source}`] ?? readable(source, source, review, `asset:${source}`), used, source));
  const targets = new Map(), localFiles = new Map();
  for (const relative of selectedFiles.filter(value => !value.endsWith('.meta'))) {
    const parent = path.posix.dirname(relative), targetParent = dirTargets.get(parent) ?? parent;
    if (contracts.has(relative) || isCompliantName(stem(relative))) {
      if (!localFiles.has(targetParent)) localFiles.set(targetParent, new Map());
      localFiles.get(targetParent).set(path.posix.basename(relative).toLowerCase(), relative);
    }
  }
  for (const relative of selectedFiles.filter(value => !value.endsWith('.meta'))) {
    const parent = path.posix.dirname(relative), targetParent = dirTargets.get(parent) ?? parent, base = path.posix.basename(relative);
    let target;
    if (contracts.has(relative)) target = path.posix.join(targetParent, base);
    else if (relative.startsWith('Assets/')) target = path.posix.join(targetParent, assetNames.get(stem(relative)) + ext(relative));
    else {
      if (!localFiles.has(targetParent)) localFiles.set(targetParent, new Map());
      const names = localFiles.get(targetParent), candidate = overrides[relative] ?? readable(stem(relative), relative, review, relative);
      let name = candidate, salt = 0;
      while (names.has((name + ext(relative)).toLowerCase()) && names.get((name + ext(relative)).toLowerCase()) !== relative) name = candidate.slice(0, 16) + digest(`${relative}:${salt++}`).slice(0, 4).toUpperCase();
      names.set((name + ext(relative)).toLowerCase(), relative); target = path.posix.join(targetParent, name + ext(relative));
    }
    targets.set(relative, target);
  }
  const directoriesPlan = selectedDirs.map(From => ({ From, To: dirTargets.get(From) }));
  for (const relative of selectedFiles.filter(value => value.endsWith('.meta'))) {
    const owner = relative.slice(0, -5), destination = targets.get(owner) ?? dirTargets.get(owner);
    if (!destination) { review.push({ Path: relative, Code: 'OrphanMetadata', Reason: 'Meta owner is outside the source snapshot or absent' }); continue; }
    targets.set(relative, destination + '.meta');
  }
  const moves = [];
  for (const row of snapshot) {
    const To = targets.get(row.Path);
    if (!To || To === row.Path) continue;
    safeRelative(To);
    if (excluded(To, pinned)) throw new Error(`Protected target path: ${To}`);
    const Metadata = row.Path.endsWith('.meta');
    if (Metadata && !row.Guid) review.push({ Path: row.Path, Code: 'InvalidMetadataGuid', Reason: 'Original meta GUID missing' });
    if (!Metadata && row.Path.startsWith('Assets/') && !byPath.has(row.Path + '.meta')) review.push({ Path: row.Path, Code: 'MissingMetadata', Reason: 'Moved asset lacks an imported original meta' });
    moves.push({ From: row.Path, To, Hash: row.Hash, Size: row.Size, Metadata, ...(Metadata ? { Guid: row.Guid, Owner: row.Path.slice(0, -5) } : {}) });
  }
  for (const row of directoriesPlan) if (row.From !== row.To && row.From.startsWith('Assets/') && !byPath.has(row.From + '.meta')) review.push({ Path: row.From, Code: 'MissingDirectoryMetadata', Reason: 'Moved asset directory lacks its original meta' });
  const targetNames = new Set();
  for (const To of targets.values()) { if (targetNames.has(To.toLowerCase())) throw new Error(`Target path collision: ${To}`); targetNames.add(To.toLowerCase()); }
  const guidPaths = new Map(), duplicateGuids = new Set();
  for (const row of snapshot.filter(row => row.Guid)) {
    if (guidPaths.has(row.Guid)) { review.push({ Path: row.Path, Code: 'DuplicateGuid', Reason: 'One original GUID identifies multiple asset paths', Guid: row.Guid, Other: guidPaths.get(row.Guid) }); duplicateGuids.add(row.Guid); }
    else guidPaths.set(row.Guid, row.Path.slice(0, -5));
  }
  for (const guid of duplicateGuids) guidPaths.delete(guid);
  const directNodes = new Map(identities.map(row => [`${row.Path}#${row.FileId}`, row]));
  function resolveNode(asset, fileId, seen = new Set()) {
    const key = `${asset}#${fileId}`;
    if (seen.has(key)) return null;
    seen.add(key);
    const node = directNodes.get(key);
    if (node?.Name !== undefined) return { ...node, Resolution: [{ Path: asset, FileId: fileId, Via: 'SerializedGameObject' }] };
    if (node?.SourceGuid) {
      const source = resolveNode(guidPaths.get(node.SourceGuid), node.SourceFileId, seen);
      return source ? { ...source, Resolution: [{ Path: asset, FileId: fileId, Via: 'CorrespondingSourceObject', SourceGuid: node.SourceGuid, SourceFileId: node.SourceFileId }, ...source.Resolution] } : null;
    }
    const candidates = [];
    for (const instance of instances.filter(row => row.Path === asset)) {
      const sourceId = BigInt.asIntN(64, BigInt(fileId) ^ BigInt(instance.InstanceId)).toString();
      const source = resolveNode(guidPaths.get(instance.SourceGuid), sourceId, new Set(seen));
      if (source) candidates.push({ ...source, Resolution: [{ Path: asset, FileId: fileId, Via: 'PrefabInstanceFileIdXor', InstanceId: instance.InstanceId, SourceGuid: instance.SourceGuid, SourceFileId: sourceId }, ...source.Resolution] });
    }
    return candidates.length === 1 ? candidates[0] : null;
  }
  for (const row of nodeRecords.filter(row => !row.FileId)) {
    const source = resolveNode(guidPaths.get(row.TargetGuid), row.TargetId);
    if (!source) review.push({ Path: row.Path, Code: 'UnresolvedNameOverride', Reason: 'Cannot prove PrefabInstance m_Name target is a GameObject', TargetGuid: row.TargetGuid, TargetId: row.TargetId });
    else { row.Root = source.Root; row.Resolution = source.Resolution; }
  }
  const preserved = new Set(nodeRecords.filter(row => row.Root && csNames.has(suffix(row.Name)[0])).map(row => suffix(row.Name)[0]));
  const nodeLabels = buildNodeLabels(nodeRecords, { preserved: [...preserved], nodeOverrides });
  exceptions.push(...nodeLabels.Exceptions);
  const SourceNames = [...assetNames].filter(([Source, Name]) => Source !== Name).map(([Source, Name]) => ({ Name, Source })).sort((a, b) => compare(a.Name, b.Name));
  const PathMoves = [...directoriesPlan.filter(row => row.From !== row.To), ...moves.filter(row => !row.Metadata).map(({ From, To }) => ({ From, To }))].sort((a, b) => compare(a.From, b.From));
  return { format: FORMAT, version: VERSION, workspace: root, scopes, overrides, nodeOverrides, pinned, referencesAdapted: false, moves, directories: directoriesPlan, snapshot, exceptions, review, nodeChanges: nodeLabels.Changes, nameMap: { PathMoves, SourceNames, Nodes: nodeLabels.Entries, NodePreserved: nodeLabels.Preserved }, sourceKeys: { Entries: SourceNames }, nodeLabels: { Entries: nodeLabels.Entries, Preserved: nodeLabels.Preserved }, stats: { snapshotFiles: snapshot.length, filesMoved: moves.filter(row => !row.Metadata).length, metadataMoved: moves.filter(row => row.Metadata).length, directoriesMoved: directoriesPlan.filter(row => row.From !== row.To).length, sourceNameAliases: SourceNames.length, nodeRecords: nodeRecords.length, uniqueNodeSources: nodeLabels.Entries.length, preservedNodeLabels: preserved.size, nodeNamesChanged: nodeLabels.Changes.filter(row => row.Source !== row.Name).length, exceptions: exceptions.length, reviewRequired: review.length } };
}

export async function applyMovePlan(plan, { workspace, mirror = false, explicit = false, referencesAdapted = false } = {}) {
  if (!explicit) throw new Error('Explicit apply intent is required');
  if (!referencesAdapted) throw new Error('Reference adaptation must be reviewed before apply');
  if (plan.format !== FORMAT || plan.version !== VERSION) throw new Error('Unsupported move plan');
  const root = await fs.realpath(path.resolve(workspace));
  if (root.toLowerCase() !== path.resolve(plan.workspace).toLowerCase() && !mirror) throw new Error('Explicit mirror mode is required for a different workspace');
  try { await fs.lstat(path.join(root, 'Temp/UnityLockfile')); throw new Error('Unity Editor lock exists'); } catch (error) { if (error.code !== 'ENOENT') throw error; }
  if (plan.review.length) throw new Error('Unresolved plan review items prevent apply');
  for (const row of plan.moves) {
    await safePath(root, row.From); await safePath(root, row.To, true);
    if (excluded(row.From, plan.pinned) || excluded(row.To, plan.pinned)) throw new Error('Protected source or target path in plan');
  }
  for (const row of plan.directories) { await safePath(root, row.From); await safePath(root, row.To, true); }
  const fresh = await createMovePlan(root, { scopes: plan.scopes, overrides: plan.overrides, nodeOverrides: plan.nodeOverrides, inventory: { excludedRules: { pinnedThirdPartySourceRoots: plan.pinned } } });
  if (fresh.review.length) throw new Error('Current source requires review (link, metadata or unresolved node identity)');
  if (JSON.stringify(fresh.snapshot) !== JSON.stringify(plan.snapshot)) throw new Error('Stale source snapshot: content or source descendants changed');
  if (JSON.stringify(fresh.moves) !== JSON.stringify(plan.moves)) throw new Error('Edited plan paths/GUIDs differ from the verified source plan');
  if (JSON.stringify(fresh.directories) !== JSON.stringify(plan.directories)) throw new Error('Edited plan directory mappings differ from the verified source plan');
  for (const key of ['nameMap', 'sourceKeys', 'nodeLabels', 'nodeChanges']) if (JSON.stringify(fresh[key]) !== JSON.stringify(plan[key])) throw new Error(`Edited plan identity mapping differs: ${key}`);
  for (const directory of fresh.directories.filter(row => row.From !== row.To)) {
    await safePath(root, directory.To, true);
    try { await fs.lstat(path.join(root, directory.To)); if (!fresh.directories.some(row => row.From.toLowerCase() === directory.To.toLowerCase())) throw new Error(`Unexpected target directory: ${directory.To}`); } catch (error) { if (error.code !== 'ENOENT') throw error; }
  }
  const moving = new Set(plan.moves.map(row => row.From.toLowerCase()));
  for (const row of plan.moves) try { await fs.lstat(path.join(root, row.To)); if (!moving.has(row.To.toLowerCase())) throw new Error(`Target already exists: ${row.To}`); } catch (error) { if (error.code !== 'ENOENT') throw error; }
  const stage = path.join(root, '.artifacts/naming-audit', 'Stage' + randomUUID().replaceAll('-', ''));
  await safePath(root, slash(path.relative(root, stage)), true);
  await fs.mkdir(stage, { recursive: true });
  const staged = plan.moves.map((row, index) => ({ ...row, Stage: path.join(stage, String(index).padStart(6, '0')) }));
  const journal = path.join(stage, 'Journal.json');
  await fs.writeFile(journal, JSON.stringify({ Status: 'Prepared', Workspace: root, Moves: staged }, null, 2), { flag: 'wx' });
  const history = [];
  try {
    for (const row of staged) { await fs.rename(path.join(root, row.From), row.Stage); history.push({ From: path.join(root, row.From), To: row.Stage }); }
    const oldDirectories = plan.directories.filter(row => row.From !== row.To).map(row => row.From).sort((a, b) => b.split('/').length - a.split('/').length);
    // All leaves have been staged. Remove only verified empty directories before
    // recreating targets, otherwise Windows mkdir("Docs") keeps old "docs" case.
    for (const relative of oldDirectories) try { await fs.rmdir(path.join(root, relative)); } catch (error) { if (error.code !== 'ENOENT') throw error; }
    for (const row of [...plan.directories].sort((a, b) => a.To.split('/').length - b.To.split('/').length)) await fs.mkdir(path.join(root, row.To), { recursive: true });
    for (const row of staged) { await fs.mkdir(path.dirname(path.join(root, row.To)), { recursive: true }); await fs.rename(row.Stage, path.join(root, row.To)); history.push({ From: row.Stage, To: path.join(root, row.To) }); }
    for (const row of staged) if (await fileHash(path.join(root, row.To)) !== row.Hash) throw new Error(`Post-move hash mismatch: ${row.To}`);
    await fs.writeFile(journal, JSON.stringify({ Status: 'Applied', Workspace: root, Moves: staged }, null, 2));
  } catch (error) {
    const failures = [];
    for (const move of history.reverse()) try { await fs.mkdir(path.dirname(move.From), { recursive: true }); await fs.rename(move.To, move.From); } catch (failure) { failures.push(failure.message); }
    await fs.writeFile(journal, JSON.stringify({ Status: 'Failed', Error: error.message, RollbackErrors: failures, Workspace: root, Moves: staged }, null, 2));
    throw new Error(`Move failed: ${error.message}; rollback ${failures.length ? failures.join('; ') : 'completed'}; journal ${journal}`);
  }
  return { status: 'Applied', stagedFiles: staged.length, journal, nodeContentEdited: false };
}

function rewriteNodeAsset(text, changes) {
  const docs = documents(text), spans = [];
  for (const change of changes) {
    let start, old;
    if (change.Kind === 'GameObjectName') {
      const doc = docs.find(row => row.Type === '1' && row.Id === change.FileId && row.Body.startsWith('GameObject:'));
      const match = doc?.Body.match(/^  m_Name: ([^\r\n]*)/m);
      if (!match) throw new Error(`GameObject fileID absent: ${change.FileId}`);
      old = match[1]; start = doc.BodyOffset + match.index + '  m_Name: '.length;
    } else if (change.Kind === 'PrefabInstanceNameOverride') {
      const doc = docs.find(row => row.Type === '1001' && row.Id === change.InstanceId);
      const matches = doc ? [...doc.Body.matchAll(/- target: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: \d+\}\r?\n\s+propertyPath: m_Name\r?\n\s+value: ([^\r\n]*)/g)].filter(row => row[1] === change.TargetId && row[2] === change.TargetGuid) : [];
      if (matches.length !== 1) throw new Error('PrefabInstance GUID/fileID/name override is absent or ambiguous');
      const match = matches[0]; old = match[3]; start = doc.BodyOffset + match.index + match[0].length - old.length;
    } else throw new Error('Unsupported node change kind');
    if (scalar(old) !== change.Source) throw new Error('Stale node Source: ' + change.Source);
    spans.push({ start, length: old.length, replacement: /^[A-Z][A-Za-z0-9]*$/.test(change.Name) ? change.Name : JSON.stringify(change.Name) });
  }
  if (new Set(spans.map(row => row.start)).size !== spans.length) throw new Error('Duplicate node edit target');
  for (const span of spans.sort((a, b) => b.start - a.start)) text = text.slice(0, span.start) + span.replacement + text.slice(span.start + span.length);
  return text;
}

export async function applyNodes(plan, workspace, { explicit = false, referencesAdapted = false, mirror = false } = {}) {
  if (!explicit) throw new Error('Explicit node apply intent is required');
  if (!referencesAdapted) throw new Error('Node reference adaptation must be reviewed before apply');
  if (plan.format !== FORMAT || plan.version !== VERSION) throw new Error('Unsupported node plan');
  const root = await fs.realpath(path.resolve(workspace));
  if (root.toLowerCase() !== path.resolve(plan.workspace).toLowerCase() && !mirror) throw new Error('Explicit node mirror mode required for another workspace');
  try { await fs.lstat(path.join(root, 'Temp/UnityLockfile')); throw new Error('Unity Editor lock exists'); } catch (error) { if (error.code !== 'ENOENT') throw error; }
  if (plan.review.some(row => ['UnresolvedNameOverride', 'DuplicateGuid'].includes(row.Code))) throw new Error('Unresolved node identity review prevents node apply');
  const snapshot = new Map(plan.snapshot.map(row => [row.Path, row]));
  const mapping = new Map(plan.nodeLabels.Entries.map(row => [row.Source, row.Name])), preserved = new Set(plan.nodeLabels.Preserved);
  const grouped = new Map();
  for (const row of plan.nodeChanges.filter(row => row.Source !== row.Name)) {
    safeRelative(row.Path);
    if (!row.Path.startsWith('Assets/') || !/\.(?:prefab|unity)$/.test(row.Path) || excluded(row.Path, plan.pinned)) throw new Error('Protected or invalid node asset path');
    const [source, sourceSuffix] = suffix(row.Source), [target, targetSuffix] = suffix(row.Name);
    const expected = mapping.get(source) ?? (preserved.has(source) ? source : formatNodeLabel(source));
    if (target !== expected || sourceSuffix !== targetSuffix || (!isCompliantName(target) && !preserved.has(target))) throw new Error('Edited node Source/canonical mapping is inconsistent');
    if (!grouped.has(row.Path)) grouped.set(row.Path, []);
    grouped.get(row.Path).push(row);
  }
  const pending = [];
  // Preflight every affected asset and its owner meta before the first write.
  for (const [relative, changes] of grouped) {
    const file = await safePath(root, relative), meta = await safePath(root, relative + '.meta');
    if ((await fs.stat(file)).nlink > 1 || (await fs.stat(meta)).nlink > 1) throw new Error('Node asset/meta hard-link is protected');
    const original = await fs.readFile(file), metadata = await fs.readFile(meta);
    const before = snapshot.get(relative), companion = snapshot.get(relative + '.meta');
    const guid = metadata.toString('utf8').match(/^guid: ([a-f0-9]{32})\r?$/mi)?.[1];
    if (!before || digest(original) !== before.Hash || !companion || digest(metadata) !== companion.Hash || !guid || guid !== companion.Guid) throw new Error('Stale node asset or meta GUID snapshot: ' + relative);
    const rewritten = Buffer.from(rewriteNodeAsset(original.toString('utf8'), changes), 'utf8');
    pending.push({ relative, file, meta, original, metadata, rewritten, changes });
  }
  const stage = path.join(root, '.artifacts/naming-audit', 'Nodes' + randomUUID().replaceAll('-', ''));
  await safePath(root, slash(path.relative(root, stage)), true); await fs.mkdir(stage, { recursive: true });
  const journal = path.join(stage, 'Journal.json'), written = [];
  for (let index = 0; index < pending.length; index++) await fs.writeFile(path.join(stage, `${index}.original`), pending[index].original, { flag: 'wx' });
  await fs.writeFile(journal, JSON.stringify({ Status: 'PreparedNodes', Files: pending.map(row => ({ Path: row.relative, Before: digest(row.original), After: digest(row.rewritten) })) }, null, 2), { flag: 'wx' });
  try {
    for (const row of pending) { await fs.writeFile(row.file, row.rewritten); written.push(row); }
    for (const row of pending) if (await fileHash(row.file) !== digest(row.rewritten) || !(await fs.readFile(row.meta)).equals(row.metadata)) throw new Error('Node write/GUID verification failed');
    await fs.writeFile(journal, JSON.stringify({ Status: 'AppliedNodes', Files: pending.map(row => ({ Path: row.relative, Before: digest(row.original), After: digest(row.rewritten), Changes: row.changes.length })) }, null, 2));
  } catch (error) {
    const failures = [];
    for (const row of written.reverse()) try { await fs.writeFile(row.file, row.original); } catch (failure) { failures.push(failure.message); }
    throw new Error(`Node apply failed: ${error.message}; rollback ${failures.length ? failures.join('; ') : 'completed'}; journal ${journal}`);
  }
  return { status: 'AppliedNodes', files: pending.length, nodes: pending.reduce((sum, row) => sum + row.changes.length, 0), journal, filesMoved: false };
}

export async function writeCandidates(plan, directory) {
  const root = path.resolve(plan.workspace), output = path.resolve(directory);
  if (!output.startsWith(path.join(root, '.artifacts/naming-audit') + path.sep)) throw new Error('Candidate output must be a separate subdirectory under workspace .artifacts/naming-audit');
  await safePath(root, slash(path.relative(root, output)), true); await fs.mkdir(output, { recursive: true });
  const counts = Object.fromEntries([...new Set(plan.exceptions.map(row => row.Reason))].sort(compare).map(reason => [reason, plan.exceptions.filter(row => row.Reason === reason).length]));
  const virtualProof = plan.nodeChanges.filter(row => row.Resolution?.some(step => step.Via === 'PrefabInstanceFileIdXor')).map(({ Path, InstanceId, TargetGuid, TargetId, Source, Name, Resolution }) => ({ Path, InstanceId, TargetGuid, TargetId, Source, Name, Resolution }));
  const outputs = { 'MovePlan.json': plan, 'NameMapCandidate.json': plan.nameMap, 'SourceKeysCandidate.json': plan.sourceKeys, 'NodeLabelsCandidate.json': plan.nodeLabels, 'Exceptions.json': plan.exceptions, 'ExceptionCounts.json': counts, 'VariantProof.json': virtualProof, 'Review.json': plan.review };
  for (const name of [...Object.keys(outputs), 'MoveNotes.md']) {
    const file = await safePath(root, slash(path.relative(root, path.join(output, name))), true);
    try { if ((await fs.lstat(file)).nlink > 1) throw new Error('Candidate output has multiple hard links: ' + name); } catch (error) { if (error.code !== 'ENOENT') throw error; }
  }
  for (const [name, value] of Object.entries(outputs)) await fs.writeFile(path.join(output, name), JSON.stringify(value, null, 2) + '\n');
  const text = `# 命名迁移候选\n\n本输出未在main或镜像应用；默认referencesAdapted=false。这里只刷新当前文件树并生成候选，旧Inventory仅提供排除约定，旧文件内容/节点记录不会掩盖当前修改。\n\n\`\`\`json\n${JSON.stringify(plan.stats, null, 2)}\n\`\`\`\n\n## 保留与引用边界\n\n逐项见Exceptions.json，分类计数见ExceptionCounts.json，解析阻挡见Review.json。review为空只证明本工具的路径/身份解析无待决项，不能等同所有引用闭包已通过。SourceKeys和NodeLabels候选尚未写Config/Resources。\n\nC#及程序集文件名、同名业务prefab根、Unity/工具固定名、历史SQL迁移名、Luban明确源表约定保留；.codex/.agents整目录是ToolConfigurationBoundary，两个用户指令固定脚本入口为ConventionalEntry。equipment_enhancement_*是非Luban自定义CSV，提案改名必须先同步Tools/Config生成器输入/输出路径并重跑，不能回生旧名。其它生成器和Markdown/JSON引用同样需闭包适配。\n\n## 执行器范围\n\n文件移动器需显式--apply --references-adapted。先全批SHA256/meta GUID/目录与源表快照预检，再全部叶文件暂存；旧目录仅验证为空后rmdir，重建最终目录，故Windows目录与文件case-only也经过中转。所有内容字节/meta GUID保持，并复验目标SHA。新增后代、链接、现存目标、已编辑计划和Unity锁拒绝。镜像另需--mirror且相对源快照相同，--scope Assets可单独规划资源镜像。\n\n--apply-nodes也需--references-adapted，只验证全部受影响prefab/unity与meta的SHA/GUID，按GO fileID或PrefabInstanceId+TargetGuid+TargetId精确替m_Name/value，并核旧Source。不会移动文件或改BindingMap key/fileID/GUID。节点应用后原文件移动快照会陈旧，必须重建计划；C#源码变化不影响节点单独预检。两执行器都保存原文/移动journal，尚未做断电恢复演练。\n\n静态variant证明见VariantProof.json：${virtualProof.length}条以序列化m_SourcePrefab与唯一源GameObject反查；包含直接stripped指针和虚拟fileID XOR链。已核原文件数值匹配，但本子任务未启动Unity导出对象身份，不能将静态证明写成Unity/Player通过。\n\n## 节点覆盖\n\n--node-overrides JSON采用raw→canonical全局覆盖，raw相同统一，Name须PascalCase≤20；保留名单为精确C#根例外。canonical本身不再生成冲突的identity entry。引擎Clone/Instance后缀另列例外，BindingMap/配置字段不改；不按fileID生成不同后缀。NodeLabels固定表只是命名边界，动画及Find等使用处仍须由协调者适配和验收。\n\n本工具无UI/声音/特效改动，截图视听不适用；后续真实物理迁移须重新导入、运行加载测试与页面截图。\n`;
  await fs.writeFile(path.join(output, 'MoveNotes.md'), text);
}

async function main(args) {
  const options = {}; let apply = false, nodes = false;
  for (let index = 0; index < args.length; index++) {
    const flag = args[index];
    if (flag === '--plan') continue;
    if (flag === '--apply') { apply = true; continue; }
    if (flag === '--apply-nodes') { nodes = true; continue; }
    if (flag === '--mirror' || flag === '--references-adapted') { options[flag.slice(2)] = true; continue; }
    if (!['--workspace', '--inventory', '--scope', '--out', '--input', '--overrides', '--node-overrides'].includes(flag) || !args[index + 1] || args[index + 1].startsWith('--')) throw new Error('Invalid command line: ' + flag);
    options[flag.slice(2)] = args[++index];
  }
  if (!options.workspace) throw new Error('--workspace is required');
  if (apply && nodes) throw new Error('Choose either file moves or node-only apply');
  if (nodes) {
    if (!options.input) throw new Error('--apply-nodes requires --input MovePlan.json');
    const result = await applyNodes(JSON.parse(await fs.readFile(options.input, 'utf8')), options.workspace, { explicit: true, mirror: Boolean(options.mirror), referencesAdapted: Boolean(options['references-adapted']) });
    process.stdout.write(JSON.stringify(result, null, 2) + '\n'); return;
  }
  if (apply) {
    if (!options.input) throw new Error('--apply requires --input MovePlan.json');
    const result = await applyMovePlan(JSON.parse(await fs.readFile(options.input, 'utf8')), { workspace: options.workspace, explicit: true, mirror: Boolean(options.mirror), referencesAdapted: Boolean(options['references-adapted']) });
    process.stdout.write(JSON.stringify(result, null, 2) + '\n'); return;
  }
  const plan = await createMovePlan(options.workspace, { inventory: options.inventory ? JSON.parse(await fs.readFile(options.inventory, 'utf8')) : null, scopes: options.scope ? options.scope.split(',') : [], overrides: options.overrides ? JSON.parse(await fs.readFile(options.overrides, 'utf8')) : {}, nodeOverrides: options['node-overrides'] ? JSON.parse(await fs.readFile(options['node-overrides'], 'utf8')) : {} });
  if (options.out) { await writeCandidates(plan, options.out); process.stdout.write(JSON.stringify(plan.stats, null, 2) + '\n'); }
  else process.stdout.write(JSON.stringify(plan, null, 2) + '\n');
}
if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main(process.argv.slice(2)).catch(error => { process.stderr.write(error.message + '\n'); process.exitCode = 1; });
