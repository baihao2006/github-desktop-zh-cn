using System;
using System.Collections.Generic;
using System.Text;

namespace GitHubDesktopZhCn.Core
{
    public sealed class BundlePatchResult
    {
        public string BundleName { get; set; }
        public bool UsedSourceMap { get; set; }
        public int StringsReplaced { get; set; }
        public int TemplatesReplaced { get; set; }
        public int TokensScanned { get; set; }
        public int ForbiddenSkipped { get; set; }
        public int NonAppSkipped { get; set; }
        public int TotalReplacements => StringsReplaced + TemplatesReplaced;
        public string OutputCode { get; set; }
        public long ElapsedMs { get; set; }
    }

    /// <summary>
    /// Precision 3-tier static JS localization engine.
    /// Applies non-overlapping span edits to string literals and template literals (with recursive
    /// inner expression patching and safe placeholder reordering `${0}`, `${1}`, ...).
    /// </summary>
    public static class JsPatchEngine
    {
        private struct TextEdit
        {
            public int Start;
            public int End;
            public string Replacement;
        }

        public static BundlePatchResult PatchBundle(string bundleName, string code, SourceMapDecoder sourceMap, DictionaryPack pack)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var res = new BundlePatchResult
            {
                BundleName = bundleName,
                UsedSourceMap = sourceMap != null,
            };

            var tokens = JsLexer.Tokenize(code);
            var bracketMap = ContextClassifier.BuildBracketMap(tokens);
            int[] lineOffsets = sourceMap != null ? SourceMapDecoder.BuildLineOffsets(code) : null;

            res.TokensScanned = tokens.Count;
            var edits = new List<TextEdit>(1024);

            ProcessTokenRange(code, tokens, bracketMap, lineOffsets, sourceMap, pack, 0, tokens.Count - 1, edits, res);

            res.OutputCode = ApplyEdits(code, edits);
            sw.Stop();
            res.ElapsedMs = sw.ElapsedMilliseconds;
            return res;
        }

        private static string LookupSource(int[] lineOffsets, SourceMapDecoder sourceMap, int offset)
        {
            if (sourceMap == null) return null;
            SourceMapDecoder.OffsetToLineCol(lineOffsets, offset, out int line0, out int col0);
            return sourceMap.LookupAppSource(line0, col0);
        }

        private static void ProcessTokenRange(
            string code,
            List<JsToken> tokens,
            int[] bracketMap,
            int[] lineOffsets,
            SourceMapDecoder sourceMap,
            DictionaryPack pack,
            int startIdx,
            int endIdx,
            List<TextEdit> edits,
            BundlePatchResult res)
        {
            bool hasMap = sourceMap != null;
            int i = startIdx;
            while (i <= endIdx)
            {
                var tok = tokens[i];

                if (tok.Kind == JsTokenKind.String || tok.Kind == JsTokenKind.NoSubTemplate)
                {
                    if (!string.IsNullOrEmpty(tok.Value) && !ContextClassifier.IsSafeSvgPath(tok.Value))
                    {
                        string appFile = LookupSource(lineOffsets, sourceMap, tok.Start);
                        if (hasMap && appFile == null)
                        {
                            res.NonAppSkipped++;
                        }
                        else
                        {
                            var ctx = ContextClassifier.Classify(tokens, bracketMap, i, i);
                            if (ctx.IsForbidden)
                            {
                                res.ForbiddenSkipped++;
                            }
                            else if (pack.TryMatchString(appFile, tok.Value, ctx, hasMap, out string dst)
                                     && !string.Equals(dst, tok.Value, StringComparison.Ordinal))
                            {
                                edits.Add(new TextEdit
                                {
                                    Start = tok.Start,
                                    End = tok.End,
                                    Replacement = JsLexer.FormatStringLiteral(dst, tok.Quote),
                                });
                                res.StringsReplaced++;
                            }
                        }
                    }
                    i++;
                    continue;
                }

                if (tok.Kind == JsTokenKind.TemplateHead)
                {
                    int tailIdx = bracketMap[i];
                    if (tailIdx > i && tailIdx <= endIdx)
                    {
                        // Collect immediate quasi tokens and expression token ranges at this template's depth
                        var quasiIndices = new List<int>(4) { i };
                        var exprRanges = new List<Tuple<int, int>>(4);

                        int k = i + 1;
                        int exprStart = k;
                        while (k < tailIdx)
                        {
                            var kt = tokens[k];
                            if (kt.Kind == JsTokenKind.TemplateHead)
                            {
                                int innerTail = bracketMap[k];
                                k = (innerTail > k) ? innerTail + 1 : k + 1;
                                continue;
                            }
                            if (kt.Kind == JsTokenKind.TemplateMiddle)
                            {
                                exprRanges.Add(Tuple.Create(exprStart, k - 1));
                                quasiIndices.Add(k);
                                exprStart = k + 1;
                            }
                            k++;
                        }
                        exprRanges.Add(Tuple.Create(exprStart, tailIdx - 1));
                        quasiIndices.Add(tailIdx);

                        // Build pattern `"head${0}mid${1}tail"`
                        var patSb = new StringBuilder(64);
                        for (int q = 0; q < quasiIndices.Count; q++)
                        {
                            patSb.Append(tokens[quasiIndices[q]].Value);
                            if (q < exprRanges.Count)
                                patSb.Append("${").Append(q).Append('}');
                        }
                        string pattern = patSb.ToString();

                        string appFile = LookupSource(lineOffsets, sourceMap, tok.Start);
                        TemplateRule matchedRule = null;
                        if (hasMap && appFile == null)
                        {
                            res.NonAppSkipped++;
                        }
                        else
                        {
                            var ctx = ContextClassifier.Classify(tokens, bracketMap, i, tailIdx);
                            if (ctx.IsForbidden)
                            {
                                res.ForbiddenSkipped++;
                            }
                            else
                            {
                                pack.TryMatchTemplate(appFile, pattern, ctx, hasMap, out matchedRule);
                            }
                        }

                        if (matchedRule != null && !string.Equals(matchedRule.Dst, pattern, StringComparison.Ordinal))
                        {
                            // Patch expressions recursively first so inner strings/nested templates also get localized!
                            var patchedExprs = new string[exprRanges.Count];
                            for (int e = 0; e < exprRanges.Count; e++)
                            {
                                int eByteStart = tokens[quasiIndices[e]].End;       // right after `${`
                                int eByteEnd = tokens[quasiIndices[e + 1]].Start;   // right before `}`
                                var innerEdits = new List<TextEdit>();
                                if (exprRanges[e].Item1 <= exprRanges[e].Item2)
                                {
                                    ProcessTokenRange(code, tokens, bracketMap, lineOffsets, sourceMap, pack,
                                        exprRanges[e].Item1, exprRanges[e].Item2, innerEdits, res);
                                }
                                patchedExprs[e] = ApplyEditsSlice(code, eByteStart, eByteEnd, innerEdits);
                            }

                            if (TryRenderTemplate(matchedRule.Dst, patchedExprs, matchedRule.AllowDrop, out string rendered))
                            {
                                edits.Add(new TextEdit
                                {
                                    Start = tok.Start,
                                    End = tokens[tailIdx].End,
                                    Replacement = rendered,
                                });
                                res.TemplatesReplaced++;
                                i = tailIdx + 1;
                                continue;
                            }
                        }

                        // Even if outer template wasn't matched, recursively patch inside every `${expr}`!
                        for (int e = 0; e < exprRanges.Count; e++)
                        {
                            if (exprRanges[e].Item1 <= exprRanges[e].Item2)
                            {
                                ProcessTokenRange(code, tokens, bracketMap, lineOffsets, sourceMap, pack,
                                    exprRanges[e].Item1, exprRanges[e].Item2, edits, res);
                            }
                        }
                        i = tailIdx + 1;
                        continue;
                    }
                }

                i++;
            }
        }

