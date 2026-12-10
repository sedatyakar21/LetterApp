using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using MektupApp.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MektupApp.Infrastructure.Payments;

/// <summary>Bankanın ortak ödeme sayfasına tarayıcıyla POST edilecek form.</summary>
public sealed record GarantiPaymentForm(string ActionUrl, IReadOnlyDictionary<string, string> Fields);

/// <summary>
/// Garanti BBVA sanal POS adapter'ı, Ortak Ödeme Sayfası (OOS) ile (dev.garantibbva.com.tr):
///  - Adım 1: Ödeme formu bir POST formudur (adres değil). Bu yüzden ödeme adresi olarak sitemizdeki
///    /odeme/garanti/yonlendir/{oid} verilir; o sayfa imzalı formu (secure3dhash) bankanın gt3dengine adresine
///    otomatik gönderir. Kart bilgisi bankanın sayfasında girilir, sunucumuza hiç gelmez.
///  - Adım 2: Banka sonucu müşterinin tarayıcısıyla successurl / errorurl'e (/odeme/garanti/donus) POST eder.
///    Tarayıcıdan geldiği için sonuca güvenilmez: sipariş XML servisinde (orderinq) sorgulanır, kesin sonuç oradan alınır.
///  - İptal / iade: tam tutar önce void (gün sonu alınmadıysa), olmazsa refund. Kullanıcı PROVRFN.
/// Şifreleme: hashedpassword = SHA1(şifre + terminalNo 9 haneye sıfırla tamamlanmış), büyük harf hex;
/// form: SHA512(terminalNo + orderid + tutar + paraBirimi + successurl + errorurl + txntype + taksit + storeKey + hashedpassword);
/// XML: SHA512(OrderID + terminalNo + kartNo(boş) + tutar + paraBirimi + hashedpassword). Tutarlar kuruş.
/// </summary>
public sealed class GarantiPaymentProvider(HttpClient http, IOptions<PaymentOptions> options, ILogger<GarantiPaymentProvider> logger)
    : IPaymentProvider
{
    /// <summary>Sitemizde bankaya otomatik form gönderen sayfa (Web: PaymentNotificationsController).</summary>
    public const string RedirectPath = "/odeme/garanti/yonlendir";

    /// <summary>Bankanın müşteriyi geri gönderdiği adres (Web: PaymentNotificationsController).</summary>
    public const string ReturnPath = "/odeme/garanti/donus";

    /// <summary>Sorgulamada tutar kullanılmaz ama imzaya girer; sabit 1,00 TL gönderilir.</summary>
    private const string InquiryAmount = "100";

    private readonly GarantiOptions _o = options.Value.Garanti;

    public string Name => "Garanti BBVA";
    public string EnvironmentLabel => _o.IsTest ? "Garanti BBVA · Test ortamı" : "Garanti BBVA · Canlı";
    public bool IsSimulation => false;
    public bool SupportsMobilePayment => false;

    /// <summary>
    /// Banka sayfası ödeme adımında çerçevede açılır (müşteri sipariş özetini görmeye devam eder); yönlendirme
    /// sayfası çerçevenin içinde bankaya POST eder, dönüş (cerceve=1) çerçeveden çıkıp sonucu tam sayfada gösterir.
    /// </summary>
    public bool OpensInFrame => true;

    private string Mode => _o.IsTest ? "TEST" : "PROD";

    // ---------------- Adım 1: ortak ödeme sayfası ----------------

    /// <summary>
    /// Bankaya gidilmeden önce sunucudan çağrı gerekmez: müşteri sitemizdeki yönlendirme sayfasına gönderilir,
    /// form orada (ödeme kaydındaki tutarla) hazırlanır.
    /// </summary>
    public Task<PaymentStartResult> StartAsync(PaymentStartRequest r, CancellationToken ct = default)
    {
        var site = new Uri(r.SuccessUrl).GetLeftPart(UriPartial.Authority);
        var url = $"{site}{RedirectPath}/{Uri.EscapeDataString(r.MerchantOid)}?next={Uri.EscapeDataString(r.SuccessUrl)}";
        return Task.FromResult(new PaymentStartResult(true, url, null));
    }

    /// <summary>Bankanın ortak ödeme sayfasına gönderilecek imzalı form.</summary>
    /// <param name="resultUrl">Ödeme sonrası müşterinin gideceği sonuç sayfası.</param>
    public GarantiPaymentForm BuildForm(string merchantOid, decimal amount, string email, string customerIp, string resultUrl)
    {
        var returnUrl = ReturnUrl(resultUrl, merchantOid);
        var amountKurus = PayTrPaymentProvider.ToKurus(amount).ToString(CultureInfo.InvariantCulture);
        var currency = _o.Currency.ToString(CultureInfo.InvariantCulture);
        const string txnType = "sales";

        var hash = Sha512Upper(_o.TerminalId + merchantOid + amountKurus + currency + returnUrl + returnUrl + txnType +
                               _o.InstallmentCount + _o.StoreKey + HashedPassword(_o.ProvisionPassword, _o.TerminalId));

        var fields = new Dictionary<string, string>
        {
            ["mode"] = Mode,
            ["apiversion"] = "512",
            ["secure3dsecuritylevel"] = _o.SecurityLevel,
            ["terminalprovuserid"] = _o.ProvisionUserId,
            ["terminaluserid"] = _o.TerminalUserId,
            ["terminalmerchantid"] = _o.MerchantId,
            ["terminalid"] = _o.TerminalId,
            ["orderid"] = merchantOid,
            ["successurl"] = returnUrl,
            ["errorurl"] = returnUrl,
            ["customeremailaddress"] = Limit(email, 64),
            ["customeripaddress"] = NormalizeIp(customerIp),
            ["companyname"] = Limit(_o.CompanyName, 50),
            ["lang"] = _o.Lang,
            ["txntimestamp"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            ["refreshtime"] = "1",
            ["txnamount"] = amountKurus,
            ["txntype"] = txnType,
            ["txncurrencycode"] = currency,
            ["txninstallmentcount"] = _o.InstallmentCount,
            ["secure3dhash"] = hash
        };
        return new GarantiPaymentForm(_o.GatewayUrl, fields);
    }

    // ---------------- Adım 2: tarayıcı dönüşü → sorgulama ----------------

    /// <summary>Garanti'nin sunucudan sunucuya bildirimi yoktur; sonuç her zaman sorgulamayla doğrulanır.</summary>
    public PaymentNotification? VerifyNotification(IReadOnlyDictionary<string, string> form) => null;

    public async Task<PaymentNotification?> ConfirmReturnAsync(IReadOnlyDictionary<string, string> form, CancellationToken ct = default)
    {
        // Formdaki değerler tarayıcıdan gelir: yalnızca hangi siparişin sorgulanacağını söyler.
        string? Get(string key) => form.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;
        var oid = new[] { Get("orderid"), Get("oid") }.FirstOrDefault(IsValidOid);
        if (oid is null) return null;

        var result = await QueryAsync(oid, ct);
        if (result is not null) return result;

        // Bankada onaylı işlem yok ve banka hata ile döndürdü (3D doğrulaması / kart reddi / müşteri vazgeçti):
        // deneme başarısız kapatılır, müşteri tekrar deneyebilir. Onaylı işlem olsaydı sorgu onu bulurdu.
        var procCode = Get("procreturncode");
        var declined = (procCode is { Length: > 0 } && procCode != "00")
                       || (string.IsNullOrEmpty(procCode) && !string.IsNullOrEmpty(Get("mdstatus")) && Get("mdstatus") is not ("1" or "2" or "3" or "4"));
        if (!declined) return null;

        var message = FirstNonEmpty(Get("errmsg"), Get("mderrormessage"), "Banka işlemi onaylamadı");
        logger.LogInformation("Garanti ödemesi reddedildi: {Oid} kod={Code} md={Md} {Message}", oid, procCode, Get("mdstatus"), message);
        return new PaymentNotification(oid, false, 0m, $"{message} (kod {FirstNonEmpty(procCode, Get("mdstatus"), "-")})", _o.IsTest);
    }

    public async Task<PaymentNotification?> QueryAsync(string merchantOid, CancellationToken ct = default)
    {
        var order = await InquireAsync(merchantOid, ct);
        if (order is null) return null;
        var o = order.Value;
        if (o.Approved)
            return new PaymentNotification(merchantOid, true, o.AmountKurus / 100m, null, _o.IsTest);
        if (o.Declined)
            return new PaymentNotification(merchantOid, false, 0m, $"{o.Message ?? "Banka işlemi onaylamadı"} (kod {o.Code ?? "-"})", _o.IsTest);
        return null;
    }

    internal readonly record struct OrderState(bool Approved, bool Declined, long AmountKurus, string? RetrefNum, string? Message, string? Code);

    /// <summary>
    /// Siparişin bankadaki durumu (orderinq). null: kayıt yok / sorgu başarısız / sonuç henüz belli değil.
    /// </summary>
    private async Task<OrderState?> InquireAsync(string merchantOid, CancellationToken ct)
    {
        var xml = await PostXmlAsync(BuildRequest("orderinq", merchantOid, InquiryAmount, _o.ProvisionUserId, _o.ProvisionPassword, null), ct);
        return xml is null ? null : ParseInquiry(xml, merchantOid);
    }

    internal OrderState? ParseInquiry(XDocument xml, string merchantOid)
    {
        var tx = xml.Root?.Element("Transaction");
        var code = tx?.Element("Response")?.Element("Code")?.Value.Trim();
        var inq = xml.Root?.Element("Order")?.Element("OrderInqResult");
        var status = inq?.Element("Status")?.Value.Trim();
        var message = FirstNonEmpty(tx?.Element("Response")?.Element("ErrorMsg")?.Value, tx?.Element("Response")?.Element("Message")?.Value);

        if (code != "00" || inq is null || string.IsNullOrEmpty(status))
        {
            // Sipariş bankada yok (müşteri ödeme sayfasında henüz ödemedi / vazgeçti) ya da servis hatası.
            logger.LogInformation("Garanti sorgusu sonuçsuz: {Oid} kod={Code} {Message}", merchantOid, code, message);
            return null;
        }

        var amount = ParseKurus(inq.Element("AuthAmount")?.Value);
        var retref = FirstNonEmpty(inq.Element("RetrefNum")?.Value, tx?.Element("RetrefNum")?.Value);
        var reason = FirstNonEmpty(inq.Element("SysErrMsg")?.Value, message);
        var reasonCode = FirstNonEmpty(inq.Element("ReasonCode")?.Value, inq.Element("Code")?.Value);

        // Ön otorizasyon WAITINGPOSTAUTH olarak döner; satış dışı / iptal / iade durumları aşağıda karara bağlanmaz.
        if (status.Equals("APPROVED", StringComparison.OrdinalIgnoreCase))
        {
            if (amount is null)
            {
                logger.LogWarning("Garanti onaylı işlemin tutarı okunamadı, elle incelenmeli: {Oid} {Raw}", merchantOid, inq.Element("AuthAmount")?.Value);
                return null;
            }
            return new OrderState(true, false, amount.Value, retref, null, "00");
        }
        if (status.Equals("DECLINED", StringComparison.OrdinalIgnoreCase))
            return new OrderState(false, true, 0, retref, reason, reasonCode);

        // İptal / iade edilmiş ya da başka bir durum: otomatik karar verilmez.
        logger.LogInformation("Garanti sipariş durumu {Status}: {Oid}", status, merchantOid);
        return null;
    }

    // ---------------- İptal / iade ----------------

    public async Task<PaymentRefundResult> RefundAsync(string merchantOid, decimal amount, CancellationToken ct = default)
    {
        var kurus = PayTrPaymentProvider.ToKurus(amount);
        var order = await InquireAsync(merchantOid, ct);

        // Tam tutar: gün sonu alınmadıysa iptal (karttan hiç çekilmemiş olur); olmazsa iade.
        if (order is { Approved: true } o && o.AmountKurus == kurus && o.RetrefNum is { Length: > 0 } retref)
        {
            var voided = await CancelAsync("void", merchantOid, kurus, retref, ct);
            if (voided.Succeeded) return voided;
            logger.LogInformation("Garanti iptal (void) olmadı, iade deneniyor: {Oid} {Error}", merchantOid, voided.Error);
        }
        return await CancelAsync("refund", merchantOid, kurus, null, ct);
    }

    private async Task<PaymentRefundResult> CancelAsync(string type, string merchantOid, long amountKurus, string? originalRetref, CancellationToken ct)
    {
        var password = string.IsNullOrEmpty(_o.RefundPassword) ? _o.ProvisionPassword : _o.RefundPassword;
        var request = BuildRequest(type, merchantOid, amountKurus.ToString(CultureInfo.InvariantCulture), _o.RefundUserId, password, originalRetref);
        var xml = await PostXmlAsync(request, ct);
        if (xml is null) return new PaymentRefundResult(false, "Garanti BBVA'ya ulaşılamadı.");

        var response = xml.Root?.Element("Transaction")?.Element("Response");
        var code = response?.Element("Code")?.Value.Trim();
        if (code == "00")
        {
            logger.LogInformation("Garanti {Type} başarılı: {Oid} {Amount}", type, merchantOid, amountKurus);
            return new PaymentRefundResult(true, null);
        }
        var message = FirstNonEmpty(response?.Element("ErrorMsg")?.Value, response?.Element("Message")?.Value, "İşlem reddedildi");
        var reason = response?.Element("ReasonCode")?.Value.Trim();
        logger.LogWarning("Garanti {Type} reddedildi: {Oid} kod={Code}/{Reason} {Message}", type, merchantOid, code, reason, message);
        return new PaymentRefundResult(false, $"{message} (kod {FirstNonEmpty(reason, code, "-")})");
    }

    // ---------------- XML servisi ----------------

    internal XDocument BuildRequest(string type, string merchantOid, string amountKurus, string provUserId, string password, string? originalRetref)
    {
        var currency = _o.Currency.ToString(CultureInfo.InvariantCulture);
        var hashData = Sha512Upper(merchantOid + _o.TerminalId + amountKurus + currency + HashedPassword(password, _o.TerminalId));

        var transaction = new XElement("Transaction",
            new XElement("Type", type),
            new XElement("InstallmentCnt", ""),
            new XElement("Amount", amountKurus),
            new XElement("CurrencyCode", currency),
            new XElement("CardholderPresentCode", "0"),
            new XElement("MotoInd", "N"));
        if (type == "orderinq") transaction.AddFirst(new XElement("ListPageNum", "0"));
        if (originalRetref is not null) transaction.Add(new XElement("OriginalRetrefNum", originalRetref));

        return new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement("GVPSRequest",
                new XElement("Mode", Mode),
                new XElement("Version", "512"),
                new XElement("Terminal",
                    new XElement("ProvUserID", provUserId),
                    new XElement("HashData", hashData),
                    new XElement("UserID", _o.TerminalUserId),
                    new XElement("ID", _o.TerminalId),
                    new XElement("MerchantID", _o.MerchantId)),
                new XElement("Customer",
                    new XElement("IPAddress", "127.0.0.1"),
                    new XElement("EmailAddress", "")),
                new XElement("Order",
                    new XElement("OrderID", merchantOid),
                    new XElement("GroupID", "")),
                transaction));
    }

    private async Task<XDocument?> PostXmlAsync(XDocument request, CancellationToken ct)
    {
        var type = request.Root?.Element("Transaction")?.Element("Type")?.Value;
        try
        {
            var body = request.Declaration + request.ToString(SaveOptions.DisableFormatting);
            using var content = new FormUrlEncodedContent([new KeyValuePair<string, string>("data", body)]);
            using var response = await http.PostAsync(_o.ApiUrl, content, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            try
            {
                return XDocument.Parse(text);
            }
            catch (System.Xml.XmlException)
            {
                logger.LogError("Garanti {Type} geçersiz yanıt ({Status}): {Body}", type, (int)response.StatusCode, Truncate(text));
                return null;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(ex, "Garanti {Type} isteği başarısız.", type);
            return null;
        }
    }

    // ---------------- yardımcılar ----------------

    /// <summary>SHA1(şifre + terminal no 9 haneye soldan sıfırla tamamlanmış), büyük harf hex.</summary>
    internal static string HashedPassword(string password, string terminalId) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password + terminalId.PadLeft(9, '0'))));

    internal static string Sha512Upper(string data) => Convert.ToHexString(SHA512.HashData(Encoding.UTF8.GetBytes(data)));

    /// <summary>
    /// Bankanın döndüğü adres: /odeme/garanti/donus; işlendikten sonra müşteri sonuç sayfasına gider.
    /// Garanti adresteki "%" karakterlerini siler (http%3A → http3A) ve imza tutmaz; bu yüzden sonuç sayfası
    /// yüzde kodlamasız, base64url ile "n" parametresinde taşınır (yalnızca yol + sorgu; site aynıdır).
    /// </summary>
    internal static string ReturnUrl(string resultUrl, string merchantOid)
    {
        var uri = new Uri(resultUrl);
        return $"{uri.GetLeftPart(UriPartial.Authority)}{ReturnPath}?oid={merchantOid}&n={EncodeNext(uri.PathAndQuery)}";
    }

    internal static string EncodeNext(string pathAndQuery) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(pathAndQuery)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>"n" parametresini çözer; geçersizse null.</summary>
    public static string? DecodeNext(string? n)
    {
        if (string.IsNullOrEmpty(n) || n.Length > 1000) return null;
        var b64 = n.Replace('-', '+').Replace('_', '/');
        b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
        try
        {
            var path = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
            return path.StartsWith('/') && !path.StartsWith("//") && !path.StartsWith("/\\") ? path : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Tutar: kuruş ("29000") ya da ondalıklı ("290.00" / "290,00").</summary>
    internal static long? ParseKurus(string? value)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) return null;
        if (v.All(char.IsAsciiDigit)) return long.Parse(v, CultureInfo.InvariantCulture);
        return decimal.TryParse(v.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var d)
            ? PayTrPaymentProvider.ToKurus(d) : null;
    }

    internal static bool IsValidOid(string? oid) =>
        !string.IsNullOrWhiteSpace(oid) && oid.Length <= 36 && oid.All(char.IsAsciiLetterOrDigit);

    private static string NormalizeIp(string ip) =>
        Limit(ip.StartsWith("::ffff:", StringComparison.OrdinalIgnoreCase) ? ip[7..] : ip, 39);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.Select(v => v?.Trim()).FirstOrDefault(v => !string.IsNullOrEmpty(v));

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..max];

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300] + "…";
}
