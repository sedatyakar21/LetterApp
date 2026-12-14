using System.Globalization;
using MektupApp.Application.Admin;
using MektupApp.Domain.Common;
using Microsoft.AspNetCore.Mvc;

namespace MektupApp.Web.Areas.Admin.Controllers;

public sealed record LogsViewModel(
    IReadOnlyList<DateOnly> Days, DateOnly Day, AppLogLevel Level, string? Query, AppLogPage Page);

/// <summary>Uygulama logları: günlük dosyalardan, varsayılan olarak bugünün uyarı ve hataları.</summary>
public class LogsController(IAppLogReader logs) : AdminControllerBase
{
    private const int MaxEntries = 500;

    public async Task<IActionResult> Index(string? day, AppLogLevel level = AppLogLevel.Warning, string? q = null, CancellationToken ct = default)
    {
        var days = logs.ListDays();
        var selected = DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : days.Count > 0 ? days[0] : DateOnly.FromDateTime(TurkeyTime.FromUtc(DateTime.UtcNow));
        if (!Enum.IsDefined(level)) level = AppLogLevel.Warning;
        var page = await logs.ReadAsync(selected, level, q, MaxEntries, ct);
        return View(new LogsViewModel(days, selected, level, q, page));
    }
}
