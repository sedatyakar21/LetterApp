namespace MektupApp.Application.Abstractions;

// Posta / kargo taşıyıcısı portu. Uygulaması Infrastructure katmanında:
// PttPostalCarrier (gerçek PTT web servisleri) ve SimulatedPostalCarrier (geliştirme).

public sealed record CarrierParty(
    string FullName,
    string AddressLine,
    string District,
    string City,
    string PostalCode,
    string? Phone = null,
    string? Email = null);

/// <summary>Posta hizmeti: her birinin PTT'de ayrı barkod aralığı ve gönderi tipi vardır.</summary>
public enum PostalService
{
    /// <summary>Taahhütlü mektup (PTT gonderiTip: TAAHHUT).</summary>
    Registered = 0,
    /// <summary>APS (PTT gonderiTip: NORMAL).</summary>
    Aps = 1
}

/// <param name="Reference">Bizim taraftaki referans (taşıyıcı raporlarında görünür).</param>
public sealed record CarrierShipmentRequest(
    Guid LetterId,
    string Barcode,
    string Reference,
    CarrierParty Recipient,
    CarrierParty Sender,
    int WeightGrams,
    PostalService Service = PostalService.Registered);

/// <param name="CarrierReference">Taşıyıcının kayıt referansı (PTT'de "dosyaAdi"; silme işleminde gerekir).</param>
public sealed record CarrierShipmentResult(bool Succeeded, string? Barcode, string? CarrierReference, string? Error);

public sealed record CarrierMovement(DateTime? At, string Description, string? Location);

public sealed record CarrierTrackingResult(
    bool Found,
    bool Delivered,
    string? DeliveredTo,
    IReadOnlyList<CarrierMovement> Movements,
    string? Error)
{
    public CarrierMovement? Latest => Movements.Count == 0 ? null : Movements[^1];

    public static CarrierTrackingResult NotFound(string? error = null) => new(false, false, null, [], error);
}

public interface IPostalCarrier
{
    /// <summary>Kısa ad (ör. "PTT"); mektup geçmişinde görünür.</summary>
    string Name { get; }

    /// <summary>Ekranda gösterilecek ortam bilgisi (ör. "PTT · Test ortamı", "Simülasyon").</summary>
    string EnvironmentLabel { get; }

    bool IsSimulation { get; }

    Task<CarrierShipmentResult> CreateShipmentAsync(CarrierShipmentRequest request, CancellationToken ct = default);

    /// <summary>
    /// Birden fazla gönderi kaydını tek seferde açar (PTT: tek kabulEkle2 isteğinde birden çok "dongu").
    /// Hepsi aynı hizmette olmalıdır. Sonuçlar isteklerle aynı sırada döner; her satır ayrı başarılı / başarısız olabilir.
    /// Varsayılan uygulama istekleri tek tek gönderir.
    /// </summary>
    async Task<IReadOnlyList<CarrierShipmentResult>> CreateShipmentsAsync(IReadOnlyList<CarrierShipmentRequest> requests,
        CancellationToken ct = default)
    {
        var results = new List<CarrierShipmentResult>(requests.Count);
        foreach (var r in requests) results.Add(await CreateShipmentAsync(r, ct));
        return results;
    }

    Task<CarrierTrackingResult> TrackAsync(string barcode, CancellationToken ct = default);

    /// <summary>
    /// Açılmış gönderi kaydını taşıyıcıdan siler (PTT: barkodVeriSil). Gönderi şubede kabul edildiyse
    /// taşıyıcı reddeder; o durumda iptal şubeden yapılır.
    /// </summary>
    /// <param name="carrierReference">Kayıt açılırken dönen referans (PTT'de "dosyaAdi").</param>
    Task<CarrierCancelResult> CancelShipmentAsync(string barcode, string carrierReference, CancellationToken ct = default);
}

public sealed record CarrierCancelResult(bool Succeeded, string? Error);

/// <summary>Taşıyıcının sözleşmeyle verdiği aralıktan (hizmete göre ayrı) sıradaki barkodu üretir.</summary>
public interface IBarcodeAllocator
{
    Task<string> NextAsync(PostalService service, CancellationToken ct = default);
}
