#!/usr/bin/env node
/**
 * AST + SourceMap UI string extractor for GitHub Desktop bundles.
 * Usage:
 *   node tools/extract.mjs --app "C:\Users\...\GitHubDesktop\app-3.7.1\resources\app" [--out .work/extracted-3.7.1]
 */
import fs from 'node:fs';
import path from 'node:path';
import * as acorn from 'acorn';
import { SourceMapIndex, buildLineOffsets, offsetToLineCol } from './lib/sourcemap.mjs';
import {
  FORBIDDEN_PROP_NAMES,
  FORBIDDEN_CALL_METHODS,
  FORBIDDEN_CALLEE_OBJECTS,
  SKIP_SOURCE_PATTERNS,
  UI_PROP_NAMES,
  isLikelyNonUiLiteral,
  classifyDomain,
} from './lib/filters.mjs';

const DEFAULT_BUNDLES = ['main.js', 'renderer.js', 'crash.js', '429.js', 'cli.js'];

function parseArgs(argv) {
  const args = { app: '', out: '', bundles: DEFAULT_BUNDLES, includeSnippets: true };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--app' && argv[i + 1]) args.app = argv[++i];
    else if (a === '--out' && argv[i + 1]) args.out = argv[++i];
    else if (a === '--no-snippets') args.includeSnippets = false;
    else if (a === '--bundles' && argv[i + 1]) args.bundles = argv[++i].split(',');
  }
  return args;
}

function getPropName(propNode) {
  if (!propNode || propNode.computed) return null;
  if (propNode.key.type === 'Identifier') return propNode.key.name;
  if (propNode.key.type === 'Literal' && typeof propNode.key.value === 'string') return propNode.key.value;
  return null;
}

function isCreateElementCall(callNode) {
  if (!callNode || callNode.type !== 'CallExpression') return false;
  const c = callNode.callee;
  if (c.type === 'MemberExpression' && !c.computed && c.property.type === 'Identifier' && c.property.name === 'createElement') {
    return true;
  }
  if (c.type === 'Identifier' && c.name === 'createElement') return true;
  return false;
}

function getCalleeInfo(callNode) {
  if (!callNode || (callNode.type !== 'CallExpression' && callNode.type !== 'NewExpression')) return {};
  const c = callNode.callee;
  if (c.type === 'Identifier') return { method: c.name, obj: null };
  if (c.type === 'MemberExpression' && !c.computed && c.property.type === 'Identifier') {
    let obj = null;
    if (c.object.type === 'Identifier') obj = c.object.name;
    else if (c.object.type === 'MemberExpression' && !c.object.computed && c.object.property.type === 'Identifier') {
      obj = c.object.property.name;
    }
    return { method: c.property.name, obj };
  }
  return {};
}

