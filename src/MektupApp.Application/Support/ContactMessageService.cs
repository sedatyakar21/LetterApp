using System.Net;
using MektupApp.Application.Abstractions;
using MektupApp.Domain.Support;
using Microsoft.Extensions.Logging;

namespace MektupApp.Application.Support;

public sealed record ContactMessageDto(
    Guid Id, string Name, string Email, string? Phone, ContactTopic Topic, string Body, Guid? CustomerId,
    DateTime CreatedAt, DateTime? ResolvedAt, string? Note)
{
    public bool IsResolved => ResolvedAt is not null;
}

public sealed record SendContactMessageCommand(string Name, string Email, string? Phone, ContactTopic Topic, string Body, Guid? CustomerId);

/// <summary>İletişim formu: mesaj kaydedilir, yönetim panelinde okunur; destek adresi tanımlıysa e-postayla da haber verilir.</summary>
public sealed class ContactMessageService(
    IContactMessageRepository messages, IEmailSender email, IUnitOfWork unitOfWork, ILogger<ContactMessageService> logger)
{
    /// <param name="notifyEmail">Yeni mesajın bildirileceği destek adresi (boşsa bildirim gönderilmez).</param>
    public async Task<Guid> SendAsync(SendContactMessageCommand cmd, string? notifyEmail, CancellationToken ct = default)
    {
        var m = ContactMessage.Create(cmd.Name, cmd.Email, cmd.Phone, cmd.Topic, cmd.Body, cmd.CustomerId);
        messages.Add(m);
        await unitOfWork.SaveChangesAsync(ct);

        // Bildirim gönderilemese de mesaj kayıtlıdır (yönetim panelinde görünür).
        if (!string.IsNullOrWhiteSpace(notifyEmail))
        {
            try
            {
                var topic = TopicName(m.Topic);
                var subject = $"İletişim formu: {topic} — {m.Name}";
                var text = $"Ad soyad: {m.Name}\nE-posta: {m.Email}\nTelefon: {m.Phone ?? "-"}\nKonu: {topic}\n\n{m.Body}";
                var html = $"<p><b>Ad soyad:</b> {Enc(m.Name)}<br><b>E-posta:</b> {Enc(m.Email)}<br><b>Telefon:</b> {Enc(m.Phone ?? "-")}" +
                           $"<br><b>Konu:</b> {Enc(topic)}</p><p style=\"white-space:pre-line\">{Enc(m.Body)}</p>";
                var result = await email.SendAsync(notifyEmail, subject, text, html, ct);
                if (!result.Success) logger.LogWarning("İletişim mesajı bildirimi gönderilemedi: {Error}", result.Error);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "İletişim mesajı bildirimi gönderilemedi.");
            }
        }
        return m.Id;
    }

    public async Task<IReadOnlyList<ContactMessageDto>> ListAsync(bool openOnly, CancellationToken ct = default) =>
        (await messages.ListAsync(openOnly, ct)).Select(ToDto).ToList();

    public Task<int> CountOpenAsync(CancellationToken ct = default) => messages.CountOpenAsync(ct);

    public async Task<ContactMessageDto> GetAsync(Guid id, CancellationToken ct = default) => ToDto(await LoadAsync(id, ct));

    public async Task SetResolvedAsync(Guid id, bool resolved, CancellationToken ct = default)
    {
        (await LoadAsync(id, ct)).SetResolved(resolved);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SetNoteAsync(Guid id, string? note, CancellationToken ct = default)
    {
        (await LoadAsync(id, ct)).SetNote(note);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        messages.Remove(await LoadAsync(id, ct));
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static string Enc(string s) => WebUtility.HtmlEncode(s);

    private static string TopicName(ContactTopic t) =>
        typeof(ContactTopic).GetField(t.ToString())?.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.DisplayAttribute), false)
            .Cast<System.ComponentModel.DataAnnotations.DisplayAttribute>().FirstOrDefault()?.Name ?? t.ToString();

    private static ContactMessageDto ToDto(ContactMessage m) =>
        new(m.Id, m.Name, m.Email, m.Phone, m.Topic, m.Body, m.CustomerId, m.CreatedAt, m.ResolvedAt, m.Note);

    private async Task<ContactMessage> LoadAsync(Guid id, CancellationToken ct) =>
        await messages.GetAsync(id, ct) ?? throw new AppException("Mesaj bulunamadı.");
}
