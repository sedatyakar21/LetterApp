using MektupApp.Domain.Common;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;
using MektupApp.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Carriers;

/// <summary>
/// PTT web servisleri adapter'ı (SOAP 1.1).
///  - Gönderi kaydı: PttVeriYukleme[Test] → kabulEkle2   (namespace http://kabul.ptt.gov.tr)
///  - Gönderi takip: GonderiTakipV2[Test] → gonderiSorgu (namespace http://takip.ptt.gov.tr)
/// Eleman adları ve sıraları pttws.ptt.gov.tr üzerindeki WSDL'lerden alınmıştır (Kasım 2026).
/// Servis Axis2 tabanlıdır ve eleman sırasına duyarlıdır: sırayı WSDL'deki gibi koruyun.
/// </summary>
public sealed class PttPostalCarrier(HttpClient http, IOptions<PttOptions> options, ILogger<PttPostalCarrier> logger)
    : IPostalCarrier
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Kabul = "http://kabul.ptt.gov.tr";
    private static readonly XNamespace KabulXsd = "http://kabul.ptt.gov.tr/xsd";
    private static readonly XNamespace Takip = "http://takip.ptt.gov.tr";
    private static readonly XNamespace TakipXsd = "http://takip.ptt.gov.tr/xsd";

    private static readonly TimeZoneInfo Turkey = TurkeyTime.Zone;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly PttOptions _o = options.Value;

    public string Name => "PTT";
    public string EnvironmentLabel => _o.UseTestEnvironment ? "PTT · Test ortamı" : "PTT · Canlı";
    public bool IsSimulation => false;

    // ---------------- Gönderi kaydı ----------------

    public async Task<CarrierShipmentResult> CreateShipmentAsync(CarrierShipmentRequest r, CancellationToken ct = default) =>
        (await CreateShipmentsAsync([r], ct))[0];

    /// <summary>
    /// Tüm gönderiler tek kabulEkle2 isteğinde (aynı dosyaAdi altında, her biri ayrı "dongu") gönderilir.
    /// PTT her satır için ayrı sonuç (donguSonuc) döndürür; satırlar barkodla eşleştirilir.
    /// </summary>
    public async Task<IReadOnlyList<CarrierShipmentResult>> CreateShipmentsAsync(IReadOnlyList<CarrierShipmentRequest> requests,
        CancellationToken ct = default)
    {
        if (requests.Count == 0) return [];
        var service = requests[0].Service;
        if (requests.Any(x => x.Service != service))
            throw new ArgumentException("Tek istekte yalnızca aynı hizmetteki gönderiler gönderilebilir.", nameof(requests));

        // dosyaAdi: PTT'de bu yükleme partisinin adı; kaydı silerken (barkodVeriSil) tekrar gerekir.
        var fileName = $"MEKTUP-{DateTime.UtcNow:yyyyMMddHHmmss}-{requests[0].Reference}";

        var body = new XElement(Kabul + "kabulEkle2",
            new XElement(Kabul + "input",
                requests.Select(ShipmentItem),
                E("dosyaAdi", fileName),
                E("gonderiTip", _o.ShipmentKindFor(service)),
                E("gonderiTur", _o.ShipmentType),
                E("kullanici", _o.Username),
                E("musteriId", _o.CustomerId),
                E("sifre", _o.Password)));

        var response = await SendAsync(_o.UploadUrl, "urn:kabulEkle2", body, ct);
        if (response.Fault is { } fault)
            return requests.Select(_ => new CarrierShipmentResult(false, null, null, fault)).ToList();

        var ret = response.Return!;
        var errorCode = Int(ret, "hataKodu");
        var rows = ret.Elements().Where(e => e.Name.LocalName == "dongu").ToList();
        static bool RowOk(XElement row) => Text(row, "donguSonuc")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true;
        // hataKodu = 1 başarılı. Toplu yüklemede bazı satırlar reddedilince hataKodu da hatalı gelir; o durumda
        // başarılı satırlar (donguSonuc = true) yine kabul edilmiş sayılır.
        var partial = rows.Any(row => !RowOk(row));

        var results = new List<CarrierShipmentResult>(requests.Count);
        for (var i = 0; i < requests.Count; i++)
        {
            var r = requests[i];
            var row = rows.FirstOrDefault(x => Text(x, "barkod") == r.Barcode)
                      ?? (rows.Count == requests.Count && Text(rows[i], "barkod") is null ? rows[i] : null);

            var ok = row is null
                ? errorCode == 1 && rows.Count == 0
                : RowOk(row) && (errorCode == 1 || partial);
            if (!ok)
            {
                var message = (row is null ? null : Text(row, "donguAciklama"))
                              ?? (rows.Count > 0 && row is null && errorCode == 1 ? "PTT yanıtında bu gönderinin sonucu yok." : null)
                              ?? Text(ret, "aciklama") ?? $"hataKodu={errorCode}";
                logger.LogWarning("PTT kabulEkle2 reddetti: {Barcode} {Code} {Message}", r.Barcode, errorCode, message);
                results.Add(new CarrierShipmentResult(false, null, null, message));
                continue;
            }

            var barcode = (row is null ? null : Text(row, "barkod")) ?? r.Barcode;
            logger.LogInformation("PTT gönderi kaydı açıldı: {Barcode} ({File})", barcode, fileName);
            results.Add(new CarrierShipmentResult(true, barcode, fileName, null));
        }
        return results;
    }

    private XElement ShipmentItem(CarrierShipmentRequest r)
    {
        var (senderFirst, senderLast) = SplitName(r.Sender.FullName);

        return new XElement(KabulXsd + "dongu",
            // İl / ilçe alanları PTT'nin listesiyle eşleşmezse de adres doğru okunsun diye satırın sonuna da yazılır.
            E("aAdres", WithDistrictAndCity(r.Recipient)),
            E("agirlik", r.WeightGrams),
            E("aliciAdi", r.Recipient.FullName),
            E("aliciEmail", r.Recipient.Email),
            E("aliciIlAdi", r.Recipient.City),
            E("aliciIlceAdi", r.Recipient.District),
            E("aliciSms", r.Recipient.Phone),
            E("aliciTel", r.Recipient.Phone),
            E("barkodNo", r.Barcode),
            E("boy", 0),
            E("deger_ucreti", 0),
            E("desi", 0),
            E("ekhizmet", _o.ExtraService),
            E("en", 0),
            new XElement(KabulXsd + "gondericibilgi",
                E("gonderici_adi", senderFirst),
                E("gonderici_adresi", WithDistrictAndCity(r.Sender)),
                E("gonderici_email", r.Sender.Email),
                E("gonderici_il_ad", r.Sender.City),
                E("gonderici_ilce_ad", r.Sender.District),
                E("gonderici_posta_kodu", r.Sender.PostalCode),
                E("gonderici_sms", r.Sender.Phone),
                E("gonderici_soyadi", senderLast),
                E("gonderici_telefonu", r.Sender.Phone),
                E("gonderici_ulke_id", "TR")),
            E("musteriReferansNo", r.Reference),
            E("odeme_sart_ucreti", 0),
            E("odemesekli", _o.PaymentMethod),
            E("yukseklik", 0));
    }

    // ---------------- Gönderi kaydını silme ----------------

    public async Task<CarrierCancelResult> CancelShipmentAsync(string barcode, string carrierReference, CancellationToken ct = default)
    {
        var body = new XElement(Kabul + "barkodVeriSil",
            new XElement(Kabul + "inpDelete",
                E("barcode", barcode),
                E("dosyaAdi", carrierReference),
                E("musteriId", _o.CustomerId),
                E("sifre", _o.Password)));

        var response = await SendAsync(_o.UploadUrl, "urn:barkodVeriSil", body, ct);
        if (response.Fault is { } fault)
            return new CarrierCancelResult(false, fault);

        // hataKodu = 1 başarılı (kabulEkle2 ile aynı kural).
        var ret = response.Return!;
        var errorCode = Int(ret, "hataKodu");
        if (errorCode != 1)
        {
            var message = Text(ret, "aciklama") ?? $"hataKodu={errorCode}";
            logger.LogWarning("PTT barkodVeriSil reddetti: {Barcode} {Code} {Message}", barcode, errorCode, message);
            return new CarrierCancelResult(false, message);
        }

        logger.LogInformation("PTT gönderi kaydı silindi: {Barcode} ({File})", barcode, carrierReference);
        return new CarrierCancelResult(true, null);
    }

    // ---------------- Gönderi takip ----------------

    /// <remarks>
    /// gonderiSorgu kullanılır: gonderiSorgu2 bazı gönderilerde son günlerin hareketlerini döndürmüyor (Aralık 2026,
    /// ör. 28.12'deki hareketler gelmedi) ve saat bilgisi (ISAAT) vermiyor. Girdi ve yanıt alanları aynıdır.
    /// </remarks>
    public async Task<CarrierTrackingResult> TrackAsync(string barcode, CancellationToken ct = default)
    {
        var body = new XElement(Takip + "gonderiSorgu",
            new XElement(Takip + "input",
                new XElement(TakipXsd + "barkod", barcode),
                new XElement(TakipXsd + "kullanici", _o.TrackingUsername ?? _o.Username),
                new XElement(TakipXsd + "sifre", _o.TrackingPassword ?? _o.Password)));

        var response = await SendAsync(_o.TrackingUrl, "urn:gonderiSorgu", body, ct);
        if (response.Fault is { } fault)
            return CarrierTrackingResult.NotFound(fault);

        var ret = response.Return!;
        // Gönderi PTT'de kabul edilmeden önce sorgu, işlemi boş bir satır döndürebilir: bu bir hareket değildir
        // (kaydedilirse "-" hareket gibi görünür ve kaydın iptal edilmesini engeller).
        var movements = ret.Elements()
            .Where(e => e.Name.LocalName == "dongu" && !string.IsNullOrWhiteSpace(Text(e, "ISLEM")))
            .Select(d => new
            {
                Order = Int(d, "siraNo") ?? 0,
                Movement = new CarrierMovement(ParseDate(JoinDateTime(Text(d, "ITARIH"), Text(d, "ISAAT"))), Text(d, "ISLEM")!, Text(d, "IMERK"))
            })
            .OrderBy(x => x.Order)
            .Select(x => x.Movement)
            .ToList();
        movements = Chronological(movements);

        if (movements.Count == 0)
            return CarrierTrackingResult.NotFound(Text(ret, "sonucAciklama") ?? $"sonucKodu={Int(ret, "sonucKodu")}");

        // Teslim: "teslim alan" doluysa veya son işlem "TESLİM EDİLDİ" ise.
        var receivedBy = Text(ret, "TESALAN");
        var delivered = !string.IsNullOrWhiteSpace(receivedBy) || IsDeliveredText(movements[^1].Description);
        return new CarrierTrackingResult(true, delivered, receivedBy, movements, null);
    }

    /// <summary>
    /// siraNo'ya göre sıralı hareketleri eskiden yeniye dizer. PTT siraNo'yu en yeni hareketten başlatabildiği için liste
    /// tarihe göre ters gidiyorsa çevrilir; ardından tarihe göre (aynı gün içinde siraNo sırası korunarak) sıralanır.
    /// </summary>
    internal static List<CarrierMovement> Chronological(List<CarrierMovement> bySiraNo)
    {
        var dated = bySiraNo.Where(m => m.At is not null).ToList();
        var list = dated.Count >= 2 && dated[0].At > dated[^1].At ? Enumerable.Reverse(bySiraNo).ToList() : bySiraNo;
        return list.All(m => m.At is not null) ? list.OrderBy(m => m.At).ToList() : list; // OrderBy kararlıdır
    }

    // ---------------- SOAP altyapısı ----------------

    private sealed record SoapResponse(XElement? Return, string? Fault);

    private async Task<SoapResponse> SendAsync(string url, string action, XElement body, CancellationToken ct)
    {
        var envelope = new XDocument(new XElement(Soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soapenv", Soap),
            new XElement(Soap + "Header"),
            new XElement(Soap + "Body", body)));

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml")
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("text/xml") { CharSet = "utf-8" };
        request.Headers.Add("SOAPAction", action);

        using var response = await http.SendAsync(request, ct);
        var xml = await response.Content.ReadAsStringAsync(ct);

        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (System.Xml.XmlException)
        {
            // Şifre içerebilecek isteği değil, sadece yanıtın başını logla.
            logger.LogError("PTT {Action} geçersiz yanıt ({Status}): {Body}", action, (int)response.StatusCode, Truncate(xml));
            return new SoapResponse(null, $"PTT servisi geçersiz yanıt döndü (HTTP {(int)response.StatusCode}).");
        }

        var faultEl = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Fault");
        if (faultEl is not null)
        {
            var reason = faultEl.Descendants().FirstOrDefault(e => e.Name.LocalName is "faultstring" or "Text")?.Value;
            logger.LogWarning("PTT {Action} SOAP hatası: {Reason}", action, reason);
            return new SoapResponse(null, reason ?? "PTT servisi hata döndü.");
        }

        var ret = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "return");
        return ret is null
            ? new SoapResponse(null, $"PTT yanıtında sonuç bulunamadı (HTTP {(int)response.StatusCode}).")
            : new SoapResponse(ret, null);
    }

    /// <summary>Gönderi kaydı alanı (http://kabul.ptt.gov.tr/xsd). Boş değerler gönderilmez.</summary>
    private static XElement? E(string name, object? value) => value switch
    {
        null => null,
        string s when string.IsNullOrWhiteSpace(s) => null,
        IFormattable f => new XElement(KabulXsd + name, f.ToString(null, CultureInfo.InvariantCulture)),
        _ => new XElement(KabulXsd + name, value.ToString())
    };

    private static string? Text(XElement parent, string localName)
    {
        var v = parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value?.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }

    private static int? Int(XElement parent, string localName) =>
        int.TryParse(Text(parent, localName), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : null;

    private static readonly string[] DateFormats =
    [
        "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "dd.MM.yyyy HH:mm:ss", "dd.MM.yyyy HH:mm",
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyyMMddHHmmss", "yyyyMMdd", "dd/MM/yyyy", "dd.MM.yyyy"
    ];

    /// <summary>ITARIH yalnızca gün içeriyorsa ve ISAAT geldiyse ikisi birleştirilir.</summary>
    internal static string? JoinDateTime(string? date, string? time) =>
        date is null || string.IsNullOrWhiteSpace(time) || date.Contains(':') ? date : $"{date.Trim()} {time.Trim()}";

    /// <summary>PTT tarihleri Türkiye saatiyle gelir; UTC'ye çevrilir.</summary>
    internal static DateTime? ParseDate(string? value)
    {
        if (value is null) return null;
        if (!DateTime.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) &&
            !DateTime.TryParse(value, Tr, DateTimeStyles.None, out local))
            return null;
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Turkey);
    }

    internal static bool IsDeliveredText(string text)
    {
        var t = text.ToUpper(Tr).Replace('İ', 'I');
        return t.Contains("TESLIM EDILDI") && !t.Contains("EDILEMEDI");
    }

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Adres satırı + " İlçe/İl" (satır zaten bununla bitiyorsa tekrar eklenmez).</summary>
    internal static string WithDistrictAndCity(CarrierParty p)
    {
        var line = p.AddressLine.Trim();
        var place = string.Join("/", new[] { p.District, p.City }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
        if (place.Length == 0 || line.EndsWith(place, ignoreCase: true, Turkish)) return line;
        return line.Length == 0 ? place : $"{line} {place}";
    }

    private static (string First, string Last) SplitName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 1 ? (fullName, "-") : (string.Join(' ', parts[..^1]), parts[^1]);
    }

    private static string Truncate(string s) => s.Length <= 500 ? s : s[..500] + "…";
}
