import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { execFileSync } from 'node:child_process';

// Exact source-field contracts reviewed with the authors: 43 documents / 1474 original pointers.
// Array indices are generalized so new rows inherit the same semantic field role.
// Other provenance fields may be bare relative keys; raw Spine/CFX JSON is not scanned.
const qualifiedPointers = new Map([
  ["Assets/Game/Bootstrap/EntryAssetSources.json", ["/assets/*/inputs/*/path", "/assets/*/source"]],
  ["Assets/Game/Common/Res/Textures/EquiEnhanBadSour94B4.json", ["/records/*/source"]],
  ["Assets/Game/Common/Res/Textures/Quantity/Source.json", ["/sourceRoot"]],
  ["Assets/Game/Common/Res/UiSource.json", ["/layoutEvidence/*/source", "/originalAssets/*/source", "/sourceRoot"]],
  ["Assets/Game/Modules/Arena/Configs/FilterChoices.json", ["/sources/*/path", "/textures/*/source"]],
  ["Assets/Game/Modules/Arena/Res/Animations/DraftFeedback/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/Arena/Res/Animations/Formation/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/Effects/FilterFxSource.json", ["/icons/*/source", "/sourceTables/*/path"]],
  ["Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/FilterCombatSrc.json", ["/source", "/sourceLayout"]],
  ["Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/FilterSetsSource.json", ["/icons/*/source"]],
  ["Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/FilterStarSource.json", ["/source"]],
  ["Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/FilterToggleSrc.json", ["/icons/*/source", "/sourceLayout"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/ActionFeedback/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/Cinematic/Source.json", ["/entries/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/Death/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/Death/SourceOnline.json", ["/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/Hud/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/Invincible/Source.json", ["/files/*/source", "/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/PvpGate/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/Shield/Source.json", ["/files/*/source", "/source", "/sourceMapping/table"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/Sleep/Source.json", ["/files/*/source", "/source", "/sourceMapping/table"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/Stun/Source.json", ["/files/*/source", "/source", "/sourceMapping/table"]],
  ["Assets/Game/Modules/BattleScene/Res/Effects/TurnEntry/Source.json", ["/atlas/source", "/atlasAlias/source", "/page/source", "/skeleton/source", "/turnFocus/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Online/AstraOaBattArriv8916/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Online/AstraOatBattResu5357/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Online/AstralOathOnlineHud/Source.json", ["/sourceRoot"]],
  ["Assets/Game/Modules/BattleScene/Res/Sounds/Source.json", ["/evidence/*/source", "/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Textures/Backgrounds/BgImportManifestB249.json", ["/entries/*/atlasSource", "/entries/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Textures/Hud/Damage/Source.json", ["/assets/*/source", "/sourceRoot"]],
  ["Assets/Game/Modules/BattleScene/Res/Textures/Hud/Readiness/Source.json", ["/assets/*/source", "/sourceRoot"]],
  ["Assets/Game/Modules/BattleScene/Res/Textures/Hud/SourceManifest.json", ["/assets/*/source", "/layoutEvidence/*/source", "/sourceRoot"]],
  ["Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/BattleScene/Res/Textures/Replay/Source.json", ["/files/*/source", "/reference/layout/*"]],
  ["Assets/Game/Modules/BattleScene/Res/Units/Slime/Source.json", ["/files/*/source"]],
  ["Assets/Game/Modules/ChannelChat/Res/ChatSource.json", ["/sourceRoot"]],
  ["Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json", ["/sourceRoot"]],
  ["Assets/Game/Modules/Home/Res/Textures/Inventory/ArtifactRestore/SourceManifest.json", ["/materials/*/source"]],
  ["Assets/Game/Modules/Home/Res/Textures/Inventory/More/SourceManifest.json", ["/collapsedLobbyNavigation/coverageVariant/source"]],
  ["Assets/Game/Modules/PlayerProfile/Res/ProfileSource.json", ["/sourceRoot"]],
  ["Assets/Game/Modules/Shop/Res/Effects/Motion/Source.json", ["/sourceRoot"]],
  ["Assets/Game/Modules/Shop/Res/Textures/Commerce/Source.json", ["/sourceRoot"]],
  ["Config/BattleFrenzy/Art.json", ["/sourceDirectory"]],
  ["Config/BattleScene/GardenStage.json", ["/sourceDirectory"]],
]);
const reviewedSources = new Set(qualifiedPointers.keys());

const diskKeys = /^(?:path|paths|file|files|filename|directory|directories|folder|folders|root|workspace|projectroot|output|input|asset|sourceroot|sourcelayout|atlassource)$|(?:paths?|files?|dirs?|directories|folders)$/i;
const keyName = key => key.replaceAll('_', '').toLowerCase();
const nonAscii = value => /[^\x00-\x7f]/.test(value);
const uri = value => /^[a-z][a-z0-9+.-]{1,}:/.test(value) && !/^file:/i.test(value);
const absolute = value => /^(?:[a-z]:[\\/]|[\\/]{2}|\/)/i.test(value);
const personal = value => /^(?:file:\/*)?(?:[a-z]:[\\/](?:Users|UnityProjects)(?:[\\/]|$)|\/(?:Users|home)\/)/i.test(value);
const pointerPart = value => String(value).replaceAll('~', '~0').replaceAll('/', '~1');
const thirdParty = name => name.startsWith('Assets/ThirdParty/') ||
  name.startsWith('Packages/') && !/^Packages\/com\.astraloath\./.test(name);

function decodeSource(value, allowEmpty = false) {
  if (typeof value !== 'string' || nonAscii(value)) throw new Error('Source IDs use ASCII UTF-8 percent encoding.');
  if (allowEmpty && value === '') return '';
  return value.split('/').map(segment => {
    const decoded = decodeURIComponent(segment);
    if (!decoded || decoded === '.' || decoded === '..' || /[\x00-\x1f\\/:]/.test(decoded) || /[. ]$/.test(decoded) || /^(?:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\..*)?$/i.test(decoded))
      throw new Error('Unsafe source path segment.');
    const canonical = encodeURIComponent(decoded).replace(/[!'()*]/g, char => '%' + char.charCodeAt(0).toString(16).toUpperCase());
    if (canonical !== segment) throw new Error('Noncanonical source-path encoding.');
    return decoded;
  }).join('/');
}

function parseCsv(text) {
  const rows = [], row = []; let cell = '', quoted = false;
  for (let i = 0; i < text.length; i++) {
    const char = text[i];
    if (char === '"') {
      if (quoted && text[i + 1] === '"') { cell += '"'; i++; }
      else { if (!quoted && cell) throw new Error('Unexpected CSV quote.'); quoted = !quoted; }
    } else if (!quoted && (char === ',' || char === '\r' || char === '\n')) {
      row.push(cell); cell = '';
      if (char !== ',') { if (char === '\r' && text[i + 1] === '\n') i++; rows.push([...row]); row.length = 0; }
    } else cell += char;
  }
  if (quoted) throw new Error('Unclosed CSV field.');
  if (cell || row.length) { row.push(cell); rows.push(row); }
  return rows;
}

function xmlPaths(text) {
  const attributes = [], content = text.replace(/<!--[\s\S]*?-->|<!\[CDATA\[[\s\S]*?\]\]>/g, '');
  const entities = { amp: '&', lt: '<', gt: '>', apos: "'", quot: '"' };
  for (const tag of content.matchAll(/<[A-Za-z][\w:.-]*(?:[^<>"']|"[^"]*"|'[^']*')*>/g)) {
    for (const match of tag[0].matchAll(/([A-Za-z_:][\w:.-]*)\s*=\s*(["'])([\s\S]*?)\2/g)) {
      if (!/^(?:input|file|filename|path|sourcepath|directory|datadir)$/i.test(match[1])) continue;
      const value = match[3].replace(/&(#x[0-9a-f]+|#\d+|[a-z]+);/gi, (_, entity) => {
        if (entity[0] === '#') return String.fromCodePoint(Number.parseInt(entity.slice(entity[1].toLowerCase() === 'x' ? 2 : 1), entity[1].toLowerCase() === 'x' ? 16 : 10));
        if (!(entity in entities)) throw new Error('Unresolved entity in a schema path attribute.');
        return entities[entity];
      });
      attributes.push({ key: match[1], value });
    }
  }
  return attributes;
}

export function validatePathRules(root, trackedPaths, { readText } = {}) {
  root = path.resolve(root);
  const errors = [], documents = new Map(); let structuredFiles = 0;
  const report = (code, file, pointer, message) => errors.push({ code, file, pointer, message });
  const load = file => {
    if (readText) return readText(file).replace(/^\uFEFF/, '');
    const full = path.join(root, ...file.split('/'));
    for (let current = full; current !== root; current = path.dirname(current)) {
      if (fs.lstatSync(current).isSymbolicLink()) throw new Error('Tracked content traverses a reparse or symlink.');
    }
    if (fs.statSync(full).size > 32 * 1024 * 1024) throw new Error('Structured document exceeds 32MiB.');
    return fs.readFileSync(full, 'utf8').replace(/^\uFEFF/, '');
  };
  const files = [...new Set(trackedPaths)].sort();
  for (const file of files) {
    if (typeof file !== 'string' || /[\x00-\x1f\x7f\\]/.test(file) || absolute(file) || file.split('/').some(part => !part || part === '.' || part === '..')) {
      report('UnsafeTrackedPath', String(file), '', 'Expected a repository-relative canonical tracked path.'); continue;
    }
    if (thirdParty(file)) continue;
    if (nonAscii(file)) report('NonAsciiFilePath', file, '', 'Project-owned disk filename components must be ASCII.');
    const config = file.startsWith('Config/');
    const manifest = reviewedSources.has(file) || /\/(?:SourceManifest|ImportManifest)\.json$/i.test(file);
    const luban = file === 'Config/luban.conf', schema = /^Config\/Schema\/.*\.xml$/i.test(file);
    if (!config && !manifest || !/\.(?:json|csv)$/i.test(file) && !luban && !schema) continue;
    try {
      const text = load(file);
      documents.set(file, file.toLowerCase().endsWith('.json') || luban ? JSON.parse(text) : schema ? xmlPaths(text) : parseCsv(text)); structuredFiles++;
    } catch (error) { report('UnreadableStructuredFile', file, '', error.message); }
  }

  const origins = [];
  const registry = documents.get('Config/SourceOrigins.json');
  if (registry) {
    try {
      if (registry.schemaVersion !== 1 || !/^[A-Z][A-Z0-9_]*$/.test(registry.environment) || !Array.isArray(registry.origins) || !registry.origins.length)
        throw new Error('Invalid source-origin registry shape.');
      const ids = new Set(), directories = new Set();
      for (const row of registry.origins) {
        if (typeof row.id !== 'string' || !/^[A-Za-z][A-Za-z0-9]*(?:\/[A-Za-z][A-Za-z0-9]*)*$/.test(row.id)) throw new Error('Invalid logical origin ID.');
        const directory = decodeSource(row.relativeDirectory, true).toLowerCase();
        if (ids.has(row.id.toLowerCase()) || directories.has(directory)) throw new Error('Duplicate or ambiguous source origin.');
        ids.add(row.id.toLowerCase()); directories.add(directory); origins.push(row.id);
      }
      origins.sort((a, b) => b.length - a.length);
    } catch (error) { report('InvalidSourceOrigin', 'Config/SourceOrigins.json', '/origins', error.message); }
  }

  function check(value, file, pointer, key, qualified = false) {
    if (qualified && !value) { report('UnknownSourceOrigin', file, pointer, 'A logical source origin must not be empty.'); return; }
    if (typeof value !== 'string' || !value || uri(value) && !qualified) return;
    if (personal(value)) { report('PersonalMachinePath', file, pointer, 'Configuration must not fix a personal user or project root.'); return; }
    if (nonAscii(value)) { report('NonAsciiPathValue', file, pointer, 'Physical paths and source IDs must be ASCII; original external names use SourceOrigins encoding.'); return; }
    const traversal = value.replaceAll('\\', '/').split('/').some(part => part === '.' || part === '..');
    const projectPath = /^(?:Assets|Config|Tools|Tests|Server|Shared|Packages)\//.test(value);
    const resolved = path.resolve(root, projectPath ? '' : path.dirname(file), value.replaceAll('\\', path.sep));
    if (/[\x00-\x1f\x7f]/.test(value) || traversal && (qualified || resolved !== root && !resolved.startsWith(root + path.sep))) {
      report('UnsafePathValue', file, pointer, 'Path contains control characters or escapes its project/source boundary.'); return;
    }
    if (/(?:^|[\\/])skills[\\/]skills(?:[\\/]|$)/i.test(value)) {
      report('DuplicateSkillSegment', file, pointer, 'A source skills directory must not be prepended twice.'); return;
    }
    if (qualified) {
      const origin = origins.find(id => value === id || value.startsWith(id + '/'));
      if (!origin) { report('UnknownSourceOrigin', file, pointer, 'Expected a logical source ID from Config/SourceOrigins.json.'); return; }
      try { if (value !== origin) decodeSource(value.slice(origin.length + 1)); }
      catch (error) { report('InvalidSourcePath', file, pointer, error.message); }
      return;
    }
    if (absolute(value) || /^file:/i.test(value)) {
      const normalized = value.replaceAll('\\', '/');
      const system = /^[A-Za-z]:\/Program Files(?: \(x86\))?\//.test(normalized);
      const storage = /cachepath$/i.test(key) && /^D:\/AstralOathData\/ReplayCache(?:\/|$)/.test(normalized);
      if (!system && !storage) report('AbsoluteProjectPath', file, pointer, 'Use a project-relative path or a registered logical source root.');
    }
  }

  for (const [file, document] of documents) {
    if (file === 'Config/SourceOrigins.json') continue;
    if (/^Config\/Schema\/.*\.xml$/i.test(file)) {
      document.forEach((attribute, index) => check(attribute.value, file, `/attributes/${index}/${attribute.key}`, attribute.key));
      continue;
    }
    if (file.toLowerCase().endsWith('.csv')) {
      const [header = [], ...rows] = document;
      rows.forEach((row, rowIndex) => row.forEach((value, column) => {
        const key = keyName(header[column] ?? '');
        if (diskKeys.test(key)) check(value, file, `/rows/${rowIndex + 2}/${header[column]}`, key, ['sourceroot', 'sourcedirectory'].includes(key));
      }));
      continue;
    }
    const sourceManifest = reviewedSources.has(file) || /\/(?:SourceManifest|ImportManifest)\.json$/i.test(file);
    function visit(value, pointer, key = '') {
      if (typeof value === 'string') {
        const normalized = keyName(key);
        const nameMapPath = file === 'Config/NameMap.json' && (/^\/PathMoves\/\d+\/(?:From|To)$/.test(pointer) || /^\/PreservedPaths\/\d+$/.test(pointer));
        const pattern = pointer.replace(/\/\d+(?=\/|$)/g, '/*');
        const reviewedSource = qualifiedPointers.get(file)?.includes(pattern) === true;
        const sourceRoot = ['sourceroot', 'sourcedirectory'].includes(normalized);
        const sourceValue = sourceManifest && (reviewedSource || sourceRoot);
        const relativeImportSource = file.endsWith('/ImportManifest.json') && /^\/entries\/\d+\/source$/.test(pointer);
        const configSource = file.startsWith('Config/') && ['sourceroot', 'sourcedirectory'].includes(normalized);
        const configSourceFile = file.startsWith('Config/') && normalized === 'source' && /[\\/]|\.[A-Za-z0-9]{1,8}$/.test(value);
        const relativeSource = sourceManifest && ['source', 'sourcelayout', 'atlassource'].includes(normalized) && /[\\/]|\.[A-Za-z0-9]{1,8}$/.test(value);
        const physicalProject = /^(?:Assets|Config|Tools|Tests|Server|Shared|Packages)\//.test(value);
        // Identity tables hold original node/source names, not physical disk paths.
        if (file === 'Config/NameMap.json' && !nameMapPath) return;
        if (personal(value) || nameMapPath || sourceValue || relativeSource || configSource || configSourceFile || diskKeys.test(normalized))
          check(value, file, pointer, normalized, (sourceValue || configSource) && !relativeImportSource && !(physicalProject && !sourceRoot));
      } else if (Array.isArray(value)) value.forEach((item, index) => visit(item, `${pointer}/${index}`, key));
      else if (value && typeof value === 'object') for (const [childKey, child] of Object.entries(value)) visit(child, `${pointer}/${pointerPart(childKey)}`, childKey);
    }
    visit(document, '');
  }
  return { files: files.length, structuredFiles, errors };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    const args = process.argv.slice(2), options = {};
    for (let index = 0; index < args.length; index++) {
      const name = args[index];
      if (name === '--json') options.json = true;
      else if (['--root', '--files-from'].includes(name) && args[index + 1] && !args[index + 1].startsWith('--')) options[name.slice(2)] = args[++index];
      else throw new Error('Usage: node Tools/CheckPaths.mjs [--root directory] [--files-from tracked.json] [--json]');
    }
    const root = path.resolve(options.root ?? path.join(path.dirname(fileURLToPath(import.meta.url)), '..'));
    const names = options['files-from'] ? JSON.parse(fs.readFileSync(options['files-from'], 'utf8').replace(/^\uFEFF/, '')) :
      execFileSync('git', ['ls-files', '-z'], { cwd: root, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 }).split('\0').filter(Boolean);
    if (!Array.isArray(names) || names.some(name => typeof name !== 'string')) throw new Error('Tracked input must be an array of relative filenames.');
    const result = validatePathRules(root, names);
    if (options.json) console.log(JSON.stringify(result));
    else {
      for (const error of result.errors) console.error(`${error.code}: ${error.file}${error.pointer} ${error.message}`);
      console.log(`Path validation: ${result.files} tracked paths, ${result.structuredFiles} structured files, ${result.errors.length} errors`);
    }
    process.exitCode = result.errors.length ? 1 : 0;
  } catch (error) { console.error(`Path validation failed: ${error.message}`); process.exitCode = 2; }
}
