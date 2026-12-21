using System.Globalization;
using MektupApp.Application.Admin;
using MektupApp.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

/// <summary>Raporlar: tarih aralığında teslim edilen siparişler (KDV hariç tutar, KDV ve toplamlar).</summary>
public class ReportsController(IAdminQueries queries) : AdminControllerBase
{
    public async Task<IActionResult> Index(string? from, string? to, CancellationToken ct = default)
    {
        var (start, end) = ResolveRange(from, to, DateOnly.FromDateTime(TurkeyTime.Now));
        return View(await queries.GetDeliveredOrdersAsync(start, end, ct));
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
