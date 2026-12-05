using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class PostingScheduleTests
{
    [Theory]
    [InlineData("2026-12-07 09:00", "2026-12-07")] // Pazartesi, 16:00 öncesi: aynı gün
    [InlineData("2026-12-07 15:59", "2026-12-07")]
    [InlineData("2026-12-07 16:00", "2026-12-08")] // 16:00 ve sonrası: ertesi iş günü
    [InlineData("2026-12-11 17:30", "2026-12-14")] // Cuma akşamı: Pazartesi
    [InlineData("2026-12-12 10:00", "2026-12-14")] // Cumartesi: Pazartesi
    [InlineData("2026-12-13 10:00", "2026-12-14")] // Pazar: Pazartesi
    public void Earliest_posting_date_follows_cutoff_and_workdays(string now, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), PostingSchedule.EarliestPostingDate(DateTime.Parse(now)));

    [Theory]
    [InlineData("2026-12-07", 2, "2026-12-09")] // Pazartesi + 2 iş günü: Çarşamba
    [InlineData("2026-12-10", 2, "2026-12-14")] // Perşembe + 2: hafta sonu atlanır, Pazartesi
    [InlineData("2026-12-11", 1, "2026-12-14")] // Cuma + 1: Pazartesi
    public void Delivery_estimate_counts_workdays(string posting, int days, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), PostingSchedule.EstimatedDelivery(DateOnly.Parse(posting), days));

    [Theory]
    [InlineData("İstanbul", "İstanbul", 1)]
    [InlineData("İstanbul", "Ankara", 2)]
    [InlineData(null, "Ankara", 2)]
    public void Delivery_days_depend_on_same_city(string? sender, string? recipient, int days) =>
        Assert.Equal(days, PostingSchedule.DeliveryDays(sender, recipient));
}