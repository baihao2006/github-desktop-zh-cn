using System;
using System.Collections.Generic;

namespace GitHubDesktopZhCn.Core
{
    public struct TokenContext
    {
        public bool IsForbidden;
        public string Role;      // "prop:label", "jsx:child", "expr"
        public string PropName;  // e.g. "label" or null
        public string PrevLit;   // nearest preceding string literal in same createElement child list
        public string NextLit;   // nearest following string literal in same createElement child list
    }

    /// <summary>
    /// Classifies the syntactic position of a JS String / TemplateHead / NoSubTemplate token
    /// inside a tokenized stream, preventing modification of object keys, comparisons, switch cases,
    /// imports/requires, HTML tags, CSS classes, IPC channels, git arguments, or log/assert calls.
    /// Aligned with `tools/lib/filters.mjs`.
    /// </summary>
    public static class ContextClassifier
    {
        public static readonly HashSet<string> ForbiddenPropNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "className", "class", "id", "type", "name", "role", "key", "ref",
            "href", "src", "method", "encoding", "event", "actionType",
            "accelerator", "icon", "symbol", "htmlFor", "autoComplete",
            "target", "rel", "kind", "path", "command", "viewBox", "d", "fill",
            "stroke", "transform", "xmlns", "contentType", "accept", "pattern",
            "inputMode", "dir", "slot", "style", "scope", "headers", "color",
            "variant", "size", "position", "align", "orientation", "placement",
            "foldoutStyle", "ariaControls", "ariaDescribedBy", "ariaLabelledBy",
            "ariaOwns", "ariaLive", "ariaCurrent", "ariaHasPopup", "ariaExpanded",
            "ariaSelected", "ariaChecked", "ariaPressed", "ariaHidden",
            "ariaKeyShortcuts", "ariaRoleDescription", "tabIndex", "mode",
            "clickAction", "menuId", "eventName", "metric", "category", "source",
            "channel", "ipcChannel", "protocol", "hostname", "endpoint",
            "fontFamily", "fontWeight", "display", "cursor", "overflow",
            "background", "backgroundColor", "borderColor", "textAlign",
            "width", "height", "top", "left", "right", "bottom", "gridArea",
            "code", "status", "state", "reason", "gitError", "errorType",
            "shell", "editor", "bundleID", "registryKey", "exeName",
            "env", "cwd", "stdio", "signal", "hash", "sha", "oid", "refName",
            "branchType", "checkoutType", "operation", "step", "theme", "testId",
            "dataTestId", "spellCheck", "wrap", "resize", "preload", "sandbox",
            "mimeType", "extension", "ext", "format", "locale", "lang",
            "algorithm", "digest", "scheme", "header", "authorization",
            "userAgent", "platform", "arch", "os", "flavor", "group",
            "filter", "sort", "order", "direction", "unit", "behavior",
            "block", "inline", "effectAllowed", "dropEffect", "tagName",
            "attribute", "selector", "namespace", "prefix", "suffix", "token",
            "permission", "visibility", "mergeMethod", "rebaseAction",
            "model", "provider", "providerType", "toolName", "permissionKind",
            "finishReason", "stopReason", "apiVersion", "baseUrl", "url",
        };

