using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GitHubDesktopZhCn.Core
{
    /// <summary>
    /// Zero-dependency RFC 8259 JSON parser and writer with no MaxJsonLength restriction.
    /// Produces Dictionary&lt;string, object&gt;, List&lt;object&gt;, string, double/long, bool, or null.
    /// </summary>
    public static class SimpleJson
    {
        public static object Parse(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            var p = new Parser(json);
            var value = p.ParseValue();
            p.SkipWhitespace();
            if (!p.IsEof)
                throw new FormatException("Unexpected trailing JSON character at position " + p.Position);
            return value;
        }

        public static Dictionary<string, object> ParseObject(string json)
        {
            var obj = Parse(json) as Dictionary<string, object>;
            if (obj == null) throw new FormatException("Expected top-level JSON object.");
            return obj;
        }

        public static string Stringify(object value, bool pretty = true)
        {
            var sb = new StringBuilder(256);
            WriteValue(sb, value, pretty, 0);
            return sb.ToString();
        }

        public static string EscapeString(string s)
        {
            var sb = new StringBuilder(s.Length + 8);
            AppendEscaped(sb, s);
            return sb.ToString();
        }

        private static void AppendEscaped(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }

        private static void WriteIndent(StringBuilder sb, int depth)
        {
            for (int i = 0; i < depth; i++) sb.Append("  ");
        }

        private static void WriteValue(StringBuilder sb, object value, bool pretty, int depth)
        {
            if (value == null)
            {
                sb.Append("null");
            }
            else if (value is string s)
            {
                AppendEscaped(sb, s);
            }
            else if (value is bool b)
            {
                sb.Append(b ? "true" : "false");
            }
            else if (value is int iv)
            {
                sb.Append(iv.ToString(CultureInfo.InvariantCulture));
            }
            else if (value is long lv)
            {
                sb.Append(lv.ToString(CultureInfo.InvariantCulture));
            }
            else if (value is double dv)
            {
                sb.Append(dv.ToString("R", CultureInfo.InvariantCulture));
            }
            else if (value is IDictionary<string, object> dict)
            {
                if (dict.Count == 0) { sb.Append("{}"); return; }
                sb.Append('{');
                bool first = true;
                foreach (var kv in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    if (pretty) { sb.Append('\n'); WriteIndent(sb, depth + 1); }
                    AppendEscaped(sb, kv.Key);
                    sb.Append(pretty ? ": " : ":");
                    WriteValue(sb, kv.Value, pretty, depth + 1);
                }
                if (pretty) { sb.Append('\n'); WriteIndent(sb, depth); }
                sb.Append('}');
            }
            else if (value is IDictionary<string, string> sdict)
            {
                if (sdict.Count == 0) { sb.Append("{}"); return; }
                sb.Append('{');
                bool first = true;
                foreach (var kv in sdict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    if (pretty) { sb.Append('\n'); WriteIndent(sb, depth + 1); }
                    AppendEscaped(sb, kv.Key);
                    sb.Append(pretty ? ": " : ":");
                    AppendEscaped(sb, kv.Value ?? string.Empty);
                }
                if (pretty) { sb.Append('\n'); WriteIndent(sb, depth); }
                sb.Append('}');
            }
            else if (value is System.Collections.IEnumerable list)
            {
                sb.Append('[');
                bool first = true;
                foreach (var item in list)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    if (pretty) { sb.Append('\n'); WriteIndent(sb, depth + 1); }
                    WriteValue(sb, item, pretty, depth + 1);
                }
                if (!first && pretty) { sb.Append('\n'); WriteIndent(sb, depth); }
                sb.Append(']');
            }
            else
            {
                AppendEscaped(sb, value.ToString());
            }
        }

        private sealed class Parser
        {
            private readonly string _s;
            private readonly int _len;
            private int _pos;

            public int Position => _pos;
            public bool IsEof => _pos >= _len;

            public Parser(string s)
            {
                _s = s;
                _len = s.Length;
                // Skip optional UTF-8 BOM
                if (_len > 0 && _s[0] == '\uFEFF') _pos = 1;
            }

            public void SkipWhitespace()
            {
                while (_pos < _len)
                {
                    char c = _s[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') _pos++;
                    else break;
                }
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _len) throw new FormatException("Unexpected end of JSON input.");
                char c = _s[_pos];
                switch (c)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return ParseString();
                    case 't': ExpectLiteral("true"); return true;
                    case 'f': ExpectLiteral("false"); return false;
                    case 'n': ExpectLiteral("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();
                        throw new FormatException($"Unexpected JSON character '{c}' at position {_pos}.");
                }
            }

            private void ExpectLiteral(string lit)
            {
                if (_pos + lit.Length > _len || string.CompareOrdinal(_s, _pos, lit, 0, lit.Length) != 0)
                    throw new FormatException($"Expected '{lit}' at position {_pos}.");
                _pos += lit.Length;
            }

            private Dictionary<string, object> ParseObject()
            {
                _pos++; // '{'
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWhitespace();
                if (_pos < _len && _s[_pos] == '}') { _pos++; return dict; }
                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _len || _s[_pos] != '"')
                        throw new FormatException($"Expected string key at position {_pos}.");
                    string key = ParseString();
                    SkipWhitespace();
                    if (_pos >= _len || _s[_pos] != ':')
                        throw new FormatException($"Expected ':' at position {_pos}.");
                    _pos++;
                    object val = ParseValue();
                    dict[key] = val;
                    SkipWhitespace();
                    if (_pos >= _len) throw new FormatException("Unterminated JSON object.");
                    char ch = _s[_pos++];
                    if (ch == '}') return dict;
                    if (ch != ',') throw new FormatException($"Expected ',' or '}}' at position {_pos - 1}.");
                }
            }

            private List<object> ParseArray()
            {
                _pos++; // '['
                var list = new List<object>();
                SkipWhitespace();
                if (_pos < _len && _s[_pos] == ']') { _pos++; return list; }
                while (true)
                {
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (_pos >= _len) throw new FormatException("Unterminated JSON array.");
                    char ch = _s[_pos++];
                    if (ch == ']') return list;
                    if (ch != ',') throw new FormatException($"Expected ',' or ']' at position {_pos - 1}.");
                }
            }

            private string ParseString()
            {
                _pos++; // opening '"'
                int start = _pos;
                // Fast path: no backslash escapes
                while (_pos < _len)
                {
                    char c = _s[_pos];
                    if (c == '"')
                    {
                        string fast = _s.Substring(start, _pos - start);
                        _pos++;
                        return fast;
                    }
                    if (c == '\\') break;
                    _pos++;
                }

                var sb = new StringBuilder(_pos - start + 32);
                sb.Append(_s, start, _pos - start);
                while (_pos < _len)
                {
                    char c = _s[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\')
                    {
                        if (_pos >= _len) throw new FormatException("Unterminated escape in JSON string.");
                        char esc = _s[_pos++];
                        switch (esc)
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
                                if (_pos + 4 > _len) throw new FormatException("Invalid \\u escape.");
                                int code = ParseHex4(_s, _pos);
                                _pos += 4;
                                sb.Append((char)code);
                                break;
                            default:
                                throw new FormatException($"Invalid JSON escape '\\{esc}' at position {_pos - 1}.");
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                throw new FormatException("Unterminated JSON string.");
            }

            private static int ParseHex4(string s, int offset)
            {
                int val = 0;
                for (int i = 0; i < 4; i++)
                {
                    char c = s[offset + i];
                    int d;
                    if (c >= '0' && c <= '9') d = c - '0';
                    else if (c >= 'a' && c <= 'f') d = c - 'a' + 10;
                    else if (c >= 'A' && c <= 'F') d = c - 'A' + 10;
                    else throw new FormatException($"Invalid hex digit '{c}' in \\u escape.");
                    val = (val << 4) | d;
                }
                return val;
            }

            private object ParseNumber()
            {
                int start = _pos;
                bool isFloat = false;
                if (_s[_pos] == '-') _pos++;
                while (_pos < _len && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                if (_pos < _len && _s[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    while (_pos < _len && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                }
                if (_pos < _len && (_s[_pos] == 'e' || _s[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _len && (_s[_pos] == '+' || _s[_pos] == '-')) _pos++;
                    while (_pos < _len && _s[_pos] >= '0' && _s[_pos] <= '9') _pos++;
                }
                string slice = _s.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(slice, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lv))
                    return lv;
                if (double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv))
                    return dv;
                throw new FormatException($"Invalid JSON number '{slice}' at position {start}.");
            }
        }

        // Helper accessors
        public static string GetString(Dictionary<string, object> d, string key, string def = null)
        {
            if (d != null && d.TryGetValue(key, out object v) && v is string s) return s;
            return def;
        }

        public static bool GetBool(Dictionary<string, object> d, string key, bool def = false)
        {
            if (d != null && d.TryGetValue(key, out object v) && v is bool b) return b;
            return def;
        }

        public static int GetInt(Dictionary<string, object> d, string key, int def = 0)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return def;
            if (v is long l) return (int)l;
            if (v is int i) return i;
            if (v is double db) return (int)db;
            return def;
        }

        public static List<object> GetArray(Dictionary<string, object> d, string key)
        {
            if (d != null && d.TryGetValue(key, out object v) && v is List<object> arr) return arr;
            return null;
        }

        public static Dictionary<string, object> GetObject(Dictionary<string, object> d, string key)
        {
            if (d != null && d.TryGetValue(key, out object v) && v is Dictionary<string, object> sub) return sub;
            return null;
        }
    }
}
