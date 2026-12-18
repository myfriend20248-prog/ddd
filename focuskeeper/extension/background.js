import {
  SCRIPT_ID, getSettings, hostOf, isOnFor, patternFor, setSite, setAllSites, applyToTab,
} from './lib.js';

// ---- Keep the page script registered for exactly the chosen sites --------------------------------
// The script is registered to run at document_start in the page's own world, in every frame, so it is
// in place before any of the page's scripts run, on every load, and after the browser restarts.
let queue = Promise.resolve();
function sync() {
  queue = queue.then(doSync, doSync);
  return queue;
}

async function doSync() {
  const s = await getSettings();
  const script = {
    id: SCRIPT_ID,
    js: ['inject.js'],
    runAt: 'document_start',
    allFrames: true,
    matchOriginAsFallback: true, // also about:blank / srcdoc / blob frames inside a chosen site
    world: 'MAIN',
    persistAcrossSessions: true,
  };
  if (s.mode === 'all') {
    script.matches = ['<all_urls>'];
    if (s.excluded.length) script.excludeMatches = s.excluded.map(patternFor);
  } else {
    script.matches = s.sites.map(patternFor);
  }

  const existing = await chrome.scripting.getRegisteredContentScripts({ ids: [SCRIPT_ID] });
  if (existing.length) await chrome.scripting.unregisterContentScripts({ ids: [SCRIPT_ID] });
  if (script.matches.length) await chrome.scripting.registerContentScripts([script]);

  await refreshAllBadges(s);
}

// ---- "ON" badge on tabs that are being kept focused ---------------------------------------------
chrome.action.setBadgeBackgroundColor({ color: '#16a34a' });

async function setBadge(tabId, url, settings) {
  const on = isOnFor(settings, hostOf(url || ''));
  try {
    await chrome.action.setBadgeText({ tabId, text: on ? 'ON' : '' });
    await chrome.action.setTitle({
      tabId,
      title: on ? 'FocusKeeper: đang giữ tab này luôn Visible + Focused' : 'FocusKeeper: đang tắt cho trang này',
    });
  } catch (_) {
    // The tab was closed in the meantime.
  }
}

async function refreshAllBadges(settings) {
  const tabs = await chrome.tabs.query({});
  await Promise.all(tabs.map((t) => setBadge(t.id, t.url, settings)));
}

chrome.tabs.onUpdated.addListener(async (tabId, change, tab) => {
  if (change.url || change.status) setBadge(tabId, tab.url, await getSettings());
});

// ---- Wiring -------------------------------------------------------------------------------------
chrome.runtime.onInstalled.addListener(() => sync());
chrome.runtime.onStartup.addListener(async () => {
  await sync();
  // Tabs the browser restores at startup can load before the page script is ready: patch them now.
  const s = await getSettings();
  const tabs = await chrome.tabs.query({ url: ['http://*/*', 'https://*/*'] });
  await Promise.all(tabs.filter((t) => isOnFor(s, hostOf(t.url))).map((t) => applyToTab(t.id)));
});
chrome.storage.onChanged.addListener((_, area) => {
  if (area === 'local') sync();
});

// Keyboard shortcut (Alt+Shift+F by default): turn the current site on or off.
chrome.commands.onCommand.addListener(async (command, tab) => {
  if (command !== 'toggle-site' || !tab) return;
  const host = hostOf(tab.url || '');
  if (!host) return;
  // Turning off takes full effect at the next reload; we don't reload for you, so no typed text is lost.
  await setSite(host, !isOnFor(await getSettings(), host));
});

// Exposed for the automated tests (see tests/run-tests.mjs).
self.FocusKeeper = { sync, getSettings, setSite, setAllSites, applyToTab };
