using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using GitHubDesktopZhCn.Core;

namespace GitHubDesktopZhCn.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine($"  [PASS] {name}");
            }
            catch (Exception ex)
            {
                _failed++;
                Console.Error.WriteLine($"  [FAIL] {name}: {ex.Message}");
            }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new Exception(msg);
        }

        private static void AssertEq<T>(T actual, T expected, string msg = "")
        {
            if (!EqualityComparer<T>.Default.Equals(actual, expected))
                throw new Exception($"{msg} Expected: [{expected}] Actual: [{actual}]");
        }

        private static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("Running Patcher.Core unit tests...");

            Run("SimpleJson round-trip with Unicode & escapes", () =>
            {
                string input = "{\"a\":\"文件(&F)…\",\"b\":\"line1\\nline2\\t\\\"q\\\"\",\"u\":\"\\u4e2d\\u6587\",\"n\":42,\"arr\":[true,false,null,3.5]}";
                var obj = SimpleJson.ParseObject(input);
                AssertEq(SimpleJson.GetString(obj, "a"), "文件(&F)…");
                AssertEq(SimpleJson.GetString(obj, "b"), "line1\nline2\t\"q\"");
                AssertEq(SimpleJson.GetString(obj, "u"), "中文");
                AssertEq(SimpleJson.GetInt(obj, "n"), 42);
                string serialized = SimpleJson.Stringify(obj, pretty: false);
                var obj2 = SimpleJson.ParseObject(serialized);
                AssertEq(SimpleJson.GetString(obj2, "a"), "文件(&F)…");
                AssertEq(SimpleJson.GetString(obj2, "b"), "line1\nline2\t\"q\"");
            });

            Run("JsLexer handles RegExp with quotes & char classes vs division", () =>
            {
                // Contains regex with quotes `/['"]/`, char class with slash `/[/']+/g`, division `a/b/c`, and string after!
                string js = "const r=/['\"]/g,r2=/[a/b'\"`]+/i,d=a/b/2;if(x)/foo'bar/.test(s);const ui={label:\"&File\"};";
                var toks = JsLexer.Tokenize(js);
                bool foundFile = false;
                int regexCount = 0;
                foreach (var t in toks)
                {
                    if (t.Kind == JsTokenKind.RegExp) regexCount++;
                    if (t.Kind == JsTokenKind.String && t.Value == "&File") foundFile = true;
                }
                AssertEq(regexCount, 3, "RegExp count mismatch.");
                Assert(foundFile, "Failed to tokenize '&File' after quote-containing RegExp!");
            });

            Run("JsLexer handles nested template literals & object braces inside ${}", () =>
            {
                string js = "const x=`Outer ${fn({a:`Inner ${n}`})} tail`;const y=\"After\";";
                var toks = JsLexer.Tokenize(js);
                var bmap = ContextClassifier.BuildBracketMap(toks);
                int heads = 0, tails = 0;
                bool foundAfter = false;
                for (int i = 0; i < toks.Count; i++)
                {
                    if (toks[i].Kind == JsTokenKind.TemplateHead)
                    {
                        heads++;
                        Assert(bmap[i] > i && toks[bmap[i]].Kind == JsTokenKind.TemplateTail, "TemplateHead not matched to TemplateTail");
                    }
                    if (toks[i].Kind == JsTokenKind.TemplateTail) tails++;
                    if (toks[i].Kind == JsTokenKind.String && toks[i].Value == "After") foundAfter = true;
                }
                AssertEq(heads, 2);
                AssertEq(tails, 2);
                Assert(foundAfter, "Lost sync after nested template literal");
            });

            Run("SourceMapDecoder streams sources+mappings and skips sourcesContent", () =>
            {
                // Line 0 empty, line 1: col 0 -> src 0 (node_modules), col 10 (U=20->10) -> src +1 (C=2->1: app/src/ui/foo.tsx)
                string smJson = "{\"version\":3,\"sources\":[\"webpack://desktop/./app/node_modules/pkg/a.js\",\"webpack://desktop/./app/src/ui/foo.tsx\"],\"sourcesContent\":[\"HUGE \\\"CONTENT\\\" [1,2,3]\",\"code\"],\"mappings\":\";AAAA,UCAA\"}";
                var sm = SourceMapDecoder.Parse(smJson);
                AssertEq(sm.SourceCount, 2);
                AssertEq(sm.AppSourceCount, 1);
                AssertEq<string>(sm.LookupAppSource(1, 0), null, "node_modules must return null");
                AssertEq(sm.LookupAppSource(1, 10), "ui/foo.tsx");
                AssertEq(sm.LookupAppSource(1, 50), "ui/foo.tsx");
            });

            Run("ContextClassifier blocks forbidden syntactic positions", () =>
            {
                string packJson = @"{
                    ""schemaVersion"": 1,
                    ""packVersion"": ""1.0.0"",
                    ""common"": {
                        ""Open"": ""打开"",
                        ""div"": ""误翻标签"",
                        ""dialog-box"": ""误翻样式"",
                        ""active"": ""误翻状态"",
                        ""Current repository"": ""当前仓库""
                    }
                }";
                var pack = DictionaryPack.ParseJson(packJson);
                string js =
                    "const o={\"Open\":1,className:\"dialog-box\",type:\"active\",label:\"Open\",description:\"Current repository\"};" +
                    "if(x===\"active\"||\"Open\"===y){switch(z){case \"Open\":break;}}" +
                    "const a=obj[\"Open\"];console.log(\"Open\");log.error(\"Current repository\");" +
                    "require(\"Open\");git([\"Open\"]);" +
                    "const el=React.createElement(\"div\",{className:\"dialog-box\",title:\"Open\"},\"Open\");";

                // Map every byte to app/src/ui/test.tsx
                string smJson = "{\"version\":3,\"sources\":[\"webpack://x/./app/src/ui/test.tsx\"],\"mappings\":\"AAAA\"}";
                var sm = SourceMapDecoder.Parse(smJson);

                var res = JsPatchEngine.PatchBundle("test.js", js, sm, pack);
                string outJs = res.OutputCode;

                Assert(outJs.Contains("{\"Open\":1"), "Object key was wrongly patched! " + outJs);
                Assert(outJs.Contains("className:\"dialog-box\""), "className was wrongly patched!");
                Assert(outJs.Contains("type:\"active\""), "type prop was wrongly patched!");
                Assert(outJs.Contains("x===\"active\""), "Comparison RHS was wrongly patched!");
                Assert(outJs.Contains("\"Open\"===y"), "Comparison LHS was wrongly patched!");
                Assert(outJs.Contains("case \"Open\":"), "Switch case was wrongly patched!");
                Assert(outJs.Contains("obj[\"Open\"]"), "Bracket indexing was wrongly patched!");
                Assert(outJs.Contains("console.log(\"Open\")"), "console.log was wrongly patched!");
                Assert(outJs.Contains("log.error(\"Current repository\")"), "log.error was wrongly patched!");
                Assert(outJs.Contains("require(\"Open\")"), "require() was wrongly patched!");
                Assert(outJs.Contains("git([\"Open\"])"), "git([...]) was wrongly patched!");
                Assert(outJs.Contains("createElement(\"div\""), "HTML tag was wrongly patched!");

                Assert(outJs.Contains("label:\"打开\""), "label prop was NOT patched!");
                Assert(outJs.Contains("description:\"当前仓库\""), "description prop was NOT patched!");
                Assert(outJs.Contains("title:\"打开\""), "title prop was NOT patched!");
                Assert(outJs.Contains("},\"打开\")"), "JSX child was NOT patched! " + outJs);
                AssertEq(res.StringsReplaced, 4, "Expected exactly 4 safe UI replacements.");
            });

            Run("Scoped JSX fragment anchoring with prevLit & template placeholder reordering", () =>
            {
                string packJson = @"{
                    ""schemaVersion"": 1,
                    ""packVersion"": ""1.0.0"",
                    ""scoped"": [
                        { ""file"": ""ui/del.tsx"", ""src"": ""Delete branch "", ""dst"": ""确定要删除分支 "", ""role"": ""jsx:child"" },
                        { ""file"": ""ui/del.tsx"", ""src"": ""?"", ""dst"": "" 吗？"", ""role"": ""jsx:child"", ""prevLit"": ""Delete branch "" },
                        { ""file"": ""ui/del.tsx"", ""src"": ""commit"", ""dst"": ""提交"" },
                        { ""file"": ""ui/del.tsx"", ""src"": ""commits"", ""dst"": ""提交"" }
                    ],
                    ""templates"": [
                        { ""file"": ""ui/del.tsx"", ""src"": ""Push ${0} ${1} to ${2}"", ""dst"": ""向 ${2} 推送 ${0} 个${1}"" },
                        { ""file"": ""ui/del.tsx"", ""src"": ""Bad ${0}"", ""dst"": ""Broken ${5}"" }
                    ]
                }";
                var pack = DictionaryPack.ParseJson(packJson);
                string smJson = "{\"version\":3,\"sources\":[\"webpack://x/./app/src/ui/del.tsx\"],\"mappings\":\"AAAA\"}";
                var sm = SourceMapDecoder.Parse(smJson);

                string js =
                    "const u=base+\"?\";" +
                    "const el=r.createElement(\"p\",null,\"Delete branch \",r.createElement(\"strong\",null,b),\"?\");" +
                    "const m=`Push ${n} ${n===1?\"commit\":\"commits\"} to ${remote}`;" +
                    "const bad=`Bad ${x}`;";

                var res = JsPatchEngine.PatchBundle("r.js", js, sm, pack);
                string outJs = res.OutputCode;
                Assert(outJs.Contains("base+\"?\""), "URL '?' was wrongly patched!");
                Assert(outJs.Contains("\"确定要删除分支 \",r.createElement(\"strong\",null,b),\" 吗？\""), "JSX fragment anchor failed: " + outJs);
                Assert(outJs.Contains("`向 ${remote} 推送 ${n} 个${n===1?\"提交\":\"提交\"}`"), "Template reorder + recursive inner patch failed: " + outJs);
                Assert(outJs.Contains("`Bad ${x}`"), "Out-of-range template placeholder should be rejected safely!");
            });

            Run("Template literal & string literal safe escaping", () =>
            {
                string escaped = JsLexer.FormatStringLiteral("含\"引号\"与\\反斜杠\n换行", '"');
                AssertEq(escaped, "\"含\\\"引号\\\"与\\\\反斜杠\\n换行\"");
                string tEsc = JsLexer.EscapeTemplateQuasi("反引号`与${保留}");
                AssertEq(tEsc, "反引号\\`与\\${保留}");
            });

            Run("No-SourceMap degraded mode restricts to safe UI props & JSX children", () =>
            {
                string packJson = @"{ ""schemaVersion"": 1, ""packVersion"": ""1.0.0"", ""common"": { ""Cancel"": ""取消"" } }";
                var pack = DictionaryPack.ParseJson(packJson);
                string js = "const internal=\"Cancel\";const ui={label:\"Cancel\"};const el=d.createElement(\"button\",null,\"Cancel\");";
                var res = JsPatchEngine.PatchBundle("r.js", js, null, pack);
                Assert(res.OutputCode.Contains("internal=\"Cancel\""), "Bare expr should NOT be patched in no-SourceMap degraded mode!");
                Assert(res.OutputCode.Contains("label:\"取消\""), "UI prop label should be patched in degraded mode!");
                Assert(res.OutputCode.Contains(",\"取消\")"), "JSX child should be patched in degraded mode!");
            });

            Run("AssetPatcher updates HTML lang & CSS sans-serif without touching monospace", () =>
            {
                string html = "<!doctype html><head><title>GitHub Desktop</title></head><body></body>";
                string pHtml = AssetPatcher.PatchHtmlLang(html, out bool hCh);
                Assert(hCh && pHtml.Contains("<html lang=\"zh-CN\">") && pHtml.EndsWith("</html>"), "HTML patch failed: " + pHtml);
                AssetPatcher.PatchHtmlLang(pHtml, out bool hCh2);
                Assert(!hCh2, "HTML patch must be idempotent");

                string css = ":root{--font-family-sans-serif: system-ui, sans-serif;--font-family-monospace: Consolas, monospace;}";
                string pCss = AssetPatcher.PatchCssSansFont(css, out bool cCh);
                Assert(cCh && pCss.Contains("--font-family-sans-serif: \"Microsoft YaHei UI\""), "CSS sans patch failed: " + pCss);
                Assert(pCss.Contains("--font-family-monospace: Consolas, monospace;"), "CSS monospace MUST NOT change!");
                AssetPatcher.PatchCssSansFont(pCss, out bool cCh2);
                Assert(!cCh2, "CSS patch must be idempotent");
            });

            Run("BackupManager + DesktopDiscovery: skip .dead, SemVer, idempotent patch, verify & restore", () =>
            {
                string tmp = Path.Combine(Path.GetTempPath(), "ghd-zhcn-test-" + Guid.NewGuid().ToString("N"));
                try
                {
                    // Dead version
                    string dead = Path.Combine(tmp, "app-3.5.0");
                    Directory.CreateDirectory(Path.Combine(dead, "resources", "app"));
                    File.WriteAllText(Path.Combine(dead, ".dead"), "");
                    File.WriteAllText(Path.Combine(dead, "resources", "app", "renderer.js"), "");

                    // Live older 3.6.7
                    string vOld = Path.Combine(tmp, "app-3.6.7", "resources", "app");
                    Directory.CreateDirectory(vOld);
                    File.WriteAllText(Path.Combine(vOld, "package.json"), "{\"version\":\"3.6.7\"}");
                    File.WriteAllText(Path.Combine(vOld, "renderer.js"), "const a={label:\"Open\"};");

                    // Live newer 3.7.10 (tests SemVer vs lexical!)
                    string vNew = Path.Combine(tmp, "app-3.7.10", "resources", "app");
                    Directory.CreateDirectory(vNew);
                    File.WriteAllText(Path.Combine(vNew, "package.json"), "{\"version\":\"3.7.10\"}");
                    string origJs = "const a={label:\"Open\"};";
                    File.WriteAllText(Path.Combine(vNew, "renderer.js"), origJs, new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(vNew, "renderer.js.map"), "{\"version\":3,\"sources\":[\"webpack://x/./app/src/ui/a.tsx\"],\"mappings\":\"AAAA\"}", new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(vNew, "index.html"), "<!doctype html><head></head><body></body>", new UTF8Encoding(false));
                    File.WriteAllText(Path.Combine(vNew, "renderer.css"), ":root{--font-family-sans-serif: system-ui;}", new UTF8Encoding(false));

                    string origHash = BackupManager.ComputeSha256(Path.Combine(vNew, "renderer.js"));

                    var versions = DesktopDiscovery.DiscoverVersions(tmp);
                    AssertEq(versions.Count, 2, "Should skip .dead folder");
                    AssertEq(versions[0].Version, "3.7.10", "SemVer sort should place 3.7.10 first");
                    Assert(versions[0].IsLatest, "First should be marked latest");

                    var pack = DictionaryPack.ParseJson("{\"schemaVersion\":1,\"packVersion\":\"1.0.0\",\"targetDesktopVersion\":\"3.7.10\",\"bundles\":[\"renderer.js\"],\"common\":{\"Open\":\"打开\"}}");
                    var sum1 = PatchOrchestrator.ApplyPatch(versions[0], pack, new PatchOptions { OptimizeFonts = true });
                    AssertEq(sum1.TotalReplacements, 1);
                    string patchHash1 = BackupManager.ComputeSha256(Path.Combine(vNew, "renderer.js"));

                    var ver1 = BackupManager.Verify(versions[0].AppDir, versions[0].BackupDir);
                    Assert(ver1.Ok && ver1.LiveMatchesPatched, "Verify should pass after patch");

                    // Re-patch idempotency check
                    var refreshed = DesktopDiscovery.DiscoverVersions(tmp)[0];
                    AssertEq(refreshed.State, LocalizationState.Localized);
                    var sum2 = PatchOrchestrator.ApplyPatch(refreshed, pack, new PatchOptions { OptimizeFonts = true });
                    AssertEq(sum2.TotalReplacements, 1);
                    string patchHash2 = BackupManager.ComputeSha256(Path.Combine(vNew, "renderer.js"));
                    AssertEq(patchHash2, patchHash1, "Re-patching must be byte-for-byte idempotent!");

                    // Restore lossless check
                    BackupManager.RestoreOriginal(refreshed.AppDir, refreshed.BackupDir);
                    string restoredHash = BackupManager.ComputeSha256(Path.Combine(vNew, "renderer.js"));
                    AssertEq(restoredHash, origHash, "Restored SHA-256 must match original!");
                    var ver2 = BackupManager.Verify(refreshed.AppDir, refreshed.BackupDir);
                    Assert(ver2.Ok && ver2.LiveMatchesOriginal, "Verify should pass after restore");
                }
                finally
                {
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                }
            });

            Console.WriteLine($"\nSummary: {_passed} passed, {_failed} failed.");
            return _failed == 0 ? 0 : 1;
        }
    }
}
