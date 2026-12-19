#!/usr/bin/env node
// QQ养鱼一体化控制台 · 外部组件链接检查
// 读取 components.json，检查清单里的 catalogUrl、仓库页、下载页、下载地址是否可用。
// 用法：node scripts/check-links.mjs [--manifest path] [--out report.md] [--timeout ms]
// 退出码：0 全部正常或有警告；1 存在失效/异常链接；2 参数或文件错误。

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '..');

function parseArgs(argv) {
  const out = {};
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--manifest' || a === '--out' || a === '--timeout') out[a.slice(2)] = argv[++i];
    else if (a === '--help' || a === '-h') out.help = true;
    else throw new Error('未知参数：' + a);
  }
  return out;
}

let args;
try { args = parseArgs(process.argv.slice(2)); }
catch (e) { console.error('[错误] ' + e.message); process.exit(2); }
if (args.help) {
  console.log('用法：node scripts/check-links.mjs [--manifest components.json] [--out link-report.md] [--timeout 15000]');
  process.exit(0);
}

const manifestPath = path.resolve(args.manifest || path.join(repoRoot, 'components.json'));
const timeoutMs = Math.max(1000, Number(args.timeout) || 15000);
const UA = 'SnowLumaConsole-LinkCheck/1.5 (+https://github.com/laiiv-art/qq-yangyu-console)';

let manifest;
try { manifest = JSON.parse(fs.readFileSync(manifestPath, 'utf8')); }
catch (e) { console.error('[错误] 无法读取清单 ' + manifestPath + '：' + e.message); process.exit(2); }
const components = Array.isArray(manifest.components) ? manifest.components : [];

const targets = [];
function addTarget(url, label, kind, expectedSize) {
  if (!url || typeof url !== 'string') return;
  const key = url.trim();
  if (!key) return;
  let target = targets.find(t => t.url === key);
  if (!target) {
    target = { url: key, labels: [], kind, expectedSize: 0, count: 0 };
    targets.push(target);
  }
  if (!target.labels.includes(label)) target.labels.push(label);
  if (expectedSize && expectedSize > target.expectedSize) target.expectedSize = expectedSize;
  target.count++;
}

addTarget(manifest.catalogUrl, '清单 catalogUrl', 'catalog', 0);
for (const c of components) {
  const label = (c.name || c.id || '?') + '（' + (c.id || '?') + '）';
  addTarget(c.repo, label + ' · 仓库', 'page', 0);
  addTarget(c.downloadPage, label + ' · 发布页', 'page', 0);
  addTarget(c.assetUrl, label + ' · 下载地址', 'asset', Number(c.sizeBytes) || 0);
}

function isRateLimited(res) {
  if (res.status === 429) return true;
  const remaining = res.headers.get('x-ratelimit-remaining');
  if (res.status === 403 && remaining === '0') return true;
  const retry = res.headers.get('retry-after');
  if (res.status === 403 && retry) return true;
  return false;
}

function describeError(err) {
  if (!err) return '未知错误';
  if (err.name === 'TimeoutError' || err.name === 'AbortError') return '请求超时';
  const cause = err.cause && (err.cause.code || err.cause.message);
  return cause ? (err.message + '（' + cause + '）') : err.message;
}

async function fetchQuiet(url, method, extraHeaders) {
  const ctrl = new AbortController();
  const timer = setTimeout(() => ctrl.abort(), timeoutMs);
  try {
    const res = await fetch(url, {
      method,
      redirect: 'follow',
      signal: ctrl.signal,
      headers: Object.assign({ 'User-Agent': UA, 'Accept': '*/*' }, extraHeaders || {})
    });
    return res;
  } finally {
    clearTimeout(timer);
  }
}

function contentLengthOf(res) {
  const range = res.headers.get('content-range');
  if (range) {
    const m = /\/(\d+)\s*$/.exec(range);
    if (m) return Number(m[1]);
  }
  const len = res.headers.get('content-length');
  if (len && /^\d+$/.test(len)) return Number(len);
  return 0;
}

