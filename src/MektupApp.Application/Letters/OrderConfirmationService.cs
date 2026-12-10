using MektupApp.Application.Abstractions;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Letters;

/// <param name="Audience">null: tüm siparişlerde sorulur (ortak madde).</param>
public sealed record OrderConfirmationDto(Guid Id, string Text, RecipientType? Audience, bool IsActive, int SortOrder);

public sealed record SaveOrderConfirmationCommand(string Text, RecipientType? Audience, int SortOrder, bool IsActive);

/// <summary>
/// Sipariş onayları: yönetim panelinden girilir; müşteri "Kontrol" adımından ödemeye geçerken ortak maddeleri ve
/// alıcı türüne (Asker / Cezaevi ...) özel maddeleri işaretler. İşaretlenen metinler mektupta saklanır.
/// </summary>
public sealed class OrderConfirmationService(IOrderConfirmationRepository confirmations, ILetterRepository letters, IUnitOfWork unitOfWork)
{
    /// <summary>Müşteriye sorulanlar (aktif): önce ortak maddeler, sonra sıraya göre. Alıcı türüne göre süzme istemcide yapılır.</summary>
    public async Task<IReadOnlyList<OrderConfirmationDto>> ListActiveAsync(CancellationToken ct = default) =>
        (await confirmations.ListAsync(activeOnly: true, ct)).Select(ToDto).ToList();

    /// <summary>Yönetim paneli: hepsi.</summary>
    public async Task<IReadOnlyList<OrderConfirmationDto>> ListAllAsync(CancellationToken ct = default) =>
        (await confirmations.ListAsync(activeOnly: false, ct)).Select(ToDto).ToList();

    public async Task<OrderConfirmationDto> GetAsync(Guid id, CancellationToken ct = default) => ToDto(await LoadAsync(id, ct));

    public async Task<Guid> CreateAsync(SaveOrderConfirmationCommand cmd, CancellationToken ct = default)
    {
        var c = OrderConfirmation.Create(cmd.Text, cmd.Audience, cmd.SortOrder, cmd.IsActive);
        confirmations.Add(c);
        await unitOfWork.SaveChangesAsync(ct);
        return c.Id;
    }

    public async Task UpdateAsync(Guid id, SaveOrderConfirmationCommand cmd, CancellationToken ct = default)
    {
        (await LoadAsync(id, ct)).Update(cmd.Text, cmd.Audience, cmd.SortOrder, cmd.IsActive);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SetActiveAsync(Guid id, bool isActive, CancellationToken ct = default)
    {
        (await LoadAsync(id, ct)).SetActive(isActive);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Silinebilir: önceki siparişlerde onaylanan metin mektupta kopya olarak durur.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        confirmations.Remove(await LoadAsync(id, ct));
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Müşteri onayları işaretleyip ödemeye geçiyor: bu mektubun alıcı türünde sorulan tüm aktif maddeler işaretlenmiş
    /// olmalıdır. Metinler mektuba kaydedilir. Sorulacak madde yoksa bir şey yapılmaz.
    /// </summary>
    public async Task AcceptAsync(Guid letterId, Guid customerId, IReadOnlyCollection<Guid> acceptedIds, CancellationToken ct = default)
    {
        var letter = await letters.GetAsync(letterId, ct);
        if (letter is null || letter.IsDeleted || letter.CustomerId != customerId)
            throw new AppException("Mektup bulunamadı.");

        var required = (await confirmations.ListAsync(activeOnly: true, ct))
            .Where(c => c.AppliesTo(letter.Recipient.Type)).ToList();
        if (required.Count == 0) return;
        if (required.Any(c => !acceptedIds.Contains(c.Id)))
            throw new AppException("Ödemeye geçmek için sipariş onaylarının tümünü işaretleyin. Sayfayı yenileyip tekrar deneyin.");

        letter.AcceptConfirmations(required.Select(c => c.Text));
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static OrderConfirmationDto ToDto(OrderConfirmation c) => new(c.Id, c.Text, c.Audience, c.IsActive, c.SortOrder);

    private async Task<OrderConfirmation> LoadAsync(Guid id, CancellationToken ct) =>
        await confirmations.GetAsync(id, ct) ?? throw new AppException("Onay maddesi bulunamadı.");
}
