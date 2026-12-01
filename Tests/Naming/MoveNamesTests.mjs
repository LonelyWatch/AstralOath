import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';

const repository = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const loaded = await import('../../Tools/Naming/MoveNames.mjs').catch(error => ({ loadError: error }));
const digest = text => createHash('sha256').update(text).digest('hex');
function api(name) {
  assert.equal(typeof loaded[name], 'function', `${name} must exist (${loaded.loadError?.code ?? 'missing export'})`);
  return loaded[name];
}
async function fixture(t, files = {}) {
  const base = path.join(repository, '.artifacts/naming-audit/test-runs');
  await fs.mkdir(base, { recursive: true });
  const root = await fs.mkdtemp(path.join(base, 'MoveCase'));
  t.after(() => fs.rm(root, { recursive: true, force: true }));
  for (const [relative, contents] of Object.entries(files)) {
    await fs.mkdir(path.dirname(path.join(root, relative)), { recursive: true });
    await fs.writeFile(path.join(root, relative), contents);
  }
  async function metadata(relative) {
    for (const item of await fs.readdir(path.join(root, relative), { withFileTypes: true })) {
      const file = path.posix.join(relative, item.name);
      if (item.name.endsWith('.meta')) continue;
      if (item.isDirectory()) await metadata(file);
      try { await fs.access(path.join(root, file + '.meta')); }
      catch { await fs.writeFile(path.join(root, file + '.meta'), `fileFormatVersion: 2\nguid: ${digest(file).slice(0, 32)}\n`); }
    }
  }
  if (Object.keys(files).some(file => file.startsWith('Assets/'))) await metadata('Assets');
  return root;
}
const prefab = name => `%YAML 1.1\n--- !u!1 &1\nGameObject:\n  m_Name: ${name}\n--- !u!224 &2\nRectTransform:\n  m_GameObject: {fileID: 1}\n  m_Father: {fileID: 0}\n--- !u!1 &3\nGameObject:\n  m_Name: Hero skill\n--- !u!224 &4\nRectTransform:\n  m_GameObject: {fileID: 3}\n  m_Father: {fileID: 2}\n`;

