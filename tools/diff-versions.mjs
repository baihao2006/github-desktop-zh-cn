#!/usr/bin/env node
/**
 * Diffs extractable UI strings & templates between two GitHub Desktop installations.
 * Useful when a new GitHub Desktop release arrives!
 *
 * Usage:
 *   node tools/diff-versions.mjs --old "<old>/resources/app" --new "<new>/resources/app" [--out .work/diff.json]
 */
import fs from 'node:fs';
import path from 'node:path';
import { extractFromApp } from './extract.mjs';

function parseArgs(argv) {
  const args = { oldDir: '', newDir: '', out: '' };
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === '--old' && argv[i + 1]) args.oldDir = argv[++i];
    else if (argv[i] === '--new' && argv[i + 1]) args.newDir = argv[++i];
    else if (argv[i] === '--out' && argv[i + 1]) args.out = argv[++i];
  }
  return args;
}

const args = parseArgs(process.argv.slice(2));
if (!args.oldDir || !args.newDir) {
  console.error('Usage: node tools/diff-versions.mjs --old <app-dir> --new <app-dir> [--out diff.json]');
  process.exit(1);
}

const oldPkg = JSON.parse(fs.readFileSync(path.join(args.oldDir, 'package.json'), 'utf8'));
const newPkg = JSON.parse(fs.readFileSync(path.join(args.newDir, 'package.json'), 'utf8'));
const oldExt = extractFromApp(args.oldDir, { includeSnippets: false });
const newExt = extractFromApp(args.newDir, { includeSnippets: true });

const oldStrSet = new Set(oldExt.strings.map((s) => `${s.file}\0${s.src}`));
const newStrSet = new Set(newExt.strings.map((s) => `${s.file}\0${s.src}`));
const oldTplSet = new Set(oldExt.templates.map((t) => `${t.file}\0${t.src}`));
const newTplSet = new Set(newExt.templates.map((t) => `${t.file}\0${t.src}`));

const addedStrings = [];
const seenA = new Set();
for (const s of newExt.strings) {
  const k = `${s.file}\0${s.src}`;
  if (!oldStrSet.has(k) && !seenA.has(k)) { seenA.add(k); addedStrings.push(s); }
}
const removedStrings = [...oldStrSet].filter((k) => !newStrSet.has(k)).map((k) => {
  const [file, src] = k.split('\0');
  return { file, src };
});
const addedTemplates = [];
const seenAT = new Set();
for (const t of newExt.templates) {
  const k = `${t.file}\0${t.src}`;
  if (!oldTplSet.has(k) && !seenAT.has(k)) { seenAT.add(k); addedTemplates.push(t); }
}
const removedTemplates = [...oldTplSet].filter((k) => !newTplSet.has(k)).map((k) => {
  const [file, src] = k.split('\0');
  return { file, src };
});

console.log(`Diff GitHub Desktop v${oldPkg.version} -> v${newPkg.version}`);
console.log(`  Strings:   +${addedStrings.length} added, -${removedStrings.length} removed`);
console.log(`  Templates: +${addedTemplates.length} added, -${removedTemplates.length} removed`);

if (args.out) {
  fs.mkdirSync(path.dirname(args.out), { recursive: true });
  fs.writeFileSync(args.out, JSON.stringify({ from: oldPkg.version, to: newPkg.version, addedStrings, removedStrings, addedTemplates, removedTemplates }, null, 2), 'utf8');
  console.log(`Wrote ${args.out}`);
}
