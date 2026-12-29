using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;

namespace MektupApp.Application.Admin;

// Yönetim ekranları için okuma modeli (CQRS-lite).
// Listeleme / raporlama aggregate'leri yüklemeden doğrudan veritabanından projekte edilir;
// durum değiştiren tüm işlemler ise yine aggregate'ler üzerinden yapılır.

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;
}

public sealed record LetterSearchCriteria(
    LetterStatus? Status = null,
    string? Query = null,
    Guid? CustomerId = null,
    int Page = 1,
    int PageSize = 20);

public sealed record AdminLetterRowDto(
    Guid Id,
    Guid CustomerId,
    string SenderName,
    string RecipientName,
    RecipientType RecipientType,
    string City,
    LetterStatus Status,
    decimal? PaidAmount,
    PaymentMethod? PaymentMethod,
    int PhotoCount,
    int DocumentCount,
    string? TrackingCode,
    DateTime? PaidAt,
    DateTime UpdatedAt,
    string OrderNo,
    // Müşteri mektubu kendi listesinden sildi (ödenmiş / iptal sipariş kaydı yönetimde kalır).
    bool IsDeleted = false,
    // Müşterinin mobil uygulamada bildirim iznini verip kaydettiği en az bir cihazı var.
    bool HasPushDevice = false);

public sealed record DailyStatDto(DateOnly Day, int Orders, decimal Revenue);

public sealed record DashboardDto(
    IReadOnlyDictionary<LetterStatus, int> CountsByStatus,
    decimal RevenueToday,
    decimal RevenueThisMonth,
    decimal RevenueTotal,
    int OrdersToday,
    int CustomerCount,
    int NewCustomersLast7Days,
    IReadOnlyList<DailyStatDto> Last14Days,
    IReadOnlyList<AdminLetterRowDto> RecentOrders,
    IReadOnlyList<ChannelCountDto> Acquisition);

/// <summary>"Bizi nereden duydunuz?" dağılımı. Channel null: bilgi yok (eski / sistem hesapları).</summary>
/// <param name="Channel">Seçeneğin kodu.</param>
/// <param name="Name">Seçeneğin yönetimdeki adı (listeden silinmiş eski kodlarda kodun kendisi).</param>
public sealed record ChannelCountDto(string? Channel, string Name, int Count, int WithReferral)
{
    public bool IsFriend => Channel == AcquisitionChannel.Friend;
}

/// <summary>Müşteri listesindeki sekmeler.</summary>
public enum CustomerListTab
{
    All,
    /// <summary>Onaylı, engellenmemiş, silinmemiş.</summary>
    Active,
    /// <summary>Kayıt formunu doldurup e-posta onay kodunu girmemiş.</summary>
    Unconfirmed,
    /// <summary>Yönetimin askıya aldığı (silinmemiş) hesaplar.</summary>
    Blocked,
    Deleted,
    Admins
}

public sealed record CustomerSearchCriteria(
    string? Query = null,
    string? Channel = null,
    Guid? ReferredBy = null,
    int Page = 1,
    int PageSize = 20,
    CustomerListTab Tab = CustomerListTab.All);

public sealed record CustomerRowDto(
    Guid Id,
    string FullName,
    string Email,
    string Phone,
    bool IsAdmin,
    bool IsActive,
    int OrderCount,
    decimal TotalSpent,
    decimal PointsBalance,
    DateTime CreatedAt,
    string? AcquisitionChannel,
    string ReferralCode,
    Guid? ReferredById,
    string? ReferredByName,
    int ReferredCount,
    bool IsDeleted = false,
    bool IsEmailConfirmed = true,
    Guid? PreviousCustomerId = null,
    /// <summary>Yönetimin özel açıklaması.</summary>
    string? AdminNote = null,
    /// <summary>"Bizi nereden duydu" seçeneğinin adı.</summary>
    string? AcquisitionChannelName = null)
{
    /// <summary>E-posta / telefon / Google hesabı daha önce silinmiş bir hesapla eşleşti (yeni üye kampanyaları uygulanmaz).</summary>
    public bool IsReturningMember => PreviousCustomerId is not null;
}

/// <summary>Teslim edilen siparişler raporunun bir satırı. Tutarlar ödeme anında sabitlenen değerlerdir.</summary>
/// <param name="DeliveredAt">Teslim edildi olarak işaretlendiği an (UTC).</param>
/// <param name="Collected">Müşteriden tahsil edilen tutar (MektupPuan düşülmüş).</param>
/// <param name="PointsDiscount">Kullanılan MektupPuan'ın TL karşılığı; KDV dahil sipariş tutarının parçasıdır.</param>
/// <param name="VatAmount">Sipariş tutarına dahil KDV.</param>
/// <param name="IsTest">Ödeme sağlayıcının test modunda alındı (gerçek tahsilat değil).</param>
public sealed record DeliveredOrderRowDto(
    Guid Id,
    string OrderNo,
    string SenderName,
    string RecipientName,
    DateTime DeliveredAt,
    PaymentMethod? PaymentMethod,
    decimal Collected,
    decimal PointsDiscount,
    decimal VatAmount,
    decimal VatRate,
    bool IsTest)
{
    /// <summary>KDV dahil sipariş tutarı (indirimler sonrası, puan düşülmeden önce).</summary>
    public decimal Total => Collected + PointsDiscount;
    /// <summary>KDV hariç sipariş tutarı (indirimler sonrası matrah).</summary>
    public decimal Net => Total - VatAmount;
}