async function checkTarget(t) {
  let url;
  try { url = new URL(t.url); } catch { return { state: 'BROKEN', http: '-', note: '链接格式无效' }; }
  if (url.protocol !== 'https:' && url.protocol !== 'http:') return { state: 'BROKEN', http: '-', note: '仅支持 https/http 链接' };

  let res;
  try {
    res = await fetchQuiet(t.url, 'HEAD');
    // 有些服务不实现 HEAD（405/501）或用 403 拒绝 HEAD，改用 Range GET 重新探测。
    if (res.status === 405 || res.status === 501 || (res.status === 403 && !isRateLimited(res))) {
      try { res.body && await res.body.cancel(); } catch { }
      res = await fetchQuiet(t.url, 'GET', { Range: 'bytes=0-0' });
    }
  } catch (e) {
    // HEAD 网络失败时退一步用 GET 再试一次（部分 CDN 对 HEAD 不稳定）。
    try { res = await fetchQuiet(t.url, 'GET', { Range: 'bytes=0-0' }); }
    catch (e2) { return { state: 'ERROR', http: '-', note: describeError(e2) }; }
  }

  const status = res.status;
  let bodyCancel = true;
  try { if (res.body) await res.body.cancel(); bodyCancel = false; } catch { }

  if (status >= 200 && status < 400) {
    if (t.expectedSize > 0) {
      const len = contentLengthOf(res);
      if (len > 0 && len !== t.expectedSize) {
        return { state: 'WARN', http: String(status), note: '响应大小 ' + len + ' 字节与清单 sizeBytes=' + t.expectedSize + ' 不一致（下载后仍会校验哈希）' };
      }
    }
    return { state: 'OK', http: String(status), note: status >= 300 ? '重定向后可用' : '' };
  }
  if (status === 404 || status === 410) return { state: 'BROKEN', http: String(status), note: '链接已失效（HTTP ' + status + '）' };
  if (isRateLimited(res)) return { state: 'WARN', http: String(status), note: '触发速率限制，稍后重试（结果不确定）' };
  if (status >= 500) return { state: 'ERROR', http: String(status), note: '服务端错误（HTTP ' + status + '）' };
  return { state: 'BROKEN', http: String(status), note: '请求被拒绝（HTTP ' + status + '）' };
}

function esc(s) { return String(s == null ? '' : s).replace(/\|/g, '\\|').replace(/\r?\n/g, ' '); }

const results = [];
for (const t of targets) {
  const r = await checkTarget(t);
  results.push({ target: t, result: r });
  const mark = { OK: '[正常]', WARN: '[警告]', BROKEN: '[失效]', ERROR: '[异常]' }[r.state];
  console.log(mark + ' ' + (r.http || '-').padEnd(4) + ' ' + t.url + (r.note ? '  — ' + r.note : ''));
}

const counts = { OK: 0, WARN: 0, BROKEN: 0, ERROR: 0 };
for (const x of results) counts[x.result.state]++;
const failed = counts.BROKEN + counts.ERROR;
const now = new Date().toISOString().replace('T', ' ').replace(/\.\d+Z$/, ' UTC');

const lines = [];
lines.push('# 外部组件链接检查');
lines.push('');
lines.push('- 检查时间：' + now);
lines.push('- 清单：`' + manifestPath + '`（updated=' + (manifest.updated || '?') + '）');
lines.push('- 结果：共 ' + results.length + ' 个链接 · 正常 ' + counts.OK + ' · 警告 ' + counts.WARN + ' · 失效 ' + counts.BROKEN + ' · 异常 ' + counts.ERROR);
lines.push('');
lines.push('| 状态 | HTTP | 涉及组件/字段 | 链接 | 说明 |');
lines.push('| --- | --- | --- | --- | --- |');
for (const x of results) {
  const r = x.result;
  const stateLabel = { OK: '正常', WARN: '警告', BROKEN: '失效', ERROR: '异常' }[r.state];
  lines.push('| ' + stateLabel + ' | ' + r.http + ' | ' + esc(x.target.labels.join('；')) + ' | ' + esc(x.target.url) + ' | ' + esc(r.note || '—') + ' |');
}
lines.push('');
lines.push('> 由 `scripts/check-links.mjs` 自动生成。警告（如速率限制、大小差异）不阻断，失效/异常会以非零退出码结束。');
lines.push('');
const report = lines.join('\n');

if (args.out) {
  const outPath = path.resolve(args.out);
  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  fs.writeFileSync(outPath, report, 'utf8');
  console.log('\n报告已写入：' + outPath);
}
console.log('\n汇总：共 ' + results.length + ' 个链接 · 正常 ' + counts.OK + ' · 警告 ' + counts.WARN + ' · 失效 ' + counts.BROKEN + ' · 异常 ' + counts.ERROR);
process.exit(failed > 0 ? 1 : 0);