function isForbiddenAncestry(ancestors, node) {
  const parent = ancestors[ancestors.length - 1];
  if (!parent) return { forbidden: false, role: 'expr', prop: null };

  // Object property key
  if (parent.type === 'Property' && parent.key === node && !parent.computed) {
    return { forbidden: true, reason: 'obj-key' };
  }
  // MethodDefinition / PropertyDefinition key
  if ((parent.type === 'MethodDefinition' || parent.type === 'PropertyDefinition') && parent.key === node && !parent.computed) {
    return { forbidden: true, reason: 'class-key' };
  }
  // Import / Export source
  if (parent.type === 'ImportDeclaration' || parent.type === 'ExportNamedDeclaration' || parent.type === 'ExportAllDeclaration' || parent.type === 'ImportExpression') {
    return { forbidden: true, reason: 'import' };
  }
  // Computed member access obj["key"]
  if (parent.type === 'MemberExpression' && parent.property === node && parent.computed) {
    return { forbidden: true, reason: 'member-index' };
  }
  // switch case "..."
  if (parent.type === 'SwitchCase' && parent.test === node) {
    return { forbidden: true, reason: 'switch-case' };
  }
  // Comparisons === !== == != in instanceof
  if (parent.type === 'BinaryExpression' && ['===', '!==', '==', '!=', 'in', 'instanceof'].includes(parent.operator)) {
    return { forbidden: true, reason: 'comparison' };
  }
  // 'use strict' directive
  if (parent.type === 'ExpressionStatement' && parent.expression === node) {
    return { forbidden: true, reason: 'directive' };
  }
  // Tagged template literal (e.g. css`...`, gql`...`, raw`...`)
  if (parent.type === 'TaggedTemplateExpression' && parent.quasi === node) {
    return { forbidden: true, reason: 'tagged-template' };
  }

  // Direct NewExpression RegExp
  if (parent.type === 'NewExpression') {
    const { method } = getCalleeInfo(parent);
    if (method === 'RegExp') return { forbidden: true, reason: 'new-regexp' };
    if (method === 'URL') return { forbidden: true, reason: 'new-url' };
  }

  // Walk upward through conditional / logical expressions to inspect enclosing Property or CallExpression
  let cur = node;
  let propName = null;
  let role = 'expr';
  let prevLit = null;
  let nextLit = null;

  for (let i = ancestors.length - 1; i >= 0; i--) {
    const anc = ancestors[i];
    if (anc.type === 'ConditionalExpression') {
      if (anc.test === cur) return { forbidden: true, reason: 'cond-test' };
      cur = anc;
      continue;
    }
    if (anc.type === 'LogicalExpression') {
      cur = anc;
      continue;
    }
    if (anc.type === 'SequenceExpression') {
      cur = anc;
      continue;
    }
    if (anc.type === 'ParenthesizedExpression') {
      cur = anc;
      continue;
    }
    if (anc.type === 'Property' && anc.value === cur) {
      const pn = getPropName(anc);
      if (pn) {
        if (pn.startsWith('data-') || FORBIDDEN_PROP_NAMES.has(pn)) {
          return { forbidden: true, reason: `prop:${pn}` };
        }
        propName = pn;
        role = `prop:${pn}`;
      }
      break;
    }
    if (anc.type === 'AssignmentExpression' && anc.right === cur && anc.left.type === 'MemberExpression' && !anc.left.computed && anc.left.property.type === 'Identifier') {
      const pn = anc.left.property.name;
      if (FORBIDDEN_PROP_NAMES.has(pn)) return { forbidden: true, reason: `assign:${pn}` };
      if (UI_PROP_NAMES.has(pn)) { propName = pn; role = `prop:${pn}`; }
      break;
    }
    if (anc.type === 'CallExpression') {
      const argIdx = anc.arguments.indexOf(cur);
      if (isCreateElementCall(anc)) {
        if (argIdx === 0) return { forbidden: true, reason: 'jsx-tag' };
        if (argIdx >= 2) {
          role = 'jsx:child';
          // Capture immediate sibling string literals for fragment anchoring
          for (let j = argIdx - 1; j >= 2; j--) {
            const sib = anc.arguments[j];
            if (sib.type === 'Literal' && typeof sib.value === 'string' && sib.value.trim().length > 0) {
              prevLit = sib.value;
              break;
            }
          }
          for (let j = argIdx + 1; j < anc.arguments.length; j++) {
            const sib = anc.arguments[j];
            if (sib.type === 'Literal' && typeof sib.value === 'string' && sib.value.trim().length > 0) {
              nextLit = sib.value;
              break;
            }
          }
          break;
        }
      }
      const { method, obj } = getCalleeInfo(anc);
      if (obj && FORBIDDEN_CALLEE_OBJECTS.has(obj)) {
        return { forbidden: true, reason: `callee-obj:${obj}.${method}` };
      }
      if (method && FORBIDDEN_CALL_METHODS.has(method)) {
        // Exception: throw new Error / showError / formatError still allowed
        return { forbidden: true, reason: `callee:${method}` };
      }
      // Special check: classnames / cx(...) calls
      if (method === 'classNames' || method === 'classnames') {
        return { forbidden: true, reason: 'classnames' };
      }
      break;
    }
    if (anc.type === 'NewExpression') {
      const { method } = getCalleeInfo(anc);
      if (method === 'Error' || method === 'TypeError' || method === 'RangeError') {
        role = 'error';
      }
      break;
    }
    if (anc.type === 'ArrayExpression') {
      // Check if array is inside a forbidden call like git(['status', ...]) or classNames([...])
      const grand = i > 0 ? ancestors[i - 1] : null;
      if (grand && grand.type === 'CallExpression') {
        const { method, obj } = getCalleeInfo(grand);
        if ((obj && FORBIDDEN_CALLEE_OBJECTS.has(obj)) || (method && FORBIDDEN_CALL_METHODS.has(method))) {
          return { forbidden: true, reason: `array-callee:${method}` };
        }
      }
      if (grand && grand.type === 'Property') {
        const pn = getPropName(grand);
        if (pn && FORBIDDEN_PROP_NAMES.has(pn)) return { forbidden: true, reason: `array-prop:${pn}` };
        if (pn && UI_PROP_NAMES.has(pn)) { propName = pn; role = `prop:${pn}`; }
      }
      break;
    }
    if (anc.type === 'BinaryExpression' && anc.operator === '+') {
      cur = anc;
      continue;
    }
    break;
  }

  // Also check if ANY ancestor is a console.* / log.* call
  for (let i = ancestors.length - 1; i >= Math.max(0, ancestors.length - 8); i--) {
    const anc = ancestors[i];
    if (anc.type === 'CallExpression') {
      const { method, obj } = getCalleeInfo(anc);
      if (obj && (obj === 'console' || obj === 'log') && ['log', 'info', 'warn', 'error', 'debug', 'trace'].includes(method)) {
        return { forbidden: true, reason: `ancestor-log:${obj}.${method}` };
      }
      if (method === 'assertNever' || method === 'fatalError' || method === 'equal') {
        return { forbidden: true, reason: `ancestor-assert:${method}` };
      }
    }
  }

  return { forbidden: false, role, prop: propName, prevLit, nextLit };
}