/// <summary>İki gün dahil (Türkiye saatiyle) teslim edilen siparişler ve toplamları.</summary>
public sealed record DeliveredOrdersReportDto(DateOnly From, DateOnly To, IReadOnlyList<DeliveredOrderRowDto> Rows)
{
    public decimal NetTotal => Rows.Sum(r => r.Net);
    public decimal VatTotal => Rows.Sum(r => r.VatAmount);
    public decimal GrandTotal => Rows.Sum(r => r.Total);
    public decimal PointsTotal => Rows.Sum(r => r.PointsDiscount);
}

/// <summary>Ödemeler raporunun bir satırı: tamamlanmış (başarılı) bir ödeme.</summary>
/// <param name="Collected">Tahsil edilen tutar (puanla ödenen kısım hariç).</param>
/// <param name="NotApplied">Ödeme mektuba işlenmedi (deneme kapandıktan sonra geldi; iade edilmeli). Başarılı ödemede hata nedeni yalnızca bu durumda dolu.</param>
public sealed record PaymentReportRowDto(
    Guid Id,
    Guid LetterId,
    string OrderNo,
    DateTime PaidAt,
    Guid CustomerId,
    string PayerName,
    PaymentMethod Method,
    string Provider,
    decimal Collected,
    decimal PointsDiscount,
    decimal VatAmount,
    decimal VatRate,
    bool IsTest,
    bool Refunded,
    bool NotApplied,
    bool InvoiceIssued)
{
    /// <summary>KDV dahil tutar (puan indirimi düşülmeden önce; puanla ödenen kısım da faturaya girer).</summary>
    public decimal Total => Collected + PointsDiscount;
    public decimal Net => Total - VatAmount;
    /// <summary>Toplamlara katılır: gerçek, iade edilmemiş ve mektuba işlenmiş ödeme.</summary>
    public bool Counts => !IsTest && !Refunded && !NotApplied;
}

/// <summary>Fatura filtresi: null tümü, true kesilenler, false kesilmeyenler.</summary>
public sealed record PaymentsReportDto(DateOnly From, DateOnly To, bool? InvoiceIssued, IReadOnlyList<PaymentReportRowDto> Rows)
{
    private IEnumerable<PaymentReportRowDto> Counted => Rows.Where(r => r.Counts);
    public decimal NetTotal => Counted.Sum(r => r.Net);
    public decimal VatTotal => Counted.Sum(r => r.VatAmount);
    public decimal GrandTotal => Counted.Sum(r => r.Total);
    public int CountedCount => Counted.Count();
    public int InvoicedCount => Rows.Count(r => r.InvoiceIssued);
}

public interface IAdminQueries
{
    Task<DashboardDto> GetDashboardAsync(CancellationToken ct = default);
    Task<IReadOnlyDictionary<LetterStatus, int>> CountLettersByStatusAsync(CancellationToken ct = default);
    Task<PagedResult<AdminLetterRowDto>> SearchLettersAsync(LetterSearchCriteria criteria, CancellationToken ct = default);
    /// <summary>Siparişlerin sahibi olan (silinmemiş) üyelerin e-posta adresleri; her üye bir kez.</summary>
    Task<IReadOnlyList<string>> GetCustomerEmailsForLettersAsync(IReadOnlyCollection<Guid> letterIds, CancellationToken ct = default);
    Task<PagedResult<CustomerRowDto>> SearchCustomersAsync(CustomerSearchCriteria criteria, CancellationToken ct = default);
    /// <summary>Sekme başlıklarındaki sayılar (arama / kaynak filtresinden bağımsız).</summary>
    Task<IReadOnlyDictionary<CustomerListTab, int>> CountCustomersByTabAsync(CancellationToken ct = default);
    Task<CustomerRowDto?> GetCustomerAsync(Guid id, CancellationToken ct = default);
    /// <summary>Verilen günler arasında (ikisi de dahil, Türkiye saatiyle) teslim edilen siparişler; en yeni teslim önce.</summary>
    Task<DeliveredOrdersReportDto> GetDeliveredOrdersAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
    /// <summary>Verilen günler arasında (Türkiye saatiyle) tamamlanan başarılı ödemeler; en yeni önce.</summary>
    Task<PaymentsReportDto> GetPaymentsAsync(DateOnly from, DateOnly to, bool? invoiceIssued, CancellationToken ct = default);
}
