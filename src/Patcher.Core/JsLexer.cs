using System;
using System.Collections.Generic;
using System.Text;

namespace GitHubDesktopZhCn.Core
{
    public enum JsTokenKind
    {
        Identifier,
        Keyword,
        Number,
        String,
        TemplateHead,     // `text${
        TemplateMiddle,   // }text${
        TemplateTail,     // }text`
        NoSubTemplate,    // `text`
        RegExp,
        Punctuator,
    }

    public struct JsToken
    {
        public JsTokenKind Kind;
        public int Start;
        public int End;
        public string Raw;       // set for Identifiers/Keywords/Punctuators (or short tokens)
        public string Value;     // decoded string/quasi value for String & Template*
        public char Quote;       // '"' or '\'' or '`'
        public int MatchingIdx;  // optional link for Template / parens
    }

    /// <summary>
    /// Spec-aware ECMAScript lexer tailored for minified webpack JS bundles.
    /// Correctly distinguishes RegExp literals from division operators (including `if (...) /re/`,
    /// character classes `[...]` containing `/`, and regexes containing quotes like `/['"]/`),
    /// and properly tracks nested template literals (`a${`b${c}`}d`) with brace depth stacks!
    /// </summary>
    public sealed class JsLexer
    {
        private static readonly HashSet<string> KeywordsAllowingRegex = new HashSet<string>(StringComparer.Ordinal)
        {
            "return", "case", "throw", "in", "of", "typeof", "void", "delete",
            "new", "instanceof", "yield", "await", "else", "do", "export", "default",
        };

        private static readonly HashSet<string> ParenKeywordsAllowingRegexAfterClose = new HashSet<string>(StringComparer.Ordinal)
        {
            "if", "while", "for", "with",
        };

        private static readonly HashSet<string> PunctuatorsBlockingRegex = new HashSet<string>(StringComparer.Ordinal)
        {
            ")", "]", "++", "--",
        };

