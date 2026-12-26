using System.Globalization;
using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Application.Expenses;
using MektupApp.Application.Payments;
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

/// <summary>Raporlar sayfasındaki raporlar; adresteki ?rapor= değeri ve başlığı.</summary>
public enum ReportKind { Delivered, Payments }

/// <summary>Seçilen rapor ve tarih aralığı; yalnızca seçilen raporun verisi doludur.</summary>
public sealed record ReportsPageViewModel(ReportKind Kind, DateOnly From, DateOnly To, ReportsViewModel? Delivered, PaymentsReportDto? Payments)
{
    public static readonly IReadOnlyList<(ReportKind Kind, string Slug, string Icon, string Title, string Hint)> All =
    [
        (ReportKind.Delivered, "teslim-edilen-siparisler", "📦", "Teslim edilen siparişler", "Teslim tarihine göre siparişler ve gelir – gider özeti"),
        (ReportKind.Payments, "odemeler", "💳", "Ödemeleri göster", "Ödeme tarihine göre tahsilatlar ve fatura durumu")
    ];

    public static string SlugOf(ReportKind kind) => All.First(r => r.Kind == kind).Slug;
    public static string TitleOf(ReportKind kind) => All.First(r => r.Kind == kind).Title;

    /// <summary>Bilinmeyen / boş değerde teslim edilen siparişler raporu.</summary>
    public static ReportKind Parse(string? slug)
    {
        foreach (var r in All)
            if (string.Equals(r.Slug, slug, StringComparison.OrdinalIgnoreCase)) return r.Kind;
        return ReportKind.Delivered;
    }

    /// <summary>Fatura filtresi: "kesildi" / "kesilmedi"; diğer her değer tümü.</summary>
    public static bool? ParseInvoice(string? value) => value switch
    {
        "kesildi" => true,
        "kesilmedi" => false,
        _ => null
    };
}

/// <summary>
/// Raporlar: teslim edilen siparişler (KDV hariç tutar, KDV, toplamlar, gelir – gider özeti) ve
/// ödemeler (tahsilatlar, fatura kesildi işareti; tek tek veya toplu güncellenir).
/// </summary>
public class ReportsController(IAdminQueries queries, ExpenseService expenses, PaymentInvoiceService invoices) : AdminControllerBase
{
    public async Task<IActionResult> Index(string? rapor, string? from, string? to, string? fatura, CancellationToken ct = default)
    {
        var kind = ReportsPageViewModel.Parse(rapor);
        var (start, end) = ResolveRange(from, to, DateOnly.FromDateTime(TurkeyTime.Now));
        var vm = kind switch
        {
            ReportKind.Payments => new ReportsPageViewModel(kind, start, end, null,
                await queries.GetPaymentsAsync(start, end, ReportsPageViewModel.ParseInvoice(fatura), ct)),
            _ => new ReportsPageViewModel(kind, start, end,
                new ReportsViewModel(await queries.GetDeliveredOrdersAsync(start, end, ct), await expenses.GetTotalsAsync(start, end, ct)), null)
        };
        return View(vm);
    }

    /// <summary>
    /// Seçilen ödemelerin "fatura kesildi" işaretini değiştirir. Satırdaki anahtar fetch ile çağırır (JSON döner);
    /// toplu işlem formu ise sayfaya geri döner.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetInvoice(Guid[]? ids, bool issued, CancellationToken ct = default)
    {
        var ajax = Request.Headers.XRequestedWith == "fetch";
        try
        {
            var changed = await invoices.SetInvoiceIssuedAsync(ids ?? [], issued, ct);
            if (ajax) return Json(new { ok = true, changed });
            var message = changed == 0
                ? "Değişiklik yok: seçilen ödemeler zaten bu durumda."
                : $"{changed} ödeme \"fatura {(issued ? "kesildi" : "kesilmedi")}\" olarak işaretlendi.";
            return BackWith(message, Url.Action(nameof(Index), new { rapor = ReportsPageViewModel.SlugOf(ReportKind.Payments) })!);
        }
        catch (AppException ex)
        {
            if (ajax) return BadRequest(new { ok = false, error = ex.Message });
            TempData["Error"] = ex.Message;
            var referer = Request.Headers.Referer.ToString();
            return Uri.TryCreate(referer, UriKind.Absolute, out var uri) && uri.Host == Request.Host.Host
                ? Redirect(uri.PathAndQuery)
                : RedirectToAction(nameof(Index), new { rapor = ReportsPageViewModel.SlugOf(ReportKind.Payments) });
        }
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
