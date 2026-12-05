#!/usr/bin/env node
/**
 * Merges modular `locales/zh-CN/*.json` files into deterministic distribution packs:
 *   - `dist/zh-cn.pack.json`
 *   - `dist/zh-cn.pack.json.gz` (embedded directly inside GitHubDesktop-zh-CN.exe)
 *
 * Usage:
 *   node tools/build-pack.mjs [--check]
 */
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..');
const LOCALES_DIR = path.join(ROOT, 'locales', 'zh-CN');
const DIST_DIR = path.join(ROOT, 'dist');

const CHECK_ONLY = process.argv.includes('--check');

function sha256(buf) {
  return crypto.createHash('sha256').update(buf).digest('hex');
}

function loadLocaleSources() {
  const metaPath = path.join(LOCALES_DIR, 'meta.json');
  const meta = JSON.parse(fs.readFileSync(metaPath, 'utf8'));

  const files = fs
    .readdirSync(LOCALES_DIR)
    .filter((f) => f.endsWith('.json') && f !== 'meta.json' && f !== 'allowlist.json')
    .sort();

  const scopedMap = new Map();
  const templateMap = new Map();
  const explicitCommon = new Map();
  const conflicts = [];

  for (const file of files) {
    const full = path.join(LOCALES_DIR, file);
    const data = JSON.parse(fs.readFileSync(full, 'utf8'));

    if (Array.isArray(data.scoped)) {
      for (const r of data.scoped) {
        if (!r || typeof r.file !== 'string' || typeof r.src !== 'string' || typeof r.dst !== 'string') {
          throw new Error(`Invalid scoped rule in ${file}: ${JSON.stringify(r)}`);
        }
        if (r.dst === r.src) continue; // no-op rule
        const clean = {
          file: r.file.replace(/\\/g, '/'),
          src: r.src,
          dst: r.dst,
        };
        if (r.prop) clean.prop = r.prop;
        if (r.role) clean.role = r.role;
        if (r.prevLit) clean.prevLit = r.prevLit;
        if (r.nextLit) clean.nextLit = r.nextLit;

        const key = `${clean.file}\0${clean.src}\0${clean.prop || ''}\0${clean.role || ''}\0${clean.prevLit || ''}\0${clean.nextLit || ''}`;
        if (scopedMap.has(key)) {
          const prev = scopedMap.get(key);
          if (prev.dst !== clean.dst) {
            conflicts.push(`Scoped conflict in ${file}: ${clean.file} | ${JSON.stringify(clean.src)} -> ${JSON.stringify(prev.dst)} vs ${JSON.stringify(clean.dst)}`);
          }
          continue;
        }
        scopedMap.set(key, clean);
      }
    }

    if (Array.isArray(data.templates)) {
      for (const t of data.templates) {
        if (!t || typeof t.src !== 'string' || typeof t.dst !== 'string') {
          throw new Error(`Invalid template rule in ${file}: ${JSON.stringify(t)}`);
        }
        if (t.dst === t.src) continue;
        const clean = {
          file: (t.file || '*').replace(/\\/g, '/'),
          src: t.src,
          dst: t.dst,
        };
        if (t.allowDrop) clean.allowDrop = true;
        const key = `${clean.file}\0${clean.src}`;
        if (templateMap.has(key)) {
          const prev = templateMap.get(key);
          if (prev.dst !== clean.dst) {
            conflicts.push(`Template conflict in ${file}: ${clean.file} | ${JSON.stringify(clean.src)} -> ${JSON.stringify(prev.dst)} vs ${JSON.stringify(clean.dst)}`);
          }
          continue;
        }
        templateMap.set(key, clean);
      }
    }

    if (data.common && typeof data.common === 'object') {
      for (const [src, dst] of Object.entries(data.common)) {
        if (typeof dst !== 'string' || !src || dst === src) continue;
        if (explicitCommon.has(src) && explicitCommon.get(src) !== dst) {
          conflicts.push(`Common conflict in ${file}: ${JSON.stringify(src)}`);
        }
        explicitCommon.set(src, dst);
      }
    }
  }

  // Promote unanimous multi-word UI phrases into `common` for rock-solid cross-version resilience
  const dstBySrc = new Map();
  for (const r of scopedMap.values()) {
    if (r.prevLit || r.nextLit) continue;
    if (!dstBySrc.has(r.src)) dstBySrc.set(r.src, new Set());
    dstBySrc.get(r.src).add(r.dst);
  }
  // Never auto-promote a string that was skipped as non-UI/code somewhere!
  const skippedSrcs = new Set();
  for (const file of files) {
    const data = JSON.parse(fs.readFileSync(path.join(LOCALES_DIR, file), 'utf8'));
    if (Array.isArray(data.skip)) {
      for (const s of data.skip) {
        if (s && typeof s.src === 'string') skippedSrcs.add(s.src);
      }
    }
  }
  for (const [src, dstSet] of dstBySrc.entries()) {
    if (dstSet.size !== 1) continue;
    if (skippedSrcs.has(src)) continue;
    if (explicitCommon.has(src)) continue;
    const trimmed = src.trim();
    if (trimmed.length < 6) continue;
    if (src !== trimmed) continue; // keep JSX boundary-spaced fragments strictly file-scoped!
    if (!trimmed.includes(' ') && !trimmed.endsWith('…')) continue;
    if (trimmed.includes('&')) continue; // keep Windows accelerator menu strings scoped
    explicitCommon.set(src, [...dstSet][0]);
  }

  const scoped = Array.from(scopedMap.values()).sort((a, b) =>
    a.file.localeCompare(b.file) ||
    a.src.localeCompare(b.src) ||
    (a.prop || '').localeCompare(b.prop || '') ||
    (a.prevLit || '').localeCompare(b.prevLit || '')
  );

  const templates = Array.from(templateMap.values()).sort((a, b) =>
    a.file.localeCompare(b.file) || a.src.localeCompare(b.src)
  );

  const common = {};
  for (const k of Array.from(explicitCommon.keys()).sort()) {
    common[k] = explicitCommon.get(k);
  }

  const pack = {
    schemaVersion: meta.schemaVersion || 1,
    packVersion: meta.packVersion || '1.0.0',
    locale: meta.locale || 'zh-CN',
    targetDesktopVersion: meta.targetDesktopVersion || '3.7.1',
    testedDesktopVersions: meta.testedDesktopVersions || ['3.7.1'],
    updatedAt: meta.updatedAt || new Date().toISOString(),
    bundles: meta.bundles || ['main.js', 'renderer.js', 'crash.js', '429.js', 'cli.js'],
    stats: {
      sourceFiles: files.length,
      scopedRules: scoped.length,
      templateRules: templates.length,
      commonRules: Object.keys(common).length,
    },
    scoped,
    templates,
    common,
  };

  return { pack, conflicts };
}

