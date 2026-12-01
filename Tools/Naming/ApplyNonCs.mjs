#!/usr/bin/env node
// Coordinator-authorized application of individually classified I/O edits.
// Manual semantic changes remain separately reviewed and tested in product code.
import fs from 'node:fs/promises';
import path from 'node:path';
import { createHash } from 'node:crypto';
import { rewritePowerShell } from './NonCsRewrite.mjs';
const digest = value => createHash('sha256').update(value).digest('hex');
const root = path.resolve(process.argv[2] ?? ''), planFile = process.argv[3];
if (!root || !planFile || process.argv[4] !== '--reviewed-io-only') throw Error('Explicit root, plan and --reviewed-io-only required');
const plan = JSON.parse(await fs.readFile(planFile, 'utf8'));
if (path.resolve(plan.Workspace) !== root) throw Error('Workspace differs');
const map = JSON.parse(await fs.readFile(path.join(root, 'Config/NameMap.json'), 'utf8'));
const allowed = new Set(['ProjectIOBoundary', 'LogicalSourceGlob', 'LocalPythonModuleSpecifier', 'UniqueProjectPythonModule', 'ExplicitHelperBootstrap', 'NativePythonModuleSearchRoot', 'NativePowerShellIO', 'NativePathHelper', 'ExactNodeModuleSpecifier', 'NativeNodeIO']);
const rows = [];
for (const original of plan.Files) {
  if (original.Original === original.Rewritten) continue;
  const relative = original.Path;
  if (!relative.startsWith('Tools/') || relative.includes('..') || /(^|\/)(ThirdParty|Server)(\/|$)/.test(relative) || relative.startsWith('Tools/Naming/')) throw Error('Out of authorized source scope: ' + relative);
  const file = path.join(root, relative), data = await fs.readFile(file), stat = await fs.lstat(file);
  if (stat.isSymbolicLink() || stat.nlink !== 1 || digest(data) !== original.Hash) throw Error('Stale or linked source: ' + relative);
  // Refresh PS spans after the reviewed nested-composition correction, retaining
  // the same original snapshot. All other proposed edits retain their hashes.
  const row = relative.endsWith('.ps1') ? { ...await rewritePowerShell(file, root, map), Original: original.Original } : original;
  for (const edit of row.Edits) if (!allowed.has(edit.Reason)) throw Error('Unreviewed edit grammar: ' + edit.Reason);
  if (row.Review.some(item => /Overlapping|PlannerRejected/.test(item.Reason))) throw Error('Unresolved interval: ' + relative);
  rows.push(row);
}
const output = path.join(root, '.artifacts/naming-audit/AppliedIo');
await fs.mkdir(output, { recursive: true });
for (const row of rows) {
  const backup = path.join(output, 'Before', row.Path); await fs.mkdir(path.dirname(backup), { recursive: true });
  await fs.writeFile(backup, row.Original, { flag: 'wx' });
}
await fs.writeFile(path.join(output, 'SourceAudit.json'), JSON.stringify({ Status: 'IOBoundaryReviewed', ManualSemanticClosure: 'Pending', Files: rows.map(row => ({ Path: row.Path, Before: row.Hash, After: digest(row.Rewritten), Edits: row.Edits.length, PreservedSemanticReview: row.Review })) }, null, 2), { flag: 'wx' });
for (const row of rows) await fs.writeFile(path.join(root, row.Path), row.Rewritten);
console.log(JSON.stringify({ Applied: rows.length, Backup: output, ProductAssetsChanged: false, ManualSemanticClosure: 'Pending' }));
