// Shared AST / syntactic safety filters aligned with C# ContextClassifier.cs

export const FORBIDDEN_PROP_NAMES = new Set([
  'className', 'class', 'id', 'type', 'name', 'role', 'key', 'ref',
  'href', 'src', 'method', 'encoding', 'event', 'actionType',
  'accelerator', 'icon', 'symbol', 'htmlFor', 'autoComplete',
  'target', 'rel', 'kind', 'path', 'command', 'viewBox', 'd', 'fill',
  'stroke', 'transform', 'xmlns', 'contentType', 'accept', 'pattern',
  'inputMode', 'dir', 'slot', 'style', 'scope', 'headers', 'color',
  'variant', 'size', 'position', 'align', 'orientation', 'placement',
  'foldoutStyle', 'ariaControls', 'ariaDescribedBy', 'ariaLabelledBy',
  'ariaOwns', 'ariaLive', 'ariaCurrent', 'ariaHasPopup', 'ariaExpanded',
  'ariaSelected', 'ariaChecked', 'ariaPressed', 'ariaHidden',
  'ariaKeyShortcuts', 'ariaRoleDescription', 'tabIndex', 'mode',
  'clickAction', 'menuId', 'eventName', 'metric', 'category', 'source',
  'channel', 'ipcChannel', 'protocol', 'hostname', 'endpoint',
  'fontFamily', 'fontWeight', 'display', 'cursor', 'overflow',
  'background', 'backgroundColor', 'borderColor', 'textAlign',
  'width', 'height', 'top', 'left', 'right', 'bottom', 'gridArea',
  'code', 'status', 'state', 'reason', 'gitError', 'errorType',
  'shell', 'editor', 'bundleID', 'registryKey', 'exeName',
  'env', 'cwd', 'stdio', 'signal', 'hash', 'sha', 'oid', 'refName',
  'branchType', 'checkoutType', 'operation', 'step', 'theme', 'testId',
  'dataTestId', 'spellCheck', 'wrap', 'resize', 'preload', 'sandbox',
  'mimeType', 'extension', 'ext', 'format', 'locale', 'lang',
  'algorithm', 'digest', 'scheme', 'header', 'authorization',
  'userAgent', 'platform', 'arch', 'os', 'flavor', 'group',
  'filter', 'sort', 'order', 'direction', 'unit', 'behavior',
  'block', 'inline', 'effectAllowed', 'dropEffect', 'tagName',
  'attribute', 'selector', 'namespace', 'prefix', 'suffix', 'token',
  'permission', 'visibility', 'mergeMethod', 'rebaseAction',
  'model', 'provider', 'providerType', 'toolName', 'permissionKind',
  'finishReason', 'stopReason', 'apiVersion', 'baseUrl', 'url',
]);

export const UI_PROP_NAMES = new Set([
  'label', 'title', 'description', 'placeholder', 'tooltip', 'ariaLabel',
  'aria-label', 'ariaDescription', 'aria-description', 'ariaValueText',
  'aria-valuetext', 'okButtonText', 'okButtonTitle', 'cancelButtonText',
  'cancelButtonTitle', 'confirmButtonText', 'dismissButtonText',
  'buttonText', 'buttonLabel', 'heading', 'subheading', 'message',
  'detail', 'details', 'emptyText', 'emptyMessage', 'text', 'caption',
  'alt', 'altText', 'summary', 'subtitle', 'header', 'footer',
  'helpText', 'helperText', 'hint', 'errorMessage', 'warningMessage',
  'infoMessage', 'bannerText', 'linkText', 'actionLabel', 'actionText',
  'secondaryButtonText', 'primaryButtonText', 'submitLabel',
  'closeLabel', 'openLabel', 'badgeText', 'statusText', 'progressText',
  'displayName', 'friendlyName', 'shortDescription', 'longDescription',
  'body', 'buttons', 'checkboxLabel', 'defaultLabel', 'disabledTooltip',
  'accessibleLabel', 'accessibleTitle', 'screenReaderText', 'srText',
  'ariaLabelPrefix', 'tooltipText', 'noResultsText', 'loadingText',
  'searchPlaceholder', 'filterPlaceholder', 'inputLabel', 'legend',
]);

