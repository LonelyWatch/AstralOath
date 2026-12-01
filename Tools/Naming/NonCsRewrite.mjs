#!/usr/bin/env node
import fs from 'node:fs/promises';
import fsSync from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';

const ownRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const slash = value => value.replaceAll('\\', '/');
const hash = value => createHash('sha256').update(value).digest('hex');
let cachedRoot, cachedStamp, cachedData;
const validated = new WeakSet(), translations = new WeakMap();
function validateMap(data) {
  if (validated.has(data)) return data;
  if (!data || !Array.isArray(data.PathMoves)) throw new Error('Invalid NameMap PathMoves array');
  const from = new Set(), to = new Set(), names = new Set();
  for (const row of data.PathMoves) {
    for (const value of [row.From, row.To]) if (typeof value !== 'string' || !value || /[\\:]|^\//.test(value) || value.split('/').some(x => !x || x === '.' || x === '..')) throw new Error('Invalid project-relative NameMap path; cannot escape project');
    if (from.has(row.From.toLowerCase()) || to.has(row.To.toLowerCase())) throw new Error('Ambiguous NameMap path');
    from.add(row.From.toLowerCase()); to.add(row.To.toLowerCase());
  }
  for (const row of data.SourceNames ?? []) {
    if (typeof row.Name !== 'string' || !row.Name || typeof row.Source !== 'string' || !row.Source || names.has(row.Name)) throw new Error('Invalid or ambiguous source name');
    names.add(row.Name);
  }
  validated.add(data); return data;
}
function currentMap(root) {
  const file = path.join(root, 'Config/NameMap.json');
  if (!fsSync.existsSync(file)) { cachedRoot = cachedStamp = cachedData = undefined; return { PathMoves: [] }; }
  const stat = fsSync.statSync(file), stamp = `${stat.mtimeMs}:${stat.size}`;
  if (root !== cachedRoot || stamp !== cachedStamp) { cachedData = JSON.parse(fsSync.readFileSync(file, 'utf8').replace(/^\ufeff/, '')); cachedRoot = root; cachedStamp = stamp; }
  return cachedData;
}
function translate(value, rows, reverse = false) {
  let lookup = translations.get(rows);
  if (!lookup) { lookup = [new Map(rows.map(row => [row.From, row.To])), new Map(rows.map(row => [row.To, row.From]))]; translations.set(rows, lookup); }
  const map = lookup[reverse ? 1 : 0], parts = value.split('/');
  for (let count = parts.length; count > 0; count--) {
    const prefix = parts.slice(0, count).join('/');
    if (map.has(prefix)) return map.get(prefix) + value.slice(prefix.length);
  }
  return value;
}
export function resolveNamePath(root, value, data, { write = false, original = false } = {}) {
  if (typeof value !== 'string') return value;
  if (/^d:\/sevenepic(?:\/|$)/i.test(slash(value))) { if (write) throw new Error('D:/sevenepic is a read-only source'); return value; }
  root = path.resolve(root);
  const absolute = path.resolve(value);
  if (write) assertWritePath(absolute);
  if (!absolute.startsWith(root + path.sep)) return value;
  const registry = validateMap(data ?? currentMap(root)), rows = registry.PathMoves;
  const relative = slash(path.relative(root, absolute)), meta = relative.endsWith('.meta');
  const owner = meta ? relative.slice(0, -5) : relative;
  const logical = translate(owner, rows, true), target = original ? logical : translate(logical, rows);
  if (write && rows.length && !target.split('/').some(x => ['.artifacts', '.tools', 'Library', 'Temp', 'Logs', 'obj', 'bin', '__pycache__'].includes(x))) {
    const parts = target.split('/'), leaf = parts.pop(), stem = path.posix.parse(leaf).name;
    const fixed = new Set(['AGENTS.md', 'README.md', 'LICENSE', 'Dockerfile', 'NuGet.config', '__init__.py', 'global.json', 'launchSettings.json', 'manifest.json', 'package.json', 'package-lock.json', 'packages-lock.json', 'packages.lock.json', 'link.xml', 'csc.rsp', 'mcs.rsp', 'boot.config', 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props']);
    const special = new Set(['Assets', 'Editor', 'Resources', 'StreamingAssets', 'Gizmos', 'Plugins', 'Editor Default Resources', 'EditorDefaultResources', 'Android', 'iOS', 'WSA', 'WebGLTemplates', '.github', 'workflows']);
    const contract = registry.PreservedPaths?.includes(target) || fixed.has(leaf) || /\.(cs|csproj|sln|asmdef|asmref|dll|pdb)(\.bytes)?$/i.test(leaf) || /\/Migrations\/.*\.sql$|^Config\/Schema\/|^Config\/luban.conf$/.test(target) || (leaf.endsWith('.prefab') && registry.NodePreserved?.includes(stem));
    if (!contract && (!/^[A-Z][A-Za-z0-9]{0,19}$/.test(stem) || parts.some(x => !/^[A-Z][A-Za-z0-9]{0,19}$/.test(x) && !special.has(x)))) throw new Error(`Unmapped noncanonical project output; extend persistent NameMap first: ${target}`);
  }
  const result = path.join(root, target + (meta ? '.meta' : ''));
  if (write) assertWritePath(result);
  return result;
}
function assertWritePath(result) {
  let current = path.parse(result).root;
  for (const part of result.slice(current.length).split(path.sep).filter(Boolean)) {
    current = path.join(current, part);
    let stat; try { stat = fsSync.lstatSync(current); } catch (error) { if (error.code === 'ENOENT') break; throw error; }
    if (stat.isSymbolicLink() || (current === result && stat.nlink > 1)) throw new Error(`Write refuses symlink, junction or hardlink: ${current}`);
  }
}
export const readNamePath = value => resolveNamePath(ownRoot, value);
export const writeNamePath = value => resolveNamePath(ownRoot, value, undefined, { write: true });
export function originalProjectPath(value, root = ownRoot, data) {
  if (typeof value !== 'string') return value;
  const registry = validateMap(data ?? currentMap(root)), relative = slash(value), meta = relative.endsWith('.meta');
  return translate(meta ? relative.slice(0, -5) : relative, registry.PathMoves, true) + (meta ? '.meta' : '');
}
function applyEdits(source, edits) {
  const ordered = [...edits].map(x => ({ ...x, Children: [] })).sort((a, b) => a.Start - b.Start || b.End - a.End), roots = [], stack = [], review = [];
  for (const row of ordered) {
    if (source.slice(row.Start, row.End) !== row.Before) throw new Error('Stale source span');
    while (stack.length && stack.at(-1).End <= row.Start) stack.pop();
    if (stack.length) {
      const parent = stack.at(-1);
      if (row.End > parent.End || (row.Start === parent.Start && row.End === parent.End)) { review.push({ Reason: 'OverlappingEditsRequireManualReview', Line: row.Line }); parent.Blocked = true; continue; }
      parent.Children.push(row);
    } else roots.push(row);
    stack.push(row);
  }
  function compose(row) {
    if (row.Blocked) return row.Before;
    if (row.Children.length) {
      if (row.After.split(row.Before).length !== 2) { review.push({ Reason: 'OverlappingEditsRequireManualReview', Line: row.Line }); return row.Before; }
      let nested = row.Before;
      for (const child of [...row.Children].reverse()) {
        const offset = child.Start - row.Start;
        nested = nested.slice(0, offset) + compose(child) + nested.slice(offset + child.Before.length);
      }
      return row.After.replace(row.Before, nested);
    }
    return row.After;
  }
  let text = source;
  for (const row of roots.reverse()) text = text.slice(0, row.Start) + compose(row) + text.slice(row.End);
  return { Rewritten: text, Review: review };
}
async function tempMap(root, data, callback) {
  const directory = path.join(root, '.artifacts/naming-audit/noncs'); await fs.mkdir(directory, { recursive: true });
  const file = path.join(directory, `Map${process.pid}${Date.now()}.json`); await fs.writeFile(file, JSON.stringify(data), { flag: 'wx' });
  try { return await callback(file); } finally { await fs.unlink(file); }
}
export async function rewritePython(file, root, data) {
  const python = path.join(ownRoot, '.tools/mcp-venv/Scripts/python.exe');
  return tempMap(root, data, async map => {
    const result = spawnSync(python, [path.join(ownRoot, 'Tools/Naming/NonCsRewrite.py'), '--file', file, '--root', root, '--map', map], { encoding: 'utf8', maxBuffer: 16 * 1024 * 1024, env: { ...process.env, PYTHONIOENCODING: 'utf-8', PYTHONUTF8: '1', PYTHONPYCACHEPREFIX: path.join(root, '.artifacts/python-pycache') } });
    if (result.status !== 0) throw new Error(result.stderr || 'Python AST planning failed');
    return JSON.parse(result.stdout);
  });
}
export async function rewritePowerShell(file, root, data) {
  return tempMap(root, data, async map => {
    const result = spawnSync(process.env.POWERSHELL_EXE ?? 'pwsh', ['-NoProfile', '-File', path.join(ownRoot, 'Tools/Naming/NonCsRewrite.ps1'), '-NameScanFile', file, '-NameMapFile', map, '-NameRepositoryRoot', root], { encoding: 'utf8', maxBuffer: 8 * 1024 * 1024 });
    if (result.status !== 0) throw new Error(result.stderr || result.error?.message || 'PowerShell AST planning failed');
    const parsed = JSON.parse(result.stdout), source = await fs.readFile(file, 'utf8');
    // PowerShell's ParseFile omits the UTF-8 BOM from its AST coordinates.
    if (source.startsWith('\ufeff')) for (const edit of parsed.Edits) { edit.Start++; edit.End++; }
    const rewritten = applyEdits(source, parsed.Edits);
    return { Path: slash(path.relative(root, file)), Hash: hash(source), Edits: parsed.Edits, Rewritten: rewritten.Rewritten, Review: [...parsed.Review, ...rewritten.Review] };
  });
}
export async function rewriteNode(file, root, data) {
  const source = await fs.readFile(file, 'utf8'), relative = slash(path.relative(root, file)), edits = [], review = [];
  if (source.includes('// AstralOath naming I/O boundary')) return { Path: relative, Hash: hash(source), Edits: [], Rewritten: source, Review: [{ Reason: 'AlreadyInstrumentedReviewOnly' }] };
  const tokens = nodeTokens(source), fsAliases = new Set(), fsFunctions = new Map();
  const add = (start, end, after, reason) => { if (source.slice(start, end) !== after) edits.push({ Start: start, End: end, Before: source.slice(start, end), After: after, Reason: reason }); };
  function moduleSpecifier(token) {
    if (!token || token.Kind !== 'string' || !token.Value.startsWith('.')) return;
    const logical = slash(path.posix.normalize(path.posix.join(path.posix.dirname(relative), token.Value)));
    const moved = translate(logical, data.PathMoves ?? []);
    const current = translate(relative, data.PathMoves ?? []);
    let next = path.posix.relative(path.posix.dirname(current), moved); if (!next.startsWith('.')) next = './' + next;
    add(token.Start + 1, token.End - 1, next, 'ExactNodeModuleSpecifier');
  }
  for (let i = 0; i < tokens.length; i++) {
    const token = tokens[i];
    if (token.Value === 'import' || token.Value === 'export') {
      if (tokens[i + 1]?.Value === '(') {
        if (tokens[i + 2]?.Kind === 'string') moduleSpecifier(tokens[i + 2]);
        else review.push({ Reason: 'DynamicNodeSpecifierRequiresReview', Start: token.Start });
        continue;
      }
      if (tokens[i + 1]?.Kind === 'string') { moduleSpecifier(tokens[i + 1]); continue; }
      let end = i + 1;
      while (end < tokens.length && tokens[end].Value !== ';' && end < i + 80) {
        if (tokens[end].Value === 'from' && tokens[end + 1]?.Kind === 'string') {
          const spec = tokens[end + 1]; moduleSpecifier(spec);
          if (token.Value === 'import' && ['node:fs', 'fs', 'node:fs/promises', 'fs/promises'].includes(spec.Value)) {
            if (tokens[i + 1].Kind === 'identifier') fsAliases.add(tokens[i + 1].Value);
            for (let j = i + 1; j < end; j++) {
              if (tokens[j].Value === '*' && tokens[j + 1]?.Value === 'as') fsAliases.add(tokens[j + 2].Value);
              if (tokens[j].Kind === 'identifier' && !['as', 'from'].includes(tokens[j].Value) && tokens[j - 1]?.Value !== 'as') fsFunctions.set(tokens[j + 1]?.Value === 'as' ? tokens[j + 2]?.Value : tokens[j].Value, tokens[j].Value);
            }
          }
          break;
        }
        end++;
      }
    }
  }
  let boundaryCount = 0;
  const read = new Set(['readFile', 'readFileSync', 'existsSync', 'readdir', 'readdirSync', 'stat', 'statSync', 'lstat', 'lstatSync', 'access', 'accessSync', 'createReadStream', 'realpath', 'realpathSync']);
  const write = new Set(['writeFile', 'writeFileSync', 'appendFile', 'appendFileSync', 'mkdir', 'mkdirSync', 'unlink', 'unlinkSync', 'rm', 'rmSync', 'rmdir', 'rmdirSync', 'createWriteStream']);
  for (let i = 0; i < tokens.length; i++) {
    let name, open;
    if (fsAliases.has(tokens[i].Value) && tokens[i + 1]?.Value === '.' && tokens[i + 2]?.Kind === 'identifier' && tokens[i + 3]?.Value === '(') { name = tokens[i + 2].Value; open = i + 3; }
    else if (fsFunctions.has(tokens[i].Value) && tokens[i + 1]?.Value === '(') { name = fsFunctions.get(tokens[i].Value); open = i + 1; }
    else continue;
    const args = nodeArguments(tokens, open);
    const wrapArg = (index, output) => { const arg = args[index]; if (!arg) return; add(arg.Start, arg.End, `__names_${output ? 'write' : 'read'}(${source.slice(arg.Start, arg.End)})`, 'NativeNodeIO'); boundaryCount++; };
    if (read.has(name)) wrapArg(0, false);
    else if (write.has(name)) wrapArg(0, true);
    else if (/^(copyFile|rename)(Sync)?$/.test(name)) { wrapArg(0, name.startsWith('rename')); wrapArg(1, true); }
    else if (/^open(Sync)?$/.test(name)) {
      const flags = args[1] && source.slice(args[1].Start, args[1].End);
      if (/^['"][rwa][+axsrw]*['"]$/.test(flags ?? '')) wrapArg(0, /[wa+]/.test(flags));
      else review.push({ Reason: 'DynamicNodeOpenFlagsRequireReview', Start: tokens[i].Start });
    } else review.push({ Reason: 'UnclassifiedNodeFilesystemMethod', Expression: name, Start: tokens[i].Start });
  }
  if (boundaryCount) {
    let helper = path.posix.relative(path.posix.dirname(translate(relative, data.PathMoves ?? [])), 'Tools/Naming/NonCsRewrite.mjs'); if (!helper.startsWith('.')) helper = './' + helper;
    const insertion = source.startsWith('#!') ? source.indexOf('\n') + 1 : 0;
    add(insertion, insertion, `// AstralOath naming I/O boundary\nimport { readNamePath as __names_read, writeNamePath as __names_write } from ${JSON.stringify(helper)};\n`, 'ExplicitHelperBootstrap');
  }
  const rewritten = applyEdits(source, edits);
  return { Path: relative, Hash: hash(source), Edits: edits, Rewritten: rewritten.Rewritten, Review: [...review, ...rewritten.Review] };
}

// A lexical scanner, not a general JS codemod: comments, complete strings,
// templates and regex literals are opaque. Only validated import grammar and
// explicitly imported node:fs calls become candidates; unknown APIs are review.
function nodeTokens(source) {
  const result = []; let i = 0;
  while (i < source.length) {
    const start = i, char = source[i];
    if (/\s/.test(char)) { i++; continue; }
    if (source.startsWith('//', i)) { i = source.indexOf('\n', i); if (i < 0) break; continue; }
    if (source.startsWith('/*', i)) { const end = source.indexOf('*/', i + 2); i = end < 0 ? source.length : end + 2; continue; }
    if (['"', "'", '`'].includes(char)) {
      i++; while (i < source.length) { if (source[i] === '\\') i += 2; else if (source[i++] === char) break; }
      result.push({ Kind: char === '`' ? 'template' : 'string', Value: source.slice(start + 1, i - 1), Start: start, End: i }); continue;
    }
    if (char === '/' && (!result.length || ['=', '(', ',', ':', '[', 'return', '=>'].includes(result.at(-1).Value))) {
      i++; let bracket = false;
      while (i < source.length) { if (source[i] === '\\') i += 2; else { if (source[i] === '[') bracket = true; if (source[i] === ']') bracket = false; if (source[i++] === '/' && !bracket) break; } }
      while (/[a-z]/i.test(source[i] ?? '') && i < source.length) i++;
      result.push({ Kind: 'regex', Value: source.slice(start, i), Start: start, End: i }); continue;
    }
    if (/[A-Za-z_$]/.test(char)) { i++; while (i < source.length && /[A-Za-z0-9_$]/.test(source[i])) i++; result.push({ Kind: 'identifier', Value: source.slice(start, i), Start: start, End: i }); continue; }
    result.push({ Kind: 'punctuation', Value: char, Start: i, End: ++i });
  }
  return result;
}
function nodeArguments(tokens, open) {
  const result = []; let depth = 0, start = open + 1;
  for (let i = start; i < tokens.length; i++) {
    const value = tokens[i].Value;
    if (value === ')' && depth === 0) { if (i > start) result.push({ Start: tokens[start].Start, End: tokens[i - 1].End }); break; }
    if (value === ',' && depth === 0) { if (i > start) result.push({ Start: tokens[start].Start, End: tokens[i - 1].End }); start = i + 1; continue; }
    if (['(', '[', '{'].includes(value)) depth++; else if ([')', ']', '}'].includes(value)) depth--;
  }
  return result;
}
