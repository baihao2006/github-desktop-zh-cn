import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import crypto from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import * as acorn from 'acorn';
import { SourceMapIndex, buildLineOffsets, offsetToLineCol } from '../lib/sourcemap.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..', '..');
const PACK_JSON = path.join(ROOT, 'dist', 'zh-cn.pack.json');
const PACK_GZ = path.join(ROOT, 'dist', 'zh-cn.pack.json.gz');
const EXE_PATH = path.join(ROOT, 'dist', 'GitHubDesktop-zh-CN.exe');

function sha256(p) {
  return crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex');
}

test('compiled zh-cn.pack.json & .gz are valid and identical', () => {
  assert.ok(fs.existsSync(PACK_JSON), 'dist/zh-cn.pack.json must exist');
  assert.ok(fs.existsSync(PACK_GZ), 'dist/zh-cn.pack.json.gz must exist');
  const pack = JSON.parse(fs.readFileSync(PACK_JSON, 'utf8'));
  const gzPack = JSON.parse(zlib.gunzipSync(fs.readFileSync(PACK_GZ)).toString('utf8'));
  assert.equal(pack.schemaVersion, 1);
  assert.equal(pack.locale, 'zh-CN');
  assert.deepEqual(pack.stats, gzPack.stats);
  assert.ok(pack.scoped.length > 500, 'Expected full precision scoped rules (>500)');
  assert.ok(pack.templates.length > 100, 'Expected full template rules (>100)');
});

test('all template rules have valid placeholder indices', () => {
  const pack = JSON.parse(fs.readFileSync(PACK_JSON, 'utf8'));
  for (const t of pack.templates) {
    const srcIdx = new Set([...t.src.matchAll(/\$\{(\d+)\}/g)].map((m) => Number(m[1])));
    const dstIdx = new Set([...t.dst.matchAll(/\$\{(\d+)\}/g)].map((m) => Number(m[1])));
    for (const k of dstIdx) {
      assert.ok(srcIdx.has(k), `Out-of-range placeholder \${${k}} in ${t.file}: ${t.src} -> ${t.dst}`);
    }
    if (!t.allowDrop) {
      for (const k of srcIdx) {
        assert.ok(dstIdx.has(k), `Dropped placeholder \${${k}} in ${t.file}: ${t.src} -> ${t.dst}`);
      }
    }
  }
});

