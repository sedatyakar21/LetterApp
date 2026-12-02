using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Payments;

/// <summary>
/// PTT Akıllı Esnaf sanal POS adapter'ı (akilliesnaf.ptt.gov.tr/developer), Ortak Ödeme Sayfası ile:
///  - Adım 1: POST {BaseUrl}/threeDPayment → threeDSessionId; müşteri {BaseUrl}/threeDSecure/{id} sayfasında öder
///    (kart bilgisi bizim sunucumuza hiç gelmez).
///  - Adım 2: PTT sonucu müşterinin tarayıcısıyla CallbackUrl'ye POST eder. Bu form tarayıcıdan geldiği için
///    sonuca güvenilmez; sipariş numarasıyla POST {BaseUrl}/inquiry sorgulanır, kesin sonuç oradan alınır.
///  - İptal / iade: aynı gün tam tutar → void, değilse refund.
/// Tüm isteklerde: Hash = base64(SHA512(ApiPass + ClientId + ApiUser + Rnd + TimeSpan)); TimeSpan Türkiye saatiyle
/// yyyyMMddHHmmss (en fazla 60 dk fark). Tutarlar kuruş (long), para birimi 949.
/// </summary>
public sealed class PttAkilliEsnafPaymentProvider(
    HttpClient http, IOptions<PaymentOptions> options, ILogger<PttAkilliEsnafPaymentProvider> logger) : IPaymentProvider
{
    /// <summary>Müşterinin tarayıcısının PTT ödeme sayfasından döndüğü adres (Web: PaymentNotificationsController).</summary>
    public const string ReturnPath = "/odeme/ptt/donus";

    private const string OidPrefix = "MK20";
    private readonly PttAkilliEsnafOptions _o = options.Value.PttAkilliEsnaf;

    public string Name => "PTT Akıllı Esnaf";
    public string EnvironmentLabel => _o.IsTest ? "PTT Akıllı Esnaf · Test ortamı" : "PTT Akıllı Esnaf · Canlı";
    public bool IsSimulation => false;
    public bool SupportsMobilePayment => false;

    private string BaseUrl => _o.BaseUrl.TrimEnd('/');

    // ---------------- Adım 1: 3D oturumu ----------------

    public async Task<PaymentStartResult> StartAsync(PaymentStartRequest r, CancellationToken ct = default)
    {
        var body = Auth();
        body["callbackUrl"] = CallbackUrl(r.SuccessUrl, r.MerchantOid);
        body["orderId"] = ToOrderId(r.MerchantOid);
        body["amount"] = PayTrPaymentProvider.ToKurus(r.Amount);
        body["currency"] = _o.Currency;
        body["installmentCount"] = _o.InstallmentCount;
        body["description"] = Limit(r.Basket.FirstOrDefault()?.Name ?? "Mektup gönderimi", 256);

        var (json, error) = await PostAsync("threeDPayment", body, ct);
        if (json is null) return new PaymentStartResult(false, null, error);
        using (json)
        {
            var root = json.RootElement;
            if (Int(root, "Code") == 0 && Str(root, "ThreeDSessionId") is { Length: > 0 } sessionId)
                return new PaymentStartResult(true, $"{BaseUrl}/threeDSecure/{Uri.EscapeDataString(sessionId)}", null);

            var message = Str(root, "Message") ?? "PTT ödeme oturumu açılamadı.";
            logger.LogWarning("PTT threeDPayment reddetti: {Oid} kod={Code} {Message}", r.MerchantOid, Int(root, "Code"), message);
            return new PaymentStartResult(false, null, $"{message} (kod {Int(root, "Code")})");
        }
    }

    // ---------------- Adım 2: tarayıcı dönüşü → sorgulama ----------------

    /// <summary>PTT'nin imzalı sunucu bildirimi yoktur; sonuç her zaman sorgulamayla doğrulanır.</summary>
    public PaymentNotification? VerifyNotification(IReadOnlyDictionary<string, string> form) => null;

    public Task<PaymentNotification?> ConfirmReturnAsync(IReadOnlyDictionary<string, string> form, CancellationToken ct = default)
    {
        // Formdaki değerler tarayıcıdan gelir: sadece hangi siparişin sorgulanacağını söyler.
        string? Get(string key) => form.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        var merchantOid = Get("OrderId") is { Length: > 0 } orderId ? FromOrderId(orderId) : Get("oid");
        return string.IsNullOrWhiteSpace(merchantOid) || !merchantOid.All(char.IsAsciiLetterOrDigit)
            ? Task.FromResult<PaymentNotification?>(null)
            : QueryAsync(merchantOid, ct);
    }

    public async Task<PaymentNotification?> QueryAsync(string merchantOid, CancellationToken ct = default)
    {
        var sale = await FindSaleAsync(merchantOid, ct);
        if (sale is null) return null;
        var (success, amountKurus, message, code, _) = sale.Value;
        return new PaymentNotification(merchantOid, success, amountKurus / 100m,
            success ? null : $"{message ?? "Banka işlemi onaylamadı"} (kod {code ?? "-"})", _o.IsTest);
    }

    /// <summary>
    /// Siparişin satış işlemini bulur. null: kayıt yok / sorgu başarısız (sonuç henüz belli değil).
    /// Başarılı satış: BankResponseCode "00" ve TransactionType 1 (satış).
    /// </summary>
    private async Task<(bool Success, long AmountKurus, string? Message, string? Code, int? Date)?> FindSaleAsync(
        string merchantOid, CancellationToken ct)
    {
        var body = Auth();
        body["orderId"] = ToOrderId(merchantOid);
        var (json, _) = await PostAsync("inquiry", body, ct);
        if (json is null) return null;
        using (json)
        {
            var root = json.RootElement;
            if (Int(root, "Code") != 0 || !TryProp(root, "Transactions", out var list) || list.ValueKind != JsonValueKind.Array)
                return null;

            var orderId = ToOrderId(merchantOid);
            var txs = list.EnumerateArray().Where(t => Str(t, "OrderId")?.Trim() == orderId).ToList();
            if (txs.Count == 0) return null;

            var paid = txs.FirstOrDefault(t => Str(t, "BankResponseCode") == "00" && Int(t, "TransactionType") == 1);
            if (paid.ValueKind == JsonValueKind.Object)
                return (true, Long(paid, "Amount") ?? 0, Str(paid, "BankResponseMessage"), "00", Int(paid, "TransactionDate"));

            if (txs.Any(t => Str(t, "BankResponseCode") == "00"))
            {
                // Onaylı ama satış olmayan işlem (ör. ön otorizasyon): otomatik karar verilmez.
                logger.LogWarning("PTT sorgusunda satış dışı onaylı işlem var, elle incelenmeli: {Oid}", merchantOid);
                return null;
            }
            var last = txs.OrderByDescending(t => Str(t, "CreateDate")).First();
            return (false, Long(last, "Amount") ?? 0, Str(last, "BankResponseMessage"), Str(last, "BankResponseCode"), Int(last, "TransactionDate"));
        }
    }

    // ---------------- İptal / iade ----------------

    public async Task<PaymentRefundResult> RefundAsync(string merchantOid, decimal amount, CancellationToken ct = default)
    {
        var kurus = PayTrPaymentProvider.ToKurus(amount);
        var sale = await FindSaleAsync(merchantOid, ct);

        // Gün sonu alınmadan (aynı gün) tam tutar iptal edilir; aksi halde iade.
        var today = int.Parse(TurkeyTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        if (sale is { Success: true } s && s.Date == today && s.AmountKurus == kurus)
        {
            var voided = await CancelAsync("void", merchantOid, null, ct);
            if (voided.Succeeded) return voided;
            logger.LogInformation("PTT iptal (void) olmadı, iade deneniyor: {Oid} {Error}", merchantOid, voided.Error);
        }
        return await CancelAsync("refund", merchantOid, kurus, ct);
    }

    private async Task<PaymentRefundResult> CancelAsync(string method, string merchantOid, long? amountKurus, CancellationToken ct)
    {
        var body = Auth();
        body["orderId"] = ToOrderId(merchantOid);
        if (amountKurus is not null) body["amount"] = amountKurus.Value;

        var (json, error) = await PostAsync(method, body, ct);
        if (json is null) return new PaymentRefundResult(false, error);
        using (json)
        {
            var root = json.RootElement;
            var bankCode = Str(root, "BankResponseCode");
            if (Int(root, "Code") == 0 && (bankCode is null || bankCode == "00"))
            {
                logger.LogInformation("PTT {Method} başarılı: {Oid} {Amount}", method, merchantOid, amountKurus);
                return new PaymentRefundResult(true, null);
            }
            var message = Str(root, "BankResponseMessage") ?? Str(root, "Message") ?? "İşlem reddedildi";
            logger.LogWarning("PTT {Method} reddedildi: {Oid} kod={Code} {Message}", method, merchantOid, Int(root, "Code"), message);
            return new PaymentRefundResult(false, $"{message} (kod {Int(root, "Code")})");
        }
    }

    // ---------------- yardımcılar ----------------

    /// <summary>Her istekte zorunlu alanlar; hash her istekte yeni Rnd / TimeSpan ile bir kez kullanılır.</summary>
    internal Dictionary<string, object> Auth()
    {
        var rnd = RandomNumberGenerator.GetHexString(16);
        var timeSpan = TurkeyTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        return new Dictionary<string, object>
        {
            ["clientId"] = long.Parse(_o.ClientId, CultureInfo.InvariantCulture),
            ["apiUser"] = _o.ApiUser,
            ["rnd"] = rnd,
            ["timeSpan"] = timeSpan,
            ["hash"] = Hash(_o.ApiPass, _o.ClientId, _o.ApiUser, rnd, timeSpan)
        };
    }

    internal static string Hash(string apiPass, string clientId, string apiUser, string rnd, string timeSpan) =>
        Convert.ToBase64String(SHA512.HashData(Encoding.UTF8.GetBytes(apiPass + clientId + apiUser + rnd + timeSpan)));

    /// <summary>PTT sipariş numarası en fazla 20 karakter: "MK20" + 20 karakter → baştaki "MK20" atılır.</summary>
    internal static string ToOrderId(string merchantOid) =>
        merchantOid.StartsWith(OidPrefix, StringComparison.Ordinal) ? merchantOid[OidPrefix.Length..] : merchantOid;

    internal static string FromOrderId(string orderId) =>
        orderId.StartsWith("MK", StringComparison.Ordinal) ? orderId : OidPrefix + orderId.Trim();

    /// <summary>
    /// Dönüş adresi: sitemizdeki /odeme/ptt/donus; işlendikten sonra müşteri ödeme sonucu sayfasına (next) gider.
    /// </summary>
    internal static string CallbackUrl(string resultUrl, string merchantOid)
    {
        var site = new Uri(resultUrl).GetLeftPart(UriPartial.Authority);
        return $"{site}{ReturnPath}?oid={Uri.EscapeDataString(merchantOid)}&next={Uri.EscapeDataString(resultUrl)}";
    }

    private async Task<(JsonDocument? Json, string? Error)> PostAsync(string method, Dictionary<string, object> body, CancellationToken ct)
    {
        try
        {
            using var response = await http.PostAsJsonAsync($"{BaseUrl}/{method}", body, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            try
            {
                return (JsonDocument.Parse(text), null);
            }
            catch (JsonException)
            {
                logger.LogError("PTT {Method} geçersiz yanıt ({Status}): {Body}", method, (int)response.StatusCode, Truncate(text));
                return (null, $"PTT geçersiz yanıt döndü (HTTP {(int)response.StatusCode}).");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(ex, "PTT {Method} isteği başarısız.", method);
            return (null, "PTT Akıllı Esnaf'a ulaşılamadı. Lütfen tekrar deneyin.");
        }
    }

    // PTT yanıtlarında alan adlarının büyük / küçük harfi servisten servise değişiyor (Code / code).
    private static bool TryProp(JsonElement e, string name, out JsonElement value)
    {
        if (e.ValueKind == JsonValueKind.Object)
            foreach (var p in e.EnumerateObject())
                if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) { value = p.Value; return true; }
        value = default;
        return false;
    }

    private static string? Str(JsonElement e, string name) =>
        TryProp(e, name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null
        } : null;

    private static long? Long(JsonElement e, string name) =>
        long.TryParse(Str(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static int? Int(JsonElement e, string name) =>
        int.TryParse(Str(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300] + "…";
}
