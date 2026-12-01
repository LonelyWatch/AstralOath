import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const repository = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const loaded = await import('../../Tools/Naming/Names.mjs').catch(error => ({ loadError: error }));
function api(name) {
  assert.equal(typeof loaded[name], 'function', `${name} must be implemented (${loaded.loadError?.code ?? 'export absent'})`);
  return loaded[name];
}
async function fixture(t, files) {
  const base = path.join(repository, '.artifacts/naming-audit/test-runs');
  await fs.mkdir(base, { recursive: true });
  const root = await fs.mkdtemp(path.join(base, 'Case'));
  t.after(() => fs.rm(root, { recursive: true, force: true }));
  for (const [name, value] of Object.entries(files)) {
    await fs.mkdir(path.dirname(path.join(root, name)), { recursive: true });
    await fs.writeFile(path.join(root, name), value);
  }
  return root;
}
const meta = 'fileFormatVersion: 2\nguid: 1234567890abcdef1234567890abcdef\n';
const prefab = name => `%YAML 1.1\n--- !u!1 &42\nGameObject:\n  m_Name: ${name}\n  m_IsActive: 1\n--- !u!114 &43\nMonoBehaviour:\n  key: keep_protocol_field\n  m_Name: Not A Node\n`;

test('normalization removes separators and retains numeric identity', () => {
  const normalize = api('normalizeName');
  assert.equal(normalize('hero_skill-icon 02'), 'HeroSkillIcon02');
  assert.equal(normalize('CPAmount'), 'CPAmount');
  assert.equal(normalize('N01'), 'N01');
  assert.equal(normalize('01'), 'N01');
});
test('compliance counts the complete stem, not its first dot segment', () => {
  const valid = api('isCompliantName');
  assert.equal(valid('HeroSkillIcon02'), true);
  for (const value of ['heroIcon', 'Hero.Icon', 'Hero Icon', '_Hero', 'A'.repeat(21)]) assert.equal(valid(value), false);
});
test('long names stay readable and obtain deterministic collision suffixes', () => {
  const normalize = api('normalizeName');
  const a = normalize('HeroEquipmentInformationBackground');
  assert.match(a, /^HeroEquip/);
  assert.match(a, /[A-F0-9]{4}$/);
  assert.ok(a.length <= 20);
  assert.equal(a, normalize('HeroEquipmentInformationBackground'));
  assert.notEqual(a, normalize('HeroEquipmentInformationBackgroundLayer'));
  assert.match(normalize('Hero2Equipment14InformationBackground'), /^Hero2Equip14/);
});
test('non ASCII labels require a semantic override instead of invented hashes', () => {
  const normalize = api('normalizeName');
  assert.throws(() => normalize('奖励弹板'), /manual|semantic|ASCII/i);
  assert.throws(() => normalize(''), /empty|name/i);
});
test('scan includes files, directories and only GameObject names', async t => {
  const root = await fixture(t, { 'Assets/UI test/menu_panel.prefab': prefab('Hero Skill 2'), 'Assets/UI test/menu_panel.prefab.meta': meta });
  const result = await api('scanWorkspace')(root);
  assert.ok(result.entries.some(x => x.kind === 'file' && x.path === 'Assets/UI test/menu_panel.prefab'));
  assert.ok(result.entries.some(x => x.kind === 'directory' && x.name === 'UI test'));
  assert.ok(result.entries.some(x => x.kind === 'node' && x.fileId === '42' && x.name === 'Hero Skill 2'));
  assert.equal(result.entries.some(x => x.kind === 'node' && x.name === 'Not A Node'), false);
  assert.equal(result.stats.metaCompanions, 1);
});
test('scan quantifies retained C# symbols, paired View prefabs and special directories', async t => {
  const root = await fixture(t, {
    'Assets/Game/ThisViewNameIsLongerThanTwenty.cs': 'class ThisViewNameIsLongerThanTwenty {}',
    'Assets/Game/ThisViewNameIsLongerThanTwenty.prefab': prefab('ThisViewNameIsLongerThanTwenty'),
    'Assets/Game/Resources/icon_bad.png': 'pixels',
    'Assets/ThirdParty/vendor_bad.png': 'vendor',
    'Library/ignore_bad.bin': 'cache',
  });
  const scan = await api('scanWorkspace')(root);
  assert.match(scan.entries.find(x => x.path.endsWith('.cs')).preservedReason, /csharp/i);
  assert.match(scan.entries.find(x => x.kind === 'file' && x.path.endsWith('.prefab')).preservedReason, /csharp|view/i);
  assert.match(scan.entries.find(x => x.kind === 'directory' && x.name === 'Resources').preservedReason, /unity/i);
  assert.ok(scan.entries.some(x => x.path.endsWith('Resources/icon_bad.png')));
  assert.ok(scan.excluded.some(x => x.path === 'Assets/ThirdParty'));
  assert.ok(scan.excluded.some(x => x.path === 'Library'));
});
test('Unity linker and .NET build convention filenames remain explicit exceptions', async t => {
  const root = await fixture(t, { 'Assets/link.xml': '<linker/>', 'Assets/csc.rsp': '-nullable', 'Directory.Build.props': '<Project/>', 'Server/packages.lock.json': '{}' });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  assert.equal(plan.operations.length, 0);
  assert.equal(plan.preserved.filter(x => x.reason === 'ConventionalToolOrRepositoryName').length, 4);
});
test('Spine atlas, page and skeleton identities are retained as one source family', async t => {
  const root = await fixture(t, { 'Assets/Hero/c1001.atlas.txt': 'c1001.png', 'Assets/Hero/c1001.png': 'pixels', 'Assets/Hero/c1001.skel.bytes': Buffer.from([0, 4, 1]) });
  const scan = await api('scanWorkspace')(root);
  for (const name of ['c1001.atlas.txt', 'c1001.png', 'c1001.skel.bytes']) {
    assert.match(scan.entries.find(x => x.path.endsWith(name)).preservedReason, /spine/i);
  }
});
test('plan is stable, reserves compliant siblings and pairs meta without modifying GUIDs', async t => {
  const root = await fixture(t, { 'Assets/UI/FooBar.png': 'one', 'Assets/UI/foo_bar.png': 'two', 'Assets/UI/foo-bar.png': 'three', 'Assets/UI/foo_bar.png.meta': meta });
  const scan = await api('scanWorkspace')(root);
  const a = api('buildPlan')(scan);
  const b = api('buildPlan')({ ...scan, entries: [...scan.entries].reverse() });
  assert.deepEqual(a.operations, b.operations);
  const op = a.operations.find(x => x.from === 'Assets/UI/foo_bar.png');
  assert.equal(op.companion.from, `${op.from}.meta`);
  assert.equal(op.companion.to, `${op.to}.meta`);
  assert.equal(op.companion.guid, '1234567890abcdef1234567890abcdef');
  const names = a.operations.filter(x => x.kind === 'file').map(x => x.to.toLowerCase());
  assert.equal(names.length, new Set(names).size);
  assert.equal(names.includes('assets/ui/foobar.png'), false);
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/foo_bar.png.meta'), 'utf8'), meta);
});
test('plan retains explicit symbol exceptions and does not rename their ancestors implicitly', async t => {
  const root = await fixture(t, { 'Assets/long folder/Example.cs': 'class Example {}', 'Assets/long folder/odd_icon.png': 'image' });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  assert.ok(plan.preserved.some(x => x.path.endsWith('Example.cs')));
  assert.ok(plan.review.some(x => x.kind === 'directory' && /preserved|directory/i.test(x.reason)));
  assert.equal(plan.operations.some(x => x.kind === 'directory'), false);
});
test('references are explicit review evidence, never blind substitutions', async t => {
  const root = await fixture(t, {
    'Assets/UI/menu_panel.prefab': prefab('Hero Skill 2'),
    'Assets/Logic.cs': 'class Logic { string path = "Assets/UI/menu_panel.prefab"; void Find(){ root.Find("Hero Skill 2"); } }',
    'Config/items.json': '{"Hero Skill 2":"do not modify fields"}',
  });
  const scan = await api('scanWorkspace')(root);
  const plan = api('buildPlan')(scan);
  assert.ok(plan.referenceReview.some(x => x.path === 'Assets/Logic.cs' && x.match.includes('menu_panel.prefab')));
  assert.ok(plan.referenceReview.some(x => x.path === 'Assets/Logic.cs' && x.match === 'Hero Skill 2'));
  assert.ok(plan.referenceReview.some(x => x.path === 'Config/items.json'));
  assert.ok(plan.referenceReview.every(x => x.action === 'ReviewOnly'));
});
test('serialized scan retains reference evidence without dumping the source corpus', async t => {
  api('scanWorkspace');
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels', 'Assets/Code.cs': 'class Code { string asset="Assets/UI/menu.png"; }' });
  const cli = path.join(repository, 'Tools/Naming/Names.mjs');
  const scan = spawnSync(process.execPath, [cli, '--scan', '--workspace', root], { encoding: 'utf8' });
  assert.equal(scan.status, 0, scan.stderr);
  const serialized = JSON.parse(scan.stdout);
  assert.equal(serialized.texts, undefined);
  const plan = api('buildPlan')(serialized);
  assert.ok(plan.referenceReview.some(x => x.path === 'Assets/Code.cs'));
});
test('non-name references within the same prefab require semantic review', async t => {
  const root = await fixture(t, { 'Assets/UI/Menu.prefab': prefab('Hero Skill 2') + '  targetName: Hero Skill 2\n' });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  assert.ok(plan.referenceReview.some(x => x.path === 'Assets/UI/Menu.prefab' && x.match === 'Hero Skill 2'));
});
test('Unity node rewriting uses class and fileID and preserves unrelated fields/GUIDs', () => {
  const rewrite = api('rewriteNodeNames');
  const before = prefab('Hero Skill 2') + '\nguid: 1234567890abcdef1234567890abcdef\n';
  const after = rewrite(before, [{ fileId: '42', from: 'Hero Skill 2', to: 'HeroSkill2' }]);
  assert.equal(after, before.replace('m_Name: Hero Skill 2', 'm_Name: HeroSkill2'));
  assert.throws(() => rewrite(before, [{ fileId: '43', from: 'Not A Node', to: 'NotANode' }]), /GameObject|node|fileID/i);
  assert.throws(() => rewrite(before, [{ fileId: '42', from: 'Stale', to: 'HeroSkill2' }]), /stale|name/i);
});
test('node override records from the shared audit remain review-only', () => {
  const plan = api('buildPlan')({ workspace: repository, files: [], directories: [], nodes: [{ path: 'Assets/UI/Menu.prefab', kind: 'PrefabNameOverride', fileId: '42', name: 'Old Name', line: 5, violations: ['Whitespace'] }] });
  assert.equal(plan.operations.length, 0);
  assert.ok(plan.review.some(x => /override/i.test(x.reason)));
});
test('shared audit metadata records remain paired, not independent rename targets', () => {
  const plan = api('buildPlan')({ workspace: repository, files: [
    { path: 'Assets/UI/old_icon.png', stem: 'old_icon', metadataCompanion: false },
    { path: 'Assets/UI/old_icon.png.meta', stem: 'old_icon', metadataCompanion: true, metadataTargetKind: 'file', metadataTargetPath: 'Assets/UI/old_icon.png' },
  ], directories: [], nodes: [] });
  assert.equal(plan.operations.length, 1);
  assert.equal(plan.operations[0].companion.from, 'Assets/UI/old_icon.png.meta');
  assert.equal(plan.operations[0].companion.to, `${plan.operations[0].to}.meta`);
});
test('a View prefab filename contract preserves its root but not every child label', async t => {
  const root = await fixture(t, { 'Assets/UI/Menu.cs': 'class Menu {}', 'Assets/UI/Menu.prefab': prefab('Hero Skill 2') });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  assert.equal(plan.operations.filter(x => x.kind === 'file' && x.from.endsWith('Menu.prefab')).length, 0);
  assert.equal(plan.operations.filter(x => x.kind === 'node' && x.from === 'Hero Skill 2').length, 1);
});
test('relative helper keys and dynamic Object.name consumers require mapping review', async t => {
  const root = await fixture(t, { 'Assets/UI/odd_icon.png': 'pixels', 'Assets/Code.cs': 'class Code { void Load(){ Art("odd_icon"); sprites.ToDictionary(x => x.name); } }' });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  assert.ok(plan.referenceReview.some(x => x.match === 'odd_icon'));
  assert.ok(plan.referenceReview.some(x => /ObjectNameMapping/.test(x.reason)));
});
test('apply requires explicit intent, preserves paired meta bytes and supports Windows case-only moves', async t => {
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels', 'Assets/UI/menu.png.meta': meta });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  await assert.rejects(api('applyPlan')(plan, { workspace: root }), /explicit|apply/i);
  const result = await api('applyPlan')(plan, { workspace: root, explicit: true });
  assert.equal(result.status, 'Applied');
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/Menu.png'), 'utf8'), 'pixels');
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/Menu.png.meta'), 'utf8'), meta);
  assert.ok(result.moves.some(x => /\.Naming/.test(x.to)), 'case-only renames must use a temporary filename');
});
test('apply rejects stale source contents before touching any source', async t => {
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels' });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  await fs.writeFile(path.join(root, 'Assets/UI/menu.png'), 'changed');
  await assert.rejects(api('applyPlan')(plan, { workspace: root, explicit: true }), /stale|hash/i);
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/menu.png'), 'utf8'), 'changed');
});
test('apply refuses a Unity lockfile before staging an asset/meta pair', async t => {
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels', 'Assets/UI/menu.png.meta': meta, 'Temp/UnityLockfile': '' });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  await assert.rejects(api('applyPlan')(plan, { workspace: root, explicit: true }), /Unity.*lock|Editor/i);
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/menu.png.meta'), 'utf8'), meta);
});
test('apply rejects unresolved reference rewrites', async t => {
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels', 'Assets/Code.cs': 'class Code { string asset="Assets/UI/menu.png"; }' });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  await assert.rejects(api('applyPlan')(plan, { workspace: root, explicit: true }), /reference|review/i);
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/menu.png'), 'utf8'), 'pixels');
  plan.referenceReview = [];
  await assert.rejects(api('applyPlan')(plan, { workspace: root, explicit: true }), /reference|review/i);
});
test('apply rejects hard-linked writable nodes and symlink ancestors', async t => {
  const root = await fixture(t, { 'Assets/UI/Menu.prefab': prefab('Hero Skill 2') });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  await fs.link(path.join(root, 'Assets/UI/Menu.prefab'), path.join(root, 'Assets/Linked.prefab'));
  await assert.rejects(api('applyPlan')(plan, { workspace: root, explicit: true }), /hard.link|link count/i);
  await fs.unlink(path.join(root, 'Assets/Linked.prefab'));
  await fs.rename(path.join(root, 'Assets/UI'), path.join(root, 'Assets/RealUI'));
  await fs.symlink(path.join(root, 'Assets/RealUI'), path.join(root, 'Assets/UI'), 'junction');
  await assert.rejects(api('applyPlan')(plan, { workspace: root, explicit: true }), /symlink|junction/i);
});
test('apply rejects traversal, absolute targets and alternate streams even in edited plans', async t => {
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels' });
  const original = api('buildPlan')(await api('scanWorkspace')(root));
  for (const target of ['../Outside.png', 'D:/Outside.png', 'Assets/UI/Menu.png:stream', 'Assets/../Outside.png', 'Assets/UI/CON.png']) {
    const plan = structuredClone(original); plan.operations[0].to = target;
    await assert.rejects(api('applyPlan')(plan, { workspace: root, explicit: true }), /path|workspace|reserved|invalid/i);
  }
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/menu.png'), 'utf8'), 'pixels');
});
test('apply revalidates protected C# and third-party paths in edited plans', async t => {
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels', 'Assets/ThirdParty/bad_name.png': 'vendor', 'Assets/LongClassNameOverTwentyChars.cs': 'class LongClassNameOverTwentyChars{}' });
  const original = api('buildPlan')(await api('scanWorkspace')(root));
  for (const source of ['Assets/ThirdParty/bad_name.png', 'Assets/LongClassNameOverTwentyChars.cs']) {
    const plan = structuredClone(original); plan.operations[0].from = source;
    await assert.rejects(api('applyPlan')(plan, { workspace: root, explicit: true }), /protected|preserved|csharp|third.party/i);
  }
});
test('apply rejects omitted/tampered meta companions rather than stranding GUIDs', async t => {
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels', 'Assets/UI/menu.png.meta': meta });
  const original = api('buildPlan')(await api('scanWorkspace')(root));
  const missing = structuredClone(original); delete missing.operations[0].companion;
  await assert.rejects(api('applyPlan')(missing, { workspace: root, explicit: true }), /meta|companion/i);
  const wrong = structuredClone(original); wrong.operations[0].companion.guid = 'f'.repeat(32);
  await assert.rejects(api('applyPlan')(wrong, { workspace: root, explicit: true }), /GUID|guid/i);
});
test('apply handles a safe node-only plan without modifying serialized field names', async t => {
  const root = await fixture(t, { 'Assets/UI/Menu.prefab': prefab('Hero Skill 2') });
  const plan = api('buildPlan')(await api('scanWorkspace')(root));
  await api('applyPlan')(plan, { workspace: root, explicit: true });
  const text = await fs.readFile(path.join(root, 'Assets/UI/Menu.prefab'), 'utf8');
  assert.ok(text.includes('m_Name: HeroSkill2'));
  assert.ok(text.includes('key: keep_protocol_field'));
  assert.ok(text.includes('m_Name: Not A Node'));
});
test('CLI scan and plan print JSON without mutating source', async t => {
  api('scanWorkspace');
  const root = await fixture(t, { 'Assets/UI/menu.png': 'pixels' });
  const cli = path.join(repository, 'Tools/Naming/Names.mjs');
  for (const mode of ['--scan', '--plan']) {
    const run = spawnSync(process.execPath, [cli, mode, '--workspace', root], { encoding: 'utf8' });
    assert.equal(run.status, 0, run.stderr);
    assert.ok(JSON.parse(run.stdout).stats);
  }
  const bad = spawnSync(process.execPath, [cli, '--apply', '--workspace', root], { encoding: 'utf8' });
  assert.notEqual(bad.status, 0);
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/menu.png'), 'utf8'), 'pixels');
});