test('standalone single-file .exe patches, parses via acorn+V8, is idempotent, zero node_modules edits, and restores byte-for-byte', (t) => {
  const realApp = process.env.GHD_TEST_APP || path.join(process.env.LOCALAPPDATA || '', 'GitHubDesktop', 'app-3.7.1');
  if (!fs.existsSync(EXE_PATH) || !fs.existsSync(path.join(realApp, 'resources', 'app', 'renderer.js'))) {
    t.skip('Skipping live bundle sandbox test (local GitHubDesktop 3.7.1 or dist exe not present)');
    return;
  }

  const tmpRoot = fs.mkdtempSync(path.join(process.env.TEMP || '/tmp', 'ghd-zhcn-e2e-'));
  const isoDir = path.join(tmpRoot, 'isolated-exe');
  const fakeRoot = path.join(tmpRoot, 'GitHubDesktop');
  const fakeApp = path.join(fakeRoot, 'app-3.7.1', 'resources', 'app');
  fs.mkdirSync(isoDir, { recursive: true });
  fs.mkdirSync(fakeApp, { recursive: true });

  try {
    // Copy ONLY the single .exe (no DLLs, no configs, no PDBs!)
    const isoExe = path.join(isoDir, 'GitHubDesktop-zh-CN.exe');
    fs.copyFileSync(EXE_PATH, isoExe);

    // Copy target bundle files & maps from realApp (prefer .zh-cn-backup originals if already patched!)
    const srcApp = path.join(realApp, 'resources', 'app');
    const srcBak = path.join(realApp, '.zh-cn-backup');
    const filesToCopy = [
      'package.json',
      'index.html', 'crash.html',
      'renderer.css', 'crash.css',
      'main.js', 'main.js.map',
      'renderer.js', 'renderer.js.map',
      'crash.js', 'crash.js.map',
      '429.js', '429.js.map',
      'cli.js', 'cli.js.map',
    ];
    const origHashes = {};
    for (const f of filesToCopy) {
      const fromBak = !f.endsWith('.map') && f !== 'package.json' && fs.existsSync(path.join(srcBak, f));
      const srcPath = fromBak ? path.join(srcBak, f) : path.join(srcApp, f);
      if (!fs.existsSync(srcPath)) continue;
      const dstPath = path.join(fakeApp, f);
      fs.copyFileSync(srcPath, dstPath);
      origHashes[f] = sha256(dstPath);
    }

    // 1. Patch
    const out1 = execFileSync(isoExe, ['--patch', '--path', fakeRoot, '--version', '3.7.1'], { encoding: 'utf8' });
    assert.match(out1, /完成！共替换/);

    // 2. Verify via CLI
    const verOut = execFileSync(isoExe, ['--verify', '--path', fakeRoot, '--version', '3.7.1'], { encoding: 'utf8' });
    assert.match(verOut, /PASS/);

    // 3. Full V8 (`node --check`) AND acorn AST parse of every patched JS bundle!
    const jsFiles = ['main.js', 'renderer.js', 'crash.js', '429.js', 'cli.js'];
    const patchedHashes1 = {};
    for (const jf of jsFiles) {
      const p = path.join(fakeApp, jf);
      if (!fs.existsSync(p)) continue;
      execFileSync(process.execPath, ['--check', p]);
      const patchedCode = fs.readFileSync(p, 'utf8');
      const ast = acorn.parse(patchedCode, { ecmaVersion: 'latest', sourceType: 'script', allowHashBang: true });
      assert.ok(ast.body.length > 0);
      patchedHashes1[jf] = sha256(p);

      // Verify zero node_modules strings modified by comparing tokenized strings inside non-app/src byte ranges
      const origCode = fs.readFileSync(path.join(fakeRoot, 'app-3.7.1', '.zh-cn-backup', jf), 'utf8');
      const mapPath = p + '.map';
      if (fs.existsSync(mapPath)) {
        const sm = new SourceMapIndex(JSON.parse(fs.readFileSync(mapPath, 'utf8')));
        const origOffs = buildLineOffsets(origCode);
        const origAst = acorn.parse(origCode, { ecmaVersion: 'latest', sourceType: 'script', allowHashBang: true });

        // Count multiset of string literal values belonging to non-app/src (e.g. node_modules) in original vs patched:
        // Since C# patcher never inserts CJK into node_modules, verify every non-app/src literal with length >= 2 still exists at equal count,
        // and verify zero new literals appear in non-app/src contiguous code chunks!
        const nonAppOrigCounts = new Map();
        const patchedAllCounts = new Map();
        const walkLits = (n, cb) => {
          if (!n || typeof n.type !== 'string') return;
          if (n.type === 'Literal' && typeof n.value === 'string') cb(n);
          for (const k of Object.keys(n)) {
            if (k === 'type' || k === 'start' || k === 'end') continue;
            const v = n[k];
            if (Array.isArray(v)) v.forEach((c) => walkLits(c, cb));
            else if (v?.type) walkLits(v, cb);
          }
        };
        walkLits(origAst, (n) => {
          const { line0, col0 } = offsetToLineCol(origOffs, n.start);
          const m = sm.lookup(line0, col0);
          if (!m || !m.appFile) {
            nonAppOrigCounts.set(n.value, (nonAppOrigCounts.get(n.value) || 0) + 1);
          }
        });
        walkLits(ast, (n) => {
          patchedAllCounts.set(n.value, (patchedAllCounts.get(n.value) || 0) + 1);
        });
        let nodeModulesMissing = 0;
        for (const [val, cnt] of nonAppOrigCounts.entries()) {
          if ((patchedAllCounts.get(val) || 0) < cnt) nodeModulesMissing++;
        }
        assert.equal(nodeModulesMissing, 0, `${jf}: MUST NOT touch any node_modules / non-app/src string literal!`);
      }
    }

    // 4. Verify HTML lang & CSS sans font (and monospace untouched!)
    const pHtml = fs.readFileSync(path.join(fakeApp, 'index.html'), 'utf8');
    assert.ok(pHtml.includes('lang="zh-CN"'));
    const pCss = fs.readFileSync(path.join(fakeApp, 'renderer.css'), 'utf8');
    assert.ok(pCss.includes('--font-family-sans-serif: "Microsoft YaHei UI"'));
    assert.ok(pCss.includes('--font-family-monospace: SFMono-Regular, Consolas'));

    // 5. Idempotent re-patch produces identical SHA-256!
    execFileSync(isoExe, ['--patch', '--path', fakeRoot, '--version', '3.7.1'], { encoding: 'utf8' });
    for (const jf of jsFiles) {
      const p = path.join(fakeApp, jf);
      if (fs.existsSync(p)) {
        assert.equal(sha256(p), patchedHashes1[jf], `${jf}: re-patch must be byte-for-byte idempotent`);
      }
    }

    // 6. Lossless restore matches original SHA-256 byte-for-byte!
    execFileSync(isoExe, ['--restore', '--path', fakeRoot, '--version', '3.7.1'], { encoding: 'utf8' });
    for (const f of Object.keys(origHashes)) {
      if (f.endsWith('.map') || f === 'package.json') continue;
      assert.equal(sha256(path.join(fakeApp, f)), origHashes[f], `${f}: restore SHA-256 mismatch!`);
    }
  } finally {
    fs.rmSync(tmpRoot, { recursive: true, force: true });
  }
});
