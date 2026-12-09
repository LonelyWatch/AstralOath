import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';
import { validatePathRules } from '../../Tools/CheckPaths.mjs';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const base = path.join(repo, '.artifacts/PathReview/Guard/Fixtures');
const registry = { schemaVersion: 1, environment: 'ASTRAL_SOURCE_ROOT', origins: [
  { id: 'SevenEpic', relativeDirectory: '' },
  { id: 'SevenEpicRaw', relativeDirectory: '%E5%8E%9F%E5%A7%8B%E8%B5%84%E6%BA%90' },
] };

function fixture(t, entries = {}) {
  fs.mkdirSync(base, { recursive: true });
  const root = fs.mkdtempSync(path.join(base, 'Case'));
  const values = { 'Config/SourceOrigins.json': JSON.stringify(registry), ...entries };
  for (const [relative, content] of Object.entries(values)) {
    const file = path.join(root, relative); fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, typeof content === 'string' ? content : JSON.stringify(content));
  }
  // Keep the tiny input fixtures as review evidence; no application data or external source is used.
  return { root, files: Object.keys(values), check() { return validatePathRules(root, this.files); } };
}
const codes = result => result.errors.map(error => error.code);

test('tracked project filenames include meta and directory components rather than metadata-wide exemption', t => {
  const f = fixture(t, { 'Assets/Game/中文/图标.png.meta': 'guid: abc', 'Assets/Game/Ascii.asset': 'ok' });
  assert.ok(codes(f.check()).includes('NonAsciiFilePath'));
});

test('actual Config path rejects Chinese while adjacent Chinese UI label and stable address remain valid', t => {
  const f = fixture(t, { 'Config/Views.json': { sourcePath: 'Assets/Game/图标.png', title: '购买旗帜', address: '战斗/英雄' } });
  const errors = f.check().errors;
  assert.deepEqual(errors.map(error => [error.code, error.pointer]), [['NonAsciiPathValue', '/sourcePath']]);
});

test('personal project roots in Config are rejected on both Windows slash conventions', t => {
  const f = fixture(t, { 'Config/Build.json': { projectRoot: 'D:/UnityProjects/AstralOath', inputPath: 'C:\\Users\\Admin\\Source.json' } });
  assert.deepEqual(codes(f.check()).sort(), ['PersonalMachinePath', 'PersonalMachinePath']);
});

test('registered UTF8 percent encoded source identity remains portable without touching external disk', t => {
  const f = fixture(t, { 'Config/Art.json': { sourceDirectory: 'SevenEpicRaw/img', sourcePath: 'SevenEpicRaw/effect/Skill.cfx' } });
  assert.deepEqual(f.check().errors, []);
});

test('unregistered external root is a real diagnostic rather than accepted ASCII', t => {
  const f = fixture(t, { 'Config/Art.json': { sourceDirectory: 'MissingOrigin/img' } });
  assert.ok(codes(f.check()).includes('UnknownSourceOrigin'));
});

test('source registry rejects raw Unicode and noncanonical encoded traversal', t => {
  for (const relativeDirectory of ['原始资源', '%2e%2e/Outside']) {
    const f = fixture(t, { 'Config/SourceOrigins.json': { ...registry, origins: [{ id: 'SevenEpicRaw', relativeDirectory }] } });
    assert.ok(codes(f.check()).includes('InvalidSourceOrigin'), relativeDirectory);
  }
});

test('declared source manifest cannot hide Chinese disk source behind a generic source field', t => {
  const f = fixture(t, { 'Assets/Game/Common/Res/SourceManifest.json': { assets: [{ source: 'effect/原图.cfx', path: 'Assets/Game/Common/Res/Skill.png' }] } });
  assert.ok(codes(f.check()).includes('NonAsciiPathValue'));
});

test('URL, original FMOD event and display text are not rewritten or interpreted as disk roots', t => {
  const f = fixture(t, { 'Config/Info.json': { sourceUrl: 'https://example.test/原图.png', voiceEventPath: 'event:/voc/skill/c_ras_skill_01', name: '技能路径/说明', description: '中文 UI 原版文案', address: 'battle/skills/火焰' } });
  const before = fs.readFileSync(path.join(f.root, 'Config/Info.json'));
  assert.deepEqual(f.check().errors, []);
  assert.deepEqual(fs.readFileSync(path.join(f.root, 'Config/Info.json')), before);
});

test('legacy NameMap node/source identity is distinct from the physical PathMoves destinations', t => {
  const f = fixture(t, { 'Config/NameMap.json': { PathMoves: [{ From: 'Assets/Old.png', To: 'Assets/Game/新图.png' }], SourceNames: [{ Name: 'Skill', Source: '原骨骼技能' }], Nodes: [{ Name: 'Caption', Source: '中文标题' }] } });
  assert.deepEqual(f.check().errors.map(error => error.pointer), ['/PathMoves/0/To']);
});

