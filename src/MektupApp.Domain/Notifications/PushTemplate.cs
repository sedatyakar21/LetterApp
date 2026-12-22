using System.ComponentModel.DataAnnotations;
using MektupApp.Domain.Common;

namespace MektupApp.Domain.Notifications;

/// <summary>Bildirime dokununca mobil uygulamada açılacak ekran.</summary>
public enum PushBroadcastScreen
{
    [Display(Name = "Ana sayfa")] Home = 0,
    [Display(Name = "Kampanyalar")] Campaigns = 1,
    [Display(Name = "Mektuplarım")] Letters = 2,
    [Display(Name = "Puanlarım")] Points = 3
}

/// <summary>
/// Yönetimden elle gönderilen anlık bildirimler için hazır metin: bildirim ekranında seçilince başlık, metin ve
/// açılacak ekran doldurulur. Alıcılar şablona dahil değildir.
/// </summary>
public sealed class PushTemplate : AggregateRoot
{
    public const int NameMax = 60;
    /// <summary>Gönderim sınırlarıyla aynı (kilit ekranında kesilmeden görünen yaklaşık uzunluklar).</summary>
    public const int TitleMax = 65;
    public const int BodyMax = 240;

    private PushTemplate() { } // EF Core

    public string Name { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public PushBroadcastScreen Screen { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static PushTemplate Create(string name, string title, string body, PushBroadcastScreen screen)
    {
        var t = new PushTemplate();
        t.Update(name, title, body, screen);
        return t;
    }

    public void Update(string name, string title, string body, PushBroadcastScreen screen)
    {
        if (!Enum.IsDefined(screen)) throw new DomainException("Açılacak ekranı seçin.");
        Name = Guard.Required(name, "Şablon adı", NameMax);
        Title = Guard.Required(title, "Başlık", TitleMax);
        Body = Guard.Required(body?.Replace("\r\n", "\n"), "Metin", BodyMax);
        Screen = screen;
        UpdatedAt = DateTime.UtcNow;
    }
}

public interface IPushTemplateRepository
{
    /// <summary>Ada göre sıralı.</summary>
    Task<IReadOnlyList<PushTemplate>> ListAsync(CancellationToken ct = default);
    Task<PushTemplate?> GetAsync(Guid id, CancellationToken ct = default);
    Task<PushTemplate?> GetByNameAsync(string name, CancellationToken ct = default);
    void Add(PushTemplate template);
    void Remove(PushTemplate template);
}
