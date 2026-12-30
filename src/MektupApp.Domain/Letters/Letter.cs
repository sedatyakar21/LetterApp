using MektupApp.Domain.Common;

namespace MektupApp.Domain.Letters;

/// <summary>
/// Mektup aggregate root'u. Taslaktan teslimata kadar mektubun tüm yaşam döngüsünü
/// ve iş kurallarını (ne zaman düzenlenebilir, ne zaman ödenebilir, adres ne zaman
/// değiştirilebilir vb.) kendi içinde korur.
/// </summary>
public sealed class Letter : AggregateRoot
{
    public const int MaxContentLength = 25_000;
    public const int MaxPhotos = 30;
    public const int MaxDocuments = 20;
    public const int MaxPostcards = 50;

    private readonly List<Postcard> _postcards = [];
    private readonly List<LetterPhoto> _photos = [];
    private readonly List<LetterDocument> _documents = [];
    private readonly List<LetterStatusChange> _history = [];
    private readonly List<LetterInvoice> _invoices = [];

    public const int MaxInvoices = 10;

    private Letter() { } // EF Core

    public Guid CustomerId { get; private set; }
    /// <summary>
    /// Müşteriye gösterilen, havale açıklamasına yazılan benzersiz sipariş no (ör. "SY548640"; bkz. <see cref="OrderNumber"/>).
    /// Taslak oluşurken kimlikten geçici olarak türetilir; servis müşterinin adıyla benzersiz numarayı <see cref="AssignOrderNo"/> ile verir.
    /// </summary>
    public string OrderNo { get; private set; } = string.Empty;
    public string SenderName { get; private set; } = string.Empty;
    public PostalAddress SenderAddress { get; private set; } = null!;
    public Recipient Recipient { get; private set; } = null!;
    /// <summary>Mektubun düz metni (karakter sınırı, sayfa sayısı ve önizlemeler bunun üzerinden).</summary>
    public string Content { get; private set; } = string.Empty;
    /// <summary>
    /// Biçimli metin (kalın / italik / altı çizili / renk): <see cref="LetterRichText"/> biçiminde; biçim yoksa null.
    /// Düz metni <see cref="Content"/> ile birebir aynıdır.
    /// </summary>
    public string? FormattedContent { get; private set; }
    public LetterStyle Style { get; private set; } = LetterStyle.Default;
    /// <summary>Seçilen koku (yoksa kokusuz).</summary>
    public LetterScent? Scent { get; private set; }
    /// <summary>Zarfa konan kartpostallar (seçim sırasıyla; her kartpostal bir kez, en çok <see cref="MaxPostcards"/>).</summary>
    public IReadOnlyList<Postcard> Postcards => _postcards.AsReadOnly();

    public LetterStatus Status { get; private set; }
    public PaymentMethod? PaymentMethod { get; private set; }
    public decimal? PaidAmount { get; private set; }
    public DateTime? PaidAt { get; private set; }
    public decimal PointsUsed { get; private set; }
    /// <summary>Kullanılan puanın ödeme anındaki TL karşılığı (indirim tutarı).</summary>
    public decimal PointsDiscount { get; private set; }
    public decimal PointsToEarn { get; private set; }
    /// <summary>Ödemede uygulanan kampanya ve indirim tutarı (ödeme anında sabitlenir).</summary>
    public Guid? CampaignId { get; private set; }
    public string? CampaignTitle { get; private set; }
    public decimal CampaignDiscount { get; private set; }
    public Guid? ReferrerCustomerId { get; private set; }
    public decimal ReferralPointsToEarn { get; private set; }
    public string? PaymentReference { get; private set; }
    public string? TrackingCode { get; private set; }

    // Taşıyıcı (PTT) entegrasyonu
    public string? Carrier { get; private set; }
    public string? CarrierReference { get; private set; }
    public string? CarrierLastMovement { get; private set; }
    public DateTime? CarrierLastMovementAt { get; private set; }
    public DateTime? CarrierCheckedAt { get; private set; }
    public bool IsDeleted { get; private set; }

    /// <summary>Müşterinin ödemeye geçerken işaretlediği sipariş onaylarının metinleri (her satır bir madde; anlık kopya).</summary>
    public string? AcceptedConfirmations { get; private set; }
    public DateTime? ConfirmationsAcceptedAt { get; private set; }

    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public IReadOnlyCollection<LetterPhoto> Photos => _photos.AsReadOnly();
    /// <summary>Basılıp mektupla birlikte zarfa konan belgeler (dilekçe, vekaletname, okul belgesi vb.).</summary>
    public IReadOnlyCollection<LetterDocument> Documents => _documents.OrderBy(d => d.AddedAt).ToList().AsReadOnly();
    public IReadOnlyCollection<LetterStatusChange> History => _history.OrderBy(h => h.At).ToList().AsReadOnly();
    /// <summary>Yönetimin siparişe eklediği faturalar (müşteri görüntüleyip indirebilir).</summary>
    public IReadOnlyCollection<LetterInvoice> Invoices => _invoices.OrderBy(i => i.AddedAt).ToList().AsReadOnly();
    /// <summary>Fatura yalnızca siparişe dönüşmüş (ödemesi alınmış) mektuba eklenebilir.</summary>
    public bool CanAttachInvoice => Status is not (LetterStatus.Draft or LetterStatus.AwaitingPayment);

    public int PageCount => LetterPages.Count(Content, Style.Font, Style.Size);
    public bool IsEditable => Status == LetterStatus.Draft;
    /// <summary>Postaya verilene kadar; taşıyıcı kaydı (takip numarası) açıldıysa önce o kayıt iptal edilmeli.</summary>
    public bool CanChangeAddress => Status is LetterStatus.Draft or LetterStatus.Paid ||
        (Status == LetterStatus.InProduction && Carrier is null);
    /// <summary>Yönetici iptali: taslak veya ödenmiş (henüz basıma alınmamış) mektup.</summary>
    public bool CanCancel => Status is LetterStatus.Draft or LetterStatus.Paid;
    /// <summary>Müşteri ödemesi alınmış siparişi kendisi iptal edemez; yalnızca yönetici iptal eder (ücret iadesiyle).</summary>
    public bool CanCustomerCancel => Status == LetterStatus.Draft;
    public bool CanDelete => Status is LetterStatus.Draft or LetterStatus.Delivered or LetterStatus.Cancelled;

    // ---------- Oluşturma ----------

    public static Letter CreateDraft(Guid customerId, string senderName, PostalAddress senderAddress, Recipient recipient)
    {
        if (customerId == Guid.Empty) throw new DomainException("Müşteri bilgisi zorunludur.");

        var now = DateTime.UtcNow;
        var letter = new Letter
        {
            CustomerId = customerId,
            // Taslakta gönderen / alıcı henüz eksik olabilir; ödemeden önce EnsureReadyForCheckout tamamlığını arar.
            SenderName = Guard.Optional(senderName, "Gönderen adı", 100) ?? string.Empty,
            SenderAddress = senderAddress ?? throw new DomainException("Gönderen adresi zorunludur."),
            Recipient = recipient ?? throw new DomainException("Alıcı zorunludur."),
            Status = LetterStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now
        };
        letter.OrderNo = OrderNumber.Legacy(letter.Id);
        letter.AddHistory(LetterStatus.Draft, "Taslak oluşturuldu.");
        return letter;
    }