test('formal CSV sourcePath rejects duplicate skills segment and still parses quoted comma correctly', t => {
  const f = fixture(t, { 'Config/Tables/Assets.csv': '##,address,sourcePath,title\r\n,ui/skill,Assets/Game/skills/skills/Icon.png,"技能,原文"\r\n' });
  assert.deepEqual(codes(f.check()), ['DuplicateSkillSegment']);
});

test('CSV path ASCII checks do not reject localized UI cells or stable resource identifiers', t => {
  const f = fixture(t, { 'Config/Tables/Assets.csv': '##,address,sourcePath,title\n,技能/火焰,Assets/Game/Icon.png,购买旗帜\n' });
  assert.deepEqual(f.check().errors, []);
});

test('system Unity installation and explicit existing ReplayCache policy are limited allowed defaults', t => {
  const f = fixture(t, { 'Config/Host.json': { editorPath: 'C:/Program Files/Unity/Hub/Editor/2022.3.62f3/Editor/Unity.exe', replayCachePath: 'D:/AstralOathData/ReplayCache' } });
  assert.deepEqual(f.check().errors, []);
});

test('third-party filename ownership exemption does not exempt a project-owned metadata filename', t => {
  const f = fixture(t, { 'Assets/ThirdParty/供应商/README.md': 'upstream', 'Assets/Game/Common/中文.meta': 'project' });
  assert.deepEqual(f.check().errors.map(error => error.file), ['Assets/Game/Common/中文.meta']);
});

test('explicit-file-list CLI returns failure for a real fixture and never writes the Config', t => {
  const f = fixture(t, { 'Config/Bad.json': { sourceDirectory: 'UnknownSource/img' } });
  const list = path.join(f.root, 'Tracked.json'); fs.writeFileSync(list, JSON.stringify(f.files));
  const result = spawnSync(process.execPath, [path.join(repo, 'Tools/CheckPaths.mjs'), '--root', f.root, '--files-from', list, '--json'], { encoding: 'utf8' });
  assert.equal(result.status, 1, result.stderr);
  assert.ok(JSON.parse(result.stdout).errors.some(error => error.code === 'UnknownSourceOrigin'));
  assert.equal(JSON.parse(fs.readFileSync(path.join(f.root, 'Config/Bad.json'), 'utf8')).sourceDirectory, 'UnknownSource/img');
});

test('Config leaf source filenames and custom disk Path fields cannot bypass ASCII while descriptive sourceText stays Chinese', t => {
  const f = fixture(t, { 'Config/Art.json': { source: '原图.png', skeletonPath: 'Assets/Game/骨骼.json', sourceText: '原版路径/界面说明' } });
  assert.deepEqual(f.check().errors.map(error => [error.code, error.pointer]), [
    ['NonAsciiPathValue', '/source'], ['NonAsciiPathValue', '/skeletonPath'],
  ]);
});

test('registered source IDs reject encoded separators and unknown namespace instead of resolving them as local files', t => {
  const f = fixture(t, { 'Config/Art.json': { sourceRoot: 'SevenEpicRaw/%2FOutside', sourceDirectory: 'SevenEpicExtra/Unknown/img' } });
  assert.deepEqual(codes(f.check()), ['InvalidSourcePath', 'UnknownSourceOrigin']);
});

test('source contracts distinguish bare ImportManifest keys, qualified inputs and physical assets from untouched raw skeleton IDs', t => {
  const f = fixture(t, {
    'Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json': { sourceRoot: 'SevenEpicRaw', entries: [{ source: 'effect/Skill.cfx', path: 'Assets/Game/Skill.bytes', address: 'battle/技能' }] },
    'Assets/Game/Bootstrap/EntryAssetSources.json': { assets: [{ source: 'SevenEpicRaw/effect/Skill.cfx', asset: 'Assets/Game/Skill.png', inputs: [{ path: 'SevenEpicExtra/Unknown/Skill.atlas' }] }] },
    'Assets/Game/Models/Hero.json': { source: '原版技能', skins: [{ attachment: '中文骨骼/部件', path: '内部身份' }] },
  });
  assert.deepEqual(f.check().errors.map(error => [error.code, error.pointer]), [
    ['UnknownSourceOrigin', '/assets/0/inputs/0/path'],
  ]);
});

test('uppercase JSON extension uses JSON field validation rather than accidental CSV parsing', t => {
  const f = fixture(t, { 'Config/Art.JSON': { sourcePath: 'Assets/Game/中文.png' } });
  assert.deepEqual(codes(f.check()), ['NonAsciiPathValue']);
});

test('CSV newline and quoted-comma text do not conceal a real path violation or convert display text into a disk path', t => {
  const f = fixture(t, { 'Config/Tables/Art.csv': '##,sourcePath,text\r\n,Assets/Game/中文.png,"skills/skills/只是说明,\n中文第二行"\r\n' });
  assert.deepEqual(codes(f.check()), ['NonAsciiPathValue']);
});