        public static readonly HashSet<string> SafeUiPropNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "label", "title", "description", "placeholder", "tooltip", "ariaLabel",
            "aria-label", "ariaDescription", "aria-description", "ariaValueText",
            "aria-valuetext", "okButtonText", "okButtonTitle", "cancelButtonText",
            "cancelButtonTitle", "confirmButtonText", "dismissButtonText",
            "buttonText", "buttonLabel", "heading", "subheading", "message",
            "detail", "details", "emptyText", "emptyMessage", "text", "caption",
            "alt", "altText", "summary", "subtitle", "header", "footer",
            "helpText", "helperText", "hint", "errorMessage", "warningMessage",
            "infoMessage", "bannerText", "linkText", "actionLabel", "actionText",
            "secondaryButtonText", "primaryButtonText", "submitLabel",
            "closeLabel", "openLabel", "badgeText", "statusText", "progressText",
            "displayName", "friendlyName", "shortDescription", "longDescription",
            "body", "buttons", "checkboxLabel", "defaultLabel", "disabledTooltip",
            "accessibleLabel", "accessibleTitle", "screenReaderText", "srText",
            "ariaLabelPrefix", "tooltipText", "noResultsText", "loadingText",
            "searchPlaceholder", "filterPlaceholder", "inputLabel", "legend",
        };

        private static readonly HashSet<string> ForbiddenCallMethods = new HashSet<string>(StringComparer.Ordinal)
        {
            "require", "querySelector", "querySelectorAll", "getElementById",
            "getElementsByClassName", "getElementsByTagName", "closest", "matches",
            "addEventListener", "removeEventListener", "dispatchEvent",
            "getAttribute", "setAttribute", "removeAttribute", "hasAttribute",
            "createElementNS", "getPropertyValue", "setProperty",
            "send", "sendSync", "invoke", "handle", "removeHandler", "on", "once", "off", "emit", "removeListener",
            "startsWith", "endsWith", "includes", "indexOf", "lastIndexOf", "split", "match", "exec", "test", "search",
            "getItem", "setItem", "removeItem", "getHeader", "setHeader", "append",
            "debug", "trace", "info", "warn", "log", "error",
            "equal", "strictEqual", "notEqual", "ok", "assert", "invariant",
            "git", "spawn", "execFile", "execFileSync", "spawnSync",
            "readFile", "writeFile", "readFileSync", "writeFileSync", "stat", "unlink", "mkdir", "readdir", "access",
            "join", "resolve", "relative", "basename", "dirname", "extname",
            "getConfigValue", "setConfigValue", "removeConfigValue", "getGlobalConfigValue", "setGlobalConfigValue",
            "add", "delete", "has", "get", "set",
            "record", "increment", "track", "incrementMetric", "sendStats",
            "parse", "stringify", "defineProperty", "createHash",
            "fromCharCode", "encodeURIComponent", "decodeURIComponent",
            "openExternal", "showItemInFolder",
            "focus", "blur", "measure", "mark",
            "replace", "replaceAll", "classNames", "classnames",
            "RegExp", "URL", "assertNever", "fatalError",
        };

        private static readonly HashSet<string> ForbiddenCalleeObjects = new HashSet<string>(StringComparer.Ordinal)
        {
            "console", "log", "ipcRenderer", "ipcMain", "localStorage", "sessionStorage",
            "document", "classList", "style", "path", "fs", "crypto", "Buffer",
            "RegExp", "Object", "Reflect", "Symbol", "Intl", "Math", "JSON",
            "process", "os", "net", "http", "https", "url", "zlib", "child_process",
            "perf", "performance", "telemetry", "metrics",
        };

        private static readonly HashSet<string> ComparisonOps = new HashSet<string>(StringComparer.Ordinal)
        {
            "===", "!==", "==", "!=",
        };

        /// <summary>
        /// Precomputes matching bracket indices (`(`↔`)`, `[`↔`]`, `{`↔`}`) and TemplateHead↔TemplateTail
        /// in a single O(N) pass so context lookup is blazing fast.
        /// </summary>
        public static int[] BuildBracketMap(List<JsToken> tokens)
        {
            int n = tokens.Count;
            var map = new int[n];
            for (int i = 0; i < n; i++) map[i] = -1;
            var stack = new Stack<int>(64);
            for (int i = 0; i < n; i++)
            {
                var t = tokens[i];
                if (t.Kind == JsTokenKind.Punctuator)
                {
                    if (t.Raw == "(" || t.Raw == "[" || t.Raw == "{")
                    {
                        stack.Push(i);
                    }
                    else if ((t.Raw == ")" || t.Raw == "]" || t.Raw == "}") && stack.Count > 0)
                    {
                        int open = stack.Pop();
                        map[open] = i;
                        map[i] = open;
                    }
                }
                else if (t.Kind == JsTokenKind.TemplateHead)
                {
                    stack.Push(i);
                }
                else if (t.Kind == JsTokenKind.TemplateTail && stack.Count > 0)
                {
                    int open = stack.Pop();
                    map[open] = i;
                    map[i] = open;
                }
            }
            return map;
        }

        public static TokenContext Classify(List<JsToken> tokens, int[] bracketMap, int idx, int endIdx)
        {
            var ctx = new TokenContext { IsForbidden = false, Role = "expr" };
            int n = tokens.Count;

            // Check tagged template literal: identifier / `)` / `]` right before TemplateHead or NoSubTemplate
            var tok = tokens[idx];
            if ((tok.Kind == JsTokenKind.TemplateHead || tok.Kind == JsTokenKind.NoSubTemplate) && idx > 0)
            {
                var prev = tokens[idx - 1];
                if (prev.Kind == JsTokenKind.Identifier || (prev.Kind == JsTokenKind.Punctuator && (prev.Raw == ")" || prev.Raw == "]")))
                {
                    ctx.IsForbidden = true;
                    return ctx;
                }
            }

            // Immediate left & right token checks
            bool hasPrev = idx > 0;
            bool hasNext = endIdx + 1 < n;
            JsToken prevTok = hasPrev ? tokens[idx - 1] : default(JsToken);
            JsToken nextTok = hasNext ? tokens[endIdx + 1] : default(JsToken);

            // 'use strict' or standalone directive
            if (tok.Kind == JsTokenKind.String && tok.Value == "use strict")
            {
                ctx.IsForbidden = true;
                return ctx;
            }

            // Object property key: `{ "foo": ... }` or `, "foo": ...` (careful: NOT ternary `cond ? "foo" : "bar"`!)
            if (hasNext && nextTok.Kind == JsTokenKind.Punctuator && nextTok.Raw == ":")
            {
                if (hasPrev && prevTok.Kind == JsTokenKind.Punctuator && (prevTok.Raw == "{" || prevTok.Raw == ","))
                {
                    ctx.IsForbidden = true;
                    return ctx;
                }
                if (hasPrev && (prevTok.Kind == JsTokenKind.Keyword || prevTok.Kind == JsTokenKind.Identifier) && prevTok.Raw == "case")
                {
                    ctx.IsForbidden = true;
                    return ctx;
                }
            }

            // Switch case `"foo":`
            if (hasPrev && prevTok.Raw == "case")
            {
                ctx.IsForbidden = true;
                return ctx;
            }

            // Computed member access: `obj["foo"]`
            if (hasPrev && hasNext && prevTok.Raw == "[" && nextTok.Raw == "]")
            {
                if (idx >= 2)
                {
                    var beforeBracket = tokens[idx - 2];
                    if (beforeBracket.Kind == JsTokenKind.Identifier || beforeBracket.Raw == ")" || beforeBracket.Raw == "]")
                    {
                        ctx.IsForbidden = true;
                        return ctx;
                    }
                }
            }

            // Direct equality / inequality comparisons or `in` / `instanceof`
            if (hasPrev && prevTok.Kind == JsTokenKind.Punctuator && ComparisonOps.Contains(prevTok.Raw))
            {
                ctx.IsForbidden = true;
                return ctx;
            }
            if (hasNext && nextTok.Kind == JsTokenKind.Punctuator && ComparisonOps.Contains(nextTok.Raw))
            {
                ctx.IsForbidden = true;
                return ctx;
            }
            if (hasNext && nextTok.Kind == JsTokenKind.Keyword && (nextTok.Raw == "in" || nextTok.Raw == "instanceof"))
            {
                ctx.IsForbidden = true;
                return ctx;
            }
            // import / export ... from "..."
            if (hasPrev && (prevTok.Raw == "from" || prevTok.Raw == "import"))
            {
                ctx.IsForbidden = true;
                return ctx;
            }

            // Walk backward to find enclosing container (`{`, `(`, `[`) or property key `key:`
            int scan = idx - 1;
            int ternaryDepth = 0;
            int commaCountBeforeInCall = 0;
            int enclosingOpen = -1;

            while (scan >= 0)
            {
                var st = tokens[scan];
                if (st.Kind == JsTokenKind.Punctuator)
                {
                    if (st.Raw == ")" || st.Raw == "]" || st.Raw == "}")
                    {
                        int open = bracketMap[scan];
                        if (open >= 0) { scan = open - 1; continue; }
                        break;
                    }
                    if (st.Raw == "(" || st.Raw == "[" || st.Raw == "{")
                    {
                        enclosingOpen = scan;
                        break;
                    }
                    if (st.Raw == ";")
                    {
                        break;
                    }
                    if (st.Raw == ":")
                    {
                        // Determine if this `:` is a ternary colon or an object property key colon!
                        if (ternaryDepth > 0)
                        {
                            ternaryDepth--;
                            scan--;
                            continue;
                        }
                        // Check if this is `propName:` inside an object literal
                        if (scan > 0)
                        {
                            var keyTok = tokens[scan - 1];
                            bool isPropKey = (keyTok.Kind == JsTokenKind.Identifier || keyTok.Kind == JsTokenKind.Keyword || keyTok.Kind == JsTokenKind.String);
                            bool precededByObjBoundary = (scan - 2 < 0) || tokens[scan - 2].Raw == "{" || tokens[scan - 2].Raw == ",";
                            if (isPropKey && precededByObjBoundary)
                            {
                                string prop = keyTok.Kind == JsTokenKind.String ? keyTok.Value : keyTok.Raw;
                                if (prop != null && (prop.StartsWith("data-", StringComparison.Ordinal) || ForbiddenPropNames.Contains(prop)))
                                {
                                    ctx.IsForbidden = true;
                                    return ctx;
                                }
                                ctx.PropName = prop;
                                ctx.Role = "prop:" + prop;
                                break;
                            }
                        }
                        // Otherwise likely ternary else-branch colon — increment to skip up to matching `?`
                        ternaryDepth++;
                        scan--;
                        continue;
                    }
                    if (st.Raw == "?")
                    {
                        if (ternaryDepth > 0) ternaryDepth--;
                        scan--;
                        continue;
                    }
                    if (st.Raw == ",")
                    {
                        if (ternaryDepth == 0) commaCountBeforeInCall++;
                        scan--;
                        continue;
                    }
                    if (st.Raw == "=")
                    {
                        // Check `x.className = "..."`
                        if (scan >= 2 && tokens[scan - 1].Kind == JsTokenKind.Identifier && tokens[scan - 2].Raw == ".")
                        {
                            string prop = tokens[scan - 1].Raw;
                            if (ForbiddenPropNames.Contains(prop))
                            {
                                ctx.IsForbidden = true;
                                return ctx;
                            }
                            if (SafeUiPropNames.Contains(prop))
                            {
                                ctx.PropName = prop;
                                ctx.Role = "prop:" + prop;
                            }
                        }
                        break;
                    }
                }
                else if (st.Kind == JsTokenKind.TemplateTail)
                {
                    int open = bracketMap[scan];
                    if (open >= 0) { scan = open - 1; continue; }
                    break;
                }
                else if (st.Kind == JsTokenKind.TemplateHead || st.Kind == JsTokenKind.TemplateMiddle)
                {
                    break;
                }
                else if (st.Kind == JsTokenKind.Keyword && (st.Raw == "return" || st.Raw == "throw" || st.Raw == "case"))
                {
                    break;
                }
                scan--;
            }

            // Inspect enclosing `(` (function call) or `[` (array inside call/prop)
            if (enclosingOpen >= 0)
            {
                var openTok = tokens[enclosingOpen];
                if (openTok.Raw == "(" && enclosingOpen > 0)
                {
                    InspectCall(tokens, bracketMap, enclosingOpen, idx, commaCountBeforeInCall, ref ctx);
                    if (ctx.IsForbidden) return ctx;
                }
                else if (openTok.Raw == "[" && enclosingOpen > 0)
                {
                    // Check `prop: [...]`
                    if (tokens[enclosingOpen - 1].Raw == ":" && enclosingOpen >= 2)
                    {
                        var keyTok = tokens[enclosingOpen - 2];
                        string prop = keyTok.Kind == JsTokenKind.String ? keyTok.Value : keyTok.Raw;
                        if (prop != null)
                        {
                            if (ForbiddenPropNames.Contains(prop)) { ctx.IsForbidden = true; return ctx; }
                            if (SafeUiPropNames.Contains(prop)) { ctx.PropName = prop; ctx.Role = "prop:" + prop; }
                        }
                    }
                    // Check `git([...])` / `console.log([...])`
                    else if (tokens[enclosingOpen - 1].Raw == "(" && enclosingOpen >= 2)
                    {
                        if (IsForbiddenCallOpen(tokens, enclosingOpen - 1))
                        {
                            ctx.IsForbidden = true;
                            return ctx;
                        }
                    }
                }
            }

            // Quick ancestor log/assert check (up to 4 enclosing calls)
            int ancScan = idx - 1;
            int checks = 0;
            while (ancScan > 0 && checks < 4)
            {
                var st = tokens[ancScan];
                if (st.Raw == ")" || st.Raw == "]" || st.Raw == "}")
                {
                    int open = bracketMap[ancScan];
                    if (open >= 0) { ancScan = open - 1; continue; }
                    break;
                }
                if (st.Kind == JsTokenKind.TemplateTail)
                {
                    int open = bracketMap[ancScan];
                    if (open >= 0) { ancScan = open - 1; continue; }
                    break;
                }
                if (st.Raw == ";") break;
                if (st.Raw == "(")
                {
                    checks++;
                    if (IsLogOrAssertCall(tokens, ancScan))
                    {
                        ctx.IsForbidden = true;
                        return ctx;
                    }
                }
                ancScan--;
            }

            return ctx;
        }

        private static void InspectCall(List<JsToken> tokens, int[] bracketMap, int openParenIdx, int tokIdx, int argIndex, ref TokenContext ctx)
        {
            var callee = tokens[openParenIdx - 1];
            string method = callee.Kind == JsTokenKind.Identifier ? callee.Raw : null;
            string obj = null;
            if (method != null && openParenIdx >= 3 && tokens[openParenIdx - 2].Raw == ".")
            {
                var objTok = tokens[openParenIdx - 3];
                if (objTok.Kind == JsTokenKind.Identifier) obj = objTok.Raw;
            }

            if (method == "createElement")
            {
                if (argIndex == 0)
                {
                    ctx.IsForbidden = true; // HTML tag name e.g. "div", "span"
                    return;
                }
                if (argIndex >= 2)
                {
                    ctx.Role = "jsx:child";
                    int closeParen = bracketMap[openParenIdx];
                    if (closeParen > openParenIdx)
                    {
                        FindCreateElementSiblingLiterals(tokens, bracketMap, openParenIdx, closeParen, tokIdx, out ctx.PrevLit, out ctx.NextLit);
                    }
                }
                return;
            }

            if (obj != null && ForbiddenCalleeObjects.Contains(obj))
            {
                ctx.IsForbidden = true;
                return;
            }
            if (method != null && ForbiddenCallMethods.Contains(method))
            {
                ctx.IsForbidden = true;
                return;
            }
        }

        private static bool IsForbiddenCallOpen(List<JsToken> tokens, int openParenIdx)
        {
            if (openParenIdx <= 0) return false;
            var callee = tokens[openParenIdx - 1];
            string method = callee.Kind == JsTokenKind.Identifier ? callee.Raw : null;
            if (method == null) return false;
            if (openParenIdx >= 3 && tokens[openParenIdx - 2].Raw == ".")
            {
                var objTok = tokens[openParenIdx - 3];
                if (objTok.Kind == JsTokenKind.Identifier && ForbiddenCalleeObjects.Contains(objTok.Raw))
                    return true;
            }
            return ForbiddenCallMethods.Contains(method);
        }

        private static bool IsLogOrAssertCall(List<JsToken> tokens, int openParenIdx)
        {
            if (openParenIdx <= 0) return false;
            var callee = tokens[openParenIdx - 1];
            if (callee.Kind != JsTokenKind.Identifier) return false;
            string m = callee.Raw;
            if (m == "assertNever" || m == "fatalError" || m == "equal") return true;
            if (openParenIdx >= 3 && tokens[openParenIdx - 2].Raw == ".")
            {
                var obj = tokens[openParenIdx - 3];
                if (obj.Kind == JsTokenKind.Identifier && (obj.Raw == "console" || obj.Raw == "log"))
                {
                    return m == "log" || m == "info" || m == "warn" || m == "error" || m == "debug" || m == "trace";
                }
            }
            return false;
        }

        private static void FindCreateElementSiblingLiterals(
            List<JsToken> tokens, int[] bracketMap, int openParen, int closeParen, int targetIdx,
            out string prevLit, out string nextLit)
        {
            prevLit = null;
            nextLit = null;

            // Walk top-level arguments of createElement(tag, props, arg2, arg3, ...)
            int argStart = openParen + 1;
            int argNum = 0;
            int i = openParen + 1;
            while (i <= closeParen)
            {
                bool atEnd = (i == closeParen) || (tokens[i].Raw == ",");
                if (atEnd)
                {
                    if (argNum >= 2)
                    {
                        bool isSingleStringArg = (i - argStart == 1) && (tokens[argStart].Kind == JsTokenKind.String || tokens[argStart].Kind == JsTokenKind.NoSubTemplate);
                        if (isSingleStringArg && argStart != targetIdx)
                        {
                            string v = tokens[argStart].Value;
                            if (!string.IsNullOrWhiteSpace(v))
                            {
                                if (argStart < targetIdx) prevLit = v;
                                else if (nextLit == null && argStart > targetIdx) nextLit = v;
                            }
                        }
                    }
                    argNum++;
                    argStart = i + 1;
                    i++;
                    continue;
                }
                var t = tokens[i];
                if (t.Raw == "(" || t.Raw == "[" || t.Raw == "{" || t.Kind == JsTokenKind.TemplateHead)
                {
                    int close = bracketMap[i];
                    if (close > i) { i = close + 1; continue; }
                }
                i++;
            }
        }

        public static bool IsSafeSvgPath(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length < 10) return false;
            char c0 = value[0];
            if (c0 != 'M' && c0 != 'm') return false;
            bool hasDigit = false, hasCmd = false;
            for (int i = 1; i < value.Length; i++)
            {
                char c = value[i];
                if (c >= '0' && c <= '9') { hasDigit = true; continue; }
                if (c == ' ' || c == ',' || c == '.' || c == '-' || c == '+' || c == '\t' || c == '\n') continue;
                if ("MmZzLlHhVvCcSsQqTtAaEe".IndexOf(c) >= 0) { hasCmd = true; continue; }
                return false;
            }
            return hasDigit && hasCmd;
        }
    }
}
