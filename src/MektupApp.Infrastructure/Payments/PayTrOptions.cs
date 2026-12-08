namespace MektupApp.Infrastructure.Payments;

/// <summary>
/// Ödeme ayarları (appsettings → "Payment"). PayTR mağaza bilgileri PayTR Mağaza Paneli →
/// Destek &amp; Kurulum → Entegrasyon Bilgileri'nde bulunur. Anahtarları appsettings.json'a yazmayın:
/// user-secrets veya ortam değişkeni kullanın (Payment__PayTR__MerchantKey, Payment__PayTR__MerchantSalt).
/// </summary>
public sealed class PaymentOptions
{
    public const string Section = "Payment";

    /// <summary>"Simulation" (varsayılan, gerçek tahsilat yok), "PayTR", "PttAkilliEsnaf" veya "Iyzico".</summary>
    public string Provider { get; set; } = "Simulation";

    /// <summary>Sonucu gelmeyen ödeme denemesi bu süreden sonra kapatılır (PayTR timeout_limit'ten uzun olmalı).</summary>
    public int ExpireAfterMinutes { get; set; } = 45;

    public PayTrOptions PayTR { get; set; } = new();

    public PttAkilliEsnafOptions PttAkilliEsnaf { get; set; } = new();

    public bool UsePayTr => Provider.Equals("PayTR", StringComparison.OrdinalIgnoreCase);

    public bool UsePttAkilliEsnaf => Provider.Equals("PttAkilliEsnaf", StringComparison.OrdinalIgnoreCase);

    public IyzicoOptions Iyzico { get; set; } = new();

    public bool UseIyzico => Provider.Equals("Iyzico", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// iyzico Ortak Ödeme Sayfası / Checkout Form (docs.iyzico.com). API ve güvenlik anahtarları iyzico Üye İşyeri Paneli →
/// Ayarlar → Firma Ayarları'nda bulunur (sandbox için sandbox-merchant.iyzipay.com). appsettings.json →
/// Payment:Iyzico (BaseUrl, ApiKey, SecretKey) ya da ortam değişkeni (Payment__Iyzico__ApiKey vb.) ile verilir.
/// </summary>
public sealed class IyzicoOptions
{
    public const string SandboxBaseUrl = "https://sandbox-api.iyzipay.com";

    /// <summary>Test: https://sandbox-api.iyzipay.com · Canlı: https://api.iyzipay.com</summary>
    public string BaseUrl { get; set; } = SandboxBaseUrl;
    public string ApiKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>
    /// Alıcının T.C. kimlik no'su iyzico'da zorunlu alan; site bunu toplamadığı için sabit bir değer gönderilir.
    /// iyzico hesabınız gerçek kimlik no istiyorsa iyzico ile görüşün.
    /// </summary>
    public string IdentityNumber { get; set; } = "11111111111";

    /// <summary>Gösterilecek taksit seçenekleri; [1] = yalnızca tek çekim.</summary>
    public int[] EnabledInstallments { get; set; } = [1];

    public string Currency { get; set; } = "TRY";
    public string Locale { get; set; } = "tr";
    public int HttpTimeoutSeconds { get; set; } = 20;

    public bool IsSandbox => BaseUrl.Contains("sandbox", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// PTT Akıllı Esnaf sanal POS (akilliesnaf.ptt.gov.tr/developer). ClientId / ApiUser / ApiPass entegrasyon
/// tamamlanınca PTT tarafından verilir. ApiPass'i appsettings.json'a yazmayın: Payment__PttAkilliEsnaf__ApiPass.
/// Test ortamı için sunucu IP'sinin PTT'ye (destek@akilliesnaf.ptt.gov.tr) tanımlatılması gerekir.
/// </summary>
public sealed class PttAkilliEsnafOptions
{
    public const string TestBaseUrl = "https://prepaeo.ptt.gov.tr/api/Payment";

    /// <summary>Test: https://prepaeo.ptt.gov.tr/api/Payment · Canlı adres PTT'nin ilettiği adres (ör. https://aeo.ptt.gov.tr/api/Payment).</summary>
    public string BaseUrl { get; set; } = TestBaseUrl;
    public string ClientId { get; set; } = string.Empty;
    public string ApiUser { get; set; } = string.Empty;
    public string ApiPass { get; set; } = string.Empty;

    /// <summary>0: tek çekim.</summary>
    public int InstallmentCount { get; set; }

    /// <summary>949: Türk lirası.</summary>
    public int Currency { get; set; } = 949;

    public int HttpTimeoutSeconds { get; set; } = 20;

    public bool IsTest => BaseUrl.Contains("prepaeo", StringComparison.OrdinalIgnoreCase);
}

public sealed class PayTrOptions
{
    public string BaseUrl { get; set; } = "https://www.paytr.com";
    public string MerchantId { get; set; } = string.Empty;
    public string MerchantKey { get; set; } = string.Empty;
    public string MerchantSalt { get; set; } = string.Empty;

    /// <summary>true: canlı mağazada test işlemi (test kartlarıyla). Canlıya geçince false yapın.</summary>
    public bool TestMode { get; set; } = true;

    /// <summary>true: PayTR hata mesajlarını döndürür (sadece entegrasyon sırasında).</summary>
    public bool DebugOn { get; set; } = true;

    /// <summary>1: taksit seçeneklerini gizle (tek çekim).</summary>
    public bool NoInstallment { get; set; } = true;

    /// <summary>0: izin verilen en fazla taksit; 2–12 arası sınır.</summary>
    public int MaxInstallment { get; set; }

    /// <summary>Ödeme formunun geçerlilik süresi (dakika).</summary>
    public int TimeoutLimitMinutes { get; set; } = 30;

    public string Currency { get; set; } = "TL";
    public string Lang { get; set; } = "tr";
    public int HttpTimeoutSeconds { get; set; } = 20;
}