    /// <summary>Sipariş numarasını verir; yalnızca taslakta (müşteri numarayı henüz havale açıklamasına yazmamışken).</summary>
    public void AssignOrderNo(string orderNo)
    {
        if (Status != LetterStatus.Draft) throw new DomainException("Sipariş numarası yalnızca taslakta değiştirilebilir.");
        var no = (orderNo ?? string.Empty).Trim().ToUpperInvariant();
        if (no.Length is < 4 or > OrderNumber.MaxLength || !no.All(char.IsAsciiLetterOrDigit))
            throw new DomainException("Sipariş numarası geçersiz.");
        OrderNo = no;
    }

    // ---------- Taslak düzenleme ----------

    public void UpdateEnvelope(string senderName, PostalAddress senderAddress, Recipient recipient)
    {
        BeginChange();
        SenderName = Guard.Optional(senderName, "Gönderen adı", 100) ?? string.Empty;
        SenderAddress = senderAddress ?? throw new DomainException("Gönderen adresi zorunludur.");
        Recipient = recipient ?? throw new DomainException("Alıcı zorunludur.");
        Touch();
    }

    /// <summary>
    /// Düz metin yazar (ör. mobil uygulama). Metin değişmediyse mevcut biçimlendirme korunur; değiştiyse kaldırılır.
    /// </summary>
    public void WriteContent(string? content)
    {
        BeginChange();
        content ??= string.Empty;
        if (content == Content) return;
        if (content.Length > MaxContentLength)
            throw new DomainException($"Mektup en fazla {MaxContentLength} karakter olabilir.");
        Content = content;
        FormattedContent = null;
        Touch();
    }

    /// <summary>Biçimli metin yazar (web editörü). İzin verilmeyen her şey <see cref="LetterRichText"/> ile atılır.</summary>
    public void WriteFormattedContent(string? html)
    {
        BeginChange();
        if (html?.Length > LetterRichText.MaxFormattedLength)
            throw new DomainException("Mektubun biçimlendirmesi çok uzun; biraz sadeleştirip tekrar deneyin.");
        var result = LetterRichText.Parse(html);
        if (result.Text.Length > MaxContentLength)
            throw new DomainException($"Mektup en fazla {MaxContentLength} karakter olabilir.");
        if (result.Html.Length > LetterRichText.MaxFormattedLength)
            throw new DomainException("Mektubun biçimlendirmesi çok uzun; biraz sadeleştirip tekrar deneyin.");
        Content = result.Text;
        FormattedContent = result.HasFormatting ? result.Html : null;
        Touch();
    }

    /// <summary>Sayfada / baskıda gösterilecek güvenli HTML (satır sonları "\n"; pre-wrap ile gösterilir).</summary>
    public string ContentHtml => LetterRichText.ToHtml(FormattedContent, Content);

    /// <summary>Zarfta gönderen kutusunun altına mektubun yazılış tarihi basılsın mı (müşteri seçer).</summary>
    public bool DateOnEnvelope { get; private set; }

    /// <summary>
    /// Zarfa basılan tarih: mektubun en son güncellendiği gün (Türkiye saatiyle). Taslakta son kayıt;
    /// sipariş olduktan sonra taslaktan çıktığı an (sonraki kargo / fatura işlemleri tarihi değiştirmez).
    /// </summary>
    public DateOnly WrittenOn => DateOnly.FromDateTime(TurkeyTime.FromUtc(LastEditedAt));

    /// <summary>Müşterinin mektubu en son değiştirdiği an: taslakta son güncelleme, siparişte taslaktan çıkış anı.</summary>
    public DateTime LastEditedAt
    {
        get
        {
            if (Status == LetterStatus.Draft) return UpdatedAt;
            var history = _history.OrderBy(h => h.At).ToList();
            var lastDraft = history.FindLastIndex(h => h.Status == LetterStatus.Draft);
            return history.Skip(lastDraft + 1).FirstOrDefault()?.At ?? UpdatedAt;
        }
    }

    public void ShowDateOnEnvelope(bool show)
    {
        BeginChange();
        DateOnEnvelope = show;
        Touch();
    }

    /// <summary>Mektupla aynı zarfa takvim konsun mu (müşteri Ekstralar adımında seçer; yönetim → Takvim).</summary>
    public bool WithCalendar { get; private set; }

    public void AddCalendar(bool add)
    {
        BeginChange();
        WithCalendar = add;
        Touch();
    }

    // ---------- Radyo istek parça ----------

    /// <summary>Ekstralar adımında eklenen radyo istek parçası (yoksa null).</summary>
    public LetterSongRequest? SongRequest { get; private set; }
    public SongRequestStatus SongRequestStatus { get; private set; }
    /// <summary>İsteğin radyoya iletildiği ya da iletilemediğinin anlaşıldığı an.</summary>
    public DateTime? SongRequestProcessedAt { get; private set; }
    /// <summary>İletim notu: nasıl iletildi ya da neden iletilemedi (yönetimde görünür).</summary>
    public string? SongRequestNote { get; private set; }
    public const int SongRequestNoteMax = 300;

    /// <param name="request">Boş: istek parça yok.</param>
    public void SetSongRequest(LetterSongRequest? request)
    {
        BeginChange();
        SongRequest = request;
        SongRequestStatus = request is null ? SongRequestStatus.None : SongRequestStatus.Pending;
        SongRequestProcessedAt = null;
        SongRequestNote = null;
        Touch();
    }

    /// <summary>Ödemesi alınmış (iptal edilmemiş) sipariş.</summary>
    public bool IsPaidOrder => Status is LetterStatus.Paid or LetterStatus.InProduction or LetterStatus.Shipped or LetterStatus.Delivered;

    /// <summary>İstek parçanın radyoya iletilme zamanı geldi mi (ödenmiş sipariş, onaylanmış, henüz iletilmemiş).</summary>
    /// <remarks>Müşteri siparişi listesinden silmiş olsa da ödenmiş sipariş işlenir.</remarks>
    public bool IsSongRequestDue(DateTime nowUtc) =>
        SongRequest is { } r && SongRequestStatus == SongRequestStatus.Approved && IsPaidOrder && r.ForwardAt <= nowUtc;

    /// <summary>Yayın saatine kadar onaylanmamış istek (ödenmiş sipariş): artık iletilemez.</summary>
    public bool IsSongRequestExpiredUnapproved(DateTime nowUtc) =>
        SongRequest is { } r && SongRequestStatus == SongRequestStatus.Pending && IsPaidOrder && r.AirAt <= nowUtc;

