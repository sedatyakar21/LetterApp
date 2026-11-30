namespace MektupApp.Domain.Common;

/// <summary>
/// Türkiye saati. Türkiye 2016'dan beri yıl boyu UTC+3 kullanır; bu yüzden sunucunun saat dilimi listesine bağlı
/// kalınmaz ("Europe/Istanbul" eski Windows sunucularda, tzdata'sız Linux'ta bulunamaz).
/// </summary>
public static class TurkeyTime
{
    public static readonly TimeZoneInfo Zone =
        TimeZoneInfo.CreateCustomTimeZone("Turkey", TimeSpan.FromHours(3), "(UTC+03:00) Türkiye", "Türkiye");

    public static DateTime Now => FromUtc(DateTime.UtcNow);

    /// <summary>Veritabanındaki UTC zamanı (türü belirtilmemiş olabilir) Türkiye saatine çevirir.</summary>
    public static DateTime FromUtc(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>Ekranda gösterilecek Türkiye saati; sunucunun saat ayarından bağımsızdır (ToLocalTime yerine).</summary>
    public static DateTime ToTurkeyTime(this DateTime utc) => FromUtc(utc);

    public static DateTime ToUtc(DateTime turkeyLocal) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(turkeyLocal, DateTimeKind.Unspecified), Zone);
}
