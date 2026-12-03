using MektupApp.Application.Abstractions;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Notifications;

namespace MektupApp.Application.Notifications;

public sealed record EmailTemplateRowDto(EmailTemplateKey Key, string Group, string Name, string Description, string Subject,
    bool IsCustomized, DateTime? UpdatedAt, string? UpdatedBy);

public sealed record EmailTemplateEditDto(EmailTemplateDefinition Definition, EmailTemplateText Text, bool IsCustomized,
    DateTime? UpdatedAt, string? UpdatedBy);

/// <summary>Yönetim → E-posta Şablonları: listeleme, düzenleme, önizleme, varsayılana dönme, test gönderimi.</summary>
public sealed class EmailTemplateService(
    IEmailTemplateRepository repository,
    IEmailTemplateOverrides overrides,
    NotificationTemplates templates,
    INotificationRepository notifications,
    IUnitOfWork unitOfWork)
{
    public async Task<IReadOnlyList<EmailTemplateRowDto>> ListAsync(CancellationToken ct = default)
    {
        var saved = (await repository.ListAsync(ct)).ToDictionary(t => t.Key);
        return EmailTemplateCatalog.All.Select(d => saved.TryGetValue(d.Key, out var t)
            ? new EmailTemplateRowDto(d.Key, d.Group, d.Name, d.Description, t.Subject, true, t.UpdatedAt, t.UpdatedBy)
            : new EmailTemplateRowDto(d.Key, d.Group, d.Name, d.Description, d.Default.Subject, false, null, null)).ToList();
    }

    public async Task<EmailTemplateEditDto> GetAsync(EmailTemplateKey key, CancellationToken ct = default)
    {
        var definition = Definition(key);
        var t = await repository.GetAsync(key, ct);
        return t is null
            ? new EmailTemplateEditDto(definition, definition.Default, false, null, null)
            : new EmailTemplateEditDto(definition, new EmailTemplateText(t.Subject, t.Heading, t.Body, t.ButtonText), true, t.UpdatedAt, t.UpdatedBy);
    }

    public async Task SaveAsync(EmailTemplateKey key, EmailTemplateText text, string updatedBy, CancellationToken ct = default)
    {
        var definition = Definition(key);
        Validate(definition, text);
        var t = await repository.GetAsync(key, ct);
        try
        {
            if (t is null) repository.Add(EmailTemplate.Create(key, text.Subject, text.Heading, text.Body, text.ButtonText, updatedBy));
            else t.Update(text.Subject, text.Heading, text.Body, text.ButtonText, updatedBy);
        }
        catch (DomainException ex) { throw new AppException(ex.Message); }
        await unitOfWork.SaveChangesAsync(ct);
        overrides.Invalidate();
    }

    /// <summary>Düzenlemeyi siler; e-posta yeniden varsayılan metinle gider.</summary>
    public async Task ResetAsync(EmailTemplateKey key, CancellationToken ct = default)
    {
        Definition(key);
        if (await repository.GetAsync(key, ct) is { } t)
        {
            repository.Remove(t);
            await unitOfWork.SaveChangesAsync(ct);
        }
        overrides.Invalidate();
    }

    /// <summary>Kaydetmeden önizleme (örnek değerlerle). Geçersiz yer tutucu varsa hata verir.</summary>
    public NotificationContent Preview(EmailTemplateKey key, EmailTemplateText text)
    {
        var definition = Definition(key);
        Validate(definition, text);
        return templates.Preview(key, text);
    }

    /// <summary>Formdaki metni örnek değerlerle verilen adrese gönderir (kuyruğa ekler).</summary>
    public async Task SendTestAsync(EmailTemplateKey key, EmailTemplateText text, string recipient, CancellationToken ct = default)
    {
        var content = Preview(key, text);
        Email address;
        try { address = new Email(recipient); }
        catch (DomainException ex) { throw new AppException(ex.Message); }
        notifications.Add(Notification.Email(null, NotificationType.None, address.Value, "[Test] " + content.EmailSubject,
            content.EmailText, content.EmailHtml));
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static EmailTemplateDefinition Definition(EmailTemplateKey key) =>
        EmailTemplateCatalog.All.FirstOrDefault(d => d.Key == key) ?? throw new AppException("Şablon bulunamadı.");

    /// <summary>Alanlar dolu olmalı ve yalnızca bu şablonun yer tutucuları kullanılmalı (yazım hatası e-postada "{Add}" diye görünmesin).</summary>
    private static void Validate(EmailTemplateDefinition definition, EmailTemplateText text)
    {
        if (string.IsNullOrWhiteSpace(text.Subject) || string.IsNullOrWhiteSpace(text.Heading)
            || string.IsNullOrWhiteSpace(text.Body) || string.IsNullOrWhiteSpace(text.ButtonText))
            throw new AppException("Konu, başlık, metin ve buton yazısı boş bırakılamaz.");

        var allowed = definition.Placeholders.Concat(EmailTemplateCatalog.Common).Select(p => p.Name).ToHashSet();
        var unknown = new[] { text.Subject, text.Heading, text.Body, text.ButtonText }
            .SelectMany(s => NotificationTemplates.PlaceholderPattern().Matches(s).Select(m => m.Groups[1].Value))
            .Where(n => !allowed.Contains(n)).Distinct().ToList();
        if (unknown.Count > 0)
            throw new AppException($"Bu şablonda kullanılamayan yer tutucu: {string.Join(", ", unknown.Select(n => "{" + n + "}"))}. " +
                                   $"Kullanılabilenler: {string.Join(", ", allowed.Select(n => "{" + n + "}"))}");
    }
}
