#!/usr/bin/env node
// 仓库一致性检查（跨平台，无第三方依赖）。
// 用法：node tests/check-consistency.mjs
// 退出码：0 通过；1 有失败项。

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { spawnSync } from 'node:child_process';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const errors = [];
const passes = [];
function check(name, fn) {
  try {
    const detail = fn();
    if (detail === false) errors.push(name);
    else passes.push(name + (typeof detail === 'string' && detail ? '（' + detail + '）' : ''));
  } catch (e) { errors.push(name + '：' + e.message); }
}
function read(rel) { return fs.readFileSync(path.join(root, rel), 'utf8'); }
function exists(rel) { return fs.existsSync(path.join(root, rel)); }
function assert(cond, msg) { if (!cond) throw new Error(msg); }

let app = {};
check('AppInfo 常量', () => {
  const src = read('src/AppInfo.cs');
  const exprs = {};
  for (const key of ['ProductName', 'Version', 'AssemblyVersion', 'ExeName', 'RepoOwner', 'RepoName', 'RepoUrl', 'DefaultCatalogUrl', 'DefaultUpdateApi', 'MutexName', 'ActivateEventName']) {
    const m = src.match(new RegExp('public const string ' + key + '\\s*=\\s*(.+);'));
    assert(m, '缺少常量 ' + key);
    exprs[key] = m[1].trim();
  }
  function resolve(expr, seen = new Set()) {
    const parts = [];
    let cur = '';
    let inStr = false, esc = false;
    for (const ch of expr) {
      if (inStr) {
        cur += ch;
        if (esc) esc = false;
        else if (ch === '\\') esc = true;
        else if (ch === '"') inStr = false;
      } else if (ch === '"') { inStr = true; cur += ch; }
      else if (ch === '+') { parts.push(cur.trim()); cur = ''; }
      else cur += ch;
    }
    parts.push(cur.trim());
    return parts.map(p => {
      if (p.startsWith('"')) return JSON.parse(p);
      assert(!seen.has(p) && exprs[p], '无法解析常量引用 ' + p);
      const next = new Set(seen); next.add(p);
      return resolve(exprs[p], next);
    }).join('');
  }
  for (const key of Object.keys(exprs)) app[key] = resolve(exprs[key]);
  const version = app.Version;
  const asm = app.AssemblyVersion;
  assert(/^\d+\.\d+\.\d+$/.test(version), 'Version 格式应为 x.y.z');
  assert(asm === version + '.0', 'AssemblyVersion 应为 Version + .0');
  assert(app.ExeName === 'SnowLumaConsole.exe', 'ExeName 应保持 SnowLumaConsole.exe');
  assert(app.RepoUrl === 'https://github.com/laiiv-art/qq-yangyu-console', 'RepoUrl 不符');
  assert(app.DefaultCatalogUrl.endsWith('/main/components.json'), 'DefaultCatalogUrl 不符');
  assert(app.DefaultUpdateApi.endsWith('/releases/latest'), 'DefaultUpdateApi 不符');
  const name = app.ProductName;
  assert(read('README.md').includes(name), 'README.md 缺少产品名');
  assert(read('使用说明.md').includes(name), '使用说明.md 缺少产品名');
  assert(read('使用说明.md').includes('v' + version), '使用说明.md 缺少当前版本号 v' + version);
  return 'v' + version + ' ' + name;
});

check('build.bat 与源文件列表一致', () => {
  const bat = read('build.bat');
  const srcFiles = fs.readdirSync(path.join(root, 'src')).filter(f => f.endsWith('.cs')).sort();
  assert(srcFiles.length >= 10, 'src 下源文件数量异常');
  for (const f of srcFiles) {
    assert(bat.includes('"%ROOT%src\\' + f + '"'), 'build.bat 缺少源文件 ' + f);
  }
  const listed = [...bat.matchAll(/%ROOT%src\\([A-Za-z0-9_.]+\.cs)/g)].map(m => m[1]);
  for (const f of listed) assert(srcFiles.includes(f), 'build.bat 引用了不存在的源文件 ' + f);
  assert(bat.includes('/win32manifest:"%ROOT%app.manifest"'), 'build.bat 未使用 app.manifest');
  assert(bat.includes('/resource:"%ROOT%components.json",SnowLuma.Components.json'), 'build.bat 未内嵌 components.json');
  assert(exists('app.manifest') && exists('app.config'), '缺少 app.manifest 或 app.config');
  assert(read('app.manifest').includes('PerMonitorV2'), 'app.manifest 缺少 PerMonitorV2');
  assert(read('app.config').includes('DpiAwareness'), 'app.config 缺少 DpiAwareness');
  return srcFiles.length + ' 个 .cs';
});

