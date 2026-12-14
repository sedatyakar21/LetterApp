using MektupApp.Application.Admin;
using MektupApp.Infrastructure.Logging;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MektupApp.Infrastructure.Tests;

public class FileLoggingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mektup-logs-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Writes_daily_json_lines_and_reader_filters_newest_first()
    {
        using (var provider = new FileLoggerProvider(_dir, retainDays: 30))
        {
            var log = provider.CreateLogger("MektupApp.Infrastructure.Payments.GarantiPaymentProvider");
            log.LogInformation("Ödeme başladı {Oid}", "SY1");
            log.LogWarning("Garanti imzası tutmadı {Oid}", "SY2");
            log.LogError(new InvalidOperationException("patladı"), "Bildirim işlenemedi {Oid}", "SY3");
        } // Dispose kuyruğu yazar

        var reader = new FileLogReader(_dir);
        var day = Assert.Single(reader.ListDays());

        var warnings = await reader.ReadAsync(day, AppLogLevel.Warning, null, 100);
        Assert.Equal(2, warnings.TotalMatches);
        Assert.Equal("Bildirim işlenemedi SY3", warnings.Entries[0].Message); // en yeni üstte
        Assert.Equal(AppLogLevel.Error, warnings.Entries[0].Level);
        Assert.Contains("patladı", warnings.Entries[0].Exception);
        Assert.Equal(AppLogLevel.Warning, warnings.Entries[1].Level);

        var all = await reader.ReadAsync(day, AppLogLevel.Information, "sy1", 100);
        Assert.Equal("Ödeme başladı SY1", Assert.Single(all.Entries).Message);

        var limited = await reader.ReadAsync(day, AppLogLevel.Information, null, 1);
        Assert.True(limited.Truncated);
        Assert.Equal(3, limited.TotalMatches);
        Assert.Equal("Bildirim işlenemedi SY3", Assert.Single(limited.Entries).Message);
    }

    [Fact]
    public void Old_files_are_deleted_after_retention()
    {
        Directory.CreateDirectory(_dir);
        var old = Path.Combine(_dir, "log-20200101.jsonl");
        var unrelated = Path.Combine(_dir, "notlar.txt");
        File.WriteAllText(old, "");
        File.WriteAllText(unrelated, "");

        using (var provider = new FileLoggerProvider(_dir, retainDays: 30))
            provider.CreateLogger("Test").LogWarning("tetikle");

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(unrelated));
    }

    [Fact]
    public async Task Missing_day_returns_empty_page() =>
        Assert.Empty((await new FileLogReader(_dir).ReadAsync(new DateOnly(2020, 1, 1), AppLogLevel.Warning, null, 10)).Entries);
}
