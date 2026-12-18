// End-to-end tests for the FocusKeeper extension, in a real Chromium.
//
//   node focuskeeper/tests/run-tests.mjs            (set CHROME_PATH to a Chromium / Chrome for Testing binary)
//
// Branded Google Chrome ignores --load-extension, so use Chromium or Chrome for Testing.
// The browser is driven over the DevTools protocol directly, with no test framework, because
// automation tools such as Playwright keep every page "visible", which would hide the very thing
// under test. Only Node 22+ is needed.

import http from 'node:http';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';

const here = path.dirname(fileURLToPath(import.meta.url));
const EXT_DIR = path.resolve(here, '../extension');
const OUT_DIR = path.resolve(process.env.FOCUSKEEPER_TEST_OUT || path.join(os.tmpdir(), 'focuskeeper-test-out'));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function findChrome() {
  if (process.env.CHROME_PATH) return process.env.CHROME_PATH;
  const roots = ['/opt/pw-browsers', path.join(os.homedir(), '.cache/ms-playwright')];
  for (const root of roots) {
    if (!fs.existsSync(root)) continue;
    for (const dir of fs.readdirSync(root).filter((d) => /^chromium-\d+$/.test(d)).sort().reverse()) {
      const exe = path.join(root, dir, 'chrome-linux64', 'chrome');
      if (fs.existsSync(exe)) return exe;
    }
  }
  throw new Error('No Chromium found: set CHROME_PATH');
}

// ---- Test web server ----------------------------------------------------------------------------
// Every host name below resolves to this server (see --host-resolver-rules), so each test site is a
// separate "site" for the extension while all of them stay on this machine.
const PAGE = `<!doctype html>
<html><head><meta charset="utf-8"><title>checker</title></head><body>
<input id="i1"><input id="i2">
<iframe id="srcdoc" srcdoc="<p>child</p>"></iframe>
<iframe id="child" src="/child"></iframe>
<script>
  window.events = [];
  const log = (s) => events.push(s);
  document.addEventListener('visibilitychange', () => log('visibilitychange:' + document.visibilityState));
  document.addEventListener('webkitvisibilitychange', () => log('webkitvisibilitychange'));
  document.onvisibilitychange = () => log('onvisibilitychange');
  window.addEventListener('blur', () => log('window-blur'));
  window.addEventListener('blur', () => log('window-blur-capture'), true);
  window.addEventListener('focus', () => log('window-focus'));
  window.onblur = () => log('onblur');
  window.onfocus = () => log('onfocus');
  document.getElementById('i1').addEventListener('blur', () => log('i1-blur'));
  document.addEventListener('focusout', (e) => log('focusout:' + e.target.id));
  document.addEventListener('freeze', () => log('freeze'));
</script>
</body></html>`;

function startServer() {
  const server = http.createServer((req, res) => {
    res.setHeader('content-type', 'text/html; charset=utf-8');
    res.end(req.url.startsWith('/child') ? '<p>same-origin child</p>' : PAGE);
  });
  return new Promise((resolve) => server.listen(0, '127.0.0.1', () => resolve(server)));
}

// ---- Minimal DevTools protocol client ---------------------------------------------------------
class Cdp {
  static async connect(wsUrl) {
    const ws = new WebSocket(wsUrl);
    await new Promise((resolve, reject) => {
      ws.onopen = resolve;
      ws.onerror = reject;
    });
    return new Cdp(ws);
  }

  constructor(ws) {
    this.ws = ws;
    this.nextId = 0;
    this.pending = new Map();
    ws.onmessage = (msg) => {
      const data = JSON.parse(msg.data);
      const waiter = data.id && this.pending.get(data.id);
      if (!waiter) return;
      this.pending.delete(data.id);
      if (data.error) waiter.reject(new Error(`${waiter.method}: ${data.error.message}`));
      else waiter.resolve(data.result);
    };
  }

  send(method, params = {}, sessionId) {
    const id = ++this.nextId;
    this.ws.send(JSON.stringify({ id, method, params, sessionId }));
    return new Promise((resolve, reject) => this.pending.set(id, { resolve, reject, method }));
  }

