import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const repository = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const loaded = await import('../../Tools/Naming/NonCsRewrite.mjs').catch(error => ({ error }));
function api(name) { assert.equal(typeof loaded[name], 'function', `${name} missing (${loaded.error?.code})`); return loaded[name]; }
async function fixture(t) {
  const base = path.join(repository, '.artifacts/naming-audit/noncs-tests'); await fs.mkdir(base, { recursive: true });
  const root = await fs.mkdtemp(path.join(base, 'Rewrite'));
  t.after(() => fs.rm(root, { recursive: true, force: true }));
  return root;
}
const mapping = { PathMoves: [{ From: 'Assets/old folder', To: 'Assets/NewFolder' }, { From: 'Assets/old folder/_white.png', To: 'Assets/NewFolder/White.png' }], SourceNames: [{ Name: 'White', Source: '_white' }] };

test('Node native path boundary handles mixed paths, meta and immutable external source', async t => {
  const root = await fixture(t), resolve = api('resolveNamePath');
  assert.equal(resolve(root, path.join(root, 'Assets/NewFolder/_white.png'), mapping), path.join(root, 'Assets/NewFolder/White.png'));
  assert.equal(resolve(root, path.join(root, 'Assets/old folder/_white.png.meta'), mapping), path.join(root, 'Assets/NewFolder/White.png.meta'));
  assert.equal(resolve(root, 'D:/sevenepic/原始资源/img/_white.png', mapping), 'D:/sevenepic/原始资源/img/_white.png');
  assert.throws(() => resolve(root, 'D:/sevenepic/img/_white.png', mapping, { write: true }), /read.only|sevenepic/i);
  assert.throws(() => resolve(root, path.join(root, 'Assets/old.png'), { PathMoves: [{ From: 'Assets/old.png', To: '../Outside.png' }] }), /relative|escape|invalid/i);
  await fs.mkdir(path.join(root, 'Assets')); await fs.mkdir(path.join(root, 'Target'));
  await fs.symlink(path.join(root, 'Target'), path.join(root, 'Assets/NewFolder'), 'junction');
  assert.throws(() => resolve(root, path.join(root, 'Assets/old folder/_white.png'), mapping, { write: true }), /link|junction/i);
});
test('Python AST patch keeps source IDs and logical names but resolves actual I/O', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools/Arena'), { recursive: true });
  await fs.mkdir(path.join(root, 'Config')); await fs.writeFile(path.join(root, 'Config/NameMap.json'), JSON.stringify(mapping));
  await fs.mkdir(path.join(root, 'Tools/CharacterAssets'), { recursive: true });
  await fs.copyFile(path.join(repository, 'Tools/CharacterAssets/NamePaths.py'), path.join(root, 'Tools/CharacterAssets/NamePaths.py'));
  const source = 'from pathlib import Path\nROOT=Path(__file__).resolve().parents[2]\nSPRITES=("_white",)\nlogical=ROOT/"Assets/old folder/_white.png"\nsource="img/"+logical.name\nlogical.parent.mkdir(parents=True,exist_ok=True)\nlogical.write_bytes(b"rgba")\nassert source=="img/_white.png"\nassert logical.read_bytes()==b"rgba"\n';
  const file = path.join(root, 'Tools/Arena/Importer.py'); await fs.writeFile(file, source);
  const result = await api('rewritePython')(file, root, mapping);
  assert.equal(await fs.readFile(file, 'utf8'), source, 'planner must not apply source edits');
  assert.ok(result.Rewritten.includes('SPRITES=("_white",)'));
  assert.ok(result.Rewritten.includes('source="img/"+logical.name'));
  await fs.writeFile(file, result.Rewritten);
  const python = path.join(repository, '.tools/mcp-venv/Scripts/python.exe');
  const run = spawnSync(python, [file], { cwd: root, encoding: 'utf8', env: { ...process.env, PYTHONPYCACHEPREFIX: path.join(root, '.artifacts/pycache') } });
  assert.equal(run.status, 0, run.stdout + run.stderr);
  assert.equal(await fs.readFile(path.join(root, 'Assets/NewFolder/White.png'), 'utf8'), 'rgba');
  assert.equal(await fs.stat(path.join(root, 'Assets/old folder')).catch(error => error.code), 'ENOENT');
});
test('Python AST open modes, copy destinations, buffer saves and logical glob are explicit', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools/Arena'), { recursive: true });
  const file = path.join(root, 'Tools/Arena/Importer.py');
  const source = 'from pathlib import Path\nimport shutil,io,wave\np=Path("Assets/old folder/_white.png")\nwith p.open("wb") as f: f.write(b"x")\nshutil.copyfile(p,p)\nimage.save(io.BytesIO(),"PNG")\nwave.open(io.BytesIO(),"wb")\nfor f in p.parent.glob("_*.png"): print(f.stem)\n';
  await fs.writeFile(file, source);
  const result = await api('rewritePython')(file, root, mapping);
  assert.ok(result.Rewritten.includes('write_path(p)'));
  assert.ok(result.Rewritten.includes('read_path(p)'));
  assert.ok(result.Rewritten.includes('write_path(io.BytesIO())'));
  assert.ok(result.Rewritten.includes('logical_glob('));
  assert.ok(result.Rewritten.includes('wave.open(__name_paths.write_path(io.BytesIO()),"wb")'));
});
test('PowerShell exact path AST patch preserves D source and requires shared I/O boundary', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/Importer.ps1');
  await fs.writeFile(file, '$repo = Split-Path $PSScriptRoot\n$src="D:/sevenepic/img/_white.png"\n$path=Join-Path $repo "Assets/old folder/_white.png"\nGet-Content -LiteralPath $path\nSet-Content -LiteralPath $path -Value "x"\n');
  const result = await api('rewritePowerShell')(file, root, mapping);
  assert.ok(result.Rewritten.includes('D:/sevenepic/img/_white.png'));
  assert.ok(result.Rewritten.includes('Resolve-NamePath'));
  assert.ok(result.Rewritten.includes('-Write'));
  assert.equal(await fs.readFile(file, 'utf8').then(text => text.includes('Resolve-NamePath')), false);
});
test('Node module specifiers use the file map without renaming public data strings', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/old_entry.mjs');
  const source = 'import x from "./old_module.mjs";\nconst key="old_module";\nconst source="D:/sevenepic/img/old_module.png";\n';
  await fs.writeFile(file, source);
  const result = await api('rewriteNode')(file, root, { PathMoves: [{ From: 'Tools/old_module.mjs', To: 'Tools/NewModule.mjs' }], SourceNames: [] });
  assert.ok(result.Rewritten.includes('./NewModule.mjs'));
  assert.ok(result.Rewritten.includes('key="old_module"'));
  assert.ok(result.Rewritten.includes('D:/sevenepic/img/old_module.png'));
});

