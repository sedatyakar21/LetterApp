using MektupApp.Application.Abstractions;
using MektupApp.Application.Payments;
using MektupApp.Domain.Common;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Letters;

/// <summary>
/// Müşterinin mektup use case'leri. Bu servis iş kuralı içermez; aggregate'i yükler,
/// domain metodunu çağırır ve kaydeder (orchestration).
/// </summary>
public sealed class LetterService(
    ILetterRepository letters,
    MektupApp.Domain.Postcards.IPostcardRepository postcards,
    MektupApp.Domain.Scents.IScentRepository scents,
    CheckoutCalculator checkout,
    IFileStorage fileStorage,
    IUnitOfWork unitOfWork,
    ILetterColorRepository colors,
    MektupApp.Domain.Customers.ICustomerRepository customers,
    IPricingSettingsRepository pricing,
    MektupApp.Domain.Prisons.IPrisonRepository prisons,
    MektupApp.Domain.Radio.IRadioStationRepository radios)
{
    private static readonly HashSet<string> AllowedPhotoExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    /// <summary>Telefonun tam çözünürlüklü fotoğrafı (12–24 MP, yüksek kalite JPEG) sığsın diye 15 MB.</summary>
    public const long MaxPhotoBytes = 15 * 1024 * 1024;
    /// <summary>Fotoğraf yükleme isteğinin üst sınırı (dosya + form alanları).</summary>
    public const long MaxPhotoRequestBytes = MaxPhotoBytes + 1024 * 1024;
    public const long MaxDocumentBytes = 10 * 1024 * 1024;
    public static readonly IReadOnlyList<string> AllowedDocumentExtensions = [".pdf", ".jpg", ".jpeg", ".png"];
    /// <summary>Alıcısı henüz girilmemiş taslağın listede görünen adı.</summary>
    public const string NoRecipientYet = "Alıcı henüz girilmedi";

    public async Task<IReadOnlyList<LetterSummaryDto>> ListMineAsync(Guid customerId, CancellationToken ct = default)
    {
        var list = await letters.ListByCustomerAsync(customerId, ct);
        return list.Select(l => new LetterSummaryDto(
                l.Id, l.Recipient.FullName.Length > 0 ? l.Recipient.FullName : NoRecipientYet, l.Recipient.Type, l.Status,
                l.Content.Length > 120 ? l.Content[..120] + "…" : l.Content,
                l.UpdatedAt, l.TrackingCode, l.CanDelete))
            .ToList();
    }

    /// <summary>
    /// Müşterinin bu türdeki (cezaevi / asker) en son mektubunun alıcı ve gönderen bilgileri; yoksa null.
    /// Aynı kişiye düzenli yazanlar her seferinde adresi tekrar girmesin diye yeni mektup formunu doldurur.
    /// </summary>
    public async Task<LetterPrefillDto?> GetPrefillAsync(Guid customerId, RecipientType type, CancellationToken ct = default)
    {
        if (type == RecipientType.Standard) return null;
        var last = (await letters.ListByCustomerAsync(customerId, ct))
            .Where(l => !l.IsDeleted && l.Recipient.Type == type && l.HasCompleteContacts)
            .OrderByDescending(l => l.CreatedAt)
            .FirstOrDefault();
        if (last is null) return null;
        var r = last.Recipient;
        return new LetterPrefillDto(type, r.FullName, r.Detail, r.FatherName, r.Ward, AddressDto.From(r.Address),
            last.SenderName, AddressDto.From(last.SenderAddress));
    }

    public async Task<LetterDetailsDto> GetAsync(Guid letterId, Guid customerId, CancellationToken ct = default) =>
        LetterDetailsDto.From(await LoadOwnedAsync(letterId, customerId, ct));

    public async Task<Guid> SaveDraftAsync(SaveLetterCommand cmd, CancellationToken ct = default)
    {
        // Taslak, alıcı / gönderen bilgileri eksikken de kaydedilebilir (ör. mektup yazılır yazılmaz);
        // eksiksiz olmaları ödemeye geçerken (Letter.EnsureReadyForCheckout) aranır.
        var recipient = Recipient.Draft(cmd.RecipientName, cmd.RecipientType, cmd.RecipientDetail, cmd.RecipientAddress.ToDraftDomain(),
            cmd.RecipientFatherName, cmd.RecipientWard);
        var senderAddress = cmd.SenderAddress.ToDraftDomain();

        Letter letter;
        if (cmd.LetterId is { } id)
        {
            letter = await LoadOwnedAsync(id, cmd.CustomerId, ct);
            letter.UpdateEnvelope(cmd.SenderName, senderAddress, recipient);
        }
        else
        {
            letter = Letter.CreateDraft(cmd.CustomerId, cmd.SenderName, senderAddress, recipient);
            letter.AssignOrderNo(await NewOrderNoAsync(cmd.CustomerId, ct));
            letters.Add(letter);
        }

        // Web editörü biçimli metni gönderir; mobil düz metin (metin aynıysa biçim korunur).
        if (cmd.ContentFormatted is not null) letter.WriteFormattedContent(cmd.ContentFormatted);
        else letter.WriteContent(cmd.Content);
        // Kağıt / zarf rengi yönetimdeki listeden olmalı (mektupta zaten seçili, sonradan silinmiş renk korunur).
        var catalog = LetterColorService.Catalog(await colors.ListAllAsync(ct));
        var paper = LetterColorService.Resolve(catalog, LetterColorKind.Paper, cmd.Paper, letter.Style.Paper);
        var envelope = LetterColorService.Resolve(catalog, LetterColorKind.Envelope, cmd.Envelope, letter.Style.Envelope);
        letter.ChangeStyle(new LetterStyle(paper, envelope, cmd.Font, cmd.Ink, cmd.Size));
        letter.ChooseScent(await ResolveScentAsync(letter.Scent, cmd.ScentId, ct));
        letter.SetPostcards(await ResolvePostcardsAsync(letter.Postcards, cmd.PostcardIds, ct));
        if (cmd.DateOnEnvelope is { } dateOnEnvelope) letter.ShowDateOnEnvelope(dateOnEnvelope);
        // Takvim yönetimde kapatıldıysa seçim kaldırılır (müşteri artık göremediği bir ekstra için ücretlenmesin).
        if (cmd.WithCalendar is { } withCalendar)
            letter.AddCalendar(withCalendar && (await pricing.GetAsync(ct))?.Prices.CalendarEnabled == true);
        else if (letter.WithCalendar && (await pricing.GetAsync(ct))?.Prices.CalendarEnabled != true)
            letter.AddCalendar(false);
        await ApplySongRequestAsync(letter, cmd.SongRequest, ct);

        await unitOfWork.SaveChangesAsync(ct);
        return letter.Id;
    }

    /// <summary>
    /// İstek parça: özellik açık, radyo açık ve yayın saati radyonun yaklaşan saatlerinden biri olmalı. Aynı radyo ve saat
    /// yeniden gönderilirse (ör. taslak tekrar kaydedilirken) saat geçmiş olsa bile seçim korunur; ödemeye geçerken
    /// <see cref="EnsureSongRequestStillValid"/> yeniden bakar. Özellik yönetimde kapatıldıysa istek kaldırılır.
    /// </summary>
    private async Task ApplySongRequestAsync(Letter letter, SongRequestInput? input, CancellationToken ct)
    {
        var enabled = (await pricing.GetAsync(ct))?.Prices.SongRequestEnabled == true;
        if (input is null)
        {
            if (letter.SongRequest is not null && !enabled) letter.SetSongRequest(null);
            return;
        }
        if (!input.Enabled || !enabled)
        {
            if (letter.SongRequest is not null) letter.SetSongRequest(null);
            return;
        }
        if (input.RadioId is not { } radioId || radioId == Guid.Empty)
            throw new AppException("İstek parça için radyo seçin.");
        if (input.AirAtUtc is not { } airAt)
            throw new AppException("İstek parça için yayın saatini seçin.");
        if (string.IsNullOrWhiteSpace(input.Song))
            throw new AppException("İstek parça için şarkı adını yazın.");
        if (input.TermsAccepted == false)
            throw new AppException("İstek parça eklemek için uyarı metnini onaylayın.");

        var radio = await radios.GetAsync(radioId, ct);
        if (radio is not { IsActive: true })
            throw new AppException("Seçtiğiniz radyo artık istek almıyor. Lütfen başka bir radyo seçin.");
        airAt = DateTime.SpecifyKind(airAt, DateTimeKind.Utc);
        var current = letter.SongRequest;
        var keepSlot = current is not null && current.SameSlot(radioId, airAt);
        var slot = keepSlot ? null : radio.FindSelectableAirTime(airAt, DateTime.UtcNow);
        if (!keepSlot && slot is null)
            throw new AppException("Seçtiğiniz yayın saati artık seçilemiyor. Lütfen listeden yeni bir saat seçin.");

        var request = new LetterSongRequest(radio.Id, radio.Name, input.Song, input.Artist, input.Message, airAt,
            keepSlot ? current!.ForwardAt : radio.ForwardAtFor(airAt), keepSlot ? current!.ProgramName : slot!.Program);
        if (request != current) letter.SetSongRequest(request);
    }

    /// <summary>
    /// Ödemeye geçerken: istek parçanın iletim anı geçmişse (taslak uzun süre bekledi) müşteri yeni saat seçmeli.
    /// </summary>
    public static void EnsureSongRequestStillValid(Letter letter, DateTime nowUtc)
    {
        if (letter.SongRequest is { } r && r.ForwardAt < nowUtc)
            throw new AppException($"İstek parça için seçtiğiniz yayın saati ({TurkeyTime.FromUtc(r.AirAt):dd.MM.yyyy HH:mm}) için süre doldu. " +
                "Lütfen Ekstralar adımından yeni bir yayın saati seçin.");
    }

    /// <summary>Müşterinin ad soyad baş harfleri + 6 rastgele rakam; kullanılmış bir numara denk gelirse yenisi çekilir.</summary>
    private async Task<string> NewOrderNoAsync(Guid customerId, CancellationToken ct)
    {
        var name = (await customers.GetAsync(customerId, ct))?.FullName;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var no = OrderNumber.Generate(name);
            if (!await letters.OrderNoExistsAsync(no, ct)) return no;
        }
        throw new AppException("Sipariş numarası oluşturulamadı. Lütfen tekrar deneyin.");
    }

    /// <summary>Seçilen koku aktif olmalı; mektupta zaten seçili koku sonradan pasife alındıysa seçim korunur.</summary>
    private async Task<LetterScent?> ResolveScentAsync(LetterScent? current, Guid? scentId, CancellationToken ct)
    {
        if (scentId is not { } id || id == Guid.Empty) return null;
        if (current?.ScentId == id) return current;
        var scent = await scents.GetAsync(id, ct);
        if (scent is not { IsActive: true })
            throw new AppException("Seçtiğiniz koku artık mevcut değil. Lütfen başka bir koku seçin.");
        return LetterScent.From(scent);
    }

    /// <summary>
    /// Seçilen kartpostallar katalogda olmalı ve aktif olmalı. Mektupta zaten seçili olan bir kartpostal sonradan pasife
    /// alındıysa müşteri mektubu düzenlerken o seçim kaybolmaz (anlık kopya korunur). Tekrarlanan seçim bir kez sayılır.
    /// </summary>
    private async Task<IReadOnlyList<Postcard>> ResolvePostcardsAsync(IReadOnlyList<Postcard> current, IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        var result = new List<Postcard>();
        foreach (var id in (ids ?? []).Where(i => i != Guid.Empty).Distinct())
        {
            if (current.FirstOrDefault(p => p.DesignId == id) is { } kept)
            {
                result.Add(kept);
                continue;
            }
            var design = await postcards.GetAsync(id, ct);
            if (design is not { IsActive: true })
                throw new AppException("Seçtiğiniz kartpostallardan biri artık mevcut değil. Lütfen seçiminizi kontrol edin.");
            result.Add(Postcard.From(design));
        }
        return result;
    }

    public async Task AddPhotoAsync(Guid letterId, Guid customerId, Stream content, string fileName, long length, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!AllowedPhotoExtensions.Contains(ext))
            throw new AppException("Sadece JPG, PNG veya WEBP fotoğraf yükleyebilirsiniz.");
        if (length is <= 0 or > MaxPhotoBytes)
            throw new AppException($"Fotoğraf boyutu en fazla {MaxPhotoBytes / (1024 * 1024)} MB olabilir.");

        var letter = await LoadOwnedAsync(letterId, customerId, ct);
        if (letter.Photos.Count >= Letter.MaxPhotos)
            throw new DomainException($"Bir mektuba en fazla {Letter.MaxPhotos} fotoğraf eklenebilir.");

        var key = await fileStorage.SaveAsync(content, ext, ct);
        try
        {
            letter.AddPhoto(key, Path.GetFileName(fileName));
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch
        {
            await fileStorage.DeleteAsync(key, ct);
            throw;
        }
    }

    public async Task RemovePhotoAsync(Guid letterId, Guid customerId, Guid photoId, CancellationToken ct = default)
    {
        var letter = await LoadOwnedAsync(letterId, customerId, ct);
        var removed = letter.RemovePhoto(photoId);
        await unitOfWork.SaveChangesAsync(ct);
        await fileStorage.DeleteAsync(removed.StorageKey, ct);
    }

    public async Task<(Stream Stream, string FileName)?> OpenPhotoAsync(Guid letterId, Guid photoId, Guid customerId, bool isAdmin, CancellationToken ct = default)
    {
        var letter = isAdmin
            ? await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.")
            : await LoadOwnedAsync(letterId, customerId, ct);
        var photo = letter.Photos.FirstOrDefault(p => p.Id == photoId);
        if (photo is null) return null;
        var stream = await fileStorage.OpenAsync(photo.StorageKey, ct);
        return stream is null ? null : (stream, photo.OriginalFileName);
    }

    /// <summary>
    /// Basılıp zarfa konacak belge ekler (PDF, JPG, PNG; en fazla 10 MB). Dosyanın içeriği uzantısıyla
    /// uyuşmalıdır (ör. adı .pdf olan bir dosya gerçekten PDF olmalı), aksi hâlde reddedilir.
    /// </summary>
    public async Task AddDocumentAsync(Guid letterId, Guid customerId, Stream content, string fileName, long length, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (!AllowedDocumentExtensions.Contains(ext))
            throw new AppException("Sadece PDF, JPG veya PNG belge yükleyebilirsiniz.");
        if (length is <= 0 or > MaxDocumentBytes)
            throw new AppException("Belge boyutu en fazla 10 MB olabilir.");

        var letter = await LoadOwnedAsync(letterId, customerId, ct);
        if (letter.Documents.Count >= Letter.MaxDocuments)
            throw new DomainException($"Bir mektuba en fazla {Letter.MaxDocuments} belge eklenebilir.");

        // İçerik imzasını kontrol edebilmek için belleğe al (boyut zaten sınırlı).
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length > MaxDocumentBytes)
            throw new AppException("Belge boyutu en fazla 10 MB olabilir.");
        if (!DocumentSignature.Matches(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), ext))
            throw new AppException("Dosya bozuk veya uzantısıyla uyuşmuyor. Lütfen geçerli bir PDF, JPG veya PNG yükleyin.");
        // Ağırlık hesabı için yaprak sayısı: PDF'in sayfa sayısı, görselde 1.
        var pageCount = ext == ".pdf" ? PdfPageCounter.Count(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)) : 1;
        buffer.Position = 0;

        var key = await fileStorage.SaveAsync(buffer, ext, ct);
        try
        {
            letter.AddDocument(key, Path.GetFileName(fileName), pageCount);
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch
        {
            await fileStorage.DeleteAsync(key, ct);
            throw;
        }
    }

    public async Task RemoveDocumentAsync(Guid letterId, Guid customerId, Guid documentId, CancellationToken ct = default)
    {
        var letter = await LoadOwnedAsync(letterId, customerId, ct);
        var removed = letter.RemoveDocument(documentId);
        await unitOfWork.SaveChangesAsync(ct);
        await fileStorage.DeleteAsync(removed.StorageKey, ct);
    }

    public async Task<(Stream Stream, string FileName)?> OpenDocumentAsync(Guid letterId, Guid documentId, Guid customerId, bool isAdmin, CancellationToken ct = default)
    {
        var letter = isAdmin
            ? await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.")
            : await LoadOwnedAsync(letterId, customerId, ct);
        var document = letter.Documents.FirstOrDefault(d => d.Id == documentId);
        if (document is null) return null;
        var stream = await fileStorage.OpenAsync(document.StorageKey, ct);
        return stream is null ? null : (stream, document.OriginalFileName);
    }

    /// <summary>Siparişin faturası: müşteri yalnızca kendi mektubununkini, yönetici hepsini açabilir.</summary>
    public async Task<(Stream Stream, string FileName)?> OpenInvoiceAsync(Guid letterId, Guid invoiceId, Guid customerId, bool isAdmin, CancellationToken ct = default)
    {
        var letter = isAdmin
            ? await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.")
            : await LoadOwnedAsync(letterId, customerId, ct);
        var invoice = letter.Invoices.FirstOrDefault(i => i.Id == invoiceId);
        if (invoice is null) return null;
        var stream = await fileStorage.OpenAsync(invoice.StorageKey, ct);
        return stream is null ? null : (stream, invoice.OriginalFileName);
    }

    public async Task<QuoteDto> GetQuoteAsync(Guid letterId, Guid customerId, PaymentMethod method, bool usePoints,
        CancellationToken ct = default, string? couponCode = null,
        MektupApp.Domain.Campaigns.CheckoutChannel channel = MektupApp.Domain.Campaigns.CheckoutChannel.Web)
    {
        var letter = await LoadOwnedAsync(letterId, customerId, ct);
        letter.EnsureReadyForCheckout();
        EnsureSongRequestStillValid(letter, DateTime.UtcNow);
        return (await checkout.CalculateAsync(letter, method, usePoints, ct, couponCode, channel)).Quote;
    }

    public async Task CancelAsync(Guid letterId, Guid customerId, CancellationToken ct = default)
    {
        var letter = await LoadOwnedAsync(letterId, customerId, ct);
        // Ödemesi alınmış sipariş yalnızca yönetimden iptal edilir (eski mobil sürümler düğmeyi hâlâ gösterebilir).
        if (!letter.CanCustomerCancel)
            throw new AppException("Ödemesi alınmış siparişinizi iptal etmek için lütfen bizimle iletişime geçin.");
        letter.Cancel("Müşteri tarafından iptal edildi.");
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid letterId, Guid customerId, CancellationToken ct = default)
    {
        var letter = await LoadOwnedAsync(letterId, customerId, ct);
        letter.Delete();
        await unitOfWork.SaveChangesAsync(ct);
    }

    public Task ChangeRecipientAddressAsync(Guid letterId, Guid customerId, AddressDto address, CancellationToken ct = default) =>
        ChangeRecipientAddressAsync(letterId, customerId, address, null, ct);

    /// <param name="inmateNote">Cezaevi alıcısının baba adı ve koğuşu (null: değiştirilmez; boş değer siler).</param>
    public async Task ChangeRecipientAddressAsync(Guid letterId, Guid customerId, AddressDto address,
        InmateNoteDto? inmateNote, CancellationToken ct = default)
    {
        var letter = await LoadOwnedAsync(letterId, customerId, ct);
        var newAddress = address.ToDomain();
        // Cezaevi alıcısında listeden başka bir kurum seçildiyse kurum adı da güncellenir (istemci yalnızca adresi gönderir).
        var institution = letter.Recipient.Type == RecipientType.Inmate ? await FindPrisonNameAsync(newAddress, ct) : null;
        letter.ChangeRecipientAddress(newAddress, institution,
            inmateNote is null ? null : (inmateNote.FatherName, inmateNote.Ward));
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Adresi listedeki bir cezaevinin adresiyle birebir aynıysa o cezaevinin adı; değilse null.</summary>
    private async Task<string?> FindPrisonNameAsync(PostalAddress address, CancellationToken ct)
    {
        static string Norm(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
        var line = Norm(address.Line);
        var district = Norm(address.District);
        var matches = (await prisons.ListActiveByCityAsync(address.City, ct))
            .Where(p => Norm(p.AddressLine) == line && Norm(p.District) == district)
            .Select(p => p.Name).Distinct().ToList();
        // Aynı adreste birden çok kurum (ör. kampüs) varsa hangisi olduğu bilinemez; kurum adı değiştirilmez.
        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>
    /// Gönderi takibi yalnızca giriş yapmış üyeye ve yalnızca kendi mektubu için: takip kodları sıralı verildiğinden
    /// herkese açık sorgu, kodların taranıp alıcı / il / durum bilgisinin toplanmasına izin verirdi.
    /// Başka üyenin kodu "bulunamadı" ile aynı sonucu verir (kodun var olup olmadığı da sızmaz).
    /// </summary>
    public async Task<TrackingResultDto?> TrackAsync(Guid customerId, string trackingCode, CancellationToken ct = default)
    {
        string code;
        try { code = TrackingCode.Normalize(trackingCode); }
        catch (DomainException) { return null; }

        var letter = await letters.GetByTrackingCodeAsync(code, ct);
        if (letter is null || letter.IsDeleted || letter.CustomerId != customerId) return null;

        // Alıcının adı baş harfleriyle gösterilir (ekran görüntüsü paylaşılırsa kişisel bilgi görünmesin).
        var initials = CustomerHistory.Initials(letter.Recipient.FullName);

        // Müşteri görünümü: torba işlemleri ve tekrarlanan teslim hareketi gizli, teslim alan baş harfleriyle.
        return new TrackingResultDto(code, initials, letter.Recipient.Address.City, letter.Status,
            CustomerHistory.ForCustomer(letter.History.Where(h => h.Status != LetterStatus.Draft)
                .Select(h => new StatusChangeDto(h.Status, h.Note, h.At))));
    }

    private async Task<Letter> LoadOwnedAsync(Guid letterId, Guid customerId, CancellationToken ct)
    {
        var letter = await letters.GetAsync(letterId, ct);
        if (letter is null || letter.IsDeleted || letter.CustomerId != customerId)
            throw new AppException("Mektup bulunamadı.");
        return letter;
    }
}
