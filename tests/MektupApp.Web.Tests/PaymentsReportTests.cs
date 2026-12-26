using MektupApp.Application.Abstractions;
using MektupApp.Application.Admin;
using MektupApp.Application.Payments;
using MektupApp.Domain.Letters;
using MektupApp.Domain.Payments;
using MektupApp.Web.Areas.Admin.Controllers;

namespace MektupApp.Web.Tests;

public class PaymentsReportTests
{
    private static readonly DateOnly Day = new(2026, 12, 26);

    private static PaymentReportRowDto Row(decimal collected, decimal points, decimal vat,
        bool test = false, bool refunded = false, bool notApplied = false, bool invoiced = false) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "SY1", DateTime.UtcNow, Guid.NewGuid(), "Ödeyen", PaymentMethod.Card, "PayTR",
            collected, points, vat, 0.20m, test, refunded, notApplied, invoiced);

    [Fact]
    public void Row_total_includes_points_and_net_excludes_vat()
    {
        var row = Row(collected: 300m, points: 60m, vat: 60m);
        Assert.Equal(360m, row.Total);
        Assert.Equal(300m, row.Net);
    }

    [Fact]
    public void Totals_skip_test_refunded_and_unapplied_payments()
    {
        var report = new PaymentsReportDto(Day, Day, null,
        [
            Row(360m, 0, 60m, invoiced: true), Row(120m, 0, 20m),
            Row(999m, 0, 166.5m, test: true), Row(240m, 0, 40m, refunded: true), Row(50m, 0, 0, notApplied: true)
        ]);

        Assert.Equal(400m, report.NetTotal);
        Assert.Equal(80m, report.VatTotal);
        Assert.Equal(480m, report.GrandTotal);
        Assert.Equal(2, report.CountedCount);
        Assert.Equal(1, report.InvoicedCount);
    }

    [Theory]
    [InlineData(null, ReportKind.Delivered)]
    [InlineData("bilinmeyen", ReportKind.Delivered)]
    [InlineData("teslim-edilen-siparisler", ReportKind.Delivered)]
    [InlineData("odemeler", ReportKind.Payments)]
    [InlineData("ODEMELER", ReportKind.Payments)]
    public void Report_is_chosen_from_slug(string? slug, ReportKind expected) =>
        Assert.Equal(expected, ReportsPageViewModel.Parse(slug));

    [Theory]
    [InlineData("kesildi", true)]
    [InlineData("kesilmedi", false)]
    [InlineData(null, null)]
    [InlineData("x", null)]
    public void Invoice_filter_is_parsed(string? value, bool? expected) =>
        Assert.Equal(expected, ReportsPageViewModel.ParseInvoice(value));

    // ---------- Fatura işareti (tek / toplu) ----------

    private static Payment Succeeded()
    {
        var p = Payment.Start(Guid.NewGuid(), Guid.NewGuid(), "PayTR", PaymentMethod.Card, 290, 0, 0, 29, null, 0);
        p.Succeed(290, isTest: false);
        return p;
    }

    [Fact]
    public async Task Marks_selected_succeeded_payments_and_skips_others()
    {
        var a = Succeeded();
        var b = Succeeded();
        b.SetInvoiceIssued(true);
        var pending = Payment.Start(Guid.NewGuid(), Guid.NewGuid(), "PayTR", PaymentMethod.Card, 290, 0, 0, 29, null, 0);
        var repo = new Repo(a, b, pending);
        var uow = new UnitOfWork();
        var service = new PaymentInvoiceService(repo, uow);

        var changed = await service.SetInvoiceIssuedAsync([a.Id, b.Id, pending.Id, a.Id], true);

        Assert.Equal(1, changed);
        Assert.True(a.InvoiceIssued);
        Assert.True(b.InvoiceIssued);
        Assert.False(pending.InvoiceIssued);
        Assert.Equal(1, uow.Saves);

        Assert.Equal(2, await service.SetInvoiceIssuedAsync([a.Id, b.Id], false));
        Assert.False(a.InvoiceIssued);
        Assert.False(b.InvoiceIssued);
    }

    [Fact]
    public async Task Empty_selection_is_rejected_and_nothing_saved_when_unchanged()
    {
        var a = Succeeded();
        var uow = new UnitOfWork();
        var service = new PaymentInvoiceService(new Repo(a), uow);

        await Assert.ThrowsAsync<AppException>(() => service.SetInvoiceIssuedAsync([], true));
        Assert.Equal(0, await service.SetInvoiceIssuedAsync([a.Id], false));
        Assert.Equal(0, uow.Saves);
    }

    private sealed class Repo(params Payment[] items) : IPaymentRepository
    {
        public Task<IReadOnlyList<Payment>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<Payment>>(items.Where(p => ids.Contains(p.Id)).ToList());
        public Task<Payment?> GetByMerchantOidAsync(string merchantOid, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<Payment?> GetSucceededForLetterAsync(Guid letterId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<Payment>> ListForLetterAsync(Guid letterId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<Payment>> ListPendingCardAttemptsForLetterAsync(Guid letterId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<Payment>> ListPendingCardAttemptsForCustomerAsync(Guid customerId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<Payment>> ListPendingOlderThanAsync(DateTime createdBefore, int maxCount, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<Payment>> ListPendingBankTransfersOlderThanAsync(DateTime createdBefore, int maxCount, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<Payment>> ListPendingBankTransfersAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public void Add(Payment payment) => throw new NotImplementedException();
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public int Saves { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct = default) { Saves++; return Task.FromResult(1); }
    }
}
