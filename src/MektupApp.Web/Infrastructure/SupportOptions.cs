namespace MektupApp.Web.Infrastructure;

/// <summary>
/// Müşteri destek ayarları (appsettings → "Support"). WhatsApp numarası boşsa yardım butonu gösterilmez.
/// </summary>
public sealed class SupportOptions
{
    public const string Section = "Support";

    /// <summary>Ülke koduyla, sadece rakam (ör. 905321234567). wa.me bağlantısında kullanılır.</summary>
    public string? WhatsAppNumber { get; set; }

    /// <summary>Ekranda gösterilecek biçim (ör. "0532 123 45 67").</summary>
    public string? WhatsAppDisplay { get; set; }

    /// <summary>Çalışma saatleri bilgisi (ör. "Hafta içi 09:00–18:00").</summary>
    public string? Hours { get; set; }

    public string? Email { get; set; }

    /// <summary>İletişim sayfasında gösterilen sabit hat (ör. "0850 123 45 67"); boşsa gösterilmez.</summary>
    public string? Phone { get; set; }

    /// <summary>İletişim sayfasında gösterilen şirket unvanı; boşsa gösterilmez.</summary>
    public string? CompanyName { get; set; }

    /// <summary>İletişim sayfasındaki şirket bilgileri kutusunda gösterilen vergi numarası; boşsa gösterilmez.</summary>
    public string? TaxNumber { get; set; }

    /// <summary>İletişim sayfasındaki şirket bilgileri kutusunda gösterilen vergi dairesi; boşsa gösterilmez.</summary>
    public string? TaxOffice { get; set; }

    /// <summary>Şirket bilgileri kutusu gösterilsin mi (unvan, vergi no, vergi dairesi ya da adresten biri dolu).</summary>
    public bool HasCompanyInfo => !string.IsNullOrWhiteSpace(CompanyName) || !string.IsNullOrWhiteSpace(TaxNumber)
        || !string.IsNullOrWhiteSpace(TaxOffice) || !string.IsNullOrWhiteSpace(Address);

    /// <summary>İletişim sayfasında gösterilen açık adres; boşsa gösterilmez.</summary>
    public string? Address { get; set; }

    /// <summary>
    /// İletişim sayfasındaki haritada aranacak konum (ör. "Elite Plaza Park, Ümraniye, İstanbul" ya da "41.02,29.11").
    /// Boşsa adres kullanılır; ikisi de boşsa harita gösterilmez.
    /// </summary>
    public string? MapQuery { get; set; }

    /// <summary>Haritada aranacak metin (adresin satırları virgülle birleştirilir).</summary>
    public string? MapSearch => !string.IsNullOrWhiteSpace(MapQuery) ? MapQuery.Trim()
        : string.IsNullOrWhiteSpace(Address) ? null
        : string.Join(", ", Address.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>Google Haritalar'da açma bağlantısı.</summary>
    public string? MapLink => MapSearch is { } q ? $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(q)}" : null;

    /// <summary>Sayfaya gömülen harita (anahtar gerektirmez). Ziyaretçi "Haritayı göster" deyince yüklenir.</summary>
    public string? MapEmbedUrl => MapSearch is { } q ? $"https://www.google.com/maps?q={Uri.EscapeDataString(q)}&output=embed&hl=tr" : null;

    /// <summary>tel: bağlantısı için sadece rakamlar ve baştaki +.</summary>
    public string? PhoneLink => string.IsNullOrWhiteSpace(Phone) ? null
        : "tel:" + new string(Phone.Where((c, i) => char.IsDigit(c) || (c == '+' && i == 0)).ToArray());

    public bool WhatsAppEnabled => !string.IsNullOrWhiteSpace(Digits);

    /// <summary>Numaradaki boşluk, +, tire vb. temizlenir.</summary>
    public string Digits => new((WhatsAppNumber ?? string.Empty).Where(char.IsDigit).ToArray());

    /// <summary>https://wa.me/{numara}?text={mesaj}</summary>
    public string WhatsAppLink(string message) =>
        $"https://wa.me/{Digits}?text={Uri.EscapeDataString(message)}";
}
