#!/usr/bin/env node
// Read-only by default. Names are filesystem/GameObject labels, never C# symbols,
// BindingMap keys, configuration fields or identities inside a Spine package.
import fs from 'node:fs/promises';
import path from 'node:path';
import { createHash, randomUUID } from 'node:crypto';
import { fileURLToPath } from 'node:url';

const MAX = 20;
const FORMAT = 'AstralOathNamingPlan';
const EXCLUDED = new Set(['.git', '.artifacts', '.tools', '.vs', 'node_modules', 'Library', 'Temp', 'Logs', 'obj', 'bin', 'UserSettings', 'Bundles', 'Builds', 'Packages', 'ProjectSettings']);
const SPECIAL = new Set(['Editor', 'Resources', 'StreamingAssets', 'Gizmos', 'Plugins', 'Editor Default Resources', 'EditorDefaultResources', 'Standard Assets', 'Pro Standard Assets', 'Android', 'iOS', 'WSA', 'WebGLTemplates', 'x86', 'x86_64', 'arm64-v8a', 'armeabi-v7a']);
const CONVENTIONAL = new Set(['AGENTS.md', 'README.md', 'LICENSE', 'Dockerfile', 'NuGet.config', '__init__.py', 'global.json', 'launchSettings.json', 'manifest.json', 'package-lock.json', 'package.json', 'packages-lock.json', 'packages.lock.json', 'pyproject.toml', 'pyrightconfig.json', 'link.xml', 'csc.rsp', 'mcs.rsp', 'boot.config', 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props']);
const SYMBOL_EXTENSIONS = new Set(['.cs', '.csproj', '.sln', '.asmdef', '.asmref', '.dll', '.pdb']);
const TEXT_EXTENSIONS = new Set(['.cs', '.mjs', '.js', '.py', '.ps1', '.md', '.html', '.json', '.yaml', '.yml', '.xml', '.uxml', '.uss', '.shader', '.shadervariants', '.asset', '.prefab', '.unity', '.csv', '.tsv', '.txt', '.config', '.props', '.targets', '.asmdef', '.asmref']);
const SHORT = { Equipment: 'Equip', Information: 'Info', Description: 'Desc', Configuration: 'Config', Character: 'Char', Background: 'Bg', Foreground: 'Fg', Experience: 'Exp', Notification: 'Notice', Enhancement: 'Enhance', Promotion: 'Promote', Awakening: 'Awaken', Illustration: 'Art', Inventory: 'Bag', Animation: 'Anim', Resource: 'Res', Material: 'Mat', Controller: 'Ctrl', Definition: 'Def', Attribute: 'Attr', Quantity: 'Qty', Statistics: 'Stats', Horizontal: 'Horiz', Vertical: 'Vert', Management: 'Manage', Selected: 'Select', Selection: 'Select', Collection: 'Collect' };
const slash = value => value.replaceAll('\\', '/');
const hash = value => createHash('sha256').update(value).digest('hex');
const compare = (a, b) => a < b ? -1 : a > b ? 1 : 0;
const extension = name => path.posix.extname(name);
const stem = name => name.slice(0, name.length - extension(name).length);
const idOf = entry => entry.kind === 'node' ? `${entry.path}#${entry.fileId}` : entry.path;

export const isCompliantName = name => typeof name === 'string' && /^[A-Z][A-Za-z0-9]*$/.test(name) && name.length <= MAX;

export function normalizeName(name, { key = name } = {}) {
  if (typeof name !== 'string' || !name.trim()) throw new Error('A non-empty name is required');
  if (/[^\x00-\x7f]/.test(name)) throw new Error('Non-ASCII names need a manual semantic English override');
  const parts = name.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/([A-Z])([A-Z][a-z])/g, '$1 $2').match(/[A-Za-z]+|[0-9]+/g);
  if (!parts?.length) throw new Error('Name has no readable ASCII words');
  const words = parts.map(word => /^\d+$/.test(word) ? word : word[0].toUpperCase() + word.slice(1));
  if (/^\d/.test(words[0])) words.unshift('N');
  const full = words.join('');
  if (full.length <= MAX) return full;
  const digits = words.filter(word => /^\d+$/.test(word)).join('');
  if (digits.length > 12) throw new Error('Long numeric identities need a manual semantic override');
  const compactWords = words.map(word => SHORT[word] ?? word);
  const budget = MAX - 4 - digits.length;
  let alphaLength = compactWords.filter(word => !/^\d+$/.test(word)).join('').length;
  // Retain numeric tokens at their original positions. Prefer full leading words
  // and semantic dictionary abbreviations before shortening trailing words.
  while (alphaLength > budget) {
    let reduced = false;
    for (let i = compactWords.length - 1; i >= 0 && alphaLength > budget; i--) {
      if (!/^\d+$/.test(compactWords[i]) && compactWords[i].length > 1) {
        compactWords[i] = compactWords[i].slice(0, -1); alphaLength--; reduced = true;
      }
    }
    if (!reduced) throw new Error('Too many word identities need a manual semantic override');
  }
  return `${compactWords.join('')}${hash(key).slice(0, 4).toUpperCase()}`;
}

// Pure fallback shared with Core/NodeLabel. Static Nodes-table collisions are
// resolved once for the whole project, never by this node's fileID or hierarchy.
export function formatNodeLabel(raw) {
  const value = raw == null ? '' : String(raw);
  const suffix = value.match(/(?:[ \t]*\((?:Clone|Instance)\))+$/)?.[0] ?? '';
  const name = suffix ? value.slice(0, -suffix.length) : value;
  if (isCompliantName(name)) return name + suffix;
  const compact = name.replace(/[^A-Za-z0-9]/g, '');
  const fallback = () => `Node${compact.slice(0, 8)}${hash(name).slice(0, 8).toUpperCase()}`;
  if (!compact || /^\d+$/.test(compact) || /^[A-Fa-f0-9]{32}$/.test(compact)) return fallback() + suffix;
  try { return normalizeName(name.replace(/[^\x00-\x7f]/g, ' '), { key: name }) + suffix; }
  catch { return fallback() + suffix; }
}

function excludedReason(relative) {
  const parts = relative.split('/');
  if (parts.some(part => EXCLUDED.has(part))) return 'GeneratedCacheBuildOrUnityProjectDirectory';
  if (parts.some(part => /^(ThirdParty|Plugins|BinarySpine)$/i.test(part)) || relative.startsWith('Assets/TextMesh Pro/') || relative === 'Assets/TextMesh Pro' || relative.startsWith('Tools/Mcp/Server')) return 'PinnedThirdPartyOrBinarySpine';
  return null;
}

function preservedReason(entry, csNames, spineDirs) {
  const parts = entry.path.split('/');
  if (excludedReason(entry.path)) return 'ProtectedThirdPartyOrUnityDirectory';
  if (entry.kind === 'directory' && SPECIAL.has(entry.name)) return 'UnitySpecialDirectory';
  if (spineDirs.some(dir => entry.path === dir || entry.path.startsWith(`${dir}/`))) return 'SpineSourceFamilyIdentity';
  if (/\.(skel(?:\.bytes)?|spine|atlas(?:\.txt)?)$/i.test(entry.path)) return 'SpineInternalIdentity';
  if (entry.kind !== 'directory' && SYMBOL_EXTENSIONS.has(extension(entry.path).toLowerCase())) return 'CSharpOrAssemblySymbolFilename';
  if (entry.kind !== 'directory' && (CONVENTIONAL.has(path.posix.basename(entry.path)) || parts.some(part => part.startsWith('.')))) return 'ConventionalToolOrRepositoryName';
  if (entry.kind === 'file' && entry.path.endsWith('.prefab') && csNames.has(stem(path.posix.basename(entry.path)))) return 'CSharpViewPrefabFilenameContract';
  if (entry.kind === 'node' && entry.root && csNames.has(entry.name)) return 'CSharpViewRootNameContract';
  return null;
}

const violationList = name => [(/\s/.test(name) ? 'Whitespace' : null), (!/^[A-Z][A-Za-z0-9]*$/.test(name) ? 'NotPascalCase' : null), ([...name].length > MAX ? 'Over20' : null)].filter(Boolean);
function decodeScalar(raw) {
  if (raw.startsWith('"')) return JSON.parse(raw);
  if (raw.startsWith("'")) return raw.slice(1, -1).replaceAll("''", "'");
  return raw;
}
function documents(text) {
  return [...text.matchAll(/^--- !u!(\d+) &(-?\d+)[^\r\n]*\r?\n([\s\S]*?)(?=^--- !u!|(?![\s\S]))/gm)].map(match => ({ classId: match[1], fileId: match[2], body: match[3], index: match.index, whole: match[0] }));
}
function nodeRecords(text, assetPath, sourceHash) {
  const docs = documents(text);
  const transforms = new Map(docs.filter(doc => ['4', '224'].includes(doc.classId)).map(doc => [doc.fileId, { go: doc.body.match(/^  m_GameObject: \{fileID: (-?\d+)/m)?.[1], parent: doc.body.match(/^  m_Father: \{fileID: (-?\d+)/m)?.[1] }]));
  const goParents = new Map([...transforms.values()].map(value => [value.go, transforms.get(value.parent)?.go ?? '0']));
  return docs.filter(doc => doc.classId === '1' && doc.body.startsWith('GameObject:')).flatMap(doc => {
    const row = doc.body.match(/^  m_Name: ([^\r\n]*)/m);
    if (!row) return [];
    const name = decodeScalar(row[1]);
    return [{ kind: 'node', path: assetPath, fileId: doc.fileId, parentId: goParents.get(doc.fileId) ?? '0', root: (goParents.get(doc.fileId) ?? '0') === '0', name, hash: sourceHash, violations: violationList(name) }];
  });
}

export async function scanWorkspace(workspace) {
  const root = await fs.realpath(path.resolve(workspace));
  const entries = [], excluded = [], texts = [];
  let metaCompanions = 0;
  async function walk(relative) {
    const children = await fs.readdir(path.join(root, relative), { withFileTypes: true });
    for (const child of children.sort((a, b) => compare(a.name, b.name))) {
      const filePath = slash(path.join(relative, child.name));
      const reason = excludedReason(filePath);
      if (child.isSymbolicLink() || reason) { excluded.push({ path: filePath, reason: child.isSymbolicLink() ? 'SymbolicLinkOrJunction' : reason }); continue; }
      if (child.name.endsWith('.meta')) { metaCompanions++; continue; }
      const entry = { kind: child.isDirectory() ? 'directory' : 'file', path: filePath, name: child.isDirectory() ? child.name : stem(child.name), violations: violationList(child.isDirectory() ? child.name : stem(child.name)) };
      entries.push(entry);
      if (child.isDirectory()) { await walk(filePath); continue; }
      const stat = await fs.stat(path.join(root, filePath));
      entry.size = stat.size;
      // Large binary sources are reported, not copied or read into RAM to invent a
      // safe-to-apply fingerprint. Such operations remain review-only in the plan.
      if (stat.size <= 16 * 1024 * 1024) {
        const data = await fs.readFile(path.join(root, filePath));
        entry.hash = hash(data);
        if (TEXT_EXTENSIONS.has(extension(filePath).toLowerCase()) && !data.includes(0)) {
          const text = data.toString('utf8');
          texts.push({ path: filePath, text });
          if (/\.(prefab|unity)$/i.test(filePath)) entries.push(...nodeRecords(text, filePath, entry.hash));
        }
      }
      try {
        const companion = await fs.readFile(path.join(root, `${filePath}.meta`));
        entry.meta = { hash: hash(companion), guid: companion.toString('utf8').match(/^guid: ([a-f0-9]{32})\r?$/mi)?.[1] ?? null };
      } catch (error) { if (error.code !== 'ENOENT') throw error; }
    }
  }
  await walk('');
  const csNames = new Set(entries.filter(entry => entry.path.endsWith('.cs')).map(entry => entry.name.split('.')[0]));
  const spineDirs = [...new Set(entries.filter(entry => /\.(skel(?:\.bytes)?|spine|atlas(?:\.txt)?)$/i.test(entry.path)).map(entry => path.posix.dirname(entry.path)))];
  for (const entry of entries) entry.preservedReason = preservedReason(entry, csNames, spineDirs);
  return { formatVersion: 1, workspace: root, rules: { maxBasenameLength: MAX, pascalCase: '^[A-Z][A-Za-z0-9]*$', extensionsExcludedFromLength: true }, entries, excluded, texts, stats: { files: entries.filter(x => x.kind === 'file').length, directories: entries.filter(x => x.kind === 'directory').length, nodes: entries.filter(x => x.kind === 'node').length, violations: entries.filter(x => x.violations.length).length, preserved: entries.filter(x => x.preservedReason).length, metaCompanions, excludedSubtrees: excluded.length } };
}

function adaptInventory(inventory) {
  if (inventory.entries) return inventory.entries;
  // The repository audit is a tracked-file baseline. Missing fingerprints and
  // PrefabInstance override locators are intentional review blockers, not guesses.
  const metaOwners = new Map((inventory.files ?? []).filter(entry => entry.path.endsWith('.meta')).map(entry => [entry.metadataTargetPath ?? entry.path.slice(0, -5), entry]));
  return [...(inventory.files ?? []).filter(entry => !entry.path.endsWith('.meta')).map(entry => ({ ...entry, kind: 'file', name: entry.stem ?? stem(path.posix.basename(entry.path)), meta: metaOwners.has(entry.path) ? { hash: metaOwners.get(entry.path).hash ?? null, guid: metaOwners.get(entry.path).guid ?? null } : entry.meta })), ...(inventory.directories ?? []).map(entry => ({ ...entry, kind: 'directory' })), ...(inventory.nodes ?? []).map(entry => ({ ...entry, sourceKind: entry.kind, kind: 'node', override: entry.kind !== 'GameObjectName' }))];
}

function referencesFor(texts, operations) {
  const candidates = new Map(), evidence = [];
  for (const op of operations) {
    for (const name of op.kind === 'file' ? new Set([op.from, path.posix.basename(op.from), stem(path.posix.basename(op.from))]) : [op.from]) {
      if (!candidates.has(name)) candidates.set(name, []);
      candidates.get(name).push(op);
    }
  }
  for (const source of texts) {
    const dynamicName = source.path.endsWith('.cs') ? source.text.match(/\.name\b/) : null;
    if (dynamicName && operations.some(op => op.kind === 'file' && op.from.startsWith('Assets/'))) evidence.push({ path: source.path, line: source.text.slice(0, dynamicName.index).split('\n').length, match: dynamicName[0], action: 'ReviewOnly', reason: 'NeedsObjectNameMapping: Unity import filename may feed Object.name identities; resolve consumer scope before renaming assets', operationIds: operations.filter(op => op.kind === 'file' && op.from.startsWith('Assets/')).map(op => op.from) });
    const nameSpans = documents(source.text).filter(doc => doc.classId === '1' && doc.body.startsWith('GameObject:')).flatMap(doc => {
      const row = doc.whole.match(/^  m_Name: ([^\r\n]*)/m);
      if (!row) return [];
      const start = doc.index + row.index + '  m_Name: '.length;
      return [{ start, end: start + row[1].length, fileId: doc.fileId }];
    });
    for (const [match, related] of candidates) {
      let offset = -1;
      while ((offset = source.text.indexOf(match, offset + 1)) >= 0) {
        const ownName = related.some(op => op.kind === 'node' && op.path === source.path && nameSpans.some(span => span.fileId === String(op.fileId) && offset >= span.start && offset + match.length <= span.end));
        if (ownName) continue;
        evidence.push({ path: source.path, line: source.text.slice(0, offset).split('\n').length, match, operationIds: related.map(op => op.kind === 'node' ? `${op.path}#${op.fileId}` : op.from), action: 'ReviewOnly', reason: /(^|\/)Config\//i.test(source.path) ? 'Configuration fields and values must be distinguished by schema' : 'Path/name literal needs semantic rewrite at exact source span' });
        break;
      }
    }
  }
  return evidence;
}

export function buildPlan(inventory, { overrides = {} } = {}) {
  const entries = adaptInventory(inventory).map(entry => ({ ...entry }));
  const csNames = new Set(entries.filter(entry => entry.path.endsWith('.cs')).map(entry => entry.name.split('.')[0]));
  const spineDirs = [...new Set(entries.filter(entry => entry.kind === 'file' && /\.(skel(?:\.bytes)?|spine|atlas(?:\.txt)?)$/i.test(entry.path)).map(entry => path.posix.dirname(entry.path)))];
  const operations = [], preserved = [], review = [], referenceReview = [];
  const used = new Map();
  const scope = entry => entry.kind === 'node' ? `${entry.path}#${entry.parentId ?? 'unknown'}` : path.posix.dirname(entry.path);
  for (const entry of entries) {
    entry.preservedReason ??= preservedReason(entry, csNames, spineDirs);
    if (entry.preservedReason) preserved.push({ path: entry.path, fileId: entry.fileId, name: entry.name, reason: entry.preservedReason, violations: entry.violations ?? violationList(entry.name) });
    const key = scope(entry);
    if (!used.has(key)) used.set(key, new Set());
    if (isCompliantName(entry.name) || entry.preservedReason) used.get(key).add((entry.name + (entry.kind === 'file' ? extension(entry.path) : '')).toLowerCase());
  }
  for (const entry of entries.sort((a, b) => compare(idOf(a), idOf(b)))) {
    if (entry.preservedReason || isCompliantName(entry.name)) continue;
    if (entry.kind === 'directory') { review.push({ kind: 'directory', path: entry.path, name: entry.name, proposedName: (() => { try { return normalizeName(entry.name); } catch { return null; } })(), reason: 'Directory moves require separate reviewed ancestor/descendant and preserved-entry scope' }); continue; }
    if (entry.override) { review.push({ ...entry, reason: 'PrefabInstance name override requires target GUID/fileID semantic resolution' }); continue; }
    let name;
    try { name = overrides[idOf(entry)] ?? normalizeName(entry.name, { key: idOf(entry) }); }
    catch (error) { review.push({ path: entry.path, kind: entry.kind, fileId: entry.fileId, name: entry.name, reason: error.message }); continue; }
    if (!isCompliantName(name)) throw new Error(`Invalid manual name for ${idOf(entry)}`);
    const ext = entry.kind === 'file' ? extension(entry.path) : '';
    const occupied = used.get(scope(entry));
    let salt = 0;
    while (occupied.has((name + ext).toLowerCase())) {
      const suffix = hash(`${idOf(entry)}:${salt++}`).slice(0, 4).toUpperCase();
      name = name.slice(0, MAX - suffix.length) + suffix;
    }
    occupied.add((name + ext).toLowerCase());
    if (entry.kind === 'node') operations.push({ kind: 'node', path: entry.path, fileId: entry.fileId, from: entry.name, to: name, hash: entry.hash ?? null });
    else {
      const to = path.posix.join(path.posix.dirname(entry.path), name + ext);
      const op = { kind: 'file', from: entry.path, to, hash: entry.hash ?? null, caseOnly: entry.path.toLowerCase() === to.toLowerCase() };
      if (entry.meta) op.companion = { from: `${entry.path}.meta`, to: `${to}.meta`, hash: entry.meta.hash, guid: entry.meta.guid };
      if (entry.meta && (!entry.meta.hash || !entry.meta.guid)) review.push({ path: entry.path, reason: 'Metadata GUID/hash require current-worktree hydration before applying audit input' });
      operations.push(op);
    }
    if (!entry.hash) review.push({ path: entry.path, fileId: entry.fileId, reason: 'Source content fingerprint absent; read-only mapping only' });
  }
  // Evidence is a queue for semantic review, not an automatic string-replace list.
  // Binary/custom payload internals and configuration FIELD names remain intact.
  referenceReview.push(...referencesFor(inventory.texts ?? [], operations));
  if (!inventory.texts) referenceReview.push(...(inventory.referenceReview ?? []));
  if (inventory.references && !Array.isArray(inventory.references)) {
    for (const [category, rows] of Object.entries(inventory.references)) if (Array.isArray(rows)) for (const row of rows) referenceReview.push({ ...row, category, action: 'ReviewOnly' });
  }
  return { format: FORMAT, formatVersion: 1, workspace: inventory.workspace, rules: { maxBasenameLength: MAX, pascalCase: '^[A-Z][A-Za-z0-9]*$' }, operations, preserved, review, referenceReview, stats: { filesPlanned: operations.filter(x => x.kind === 'file').length, nodesPlanned: operations.filter(x => x.kind === 'node').length, preserved: preserved.length, reviewRequired: review.length, referenceReview: referenceReview.length, baseline: inventory.stats ?? inventory.summary ?? null }, rewritePolicy: 'Only GameObject m_Name by fileID is implemented. Literal path, generator labels, hierarchy lookup, Unity Object.name, Addressables/YooAsset stable address, manifest and PrefabInstance override rewrites require reviewed semantic migrations. Generator name output may share a key with BindingMap: split only object.name, never replace the common key. GUIDs, C# symbols, BindingMap keys, protocol/config fields and Spine internal identities never receive blind substitutions.' };
}

export function rewriteNodeNames(text, changes) {
  let output = text;
  const spans = [];
  for (const change of changes) {
    if (!isCompliantName(change.to)) throw new Error('Invalid node target name');
    const doc = documents(text).find(doc => doc.classId === '1' && doc.fileId === String(change.fileId) && doc.body.startsWith('GameObject:'));
    if (!doc) throw new Error(`GameObject fileID ${change.fileId} not found`);
    const row = doc.whole.match(/^  m_Name: ([^\r\n]*)/m);
    if (!row || decodeScalar(row[1]) !== change.from) throw new Error(`Stale node name at fileID ${change.fileId}`);
    const start = doc.index + row.index + '  m_Name: '.length;
    spans.push({ start, length: row[1].length, value: change.to });
  }
  if (new Set(spans.map(span => span.start)).size !== spans.length) throw new Error('Duplicate node fileID changes');
  for (const span of spans.sort((a, b) => b.start - a.start)) output = output.slice(0, span.start) + span.value + output.slice(span.start + span.length);
  return output;
}

function checkedRelative(relative) {
  if (typeof relative !== 'string' || !relative || relative.includes('\\') || relative.startsWith('/') || relative.includes(':') || relative.split('/').some(part => !part || part === '.' || part === '..' || /[<>"|?*\x00-\x1f]/.test(part) || /[. ]$/.test(part) || /^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)/i.test(part))) throw new Error(`Invalid workspace path: ${relative}`);
  return relative;
}
async function safePath(root, relative, allowMissing = false) {
  checkedRelative(relative);
  const absolute = path.resolve(root, relative);
  if (!absolute.startsWith(root + path.sep)) throw new Error(`Path leaves workspace: ${relative}`);
  const parts = relative.split('/');
  for (let i = 1; i <= parts.length; i++) {
    try { if ((await fs.lstat(path.join(root, ...parts.slice(0, i)))).isSymbolicLink()) throw new Error(`Protected symlink/junction path: ${relative}`); }
    catch (error) { if (allowMissing && error.code === 'ENOENT' && i === parts.length) break; throw error; }
  }
  return absolute;
}

export async function applyPlan(plan, { workspace, explicit = false } = {}) {
  if (!explicit) throw new Error('Explicit apply intent is required');
  if (plan.format !== FORMAT || plan.formatVersion !== 1) throw new Error('Unsupported naming plan');
  const root = await fs.realpath(path.resolve(workspace));
  try { await fs.lstat(path.join(root, 'Temp/UnityLockfile')); throw new Error('Unity Editor lockfile exists; close the Editor before staging assets and meta files'); }
  catch (error) { if (error.code !== 'ENOENT') throw error; }
  if (path.resolve(plan.workspace).toLowerCase() !== root.toLowerCase()) throw new Error('Plan workspace does not match explicit workspace');
  if (plan.review.length || plan.referenceReview.length) throw new Error('Unresolved semantic/reference review prevents apply');
  const current = await scanWorkspace(root);
  const byId = new Map(current.entries.map(entry => [idOf(entry), entry]));
  const renames = [], changes = new Map(), originals = new Map();
  for (const op of plan.operations) {
    if (!['file', 'node'].includes(op.kind)) throw new Error('Unsupported operation kind');
    const source = op.kind === 'file' ? op.from : op.path;
    await safePath(root, source);
    if ((await fs.stat(path.join(root, source))).nlink > 1) throw new Error(`Protected hard-link count on source: ${source}`);
    const entry = byId.get(op.kind === 'file' ? source : `${source}#${op.fileId}`);
    if (!entry || entry.preservedReason || excludedReason(source)) throw new Error(`Protected/preserved source path: ${source}`);
    if (entry.hash !== op.hash || !op.hash) throw new Error(`Stale source hash: ${source}`);
    if (op.kind === 'node') {
      if (!changes.has(source)) changes.set(source, []);
      changes.get(source).push(op); continue;
    }
    await safePath(root, op.to, true);
    if (excludedReason(op.to) || path.posix.dirname(op.from) !== path.posix.dirname(op.to) || extension(op.from) !== extension(op.to) || !isCompliantName(stem(path.posix.basename(op.to)))) throw new Error(`Invalid/protected target path: ${op.to}`);
    renames.push({ from: op.from, to: op.to });
    if (Boolean(entry.meta) !== Boolean(op.companion)) throw new Error(`Missing or unexpected meta companion: ${source}`);
    if (entry.meta) {
      const companion = op.companion;
      if (companion.from !== `${op.from}.meta` || companion.to !== `${op.to}.meta` || entry.meta.hash !== companion.hash) throw new Error(`Stale or invalid meta companion: ${source}`);
      if (!entry.meta.guid || entry.meta.guid !== companion.guid) throw new Error(`Meta GUID changed: ${source}`);
      await safePath(root, companion.from); await safePath(root, companion.to, true);
      renames.push({ from: companion.from, to: companion.to });
    }
  }
  if (referencesFor(current.texts, plan.operations).length) throw new Error('Current source references require semantic review; editing the plan cannot suppress evidence');
  if (new Set(renames.map(op => op.from)).size !== renames.length || new Set(renames.map(op => op.to.toLowerCase())).size !== renames.length) throw new Error('Duplicate source/target paths');
  for (const op of renames) {
    try {
      await fs.lstat(path.join(root, op.to));
      if (op.from.toLowerCase() !== op.to.toLowerCase()) throw new Error(`Target path already exists: ${op.to}`);
    } catch (error) { if (error.code !== 'ENOENT') throw error; }
  }
  for (const [source, nodeChanges] of changes) {
    const before = await fs.readFile(path.join(root, source));
    originals.set(source, before);
    for (const change of nodeChanges) if (hash(before) !== change.hash) throw new Error(`Stale source hash: ${source}`);
    rewriteNodeNames(before.toString('utf8'), nodeChanges);
  }
  // Preflight is complete. Stage BOTH the asset and its original meta through
  // distinct paths, including case-only renames on case-insensitive Windows.
  const moves = [], written = [];
  try {
    for (const [source, nodeChanges] of changes) { await fs.writeFile(path.join(root, source), rewriteNodeNames(originals.get(source).toString('utf8'), nodeChanges)); written.push(source); }
    const staged = [];
    for (const op of renames) {
      const temp = path.posix.join(path.posix.dirname(op.from), `.Naming${randomUUID().replaceAll('-', '')}.tmp`);
      await safePath(root, temp, true);
      await fs.rename(path.join(root, op.from), path.join(root, temp)); moves.push({ from: op.from, to: temp }); staged.push({ from: temp, to: op.to });
    }
    for (const op of staged) { await fs.rename(path.join(root, op.from), path.join(root, op.to)); moves.push(op); }
  } catch (error) {
    const rollbackErrors = [];
    for (const op of [...moves].reverse()) try { await fs.rename(path.join(root, op.to), path.join(root, op.from)); } catch (failure) { rollbackErrors.push(failure.message); }
    for (const source of written) try { await fs.writeFile(path.join(root, source), originals.get(source)); } catch (failure) { rollbackErrors.push(failure.message); }
    throw new Error(`Apply failed: ${error.message}; rollback ${rollbackErrors.length ? rollbackErrors.join('; ') : 'completed'}`);
  }
  return { status: 'Applied', filesRenamed: plan.operations.filter(x => x.kind === 'file').length, nodesRenamed: plan.operations.filter(x => x.kind === 'node').length, moves };
}

async function main(argv) {
  const flags = new Set(['--scan', '--plan', '--apply']);
  const options = {};
  let mode;
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (flags.has(arg)) { if (mode) throw new Error('Choose one of --scan, --plan or --apply'); mode = arg; }
    else if (['--workspace', '--input', '--out', '--overrides'].includes(arg)) { if (!argv[i + 1] || argv[i + 1].startsWith('--')) throw new Error(`Missing ${arg} value`); options[arg.slice(2)] = argv[++i]; }
    else throw new Error(`Unknown argument: ${arg}`);
  }
  if (!mode || !options.workspace) throw new Error('Usage: Names.mjs --scan|--plan|--apply --workspace ROOT [--input JSON] [--out JSON] [--overrides JSON]');
  let result;
  if (mode === '--apply') {
    if (!options.input) throw new Error('--apply requires an explicit --input reviewed plan file');
    result = await applyPlan(JSON.parse(await fs.readFile(options.input, 'utf8')), { workspace: options.workspace, explicit: true });
  } else {
    const inventory = options.input ? JSON.parse(await fs.readFile(options.input, 'utf8')) : await scanWorkspace(options.workspace);
    if (path.resolve(inventory.workspace).toLowerCase() !== path.resolve(options.workspace).toLowerCase()) throw new Error('Input inventory workspace does not match explicit workspace');
    result = mode === '--scan' ? inventory : buildPlan(inventory, { overrides: options.overrides ? JSON.parse(await fs.readFile(options.overrides, 'utf8')) : {} });
    // Text corpus is internal reference evidence; never dump complete source files.
    if (mode === '--scan' && result.texts) { result = { ...result, referenceReview: buildPlan(result).referenceReview }; delete result.texts; }
  }
  const json = JSON.stringify(result, null, 2) + '\n';
  if (options.out) await fs.writeFile(options.out, json);
  else process.stdout.write(json);
}
if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main(process.argv.slice(2)).catch(error => { process.stderr.write(`${error.message}\n`); process.exitCode = 1; });
