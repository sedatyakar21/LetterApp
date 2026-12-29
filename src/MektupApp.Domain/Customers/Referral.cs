using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;

namespace MektupApp.Domain.Customers;

/// <summary>
/// "Bizi nereden duydunuz?" seçeneklerinin kodları. Liste yönetim panelinden düzenlenir (<see cref="AcquisitionChannelOption"/>);
/// buradakiler ilk kurulumda gelen seçeneklerdir. Üyede seçeneğin kodu saklanır.
/// </summary>
public static class AcquisitionChannel
{
    public const string SocialMedia = "SocialMedia";
    public const string Radio = "Radio";
    /// <summary>Referans no ile kayıt bu seçeneğe bağlıdır: silinemez, pasife alınamaz.</summary>
    public const string Friend = "Friend";
    public const string Other = "Other";
}

/// <summary>"Bizi nereden duydunuz?" listesindeki bir seçenek (yönetim panelinden eklenir, adı / sırası değiştirilir).</summary>
public sealed class AcquisitionChannelOption : MektupApp.Domain.Common.AggregateRoot
{
    public const int KeyMax = 20;
    public const int NameMax = 50;

    private AcquisitionChannelOption() { } // EF Core

    /// <summary>Üyelerde saklanan değişmez kod (ör. "Friend", "Instagram").</summary>
    public string Key { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    /// <summary>Pasif seçenek kayıt formunda gösterilmez; onu seçmiş üyeler etkilenmez.</summary>
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>"Arkadaş": referans no akışı buna bağlı.</summary>
    public bool IsFriend => Key == AcquisitionChannel.Friend;

    public static AcquisitionChannelOption Create(string key, string name, int sortOrder = 0, bool isActive = true)
    {
        if (!IsValidKey(key)) throw new MektupApp.Domain.Common.DomainException("Geçersiz seçenek kodu.");
        var o = new AcquisitionChannelOption { Key = key, CreatedAt = DateTime.UtcNow };
        o.Update(name, sortOrder, isActive);
        return o;
    }

    public void Update(string name, int sortOrder, bool isActive)
    {
        Name = MektupApp.Domain.Common.Guard.Required(name, "Seçenek adı", NameMax);
        if (sortOrder is < 0 or > 9999) throw new MektupApp.Domain.Common.DomainException("Sıra 0 ile 9999 arasında olmalıdır.");
        if (!isActive && IsFriend)
            throw new MektupApp.Domain.Common.DomainException("\"Arkadaş\" seçeneği referans no için gereklidir; pasife alınamaz.");
        SortOrder = sortOrder;
        IsActive = isActive;
        UpdatedAt = DateTime.UtcNow;
    }

    public static bool IsValidKey(string? key) =>
        !string.IsNullOrEmpty(key) && key.Length <= KeyMax && key.All(char.IsAsciiLetterOrDigit);

    /// <summary>
    /// Addan kod üretir: Türkçe harfler sadeleşir, harf/rakam dışı atılır ("TV / Gazete" → "TVGazete").
    /// Çakışma kontrolünü çağıran yapar.
    /// </summary>
    public static string KeyFromName(string name)
    {
        var map = new Dictionary<char, char> { ['ç'] = 'c', ['Ç'] = 'C', ['ğ'] = 'g', ['Ğ'] = 'G', ['ı'] = 'i', ['İ'] = 'I',
            ['ö'] = 'o', ['Ö'] = 'O', ['ş'] = 's', ['Ş'] = 'S', ['ü'] = 'u', ['Ü'] = 'U' };
        var chars = (name ?? "").Select(ch => map.TryGetValue(ch, out var m) ? m : ch).Where(char.IsAsciiLetterOrDigit).ToArray();
        var key = new string(chars);
        if (key.Length == 0) key = "Secenek";
        if (char.IsAsciiDigit(key[0])) key = "S" + key;
        return key.Length > KeyMax - 2 ? key[..(KeyMax - 2)] : key; // sona çakışma numarası eklenebilsin
    }
}

public interface IAcquisitionChannelRepository
{
    /// <summary>Sıraya, sonra ada göre.</summary>
    Task<IReadOnlyList<AcquisitionChannelOption>> ListAsync(bool activeOnly, CancellationToken ct = default);
    Task<AcquisitionChannelOption?> GetAsync(Guid id, CancellationToken ct = default);
    Task<AcquisitionChannelOption?> GetByKeyAsync(string key, CancellationToken ct = default);
    /// <summary>Bu seçeneği seçmiş üye ya da onay bekleyen kayıt var mı.</summary>
    Task<bool> IsUsedAsync(string key, CancellationToken ct = default);
    Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct = default);
    void Add(AcquisitionChannelOption option);
    void Remove(AcquisitionChannelOption option);
}

/// <summary>
/// Akılda kalıcı referans numarası: ad ve soyadın baş harfleri + 6 haneli sayı.
/// Örnek: "Ayşe Yılmaz" → AY482915. Türkçe harfler sadeleştirilir (Ş→S, İ→I …),
/// böylece kod her klavyeden yazılabilir.
/// </summary>
public static class ReferralCode
{
    public const int Length = 8;          // 2 harf + 6 rakam
    private const int DigitCount = 6;

    public static string Generate(string fullName)
    {
        var number = RandomNumberGenerator.GetInt32(100_000, 1_000_000); // baştaki 0 karışıklığı olmasın
        return Initials(fullName) + number.ToString(new string('0', DigitCount));
    }

    /// <summary>
    /// İlk ve son kelimenin baş harfleri ("Ali Veli Can" → AC). Tek kelimeyse ilk iki harf ("Cem" → CE).
    /// </summary>
    public static string Initials(string? fullName)
    {
        var words = ToAscii(fullName)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(char.IsAsciiLetter).ToArray()))
            .Where(w => w.Length > 0)
            .ToList();

        var initials = words.Count switch
        {
            0 => "XX",
            1 => (words[0] + "X")[..2],
            _ => $"{words[0][0]}{words[^1][0]}"
        };
        return initials.ToUpperInvariant();
    }

    /// <summary>Kullanıcının yazdığı kodu karşılaştırılabilir hale getirir (boşluk, küçük harf, Türkçe harf toleransı).</summary>
    public static string Normalize(string? code) =>
        ToAscii(code).Replace(" ", "").Replace("-", "").Trim().ToUpperInvariant();

    private static string ToAscii(string? text)
    {
        var sb = new StringBuilder((text ?? string.Empty).Length);
        foreach (var ch in text ?? string.Empty)
        {
            sb.Append(ch switch
            {
                'ç' or 'Ç' => 'C',
                'ğ' or 'Ğ' => 'G',
                'ı' or 'I' or 'i' or 'İ' => 'I',
                'ö' or 'Ö' => 'O',
                'ş' or 'Ş' => 'S',
                'ü' or 'Ü' => 'U',
                _ => ch
            });
        }
        return sb.ToString();
    }
}
