// Base64 VLQ SourceMap decoder + original TS/TSX context helper
const B64 = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/';
const B64_MAP = new Int8Array(128).fill(-1);
for (let i = 0; i < B64.length; i++) B64_MAP[B64.charCodeAt(i)] = i;

export function normalizeAppSource(raw) {
  if (!raw) return null;
  if (raw.includes('node_modules')) return null;
  const normalized = raw.replace(/\\/g, '/');
  const idx = normalized.indexOf('app/src/');
  if (idx < 0) return null;
  return normalized.slice(idx + 'app/src/'.length);
}

export class SourceMapIndex {
  constructor(mapJson) {
    this.sources = mapJson.sources || [];
    this.sourcesContent = mapJson.sourcesContent || [];
    this.normSources = this.sources.map(normalizeAppSource);
    this.lines = [];
    this._decode(mapJson.mappings || '');
  }

  _decode(mappings) {
    const n = mappings.length;
    let pos = 0;
    let srcIdx = 0;
    let origLine = 0;
    let origCol = 0;
    let curCols = [];
    let curSrcs = [];
    let curOrigLines = [];
    let curOrigCols = [];
    let genCol = 0;

    const readVLQ = () => {
      let res = 0;
      let shift = 0;
      let b;
      do {
        b = B64_MAP[mappings.charCodeAt(pos++)];
        res |= (b & 31) << shift;
        shift += 5;
      } while (b & 32);
      return (res & 1) ? -(res >> 1) : (res >> 1);
    };

    while (pos < n) {
      const ch = mappings.charCodeAt(pos);
      if (ch === 59) { // ';'
        this.lines.push({ cols: curCols, srcs: curSrcs, origLines: curOrigLines, origCols: curOrigCols });
        curCols = [];
        curSrcs = [];
        curOrigLines = [];
        curOrigCols = [];
        genCol = 0;
        pos++;
        continue;
      }
      if (ch === 44) { // ','
        pos++;
        continue;
      }
      genCol += readVLQ();
      if (pos < n) {
        const next = mappings.charCodeAt(pos);
        if (next !== 44 && next !== 59) {
          srcIdx += readVLQ();
          origLine += readVLQ();
          origCol += readVLQ();
          if (pos < n) {
            const next2 = mappings.charCodeAt(pos);
            if (next2 !== 44 && next2 !== 59) {
              readVLQ(); // nameIdx
            }
          }
          curCols.push(genCol);
          curSrcs.push(srcIdx);
          curOrigLines.push(origLine);
          curOrigCols.push(origCol);
        }
      }
    }
    this.lines.push({ cols: curCols, srcs: curSrcs, origLines: curOrigLines, origCols: curOrigCols });
  }

  // line0: 0-based line, col0: 0-based column
  lookup(line0, col0) {
    const line = this.lines[line0];
    if (!line || line.cols.length === 0) return null;
    const cols = line.cols;
    let lo = 0;
    let hi = cols.length - 1;
    let ans = -1;
    while (lo <= hi) {
      const mid = (lo + hi) >> 1;
      if (cols[mid] <= col0) {
        ans = mid;
        lo = mid + 1;
      } else {
        hi = mid - 1;
      }
    }
    if (ans < 0) return null;
    const si = line.srcs[ans];
    return {
      sourceIndex: si,
      rawSource: this.sources[si] || null,
      appFile: this.normSources[si] || null,
      origLine: line.origLines[ans],
      origCol: line.origCols[ans],
    };
  }

  getSnippet(sourceIndex, origLine0, radius = 2) {
    const content = this.sourcesContent[sourceIndex];
    if (!content) return '';
    if (!this._splitCache) this._splitCache = new Map();
    let arr = this._splitCache.get(sourceIndex);
    if (!arr) {
      arr = content.split(/\r?\n/);
      this._splitCache.set(sourceIndex, arr);
    }
    const start = Math.max(0, origLine0 - radius);
    const end = Math.min(arr.length - 1, origLine0 + radius);
    const out = [];
    for (let i = start; i <= end; i++) {
      const mark = i === origLine0 ? '>' : ' ';
      out.push(`${mark}${i + 1}: ${arr[i].slice(0, 180)}`);
    }
    return out.join('\n');
  }
}

export function buildLineOffsets(code) {
  const offsets = [0];
  for (let i = 0; i < code.length; i++) {
    if (code.charCodeAt(i) === 10) offsets.push(i + 1);
  }
  return offsets;
}

export function offsetToLineCol(offsets, pos) {
  let lo = 0;
  let hi = offsets.length - 1;
  while (lo <= hi) {
    const mid = (lo + hi) >> 1;
    if (offsets[mid] <= pos) lo = mid + 1;
    else hi = mid - 1;
  }
  const line0 = Math.max(0, hi);
  return { line0, col0: pos - offsets[line0] };
}