test('Node specifier parser ignores comments, strings and regex literals', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/Entry.mjs');
  const source = '// import x from "./old_module.mjs";\nconst note=\'from "./old_module.mjs"\';\nconst matcher=/from "old_module"/;\nexport { x } from "./old_module.mjs";\n';
  await fs.writeFile(file, source);
  const result = await api('rewriteNode')(file, root, { PathMoves: [{ From: 'Tools/old_module.mjs', To: 'Tools/NewModule.mjs' }] });
  assert.ok(result.Rewritten.startsWith(source.slice(0, source.indexOf('export'))));
  assert.ok(result.Rewritten.includes('export { x } from "./NewModule.mjs"'));
});

test('Node actual filesystem calls are mapped without converting logical data', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools/Naming'), { recursive: true });
  await fs.mkdir(path.join(root, 'Config'));
  await fs.writeFile(path.join(root, 'Config/NameMap.json'), JSON.stringify(mapping));
  await fs.copyFile(path.join(repository, 'Tools/Naming/NonCsRewrite.mjs'), path.join(root, 'Tools/Naming/NonCsRewrite.mjs'));
  const file = path.join(root, 'Tools/Entry.mjs');
  const source = 'import fs from "node:fs";\nimport path from "node:path";\nconst logical=path.resolve("Assets/old folder/_white.png");\nconst source="img/"+path.basename(logical);\nfs.mkdirSync(path.dirname(logical),{recursive:true});\nfs.writeFileSync(logical,"rgba");\nif(fs.readFileSync(logical,"utf8")!=="rgba"||source!=="img/_white.png")throw Error("identity");\n';
  await fs.writeFile(file, source);
  const result = await api('rewriteNode')(file, root, mapping);
  await fs.writeFile(file, result.Rewritten);
  const run = spawnSync(process.execPath, [file], { cwd: root, encoding: 'utf8' });
  assert.equal(run.status, 0, run.stderr);
  assert.equal(await fs.readFile(path.join(root, 'Assets/NewFolder/White.png'), 'utf8'), 'rgba');
  assert.equal(await fs.stat(path.join(root, 'Assets/old folder')).catch(e => e.code), 'ENOENT');
});