export const FORBIDDEN_CALL_METHODS = new Set([
  'require', 'querySelector', 'querySelectorAll', 'getElementById',
  'getElementsByClassName', 'getElementsByTagName', 'closest', 'matches',
  'addEventListener', 'removeEventListener', 'dispatchEvent',
  'getAttribute', 'setAttribute', 'removeAttribute', 'hasAttribute',
  'createElementNS', 'getPropertyValue', 'setProperty',
  'send', 'sendSync', 'invoke', 'handle', 'removeHandler', 'on', 'once', 'off', 'emit', 'removeListener',
  'startsWith', 'endsWith', 'includes', 'indexOf', 'lastIndexOf', 'split', 'match', 'exec', 'test', 'search',
  'getItem', 'setItem', 'removeItem', 'getHeader', 'setHeader', 'append',
  'debug', 'trace', 'info', 'warn', 'log', 'error',
  'equal', 'strictEqual', 'notEqual', 'ok', 'assert', 'invariant',
  'git', 'spawn', 'execFile', 'execFileSync', 'spawnSync',
  'readFile', 'writeFile', 'readFileSync', 'writeFileSync', 'stat', 'unlink', 'mkdir', 'readdir', 'access',
  'join', 'resolve', 'relative', 'basename', 'dirname', 'extname',
  'getConfigValue', 'setConfigValue', 'removeConfigValue', 'getGlobalConfigValue', 'setGlobalConfigValue',
  'add', 'delete', 'has', 'get', 'set',
  'record', 'increment', 'track', 'incrementMetric', 'sendStats',
  'parse', 'stringify', 'defineProperty', 'createHash',
  'fromCharCode', 'encodeURIComponent', 'decodeURIComponent',
  'openExternal', 'showItemInFolder',
  'focus', 'blur', 'measure', 'mark',
  'replace', 'replaceAll',
]);

export const FORBIDDEN_CALLEE_OBJECTS = new Set([
  'console', 'log', 'ipcRenderer', 'ipcMain', 'localStorage', 'sessionStorage',
  'document', 'classList', 'style', 'path', 'fs', 'crypto', 'Buffer',
  'RegExp', 'Object', 'Reflect', 'Symbol', 'Intl', 'Math', 'JSON',
  'process', 'os', 'net', 'http', 'https', 'url', 'zlib', 'child_process',
  'perf', 'performance', 'telemetry', 'metrics',
]);

// Paths that are strictly non-UI internals (git stdout parsers, protocol, logging, stats, octicons SVG data, markdown filters)
export const SKIP_SOURCE_PATTERNS = [
  /^ui\/octicons\/octicons\.generated\.ts$/,
  /^ui\/copilot-animation\/sprites\//,
  /^lib\/logging\//,
  /^lib\/stats\//,
  /^lib\/databases\//,
  /^lib\/feature-flag\.ts$/,
  /^lib\/git\/authentication\.ts$/,
  /^lib\/git\/config\.ts$/,
  /^lib\/git\/for-each-ref\.ts$/,
  /^lib\/git\/log\.ts$/,
  /^lib\/git\/ls-files\.ts$/,
  /^lib\/git\/reflog\.ts$/,
  /^lib\/git\/refs\.ts$/,
  /^lib\/git\/rev-list\.ts$/,
  /^lib\/git\/rev-parse\.ts$/,
  /^lib\/git\/show\.ts$/,
  /^lib\/git\/status-parser\.ts$/,
  /^lib\/git\/var\.ts$/,
  /^lib\/git\/interpret-trailers\.ts$/,
  /^lib\/git\/lfs\.ts$/,
  /^lib\/git\/diff-index\.ts$/,
  /^lib\/git\/diff-check\.ts$/,
  /^lib\/git\/assisted-commit\/git\.ts$/,
  /^lib\/diff-parser\.ts$/,
  /^lib\/status-parser\.ts$/,
  /^lib\/patch-formatter\.ts$/,
  /^lib\/parse-app-url\.ts$/,
  /^lib\/parse-pac-string\.ts$/,
  /^lib\/remote-parsing\.ts$/,
  /^lib\/ssh\//,
  /^lib\/trampoline\//,
  /^lib\/menu-update\.ts$/,
  /^lib\/editors\/win32\.ts$/,
  /^lib\/editors\/darwin\.ts$/,
  /^lib\/editors\/linux\.ts$/,
  /^lib\/shells\/win32\.ts$/,
  /^lib\/shells\/darwin\.ts$/,
  /^lib\/shells\/linux\.ts$/,
  /^lib\/registry\.ts$/,
  /^lib\/uuid\.ts$/,
  /^lib\/sanitize-branch\.ts$/,
  /^lib\/sanitize-file-name\.ts$/,
  /^lib\/crypto/,
  /^lib\/highlighter\//,
  /^lib\/markdown-filters\//,
  /^lib\/copilot\/.*telemetry/i,
  /^lib\/assisted-commit\/metrics\.ts$/,
  /^models\/(?!app-menu\.ts$)/,
  /^main-process\/squirrel-updater\.ts$/,
  /^main-process\/registry\.ts$/,
  /^main-process\/shell-env/,
];