    /// <summary>Yönetimde onaylanabilir / reddedilebilir mi (ödenmiş sipariş, yayın saati geçmemiş).</summary>
    public bool CanReviewSongRequest(DateTime nowUtc) =>
        SongRequest is { } r && IsPaidOrder && r.AirAt > nowUtc
        && SongRequestStatus is SongRequestStatus.Pending or SongRequestStatus.Approved;

    public void ApproveSongRequest(string approvedBy, DateTime nowUtc)
    {
        if (!CanReviewSongRequest(nowUtc) || SongRequestStatus != SongRequestStatus.Pending)
            throw new DomainException("Bu istek parça onaylanamaz (onay beklemiyor ya da yayın saati geçti).");
        SongRequestStatus = SongRequestStatus.Approved;
        SongRequestNote = Shorten($"Onaylayan: {approvedBy}");
        Touch();
    }

    /// <summary>İstek uygun bulunmadı: radyoya iletilmez; müşteri sipariş geçmişinde görür.</summary>
    public void RejectSongRequest(string reason, string rejectedBy, DateTime nowUtc)
    {
        if (!CanReviewSongRequest(nowUtc))
            throw new DomainException("Bu istek parça reddedilemez (zaten işlendi ya da yayın saati geçti).");
        reason = Guard.Required(reason, "Ret sebebi", 200);
        SongRequestStatus = SongRequestStatus.Rejected;
        SongRequestProcessedAt = DateTime.UtcNow;
        SongRequestNote = Shorten($"{reason} (reddeden: {rejectedBy})");
        AddHistory(Status, $"📻 İstek parçanız radyoya iletilmedi: {reason}");
        Touch();
    }

    public void MarkSongRequestForwarded(string note)
    {
        if (SongRequest is not { } r || SongRequestStatus != SongRequestStatus.Approved)
            throw new DomainException("İletilecek bir istek parça yok.");
        SongRequestStatus = SongRequestStatus.Forwarded;
        SongRequestProcessedAt = DateTime.UtcNow;
        SongRequestNote = Shorten(note);
        var program = r.ProgramName is null ? "" : $"{r.ProgramName} programı, ";
        AddHistory(Status, $"📻 İstek parçanız {r.RadioName} radyosuna iletildi ({program}yayın: {TurkeyTime.FromUtc(r.AirAt):dd.MM.yyyy HH:mm}).");
        Touch();
    }

    public void MarkSongRequestFailed(string reason)
    {
        if (SongRequest is null || SongRequestStatus is not (SongRequestStatus.Pending or SongRequestStatus.Approved))
            throw new DomainException("İletilecek bir istek parça yok.");
        SongRequestStatus = SongRequestStatus.Failed;
        SongRequestProcessedAt = DateTime.UtcNow;
        SongRequestNote = Shorten(reason);
        Touch();
    }

    /// <summary>Geçici bir gönderim hatası: istek beklemeye devam eder, not güncellenir (bir sonraki denemede yeniden gönderilir).</summary>
    public void NoteSongRequestRetry(string error)
    {
        if (SongRequestStatus != SongRequestStatus.Approved) return;
        SongRequestNote = Shorten(error);
        Touch();
    }

    private static string? Shorten(string? s)
    {
        s = s?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > SongRequestNoteMax ? s[..SongRequestNoteMax] : s;
    }

    /// <summary>Takvimin "en az N ek" ücretsizlik kuralında sayılan ekler: fotoğraf + belge + kartpostal.</summary>
    public int ExtraItemCount => Photos.Count + Documents.Count + Postcards.Count;

    public void ChangeStyle(LetterStyle style)
    {
        BeginChange();
        Style = style ?? throw new DomainException("Stil seçimi zorunludur.");
        Touch();
    }

    /// <param name="scent">Boş: kokusuz.</param>
    public void ChooseScent(LetterScent? scent)
    {
        BeginChange();
        Scent = scent;
        Touch();
    }

    /// <summary>Kartpostal seçimini değiştirir (boş liste: kartpostal yok). Aynı kartpostal iki kez eklenemez.</summary>
    public void SetPostcards(IEnumerable<Postcard>? postcards)
    {
        BeginChange();
        var list = (postcards ?? []).ToList();
        if (list.Count > MaxPostcards)
            throw new DomainException($"Bir mektuba en fazla {MaxPostcards} kartpostal eklenebilir.");
        if (list.Where(p => p.DesignId is not null).GroupBy(p => p.DesignId).Any(g => g.Count() > 1))
            throw new DomainException("Aynı kartpostal birden fazla seçilemez.");
        _postcards.Clear();
        _postcards.AddRange(list);
        Touch();
    }

    public LetterPhoto AddPhoto(string storageKey, string originalFileName)
    {
        BeginChange();
        if (_photos.Count >= MaxPhotos)
            throw new DomainException($"Bir mektuba en fazla {MaxPhotos} fotoğraf eklenebilir.");

        var photo = new LetterPhoto(Id, storageKey, originalFileName);
        _photos.Add(photo);
        Touch();
        return photo;
    }

    public LetterPhoto RemovePhoto(Guid photoId)
    {
        BeginChange();
        var photo = _photos.FirstOrDefault(p => p.Id == photoId)
                    ?? throw new DomainException("Fotoğraf bulunamadı.");
        _photos.Remove(photo);
        Touch();
        return photo;
    }

    /// <param name="pageCount">Basılacak yaprak sayısı (PDF'in sayfa sayısı; görselde 1). Ağırlık hesabında kullanılır.</param>
    public LetterDocument AddDocument(string storageKey, string originalFileName, int pageCount = 1)
    {
        BeginChange();
        if (_documents.Count >= MaxDocuments)
            throw new DomainException($"Bir mektuba en fazla {MaxDocuments} belge eklenebilir.");

        var document = new LetterDocument(Id, storageKey, originalFileName, pageCount);
        _documents.Add(document);
        Touch();
        return document;
    }

    public LetterDocument RemoveDocument(Guid documentId)
    {
        BeginChange();
        var document = _documents.FirstOrDefault(d => d.Id == documentId)
                       ?? throw new DomainException("Belge bulunamadı.");
        _documents.Remove(document);
        Touch();
        return document;
    }

    // ---------- Faturalar (yönetim) ----------

    /// <summary>Siparişe fatura ekler. Mektup düzenlemesi değildir; ödeme / durum etkilenmez.</summary>
    public LetterInvoice AddInvoice(string storageKey, string originalFileName) =>
        AddInvoices([(storageKey, originalFileName)])[0];

