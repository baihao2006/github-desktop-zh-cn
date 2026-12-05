using System;
using System.Text.RegularExpressions;

namespace GitHubDesktopZhCn.Core
{
    /// <summary>
    /// Lightweight, reversible HTML `lang="zh-CN"` and CSS CJK sans-serif font enhancement.
    /// Never modifies `--font-family-monospace` so code diff rendering stays pristine.
    /// </summary>
    public static class AssetPatcher
    {
        private const string CjkFontPrefix = "\"Microsoft YaHei UI\", \"PingFang SC\", \"Segoe UI\", ";
        private static readonly Regex SansFontVarRegex = new Regex(
            @"(--font-family-sans-serif\s*:(?>\s*))(?!""Microsoft YaHei UI"")",
            RegexOptions.Compiled);

        private static readonly Regex HtmlTagWithLangRegex = new Regex(
            @"<html\b([^>]*?)\blang\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)([^>]*)>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HtmlTagNoLangRegex = new Regex(
            @"<html\b([^>]*)>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string PatchHtmlLang(string html, out bool changed)
        {
            changed = false;
            if (string.IsNullOrEmpty(html)) return html;
            if (html.IndexOf("lang=\"zh-CN\"", StringComparison.OrdinalIgnoreCase) >= 0)
                return html;

            if (HtmlTagWithLangRegex.IsMatch(html))
            {
                changed = true;
                return HtmlTagWithLangRegex.Replace(html, "<html$1lang=\"zh-CN\"$2>", 1);
            }

            if (HtmlTagNoLangRegex.IsMatch(html))
            {
                changed = true;
                return HtmlTagNoLangRegex.Replace(html, "<html lang=\"zh-CN\"$1>", 1);
            }

            // Minimal HTML5 files such as `<!doctype html><head>...`
            int headIdx = html.IndexOf("<head", StringComparison.OrdinalIgnoreCase);
            if (headIdx >= 0)
            {
                changed = true;
                string updated = html.Insert(headIdx, "<html lang=\"zh-CN\">");
                if (updated.IndexOf("</html>", StringComparison.OrdinalIgnoreCase) < 0)
                    updated += "</html>";
                return updated;
            }

            return html;
        }

        public static string PatchCssSansFont(string css, out bool changed)
        {
            changed = false;
            if (string.IsNullOrEmpty(css)) return css;
            if (!SansFontVarRegex.IsMatch(css)) return css;
            changed = true;
            return SansFontVarRegex.Replace(css, "$1" + CjkFontPrefix);
        }
    }
}
