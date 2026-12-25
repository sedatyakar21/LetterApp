using MektupApp.Domain.Common;
using MektupApp.Domain.Expenses;

namespace MektupApp.Domain.Tests;

public class ExpenseTests
{
    private static readonly Guid Category = Guid.NewGuid();

    private static ExpenseDetails Details(decimal amount = 120m, decimal vatRate = 0.20m) =>
        new(new DateOnly(2026, 12, 25), Category, "500 adet zarf", amount, vatRate, "  Kırtasiye  ", null, ExpensePaymentMethod.Card, "");

    [Theory]
    [InlineData(120, 0.20, 20, 100)]
    [InlineData(110, 0.10, 10, 100)]
    [InlineData(101, 0.01, 1, 100)]
    [InlineData(99.99, 0, 0, 99.99)]
    [InlineData(100, 0.20, 16.67, 83.33)]
    public void Vat_is_derived_from_the_gross_amount(decimal gross, decimal rate, decimal vat, decimal net)
    {
        var e = Expense.Create(Details(gross, rate), "admin@example.test");

        Assert.Equal(vat, e.VatAmount);
        Assert.Equal(net, e.NetAmount);
        Assert.Equal(gross, e.Amount);
    }

    [Fact]
    public void Optional_fields_are_trimmed_or_cleared()
    {
        var e = Expense.Create(Details(), "admin@example.test");

        Assert.Equal("Kırtasiye", e.Supplier);
        Assert.Null(e.Note);
        Assert.Equal(ExpensePaymentMethod.Card, e.PaymentMethod);
        Assert.Equal("admin@example.test", e.CreatedBy);
        Assert.Null(e.UpdatedAt);
    }

    [Theory]
    [InlineData(0, 0.20)]
    [InlineData(-5, 0.20)]
    [InlineData(10.123, 0.20)]
    [InlineData(100, 0.18)]
    public void Invalid_amount_or_vat_rate_is_rejected(decimal amount, decimal rate) =>
        Assert.Throws<DomainException>(() => Expense.Create(Details(amount, rate), "admin"));

    [Fact]
    public void Description_and_category_are_required()
    {
        Assert.Throws<DomainException>(() => Expense.Create(Details() with { Description = " " }, "admin"));
        Assert.Throws<DomainException>(() => Expense.Create(Details() with { CategoryId = Guid.Empty }, "admin"));
    }

    [Fact]
    public void Update_records_who_changed_it_and_recalculates_vat()
    {
        var e = Expense.Create(Details(), "a@example.test");

        e.Update(Details(220m, 0.10m), "b@example.test");

        Assert.Equal(20m, e.VatAmount);
        Assert.Equal("b@example.test", e.UpdatedBy);
        Assert.NotNull(e.UpdatedAt);
        Assert.Equal("a@example.test", e.CreatedBy);
    }

    [Fact]
    public void Replacing_or_removing_the_attachment_returns_the_old_key()
    {
        var e = Expense.Create(Details(), "admin");

        Assert.Null(e.SetAttachment("k1.pdf", @"C:\fakepath\fatura.pdf"));
        Assert.Equal("fatura.pdf", e.AttachmentName);
        Assert.Equal("k1.pdf", e.SetAttachment("k2.png", "fis.png"));
        Assert.Equal("k2.png", e.RemoveAttachment());
        Assert.Null(e.AttachmentKey);
        Assert.Null(e.AttachmentName);
    }

    [Fact]
    public void Category_can_be_renamed_and_deactivated()
    {
        var c = ExpenseCategory.Create(" Ambalaj ");
        Assert.Equal("Ambalaj", c.Name);
        Assert.True(c.IsActive);

        c.Rename("Kutu");
        c.SetActive(false);

        Assert.Equal("Kutu", c.Name);
        Assert.False(c.IsActive);
        Assert.Throws<DomainException>(() => c.Rename(""));
    }
}