check('components.json 结构与校验值', () => {
  const manifest = JSON.parse(read('components.json'));
  assert(manifest.version === 1, 'version 应为 1');
  assert(/^\d{4}-\d{2}-\d{2}$/.test(manifest.updated), 'updated 应为 YYYY-MM-DD');
  assert(manifest.catalogUrl === app.DefaultCatalogUrl, 'catalogUrl 与 AppInfo.DefaultCatalogUrl 不一致');
  const comps = Array.isArray(manifest.components) ? manifest.components : [];
  assert(comps.length >= 5, '组件数量不足');
  const ids = new Set();
  const need = ['dsh', 'node', 'snowluma', 'surfcore', 'voice-pack'];
  for (const c of comps) {
    assert(c && typeof c.id === 'string' && /^[a-z0-9][a-z0-9-]*$/.test(c.id), '组件 id 不合法');
    assert(!ids.has(c.id), '组件 id 重复：' + c.id);
    ids.add(c.id);
    for (const f of ['name', 'role', 'version', 'license', 'installDir']) assert(typeof c[f] === 'string' && c[f].length > 0, c.id + ' 缺少 ' + f);
    assert(Array.isArray(c.expectFiles) && c.expectFiles.length > 0, c.id + ' 缺少 expectFiles');
    assert(['archive', 'installer', 'manual'].includes(c.kind), c.id + ' kind 不合法');
    if (c.kind === 'manual') {
      assert(/^https:\/\//.test(c.downloadPage || ''), c.id + ' 手动组件缺少 https downloadPage');
    } else {
      assert(/^https:\/\//.test(c.assetUrl || ''), c.id + ' 下载地址不是 https');
      const shaOk = typeof c.sha256 === 'string' && /^[0-9a-fA-F]{64}$/.test(c.sha256);
      const sha512Ok = typeof c.sha512 === 'string' && (/^[0-9a-fA-F]{128}$/.test(c.sha512) || /^[A-Za-z0-9+/=]{86,90}$/.test(c.sha512));
      assert(shaOk || sha512Ok, c.id + ' 缺少有效校验值');
      assert(Number(c.sizeBytes) > 0, c.id + ' sizeBytes 不合法');
    }
  }
  for (const id of need) assert(ids.has(id), '清单缺少组件 ' + id);
  const surfcore = comps.find(c => c.id === 'surfcore');
  assert(/^[0-9a-fA-F]{64}$/.test(surfcore.sha256 || ''), 'SurfCore 缺少 sha256');
  return comps.length + ' 个组件';
});

check('PowerShell 组件下载脚本编码与关键开关', () => {
  const buf = fs.readFileSync(path.join(root, 'scripts/setup-components.ps1'));
  assert(buf[0] === 0xef && buf[1] === 0xbb && buf[2] === 0xbf, '缺少 UTF-8 BOM（PowerShell 5.1 会读错中文）');
  const text = buf.toString('utf8');
  for (const key of ['SNOWLUMA_DATA_DIR', 'SNOWLUMA_SETTINGS', 'SNOWLUMA_COMPONENTS_JSON', '-RefreshManifest', 'portable.txt']) {
    assert(text.includes(key), '脚本缺少 ' + key);
  }
  return 'BOM + 数据目录兼容';
});

check('文档与工作流文件', () => {
  for (const f of ['docs/首次使用.md', 'README.md', 'README.en.md', '使用说明.md', '.github/workflows/link-check.yml', '.github/workflows/ci.yml', 'scripts/check-links.mjs']) {
    assert(exists(f), '缺少文件 ' + f);
  }
  assert(read('docs/首次使用.md').includes('获取外部组件') || read('docs/首次使用.md').includes('设置'), '首次使用文档缺少外部组件说明');
  assert(read('.github/workflows/ci.yml').includes('tests/run.ps1'), 'ci.yml 未调用 tests/run.ps1');
  assert(read('.github/workflows/link-check.yml').includes('scripts/check-links.mjs'), 'link-check.yml 未调用 scripts/check-links.mjs');
  return '齐全';
});

check('JavaScript 语法', () => {
  const files = ['scripts/check-links.mjs', 'tests/http-fixture.mjs', 'tests/check-consistency.mjs'];
  let fallback = 0;
  for (const f of files) {
    const full = path.join(root, f);
    const r = spawnSync(process.execPath, ['--check', full], { encoding: 'utf8' });
    if (r.error && (r.error.code === 'EPERM' || r.error.code === 'EACCES' || r.error.code === 'ENOENT')) {
      // 某些受限沙箱禁止 Node 再派生 Node 子进程；退化为同进程语法解析（CI 仍使用 --check）。
      const code = read(f).replace(/^#![^\n]*\n/, '').replace(/^import\s[^\n]*\n/gm, '').replace(/^export\s+/gm, '').replace(/import\.meta\.url/g, '"file:///x"');
      try { new Function('return (async () => {\n' + code + '\n})'); } catch (e) { throw new Error(f + ' 语法错误：' + e.message); }
      fallback++;
      continue;
    }
    assert(r.status === 0, f + ' 语法错误：' + ((r.stderr || r.error || '').toString().split('\n')[0]));
  }
  return files.length + ' 个文件' + (fallback ? '（' + fallback + ' 个走同进程校验）' : '');
});

check('构建脚本不包含个人绝对路径', () => {
  const bat = read('build.bat');
  assert(!/[A-Za-z]:\\Users\\[^%\s]+/.test(bat), 'build.bat 含个人绝对路径');
  return 'OK';
});

for (const p of passes) console.log('[通过] ' + p);
if (errors.length) {
  for (const e of errors) console.error('[失败] ' + e);
  process.exit(1);
}
console.log('一致性检查通过：' + passes.length + ' 项');