        public static List<JsToken> Tokenize(string code)
        {
            var tokens = new List<JsToken>(Math.Max(64, code.Length / 10));
            int n = code.Length;
            int pos = 0;

            // Skip optional hashbang on line 0
            if (n >= 2 && code[0] == '#' && code[1] == '!')
            {
                while (pos < n && code[pos] != '\n') pos++;
            }

            // Track nested template literal brace depths: each entry is the brace depth at `${`
            var templateBraceStack = new Stack<int>();
            int braceDepth = 0;

            // Track whether closing `)` belongs to `if(...)` / `while(...)` / `for(...)` / `with(...)`
            var parenStack = new Stack<bool>();
            // Track whether closing `}` ends a block vs expression object literal (approximate, safe for webpack)
            var braceExprStack = new Stack<bool>();

            bool regexAllowed = true;

            while (pos < n)
            {
                char c = code[pos];

                // Whitespace
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f' || c == '\v' || c == '\u00A0' || c == '\uFEFF' || c == '\u2028' || c == '\u2029')
                {
                    pos++;
                    continue;
                }

                // Line comment
                if (c == '/' && pos + 1 < n && code[pos + 1] == '/')
                {
                    pos += 2;
                    while (pos < n && code[pos] != '\n' && code[pos] != '\r' && code[pos] != '\u2028' && code[pos] != '\u2029')
                        pos++;
                    continue;
                }

                // Block comment
                if (c == '/' && pos + 1 < n && code[pos + 1] == '*')
                {
                    pos += 2;
                    while (pos + 1 < n && !(code[pos] == '*' && code[pos + 1] == '/'))
                        pos++;
                    pos = Math.Min(n, pos + 2);
                    continue;
                }

                // String literal
                if (c == '"' || c == '\'')
                {
                    int start = pos;
                    string decoded = ReadStringLiteral(code, ref pos, c);
                    tokens.Add(new JsToken
                    {
                        Kind = JsTokenKind.String,
                        Start = start,
                        End = pos,
                        Value = decoded,
                        Quote = c,
                        MatchingIdx = -1,
                    });
                    regexAllowed = false;
                    continue;
                }

                // Template literal start
                if (c == '`')
                {
                    int start = pos;
                    pos++; // skip '`'
                    bool hasExpr;
                    string decoded = ReadTemplateQuasi(code, ref pos, out hasExpr);
                    if (hasExpr)
                    {
                        tokens.Add(new JsToken
                        {
                            Kind = JsTokenKind.TemplateHead,
                            Start = start,
                            End = pos, // includes `${`
                            Value = decoded,
                            Quote = '`',
                            MatchingIdx = -1,
                        });
                        braceDepth++;
                        templateBraceStack.Push(braceDepth);
                        regexAllowed = true;
                    }
                    else
                    {
                        tokens.Add(new JsToken
                        {
                            Kind = JsTokenKind.NoSubTemplate,
                            Start = start,
                            End = pos, // includes closing '`'
                            Value = decoded,
                            Quote = '`',
                            MatchingIdx = -1,
                        });
                        regexAllowed = false;
                    }
                    continue;
                }

                // Closing brace: check if closing a template expression `${ ... }`
                if (c == '}')
                {
                    if (templateBraceStack.Count > 0 && templateBraceStack.Peek() == braceDepth)
                    {
                        templateBraceStack.Pop();
                        braceDepth--;
                        int start = pos;
                        pos++; // skip '}'
                        bool hasExpr;
                        string decoded = ReadTemplateQuasi(code, ref pos, out hasExpr);
                        if (hasExpr)
                        {
                            tokens.Add(new JsToken
                            {
                                Kind = JsTokenKind.TemplateMiddle,
                                Start = start,
                                End = pos, // includes `${`
                                Value = decoded,
                                Quote = '`',
                                MatchingIdx = -1,
                            });
                            braceDepth++;
                            templateBraceStack.Push(braceDepth);
                            regexAllowed = true;
                        }
                        else
                        {
                            tokens.Add(new JsToken
                            {
                                Kind = JsTokenKind.TemplateTail,
                                Start = start,
                                End = pos, // includes closing '`'
                                Value = decoded,
                                Quote = '`',
                                MatchingIdx = -1,
                            });
                            regexAllowed = false;
                        }
                        continue;
                    }

                    int bStart = pos++;
                    braceDepth = Math.Max(0, braceDepth - 1);
                    bool wasExprBrace = braceExprStack.Count > 0 && braceExprStack.Pop();
                    tokens.Add(new JsToken
                    {
                        Kind = JsTokenKind.Punctuator,
                        Start = bStart,
                        End = pos,
                        Raw = "}",
                        MatchingIdx = -1,
                    });
                    // After object literal expression `}`, `/` is division; after statement block `}`, `/` starts regex
                    regexAllowed = !wasExprBrace;
                    continue;
                }

                if (c == '{')
                {
                    int bStart = pos++;
                    braceDepth++;
                    // Heuristic: `{` opens an object literal if preceded by expression-expecting operator/punctuator or return/yield/await
                    bool isExpr = IsObjectLiteralStart(tokens);
                    braceExprStack.Push(isExpr);
                    tokens.Add(new JsToken
                    {
                        Kind = JsTokenKind.Punctuator,
                        Start = bStart,
                        End = pos,
                        Raw = "{",
                        MatchingIdx = -1,
                    });
                    regexAllowed = true;
                    continue;
                }

                if (c == '(')
                {
                    bool isCondKeyword = false;
                    if (tokens.Count > 0)
                    {
                        var prev = tokens[tokens.Count - 1];
                        if ((prev.Kind == JsTokenKind.Identifier || prev.Kind == JsTokenKind.Keyword)
                            && ParenKeywordsAllowingRegexAfterClose.Contains(prev.Raw))
                        {
                            // Ensure it's not a property access like `obj.if(`
                            bool isProp = tokens.Count >= 2 && tokens[tokens.Count - 2].Raw == ".";
                            isCondKeyword = !isProp;
                        }
                    }
                    parenStack.Push(isCondKeyword);
                    tokens.Add(new JsToken
                    {
                        Kind = JsTokenKind.Punctuator,
                        Start = pos,
                        End = pos + 1,
                        Raw = "(",
                        MatchingIdx = -1,
                    });
                    pos++;
                    regexAllowed = true;
                    continue;
                }

                if (c == ')')
                {
                    bool allowAfter = parenStack.Count > 0 && parenStack.Pop();
                    tokens.Add(new JsToken
                    {
                        Kind = JsTokenKind.Punctuator,
                        Start = pos,
                        End = pos + 1,
                        Raw = ")",
                        MatchingIdx = -1,
                    });
                    pos++;
                    regexAllowed = allowAfter;
                    continue;
                }

                // RegExp literal vs `/` or `/=`
                if (c == '/' && regexAllowed)
                {
                    int rStart = pos;
                    if (TryReadRegExp(code, ref pos))
                    {
                        tokens.Add(new JsToken
                        {
                            Kind = JsTokenKind.RegExp,
                            Start = rStart,
                            End = pos,
                            MatchingIdx = -1,
                        });
                        regexAllowed = false;
                        continue;
                    }
                    pos = rStart;
                }

                // Number literal (including `.5`, `0xFF`, `1_000`, `1n`, `1e-5`)
                if ((c >= '0' && c <= '9') || (c == '.' && pos + 1 < n && code[pos + 1] >= '0' && code[pos + 1] <= '9'))
                {
                    int start = pos;
                    ReadNumber(code, ref pos);
                    tokens.Add(new JsToken
                    {
                        Kind = JsTokenKind.Number,
                        Start = start,
                        End = pos,
                        MatchingIdx = -1,
                    });
                    regexAllowed = false;
                    continue;
                }

                // Identifier / Keyword / Private field `#id`
                if (IsIdentStart(c) || (c == '#' && pos + 1 < n && IsIdentStart(code[pos + 1])))
                {
                    int start = pos;
                    if (c == '#') pos++;
                    while (pos < n)
                    {
                        char ch = code[pos];
                        if (IsIdentPart(ch)) pos++;
                        else if (ch == '\\' && pos + 1 < n && code[pos + 1] == 'u')
                        {
                            pos += 2;
                            if (pos < n && code[pos] == '{')
                            {
                                while (pos < n && code[pos] != '}') pos++;
                                if (pos < n) pos++;
                            }
                            else
                            {
                                pos = Math.Min(n, pos + 4);
                            }
                        }
                        else break;
                    }
                    string word = code.Substring(start, pos - start);
                    bool afterDot = tokens.Count > 0 && tokens[tokens.Count - 1].Raw == ".";
                    bool isKwAllowRegex = !afterDot && KeywordsAllowingRegex.Contains(word);
                    tokens.Add(new JsToken
                    {
                        Kind = isKwAllowRegex ? JsTokenKind.Keyword : JsTokenKind.Identifier,
                        Start = start,
                        End = pos,
                        Raw = word,
                        MatchingIdx = -1,
                    });
                    regexAllowed = isKwAllowRegex;
                    continue;
                }

                // Punctuators (multi-char)
                int pStart = pos;
                string punct = ReadPunctuator(code, ref pos);
                tokens.Add(new JsToken
                {
                    Kind = JsTokenKind.Punctuator,
                    Start = pStart,
                    End = pos,
                    Raw = punct,
                    MatchingIdx = -1,
                });
                regexAllowed = !PunctuatorsBlockingRegex.Contains(punct);
            }

            return tokens;
        }

