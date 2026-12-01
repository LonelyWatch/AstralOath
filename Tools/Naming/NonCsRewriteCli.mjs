#!/usr/bin/env node
// Read-only source planner. Source application and physical moves deliberately
// remain separate coordinator actions after review of every unresolved edge.
import fs from 'node:fs/promises';
import path from 'node:path';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { rewritePython, rewritePowerShell, rewriteNode } from './NonCsRewrite.mjs';

const slash = value => value.replaceAll('\\', '/');
const digest = value => createHash('sha256').update(value).digest('hex');
const excluded = relative => /(^|\/)(ThirdParty|__pycache__|node_modules|\.venv|\.git)(\/|$)/i.test(relative) || relative === 'Tools/Mcp/Server' || relative.startsWith('Tools/Mcp/Server/') || relative.startsWith('Tools/Naming/') || relative === 'Tools/CharacterAssets/NamePaths.py';
async function scripts(root, relative = 'Tools') {
  const found = [];
  for (const row of await fs.readdir(path.join(root, relative), { withFileTypes: true })) {
    const name = relative + '/' + row.name;
    if (excluded(name)) continue;
    if (row.isSymbolicLink()) throw new Error(`Tool scan refuses symbolic links: ${name}`);
    if (row.isDirectory()) found.push(...await scripts(root, name));
    else if (/\.(py|ps1|mjs)$/.test(name)) found.push(name);
  }
  return found;
}

export async function createNonCsPlan(root, mapping, { files } = {}) {
  root = path.resolve(root);
  if (!Array.isArray(mapping.PathMoves)) throw new Error('NameMap must contain PathMoves array');
  const rows = [], failures = [];
  for (const relative of [...(files ?? await scripts(root))].sort()) {
    if (!relative.startsWith('Tools/') || relative.includes('..') || path.isAbsolute(relative) || excluded(relative)) throw new Error(`Excluded/non-project source: ${relative}`);
    const absolute = path.join(root, relative), original = await fs.readFile(absolute, 'utf8');
    try {
      const planner = relative.endsWith('.py') ? rewritePython : relative.endsWith('.ps1') ? rewritePowerShell : rewriteNode;
      const row = await planner(absolute, root, mapping);
      row.Original = original;
      if (relative === 'Tools/check-docs.mjs') row.Review.push({ Reason: original.includes('changedPaths.map(name => originalProjectPath(name))') ? 'ReviewedGitPathsNormalized' : 'GitPathsNeedOriginalLogicalNormalization', Expression: 'validateChangedPaths inputs, changeLog and modulePath compare logical project Git paths' });
      if (relative === 'Tools/Config/Generate.ps1') row.Review.push({ Reason: original.includes('Get-NameSourceName $_.BaseName') ? 'ReviewedConfigSourceIdentity' : 'ConfigEnumerationSourceIdentity', Expression: 'Theme BaseName uses its original source key; physical I/O stays canonical' });
      if (relative.includes('/Tests/')) row.Review.push({ Reason: 'HarnessFixturePathsNeedReview' });
      rows.push(row);
    } catch (error) { failures.push({ Path: relative, Reason: 'PlannerRejected', Message: error.message, Hash: digest(original) }); }
  }
  const counts = {}, review = [];
  for (const row of rows) for (const item of row.Review) { counts[item.Reason] = (counts[item.Reason] ?? 0) + 1; review.push({ Path: row.Path, ...item }); }
  const toolRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..'), toolHashes = {};
  for (const name of ['Tools/CharacterAssets/NamePaths.py', 'Tools/Naming/NonCsRewrite.py', 'Tools/Naming/NonCsRewrite.ps1', 'Tools/Naming/NonCsRewrite.mjs', 'Tools/Naming/NonCsRewriteCli.mjs']) toolHashes[name] = digest(await fs.readFile(path.join(toolRoot, name)));
  return { Format: 'AstralOathNonCsReview', Version: 1, Workspace: slash(root), MapHash: digest(JSON.stringify(mapping)), ToolHashes: toolHashes, Status: 'ReviewRequired', ApplySupported: false,
    Files: rows, Failures: failures, Review: review,
    Summary: { Scanned: rows.length + failures.length, Planned: rows.length, Changed: rows.filter(row => row.Original !== row.Rewritten).length, Edits: rows.reduce((n, row) => n + row.Edits.length, 0), Review: review.length, Failures: failures.length, Reasons: counts } };
}

