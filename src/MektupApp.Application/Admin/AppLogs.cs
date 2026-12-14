namespace MektupApp.Application.Admin;

/// <summary>Yönetimdeki log ekranında süzme seviyesi (seçilen ve üstü gösterilir).</summary>
public enum AppLogLevel { Debug = 1, Information = 2, Warning = 3, Error = 4, Critical = 5 }

public sealed record AppLogEntryDto(DateTimeOffset Time, AppLogLevel Level, string Category, string Message, string? Exception);

/// <param name="Entries">Eşleşen kayıtların en yenileri (yeniden eskiye).</param>
/// <param name="TotalMatches">O gün süzgece uyan toplam kayıt.</param>
/// <param name="Truncated">Daha eski eşleşen kayıtlar gösterilmedi.</param>
public sealed record AppLogPage(IReadOnlyList<AppLogEntryDto> Entries, int TotalMatches, bool Truncated);

/// <summary>Uygulamanın günlük log dosyalarını okur (yalnızca yönetim paneli).</summary>
public interface IAppLogReader
{
    /// <summary>Log dosyası olan günler, yeniden eskiye.</summary>
    IReadOnlyList<DateOnly> ListDays();

    Task<AppLogPage> ReadAsync(DateOnly day, AppLogLevel minLevel, string? query, int max, CancellationToken ct = default);
}