test('nested directories and files map to final paths with original paired GUIDs', async t => {
  const root = await fixture(t, { 'Assets/my ui/inner-dir/icon_bad.png': 'pixels' });
  const plan = await api('createMovePlan')(root);
  const image = plan.moves.find(row => row.From.endsWith('icon_bad.png'));
  assert.equal(image.To, 'Assets/MyUi/InnerDir/IconBad.png');
  assert.ok(plan.moves.some(row => row.From === image.From + '.meta' && row.To === image.To + '.meta'));
  assert.ok(plan.moves.some(row => row.From === 'Assets/my ui.meta' && row.To === 'Assets/MyUi.meta'));
  assert.ok(plan.nameMap.PathMoves.some(row => row.From === 'Assets/my ui' && row.To === 'Assets/MyUi'));
  assert.ok(plan.nameMap.SourceNames.some(row => row.Name === 'IconBad' && row.Source === 'icon_bad'));
  assert.equal(plan.moves.filter(row => row.Metadata).every(row => /^[a-f0-9]{32}$/.test(row.Guid)), true);
});
test('global asset basenames retain source identity across folders and collisions', async t => {
  const root = await fixture(t, {
    'Assets/A/foo_bar.png': 'a', 'Assets/B/foo_bar.png': 'b', 'Assets/C/foo-bar.png': 'c', 'Assets/D/FooBar.png': 'd',
  });
  const plan = await api('createMovePlan')(root);
  const same = plan.moves.filter(row => row.From.endsWith('/foo_bar.png')).map(row => path.basename(row.To));
  assert.equal(same[0], same[1]);
  const names = plan.nameMap.SourceNames;
  assert.equal(new Set(names.map(row => row.Name.toLowerCase())).size, names.length);
  assert.notEqual(names.find(row => row.Source === 'foo_bar').Name.toLowerCase(), 'foobar');
  assert.notEqual(names.find(row => row.Source === 'foo_bar').Name, names.find(row => row.Source === 'foo-bar').Name);
  assert.equal(plan.moves.some(row => row.From.endsWith('/FooBar.png') && row.To !== row.From), false);
});
test('contracts retain exact C# View roots, SQL migrations, assembly and Luban names', async t => {
  const view = 'ThisViewClassNameIsOverTwenty';
  const root = await fixture(t, {
    [`Assets/UI/${view}.cs`]: `class ${view} {}`, [`Assets/UI/${view}.prefab`]: prefab(view),
    'Assets/UI/AstralOath.Client.Home.asmdef': '{}', 'Assets/UI/Resources/icon_bad.png': 'pixels',
    'Assets/ThirdParty/untouched_file.png': 'vendor', 'README.md': 'readme',
    'Server/Host/Foundation/Migrations/021_player_public_identity.sql': 'sql history',
    'Config/luban.conf': '{}', 'Config/Schema/foundation.xml': '<schema/>', 'Config/Tables/demo_ui.csv': 'header',
  });
  const plan = await api('createMovePlan')(root);
  for (const source of [`Assets/UI/${view}.cs`, `Assets/UI/${view}.prefab`, 'Assets/UI/AstralOath.Client.Home.asmdef', 'Config/luban.conf', 'Config/Schema/foundation.xml', 'Config/Tables/demo_ui.csv', 'README.md', 'Server/Host/Foundation/Migrations/021_player_public_identity.sql']) {
    assert.equal(plan.moves.some(row => row.From === source), false, source);
    assert.ok(plan.exceptions.some(row => row.Path === source), source);
  }
  assert.equal(plan.snapshot.some(row => row.Path.includes('ThirdParty/')), false);
  assert.ok(plan.nodeLabels.Preserved.includes(view));
  assert.ok(plan.nodeLabels.Entries.some(row => row.Source === 'Hero skill'));
});
test('read-only tool configuration boundaries and instructed entry scripts are retained', async t => {
  const root = await fixture(t, { '.codex/config.toml': 'sandbox', '.agents/other_setting.json': '{}', 'Tools/check-docs.mjs': 'check', 'Tools/Open-Unity.ps1': 'open', 'Tools/another_script.mjs': 'rename' });
  const plan = await api('createMovePlan')(root);
  assert.equal(plan.snapshot.some(row => row.Path.startsWith('.codex/') || row.Path.startsWith('.agents/')), false);
  assert.ok(plan.exceptions.some(row => row.Path === '.codex' && row.Reason === 'ToolConfigurationBoundary'));
  for (const entry of ['Tools/check-docs.mjs', 'Tools/Open-Unity.ps1']) {
    assert.equal(plan.moves.some(row => row.From === entry), false);
    assert.ok(plan.exceptions.some(row => row.Path === entry && row.Reason === 'ConventionalEntry'));
  }
  assert.ok(plan.moves.some(row => row.From === 'Tools/another_script.mjs'));
});
test('Python caches and nested third-party source packages are excluded from physical naming', async t => {
  const root = await fixture(t, { 'Tools/Arena/__pycache__/helper.cpython-312.pyc': 'cache', 'Tools/CharacterAssets/ThirdParty/scsp_viewer/decoder.py': 'vendor', 'Tools/Arena/own_script.py': 'own' });
  const plan = await api('createMovePlan')(root);
  assert.equal(plan.snapshot.some(row => row.Path.includes('__pycache__') || row.Path.includes('/ThirdParty/')), false);
  assert.ok(plan.exceptions.some(row => row.Path === 'Tools/CharacterAssets/ThirdParty'));
  assert.ok(plan.moves.some(row => row.From === 'Tools/Arena/own_script.py'));
});
test('current filesystem additions are included and deterministic despite stale inventory', async t => {
  const root = await fixture(t, { 'Assets/UI/new_untracked.png': 'new', 'Assets/UI/Menu.prefab': prefab('Updated label') });
  const inventory = { files: [], nodes: [{ path: 'Assets/UI/Menu.prefab', name: 'Stale label' }] };
  const first = await api('createMovePlan')(root, { inventory });
  const second = await api('createMovePlan')(root, { inventory });
  assert.deepEqual(first.moves, second.moves);
  assert.ok(first.moves.some(row => row.From.endsWith('new_untracked.png')));
  assert.ok(first.nodeLabels.Entries.some(row => row.Source === 'Updated label'));
  assert.equal(first.nodeLabels.Entries.some(row => row.Source === 'Stale label'), false);
});
test('node labels use one global mapping, reserve valid labels and document engine suffixes', () => {
  const result = api('buildNodeLabels')([
    { Path: 'Assets/A.prefab', FileId: '1', Name: 'hero skill' },
    { Path: 'Assets/B.prefab', FileId: '2', Name: 'hero skill' },
    { Path: 'Assets/C.prefab', FileId: '3', Name: 'HeroSkill' },
    { Path: 'Assets/D.prefab', FileId: '4', Name: 'hero skill(Clone)' },
  ]);
  const row = result.Entries.find(entry => entry.Source === 'hero skill');
  assert.ok(row);
  assert.notEqual(row.Name, 'HeroSkill');
  assert.equal(result.Entries.filter(entry => entry.Source === 'hero skill').length, 1);
  assert.equal(result.Changes[0].Name, result.Changes[1].Name);
  assert.equal(result.Changes[3].Name, row.Name + '(Clone)');
  assert.ok(result.Exceptions.some(entry => entry.Reason === 'UnityEngineSuffix'));
});
test('global node overrides keep enum suffixes and canonical namespace stable', () => {
  const records = [{ Path: 'Assets/A.prefab', Name: 'AccountHeader HeroGrowth' }, { Path: 'Assets/B.prefab', Name: 'AccountHeader HeroGrowth' }, { Path: 'Assets/C.prefab', Name: 'HeaderHeroGrowth' }];
  const table = api('buildNodeLabels')(records, { nodeOverrides: { 'AccountHeader HeroGrowth': 'HeaderHeroGrowth', 'AccountHeader ArtifactBag': 'HeaderArtifactBag' } });
  assert.equal(table.Entries.find(row => row.Source === 'AccountHeader HeroGrowth').Name, 'HeaderHeroGrowth');
  assert.equal(table.Entries.some(row => row.Source === 'HeaderHeroGrowth'), false);
  assert.ok(table.Changes.every(row => row.Name === 'HeaderHeroGrowth'));
  assert.equal(table.Entries.find(row => row.Source === 'AccountHeader ArtifactBag')?.Name, 'HeaderArtifactBag');
  assert.throws(() => api('buildNodeLabels')(records, { nodeOverrides: { 'AccountHeader HeroGrowth': 'Has spaces' } }), /override|canonical|invalid/i);
});
test('physical overrides must still satisfy the canonical basename rule', async t => {
  const root = await fixture(t, { 'Assets/UI/old_name.png': 'pixels' });
  await assert.rejects(api('createMovePlan')(root, { overrides: { 'asset:old_name': 'Has spaces' } }), /override|canonical|invalid/i);
});
test('empty node bases use fallback without invalid empty static Source rows', () => {
  const result = api('buildNodeLabels')([{ Path: 'Assets/A.prefab', FileId: '1', Name: '' }, { Path: 'Assets/A.prefab', FileId: '2', Name: '(Clone)' }]);
  assert.equal(result.Entries.some(row => !row.Source), false);
  assert.equal(result.Changes[0].Name, 'NodeE3B0C442');
  assert.equal(result.Changes[1].Name, 'NodeE3B0C442(Clone)');
});
test('variant stripped GameObject identity resolves through original GUID and fileID', async t => {
  const baseGuid = digest('Assets/UI/Base.prefab').slice(0, 32);
  const variantGuid = digest('Assets/UI/Variant.prefab').slice(0, 32);
  const root = await fixture(t, {
    'Assets/UI/Base.prefab': prefab('Base'),
    'Assets/UI/Variant.prefab': `%YAML 1.1\n--- !u!1 &5 stripped\nGameObject:\n  m_CorrespondingSourceObject: {fileID: 1, guid: ${baseGuid}, type: 3}\n`,
    'Assets/UI/Instance.prefab': `%YAML 1.1\n--- !u!1001 &9\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n    - target: {fileID: 5, guid: ${variantGuid}, type: 3}\n      propertyPath: m_Name\n      value: Variant label\n      objectReference: {fileID: 0}\n`,
  });
  const plan = await api('createMovePlan')(root);
  assert.equal(plan.review.some(row => row.Code === 'UnresolvedNameOverride'), false);
  assert.ok(plan.nodeLabels.Entries.some(row => row.Source === 'Variant label'));
});
test('virtual inherited variant IDs resolve only through a unique serialized source object', async t => {
  const baseGuid = digest('Assets/UI/Base.prefab').slice(0, 32), variantGuid = digest('Assets/UI/Variant.prefab').slice(0, 32);
  const sourceId = 1n, instanceId = 900n, inheritedId = sourceId ^ instanceId;
  const root = await fixture(t, {
    'Assets/UI/Base.prefab': prefab('Base'),
    'Assets/UI/Variant.prefab': `%YAML 1.1\n--- !u!1001 &${instanceId}\nPrefabInstance:\n  m_SourcePrefab: {fileID: 100100000, guid: ${baseGuid}, type: 3}\n`,
    'Assets/UI/Instance.prefab': `%YAML 1.1\n--- !u!1001 &99\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n    - target: {fileID: ${inheritedId}, guid: ${variantGuid}, type: 3}\n      propertyPath: m_Name\n      value: Virtual label\n      objectReference: {fileID: 0}\n`,
  });
  const plan = await api('createMovePlan')(root);
  assert.equal(plan.review.some(row => row.Code === 'UnresolvedNameOverride'), false);
  assert.ok(plan.nodeChanges.find(row => row.Source === 'Virtual label').Resolution.some(row => row.Via === 'PrefabInstanceFileIdXor'));
  await api('applyNodes')(plan, root, { explicit: true, referencesAdapted: true });
  const saved = await fs.readFile(path.join(root, 'Assets/UI/Instance.prefab'), 'utf8');
  assert.ok(saved.includes('value: VirtualLabel'));
  assert.ok(saved.includes(`target: {fileID: ${inheritedId}, guid: ${variantGuid}, type: 3}`));
});
test('duplicate source GUIDs are explicit blockers rather than guessed identities', async t => {
  const repeated = 'fileFormatVersion: 2\nguid: ' + 'a'.repeat(32) + '\n';
  const root = await fixture(t, { 'Assets/UI/one.png': '1', 'Assets/UI/two.png': '2', 'Assets/UI/one.png.meta': repeated, 'Assets/UI/two.png.meta': repeated });
  const plan = await api('createMovePlan')(root);
  assert.ok(plan.review.some(row => row.Code === 'DuplicateGuid'));
});
test('default apply refuses before reference adaptation and explicit intent', async t => {
  const root = await fixture(t, { 'Assets/UI/old_name.png': 'pixels' });
  const plan = await api('createMovePlan')(root);
  await assert.rejects(api('applyMovePlan')(plan, { workspace: root, explicit: true }), /reference|adapt/i);
  await assert.rejects(api('applyMovePlan')(plan, { workspace: root, referencesAdapted: true }), /explicit|apply/i);
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/old_name.png'), 'utf8'), 'pixels');
});
test('fixture apply stages recursive and case-only moves, preserves every byte and meta', async t => {
  const root = await fixture(t, { 'Assets/old folder/inner/icon_bad.png': 'pixels', 'docs/readme_notes.md': 'notes' });
  const plan = await api('createMovePlan')(root);
  const before = new Map(await Promise.all(plan.moves.map(async row => [row.From, await fs.readFile(path.join(root, row.From))])));
  const result = await api('applyMovePlan')(plan, { workspace: root, explicit: true, referencesAdapted: true });
  assert.equal(result.status, 'Applied');
  for (const row of plan.moves) assert.deepEqual(await fs.readFile(path.join(root, row.To)), before.get(row.From));
  assert.equal(await fs.readFile(path.join(root, 'Assets/OldFolder/Inner/IconBad.png'), 'utf8'), 'pixels');
  assert.ok(result.stagedFiles === plan.moves.length);
  const rootNames = await fs.readdir(root);
  assert.ok(rootNames.includes('Docs'));
  assert.equal(rootNames.includes('docs'), false);
});
test('a mirror requires explicit intent and applies only inside its own verified root', async t => {
  const root = await fixture(t, { 'Assets/UI/old_name.png': 'pixels' });
  const mirror = await fixture(t);
  await fs.cp(path.join(root, 'Assets'), path.join(mirror, 'Assets'), { recursive: true });
  const plan = await api('createMovePlan')(root, { scopes: ['Assets'] });
  await assert.rejects(api('applyMovePlan')(plan, { workspace: mirror, explicit: true, referencesAdapted: true }), /mirror|workspace/i);
  await api('applyMovePlan')(plan, { workspace: mirror, mirror: true, explicit: true, referencesAdapted: true });
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/old_name.png'), 'utf8'), 'pixels');
  assert.equal(await fs.readFile(path.join(mirror, 'Assets/UI/OldName.png'), 'utf8'), 'pixels');
});
test('stale content, added descendants and Unity locks reject before any mutation', async t => {
  for (const alteration of ['content', 'addition', 'lock']) {
    const root = await fixture(t, { 'Assets/old folder/old_name.png': 'pixels' });
    const plan = await api('createMovePlan')(root);
    if (alteration === 'content') await fs.writeFile(path.join(root, 'Assets/old folder/old_name.png'), 'changed');
    if (alteration === 'addition') await fs.writeFile(path.join(root, 'Assets/old folder/unplanned.txt'), 'new');
    if (alteration === 'lock') { await fs.mkdir(path.join(root, 'Temp')); await fs.writeFile(path.join(root, 'Temp/UnityLockfile'), ''); }
    await assert.rejects(api('applyMovePlan')(plan, { workspace: root, explicit: true, referencesAdapted: true }), /stale|snapshot|source|lock|Editor/i);
    assert.ok(await fs.stat(path.join(root, 'Assets/old folder/old_name.png')));
  }
});
test('edited traversal, protected targets and GUID claims are rejected', async t => {
  const root = await fixture(t, { 'Assets/UI/old_name.png': 'pixels' });
  const original = await api('createMovePlan')(root);
  for (const target of ['../Outside.png', 'Assets/ThirdParty/New.png', 'Assets/UI/CON.png', 'Assets/UI/New.png:stream']) {
    const plan = structuredClone(original); plan.moves.find(row => !row.Metadata).To = target;
    await assert.rejects(api('applyMovePlan')(plan, { workspace: root, explicit: true, referencesAdapted: true }), /path|target|protected|reserved|plan/i);
  }
  const guid = structuredClone(original); guid.moves.find(row => row.Metadata).Guid = 'f'.repeat(32);
  await assert.rejects(api('applyMovePlan')(guid, { workspace: root, explicit: true, referencesAdapted: true }), /GUID|guid|plan/i);
  const directory = structuredClone(original); directory.directories[0].To = '../Outside';
  await assert.rejects(api('applyMovePlan')(directory, { workspace: root, explicit: true, referencesAdapted: true }), /path|plan|directory/i);
  const table = structuredClone(original); table.nameMap.SourceNames[0].Source = 'wrong_source';
  await assert.rejects(api('applyMovePlan')(table, { workspace: root, explicit: true, referencesAdapted: true }), /mapping|plan|identity/i);
});
test('symlink and hardlink sources are never migrated', async t => {
  const root = await fixture(t, { 'Assets/UI/old_name.png': 'pixels' });
  const plan = await api('createMovePlan')(root);
  await fs.link(path.join(root, 'Assets/UI/old_name.png'), path.join(root, 'Linked.png'));
  await assert.rejects(api('applyMovePlan')(plan, { workspace: root, explicit: true, referencesAdapted: true }), /link|source|snapshot/i);
  await fs.unlink(path.join(root, 'Linked.png'));
  await fs.rename(path.join(root, 'Assets/UI'), path.join(root, 'Assets/RealUI'));
  await fs.symlink(path.join(root, 'Assets/RealUI'), path.join(root, 'Assets/UI'), 'junction');
  await assert.rejects(api('applyMovePlan')(plan, { workspace: root, explicit: true, referencesAdapted: true }), /link|source|snapshot/i);
});
test('candidate output is separate from live Config and Resources', async t => {
  const root = await fixture(t, { 'Assets/UI/old_name.png': 'pixels', 'Config/NameMap.json': '{"live":true}' });
  const plan = await api('createMovePlan')(root);
  const output = path.join(root, '.artifacts/naming-audit/Candidate');
  await api('writeCandidates')(plan, output);
  assert.ok(JSON.parse(await fs.readFile(path.join(output, 'NameMapCandidate.json'), 'utf8')).PathMoves.length > 0);
  assert.ok(Array.isArray(JSON.parse(await fs.readFile(path.join(output, 'NodeLabelsCandidate.json'), 'utf8')).Entries));
  assert.equal(await fs.readFile(path.join(root, 'Config/NameMap.json'), 'utf8'), '{"live":true}');
});
test('candidate output never writes through existing hardlinks or junctions', async t => {
  const root = await fixture(t, { 'Assets/UI/old_name.png': 'pixels' });
  const plan = await api('createMovePlan')(root);
  const output = path.join(root, '.artifacts/naming-audit/Candidate');
  await fs.mkdir(output, { recursive: true });
  await fs.link(path.join(root, 'Assets/UI/old_name.png'), path.join(output, 'MovePlan.json'));
  await assert.rejects(api('writeCandidates')(plan, output), /link|output/i);
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/old_name.png'), 'utf8'), 'pixels');
});
test('node-only application edits exact names without moving files or changing bindings and GUIDs', async t => {
  const root = await fixture(t, { 'Assets/UI/menu_panel.prefab': prefab('Old name') + '--- !u!114 &8\nMonoBehaviour:\n  key: Hero skill\n' });
  const plan = await api('createMovePlan')(root);
  const metadata = await fs.readFile(path.join(root, 'Assets/UI/menu_panel.prefab.meta'));
  await assert.rejects(api('applyNodes')(plan, root, { explicit: true }), /reference|adapt/i);
  const result = await api('applyNodes')(plan, root, { explicit: true, referencesAdapted: true });
  assert.equal(result.status, 'AppliedNodes');
  const text = await fs.readFile(path.join(root, 'Assets/UI/menu_panel.prefab'), 'utf8');
  assert.ok(text.includes('m_Name: OldName'));
  assert.ok(text.includes('m_Name: HeroSkill'));
  assert.ok(text.includes('key: Hero skill'));
  assert.ok(text.includes('!u!1 &1'));
  assert.deepEqual(await fs.readFile(path.join(root, 'Assets/UI/menu_panel.prefab.meta')), metadata);
  await assert.rejects(api('applyMovePlan')(plan, { workspace: root, explicit: true, referencesAdapted: true }), /stale|snapshot/i);
});
test('node-only stale Source and owner meta are rejected before any write', async t => {
  const root = await fixture(t, { 'Assets/UI/Menu.prefab': prefab('Old name') });
  const original = await api('createMovePlan')(root);
  const plan = structuredClone(original); plan.nodeChanges[0].Source = 'Different source';
  await assert.rejects(api('applyNodes')(plan, root, { explicit: true, referencesAdapted: true }), /source|mapping|stale/i);
  await fs.writeFile(path.join(root, 'Assets/UI/Menu.prefab.meta'), 'fileFormatVersion: 2\nguid: ' + 'e'.repeat(32) + '\n');
  await assert.rejects(api('applyNodes')(original, root, { explicit: true, referencesAdapted: true }), /GUID|guid|meta|snapshot|stale/i);
  assert.equal(await fs.readFile(path.join(root, 'Assets/UI/Menu.prefab'), 'utf8'), prefab('Old name'));
});