        private static bool IsObjectLiteralStart(List<JsToken> tokens)
        {
            if (tokens.Count == 0) return false;
            var prev = tokens[tokens.Count - 1];
            if (prev.Kind == JsTokenKind.Keyword)
            {
                return prev.Raw == "return" || prev.Raw == "throw" || prev.Raw == "yield"
                    || prev.Raw == "await" || prev.Raw == "in" || prev.Raw == "of"
                    || prev.Raw == "typeof" || prev.Raw == "void" || prev.Raw == "delete"
                    || prev.Raw == "case" || prev.Raw == "default";
            }
            if (prev.Kind == JsTokenKind.Punctuator)
            {
                string r = prev.Raw;
                return r == "(" || r == "[" || r == "," || r == ":" || r == "?"
                    || r == "=" || r == "&&" || r == "||" || r == "??"
                    || r == "==" || r == "!=" || r == "===" || r == "!=="
                    || r == "+" || r == "-" || r == "!" || r == "~" || r == "...";
            }
            return prev.Kind == JsTokenKind.TemplateHead || prev.Kind == JsTokenKind.TemplateMiddle;
        }

        private static bool TryReadRegExp(string code, ref int pos)
        {
            int n = code.Length;
            pos++; // skip opening '/'
            if (pos >= n || code[pos] == '/' || code[pos] == '*') return false;
            bool inClass = false;
            while (pos < n)
            {
                char c = code[pos++];
                if (c == '\\')
                {
                    if (pos >= n || code[pos] == '\n' || code[pos] == '\r') return false;
                    pos++;
                    continue;
                }
                if (c == '\n' || c == '\r' || c == '\u2028' || c == '\u2029') return false;
                if (c == '[') { inClass = true; continue; }
                if (c == ']' && inClass) { inClass = false; continue; }
                if (c == '/' && !inClass)
                {
                    // Flags
                    while (pos < n && IsIdentPart(code[pos])) pos++;
                    return true;
                }
            }
            return false;
        }