const { pack, conflicts } = loadLocaleSources();
if (conflicts.length > 0) {
  console.error(`Found ${conflicts.length} translation conflicts:`);
  for (const c of conflicts.slice(0, 30)) console.error('  - ' + c);
  process.exit(1);
}

const jsonStr = JSON.stringify(pack, null, 2) + '\n';
const jsonMinBuf = Buffer.from(JSON.stringify(pack), 'utf8');
const gzBuf = zlib.gzipSync(jsonMinBuf, { level: 9, mtime: 0 });

const jsonPath = path.join(DIST_DIR, 'zh-cn.pack.json');
const gzPath = path.join(DIST_DIR, 'zh-cn.pack.json.gz');

if (CHECK_ONLY) {
  if (!fs.existsSync(jsonPath) || !fs.existsSync(gzPath)) {
    console.error('dist/zh-cn.pack.json(.gz) missing. Run `node tools/build-pack.mjs`.');
    process.exit(1);
  }
  const curJson = fs.readFileSync(jsonPath, 'utf8').replace(/\r\n/g, '\n');
  if (curJson !== jsonStr) {
    console.error('dist/zh-cn.pack.json is out of date! Run `node tools/build-pack.mjs`.');
    process.exit(1);
  }
  console.log(`Pack check OK (scoped=${pack.stats.scopedRules}, templates=${pack.stats.templateRules}, common=${pack.stats.commonRules})`);
  process.exit(0);
}

fs.mkdirSync(DIST_DIR, { recursive: true });
fs.writeFileSync(jsonPath, jsonStr, 'utf8');
fs.writeFileSync(gzPath, gzBuf);

console.log(`Built ${jsonPath} (${(Buffer.byteLength(jsonStr) / 1024).toFixed(1)} KB, sha256=${sha256(Buffer.from(jsonStr)).slice(0, 12)}…)`);
console.log(`Built ${gzPath} (${(gzBuf.length / 1024).toFixed(1)} KB gzipped)`);
console.log(`Rules: scoped=${pack.stats.scopedRules}, templates=${pack.stats.templateRules}, common=${pack.stats.commonRules} (from ${pack.stats.sourceFiles} locale files)`);
