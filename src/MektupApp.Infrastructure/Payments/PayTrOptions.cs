namespace MektupApp.Infrastructure.Payments;

/// <summary>
/// Ödeme ayarları (appsettings → "Payment"). PayTR mağaza bilgileri PayTR Mağaza Paneli →
/// Destek &amp; Kurulum → Entegrasyon Bilgileri'nde bulunur. Anahtarları appsettings.json'a yazmayın:
/// user-secrets veya ortam değişkeni kullanın (Payment__PayTR__MerchantKey, Payment__PayTR__MerchantSalt).
/// </summary>
public sealed class PaymentOptions
{
    public const string Section = "Payment";

    /// <summary>"Simulation" (varsayılan, gerçek tahsilat yok), "PayTR" veya "PttAkilliEsnaf".</summary>
    public string Provider { get; set; } = "Simulation";

    /// <summary>Sonucu gelmeyen ödeme denemesi bu süreden sonra kapatılır (PayTR timeout_limit'ten uzun olmalı).</summary>
    public int ExpireAfterMinutes { get; set; } = 45;

    public PayTrOptions PayTR { get; set; } = new();

    public PttAkilliEsnafOptions PttAkilliEsnaf { get; set; } = new();

    public bool UsePayTr => Provider.Equals("PayTR", StringComparison.OrdinalIgnoreCase);

    public bool UsePttAkilliEsnaf => Provider.Equals("PttAkilliEsnaf", StringComparison.OrdinalIgnoreCase);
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
