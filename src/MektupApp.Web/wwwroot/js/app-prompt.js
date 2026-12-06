// Telefon tarayıcısından girenlere mobil uygulamayı önerir ("Uygulamayı İndir" / "Web'den Devam Et").
//  - Android: Google Play adresi varsa. Uygulama yüklüyse (Chrome: navigator.getInstalledRelatedApps,
//    site.webmanifest → related_applications) gösterilmez.
//  - iPhone / iPad: App Store adresi ve uygulamaya özel indirim kampanyası varsa (sunucu data-ios-url'i yalnızca o
//    durumda doldurur). iOS'ta uygulamanın yüklü olup olmadığı web'den anlaşılamaz.
// Uygulamanın kendi içindeki web görünümünde (Android WebView "; wv)", iOS WKWebView: UA'da "Safari/" yok) gösterilmez.
// Seçim bu cihazda hatırlanır: "web" seçilirse 7 gün, mağazaya gidilirse 30 gün tekrar sorulmaz.
// Yeni bir "uygulamaya özel indirim" kampanyası başladıysa daha önce kapatılmış olsa da bir kez daha gösterilir.
(async function () {
    "use strict";

    const el = document.getElementById("appPrompt");
    if (!el) return;

    const ua = navigator.userAgent || "";
    const isAndroid = /Android/i.test(ua);
    // iPadOS 13+ masaüstü Safari gibi görünür ("Macintosh"); dokunmatik ekrandan ayırt edilir.
    const isIos = /iPhone|iPad|iPod/i.test(ua) || (/Macintosh/i.test(ua) && navigator.maxTouchPoints > 1);
    const inWebView = isAndroid ? /; wv\)/.test(ua) : isIos && !/Safari\//.test(ua);
    const storeUrl = isAndroid ? el.dataset.androidUrl : isIos ? el.dataset.iosUrl : null;
    if (!storeUrl || inWebView) return;

    el.querySelector("[data-app-prompt='store']").href = storeUrl;
    if (isIos) el.querySelector("[data-app-prompt-store]").textContent = "iPhone için App Store'da";

    const key = "bm-app-prompt";
    const day = 24 * 60 * 60 * 1000;
    const read = () => { try { return JSON.parse(localStorage.getItem(key) || "null"); } catch { return null; } };
    const offer = el.dataset.offer || null; // uygulamaya özel kampanyanın adresi (yoksa boş)
    const remember = (choice, days) => {
        try { localStorage.setItem(key, JSON.stringify({ choice, offer, until: Date.now() + days * day })); } catch { /* gizli sekme */ }
    };

    const saved = read();
    const newOffer = offer && (!saved || saved.offer !== offer);
    if (saved && saved.until > Date.now() && !newOffer) return;

    // Uygulama yüklüyse indirme önerilmez (destekleyen tarayıcılarda; desteklemeyende pencere her zamanki gibi açılır).
    if (typeof navigator.getInstalledRelatedApps === "function") {
        try {
            const apps = await navigator.getInstalledRelatedApps();
            if (apps && apps.length > 0) return;
        } catch { /* izin verilmedi / desteklenmiyor */ }
    }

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
