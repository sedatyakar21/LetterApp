// BiMektubum — kaydırma efektleri
//  - [data-reveal]        : ekrana girerken yumuşakça belirir (fade-up). Değer "left" / "right" / "zoom" olabilir.
//  - [data-reveal-group]  : içindeki [data-reveal] öğeleri sırayla (kademeli) belirir.
//  - [data-parallax="0.15"]: kaydırırken hafifçe yavaş hareket eder.
//  - Menü kaydırınca incelir; sayfanın aşağısında "başa dön" butonu çıkar.
// "Hareketi azalt" tercihinde ve JavaScript yokken içerik doğrudan görünür.
(function () {
    "use strict";

    const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    const root = document.documentElement;

    // ---------- Menü: kaydırınca incel ----------
    const header = document.querySelector(".site-header");
    const toTop = document.getElementById("toTop");
    let ticking = false;

    // Menü yapışkan (sticky) olduğu için incelince sayfa yüksekliği ve kaydırma konumu değişir. Tek eşik (ör. 12 px)
    // olursa incelme konumu eşiğin altına iter, menü geri büyür, konum yine eşiği aşar: sayfa titrer. Bu yüzden
    // incelme ve büyüme eşikleri arasında menünün boy farkından geniş bir aralık bırakılır.
    const SHRINK_AT = 64, EXPAND_AT = 8;

    function onScroll() {
        const y = window.scrollY;
        if (header) {
            if (y > SHRINK_AT) header.classList.add("scrolled");
            else if (y < EXPAND_AT) header.classList.remove("scrolled");
        }
        toTop?.classList.toggle("show", y > 600);
        if (!reduceMotion) parallax(y);
        ticking = false;
    }

    window.addEventListener("scroll", () => {
        if (!ticking) { ticking = true; requestAnimationFrame(onScroll); }
    }, { passive: true });

    toTop?.addEventListener("click", () =>
        window.scrollTo({ top: 0, behavior: reduceMotion ? "auto" : "smooth" }));

    // ---------- Parallax ----------
    const parallaxItems = [...document.querySelectorAll("[data-parallax]")];
    function parallax(y) {
        for (const el of parallaxItems) {
            const speed = parseFloat(el.dataset.parallax) || 0.15;
            const rect = el.getBoundingClientRect();
            if (rect.bottom < -200 || rect.top > window.innerHeight + 200) continue;
            el.style.transform = `translate3d(0, ${(y * speed).toFixed(1)}px, 0)`;
        }
    }

    onScroll();

    // ---------- WhatsApp yardım menüsü ----------
    const wa = document.getElementById("waHelp");
    if (wa) {
        const panel = document.getElementById("waPanel");
        const toggle = document.getElementById("waToggle");
        const setOpen = open => {
            panel.hidden = !open;
            wa.classList.toggle("open", open);
            toggle.setAttribute("aria-expanded", String(open));
            toggle.setAttribute("aria-label", open ? "WhatsApp yardım menüsünü kapat" : "WhatsApp yardım menüsünü aç");
            if (open) panel.querySelector(".wa-topics a")?.focus({ preventScroll: true });
        };
        toggle.addEventListener("click", () => setOpen(panel.hidden));
        document.getElementById("waClose")?.addEventListener("click", () => { setOpen(false); toggle.focus(); });
        document.addEventListener("keydown", e => {
            if (e.key === "Escape" && !panel.hidden) { setOpen(false); toggle.focus(); }
        });
        document.addEventListener("click", e => {
            if (!panel.hidden && !wa.contains(e.target)) setOpen(false);
        });
        // Bir konu seçilince WhatsApp yeni sekmede açılır; menüyü kapat.
        panel.querySelectorAll(".wa-topics a").forEach(a => a.addEventListener("click", () => setOpen(false)));
    }

    // ---------- Cep telefonu maskesi: [data-phone-mask] → "0532 111 22 33" ----------
    // Yalnızca rakam alınır; "+90" / "90" öneki atılır, başta 0 yoksa eklenir, en fazla 11 rakam.
    function phoneDigits(value) {
        let d = value.replace(/\D/g, "");
        if (d.length > 11 && d.startsWith("90")) d = d.slice(2);
        if (d.length > 0 && d[0] !== "0") d = "0" + d;
        return d.slice(0, 11);
    }
    function formatPhone(d) {
        const parts = [d.slice(0, 4), d.slice(4, 7), d.slice(7, 9), d.slice(9, 11)];
        return parts.filter(Boolean).join(" ");
    }
    document.querySelectorAll("input[data-phone-mask]").forEach(input => {
        input.setAttribute("inputmode", "numeric");
        input.setAttribute("maxlength", "14");
        const apply = () => {
            const caret = input.selectionStart ?? input.value.length;
            const before = phoneDigits(input.value.slice(0, caret)).length; // imlecin solundaki rakam sayısı
            const formatted = formatPhone(phoneDigits(input.value));
            if (formatted === input.value) return;
            input.value = formatted;
            // İmleç aynı rakamın arkasında kalsın.
            let pos = 0, seen = 0;
            while (pos < formatted.length && seen < before) { if (/\d/.test(formatted[pos])) seen++; pos++; }
            if (document.activeElement === input) input.setSelectionRange(pos, pos);
        };
        input.addEventListener("input", apply);
        // Yapıştırılan "+90 (532) 111-22-33" gibi değerler de düzelir; sayfa hata ile dönerse girilen değer biçimlenir.
        if (input.value) apply();
    });

    // ---------- Görünürken belirme ----------
    const items = document.querySelectorAll("[data-reveal]");
    if (reduceMotion || !("IntersectionObserver" in window) || items.length === 0) return;

    // Kademeli gecikme: grup içindeki sıraya göre
    document.querySelectorAll("[data-reveal-group]").forEach(group => {
        const step = parseInt(group.dataset.revealGroup, 10) || 90;
        group.querySelectorAll("[data-reveal]").forEach((el, i) =>
            el.style.setProperty("--reveal-delay", `${i * step}ms`));
    });

    root.classList.add("reveal-ready"); // gizleme sadece JS çalışıyorsa uygulanır

    const observer = new IntersectionObserver(entries => {
        for (const entry of entries) {
            if (!entry.isIntersecting) continue;
            entry.target.classList.add("revealed");
            observer.unobserve(entry.target); // bir kez oynat
        }
    }, { rootMargin: "0px 0px -8% 0px", threshold: 0.12 });

    items.forEach(el => observer.observe(el));
})();
