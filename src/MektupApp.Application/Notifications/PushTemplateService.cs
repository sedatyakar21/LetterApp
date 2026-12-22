using MektupApp.Application.Abstractions;
using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

public sealed record PushTemplateDto(Guid Id, string Name, string Title, string Body, PushBroadcastScreen Screen);

/// <summary>Anlık bildirim şablonları: bildirim ekranında seçilip başlık / metin / ekran doldurulur.</summary>
public sealed class PushTemplateService(IPushTemplateRepository templates, IUnitOfWork unitOfWork)
{
    public const int MaxTemplates = 100;

    public async Task<IReadOnlyList<PushTemplateDto>> ListAsync(CancellationToken ct = default) =>
        (await templates.ListAsync(ct)).Select(t => new PushTemplateDto(t.Id, t.Name, t.Title, t.Body, t.Screen)).ToList();

    /// <summary>Aynı adda şablon varsa üzerine yazılır, yoksa yenisi eklenir. Şablonun kimliğini döner.</summary>
    public async Task<(Guid Id, bool Updated)> SaveAsync(string? name, string? title, string? body, PushBroadcastScreen screen,
        CancellationToken ct = default)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) throw new AppException("Şablon adı girin.");
        var existing = await templates.GetByNameAsync(trimmed, ct);
        if (existing is not null)
        {
            existing.Update(trimmed, title ?? "", body ?? "", screen);
            await unitOfWork.SaveChangesAsync(ct);
            return (existing.Id, true);
        }
        if ((await templates.ListAsync(ct)).Count >= MaxTemplates)
            throw new AppException($"En fazla {MaxTemplates} şablon kaydedilebilir; kullanmadıklarınızı silin.");
        var created = PushTemplate.Create(trimmed, title ?? "", body ?? "", screen);
        templates.Add(created);
        await unitOfWork.SaveChangesAsync(ct);
        return (created.Id, false);
    }

    public async Task<string> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var t = await templates.GetAsync(id, ct) ?? throw new AppException("Şablon bulunamadı.");
        templates.Remove(t);
        await unitOfWork.SaveChangesAsync(ct);
        return t.Name;
    }
}
