// Settings and helpers shared by the background worker and the popup.
//
// Settings (chrome.storage.local):
//   mode:     'sites' -> only the sites in `sites` are kept focused
//             'all'   -> every site is kept focused, except the ones in `excluded`
//   sites:    ['example.com', ...]
//   excluded: ['example.org', ...]

export const SCRIPT_ID = 'focuskeeper';
const DEFAULTS = { mode: 'sites', sites: [], excluded: [] };

export async function getSettings() {
  const s = await chrome.storage.local.get(DEFAULTS);
  return {
    mode: s.mode === 'all' ? 'all' : 'sites',
    sites: Array.isArray(s.sites) ? s.sites : [],
    excluded: Array.isArray(s.excluded) ? s.excluded : [],
  };
}

// The site key of a tab: its host name, for http(s) pages only.
export function hostOf(url) {
  try {
    const u = new URL(url);
    if (u.protocol !== 'http:' && u.protocol !== 'https:') return null;
    const host = u.hostname.toLowerCase();
    return /^[a-z0-9.-]+$/.test(host) ? host : null;
  } catch (_) {
    return null;
  }
}

export function isOnFor(settings, host) {
  if (!host) return false;
  return settings.mode === 'all' ? !settings.excluded.includes(host) : settings.sites.includes(host);
}

export const patternFor = (host) => `*://${host}/*`;

const without = (list, item) => list.filter((x) => x !== item);
const withItem = (list, item) => (list.includes(item) ? list : [...list, item].sort());

// Turn FocusKeeper on or off for one site, and apply it right away to its open tabs when turning on.
export async function setSite(host, on) {
  const s = await getSettings();
  if (s.mode === 'all') {
    await chrome.storage.local.set({ excluded: on ? without(s.excluded, host) : withItem(s.excluded, host) });
  } else {
    await chrome.storage.local.set({ sites: on ? withItem(s.sites, host) : without(s.sites, host) });
  }
  if (on) await applyToOpenTabs(patternFor(host));
}

// Switch between "every site" and "only chosen sites".
export async function setAllSites(on) {
  await chrome.storage.local.set({ mode: on ? 'all' : 'sites' });
  if (on) {
    const s = await getSettings();
    const tabs = await chrome.tabs.query({ url: ['http://*/*', 'https://*/*'] });
    await Promise.all(
      tabs.filter((t) => isOnFor(s, hostOf(t.url))).map((t) => applyToTab(t.id)),
    );
  }
}

// Patch a page that is already open, so no reload is needed.
export async function applyToTab(tabId) {
  try {
    await chrome.scripting.executeScript({
      target: { tabId, allFrames: true },
      files: ['inject.js'],
      world: 'MAIN',
      injectImmediately: true,
    });
    return true;
  } catch (_) {
    return false; // e.g. chrome:// pages or the Web Store, where extensions can't run
  }
}

async function applyToOpenTabs(urlPattern) {
  const tabs = await chrome.tabs.query({ url: urlPattern });
  await Promise.all(tabs.map((t) => applyToTab(t.id)));
}