    /// <summary>Birden çok faturayı birlikte ekler; müşteriye tek bildirim gider. Biri eklenemezse hiçbiri eklenmez.</summary>
    public IReadOnlyList<LetterInvoice> AddInvoices(IReadOnlyList<(string StorageKey, string OriginalFileName)> files)
    {
        if (!CanAttachInvoice)
            throw new DomainException("Fatura yalnızca ödemesi alınmış siparişe eklenebilir.");
        if (files.Count == 0)
            throw new DomainException("Lütfen bir fatura dosyası seçin.");
        if (_invoices.Count + files.Count > MaxInvoices)
            throw new DomainException(_invoices.Count >= MaxInvoices
                ? $"Bir siparişe en fazla {MaxInvoices} fatura eklenebilir."
                : $"Bir siparişe en fazla {MaxInvoices} fatura eklenebilir; en fazla {MaxInvoices - _invoices.Count} dosya daha seçebilirsiniz.");
        var added = files.Select(f => new LetterInvoice(Id, f.StorageKey, f.OriginalFileName)).ToList();
        _invoices.AddRange(added);
        Touch();
        Raise(new LetterInvoiceAdded(Id, CustomerId, added[0].Id));
        return added;
    }

    public LetterInvoice RemoveInvoice(Guid invoiceId)
    {
        var invoice = _invoices.FirstOrDefault(i => i.Id == invoiceId)
                      ?? throw new DomainException("Fatura bulunamadı.");
        _invoices.Remove(invoice);
        Touch();
        return invoice;
    }

    // ---------- Sipariş yaşam döngüsü ----------

    /// <summary>Ödeme alınmadan önce mektubun gönderilebilir durumda olduğunu doğrular.</summary>
    public void EnsureReadyForCheckout()
    {
        EnsureEditable();
        if (string.IsNullOrWhiteSpace(Content))
            throw new DomainException("Boş bir mektup gönderilemez.");
        if (!Recipient.IsComplete)
            throw new DomainException(Recipient.Type == RecipientType.Soldier && Recipient.Detail is null && Recipient.FullName.Length > 0 && Recipient.Address.IsComplete
                ? "Askere gönderilen mektuplarda birlik bilgisi zorunludur."
                : "Ödemeden önce alıcının adını ve adresini eksiksiz girin.");
        if (!HasCompleteSender)
            throw new DomainException("Ödemeden önce gönderen adını ve adresini eksiksiz girin.");
    }

    /// <summary>
    /// Müşteri sipariş onaylarını işaretleyip ödemeye geçti: metinler (o anki hâliyle) ve zaman kaydedilir.
    /// Tekrar ödemeye geçilirse (ör. başarısız ödemeden sonra) son onay geçerlidir.
    /// </summary>
    public void AcceptConfirmations(IEnumerable<string> texts)
    {
        EnsureEditable();
        var lines = texts.Select(t => t.ReplaceLineEndings(" ").Trim()).Where(t => t.Length > 0).ToList();
        if (lines.Count == 0) return;
        AcceptedConfirmations = string.Join('\n', lines);
        ConfirmationsAcceptedAt = DateTime.UtcNow;
        Touch();
    }

    /// <summary>Gönderen adı ve iade adresi eksiksiz mi (taslakta eksik olabilir).</summary>
    public bool HasCompleteSender => SenderName.Length > 0 && SenderAddress.IsComplete;

    /// <summary>Alıcı ve gönderen bilgileri ödemeye hazır mı.</summary>
    public bool HasCompleteContacts => Recipient.IsComplete && HasCompleteSender;

    /// <summary>
    /// Kart / mobil ödeme formu açıldı: mektup taslak kalır (ödeme alınmazsa müşteri hiçbir şey yapmadan
    /// düzenlemeye devam eder); yalnızca hangi ödeme denemesinin beklendiği not edilir. Ödeme gelirse
    /// mektup doğrudan "Ödendi" olur.
    /// </summary>
    public void AttachCardPayment(string paymentReference)
    {
        EnsureReadyForCheckout();
        PaymentReference = Guard.Required(paymentReference, "Ödeme referansı", 100);
        Touch();
    }

    /// <summary>
    /// Havale / EFT siparişi: para gelene kadar mektup kilitlenir ve "Ödeme Bekleniyor" durumunda
    /// yönetici onayını bekler.
    /// </summary>
    public void BeginPayment(string paymentReference)
    {
        EnsureReadyForCheckout();
        PaymentReference = Guard.Required(paymentReference, "Ödeme referansı", 100);
        Transition(LetterStatus.AwaitingPayment, "Ödeme sayfasına yönlendirildi.");
    }

    /// <summary>Ödemesi beklenen havale siparişi oluştu (yöneticiye bildirilir).</summary>
    public void PlaceBankTransferOrder(decimal amount)
    {
        if (Status != LetterStatus.AwaitingPayment) throw new DomainException("Havale siparişi için ödeme başlatılmış olmalıdır.");
        Raise(new BankTransferOrderPlaced(Id, CustomerId, amount));
    }

    /// <summary>Ödeme başarısız oldu, süresi doldu veya müşteri vazgeçti: mektup tekrar düzenlenebilir.</summary>
    public void AbandonPayment(string reason)
    {
        if (Status == LetterStatus.Draft && PaymentReference is not null)
        {
            // Taslakta açılmış kart / mobil ödeme denemesi: yalnızca bağ kopar, durum zaten taslak.
            PaymentReference = null;
            Touch();
            return;
        }
        if (Status != LetterStatus.AwaitingPayment) return;
        PaymentReference = null;
        Transition(LetterStatus.Draft, Guard.Required(reason, "Neden", 200));
    }

    /// <summary>Bu ödeme denemesi mektubun beklediği (açık) deneme mi: taslakta kart ödemesi ya da havale siparişi.</summary>
    public bool HasOpenPayment(string paymentReference) =>
        !IsDeleted && PaymentReference == paymentReference
        && Status is LetterStatus.Draft or LetterStatus.AwaitingPayment;

