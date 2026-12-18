import { getSettings, hostOf, isOnFor, setSite, setAllSites } from './lib.js';

const $ = (id) => document.getElementById(id);
const el = {
  host: $('host'),
  siteToggle: $('site-toggle'),
  siteHint: $('site-hint'),
  status: $('status'),
  visPill: $('vis-pill'),
  focusPill: $('focus-pill'),
  notice: $('notice'),
  noticeText: $('notice-text'),
  reload: $('reload'),
  allToggle: $('all-toggle'),
  allHint: $('all-hint'),
  listSection: $('list-section'),
  listTitle: $('list-title'),
  list: $('site-list'),
};

let tab = null;
let host = null;

// The popup normally works on the active tab. `?tabId=` lets the tests open it for a given tab.
async function findTab() {
  const id = Number(new URLSearchParams(location.search).get('tabId'));
  if (id) return chrome.tabs.get(id);
  const [active] = await chrome.tabs.query({ active: true, currentWindow: true });
  return active;
}

// Ask the page itself what it sees right now.
async function readPage() {
  if (!tab || !host) return null;
  try {
    const [res] = await chrome.scripting.executeScript({
      target: { tabId: tab.id },
      world: 'MAIN',
      func: () => ({
        visibility: document.visibilityState,
        focused: document.hasFocus(),
        kept: window[Symbol.for('focuskeeper.active')] || null, // 'full', 'late' or null
      }),
    });
    return res && res.result;
  } catch (_) {
    return null;
  }
}

function setPill(pill, good, text) {
  pill.textContent = text;
  pill.classList.toggle('ok', good);
  pill.classList.toggle('bad', !good);
}

async function render() {
  const settings = await getSettings();
  const on = isOnFor(settings, host);

  // Current site
  el.host.textContent = host || 'Trang này không hỗ trợ';
  el.siteToggle.checked = on;
  el.siteToggle.disabled = !host;
  if (!host) {
    el.siteHint.textContent = 'Tiện ích chỉ chạy trên trang web http/https, không chạy trên trang cài đặt của trình duyệt hay cửa hàng tiện ích.';
  } else if (on) {
    el.siteHint.textContent = 'Trang này luôn thấy tab đang hiển thị và đang được focus.';
  } else {
    el.siteHint.textContent = 'Bật để trang này luôn thấy tab đang hiển thị và đang được focus.';
  }

  // What the page sees, and whether it matches the setting
  const page = await readPage();
  el.status.hidden = !page;
  el.notice.hidden = true;
  if (page) {
    setPill(el.visPill, page.visibility === 'visible', page.visibility === 'visible' ? 'Visible' : 'Hidden');
    setPill(el.focusPill, page.focused, page.focused ? 'Focused' : 'Not focused');
    if (!on && page.kept) {
      el.notice.hidden = false;
      el.noticeText.textContent = 'Đã tắt. Trang vẫn được giữ focus cho tới khi bạn tải lại trang.';
    } else if (on && !page.kept) {
      el.notice.hidden = false;
      el.noticeText.textContent = 'Chưa áp dụng được cho trang đang mở. Hãy tải lại trang.';
    } else if (on && page.kept === 'late') {
      el.notice.hidden = false;
      el.noticeText.textContent = 'Đã bật cho trang đang mở. Tải lại trang một lần để chặn được cả những sự kiện rời tab mà trang đã đăng ký từ trước.';
    }
  }

  // Every site / chosen sites
  el.allToggle.checked = settings.mode === 'all';
  el.allHint.textContent = settings.mode === 'all'
    ? 'Bật: mọi trang, trừ trang bạn tắt riêng'
    : 'Tắt: chỉ các trang bạn chọn';

  const list = settings.mode === 'all' ? settings.excluded : settings.sites;
  el.listSection.hidden = list.length === 0;
  el.listTitle.textContent = settings.mode === 'all'
    ? `Trang đã tắt riêng (${list.length})`
    : `Trang đang được giữ focus (${list.length})`;
  el.list.replaceChildren(...list.map((h) => {
    const li = document.createElement('li');
    const name = document.createElement('span');
    name.textContent = h;
    const remove = document.createElement('button');
    remove.type = 'button';
    remove.textContent = '×';
    remove.title = settings.mode === 'all' ? `Bật lại cho ${h}` : `Bỏ ${h}`;
    remove.addEventListener('click', async () => {
      // In "every site" mode the list holds exceptions, so removing one turns the site back on.
      await setSite(h, settings.mode === 'all');
      render();
    });
    li.append(name, remove);
    return li;
  }));
}

el.siteToggle.addEventListener('change', async () => {
  if (!host) return;
  await setSite(host, el.siteToggle.checked);
  render();
});

el.allToggle.addEventListener('change', async () => {
  await setAllSites(el.allToggle.checked);
  render();
});

el.reload.addEventListener('click', async () => {
  if (!tab) return;
  await chrome.tabs.reload(tab.id);
  setTimeout(render, 800);
});

(async () => {
  tab = await findTab();
  host = tab ? hostOf(tab.url || '') : null;
  await render();
  // Keep the "what the page sees" panel live while the popup is open.
  setInterval(render, 1000);
})();
