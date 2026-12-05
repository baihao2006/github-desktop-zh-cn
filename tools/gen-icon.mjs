#!/usr/bin/env node
/**
 * Generates a crisp multi-resolution Windows .ico (16, 32, 48, 256 PNG-in-ICO)
 * depicting a GitHub-inspired rounded dark/green badge with clean Chinese "汉" / branch mark.
 * Pure Node.js (uses built-in zlib), zero external dependencies.
 */
import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';

const CRC_TABLE = new Uint32Array(256);
for (let i = 0; i < 256; i++) {
  let c = i;
  for (let k = 0; k < 8; k++) c = (c & 1) ? (0xedb88320 ^ (c >>> 1)) : (c >>> 1);
  CRC_TABLE[i] = c >>> 0;
}
function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i++) c = CRC_TABLE[(c ^ buf[i]) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}
function pngChunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length, 0);
  const t = Buffer.from(type, 'ascii');
  const body = Buffer.concat([t, data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(body), 0);
  return Buffer.concat([len, body, crc]);
}
function encodePng(width, height, rgba) {
  const raw = Buffer.alloc(height * (1 + width * 4));
  for (let y = 0; y < height; y++) {
    const rowStart = y * (1 + width * 4);
    raw[rowStart] = 0; // filter none
    rgba.copy(raw, rowStart + 1, y * width * 4, (y + 1) * width * 4);
  }
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8; // bit depth
  ihdr[9] = 6; // RGBA
  ihdr[10] = 0;
  ihdr[11] = 0;
  ihdr[12] = 0;
  const sig = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);
  return Buffer.concat([
    sig,
    pngChunk('IHDR', ihdr),
    pngChunk('IDAT', zlib.deflateSync(raw, { level: 9 })),
    pngChunk('IEND', Buffer.alloc(0)),
  ]);
}

function clamp(v, lo, hi) { return v < lo ? lo : (v > hi ? hi : v); }
function smoothstep(e0, e1, x) {
  const t = clamp((x - e0) / (e1 - e0), 0, 1);
  return t * t * (3 - 2 * t);
}
function sdRoundedBox(px, py, bx, by, r) {
  const qx = Math.abs(px) - bx + r;
  const qy = Math.abs(py) - by + r;
  return Math.hypot(Math.max(qx, 0), Math.max(qy, 0)) + Math.min(Math.max(qx, qy), 0) - r;
}
function sdSegment(px, py, ax, ay, bx, by) {
  const pax = px - ax, pay = py - ay;
  const bax = bx - ax, bay = by - ay;
  const h = clamp((pax * bax + pay * bay) / (bax * bax + bay * bay), 0, 1);
  return Math.hypot(pax - bax * h, pay - bay * h);
}