test('Native PowerShell helper writes only canonical owner and rejects source writes', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Config'));
  await fs.writeFile(path.join(root, 'Config/NameMap.json'), JSON.stringify(mapping));
  const helper = path.join(repository, 'Tools/Naming/NonCsRewrite.ps1').replaceAll("'", "''");
  const script = `. '${helper}' -NameRepositoryRoot '${root.replaceAll("'", "''")}'\n$p=Join-Path '${root.replaceAll("'", "''")}' 'Assets/NewFolder/_white.png.meta'\n$r=Resolve-NamePath -Path $p -Write\nif ($r -notlike '*White.png.meta') { throw "meta owner" }\ntry { Resolve-NamePath -Path 'D:/sevenepic/img/x.png' -Write; throw "write allowed" } catch { if ($_.Exception.Message -eq 'write allowed') { throw } }\ntry { Resolve-NamePath -Path (Join-Path '${root.replaceAll("'", "''")}' 'Assets/UI/unknown_old.png') -Write; throw "unknown output allowed" } catch { if ($_.Exception.Message -eq 'unknown output allowed') { throw } }\n`;
  const run = spawnSync('pwsh', ['-NoProfile', '-Command', '$ErrorActionPreference="Stop"\n' + script + '\nWrite-Output "passed"\n'], { encoding: 'utf8' });
  assert.equal(run.status, 0, run.stdout + run.stderr);
});

test('Python shared imports use canonical module filenames but preserve imported API names', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools/Arena'), { recursive: true });
  const file = path.join(root, 'Tools/Arena/Importer.py');
  await fs.writeFile(file, 'from import_characters import read_source\nimport convert as decoder\n');
  const data = { PathMoves: [{ From: 'Tools/CharacterAssets/import_characters.py', To: 'Tools/CharacterAssets/ImportCharacters.py' }, { From: 'Tools/CharacterAssets/convert.py', To: 'Tools/CharacterAssets/Convert.py' }] };
  const result = await api('rewritePython')(file, root, data);
  assert.ok(result.Rewritten.includes('from ImportCharacters import read_source'));
  assert.ok(result.Rewritten.includes('import Convert as decoder'));
});

test('Python manifest asset paths use native names while source paths remain logical', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/Importer.py');
  await fs.writeFile(file, 'import sys\nsys.path.insert(0,str(REPO/"Tools/CharacterAssets"))\nrow={"asset":path.relative_to(REPO).as_posix(),"source":"img/"+path.name}\n');
  const result = await api('rewritePython')(file, root, mapping);
  assert.ok(result.Rewritten.includes('"asset":__name_paths.read_path(path).relative_to(REPO).as_posix()'));
  assert.ok(result.Rewritten.includes('"source":"img/"+path.name'));
  assert.ok(result.Rewritten.includes('sys.path.insert(0,str(__name_paths.read_path('));
});

