using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

public enum PushBroadcastTarget
{
    [Display(Name = "Uygulamayı kullanan tüm üyeler")] All = 0,
    [Display(Name = "Seçilen üyeler")] Selected = 1
}

/// <summary>Bildirime dokununca mobil uygulamada açılacak ekran.</summary>
public enum PushBroadcastScreen
{
    [Display(Name = "Ana sayfa")] Home = 0,
    [Display(Name = "Kampanyalar")] Campaigns = 1,
    [Display(Name = "Mektuplarım")] Letters = 2,
    [Display(Name = "Puanlarım")] Points = 3
}

/// <param name="Emails">Seçilen üyeler: e-posta adresleri (virgül, noktalı virgül, boşluk ya da satır başıyla ayrılır).</param>
public sealed record PushBroadcastCommand(string? Title, string? Body, PushBroadcastTarget Target, string? Emails, PushBroadcastScreen Screen);

/// <param name="Customers">Bildirimin gideceği üye sayısı.</param>
/// <param name="Devices">Bildirimin gideceği cihaz sayısı (üye başına birden fazla olabilir).</param>
/// <param name="UnknownEmails">Kayıtlı (ya da etkin) üye bulunamayan adresler.</param>
/// <param name="NoDeviceEmails">Üye var ama mobil uygulamada bildirime açık cihazı yok.</param>
public sealed record PushBroadcastSummary(int Customers, int Devices, IReadOnlyList<string> UnknownEmails, IReadOnlyList<string> NoDeviceEmails);

/// <summary>
/// Yönetimden elle anlık bildirim (duyuru): tüm üyelere ya da seçilen üyelere. Önce <see cref="PrepareAsync"/> ile kaç
/// üyeye / cihaza gideceği gösterilir, yönetici onaylayınca <see cref="SendAsync"/> her cihaz için kuyruğa ekler.
/// Engellenmiş üyelere gönderilmez.
/// </summary>
public sealed class PushBroadcastService(
    INotificationRepository notifications,
    IPushDeviceRepository devices,
    ICustomerRepository customers,
    IUnitOfWork unitOfWork)
{
    /// <summary>Kilit ekranında kesilmeden görünen yaklaşık uzunluklar.</summary>
    public const int TitleMax = 65;
    public const int BodyMax = 240;
    public const int MaxEmails = 200;

    public Task<(int Customers, int Devices)> GetAudienceAsync(CancellationToken ct = default) => devices.CountActiveAsync(ct);

    public async Task<PushBroadcastSummary> PrepareAsync(PushBroadcastCommand command, CancellationToken ct = default) =>
        (await ResolveAsync(command, ct)).Summary;

    public async Task<PushBroadcastSummary> SendAsync(PushBroadcastCommand command, CancellationToken ct = default)
    {
        var (targets, summary, title, body) = await ResolveAsync(command, ct);
        if (targets.Count == 0) throw new AppException("Bildirimin gönderilebileceği cihaz yok.");
        var data = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["type"] = NotificationType.Announcement.ToString(),
            ["screen"] = ScreenKey(command.Screen)
        });
        foreach (var d in targets)
            notifications.Add(Notification.Push(d.CustomerId, NotificationType.Announcement, d.Token, title, body, data));
        await unitOfWork.SaveChangesAsync(ct);
        return summary;
    }

    /// <summary>Mobil uygulamanın tanıdığı ekran adı (bildirim verisindeki "screen").</summary>
    public static string ScreenKey(PushBroadcastScreen screen) => screen switch
    {
        PushBroadcastScreen.Campaigns => "campaigns",
        PushBroadcastScreen.Letters => "letters",
        PushBroadcastScreen.Points => "points",
        _ => "home"
    };

    /// <summary>Virgül, noktalı virgül, boşluk ya da satır başıyla ayrılmış adresler (tekrarlar bir kez).</summary>
    public static IReadOnlyList<string> SplitEmails(string? text) =>
        (text ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private async Task<(IReadOnlyList<PushDevice> Targets, PushBroadcastSummary Summary, string Title, string Body)> ResolveAsync(
        PushBroadcastCommand command, CancellationToken ct)
    {
        var title = command.Title?.Trim() ?? "";
        var body = command.Body?.Trim() ?? "";
        if (title.Length == 0) throw new AppException("Başlık girin.");
        if (title.Length > TitleMax) throw new AppException($"Başlık en fazla {TitleMax} karakter olabilir.");
        if (body.Length == 0) throw new AppException("Bildirim metnini girin.");
        if (body.Length > BodyMax) throw new AppException($"Bildirim metni en fazla {BodyMax} karakter olabilir.");
        if (!Enum.IsDefined(command.Screen)) throw new AppException("Açılacak ekranı seçin.");

        if (command.Target == PushBroadcastTarget.All)
        {
            var all = await devices.ListForActiveCustomersAsync(null, ct);
            return (all, new PushBroadcastSummary(all.Select(d => d.CustomerId).Distinct().Count(), all.Count, [], []), title, body);
        }

        var emails = SplitEmails(command.Emails);
        if (emails.Count == 0) throw new AppException("En az bir üyenin e-posta adresini girin.");
        if (emails.Count > MaxEmails) throw new AppException($"Tek seferde en fazla {MaxEmails} üye seçilebilir.");

        var unknown = new List<string>();
        var found = new List<(string Email, Guid Id)>();
        foreach (var e in emails)
        {
            Customer? customer = null;
            try { customer = await customers.GetByEmailAsync(new Email(e), ct); }
            catch (DomainException) { }
            if (customer is { IsActive: true }) found.Add((e, customer.Id));
            else unknown.Add(e);
        }

        var targets = found.Count == 0
            ? []
            : await devices.ListForActiveCustomersAsync(found.Select(f => f.Id).Distinct().ToList(), ct);
        var withDevice = targets.Select(d => d.CustomerId).ToHashSet();
        var noDevice = found.Where(f => !withDevice.Contains(f.Id)).Select(f => f.Email).ToList();
        return (targets, new PushBroadcastSummary(withDevice.Count, targets.Count, unknown, noDevice), title, body);
    }
}
