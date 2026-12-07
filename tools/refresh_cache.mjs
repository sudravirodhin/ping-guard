#!/usr/bin/env node
/**
 * Self-contained generator for .cache/codebase_index.md (zero external dependencies).
 * Scans top-level PowerShell scripts and src/** C# files, honoring .ignore rules.
 */
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const SOURCE_EXTS = new Set(['.cs', '.ps1']);
const SKIP_DIRS = new Set([
  '.git', '.hg', '.svn', '.cache', 'node_modules', 'target', 'dist', 'build',
  'out', '.next', '.venv', 'venv', '__pycache__', 'bin', 'obj',
]);
const HELPER_PATH_HINT = /(?:^|\/)(?:utils?|helpers?|shared|common|lib|config\w*|wpn\w*|win32\w*|sound\w*|chrome\w*)(?:\/|_|\.)/i;
const LIFECYCLE_EXPORTS = new Set([
  'init', 'setup', 'reset', 'clear', 'create', 'destroy', 'show', 'hide',
  'toggle', 'update', 'tick', 'sync', 'render', 'draw', 'main', 'new',
  'dispose', 'start', 'clone',
]);

const CS_TYPE_RE = /^\s*(?:(?:public|internal|private|protected)\s+)?(?:(?:static|sealed|abstract|partial)\s+)*(?:class|struct|enum|interface)\s+([A-Za-z_]\w*)\b/;
const CS_METHOD_RE = /^\s*(?:public|internal|private|protected)\s+(?:(?:static|override|virtual|sealed|new|async|readonly)\s+)*(?:[\w<>\[\],.?]+\s+)+([A-Za-z_]\w*)\s*\(/;
const CS_SKIP_NAMES = new Set([
  'if', 'for', 'foreach', 'while', 'switch', 'catch', 'lock',
  'using', 'delegate', 'return', 'throw', 'sizeof', 'typeof', 'new',
]);
const PS_SYM_RE = /^\s*function\s+([A-Za-z_][\w-]*)\b/;

function parseArgs(argv) {
  const defaultRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
  const opts = { root: defaultRoot, out: '', maxBytes: 8000 };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--root' && i + 1 < argv.length) opts.root = path.resolve(argv[++i]);
    else if (a === '--out' && i + 1 < argv.length) opts.out = path.resolve(argv[++i]);
    else if (a === '--max-bytes' && i + 1 < argv.length) opts.maxBytes = Math.max(1024, parseInt(argv[++i], 10) || 8000);
  }
  if (!opts.out) opts.out = path.join(opts.root, '.cache', 'codebase_index.md');
  return opts;
}

function loadIgnoreGlobs(root) {
  const p = path.join(root, '.ignore');
  if (!fs.existsSync(p)) return [];
  const rules = [];
  for (const raw of fs.readFileSync(p, 'utf8').split(/\r?\n/)) {
    const s = raw.trim().replace(/\/+$/, '');
    if (s && !s.startsWith('#')) rules.push(s);
  }
  return rules;
}

function globToRegex(glob) {
  const esc = glob.replace(/[.+^${}()|[\]\\]/g, '\\$&').replace(/\*/g, '.*').replace(/\?/g, '.');
  return new RegExp(`^${esc}$`, 'i');
}

function isExcluded(rel, rules) {
  const base = path.basename(rel);
  const lowRel = rel.toLowerCase();
  for (const rule of rules) {
    const r = rule.toLowerCase();
    if (lowRel === r || lowRel.startsWith(`${r}/`)) return true;
    const re = globToRegex(rule);
    if (re.test(rel) || re.test(base)) return true;
  }
  return false;
}

function extractModuleInfo(filePath, ext) {
  let text;
  try {
    text = fs.readFileSync(filePath, 'utf8');
  } catch {
    return { loc: 0, syms: [] };
  }
  const lines = text.split(/\r?\n/);
  if (lines.length > 0 && lines[lines.length - 1] === '') lines.pop();

  const syms = [];
  const seen = new Set();
  for (let idx = 0; idx < lines.length; idx++) {
    const raw = lines[idx];
    const s = raw.trim();
    if (!s || s.startsWith('//') || s.startsWith('#') || s.startsWith('/*') || s.startsWith('[')) {
      continue;
    }
    let name = null;
    if (ext === '.cs') {
      if (s.includes(' extern ')) continue;
      const mt = CS_TYPE_RE.exec(raw);
      if (mt) {
        name = mt[1];
      } else {
        const mm = CS_METHOD_RE.exec(raw);
        if (mm && !CS_SKIP_NAMES.has(mm[1]) && !s.endsWith(';')) {
          name = mm[1];
        }
      }
    } else if (ext === '.ps1') {
      const mp = PS_SYM_RE.exec(raw);
      if (mp) name = mp[1];
    }

    if (name && !seen.has(name)) {
      seen.add(name);
      syms.push([name, idx + 1]);
    }
  }
  return { loc: lines.length, syms };
}

