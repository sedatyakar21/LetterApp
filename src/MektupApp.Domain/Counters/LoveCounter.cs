using MektupApp.Domain.Common;

namespace MektupApp.Domain.Counters;

/// <summary>Sayaç türü: bir tarihten bu yana geçen süre ("Sensiz 120 gün geçti") veya bir tarihe kalan süre ("Kavuşmamıza 45 gün kaldı").</summary>
public enum CounterMode { Since = 0, Until = 1 }

/// <summary>
/// Üyenin özlem sayacı (üye başına bir tane): tarih, tür, üst / alt yazı ve emojiler, isteğe bağlı arka plan fotoğrafı.
/// Web sitesinde ve mobil uygulamada aynı sayaç görünür.
/// </summary>
public sealed class LoveCounter : AggregateRoot
{
    public const int TextMax = 30;
    /// <summary>Birleşik emojiler (aile, bayrak, ten rengi) birden çok karakter tutar.</summary>
    public const int EmojiMax = 16;
    public static readonly DateTime MinDate = new(1950, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime MaxDate = new(2101, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private LoveCounter() { } // EF Core

    public static LoveCounter Create(Guid customerId, DateTime date, CounterMode mode,
        string? topText, string? bottomText, string? topEmoji, string? bottomEmoji, DateTime now)
    {
        if (customerId == Guid.Empty) throw new DomainException("Üye belirtilmelidir.");
        var counter = new LoveCounter { CustomerId = customerId, CreatedAt = now };
        counter.Update(date, mode, topText, bottomText, topEmoji, bottomEmoji, now);
        return counter;
    }

    public Guid CustomerId { get; private set; }
    /// <summary>Sayılan an (UTC).</summary>
    public DateTime Date { get; private set; }
    public CounterMode Mode { get; private set; }
    public string? TopText { get; private set; }
    public string? BottomText { get; private set; }
    public string? TopEmoji { get; private set; }
    public string? BottomEmoji { get; private set; }
    /// <summary>Arka plan fotoğrafının dosya anahtarı (yoksa site renkleri kullanılır).</summary>
    public string? ImageKey { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public void Update(DateTime date, CounterMode mode, string? topText, string? bottomText, string? topEmoji, string? bottomEmoji, DateTime now)
    {
        if (!Enum.IsDefined(mode)) throw new DomainException("Sayaç türü geçersiz.");
        var utc = date.Kind == DateTimeKind.Local ? date.ToUniversalTime() : DateTime.SpecifyKind(date, DateTimeKind.Utc);
        if (utc < MinDate || utc >= MaxDate) throw new DomainException("Sayaç tarihi 1950 ile 2100 arasında olmalıdır.");

        var top = Guard.Optional(topText, "Üst yazı", TextMax);
        var bottom = Guard.Optional(bottomText, "Alt yazı", TextMax);
        var topEmo = Guard.Optional(topEmoji, "Üst emoji", EmojiMax);
        var bottomEmo = Guard.Optional(bottomEmoji, "Alt emoji", EmojiMax);
        if (top is null && bottom is null && topEmo is null && bottomEmo is null)
            throw new DomainException("Sayaca en az bir yazı veya emoji ekleyin.");

        Date = utc;
        Mode = mode;
        TopText = top;
        BottomText = bottom;
        TopEmoji = topEmo;
        BottomEmoji = bottomEmo;
        UpdatedAt = now;
    }

    /// <summary>Arka plan fotoğrafını değiştirir veya kaldırır (<paramref name="key"/> null).</summary>
    /// <returns>Silinmesi gereken eski fotoğrafın anahtarı.</returns>
    public string? SetImage(string? key, DateTime now)
    {
        var old = ImageKey;
        if (old == key) return null;
        ImageKey = key;
        UpdatedAt = now;
        return old;
    }
}

public interface ILoveCounterRepository
{
    Task<LoveCounter?> GetByCustomerAsync(Guid customerId, CancellationToken ct = default);
    void Add(LoveCounter counter);
    void Remove(LoveCounter counter);
}