// Technical/non-UI literal heuristic (only used during extraction to keep candidate list clean; NOT used to discard explicit scoped rules!)
export function isLikelyNonUiLiteral(str, propName, role) {
  if (!str || typeof str !== 'string') return true;
  const trimmed = str.trim();
  if (trimmed.length === 0) return true;

  // Allow explicit UI punctuation fragments in JSX children (e.g. "?", ".", ",", " (", ")", ":")
  if (role === 'jsx:child' && /^[.,?!:;()[\]—–\-/'"“”‘’]+$/.test(trimmed)) {
    return !/[?!]/.test(trimmed); // extract '?' '!' fragments in JSX children so we can write ' 吗？'
  }

  // Must contain at least one Latin letter
  if (!/[A-Za-z]/.test(trimmed)) return true;

  // SVG path data strings
  if (/^[Mm][\d\s.,+\-eE]+[CcLlHhVvSsQqTtAaZz][\d\s.,+\-eECcLlHhVvSsQqTtAaZzMm]*$/.test(trimmed)) return true;

  // Pure URLs / schemes / emails / paths / CSS
  if (/^(https?:|mailto:|github-|x-github-|file:|data:|wss?:|ssh:|git@)/i.test(trimmed)) return true;
  if (/^(\/|\.\.?\/|~\/|[A-Za-z]:\\)/.test(trimmed)) return true;
  if (/^#[0-9a-fA-F]{3,8}$/.test(trimmed)) return true;
  if (/^\d+(\.\d+)?(px|em|rem|%|vh|vw|ms|s|deg|fr)$/.test(trimmed)) return true;
  if (/^--[a-z0-9-]+$/i.test(trimmed)) return true;
  if (/^(var|rgb|rgba|hsl|hsla|calc|url|translate|scale|rotate)\(/.test(trimmed)) return true;

  // Explicit high-confidence UI prop -> keep almost everything with letters!
  if (propName && UI_PROP_NAMES.has(propName)) {
    // Still skip pure single lowercase identifiers that look like enum keys
    if (/^[a-z][a-z0-9_-]*$/.test(trimmed) && !/^(ok|yes|no|all|none|off|on|auto|new|old|add|edit|open|save|copy|undo|redo|push|pull|sync|tags|more|less|back|next|done|skip|quit|exit|hide|show|view|help|file|find|diff|logs|beta|name|date|size|path|type|user|team|fork|star|code|docs|list|grid|tree|dark|light|system|custom|default|manual|cancel|close|retry|apply|reset|clear|fetch|clone|merge|stage|stash|split|prune|blame|watch|about|check|today|never|other|draft|ready|local|error|valid|clean|dirty|empty|lines|files|ahead|behind|commit|branch|rebase|squash|revert|delete|remove|rename|create|update|import|export|search|filter|select|copied|failed|passed|queued|active|recent|pinned|signed|public|author|remote|origin|status|review|closed|merged|issues|checks|emails|global|normal|always|prompt|github|manual|enable|reload|ignore|reveal|accept|reject|change|choose|browse|expand|finish|submit|switch|upload|verify|unstage|discard|history|changes|commits|archive|refresh|restore|restart|options|account|general|signing|network|desktop|copilot|summary|details|preview|compare|install|upgrade|publish|loading|pending|running|success|skipped|warning|unknown|minutes|seconds|deleted|renamed|updated|created|current|primary|comment|approve|decline|actions|secrets|private|commits|request|resolve|proceed|confirm|continue|settings|advanced|terminal|branches|conflict|stashing|fetching|updating|creating|deleting|renaming|cloning|pushing|pulling|merging|rebasing|ignoring|checking|optional|required|external|standard|override|remember|download|feedback|shortcuts|licenses|worktree|worktrees|stashes|amended|reverted|archived|unmerged|resolved|approved|outdated|modified|untracked|conflicted|repository|repositories|appearance|integration|integrations|description|preferences|accessibility|notifications|authentication|collaborators|troubleshooting)$/i.test(trimmed)) {
      return false; // still keep inside UI_PROP_NAMES to avoid missing anything!
    }
    return false;
  }

  // Skip single-token kebab-case / snake_case / SCREAMING_SNAKE / dot.case / camelCase identifiers
  if (/^[a-z][a-z0-9]*(-[a-z0-9]+)+$/.test(trimmed)) {
    // Keep known hyphenated English words / UI terms
    if (/^(co-author|cherry-pick|fast-forward|pre-commit|pre-push|auto-fetch|read-only|non-fast-forward|two-factor|single-sign-on|pull-request|self-signed|built-in|up-to-date|check-in|sign-in|sign-out|no-op|re-run|sub-module|in-progress|end-of-line|case-sensitive|line-by-line|side-by-side|step-by-step|follow-up|high-contrast|x-large|full-screen|multi-line|force-push|third-party|open-source|real-time|command-line|drop-down|pop-up|work-tree)$/i.test(trimmed)) {
      return false;
    }
    return true;
  }
  if (/^[a-z0-9]+(_[a-z0-9]+)+$/.test(trimmed)) return true;
  if (/^[A-Z0-9]+(_[A-Z0-9]+)+$/.test(trimmed)) return true;
  if (/^[a-z][a-zA-Z0-9]*\.[a-zA-Z0-9.]+$/.test(trimmed)) return true;
  if (/^--?[a-zA-Z0-9][\w-]*(=.*)?$/.test(trimmed)) return true; // CLI flags like --porcelain, -u
  if (/^refs\/(heads|remotes|tags)\b/.test(trimmed)) return true;
  if (/^(CmdOrCtrl|Ctrl|Alt|Shift|Command|Option|Super|Meta)\+[A-Za-z0-9+\-_=[\]\\;',./`]+$/.test(trimmed)) return true;
  if (/^(ArrowUp|ArrowDown|ArrowLeft|ArrowRight|Enter|Escape|Tab|Backspace|Space|PageUp|PageDown|Home|End|Delete)$/.test(trimmed) && role !== 'jsx:child') return true;
  if (/^application\/|^text\/|^image\/|^audio\/|^video\/|^multipart\//.test(trimmed)) return true;
  if (/^[0-9a-f]{7,40}$/i.test(trimmed)) return true; // hex / sha
  if (/^[a-z]{1,2}$/.test(trimmed) && role !== 'jsx:child') return true; // single/double lowercase non-JSX letters
  if (/^[A-Z][a-z]+([A-Z][a-z0-9]+)+$/.test(trimmed) && !/^(GitHub|PowerShell|JavaScript|TypeScript|VisualStudio|SublimeText|PhpStorm|WebStorm|PyCharm|IntelliJ|CodeMirror|AppData|OneDrive|BitBucket|GitLab|MacVim|Neovim|DevTools|WorkTree|ForcePush|PullRequest|CheckRun)/.test(trimmed) && role !== 'jsx:child') {
    return true; // PascalCase internal symbol outside JSX
  }
  if (/^[a-z]+[A-Z][a-zA-Z0-9]*$/.test(trimmed) && role !== 'jsx:child') return true; // camelCase
  if (/^\*?\.[a-zA-Z0-9]{1,10}$/.test(trimmed)) return true; // file extensions .ts .json .gitignore
  if (/^(utf-?8|utf-?16|ascii|latin1|base64|hex|binary|ucs2|win32|darwin|linux|x64|arm64|ia32)$/i.test(trimmed)) return true;
  if (/^(GET|POST|PUT|PATCH|DELETE|HEAD|OPTIONS)$/.test(trimmed)) return true;
  if (/^HKEY_|^SOFTWARE\\/.test(trimmed)) return true;
  if (/^[a-z]+:[a-z0-9_-]+$/i.test(trimmed) && !/^(Note|Tip|Error|Warning|Hint|Info|Status|Author|Branch|Commit|Remote|Path|File|Name|Email|Title|URL|Tag|SHA|Step|Total|Mode|Source|Target):/i.test(trimmed)) return true;
  if (trimmed === 'use strict' || trimmed === '__esModule' || trimmed === 'default' || trimmed === 'object' || trimmed === 'string' || trimmed === 'number' || trimmed === 'boolean' || trimmed === 'function' || trimmed === 'undefined') return true;
  if (/^[a-z0-9-]+(\s+[a-z0-9-]+)*$/.test(trimmed) && trimmed.includes('-') && trimmed.split(/\s+/).every(w => w.includes('-') || /^(is|has|no|btn|icon|dialog|row|col|item|list|header|footer|body|title|label|active|selected|disabled|focused|hidden|open|closed|small|large|primary|secondary|octicon|diff|commit|branch|repo|toolbar|banner|popover|menu|tab|panel|container|wrapper|content|section|group|field|input|button|link|text|badge|avatar|spinner|progress)$/.test(w)) && role !== 'jsx:child') {
    return true; // space-separated CSS class lists!
  }

  return false;
}

export function isUiPriorityFile(appFile) {
  if (!appFile) return false;
  return (
    appFile.startsWith('ui/') ||
    appFile.startsWith('main-process/menu/') ||
    appFile.startsWith('main-process/') ||
    appFile.startsWith('crash/') ||
    appFile.startsWith('cli/')
  );
}

export function classifyDomain(bundle, appFile) {
  if (bundle === 'main.js') return 'main';
  if (bundle === 'crash.js') return 'crash';
  if (bundle === 'cli.js' || bundle === '429.js') return 'cli-and-hooks';
  if (!appFile) return 'renderer-common';

  if (
    /copilot|assisted-commit|worktree|terminal-output|push-terminal/i.test(appFile)
  ) {
    return 'renderer-copilot-worktrees';
  }
  if (
    appFile.startsWith('ui/toolbar/') ||
    appFile.startsWith('ui/repositories-list/') ||
    appFile.startsWith('ui/clone-repository/') ||
    appFile.startsWith('ui/add-repository/') ||
    appFile.startsWith('ui/publish-repository/') ||
    appFile.startsWith('ui/move-repository/') ||
    appFile.startsWith('ui/remove-repository/') ||
    appFile.startsWith('ui/welcome/') ||
    appFile.startsWith('ui/tutorial/') ||
    appFile.startsWith('ui/blank-slate/') ||
    appFile.startsWith('ui/missing-repository') ||
    appFile.startsWith('ui/local-changes-overwritten') ||
    appFile.startsWith('ui/repository.tsx') ||
    appFile.startsWith('ui/app.tsx') ||
    appFile.startsWith('ui/window/') ||
    appFile.startsWith('ui/drag-elements/') ||
    appFile.startsWith('ui/create-fork/')
  ) {
    return 'renderer-toolbar-repos';
  }
  if (
    appFile.startsWith('ui/changes/') ||
    appFile.startsWith('ui/diff/') ||
    appFile.startsWith('ui/stashing/') ||
    appFile.startsWith('ui/discard-changes/') ||
    appFile.startsWith('ui/undo/') ||
    appFile.startsWith('ui/autocompletion/') ||
    appFile.startsWith('ui/lfs/') ||
    appFile.startsWith('ui/untrusted-server/') ||
    appFile.startsWith('ui/open-pull-request/')
  ) {
    return 'renderer-changes-diff';
  }
  if (
    appFile.startsWith('ui/branches/') ||
    appFile.startsWith('ui/history/') ||
    appFile.startsWith('ui/multi-commit-operation/') ||
    appFile.startsWith('ui/check-runs/') ||
    appFile.startsWith('ui/create-branch/') ||
    appFile.startsWith('ui/delete-branch/') ||
    appFile.startsWith('ui/rename-branch/') ||
    appFile.startsWith('ui/reset-to-commit/') ||
    appFile.startsWith('ui/create-tag/') ||
    appFile.startsWith('ui/delete-tag/') ||
    appFile.startsWith('ui/merge-conflicts/') ||
    appFile.startsWith('ui/rebase-conflicts/') ||
    appFile.startsWith('ui/cherry-pick') ||
    appFile.startsWith('ui/reorder') ||
    appFile.startsWith('ui/squash') ||
    appFile.startsWith('ui/abort-merge/') ||
    appFile.startsWith('ui/pull-request') ||
    appFile.startsWith('ui/fork-contribution-target') ||
    appFile.startsWith('ui/upstream-already-exists') ||
    appFile.startsWith('ui/push-needs-pull') ||
    appFile.startsWith('ui/force-push')
  ) {
    return 'renderer-branches-prs';
  }
  if (appFile.startsWith('ui/')) {
    return 'renderer-settings-dialogs';
  }
  return 'renderer-lib-errors';
}