function collectModules(root, ignores) {
  const modules = [];
  const seen = new Set();

  for (const entry of fs.readdirSync(root, { withFileTypes: true }).sort((a, b) => a.name.localeCompare(b.name))) {
    if (!entry.isFile()) continue;
    const ext = path.extname(entry.name).toLowerCase();
    if (ext !== '.ps1') continue;
    const rel = entry.name;
    if (isExcluded(rel, ignores)) continue;
    const full = path.join(root, entry.name);
    seen.add(full);
    const info = extractModuleInfo(full, ext);
    modules.push({ rel, loc: info.loc, syms: info.syms });
  }

  const srcDir = path.join(root, 'src');
  if (fs.existsSync(srcDir) && fs.statSync(srcDir).isDirectory()) {
    const walk = (dir) => {
      const entries = fs.readdirSync(dir, { withFileTypes: true }).sort((a, b) => a.name.localeCompare(b.name));
      for (const entry of entries) {
        if (entry.isDirectory()) {
          if (!SKIP_DIRS.has(entry.name) && !entry.name.startsWith('.')) {
            walk(path.join(dir, entry.name));
          }
          continue;
        }
        if (!entry.isFile()) continue;
        const ext = path.extname(entry.name).toLowerCase();
        if (!SOURCE_EXTS.has(ext)) continue;
        const full = path.join(dir, entry.name);
        if (seen.has(full)) continue;
        const rel = path.relative(root, full).replace(/\\/g, '/');
        if (isExcluded(rel, ignores)) continue;
        seen.add(full);
        const info = extractModuleInfo(full, ext);
        modules.push({ rel, loc: info.loc, syms: info.syms });
      }
    };
    walk(srcDir);
  }

  modules.sort((a, b) => a.rel.localeCompare(b.rel));
  return modules;
}

function formatModuleLine(mod, maxPerMod) {
  if (mod.syms.length === 0) return `- \`${mod.rel}\` (${mod.loc}L)`;
  let fmt = mod.syms.slice(0, maxPerMod).map(([s, ln]) => `\`${s}:${ln}\``).join(', ');
  if (mod.syms.length > maxPerMod) fmt += ` *(+${mod.syms.length - maxPerMod})*`;
  return `- \`${mod.rel}\` (${mod.loc}L): ${fmt}`;
}

function renderMarkdown(modules, maxPerMod, maxDups) {
  let totalLoc = 0;
  const helpers = [];
  const bareMap = new Map();

  for (const mod of modules) {
    totalLoc += mod.loc;
    if (HELPER_PATH_HINT.test(mod.rel) && mod.syms.length > 0) helpers.push(mod);
    for (const [sym, ln] of mod.syms) {
      const bare = sym.split('.').pop()?.split(':').pop() || sym;
      if (bare.length >= 4 && !LIFECYCLE_EXPORTS.has(bare.toLowerCase())) {
        const list = bareMap.get(bare) || [];
        list.push({ rel: mod.rel, ln });
        bareMap.set(bare, list);
      }
    }
  }

  const dups = [];
  for (const [sym, locs] of bareMap.entries()) {
    const distinct = new Set(locs.map((l) => l.rel)).size;
    if (distinct >= 2) dups.push({ count: distinct, sym, locs });
  }
  dups.sort((a, b) => (b.count - a.count) || a.sym.toLowerCase().localeCompare(b.sym.toLowerCase()));

  const lines = [
    '# Codebase Index',
    `Auto-generated map of \`${modules.length}\` source files (${totalLoc.toLocaleString('en-US')} LOC). Read target \`sym:Line\` slices instead of whole files; reuse **Shared Helpers** before adding new utilities.`,
    '',
    '## 1. Shared Helpers & Canonical Utilities',
  ];

  if (helpers.length === 0) {
    lines.push('- *(none matched helper/config/wpn/win32/sound paths)*');
  } else {
    for (const mod of helpers) lines.push(formatModuleLine(mod, maxPerMod));
  }

  lines.push('');
  lines.push('## 2. Duplicate Symbol Radar (Consolidation Candidates)');
  if (dups.length === 0) {
    lines.push('- *(no non-lifecycle cross-module symbol duplicates detected)*');
  } else {
    for (const d of dups.slice(0, maxDups)) {
      let locStr = d.locs.slice(0, 4).map((l) => `\`${l.rel}:${l.ln}\``).join(', ');
      if (d.locs.length > 4) locStr += ` (+${d.locs.length - 4})`;
      lines.push(`- \`${d.sym}\` (${d.count}x): ${locStr}`);
    }
  }

  lines.push('');
  lines.push('## 3. Module Map');
  for (const mod of modules) lines.push(formatModuleLine(mod, maxPerMod));
  return `${lines.join('\n')}\n`;
}

function main() {
  const args = parseArgs(process.argv.slice(2));
  if (!fs.existsSync(args.root) || !fs.statSync(args.root).isDirectory()) {
    console.error(`Error: root not found: ${args.root}`);
    process.exit(1);
  }

  const ignores = loadIgnoreGlobs(args.root);
  const modules = collectModules(args.root, ignores);
  let md = '';
  for (const [capSyms, capDups] of [[20, 15], [12, 12], [8, 10], [5, 8], [3, 6]]) {
    md = renderMarkdown(modules, capSyms, capDups);
    if (Buffer.byteLength(md, 'utf8') <= args.maxBytes) break;
  }

  fs.mkdirSync(path.dirname(args.out), { recursive: true });
  fs.writeFileSync(args.out, md, 'utf8');
  const bytes = fs.statSync(args.out).size;
  console.log(`Wrote ${args.out} (${bytes} bytes / ~${Math.ceil(bytes / 4)} tok, ${modules.length} modules)`);
  if (bytes > args.maxBytes) {
    console.error(`Warning: ${bytes} bytes exceeds --max-bytes=${args.maxBytes}.`);
  }
}

main();
