using MektupApp.Domain.Common;

namespace MektupApp.Domain.Letters;

/// <summary>
/// Mektubun postaya (PTT Kargo / APS şubesine) verilebileceği en erken gün: hafta içi son ödeme saatine
/// (varsayılan 16:00; Yönetim → SEO → Aynı gün teslim) kadar ödemesi tamamlanan mektup aynı gün, sonrakiler bir
/// sonraki iş günü verilir. Resmi tatiller hesaba katılmaz (müşteriye "tatile denk gelirse sonraki iş günü" notuyla gösterilir).
/// </summary>
public static class PostingSchedule
{
    public static readonly TimeOnly DefaultCutoff = new(16, 0);

    public static DateOnly EarliestPostingDate(TimeOnly cutoff) => EarliestPostingDate(TurkeyTime.Now, cutoff);

    /// <param name="turkeyNow">Türkiye saatiyle şimdiki an.</param>
    /// <param name="cutoff">Aynı gün postaya verilmek için son ödeme saati (verilmezse 16:00).</param>
    public static DateOnly EarliestPostingDate(DateTime turkeyNow, TimeOnly? cutoff = null)
    {
        var day = DateOnly.FromDateTime(turkeyNow);
        if (IsWorkday(day) && TimeOnly.FromDateTime(turkeyNow) < (cutoff ?? DefaultCutoff)) return day;
        do day = day.AddDays(1); while (!IsWorkday(day));
        return day;
    }

    /// <summary>Postaya verildikten sonra adrese ortalama teslim süresi (iş günü): aynı il 1, farklı il 2.</summary>
    public const int SameCityDeliveryDays = 1;
    public const int OtherCityDeliveryDays = 2;

    public static int DeliveryDays(string? senderCity, string? recipientCity) =>
        !string.IsNullOrWhiteSpace(senderCity) &&
        string.Equals(senderCity.Trim(), recipientCity?.Trim(), StringComparison.OrdinalIgnoreCase)
            ? SameCityDeliveryDays
            : OtherCityDeliveryDays;

    /// <summary>Tahmini teslim günü: postaya verildiği günden <paramref name="days"/> iş günü sonra.</summary>
    public static DateOnly EstimatedDelivery(DateOnly postingDate, int days)
    {
        var day = postingDate;
        for (var i = 0; i < days; i++)
            do day = day.AddDays(1); while (!IsWorkday(day));
        return day;
    }

    private static bool IsWorkday(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
}