function walkAst(node, ancestors, visitor) {
  if (!node || typeof node.type !== 'string') return;
  visitor(node, ancestors);
  ancestors.push(node);
  for (const key of Object.keys(node)) {
    if (key === 'type' || key === 'start' || key === 'end' || key === 'loc' || key === 'range') continue;
    const val = node[key];
    if (Array.isArray(val)) {
      for (let i = 0; i < val.length; i++) {
        const child = val[i];
        if (child && typeof child.type === 'string') walkAst(child, ancestors, visitor);
      }
    } else if (val && typeof val.type === 'string') {
      walkAst(val, ancestors, visitor);
    }
  }
  ancestors.pop();
}

export function extractFromApp(appDir, { bundles = DEFAULT_BUNDLES, includeSnippets = false } = {}) {
  const strings = [];
  const templates = [];
  const stats = {};

  const backupDir = path.resolve(appDir, '..', '..', '.zh-cn-backup');
  const hasBackup = fs.existsSync(path.join(backupDir, 'manifest.json'));

  for (const bundle of bundles) {
    const liveJsPath = path.join(appDir, bundle);
    const bakJsPath = path.join(backupDir, bundle);
    const jsPath = hasBackup && fs.existsSync(bakJsPath) ? bakJsPath : liveJsPath;
    const mapPath = liveJsPath + '.map';
    if (!fs.existsSync(jsPath)) continue;

    const code = fs.readFileSync(jsPath, 'utf8');
    const lineOffsets = buildLineOffsets(code);
    let sm = null;
    if (fs.existsSync(mapPath)) {
      sm = new SourceMapIndex(JSON.parse(fs.readFileSync(mapPath, 'utf8')));
    }

    const ast = acorn.parse(code, {
      ecmaVersion: 'latest',
      sourceType: 'script',
      allowHashBang: true,
    });

    let bStrings = 0;
    let bTemplates = 0;
    let bSkippedForbidden = 0;
    let bSkippedNonUi = 0;
    let bSkippedSource = 0;

    walkAst(ast, [], (node, ancestors) => {
      if (node.type === 'Literal' && typeof node.value === 'string') {
        const { line0, col0 } = offsetToLineCol(lineOffsets, node.start);
        const mapped = sm ? sm.lookup(line0, col0) : null;
        if (sm && (!mapped || !mapped.appFile)) return;
        const appFile = mapped ? mapped.appFile : '(no-map)';
        if (SKIP_SOURCE_PATTERNS.some((re) => re.test(appFile))) {
          bSkippedSource++;
          return;
        }
        const ctx = isForbiddenAncestry(ancestors, node);
        if (ctx.forbidden) {
          bSkippedForbidden++;
          return;
        }
        if (isLikelyNonUiLiteral(node.value, ctx.prop, ctx.role)) {
          bSkippedNonUi++;
          return;
        }
        // Skip internal Error strings inside pure lib/ files unless UI-like sentence (contains space & starts with capital)
        if (appFile.startsWith('lib/') && ctx.role === 'error') {
          const t = node.value.trim();
          if (!/^[A-Z].*\s/.test(t)) {
            bSkippedNonUi++;
            return;
          }
        }
        bStrings++;
        const entry = {
          bundle,
          domain: classifyDomain(bundle, appFile),
          file: appFile,
          origLine: mapped ? mapped.origLine + 1 : 0,
          role: ctx.role,
          prop: ctx.prop || null,
          prevLit: ctx.prevLit || null,
          nextLit: ctx.nextLit || null,
          src: node.value,
        };
        if (includeSnippets && mapped) {
          entry.snippet = sm.getSnippet(mapped.sourceIndex, mapped.origLine, 1);
        }
        strings.push(entry);
      } else if (node.type === 'TemplateLiteral' && node.expressions.length > 0) {
        const { line0, col0 } = offsetToLineCol(lineOffsets, node.start);
        const mapped = sm ? sm.lookup(line0, col0) : null;
        if (sm && (!mapped || !mapped.appFile)) return;
        const appFile = mapped ? mapped.appFile : '(no-map)';
        if (SKIP_SOURCE_PATTERNS.some((re) => re.test(appFile))) {
          bSkippedSource++;
          return;
        }
        const ctx = isForbiddenAncestry(ancestors, node);
        if (ctx.forbidden) {
          bSkippedForbidden++;
          return;
        }
        const quasis = node.quasis.map((q) => (q.value.cooked != null ? q.value.cooked : q.value.raw));
        const joinedStatic = quasis.join('');
        if (!/[A-Za-z]{2,}/.test(joinedStatic)) {
          bSkippedNonUi++;
          return;
        }
        // Skip CSS/URL/path/git-ref/className templates
        if (/^(https?:|file:|github-|refs\/|--|\.|\/|rgb|hsl|calc|var\(|translate|rotate|scale)/i.test(quasis[0].trim())) {
          bSkippedNonUi++;
          return;
        }
        if (quasis.every((q) => q.trim() === '' || /^[\s\-_.:/\\#@?&=,+()[\]{}%$]+$/.test(q))) {
          bSkippedNonUi++;
          return;
        }
        let pattern = '';
        for (let i = 0; i < quasis.length; i++) {
          pattern += quasis[i];
          if (i < node.expressions.length) pattern += `\${${i}}`;
        }
        // Skip pure kebab-case CSS class templates like `icon-${0} active`
        if (/^[a-z0-9-]+\$\{0\}[a-z0-9-\s]*$/.test(pattern.trim()) && pattern.includes('-')) {
          bSkippedNonUi++;
          return;
        }
        bTemplates++;
        const entry = {
          bundle,
          domain: classifyDomain(bundle, appFile),
          file: appFile,
          origLine: mapped ? mapped.origLine + 1 : 0,
          role: ctx.role,
          prop: ctx.prop || null,
          exprCount: node.expressions.length,
          src: pattern,
          exprSamples: node.expressions.map((e) => code.slice(e.start, Math.min(e.end, e.start + 45))),
        };
        if (includeSnippets && mapped) {
          entry.snippet = sm.getSnippet(mapped.sourceIndex, mapped.origLine, 1);
        }
        templates.push(entry);
      } else if (node.type === 'TemplateLiteral' && node.expressions.length === 0) {
        // No-substitution template literal — treat as string literal
        const val = node.quasis[0].value.cooked != null ? node.quasis[0].value.cooked : node.quasis[0].value.raw;
        const { line0, col0 } = offsetToLineCol(lineOffsets, node.start);
        const mapped = sm ? sm.lookup(line0, col0) : null;
        if (sm && (!mapped || !mapped.appFile)) return;
        const appFile = mapped ? mapped.appFile : '(no-map)';
        if (SKIP_SOURCE_PATTERNS.some((re) => re.test(appFile))) return;
        const ctx = isForbiddenAncestry(ancestors, node);
        if (ctx.forbidden) return;
        if (isLikelyNonUiLiteral(val, ctx.prop, ctx.role)) return;
        bStrings++;
        const entry = {
          bundle,
          domain: classifyDomain(bundle, appFile),
          file: appFile,
          origLine: mapped ? mapped.origLine + 1 : 0,
          role: ctx.role,
          prop: ctx.prop || null,
          prevLit: ctx.prevLit || null,
          nextLit: ctx.nextLit || null,
          src: val,
          isNoSubTemplate: true,
        };
        if (includeSnippets && mapped) {
          entry.snippet = sm.getSnippet(mapped.sourceIndex, mapped.origLine, 1);
        }
        strings.push(entry);
      }
    });

    stats[bundle] = {
      strings: bStrings,
      templates: bTemplates,
      skippedForbidden: bSkippedForbidden,
      skippedNonUi: bSkippedNonUi,
      skippedSource: bSkippedSource,
    };
  }

  return { strings, templates, stats };
}

// CLI entry
if (import.meta.url === `file:///${process.argv[1].replace(/\\/g, '/')}` || process.argv[1]?.endsWith('extract.mjs')) {
  const args = parseArgs(process.argv.slice(2));
  if (!args.app) {
    console.error('Usage: node extract.mjs --app <path-to-resources/app> [--out <dir>] [--no-snippets]');
    process.exit(1);
  }
  const pkg = JSON.parse(fs.readFileSync(path.join(args.app, 'package.json'), 'utf8'));
  const t0 = Date.now();
  const result = extractFromApp(args.app, { bundles: args.bundles, includeSnippets: args.includeSnippets });
  const elapsed = Date.now() - t0;

  const uniqueStr = new Set(result.strings.map((s) => s.src));
  const uniqueFileStr = new Set(result.strings.map((s) => `${s.file}\0${s.src}`));
  const uniqueTpl = new Set(result.templates.map((t) => `${t.file}\0${t.src}`));

  const byDomain = {};
  for (const s of result.strings) {
    if (!byDomain[s.domain]) byDomain[s.domain] = { occ: 0, unique: new Set() };
    byDomain[s.domain].occ++;
    byDomain[s.domain].unique.add(s.src);
  }

  console.log(`Extracted GitHub Desktop v${pkg.version} in ${elapsed} ms`);
  console.log('Bundle stats:', result.stats);
  console.log(`Total string occurrences: ${result.strings.length} | unique texts: ${uniqueStr.size} | unique (file,text): ${uniqueFileStr.size}`);
  console.log(`Total template occurrences: ${result.templates.length} | unique (file,tpl): ${uniqueTpl.size}`);
  console.log('By domain:');
  for (const [d, info] of Object.entries(byDomain).sort((a, b) => b[1].unique.size - a[1].unique.size)) {
    console.log(`  ${d.padEnd(30)} occ=${String(info.occ).padStart(4)}  unique=${info.unique.size}`);
  }

  if (args.out) {
    fs.mkdirSync(args.out, { recursive: true });
    // Group deduplicated entries by domain for clean human/agent translation
    const domains = new Map();
    for (const s of result.strings) {
      if (!domains.has(s.domain)) domains.set(s.domain, new Map());
      const dm = domains.get(s.domain);
      const k = `${s.file}\0${s.src}\0${s.prop || ''}\0${s.role}\0${s.prevLit || ''}\0${s.nextLit || ''}`;
      if (!dm.has(k)) {
        dm.set(k, { ...s, count: 1 });
      } else {
        dm.get(k).count++;
      }
    }
    for (const [d, dm] of domains.entries()) {
      const arr = Array.from(dm.values()).sort((a, b) => a.file.localeCompare(b.file) || a.origLine - b.origLine);
      fs.writeFileSync(path.join(args.out, `${d}.json`), JSON.stringify(arr, null, 2), 'utf8');
    }
    // Templates deduplicated by (file, src)
    const tm = new Map();
    for (const t of result.templates) {
      const k = `${t.file}\0${t.src}`;
      if (!tm.has(k)) tm.set(k, { ...t, count: 1 });
      else tm.get(k).count++;
    }
    const tplArr = Array.from(tm.values()).sort((a, b) => a.file.localeCompare(b.file) || a.origLine - b.origLine);
    fs.writeFileSync(path.join(args.out, 'templates.json'), JSON.stringify(tplArr, null, 2), 'utf8');
    fs.writeFileSync(
      path.join(args.out, '_summary.json'),
      JSON.stringify({ version: pkg.version, stats: result.stats, uniqueStrings: uniqueStr.size, uniqueTemplates: uniqueTpl.size }, null, 2),
      'utf8'
    );
    console.log(`Wrote domain shards to ${args.out}`);
  }
}
