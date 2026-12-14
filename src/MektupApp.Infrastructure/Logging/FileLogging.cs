using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MektupApp.Application.Admin;
using MektupApp.Domain.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MektupApp.Infrastructure.Logging;

/// <summary>Dosya loglarının ayarları ("Logging:File" bölümü).</summary>
public sealed class FileLogOptions
{
    /// <summary>Log klasörü; göreli yol uygulama klasörüne göre çözülür.</summary>
    public string Path { get; set; } = "App_Data/logs";
    /// <summary>Kaç günlük log saklanır; eskileri silinir.</summary>
    public int RetainDays { get; set; } = 30;

    internal string Directory(string contentRoot) =>
        System.IO.Path.IsPathRooted(Path) ? Path : System.IO.Path.Combine(contentRoot, Path);
}

/// <summary>
/// Her gün ayrı dosyaya (log-yyyyMMdd.jsonl, Türkiye saatiyle) satır başına bir JSON kayıt yazan loglayıcı.
/// Kayıtlar kuyruğa alınır, arka planda topluca yazılır (istek beklemez). Dosya her yazımda açılıp kapatılır:
/// IIS uygulama havuzu yeniden başlarken eski ve yeni süreç aynı dosyaya güvenle ekleyebilir.
/// Hangi seviyelerin yazılacağı "Logging:LogLevel" (ya da "Logging:File:LogLevel") ayarından gelir.
/// </summary>
[ProviderAlias("File")]
public sealed class FileLoggerProvider : ILoggerProvider
{
    internal const string FilePrefix = "log-";
    internal const string FileExtension = ".jsonl";
    private const int MaxQueue = 10_000;

    private readonly string _directory;
    private readonly int _retainDays;
    private readonly BlockingCollection<FileLogEntry> _queue = new(MaxQueue);
    private readonly Thread _writer;
    private DateOnly _cleanedOn;

    public FileLoggerProvider(string directory, int retainDays)
    {
        _directory = directory;
        _retainDays = Math.Max(1, retainDays);
        // Klasör oluşturulamasa (yazma izni yok) da uygulama açılsın; yazım hataları sessizce geçilir.
        try { System.IO.Directory.CreateDirectory(_directory); } catch (Exception) { }
        _writer = new Thread(WriteLoop) { IsBackground = true, Name = "FileLogger" };
        _writer.Start();
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName, this);

    internal void Enqueue(FileLogEntry entry)
    {
        // Kuyruk doluysa (disk takıldı vb.) kayıt düşer; uygulama yavaşlamasın.
        if (!_queue.IsAddingCompleted) _queue.TryAdd(entry);
    }

    private void WriteLoop()
    {
        var batch = new List<FileLogEntry>();
        foreach (var first in _queue.GetConsumingEnumerable())
        {
            batch.Add(first);
            while (batch.Count < 500 && _queue.TryTake(out var next)) batch.Add(next);
            try { Write(batch); } catch { /* log yazılamadı: uygulamayı etkilemesin */ }
            batch.Clear();
        }
    }

    private void Write(List<FileLogEntry> batch)
    {
        foreach (var group in batch.GroupBy(e => DayOf(e.Time)))
        {
            var path = System.IO.Path.Combine(_directory, FileName(group.Key));
            var sb = new StringBuilder();
            foreach (var e in group) sb.Append(JsonSerializer.Serialize(e, FileLogEntry.Json)).Append('\n');
            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                    fs.Write(bytes);
                    break;
                }
                catch (IOException) when (attempt < 5) { Thread.Sleep(50); }
            }
            Cleanup(group.Key);
        }
    }

    /// <summary>Günde bir kez: saklama süresini aşan log dosyalarını siler.</summary>
    private void Cleanup(DateOnly today)
    {
        if (_cleanedOn == today) return;
        _cleanedOn = today;
        var oldest = today.AddDays(-(_retainDays - 1));
        foreach (var file in System.IO.Directory.EnumerateFiles(_directory, FilePrefix + "*" + FileExtension))
            if (ParseDay(System.IO.Path.GetFileName(file)) is { } day && day < oldest)
                try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    internal static DateOnly DayOf(DateTimeOffset time) => DateOnly.FromDateTime(TurkeyTime.FromUtc(time.UtcDateTime));
    internal static string FileName(DateOnly day) => FilePrefix + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + FileExtension;

    internal static DateOnly? ParseDay(string fileName) =>
        fileName.StartsWith(FilePrefix, StringComparison.Ordinal) && fileName.EndsWith(FileExtension, StringComparison.Ordinal)
        && DateOnly.TryParseExact(fileName[FilePrefix.Length..^FileExtension.Length], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d : null;

    public void Dispose()
    {
        // Kapanırken kuyruktakiler yazılsın (en fazla birkaç saniye beklenir).
        _queue.CompleteAdding();
        _writer.Join(TimeSpan.FromSeconds(3));
    }

    private sealed class FileLogger(string category, FileLoggerProvider provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            provider.Enqueue(new FileLogEntry(DateTimeOffset.UtcNow, FileLogEntry.LevelCode(logLevel), category,
                formatter(state, exception), exception?.ToString()));
        }
    }
}