test('registered short canonical C# roots remain alias namespace during a fresh plan', async t => {
  const root = await fixture(t, { 'Assets/UI/HeaderHome.prefab': prefab('HeaderHome'), 'Assets/Scripts/HeaderHome.cs': 'class HeaderHome {}' });
  const plan = await api('createMovePlan')(root, { nodeOverrides: { 'AccountHeader Home': 'HeaderHome' } });
  assert.ok(plan.nodeLabels.Entries.some(row => row.Source === 'AccountHeader Home' && row.Name === 'HeaderHome'));
  assert.ok(!plan.nodeLabels.Entries.some(row => row.Source === 'HeaderHome'));
  assert.ok(!plan.nodeLabels.Preserved.includes('HeaderHome'));
  assert.equal(plan.nodeChanges.find(row => row.FileId === '1').Name, 'HeaderHome');
});

test('original exact C# long roots remain preserved and conflicts identify source and target', () => {
  const old = 'VeryLongTypedViewNameHere';
  const labels = api('buildNodeLabels')([{ Name: old, Root: true }], { preserved: [old] });
  assert.ok(labels.Preserved.includes(old));
  assert.throws(() => api('buildNodeLabels')([{ Name: old, Root: true }], { preserved: [old], nodeOverrides: { [old]: 'ShortView' } }), error => error.message.includes(old) && error.message.includes('ShortView'));
});

test('dependency locks and pinned Python requirement entries retain forced filenames', async t => {
  const root = await fixture(t, { 'Tools/dependencies.lock.json': '{}', 'Tools/CharacterAssets/requirements-lock.txt': 'Pillow==10' });
  const plan = await api('createMovePlan')(root);
  for (const name of ['Tools/dependencies.lock.json', 'Tools/CharacterAssets/requirements-lock.txt']) {
    assert.ok(!plan.moves.some(row => row.From === name));
    assert.ok(plan.exceptions.some(row => row.Path === name && row.Reason === 'ToolConventionalFilename'));
  }
});
