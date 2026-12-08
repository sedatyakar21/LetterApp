using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MektupApp.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Payments;

/// <summary>
/// iyzico Ortak Ödeme Sayfası (Checkout Form) adapter'ı, SDK'sız HTTP (docs.iyzico.com):
///  - Adım 1: POST /payment/iyzipos/checkoutform/initialize/auth/ecom → paymentPageUrl; müşteri iyzico'nun sayfasında
///    tam sayfa öder (kart bilgisi sunucumuza gelmez).
///  - Adım 2: iyzico müşterinin tarayıcısıyla callbackUrl'ye "token" POST eder. Tarayıcıdan geldiği için sonuca
///    güvenilmez: token ile POST /payment/iyzipos/checkoutform/auth/ecom/detail sorgulanır ve yanıt imzası doğrulanır.
///  - Sonucu gelmeyen deneme: POST /payment/detail (paymentConversationId = merchantOid).
///  - İptal / iade: tam tutar önce /payment/cancel (aynı gün), olmazsa /v2/payment/refund.
/// Kimlik doğrulama IYZWSv2: base64("apiKey:" + key + "&randomKey:" + rnd + "&signature:" + hex(HMACSHA256(secret, rnd + path + body))).
/// Sepette tek kalem gönderilir (tüm tutar), böylece iade paymentId ile tek seferde yapılabilir.
/// </summary>
public sealed class IyzicoPaymentProvider(HttpClient http, IOptions<PaymentOptions> options, ILogger<IyzicoPaymentProvider> logger)
    : IPaymentProvider
{
    /// <summary>Müşterinin tarayıcısının iyzico ödeme sayfasından döndüğü adres (Web: PaymentNotificationsController).</summary>
    public const string ReturnPath = "/odeme/iyzico/donus";

    internal const string InitializePath = "/payment/iyzipos/checkoutform/initialize/auth/ecom";
    internal const string RetrievePath = "/payment/iyzipos/checkoutform/auth/ecom/detail";
    internal const string PaymentDetailPath = "/payment/detail";
    internal const string CancelPath = "/payment/cancel";
    internal const string RefundPath = "/v2/payment/refund";

    // iyzico, SDK'sı gibi Türkçe karakterleri kaçışsız bekler; imza gönderilen metnin aynısı üzerinden hesaplanır.
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IyzicoOptions _o = options.Value.Iyzico;

    public string Name => "iyzico";
    public string EnvironmentLabel => _o.IsSandbox ? "iyzico · Sandbox (test)" : "iyzico · Canlı";
    public bool IsSimulation => false;
    public bool SupportsMobilePayment => false;
    public bool OpensInFrame => false;

    private string BaseUrl => _o.BaseUrl.TrimEnd('/');

    // ---------------- Adım 1: ödeme sayfası ----------------

    public async Task<PaymentStartResult> StartAsync(PaymentStartRequest r, CancellationToken ct = default)
    {
        var (name, surname) = SplitName(r.Buyer.FullName);
        var city = Limit(string.IsNullOrWhiteSpace(r.Buyer.City) ? "Istanbul" : r.Buyer.City.Trim(), 50);
        var address = Limit(string.IsNullOrWhiteSpace(r.Buyer.Address) ? city : r.Buyer.Address.Trim(), 250);
        var contact = Limit(r.Buyer.FullName.Trim(), 100);
        var addressBlock = new Dictionary<string, object>
        {
            ["contactName"] = contact, ["city"] = city, ["country"] = "Turkey", ["address"] = address
        };

        var body = new Dictionary<string, object>
        {
            ["locale"] = _o.Locale,
            ["conversationId"] = r.MerchantOid,
            ["price"] = FormatPrice(r.Amount),
            ["paidPrice"] = FormatPrice(r.Amount),
            ["currency"] = _o.Currency,
            ["basketId"] = r.MerchantOid,
            ["paymentGroup"] = "PRODUCT",
            ["callbackUrl"] = CallbackUrl(r.SuccessUrl, r.MerchantOid),
            ["enabledInstallments"] = _o.EnabledInstallments.Length > 0 ? _o.EnabledInstallments : [1],
            ["buyer"] = new Dictionary<string, object>
            {
                ["id"] = Limit(r.Buyer.CustomerId ?? r.MerchantOid, 50),
                ["name"] = name,
                ["surname"] = surname,
                ["gsmNumber"] = GsmNumber(r.Buyer.Phone),
                ["email"] = Limit(r.Buyer.Email, 100),
                ["identityNumber"] = _o.IdentityNumber,
                ["registrationAddress"] = address,
                ["ip"] = NormalizeIp(r.Buyer.IpAddress),
                ["city"] = city,
                ["country"] = "Turkey"
            },
            ["shippingAddress"] = addressBlock,
            ["billingAddress"] = addressBlock,
            // Tek kalem: indirimli tutarın tamamı (kalemler toplamı = price olmalı; iade de paymentId ile tek sefer).
            ["basketItems"] = new object[]
            {
                new Dictionary<string, object>
                {
                    ["id"] = r.MerchantOid,
                    ["name"] = Limit(r.Basket.FirstOrDefault()?.Name ?? "Mektup gönderimi", 100),
                    ["category1"] = "Mektup",
                    ["itemType"] = "PHYSICAL",
                    ["price"] = FormatPrice(r.Amount)
                }
            }
        };

        var (json, error) = await PostAsync(InitializePath, body, ct);
        if (json is null) return new PaymentStartResult(false, null, error);
        using (json)
        {
            var root = json.RootElement;
            if (Str(root, "status") == "success" && Str(root, "paymentPageUrl") is { Length: > 0 } pageUrl)
            {
                var token = Str(root, "token") ?? string.Empty;
                if (Str(root, "signature") is { Length: > 0 } signature
                    && !SignatureMatches(signature, Str(root, "conversationId") ?? string.Empty, token))
                {
                    logger.LogWarning("iyzico initialize yanıt imzası tutmadı: {Oid}", r.MerchantOid);
                    return new PaymentStartResult(false, null, "iyzico yanıtı doğrulanamadı.");
                }
                return new PaymentStartResult(true, pageUrl, null);
            }

            var message = Str(root, "errorMessage") ?? "iyzico ödeme sayfası açılamadı.";
            logger.LogWarning("iyzico initialize reddetti: {Oid} kod={Code} {Message}", r.MerchantOid, Str(root, "errorCode"), message);
            return new PaymentStartResult(false, null, $"{message} (kod {Str(root, "errorCode") ?? "-"})");
        }
    }

    // ---------------- Adım 2: tarayıcı dönüşü → sorgulama ----------------

    /// <summary>iyzico'nun sunucudan sunucuya imzalı bildirimi bu entegrasyonda kullanılmaz; sonuç sorgulamayla alınır.</summary>
    public PaymentNotification? VerifyNotification(IReadOnlyDictionary<string, string> form) => null;

    public async Task<PaymentNotification?> ConfirmReturnAsync(IReadOnlyDictionary<string, string> form, CancellationToken ct = default)
    {
        // Formdaki değerler tarayıcıdan gelir: token yalnızca hangi ödemenin sorgulanacağını söyler.
        string? Get(string key) => form.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        var token = Get("token");
        var oid = Get("oid");
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200 || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return string.IsNullOrWhiteSpace(oid) || !oid.All(char.IsAsciiLetterOrDigit) ? null : await QueryAsync(oid, ct);

        var body = new Dictionary<string, object> { ["locale"] = _o.Locale, ["token"] = token };
        if (!string.IsNullOrWhiteSpace(oid) && oid.All(char.IsAsciiLetterOrDigit)) body["conversationId"] = oid;

        var (json, _) = await PostAsync(RetrievePath, body, ct);
        if (json is null) return null;
        using (json)
        {
            var root = json.RootElement;
            var signed = new[] { "paymentStatus", "paymentId", "currency", "basketId", "conversationId", "paidPrice", "price", "token" };
            return ToNotification(root, signed, expectedOid: oid);
        }
    }

    public async Task<PaymentNotification?> QueryAsync(string merchantOid, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object> { ["locale"] = _o.Locale, ["paymentConversationId"] = merchantOid };
        var (json, _) = await PostAsync(PaymentDetailPath, body, ct);
        if (json is null) return null;
        using (json)
        {
            var signed = new[] { "paymentId", "currency", "basketId", "conversationId", "paidPrice", "price" };
            return ToNotification(json.RootElement, signed, expectedOid: merchantOid);
        }
    }

    /// <summary>
    /// iyzico ödeme kaydını sonuca çevirir. null: kayıt yok, imza tutmuyor ya da sonuç henüz kesin değil
    /// (3D doğrulaması sürüyor / dolandırıcılık incelemesinde).
    /// </summary>
    internal PaymentNotification? ToNotification(JsonElement root, string[] signedFields, string? expectedOid)
    {
        var status = Str(root, "status");
        var paymentStatus = Str(root, "paymentStatus");
        // Sipariş no ödeme kaydının sepet kimliğinden alınır (istekte gönderilmez, yani iyzico yalnızca gerçek bir ödeme için
        // döndürür). conversationId hata yanıtlarında isteğin yankısı olabileceği için yalnızca başarılı yanıtta kullanılır.
        var oid = Str(root, "basketId") is { Length: > 0 } basketId ? basketId
            : status == "success" ? Str(root, "conversationId") : null;
        if (string.IsNullOrWhiteSpace(oid))
        {
            logger.LogWarning("iyzico sorgusu sonuçsuz: kod={Code} {Message}", Str(root, "errorCode"), Str(root, "errorMessage"));
            return null;
        }
        if (expectedOid is { Length: > 0 } && !string.Equals(oid, expectedOid, StringComparison.Ordinal))
        {
            logger.LogWarning("iyzico sorgusu başka siparişe ait: beklenen {Expected}, gelen {Oid}", expectedOid, oid);
            return null;
        }
        if (Str(root, "signature") is { Length: > 0 } signature
            && !SignatureMatches(signature, signedFields.Select(f => SignedValue(root, f)).ToArray()))
        {
            logger.LogWarning("iyzico yanıt imzası tutmadı: {Oid}", oid);
            return null;
        }

        var paid = ParseAmount(Str(root, "paidPrice")) ?? 0m;
        var fraud = Str(root, "fraudStatus");
        var failed = paymentStatus == "FAILURE" || fraud == "-1";

        if (!failed)
        {
            if (status != "success" || paymentStatus is not (null or "SUCCESS") || Str(root, "paymentId") is not { Length: > 0 })
                return null; // 3D doğrulaması sürüyor (INIT_THREEDS / CALLBACK_THREEDS) ya da beklenmeyen yanıt: karar verilmez
            if (fraud == "0")
            {
                // Dolandırıcılık incelemesinde: sonuç henüz kesin değil; deneme açık kalır, sonra tekrar sorulur.
                logger.LogWarning("iyzico ödemesi incelemede (fraudStatus 0): {Oid}", oid);
                return null;
            }
            return new PaymentNotification(oid, true, paid, null, _o.IsSandbox);
        }

        var message = Str(root, "errorMessage") ?? (fraud == "-1" ? "Ödeme güvenlik kontrolünden geçmedi" : "Banka işlemi onaylamadı");
        return new PaymentNotification(oid, false, paid, $"{message} (kod {Str(root, "errorCode") ?? Str(root, "mdStatus") ?? "-"})", _o.IsSandbox);
    }

    // ---------------- İptal / iade ----------------

    public async Task<PaymentRefundResult> RefundAsync(string merchantOid, decimal amount, CancellationToken ct = default)
    {
        var (json, error) = await PostAsync(PaymentDetailPath,
            new Dictionary<string, object> { ["locale"] = _o.Locale, ["paymentConversationId"] = merchantOid }, ct);
        if (json is null) return new PaymentRefundResult(false, error);

        string? paymentId;
        decimal? paid;
        using (json)
        {
            paymentId = Str(json.RootElement, "paymentId");
            paid = ParseAmount(Str(json.RootElement, "paidPrice"));
        }
        if (string.IsNullOrEmpty(paymentId))
            return new PaymentRefundResult(false, "iyzico'da bu siparişe ait ödeme bulunamadı.");

        // Tam tutar: gün sonu alınmadıysa iptal (karttan hiç çekilmemiş olur); olmazsa iade.
        if (paid == amount)
        {
            var cancelled = await CallAsync(CancelPath, new Dictionary<string, object>
            {
                ["locale"] = _o.Locale, ["conversationId"] = merchantOid, ["paymentId"] = paymentId
            }, "iptal", merchantOid, ct);
            if (cancelled.Succeeded) return cancelled;
            logger.LogInformation("iyzico iptal olmadı, iade deneniyor: {Oid} {Error}", merchantOid, cancelled.Error);
        }

        return await CallAsync(RefundPath, new Dictionary<string, object>
        {
            ["locale"] = _o.Locale, ["conversationId"] = merchantOid, ["paymentId"] = paymentId,
            ["price"] = FormatPrice(amount), ["currency"] = _o.Currency
        }, "iade", merchantOid, ct);
    }

    private async Task<PaymentRefundResult> CallAsync(string path, Dictionary<string, object> body, string label, string merchantOid,
        CancellationToken ct)
    {
        var (json, error) = await PostAsync(path, body, ct);
        if (json is null) return new PaymentRefundResult(false, error);
        using (json)
        {
            var root = json.RootElement;
            if (Str(root, "status") == "success")
            {
                logger.LogInformation("iyzico {Label} başarılı: {Oid}", label, merchantOid);
                return new PaymentRefundResult(true, null);
            }
            var message = Str(root, "errorMessage") ?? "İşlem reddedildi";
            logger.LogWarning("iyzico {Label} reddedildi: {Oid} kod={Code} {Message}", label, merchantOid, Str(root, "errorCode"), message);
            return new PaymentRefundResult(false, $"{message} (kod {Str(root, "errorCode") ?? "-"})");
        }
    }

    // ---------------- yardımcılar ----------------

    private async Task<(JsonDocument? Json, string? Error)> PostAsync(string path, Dictionary<string, object> body, CancellationToken ct)
    {
        var text = JsonSerializer.Serialize(body, Json);
        var rnd = RandomNumberGenerator.GetHexString(16, lowercase: true);
        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + path)
        {
            Content = new StringContent(text, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Authorization", Authorization(_o.ApiKey, _o.SecretKey, rnd, path, text));
        request.Headers.TryAddWithoutValidation("x-iyzi-rnd", rnd);
        request.Headers.Accept.ParseAdd("application/json");

        try
        {
            using var response = await http.SendAsync(request, ct);
            var responseText = await response.Content.ReadAsStringAsync(ct);
            try
            {
                return (JsonDocument.Parse(responseText), null);
            }
            catch (JsonException)
            {
                logger.LogError("iyzico {Path} geçersiz yanıt ({Status}): {Body}", path, (int)response.StatusCode, Truncate(responseText));
                return (null, $"iyzico geçersiz yanıt döndü (HTTP {(int)response.StatusCode}).");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(ex, "iyzico {Path} isteği başarısız.", path);
            return (null, "iyzico'ya ulaşılamadı. Lütfen tekrar deneyin.");
        }
    }

    /// <summary>IYZWSv2 yetkilendirme başlığı.</summary>
    internal static string Authorization(string apiKey, string secretKey, string randomKey, string path, string body)
    {
        var signature = HmacHex(secretKey, randomKey + path + body);
        var raw = $"apiKey:{apiKey}&randomKey:{randomKey}&signature:{signature}";
        return "IYZWSv2 " + Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
    }

    /// <summary>Yanıt imzası: hex(HMACSHA256(secretKey, alanlar ":" ile birleştirilmiş)).</summary>
    internal bool SignatureMatches(string signature, params string[] values)
    {
        var expected = HmacHex(_o.SecretKey, string.Join(':', values));
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected),
            Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant()));
    }

    private static string HmacHex(string key, string data) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(data)));

    /// <summary>İmzada tutarlar sondaki sıfırlar atılarak kullanılır ("50.00" → "50", "10.510" → "10.51").</summary>
    private static string SignedValue(JsonElement root, string field)
    {
        var value = Str(root, field) ?? string.Empty;
        return field is "price" or "paidPrice" ? TrimAmount(value) : value;
    }

    internal static string TrimAmount(string value) =>
        value.Contains('.') ? value.TrimEnd('0').TrimEnd('.') : value;

    /// <summary>iyzico tutar biçimi: nokta ayraçlı, gereksiz sıfırsız ama en az bir ondalık (290 → "290.0", 12.5 → "12.5").</summary>
    internal static string FormatPrice(decimal amount) =>
        decimal.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.0#", CultureInfo.InvariantCulture);

    private static decimal? ParseAmount(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>"0532 123 45 67" / "5321234567" → "+905321234567".</summary>
    internal static string GsmNumber(string phone)
    {
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("90") && digits.Length == 12) digits = digits[2..];
        if (digits.StartsWith('0')) digits = digits[1..];
        return "+90" + digits;
    }

    /// <summary>"Ali Veli Can" → ("Ali Veli", "Can"); tek kelimeyse ad ve soyad aynı.</summary>
    internal static (string Name, string Surname) SplitName(string fullName)
    {
        var words = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return ("Müşteri", "Müşteri");
        if (words.Length == 1) return (Limit(words[0], 50), Limit(words[0], 50));
        return (Limit(string.Join(' ', words[..^1]), 50), Limit(words[^1], 50));
    }

    /// <summary>
    /// Dönüş adresi: sitemizdeki /odeme/iyzico/donus; işlendikten sonra müşteri ödeme sonucu sayfasına (next) gider.
    /// </summary>
    internal static string CallbackUrl(string resultUrl, string merchantOid)
    {
        var site = new Uri(resultUrl).GetLeftPart(UriPartial.Authority);
        return $"{site}{ReturnPath}?oid={Uri.EscapeDataString(merchantOid)}&next={Uri.EscapeDataString(resultUrl)}";
    }

    private static string NormalizeIp(string ip) =>
        Limit(ip.StartsWith("::ffff:", StringComparison.OrdinalIgnoreCase) ? ip[7..] : ip, 39);

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null
            }
            : null;

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300] + "…";
}