        public static bool TryRenderTemplate(string dstPattern, string[] exprs, bool allowDrop, out string rendered)
        {
            rendered = null;
            int exprCount = exprs.Length;
            var used = new bool[exprCount];
            var sb = new StringBuilder(dstPattern.Length + 32);
            sb.Append('`');

            int n = dstPattern.Length;
            int pos = 0;
            int segStart = 0;

            while (pos < n)
            {
                if (dstPattern[pos] == '$' && pos + 1 < n && dstPattern[pos + 1] == '{')
                {
                    int close = dstPattern.IndexOf('}', pos + 2);
                    if (close > pos + 2 && TryParseNonNegInt(dstPattern, pos + 2, close - (pos + 2), out int idx))
                    {
                        if (idx < 0 || idx >= exprCount)
                            return false; // out-of-range placeholder -> refuse unsafe edit!

                        if (pos > segStart)
                            sb.Append(JsLexer.EscapeTemplateQuasi(dstPattern.Substring(segStart, pos - segStart)));

                        sb.Append("${");
                        sb.Append(exprs[idx]);
                        sb.Append('}');
                        used[idx] = true;
                        pos = close + 1;
                        segStart = pos;
                        continue;
                    }
                }
                pos++;
            }

            if (segStart < n)
                sb.Append(JsLexer.EscapeTemplateQuasi(dstPattern.Substring(segStart)));

            if (!allowDrop)
            {
                for (int u = 0; u < exprCount; u++)
                    if (!used[u]) return false; // dropped placeholder without allowDrop -> refuse!
            }

            sb.Append('`');
            rendered = sb.ToString();
            return true;
        }

        private static bool TryParseNonNegInt(string s, int offset, int len, out int val)
        {
            val = 0;
            if (len <= 0 || len > 4) return false;
            for (int i = 0; i < len; i++)
            {
                char c = s[offset + i];
                if (c < '0' || c > '9') return false;
                val = val * 10 + (c - '0');
            }
            return true;
        }

        private static string ApplyEdits(string code, List<TextEdit> edits)
        {
            if (edits.Count == 0) return code;
            edits.Sort((a, b) => a.Start.CompareTo(b.Start));
            int delta = 0;
            for (int i = 0; i < edits.Count; i++)
                delta += edits[i].Replacement.Length - (edits[i].End - edits[i].Start);

            var sb = new StringBuilder(Math.Max(code.Length, code.Length + delta + 16));
            int cursor = 0;
            for (int i = 0; i < edits.Count; i++)
            {
                var e = edits[i];
                if (e.Start < cursor) continue; // defensive overlap guard
                sb.Append(code, cursor, e.Start - cursor);
                sb.Append(e.Replacement);
                cursor = e.End;
            }
            sb.Append(code, cursor, code.Length - cursor);
            return sb.ToString();
        }

        private static string ApplyEditsSlice(string code, int sliceStart, int sliceEnd, List<TextEdit> edits)
        {
            if (edits.Count == 0) return code.Substring(sliceStart, sliceEnd - sliceStart);
            edits.Sort((a, b) => a.Start.CompareTo(b.Start));
            var sb = new StringBuilder(sliceEnd - sliceStart + 32);
            int cursor = sliceStart;
            for (int i = 0; i < edits.Count; i++)
            {
                var e = edits[i];
                if (e.Start < cursor || e.End > sliceEnd) continue;
                sb.Append(code, cursor, e.Start - cursor);
                sb.Append(e.Replacement);
                cursor = e.End;
            }
            sb.Append(code, cursor, sliceEnd - cursor);
            return sb.ToString();
        }
    }
}
