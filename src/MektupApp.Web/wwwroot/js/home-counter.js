// Ana sayfa: kullanıcının özlem sayacı varsa üst bölümdeki görselin yerinde canlı gösterilir; tıklayınca /sayac açılır.
// Üyenin sayacı sunucudan (data-counter) gelir; ziyaretçinin sayacı bu tarayıcıda (localStorage "bm-counter", counter.js) durur.
(function () {
    "use strict";

    const box = document.getElementById("homeCounter");
    if (!box) return;

    let s = null;
    try { s = box.dataset.counter ? JSON.parse(box.dataset.counter) : null; } catch { s = null; }
    // Hesabında sayaç olmayan üye ya da ziyaretçi: tarayıcıda kalmış sayaç.
    if (!s) {
        try { s = JSON.parse(localStorage.getItem("bm-counter") || "null"); } catch { s = null; }
    }
    const art = document.getElementById("heroArt");
    if (!s || isNaN(new Date(s.date))) { box.hidden = true; if (art) art.hidden = false; return; }

    const el = (k) => box.querySelector(`[data-c="${k}"]`);
    const two = (n) => String(n).padStart(2, "0");
    el("topEmoji").textContent = s.topEmoji || "";
    el("top").textContent = s.top || "";
    el("bottom").textContent = s.bottom || "";
    el("bottomEmoji").textContent = s.bottomEmoji || "";
    if (s.image) {
        // Fotoğraf kırpılmadan gösterilir (site.css .counter-bg); kart yüksekliği fotoğrafın oranına göre ayarlanır
        // (en fazla genişliğin 1,25 katı, en az CSS'teki min-height). Mobil uygulamadaki kartla aynı kural.
        el("bg").style.setProperty("--counter-img", `url("${s.image}")`);
        box.classList.add("has-image");
        const img = new Image();
        img.onload = () => {
            if (img.naturalWidth > 0) box.style.aspectRatio = String(Math.max(img.naturalWidth / img.naturalHeight, 1 / 1.25));
        };
        img.src = s.image;
    }

    function tick() {
        const target = new Date(s.date).getTime();
        let diff = s.mode === "until" ? target - Date.now() : Date.now() - target;
        const finished = s.mode === "until" && diff <= 0;
        diff = Math.max(0, Math.floor(diff / 1000));
        el("days").textContent = Math.floor(diff / 86400);
        el("hours").textContent = two(Math.floor(diff / 3600) % 24);
        el("minutes").textContent = two(Math.floor(diff / 60) % 60);
        el("seconds").textContent = two(diff % 60);
        el("units").hidden = finished;
        el("done").hidden = !finished;
    }

    tick();
    setInterval(tick, 1000);
    if (art) art.hidden = true;
    box.hidden = false;
})();
