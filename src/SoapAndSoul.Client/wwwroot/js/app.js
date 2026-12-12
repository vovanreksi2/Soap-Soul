// Small browser hooks the Blazor app calls through JS interop.

// App updates. Registered here, before Blazor starts, so a version that takes over while the app boots is not missed.
// The browser looks for a new service worker only on a full page load, which an installed app rarely gets (Android
// keeps it in the background), so it is asked again whenever the app comes back to the screen, and every hour.
// The new worker caches the new version and takes over (skipWaiting); the page keeps running the old one until it
// reloads, so 'controllerchange' is the moment to offer «Оновити».
const appUpdates = (() => {
    const sw = navigator.serviceWorker;
    let ready = false, listener = null;
    if (sw) {
        sw.register('service-worker.js', { updateViaCache: 'none' }).catch(() => {});
        sw.addEventListener('controllerchange', () => {
            ready = true;
            listener?.invokeMethodAsync('OnUpdateReady');
        });
        const check = () => sw.getRegistration().then(r => r?.update()).catch(() => {});
        document.addEventListener('visibilitychange', () => {
            if (document.visibilityState === 'visible') check();
        });
        setInterval(check, 60 * 60 * 1000);
    }
    return {
        /** Calls dotnetRef.OnUpdateReady() once a new version has taken over (now, if it already has). */
        watch(dotnetRef) {
            listener = dotnetRef;
            if (ready) dotnetRef.invokeMethodAsync('OnUpdateReady');
        },
        reload() {
            location.reload();
        },
    };
})();

