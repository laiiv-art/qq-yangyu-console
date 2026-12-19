#!/usr/bin/env node
// 本地 HTTP 测试夹具：组件 ZIP / 清单 / 更新接口 / DSH 探测端点。
// 用法：node tests/http-fixture.mjs --work-dir tests/.work
// 启动后就绪时在 work-dir 写入 port.txt，测试结束后由父进程结束。

import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';

function parseArgs(argv) {
  const a = {};
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === '--work-dir') a.workDir = argv[++i];
    else if (argv[i] === '--port') a.port = Number(argv[++i]);
    else throw new Error('未知参数：' + argv[i]);
  }
  if (!a.workDir) throw new Error('缺少 --work-dir');
  return a;
}

const args = parseArgs(process.argv.slice(2));
const workDir = path.resolve(args.workDir);
fs.mkdirSync(workDir, { recursive: true });

// ───────────── 极简 ZIP（store 不压缩，够 .NET ZipFile 解压即可） ─────────────
const crcTable = (() => {
  const t = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = (c & 1) ? (0xedb88320 ^ (c >>> 1)) : (c >>> 1);
    t[n] = c >>> 0;
  }
  return t;
})();
function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i++) c = crcTable[(c ^ buf[i]) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}
function makeZip(files) {
  const locals = [];
  const centrals = [];
  let offset = 0;
  for (const f of files) {
    const name = Buffer.from(f.name, 'utf8');
    const data = Buffer.isBuffer(f.data) ? f.data : Buffer.from(f.data, 'utf8');
    const crc = crc32(data);
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt16LE(0x0800, 6); // UTF-8 文件名
    local.writeUInt16LE(0, 8);
    local.writeUInt16LE(0, 10);
    local.writeUInt16LE(0, 12);
    local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(data.length, 18);
    local.writeUInt32LE(data.length, 22);
    local.writeUInt16LE(name.length, 26);
    local.writeUInt16LE(0, 28);
    locals.push(local, name, data);

    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt16LE(0x0800, 8);
    central.writeUInt16LE(0, 10);
    central.writeUInt16LE(0, 12);
    central.writeUInt16LE(0, 14);
    central.writeUInt32LE(crc, 16);
    central.writeUInt32LE(data.length, 20);
    central.writeUInt32LE(data.length, 24);
    central.writeUInt16LE(name.length, 28);
    central.writeUInt16LE(0, 30);
    central.writeUInt16LE(0, 32);
    central.writeUInt16LE(0, 34);
    central.writeUInt16LE(0, 36);
    central.writeUInt32LE(0, 38);
    central.writeUInt32LE(offset, 42);
    centrals.push(central, name);
    offset += 30 + name.length + data.length;
  }
  const centralBuf = Buffer.concat(centrals);
  const eocd = Buffer.alloc(22);
  eocd.writeUInt32LE(0x06054b50, 0);
  eocd.writeUInt16LE(0, 4);
  eocd.writeUInt16LE(0, 6);
  eocd.writeUInt16LE(files.length, 8);
  eocd.writeUInt16LE(files.length, 10);
  eocd.writeUInt32LE(centralBuf.length, 12);
  eocd.writeUInt32LE(offset, 16);
  eocd.writeUInt16LE(0, 20);
  return Buffer.concat([...locals, centralBuf, eocd]);
}
function sha256(buf) { return crypto.createHash('sha256').update(buf).digest('hex'); }

const okZip = makeZip([
  { name: 'app.txt', data: 'ok component\n' },
  { name: 'README.txt', data: 'fixture archive\n' },
  { name: 'blob.bin', data: Buffer.alloc(200 * 1024, 0x5a) }
]);
const badZip = makeZip([{ name: 'app.txt', data: 'hash mismatch component\n' }]);
const slowZip = makeZip([
  { name: 'app.txt', data: 'slow component\n' },
  { name: 'blob.bin', data: Buffer.alloc(200 * 1024, 0x3c) }
]);
const okSha = sha256(okZip);
const badSha = sha256(badZip);
const slowSha = sha256(slowZip);

const port = args.port || 0;
let base = ''; // 监听后填

