namespace MektupApp.Infrastructure.Payments;

/// <summary>
/// Ödeme ayarları (appsettings → "Payment"). PayTR mağaza bilgileri PayTR Mağaza Paneli →
/// Destek &amp; Kurulum → Entegrasyon Bilgileri'nde bulunur. Anahtarları appsettings.json'a yazmayın:
/// user-secrets veya ortam değişkeni kullanın (Payment__PayTR__MerchantKey, Payment__PayTR__MerchantSalt).
/// </summary>
public sealed class PaymentOptions
{
    public const string Section = "Payment";

    /// <summary>
    /// Varsayılan sağlayıcı: "Simulation" (gerçek tahsilat yok), "PayTR", "PttAkilliEsnaf", "Iyzico" veya "Garanti".
    /// Bilgileri tanımlı tüm sağlayıcılar yüklenir; yeni ödemelerde hangisinin kullanılacağı Yönetim → Ödeme Altyapısı'ndan
    /// seçilir. Orada seçim yapılmadıysa (ya da seçilenin bilgileri silindiyse) bu değer kullanılır.
    /// Simülasyon yalnızca bu değer "Simulation" iken seçilebilir.
    /// </summary>
    public string Provider { get; set; } = "Simulation";

    /// <summary>Sonucu gelmeyen ödeme denemesi bu süreden sonra kapatılır (PayTR timeout_limit'ten uzun olmalı).</summary>
    public int ExpireAfterMinutes { get; set; } = 45;

    public PayTrOptions PayTR { get; set; } = new();

    public PttAkilliEsnafOptions PttAkilliEsnaf { get; set; } = new();

    public IyzicoOptions Iyzico { get; set; } = new();

    public GarantiOptions Garanti { get; set; } = new();
}

/// <summary>
/// Garanti BBVA sanal POS, Ortak Ödeme Sayfası (dev.garantibbva.com.tr). Üye işyeri no, terminal no, provizyon / iade
/// kullanıcı şifreleri ve 3D güvenlik anahtarı (StoreKey) Garanti Sanal POS Yönetim Ekranı'nda tanımlanır.
/// Şifreler ve StoreKey appsettings.json'daki Payment:Garanti bölümünden okunur (gerçek değerler git'e gönderilmez);
/// Payment__Garanti__* ortam değişkenleri veya user-secrets varsa onlar önceliklidir.
/// </summary>
public sealed class GarantiOptions
{
    public const string TestGatewayUrl = "https://sanalposprovtest.garantibbva.com.tr/servlet/gt3dengine";
    public const string TestApiUrl = "https://sanalposprovtest.garantibbva.com.tr/VPServlet";

    /// <summary>Ortak ödeme sayfası (form POST). Canlı: https://sanalposprov.garanti.com.tr/servlet/gt3dengine</summary>
    public string GatewayUrl { get; set; } = TestGatewayUrl;

    /// <summary>XML servisi (sorgulama / iptal / iade). Canlı: https://sanalposprov.garanti.com.tr/VPServlet</summary>
    public string ApiUrl { get; set; } = TestApiUrl;

    /// <summary>Üye işyeri numarası.</summary>
    public string MerchantId { get; set; } = string.Empty;

    /// <summary>Terminal numarası (8–9 hane).</summary>
    public string TerminalId { get; set; } = string.Empty;

    /// <summary>terminaluserid / UserID alanı (genelde PROVAUT ya da işyerinin kullanıcı adı).</summary>
    public string TerminalUserId { get; set; } = "PROVAUT";

    /// <summary>Satış (ortak ödeme sayfası) ve sorgulama kullanıcısı: PROVAUT ya da PROVOOS.</summary>
    public string ProvisionUserId { get; set; } = "PROVAUT";
    public string ProvisionPassword { get; set; } = string.Empty;

    /// <summary>İptal / iade kullanıcısı: PROVRFN. Şifresi boşsa ProvisionPassword kullanılır.</summary>
    public string RefundUserId { get; set; } = "PROVRFN";
    public string RefundPassword { get; set; } = string.Empty;

    /// <summary>3D güvenlik anahtarı (Sanal POS Yönetim Ekranı → Ayarlar → 3D Secure Ayarları).</summary>
    public string StoreKey { get; set; } = string.Empty;

    /// <summary>"3D_OOS_PAY": ortak ödeme sayfası + 3D Secure (önerilen) · "OOS_PAY": 3D'siz ortak ödeme sayfası.</summary>
    public string SecurityLevel { get; set; } = "3D_OOS_PAY";

    /// <summary>Ödeme sayfasında görünen firma adı.</summary>
    public string CompanyName { get; set; } = "BiMektubum";

    public string Lang { get; set; } = "tr";

    /// <summary>949: Türk lirası.</summary>
    public int Currency { get; set; } = 949;

    /// <summary>Boş: tek çekim.</summary>
    public string InstallmentCount { get; set; } = string.Empty;

    public int HttpTimeoutSeconds { get; set; } = 20;

    public bool IsTest => GatewayUrl.Contains("test", StringComparison.OrdinalIgnoreCase);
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
