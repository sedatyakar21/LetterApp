using MektupApp.Application.Abstractions;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Letters;

/// <summary>Yüklenen fatura dosyası.</summary>
public sealed record InvoiceUpload(Stream Content, string FileName, long Length);

/// <summary>Operasyon ekibinin (basım / postalama) mektup üzerindeki işlemleri.</summary>
public sealed class FulfillmentService(ILetterRepository letters, IUnitOfWork unitOfWork, IFileStorage fileStorage)
{
    public const long MaxInvoiceBytes = 10 * 1024 * 1024;
    public static readonly IReadOnlyList<string> AllowedInvoiceExtensions = [".pdf", ".html", ".htm", ".xml", ".jpg", ".jpeg", ".png"];
    private static readonly HashSet<string> MarkupExtensions = [".html", ".htm", ".xml"];

    /// <summary>
    /// Siparişe fatura ekler (PDF, HTML, XML, JPG, PNG; en fazla 10 MB). İçerik uzantısıyla uyuşmalıdır.
    /// Müşteri faturayı mektup detayında görüntüleyip indirebilir.
    /// </summary>
    public Task AddInvoiceAsync(Guid letterId, Stream content, string fileName, long length, CancellationToken ct = default) =>
        AddInvoicesAsync(letterId, [new InvoiceUpload(content, fileName, length)], ct);

