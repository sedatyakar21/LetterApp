using MektupApp.Application.Admin;
using MektupApp.Domain.Letters;
using MektupApp.Web.Areas.Admin.Controllers;

namespace MektupApp.Web.Tests;

public class DeliveredOrdersReportTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);

    private static DeliveredOrderRowDto Row(decimal collected, decimal points, decimal vat) =>
        new(Guid.NewGuid(), "SY1", "Gönderen", "Alıcı", DateTime.UtcNow, PaymentMethod.Card, collected, points, vat, 0.20m, false);

    [Fact]
    public void Net_excludes_vat_and_includes_part_paid_with_points()
    {
        var row = Row(collected: 300m, points: 60m, vat: 60m);
        Assert.Equal(360m, row.Total);
        Assert.Equal(300m, row.Net);
    }

    [Fact]
    public void Totals_sum_all_rows()
    {
        var report = new DeliveredOrdersReportDto(Today, Today, [Row(360m, 0, 60m), Row(120m, 0, 20m), Row(100m, 0, 0)]);
        Assert.Equal(500m, report.NetTotal);
        Assert.Equal(80m, report.VatTotal);
        Assert.Equal(580m, report.GrandTotal);
    }

    [Theory]
    [InlineData(null, null, "2026-12-01", "2026-12-21")]
    [InlineData("bozuk", "9999-12-31", "2026-12-01", "2026-12-21")]
    [InlineData("2026-11-05", "2026-11-20", "2026-11-05", "2026-11-20")]
    [InlineData("2026-11-20", "2026-11-05", "2026-11-05", "2026-11-20")]
    [InlineData(null, "2026-10-10", "2026-10-01", "2026-10-10")]
    public void Range_defaults_to_current_month_and_fixes_order(string? from, string? to, string start, string end)
    {
        var range = ReportsController.ResolveRange(from, to, Today);
        Assert.Equal((DateOnly.Parse(start), DateOnly.Parse(end)), range);
    }
}
