// Özlem sayacı (/sayac): seçilen tarihten bu yana geçen ya da o tarihe kalan gün / saat / dakika / saniye.
// Giriş yapmış üyenin sayacı hesabına kaydedilir (mobil uygulamada da aynı sayaç görünür; fotoğraf yalnızca sahibine verilir).
// Ziyaretçinin sayacı yalnızca bu tarayıcıda (localStorage) kalır; giriş yapınca "Hesabıma kaydet" ile hesaba taşınabilir.
// Fotoğraf saklanmadan / yüklenmeden önce tarayıcıda küçültülür.
(function () {
    "use strict";

    const $ = (id) => document.getElementById(id);
    const stage = $("counterStage");
    if (!stage) return;

    const remote = stage.dataset.signedIn === "true";
    const KEY = "bm-counter";
    const DEFAULTS = {
        since: { top: "Sensiz", bottom: "Geçti", topEmoji: "❤️", bottomEmoji: "😔" },
        until: { top: "Kavuşmamıza", bottom: "Kaldı", topEmoji: "❤️", bottomEmoji: "⏳" }
    };

    // ---------------- Tarayıcı deposu ----------------

    const loadLocal = () => {
        try {
            const s = JSON.parse(localStorage.getItem(KEY) || "null");
            return s && !isNaN(new Date(s.date)) ? s : null;
        } catch { return null; }
    };
    const storeLocal = (s) => {
        try { localStorage.setItem(KEY, JSON.stringify(s)); return true; }
        catch { return false; } // depolama dolu / gizli sekme
    };
    const clearLocal = () => { try { localStorage.removeItem(KEY); } catch { /* yok say */ } };

    // ---------------- Sunucu (üyeler) ----------------

    const form = $("counterForm");
    const token = () => form.querySelector('input[name="__RequestVerificationToken"]')?.value ?? "";

    async function api(url, { method = "POST", json, body } = {}) {
        const headers = { Accept: "application/json", RequestVerificationToken: token() };
        if (json) { headers["Content-Type"] = "application/json"; body = JSON.stringify(json); }
        const r = await fetch(url, { method, headers, body, credentials: "same-origin" });
        const data = await r.json().catch(() => null);
        // Oturum düşmüşse giriş sayfasına yönlendirilir (HTML döner).
        if (r.redirected || (r.ok && data === null)) throw new Error("Oturumunuz sona erdi. Sayfayı yenileyip tekrar giriş yapın.");
        if (!r.ok) throw new Error(data?.message || "İşlem tamamlanamadı. Lütfen tekrar deneyin.");
        return data;
    }

    /** Sayacı hesaba kaydeder; fotoğraf değiştiyse yükler / kaldırır. Sunucudaki son hâli döner. */
    async function saveRemote(s, previousImage) {
        let res = await api(stage.dataset.apiSave, {
            json: { date: s.date, mode: s.mode, topText: s.top, bottomText: s.bottom, topEmoji: s.topEmoji, bottomEmoji: s.bottomEmoji }
        });
        if (s.image && s.image.startsWith("data:")) {
            const fd = new FormData();
            fd.append("image", await (await fetch(s.image)).blob(), "sayac.jpg");
            res = await api(stage.dataset.apiImage, { body: fd });
        } else if (!s.image && previousImage) {
            res = await api(stage.dataset.apiImageRemove);
        }
        return res.counter;
    }

    function showError(message) {
        const box = $("counterError");
        if (!box) { alert(message); return; }
        box.textContent = message;
        box.hidden = !message;
    }

    // ---------------- Durum ----------------

    // Kayıt yoksa örnek sayaç: 30 gün önce, gece yarısı.
    const demo = () => {
        const d = new Date(); d.setHours(0, 0, 0, 0); d.setDate(d.getDate() - 30);
        return { date: d.toISOString(), mode: "since", ...DEFAULTS.since, image: null };
    };

    let saved = remote ? null : loadLocal(); // kalıcı sayaç (üyede sunucudaki, ziyaretçide tarayıcıdaki)
    let localOnly = null;                     // üyenin hesabında sayaç yokken bu tarayıcıda kalmış sayaç
    let current = saved ?? demo();

    // ---------------- Gösterim ----------------

    const two = (n) => String(n).padStart(2, "0");
    const fmt = new Intl.DateTimeFormat("tr-TR", { day: "numeric", month: "long", year: "numeric", hour: "2-digit", minute: "2-digit" });

    function render() {
        const s = current;
        $("cTopEmoji").textContent = s.topEmoji || "";
        $("cTopText").textContent = s.top || "";
        $("cBottomText").textContent = s.bottom || "";
        $("cBottomEmoji").textContent = s.bottomEmoji || "";
        // Fotoğraf kırpılmadan gösterilir (site.css .counter-bg).
        if (s.image) $("counterBg").style.setProperty("--counter-img", `url("${s.image}")`);
        else $("counterBg").style.removeProperty("--counter-img");
        stage.classList.toggle("has-image", !!s.image);
        $("cSince").textContent = `${fmt.format(new Date(s.date))} ${s.mode === "until" ? "tarihine kadar" : "tarihinden beri"}`;
        $("counterDemoNote").classList.toggle("d-none", !!(saved || localOnly));
        if ($("counterLocalNote")) $("counterLocalNote").hidden = !(localOnly && !saved);
        tick();
    }

    function tick() {
        const s = current;
        const target = new Date(s.date).getTime();
        const now = Date.now();
        let diff = s.mode === "until" ? target - now : now - target;
        const finished = s.mode === "until" && diff <= 0;
        diff = Math.max(0, Math.floor(diff / 1000));
        $("cDays").textContent = Math.floor(diff / 86400);
        $("cHours").textContent = two(Math.floor(diff / 3600) % 24);
        $("cMinutes").textContent = two(Math.floor(diff / 60) % 60);
        $("cSeconds").textContent = two(diff % 60);
        $("cUnits").hidden = finished;
        $("cDone").hidden = !finished;
    }

    const persisted = () => saved ?? localOnly ?? demo();

    // ---------------- Form ----------------

    const editBtn = $("counterEditBtn");
    const saveBtn = $("fSave");
    let draftImage = null; // formdaki fotoğraf (adres veya data URL; null = fotoğraf yok), kaydedilene kadar yalnızca önizlemede

    const pad = (n) => String(n).padStart(2, "0");
    const mode = () => form.querySelector("input[name=mode]:checked").value;

    function fillForm() {
        const s = current;
        const d = new Date(s.date);
        form.querySelector(`input[name=mode][value=${s.mode}]`).checked = true;
        $("cDate").value = `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
        $("cTime").value = `${pad(d.getHours())}:${pad(d.getMinutes())}`;
        $("fTopEmoji").value = s.topEmoji || "";
        $("fTopText").value = s.top || "";
        $("fBottomEmoji").value = s.bottomEmoji || "";
        $("fBottomText").value = s.bottom || "";
        $("fImage").value = "";
        draftImage = s.image || null;
        $("fImageRemove").hidden = !draftImage;
        $("fDelete").hidden = !saved;
        syncMode();
    }

    function formDate() {
        const [y, m, d] = ($("cDate").value || "").split("-").map(Number);
        const [hh, mm] = ($("cTime").value || "00:00").split(":").map(Number);
        return y ? new Date(y, m - 1, d, hh || 0, mm || 0) : null;
    }

    function syncMode() {
        const until = mode() === "until";
        $("cDateLabel").textContent = until ? "Hedef tarih" : "Başlangıç tarihi";
        $("modeHelp").textContent = until
            ? 'Kavuşacağınız güne kalan süreyi sayar (ör. "Kavuşmamıza 45 gün kaldı").'
            : 'Ayrılık gününden bu yana geçen süreyi sayar (ör. "Sensiz 120 gün geçti").';
        const d = formDate();
        const warn = $("cDateWarn");
        const msg = !d ? null
            : !until && d > new Date() ? 'Seçtiğiniz tarih henüz gelmedi; sayaç o ana kadar 0 gösterir. "Kalan süre"yi mi seçmek istersiniz?'
            : until && d < new Date() ? 'Seçtiğiniz tarih geçmişte; sayaç "Gün geldi!" gösterir. "Geçen süre"yi mi seçmek istersiniz?'
            : null;
        warn.hidden = !msg;
        warn.textContent = msg || "";
    }

    function openForm() {
        fillForm();
        form.hidden = false;
        editBtn.setAttribute("aria-expanded", "true");
        form.scrollIntoView({ behavior: "smooth", block: "start" });
    }
    function closeForm() {
        form.hidden = true;
        editBtn.setAttribute("aria-expanded", "false");
        current = persisted(); // önizlemedeki kaydedilmemiş değişiklikler geri alınır
        render();
    }

    // Form değiştikçe sahnede canlı önizleme.
    function preview() {
        const d = formDate();
        if (!d) return;
        current = {
            date: d.toISOString(), mode: mode(),
            top: $("fTopText").value.trim(), bottom: $("fBottomText").value.trim(),
            topEmoji: $("fTopEmoji").value.trim(), bottomEmoji: $("fBottomEmoji").value.trim(),
            image: draftImage
        };
        render();
    }

    form.addEventListener("input", (e) => {
        if (e.target.name === "mode") {
            // Yazılar değiştirilmemişse yeni türün hazır yazılarına geçilir.
            const to = DEFAULTS[mode()], from = DEFAULTS[mode() === "until" ? "since" : "until"];
            [["fTopText", "top"], ["fBottomText", "bottom"], ["fBottomEmoji", "bottomEmoji"]].forEach(([id, k]) => {
                if ($(id).value.trim() === from[k]) $(id).value = to[k];
            });
        }
        if (e.target.id !== "fImage") { syncMode(); preview(); }
    });

    $("fImage").addEventListener("change", async (e) => {
        const file = e.target.files?.[0];
        if (!file) return;
        try {
            draftImage = await shrink(file, 1600, 0.82);
            $("fImageRemove").hidden = false;
            preview();
        } catch {
            alert("Fotoğraf okunamadı. Lütfen başka bir fotoğraf seçin.");
            e.target.value = "";
        }
    });
    $("fImageRemove").addEventListener("click", () => {
        draftImage = null;
        $("fImage").value = "";
        $("fImageRemove").hidden = true;
        preview();
    });

    function busy(on) {
        if (saveBtn) { saveBtn.disabled = on; saveBtn.textContent = on ? "Kaydediliyor…" : "Kaydet"; }
        const up = $("counterUpload");
        if (up) up.disabled = on;
    }

    /** Sayacı kalıcı olarak kaydeder (üyede hesaba, ziyaretçide tarayıcıya). Başarılıysa true. */
    async function persist(s, previousImage) {
        if (remote) {
            busy(true);
            showError("");
            try {
                saved = await saveRemote(s, previousImage);
                localOnly = null;
                clearLocal(); // artık hesapta; tarayıcıdaki kopya gereksiz
                return true;
            } catch (err) {
                showError(err.message);
                return false;
            } finally { busy(false); }
        }
        let ok = storeLocal(s);
        // Depolama dolarsa fotoğraf biraz daha küçültülüp yeniden denenir.
        if (!ok && s.image) {
            s.image = await shrinkDataUrl(s.image, 1000, 0.7);
            ok = storeLocal(s);
        }
        if (!ok) {
            alert("Sayaç bu tarayıcıda kaydedilemedi (depolama dolu veya gizli sekme). Daha küçük bir fotoğraf deneyin.");
            return false;
        }
        saved = s;
        return true;
    }

    form.addEventListener("submit", async (e) => {
        e.preventDefault();
        preview();
        const s = current;
        if (!s.top && !s.bottom && !s.topEmoji && !s.bottomEmoji) {
            alert("Sayaca en az bir yazı veya emoji ekleyin.");
            return;
        }
        if (!await persist(s, saved?.image ?? null)) return;
        current = saved;
        form.hidden = true;
        editBtn.setAttribute("aria-expanded", "false");
        render();
        stage.scrollIntoView({ behavior: "smooth", block: "center" });
    });

    // Üye: bu tarayıcıda kalmış sayacı hesaba taşır.
    $("counterUpload")?.addEventListener("click", async () => {
        if (!localOnly || !await persist(localOnly, null)) return;
        current = saved;
        render();
    });

    $("fCancel").addEventListener("click", closeForm);
    $("fDelete").addEventListener("click", async () => {
        const where = remote ? "hesabınızdan" : "bu tarayıcıdan";
        if (!confirm(`Sayaç ve fotoğrafı ${where} silinsin mi?`)) return;
        if (remote) {
            try { await api(stage.dataset.apiDelete); }
            catch (err) { showError(err.message); return; }
        } else clearLocal();
        saved = null;
        closeForm();
    });
    editBtn.addEventListener("click", () => (form.hidden ? openForm() : closeForm()));
    document.querySelectorAll("[data-open-counter-form]").forEach((b) => b.addEventListener("click", openForm));

    // Tam ekran (destekleyen tarayıcılarda).
    const fs = $("counterFullscreen");
    if (!stage.requestFullscreen) fs.hidden = true;
    fs.addEventListener("click", () => {
        if (document.fullscreenElement) document.exitFullscreen();
        else stage.requestFullscreen().catch(() => { });
    });

    // ---------------- Fotoğraf küçültme ----------------

    function readAsDataUrl(file) {
        return new Promise((resolve, reject) => {
            const r = new FileReader();
            r.onload = () => resolve(r.result);
            r.onerror = reject;
            r.readAsDataURL(file);
        });
    }
    function shrinkDataUrl(src, max, quality) {
        return new Promise((resolve, reject) => {
            const img = new Image();
            img.onload = () => {
                const k = Math.min(1, max / Math.max(img.width, img.height));
                const c = document.createElement("canvas");
                c.width = Math.round(img.width * k);
                c.height = Math.round(img.height * k);
                c.getContext("2d").drawImage(img, 0, 0, c.width, c.height);
                resolve(c.toDataURL("image/jpeg", quality));
            };
            img.onerror = reject;
            img.src = src;
        });
    }
    async function shrink(file, max, quality) {
        if (!file.type.startsWith("image/")) throw new Error("not an image");
        return shrinkDataUrl(await readAsDataUrl(file), max, quality);
    }

    // ---------------- Başlangıç ----------------

    async function start() {
        if (remote) {
            try {
                saved = (await api(stage.dataset.api, { method: "GET" })).counter;
            } catch (err) {
                showError(`Sayacınız yüklenemedi: ${err.message}`);
            }
            if (!saved) localOnly = loadLocal();
            current = persisted();
        }
        render();
        setInterval(tick, 1000);
    }
    start();
})();