function comp(id, extra) {
  return Object.assign({
    id, name: '演示组件 ' + id, short: '', role: '测试夹具', repo: 'https://example.com/' + id,
    downloadPage: base + '/docs#' + id, assetUrl: '', version: '0.0.1', fileName: id + '.zip',
    sha256: '', sha512: '', sizeBytes: 0, kind: 'archive',
    installDir: path.join(workDir, 'out', id), expectFiles: ['app.txt'], ports: [], license: 'MIT', notes: '夹具'
  }, extra || {});
}

function writeJson(name, obj) {
  const p = path.join(workDir, name);
  fs.writeFileSync(p, typeof obj === 'string' ? obj : JSON.stringify(obj, null, 2), 'utf8');
  return p;
}

function manifests() {
  const ok = comp('demo-ok', {
    downloadPage: base + '/docs#ok', assetUrl: base + '/files/ok.zip', fileName: 'ok.zip',
    sha256: okSha, sizeBytes: okZip.length, kind: 'archive', notes: '正常下载与解压安装'
  });
  const bad = comp('demo-bad', {
    downloadPage: base + '/docs#bad', assetUrl: base + '/files/bad.zip', fileName: 'bad.zip',
    sha256: '0'.repeat(64), sizeBytes: badZip.length, kind: 'archive', notes: '哈希不匹配应失败'
  });
  const manual = comp('demo-manual', {
    downloadPage: base + '/docs#manual', assetUrl: '', fileName: '', sha256: '', sha512: '', sizeBytes: 0,
    kind: 'manual', notes: '需手动获取'
  });
  const skip = comp('demo-skip', {
    downloadPage: base + '/docs#skip', assetUrl: base + '/files/ok.zip', fileName: 'ok.zip',
    sha256: okSha, sizeBytes: okZip.length, kind: 'archive', notes: '已存在应显示已就绪'
  });
  const huge = comp('demo-huge', {
    downloadPage: base + '/docs#huge', assetUrl: base + '/files/bad.zip', fileName: 'huge.zip',
    sha256: badSha, sizeBytes: 300 * 1024 * 1024 * 1024, kind: 'archive', notes: '磁盘空间不足'
  });
  const slow = comp('demo-slow', {
    downloadPage: base + '/docs#slow', assetUrl: base + '/files/slow.zip', fileName: 'slow.zip',
    sha256: slowSha, sizeBytes: slowZip.length, kind: 'archive', notes: '慢速下载用于取消测试'
  });
  return {
    'manifest.json': {
      version: 1, updated: '2026-12-20', note: 'fixture', catalogUrl: base + '/manifest-new.json',
      components: [ok, bad, manual, skip, huge]
    },
    'manifest-slow.json': {
      version: 1, updated: '2026-12-20', note: 'fixture', catalogUrl: base + '/manifest-new.json',
      components: [slow]
    },
    'manifest-downgrade.json': {
      version: 1, updated: '2026-12-20', note: 'fixture', catalogUrl: base + '/manifest-old.json',
      components: [ok, bad, manual, skip, huge]
    },
    'manifest-new.json': {
      version: 1, updated: '2026-12-21', note: 'fixture new', catalogUrl: base + '/manifest-new.json',
      components: [comp('demo-ok', Object.assign({}, ok, { name: '演示组件 demo-ok（新）' }))]
    },
    'manifest-old.json': {
      version: 1, updated: '2026-12-19', note: 'fixture old', catalogUrl: base + '/manifest-new.json',
      components: [comp('demo-ok', ok)]
    }
  };
}

function writeJsonText(name, text) { return writeJson(name, text); }

// 预置 demo-skip 已安装
const skipDir = path.join(workDir, 'out', 'demo-skip');
fs.mkdirSync(skipDir, { recursive: true });
fs.writeFileSync(path.join(skipDir, 'app.txt'), 'already installed\n', 'utf8');

writeJsonText('latest.json', {
  tag_name: 'v9.9.9', html_url: 'https://github.com/laiiv-art/qq-yangyu-console/releases/tag/v9.9.9',
  name: 'v9.9.9', body: '测试更新说明', published_at: '2026-12-20T00:00:00Z'
});
writeJsonText('latest-old.json', {
  tag_name: 'v1.0.0', html_url: 'https://github.com/laiiv-art/qq-yangyu-console/releases/tag/v1.0.0',
  name: 'v1.0.0', body: 'old', published_at: '2025-01-01T00:00:00Z'
});
writeJsonText('latest-bad.json', '{ this is not json');