  async attach(targetId) {
    const { sessionId } = await this.send('Target.attachToTarget', { targetId, flatten: true });
    return {
      targetId,
      sessionId,
      send: (method, params) => this.send(method, params, sessionId),
      eval: async (expression) => {
        const r = await this.send('Runtime.evaluate', {
          expression, returnByValue: true, awaitPromise: true,
        }, sessionId);
        if (r.exceptionDetails) {
          throw new Error(`eval failed: ${r.exceptionDetails.exception?.description || r.exceptionDetails.text}`);
        }
        return r.result.value;
      },
    };
  }

  close() {
    this.ws.close();
  }
}

// ---- Browser --------------------------------------------------------------------------------------
async function launch(userDataDir) {
  const exe = findChrome();
  const args = [
    '--headless=new',
    '--no-sandbox',
    '--no-first-run',
    '--no-default-browser-check',
    '--no-proxy-server',
    '--host-resolver-rules=MAP *.test 127.0.0.1',
    `--user-data-dir=${userDataDir}`,
    `--disable-extensions-except=${EXT_DIR}`,
    `--load-extension=${EXT_DIR}`,
    '--remote-debugging-port=0',
    'about:blank',
  ];
  const proc = spawn(exe, args, { stdio: 'ignore' });
  const portFile = path.join(userDataDir, 'DevToolsActivePort');
  for (let i = 0; i < 100 && !fs.existsSync(portFile); i++) await sleep(100);
  await sleep(200);
  const [port, wsPath] = fs.readFileSync(portFile, 'utf8').split('\n');
  const cdp = await Cdp.connect(`ws://127.0.0.1:${port}${wsPath}`);

  // The extension's background service worker (the browser has built-in extensions with workers too).
  let sw;
  let swTarget;
  const seen = new Set();
  for (let i = 0; i < 100 && !sw; i++) {
    const { targetInfos } = await cdp.send('Target.getTargets');
    for (const t of targetInfos) {
      if (t.type !== 'service_worker' || !t.url.startsWith('chrome-extension://') || seen.has(t.targetId)) continue;
      seen.add(t.targetId);
      const candidate = await cdp.attach(t.targetId);
      const name = await candidate.eval('chrome.runtime.getManifest().short_name').catch(() => '');
      if (name === 'FocusKeeper') {
        sw = candidate;
        swTarget = t;
        break;
      }
    }
    if (!sw) await sleep(100);
  }
  if (!sw) throw new Error('FocusKeeper service worker not found (is this a Chromium that loads extensions?)');
  const extensionId = new URL(swTarget.url).host;

  const browser = {
    cdp,
    sw,
    extensionId,
    async close() {
      try { await cdp.send('Browser.close'); } catch (_) { /* already closing */ }
      cdp.close();
      await new Promise((r) => (proc.exitCode !== null ? r() : proc.once('exit', r)));
    },
    // Open a tab in the same window; it becomes the active tab, so the previous one goes to the background.
    async open(url) {
      const { targetId } = await cdp.send('Target.createTarget', { url, newWindow: false });
      const page = await cdp.attach(targetId);
      for (let i = 0; i < 100; i++) {
        if (await page.eval('document.readyState').catch(() => '') === 'complete') break;
        await sleep(50);
      }
      await sleep(150);
      return page;
    },
    async activate(page) {
      await cdp.send('Target.activateTarget', { targetId: page.targetId });
      await sleep(400);
    },
    // The extension's own id for a tab (CDP and chrome.tabs use different ids).
    async tabId(page) {
      return sw.eval(`(async () => (await chrome.tabs.query({})).find(t => t.url === ${JSON.stringify(await page.eval('location.href'))})?.id)()`);
    },
  };
  return browser;
}

// What a page sees about itself.
const VIEW = `({
  visibilityState: document.visibilityState,
  hidden: document.hidden,
  hasFocus: document.hasFocus(),
  events: window.events,
  srcdocVisible: document.getElementById('srcdoc').contentDocument.visibilityState,
  srcdocFocus: document.getElementById('srcdoc').contentDocument.hasFocus(),
  childVisible: document.getElementById('child').contentDocument.visibilityState,
  childFocus: document.getElementById('child').contentDocument.hasFocus(),
})`;

// ---- Tests -----------------------------------------------------------------------------------------
const results = [];
async function test(name, fn) {
  try {
    await fn();
    results.push([true, name]);
    console.log(`  ✔ ${name}`);
  } catch (err) {
    results.push([false, name]);
    console.log(`  ✘ ${name}\n      ${String(err.stack || err).split('\n').join('\n      ')}`);
  }
}

