using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Letters;

public sealed record CarrierSyncResult(bool NewMovement, bool Delivered, string? Error);

public sealed record CarrierSyncSummary(int Checked, int Updated, int Delivered, int Failed);

public sealed record BulkShipResult(int Shipped, IReadOnlyList<string> Errors);

public sealed record CarrierSettingsDto(bool IntegrationEnabled, DateTime? UpdatedAt, string? UpdatedBy);

/// <summary>
/// Taşıyıcı (PTT) entegrasyonu use case'leri: gönderi kaydı açıp barkod almak ve
/// kargodaki mektupların hareketlerini taşıyıcıdan çekmek.
/// </summary>
public sealed class CarrierShippingService(
    ILetterRepository letters,
    ICustomerRepository customers,
    IPostalCarrier carrier,
    IBarcodeAllocator barcodes,
    WeightService weights,
    ICarrierSettingsRepository settings,
    IUnitOfWork unitOfWork)
{
    public string CarrierName => carrier.Name;
    public string EnvironmentLabel => carrier.EnvironmentLabel;
    public bool IsSimulation => carrier.IsSimulation;

    /// <summary>Yönetimdeki "entegrasyon açık / kapalı" ayarı (kayıt yoksa açık).</summary>
    public async Task<bool> IsIntegrationEnabledAsync(CancellationToken ct = default) =>
        (await settings.GetAsync(ct))?.IntegrationEnabled ?? true;

    public async Task<CarrierSettingsDto> GetSettingsAsync(CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct);
        return new CarrierSettingsDto(s?.IntegrationEnabled ?? true, s?.UpdatedAt, s?.UpdatedBy);
    }

    public async Task SetIntegrationEnabledAsync(bool enabled, string updatedBy, CancellationToken ct = default)
    {
        var s = await settings.GetAsync(ct);
        if (s is null)
        {
            s = CarrierSettings.CreateDefault();
            settings.Add(s);
        }
        s.SetIntegrationEnabled(enabled, updatedBy);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task EnsureEnabledAsync(CancellationToken ct)
    {
        if (!await IsIntegrationEnabledAsync(ct))
            throw new AppException($"{carrier.Name} entegrasyonu kapalı. Takip numarasını ve hareketleri Kargo Takibi ekranından elle girin.");
    }

    /// <summary>
    /// Basımdaki mektup için taşıyıcıda gönderi kaydı açar ve seçilen hizmetin (taahhütlü / APS) aralığından
    /// barkod alır. Takip numarası zarfa basılır; mektup "Basımda" kalır, taşıyıcıya teslim edilince
    /// <see cref="HandOverAsync"/> ile postaya verilir.
    /// </summary>
    public async Task<string> RegisterAsync(Guid letterId, PostalService service = PostalService.Registered, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(service)) throw new AppException("Geçersiz gönderi türü.");
        await EnsureEnabledAsync(ct);
        var letter = await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.");
        if (letter.Status != LetterStatus.InProduction)
            throw new DomainException("Takip numarası yalnızca basımdaki mektuplar için alınabilir.");
        if (letter.TrackingCode is not null)
            throw new DomainException($"#{letter.OrderNo} siparişinin takip numarası zaten var ({letter.TrackingCode}).");

        var sender = await customers.GetAsync(letter.CustomerId, ct);
        var barcode = await barcodes.NextAsync(service, ct);

        var weightGrams = LetterWeightPolicy.Estimate(letter, await weights.GetCurrentAsync(ct)).RoundedGrams;
        var result = await carrier.CreateShipmentAsync(BuildRequest(letter, sender, barcode, weightGrams, service), ct);
        if (!result.Succeeded)
            throw new AppException($"{carrier.Name} gönderi kaydı açılamadı: {result.Error ?? "bilinmeyen hata"}");

        letter.RegisterCarrierShipment(result.Barcode ?? barcode, carrier.Name, result.CarrierReference);
        await unitOfWork.SaveChangesAsync(ct);
        return letter.TrackingCode!;
    }

    /// <summary>
    /// Takip numarası alınmış mektup taşıyıcıya teslim edildi: durum "Kargoda" olur (müşteriye bildirim gider).
    /// Taşıyıcı çağrılmaz; entegrasyon kapalıyken de yapılabilir.
    /// </summary>
    public async Task<string> HandOverAsync(Guid letterId, CancellationToken ct = default)
    {
        var letter = await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.");
        letter.ShipRegistered();
        await unitOfWork.SaveChangesAsync(ct);
        return letter.TrackingCode!;
    }

    /// <summary>Seçilen mektupları sırayla postaya verir (takip numarası alınmış olanlar); biri hata verirse diğerleri devam eder.</summary>
    public async Task<BulkShipResult> HandOverManyAsync(IEnumerable<Guid> letterIds, CancellationToken ct = default)
    {
        var shipped = 0;
        var errors = new List<string>();
        foreach (var id in letterIds.Distinct())
        {
            try
            {
                await HandOverAsync(id, ct);
                shipped++;
            }
            catch (Exception ex) when (ex is DomainException or AppException)
            {
                var no = (await letters.GetAsync(id, ct))?.OrderNo;
                errors.Add(no is null ? ex.Message : $"#{no}: {ex.Message}");
            }
        }
        return new BulkShipResult(shipped, errors);
    }

    /// <summary>
    /// Taşıyıcıdaki gönderi kaydını siler; takip numarası kaldırılır ve mektup "Basımda" kalır / "Basımda"ya döner
    /// (yeniden takip numarası alınabilir).
    /// Taşıyıcı silmeyi reddederse mektup değişmez. Kullanılan barkod numarası tekrar verilmez.
    /// </summary>
    /// <returns>İptal edilen takip kodu.</returns>
    public async Task<string> CancelShipmentAsync(Guid letterId, CancellationToken ct = default)
    {
        await EnsureEnabledAsync(ct);
        var letter = await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.");
        if (!letter.CanCancelCarrierShipment)
        {
            letter.CancelCarrierShipment(); // nedenini açıklayan DomainException fırlatır
        }
        if (letter.Carrier != carrier.Name)
            throw new AppException($"Bu gönderi {letter.Carrier} ile kaydedilmiş; {carrier.Name} üzerinden iptal edilemez.");

        var code = letter.TrackingCode!;
        var result = await carrier.CancelShipmentAsync(code, letter.CarrierReference!, ct);
        if (!result.Succeeded)
            throw new AppException($"{carrier.Name} kaydı iptal edilemedi: {result.Error ?? "bilinmeyen hata"}");

        letter.CancelCarrierShipment();
        await unitOfWork.SaveChangesAsync(ct);
        return code;
    }

    /// <summary>
    /// Seçilen mektuplar için takip numarası alır: uygun olanların hepsi taşıyıcıya tek istekte gönderilir
    /// (PTT: tek kabulEkle2). Uygun olmayan ya da taşıyıcının reddettiği mektuplar hata listesine yazılır, diğerleri kaydedilir.
    /// </summary>
    public async Task<BulkShipResult> RegisterManyAsync(IEnumerable<Guid> letterIds, PostalService service = PostalService.Registered,
        CancellationToken ct = default)
    {
        if (!Enum.IsDefined(service)) throw new AppException("Geçersiz gönderi türü.");
        await EnsureEnabledAsync(ct);
        var errors = new List<string>();
        var ready = new List<Letter>();
        foreach (var id in letterIds.Distinct())
        {
            var letter = await letters.GetAsync(id, ct);
            if (letter is null) errors.Add("Mektup bulunamadı.");
            else if (letter.Status != LetterStatus.InProduction)
                errors.Add($"#{letter.OrderNo}: Takip numarası yalnızca basımdaki mektuplar için alınabilir.");
            else if (letter.TrackingCode is not null)
                errors.Add($"#{letter.OrderNo} siparişinin takip numarası zaten var ({letter.TrackingCode}).");
            else ready.Add(letter);
        }
        if (ready.Count == 0) return new BulkShipResult(0, errors);

        var weightConfig = await weights.GetCurrentAsync(ct);
        var requests = new List<CarrierShipmentRequest>(ready.Count);
        foreach (var letter in ready)
        {
            var sender = await customers.GetAsync(letter.CustomerId, ct);
            var barcode = await barcodes.NextAsync(service, ct);
            var weightGrams = LetterWeightPolicy.Estimate(letter, weightConfig).RoundedGrams;
            requests.Add(BuildRequest(letter, sender, barcode, weightGrams, service));
        }

        var results = await carrier.CreateShipmentsAsync(requests, ct);
        var shipped = 0;
        for (var i = 0; i < ready.Count; i++)
        {
            var letter = ready[i];
            var result = i < results.Count ? results[i] : new CarrierShipmentResult(false, null, null, "yanıt yok");
            if (!result.Succeeded)
            {
                errors.Add($"#{letter.OrderNo}: {carrier.Name} gönderi kaydı açılamadı: {result.Error ?? "bilinmeyen hata"}");
                continue;
            }
            letter.RegisterCarrierShipment(result.Barcode ?? requests[i].Barcode, carrier.Name, result.CarrierReference);
            shipped++;
        }
        await unitOfWork.SaveChangesAsync(ct);
        return new BulkShipResult(shipped, errors);
    }

    /// <summary>Tek bir mektubun hareketlerini taşıyıcıdan çeker; teslim edildiyse mektubu kapatır.</summary>
    public async Task<CarrierSyncResult> SyncAsync(Guid letterId, CancellationToken ct = default)
    {
        await EnsureEnabledAsync(ct);
        var letter = await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.");
        if (letter.Status != LetterStatus.Shipped || letter.TrackingCode is null)
            throw new DomainException("Sadece kargodaki mektuplar sorgulanabilir.");

        var result = await SyncLetterAsync(letter, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>
    /// Arka plan görevi için: en uzun süredir sorgulanmamış kargodaki mektupları taşıyıcıdan günceller.
    /// </summary>
    public async Task<CarrierSyncSummary> SyncShippedAsync(int maxCount, TimeSpan minInterval, CancellationToken ct = default)
    {
        // Entegrasyon kapalıyken taşıyıcı hiç sorgulanmaz.
        if (!await IsIntegrationEnabledAsync(ct)) return new CarrierSyncSummary(0, 0, 0, 0);
        var due = await letters.ListForCarrierSyncAsync(carrier.Name, DateTime.UtcNow - minInterval, maxCount, ct);
        int updated = 0, delivered = 0, failed = 0;

        foreach (var letter in due)
        {
            var r = await SyncLetterAsync(letter, ct);
            if (r.Error is not null) failed++;
            if (r.NewMovement) updated++;
            if (r.Delivered) delivered++;
            // Her mektup ayrı kaydedilir: biri hata verse de diğerlerinin ilerlemesi kaybolmaz.
            await unitOfWork.SaveChangesAsync(ct);
        }
        return new CarrierSyncSummary(due.Count, updated, delivered, failed);
    }

    private async Task<CarrierSyncResult> SyncLetterAsync(Letter letter, CancellationToken ct)
    {
        CarrierTrackingResult tracking;
        try
        {
            tracking = await carrier.TrackAsync(letter.TrackingCode!, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            letter.MarkCarrierChecked();
            return new CarrierSyncResult(false, false, $"{carrier.Name} servisine ulaşılamadı: {ex.Message}");
        }

        if (!tracking.Found || tracking.Latest is null)
        {
            letter.MarkCarrierChecked();
            return new CarrierSyncResult(false, false, tracking.Error);
        }

        // Son kontrolden bu yana gelen tüm hareketleri sırayla kaydet (sadece sonuncuyu değil),
        // böylece takip sayfasında ara adımlar da görünür.
        var isNew = false;
        var prefix = $"{letter.Carrier ?? "Posta"}: ";
        var recorded = letter.History
            .Where(h => h.Status == LetterStatus.Shipped && h.Note.StartsWith(prefix, StringComparison.Ordinal))
            .Select(h => (h.Note[prefix.Length..], h.At))
            .ToList();
        var fresh = NewMovements(tracking.Movements, letter.CarrierLastMovementAt, recorded);
        if (fresh.Count == 0) letter.MarkCarrierChecked();
        foreach (var m in fresh)
            isNew |= letter.RecordCarrierUpdate(MovementText(m), m.At);

        if (tracking.Delivered)
        {
            letter.MarkDelivered(tracking.DeliveredTo is null
                ? $"{carrier.Name}: Teslim edildi."
                : $"{carrier.Name}: Teslim edildi (teslim alan: {tracking.DeliveredTo}).");
            return new CarrierSyncResult(isNew, true, null);
        }
        return new CarrierSyncResult(isNew, false, null);
    }

    private static string MovementText(CarrierMovement m) => m.Location is null ? m.Description : $"{m.Description} ({m.Location})";

    /// <summary>
    /// Taşıyıcının (eskiden yeniye sıralı) hareket listesinden henüz geçmişe yazılmamış olanlar. PTT yalnızca gün gönderdiği
    /// için aynı güne ait hareketlerin zamanı eşittir; bu yüzden listedeki sıraya değil, geçmişte aynı gün aynı metinle
    /// kayıt olup olmadığına bakılır (aynı metin aynı gün iki kez geldiyse iki kayıt aranır). Son kaydedilen hareketin
    /// gününden eski hareketler alınmaz (son hareket geriye gitmesin).
    /// </summary>
    /// <param name="recorded">Geçmişte zaten bulunan taşıyıcı hareketleri (metin, geçmişteki zaman).</param>
    public static IReadOnlyList<CarrierMovement> NewMovements(IReadOnlyList<CarrierMovement> movements, DateTime? lastAt,
        IReadOnlyList<(string Text, DateTime At)> recorded)
    {
        var lastDay = lastAt is { } l ? TurkeyTime.FromUtc(l).Date : (DateTime?)null;
        var remaining = recorded.ToList();
        var fresh = new List<CarrierMovement>();
        foreach (var m in movements)
        {
            var day = m.At is { } at ? TurkeyTime.FromUtc(at).Date : (DateTime?)null;
            if (day < lastDay) continue;
            var text = MovementText(m);
            var i = remaining.FindIndex(r => r.Text == text && (day is null || TurkeyTime.FromUtc(r.At).Date == day));
            if (i >= 0) { remaining.RemoveAt(i); continue; }
            fresh.Add(m);
        }
        return fresh;
    }

    /// <param name="weightGrams">Yönetim panelindeki birim ağırlıklardan hesaplanan, zarfa da basılan tahmini ağırlık.</param>
    private static CarrierShipmentRequest BuildRequest(Letter letter, Customer? sender, string barcode, int weightGrams,
        PostalService service)
    {
        var r = letter.Recipient;
        // Asker birliği / cezaevi kurumu, baba adı ve koğuş adresin başına eklenir; zarfın üzerinde de böyle basılır.
        var recipientLine = string.Join(" - ", new[] { r.Detail, r.Note, r.Address.Line }.Where(s => !string.IsNullOrWhiteSpace(s)));

        return new CarrierShipmentRequest(
            letter.Id,
            barcode,
            Reference: letter.Id.ToString("N")[..12].ToUpperInvariant(),
            Recipient: new CarrierParty(r.FullName, recipientLine, r.Address.District, r.Address.City, r.Address.PostalCode),
            Sender: new CarrierParty(letter.SenderName, letter.SenderAddress.Line, letter.SenderAddress.District,
                letter.SenderAddress.City, letter.SenderAddress.PostalCode, sender?.Phone.Value, sender?.Email.Value),
            WeightGrams: weightGrams,
            Service: service);
    }
}