window.soapAndSoul = {
    updates: appUpdates,

    /** Calls dotnetRef.FlushAsync() when the page is hidden (app switched, screen off, tab closed). */
    onHidden(dotnetRef) {
        const handler = () => {
            if (document.visibilityState === 'hidden') dotnetRef.invokeMethodAsync('FlushAsync');
        };
        document.addEventListener('visibilitychange', handler);
        window.addEventListener('pagehide', handler);
        return {
            dispose() {
                document.removeEventListener('visibilitychange', handler);
                window.removeEventListener('pagehide', handler);
            },
        };
    },

    /** Calls dotnetRef.OnVisibilityChanged(visible) when the page is hidden or shown again (the brewing timer pauses while hidden). */
    onVisibility(dotnetRef) {
        const handler = () => dotnetRef.invokeMethodAsync('OnVisibilityChanged', document.visibilityState === 'visible');
        const hide = () => dotnetRef.invokeMethodAsync('OnVisibilityChanged', false);
        document.addEventListener('visibilitychange', handler);
        window.addEventListener('pagehide', hide);
        return {
            dispose() {
                document.removeEventListener('visibilitychange', handler);
                window.removeEventListener('pagehide', hide);
            },
        };
    },

    /**
     * The layer stack (EscapeStack) is the one judge of the top layer. Escape calls dotnetRef.OnEscape(leftField, null),
     * which closes the top layer; a focused field is left first, so its change is kept. A swipe down on a sheet's grabber
     * or title calls OnEscape(false, layer), which closes that sheet only if it is the top layer; Escape is ignored while
     * such a close is pending. Enter in a single-line field of a sheet (or with nothing focused) presses the sheet's main
     * button, marked data-main, if dotnetRef.IsTop(layer) says the sheet is on top; Enter in a search field only hides
     * the keyboard. Sheets and the photo viewer carry their layer id in data-layer.
     */
    onEscape(dotnetRef) {
        const textTypes = ['text', 'search', 'number', 'email', 'tel', 'url', 'password', 'date', 'time', 'datetime-local', 'month', 'week'];
        const isLine = el => el?.tagName === 'INPUT' && textTypes.includes(el.type);
        const isField = el => !!el && (isLine(el) || el.tagName === 'TEXTAREA' || el.tagName === 'SELECT' || el.isContentEditable);
        const layerOf = el => Number(el.dataset.layer);
        const escape = (leftField, layer) => dotnetRef.invokeMethodAsync('OnEscape', leftField, layer ?? null);
        const handles = '.grabber, .sheet-title-row, .sheet-head > .sheet-hint, .form-title, .form-head > .dialog-title';
        let swipeClosing = false;
        const newestSheet = () => {
            let top = null;
            for (const el of document.querySelectorAll('[data-layer]')) {
                if (!top || layerOf(el) > layerOf(top)) top = el;
            }
            return top?.classList.contains('sheet') ? top : null;
        };
        const onKey = e => {
            if (e.defaultPrevented || e.isComposing || e.repeat) return;
            if (e.key === 'Escape') {
                e.preventDefault();
                if (swipeClosing) return;
                const field = document.activeElement;
                if (isField(field)) {
                    field.blur();
                    setTimeout(() => escape(true));
                } else {
                    escape(false);
                }
                return;
            }
            if (e.key !== 'Enter' || e.shiftKey || e.altKey || e.ctrlKey || e.metaKey) return;
            const target = e.target;
            if (target?.tagName === 'INPUT' && target.type === 'search') {
                if (target.closest('.sheet')) {
                    e.preventDefault();
                    target.blur();
                }
                return;
            }
            const sheet = target === document.body ? newestSheet() : isLine(target) ? target.closest('.sheet[data-layer]') : null;
            const main = sheet?.querySelector('[data-main]');
            if (!main || main.disabled) return;
            e.preventDefault();
            if (target !== document.body) target.blur();
            const layer = layerOf(sheet);
            setTimeout(async () => {
                if (!await dotnetRef.invokeMethodAsync('IsTop', layer) || !sheet.isConnected) return;
                const now = sheet.querySelector('[data-main]');
                if (now && !now.disabled) now.click();
            });
        };
        const onDown = e => {
            if (e.button > 0 || !e.target.closest) return;
            const handle = e.target.matches('.sheet-head, .form-head') ? e.target : e.target.closest(handles);
            const sheet = handle?.closest('.sheet[data-layer]');
            if (!sheet || swipeClosing || e.target.closest('button, input, textarea, select, a, label')) return;
            const y0 = e.clientY;
            let dy = 0, dragging = false;
            const settle = () => {
                if (!sheet.isConnected) return;
                sheet.style.transition = 'transform .18s ease-out';
                sheet.style.transform = '';
                setTimeout(() => {
                    if (sheet.style.transform === '') sheet.style.transition = '';
                }, 200);
            };
            const move = ev => {
                dy = Math.max(0, ev.clientY - y0);
                if (!dragging && dy < 8) return;
                if (!dragging) sheet.getAnimations?.().forEach(a => a.finish());
                dragging = true;
                sheet.style.transition = 'none';
                sheet.style.transform = `translateY(${dy}px)`;
            };
            const end = ev => {
                window.removeEventListener('pointermove', move);
                window.removeEventListener('pointerup', end);
                window.removeEventListener('pointercancel', end);
                if (!dragging) return;
                const swallow = c => {
                    window.removeEventListener('click', swallow, true);
                    if (c.target instanceof Node && (c.target.contains(sheet) || sheet.contains(c.target))) {
                        c.preventDefault();
                        c.stopPropagation();
                    }
                };
                window.addEventListener('click', swallow, true);
                setTimeout(() => window.removeEventListener('click', swallow, true), 300);
                if (ev.type !== 'pointerup' || dy <= Math.min(120, sheet.offsetHeight / 4)) {
                    settle();
                    return;
                }
                swipeClosing = true;
                sheet.style.transition = 'transform .18s ease-out';
                sheet.style.transform = 'translateY(100%)';
                setTimeout(async () => {
                    try { await escape(false, layerOf(sheet)); }
                    finally {
                        swipeClosing = false;
                        requestAnimationFrame(settle);
                    }
                }, 160);
            };
            window.addEventListener('pointermove', move);
            window.addEventListener('pointerup', end);
            window.addEventListener('pointercancel', end);
        };
        document.addEventListener('keydown', onKey);
        document.addEventListener('pointerdown', onDown);
        return {
            dispose() {
                document.removeEventListener('keydown', onKey);
                document.removeEventListener('pointerdown', onDown);
            },
        };
    },

    /** Scrolls a swipe row back to its resting position. */
    resetSwipe(el) {
        el?.scrollTo({ left: 0, behavior: 'smooth' });
    },

    /**
     * Keeps the screen on while brewing. The browser drops the lock when the page is hidden, so it is asked for
     * again when the page is visible. Does nothing where the Wake Lock API is missing or refused.
     */
    keepAwake() {
        let lock = null, disposed = false;
        const request = async () => {
            if (disposed || document.visibilityState !== 'visible' || !navigator.wakeLock) return;
            try { lock = await navigator.wakeLock.request('screen'); } catch { lock = null; }
            if (disposed) lock?.release().catch(() => {});
        };
        document.addEventListener('visibilitychange', request);
        request();
        return {
            dispose() {
                disposed = true;
                document.removeEventListener('visibilitychange', request);
                lock?.release().catch(() => {});
            },
        };
    },

    back() {
        history.back();
    },

    /**
     * Focuses a field being edited in place. A fresh name (a new recipe or variant) is selected so typing replaces it;
     * otherwise the caret goes to the end, because a selection makes the caret hard to drag on Android.
     * Number inputs have no caret position to set, so they are selected.
     */
    focus(el, selectAll) {
        if (!el) return;
        el.focus();
        if (selectAll || el.type === 'number') {
            el.select?.();
        } else {
            const end = el.value.length;
            el.setSelectionRange?.(end, end);
        }
    },

    /** Web Speech API, preferring on-device recognition (Chrome's processLocally) when available. */
    speech: {
        supported() {
            return !!(window.SpeechRecognition || window.webkitSpeechRecognition);
        },

        async start(dotnetRef, lang) {
            const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;
            const rec = new Recognition();
            rec.lang = lang;
            rec.continuous = true;
            rec.interimResults = true;

            let onDevice = false;
            if ('processLocally' in rec && typeof Recognition.available === 'function') {
                const options = { langs: [lang], processLocally: true };
                try {
                    const status = await Recognition.available(options);
                    if (status === 'available') {
                        rec.processLocally = true;
                        onDevice = true;
                    } else if (status === 'downloadable' && typeof Recognition.install === 'function') {
                        // Fetch the language pack for next time; this session uses the default engine.
                        Recognition.install(options).catch(() => {});
                    }
                } catch { /* fall back to the default engine */ }
            }

            let error = null;
            rec.onresult = e => {
                let final = '', interim = '';
                for (let i = e.resultIndex; i < e.results.length; i++) {
                    const text = e.results[i][0].transcript;
                    if (e.results[i].isFinal) final += text; else interim += text;
                }
                dotnetRef.invokeMethodAsync('OnResult', final, interim);
            };
            rec.onerror = e => { error = e.error; };
            rec.onend = () => dotnetRef.invokeMethodAsync('OnEnd', error);
            rec.start();

            return {
                isOnDevice: () => onDevice,
                stop: () => rec.stop(),
                abort: () => rec.abort(),
            };
        },
    },
};
