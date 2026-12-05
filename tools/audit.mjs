#!/usr/bin/env node
/**
 * 5-Gate Localization Quality & Coverage Auditor for github-desktop-zh-cn:
 *   1. Schema & duplicate/empty rule validation
 *   2. Template `${k}` placeholder parity & bounds validation
 *   3. Windows menu `&` accelerator parity (`&File` -> `文件(&F)`)
 *   4. Glossary terminology consistency checks (`docs/GLOSSARY.md`)
 *   5. Live bundle coverage report when `--app <resources/app>` is supplied
 *
 * Usage:
 *   node tools/audit.mjs --schema-only
 *   node tools/audit.mjs --app "C:\Users\...\GitHubDesktop\app-3.7.1\resources\app" [--min-coverage 99] [--dump-missing .work/missing.json]
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { extractFromApp } from './extract.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const LOCALES_DIR = path.join(ROOT, 'locales', 'zh-CN');

function parseArgs(argv) {
  const args = { app: '', schemaOnly: false, minCoverage: 99, dumpMissing: '', showWarnings: 25 };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--app' && argv[i + 1]) args.app = argv[++i];
    else if (a === '--schema-only') args.schemaOnly = true;
    else if (a === '--min-coverage' && argv[i + 1]) args.minCoverage = Number(argv[++i]);
    else if (a === '--dump-missing' && argv[i + 1]) args.dumpMissing = argv[++i];
    else if (a === '--show-warnings' && argv[i + 1]) args.showWarnings = Number(argv[++i]);
  }
  return args;
}

function extractPlaceholders(str) {
  const set = new Set();
  const re = /\$\{(\d+)\}/g;
  let m;
  while ((m = re.exec(str)) !== null) set.add(Number(m[1]));
  return set;
}

function extractAcceleratorLetters(str) {
  // Replace escaped literal `&&` first
  const cleaned = str.replace(/&&/g, '');
  const letters = [];
  const re = /&([A-Za-z0-9])/g;
  let m;
  while ((m = re.exec(cleaned)) !== null) letters.push(m[1].toUpperCase());
  return letters;
}

const VALID_SKIP_REASONS = new Set([
  'enum-key', 'code-internal', 'git-arg', 'llm-prompt', 'brand', 'shortcut',
  'url-or-path', 'file-ext', 'css-or-svg', 'test-only', 'log-or-assert',
  'api-protocol', 'punctuation', 'duplicate', 'proper-noun', 'template-format',
  'non-ui', 'example-data', 'license-legal',
]);

// High-signal forbidden mistranslations per docs/GLOSSARY.md
const GLOSSARY_RULES = [
  { name: 'Stash≠暂存', srcRe: /\bstash(ed|es|ing)?\b/i, badDstRe: /暂存/, hint: 'Stash 应译为“贮藏”，不能译为“暂存”' },
  { name: 'Repository≠储存库', srcRe: /\brepositor(y|ies)\b/i, badDstRe: /储存库|版本库/, hint: 'Repository 统一译为“仓库”' },
  { name: 'Clipboard≠剪切板', srcRe: /\bclipboard\b/i, badDstRe: /剪切板/, hint: 'Clipboard 规范写法为“剪贴板”' },
  { name: 'Cherry-pick≠摘樱桃', srcRe: /\bcherry[- ]?pick/i, badDstRe: /摘樱桃/, hint: 'Cherry-pick 统一译为“拣选”' },
  { name: 'Rebase≠衍合', srcRe: /\brebase/i, badDstRe: /衍合/, hint: 'Rebase 统一译为“变基”' },
  { name: 'Copilot≠副驾驶', srcRe: /\bcopilot\b/i, badDstRe: /副驾驶/, hint: 'Copilot 品牌名保持英文' },
  { name: 'Account≠账号', srcRe: /\baccounts?\b/i, badDstRe: /账号/, hint: 'Account 统一译为“账户”' },
  { name: 'Fork≠分叉', srcRe: /\bfork(ed|s|ing)?\b/i, badDstRe: /分叉/, hint: 'Fork 统一保留 Fork 或译“派生”' },
];

function run() {
  const args = parseArgs(process.argv.slice(2));
  const errors = [];
  const warnings = [];

  const metaPath = path.join(LOCALES_DIR, 'meta.json');
  if (!fs.existsSync(metaPath)) {
    console.error('Missing locales/zh-CN/meta.json');
    process.exit(1);
  }
  const meta = JSON.parse(fs.readFileSync(metaPath, 'utf8'));
  if (meta.schemaVersion !== 1) errors.push(`meta.json schemaVersion must be 1, got ${meta.schemaVersion}`);

  const files = fs
    .readdirSync(LOCALES_DIR)
    .filter((f) => f.endsWith('.json') && f !== 'meta.json' && f !== 'allowlist.json')
    .sort();

  const scopedRules = [];
  const templateRules = [];
  const skippedKeys = new Set();
  const skipReasonCounts = {};

  // Also load optional allowlist.json
  const allowlistPath = path.join(LOCALES_DIR, 'allowlist.json');
  if (fs.existsSync(allowlistPath)) {
    const al = JSON.parse(fs.readFileSync(allowlistPath, 'utf8'));
    for (const item of al.entries || []) {
      if (item.file && item.src) skippedKeys.add(`${item.file}\0${item.src}`);
      else if (item.src) skippedKeys.add(`*\0${item.src}`);
    }
  }

  for (const file of files) {
    let data;
    try {
      data = JSON.parse(fs.readFileSync(path.join(LOCALES_DIR, file), 'utf8'));
    } catch (ex) {
      errors.push(`${file}: invalid JSON: ${ex.message}`);
      continue;
    }

    for (const r of data.scoped || []) {
      if (!r || typeof r.file !== 'string' || typeof r.src !== 'string' || typeof r.dst !== 'string') {
        errors.push(`${file}: malformed scoped entry ${JSON.stringify(r)}`);
        continue;
      }
      if (r.dst.length === 0 && r.src.length > 0 && !r.allowEmpty && r.src !== 's') {
        errors.push(`${file}: empty dst for ${r.file} :: ${JSON.stringify(r.src)}`);
      }
      scopedRules.push({ ...r, _sourceJson: file });

      // Gate 3: Windows menu `&` accelerator parity
      if (r.file.includes('main-process/menu/') && r.prop === 'label' && /(?<!&)&(?!&)[A-Za-z0-9]/.test(r.src)) {
        const srcAcc = extractAcceleratorLetters(r.src);
        const dstAcc = extractAcceleratorLetters(r.dst);
        if (srcAcc.length > 0 && dstAcc.length === 0) {
          warnings.push(`[accel] ${file} ${r.file}: ${JSON.stringify(r.src)} -> ${JSON.stringify(r.dst)} 缺少 (&${srcAcc[0]}) 加速键`);
        }
        if (/…\(&[A-Za-z0-9]\)/.test(r.dst)) {
          errors.push(`[accel-order] ${file}: 省略号 … 应在 (&X) 之后: ${JSON.stringify(r.dst)}`);
        }
      }

      // Gate 4: Glossary check
      for (const g of GLOSSARY_RULES) {
        if (g.srcRe.test(r.src) && g.badDstRe.test(r.dst)) {
          // Special guard: "Stash" and "stage" in same sentence
          if (g.name === 'Stash≠暂存' && /\bstage[ds]?\b/i.test(r.src)) continue;
          errors.push(`[glossary:${g.name}] ${file} ${r.file}: ${JSON.stringify(r.src)} -> ${JSON.stringify(r.dst)} (${g.hint})`);
        }
      }

      // Ellipsis check (`…` vs `...`)
      if (r.src.endsWith('…') && r.dst.endsWith('...')) {
        warnings.push(`[ellipsis] ${file}: 应使用 Unicode 省略号 … 而非 ... : ${JSON.stringify(r.dst)}`);
      }
    }

    for (const t of data.templates || []) {
      if (!t || typeof t.src !== 'string' || typeof t.dst !== 'string') {
        errors.push(`${file}: malformed template entry ${JSON.stringify(t)}`);
        continue;
      }
      templateRules.push({ ...t, _sourceJson: file });

      // Gate 2: placeholder bounds & parity
      const srcPh = extractPlaceholders(t.src);
      const dstPh = extractPlaceholders(t.dst);
      for (const k of dstPh) {
        if (!srcPh.has(k)) {
          errors.push(`[placeholder-oob] ${file} ${t.file}: dst 包含越界占位符 \${${k}}: ${JSON.stringify(t.src)} -> ${JSON.stringify(t.dst)}`);
        }
      }
      if (!t.allowDrop) {
        for (const k of srcPh) {
          if (!dstPh.has(k)) {
            errors.push(`[placeholder-drop] ${file} ${t.file}: dst 遗漏占位符 \${${k}}（如确为纯复数后缀请加 allowDrop:true）: ${JSON.stringify(t.src)} -> ${JSON.stringify(t.dst)}`);
          }
        }
      }

      // Gate 4: Glossary check on templates
      for (const g of GLOSSARY_RULES) {
        if (g.srcRe.test(t.src) && g.badDstRe.test(t.dst)) {
          if (g.name === 'Stash≠暂存' && /\bstage[ds]?\b/i.test(t.src)) continue;
          errors.push(`[glossary:${g.name}] ${file} ${t.file}: ${JSON.stringify(t.src)} -> ${JSON.stringify(t.dst)} (${g.hint})`);
        }
      }
    }

    for (const s of data.skip || []) {
      if (!s || typeof s.file !== 'string' || typeof s.src !== 'string') {
        errors.push(`${file}: malformed skip entry ${JSON.stringify(s)}`);
        continue;
      }
      const reason = s.reason || 'non-ui';
      skipReasonCounts[reason] = (skipReasonCounts[reason] || 0) + 1;
      if (!VALID_SKIP_REASONS.has(reason)) {
        warnings.push(`[skip-reason] ${file}: 非常规 skip reason "${reason}"`);
      }
      skippedKeys.add(`${s.file.replace(/\\/g, '/')}\0${s.src}`);
    }
  }

  // Check scoped conflicts
  const scopedSeen = new Map();
  for (const r of scopedRules) {
    const k = `${r.file}\0${r.src}\0${r.prop || ''}\0${r.role || ''}\0${r.prevLit || ''}\0${r.nextLit || ''}`;
    if (scopedSeen.has(k) && scopedSeen.get(k).dst !== r.dst) {
      errors.push(`[conflict] ${r.file} :: ${JSON.stringify(r.src)} -> ${JSON.stringify(scopedSeen.get(k).dst)} vs ${JSON.stringify(r.dst)}`);
    }
    scopedSeen.set(k, r);
  }

  console.log(`Locale files: ${files.length} | scoped=${scopedRules.length} | templates=${templateRules.length} | skipped=${skippedKeys.size}`);
  console.log('Skip breakdown:', skipReasonCounts);

  // Gate 5: Coverage against real GitHub Desktop installation
  if (args.app && !args.schemaOnly) {
    const ext = extractFromApp(args.app, { includeSnippets: true });

    // Build lookup matching C# DictionaryPack
    const byFile = new Map();
    for (const r of scopedRules) {
      if (!byFile.has(r.file)) byFile.set(r.file, new Map());
      const m = byFile.get(r.file);
      if (!m.has(r.src)) m.set(r.src, []);
      m.get(r.src).push(r);
    }
    const tplByFile = new Map();
    const globalTpl = new Set();
    for (const t of templateRules) {
      if (t.file === '*') globalTpl.add(t.src);
      else {
        if (!tplByFile.has(t.file)) tplByFile.set(t.file, new Set());
        tplByFile.get(t.file).add(t.src);
      }
    }

    let strTrans = 0, strSkip = 0, strMiss = 0;
    const missingStrings = [];
    const seenMissStr = new Set();

    for (const e of ext.strings) {
      const candidates = byFile.get(e.file)?.get(e.src);
      const matched = candidates?.some((r) =>
        (!r.prop || r.prop === e.prop) &&
        (!r.role || r.role === e.role) &&
        (!r.prevLit || r.prevLit === e.prevLit) &&
        (!r.nextLit || r.nextLit === e.nextLit)
      );
      if (matched) {
        strTrans++;
      } else if (skippedKeys.has(`${e.file}\0${e.src}`) || skippedKeys.has(`*\0${e.src}`)) {
        strSkip++;
      } else {
        strMiss++;
        const mk = `${e.file}\0${e.src}\0${e.prop || ''}\0${e.role}\0${e.prevLit || ''}\0${e.nextLit || ''}`;
        if (!seenMissStr.has(mk)) {
          seenMissStr.add(mk);
          missingStrings.push(e);
        }
      }
    }

    let tplTrans = 0, tplSkip = 0, tplMiss = 0;
    const missingTemplates = [];
    const seenMissTpl = new Set();

    for (const t of ext.templates) {
      if (tplByFile.get(t.file)?.has(t.src) || globalTpl.has(t.src)) {
        tplTrans++;
      } else if (skippedKeys.has(`${t.file}\0${t.src}`) || skippedKeys.has(`*\0${t.src}`)) {
        tplSkip++;
      } else {
        tplMiss++;
        const mk = `${t.file}\0${t.src}`;
        if (!seenMissTpl.has(mk)) {
          seenMissTpl.add(mk);
          missingTemplates.push(t);
        }
      }
    }

    const uiTotal = strTrans + strMiss + tplTrans + tplMiss;
    const uiDone = strTrans + tplTrans;
    const covPct = uiTotal > 0 ? (uiDone * 100) / uiTotal : 100;

    console.log('\n=== Coverage Report ===');
    console.log(`Strings:   translated=${strTrans}, allowlisted/skip=${strSkip}, missing=${strMiss} (unique missing=${missingStrings.length})`);
    console.log(`Templates: translated=${tplTrans}, allowlisted/skip=${tplSkip}, missing=${tplMiss} (unique missing=${missingTemplates.length})`);
    console.log(`User-visible UI Coverage: ${uiDone}/${uiTotal} (${covPct.toFixed(2)}%) [gate: >= ${args.minCoverage}%]`);

    if (args.dumpMissing) {
      fs.mkdirSync(path.dirname(args.dumpMissing), { recursive: true });
      fs.writeFileSync(args.dumpMissing, JSON.stringify({ missingStrings, missingTemplates }, null, 2), 'utf8');
      console.log(`Dumped missing entries to ${args.dumpMissing}`);
    }

    if (missingStrings.length > 0) {
      console.log('\nSample missing strings (first 20):');
      for (const m of missingStrings.slice(0, 20)) {
        console.log(`  [${m.bundle}] ${m.file}:${m.origLine} (${m.role}) ${JSON.stringify(m.src)}`);
      }
    }
    if (missingTemplates.length > 0) {
      console.log('\nSample missing templates (first 20):');
      for (const m of missingTemplates.slice(0, 20)) {
        console.log(`  [${m.bundle}] ${m.file}:${m.origLine} ${JSON.stringify(m.src)}`);
      }
    }

    if (covPct < args.minCoverage) {
      errors.push(`[coverage] ${covPct.toFixed(2)}% is below gate ${args.minCoverage}% (${missingStrings.length} unique strings, ${missingTemplates.length} unique templates missing)`);
    }
  }

  if (warnings.length > 0) {
    console.log(`\nWarnings (${warnings.length}):`);
    for (const w of warnings.slice(0, args.showWarnings)) console.log('  ⚠ ' + w);
    if (warnings.length > args.showWarnings) console.log(`  ... and ${warnings.length - args.showWarnings} more`);
  }

  if (errors.length > 0) {
    console.error(`\nErrors (${errors.length}):`);
    for (const e of errors.slice(0, 50)) console.error('  ✖ ' + e);
    if (errors.length > 50) console.error(`  ... and ${errors.length - 50} more`);
    process.exit(1);
  }

  console.log('\nAudit PASSED with 0 errors!');
}

run();
