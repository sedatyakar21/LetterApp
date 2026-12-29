// Yönetim paneli baskı sayfası.
// - "Zarf Yazdır", "Mektup Yazdır" vb. düğmeler yalnızca o bölümü yazdırır; "Tümünü Yazdır" hepsini.
// - PDF belgelerin her sayfası pdf.js ile görüntüye çevrilip baskıya eklenir.
// - Tüm görseller ve PDF'ler hazır olunca düğmeler açılır.
(function () {
    "use strict";

    const status = document.getElementById("printStatus");
    const printButtons = [...document.querySelectorAll("[data-print]")];
    const parts = ["label", "letter", "photos", "postcards", "documents"];
    let pdfErrors = 0;

    // ---------------- Bölüm yazdırma ----------------

    // Yalnızca istenen bölümler görünür kalır (ekranda da baskıda da).
    function showOnly(visible) {
        parts.forEach(p => document.body.classList.toggle("hide-" + p, !visible.includes(p)));
        markFirstVisible();
    }

    // İlk görünen bölümden önce sayfa sonu olmasın (baskıda boş ilk sayfa çıkmasın).
    function markFirstVisible() {
        const sheets = [...document.querySelectorAll(".print-pages .sheet")];
        sheets.forEach(s => s.classList.remove("first-visible"));
        const first = sheets.find(s => s.offsetParent !== null);
        if (first) first.classList.add("first-visible");
    }

    // Basılan bölüme göre belgenin genel sayfa boyutu: zarf → seçili zarf boyutu, mektup ve belgeler → A4.
    // Yazdırma penceresi kâğıt boyutunu buradan önerir; yazıcıda o boyut tanımlı değilse pencereden bir kez seçilir.
    const envelopePageSizes = { z1318: "180mm 130mm", dl: "220mm 110mm", c5: "229mm 162mm", c4: "324mm 229mm" };
    let pageSizeStyle = null;
    function setPageSize(part) {
        pageSizeStyle?.remove();
        pageSizeStyle = null;
        const size = part === "label" ? envelopePageSizes[document.getElementById("envelopeSize")?.value ?? "z1318"]
            : part === "letter" || part === "documents" ? "A4 portrait" : null;
        if (!size) return;
        pageSizeStyle = document.createElement("style");
        pageSizeStyle.textContent = part === "label" ? `@page { size: ${size}; margin: 0; }` : `@page { size: ${size}; margin: 12mm; }`;
        document.head.appendChild(pageSizeStyle);
    }

    function printPart(part) {
        showOnly(part === "all" ? parts : [part]);
        setPageSize(part);
        window.print();
    }

    // Yazdırma penceresi kapanınca tüm bölümler yeniden görünür ve sayfa boyutu varsayılana (A4) döner.
    window.addEventListener("afterprint", () => { showOnly(parts); setPageSize(null); });
    printButtons.forEach(b => b.addEventListener("click", () => printPart(b.dataset.print)));

    // ---------------- Uzun mektubu sayfalara bölme ----------------
    // Her mektup sayfası sabit A4 yüksekliğindedir; sığmayan metin yeni bir sayfaya taşınır.
    // Böylece "[gönderen → alıcı]" altbilgisi her sayfanın altında basılır (başlık yalnızca ilk sayfada).

    function fits(box) { return box.scrollHeight <= box.clientHeight + 1; }

    // Altbilgi: "[gönderen → alıcı] Sayfa[n/toplam]" (her mektubun sayfaları 1'den başlar; toplam o mektubun sayfa sayısı).
    function numberPages(pages) {
        pages.forEach((p, i) => {
            const foot = p.querySelector(".letter-foot");
            foot.dataset.base ??= foot.textContent.trim();
            foot.textContent = `${foot.dataset.base} Sayfa[${i + 1}/${pages.length}]`;
        });
    }

    // Satır aralığı (px): ilk değer normal baskı düzeni (site.css .paper ile aynı). Son sayfaya yalnızca birkaç satır
    // kalıyorsa sıradaki daha sık değerler denenir; mektup bir sayfa kısalıyorsa ilk işe yarayan kullanılır.
    const lineHeights = [32, 31, 30, 29, 28];
    const maxOrphanLines = 3;

    function paginateLetter(first) {
        const template = first.cloneNode(true);
        template.querySelector(".letter-head")?.remove();
        template.classList.remove("first-visible");

        // Metin biçimli olabilir (kalın / italik / renk): bölme karakter konumuna göre yapılır ve her sayfaya
        // kaynak içeriğin o aralığı biçimiyle birlikte kopyalanır (Range.cloneContents).
        const source = first.querySelector(".paper-content").cloneNode(true);
        const full = source.textContent;
        const nodes = [];
        for (let walker = document.createTreeWalker(source, NodeFilter.SHOW_TEXT), n, at = 0; (n = walker.nextNode());) {
            nodes.push({ node: n, start: at });
            at += n.nodeValue.length;
        }
        const point = (offset) => {
            let i = nodes.length - 1;
            while (i > 0 && nodes[i].start > offset) i--;
            return nodes[i] ? [nodes[i].node, Math.min(offset - nodes[i].start, nodes[i].node.nodeValue.length)] : [source, 0];
        };
        const slice = (start, end) => {
            const range = document.createRange();
            range.setStart(...point(start));
            range.setEnd(...point(end));
            return range.cloneContents();
        };
        const isSpace = (i) => /\s/.test(full[i] ?? "");

        const layout = (lineHeight) => layoutPages(first, template, full, slice, isSpace, lineHeight);
        const [normal, ...tighter] = lineHeights;
        let pages = layout(normal);
        const last = pages[pages.length - 1].querySelector(".paper-content");
        if (pages.length > 1 && last.offsetHeight <= maxOrphanLines * normal + 1) {
            const count = pages.length;
            for (const lineHeight of [...tighter, normal]) {
                pages.slice(1).forEach(p => p.remove());
                pages = layout(lineHeight);
                if (pages.length < count) break;
            }
        }
        numberPages(pages);
    }

    // Metni verilen satır aralığıyla sayfalara yerleştirir; ilk sayfadan sonrasını DOM'a ekler ve sayfaları döndürür.
    function layoutPages(first, template, full, slice, isSpace, lineHeight) {
        const setLineHeight = (p) => { p.querySelector(".paper").style.lineHeight = `${lineHeight}px`; };
        const pages = [first];
        let page = first;
        let start = 0;
        setLineHeight(first);
        while (start < full.length && isSpace(start)) start++;
        for (let guard = 0; guard < 200; guard++) {
            const content = page.querySelector(".paper-content");
            const box = page.querySelector(".letter-body");
            content.replaceChildren(slice(start, full.length));
            if (fits(box)) break;

            // Sığan en uzun başlangıcı ikili aramayla bul.
            let lo = start + 1, hi = full.length;
            while (lo < hi) {
                const mid = Math.ceil((lo + hi) / 2);
                content.replaceChildren(slice(start, mid));
                if (fits(box)) lo = mid; else hi = mid - 1;
            }
            // Kelimenin ortasından bölme: son boşluk / satır sonundan kes (çok gerideyse olduğu gibi bırak).
            let cut = lo;
            const ws = Math.max(full.lastIndexOf(" ", lo), full.lastIndexOf("\n", lo));
            if (ws > start && ws - start > (lo - start) * 0.6) cut = ws;
            let end = cut;
            while (end > start && isSpace(end - 1)) end--;
            content.replaceChildren(slice(start, end));
            start = cut;
            while (start < full.length && isSpace(start)) start++;
            if (start >= full.length) break;

            const next = template.cloneNode(true);
            setLineHeight(next);
            page.after(next);
            page = next;
            pages.push(page);
        }
        return pages;
    }

    async function paginateLetters() {
        // Ölçüm için bölüm görünür olmalı (kutucuk kapalı olsa bile geçici olarak aç).
        const hidden = document.body.classList.contains("hide-letter");
        document.body.classList.remove("hide-letter");
        try { await document.fonts.ready; } catch { /* yazı tipi yüklenemezse yedek yazı tipiyle devam */ }
        document.querySelectorAll(".print-pages .sheet.part-letter").forEach(paginateLetter);
        document.body.classList.toggle("hide-letter", hidden);
        markFirstVisible();
    }

    // ---------------- Zarf boyutu ----------------

    const sizeSelect = document.getElementById("envelopeSize");
    const sizeKey = "orderPrint.envelopeSize";
    function applyEnvelopeSize() {
        [...sizeSelect.options].map(o => o.value).forEach(s => document.body.classList.toggle("env-" + s, sizeSelect.value === s));
        try { localStorage.setItem(sizeKey, sizeSelect.value); } catch { /* önemsiz */ }
    }
    if (sizeSelect) {
        try {
            const saved = localStorage.getItem(sizeKey);
            if (saved && [...sizeSelect.options].some(o => o.value === saved)) sizeSelect.value = saved;
        } catch { /* yok say */ }
        sizeSelect.addEventListener("change", applyEnvelopeSize);
        applyEnvelopeSize();
    }

    // ---------------- PDF → görüntü ----------------

    const pdfjs = window.pdfjsLib;
    if (pdfjs) pdfjs.GlobalWorkerOptions.workerSrc = window.pdfWorkerSrc;

    async function renderPdf(placeholder) {
        const name = placeholder.dataset.name;
        // isEvalSupported: false → kötü niyetli PDF yazı tiplerinin kod çalıştırmasını engeller (CVE-2024-4367).
        const doc = await pdfjs.getDocument({ url: placeholder.dataset.pdf, isEvalSupported: false, withCredentials: true }).promise;
        const pages = [];
        for (let n = 1; n <= doc.numPages; n++) {
            const page = await doc.getPage(n);
            const viewport = page.getViewport({ scale: 2.5 }); // ~180 dpi: baskıda net
            const canvas = document.createElement("canvas");
            canvas.width = Math.floor(viewport.width);
            canvas.height = Math.floor(viewport.height);
            const ctx = canvas.getContext("2d");
            ctx.fillStyle = "#fff";
            ctx.fillRect(0, 0, canvas.width, canvas.height);
            await page.render({ canvasContext: ctx, viewport }).promise;

            const img = new Image();
            img.alt = `${name} — sayfa ${n}/${doc.numPages}`;
            img.src = await new Promise(resolve => canvas.toBlob(b => resolve(URL.createObjectURL(b)), "image/png"));
            await img.decode().catch(() => { });

            const sheet = document.createElement("section");
            sheet.className = "sheet part-documents sheet-image";
            sheet.appendChild(img);
            pages.push(sheet);
            page.cleanup();
        }
        await doc.destroy();
        placeholder.replaceWith(...pages);
    }

    function showPdfError(placeholder, error) {
        pdfErrors++;
        placeholder.classList.remove("pdf-placeholder");
        placeholder.classList.add("pdf-error", "no-print");
        placeholder.innerHTML = "";
        const msg = document.createElement("div");
        msg.innerHTML = "<strong>Bu PDF otomatik hazırlanamadı; lütfen ayrıca yazdırın:</strong> ";
        const link = document.createElement("a");
        link.href = placeholder.dataset.pdf;
        link.target = "_blank";
        link.rel = "noopener";
        link.textContent = placeholder.dataset.name; // dosya adı metin olarak eklenir (HTML değil)
        msg.appendChild(link);
        placeholder.appendChild(msg);
        console.error("PDF hazırlanamadı:", placeholder.dataset.name, error);
    }

    // Yatay fotoğraflar ve kartpostallar 15×10 cm (yatay) sayfaya basılır; dikey ve kare olanlar 10×15 cm.
    function orientPhotos() {
        document.querySelectorAll(".photo-sheet img").forEach(img => {
            const landscape = img.naturalWidth > img.naturalHeight;
            const sheet = img.closest(".photo-sheet");
            sheet.classList.toggle("photo-landscape", landscape);
            sheet.classList.toggle("photo-portrait", !landscape);
        });
    }

    // ---------------- Hazırlık ----------------

    function waitForImages() {
        return Promise.all([...document.querySelectorAll("img[data-wait]")].map(img =>
            img.complete ? Promise.resolve() : new Promise(r => { img.onload = img.onerror = r; })));
    }

    async function prepare() {
        status.textContent = "Mektuplar sayfalara bölünüyor…";
        await paginateLetters();

        const placeholders = [...document.querySelectorAll(".pdf-placeholder")];
        let done = 0;
        const update = () => {
            if (placeholders.length) status.textContent = `PDF belgeler hazırlanıyor (${done}/${placeholders.length})…`;
            else status.textContent = "Görseller yükleniyor…";
        };
        update();

        for (const p of placeholders) {
            try {
                if (!pdfjs) throw new Error("pdf.js yüklenemedi");
                await renderPdf(p);
            } catch (e) {
                showPdfError(p, e);
            }
            done++;
            update();
        }
        await waitForImages();
        orientPhotos();
        markFirstVisible();

        // Basılacak bir şeyi olmayan düğmeler (ör. hiç fotoğraf yoksa "Fotoğrafları Yazdır") kapalı kalır.
        printButtons.forEach(b => {
            b.disabled = b.dataset.empty === "true";
            if (b.disabled) b.title = "Bu siparişlerde yazdırılacak öğe yok.";
        });
        status.textContent = pdfErrors > 0
            ? `⚠ ${pdfErrors} PDF hazırlanamadı; bağlantılarından ayrıca yazdırın.`
            : "Baskıya hazır.";
        status.classList.toggle("text-danger", pdfErrors > 0);
        status.classList.toggle("text-success", pdfErrors === 0);
    }

    window.addEventListener("beforeprint", markFirstVisible);
    prepare();
})();
