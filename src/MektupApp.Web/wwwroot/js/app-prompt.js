// Android tarayıcıdan girenlere mobil uygulamayı önerir ("Uygulamayı İndir" / "Web'den Devam Et").
// Seçim bu cihazda hatırlanır: "web" seçilirse 7 gün, mağazaya gidilirse 30 gün tekrar sorulmaz.
// Uygulamanın kendi içindeki web görünümünde (Android WebView, UA'da "; wv)") hiç gösterilmez.
(function () {
    "use strict";

    const el = document.getElementById("appPrompt");
    if (!el) return;

    const ua = navigator.userAgent || "";
    const isAndroid = /Android/i.test(ua);
    const inWebView = /; wv\)/.test(ua);
    if (!isAndroid || inWebView) return;

    const key = "bm-app-prompt";
    const day = 24 * 60 * 60 * 1000;
    const read = () => { try { return JSON.parse(localStorage.getItem(key) || "null"); } catch { return null; } };
    const remember = (choice, days) => {
        try { localStorage.setItem(key, JSON.stringify({ choice, until: Date.now() + days * day })); } catch { /* gizli sekme */ }
    };

    const saved = read();
    if (saved && saved.until > Date.now()) return;

    let lastFocus = null;
    function show() {
        lastFocus = document.activeElement;
        el.hidden = false;
        document.body.classList.add("app-prompt-open");
        requestAnimationFrame(() => el.classList.add("is-open"));
        el.querySelector("[data-app-prompt='store']")?.focus();
    }
    function hide() {
        el.classList.remove("is-open");
        document.body.classList.remove("app-prompt-open");
        el.hidden = true;
        lastFocus?.focus?.();
    }

    el.addEventListener("click", (e) => {
        const action = e.target.closest("[data-app-prompt]")?.dataset.appPrompt;
        if (action === "web") { remember("web", 7); hide(); }
        else if (action === "store") { remember("store", 30); hide(); }
        else if (e.target === el) { remember("web", 7); hide(); } // karartılmış alana dokunuldu
    });
    document.addEventListener("keydown", (e) => {
        if (e.key === "Escape" && !el.hidden) { remember("web", 7); hide(); }
    });

    // Çerez bildirimi açıksa önce o kapansın; iki pencere üst üste binmesin.
    const cookieNotice = document.getElementById("cookieNotice");
    const start = () => setTimeout(show, 800);
    if (cookieNotice && !cookieNotice.hidden) document.addEventListener("bm:consent", start, { once: true });
    else start();
})();