    /// <summary>
    /// Birden çok faturayı birlikte ekler (müşteriye tek bildirim). Önce hepsi denetlenir; biri geçersizse hiçbiri eklenmez.
    /// </summary>
    public async Task AddInvoicesAsync(Guid letterId, IReadOnlyList<InvoiceUpload> files, CancellationToken ct = default)
    {
        if (files.Count == 0) throw new AppException("Lütfen bir fatura dosyası seçin.");
        var many = files.Count > 1;
        string Prefix(InvoiceUpload f) => many ? $"{Path.GetFileName(f.FileName)}: " : "";

        foreach (var f in files)
        {
            if (!AllowedInvoiceExtensions.Contains(Path.GetExtension(f.FileName).ToLowerInvariant()))
                throw new AppException($"{Prefix(f)}Fatura PDF, HTML, XML, JPG veya PNG olmalı.");
            if (f.Length is <= 0 or > MaxInvoiceBytes)
                throw new AppException($"{Prefix(f)}Fatura dosyası en fazla 10 MB olabilir.");
        }

        var letter = await LoadAsync(letterId, ct);
        if (!letter.CanAttachInvoice)
            throw new AppException("Fatura yalnızca ödemesi alınmış siparişe eklenebilir.");
        if (letter.Invoices.Count + files.Count > Letter.MaxInvoices)
            throw new AppException(letter.Invoices.Count >= Letter.MaxInvoices
                ? $"Bir siparişe en fazla {Letter.MaxInvoices} fatura eklenebilir."
                : $"Bir siparişe en fazla {Letter.MaxInvoices} fatura eklenebilir; en fazla {Letter.MaxInvoices - letter.Invoices.Count} dosya daha seçebilirsiniz.");

        var buffers = new List<(MemoryStream Buffer, string Ext, string Name)>();
        var keys = new List<string>();
        try
        {
            foreach (var f in files)
            {
                var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
                var buffer = new MemoryStream();
                buffers.Add((buffer, ext, Path.GetFileName(f.FileName)));
                await f.Content.CopyToAsync(buffer, ct);
                if (buffer.Length > MaxInvoiceBytes)
                    throw new AppException($"{Prefix(f)}Fatura dosyası en fazla 10 MB olabilir.");
                var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
                var valid = MarkupExtensions.Contains(ext) ? DocumentSignature.MatchesMarkup(bytes, ext) : DocumentSignature.Matches(bytes, ext);
                if (!valid)
                    throw new AppException($"{Prefix(f)}Dosya bozuk veya uzantısıyla uyuşmuyor. Lütfen geçerli bir PDF, HTML, XML, JPG veya PNG yükleyin.");
                buffer.Position = 0;
            }

            foreach (var (buffer, ext, _) in buffers)
                keys.Add(await fileStorage.SaveAsync(buffer, ext, ct));
            letter.AddInvoices(keys.Select((key, i) => (key, buffers[i].Name)).ToList());
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch
        {
            foreach (var key in keys) await fileStorage.DeleteAsync(key, CancellationToken.None);
            throw;
        }
        finally
        {
            foreach (var (buffer, _, _) in buffers) buffer.Dispose();
        }
    }

    public async Task RemoveInvoiceAsync(Guid letterId, Guid invoiceId, CancellationToken ct = default)
    {
        var letter = await LoadAsync(letterId, ct);
        var removed = letter.RemoveInvoice(invoiceId);
        await unitOfWork.SaveChangesAsync(ct);
        await fileStorage.DeleteAsync(removed.StorageKey, ct);
    }

    public async Task<LetterDetailsDto> GetAsync(Guid letterId, CancellationToken ct = default) =>
        LetterDetailsDto.From(await LoadAsync(letterId, ct));

    public Task StartProductionAsync(Guid letterId, CancellationToken ct = default) =>
        ExecuteAsync(letterId, l => l.StartProduction(), ct);

    /// <summary>Seçilen ödenmiş mektupları toplu olarak basıma alır. Başarılı olan sayısını döner.</summary>
    public async Task<int> StartProductionManyAsync(IEnumerable<Guid> letterIds, CancellationToken ct = default)
    {
        var count = 0;
        foreach (var id in letterIds.Distinct())
        {
            var letter = await letters.GetAsync(id, ct);
            if (letter?.Status != LetterStatus.Paid) continue;
            letter.StartProduction();
            count++;
        }
        await unitOfWork.SaveChangesAsync(ct);
        return count;
    }

    public Task ShipAsync(Guid letterId, string trackingCode, CancellationToken ct = default) =>
        ExecuteAsync(letterId, l => l.Ship(trackingCode), ct);

    public Task MarkDeliveredAsync(Guid letterId, CancellationToken ct = default) =>
        ExecuteAsync(letterId, l => l.MarkDelivered(), ct);

    /// <summary>Elle teslim: teslim alan yazıldıysa geçmişe not düşülür.</summary>
    public Task MarkDeliveredAsync(Guid letterId, string? deliveredTo, CancellationToken ct = default) =>
        ExecuteAsync(letterId, l => l.MarkDelivered(string.IsNullOrWhiteSpace(deliveredTo)
            ? null
            : $"Teslim edildi (teslim alan: {deliveredTo.Trim()})."), ct);

    /// <param name="occurredAt">Hareketin gerçekleştiği zaman (UTC).</param>
    public Task AddMovementAsync(Guid letterId, string description, string? location, DateTime occurredAt, CancellationToken ct = default) =>
        ExecuteAsync(letterId, l => l.AddManualMovement(description, location, occurredAt), ct);

    public Task CorrectTrackingCodeAsync(Guid letterId, string trackingCode, CancellationToken ct = default) =>
        ExecuteAsync(letterId, l => l.CorrectTrackingCode(trackingCode), ct);

    /// <summary>Yönetici alıcı / gönderen adresini ve cezaevi alıcısının kurum adı / baba adı / koğuşunu düzeltir (postaya verilene kadar).</summary>
    public Task ChangeDeliveryInfoAsync(Guid letterId, AddressDto recipientAddress, AddressDto senderAddress,
        string? institution, string? fatherName, string? ward, CancellationToken ct = default) =>
        ExecuteAsync(letterId, l => l.ChangeDeliveryInfoByAdmin(recipientAddress.ToDomain(), senderAddress.ToDomain(),
            institution, fatherName, ward), ct);

    public Task CancelAsync(Guid letterId, string reason, CancellationToken ct = default) =>
        ExecuteAsync(letterId, l => l.Cancel($"Yönetici tarafından iptal: {reason}"), ct);

    /// <summary>
    /// Yönetici mektubu siler. Yalnızca siparişe dönüşmemiş taslaklar silinebilir: ödeme / sipariş kaydı olanlar yasal
    /// saklama için kalır (gerekirse iptal edilir). Silinen taslak müşterinin listesinden de kalkar; fotoğraf ve belgeleri silinir.
    /// </summary>
    public async Task DeleteDraftAsync(Guid letterId, CancellationToken ct = default)
    {
        var letter = await LoadAsync(letterId, ct);
        if (letter.Status != LetterStatus.Draft || letter.PaidAt is not null)
            throw new AppException("Yalnızca siparişe dönüşmemiş taslaklar silinebilir. Sipariş kayıtları yasal saklama için tutulur; gerekirse siparişi iptal edin.");
        var keys = letter.EraseForDeletedAccount();
        await unitOfWork.SaveChangesAsync(ct);
        foreach (var key in keys)
        {
            try { await fileStorage.DeleteAsync(key, CancellationToken.None); }
            catch { /* kayıt silindi; artık dosya temizliği işlemi geri çevirmez */ }
        }
    }

    private async Task ExecuteAsync(Guid letterId, Action<Letter> action, CancellationToken ct)
    {
        var letter = await LoadAsync(letterId, ct);
        action(letter);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<Letter> LoadAsync(Guid letterId, CancellationToken ct) =>
        await letters.GetAsync(letterId, ct) ?? throw new AppException("Mektup bulunamadı.");
}
