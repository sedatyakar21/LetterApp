using System.ComponentModel.DataAnnotations;

namespace MektupApp.Domain.Letters;

public enum LetterStatus
{
    [Display(Name = "Taslak")] Draft = 0,
    [Display(Name = "Ödendi")] Paid = 1,
    [Display(Name = "Basımda")] InProduction = 2,
    [Display(Name = "Kargoda")] Shipped = 3,
    [Display(Name = "Teslim Edildi")] Delivered = 4,
    [Display(Name = "İptal Edildi")] Cancelled = 5,
    /// <summary>Kart ödemesi başladı, ödeme sağlayıcısının (PayTR) sonucu bekleniyor. Mektup kilitlidir.</summary>
    [Display(Name = "Ödeme Bekleniyor")] AwaitingPayment = 6
}

public enum RecipientType
{
    // Sayısal değerler veritabanında saklanır, değiştirmeyin. Listelerdeki sıra Order ile belirlenir (Cezaevi, Asker, Sevgili).
    [Display(Name = "Sevgili / Aile / Arkadaş", Order = 3)] Standard = 0,
    [Display(Name = "Asker", Order = 2)] Soldier = 1,
    [Display(Name = "Cezaevi", Order = 1)] Inmate = 2
}

public enum LetterFont
{
    [Display(Name = "Klasik")] Serif = 0,
    /// <summary>Artık seçilemez (<see cref="LetterFonts.Selectable"/>); eski mektuplar için korunur.</summary>
    [Display(Name = "Modern")] Sans = 1,
    [Display(Name = "El Yazısı")] Handwriting = 2,
    /// <summary>Kurale: yumuşak, kaligrafi esintili serif.</summary>
    [Display(Name = "Zarif")] Elegant = 3,
    /// <summary>Berkshire Swash: kıvrımlı, süslü başlık yazısı.</summary>
    [Display(Name = "Süslü")] Ornate = 4
}

public static class LetterFonts
{
    /// <summary>
    /// Yeni mektupta seçilebilen yazı tipleri. "Modern" listeden kaldırıldı; o yazı tipiyle kaydedilmiş
    /// mektuplar aynen basılır ve düzenlenirken kendi seçeneği listede görünmeye devam eder.
    /// </summary>
    public static bool Selectable(LetterFont font) => font != LetterFont.Sans;
}

/// <summary>Mektup yazısının boyutu (yazı stilinin taban boyutuna göre).</summary>
public enum TextSize
{
    [Display(Name = "Küçük")] Small = 0,
    [Display(Name = "Orta")] Medium = 1,
    [Display(Name = "Büyük")] Large = 2
}

public enum InkColor
{
    [Display(Name = "Siyah")] Black = 0,
    [Display(Name = "Lacivert")] Navy = 1,
    [Display(Name = "Bordo")] Burgundy = 2
}

public enum PaymentMethod
{
    [Display(Name = "Kredi / Banka Kartı")] Card = 0,
    [Display(Name = "Mobil Ödeme")] Mobile = 1,
    /// <summary>Havale / EFT: müşteri banka hesabına gönderir, yönetici gelen parayı onaylar. Yönetim panelindeki oranda indirimlidir.</summary>
    [Display(Name = "Havale / EFT")] BankTransfer = 2
}