test('malformed structured JSON and a tracked path escape fail closed without reading outside the fixture', t => {
  const f = fixture(t, { 'Config/Broken.json': '{' }); f.files.push('../Outside.json');
  assert.deepEqual(codes(f.check()).sort(), ['UnreadableStructuredFile', 'UnsafeTrackedPath']);
});

test('D drive policy is limited to ReplayCache and cannot whitelist another arbitrary absolute project directory', t => {
  const f = fixture(t, { 'Config/Paths.json': { replayCachePath: 'D:/AstralOathData/Other', inputPath: 'D:/Builds/Project' } });
  assert.deepEqual(codes(f.check()), ['AbsoluteProjectPath', 'AbsoluteProjectPath']);
});

test('bare source keys in manifest remain relative while a reviewed Entry source may refer to a real project asset', t => {
  const f = fixture(t, {
    'Assets/Game/Common/Res/Textures/SourceManifest.json': { assets: [{ source: 'img/_icon.png', path: 'Assets/Game/Common/Res/Icon.png' }] },
    'Assets/Game/Bootstrap/EntryAssetSources.json': { assets: [{ source: 'Assets/Game/Common/Res/Sounds/UiConfirm.wav', asset: 'Assets/Game/Common/Res/Sounds/UiConfirm.wav' }] },
  });
  assert.deepEqual(f.check().errors, []);
});

test('a manifest-local parent asset reference inside the project is allowed but an actual project escape is rejected', t => {
  const f = fixture(t, { 'Assets/Game/Modules/Arena/Res/Animations/Formation/Source.json': {
    files: [{ asset: '../DraftFeedback/Particles/Light.png', source: 'SevenEpicRaw/particle/Light.sct' }],
    outputPath: '../../../../../../../../Outside.png',
  } });
  assert.deepEqual(f.check().errors.map(error => [error.code, error.pointer]), [['UnsafePathValue', '/outputPath']]);
});

test('a project asset source does not let sourceRoot bypass its logical-origin contract', t => {
  const f = fixture(t, { 'Config/Art.json': { sourceRoot: 'Assets/Game/External', sourceDirectory: 'Config/Files' } });
  assert.deepEqual(codes(f.check()), ['UnknownSourceOrigin', 'UnknownSourceOrigin']);
});

test('URL-valued sourceRoot is not an origin reference while an actual sourceUrl remains descriptive', t => {
  const f = fixture(t, { 'Config/Art.json': { sourceRoot: 'https://example.test/source', sourceUrl: 'https://example.test/原图' } });
  assert.deepEqual(f.check().errors.map(error => [error.code, error.pointer]), [['UnknownSourceOrigin', '/sourceRoot']]);
});

test('an index-content reader validates the supplied snapshot without trusting a different working-tree Config', t => {
  const f = fixture(t, { 'Config/Art.json': { sourcePath: 'Assets/Game/本地未提交.png' } });
  const result = validatePathRules(f.root, f.files, { readText(file) {
    return file === 'Config/Art.json' ? '{"sourcePath":"Assets/Game/Staged.png"}' : fs.readFileSync(path.join(f.root, file), 'utf8');
  } });
  assert.deepEqual(result.errors, []);
  assert.ok(fs.readFileSync(path.join(f.root, 'Config/Art.json'), 'utf8').includes('本地未提交'));
});

test('actual Luban conf JSON dataDir is a physical config path despite its non-json extension', t => {
  const f = fixture(t, { 'Config/luban.conf': { schemaFiles: [{ fileName: 'Schema' }], dataDir: '表格' } });
  assert.deepEqual(f.check().errors.map(error => [error.code, error.pointer]), [['NonAsciiPathValue', '/dataDir']]);
});

test('Luban schema input filename is validated after XML entity decoding while labels and comments stay descriptive', t => {
  const f = fixture(t, { 'Config/Schema/Test.xml': '<module name="中文界面"><!-- input="旧路径.csv" --><table name="中文名称" input="&#x4E2D;.csv"/><table name="Other" input="C:/Users/Admin/Table.csv"/></module>' });
  assert.deepEqual(codes(f.check()), ['NonAsciiPathValue', 'PersonalMachinePath']);
});

test('a quoted schema display description containing path-looking text is not another XML attribute', t => {
  const f = fixture(t, { 'Config/Schema/Test.xml': '<module name="Demo"><table name="A" input="Art.csv" description="input=\'中文文案.csv\'"/></module>' });
  assert.deepEqual(f.check().errors, []);
});

test('declared logical origin cannot be empty in JSON or unregistered in a CSV sourceRoot column', t => {
  const f = fixture(t, {
    'Config/Art.json': { sourceDirectory: '' },
    'Config/Tables/Art.csv': '##,sourceRoot,sourcePath\n,MissingOrigin,Assets/Game/Skill.png\n',
  });
  assert.deepEqual(codes(f.check()), ['UnknownSourceOrigin', 'UnknownSourceOrigin']);
});
