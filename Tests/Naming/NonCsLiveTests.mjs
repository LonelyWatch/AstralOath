import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';
import { validateChangedPaths } from '../../Tools/check-docs.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
test('actual documentation gate accepts canonical Git paths with original logical contracts', () => {
  assert.deepEqual(validateChangedPaths(['Tools/Import.py', 'Docs/Development/ChangeLog.md'], ['Tools/Import.py', 'Docs/Development/ChangeLog.md']), []);
});
test('actual configuration theme lookup retains original theme ID after texture filename changes', async t => {
  const base = path.join(root, '.artifacts/naming-audit/noncs-tests'); await fs.mkdir(base, { recursive: true });
  const fixture = await fs.mkdtemp(path.join(base, 'Theme')); t.after(() => fs.rm(fixture, { recursive: true, force: true }));
  await fs.mkdir(path.join(fixture, 'Config')); await fs.mkdir(path.join(fixture, 'Assets/NewFolder'), { recursive: true });
  await fs.writeFile(path.join(fixture, 'Assets/NewFolder/White.png'), 'png');
  await fs.writeFile(path.join(fixture, 'Config/NameMap.json'), JSON.stringify({ PathMoves: [], SourceNames: [{ Name: 'White', Source: '_white' }] }));
  const source = await fs.readFile(path.join(root, 'Tools/Config/Generate.ps1'), 'utf8');
  const start = source.indexOf('$themeAsset = @('), end = source.indexOf('if ($themeAsset.Count', start);
  assert.ok(start > 0 && end > start);
  const script = `$ErrorActionPreference='Stop'\n. '${path.join(root, 'Tools/Naming/NonCsRewrite.ps1').replaceAll("'", "''")}' -NameRepositoryRoot '${fixture.replaceAll("'", "''")}'\n$themeDir='${path.join(fixture, 'Assets/NewFolder').replaceAll("'", "''")}'\n$themeBase='_white'\n${source.slice(start, end)}\nif ($themeAsset.Count -ne 1) { throw 'canonical theme not matched to original stable ID' }\n`;
  const run = spawnSync('pwsh', ['-NoProfile', '-Command', script], { encoding: 'utf8' });
  assert.equal(run.status, 0, run.stderr + run.stdout);
});

test('PowerShell logical filtering and path arrays retain source patterns and scriptblock types', async t => {
  const base = path.join(root, '.artifacts/naming-audit/noncs-tests'); await fs.mkdir(base, { recursive: true });
  const fixture = await fs.mkdtemp(path.join(base, 'Filter')); t.after(() => fs.rm(fixture, { recursive: true, force: true }));
  await fs.mkdir(path.join(fixture, 'Config')); await fs.mkdir(path.join(fixture, 'Tools'));
  await fs.writeFile(path.join(fixture, 'Tools/R53Upgrade.ps1'), '# tool');
  await fs.writeFile(path.join(fixture, 'Config/NameMap.json'), JSON.stringify({ PathMoves: [{ From: 'Tools/R53-Upgrade.ps1', To: 'Tools/R53Upgrade.ps1' }], SourceNames: [] }));
  const script = `$ErrorActionPreference='Stop'\n. '${path.join(root, 'Tools/Naming/NonCsRewrite.ps1').replaceAll("'", "''")}' -NameRepositoryRoot '${fixture.replaceAll("'", "''")}'\n$p=Join-Path '${fixture.replaceAll("'", "''")}' 'Tools/R53-Upgrade.ps1'\n$values=@(Resolve-NamePath -Path @($p,$p))\nif($values.Count -ne 2 -or $values[0] -notlike '*R53Upgrade.ps1'){throw 'path arrays not mapped'}\n$items=@(Get-NameChildItem -LiteralPath '${path.join(fixture, 'Tools').replaceAll("'", "''")}' -Filter 'R*-Upgrade.ps1' -File)\nif($items.Count -ne 1 -or $items[0].Name -ne 'R53Upgrade.ps1'){throw 'source pattern lost'}\n$block={42};if((Resolve-NamePath -Path $block -Executable) -isnot [scriptblock]){throw 'scriptblock type lost'}\n`;
  const run = spawnSync('pwsh', ['-NoProfile', '-Command', script], { encoding: 'utf8' });
  assert.equal(run.status, 0, run.stderr + run.stdout);
});

test('actual copied trial launcher header finds its owner helper and retains the release filename contract', async t => {
  const base = path.join(root, '.artifacts/naming-audit/noncs-tests'); await fs.mkdir(base, { recursive: true });
  const fixture = await fs.mkdtemp(path.join(base, 'Launcher')); t.after(() => fs.rm(fixture, { recursive: true, force: true }));
  const source = await fs.readFile(path.join(root, 'Tools/LocalPlay/Start-R53IsolatedTrial.ps1'), 'utf8');
  const cut = source.indexOf('$releaseNumber ='); assert.ok(cut > 0);
  const script = path.join(fixture, 'Start-R59IsolatedTrial.ps1');
  await fs.writeFile(script, source.slice(0, cut) + '\nWrite-Output "header passed"\n');
  const run = spawnSync('pwsh', ['-NoProfile', '-File', script, '-Repository', root], { encoding: 'utf8' });
  assert.equal(run.status, 0, run.stderr + run.stdout);
  assert.ok(run.stdout.includes('header passed'));
});

test('actual release provenance resolves the returned source path before opening renamed files', async t => {
  const base = path.join(root, '.artifacts/naming-audit/noncs-tests'); await fs.mkdir(base, { recursive: true });
  const fixture = await fs.mkdtemp(path.join(base, 'Content')); t.after(() => fs.rm(fixture, { recursive: true, force: true }));
  await fs.mkdir(path.join(fixture, 'Config')); await fs.mkdir(path.join(fixture, 'Assets/NewFolder'), { recursive: true });
  await fs.writeFile(path.join(fixture, 'Assets/NewFolder/White.png'), 'bytes');
  await fs.writeFile(path.join(fixture, 'Config/NameMap.json'), JSON.stringify({ PathMoves: [{ From: 'Assets/old folder', To: 'Assets/NewFolder' }, { From: 'Assets/old folder/_white.png', To: 'Assets/NewFolder/White.png' }], SourceNames: [] }));
  const script = `$ErrorActionPreference='Stop'\n. '${path.join(root, 'Tools/Content/SourcePath.ps1').replaceAll("'", "''")}'\n. '${path.join(root, 'Tools/Naming/NonCsRewrite.ps1').replaceAll("'", "''")}' -NameRepositoryRoot '${fixture.replaceAll("'", "''")}'\n$file=Resolve-ContentSourceFile '${fixture.replaceAll("'", "''")}' 'Assets/old folder/_white.png'\nif($file -notlike '*NewFolder*White.png' -or [IO.File]::ReadAllText($file) -ne 'bytes'){throw 'release returned an unopenable old path'}\n`;
  const run = spawnSync('pwsh', ['-NoProfile', '-Command', script], { encoding: 'utf8' });
  assert.equal(run.status, 0, run.stderr + run.stdout);
});
