using MektupApp.Domain.Common;

namespace MektupApp.Domain.Letters;

public sealed record LetterPaid(Guid LetterId, Guid CustomerId, decimal Amount) : DomainEvent;

/// <summary>Havale / EFT siparişi oluşturuldu: ödeme bekleniyor (yönetici gelen parayı onaylayacak).</summary>
public sealed record BankTransferOrderPlaced(Guid LetterId, Guid CustomerId, decimal Amount) : DomainEvent;

public sealed record LetterShipped(
    Guid LetterId,
    Guid CustomerId,
    string TrackingCode,
    decimal PointsToEarn,
    Guid? ReferrerCustomerId,
    decimal ReferralPointsToEarn) : DomainEvent;

public sealed record LetterDelivered(Guid LetterId, Guid CustomerId) : DomainEvent;

/// <summary>Yönetim siparişe fatura ekledi (müşteriye anlık bildirim).</summary>
public sealed record LetterInvoiceAdded(Guid LetterId, Guid CustomerId, Guid InvoiceId) : DomainEvent;

public sealed record LetterCancelledAfterPayment(Guid LetterId, Guid CustomerId, decimal RefundAmount, decimal PointsUsed) : DomainEvent;
