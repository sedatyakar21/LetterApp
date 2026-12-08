using System.Security.Cryptography;
using MektupApp.Domain.Customers;

namespace MektupApp.Domain.Letters;

/// <summary>
/// Sipariş numarası: müşterinin ad ve soyadının baş harfleri + 6 haneli rastgele sayı (ör. "Sedat Yakar" → "SY548640").
/// Havale açıklamasına yazılır, ekranlarda "#SY548640" olarak gösterilir. Türkçe harfler ASCII'ye çevrilir (Ş → S),
/// böylece banka açıklamasında bozulmaz. Benzersizliği veritabanında kontrol edilir (bkz. ILetterRepository.OrderNoExistsAsync).
/// Bu biçimden önceki siparişler, mektup kimliğinin ilk 8 karakterini (ör. "04F731B2") sipariş no olarak taşır.
/// </summary>
public static class OrderNumber
{
    public const int MaxLength = 8;
    private const int DigitCount = 6;

    public static string Generate(string? customerFullName)
    {
        var number = RandomNumberGenerator.GetInt32(100_000, 1_000_000); // baştaki 0 karışıklığı olmasın
        return ReferralCode.Initials(customerFullName) + number.ToString(new string('0', DigitCount));
    }

    /// <summary>Eski siparişlerin numarası: mektup kimliğinin ilk 8 karakteri, büyük harfle (ör. "04F731B2").</summary>
    public static string Legacy(Guid letterId) => letterId.ToString("N")[..MaxLength].ToUpperInvariant();

    /// <summary>
    /// Arama metni bir sipariş numarası (veya başı) gibi görünüyorsa karşılaştırılabilir halini döner; değilse null.
    /// "#" ile başlıyorsa en az 4, başında "#" yoksa (isimlerle karışmasın diye) en az 6 harf / rakam ve en az bir rakam gerekir.
    /// Küçük harf, boşluk, tire ve Türkçe harfler tolere edilir ("#sy 548" → "SY548").
    /// </summary>
    public static string? AsSearchPrefix(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        var q = query.Trim();
        var hasHash = q.StartsWith('#');
        if (hasHash) q = q[1..];
        q = ReferralCode.Normalize(q);
        if (q.Length > MaxLength || q.Length < (hasHash ? 4 : 6) || !q.All(char.IsAsciiLetterOrDigit)) return null;
        if (!hasHash && !q.Any(char.IsAsciiDigit)) return null; // "AHMETS" gibi isimler sipariş no sayılmasın
        return q;
    }
}
