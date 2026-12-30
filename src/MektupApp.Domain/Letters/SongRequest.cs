using System.ComponentModel.DataAnnotations;
using MektupApp.Domain.Common;

namespace MektupApp.Domain.Letters;

/// <summary>
/// Mektuba eklenen radyo istek parçası (Ekstralar adımı): seçilen radyo ve yayın saati, şarkı ve ithaf mesajı.
/// Radyonun adı ve iletim anı seçim anındaki hâliyle saklanır (anlık kopya).
/// </summary>
public sealed record LetterSongRequest
{
    public const int SongMax = 80;
    public const int ArtistMax = 80;
    public const int MessageMax = 300;

    private LetterSongRequest() { } // EF Core

    public LetterSongRequest(Guid radioId, string radioName, string song, string? artist, string? message,
        DateTime airAtUtc, DateTime forwardAtUtc, string? programName = null)
    {
        if (radioId == Guid.Empty) throw new DomainException("İstek parça için radyo seçin.");
        RadioId = radioId;
        RadioName = Guard.Required(radioName, "Radyo adı", Radio.RadioStation.NameMax);
        ProgramName = Guard.Optional(programName?.Trim(), "Program adı", Radio.RadioProgram.NameMax);
        Song = Guard.Required(Clean(song), "Şarkı adı", SongMax);
        Artist = Guard.Optional(Clean(artist), "Sanatçı", ArtistMax);
        Message = Guard.Optional(message?.ReplaceLineEndings(" ").Trim(), "İthaf mesajı", MessageMax);
        AirAt = DateTime.SpecifyKind(airAtUtc, DateTimeKind.Utc);
        ForwardAt = DateTime.SpecifyKind(forwardAtUtc, DateTimeKind.Utc);
        if (ForwardAt > AirAt) throw new DomainException("İstek yayından önce iletilmelidir.");
    }

    public Guid RadioId { get; private init; }
    public string RadioName { get; private init; } = string.Empty;
    /// <summary>Seçilen yayının programı (anlık kopya).</summary>
    public string? ProgramName { get; private init; }
    /// <summary>"Radyo – Program" (program yoksa yalnızca radyo).</summary>
    public string RadioText => ProgramName is null ? RadioName : $"{RadioName} – {ProgramName}";
    public string Song { get; private init; } = string.Empty;
    public string? Artist { get; private init; }
    public string? Message { get; private init; }
    /// <summary>Seçilen yayın saati (UTC).</summary>
    public DateTime AirAt { get; private init; }
    /// <summary>İsteğin radyoya iletileceği an (UTC).</summary>
    public DateTime ForwardAt { get; private init; }

    /// <summary>"Şarkı – Sanatçı" (sanatçı yoksa yalnızca şarkı).</summary>
    public string SongText => Artist is null ? Song : $"{Song} – {Artist}";

    /// <summary>Aynı radyo ve yayın saati mi (iletim anı korunur).</summary>
    public bool SameSlot(Guid radioId, DateTime airAtUtc) => RadioId == radioId && AirAt == DateTime.SpecifyKind(airAtUtc, DateTimeKind.Utc);

    private static string? Clean(string? s) => s is null ? null : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public enum SongRequestStatus
{
    [Display(Name = "Yok")] None = 0,
    /// <summary>Yönetici onayı bekliyor (onaylanmadan iletilmez).</summary>
    [Display(Name = "Onay bekliyor")] Pending = 1,
    [Display(Name = "Radyoya iletildi")] Forwarded = 2,
    [Display(Name = "İletilemedi")] Failed = 3,
    /// <summary>Onaylandı: iletim saatinde radyoya gönderilir.</summary>
    [Display(Name = "Onaylandı")] Approved = 4,
    /// <summary>Yönetici uygun bulmadı: iletilmez (ücret iadesi yok).</summary>
    [Display(Name = "Reddedildi")] Rejected = 5
}
