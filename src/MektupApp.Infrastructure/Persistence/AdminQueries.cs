using MektupApp.Application.Admin;
using MektupApp.Domain.Common;
using MektupApp.Domain.Customers;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Loyalty;
using MektupApp.Domain.Notifications;
using MektupApp.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace MektupApp.Infrastructure.Persistence;

/// <summary>Yönetim ekranlarının okuma sorguları: aggregate yüklemeden, doğrudan DTO'ya projeksiyon.</summary>
internal sealed class AdminQueries(AppDbContext db) : IAdminQueries
{
    // Ciroya sayılan durumlar (iptal edilenler hariç).
    private static readonly LetterStatus[] RevenueStatuses =
        [LetterStatus.Paid, LetterStatus.InProduction, LetterStatus.Shipped, LetterStatus.Delivered];

    private static readonly TimeZoneInfo Turkey = TurkeyTime.Zone;

    /// <summary>Müşterinin sildiği taslaklar yönetici için anlamsızdır; diğer her şey görünür.</summary>
    private IQueryable<Letter> AdminLetters =>
        db.Letters.AsNoTracking().IgnoreAutoIncludes()
            .Where(l => !(l.IsDeleted && l.Status == LetterStatus.Draft));

    public async Task<IReadOnlyDictionary<LetterStatus, int>> CountLettersByStatusAsync(CancellationToken ct = default)
    {
        var rows = await AdminLetters
            .GroupBy(l => l.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return Enum.GetValues<LetterStatus>()
            .ToDictionary(s => s, s => rows.FirstOrDefault(r => r.Status == s)?.Count ?? 0);
    }

    public async Task<DashboardDto> GetDashboardAsync(CancellationToken ct = default)
    {
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Turkey);
        var todayStartUtc = ToUtc(nowLocal.Date);
        var monthStartUtc = ToUtc(new DateTime(nowLocal.Year, nowLocal.Month, 1));
        var rangeStartUtc = ToUtc(nowLocal.Date.AddDays(-13));

        var revenue = AdminLetters.Where(l => RevenueStatuses.Contains(l.Status) && l.PaidAt != null);

        var counts = await CountLettersByStatusAsync(ct);
        var revenueTotal = await revenue.SumAsync(l => l.PaidAmount ?? 0, ct);
        var revenueMonth = await revenue.Where(l => l.PaidAt >= monthStartUtc).SumAsync(l => l.PaidAmount ?? 0, ct);

        // Son 14 gün: satırlar küçük olduğu için gün bazında gruplama (Türkiye saatine göre) bellekte yapılır.
        var recentPayments = await revenue
            .Where(l => l.PaidAt >= rangeStartUtc)
            .Select(l => new { PaidAt = l.PaidAt!.Value, Amount = l.PaidAmount ?? 0 })
            .ToListAsync(ct);

        var byDay = recentPayments
            .GroupBy(p => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(p.PaidAt, Turkey)))
            .ToDictionary(g => g.Key, g => (Orders: g.Count(), Revenue: g.Sum(x => x.Amount)));

        var days = Enumerable.Range(0, 14)
            .Select(i => DateOnly.FromDateTime(nowLocal.Date.AddDays(i - 13)))
            .Select(d => byDay.TryGetValue(d, out var v)
                ? new DailyStatDto(d, v.Orders, v.Revenue)
                : new DailyStatDto(d, 0, 0))
            .ToList();

        var today = days[^1];
        var weekAgo = DateTime.UtcNow.AddDays(-7);

        var recent = await ToRows(AdminLetters.Where(l => l.PaidAt != null).OrderByDescending(l => l.PaidAt))
            .Take(8)
            .ToListAsync(ct);