async function main() {
  fs.mkdirSync(OUT_DIR, { recursive: true });
  const server = await startServer();
  const port = server.address().port;
  const url = (host) => `http://${host}:${port}/`;
  const userDataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'focuskeeper-profile-'));

  console.log(`Chromium: ${findChrome()}`);
  let b = await launch(userDataDir);
  console.log(`Extension id: ${b.extensionId}`);

  let kept, control, blank;

  await test('turning a site on registers the page script for it', async () => {
    await b.sw.eval(`FocusKeeper.setSite('kept.test', true)`);
    await b.sw.eval(`FocusKeeper.sync()`);
    const regs = await b.sw.eval(`chrome.scripting.getRegisteredContentScripts()`);
    assert.equal(regs.length, 1);
    assert.deepEqual(regs[0].matches, ['*://kept.test/*']);
    assert.equal(regs[0].world, 'MAIN');
    assert.equal(regs[0].runAt, 'document_start');
    assert.equal(regs[0].allFrames, true);
  });

  await test('control: a site that is off sees the tab go hidden and lose focus (the browser really does it)', async () => {
    control = await b.open(url('control.test'));
    await control.eval(`i1.focus(); 0`);
    blank = await b.open('about:blank'); // control goes to the background
    const v = await control.eval(VIEW);
    assert.equal(v.visibilityState, 'hidden');
    assert.equal(v.hidden, true);
    assert.equal(v.hasFocus, false);
    assert.ok(v.events.includes('visibilitychange:hidden'), JSON.stringify(v.events));
    assert.ok(v.events.includes('window-blur'), JSON.stringify(v.events));
    assert.ok(v.events.includes('i1-blur'), JSON.stringify(v.events)); // the focused text box is told too
  });

  await test('kept site: still Visible + Focused in the background, and no event reaches the page', async () => {
    kept = await b.open(url('kept.test'));
    const before = await kept.eval(VIEW);
    assert.equal(before.visibilityState, 'visible');
    await b.activate(blank); // kept goes to the background
    const v = await kept.eval(VIEW);
    assert.equal(v.visibilityState, 'visible');
    assert.equal(v.hidden, false);
    assert.equal(v.hasFocus, true);
    assert.deepEqual(v.events, []);
  });

  await test('kept site: frames inside it (srcdoc and same-origin) are kept too', async () => {
    const v = await kept.eval(VIEW);
    assert.equal(v.srcdocVisible, 'visible');
    assert.equal(v.srcdocFocus, true);
    assert.equal(v.childVisible, 'visible');
    assert.equal(v.childFocus, true);
  });

  await test('kept site: leaving with a text box focused and coming back fires no event either', async () => {
    await b.activate(kept);
    await kept.eval(`i1.focus(); events.length = 0; 0`);
    await b.activate(blank);
    await b.activate(kept);
    const v = await kept.eval(VIEW);
    assert.deepEqual(v.events, []);
    assert.equal(v.visibilityState, 'visible');
    assert.equal(await kept.eval(`document.activeElement.id`), 'i1');
    await kept.eval(`document.activeElement.blur(); events.length = 0; 0`);
  });

  await test('kept site: moving focus between inputs inside the page still works normally', async () => {
    await kept.eval(`events.length = 0; i1.focus(); i2.focus(); 0`);
    const v = await kept.eval(VIEW);
    // (the page's own capture listener on window sees the input's blur on its way down, as usual)
    assert.deepEqual(v.events, ['window-blur-capture', 'i1-blur', 'focusout:i1']);
    await kept.eval(`events.length = 0; document.activeElement.blur(); 0`);
  });

  await test('kept site: events the page fires itself still reach it', async () => {
    await kept.eval(`events.length = 0; document.dispatchEvent(new Event('visibilitychange')); 0`);
    const v = await kept.eval(VIEW);
    assert.deepEqual(v.events, ['visibilitychange:visible', 'onvisibilitychange']);
    await kept.eval(`events.length = 0; 0`);
  });

  await test('kept site: the replaced functions look like the browser\'s own', async () => {
    const r = await kept.eval(`({
      hasFocus: document.hasFocus.toString(),
      vis: Object.getOwnPropertyDescriptor(Document.prototype, 'visibilityState').get.toString(),
      hidden: Object.getOwnPropertyDescriptor(Document.prototype, 'hidden').get.toString(),
      fts: Function.prototype.toString.toString(),
      callTs: Function.prototype.toString.call(document.hasFocus),
      plain: (function f(a) { return a; }).toString(),
      badThis: (() => { try { Object.getOwnPropertyDescriptor(Document.prototype, 'hidden').get.call({}); return 'no error'; } catch (e) { return e.constructor.name; } })(),
      ownKeys: Object.getOwnPropertyNames(window).filter(k => /keeper/i.test(k)),
    })`);
    assert.equal(r.hasFocus, 'function hasFocus() { [native code] }');
    assert.equal(r.vis, 'function get visibilityState() { [native code] }');
    assert.equal(r.hidden, 'function get hidden() { [native code] }');
    assert.equal(r.fts, 'function toString() { [native code] }');
    assert.equal(r.callTs, 'function hasFocus() { [native code] }');
    assert.equal(r.plain, 'function f(a) { return a; }');
    assert.equal(r.badThis, 'TypeError');
    assert.deepEqual(r.ownKeys, []);
  });

  await test('the toolbar badge says ON only on kept tabs', async () => {
    const badge = async (page) => b.sw.eval(`chrome.action.getBadgeText({ tabId: ${await b.tabId(page)} })`);
    assert.equal(await badge(kept), 'ON');
    assert.equal(await badge(control), '');
  });

  await test('turning a site on applies to its already-open tab at once; a reload completes it', async () => {
    await b.sw.eval(`FocusKeeper.setSite('control.test', true)`);
    await b.sw.eval(`FocusKeeper.sync()`);
    await b.activate(control);
    await control.eval(`events.length = 0; 0`);
    await b.activate(blank);
    const v = await control.eval(VIEW);
    assert.equal(v.visibilityState, 'visible');
    assert.equal(v.hasFocus, true);
    assert.equal(await control.eval(`window[Symbol.for('focuskeeper.active')]`), 'late');
    // Visibility events are stopped at once. Blur listeners the page put on `window` before it was
    // patched can still fire until the page is reloaded; the popup says so (tested below).
    assert.deepEqual(v.events.filter((e) => /visibilitychange/.test(e)), []);
    assert.equal(await b.sw.eval(`chrome.action.getBadgeText({ tabId: ${await b.tabId(control)} })`), 'ON');

    const popup = await b.open(`chrome-extension://${b.extensionId}/popup.html?tabId=${await b.tabId(control)}`);
    await sleep(800);
    const notice = await popup.eval(`!document.getElementById('notice').checkVisibility() ? null : document.getElementById('notice-text').textContent`);
    assert.match(notice, /Tải lại trang một lần/);
    await screenshot(popup, 'popup-just-turned-on.png');
    await b.cdp.send('Target.closeTarget', { targetId: popup.targetId });

    await control.send('Page.reload');
    await sleep(800);
    await b.activate(control);
    await control.eval(`events.length = 0; 0`);
    await b.activate(blank);
    const after = await control.eval(VIEW);
    assert.equal(await control.eval(`window[Symbol.for('focuskeeper.active')]`), 'full');
    assert.equal(after.visibilityState, 'visible');
    assert.deepEqual(after.events, []);
  });

  await test('popup shows the site, its switch, and what the page sees', async () => {
    const tabId = await b.tabId(kept);
    const popup = await b.open(`chrome-extension://${b.extensionId}/popup.html?tabId=${tabId}`);
    await sleep(800);
    const ui = await popup.eval(`({
      host: document.getElementById('host').textContent,
      on: document.getElementById('site-toggle').checked,
      vis: document.getElementById('vis-pill').textContent,
      focus: document.getElementById('focus-pill').textContent,
      notice: !document.getElementById('notice').checkVisibility(),
      list: [...document.querySelectorAll('#site-list li span')].map(s => s.textContent),
    })`);
    assert.deepEqual(ui, {
      host: 'kept.test', on: true, vis: 'Visible', focus: 'Focused', notice: true,
      list: ['control.test', 'kept.test'],
    });
    await screenshot(popup, 'popup-on.png');
    await b.cdp.send('Target.closeTarget', { targetId: popup.targetId });
  });

  await test('popup on a browser page (no website) explains it can\'t run there', async () => {
    const popup = await b.open(`chrome-extension://${b.extensionId}/popup.html`);
    await sleep(500);
    const ui = await popup.eval(`({
      host: document.getElementById('host').textContent,
      disabled: document.getElementById('site-toggle').disabled,
      status: document.getElementById('status').checkVisibility(),
      notice: document.getElementById('notice').checkVisibility(),
    })`);
    assert.deepEqual(ui, { host: 'Trang này không hỗ trợ', disabled: true, status: false, notice: false });
    await b.cdp.send('Target.closeTarget', { targetId: popup.targetId });
  });

  await test('popup: turning a site off says the page stays kept until it is reloaded', async () => {
    await b.sw.eval(`FocusKeeper.setSite('control.test', false)`);
    const tabId = await b.tabId(control);
    const popup = await b.open(`chrome-extension://${b.extensionId}/popup.html?tabId=${tabId}`);
    await sleep(800);
    const ui = await popup.eval(`({
      on: document.getElementById('site-toggle').checked,
      notice: !document.getElementById('notice').checkVisibility() ? null : document.getElementById('notice-text').textContent,
    })`);
    assert.equal(ui.on, false);
    assert.match(ui.notice, /tải lại trang/);
    await screenshot(popup, 'popup-off-needs-reload.png');
    await b.cdp.send('Target.closeTarget', { targetId: popup.targetId });
    // After a reload the page sees the real state again.
    await control.send('Page.reload');
    await sleep(800);
    await b.activate(blank);
    const v = await control.eval(VIEW);
    assert.equal(v.visibilityState, 'hidden');
  });

  await test('"every site" mode keeps any site, except the ones turned off one by one', async () => {
    await b.sw.eval(`FocusKeeper.setAllSites(true)`);
    await b.sw.eval(`FocusKeeper.setSite('control.test', false)`);
    await b.sw.eval(`FocusKeeper.sync()`);
    const regs = await b.sw.eval(`chrome.scripting.getRegisteredContentScripts()`);
    assert.deepEqual(regs[0].matches, ['<all_urls>']);
    assert.deepEqual(regs[0].excludeMatches, ['*://control.test/*']);
    const other = await b.open(url('other.test'));
    const excluded = await b.open(url('control.test'));
    await b.activate(blank);
    assert.equal((await other.eval(VIEW)).visibilityState, 'visible');
    assert.equal((await excluded.eval(VIEW)).visibilityState, 'hidden');
    await b.sw.eval(`FocusKeeper.setAllSites(false)`);
    await b.sw.eval(`FocusKeeper.sync()`);
    const after = await b.sw.eval(`chrome.scripting.getRegisteredContentScripts()`);
    assert.deepEqual(after[0].matches, ['*://kept.test/*']);
  });

  await b.close();

  await test('settings survive a browser restart', async () => {
    b = await launch(userDataDir);
    // Give the extension a moment to start, as a person would before opening a page.
    await sleep(1000);
    const settings = await b.sw.eval(`FocusKeeper.getSettings()`);
    assert.deepEqual(settings.sites, ['kept.test']);
    const page = await b.open(url('kept.test'));
    await b.open('about:blank');
    const v = await page.eval(VIEW);
    assert.equal(v.visibilityState, 'visible');
    assert.equal(v.hasFocus, true);
    assert.deepEqual(v.events, []);
  });

  await b.close();
  server.close();
  fs.rmSync(userDataDir, { recursive: true, force: true });

  const failed = results.filter(([ok]) => !ok).length;
  console.log(`\n${results.length - failed} passed, ${failed} failed. Screenshots: ${OUT_DIR}`);
  process.exit(failed ? 1 : 0);
}

async function screenshot(page, name) {
  const size = await page.eval(`(() => { const r = document.body.getBoundingClientRect(); return { w: Math.ceil(r.width), h: Math.ceil(r.height) }; })()`);
  await page.send('Emulation.setDeviceMetricsOverride', { width: size.w, height: size.h, deviceScaleFactor: 2, mobile: false });
  await sleep(200);
  const { data } = await page.send('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(path.join(OUT_DIR, name), Buffer.from(data, 'base64'));
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