function renderIcon(size) {
  const rgba = Buffer.alloc(size * size * 4);
  const aa = 1.6 / size;

  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      // Normalized [-1, 1]
      const u = ((x + 0.5) / size) * 2 - 1;
      const v = ((y + 0.5) / size) * 2 - 1;

      // Outer rounded purple-slate GitHub Desktop inspired squircle
      const dBox = sdRoundedBox(u, v, 0.90, 0.90, 0.42);
      const alpha = 1 - smoothstep(-aa, aa, dBox);
      if (alpha <= 0.001) continue;

      // Subtle diagonal gradient (#24292F -> #5E35B1 -> #6F42C1)
      const g = clamp((u * 0.35 + v * 0.65 + 1) * 0.5, 0, 1);
      let r = 38 + (111 - 38) * g;
      let gr = 32 + (66 - 32) * g;
      let b = 68 + (193 - 68) * g;

      // Subtle inner highlight border
      const dInner = Math.abs(dBox + 0.035);
      const borderA = (1 - smoothstep(0, 0.025 + aa, dInner)) * 0.28;
      r = r * (1 - borderA) + 255 * borderA;
      gr = gr * (1 - borderA) + 255 * borderA;
      b = b * (1 - borderA) + 255 * borderA;

      // Clean white Git branch glyph on the left/center
      const stem = sdSegment(u, v, -0.34, -0.44, -0.34, 0.44) - 0.075;
      const branch = sdSegment(u, v, -0.34, 0.14, 0.20, -0.26) - 0.070;
      const n1 = Math.hypot(u + 0.34, v + 0.44) - 0.145;
      const n2 = Math.hypot(u + 0.34, v - 0.44) - 0.145;
      const n3 = Math.hypot(u - 0.20, v + 0.26) - 0.145;
      const dGlyph = Math.min(stem, branch, n1, n2, n3);
      const glyphA = 1 - smoothstep(-aa, aa, dGlyph);

      // Punch subtle inner holes on nodes
      const h1 = Math.hypot(u + 0.34, v + 0.44) - 0.062;
      const h2 = Math.hypot(u + 0.34, v - 0.44) - 0.062;
      const h3 = Math.hypot(u - 0.20, v + 0.26) - 0.062;
      const holeA = 1 - smoothstep(-aa, aa, Math.min(h1, h2, h3));
      const finalGlyph = clamp(glyphA * (1 - holeA * 0.88), 0, 1);

      r = r * (1 - finalGlyph) + 248 * finalGlyph;
      gr = gr * (1 - finalGlyph) + 250 * finalGlyph;
      b = b * (1 - finalGlyph) + 252 * finalGlyph;

      // Emerald green "中" badge circle in bottom-right (#238636 -> #2EA043)
      const cx = 0.36, cy = 0.36, cr = 0.40;
      const dBadge = Math.hypot(u - cx, v - cy) - cr;
      const dBadgeRing = Math.hypot(u - cx, v - cy) - (cr + 0.06);
      const ringA = 1 - smoothstep(-aa, aa, dBadgeRing);
      if (ringA > 0) {
        r = r * (1 - ringA * 0.55) + 22 * (ringA * 0.55);
        gr = gr * (1 - ringA * 0.55) + 20 * (ringA * 0.55);
        b = b * (1 - ringA * 0.55) + 42 * (ringA * 0.55);
      }
      const badgeA = 1 - smoothstep(-aa, aa, dBadge);
      if (badgeA > 0) {
        const bg = clamp(((v - cy) / cr + 1) * 0.5, 0, 1);
        const br = 46 - 14 * bg;
        const bgr = 160 - 26 * bg;
        const bb = 67 - 13 * bg;
        r = r * (1 - badgeA) + br * badgeA;
        gr = gr * (1 - badgeA) + bgr * badgeA;
        b = b * (1 - badgeA) + bb * badgeA;

        // Crisp geometric "中" inside the green badge!
        const lx = u - cx, ly = v - cy;
        const sw = 0.044;
        const barVert = sdSegment(lx, ly, 0, -0.23, 0, 0.24) - sw;
        const barTop = sdSegment(lx, ly, -0.19, -0.10, 0.19, -0.10) - sw;
        const barBot = sdSegment(lx, ly, -0.19, 0.08, 0.19, 0.08) - sw;
        const barL = sdSegment(lx, ly, -0.19, -0.10, -0.19, 0.08) - sw;
        const barR = sdSegment(lx, ly, 0.19, -0.10, 0.19, 0.08) - sw;
        const dZh = Math.min(barVert, barTop, barBot, barL, barR);
        const zhA = (1 - smoothstep(-aa, aa, dZh)) * badgeA;
        r = r * (1 - zhA) + 255 * zhA;
        gr = gr * (1 - zhA) + 255 * zhA;
        b = b * (1 - zhA) + 255 * zhA;
      }

      const off = (y * size + x) * 4;
      rgba[off] = clamp(Math.round(r), 0, 255);
      rgba[off + 1] = clamp(Math.round(gr), 0, 255);
      rgba[off + 2] = clamp(Math.round(b), 0, 255);
      rgba[off + 3] = clamp(Math.round(alpha * 255), 0, 255);
    }
  }
  return encodePng(size, size, rgba);
}

function buildIco(sizes) {
  const pngs = sizes.map((s) => ({ size: s, data: renderIcon(s) }));
  const header = Buffer.alloc(6);
  header.writeUInt16LE(0, 0); // reserved
  header.writeUInt16LE(1, 2); // type ICO
  header.writeUInt16LE(pngs.length, 4);

  const dirEntries = [];
  let offset = 6 + pngs.length * 16;
  for (const p of pngs) {
    const entry = Buffer.alloc(16);
    entry[0] = p.size >= 256 ? 0 : p.size;
    entry[1] = p.size >= 256 ? 0 : p.size;
    entry[2] = 0;
    entry[3] = 0;
    entry.writeUInt16LE(1, 4); // planes
    entry.writeUInt16LE(32, 6); // bpp
    entry.writeUInt32LE(p.data.length, 8);
    entry.writeUInt32LE(offset, 12);
    dirEntries.push(entry);
    offset += p.data.length;
  }
  return Buffer.concat([header, ...dirEntries, ...pngs.map((p) => p.data)]);
}

const outPath = process.argv[2] || path.resolve('src/Patcher.App/Assets/app.ico');
fs.mkdirSync(path.dirname(outPath), { recursive: true });
const ico = buildIco([16, 24, 32, 48, 64, 256]);
fs.writeFileSync(outPath, ico);
console.log(`Generated ${outPath} (${ico.length} bytes)`);
