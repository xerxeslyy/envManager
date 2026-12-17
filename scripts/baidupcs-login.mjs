/**
 * BaiduPCS-Go 一键登录：启动 Chrome -> 用户在窗口里扫码/登录百度网盘 -> 自动读取 BDUSS/STOKEN -> 写入 BaiduPCS-Go 并验证。
 * 用法：node baidupcs-login.mjs    （或双击 F:\admin\env\bin\BaiduPCS-Go-login.cmd）
 */
import { spawn, execFileSync } from 'node:child_process';
import fs from 'node:fs';

const CHROME = process.env.CHROME_PATH || 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe';
const PORT = Number(process.env.CDP_PORT || 9222);
const PROFILE = process.env.CHROME_PROFILE || 'F:\\admin\\env\\cache\\bpcs-browser';
const EXE = 'F:\\admin\\env\\tools\\BaiduPCS-Go-4.0.2\\BaiduPCS-Go.exe';
const LOGIN_URL = 'https://pan.baidu.com/';
const TIMEOUT_MS = Number(process.env.LOGIN_TIMEOUT || 300) * 1000;

const log = (...a) => console.log(...a);

if (!fs.existsSync(CHROME)) { log('找不到 Chrome：' + CHROME); process.exit(1); }
if (!fs.existsSync(EXE)) { log('找不到 BaiduPCS-Go：' + EXE); process.exit(1); }
fs.mkdirSync(PROFILE, { recursive: true });

log('正在启动浏览器…');
const child = spawn(CHROME, [
  `--remote-debugging-port=${PORT}`,
  '--remote-allow-origins=*',
  `--user-data-dir=${PROFILE}`,
  '--no-first-run', '--no-default-browser-check',
  '--window-size=1280,900',
  LOGIN_URL
], { detached: true, stdio: 'ignore' });
child.unref();

const sleep = ms => new Promise(r => setTimeout(r, ms));

// Network 域只在页面 target 上可用；browser target 调用 getAllCookies 会报错。
async function pageWs() {
  for (let i = 0; i < 60; i++) {
    try {
      const r = await fetch(`http://127.0.0.1:${PORT}/json/list`);
      const list = await r.json();
      const page = list.find(t => t.type === 'page' && t.webSocketDebuggerUrl);
      if (page) return page.webSocketDebuggerUrl;
    } catch { /* 浏览器还没起来 */ }
    await sleep(500);
  }
  throw new Error('浏览器调试端口没有响应');
}

function connect(url) {
  return new Promise((resolve, reject) => {
    const ws = new WebSocket(url);
    let id = 0; const pending = new Map();
    ws.addEventListener('open', () => resolve({ send, close: () => ws.close() }));
    ws.addEventListener('error', () => reject(new Error('WebSocket 连接失败')));
    ws.addEventListener('message', ev => {
      const m = JSON.parse(ev.data);
      if (m.id && pending.has(m.id)) {
        const { res, rej } = pending.get(m.id); pending.delete(m.id);
        m.error ? rej(new Error(JSON.stringify(m.error))) : res(m.result);
      }
    });
    function send(method, params = {}) {
      const mid = ++id;
      return new Promise((res, rej) => {
        pending.set(mid, { res, rej });
        ws.send(JSON.stringify({ id: mid, method, params }));
        setTimeout(() => { if (pending.has(mid)) { pending.delete(mid); rej(new Error('timeout ' + method)); } }, 20000);
      });
    }
  });
}

const cdp = await connect(await pageWs());
await cdp.send('Network.enable');

log('');
log('==============================================');
log(' 请在刚打开的浏览器窗口里登录百度网盘');
log(' 支持扫码登录，也支持账号密码登录');
log(' 登录成功后这里会自动继续，无需其他操作');
log('==============================================');
log('');

const deadline = Date.now() + TIMEOUT_MS;
let found = null;
while (Date.now() < deadline) {
  try {
    const all = await cdp.send('Network.getAllCookies');
    // STOKEN 必须取网盘域的（.pan.baidu.com / .pcs.baidu.com），passport 域的那个无效。
    const pick = (name, domains) => {
      for (const d of domains) {
        const c = all.cookies.find(x => x.name === name && x.domain === d && x.value);
        if (c) return c;
      }
      return null;
    };
    const bduss = pick('BDUSS', ['.baidu.com']);
    const stoken = pick('STOKEN', ['.pan.baidu.com', '.pcs.baidu.com', '.baidu.com']);
    if (bduss && stoken) { found = { bduss: bduss.value, stoken: stoken.value }; break; }
    if (bduss && !stoken) log('已检测到 BDUSS，等待 STOKEN（请确认已进入网盘页面）…');
  } catch (e) { /* 页面切换时偶发失败，继续等 */ }
  await sleep(2000);
}

try { await cdp.send('Browser.close'); } catch {}

if (!found) { log('超时未检测到登录状态（' + TIMEOUT_MS / 1000 + ' 秒）。可重新运行本脚本再试。'); process.exit(2); }

log('已取得凭据，正在写入 BaiduPCS-Go…');
try {
  const out = execFileSync(EXE, ['login', `-bduss=${found.bduss}`, `-stoken=${found.stoken}`], { encoding: 'utf8', windowsHide: true });
  log(out.trim());
  const who = execFileSync(EXE, ['who'], { encoding: 'utf8', windowsHide: true });
  log(who.trim());
  const ls = execFileSync(EXE, ['ls', '/'], { encoding: 'utf8', windowsHide: true });
  log('根目录：');
  log(ls.trim().split('\n').slice(0, 12).join('\n'));
  log('');
  log('登录完成，凭据已保存（配置目录 %APPDATA%\\BaiduPCS-Go）。');
} catch (e) {
  log('写入失败：' + (e.stdout || '') + (e.stderr || '') + (e.message || ''));
  process.exit(3);
}