        return new DashboardDto(
            counts,
            RevenueToday: today.Revenue,
            RevenueThisMonth: revenueMonth,
            RevenueTotal: revenueTotal,
            OrdersToday: today.Orders,
            // Üye sayıları yalnızca e-postası onaylı üyeleri kapsar (onay kodunu girmeyenler sayılmaz).
            CustomerCount: await db.Customers.CountAsync(c => c.DeletedAt == null && c.EmailConfirmedAt != null, ct),
            NewCustomersLast7Days: await db.Customers.CountAsync(c => c.CreatedAt >= weekAgo && c.DeletedAt == null && c.EmailConfirmedAt != null, ct),
            Last14Days: days,
            RecentOrders: recent,
            Acquisition: await GetAcquisitionAsync(ct));
    }

    private async Task<IReadOnlyList<ChannelCountDto>> GetAcquisitionAsync(CancellationToken ct)
    {
        var rows = await db.Customers.AsNoTracking()
            .Where(c => c.EmailConfirmedAt != null)
            .GroupBy(c => c.AcquisitionChannel)
            .Select(g => new
            {
                Channel = g.Key,
                Count = g.Count(),
                WithReferral = g.Count(c => c.ReferredByCustomerId != null)
            })
            .ToListAsync(ct);

        // Aktif seçenekler listedeki sırayla görünsün (0 olsa bile); pasif seçenekler yalnızca üyesi varsa,
        // listeden silinmiş eski kodlar ve bilgi olmayanlar en sonda.
        var options = await db.Set<AcquisitionChannelOption>().AsNoTracking()
            .OrderBy(o => o.SortOrder).ThenBy(o => o.Name).ToListAsync(ct);
        var result = new List<ChannelCountDto>();
        foreach (var o in options)
        {
            var r = rows.FirstOrDefault(x => x.Channel == o.Key);
            if (r is null && !o.IsActive) continue;
            result.Add(new ChannelCountDto(o.Key, o.Name, r?.Count ?? 0, r?.WithReferral ?? 0));
        }
        foreach (var r in rows.Where(r => r.Channel != null && options.All(o => o.Key != r.Channel)))
            result.Add(new ChannelCountDto(r.Channel, r.Channel!, r.Count, r.WithReferral));
        if (rows.FirstOrDefault(r => r.Channel == null) is { Count: > 0 } unknown)
            result.Add(new ChannelCountDto(null, "Belirtilmemiş", unknown.Count, 0));
        return result;
    }

    public async Task<IReadOnlyList<string>> GetCustomerEmailsForLettersAsync(IReadOnlyCollection<Guid> letterIds, CancellationToken ct = default)
    {
        if (letterIds.Count == 0) return [];
        var ids = letterIds.Distinct().ToList();
        var customerIds = await AdminLetters.Where(l => ids.Contains(l.Id)).Select(l => l.CustomerId).Distinct().ToListAsync(ct);
        var emails = await db.Set<Customer>().AsNoTracking()
            .Where(x => customerIds.Contains(x.Id) && x.DeletedAt == null)
            .Select(x => x.Email).ToListAsync(ct);
        return emails.Select(e => e.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<PagedResult<AdminLetterRowDto>> SearchLettersAsync(LetterSearchCriteria c, CancellationToken ct = default)
    {
        var query = AdminLetters;

        if (c.Status is { } status)
            query = query.Where(l => l.Status == status);
        if (c.CustomerId is { } customerId)
            query = query.Where(l => l.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(c.Query))
        {
            // Büyük/küçük harfe ve Türkçe karakterlere (İ/I/ı/i, ş/s, ç/c...) duyarsız, "içinde geçiyor" araması:
            // alıcı, gönderen, şehir, takip kodu ve sipariş no (# ve boşluklar yok sayılır).
            var text = LikePattern(c.Query.Trim());
            var code = LikePattern(c.Query.Trim().TrimStart('#').Replace(" ", ""));
            var ids = db.Letters.FromSqlInterpolated($"""
                SELECT * FROM Letters WHERE
                    RecipientName COLLATE Latin1_General_100_CI_AI LIKE {text} ESCAPE '\'
                 OR SenderName COLLATE Latin1_General_100_CI_AI LIKE {text} ESCAPE '\'
                 OR RecipientCity COLLATE Latin1_General_100_CI_AI LIKE {text} ESCAPE '\'
                 OR TrackingCode COLLATE Latin1_General_100_CI_AI LIKE {code} ESCAPE '\'
                 OR OrderNo COLLATE Latin1_General_100_CI_AI LIKE {code} ESCAPE '\'
                """).Select(l => l.Id);
            query = query.Where(l => ids.Contains(l.Id));
        }

        // Operasyon kuyruklarında en eski ödeme önce (ilk giren ilk çıkar); diğerlerinde en yeni önce.
        query = c.Status is LetterStatus.Paid or LetterStatus.InProduction
            ? query.OrderBy(l => l.PaidAt)
            : query.OrderByDescending(l => l.UpdatedAt);

        var (page, size) = Normalize(c.Page, c.PageSize);
        var total = await query.CountAsync(ct);
        var items = await ToRows(query).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<AdminLetterRowDto>(items, page, size, total);
    }

    public async Task<PagedResult<CustomerRowDto>> SearchCustomersAsync(CustomerSearchCriteria c, CancellationToken ct = default)
    {
        var customers = db.Customers.AsNoTracking();

        if (c.Channel is { } channel)
            customers = customers.Where(x => x.AcquisitionChannel == channel);
        if (c.ReferredBy is { } referrerId)
            customers = customers.Where(x => x.ReferredByCustomerId == referrerId);
        customers = FilterByTab(customers, c.Tab);

        if (!string.IsNullOrWhiteSpace(c.Query))
        {
            // Büyük/küçük harfe ve Türkçe karakterlere (İ/I/ı/i, ş/s, ç/c...) duyarsız, "içinde geçiyor" araması: ad soyad, e-posta, referans kodu
            // ve telefon. Telefon 5XXXXXXXXX biçiminde saklanır; "0555 12" gibi yazılanlar rakamlara indirgenir.
            var q = c.Query.Trim();
            var text = LikePattern(q);
            var digits = PhoneDigits(q);
            // Telefon araması için en az 3 rakam; yoksa hiçbir numarayla eşleşmeyen kalıp.
            var phone = digits.Length >= 3 ? LikePattern(digits) : "-";
            var ids = db.Customers.FromSqlInterpolated($"""
                SELECT * FROM Customers WHERE
                    FullName COLLATE Latin1_General_100_CI_AI LIKE {text} ESCAPE '\'
                 OR Email COLLATE Latin1_General_100_CI_AI LIKE {text} ESCAPE '\'
                 OR ReferralCode COLLATE Latin1_General_100_CI_AI LIKE {text} ESCAPE '\'
                 OR Phone LIKE {phone} ESCAPE '\'
                """).Select(x => x.Id);
            customers = customers.Where(x => ids.Contains(x.Id));
        }

        var (p, size) = Normalize(c.Page, c.PageSize);
        var total = await customers.CountAsync(ct);
        var rows = await ToCustomerRows(customers.OrderByDescending(x => x.CreatedAt).Skip((p - 1) * size).Take(size), ct);
        return new PagedResult<CustomerRowDto>(rows, p, size, total);
    }

    public async Task<IReadOnlyDictionary<CustomerListTab, int>> CountCustomersByTabAsync(CancellationToken ct = default)
    {
        var customers = db.Customers.AsNoTracking();
        var counts = new Dictionary<CustomerListTab, int>();
        foreach (var tab in Enum.GetValues<CustomerListTab>())
            counts[tab] = await FilterByTab(customers, tab).CountAsync(ct);
        return counts;
    }

    /// <summary>Sekmeler birbirini dışlar (Tümü ve Yöneticiler hariç): silinmiş &gt; onaysız &gt; engellenmiş &gt; aktif.</summary>
    private static IQueryable<Customer> FilterByTab(IQueryable<Customer> customers, CustomerListTab tab) => tab switch
    {
        CustomerListTab.Active => customers.Where(x => x.DeletedAt == null && x.EmailConfirmedAt != null && x.IsActive),
        CustomerListTab.Unconfirmed => customers.Where(x => x.DeletedAt == null && x.EmailConfirmedAt == null),
        CustomerListTab.Blocked => customers.Where(x => x.DeletedAt == null && x.EmailConfirmedAt != null && !x.IsActive),
        CustomerListTab.Deleted => customers.Where(x => x.DeletedAt != null),
        CustomerListTab.Admins => customers.Where(x => x.IsAdmin),
        _ => customers
    };

    public async Task<CustomerRowDto?> GetCustomerAsync(Guid id, CancellationToken ct = default) =>
        (await ToCustomerRows(db.Customers.AsNoTracking().Where(c => c.Id == id), ct)).FirstOrDefault();

    public async Task<DeliveredOrdersReportDto> GetDeliveredOrdersAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var startUtc = ToUtc(from.ToDateTime(TimeOnly.MinValue));
        var endUtc = ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue));

        // Teslim zamanı durum geçmişinden, KDV mektubun ödendiği denemeden (ödeme anında sabitlenmiş) okunur.
        var rows = await (
            from l in AdminLetters
            where l.Status == LetterStatus.Delivered
            let deliveredAt = db.Set<LetterStatusChange>()
                .Where(h => h.LetterId == l.Id && h.Status == LetterStatus.Delivered)
                .Min(h => (DateTime?)h.At)
            where deliveredAt >= startUtc && deliveredAt < endUtc
            join p in db.Set<Payment>().AsNoTracking() on l.PaymentReference equals p.MerchantOid into payments
            from p in payments.DefaultIfEmpty()
            orderby deliveredAt descending
            select new DeliveredOrderRowDto(
                l.Id, l.OrderNo, l.SenderName, l.Recipient.FullName, deliveredAt!.Value, l.PaymentMethod,
                l.PaidAmount ?? 0, l.PointsDiscount,
                p == null ? 0 : p.VatAmount, p == null ? 0 : p.VatRate, p != null && p.IsTest))
            .ToListAsync(ct);
        return new DeliveredOrdersReportDto(from, to, rows);
    }

    public async Task<PaymentsReportDto> GetPaymentsAsync(DateOnly from, DateOnly to, bool? invoiceIssued, CancellationToken ct = default)
    {
        var startUtc = ToUtc(from.ToDateTime(TimeOnly.MinValue));
        var endUtc = ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue));

        // Başarılı her ödeme bir satırdır (puanla ödenenler de); ödeme tarihi denemenin tamamlandığı an.
        var payments = db.Set<Payment>().AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Succeeded && p.CompletedAt >= startUtc && p.CompletedAt < endUtc);
        if (invoiceIssued is { } issued) payments = payments.Where(p => p.InvoiceIssued == issued);

        var rows = await (
            from p in payments
            join l in db.Letters.AsNoTracking().IgnoreAutoIncludes() on p.LetterId equals l.Id
            join c in db.Customers.AsNoTracking() on p.CustomerId equals c.Id into customers
            from c in customers.DefaultIfEmpty()
            orderby p.CompletedAt descending
            select new PaymentReportRowDto(
                p.Id, l.Id, l.OrderNo, p.CompletedAt!.Value, p.CustomerId, c == null ? l.SenderName : c.FullName,
                p.Method, p.Provider, p.Amount, p.PointsDiscount, p.VatAmount, p.VatRate, p.IsTest,
                p.RefundStatus == RefundStatus.Refunded, p.FailureReason != null,
                p.InvoiceIssued))
            .ToListAsync(ct);
        return new PaymentsReportDto(from, to, invoiceIssued, rows);
    }

    // ---------- Yardımcılar ----------

    private IQueryable<AdminLetterRowDto> ToRows(IQueryable<Letter> query) =>
        query.Select(l => new AdminLetterRowDto(
            l.Id,
            l.CustomerId,
            l.SenderName,
            l.Recipient.FullName,
            l.Recipient.Type,
            l.Recipient.Address.City,
            l.Status,
            l.PaidAmount,
            l.PaymentMethod,
            db.Set<LetterPhoto>().Count(p => p.LetterId == l.Id),
            db.Set<LetterDocument>().Count(d => d.LetterId == l.Id),
            l.TrackingCode,
            l.PaidAt,
            l.UpdatedAt,
            l.OrderNo,
            l.IsDeleted,
            db.Set<PushDevice>().Any(d => d.CustomerId == l.CustomerId)));

    private async Task<List<CustomerRowDto>> ToCustomerRows(IQueryable<Customer> query, CancellationToken ct)
    {
        var rows = await query.Select(c => new
        {
            c.Id, c.FullName, c.Email, c.Phone, c.IsAdmin, c.IsActive, c.CreatedAt, c.DeletedAt, c.EmailConfirmedAt,
            OrderCount = db.Letters.Count(l => l.CustomerId == c.Id && RevenueStatuses.Contains(l.Status)),
            TotalSpent = db.Letters
                .Where(l => l.CustomerId == c.Id && RevenueStatuses.Contains(l.Status))
                .Sum(l => l.PaidAmount ?? 0),
            Points = db.Set<LoyaltyAccount>()
                .Where(a => a.CustomerId == c.Id)
                .Select(a => (decimal?)a.Balance)
                .FirstOrDefault() ?? 0,
            c.AcquisitionChannel,
            c.ReferralCode,
            c.ReferredByCustomerId,
            c.PreviousCustomerId,
            c.AdminNote,
            ReferredByName = db.Customers
                .Where(r => r.Id == c.ReferredByCustomerId)
                .Select(r => r.FullName)
                .FirstOrDefault(),
            ReferredCount = db.Customers.Count(r => r.ReferredByCustomerId == c.Id)
        }).ToListAsync(ct);

        var names = await db.Set<AcquisitionChannelOption>().AsNoTracking().ToDictionaryAsync(o => o.Key, o => o.Name, ct);
        return rows.Select(r => new CustomerRowDto(
                r.Id, r.FullName, r.Email.Value, r.Phone.ToString(), r.IsAdmin, r.IsActive,
                r.OrderCount, r.TotalSpent, r.Points, r.CreatedAt,
                r.AcquisitionChannel, r.ReferralCode, r.ReferredByCustomerId, r.ReferredByName, r.ReferredCount, r.DeletedAt is not null,
                r.EmailConfirmedAt is not null, r.PreviousCustomerId, r.AdminNote,
                r.AcquisitionChannel is { } key ? names.GetValueOrDefault(key, key) : null))
            .ToList();
    }

    private static (int Page, int Size) Normalize(int page, int size) =>
        (Math.Max(1, page), Math.Clamp(size, 5, 100));

    private static DateTime ToUtc(DateTime turkeyLocal) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(turkeyLocal, DateTimeKind.Unspecified), Turkey);

    /// <summary>"İçinde geçiyor" için LIKE kalıbı: %, _ ve [ karakterleri aranan metnin parçası sayılır.</summary>
    internal static string LikePattern(string value) =>
        "%" + value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_").Replace("[", @"\[") + "%";

    /// <summary>
    /// Aramadaki telefon rakamları, saklanan biçime (5XXXXXXXXX) göre: "+90 555 12" → "55512", "0555" → "555".
    /// Rakam dışında harf varsa telefon araması yapılmaz (boş döner).
    /// </summary>
    internal static string PhoneDigits(string value)
    {
        if (value.Any(char.IsLetter)) return "";
        var digits = new string(value.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("90") && digits.Length > 10) digits = digits[2..];
        return digits.TrimStart('0');
    }
}
