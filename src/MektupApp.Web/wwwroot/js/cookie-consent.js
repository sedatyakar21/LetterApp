// Çerez tercihi (KVKK). Tercih "bm-consent" çerezinde tutulur: "sürüm:izinli.kategoriler" (sunucuda CookieConsent).
// Sayfadaki kod isteğe bağlı bir kategoriyi kullanmadan önce bmCookies.allows("anahtar") sormalıdır; tercih değişince
// document üzerinde "bm:consent" olayı yayınlanır.
(function () {
    "use strict";

    const notice = document.getElementById("cookieNotice");
    const modalEl = document.getElementById("cookieModal");
    if (!notice || !modalEl) return;

    const root = document.documentElement;
    const { cookieName, version, maxAge } = modalEl.dataset;
    const switches = [...modalEl.querySelectorAll("[data-cookie-category]:not([disabled])")]; // zorunlular kapatılamaz
    const modal = window.bootstrap ? bootstrap.Modal.getOrCreateInstance(modalEl) : null;

    // Bildirim açıkken sağ alttaki düğmeler onun üstüne kayar.
    const syncHeight = () => notice.hidden
        ? root.style.removeProperty("--cookie-h")
        : root.style.setProperty("--cookie-h", `${notice.offsetHeight}px`);
    syncHeight();
    window.addEventListener("resize", syncHeight);

    function save(allowed) {
        const secure = location.protocol === "https:" ? "; Secure" : "";
        // Kategoriler nokta ile ayrılır: virgül çerez değerinde geçersizdir, sunucu (ASP.NET Core) öyle bir çerezi yok sayar.
        document.cookie = `${cookieName}=${version}:${allowed.join(".")}; Max-Age=${maxAge}; Path=/; SameSite=Lax${secure}`;
        // Önceki sürümün "Tamam" çerezi artık kullanılmıyor.
        document.cookie = "bm-cookie-ok=; Max-Age=0; Path=/";
        switches.forEach(s => s.checked = allowed.includes(s.dataset.cookieCategory));
        notice.hidden = true;
        syncHeight();
        modal?.hide();
        window.bmTheme?.consentChanged?.();
        document.dispatchEvent(new CustomEvent("bm:consent", { detail: allowed }));
    }

    document.addEventListener("click", (e) => {
        const choice = e.target.closest("[data-cookie-choice]")?.dataset.cookieChoice;
        if (choice) {
            const keys = switches.filter(s => choice === "all" || (choice === "selected" && s.checked)).map(s => s.dataset.cookieCategory);
            save(choice === "necessary" ? [] : keys);
            return;
        }
        if (e.target.closest("[data-cookie-open]")) {
            e.preventDefault();
            // Kaydedilmemiş değişiklik kalmasın: pencere kayıtlı tercihle açılır.
            switches.forEach(s => s.checked = window.bmCookies.allows(s.dataset.cookieCategory));
            modal?.show();
        }
    });
})();