async function safeOutput(root, directory) {
  const allowed = path.resolve(root, '.artifacts/naming-audit'), target = path.resolve(directory);
  if (!target.startsWith(allowed + path.sep)) throw new Error('Output must be below project .artifacts/naming-audit');
  let current = path.parse(target).root;
  for (const part of target.slice(current.length).split(path.sep).filter(Boolean)) {
    current = path.join(current, part);
    const stat = await fs.lstat(current).catch(error => { if (error.code === 'ENOENT') return null; throw error; });
    if (stat?.isSymbolicLink()) throw new Error(`Output refuses symbolic link: ${current}`);
  }
  return target;
}
function wholeDiff(row) {
  if (row.Original === row.Rewritten) return '';
  const before = row.Original.replaceAll('\r\n', '\n').split('\n'), after = row.Rewritten.replaceAll('\r\n', '\n').split('\n');
  if (before.at(-1) === '') before.pop(); if (after.at(-1) === '') after.pop();
  return `--- a/${row.Path}\n+++ b/${row.Path}\n@@ -1,${before.length} +1,${after.length} @@\n` + before.map(x => '-' + x).concat(after.map(x => '+' + x)).join('\n') + '\n';
}
export async function writeNonCsPlan(plan, directory) {
  directory = await safeOutput(plan.Workspace, directory);
  const pending = plan.Files.filter(row => row.Original !== row.Rewritten).map(row => ({ file: path.join(directory, 'Proposed', row.Path), text: row.Rewritten }));
  const outputs = [...pending.map(row => row.file), ...['Plan.json', 'Review.json', 'Review.patch', 'ReviewNotes.md'].map(name => path.join(directory, name))];
  for (const file of outputs) {
    await safeOutput(plan.Workspace, path.dirname(file));
    const stat = await fs.lstat(file).catch(error => { if (error.code === 'ENOENT') return null; throw error; });
    if (stat && (!stat.isFile() || stat.isSymbolicLink() || stat.nlink !== 1)) throw new Error(`Output refuses links or non-file target: ${file}`);
  }
  for (const row of plan.Files) {
    const current = await fs.readFile(path.join(plan.Workspace, row.Path));
    if (digest(current) !== row.Hash) throw new Error(`Source changed during planning: ${row.Path}`);
  }
  await fs.mkdir(directory, { recursive: true });
  for (const row of pending) {
    await fs.mkdir(path.dirname(row.file), { recursive: true }); await fs.writeFile(row.file, row.text);
  }
  await fs.writeFile(path.join(directory, 'Plan.json'), JSON.stringify(plan, null, 2));
  await fs.writeFile(path.join(directory, 'Review.json'), JSON.stringify([...plan.Review, ...plan.Failures], null, 2));
  await fs.writeFile(path.join(directory, 'Review.patch'), plan.Files.map(wholeDiff).join(''));
  const s = plan.Summary;
  await fs.writeFile(path.join(directory, 'ReviewNotes.md'), `# 非 C# 路径边界候选\n\n当前源扫描 ${s.Scanned} 文件，候选改动 ${s.Changed} 文件、${s.Edits} 处，待审 ${s.Review} 处，规划拒绝 ${s.Failures} 文件。\n\n只写本目录下的 Proposed、Review.patch 与 JSON；没有修改工程工具、移动资产或执行导入器。每项源 SHA256 在 Plan.json，写候选前再次核对。\n\n## 审阅门\n\n- NameMap 是持久原始身份注册表。迁移后重规划须合并历史 PathMoves/SourceNames/Nodes，不能用当前 diff 覆盖。\n- 保留逻辑路径变量、SPRITES、外部 source 字段和图集/动画内部身份，只在 I/O 边界解析完整路径。canonicalDir + oldLeaf 先逆向原路径再查精确目标；meta 先解析 owner。\n- Python manifest 中可证明的 asset 路径同步物理路径；source 保留。glob 对原名匹配并返回逻辑路径。保留的 name/stem 是人工审阅证据，不代表已证明业务正确。\n- Python 模块只改唯一项目物理模块规格；sys.path I/O 根单独解析。动态导入/进程参数、PS Name/BaseName、特殊 Git 路径门必须人工闭合。\n- Node 词法候选只针对真实 import/export 规格与显式导入的 fs API；模板内部表达式和未知 fs API 必须审阅。没有宣称通用 JS AST 完整解析。\n- 外部 D:/sevenepic 读取保持原名，写入拒绝；新未登记的旧格式项目输出拒绝，避免重跑生回旧资产。\n\n## 尚未执行\n\n未对产品导入器应用本补丁；未在物理迁移镜像重跑 --check / 输出生成；未验证第三方 CLI 参数、Git 语义路径、图集内部页名；没有 Unity、打包或原生试玩结果。本任务是工具与数据行为验收，不涉及音画改动。\n`);
  return directory;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const values = {};
  for (let i = 2; i < process.argv.length; i += 2) { if (!/^--(workspace|map|out)$/.test(process.argv[i]) || !process.argv[i + 1]) throw new Error('Use --workspace ROOT --map JSON --out .artifacts/naming-audit/Subdirectory; no apply mode'); values[process.argv[i].slice(2)] = process.argv[i + 1]; }
  if (!values.workspace || !values.map || !values.out) throw new Error('workspace, map and out are required');
  const plan = await createNonCsPlan(values.workspace, JSON.parse((await fs.readFile(values.map, 'utf8')).replace(/^\ufeff/, '')));
  await writeNonCsPlan(plan, values.out); console.log(JSON.stringify(plan.Summary));
}