/// <summary>Log dosyasındaki bir satır.</summary>
internal sealed record FileLogEntry(DateTimeOffset Time, string Level, string Category, string Message, string? Exception)
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    internal static string LevelCode(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        _ => "CRT"
    };
}

/// <summary>Yönetim panelindeki "Loglar" ekranı için log dosyalarını okur.</summary>
internal sealed class FileLogReader(string directory) : IAppLogReader
{
    public IReadOnlyList<DateOnly> ListDays() =>
        !Directory.Exists(directory) ? [] :
        Directory.EnumerateFiles(directory, FileLoggerProvider.FilePrefix + "*" + FileLoggerProvider.FileExtension)
            .Select(f => FileLoggerProvider.ParseDay(Path.GetFileName(f)))
            .OfType<DateOnly>()
            .OrderByDescending(d => d)
            .ToList();

    public async Task<AppLogPage> ReadAsync(DateOnly day, AppLogLevel minLevel, string? query, int max, CancellationToken ct = default)
    {
        var path = Path.Combine(directory, FileLoggerProvider.FileName(day));
        if (!File.Exists(path)) return new AppLogPage([], 0, false);

        var matches = new List<AppLogEntryDto>();
        var total = 0;
        query = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
        // Yazıcı dosyayı kısa süre tutar; okurken paylaşımlı açılır.
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs, Encoding.UTF8);
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Length == 0) continue;
            FileLogEntry? e;
            try { e = JsonSerializer.Deserialize<FileLogEntry>(line, FileLogEntry.Json); }
            catch (JsonException) { continue; } // yarım kalmış satır
            if (e is null) continue;
            var level = ParseLevel(e.Level);
            if (level < minLevel) continue;
            if (query is not null
                && !e.Message.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !e.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !(e.Exception?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
                continue;
            total++;
            matches.Add(new AppLogEntryDto(e.Time, level, e.Category, e.Message, e.Exception));
            // Yalnızca en yeni "max" kayıt tutulur.
            if (matches.Count > max) matches.RemoveAt(0);
        }
        matches.Reverse();
        return new AppLogPage(matches, total, total > matches.Count);
    }

    private static AppLogLevel ParseLevel(string code) => code switch
    {
        "TRC" or "DBG" => AppLogLevel.Debug,
        "INF" => AppLogLevel.Information,
        "WRN" => AppLogLevel.Warning,
        "ERR" => AppLogLevel.Error,
        _ => AppLogLevel.Critical
    };
}

public static class FileLoggingExtensions
{
    /// <summary>Günlük log dosyalarını ve yönetimdeki log okuyucusunu ekler.</summary>
    public static ILoggingBuilder AddDailyFileLogs(this ILoggingBuilder logging, IConfiguration config, string contentRoot)
    {
        var options = config.GetSection("Logging:File").Get<FileLogOptions>() ?? new FileLogOptions();
        var directory = options.Directory(contentRoot);
        logging.AddProvider(new FileLoggerProvider(directory, options.RetainDays));
        logging.Services.AddSingleton<IAppLogReader>(new FileLogReader(directory));
        return logging;
    }
}
