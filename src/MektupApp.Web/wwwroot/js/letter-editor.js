// "Mektup Yaz" ekranı: canlı önizleme, sayfa sayısı ve tahmini fiyat.
// Kesin fiyat sunucuda domain'deki LetterPricingPolicy ile hesaplanır; buradaki sadece tahmindir.
(function () {
    const cfg = window.letterEditor;
    const $ = (id) => document.getElementById(id);
    const form = $("letterForm");
    const field = (name) => form.elements[name];

    // ---------------- Biçimli mektup editörü ----------------
    // contenteditable alan; kalın / italik / altı çizili / renk seçili metne uygulanır (tarayıcının execCommand'ı).
    // Her değişiklikte içerik sunucudaki LetterRichText ile aynı dar biçime çevrilir: <b>, <i>, <u>,
    // <span class="rt-ink-…"> ve "\n". Düz metin "Content", biçimli metin "ContentFormatted" gizli alanına yazılır.
    const editor = $("letterEditor");
    const inkHex = { Black: "#222222", Navy: "#1f3a68", Burgundy: "#7a1f33" };
    const inkFromColor = (c) => {
        if (!c) return null;
        c = c.replace(/\s/g, "").toLowerCase();
        const m = c.match(/^rgba?\((\d+),(\d+),(\d+)/);
        if (m) c = "#" + [m[1], m[2], m[3]].map(n => Number(n).toString(16).padStart(2, "0")).join("");
        if (c === "#222") c = "#222222";
        return Object.keys(inkHex).find(k => inkHex[k] === c) ?? null;
    };
    const encode = (t) => t.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");
    const blockTags = new Set(["DIV", "P", "LI", "H1", "H2", "H3", "H4", "H5", "H6", "BLOCKQUOTE", "PRE"]);

    function serializeEditor() {
        const runs = [];
        let text = "";
        const append = (value, style) => {
            if (!value) return;
            const last = runs[runs.length - 1];
            const same = last && last.b === style.b && last.i === style.i && last.u === style.u && last.ink === style.ink;
            if (same) last.t += value; else runs.push({ ...style, t: value });
            text += value;
        };
        const walk = (node, style) => {
            for (const child of node.childNodes) {
                if (child.nodeType === Node.TEXT_NODE) { append(child.nodeValue.replace(/ /g, " "), style); continue; }
                if (child.nodeType !== Node.ELEMENT_NODE) continue;
                const tag = child.tagName;
                if (tag === "BR") { append("\n", style); continue; }
                if (blockTags.has(tag) && text && !text.endsWith("\n")) append("\n", style);
                const s = { ...style };
                if (tag === "B" || tag === "STRONG") s.b = true;
                if (tag === "I" || tag === "EM") s.i = true;
                if (tag === "U" || tag === "INS") s.u = true;
                if (tag === "FONT") s.ink = inkFromColor(child.getAttribute("color")) ?? s.ink;
                if (tag === "SPAN" || tag === "FONT") {
                    const st = child.style;
                    if (st.fontWeight === "bold" || Number(st.fontWeight) >= 600) s.b = true;
                    if (st.fontStyle === "italic") s.i = true;
                    if (st.textDecorationLine?.includes("underline") || st.textDecoration?.includes("underline")) s.u = true;
                    const cls = [...child.classList].find(c => c.startsWith("rt-ink-"));
                    s.ink = inkFromColor(st.color) ?? (cls ? cls.slice(7) : s.ink);
                }
                walk(child, s);
            }
        };
        walk(editor, { b: false, i: false, u: false, ink: null });
        // Bloğun sonundaki <br> tarayıcıda boş satır göstermez: metinde de sayılmaz.
        let leaf = editor;
        while (leaf.lastChild) leaf = leaf.lastChild;
        if (leaf.nodeName === "BR" && text.endsWith("\n")) {
            text = text.slice(0, -1);
            const last = runs[runs.length - 1];
            last.t = last.t.slice(0, -1);
            if (!last.t) runs.pop();
        }
        const html = runs.map(r => {
            let h = encode(r.t);
            if (r.ink) h = `<span class="rt-ink-${r.ink}">${h}</span>`;
            if (r.u) h = `<u>${h}</u>`;
            if (r.i) h = `<i>${h}</i>`;
            if (r.b) h = `<b>${h}</b>`;
            return h;
        }).join("");
        return { text, html };
    }

    // Sunucudan gelen (temizlenmiş) biçimli metin editöre: renkler editörün kendi <font> biçimine, satır sonları <br>'ye.
    function loadEditor(html) {
        if (!html) { editor.innerHTML = ""; return; }
        let h = html
            .replace(/<span class="rt-ink-(\w+)">/g, (m, ink) => `<font color="${inkHex[ink] ?? inkHex.Black}">`)
            .replace(/<\/span>/g, "</font>")
            .replace(/\n/g, "<br>");
        if (html.endsWith("\n")) h += "<br>";
        editor.innerHTML = h;
    }

    function syncContent() {
        const { text, html } = serializeEditor();
        field("Content").value = text;
        field("ContentFormatted").value = html;
        editor.classList.toggle("is-empty", text.length === 0);
        return { text, html };
    }

    loadEditor(field("ContentFormatted").value || encode(field("Content").value || ""));
    try { document.execCommand("styleWithCSS", false, false); } catch { /* eski tarayıcı */ }

    const toolbar = $("editorToolbar");
    const inEditor = (node) => node && (node === editor || editor.contains(node));
    // Araç çubuğundaki düğmeler odağı ve seçimi editörden almasın.
    toolbar.addEventListener("mousedown", (e) => { if (e.target.closest(".editor-btn, .dropdown-item")) e.preventDefault(); });

    function updateToolbar() {
        const sel = document.getSelection();
        const active = sel && inEditor(sel.anchorNode);
        toolbar.querySelectorAll("[data-cmd]").forEach(b => {
            if (b.dataset.cmd === "removeFormat") return;
            let on = false;
            try { on = active && document.queryCommandState(b.dataset.cmd); } catch { /* yok */ }
            b.classList.toggle("active", !!on);
            b.setAttribute("aria-pressed", on ? "true" : "false");
        });
        let ink = null;
        try { if (active) ink = inkFromColor(document.queryCommandValue("foreColor")); } catch { /* yok */ }
        swapClass($("inkBar"), "ink-dot-", ink ?? enumNames.Ink[field("Ink").value]);
    }

    toolbar.querySelectorAll("[data-cmd]").forEach(b => b.addEventListener("click", () => {
        editor.focus();
        document.execCommand(b.dataset.cmd, false, null);
        updateToolbar();
    }));
    toolbar.querySelectorAll("[data-ink]").forEach(b => b.addEventListener("click", () => {
        const ink = b.dataset.ink;
        const sel = document.getSelection();
        if (sel && !sel.isCollapsed && inEditor(sel.anchorNode)) {
            editor.focus();
            document.execCommand("foreColor", false, inkHex[ink]);
        } else {
            // Seçim yoksa tüm mektubun mürekkebi değişir.
            field("Ink").value = String(enumNames.Ink.indexOf(ink));
            field("Ink").dispatchEvent(new Event("change", { bubbles: true }));
        }
        updateToolbar();
    }));
    document.addEventListener("selectionchange", () => { if (inEditor(document.getSelection()?.anchorNode)) updateToolbar(); });
    editor.addEventListener("keyup", updateToolbar);

    // Yapıştırma ve sürükleme yalnızca düz metin: başka sayfalardan gelen biçim, bağlantı, görsel alınmaz.
    editor.addEventListener("paste", (e) => {
        e.preventDefault();
        const text = (e.clipboardData || window.clipboardData)?.getData("text/plain") ?? "";
        document.execCommand("insertText", false, text.replace(/\r\n?/g, "\n"));
    });
    editor.addEventListener("drop", (e) => e.preventDefault());

    const enumNames = {
        Font: ["Serif", "Sans", "Handwriting", "Elegant", "Ornate"],
        Ink: ["Black", "Navy", "Burgundy"],
        Size: ["Small", "Medium", "Large"]
    };

    // Kağıt / zarf renkleri Yönetim → Renkler'den: seçeneğin data-hex değeri (zarfta koyu / açık renk sınıfı data-class).
    const selectedOption = (name) => field(name).selectedOptions[0];
    function applyPaperColor(el) {
        const hex = selectedOption("Paper")?.dataset.hex || "#ffffff";
        el.style.setProperty("--paper-color", hex);
        el.style.backgroundColor = hex;
    }
    function applyEnvelopeColor(el) {
        const o = selectedOption("Envelope");
        el.style.background = o?.dataset.hex || "#ffffff";
        el.classList.remove("env-dark", "env-pale");
        if (o?.dataset.class) el.classList.add(o.dataset.class);
    }

    function swapClass(el, prefix, value) {
        [...el.classList].filter(c => c.startsWith(prefix)).forEach(c => el.classList.remove(c));
        el.classList.add(prefix + value);
    }

    // Domain'deki LetterPages.Count ile aynı kural: her paragraf seçilen yazı tipi / boyutunda kaç satır
    // tutuyorsa o kadar satır; ilk sayfaya (adres bloğu yüzünden) daha az satır sığar.
    function pageCount(text) {
        const layout = cfg.pageLayout;
        const font = enumNames.Font[field("Font").value], size = enumNames.Size[field("Size").value];
        const perLine = layout.charsPerLine[font]?.[size] || 83;
        const body = (text || "").replace(/\r/g, "").replace(/\n+$/, "");
        const lines = body ? body.split("\n").reduce((n, p) => n + Math.max(1, Math.ceil(p.length / perLine)), 0) : 1;
        return lines <= layout.firstPageLines ? 1 : 1 + Math.ceil((lines - layout.firstPageLines) / layout.otherPageLines);
    }

    const selectedPostcards = () => [...form.querySelectorAll('input[type="checkbox"][name="PostcardIds"]:checked')];

    // Çoklu kartpostal: seçilen sayıyı göster; sınıra ulaşınca seçilmemiş olanlar kapanır.
    function updatePostcards() {
        const picker = $("postcardPicker");
        if (!picker) return;
        const max = Number(picker.dataset.max) || 5;
        const count = selectedPostcards().length;
        picker.querySelectorAll('input[name="PostcardIds"]').forEach(i => i.disabled = !i.checked && count >= max);
        $("postcardCount").textContent = count === 0 ? "" : `${count} kartpostal seçildi${count >= max ? " (sınır)" : ""}.`;
        // Her kategorinin başlığında o kategoriden seçilen sayı: "Doğa (2)".
        picker.querySelectorAll(".postcard-group-head").forEach(head => {
            const n = head.nextElementSibling?.querySelectorAll('input[name="PostcardIds"]:checked').length ?? 0;
            const badge = head.querySelector(".postcard-group-count");
            if (badge) badge.textContent = n > 0 ? ` (${n})` : "";
        });
    }

    // Kartpostal seçmeden önce büyük hali gösterilir: seçili olmayana tıklanınca önizleme açılır, "Ekle +" ile seçilir.
    // Seçili olana tıklamak doğrudan seçimi kaldırır.
    (function postcardPreview() {
        const picker = $("postcardPicker"), modalEl = $("postcardModal");
        if (!picker || !modalEl || !window.bootstrap) return;
        // main kendi katman bağlamını kurduğundan pencere gri katmanın altında kalmasın: body'ye taşı.
        document.body.appendChild(modalEl);
        const modal = bootstrap.Modal.getOrCreateInstance(modalEl);
        let pending = null;
        // Etikete tıklama (ya da klavyede boşluk) kutunun kendisine bir tıklama üretir; o anda
        // işaret zaten değişmiştir. Yalnızca seçilmek üzereyse durdurup önizlemeyi aç,
        // seçili bir kartın kaldırılmasına dokunma.
        picker.addEventListener("click", (e) => {
            const input = e.target;
            if (!(input instanceof HTMLInputElement) || input.name !== "PostcardIds") return;
            if (!input.checked) return;
            const option = input.closest(".postcard-option");
            e.preventDefault(); // işaret geri alınır; seçimi önizlemedeki "Ekle +" yapar
            pending = input;
            $("postcardModalImg").src = option?.querySelector("img")?.src ?? "";
            $("postcardModalImg").alt = input.dataset.title ?? "";
            $("postcardModalName").textContent = input.dataset.title ?? "";
            modal.show();
        });
        $("postcardModalAdd").addEventListener("click", () => {
            if (pending && !pending.disabled) {
                pending.checked = true;
                pending.dispatchEvent(new Event("change", { bubbles: true }));
            }
            modal.hide();
        });
        modalEl.addEventListener("hidden.bs.modal", () => {
            pending?.focus({ preventScroll: true });
            pending = null;
        });
    })();

    // Kartpostal kategorileri yana kayan slayt: oklar bir ekran genişliği kaydırır,
    // başta/sonda ilgili ok pasifleşir, her şey sığıyorsa oklar gizlenir.
    (function postcardSliders() {
        document.querySelectorAll(".postcard-group-head").forEach((head) => {
            const track = head.nextElementSibling;
            if (!track?.classList.contains("postcard-track")) return;
            const nav = head.querySelector(".postcard-nav");
            const [prev, next] = head.querySelectorAll(".postcard-nav-btn");
            const update = () => {
                const max = track.scrollWidth - track.clientWidth;
                nav.classList.toggle("is-idle", max <= 4);
                prev.disabled = track.scrollLeft <= 4;
                next.disabled = track.scrollLeft >= max - 4;
            };
            head.querySelectorAll(".postcard-nav-btn").forEach((b) =>
                b.addEventListener("click", () =>
                    track.scrollBy({ left: Number(b.dataset.dir) * track.clientWidth * 0.9 })));
            track.addEventListener("scroll", update, { passive: true });
            new ResizeObserver(update).observe(track); // gizli sekmeden görünür olunca da ölçülür
            update();
        });
    })();

    const money = (v) => v.toLocaleString("tr-TR", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + " ₺";

    // Tahmini fiyat kalemleri (domain'deki LetterPricingPolicy ile aynı sıra ve kurallar).
    function priceLines(pages) {
        const p = cfg.prices;
        const lines = [["Mektup (1 sayfa, zarf ve kayıtlı posta)", p.basePrice]];
        if (pages > 1) lines.push([`Ek sayfa × ${pages - 1}`, (pages - 1) * p.extraPage]);
        if (cfg.photoCount > 0) lines.push([`Fotoğraf × ${cfg.photoCount}`, cfg.photoCount * p.photo]);
        // Belgeler sayfa başına ücretlenir (PDF'in sayfa sayısı; görsel 1 sayfa).
        const docPages = documentPages();
        if (cfg.documentCount > 0) lines.push([cfg.documentCount === 1 ? `Belge (${docPages} sayfa)` : `Belge × ${cfg.documentCount} (${docPages} sayfa)`, docPages * p.document]);
        const cards = selectedPostcards().length;
        if (cards > 0) lines.push([cards === 1 ? "Kartpostal" : `Kartpostal × ${cards}`, cards * p.postcard]);
        if (field("Paper").value !== "White") lines.push(["Renkli kâğıt", p.coloredPaper]);
        if (field("Envelope").value !== "White") lines.push(["Renkli zarf", p.coloredEnvelope]);
        if (field("ScentId").value) lines.push(["Koku", p.scent]);
        if (field("WithCalendar")?.value === "true" && p.calendarEnabled)
            lines.push(calendarIsFree() ? ["Takvim (hediye)", 0] : ["Takvim", p.calendar]);
        if (field("WithSongRequest")?.value === "true") lines.push(["Radyo istek parça", p.songRequest]);
        return lines;
    }

    // ---- Radyo istek parça: radyo → yayın saatleri; şarkı adı yazılırken önceki isteklerden öneri ----
    const songRadios = (() => { try { return JSON.parse($("songRadios")?.textContent || "[]"); } catch { return []; } })();
    function fillSongRadios() {
        const radio = field("SongRadioId"), air = field("SongAirAt");
        if (!radio || !air) return;
        if (!radio.options.length) {
            radio.innerHTML = songRadios.map((r) => `<option value="${r.id}">${escapeHtml(r.name)}</option>`).join("");
            if (radio.dataset.current && songRadios.some((r) => r.id === radio.dataset.current)) radio.value = radio.dataset.current;
        }
        const selected = songRadios.find((r) => r.id === radio.value) || songRadios[0];
        const keep = air.value || air.dataset.current;
        air.innerHTML = (selected?.times || []).map((t) => `<option value="${t.v}">${escapeHtml(t.t)}</option>`).join("");
        if (keep && [...air.options].some((o) => o.value === keep)) air.value = keep;
    }
    function escapeHtml(s) {
        return String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    }
    if ($("songOffer")) {
        fillSongRadios();
        field("SongRadioId").addEventListener("change", () => { field("SongAirAt").value = ""; field("SongAirAt").dataset.current = ""; fillSongRadios(); });
        field("WithSongRequest").addEventListener("change", () => {
            $("songFields").classList.toggle("d-none", field("WithSongRequest").value !== "true");
            $("songError").classList.add("d-none");
        });
        let songTimer = 0, lastQuery = "";
        const title = field("SongTitle"), artist = field("SongArtist"), list = $("songSuggestions");
        let suggestions = [];
        title.addEventListener("input", () => {
            // Listeden seçilen öneri "Şarkı – Sanatçı" biçimindeyse iki alana ayrılır.
            const picked = suggestions.find((s) => s.artist && title.value === `${s.song} – ${s.artist}`);
            if (picked) { title.value = picked.song; if (!artist.value) artist.value = picked.artist; return; }
            clearTimeout(songTimer);
            const q = title.value.trim();
            if (q.length < 2 || q === lastQuery) return;
            songTimer = setTimeout(async () => {
                lastQuery = q;
                try {
                    const res = await fetch(`${cfg.songSuggestUrl}?q=${encodeURIComponent(q)}`, { headers: { Accept: "application/json" } });
                    if (!res.ok) return;
                    suggestions = await res.json();
                    list.innerHTML = suggestions.map((s) =>
                        `<option value="${escapeHtml(s.artist ? `${s.song} – ${s.artist}` : s.song)}"></option>`).join("");
                } catch { /* öneri olmadan da yazılabilir */ }
            }, 250);
        });
    }

    /** İstek parça eklenecekse radyo, saat ve şarkı dolu olmalı; hata varsa mesaj gösterilir ve false döner. */
    function validateSongRequest() {
        if (field("WithSongRequest")?.value !== "true") return true;
        const err = $("songError");
        const msg = !field("SongRadioId").value ? "Lütfen bir radyo seçin."
            : !field("SongAirAt").value ? "Bu radyo için seçilebilecek yayın saati yok; başka bir radyo seçin."
            : !field("SongTitle").value.trim() ? "Lütfen istediğiniz şarkının adını yazın."
            : !$("SongTermsAccepted").checked ? "İstek parça eklemek için uyarı metnini onaylayın." : "";
        err.textContent = msg;
        err.classList.toggle("d-none", !msg);
        return !msg;
    }

    function songReviewText() {
        if (field("WithSongRequest")?.value !== "true") return "Eklenmesin";
        const radio = field("SongRadioId"), air = field("SongAirAt");
        const song = [field("SongTitle").value.trim(), field("SongArtist").value.trim()].filter(Boolean).join(" – ");
        return `${song || "—"} · ${radio.selectedOptions[0]?.textContent || ""} · ${air.selectedOptions[0]?.textContent || ""}`;
    }

    // Takvim ücretsiz mi: ücret 0 ya da mektupta en az N ek (fotoğraf + belge + kartpostal) var (domain'deki PriceList.CalendarIsFree).
    function calendarIsFree() {
        const p = cfg.prices;
        const extras = cfg.photoCount + cfg.documentCount + selectedPostcards().length;
        return p.calendar <= 0 || (p.calendarFreeMinExtras > 0 && extras >= p.calendarFreeMinExtras);
    }

    // Takvim görseli pencerede ekrana sığan en büyük boyutta, kendi oranıyla (yatay / dikey); pencere görsel kadar geniştir.
    function fitCalendarImage() {
        const img = document.querySelector("#calendarModal .calendar-preview-img");
        if (!img?.naturalWidth) return;
        const rem = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
        const maxW = window.innerWidth - 2 * rem, maxH = window.innerHeight - 9.5 * rem;
        const scale = Math.min(maxW / img.naturalWidth, maxH / img.naturalHeight);
        img.style.width = `${Math.floor(img.naturalWidth * scale)}px`;
        img.style.height = `${Math.floor(img.naturalHeight * scale)}px`;
    }
    const calendarImg = document.querySelector("#calendarModal .calendar-preview-img");
    if (calendarImg) {
        calendarImg.loading = "eager";
        calendarImg.addEventListener("load", fitCalendarImage);
        window.addEventListener("resize", fitCalendarImage);
    }

    // Takvim önizleme penceresi: "Ekle" takvimi seçer (zaten seçiliyse "Eklendi ✓").
    $("calendarModal")?.addEventListener("show.bs.modal", () => {
        fitCalendarImage();
        $("calendarModalAdd").textContent = field("WithCalendar").value === "true" ? "Eklendi ✓" : "Ekle ＋";
    });
    $("calendarModalAdd")?.addEventListener("click", () => {
        const select = field("WithCalendar");
        if (select.value === "true") return;
        select.value = "true";
        select.dispatchEvent(new Event("change", { bubbles: true }));
    });

    function renderCalendar() {
        const price = $("calendarPrice");
        if (!price) return;
        const p = cfg.prices;
        const free = calendarIsFree();
        if (!price.dataset.paid) price.dataset.paid = price.textContent.trim();
        price.textContent = free ? (p.calendar <= 0 ? "Ücretsiz" : "🎁 Hediye") : price.dataset.paid;
        price.classList.toggle("is-free", free);
        if ($("rvCalendar")) $("rvCalendar").textContent = field("WithCalendar").value === "true"
            ? (free ? "Eklensin (hediye)" : "Eklensin") : "Eklenmesin";
    }

    // Tahmini tutar KDV dahil (fiyatlar KDV hariç; oran yönetimdeki Fiyatlar ekranından).
    // Eklenen belgelerin toplam sayfa sayısı (listedeki data-pages; görsel 1 sayfa).
    function documentPages() {
        return [...document.querySelectorAll("#documentList li")].reduce((sum, li) => sum + Math.max(1, Number(li.dataset.pages) || 1), 0);
    }

    const estimate = (pages) => {
        const net = priceLines(pages).reduce((sum, l) => sum + l[1], 0);
        return net + Math.round(net * (cfg.prices.vatRate || 0) * 100) / 100;
    };

    const selectedText = (name) => { const s = field(name); return s?.selectedOptions[0]?.text ?? ""; };

    // Asker: birlik bilgisi. Cezaevi: baba adı + koğuş (kurum adı gizli alanda, seçilen cezaevinden gelir).
    function updateRecipientDetail() {
        const type = field("RecipientType").value;
        const soldier = type === "1", inmate = type === "2";
        $("recipientDetailGroup").style.display = soldier ? "" : "none";
        field("RecipientDetail").required = soldier;
        // Baba adı ve koğuş isteğe bağlıdır (tavsiye edilir), bu yüzden required yapılmaz.
        $("inmateGroup").style.display = inmate ? "" : "none";
    }

    // ---------------- Önceki mektuptan doldurma ----------------
    // Yeni mektupta cezaevi / asker seçilince o türdeki son mektubun alıcı ve gönderen bilgileri yazılır.
    // Kullanıcı alıcı adını kendisi değiştirdiyse dokunulmaz.
    let autoName = cfg.isNew && cfg.prefills[field("RecipientType").value] ? field("RecipientName").value : null;

    async function applyPrefill() {
        if (!cfg.isNew) return;
        const name = field("RecipientName").value;
        if (name && name !== autoName) return;
        const p = cfg.prefills[field("RecipientType").value];
        const set = (n, v) => { if (field(n)) field(n).value = v ?? ""; };
        const picker = n => field(n + ".City")?.closest("[data-address-picker]");
        const empty = { city: "", district: "", line: "", postalCode: "" };

        set("RecipientName", p?.recipientName);
        set("RecipientDetail", p?.recipientDetail);
        set("RecipientFatherName", p?.recipientFatherName);
        set("RecipientWard", p?.recipientWard);
        autoName = p ? p.recipientName : null;
        await window.addressPicker?.set(picker("RecipientAddress"), p ? p.recipientAddress : empty);
        if (p) {
            set("SenderName", p.senderName);
            await window.addressPicker?.set(picker("SenderAddress"), p.senderAddress);
        }
        render();
    }

    field("RecipientType").addEventListener("change", applyPrefill);

    function render() {
        const { text: content, html } = syncContent();
        const pages = pageCount(content);
        // html editörden üretildi ve metni kodlanmış (yalnızca b / i / u / span.rt-ink-…).
        if (content) $("pvContent").innerHTML = html; else $("pvContent").textContent = "Mektubunuz burada görünecek…";
        $("charCount").textContent = content.length.toLocaleString("tr-TR");
        $("charCount").parentElement.classList.toggle("text-danger", content.length > cfg.maxContentLength);
        $("pageCount").textContent = pages;
        $("estimate").textContent = money(estimate(pages));
        renderCalendar();

        const paper = $("paperPreview");
        applyPaperColor(paper);
        swapClass(paper, "font-", enumNames.Font[field("Font").value]);
        swapClass(paper, "ink-", enumNames.Ink[field("Ink").value]);
        swapClass(paper, "tsize-", enumNames.Size[field("Size").value]);
        applyEnvelopeColor($("envelopePreview"));

        // Editörün kendisi de seçilen kâğıt rengi, yazı stili ve mürekkeple görünür.
        applyPaperColor(editor);
        swapClass(editor, "font-", enumNames.Font[field("Font").value]);
        swapClass(editor, "ink-", enumNames.Ink[field("Ink").value]);
        swapClass(editor, "tsize-", enumNames.Size[field("Size").value]);
        swapClass(field("Font"), "font-", enumNames.Font[field("Font").value]);
        updateToolbar();

        updateRecipientDetail();
        updatePostcards();
        renderReview();
    }

    // ---------------- Kontrol sekmesi: zarf adresleri ve ekstralar ----------------
    // Aynı adlı birden fazla alan olabilir (ör. cezaevi seçilince kilitlenen ilçe ve onun gizli kopyası): dolu olan alınır.
    function valueOf(name) {
        return [...form.querySelectorAll(`[name="${name}"]`)].map(el => el.value?.trim()).find(Boolean) ?? "";
    }

    function addressText(prefix) {
        const place = [valueOf(prefix + ".District"), valueOf(prefix + ".City")].filter(Boolean).join(" / ");
        return [valueOf(prefix + ".Line"), place].filter(Boolean).join(", ");
    }

    // Tahmini ağırlık (domain'deki LetterWeightPolicy ile aynı): zarf + mektup yaprakları (arkalı önlü: 2 sayfa = 1 yaprak)
    // + fotoğraflar + kartpostallar + belge yaprakları (PDF'in sayfa sayısı, görsel 1); yukarı yuvarlanır.
    function estimateWeight() {
        const w = cfg.weights;
        const docSheets = documentPages();
        const letterSheets = Math.ceil(pageCount(syncContent().text) / 2);
        const grams = w.envelope + letterSheets * w.letterSheet + cfg.photoCount * w.photo
            + selectedPostcards().length * w.postcard + docSheets * w.documentSheet;
        return Math.ceil(grams - 1e-9);
    }

    const dash = () => { const s = document.createElement("span"); s.className = "text-muted"; s.textContent = "Yok"; return s; };

    // Adrese tahmini teslim (domain'deki PostingSchedule ile aynı kural): postaya verileceği günden aynı ilde 1,
    // farklı ilde 2 iş günü sonra (hafta sonları atlanır).
    function renderDeliveryEstimate() {
        const box = $("deliveryEstimate");
        if (!box) return;
        const parse = (s) => { const [y, m, d] = s.split("-").map(Number); return new Date(y, m - 1, d); };
        const sameCity = (valueOf("SenderAddress.City") || "").trim().toLocaleLowerCase("tr-TR");
        const days = sameCity && sameCity === (valueOf("RecipientAddress.City") || "").trim().toLocaleLowerCase("tr-TR")
            ? Number(box.dataset.sameCity) : Number(box.dataset.otherCity);
        const date = parse(box.dataset.posting);
        for (let i = 0; i < days; i++) {
            do date.setDate(date.getDate() + 1); while (date.getDay() === 0 || date.getDay() === 6);
        }
        const inDays = Math.round((date - parse(box.dataset.today)) / 86400000);
        $("deliveryDate").value = `${date.toLocaleDateString("tr-TR", { weekday: "long" })}, ${date.toLocaleDateString("tr-TR", { day: "numeric", month: "long", year: "numeric" })}`;
        $("deliveryIn").textContent = `(${inDays} gün sonra)`;
        $("deliveryNote").textContent = `Bu bölgeye ortalama teslimat süresi ${days}. iş gününde gerçekleşmektedir.`;
    }

    function renderReview() {
        if (!$("rvScent")) return;
        // Zarf: yönetim panelindeki zarf çıktısıyla aynı satırlar.
        const place = (prefix) => [[valueOf(prefix + ".District"), valueOf(prefix + ".City")].filter(Boolean).join(" / "), valueOf(prefix + ".PostalCode")]
            .filter(Boolean).join(" ");
        $("pvSender").textContent = field("SenderName").value.trim() || "Gönderen adı";
        $("pvSenderLine").textContent = valueOf("SenderAddress.Line");
        $("pvSenderPlace").textContent = place("SenderAddress");
        $("pvRecipient").textContent = field("RecipientName").value.trim() || "Alıcı adı";
        const type = field("RecipientType").value; // 0 standart, 1 asker, 2 cezaevi
        const note = type === "2"
            ? [valueOf("RecipientFatherName") && `Baba adı: ${valueOf("RecipientFatherName")}`, valueOf("RecipientWard") && `Koğuş: ${valueOf("RecipientWard")}`].filter(Boolean).join(" · ")
            : "";
        $("pvRecipientNote").textContent = note;
        $("pvRecipientDetail").textContent = type === "0" ? "" : valueOf("RecipientDetail");
        $("pvRecipientLine").textContent = valueOf("RecipientAddress.Line");
        $("pvRecipientPlace").textContent = place("RecipientAddress");
        $("pvWeight").textContent = cfg.weights ? `${estimateWeight()} g` : "—";
        renderDeliveryEstimate();
        // Ekstralar'da "Zarfa tarih eklensin" seçildiyse gönderen kutusunun altında yazılış tarihi.
        const dateOn = field("DateOnEnvelope")?.value === "true";
        $("pvDate")?.classList.toggle("d-none", !dateOn);
        if ($("rvDate")) $("rvDate").textContent = dateOn ? `Eklensin (${$("writtenOn")?.textContent ?? ""})` : "Eklenmesin";

        $("rvScent").textContent = field("ScentId").value ? selectedText("ScentId") : "Kokusuz";
        if ($("rvSong")) $("rvSong").textContent = songReviewText();

        const cards = selectedPostcards().map(input => {
            const tile = input.closest(".postcard-option");
            const box = document.createElement("div");
            box.className = "review-postcard";
            const img = document.createElement("img");
            img.src = tile?.querySelector("img")?.src ?? ""; img.alt = "";
            const name = document.createElement("div");
            name.className = "text-truncate"; name.textContent = input.dataset.title ?? "";
            box.append(img, name);
            return box;
        });
        $("rvPostcards").replaceChildren(...(cards.length ? cards : [dash()]));

        // Fotoğraflar Ekstralar'daki listeden alınır; burada da tıklayınca büyür (data-gallery).
        const photos = [...document.querySelectorAll("#photoList .attach-photo img")].map(src => {
            const img = document.createElement("img");
            img.src = src.src; img.alt = src.alt; img.loading = "lazy";
            return img;
        });
        $("rvPhotos").replaceChildren(...(photos.length ? photos : [dash()]));

        const docs = [...document.querySelectorAll("#documentList li a")].map(a => {
            const li = document.createElement("li");
            const link = document.createElement("a");
            link.href = a.href; link.target = "_blank"; link.rel = "noopener"; link.textContent = `📄 ${a.textContent}`;
            li.append(link);
            return li;
        });
        $("rvDocuments").replaceChildren(...(docs.length ? docs : [Object.assign(document.createElement("li"), { textContent: "Yok", className: "text-muted" })]));
    }

    // ---------------- Adımlar (sekmeler) ----------------
    // 1 Mektup → 2 Ekstralar → 3 Bilgiler → 4 Kontrol → 5 Ödeme. "Devam et" o adımı doğrular; geri her zaman dönülebilir.
    const stepEls = [...form.querySelectorAll(".wizard-step")];
    const tabEls = [...form.querySelectorAll("[data-step-tab]")];
    let current = 1;

    // Adımdaki görünür alanlar: önce tarayıcının "required" kontrolü, sonra jQuery doğrulama (data-val) kuralları.
    function validateStep(n) {
        if (n === 1) {
            const { text } = syncContent();
            const empty = !text.trim();
            const tooLong = text.length > cfg.maxContentLength;
            $("contentError").textContent = tooLong
                ? `Mektup en fazla ${cfg.maxContentLength.toLocaleString("tr-TR")} karakter olabilir.`
                : "Devam etmek için önce mektubunuzu yazın.";
            $("contentError").hidden = !empty && !tooLong;
            if (empty || tooLong) editor.focus();
            return !empty && !tooLong;
        }
        if (n === 2 && !validateSongRequest()) { $("songOffer")?.scrollIntoView({ block: "center" }); return false; }
        const fields = [...stepEls[n - 1].querySelectorAll("input, select, textarea")]
            .filter(el => el.type !== "hidden" && !el.disabled && el.offsetParent !== null);
        // Alanı olmayan adım (Kontrol) her zaman geçerlidir; jQuery doğrulama boş listede hata verir.
        if (fields.length === 0) return true;
        const invalid = fields.find(el => !el.checkValidity());
        if (invalid) { invalid.reportValidity(); return false; }
        if (window.jQuery?.fn.valid && !window.jQuery(fields).valid()) {
            form.querySelector(".input-validation-error")?.focus();
            return false;
        }
        return true;
    }

    function showStep(n, focusTop = true) {
        current = n;
        stepEls.forEach(s => s.classList.toggle("d-none", Number(s.dataset.step) !== n));
        tabEls.forEach(t => {
            const i = Number(t.dataset.stepTab);
            t.classList.toggle("active", i === n);
            t.classList.toggle("done", i < n);
            t.setAttribute("aria-selected", i === n ? "true" : "false");
        });
        // Ödeme sekmesi iki sütunlu (kalemler + kart formu): sağdaki tahmini tutar kartı gizlenir, alan genişler.
        const paying = n === 5;
        $("wizardSide").classList.toggle("d-none", paying);
        $("wizardMain").classList.toggle("col-lg-8", !paying);
        $("wizardMain").classList.toggle("col-lg-12", paying);
        render();
        if (focusTop) form.querySelector(".wizard-tabs").scrollIntoView({ behavior: "smooth", block: "start" });
    }

    // ---------------- Mektup sekmesinden çıkarken taslak kaydı ----------------
    // Sayfadan ayrılmadan kaydedilir (alıcı / gönderen henüz boş olabilir). Yeni mektupta dönen kimlik forma yazılır,
    // sonraki kayıtlar aynı taslağı günceller; adres çubuğu düzenleme sayfasına çevrilir (yenilemede kaybolmasın).
    const draftStatus = $("draftStatus");
    let saving = null;

    async function saveDraft() {
        if (saving) return saving;
        syncContent();
        draftStatus.className = "small text-muted";
        draftStatus.textContent = "Taslak kaydediliyor…";
        saving = (async () => {
            try {
                const res = await fetch(form.dataset.draftUrl, { method: "POST", body: new FormData(form), headers: { "Accept": "application/json" } });
                const data = await res.json().catch(() => ({}));
                if (!res.ok) throw new Error(data.message || "Taslak kaydedilemedi.");
                field("Id").value = data.id;
                if (data.editUrl && location.pathname !== data.editUrl) history.replaceState(null, "", data.editUrl);
                dirty = false;
                draftStatus.className = "small text-success";
                draftStatus.textContent = "✓ Taslak kaydedildi";
                return true;
            } catch (e) {
                draftStatus.className = "small text-danger";
                draftStatus.textContent = `Taslak kaydedilemedi: ${e.message} "Devam et" ile tekrar deneyebilirsiniz.`;
                return false;
            } finally {
                saving = null;
            }
        })();
        return saving;
    }

    // ---------------- Fotoğraf ve belge (Ekstralar sekmesi, sayfa içinde) ----------------
    // Yükleme / silme sunucudaki uçlara JSON isteğiyle yapılır; dönen güncel liste ekrana çizilir, tutar güncellenir.
    const attach = $("attachments");
    const attachStatus = $("attachStatus");
    const token = () => form.querySelector('input[name="__RequestVerificationToken"]')?.value ?? "";

    function setAttachStatus(text, kind = "muted") {
        attachStatus.className = `small mt-2 text-${kind}`;
        attachStatus.textContent = text;
    }

    // Yükleme için mektubun kaydedilmiş olması gerekir (yeni mektupta "Devam et" bunu zaten yapar).
    async function ensureLetterId() {
        if (field("Id").value) return field("Id").value;
        return (await saveDraft()) ? field("Id").value : null;
    }

    // Kaldırma onayı (Bootstrap penceresi; yoksa tarayıcının onay kutusu). Kaldır'a basılırsa true.
    function confirmRemove(title, name) {
        const el = $("removeModal");
        if (!window.bootstrap || !el) return Promise.resolve(window.confirm(`${title}\n${name ?? ""}`));
        $("removeModalTitle").textContent = title;
        $("removeModalName").textContent = name ?? "";
        const modal = bootstrap.Modal.getOrCreateInstance(el);
        return new Promise(resolve => {
            let ok = false;
            const onOk = () => { ok = true; modal.hide(); };
            $("removeModalOk").addEventListener("click", onOk, { once: true });
            el.addEventListener("hidden.bs.modal", () => {
                $("removeModalOk").removeEventListener("click", onOk);
                resolve(ok);
            }, { once: true });
            modal.show();
        });
    }

    async function postAttachment(url, body) {
        const data = body ?? new FormData();
        data.append("__RequestVerificationToken", token());
        const res = await fetch(url, { method: "POST", body: data, headers: { "Accept": "application/json" } });
        const json = await res.json().catch(() => ({}));
        if (!res.ok) throw new Error(json.message || "İşlem tamamlanamadı.");
        return json;
    }

    /// "Fotoğraf: X al, Y öde" kutusu: eklenen fotoğrafa göre kaç hediye kazanıldığını / kaç fotoğraf kaldığını yazar.
    function updatePhotoBundle() {
        const box = $("photoBundle");
        if (!box) return;
        const buy = Number(box.dataset.buy), pay = Number(box.dataset.pay), max = Number(box.dataset.max);
        const count = document.querySelectorAll("#photoList .attach-photo").length;
        const perBundle = buy - pay;
        const free = Math.floor(count / buy) * perBundle;
        const need = buy - (count % buy);
        const canReachNext = count + need <= max;
        const freeText = n => `${n} fotoğraf hediye`;
        let text;
        if (free === 0) text = `${need} fotoğraf daha yükleyin, ${freeText(perBundle)} olsun.`;
        else if (canReachNext) text = `🎉 Tebrikler, ${freeText(free)}! ${need} fotoğraf daha yüklerseniz ${perBundle} hediye daha.`;
        else text = `🎉 Tebrikler, ${freeText(free)}!`;
        box.querySelector("[data-bundle-text]").textContent = text;
        box.classList.toggle("is-earned", free > 0);
    }

    function renderAttachments({ photos, documents }) {
        const photoList = $("photoList"), addPhoto = $("photoAdd");
        photoList.querySelectorAll(".attach-photo").forEach(el => el.remove());
        photos.forEach(p => {
            const box = document.createElement("div");
            box.className = "attach-photo";
            box.dataset.id = p.id;
            const img = document.createElement("img");
            img.src = p.url; img.alt = p.name; img.loading = "lazy";
            const remove = document.createElement("button");
            remove.type = "button"; remove.className = "attach-remove"; remove.textContent = "×";
            remove.dataset.removePhoto = p.id;
            remove.setAttribute("aria-label", `${p.name} fotoğrafını kaldır`);
            box.append(img, remove);
            photoList.insertBefore(box, addPhoto);
        });
        updatePhotoBundle();
        const docList = $("documentList");
        docList.replaceChildren(...documents.map(d => {
            const li = document.createElement("li");
            li.className = "list-group-item d-flex align-items-center gap-2 px-0";
            li.dataset.id = d.id;
            li.dataset.pages = d.pageCount || 1;
            const icon = document.createElement("span"); icon.textContent = d.isPdf ? "📄" : "🖼️"; icon.setAttribute("aria-hidden", "true");
            const link = document.createElement("a");
            link.href = d.url; link.target = "_blank"; link.rel = "noopener"; link.className = "text-truncate"; link.textContent = d.name;
            li.append(icon, link);
            if (d.isPdf) { const pages = document.createElement("span"); pages.className = "text-muted small flex-shrink-0"; pages.textContent = `${d.pageCount} sayfa`; li.append(pages); }
            const remove = document.createElement("button");
            remove.type = "button"; remove.className = "btn btn-sm btn-link text-danger ms-auto"; remove.textContent = "Kaldır";
            remove.dataset.removeDocument = d.id;
            li.append(remove);
            return li;
        }));
        cfg.photoCount = photos.length;
        cfg.documentCount = documents.length;
        $("photoCountText").textContent = photos.length;
        $("documentCountText").textContent = documents.length;
        $("documentPagesText").textContent = documentPages();
        addPhoto.classList.toggle("disabled", photos.length >= Number(attach.dataset.maxPhotos));
        $("documentAdd").classList.toggle("disabled", documents.length >= Number(attach.dataset.maxDocuments));
        render();
    }

    // Dosyalar sırayla yüklenir; sınır, tür ve boyut önce tarayıcıda denetlenir (asıl denetim sunucuda).
    async function upload(files, kind) {
        const isPhoto = kind === "photo";
        const max = Number(isPhoto ? attach.dataset.maxPhotos : attach.dataset.maxDocuments);
        const maxBytes = Number(isPhoto ? attach.dataset.maxPhotoBytes : attach.dataset.maxDocumentBytes);
        const allowed = isPhoto ? /\.(jpe?g|png|webp)$/i : /\.(pdf|jpe?g|png)$/i;
        const id = await ensureLetterId();
        if (!id) { setAttachStatus("Önce taslak kaydedilmeli; lütfen tekrar deneyin.", "danger"); return; }

        let added = 0;
        for (const file of files) {
            const count = isPhoto ? cfg.photoCount : cfg.documentCount;
            if (count >= max) { setAttachStatus(`En fazla ${max} ${isPhoto ? "fotoğraf" : "belge"} eklenebilir.`, "danger"); break; }
            if (!allowed.test(file.name)) { setAttachStatus(`${file.name}: bu dosya türü eklenemez.`, "danger"); continue; }
            if (file.size > maxBytes) { setAttachStatus(`${file.name}: dosya en fazla ${Math.round(maxBytes / 1048576)} MB olabilir.`, "danger"); continue; }
            setAttachStatus(`${file.name} yükleniyor…`);
            const body = new FormData();
            body.append(isPhoto ? "photo" : "document", file);
            try {
                renderAttachments(await postAttachment(`/mektup/${id}/${isPhoto ? "fotograf" : "belge"}`, body));
                added++;
            } catch (e) {
                setAttachStatus(`${file.name}: ${e.message}`, "danger");
            }
        }
        if (added > 0) setAttachStatus(`✓ ${added} ${isPhoto ? "fotoğraf" : "belge"} eklendi.`, "success");
    }

    if (attach) {
        updatePhotoBundle();
        $("photoInput").addEventListener("change", async (e) => { const files = [...e.target.files]; e.target.value = ""; await upload(files, "photo"); });
        $("documentInput").addEventListener("change", async (e) => { const files = [...e.target.files]; e.target.value = ""; await upload(files, "document"); });
        attach.addEventListener("click", async (e) => {
            const photo = e.target.closest("[data-remove-photo]");
            const doc = e.target.closest("[data-remove-document]");
            if (!photo && !doc) return;
            // Önce onay: fotoğrafın / belgenin adı gösterilir.
            const name = photo ? photo.closest(".attach-photo")?.querySelector("img")?.alt : doc.closest("li")?.querySelector("a")?.textContent;
            if (!await confirmRemove(photo ? "Fotoğraf kaldırılsın mı?" : "Belge kaldırılsın mı?", name)) return;
            const id = field("Id").value;
            const url = photo ? `/mektup/${id}/fotograf/${photo.dataset.removePhoto}/sil` : `/mektup/${id}/belge/${doc.dataset.removeDocument}/sil`;
            (photo ?? doc).disabled = true;
            try {
                renderAttachments(await postAttachment(url));
                setAttachStatus(photo ? "Fotoğraf kaldırıldı." : "Belge kaldırıldı.");
            } catch (err) {
                (photo ?? doc).disabled = false;
                setAttachStatus(err.message, "danger");
            }
        });
        // Sınırdaysa ekle düğmeleri baştan kapalı.
        $("photoAdd").classList.toggle("disabled", cfg.photoCount >= Number(attach.dataset.maxPhotos));
        $("documentAdd").classList.toggle("disabled", cfg.documentCount >= Number(attach.dataset.maxDocuments));
    }

    // İleri bir sekmeye atlarken aradaki adımların hepsi doğrulanır; ilk eksik adımda durulur.
    // Mektup sekmesinden ileri geçilirken taslak kaydedilir (kayıt başarısız olsa da devam edilir, uyarı gösterilir).
    // ---------------- Sipariş onayları (Kontrol → Ödeme) ----------------
    // Yönetim → Sipariş Onayları: ortak maddeler + alıcı türüne özel maddeler. Hepsi işaretlenmeden Ödeme sekmesine
    // geçilmez; işaretlenen maddeler ödeme başlatılırken sunucuya gönderilir ve siparişte saklanır.
    const confirmModalEl = $("confirmModal");
    const confirmModal = window.bootstrap && confirmModalEl ? bootstrap.Modal.getOrCreateInstance(confirmModalEl) : null;
    // İşaretlenen madde kimlikleri; null: henüz onaylanmadı. Bu siparişte daha önce onaylananlar (havaleden vazgeçip
    // başka yöntem seçme, başarısız karttan dönüş) baştan kabul sayılır; yeni / değişen madde varsa yine sorulur.
    let acceptedConfirmations = cfg.acceptedConfirmations?.length ? [...cfg.acceptedConfirmations] : null;

    function requiredConfirmations() {
        const type = Number(field("RecipientType").value);
        return (cfg.confirmations ?? []).filter(c => c.audience === null || c.audience === type);
    }

    // Onay gerekiyorsa pencereyi açar ve false döner (onaylanınca Ödeme sekmesine kendisi geçer).
    function ensureConfirmed() {
        const items = requiredConfirmations();
        if (items.length === 0) { acceptedConfirmations = []; return true; }
        const ids = items.map(c => c.id);
        if (acceptedConfirmations && ids.every(id => acceptedConfirmations.includes(id))) return true;
        if (!confirmModal) return true; // pencere açılamıyorsa sunucu reddeder ve nedeni gösterilir
        const list = $("confirmList");
        list.replaceChildren(...items.map((c, i) => {
            const wrap = document.createElement("div");
            wrap.className = "form-check";
            const box = document.createElement("input");
            box.type = "checkbox"; box.className = "form-check-input"; box.id = `confirm${i}`; box.value = c.id;
            const label = document.createElement("label");
            label.className = "form-check-label small"; label.htmlFor = box.id; label.textContent = c.text;
            wrap.append(box, label);
            return wrap;
        }));
        $("confirmContinue").disabled = true;
        $("confirmAll").checked = false;
        confirmModal.show();
        return false;
    }

    const confirmBoxes = () => [...$("confirmList").querySelectorAll("input[type=checkbox]")];
    $("confirmList")?.addEventListener("change", () => {
        const all = confirmBoxes().every(b => b.checked);
        $("confirmContinue").disabled = !all;
        $("confirmAll").checked = all;
    });
    // "Hepsini işaretle": tüm maddeleri işaretler / kaldırır (maddeler görünür kalır, tek tek de değiştirilebilir).
    $("confirmAll")?.addEventListener("change", e => {
        confirmBoxes().forEach(b => { b.checked = e.target.checked; });
        $("confirmContinue").disabled = !e.target.checked;
    });
    $("confirmContinue")?.addEventListener("click", () => {
        acceptedConfirmations = [...$("confirmList").querySelectorAll("input:checked")].map(b => b.value);
        confirmModal.hide();
        goTo(5);
    });
    // Alıcı türü değişirse sorulacak maddeler de değişir: yeniden onay istenir.
    field("RecipientType").addEventListener("change", () => { acceptedConfirmations = null; });

    const appendConfirmations = (body) => (acceptedConfirmations ?? []).forEach(id => body.append("confirmations", id));

    async function goTo(n) {
        // Ödeme sekmesinden geri dönülürken başlamış ödeme denemesi kapatılır (mektup yeniden düzenlenebilir).
        if (current === 5 && n < 5 && !(await leavePayment())) return;
        if (n <= current) return showStep(n);
        const leavingLetter = current === 1;
        for (let i = current; i < n; i++) {
            if (i !== current) showStep(i, false);
            if (!validateStep(i)) return;
        }
        if (n === 5 && !ensureConfirmed()) { showStep(4, false); return; }
        if (leavingLetter || n === 5) await saveDraft();
        showStep(n);
        if (n === 5) await startCheckout();
    }

    tabEls.forEach(t => t.addEventListener("click", () => goTo(Number(t.dataset.stepTab))));
    form.querySelectorAll("[data-step-next]").forEach(b => b.addEventListener("click", () => goTo(current + 1)));
    form.querySelectorAll("[data-step-prev]").forEach(b => b.addEventListener("click", () => goTo(current - 1)));
    // Kontrol sekmesindeki "Düzenle" bağlantıları ilgili sekmeye döner.
    form.querySelectorAll("[data-goto-step]").forEach(b => b.addEventListener("click", () => goTo(Number(b.dataset.gotoStep))));

    // ---------------- Ödeme sekmesi ----------------
    // Solda sunucudan gelen kesin döküm (kampanya, kupon, MektupPuan); sağda PayTR'nin güvenli kart formu (çerçeve).
    // Ödeme başlatılınca mektup kilitlenir; kupon / puan / yöntem değişirse deneme kapatılıp yenisi başlatılır.
    const pay = { method: "Card", usePoints: false, coupon: null, oid: null, quote: null, busy: false };
    const letterId = () => field("Id").value;
    const jsonHeaders = { "Accept": "application/json" };

    function payStatus(text, kind = "muted") {
        $("payStatus").className = `small text-${kind}`;
        $("payStatus").textContent = text;
        $("payStatus").hidden = !text;
    }

    async function fetchQuote() {
        const qs = new URLSearchParams({ method: pay.method, usePoints: pay.usePoints });
        if (pay.coupon) qs.set("kupon", pay.coupon);
        const res = await fetch(`/mektup/${letterId()}/odeme/teklif?${qs}`, { headers: jsonHeaders });
        const data = await res.json().catch(() => ({}));
        if (!res.ok) throw new Error(data.message || "Tutar hesaplanamadı.");
        return data;
    }

    function renderQuote(q) {
        pay.quote = q;
        pay.method = q.method;
        $("payRecipient").textContent = [field("RecipientName").value.trim(), addressText("RecipientAddress")].filter(Boolean).join(" — ");
        // Yönetimde açık olan yöntemler; tek yöntem açıksa seçim gösterilmez.
        const available = { Card: q.cardPaymentAvailable !== false, Mobile: q.mobilePaymentAvailable, BankTransfer: q.bankTransferAvailable };
        const methodCount = Object.values(available).filter(Boolean).length;
        $("payMethods").classList.toggle("d-none", methodCount < 2);
        // Tek açık yöntem havaleyse müşteri neden başka yöntem göremediğini bilsin.
        $("payOnlyBank").hidden = !(methodCount === 1 && q.method === "BankTransfer" && q.amountToPay > 0);
        $("payMethods").querySelectorAll("[data-method]").forEach(b => {
            const m = b.dataset.method;
            b.classList.toggle("d-none", !available[m]);
            b.classList.toggle("btn-primary", m === q.method);
            b.classList.toggle("btn-outline-primary", m !== q.method);
        });
        const bankBtn = $("payMethods").querySelector("[data-method=BankTransfer]");
        bankBtn.textContent = q.bankTransferPercent > 0
            ? `🏦 Havale / EFT (%${q.bankTransferPercent.toLocaleString("tr-TR")} indirim)` : "🏦 Havale / EFT";
        const bank = q.method === "BankTransfer";
        const row = (label, amount, cls = "") => {
            const tr = document.createElement("tr");
            if (cls) tr.className = cls;
            const a = document.createElement("td"); a.textContent = label;
            const b = document.createElement("td"); b.className = "text-end"; b.textContent = amount;
            tr.append(a, b);
            return tr;
        };
        const rows = q.lines.map(l => row(l.description, money(l.amount)));
        if (q.campaign) rows.push(row(`🎉 Kampanya: ${q.campaign.title}${q.couponApplied ? ` (kupon ${q.couponCode})` : ""}`, `−${money(q.campaign.discount)}`, "text-success"));
        if (bank && q.bankTransferDiscount > 0)
            rows.push(row(`🏦 Havale / EFT indirimi (%${q.bankTransferPercent.toLocaleString("tr-TR")})`, `−${money(q.bankTransferDiscount)}`, "text-success"));
        // KDV indirimlerden sonraki tutara eklenir; MektupPuan KDV dahil tutardan düşer.
        if (q.vatAmount > 0) rows.push(row(`KDV (%${q.vatPercent.toLocaleString("tr-TR")})`, money(q.vatAmount)));
        if (q.pointsUsed > 0) rows.push(row(`MektupPuan (${q.pointsUsed.toLocaleString("tr-TR")} puan)`, `−${money(q.pointsDiscount)}`, "text-success"));
        $("payLines").replaceChildren(...rows);
        $("paySubtotalRow").classList.toggle("d-none", !(q.campaign || q.pointsUsed > 0 || (bank && q.bankTransferDiscount > 0)));
        $("paySubtotal").textContent = money(q.grossTotal ?? q.total);
        $("payTotal").textContent = money(q.amountToPay);

        // Uygulamaya özel kampanya bu siparişte daha fazla indirim sağlıyorsa: "uygulamadan öde, X ₺ kazan".
        const appOffer = $("payAppOffer");
        if (appOffer) {
            appOffer.classList.toggle("d-none", !q.mobileAppOffer);
            if (q.mobileAppOffer) {
                const strong = (t) => { const s = document.createElement("strong"); s.textContent = t; return s; };
                appOffer.replaceChildren("📱 Bu mektubu ", strong("BiMektubum mobil uygulamasından"), " öderseniz ",
                    strong(`${money(q.mobileAppOffer.discount)} indirim`), ` kazanırsınız (${q.mobileAppOffer.title}).`);
            }
        }

        const message = $("payCouponMessage");
        $("payCoupon").classList.toggle("is-valid", q.couponApplied);
        $("payCoupon").classList.toggle("is-invalid", !!q.couponMessage);
        $("payCouponRemove").classList.toggle("d-none", !q.couponCode);
        message.className = `small mt-1 ${q.couponMessage ? "text-danger" : q.couponApplied ? "text-success" : ""}`;
        message.textContent = q.couponMessage ?? (q.couponApplied ? "Kupon uygulandı." : "Kodsuz kampanyalar otomatik uygulanır.");

        $("payPointsBox").classList.toggle("d-none", !(q.pointsBalance > 0));
        $("payUsePoints").checked = q.usePoints;
        $("payUsePoints").disabled = !q.pointsRedeemable;
        $("payPointsLabel").textContent = q.pointsRedeemable
            ? `MektupPuan kullan — bakiye ${q.pointsBalance.toLocaleString("tr-TR")} puan (= ${money(q.balanceValue)})`
            : `MektupPuan bakiyeniz ${q.pointsBalance.toLocaleString("tr-TR")} puan. Bakiyeniz en az ${q.minRedeemBalance.toLocaleString("tr-TR")} puana ulaşınca kullanabilirsiniz (${q.pointsNeededToRedeem.toLocaleString("tr-TR")} puan kaldı).`;
        $("payEarn").classList.toggle("d-none", !(q.pointsToEarn > 0));
        $("payEarn").textContent = `🎁 Bu mektup postaya verildiğinde ${q.pointsToEarn.toLocaleString("tr-TR")} MektupPuan (= ${money(q.pointsToEarnValue)}) kazanacaksınız.`;
        $("paySimulation").classList.toggle("d-none", bank || !q.providerIsSimulation);
        $("payProvider").textContent = q.providerName;
        $("payNote").classList.toggle("d-none", bank || q.providerIsSimulation || !q.providerName);
        $("payPanelTitle").textContent = bank ? "🏦 Havale / EFT bilgileri" : "🔒 Kart bilgileri";
    }

    // Havale / EFT: kart formu açılmaz; banka bilgileri ve "Siparişi Oluştur" gösterilir.
    function showBankTransfer(q) {
        const b = q.bankTransfer ?? {};
        $("payBankName").textContent = b.bankName ?? "";
        $("payBankHolder").textContent = b.accountHolder ?? "";
        $("payBankIban").textContent = b.iban ?? "";
        $("payBankAmount").textContent = money(q.amountToPay);
        $("payBankNote").textContent = b.note ?? "";
        $("payBankNote").classList.toggle("d-none", !b.note);
        $("payBankDays").textContent = `Havale ${b.validDays ?? ""} gün içinde hesabımıza geçmezse sipariş iptal olur ve mektubunuz taslaklarınıza döner.`;
        $("payBankBox").classList.remove("d-none");
    }

    async function postPayment(url, body) {
        const data = body ?? new FormData();
        data.append("__RequestVerificationToken", token());
        const res = await fetch(url, { method: "POST", body: data, headers: jsonHeaders });
        const json = await res.json().catch(() => ({}));
        if (!res.ok) throw new Error(json.message || "Ödeme başlatılamadı.");
        return json;
    }

    // PayTR formu çerçeve yüksekliğini kendisi bildirir (iframeResizer); simülasyon ve PTT'de kullanılmaz.
    let resizerLoaded = null;
    function loadResizer() {
        resizerLoaded ??= new Promise(resolve => {
            const script = document.createElement("script");
            script.src = "https://www.paytr.com/js/iframeResizer.min.js";
            script.onload = resolve; script.onerror = resolve;
            document.head.append(script);
        });
        return resizerLoaded;
    }

    function resetPaymentPanel() {
        $("payFrameBox").classList.add("d-none");
        $("payFreeBox").classList.add("d-none");
        $("payBankBox").classList.add("d-none");
        $("payFrameFallback").classList.add("d-none");
        $("payFrame").removeAttribute("src");
    }

    async function abandonPayment() {
        if (!pay.oid) return true;
        try {
            await postPayment(`/mektup/${letterId()}/odeme/vazgec`);
            pay.oid = null;
            return true;
        } catch {
            payStatus("Önceki ödeme denemesi kapatılamadı; lütfen sayfayı yenileyin.", "danger");
            return false;
        }
    }

    // Tutarı alır ve ödemeyi başlatır: tutar varsa kart formu açılır, yoksa (puan / kampanya) "Siparişi Tamamla".
    async function startCheckout() {
        if (pay.busy) return;
        pay.busy = true;
        resetPaymentPanel();
        payStatus("Ödeme formu hazırlanıyor…");
        try {
            if (!(await abandonPayment())) return;
            const q = await fetchQuote();
            renderQuote(q);
            if (q.amountToPay <= 0) {
                payStatus("");
                $("payFreeText").textContent = q.pointsUsed > 0
                    ? "Tutarın tamamı MektupPuan ile karşılanıyor; kart bilgisi gerekmez."
                    : "Kampanya indirimiyle ödenecek tutar yok; kart bilgisi gerekmez.";
                $("payFreeButton").textContent = q.pointsUsed > 0 ? "Puanla Öde ve Gönder" : "Ücretsiz Gönder";
                $("payFreeBox").classList.remove("d-none");
                return;
            }
            if (q.paymentBlocked) { payStatus("Şu an çevrimiçi ödeme alınamıyor. Lütfen daha sonra tekrar deneyin.", "danger"); return; }
            if (q.method === "BankTransfer") { payStatus(""); showBankTransfer(q); return; }
            const body = new FormData();
            body.append("method", pay.method);
            body.append("usePoints", pay.usePoints);
            if (q.couponApplied && q.couponCode) body.append("coupon", q.couponCode);
            appendConfirmations(body);
            const started = await postPayment(`/mektup/${letterId()}/odeme`, body);
            if (started.completed) { dirty = false; location.href = started.redirectUrl; return; }
            // iyzico ortak ödeme sayfası çerçevede açılmaz: sayfanın tamamı ödemeye gider, ödeme sonrası sonuca döner.
            if (started.externalUrl) { dirty = false; location.href = started.externalUrl; return; }
            pay.oid = started.merchantOid;
            const frame = $("payFrame");
            if (/^https:\/\/(www\.)?paytr\.com\//i.test(started.formUrl)) {
                await loadResizer();
                frame.addEventListener("load", () => window.iFrameResize?.({}, "#payFrame"), { once: true });
            } else if (!started.formUrl.startsWith("/")) {
                // PTT Akıllı Esnaf / Garanti ortak ödeme sayfası yüksekliğini bildirmez; banka 3D sayfasına yer bırakılır.
                frame.classList.add("pay-frame-bank");
                // Tarayıcı banka sayfasını çerçevede açamazsa müşteri aynı ödemeyi tam sayfada sürdürebilir.
                $("payFrameOpen").href = started.formUrl;
                $("payFrameFallback").classList.remove("d-none");
            }
            frame.src = started.formUrl;
            $("payFrameBox").classList.remove("d-none");
            payStatus("");
        } catch (e) {
            payStatus(e.message, "danger");
        } finally {
            pay.busy = false;
        }
    }

    // Geri dönerken: kart bilgileri girilmiş olabilir; ödeme tamamlandıysa vazgeçilmemeli.
    async function leavePayment() {
        if (!pay.oid) return true;
        if (!window.confirm("Ödeme formu kapatılacak; mektubunuz taslak olarak kalır.\nÖdemeyi tamamladıysanız geri dönmeyin; sonuç birkaç saniye içinde gelir.")) return false;
        const ok = await abandonPayment();
        if (ok) resetPaymentPanel();
        return ok;
    }

    $("payMethods").addEventListener("click", (e) => {
        const b = e.target.closest("[data-method]");
        if (!b || b.dataset.method === pay.method || pay.busy) return;
        pay.method = b.dataset.method;
        startCheckout();
    });
    $("payUsePoints").addEventListener("change", (e) => { pay.usePoints = e.target.checked; startCheckout(); });
    const applyCoupon = () => { pay.coupon = $("payCoupon").value.trim().toUpperCase() || null; startCheckout(); };
    $("payCouponApply").addEventListener("click", applyCoupon);
    $("payCoupon").addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); applyCoupon(); } });
    $("payCouponRemove").addEventListener("click", () => { pay.coupon = null; $("payCoupon").value = ""; startCheckout(); });
    // Ücretsiz / puanla tamamlama ve havale ile sipariş: ikisi de ödemeyi tek istekle başlatıp yönlendirir.
    const submitOrder = (button) => async () => {
        button.disabled = true;
        try {
            const body = new FormData();
            body.append("method", pay.method);
            body.append("usePoints", pay.usePoints);
            if (pay.quote?.couponApplied && pay.quote.couponCode) body.append("coupon", pay.quote.couponCode);
            appendConfirmations(body);
            const done = await postPayment(`/mektup/${letterId()}/odeme`, body);
            dirty = false;
            location.href = done.redirectUrl ?? `/mektup/${letterId()}`;
        } catch (e) {
            button.disabled = false;
            payStatus(e.message, "danger");
        }
    };
    $("payBankButton").addEventListener("click", submitOrder($("payBankButton")));
    $("payFreeButton").addEventListener("click", submitOrder($("payFreeButton")));
    editor.addEventListener("input", () => { if (editor.textContent.trim()) $("contentError").hidden = true; });

    // Sunucu doğrulama hatasıyla dönülürse hatalı alanın bulunduğu adım açılır.
    const firstError = form.querySelector(".input-validation-error, .field-validation-error");
    // Alan bazlı hata yoksa (ör. adres alanları) ama özet hata gösteriyorsa iletişim bilgileri adımı açılır.
    const summaryHasErrors = form.querySelector(".validation-summary-errors li");
    const errorStep = firstError?.closest(".wizard-step") ?? (summaryHasErrors ? $("wizardStep3") : null);

    form.addEventListener("input", render);
    form.addEventListener("change", render);

    // Kaydedilmemiş değişiklik uyarısı
    let dirty = false;
    // Ödeme sekmesindeki alanlar (kupon, puan, yöntem) mektuba kaydedilecek veri değildir.
    form.addEventListener("input", (e) => { if (!e.target.closest("#wizardStep5")) dirty = true; });
    form.addEventListener("submit", () => { syncContent(); dirty = false; });
    // Tarayıcı kapatılır / yenilenirse tarayıcının kendi uyarısı çıkar (özel metin gösterilemez).
    // Ödeme sekmesinde uyarı yok: taslak bu sekmeye girerken kaydedilir, burada kaydedilecek veri olmaz.
    window.addEventListener("beforeunload", (e) => { if (dirty && current !== 5) e.preventDefault(); });

    // Sitedeki bir bağlantıyla ayrılırken: "Yaptığınız değişiklikler kaydedilsin mi?" (Kaydet / Kaydetme / Vazgeç).
    const leaveModalEl = $("leaveModal");
    const leaveModal = window.bootstrap && leaveModalEl ? bootstrap.Modal.getOrCreateInstance(leaveModalEl) : null;
    let leaveTo = null;

    document.addEventListener("click", (e) => {
        if (!dirty || current === 5 || !leaveModal || e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
        const a = e.target.closest("a[href]");
        if (!a || a.target === "_blank" || a.hasAttribute("download") || a.closest("#leaveModal")) return;
        const url = new URL(a.href, location.href);
        if (url.origin !== location.origin || (url.pathname === location.pathname && url.hash)) return;
        e.preventDefault();
        leaveTo = url.href;
        $("leaveError").hidden = true;
        leaveModal.show();
    });

    $("leaveDiscard")?.addEventListener("click", () => {
        dirty = false;
        location.href = leaveTo;
    });

    $("leaveSave")?.addEventListener("click", async () => {
        const button = $("leaveSave");
        button.disabled = true;
        const ok = await saveDraft();
        button.disabled = false;
        if (ok) {
            location.href = leaveTo;
        } else {
            $("leaveError").textContent = draftStatus.textContent;
            $("leaveError").hidden = false;
        }
    });

    if (errorStep) showStep(Number(errorStep.dataset.step), false);
    else render();
    // "#odeme" ile açılınca (mektup sayfasındaki "Ödemeye Geç", başarısız ödemede "Tekrar Dene") doğrudan Ödeme sekmesi;
    // aradaki adımlar yine doğrulanır, eksik varsa o adımda kalınır.
    if (!errorStep && location.hash === "#odeme" && field("Id").value) goTo(5);
})();
