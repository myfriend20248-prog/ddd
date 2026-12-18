// FocusKeeper: runs inside the page's own JavaScript world ("MAIN"), before the page's scripts.
// It makes the page believe its tab is always visible and focused:
//   document.visibilityState -> "visible", document.hidden -> false, document.hasFocus() -> true,
// and it stops the events a page uses to notice that you left (visibilitychange, window blur/focus, ...).
(() => {
  'use strict';

  // Run once per document, even when injected both at page load and by the popup.
  // 'full': in place before the page's scripts ran (normal page load).
  // 'late': added to a page that was already open, whose own blur/focus listeners on `window`
  //         were registered first and so can't all be stopped until the page is reloaded.
  const KEY = Symbol.for('focuskeeper.active');
  if (window[KEY]) return;
  try {
    Object.defineProperty(window, KEY, { value: document.readyState === 'loading' ? 'full' : 'late' });
  } catch (_) {
    return;
  }

  const D = Document.prototype;

  // ---- Make the replaced functions look like the browser's own ("[native code]") ----------------
  const nativeToString = Function.prototype.toString;
  const disguised = new WeakMap(); // our function -> the source text of the native one it replaces
  const toString = {
    toString() {
      return disguised.has(this) ? disguised.get(this) : Reflect.apply(nativeToString, this, arguments);
    },
  }.toString;
  disguised.set(toString, Reflect.apply(nativeToString, nativeToString, []));
  const disguise = (fake, real) => {
    disguised.set(fake, Reflect.apply(nativeToString, real, []));
    return fake;
  };
  Object.defineProperty(Function.prototype, 'toString', {
    ...Object.getOwnPropertyDescriptor(Function.prototype, 'toString'),
    value: toString,
  });

  // ---- Page Visibility API: always "visible" ----------------------------------------------------
  const realGetters = {};
  const fixGetter = (name, value) => {
    const desc = Object.getOwnPropertyDescriptor(D, name);
    if (!desc || typeof desc.get !== 'function') return;
    const realGet = desc.get;
    realGetters[name] = realGet;
    const fakeGet = {
      get [name]() {
        // On anything that is not a Document, let the browser throw its usual TypeError.
        if (!(this instanceof Document)) return Reflect.apply(realGet, this, []);
        return value;
      },
    };
    const get = Object.getOwnPropertyDescriptor(fakeGet, name).get;
    Object.defineProperty(D, name, { ...desc, get: disguise(get, realGet) });
  };
  fixGetter('hidden', false);
  fixGetter('visibilityState', 'visible');
  fixGetter('webkitHidden', false);
  fixGetter('webkitVisibilityState', 'visible');

  // ---- Focus: document.hasFocus() is always true --------------------------------------------------
  const realHasFocus = D.hasFocus;
  if (typeof realHasFocus === 'function') {
    const hasFocus = {
      hasFocus() {
        if (!(this instanceof Document)) return Reflect.apply(realHasFocus, this, arguments);
        return true;
      },
    }.hasFocus;
    Object.defineProperty(D, 'hasFocus', {
      ...Object.getOwnPropertyDescriptor(D, 'hasFocus'),
      value: disguise(hasFocus, realHasFocus),
    });
  }
  // The real answer, for our own decisions below.
  const windowReallyFocused = () => {
    try {
      return Reflect.apply(realHasFocus, document, []);
    } catch (_) {
      return true;
    }
  };

  // ---- Stop the events that tell a page you switched away --------------------------------------
  // These listeners are added to `window` in the capture phase before any page script runs, so they
  // are the first to see each event and can stop it before the page's own listeners (including
  // `onblur = ...` / `onvisibilitychange = ...` handlers) are called. Only real browser events
  // (isTrusted) are stopped; events a page fires itself still go through.
  const stop = (event) => {
    if (event.isTrusted) event.stopImmediatePropagation();
  };
  const isWindowLevel = (event) => event.target === window || event.target === document;

  // Tab hidden/shown, and Chrome's page lifecycle freeze/resume.
  for (const type of ['visibilitychange', 'webkitvisibilitychange', 'freeze', 'resume']) {
    window.addEventListener(type, stop, true);
  }
  // The window losing or getting back focus (Alt+Tab, clicking another app, switching tabs).
  window.addEventListener('blur', (event) => {
    // Window-level blur, or an element losing focus because the whole window lost it.
    if (isWindowLevel(event) || !windowReallyFocused()) stop(event);
  }, true);
  window.addEventListener('focusout', (event) => {
    if (!windowReallyFocused()) stop(event);
  }, true);
  window.addEventListener('focus', (event) => {
    if (isWindowLevel(event)) stop(event);
  }, true);
})();