        private static string ReadStringLiteral(string code, ref int pos, char quote)
        {
            int n = code.Length;
            pos++; // skip opening quote
            int start = pos;
            while (pos < n)
            {
                char c = code[pos];
                if (c == quote)
                {
                    string fast = code.Substring(start, pos - start);
                    pos++;
                    return fast;
                }
                if (c == '\\') break;
                pos++;
            }
            var sb = new StringBuilder(pos - start + 32);
            sb.Append(code, start, pos - start);
            while (pos < n)
            {
                char c = code[pos++];
                if (c == quote) return sb.ToString();
                if (c == '\\' && pos < n)
                {
                    ReadEscapeSequence(code, ref pos, sb);
                }
                else
                {
                    sb.Append(c);
                }
            }
            throw new FormatException("Unterminated JS string literal at offset " + start);
        }

        private static string ReadTemplateQuasi(string code, ref int pos, out bool hasExpr)
        {
            int n = code.Length;
            int start = pos;
            var sb = new StringBuilder(32);
            while (pos < n)
            {
                char c = code[pos];
                if (c == '`')
                {
                    pos++;
                    hasExpr = false;
                    return sb.ToString();
                }
                if (c == '$' && pos + 1 < n && code[pos + 1] == '{')
                {
                    pos += 2;
                    hasExpr = true;
                    return sb.ToString();
                }
                if (c == '\\' && pos + 1 < n)
                {
                    pos++;
                    ReadEscapeSequence(code, ref pos, sb);
                    continue;
                }
                if (c == '\r')
                {
                    pos++;
                    if (pos < n && code[pos] == '\n') pos++;
                    sb.Append('\n');
                    continue;
                }
                sb.Append(c);
                pos++;
            }
            throw new FormatException("Unterminated JS template literal at offset " + start);
        }

        private static void ReadEscapeSequence(string code, ref int pos, StringBuilder sb)
        {
            int n = code.Length;
            char e = code[pos++];
            switch (e)
            {
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'v': sb.Append('\v'); break;
                case '\\': sb.Append('\\'); break;
                case '\'': sb.Append('\''); break;
                case '"': sb.Append('"'); break;
                case '`': sb.Append('`'); break;
                case '$': sb.Append('$'); break;
                case '\r':
                    if (pos < n && code[pos] == '\n') pos++; // line continuation
                    break;
                case '\n':
                case '\u2028':
                case '\u2029':
                    break; // line continuation
                case 'x':
                    if (pos + 2 <= n && TryParseHex(code, pos, 2, out int hx))
                    {
                        sb.Append((char)hx);
                        pos += 2;
                    }
                    else sb.Append('x');
                    break;
                case 'u':
                    if (pos < n && code[pos] == '{')
                    {
                        int close = code.IndexOf('}', pos + 1);
                        if (close > pos + 1 && TryParseHex(code, pos + 1, close - pos - 1, out int cp))
                        {
                            sb.Append(char.ConvertFromUtf32(cp));
                            pos = close + 1;
                        }
                    }
                    else if (pos + 4 <= n && TryParseHex(code, pos, 4, out int u4))
                    {
                        sb.Append((char)u4);
                        pos += 4;
                    }
                    else sb.Append('u');
                    break;
                case '0':
                    if (pos < n && code[pos] >= '0' && code[pos] <= '7')
                    {
                        int oct = 0;
                        int count = 0;
                        while (pos < n && count < 2 && code[pos] >= '0' && code[pos] <= '7')
                        {
                            oct = oct * 8 + (code[pos++] - '0');
                            count++;
                        }
                        sb.Append((char)oct);
                    }
                    else sb.Append('\0');
                    break;
                default:
                    if (e >= '1' && e <= '7')
                    {
                        int oct = e - '0';
                        int count = 1;
                        while (pos < n && count < 3 && code[pos] >= '0' && code[pos] <= '7')
                        {
                            int next = oct * 8 + (code[pos] - '0');
                            if (next > 255) break;
                            oct = next;
                            pos++;
                            count++;
                        }
                        sb.Append((char)oct);
                    }
                    else
                    {
                        sb.Append(e);
                    }
                    break;
            }
        }

        private static bool TryParseHex(string s, int offset, int count, out int value)
        {
            value = 0;
            for (int i = 0; i < count; i++)
            {
                char c = s[offset + i];
                int d;
                if (c >= '0' && c <= '9') d = c - '0';
                else if (c >= 'a' && c <= 'f') d = c - 'a' + 10;
                else if (c >= 'A' && c <= 'F') d = c - 'A' + 10;
                else return false;
                value = (value << 4) | d;
            }
            return true;
        }