const hits = {};
const server = http.createServer((req, res) => {
  const url = new URL(req.url, base);
  const pathname = url.pathname;
  hits[pathname] = (hits[pathname] || 0) + 1;
  const send = (code, body, headers) => {
    res.writeHead(code, Object.assign({ 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' }, headers || {}));
    res.end(body);
  };
  if (pathname === '/hits') return send(200, JSON.stringify({ hits }));
  if (pathname === '/api/status') return send(200, JSON.stringify({ sessions: [], modelConnection: { ready: true }, latestEventCursor: '0' }));
  if (pathname === '/weak/api/status') return send(401, JSON.stringify({ error: 'unauthorized' }));
  if (pathname === '/weak/') return send(200, 'weak root');
  if (pathname === '/root-only/api/status') return send(404, JSON.stringify({ error: 'not found' }));
  if (pathname === '/root-only/') return send(200, 'dsh-ish root', { Server: 'dsh' });
  if (pathname === '/plain/api/status') return send(200, JSON.stringify({ hello: 'world' }));
  if (pathname === '/plain/') return send(200, 'plain root', { Server: 'fixture' });
  if (pathname === '/docs') return send(200, '<html><body>fixture docs</body></html>', { 'Content-Type': 'text/html; charset=utf-8' });
  if (pathname === '/files/ok.zip') return send(200, okZip, { 'Content-Type': 'application/zip', 'Content-Length': okZip.length });
  if (pathname === '/files/bad.zip') return send(200, badZip, { 'Content-Type': 'application/zip', 'Content-Length': badZip.length });
  if (pathname === '/files/slow.zip') {
    res.writeHead(200, { 'Content-Type': 'application/zip', 'Content-Length': slowZip.length, 'Cache-Control': 'no-store' });
    let off = 0;
    const chunk = 4096;
    const tick = () => {
      if (res.destroyed || res.writableEnded) return clearInterval(timer);
      if (off >= slowZip.length) { clearInterval(timer); res.end(); return; }
      res.write(slowZip.subarray(off, off + chunk));
      off += chunk;
    };
    const timer = setInterval(tick, 80);
    req.on('close', () => clearInterval(timer));
    return;
  }
  const fileMap = {
    '/manifest.json': 'manifest.json',
    '/manifest-slow.json': 'manifest-slow.json',
    '/manifest-downgrade.json': 'manifest-downgrade.json',
    '/manifest-new.json': 'manifest-new.json',
    '/manifest-old.json': 'manifest-old.json',
    '/latest.json': 'latest.json',
    '/latest-old.json': 'latest-old.json',
    '/latest-bad.json': 'latest-bad.json'
  };
  if (fileMap[pathname]) {
    const p = path.join(workDir, fileMap[pathname]);
    return send(200, fs.readFileSync(p, 'utf8'));
  }
  send(404, JSON.stringify({ error: 'not found' }));
});

server.on('error', (e) => { console.error('fixture server error: ' + e.message); process.exit(1); });
server.listen(port, '127.0.0.1', () => {
  const p = server.address().port;
  base = 'http://127.0.0.1:' + p;
  const files = manifests();
  for (const k of Object.keys(files)) writeJson(k, files[k]);
  writeJson('links.json', {
    version: 1, updated: '2026-12-20', note: 'link-check fixture', catalogUrl: base + '/manifest-new.json',
    components: [{
      id: 'demo-link', name: '演示链接组件', repo: base + '/docs', downloadPage: base + '/docs',
      assetUrl: base + '/files/ok.zip', sizeBytes: okZip.length
    }]
  });
  fs.writeFileSync(path.join(workDir, 'port.txt'), String(p), 'utf8');
  console.log('READY ' + base);
});
process.on('SIGTERM', () => server.close(() => process.exit(0)));
process.on('SIGINT', () => server.close(() => process.exit(0)));