    /// <param name="amount">Karttan / mobil ödemeyle tahsil edilen tutar (puan indirimi düşülmüş).</param>
    /// <param name="pointsUsed">Ödemede kullanılan MektupPuan.</param>
    /// <param name="pointsToEarn">Mektup postaya verildiğinde kazanılacak puan (ödeme anındaki ayara göre sabitlenir).</param>
    /// <param name="referrerCustomerId">Gönderen üyeyi davet eden üye (varsa).</param>
    /// <param name="referralPointsToEarn">Mektup postaya verildiğinde davet eden üyenin kazanacağı puan.</param>
    /// <param name="pointsDiscount">Kullanılan puanın ödeme anındaki TL karşılığı. Verilmezse 1 puan = 1 ₺ kabul edilir.</param>
    public void MarkPaid(Money amount, PaymentMethod method, string paymentReference,
        decimal pointsUsed = 0, decimal pointsToEarn = 0,
        Guid? referrerCustomerId = null, decimal referralPointsToEarn = 0,
        decimal? pointsDiscount = null, Campaigns.AppliedCampaign? campaign = null)
    {
        // Doğrudan (tamamı puanla) ödemede taslaktan, kart ödemesinde ise bu ödemeyi bekleyen durumdan gelinir.
        if (Status == LetterStatus.AwaitingPayment)
        {
            if (PaymentReference != paymentReference)
                throw new DomainException("Bu mektup başka bir ödemeyi bekliyor.");
        }
        else
        {
            EnsureReadyForCheckout();
        }
        if (string.IsNullOrWhiteSpace(Content))
            throw new DomainException("Boş bir mektup gönderilemez.");
        if (pointsUsed < 0 || pointsToEarn < 0 || referralPointsToEarn < 0 || pointsDiscount < 0)
            throw new DomainException("Puan tutarı negatif olamaz.");
        if (pointsUsed == 0 && pointsDiscount > 0)
            throw new DomainException("Puan kullanılmadan puan indirimi yapılamaz.");
        if (referrerCustomerId == CustomerId)
            throw new DomainException("Üye kendi referansından puan kazanamaz.");
        if (referralPointsToEarn > 0 && referrerCustomerId is null)
            throw new DomainException("Referans puanı için davet eden üye gereklidir.");

        ReferrerCustomerId = referrerCustomerId;
        ReferralPointsToEarn = referrerCustomerId is null ? 0 : decimal.Round(referralPointsToEarn, 2);

        PaidAmount = amount.Amount;
        PaidAt = DateTime.UtcNow;
        PaymentMethod = method;
        PaymentReference = Guard.Required(paymentReference, "Ödeme referansı", 100);
        PointsUsed = decimal.Round(pointsUsed, 2);
        PointsDiscount = decimal.Round(pointsDiscount ?? pointsUsed, 2);
        PointsToEarn = decimal.Round(pointsToEarn, 2);
        CampaignId = campaign?.CampaignId;
        CampaignTitle = campaign?.Title;
        CampaignDiscount = campaign is null ? 0 : decimal.Round(campaign.Discount, 2);

        var note = PointsUsed > 0
            ? $"Ödeme alındı ({amount} + {PointsUsed:N2} puan = {new Money(PointsDiscount)} indirim)."
            : $"Ödeme alındı ({amount}).";
        if (campaign is not null)
            note = note.TrimEnd('.') + $"; kampanya: {campaign.Title} (−{new Money(CampaignDiscount)}).";
        Transition(LetterStatus.Paid, note);
        Raise(new LetterPaid(Id, CustomerId, amount.Amount));
    }

    public void StartProduction()
    {
        if (Status != LetterStatus.Paid)
            throw new DomainException("Sadece ödemesi alınmış mektuplar basıma alınabilir.");
        Transition(LetterStatus.InProduction, "Mektup basılıyor ve zarflanıyor.");
    }

    /// <summary>
    /// Elle girilen takip numarasıyla postaya verir (gişeden verilen ya da entegrasyon dışı gönderiler).
    /// Taşıyıcı kaydı açılmış mektup <see cref="ShipRegistered"/> ile postaya verilir.
    /// </summary>
    /// <param name="carrier">Gönderiyi kayıt altına alan taşıyıcı (ör. "PTT"); elle girilen barkodda boş.</param>
    /// <param name="carrierReference">Taşıyıcı tarafındaki kayıt referansı (PTT'de "dosyaAdi").</param>
    public void Ship(string trackingCode, string? carrier = null, string? carrierReference = null)
    {
        if (Status != LetterStatus.InProduction)
            throw new DomainException("Sadece basımı tamamlanan mektuplar kargoya verilebilir.");
        if (HasCarrierRegistration)
            throw new DomainException($"Bu mektup için {Carrier} kaydı açılmış (takip kodu {TrackingCode}); \"Postaya Ver\" ile postaya verin ya da önce kaydı iptal edin.");
        TrackingCode = Letters.TrackingCode.Normalize(trackingCode);
        Carrier = Guard.Optional(carrier, "Taşıyıcı", 20);
        CarrierReference = Guard.Optional(carrierReference, "Taşıyıcı referansı", 100);
        Transition(LetterStatus.Shipped, Carrier is null
            ? $"Postaya verildi. Takip kodu: {TrackingCode}"
            : $"{Carrier} kaydı oluşturuldu, postaya verildi. Takip kodu: {TrackingCode}");
        Raise(new LetterShipped(Id, CustomerId, TrackingCode, PointsToEarn, ReferrerCustomerId, ReferralPointsToEarn));
    }

    /// <summary>Basımdaki mektup için taşıyıcı kaydı açılmış ve takip numarası alınmış; henüz postaya verilmedi.</summary>
    public bool HasCarrierRegistration => Status == LetterStatus.InProduction && Carrier is not null && TrackingCode is not null;

    /// <summary>
    /// Basım sırasında taşıyıcıda gönderi kaydı açılıp takip numarası alındı (zarfa basılır). Durum "Basımda" kalır;
    /// mektup taşıyıcıya teslim edilince <see cref="ShipRegistered"/> çağrılır.
    /// </summary>
    public void RegisterCarrierShipment(string trackingCode, string carrier, string? carrierReference)
    {
        if (Status != LetterStatus.InProduction)
            throw new DomainException("Takip numarası yalnızca basımdaki mektuplar için alınabilir.");
        if (TrackingCode is not null)
            throw new DomainException($"Bu mektubun takip numarası zaten var ({TrackingCode}).");
        TrackingCode = Letters.TrackingCode.Normalize(trackingCode);
        Carrier = Guard.Required(carrier, "Taşıyıcı", 20);
        CarrierReference = Guard.Optional(carrierReference, "Taşıyıcı referansı", 100);
        CarrierLastMovement = null;
        CarrierLastMovementAt = null;
        CarrierCheckedAt = null;
        AddHistory(LetterStatus.InProduction, $"{Carrier} takip numarası alındı: {TrackingCode}. Mektup postaya verilmek üzere hazırlanıyor.");
        Touch();
    }

    /// <summary>Takip numarası alınmış (taşıyıcı kaydı açılmış) mektup taşıyıcıya teslim edildi.</summary>
    public void ShipRegistered()
    {
        if (Status != LetterStatus.InProduction)
            throw new DomainException("Sadece basımdaki mektuplar postaya verilebilir.");
        if (!HasCarrierRegistration)
            throw new DomainException("Önce takip numarası alın (taşıyıcı kaydı açın) ya da takip numarasını elle girin.");
        Transition(LetterStatus.Shipped, $"Postaya verildi. Takip kodu: {TrackingCode}");
        Raise(new LetterShipped(Id, CustomerId, TrackingCode!, PointsToEarn, ReferrerCustomerId, ReferralPointsToEarn));
    }

    /// <summary>
    /// Taşıyıcıdaki kayıt silinebilir mi: kayıt bizim açtığımız ve henüz hareket (şube kabulü) görünmüyor.
    /// Basımdayken (takip numarası alınmış, postaya verilmemiş) ya da kargodayken hareket gelmeden.
    /// </summary>
    public bool CanCancelCarrierShipment =>
        Carrier is not null && CarrierReference is not null && TrackingCode is not null &&
        (Status == LetterStatus.InProduction || (Status == LetterStatus.Shipped && CarrierLastMovement is null));

