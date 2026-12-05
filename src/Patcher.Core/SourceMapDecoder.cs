using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GitHubDesktopZhCn.Core
{
    /// <summary>
    /// Fast, low-allocation SourceMap v3 VLQ decoder.
    /// Avoids loading huge `sourcesContent` into memory when mapping (line, col) -> normalized `app/src/` path!
    /// </summary>
    public sealed class SourceMapDecoder
    {
        private static readonly sbyte[] Base64Map = BuildBase64Map();

        private readonly string[] _normalizedSources;
        private readonly LineEntry[] _lines;

        private struct LineEntry
        {
            public int[] Cols;
            public int[] SrcIndices;
        }

        private SourceMapDecoder(string[] normalizedSources, LineEntry[] lines)
        {
            _normalizedSources = normalizedSources;
            _lines = lines;
        }

        public int SourceCount => _normalizedSources.Length;
        public int AppSourceCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _normalizedSources.Length; i++)
                    if (_normalizedSources[i] != null) c++;
                return c;
            }
        }

        public static string NormalizeAppSource(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            if (raw.IndexOf("node_modules", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            string s = raw.IndexOf('\\') >= 0 ? raw.Replace('\\', '/') : raw;
            const string marker = "app/src/";
            int idx = s.IndexOf(marker, StringComparison.Ordinal);
            if (idx < 0) return null;
            return s.Substring(idx + marker.Length);
        }

        public static SourceMapDecoder LoadFromFile(string mapPath)
        {
            string raw = File.ReadAllText(mapPath, Encoding.UTF8);
            return Parse(raw);
        }

        /// <summary>
        /// Streams only the top-level `"sources"` array and `"mappings"` string from a `.js.map` JSON,
        /// skipping the massive `"sourcesContent"` array (~10 MB in renderer.js.map) for speed & low RAM.
        /// </summary>
        public static SourceMapDecoder Parse(string json)
        {
            List<string> sources = null;
            string mappings = null;

            int len = json.Length;
            int pos = (len > 0 && json[0] == '\uFEFF') ? 1 : 0;
            SkipWs(json, ref pos);
            if (pos >= len || json[pos] != '{')
                throw new FormatException("Invalid SourceMap JSON.");
            pos++;

            while (pos < len)
            {
                SkipWs(json, ref pos);
                if (pos < len && json[pos] == '}') break;
                string key = ReadJsonString(json, ref pos);
                SkipWs(json, ref pos);
                if (pos >= len || json[pos] != ':')
                    throw new FormatException("Invalid SourceMap JSON property separator.");
                pos++;
                SkipWs(json, ref pos);

                if (key == "sources")
                {
                    sources = ReadStringArray(json, ref pos);
                }
                else if (key == "mappings")
                {
                    mappings = ReadJsonString(json, ref pos);
                }
                else
                {
                    SkipJsonValue(json, ref pos);
                }

                if (sources != null && mappings != null) break;

                SkipWs(json, ref pos);
                if (pos < len && json[pos] == ',') pos++;
            }

            if (sources == null) sources = new List<string>();
            if (mappings == null) mappings = string.Empty;

            var norm = new string[sources.Count];
            for (int i = 0; i < sources.Count; i++)
                norm[i] = NormalizeAppSource(sources[i]);

            var lines = DecodeMappings(mappings);
            return new SourceMapDecoder(norm, lines);
        }

        /// <summary>
        /// Returns normalized `app/src/...` relative path (e.g. `ui/toolbar/push-pull-button.tsx`),
        /// or null if the generated position maps to node_modules / runtime / unmapped.
        /// </summary>
        public string LookupAppSource(int line0, int col0)
        {
            if (line0 < 0 || line0 >= _lines.Length) return null;
            var cols = _lines[line0].Cols;
            if (cols == null || cols.Length == 0) return null;

            int lo = 0, hi = cols.Length - 1, ans = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (cols[mid] <= col0) { ans = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            if (ans < 0) return null;
            int si = _lines[line0].SrcIndices[ans];
            if (si < 0 || si >= _normalizedSources.Length) return null;
            return _normalizedSources[si];
        }

        private static LineEntry[] DecodeMappings(string mappings)
        {
            var result = new List<LineEntry>(8);
            var cols = new List<int>(1024);
            var srcs = new List<int>(1024);

            int n = mappings.Length;
            int pos = 0;
            int genCol = 0;
            int srcIdx = 0;
            int origLine = 0;
            int origCol = 0;

            while (pos < n)
            {
                char ch = mappings[pos];
                if (ch == ';')
                {
                    result.Add(new LineEntry { Cols = cols.ToArray(), SrcIndices = srcs.ToArray() });
                    cols.Clear();
                    srcs.Clear();
                    genCol = 0;
                    pos++;
                    continue;
                }
                if (ch == ',')
                {
                    pos++;
                    continue;
                }

                genCol += ReadVlq(mappings, ref pos);
                if (pos < n)
                {
                    char next = mappings[pos];
                    if (next != ',' && next != ';')
                    {
                        srcIdx += ReadVlq(mappings, ref pos);
                        origLine += ReadVlq(mappings, ref pos);
                        origCol += ReadVlq(mappings, ref pos);
                        if (pos < n && mappings[pos] != ',' && mappings[pos] != ';')
                        {
                            ReadVlq(mappings, ref pos); // nameIdx
                        }
                        cols.Add(genCol);
                        srcs.Add(srcIdx);
                    }
                }
            }
            result.Add(new LineEntry { Cols = cols.ToArray(), SrcIndices = srcs.ToArray() });
            return result.ToArray();
        }

        private static int ReadVlq(string s, ref int pos)
        {
            int res = 0;
            int shift = 0;
            int n = s.Length;
            while (pos < n)
            {
                char c = s[pos++];
                int b = c < 128 ? Base64Map[c] : -1;
                if (b < 0) throw new FormatException($"Invalid VLQ base64 char '{c}' at {pos - 1}.");
                res |= (b & 31) << shift;
                shift += 5;
                if ((b & 32) == 0) break;
            }
            return (res & 1) != 0 ? -(res >> 1) : (res >> 1);
        }

        private static sbyte[] BuildBase64Map()
        {
            var map = new sbyte[128];
            for (int i = 0; i < 128; i++) map[i] = -1;
            const string b64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
            for (int i = 0; i < b64.Length; i++) map[b64[i]] = (sbyte)i;
            return map;
        }

        private static void SkipWs(string s, ref int pos)
        {
            int n = s.Length;
            while (pos < n)
            {
                char c = s[pos];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') pos++;
                else break;
            }
        }

        private static List<string> ReadStringArray(string s, ref int pos)
        {
            if (s[pos] != '[') throw new FormatException("Expected '[' for sources.");
            pos++;
            var list = new List<string>(256);
            int n = s.Length;
            SkipWs(s, ref pos);
            if (pos < n && s[pos] == ']') { pos++; return list; }
            while (pos < n)
            {
                SkipWs(s, ref pos);
                if (s[pos] == '"') list.Add(ReadJsonString(s, ref pos));
                else { SkipJsonValue(s, ref pos); list.Add(null); }
                SkipWs(s, ref pos);
                if (pos < n && s[pos] == ']') { pos++; return list; }
                if (pos < n && s[pos] == ',') pos++;
                else throw new FormatException("Malformed sources array in SourceMap.");
            }
            return list;
        }

        private static string ReadJsonString(string s, ref int pos)
        {
            if (s[pos] != '"') throw new FormatException("Expected '\"' in SourceMap JSON.");
            pos++;
            int start = pos;
            int n = s.Length;
            while (pos < n)
            {
                char c = s[pos];
                if (c == '"')
                {
                    string res = s.Substring(start, pos - start);
                    pos++;
                    return res;
                }
                if (c == '\\') break;
                pos++;
            }
            var sb = new StringBuilder(pos - start + 32);
            sb.Append(s, start, pos - start);
            while (pos < n)
            {
                char c = s[pos++];
                if (c == '"') return sb.ToString();
                if (c == '\\' && pos < n)
                {
                    char e = s[pos++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (pos + 4 <= n)
                            {
                                sb.Append((char)Convert.ToInt32(s.Substring(pos, 4), 16));
                                pos += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            throw new FormatException("Unterminated JSON string in SourceMap.");
        }

        private static void SkipJsonValue(string s, ref int pos)
        {
            int n = s.Length;
            SkipWs(s, ref pos);
            if (pos >= n) return;
            char c = s[pos];
            if (c == '"')
            {
                SkipJsonString(s, ref pos);
            }
            else if (c == '[' || c == '{')
            {
                int depth = 1;
                pos++;
                while (pos < n && depth > 0)
                {
                    char ch = s[pos];
                    if (ch == '"') { SkipJsonString(s, ref pos); continue; }
                    if (ch == '[' || ch == '{') depth++;
                    else if (ch == ']' || ch == '}') depth--;
                    pos++;
                }
            }
            else
            {
                while (pos < n)
                {
                    char ch = s[pos];
                    if (ch == ',' || ch == '}' || ch == ']' || ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n') break;
                    pos++;
                }
            }
        }

        private static void SkipJsonString(string s, ref int pos)
        {
            int n = s.Length;
            pos++; // '"'
            while (pos < n)
            {
                char ch = s[pos++];
                if (ch == '\\') { pos++; continue; }
                if (ch == '"') return;
            }
        }

        public static int[] BuildLineOffsets(string code)
        {
            var list = new List<int>(8) { 0 };
            for (int i = 0; i < code.Length; i++)
                if (code[i] == '\n') list.Add(i + 1);
            return list.ToArray();
        }

        public static void OffsetToLineCol(int[] lineOffsets, int offset, out int line0, out int col0)
        {
            int lo = 0, hi = lineOffsets.Length - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (lineOffsets[mid] <= offset) lo = mid + 1;
                else hi = mid - 1;
            }
            line0 = hi < 0 ? 0 : hi;
            col0 = offset - lineOffsets[line0];
        }
    }
}
