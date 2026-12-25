using System.Globalization;
using MektupApp.Application.Admin;
using MektupApp.Application.Expenses;
using MektupApp.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

/// <param name="Expenses">Aynı tarih aralığında girilen giderlerin toplamları.</param>
public sealed record ReportsViewModel(DeliveredOrdersReportDto Orders, AmountTotals Expenses)
{
    /// <summary>Gelir: test modunda alınmayan teslim edilmiş siparişler.</summary>
    public AmountTotals Revenue
    {
        get
        {
            var real = Orders.Rows.Where(r => !r.IsTest).ToList();
            return new AmountTotals(real.Sum(r => r.Net), real.Sum(r => r.VatAmount), real.Sum(r => r.Total));
        }
    }

    public AmountTotals Profit => Revenue.Minus(Expenses);
}

/// <summary>Raporlar: tarih aralığında teslim edilen siparişler (KDV hariç tutar, KDV ve toplamlar) ve gelir - gider özeti.</summary>
public class ReportsController(IAdminQueries queries, ExpenseService expenses) : AdminControllerBase
{
    public async Task<IActionResult> Index(string? from, string? to, CancellationToken ct = default)
    {
        var (start, end) = ResolveRange(from, to, DateOnly.FromDateTime(TurkeyTime.Now));
        return View(new ReportsViewModel(await queries.GetDeliveredOrdersAsync(start, end, ct), await expenses.GetTotalsAsync(start, end, ct)));
    }

    /// <summary>Boş / geçersiz tarihlerde içinde bulunulan ay (bugüne kadar); ters girilen aralık düzeltilir.</summary>
    public static (DateOnly From, DateOnly To) ResolveRange(string? from, string? to, DateOnly today)
    {
        var end = Parse(to) ?? today;
        var start = Parse(from) ?? new DateOnly(end.Year, end.Month, 1);
        return start <= end ? (start, end) : (end, start);
    }

    private static DateOnly? Parse(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
        && d.Year is >= 2000 and <= 2100 ? d : null;
}