    /// <summary>
    /// Taşıyıcı kaydı silindikten sonra takip numarasını kaldırır; mektup "Basımda" kalır / "Basımda"ya döner ve
    /// yeniden takip numarası alınabilir. Kazanılan puan geri alınmaz: yeniden postaya verildiğinde aynı mektup için
    /// tekrar puan yazılmaz.
    /// </summary>
    public void CancelCarrierShipment()
    {
        if (Status is not (LetterStatus.InProduction or LetterStatus.Shipped))
            throw new DomainException("Sadece basımdaki ya da kargodaki mektupların taşıyıcı kaydı iptal edilebilir.");
        if (Carrier is null || CarrierReference is null || TrackingCode is null)
            throw new DomainException(Status == LetterStatus.Shipped
                ? "Bu mektubun taşıyıcı kaydı yok (barkod elle girilmiş); takip numarasını Kargo Takibi ekranından düzeltin."
                : "Bu mektubun taşıyıcı kaydı yok.");
        if (Status == LetterStatus.Shipped && CarrierLastMovement is not null)
            throw new DomainException($"Gönderi {Carrier}'de işlem görmüş ({CarrierLastMovement}); iptal şubeden yapılmalı.");

        var oldCode = TrackingCode;
        var carrier = Carrier;
        TrackingCode = null;
        Carrier = null;
        CarrierReference = null;
        CarrierLastMovementAt = null;
        CarrierCheckedAt = null;
        var note = $"{carrier} kaydı iptal edildi (takip kodu {oldCode}). Mektup yeniden postaya verilecek.";
        if (Status == LetterStatus.Shipped)
            Transition(LetterStatus.InProduction, note);
        else
        {
            AddHistory(LetterStatus.InProduction, note);
            Touch();
        }
    }

    /// <summary>
    /// Taşıyıcıdan gelen son hareketi kaydeder. Hareket değiştiyse durum geçmişine not düşer
    /// (takip sayfasında görünür). Mektubun durumunu değiştirmez; teslim için MarkDelivered çağrılır.
    /// </summary>
    /// <returns>Yeni bir hareket kaydedildiyse true.</returns>
    public bool RecordCarrierUpdate(string movement, DateTime? occurredAt)
    {
        if (Status != LetterStatus.Shipped)
            throw new DomainException("Sadece kargodaki mektuplar için taşıyıcı hareketi kaydedilebilir.");

        CarrierCheckedAt = DateTime.UtcNow;
        var text = Guard.Required(movement, "Taşıyıcı hareketi", 250);
        if (text == CarrierLastMovement && occurredAt == CarrierLastMovementAt) return false;

        CarrierLastMovement = text;
        CarrierLastMovementAt = occurredAt;
        _history.Add(new LetterStatusChange(Id, LetterStatus.Shipped, $"{Carrier ?? "Posta"}: {text}",
            CarrierMovementHistoryTime(occurredAt, CarrierCheckedAt.Value)));
        Touch();
        return true;
    }

    /// <summary>
    /// Taşıyıcı hareketinin geçmişteki zamanı. Servis saati de gönderdiyse hareketin kendi zamanı; yalnızca gün
    /// gönderdiyse (Türkiye saatiyle 00:00) gün hareketten, saat sorgudan alınır. Gelecek tarihli / tarihsiz hareket: sorgu zamanı.
    /// </summary>
    public static DateTime CarrierMovementHistoryTime(DateTime? occurredAtUtc, DateTime queriedAtUtc)
    {
        if (occurredAtUtc is not { } occurred || occurred > queriedAtUtc) return queriedAtUtc;
        var local = TurkeyTime.FromUtc(occurred);
        if (local.TimeOfDay != TimeSpan.Zero) return occurred; // servis saati de gönderdi
        var day = local.Date;
        return TurkeyTime.ToUtc(day + TurkeyTime.FromUtc(queriedAtUtc).TimeOfDay);
    }

    /// <summary>
    /// Yönetimden elle girilen kargo hareketi (entegrasyon kapalıyken ya da gişeden verilen gönderilerde).
    /// Geçmişe hareketin gerçekleştiği zamanla yazılır; en yeni hareketse "son hareket" de güncellenir.
    /// </summary>
    public void AddManualMovement(string description, string? location, DateTime occurredAt)
    {
        if (Status != LetterStatus.Shipped)
            throw new DomainException("Sadece kargodaki mektuplara hareket eklenebilir.");
        if (occurredAt > DateTime.UtcNow.AddMinutes(5))
            throw new DomainException("Hareket zamanı ileri bir tarih olamaz.");

        var desc = Guard.Required(description, "Hareket", 200);
        var loc = Guard.Optional(location, "Yer", 45);
        var text = loc is null ? desc : $"{desc} ({loc})";

        _history.Add(new LetterStatusChange(Id, LetterStatus.Shipped, $"{Carrier ?? "Posta"}: {text}", occurredAt));
        if (CarrierLastMovementAt is null || occurredAt >= CarrierLastMovementAt)
        {
            CarrierLastMovement = text;
            CarrierLastMovementAt = occurredAt;
        }
        Touch();
    }

    /// <summary>Kargodaki mektubun takip numarasını düzeltir (yanlış girildiyse).</summary>
    public void CorrectTrackingCode(string trackingCode)
    {
        if (Status != LetterStatus.Shipped)
            throw new DomainException("Sadece kargodaki mektupların takip numarası değiştirilebilir.");
        var code = Letters.TrackingCode.Normalize(trackingCode);
        if (code == TrackingCode) return;
        TrackingCode = code;
        AddHistory(LetterStatus.Shipped, $"Takip kodu güncellendi: {code}");
        Touch();
    }

    /// <summary>Taşıyıcı sorgulandı ama yeni hareket yok (bir sonraki kontrol zamanı için).</summary>
    public void MarkCarrierChecked() => CarrierCheckedAt = DateTime.UtcNow;

    public void MarkDelivered(string? note = null)
    {
        if (Status != LetterStatus.Shipped)
            throw new DomainException("Sadece kargodaki mektuplar teslim edildi olarak işaretlenebilir.");
        Transition(LetterStatus.Delivered, Guard.Optional(note, "Not", 250) ?? "Alıcıya teslim edildi.");
        Raise(new LetterDelivered(Id, CustomerId));
    }

    public void Cancel(string reason)
    {
        if (!CanCancel)
            throw new DomainException("Basıma alınmış veya yola çıkmış mektuplar iptal edilemez.");
        var wasPaid = Status == LetterStatus.Paid;
        Transition(LetterStatus.Cancelled, Guard.Required(reason, "İptal nedeni", 200));
        if (wasPaid) Raise(new LetterCancelledAfterPayment(Id, CustomerId, PaidAmount ?? 0, PointsUsed));
    }

