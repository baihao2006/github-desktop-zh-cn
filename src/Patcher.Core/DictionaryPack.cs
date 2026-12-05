using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace GitHubDesktopZhCn.Core
{
    public sealed class ScopedRule
    {
        public string File;
        public string Src;
        public string Dst;
        public string Prop;
        public string Role;
        public string PrevLit;
        public string NextLit;
        public int Specificity;
    }

    public sealed class TemplateRule
    {
        public string File;      // exact normalized path or "*"
        public string Src;       // e.g. "Fetch ${0}"
        public string Dst;       // e.g. "获取 ${0}"
        public bool AllowDrop;
    }

    public sealed class DictionaryPack
    {
        public const string EmbeddedResourceName = "zh-cn.pack.json.gz";

        public int SchemaVersion { get; private set; }
        public string PackVersion { get; private set; }
        public string Locale { get; private set; }
        public string TargetDesktopVersion { get; private set; }
        public string UpdatedAt { get; private set; }
        public string SourceLabel { get; private set; }
        public List<string> TestedDesktopVersions { get; private set; } = new List<string>();
        public List<string> Bundles { get; private set; } = new List<string> { "main.js", "renderer.js", "crash.js", "429.js", "cli.js" };

        // Indexed lookups for O(1) patching performance
        private readonly Dictionary<string, Dictionary<string, List<ScopedRule>>> _scopedByFile =
            new Dictionary<string, Dictionary<string, List<ScopedRule>>>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<ScopedRule>> _scopedBySrcFallback =
            new Dictionary<string, List<ScopedRule>>(StringComparer.Ordinal);

        private readonly Dictionary<string, Dictionary<string, TemplateRule>> _templatesByFile =
            new Dictionary<string, Dictionary<string, TemplateRule>>(StringComparer.Ordinal);
        private readonly Dictionary<string, TemplateRule> _globalTemplates =
            new Dictionary<string, TemplateRule>(StringComparer.Ordinal);

        public Dictionary<string, string> Common { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

        public int ScopedRuleCount { get; private set; }
        public int TemplateRuleCount { get; private set; }
        public int CommonRuleCount => Common.Count;
        public int TotalRuleCount => ScopedRuleCount + TemplateRuleCount + CommonRuleCount;

        public static DictionaryPack LoadEmbedded(Assembly asm = null)
        {
            asm = asm ?? Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(EmbeddedResourceName))
            {
                if (stream == null)
                    throw new InvalidOperationException("找不到内嵌汉化词库资源：" + EmbeddedResourceName);
                using (var gz = new GZipStream(stream, CompressionMode.Decompress))
                using (var reader = new StreamReader(gz, Encoding.UTF8))
                {
                    return ParseJson(reader.ReadToEnd(), "内置词库");
                }
            }
        }

        public static DictionaryPack LoadFromFile(string filePath)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("找不到外部词库文件。", filePath);

            string json;
            if (filePath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
            {
                using (var fs = File.OpenRead(filePath))
                using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                using (var reader = new StreamReader(gz, Encoding.UTF8))
                    json = reader.ReadToEnd();
            }
            else
            {
                json = File.ReadAllText(filePath, Encoding.UTF8);
            }
            return ParseJson(json, Path.GetFileName(filePath));
        }

        public static DictionaryPack ParseJson(string json, string sourceLabel = "JSON")
        {
            var root = SimpleJson.ParseObject(json);
            int schema = SimpleJson.GetInt(root, "schemaVersion", 0);
            if (schema != 1)
                throw new FormatException($"不支持的词库 schemaVersion：{schema}（当前工具仅支持 v1）。");

            var pack = new DictionaryPack
            {
                SchemaVersion = schema,
                PackVersion = SimpleJson.GetString(root, "packVersion", "1.0.0"),
                Locale = SimpleJson.GetString(root, "locale", "zh-CN"),
                TargetDesktopVersion = SimpleJson.GetString(root, "targetDesktopVersion", "unknown"),
                UpdatedAt = SimpleJson.GetString(root, "updatedAt", ""),
                SourceLabel = sourceLabel,
            };

            var tested = SimpleJson.GetArray(root, "testedDesktopVersions");
            if (tested != null)
            {
                foreach (var item in tested)
                    if (item is string sv && !string.IsNullOrEmpty(sv))
                        pack.TestedDesktopVersions.Add(sv);
            }

            var bundles = SimpleJson.GetArray(root, "bundles");
            if (bundles != null && bundles.Count > 0)
            {
                pack.Bundles.Clear();
                foreach (var item in bundles)
                    if (item is string bv && !string.IsNullOrEmpty(bv))
                        pack.Bundles.Add(bv);
            }

            // Tier 1: scoped
            var scopedArr = SimpleJson.GetArray(root, "scoped");
            if (scopedArr != null)
            {
                foreach (var item in scopedArr)
                {
                    var obj = item as Dictionary<string, object>;
                    if (obj == null) continue;
                    string file = SimpleJson.GetString(obj, "file");
                    string src = SimpleJson.GetString(obj, "src");
                    string dst = SimpleJson.GetString(obj, "dst");
                    if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(src) || dst == null) continue;

                    var rule = new ScopedRule
                    {
                        File = file.Replace('\\', '/'),
                        Src = src,
                        Dst = dst,
                        Prop = SimpleJson.GetString(obj, "prop"),
                        Role = SimpleJson.GetString(obj, "role"),
                        PrevLit = SimpleJson.GetString(obj, "prevLit"),
                        NextLit = SimpleJson.GetString(obj, "nextLit"),
                    };
                    rule.Specificity =
                        (rule.PrevLit != null ? 8 : 0) +
                        (rule.NextLit != null ? 8 : 0) +
                        (rule.Prop != null ? 4 : 0) +
                        (rule.Role != null ? 2 : 0);

                    if (!pack._scopedByFile.TryGetValue(rule.File, out var bySrc))
                    {
                        bySrc = new Dictionary<string, List<ScopedRule>>(StringComparer.Ordinal);
                        pack._scopedByFile[rule.File] = bySrc;
                    }
                    if (!bySrc.TryGetValue(rule.Src, out var list))
                    {
                        list = new List<ScopedRule>(1);
                        bySrc[rule.Src] = list;
                    }
                    list.Add(rule);
                    pack.ScopedRuleCount++;

                    // Cross-version safe fallback index (only unambiguous longer phrases with no prev/next anchor)
                    if (rule.Src.Trim().Length >= 5 && rule.PrevLit == null && rule.NextLit == null)
                    {
                        if (!pack._scopedBySrcFallback.TryGetValue(rule.Src, out var fl))
                        {
                            fl = new List<ScopedRule>(1);
                            pack._scopedBySrcFallback[rule.Src] = fl;
                        }
                        fl.Add(rule);
                    }
                }
                // Sort rule lists by specificity descending
                foreach (var bySrc in pack._scopedByFile.Values)
                    foreach (var list in bySrc.Values)
                        if (list.Count > 1) list.Sort((a, b) => b.Specificity.CompareTo(a.Specificity));
            }

            // Tier 2: templates
            var tplArr = SimpleJson.GetArray(root, "templates");
            if (tplArr != null)
            {
                foreach (var item in tplArr)
                {
                    var obj = item as Dictionary<string, object>;
                    if (obj == null) continue;
                    string file = SimpleJson.GetString(obj, "file", "*");
                    string src = SimpleJson.GetString(obj, "src");
                    string dst = SimpleJson.GetString(obj, "dst");
                    if (string.IsNullOrEmpty(src) || dst == null) continue;
                    var tr = new TemplateRule
                    {
                        File = file == "*" ? "*" : file.Replace('\\', '/'),
                        Src = src,
                        Dst = dst,
                        AllowDrop = SimpleJson.GetBool(obj, "allowDrop", false),
                    };
                    if (tr.File == "*")
                    {
                        pack._globalTemplates[tr.Src] = tr;
                    }
                    else
                    {
                        if (!pack._templatesByFile.TryGetValue(tr.File, out var byTpl))
                        {
                            byTpl = new Dictionary<string, TemplateRule>(StringComparer.Ordinal);
                            pack._templatesByFile[tr.File] = byTpl;
                        }
                        byTpl[tr.Src] = tr;
                    }
                    pack.TemplateRuleCount++;
                }
            }

            // Tier 3: common
            var commonObj = SimpleJson.GetObject(root, "common");
            if (commonObj != null)
            {
                foreach (var kv in commonObj)
                {
                    if (kv.Value is string sv && !string.IsNullOrEmpty(kv.Key))
                        pack.Common[kv.Key] = sv;
                }
            }

            if (pack.TotalRuleCount == 0)
                throw new FormatException("词库中未包含任何有效翻译规则。");

            return pack;
        }

        public bool TryMatchString(string appFile, string src, TokenContext ctx, bool hasSourceMap, out string dst)
        {
            dst = null;
            if (string.IsNullOrEmpty(src)) return false;

            // Tier 1: exact file-scoped rules (only when SourceMap provides appFile)
            if (hasSourceMap && appFile != null && _scopedByFile.TryGetValue(appFile, out var bySrc))
            {
                if (bySrc.TryGetValue(src, out var rules))
                {
                    for (int i = 0; i < rules.Count; i++)
                    {
                        var r = rules[i];
                        if (r.Prop != null && !string.Equals(r.Prop, ctx.PropName, StringComparison.Ordinal))
                            continue;
                        if (r.Role != null && !string.Equals(r.Role, ctx.Role, StringComparison.Ordinal))
                            continue;
                        if (r.PrevLit != null && !string.Equals(r.PrevLit, ctx.PrevLit, StringComparison.Ordinal))
                            continue;
                        if (r.NextLit != null && !string.Equals(r.NextLit, ctx.NextLit, StringComparison.Ordinal))
                            continue;
                        dst = r.Dst;
                        return true;
                    }
                }
            }

            // In no-SourceMap degraded mode, strictly require safe UI prop or jsx:child!
            if (!hasSourceMap)
            {
                bool isSafePos = (ctx.Role == "jsx:child") || (ctx.PropName != null && ContextClassifier.SafeUiPropNames.Contains(ctx.PropName));
                if (!isSafePos) return false;
            }

            // Tier 3: verified common global dictionary
            if (Common.TryGetValue(src, out string commonDst))
            {
                dst = commonDst;
                return true;
            }

            // Cross-version safe fallback: if all scoped rules for a multi-word phrase (>= 2 words or menu label with &)
            // agree on ONE identical translation, allow matching across moved/renamed app/src files!
            if (_scopedBySrcFallback.TryGetValue(src, out var fbList) && fbList.Count > 0)
            {
                bool isMultiWordOrMenu = src.IndexOf(' ') > 0 || src.IndexOf('&') >= 0 || src.EndsWith("…", StringComparison.Ordinal);
                bool isSafeUiContext = (ctx.Role == "jsx:child") || (ctx.PropName != null && ContextClassifier.SafeUiPropNames.Contains(ctx.PropName));
                if (isMultiWordOrMenu && (hasSourceMap || isSafeUiContext))
                {
                    string candidate = fbList[0].Dst;
                    bool unanimous = true;
                    for (int i = 1; i < fbList.Count; i++)
                    {
                        if (!string.Equals(fbList[i].Dst, candidate, StringComparison.Ordinal))
                        {
                            unanimous = false;
                            break;
                        }
                    }
                    if (unanimous)
                    {
                        // If fallback rule required a specific prop in no-map mode, check prop matches
                        if (!hasSourceMap && fbList[0].Prop != null && !string.Equals(fbList[0].Prop, ctx.PropName, StringComparison.Ordinal))
                            return false;
                        dst = candidate;
                        return true;
                    }
                }
            }

            return false;
        }

        public bool TryMatchTemplate(string appFile, string pattern, TokenContext ctx, bool hasSourceMap, out TemplateRule rule)
        {
            rule = null;
            if (hasSourceMap && appFile != null && _templatesByFile.TryGetValue(appFile, out var byTpl))
            {
                if (byTpl.TryGetValue(pattern, out rule))
                    return true;
            }
            if (!hasSourceMap)
            {
                bool isSafePos = (ctx.Role == "jsx:child") || (ctx.PropName != null && ContextClassifier.SafeUiPropNames.Contains(ctx.PropName));
                if (!isSafePos) return false;
            }
            if (_globalTemplates.TryGetValue(pattern, out rule))
                return true;

            // Cross-version unambiguous template fallback when source moved files
            if (hasSourceMap && pattern.IndexOf(' ') >= 0)
            {
                TemplateRule found = null;
                foreach (var dict in _templatesByFile.Values)
                {
                    if (dict.TryGetValue(pattern, out var r))
                    {
                        if (found == null) found = r;
                        else if (!string.Equals(found.Dst, r.Dst, StringComparison.Ordinal)) return false;
                    }
                }
                if (found != null)
                {
                    rule = found;
                    return true;
                }
            }
            return false;
        }
    }
}
