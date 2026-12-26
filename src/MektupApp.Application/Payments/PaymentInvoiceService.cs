using MektupApp.Application.Abstractions;
using MektupApp.Domain.Payments;

namespace MektupApp.Application.Payments;

/// <summary>Yönetim → Raporlar → Ödemeleri göster: ödemelerin "fatura kesildi" işareti (tek tek veya toplu).</summary>
public sealed class PaymentInvoiceService(IPaymentRepository payments, IUnitOfWork unitOfWork)
{
    /// <summary>En fazla bu kadar ödeme tek seferde güncellenir.</summary>
    public const int MaxBatch = 1000;

    /// <summary>Başarılı ödemelerin işaretini değiştirir; başarısız / bekleyen ödemeler atlanır. Değişen kayıt sayısını döner.</summary>
    public async Task<int> SetInvoiceIssuedAsync(IReadOnlyCollection<Guid> paymentIds, bool issued, CancellationToken ct = default)
    {
        var ids = paymentIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0) throw new AppException("Lütfen en az bir ödeme seçin.");
        if (ids.Count > MaxBatch) throw new AppException($"Tek seferde en fazla {MaxBatch} ödeme güncellenebilir.");

        var changed = 0;
        foreach (var payment in await payments.ListByIdsAsync(ids, ct))
        {
            if (payment.Status != PaymentStatus.Succeeded || payment.InvoiceIssued == issued) continue;
            payment.SetInvoiceIssued(issued);
            changed++;
        }
        if (changed > 0) await unitOfWork.SaveChangesAsync(ct);
        return changed;
    }
}