    /// <summary>
    /// Mektup dağıtıma çıkmadan önce alıcı adresi değiştirilebilir. Cezaevi alıcısında yeni adres başka bir kuruma
    /// aitse <paramref name="institution"/> o kurumun adıdır (null: kurum adı değişmez).
    /// <paramref name="inmateNote"/> verilirse cezaevi alıcısının baba adı ve koğuş numarası da güncellenir (boş değer siler);
    /// null ise mevcut değerler korunur. Diğer alıcı türlerinde yok sayılır.
    /// </summary>
    public void ChangeRecipientAddress(PostalAddress newAddress, string? institution = null,
        (string? FatherName, string? Ward)? inmateNote = null)
    {
        if (HasCarrierRegistration)
            throw new DomainException(CarrierRegisteredAddressError);
        if (!CanChangeAddress)
            throw new DomainException("Dağıtıma çıkmış bir mektubun adresi değiştirilemez.");
        var updated = Recipient.WithAddress(newAddress);
        if (institution is not null || inmateNote is not null)
            updated = updated.WithInmateInfo(institution ?? updated.Detail,
                inmateNote is { } n ? n.FatherName : updated.FatherName,
                inmateNote is { } w ? w.Ward : updated.Ward);

        var others = new List<string>();
        if (updated.FatherName != Recipient.FatherName) others.Add("baba adı");
        if (updated.Ward != Recipient.Ward) others.Add("koğuş numarası");
        var note = updated.Detail != Recipient.Detail
            ? $"Alıcı cezaevi ve adresi güncellendi ({updated.Detail})."
            : "Alıcı adresi güncellendi.";
        if (others.Count > 0)
            note = note.TrimEnd('.') + $"; {string.Join(" ve ", others)} değiştirildi.";

        Recipient = updated;
        if (Status != LetterStatus.Draft)
            AddHistory(Status, note);
        Touch();
    }

    private string CarrierRegisteredAddressError =>
        $"Bu mektup için {Carrier} kaydı açılmış (takip kodu {TrackingCode}); adresi değiştirmek için önce {Carrier} kaydını iptal edin.";

    /// <summary>
    /// Yönetici, mektup postaya verilene kadar alıcı ve gönderen (iade) adresini, cezaevi alıcısında ayrıca
    /// kurum (cezaevi) adını, baba adını ve koğuş numarasını düzeltebilir. Ödenmiş siparişte adresler eksiksiz olmalıdır;
    /// değişenler durum geçmişine yazılır. Cezaevi dışındaki alıcılarda kurum / baba adı / koğuş yok sayılır.
    /// Taşıyıcı kaydı (takip numarası) açılmışsa önce o kayıt iptal edilmelidir.
    /// </summary>
    public void ChangeDeliveryInfoByAdmin(PostalAddress recipientAddress, PostalAddress senderAddress,
        string? institution = null, string? fatherName = null, string? ward = null)
    {
        if (HasCarrierRegistration)
            throw new DomainException(CarrierRegisteredAddressError);
        if (!CanChangeAddress)
            throw new DomainException("Postaya verilmiş bir mektubun adresi değiştirilemez.");
        ArgumentNullException.ThrowIfNull(recipientAddress);
        ArgumentNullException.ThrowIfNull(senderAddress);
        if (Status != LetterStatus.Draft && (!recipientAddress.IsComplete || !senderAddress.IsComplete))
            throw new DomainException("Adres, ilçe ve il bilgileri eksiksiz olmalıdır.");

        var newRecipient = Recipient.WithAddress(recipientAddress).WithInmateInfo(institution, fatherName, ward);
        var changes = new List<string>();
        if (newRecipient.Detail != Recipient.Detail) changes.Add("cezaevi adı");
        if (newRecipient.Address != Recipient.Address) changes.Add("alıcı adresi");
        if (newRecipient.FatherName != Recipient.FatherName) changes.Add("baba adı");
        if (newRecipient.Ward != Recipient.Ward) changes.Add("koğuş numarası");
        if (senderAddress != SenderAddress) changes.Add("gönderen adresi");
        if (changes.Count == 0) return;

        Recipient = newRecipient;
        SenderAddress = senderAddress;
        if (Status != LetterStatus.Draft)
        {
            var what = string.Join(", ", changes);
            AddHistory(Status, $"{char.ToUpperInvariant(what[0])}{what[1..]} yönetici tarafından güncellendi.");
        }
        Touch();
    }

    public void Delete()
    {
        if (!CanDelete)
            throw new DomainException("İşlemdeki bir mektup silinemez.");
        IsDeleted = true;
        Touch();
    }

    /// <summary>Ödemesi beklenen ya da henüz postaya verilmemiş sipariş (hesap silmeyi engeller).</summary>
    public bool HasActiveOrder => Status is LetterStatus.AwaitingPayment or LetterStatus.Paid or LetterStatus.InProduction;

    /// <summary>
    /// Üye hesabını silince: mektup metni, fotoğraf ve belgeler silinir. Siparişe dönüşmüş mektupta adresler ve tutarlar
    /// yasal saklama için kalır; taslakta onlar da silinir.
    /// </summary>
    /// <returns>Silinmesi gereken dosyaların depolama anahtarları.</returns>
    public IReadOnlyList<string> EraseForDeletedAccount()
    {
        if (HasActiveOrder) throw new DomainException("İşlemdeki bir mektup silinemez.");
        var keys = _photos.Select(p => p.StorageKey).Concat(_documents.Select(d => d.StorageKey)).ToList();
        _photos.Clear();
        _documents.Clear();
        Content = string.Empty;
        FormattedContent = null;
        if (Status == LetterStatus.Draft)
        {
            SenderName = string.Empty;
            SenderAddress = PostalAddress.Draft(null, null, null, null);
            Recipient = Recipient.Draft(null, RecipientType.Standard, null, PostalAddress.Draft(null, null, null, null));
        }
        IsDeleted = true;
        Touch();
        return keys;
    }

    // ---------- Yardımcılar ----------

    /// <summary>
    /// Mektup değişecek: düzenlenebilir olmalı. Açık bir kart / mobil ödeme denemesi varsa geçersiz olur;
    /// o denemeden gelen para mektuba işlenmez, iade edilir (değişen mektup eski tutarla ödenemesin).
    /// </summary>
    private void BeginChange()
    {
        EnsureEditable();
        PaymentReference = null;
    }

    private void EnsureEditable()
    {
        if (Status == LetterStatus.AwaitingPayment)
            throw new DomainException("Ödeme işlemi sürüyor. Değişiklik yapmak için ödeme sayfasından vazgeçin.");
        if (!IsEditable)
            throw new DomainException("Ödemesi yapılmış bir mektup düzenlenemez.");
    }

    private void Transition(LetterStatus next, string note)
    {
        Status = next;
        AddHistory(next, note);
        Touch();
    }

    private void AddHistory(LetterStatus status, string note) =>
        _history.Add(new LetterStatusChange(Id, status, note));

    private void Touch() => UpdatedAt = DateTime.UtcNow;
}