test('Batch review candidate hashes originals and never edits product files', async t => {
  const batch = await import('../../Tools/Naming/NonCsRewriteCli.mjs').catch(error => ({ error }));
  assert.equal(typeof batch.createNonCsPlan, 'function', 'batch planner missing');
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/Importer.py'), source = 'from pathlib import Path\nPath("Assets/old folder/_white.png").write_bytes(b"x")\n';
  await fs.writeFile(file, source);
  const plan = await batch.createNonCsPlan(root, mapping, { files: ['Tools/Importer.py'] });
  assert.equal(plan.Files.length, 1); assert.ok(plan.Files[0].Hash.match(/^[a-f0-9]{64}$/));
  assert.ok(plan.Files[0].Edits.length > 0);
  assert.equal(await fs.readFile(file, 'utf8'), source);
  const out = path.join(root, '.artifacts/naming-audit/Review');
  await batch.writeNonCsPlan(plan, out);
  assert.ok((await fs.readFile(path.join(out, 'Review.patch'), 'utf8')).includes('write_path('));
  await assert.rejects(batch.writeNonCsPlan(plan, path.dirname(root)), /artifacts|outside/i);
  const linked = path.join(root, '.artifacts/naming-audit/Linked'); await fs.mkdir(linked);
  await fs.link(file, path.join(linked, 'Plan.json'));
  await assert.rejects(batch.writeNonCsPlan(plan, linked), /link|output/i);
  assert.equal(await fs.readFile(file, 'utf8'), source);
});

test('Python review transport keeps Chinese, Korean and emoji source bytes', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/Importer.py');
  await fs.writeFile(file, 'source="原始资源 가 🎉"\nfrom pathlib import Path\nPath("a").read_bytes()\n');
  const result = await api('rewritePython')(file, root, mapping);
  assert.ok(result.Rewritten.includes('source="原始资源 가 🎉"'));
});

test('PowerShell BOM is preserved while parser spans stay accurate', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/Importer.ps1');
  await fs.writeFile(file, '\ufeffparam()\nGet-Content -LiteralPath $path\n');
  const result = await api('rewritePowerShell')(file, root, mapping);
  assert.ok(result.Rewritten.startsWith('\ufeffparam()'));
  assert.ok(result.Rewritten.includes('Get-Content -LiteralPath (Resolve-NamePath -Path $path)'));
});

test('PowerShell positional paths are resolved after named option values', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/Importer.ps1');
  await fs.writeFile(file, 'Get-Content -Encoding UTF8 $path\nCopy-Item -Force $source $target\n');
  const result = await api('rewritePowerShell')(file, root, mapping);
  assert.ok(result.Rewritten.includes('Get-Content -Encoding UTF8 (Resolve-NamePath -Path $path)'));
  assert.ok(result.Rewritten.includes('Copy-Item -Force (Resolve-NamePath -Path $source) (Resolve-NamePath -Path $target -Write)'));
});

test('Nested PowerShell I/O composes checked spans instead of dropping both boundaries', async t => {
  const root = await fixture(t); await fs.mkdir(path.join(root, 'Tools'), { recursive: true });
  const file = path.join(root, 'Tools/Importer.ps1');
  await fs.writeFile(file, '[IO.File]::ReadAllText((Resolve-Path -LiteralPath $key).Path)\n');
  const result = await api('rewritePowerShell')(file, root, mapping);
  assert.ok(!result.Review.some(row => /Overlapping/.test(row.Reason)));
  assert.ok(result.Rewritten.includes('Resolve-Path -LiteralPath (Resolve-NamePath -Path $key)'));
  assert.ok(result.Rewritten.includes('[IO.File]::ReadAllText((Resolve-NamePath -Path'));
});