        private static void ReadNumber(string code, ref int pos)
        {
            int n = code.Length;
            if (code[pos] == '0' && pos + 1 < n)
            {
                char p = code[pos + 1];
                if (p == 'x' || p == 'X' || p == 'b' || p == 'B' || p == 'o' || p == 'O')
                {
                    pos += 2;
                    while (pos < n && (IsHexOrUnderscore(code[pos]))) pos++;
                    if (pos < n && code[pos] == 'n') pos++;
                    return;
                }
            }
            while (pos < n && ((code[pos] >= '0' && code[pos] <= '9') || code[pos] == '_')) pos++;
            if (pos < n && code[pos] == '.')
            {
                pos++;
                while (pos < n && ((code[pos] >= '0' && code[pos] <= '9') || code[pos] == '_')) pos++;
            }
            if (pos < n && (code[pos] == 'e' || code[pos] == 'E'))
            {
                pos++;
                if (pos < n && (code[pos] == '+' || code[pos] == '-')) pos++;
                while (pos < n && ((code[pos] >= '0' && code[pos] <= '9') || code[pos] == '_')) pos++;
            }
            if (pos < n && code[pos] == 'n') pos++;
        }

        private static bool IsHexOrUnderscore(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F') || c == '_';
        }

        private static bool IsIdentStart(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_' || c == '$' || (c >= 0x80 && char.IsLetter(c));
        }

        private static bool IsIdentPart(char c)
        {
            return IsIdentStart(c) || (c >= '0' && c <= '9') || c == '\u200C' || c == '\u200D';
        }

        private static string ReadPunctuator(string code, ref int pos)
        {
            int n = code.Length;
            char c = code[pos];
            char c1 = pos + 1 < n ? code[pos + 1] : '\0';
            char c2 = pos + 2 < n ? code[pos + 2] : '\0';
            char c3 = pos + 3 < n ? code[pos + 3] : '\0';

            // 4-char
            if (c == '>' && c1 == '>' && c2 == '>' && c3 == '=') { pos += 4; return ">>>="; }
            // 3-char
            if ((c == '=' && c1 == '=' && c2 == '=')
                || (c == '!' && c1 == '=' && c2 == '=')
                || (c == '>' && c1 == '>' && c2 == '>')
                || (c == '<' && c1 == '<' && c2 == '=')
                || (c == '>' && c1 == '>' && c2 == '=')
                || (c == '*' && c1 == '*' && c2 == '=')
                || (c == '&' && c1 == '&' && c2 == '=')
                || (c == '|' && c1 == '|' && c2 == '=')
                || (c == '?' && c1 == '?' && c2 == '=')
                || (c == '.' && c1 == '.' && c2 == '.'))
            {
                string s = code.Substring(pos, 3);
                pos += 3;
                return s;
            }
            // 2-char
            if ((c == '=' && (c1 == '=' || c1 == '>'))
                || (c == '!' && c1 == '=')
                || (c == '<' && (c1 == '=' || c1 == '<'))
                || (c == '>' && (c1 == '=' || c1 == '>'))
                || (c == '+' && (c1 == '+' || c1 == '='))
                || (c == '-' && (c1 == '-' || c1 == '='))
                || (c == '*' && (c1 == '*' || c1 == '='))
                || (c == '/' && c1 == '=')
                || (c == '%' && c1 == '=')
                || (c == '&' && (c1 == '&' || c1 == '='))
                || (c == '|' && (c1 == '|' || c1 == '='))
                || (c == '^' && c1 == '=')
                || (c == '?' && (c1 == '?' || (c1 == '.' && !(c2 >= '0' && c2 <= '9')))))
            {
                string s = code.Substring(pos, 2);
                pos += 2;
                return s;
            }
            pos++;
            return c.ToString();
        }

        public static string FormatStringLiteral(string value, char quote)
        {
            if (quote == '`') return "`" + EscapeTemplateQuasi(value) + "`";
            var sb = new StringBuilder(value.Length + 8);
            sb.Append(quote);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == quote) { sb.Append('\\'); sb.Append(quote); }
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c == '\b') sb.Append("\\b");
                else if (c == '\f') sb.Append("\\f");
                else if (c == '\0') sb.Append("\\0");
                else if (c == '\u2028') sb.Append("\\u2028");
                else if (c == '\u2029') sb.Append("\\u2029");
                else sb.Append(c);
            }
            sb.Append(quote);
            return sb.ToString();
        }

        public static string EscapeTemplateQuasi(string value)
        {
            var sb = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\') sb.Append("\\\\");
                else if (c == '`') sb.Append("\\`");
                else if (c == '$' && i + 1 < value.Length && value[i + 1] == '{') sb.Append("\\$");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\u2028') sb.Append("\\u2028");
                else if (c == '\u2029') sb.Append("\\u2029");
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