/// <summary>Mektuba eklenmiş fotoğraf. Sadece Letter aggregate'i üzerinden yönetilir.</summary>
public sealed class LetterPhoto : Entity
{
    private LetterPhoto() { } // EF Core

    internal LetterPhoto(Guid letterId, string storageKey, string originalFileName)
    {
        LetterId = letterId;
        StorageKey = Guard.Required(storageKey, "Dosya anahtarı", 300);
        OriginalFileName = Guard.Required(originalFileName, "Dosya adı", 255);
        AddedAt = DateTime.UtcNow;
    }

    public Guid LetterId { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string OriginalFileName { get; private set; } = string.Empty;
    public DateTime AddedAt { get; private set; }
}

/// <summary>
/// Mektuba eklenmiş belge (PDF veya görsel). Basılıp mektupla birlikte zarfa konur.
/// Sadece Letter aggregate'i üzerinden yönetilir.
/// </summary>
public sealed class LetterDocument : Entity
{
    private LetterDocument() { } // EF Core

    internal LetterDocument(Guid letterId, string storageKey, string originalFileName, int pageCount = 1)
    {
        LetterId = letterId;
        StorageKey = Guard.Required(storageKey, "Dosya anahtarı", 300);
        OriginalFileName = Guard.Required(originalFileName, "Dosya adı", 255);
        PageCount = Math.Max(1, pageCount);
        AddedAt = DateTime.UtcNow;
    }

    public Guid LetterId { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string OriginalFileName { get; private set; } = string.Empty;
    /// <summary>Basılacak yaprak sayısı (PDF sayfa sayısı; görselde 1).</summary>
    public int PageCount { get; private set; } = 1;
    public DateTime AddedAt { get; private set; }
    public bool IsPdf => OriginalFileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Siparişe eklenmiş fatura (PDF veya görsel). Yasal saklama gereği hesap silinse de kalır.
/// Sadece Letter aggregate'i üzerinden yönetilir.
/// </summary>
public sealed class LetterInvoice : Entity
{
    private LetterInvoice() { } // EF Core

    internal LetterInvoice(Guid letterId, string storageKey, string originalFileName)
    {
        LetterId = letterId;
        StorageKey = Guard.Required(storageKey, "Dosya anahtarı", 300);
        OriginalFileName = Guard.Required(originalFileName, "Dosya adı", 255);
        AddedAt = DateTime.UtcNow;
    }

    public Guid LetterId { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string OriginalFileName { get; private set; } = string.Empty;
    public DateTime AddedAt { get; private set; }
    public bool IsPdf => OriginalFileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Dosya biçimi (ekranda gösterilir): PDF, HTML, XML ya da Görsel.</summary>
    public string Format => Path.GetExtension(OriginalFileName).ToLowerInvariant() switch
    {
        ".pdf" => "PDF",
        ".html" or ".htm" => "HTML",
        ".xml" => "XML",
        _ => "Görsel"
    };
}

/// <summary>Takip ekranında gösterilen durum geçmişi kaydı.</summary>
public sealed class LetterStatusChange : Entity
{
    private LetterStatusChange() { } // EF Core

    internal LetterStatusChange(Guid letterId, LetterStatus status, string note, DateTime? at = null)
    {
        LetterId = letterId;
        Status = status;
        Note = note;
        At = at ?? DateTime.UtcNow;
    }

    public Guid LetterId { get; private set; }
    public LetterStatus Status { get; private set; }
    public string Note { get; private set; } = string.Empty;
    public DateTime At { get; private set; }
}

/// <summary>
/// Sayfa sayısı hesaplama kuralı (fiyat, ağırlık ve yazdırma özeti). Yönetim → Yazdır'daki A4 baskıyla aynı
/// yerleşimi taklit eder: her paragraf (satır sonuyla ayrılan parça) seçilen yazı tipi ve boyutunda kaç satır
/// tutuyorsa o kadar satır sayılır; boş satır da bir satırdır. İlk sayfada üstte adres bloğu olduğu için
/// daha az satır sığar. Değerler baskı sayfasında ölçülmüştür (satır yüksekliği her yazı tipinde aynı).
/// Web editörü (letter-editor.js) ve mobil uygulama aynı kuralı /api/mobile/config'teki PageLayout ile uygular.
/// </summary>
public static class LetterPages
{
    public const int FirstPageLines = 25;
    public const int OtherPageLines = 30;

    /// <summary>Eski mobil sürümler için (config'te zorunlu alan); yeni hesapta kullanılmaz.</summary>
    public const int CharsPerPage = 2200;
    /// <summary>Eski mobil sürümler için (config'te zorunlu alan); yeni hesapta kullanılmaz.</summary>
    public const int CharsPerLineBreak = 60;

    /// <summary>Bir baskı satırına sığan ortalama karakter sayısı.</summary>
    public static int CharsPerLine(LetterFont font, TextSize size) => (font, size) switch
    {
        (LetterFont.Serif, TextSize.Small) => 98,
        (LetterFont.Serif, TextSize.Large) => 69,
        (LetterFont.Serif, _) => 83,
        (LetterFont.Sans, TextSize.Small) => 109,
        (LetterFont.Sans, TextSize.Large) => 76,
        (LetterFont.Sans, _) => 92,
        (LetterFont.Handwriting, TextSize.Small) => 96,
        (LetterFont.Handwriting, TextSize.Large) => 67,
        (LetterFont.Handwriting, _) => 81,
        // Zarif (Kurale) ve Süslü (Berkshire Swash) ölçüldü: harf genişlikleri Klasik ile aynı düzeyde.
        (LetterFont.Elegant or LetterFont.Ornate, TextSize.Small) => 98,
        (LetterFont.Elegant or LetterFont.Ornate, TextSize.Large) => 69,
        (LetterFont.Elegant or LetterFont.Ornate, _) => 83,
        _ => 83
    };

    /// <summary>İstemcilere gönderilen tablo: yazı tipi → yazı boyutu → satır başına karakter.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> CharsPerLineTable() =>
        Enum.GetValues<LetterFont>().ToDictionary(f => f.ToString(),
            f => (IReadOnlyDictionary<string, int>)Enum.GetValues<TextSize>().ToDictionary(s => s.ToString(), s => CharsPerLine(f, s)));

    /// <summary>Metnin baskıda tuttuğu satır sayısı.</summary>
    public static int Lines(string? content, LetterFont font, TextSize size)
    {
        var text = (content ?? string.Empty).Replace("\r", string.Empty).TrimEnd('\n');
        if (text.Length == 0) return 1;
        var perLine = CharsPerLine(font, size);
        var lines = 0;
        foreach (var paragraph in text.Split('\n'))
            lines += Math.Max(1, (int)Math.Ceiling(paragraph.Length / (double)perLine));
        return lines;
    }

    public static int Count(string? content, LetterFont font, TextSize size)
    {
        var lines = Lines(content, font, size);
        return lines <= FirstPageLines ? 1 : 1 + (int)Math.Ceiling((lines - FirstPageLines) / (double)OtherPageLines);
    }
}
